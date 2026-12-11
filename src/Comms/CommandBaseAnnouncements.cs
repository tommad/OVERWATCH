using System;
using System.Collections.Generic;
using RadioChatter.Game;
namespace RadioChatter.Comms
{
    internal sealed class CommandBaseAnnouncements
    {
        readonly Dictionary<int, BaseControlInfo> _known = new Dictionary<int, BaseControlInfo>();
        int _faction;
        float _lastTime = float.NegativeInfinity;
        internal void Reset() { _known.Clear(); _faction = 0; _lastTime = float.NegativeInfinity; }
        internal void Observe(IList<BaseControlInfo> bases, int faction, float now, Action<CommandNotice> emit)
        {
            if (faction == 0 || bases == null || emit == null) return;
            if (_faction != faction || now < _lastTime) Reset();
            _faction = faction; _lastTime = now;
            foreach (var current in bases)
            {
                if (current.Id == 0 || current.IsCarrier || string.IsNullOrWhiteSpace(current.Name)) continue;
                BaseControlInfo previous;
                bool seen = _known.TryGetValue(current.Id, out previous);
                if (!seen && _known.Count >= 512) continue;
                _known[current.Id] = current;
                // Mission-load inventory, disappearing records, tower destruction,
                // repairs, name changes and faction changes are not captures.
                if (!seen || current.Name != previous.Name || current.Disabled || previous.Disabled || current.Friendly == previous.Friendly) continue;
                string key = current.Friendly ? "command_base_gained" : "command_base_lost";
                string words = current.Friendly ? current.Name + " is now under friendly control." : "We have lost control of " + current.Name + ".";
                emit(new CommandNotice { Key = key, Source = words, Text = "All stations. This is Command. " + words });
            }
        }
    }
}
