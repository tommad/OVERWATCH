using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using RadioChatter.Game;

namespace RadioChatter.Comms
{
    // Local microphone identity comes from the session, never from a guessed word such as Moving.
    // Context is bounded to one aircraft, one selected net and a short exchange.
    internal sealed class RadioConversation
    {
        internal static bool QuestionOrReport(string text)
        {
            return Regex.IsMatch(text,@"\b(does|did|who|what|why|when|where|whether|heard|reported|reporting|spotted|detected|asking|asks|said|says|needs|wants|requests|requested)\b")||
                Regex.IsMatch(text,@"\bhow (do|does|did|would|should|can|could)\b")||
                Regex.IsMatch(text,@"\b(is|are|was|were|has|have|will|would|should) (there|any|anyone|anybody|someone|somebody|the|a|an|that|this|it|he|she|they|you|we|i)\b")||
                Regex.IsMatch(text,@"\b(is|are|was|were) [a-z]+ (?:\w+ )?(asking|requesting|inbound|available|needing)\b");
        }
        internal static bool Casual(string text){string n=RadioChatter.Comms.SpeechText.Normalize(text);foreach(string phrase in new[]{"weather","forecast","how are you","how s it going","what s up","good morning","good evening","tell me a joke","go fuck yourself","fuck you"})if(RadioChatter.Comms.SpeechText.IndexOfWord(n,phrase)>=0)return true;return false;}

        private VoiceStation _station;
        private int _aircraft;
        private RadioNet _net;
        private float _until;
        internal void Clear(){_station=VoiceStation.Unspecified;_until=0;}
        internal static bool Courtesy(string text)
        {
            string n=SpeechText.Normalize(text);
            return Regex.IsMatch(n,@"^(copy|roger|wilco|thanks|thank you|understood|affirm|affirmative)( (tower|overwatch|awacs))?$");
        }
        internal static bool Emergency(string text)
        {
            string n=SpeechText.Normalize(text);
            return !Regex.IsMatch(n,@"\b(not (?:an? )?emergency|no emergency|not declaring|do not declare|dont declare|don t declare|cancel (?:the )?(?:emergency|mayday)|practice|exercise|simulated|what is|what does|what if|should i|would i|how do|how would|did you|not going down|not ejecting|no mayday|mayday cancelled|mayday canceled|is going down|is ejecting|heard mayday|another aircraft|other aircraft|enemy aircraft|hostile aircraft)\b") &&
                Regex.IsMatch(n,@"\b(mayday|punching out|ejecting|going down|declaring an emergency|declare an emergency|emergency landing|emergency arrival)\b");
        }
        internal static bool StartsWithCallsign(string text,string name)
        {
            var words=SpeechText.Normalize(text).Split(' ');
            var call=SpeechText.Normalize(name).Split(' ');
            int stem=0;while(stem<call.Length&&!int.TryParse(call[stem],out _))stem++;
            if(stem==0||words.Length<stem)return false;
            for(int i=0;i<stem;i++)if(words[i]!=call[i])return false;
            int end=stem;
            while(end<words.Length&&(int.TryParse(words[end],out _)||Regex.IsMatch(words[end],@"^(zero|oh|one|two|three|four|five|six|seven|eight|nine|niner|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|thirty|forty|fifty)$")))end++;
            return VoiceIntentParser.ContainsSpokenCallsign(string.Join(" ",words,0,end),name);
        }
        internal bool Resolve(ref VoiceIntent intent,string text,string player,int aircraft,RadioNet net,float now)
        {
            if(aircraft!=_aircraft||net!=_net||now>_until)Clear();
            string n=SpeechText.Normalize(text);
            bool changed=false;
            if(intent.Station==VoiceStation.Unspecified && !VoiceIntentParser.IsGroundAddress(text))
            {
                bool identified=VoiceIntentParser.ContainsSpokenCallsign(text,player);
                bool shortReply=Courtesy(text)||Regex.IsMatch(n,@"^(ready|ready to copy|say again|repeat last|checking|check)$");
                if(shortReply&&_station!=VoiceStation.Unspecified){intent.Station=_station;intent.StationAddressed=true;changed=true;}
                else if((identified||Emergency(text))&&intent.Kind!=VoiceIntentKind.Unknown)
                {intent.Station=net==RadioNet.Tower?VoiceStation.Tower:net==RadioNet.Command?VoiceStation.Awacs:VoiceStation.Unspecified;intent.StationAddressed=intent.Station!=VoiceStation.Unspecified;changed=intent.StationAddressed;}
                else if(Emergency(text)&&net==RadioNet.Command){intent.Station=VoiceStation.Awacs;intent.StationAddressed=true;changed=true;}
            }
            // Explicitly naming a controller is enough to identify the local radio operator.
            // Do not manufacture identity for ordinary unaddressed conversation.
            if(intent.StationAddressed && (intent.Station==VoiceStation.Awacs||intent.Station==VoiceStation.Tower))
            {
                intent.Callsign=player;intent.CallsignSpoken=true;
                _station=intent.Station;_aircraft=aircraft;_net=net;_until=now+20;
                if(intent.Kind==VoiceIntentKind.Unknown&&intent.Station==VoiceStation.Awacs&&Regex.IsMatch(n,@"\b(checking|check)( (in|again))?$")&&!Regex.IsMatch(n,@"\b(radio|status|weather)\b"))
                    intent.Kind=VoiceIntentKind.CheckIn;
            }
            return changed;
        }
        internal static string IdentifyAssist(string text,string player)
        {
            if(VoiceIntentParser.IsGroundSupportAcceptance(text)&&!VoiceIntentParser.ContainsSpokenCallsign(text,player))
                return player+", "+text;
            return text;
        }
        internal static string RepairWording(string text)
        {
            // A lexical repair only in a recognizable assist phrase, not arbitrary dictation.
            string result=Regex.Replace(text??"",@"\b(?:inbantu|in bantu|inboundu)\s+(?:to\s+)?assist\b","inbound to assist",RegexOptions.IgnoreCase);
            result=Regex.Replace(result,@"\bhit[ ,]+midi[ ,]+midi\b","hit, Mayday, Mayday",RegexOptions.IgnoreCase);
            return Regex.Replace(result,@"\b(requesting|request)\s+emerging\s+landing\b","$1 emergency landing",RegexOptions.IgnoreCase);
        }
    }
}
