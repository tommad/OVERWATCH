using System.Collections.Generic;
using RadioChatter.Game;

namespace RadioChatter.Comms
{
    /// <summary>Ambient friendly-flight chatter: watches friendly aircraft for state changes
    /// (lost, airborne, landed), collects short-lived candidates from combat events, and
    /// queues at most one low-priority line whenever the caller says the radio is idle.</summary>
    internal sealed class BattlefieldChatterFeed
    {
        /// <summary>Queues one chatter line; returns false when dedup/cooldowns rejected it.</summary>
        public delegate bool ChatterSink(string phraseKey, Dictionary<string, string> slots, float now, uint subjectId);

        private const float BattlefieldChatterIntervalSeconds = 18f;
        private const float BattlefieldChatterInitialDelaySeconds = 12f;
        private const float BattlefieldChatterCandidateLifetimeSeconds = 9f;
        private const int MaxBattlefieldChatterCandidates = 16;

        private readonly Config _config;
        private readonly ChatterSink _queueChatter;
        private readonly System.Action _cancelChatter;
        private readonly Dictionary<uint, FriendlyAircraftState> _friendlyAircraftStates = new Dictionary<uint, FriendlyAircraftState>(64);
        private readonly List<BattlefieldChatterCandidate> _candidates = new List<BattlefieldChatterCandidate>(MaxBattlefieldChatterCandidates);
        private readonly Dictionary<uint,float> _lastDefensive=new Dictionary<uint,float>();
        private float _nextChatterAt;
        private float _nextCombatAt;
        private bool _tracking;

        public BattlefieldChatterFeed(Config config, ChatterSink queueChatter, System.Action cancelChatter)
        {
            _config = config;
            _queueChatter = queueChatter;
            _cancelChatter = cancelChatter;
        }

        public void Detect(Snapshot snapshot)
        {
            if (!_config.BattlefieldChatter.Value)
            {
                Disable();
                return;
            }

            bool initializing = !_tracking;
            if (initializing)
            {
                _tracking = true;
                _nextChatterAt = snapshot.Time + BattlefieldChatterInitialDelaySeconds;
            }

            for (int i = 0; i < snapshot.UnitLifecycles.Count; i++)
            {
                UnitLifecycleInfo unit = snapshot.UnitLifecycles[i];
                if (unit.Id == 0 || !unit.IsFriendly || !unit.IsAircraft || unit.IsPlayer)
                    continue;

                FriendlyAircraftState previous;
                if (!initializing && _friendlyAircraftStates.TryGetValue(unit.Id, out previous))
                {
                    if (!previous.Disabled && unit.Disabled)
                    {
                        _candidates.RemoveAll(x=>x.SubjectId==unit.Id);
                    }
                    else if (!unit.Disabled && !previous.Disabled && previous.Grounded != unit.Grounded)
                    {
                        AddCandidate(unit.Id, unit.DisplayName,
                            unit.Grounded ? "battlefield_landed" : "battlefield_airborne", null, snapshot.Time, 1);
                    }
                }

                _friendlyAircraftStates[unit.Id] = new FriendlyAircraftState
                {
                    Callsign = FriendlyTacticalRegistry.Current.AirCallsign(unit.Id),
                    Disabled = unit.Disabled,
                    Grounded = unit.Grounded
                };
            }
        }

        public void AddCandidate(
            uint subjectId,
            string subjectName,
            string phraseKey,
            IDictionary<string, string> extraSlots,
            float now,
            int importance)
        {
            if (!_config.BattlefieldChatter.Value || subjectId == 0 || string.IsNullOrWhiteSpace(phraseKey)||phraseKey=="battlefield_lost")
                return;
            if(phraseKey=="battlefield_defensive"&&_lastDefensive.TryGetValue(subjectId,out var last)&&now>=last&&now-last<20f)return;

            for (int i = _candidates.Count - 1; i >= 0; i--)
            {
                BattlefieldChatterCandidate existing = _candidates[i];
                if (existing.ExpiresAt < now)
                {
                    _candidates.RemoveAt(i);
                    continue;
                }

                bool sameCall=phraseKey!="battlefield_weapon"||extraSlots==null||!extraSlots.TryGetValue("call",out string requested)||existing.Slots.TryGetValue("call",out string priorCall)&&requested==priorCall;
                if (existing.SubjectId == subjectId && existing.PhraseKey == phraseKey&&sameCall)
                    return;
            }

            if (_candidates.Count >= MaxBattlefieldChatterCandidates)
                _candidates.RemoveAt(0);

            string identity=FriendlyTacticalRegistry.Current.AirCallsign(subjectId);
            if(identity==null && _friendlyAircraftStates.TryGetValue(subjectId,out var prior))identity=prior.Callsign;
            Dictionary<string, string> slots = new Dictionary<string, string>
            {
                // Recording bindings use the canonical map callsign. Removing the
                // hyphen here turns Bandit 1-1 into Bandit 1 1 and defeats exact
                // identity matching before the approved take can be selected.
                ["type"] = identity ?? RadioText.SpokenUnitName(subjectName)
            };
            if (extraSlots != null)
            {
                foreach (KeyValuePair<string, string> slot in extraSlots)
                    slots[slot.Key] = slot.Value;
            }

            _candidates.Add(new BattlefieldChatterCandidate
            {
                SubjectId = subjectId,
                PhraseKey = phraseKey,
                Slots = slots,
                CreatedAt = now,
                ExpiresAt = now + BattlefieldChatterCandidateLifetimeSeconds,
                Importance = importance
            });
        }

