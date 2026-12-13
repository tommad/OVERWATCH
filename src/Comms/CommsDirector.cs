using System.Collections.Generic;
using System.Text;
using BepInEx.Logging;
using RadioChatter.Game;
using RadioChatter.Speech;
using UnityEngine;

namespace RadioChatter.Comms
{
    internal sealed partial class CommsDirector : IGroundSupportCalloutSink, IStartupGateContext
    {
        private const int StableTicksRequired = 2;
        private const float DuplicateWindowSeconds = 60f;
        private const float PictureSuppressAfterContactSeconds = 20f;
        private const float MinDisplaySeconds = 3f;
        private const float MaxDisplaySeconds = 10f;
        private const float ReadBaseSeconds = 1.25f;
        private const float ReadSecondsPerWord = 0.38f;
        private const float ApproachResetDistanceM = 35000f;
        private const float ApproachCallDistanceM = 16000f;
        private const float ApproachRequiredInboundSeconds = 22f;
        private const float ApproachHeadingToleranceDeg = 75f;
        private const float ApproachInboundGraceSeconds = 6f;
        private const float ApproachMaxAltitudeAglM = 3500f;
        private const float ApproachCloseRangeM = 12000f;
        private const float ApproachMinClosingMeters = 15f;
        private const float CloseTargetBearingOmitMeters = 2f * 1852f;
        private const float VectorSuppressDistanceM = 4000f;
        private const float PlayerWeaponDuplicateSeconds = 1.5f;
        private const float PlayerGunsDuplicateSeconds = 5f;
        private const float PlayerWeaponReleaseSeconds = 2f;
        private const float PlayerDefensiveDuplicateSeconds = 6f;
        private const float MissileInterruptDebounceSeconds = 2.5f;
        private const float MissileRoutineSuppressSeconds = 8f;
        private const float NearAirbaseMinimumM = 1500f;
        private const float NearAirbaseRadiusBufferM = 2500f;
        private const float RtbFuelBingoFraction = 0.18f;
        private const float RtbVectorMinDistanceM = 18000f;
        private const float RtbVectorMaxDistanceM = 90000f;
        private const float RtbVectorHeadingToleranceDeg = 55f;
        private const float RtbVectorRequiredInboundSeconds = 18f;
        private const float RtbVectorInboundGraceSeconds = 6f;
        private const float RtbVectorMinClosingMeters = 20f;
        private const float RtbVectorCooldownSeconds = 90f;
        private const int MaxTransmissionsPerTick = 4;
        internal const int VoiceResponsePriority = 60;
        private const float VoiceResponseDuplicateWindowSeconds = 2f;
        private const int BattlefieldChatterPriority = 10;
        private readonly Config _config;
        private readonly IRadioOutput _output;
        private readonly ManualLogSource _log;
        private readonly PhraseEngine _phrases;
        private readonly List<RadioEvent> _patchedEvents = new List<RadioEvent>(16);
        private readonly TransmissionQueue _queue = new TransmissionQueue(DuplicateWindowSeconds);
        private readonly HashSet<uint> _announcedContacts = new HashSet<uint>();
        private readonly HashSet<uint> _warnedMissiles = new HashSet<uint>();
        private readonly HashSet<uint> _announcedPlayerKills = new HashSet<uint>();
        private readonly HashSet<uint> _announcedDestroyedUnits = new HashSet<uint>();
        private readonly Dictionary<uint, bool> _lastDisabledState = new Dictionary<uint, bool>(256);
        private readonly Dictionary<uint, ContactInfoRecord> _contactInfoLog = new Dictionary<uint, ContactInfoRecord>(64);
        private readonly Dictionary<string, float> _heldPlayerWeaponCalls = new Dictionary<string, float>(8);
        private readonly HashSet<string> _playerWeaponCallsSeenThisTick = new HashSet<string>();
        private readonly List<string> _stalePlayerWeaponCalls = new List<string>(8);
        private readonly StartupRadioGate _startupGate;
        private readonly InboundTracker _approachInbound = new InboundTracker();
        private readonly InboundTracker _rtbInbound = new InboundTracker();
        private readonly TowerReadbackSession _readbacks;
        private readonly BattlefieldChatterFeed _chatter;
        private readonly System.Func<bool> _radioIdleForChatter;
        private readonly System.Func<bool> _combatChatterAdmission;
        private bool _loggedFriendlyWeaponEvent;
        private readonly GroundSupportCoordinator _groundSupport;
        private readonly StationTransmissionHistory _stationTransmissionHistory = new StationTransmissionHistory();

        private int _aircraftInstanceId;
        private int _homeAirbaseInstanceId;
        private bool _homeAirbaseIsCarrier;
        private bool? _stableGrounded;
        private int _groundedTicks;
        private int _airborneTicks;
        private bool _takeoffClearanceAnnounced;
        private bool _airborneAnnounced;
        private bool _awaitingAwacsCheckIn;
        private float _checkInReminderDue = float.PositiveInfinity;
        private bool _checkedInThisSortie;
        private bool _approachAnnounced;
        private bool _finalAnnounced;
        private bool _landedAnnounced;
        private bool _successfulAirportLanding;
        private bool _ejectionAnnounced;
        private bool _destroyedAudioStopped;
        private bool _mpClientLogged;
        readonly RadioSessionEpoch _sessionEpoch=new RadioSessionEpoch();
        private bool _rtbFuelAnnounced;
        private bool _routineAwacsQuiet;
        private AwacsTrafficMode _awacsTrafficMode;
        private FlightMissionRole _flightMissionRole;
        private float _nextSnapshotLogTime;
        private float _suppressPictureUntil;
        private float _suppressRoutineAwacsUntil;
        private float _lastMissileWarnAt = float.NegativeInfinity;
        private bool _sessionActive;
        private readonly OperationalRadio _operations = new OperationalRadio();
        private readonly MissionTaskCoordinator _missionTask = new MissionTaskCoordinator();
        private readonly Dictionary<uint, float> _criticalThreatTimes = new Dictionary<uint, float>();
        private float _nextCriticalThreatAt;

        private readonly RadioConversation _radioConversation=new RadioConversation();
        private float _lastAwacsConversationAt = -100f;
        private int _conversationAircraft;
        private readonly TowerReplyContext _towerReplyContext=new TowerReplyContext();
        private readonly TowerAcknowledgement _towerAcknowledgement=new TowerAcknowledgement();


        public CommsDirector(Config config, IRadioOutput output, ManualLogSource log)
        {
            _config = config;
            _output = output;
            _log = log;
            _phrases = new PhraseEngine(log);
            _groundSupport = new GroundSupportCoordinator(config, log, _queue, output, this);
            _startupGate = new StartupRadioGate(config, log, _queue, output, this);
            _readbacks = new TowerReadbackSession(config, log, output,
                (role, phraseKey, slots, now) =>
                    QueueVoiceResponse(role, RadioEventType.VoiceCommandResponse, phraseKey, slots, now),
                ApplyFailedReadbackEffect);
            _chatter = new BattlefieldChatterFeed(config,
                (phraseKey, slots, now, subjectId) =>
                    !EasterConversation.IsSpecial(FriendlyTacticalRegistry.Current.AirCallsign(subjectId)) && Queue(RadioRole.Game, phraseKey=="battlefield_weapon"?RadioEventType.FriendlyWeaponCall:RadioEventType.BattlefieldChatter, phraseKey, slots,
                        now, BattlefieldChatterPriority, 3f, 0f, false, subjectId),
                () => {CancelTransmissions(RadioEventType.BattlefieldChatter);CancelTransmissions(RadioEventType.FriendlyWeaponCall);});
            _radioIdleForChatter = () =>
                !_startupGate.IsActive && !_awaitingAwacsCheckIn &&
                _readbacks.Count == 0 && _queue.Count == 0 && !HasAnyRadioAudioWork();
            _combatChatterAdmission=()=>{
                if(_startupGate.IsActive||_awaitingAwacsCheckIn||_readbacks.Count!=0)return false;
                for(int i=0;i<_queue.Count;i++)if(_queue[i].Priority>=VoiceResponsePriority)return false;
                return true;
            };
        }

        // IStartupGateContext — the flight-sequence state and queue queries the startup gate
        // reads, plus the two actions it pushes back through the director.
        bool IStartupGateContext.TakeoffClearanceAnnounced => _takeoffClearanceAnnounced;
        bool IStartupGateContext.AirborneAnnounced => _airborneAnnounced;
        bool IStartupGateContext.AwaitingAwacsCheckIn => _awaitingAwacsCheckIn;

        bool IStartupGateContext.SpokenTowerReadbacksEnabled()
        {
            return SpokenTowerReadbacksEnabled();
        }

        bool IStartupGateContext.IsStartupTakeoffCandidate(Snapshot snapshot)
        {
            return IsStartupTakeoffCandidate(snapshot);
        }

        bool IStartupGateContext.HasQueuedTransmission(RadioEventType type)
        {
            return HasQueuedTransmission(type);
        }

        bool IStartupGateContext.HasQueuedTransmission(RadioRole role)
        {
            return HasQueuedTransmission(role);
        }

        bool IStartupGateContext.HasPendingReadback(TowerReadbackKind kind)
        {
            return _readbacks.Has(kind);
        }

        void IStartupGateContext.QueueHeldWingmanLine(string text, float now, float availableAt)
        {
            QueueText(RadioRole.Game, RadioEventType.InGameComms, text,
                now, 45, 4f, 0f, false, DuplicateWindowSeconds, availableAt);
        }

        void IStartupGateContext.ReleasePendingGroundSupportHails(float now)
        {
            ReleasePendingGroundSupportHails(now);
        }

        /// <summary>A failed (abandoned) readback pushes flight-sequence state back; routing it
        /// through this single handler keeps the cross-subsystem write explicit.</summary>
        private void ApplyFailedReadbackEffect(FailedReadbackEffect effect)
        {
            if (effect == FailedReadbackEffect.ReopenLandingSequence)
            {
                _finalAnnounced = false;
                _approachAnnounced = false;
            }
            else if (effect == FailedReadbackEffect.CancelAwacsCheckIn)
            {
                _awaitingAwacsCheckIn = false;
                _checkInReminderDue = float.PositiveInfinity;
            }
        }

        // IGroundSupportCalloutSink — the narrow surface the ground-support coordinator
        // queues and reads through, so its callouts obey the director's dedup and
        // startup-hold rules.
        bool IGroundSupportCalloutSink.QueueCallout(
            RadioRole role,
            RadioEventType type,
            string phraseKey,
            IDictionary<string, string> slots,
            float now,
            int priority,
            float displaySeconds,
            uint subjectId,
            float duplicateWindowSeconds,
            bool bypassStartupHold)
        {
            return Queue(role, type, phraseKey, slots, now, priority, displaySeconds, 0f, false,
                subjectId: subjectId,
                duplicateWindowSecondsOverride: duplicateWindowSeconds,
                bypassStartupHold: bypassStartupHold);
        }

        void IGroundSupportCalloutSink.QueueVoiceResponse(RadioRole role, RadioEventType type, string phraseKey, IDictionary<string, string> slots, float now)
        {
            QueueVoiceResponse(role, type, phraseKey, slots, now);
        }

        void IGroundSupportCalloutSink.CancelVectorCalls()
        {
            CancelVectorCalls();
        }

        bool IGroundSupportCalloutSink.IsKnownDestroyed(uint subjectId)
        {
            return IsKnownDestroyed(subjectId);
        }

        bool IGroundSupportCalloutSink.ShouldHoldStartupAwacs(float now)
        {
            return _startupGate.ShouldHoldAwacs(now, false);
        }

        bool IGroundSupportCalloutSink.SuppressGroundSupportHails()
        {
            return SuppressGroundSupportHails();
        }

        bool? IGroundSupportCalloutSink.StableGrounded => _stableGrounded;

        public void Tick(Snapshot snapshot)
        {
            RadioChatter.Audio.VoicePoolPolicy.ElevenLabsPilot = _config.ElevenLabsPilotEnabled.Value;
            RadioChatter.Audio.ProductionCast.Enabled=_config.ExpandedCastEnabled.Value;
            if (!_config.Enabled.Value)
            {
                _sessionEpoch.Reset();EndSession();
                return;
            }

            if (!MultiplayerRadioPolicy.ClientAllowed(snapshot.Mode,(_config.MultiplayerClientRadio.Value||MultiplayerRadio.ClientSynchronized)))
            {
                if(!_mpClientLogged){_mpClientLogged=true;_log.LogInfo("Multiplayer client radio held: ExperimentalClientRadio is disabled.");}
                _sessionEpoch.Reset();EndSession();return;
            }
            if(snapshot.Mode==GameMode.MultiplayerClient){if(!_mpClientLogged){_mpClientLogged=true;_log.LogInfo("Multiplayer client radio active; synchronization status: "+MultiplayerRadio.Status+".");}}
            else _mpClientLogged=false;
            if (!snapshot.InMission){_sessionEpoch.Reset();EndSession();return;}
            if(_sessionEpoch.Observe(snapshot)){_log.LogInfo("Radio session reset: mission, faction or network role changed.");EndSession();}
            UpdateRadioCongestion(snapshot);

            _sharedSnapshot=snapshot;
            if(PlayerRadioIdentity.Waiting){_queue.Clear();return;}
            ObserveCommandBases(snapshot);

            if(MultiplayerRadio.Host&&(!snapshot.Player.Valid||snapshot.Player.Destroyed||snapshot.Player.Ejected)){TickSharedHostWithoutAircraft(snapshot);return;}
            if (!snapshot.Player.Valid)
            {
                ObserveUncrewedGroundEvents(snapshot);
                // Aircraft changes can briefly leave the host without a local aircraft while
                // the mission itself continues. Suspend output, but retain state keyed to the
                // current airframe (Winchester, mission role, stable flight state). A later valid
                // snapshot resets it only if the authoritative aircraft instance id changed.
                SuspendForMissingPlayer();
                return;
            }

            _sessionActive = true;
            if (!_config.RadioCommandsAvailable)
            {
                _awaitingAwacsCheckIn = false;
                _checkInReminderDue = float.PositiveInfinity;
            }

            if (!SpokenTowerReadbacksEnabled())
            {
                _readbacks.Clear();
                ClearTowerReadbackPrompts();
            }

            FriendlyTacticalRegistry.Current.RolePools=_config.CallsignRolePools.Value;
            FriendlyTacticalRegistry.Current.TypeOverrides=_config.CallsignTypeOverrides.Value;
            FriendlyTacticalRegistry.Current.Update(snapshot, _config.EffectivePlayerCallsign);
            UpdateEasterEggs(snapshot);
            RadioChatter.Audio.ProductionCast.Current.Observe(snapshot);
            if (_aircraftInstanceId != snapshot.Player.AircraftInstanceId)
                ResetForAircraft(snapshot.Player.AircraftInstanceId);
            _sortieHome.Observe(snapshot);
            TowerControlWorld.Tick(_config,snapshot);
            UpdateTowerVoiceStation(snapshot);
            UpdateApproachControl(snapshot);
            // Preserve completion notifications discovered while uncrewed: reset the sortie
            // before draining persistent task events, never clear their freshly queued reply.
            _pilotNow=snapshot.Time;
            DrainPatchedEvents(snapshot);
            UpdateFriendlyFire(snapshot);
            UpdateNuclearBroadcasts(snapshot);

            LogSnapshot(snapshot);
            _startupGate.Begin(snapshot);
            if (DetectPlayerDestroyed(snapshot))
                return;

            DetectDestroyedUnits(snapshot);
            _operations.Observe(snapshot);
            _groundSupport.Mood = _operations.Mood(snapshot.Time);
            _groundSupport.Update(snapshot);
            UpdateNaval(snapshot);UpdateNavalResupply(snapshot);
            var recognitionTargets=new List<string>();_groundSupport.AddRecognitionTargets(recognitionTargets);
            if(_naval!=null)foreach(var ship in _naval.Ships)if(recognitionTargets.Count<24&&!ship.Closed&&!ship.Resolved&&(ship.Pending||ship.Accepted)&&!recognitionTargets.Contains(ship.Callsign))recognitionTargets.Add(ship.Callsign);
            RadioSpeechContext.Set(snapshot,recognitionTargets);
            UpdateTowerIncident(snapshot);
            string taskUpdate = _missionTask.Update(snapshot);
            UpdateMissionCas(snapshot);
            if (taskUpdate != null&&!(_config.CasBriefings.Value&&_missionCas.HasSession&&_missionCas.AllDestroyed)) QueueText(RadioRole.Awacs, RadioEventType.VoiceCommandResponse,
                _config.EffectivePlayerCallsign + ", " + _config.AwacsCallsign.Value + ". " + taskUpdate, snapshot.Time, VoiceResponsePriority, 7f, 0f, false);
            string offer = _operations.UpdateOpportunity(snapshot, _config.EffectivePlayerCallsign, _config.AwacsCallsign.Value,
                _config.StrikeOpportunities.Value && !_groundSupport.HasActiveTask && !_missionTask.Active);
            if (offer != null)
            {
                uint id = _operations.OfferedTarget;
                int aircraft = snapshot.Player.AircraftInstanceId, mission = snapshot.MissionInstanceId;
                if (QueueText(RadioRole.Awacs, RadioEventType.StrikeOpportunity, offer, snapshot.Time, 40, 7f, 0f, false))
                    GroundSpeechPlayback.Plan(0, offer, new GroundSpeechReceipt
                    {
                        Valid = () => _experienceSnapshot != null && _experienceSnapshot.MissionInstanceId == mission &&
                            _experienceSnapshot.Player.AircraftInstanceId == aircraft && _operations.OfferedTarget == id,
                        OnFinished = () => _operations.MarkOfferHeard(id, aircraft, _experienceSnapshot.Time)
                    });
            }
            GPos strikePosition;
            if (_missionTask.Active){TacticalTaskVisual.Set(true, _missionTask.Position, _missionTask.Label, 1000);UpdateTaskMapCaption(snapshot);}
            else if (_operations.TryGetAcceptedPosition(out strikePosition)){TacticalTaskVisual.Set(true, strikePosition, "STRIKE TASK", 1000);TacticalTaskVisual.DescribeMap("Strike task",FormationKind.Generic);}
            else TacticalTaskVisual.Clear();
            _pilotNow=snapshot.Time;
            _chatter.Detect(snapshot);
            UpdateRoutineAwacsQuietState(snapshot);
            DetectContacts(snapshot);
            DetectMissiles(snapshot);
            DetectEjection(snapshot);
            DetectTower(snapshot);
            _startupGate.ReleaseWingmanFallback(snapshot);
            DetectApproach(snapshot);
            UpdateProcedure(snapshot);
            DetectRtb(snapshot);
            DetectVector(snapshot);
            DetectPicture(snapshot);
            _startupGate.TryRelease(snapshot);
            UpdateAwacsCheckInPrompt();
            _chatter.TryQueue(snapshot.Time, _radioIdleForChatter, _combatChatterAdmission);
            UpdateTacticalRoutine(snapshot);
            UpdatePlayerRecovery(snapshot);RefreshPlayerTaskFeedback(snapshot);
            ProcessQueue(snapshot.Time);
        }

