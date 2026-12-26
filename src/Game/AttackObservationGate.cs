using System;
using System.Collections.Generic;

namespace Overwatch.Game
{
    // Expiry order bounds work per observation; the table cannot grow with
    // every victim/attacker pair in a long mission. Main-thread access only.
    internal sealed class AttackObservationGate
    {
        readonly Dictionary<ulong, float> deadlines = new Dictionary<ulong, float>();
        readonly Queue<(ulong Key, float Until)> expiry = new Queue<(ulong, float)>();
        readonly float interval;
        readonly int capacity;
        float previous = float.NegativeInfinity;
        internal AttackObservationGate(float seconds, int limit)
        { interval = Math.Max(0, seconds); capacity = Math.Max(1, limit); }
        internal bool Admit(uint victim, uint attacker, float now)
        {
            if (victim == 0 || float.IsNaN(now) || float.IsInfinity(now)) return false;
            if (now < previous) { deadlines.Clear(); expiry.Clear(); }
            previous = now;
            while (expiry.Count != 0 && expiry.Peek().Until <= now)
            {
                var old = expiry.Dequeue();
                if (deadlines.TryGetValue(old.Key, out float latest) && latest == old.Until) deadlines.Remove(old.Key);
            }
            ulong key = ((ulong)victim << 32) | attacker;
            if (deadlines.TryGetValue(key, out float until) && now < until) return false;
            while (deadlines.Count >= capacity && expiry.Count != 0)
            {
                var oldest = expiry.Dequeue();
                if (deadlines.TryGetValue(oldest.Key, out float latest) && latest == oldest.Until) deadlines.Remove(oldest.Key);
            }
            deadlines[key] = now + interval;
            expiry.Enqueue((key, now + interval));
            return true;
        }
    }
}
