using System;
using Overwatch.Game;
namespace Overwatch.Comms {
 internal sealed class DeckPadProcedureSession {
  internal int AircraftId,BaseId,SurfaceIndex;
  internal bool Arrival,Vertical;
  internal string Stage;
  internal string FailureReason;
  internal string WaitReason;
  internal void Reset(){AircraftId=BaseId=0;Stage=null;}
  // A runway-capable aircraft at a mixed-use land field uses the runway
  // unless it is actually within the footprint of a departure pad.
  internal static bool UsePadForLandDeparture(PlayerState player,AirbaseInfo home){
   if(!player.RunwayProceduresSupported||home.Runways==null||!Array.Exists(home.Runways,r=>r.Takeoff))return true;
   return home.LandingPads!=null&&Array.Exists(home.LandingPads,p=>GPos.Distance2D(player.Position,p.Position)<=p.RadiusM);
  }
  static int SelectSurface(PlayerState player,AirbaseInfo home,bool arrival){
   if(!player.VerticalOperationsSupported){
    int selected=home.IsCarrier?TowerRunwaySelection.Select(home.Runways,player):-1;
    return selected<0?-1:home.Runways[selected].Index;
   }
   int index=-1;
   float best=float.PositiveInfinity;
   bool inside=false;
   if(home.LandingPads!=null)foreach(var pad in home.LandingPads){
    // An arrival owns its native queue slot. On departure the occupied
    // footprint matters, even if an old inbound assignment is still listed.
    if(arrival&&pad.Assigned)return pad.Index;
    float distance=GPos.Distance2D(player.Position,pad.Position);
    bool here=distance<=pad.RadiusM;
    if(here&&!inside||here==inside&&distance<best){
     inside=here;best=distance;index=pad.Index;
    }
   }
   return index;
  }
  internal bool Begin(PlayerState player,AirbaseInfo home,bool arrival){
   FailureReason=null;
   if(!player.Valid||player.Destroyed||player.Ejected){FailureReason="No active aircraft.";return false;}
   if(player.Grounded==arrival){FailureReason=arrival?"Aircraft is already on the ground.":"Aircraft is already airborne.";return false;}
   int index=SelectSurface(player,home,arrival);
   // An explicit re-request may start a fresh assessment on another
   // surface. Never carry the previous grant onto the replacement.
   if(index>=0&&index==SurfaceIndex&&Matches(player,home)&&Arrival==arrival&&
      Stage!=null&&Stage!="landed"&&Stage!="handoff"&&Stage!="waveoff")return true;
   if(index<0){FailureReason=player.VerticalOperationsSupported?"No compatible landing pad is available.":"No compatible carrier runway is available.";return false;}
   AircraftId=player.AircraftInstanceId;BaseId=home.InstanceId;Arrival=arrival;Vertical=player.VerticalOperationsSupported;SurfaceIndex=index;Stage=arrival?"inbound":"hold";return true;
  }
  bool Matches(PlayerState player,AirbaseInfo home)=>player.Valid&&!player.Destroyed&&!player.Ejected&&
   home.InstanceId==BaseId&&player.AircraftInstanceId==AircraftId&&player.VerticalOperationsSupported==Vertical;
  internal bool Surface(PlayerState player,AirbaseInfo home,out bool clear,out bool near,out bool final){
   WaitReason="surface unavailable";
   clear=near=final=false;
   if(!Matches(player,home))return false;
   if(player.Grounded!=Arrival&&(Stage=="hold"||Stage=="continue"||Stage=="inbound")){
    int current=SelectSurface(player,home,Arrival);
    if(current<0)return false;
    SurfaceIndex=current;
   }
   if(Vertical){if(home.LandingPads!=null)foreach(var p in home.LandingPads)if(p.Index==SurfaceIndex){
    float d=GPos.Distance2D(player.Position,p.Position);near=d<=p.RadiusM;final=d<1000;
    WaitReason=!p.TrafficKnown?"unknown traffic":p.Occupied?"pad occupied":!p.Available?"pad unavailable":
     Arrival?!p.Assigned?"awaiting pad assignment":"awaiting queue priority":"outside pad";
    clear=p.TrafficKnown&&!p.Occupied&&p.Available&&(Arrival?!player.Grounded&&p.Assigned&&p.FirstInQueue:near&&player.Grounded);return true;
   }}else if(home.Runways!=null)foreach(var runway in home.Runways)if(runway.Index==SurfaceIndex){
    WaitReason=!runway.TrafficKnown?"unknown traffic":runway.TrafficConflict?"traffic conflict":
     Arrival?!player.GearDown?"gear up":!runway.PlayerOnFinal?"not on final":"awaiting native landing clearance":"awaiting launch alignment";
    near=runway.PlayerOnRunway;final=runway.PlayerOnFinal;clear=Arrival?TowerProcedureSession.CanLand(player,runway):TowerProcedureSession.CanDepart(player,runway);return true;
   }
   return false;
  }
  internal string Request(PlayerState player,AirbaseInfo home,bool arrival,bool landing){
   if(!Begin(player,home,arrival))return null;
   if(!Surface(player,home,out bool clear,out _,out _)){FailureReason="The assigned deck surface is no longer available.";return null;}
   if(!arrival)return clear?"depart":"hold";
   if(Stage=="land"&&clear)return "land";
   return landing?(clear?"land":"continue"):"inbound";
  }
  internal string Next(PlayerState player,AirbaseInfo home){
   if(Stage==null||!Matches(player,home))return null;
   if(!Arrival&&Stage=="depart"&&!player.Grounded&&player.AltitudeAglM>5)return "handoff";
   if(!Surface(player,home,out bool clear,out bool near,out bool final))
    return Arrival&&Stage=="land"&&!player.Grounded?"waveoff":null;
   if(Arrival){
    if(player.Grounded&&near&&(Stage=="land"||Stage=="continue"||Stage=="inbound"))return "landed";
    if(Stage=="land"&&!player.Grounded&&!clear&&final)return "waveoff";
    if((Stage=="inbound"||Stage=="continue")&&clear)return "land";
   }else{
    if(Stage=="hold"&&clear)return "depart";
   }
   return null;
  }
  internal void Commit(string action){Stage=action;}
 }
}
