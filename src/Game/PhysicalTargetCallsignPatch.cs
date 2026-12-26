using System;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using TMPro;

namespace Overwatch.Game
{
    internal static class SelectedFriendly
    {
        internal static string Callsign(Unit unit)
        {
            var cfg = Plugin.Cfg;
            var roster = FriendlyTacticalRegistry.Current;
            if (cfg == null || !cfg.Enabled.Value || !cfg.FriendlyAircraftCallsigns.Value ||
                !roster.Active || unit == null || unit.disabled || unit is Missile ||
                !GameManager.GetLocalHQ(out var hq) || hq == null || unit.NetworkHQ != hq)
                return null;

            uint id = GameAdapter.PersistentId(unit);
            if (id == 0) return null;
            // UnitCallsign also includes hostile track identifiers. Use only friendly pools here.
            return roster.AirCallsign(id) ??
                (roster.SupportIdentities.TryGetValue(id, out var support) ? support : roster.GroundCallsign(id));
        }
    }

    // The game caches the header and can skip rewriting the text while range is steady.
    // Keep the original available for roster updates and toggles without changing that cache.
    internal sealed class SelectedLabel
    {
        private string _original, _rendered, _name, _header;

        internal string Refresh(string text, string header, string name)
        {
            if (_rendered != null && text == _rendered)
            {
                if (_name == name && _header == header) return text;
                text = _original;
            }
            _original = _rendered = _name = _header = null;
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(header) ||
                string.IsNullOrWhiteSpace(name) || !text.StartsWith(header, StringComparison.Ordinal))
                return text;

            string safe = name.Replace('<','[').Replace('>',']').Replace('\r',' ').Replace('\n',' ').Trim();
            string top = header.TrimEnd('\r','\n');
            if (safe.Length == 0 || top == safe || top.StartsWith(safe + "\n", StringComparison.Ordinal) ||
                top.EndsWith("\n" + safe, StringComparison.Ordinal)) return text;

            // Use one of the blank lines reserved between the type and the range.
            int tail = top.Length;
            if (header.Length - tail >= 2 && header[tail] == '\n') tail++;
            _original = text;
            _header = header;
            _name = name;
            _rendered = (top.Length == 0 ? "" : top + "\n") + safe + text.Substring(tail);
            return _rendered;
        }
    }

    [HarmonyPatch(typeof(PhysicalHMDCenter), "UpdateTargetInfo")]
    internal static class PhysicalTargetCallsignPatch
    {
        private static readonly SelectedLabel State = new SelectedLabel();
        private static TextMeshPro _label;

        internal static void Clear()
        {
            if (_label != null)
            {
                string original = State.Refresh(_label.text, null, null);
                if (original != _label.text) _label.text = original;
            }
            _label = null;
        }

        private static void Postfix(Unit ___cachedTarget, string ___cachedHeader, TextMeshPro ___targetInfo)
        {
            if (___targetInfo == null || !___targetInfo.isActiveAndEnabled || ___cachedTarget == null)
            {
                Clear();
                return;
            }
            if (_label != ___targetInfo) { Clear(); _label = ___targetInfo; }
            var name = SelectedFriendly.Callsign(___cachedTarget);
            string text = _label.text;
            string updated = State.Refresh(text, ___cachedHeader, name);
            if (text != updated) _label.text = updated;
        }
    }
}
