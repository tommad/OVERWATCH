using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using RadioChatter.Comms;
namespace RadioChatter.Audio {
    internal static class VoicePoolPolicy {
        internal const string Prefix = "__radio_pool__:";
        internal static bool ElevenLabsPilot;
        private static readonly string[] Stems = { "Anvil", "Hammer", "Bison", "Ranger", "Sentinel", "Nomad" };
        private static readonly string[] Ground = { "mp-backup", "mp-under-fire", "mp-under-fire-alt", "mp-command-losing", "mp-command-objectives", "mp-tank", "gordon", "montes", "matkovic", "cole", "campo", "evac" };
        private static readonly Regex Callsign = new Regex(@"\b(Anvil|Hammer|Bison|Ranger|Sentinel|Nomad|Hunter)\s+(\d+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        internal static bool IsGround(RadioEventType type) => type == RadioEventType.GroundRoutineChatter || type == RadioEventType.GroundSupportLead || type == RadioEventType.GroundSupportHail || type == RadioEventType.GroundSupportAcknowledged || type == RadioEventType.GroundSupportDeclined || type == RadioEventType.GroundSupportCompleted || type == RadioEventType.PostEngagementReport;
        // Support-pack eligibility must use the same recorded actor as playback.
        // Keep Select unchanged: recorded-only actors have no local live model.
        internal static string SelectRecorded(RadioRole role, RadioEventType type, string text, uint subjectId) {
            if(ElevenLabsPilot) {
                string assigned=ProductionCast.Current.SelectRecorded(role,type,text,subjectId);
                if(assigned!=null)return assigned;
            }
            return Select(role,type,text,subjectId);
        }
        internal static string Select(RadioRole role, RadioEventType type, string text, uint subjectId) {
            if (role == RadioRole.Awacs) return Prefix + "overlord";
            if(ElevenLabsPilot){string assigned=ProductionCast.Current.Select(role,type,text,subjectId);if(assigned!=null)return assigned;}
            if (role == RadioRole.Tower) return Prefix + (ElevenLabsPilot ? "high-roller" : "weapons-controller");
            if (RadioRoles.IsPlayerRole(role) || role != RadioRole.Game) return null;
            if (IsGround(type)) {
                if (ElevenLabsPilot) {
                    var identity = Regex.Match(text ?? "", @"\b(Hunter|Ghost|Packhorse|Pathfinder|Texaco|Arsenal|Hammer|Sentinel|Wrench|Nomad|Anvil|Bison|Ranger)\s+(\d+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    if(identity.Success&&string.Equals(identity.Groups[1].Value,"Hunter",StringComparison.OrdinalIgnoreCase)&&identity.Groups[2].Value=="3")return Prefix+"gordon";
                    uint actor = identity.Success && uint.TryParse(identity.Groups[2].Value,out uint n) && n>0
                        ? ((n-1)/2)%2 : subjectId%2;
                    return Prefix + (actor==0 ? "bf3-actor-11" : "bf3-actor-12");
                }
                Match match = Callsign.Match(text ?? "");
                if (match.Success && int.TryParse(match.Groups[2].Value, out int number) && number > 0) {
                    if (string.Equals(match.Groups[1].Value, "Hunter", StringComparison.OrdinalIgnoreCase)) return Prefix + Ground[(number-1)%Ground.Length];
                    int stem = Array.FindIndex(Stems, x => string.Equals(x, match.Groups[1].Value, StringComparison.OrdinalIgnoreCase));
                    return Prefix + Ground[(int)(((long)(number - 1) * Stems.Length + stem) % Ground.Length)];
                }
                return Prefix + Ground[subjectId % (uint)Ground.Length];
            }
            if (type == RadioEventType.BattlefieldChatter || type == RadioEventType.FriendlyWeaponCall || type == RadioEventType.FriendlyDefensiveCall)
                return Prefix + (ElevenLabsPilot ? "bf3-actor-2" : subjectId % 2 == 0 ? "cujo" : "us-announcer");
            if (type == RadioEventType.InGameComms) return Prefix + "cujo";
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
