using System;
using System.Collections.Generic;
using Overwatch.Comms;

namespace Overwatch.Audio
{
    internal sealed class MpVoiceFloor
    {
        private sealed class Burst
        {
            internal uint Owner, Number, Final, Highest;
            internal float Updated, Started, Tokens = 15, EndedAt = -1;
            internal readonly HashSet<uint> Seen = new HashSet<uint>();
        }
        private readonly Dictionary<(int Faction, RadioNet Net, string Station), Burst> _bursts =
            new Dictionary<(int, RadioNet, string), Burst>();

        internal bool Admit(int faction, uint owner, MpVoiceFrame frame, float now)
        {
            if (faction == 0 || owner == 0 || frame == null || frame.Sequence == 0 ||
                frame.Sequence > 256 || frame.Burst == 0) return false;
            string station = frame.Net == RadioNet.Tower ? (frame.Station ?? "").Trim().ToUpperInvariant() : "";
            if (station.Length > 64) return false;
            var key = (faction, frame.Net, station);
            if (_bursts.TryGetValue(key, out var burst))
            {
                bool live = burst.EndedAt >= 0 ? now - burst.EndedAt < MpVoiceReorderBuffer.ReorderSeconds : now - burst.Updated < .6f;
                if (!live && burst.EndedAt >= 0 && burst.Owner == owner && burst.Number == frame.Burst) return false;
                if (live && (burst.Owner != owner || burst.Number != frame.Burst)) return false;
                if (burst.Owner != owner || burst.Number != frame.Burst || now - burst.Started > 21)
                {
                    if (live) return false;
                    burst = null;
                }
            }
            if (burst == null)
            {
                // Accept end-first delivery as well; the receiver holds its jitter window.
                burst = new Burst { Owner = owner, Number = frame.Burst, Updated = now, Started = now };
                if (!_bursts.ContainsKey(key) && _bursts.Count >= 256)
                {
                    var stale = new List<(int Faction, RadioNet Net, string Station)>();
                    foreach (var pair in _bursts) if (now - pair.Value.Updated > 22) stale.Add(pair.Key);
                    foreach (var expired in stale) _bursts.Remove(expired);
                    if (_bursts.Count >= 256) return false;
                }
                _bursts[key] = burst;
            }
            // An end marker must follow every sample already accepted. Reject
            // inconsistent markers before reserving the missing sequence.
            if (frame.End && frame.Sequence <= burst.Highest) return false;
            if (!burst.Seen.Add(frame.Sequence)) return false;
            if (burst.Final != 0 && (!frame.End && frame.Sequence >= burst.Final || frame.End && frame.Sequence != burst.Final)) return false;
            burst.Tokens = Math.Min(16, burst.Tokens + Math.Max(0, now - burst.Updated) * 16);
            if (!frame.End && burst.Tokens < 1) { burst.Seen.Remove(frame.Sequence); return false; }
            if (frame.End) { burst.Final = frame.Sequence; burst.EndedAt = now; }
            else { burst.Highest = Math.Max(burst.Highest, frame.Sequence); burst.Tokens--; }
            burst.Updated = now;
            return true;
        }
        internal void Reset() => _bursts.Clear();
    }
}
