using System;
using RadioChatter.Game;

namespace RadioChatter.Comms {
 // Independent of Tower's currently selected arrival field. Observe the ground
 // departure and takeoff; joining airborne cannot establish a home base.
 internal sealed class PlayerSortieHome {
  int _mission,_aircraft,_faction,_candidate,_groundSamples,_airSamples,_home;
  float _last=float.NegativeInfinity;
  internal void Clear(){_mission=_aircraft=_faction=_candidate=_groundSamples=_airSamples=_home=0;_last=float.NegativeInfinity;}
  internal void Observe(Snapshot s) {
   if(s==null||!s.InMission||!s.Player.Valid||s.Player.Destroyed||s.Player.Ejected){Clear();return;}
   if(s.MissionInstanceId!=_mission||s.Player.AircraftInstanceId!=_aircraft||s.LocalFactionInstanceId!=_faction||s.Time<_last){Clear();_mission=s.MissionInstanceId;_aircraft=s.Player.AircraftInstanceId;_faction=s.LocalFactionInstanceId;}
   if(s.Time==_last)return;_last=s.Time;
   if(s.Player.Grounded) {
    _airSamples=0;
    // Slow ground observations exclude a low approach or a brief runway touch.
    if(!PlayerRecoveryPolicy.Finite(s.Player.Position)){_candidate=_groundSamples=0;return;}
    AirbaseInfo nearest=default;float distance=float.PositiveInfinity;
    foreach(var b in s.FriendlyAirbases) {
     if(b.InstanceId==0||!PlayerRecoveryPolicy.Finite(b.Position))continue;
     bool available=true;foreach(var control in s.BaseControls)if(control.Id==b.InstanceId&&(!control.Friendly||control.Disabled)){available=false;break;}
     if(!available)continue;
     float d=GPos.Distance2D(s.Player.Position,b.Position);
     float radius=Math.Max(250,float.IsNaN(b.RadiusM)||float.IsInfinity(b.RadiusM)?250:b.RadiusM+250);
     if(d<=radius&&d<distance){nearest=b;distance=d;}
    }
    if(nearest.InstanceId==0){_candidate=_groundSamples=0;return;}
    // Retain an observed apron/taxi origin during the actual takeoff roll.
    // High speed by itself cannot establish a new departure candidate.
    if(s.Player.SpeedMs>35){if(_candidate!=nearest.InstanceId||_groundSamples<2)_candidate=_groundSamples=0;return;}
    if(_candidate!=nearest.InstanceId){_candidate=nearest.InstanceId;_groundSamples=0;}
    _groundSamples=Math.Min(2,_groundSamples+1);return;
   }
   if(_candidate!=0&&_groundSamples>=2&&++_airSamples>=2){_home=_candidate;_candidate=_groundSamples=_airSamples=0;}
  }
  internal bool IsHome(Snapshot s,AirbaseInfo field)=>s!=null&&s.InMission&&s.Player.Valid&&!s.Player.Destroyed&&!s.Player.Ejected&&s.MissionInstanceId==_mission&&s.Player.AircraftInstanceId==_aircraft&&s.LocalFactionInstanceId==_faction&&s.Time>=_last&&_home!=0&&field.InstanceId==_home&&PlayerRecoveryPolicy.Usable(s,field);
 }
}
