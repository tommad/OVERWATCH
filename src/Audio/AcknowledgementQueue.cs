using System;
using Overwatch.Comms;

namespace Overwatch.Audio
{
    // Fixed storage avoids allocations during cockpit replies. All operations
    // belong to the game thread. Congestion always retains the newest eight.
    internal sealed class AcknowledgementQueue
    {
        readonly PlayerResponse[] slots = new PlayerResponse[8];
        int head, length;
        float eligibleAt;
        public int Count => length;
        static float After(float now) => now + .35f;
        int At(int offset) => (head + offset) % slots.Length;

        public bool TryEnqueue(PlayerResponse response, float now, bool roleBusy)
        {
            if (roleBusy || string.IsNullOrWhiteSpace(response.Text) || ContainsText(response.Text)) return false;
            Enqueue(response, now); return true;
        }

        public void Enqueue(PlayerResponse response, float now)
        {
            if (length == slots.Length)
            {
                slots[head] = response;
                head = At(1);
                return;
            }
            if (length == 0) eligibleAt = After(now);
            slots[At(length++)] = response;
        }

        public bool ContainsText(string text) => Find(item =>
            string.Equals(item.Text, text, StringComparison.OrdinalIgnoreCase));
        public bool HasForRole(RadioRole role) => Find(item => item.Role == role);
        bool Find(Func<PlayerResponse, bool> predicate)
        {
            int remaining = length;
            while (remaining > 0)
                if (predicate(slots[At(--remaining)])) return true;
            return false;
        }

        public void Defer(float now) => eligibleAt = After(now);
        public bool TryDequeue(float now, out PlayerResponse response)
        {
            response = default(PlayerResponse);
            if (!(length > 0 && now >= eligibleAt)) return false;
            response = slots[head];
            slots[head] = default(PlayerResponse);
            head = At(1);
            --length;
            eligibleAt = After(now);
            return true;
        }

        public void Clear()
        {
            Array.Clear(slots, 0, slots.Length);
            head = length = 0;
            eligibleAt = 0;
        }
    }
}
