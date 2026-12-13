using System.Collections.Generic;
using BepInEx.Logging;
using RadioChatter.Game;
using RadioChatter.Speech;
using UnityEngine;

namespace RadioChatter.Comms
{
    /// <summary>What the ground-support coordinator needs from the director: phrase-rendered
    /// queueing (with the director's dedup/startup-hold rules) and a few read-only queries.</summary>
    internal interface IGroundSupportCalloutSink
    {
        /// <summary>Queues a phrase-rendered callout (cooldown 0, not urgent).</summary>
        bool QueueCallout(
            RadioRole role,
            RadioEventType type,
            string phraseKey,
            IDictionary<string, string> slots,
            float now,
            int priority,
            float displaySeconds,
            uint subjectId,
            float duplicateWindowSeconds,
            bool bypassStartupHold);

        void QueueVoiceResponse(RadioRole role, RadioEventType type, string phraseKey, IDictionary<string, string> slots, float now);
        void CancelVectorCalls();
        bool IsKnownDestroyed(uint subjectId);
        bool ShouldHoldStartupAwacs(float now);
        bool SuppressGroundSupportHails();
        bool? StableGrounded { get; }
    }

    /// <summary>One friendly ground formation that has requested (or may request) support.</summary>
    internal sealed class GroundSupportGroup
    {
        public uint Id;
        public uint AnchorUnitId;
        public string Callsign;
        public GPos Position;
        public readonly HashSet<uint> MemberIds = new HashSet<uint>();
        public readonly GroundSupportUrgency Urgency = new GroundSupportUrgency();
        public readonly GroundSupportDeliveryState Delivery = new GroundSupportDeliveryState();
        public readonly GroundSpeechMemory SpeechMemory = new GroundSpeechMemory();
        internal readonly GroundHailHistory HailHistory=new GroundHailHistory();
        internal float HailQuietUntil;
        internal int NetworkRequestEpoch=-1;
        internal readonly SupportRelayState Relay = new SupportRelayState();
        public int LastDeliveryStage=-1;
        public float AcceptedAt=float.NegativeInfinity;
        public int LossesAtAcceptance;
        public bool HasLoss;
        public string AttackerDescription;
        public string RecordedThreat;
        internal readonly HashSet<uint> IndirectSources=new HashSet<uint>();
        public readonly GroundSupportThreatTracker Threats = new GroundSupportThreatTracker();
        internal readonly CasBriefingSession Cas=new CasBriefingSession();
        internal CasReport CasReport;
        public float LastAttackAt;
        public float LastSeenAliveAt;
        public float LastHailAt;
        public float LastRecordedLeadAt = float.NegativeInfinity;
        public float NextHailAt;
        public float DismissedAt;
        public bool Pending;
        public bool Accepted;
        public bool Dismissed;
        public bool Resolved;
        public bool ThreatResolutionPending;
        internal StatusCheckExchange StatusExchange;
        internal string StatusKind;
        public bool Closed;
    }

    /// <summary>Owns the ground-support request lifecycle: grouping attacked friendly ground
    /// units, hailing the player, accept/decline/switch via voice, vectors to the active or a
    /// named group, and resolving/closing groups as threats die or units are lost. Shares the
    /// director's transmission queue and audio output; everything phrase-rendered goes back
    /// through the sink so the director's dedup and startup-hold rules still apply.</summary>
    internal sealed partial class GroundSupportCoordinator
    {
        // Priority follows confirmed pressure/loss state, never the wording or voice performance.
        private static int HailPriority(GroundSupportGroup group,float now)
        { int stage=group.Delivery.Stage(now); return stage>=2?90:stage==1?70:50; }
        private const float GroundSupportLostGraceSeconds = 6f;
        private const float GroundSupportDuplicateSeconds = 10f;

        private static readonly string[] GroundSupportCallsigns =
        {
            "Anvil", "Hammer", "Bison", "Ranger", "Sentinel", "Nomad", "Hunter", "Ghost", "Packhorse", "Pathfinder", "Texaco", "Arsenal", "Wrench"
        };

        private readonly Config _config;
        private readonly ManualLogSource _log;
        private readonly TransmissionQueue _queue;
        private readonly IRadioOutput _output;
        private readonly IGroundSupportCalloutSink _sink;

        private readonly List<GroundSupportGroup> _groups = new List<GroundSupportGroup>(8);
        private readonly Dictionary<uint, GroundSupportGroup> _groupsByUnit = new Dictionary<uint, GroundSupportGroup>(32);
        private GroundSupportGroup _activeGroup;
        private int _nextCallsign;
        private float _nextHailAllowedAt;
        private float _nextEarlyReportAt;
        private readonly KillReactionGate _killReactions=new KillReactionGate();
        private readonly SharedGroundVoiceHistory _sharedVoiceHistory=new SharedGroundVoiceHistory();
        internal System.Func<double> KillReactionRoll=new System.Random().NextDouble;

        public GroundSupportCoordinator(
            Config config,
            ManualLogSource log,
            TransmissionQueue queue,
            IRadioOutput output,
            IGroundSupportCalloutSink sink)
        {
            _config = config;
            _log = log;
            _queue = queue;
            _output = output;
            _sink = sink;
        }

        internal void ReleaseForTaskSwitch(float now){
            ReleaseBrokenArrow(now);CancelCounterBattery(now,false);CancelLostContactChecks();
            if(_activeGroup!=null){var old=_activeGroup;CancelCasSupport(old);old.Accepted=false;old.Pending=false;old.Dismissed=true;old.DismissedAt=now;RemoveQueuedGroundSupport(old.Id);_activeGroup=null;_log.LogInfo("Released ground assist for explicit task switch: "+old.Callsign);}
            GroundSupportMapHighlight.Set(null,null);GroundSupportHud.Set(false,default(GPos),null);
        }
        public bool HasActiveTask => _activeGroup != null || _counterBattery.Active || _brokenEmergency!=null&&_brokenEmergency.Accepted&&!_brokenEmergency.Closed;
        internal bool HasCounterBatteryAssignment => _counterBattery.Active;
        internal bool HasBrokenArrowAssignment => _brokenEmergency!=null&&_brokenEmergency.Accepted&&!_brokenEmergency.Closed;
        internal string LiveBrokenArrowCallsign => _brokenEmergency!=null&&!_brokenEmergency.Closed ? _brokenEmergency.Caller : null;
        public string Mood = "steady";
        private GroundSupportGroup _lastHailed;
        private float _lastHailedAt;
        private GroundSupportGroup _lastHeardForSpeech;
        private float _lastHeardForSpeechAt;
        internal string LiveLastHeard(float capturedAt,float now)
        {
            var group = _lastHeardForSpeech;
            return group != null && group.Pending && !group.Closed && !group.Resolved && !group.Dismissed &&
                _lastHeardForSpeechAt <= capturedAt && capturedAt <= now && now - _lastHeardForSpeechAt <= 30
                ? group.Callsign : null;
        }
        internal bool RecentAssignedExchange(uint requester, float capturedAt, float now) =>
            _activeGroup != null && _activeGroup.Id == requester && _activeGroup.Accepted &&
            !_activeGroup.Closed && !_activeGroup.Resolved && _activeGroup.AcceptedAt <= capturedAt &&
            capturedAt <= now && now - _activeGroup.AcceptedAt <= 30;

        internal bool ConfirmAssignedSupport(Snapshot snapshot, uint requester, float now) =>
            _activeGroup != null && _activeGroup.Id == requester && _activeGroup.Accepted &&
            !_activeGroup.Closed && !_activeGroup.Resolved &&
            QueueAcknowledgement(snapshot, _activeGroup, _config.EffectivePlayerCallsign, now, true);
        public bool Enabled => _config.GroundSupportRequests.Value && _config.RadioCommandsAvailable;

