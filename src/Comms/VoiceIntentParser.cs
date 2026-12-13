using System.Collections.Generic;
using System.Text;
using static RadioChatter.Comms.SpeechText;

namespace RadioChatter.Comms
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
        public static bool SuppressGroundSupportHails(FlightMissionRole role)
        {
            return role == FlightMissionRole.Cap ||
                   role == FlightMissionRole.Sead ||
                   role == FlightMissionRole.Strike ||
                   role == FlightMissionRole.MaritimeStrike ||
                   role == FlightMissionRole.SearchAndDestroy;
        }

        public static bool SuppressAutomaticAirContacts(FlightMissionRole role)
        {
            return role == FlightMissionRole.Cas ||
                   role == FlightMissionRole.Sead ||
                   role == FlightMissionRole.Strike ||
                   role == FlightMissionRole.MaritimeStrike;
        }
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

    /// <summary>Deterministic transcript-to-intent matcher. The command set is a small closed
    /// radio grammar, so ordered keyword rules over a normalized transcript beat any model:
    /// instant, testable, and a miss becomes an in-fiction "say again".</summary>
    internal static class VoiceIntentParser
    {
        /// <summary>Words that end a self-identification: the first command keyword after
        /// "this is <callsign>" (or after the addressed station) marks where the callsign stops.</summary>
        private static readonly HashSet<string> CallsignStopWords = new HashSet<string>
        {
            "moving", "assisting", "assign", "attach", "copy", "roger", "request", "requesting", "requests", "ready", "cleared", "clearance",
            "radio", "comm", "comms", "mic", "how", "check", "checking",
            "takeoff", "take", "taxi", "departure", "launch",
            "land", "landing", "inbound", "approach", "full", "downwind", "overhead", "airborne", "recover", "recovery",
            "return", "returning", "rtb", "home", "base",
            "vector", "bearing", "steer", "heading", "intercept", "target", "bandit",
            "objective", "objectives", "list", "tasking", "status", "current", "active", "available", "all",
            "picture", "bogey", "bogie", "dope", "contacts", "threats", "situation", "scope",
            "quiet", "silence", "silent", "stop", "hold", "go", "cancel", "terminate", "minimize", "minimise",
            "resume", "restore", "normal", "emergency", "mayday", "pan", "declaring", "essential",
            "call", "calls", "callout", "callouts", "traffic",
            "winchester", "weapons", "ordnance", "ordinance", "dry",
            "mission", "role", "tasked", "tasking", "as", "fragged", "cap", "cas", "sead", "seed",
            "close", "combat", "patrol",
            "strike", "interdiction", "bomb", "bombing", "bomber", "ground",
            "maritime", "naval", "anti", "ship", "shipping", "hunter", "hunting", "surface", "warfare", "countersea", "war",
            "search", "destroy", "general", "multirole", "multi",
            "i", "im", "we", "were", "seeing", "report", "reporting", "hit", "have", "got", "responding", "assist", "eta",
            "say", "need", "want", "give", "what", "on", "for", "with", "at", "to",
            "can", "could", "would", "please", "permission", "bring", "get", "missed", "did", "do"
        };

        private static readonly string[] EmptyTokens = new string[0];
        internal static bool IsGroundAddress(string text)
        {
            string normalized = Normalize(text);
            foreach (string stem in new[] { "anvil", "hammer", "bison", "ranger", "sentinel", "nomad", "hunter", "ghost", "spartan", "packhorse", "pathfinder", "texaco", "arsenal", "wrench" })
                if (IndexOfWord(normalized, stem) == 0) return true;
            return false;
        }

        public static VoiceIntent Parse(string transcript, string awacsCallsign, string configuredPlayerCallsign)
        {
            string text = Normalize(transcript);
            string awacs = Normalize(awacsCallsign);
            string[] tokens = text.Length == 0 ? EmptyTokens : text.Split(' ');

            int afterStation;
            VoiceStation leadingStation = DetectLeadingStation(tokens, awacs, out afterStation);

            VoiceIntent intent = new VoiceIntent
            {
                Kind = DetectKind(text),
                StationAddressed = leadingStation != VoiceStation.Unspecified,
                // A mid-sentence station mention still routes the reply even though it does not
                // count as a proper address.
                Station = leadingStation != VoiceStation.Unspecified ? leadingStation : DetectStation(text, awacs),
                Callsign = ResolveCallsign(ExtractCallsign(tokens, afterStation), configuredPlayerCallsign)
            };
            if (ContainsSpokenCallsign(transcript, configuredPlayerCallsign)) intent.Callsign = configuredPlayerCallsign;
            if(intent.Station!=VoiceStation.Tower&&NavalResupplyPolicy.Acceptance(text))intent.Kind=VoiceIntentKind.AcceptNavalResupply;
            if(intent.Station==VoiceStation.Tower){
                if(HasAny(text,"field in sight","airfield in sight","airport in sight","runway in sight")&&!HasAny(text,"not in sight","no visual","no joy"))intent.Kind=VoiceIntentKind.ReportFieldInSight;
                if(HasAny(text,"going around","go around","going round")&&!HasAny(text,"not going around","cancel go around"))intent.Kind=VoiceIntentKind.ReportGoAround;
                if(HasAny(text,"runway vacated","clear of runway","clear of the runway","off the runway")&&!HasAny(text,"not clear","not off","not vacated"))intent.Kind=VoiceIntentKind.ReportRunwayVacated;
            }
            if(intent.Station==VoiceStation.Tower&&HasAny(text,"mayday","pan pan","declaring an emergency","declare an emergency","emergency aircraft","emergency landing","emergency approach","emergency inbound","inbound with an emergency","emergency return")&&
                !HasAny(text,"not an emergency","no emergency","not declaring","do not declare","dont declare","cancel","canceled","cancelled","practice","exercise","simulated","what is","what does","how do","how would","did you","is there","enemy","hostile","another aircraft","other aircraft","not requesting"))intent.Kind=VoiceIntentKind.DeclareEmergencyArrival;
            if(leadingStation==VoiceStation.Unspecified && ContainsSpokenCallsign(transcript,configuredPlayerCallsign) &&
                RadioConversation.StartsWithCallsign(transcript,configuredPlayerCallsign) && intent.Station!=VoiceStation.Unspecified)
                intent.StationAddressed=true;
            intent.CallsignSpoken = intent.Callsign.Length > 0;
            intent.ObjectiveQuery = intent.Kind == VoiceIntentKind.RequestVectorObjective
                ? ExtractObjectiveQuery(tokens)
                : string.Empty;
            if (intent.Kind == VoiceIntentKind.SetMissionRole)
                TryDetectMissionRole(text, out intent.MissionRole);

            return intent;
        }

        /// <summary>Natural negative replies used to turn down a ground-support request.
        /// This intentionally sits outside station/callsign grammar: "Hammer four, unable"
        /// needs only the ground callsign.</summary>
        public static bool IsGroundSupportDecline(string transcript)
        {
            string text = Normalize(transcript);
            if(HasAny(text,"are you unable","are you not available","are you declining","can you assist","can you help","could you assist","could you help","do you need"))return false;
            return HasAny(text,
                "unable", "negative", "decline", "declining",
                "cannot assist", "cant assist", "cannot help", "cant help",
                "not able", "not available", "no can do", "can t assist", "can t help",
                "not inbound", "not responding", "not coming", "will not assist", "won t assist",
                "cannot make it", "can t make it", "cancel support", "cancel the assist", "scratch that",
                "do not accept", "don t accept", "not accepting", "can t respond");
        }

        public static bool IsGroundSupportAcceptance(string transcript)
        {
            string text=Normalize(transcript);
            if(RadioConversation.QuestionOrReport(text))return false;
            if(IsGroundSupportDecline(transcript))return false;
            if(System.Text.RegularExpressions.Regex.IsMatch(text,@"\b(is|was|were|they are|he is|she is)\s+(ready|available|assisting|responding|inbound|moving)\b"))return false;
            if(HasAny(text,"who is assisting","who is available","who is responding","who s assisting","are you available","are you ready","is anyone available","is anybody available","what about assisting","was assisting","were assisting","stopped assisting","no longer assisting"))return false;
            if(System.Text.RegularExpressions.Regex.IsMatch(text,@"\b(not|no longer|stopped|was|were|did|who|anyone|anybody)\s+(assisting|available|ready|moving|responding)\b"))return false;
            if(HasAny(text,"not sure","maybe","might","if i can","if we can"))return false;
            // A callsign, a courtesy acknowledgement, banter or a question about
            // somebody else's response is not a commitment to take this task.
            if(HasAny(text,"are you inbound","are you responding","are you on the way","is anyone inbound",
                "who is inbound","anyone responding","can you assist","could you assist","do you need support","do you need help"))return false;
            return HasAny(text,"inbound","responding","en route","enroute","on my way","on our way",
                "coming to help","coming to assist","assisting","ready to assist","available to assist","moving to assist","assign me to","attach me to","i can assist","we can assist","i can help","we can help",
                "can i assist","can i help","i ll assist","we ll assist","i will assist","we will assist",
                "accept","accepted","accepting","taking the task","taking this task","engaging your attackers");
        }

        /// <summary>True when the player explicitly uses "mission" as a cockpit mode command.
        /// This permits terse selections such as "mission search and destroy" while leaving
        /// ordinary AWACS requests subject to configured radio-discipline checks.</summary>
        public static bool ContainsMissionCommandWord(string transcript)
        {
            return IndexOfWord(Normalize(transcript), "mission") >= 0;
        }

        /// <summary>Station address at the very start of the utterance: "tower ...",
        /// "deck ...", "carrier ...", "awacs ...", or the configured AWACS callsign. Returns
        /// the token index after it.</summary>
        private static VoiceStation DetectLeadingStation(string[] tokens, string awacsCallsign, out int nextIndex)
        {
            nextIndex = 0;
            if (tokens.Length == 0)
                return VoiceStation.Unspecified;

            int namedTower = TowerRadioNames.LeadingWordCount(tokens);
            if (namedTower > 0) { nextIndex = namedTower; return VoiceStation.Tower; }

            if (tokens[0] == "tower" || tokens[0] == "deck" || tokens[0] == "carrier" || tokens[0] == "approach")
            {
                nextIndex = tokens.Length > 1 && tokens[1] == "control" ? 2 : 1;
                return VoiceStation.Tower;
            }

            if (tokens[0] == "awacs")
            {
                nextIndex = 1;
                return VoiceStation.Awacs;
            }
            if (awacsCallsign == "overwatch" && tokens.Length > 1 && tokens[0] == "over" && tokens[1] == "watch")
            { nextIndex = 2; return VoiceStation.Awacs; }

            string[] awacsTokens = awacsCallsign.Length > 0 ? awacsCallsign.Split(' ') : null;
            if (awacsTokens != null && StartsWithSequence(tokens, awacsTokens))
            {
                nextIndex = awacsTokens.Length;
                return VoiceStation.Awacs;
            }

            return VoiceStation.Unspecified;
        }

        /// <summary>Pulls the self-identification out of "this is <callsign> ..." or
        /// "<station> <callsign> request ...". Returns normalized words, or empty.</summary>
        private static string ExtractCallsign(string[] tokens, int afterStationIndex)
        {
            if (tokens.Length == 0)
                return string.Empty;

            int start = -1;

            for (int i = 0; i + 1 < tokens.Length; i++)
            {
                if (tokens[i] == "this" && tokens[i + 1] == "is")
                {
                    start = i + 2;
                    break;
                }
            }

            // Only a *leading* station address is treated as "<station>, <callsign>, ...";
            // a station mentioned mid-sentence is part of the command, not an address.
            if (start < 0 && afterStationIndex > 0)
                start = afterStationIndex;

            if (start < 0 || start >= tokens.Length)
                return string.Empty;

            List<string> picked = new List<string>(4);
            bool hasAlpha = false;
            for (int i = start; i < tokens.Length && picked.Count < 5; i++)
            {
                if (CallsignStopWords.Contains(tokens[i]))
                    break;

                picked.Add(tokens[i]);
                for (int c = 0; c < tokens[i].Length; c++)
                {
                    if (char.IsLetter(tokens[i][c]))
                    {
                        hasAlpha = true;
                        break;
                    }
                }
            }

            if (picked.Count == 0 || !hasAlpha)
                return string.Empty;

            return string.Join(" ", picked.ToArray());
        }

        /// <summary>Spoken callsign matching the configured one (ignoring spacing, hyphens, and
        /// digit words vs digits) resolves to the configured spelling; anything else is kept as
        /// spoken so the tower plays along with whatever the player calls themselves.</summary>
        private static string ResolveCallsign(string spoken, string configured)
        {
            if (spoken.Length == 0)
                return string.Empty;

            string configuredNormalized = Normalize(configured);
            if (FoldForCompare(spoken) == FoldForCompare(configuredNormalized))
                return configured;

            return Prettify(spoken);
        }

        /// <summary>Words carrying no meaning when matching a spoken objective reference
        /// against objective names.</summary>
        private static readonly HashSet<string> QueryFillerWords = new HashSet<string>
        {
            "the", "a", "an", "to", "at", "of", "on", "for", "and", "please"
        };

        /// <summary>Everything spoken after "objective(s)" — the loose reference to a specific
        /// objective. Normalized words; empty when nothing follows.</summary>
        private static string ExtractObjectiveQuery(string[] tokens)
        {
            for (int i = 0; i < tokens.Length; i++)
            {
                if (tokens[i] != "objective" && tokens[i] != "objectives")
                    continue;

                return i + 1 < tokens.Length
                    ? string.Join(" ", tokens, i + 1, tokens.Length - i - 1)
                    : string.Empty;
            }

            return string.Empty;
        }

        /// <summary>Loose spoken-name match: more than half of the meaningful spoken words
        /// must appear in the objective name (exact token or 4+ character prefix, digit words
        /// folded), so "radar site" finds "Destroy the radar site at Kowal" without the
        /// player reciting the name verbatim. Score is the number of matched words —
        /// callers pick the best-scoring candidate.</summary>
        public static bool LooseNameMatch(string spokenQuery, string name, out int score)
        {
            score = 0;

            string[] queryTokens = SignificantTokens(Normalize(spokenQuery));
            if (queryTokens.Length == 0)
                return false;

            string[] nameTokens = Normalize(name).Split(' ');
            for (int n = 0; n < nameTokens.Length; n++)
                nameTokens[n] = FoldNumberToken(nameTokens[n]);

            for (int q = 0; q < queryTokens.Length; q++)
            {
                for (int n = 0; n < nameTokens.Length; n++)
                {
                    if (TokensMatch(queryTokens[q], nameTokens[n]))
                    {
                        score++;
                        break;
                    }
                }
            }

            return score * 2 > queryTokens.Length;
        }

        /// <summary>Token-aware callsign lookup with digit-word folding, so "Anvil one" and
        /// "Anvil 1" identify the same persistent ground group without substring accidents.</summary>
        public static bool ContainsSpokenCallsign(string transcript, string callsign)
        {
            string normalizedTranscript = Normalize(transcript);
            string normalizedCallsign = Normalize(callsign);
            if (normalizedTranscript.Length == 0 || normalizedCallsign.Length == 0)
                return false;

            string[] transcriptTokens = normalizedTranscript.Split(' ');
            string[] callsignTokens = normalizedCallsign.Split(' ');
            if(callsignTokens.Length>=2&&int.TryParse(callsignTokens[callsignTokens.Length-1],out int groupNumber)&&groupNumber>=1&&groupNumber<=50){
                bool single=true;for(int j=0;j<callsignTokens.Length-1;j++)if(int.TryParse(FoldNumberToken(callsignTokens[j]),out int ignored))single=false;
                if(single)return ContainsNumberedGroup(transcriptTokens,callsignTokens,groupNumber);
            }
            if(callsignTokens.Length>=3&&int.TryParse(callsignTokens[callsignTokens.Length-2],out int flight)&&flight>=1&&flight<=50&&
                int.TryParse(callsignTokens[callsignTokens.Length-1],out int member)&&member>=1&&member<=64)
            {
                bool plainPrefix=true;for(int j=0;j<callsignTokens.Length-2;j++)if(int.TryParse(FoldNumberToken(callsignTokens[j]),out int ignored))plainPrefix=false;
                if(plainPrefix)return ContainsNumberedFlight(transcriptTokens,callsignTokens,flight,member);
            }
            if (callsignTokens.Length > transcriptTokens.Length)
                return false;

            for (int start = 0; start + callsignTokens.Length <= transcriptTokens.Length; start++)
            {
                bool match = true;
                for (int i = 0; i < callsignTokens.Length; i++)
                {
                    if (FoldNumberToken(transcriptTokens[start + i]) != FoldNumberToken(callsignTokens[i]))
                    {
                        match = false;
                        break;
                    }
                }

                if (match)
                    return true;
            }

            return false;
        }

        private static bool NumberWord(string token)
        {
            if(int.TryParse(FoldNumberToken(token),out int ignored))return true;
            for(int n=10;n<=64;n++)foreach(string word in RadioChatter.Speech.NumberSpeech.Natural(n).Split(' '))if(token==word)return true;
            return false;
        }
        private static bool ConsumeCallsignNumber(string[] words,int at,int number,out int used)
        {
            used=0;if(at>=words.Length)return false;
            if(int.TryParse(FoldNumberToken(words[at]),out int numeric)&&numeric==number){used=1;return true;}
            var natural=RadioChatter.Speech.NumberSpeech.Natural(number).Split(' ');
            if(at+natural.Length<=words.Length){bool match=true;for(int j=0;j<natural.Length;j++)if(FoldNumberToken(words[at+j])!=FoldNumberToken(natural[j]))match=false;if(match){used=natural.Length;return true;}}
            if(number>=10&&at+1<words.Length&&FoldNumberToken(words[at])==(number/10).ToString()&&FoldNumberToken(words[at+1])==(number%10).ToString()){used=2;return true;}
            return false;
        }
        private static bool ContainsNumberedFlight(string[] spoken,string[] name,int flight,int member)
        {
            int prefix=name.Length-2;
            for(int start=0;start+prefix<spoken.Length;start++)
            {
                bool same=true;for(int j=0;j<prefix;j++)if(spoken[start+j]!=name[j])same=false;if(!same)continue;
                int at=start+prefix;
                if(!ConsumeCallsignNumber(spoken,at,flight,out int first))continue;at+=first;
                if(!ConsumeCallsignNumber(spoken,at,member,out int second))continue;at+=second;
                if(at==spoken.Length||!NumberWord(spoken[at]))return true;
            }
            return false;
        }
        private static bool ContainsNumberedGroup(string[] spoken,string[] name,int number)
        {
            int prefix=name.Length-1;var natural=RadioChatter.Speech.NumberSpeech.Natural(number).Split(' ');
            for(int start=0;start+prefix<spoken.Length;start++){
                bool same=true;for(int j=0;j<prefix;j++)if(spoken[start+j]!=name[j]){same=false;break;}if(!same)continue;
                int at=start+prefix,used=0;
                if(int.TryParse(FoldNumberToken(spoken[at]),out int numeric)&&numeric==number)used=1;
                if(used==0&&at+natural.Length<=spoken.Length){bool match=true;for(int j=0;j<natural.Length;j++)if(FoldNumberToken(spoken[at+j])!=FoldNumberToken(natural[j]))match=false;if(match)used=natural.Length;}
                if(used==0&&number>=10&&at+1<spoken.Length&&FoldNumberToken(spoken[at])==(number/10).ToString()&&FoldNumberToken(spoken[at+1])==(number%10).ToString())used=2;
                if(used>0&&(at+used==spoken.Length||!NumberWord(spoken[at+used])))return true;
            }
            return false;
        }

        private static string[] SignificantTokens(string normalized)
        {
            if (normalized.Length == 0)
                return EmptyTokens;

            string[] tokens = normalized.Split(' ');
            List<string> kept = new List<string>(tokens.Length);
            for (int i = 0; i < tokens.Length; i++)
            {
                if (!QueryFillerWords.Contains(tokens[i]))
                    kept.Add(FoldNumberToken(tokens[i]));
            }

            return kept.ToArray();
        }

        private static bool TokensMatch(string a, string b)
        {
            if (a == b)
                return true;

            // 4+ character prefix absorbs plural/inflection and transcription tails
            // ("radars" vs "radar", "kowal" vs "kowalski").
            string shorter = a.Length <= b.Length ? a : b;
            string longer = a.Length <= b.Length ? b : a;
            return shorter.Length >= 4 && longer.StartsWith(shorter, System.StringComparison.Ordinal);
        }

        /// <summary>"broad sword 1 1" → "Broad Sword 1-1": capitalized words, adjacent digit
        /// groups joined with a hyphen to match the usual callsign spelling.</summary>
        private static string Prettify(string normalized)
        {
            string[] tokens = normalized.Split(' ');
            StringBuilder builder = new StringBuilder(normalized.Length + 4);
            bool previousWasDigits = false;
            for (int i = 0; i < tokens.Length; i++)
            {
                string token = tokens[i];
                bool isDigits = token.Length > 0 && char.IsDigit(token[0]);

                if (builder.Length > 0)
                    builder.Append(isDigits && previousWasDigits ? '-' : ' ');

                if (isDigits)
                    builder.Append(token);
                else
                {
                    builder.Append(char.ToUpperInvariant(token[0]));
                    if (token.Length > 1)
                        builder.Append(token, 1, token.Length - 1);
                }

                previousWasDigits = isDigits;
            }

            return builder.ToString();
        }

        private static bool StartsWithSequence(string[] tokens, string[] sequence)
        {
            if (sequence.Length == 0 || sequence.Length > tokens.Length)
                return false;

            for (int i = 0; i < sequence.Length; i++)
            {
                if (tokens[i] != sequence[i])
                    return false;
            }

            return true;
        }

        private static VoiceIntentKind DetectKind(string text)
        {
            if(TaskCancelPolicy.Matches(text))return VoiceIntentKind.CancelTask;
            if (text.Length == 0)
                return VoiceIntentKind.Unknown;
            if(HasAny(text,"wheels up")&&!HasAny(text,"not airborne","not wheels up","when","how","enemy","hostile"))return VoiceIntentKind.ReportAirborne;
            // Weather and direct banter are conversation, even when a nearby word
            // happens to resemble a mission role or a flight instruction.
            if(RadioConversation.Casual(text))return VoiceIntentKind.Unknown;
            // Normalize only command wording, keeping the original transcript and
            // callsign parsing intact for conversation and diagnostics.
            text=text.Replace("don t ","do not ").Replace("didn t ","did not ").Replace("couldn t ","could not ");
            if(!HasAny(text,"do not send","don t send","do not brief","don t brief","no briefing","cancel")&&HasAny(text,"send targets","send the targets","send me targets","send me the targets","send target list","target brief","target briefing","cas brief","cas briefing","close air support brief","close air support briefing","cas details","talk me on","ready to copy targets","send the brief","send my targets"))return VoiceIntentKind.RequestCasBriefing;
            bool report=HasAny(text,"enemy","hostile","missiles","launches","taking fire","under fire","being attacked");
            bool request=HasAny(text,"request","requesting","give me","can i","can you","could you","i need","we need","need a","need an");

            FlightMissionRole ignoredRole;
            if (!RadioConversation.QuestionOrReport(text) && TryDetectMissionRole(text, out ignoredRole))
                return VoiceIntentKind.SetMissionRole;
            if(report&&!request)return VoiceIntentKind.Unknown;

            // Restore phrases must win over quiet phrases because "cancel radio quiet"
            // intentionally contains the word "quiet".
            if (HasAny(text,
                "resume calls", "resume callouts", "resume awacs", "restore calls", "restore callouts",
                "resume normal calls", "normal comms", "normal communications", "normal traffic", "radio normal",
                "cancel radio quiet", "cancel quiet comms", "terminate radio quiet",
                "bring back normal traffic", "back to normal traffic", "resume routine traffic",
                "do not go quiet", "do not stop calls"))
            {
                return VoiceIntentKind.RequestAwacsResume;
            }

            if (HasAny(text,
                "winchester", "win chester", "weapons dry", "out of weapons",
                "no weapons remaining", "out of ordnance", "out of ordinance"))
            {
                return VoiceIntentKind.DeclareWinchester;
            }

            if(PlayerRtbReportPolicy.Reason(text)!=PlayerRtbReason.None)return VoiceIntentKind.ReportReturnToBase;

            if (HasAny(text,
                "radio quiet", "quiet radio", "quiet comms", "quiet communications",
                "quiet awacs", "minimize calls", "minimise calls", "minimize awacs", "minimise awacs",
                "stop callouts", "stop awacs calls", "stop awacs callouts", "hold awacs calls",
                "silence awacs", "awacs silence", "go quiet",
                "emergency traffic only", "essential traffic only", "cut the chatter", "keep it quiet",
                "hold routine traffic", "less chatter", "only important calls", "hold nonessential traffic"))
            {
                return VoiceIntentKind.RequestAwacsQuiet;
            }

            if (HasAny(text,
                "say again", "say that again", "please repeat", "repeat please",
                "repeat your last", "repeat last", "repeat that", "repeat transmission",
                "come again", "repeat", "missed your last", "missed that", "did not catch that",
                "could not make that out"))
            {
                return VoiceIntentKind.RequestRepeatLast;
            }

            if (HasAny(text, "radio check", "comm check", "comms check", "mic check", "how do you read", "can you hear me", "are you receiving", "do you read me",
                "how copy", "how am i coming through", "how do i sound", "got a copy"))
                return VoiceIntentKind.RadioCheck;

            bool wantsHome = HasAny(text, "home", "base", "airfield", "airport", "field", "mother");
            if (HasAny(text, "rtb", "return to base", "returning to base", "bring me home", "get me home", "take me home", "directions home", "way home", "vector me back") &&
                !System.Text.RegularExpressions.Regex.IsMatch(text,@"\b(not returning|not rtb|not r t b|do not return|no longer (?:rtb|returning)|cancel (?:rtb|return))\b"))
                return VoiceIntentKind.RequestVectorHome;

            bool wantsVector = HasAny(text, "vector", "vectors", "directions", "bearing", "steer", "heading to", "intercept");
            if (wantsVector && HasAny(text, "to my assigned assist", "to the assigned assist", "to my current assist", "to assigned assist") &&
                !HasAny(text, "do not", "dont", "not", "never", "cancel", "no longer") &&
                !RadioConversation.QuestionOrReport(text))
                return VoiceIntentKind.RequestAssignedAssistVector;
            if (wantsVector && wantsHome)
                return VoiceIntentKind.RequestVectorHome;

            if (wantsVector && HasAny(text, "support", "secondary"))
                return VoiceIntentKind.RequestVectorGroundSupport;

            // "vector to objective" / "request objective" — the mission objective, as opposed
            // to "vector to target", which is the locked/nearest contact. A plural or an
            // explicit list word asks for the whole board instead of a vector.
            if (HasAny(text, "objective", "objectives"))
            {
                bool wantsList = HasAny(text, "list", "all", "current", "active", "available", "tasking", "status", "what") ||
                                 (IndexOfWord(text, "objectives") >= 0 && !wantsVector);
                return wantsList ? VoiceIntentKind.RequestObjectiveList : VoiceIntentKind.RequestVectorObjective;
            }

            // Observations of enemy launches are not requests for runway clearance.
            if (HasAny(text, "picture", "any hostiles", "any bandits", "anything on the scope", "anything out there", "what am i looking at"))
                return VoiceIntentKind.RequestPicture;

            if (HasAny(text, "missile", "missiles", "launches", "helicopter", "taking fire", "under fire") &&
                !HasAny(text, "request landing", "request takeoff", "request take off"))
                return VoiceIntentKind.Unknown;

            if(IsGroundSupportAcceptance(text)&&HasAny(text,"assist","help","support","broken arrow"))return VoiceIntentKind.AcceptSupportRequest;
            if(HasAny(text,"assist","help","support")&&
                (IsGroundSupportDecline(text)||HasAny(text,"are you inbound","who is inbound","is anyone inbound","is anybody inbound","anyone responding"))&&
                !HasAny(text,"request landing","requesting landing","request takeoff","requesting takeoff","request approach","requesting approach"))return VoiceIntentKind.Unknown;

            // A readiness report is not a request when the player explicitly says
            // they are not ready, or asks us not to issue departure clearance.
            bool negativeDeparture = System.Text.RegularExpressions.Regex.IsMatch(text,
                @"\b(?:(?:not ready (?:for|to)|not requesting|not cleared (?:for|to)|unable to|cannot|can t) (?:taxi|depart(?:ure)?|takeoff|take off|launch)|do not (?:clear|approve|authorize)(?: (?:me|us))?(?: for| to)? (?:taxi|depart(?:ure)?|takeoff|take off|launch)|cancel (?:my |the )?(?:departure|takeoff|take off|taxi|launch))\b");
            if (!negativeDeparture && !RadioConversation.QuestionOrReport(text) && HasAny(text, "takeoff", "take off", "departure", "ready to taxi", "ready for taxi", "request taxi", "requesting taxi", "request launch", "ready to depart", "ready for departure"))
                return VoiceIntentKind.RequestTakeoff;

            if (!RadioConversation.QuestionOrReport(text) && HasAny(text, "approach", "bring me in", "talk me in") && !HasAny(text, "landing", "land", "full stop", "recover", "recovery"))
                return VoiceIntentKind.RequestApproach;

            if (!RadioConversation.QuestionOrReport(text) && HasAny(text, "landing", "land", "inbound", "approach", "full stop", "downwind", "overhead", "recover", "recovery", "on final", "turning final", "short final"))
                return VoiceIntentKind.RequestLanding;

            if (wantsVector || HasAny(text, "target", "bandit", "cut off"))
                return VoiceIntentKind.RequestVector;

            if (HasAny(text, "picture", "bogey", "bogie", "dope", "contacts", "threats", "situation", "scope"))
                return VoiceIntentKind.RequestPicture;

            if (!RadioConversation.QuestionOrReport(text) && HasAny(text, "check in", "checking in", "checkin", "with you", "airborne", "on station", "onstation", "check me in", "checking back in"))
                return VoiceIntentKind.CheckIn;

            return VoiceIntentKind.Unknown;
        }

        private static bool TryDetectMissionRole(string text, out FlightMissionRole role)
        {
            role = FlightMissionRole.None;
            bool hasRoleContext = HasAny(text,
                "check in", "checking in", "mission", "role", "tasked", "tasking", "as fragged",
                "request", "requesting", "give me", "assign", "looking for", "need", "can i get", "can you", "send me", "got any");

            if (HasAny(text, "no mission", "mission general", "general mission", "mission multirole",
                "mission multi role", "cancel mission role", "clear mission role"))
            {
                role = FlightMissionRole.None;
                return true;
            }

            if (System.Text.RegularExpressions.Regex.IsMatch(text, @"\b(do not|don t|dont|not|never|stop)\s+(request|requesting|assign|assigning|give|send|need|want)\b"))
                return false;

            if (!hasRoleContext)
                return false;

            if (HasAny(text, "sead", "s e a d", "seed", "suppression of enemy air defenses",
                "suppression of enemy air defence"))
            {
                role = FlightMissionRole.Sead;
                return true;
            }

            if (HasAny(text, "cas", "c a s", "close air support"))
            {
                role = FlightMissionRole.Cas;
                return true;
            }

            if (HasAny(text, "cap", "c a p", "combat air patrol", "close air patrol"))
            {
                role = FlightMissionRole.Cap;
                return true;
            }

            if (HasAny(text,
                "maritime strike", "naval strike", "ship strike", "shipping strike",
                "anti ship", "anti shipping", "anti surface warfare", "asuw", "a s u w",
                "war at sea", "countersea", "counter sea", "ship attack", "attack ships",
                "ship hunter", "ship hunting"))
            {
                role = FlightMissionRole.MaritimeStrike;
                return true;
            }

            if (HasAny(text, "search and destroy", "search destroy", "seek and destroy"))
            {
                role = FlightMissionRole.SearchAndDestroy;
                return true;
            }

            if (HasAny(text,
                "strike", "interdiction", "air interdiction", "bomb", "bombing", "bomber",
                "bomb strike", "ground strike"))
            {
                role = FlightMissionRole.Strike;
                return true;
            }

            return false;
        }

        private static VoiceStation DetectStation(string text, string awacsCallsign)
        {
            int towerIndex = IndexOfWord(text, "tower");
            int namedApproach = TowerRadioNames.LeadingWordCount(text.Split(' '));
            if(namedApproach>0) return VoiceStation.Tower;
            int deckIndex = IndexOfWord(text, "deck");
            int carrierIndex = IndexOfWord(text, "carrier");
            if (deckIndex >= 0 && (towerIndex < 0 || deckIndex < towerIndex))
                towerIndex = deckIndex;
            if (carrierIndex >= 0 && (towerIndex < 0 || carrierIndex < towerIndex))
                towerIndex = carrierIndex;
            int awacsIndex = awacsCallsign.Length > 0 ? IndexOfWord(text, awacsCallsign) : -1;
            if (awacsIndex < 0)
                awacsIndex = IndexOfWord(text, "awacs");

            if (towerIndex >= 0 && (awacsIndex < 0 || towerIndex < awacsIndex))
                return VoiceStation.Tower;

            if (awacsIndex >= 0)
                return VoiceStation.Awacs;

            return VoiceStation.Unspecified;
        }

        private static bool HasAny(string text, params string[] needles)
        {
            for (int i = 0; i < needles.Length; i++)
            {
                if (IndexOfWord(text, needles[i]) >= 0)
                    return true;
            }

            return false;
        }

    }
}
