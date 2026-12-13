using System.Linq;
using System.Text.RegularExpressions;

namespace RadioChatter.Comms
{
    internal static class RadioPhraseRepairs
    {
        internal static string Repair(string words, RadioCommandContext context, string[] support)
        {
            string text = SpeechText.Normalize(words);
            if (context.Net == RadioNet.Command || context.Net == RadioNet.Tactical)
                text = RepairKnownCallsigns(text, support.Concat(context.Resupply).Concat(context.Friendlies).Concat(context.Ships));
            if (context.Net == RadioNet.Command || context.Net == RadioNet.Tower || context.Net == RadioNet.Tactical)
            {
                text = Regex.Replace(text, @"\b(radio cheque|mike check|comes check)\b", "radio check");
                text = Regex.Replace(text, @"\bhow do you reed\b", "how do you read");
            }
            if (context.Net == RadioNet.Command || context.Net == RadioNet.Tower)
            {
                text = Regex.Replace(text, @"\bmay day\b", "mayday");
                if (context.RepeatExpected)
                    text = Regex.Replace(text, @"\b(?:say a gain|come a gain|re peat your last|say against last|mist your last)\b", "say again");
            }
            if (context.Net == RadioNet.Tower)
            {
                if (!context.Grounded && context.ArrivalField != null)
                    text = Regex.Replace(text, @"\b(?:field|airfield|runway|air port|run away) (?:inside|insight|incite|in site|on sight)\b", "field in sight");
                text = Regex.Replace(text, @"\bv tall landing\b", "vertical landing");
                text = Regex.Replace(text, @"\b(?:requesting clear ants delivery|request coal sign a sign meant|i need a coal sign|air born with no call sign)\b",
                    m => m.Value.StartsWith("air born") ? "airborne with no callsign" : "requesting a callsign");
                text = Regex.Replace(text, @"\bcleared two land\b", "cleared to land");
                text = Regex.Replace(text, @"\bline up in weight\b", "line up and wait");
                text = Regex.Replace(text, @"\bline up run way to for\b", "line up runway two four");
                text = Regex.Replace(text, @"\blining up and weighting\b", "line up and wait");
                text = Regex.Replace(text, @"\bcontact over watch on come and\b", "contact overwatch on command");
                text = Regex.Replace(text, @"\bswitching to come and\b", "switching to command");
                text = Regex.Replace(text, @"\bcopy way off\b", "copy wave off");
                text = Regex.Replace(text, @"\bon a signed aircraft\b", "unassigned aircraft");
                if (context.TowerReady)
                    text = Regex.Replace(text, @"\b(?:readied a copy|on fine all ready|red e now)\b", "ready now");
                if (context.Grounded)
                {
                    text = Regex.Replace(text, @"\brequest(?:ing)? (?:tax sea|tick off)\b",
                        m => m.Value.EndsWith("tick off", System.StringComparison.Ordinal) ? "request takeoff" : "request taxi");
                    text = Regex.Replace(text, @"\bready for (?:to axie|the pasture)\b", "ready for taxi");
                    text = Regex.Replace(text, @"\b(?:touch down|weave land ed|on the grimed)\b", "touchdown");
                    text = Regex.Replace(text, @"\bcleared for the pasture\b", "cleared for takeoff");
                }
                else
                {
                    text = Regex.Replace(text, @"\b(?:request a broach|a rival sequencing|a pro check in)\b", "request approach");
                    text = Regex.Replace(text, @"\bin bound two land\b", "inbound to land");
                    text = Regex.Replace(text, @"\b(?:in band for landing|clearing for landings|request false top)\b", "request landing");
                    text = Regex.Replace(text, @"\b(?:going a round|missed a broach)\b", "going around");
                    text = Regex.Replace(text, @"\b(?:we ll sup|i m air born)\b", "wheels up");
                    text = Regex.Replace(text, @"\b(?:field inside|run away inside|air port visual)\b", "field in sight");
                    text = Regex.Replace(text, @"\b(?:emergence sea landing|declaring an emerge and see)\b", "declaring an emergency");
                }
                if (context.Grounded && !context.OnRunway)
                {
                    text = Regex.Replace(text, @"\bclear of the run away\b", "clear of the runway");
                    text = Regex.Replace(text, @"\boff the stripe\b", "off the strip");
                    text = Regex.Replace(text, @"\brunway vacation\b", "runway vacated");
                }
            }
            if (context.Net != RadioNet.Command) return text;

            text = Regex.Replace(text, @"\b(?:request (?:a )?pitcher|air pitcher|heir pitcher)\b", "request picture");
            text = Regex.Replace(text, @"\b(?:any band its on scope|contacts on soap)\b", "any bandits on scope");
            text = Regex.Replace(text, @"\b(?:r t b|are tee bee) (?:to|for) rear arm\b", "rtb to rearm");
            text = Regex.Replace(text, @"\b(?:r t b|are tee bee) for full\b", "rtb for fuel");
            text = Regex.Replace(text, @"\b(heading|returning|going) home for full\b", "$1 home for fuel");
            text = Regex.Replace(text, @"\b(heading|returning|going) home to re load\b", "$1 home to reload");
            text = Regex.Replace(text, @"\breturn in to base\b", "returning to base");
            text = Regex.Replace(text, @"\breturn in to bass\b", "returning to base");
            text = Regex.Replace(text, @"\breturning to reef fuel\b", "returning to base to refuel");
            text = Regex.Replace(text, @"\b(?:are tee bee for re pairs|returning with damaged|heading back for re pears)\b", "returning to base for repairs");
            text = Regex.Replace(text, @"\bheading hoam\b", "heading home");
            text = Regex.Replace(text, @"\b(?:victor me home|near us friendly air field|recovery victor)\b", "vector me home");
            text = Regex.Replace(text, @"\b(?:are tee bee|r t b)\b", "returning to base");
            text = Regex.Replace(text, @"\bfuck (you|yourself) over watch\b", "fuck $1 overwatch");
            text = Regex.Replace(text, @"\bcurrent tax\b", "current task");
            text = Regex.Replace(text, @"\bi m win chest er\b", "i m winchester");
            text = Regex.Replace(text, @"\b(?:cancel radio quite|re zoom normal calls|fool radio traffic)\b", "resume normal calls");
            text = Regex.Replace(text, @"\b(?:radio quite|a central traffic only|emergence sea calls only|reduce root teen calls)\b", "go radio quiet");
            text = Regex.Replace(text, @"\b(?:good morn in|watts up|hows it go in)\b", "good morning");
            text = Regex.Replace(text, @"\bfuck your self\b", "fuck yourself");
            text = Regex.Replace(text, @"\b(?:what can i sea|radio come ands)\b", "what can i say");
            text = Regex.Replace(text, @"\bwitch channel\b", "which channel");
            text = Regex.Replace(text, @"\b(?:near us|close test) objective\b", "nearest objective");
            text = Regex.Replace(text, @"\bactive object gives\b", "list objectives");
            if (context.CheckInExpected)
                text = Regex.Replace(text, @"\b(?:report in|checking again|check again)\b", "reporting in");
            if (context.CopyExpected)
                text = Regex.Replace(text, @"^(?:go a head|send in)$", "go ahead");
            if (context.ConfirmCheckIn)
                text = Regex.Replace(text, @"^(?:a firm|yes chicken|correct check again)$", "affirmative");
            if (context.HasAssignment)
            {
                text = Regex.Replace(text, @"\b(?:what s my a sign meant|who am i support in)\b", "what is my assignment");
                text = Regex.Replace(text, @"\b(send tar gets|readied a copy targets|target breathe)\b", "send targets");
                text = Regex.Replace(text, @"\b(?:repeat breathe|target breathing|say against the targets)\b", "repeat briefing");
                text = Regex.Replace(text, @"\b(?:drop my a cyst|terminate my missing)\b", "cancel my task");
                if (!context.RecentNavalExchange) text = Regex.Replace(text, @"\btalk me one\b", "send targets");
            }
            if (context.HasMayday)
            {
                text = Regex.Replace(text, @"\b(?:emerge and see over|disregard my this tress call)\b", "cancel my mayday");
                text = Regex.Replace(text, @"\brecover e status\b", "recovery status");
            }

            if (context.LastHeardSupport != null)
                text = Regex.Replace(text, @"\b(?:take that a cyst|in bound for that re quest)\b", "take that request");
            if (context.StrikeOffer)
            {
                text = Regex.Replace(text, @"\b(?:except the strike|except the strike offer)\b", "accept the strike offer");
                text = Regex.Replace(text, @"\b(?:past on the strike|the cline strike offer)\b", "decline the strike offer");
                text = Regex.Replace(text, @"\b(?:victor to strike opportunity|bearing and rain to strike|offer strike victor)\b", "vector to the strike offer");
            }
            if (context.RecentNavalExchange)
            {
                text = Regex.Replace(text, @"^(?:victor|bearing and rain|guy me in)$", "request vector");
                text = Regex.Replace(text, @"^threats show in$", "any threats showing");
                text = Regex.Replace(text, @"^talk me one$", "brief me on your assignment");
                text = Regex.Replace(text, @"^(?:cancel a cyst|terminate a sign meant)$", "drop my naval assist");
            }
            if (context.ResupplyAssigned != null)
            {
                text = Regex.Replace(text, @"\b(?:re supply status|supply a sign meant|waiting for supply s)\b", "resupply status");
                text = Regex.Replace(text, @"\bre supply victor\b", "vector to my resupply ship");
            }
            if (context.BrokenArrowCallsign != null || context.BrokenArrow)
            {
                text = Regex.Replace(text, @"\b(?:broken aero|broken air row)\b", "broken arrow");
                text = Regex.Replace(text, @"\bin bound broken arrow\b", "inbound for broken arrow");
            }
            if (context.BrokenArrow)
                text = Regex.Replace(text, @"\ba bort broken arrow\b", "abort broken arrow");
            if (context.CounterBattery)
            {
                text = Regex.Replace(text, @"\b(?:counter batter status|a tillery search)\b", "counter battery status");
                text = Regex.Replace(text, @"\b(?:cancel counter batter|a bort a tillery support)\b", "cancel counter battery");
            }
            if (context.CounterBatteryOffer != null)
                text = Regex.Replace(text, @"\b(?:counter battery task in|counter batter offer|a tillery support offer)\b", "take the counter battery offer");

            // Recover a known phrase before resolving names. An absent, multiple or
            // wrong-number requester remains unavailable.
            if (support.Length != 0)
            {
                text = Regex.Replace(text, @"\b(?:icon assist|aisle a cyst|isle assist)\b", "i can assist");
                text = Regex.Replace(text, @"\b(?:on root to health|on route to help)\b", "en route to help");
                text = Regex.Replace(text, @"\bon root\b", "en route");
                text = Regex.Replace(text, @"\bstill in bound\b", "still inbound");
                text = Regex.Replace(text, @"\bcontinuing a cyst\b", "continuing assist");
                text = Regex.Replace(text, @"\b(?:inbound to|unable to|switch me to) a cyst\b", m => m.Value.Replace("a cyst", "assist"));
            }
            text = Regex.Replace(text, @"\b(request(?:ing)?) cash (task(?:ing)?|mission)\b", "$1 cas $2");
            text = Regex.Replace(text, @"\bsee a s (mission|tasking)\b", "cas $1");
            text = Regex.Replace(text, @"\bclose heir support\b", "close air support");
            text = Regex.Replace(text, @"\b(?:see a pea mission|combat heir patrol)\b", "cap mission");
            text = Regex.Replace(text, @"\b(?:seed tasking|suppression of heir defenses|ess e a dee)\b", "sead tasking");
            text = Regex.Replace(text, @"\b(?:merry time strike|navel strike|auntie ship tasking)\b", "maritime strike tasking");
            text = Regex.Replace(text, @"\b(?:search in destroy|searching destroy task in|ess and dee)\b", "search and destroy tasking");
            text = Regex.Replace(text, @"\b(?:strike task in|inter diction assignment|strike missing)\b", "strike tasking");
            text = Regex.Replace(text, @"\b(?:cap|cas|sead) task in\b", "$1 tasking");
            text = Regex.Replace(text, @"\bvictor to\b", "vector to");
            if (context.Assigned != null)
                text = Regex.Replace(text, @"\b(?:vector to second dairy|support victor|a signed a cyst)\b", "vector to my assigned assist");
            if (context.Tracks.Any(name => SpeechText.Normalize(name) == "track 03" || SpeechText.Normalize(name) == "track 3"))
                text = Regex.Replace(text, @"\btrack tree\b", "track three");
            text = Regex.Replace(text, @"\bon root to re supply\b", "en route to resupply");
            return text;
        }

