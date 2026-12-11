using System;
using RadioChatter.Game;
namespace RadioChatter.Comms {
 internal enum TowerProcedureStage {None,Inbound,FinalPending,LandingCleared,Landed,Vacated,DepartureHold,DepartureCleared,Airborne,GoAround,LineUp}
 internal enum TowerProcedureAction {None,Inbound,ContinueApproach,LandClear,Vacate,Vacated,HoldShort,DepartureClear,Airborne,GoAround,LineUp}
 internal sealed class TowerProcedureSession {
  internal int AircraftId,AirbaseId,RunwayIndex;
  internal string RunwayName;
  internal bool Arrival;
  bool _landedEvidence;
  internal TowerProcedureStage Stage;
  internal void Reset(){AircraftId=AirbaseId=0;RunwayName=null;Stage=TowerProcedureStage.None;_landedEvidence=false;}
  internal bool Begin(PlayerState player,AirbaseInfo home,bool arrival){
   if(AircraftId==player.AircraftInstanceId&&AirbaseId==home.InstanceId&&Arrival==arrival&&Stage!=TowerProcedureStage.None&&Stage!=TowerProcedureStage.Vacated&&Stage!=TowerProcedureStage.Airborne&&Stage!=TowerProcedureStage.GoAround&&TryRunway(home,out _))return true;
   int selected=-1;
   if(home.Runways!=null)for(int i=0;i<home.Runways.Length;i++)if(home.Runways[i].NativeAssigned&&(arrival?home.Runways[i].Landing:home.Runways[i].Takeoff)){selected=i;break;}
   if(selected<0)selected=TowerRunwaySelection.Select(home.Runways,player);
   if(selected<0)return false;
   var r=home.Runways[selected];AircraftId=player.AircraftInstanceId;AirbaseId=home.InstanceId;Arrival=arrival;RunwayIndex=r.Index;RunwayName=r.Name;
   Stage=arrival?TowerProcedureStage.Inbound:TowerProcedureStage.DepartureHold;_landedEvidence=false;return true;
  }
  internal bool TryRunway(AirbaseInfo home,out RunwayInfo runway){
   runway=default;if(home.InstanceId!=AirbaseId||home.Runways==null)return false;
   // The game's actual approach assignment supersedes an early provisional choice.
   if(Arrival&&(Stage==TowerProcedureStage.Inbound||Stage==TowerProcedureStage.FinalPending))foreach(var candidate in home.Runways)if(candidate.NativeAssigned&&candidate.Landing){RunwayIndex=candidate.Index;RunwayName=candidate.Name;break;}
   foreach(var candidate in home.Runways)if(candidate.Index==RunwayIndex&&candidate.Name==RunwayName){runway=candidate;return Arrival?candidate.Landing:candidate.Takeoff;}
   return false;
  }
  internal static bool CanLand(PlayerState player,RunwayInfo runway)=>!player.Grounded&&player.GearDown&&runway.Landing&&runway.PlayerOnFinal&&runway.NativeLandingClearance&&runway.TrafficKnown&&!runway.TrafficConflict&&(!runway.QueueRequired||runway.QueueKnown&&runway.QueueLand);
  internal static bool CanDepart(PlayerState player,RunwayInfo runway){
   float length=GPos.Distance2D(runway.Start,runway.End);
   float angle=Math.Abs(((player.HeadingDeg-runway.HeadingDeg+540)%360)-180);
   bool atDepartureEnd=runway.PlayerOnRunway&&length>50&&GPos.Distance2D(player.Position,runway.Start)<length*.25f&&angle<20;
   return player.Grounded&&runway.Takeoff&&(runway.NativeDepartureReady||atDepartureEnd)&&runway.TrafficKnown&&!runway.TrafficConflict&&(!runway.QueueRequired||runway.QueueKnown&&runway.QueueTakeoff);
  }
  internal TowerProcedureAction RequestLanding(PlayerState player,AirbaseInfo home){
   if(!Begin(player,home,true)||!TryRunway(home,out var r))return TowerProcedureAction.None;
   if(ConflictGoAround(player,r))return TowerProcedureAction.GoAround;
   return CanLand(player,r)?TowerProcedureAction.LandClear:TowerProcedureAction.ContinueApproach;
  }
  internal TowerProcedureAction RequestDeparture(PlayerState player,AirbaseInfo home){
   if(!Begin(player,home,false)||!TryRunway(home,out var r))return TowerProcedureAction.None;
   if(r.QueueRequired&&Stage!=TowerProcedureStage.LineUp&&Stage!=TowerProcedureStage.DepartureCleared)return r.QueueKnown&&r.QueueLineUp?TowerProcedureAction.LineUp:TowerProcedureAction.HoldShort;
   return CanDepart(player,r)?TowerProcedureAction.DepartureClear:TowerProcedureAction.HoldShort;
  }
  internal TowerProcedureAction Next(PlayerState player,AirbaseInfo home){
   if(player.AircraftInstanceId!=AircraftId||Stage==TowerProcedureStage.None)return TowerProcedureAction.None;
   if(!TryRunway(home,out var r))return Stage==TowerProcedureStage.LandingCleared&&!_landedEvidence&&!player.Grounded?TowerProcedureAction.GoAround:TowerProcedureAction.None;
   if(!Arrival){
    if(Stage==TowerProcedureStage.DepartureCleared&&player.Grounded&&player.SpeedMs<5&&r.QueueRequired&&(!r.QueueKnown||!r.QueueTakeoff))return TowerProcedureAction.HoldShort;
    if(Stage==TowerProcedureStage.DepartureHold&&r.QueueRequired&&r.QueueKnown&&r.QueueLineUp)return TowerProcedureAction.LineUp;
    if((Stage==TowerProcedureStage.LineUp||Stage==TowerProcedureStage.DepartureHold&&!r.QueueRequired)&&CanDepart(player,r))return TowerProcedureAction.DepartureClear;
    if(Stage==TowerProcedureStage.DepartureCleared&&!player.Grounded&&player.AltitudeAglM>5)return TowerProcedureAction.Airborne;
    return TowerProcedureAction.None;
   }
   if(player.Grounded&&r.PlayerOnRunway)_landedEvidence=true;
   if(player.Grounded&&_landedEvidence&&r.TrafficKnown&&!r.PlayerOnRunway&&(Stage==TowerProcedureStage.Inbound||Stage==TowerProcedureStage.FinalPending||Stage==TowerProcedureStage.LandingCleared))return TowerProcedureAction.Vacated;
   if(player.Grounded&&r.PlayerOnRunway&&(Stage==TowerProcedureStage.Inbound||Stage==TowerProcedureStage.FinalPending||Stage==TowerProcedureStage.LandingCleared))return TowerProcedureAction.Vacate;
   if(Stage==TowerProcedureStage.Landed&&player.Grounded&&r.TrafficKnown&&!r.PlayerOnRunway)return TowerProcedureAction.Vacated;
   if(ConflictGoAround(player,r))return TowerProcedureAction.GoAround;
   if(Stage==TowerProcedureStage.Inbound||Stage==TowerProcedureStage.FinalPending){
    if(CanLand(player,r))return TowerProcedureAction.LandClear;
    if(Stage==TowerProcedureStage.Inbound&&r.PlayerOnFinal)return TowerProcedureAction.ContinueApproach;
   }
   return TowerProcedureAction.None;
  }
  internal bool ConflictGoAround(PlayerState player,RunwayInfo runway)=>Arrival&&!_landedEvidence&&!player.Grounded&&runway.TrafficKnown&&runway.TrafficConflict&&runway.PlayerOnFinal&&
   (Stage==TowerProcedureStage.Inbound||Stage==TowerProcedureStage.FinalPending||Stage==TowerProcedureStage.LandingCleared)&&GPos.Distance2D(player.Position,runway.Start)<3500;
  internal void Commit(TowerProcedureAction action){switch(action){
   case TowerProcedureAction.Inbound:Stage=TowerProcedureStage.Inbound;break;
   case TowerProcedureAction.ContinueApproach:Stage=TowerProcedureStage.FinalPending;break;
   case TowerProcedureAction.LandClear:Stage=TowerProcedureStage.LandingCleared;break;
   case TowerProcedureAction.Vacate:Stage=TowerProcedureStage.Landed;break;
   case TowerProcedureAction.Vacated:Stage=TowerProcedureStage.Vacated;break;
   case TowerProcedureAction.HoldShort:Stage=TowerProcedureStage.DepartureHold;break;
   case TowerProcedureAction.DepartureClear:Stage=TowerProcedureStage.DepartureCleared;break;
   case TowerProcedureAction.LineUp:Stage=TowerProcedureStage.LineUp;break;
   case TowerProcedureAction.Airborne:Stage=TowerProcedureStage.Airborne;break;
   case TowerProcedureAction.GoAround:Stage=TowerProcedureStage.GoAround;break;
  }}
 }
}
