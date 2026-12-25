using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Overwatch.Speech;
using static Overwatch.Comms.SpeechText;

namespace Overwatch.Comms
{
    internal enum FlightMissionRole
    {
        None,
        Cap,
        Cas,
        Sead,
        Strike,
        MaritimeStrike,
        SearchAndDestroy
    }

    internal static class FlightMissionRolePolicy
    {
        public static bool SuppressGroundSupportHails(FlightMissionRole role) => role != FlightMissionRole.None && role != FlightMissionRole.Cas;
        public static bool SuppressAutomaticAirContacts(FlightMissionRole role) => role != FlightMissionRole.None && role != FlightMissionRole.Cap && role != FlightMissionRole.SearchAndDestroy;
    }

    internal enum VoiceIntentKind
    {
        Unknown,
        RequestTakeoff,
        RequestLanding,
        RequestPicture,
        RequestVector,
        RequestVectorGroundSupport,
        RequestVectorObjective,
        RequestObjectiveList,
        RequestVectorHome,
        DeclareWinchester,
        RequestAwacsQuiet,
        RequestAwacsResume,
        SetMissionRole,
        CheckIn,
        RadioCheck,
        RequestRepeatLast,
        RequestApproach,
        RequestCasBriefing,
        CancelTask,
        ReportFieldInSight,ReportGoAround,ReportRunwayVacated,AcceptSupportRequest,DeclareEmergencyArrival,ReportAirborne,
        ReportReturnToBase,AcceptNavalResupply,RequestAssignedAssistVector
    }

    internal enum VoiceStation
    {
        Unspecified,
        Tower,
        Awacs
    }

    internal struct VoiceIntent
    {
        public VoiceIntentKind Kind;
        public VoiceStation Station;
        /// <summary>Callsign the player identified themselves with ("this is Broadsword 1-1"),
        /// resolved to the configured callsign when it matches, otherwise prettified from the
        /// transcript. Empty when the player did not self-identify.</summary>
        public string Callsign;
        /// <summary>The utterance began by addressing a station ("tower ...", "overwatch ...").
        /// Proper-call enforcement keys off this, not off a station word appearing anywhere.</summary>
        public bool StationAddressed;
        /// <summary>The player self-identified with a callsign.</summary>
        public bool CallsignSpoken;
        /// <summary>Free-form words spoken after "objective", used to pick a specific objective
        /// by loose name match ("vector to objective radar site"). Empty = closest objective.</summary>
        public string ObjectiveQuery;
        /// <summary>Explicit mission role declared during an AWACS check-in or role update.</summary>
        public FlightMissionRole MissionRole;
    }