        private void EndSession(bool preserveGroundSupport = false)
        {
            if(!preserveGroundSupport){_friendlyFire.Reset();FriendlyFireTelemetry.Reset();}
            if(!preserveGroundSupport){_naval?.Reset();NavalEvidence.Current.Reset();ResetTowerIncident();}
            bool stopOutput = _sessionActive;
            bool preserveLandingGreeting = preserveGroundSupport && _successfulAirportLanding;
            _sessionActive = false;
            RadioEventBus.Clear();
            ResetSession(preserveGroundSupport);

            if (stopOutput)
            {
                if (preserveLandingGreeting)
                    _output.StopAllExcept(RadioEventType.TowerLanded);
                else
                    _output.StopAll();
            }
        }

        private void SuspendForMissingPlayer()
        {
            FriendlyTacticalRegistry.Current.Active = false; TacticalTaskVisual.Clear();
            bool stopOutput = _sessionActive;
            _sessionActive = false;
            _queue.Clear();
            GroundSupportHud.Set(false, default(GPos), null);

            if (!stopOutput)
                return;

            if (_successfulAirportLanding)
                _output.StopAllExcept(RadioEventType.TowerLanded);
            else
                _output.StopAll();
        }

        private void DrainPatchedEvents(Snapshot snapshot)
        {
            _patchedEvents.Clear();
            _playerWeaponCallsSeenThisTick.Clear();
            RadioEventBus.Drain(_patchedEvents);
            ReleaseStalePlayerWeaponCalls(snapshot.Time);

            for (int i = 0; i < _patchedEvents.Count; i++)
            {
                RadioEvent evt = _patchedEvents[i];
                float now = snapshot.Time;

                switch (evt.Type)
                {
                    case RadioEventType.FriendlyFireEvidence:
                        ObserveFriendlyFire(evt,snapshot);
                        break;
                    case RadioEventType.PlayerAircraftChanged:
                        if (AircraftSessionPolicy.ShouldResetFromHudEvent(
                                _aircraftInstanceId,
                                evt.PlayerAircraftInstanceId,
                                snapshot.Player.AircraftInstanceId))
                        {
                            ResetForAircraft(evt.PlayerAircraftInstanceId);
                            _log.LogDebug($"Player aircraft changed: {evt.SubjectName ?? "none"} #{evt.PlayerAircraftInstanceId}");
                        }
                        else
                        {
                            _log.LogDebug(
                                $"Ignored redundant/transient HUD aircraft change: event #{evt.PlayerAircraftInstanceId}, " +
                                $"current #{_aircraftInstanceId}, snapshot #{snapshot.Player.AircraftInstanceId}.");
                        }
                        break;

                    case RadioEventType.PlayerAircraftDestroyed:
                        StopAudioForPlayerDestroyed(snapshot);
                        break;

                    case RadioEventType.UnitDestroyed:
                        if (evt.SubjectId != 0 && _announcedDestroyedUnits.Add(evt.SubjectId))
                            _log.LogInfo($"Event: unit destroyed: {evt.SubjectName}");

                        _groundSupport.HandleAttackerDestroyed(evt.SubjectId);
                        _groundSupport.HandleMemberDestroyed(evt.SubjectId,now);
                        CompleteAssignedTarget(evt.SubjectId,now);

                        // Crew distress comes from live damage/ejection telemetry,
                        // never a generic sentence started after aircraft destruction.
                        break;

                    case RadioEventType.CriticalThreat:
                        AnnounceCriticalAttack(snapshot, evt, now);
                        break;

                    case RadioEventType.GroundUnitUnderAttack:
                        _groundSupport.HandleGroundUnitUnderAttack(snapshot, evt, now);
                        break;

                    case RadioEventType.PlayerKill:
                        _groundSupport.HandlePlayerKill(evt.SubjectId);
                        CompleteAssignedTarget(evt.SubjectId,now);
                        if (_config.SplashCalls.Value && evt.SubjectId != 0 && _announcedPlayerKills.Add(evt.SubjectId))
                        {
                            CancelVectorCalls();
                            string key = evt.SubjectIsAircraft ? "awacs_splash_air" : "awacs_splash_ground";
                            Queue(RadioRole.Awacs, evt.Type, key, Slots(
                                "callsign", _config.EffectivePlayerCallsign,
                                "awacs", _config.AwacsCallsign.Value,
                                "type", RadioText.SpokenUnitName(evt.SubjectName)), now, 60, 4f, 15f, false);
                        }
                        break;

                    case RadioEventType.MissileThreat:
                        if (evt.SubjectId != 0 && _warnedMissiles.Add(evt.SubjectId))
                            AnnounceMissileThreat(snapshot, evt.BearingDeg, now);
                        break;

                    case RadioEventType.SortieSuccessful:
                        _successfulAirportLanding = true;
                        if (!UseProceduralTower(snapshot)&&_config.LandingCalls.Value && !_landedAnnounced)
                        {
                            _landedAnnounced = true;
                            Queue(RadioRole.Tower, RadioEventType.TowerLanded,
                                CarrierCommsPolicy.LandedPhraseKey(IsCarrierHome(snapshot)),
                                CommonSlots(), now, 70, 4f, 0f, false);
                        }
                        break;

                    case RadioEventType.TowerFinal:
                        if(UseProceduralTower(snapshot))break; // native assignment/traffic telemetry drives the scoped clearance
                        if (_config.LandingCalls.Value && !_finalAnnounced && snapshot.InMission && snapshot.Player.Valid &&
                            !RequestDrivenComms())
                        {
                            _finalAnnounced = true;
                            bool carrier = IsCarrierHome(snapshot);
                            Queue(RadioRole.Tower, RadioEventType.TowerFinal,
                                CarrierCommsPolicy.FinalPhraseKey(carrier),
                                LandingClearanceSlots(snapshot, evt.Text, carrier), now, 80, 4f, 0f, false);
                        }
                        break;

                    case RadioEventType.CommandAuthorization:
                    case RadioEventType.CommandMission:
                        HandleCommandAnnouncement(snapshot, evt);
                        break;

                    case RadioEventType.InGameComms:
                        if (_config.InGameComms.Value && snapshot.InMission && snapshot.Player.Valid)
                        {
                            string text = RadioText.SanitizeGameComms(evt.Text);
                            if (!string.IsNullOrEmpty(text))
                            {
                                if (!_startupGate.TryHoldMissionComms(snapshot, text, now))
                                    QueueText(RadioRole.Game, evt.Type, text, now, 45, 4f, 1f, false);
                            }
                        }
                        break;

                    case RadioEventType.PlayerVoiceCommand:
                        if (_config.Enabled.Value && _config.RadioCommandsAvailable &&
                            MultiplayerRadioPolicy.ClientAllowed(snapshot.Mode,(_config.MultiplayerClientRadio.Value||MultiplayerRadio.ClientSynchronized)) &&
                            MultiplayerRadioPolicy.VoiceScope(evt,snapshot) &&
                            snapshot.InMission && snapshot.Player.Valid)
                        {
                            HandleMicrophoneCommand(snapshot, evt.Text, now, evt.SourceRadioNet, evt.SourceCapturedAt, evt.SourceSelectedContact);
                        }
                        break;

                    case RadioEventType.TowerReadbackRequired:
                        if (SpokenTowerReadbacksEnabled() &&
                            TowerReadbackMatcher.TryCreate(evt.Text, out TowerReadbackExpectation expectation))
                        {
                            _readbacks.Add(expectation, now);
                            _log.LogInfo($"Awaiting spoken Tower {expectation.Kind.ToString().ToLowerInvariant()} readback from {expectation.Callsign}.");
                        }
                        break;

                    case RadioEventType.PlayerWeaponCall:
                        if (_config.PlayerWeaponCalls.Value && snapshot.InMission && snapshot.Player.Valid)
                        {
                            string text = RadioText.FormatPlayerWeaponCall(evt.Text);
                            if (!string.IsNullOrEmpty(text))
                            {
                                if (SuppressHeldPlayerWeaponCall(text, now))
                                    break;

                                float duplicateWindow = RadioText.IsGunsCall(text) ? PlayerGunsDuplicateSeconds : PlayerWeaponDuplicateSeconds;
                                QueueText(RadioRole.Player, evt.Type, text, now, 65, 2.5f, 0.5f, false, duplicateWindow);
                                _log.LogDebug($"Player weapon call: {text} ({evt.SubjectName ?? "unknown weapon"})");
                            }
                        }
                        break;

                    case RadioEventType.FriendlyWeaponCall:
                        if(TryEasterEggEvent(snapshot,evt))break;
                        if(!_loggedFriendlyWeaponEvent){_log.LogInfo("Friendly aircraft weapon events received; short-lived recorded combat chatter enabled.");_loggedFriendlyWeaponEvent=true;}
                        string weaponCall = RadioText.FormatPlayerWeaponCall(evt.Text);
                        if (!string.IsNullOrEmpty(weaponCall))
                        {
                            _chatter.AddCandidate(evt.SubjectId, evt.SubjectName, "battlefield_weapon",
                                Slots("call", weaponCall), now, 2);
                        }
                        break;

                    case RadioEventType.FriendlyDefensiveCall:
                        if(TryEasterEggEvent(snapshot,evt))break;
                        _chatter.AddCandidate(evt.SubjectId, evt.SubjectName, "battlefield_defensive", Slots("missile_confirmed","true"), now, 3);
                        break;
                    case RadioEventType.FriendlyPilotEvent:
                        if(!TryEasterEggEvent(snapshot,evt))QueuePilotEvent(snapshot,evt);
                        break;
                    case RadioEventType.FriendlyPilotRtb:
                        if(!TryEasterEggEvent(snapshot,evt))QueuePilotRtb(snapshot,evt);
                        break;
                }
            }

            _groundSupport.ResolveDestroyedThreats(snapshot.Time);
            ReleaseStalePlayerWeaponCalls(snapshot.Time);
            PromptForMissingTowerReadbacks(snapshot.Time);
        }

        private bool SuppressHeldPlayerWeaponCall(string text, float now)
        {
            // WeaponManager.Fire can repeat while the trigger is held; one phrase per hold is enough.
            _playerWeaponCallsSeenThisTick.Add(text);

            if (_heldPlayerWeaponCalls.ContainsKey(text))
            {
                _heldPlayerWeaponCalls[text] = now;
                return true;
            }

            _heldPlayerWeaponCalls[text] = now;
            return false;
        }

        private void ReleaseStalePlayerWeaponCalls(float now)
        {
            if (_heldPlayerWeaponCalls.Count == 0)
                return;

            _stalePlayerWeaponCalls.Clear();
            float releaseSeconds = Mathf.Max(PlayerWeaponReleaseSeconds, Mathf.Clamp(_config.PollIntervalSeconds.Value, 0.1f, 2f) * 1.5f);

            foreach (KeyValuePair<string, float> entry in _heldPlayerWeaponCalls)
            {
                if (_playerWeaponCallsSeenThisTick.Contains(entry.Key))
                    continue;

                if (now - entry.Value > releaseSeconds)
                    _stalePlayerWeaponCalls.Add(entry.Key);
            }

            for (int i = 0; i < _stalePlayerWeaponCalls.Count; i++)
                _heldPlayerWeaponCalls.Remove(_stalePlayerWeaponCalls[i]);
        }

        private void CompleteAssignedTarget(uint id,float now)
        {
            bool casTarget=_config.CasBriefings.Value&&_missionCas.HasSession&&_missionCas.Contains(id);
            if(casTarget)_missionCas.MarkDestroyed(id);
            bool completed=_missionTask.Destroyed(id);
            completed=_operations.Destroyed(id)||completed;
            if(!completed)return;
            TacticalTaskVisual.Clear();
            if(casTarget)return;
            QueueText(RadioRole.Awacs,RadioEventType.VoiceCommandResponse,
                _config.EffectivePlayerCallsign+", "+_config.AwacsCallsign.Value+". Assigned target destroyed. Task complete.",now,VoiceResponsePriority,7f,0f,false,bypassStartupHold:true);
        }
        private void DetectDestroyedUnits(Snapshot snapshot)
        {
            for (int i = 0; i < snapshot.UnitLifecycles.Count; i++)
            {
                UnitLifecycleInfo unit = snapshot.UnitLifecycles[i];
                if (unit.Id == 0 || unit.IsMissile || unit.IsPlayer)
                    continue;

                bool wasDisabled;
                if (_lastDisabledState.TryGetValue(unit.Id, out wasDisabled) && !wasDisabled && unit.Disabled)
                {
                    CompleteAssignedTarget(unit.Id,snapshot.Time);
                    if (_announcedDestroyedUnits.Add(unit.Id))
                        _log.LogInfo($"Event: unit destroyed by polling: {unit.DisplayName}");

                    _groundSupport.HandleAttackerDestroyed(unit.Id);
                    _groundSupport.HandleMemberDestroyed(unit.Id,snapshot.Time);
                }

                _lastDisabledState[unit.Id] = unit.Disabled;
            }

            _groundSupport.ResolveDestroyedThreats(snapshot.Time);
        }

