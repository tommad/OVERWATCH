using System.Text.RegularExpressions;

namespace RadioChatter.Comms
{
    internal static class TowerReadbackPhrases
    {
        internal static string Canonical(string text, string controller)
        {
            string n = SpeechText.Normalize(text);
            const string negative = @"\b(request|requesting|ready|confirm|verify|am i|are we|can|could|would|not|unable|refuse)\b";
            if (text.Contains("?") || Regex.IsMatch(n, negative)) return text;
            string station = Regex.Escape(SpeechText.Normalize(controller));
            if (Regex.IsMatch(n, @"\b(?:switching to command for " + station + @"|(?:going )?over to " + station +
                @"(?: on command)?|i ll call " + station + @" next|changing over to command|contacting " + station + @"|" + station + @" command good day)\b") &&
                !Regex.IsMatch(n, @"\b(?:on|over to) (?:tactical|tower|air to air)\b"))
                return "contact " + controller + " on command";
            string calledRunway = @"(?<runway>(?:[0-9][0-9]?|zero|oh|one|two|three|four|five|six|seven|eight|nine|niner)(?: (?:zero|oh|one|two|three|four|five|six|seven|eight|nine|niner))?(?: (?:left|right|center))?)";
            foreach (var pattern in new[]
            {
                (@"\b(?:lineup and wait on|entering|lining up on) (?:runway )?" + calledRunway + @"\b", "line up and wait runway "),
                (@"\b(?:taking off on|departure approved on|cleared to go|copy (?:the )?take ?off clearance(?: for| on)?|take ?off clearance received(?: for| on)?) (?:runway )?" + calledRunway + @"\b", "cleared for takeoff runway "),
                (@"\b(?:full stop on|cleared in on|landing clearance received for|(?:we ll|i ll) land) (?:runway )?" + calledRunway + @"\b(?: clearance received)?", "cleared to land runway ")
            })
            {
                var match = Regex.Match(n, pattern.Item1);
                if (match.Success) return pattern.Item2 + match.Groups["runway"].Value;
            }
            return Regex.Replace(text, @"\b(lining up and waiting|tickoff)\b",
                match => match.Value.ToLowerInvariant() == "tickoff" ? "takeoff" : "line up and wait", RegexOptions.IgnoreCase);
        }
    }
}
