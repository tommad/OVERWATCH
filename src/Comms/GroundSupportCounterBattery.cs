using System;
using System.Collections.Generic;
using RadioChatter.Game;
using RadioChatter.Speech;
namespace RadioChatter.Comms{
 internal sealed partial class GroundSupportCoordinator{
  private readonly CounterBatteryTask _counterBattery=new CounterBatteryTask();
  private string _counterBatteryControlKey;
  private float _counterBatteryControlAt=float.NegativeInfinity;
  private CasReport _counterBatteryReport;
  private bool _counterBatteryAccepting;
  internal bool CounterBatteryActive=>_counterBattery.Active;
  private bool CounterBatteryOwns(uint id)=>_counterBattery.Owns(id);
  private void NoteIndirectSource(Snapshot snapshot,GroundSupportGroup group,RadioEvent evt){
   if(evt.AttackerId!=0&&CounterBatteryPolicy.IsIndirectAttack(snapshot,evt)){group.IndirectSources.Add(evt.AttackerId);if(CounterBatteryOwns(group.Id))_counterBattery.AddSource(evt.AttackerId);}
  }
  private List<uint> CounterBatterySources(Snapshot snapshot,GroundSupportGroup group){
   var ids=new List<uint>();foreach(uint id in group.Threats.ActiveIds)if(group.IndirectSources.Contains(id)||CounterBatteryPolicy.IsIndirectSource(snapshot,id))ids.Add(id);return ids;
  }
  internal string RecentCounterBatteryOffer(Snapshot snapshot,string lastHeard){
   if(lastHeard==null||_counterBattery.Active||_lastHeardForSpeech==null||_lastHeardForSpeech.Callsign!=lastHeard)return null;
   return CounterBatterySources(snapshot,_lastHeardForSpeech).Count>0?lastHeard:null;
  }
  private bool QueueCounterBatteryControl(string key,string body,uint id,float now){
   _counterBatteryControlKey=key;
   bool queued=_sink.QueueCallout(RadioRole.Awacs,key=="counterbattery_offer"?RadioEventType.CounterBatteryOffer:RadioEventType.CounterBatteryControl,"cas_report",
    Slots("callsign",_config.EffectivePlayerCallsign,"awacs",_config.AwacsCallsign.Value,"cas_brief",body,"counterbattery_key",key,
     "recorded_phase",_counterBattery.Phase==CounterBatteryPhase.Located?"located":"search"),now,key=="counterbattery_offer"?60:CommsDirector.VoiceResponsePriority+1,8f,id,0,true);
   if(queued)_counterBatteryControlAt=now;return queued;
  }
  private bool AcceptCounterBattery(Snapshot snapshot,GroundSupportGroup group,float now){
   var ids=CounterBatterySources(snapshot,group);if(ids.Count==0)return false;
   CancelCounterBattery(now,false);CancelCasSupport(group);_activeGroup=null;
   _counterBattery.Begin(group.Id,group.Callsign,ids);_counterBattery.Observe(snapshot);
   BeginSupportConversation(now);group.Pending=false;group.Accepted=true;group.AcceptedAt=now;group.LossesAtAcceptance=group.Delivery.TotalLosses;group.Dismissed=group.Resolved=false;
   RemoveQueuedGroundSupport(group.Id);CancelHailAudioAndRescheduleOthers(group,now);GroundSupportMapHighlight.Set(null,null);GroundSupportHud.Set(false,default(GPos),null);_sink.CancelVectorCalls();
   _counterBatteryAccepting=true;QueueCounterBatteryStatus(snapshot,true);_counterBatteryAccepting=false;QueueAcknowledgement(snapshot,group,_config.EffectivePlayerCallsign,now,false);
   _log.LogInfo("Counter-battery accepted: "+group.Callsign+"; independent task; no hidden firing coordinates transmitted.");return true;
  }
  internal void CancelCounterBattery(float now,bool reply){
   bool wasActive=_counterBattery.Active;uint id=_counterBattery.RequesterId;
   if(_lostContactOwner!=null&&_lostContactOwner.Id==id)CancelLostContactChecks();
   if(wasActive)foreach(var group in _groups)if(group.Id==id){group.Accepted=false;group.Pending=false;group.Dismissed=true;group.DismissedAt=now;}
   _queue.RemoveAll(x=>x.Type==RadioEventType.CounterBatteryControl||x.Type==RadioEventType.CounterBatteryOffer||x.SubjectId==id&&(x.Type==RadioEventType.CasBriefing||x.Type==RadioEventType.CasProgress||x.Type==RadioEventType.CasSupportComplete));
   _output.StopTransmissions(RadioEventType.CounterBatteryControl);_output.StopTransmissions(RadioEventType.CounterBatteryOffer);_counterBattery.Cancel();_counterBatteryReport=null;_counterBatteryControlAt=float.NegativeInfinity;
   CasTrackVisuals.Clear("counterbattery");CounterBatterySearchVisual.Clear();CounterBatteryHud.Set(false,null,null);
   if(reply&&wasActive)QueueCounterBatteryControl("counterbattery_cancel","Counter-battery task cancelled.",id,now);
  }
  private bool TryCounterBatteryCommand(Snapshot snapshot,string text,float now){
   string n=SpeechText.Normalize(text);if(!(n.Contains("counter battery")||n.Contains("counterbattery")))return false;
   if(!VoiceIntentParser.ContainsSpokenCallsign(text,_config.EffectivePlayerCallsign))return false;
   if(n.Contains("negative")||n.Contains("not available")||n.Contains("cannot")||n.Contains("can t")||n.Contains("cancel")||n.Contains("abort")||n.Contains("stand down")||n.Contains("unable")){if(_counterBattery.Active)CancelCounterBattery(now,true);else QueueCounterBatteryControl("counterbattery_none","No counter-battery task is active.",0,now);return true;}
   if(_counterBattery.Active){QueueCounterBatteryStatus(snapshot,true);return true;}
   if(!(n.Contains("accept")||n.Contains("request")||n.Contains("available")||n.Contains("inbound")||n.Contains("ready")||n.Contains("take the")))return false;
   bool named=false;foreach(var g in _groups)if(VoiceIntentParser.ContainsSpokenCallsign(text,g.Callsign)){named=true;break;}
   GroundSupportGroup chosen=null;foreach(var g in _groups)if((!named||VoiceIntentParser.ContainsSpokenCallsign(text,g.Callsign))&&!g.Closed&&!g.Resolved&&!g.Dismissed&&g.Pending&&CounterBatterySources(snapshot,g).Count>0){if(chosen==null||g.LastAttackAt>chosen.LastAttackAt)chosen=g;}
   if(chosen!=null)return AcceptCounterBattery(snapshot,chosen,now);
   QueueCounterBatteryControl("counterbattery_none","No confirmed artillery attack is available for counter-battery tasking.",0,now);return true;
  }
  private bool QueueCounterBatteryStatus(Snapshot snapshot,bool force){
   if(!_counterBattery.Active)return false;
   if(_counterBattery.Phase==CounterBatteryPhase.Searching){
    if(_counterBattery.Cas.Targets.Count>0&&QueueCounterBatteryReport(snapshot,force))return true;
    if(force||!_counterBattery.SearchHeard&&snapshot.Time-_counterBatteryControlAt>=20f)
     return QueueCounterBatteryControl("counterbattery_search","Counter-battery task accepted. The firing position is unconfirmed. Locate the enemy artillery. We will pass target data when it becomes available.",_counterBattery.RequesterId,snapshot.Time);
    return true;
   }
   if(!_counterBattery.FixHeard){
    if(force||snapshot.Time-_counterBatteryControlAt>=20f)return QueueCounterBatteryControl("counterbattery_fix","Enemy artillery located. Confirmed target data follows.",_counterBattery.RequesterId,snapshot.Time);
    return true;
   }
   return QueueCounterBatteryReport(snapshot,force);
  }
  private bool QueueCounterBatteryReport(Snapshot snapshot,bool force){
   var task=_counterBattery;var report=task.Cas.Prepare(snapshot,force);if(report==null)return false;
   bool partial=report.Complete&&task.Phase!=CounterBatteryPhase.Complete;
   if(partial){
    report.Complete=false;report.Initial=false;report.IsBrief=false;
    report.Body="Confirmed artillery tracks destroyed. Additional firing units remain unlocated. Continue the search.";
   }
   string body=report.Body;
   if(!partial&&_config.RecordedCasBriefings.Value&&task.Cas.TryRecorded(snapshot,report,_config.EffectivePlayerCallsign,_config.AwacsCallsign.Value,_config.CasTrackMarkers.Value,out string recorded))body=recorded;
   _counterBatteryReport=report;uint id=task.RequesterId;
   _queue.RemoveAll(x=>x.SubjectId==id&&(x.Type==RadioEventType.CasBriefing||x.Type==RadioEventType.CasProgress||x.Type==RadioEventType.CasSupportComplete));
   bool queued=_sink.QueueCallout(RadioRole.Awacs,report.Complete?RadioEventType.CasSupportComplete:report.Initial||force?RadioEventType.CasBriefing:RadioEventType.CasProgress,"cas_report",
    Slots("callsign",_config.EffectivePlayerCallsign,"awacs",_config.AwacsCallsign.Value,"cas_brief",body),snapshot.Time,report.Complete?CommsDirector.VoiceResponsePriority+1:CommsDirector.VoiceResponsePriority-2,10f,id,0,true);
   if(queued){task.Cas.Queued(report,snapshot.Time);if(report.Complete){task.CompletionQueued=true;task.LastCompletionQueuedAt=snapshot.Time;}}return queued;
  }
  private void UpdateCounterBattery(Snapshot snapshot){
   var task=_counterBattery;if(!task.Active&&task.Phase!=CounterBatteryPhase.Complete)return;
   task.Observe(snapshot);CounterBatterySearchVisual.Set(task.Active&&task.HasSearchArea&&task.NeedsSearchArea,task.SearchCenter,task.SearchRadius);CasTrackVisuals.Set("counterbattery",task.Cas);
   CounterBatteryHud.Set(task.Active,task.Phase==CounterBatteryPhase.Searching?"SEARCH — firing position unconfirmed":"STRIKE — located artillery tracks",task.RequesterCallsign);
   if(task.Phase==CounterBatteryPhase.Complete){
    if(task.CompletionHeard)return;
    if(task.CompletionQueued&&snapshot.Time-task.LastCompletionQueuedAt>=25f)task.CompletionQueued=false;
    CasTrackVisuals.Clear("counterbattery");
    if(!task.CompletionQueued&&!QueueCounterBatteryReport(snapshot,true)){
     if(QueueCounterBatteryControl("counterbattery_complete","Counter-battery task complete. The reported firing units have been destroyed.",task.RequesterId,snapshot.Time)){task.CompletionQueued=true;task.LastCompletionQueuedAt=snapshot.Time;}
    }return;
   }
   if(task.RequesterLost&&!task.RequesterLossHeard&&(_lostContact==null||_lostContact.Done)&&snapshot.Time-_counterBatteryControlAt>=8f){
    QueueCounterBatteryControl("counterbattery_crew_lost",task.Phase==CounterBatteryPhase.Searching?"Contact with the requesting unit is lost. Your counter-battery task remains active. Continue the search.":"Contact with the requesting unit is lost. Your counter-battery task remains active.",task.RequesterId,snapshot.Time);return;
   }
   QueueCounterBatteryStatus(snapshot,false);
  }
  internal void PlanCounterBatterySpeech(uint id,RadioEventType type,string text){
   var task=_counterBattery;int epoch=task.Epoch;
   if(type==RadioEventType.CounterBatteryControl||type==RadioEventType.CounterBatteryOffer){
    string key=_counterBatteryControlKey;
    if(key=="counterbattery_offer"){
     foreach(var g in _groups)if(g.Id==id){var group=g;GroundSpeechPlayback.Plan(id,text,new GroundSpeechReceipt{Valid=()=>!_counterBattery.Active&&!group.Closed&&!group.Resolved&&group.Pending&&!group.Accepted&&_statusNow-group.LastAttackAt<=20f&&HasCurrentSpeaker(group)});return;}
    }
    GroundSpeechPlayback.Plan(id,text,new GroundSpeechReceipt{CounterBatteryHandoff=_counterBatteryAccepting,
     Valid=()=>task.Epoch==epoch&&(key=="counterbattery_cancel"||key=="counterbattery_none"||key=="counterbattery_complete"&&task.Phase==CounterBatteryPhase.Complete||
       task.Active&&(key=="counterbattery_search"?task.Phase==CounterBatteryPhase.Searching:key=="counterbattery_fix"?task.Phase==CounterBatteryPhase.Located:task.RequesterLost)),
     OnFinished=()=>{if(task.Epoch!=epoch)return;if(key=="counterbattery_search")task.SearchHeard=true;if(key=="counterbattery_fix")task.FixHeard=true;if(key=="counterbattery_crew_lost")task.RequesterLossHeard=true;if(key=="counterbattery_complete")task.CompletionHeard=true;}});return;
   }
   if(id!=task.RequesterId||_counterBatteryReport==null||(type!=RadioEventType.CasBriefing&&type!=RadioEventType.CasProgress&&type!=RadioEventType.CasSupportComplete))return;
   var report=_counterBatteryReport;GroundSpeechPlayback.Plan(id,text,new GroundSpeechReceipt{
    Valid=()=>task.Epoch==epoch&&task.Cas.Epoch==report.Epoch&&task.Cas.Revision==report.Revision&&task.Cas.HeardVersion==report.HeardVersion&&(task.Active||report.Complete&&task.Phase==CounterBatteryPhase.Complete),
    CompletionValid=()=>task.Epoch==epoch&&task.Cas.Epoch==report.Epoch,
    OnFinished=()=>{task.Cas.Heard(report,_statusNow);if(report.Complete)task.CompletionHeard=true;}});
  }
 }
}