        public void HandleGroundUnitUnderAttack(Snapshot snapshot, RadioEvent evt, float now)
        {
            if (!Enabled || evt.SubjectId == 0)
                return;
            if(_sink.IsKnownDestroyed(evt.SubjectId)||
                (_groupsByUnit.TryGetValue(evt.SubjectId,out var oldOwner)&&oldOwner.Delivery.WasLost(evt.SubjectId)))return;
            if(snapshot.HasUnitSnapshot)foreach(var unit in snapshot.UnitLifecycles)if(unit.Id==evt.SubjectId&&unit.Disabled)return;

            // A fire/damage callback can race a destruction callback in the same frame. Never
            // open or refresh a task for an attacker already known to be destroyed.
            if (evt.AttackerId != 0 && _sink.IsKnownDestroyed(evt.AttackerId))
                return;

            GroundSupportGroup group;
            if (!_groupsByUnit.TryGetValue(evt.SubjectId, out group) || group.Closed)
                group = FindGroupNear(evt.Position);

            if (group == null)
            {
                group = new GroundSupportGroup
                {
                    Id = evt.SubjectId,
                    AnchorUnitId = evt.SubjectId,
                    Callsign = SupportCallsign(snapshot,evt.SubjectId),
                    Position = evt.Position,
                    AttackerDescription = evt.AttackerDescription,
                    RecordedThreat = RecordedThreatFor(snapshot,evt),
                    Pending = true,
                    LastAttackAt = now,
                    LastSeenAliveAt = now
                };
                group.MemberIds.Add(evt.SubjectId);
                group.Threats.Track(evt.AttackerId,now);
                NoteIndirectSource(snapshot,group,evt);
                _groups.Add(group);
                _groupsByUnit[evt.SubjectId] = group;

                group.Urgency.Attack(evt.SubjectId, now);
                group.Delivery.ObserveAlive(evt.SubjectId);group.Delivery.Attack(now);group.SpeechMemory.Attack(now);
                ObserveMembers(snapshot,group);

                QueueHail(snapshot, group, now);
                _log.LogInfo($"Ground support request opened: {group.Callsign} ({evt.SubjectName}) group #{group.Id}.");
                return;
            }

            CancelStatus(group);
            FriendlyTacticalRegistry.Current.AdoptSupportCallsign(evt.SubjectId, group.Callsign);
            group.MemberIds.Add(evt.SubjectId);
            group.AttackerDescription = evt.AttackerDescription;
            group.RecordedThreat = RecordedThreatFor(snapshot,evt);
            if (now - group.LastAttackAt > 20f) group.HasLoss = false;
            group.Urgency.Attack(evt.SubjectId, now);
            group.Delivery.ObserveAlive(evt.SubjectId);group.Delivery.Attack(now);group.SpeechMemory.Attack(now);
            ObserveMembers(snapshot,group);
            _groupsByUnit[evt.SubjectId] = group;
            float previousAttackAt = group.LastAttackAt;
            bool reopening = group.Dismissed &&
                             (group.Resolved ||
                              (now - group.DismissedAt >= _config.GroundSupportRepeatSeconds.Value &&
                               now - previousAttackAt >= _config.GroundSupportRepeatSeconds.Value));
            if (reopening)
            {
                CancelCasSupport(group);
                group.Threats.Restart(evt.AttackerId,now);group.IndirectSources.Clear();
                group.HasLoss = false;
                group.AcceptedAt = float.NegativeInfinity;
                group.Resolved = false;
            }
            else
                group.Threats.Track(evt.AttackerId,now);

            NoteIndirectSource(snapshot,group,evt);
            group.LastAttackAt = now;
            group.LastSeenAliveAt = now;
            if (group.AnchorUnitId == evt.SubjectId || group.AnchorUnitId == 0)
                group.Position = evt.Position;

            // A declined/switched-away request stays quiet while attacks continue. Only a
            // genuinely new engagement after a full quiet interval may reuse the callsign.
            if (reopening)
            {
                group.Dismissed = false;
                group.Pending = true;
                QueueHail(snapshot, group, now);
                _log.LogInfo($"Ground support request reopened: {group.Callsign}.");
            }
        }

        private GroundSupportGroup FindGroupNear(GPos position)
        {
            float radius = _config.GroundSupportGroupRadiusM.Value;
            GroundSupportGroup nearest = null;
            float bestDistance = float.PositiveInfinity;

            for (int i = 0; i < _groups.Count; i++)
            {
                GroundSupportGroup candidate = _groups[i];
                if (candidate.Closed)
                    continue;

                float distance = GPos.Distance2D(candidate.Position, position);
                if (distance <= radius && distance < bestDistance)
                {
                    nearest = candidate;
                    bestDistance = distance;
                }
            }

            return nearest;
        }

        private string SupportCallsign(Snapshot snapshot,uint id)
        {
            foreach(var unit in snapshot.UnitLifecycles)if(unit.Id==id)
            {string name=FriendlyTacticalRegistry.Current.EnsureGroundCallsign(unit);if(name!=null)return name;}
            return "Nomad "+(++_nextCallsign);
        }

        private string DescribeSituation(Snapshot snapshot, GroundSupportGroup group, float now)
        {
            string reference=SupportLocationPolicy.ImportantBase(snapshot,group,now);
            string location=string.IsNullOrWhiteSpace(reference)?"":". We're "+reference;
            bool fresh = now - group.LastAttackAt <= 20f;
            string threat = string.IsNullOrWhiteSpace(group.AttackerDescription) ? "enemy fire" : group.AttackerDescription;
            string enemy = threat.Replace("enemy ", "").Replace("hostile unit, ", "");
            int comma = enemy.IndexOf(',');
            string model = comma < 0 ? enemy : enemy.Substring(comma+1).Trim();
            model = model.Replace(" MBT", " tank");
            string result;
            if (!fresh) result = "Last threat was " + model + location + ".";
            else if (enemy.StartsWith("helicopter")) result = "We've got a " + model + " helicopter hitting us" + location + "!";
            else if (enemy.StartsWith("aircraft")) result = "Enemy " + model + " is hammering us" + location + "!";
            else result = "We're taking fire from " + model + location + "!";
            if (group.HasLoss) result += " We've lost vehicles!";
            return result;
        }

        private bool QueueHail(Snapshot snapshot, GroundSupportGroup group, float now)
        {
            if (OwnsBrokenArrow(group) || group == null || group.Closed || group.Accepted || group.Dismissed || now<group.HailQuietUntil)
                return false;
            if(!group.HailHistory.AllowsSituation(now,group.SpeechMemory.Epoch,group.Delivery.Stage(now),group.Delivery.TotalLosses,ThreatForRecording(group)))
            {group.NextHailAt=now+5;return false;}

            bool nearBase = false;
            for (int i = 0; i < snapshot.FriendlyAirbases.Count; i++)
                if (GPos.Distance2D(group.Position, snapshot.FriendlyAirbases[i].Position) <=
                    Mathf.Max(1500f, snapshot.FriendlyAirbases[i].RadiusM)) nearBase = true;
            bool normallyUrgent=group.Urgency.IsUrgent(now,nearBase,group.HasLoss);
            bool earlyReport=now>=_nextEarlyReportAt&&group.Delivery.CanEarlyReport(now)&&
                (nearBase||group.MemberIds.Count>=2)&&ThreatForRecording(group)!=null;
            bool usesEarlyBudget=_config.UrgentGroundSupportOnly.Value&&!normallyUrgent&&earlyReport;
            if (_config.UrgentGroundSupportOnly.Value && !normallyUrgent && !earlyReport)
                return false;

            if (now < _nextHailAllowedAt)
            {
                group.NextHailAt = Mathf.Max(group.NextHailAt, _nextHailAllowedAt);
                return false;
            }

            if (GroundSupportHailGate.ShouldHold(
                    _sink.StableGrounded,
                    snapshot.Player.Grounded,
                    _sink.ShouldHoldStartupAwacs(now)))
            {
                group.NextHailAt = now + Mathf.Min(5f,_config.GroundSupportRepeatSeconds.Value);
                return false;
            }

            if (_sink.SuppressGroundSupportHails())
            {
                group.NextHailAt = now + _config.GroundSupportRepeatSeconds.Value;
                return false;
            }

            if (TryQueueRecordedLocation(snapshot,group,now))
            {
                if(usesEarlyBudget)_nextEarlyReportAt=now+60f;
                _lastHailed=group;_lastHailedAt=now;
                group.LastDeliveryStage=group.Delivery.Stage(now);
                group.Delivery.Report(now);
                StartHailCooldown(now);group.LastHailAt=now;
                group.NextHailAt=now+_config.GroundSupportRepeatSeconds.Value;
                return true;
            }
            if(now<group.HailQuietUntil)return false;
            if (_config.RecordedRadioEnabled.Value && now-group.LastAttackAt <= 20f && now-group.LastRecordedLeadAt >= 60f)
            {
                string threat=group.AttackerDescription??"";
                string lead=ThreatForRecording(group);
                string profile=RadioChatter.Audio.VoicePoolPolicy.SelectRecorded(RadioRole.Game,RadioEventType.GroundSupportHail,group.Callsign,group.Id);
                if(lead!=null && profile!=null && RecordedRadioLibrary.Current.Has(profile.Substring(RadioChatter.Audio.VoicePoolPolicy.Prefix.Length),lead+"_help"))
                {
                    if (_sink.QueueCallout(RadioRole.Game,RadioEventType.GroundSupportLead,"recorded_"+lead+"_lead",Slots("ground_callsign",group.Callsign),
                        now,HailPriority(group,now)+1,4f,group.Id,0f,false)) group.LastRecordedLeadAt=now;
                }
            }
            bool queued = _sink.QueueCallout(RadioRole.Game, RadioEventType.GroundSupportHail,
                group.Delivery.Stage(now)==2 ? "ground_support_hail_desperate" : Mood == "winning" ? "ground_support_hail_confident" : "ground_support_hail", Slots("ground_callsign", group.Callsign, "situation", DescribeSituation(snapshot, group, now)),
                now, HailPriority(group,now), 7f,
                subjectId: group.Id,
                duplicateWindowSeconds: 0f,
                bypassStartupHold: false);

            if (queued)
            {
                if(usesEarlyBudget)_nextEarlyReportAt=now+60f;
                group.LastDeliveryStage=group.Delivery.Stage(now);
                group.Delivery.Report(now);
                _lastHailed = group; _lastHailedAt = now;
                StartHailCooldown(now);
                group.LastHailAt = now;
                group.NextHailAt = now + _config.GroundSupportRepeatSeconds.Value;
            }

            return queued;
        }

