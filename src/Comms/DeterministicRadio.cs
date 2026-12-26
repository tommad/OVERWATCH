using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Overwatch.Speech;

namespace Overwatch.Comms
{
    internal sealed class RadioCommandContext
    {
        internal RadioNet Net;
        internal string Player, Controller, Tower;
        internal string ArrivalField, PreviousArrivalController;
        internal IEnumerable<string> Support = Array.Empty<string>();
        internal IEnumerable<string> Ships = Array.Empty<string>();
        internal IEnumerable<string> Resupply = Array.Empty<string>();
        internal IEnumerable<string> Friendlies = Array.Empty<string>();
        internal IEnumerable<string> LostFriendlies = Array.Empty<string>();
        internal IEnumerable<string> OtherFlights = Array.Empty<string>();
        internal IEnumerable<string> Objectives = Array.Empty<string>();
        internal IEnumerable<string> Tracks = Array.Empty<string>();
        internal bool CheckInExpected, ConfirmCheckIn, ConfirmCas, ConfirmTasking, TowerReady, Grounded, CounterBattery, BrokenArrow;
        internal bool VerticalCapable, CanRecover;
        internal bool OnRunway, HasMayday, AssignedNaval;
        internal bool CasualAvailable = true;
        internal bool RecoveryFieldUsable = true, StrikeOffer;
        internal bool CopyExpected, ConfirmDepartureMode;
        internal bool RepeatExpected, ConfirmDeparture;
        internal bool HasSelectedContact;
        internal bool RecentNavalExchange, RecentGroundExchange;
        internal string LastHeardSupport, ResupplyAssigned;
        internal string BrokenArrowCallsign, Assigned;
        internal string CounterBatteryOffer;
        internal bool HasAssignment;
        internal bool DedicatedAir;
    }

    internal readonly struct RadioCommandDecision
    {
        internal readonly string Action, Family, Words, Target;
        internal RadioCommandDecision(string action, string family = null, string words = null, string target = null)
        { Action = action; Family = family; Words = words; Target = target; }
    }

    // Only understood requests enter the shared action path. Intent recognition does
    // not make a clearance valid, reserve a multiplayer task or manufacture a target.
    internal static class DeterministicRadio
    {
        const string Assist = @"\b(assist|help|support|respond|responding)\b";
        const string Request = @"\b(request(?:ing)?|ready|need|want|permission|clearance|can (?:i|we)|could (?:i|we)|give me|send me|assign me|task me|put me|i d like|please)\b";
        const string Vector = @"\b(vectors?|directions?|heading|bearings?|steer|point me|guide me|bring me|take me|way home|which (?:way|direction)|where (?:is|s|are|(?:should|do) (?:i|we) go)|send me toward|how (?:far|do i get)|talk me toward(?:s)?)\b";
        const string Negative = @"\b(not|never|do not|don t|dont|didn t|won t|no longer)\b";
        const string Number = @"(?:[0-9]+|zero|oh|one|two|three|four|five|six|seven|eight|nine|niner|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|thirty|forty|fifty|sixty)";
        const string UnitStem = @"(?:anvil|hammer|bison|ranger|sentinel|sentinal|nomad|hunter|ghost|spartan|packhorse|pathfinder|texaco|arsenal|wrench|puffer|albacore|mako|kraken|shard|flounder)";
        const string FlightStem = @"(?:falcon|viper|wizard|cujo|hawk|hawg|striker|raptor|eagle|broadsword|broad sword|lawnmower|solo|dominican papi)";
        const string Unknown = "unavailable";
        static readonly RadioCommandDecision Ignore = new RadioCommandDecision("ignore");
        static readonly RadioCommandDecision Clarify = new RadioCommandDecision("clarify");
        static readonly RadioCommandDecision Unavailable = new RadioCommandDecision(Unknown);
        static bool Has(string text, string pattern) => Regex.IsMatch(text, pattern, RegexOptions.CultureInvariant);
        static RadioCommandDecision Reply(string family, string words, string target = null) => new RadioCommandDecision("acknowledge", family, words, target);

