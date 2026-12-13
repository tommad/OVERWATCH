using System;
using System.Collections.Generic;
using RadioChatter.Game;
using RadioChatter.Speech;
namespace RadioChatter.Comms {
 internal sealed partial class CommsDirector {
  readonly MassNuclearLaunch _nuclearSalvo=new MassNuclearLaunch();
  int _nuclearPhase;float _nuclearDue,_nuclearSince;string _nuclearPendingText;
  List<string> _nuclearPendingTargets;
  bool ObserveNuclearLaunch(Snapshot s,RadioEvent e,float now){
   var target=CriticalThreatPolicy.TargetBase(s,e);
   if(!target.HasValue){if(e.StrategicNuclearLaunch)_log.LogInfo("Nuclear salvo: release has no confirmed friendly land-base target; not counted.");return false;}
   if(!_nuclearSalvo.Observe(e,target.Value.Name,now))return false;
   _log.LogInfo("Nuclear salvo detector: "+_nuclearSalvo.Progress(now)+"; target="+target.Value.Name+".");
   if(_nuclearSalvo.Active(now))return true;
   return TryBeginNuclearSalvo(now);
  }
  bool TryBeginNuclearSalvo(float now){
   if(!_nuclearSalvo.Ready(now)||!CasComponentLibrary.Current.RegisterMassLaunch(out var text))return false;
   if(!QueueText(RadioRole.Awacs,RadioEventType.NuclearMassLaunch,text,now,95,10,0,false,0,bypassStartupHold:true,recordedVoice:RadioChatter.Audio.VoicePoolPolicy.Prefix+"overlord"))return false;
   _queue.RemoveAll(x=>x.Type==RadioEventType.CriticalThreat&&x.Text.IndexOf("nuclear",StringComparison.OrdinalIgnoreCase)>=0);
   _nuclearSalvo.Begin(now);_nuclearPhase=1;_nuclearSince=now;_nuclearPendingText=text;
   NuclearBroadcastPlayback.Expect(RadioEventType.NuclearMassLaunch,text);
   _log.LogInfo("Nuclear salvo: six verified nuclear missile releases from at least two launchers inside 20 seconds; mass-launch broadcast queued.");return true;
  }
  void UpdateNuclearBroadcasts(Snapshot s){
   float now=s.Time;if(!_config.NewContactCalls.Value){ResetNuclearBroadcasts();return;}if(_nuclearPhase==0){TryBeginNuclearSalvo(now);return;}
   if(!_config.NewContactCalls.Value||!_nuclearSalvo.Active(now)){ResetNuclearBroadcasts();return;}
   if(_nuclearPhase==1||_nuclearPhase==3){
    int state=NuclearBroadcastPlayback.State;
    if(state==2){if(_nuclearPhase==3)_nuclearSalvo.Reported(_nuclearPendingTargets);_nuclearPhase=2;_nuclearDue=now+1.2f;}
    else if(state==3||now-_nuclearSince>90){
     // Retry the exact cancelled sentence; never release the second half on a timer alone.
     var type=_nuclearPhase==1?RadioEventType.NuclearMassLaunch:RadioEventType.NuclearImpactLocations;
     if(QueueText(RadioRole.Awacs,type,_nuclearPendingText,now,95,10,0,false,0,availableAt:now+2,bypassStartupHold:true,recordedVoice:RadioChatter.Audio.VoicePoolPolicy.Prefix+"overlord")){
      NuclearBroadcastPlayback.Expect(type,_nuclearPendingText);_nuclearSince=now;
     }
    }return;
   }
   if(now<_nuclearDue)return;var names=_nuclearSalvo.Targets(now);if(names.Count==0)return;
   if(!CasComponentLibrary.Current.RegisterImpactLocations(names,out var text)){_nuclearDue=now+5;return;}
   if(QueueText(RadioRole.Awacs,RadioEventType.NuclearImpactLocations,text,now,94,10,0,false,0,bypassStartupHold:true,recordedVoice:RadioChatter.Audio.VoicePoolPolicy.Prefix+"overlord")){
    _nuclearPhase=3;_nuclearSince=now;_nuclearPendingText=text;_nuclearPendingTargets=names;NuclearBroadcastPlayback.Expect(RadioEventType.NuclearImpactLocations,text);
    _log.LogInfo("Nuclear salvo: expected impact locations from verified friendly-base launch aimpoints: "+string.Join(", ",names));
   }
  }
  void ResetNuclearBroadcasts(){_nuclearSalvo.Reset();_nuclearPhase=0;_nuclearPendingTargets=null;NuclearBroadcastPlayback.Reset();}
 }
}
