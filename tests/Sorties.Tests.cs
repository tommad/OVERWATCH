// Simulated Unity, configuration, recording lookup, audio device and UI.
// Both ATC controllers, native traffic adapter, radio admission, mission
// contracts, PTT and voice ordering come directly from the plugin.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Overwatch.Game;
using Overwatch.Audio;
using UnityEngine;

namespace Overwatch.Speech {
 internal enum VoiceIntentKind { ReportGoAround, ReportFieldInSight, ReportRunwayVacated }
}
namespace Overwatch.Audio {
 internal class ProductionCast {
  internal static ProductionCast Current=new ProductionCast();
  internal string TowerStation;
  internal string TowerVoice(string field)=>field;
 }
 internal static class VoicePoolPolicy {internal const string Prefix="recorded:";}
}
namespace Overwatch.Comms {
 internal enum VoiceStation { Awacs,Tower }
 internal enum TowerDepartureMode {None,Conventional,Vertical}
 internal class Config {
  internal class Flag {internal bool Value=true;}
  internal Flag PlayerWeaponCalls=new Flag(), PlayerDefensiveCalls=new Flag(),PlayerEjectionCalls=new Flag(),
    PlayerAcknowledgements=new Flag(),RadioNetsEnabled=new Flag(),IndependentRadioNets=new Flag(),
    ReducedRadioCongestion=new Flag(),ProceduralTower=new Flag(),RecordedRadioEnabled=new Flag(),
    LandingCalls=new Flag(),TakeoffCalls=new Flag();
  internal class Stations {internal string Value="*";}
  internal Stations ProceduralTowerStations=new Stations();
  internal string EffectivePlayerCallsign="Falcon 1-1";
  internal bool RadioCommandsAvailable=true;
 }
 internal static class FriendlyFireTypes {internal static bool Speech(RadioEventType t)=>false;}
 internal static class EasterConversation {internal static bool PriorityBroadcast(RadioEventType t)=>false;}
 internal static class TowerIncidentPlayback {internal static bool IsIncident(RadioEventType t)=>false;}
 internal static class TowerProcedureCoverage {internal static bool Ready(AirbaseInfo h,string c)=>true;}
 internal static class TowerVoiceStation {internal static bool Supports(AirbaseInfo b)=>true;internal static string Select(Snapshot s,int i)=>"Maris";}
 internal static class TowerRadioNames {internal static string Spoken(string s)=>s;}
 internal static class RadioText {
  internal static string SpeakRunway(string s)=>s;
  internal static string RunwayReference(string s)=>s;
 }
 internal class GroundSpeechReceipt {internal string SpeakerStation;internal bool SilentOnDestroyed;internal Func<bool> Valid;}
 internal static class GroundSpeechPlayback {internal static void Plan(int i,string s,GroundSpeechReceipt r){}}
 internal class RecordedRadioLibrary {
  internal static RecordedRadioLibrary Current=new RecordedRadioLibrary();
  internal class Line {internal string Text;}
  internal bool HasMatching(string v,string k,Dictionary<string,string> slots)=>true;
  internal bool TryPick(string v,string k,Dictionary<string,string> slots,out Line line){line=new Line{Text=k};return true;}
  internal string BindSelected(Line l)=>l.Text;
 }
 internal class TowerControlWorld {
  internal class SiteInfo {internal int Id;internal string Name,Parent;}
  internal static bool Available;
  internal bool Approach;
  internal SiteInfo Site;
  internal static TowerControlWorld Current,Layout;
  internal SiteInfo Find(string name)=>null;
 }
 internal static class TowerAirspacePolicy {internal static string ApproachName(string n)=>n;}
 internal static partial class MultiplayerRadio {
  internal static void Connect(bool host){
   ResetTowerTraffic();Host=host;Active=true;ClientSynchronized=!host;
  }
  internal static void CheckLateReplies(){
   Connect(false);
   for(uint i=1;i<=200;i++){
    Time.unscaledTime=i*.55f;
    var request=new TowerTrafficRequest{Aircraft=42,Field="Maris"};
    QueryTowerTraffic(request);
    if(i>1){
     bool allowed=i%2==1;
     Reply(i-1,allowed);
     if(i>2)Reply(i-2,!allowed);
     if((QueryTowerTraffic(request)?.Takeoff==true)!=allowed)throw new Exception("Stale or missing authority on poll "+i);
    }
    if(TowerSentAt.Count>17)throw new Exception("Unbounded tower reply history");
   }
   ReleaseTowerTraffic();Reply(200,true);
   if(_localTowerAdvice!=null)throw new Exception("Late reply after disconnect");
  }
 }
 internal sealed partial class CommsDirector {
  internal const int VoiceResponsePriority=60,BattlefieldChatterPriority=10,DuplicateWindowSeconds=60;
  readonly Config _config=new Config();
  readonly TransmissionQueue _queue=new TransmissionQueue(60);
  bool _approachContact,_takeoffClearanceAnnounced,_finalAnnounced,_approachAnnounced,_landedAnnounced;
  bool _airborneAnnounced,_awaitingAwacsCheckIn,_checkedInThisSortie,_homeAirbaseIsCarrier;
  float _arrivalVisualUntil;
  int _homeAirbaseInstanceId;
  class Boundary {
   internal int Scene,Step;
   internal float NextTurn;
   internal bool UnderAttack,Engaging;
   internal string Delivery;
   internal TowerDepartureMode Mode;
   internal bool Matches(Snapshot s,AirbaseInfo b)=>false;
   internal void Clear(){}
   internal bool ShouldHoldAwacs(float n,bool urgent)=>false;
   internal void HoldAwacs(PendingTransmission t){throw new Exception("unexpected startup hold");}
   internal bool HasAudioWork(RadioRole r)=>false;
   internal void LogInfo(string s){}
   internal void LogDebug(string s){throw new Exception(s);}
   internal void NoteTakeoffClearanceQueued(float n){}
   internal void ShowSubtitle(RadioRole r,string text,int seconds){}
   internal string Render(string k,Dictionary<string,string> slots)=>k;
  }
  readonly Boundary _log=new Boundary(),_startupGate=new Boundary(),_output=new Boundary(),
   _phrases=new Boundary(),_easter=new Boundary(),_towerReplyContext=new Boundary();
  Boundary _departureMode,_plannedRoutine;
  bool RequestDrivenComms()=>true;
  bool ApproachOwnsArrival(Snapshot s)=>false;
  bool ApproachDestination(Snapshot s,out AirbaseInfo h){h=default;return false;}
  bool TryDepartureModeField(Snapshot s,out AirbaseInfo h){h=default;return false;}
  TowerDepartureMode SelectedDepartureMode(Snapshot s,AirbaseInfo h)=>TowerDepartureMode.None;
  void LeaveApproachArrival(){_approachContact=false;}
  bool LocalTowerOffline()=>false;
  float CalculateDisplaySeconds(string text,float d)=>d;
  void QueueVoiceResponse(RadioRole r,RadioEventType t,string k,Dictionary<string,string> slots,float n){throw new Exception(k);}
  string PrepareRecorded(RadioRole r,RadioEventType t,string k,Dictionary<string,string> slots,int i,ref string text)=>k;
  Dictionary<string,string> VoiceSlots(string c)=>new Dictionary<string,string>();
  void CancelTransmissions(RadioEventType t)=>_queue.RemoveAll(x=>x.Type==t);
  bool HasQueuedTransmission(RadioRole r)=>Enumerable.Range(0,_queue.Count).Any(i=>_queue[i].Role==r);

