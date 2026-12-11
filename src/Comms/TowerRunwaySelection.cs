using System;
using RadioChatter.Game;
namespace RadioChatter.Comms {
 internal static class TowerRunwaySelection {
  internal static int Select(RunwayInfo[] runways,PlayerState player){
   if(runways==null)return -1;
   for(int i=0;i<runways.Length;i++)if(runways[i].NativeAssigned&&(player.Grounded?runways[i].Takeoff:runways[i].Landing)&&!float.IsNaN(runways[i].HeadingDeg)&&!float.IsInfinity(runways[i].HeadingDeg))return i;
   int best=-1;float score=float.PositiveInfinity;
   for(int i=0;i<runways.Length;i++){
    var r=runways[i];if(player.Grounded?!r.Takeoff:!r.Landing)continue;
    if(float.IsNaN(r.HeadingDeg)||float.IsInfinity(r.HeadingDeg))continue;
    float distance=DistanceFromSegment(player.Position,r.Start,r.End);
    float angle=Math.Abs(((player.HeadingDeg-r.HeadingDeg+540)%360)-180);
    // On the ground, choose the physical strip nearby. Airborne, prefer the
    // game's current operating direction matching the aircraft's approach.
    float candidate=distance+(player.Grounded?angle*2:angle*40);
    if(candidate<score){best=i;score=candidate;}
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
