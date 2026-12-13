using System;
using System.Collections.Generic;
using System.Globalization;
using RadioChatter.Game;
using RadioChatter.Speech;
using RadioChatter.Audio;
namespace RadioChatter.Comms
{
    internal sealed partial class GroundSupportCoordinator
    {
        private readonly Dictionary<uint,UnitLifecycleInfo> _statusUnits=new Dictionary<uint,UnitLifecycleInfo>();
        private readonly Dictionary<uint,string> _statusKinds=new Dictionary<uint,string>();
        private float _statusNow,_statusSnapshotAt=float.NegativeInfinity,_nextStatusAt;
        private GroundSupportGroup _statusOwner;
        private void CacheStatusSnapshot(Snapshot snapshot)
        {
            _statusNow=snapshot.Time;if(!snapshot.HasUnitSnapshot)return;
            _statusUnits.Clear();foreach(var unit in snapshot.UnitLifecycles)_statusUnits[unit.Id]=unit;
            _statusSnapshotAt=snapshot.Time;
        }
        private string StatusKind(UnitLifecycleInfo unit)
        {
            if(_statusKinds.TryGetValue(unit.Id,out var kind))return kind;
            kind=FormationSymbolPolicy.ForRole(CallsignRoster.Role(unit)).ToString();
            // Mobile artillery is also a combat group even though it uses the generic symbol.
            if(kind=="Generic"&&(unit.AntiSurface>.1f||unit.AntiAir>.1f))kind="Combat";
            if(_statusKinds.Count>4096)_statusKinds.Clear();_statusKinds[unit.Id]=kind;return kind;
        }
        private void ObserveStatusMember(GroundSupportGroup group,UnitLifecycleInfo unit)
        {
            string kind=StatusKind(unit);
            if(group.StatusKind==null||unit.Id==group.AnchorUnitId)group.StatusKind=kind;
            if(kind=="Armor"||kind=="Mechanized"||kind=="AirDefense"||kind=="Combat")group.Delivery.ObserveCombatMember(unit.Id);
        }
        private StatusCheckFacts CaptureStatusFacts(GroundSupportGroup group)
        {
            if(_statusNow-_statusSnapshotAt>2f)return null;
            var facts=StatusCheckFacts.Capture(group.MemberIds,id=>group.Delivery.WasLost(id)?StatusMemberState.ConfirmedLost:
                _statusUnits.TryGetValue(id,out var unit)&&unit.IsFriendly&&unit.IsGroundVehicle&&!unit.Disabled?StatusMemberState.FriendlyAlive:StatusMemberState.Unknown,
                group.Delivery.EngagementLosses,group.Delivery.EngagementStrength,group.Delivery.EngagementCombatStrength,
                group.Delivery.EngagementCombatLosses,group.Delivery.KnownCombatSurvivors,group.Delivery.CompletionDelivery(_statusNow));
            return facts.Complete&&facts.Survivors>0?facts:null;
        }
        private List<RegroupCandidate> NearbyGroups(GroundSupportGroup own)
        {
            var list=new List<RegroupCandidate>();
            foreach(var formation in FriendlyTacticalRegistry.Current.Groups)
                AddRegroupCandidate(list,own,formation.Id,formation.Callsign,formation.Members);
            foreach(var group in _groups)
                if(!group.Closed)AddRegroupCandidate(list,own,group.Id,group.Callsign,group.MemberIds);
            return list;
        }
        private void AddRegroupCandidate(List<RegroupCandidate> list,GroundSupportGroup own,uint id,string callsign,IEnumerable<uint> members)
        {
            int alive=0;double x=0,z=0;bool overlap=false,underFire=false;string kind=null;var ids=new HashSet<uint>();
            foreach(uint member in members){ids.Add(member);overlap|=own.MemberIds.Contains(member);
                if(_statusUnits.TryGetValue(member,out var unit)&&unit.IsFriendly&&unit.IsGroundVehicle&&!unit.Disabled)
                {alive++;x+=unit.Position.x;z+=unit.Position.z;if(kind==null||member==id)kind=StatusKind(unit);}}
            if(alive==0)return;
            foreach(var g in _groups)if(!g.Closed&&_statusNow-g.LastAttackAt<30f)
                foreach(uint member in ids)if(g.MemberIds.Contains(member)){underFire=true;break;}
            x=x/alive-own.Position.x;z=z/alive-own.Position.z;
            list.Add(new RegroupCandidate{Id=id,Callsign=callsign,Kind=kind??"Generic",Survivors=alive,
                DistanceM=Math.Sqrt(x*x+z*z),Friendly=true,UnderFire=underFire,OverlapsCaller=overlap});
        }
        private Dictionary<string,string> BuildStatusContext(GroundSupportGroup group,StatusCheckExchange exchange,out string token)
        {
            token=null;var facts=CaptureStatusFacts(group);if(facts==null)return null;
            bool regroup=facts.HeavilyDepleted||facts.CombatIneffective;RegroupCandidate target=default;bool named=false;
            bool locked=exchange.FactsToken!=null;
            if(regroup&&(!locked||exchange.RegroupId!=0))
            {
                var candidates=NearbyGroups(group);
                if(locked)candidates.RemoveAll(c=>c.Id!=exchange.RegroupId);
                named=RegroupSelection.TrySelect(candidates,group.Id,group.Callsign,group.StatusKind??"Generic",facts.Survivors,
                    Math.Max(0,Math.Min(20000,_config.StatusRegroupRangeM.Value)),out target);
                if(locked&&!named)return null;
            }
            string category=facts.Category+(named?"_regroup":"");
            var slots=Slots("ground_callsign",group.Callsign,"callsign",_config.EffectivePlayerCallsign,"awacs","Overwatch",
                "recorded_status",category,"recorded_delivery",facts.Delivery,"regroup_callsign",named?target.Callsign:"none",
                "survivors",facts.Survivors.ToString(CultureInfo.InvariantCulture),"losses",facts.EngagementLosses.ToString(CultureInfo.InvariantCulture));
            // Optional exact-count recordings outrank qualitative recordings. No guessed totals.
            token=category+"|"+facts.Delivery+"|"+facts.Survivors+"|"+facts.EngagementLosses+"|"+(named?target.Id:0)+"|"+(named?target.Callsign:"");
            if(!locked){exchange.RegroupId=named?target.Id:0;exchange.RegroupCallsign=named?target.Callsign:null;}
            return slots;
        }
        private bool StatusPackAvailable(GroundSupportGroup group,Dictionary<string,string> slots)
        {
            if(slots==null||!_config.RecordedRadioEnabled.Value||!_config.VoicePoolEnabled.Value)return false;
            string voice=VoicePoolPolicy.SelectRecorded(RadioRole.Game,RadioEventType.PostEngagementReport,group.Callsign,group.Id);
            if(voice==null||!voice.StartsWith(VoicePoolPolicy.Prefix))return false;
            var control=new Dictionary<string,string>(slots);control["recorded_delivery"]="composed";
            var library=RecordedRadioLibrary.Current;
            return library.HasMatching(voice.Substring(VoicePoolPolicy.Prefix.Length),"post_status_report",slots)&&
                library.HasMatching("overlord","post_status_request",control)&&library.HasMatching("overlord","post_status_ack",control);
        }
        private Dictionary<string,string> PlayableStatusContext(GroundSupportGroup group,StatusCheckExchange exchange,out string token)
        {
            var slots=BuildStatusContext(group,exchange,out token);
            if(StatusPackAvailable(group,slots))return slots;
            // A real but unrecorded recipient must not force silence or a made-up name.
            // Use a reviewed generic regroup request; its acknowledgement claims no absence.
            if(exchange.FactsToken==null&&exchange.RegroupId!=0)
            {
                exchange.RegroupId=0;exchange.FactsToken="generic-preview";
                slots=BuildStatusContext(group,exchange,out token);exchange.FactsToken=null;exchange.RegroupCallsign=null;
                if(StatusPackAvailable(group,slots))return slots;
            }
            return null;
        }
        private void BeginStatusFollowup(GroundSupportGroup group,float now)
        {
            if(!_config.PostEngagementStatusChecks.Value||_statusOwner!=null||now<_nextStatusAt||float.IsNegativeInfinity(group.AcceptedAt))return;
            var exchange=new StatusCheckExchange(now,Math.Max(2,Math.Min(5,_config.StatusCheckQuietSeconds.Value)));
            string token;var slots=PlayableStatusContext(group,exchange,out token);
            if(!StatusPackAvailable(group,slots))return; // Never start one side of an unvoiced exchange.
            group.StatusExchange=exchange;_statusOwner=group;
        }
        internal void PlanStatusSpeech(uint subjectId,RadioEventType type,string text)
        {
            if(type==RadioEventType.CasBriefing||type==RadioEventType.CasProgress||type==RadioEventType.CasSupportComplete){PlanCasSupportSpeech(subjectId,text);return;}
            if(type==RadioEventType.SupportCoordination){PlanSupportCoordinationSpeech(subjectId,text);return;}
            if(type==RadioEventType.SupportHandoff){PlanSupportHandoffSpeech(subjectId,text);return;}
            if(type==RadioEventType.LostContactCheck){PlanLostContactSpeech(subjectId,text);return;}
            int step=type==RadioEventType.GroundSupportCompleted?0:type==RadioEventType.PostEngagementRequest?1:
                type==RadioEventType.PostEngagementReport?2:type==RadioEventType.PostEngagementAck?3:-1;
            if(step<0)return;
            foreach(var group in _groups){var exchange=group.StatusExchange;
                if(group.Id!=subjectId||exchange==null||exchange.Done)continue;
                GroundSpeechPlayback.Plan(subjectId,text,new GroundSpeechReceipt{
                    Valid=()=>!group.Closed&&group.StatusExchange==exchange&&exchange.CanPlay(step,_statusNow),
                    OnFinished=()=>exchange.Finished(step,_statusNow)});return;}
        }
        private void CancelStatus(GroundSupportGroup group)
        {
            if(group.StatusExchange==null)return;group.StatusExchange.Cancel();
            _queue.RemoveAll(item=>item.SubjectId==group.Id&&IsStatusCall(item.Type));
            if(_statusOwner==group){_output.StopTransmissions(RadioEventType.PostEngagementRequest);_output.StopTransmissions(RadioEventType.PostEngagementReport);_output.StopTransmissions(RadioEventType.PostEngagementAck);_statusOwner=null;}
        }
        private static bool IsStatusCall(RadioEventType type)=>type==RadioEventType.PostEngagementRequest||type==RadioEventType.PostEngagementReport||type==RadioEventType.PostEngagementAck;
        private void CancelAllStatusChecks(){foreach(var group in _groups)CancelStatus(group);}
        private void UpdateStatusChecks(Snapshot snapshot)
        {
            var group=_statusOwner;if(group==null)return;var exchange=group.StatusExchange;
            exchange.Tick(_statusNow);
            if(!_config.PostEngagementStatusChecks.Value||group.Closed||!group.Resolved||!group.Threats.AllRemovalsConfirmed||exchange.Done)
            {CancelStatus(group);return;}
            if(exchange.FactsToken==null&&!exchange.Ready(_statusNow))return;
            string token;var slots=PlayableStatusContext(group,exchange,out token);
            if(slots==null||(exchange.FactsToken!=null&&token!=exchange.FactsToken)){CancelStatus(group);return;}
            if(!exchange.Ready(_statusNow)||_sink.SuppressGroundSupportHails())return;
            if(!StatusPackAvailable(group,slots)){CancelStatus(group);return;}
            int step=exchange.Step;
            if(step==1&&_statusNow<_nextStatusAt){CancelStatus(group);return;}
            if(step==1)exchange.FactsToken=token;
            RadioRole role=step==2?RadioRole.Game:RadioRole.Awacs;
            RadioEventType type=step==1?RadioEventType.PostEngagementRequest:step==2?RadioEventType.PostEngagementReport:RadioEventType.PostEngagementAck;
            string phrase=step==1?"post_status_request":step==2?"post_status_report":"post_status_ack";
            if(role==RadioRole.Awacs)slots["recorded_delivery"]="composed";
            exchange.MarkQueued(_statusNow);
            if(!_sink.QueueCallout(role,type,phrase,slots,_statusNow,35,8f,group.Id,0f,true)){CancelStatus(group);return;}
            if(step==1)_nextStatusAt=_statusNow+Math.Max(30,Math.Min(900,_config.StatusCheckCooldownSeconds.Value));
            _log.LogInfo($"Status check: {group.Callsign}; step={step}; facts={token}; regroup={slots["regroup_callsign"]}; no AI movement order issued");
        }
    }
}