        private void AnnounceCriticalAttack(Snapshot snapshot, RadioEvent evt, float now)
        {
            if (!_config.NewContactCalls.Value) return;
            if(ObserveNuclearLaunch(snapshot,evt,now))return;
            if(now < _nextCriticalThreatAt && !evt.SubjectIsMissile)return;
            AirbaseInfo? threatenedBase = CriticalThreatPolicy.TargetBase(snapshot,evt);
            if (!threatenedBase.HasValue) return;
            float last;
            if (_criticalThreatTimes.TryGetValue(evt.AttackerId, out last) && now-last < (evt.SubjectIsMissile?10f:60f)) return;
            string report = CriticalThreatPolicy.Text(_config.AwacsCallsign.Value,threatenedBase?.Name,evt.SubjectIsMissile);
            string launchAircraft=CriticalThreatPolicy.LaunchAircraft(snapshot,evt);if(launchAircraft!=null){string sourceTrack=CriticalThreatPolicy.LaunchTrack(snapshot,evt);report+=" Launch source, an enemy "+launchAircraft+(sourceTrack==null?".":", "+sourceTrack.ToLowerInvariant()+".");}
            if(launchAircraft==null)report+=" Launch source unconfirmed.";
            _log.LogInfo("Missile warning source: attacker="+evt.AttackerId+"; identified="+(launchAircraft??"unconfirmed")+"; target="+threatenedBase.Value.Name);
            if(_config.RecordedCasBriefings.Value&&RecordedControllerReports.Critical(snapshot,evt,_config.EffectivePlayerCallsign,_config.AwacsCallsign.Value,out var recordedCritical))report=recordedCritical;
            if (QueueText(RadioRole.Awacs, RadioEventType.CriticalThreat, report, now, 75, 7f, 0f, false, bypassStartupHold: true))
            {
                _criticalThreatTimes[evt.AttackerId] = now;
                _nextCriticalThreatAt = now + 25f;
            }
        }

        private void DetectContacts(Snapshot snapshot)
        {
            if (_config.CriticalContactsOnly.Value || !_config.NewContactCalls.Value || _routineAwacsQuiet || SuppressAutomaticAirContacts())
                return;

            for (int i = 0; i < snapshot.Contacts.Count; i++)
            {
                ContactInfo contact = snapshot.Contacts[i];
                if (!contact.IsAircraft || !contact.Observed || contact.Id == 0 || !_announcedContacts.Add(contact.Id))
                    continue;

                QueueContact(snapshot, contact, RadioEventType.NewContact, "awacs_new_contact", 50, 5f, 5f);
                _suppressPictureUntil = Mathf.Max(_suppressPictureUntil, snapshot.Time + PictureSuppressAfterContactSeconds);
            }
        }

        private void DetectMissiles(Snapshot snapshot)
        {
            if (!_config.MissileWarnings.Value && !_config.PlayerDefensiveCalls.Value)
                return;

            for (int i = 0; i < snapshot.MissileThreats.Count; i++)
            {
                MissileThreat threat = snapshot.MissileThreats[i];
                if (threat.Id == 0 || !_warnedMissiles.Add(threat.Id))
                    continue;

                AnnounceMissileThreat(snapshot, threat.BearingFromPlayerDeg, snapshot.Time);
            }
        }

        /// <summary>Announces a fresh missile threat with top priority. A live missile trumps
        /// routine chatter, so whatever AWACS/tower call is mid-transmission is cut off and the
        /// pending queue is purged (the calls below are urgent) before the warning goes out.
        /// Closely-spaced launches queue behind one another instead of stomping the last warning.</summary>
        private void AnnounceMissileThreat(Snapshot snapshot, float missileBearingDeg, float now)
        {
            // VWS can own these warnings without radio chatter interrupting another speaker.
            if (!_config.RadioMissileAlerts.Value) return;
            if (now - _lastMissileWarnAt > MissileInterruptDebounceSeconds)
                _output.StopAll();

            _lastMissileWarnAt = now;

            // Keep routine AWACS info (vector/picture) quiet through the immediate defensive moment.
            _suppressRoutineAwacsUntil = Mathf.Max(_suppressRoutineAwacsUntil, now + MissileRoutineSuppressSeconds);
            _suppressPictureUntil = Mathf.Max(_suppressPictureUntil, now + MissileRoutineSuppressSeconds);

            string breakCall = EscapeBreakCall(missileBearingDeg, snapshot.Player.HeadingDeg);

            if (_config.PlayerDefensiveCalls.Value)
                QueueText(RadioRole.Player, RadioEventType.PlayerDefensiveCall, "missile, " + breakCall + "!",
                    now, 100, 2.5f, 0f, true, PlayerDefensiveDuplicateSeconds);

            if (_config.MissileWarnings.Value)
                Queue(RadioRole.Awacs, RadioEventType.MissileThreat, "awacs_missile", Slots(
                    "callsign", _config.EffectivePlayerCallsign,
                    "bearing", NumberSpeech.Bearing(missileBearingDeg),
                    "break", breakCall), now, 100, 3f, 0f, true);
        }

        /// <summary>The defensive break to escape an incoming missile: turn to drive the threat onto
        /// the 3/9 line (the beam) with the smaller turn. A threat ahead of the wingline is beamed by
        /// breaking away from it; a threat behind the wingline by breaking toward its side.</summary>
        private static string EscapeBreakCall(float missileBearingDeg, float playerHeadingDeg)
        {
            float relative = Mathf.DeltaAngle(playerHeadingDeg, missileBearingDeg); // + = threat to the right
            bool breakRight = relative >= 0f ? relative > 90f : relative > -90f;
            return breakRight ? "break right" : "break left";
        }

        private void DetectEjection(Snapshot snapshot)
        {
            if (_ejectionAnnounced || !snapshot.Player.Ejected)
                return;

            _ejectionAnnounced = true;
            ResetMissionRoleToGeneral("ejection", snapshot.Time, false);

            if (!_config.PlayerEjectionCalls.Value)
                return;

            if (IsNormalAirportExitEjection(snapshot))
            {
                _log.LogDebug("Suppressing player ejection mayday for normal airport exit.");
                return;
            }

            _queue.Clear();
            _output.TransmitImmediate(RadioRole.Player, RadioEventType.PlayerEjectionCall, "mayday! mayday! ejecting!", 3f);
            _log.LogInfo("[Player] mayday! mayday! ejecting!");
        }

        private bool IsNormalAirportExitEjection(Snapshot snapshot)
        {
            bool nearAirbase = false;
            if (!_successfulAirportLanding && !snapshot.Player.Destroyed && snapshot.Player.Grounded &&
                TryGetHomeBase(snapshot, out AirbaseInfo home, out float distanceM))
            {
                nearAirbase = IsNearAirbase(home, distanceM);
            }

            return FlightExitPolicy.IsNormalAirportExit(
                _successfulAirportLanding,
                snapshot.Player.Destroyed,
                snapshot.Player.Grounded,
                nearAirbase);
        }

        private bool DetectPlayerDestroyed(Snapshot snapshot)
        {
            if (!snapshot.Player.Destroyed || snapshot.Player.Ejected)
                return false;

            ResetMissionRoleToGeneral("aircraft destroyed", snapshot.Time, false);

            if (!_destroyedAudioStopped)
                StopAudioForPlayerDestroyed(snapshot);

            return true;
        }

        private void ObserveUncrewedGroundEvents(Snapshot snapshot)
        {
            _patchedEvents.Clear();RadioEventBus.Drain(_patchedEvents);
            foreach(var evt in _patchedEvents)
            {
                if(evt.Type==RadioEventType.FriendlyFireEvidence&&MultiplayerRadio.Host){ObserveFriendlyFire(evt,snapshot);continue;}
                if(evt.Type==RadioEventType.UnitDestroyed)
                {_announcedDestroyedUnits.Add(evt.SubjectId);_groundSupport.HandleAttackerDestroyed(evt.SubjectId);_groundSupport.HandleMemberDestroyed(evt.SubjectId,snapshot.Time);}
                else if(evt.Type==RadioEventType.GroundUnitUnderAttack){if(MultiplayerRadio.Host)_groundSupport.HandleGroundUnitUnderAttack(snapshot,evt,snapshot.Time);else _groundSupport.ObserveUncrewedAttack(evt,snapshot.Time);}
                else if(MultiplayerRadio.Host&&evt.Type==RadioEventType.CommandAuthorization||MultiplayerRadio.Host&&evt.Type==RadioEventType.CommandMission)HandleCommandAnnouncement(snapshot,evt);
                else if(MultiplayerRadio.Host&&evt.Type==RadioEventType.FriendlyPilotEvent){if(!TryEasterEggEvent(snapshot,evt))QueuePilotEvent(snapshot,evt);}
                else if(MultiplayerRadio.Host&&evt.Type==RadioEventType.FriendlyPilotRtb){if(!TryEasterEggEvent(snapshot,evt))QueuePilotRtb(snapshot,evt);}
                else if(MultiplayerRadio.Host&&evt.Type==RadioEventType.FriendlyWeaponCall){if(!TryEasterEggEvent(snapshot,evt)){string call=RadioText.FormatPlayerWeaponCall(evt.Text);if(!string.IsNullOrEmpty(call))_chatter.AddCandidate(evt.SubjectId,evt.SubjectName,"battlefield_weapon",Slots("call",call),snapshot.Time,2);}}
                else if(MultiplayerRadio.Host&&evt.Type==RadioEventType.FriendlyDefensiveCall){if(!TryEasterEggEvent(snapshot,evt))_chatter.AddCandidate(evt.SubjectId,evt.SubjectName,"battlefield_defensive",Slots("missile_confirmed","true"),snapshot.Time,3);}
                else if(evt.Type==RadioEventType.PlayerKill)_groundSupport.HandlePlayerKill(evt.SubjectId);
                else if(evt.Type==RadioEventType.CriticalThreat&&_config.NewContactCalls.Value){var target=CriticalThreatPolicy.TargetBase(snapshot,evt);if(target.HasValue)_nuclearSalvo.Observe(evt,target.Value.Name,snapshot.Time);}
            }
            _groundSupport.ObserveWhileUncrewed(snapshot);
            if(MultiplayerRadio.Host)UpdateFriendlyFire(snapshot);
            UpdateNaval(snapshot);
            var recognitionTargets=new List<string>();_groundSupport.AddRecognitionTargets(recognitionTargets);
            if(_naval!=null)foreach(var ship in _naval.Ships)if(recognitionTargets.Count<24&&!ship.Closed&&!ship.Resolved&&(ship.Pending||ship.Accepted)&&!recognitionTargets.Contains(ship.Callsign))recognitionTargets.Add(ship.Callsign);
            RadioSpeechContext.Set(snapshot,recognitionTargets);
        }
        private void StopAudioForPlayerDestroyed(Snapshot snapshot=null)
        {
            if (_destroyedAudioStopped)
                return;

            _destroyedAudioStopped = true;
            _queue.Clear();
            // Losing the controlled-aircraft reference (menu/seat change) is not
            // evidence of a death, and a destroyed aircraft does not prove no chute.
            if(snapshot==null||!snapshot.Player.Destroyed&&!snapshot.Player.Ejected){_output.StopAll();return;}
            string key=snapshot.Player.Ejected?"player_aircraft_destroyed_ejection":"player_aircraft_destroyed_unknown";
            if(!RecordedRadioLibrary.Current.TryPick("overlord",key,null,out var line)){_output.StopAll();return;}
            string text=line.Text;
            _output.TransmitImmediate(RadioRole.Awacs, RadioEventType.PlayerAircraftDestroyed, text, 4f);
            _log.LogInfo($"[Awacs] {text}");
        }

        private bool IsStartupTakeoffCandidate(Snapshot snapshot)
        {
            if (!snapshot.InMission || !snapshot.Player.Valid)
                return false;

            if (!_config.TakeoffCalls.Value || _takeoffClearanceAnnounced)
                return false;

            if (!TryGetHomeBase(snapshot, out AirbaseInfo home, out float distanceM))
                return false;

            bool nearBase = IsNearAirbase(home, distanceM);
            if (!nearBase)
                return false;

            return snapshot.Player.Grounded ||
                   snapshot.Player.GearDown && snapshot.Player.AltitudeAglM < 30f && snapshot.Player.SpeedMs < 150f ||
                   snapshot.Player.AltitudeAglM < 8f && snapshot.Player.SpeedMs < 80f;
        }

        private bool HasAnyRadioAudioWork()
        {
            return _output.HasAudioWork(RadioRole.Tower) ||
                   _output.HasAudioWork(RadioRole.Awacs) ||
                   _output.HasAudioWork(RadioRole.Player) ||
                   _output.HasAudioWork(RadioRole.PlayerTower) ||
                   _output.HasAudioWork(RadioRole.PlayerFlight) ||
                   _output.HasAudioWork(RadioRole.PlayerAwacs) ||
                   _output.HasAudioWork(RadioRole.Game) ||
                   _output.HasAudioWork(RadioRole.System);
        }

        private bool HasQueuedTransmission(RadioEventType type)
        {
            for (int i = 0; i < _queue.Count; i++)
            {
                if (_queue[i].Type == type)
                    return true;
            }

            return false;
        }

        private bool HasQueuedTransmission(RadioRole role)
        {
            for (int i = 0; i < _queue.Count; i++)
            {
                if (_queue[i].Role == role)
                    return true;
            }

            return false;
        }

        private void ReleasePendingGroundSupportHails(float now)
        {
            if (_stableGrounded != false)
                return;

            _groundSupport.ReleasePendingHails(now);
        }

        /// <summary>With voice commands on and RequestDriven set, clearances and AWACS info are
        /// pull, not push: no automatic takeoff/approach/landing clearances and no periodic
        /// picture/vector/RTB-advisory calls — the player keys up and asks. Event-driven calls
        /// stay automatic: new contacts, missile warnings, splashes, bingo fuel, the airborne
        /// handoff, and welcome-home. The startup radio gate still holds AWACS while the player
        /// sits on the ramp (up to the usual 90 s cap).</summary>
        private bool RequestDrivenComms()
        {
            return _config.RadioCommandsAvailable && _config.VoiceRequestDriven.Value;
        }

        private bool SpokenTowerReadbacksEnabled()
        {
            return _config.RadioCommandsAvailable && _config.VoiceRequireTowerReadbacks.Value;
        }

