using System;
using Overwatch.Game;

namespace Overwatch.Comms {
 internal static class TowerDepartureContext {
  internal const string Advisory = "You're outside local tower control. Departure from your present position is at your discretion. Contact Overwatch on Command once airborne.";
  static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
  static bool Position(GPos p) => Finite(p.x) && Finite(p.y) && Finite(p.z);
  static float Radius(AirbaseInfo field) => Finite(field.RadiusM) && field.RadiusM > 0 ? field.RadiusM : 0;
  static bool OnSurface(AirbaseInfo b,GPos position) {
   if(b.Runways!=null)foreach(var runway in b.Runways)if(runway.PlayerOnRunway)return true;
   if(b.LandingPads!=null)foreach(var pad in b.LandingPads)
    if(pad.RadiusM>0&&GPos.Distance2D(position,pad.Position)<=pad.RadiusM)return true;
   return false;
  }

  internal static bool TryLocalController(Snapshot s, Predicate<AirbaseInfo> supports, out AirbaseInfo field) {
   field = default;
   if(s == null || !s.InMission || !s.Player.Valid || s.Player.Destroyed || s.Player.Ejected || !Position(s.Player.Position) || supports == null) return false;
   float best = float.PositiveInfinity;bool onSurface=false;
   foreach(var candidate in s.FriendlyAirbases) {
    if(candidate.InstanceId == 0 || !Position(candidate.Position)) continue;
    float distance = GPos.Distance2D(s.Player.Position, candidate.Position);
    if(distance>Math.Max(1500,Radius(candidate)+2500)||!supports(candidate))continue;
    bool occupied=s.Player.Grounded&&OnSurface(candidate,s.Player.Position);
    if(onSurface&&!occupied)continue;
    if(occupied==onSurface&&(distance>best||distance==best&&candidate.InstanceId>=field.InstanceId))continue;
    field=candidate;best=distance;onSurface=occupied;
   }
   return field.InstanceId != 0;
  }
  static readonly Predicate<AirbaseInfo> Supported=TowerVoiceStation.Supports;
  internal static bool GroundStation(Snapshot s,out AirbaseInfo field) {
   field=default;
   return s!=null&&s.Player.Grounded&&TryLocalController(s,Supported,out field);
  }

  internal const float CarrierRangeM=6000f;
  internal static float LandRangeM(float radius)=>Math.Max(4500,Math.Min(8000,radius+3000));
  internal static bool CarrierController(AirbaseInfo b) =>
   b.IsCarrier&&b.InstanceId!=0&&Position(b.Position)&&Supported(b);

  // A nearby ship must not take a grounded aircraft off its own tower.
  // Keep the existing airborne range, choosing the nearest deck deterministically.
  internal static bool LocalCarrier(Snapshot s,out AirbaseInfo carrier) {
   carrier=default;
   if(s==null||!s.InMission||!s.Player.Valid||s.Player.Destroyed||s.Player.Ejected||!Position(s.Player.Position))return false;
   if(s.Player.Grounded) {
    if(!GroundStation(s,out var home)||!home.IsCarrier)return false;
    carrier=home;return true;
   }
   float best=CarrierRangeM;
   foreach(var b in s.FriendlyAirbases) {
    if(!CarrierController(b))continue;
    float d=GPos.Distance2D(s.Player.Position,b.Position);
    if(d<best||d==best&&carrier.InstanceId!=0&&b.InstanceId<carrier.InstanceId){best=d;carrier=b;}
   }
   if(carrier.InstanceId==0)return false;
   // In overlapping areas use the closer local tower. A land departure
   // should not immediately tune away from its handoff on weight-off-wheels.
   foreach(var field in s.FriendlyAirbases) {
    if(field.IsCarrier||field.InstanceId==0||!Position(field.Position))continue;
    float d=GPos.Distance2D(s.Player.Position,field.Position);
    if(d<=best&&d<=LandRangeM(Radius(field))&&Supported(field)){carrier=default;return false;}
   }
   return true;
  }

  internal static bool AtFriendlyDepartureSite(Snapshot s) {
   if(s == null || !s.InMission || !s.Player.Valid || s.Player.Destroyed || s.Player.Ejected || !Position(s.Player.Position)) return false;
   foreach(var field in s.FriendlyAirbases)
    if(field.InstanceId != 0 && Position(field.Position) && GPos.Distance2D(s.Player.Position, field.Position) <= Math.Max(500, Radius(field) + 500)) return true;
   return false;
  }
 }
}
