using System.Collections.Generic;
using RadioChatter.Game;
using RadioChatter.Speech;
namespace RadioChatter.Comms
{
    internal sealed partial class GroundSupportCoordinator
    {
        private GroundSupportGroup _lostContactOwner;
        private LostContactSequence _lostContact;
        private Dictionary<string,string> LostContactSlots(GroundSupportGroup group)
        {return Slots("ground_callsign",group.Callsign,"awacs","Overwatch","recorded_delivery","composed");}
        private bool BeginLostContactChecks(GroundSupportGroup group,float now)
        {
            if(!_config.LostGroupContactChecks.Value||!group.Accepted||(_activeGroup!=group&&!CounterBatteryOwns(group.Id)))return false;
            int lost=0,alive=0,unknown=0;
            foreach(uint id in group.MemberIds)
            {
                if(group.Delivery.WasLost(id)||_sink.IsKnownDestroyed(id))lost++;
                else if(_statusNow-_statusSnapshotAt<=2&&_statusUnits.TryGetValue(id,out var unit)&&unit.IsFriendly&&unit.IsGroundVehicle&&!unit.Disabled)alive++;
                else unknown++;
            }
            if(!LostContactSequence.Eligible(group.SpeechMemory.HasHeardCall,group.Accepted,group.MemberIds.Count,lost,alive,unknown))return false;
            if(_lostContact!=null)CancelLostContactChecks();
            _lostContactOwner=group;_lostContact=new LostContactSequence(now);
            _conversationQuietUntil=System.Math.Min(_conversationQuietUntil,now+2);
            _log.LogInfo("Accepted-assist contact checks scheduled: "+group.Callsign+"; status first; lost="+lost+"; unresolved="+unknown+"; no casualty claim");return true;
        }
        private bool RenewedContact(GroundSupportGroup group)
        {
            foreach(uint id in group.MemberIds)if(!group.Delivery.WasLost(id)&&!_sink.IsKnownDestroyed(id)&&_statusUnits.TryGetValue(id,out var u)&&u.IsFriendly&&u.IsGroundVehicle&&!u.Disabled)return true;
            foreach(var other in _groups)if(other!=group&&!other.Closed&&other.Delivery.KnownSurvivors>0&&other.Callsign==group.Callsign)return true;
            return false;
        }
        private void UpdateLostContactChecks(Snapshot snapshot)
        {
            var sequence=_lostContact;var group=_lostContactOwner;if(sequence==null||group==null)return;
            if(!_config.LostGroupContactChecks.Value){CancelLostContactChecks();return;}
            if(_activeGroup!=null||_statusNow<_conversationQuietUntil)
            {
                if(sequence.Queued){_queue.RemoveAll(item=>item.Type==RadioEventType.LostContactCheck);_output.StopTransmissions(RadioEventType.LostContactCheck);}
                sequence.Defer(_statusNow,5f);sequence.Tick(_statusNow,RenewedContact(group));
                if(sequence.Done)CancelLostContactChecks();return;
            }
            // An old/partial snapshot is not evidence that contact is still absent.
            if(_statusNow-_statusSnapshotAt>2){sequence.Tick(_statusNow,false);if(sequence.Done)CancelLostContactChecks();return;}
            sequence.Tick(_statusNow,RenewedContact(group));
            if(sequence.Done){CancelLostContactChecks();return;}
            // This follows an accepted task, not an unsolicited request. Submit to
            // the priority scheduler even when lower-priority speech is outstanding.
            if(!sequence.Ready(_statusNow)||_statusOwner!=null||_sink.ShouldHoldStartupAwacs(_statusNow))return;
            int step=sequence.Step;sequence.MarkQueued(_statusNow);
            string phrase=step==0?"lost_contact_status":"lost_contact_"+(step-1);
            if(!_sink.QueueCallout(RadioRole.Awacs,RadioEventType.LostContactCheck,phrase,LostContactSlots(group),
                _statusNow,55,7f,group.Id,0,true)){CancelLostContactChecks();return;}
            _log.LogInfo("Lost-contact check: "+group.Callsign+"; step="+step+"; awaiting actual playback completion");
        }
        private void PlanLostContactSpeech(uint subjectId,string text)
        {
            var sequence=_lostContact;var group=_lostContactOwner;if(sequence==null||group==null||group.Id!=subjectId)return;
            int step=sequence.Step;
            GroundSpeechPlayback.Plan(subjectId,text,new GroundSpeechReceipt{
                Valid=()=>_lostContact==sequence&&_activeGroup==null&&_statusNow>=_conversationQuietUntil&&_statusNow-_statusSnapshotAt<=2&&!RenewedContact(group)&&sequence.CanPlay(step,_statusNow),
                OnFinished=()=>sequence.Finished(step,_statusNow)});
        }
        private void CancelLostContactChecks()
        {
            _lostContact?.Cancel();_lostContact=null;_lostContactOwner=null;
            _queue.RemoveAll(item=>item.Type==RadioEventType.LostContactCheck);
            _output.StopTransmissions(RadioEventType.LostContactCheck);
        }
    }
}