        private void DetectTower(Snapshot snapshot)
        {
            AirbaseInfo home;
            float distanceM;
            bool hasHomeBase = TryGetHomeBase(snapshot, out home, out distanceM);
            bool nearBase = hasHomeBase && IsNearAirbase(home, distanceM);

            if (snapshot.Player.Grounded)
            {
                _groundedTicks++;
                _airborneTicks = 0;
            }
            else
            {
                _airborneTicks++;
                _groundedTicks = 0;
            }

            if (_stableGrounded != true && _groundedTicks >= StableTicksRequired)
            {
                bool wasAirborne = _stableGrounded == false;
                _stableGrounded = true;

                if (wasAirborne)
                {
                    _awaitingAwacsCheckIn = false;
                    _checkInReminderDue = float.PositiveInfinity;
                    _airborneAnnounced = false;
                    ResetMissionRoleToGeneral("landing", snapshot.Time, true);
                }

                if (!UseProceduralTower(snapshot)&&!wasAirborne && nearBase && _config.TakeoffCalls.Value && !_takeoffClearanceAnnounced &&
                    !RequestDrivenComms())
                {
                    _takeoffClearanceAnnounced = true;
                    _startupGate.OnAutomaticTakeoffClearance(snapshot.Time);

                    Queue(RadioRole.Tower, RadioEventType.TowerTakeoff,
                        CarrierCommsPolicy.TakeoffPhraseKey(home.IsCarrier),
                        TowerSlots(home), snapshot.Time, 70, 4f, 0f, false);
                }

                if (!UseProceduralTower(snapshot)&&wasAirborne && nearBase && _config.LandingCalls.Value && !_landedAnnounced)
                {
                    _landedAnnounced = true;
                    Queue(RadioRole.Tower, RadioEventType.TowerLanded,
                        CarrierCommsPolicy.LandedPhraseKey(home.IsCarrier),
                        CommonSlots(), snapshot.Time, 70, 4f, 0f, false);
                }
            }
            else if (_stableGrounded != false && _airborneTicks >= StableTicksRequired)
            {
                bool wasGrounded = _stableGrounded == true;
                _stableGrounded = false;
                _successfulAirportLanding = false;
                ReleasePendingGroundSupportHails(snapshot.Time);

                if (wasGrounded) {
                    _checkedInThisSortie = false;
                    ResetMissionRoleToGeneral("takeoff", snapshot.Time, true);
                }
                // The visual reminder must not depend indefinitely on a busy Tower net.
                // Only a confirmed ground-to-air transition at a friendly field arms it.
                if (wasGrounded && (nearBase || TowerDepartureContext.AtFriendlyDepartureSite(snapshot)) && _config.TakeoffCalls.Value && _config.RadioCommandsAvailable)
                {
                    _checkInReminderDue = snapshot.Time + 8f;
                    _log.LogInfo("Post-takeoff check-in reminder deadline armed: " + _checkInReminderDue);
                }

                if (!UseProceduralTower(snapshot)&&wasGrounded && nearBase && _config.TakeoffCalls.Value && !_airborneAnnounced)
                {
                    _airborneAnnounced = true;
                    _awaitingAwacsCheckIn = _config.RadioCommandsAvailable;
                    Queue(RadioRole.Tower, RadioEventType.TowerAirborne,
                        CarrierCommsPolicy.AirbornePhraseKey(home.IsCarrier),
                        CommonSlots(), snapshot.Time, 70, 4f, 0f, false);
                }
                else if (wasGrounded && nearBase && _config.TakeoffCalls.Value && !_airborneAnnounced &&
                    UseProceduralTower(snapshot) &&
                    !(_deckPad.AircraftId==snapshot.Player.AircraftInstanceId&&!_deckPad.Arrival&&_deckPad.Stage=="depart") &&
                    !(_towerProcedure.AircraftId == snapshot.Player.AircraftInstanceId &&
                      !_towerProcedure.Arrival && _towerProcedure.Stage == TowerProcedureStage.DepartureCleared))
                {
                    // This real takeoff did not pass through DepartureCleared.
                    // Send the recorded frequency handoff without inventing a clearance.
                    QueueUntrackedDepartureHandoff(snapshot,home);
                    _airborneAnnounced = true;
                    _awaitingAwacsCheckIn = _config.RadioCommandsAvailable;
                    _log.LogInfo("Post-takeoff Overwatch check-in reminder armed after an untracked procedural departure.");
                }
            }
        }

        private void DetectApproach(Snapshot snapshot)
        {
            if (snapshot.Player.Grounded || !_config.ApproachCalls.Value)
                return;

            AirbaseInfo home;float distanceM;
            if(UseProceduralTower(snapshot)){
                if(!TryProcedureBase(snapshot,true,out home))return;
                distanceM=GPos.Distance2D(snapshot.Player.Position,home.Position);
            }else if(!TryGetHomeBase(snapshot,out home,out distanceM))return;

            bool closing = _approachInbound.UpdateClosing(distanceM, ApproachMinClosingMeters);

            if (distanceM > ApproachResetDistanceM)
            {
                _approachAnnounced = false;
                _finalAnnounced = false;
                _approachInbound.ResetInbound();
                return;
            }

            bool descending = snapshot.Player.Velocity.y < -1.5f;
            bool pointedAtBase = IsPointedAt(snapshot.Player.Position, snapshot.Player.HeadingDeg, home.Position, ApproachHeadingToleranceDeg);
            bool belowApproachCeiling = snapshot.Player.AltitudeAglM < ApproachMaxAltitudeAglM;
            bool approachIntent = pointedAtBase || descending || snapshot.Player.GearDown || distanceM < ApproachCloseRangeM;
            bool inbound = closing && belowApproachCeiling && approachIntent;
            _approachInbound.Track(inbound, snapshot.Time, ApproachInboundGraceSeconds);

            bool inboundLongEnough = _approachInbound.InboundFor(snapshot.Time, ApproachRequiredInboundSeconds);

            // The distance/inbound state above keeps updating even in request-driven mode so a
            // mid-flight toggle behaves; only the announcement itself is pull-only.
            if (!_approachAnnounced && distanceM < ApproachCallDistanceM && inboundLongEnough && !RequestDrivenComms())
            {
                if(HandleApproachRequest(snapshot,"Approach, "+_config.EffectivePlayerCallsign+", inbound.",new VoiceIntent{Station=VoiceStation.Tower,Kind=VoiceIntentKind.RequestApproach},_config.EffectivePlayerCallsign))return;
                if(UseProceduralTower(snapshot)){RespondProcedure(snapshot,_config.EffectivePlayerCallsign,true);_approachAnnounced=true;return;}
                _approachAnnounced = true;
                Queue(RadioRole.Tower, RadioEventType.TowerApproach,
                    CarrierCommsPolicy.ApproachPhraseKey(home.IsCarrier),
                    CommonSlots(), snapshot.Time, 70, 4f, 20f, false);
            }
        }

        /// <summary>Quiet automatic combat information only from an explicit player command.
        /// Weapon state and flight direction are deliberately not treated as intent.
        /// This never gates urgent calls or direct voice-command responses.</summary>
        private void UpdateRoutineAwacsQuietState(Snapshot snapshot)
        {
            bool quiet = _awacsTrafficMode == AwacsTrafficMode.Quiet ||
                         _awacsTrafficMode == AwacsTrafficMode.Winchester;
            if (quiet == _routineAwacsQuiet)
                return;

            _routineAwacsQuiet = quiet;
            if (!quiet)
            {
                ReleasePendingGroundSupportHails(snapshot.Time);
                _log.LogDebug("Routine AWACS automatic callouts restored.");
                return;
            }

            // Forced/player-requested contact calls use BypassStartupHold and are preserved.
            _queue.RemoveAll(item => IsContactInfoCall(item.Type) && !item.BypassStartupHold);
            _startupGate.RemoveHeldAwacs(item => IsContactInfoCall(item.Type));
            // New-contact calls are always unsolicited. Purge any request already handed to the
            // asynchronous audio layer so it cannot surface after Winchester or radio quiet.
            _output.StopTransmissions(RadioEventType.NewContact);
            if (_awacsTrafficMode == AwacsTrafficMode.Winchester)
                _groundSupport.StopHails();
            _rtbInbound.Reset();
            string reason = _awacsTrafficMode == AwacsTrafficMode.Quiet
                ? "player-requested radio quiet"
                : "player-declared Winchester";
            _log.LogInfo($"Routine AWACS automatic callouts quieted: {reason}.");
        }

        private void DetectRtb(Snapshot snapshot)
        {
            if (!_config.RtbCalls.Value || snapshot.Player.Grounded || snapshot.Player.Ejected)
                return;

            if (!TryGetHomeBase(snapshot, out AirbaseInfo home, out float distanceM))
                return;

            if (!_rtbFuelAnnounced && snapshot.Player.FuelFraction > 0f && snapshot.Player.FuelFraction <= RtbFuelBingoFraction)
            {
                _rtbFuelAnnounced = true;
                Queue(RadioRole.Awacs, RadioEventType.RtbFuel, "awacs_rtb_fuel", Slots(
                    "callsign", _config.EffectivePlayerCallsign,
                    "awacs", _config.AwacsCallsign.Value,
                    "bearing", NumberSpeech.Bearing(GPos.Bearing(snapshot.Player.Position, home.Position)),
                    "range", RadioText.FormatRange(distanceM, snapshot.Units)), snapshot.Time, 55, 4f, 300f, false);
            }

            // The bingo-fuel warning above stays automatic. The periodic "continue RTB" vector
            // is pull-only in request-driven mode and is omitted while routine AWACS is quiet.
            if (RequestDrivenComms() || _routineAwacsQuiet)
                return;

            bool inRtbVectorRange = distanceM >= RtbVectorMinDistanceM && distanceM <= RtbVectorMaxDistanceM;
            if (!inRtbVectorRange)
            {
                _rtbInbound.Reset();
                return;
            }

            bool closing = _rtbInbound.UpdateClosing(distanceM, RtbVectorMinClosingMeters);

            bool pointedAtHome = IsPointedAt(snapshot.Player.Position, snapshot.Player.HeadingDeg,
                home.Position, RtbVectorHeadingToleranceDeg);
            bool inbound = closing && pointedAtHome && snapshot.Player.SpeedMs > 60f;
            _rtbInbound.Track(inbound, snapshot.Time, RtbVectorInboundGraceSeconds);

            bool inboundLongEnough = _rtbInbound.InboundFor(snapshot.Time, RtbVectorRequiredInboundSeconds);

            if (!inboundLongEnough)
                return;

            Queue(RadioRole.Awacs, RadioEventType.RtbVector, "awacs_rtb_vector", Slots(
                "callsign", _config.EffectivePlayerCallsign,
                "awacs", _config.AwacsCallsign.Value,
                "bearing", NumberSpeech.Bearing(GPos.Bearing(snapshot.Player.Position, home.Position)),
                "range", RadioText.FormatRange(distanceM, snapshot.Units)), snapshot.Time, 35, 4f, RtbVectorCooldownSeconds, false);
        }

        private void DetectVector(Snapshot snapshot)
        {
            if (!_config.VectorToTargetCalls.Value || !snapshot.HasSelectedTarget ||
                RequestDrivenComms() || _routineAwacsQuiet)
                return;

            if (snapshot.Time < _suppressRoutineAwacsUntil)
                return;

            float rangeM = GPos.Distance2D(snapshot.Player.Position, snapshot.SelectedTarget.Position);
            if (rangeM <= VectorSuppressDistanceM)
                return;

            QueueContact(snapshot, snapshot.SelectedTarget, RadioEventType.VectorToTarget, "awacs_vector", 40, 5f, _config.VectorIntervalSeconds.Value);
        }

        private void DetectPicture(Snapshot snapshot)
        {
            if (!_config.PictureUpdateCalls.Value || snapshot.Contacts.Count == 0 ||
                RequestDrivenComms() || _routineAwacsQuiet)
                return;

            if (snapshot.Time < _suppressPictureUntil || snapshot.Time < _suppressRoutineAwacsUntil)
                return;

            // The vector call owns the selected target; picture covers the remaining threats.
            uint excludeId = _config.VectorToTargetCalls.Value && snapshot.HasSelectedTarget
                ? snapshot.SelectedTarget.Id
                : 0;

            if (!TryNearestContact(snapshot, excludeId, out ContactInfo contact))
                return;

            QueueContact(snapshot, contact, RadioEventType.PictureUpdate, "awacs_picture", 30, 5f, _config.PictureIntervalSeconds.Value);
        }

        private void HandleVoiceCommand(Snapshot snapshot, string transcript, float now, bool interpreted=false, RadioNet sourceNet=RadioNet.Auto,string commandSource=null)
        {
            string text = transcript == null ? string.Empty : transcript.Trim();
            if (!SpeechTranscriptFilter.HasWords(text))
                return;

            if(HandlePlayerClearance(snapshot,text,sourceNet))return;
            string rawTranscript=text;text=RadioConversation.RepairWording(text);var recoveryTargets=new List<string>();_groundSupport.AddRecognitionTargets(recoveryTargets);
            if(_naval!=null)foreach(var ship in _naval.Ships)if(!ship.Closed&&!ship.Resolved&&(ship.Pending||ship.Accepted))recoveryTargets.Add(ship.Callsign);
            text=RadioTranscriptRecovery.Correct(text,_config.EffectivePlayerCallsign,recoveryTargets,out string recoveryReason);
            if(recoveryReason!=null)_log.LogInfo("Voice transcript recovery: "+recoveryReason+"; original=\""+rawTranscript+"\"; interpreted=\""+text+"\"");
            VoiceIntent intent = VoiceIntentParser.Parse(text, _config.AwacsCallsign.Value, _config.EffectivePlayerCallsign);
            var transmitNet=sourceNet!=RadioNet.Auto?sourceNet:RadioNetPanel.Active?RadioNetPanel.LastTransmit:RadioNet.Command;
            // A named friendly/human recipient is not an invitation for a controller to answer.
            if(intent.Station==VoiceStation.Unspecified&&!RadioConversation.StartsWithCallsign(text,_config.EffectivePlayerCallsign)){
                foreach(var unit in snapshot.UnitLifecycles){if(!unit.IsFriendly||unit.IsPlayer)continue;string recipient=FriendlyTacticalRegistry.Current.UnitCallsign(unit.Id);
                    if(!string.IsNullOrEmpty(recipient)&&RadioConversation.StartsWithCallsign(text,recipient)&&!recoveryTargets.Contains(recipient)&&!VoiceIntentParser.IsGroundAddress(text)){
                        _radioConversation.Clear();_log.LogInfo("Radio recipient is another unit: "+recipient+"; controller remains silent.");return;
                    }}
            }
            _radioConversation.Resolve(ref intent,text,_config.EffectivePlayerCallsign,snapshot.Player.AircraftInstanceId,transmitNet,now);
            if(!SpokenTowerReadbacksEnabled()){
                var acknowledgement=_towerAcknowledgement.Match(text,snapshot.Player.AircraftInstanceId,_config.EffectivePlayerCallsign,transmitNet,now);
                if(acknowledgement!=TowerAcknowledgementResult.None){
                    if(acknowledgement==TowerAcknowledgementResult.WrongRunway)QueueVoiceResponse(RadioRole.Tower,RadioEventType.VoiceCommandResponse,"tower_readback_incorrect",VoiceSlots(_config.EffectivePlayerCallsign),now);
                    _log.LogInfo("Optional Tower readback: "+acknowledgement+"; no new clearance requested.");return;
                }
            }
            if(TryPlayerDialogue(snapshot,text,intent,transmitNet,now))return;
            if(PlayerDialoguePolicy.Courtesy(text,_config.EffectivePlayerCallsign)){
                _log.LogInfo("Radio acknowledgement received; no controller clarification required.");return;
            }
            if(intent.Station==VoiceStation.Tower&&RadioConversation.Emergency(text))intent.Kind=VoiceIntentKind.DeclareEmergencyArrival;
            if(intent.Station==VoiceStation.Awacs&&RadioConversation.Emergency(text)){
                RespondPlayerMayday(snapshot,text);return;
            }
            text=RadioConversation.IdentifyAssist(text,_config.EffectivePlayerCallsign);
            if(_towerReplyContext.TryResolve(ref intent,text,snapshot.Player.AircraftInstanceId,now))
                _log.LogInfo("Tower readiness follow-up matched the active approach exchange.");
            bool casualConversation=intent.Kind==VoiceIntentKind.Unknown&&intent.StationAddressed&&intent.Station==VoiceStation.Awacs&&RadioConversation.Casual(text);
            if(casualConversation){intent.Callsign=_config.EffectivePlayerCallsign;intent.CallsignSpoken=VoiceIntentParser.ContainsSpokenCallsign(text,_config.EffectivePlayerCallsign);}
            if(MultiplayerRadio.InterceptCommand(text,_config.EffectivePlayerCallsign))return;
            RadioNetPanel.Addressed(intent.Station);
            string callsign = string.IsNullOrEmpty(intent.Callsign) ? _config.EffectivePlayerCallsign : intent.Callsign;
            _log.LogInfo($"Voice command: \"{text}\" -> {intent.Kind} ({intent.Station}, callsign \"{callsign}\"); route={commandSource??(interpreted?"validated-command":"direct-parser")}");

            if (text.Length > 0 && _config.VoiceShowRecognizedText.Value)
                _output.ShowSubtitle(RadioRole.Player, text, 4f);

            if(intent.Station==VoiceStation.Awacs&&System.Text.RegularExpressions.Regex.IsMatch(SpeechText.Normalize(text),@"\b(status|situation)\b")){
                bool friendly=false;foreach(var unit in snapshot.UnitLifecycles)if(unit.IsFriendly&&!unit.IsPlayer){string name=FriendlyTacticalRegistry.Current.UnitCallsign(unit.Id);if(!string.IsNullOrEmpty(name)&&VoiceIntentParser.ContainsSpokenCallsign(text,name))friendly=true;}
                if(friendly){QueueRecordedController("awacs_friendly_status_unavailable","awacs_unable",now);return;}
            }
            if(intent.Station==VoiceStation.Awacs&&System.Text.RegularExpressions.Regex.IsMatch(SpeechText.Normalize(text),@"\b(weather|forecast|visibility|wind)\b")){
                QueueRecordedController("awacs_weather_unavailable","awacs_unable",now);return;
            }
            if (intent.Station == VoiceStation.Awacs && _config.StrikeOpportunities.Value && _operations.TryReply(snapshot, text, callsign, _config.AwacsCallsign.Value, out string opportunityReply))
            {
                QueueText(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, opportunityReply, now, VoiceResponsePriority, 7f, 0f, false, bypassStartupHold: true);
                return;
            }
            bool namedTrack = commandSource=="deterministic-speech" && intent.Kind==VoiceIntentKind.RequestVector &&
                DeterministicRadio.NamesTrack(text);
            if (commandSource == "deterministic-speech" && intent.Kind == VoiceIntentKind.RequestVector &&
                SpeechText.IndexOfWord(SpeechText.Normalize(text), "vector to my selected contact") >= 0)
            {
                if (SelectedContactUnchanged(snapshot, snapshot.SelectedTarget.Id) && !IsKnownDestroyed(snapshot.SelectedTarget.Id))
                    QueueContact(snapshot, snapshot.SelectedTarget, RadioEventType.VectorToTarget, "awacs_vector", VoiceResponsePriority,
                        5f, 0f, force: true, callsignOverride: callsign);
                else QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "awacs_no_target", VoiceSlots(callsign), now);
                return;
            }
            if(intent.Kind!=VoiceIntentKind.RequestAssignedAssistVector&&!namedTrack&&HandleNavalResupply(snapshot,text,intent))return;
            if(intent.Station!=VoiceStation.Tower&&_naval!=null&&_naval.Handle(text,_config.EffectivePlayerCallsign))return;
            