        internal static RadioCommandDecision Decide(string raw, RadioCommandContext context)
        {
            if (context.DedicatedAir) return new RadioCommandDecision("human_radio");
            if (context.Net == RadioNet.Air) return Unavailable;
            if (context.Net != RadioNet.Command && context.Net != RadioNet.Tower && context.Net != RadioNet.Tactical) return Ignore;
            if (string.IsNullOrWhiteSpace(raw) || raw.TrimStart().StartsWith("[", StringComparison.Ordinal) ||
                !SpeechTranscriptFilter.HasWords(raw)) return Ignore;

            var support = context.Support.ToArray();
            string text = RadioTranscriptRecovery.Correct(RadioConversation.RepairWording(raw), context.Player,
                support, out _, allowFuzzyStem: false);
            string original = SpeechText.Normalize(text);
            string n = RadioPhraseRepairs.Repair(text, context, support);
            if (n != original) text = n;
            string controller = SpeechText.Normalize(context.Controller);
            bool tower = context.Net == RadioNet.Tower;
            bool command = context.Net == RadioNet.Command;
            bool fieldVisual = tower && IsFieldVisualReport(n, context.Tower, context.ArrivalField);
            var legacy = VoiceIntentParser.Parse(text, context.Controller, context.Player);
            bool over = legacy.Station == VoiceStation.Awacs;
            bool towerAddress = legacy.Station == VoiceStation.Tower;
            bool handoff = Has(n, @"\b(contact(?:ing)?|switch(?:ing)?|call|going over|changing over)\b.*\b(overwatch|command|tower|approach|departure)\b") ||
                Has(n, @"\b(overwatch command good day|over to overwatch)\b");
            string help = ExpandedDialoguePolicy.Help(text);
            if (over && tower && !handoff && help == null && !Has(n, @"\b" + Regex.Escape(controller) + @"\b.*\b(tower|approach)\b")) return Ignore;
            if (handoff && tower && Has(n, @"\b" + Regex.Escape(controller) + @"\b.*\b(?:on|over to) (?:tower|local tower|tactical|air to air)\b")) return Clarify;
            if (towerAddress && !tower && !over && !(command && help != null)) return Ignore;
            if (!command && over && !tower) return Ignore;
            if (Has(n, @"^(command|dispatch|engineer|recon|logistics|rescue)\b")) return Unavailable;
            if (Has(n, @"\b(tower|approach)\s+(?:overwatch|awacs)\b|\b(?:overwatch|awacs)\s+(?:tower|approach)\b")) return Clarify;
            if (Has(n, @"\b(said|says|heard|quoted|quoting|test phrase|practice|exercise|simulated|hypothetical|what if|it means|what does)\b") ||
                Has(n, @"\btesting\b") && !Has(n, @"\btesting (?:my mic|comms)\b"))
                return Ignore;
            if (Has(n, @"\b(nuke|nukes|nuclear)\b") && Has(n, @"\b(authoriz(?:e|ation)|clearance|request|deploy|release|strike)\b"))
                return Unavailable;
            if (Has(n, @"\b(another|other|enemy|hostile) (?:pilot|aircraft|flight|plane)\b.*\b(mayday|emergency|eject|going down)\b")) return Ignore;
            if (Has(n, @"\b(?:request|requesting) (?:a )?(?:different|new) callsign\b|\b(?:change|rename) (?:my |our )?callsign\b"))
                return Unavailable;
            if (Has(n, @"\b(?:switch|tune|monitor|change my transmit|put me on)\b.*\b(?:channel|frequency|net|command|tactical|tower|air to air)\b") &&
                !handoff && help == null)
                return Unavailable;
            if (Has(n, @"\b(?:startup|start up|pushback|push back|touch and go|stop and go|formation departure|alternate runway|backtrack|taxi route|taxi directions|taxi to parking|parking spot|noncompatible aircraft|overhead arrival|overhead break|recover this type|barely hear approach)\b"))
                return Unavailable;
            if (Has(n, @"\b(?:repeat|say again)\b.*\b(only|just|bearing|runway|track number|announcement)\b"))
                return Unavailable;
            if (Has(n, @"\b(?:what|which) frequency (?:are|am|is)\b|\b(?:how|which way) (?:do|should|can) (?:i|we) (?:get|taxi|go) to (?:the )?(?:active )?runway\b"))
                return Unavailable;

            bool identified = VoiceIntentParser.ContainsSpokenCallsign(text, context.Player);
            if (context.OtherFlights.Any(name => VoiceIntentParser.ContainsSpokenCallsign(text, name)))
                return over || towerAddress || identified ? Clarify : Ignore;
            foreach (Match flight in Regex.Matches(n, @"\b" + FlightStem + @"(?: " + Number + @"){1,4}\b"))
                if (!VoiceIntentParser.ContainsSpokenCallsign(flight.Value, context.Player))
                    return over || towerAddress || identified ? Clarify : Ignore;
            if (Has(n, @"\bthis is\b") && !identified && !Has(n, @"\bunassigned aircraft\b")) return Clarify;
            if (tower && !handoff)
            {
                string namedTower = TowerRadioNames.SpeakerInOpening(n);
                bool arrivalReport = namedTower != null && fieldVisual && !context.Grounded && context.ArrivalField != null &&
                    (TowerRadioNames.Mentions(namedTower, context.ArrivalField) || context.PreviousArrivalController != null &&
                        TowerRadioNames.Mentions(namedTower, context.PreviousArrivalController));
                if (namedTower != null && !string.IsNullOrWhiteSpace(context.Tower) &&
                    !TowerRadioNames.Mentions(namedTower, context.Tower) && !arrivalReport)
                    return Clarify;
            }
            // Do not invent an address after a comma-delimited, unknown radio recipient.
            if (!over && !towerAddress && !identified && Has(n, @"^[a-z]+(?: [a-z]+){0,2} " + Number +
                @" (?:request|requesting|mayday|ready|checking)\b") && !Has(n, "^" + UnitStem + @"\b")) return Ignore;

            string opening = (tower ? "Tower" : context.Controller) + ", " + context.Player + ", ";
            RadioCommandDecision Run(string family, string words, string target = null) =>
                new RadioCommandDecision("execute", family, opening + words, target);
            RadioCommandDecision Say(string family, string words) => Reply(family, opening + words);

            if (Has(n, @"\b(?:disregard|stand down|terminate|withdraw)\b.*\b(?:my|our)\b.*\b(?:distress(?: call| declaration)?|emergency|mayday)\b"))
                return command && context.HasMayday && !Has(n, Negative) ? Run("mayday_cancel", "cancel my Mayday") : Ignore;
            if (Has(n, @"\b(disregard|withdraw)\b")) return Unavailable;
            if (Has(n, @"\b(do not|don t|dont|never) (?:cancel|declare|request|clear|send|assign|accept|turn|switch|issue|go)\b"))
                return Ignore;
            if (!tower && Has(n, @"\b(pan pan|cancelled his mayday|canceled his mayday|cancelled her mayday|canceled her mayday)\b")) return Ignore;
            bool distress = Has(n, @"\b(?:mayday|may day|pan pan|declaring an emergency|declare an emergency|emergency (?:landing|arrival|approach|aircraft|recovery|help)|inbound with an emergency|(?:i|we) have an emergency|ejecting ejecting)\b") ||
                Has(n, @"\b(?:i am|i m|we are|we re) (?:ejecting|punching out)\b") ||
                Has(n, @"\b(?:i|we) (?:can t|cannot) control (?:this|my|our|the) (?:aircraft|plane) emergency\b") ||
                tower && Has(n, @"\brequest(?:ing)? priority landing\b") && Has(n, @"\b(?:critically low fuel|engine fire|lost (?:an )?engine)\b");
            if (distress && Has(n, @"\bhow (?:do|can|should) (?:i|we)\b") && !Has(n, @"\bmayday mayday\b")) return Clarify;
            if ((PlayerRecoveryPolicy.Cancel(n) || Has(n, @"\b(?:mayday (?:cancelled|canceled|over)|cancel the emergency status for me)\b")) && !tower)
                return command && context.HasMayday && !Has(n, @"\b" + UnitStem + @"\b") ? Run("mayday_cancel", "cancel my Mayday") : Ignore;
            if (distress)
            {
                if (!command && !tower) return Ignore;
                if (Has(n, @"^" + UnitStem + " " + Number + @"\b")) return Ignore;
                if (Has(n, Negative + @"|\b(?:what is|how (?:do|can) (?:i|we)|should (?:i|we)|can (?:i|we) cancel|did (?:you|they)|no mayday|cancel (?:my |the )?(?:mayday|emergency))\b"))
                    return Clarify;
                bool terminal = Has(n, @"\b(ejecting|punching out|going down|lost control)\b");
                return Run(tower ? "tower_emergency_arrival" : "mayday", terminal ? "Mayday, ejecting" : "Mayday, declaring an emergency");
            }
            if (help != null)
            {
                if (tower) return Say("tower_help", text);
                if (command)
                {
                    string family = help == "dialogue/help" ? "help_general" : "help_" + help.Substring("dialogue/help-".Length);
                    return Say(ExpandedDialoguePolicy.CancellationHelp(n) ? "help_cancel" : family, text);
                }
            }
            if ((tower || command) && (context.RepeatExpected || tower && towerAddress || command && over) &&
                !Has(n, @"\b(?:do not|don t|never|not asking)\b") && Repeat(n))
                return Run(tower ? "tower_repeat" : "repeat_last", "say again");
            if (command && context.Assigned != null &&
                Has(n, @"\b(?:drop|cancel|release) my (?:current |assigned )?assist and take\b") && !Has(n, Negative))
            {
                var replacement = support.Where(name => VoiceIntentParser.ContainsSpokenCallsign(text, name))
                    .Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
                if (replacement.Length == 1 && replacement[0] != context.Assigned &&
                    Regex.Matches(n, @"\b" + UnitStem + " " + Number + @"\b").Count == 1)
                    return Run("assist_switch", replacement[0] + ", inbound to assist", replacement[0]);
                return Clarify;
            }
            if (Has(n, @"\b(cancel|abort|drop)\b.*\b(and|then)\b.*\b(request|give me|need|send|take|assist)\b|\b(request land(?:ing)?|request takeoff)\b.*\b(and|then)\b"))
                return Clarify;
            if (Has(n, @"\b(winchester|out of weapons)\b") && Has(n, @"\b(rtb|returning to base|heading home)\b"))
                return Clarify;
            if (Has(n, @"\b(what number am i|(?:who|how many) (?:is |are )?(?:ahead|before)|where am i in (?:line|sequence)|what is (?:my|the) (?:slot|sequence))\b"))
                return Unavailable;

            if (tower)
            {
                string readbackText = TowerReadbackPhrases.Canonical(text, context.Controller);
                var readback = TowerAcknowledgement.Instruction(SpeechText.Normalize(readbackText));
                if (readback != null && !Has(n, @"\b(request(?:ing)?|ready|did|confirm|verify|am i|are we|can|could|would|not|unable)\b"))
                    return new RadioCommandDecision("readback", "tower_readback_" + readback,
                        VoiceIntentParser.ContainsSpokenCallsign(readbackText, context.Player) ? readbackText : readbackText + ", " + context.Player);
                if (!context.Grounded && (Has(n, @"\b(?:going (?:around|round)|waving off|missed approach)\b") &&
                    Has(n, @"\bnot landing this pass\b") || Has(n, @"\bcopy wave off\b")))
                    return Say("tower_report_go_around", "going around");
                if (context.Grounded && !context.OnRunway && Has(n, @"\bi m no longer on the runway\b"))
                    return Say("tower_report_vacated", "runway vacated");
                if (!context.Grounded && Has(n, @"\b(?:i|we) never got (?:my|our) call ?sign\b") &&
                    !Has(n, @"\b(?:new|different|already assigned|do not|don t)\b"))
                    return Run("callsign_delivery_airborne", "requesting a callsign");
                if (Has(n, Negative)) return Ignore;
                if (context.ConfirmDepartureMode && context.Grounded && TowerDepartureModePolicy.TryReply(n, out var departureMode))
                    return Run("tower_departure_mode", "request departure", departureMode.ToString());
                if (context.ConfirmDeparture && context.Grounded &&
                    Has(n, @"^(?:affirmative|affirm|correct|yes)(?: tower)?$"))
                    return Run("tower_departure_request", "ready for departure");
                if (PlayerClearanceRequest.Matches(n) || Has(n, @"\b(?:need|assign|a sign|give me|ask(?:ing)? for|get) (?:me )?(?:a |an |my )?(?:(?:flight )?call ?sign|(?:radio )?identifier)\b|\b(?:initial radio assignment|callsign delivery|what callsign am i supposed to use|never got my call ?sign|airborne with no call ?sign|haven t been assigned an identifier|unassigned on the apron ready to get my clearance)\b") ||
                    Has(n, @"\btook off before checking in\b.*\bwhat should i call myself\b"))
                    return Run(context.Grounded ? "callsign_delivery" : "callsign_delivery_airborne", "requesting a callsign");
                if (Has(n, Assist + @"|\b(rearm|refuelling|refueling|winchester)\b")) return Ignore;
                if (Has(n, @"\b(what runway|which runway|cancel|abort|weather|wind (?:check|direction)|traffic in sight)\b")) return Unavailable;
                if (legacy.Kind == VoiceIntentKind.RadioCheck || RadioCheck(n))
                    return Say("tower_radio_check", "radio check");
                if (legacy.Kind == VoiceIntentKind.RequestRepeatLast || Repeat(n) && (towerAddress || context.RepeatExpected)) return Run("tower_repeat", "say again");
                if (PlayerDialoguePolicy.Courtesy(text, context.Player)) return Reply("courtesy_ack", null);
                string procedureWords = Regex.Replace(n, @"\bcarrier control\b", "");
                if ((Has(procedureWords, @"\b(vertical(?:ly)?|vtol|pad|deck|carrier|aboard the ship)\b") ||
                    Has(n, @"\bcarrier control\b") && Has(procedureWords, @"\b(launch|recover(?:y)?)\b")) &&
                    Has(n, @"\b(depart(?:ure)?|launch|take ?off|land(?:ing)?|recover(?:y)?|arrival|lift off|inbound)\b") && (Has(n, Request) || Has(n, @"\binbound\b")))
                {
                    if (!context.VerticalCapable && Has(n, @"\b(vertical(?:ly)?|vtol|pad)\b")) return Unavailable;
                    bool landing = Has(n, @"\b(land(?:ing)?|recover(?:y)?|arrival|inbound)\b");
                    string deck = Has(n, @"\b(deck|carrier|aboard the ship)\b") ? " carrier deck" : "";
                    return Run("tower_vertical_and_deck", (landing ? "request vertical landing" : "request vertical takeoff") + deck);
                }
                if (Has(n, @"\b(ready for taxi|ready to taxi|request(?:ing)? taxi|ready to (?:depart|launch|move out)|can i get airborne|ready for (?:departure|take ?off|launch)|(?:request(?:ing)?|permission for|clearance for) (?:a )?(?:take ?off|departure|launch)|(?:request(?:ing)?|ready for) lineup|request line up)\b") ||
                    Has(n, Request) && Has(n, @"\b(taxi out|depart|take ?off)\b"))
                {
                    if (!context.Grounded || !identified && !towerAddress && Has(n, @"^(?:(?:i m|we re) )?ready (?:for|to) taxi(?: please)?$"))
                        return new RadioCommandDecision("clarify", "tower_departure_request");
                    return Run("tower_departure_request", "ready for departure");
                }
                if (Has(n, @"^(?:ready|ready now|ready to copy|ready when you are|affirmative ready|go ahead i m set)(?: " + FlightStem + @"(?: " + Number + @"){1,4})?$") ||
                    context.TowerReady && Has(n, @"\b(?:on final|next instruction|ready now)\b") && Has(n, @"\bready\b"))
                    return context.TowerReady ? Run("tower_followup_ready", "ready on final") : Ignore;
                if (fieldVisual)
                    return Say("tower_report_visual", "field in sight");
                if (Has(n, @"\b(going (?:around|round)|go around|waving off|wave off|missed approach|breaking off (?:the|this) approach|pulling out and trying again|aborting this approach)\b"))
                {
                    if (Has(n, @"\b(refuse|reject|decline)\b") || context.Grounded) return Clarify;
                    return Say("tower_report_go_around", "going around");
                }
                if (Has(n, @"\b(runway vacated|vacated (?:the )?runway|off (?:the )?(?:runway|strip)|off onto the taxiway|vacated at the exit|exited the runway|runway clear behind me|clear of (?:the )?(?:active )?(?:runway|strip)|(?:turned|exited) off the runway)\b"))
                    return context.Grounded && !context.OnRunway ? Say("tower_report_vacated", "runway vacated") : Ignore;
                if ((PlayerDialoguePolicy.ReportTouchdown(text) && !Has(n, @"\bneed to get on the ground\b")) ||
                    Has(n, @"\b(i ve landed|we ve landed|i already landed|made it down safely|safely down|landing complete|aircraft down on the runway|wheels down on (?:the )?runway)\b|^on deck$"))
                    return context.Grounded ? Say("tower_report_touchdown", "touchdown") : Ignore;
                if (PlayerDialoguePolicy.ReportAirborne(text) || Has(n, @"\b(off the ground|clear of the ground|in the air now|lifted off|off the deck)\b"))
                    return context.Grounded ? Ignore : Say("tower_report_airborne", "wheels up");
                if (!context.Grounded && Has(n, @"\b(?:i m|we re) heading your way for recovery\b"))
                    return Run("tower_approach_request", "request approach inbound");
                if ((!context.Grounded && Has(n, @"\binbound to land\b") && !Has(n, @"\b(?:clear(?:ed|ance)?|request(?:ing)?|permission)\b") ||
                    Has(n, @"\b(inbound|coming in from|request(?:ing)? (?:an? )?(?:approach|arrival)|talk me in|bring me in(?:to)?|request instructions for arrival|set me up for an approach|can i get another approach)\b|\bi d like an approach\b") && !Has(n, @"\b(landing|land|full stop|final|recovery|recover)\b"))
                    && !Has(n, @"\b(?:he|she|they|traffic|the other guy|other aircraft) (?:is |are )?inbound\b"))
                    return Run("tower_approach_request", "request approach " + Regex.Replace(TowerRadioNames.DestinationWords(n), @"\binbound to land\b", "inbound"));
                if ((Has(n, @"\b(land|landing|full stop|recovery|recover|put it down)\b") && Has(n, Request)) ||
                    Has(n, @"\b(?:inbound|downwind|on final|turning final) for (?:a )?(?:landing|full stop)\b|\b(coming in to land|can you clear me for landing|need to get on the ground)\b"))
                    return Run("tower_landing_request", "request landing " + TowerRadioNames.DestinationWords(n));
                return towerAddress || identified ? Clarify : Unavailable;
            }

            string[] ships = context.Ships.Where(s => VoiceIntentParser.ContainsSpokenCallsign(text, s)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            string[] targets = support.Where(s => VoiceIntentParser.ContainsSpokenCallsign(text, s)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (targets.Length > 1 || ships.Length > 1 || Regex.Matches(n, @"\b" + UnitStem + " " + Number + @"\b").Count > 1)
                return Clarify;
            string ship = ships.FirstOrDefault(), target = targets.FirstOrDefault() ?? ship;
            bool named = Has(n, @"\b" + UnitStem + @"\b") || target != null;
            bool direct = target != null && !over && !towerAddress &&
                (RadioConversation.StartsWithCallsign(text, target) || ship != null || Has(n, @"\b(help you|assist you|get to you|your request)\b")) &&
                !Has(n, @"\bhas my support\b");
            if (command && named && !Has(n, Negative) && Has(n, @"\b(?:still (?:there|active|with us|operational)|status|what happened to|any word from)\b"))
            {
                var lost = context.LostFriendlies.Where(name => VoiceIntentParser.ContainsSpokenCallsign(text, name))
                    .Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
                if (lost.Length == 1) return Reply("friendly_status", opening + lost[0] + ", status report", lost[0]);
                if (lost.Length > 1) return Clarify;
            }
            if (command && context.ResupplyAssigned != null && (!named || ship == context.ResupplyAssigned) &&
                Has(n, @"\b(?:resupply status|still waiting for supplies|still have a resupply task|has delivery been confirmed)\b"))
                return Say("resupply_status", "resupply task status");
            if (command && context.ResupplyAssigned != null &&
                (ship == context.ResupplyAssigned || Has(n, @"\b(resupply|resupplying|supply run|supply ship)\b")) &&
                (Has(n, Vector) || Has(n, @"\b(locate|point me)\b")))
            {
                if (named && ship != context.ResupplyAssigned) return Clarify;
                return Run("resupply_vector", "vector to my resupply ship");
            }
            if (context.Net == RadioNet.Tactical && !direct &&
                Has(n, @"^" + UnitStem + " " + Number + @"\b") && Has(n, @"\b(status|radio check|are you okay)\b"))
                return Unavailable;
            if (context.Net == RadioNet.Tactical && !direct && !named && context.RecentNavalExchange &&
                context.AssignedNaval && context.Assigned != null && context.ResupplyAssigned == null)
            {
                string receiver = context.Assigned;
                if (legacy.Kind == VoiceIntentKind.RadioCheck || RadioCheck(n))
                    return Reply("ship_radio_check", receiver + ", radio check", receiver);
                if (Has(n, @"^(?:are you okay|what s your condition|can you give me your status|status report)$"))
                    return Reply("ship_status_direct", receiver + ", status report", receiver);
            }
            if (!command && !direct) return Ignore;
            if (command && !named && Has(n, @"\b(?:last (?:caller|crew|requester|unit|call|assist request)|that one|that request|the last request|unit that just called|crew that just asked|(?:request|support call) you just (?:relayed|mentioned))\b") &&
                Has(n, @"\b(?:take|accept|help|assist|respond|inbound|give me that support call|i m on my way)\b") &&
                !Has(n, Vector + @"|\b(?:who|maybe|might|if|not sure|which)\b") && !Has(n, Negative))
            {
                return context.LastHeardSupport != null && support.Contains(context.LastHeardSupport, StringComparer.OrdinalIgnoreCase)
                    ? Run("assist_accept_last", context.LastHeardSupport + ", inbound to assist", context.LastHeardSupport)
                    : Clarify;
            }
            if (Has(n, @"\b(who|is anyone|is anybody|are you|is .* (?:inbound|responding))\b.*\b(assist|support|help|responding|inbound)\b"))
                return Unavailable;
            if (Has(n, @"\b(?:maybe|might|not sure|if i can|if we can)\b") && Has(n, Assist)) return Clarify;
            if (Has(n, @"\b(?:was|were|not) (?:inbound|responding|coming|assisting)\b")) return Ignore;
            if (Has(n, @"\b(request(?:ing)?|i ll|i will|can|taking|take|bring(?:ing)?|inbound|en route|on my way|delivering|assign me|task me|give me|responding)\b") &&
                Has(n, @"\b(resupply|re supply|supplies|supply (?:drop|run)|logistics (?:call|request))\b") && !Has(n, @"\b(delivered|drop complete|where|which|status)\b"))
            {
                if (ship == null || !command) return Clarify;
                if (!context.Resupply.Contains(ship, StringComparer.OrdinalIgnoreCase)) return Unavailable;
                bool directSupply = !over && (RadioConversation.StartsWithCallsign(text, ship) || Has(n, @"\b(your logistics call|your resupply|you requested)\b"));
                return Run(directSupply ? "resupply_accept" : "resupply_accept_overwatch", ship + ", en route to resupply", ship);
            }
            if (Has(n, @"\b(negative|unable|unavailable|declin(?:e|ing)|cannot|can t|not available|not able to get to you|have to pass|pass on|(?:somebody|someone) else will (?:have|need))\b") && (named || Has(n, Assist)) &&
                !Has(n, @"\b(?:counter ?battery|broken arrow|unable to continue your support task|how (?:do|can|should) i)\b"))
            {
                if (target == null) return Clarify;
                if (!targets.Contains(target)) return Unavailable;
                return Run(ship != null ? "ship_assist_decline" : direct ? "ground_assist_decline" : "assist_decline",
                    target + ", unable to assist", target);
            }
            if (command && !named && context.CounterBattery &&
                Has(n, @"^(?:(?:overwatch|awacs) )?(?:i m not taking that counter battery (?:job|task)|stop the counter battery task for me)$"))
                return Run("counterbattery_cancel", "cancel counter battery");
            if (command && !named && context.BrokenArrow &&
                Has(n, @"^(?:(?:overwatch|awacs) )?(?:unable to continue the emergency assist|i can no longer support that broken arrow call)$"))
                return Run("broken_arrow_cancel", "cancel my Broken Arrow assignment");
            if (command && !named && context.StrikeOffer &&
                Has(n, @"^(?:(?:overwatch|awacs) )?i m not available for that strike(?: opportunity)?$"))
                return Run("strike_offer_decline", "decline strike opportunity");
            if (Has(n, Negative)) return Ignore;
            if (command && !named && context.Assigned != null && context.RecentGroundExchange &&
                Has(n, @"^(?:still inbound|still en route|already en route|continuing assist|en route to your request)$"))
                return Reply("assist_confirm_same", opening + context.Assigned + ", inbound to assist", context.Assigned);
            if (command && target != null && target == context.Assigned && Has(n, @"\bi m coming\b") &&
                !Has(n, @"\b(?:if|maybe|might|was|what|am i)\b"))
                return Reply("assist_confirm_same", opening + target + ", inbound to assist", target);
            if (Has(n, @"\b(switch (?:me )?|reassign me|change my|assign me|still (?:inbound|en route|coming)|inbound|en route|enroute|i can|i ll|i will|available to|ready to|on my way|coming to|responding|diverting|continuing|accept(?:ing)?|taking|i ve got your request|i have that assist|support is on the way that s me)\b") &&
                (Has(n, Assist) || named && Has(n, @"\b(inbound|en route|responding|on my way|still coming|take (?:the|your|that|" + UnitStem + @")|i ve got your request|handle that call)\b")) &&
                !Has(n, @"\b(?:broken arrow|counter ?battery|artillery support offer|emergency assist|how do i|how can i|how should i|(?:assign me|task me) (?:cas|to support friendly ground units))\b"))
            {
                if (!command || target == null) return named && Has(n, @"\b" + UnitStem + " " + Number + @"\b") ? Unavailable : Clarify;
                if (!targets.Contains(target)) return Unavailable;
                bool continuing = Has(n, @"\b(still|already|continuing|confirm i m|confirmed en route|i ve got your request|i have that assist)\b");
                string family = Has(n, @"\b(?:switch|reassign|change my|instead)\b") ? "assist_switch" :
                    continuing ? (direct && ship == null ? "ground_assist_confirm" : "assist_confirm_same") :
                    ship != null && direct ? "ship_assist_accept" : direct ? "ground_assist_accept" : "assist_accept";
                return continuing ? (target == context.Assigned ? Reply(family, opening + target + ", inbound to assist", target) : Clarify)
                    : Run(family, target + ", inbound to assist", target);
            }
            if (ship != null && direct)
            {
                if (legacy.Kind == VoiceIntentKind.RadioCheck || RadioCheck(n) || Has(n, @"\b(radio check|do you copy|how do you read me|can you hear me)\b")) return Reply("ship_radio_check", ship + ", radio check", ship);
                if (Has(n, @"\b(status|sitrep|situation report|are you okay|your condition|how are you doing|are you still operational|how are things aboard|your situation|still with us)\b|^how s " + UnitStem + " " + Number + "$"))
                    return Reply("ship_status_direct", ship + ", status report", ship);
                if (Has(n, @"\b(cancel(?:ling)?|abort(?:ing)?|drop|terminate|release me|unable to continue)\b.*\b(assist|task|assignment|support|request)\b"))
                    return ship == context.Assigned ? Run("ship_cancel", ship + ", cancel my assist", ship) : Clarify;
                if (Has(n, @"\b(?:my|our) assigned contacts\b"))
                    return ship == context.Assigned ? new RadioCommandDecision("execute", "ship_brief", ship + ", send targets", ship) : Unavailable;
                if (Has(n, Vector)) return ship == context.Assigned ? new RadioCommandDecision("execute", "ship_vector", ship + ", request vector", ship) : Unavailable;
                if (Has(n, @"\b(picture|contacts|scope|threats showing|tracking right now|what do you see out there)\b")) return ship == context.Assigned ? new RadioCommandDecision("execute", "ship_picture", ship + ", request picture", ship) : Unavailable;
                if (Has(n, @"\b(brief|briefing|targets)\b")) return ship == context.Assigned ? new RadioCommandDecision("execute", "ship_brief", ship + ", send targets", ship) : Unavailable;
                return Unavailable;
            }
            if (!command) return Ignore;
            if (context.AssignedNaval && context.Assigned != null && !named && !over &&
                Has(n, @"\b(?:drop my naval assist|release me from your request|unable to continue your support task)\b"))
                return Run("ship_cancel", context.Assigned + ", cancel my assist", context.Assigned);
            if (context.AssignedNaval && context.Assigned != null && context.ResupplyAssigned == null && !named && !over)
            {
                if (Has(n, @"\b(?:your ship|around your ship)\b") && Has(n, @"\b(?:picture|contacts|scope)\b"))
                    return new RadioCommandDecision("execute", "ship_picture", context.Assigned + ", request picture", context.Assigned);
                if (Has(n, Vector) && Has(n, @"\b(?:your marked target|your request)\b"))
                    return new RadioCommandDecision("execute", "ship_vector", context.Assigned + ", request vector", context.Assigned);
                if (context.RecentNavalExchange)
                {
                    if (Has(n, @"^(?:please )?(?:cancel|abort) my (?:assignment|assist)(?: please)?$"))
                        return Run("ship_cancel", context.Assigned + ", cancel my assist", context.Assigned);
                    if (Has(n, @"\b(?:brief|send targets|target details|talk me on to the assignment|contacts from your request|ready to copy your targets)\b"))
                        return new RadioCommandDecision("execute", "ship_brief", context.Assigned + ", send targets", context.Assigned);
                    if (Has(n, Vector) && !Has(n, @"\b(home|airfield|runway|last request|resupply|objective|ready)\b") &&
                        Has(n, @"\b(?:assignment|assigned contact|your request|my position|to the task)\b|^request vector$"))
                        return new RadioCommandDecision("execute", "ship_vector", context.Assigned + ", request vector", context.Assigned);
                    if (Has(n, @"\b(?:request (?:a )?picture|update the contact picture|what contacts do you have|what s on your scope|any threats showing|what are you tracking right now|any bandits on scope)\b"))
                        return new RadioCommandDecision("execute", "ship_picture", context.Assigned + ", request picture", context.Assigned);
                    if (RadioCheck(n) || Has(n, @"^(?:radio check|how do you read|do you have me loud and clear)$"))
                        return Reply("ship_radio_check", context.Assigned + ", radio check", context.Assigned);
                    if (Has(n, @"^(?:are you okay|what s your condition|can you give me your status|status report)$"))
                        return Reply("ship_status_direct", context.Assigned + ", status report", context.Assigned);
                }
            }
            if (context.Assigned != null && named && target != null && target != context.Assigned &&
                Has(n, @"\b(?:i ll take\b.*\binstead|move me over|rather than my current unit)\b") && targets.Contains(target))
                return Run("assist_switch", target + ", inbound to assist", target);
            if (Has(n, @"\b(counter ?battery|firing position|artillery search|artillery support offer)\b") ||
                context.CounterBattery && Has(n, @"\b(confirmed location|still looking for the artillery|site confirmed|artillery support task)\b"))
            {
                if (Has(n, @"\b(cancel|abort|drop|stand down|terminate|release me|unable to take)\b")) return Run("counterbattery_cancel", "cancel counter battery");
                if (Has(n, @"\b(update|status|progress|found|located|any news|any word|how s|confirmed|still looking|where are we)\b"))
                    return context.CounterBattery ? Say("counterbattery_status", "counter battery status") : Unavailable;
                if (!named && context.CounterBatteryOffer != null &&
                    Has(n, @"\b(?:taking the artillery support offer|take the counter battery offer|counter battery tasking)$"))
                    return Run("counterbattery_accept", context.CounterBatteryOffer + ", inbound to assist counter battery", context.CounterBatteryOffer);
                if (Has(n, @"\b(request(?:ing)?|accept(?:ing)?|take|available|inbound|ready|assign me|respond|give me)\b"))
                    return named && target == null ? Clarify :
                        Run("counterbattery_accept", "request counter battery tasking" + (named ? " " + target : ""), target);
                return Clarify;
            }
            if (Has(n, @"\bbroken arrow\b") || (context.BrokenArrow || context.BrokenArrowCallsign != null) &&
                Has(n, @"\b(?:that|my|the) emergency assist\b"))
            {
                if (Has(n, @"\b(cancel|abort|drop|release me|terminate|stand down|unable to continue|can no longer support)\b"))
                    return context.BrokenArrow ? Run("broken_arrow_cancel", "cancel my Broken Arrow assignment") : Unavailable;
                if (Has(n, @"\b(brief|briefing|targets|details|update|who am i helping|what s my|what do you have on)\b"))
                    return context.BrokenArrow ? Run("broken_arrow_brief", "send targets") : Unavailable;
                if (Has(n, @"\b(accept|take|taking|respond|responding|inbound|en route|assign me|give me)\b"))
                    return string.IsNullOrEmpty(context.BrokenArrowCallsign) || named && target != context.BrokenArrowCallsign ? Unavailable :
                        Run("broken_arrow_accept", context.BrokenArrowCallsign + ", inbound to assist Broken Arrow", context.BrokenArrowCallsign);
                return Unavailable;
            }
            if (Has(n, @"\b(strike opportunity|that strike|offered strike|strike (?:you|we) (?:just )?(?:offered|called out)|strike offer)\b") ||
                context.StrikeOffer && Has(n, @"\b(?:that|the) opportunity\b"))
            {
                if (!context.StrikeOffer) return Clarify;
                if (Has(n, @"\b(negative|decline|pass|unable|can t take|not available for|no thanks|give (?:that|the) opportunity to somebody else)\b")) return Run("strike_offer_decline", "decline strike opportunity");
                if (Has(n, Vector) && !Has(n, @"\b(just for information|where is the offer)\b"))
                    return Run("strike_offer_vector", "vector to strike opportunity");
                if (!Has(n, Negative) && Has(n, @"\b(take|taking|handle|accept(?:ing)?|want|give me|assign me)\b"))
                    return Run("strike_offer_accept", "accept strike opportunity");
                return Unavailable;
            }
            if ((Has(n, @"\b(cancel|abort|drop|terminate|release me|unassign me|clear|abandoning|take me off)\b.*\b(my|our|current|active|assigned|this)\b.*\b(task|tasking|assignment|mission|assist|support|job)\b") ||
                Has(n, @"^(?:(?:overwatch|awacs) )?cancel support(?: please)?$") ||
                Has(n, @"\b(?:this task|my assignment|the support i m assigned to)\b.*\bcancel it\b|\bcancel the support i m assigned to\b"))
                && !Has(n, @"\b(?:how|could|would|what if|help me)\b"))
                return named || context.AssignedNaval && !over ? Clarify : context.HasAssignment ? Run("cancel_task", "cancel my task") : Unavailable;
            if (Has(n, @"^(affirm|affirmative|correct|yes|copy|roger)(?:(?: " + Regex.Escape(controller) + @")|(?: over| out))?$") ||
                context.ConfirmCheckIn && Has(n, @"^(?:that is correct|that s correct)$|\b(yes|yep|affirm|affirmative|correct|that s right)\b.*\b(checking in|reporting in|put me on your scope|i m available)\b"))
                return context.ConfirmCheckIn ? new RadioCommandDecision("execute", "check_in_confirm", "affirm") : Ignore;
            if (context.ConfirmTasking)
            {
                var choice = Regex.Match(n, @"^(?:the )?(cas|cap|sead|close air support|combat air patrol|suppression of enemy air defen[cs]es?|strike|maritime strike|search and destroy)(?: (?:mission|tasking))?(?: please)?(?: over)?$");
                if (choice.Success)
                {
                    string words = choice.Groups[1].Value;
                    string role = words.StartsWith("suppression", StringComparison.Ordinal)
                        ? "SEAD" : RolePhrase(VoiceIntentParser.Parse("mission " + words, context.Controller, context.Player).MissionRole);
                    if (role != null) return Run("task_role_confirm", "request " + role + " tasking");
                }
            }
            if (context.ConfirmCas && !Has(n, @"\b(maybe|might|instead of|or)\b"))
            {
                string replyWords = Regex.Replace(n, @"\bis what i want\b", "tasking");
                string role = RolePhrase(VoiceIntentParser.Parse("mission " + replyWords, context.Controller, context.Player).MissionRole);
                if (role != null && (Has(replyWords, @"\b(i meant|that s the one|tasking|i want|yes|the (?:cas|close air support))\b") ||
                    Has(replyWords,@"^(?:cas|cap|sead|strike|maritime strike|combat air patrol|close air support|search and destroy)$")))
                    return Run("task_role_confirm", "request " + role + " tasking");
            }
            if (Has(n, @"^(?:(?:a |the )?(?:task|mission)|(?:a |the )(?:cas|close air support) (?:task|mission))(?: please)?$"))
                return context.ConfirmCas ? new RadioCommandDecision("execute", "task_role_confirm", "the CAS mission") : Clarify;
            if (Has(n, @"^(?:stand by|standby|wait one|give me a second|go ahead|ready to copy|send it|one moment)(?: (?:overwatch|awacs|over|out))?$"))
                return context.CopyExpected ? Reply("courtesy_standby", null) : Ignore;
            if (Has(n, @"^(negative|stand by|standby|wait one|wilco|understood|thank you|thanks)(?: (?:overwatch|awacs|over|out))?$"))
                return Ignore;
            if (PlayerDialoguePolicy.Courtesy(text, context.Player)) return Ignore;
            if (Has(n, @"\bhow (?:do|can) i\b.*\b(?:get|hear)\b.*\b(?:brief|targets)\b.*\bagain\b|\bexplain (?:repeat versus brief|how to repeat (?:the |my )?brief)\b"))
                return Say("help_repeat", "how do I repeat the briefing");
            if (Has(n, @"\b(?:how am i meant to talk to you|what radio requests are supported|help with these commands|what can overwatch do)\b"))
                return Say("help_general", "what can I say");
            if (Has(n, @"\b(?:how do i (?:ask tower to land|contact approach|read back clearance)|what is the takeoff phrase|what channel do i use for landing|can you explain the tower process)\b"))
                return Say("help_tower", "how do I request landing");
            if (Has(n, @"\b(which|what) (?:radio )?(?:channel|frequency|net)\b")) return Say("help_radio", "how do I use radio channels");
            if (ExpandedDialoguePolicy.Greeting(text) || Has(n, @"\bhow are you doing today\b|\bwhat s going on overwatch\b"))
                return context.CasualAvailable ? Say("greeting", "good morning") : Ignore;
            if (ExpandedDialoguePolicy.Banter(text)) return (over || Has(n, @"\bfuck (?:you|yourself) (?:overwatch|awacs)$") || context.RepeatExpected && !named) &&
                context.CasualAvailable ? Say("banter_insult", text) : Ignore;
            if (Has(n, @"\b(weather|forecast|visibility|wind)\b")) return over || identified ? Say("weather_query", "request weather") : Unavailable;
            if (Has(n, @"\b(check again|check it in|chicken|checking|checkin|check in)\b") &&
                Has(n, @"\b(check again|check it in|chicken)\b"))
            {
                if (!context.CheckInExpected && !over) return Clarify;
                if (Has(n, @"\b(chicken)\b")) return new RadioCommandDecision("clarify", "check_in_confirm", opening + "chicken");
                if (!context.CheckInExpected) return Clarify;
                return Run("check_in", "checking in");
            }
            if (Has(n, @"\b(what(?: s| is) out here|any contacts on (?:the )?scope|what bandits do you have|what (?:are you seeing|do you see) on radar|overview of hostile contacts|anything showing nearby|what s the situation out there)\b"))
                return Run("picture", "request picture");
            if (Has(n, @"\b(enem(?:y|ies)|hostile|taking fire|under fire|missile|guns|fox (?:one|two|three)|shot down)\b") &&
                !Has(n, @"\b(request (?:a )?picture|any hostiles|vector|what can i say|(?:i|we) (?:need|require) (?:air )?(?:support|help|assistance))\b"))
                return Ignore;
            if (Has(n, @"\b(supplies delivered|crates? (?:away|dropped|delivered)|delivery (?:complete|confirmed)|pan pan|task availability)\b"))
                return Unavailable;
            if (Has(n, @"\b(?:i|we) (?:need|require|request) (?:air )?(?:support|assistance|help|backup|back up)\b|\brequest(?:ing)? (?:air cover|immediate assistance|support (?:for (?:me|us)|at my position))\b|\b(?:need support for us|can (?:somebody|someone) give me air cover|i could use a hand|i m in trouble can i get help|can you (?:help me|get somebody to assist me))\b"))
                return Say("help_self", "I need air support");
            if (Has(n, @"\b(?:give|send|find|assign) me (?:a |some )?(?:task|mission|work|close air(?: support)?)\b") &&
                !Has(n, @"\b(cap|cas|sead|strike|maritime|specific|patrol|search and destroy|close air support (?:mission|assignment|task))\b"))
                return new RadioCommandDecision("clarify", "task_role_unspecified", opening + "give me some close air");
            bool terseTasking = Has(n, @"^(?:(?:overwatch|awacs) )?(?:cas|cap|sead|strike|maritime strike|combat air patrol|close air support|search and destroy) (?:tasking|mission)(?: please)?$");
            if (!Has(n, @"\b(?:what|which|are there|is there|or|maybe|might)\b") &&
                (terseTasking || Has(n, Request + @"|\bassign (?:an?|the)\b") &&
                Has(n, @"\b(?:role|task(?:ing|ed)?|mission|patrol|assign(?:ment)?|duty|job|assign me)\b|\brequest(?:ing)? (?:cas|cap|sead|strike|maritime strike|search and destroy)(?: please)?$|\bcan i get search and destroy\b")))
            {
                string roleText = Regex.Replace(n, @"\b(?:fighter|air|combat) patrol\b", "combat air patrol");
                roleText = Regex.Replace(roleText, @"\b(?:suppression of (?:enemy )?air defen[cs]es?|air defen[cs]e suppression|suppression assignment)\b", "SEAD");
                roleText = Regex.Replace(roleText, @"\b(?:maritime mission|interdiction mission|s and d)\b", m =>
                    m.Value == "maritime mission" ? "maritime strike mission" : m.Value == "interdiction mission" ? "strike mission" : "search and destroy");
                roleText = Regex.Replace(roleText, @"\b(?:close support|ground support assignment|support friendly ground units)\b", "close air support");
                var role = VoiceIntentParser.Parse("mission " + roleText, context.Controller, context.Player).MissionRole;
                string phrase = RolePhrase(role);
                if (phrase != null)
                    return Run("task_role_" + (role == FlightMissionRole.MaritimeStrike ? "maritime" :
                        role == FlightMissionRole.SearchAndDestroy ? "search_destroy" : phrase.ToLowerInvariant()), "request " + phrase + " tasking");
            }
            var reason = PlayerRtbReportPolicy.Reason(text);
            if (PlayerDialoguePolicy.TaskingRequest(text)) return Run("tasking_options", "request tasking");
            if (reason == PlayerRtbReason.None && !Has(n, @"\b(vectors?|where|which|would|should|can|heading to|what|whether)\b"))
            {
                if (Has(n, @"\b(?:going|heading|returning) (?:back |home )?(?:for|to get) (?:a )?(?:rearm|weapons|ordnance|more ordnance)\b")) reason = PlayerRtbReason.Rearm;
                else if (Has(n, @"\b(?:going|heading|returning) (?:back |home )?for (?:a )?(?:gas|fuel|fuel stop)\b")) reason = PlayerRtbReason.Fuel;
                else if (Has(n, @"\b(?:heading|going) back to get fixed up\b|\breturning to a friendly field for repairs\b")) reason = PlayerRtbReason.Damage;
                else if (Has(n, @"\breturning (?:to the airfield|to land at a friendly field)\b")) reason = PlayerRtbReason.Routine;
                else if (Has(n, @"\b(?:returning to an airfield to rearm|breaking off to rearm at base|need to replenish weapons heading back)\b")) reason = PlayerRtbReason.Rearm;
                else if (Has(n, @"\b(?:need to top off heading back|diverting to a friendly field to refuel|going back to fill up)\b")) reason = PlayerRtbReason.Fuel;
                else if (Has(n, @"\b(?:breaking off to get the aircraft repaired|taking the damaged aircraft back to base)\b")) reason = PlayerRtbReason.Damage;
                else if (Has(n, @"\b(?:done with this sortie heading back)\b")) reason = PlayerRtbReason.Routine;
            }
            if (reason == PlayerRtbReason.Routine && Has(n, @"\b(for weapons|for (?:more )?ordnance|to get more ordnance|to reload)\b"))
                reason = PlayerRtbReason.Rearm;
            if (reason == PlayerRtbReason.Routine && Has(n, @"\bfor (?:gas|a fuel stop)\b"))
                reason = PlayerRtbReason.Fuel;
            if (reason == PlayerRtbReason.Routine && Has(n, @"\b(?:need|require) maintenance\b"))
                reason = PlayerRtbReason.Damage;
            if (reason == PlayerRtbReason.None && Has(n, @"\b(?:i m|we re) on (?:my|our) way home\b"))
                reason = PlayerRtbReason.Routine;
            if (reason != PlayerRtbReason.None)
            {
                if (Has(n, @"\b(what|which|why|did|is (?:he|she|it)|are they)\b")) return Clarify;
                switch (reason)
                {
                    case PlayerRtbReason.Rearm: return Run("rtb_rearm", "returning to base to rearm");
                    case PlayerRtbReason.Fuel: return Run("rtb_fuel", "returning to base for fuel");
                    case PlayerRtbReason.Damage: return Run("rtb_repairs", "returning to base for repairs");
                    default: return Run("rtb_routine", "returning to base");
                }
            }
            if (Has(n, @"\b(recovery (?:status|looking)|my recovery|still recover there|still have a usable field|field you sent me to still available|update on where i can land|is my home plate still usable)\b"))
                return context.RecoveryFieldUsable ? Say("recovery_status", "recovery status") : Unavailable;
            if (PlayerRecoveryPolicy.Query(text) || Has(n, Vector) && Has(n, @"\b(home|base|airfield|airport|home plate|friendly (?:landing )?field|recovery vectors?)\b") ||
                Has(n, @"\b(?:closest place i can recover|(?:nearest|closest) friendly (?:airfield|airport|field))\b"))
                return context.CanRecover ? Run("recovery_vector", "vector me home") : Unavailable;
            if (Has(n, @"\b(my|assigned|current)\b.*\b(resupply|supply ship|supply run)\b|\bwho i m resupplying\b"))
                return Has(n, Vector) ? Run("resupply_vector", "vector to my resupply ship") : Say("resupply_status", "resupply task status");
            if (Has(n, Vector) && Has(n, @"\b(?:assigned|current|my)\b.*\b(?:assist|support|crew)\b|\b(?:assist i accepted|group i m helping|secondary support|vector to secondary)\b"))
                return Run("vector_assist", "vector to my assigned assist");
            if (Has(n, Vector) && Has(n, @"\b(last|latest|most recent)\b.*\b(assist|support|call|caller|distress)\b|\bprevious request\b|\bcrew that just asked for help\b"))
                return Run("vector_last_support", "vector to last support request");
            if (Has(n, @"^where was the last (?:group|crew|unit) calling for help$"))
                return Run("vector_last_support", "vector to last support request");
            if (Has(n, @"\b(?:brief|briefing|recap|targets?|target details)\b") && Has(n, @"\b(repeat|repeated|resend|again|recap|missed|one more time)\b"))
                return context.HasAssignment ? Run("repeat_brief", "send targets") : Unavailable;
            if (PlayerDialoguePolicy.TaskStatus(text) || context.HasAssignment && Has(n, @"^current task$") ||
                Has(n, @"\b(what am i (?:tasked with|supposed to be doing)|remind me what mission i m on|what s my current job|do i have a task right now|which unit am i assigned to|what did you assign me)\b"))
                return Say("assignment_status", "my current task status");
            if (legacy.Kind == VoiceIntentKind.RequestCasBriefing ||
                Has(n, @"\b(?:read me the brief|ready for the briefing|what are my assigned targets|give me the target information)\b") ||
                Has(n, @"\b(?:brief me|(?:need|give me|send me) (?:the )?(?:details|assignment details|target details))\b") && Has(n, @"\b(target|targets|assigned|assignment)\b"))
                return context.ResupplyAssigned != null ? Say("target_brief", "send targets") :
                    context.HasAssignment ? Run("target_brief", "send targets") : Unavailable;
            if (named && target == null)
                target = context.Friendlies.FirstOrDefault(s => VoiceIntentParser.ContainsSpokenCallsign(text, s));
            if (Has(n, @"\b(status|situation|sitrep|sit rep|still (?:active|there|operational)|check(?:ing)? on|any word from|what happened to|is alive|still have contact with)\b|\bhow s\b.*\bdoing\b") && named)
                return target == null ? Clarify : Say("friendly_status", target + ", status report");
            if (Has(n, Vector) && named)
                return target == null || NearNumber(n, target, context.Friendlies.Concat(support)) ? Clarify : Run("vector_crew", "vector to " + target, target);
            if (Has(n, @"\b(?:nearest|closest)\b.*\bobjective\b|\bobjective (?:is closest to me|near my position)\b")) return Say("objective_nearest", "vector to objective");
            if (legacy.Kind == VoiceIntentKind.RequestObjectiveList || Has(n, @"^(?:what are we working on|what s left to do|what can we work on next)$")) return Say("objectives_list", "list objectives");
            if (Has(n, Vector))
            {
                string[] objectives = context.Objectives.Where(o => SpeechText.IndexOfWord(n, SpeechText.Normalize(o)) >= 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (objectives.Length > 1) return Clarify;
                if (objectives.Length == 1) return Run("vector_objective", "vector to objective " + objectives[0], objectives[0]);
            }
            if (legacy.Kind == VoiceIntentKind.RequestVectorObjective && Has(n, Vector)) return Run("vector_objective", "vector to objective " + legacy.ObjectiveQuery);
            if (Has(n, Vector) && NamesTrack(n))
            {
                string track = ResolveTrack(n, context.Tracks);
                return track == null ? Unavailable : Run("vector_target", "vector to " + track, track);
            }
            if (Has(n, Vector) && Has(n, @"\b(?:contact|target) (?:i selected|i locked|i have selected|i have locked)\b|\bmy (?:selected|locked) (?:target|contact)\b"))
                return context.HasSelectedContact ? Run("vector_target", "vector to my selected contact") : Unavailable;
            if (Has(n, Vector) && Has(n, @"\b(track|target|bandit|bogey|intercept)\b"))
                return Run("vector_target", "vector to target " + n);
            if (legacy.Kind == VoiceIntentKind.RequestPicture && Has(n, @"\b(picture|any hostiles|any bandits|anything on the scope|anything out there)\b"))
                return Run("picture", "request picture");
            if (legacy.Kind == VoiceIntentKind.RadioCheck || RadioCheck(n)) return Say("radio_check", "radio check");
            if (legacy.Kind == VoiceIntentKind.RequestRepeatLast || Repeat(n) && (over || context.RepeatExpected)) return Run("repeat_last", "say again");
            if (legacy.Kind == VoiceIntentKind.RequestAwacsQuiet || Has(n, @"\b(emergency calls only|(?:reduce|hold|stop|cut down) (?:the )?routine (?:calls|comms|(?:radio )?traffic)|keep routine calls off|quieter radio|only important traffic|suppress nonessential overwatch traffic)\b"))
                return Run("traffic_quiet", "go radio quiet");
            if (legacy.Kind == VoiceIntentKind.RequestAwacsResume || Has(n, @"\b(?:restore|resume|bring back|turn back on|ready for) (?:full|regular|routine|normal) (?:radio traffic|traffic|calls|comms|chatter)\b|\b(?:turn routine chatter back on|you can talk normally now|all traffic back on|end quiet mode)\b"))
                return Run("traffic_normal", "resume normal calls");
            if (legacy.Kind == VoiceIntentKind.DeclareWinchester && !Has(n, @"\b(is|are you|anyone|who|what|did|report from)\b"))
                return Run("report_winchester", "Winchester");
            if (Has(n, @"\b(check ?in|checking (?:back )?in|reporting in|on station|onstation|available for tasking|available again|here and available multirole|put me back on your scope|up and ready for work|back on frequency ready for tasking)\b") &&
                !Has(n, @"\b(?:how|who|when|what|did (?:i|you)|on station at (?:the |my )?assignment)\b"))
                return Run("check_in", "checking in");
            return over || identified ? Clarify : Unavailable;
        }

        static bool RadioCheck(string words) => Has(words, @"\b(how (?:do|you) (?:you )?copy|readability check|testing (?:my mic|comms)|am i coming through|what s my (?:reception|signal) like|how s my reception|do you have me loud and clear|check my signal)\b");
        static bool IsFieldVisualReport(string words, string tower, string arrivalField)
        {
            if (Has(words, Negative + @"|\b(?:no visual|negative visual|no joy|do you have|can you see|did you|request(?:ing)?|mayday|emergency)\b")) return false;
            if (Has(words, @"\b(fields?|runway|airport|airfield|strip)(?: " + Number + @"(?: " + Number + @")?)? (?:in sight|visual(?:ly)?)\b|\bvisual (?:on|with) (?:the )?(?:field|runway|airport)\b|\b(?:have|see|got|picked up) the (?:runway|field|airfield|landing strip)\b"))
                return true;
            string field = arrivalField ?? tower;
            return !string.IsNullOrWhiteSpace(field) && Has(words, @"\bvisual (?:on|with)\b") && TowerRadioNames.Mentions(words, field);
        }
        static bool Repeat(string words) => Has(words, @"\b(run that by me again|say that one more time|read that back to me|didn t catch (?:that|your last)|what was that last call|read me your last message|what did you just say|missed your last)\b");
        static string RolePhrase(FlightMissionRole role)
        {
            switch (role)
            {
                case FlightMissionRole.Cas: return "CAS";
                case FlightMissionRole.Cap: return "CAP";
                case FlightMissionRole.Sead: return "SEAD";
                case FlightMissionRole.Strike: return "strike";
                case FlightMissionRole.MaritimeStrike: return "maritime strike";
                case FlightMissionRole.SearchAndDestroy: return "search and destroy";
                default: return null;
            }
        }

        static bool NearNumber(string words, string exact, IEnumerable<string> names)
        {
            var match = Regex.Match(exact, @"^(.*) ([1-9])$");
            if (!match.Success || Has(words, @"\b" + Regex.Escape(match.Groups[1].Value.ToLowerInvariant()) + @" 0[1-9]\b")) return false;
            return names.Any(name => Regex.IsMatch(name, "^" + Regex.Escape(match.Groups[1].Value) +
                " [1-5]" + match.Groups[2].Value + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        }

        internal static bool NamesTrack(string words) => Has(SpeechText.Normalize(words), @"\btrack (?:number )?" + Number + @"\b");

        internal static string ResolveTrack(string words, IEnumerable<string> tracks)
        {
            string n = Regex.Replace(SpeechText.Normalize(words), @"\btrack number\b", "track");
            if (Regex.Matches(n, @"\btrack " + Number + @"\b").Count != 1) return null;
            var matching = tracks.Where(name => !string.IsNullOrEmpty(name) && Has(SpeechText.Normalize(name), @"^track [0-9]+$") &&
                VoiceIntentParser.ContainsSpokenCallsign(n, name)).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
            return matching.Length == 1 ? matching[0] : null;
        }
    }
}
