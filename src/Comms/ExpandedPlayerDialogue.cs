using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using RadioChatter.Game;
using RadioChatter.Speech;

namespace RadioChatter.Comms {
    internal static class ExpandedDialoguePolicy {
        internal static string Help(string text){string n=SpeechText.Normalize(text);
            if(Regex.IsMatch(n,@"\b(how (?:do|can|should) i|what (?:can|should|do) i say|what (?:commands|requests) (?:can|do)|radio help|help (?:with|using) (?:the )?radio)\b")){
                if(Regex.IsMatch(n,@"\b(assist|help (?:a |the )?unit|support request|accept|switch|change task|cancel)\b"))return "dialogue/help-assist";
                if(Regex.IsMatch(n,@"\b(channels?|monitors?|frequency|frequencies|nets?)\b"))return "dialogue/help-radio";
                if(Regex.IsMatch(n,@"\b(tower|takeoff|take off|departure|landing|callsign)\b"))return "dialogue/help-tower";
                if(Regex.IsMatch(n,@"\b(repeat|briefing|recap|task details)\b"))return "dialogue/help-repeat";
                return "dialogue/help";
            }return null;
        }
        internal static bool Greeting(string text)=>Regex.IsMatch(SpeechText.Normalize(text),@"\b(good morning|good evening|good afternoon|how are you|how s it going|what s up)\b")&&!Regex.IsMatch(SpeechText.Normalize(text),@"\b(mayday|emergency|missile|hit|fire|request|assist|support|inbound|takeoff|landing)\b");
        internal static bool Banter(string text)=>Regex.IsMatch(SpeechText.Normalize(text),@"\b(go fuck yourself|fuck you)\b")&&!Regex.IsMatch(SpeechText.Normalize(text),@"\b(mayday|emergency|missile|hit|fire|request|assist|support|inbound|help)\b");
        internal static string Signal(bool modeled,float quality)=>!modeled?"dialogue/signal-disabled":quality>=.72f?"dialogue/signal-good":quality>=.35f?"dialogue/signal-fair":"dialogue/signal-poor";
    }
    internal sealed class DialogueVariation {
        readonly Dictionary<string,int> _last=new Dictionary<string,int>();
        internal string Pick(string key,Func<string,bool> has){
            string[] options=key=="dialogue/no-task"?new[]{key,key+"-alt"}:key=="dialogue/clarify-unit"?new[]{key,key+"-alt"}:key=="dialogue/clarify-cas"?new[]{key,key+"-alt"}:key=="recovery/mayday"?new[]{key,"recovery/mayday-alternate","recovery/mayday-third"}:key=="recovery/handoff"?new[]{key,key+"-alt"}:new[]{key};
            int old=_last.TryGetValue(key,out var n)?n:-1;for(int i=1;i<=options.Length;i++){int at=(old+i)%options.Length;if(has(options[at])){_last[key]=at;return options[at];}}return key;
        }
        internal void Reset()=>_last.Clear();
    }
    internal sealed partial class CommsDirector {
        readonly DialogueVariation _dialogueVariation=new DialogueVariation();float _nextCasualReply;
        bool QueueUnitClarification(Snapshot snapshot)=>QueueExperienceParts(new[]{"dialogue/clarify-unit"},snapshot,VoiceResponsePriority);
        bool TryExpandedDialogue(Snapshot s,string text,VoiceIntent intent,float now){
            if(intent.Station!=VoiceStation.Awacs&&intent.Station!=VoiceStation.Tower)return false;
            string key=ExpandedDialoguePolicy.Help(text);
            if(key!=null){if(intent.Station==VoiceStation.Tower)QueueVoiceResponse(RadioRole.Tower,RadioEventType.VoiceCommandResponse,"tower_player_help",VoiceSlots(_config.EffectivePlayerCallsign),now);else QueueExperienceParts(new[]{key},s,60);return true;}
            if(intent.Kind==VoiceIntentKind.RadioCheck){
                bool modeled=RadioReceptionWorld.Enabled&&RadioReceptionWorld.Coverage.Valid;
                float quality=RadioReceptionWorld.Quality(intent.Station==VoiceStation.Tower?RadioNet.Tower:RadioNet.Command);
                if(intent.Station==VoiceStation.Awacs)QueueExperienceParts(new[]{ExpandedDialoguePolicy.Signal(modeled,quality)},s,60);
                else if(modeled&&quality<.35f)QueueVoiceResponse(RadioRole.Tower,RadioEventType.VoiceCommandResponse,"tower_radio_check_poor",VoiceSlots(_config.EffectivePlayerCallsign),now);
                else return false;
                return true;
            }
            if(intent.Station==VoiceStation.Awacs&&(ExpandedDialoguePolicy.Greeting(text)||ExpandedDialoguePolicy.Banter(text))){
                if(now>=_nextCasualReply){QueueExperienceParts(new[]{ExpandedDialoguePolicy.Banter(text)?"dialogue/banter":"dialogue/greeting"},s,35);_nextCasualReply=now+30;}return true;
            }
            return false;
        }
    }
}
