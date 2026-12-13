using System;using System.Collections.Generic;using System.Text.RegularExpressions;using RadioChatter.Game;
namespace RadioChatter.Comms {
 internal interface INavalHitSink {bool NavalHitAckFor(string caller);bool NavalHitAudible{get;}}
 internal interface INavalCalloutSink {
  bool NavalEnabled{get;}bool NavalIdle{get;}bool OtherTaskActive{get;}
  bool NavalSend(NavalSession ship,string key,RadioEventType type,int priority,Func<bool> valid,Action finished=null,bool controller=false);
  bool NavalBrief(NavalSession ship,CasReport report,Func<bool> valid,Action finished);
  void NavalCancelSpeech(uint id);void NavalUnable(string reason=null);void NavalSwitchTask();
 }
 internal sealed class NavalSession {
  internal float LastSupportAcknowledgedAt = float.NegativeInfinity;
  internal bool NoTargetsHeard;internal Func<bool> CrewSpeechValid;internal float CrewSpeechUntil,LastBraceQueuedAt=float.NegativeInfinity;internal int CrewSpeechToken;internal uint HeardMissileHits,AckedMissileHits;internal int HitAckSequence;internal bool HitAckPending,HitOffNet;internal float HitReportFinishedAt=float.NegativeInfinity,LastHitAckAt=float.NegativeInfinity,HitAckQueuedAt;internal uint ReportedMissileHits;internal bool HitPending;internal float HitQueuedAt;internal float OfferHeardAt=float.NegativeInfinity;internal float GqQueuedUntil,LastHitReport=float.NegativeInfinity;internal int GunVariant;internal bool LossStarted,LossAnnounced,SinkingAttempted,SinkingHeard,WasAccepted,SearchWarningDone;internal uint Id;internal string Callsign;internal bool Small,Pending,Accepted,Resolved,Closed,Advertised,GqIssued,AcceptHeard,AckHeard,CompleteHeard,StatusAsked;internal int Peak,LastStage=-1,Relays,LossStep=-1;internal float LastAttackSeen=float.NegativeInfinity,FirstAttack=float.NaN,RequestAt=float.NegativeInfinity,RelayAt=float.NegativeInfinity,LastRoutine=float.NegativeInfinity,WarningAt=float.NegativeInfinity,LossDue,ActionAt,StatusDue=float.PositiveInfinity;internal bool ActionPending,CompletionQueued;internal uint LastContact,LastFire,LastMissile;internal readonly HashSet<uint> BraceMissiles=new HashSet<uint>();internal readonly Queue<uint> BraceOrder=new Queue<uint>();internal readonly HashSet<string> Heard=new HashSet<string>();internal readonly HashSet<uint> Attackers=new HashSet<uint>();internal readonly CasBriefingSession Cas=new CasBriefingSession();
 }
 internal sealed class NavalTestCoordinator {
  private readonly NavalAmmoExchange _ammunition=new NavalAmmoExchange();private readonly NavalConditionExchange _conditions=new NavalConditionExchange();private readonly INavalCalloutSink _sink;private readonly NavalEvidence _facts;internal readonly List<NavalSession> Ships=new List<NavalSession>();private Snapshot _world;private float _now,_lastTime,_nextAmbient;private int _epoch,_generation;private readonly Dictionary<uint,float> _lastSeen=new Dictionary<uint,float>();
  internal NavalTestCoordinator(INavalCalloutSink sink,NavalEvidence facts=null){_sink=sink;_facts=facts??NavalEvidence.Current;_epoch=_facts.Epoch;}
  internal bool ActiveTask{get{foreach(var g in Ships)if(g.Accepted&&!g.Closed&&!g.Resolved)return true;return false;}}
  internal void ReleaseForSwitch(){foreach(var g in Ships)if(g.Accepted){g.Accepted=false;g.Pending=Alive(g)&&!ThreatsDown(g);g.Closed=false;g.ActionPending=false;_sink.NavalCancelSpeech(g.Id);CasTrackVisuals.Clear(Owner(g));NavalAssistVisuals.Labels.RemoveAll(x=>x.Id==g.Id);}}
  internal void Reset(){_ammunition.Reset();_conditions.Reset();_generation++;foreach(var g in Ships)CasTrackVisuals.Clear(Owner(g));Ships.Clear();NavalAssistVisuals.Labels.Clear();_lastSeen.Clear();_nextAmbient=_lastTime=0;_epoch=_facts.Epoch;}
  private static string Owner(NavalSession g)=>"naval:"+g.Id;
  private bool Alive(NavalSession g)=>_facts.Alive(g.Id,_now)&&_lastSeen.TryGetValue(g.Id,out var at)&&_now-at<=3;
  private bool Dead(NavalSession g)=>_facts.Dead.Contains(g.Id)||_facts.Ships.TryGetValue(g.Id,out var f)&&f.Disabled&&!float.IsNegativeInfinity(f.FounderingAt);
  private bool AttackLive(NavalShipFact f){if(_now<f.LastAttack||_now-f.LastAttack>20)return false;foreach(var a in f.Attackers)if(_now-a.Value<=20&&!_facts.Dead.Contains(a.Key))return true;return false;}
  private bool ThreatsDown(NavalSession g){if(g.Attackers.Count==0)return false;foreach(uint id in g.Attackers)if(!_facts.Dead.Contains(id))return false;return !_facts.Ships.TryGetValue(g.Id,out var f)||!_facts.MissileLive(f,_now);}
  private bool OutboundTarget(uint id){foreach(var u in _world.UnitLifecycles)if(u.Id==id)return !u.IsFriendly&&!u.Disabled&&!_facts.Dead.Contains(id);return false;}
  private bool Action(NavalSession g,string key,RadioEventType type,int priority,Func<bool> valid,Action finished=null,bool controller=false){int generation=_generation;return _sink.NavalSend(g,key,type,priority,()=>generation==_generation&&valid(),()=>{if(generation==_generation)finished?.Invoke();},controller);}
  internal void Update(Snapshot world){
   if(world==null||!world.InMission){Reset();return;}_world=world;_now=world.Time;if(_now<_lastTime||_epoch!=_facts.Epoch)Reset();_lastTime=_now;_epoch=_facts.Epoch;
   foreach(var u in world.UnitLifecycles)if(u.IsShip&&u.IsFriendly){string name=FriendlyTacticalRegistry.Current.AirCallsign(u.Id);if(!NavalRoster.Supports(name))continue;_lastSeen[u.Id]=_now;if(!Ships.Exists(g=>g.Id==u.Id)&&!Ships.Exists(g=>g.Callsign==name))Ships.Add(new NavalSession{Id=u.Id,Callsign=name,Small=NavalRoster.Small(name)});}
   NavalAssistVisuals.Labels.Clear();
   foreach(var g in Ships){
    if(!_facts.Ships.TryGetValue(g.Id,out var f))continue;
    if(!g.Accepted&&AttackLive(f)&&f.LastAttack-g.LastAttackSeen>60&&!Dead(g)){
     g.Closed=g.Resolved=g.Advertised=g.CompletionQueued=g.AcceptHeard=g.AckHeard=g.CompleteHeard=g.StatusAsked=g.NoTargetsHeard=false;g.LastHitReport=float.NegativeInfinity;g.Peak=0;g.LastStage=-1;g.FirstAttack=float.NaN;g.Heard.Clear();g.Attackers.Clear();g.Relays=0;g.Cas.Reset();g.StatusDue=float.PositiveInfinity;g.OfferHeardAt=float.NegativeInfinity;
    }
    if(AttackLive(f))g.LastAttackSeen=f.LastAttack;
    if(Dead(g)){CasTrackVisuals.Clear(Owner(g));if((world.Player.Valid||MultiplayerRadio.Host)&&_sink.NavalEnabled)ConfirmedLoss(g);continue;}
    if((world.Player.Valid||MultiplayerRadio.Host)&&_sink.NavalEnabled&&Alive(g)){MissileHitReport(g,f);MissileHitAcknowledgement(g);_conditions.Tick(_sink,g,f,_now,()=>Alive(g));_ammunition.Tick(_sink,g,f,_now,()=>Alive(g));}
    if(g.Closed)continue;
    if(g.ActionPending&&_now-g.ActionAt>35){g.ActionPending=false;g.CompletionQueued=false;g.LossDue=_now;if(g.Resolved)g.StatusDue=_now+2;}
    if(g.Accepted&&!g.Resolved&&Alive(g)&&!ThreatsDown(g))NavalAssistVisuals.Labels.Add(new FriendlySupportLabel{Id=g.Id,Callsign=g.Callsign,Position=f.Position});
    foreach(var pair in f.Attackers)if(_now-pair.Value<=30&&!_facts.Dead.Contains(pair.Key))g.Attackers.Add(pair.Key);
    if(AttackLive(f)){
     if(float.IsNaN(g.FirstAttack))g.FirstAttack=_now;
     int stage=f.Damage>=.7f?2:f.Damage>=.35f?1:0;g.Peak=Math.Max(g.Peak,stage);
     if(!g.Accepted&&!g.Resolved&&Alive(g))g.Pending=true;
    }
    if((world.Player.Valid||MultiplayerRadio.Host)&&_sink.NavalEnabled&&!g.Small&&Alive(g)&&f.ImpactLikely&&_facts.MissileLive(f,_now)&&_now-g.LastBraceQueuedAt>=8&&!g.BraceMissiles.Contains(f.Missile)){
     uint incoming=f.Missile;
     if(Action(g,"brace",RadioEventType.NavalBrace,100,()=>Alive(g)&&_facts.MissileLive(f,_now)&&f.Missile==incoming&&f.ImpactLikely)){
      g.LastBraceQueuedAt=_now;g.BraceMissiles.Add(incoming);g.BraceOrder.Enqueue(incoming);while(g.BraceOrder.Count>64)g.BraceMissiles.Remove(g.BraceOrder.Dequeue());g.LastMissile=incoming;g.WarningAt=_now;
     }
    }
    if(g.Accepted&&!g.Resolved){
     foreach(uint id in g.Attackers)if(_facts.Dead.Contains(id))g.Cas.MarkDestroyed(id);
     g.Cas.FriendlyPosition=f.Position;g.Cas.Sync(world,g.Attackers,null,_facts.Dead);
     if(!Alive(g)){CasTrackVisuals.Clear(Owner(g));if(g.LossStep<0){g.LossStep=0;g.LossDue=_now+2;_sink.NavalCancelSpeech(g.Id);}if((world.Player.Valid||MultiplayerRadio.Host)&&_sink.NavalEnabled)Loss(g);continue;}
     if(g.LossStep>=0){g.LossStep=-1;g.ActionPending=false;}
     CasTrackVisuals.Set(Owner(g),g.Cas);
     if((world.Player.Valid||MultiplayerRadio.Host)&&_sink.NavalEnabled){
      if(ThreatsDown(g)){Complete(g);continue;}
      if(!g.AcceptHeard||!g.AckHeard){AcceptReply(g);continue;}
      // The complete Command exchange finishes before the target briefing begins.
      if(!HasCurrentTargets(g)){ExplainUnconfirmedTargets(g);continue;}
      var report=g.Cas.Prepare(world);if(report!=null){report.AddressGround=false;int generation=_generation;if(_sink.NavalBrief(g,report,()=>generation==_generation&&g.Accepted&&!g.Resolved&&Alive(g)&&g.Cas.Revision==report.Revision,()=>g.Cas.Heard(report,_now)))g.Cas.Queued(report,_now);}
      if(!g.AckHeard)AcceptReply(g);
     }
    }
    if(!(world.Player.Valid||MultiplayerRadio.Host)||!_sink.NavalEnabled)continue;
    if(g.Resolved){if(_now>=g.StatusDue&&!g.ActionPending&&Alive(g))PostStatus(g);continue;}
    if(!Alive(g))continue;
    if(_facts.MissileLive(f,_now)&&_now-g.WarningAt>=25&&g.LastMissile!=f.Missile){
     uint missile=f.Missile;string key=f.AntiShip?"vampire":"missile";
     if(Action(g,key,RadioEventType.NavalWarning,90,()=>Alive(g)&&_facts.MissileLive(f,_now)&&f.Missile==missile,()=>{if(!g.Small&&!g.GqIssued&&_now>=g.GqQueuedUntil)Action(g,"gq",RadioEventType.NavalIntercom,55,()=>Alive(g));})){g.WarningAt=_now;g.LastMissile=missile;}
    }
    if(g.Pending&&!g.Accepted&&AttackLive(f)&&!DeckRoutineHold(g,f)&&_now-g.FirstAttack>=4&&(_now-g.RequestAt>=35||g.Peak>g.LastStage&&_now-g.RequestAt>=8)){
     int stage=g.Peak;bool surfaceCombatant=false;string kind="surface";float latest=float.NegativeInfinity;foreach(var pair in f.Attackers)if(pair.Value>latest){latest=pair.Value;surfaceCombatant=f.SurfaceCombatants.Contains(pair.Key);if(f.Kinds.TryGetValue(pair.Key,out var k))kind=k;}
     string key=NavalRoster.SelectHelp(g,kind,stage,surfaceCombatant);
     if(key!=null&&!g.Heard.Contains(key)&&stage>=g.LastStage&&Action(g,key,RadioEventType.NavalRequest,stage>=2?90:stage==1?70:50,()=>Alive(g)&&g.Pending&&!g.Accepted&&AttackLive(f)&&g.Peak==stage,()=>{g.Heard.Add(key);g.OfferHeardAt=_now;})){g.RequestAt=_now;g.LastStage=stage;g.Advertised=true;}
    }
    if(g.Advertised&&g.Pending&&!g.Accepted&&AttackLive(f)&&!DeckRoutineHold(g,f)&&g.Relays<2&&_now-g.RequestAt>=3&&_now-g.RelayAt>=75){if(Action(g,"ow_coordinate",RadioEventType.NavalCoordination,65,()=>Alive(g)&&g.Pending&&!g.Accepted&&AttackLive(f),()=>g.OfferHeardAt=_now,true)){g.Relays++;g.RelayAt=_now;}}
    if(g.Pending&&!g.Accepted&&(ThreatsDown(g)||!AttackLive(f)&&_now-f.LastAttack>60&&_now-g.OfferHeardAt>90)){g.Pending=false;g.Advertised=false;}
    if(g.Accepted&&!g.ActionPending&&_sink.NavalIdle&&_now-f.LastHit<=2&&_now-g.LastHitReport>=90&&_now-g.RequestAt>12&&Action(g,"hit",RadioEventType.NavalReply,55,()=>Alive(g)&&_now-f.LastHit<=5,()=>{g.HeardMissileHits++;g.HitReportFinishedAt=_now;}))g.LastHitReport=_now;
    if(!g.Accepted&&!g.Pending&&_now>=_nextAmbient&&_sink.NavalIdle)Routine(g,f);
   }
  }
  private void MissileHitReport(NavalSession g,NavalShipFact f){
   if(g.HitPending&&g.HitOffNet&&_now-g.HitQueuedAt>=8){g.HitPending=false;g.HeardMissileHits++;g.HitReportFinishedAt=_now;}
   if(g.HitPending&&_now-g.HitQueuedAt>15)g.HitPending=false;
   if(g.HitPending||f.MissileHitSerial==g.ReportedMissileHits||_now<f.LastMissileHit||_now-f.LastMissileHit>12)return;
   float occurred=f.LastMissileHit;uint serial=f.MissileHitSerial;int generation=_generation;
   bool offNet=_sink is INavalHitSink receiver&&!receiver.NavalHitAudible;
   if(offNet||Action(g,"hit",RadioEventType.NavalDamage,85,()=>Alive(g)&&_now>=occurred&&_now-occurred<=12,()=>{if(generation==_generation){g.HitPending=false;g.HeardMissileHits++;g.HitReportFinishedAt=_now;}})){g.HitOffNet=offNet;g.ReportedMissileHits=serial;g.HitPending=true;g.HitQueuedAt=_now;g.LastHitReport=_now;}
  }
  private void MissileHitAcknowledgement(NavalSession g){
   if(g.HitAckPending&&_now-g.HitAckQueuedAt>25){g.HitAckPending=false;g.HitAckSequence++;}
   if(g.HitPending||g.HitAckPending||g.HeardMissileHits<=g.AckedMissileHits||_now-g.HitReportFinishedAt>20||_now-g.LastHitAckAt<30||!(_sink is INavalHitSink receiver)||!receiver.NavalHitAckFor(g.Callsign))return;
   uint serial=g.HeardMissileHits;int sequence=++g.HitAckSequence;
   if(Action(g,"ow_hit",RadioEventType.NavalIntercom,45,()=>Alive(g)&&g.HitAckSequence==sequence&&g.HeardMissileHits>=serial&&_now-g.HitReportFinishedAt<=20,()=>{g.HitAckPending=false;g.AckedMissileHits=g.HeardMissileHits;g.LastHitAckAt=_now;},true)){g.HitAckPending=true;g.HitAckQueuedAt=_now;}
  }
  private bool DeckRoutineHold(NavalSession g,NavalShipFact fact)=>g.Peak<2&&_world.Player.Grounded&&GPos.Distance2D(_world.Player.Position,fact.Position)<2500;
  private void Routine(NavalSession g,NavalShipFact f){
   bool fire=_now-f.FireAt<=4&&f.FireTarget!=0&&f.FireTarget!=g.LastFire;uint id=fire?f.FireTarget:f.Contact;string kind=fire?f.FireKind:f.ContactKind;
   if((kind!="surface"&&kind!="air")||!OutboundTarget(id)||!fire&&(_now-f.ContactAt>10||id==g.LastContact)||_now-g.LastRoutine<90)return;
   string key=(fire?"engaging_":"contact_")+kind;
   if(Action(g,key,RadioEventType.NavalContact,10,()=>Alive(g)&&OutboundTarget(id)&&(fire?_now-f.FireAt<=4:_now-f.ContactAt<=10),()=>{if(fire)g.LastFire=id;else g.LastContact=id;})){_nextAmbient=_now+25;g.LastRoutine=_now;}
  }
  private void Complete(NavalSession g){
   CasTrackVisuals.Clear(Owner(g));NavalAssistVisuals.Labels.RemoveAll(x=>x.Id==g.Id);if(g.ActionPending)return;
   if(!g.CompleteHeard){if(Action(g,"ow_complete",RadioEventType.NavalReply,65,()=>Alive(g)&&g.Accepted&&ThreatsDown(g)&&!g.CompleteHeard,()=>{g.CompleteHeard=true;g.ActionPending=false;Complete(g);},true)){g.ActionPending=true;g.ActionAt=_now;}return;}
   string key=g.Peak>=2?"thanks_critical":g.Peak==1?"thanks_urgent":"thanks_calm";
   if(Action(g,key,RadioEventType.NavalReply,60,()=>Alive(g)&&g.Accepted&&!g.Resolved&&ThreatsDown(g),()=>{g.Resolved=true;g.Accepted=false;g.ActionPending=false;g.StatusDue=_now+4;})){g.ActionPending=true;g.ActionAt=_now;}
  }
  private void PostStatus(NavalSession g){
   if(g.ActionPending)return;
   if(!g.StatusAsked){if(Action(g,"ow_status",RadioEventType.NavalReply,55,()=>Alive(g)&&g.Resolved&&!g.StatusAsked,()=>{g.StatusAsked=true;g.ActionPending=false;PostStatus(g);},true)){g.ActionPending=true;g.ActionAt=_now;}return;}
   string key=g.Peak>0?"status_damaged":"status";
   if(Action(g,key,RadioEventType.NavalReply,50,()=>Alive(g)&&g.Resolved&&!g.Closed,()=>{g.ActionPending=false;g.StatusDue=float.PositiveInfinity;g.Closed=true;})){g.ActionPending=true;g.ActionAt=_now;}
  }
  private void ConfirmedLoss(NavalSession g){
   if(!g.LossStarted){g.LossStarted=true;g.Closed=false;g.WasAccepted=g.Accepted;g.Accepted=g.Pending=false;g.ActionPending=false;g.LossDue=_now+.8f;_sink.NavalCancelSpeech(g.Id);NavalAssistVisuals.Labels.RemoveAll(x=>x.Id==g.Id);return;}
   if(g.Closed||_now<g.LossDue)return;
   if(g.ActionPending){if(_now-g.ActionAt<35)return;g.ActionPending=false;}
   if(!g.SinkingAttempted){g.SinkingAttempted=true;if(_facts.SinkingTransmission(g.Id,_now)&&Action(g,NavalRoster.Lifeboats(g.Callsign)&&(g.Id&1)==0?"sinking_lifeboats":"sinking",RadioEventType.NavalReply,90,()=>Dead(g)&&_facts.SinkingTransmission(g.Id,_now)&&!g.SinkingHeard,()=>{g.SinkingHeard=true;g.ActionPending=false;g.LossDue=_now+.6f;})){g.ActionPending=true;g.ActionAt=_now;return;}}
   if(!g.LossAnnounced){string key=g.SinkingHeard?"ow_search":g.WasAccepted?"ow_cancel":"ow_lost";
    if(Action(g,key,key=="ow_cancel"?RadioEventType.NavalReply:RadioEventType.NavalCoordination,75,()=>Dead(g)&&!g.LossAnnounced,()=>{g.LossAnnounced=true;g.ActionPending=false;g.LossDue=_now+1;if(!g.SinkingHeard)g.Closed=true;},true)){g.ActionPending=true;g.ActionAt=_now;}return;}
   bool danger=false;if(g.SinkingHeard&&_facts.Ships.TryGetValue(g.Id,out var fact))foreach(var c in _world.Contacts)if(c.Observed&&g.Attackers.Contains(c.Id)&&!_facts.Dead.Contains(c.Id)&&GPos.Distance2D(c.Position,fact.Position)<10000){danger=true;break;}
   if(danger&&!g.SearchWarningDone){if(Action(g,"ow_search_warning",RadioEventType.NavalCoordination,65,()=>Dead(g)&&!g.SearchWarningDone,()=>{g.SearchWarningDone=true;g.ActionPending=false;g.Closed=true;},true)){g.ActionPending=true;g.ActionAt=_now;}return;}
   g.Closed=true;
  }
  private void Loss(NavalSession g){
   if(Dead(g)&&g.LossStep<3){if(g.ActionPending)_sink.NavalCancelSpeech(g.Id);g.ActionPending=false;g.LossStep=3;g.LossDue=_now;}
   if(g.ActionPending||_now<g.LossDue)return;int step=g.LossStep;string key=step==0?"ow_status":step==1?"ow_radio":step==2?"ow_other":Dead(g)?"ow_cancel":"ow_negative";
   if(Action(g,key,RadioEventType.NavalReply,65,()=>g.Accepted&&!g.Resolved&&!Alive(g)&&g.LossStep==step,()=>{g.ActionPending=false;if(step>=3){g.Closed=true;g.Accepted=false;g.Pending=false;CasTrackVisuals.Clear(Owner(g));}else{g.LossStep=step+1;g.LossDue=_now+5;}},true)){g.ActionPending=true;g.ActionAt=_now;}
  }
  internal static bool HasCurrentTargets(NavalSession ship){foreach(var target in ship.Cas.Targets)if(!target.Destroyed&&!target.Lost)return true;return false;}
  void ExplainUnconfirmedTargets(NavalSession ship){
   if(ship.NoTargetsHeard||ship.ActionPending)return;
   if(Action(ship,"ow_no_targets",RadioEventType.NavalReply,70,()=>ship.Accepted&&Alive(ship)&&!HasCurrentTargets(ship),()=>{ship.NoTargetsHeard=true;ship.ActionPending=false;},true)){ship.ActionPending=true;ship.ActionAt=_now;}
  }
  private void AcceptReply(NavalSession g){
   if(g.ActionPending||g.AckHeard)return;
   if(!g.AcceptHeard){if(Action(g,"ow_handoff",RadioEventType.NavalReply,80,()=>g.Accepted&&Alive(g)&&!g.AcceptHeard,()=>{g.AcceptHeard=true;g.ActionPending=false;AcceptReply(g);},true)){g.ActionPending=true;g.ActionAt=_now;}return;}
   string key=g.Peak>=2?"ack_critical":g.Peak==1?"ack_urgent":"ack_calm";
   if(Action(g,key,RadioEventType.NavalSupportAcknowledged,75,()=>g.Accepted&&Alive(g)&&!g.AckHeard,()=>{g.AckHeard=true;g.LastSupportAcknowledgedAt=_now;g.ActionPending=false;})){g.ActionPending=true;g.ActionAt=_now;}
  }
  internal bool Handle(string text,string player){
   if(!_sink.NavalEnabled||_world==null||!_world.Player.Valid)return false;
   // Voice commands are drained before UpdateNaval. The shared snapshot and native
   // ship facts already have this poll's time, while _now still has the last poll.
   // Refresh the command clock before checking Alive; do not extend stale evidence.
   if(_world.Time<_lastTime||_epoch!=_facts.Epoch)return false;
   _now=_world.Time;
   string normalized=(text??"").ToLowerInvariant();NavalSession named=null;foreach(var g in Ships)if(VoiceIntentParser.ContainsSpokenCallsign(text,g.Callsign)){named=g;break;}
   if(ActiveTask&&Regex.IsMatch(normalized,@"\b(cancel|abort)\b.*\b(task|assist|support)\b")){
    foreach(var g in Ships)if(g.Accepted&&(named==null||named==g)){g.Accepted=false;g.Pending=false;g.Closed=true;_sink.NavalCancelSpeech(g.Id);CasTrackVisuals.Clear(Owner(g));NavalAssistVisuals.Labels.RemoveAll(x=>x.Id==g.Id);Action(g,"ow_task_cancel",RadioEventType.NavalReply,70,()=>true,null,true);return true;}
   }
   if(named==null)return false;
   if(normalized.Contains("status")||normalized.Contains("radio check")||normalized.Contains("are you okay")){
    var statusShip=named;
    if(!Alive(statusShip)){if(statusShip.Accepted&&statusShip.LossStep<0){statusShip.LossStep=0;statusShip.LossDue=_now;}else _sink.NavalUnable();return true;}
    Action(statusShip,"ow_status",RadioEventType.NavalReply,65,()=>Alive(statusShip),()=>Action(statusShip,statusShip.Peak>0?"status_damaged":"status",RadioEventType.NavalReply,60,()=>Alive(statusShip)),true);return true;
   }
   if(named.Accepted&&(normalized.Contains("send targets")||normalized.Contains("brief")||normalized.Contains("vector")||normalized.Contains("picture"))){if(!HasCurrentTargets(named)){named.NoTargetsHeard=false;ExplainUnconfirmedTargets(named);return true;}var report=named.Cas.Prepare(_world,true);if(report!=null){report.AddressGround=false;_sink.NavalBrief(named,report,()=>named.Accepted&&Alive(named)&&named.Cas.Revision==report.Revision,()=>named.Cas.Heard(report,_now));}else _sink.NavalUnable();return true;}
   if(VoiceIntentParser.IsGroundSupportDecline(text)){named.Pending=false;named.Closed=true;_sink.NavalCancelSpeech(named.Id);Action(named,"ow_task_cancel",RadioEventType.NavalReply,65,()=>true,null,true);return true;}
   if(!VoiceIntentParser.IsGroundSupportAcceptance(text)||!VoiceIntentParser.ContainsSpokenCallsign(text,player))return true;
   if(!Alive(named)){if(Dead(named))Action(named,"ow_lost",RadioEventType.NavalReply,75,()=>Dead(named),null,true);else _sink.NavalUnable("contact-unavailable: "+named.Callsign);return true;}
   if(named.Closed||!named.Pending&&!named.Accepted){_sink.NavalUnable((ThreatsDown(named)?"threats-neutralized: ":"request-expired: ")+named.Callsign);return true;}
   if(!named.Accepted){if(_sink.OtherTaskActive)_sink.NavalSwitchTask();if(ActiveTask)ReleaseForSwitch();}
   var g2=named;bool fresh=!g2.Accepted;g2.Accepted=true;g2.Pending=false;if(fresh)g2.Cas.Begin(g2.Callsign,_facts.Ships[g2.Id].Position);g2.Cas.Sync(_world,g2.Attackers,null,_facts.Dead);_sink.NavalCancelSpeech(g2.Id);
   if(fresh){g2.AcceptHeard=g2.AckHeard=g2.NoTargetsHeard=false;g2.ActionPending=false;}AcceptReply(g2);
   return true;
  }
 }
}