        private bool TryQueueRecordedLocation(Snapshot snapshot,GroundSupportGroup group,float now,bool requireStaged=false)
        {
            if(!_config.RecordedRadioEnabled.Value||!_config.VoicePoolEnabled.Value||now-group.LastAttackAt>20f)return false;
            string threat=ThreatForRecording(group)??"unclassified";
            string voice=RadioChatter.Audio.VoicePoolPolicy.SelectRecorded(RadioRole.Game,RadioEventType.GroundSupportHail,group.Callsign,group.Id);
            if(voice==null||!voice.StartsWith(RadioChatter.Audio.VoicePoolPolicy.Prefix))return false;
            var slots=Slots("ground_callsign",group.Callsign,"recorded_threat",threat,"recorded_location",SupportLocationPolicy.ImportantBase(snapshot,group,now)??"none","situation",DescribeSituation(snapshot,group,now));
            string profile=voice.Substring(RadioChatter.Audio.VoicePoolPolicy.Prefix.Length);
            if(RecordedRadioLibrary.Current.Has(profile,"support_pack_armor"))
                return TryQueueSupportPack(snapshot,group,now,threat,profile);
            if(slots["recorded_location"]=="none")return false;
            if(profile=="gordon"&&group.Callsign=="Hunter 3"&&
                (threat=="armor"||threat=="ground_armor"||threat=="ground_vehicles"))
            {
                slots["recorded_threat"]=threat=="armor"?"ground_armor":threat;
                int stage=group.Delivery.Stage(now);
                slots["recorded_delivery"]=stage==2?"desperate":stage>0||group.Delivery.HasReported?"urgent":"composed";
                string gordonKey=slots["recorded_threat"]+"_gordon_location";
                if(RecordedRadioLibrary.Current.HasMatching(profile,gordonKey,slots))
                {
                    _log.LogInfo($"Gordon support facts: at={now:0.0}; {group.Callsign}; threat={slots["recorded_threat"]}; recentLosses={group.Delivery.RecentLosses(now)}; delivery={slots["recorded_delivery"]}; location={slots["recorded_location"]}");
                    bool queued=_sink.QueueCallout(RadioRole.Game,RadioEventType.GroundSupportHail,"recorded_gordon_hail",slots,now,HailPriority(group,now),10f,group.Id,0f,false);
                    if(queued)group.Delivery.ReportDelivery(slots["recorded_delivery"]);
                    return queued;
                }
                slots.Remove("recorded_delivery");slots["recorded_threat"]=threat;
            }
            string delivery=group.Delivery.Delivery(now);
            if(threat=="armor"&&delivery!=null)
            {
                slots["recorded_delivery"]=delivery;
                if(!RecordedRadioLibrary.Current.HasMatching(profile,"armor_help_staged_location",slots))slots.Remove("recorded_delivery");
            }
            string key=slots.ContainsKey("recorded_delivery")?"armor_help_staged_location":threat+"_help_location";
            if(requireStaged&&key!="armor_help_staged_location")return false;
            if(!RecordedRadioLibrary.Current.HasMatching(profile,key,slots))return false;
            _log.LogInfo($"Recorded support facts: {group.Callsign}; threat={threat}; recentLosses={group.Delivery.RecentLosses(now)}; delivery={delivery}; location={slots["recorded_location"]}");
            return _sink.QueueCallout(RadioRole.Game,RadioEventType.GroundSupportHail,"recorded_location_hail",slots,
                now,HailPriority(group,now),9f,group.Id,0f,false);
        }

