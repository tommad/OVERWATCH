using System.Collections.Generic;

namespace RadioChatter.Comms
{
    /// <summary>Remembers the most recently dispatched Tower and AWACS lines independently so a
    /// player can ask either station to repeat its last transmission.</summary>
    internal sealed class StationTransmissionHistory
    {
        private readonly Dictionary<VoiceStation, (string Text, string Controller, float At)> _lastDispatch =
            new Dictionary<VoiceStation, (string Text, string Controller, float At)>(2);

        public void Record(VoiceStation station, string text, float now = -1, string controller = null)
        {
            if ((station != VoiceStation.Tower && station != VoiceStation.Awacs) ||
                string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            _lastDispatch[station] = (text, controller, now);
        }

        internal bool CanResolveFollowup(VoiceStation station, string controller, float capturedAt, float now)
        {
            return _lastDispatch.TryGetValue(station, out var call) &&
                call.At >= 0 && call.At <= capturedAt && capturedAt <= now && now - call.At <= 90 &&
                string.Equals(call.Controller, controller, System.StringComparison.OrdinalIgnoreCase);
        }

        public bool TryGet(VoiceStation station, out string text)
        {
            text = _lastDispatch.TryGetValue(station, out var call) ? call.Text : null;
            return text != null;
        }

        public void Clear()
        {
            _lastDispatch.Clear();
        }
    }
}
