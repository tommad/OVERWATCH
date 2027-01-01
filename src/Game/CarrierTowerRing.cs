using System;
using System.Collections.Generic;
using Overwatch.Comms;

namespace Overwatch.Game {
 // Vertices are relative to the ship. A moving deck only translates the graphic.
 internal struct CarrierTowerRing {
  internal float X, Z, Radius;
  internal bool Selected;
  internal static readonly AirspacePoint[] Outline = Circle();

  static AirspacePoint[] Circle() {
   var points = new AirspacePoint[128];
   for(int i=0; i<points.Length; ++i) {
    double angle = 2*Math.PI*i/points.Length;
    points[i] = new AirspacePoint(Math.Cos(angle)*TowerDepartureContext.CarrierRangeM,
                                  Math.Sin(angle)*TowerDepartureContext.CarrierRangeM);
   }
   return points;
  }

  // Use only the game's current friendly, enabled base roster. Do not turn
  // ship positions into fixed sites or feed them into land-sector boundaries.
  internal static int Collect(Snapshot world, float factor, Dictionary<int,CarrierTowerRing> rings) {
   rings.Clear();
   if(world==null || !world.InMission || !TowerAirspacePolicy.Finite(factor) || factor<=0) return 0;
   int active = TowerDepartureContext.LocalCarrier(world,out var deck) ? deck.InstanceId : 0;
   foreach(var field in world.FriendlyAirbases) {
    if(!TowerDepartureContext.CarrierController(field)) continue;
    rings[field.InstanceId] = new CarrierTowerRing {
     X=field.Position.x*factor, Z=field.Position.z*factor,
     Radius=TowerDepartureContext.CarrierRangeM*factor, Selected=field.InstanceId==active
    };
   }
   return active;
  }
 }
}
