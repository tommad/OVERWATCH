using RadioChatter.Audio;
using RadioChatter.Game;
using RadioChatter.Speech;
namespace RadioChatter.Comms {
 internal sealed partial class CommsDirector {
  readonly FriendlyFireMemory _friendlyFire=new FriendlyFireMemory();
  void ObserveFriendlyFire(RadioEvent evt,Snapshot world){
   if(world.Mode==GameMode.MultiplayerClient||!evt.SubjectIsFriendly||world.Time-evt.LaunchTime>3||world.Time<evt.LaunchTime)return;
   _friendlyFire.Observe(evt.SubjectId,evt.AttackerId,evt.SubjectName,evt.AttackerDescription,evt.FriendlyFireKind,evt.FriendlyFireHit,evt.FriendlyFireDamage,world.Time);
  }
  void UpdateFriendlyFire(Snapshot world){
   if(world.Mode==GameMode.MultiplayerClient||!_config.RecordedRadioEnabled.Value||!_config.BattlefieldChatter.Value)return;
   int count=0;while(count++<4&&_friendlyFire.TryTake(world.Time,out var call)){
    if(!FriendlyFireTelemetry.CanTransmit(call.Victim)){_friendlyFire.Rejected(call);continue;}
    var slots=FriendlyFireSlots(call,world.Time);
    string kind=call.Kind==FriendlyVictimKind.Aircraft?"air":call.Kind==FriendlyVictimKind.Naval?"naval":call.Kind==FriendlyVictimKind.Tower?"tower":"ground";
    string voice=ProductionCast.Current.AssignedVoice(kind,call.Caller);var role=call.Kind==FriendlyVictimKind.Tower?RadioRole.Tower:RadioRole.Game;var type=FriendlyFireTypes.Victim(call.Kind);RecordedRadioLine line=null;
    bool command=call.HeardCount>=3&&call.CommandAvailable;
    if(command){voice="command";role=RadioRole.Game;type=RadioEventType.FriendlyFireCommand;slots["recorded_delivery"]="urgent";RecordedRadioLibrary.Current.TryPick(voice,"friendly_fire_command",slots,out line);call.Command=line!=null;}
    if(line==null&&voice!=null)RecordedRadioLibrary.Current.TryPick(voice,"friendly_fire_"+call.Variant,slots,out line);
    // Each configured crew uses its own actor's exact identity binding. The
    // controller warning is only a recovery for a missing/corrupt recording.
    if(line==null&&call.Hit){voice="overlord";role=RadioRole.Awacs;type=RadioEventType.FriendlyFireControl;
     string context=call.Kind==FriendlyVictimKind.Naval?"vessel":call.Kind==FriendlyVictimKind.Tower?"airfield":call.HeardCount>0?"continuing":"general";
     slots["recorded_status"]=context;slots["recorded_delivery"]="urgent";RecordedRadioLibrary.Current.TryPick(voice,"friendly_fire_overwatch",slots,out line);
    }
    if(line==null){_friendlyFire.Rejected(call);continue;}
    bool crew=role!=RadioRole.Awacs&&type!=RadioEventType.FriendlyFireCommand;
    var captured=call;GroundSpeechPlayback.Plan(call.Victim,line.Text,new GroundSpeechReceipt{SpeakerStation=call.Kind==FriendlyVictimKind.Tower?call.Caller:null,Valid=()=>_friendlyFire.Valid(captured)&&FriendlyFireTelemetry.CanTransmit(captured.Victim),SilentOnDestroyed=!crew||call.Kind==FriendlyVictimKind.Naval||call.Kind==FriendlyVictimKind.Tower,ConfirmedDestroyed=crew?(System.Func<bool>)(()=>FriendlyFireTelemetry.Destroyed(captured.Victim)):null,OnFinished=()=>_friendlyFire.Finished(captured,_pilotNow)});
    if(call.Hit)_queue.RemoveAll(x=>x.SubjectId==call.Victim&&(x.Type==RadioEventType.FriendlyPilotEvent||FriendlyFireTypes.Speech(x.Type)));
    if(!QueueText(role,type,line.Text,world.Time,call.Rank==2?95:85,6,0,false,duplicateWindowSeconds:0,subjectId:call.Victim,bypassStartupHold:true,recordedVoice:VoicePoolPolicy.Prefix+RecordedRadioLibrary.Current.BindSelected(line,_easter.MusicOffset(call.Victim,world.Time))))_friendlyFire.Rejected(call);
   }
  }
  internal static System.Collections.Generic.Dictionary<string,string> FriendlyFireSlots(FriendlyFireReaction call,float now){
   var slots=Slots("callsign",call.Player,"awacs","Overwatch","type",call.Caller,"ground_callsign",call.Caller,"tower_station",call.Caller,"recorded_delivery",call.Rank==2?"desperate":"urgent");
   if(call.Kind==FriendlyVictimKind.Naval){
    string location=NavalRoster.Small(call.Caller)?"boat-idle":"none";
    if(NavalEvidence.Current.Ships.TryGetValue(call.Victim,out var fact)){
     if(NavalEvidence.Current.MissileLive(fact,now))location=fact.Brace?"brace":"warning";
     else if(!NavalRoster.Small(call.Caller)&&fact.ConditionKnown&&(fact.FirePresent||fact.Flooding))location="damage";
    }
    slots["recorded_location"]=location;
   }
   return slots;
  }
 }
}
