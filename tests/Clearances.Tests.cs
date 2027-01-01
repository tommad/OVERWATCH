using System;
using System.Collections.Generic;
using System.IO;
using Overwatch.Game;
using Mirage;

// In-memory game and wire boundary. Procedures, queue, and traffic protocol
// are compiled directly from the plugin sources.
namespace Mirage { internal interface INetworkPlayer {} }
namespace UnityEngine {
 public struct Vector3 {
  public float x;
  public Vector3 normalized=>this;
  public static float Distance(Vector3 a,Vector3 b)=>Math.Abs(a.x-b.x);
  public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x;
 }
 public class Transform {public Vector3 position,forward=new Vector3{x=1};}
 public static class Time {public static float unscaledTime;}
}
namespace Overwatch.Game {
 using UnityEngine;
 public struct RadioRelayInfo {}
 internal class Unit {
  public enum UnitState {Active,Destroyed}
  public UnitState unitState;
  public bool disabled;
  public Transform transform=new Transform();
 }
 internal class PilotOwner {public PilotOwner PlayerRef=>this;public uint PlayerId;}
 internal class Aircraft:Unit {
  public int InstanceId=12;
  public int GetInstanceID()=>InstanceId;
  public PilotOwner Player=new PilotOwner();
  public bool wheel,gearDeployed=true;
  public float radarAlt=15,speed;
  public bool HasEjected()=>false;
  public bool IsLanded()=>false;
 }
 internal class Airbase:Unit {
  public bool AttachedAirbase;
  public object CurrentHQ=GameManager.Team;
  public Transform center;
  public int GetInstanceID()=>7;
  public Runway[] runways;
  internal class Runway {
   public Airbase airbase;
   public int index;
   public Transform Start=new Transform(),End=new Transform();
   public float Length=1000;
   public bool Landing=true,Takeoff=true,CurrentlyOperatingReversed;
   public Queue<Aircraft> takeoffQueue=new Queue<Aircraft>();
   public List<Runway> crossingRunways=new List<Runway>();
   public List<Aircraft> landing=new List<Aircraft>();
   public List<Aircraft> GetLandingList()=>landing;
   public void RegisterLanding(Aircraft a)=>landing.Add(a);
   public void DeregisterLanding(Aircraft a)=>landing.Remove(a);
   public void QueueTakeoff(Aircraft a)=>takeoffQueue.Enqueue(a);
   public Aircraft occupant,approaching;
   public bool AircraftOnRunway(Aircraft a)=>a==occupant;
   public bool AircraftOnApproach(Aircraft a,int m,bool b)=>a==approaching;
   public Vector3 GetDirection(bool reversed)=>new Vector3{x=1};
  }
 }
 internal enum GameState {Multiplayer}
 internal static class GameManager {
  public static object Team=new object();
  public static GameState gameState=GameState.Multiplayer;
  public static bool GetLocalHQ(out object h){h=Team;return true;}
  public static Aircraft Local;
  public static bool GetLocalAircraft(out Aircraft a){a=Local;return a!=null;}
 }
 internal static class UnitRegistry {public static List<Unit> allUnits=new List<Unit>();}
 internal static class MissionManager {
  public static Dictionary<int,Airbase> fields=new Dictionary<int,Airbase>();
  public static Dictionary<int,Airbase> GetAllAirbase()=>fields;
 }
 internal static class InvernoAirfield {public static string Name(Airbase b)=>"Maris";}
 internal static class NativeTowerIncidents {
  internal class State {public bool Known,Offline;}
  internal static Dictionary<int,State> Stations=new Dictionary<int,State>();
 }
 internal static class GameAdapter {
  public static bool HasWeightOnWheels(Aircraft a)=>a.wheel;
  public static uint PersistentId(Aircraft a)=>a.Player.PlayerId;
  public static bool NativeRunwaySuitable(Aircraft a,Airbase.Runway r,bool arrival)=>true;
 }
}
namespace Overwatch.Comms {
 internal static class MapTaskBoardPolicy {public static bool Finite(GPos p)=>true;}
 internal static class PlayerCallsignRoster {public static string NameFor(int slot)=>"Falcon";public static int SlotFor(string s)=>1;}
 internal static partial class MultiplayerRadio {
  internal static string CallsignForPlayer(PilotOwner p)=>"Falcon";
  static bool Active=true,Host=false;
  internal static bool ClientSynchronized=true;
  static uint LocalId=3;
  static Dictionary<INetworkPlayer,uint> Peers=new Dictionary<INetworkPlayer,uint>();
  static void SendHost(MpKind kind,Action<BinaryWriter> send){}
  static void Send(INetworkPlayer peer,MpKind kind,Action<BinaryWriter> send){}
  static void Reply(uint seq,bool known) {
   var a=new TowerTrafficAdvice{Aircraft=42,Sequence=seq,Known=known,Takeoff=known,Position=1};
   using(var reader=new BinaryReader(new MemoryStream(MpPacket.Data(a.Write))))ReadTowerTrafficAdvice(reader);
  }
  internal static void CheckNetwork(Action<bool,string> check){
   UnityEngine.Time.unscaledTime=0;
   ResetTowerTraffic();
   var request=new TowerTrafficRequest{Aircraft=42,Field="Maris"};
   QueryTowerTraffic(request);Reply(1,true);
   check(QueryTowerTraffic(request)?.Takeoff==true,"fresh host grant");
   UnityEngine.Time.unscaledTime=.55f; QueryTowerTraffic(request); Reply(2,false); Reply(1,true); Reply(2,true);
   check(QueryTowerTraffic(request)==null,"unknown host reply cancels grant despite delayed older reply");
   UnityEngine.Time.unscaledTime=1.1f; QueryTowerTraffic(request); Reply(3,true);
   check(QueryTowerTraffic(request)?.Takeoff==true,"renewed authority recovers");
   check(QueryTowerTraffic(new TowerTrafficRequest{Aircraft=42,Field="Maris",Runway=1})==null,"switch clears old advice");
   Reply(3,true);
   check(_localTowerAdvice==null,"previous runway reply cannot migrate");
   Reply(4,true);
   UnityEngine.Time.unscaledTime=4;
   check(QueryTowerTraffic(_localTowerRequest)==null,"expired authority stays on hold");
   var field=new Airbase();
   var strip=new Airbase.Runway{airbase=field};
   field.runways=new[]{strip};MissionManager.fields.Add(7,field);
   var apron=new Aircraft{wheel=true};apron.Player.PlayerId=9;apron.transform.position.x=1400;
   var lead=new Aircraft{wheel=true};lead.Player.PlayerId=8;
   UnitRegistry.allUnits.Add(apron);UnitRegistry.allUnits.Add(lead);
   TowerTrafficAdvice Ask(uint id,float at)=>NativeTowerTraffic.Query(id,new TowerTrafficRequest{Aircraft=id,Field="Maris"},at);
   check(!Ask(9,5).LineUp&&strip.takeoffQueue.Count==0,"apron request creates no native occupant");
   check(Ask(8,5).LineUp&&strip.takeoffQueue.Peek()==lead,"distant request yields to pilot at the line with wheel contact");
   strip.occupant=lead;
   check(Ask(8,6).Takeoff,"aligned pilot gets host approval");
   strip.approaching=apron;
   check(Ask(8,7).Conflict,"approaching traffic blocks takeoff");
   strip.approaching=null;strip.occupant=null;
   lead.transform.position.x=1400;
   check(!Ask(8,8).LineUp&&strip.takeoffQueue.Count==0,"taxiing away releases only plugin-owned entry");
   lead.transform.position.x=0;
   check(Ask(8,9).LineUp,"returning pilot can requeue");
   TowerRequests[8]=57;TowerRequestAt[8]=4;ForgetTowerPeer(8);
   check(!TowerRequests.ContainsKey(8)&&!TowerRequestAt.ContainsKey(8)&&strip.takeoffQueue.Count==0,"disconnect releases queue and replay state");
   strip.takeoffQueue.Enqueue(lead);
   Ask(8,10);NativeTowerTraffic.Release(8);
   check(strip.takeoffQueue.Count==1,"native queue membership preserved");
   strip.takeoffQueue.Clear();
   var cross=new Airbase.Runway{airbase=field,index=1,occupant=apron};
   strip.crossingRunways.Add(cross);
   check(Ask(8,11).Conflict,"occupied crossing stays protected");
   cross.occupant=null;
   check(Ask(8,12).LineUp,"line-up resumes when crossing clears");
   NativeTowerTraffic.Tick(21,id=>true);
   check(strip.takeoffQueue.Count==0,"stale player ticket expires");
   lead.wheel=false;
   TowerTrafficAdvice Inbound(float at)=>NativeTowerTraffic.Query(8,new TowerTrafficRequest{Aircraft=8,Field="Maris",Arrival=true},at);
   cross.landing.Add(lead);
   var permit=Inbound(22);
   check(permit.Land&&permit.Position==1&&strip.landing.Contains(lead)&&cross.landing.Contains(lead),
    "own crossing ticket never blocks or deletes the native registration");
   cross.landing.Add(apron);
   var conflict=Inbound(23);
   check(!conflict.Land&&conflict.Conflict&&conflict.Blocker=="crossing queue","other aircraft crossing ticket blocks arrival");
   cross.landing.Clear();cross.takeoffQueue.Enqueue(apron);
   check(Inbound(24).Conflict,"other aircraft crossing departure still blocks");
   cross.takeoffQueue.Clear();cross.occupant=apron;
   check(Inbound(25).Blocker=="crossing occupied","occupied intersection identified");
   cross.occupant=null;strip.occupant=apron;
   check(Inbound(26).Blocker=="runway occupied","occupied landing runway identified");
   strip.occupant=null;
   check(Inbound(27).Land,"arrival recovers after conflicting traffic leaves");
   NativeTowerTraffic.Release(8);lead.wheel=true;
   check(strip.landing.Count==0,"plugin-owned landing ticket released");
  }
 }
 public static class ClearanceTests {
  static int count;
  static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);count++;}
  static RunwayInfo Strip(int i,bool assigned=false)=>new RunwayInfo{
   Index=i,Name=i==0?"09":"27",Takeoff=true,Landing=true,TrafficKnown=true,
   Start=new GPos(i*500,0,0),End=new GPos(i*500,0,1000),NativeAssigned=assigned,
   PlayerOnFinal=assigned,PlayerOnRunway=assigned,NativeLandingClearance=assigned,NativeDepartureReady=assigned};
  static PlayerState Pilot(bool arrival)=>new PlayerState{
   Valid=true,AircraftInstanceId=12,Grounded=!arrival,GearDown=true,RunwayProceduresSupported=true};
  static AirbaseInfo Field()=>new AirbaseInfo{InstanceId=8,Runways=new[]{Strip(0),Strip(1)}};
  static void Reassign(bool arrival){
   var p=Pilot(arrival);var h=Field();var t=new TowerProcedureSession();var d=new DeckPadProcedureSession();
   var name=arrival?"arrival":"departure";
   t.Commit(arrival?t.RequestLanding(p,h):t.RequestDeparture(p,h));
   h.IsCarrier=true;d.Commit(d.Request(p,h,arrival,arrival));
   Check(d.Stage==(arrival?"continue":"hold")&&d.SurfaceIndex==0,name+" provisional strip");
   p.Position=new GPos(500,0,0);h.Runways[1]=Strip(1,true);
   h.Runways[1].TrafficConflict=true;
   Check(d.Next(p,h)==null&&d.SurfaceIndex==1,name+" deck conflict preserved");
   h.Runways[1].TrafficConflict=false;
   string grant=arrival?"land":"depart";
   Check(d.Next(p,h)==grant&&d.Request(p,h,arrival,arrival)==grant,name+" carrier follows new assignment");
   h.IsCarrier=false;
   h.Runways[1].QueueRequired=true;
   Check(t.Next(p,h)==TowerProcedureAction.None&&t.RunwayIndex==1,name+" no host ticket on reassignment");
   h.Runways[1].QueueKnown=h.Runways[1].QueueLineUp=h.Runways[1].QueueTakeoff=h.Runways[1].QueueLand=true;
   var action=arrival?TowerProcedureAction.LandClear:TowerProcedureAction.DepartureClear;
   Check(t.Next(p,h)==action&&(arrival?t.RequestLanding(p,h):t.RequestDeparture(p,h))==action,name+" tower follows assignment with host approval");
   t.Commit(action);h.Runways[0]=Strip(0,true);h.Runways[1].NativeAssigned=false;
   Check(!t.Refresh(p,h)&&t.RunwayIndex==1,name+" issued clearance does not move");
   h.IsCarrier=true;p.VerticalOperationsSupported=true;p.Position=default;
   h.LandingPads=new[]{new LandingPadInfo{Index=0,RadiusM=10,TrafficKnown=true,Assigned=!arrival},
    new LandingPadInfo{Index=1,RadiusM=10,TrafficKnown=true,Position=new GPos(50,0,0),Available=true}};
   d.Reset();d.Commit(d.Request(p,h,arrival,arrival));
   p.Position=h.LandingPads[1].Position;h.LandingPads[1].Assigned=arrival;
   if(arrival)Check(d.Next(p,h)==null,"pad queue priority required");
   h.LandingPads[1].FirstInQueue=arrival;
   h.LandingPads[1].Occupied=true;
   Check(d.Next(p,h)==null,name+" occupied pad stays blocked");
   h.LandingPads[1].Occupied=false;
   Check(d.Next(p,h)==grant&&d.Request(p,h,arrival,arrival)==grant&&d.SurfaceIndex==1,name+" pad reassignment");
   p.Ejected=true;
   Check(d.Next(p,h)==null,name+" ejected pilot receives no grant");
  }
  static void ReportedApproach(){
   var p=Pilot(true);
   var h=Field();
   var r=Strip(0);
   r.Name="Runway 30";r.HeadingDeg=300;
   r.End=new GPos(-866,0,500);
   p.Position=new GPos(2598,165,-1500);p.HeadingDeg=300;
   Check(TowerRunwaySelection.OnCenterlineFinal(p,r),"Maris Runway 30 genuine final");
   p.HeadingDeg=120;
   Check(!TowerRunwaySelection.OnCenterlineFinal(p,r),"wrong direction is not a final");
   p.HeadingDeg=300;p.Position.y=2200;
   Check(!TowerRunwaySelection.OnCenterlineFinal(p,r),"high overflight does not qualify");
   p.Position.y=165;p.Position.z=-500;
   Check(!TowerRunwaySelection.OnCenterlineFinal(p,r),"offset track does not qualify");
   p.Position=r.End;
   Check(!TowerRunwaySelection.OnCenterlineFinal(p,r),"past threshold does not qualify");
   p.Position=new GPos(2598,165,-1500);
   r.QueueKnown=r.QueueRequired=r.QueueLand=true;r.QueuePosition=1;
   p.GearDown=false;
   Check(!TowerProcedureSession.CanLand(p,r),"report 3 queue grant with gear up is not a clearance");
   p.GearDown=true;r.TrafficConflict=true;r.QueueLand=false;
   Check(!TowerProcedureSession.CanLand(p,r),"report 3 traffic blocks clearance even after gear down");
   r.CenterlineFinal=r.PlayerOnFinal=true;r.NativeArrivalRegistered=true;
   Check(!TowerProcedureSession.CanLand(p,r),"alignment alone never defeats traffic");
   r.TrafficConflict=false;r.QueueLand=true;
   Check(TowerProcedureSession.CanLand(p,r),"fresh first-place host grant plus registered human final without HUD");
   r.NativeAssigned=true;
   Check(!TowerProcedureSession.CanLand(p,r),"explicit unapproved native runway does not clear");
   r.NativeAssigned=false;r.NativeArrivalRegistered=false;
   Check(!TowerProcedureSession.CanLand(p,r),"unregistered arrival does not clear");
   r.NativeArrivalRegistered=true;r.QueueKnown=false;
   Check(!TowerProcedureSession.CanLand(p,r),"stale host response does not clear");
   r.QueueKnown=true;r.QueuePosition=2;
   Check(!TowerProcedureSession.CanLand(p,r),"second place does not clear");
   r.QueuePosition=1;r.PlayerOnRunway=true;
   Check(!TowerProcedureSession.CanLand(p,r),"flying over the strip does not enable fallback");
   r.PlayerOnRunway=false;r.QueueLand=false;
   var t=new TowerProcedureSession();
   h.Runways[0]=r;h.Runways[0].CenterlineFinal=false;h.Runways[0].PlayerOnFinal=false;
   h.Runways[1].Landing=false;
   Check(t.Begin(p,h,true)&&t.RunwayIndex==0,"provisional approach runway selected");
   h.Runways[1]=Strip(1);h.Runways[1].CenterlineFinal=h.Runways[1].PlayerOnFinal=true;
   Check(t.Refresh(p,h)&&t.RunwayIndex==1&&t.Next(p,h)!=TowerProcedureAction.LandClear,"real final replaces provisional strip without inheriting clearance");
   t.Commit(TowerProcedureAction.LandClear);h.Runways[0]=r;h.Runways[1].CenterlineFinal=false;
   Check(!t.Refresh(p,h)&&t.RunwayIndex==1,"issued landing clearance stays tied to its runway");
  }
  static void ReportedDeck(){
   var h=Field();h.IsCarrier=true;
   var p=Pilot(true);p.VerticalOperationsSupported=true;p.Position=new GPos(1000,90,0);
   var a=new LandingPadInfo{Index=4,RadiusM=20,TrafficKnown=true,Available=true,EmptyQueue=true};
   var b=a;b.Index=5;b.Position=new GPos(-60,0,0);
   h.LandingPads=new[]{a,b};
   var d=new DeckPadProcedureSession();
   Check(d.Request(p,h,true,true)=="continue","no local pad reservation in multiplayer");
   h.LandingPads[0].LocalArrivalAvailable=h.LandingPads[1].LocalArrivalAvailable=true;
   p.Position.x=2600;
   Check(d.Request(p,h,true,true)=="continue","no distant deck clearance");
   p.Position.x=1000;p.GearDown=false;
   Check(d.Request(p,h,true,true)=="continue"&&d.WaitReason=="gear up","Vortex gear check");
   p.GearDown=true;
   Check(d.Request(p,h,true,true)=="land"&&d.LocalPad&&d.SurfaceIndex==4,"Vortex can recover on an empty solo pad");
   d.Commit("land");p.Position.x=-90;
   Check(d.Request(p,h,true,true)=="land"&&d.SurfaceIndex==4,"selected moving pad remains fixed");
   h.LandingPads[0].Occupied=true;
   Check(d.Next(p,h)=="waveoff","new occupancy revokes local recovery");
   d.Reset();h.LandingPads[1].EmptyQueue=false;
   Check(d.Request(p,h,true,true)=="continue","occupied and queued pads cannot be claimed");
   h.LandingPads[1].Assigned=true;
   Check(d.Request(p,h,true,true)=="continue","native pad assignment still requires first place");
   h.LandingPads[1].FirstInQueue=true;
   Check(d.Request(p,h,true,true)=="land"&&!d.LocalPad,"native priority restored");
   d.Reset();p=Pilot(false);p.VerticalOperationsSupported=p.DeckContact=p.NonTaxiTransport=true;
   p.RunwayProceduresSupported=false;p.Position=new GPos(31,3,0);h.LandingPads=new[]{a};
   Check(d.Request(p,h,false,false)=="hold","no spot departure without single-player deck check");
   h.LandingPads[0].DeckLiftAvailable=true;
   Check(d.Request(p,h,false,false)=="depart"&&d.SpotLift,"Tarantula can lift from clear spawn 31 m from pad");
   p.NonTaxiTransport=false;
   Check(d.Request(p,h,false,false)=="hold","spot exception does not affect other VTOLs");
   p.NonTaxiTransport=true;p.DeckContact=false;
   Check(d.Request(p,h,false,false)=="hold","hover alone is not deck contact");
   p.DeckContact=true;h.IsCarrier=false;
   Check(d.Request(p,h,false,false)=="hold","no spot exception on land");
   h.IsCarrier=true;p.Position.x=41;
   Check(d.Request(p,h,false,false)=="hold","outside 40 m stays on hold");
   p.Position.x=31;h.LandingPads[0].EmptyQueue=false;
   Check(d.Request(p,h,false,false)=="hold","Tarantula must respect the native queue");
   h.LandingPads[0].EmptyQueue=true;h.LandingPads[0].TrafficKnown=false;
   Check(d.Request(p,h,false,false)=="hold","unknown traffic blocks lift");
   h.LandingPads[0].TrafficKnown=true;h.LandingPads[0].Occupied=true;
   Check(d.Request(p,h,false,false)=="hold","occupied pad blocks lift");
  }
  public static void Run(){
   ReportedApproach();ReportedDeck();
   Reassign(false);Reassign(true);
   var t=new TowerProcedureSession();var p=Pilot(false);var h=Field();t.Begin(p,h,false);
   h.Runways[1].PlayerOnRunway=true;p.Position=h.Runways[1].Start;
   Check(t.Next(p,h)==TowerProcedureAction.DepartureClear&&t.RunwayIndex==1,"taxi to another threshold without assignment");
   h.Runways[1].Name="12";
   Check(t.Refresh(p,h)&&t.RunwayName=="12","runway name change");
   t.RevokeReadback();Check(!t.HasTrafficRequest(p)&&t.Next(p,h)==TowerProcedureAction.None,"no auto-reacquire after revoked readback");
   p=Pilot(true);h.Runways[1]=Strip(1,true);h.Runways[1].NativeLandingClearance=false;
   Check(t.RequestLanding(p,h)==TowerProcedureAction.ContinueApproach,"missing landing telemetry holds");
   h.Runways[1].NativeLandingClearance=true;p.GearDown=false;
   Check(t.Next(p,h)!=TowerProcedureAction.LandClear,"gear check retained");
   p.GearDown=true;t.Commit(t.Next(p,h));p.Grounded=true;
   Check(!t.HasTrafficRequest(p)&&t.Next(p,h)==TowerProcedureAction.Vacate,"touchdown releases host ticket");
   t.Commit(TowerProcedureAction.Vacate);h.Runways[1].PlayerOnRunway=false;
   Check(t.Next(p,h)==TowerProcedureAction.Vacated,"local exit evidence after landing");
   p.Grounded=false;t.Commit(TowerProcedureAction.GoAround);
   Check(!t.HasTrafficRequest(p),"go-around does not resurrect reservation");
   var q=new TransmissionQueue(60);
   q.Add(new PendingTransmission{Text="launch",ExpiresAt=5,ClearanceValid=()=>false,
    ClearanceDropped=()=>q.Add(new PendingTransmission{Text="hold",ExpiresAt=10})});
   Check(!q.TrySelectNext(1,null,null,null,out _)&&q.Count==1&&q[0].Text=="hold","withdrawal queues hold safely after scan");
   int dropped=0;q.Add(new PendingTransmission{ExpiresAt=1,ClearanceDropped=()=>dropped++});
   Check(q.TrySelectNext(2,null,null,null,out var sent)&&sent.Text=="hold"&&dropped==1,"expired grant revoked once");
   var ptt=new RadioPttState();
   Check(ptt.Update(true,false,RadioNet.Tower)&&ptt.Update(true,true,RadioNet.Command)&&ptt.Net==RadioNet.Tower,"PTT holds original channel");
   Check(!ptt.Update(false,true,RadioNet.Command),"releasing primary ends that call");
   Check(!ptt.Update(false,true,RadioNet.Command),"overlapping AIR button cannot open a second mic");
   ptt.Update(false,false,RadioNet.Command);
   Check(ptt.Update(false,true,RadioNet.Command)&&ptt.Net==RadioNet.Air,"fresh AIR press works");
   ptt.Reset();Check(!ptt.Update(true,false,RadioNet.Tower),"no hot mic after focus or binding dialog change");
   ptt.Update(false,false,RadioNet.Command);
   Check(ptt.Update(true,false,RadioNet.Tower),"PTT rearmed after release");
   MultiplayerRadio.CheckNetwork(Check);
   Console.WriteLine(count+" checks passed");
  }
 }
}
