using System;
using System.Collections.Generic;
using RadioChatter.Comms;

namespace RadioChatter.Audio
{
    internal sealed class MpVoiceFloor
    {
        sealed class Burst
        {
            internal uint Owner, Number, Sequence;
            internal float LastFrame, Started, Tokens;
        }

        readonly Dictionary<(int faction, RadioNet net), Burst> _bursts =
            new Dictionary<(int faction, RadioNet net), Burst>();

        internal bool Admit(int faction, uint owner, MpVoiceFrame frame, float now)
        {
            if (faction == 0 || owner == 0 || frame == null) return false;
            var key = (faction, frame.Net);
            if (_bursts.TryGetValue(key, out var burst) && now - burst.LastFrame < .6f)
            {
                if (burst.Owner != owner || burst.Number != frame.Burst ||
                    frame.Sequence <= burst.Sequence || now - burst.Started > 19) return false;
                burst.Tokens = Math.Min(6, burst.Tokens + Math.Max(0, now - burst.LastFrame) * 16);
                if (!frame.End && burst.Tokens < 1) return false;
                if (!frame.End) burst.Tokens--;
                burst.Sequence = frame.Sequence;
                burst.LastFrame = frame.End ? now - .5f : now;
                return true;
            }

            if (frame.End) return false;
            _bursts[key] = new Burst
            {
                Owner = owner,
                Number = frame.Burst,
                Sequence = frame.Sequence,
                LastFrame = now,
                Started = now,
                Tokens = 5,
            };
            return true;
        }

        internal void Reset() => _bursts.Clear();
    }
}
