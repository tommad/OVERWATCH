using System.Collections.Generic;
using RadioChatter.Game;
using RadioChatter.Speech;
namespace RadioChatter.Comms
{
    internal sealed partial class GroundSupportCoordinator
    {
        private Snapshot _casSnapshot;
        private readonly HashSet<uint> _casReported=new HashSet<uint>();
        private string CasOwner(GroundSupportGroup group)=>"support:"+group.Id;
        private void SyncCas(Snapshot snapshot,GroundSupportGroup group)
        {
            _casSnapshot=snapshot;_casReported.Clear();
            foreach(uint id in group.Threats.ActiveIds)if(snapshot.Time-group.Threats.LastAttackAt(id)<=20f&&!group.IndirectSources.Contains(id)&&!CounterBatteryPolicy.IsIndirectSource(snapshot,id))_casReported.Add(id);
            group.Cas.FriendlyPosition=group.Position;group.Cas.Sync(snapshot,group.Threats.ActiveIds,_casReported);
            CasTrackVisuals.Set(CasOwner(group),group.Cas);
        }
        private void BeginCasSupport(Snapshot snapshot,GroundSupportGroup group)
        {
            if(!_config.CasBriefings.Value)return;
            group.Cas.Begin(group.Callsign,group.Position);SyncCas(snapshot,group);QueueCasSupport(snapshot,group,true);
        }
        private bool QueueCasSupport(Snapshot snapshot,GroundSupportGroup group,bool force)
        {
            var report=group.Cas.Prepare(snapshot,force);if(report==null)return false;group.CasReport=report;
            string body=report.Body;
            if(_config.RecordedCasBriefings.Value&&group.Cas.TryRecorded(snapshot,report,_config.EffectivePlayerCallsign,_config.AwacsCallsign.Value,_config.CasTrackMarkers.Value,out string recordedBody)){
                // The current complete recorded header addresses the pilot. Do not append an
                // unrecorded ground-address or assignment tail to an otherwise prepared CAS plan.
                report.AddressGround=false;body=recordedBody;
            }
            _queue.RemoveAll(x=>x.SubjectId==group.Id&&(x.Type==RadioEventType.CasBriefing||x.Type==RadioEventType.CasProgress));
            bool queued=_sink.QueueCallout(RadioRole.Awacs,report.Complete?RadioEventType.CasSupportComplete:report.Initial||force?RadioEventType.CasBriefing:RadioEventType.CasProgress,
                "cas_report",Slots("callsign",report.AddressGround?group.Callsign:_config.EffectivePlayerCallsign,"awacs",_config.AwacsCallsign.Value,
                    "cas_brief",body+(report.AddressGround?" "+_config.EffectivePlayerCallsign+" remains assigned to your support.":"")),
                snapshot.Time,report.Complete?CommsDirector.VoiceResponsePriority+1:report.Initial||force?CommsDirector.VoiceResponsePriority-1:45,10f,group.Id,0f,true);
            if(queued)group.Cas.Queued(report,snapshot.Time);return queued;
        }
        private void UpdateCasSupport(Snapshot snapshot)
        {
            var group=_activeGroup;if(group==null||OwnsBrokenArrow(group))return;
            if(!_config.CasBriefings.Value){CancelCasSupport(group);return;}
            if(!group.Cas.HasSession)group.Cas.Begin(group.Callsign,group.Position);
            SyncCas(snapshot,group);
            if(_config.CasProgressUpdates.Value||!group.Cas.BriefHeard)QueueCasSupport(snapshot,group,false);
        }
        private void FinishCasSupport(GroundSupportGroup group,float now)
        {
            if(!_config.CasBriefings.Value||!group.Cas.HasSession)return;
            CasTrackVisuals.Clear(CasOwner(group));
            if(group.Threats.AllRemovalsConfirmed)
            {
                foreach(var t in group.Cas.Targets)group.Cas.MarkDestroyed(t.Id);
                if(_casSnapshot!=null&&group.Cas.AllDestroyed)QueueCasSupport(_casSnapshot,group,true);
            }
            else CancelCasSupport(group);
        }
        private void CancelCasSupport(GroundSupportGroup group)
        {
            group.Cas.Reset();CasTrackVisuals.Clear(CasOwner(group));
            _queue.RemoveAll(x=>x.SubjectId==group.Id&&(x.Type==RadioEventType.CasBriefing||x.Type==RadioEventType.CasProgress||x.Type==RadioEventType.CasSupportComplete));
        }
        private void PlanCasSupportSpeech(uint id,string text)
        {
            foreach(var group in _groups)if(group.Id==id&&group.CasReport!=null)
            {
                var report=group.CasReport;var session=group.Cas;
                GroundSpeechPlayback.Plan(id,text,new GroundSpeechReceipt{
                    Valid=()=>_config.CasBriefings.Value&&!group.Closed&&session.HasSession&&session.Epoch==report.Epoch&&session.HeardVersion==report.HeardVersion&&session.Revision==report.Revision&&
                        (group.Accepted&&_activeGroup==group||report.Complete&&group.Resolved),
                    CompletionValid=()=>_config.CasBriefings.Value&&!group.Closed&&session.HasSession&&session.Epoch==report.Epoch&&
                        (group.Accepted&&_activeGroup==group||report.Complete&&group.Resolved),
                    OnFinished=()=>session.Heard(report,_statusNow)});return;
            }
        }
        internal bool TryCasBrief(Snapshot snapshot)
        {
            if(_counterBattery.Active)return QueueCounterBatteryStatus(snapshot,true);
            if(_brokenEmergency!=null&&_brokenEmergency.Accepted&&!_brokenEmergency.Closed)return QueueBrokenArrowCas(snapshot,true);
            var group=_activeGroup;if(!_config.CasBriefings.Value||group==null||group.Closed||!group.Accepted)return false;
            if(!group.Cas.HasSession)group.Cas.Begin(group.Callsign,group.Position);SyncCas(snapshot,group);return QueueCasSupport(snapshot,group,true);
        }
    }
}
