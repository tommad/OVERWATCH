using System.Collections.Generic;
using RadioChatter.Game;
namespace RadioChatter.Comms
{
    internal sealed partial class CommsDirector
    {
        private readonly CasBriefingSession _missionCas=new CasBriefingSession();
        private readonly List<uint> _missionCasIds=new List<uint>();
        private float _casNow;
        private readonly HashSet<uint> _missionEmitterReports=new HashSet<uint>();
        private HashSet<uint> MissionEmitterReports(Snapshot snapshot)
        {
            _missionEmitterReports.Clear();
            if(_missionTask.Role==FlightMissionRole.Sead)foreach(var e in snapshot.RadarEmitters)if(e.Id==_missionTask.TargetId)_missionEmitterReports.Add(e.Id);
            return _missionEmitterReports;
        }
        private void UpdateTaskMapCaption(Snapshot snapshot)
        {
            string role=_missionTask.Role==FlightMissionRole.Cap?"CAP":_missionTask.Role==FlightMissionRole.MaritimeStrike?"Strike":MissionTaskCoordinator.Name(_missionTask.Role);
            string track=null;foreach(var t in _missionCas.Targets)if(t.Id==_missionTask.TargetId){track=t.Track;break;}
            FormationKind kind=FormationKind.Generic;foreach(var u in snapshot.UnitLifecycles)if(u.Id==_missionTask.TargetId){kind=FormationSymbolPolicy.ForRole(CallsignRoster.Role(u));break;}
            TacticalTaskVisual.DescribeMap(role+(track==null?"":" · "+track),kind,_missionTask.TargetId);
        }
        private void ClearMissionCas()
        {
            _queue.RemoveAll(x=>(x.Type==RadioEventType.CasBriefing||x.Type==RadioEventType.CasProgress)&&_missionCas.Contains(x.SubjectId));
            _missionCas.Reset();CasTrackVisuals.Clear("mission");
        }
        private bool BeginMissionCas(Snapshot snapshot)
        {
            if(!_config.CasBriefings.Value||!_missionTask.Active)return false;
            ClearMissionCas();_missionCas.Begin();_missionCasIds.Clear();_missionCasIds.AddRange(_missionTask.TargetIds);
            // Only an already assigned, observed mission target enters the brief.
            _missionCas.Sync(snapshot,_missionCasIds,MissionEmitterReports(snapshot));
            if(_missionCas.Targets.Count==0){ClearMissionCas();return false;}
            UpdateTaskMapCaption(snapshot);
            float nearest=float.PositiveInfinity;UnitLifecycleInfo friendly=default(UnitLifecycleInfo);
            foreach(var u in snapshot.UnitLifecycles)if(u.IsFriendly&&u.IsGroundVehicle&&!u.Disabled)
            {float d=GPos.Distance2D(u.Position,_missionTask.Position);if(d<nearest){nearest=d;friendly=u;}}
            if(_missionTask.Role==FlightMissionRole.Cas&&nearest<=10000f)_missionCas.FriendlyPosition=friendly.Position;
            return QueueMissionCas(snapshot,true);
        }
        private bool QueueMissionCas(Snapshot snapshot,bool force)
        {
            _casNow=snapshot.Time;var report=_missionCas.Prepare(snapshot,force);if(report==null)return false;
            string text=_config.EffectivePlayerCallsign+", "+_config.AwacsCallsign.Value+". "+report.Body;
            if(_config.RecordedCasBriefings.Value&&_missionCas.TryRecorded(snapshot,report,_config.EffectivePlayerCallsign,_config.AwacsCallsign.Value,_config.CasTrackMarkers.Value,out string recordedBody))
                text=_config.EffectivePlayerCallsign+", "+_config.AwacsCallsign.Value+". "+recordedBody;
            uint id=_missionCas.Targets[0].Id;
            _queue.RemoveAll(x=>x.SubjectId==id&&(x.Type==RadioEventType.CasBriefing||x.Type==RadioEventType.CasProgress));
            GroundSpeechPlayback.Plan(id,text,new GroundSpeechReceipt{
                Valid=()=>_config.CasBriefings.Value&&_missionCas.HasSession&&_missionCas.Epoch==report.Epoch&&_missionCas.HeardVersion==report.HeardVersion&&_missionCas.Revision==report.Revision&&(_missionTask.Active||report.Complete),
                CompletionValid=()=>_config.CasBriefings.Value&&_missionCas.HasSession&&_missionCas.Epoch==report.Epoch&&(_missionTask.Active||report.Complete),
                OnFinished=()=>_missionCas.Heard(report,_casNow)});
            bool queued=QueueText(RadioRole.Awacs,report.Initial||force||report.Complete?RadioEventType.CasBriefing:RadioEventType.CasProgress,
                text,snapshot.Time,report.Initial||force||report.Complete?VoiceResponsePriority:45,10f,0f,false,duplicateWindowSeconds:0,subjectId:id,bypassStartupHold:true);
            if(queued)_missionCas.Queued(report,snapshot.Time);return queued;
        }
        private void UpdateMissionCas(Snapshot snapshot)
        {
            _casNow=snapshot.Time;if(!_missionCas.HasSession)return;
            if(!_config.CasBriefings.Value){ClearMissionCas();return;}
            _missionCasIds.Clear();foreach(var t in _missionCas.Targets)_missionCasIds.Add(t.Id);
            _missionCas.Sync(snapshot,_missionCasIds,MissionEmitterReports(snapshot));
            UpdateTaskMapCaption(snapshot);
            if(!_missionTask.Active&&!_missionCas.AllDestroyed){ClearMissionCas();return;}
            CasTrackVisuals.Set("mission",_missionCas);
            if(_config.CasProgressUpdates.Value||!_missionCas.BriefHeard)QueueMissionCas(snapshot,false);
        }
        private void RespondCasBrief(Snapshot snapshot,string callsign)
        {
            if(_groundSupport.TryCasBrief(snapshot))return;
            if(_config.CasBriefings.Value&&_missionTask.Active)
            {if(!_missionCas.HasSession)BeginMissionCas(snapshot);else QueueMissionCas(snapshot,true);return;}
            Queue(RadioRole.Awacs,RadioEventType.VoiceCommandResponse,"cas_no_active_brief",VoiceSlots(callsign),snapshot.Time,VoiceResponsePriority,7f,0f,false,duplicateWindowSecondsOverride:0,bypassStartupHold:true);
        }
    }
}
