using System;
using System.Collections.Generic;
using System.IO;
using RadioChatter.Comms;
using RadioChatter.Game;
using UnityEngine;
namespace RadioChatter.Audio {
 internal sealed class MpVoicePlayback {
  sealed class Speaker {
   internal uint Owner,Burst,Sequence;internal RadioNet Net;internal string Station;internal float At;internal bool End,TailQueued;internal int Token;internal double StartedDsp,OutputSafety;internal AudioSource Source;internal AudioClip Clip;internal GameObject Host;internal ReceptionFilter Reception;internal MpVoiceStream Stream;
   internal readonly List<float> Pending=new List<float>();
  }
  readonly Dictionary<RadioNet,Speaker> _speakers=new Dictionary<RadioNet,Speaker>();
  internal bool Foreground=>Speaking(RadioNetPanel.Selected);
  internal bool AnySpeaking{get{foreach(var s in _speakers.Values)if(s.Source!=null&&s.Source.isPlaying)return true;return false;}}
  internal bool Speaking(RadioNet net)=>_speakers.TryGetValue(net,out var s)&&s.Source!=null&&s.Source.isPlaying;
  internal void Read(MpKind kind,BinaryReader reader){var frame=MpVoiceFrame.Read(kind,reader,true);if(frame!=null&&frame.Owner!=MultiplayerRadio.LocalId)Receive(frame);}
  static bool Audible(MpVoiceFrame f)=>!RadioNetPanel.Active||((RadioNetPanel.Selected==f.Net||RadioNetPanel.IsMonitored(f.Net))&&(f.Net!=RadioNet.Tower||string.Equals(f.Station,RadioNetPanel.TowerStation,StringComparison.OrdinalIgnoreCase)));
  internal void Receive(MpVoiceFrame frame){
   if(!Audible(frame)){if(frame.Sequence==1)Plugin.Log?.LogInfo("MP player voice filtered by tuning/monitor: net="+frame.Net+" station="+frame.Station);return;}
   if(!_speakers.TryGetValue(frame.Net,out var s)||s.Owner!=frame.Owner||s.Burst!=frame.Burst){
    if(frame.End)return;
    Plugin.Log?.LogInfo("MP player voice receiving: player="+frame.Owner+" net="+frame.Net+" station="+frame.Station);
    if(s!=null)Destroy(s);
    s=new Speaker{Owner=frame.Owner,Burst=frame.Burst,Net=frame.Net,Station=frame.Station};_speakers[frame.Net]=s;
   }
   if(s.End||frame.Sequence<=s.Sequence&&s.Sequence!=0)return;
   s.Sequence=frame.Sequence;s.At=Time.unscaledTime;s.End=frame.End;
   var decoded=new float[frame.Samples.Length];for(int i=0;i<decoded.Length;i++)decoded[i]=MpVoiceCodec.Decode(frame.Samples[i]);
   if(s.Stream==null)s.Pending.AddRange(decoded);else if(s.Stream.Count<MpVoiceCodec.Rate*4)s.Stream.Append(decoded);
  }
  internal void Tick(Config cfg,RadioAudioPlayer output,GameObject host){
   if(cfg==null||host==null)return;var remove=new List<RadioNet>();
   foreach(var entry in _speakers){
    var s=entry.Value;
    bool audible=(!RadioNetPanel.Active||RadioNetPanel.Selected==s.Net||RadioNetPanel.IsMonitored(s.Net))&&(s.Net!=RadioNet.Tower||s.Station==RadioNetPanel.TowerStation);
    if(!audible){Destroy(s);remove.Add(entry.Key);continue;}
    // A lost end packet closes the burst, but never discards already buffered speech.
    if(Time.unscaledTime-s.At>1)s.End=true;
    if(s.Stream==null){
     var filter=new CombatRadioDsp.VoiceFilter(MpVoiceCodec.Rate,cfg.RadioCharacter.Value,Mathf.Min(.65f,cfg.RadioDistortion.Value));
     s.Stream=new MpVoiceStream(x=>(float)filter.Next(x));
     if(cfg.RadioCuesEnabled.Value&&cfg.RadioCueAtStart.Value)s.Stream.Append(RadioCueProcessor.Edge(MpVoiceCodec.Rate,cfg.AwacsCue.Value,cfg.RadioCueVolume.Value,true));
     s.Stream.Append(s.Pending.ToArray());s.Pending.Clear();
    }
    if(s.End&&!s.TailQueued){
     if(cfg.RadioCuesEnabled.Value&&cfg.RadioCueAtEnd.Value)s.Stream.Append(RadioCueProcessor.Edge(MpVoiceCodec.Rate,cfg.AwacsCue.Value,cfg.RadioCueVolume.Value,false));
     s.Stream.End();s.TailQueued=true;
    }
    if(s.Source==null&&(s.Stream.Count>=960||s.End&&s.Stream.Count>0)){
     // Create can synchronously invoke Read: initialize its filter/buffer first.
     s.Clip=AudioClip.Create("OVERWATCH player radio",MpVoiceCodec.Frame*2,1,MpVoiceCodec.Rate,true,s.Stream.Read);
     s.Host=new GameObject("OVERWATCH player RX "+s.Net);s.Host.transform.SetParent(host.transform,false);
     s.Source=s.Host.AddComponent<AudioSource>();s.Reception=s.Host.AddComponent<ReceptionFilter>();
     s.Reception.Configure(cfg.RadioReceptionEnabled.Value?RadioReceptionWorld.Quality(s.Net):1,cfg.RadioReceptionStrength.Value,cfg.RadioCharacter.Value,cfg.RadioDistortion.Value,cfg.OverlordRadioStrength.Value);
     s.Source.clip=s.Clip;s.Source.loop=true;s.Source.spatialBlend=0;s.Source.playOnAwake=false;s.Source.ignoreListenerPause=false;
     AudioSettings.GetDSPBufferSize(out int length,out int count);
     s.OutputSafety=(double)length*Math.Max(1,count)/Math.Max(1,AudioSettings.outputSampleRate)+.04;
     s.Token=RadioNetPanel.BeginReceiving(s.Net,MultiplayerRadio.SpeakerName(s.Owner),Time.time,2);
     s.StartedDsp=AudioSettings.dspTime;SetVolume(s,cfg,output);s.Source.Play();
    }
    if(s.Source!=null){
     s.Reception?.Set(cfg.RadioReceptionEnabled.Value?RadioReceptionWorld.Quality(s.Net):1,cfg.RadioReceptionStrength.Value);
     SetVolume(s,cfg,output);RadioNetPanel.Activity.Refresh(s.Token,Time.time,.8f);
     RadioNetPanel.SetReceiveLevel(s.Token,s.Source.volume/Mathf.Max(.01f,cfg.Volume.Value));
    }
    if(s.End&&(s.Source==null&&s.Stream.Count==0||s.Source!=null&&s.Stream.Finished(AudioSettings.dspTime-s.StartedDsp,s.OutputSafety))){Destroy(s);remove.Add(entry.Key);}
   }
   foreach(var net in remove)_speakers.Remove(net);
  }
  void SetVolume(Speaker s,Config cfg,RadioAudioPlayer output){
   s.Source.volume=cfg.Volume.Value*RadioReceiveMix.PlayerVoiceGain();
  }
  static void Destroy(Speaker s){RadioNetPanel.EndReceiving(s.Token);if(s.Source!=null)s.Source.Stop();if(s.Host!=null)UnityEngine.Object.Destroy(s.Host);if(s.Clip!=null)UnityEngine.Object.Destroy(s.Clip);}
  internal void Reset(){foreach(var s in _speakers.Values)Destroy(s);_speakers.Clear();MpVoiceCapture.Reset();}
 }
 internal static class MpVoiceCapture {
  static uint _burst,_sequence;static int _position;static RadioNet _net;static string _station;static bool _active;static int _aircraft,_mission,_faction;
  internal static void Begin(RadioNet transmitNet){var scope=RadioRuntime.RecognitionSnapshot;_aircraft=scope?.Player.AircraftInstanceId??0;_mission=scope?.MissionInstanceId??0;_faction=scope?.LocalFactionInstanceId??0;_active=MultiplayerRadio.PlayerVoiceEnabled;_position=0;_sequence=0;_burst=unchecked(_burst+1);if(_burst==0)_burst=1;_net=transmitNet;_station=_net==RadioNet.Tower?RadioNetPanel.TowerStation:"";}
  internal static void Pump(AudioClip clip,int position,bool finish=false){
   if(!_active||clip==null||!MultiplayerRadio.PlayerVoiceEnabled)return;
   var scope=RadioRuntime.RecognitionSnapshot;
   if(scope==null||scope.Player.AircraftInstanceId!=_aircraft||scope.MissionInstanceId!=_mission||scope.LocalFactionInstanceId!=_faction){End();return;}
   position=Math.Min(position,clip.samples);
   int limit=0,count;
   while((count=MpVoiceCodec.CaptureFrames(position-_position,clip.frequency,finish))>0&&limit++<6){
    var raw=new float[count*clip.channels];if(!clip.GetData(raw,_position))return;
    var samples=MpVoiceCodec.EncodeFrames(raw,count,clip.channels,clip.frequency);
    var f=new MpVoiceFrame{Burst=_burst,Sequence=++_sequence,Net=_net,Station=_station,Samples=samples};
    MultiplayerRadio.SendVoice(MpKind.Voice,w=>f.Write(w,false));_position+=count;
   }
  }
  internal static void End(){if(_active){var f=new MpVoiceFrame{Burst=_burst,Sequence=++_sequence,Net=_net,Station=_station,Samples=new byte[0],End=true};MultiplayerRadio.SendVoice(MpKind.VoiceEnd,w=>f.Write(w,false));}_active=false;}
  internal static void Reset(){_active=false;_position=0;}
 }
}
