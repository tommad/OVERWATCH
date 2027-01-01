using System;
using Overwatch.Game;
namespace Overwatch.Comms {
 internal enum TowerProcedureStage {None,Inbound,FinalPending,LandingCleared,Landed,Vacated,DepartureHold,DepartureCleared,Airborne,GoAround,LineUp}
 internal enum TowerProcedureAction {None,Inbound,ContinueApproach,LandClear,Vacate,Vacated,HoldShort,DepartureClear,Airborne,GoAround,LineUp}
 internal sealed class TowerProcedureSession {
  internal int AircraftId,AirbaseId,RunwayIndex;
  internal string RunwayName;
  internal bool Arrival;
  bool _landedEvidence;
  float _lastDepartureHoldAt=float.NegativeInfinity;
  internal TowerProcedureStage Stage;
  internal bool ReadbackRevoked;
  internal void RevokeReadback()
  {
   ReadbackRevoked = true;
   Stage = Arrival ? TowerProcedureStage.GoAround : TowerProcedureStage.DepartureHold;
  }
  internal void Reset(){ReadbackRevoked=false;AircraftId=AirbaseId=0;RunwayName=null;Stage=TowerProcedureStage.None;_landedEvidence=false;_lastDepartureHoldAt=float.NegativeInfinity;}
  internal bool HasTrafficRequest(PlayerState player)=>
   !ReadbackRevoked && player.Valid && !player.Destroyed && !player.Ejected &&
   player.AircraftInstanceId==AircraftId && player.Grounded!=Arrival &&
   Stage!=TowerProcedureStage.None && Stage!=TowerProcedureStage.Landed &&
   Stage!=TowerProcedureStage.Vacated && Stage!=TowerProcedureStage.GoAround && Stage!=TowerProcedureStage.Airborne;

