using System;using System.Collections.Generic;using RadioChatter.Audio;using RadioChatter.Game;using RadioChatter.Speech;
namespace RadioChatter.Comms {
 internal sealed partial class CommsDirector : INavalCalloutSink,INavalConditionSink,INavalAmmoSink,INavalHitSink {
  bool INavalHitSink.NavalHitAudible=>MultiplayerRadio.Host||RadioNetPanel.CanReceive(RadioRole.Game,RadioEventType.NavalDamage,85);
  bool INavalHitSink.NavalHitAckFor(string caller)=>RecordedRadioLibrary.Current.TryPick("overlord","naval87_ow_hit",Slots("type",caller,"callsign",_config.EffectivePlayerCallsign,"awacs",_config.AwacsCallsign.Value),out var line);
  bool INavalAmmoSink.NavalAmmoAudible(bool command)=>MultiplayerRadio.Host||RadioNetPanel.CanReceive(RadioRole.Game,command?RadioEventType.NavalCoordination:RadioEventType.NavalIntercom,40);
  bool INavalConditionSink.NavalConditionAudible=>MultiplayerRadio.Host||RadioNetPanel.CanReceive(RadioRole.Game,RadioEventType.NavalDamage,60);
  private RecordedRadioLibrary _navalPackBank;private readonly Dictionary<string,bool> _navalPackMemo=new Dictionary<string,bool>();
  bool INavalAmmoSink.NavalAmmoPackFor(string caller)=>NavalPackAvailable(caller,true);
  bool INavalConditionSink.NavalConditionPackFor(string caller)=>NavalPackAvailable(caller,false);
  private bool NavalPackAvailable(string caller,bool ammo){
   var bank=RecordedRadioLibrary.Current;if(!ReferenceEquals(bank,_navalPackBank)){_navalPackMemo.Clear();_navalPackBank=bank;}
   string voice=ProductionCast.Current.NavalVoice(caller);if(voice==null||!NavalRoster.Supports(caller))return false;string cache=voice+"|"+caller+"|"+ammo;
   if(_navalPackMemo.TryGetValue(cache,out var ready))return ready;
   var slots=Slots("type",caller,"callsign",_config.EffectivePlayerCallsign,"awacs",_config.AwacsCallsign.Value);
   string[] keys=ammo?new[]{"gun_low","resupply_request","sam_expended","surface_expended","all_expended","replenished"}:new[]{"fire","flood","combined","control","urgent","critical","desperate"};ready=true;
   foreach(string key in keys){slots["recorded_location"]=NavalRoster.Small(caller)?"boat-idle":ammo||key=="control"?"none":"damage";if(!bank.TryPick(voice,(ammo?"naval84_ammo_":"naval83_condition_")+key,slots,out var crew)){ready=false;break;}}
   slots.Remove("recorded_location");if(ready)foreach(string key in ammo?new[]{"ow_resupply_ack"}:new[]{"fire","flood","combined","control","urgent","critical","desperate","expedite"})if(!bank.TryPick("overlord",ammo?"naval84_ammo_"+key:"naval83_ow_condition_"+key,slots,out var controller)){ready=false;break;}
   if(_navalPackMemo.Count>=256)_navalPackMemo.Clear();_navalPackMemo[cache]=ready;return ready;
  }
  private NavalTestCoordinator _naval;private Snapshot _navalWorld;
  bool INavalCalloutSink.NavalEnabled=>_config.RecordedRadioEnabled.Value&&_config.VoicePoolEnabled.Value&&_config.BattlefieldChatter.Value&&PlayerCallsignRoster.SlotFor(_config.EffectivePlayerCallsign)>0&&_config.AwacsCallsign.Value=="Overwatch"&&RecordedRadioLibrary.Current.Has("cast-ac7-wiseman","naval75_help_air")&&RecordedRadioLibrary.Current.Has("cast-ac7-golem1_knocker","naval75_help_air");
  bool INavalCalloutSink.NavalIdle=>_queue.Count==0&&!_output.HasAudioWork(RadioRole.Awacs)&&!_output.HasAudioWork(RadioRole.Game)&&!_output.HasAudioWork(RadioRole.Tower)&&!_startupGate.ShouldHoldAwacs(_pilotNow,false);
  bool INavalCalloutSink.OtherTaskActive=>_resupplyTask.Active||_groundSupport.HasActiveTask||_missionTask.Active;
  private void UpdateNaval(Snapshot s){_navalWorld=s;if(_naval==null)_naval=new NavalTestCoordinator(this);_naval.Update(s);}
  bool INavalCalloutSink.NavalSend(NavalSession ship,string key,RadioEventType type,int priority,Func<bool> valid,Action finished,bool controller){
   if(!controller&&key.StartsWith("sinking"))type=RadioEventType.NavalSinking;
   if(!controller&&!key.StartsWith("sinking")&&_pilotNow<ship.CrewSpeechUntil&&(ship.CrewSpeechValid==null||ship.CrewSpeechValid()))return false;
   string voice=controller?"overlord":ProductionCast.Current.NavalVoice(ship.Callsign);if(voice==null)return false;
   var slots=Slots("type",ship.Callsign,"callsign",_config.EffectivePlayerCallsign,"awacs",_config.AwacsCallsign.Value);
   bool gq=false,gun=false;
   if(!controller){string location=ship.Small?"boat-idle":"none";bool moving=false;if(_navalWorld!=null)foreach(var u in _navalWorld.UnitLifecycles)if(u.Id==ship.Id&&u.Velocity.x*u.Velocity.x+u.Velocity.z*u.Velocity.z>4){moving=true;break;}
    if(ship.Small){location=moving?"boat-moving":"boat-idle";if(!key.StartsWith("sinking")&&type!=RadioEventType.NavalWarning&&NavalEvidence.Current.Ships.TryGetValue(ship.Id,out var firing)&&_pilotNow>=firing.CannonAt&&_pilotNow-firing.CannonAt<=2){location="boat-fire-"+(ship.GunVariant%3)+(moving?"-moving":"-idle");gun=true;}}
    else if(type==RadioEventType.NavalDamage||key=="help_urgent"||key=="help_critical"||key=="help_critical_followup"||key=="status_damaged"||key.StartsWith("sinking"))location="damage";
    if(!ship.Small&&key=="condition_control")location="none";
    if(type==RadioEventType.NavalWarning&&NavalEvidence.Current.Ships.TryGetValue(ship.Id,out var fact))location=fact.Brace?"brace":"warning";
    if(!ship.Small&&!ship.GqIssued&&_pilotNow>=ship.GqQueuedUntil&&(type==RadioEventType.NavalContact||type==RadioEventType.NavalRequest)){location="gq";gq=true;}
    if(key=="gq"){location="none";gq=true;}slots["recorded_location"]=location;
   }
   // A still-live incoming missile keeps its warning bed under subsequent ship speech.
   if(!controller&&NavalEvidence.Current.Ships.TryGetValue(ship.Id,out var alarm)&&NavalEvidence.Current.MissileLive(alarm,_pilotNow)){slots["recorded_location"]=alarm.Brace?"brace":"warning";gq=false;}
   if(key=="brace")slots["recorded_location"]="brace";
   if(!RecordedRadioLibrary.Current.TryPick(voice,key=="ow_handoff"&&!RecordedRadioLibrary.Current.HasMatching(voice,"naval75_ow_handoff",slots)?"naval75_ow_accept":key=="ow_hit"?"naval87_ow_hit":key=="brace"?"naval80_brace":key.StartsWith("ammo_")?"naval84_"+key:key.StartsWith("condition_")||key.StartsWith("ow_condition_")?"naval83_"+key:"naval75_"+key,slots,out var line))return false;
   bool brace=type==RadioEventType.NavalWarning&&slots.TryGetValue("recorded_location",out var context)&&context=="brace";
   int crewToken=controller?0:++ship.CrewSpeechToken;
   GroundSpeechPlayback.Plan(ship.Id,line.Text,new GroundSpeechReceipt{RequestOffer=NavalSpeechPolicy.RequestOffer(key,type),SilentOnDestroyed=!controller,Valid=()=>valid()&&(!gq||!ship.GqIssued)&&(!brace||NavalEvidence.Current.Ships.TryGetValue(ship.Id,out var f)&&f.Brace),FinishOnCancel=key.StartsWith("sinking"),CompletionValid=key.StartsWith("sinking")?(Func<bool>)(()=>!ship.SinkingHeard):null,ConfirmedDestroyed=()=>!controller&&!key.StartsWith("sinking")&&NavalEvidence.Current.Dead.Contains(ship.Id),OnFinished=()=>{if(!controller&&ship.CrewSpeechToken==crewToken)ship.CrewSpeechUntil=_pilotNow+.75f;if(gq){ship.GqIssued=true;ship.GqQueuedUntil=0;}finished?.Invoke();}});
   bool queued=QueueText(controller?RadioRole.Awacs:RadioRole.Game,type,line.Text,_pilotNow,priority,6f,0,false,duplicateWindowSeconds:0,subjectId:ship.Id,bypassStartupHold:controller||key.StartsWith("ack_"),recordedVoice:VoicePoolPolicy.Prefix+RecordedRadioLibrary.Current.BindSelected(line));
   if(queued){if(!controller){ship.CrewSpeechUntil=_pilotNow+Math.Min(30,Math.Max(15,line.Seconds+2));ship.CrewSpeechValid=valid;}if(gq)ship.GqQueuedUntil=_pilotNow+20;if(gun)ship.GunVariant++;}return queued;
  }
  bool INavalCalloutSink.NavalBrief(NavalSession ship,CasReport report,Func<bool> valid,Action finished){
   if(_navalWorld==null||!ship.Cas.TryRecorded(_navalWorld,report,_config.EffectivePlayerCallsign,_config.AwacsCallsign.Value,true,out var body))return false;string text=_config.EffectivePlayerCallsign+", "+_config.AwacsCallsign.Value+". "+body;
   GroundSpeechPlayback.Plan(ship.Id,text,new GroundSpeechReceipt{Valid=valid,OnFinished=finished});
   return QueueText(RadioRole.Awacs,RadioEventType.CasBriefing,text,_pilotNow,70,10f,0,false,duplicateWindowSeconds:0,subjectId:ship.Id,bypassStartupHold:true,recordedVoice:PocketTtsClient.OverlordVoiceId);
  }
  void INavalCalloutSink.NavalCancelSpeech(uint id){if(_naval!=null)foreach(var ship in _naval.Ships)if(ship.Id==id){ship.CrewSpeechUntil=0;ship.CrewSpeechToken++;}_queue.RemoveAll(x=>x.SubjectId==id&&(NavalType(x.Type)||x.Type==RadioEventType.CasBriefing));CasTrackVisuals.Clear("naval:"+id);}
  private static bool NavalType(RadioEventType t)=>t==RadioEventType.NavalSupportAcknowledged||t==RadioEventType.NavalContact||t==RadioEventType.NavalRequest||t==RadioEventType.NavalReply||t==RadioEventType.NavalWarning||t==RadioEventType.NavalBrace||t==RadioEventType.NavalDamage||t==RadioEventType.NavalSinking||t==RadioEventType.NavalCoordination||t==RadioEventType.NavalIntercom;
  void INavalCalloutSink.NavalSwitchTask(){_groundSupport.ReleaseForTaskSwitch(_pilotNow);ResetMissionRoleToGeneral("naval assist accepted",_pilotNow,true);_log.LogInfo("Switching to explicitly named naval assist.");}
  void INavalCalloutSink.NavalUnable(string reason){_log.LogInfo("Naval request not accepted: "+(reason??"unspecified")+"; groundTask="+_groundSupport.HasActiveTask+"; missionTask="+_missionTask.Active);var slots=Slots("callsign",_config.EffectivePlayerCallsign,"awacs",_config.AwacsCallsign.Value);if(!RecordedRadioLibrary.Current.TryPick("overlord",reason==null?"awacs_unable":"awacs_no_target",slots,out var line))return;QueueText(RadioRole.Awacs,RadioEventType.NavalReply,line.Text,_pilotNow,75,6,0,false,duplicateWindowSeconds:0,bypassStartupHold:true,recordedVoice:VoicePoolPolicy.Prefix+RecordedRadioLibrary.Current.BindSelected(line));}
 }
}