    internal static class VoiceIntentParser
    {
        static bool Has(string input, string choices) => choices.Split('|').Any(phrase => IndexOfWord(input, phrase) >= 0);
        static bool Match(string input, string expression) => Regex.IsMatch(input, @"\b(?:" + expression + @")\b", RegexOptions.CultureInvariant);
        static readonly string[] GroundNames = "anvil hammer bison ranger sentinel nomad hunter ghost spartan packhorse pathfinder texaco arsenal wrench".Split(' ');
        static readonly (FlightMissionRole role, string aliases)[] Roles = {
            (FlightMissionRole.Sead, "sead|s e a d|seed|suppression of enemy air defenses|suppression of enemy air defence"),
            (FlightMissionRole.Cas, "cas|c a s|close air support"),
            (FlightMissionRole.Cap, "cap|c a p|combat air patrol|close air patrol"),
            (FlightMissionRole.MaritimeStrike, "maritime strike|naval strike|ship strike|shipping strike|anti ship|anti shipping|anti surface warfare|asuw|a s u w|war at sea|countersea|counter sea|ship attack|attack ships|ship hunter|ship hunting"),
            (FlightMissionRole.SearchAndDestroy, "search and destroy|search destroy|seek and destroy"),
            (FlightMissionRole.Strike, "strike|interdiction|bomb|bombing|bomber|bomb strike|ground strike")
        };
        static readonly (VoiceIntentKind kind,string phrases)[] DirectCommands = {
            (VoiceIntentKind.RequestAwacsResume, "resume calls|resume callouts|resume awacs|restore calls|restore callouts|resume normal calls|normal comms|normal communications|normal traffic|radio normal|cancel radio quiet|cancel quiet comms|terminate radio quiet|bring back normal traffic|back to normal traffic|resume routine traffic|do not go quiet|do not stop calls"),
            (VoiceIntentKind.DeclareWinchester, "winchester|win chester|weapons dry|out of weapons|no weapons remaining|out of ordnance|out of ordinance"),
            (VoiceIntentKind.RequestAwacsQuiet, "radio quiet|quiet radio|quiet comms|quiet communications|quiet awacs|minimize calls|minimise calls|minimize awacs|minimise awacs|stop callouts|stop awacs calls|stop awacs callouts|hold awacs calls|silence awacs|awacs silence|go quiet|emergency traffic only|essential traffic only|cut the chatter|keep it quiet|hold routine traffic|less chatter|only important calls|hold nonessential traffic"),
            (VoiceIntentKind.RequestRepeatLast, "say again|say that again|please repeat|repeat please|repeat your last|repeat last|repeat that|repeat transmission|come again|repeat|missed your last|missed that|did not catch that|could not make that out"),
            (VoiceIntentKind.RadioCheck, "radio check|comm check|comms check|mic check|how do you read|can you hear me|are you receiving|do you read me|how copy|how am i coming through|how do i sound|got a copy")
        };
        internal static bool IsGroundAddress(string text) => GroundNames.Contains(Normalize(text).Split(' ')[0]);
        public static bool ContainsMissionCommandWord(string transcript) => Has(Normalize(transcript), "mission");
        public static bool IsGroundSupportDecline(string transcript)
        {
            string line = Normalize(transcript);
            return !Match(line, "are you|can you|could you|do you need") && Has(line, "unable|negative|decline|declining|cannot assist|cant assist|cannot help|cant help|not able|not available|no can do|can t assist|can t help|not inbound|not responding|not coming|will not assist|won t assist|cannot make it|can t make it|cancel support|cancel the assist|scratch that|do not accept|don t accept|not accepting|can t respond");
        }
        public static bool IsGroundSupportAcceptance(string transcript)
        {
            string line = Normalize(transcript);
            if (IsGroundSupportDecline(line) || RadioConversation.QuestionOrReport(line)) return false;
            if (Match(line, "not sure|maybe|might|if (i|we) can|not|no longer|stopped|was|were|who|anyone|anybody|are you|is anyone|is anybody|can you|could you|do you need")) return false;
            if (Match(line, "(is|they are|he is|she is) (ready|available|assisting|responding|inbound|moving)")) return false;
            return Has(line, "inbound|responding|en route|enroute|on my way|on our way|coming to help|coming to assist|assisting|ready to assist|available to assist|moving to assist|assign me to|attach me to|i can assist|we can assist|i can help|we can help|can i assist|can i help|i ll assist|we ll assist|i will assist|we will assist|accept|accepted|accepting|taking the task|taking this task|engaging your attackers");
        }
        public static VoiceIntent Parse(string transcript, string awacsCallsign, string configuredPlayerCallsign)
        {
            string line = Normalize(transcript);
            string awacs = Normalize(awacsCallsign);
            var result = new VoiceIntent { Callsign = "", ObjectiveQuery = "" };
            var stations = new List<(string name,VoiceStation role)> { ("tower",VoiceStation.Tower),("deck",VoiceStation.Tower),("carrier",VoiceStation.Tower),("awacs",VoiceStation.Awacs) };
            // Only treat a named control/approach prefix as an address. A request
            // for an approach on Command must not retune the command itself.
            if (line.Contains(" control") || line.Contains(" approach")) {
                var words=line.Split(' ');
                int addressed=TowerRadioNames.LeadingWordCount(words);
                if (addressed>0) stations.Add((string.Join(" ",words,0,addressed),VoiceStation.Tower));
            }
            if (awacs.Length > 0) stations.Add((awacs,VoiceStation.Awacs));
            int first = int.MaxValue, addressEnd = 0;
            foreach (var station in stations)
            {
                int at = IndexOfWord(line, station.name);
                if (at < 0 || at >= first) continue;
                first = at; result.Station = station.role;
                // Named Tower prefixes are accepted when they precede the word Tower.
                result.StationAddressed = at == 0 || station.role == VoiceStation.Tower && line.Substring(0,at).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries).Length <= 2;
                addressEnd = result.StationAddressed ? at + station.name.Length : 0;
            }
            if (ContainsSpokenCallsign(line, configuredPlayerCallsign)) result.Callsign = configuredPlayerCallsign;
            else
            {
                string identity = line.Contains("this is ") ? line.Substring(line.IndexOf("this is ",StringComparison.Ordinal) + 8) : addressEnd > 0 ? line.Substring(addressEnd).Trim() : "";
                var identification = Regex.Match(identity, @"^(?<name>[a-z]+(?: [a-z]+)?)(?: (?<number>(?:[0-9]+|zero|oh|one|two|three|tree|four|five|fife|six|seven|eight|nine|niner)(?: (?:[0-9]+|zero|oh|one|two|three|tree|four|five|fife|six|seven|eight|nine|niner))?))(?= |$)");
                if (identification.Success) result.Callsign = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(identification.Value);
            }
            result.CallsignSpoken = result.Callsign.Length > 0;
            if (first != int.MaxValue && result.CallsignSpoken && RadioConversation.StartsWithCallsign(transcript, configuredPlayerCallsign)) result.StationAddressed = true;
            result.Kind = Classify(line, out FlightMissionRole selectedRole);
            result.MissionRole = selectedRole;
            if (result.Station != VoiceStation.Tower && NavalResupplyPolicy.Acceptance(line)) result.Kind = VoiceIntentKind.AcceptNavalResupply;
            if (result.Station == VoiceStation.Tower)
            {
                if (Has(line,"field in sight|airfield in sight|airport in sight|runway in sight") && !Has(line,"not in sight|no visual|no joy")) result.Kind=VoiceIntentKind.ReportFieldInSight;
                if (Has(line,"going around|go around|going round") && !Has(line,"not going around|cancel go around")) result.Kind=VoiceIntentKind.ReportGoAround;
                if (Has(line,"runway vacated|clear of runway|clear of the runway|off the runway") && !Has(line,"not clear|not off|not vacated")) result.Kind=VoiceIntentKind.ReportRunwayVacated;
                bool emergency = Has(line,"mayday|pan pan|declaring an emergency|declare an emergency|emergency aircraft|emergency landing|emergency approach|emergency inbound|inbound with an emergency|emergency return");
                if (emergency && !Match(line,"not|no emergency|do not|don t|dont|cancel|canceled|cancelled|practice|exercise|simulated|what is|what does|how do|how would|did you|is there|enemy|hostile|another aircraft|other aircraft")) result.Kind=VoiceIntentKind.DeclareEmergencyArrival;
            }
            if (result.Kind == VoiceIntentKind.RequestVectorObjective)
            {
                string query = Regex.Replace(line, @"^.*?\bobjectives?\b", "").Trim();
                result.ObjectiveQuery = Regex.Replace(query,@"\b(?:please|the|to|at|named|called|objective)\b", "").Trim();
            }
            return result;
        }
        static VoiceIntentKind Classify(string line, out FlightMissionRole role)
        {
            role = FlightMissionRole.None;
            if (TaskCancelPolicy.Matches(line)) return VoiceIntentKind.CancelTask;
            if (line.Length == 0 || RadioConversation.Casual(line)) return VoiceIntentKind.Unknown;
            if (Has(line,"wheels up") && !Match(line,"not|when|how|enemy|hostile")) return VoiceIntentKind.ReportAirborne;
            bool question = RadioConversation.QuestionOrReport(line);
            bool negated = Match(line,"do not|don t|dont|not|never|stop|cancel");
            if (!negated && Has(line,"send targets|send the targets|send me targets|send me the targets|send target list|target brief|target briefing|cas brief|cas briefing|close air support brief|close air support briefing|cas details|talk me on|ready to copy targets|send the brief|send my targets")) return VoiceIntentKind.RequestCasBriefing;
            if (!question && Has(line,"no mission|mission general|general mission|mission multirole|mission multi role|cancel mission role|clear mission role")) return VoiceIntentKind.SetMissionRole;
            bool roleContext = Has(line,"check in|checking in|mission|role|tasked|tasking|as fragged|request|requesting|give me|assign|looking for|need|can i get|can you|send me|got any");
            if (roleContext && !question && !negated)
                foreach (var choice in Roles) if (Has(line,choice.aliases)) { role=choice.role;return VoiceIntentKind.SetMissionRole; }
            bool threatReport = Has(line,"enemy|hostile|missiles|launches|taking fire|under fire|being attacked");
            if (threatReport && !Has(line,"request|requesting|give me|can i|can you|could you|i need|we need|need a|need an")) return VoiceIntentKind.Unknown;
            foreach (var command in DirectCommands) if (Has(line,command.phrases)) return command.kind;
            if (PlayerRtbReportPolicy.Reason(line) != PlayerRtbReason.None) return VoiceIntentKind.ReportReturnToBase;
            bool vector = Has(line,"vector|vectors|directions|bearing|steer|heading to|intercept");
            if (!negated && (Has(line,"rtb|return to base|returning to base|bring me home|get me home|take me home|directions home|way home|vector me back") || vector && Has(line,"home|base|airfield|airport|field|mother"))) return VoiceIntentKind.RequestVectorHome;
            if (vector && !negated && !question && Has(line,"to my assigned assist|to the assigned assist|to my current assist|to assigned assist")) return VoiceIntentKind.RequestAssignedAssistVector;
            if (vector && Has(line,"support|secondary")) return VoiceIntentKind.RequestVectorGroundSupport;
            if (Has(line,"objective|objectives")) return Has(line,"list|all|current|active|available|tasking|status|what") || Has(line,"objectives") && !vector ? VoiceIntentKind.RequestObjectiveList : VoiceIntentKind.RequestVectorObjective;
            if (Has(line,"picture|any hostiles|any bandits|anything on the scope|anything out there|what am i looking at")) return VoiceIntentKind.RequestPicture;
            if (Has(line,"missile|missiles|launches|helicopter|taking fire|under fire") && !Has(line,"request landing|request takeoff|request take off")) return VoiceIntentKind.Unknown;
            if (Has(line,"assist|help|support|broken arrow") && IsGroundSupportAcceptance(line)) return VoiceIntentKind.AcceptSupportRequest;
            if (!question && !negated)
            {
                if (Has(line,"takeoff|take off|departure|ready to taxi|ready for taxi|request taxi|requesting taxi|request launch|ready to depart|ready for departure")) return VoiceIntentKind.RequestTakeoff;
                if (Has(line,"approach|bring me in|talk me in") && !Has(line,"landing|land|full stop|recover|recovery")) return VoiceIntentKind.RequestApproach;
                if (Has(line,"landing|land|inbound|approach|full stop|downwind|overhead|recover|recovery|on final|turning final|short final")) return VoiceIntentKind.RequestLanding;
            }
            if (vector || Has(line,"target|bandit|cut off")) return VoiceIntentKind.RequestVector;
            if (Has(line,"picture|bogey|bogie|dope|contacts|threats|situation|scope")) return VoiceIntentKind.RequestPicture;
            if (!question && !negated && Has(line,"check in|checking in|checkin|with you|airborne|on station|onstation|check me in|checking back in")) return VoiceIntentKind.CheckIn;
            return VoiceIntentKind.Unknown;
        }
        public static bool LooseNameMatch(string spokenQuery,string name,out int score)
        {
            var ignored = new HashSet<string>("the to a an objective named called at please me vector request requesting".Split(' '));
            var query = Normalize(spokenQuery).Split(' ').Where(w => w.Length > 0 && !ignored.Contains(w)).Select(FoldNumberToken).Distinct().ToArray();
            var target = Normalize(name).Split(' ').Select(FoldNumberToken).ToArray();
            score = query.Count(q => target.Any(t => q == t || q.Length >= 4 && t.Length >= 4 && (q.StartsWith(t,StringComparison.Ordinal) || t.StartsWith(q,StringComparison.Ordinal))));
            return query.Length > 0 && score == query.Length;
        }
        public static bool ContainsSpokenCallsign(string transcript,string callsign)
        {
            string name = Normalize(callsign);
            if (name.Length == 0) return false;
            string[] parts = name.Split(' ');
            var expressions = new List<string>();
            foreach (string part in parts)
            {
                if (int.TryParse(part,out int number) && number >= 0 && number <= 999)
                {
                    string natural = Normalize(NumberSpeech.Natural(number));
                    string digitwise = string.Join(" ", part.Select(c => NumberSpeech.RadioDigits[c-'0']));
                    expressions.Add("(?:"+Regex.Escape(part)+"|"+Regex.Escape(natural)+"|"+Regex.Escape(digitwise)+")");
                }
                else expressions.Add(Regex.Escape(part));
            }
            // Fold radio pronunciations first; the right boundary also rejects a longer flight number.
            Func<string,string> fold = value => string.Join(" ", Normalize(value).Split(' ').Select(FoldNumberToken));
            string expression = fold(string.Join(" ", expressions));
            // Build alternatives after folding each literal, keeping regex syntax intact.
            expression = string.Join(@"\s+", expressions.Select(e => Regex.Replace(e,@"[a-z]+",m => FoldNumberToken(m.Value))));
            return Regex.IsMatch(fold(transcript),@"(?:^| )"+expression+@"(?=$| (?![0-9]))");
        }
    }

}