        private Dictionary<string,string> SupportPackSlots(Snapshot snapshot,GroundSupportGroup group,float now)
        {
            string location=SupportLocationPolicy.ImportantBase(snapshot,group,now)??"none";
            if(string.IsNullOrWhiteSpace(location))location="none";
            return Slots("ground_callsign",group.Callsign,"awacs","Overwatch","callsign",_config.EffectivePlayerCallsign,"situation",DescribeSituation(snapshot,group,now),
                "recorded_location",location,"recorded_phase",group.SpeechMemory.HasHeardCall?"followup":"first",
                "recorded_new_loss",group.SpeechMemory.HasHeardCall&&group.Delivery.TotalLosses>group.SpeechMemory.HeardLossBaseline?"true":"false");
        }
        private bool TryQueueSupportPack(Snapshot snapshot,GroundSupportGroup group,float now,string threat,string profile)
        {
            string category=threat=="armor"||threat=="ground_armor"?"armor":threat=="ground_vehicles"?"vehicle":threat;
            if(category!="armor"&&category!="vehicle"&&category!="helicopter"&&category!="aircraft"&&category!="indirect")category="generic";
            var slots=SupportPackSlots(snapshot,group,now);
            slots["type"]=GroundSupportAircraftFacts.TypeFor(snapshot,group,now);
            int stage=group.Delivery.Stage(now);
            slots["recorded_delivery"]=stage==2?"desperate":stage>0||group.SpeechMemory.HasHeardCall?"urgent":"composed";
            slots["recorded_pack_key"]="support_pack_"+category;
            if(!RecordedRadioLibrary.Current.HasMatching(profile,slots["recorded_pack_key"],slots)){
                slots["recorded_pack_key"]="support_pack_generic";
                if(!RecordedRadioLibrary.Current.HasMatching(profile,slots["recorded_pack_key"],slots))return false;
            }
            var evidence=new List<string>();foreach(var unit in snapshot.UnitLifecycles)if(evidence.Count<8&&group.Threats.Contains(unit.Id))evidence.Add(unit.Id+":"+(GroundThreatCategory.FromRuntime(unit.IsGroundVehicle,unit.IsAircraft,unit.IsHelicopter,unit.ModelName,unit.TypeCode,unit.DefinitionKey)??"unknown")+":"+unit.ModelName);
            _log.LogInfo($"Support pack facts: {group.Callsign}; category={category}; selectedKey={slots["recorded_pack_key"]}; phase={slots["recorded_phase"]}; delivery={slots["recorded_delivery"]}; location={slots["recorded_location"]}; newLoss={slots["recorded_new_loss"]}; attackerFacts="+string.Join(" | ",evidence));
            bool queued=_sink.QueueCallout(RadioRole.Game,RadioEventType.GroundSupportHail,"recorded_support_pack",slots,now,HailPriority(group,now),10f,group.Id,0f,false);
            if(queued)group.Delivery.ReportDelivery(slots["recorded_delivery"]);
            return queued;
        }
        internal void PlanDeathSpeech(uint subjectId,RadioEventType type,string text,string voice=null)
        {
            if(type!=RadioEventType.GroundSupportHail&&type!=RadioEventType.GroundSupportAcknowledged)return;
            foreach(var group in _groups)if(group.Id==subjectId&&!group.Closed) {
                var receipt=GroundSpeechPlayback.Capture(subjectId,text)??new GroundSpeechReceipt{Valid=()=>!group.Closed&&!group.Resolved};
                if(type==RadioEventType.GroundSupportHail){group.NetworkRequestEpoch=group.SpeechMemory.Epoch;var finished=receipt.OnFinished;int epoch=group.SpeechMemory.Epoch,stage=group.Delivery.Stage(_statusNow),losses=group.Delivery.TotalLosses;string threat=ThreatForRecording(group);receipt.OnFinished=()=>{group.HailHistory.Heard(text,_statusNow);group.HailHistory.HeardSituation(_statusNow,epoch,stage,losses,threat);_sharedVoiceHistory.Heard(voice,group.Callsign,text,_statusNow);_lastHeardForSpeech=group;_lastHeardForSpeechAt=_statusNow;finished?.Invoke();};}
                receipt.ConfirmedDestroyed=()=>{if(group.MemberIds.Count==0)return false;foreach(uint id in group.MemberIds)if(!group.Delivery.WasLost(id))return false;return true;};
                var previousValid=receipt.Valid;var destroyed=receipt.ConfirmedDestroyed;
                receipt.Valid=()=>!destroyed()&&HasCurrentSpeaker(group)&&(previousValid==null||previousValid());
                GroundSpeechPlayback.Plan(subjectId,text,receipt);return;
            }
        }
        internal bool AllowsHail(uint id,string text,float now,string voice=null)
        {foreach(var group in _groups)if(group.Id==id)return group.HailHistory.Allows(text,now)&&(!group.SpeechMemory.HasHeardCall||_sharedVoiceHistory.Allows(voice,group.Callsign,text,now))&&group.HailHistory.AllowsSituation(now,group.SpeechMemory.Epoch,group.Delivery.Stage(now),group.Delivery.TotalLosses,ThreatForRecording(group));return true;}
        private bool HasCurrentSpeaker(GroundSupportGroup group)
        {
            if(group.Closed||group.Resolved)return false;
            if(_statusNow-_statusSnapshotAt<=2f){foreach(uint id in group.MemberIds)if(!group.Delivery.WasLost(id)&&_statusUnits.TryGetValue(id,out var u)&&u.IsFriendly&&u.IsGroundVehicle&&!u.Disabled)return true;return false;}
            foreach(uint id in group.MemberIds)if(!group.Delivery.WasLost(id))return true;return false;
        }
        internal void SuppressRepeatedHail(uint id,float now)
        {foreach(var group in _groups)if(group.Id==id){group.HailQuietUntil=now+15;group.NextHailAt=System.Math.Max(group.NextHailAt,now+15);return;}}
        internal void PlanRecordedSpeech(uint subjectId,RadioEventType type,RecordedRadioLine line)
        {
            if(type==RadioEventType.GroundSupportCompleted&&line.Key=="support_kill_reaction"){
                foreach(var g in _groups)if(g.Id==subjectId){int epoch=g.SpeechMemory.Epoch;GroundSpeechPlayback.Plan(subjectId,line.Text,new GroundSpeechReceipt{
                    Valid=()=>g.Resolved&&!g.Closed&&g.SpeechMemory.Epoch==epoch&&g.Delivery.KnownSurvivors>0});return;}
            }
            if(type!=RadioEventType.GroundSupportHail&&type!=RadioEventType.GroundSupportAcknowledged)return;
            foreach(var group in _groups)
            {
                if(group.Id!=subjectId||group.Closed)continue;
                int epoch=group.SpeechMemory.Epoch;
                GroundSpeechPlayback.Plan(subjectId,line.Text,new GroundSpeechReceipt {
                    Valid=()=>!group.Closed&&!group.Resolved&&group.SpeechMemory.Epoch==epoch&&
                        (type!=RadioEventType.GroundSupportAcknowledged||(group.Accepted&&(_activeGroup==group||CounterBatteryOwns(group.Id)))),
                    RequestOffer=type==RadioEventType.GroundSupportHail&&!group.Accepted,Memory=group.SpeechMemory,Epoch=group.SpeechMemory.Epoch,Losses=group.Delivery.TotalLosses,
                    Hail=type==RadioEventType.GroundSupportHail,HasLocation=!string.IsNullOrEmpty(line.Location)&&line.Location!="none",
                    X=group.Position.x,Z=group.Position.z });
                return;
            }
        }

        /// <summary>Blocks further audible hails for the gate interval; called when a hail is
        /// queued here or actually transmitted by the director.</summary>
        public void StartHailCooldown(float now)
        {
            _nextHailAllowedAt = Mathf.Max(_nextHailAllowedAt, GroundSupportHailGate.NextAllowedAt(now));

            for (int i = 0; i < _groups.Count; i++)
            {
                GroundSupportGroup group = _groups[i];
                if (group.Pending && !group.Closed && !group.Dismissed)
                    group.NextHailAt = Mathf.Max(group.NextHailAt, _nextHailAllowedAt);
            }
        }

        public void Update(Snapshot snapshot)
        {
            CacheStatusSnapshot(snapshot);
            ReconcileThreats(snapshot);
            UpdateBrokenArrow(snapshot);
            ResolveDestroyedThreats(snapshot.Time);
            FriendlyTacticalRegistry.Current.SupportLabels.Clear();
            FriendlyTacticalRegistry.Current.SupportIdentities.Clear();
            if (!Enabled)
            {
                Disable();
                return;
            }

            foreach (var group in _groups) if (!group.Closed)
                FriendlyTacticalRegistry.Current.AdoptSupportCallsign(group.AnchorUnitId, group.Callsign);
            GroundSupportMapHighlight.Set(_activeGroup?.MemberIds, _activeGroup?.Callsign);
            GroundSupportHud.Set(_activeGroup != null, _activeGroup == null ? default(GPos) : _activeGroup.Position, _activeGroup?.Callsign);
            float now = snapshot.Time;
            RefreshHelpAudience(now);
            for (int g = 0; g < _groups.Count; g++)
            {
                GroundSupportGroup group = _groups[g];
                if (group.Closed)
                    continue;
                ObserveMembers(snapshot,group);
                group.HasLoss=group.Delivery.RecentLosses(now)>0;

                bool alive = false;
                bool anchorUpdated = false;
                for (int i = 0; i < snapshot.UnitLifecycles.Count; i++)
                {
                    UnitLifecycleInfo unit = snapshot.UnitLifecycles[i];
                    if (!unit.IsFriendly || !unit.IsGroundVehicle || unit.Disabled || group.Delivery.WasLost(unit.Id))
                        continue;

                    bool member = group.MemberIds.Contains(unit.Id);
                    if (!member)
                        continue;

                    alive = true;
                    if (unit.Id == group.AnchorUnitId)
                    {
                        group.Position = unit.Position;
                        anchorUpdated = true;
                    }
                    else if (!anchorUpdated && member)
                    {
                        group.Position = unit.Position;
                    }
                }

                if (alive)
                {
                    group.LastSeenAliveAt = now;
                }
                else if (now - group.LastSeenAliveAt >= GroundSupportLostGraceSeconds)
                {
                    CloseGroup(group, now);
                    continue;
                }
                // The grace period protects against incomplete snapshots; it must not
                // let a confirmed-dead caller begin a new request before CloseGroup.
                if(!alive)continue;

                if(group.Pending&&!group.Accepted&&!group.Dismissed&&group.Delivery.ShouldEscalate(now,group.LastHailAt,group.LastDeliveryStage))
                    group.NextHailAt=Mathf.Min(group.NextHailAt,Mathf.Max(now,_nextHailAllowedAt));
                if (group.Pending && now >= group.NextHailAt)
                    QueueHail(snapshot, group, now);
                // An accepted task may send a factual worsening-status update, without
                // opening a second help request or changing its existing markers.
                if(group.Accepted&&!group.Dismissed&&!OwnsBrokenArrow(group)&&
                    group.Delivery.ShouldUpdateAccepted(now,group.AcceptedAt,group.LossesAtAcceptance,group.LastHailAt,group.LastDeliveryStage)&&
                    now>=_nextHailAllowedAt&&!_sink.SuppressGroundSupportHails()&&
                    !GroundSupportHailGate.ShouldHold(_sink.StableGrounded,snapshot.Player.Grounded,_sink.ShouldHoldStartupAwacs(now))&&
                    TryQueueRecordedLocation(snapshot,group,now,true))
                {
                    group.LastDeliveryStage=group.Delivery.Stage(now);group.LastHailAt=now;
                    StartHailCooldown(now);
                    _log.LogInfo($"Accepted support worsening update: {group.Callsign}; waited={now-group.AcceptedAt:0}s; newLosses={group.Delivery.TotalLosses-group.LossesAtAcceptance}");
                }
                if (!group.Dismissed || group.Accepted)
                {
                    foreach(uint member in group.MemberIds)FriendlyTacticalRegistry.Current.SupportIdentities[member]=group.Callsign;
                    var label=new FriendlySupportLabel{ Id=group.Id, Callsign=group.Callsign, Position=group.Position };
                    if(group.Accepted)FriendlyTacticalRegistry.Current.SupportLabels.Insert(0,label);
                    else FriendlyTacticalRegistry.Current.SupportLabels.Add(label);
                }
            }
            UpdateSupportCoordination(snapshot);
            UpdateStatusChecks(snapshot);
            UpdateLostContactChecks(snapshot);
            UpdateCasSupport(snapshot);
            UpdateCounterBattery(snapshot);
            UpdateBrokenArrowVisuals(snapshot);
        }

