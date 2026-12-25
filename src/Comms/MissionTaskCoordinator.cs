using System;
using System.Collections.Generic;
using System.Linq;
using Overwatch.Game;
using Overwatch.Speech;
namespace Overwatch.Comms
{
    internal sealed class MissionTaskCoordinator
    {
        internal bool Active;
        internal uint TargetId;
        internal uint KeyId;
        internal readonly List<uint> TargetIds=new List<uint>();
        readonly HashSet<uint> _destroyed=new HashSet<uint>();
        internal GPos Position;
        internal string Label;
        internal FlightMissionRole Role;
        private float _seenAt;
        internal string FailureReason;
        internal bool Destroyed(uint id)
        {
            if(!Active||id==0||!TargetIds.Contains(id))return false;
            _destroyed.Add(id);foreach(uint member in TargetIds)if(!_destroyed.Contains(member)){if(_destroyed.Contains(TargetId))TargetId=member;return false;}
            Clear();return true;
        }
        internal void Clear(){Position=default;_trackRequired.Clear();Active=false;TargetId=KeyId=0;Label=null;TargetIds.Clear();_destroyed.Clear();}
        private static UnitLifecycleInfo Unit(Snapshot s,uint id)
        {foreach(var u in s.UnitLifecycles)if(u.Id==id)return u;return default(UnitLifecycleInfo);}
        internal bool TryAssign(Snapshot s,FlightMissionRole role,string pilot,string station,out string reply,uint exactTarget=0,IEnumerable<uint> exactTargets=null)
        {
            var candidate = new MissionTaskCoordinator();
            if (!candidate.TrySelect(s, role, pilot, station, out reply, exactTarget, exactTargets))
            { FailureReason = candidate.FailureReason; return false; }
            if (exactTargets != null && !new HashSet<uint>(candidate.TargetIds).SetEquals(exactTargets))
            { FailureReason = "One or more requested targets are no longer available."; reply = null; return false; }
            Clear();
            Active = candidate.Active; TargetId = candidate.TargetId; KeyId = candidate.KeyId;
            TargetIds.AddRange(candidate.TargetIds);
            foreach(uint id in TargetIds)
                if(role==FlightMissionRole.Sead || Unit(s,id).RequiresTrack || s.TryCurrentContact(id,out var c)&&c.IsAirDefense)
                    _trackRequired.Add(id);
            Position = candidate.Position; Label = candidate.Label;
            Role = candidate.Role; _seenAt = candidate._seenAt; FailureReason = null;
            return true;
        }
        private bool TrySelect(Snapshot s,FlightMissionRole role,string pilot,string station,out string reply,uint exactTarget,IEnumerable<uint> exactTargets)
        {
            Clear();reply=null;Role=role;FailureReason="No currently observed enemy target matches that role within eighty kilometers.";
            if(role==FlightMissionRole.None)return false;
            float best=float.PositiveInfinity;ContactInfo chosen=default(ContactInfo);string roleName=Name(role);
            foreach(var c in s.Contacts)
            {
                if(exactTarget!=0&&c.Id!=exactTarget)continue;
                if(!MapTaskBoardPolicy.MissionEligible(s,c,role))continue;
                float distance=GPos.Distance2D(s.Player.Position,c.Position);if(distance>80000f)continue;
                float score=distance;
                if(role==FlightMissionRole.Cas)
                {
                    float friendly=float.PositiveInfinity;
                    foreach(var f in s.UnitLifecycles)if(f.IsFriendly&&f.IsGroundVehicle&&!f.Disabled)friendly=Math.Min(friendly,GPos.Distance2D(f.Position,c.Position));
                    // Prefer close support, but a known ground target remains useful tasking
                    // even when friendly ground units have not reached its area yet.
                    score=distance*.3f+Math.Min(friendly,20000f);
                }
                if(score<best){best=score;chosen=c;}
            }
            if(float.IsPositiveInfinity(best))return false;
            Active=true;TargetId=KeyId=chosen.Id;TargetIds.Add(chosen.Id);Position=chosen.Position;_seenAt=s.Time;
            if(exactTargets!=null)foreach(uint id in exactTargets)
                if(!TargetIds.Contains(id)&&MapTaskBoardPolicy.KnownMissionTarget(s,role,id))TargetIds.Add(id);
            if(string.IsNullOrWhiteSpace(chosen.DisplayName))chosen.DisplayName=role==FlightMissionRole.Sead?"enemy radar emitter":"enemy target";
            Label=roleName+" — "+(TargetIds.Count>1?TargetIds.Count+"-vehicle convoy/group":chosen.DisplayName);
            string location=RadioLocation.Relative(s,Position);
            reply=pilot+", "+station+". "+roleName+" task: "+chosen.DisplayName+(location.Length>0?", "+location:"")+". Bearing "+NumberSpeech.Bearing(GPos.Bearing(s.Player.Position,Position))+", "+RadioText.FormatRange(GPos.Distance2D(s.Player.Position,Position),s.Units)+". Marked red on your map and HUD.";
            return true;
        }
        readonly HashSet<uint> _trackRequired=new HashSet<uint>();
        internal bool TracksCurrent(Snapshot s)
        {
            foreach(uint id in _trackRequired)
            {
                if(_destroyed.Contains(id))continue;
                if(s==null || !s.TryCurrentContact(id,out var contact) || contact.IsAircraft)return false;
                var u=Unit(s,id);
                if(u.Id!=id||u.IsFriendly||u.IsAircraft||u.IsMissile||u.Disabled)return false;
            }
            return true;
        }
        internal string Update(Snapshot s)
        {
            if(!Active)return null;
            foreach(var u in s.UnitLifecycles)if(u.Disabled&&TargetIds.Contains(u.Id))_destroyed.Add(u.Id);
            uint anchor=0;foreach(uint id in TargetIds)if(!_destroyed.Contains(id)){anchor=id;break;}
            if(anchor==0){Clear();return "All assigned targets destroyed. Task complete.";}
            if(!TracksCurrent(s)){Clear();return "Datalink track lost. Task marker cleared. Request fresh tasking."; }
            if(_destroyed.Contains(TargetId))TargetId=anchor;
            int seen=0;GPos center=default(GPos);
            foreach(var c in s.Contacts)if(TargetIds.Contains(c.Id)&&!_destroyed.Contains(c.Id)&&c.Observed){center.x+=c.Position.x;center.y+=c.Position.y;center.z+=c.Position.z;seen++;}
            if(seen>0){Position=new GPos(center.x/seen,center.y/seen,center.z/seen);_seenAt=s.Time;}
            if(s.Time-_seenAt>60f){Clear();return "Assigned target track is stale. Red task marker cleared. Request fresh tasking.";}
            return null;
        }
        internal string Vector(Snapshot s,string pilot,string station)
        {
            if(!Active||!TracksCurrent(s))return pilot+", "+station+". No current target track.";
            string location=RadioLocation.Relative(s,Position);
            return pilot+", "+station+". "+Label+". Last observed bearing "+NumberSpeech.Bearing(GPos.Bearing(s.Player.Position,Position))+", "+RadioText.FormatRange(GPos.Distance2D(s.Player.Position,Position),s.Units)+"."+(location.Length>0?" Target is "+location+".":"");
        }
        internal static string Name(FlightMissionRole role)
        {switch(role){case FlightMissionRole.Cas:return "CAS";case FlightMissionRole.Cap:return "CAP intercept";case FlightMissionRole.Sead:return "SEAD";case FlightMissionRole.MaritimeStrike:return "Maritime strike";case FlightMissionRole.SearchAndDestroy:return "Search and destroy";default:return "Strike";}}
    }
}
