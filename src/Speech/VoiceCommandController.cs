using System;
using System.Threading;
using System.Threading.Tasks;
using BepInEx.Logging;
using BepInEx;
using Overwatch.Audio;
using Overwatch.Comms;
using Overwatch.Game;
using UnityEngine;

namespace Overwatch.Speech
{
    internal sealed class VoiceCommandController
    {
        sealed class Capture
        {
            internal AudioClip Clip;internal string Device,Station;internal RadioNet Net;
            internal int Aircraft,Mission,Faction,Generation;internal float MissionTime,Started;internal uint Selected;
            internal bool Recognize;
            internal bool Matches(Snapshot world)=>world!=null&&world.InMission&&world.Player.Valid&&!world.Player.Destroyed&&!world.Player.Ejected&&world.Player.AircraftInstanceId==Aircraft&&world.MissionInstanceId==Mission&&world.LocalFactionInstanceId==Faction;
        }
        readonly Config settings;
        readonly SidecarSupervisor recognizer;
        readonly ManualLogSource log;
        readonly RadioPttState ptt=new RadioPttState();
        readonly object publication=new object();
        Capture capture;
        volatile bool disposed;
        int generation,running,workGeneration;
        RadioNet workNet;
        bool lastHeld,warned;
        GUIStyle indicator;
        public bool IsPushToTalkHeld{get;private set;}
        public RadioNet TransmitNet=>capture?.Net??ptt.Net;
        bool Running=>Volatile.Read(ref running)!=0;
        bool CurrentWork=>Running&&workGeneration==generation;
        internal bool AwaitingTowerRecognition=>!disposed&&(capture?.Recognize==true&&capture.Net==RadioNet.Tower||CurrentWork&&workNet==RadioNet.Tower);
        public VoiceCommandController(Config config,ManualLogSource logger,SidecarSupervisor recognition){settings=config;log=logger;recognizer=recognition;}
        bool ControllerAvailable(Snapshot world)=>settings.VoiceCommandsEnabled.Value&&world!=null&&world.InMission&&world.Player.Valid&&!world.Player.Destroyed&&!world.Player.Ejected&&MultiplayerRadioPolicy.ClientAllowed(world.Mode,settings.MultiplayerClientRadio.Value||MultiplayerRadio.ClientSynchronized);
        float Limit=>Math.Max(2,Math.Min(20,settings.VoiceMaxCommandSeconds.Value));
        public void Tick()
        {
            var world=RadioRuntime.RecognitionSnapshot;
            bool usable=!disposed&&settings?.Enabled.Value==true&&Application.isFocused&&!RadioSettingsMenu.IsOpen&&(ControllerAvailable(world)||MultiplayerRadio.PlayerVoiceEnabled);
            if(!usable){if(capture!=null)StopCapture(false);IsPushToTalkHeld=lastHeld=false;ptt.Reset();return;}
            bool pressed=ptt.Update(UnityInput.Current.GetKey(settings.VoicePushToTalkKey.Value),UnityInput.Current.GetKey(settings.VoiceAirPushToTalkKey.Value),RadioNetPanel.Selected);
            IsPushToTalkHeld=pressed;
            try
            {
                if(capture!=null)
                {
                    if(!capture.Matches(world))StopCapture(false);
                    else if(!pressed||Time.unscaledTime-capture.Started>=Limit)StopCapture(true);
                    else MpVoiceCapture.Pump(capture.Clip,Microphone.GetPosition(capture.Device));
                }
                else if(pressed&&!lastHeld&&(!Running||MultiplayerRadio.PlayerVoiceEnabled))Begin(world);
            }
            catch(Exception failure)
            {
                StopCapture(false);Warn("Microphone unavailable: "+failure.GetType().Name);
            }
            lastHeld=pressed;
        }
        void Begin(Snapshot world)
        {
            if(world==null||!world.InMission||!world.Player.Valid||world.Player.Destroyed||world.Player.Ejected)return;
            if(PlayerRadioIdentity.Waiting&&!MultiplayerRadio.PlayerVoiceEnabled)return;
            string preferred=settings.VoiceMicrophoneDevice.Value?.Trim();
            if(Microphone.devices==null||Microphone.devices.Length==0){Warn("No microphone is available.");return;}
            var next=new Capture{Device=string.IsNullOrEmpty(preferred)?null:preferred,Aircraft=world.Player.AircraftInstanceId,Mission=world.MissionInstanceId,Faction=world.LocalFactionInstanceId,Generation=generation,Started=Time.unscaledTime,MissionTime=world.Time,Selected=world.HasSelectedTarget?world.SelectedTarget.Id:0,Net=ptt.Net};
            next.Station=next.Net==RadioNet.Tower?RadioNetPanel.TowerStation:settings.AwacsCallsign.Value;
            next.Recognize=ControllerAvailable(world)&&!Running&&!PlayerRadioIdentity.Waiting&&!ptt.AirOverride&&next.Net!=RadioNet.Air;
            capture=next;
            next.Clip=Microphone.Start(next.Device,false,(int)Math.Ceiling(Limit)+1,16000);
            if(next.Clip==null){StopCapture(false);Warn("The microphone could not start.");return;}
            MpVoiceCapture.Begin(next.Net);
        }
        void StopCapture(bool submit)
        {
            var owned=capture;capture=null;
            if(owned==null)return;
            float[] audio=null;int rate=16000,channels=1;
            try
            {
                if(owned.Clip!=null&&submit)
                {
                    rate=owned.Clip.frequency;channels=Math.Max(1,owned.Clip.channels);
                    int position=Microphone.GetPosition(owned.Device);
                    if(position<=0)position=Math.Min(owned.Clip.samples,(int)Math.Round((Time.unscaledTime-owned.Started)*rate));
                    position=Math.Max(0,Math.Min(position,owned.Clip.samples));
                    MpVoiceCapture.Pump(owned.Clip,position,true);
                    if(owned.Recognize&&position>=.35f*rate){audio=new float[checked(position*channels)];if(!owned.Clip.GetData(audio,0))audio=null;}
                }
            }
            catch(Exception failure){log?.LogWarning("Capture ended without recognition: "+failure.GetType().Name);}
            finally
            {
                MpVoiceCapture.End();
                try{Microphone.End(owned.Device);}catch(Exception){}
                if(owned.Clip!=null)UnityEngine.Object.Destroy(owned.Clip);
            }
            if(audio==null||!Audible(audio)||owned.Generation!=generation||disposed)return;
            string vocabulary=SpeechRecognitionVocabulary.BuildWithPriority(settings.EffectivePlayerCallsign,settings.AwacsCallsign.Value,RadioRuntime.RecognitionSnapshot,id=>FriendlyTacticalRegistry.Current.UnitCallsign(id),RadioSpeechContext.Targets(RadioRuntime.RecognitionSnapshot),owned.Net==RadioNet.Tower?RadioNetPanel.TowerDisplay:null);
            if(Interlocked.CompareExchange(ref running,1,0)!=0)return;
            workGeneration=owned.Generation;workNet=owned.Net;RadioInputHealth.Busy=true;RadioInputHealth.Error=null;
            Task.Run(()=>Recognize(owned,audio,rate,channels,vocabulary));
        }
        static bool Audible(float[] audio)
        {
            double power=0;float peak=0;
            foreach(float sample in audio)
            {
                if(float.IsNaN(sample)||float.IsInfinity(sample))continue;
                power+=(double)sample*sample;peak=Math.Max(peak,Math.Abs(sample));
            }
            return peak>=.006f||Math.Sqrt(power/Math.Max(1,audio.Length))>=.0008;
        }
        void Recognize(Capture context,float[] audio,int rate,int channels,string vocabulary)
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();
            try
            {
                string words=recognizer.Transcribe(WaveCodec.Encode(audio,rate,channels),vocabulary);
                lock(publication)
                {
                    if(disposed||context.Generation!=generation||!SpeechTranscriptFilter.HasWords(words))return;
                    var fact=new RadioEvent();fact.Type=RadioEventType.PlayerVoiceCommand;fact.Text=words.Trim();
                    fact.PlayerAircraftInstanceId=context.Aircraft;fact.SourceMissionInstanceId=context.Mission;fact.SourceFactionInstanceId=context.Faction;
                    fact.SourceCapturedAt=context.MissionTime;fact.SourceSelectedContact=context.Selected;fact.SourceRadioNet=context.Net;fact.SourceStation=context.Station;
                    RadioInputHealth.Success();RadioEventBus.Enqueue(fact);
                }
            }
            catch(Exception failure)
            {
                lock(publication)if(!disposed&&context.Generation==generation)RadioInputHealth.Error="Recognition failed. Check the speech service.";
                log?.LogWarning("Recognition request failed: "+failure.GetType().Name);
            }
            finally
            {
                lock(publication){if(context.Generation==generation)RadioInputHealth.Busy=false;Interlocked.Exchange(ref running,0);}
                log?.LogInfo("Recognition request finished in "+timer.ElapsedMilliseconds+" ms.");
            }
        }
        internal void Suspend()
        {
            lock(publication){generation++;RadioInputHealth.Busy=false;}
            StopCapture(false);IsPushToTalkHeld=lastHeld=false;ptt.Reset();
            // A canceled native inference retains its physical slot until its worker returns.
        }
        internal void Shutdown(){disposed=true;Suspend();}
        void Warn(string text){if(!warned){warned=true;log?.LogWarning(text);}}
        public void DrawGui()
        {
            if(disposed||settings?.Enabled.Value!=true)return;
            string text=capture!=null?"VOICE TRANSMITTING":CurrentWork?"VOICE PROCESSING":PlayerRadioIdentity.Waiting&&!MultiplayerRadio.PlayerVoiceEnabled?"RADIO SYNCHRONIZING":null;
            if(text==null)return;
            if(indicator==null)indicator=new GUIStyle(GUI.skin.label){fontSize=13,alignment=TextAnchor.MiddleCenter};
            indicator.normal.textColor=capture!=null?new Color(1,.45f,.35f,.95f):Color.white;
            var extent=indicator.CalcSize(new GUIContent(text));
            var box=new Rect(Screen.width-extent.x-48,Screen.height-62,extent.x+24,26);
            GUI.Box(box,GUIContent.none);GUI.Label(box,text,indicator);
        }
    }
}