        private void ObserveMembers(Snapshot snapshot,GroundSupportGroup group)
        {
            // Only an actual registry formation may add un-attacked members. Mere proximity
            // is not enough to count an unrelated friendly vehicle as this group's casualty.
            foreach(var formation in FriendlyTacticalRegistry.Current.Groups)
                if(formation.Members.Contains(group.AnchorUnitId))
                    foreach(uint member in formation.Members)
                        if(!_groupsByUnit.TryGetValue(member,out var owner)||owner==group||owner.Closed)
                        {group.MemberIds.Add(member);_groupsByUnit[member]=group;}
            foreach(var unit in snapshot.UnitLifecycles)
                if(group.MemberIds.Contains(unit.Id)&&unit.IsFriendly&&unit.IsGroundVehicle){if(unit.Disabled)group.Delivery.ConfirmedLost(unit.Id,snapshot.Time);else if(!group.Delivery.WasLost(unit.Id)){group.Delivery.ObserveAlive(unit.Id);ObserveStatusMember(group,unit);}}
        }
        public void HandleMemberDestroyed(uint id,float now)
        {
            foreach(var defense in _brokenDefenders.Values)defense.ConfirmedLost(id,now);
            foreach(var group in _groups)
                if(!group.Closed&&group.MemberIds.Contains(id)&&group.Delivery.ConfirmedLost(id,now))
                {group.HasLoss=true;_log.LogInfo($"Confirmed support loss: {group.Callsign}; unit={id}; recentLosses={group.Delivery.RecentLosses(now)}; members={group.MemberIds.Count}; knownSurvivors={group.Delivery.KnownSurvivors}");bool wiped=group.MemberIds.Count>0;foreach(uint member in group.MemberIds)if(!group.Delivery.WasLost(member)){wiped=false;break;}if(wiped)CloseGroup(group,now);}
        }
        private readonly HashSet<uint> _worldPresent=new HashSet<uint>(),_worldDestroyed=new HashSet<uint>();
        public void ObserveWhileUncrewed(Snapshot snapshot)
        {CacheStatusSnapshot(snapshot);foreach(var group in _groups)if(!group.Closed)ObserveMembers(snapshot,group);ReconcileThreats(snapshot);_counterBattery.Observe(snapshot);}
        public void ObserveUncrewedAttack(RadioEvent evt,float now)
        {
            if(!_groupsByUnit.TryGetValue(evt.SubjectId,out var group)||group.Closed||group.Resolved)return;
            if(evt.AttackerId==0||_sink.IsKnownDestroyed(evt.AttackerId))return;
            CancelStatus(group);group.Threats.Track(evt.AttackerId,now);group.LastAttackAt=now;
            group.AttackerDescription=evt.AttackerDescription;group.RecordedThreat=RecordedRadioPolicy.ThreatLead(evt.AttackerDescription);group.Delivery.Attack(now);group.SpeechMemory.Attack(now);
        }
        private void ReconcileThreats(Snapshot snapshot)
        {
            if(!snapshot.HasUnitSnapshot)return;
            _worldPresent.Clear();_worldDestroyed.Clear();
            foreach(var unit in snapshot.UnitLifecycles)
            {_worldPresent.Add(unit.Id);if(unit.Disabled)_worldDestroyed.Add(unit.Id);}
            foreach(var group in _groups)
                if(!group.Closed&&!group.Resolved&&group.Threats.Reconcile(_worldPresent,_worldDestroyed,snapshot.Time))
                {group.ThreatResolutionPending=true;_log.LogInfo($"Support threats reconciled: {group.Callsign}; confirmed={group.Threats.AllRemovalsConfirmed}");}
        }
        private void CloseGroup(GroundSupportGroup group, float now)
        {
            if(OwnsBrokenArrow(group))group.Accepted=false; // objective response survives the caller; no ordinary assist cancellation

            if(CounterBatteryOwns(group.Id))_counterBattery.RequesterLost=true;
            CancelCasSupport(group);
            bool checkingContact=BeginLostContactChecks(group,now);
            CancelStatus(group);
            group.Closed = true;
            group.Pending = false;
            group.Accepted = false;
            RemoveQueuedGroundSupport(group.Id);
            CancelHailAudioAndRescheduleOthers(group, now);

            if (_activeGroup != group)
                return;

            _output.StopTransmissions(RadioEventType.SupportHandoff);
            _output.StopTransmissions(RadioEventType.GroundSupportAcknowledged);
            _activeGroup = null;
            GroundSupportMapHighlight.Set(null, null);
            GroundSupportHud.Set(false, default(GPos), null);
            CancelTransmissions(RadioEventType.GroundSupportVector);
            if(!checkingContact)_sink.QueueCallout(RadioRole.Awacs, RadioEventType.GroundSupportCanceled,
                "awacs_ground_support_lost", Slots(
                    "callsign", _config.EffectivePlayerCallsign,
                    "awacs", _config.AwacsCallsign.Value,
                    "ground_callsign", group.Callsign),
                now, CommsDirector.VoiceResponsePriority, 4f,
                subjectId: group.Id,
                duplicateWindowSeconds: GroundSupportDuplicateSeconds,
                bypassStartupHold: true);
            _log.LogInfo($"Ground support inactive: {group.Callsign}; accepted contact checks={checkingContact}; navigation cues cleared.");
        }

        public void HandleAttackerDestroyed(uint attackerId)
        {
            _brokenEmergency?.Killed(attackerId);
            _counterBattery.Destroyed(attackerId);
            if (attackerId == 0 || _groups.Count == 0)
                return;

            for (int i = 0; i < _groups.Count; i++)
            {
                GroundSupportGroup group = _groups[i];
                if (group.Closed || !group.Threats.Contains(attackerId))
                    continue;
                bool last=group.Threats.MarkDestroyed(attackerId);
                group.Cas.MarkDestroyed(attackerId);
                _log.LogInfo($"Support attacker destroyed: {group.Callsign}; attacker={attackerId}; remaining={group.Threats.Count}");
                if(!last)continue;

                // More attack events can follow the destruction event in this same update.
                // Finalize only after the whole batch has had a chance to add another attacker.
                group.ThreatResolutionPending = true;
            }
        }

        public void HandlePlayerKill(uint attackerId)
        {foreach(var group in _groups)if(!group.Closed&&!group.Resolved)group.Threats.CreditPlayerKill(attackerId);}

        private static string ThreatForRecording(GroundSupportGroup group)
        {return group.RecordedThreat??RecordedRadioPolicy.ThreatLead(group.AttackerDescription);}
        private static string RecordedThreatFor(Snapshot snapshot,RadioEvent evt)
        {
            if(CounterBatteryPolicy.IsIndirectAttack(snapshot,evt))return "indirect";
            if(snapshot!=null)foreach(var unit in snapshot.UnitLifecycles)if(unit.Id==evt.AttackerId)
                return GroundThreatCategory.FromRuntime(unit.IsGroundVehicle,unit.IsAircraft,unit.IsHelicopter,unit.ModelName,unit.TypeCode,unit.DefinitionKey);
            return RecordedRadioPolicy.ThreatLead(evt.AttackerDescription);
        }

        public void ResolveDestroyedThreats(float now)
        {
            for (int i = 0; i < _groups.Count; i++)
            {
                GroundSupportGroup group = _groups[i];
                if (!group.ThreatResolutionPending)
                    continue;

                group.ThreatResolutionPending = false;
                if (!group.Closed && group.Threats.Count == 0)
                    ResolveThreat(group, now);
            }
        }