        private static string RepairKnownCallsigns(string text, System.Collections.Generic.IEnumerable<string> roster)
        {
            const string noAdditionalDigit = @"(?! (?:[0-9]+|zero|oh|one|two|three|four|five|six|seven|eight|nine|niner|won|tree)\b)";
            if (!Regex.IsMatch(text, @"\b(?:goes|sentimental|make o|tree|won)\b")) return text;
            foreach (string name in roster.Distinct(System.StringComparer.OrdinalIgnoreCase))
            {
                var numbered = Regex.Match(SpeechText.Normalize(name), @"^([a-z]+) ([1-9][0-9]?)$");
                if (!numbered.Success || !int.TryParse(numbered.Groups[2].Value, out int number) || number > 50) continue;
                string stem = numbered.Groups[1].Value;
                string alias = stem == "ghost" ? "goes" : stem == "sentinel" ? "sentimental" : stem == "mako" ? "make o" : null;
                string digits = numbered.Groups[2].Value;
                string spoken = SpeechText.Normalize(RadioChatter.Speech.NumberSpeech.Natural(number));
                string numberAlias = number == 1 ? "won" : number == 3 ? "tree" : null;
                // Match the spoken number against this exact live unit. Never move a
                // real number to a nearby one or infer the number from a bare stem.
                if (alias != null)
                    text = Regex.Replace(text, @"\b" + alias + " (?:" + digits + "|" + spoken +
                        (numberAlias != null ? "|" + numberAlias : "") + @")\b" + noAdditionalDigit, stem + " " + digits);
                if (numberAlias != null)
                    text = Regex.Replace(text, @"\b" + stem + " " + numberAlias + @"\b" + noAdditionalDigit, stem + " " + digits);
            }
            return text;
        }
    }
}
