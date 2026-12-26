using System;
using System.Collections.Generic;
using Overwatch.Game;
using Overwatch.Speech;
namespace Overwatch.Comms {
 internal static class MapMissionGrouping {
  static UnitLifecycleInfo Unit(Snapshot s,uint id){foreach(var u in s.UnitLifecycles)if(u.Id==id)return u;return default(UnitLifecycleInfo);}
  internal static bool Together(UnitLifecycleInfo a,UnitLifecycleInfo b){
   if(a.Id==0||b.Id==0||!a.IsGroundVehicle||!b.IsGroundVehicle||a.Disabled||b.Disabled||a.IsFriendly||b.IsFriendly||!MapTaskBoardPolicy.Finite(a.Position)||!MapTaskBoardPolicy.Finite(b.Position))return false;
   float distance=GPos.Distance2D(a.Position,b.Position);if(distance>1500)return false;
   if(a.HasMovementGoal&&b.HasMovementGoal&&GPos.Distance2D(a.MovementGoal,b.MovementGoal)<150)return true;
   double aa=a.Velocity.x*a.Velocity.x+a.Velocity.z*a.Velocity.z,bb=b.Velocity.x*b.Velocity.x+b.Velocity.z*b.Velocity.z;
   return distance<=800&&aa>=4&&bb>=4&&(a.Velocity.x*b.Velocity.x+a.Velocity.z*b.Velocity.z)/Math.Sqrt(aa*bb)>.85;
  }
  internal static List<MapTaskRow> Fold(Snapshot s,List<MapTaskRow> candidates){
   var result=new List<MapTaskRow>();var used=new HashSet<uint>();
   // Stable seeds keep the same convoy row across harmless contact ordering changes.
   candidates.Sort((a,b)=>a.TargetId.CompareTo(b.TargetId));
   foreach(var row in candidates){
    if(!used.Add(row.TargetId))continue;var seed=Unit(s,row.TargetId);var ids=new List<uint>{row.TargetId};
    if(row.Role!=FlightMissionRole.Sead&&seed.IsGroundVehicle)foreach(var other in candidates){
     if(ids.Count>=12)break;
     if(other.Role==FlightMissionRole.Sead||used.Contains(other.TargetId)||!Together(seed,Unit(s,other.TargetId)))continue;
     used.Add(other.TargetId);ids.Add(other.TargetId);
    }
    row.TargetIds=ids.ToArray();
    if(ids.Count>1){
     row.Role=FlightMissionRole.Cas;row.Title="CONVOY STRIKE / "+ids.Count+" CONTACTS";
     row.Description="Observed convoy/group: "+ids.Count+" hostile vehicles sharing a movement goal or close formation. Accept assigns all listed tracks.";
     row.Position=default(GPos);
     foreach(uint id in ids){foreach(var c in s.Contacts)if(c.Id==id){row.Position.x+=c.Position.x;row.Position.y+=c.Position.y;row.Position.z+=c.Position.z;break;}}
     row.Position.x/=ids.Count;row.Position.y/=ids.Count;row.Position.z/=ids.Count;
     row.DistanceM=GPos.Distance2D(s.Player.Position,row.Position);
    }
    result.Add(row);
   }
   result.Sort(MapTaskBoardPolicy.Compare);return result;
  }
 }
}