  internal void Tick(Snapshot s){
   Time.unscaledTime=s.Time;
   UpdateRadioCongestion(s);UpdateProcedure(s);
  }
  internal void Request(Snapshot s,bool landing=false)=>RespondProcedure(s,_config.EffectivePlayerCallsign,!s.Player.Grounded,landing);
  internal void Combat(Snapshot s,bool separate){
   _config.IndependentRadioNets.Value=separate;
   if(!QueueText(RadioRole.Awacs,RadioEventType.MissileThreat,"missile",s.Time,99,5,0,true))
    throw new Exception("urgent combat call rejected");
  }
  internal void Hear(Snapshot s,string expected){
   string actual=_queue.TrySelectNext(s.Time,null,null,null,out var t)?t.Text:null;
   if(actual!=expected)throw new Exception("t="+s.Time+" expected "+(expected??"silence")+", got "+(actual??"silence"));
  }
 }
 public static class SortieTests {
  static void Require(bool condition,string what){if(!condition)throw new Exception(what);}
  static void Flight(bool carrier,bool separate,bool loseSurface,bool divert,int serial){
   MultiplayerRadio.Connect(true);
   UnitRegistry.allUnits.Clear();MissionManager.fields.Clear();
   var director=new CommsDirector();
   var aircraft=new Aircraft{InstanceId=serial+1,wheel=true};
   aircraft.Player.PlayerId=3;
   GameManager.Local=aircraft;
   var traffic=new Aircraft{wheel=true};traffic.Player.PlayerId=9;
   UnitRegistry.allUnits.AddRange(new Unit[]{aircraft,traffic});
   var field=new Airbase();
   var strip=new Airbase.Runway{airbase=field,occupant=traffic};
   field.runways=new[]{strip};MissionManager.fields.Add(7,field);
   var r=new RunwayInfo{Index=0,Name="09",Takeoff=true,Landing=true,TrafficKnown=true,TrafficConflict=true,
    Start=new GPos(0,0,0),End=new GPos(0,0,1000),NativeAssigned=true};
   var home=new AirbaseInfo{InstanceId=7,Name=carrier?"Carrier Control":"Maris",Runways=new[]{r},IsCarrier=carrier};
   var s=new Snapshot{InMission=true,MissionInstanceId=serial,LocalFactionInstanceId=1,
    Player=new PlayerState{Valid=true,AircraftInstanceId=aircraft.InstanceId,Grounded=true,GearDown=true,RunwayProceduresSupported=true}};
   s.FriendlyAirbases.Add(home);
   void Advance(){s.Time+=3;director.Tick(s);}
   void Hear(string expected)=>director.Hear(s,expected);
   Advance();director.Request(s);Hear(carrier?"carrier_proc_hold":"tower_proc_hold");
   strip.occupant=null;home.Runways[0].TrafficConflict=false;
   Advance();Hear(carrier?null:"tower_queue_lineup");
   strip.occupant=aircraft;home.Runways[0].PlayerOnRunway=true;
   Advance();
   director.Combat(s,separate);Hear("missile");
   if(!separate){
    if(carrier)Hear("carrier_proc_hold");
    Advance();
   }
   Hear(carrier?"carrier_proc_depart":"tower_proc_takeoff");
   aircraft.wheel=s.Player.Grounded=false;s.Player.AltitudeAglM=25;
   strip.occupant=null;home.Runways[0].PlayerOnRunway=false;
   if(loseSurface)s.FriendlyAirbases[0]=new AirbaseInfo{InstanceId=7,Name=home.Name,IsCarrier=carrier,Runways=Array.Empty<RunwayInfo>()};
   Advance();Hear(carrier?"carrier_proc_handoff":"tower_proc_handoff");
   Require(strip.takeoffQueue.Count==0,"takeoff ticket retained");
   s.FriendlyAirbases[0]=home;
   var ledger=new SharedMissionLedger();
   Require(ledger.Reserve(3,1,FlightMissionRole.Cas,new uint[]{21,22},false,s.Time,out var job)&&ledger.Commit(3,1,true,s.Time),"CAS assignment");
   Require(ledger.Reserve(9,2,FlightMissionRole.Cas,new uint[]{22},true,s.Time,out _)&&ledger.Commit(9,2,true,s.Time),"wingman join");
   var ptt=new RadioPttState();
   Require(ptt.Update(true,false,RadioNet.Tactical)&&ptt.Net==RadioNet.Tactical,"tactical PTT");
   var floor=new MpVoiceFloor();var listener=new MpVoiceReorderBuffer();
   foreach(uint seq in new uint[]{2,4,3,1}){
    var frame=new MpVoiceFrame{Owner=3,Burst=1,Sequence=seq,Net=ptt.Net,Station="",End=seq==4,
      Samples=seq==4?Array.Empty<byte>():new[]{(byte)seq}};
    using(var reader=new BinaryReader(new MemoryStream(MpPacket.Data(w=>frame.Write(w,true))))){
     var wire=MpVoiceFrame.Read(frame.End?MpKind.VoiceEnd:MpKind.Voice,reader,true);
     Require(floor.Admit(1,3,wire,s.Time)&&listener.Push(wire,s.Time),"team packet dropped");
    }
   }
   var heard=new List<byte>();
   listener.Drain(s.Time,10,a=>heard.Add(a[0]));
   Require(listener.Finished&&heard.SequenceEqual(new byte[]{1,2,3}),"team call reordered incorrectly");
   ptt.Reset();Require(!ptt.Update(true,false,RadioNet.Tower),"open mic on focus change");
   ledger.Reconcile(new HashSet<uint>{21});ledger.Release(9);
   Require(job.Members.Count==1&&job.Targets.Single()==22,"lost mission on wingman disconnect");
   ledger.Reconcile(new HashSet<uint>{22});Require(ledger.Contracts.Count==0,"stale mission");
   Advance();director.Request(s);Hear(carrier?"carrier_proc_inbound":"tower_proc_inbound");
   home.Runways[0].PlayerOnFinal=home.Runways[0].NativeLandingClearance=true;
   Advance();Hear(carrier?"carrier_proc_land":"tower_proc_land");
   if(divert){
    if(loseSurface)s.FriendlyAirbases[0]=new AirbaseInfo{InstanceId=7,Name=home.Name,IsCarrier=carrier,Runways=Array.Empty<RunwayInfo>()};
    else {strip.occupant=traffic;home.Runways[0].TrafficConflict=true;}
    Advance();Hear(carrier?"carrier_proc_waveoff":"tower_proc_goaround");
    s.FriendlyAirbases[0]=home;strip.occupant=null;home.Runways[0].TrafficConflict=false;
    Advance();director.Request(s,true);Hear(carrier?"carrier_proc_land":"tower_proc_land");
   }
   aircraft.wheel=s.Player.Grounded=true;strip.occupant=aircraft;home.Runways[0].PlayerOnRunway=true;
   Advance();Hear(carrier?"carrier_proc_landed":"tower_proc_vacate");
   strip.occupant=null;home.Runways[0].PlayerOnRunway=false;
   Advance();Hear(carrier?null:"tower_proc_vacated");
   Require(strip.landing.Count==0,"arrival ticket retained");
   // Respawn at the same field. Kill the new aircraft with a clearance queued.
   aircraft.InstanceId=++s.Player.AircraftInstanceId;
   home.Runways[0].PlayerOnRunway=true;strip.occupant=aircraft;
   Advance();director.Request(s);
   aircraft.unitState=Unit.UnitState.Destroyed;s.Player.Destroyed=true;
   Advance();Hear(null);
   NativeTowerTraffic.Tick(s.Time,id=>false);
   Require(strip.takeoffQueue.Count==0,"destroyed aircraft retained in native queue");
   MultiplayerRadio.Connect(false);
  }
  static void InboundDistance(){
   MultiplayerRadio.Connect(true);
   UnitRegistry.allUnits.Clear();MissionManager.fields.Clear();
   var field=new Airbase();
   var strip=new Airbase.Runway{airbase=field};
   field.runways=new[]{strip};MissionManager.fields.Add(7,field);
   var arrival=new Aircraft();arrival.Player.PlayerId=4;
   var departure=new Aircraft{wheel=true};departure.Player.PlayerId=5;
   UnitRegistry.allUnits.AddRange(new Unit[]{arrival,departure});
   TowerTrafficAdvice Ask(uint id,bool inbound,float t)=>NativeTowerTraffic.Query(id,
    new TowerTrafficRequest{Aircraft=id,Field="Maris",Arrival=inbound},t);
   for(int cycle=0;cycle<500;cycle++){
    float now=cycle*4;
    arrival.transform.position.x=30000;
    var far=Ask(4,true,now);
    Require(far.Known&&!far.Land&&strip.landing.Count==0,"distant arrival on native final");
    Require(Ask(5,false,now).LineUp,"30 km arrival blocks departure");
    NativeTowerTraffic.Release(5);
    arrival.transform.position.x=4000;
    Require(Ask(4,true,now+1).Land&&strip.landing.Contains(arrival),"near arrival lost native clearance");
    Require(Ask(5,false,now+1).Conflict,"conflicting departure during final");
    arrival.transform.position.x=15000;
    Ask(4,true,now+2);
    Require(Ask(5,false,now+2).LineUp,"departures blocked after approach abandoned");
    NativeTowerTraffic.Tick(now+3,id=>false);
    Require(strip.landing.Count==0&&strip.takeoffQueue.Count==0,"disconnect leaked native membership");
   }
  }
  static void Vertical(bool carrier){
   MultiplayerRadio.Connect(true);
   var director=new CommsDirector();
   var pad=new LandingPadInfo{Index=1,RadiusM=20,TrafficKnown=true,Available=true};
   var home=new AirbaseInfo{InstanceId=3,Name=carrier?"Carrier Control":"Maris",IsCarrier=carrier,LandingPads=new[]{pad}};
   var s=new Snapshot{InMission=true,Player=new PlayerState{Valid=true,AircraftInstanceId=3,Grounded=true,VerticalOperationsSupported=true}};
   s.FriendlyAirbases.Add(home);
   void Advance(){s.Time+=3;director.Tick(s);}
   void Hear(string action)=>director.Hear(s,(carrier?"carrier_proc_":"vtol_proc_")+action);
   Advance();director.Request(s);Hear("depart");
   s.Player.Grounded=false;s.Player.AltitudeAglM=12;
   var missing=home;missing.LandingPads=null;s.FriendlyAirbases[0]=missing;
   Advance();Hear("handoff");
   s.FriendlyAirbases[0]=home;home.LandingPads[0].Assigned=true;
   Advance();director.Request(s,true);Hear("continue");
   home.LandingPads[0].FirstInQueue=true;
   Advance();Hear("land");
   s.FriendlyAirbases[0]=missing;
   Advance();Hear("waveoff");
   s.FriendlyAirbases[0]=home;
   Advance();director.Request(s,true);Hear("land");
   s.Player.Grounded=true;Advance();Hear("landed");
  }
  static void ReassignedPad(){
   var pad=new LandingPadInfo{Index=1,RadiusM=20,TrafficKnown=true,Available=true};
   var home=new AirbaseInfo{InstanceId=3,LandingPads=new[]{pad}};
   var p=new PlayerState{Valid=true,AircraftInstanceId=3,Grounded=true,VerticalOperationsSupported=true};
   var deck=new DeckPadProcedureSession();
   deck.Commit(deck.Request(p,home,false,false));
   Require(deck.Stage=="depart","no initial grant");
   home.LandingPads[0].Index=2;
   Require(deck.Next(p,home)==null&&deck.SurfaceIndex==1,"issued grant moved to another pad");
   Require(deck.Request(p,home,false,false)=="depart"&&deck.SurfaceIndex==2,"fresh request stuck on removed pad");
  }
  static void Jitter(){
   var rng=new Random(41261);
   var floor=new MpVoiceFloor();
   for(uint call=1;call<=1000;call++){
    var buffer=new MpVoiceReorderBuffer();
    int size=rng.Next(3,16);
    int lose=rng.Next(1,size);
    float now=call;
    var audio=new List<byte[]>();
    foreach(int index in Enumerable.Range(1,size+1).OrderBy(n=>rng.Next())){
     if(index==lose)continue;
     bool end=index>size;
     var f=new MpVoiceFrame{Owner=3,Burst=call,Sequence=(uint)index,Net=RadioNet.Tactical,End=end,
      Samples=end?Array.Empty<byte>():new[]{(byte)index}};
     Require(floor.Admit(1,3,f,now)&&buffer.Push(f,now),"valid reordered voice lost");
     Require(!floor.Admit(1,3,f,now)&&!buffer.Push(f,now),"duplicate accepted");
     buffer.Drain(now,20,audio.Add);
    }
    buffer.Drain(now+.31f,20,audio.Add);
    Require(buffer.Finished&&buffer.Count==0&&audio.Count==size,"burst length or receive state");
    for(int n=1;n<=size;n++)Require(audio[n-1][0]==(n==lose?255:n),"packet loss shifted speech");
   }
  }
  static void Reconnect(){
   var tasks=new MpTaskLedger();
   var roster=new MpRosterAssembler();
   var first=new List<MpRosterEntry>{new MpRosterEntry{Id=5,Name="Falcon"}};
   var second=new List<MpRosterEntry>{new MpRosterEntry{Id=6,Name="Eagle"}};
   for(uint i=0;i<100;i++){
    float now=i*80;
    Require(roster.Add(2,1,2,second,now)==null&&roster.Add(1,0,1,first,now)==null,"stale roster revision accepted");
    var members=roster.Add(2,0,2,first,now+1);
    Require(members!=null&&members.Select(x=>x.Id).SequenceEqual(new uint[]{5,6}),"roster order lost");
    Require(tasks.Reserve(90,5,1,now)&&tasks.Commit(90,5,1,true,now),"initial task");
    tasks.Lease(5,90,now+20);
    Require(!tasks.Reserve(90,6,2,now+31),"active task stolen");
    tasks.Lease(5,90,now+51);
    Require(tasks.Reserve(90,6,2,now+51),"late heartbeat revived expired task");
    Require(!tasks.Commit(90,5,1,true,now+52)&&tasks.Commit(90,6,2,true,now+52),"stale owner recovered reassigned target");
    tasks.Release(6);roster.Reset();
    Require(roster.Add(1,0,1,first,now+55)?.Count==1,"roster did not restart on reconnect");
   }
  }
  static void Saturate(){
   var q=new TransmissionQueue(60);int drops=0;
   q.Add(new PendingTransmission{Priority=1,ClearanceDropped=()=>{
    drops++;q.Add(new PendingTransmission{Text="hold",Priority=60});}});
   for(int i=1;i<512;i++)q.Add(new PendingTransmission{Priority=2});
   Require(q.Add(new PendingTransmission{Text="urgent",Priority=100}),"urgent admission");
   Require(drops==1&&q.Count==512,"evicted clearance never withdrawn or queue overflow");
   Require(q.TrySelectNext(0,null,null,null,out var a)&&a.Text=="urgent","urgent call lost");
   Require(q.TrySelectNext(0,null,null,null,out a)&&a.Text=="hold","withdrawal lost");
  }
  public static void Run(){
   var failures=new List<string>();
   void Test(string name,Action action){
    try{action();Console.WriteLine("PASS "+name);}
    catch(Exception e){failures.Add(name+" "+e.Message);Console.WriteLine("FAIL "+failures.Last());}
   }
   Test("100 roster reconnects, late heartbeats and task transfers",Reconnect);
   Test("500 inbound, departure and disconnect cycles (3,000 host queries)",InboundDistance);
   Test("1,000 shuffled team calls with loss and duplicates",Jitter);
   Test("VTOL pad handoff, waveoff and recovery",()=>Vertical(false));
   Test("carrier vertical handoff, waveoff and recovery",()=>Vertical(true));
   Test("explicit request after pad replacement",ReassignedPad);
   Test("200 delayed host replies with alternating grants and withdrawals",MultiplayerRadio.CheckLateReplies);
   Test("full queue and nested withdrawal",Saturate);
   for(int i=0;i<16;i++){
    bool deck=(i&1)!=0,split=(i&2)!=0,loss=(i&4)!=0,abort=(i&8)!=0;
    Test((deck?"carrier":"land")+" "+(split?"independent":"shared")+" nets, surface loss="+loss+", go-around="+abort,
      ()=>Flight(deck,split,loss,abort,i+1));
   }
   if(failures.Count!=0)throw new Exception(failures.Count+" failed, first: "+failures[0]);
  }
 }
}
