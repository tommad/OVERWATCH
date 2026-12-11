using System;
using RadioChatter.Game;
namespace RadioChatter.Comms {
 internal sealed class DeckPadProcedureSession {
  internal int AircraftId,BaseId,SurfaceIndex;
  internal bool Arrival,Vertical;
  internal string Stage;
  internal void Reset(){AircraftId=BaseId=0;Stage=null;}
  internal bool Begin(PlayerState player,AirbaseInfo home,bool arrival){
   if(!player.Valid||player.Grounded==arrival)return false;
   if(AircraftId==player.AircraftInstanceId&&BaseId==home.InstanceId&&Arrival==arrival&&Stage!=null&&Stage!="landed"&&Stage!="handoff"&&Stage!="waveoff")return true;
   bool vertical=player.VerticalOperationsSupported;int index=-1;float best=float.PositiveInfinity;
   if(vertical&&home.LandingPads!=null)foreach(var p in home.LandingPads){float d=GPos.Distance2D(player.Position,p.Position);if(p.Assigned){index=p.Index;break;}if(d<best){best=d;index=p.Index;}}
   if(!vertical&&home.IsCarrier&&home.Runways!=null){int selected=TowerRunwaySelection.Select(home.Runways,player);if(selected>=0)index=home.Runways[selected].Index;foreach(var runway in home.Runways)if(runway.NativeAssigned&&(arrival?runway.Landing:runway.Takeoff)){index=runway.Index;break;}}
   if(index<0)return false;
   AircraftId=player.AircraftInstanceId;BaseId=home.InstanceId;Arrival=arrival;Vertical=vertical;SurfaceIndex=index;Stage=arrival?"inbound":"hold";return true;
  }
  internal bool Surface(PlayerState player,AirbaseInfo home,out bool clear,out bool near,out bool final){
   clear=near=final=false;if(home.InstanceId!=BaseId||player.AircraftInstanceId!=AircraftId)return false;
   if(Vertical){if(home.LandingPads!=null)foreach(var p in home.LandingPads)if(p.Index==SurfaceIndex){
    float d=GPos.Distance2D(player.Position,p.Position);near=d<=p.RadiusM;final=d<1000;
    clear=p.TrafficKnown&&!p.Occupied&&p.Available&&(Arrival?p.Assigned&&p.FirstInQueue:near&&player.Grounded);return true;
   }}else if(home.Runways!=null)foreach(var runway in home.Runways)if(runway.Index==SurfaceIndex){
    near=runway.PlayerOnRunway;final=runway.PlayerOnFinal;clear=Arrival?TowerProcedureSession.CanLand(player,runway):TowerProcedureSession.CanDepart(player,runway);return true;
   }
   return false;
  }
  internal string Request(PlayerState player,AirbaseInfo home,bool arrival,bool landing){
   if(!Begin(player,home,arrival)||!Surface(player,home,out bool clear,out _,out _))return null;
   if(!arrival)return clear?"depart":"hold";
   return landing?(clear?"land":"continue"):"inbound";
  }
  internal string Next(PlayerState player,AirbaseInfo home){
   if(Stage==null||!Surface(player,home,out bool clear,out bool near,out bool final))return null;
   if(Arrival){
    if(player.Grounded&&near&&(Stage=="land"||Stage=="continue"||Stage=="inbound"))return "landed";
    if(Stage=="land"&&!player.Grounded&&!clear&&final)return "waveoff";
    if((Stage=="inbound"||Stage=="continue")&&clear)return "land";
   }else{
    if(Stage=="hold"&&clear)return "depart";
    if(Stage=="depart"&&!player.Grounded&&player.AltitudeAglM>5)return "handoff";
   }
   return null;
  }
  internal void Commit(string action){Stage=action;}
 }
}