        private void ResolveThreat(GroundSupportGroup group, float now)
        {
            if(OwnsBrokenArrow(group))return; // individual attacker clearance is not proof the objective is secure

            bool playerWasSupporting = group.Accepted && (_activeGroup == group || CounterBatteryOwns(group.Id));

            // Keep the mission-persistent group and callsign available for a genuinely new
            // engagement, but clear the current request/secondary immediately.
            group.Pending = false;
            group.Accepted = false;
            group.Dismissed = true;
            group.DismissedAt = now;
            group.Resolved = true;
            RemoveQueuedGroundSupport(group.Id);
            CancelHailAudioAndRescheduleOthers(group, now);
            _output.StopTransmissions(RadioEventType.GroundSupportAcknowledged);

            if (_activeGroup == group)
            {
                _activeGroup = null;
            GroundSupportMapHighlight.Set(null, null);
            GroundSupportHud.Set(false, default(GPos), null);
                CancelTransmissions(RadioEventType.GroundSupportVector);
            }

            if (playerWasSupporting && group.Threats.AllRemovalsConfirmed && group.Delivery.KnownSurvivors>0)
            {
                FinishCasSupport(group,now);
                BeginStatusFollowup(group,now);
                string completionDelivery=group.Delivery.CompletionDelivery(now);
                var completionSlots=Slots("callsign",_config.EffectivePlayerCallsign,"ground_callsign",group.Callsign,
                    "recorded_delivery",completionDelivery,"recorded_new_loss",group.Delivery.EngagementLosses>0?"true":"false",
                    "recorded_player_kill",group.Threats.PlayerKilledFinalAttacker?"true":"false");
                // Audition the stateful recording set on the established Hunter 3 pilot.
                // Other characters retain their existing bank until their own takes are reviewed.
                string completionVoice=RadioChatter.Audio.VoicePoolPolicy.SelectRecorded(RadioRole.Game,RadioEventType.GroundSupportCompleted,group.Callsign,group.Id);
                string completionProfile=completionVoice!=null&&completionVoice.StartsWith(RadioChatter.Audio.VoicePoolPolicy.Prefix)?completionVoice.Substring(RadioChatter.Audio.VoicePoolPolicy.Prefix.Length):null;
                bool reliefPack=_config.RecordedRadioEnabled.Value&&_config.VoicePoolEnabled.Value&&
                    _config.ElevenLabsPilotEnabled.Value&&completionProfile!=null&&RecordedRadioLibrary.Current.HasMatching(completionProfile,"support_completed_relief",completionSlots);
                bool reaction=reliefPack&&RecordedRadioLibrary.Current.HasMatching(completionProfile,"support_kill_reaction",completionSlots)&&
                    _killReactions.TryReserve(group.Id,now,group.Threats.PlayerKilledFinalAttacker,group.Delivery.EngagementLosses,group.Delivery.EngagementStrength,completionDelivery,KillReactionRoll());
                bool reactionQueued=reaction&&_sink.QueueCallout(RadioRole.Game,RadioEventType.GroundSupportCompleted,"ground_support_kill_reaction",completionSlots,now,CommsDirector.VoiceResponsePriority,6f,group.Id,0f,true);
                if(!reactionQueued)_sink.QueueCallout(RadioRole.Game, RadioEventType.GroundSupportCompleted,
                    reliefPack?"ground_support_completed_relief":"ground_support_completed",completionSlots,
                    now, CommsDirector.VoiceResponsePriority, 4f,
                    subjectId: group.Id,
                    duplicateWindowSeconds: 0f,
                    bypassStartupHold: true);
                _log.LogInfo($"Ground support task completed: {group.Callsign}; last tracked attacker destroyed.");
                if(reactionQueued)_log.LogInfo($"Recorded kill reaction: {group.Callsign}; confirmed player final attacker kill; replaces normal relief; global/group pacing reserved.");
                _log.LogInfo($"Support relief facts: {group.Callsign}; delivery={completionDelivery}; engagementLosses={group.Delivery.EngagementLosses}; knownSurvivors={group.Delivery.KnownSurvivors}; playerFinalKill={group.Threats.PlayerKilledFinalAttacker}; reviewedReliefPack={reliefPack}");
            }
            else
            {
                CancelCasSupport(group);
                if(playerWasSupporting&&!CounterBatteryOwns(group.Id))
                    _sink.QueueCallout(RadioRole.Awacs,RadioEventType.GroundSupportCanceled,
                        !group.Threats.AllRemovalsConfirmed?(group.Threats.HadMissingAttacker?"awacs_ground_support_contact_lost":"awacs_ground_support_inactive"):"awacs_ground_support_standdown",
                        Slots("callsign",_config.EffectivePlayerCallsign,"awacs",_config.AwacsCallsign.Value,"ground_callsign",group.Callsign),
                        now,CommsDirector.VoiceResponsePriority,5f,group.Id,0f,true);
                _log.LogInfo($"Ground support request resolved: {group.Callsign}; accepted={playerWasSupporting}; confirmed={group.Threats.AllRemovalsConfirmed}.");
                if(playerWasSupporting&&!group.Threats.AllRemovalsConfirmed)_log.LogInfo($"Support stood down with unconfirmed tracks: {group.Callsign}; missing={group.Threats.HadMissingAttacker}; inactive={group.Threats.HadInactiveAttacker}; no confirmed-destruction claim.");
            }
        }

        private bool QueueVector(Snapshot snapshot, GroundSupportGroup group, string playerCallsign, float now)
        {
            if (group == null || group.Closed)
                return false;

            string reference=RadioLocation.Relative(snapshot,group.Position);
            string range=RadioText.FormatRange(GPos.Distance2D(snapshot.Player.Position,group.Position),snapshot.Units);
            if(reference.Length>0)range+=". "+group.Callsign+" is "+reference;

            return _sink.QueueCallout(RadioRole.Awacs, RadioEventType.GroundSupportVector,
                "awacs_ground_support_vector", Slots(
                    "callsign", playerCallsign,
                    "awacs", _config.AwacsCallsign.Value,
                    "ground_callsign", group.Callsign,
                    "bearing", NumberSpeech.Bearing(GPos.Bearing(snapshot.Player.Position, group.Position)),
                    "range", range),
                now, CommsDirector.VoiceResponsePriority, 5f,
                subjectId: group.Id,
                duplicateWindowSeconds: GroundSupportDuplicateSeconds,
                bypassStartupHold: true);
        }

        private bool QueueAcknowledgement(Snapshot snapshot, GroundSupportGroup group, string playerCallsign, float now, bool followup)
        {
            if (group == null || group.Closed)
                return false;

            Dictionary<string, string> slots = Slots(
                "callsign", playerCallsign,
                "ground_callsign", group.Callsign,
                "situation", DescribeSituation(snapshot, group, now));
            slots["recorded_delivery"]=group.Delivery.AcknowledgementDelivery(now);
            if (!followup)
            {
                string ackVoice=RadioChatter.Audio.VoicePoolPolicy.SelectRecorded(RadioRole.Game,RadioEventType.GroundSupportAcknowledged,group.Callsign,group.Id);
                string ackProfile=ackVoice!=null&&ackVoice.StartsWith(RadioChatter.Audio.VoicePoolPolicy.Prefix)?ackVoice.Substring(RadioChatter.Audio.VoicePoolPolicy.Prefix.Length):null;
                // Acknowledging the player's approach does not assert a fresh attack.
                // Keep the recorded actor even when the last hit was over 20 seconds ago.
                if(_config.RecordedRadioEnabled.Value&&_config.VoicePoolEnabled.Value&&_config.ElevenLabsPilotEnabled.Value&&
                    ackProfile!=null&&RecordedRadioLibrary.Current.Has(ackProfile,"support_pack_ack"))
                {
                    var pack=SupportPackSlots(snapshot,group,now);
                    pack["recorded_delivery"]=group.Delivery.AcknowledgementDelivery(now);
                    pack["recorded_pack_key"]="support_pack_ack";
                    if(RecordedRadioLibrary.Current.HasMatching(ackProfile,"support_pack_ack",pack))
                        return _sink.QueueCallout(RadioRole.Game,RadioEventType.GroundSupportAcknowledged,"recorded_support_pack",pack,now,CommsDirector.VoiceResponsePriority,7f,group.Id,0f,true);
                }
                if(now-group.LastAttackAt<=20f)slots["recorded_ack_ready"]="true";
                slots["recorded_delivery"]=group.Delivery.AcknowledgementDelivery(now);
                _log.LogInfo($"Support acknowledgement facts: {group.Callsign}; delivery={slots["recorded_delivery"]}; recentLosses={group.Delivery.RecentLosses(now)}");
                slots["recorded_location"]=SupportLocationPolicy.ImportantBase(snapshot,group,now)??"none";
                slots["bearing"] = NumberSpeech.Bearing(GPos.Bearing(snapshot.Player.Position, group.Position));
                slots["range"] = RadioText.FormatRange(
                    GPos.Distance2D(snapshot.Player.Position, group.Position), snapshot.Units);
            }

            return _sink.QueueCallout(RadioRole.Game, RadioEventType.GroundSupportAcknowledged,
                followup ? "ground_support_followup_ack" : "ground_support_acknowledged", slots,
                now, CommsDirector.VoiceResponsePriority, 4f,
                subjectId: group.Id,
                duplicateWindowSeconds: 0f,
                bypassStartupHold: true);
        }

