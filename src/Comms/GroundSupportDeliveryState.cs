using System.Collections.Generic;
namespace RadioChatter.Comms
{
    // Pure event-backed state. One wreck cannot become multiple casualties through polling.
    internal sealed class GroundSupportDeliveryState
    {
        private readonly HashSet<uint> _observedAlive=new HashSet<uint>();
        private readonly HashSet<uint> _knownLost=new HashSet<uint>();
        private readonly Queue<KeyValuePair<uint,float>> _recent=new Queue<KeyValuePair<uint,float>>();
        private float _lastAttack=float.NegativeInfinity;
        private float _firstAttack=float.NaN,_firstReport=float.NaN;
        private int _lossesAtFirstReport;
        private int _engagementLossBaseline, _peakDeliveryStage;
        private readonly HashSet<uint> _combatMembers=new HashSet<uint>(),_engagementCombatMembers=new HashSet<uint>();
        internal int EngagementStrength => _engagementMembers.Count;
        internal int EngagementCombatStrength => _engagementCombatMembers.Count;
        internal int EngagementCombatLosses {get{int n=0;foreach(uint id in _engagementCombatMembers)if(_knownLost.Contains(id))n++;return n;}}
        internal int KnownCombatSurvivors {get{int n=0;foreach(uint id in _engagementCombatMembers)if(_observedAlive.Contains(id))n++;return n;}}
        internal bool WasLost(uint id)=>_knownLost.Contains(id);
        internal void ObserveCombatMember(uint id){if(_observedAlive.Contains(id)){_combatMembers.Add(id);if(!float.IsNegativeInfinity(_lastAttack))_engagementCombatMembers.Add(id);}}
        private readonly HashSet<uint> _engagementMembers=new HashSet<uint>();
        internal int EngagementLosses => System.Math.Max(0,_knownLost.Count-_engagementLossBaseline);
        internal int KnownSurvivors => _observedAlive.Count;
        internal int TotalLosses => _knownLost.Count;
        internal bool HasReported => !float.IsNaN(_firstReport);
        internal string LastReportDelivery {get;private set;}
        internal void ReportDelivery(string delivery)
        {LastReportDelivery=delivery;_peakDeliveryStage=System.Math.Max(_peakDeliveryStage,delivery=="desperate"?2:delivery=="urgent"?1:0);}
        internal string CompletionDelivery(float now)
        {
            // Recent-loss expiry and a lull in shooting must not erase this engagement's
            // emotional history. Severe depletion can be real even if no desperate hail aired.
            int stage=System.Math.Max(_peakDeliveryStage,Stage(now));
            // The strongest breathless recording is deliberately rare: at least three
            // confirmed losses and three quarters of this engagement's tracked group.
            if(EngagementLosses>=3 && EngagementLosses*4>=_engagementMembers.Count*3)return "desperate";
            if(stage>=1 || EngagementLosses>0)return "urgent";
            return "composed";
        }
        private void RememberPressure(float now)
        {_peakDeliveryStage=System.Math.Max(_peakDeliveryStage,Stage(now));}
        internal string AcknowledgementDelivery(float now)
        {
            int stage=Stage(now);
            if(stage<0)return "composed";
            if(stage==2||LastReportDelivery=="desperate")return "desperate";
            if(stage==1||LastReportDelivery=="urgent")return "urgent";
            return "composed";
        }
        internal void ObserveAlive(uint id)
        {if(id!=0&&!_knownLost.Contains(id)){_observedAlive.Add(id);if(!float.IsNegativeInfinity(_lastAttack))_engagementMembers.Add(id);}}
        internal void Attack(float now)
        {
            if(now-_lastAttack>60f){_firstReport=float.NaN;_lossesAtFirstReport=_knownLost.Count;LastReportDelivery=null;
                _engagementLossBaseline=_knownLost.Count;_peakDeliveryStage=0;_engagementMembers.Clear();foreach(uint id in _observedAlive)_engagementMembers.Add(id);_engagementCombatMembers.Clear();foreach(uint id in _combatMembers)if(_observedAlive.Contains(id))_engagementCombatMembers.Add(id);}
            if(now-_lastAttack>20f)_firstAttack=now;
            _lastAttack=now;
            RememberPressure(now);
        }
        internal void Report(float now)
        {if(float.IsNaN(_firstReport)){_firstReport=now;_lossesAtFirstReport=_knownLost.Count;}RememberPressure(now);}
        internal bool CanEarlyReport(float now)
        {return float.IsNaN(_firstReport)&&Stage(now)==0&&now-_firstAttack>=4f;}
        internal bool Lost(uint id,float now)
        {
            if(id==0||!_observedAlive.Contains(id)||!_knownLost.Add(id))return false;
            _observedAlive.Remove(id);_recent.Enqueue(new KeyValuePair<uint,float>(id,now));RememberPressure(now);return true;
        }
        internal bool ConfirmedLost(uint id,float now)
        {if(id==0||_knownLost.Contains(id))return false;_observedAlive.Add(id);return Lost(id,now);}
        internal int RecentLosses(float now)
        {while(_recent.Count>0&&now-_recent.Peek().Value>90f)_recent.Dequeue();return _recent.Count;}
        internal int Stage(float now)
        {
            if(now-_lastAttack>20f)return -1;
            int losses=System.Math.Min(RecentLosses(now),EngagementLosses);
            if(losses==0)return 0;
            // Panic needs waiting AND increasing losses after the first report. Existing
            // losses alone do not make every first caller immediately desperate.
            return losses>=2&&!float.IsNaN(_firstReport)&&now-_firstReport>=60f&&_knownLost.Count>_lossesAtFirstReport?2:1;
        }
        internal string Delivery(float now)
        {int s=Stage(now);return s<0?null:s==0?"under_fire":s==1?"vehicle_lost":"mounting_losses";}
        internal bool ShouldEscalate(float now,float lastHail,int lastStage)
        {return Stage(now)>lastStage&&Stage(now)>0&&now-lastHail>=30f;}
        internal bool ShouldUpdateAccepted(float now,float acceptedAt,int lossBaseline,float lastHail,int lastStage)
        {return now-acceptedAt>=60f&&TotalLosses>lossBaseline&&ShouldEscalate(now,lastHail,lastStage);}
    }
}