  // Only provisional selections can move. Refresh before asking the host so
  // an old runway's permission is never applied to a new surface.
  internal bool Refresh(PlayerState player,AirbaseInfo home){
   if(home.InstanceId!=AirbaseId||!HasTrafficRequest(player))return false;
   bool pending=Arrival ? Stage==TowerProcedureStage.Inbound||Stage==TowerProcedureStage.FinalPending
                        : Stage==TowerProcedureStage.DepartureHold||Stage==TowerProcedureStage.LineUp;
   if(!pending)return false;
   int selected=TowerRunwaySelection.Select(home.Runways,player);
   if(selected<0)return false;
   var r=home.Runways[selected];
   if(r.Index==RunwayIndex&&r.Name==RunwayName)return false;
   // The approach sector can pick a strip while the player is still on
   // downwind. Change only for an actual final or a new native assignment.
   if(!r.NativeAssigned&&TryRunway(home,out var old)){
    if(Arrival ? old.NativeAssigned||!r.CenterlineFinal||old.CenterlineFinal
               : !r.PlayerOnRunway||old.PlayerOnRunway)return false;
   }
   RunwayIndex=r.Index;RunwayName=r.Name;
   if(!Arrival)Stage=TowerProcedureStage.DepartureHold;
   return true;
  }
  internal bool Begin(PlayerState player,AirbaseInfo home,bool arrival){
   if(!player.Valid||player.Destroyed||player.Ejected||player.Grounded==arrival)return false;
   if(AircraftId!=player.AircraftInstanceId||AirbaseId!=home.InstanceId||Arrival!=arrival)ReadbackRevoked=false;
   if(AircraftId==player.AircraftInstanceId&&AirbaseId==home.InstanceId&&Arrival==arrival&&Stage!=TowerProcedureStage.None&&Stage!=TowerProcedureStage.Vacated&&Stage!=TowerProcedureStage.Airborne&&Stage!=TowerProcedureStage.GoAround&&Stage!=TowerProcedureStage.Landed){
    Refresh(player,home);
    if(TryRunway(home,out _))return true;
   }
   int selected=TowerRunwaySelection.Select(home.Runways,player);
   if(selected<0)return false;
   var r=home.Runways[selected];AircraftId=player.AircraftInstanceId;AirbaseId=home.InstanceId;Arrival=arrival;RunwayIndex=r.Index;RunwayName=r.Name;
   Stage=arrival?TowerProcedureStage.Inbound:TowerProcedureStage.DepartureHold;_landedEvidence=false;_lastDepartureHoldAt=float.NegativeInfinity;return true;
  }
  internal bool TryRunway(AirbaseInfo home,out RunwayInfo runway){
   runway=default;if(home.InstanceId!=AirbaseId||home.Runways==null)return false;
   foreach(var candidate in home.Runways)if(candidate.Index==RunwayIndex&&candidate.Name==RunwayName){runway=candidate;return Arrival?candidate.Landing:candidate.Takeoff;}
   return false;
  }
  internal static bool CanLand(PlayerState player,RunwayInfo runway){
   if(!player.Valid||player.Destroyed||player.Ejected||player.Grounded||!player.GearDown||
      !runway.Landing||!runway.PlayerOnFinal||!runway.TrafficKnown||runway.TrafficConflict)return false;
   if(runway.QueueRequired&&(!runway.QueueKnown||!runway.QueueLand))return false;
   if(runway.NativeLandingClearance)return true;
   // The HUD overlay can have no assignment for a human pilot. Only use
   // a fresh runway-specific host grant with observed native registration.
   // Never override an explicit assignment that has not cleared landing.
   return !runway.NativeAssigned&&runway.NativeArrivalRegistered&&runway.CenterlineFinal&&
    !runway.PlayerOnRunway&&runway.QueueRequired&&runway.QueuePosition==1;
  }
  internal static string LandingHold(PlayerState pilot,RunwayInfo r){
   if(!r.TrafficKnown||r.QueueRequired&&!r.QueueKnown)return "Waiting for traffic information.";
   if(r.TrafficConflict)return "Conflicting traffic. Await clearance.";
   if(r.QueueRequired&&r.QueuePosition>1)return "Number "+r.QueuePosition+" for landing.";
   if(!pilot.GearDown)return "Check landing gear.";
   if(!r.PlayerOnFinal){
    int heading=(int)Math.Round(r.HeadingDeg)%360;
    if(heading<=0)heading+=360;
    return "Join final, heading "+heading.ToString("000")+".";
   }
   if(r.QueueRequired&&!r.QueueLand)return "Waiting for runway release.";
   return "Waiting for landing authorization.";
  }
  internal static bool CanLineUp(PlayerState player,RunwayInfo runway)=>player.Grounded&&runway.Takeoff&&runway.TrafficKnown&&!runway.TrafficConflict&&runway.QueueRequired&&runway.QueueKnown&&runway.QueueLineUp;
  internal static bool CanDepart(PlayerState player,RunwayInfo runway){
   float length=GPos.Distance2D(runway.Start,runway.End);
   float angle=Math.Abs(((player.HeadingDeg-runway.HeadingDeg+540)%360)-180);
   bool atDepartureEnd=runway.PlayerOnRunway&&length>50&&GPos.Distance2D(player.Position,runway.Start)<length*.25f&&angle<20;
   return player.Grounded&&runway.Takeoff&&(runway.NativeDepartureReady||atDepartureEnd)&&runway.TrafficKnown&&!runway.TrafficConflict&&(!runway.QueueRequired||runway.QueueKnown&&runway.QueueTakeoff);
  }
  internal TowerProcedureAction RequestLanding(PlayerState player,AirbaseInfo home){
   ReadbackRevoked=false;
   if(!Begin(player,home,true)||!TryRunway(home,out var r))return TowerProcedureAction.None;
   if(ConflictGoAround(player,r))return TowerProcedureAction.GoAround;
   return CanLand(player,r)?TowerProcedureAction.LandClear:TowerProcedureAction.ContinueApproach;
  }
  internal TowerProcedureAction RequestDeparture(PlayerState player,AirbaseInfo home){
   ReadbackRevoked=false;
   if(!Begin(player,home,false)||!TryRunway(home,out var r))return TowerProcedureAction.None;
   if((!r.QueueRequired||r.PlayerOnRunway||Stage==TowerProcedureStage.LineUp||Stage==TowerProcedureStage.DepartureCleared)&&CanDepart(player,r))return TowerProcedureAction.DepartureClear;
   return CanLineUp(player,r)&&Stage!=TowerProcedureStage.DepartureCleared?TowerProcedureAction.LineUp:TowerProcedureAction.HoldShort;
  }
  internal bool DepartureHoldUpdateDue(PlayerState player,float now,float lastQueueUpdate)=>!Arrival&&
   Stage==TowerProcedureStage.DepartureHold&&player.Grounded&&player.AircraftInstanceId==AircraftId&&
   now-Math.Max(_lastDepartureHoldAt,lastQueueUpdate)>=35;
  internal TowerProcedureAction Next(PlayerState player,AirbaseInfo home){
   if(ReadbackRevoked||!player.Valid||player.Destroyed||player.Ejected||player.AircraftInstanceId!=AircraftId||Stage==TowerProcedureStage.None)return TowerProcedureAction.None;
   if(home.InstanceId!=AirbaseId)return TowerProcedureAction.None;
   // Handoff depends on confirmed liftoff, even if a new snapshot has
   // already retired the runway assignment.
   if(!Arrival&&Stage==TowerProcedureStage.DepartureCleared&&!player.Grounded&&player.AltitudeAglM>5)return TowerProcedureAction.Airborne;
   Refresh(player,home);
   if(!TryRunway(home,out var r))return Stage==TowerProcedureStage.LandingCleared&&!_landedEvidence&&!player.Grounded?TowerProcedureAction.GoAround:TowerProcedureAction.None;
   if(!Arrival){
    if(Stage==TowerProcedureStage.DepartureCleared&&player.Grounded&&player.SpeedMs<5&&r.QueueRequired&&(!r.QueueKnown||!r.QueueTakeoff))return TowerProcedureAction.HoldShort;
    // Native runway occupancy can be true at the edge of the strip before the
    // aircraft has reached the threshold or lined up with the departure heading.
    if(Stage==TowerProcedureStage.DepartureHold&&CanLineUp(player,r))return r.PlayerOnRunway&&CanDepart(player,r)?TowerProcedureAction.DepartureClear:TowerProcedureAction.LineUp;
    if(Stage==TowerProcedureStage.LineUp&&player.Grounded&&r.QueueKnown&&r.TrafficConflict)return TowerProcedureAction.HoldShort;
    if((Stage==TowerProcedureStage.LineUp||Stage==TowerProcedureStage.DepartureHold&&!r.QueueRequired)&&CanDepart(player,r))return TowerProcedureAction.DepartureClear;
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
  internal void Commit(TowerProcedureAction action,float now=float.NegativeInfinity){switch(action){
   case TowerProcedureAction.Inbound:Stage=TowerProcedureStage.Inbound;break;
   case TowerProcedureAction.ContinueApproach:Stage=TowerProcedureStage.FinalPending;break;
   case TowerProcedureAction.LandClear:Stage=TowerProcedureStage.LandingCleared;break;
   case TowerProcedureAction.Vacate:Stage=TowerProcedureStage.Landed;break;
   case TowerProcedureAction.Vacated:Stage=TowerProcedureStage.Vacated;break;
   case TowerProcedureAction.HoldShort:Stage=TowerProcedureStage.DepartureHold;if(now>_lastDepartureHoldAt)_lastDepartureHoldAt=now;break;
   case TowerProcedureAction.DepartureClear:Stage=TowerProcedureStage.DepartureCleared;break;
   case TowerProcedureAction.LineUp:Stage=TowerProcedureStage.LineUp;break;
   case TowerProcedureAction.Airborne:Stage=TowerProcedureStage.Airborne;break;
   case TowerProcedureAction.GoAround:Stage=TowerProcedureStage.GoAround;break;
  }}
 }
}
