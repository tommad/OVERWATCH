using System;
namespace RadioChatter.Comms{
 internal static class NavalImpactPrediction{
  // Constant-relative-velocity near-pass estimate, not knowledge of a future hit.
  internal static bool IsImminent(float dx,float dy,float dz,float vx,float vy,float vz,float length){
   double distance2=(double)dx*dx+(double)dy*dy+(double)dz*dz;
   double speed2=(double)vx*vx+(double)vy*vy+(double)vz*vz;
   double approach=(double)dx*vx+(double)dy*vy+(double)dz*vz;
   if(double.IsNaN(distance2)||double.IsInfinity(distance2)||double.IsNaN(speed2)||double.IsInfinity(speed2)||float.IsNaN(length)||float.IsInfinity(length)||length<=0||distance2<=1||distance2>3500d*3500||speed2<400||approach<=0)return false;
   double time=approach/speed2;if(time>8)return false;
   double x=dx-vx*time,y=dy-vy*time,z=dz-vz*time;
   double radius=Math.Max(15,Math.Min(60,length*.18+10));
   return x*x+y*y+z*z<=radius*radius;
  }
 }
}
