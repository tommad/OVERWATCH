using System;
using System.Collections.Generic;
using Overwatch.Game;
using Overwatch.Speech;
namespace Overwatch.Comms
{
    internal sealed class CasTarget
    {
        internal uint Id;
        internal string Track,Kind;
        internal GPos Position;
        internal float SeenAt;
        internal bool Destroyed,Lost;
    }
    internal sealed class CasReport
    {
        internal string Body;
        internal int Revision,Epoch,HeardVersion;
        internal CasTarget[] SpokenState;
        internal bool Initial,Complete,AddressGround,IsBrief;
        internal CasTarget[] Added,Destroyed,Lost,Reacquired;
    }
    // Facts only: assignment membership comes from a real mission target or the
    // actual attacker IDs reported by the accepted support group, never proximity.
    internal sealed partial class CasBriefingSession
    {
        internal readonly List<CasTarget> Targets=new List<CasTarget>();
        private readonly HashSet<uint> _allowed=new HashSet<uint>();
        private readonly HashSet<uint> _heardIds=new HashSet<uint>(),_heardDestroyed=new HashSet<uint>(),_heardLost=new HashSet<uint>();
        private int _queuedRevision=-1;
        private float _queuedAt=float.NegativeInfinity,_heardAt=float.NegativeInfinity;
        internal int Revision {get;private set;}
        internal bool HasSession {get;private set;}
        internal bool BriefHeard {get;private set;}
        internal int Epoch {get;private set;}
        internal int HeardVersion {get;private set;}
        private bool _groundProgressHeard;
        internal string FriendlyCallsign;
        internal GPos? FriendlyPosition;
        internal int Remaining {get{int n=0;foreach(var t in Targets)if(!t.Destroyed)n++;return n;}}
        internal bool AllDestroyed=>Targets.Count>0&&Remaining==0;
        internal void Reset()
        {Targets.Clear();_allowed.Clear();_heardIds.Clear();_heardDestroyed.Clear();_heardLost.Clear();Revision++;Epoch++;HeardVersion=0;HasSession=false;BriefHeard=false;_groundProgressHeard=false;FriendlyCallsign=null;FriendlyPosition=null;_queuedRevision=-1;_queuedAt=_heardAt=float.NegativeInfinity;}
        internal void Begin(string friendly=null,GPos? position=null)
        {Reset();HasSession=true;FriendlyCallsign=friendly;FriendlyPosition=position;}
        internal bool Contains(uint id){foreach(var t in Targets)if(t.Id==id)return true;return false;}
        private static bool Finite(GPos p)=>!float.IsNaN(p.x)&&!float.IsNaN(p.y)&&!float.IsNaN(p.z)&&!float.IsInfinity(p.x)&&!float.IsInfinity(p.y)&&!float.IsInfinity(p.z);
        internal void MarkDestroyed(uint id)
        {foreach(var t in Targets)if(t.Id==id&&!t.Destroyed){t.Destroyed=true;t.Lost=false;Revision++;return;}}
        internal void Sync(Snapshot snapshot,IEnumerable<uint> permitted,ISet<uint> recentlyReported=null,ISet<uint> confirmedDestroyed=null)
        {
            if(!HasSession)return;
            _allowed.Clear();foreach(uint id in permitted)if(id!=0)_allowed.Add(id);
            // Deterministic registration order makes new track numbering stable.
            var ids=new List<uint>(_allowed);ids.Sort();
            foreach(uint id in ids)
            {
                UnitLifecycleInfo unit=default(UnitLifecycleInfo);foreach(var u in snapshot.UnitLifecycles)if(u.Id==id){unit=u;break;}
                CasTarget target=null;foreach(var t in Targets)if(t.Id==id){target=t;break;}
                if(unit.Id==id&&unit.IsFriendly){if(target!=null&&!target.Lost){target.Lost=true;Revision++;}continue;}
                if(unit.Id==id&&unit.Disabled){if(confirmedDestroyed==null||confirmedDestroyed.Contains(id))MarkDestroyed(id);else if(target!=null&&!target.Lost){target.Lost=true;Revision++;}continue;}
                bool observed=false;GPos position=default(GPos);
                foreach(var c in snapshot.Contacts)if(c.Id==id&&c.Observed&&!c.IsMissile&&Finite(c.Position)){observed=true;position=c.Position;break;}
                bool reported=!unit.RequiresTrack&&recentlyReported!=null&&recentlyReported.Contains(id)&&unit.Id==id&&Finite(unit.Position);
                if(target==null)
                {
                    if(unit.Id!=id||unit.IsMissile||(!observed&&!reported))continue;
                    string track=FriendlyTacticalRegistry.Current.EnsureHostileTrack(unit);if(track==null)continue;
                    target=new CasTarget{Id=id,Track=track,Kind=Kind(unit)};Targets.Add(target);Revision++;
                }
                if(target.Destroyed)continue;
                if(observed||reported)
                {target.Position=observed?position:unit.Position;target.SeenAt=snapshot.Time;if(target.Lost){target.Lost=false;Revision++;}}
                else if((unit.RequiresTrack||snapshot.Time-target.SeenAt>30f)&&!target.Lost){target.Lost=true;Revision++;}
            }
            foreach(var t in Targets)
            {
                if(snapshot.HasUnitSnapshot)foreach(var u in snapshot.UnitLifecycles)if(u.Id==t.Id&&u.Disabled&&!u.IsFriendly&&(confirmedDestroyed==null||confirmedDestroyed.Contains(t.Id))){MarkDestroyed(t.Id);break;}
                if(!t.Destroyed&&!_allowed.Contains(t.Id)&&!t.Lost){t.Lost=true;Revision++;}
            }
        }
        private static string Kind(UnitLifecycleInfo u)
        {
            if(u.IsShip)return "vessel";
            if(u.IsHelicopter)return "helicopter";
            if(u.IsAircraft)return "aircraft";
            string category=GroundThreatCategory.FromRuntime(u.IsGroundVehicle,u.IsAircraft,u.IsHelicopter,u.ModelName,u.TypeCode,u.DefinitionKey);
            return category=="armor"||category=="ground_armor"?"armored vehicle":u.IsGroundVehicle?"ground vehicle":u.IsBuilding?"structure":"target";
        }
        private static string Plural(string kind,int count)=>count==1||kind=="aircraft"?kind:kind+"s";
        internal static string SpokenTrack(string track)
        {string digits=(track??"").Replace("Track ","").TrimStart('0');return "track "+RadioText.SpellDigits(digits.Length==0?"0":digits);}
        private static string TrackList(List<CasTarget> targets)
        {
            return (targets.Count==1?"track ":"tracks ")+TrackNumbers(targets);
        }
        private static string TrackNumbers(List<CasTarget> targets)
        {
            var text=new List<string>();for(int i=0;i<targets.Count&&i<3;i++)text.Add(SpokenTrack(targets[i].Track).Substring(6));
            if(targets.Count>3)return string.Join(", ",text.ToArray())+" and "+NumberSpeech.Natural(targets.Count-3)+" additional tracks";
            if(text.Count<2)return string.Join("",text.ToArray());string last=text[text.Count-1];text.RemoveAt(text.Count-1);return string.Join(", ",text.ToArray())+" and "+last;
        }
        private static string Summary(List<CasTarget> targets)
        {
            var kinds=new Dictionary<string,int>();foreach(var t in targets){if(!kinds.ContainsKey(t.Kind))kinds[t.Kind]=0;kinds[t.Kind]++;}
            var parts=new List<string>();foreach(var p in kinds)parts.Add(NumberSpeech.Natural(p.Value)+" hostile "+Plural(p.Key,p.Value));return string.Join(" and ",parts.ToArray());
        }
        private List<CasTarget> Current()
        {var list=new List<CasTarget>();foreach(var t in Targets)if(!t.Destroyed&&!t.Lost)list.Add(t);return list;}
        internal static string Direction(GPos from,GPos to)
        {string[] names={"north","northeast","east","southeast","south","southwest","west","northwest"};return names[((int)Math.Floor((GPos.Bearing(from,to)+22.5f)/45f))%8];}
        internal string Brief(Snapshot snapshot)
        {
            if(AllDestroyed)return "All assigned hostile tracks destroyed. Task complete.";
            var current=Current();if(current.Count==0)return "Assigned target tracks are not currently confirmed. Destruction unconfirmed. Request an updated target picture.";
            GPos center=default(GPos);foreach(var t in current){center.x+=t.Position.x;center.y+=t.Position.y;center.z+=t.Position.z;}center.x/=current.Count;center.y/=current.Count;center.z/=current.Count;
            string body=string.IsNullOrWhiteSpace(FriendlyCallsign)?"Targets are ":FriendlyCallsign+" is engaged by ";body+=Summary(current)+". Assigned "+(current.Count==1?"target is "+TrackList(current):"tracks are "+TrackNumbers(current))+". ";
            string place=RadioLocation.ForRecording(snapshot,center);if(!string.IsNullOrWhiteSpace(place))body+="Target area "+place+". ";
            if(snapshot.Player.Valid&&Finite(snapshot.Player.Position))body+="Bearing "+NumberSpeech.Bearing(GPos.Bearing(snapshot.Player.Position,center))+", "+RadioText.FormatRange(GPos.Distance2D(snapshot.Player.Position,center),snapshot.Units).Replace("kilometers","klicks").Replace("kilometer","klick")+". ";
            if(FriendlyPosition.HasValue&&Finite(FriendlyPosition.Value))
            {
                float distance=GPos.Distance2D(center,FriendlyPosition.Value);
                body+=distance<100?"Friendlies within one hundred meters of the target area. ":"Friendlies "+(distance<1000?"close ":"")+Direction(center,FriendlyPosition.Value)+" of the target area. ";
            }
            if(Remaining>current.Count)body+=NumberSpeech.Natural(Remaining-current.Count)+" other assigned tracks unconfirmed. ";
            return body.TrimEnd();
        }
        internal CasReport Prepare(Snapshot snapshot,bool forceBrief=false)
        {
            if(!HasSession||Targets.Count==0)return null;
            if(!forceBrief&&(!AllDestroyed&&snapshot.Time-_heardAt<12f||_queuedRevision==Revision&&snapshot.Time-_queuedAt<25f))return null;
            var added=new List<CasTarget>();var destroyed=new List<CasTarget>();var lost=new List<CasTarget>();var reacquired=new List<CasTarget>();
            foreach(var t in Targets){if(!t.Destroyed&&!t.Lost&&!_heardIds.Contains(t.Id))added.Add(t);if(t.Destroyed&&!_heardDestroyed.Contains(t.Id))destroyed.Add(t);if(t.Lost&&!_heardLost.Contains(t.Id))lost.Add(t);if(!t.Destroyed&&!t.Lost&&_heardLost.Contains(t.Id))reacquired.Add(t);}
            string body;
            if(AllDestroyed){if(!forceBrief&&_heardDestroyed.Count==Targets.Count)return null;body=Brief(snapshot);}
            else if(forceBrief||!BriefHeard)body=Brief(snapshot);
            else
            {
                if(added.Count==0&&destroyed.Count==0&&lost.Count==0&&reacquired.Count==0)return null;
                body="";
                if(destroyed.Count>0)
                {
                    if(destroyed.Count<=2){foreach(var t in destroyed)body+=SpokenTrack(t.Track)+" destroyed. ";}
                    else body+=NumberSpeech.Natural(destroyed.Count)+" assigned hostile tracks destroyed. ";
                    body+=NumberSpeech.Natural(Remaining)+(Remaining==1?" remains. ":" remain. ");
                }
                if(added.Count>0)body+="Additional hostiles reported: "+Summary(added)+", "+TrackList(added)+". ";
                if(lost.Count>0)body+=TrackList(lost)+" lost. Destruction unconfirmed. ";
                if(reacquired.Count>0)body+=TrackList(reacquired)+" reacquired. ";
            }
            bool addressGround=BriefHeard&&!AllDestroyed&&!string.IsNullOrWhiteSpace(FriendlyCallsign)&&!_groundProgressHeard&&_heardDestroyed.Count+destroyed.Count>=2;
            var spoken=new List<CasTarget>();foreach(var t in Targets)spoken.Add(new CasTarget{Id=t.Id,Track=t.Track,Kind=t.Kind,Position=t.Position,SeenAt=t.SeenAt,Destroyed=t.Destroyed,Lost=t.Lost});
            return new CasReport{Body=body.Trim(),Revision=Revision,Epoch=Epoch,HeardVersion=HeardVersion,SpokenState=spoken.ToArray(),Initial=!BriefHeard,Complete=AllDestroyed,AddressGround=addressGround,IsBrief=forceBrief||!BriefHeard,Added=added.ToArray(),Destroyed=destroyed.ToArray(),Lost=lost.ToArray(),Reacquired=reacquired.ToArray()};
        }
        internal void Queued(CasReport report,float now){_queuedRevision=report.Revision;_queuedAt=now;}
        internal void Heard(CasReport report,float now)
        {
            // World changes invalidate queued speech, but cannot undo words that
            // actually finished playing. Remember the report's frozen facts only.
            if(!HasSession||report.Epoch!=Epoch||report.HeardVersion!=HeardVersion)return;BriefHeard=true;_heardAt=now;HeardVersion++;
            if(report.AddressGround)_groundProgressHeard=true;
            foreach(var t in report.SpokenState){_heardIds.Add(t.Id);if(t.Destroyed)_heardDestroyed.Add(t.Id);if(t.Lost)_heardLost.Add(t.Id);else _heardLost.Remove(t.Id);}
        }
    }
}
