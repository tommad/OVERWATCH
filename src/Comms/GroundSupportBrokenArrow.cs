using System;using System.Collections.Generic;using RadioChatter.Game;using RadioChatter.Speech;using UnityEngine;
namespace RadioChatter.Comms {
 internal sealed partial class GroundSupportCoordinator {
  const string BrokenCommonVoice="broken-arrow-common";
  static readonly string[] BrokenRequired={"broken_arrow_call","broken_arrow_ack","broken_arrow_accept","broken_arrow_ground_ack","broken_arrow_complete"};
  readonly Dictionary<uint,BrokenArrowEligibility> _brokenEligibility=new Dictionary<uint,BrokenArrowEligibility>();
  readonly HashSet<int> _brokenObjectives=new HashSet<int>();readonly HashSet<uint> _brokenKnown=new HashSet<uint>();
  BrokenArrowEmergency _brokenEmergency;GroundSupportGroup _brokenPrimary;float _nextBrokenAllowed;
  bool OwnsBrokenArrow(GroundSupportGroup group)=>group!=null&&_brokenEmergency!=null&&!_brokenEmergency.Closed&&_brokenEmergency.CallerId==group.Id;
  static string BrokenCrewVoice(string caller)=>"broken-arrow-"+SpeechText.Normalize(caller).Replace(" ","");
  bool BrokenSettingsReady()=>_config.BrokenArrowEnabled.Value&&_config.RecordedRadioEnabled.Value&&_config.VoicePoolEnabled.Value&&PlayerCallsignRoster.SlotFor(_config.EffectivePlayerCallsign)>0;
  bool BrokenCrewReady(string caller){
   if(!BrokenSettingsReady()||string.IsNullOrWhiteSpace(caller))return false;
   var library=RecordedRadioLibrary.Current;var slots=Slots("ground_callsign",caller,"callsign",_config.EffectivePlayerCallsign,"awacs","Overwatch");
   foreach(string k in BrokenRequired){
    var moods=k=="broken_arrow_call"?new[]{"urgent","desperate"}:k=="broken_arrow_ground_ack"?new[]{"desperate"}:new[]{""};
    foreach(string mood in moods){if(mood.Length>0)slots["recorded_delivery"]=mood;else slots.Remove("recorded_delivery");
     if(!library.HasMatching(BrokenCrewVoice(caller),k,slots)&&!(k=="broken_arrow_complete"&&library.HasMatching(BrokenCommonVoice,k,slots)))return false;
    }
   }
   return true;
  }
  bool BrokenPackReady(){if(BrokenCrewReady("Hunter 3"))return true;foreach(var g in _groups)if(!g.Closed&&BrokenCrewReady(g.Callsign))return true;return false;}
  bool TryBrokenLine(string caller,string key,IDictionary<string,string> slots,out RecordedRadioLine line){var lib=RecordedRadioLibrary.Current;if(lib.TryPick(BrokenCrewVoice(caller),key,slots,out line))return true;return (key=="broken_arrow_complete"||key=="broken_arrow_request"||key=="broken_arrow_honor")&&lib.TryPick(BrokenCommonVoice,key,slots,out line);}
  readonly Dictionary<int,BrokenArrowDefenderMemory> _brokenDefenders=new Dictionary<int,BrokenArrowDefenderMemory>();
  bool BrokenCombat(UnitLifecycleInfo u)=>StatusKind(u)!="Generic"||u.AntiSurface>.1f||u.AntiAir>.1f;
  void UpdateBrokenDefenderFacts(Snapshot s){foreach(var b in s.StrategicDefenses)if(b.Friendly&&b.ControlKnown&&b.Capturable&&!b.Disabled){if(!_brokenDefenders.TryGetValue(b.Id,out var memory))_brokenDefenders[b.Id]=memory=new BrokenArrowDefenderMemory();memory.Observe(s,b,BrokenCombat);}}
  static string BrokenVisualOwner(BrokenArrowEmergency e)=>"broken-arrow:"+e.Objective;
  void ResetBrokenArrow(){if(_brokenEmergency!=null)CasTrackVisuals.Clear(BrokenVisualOwner(_brokenEmergency));_brokenEmergency=null;_brokenPrimary=null;_brokenEligibility.Clear();_brokenObjectives.Clear();_brokenDefenders.Clear();_nextBrokenAllowed=0;CancelTransmissions(RadioEventType.BrokenArrowCall);CancelTransmissions(RadioEventType.BrokenArrowControl);}
  bool ReleaseBrokenArrow(float now){var e=_brokenEmergency;if(e==null||!e.Accepted||e.Closed)return false;e.Accepted=false;e.AcceptanceQueued=false;CasTrackVisuals.Clear(BrokenVisualOwner(e));CancelTransmissions(RadioEventType.SupportHandoff);CancelTransmissions(RadioEventType.GroundSupportAcknowledged);CancelTransmissions(RadioEventType.CasBriefing);CancelTransmissions(RadioEventType.CasProgress);if(_brokenPrimary!=null){_brokenPrimary.Accepted=false;_brokenPrimary.Pending=false;_brokenPrimary.Dismissed=true;_brokenPrimary.DismissedAt=now;if(_activeGroup==_brokenPrimary)_activeGroup=null;}GroundSupportHud.Set(false,default(GPos),null);GroundSupportMapHighlight.Set(null,null);return true;}
  StrategicDefenseInfo BrokenObjective(Snapshot s,int id){foreach(var b in s.StrategicDefenses)if(b.Id==id)return b;return default;}
  void KnownBrokenEnemies(Snapshot s,GroundSupportGroup group){
   _brokenKnown.Clear();foreach(var c in s.Contacts)if(c.Observed&&!c.IsAircraft&&!c.IsMissile)_brokenKnown.Add(c.Id);
   if(group!=null)foreach(uint id in group.Threats.ActiveIds)if(s.Time-group.Threats.LastAttackAt(id)<=20&&!group.IndirectSources.Contains(id))_brokenKnown.Add(id);
  }
  void AddLocalBrokenReports(Snapshot s,StrategicDefenseInfo b){foreach(var g in _groups)if(GPos.Distance2D(g.Position,b.Position)<=b.CaptureRadiusM+500)foreach(uint id in g.Threats.ActiveIds)if(s.Time-g.Threats.LastAttackAt(id)<=20&&!g.IndirectSources.Contains(id))_brokenKnown.Add(id);}
  bool BrokenBreach(Snapshot s,StrategicDefenseInfo b){
   foreach(var u in s.UnitLifecycles)if(_brokenKnown.Contains(u.Id)&&!u.IsFriendly&&u.IsGroundVehicle&&!u.Disabled&&GPos.Distance2D(u.Position,b.Position)<=b.CaptureRadiusM)return true;return false;
  }
  Dictionary<string,string> BrokenSlots()=>Slots("ground_callsign",_brokenEmergency==null?"Hunter 3":_brokenEmergency.Caller,"callsign",_config.EffectivePlayerCallsign,"awacs","Overwatch");
  bool QueueBrokenPart(string key,RadioRole role,RadioEventType type,Action heard=null,bool outcome=false){
   var e=_brokenEmergency;if(e==null)return false;var slots=BrokenSlots();if(key=="broken_arrow_call")slots["recorded_delivery"]=e.CallDelivery??"desperate";else if(key=="broken_arrow_ground_ack")slots["recorded_delivery"]="desperate";if(!TryBrokenLine(e.Caller,key,slots,out var line))return false;slots["broken_arrow_voice"]=RecordedRadioLibrary.Current.BindSelected(line);slots["broken_arrow_text"]=line.Text;
   bool queued=_sink.QueueCallout(role,type,key,slots,_statusNow,95,9,e.CallerId,0,true);if(!queued)return false;
   GroundSpeechPlayback.Plan(e.CallerId,line.Text,new GroundSpeechReceipt{
    Valid=()=>_brokenEmergency==e&&(outcome||!e.Closed)&&((type!=RadioEventType.SupportHandoff&&type!=RadioEventType.GroundSupportAcknowledged)||e.Accepted)&&((key!="broken_arrow_ack"&&key!="broken_arrow_request")||!e.Accepted)&&(role!=RadioRole.Game||_brokenPrimary!=null&&!_brokenPrimary.Closed&&_brokenPrimary.Delivery.KnownSurvivors>0),
    CompletionValid=()=>_brokenEmergency==e&&(outcome||!e.Closed),OnFinished=()=>{if(type==RadioEventType.BrokenArrowCall&&_brokenPrimary!=null){_brokenPrimary.Delivery.ReportDelivery("desperate");_brokenPrimary.Delivery.Report(_statusNow);}heard?.Invoke();},
    Memory=type==RadioEventType.BrokenArrowCall?_brokenPrimary?.SpeechMemory:null,Hail=type==RadioEventType.BrokenArrowCall,Epoch=_brokenPrimary==null?0:_brokenPrimary.SpeechMemory.Epoch,Losses=_brokenPrimary==null?0:_brokenPrimary.Delivery.TotalLosses,
    FinishOnCancel=role==RadioRole.Awacs,ConfirmedDestroyed=role==RadioRole.Game?(Func<bool>)(()=>_brokenPrimary==null||_brokenPrimary.Delivery.KnownSurvivors==0):null});return true;
  }
  void TrackBrokenTargets(Snapshot s,StrategicDefenseInfo b){
   var e=_brokenEmergency;KnownBrokenEnemies(s,_brokenPrimary);AddLocalBrokenReports(s,b);
   foreach(var u in s.UnitLifecycles){if(u.Disabled){e.Killed(u.Id);continue;}if(_brokenKnown.Contains(u.Id)&&!u.IsFriendly&&u.IsGroundVehicle&&GPos.Distance2D(u.Position,b.Position)<=b.CaptureRadiusM+1000)e.Track(u.Id);}
   if(_brokenPrimary!=null)foreach(uint id in _brokenPrimary.Threats.ActiveIds)if(!_brokenPrimary.IndirectSources.Contains(id))e.Track(id);
  }
  void UpdateBrokenArrow(Snapshot s){
   if(!Enabled||!BrokenSettingsReady())return;UpdateBrokenDefenderFacts(s);if(!BrokenPackReady())return;float now=s.Time;var e=_brokenEmergency;
   if(e!=null&&!e.Closed){
    var b=BrokenObjective(s,e.Objective);if(b.Id!=0){TrackBrokenTargets(s,b);bool breach=BrokenBreach(s,b);if(_brokenDefenders.TryGetValue(b.Id,out var currentDefense)){currentDefense.Counts(now,out int defenseStrength,out int defenseLosses,out int ignored);e.DefenderStrength=defenseStrength;e.DefenderLosses=defenseLosses;}e.Observe(true,b.Friendly&&!b.Disabled,s.HasUnitSnapshot&&!breach&&b.ControlKnown&&b.ControlBalance>.65f&&(_brokenPrimary==null||now-_brokenPrimary.LastAttackAt>15),now);}
    if(e.Closed){EndBrokenArrow(s);return;}
    if(!e.CallQueued&&_brokenPrimary!=null&&!_brokenPrimary.Closed){e.CallQueued=QueueBrokenPart("broken_arrow_call",RadioRole.Game,RadioEventType.BrokenArrowCall,()=>e.CallHeardAt=_statusNow);}
    // Receiving a world-wide emergency does not require that this particular player monitored its original ground call.
    bool reportKnown=e.CallHeardAt>=0||e.CallQueued&&((now-e.OpenedAt>=25&&!CanHearHelpRequests())||(_brokenPrimary!=null&&_brokenPrimary.Closed&&now-e.OpenedAt>=3));
    if(!e.Accepted&&!e.AckQueued&&reportKnown){string k=_brokenPrimary!=null&&!_brokenPrimary.Closed?"broken_arrow_ack":"broken_arrow_request";e.AckQueued=QueueBrokenPart(k,RadioRole.Awacs,RadioEventType.BrokenArrowControl,()=>e.AckHeardAt=_statusNow);}
    if(!e.Accepted&&!e.Repeated&&e.AckHeardAt>=0&&now-e.AckHeardAt>=45&&_brokenPrimary!=null&&!_brokenPrimary.Closed&&now-_brokenPrimary.LastAttackAt<15)e.Repeated=QueueBrokenPart("broken_arrow_request",RadioRole.Awacs,RadioEventType.BrokenArrowControl);
    if(!e.HonorQueued&&e.AckHeardAt>=0&&now-e.OpenedAt>=60&&_brokenPrimary!=null&&!_brokenPrimary.Closed&&e.DefenderStrength>=4&&e.DefenderLosses*4>=e.DefenderStrength*3&&b.ControlKnown&&b.ControlBalance<=.15f&&BrokenBreach(s,b))e.HonorQueued=QueueBrokenPart("broken_arrow_honor",RadioRole.Awacs,RadioEventType.BrokenArrowControl);
    if(e.Accepted&&BeginBrokenAcceptance(s))QueueBrokenArrowCas(s,false);return;
   }
   if(now<_nextBrokenAllowed)return;
   foreach(var g in _groups){
    // Any actual defending crew with a complete identity-matched approved bank may declare the objective emergency.
    if(g.Closed||!BrokenCrewReady(g.Callsign)||(g.RecordedThreat!="armor"&&g.RecordedThreat!="ground_armor"))continue;
    StrategicDefenseInfo best=default;float distance=float.PositiveInfinity;
    foreach(var b in s.StrategicDefenses){float d=GPos.Distance2D(g.Position,b.Position);if(b.Friendly&&b.ControlKnown&&b.Capturable&&!b.Disabled&&d<=b.CaptureRadiusM+500&&d<distance){best=b;distance=d;}}
    if(!_brokenEligibility.TryGetValue(g.Id,out var eligibility))_brokenEligibility[g.Id]=eligibility=new BrokenArrowEligibility();
    KnownBrokenEnemies(s,g);if(best.Id!=0)AddLocalBrokenReports(s,best);_brokenDefenders.TryGetValue(best.Id,out var defenders);int strength=0,losses=0,survivors=0;if(defenders!=null)defenders.Counts(now,out strength,out losses,out survivors);
    var facts=new BrokenArrowFacts{Objective=best.Id,Enabled=best.Id!=0&&best.ControlKnown&&best.Capturable&&s.HasUnitSnapshot,Friendly=best.Friendly&&!best.Disabled,Inside=best.Id!=0,KnownBreach=best.Id!=0&&BrokenBreach(s,best),UnderAttack=now-g.LastAttackAt<=12,Control=best.ControlBalance,Strength=strength,Losses=losses,Survivors=g.Delivery.KnownSurvivors>0?survivors:0,DefenderSince=defenders==null?null:defenders.DefenderSince(g.MemberIds,now)};
    if(!eligibility.Observe(facts,now)||_brokenObjectives.Contains(best.Id))continue;
    _brokenObjectives.Add(best.Id);_nextBrokenAllowed=now+300;_brokenEmergency=new BrokenArrowEmergency{Objective=best.Id,ObjectiveName=best.Name,Position=best.Position,CallerId=g.Id,Caller=g.Callsign,CallDelivery=BrokenArrowDeclarationPolicy.Delivery(g.Id,best.Id,g.Delivery.EngagementCombatLosses,strength,losses),DefenderStrength=strength,DefenderLosses=losses,OpenedAt=now,Accepted=g.Accepted&&_activeGroup==g};_brokenPrimary=g;e=_brokenEmergency;TrackBrokenTargets(s,best);CancelCasSupport(g);RemoveQueuedGroundSupport(g.Id);g.Dismissed=g.Resolved=false;g.Pending=!e.Accepted;
    e.CallQueued=QueueBrokenPart("broken_arrow_call",RadioRole.Game,RadioEventType.BrokenArrowCall,()=>e.CallHeardAt=_statusNow);
    if(e.Accepted)e.Cas.Begin(g.Callsign,g.Position);
    _log.LogInfo("Broken Arrow opened: objective="+best.Name+"; caller="+g.Callsign+"; confirmed combat losses="+facts.Losses+"/"+facts.Strength+"; control="+best.ControlBalance+"; native capture range="+best.CaptureRadiusM+"; upgradedExistingTask="+e.Accepted);return;
   }
  }
  bool TryBrokenArrowTransmission(Snapshot s,string text,float now){
   var e=_brokenEmergency;if(e==null||e.Closed||(!SpeechText.Normalize(text).Contains("broken arrow")&&!VoiceIntentParser.ContainsSpokenCallsign(text,e.Caller))||!VoiceIntentParser.ContainsSpokenCallsign(text,_config.EffectivePlayerCallsign)||!VoiceIntentParser.IsGroundSupportAcceptance(text)||VoiceIntentParser.IsGroundSupportDecline(text)||_brokenPrimary==null)return false;
   return AcceptBrokenArrow(s,_brokenPrimary,now);
  }
  bool AcceptBrokenArrow(Snapshot s,GroundSupportGroup g,float now){
   var e=_brokenEmergency;if(e==null||e.Closed||e.CallerId!=g.Id)return false;
   if(e.Accepted){if(BeginBrokenAcceptance(s))QueueBrokenArrowCas(s,true);return true;}
   if(_activeGroup!=null&&_activeGroup!=g){var prior=_activeGroup;CancelCasSupport(prior);prior.Accepted=prior.Pending=false;prior.Dismissed=true;prior.DismissedAt=now;RemoveQueuedGroundSupport(prior.Id);}
   CancelCounterBattery(now,false);CancelLostContactChecks();BeginSupportConversation(now);_activeGroup=g.Closed?null:g;g.Accepted=!g.Closed;g.Pending=g.Dismissed=g.Resolved=false;g.AcceptedAt=now;g.LossesAtAcceptance=g.Delivery.TotalLosses;e.Accepted=true;RemoveQueuedGroundSupport(g.Id);CancelTransmissions(RadioEventType.BrokenArrowControl);
   e.Cas.Begin(g.Callsign,g.Position);if(BeginBrokenAcceptance(s))QueueBrokenArrowCas(s,true);_log.LogInfo("Broken Arrow accepted: "+e.ObjectiveName+"; existing support ownership reused.");return true;
  }
  bool BeginBrokenAcceptance(Snapshot s){
   var e=_brokenEmergency;if(e==null||!e.Accepted||e.Closed)return false;if(e.AcceptanceQueued)return true;
   if(_brokenPrimary==null||_brokenPrimary.Closed){e.AcceptanceQueued=true;return true;}
   if(e.CallHeardAt<0&&RadioNetPanel.CanReceive(RadioRole.Game,RadioEventType.BrokenArrowCall,4))return false;
   if(!QueueBrokenPart("broken_arrow_accept",RadioRole.Awacs,RadioEventType.SupportHandoff,()=>e.AckHeardAt=_statusNow))return false;
   QueueBrokenPart("broken_arrow_ground_ack",RadioRole.Game,RadioEventType.GroundSupportAcknowledged);e.AcceptanceQueued=true;return true;
  }
  bool QueueBrokenArrowCas(Snapshot s,bool force){
   var e=_brokenEmergency;if(e==null||e.Closed||!e.Accepted||!_config.CasBriefings.Value)return false;
   if(!e.Cas.HasSession)e.Cas.Begin(e.Caller,e.Position);e.Cas.FriendlyPosition=_brokenPrimary!=null&&!_brokenPrimary.Closed?(GPos?)_brokenPrimary.Position:null;if(_brokenPrimary==null||_brokenPrimary.Closed)e.Cas.FriendlyCallsign=null;var active=new HashSet<uint>(e.Targets);active.ExceptWith(e.Destroyed);KnownBrokenEnemies(s,_brokenPrimary);e.Cas.Sync(s,active,_brokenKnown,e.Destroyed);CasTrackVisuals.Set(BrokenVisualOwner(e),e.Cas);
   var report=e.Cas.Prepare(s,force);if(report==null||report.Complete)return false;string body=report.Body;
   if(_config.RecordedCasBriefings.Value&&e.Cas.TryRecorded(s,report,_config.EffectivePlayerCallsign,"Overwatch",_config.CasTrackMarkers.Value,out string recorded))body=recorded;
   _queue.RemoveAll(x=>x.SubjectId==e.CallerId&&(x.Type==RadioEventType.CasBriefing||x.Type==RadioEventType.CasProgress));
   bool queued=_sink.QueueCallout(RadioRole.Awacs,report.Initial||force?RadioEventType.CasBriefing:RadioEventType.CasProgress,"cas_report",Slots("callsign",_config.EffectivePlayerCallsign,"awacs","Overwatch","cas_brief",body),s.Time,CommsDirector.VoiceResponsePriority-1,10,e.CallerId,0,true);
   if(queued){e.Cas.Queued(report,s.Time);e.Report=report;string text="";for(int i=_queue.Count-1;i>=0;i--)if(_queue[i].SubjectId==e.CallerId&&(_queue[i].Type==RadioEventType.CasBriefing||_queue[i].Type==RadioEventType.CasProgress)){text=_queue[i].Text;break;}
    GroundSpeechPlayback.Plan(e.CallerId,text,new GroundSpeechReceipt{Valid=()=>_brokenEmergency==e&&!e.Closed&&e.Accepted,OnFinished=()=>e.Cas.Heard(report,_statusNow),FinishOnCancel=true});}
   return queued;
  }
  void UpdateBrokenArrowVisuals(Snapshot s){var e=_brokenEmergency;if(e==null||e.Closed||!e.Accepted)return;GroundSupportHud.Set(true,e.Position,"BROKEN ARROW â€” "+e.ObjectiveName);var friends=new HashSet<uint>();foreach(var u in s.UnitLifecycles)if(u.IsFriendly&&u.IsGroundVehicle&&!u.Disabled&&GPos.Distance2D(u.Position,e.Position)<=2000)friends.Add(u.Id);GroundSupportMapHighlight.Set(friends,"BROKEN ARROW");}
  void EndBrokenArrow(Snapshot s){
   var e=_brokenEmergency;CasTrackVisuals.Clear(BrokenVisualOwner(e));_queue.RemoveAll(x=>x.Type==RadioEventType.BrokenArrowCall||x.Type==RadioEventType.BrokenArrowControl||x.SubjectId==e.CallerId&&(x.Type==RadioEventType.CasBriefing||x.Type==RadioEventType.CasProgress));CancelTransmissions(RadioEventType.BrokenArrowCall);CancelTransmissions(RadioEventType.BrokenArrowControl);
   if(e.Accepted){GroundSupportHud.Set(false,default(GPos),null);GroundSupportMapHighlight.Set(null,null);if(e.Failed){if(_brokenPrimary!=null){_brokenPrimary.Accepted=_brokenPrimary.Pending=false;_brokenPrimary.Dismissed=true;_brokenPrimary.DismissedAt=s.Time;}if(_activeGroup==_brokenPrimary)_activeGroup=null;_output.ShowSubtitle(RadioRole.Awacs,"Broken Arrow: "+e.ObjectiveName+" is no longer in friendly hands. Defense task ended.",10);}
    else{bool reply=_brokenPrimary!=null&&!_brokenPrimary.Closed&&_brokenPrimary.Threats.Count==0;QueueBrokenPart("broken_arrow_complete",RadioRole.Awacs,reply?RadioEventType.CasSupportComplete:RadioEventType.BrokenArrowControl,outcome:true);if(reply)ResolveThreat(_brokenPrimary,s.Time);}}
   _log.LogInfo("Broken Arrow ended: "+e.ObjectiveName+"; failed="+e.Failed+"; confirmedTargets="+e.Destroyed.Count+"/"+e.Targets.Count);
  }
 }
}
