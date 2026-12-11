using System;
using System.Collections.Generic;
namespace RadioChatter.Comms
{
    internal enum StatusMemberState { Unknown, FriendlyAlive, ConfirmedLost }
    internal sealed class StatusCheckFacts
    {
        internal int Survivors,ConfirmedLost,Unresolved,EngagementLosses;
        internal bool Complete,CombatIneffective,HeavilyDepleted;
        internal string Delivery,Category;
        internal static StatusCheckFacts Capture(IEnumerable<uint> members,Func<uint,StatusMemberState> observe,
            int engagementLosses,int engagementStrength,int combatStrength,int combatLosses,int combatSurvivors,string priorDelivery)
        {
            var facts=new StatusCheckFacts{EngagementLosses=engagementLosses};var seen=new HashSet<uint>();
            foreach(uint id in members){if(id==0||!seen.Add(id))continue;switch(observe(id)){
                case StatusMemberState.FriendlyAlive:facts.Survivors++;break;
                case StatusMemberState.ConfirmedLost:facts.ConfirmedLost++;break;
                default:facts.Unresolved++;break;}}
            facts.Complete=seen.Count>0&&facts.Unresolved==0&&engagementLosses>=0&&engagementStrength>=engagementLosses&&
                engagementLosses<=facts.ConfirmedLost&&combatStrength>=combatLosses+combatSurvivors&&combatLosses>=0&&
                combatLosses<=engagementLosses&&combatSurvivors>=0&&combatSurvivors<=facts.Survivors;
            facts.CombatIneffective=facts.Complete&&facts.Survivors>0&&combatStrength>=3&&combatLosses>=3&&
                combatLosses*4>=combatStrength*3&&combatSurvivors<=1;
            facts.HeavilyDepleted=engagementLosses>=2&&engagementStrength>0&&engagementLosses*2>=engagementStrength;
            facts.Category=facts.CombatIneffective?"ineffective":facts.HeavilyDepleted?"heavy":engagementLosses>0?"losses":"ready";
            facts.Delivery=facts.CombatIneffective?"desperate":engagementLosses>0||priorDelivery=="urgent"||priorDelivery=="desperate"?"urgent":"composed";
            return facts;
        }
    }
    // Main-thread exchange: only actual completed speech advances a turn, not subtitles,
    // queue insertion, a holding response, or elapsed estimated audio duration.
    internal sealed class StatusCheckExchange
    {
        internal int Step {get;private set;}
        internal bool Queued {get;private set;}=true;
        internal bool Canceled {get;private set;}
        internal bool Done => Canceled||Step>=4;
        internal float ReadyAt {get;private set;}
        internal float Deadline {get;private set;}
        internal string FactsToken,RegroupCallsign;
        internal uint RegroupId;
        private readonly float _quietSeconds;
        internal StatusCheckExchange(float now,float quietSeconds)
        {_quietSeconds=Math.Max(0,quietSeconds);Deadline=now+90f;}
        internal bool Ready(float now)=>!Done&&!Queued&&Step>0&&now>=ReadyAt&&now<=Deadline;
        internal bool CanPlay(int step,float now)=>!Done&&Queued&&Step==step&&now<=Deadline;
        internal void MarkQueued(float now){Queued=true;Deadline=now+90f;}
        internal void Finished(int step,float now)
        {if(!CanPlay(step,now))return;Queued=false;Step++;ReadyAt=now+(step==0?_quietSeconds:1.5f);Deadline=now+90f;}
        internal void Tick(float now){if(!Done&&now>Deadline)Cancel();}
        internal void Cancel(){Canceled=true;Queued=false;}
    }
    internal struct RegroupCandidate
    {
        internal uint Id;
        internal string Callsign,Kind;
        internal int Survivors;
        internal double DistanceM;
        internal bool Friendly,UnderFire,OverlapsCaller;
    }
    internal static class RegroupSelection
    {
        internal static bool Compatible(string a,string b)=>a==b||
            ((a=="Armor"||a=="Mechanized")&&(b=="Armor"||b=="Mechanized"));
        internal static bool TrySelect(IEnumerable<RegroupCandidate> candidates,uint ownId,string ownCallsign,string kind,int ownSurvivors,float range,out RegroupCandidate selected)
        {
            selected=default;bool found=false;
            foreach(var c in candidates){
                if(c.Id==0||c.Id==ownId||string.IsNullOrWhiteSpace(c.Callsign)||c.Callsign==ownCallsign||
                    !c.Friendly||c.UnderFire||c.OverlapsCaller||c.Survivors<Math.Max(2,ownSurvivors)||
                    double.IsNaN(c.DistanceM)||double.IsInfinity(c.DistanceM)||c.DistanceM<0||c.DistanceM>range||!Compatible(kind,c.Kind))continue;
                if(!found||c.DistanceM<selected.DistanceM||(c.DistanceM==selected.DistanceM&&c.Id<selected.Id)){selected=c;found=true;}
            }return found;
        }
    }
}
