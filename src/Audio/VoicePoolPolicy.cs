using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Overwatch.Comms;
namespace Overwatch.Audio {
    internal static class VoicePoolPolicy {
        internal const string Prefix = "__radio_pool__:";
        internal const string UnassignedWingman = "wingman-unassigned";
        private static readonly Regex GroundCallsign = new Regex(
            @"\b(Hunter|Ghost|Packhorse|Pathfinder|Texaco|Arsenal|Hammer|Sentinel|Wrench|Nomad|Anvil|Bison|Ranger)\s+(\d+)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        internal static bool IsGround(RadioEventType type) => type == RadioEventType.GroundRoutineChatter || type == RadioEventType.GroundSupportLead || type == RadioEventType.GroundSupportHail || type == RadioEventType.GroundSupportAcknowledged || type == RadioEventType.GroundSupportDeclined || type == RadioEventType.GroundSupportCompleted || type == RadioEventType.PostEngagementReport;
        internal static string SelectRecorded(RadioRole role, RadioEventType type, string text, uint subjectId)
        {
            return ProductionCast.Current.SelectRecorded(role, type, text, subjectId) ?? Fallback(role, type, text, subjectId);
        }

        internal static string Select(RadioRole role, RadioEventType type, string text, uint subjectId)
        {
            return ProductionCast.Current.Select(role, type, text, subjectId) ?? Fallback(role, type, text, subjectId);
        }

        private static string Fallback(RadioRole role, RadioEventType type, string text, uint subjectId)
        {
            if (role == RadioRole.Awacs) return Prefix + "overlord";
            if (role == RadioRole.Tower) return Prefix + "high-roller";
            if (role != RadioRole.Game) return null;
            if (IsGround(type))
            {
                var identity = GroundCallsign.Match(text ?? "");
                if (identity.Success && string.Equals(identity.Groups[1].Value, "Hunter", StringComparison.OrdinalIgnoreCase)
                    && identity.Groups[2].Value == "3") return Prefix + "gordon";
                uint actor = identity.Success && uint.TryParse(identity.Groups[2].Value, out uint number) && number > 0
                    ? ((number - 1) / 2) % 2 : subjectId % 2;
                return Prefix + (actor == 0 ? "bf3-actor-11" : "bf3-actor-12");
            }
            if (type == RadioEventType.InGameComms) return Prefix + UnassignedWingman;
            if (type == RadioEventType.BattlefieldChatter || type == RadioEventType.FriendlyWeaponCall || type == RadioEventType.FriendlyDefensiveCall)
                return Prefix + "bf3-actor-2";
            return null;
        }

        internal static uint Hash(string text) {
            uint hash = 2166136261;
            foreach (char ch in text ?? "") hash = unchecked((hash ^ ch) * 16777619);
            return hash;
        }
    }
    internal sealed class NaturalRadioDelivery {
        private readonly Dictionary<string, float> _nextAllowed = new Dictionary<string, float>();
        internal string Apply(string voice, RadioRole role, RadioEventType type, string text, float now, bool enabled) {
            if (!enabled || voice == null || !voice.StartsWith(VoicePoolPolicy.Prefix, StringComparison.Ordinal) || role != RadioRole.Awacs ||
                (type != RadioEventType.NewContact && type != RadioEventType.PictureUpdate && type != RadioEventType.VoiceCommandResponse)) return voice;
            string lower = (text ?? "").ToLowerInvariant();
            foreach (string critical in new[]{"mayday", "missile", "incoming", "danger", "cleared", "runway", "takeoff", "landing", "eject", "break", "emergency", "fire", "attack", "support"})
                if (lower.Contains(critical)) return voice;
            if (lower.Split(new[]{' '}, StringSplitOptions.RemoveEmptyEntries).Length < 8 || VoicePoolPolicy.Hash(voice + text) % 100 >= 18) return voice;
            if (_nextAllowed.TryGetValue(voice, out float next) && now < next) return voice;
            _nextAllowed[voice] = now + 90f;
            return voice + "~hes";
        }
    }
}