            // Ground traffic is addressed directly rather than through Tower/AWACS format.
            // Acceptances require both callsigns; a decline needs the ground callsign plus
            // unmistakable negative wording such as "unable".
            if ((intent.Station != VoiceStation.Tower || VoiceIntentParser.IsGroundSupportDecline(text)) &&
                _groundSupport.TryHandleTransmission(snapshot, text, now))
            {
                if(VoiceIntentParser.IsGroundSupportAcceptance(text)&&VoiceIntentParser.ContainsSpokenCallsign(text,_config.EffectivePlayerCallsign)){_naval?.ReleaseForSwitch();ResetMissionRoleToGeneral("named assist accepted",now,true);}
                CancelTransmissions(RadioEventType.VoiceCommandResponse);
                return;
            }

            if (SpokenTowerReadbacksEnabled() && _readbacks.TryHandle(text, intent, now))
                return;
            if (VoiceIntentParser.IsGroundAddress(text))
            { _log.LogInfo("Ground-addressed transmission left off AWACS channel."); return; }

            // Radio discipline: a proper call is "<station>, [this is] <callsign>, <request>".
            // A malformed call gets a corrective reply instead of an answer.
            // "mission <role>" is itself an explicit mode-selection command. Keep it usable as
            // a terse cockpit control even when ordinary radio requests require full phraseology.
            bool explicitMissionCommand = intent.Kind == VoiceIntentKind.SetMissionRole &&
                                          VoiceIntentParser.ContainsMissionCommandWord(text);
            bool explicitStateDeclaration = intent.Kind == VoiceIntentKind.DeclareWinchester;
            bool awacsFollowup = false;
            // A transmission to a ground unit is not an invitation for AWACS to police it.
            if (intent.Station == VoiceStation.Unspecified && !explicitMissionCommand && !explicitStateDeclaration && !awacsFollowup)
            { _log.LogInfo("Leaving non-AWACS transmission to its addressed station."); return; }
            if (_config.VoiceRequireProperCalls.Value && !explicitMissionCommand && !explicitStateDeclaration && !awacsFollowup)
            {
                if (!intent.StationAddressed)
                {
                    QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "radio_format_unaddressed", VoiceSlots(callsign), now);
                    return;
                }

