using System;using System.Collections.Generic;using RadioChatter.Game;
namespace RadioChatter.Comms{
 internal sealed class TacticalRoutineFact{
  internal uint GroupId,SpeakerId,ContactId;
  internal string Callsign,Key;
  internal float At;
  internal int Epoch;
  internal GPos Position;
  internal bool Native,Engaging,UnderAttack;
  internal string Direction,Kind,Delivery="composed";
 }
 // Observations establish candidate reports. Only actual completed playback commits
 // per-group repeat memory. Missing recordings never fall through to live speech.
 internal sealed class TacticalRoutineFacts{
  private sealed class Trace{
   internal GPos Anchor;
   internal float LastMovementReport,StoppedAt=float.PositiveInfinity,LastContactAt=float.NegativeInfinity;
   internal uint LastContact;
   internal bool Moving,StopReported;
   internal string LastContactKey,LastContactDelivery;
  }
  private readonly Dictionary<uint,Trace> _traces=new Dictionary<uint,Trace>();
  private float _nextAt,_lastTime;
  private int _cursor;
  private readonly TacticalCombatEvidence _native;
  internal TacticalRoutineFacts(TacticalCombatEvidence native=null){_native=native;}
  internal int Epoch{get;private set;}
  internal void Reset(){Epoch++;_traces.Clear();_cursor=0;_nextAt=_lastTime=0;}
  private static bool Moving(UnitLifecycleInfo u)=>u.Velocity.x*u.Velocity.x+u.Velocity.z*u.Velocity.z>=4f;
  private static bool Finite(GPos p)=>!float.IsNaN(p.x)&&!float.IsNaN(p.z)&&!float.IsInfinity(p.x)&&!float.IsInfinity(p.z);
  private static bool Speaker(Snapshot s,FriendlyGroundFormation g,out UnitLifecycleInfo unit){foreach(var u in s.UnitLifecycles)if(g.Members.Contains(u.Id)&&u.IsFriendly&&u.IsGroundVehicle&&!u.Disabled&&Finite(u.Position)){unit=u;return true;}unit=default(UnitLifecycleInfo);return false;}
  internal TacticalRoutineFact Next(Snapshot s,IList<FriendlyGroundFormation> groups,ISet<uint> engaged=null){
   if(!s.InMission){Reset();return null;}if(s.Time<_lastTime)Reset();_lastTime=s.Time;
   if(!s.HasUnitSnapshot||s.Time<_nextAt||groups.Count==0)return null;
   // A bounded emission rate also prevents a fresh mission's groups reporting at once.
   for(int i=0;i<groups.Count;i++){
    int index=(_cursor+i)%groups.Count;var g=groups[index];if(g.Id==0||string.IsNullOrWhiteSpace(g.Callsign)||!Speaker(s,g,out var u))continue;
    bool busy=engaged!=null&&engaged.Contains(g.Id);
    bool moving=Moving(u);
    if(!_traces.TryGetValue(g.Id,out var t)){_traces[g.Id]=t=new Trace{Anchor=u.Position,Moving=moving,LastMovementReport=s.Time};continue;}
    if(t.Moving&&!moving)t.StoppedAt=s.Time;
    if(moving){t.StoppedAt=float.PositiveInfinity;t.StopReported=false;}t.Moving=moving;
    TacticalRoutineFact fact=null;
    if(_native!=null&&_native.TryGroup(g.Members,s.Time,out var observation)){
     UnitLifecycleInfo observer=default,target=default;foreach(var unit in s.UnitLifecycles){if(unit.Id==observation.Observer)observer=unit;if(unit.Id==observation.Target)target=unit;}
     if(observer.Id!=0&&observer.IsFriendly&&!observer.Disabled&&target.Id!=0&&!target.IsFriendly&&!target.Disabled){
      bool firing=_native.Fresh(observer.Id,target.Id,s.Time,true);string direction=!firing&&observer.HasHeading?TacticalCombatEvidence.Direction(observer.Position,target.Position,observer.HeadingDeg):null;
      string key=firing&&observation.Kind!="aircraft"?"tac_engaging_"+observation.Kind:direction!=null?"tac_contact_"+direction:observation.Kind=="aircraft"?"tac_report_aircraft":"tac_sighting_"+observation.Kind;
      fact=new TacticalRoutineFact{ContactId=target.Id,SpeakerId=observer.Id,Key=key,Native=true,Engaging=firing,Direction=direction,Kind=observation.Kind,Delivery=direction!=null?"urgent":firing?"focused":"composed"};
     }
    }
    if(fact==null&&!busy&&_native==null)foreach(var c in s.Contacts){
     if(c.Id==0||!c.Observed||c.IsMissile||!Finite(c.Position)||GPos.Distance2D(u.Position,c.Position)>4000f||c.Id==t.LastContact&&s.Time-t.LastContactAt<240f)continue;
     string key=null;
     foreach(var enemy in s.UnitLifecycles)if(enemy.Id==c.Id&&!enemy.IsFriendly&&!enemy.Disabled&&!enemy.IsMissile){key=enemy.IsHelicopter?"tac_report_helicopter":enemy.IsAircraft?"tac_report_aircraft":enemy.IsGroundVehicle?"tac_report_ground":null;break;}
     if(key==null)continue;
     fact=new TacticalRoutineFact{ContactId=c.Id,Key=key};break;
    }
    if(fact==null&&!busy&&moving&&s.Time-t.LastMovementReport>=180f&&GPos.Distance2D(t.Anchor,u.Position)>=200f)fact=new TacticalRoutineFact{Key="tac_moving"};
    if(fact==null&&!busy&&!moving&&!t.StopReported&&s.Time-t.StoppedAt>=20f)fact=new TacticalRoutineFact{Key="tac_stationary"};
    if(fact==null)continue;
    fact.Epoch=Epoch;fact.GroupId=g.Id;if(fact.SpeakerId==0)fact.SpeakerId=u.Id;fact.Callsign=g.Callsign;fact.Position=u.Position;fact.At=s.Time;_cursor=(index+1)%groups.Count;return fact;
   }return null;
  }
  internal void Queued(float now,string combatDelivery=null){_nextAt=now+(combatDelivery=="desperate"?12f:combatDelivery=="urgent"?18f:25f);}
  internal bool CanReport(TacticalRoutineFact f,float now)=>!_traces.TryGetValue(f.GroupId,out var t)||f.ContactId==0||t.LastContact!=f.ContactId||t.LastContactKey!=f.Key||t.LastContactDelivery!=f.Delivery||now-t.LastContactAt>=(f.UnderAttack&&f.Delivery=="desperate"?45:f.UnderAttack&&f.Delivery=="urgent"?60:f.Engaging?90:240);
  internal void Heard(TacticalRoutineFact fact,float now){
   if(fact.Epoch!=Epoch)return;
   if(!_traces.TryGetValue(fact.GroupId,out var t))return;
    if(fact.ContactId!=0){t.LastContact=fact.ContactId;t.LastContactAt=now;t.LastContactKey=fact.Key;t.LastContactDelivery=fact.Delivery;}
   else{t.Anchor=fact.Position;t.LastMovementReport=now;if(fact.Key=="tac_stationary")t.StopReported=true;}
  }
  internal static bool StillTrue(Snapshot s,TacticalRoutineFact f){
   if(s==null||!s.InMission||!s.HasUnitSnapshot||s.Time-f.At>20f||s.Time<f.At)return false;
   UnitLifecycleInfo speaker=default(UnitLifecycleInfo);foreach(var u in s.UnitLifecycles)if(u.Id==f.SpeakerId){speaker=u;break;}
   if(speaker.Id==0||!speaker.IsFriendly||speaker.Disabled||!speaker.IsGroundVehicle)return false;
   if(f.Native){
    if(!TacticalCombatEvidence.Current.Fresh(f.SpeakerId,f.ContactId,s.Time,f.Engaging))return false;
    foreach(var target in s.UnitLifecycles)if(target.Id==f.ContactId){if(target.Disabled||target.IsFriendly)return false;return f.Direction==null||speaker.HasHeading&&TacticalCombatEvidence.Direction(speaker.Position,target.Position,speaker.HeadingDeg)==f.Direction;}return false;
   }
   if(f.ContactId!=0){foreach(var u in s.UnitLifecycles)if(u.Id==f.ContactId&&(u.Disabled||u.IsFriendly))return false;foreach(var c in s.Contacts)if(c.Id==f.ContactId&&c.Observed&&!c.IsMissile&&GPos.Distance2D(speaker.Position,c.Position)<=4000f)return true;return false;}
   return f.Key=="tac_moving"?Moving(speaker):f.Key=="tac_stationary"&&!Moving(speaker);
  }
 }
}