        /// <summary>Queues the most important fresh candidate, but only while the radio is
        /// otherwise idle — the caller folds gate state, queued traffic, and audio work into
        /// <paramref name="radioIdle"/>, evaluated only after the cheap checks pass.</summary>
        public void TryQueue(float now, System.Func<bool> radioIdle, System.Func<bool> combatAdmission=null)
        {
            if (!_config.BattlefieldChatter.Value || !_tracking)
                return;

            for (int i = _candidates.Count - 1; i >= 0; i--)
            {
                if (_candidates[i].ExpiresAt < now)
                    _candidates.RemoveAt(i);
            }

            if (_candidates.Count == 0)return;
            bool idle=now>=_nextChatterAt&&radioIdle();
            bool combat=now>=_nextCombatAt&&combatAdmission!=null&&combatAdmission();
            if(!idle&&!combat)return;

            int bestIndex = -1;
            for (int i = 0; i < _candidates.Count; i++)
            {
                BattlefieldChatterCandidate candidate = _candidates[i];
                bool combatCall=candidate.PhraseKey=="battlefield_weapon"||candidate.PhraseKey=="battlefield_defensive";
                if(!idle&&(!combat||!combatCall))continue;
                if(bestIndex<0){bestIndex=i;continue;}
                BattlefieldChatterCandidate best = _candidates[bestIndex];
                // A fresh weapon call must not starve behind repeated missile-lock events.
                int score=candidate.Importance+(candidate.PhraseKey=="battlefield_weapon"&&now-candidate.CreatedAt>=3f?2:0);
                int bestScore=best.Importance+(best.PhraseKey=="battlefield_weapon"&&now-best.CreatedAt>=3f?2:0);
                if (score > bestScore || score == bestScore && candidate.CreatedAt < best.CreatedAt)
                {
                    bestIndex = i;
                }
            }
            if(bestIndex<0)return;

            BattlefieldChatterCandidate selected = _candidates[bestIndex];
            _candidates.RemoveAt(bestIndex);
            if (_queueChatter(selected.PhraseKey, selected.Slots, now, selected.SubjectId)){
                _nextChatterAt = now + BattlefieldChatterIntervalSeconds;
                if(selected.PhraseKey=="battlefield_weapon"||selected.PhraseKey=="battlefield_defensive")_nextCombatAt=now+4f;
                if(selected.PhraseKey=="battlefield_defensive"){if(_lastDefensive.Count>=2048)_lastDefensive.Clear();_lastDefensive[selected.SubjectId]=now;}
            }
        }

        public void Disable()
        {
            if (!_tracking && _candidates.Count == 0)
                return;

            Reset();
        }

        /// <summary>Unconditional clear (per-aircraft reset): tracking restarts on the next
        /// Detect and playing/queued chatter is cancelled.</summary>
        public void Reset()
        {
            _tracking = false;
            _nextChatterAt = 0f;
            _nextCombatAt = 0f;
            _friendlyAircraftStates.Clear();
            _candidates.Clear();
            _lastDefensive.Clear();
            _cancelChatter();
        }

        private struct FriendlyAircraftState
        {
            public string Callsign;
            public bool Disabled;
            public bool Grounded;
        }

        private struct BattlefieldChatterCandidate
        {
            public uint SubjectId;
            public string PhraseKey;
            public Dictionary<string, string> Slots;
            public float CreatedAt;
            public float ExpiresAt;
            public int Importance;
        }
    }
}