                if (!intent.CallsignSpoken && !casualConversation)
                {
                    if (intent.Station == VoiceStation.Tower)
                        QueueVoiceResponse(RadioRole.Tower, RadioEventType.VoiceCommandResponse, "radio_format_no_callsign_tower", VoiceSlots(callsign), now);
                    else
                        QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "radio_format_no_callsign_awacs", VoiceSlots(callsign), now);
                    return;
                }
            }

            if (intent.Station == VoiceStation.Awacs && intent.CallsignSpoken)
            { _lastAwacsConversationAt = now; _conversationAircraft = snapshot.Player.AircraftInstanceId; }
            if(HandleApproachRequest(snapshot,text,intent,callsign))return;
            switch (intent.Kind)
            {
                case VoiceIntentKind.AcceptSupportRequest:
                    // Named ground/naval acceptances were already handled above. Never turn a
                    // missed support address into a landing clearance just because it says inbound.
                    if(recoveryTargets.Count>0&&QueueUnitClarification(snapshot))break;
                    QueueVoiceResponse(RadioRole.Awacs,RadioEventType.VoiceCommandResponse,recoveryTargets.Count>0?"awacs_ground_support_ambiguous":"awacs_no_ground_support",VoiceSlots(callsign),now);
                    break;
                case VoiceIntentKind.DeclareEmergencyArrival:
                    RespondEmergencyArrival(snapshot,callsign);
                    break;
                case VoiceIntentKind.RequestTakeoff:
                    RespondTakeoff(snapshot, now, callsign);
                    break;
                case VoiceIntentKind.RequestLanding:
                    RespondLanding(snapshot, now, callsign);
                    break;
                case VoiceIntentKind.RequestApproach:
                    RespondApproach(snapshot, now, callsign);
                    break;
                case VoiceIntentKind.ReportFieldInSight:
                case VoiceIntentKind.ReportGoAround:
                case VoiceIntentKind.ReportRunwayVacated:
                    RespondProcedureReport(snapshot,callsign,intent.Kind);
                    break;
                case VoiceIntentKind.CancelTask:
                    if(intent.Station==VoiceStation.Awacs)CancelPlayerAssignment(now,callsign);
                    else QueueVoiceResponse(RadioRole.Tower,RadioEventType.VoiceCommandResponse,"tower_unable",VoiceSlots(callsign),now);
                    break;
                case VoiceIntentKind.RequestCasBriefing:
                    RespondCasBrief(snapshot,callsign);
                    break;
                case VoiceIntentKind.RequestPicture:
                    RespondPicture(snapshot, now, callsign);
                    break;
                case VoiceIntentKind.RequestVector:
                    if (namedTrack)
                    {
                        RespondNamedTrack(snapshot,text,now,callsign);
                        break;
                    }
                    if (!_groundSupport.TryRespondNamedVector(snapshot, text, now, callsign))
                        RespondVector(snapshot, now, callsign);
                    break;
                case VoiceIntentKind.RequestVectorGroundSupport:
                    _groundSupport.RespondVector(snapshot, text, now, callsign);
                    break;
                case VoiceIntentKind.RequestAssignedAssistVector:
                    if (intent.Station == VoiceStation.Awacs) RespondAssignedAssistVector(snapshot, callsign);
                    break;
                case VoiceIntentKind.RequestVectorObjective:
                    RespondVectorObjective(snapshot, now, callsign, intent.ObjectiveQuery);
                    break;
                case VoiceIntentKind.RequestObjectiveList:
                    RespondObjectiveList(snapshot, now, callsign);
                    break;
                case VoiceIntentKind.RequestVectorHome:
                    RespondVectorHome(snapshot, now, callsign);
                    break;
                case VoiceIntentKind.ReportReturnToBase:
                    RespondPlayerRtb(snapshot,text,intent,now,callsign);
                    break;
                case VoiceIntentKind.DeclareWinchester:
                    SetAwacsTrafficMode(AwacsTrafficMode.Winchester, now, callsign);
                    break;
                case VoiceIntentKind.RequestAwacsQuiet:
                    SetAwacsTrafficMode(AwacsTrafficMode.Quiet, now, callsign);
                    break;
                case VoiceIntentKind.RequestAwacsResume:
                    SetAwacsTrafficMode(AwacsTrafficMode.Normal, now, callsign);
                    break;
                case VoiceIntentKind.SetMissionRole:
                    RespondMissionRoleCheckIn(snapshot, intent.MissionRole, now, callsign);
                    break;
                case VoiceIntentKind.CheckIn:
                    if (intent.Station == VoiceStation.Tower)
                        QueueVoiceResponse(RadioRole.Tower, RadioEventType.VoiceCommandResponse, "say_again_tower", VoiceSlots(callsign), now);
                    else
                        RespondAwacsCheckIn(snapshot, now, callsign);
                    break;
                case VoiceIntentKind.ReportAirborne:
                    if(intent.Station==VoiceStation.Tower){
                        if(!snapshot.Player.Grounded)QueueVoiceResponse(RadioRole.Tower,RadioEventType.VoiceCommandResponse,"tower_proc_handoff",VoiceSlots(callsign),now);
                        else _log.LogInfo("Airborne report received while aircraft remains on the ground; no departure state changed.");
                    }else RespondAwacsCheckIn(snapshot,now,callsign);
                    break;
                case VoiceIntentKind.RadioCheck:
                    if (intent.Station == VoiceStation.Tower)
                        QueueVoiceResponse(RadioRole.Tower, RadioEventType.VoiceCommandResponse, "radio_check_tower", VoiceSlots(callsign), now);
                    else
                        QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "radio_check_awacs", VoiceSlots(callsign), now);
                    break;
                case VoiceIntentKind.RequestRepeatLast:
                    RespondRepeatLast(intent.Station, now, callsign);
                    break;
                default:
                    if (_config.RecordedRadioEnabled.Value && _config.VoicePoolEnabled.Value && intent.Station != VoiceStation.Tower &&
                        RecordedRadioPolicy.IsCourtesy(text) &&
                        RecordedRadioLibrary.Current.TryPick("overlord","thanks",VoiceSlots(callsign),out RecordedRadioLine courtesy))
                    {
                        QueueText(RadioRole.Awacs,RadioEventType.VoiceCommandResponse,courtesy.Text,now,VoiceResponsePriority,4f,0f,false,
                            bypassStartupHold:true,recordedVoice:RadioChatter.Audio.VoicePoolPolicy.Prefix+courtesy.Voice);
                        break;
                    }
                    if (intent.Station == VoiceStation.Tower)
                        QueueVoiceResponse(RadioRole.Tower, RadioEventType.VoiceCommandResponse, "say_again_tower", VoiceSlots(callsign), now);
                    else
                        QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "say_again_awacs", VoiceSlots(callsign), now);
                    break;
            }
        }

        private void RespondRepeatLast(VoiceStation requestedStation, float now, string callsign)
        {
            VoiceStation station = requestedStation == VoiceStation.Tower
                ? VoiceStation.Tower
                : VoiceStation.Awacs;
            RadioRole role = station == VoiceStation.Tower ? RadioRole.Tower : RadioRole.Awacs;

            string controller = station == VoiceStation.Tower ? RadioNetPanel.TowerStation : _config.AwacsCallsign.Value;
            if (_stationTransmissionHistory.CanResolveFollowup(station, controller, now, now) &&
                _stationTransmissionHistory.TryGet(station, out string previousText))
            {
                QueueText(role, RadioEventType.VoiceCommandResponse, previousText,
                    now, VoiceResponsePriority, 4f, 0f, false,
                    duplicateWindowSeconds: 0f,
                    bypassStartupHold: true);
                _log.LogInfo($"{station} repeating last transmission for {callsign}: {previousText}");
                return;
            }

            QueueVoiceResponse(role, RadioEventType.VoiceCommandResponse,
                station == VoiceStation.Tower ? "tower_nothing_to_repeat" : "awacs_nothing_to_repeat",
                VoiceSlots(callsign), now);
        }

        private void RespondMissionRoleCheckIn(
            Snapshot snapshot,
            FlightMissionRole role,
            float now,
            string callsign)
        {
            if(_naval!=null&&_naval.ActiveTask){((INavalCalloutSink)this).NavalUnable();return;}
            _groundSupport.CancelCounterBattery(now,false);
            bool groundWasSuppressed = SuppressGroundSupportHails();
            _flightMissionRole = role;
            _checkedInThisSortie = true;
            _awaitingAwacsCheckIn = false;
            _checkInReminderDue = float.PositiveInfinity;
            _output.ClearAwacsCheckInPrompt();

            if (SuppressGroundSupportHails())
            {
                _groundSupport.StopHails();
            }
            else if (groundWasSuppressed)
            {
                _groundSupport.ReleasePendingHails(now);
            }

            if (SuppressAutomaticAirContacts())
            {
                _startupGate.RemoveHeldAwacs(item => item.Type == RadioEventType.NewContact);
                CancelTransmissions(RadioEventType.NewContact);
            }

            _resupplyTask.Clear();
            _operations.ClearTask();
            ClearMissionCas();
            if (_missionTask.TryAssign(snapshot, role, callsign, _config.AwacsCallsign.Value, out string taskReply, _mapTaskTarget, _mapTaskTargets))
            {
                TacticalTaskVisual.Set(true, _missionTask.Position, _missionTask.Label, 1000);
                if(!BeginMissionCas(snapshot))QueueText(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, taskReply, now, VoiceResponsePriority, 8f, 0f, false,duplicateWindowSeconds:0,bypassStartupHold:true);
            }
            else
            {
                TacticalTaskVisual.Clear();
                if(role==FlightMissionRole.None)QueueVoiceResponse(RadioRole.Awacs,RadioEventType.VoiceCommandResponse,"awacs_mission_general",CheckInSlots(snapshot,callsign),now);
                else {
                    QueueVoiceResponse(RadioRole.Awacs,RadioEventType.VoiceCommandResponse,role==FlightMissionRole.Sead?"awacs_mission_sead_clean":"awacs_no_target",VoiceSlots(callsign),now);
                    _output.ShowSubtitle(RadioRole.Awacs,_missionTask.FailureReason,8f);
                }
            }

            _log.LogInfo($"Flight mission role set to {role}; ground hails suppressed={SuppressGroundSupportHails()}, new-contact calls suppressed={SuppressAutomaticAirContacts()}.");
        }

        private void ResetMissionRoleToGeneral(string reason, float now, bool releaseGroundHails)
        {
            _resupplyTask.Clear();
            _operations.ClearTask();
            _missionTask.Clear(); ClearMissionCas(); TacticalTaskVisual.Clear();
            if (_flightMissionRole == FlightMissionRole.None)
                return;

            bool groundWasSuppressed = SuppressGroundSupportHails();
            FlightMissionRole previous = _flightMissionRole;
            _flightMissionRole = FlightMissionRole.None;

            if (releaseGroundHails && groundWasSuppressed)
                _groundSupport.ReleasePendingHails(now);

            _log.LogInfo($"Flight mission role reset from {previous} to General: {reason}.");
        }

        private bool SuppressGroundSupportHails()
        {
            return FlightMissionRolePolicy.SuppressGroundSupportHails(_flightMissionRole) ||
                   _awacsTrafficMode == AwacsTrafficMode.Winchester;
        }

        private bool SuppressAutomaticAirContacts()
        {
            return FlightMissionRolePolicy.SuppressAutomaticAirContacts(_flightMissionRole);
        }

        private static string MissionRoleSpeech(FlightMissionRole role)
        {
            switch (role)
            {
                case FlightMissionRole.Cap: return "combat air patrol";
                case FlightMissionRole.Cas: return "close air support";
                case FlightMissionRole.Strike: return "strike";
                case FlightMissionRole.MaritimeStrike: return "maritime strike, anti-surface warfare";
                case FlightMissionRole.SearchAndDestroy: return "search and destroy";
                default: return "general mission";
            }
        }

        private static bool TryNearestRadarEmitter(Snapshot snapshot, out RadarEmitterInfo nearest)
        {
            nearest = default;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < snapshot.RadarEmitters.Count; i++)
            {
                RadarEmitterInfo candidate = snapshot.RadarEmitters[i];
                float distance = GPos.Distance2D(snapshot.Player.Position, candidate.Position);
                if (distance >= bestDistance)
                    continue;

                bestDistance = distance;
                nearest = candidate;
            }

            return !float.IsPositiveInfinity(bestDistance);
        }

        private void SetAwacsTrafficMode(AwacsTrafficMode mode, float now, string callsign)
        {
            _awacsTrafficMode = mode;
            if (SuppressGroundSupportHails())
                _groundSupport.StopHails();
            else
                ReleasePendingGroundSupportHails(now);

            string phraseKey = mode == AwacsTrafficMode.Winchester
                ? "awacs_winchester"
                : mode == AwacsTrafficMode.Quiet
                    ? "awacs_radio_quiet"
                    : "awacs_radio_resumed";
            QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse,
                phraseKey, VoiceSlots(callsign), now);
            _log.LogInfo($"AWACS traffic mode set to {mode} by player voice command.");
        }

        private IDictionary<string,string> CheckInSlots(Snapshot snapshot,string callsign)
        {
            var slots=VoiceSlots(callsign);
            slots["recorded_phase"]=!snapshot.Player.Valid||snapshot.Player.Destroyed||snapshot.Player.Ejected?"limited":snapshot.Player.Grounded?"ground":_resupplyTask.Active||_groundSupport.HasActiveTask||_missionTask.Active||(_naval!=null&&_naval.ActiveTask)?"tasked":_awacsTrafficMode==AwacsTrafficMode.Winchester?"limited":"airborne";
            return slots;
        }

        private void RespondAwacsCheckIn(Snapshot snapshot, float now, string callsign)
        {
            if (_flightMissionRole != FlightMissionRole.None && !_missionTask.Active && !_groundSupport.HasActiveTask && (_naval==null||!_naval.ActiveTask))
            {
                RespondMissionRoleCheckIn(snapshot, _flightMissionRole, now, callsign);
                return;
            }

            _checkedInThisSortie = true;
            _awaitingAwacsCheckIn = false;
            _checkInReminderDue = float.PositiveInfinity;
            _output.ClearAwacsCheckInPrompt();
            QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse,
                "awacs_check_in", CheckInSlots(snapshot,callsign), now);
            _log.LogInfo($"AWACS check-in complete for {callsign}.");
        }

        private void ClearTowerReadbackPrompts()
        {
            _output.ClearReadbackPrompt(TowerReadbackKind.Takeoff);
            _output.ClearReadbackPrompt(TowerReadbackKind.Landing);
            _output.ClearReadbackPrompt(TowerReadbackKind.Handoff);
        }

        private void PromptForMissingTowerReadbacks(float now)
        {
            if (!SpokenTowerReadbacksEnabled())
                return;

            bool towerBusy = HasQueuedTransmission(RadioRole.Tower) ||
                             _output.HasAudioWork(RadioRole.Tower);
            _readbacks.PromptForMissing(now, towerBusy);
        }

        private void UpdateAwacsCheckInPrompt()
        {
            if(MultiplayerRadio.Active&&!PlayerRadioIdentity.Delivered||_localClearance.Needs(_sharedSnapshot)&&_sharedSnapshot.Player.Valid&&_sharedSnapshot.Player.Grounded){
                var world=_sharedSnapshot;
                if(world!=null&&world.Player.Valid&&TryGetHomeBase(world,out var home,out var distance)&&distance<35000&&_output is IClearancePromptOutput prompt)prompt.ShowClearancePrompt(TowerRadioNames.Spoken(PlayerClearanceRequest.Station(home)),world.Player.Grounded&&(home.IsCarrier||LocalDepartureController(world,out _)));
                else _output.ClearAwacsCheckInPrompt();
                return;
            }
            bool reminderDue = (_sharedSnapshot?.Time ?? _pilotNow) >= _checkInReminderDue;
            if (reminderDue && !_checkedInThisSortie && _sharedSnapshot != null && _sharedSnapshot.Player.Valid && !_sharedSnapshot.Player.Grounded)
                _awaitingAwacsCheckIn = true;
            if (!_awaitingAwacsCheckIn)
            {
                _output.ClearAwacsCheckInPrompt();
                return;
            }

            // Normally let Tower's handoff/readback finish first. After a confirmed
            // takeoff, unrelated Tower traffic cannot hide this visual reminder past its deadline.
            if (!reminderDue && (HasQueuedTransmission(RadioEventType.TowerAirborne) ||
                _output.HasAudioWork(RadioRole.Tower) ||
                _output.HasAudioWork(RadioRole.PlayerTower) ||
                _readbacks.Has(TowerReadbackKind.Handoff)))
            {
                return;
            }

            _output.ShowAwacsCheckInPrompt(_config.AwacsCallsign.Value, _config.EffectivePlayerCallsign);
        }

        private Dictionary<string, string> VoiceSlots(string callsign)
        {
            Dictionary<string, string> slots = CommonSlots();
            slots["callsign"] = callsign;
            return slots;
        }

        private void RespondTakeoff(Snapshot snapshot, float now, string callsign)
        {
            if(RespondRemoteDeparture(snapshot,callsign))return;
            if(UseProceduralTower(snapshot)){RespondProcedure(snapshot,callsign,false);return;}
            if (TryGetHomeBase(snapshot, out AirbaseInfo home, out float distanceM) &&
                IsNearAirbase(home, distanceM) && snapshot.Player.Grounded)
            {
                // A voice-granted clearance drives the same state as the automatic one, so the
                // startup gate and the auto tower sequence stay consistent.
                _takeoffClearanceAnnounced = true;
                _startupGate.NoteTakeoffClearanceQueued(now);

                Dictionary<string, string> slots = TowerSlots(home);
                slots["callsign"] = callsign;
                QueueVoiceResponse(RadioRole.Tower, RadioEventType.TowerTakeoff,
                    CarrierCommsPolicy.TakeoffPhraseKey(home.IsCarrier), slots, now);
            }
            else
            {
                QueueVoiceResponse(RadioRole.Tower, RadioEventType.VoiceCommandResponse, "tower_unable", VoiceSlots(callsign), now);
            }
        }

        private void RespondApproach(Snapshot snapshot, float now, string callsign)
        {
            if(UseProceduralTower(snapshot)){RespondProcedure(snapshot,callsign,true);return;}
            if(!snapshot.Player.Grounded&&TryGetHomeBase(snapshot,out AirbaseInfo home,out float distanceM))
            {
                _approachAnnounced=true;
                if(QueueVoiceResponse(RadioRole.Tower,RadioEventType.TowerApproach,
                    CarrierCommsPolicy.ApproachPhraseKey(home.IsCarrier),VoiceSlots(callsign),now)&&!home.IsCarrier)
                    _towerReplyContext.Expect(snapshot.Player.AircraftInstanceId,now,callsign);
            }
            else QueueVoiceResponse(RadioRole.Tower,RadioEventType.VoiceCommandResponse,"tower_unable",VoiceSlots(callsign),now);
        }

        private void RespondLanding(Snapshot snapshot, float now, string callsign)
        {
            if(UseProceduralTower(snapshot)){RespondProcedure(snapshot,callsign,true,true);return;}
            _towerReplyContext.Clear();
            _towerAcknowledgement.Clear();
            if (!snapshot.Player.Grounded && TryGetHomeBase(snapshot, out AirbaseInfo home, out float distanceM))
            {
                if (distanceM < ApproachResetDistanceM)
                {
                    _finalAnnounced = true;
                    _approachAnnounced = true;
                    Dictionary<string, string> slots = TowerSlots(home);
                    slots["callsign"] = callsign;
                    QueueVoiceResponse(RadioRole.Tower, RadioEventType.TowerFinal,
                        CarrierCommsPolicy.FinalPhraseKey(home.IsCarrier), slots, now);
                }
                else
                {
                    Dictionary<string, string> slots = VoiceSlots(callsign);
                    slots["range"] = RadioText.FormatRange(distanceM, snapshot.Units);
                    QueueVoiceResponse(RadioRole.Tower, RadioEventType.VoiceCommandResponse,
                        CarrierCommsPolicy.ContinueInboundPhraseKey(home.IsCarrier), slots, now);
                }
            }
            else
            {
                QueueVoiceResponse(RadioRole.Tower, RadioEventType.VoiceCommandResponse, "tower_unable", VoiceSlots(callsign), now);
            }
        }

        private void RespondPicture(Snapshot snapshot, float now, string callsign)
        {
            if (TryNearestContact(snapshot, 0, out ContactInfo contact))
                QueueContact(snapshot, contact, RadioEventType.RequestedPicture, "awacs_picture", VoiceResponsePriority, 5f, 0f, force: true, callsignOverride: callsign);
            else
                QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "awacs_picture_clean", VoiceSlots(callsign), now);
        }

        private void RespondVector(Snapshot snapshot, float now, string callsign)
        {
            if(_groundSupport.CounterBatteryActive&&_groundSupport.TryCasBrief(snapshot))return;
            if(_config.CasBriefings.Value&&_missionTask.Active){if(!_missionCas.HasSession)BeginMissionCas(snapshot);else QueueMissionCas(snapshot,true);return;}
            if (_missionTask.Active) { QueueText(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, _missionTask.Vector(snapshot, callsign, _config.AwacsCallsign.Value), now, VoiceResponsePriority, 7f, 0f, false); return; }
            if (snapshot.HasSelectedTarget)
                QueueContact(snapshot, snapshot.SelectedTarget, RadioEventType.VectorToTarget, "awacs_vector", VoiceResponsePriority, 5f, 0f, force: true, callsignOverride: callsign);
            else if (TryNearestContact(snapshot, 0, out ContactInfo contact))
                QueueContact(snapshot, contact, RadioEventType.VectorToTarget, "awacs_vector", VoiceResponsePriority, 5f, 0f, force: true, callsignOverride: callsign);
            else
                QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "awacs_no_target", VoiceSlots(callsign), now);
        }

        private void RespondVectorObjective(Snapshot snapshot, float now, string callsign, string query)
        {
            List<ObjectiveInfo> objectives = snapshot.Objectives;
            if (objectives.Count == 0)
            {
                QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "awacs_no_objective", VoiceSlots(callsign), now);
                return;
            }

            int bestIndex = -1;
            if (!string.IsNullOrEmpty(query))
            {
                // Loose match against every objective name; best word-overlap wins, closest
                // breaks ties. A reference that matches nothing gets a corrective reply
                // rather than a silent fallback to the wrong objective.
                int bestScore = 0;
                for (int i = 0; i < objectives.Count; i++)
                {
                    int score;
                    if (!VoiceIntentParser.LooseNameMatch(query, objectives[i].Name, out score))
                        continue;

                    if (bestIndex < 0 || score > bestScore ||
                        (score == bestScore && objectives[i].DistanceM < objectives[bestIndex].DistanceM))
                    {
                        bestScore = score;
                        bestIndex = i;
                    }
                }

                if (bestIndex < 0)
                {
                    QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "awacs_objective_unknown", VoiceSlots(callsign), now);
                    return;
                }
            }
            else
            {
                for (int i = 0; i < objectives.Count; i++)
                {
                    if (!objectives[i].HasPosition)
                        continue;

                    if (bestIndex < 0 || objectives[i].DistanceM < objectives[bestIndex].DistanceM)
                        bestIndex = i;
                }

                if (bestIndex < 0)
                {
                    QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "awacs_unable", VoiceSlots(callsign), now);
                    return;
                }
            }

            ObjectiveInfo objective = objectives[bestIndex];
            if (!objective.HasPosition)
            {
                QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "awacs_unable", VoiceSlots(callsign), now);
                return;
            }

            Dictionary<string, string> slots = VoiceSlots(callsign);
            slots["objective"] = objective.Name;
            slots["bearing"] = NumberSpeech.Bearing(GPos.Bearing(snapshot.Player.Position, objective.Position));
            slots["range"] = RadioText.FormatRange(GPos.Distance2D(snapshot.Player.Position, objective.Position), snapshot.Units);
            QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "awacs_vector_objective", slots, now);
        }

        private void RespondObjectiveList(Snapshot snapshot, float now, string callsign)
        {
            if (snapshot.Objectives.Count == 0)
            {
                QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "awacs_no_objective", VoiceSlots(callsign), now);
                return;
            }

            const int maxListed = 5;
            List<ObjectiveInfo> sorted = new List<ObjectiveInfo>(snapshot.Objectives);
            sorted.Sort((a, b) => a.DistanceM.CompareTo(b.DistanceM));

            int listed = sorted.Count < maxListed ? sorted.Count : maxListed;
            StringBuilder builder = new StringBuilder(96);
            for (int i = 0; i < listed; i++)
            {
                if (i > 0)
                    builder.Append("; ");

                builder.Append(sorted[i].Name);
                if (sorted[i].HasPosition)
                {
                    builder.Append(", bearing ").Append(NumberSpeech.Bearing(GPos.Bearing(snapshot.Player.Position, sorted[i].Position)));
                    builder.Append(", ").Append(RadioText.FormatRange(GPos.Distance2D(snapshot.Player.Position, sorted[i].Position), snapshot.Units));
                }
            }

            if (sorted.Count > listed)
                builder.Append("; and ").Append(sorted.Count - listed).Append(" more");

            Dictionary<string, string> slots = VoiceSlots(callsign);
            slots["objectives"] = builder.ToString();
            QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "awacs_objective_list", slots, now);
        }

        private void RespondVectorHome(Snapshot snapshot, float now, string callsign)
        {
            _experienceSnapshot=snapshot;
            if (PlayerRecoveryPolicy.Nearest(snapshot,out var recordedHome) &&
                PlayerRecoveryPolicy.RegisterVector(snapshot,recordedHome,callsign,false,false,out var recordedVector,false) &&
                QueueExperienceText(recordedVector,snapshot,VoiceResponsePriority,recordedHome.InstanceId)) return;
            if (TryGetHomeBase(snapshot, out AirbaseInfo home, out float distanceM))
            {
                QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "awacs_vector_home", Slots(
                    "callsign", callsign,
                    "awacs", _config.AwacsCallsign.Value,
                    "bearing", NumberSpeech.Bearing(GPos.Bearing(snapshot.Player.Position, home.Position)),
                    "range", RadioText.FormatRange(distanceM, snapshot.Units)), now);
            }
            else
            {
                QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, "awacs_unable", VoiceSlots(callsign), now);
            }
        }

        private bool QueueVoiceResponse(RadioRole role, RadioEventType type, string phraseKey, IDictionary<string, string> slots, float now)
        {
            string text=_phrases.Render(phraseKey,slots);
            string recordedVoice=PrepareRecorded(role,type,phraseKey,slots,0,ref text);
            return QueueText(role, type, text, now, VoiceResponsePriority, 4f, 0f, false,
                duplicateWindowSeconds: VoiceResponseDuplicateWindowSeconds, bypassStartupHold: true,recordedVoice:recordedVoice);
        }

        private bool QueueRecordedController(string key,string fallback,float now)
        {
            var slots=VoiceSlots(_config.EffectivePlayerCallsign);slots["recorded_delivery"]="composed";
            if(RecordedRadioLibrary.Current.TryPick("overlord",key,slots,out RecordedRadioLine line)||
                RecordedRadioLibrary.Current.TryPick("overlord",fallback,slots,out line))
                return QueueText(RadioRole.Awacs,RadioEventType.VoiceCommandResponse,line.Text,now,VoiceResponsePriority,5f,0f,false,
                    bypassStartupHold:true,recordedVoice:RadioChatter.Audio.VoicePoolPolicy.Prefix+RecordedRadioLibrary.Current.BindSelected(line));
            return QueueVoiceResponse(RadioRole.Awacs,RadioEventType.VoiceCommandResponse,"say_again_awacs",slots,now);
        }

        private void QueueContact(
            Snapshot snapshot,
            ContactInfo contact,
            RadioEventType type,
            string phraseKey,
            int priority,
            float duration,
            float cooldown,
            bool force = false,
            string callsignOverride = null)
        {
            float bearing = GPos.Bearing(snapshot.Player.Position, contact.Position);
            float rangeM = GPos.Distance2D(snapshot.Player.Position, contact.Position);
            float contactToPlayer = GPos.Bearing(contact.Position, snapshot.Player.Position);
            float aspectDiff = AbsDelta(contact.HeadingDeg, contactToPlayer);
            ContactAspect aspectCategory = aspectDiff < 45f ? ContactAspect.Hot : aspectDiff > 135f ? ContactAspect.Cold : ContactAspect.Flanking;

            if (!force && !ShouldConveyContactInfo(contact.Id, snapshot.Time, rangeM, aspectCategory))
                return;

            string aspect = aspectCategory == ContactAspect.Hot ? "hot" : aspectCategory == ContactAspect.Cold ? "cold" : "flanking";
            string bearingClause = rangeM < CloseTargetBearingOmitMeters ? string.Empty : ", bearing " + NumberSpeech.Bearing(bearing);
            string altitudeClause = contact.IsAircraft ? ", " + RadioText.FormatAltitude(contact.AltitudeMslM, snapshot.Units) : string.Empty;

            string recordedText=null;
            bool recordedContact=_config.RecordedCasBriefings.Value&&(phraseKey=="awacs_picture"||phraseKey=="awacs_vector")&&RecordedControllerReports.Contact(snapshot,contact,phraseKey=="awacs_vector",callsignOverride??_config.EffectivePlayerCallsign,_config.AwacsCallsign.Value,out recordedText);
            bool queued;
            if(recordedContact)
                queued=QueueText(RadioRole.Awacs,type,recordedText,snapshot.Time,priority,duration,cooldown,false,duplicateWindowSeconds:force?VoiceResponseDuplicateWindowSeconds:DuplicateWindowSeconds,subjectId:contact.Id,bypassStartupHold:force);
            else queued = Queue(RadioRole.Awacs, type, phraseKey, Slots(
                "callsign", callsignOverride ?? _config.EffectivePlayerCallsign,
                "awacs", _config.AwacsCallsign.Value,
                "bearing", NumberSpeech.Bearing(bearing),
                "bearing_clause", bearingClause,
                "range", RadioText.FormatRange(rangeM, snapshot.Units),
                "altitude", RadioText.FormatAltitude(contact.AltitudeMslM, snapshot.Units),
                "altitude_clause", altitudeClause,
                "aspect", aspect,
                "type", RadioText.SpokenUnitName(contact.DisplayName)), snapshot.Time, priority, duration, cooldown, false,
                subjectId: contact.Id,
                duplicateWindowSecondsOverride: force ? VoiceResponseDuplicateWindowSeconds : (float?)null,
                bypassStartupHold: force);

            if (queued && contact.Id != 0)
            {
                _contactInfoLog[contact.Id] = new ContactInfoRecord
                {
                    CalledAt = snapshot.Time,
                    RangeM = rangeM,
                    Aspect = aspectCategory
                };
            }
        }

        /// <summary>All AWACS informational calls about one contact (new contact, picture, vector)
        /// share a cooldown so they do not repeat the same facts back to back. Early repeats are
        /// allowed only when the situation changed: the contact turned hot, or its range moved by
        /// about a quarter.</summary>
        private bool ShouldConveyContactInfo(uint contactId, float now, float rangeM, ContactAspect aspect)
        {
            if (contactId == 0)
                return true;

            ContactInfoRecord last;
            if (!_contactInfoLog.TryGetValue(contactId, out last))
                return true;

            if (now - last.CalledAt >= _config.ContactInfoCooldownSeconds.Value)
                return true;

            if (aspect == ContactAspect.Hot && last.Aspect != ContactAspect.Hot)
                return true;

            return Mathf.Abs(rangeM - last.RangeM) >= Mathf.Max(2000f, last.RangeM * 0.25f);
        }

        /// <summary>Drops queued calls of one type and stops its playing/pending audio —
        /// the standard way to retire a whole call type at once.</summary>
        private void CancelTransmissions(RadioEventType type)
        {
            _queue.RemoveAll(item => item.Type == type);
            _output.StopTransmissions(type);
        }

        private void CancelVectorCalls()
        {
            CancelTransmissions(RadioEventType.VectorToTarget);
        }

        private static bool IsContactInfoCall(RadioEventType type)
        {
            return type == RadioEventType.NewContact ||
                   type == RadioEventType.PictureUpdate ||
                   type == RadioEventType.RequestedPicture ||
                   type == RadioEventType.VectorToTarget;
        }

        private bool IsKnownDestroyed(uint subjectId)
        {
            return subjectId != 0 &&
                   (_announcedDestroyedUnits.Contains(subjectId) || _announcedPlayerKills.Contains(subjectId));
        }

        private void RemoveQueuedContactCalls(uint subjectId)
        {
            if (subjectId == 0)
                return;

            for (int i = _queue.Count - 1; i >= 0; i--)
            {
                if (IsContactInfoCall(_queue[i].Type) && _queue[i].SubjectId == subjectId)
                    _queue.RemoveAt(i);
            }
        }

        private bool Queue(
            RadioRole role,
            RadioEventType type,
            string phraseKey,
            IDictionary<string, string> slots,
            float now,
            int priority,
            float displaySeconds,
            float cooldownSeconds,
            bool urgent,
            uint subjectId = 0,
            float? duplicateWindowSecondsOverride = null,
            bool bypassStartupHold = false)
        {
            string text=_phrases.Render(phraseKey,slots);
            string recordedVoice=PrepareRecorded(role,type,phraseKey,slots,subjectId,ref text);
            if(role==RadioRole.Game&&type==RadioEventType.GroundSupportHail&&!_groundSupport.AllowsHail(subjectId,text,now)){
                _groundSupport.SuppressRepeatedHail(subjectId,now);return false;}
            bool queued=QueueText(role, type, text, now, priority, displaySeconds, cooldownSeconds, urgent,
                duplicateWindowSeconds: duplicateWindowSecondsOverride ?? DuplicateWindowSeconds,
                subjectId: subjectId,
                bypassStartupHold: bypassStartupHold,recordedVoice:recordedVoice);
            if(queued){_groundSupport.PlanStatusSpeech(subjectId,type,text);_groundSupport.PlanDeathSpeech(subjectId,type,text,recordedVoice);_groundSupport.PlanCounterBatterySpeech(subjectId,type,text);PlanTacticalRoutineSpeech(subjectId,type,text);}
            return queued;
        }

        private string PrepareRecorded(RadioRole role,RadioEventType type,string phrase,IDictionary<string,string> slots,uint subjectId,ref string text)
        {
            if(!_config.RecordedRadioEnabled.Value || !_config.VoicePoolEnabled.Value) return null;
            if(phrase.StartsWith("broken_arrow_",System.StringComparison.Ordinal)){
                if(slots!=null&&slots.TryGetValue("broken_arrow_voice",out string pinned)&&slots.TryGetValue("broken_arrow_text",out string spoken)&&RecordedRadioLibrary.Current.IsPrepared(pinned,spoken)){text=spoken;return RadioChatter.Audio.VoicePoolPolicy.Prefix+pinned;}
                text=null;return null;
            }
            bool pilotTraffic=role==RadioRole.Game&&(type==RadioEventType.BattlefieldChatter||type==RadioEventType.FriendlyWeaponCall||type==RadioEventType.FriendlyDefensiveCall);
            if(pilotTraffic&&!PilotEventMemory.ChatterAllowed(subjectId)){text=null;return null;}
            if(pilotTraffic){slots=slots==null?new Dictionary<string,string>():new Dictionary<string,string>(slots);if(!slots.ContainsKey("recorded_delivery"))slots["recorded_delivery"]=type==RadioEventType.FriendlyDefensiveCall?"urgent":"composed";}
            if(role==RadioRole.Tower){slots=slots==null?new Dictionary<string,string>():new Dictionary<string,string>(slots);slots["tower_station"]=RadioChatter.Audio.ProductionCast.Current.TowerStation??"";}
            if(role==RadioRole.Awacs&&phrase=="awacs_support_handoff"){slots=slots==null?new Dictionary<string,string>():new Dictionary<string,string>(slots);slots["recorded_delivery"]="composed";}
            string key=RecordedRadioPolicy.Key(phrase,slots);
            if(key==null){if(pilotTraffic)text=null;return null;}
            string speakerText=text;
            if(role==RadioRole.Game && slots!=null && slots.TryGetValue("ground_callsign",out string ground)) speakerText=ground;
            string voice=pilotTraffic&&slots!=null&&slots.TryGetValue("type",out string capturedPilot)
                ?RadioChatter.Audio.ProductionCast.Current.CapturedPilotVoice(capturedPilot)
                :RadioChatter.Audio.ProductionCast.Current.SelectRecorded(role,type,speakerText,subjectId)
                ??RadioChatter.Audio.VoicePoolPolicy.Select(role,type,speakerText,subjectId);
            if(voice==null || !voice.StartsWith(RadioChatter.Audio.VoicePoolPolicy.Prefix)){if(pilotTraffic){_log.LogInfo("Pilot chatter has no recorded cast; suppressed generic substitution: "+speakerText);text=null;}return null;}
            string profile=voice.Substring(RadioChatter.Audio.VoicePoolPolicy.Prefix.Length);
            bool hail=role==RadioRole.Game&&type==RadioEventType.GroundSupportHail;
            bool safeStanddown=role==RadioRole.Awacs&&(phrase=="awacs_ground_support_inactive"||phrase=="awacs_ground_support_contact_lost"||phrase=="awacs_ground_support_standdown");
            RecordedRadioLine selected=null;bool picked=phrase=="awacs_support_handoff"&&RecordedRadioLibrary.Current.TryPickOriginalHandoff(profile,slots,out selected);
            if(!picked)picked=RecordedRadioLibrary.Current.TryPickFresh(profile,key,slots,hail?(System.Predicate<RecordedRadioLine>)(line=>_groundSupport.AllowsHail(subjectId,line.Text,_pilotNow,voice)):null,out selected);
            if(!picked&&safeStanddown){var genericSlots=slots==null?new Dictionary<string,string>():new Dictionary<string,string>(slots);genericSlots["recorded_delivery"]="composed";picked=RecordedRadioLibrary.Current.TryPick(profile,phrase+"_generic",genericSlots,out selected);}
            if(!picked){
                if(safeStanddown){_log.LogInfo("Recorded Overwatch stand-down unavailable; held live-voice fallback: "+phrase);text=null;return null;}
                if(pilotTraffic){_log.LogInfo("Pilot chatter recording unavailable; suppressed generic substitution: "+profile+"/"+key);text=null;}
                if(hail&&RecordedRadioLibrary.Current.HasMatching(profile,key,slots)){_groundSupport.SuppressRepeatedHail(subjectId,_pilotNow);text=null;}
                return null;}
            // A generic bank take must not erase an aircraft's map/radio identity.
            if(pilotTraffic && slots!=null && slots.TryGetValue("type",out string aircraftName) &&
                !VoiceIntentParser.ContainsSpokenCallsign(selected.Text,aircraftName) &&
                selected.Text.IndexOf(aircraftName,System.StringComparison.OrdinalIgnoreCase)<0){text=null;return null;}
            text=selected.Text;
            if(role==RadioRole.Game)_groundSupport.PlanRecordedSpeech(subjectId,type,selected);
            if(role==RadioRole.Game&&(type==RadioEventType.BattlefieldChatter||type==RadioEventType.FriendlyWeaponCall)&&slots!=null&&slots.TryGetValue("type",out string pilotIdentity)&&RadioChatter.Audio.ProductionCast.Current.CapturedPilotVoice(pilotIdentity)!=null)PlanPilotChatter(subjectId,text);
            _log.LogInfo("Recorded reply: " + profile + "/" + key);
            // Preserve the exact selected delivery even when two takes share words.
            return RadioChatter.Audio.VoicePoolPolicy.Prefix+RecordedRadioLibrary.Current.BindSelected(selected);
        }

        private bool QueueText(
            RadioRole role,
            RadioEventType type,
            string text,
            float now,
            int priority,
            float displaySeconds,
            float cooldownSeconds,
            bool urgent,
            float duplicateWindowSeconds = DuplicateWindowSeconds,
            float availableAt = float.NegativeInfinity,
            uint subjectId = 0,
            bool bypassStartupHold = false,
            string recordedVoice = null)
        {
            if(!RadioRoles.AllowsPlayerSpeech(_config,role,type))return false;
            if(role==RadioRole.Tower && !TowerIncidentPlayback.IsIncident(type) && LocalTowerOffline())return false;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            bool reducedRoutine=!urgent&&IsReducedRoutineCandidate(role,type,priority);
            RadioNet congestionNet=RadioNetPolicy.For(role,type);
            if(!_radioCongestion.CanQueue(_config.ReducedRadioCongestion.Value,reducedRoutine,congestionNet,now)){
                if(_easter.Scene==1&&_easter.Step==0&&(type==RadioEventType.EasterEggChatter||type==RadioEventType.EasterEggControl))_easter.NextTurn=System.Math.Max(_easter.NextTurn,_radioCongestion.NextAllowed(congestionNet));
                return false;
            }

            if (!urgent && _queue.IsOnCooldown(type, now, cooldownSeconds))
                return false;

            if (_queue.IsDuplicate(text, now, duplicateWindowSeconds))
                return false;

            // Real controller, player, threat, and mission traffic always wins. Purging here also
            // invalidates an in-flight ambient TTS request before it can become a playable clip.
            if (type != RadioEventType.BattlefieldChatter && priority > BattlefieldChatterPriority && (!_config.RadioNetsEnabled.Value||!_config.IndependentRadioNets.Value||RadioNetPolicy.For(role,type)==RadioNet.Air))
                CancelTransmissions(RadioEventType.BattlefieldChatter);
            if(type!=RadioEventType.GroundRoutineChatter&&priority>BattlefieldChatterPriority&&(!_config.RadioNetsEnabled.Value||!_config.IndependentRadioNets.Value||RadioNetPolicy.For(role,type)==RadioNet.Tactical))CancelTransmissions(RadioEventType.GroundRoutineChatter);

            _queue.MarkQueued(text, type, now);

            if (urgent)
            {
                _queue.RemoveAll(item => item.Priority < priority&&(!_config.RadioNetsEnabled.Value||!_config.IndependentRadioNets.Value||RadioNetPolicy.For(item.Role,item.Type)==RadioNetPolicy.For(role,type)));
            }

            float effectiveDisplaySeconds = CalculateDisplaySeconds(text, displaySeconds);
            float effectiveAvailableAt = Mathf.Max(now, availableAt);
            PendingTransmission transmission = new PendingTransmission
            {
                Role = role,
                Type = type,
                Text = text,
                Priority = priority,
                CreatedAt = now,
                AvailableAt = effectiveAvailableAt,
                ExpiresAt = effectiveAvailableAt + Mathf.Max(effectiveDisplaySeconds + 10f, 15f),
                DisplaySeconds = effectiveDisplaySeconds,
                SubjectId = subjectId,
                BypassStartupHold = bypassStartupHold,
                RecordedVoice = recordedVoice,
                ReducedRoutine = reducedRoutine,
                Channel = RadioNetPolicy.For(role,type)
            };

            if (role == RadioRole.Awacs && !bypassStartupHold && _startupGate.ShouldHoldAwacs(now, urgent))
            {
                _startupGate.HoldAwacs(transmission);
                _radioCongestion.Queued(_config.ReducedRadioCongestion.Value,reducedRoutine,congestionNet,now);
                return true;
            }

            _queue.Add(transmission);
            _radioCongestion.Queued(_config.ReducedRadioCongestion.Value,reducedRoutine,congestionNet,now);
            return true;
        }

        private void ProcessQueue(float now)
        {
            if (_queue.Count == 0)
                return;

            int transmitted = 0;
            while (_queue.Count > 0 && transmitted < MaxTransmissionsPerTick)
            {
                PendingTransmission transmission;
                if (!_queue.TrySelectNext(
                        now,
                        // Do not announce a contact that died while the call was waiting its turn.
                        item => (_config.ReducedRadioCongestion.Value&&item.ReducedRoutine&&now-item.CreatedAt>10f)||(IsContactInfoCall(item.Type) && IsKnownDestroyed(item.SubjectId))||StaleProcedureClearance(item.Type)||(item.Role==RadioRole.Tower&&!TowerIncidentPlayback.IsIncident(item.Type)&&LocalTowerOffline()),
                        item => StartupRadioGate.IsAwacsHoldCandidate(item) && _startupGate.ShouldHoldAwacs(now, false),
                        _startupGate.HoldAwacs,
                        out transmission))
                {
                    return;
                }

                _log.LogInfo($"[{transmission.Role}] {transmission.Text}");
                if (_output is IPriorityRadioOutput priorityOutput)
                    priorityOutput.TransmitPriority(transmission.Role,transmission.Type,transmission.Text,transmission.DisplaySeconds,transmission.SubjectId,transmission.RecordedVoice,RadioChatter.Audio.RadioSpeechPriority.ForDispatch(transmission.Type,transmission.Priority));
                else if (transmission.RecordedVoice != null && _output is IRecordedRadioOutput recordedOutput)
                    recordedOutput.TransmitRecorded(transmission.Role,transmission.Type,transmission.Text,transmission.DisplaySeconds,transmission.SubjectId,transmission.RecordedVoice);
                else if (_output is ISpeakerRadioOutput speakerOutput)
                    speakerOutput.TransmitSpeaker(transmission.Role, transmission.Type, transmission.Text, transmission.DisplaySeconds, transmission.SubjectId);
                else
                    _output.Transmit(transmission.Role, transmission.Type, transmission.Text, transmission.DisplaySeconds);
                if (transmission.Role == RadioRole.Tower)
                {
                    _stationTransmissionHistory.Record(VoiceStation.Tower, transmission.Text, now, RadioNetPanel.TowerStation);
                    _towerAcknowledgement.Observe(transmission.Type,transmission.Text,_aircraftInstanceId,_config.EffectivePlayerCallsign,now);
                }
                else if (transmission.Role == RadioRole.Awacs)
                    _stationTransmissionHistory.Record(VoiceStation.Awacs, transmission.Text, now, _config.AwacsCallsign.Value);
                if (transmission.Type == RadioEventType.GroundSupportHail)
                    _groundSupport.StartHailCooldown(now);
                transmitted++;

                // One informational call per contact per burst; queued repeats are now redundant.
                if (IsContactInfoCall(transmission.Type))
                    RemoveQueuedContactCalls(transmission.SubjectId);
            }
        }

        private Dictionary<string, string> CommonSlots()
        {
            return Slots(
                "callsign", _config.EffectivePlayerCallsign,
                "awacs", _config.AwacsCallsign.Value);
        }

        private Dictionary<string, string> TowerSlots(AirbaseInfo home)
        {
            Dictionary<string, string> slots = CommonSlots();
            slots["runway"] = RadioText.FormatRunway(home);
            return slots;
        }

        private Dictionary<string, string> LandingClearanceSlots(Snapshot snapshot, string sourceText, bool carrier)
        {
            if (carrier)
                return CommonSlots();

            string runwayName = RadioText.ExtractRunwayName(sourceText);
            if (!string.IsNullOrEmpty(runwayName))
            {
                Dictionary<string, string> slots = CommonSlots();
                slots["runway"] = " runway " + RadioText.SpeakRunway(runwayName);
                return slots;
            }

            AirbaseInfo home;
            float ignoredDistance;
            if (TryGetHomeBase(snapshot, out home, out ignoredDistance))
                return TowerSlots(home);

            Dictionary<string, string> fallback = CommonSlots();
            fallback["runway"] = string.Empty;
            return fallback;
        }

        private static Dictionary<string, string> Slots(params string[] pairs)
        {
            Dictionary<string, string> slots = new Dictionary<string, string>();
            for (int i = 0; i + 1 < pairs.Length; i += 2)
                slots[pairs[i]] = pairs[i + 1];
            return slots;
        }

        private bool TryNearestContact(Snapshot snapshot, uint excludeId, out ContactInfo nearest)
        {
            nearest = default;
            float bestDistance = float.PositiveInfinity;

            for (int i = 0; i < snapshot.Contacts.Count; i++)
            {
                ContactInfo contact = snapshot.Contacts[i];
                if (!contact.Observed || (excludeId != 0 && contact.Id == excludeId))
                    continue;

                float distance = GPos.Distance2D(snapshot.Player.Position, contact.Position);
                if (contact.IsAircraft)
                    distance *= 0.75f;

                if (distance < bestDistance)
                {
                    nearest = contact;
                    bestDistance = distance;
                }
            }

            return !float.IsPositiveInfinity(bestDistance);
        }

        private bool TryGetHomeBase(Snapshot snapshot, out AirbaseInfo home, out float distanceM)
        {
            home = default;
            distanceM = float.PositiveInfinity;

            if (snapshot.FriendlyAirbases.Count == 0)
                return false;

            if (_homeAirbaseInstanceId != 0)
            {
                for (int i = 0; i < snapshot.FriendlyAirbases.Count; i++)
                {
                    AirbaseInfo candidate = snapshot.FriendlyAirbases[i];
                    if(_config.ExpandedCastEnabled.Value&&!TowerVoiceStation.Supports(candidate))continue;
                    if (candidate.InstanceId != _homeAirbaseInstanceId)
                        continue;

                    home = candidate;
                    distanceM = GPos.Distance2D(snapshot.Player.Position, candidate.Position);
                    _homeAirbaseIsCarrier = candidate.IsCarrier;
                    return true;
                }
            }

            for (int i = 0; i < snapshot.FriendlyAirbases.Count; i++)
            {
                AirbaseInfo candidate = snapshot.FriendlyAirbases[i];
                    if(_config.ExpandedCastEnabled.Value&&!TowerVoiceStation.Supports(candidate))continue;
                float distance = GPos.Distance2D(snapshot.Player.Position, candidate.Position);
                if (distance < distanceM)
                {
                    home = candidate;
                    distanceM = distance;
                }
            }

            if (!float.IsPositiveInfinity(distanceM))
            {
                _homeAirbaseInstanceId = home.InstanceId;
                _homeAirbaseIsCarrier = home.IsCarrier;
                return true;
            }

            return false;
        }

        private bool IsCarrierHome(Snapshot snapshot)
        {
            if (TryGetHomeBase(snapshot, out AirbaseInfo home, out float ignoredDistance))
                return home.IsCarrier;

            // Successful-sortie and exit events can arrive after the local-aircraft snapshot has
            // disappeared. Preserve the last confirmed home type so the welcome call still uses
            // carrier phraseology.
            return _homeAirbaseIsCarrier;
        }

        private static bool IsNearAirbase(AirbaseInfo home, float distanceM)
        {
            return distanceM <= Mathf.Max(NearAirbaseMinimumM, home.RadiusM + NearAirbaseRadiusBufferM);
        }

        private static bool IsPointedAt(GPos origin, float headingDeg, GPos target, float toleranceDeg)
        {
            return AbsDelta(headingDeg, GPos.Bearing(origin, target)) <= toleranceDeg;
        }

        private void ResetSession(bool preserveGroundSupport = false)
        {
            if(!preserveGroundSupport){ResetNuclearBroadcasts();_commandAnnouncements.Reset();_commandBases.Reset();}
            ResetForAircraft(0);
            _announcedContacts.Clear();
            _warnedMissiles.Clear();
            _announcedPlayerKills.Clear();
            _announcedDestroyedUnits.Clear();
            _lastDisabledState.Clear();
            ClearPlayerWeaponHoldState();
            _queue.Clear();
            _suppressPictureUntil = 0f;
            _suppressRoutineAwacsUntil = 0f;
            _lastMissileWarnAt = float.NegativeInfinity;
            _chatter.Disable();
            if (!preserveGroundSupport)
                _groundSupport.Disable();
        }

        private void ResetForAircraft(int aircraftInstanceId)
        {
            _tacticalFacts.Reset();_nextRoutineScan=0;_plannedRoutine=null;
            _operations.ClearTask();
            _missionTask.Clear(); ClearMissionCas(); TacticalTaskVisual.Clear();
            if (aircraftInstanceId == 0) { if(RadioRuntime.RecognitionSnapshot==null||!RadioRuntime.RecognitionSnapshot.InMission)FriendlyTacticalRegistry.Current.Reset(); FriendlyAircraftLookPatch.Clear(); }
            _conversationAircraft=0;_lastAwacsConversationAt=-100f;
            _towerReplyContext.Clear();
            _towerAcknowledgement.Clear();
            ResetApproachControl();
            _departureConfirmation = default;
            _towerProcedure.Reset();MultiplayerRadio.ReleaseTowerTraffic();_towerQueuePosition=_towerQueueAhead=_towerQueueActualPosition=_towerQueueActualAhead=0;_towerQueueAnnounced=-999;_towerPermit=null;
            _deckPad.Reset();
            ResetEmergencyArrival();ResetPlayerExperience();
            _procedureSnapshot=null;
            if (aircraftInstanceId == 0) _operations.Reset();
            _criticalThreatTimes.Clear();
            _nextCriticalThreatAt = 0;
            _aircraftInstanceId = aircraftInstanceId;
            // Dedup/cooldown logs are per-sortie state: a respawned player should hear the
            // standard calls again, and clearing here (not just in ResetSession) keeps
            // the text-dedup table from accumulating one entry per unique line across a
            // long session.
            _queue.ClearDedupLog();
            _contactInfoLog.Clear();
            _homeAirbaseInstanceId = 0;
            _homeAirbaseIsCarrier = false;
            _stableGrounded = null;
            _groundedTicks = 0;
            _airborneTicks = 0;
            _takeoffClearanceAnnounced = false;
            _airborneAnnounced = false;
            _checkedInThisSortie = false;
            _awaitingAwacsCheckIn = false;
            _checkInReminderDue = float.PositiveInfinity;
            _output.ClearAwacsCheckInPrompt();
            _approachAnnounced = false;
            _finalAnnounced = false;
            _landedAnnounced = false;
            _successfulAirportLanding = false;
            _ejectionAnnounced = false;
            _destroyedAudioStopped = false;
            _startupGate.Reset();
            _readbacks.Clear();
            ClearTowerReadbackPrompts();
            _stationTransmissionHistory.Clear();
            _approachInbound.Reset();
            _rtbFuelAnnounced = false;
            _rtbInbound.Reset();
            _routineAwacsQuiet = false;
            _awacsTrafficMode = AwacsTrafficMode.Normal;
            _flightMissionRole = FlightMissionRole.None;
            ClearPlayerWeaponHoldState();
            _queue.Clear();
            _groundSupport.ResetHailTimers();
            _suppressPictureUntil = 0f;
            _suppressRoutineAwacsUntil = 0f;
            _lastMissileWarnAt = float.NegativeInfinity;
            _chatter.Reset();
            PilotEventMemory.Reset();
            PilotRtbMemory.Current.Reset();
            TacticalCombatEvidence.Current.Reset();
        }

        private void ClearPlayerWeaponHoldState()
        {
            _heldPlayerWeaponCalls.Clear();
            _playerWeaponCallsSeenThisTick.Clear();
            _stalePlayerWeaponCalls.Clear();
        }

        private void LogSnapshot(Snapshot snapshot)
        {
            if (snapshot.Time < _nextSnapshotLogTime)
                return;

            _nextSnapshotLogTime = snapshot.Time + 5f;
            _log.LogDebug($"Snapshot: player={snapshot.Player.AircraftName} pos=({snapshot.Player.Position.x:0},{snapshot.Player.Position.y:0},{snapshot.Player.Position.z:0}) hdg={snapshot.Player.HeadingDeg:0} speed={snapshot.Player.SpeedMs:0} contacts={snapshot.Contacts.Count} emitters={snapshot.RadarEmitters.Count} missiles={snapshot.MissileThreats.Count} bases={snapshot.FriendlyAirbases.Count}");
        }

        private static float CalculateDisplaySeconds(string text, float requestedSeconds)
        {
            int wordCount = RadioText.CountWords(text);
            float readingSeconds = ReadBaseSeconds + wordCount * ReadSecondsPerWord;
            return Mathf.Max(requestedSeconds, Mathf.Clamp(readingSeconds, MinDisplaySeconds, MaxDisplaySeconds));
        }

        private static float AbsDelta(float a, float b)
        {
            return Mathf.Abs(Mathf.DeltaAngle(a, b));
        }

        private enum ContactAspect
        {
            Hot,
            Flanking,
            Cold
        }

        private enum AwacsTrafficMode
        {
            Normal,
            Quiet,
            Winchester
        }

        private struct ContactInfoRecord
        {
            public float CalledAt;
            public float RangeM;
            public ContactAspect Aspect;
        }
    }
}
