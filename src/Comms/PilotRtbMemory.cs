using System;using System.Collections.Generic;
namespace RadioChatter.Comms {
 internal sealed class PilotRtbMemory {
  internal static readonly PilotRtbMemory Current=new PilotRtbMemory();
  private sealed class State {internal float Fuel=float.NegativeInfinity,Rearm=float.NegativeInfinity,LastReport=float.NegativeInfinity;internal bool Returning;}
  private readonly Dictionary<uint,State> _states=new Dictionary<uint,State>();private float _time;
  internal void Reset(){_states.Clear();_time=0;}
  private State Get(uint id,float now){if(id==0||float.IsNaN(now)||float.IsInfinity(now))return null;if(now<_time)Reset();_time=now;if(!_states.TryGetValue(id,out var state)){if(_states.Count>=2048)_states.Clear();_states[id]=state=new State();}return state;}
  internal void FuelInsufficient(uint id,float now){var s=Get(id,now);if(s!=null)s.Fuel=now;}
  internal void RearmRequested(uint id,float now){var s=Get(id,now);if(s!=null)s.Rearm=now;}
  internal void Leave(uint id,float now){var s=Get(id,now);if(s!=null)s.Returning=false;}
  internal string Enter(uint id,float now,bool realTransition,bool airborne,bool alive,bool damaged,bool depleted=false){
   var s=Get(id,now);if(s==null||!realTransition||!airborne||!alive)return null;s.Returning=true;if(now-s.LastReport<120)return null;s.LastReport=now;
   // Native fuel-check results outrank a recent low-ammo rearm request. A
   // heading change or proximity to an airfield never invents either reason.
   return now-s.Fuel<=5?"air_rtb_fuel":now-s.Rearm<=60?(depleted?"air_rtb_winchester":"air_rtb_rearm"):damaged?"air_rtb_damage":"air_rtb_generic";
  }
  internal bool Returning(uint id,float now){var s=Get(id,now);return s!=null&&s.Returning;}
 }
}
