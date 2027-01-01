using System;
using Overwatch.Game;
namespace Overwatch.Comms {
 internal static class TowerRunwaySelection {
  // Independent cross-check for human flights where the AI approach flag
  // is unset. Use the operating threshold, never an invented reciprocal.
  internal static bool OnCenterlineFinal(PlayerState player,RunwayInfo runway){
   if(!player.Valid||player.Destroyed||player.Ejected||player.Grounded||!runway.Landing||runway.PlayerOnRunway)return false;
   double dx=runway.End.x-runway.Start.x,dz=runway.End.z-runway.Start.z;
   double length=Math.Sqrt(dx*dx+dz*dz);
   if(!(length>50)||double.IsInfinity(length))return false;
   double x=runway.Start.x-player.Position.x,z=runway.Start.z-player.Position.z;
   double ahead=(x*dx+z*dz)/length,lateral=Math.Abs(x*dz-z*dx)/length;
   double height=player.Position.y-runway.Start.y;
   double heading=Math.Atan2(dx,dz)*180/Math.PI;
   double angle=Math.Abs(Math.IEEERemainder(player.HeadingDeg-heading,360));
   return ahead>=20&&ahead<=5556&&lateral<=Math.Min(450,65+ahead*.11)&&
    angle<=20&&height>=-15&&height<=80+ahead*.15;
  }

  internal static int Select(RunwayInfo[] runways,PlayerState player){
   if(runways==null)return -1;
   for(int i=0;i<runways.Length;i++)if(runways[i].NativeAssigned&&(player.Grounded?runways[i].Takeoff:runways[i].Landing)&&!float.IsNaN(runways[i].HeadingDeg)&&!float.IsInfinity(runways[i].HeadingDeg))return i;
   // Prefer the strip actually occupied over a nearby parallel taxi/departure
   // lane, but never override an explicit native assignment above.
   int best=-1;float score=float.PositiveInfinity;
   bool occupied=false,established=false;
   for(int i=0;i<runways.Length;i++){
    var r=runways[i];if(player.Grounded?!r.Takeoff:!r.Landing)continue;
    if(float.IsNaN(r.HeadingDeg)||float.IsInfinity(r.HeadingDeg))continue;
    float distance=DistanceFromSegment(player.Position,r.Start,r.End);
    float angle=Math.Abs(((player.HeadingDeg-r.HeadingDeg+540)%360)-180);
    // On the ground, choose the physical strip nearby. Airborne, prefer the
    // game's current operating direction matching the aircraft's approach.
    float candidate=distance+(player.Grounded?angle*2:angle*40);
    if(float.IsNaN(candidate)||float.IsInfinity(candidate))continue;
    bool onStrip=player.Grounded&&r.PlayerOnRunway;
    bool final=!player.Grounded&&r.CenterlineFinal;
    if(onStrip&&!occupied||final&&!established||onStrip==occupied&&final==established&&candidate<score){
     best=i;score=candidate;occupied=onStrip;established=final;
    }
   }
   return best;
  }
  internal static float DistanceFromSegment(GPos p,GPos a,GPos b){
   float dx=b.x-a.x,dz=b.z-a.z,length=dx*dx+dz*dz;
   float t=length<=.001f?0:Math.Max(0,Math.Min(1,((p.x-a.x)*dx+(p.z-a.z)*dz)/length));
   float x=p.x-a.x-t*dx,z=p.z-a.z-t*dz;return (float)Math.Sqrt(x*x+z*z);
  }
 }
}
