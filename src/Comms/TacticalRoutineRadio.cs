using System.Collections.Generic;using RadioChatter.Audio;using RadioChatter.Game;using RadioChatter.Speech;
namespace RadioChatter.Comms{
 internal sealed partial class GroundSupportCoordinator{
  internal bool RoutineGroupBusy(uint id,float now){foreach(var g in _groups)if(!g.Closed&&!g.Resolved&&(g.Id==id||g.MemberIds.Contains(id))&&(g.Accepted||now-g.LastAttackAt<30f))return true;return false;}
  internal void CollectRoutineBusyGroups(HashSet<uint> result,float now){result.Clear();foreach(var g in _groups)if(!g.Closed&&!g.Resolved&&(g.Accepted||now-g.LastAttackAt<30f)){result.Add(g.Id);foreach(uint id in g.MemberIds)result.Add(id);}}
  internal string RoutineAttackDelivery(uint member,uint attacker,float now){foreach(var g in _groups)if(!g.Closed&&!g.Resolved&&g.MemberIds.Contains(member)&&g.Threats.Contains(attacker)&&now-g.Threats.LastAttackAt(attacker)<=15f){int stage=g.Delivery.Stage(now);return stage>=2?"desperate":stage==1?"urgent":"composed";}return null;}
 }
 internal sealed partial class CommsDirector{
  private readonly TacticalRoutineFacts _tacticalFacts=new TacticalRoutineFacts(TacticalCombatEvidence.Current);
  private readonly List<FriendlyGroundFormation> _routineEligible=new List<FriendlyGroundFormation>();
  private readonly HashSet<uint> _routineBusy=new HashSet<uint>();
  private float _nextRoutineScan;
  private Snapshot _routineSnapshot;
  private TacticalRoutineFact _plannedRoutine;
  private static readonly string[] RoutineKeys={"tac_moving","tac_stationary","tac_report_ground","tac_report_helicopter","tac_report_aircraft","tac_contact_front","tac_contact_left","tac_contact_right","tac_contact_rear","tac_engaging_ground","tac_engaging_helicopter","tac_engaging_jet"};
  private void UpdateTacticalRoutine(Snapshot snapshot){
   _routineSnapshot=snapshot;
   if(!_config.RadioNetsEnabled.Value||!_config.BattlefieldChatter.Value||!_config.RecordedRadioEnabled.Value||!_config.VoicePoolEnabled.Value||!_config.ElevenLabsPilotEnabled.Value||(!MultiplayerRadio.Host&&!RadioNetPanel.CanReceive(RadioRole.Game,RadioEventType.GroundRoutineChatter,0))||snapshot.Time<_nextRoutineScan)return;
   _nextRoutineScan=snapshot.Time+3f;
   if(_queue.Count>0||_output.HasAudioWork(RadioRole.Awacs)||_output.HasAudioWork(RadioRole.Tower)||_output.HasAudioWork(RadioRole.Game)||ShouldHoldTacticalRoutine(snapshot.Time))return;
   _routineEligible.Clear();_groundSupport.CollectRoutineBusyGroups(_routineBusy,snapshot.Time);
   foreach(var g in FriendlyTacticalRegistry.Current.Groups){
    string voice=VoicePoolPolicy.SelectRecorded(RadioRole.Game,RadioEventType.GroundRoutineChatter,g.Callsign,g.Id);if(voice==null||!voice.StartsWith(VoicePoolPolicy.Prefix))continue;
    string profile=voice.Substring(VoicePoolPolicy.Prefix.Length);bool has=false;foreach(string key in RoutineKeys)if(RecordedRadioLibrary.Current.Has(profile,key)){has=true;break;}if(has)_routineEligible.Add(g);
   }
   var fact=_tacticalFacts.Next(snapshot,_routineEligible,_routineBusy);if(fact==null)return;
   var slots=Slots("ground_callsign",fact.Callsign,"recorded_delivery",fact.Delivery);string selected=VoicePoolPolicy.SelectRecorded(RadioRole.Game,RadioEventType.GroundRoutineChatter,fact.Callsign,fact.SpeakerId);if(selected==null||!selected.StartsWith(VoicePoolPolicy.Prefix))return;
   string profileName=selected.Substring(VoicePoolPolicy.Prefix.Length);
   if(fact.Native&&(fact.Kind=="ground"||fact.Kind=="helicopter")){
    string pressure=_groundSupport.RoutineAttackDelivery(fact.SpeakerId,fact.ContactId,snapshot.Time);
    if(pressure!=null){string key="tac_combat_"+fact.Kind;var context=Slots("ground_callsign",fact.Callsign,"recorded_delivery",pressure);if(RecordedRadioLibrary.Current.HasMatching(profileName,key,context)){fact.Key=key;fact.Delivery=pressure;fact.Direction=null;fact.UnderAttack=true;slots=context;}}
   }
   if(fact.Engaging&&fact.Delivery=="focused"&&!RecordedRadioLibrary.Current.HasMatching(profileName,fact.Key,slots)){slots["recorded_delivery"]="composed";fact.Delivery="composed";}
   if(!RecordedRadioLibrary.Current.HasMatching(profileName,fact.Key,slots)&&fact.Native){
    // Preserve the observed fact when this crew lacks a specialized performance.
    string key=fact.Kind=="ground"?"tac_report_ground":fact.Kind=="helicopter"?"tac_report_helicopter":"tac_report_aircraft";
    slots["recorded_delivery"]="composed";if(!RecordedRadioLibrary.Current.HasMatching(profileName,key,slots))return;fact.Key=key;fact.Delivery="composed";fact.Direction=null;fact.UnderAttack=false;
   }
   if(!RecordedRadioLibrary.Current.HasMatching(profileName,fact.Key,slots)||!_tacticalFacts.CanReport(fact,snapshot.Time))return;
   _plannedRoutine=fact;
   if(Queue(RadioRole.Game,RadioEventType.GroundRoutineChatter,fact.Key,slots,snapshot.Time,BattlefieldChatterPriority,6f,0f,false,subjectId:fact.SpeakerId,bypassStartupHold:false))_tacticalFacts.Queued(snapshot.Time,fact.UnderAttack?fact.Delivery:null);
   _plannedRoutine=null;
  }
  private bool ShouldHoldTacticalRoutine(float now)=>_startupGate.ShouldHoldAwacs(now,false);
  private void PlanTacticalRoutineSpeech(uint id,RadioEventType type,string text){
   if(type!=RadioEventType.GroundRoutineChatter||_plannedRoutine==null)return;var fact=_plannedRoutine;
   GroundSpeechPlayback.Plan(id,text,new GroundSpeechReceipt{Valid=()=>_tacticalFacts.Epoch==fact.Epoch&&(fact.Native||!_groundSupport.RoutineGroupBusy(fact.GroupId,_routineSnapshot.Time))&&(!fact.UnderAttack||_groundSupport.RoutineAttackDelivery(fact.SpeakerId,fact.ContactId,_routineSnapshot.Time)!=null)&&TacticalRoutineFacts.StillTrue(_routineSnapshot,fact),ConfirmedDestroyed=()=>IsKnownDestroyed(fact.SpeakerId),OnFinished=()=>_tacticalFacts.Heard(fact,_routineSnapshot.Time)});
  }
 }
}
