using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Overwatch.Comms
{
    internal enum TowerReadbackKind { Takeoff, Landing, Handoff, LineUp }
    internal struct TowerReadbackExpectation
    {
        public TowerReadbackKind Kind;
        public string Callsign;
        public string Runway;
        public string HandoffStation;
    }
    internal static class TowerReadbackTiming
    {
        public static float RefreshAwaitingSince(float awaitingSince,float now,bool towerBusy) => towerBusy ? Math.Max(awaitingSince,now) : awaitingSince;
        public static bool HasTimedOut(float awaitingSince,float now,float responseSeconds) => now >= awaitingSince + Math.Max(0,responseSeconds);
    }
    internal static class TowerReadbackMatcher
    {
        static readonly Regex Runway = new Regex(@"\b(?:runway|rwy) (?<number>\d{1,2}|(?:zero|oh|one|two|three|tree|four|five|fife|six|seven|eight|nine|niner)(?: (?:zero|oh|one|two|three|tree|four|five|fife|six|seven|eight|nine|niner))?)(?: ?(?<side>left|right|center|centre|l|r|c))?\b",RegexOptions.Compiled);
        static readonly string[] Actions = { @"\b(?:clear|cleared|go) (?:for )?(?:take ?off|launch)\b", @"\b(?:clear|cleared) (?:to |for )?(?:land|landing|recover|recovery)\b", @"\b(?:switch|switching|contact|contacting)\b", @"\b(?:line|lining) up and wait\b" };
        static bool Action(string line,TowerReadbackKind kind) => (int)kind >= 0 && (int)kind < Actions.Length && Regex.IsMatch(line,Actions[(int)kind]);
        static string RunwayId(string line)
        {
            Match parsed = Runway.Match(line);
            if (!parsed.Success) return "";
            string digits = SpeechText.FoldForCompare(parsed.Groups["number"].Value);
            if (!int.TryParse(digits,out int number) || number < 1 || number > 36) return "";
            string side = parsed.Groups["side"].Value;
            return number.ToString("D2") + (side.Length > 0 ? side.Substring(0,1) : "");
        }
        public static bool TryCreate(string towerText,out TowerReadbackExpectation expectation)
        {
            expectation=default;
            string original = RadioText.StripRichTextAndCollapseWhitespace(towerText);
            int separator = original.IndexOf(',');
            if (separator <= 0) return false;
            string identity = original.Substring(0,separator);
            string instruction = SpeechText.Normalize(original.Substring(separator+1));
            // Assignment announcements contain future contact advice, not a live handoff.
            if (Regex.IsMatch(instruction, @"\byour (?:call ?sign|assigned callsign) is\b")) return false;
            // The instruction belongs to the addressed aircraft, never the controller name.
            foreach (var kind in new[]{TowerReadbackKind.LineUp,TowerReadbackKind.Takeoff,TowerReadbackKind.Landing,TowerReadbackKind.Handoff})
            {
                if (!Action(instruction,kind)) continue;
                string station="";
                if (kind == TowerReadbackKind.Handoff)
                {
                    if (Regex.IsMatch(instruction, @"\b(?:switch|contact)\b[^.]*\b(?:when|once|after)\b")) continue;
                    var match=Regex.Match(instruction,@"\b(?:switch|contact) (?:to )?(?<station>.+?)(?: on | report field in sight\b|$)");
                    if (!match.Success) return false;
                    station=match.Groups["station"].Value;
                }
                expectation=new TowerReadbackExpectation { Kind=kind,Callsign=identity,Runway=RunwayId(instruction),HandoffStation=station };
                return true;
            }
            return false;
        }
        public static bool IsMatch(string transcript,TowerReadbackExpectation expectation)
        {
            string line=SpeechText.Normalize(transcript);
            if (!VoiceIntentParser.ContainsSpokenCallsign(line,expectation.Callsign) || Regex.IsMatch(line,@"\b(?:not|negative|unable|cancel|request|requesting|confirm|can|could|would)\b") || !Action(line,expectation.Kind)) return false;
            if (expectation.Kind == TowerReadbackKind.Handoff)
                return VoiceIntentParser.ContainsSpokenCallsign(line,expectation.HandoffStation);
            if (string.IsNullOrEmpty(expectation.Runway)) return true;
            string expected=Regex.IsMatch(expectation.Runway,@"^[0-9]{2}[lrc]?$") ? expectation.Runway : RunwayId("runway "+expectation.Runway);
            return expected.Length > 0 && expected == RunwayId(line);
        }
        public static bool LooksLikeAttempt(string transcript,TowerReadbackExpectation expectation)
        {
            string line=SpeechText.Normalize(transcript);
            if (Regex.IsMatch(line,@"\b(?:request|requesting|ready|permission|can|could|would|confirm)\b")) return false;
            if (line.Length == 0 || Regex.IsMatch(line,@"\b(?:roger|copy|copied|wilco|affirmative|understood|runway|cleared|clear)\b")) return true;
            string hints=expectation.Kind == TowerReadbackKind.Takeoff ? "takeoff|take off|departure|launch|deck" : expectation.Kind == TowerReadbackKind.Landing ? "land|landing|recover|recovery|deck|full stop" : expectation.Kind == TowerReadbackKind.LineUp ? "line|lining|wait" : "switch|switching|contact|contacting|button";
            return hints.Split('|').Any(hint => SpeechText.IndexOfWord(line,hint)>=0);
        }
    }
}
