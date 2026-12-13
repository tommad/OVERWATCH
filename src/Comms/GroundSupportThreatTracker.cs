using System.Collections.Generic;

namespace RadioChatter.Comms
{
    /// <summary>Tracks the distinct hostile ground units responsible for one spatial support
    /// request. A request is complete only after the last known attacker is destroyed.</summary>
    internal sealed class GroundSupportThreatTracker
    {
        private readonly Dictionary<uint,float> _attackerIds = new Dictionary<uint,float>();
        private readonly Dictionary<uint,float> _missingSince=new Dictionary<uint,float>();
        private readonly List<uint> _remove=new List<uint>();
        private readonly HashSet<uint> _confirmedDestroyed=new HashSet<uint>(),_playerKills=new HashSet<uint>();
        private uint _lastDestroyed;
        public bool AllRemovalsConfirmed {get;private set;}=true;
        internal bool HadMissingAttacker {get;private set;}
        internal bool HadInactiveAttacker {get;private set;}
        public bool PlayerKilledFinalAttacker => Count==0&&AllRemovalsConfirmed&&_lastDestroyed!=0&&_playerKills.Contains(_lastDestroyed);
        public void CreditPlayerKill(uint id)
        {if(id!=0&&(_attackerIds.ContainsKey(id)||_confirmedDestroyed.Contains(id)))_playerKills.Add(id);}

        public int Count => _attackerIds.Count;
        internal IEnumerable<uint> ActiveIds=>_attackerIds.Keys;
        internal float LastAttackAt(uint id)=>_attackerIds.TryGetValue(id,out float at)?at:float.NegativeInfinity;
        public bool Contains(uint id)=>_attackerIds.ContainsKey(id);

        public void Track(uint attackerId)
        {Track(attackerId,0f);}
        public void Track(uint attackerId,float now)
        {if(attackerId!=0){_attackerIds[attackerId]=now;_missingSince.Remove(attackerId);}}

        public void Restart(uint attackerId)
        {Restart(attackerId,0f);}
        public void Restart(uint attackerId,float now)
        {
            _attackerIds.Clear();_missingSince.Clear();_confirmedDestroyed.Clear();_playerKills.Clear();_lastDestroyed=0;AllRemovalsConfirmed=true;HadMissingAttacker=HadInactiveAttacker=false;
            Track(attackerId,now);
        }

        public bool MarkDestroyed(uint attackerId)
        {
            _missingSince.Remove(attackerId);
            if(attackerId==0||!_attackerIds.Remove(attackerId))return false;
            _confirmedDestroyed.Add(attackerId);_lastDestroyed=attackerId;
            return _attackerIds.Count==0;
        }
        // Input is the complete mission unit registry, never the player's detected contacts.
        public bool Reconcile(ISet<uint> present,ISet<uint> destroyed,float now)
        {
            _remove.Clear();
            foreach(var pair in _attackerIds)
            {
                if(destroyed.Contains(pair.Key)){_remove.Add(pair.Key);continue;}
                if(!present.Contains(pair.Key))
                {
                    if(!_missingSince.TryGetValue(pair.Key,out float since))_missingSince[pair.Key]=now;
                    else if(now-since>=6f){AllRemovalsConfirmed=false;HadMissingAttacker=true;_remove.Add(pair.Key);}
                }
                else _missingSince.Remove(pair.Key);
                if(now-pair.Value>120f&&!_remove.Contains(pair.Key))
                {AllRemovalsConfirmed=false;if(present.Contains(pair.Key))HadInactiveAttacker=true;else HadMissingAttacker=true;_remove.Add(pair.Key);}
            }
            foreach(uint id in _remove){if(destroyed.Contains(id)){_confirmedDestroyed.Add(id);_lastDestroyed=id;}_attackerIds.Remove(id);_missingSince.Remove(id);}
            return _remove.Count>0&&_attackerIds.Count==0;
        }
    }

    internal static class GroundSupportHailGate
    {
        public const float GlobalCooldownSeconds = 20f;

        /// <summary>Unsolicited support requests are for airborne players and must not jump ahead
        /// of Tower/AWACS startup sequencing. A nullable stable state is held until confirmed.</summary>
        public static bool ShouldHold(bool? stableGrounded, bool playerGrounded, bool startupAwacsHold)
        {
            return playerGrounded || stableGrounded != false || startupAwacsHold;
        }

        public static float NextAllowedAt(float transmissionTime)
        {
            return transmissionTime + GlobalCooldownSeconds;
        }

    }

    /// <summary>Enforces the ground-support interval at the point where audio actually starts.
    /// Director dispatch times can precede playback while TTS is loading or another clip owns the
    /// audio lane, so they cannot by themselves guarantee player-heard spacing.</summary>
    internal sealed class GroundSupportPlaybackGate
    {
        private float _nextAllowedAt = float.NegativeInfinity;

        public bool CanStart(float now)
        {
            return now >= _nextAllowedAt;
        }

        public void MarkStarted(float now)
        {
            _nextAllowedAt = GroundSupportHailGate.NextAllowedAt(now);
        }
    }
}
