using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace RadioChatter.Comms
{
    internal sealed class CommandNotice
    {
        internal string Key, Text, Source;
        internal bool Nuclear;
    }

    // Permission messages are separate from weapon-release/impact telemetry.
    internal static class CommandAnnouncementPolicy
    {
        internal const string Voice = "command";
        internal static bool TryBuild(string source, bool missionPrompt, out CommandNotice notice)
        {
            notice = null;
            if (string.IsNullOrWhiteSpace(source) || source.Length > 1200) return false;
            string clean = Regex.Replace(Regex.Replace(source, "<[^>]*>", ""), @"\s+", " ").Trim();
            if (clean.Length == 0) return false;
            string text = clean.ToLowerInvariant();
            bool nuclear = Regex.IsMatch(text, @"\b(nuclear|nukes?)\b");
            bool strategic = Regex.IsMatch(text, @"\bstrategic\b"), tactical = Regex.IsMatch(text, @"\btactical\b");
            bool conditional = Regex.IsMatch(text, @"\b(if|when|once|pending|request|requesting|requested|will|would|could|may|might)\b");
            bool enemy = Regex.IsMatch(text, @"\b(enemy|hostile|opposing)\b");
            if (nuclear && strategic != tactical && !conditional && !enemy)
            {
                bool revoked = Regex.IsMatch(text, @"\b(revoked|prohibited|restricted|forbidden|not (yet |currently )?(authori[sz]ed|cleared for deployment)|no longer (authori[sz]ed|cleared for deployment))\b");
                bool authorized = Regex.IsMatch(text, @"\b(authori[sz]ed|unrestricted|permitted|released for use)\b|restrictions? (have been |has been |are |is )?lifted|\bnuclear weapons (are |have been )?cleared for deployment\b");
                if (revoked || authorized)
                {
                    string scope = strategic ? "strategic" : "tactical";
                    notice = new CommandNotice { Key = "command_" + scope + (revoked ? "_revoked" : "_authorized"),
                        Text = (strategic ? "All stations, all stations. " : "All stations. ") + "This is Command. " +
                            (strategic ? "Strategic" : "Tactical") + " nuclear weapons " + (revoked ? "authorization has been revoked." : "are now authorized. Stand by for further instructions."),
                        Source = clean, Nuclear = true };
                    return true;
                }
            }
            // Do not turn speculative/enemy/launch text into a friendly authorization.
            // Other genuine mission-outcome messages retain their exact supplied wording.
            if (!missionPrompt || nuclear) return false;
            notice = new CommandNotice { Key = "command_mission", Text = "All stations. This is Command. " + clean, Source = clean };
            return true;
        }
    }

    internal sealed class CommandAnnouncementMemory
    {
        readonly Dictionary<string, float> _seen = new Dictionary<string, float>(StringComparer.Ordinal);
        readonly Queue<string> _order = new Queue<string>();
        string _tactical, _strategic;
        internal bool Observe(CommandNotice notice) => Observe(notice, 0);
        internal bool Observe(CommandNotice notice, float now)
        {
            if (notice == null) return false;
            if (notice.Key.StartsWith("command_tactical_", StringComparison.Ordinal))
            { if (_tactical == notice.Key) return false; _tactical = notice.Key; return true; }
            if (notice.Key.StartsWith("command_strategic_", StringComparison.Ordinal))
            { if (_strategic == notice.Key) return false; _strategic = notice.Key; return true; }
            float last;
            if (_seen.TryGetValue(notice.Source, out last))
            {
                if (now >= last && now - last < 5f) return false;
                _seen[notice.Source] = now;
                return true;
            }
            _seen.Add(notice.Source, now); _order.Enqueue(notice.Source);
            while (_order.Count > 128) _seen.Remove(_order.Dequeue());
            return true;
        }
        internal void Reset() { _seen.Clear(); _order.Clear(); _tactical = _strategic = null; }
    }
}
