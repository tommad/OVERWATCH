using RadioChatter.Speech;
namespace RadioChatter.Comms
{
    internal sealed class SupportRelayState
    {
        internal int Epoch=-1, Count, Losses;
        internal float FirstHeardAt, LastAt;
        internal void Observe(int epoch,float now)
        {if(Epoch!=epoch){Epoch=epoch;Count=0;Losses=0;FirstHeardAt=now;LastAt=now;}}
        internal bool Due(float now,int losses)
        {return Count<3&&(Count==0?now-FirstHeardAt>=4f:now-LastAt>=(losses>Losses?60f:90f));}
        internal void Queued(float now,int losses){Count++;LastAt=now;Losses=losses;}
    }
    internal sealed partial class GroundSupportCoordinator
    {
        private bool _helpAudience;
        private bool CanHearHelpRequests()=>MultiplayerRadio.Host||Game.RadioNetPanel.CanReceive(RadioRole.Game,RadioEventType.GroundSupportHail,2);
        private void RefreshHelpAudience(float now){
            bool audience=CanHearHelpRequests();
            if(audience&&!_helpAudience)foreach(var g in _groups)if(!g.Closed&&!g.Resolved&&g.Pending&&!g.Accepted&&!g.Dismissed&&!g.SpeechMemory.HasHeardCall&&g.NetworkRequestEpoch==g.SpeechMemory.Epoch&&now-g.LastAttackAt<=20f)
            {g.NextHailAt=System.Math.Min(g.NextHailAt,System.Math.Max(now+.25f,_nextHailAllowedAt));_log.LogInfo("Unheard support request eligible after net change: "+g.Callsign);}
            _helpAudience=audience;
        }
        private float _nextCoordinationAt;
        private float _conversationQuietUntil;
        private void BeginSupportConversation(float now)
        {
            _conversationQuietUntil=now+20f;
            _queue.RemoveAll(item=>item.Type==RadioEventType.CounterBatteryOffer||item.Type==RadioEventType.LostContactCheck||item.Type==RadioEventType.SupportCoordination);
            _output.StopTransmissions(RadioEventType.LostContactCheck);
            if(_lostContact!=null)_lostContact.Defer(now,5f);
        }
        private void PlanSupportCoordinationSpeech(uint subjectId,string text)
        {
            foreach(var group in _groups)if(group.Id==subjectId&&!group.Closed)
            {
                int epoch=group.SpeechMemory.Epoch;
                GroundSpeechPlayback.Plan(subjectId,text,new GroundSpeechReceipt{
                    RequestOffer=true,Valid=()=>group.SpeechMemory.Epoch==epoch&&!group.Closed&&!group.Resolved&&!group.Accepted&&!group.Dismissed&&group.Pending&&
                        group.Delivery.KnownSurvivors>0&&_statusNow-group.LastAttackAt<=20f});return;
            }
        }
        private void PlanSupportHandoffSpeech(uint subjectId,string text)
        {
            foreach(var group in _groups)if(group.Id==subjectId)
            {GroundSpeechPlayback.Plan(subjectId,text,new GroundSpeechReceipt{
                Valid=()=>!group.Closed&&!group.Resolved&&group.Accepted&&_activeGroup==group});return;}
        }
        private void UpdateSupportCoordination(Game.Snapshot snapshot)
        {
            float now=snapshot.Time;
            if(now<_nextCoordinationAt||now<_conversationQuietUntil||!_config.RecordedRadioEnabled.Value||!_config.VoicePoolEnabled.Value||
                !_config.ElevenLabsPilotEnabled.Value||_sink.SuppressGroundSupportHails()||
                GroundSupportHailGate.ShouldHold(_sink.StableGrounded,snapshot.Player.Grounded,_sink.ShouldHoldStartupAwacs(now)))return;
            if((!_config.RadioNetsEnabled.Value||!_config.IndependentRadioNets.Value)&&(_output.HasAudioWork(RadioRole.Awacs)||_output.HasAudioWork(RadioRole.Game)))return;
            foreach(var group in _groups)
            {
                if(OwnsBrokenArrow(group)||group.Closed||group.Resolved||group.Dismissed||group.Accepted||!group.Pending||
                    (!group.SpeechMemory.HasHeardCall&&!(Game.RadioNetPanel.Active&&!CanHearHelpRequests()&&group.NetworkRequestEpoch==group.SpeechMemory.Epoch))||group.Delivery.KnownSurvivors<=0||now-group.LastAttackAt>20f)continue;
                group.Relay.Observe(group.SpeechMemory.Epoch,now);
                if(!group.Relay.Due(now,group.Delivery.EngagementLosses))continue;
                if(CounterBatterySources(snapshot,group).Count>0){
                    if(_counterBattery.Active)continue;
                    if(QueueCounterBatteryControl("counterbattery_offer","Friendly units are receiving artillery fire. Any aircraft available for a counter-battery task?",group.Id,now))
                    {group.Relay.Queued(now,group.Delivery.EngagementLosses);_nextCoordinationAt=now+30f;return;}
                    continue;
                }
                var slots=Slots("ground_callsign",group.Callsign,"awacs","Overwatch","recorded_delivery","composed");
                // No slow/silent fallback and no fabricated tasking. Wait for both
                // exact-callsign recordings to be approved and installed as a set.
                if(!RecordedRadioLibrary.Current.HasMatching("overlord","support_coordination_initial",slots)||
                    !RecordedRadioLibrary.Current.HasMatching("overlord","support_coordination_repeat",slots))continue;
                string phrase=group.Relay.Count==0?"support_coordination_initial":"support_coordination_repeat";
                if(_sink.QueueCallout(RadioRole.Awacs,RadioEventType.SupportCoordination,phrase,slots,now,60,6f,group.Id,0f,false))
                {group.Relay.Queued(now,group.Delivery.EngagementLosses);_nextCoordinationAt=now+30f;
                    _log.LogInfo($"Overwatch support coordination: {group.Callsign}; relay={group.Relay.Count}; no aircraft assignment promised");return;}
            }
        }
    }
}