        private void RemoveQueuedGroundSupport(uint groupId)
        {
            _queue.RemoveAll(item =>
                item.SubjectId == groupId &&
                (item.Type == RadioEventType.GroundSupportLead || item.Type == RadioEventType.GroundSupportHail ||
                 item.Type == RadioEventType.GroundSupportAcknowledged ||
                 item.Type == RadioEventType.GroundSupportVector ||
                 item.Type == RadioEventType.GroundSupportDeclined ||
                 item.Type == RadioEventType.GroundSupportCompleted || item.Type == RadioEventType.SupportCoordination));
        }

        private void CancelHailAudioAndRescheduleOthers(GroundSupportGroup excluded, float now)
        {
            CancelTransmissions(RadioEventType.GroundSupportLead);
            CancelTransmissions(RadioEventType.GroundSupportHail);
            CancelTransmissions(RadioEventType.SupportCoordination);

            // StopTransmissions invalidates same-frame TTS requests of that type. Requeue other
            // pending groups on a later poll, after the audio clock has advanced.
            float retryAt = now + Mathf.Max(0.25f, _config.PollIntervalSeconds.Value);
            for (int i = 0; i < _groups.Count; i++)
            {
                GroundSupportGroup group = _groups[i];
                if (group != excluded && group.Pending && !group.Closed && !group.Dismissed)
                    group.NextHailAt = Mathf.Min(group.NextHailAt, retryAt);
            }
        }

        public void Disable()
        {
            ResetBrokenArrow();
            CancelCounterBattery(_statusNow,false);
            _killReactions.Reset();
            _sharedVoiceHistory.Clear();
            _conversationQuietUntil=0;
            _nextCoordinationAt=0;CancelTransmissions(RadioEventType.SupportCoordination);
            CancelLostContactChecks();
            CancelAllStatusChecks();_statusKinds.Clear();_statusUnits.Clear();_statusSnapshotAt=float.NegativeInfinity;_nextStatusAt=0;
            GroundSpeechPlayback.Clear();
            FriendlyTacticalRegistry.Current.SupportLabels.Clear();
            FriendlyTacticalRegistry.Current.SupportIdentities.Clear();
            _nextHailAllowedAt = 0f;_nextEarlyReportAt=0f;_helpAudience=false;
            if (_groups.Count == 0 && _activeGroup == null)
                return;

            foreach(var group in _groups)CancelCasSupport(group);
            _groups.Clear();
            _groupsByUnit.Clear();
            _activeGroup = null;
            GroundSupportMapHighlight.Set(null, null);
            GroundSupportHud.Set(false, default(GPos), null);
            _nextCallsign = 0;
            _lastHailed = null; _lastHailedAt = 0;
            _lastHeardForSpeech = null; _lastHeardForSpeechAt = 0;
            _queue.RemoveAll(item =>
                item.Type == RadioEventType.GroundSupportLead || item.Type == RadioEventType.GroundSupportHail ||
                item.Type == RadioEventType.GroundSupportAcknowledged ||
                item.Type == RadioEventType.GroundSupportVector ||
                item.Type == RadioEventType.GroundSupportDeclined ||
                item.Type == RadioEventType.GroundSupportCompleted ||
                item.Type == RadioEventType.GroundSupportCanceled);
            _output.StopTransmissions(RadioEventType.GroundSupportHail);
            _output.StopTransmissions(RadioEventType.GroundSupportAcknowledged);
            _output.StopTransmissions(RadioEventType.GroundSupportVector);
            _output.StopTransmissions(RadioEventType.GroundSupportDeclined);
            _output.StopTransmissions(RadioEventType.GroundSupportCompleted);
            _output.StopTransmissions(RadioEventType.GroundSupportCanceled);
        }

        public void StopHails()
        {
            CancelTransmissions(RadioEventType.GroundSupportLead);
            CancelTransmissions(RadioEventType.GroundSupportHail);
        }

        /// <summary>Lets every pending group hail again on the next poll. The caller decides
        /// whether flight state permits it.</summary>
        public void ReleasePendingHails(float now)
        {
            for (int i = 0; i < _groups.Count; i++)
            {
                GroundSupportGroup group = _groups[i];
                if (group.Pending && !group.Closed && !group.Dismissed)
                    group.NextHailAt = Mathf.Min(group.NextHailAt, now);
            }
        }

        /// <summary>Per-aircraft reset: hail throttles restart, but groups and callsigns are
        /// mission-persistent and survive.</summary>
        public void ResetHailTimers()
        {
            if(_brokenEmergency!=null&&!_brokenEmergency.Closed){_brokenEmergency.AcceptanceQueued=false;if(_brokenEmergency.CallHeardAt<0)_brokenEmergency.CallQueued=false;if(_brokenEmergency.AckHeardAt<0)_brokenEmergency.AckQueued=false;}
            CancelAllStatusChecks();
            _nextHailAllowedAt = 0f;_nextEarlyReportAt=0f;_helpAudience=false;
            for (int i = 0; i < _groups.Count; i++)
            {
                if (_groups[i].Pending)
                    _groups[i].NextHailAt = 0f;
            }
        }

        internal void AddRecognitionTargets(List<string> targets)
        {
            if(_activeGroup!=null&&!_activeGroup.Closed&&!_activeGroup.Resolved)targets.Add(_activeGroup.Callsign);
            if(_lastHailed!=null&&!_lastHailed.Closed&&!_lastHailed.Resolved&&!_lastHailed.Dismissed&&(_lastHailed.Pending||_lastHailed.Accepted)&&!targets.Contains(_lastHailed.Callsign))targets.Add(_lastHailed.Callsign);
            foreach(var group in _groups)if(targets.Count<16&&!group.Closed&&!group.Resolved&&!group.Dismissed&&(group.Pending||group.Accepted)&&!targets.Contains(group.Callsign))targets.Add(group.Callsign);
        }

