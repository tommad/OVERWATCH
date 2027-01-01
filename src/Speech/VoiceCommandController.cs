using System;
using System.Threading;
using System.Threading.Tasks;
using BepInEx.Logging;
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
            internal RadioMicrophone Input;internal string Station;internal RadioNet Net;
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
        bool lastHeld,inactiveHeld;
        string lastWarning;
        float nextWarning;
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
            if(!usable)
            {
                if(capture!=null)StopCapture(false);
                IsPushToTalkHeld=lastHeld=false;ptt.Reset();
                bool attempted=!disposed&&settings?.Enabled.Value==true&&Application.isFocused&&!RadioSettingsMenu.IsOpen&&
                    world?.InMission==true&&world.Player.Valid&&!world.Player.Destroyed&&!world.Player.Ejected&&
                    DirectRadio.Held(settings,settings.VoicePushToTalkKey);
                if(attempted&&!inactiveHeld)RadioInputHealth.Report(settings.VoiceCommandsEnabled.Value?
                    "Check multiplayer radio synchronization.":"Voice commands are off. Check Voice & controls.",false);
                inactiveHeld=attempted;
                return;
            }
            inactiveHeld=false;
            bool pressed=ptt.Update(DirectRadio.Held(settings,settings.VoicePushToTalkKey),DirectRadio.Held(settings,settings.VoiceAirPushToTalkKey),RadioNetPanel.Selected);
            IsPushToTalkHeld=pressed;
            try
            {
                if(capture!=null)
                {
                    if(!capture.Matches(world))StopCapture(false);
                    else if(!pressed||Time.unscaledTime-capture.Started>=Limit)StopCapture(true);
                    else
                    {
                        var input=capture.Input;
                        MpVoiceCapture.Pump(input.Clip,input.Poll());
                        input.Meter(Time.unscaledTime);
                    }
                }
                else if(pressed&&!lastHeld)
                {
                    if(Running&&!MultiplayerRadio.PlayerVoiceEnabled)Warn("Previous call processing. Release PTT and try again.");
                    else Begin(world);
                }
            }
            catch(Exception)
            {
                StopCapture(false);Warn(RadioMicrophone.ReadFailed);
            }
            lastHeld=pressed;
        }
        void Begin(Snapshot world)
        {
            if(world==null||!world.InMission||!world.Player.Valid||world.Player.Destroyed||world.Player.Ejected)return;
            if(PlayerRadioIdentity.Waiting&&!MultiplayerRadio.PlayerVoiceEnabled)return;
            var next=new Capture{Aircraft=world.Player.AircraftInstanceId,Mission=world.MissionInstanceId,Faction=world.LocalFactionInstanceId,Generation=generation,Started=Time.unscaledTime,MissionTime=world.Time,Selected=world.HasSelectedTarget?world.SelectedTarget.Id:0,Net=ptt.Net};
            next.Station=next.Net==RadioNet.Tower?RadioNetPanel.TowerStation:settings.AwacsCallsign.Value;
            next.Recognize=ControllerAvailable(world)&&!Running&&!PlayerRadioIdentity.Waiting&&!ptt.AirOverride&&next.Net!=RadioNet.Air;
            if(!RadioMicrophone.Open(settings.VoiceMicrophoneDevice.Value,(int)Math.Ceiling(Limit),out next.Input,out string reason))
            {
                Warn(reason);
                return;
            }
            capture=next;
            RadioInputHealth.ClearNotice();
            MpVoiceCapture.Begin(next.Net);
        }
        void StopCapture(bool submit)
        {
            var owned=capture;capture=null;
            if(owned==null)return;
            float[] audio=null;int rate=16000,channels=1;
            try
            {
                if(!submit)return;
                var input=owned.Input;
                rate=input.Clip.frequency;channels=input.Clip.channels;
                MpVoiceCapture.Pump(input.Clip,input.Poll(),true);
                if(!owned.Recognize)
                {
                    if(owned.Net==RadioNet.Air)RadioInputHealth.Report("Air-to-Air is players only. Use Command for a radio check.",false);
                    else if(!settings.VoiceCommandsEnabled.Value)RadioInputHealth.Report("Voice commands are off. Check Voice & controls.",false);
                    else if(PlayerRadioIdentity.Waiting)RadioInputHealth.Report("Waiting for radio synchronization.",false);
                    else if(Running)RadioInputHealth.Report("Previous call processing. Try again after release.",false);
                    else RadioInputHealth.Report("Voice chat only. Check multiplayer radio settings.",false);
                    return;
                }
                string issue=input.Read(Time.unscaledTime-owned.Started,out audio);
                if(issue!=null){Warn(issue);return;}
            }
            catch(Exception){Warn(RadioMicrophone.ReadFailed);return;}
            finally
            {
                try{MpVoiceCapture.End();}finally{owned.Input.Dispose();}
            }
            if(owned.Generation!=generation||disposed)return;
            if(recognizer==null || recognizer.RecognitionState!=RadioServiceState.Ready)
            {
                var state=recognizer?.RecognitionState??RadioServiceState.Offline;
                Warn("Audio detected. Recognition "+ServiceHealthPolicy.Label(state)+". Wait for READY.");
                return;
            }
            string vocabulary=SpeechRecognitionVocabulary.BuildWithPriority(settings.EffectivePlayerCallsign,settings.AwacsCallsign.Value,RadioRuntime.RecognitionSnapshot,id=>FriendlyTacticalRegistry.Current.UnitCallsign(id),RadioSpeechContext.Targets(RadioRuntime.RecognitionSnapshot),owned.Net==RadioNet.Tower?RadioNetPanel.TowerDisplay:null);
            if(Interlocked.CompareExchange(ref running,1,0)!=0)return;
            workGeneration=owned.Generation;workNet=owned.Net;RadioInputHealth.Busy=true;RadioInputHealth.ClearNotice();
            Task.Run(()=>Recognize(owned,audio,rate,channels,vocabulary));
        }
        void Recognize(Capture context,float[] audio,int rate,int channels,string vocabulary)
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();
            try
            {
                string words=recognizer.Transcribe(WaveCodec.Encode(audio,rate,channels),vocabulary);
                lock(publication)
                {
                    if(disposed||context.Generation!=generation)return;
                    if(!SpeechTranscriptFilter.HasWords(words))
                    {
                        RadioInputHealth.Report("Audio detected. No words recognized. Try a longer call.");
                        return;
                    }
                    var fact=new RadioEvent();fact.Type=RadioEventType.PlayerVoiceCommand;fact.Text=words.Trim();
                    fact.PlayerAircraftInstanceId=context.Aircraft;fact.SourceMissionInstanceId=context.Mission;fact.SourceFactionInstanceId=context.Faction;
                    fact.SourceCapturedAt=context.MissionTime;fact.SourceSelectedContact=context.Selected;fact.SourceRadioNet=context.Net;fact.SourceStation=context.Station;
                    RadioInputHealth.Success();RadioEventBus.Enqueue(fact);
                }
            }
            catch(Exception failure)
            {
                lock(publication)if(!disposed&&context.Generation==generation)RadioInputHealth.Report("Audio detected. Recognition failed. Check the speech service.");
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
        void Warn(string text)
        {
            RadioInputHealth.Report(text);
            if(text==lastWarning&&Time.unscaledTime<nextWarning)return;
            lastWarning=text;nextWarning=Time.unscaledTime+10;
            log?.LogWarning("Radio input: "+text);
        }
        public void DrawGui()
        {
            if(disposed||settings?.Enabled.Value!=true)return;
            string text=CurrentWork?"VOICE PROCESSING":PlayerRadioIdentity.Waiting&&!MultiplayerRadio.PlayerVoiceEnabled?"RADIO SYNCHRONIZING":RadioInputHealth.Recent;
            if(capture!=null)
            {
                var input=capture.Input;
                text=input.Position==0?"PTT HELD · MIC STARTING":input.Heard?"VOICE TRANSMITTING · AUDIO DETECTED":"PTT HELD · MIC QUIET";
                if(capture.Net==RadioNet.Air)text+=" · AIR-TO-AIR ONLY";
            }
            if(text==null)return;
            if(indicator==null)indicator=new GUIStyle(GUI.skin.label){fontSize=13,alignment=TextAnchor.MiddleCenter};
            indicator.normal.textColor=capture!=null?new Color(1,.45f,.35f,.95f):Color.white;
            var extent=indicator.CalcSize(new GUIContent(text));
            var box=new Rect(Screen.width-extent.x-48,Screen.height-(settings.SidecarStatusDisplay.Value?180:62),extent.x+24,26);
            GUI.Box(box,GUIContent.none);GUI.Label(box,text,indicator);
        }
    }
}

