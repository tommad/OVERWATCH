using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using RadioChatter.Game;
using RadioChatter.Speech;

namespace RadioChatter.Comms {
    internal static class ExpandedDialoguePolicy {
        internal static string Help(string text){string n=SpeechText.Normalize(text);
            if(Regex.IsMatch(n,@"\b(how (?:do|can|should|am) i|(?:can|could) you explain|what (?:can|should|do) i say|what (?:commands|requests) (?:can|do)|what (?:s|is) the (?:cancel command|correct clearance call|phrase for)|what command repeats|what s the phrase to hear|which words do i use|radio help|help (?:with|using) (?:the )?radio)\b")){
                if(Regex.IsMatch(n,@"\b(assists?|assistance|help (?:a |the )?unit|support request|accept(?:ing)?|decline|switch|change tasks?|cancel)\b"))return "dialogue/help-assist";
                if(Regex.IsMatch(n,@"\b(channels?|monitor(?:s|ing)?|frequency|frequencies|nets?|radio controls)\b"))return "dialogue/help-radio";
                if(Regex.IsMatch(n,@"\b(tower|approach|takeoff|take off|departure|land(?:ing)?|callsign|clearance)\b"))return "dialogue/help-tower";
                if(Regex.IsMatch(n,@"\b(repeat(?:s)?|brief(?:ing)?|recap|task details|last (?:instruction|message))\b|\b(?:hear|get)\b.*\btargets?\b.*\bagain\b"))return "dialogue/help-repeat";
                return "dialogue/help";
            }
            if(Regex.IsMatch(n,@"\b(?:(?:what|which) (?:radio )?(?:channel|frequency|net) is (?:overwatch|tower|approach) on|where do i talk to (?:overwatch|tower))\b"))return "dialogue/help-radio";
            return null;
        }
        internal static bool CancellationHelp(string text)=>Regex.IsMatch(SpeechText.Normalize(text),@"\b(cancel|change tasks?)\b");
        internal static bool Greeting(string text)=>Regex.IsMatch(SpeechText.Normalize(text),@"\b(good morning|good evening|good afternoon|how are you|how s it going|what s up)\b")&&!Regex.IsMatch(SpeechText.Normalize(text),@"\b(mayday|emergency|missile|hit|fire|request|assist|support|inbound|takeoff|landing)\b");
        internal static bool Banter(string text)=>Regex.IsMatch(SpeechText.Normalize(text),@"\b((?:go )?fuck yourself|fuck you)\b")&&!Regex.IsMatch(SpeechText.Normalize(text),@"\b(mayday|emergency|missile|hit|fire|request|assist|support|inbound|help)\b");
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
