using System;

namespace Overwatch.Comms
{
    // An inbound episode survives a brief interruption. Clock rollback starts
    // a fresh episode; missing distance telemetry cannot establish closure.
    internal sealed class InboundTracker
    {
        float? distance, beginning, lastGood, clock;
        static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);

        public bool UpdateClosing(float distanceM, float minClosingMeters)
        {
            if (!Finite(distanceM)) { distance = null; return false; }
            float? previous = distance;
            distance = distanceM;
            return !previous.HasValue || previous.Value - distanceM > Math.Max(0, minClosingMeters);
        }

        public void Track(bool inbound, float now, float graceSeconds)
        {
            if (!Finite(now)) { ResetInbound(); return; }
            if (clock.HasValue && now < clock.Value) ResetInbound();
            clock = now;
            if (inbound)
            {
                beginning = beginning ?? now;
                lastGood = now;
                return;
            }
            if (!lastGood.HasValue || now > lastGood.Value + Math.Max(0, graceSeconds))
            { beginning = null; lastGood = null; }
        }

        public bool InboundFor(float now, float requiredSeconds) =>
            beginning.HasValue && Finite(now) && now >= beginning.Value + Math.Max(0, requiredSeconds);
        public void ResetInbound() { beginning = lastGood = clock = null; }
        public void Reset() { distance = null; ResetInbound(); }
    }
}
