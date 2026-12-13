using System;
using System.Collections.Generic;
namespace RadioChatter.Game {
 internal sealed class StrategicReleaseDedup {
  struct Stamp {internal int Ammo;internal float Time;}
  readonly Dictionary<long,Stamp> _last=new Dictionary<long,Stamp>();float _clock=-1;
  internal bool Admit(long station,int remaining,float now){
   if(station==0||float.IsNaN(now)||float.IsInfinity(now))return false;
   if(now<_clock)_last.Clear();_clock=now;
   if(_last.TryGetValue(station,out var prior)&&prior.Ammo==remaining&&Math.Abs(prior.Time-now)<.001f)return false;
   if(_last.Count>=1024)_last.Clear();_last[station]=new Stamp{Ammo=remaining,Time=now};return true;
  }
 }
}
