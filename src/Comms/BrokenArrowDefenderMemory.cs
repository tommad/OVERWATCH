using System;using System.Collections.Generic;using RadioChatter.Game;
namespace RadioChatter.Comms {
 internal sealed class BrokenArrowDefenderMemory {
  sealed class Entry{internal float FirstInside,LastInside,LastSeen,LostAt=-1;internal bool Inside;}
  readonly Dictionary<uint,Entry> _units=new Dictionary<uint,Entry>();
  internal void Observe(Snapshot s,StrategicDefenseInfo b,Func<UnitLifecycleInfo,bool> combat){
   if(!s.HasUnitSnapshot)return;float radius=b.CaptureRadiusM+500;
   foreach(var u in s.UnitLifecycles){
    _units.TryGetValue(u.Id,out var item);bool inside=GPos.Distance2D(u.Position,b.Position)<=radius;
    if(u.Disabled){if(item!=null&&inside&&s.Time-item.LastInside<=15)Lost(u.Id,s.Time);continue;}
    if(!u.IsFriendly||!u.IsGroundVehicle||!combat(u)||!inside){if(item!=null&&item.LostAt<0){item.Inside=false;item.FirstInside=float.NaN;}continue;}
    if(item==null)_units[u.Id]=item=new Entry{FirstInside=s.Time};if(item.LostAt>=0)continue;
    if(!item.Inside||float.IsNaN(item.FirstInside))item.FirstInside=s.Time;item.LastInside=item.LastSeen=s.Time;item.Inside=true;
   }
  }
  internal void Lost(uint id,float now){if(_units.TryGetValue(id,out var u)&&u.LostAt<0&&u.Inside&&now-u.LastInside<=15){u.LostAt=now;u.Inside=false;}}
  // A destruction event can arrive before the next snapshot. Absence alone never counts as a loss.
  internal void ConfirmedLost(uint id,float now){if(_units.TryGetValue(id,out var u)&&now-u.LastInside<=2)Lost(id,now);}
  internal void Counts(float now,out int strength,out int losses,out int survivors){strength=losses=survivors=0;foreach(var u in _units.Values){if(u.LostAt>=0){if(now-u.LostAt<=120){strength++;losses++;}}else if(u.Inside&&now-u.LastSeen<=3){strength++;survivors++;}}}
  internal float? DefenderSince(IEnumerable<uint> crew,float now){float first=float.PositiveInfinity;foreach(uint id in crew)if(_units.TryGetValue(id,out var u)&&u.LostAt<0&&u.Inside&&now-u.LastSeen<=3)first=Math.Min(first,u.FirstInside);return float.IsPositiveInfinity(first)?(float?)null:first;}
 }
}