        public bool TryHandleTransmission(Snapshot snapshot, string text, float now)
        {
            if (!Enabled)
                return false;

            if(TryBrokenArrowTransmission(snapshot,text,now))return true;
            if(TryCounterBatteryCommand(snapshot,text,now))return true;
            bool decline = VoiceIntentParser.IsGroundSupportDecline(text);
            if (!decline && (!VoiceIntentParser.IsGroundSupportAcceptance(text) ||
                !VoiceIntentParser.ContainsSpokenCallsign(text, _config.EffectivePlayerCallsign)))
                return false;

            GroundSupportGroup selected = null;
            for (int i = 0; i < _groups.Count; i++)
            {
                GroundSupportGroup candidate = _groups[i];
                if (candidate.Closed || candidate.Dismissed || (!candidate.Pending && !candidate.Accepted))
                    continue;

                if (VoiceIntentParser.ContainsSpokenCallsign(text, candidate.Callsign))
                {
                    selected = candidate;
                    break;
                }
            }

            // The numeric suffix may be omitted while the stem is unique among available
            // groups: "Anvil, this is Broadsword one-one, inbound" selects Anvil 1. Once two
            // Anvil groups exist, the player must say the full numbered callsign.
            if (selected == null)
            {
                int stemMatches = 0;
                for (int i = 0; i < _groups.Count; i++)
                {
                    GroundSupportGroup candidate = _groups[i];
                    if (candidate.Closed || candidate.Dismissed || (!candidate.Pending && !candidate.Accepted))
                        continue;

                    string stem = CallsignStem(candidate.Callsign);
                    if (VoiceIntentParser.ContainsSpokenCallsign(text, stem))
                    {
                        selected = candidate;
                        stemMatches++;
                    }
                }

                if (stemMatches != 1)
                    selected = null;
            }

            string normalized = SpeechText.Normalize(text);
            if (selected == null && _lastHailed != null && !_lastHailed.Closed && !_lastHailed.Dismissed && now-_lastHailedAt <= 90f &&
                (normalized.Contains("last unit") || normalized.Contains("last caller") || normalized.Contains("last call")) &&
                (normalized.Contains("assist") || normalized.Contains("inbound") || normalized.Contains("responding"))) selected = _lastHailed;
            if (selected == null) return false;

            if(OwnsBrokenArrow(selected)&&!decline)return AcceptBrokenArrow(snapshot,selected,now);
            if(!decline&&_brokenEmergency!=null&&_brokenEmergency.Accepted&&!_brokenEmergency.Closed&&!OwnsBrokenArrow(selected))ReleaseBrokenArrow(now);
            if (decline)
            {
                if(CounterBatteryOwns(selected.Id))CancelCounterBattery(now,true);else Decline(selected, now);
                return true;
            }

            if(selected.Accepted&&CounterBatteryOwns(selected.Id)){QueueCounterBatteryStatus(snapshot,true);return true;}
            if (selected.Accepted && _activeGroup == selected)
            {
                QueueAcknowledgement(snapshot, selected, _config.EffectivePlayerCallsign, now, true);
                _log.LogInfo($"Ground support follow-up addressed to {selected.Callsign}.");
                return true;
            }

            if (_activeGroup != null && _activeGroup != selected)
            {
                GroundSupportGroup previous = _activeGroup;
                CancelCasSupport(previous);
                previous.Accepted = false;
                previous.Pending = false;
                previous.Dismissed = true;
                previous.DismissedAt = now;
                previous.Resolved = false;
                RemoveQueuedGroundSupport(previous.Id);
                _log.LogInfo($"Ground support task switched from {previous.Callsign} to {selected.Callsign}.");
            }

            if(CounterBatterySources(snapshot,selected).Count>0)return AcceptCounterBattery(snapshot,selected,now);
            _activeGroup = selected;
            BeginSupportConversation(now);
            selected.Pending = false;
            selected.Accepted = true;
            selected.AcceptedAt=now;selected.LossesAtAcceptance=selected.Delivery.TotalLosses;
            selected.Delivery.Report(now);
            GroundSupportMapHighlight.Set(selected.MemberIds, selected.Callsign);
            GroundSupportHud.Set(true, selected.Position, selected.Callsign);
            selected.Dismissed = false;
            selected.Resolved = false;
            RemoveQueuedGroundSupport(selected.Id);
            CancelHailAudioAndRescheduleOthers(selected, now);

            // Future player-requested vectors now resolve to this group until another hail is accepted.
            _sink.CancelVectorCalls();
            CancelTransmissions(RadioEventType.GroundSupportVector);
            _sink.QueueCallout(RadioRole.Awacs, RadioEventType.SupportHandoff, "awacs_support_handoff",
                Slots("ground_callsign", selected.Callsign, "callsign", _config.EffectivePlayerCallsign, "awacs", _config.AwacsCallsign.Value, "flavor", ""),
                now, CommsDirector.VoiceResponsePriority+1, 6f, selected.Id, 0f, true);
            QueueAcknowledgement(snapshot, selected, _config.EffectivePlayerCallsign, now, false);
            BeginCasSupport(snapshot,selected);
            _log.LogInfo($"Ground support request accepted: {selected.Callsign}.");
            return true;
        }

        private void Decline(GroundSupportGroup group, float now)
        {
            CancelCasSupport(group);
            bool wasActive = _activeGroup == group;
            group.Pending = false;
            group.Accepted = false;
            group.Dismissed = true;
            group.DismissedAt = now;
            group.Resolved = false;

            RemoveQueuedGroundSupport(group.Id);
            CancelHailAudioAndRescheduleOthers(group, now);

            if (wasActive)
            {
                _activeGroup = null;
            GroundSupportMapHighlight.Set(null, null);
            GroundSupportHud.Set(false, default(GPos), null);
                CancelTransmissions(RadioEventType.GroundSupportVector);
            }

            _sink.QueueCallout(RadioRole.Game, RadioEventType.GroundSupportDeclined,
                "ground_support_declined", Slots("ground_callsign", group.Callsign),
                now, CommsDirector.VoiceResponsePriority, 4f,
                subjectId: group.Id,
                duplicateWindowSeconds: 0f,
                bypassStartupHold: true);
            _log.LogInfo($"Ground support request declined: {group.Callsign}.");
        }

        private static string CallsignStem(string callsign)
        {
            if (string.IsNullOrEmpty(callsign))
                return string.Empty;

            int separator = callsign.IndexOf(' ');
            return separator > 0 ? callsign.Substring(0, separator) : callsign;
        }

        public bool TryRespondNamedVector(Snapshot snapshot, string text, float now, string callsign)
        {
            GroundSupportGroup group;
            bool mentioned;
            bool ambiguous;
            ResolveNamedGroup(text, out group, out mentioned, out ambiguous);
            if (!mentioned)
                return false;

            if (ambiguous)
            {
                _sink.QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse,
                    "awacs_ground_support_ambiguous", VoiceSlots(callsign), now);
            }
            else if (group == null)
            {
                _sink.QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse,
                    "awacs_no_ground_support", VoiceSlots(callsign), now);
            }
            else
            {
                QueueVector(snapshot, group, callsign, now);
            }

            return true;
        }

        public void RespondVector(Snapshot snapshot, string text, float now, string callsign)
        {
            if (TryRespondNamedVector(snapshot, text, now, callsign))
                return;

            GroundSupportGroup group = null;
            if (VoiceIntentParser.ContainsSpokenCallsign(text, "secondary"))
            {
                if (IsAvailableGroup(_activeGroup))
                    group = _activeGroup;
            }
            else if (VoiceIntentParser.ContainsSpokenCallsign(text, "last support request"))
            {
                // "last support request" means the group whose hail most recently reached the
                // radio queue, whether it is still pending or has already been accepted.
                group = MostRecentRequest();
            }
            else
            {
                _sink.QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse,
                    "awacs_ground_support_reference_required", VoiceSlots(callsign), now);
                return;
            }

            if (group != null)
            {
                QueueVector(snapshot, group, callsign, now);
            }
            else
            {
                _sink.QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse,
                    "awacs_no_ground_support", VoiceSlots(callsign), now);
            }
        }

        private void ResolveNamedGroup(string text, out GroundSupportGroup selected, out bool mentioned, out bool ambiguous)
        {
            selected = null;
            mentioned = false;
            ambiguous = false;

            // Prefer a full numbered reference. Requiring "to" prevents a player callsign such
            // as Ranger 1-1 from being mistaken for the destination of an ordinary vector call.
            for (int i = 0; i < _groups.Count; i++)
            {
                GroundSupportGroup candidate = _groups[i];
                if (!VoiceIntentParser.ContainsSpokenCallsign(text, "to " + candidate.Callsign))
                    continue;

                mentioned = true;
                if (IsAvailableGroup(candidate))
                    selected = candidate;
                return;
            }

            int matches = 0;
            for (int stemIndex = 0; stemIndex < GroundSupportCallsigns.Length; stemIndex++)
            {
                string stem = GroundSupportCallsigns[stemIndex];
                if (!VoiceIntentParser.ContainsSpokenCallsign(text, "to " + stem))
                    continue;

                mentioned = true;
                for (int i = 0; i < _groups.Count; i++)
                {
                    GroundSupportGroup candidate = _groups[i];
                    if (!IsAvailableGroup(candidate) ||
                        CallsignStem(candidate.Callsign) != stem)
                    {
                        continue;
                    }

                    selected = candidate;
                    matches++;
                }
            }

            if (matches > 1)
            {
                selected = null;
                ambiguous = true;
            }
        }

        private GroundSupportGroup MostRecentRequest()
        {
            GroundSupportGroup newest = null;
            float newestHail = float.NegativeInfinity;
            for (int i = 0; i < _groups.Count; i++)
            {
                GroundSupportGroup candidate = _groups[i];
                if (!IsAvailableGroup(candidate) || candidate.LastHailAt < newestHail)
                    continue;

                newest = candidate;
                newestHail = candidate.LastHailAt;
            }

            return newest;
        }

        private static bool IsAvailableGroup(GroundSupportGroup group)
        {
            return group != null && !group.Closed && !group.Dismissed && (group.Pending || group.Accepted);
        }

        private void CancelTransmissions(RadioEventType type)
        {
            _queue.RemoveAll(item => item.Type == type);
            _output.StopTransmissions(type);
        }

        private Dictionary<string, string> VoiceSlots(string callsign)
        {
            return Slots(
                "callsign", callsign,
                "awacs", _config.AwacsCallsign.Value);
        }

        private static Dictionary<string, string> Slots(params string[] pairs)
        {
            Dictionary<string, string> slots = new Dictionary<string, string>();
            for (int i = 0; i + 1 < pairs.Length; i += 2)
                slots[pairs[i]] = pairs[i + 1];
            return slots;
        }
    }
}



