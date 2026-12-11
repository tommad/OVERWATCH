using System;using System.Collections.Generic;using RadioChatter.Game;
namespace RadioChatter.Comms {
 internal struct TacticalCombatObservation {internal uint Observer,Target;internal float SeenAt,FiredAt,Heading;internal GPos ObserverPosition,TargetPosition;internal string Kind;}
 internal sealed class TacticalCombatEvidence {
  internal static readonly TacticalCombatEvidence Current=new TacticalCombatEvidence();
  private readonly Dictionary<ulong,TacticalCombatObservation> _items=new Dictionary<ulong,TacticalCombatObservation>();private float _time;
  internal int Count=>_items.Count;
  internal void Reset(){_items.Clear();_time=0;}
  internal void Observe(uint observer,uint target,float now,GPos position,GPos targetPosition,float heading,string kind,bool fired){
   if(observer==0||target==0||observer==target||float.IsNaN(now)||float.IsInfinity(now))return;
   if(now<_time)Reset();_time=now;ulong key=((ulong)observer<<32)|target;
   if(!_items.TryGetValue(key,out var item)){
    if(_items.Count>=512){ulong oldest=0;float stamp=float.PositiveInfinity;foreach(var pair in _items)if(Math.Max(pair.Value.SeenAt,pair.Value.FiredAt)<stamp){oldest=pair.Key;stamp=Math.Max(pair.Value.SeenAt,pair.Value.FiredAt);}_items.Remove(oldest);}
    item=new TacticalCombatObservation{SeenAt=float.NegativeInfinity,FiredAt=float.NegativeInfinity};
   }
   item.Observer=observer;item.Target=target;item.Heading=heading;item.Kind=kind;item.ObserverPosition=position;item.TargetPosition=targetPosition;
   if(fired)item.FiredAt=now;else item.SeenAt=now;_items[key]=item;
  }
  internal bool Fresh(uint observer,uint target,float now,bool fired){if(now<_time){Reset();return false;}if(!_items.TryGetValue(((ulong)observer<<32)|target,out var item))return false;float at=fired?item.FiredAt:item.SeenAt;return now>=at&&now-at<=(fired?4:10);}
  internal bool TryGroup(ICollection<uint> members,float now,out TacticalCombatObservation found){
   found=default;if(now<_time){Reset();return false;}float best=float.NegativeInfinity;bool firing=false;
   foreach(var item in _items.Values){if(!members.Contains(item.Observer))continue;bool shot=Fresh(item.Observer,item.Target,now,true);float at=shot?item.FiredAt:item.SeenAt;if(!shot&&!Fresh(item.Observer,item.Target,now,false))continue;if(firing&&!shot)continue;if(shot&&!firing||at>best){found=item;best=at;firing=shot;}}
   return best>float.NegativeInfinity;
  }
  internal static string Direction(GPos own,GPos target,float heading){float dx=target.x-own.x,dz=target.z-own.z;if(float.IsNaN(heading)||float.IsInfinity(heading)||dx*dx+dz*dz<1||dx*dx+dz*dz>750*750)return null;double angle=(Math.Atan2(dx,dz)*180/Math.PI-heading)%360;if(angle>180)angle-=360;if(angle< -180)angle+=360;return Math.Abs(angle)<=45?"front":Math.Abs(angle)>=135?"rear":angle>0?"right":"left";}
 }
}
