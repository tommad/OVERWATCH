using System;
using RadioChatter.Game;
namespace RadioChatter.Comms
{
    internal static class SupportLocationPolicy
    {
        internal static string ImportantBase(Snapshot snapshot,GroundSupportGroup group,float now)
        {
            if(now<group.LastAttackAt||now-group.LastAttackAt>20||!group.SpeechMemory.NeedsLocation(group.Position.x,group.Position.z))return null;
            if(group.Delivery.EngagementLosses==0&&!group.Urgency.IsUrgent(now,true,false))return null;
            string result=null;float best=float.PositiveInfinity;
            foreach(var b in snapshot.FriendlyAirbases){
                string name=RadioLocation.Name(b.Name,b.InternalName);if(b.IsCarrier||name==null||name=="unnamed airfield")continue;
                float radius=float.IsNaN(b.RadiusM)||float.IsInfinity(b.RadiusM)?100:Math.Max(100,Math.Min(750,b.RadiusM));
                float distance=GPos.Distance2D(group.Position,b.Position);if(float.IsNaN(distance)||distance>radius+350||distance>=best)continue;
                int attackers=0;
                foreach(uint id in group.Threats.ActiveIds){
                    float at=group.Threats.LastAttackAt(id);if(now<at||now-at>20)continue;
                    foreach(var u in snapshot.UnitLifecycles)if(u.Id==id){if(u.IsGroundVehicle&&!u.IsFriendly&&!u.Disabled&&!u.IsMissile&&GPos.Distance2D(u.Position,b.Position)<=radius+1500)attackers++;break;}
                }
                if(attackers<2)continue;
                best=distance;result=distance<=radius?"at "+name:"just "+CasBriefingSession.Direction(b.Position,group.Position)+" of "+name;
            }
            return result;
        }
    }
}
