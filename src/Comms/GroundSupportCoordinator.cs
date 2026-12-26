using System.Collections.Generic;
using BepInEx.Logging;
using Overwatch.Game;
using Overwatch.Speech;
using UnityEngine;

namespace Overwatch.Comms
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
    if (!Enabled || evt.SubjectId == 0 || _sink.IsKnownDestroyed(evt.SubjectId) ||
        (evt.AttackerId != 0 && _sink.IsKnownDestroyed(evt.AttackerId))) return;
    _groupsByUnit.TryGetValue(evt.SubjectId, out var assigned);
    if (assigned != null && assigned.Delivery.WasLost(evt.SubjectId)) return;
    if (snapshot.HasUnitSnapshot && snapshot.UnitLifecycles.Exists(unit => unit.Id == evt.SubjectId && unit.Disabled)) return;

    var group = assigned != null && !assigned.Closed ? assigned : FindGroupNear(evt.Position);
    bool created = group == null;
    if (created)
    {
        group = new GroundSupportGroup { Id = evt.SubjectId, AnchorUnitId = evt.SubjectId,
            Position = evt.Position, Callsign = SupportCallsign(snapshot, evt.SubjectId) };
        _groups.Add(group);
        Transition(group, SupportRequestState.Waiting, now);
    }
    else
    {
        CancelStatus(group);
        FriendlyTacticalRegistry.Current.AdoptSupportCallsign(evt.SubjectId, group.Callsign);
    }
    bool restart = !created && group.Dismissed && (group.Resolved ||
        now >= group.DismissedAt + _config.GroundSupportRepeatSeconds.Value &&
        now >= group.LastAttackAt + _config.GroundSupportRepeatSeconds.Value);
    if (restart)
    {
        CancelCasSupport(group);
        group.IndirectSources.Clear();
        group.Threats.Restart(evt.AttackerId, now);
        group.AcceptedAt = float.NegativeInfinity;
        Transition(group, SupportRequestState.Waiting, now);
    }
    else group.Threats.Track(evt.AttackerId, now);

    if (restart || now > group.LastAttackAt + 20) group.HasLoss = false;
    group.MemberIds.Add(evt.SubjectId); _groupsByUnit[evt.SubjectId] = group;
    group.RecordedThreat = RecordedThreatFor(snapshot, evt);
    group.AttackerDescription = evt.AttackerDescription;
    group.Urgency.Attack(evt.SubjectId, now);
    group.SpeechMemory.Attack(now);
    group.Delivery.ObserveAlive(evt.SubjectId);
    group.Delivery.Attack(now);
    ObserveMembers(snapshot, group);
    NoteIndirectSource(snapshot, group, evt);
    if (evt.SubjectId == group.AnchorUnitId || group.AnchorUnitId == 0) group.Position = evt.Position;
    group.LastSeenAliveAt = group.LastAttackAt = now;
    if (created || restart)
    {
        QueueHail(snapshot, group, now);
        _log?.LogInfo("Support engagement started: " + group.Callsign + "; newGroup=" + created);
    }
}

        private GroundSupportGroup FindGroupNear(GPos position)
{
    // Squared horizontal distances avoid a square root for every candidate.
    double limit = System.Math.Max(0, _config.GroundSupportGroupRadiusM.Value);
    double best = limit * limit;
    GroundSupportGroup result = null;
    foreach (var group in _groups)
    {
        if (group.Closed) continue;
        double x = (double)position.x - group.Position.x, z = (double)position.z - group.Position.z;
        double squared = x * x + z * z;
        if (squared > best || result != null && squared == best) continue;
        best = squared; result = group;
    }
    return result;
}

        internal bool HoldsGroundName(string name)
        {
            foreach (var group in _groups)
            {
                if (!string.Equals(group.Callsign, name, System.StringComparison.OrdinalIgnoreCase)) continue;
                if (!group.Closed || group == _lostContactOwner || group == _activeGroup ||
                    group == _statusOwner || OwnsBrokenArrow(group) || CounterBatteryOwns(group.Id) ||
                    MultiplayerRadio.MapTaskOwner(group.Id) != 0) return true;
            }
            bool Mentions(string text) => !string.IsNullOrEmpty(text) && VoiceIntentParser.ContainsSpokenCallsign(text, name);
            for (int i = 0; i < _queue.Count; i++) if (Mentions(_queue[i].Text)) return true;
            return MultiplayerRadio.HasPendingSpeech(Mentions) ||
                (_output is Overwatch.Audio.RadioAudioPlayer player && player.HasPendingSpeech(Mentions));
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
    if (!IsAvailableGroup(group) || group.Accepted || OwnsBrokenArrow(group) || now < group.HailQuietUntil) return false;
    string threat = ThreatForRecording(group);
    int stage = group.Delivery.Stage(now);
    if (!group.HailHistory.AllowsSituation(now, group.SpeechMemory.Epoch, stage, group.Delivery.TotalLosses, threat))
    { group.NextHailAt = now + 5; return false; }
    bool atBase = snapshot.FriendlyAirbases.Exists(field =>
        GPos.Distance2D(field.Position, group.Position) <= System.Math.Max(1500, field.RadiusM));
    bool urgent = group.Urgency.IsUrgent(now, atBase, group.HasLoss);
    bool early = now >= _nextEarlyReportAt && group.Delivery.CanEarlyReport(now) &&
        (atBase || group.MemberIds.Count >= 2) && threat != null;
    if (_config.UrgentGroundSupportOnly.Value && !urgent && !early) return false;
    if (now < _nextHailAllowedAt)
    { group.NextHailAt = System.Math.Max(group.NextHailAt, _nextHailAllowedAt); return false; }
    bool startup = GroundSupportHailGate.ShouldHold(_sink.StableGrounded, snapshot.Player.Grounded, _sink.ShouldHoldStartupAwacs(now));
    if (startup || _sink.SuppressGroundSupportHails())
    { group.NextHailAt = now + (startup ? System.Math.Min(5, _config.GroundSupportRepeatSeconds.Value) : _config.GroundSupportRepeatSeconds.Value); return false; }

    bool queued = TryQueueRecordedLocation(snapshot, group, now);
    if (!queued)
    {
        if (now < group.HailQuietUntil) return false;
        if (_config.RecordedRadioEnabled.Value && now <= group.LastAttackAt + 20 && now >= group.LastRecordedLeadAt + 60)
        {
            string actor = Overwatch.Audio.VoicePoolPolicy.SelectRecorded(RadioRole.Game, RadioEventType.GroundSupportHail, group.Callsign, group.Id);
            string profile = RecordingProfile(actor);
            if (threat != null && profile != null && RecordedRadioLibrary.Current.Has(profile, threat + "_help") &&
                SendSupport(group, RadioRole.Game, RadioEventType.GroundSupportLead, "recorded_" + threat + "_lead", now,
                    Slots("ground_callsign", group.Callsign), 4, HailPriority(group, now) + 1, false)) group.LastRecordedLeadAt = now;
        }
        // No matching spoken hail. Retry later without claiming a report or
                // consuming the cooldown for other units that do have a recording.
                group.NextHailAt = now + _config.GroundSupportRepeatSeconds.Value;
                return false;
            }
            if (_config.UrgentGroundSupportOnly.Value && !urgent && early) _nextEarlyReportAt = now + 60;
    _lastHailed = group; _lastHailedAt = now;
    group.LastHailAt = now; group.LastDeliveryStage = stage;
    group.NextHailAt = now + _config.GroundSupportRepeatSeconds.Value;
    group.Delivery.Report(now); StartHailCooldown(now);
    return true;
}

        private bool TryQueueRecordedLocation(Snapshot snapshot,GroundSupportGroup group,float now,bool requireStaged=false)
        {
            if(!_config.RecordedRadioEnabled.Value||!_config.VoicePoolEnabled.Value||now-group.LastAttackAt>20f)return false;
            string threat=ThreatForRecording(group)??"unclassified";
            string voice=Overwatch.Audio.VoicePoolPolicy.SelectRecorded(RadioRole.Game,RadioEventType.GroundSupportHail,group.Callsign,group.Id);
            if(voice==null||!voice.StartsWith(Overwatch.Audio.VoicePoolPolicy.Prefix))return false;
            var slots=Slots("ground_callsign",group.Callsign,"recorded_threat",threat,"recorded_location",SupportLocationPolicy.ImportantBase(snapshot,group,now)??"none","situation",DescribeSituation(snapshot,group,now));
            string profile=voice.Substring(Overwatch.Audio.VoicePoolPolicy.Prefix.Length);
            if(RecordedRadioLibrary.Current.Has(profile,"support_pack_armor"))
                return TryQueueSupportPack(snapshot,group,now,threat,profile);
            if(slots["recorded_location"]=="none")return false;
            if(profile=="support03"&&group.Callsign=="Hunter 3"&&
                (threat=="armor"||threat=="ground_armor"||threat=="ground_vehicles"))
            {
                slots["recorded_threat"]=threat=="armor"?"ground_armor":threat;
                int stage=group.Delivery.Stage(now);
                slots["recorded_delivery"]=stage==2?"desperate":stage>0||group.Delivery.HasReported?"urgent":"composed";
                string support03Key=slots["recorded_threat"]+"_support03_location";
                if(RecordedRadioLibrary.Current.HasMatching(profile,support03Key,slots))
                {
                    _log.LogInfo($"Support03 support facts: at={now:0.0}; {group.Callsign}; threat={slots["recorded_threat"]}; recentLosses={group.Delivery.RecentLosses(now)}; delivery={slots["recorded_delivery"]}; location={slots["recorded_location"]}");
                    bool queued=_sink.QueueCallout(RadioRole.Game,RadioEventType.GroundSupportHail,"recorded_support03_hail",slots,now,HailPriority(group,now),10f,group.Id,0f,false);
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
    float until = GroundSupportHailGate.NextAllowedAt(now);
    if (until > _nextHailAllowedAt) _nextHailAllowedAt = until;
    AdjustPendingHails(group => System.Math.Max(group.NextHailAt, _nextHailAllowedAt));
}

        public void Update(Snapshot snapshot)
{
    CacheStatusSnapshot(snapshot); ReconcileThreats(snapshot); UpdateBrokenArrow(snapshot);
    ResolveDestroyedThreats(snapshot.Time);
    var registry = FriendlyTacticalRegistry.Current;
    registry.SupportLabels.Clear(); registry.SupportIdentities.Clear();
    if (!Enabled) { Disable(); return; }
    _supportObservationUnits.Clear();
    foreach (var unit in snapshot.UnitLifecycles) _supportObservationUnits[unit.Id] = unit;
    foreach (var group in _groups)
    {
        if (group.Closed) continue;
        ObserveMembers(snapshot, group);
        group.HasLoss = group.Delivery.RecentLosses(snapshot.Time) != 0;
        uint anchor = 0;
        foreach (uint id in group.MemberIds)
        {
            if (group.Delivery.WasLost(id) || !_supportObservationUnits.TryGetValue(id, out var unit) ||
                !unit.IsFriendly || !unit.IsGroundVehicle || unit.Disabled) continue;
            if (id == group.AnchorUnitId) { anchor = id; break; }
            if (anchor == 0 || id < anchor) anchor = id;
        }
        if (anchor == 0)
        {
            if (snapshot.Time >= group.LastSeenAliveAt + GroundSupportLostGraceSeconds) CloseGroup(group, snapshot.Time);
            continue;
        }
        group.Position = _supportObservationUnits[anchor].Position;
        group.LastSeenAliveAt = snapshot.Time;
        if (group.Pending && !group.Accepted && !group.Dismissed &&
            group.Delivery.ShouldEscalate(snapshot.Time, group.LastHailAt, group.LastDeliveryStage))
            group.NextHailAt = System.Math.Min(group.NextHailAt, System.Math.Max(snapshot.Time, _nextHailAllowedAt));
        if (group.Pending && snapshot.Time >= group.NextHailAt) QueueHail(snapshot, group, snapshot.Time);
        TryAcceptedStatus(snapshot, group);
        if (group.Dismissed && !group.Accepted) continue;
        foreach (uint id in group.MemberIds) registry.SupportIdentities[id] = group.Callsign;
        var label = new FriendlySupportLabel { Position = group.Position, Callsign = group.Callsign, Id = group.Id };
        if (group.Accepted) registry.SupportLabels.Insert(0, label); else registry.SupportLabels.Add(label);
    }
    UpdateSupportCoordination(snapshot); UpdateStatusChecks(snapshot); UpdateLostContactChecks(snapshot);
    UpdateCasSupport(snapshot); UpdateCounterBattery(snapshot); UpdateBrokenArrowVisuals(snapshot);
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
    _brokenEmergency?.Killed(attackerId); _counterBattery.Destroyed(attackerId);
    if (attackerId == 0) return;
    foreach (var group in _groups)
    {
        if (group.Closed || !group.Threats.Contains(attackerId)) continue;
        group.Cas.MarkDestroyed(attackerId);
        group.ThreatResolutionPending |= group.Threats.MarkDestroyed(attackerId);
        _log?.LogInfo("Support threat removed: " + group.Callsign + "; remaining=" + group.Threats.Count);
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
    // Clear the latch before callbacks; same-batch new attacks are already in
    // Threats and therefore prevent a premature completion.
    foreach (var group in _groups)
    {
        bool pending = group.ThreatResolutionPending;
        group.ThreatResolutionPending = false;
        if (pending && !group.Closed && group.Threats.Count == 0) ResolveThreat(group, now);
    }
}

        private void ResolveThreat(GroundSupportGroup group, float now)
{
    if (OwnsBrokenArrow(group)) return;
    bool assigned = group.Accepted && (_activeGroup == group || CounterBatteryOwns(group.Id));
    Transition(group, SupportRequestState.Resolved, now);
    RemoveQueuedGroundSupport(group.Id); CancelHailAudioAndRescheduleOthers(group, now);
    _output.StopTransmissions(RadioEventType.GroundSupportAcknowledged);
    ClearActiveSupport(group);
    if (assigned && group.Threats.AllRemovalsConfirmed && group.Delivery.KnownSurvivors > 0)
    {
        FinishCasSupport(group, now); BeginStatusFollowup(group, now);
        PublishConfirmedRelief(group, now);
    }
    else
    {
        CancelCasSupport(group);
        if (assigned && !CounterBatteryOwns(group.Id))
        {
            string result = group.Threats.AllRemovalsConfirmed ? "awacs_ground_support_standdown" :
                group.Threats.HadMissingAttacker ? "awacs_ground_support_contact_lost" : "awacs_ground_support_inactive";
            SendSupport(group, RadioRole.Awacs, RadioEventType.GroundSupportCanceled, result, now, SupportFields(group, _config.EffectivePlayerCallsign), 5);
        }
    }
    _log?.LogInfo("Support engagement ended: " + group.Callsign + "; assigned=" + assigned + "; confirmed=" + group.Threats.AllRemovalsConfirmed);
}

        private bool QueueVector(Snapshot snapshot, GroundSupportGroup group, string playerCallsign, float now)
{
    if (group == null || group.Closed) return false;
    var fields = SupportFields(group, playerCallsign);
    AddNavigation(fields, snapshot, group);
    string relation = RadioLocation.Relative(snapshot, group.Position);
    if (relation.Length != 0) fields["range"] += ". " + group.Callsign + " is " + relation;
    return _sink.QueueCallout(RadioRole.Awacs, RadioEventType.GroundSupportVector, "awacs_ground_support_vector",
        fields, now, CommsDirector.VoiceResponsePriority, 5, group.Id, GroundSupportDuplicateSeconds, true);
}

        private bool QueueAcknowledgement(Snapshot snapshot, GroundSupportGroup group, string playerCallsign, float now, bool followup)
{
    if (group == null || group.Closed) return false;
    string delivery = group.Delivery.AcknowledgementDelivery(now);
    if (!followup)
    {
        string profile = RecordingProfile(Overwatch.Audio.VoicePoolPolicy.SelectRecorded(RadioRole.Game, RadioEventType.GroundSupportAcknowledged, group.Callsign, group.Id));
        if (_config.RecordedRadioEnabled.Value && _config.VoicePoolEnabled.Value &&
            profile != null && RecordedRadioLibrary.Current.Has(profile, "support_pack_ack"))
        {
            var pack = SupportPackSlots(snapshot, group, now);
            pack["recorded_pack_key"] = "support_pack_ack"; pack["recorded_delivery"] = delivery;
            if (RecordedRadioLibrary.Current.HasMatching(profile, "support_pack_ack", pack))
                return SendSupport(group, RadioRole.Game, RadioEventType.GroundSupportAcknowledged, "recorded_support_pack", now, pack, 7);
        }
    }
    var fields = SupportFields(group, playerCallsign);
    fields.Add("situation", DescribeSituation(snapshot, group, now)); fields.Add("recorded_delivery", delivery);
    if (!followup)
    {
        AddNavigation(fields, snapshot, group);
        fields["recorded_location"] = SupportLocationPolicy.ImportantBase(snapshot, group, now) ?? "none";
        if (now <= group.LastAttackAt + 20) fields["recorded_ack_ready"] = "true";
    }
    return SendSupport(group, RadioRole.Game, RadioEventType.GroundSupportAcknowledged,
        followup ? "ground_support_followup_ack" : "ground_support_acknowledged", now, fields);
}

        private void RemoveQueuedGroundSupport(uint groupId) =>
    _queue.RemoveAll(item => item.SubjectId == groupId && SupportQueueTypes.Contains(item.Type));

        private void CancelHailAudioAndRescheduleOthers(GroundSupportGroup excluded, float now)
{
    foreach (var type in HailTypes) CancelTransmissions(type);
    float retry = now + System.Math.Max(.25f, _config.PollIntervalSeconds.Value);
    AdjustPendingHails(group => group == excluded ? group.NextHailAt : System.Math.Min(retry, group.NextHailAt));
}

        public void Disable()
{
    ResetBrokenArrow(); CancelCounterBattery(_statusNow, false); CancelLostContactChecks(); CancelAllStatusChecks();
    foreach (var group in _groups) CancelCasSupport(group);
    foreach (var type in SupportQueueTypes) CancelTransmissions(type);
    CancelTransmissions(RadioEventType.GroundSupportCanceled);
    _groupsByUnit.Clear(); _groups.Clear(); _supportObservationUnits.Clear();
    _statusKinds.Clear(); _statusUnits.Clear(); _statusSnapshotAt = float.NegativeInfinity;
    _killReactions.Reset(); _sharedVoiceHistory.Clear(); GroundSpeechPlayback.Clear();
    FriendlyTacticalRegistry.Current.SupportIdentities.Clear(); FriendlyTacticalRegistry.Current.SupportLabels.Clear();
    _activeGroup = _lastHailed = _lastHeardForSpeech = null;
    GroundSupportMapHighlight.Set(null, null); GroundSupportHud.Set(false, default(GPos), null);
    _conversationQuietUntil = _nextCoordinationAt = _nextStatusAt = _nextHailAllowedAt = _nextEarlyReportAt = 0;
    _lastHailedAt = _lastHeardForSpeechAt = 0; _nextCallsign = 0; _helpAudience = false;
}

        public void StopHails()
        {
            CancelTransmissions(RadioEventType.GroundSupportLead);
            CancelTransmissions(RadioEventType.GroundSupportHail);
        }

        /// <summary>Lets every pending group hail again on the next poll. The caller decides
        /// whether flight state permits it.</summary>
        public void ReleasePendingHails(float now) => AdjustPendingHails(group => System.Math.Min(now, group.NextHailAt));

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
    if (!Enabled) return false;
    if (TryBrokenArrowTransmission(snapshot, text, now) || TryCounterBatteryCommand(snapshot, text, now)) return true;
    bool declining = VoiceIntentParser.IsGroundSupportDecline(text);
    if (!declining && !(VoiceIntentParser.IsGroundSupportAcceptance(text) &&
        VoiceIntentParser.ContainsSpokenCallsign(text, _config.EffectivePlayerCallsign))) return false;
    var selected = AddressedSupportGroup(text);
    string folded = SpeechText.Normalize(text);
    if (selected == null && IsAvailableGroup(_lastHailed) && now <= _lastHailedAt + 90 &&
        (folded.Contains("last unit") || folded.Contains("last caller") || folded.Contains("last call")) &&
        (folded.Contains("assist") || folded.Contains("inbound") || folded.Contains("responding"))) selected = _lastHailed;
    if (selected == null) return false;
    if (declining)
    {
        if (CounterBatteryOwns(selected.Id)) CancelCounterBattery(now, true); else Decline(selected, now);
        return true;
    }
    if (OwnsBrokenArrow(selected)) return AcceptBrokenArrow(snapshot, selected, now);
    if (_brokenEmergency != null && _brokenEmergency.Accepted && !_brokenEmergency.Closed) ReleaseBrokenArrow(now);
    if (selected.Accepted)
    {
        if (CounterBatteryOwns(selected.Id)) { QueueCounterBatteryStatus(snapshot, true); return true; }
        if (_activeGroup == selected) { QueueAcknowledgement(snapshot, selected, _config.EffectivePlayerCallsign, now, true); return true; }
    }
    if (_activeGroup != null && _activeGroup != selected)
    {
        CancelCasSupport(_activeGroup);
        Transition(_activeGroup, SupportRequestState.Dismissed, now);
        RemoveQueuedGroundSupport(_activeGroup.Id);
    }
    if (CounterBatterySources(snapshot, selected).Count != 0) return AcceptCounterBattery(snapshot, selected, now);
    _activeGroup = selected; Transition(selected, SupportRequestState.Accepted, now);
    BeginSupportConversation(now); selected.Delivery.Report(now);
    GroundSupportHud.Set(true, selected.Position, selected.Callsign);
    GroundSupportMapHighlight.Set(selected.MemberIds, selected.Callsign);
    RemoveQueuedGroundSupport(selected.Id); CancelHailAudioAndRescheduleOthers(selected, now);
    _sink.CancelVectorCalls(); CancelTransmissions(RadioEventType.GroundSupportVector);
    var handoff = SupportFields(selected, _config.EffectivePlayerCallsign); handoff.Add("flavor", "");
    SendSupport(selected, RadioRole.Awacs, RadioEventType.SupportHandoff, "awacs_support_handoff", now, handoff, 6, CommsDirector.VoiceResponsePriority + 1);
    QueueAcknowledgement(snapshot, selected, _config.EffectivePlayerCallsign, now, false);
    BeginCasSupport(snapshot, selected);
    _log?.LogInfo("Support assigned: " + selected.Callsign);
    return true;
}

        private void Decline(GroundSupportGroup group, float now)
{
    CancelCasSupport(group); Transition(group, SupportRequestState.Dismissed, now);
    RemoveQueuedGroundSupport(group.Id); CancelHailAudioAndRescheduleOthers(group, now);
    ClearActiveSupport(group);
    SendSupport(group, RadioRole.Game, RadioEventType.GroundSupportDeclined, "ground_support_declined", now, Slots("ground_callsign", group.Callsign));
    _log?.LogInfo("Support declined: " + group.Callsign);
}

        private static string CallsignStem(string callsign) => (callsign ?? "").Split(new[] { ' ' }, 2)[0];

        public bool TryRespondNamedVector(Snapshot snapshot, string text, float now, string callsign)
{
    ResolveNamedGroup(text, out var group, out bool mentioned, out bool ambiguous);
    if (!mentioned) return false;
    if (group != null && !ambiguous) QueueVector(snapshot, group, callsign, now);
    else SupportVectorUnavailable(callsign, now, ambiguous ? "awacs_ground_support_ambiguous" : "awacs_no_ground_support");
    return true;
}

        public void RespondVector(Snapshot snapshot, string text, float now, string callsign)
{
    if (TryRespondNamedVector(snapshot, text, now, callsign)) return;
    bool secondary = VoiceIntentParser.ContainsSpokenCallsign(text, "secondary");
    bool recent = VoiceIntentParser.ContainsSpokenCallsign(text, "last support request");
    if (!secondary && !recent) { SupportVectorUnavailable(callsign, now, "awacs_ground_support_reference_required"); return; }
    var destination = secondary ? (IsAvailableGroup(_activeGroup) ? _activeGroup : null) : MostRecentRequest();
    if (destination == null) SupportVectorUnavailable(callsign, now, "awacs_no_ground_support");
    else QueueVector(snapshot, destination, callsign, now);
}

        private void ResolveNamedGroup(string text, out GroundSupportGroup selected, out bool mentioned, out bool ambiguous)
{
    var full = _groups.FindAll(group => VoiceIntentParser.ContainsSpokenCallsign(text, "to " + group.Callsign));
    mentioned = full.Count != 0;
    var matches = full.FindAll(IsAvailableGroup);
    if (!mentioned)
    {
        var stems = new HashSet<string>(GroundSupportCallsigns);
        foreach (var group in _groups) stems.Add(CallsignStem(group.Callsign));
        foreach (string stem in stems)
        {
            if (stem.Length == 0 || !VoiceIntentParser.ContainsSpokenCallsign(text, "to " + stem)) continue;
            mentioned = true;
            matches.AddRange(_groups.FindAll(group => IsAvailableGroup(group) && CallsignStem(group.Callsign) == stem));
        }
    }
    ambiguous = matches.Count > 1;
    selected = matches.Count == 1 ? matches[0] : null;
}

        private GroundSupportGroup MostRecentRequest()
{
    GroundSupportGroup result = null;
    foreach (var group in _groups)
        if (IsAvailableGroup(group) && (result == null || group.LastHailAt >= result.LastHailAt)) result = group;
    return result;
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

        private static Dictionary<string,string> Slots(params string[] pairs) => RadioSlots.Create(pairs);
    }
}



