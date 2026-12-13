using System.Collections.Generic;
namespace RadioChatter.Comms {
    internal sealed class EasterTurn {
        internal readonly bool Overwatch;internal readonly string Key;
        internal EasterTurn(string key,bool overwatch=false){Key=key;Overwatch=overwatch;}
    }
    internal static class EasterConversation {
        internal static bool IsSpecial(string name)=>name=="Lawnmower 1"||name=="Dominican Papi 6-9"||name=="Solo 1";
        internal static List<EasterTurn> Opening(string character)=>character=="solo"?new List<EasterTurn>{new EasterTurn("easter_intro"),new EasterTurn("easter/solo-identify",true),new EasterTurn("easter_reply_unassigned"),new EasterTurn("easter/solo-assigned",true),new EasterTurn("easter_reply_callsign")}:character=="papi"?new List<EasterTurn>{new EasterTurn("easter_intro"),new EasterTurn("easter/papi-drop-name",true),new EasterTurn("easter_reply_name"),new EasterTurn("easter/papi-name-accepted",true)}:new List<EasterTurn>{new EasterTurn("easter_intro"),new EasterTurn("easter/lawnmower-ack",true),new EasterTurn("easter_reply_intro")};
        internal static List<EasterTurn> Routine(string character,int cycle,bool damaged){
            if(character=="solo")return cycle%3==0?new List<EasterTurn>{new EasterTurn("easter_nervous_company"),new EasterTurn("easter/solo-company",true)}:new List<EasterTurn>{new EasterTurn("easter_routine")};
            if(damaged)return new List<EasterTurn>{new EasterTurn("easter_damaged_status")};
            if(cycle%3==2)return new List<EasterTurn>{new EasterTurn("easter_routine")};
            if(character=="papi")return cycle%3==0?new List<EasterTurn>{new EasterTurn("easter/papi-music",true),new EasterTurn("easter_reply_music"),new EasterTurn("easter/papi-music-reply",true)}:new List<EasterTurn>{new EasterTurn("easter_lunch"),new EasterTurn("easter/papi-lunch",true),new EasterTurn("easter_reply_lunch")};
            return cycle%3==0?new List<EasterTurn>{new EasterTurn("easter/lawnmower-training",true),new EasterTurn("easter_reply_training"),new EasterTurn("easter/lawnmower-training-reply",true)}:new List<EasterTurn>{new EasterTurn("easter_pay"),new EasterTurn("easter/lawnmower-pay",true)};
        }
        internal static List<EasterTurn> Critical(string character)=>new List<EasterTurn>{new EasterTurn("easter_critical"),new EasterTurn("easter/"+character+"-mayday",true)};
        internal static List<EasterTurn> FindRadio()=>new List<EasterTurn>{new EasterTurn("easter_find_radio"),new EasterTurn("easter_music_on"),new EasterTurn("easter/lawnmower-music",true),new EasterTurn("easter_music_reply"),new EasterTurn("easter/lawnmower-music-reply",true)};
        internal static List<EasterTurn> Landing(string character)=>new List<EasterTurn>{new EasterTurn("easter_landed"),new EasterTurn("easter/"+character+"-landed",true)};
        internal static bool MissileRelease(string text){string call=SpeechText.Normalize(RadioText.FormatPlayerWeaponCall(text));return call=="rifle"||call=="magnum"||call=="fox one"||call=="fox two"||call=="fox three";}
        internal static string LawnmowerFollowup(string file){
            string name=System.IO.Path.GetFileName(file??"");if(!name.StartsWith("LM-THOMAS-",System.StringComparison.Ordinal))return null;
            string take=name.Substring(10).Replace("-clean.wav","");
            switch(take){case "04":return "easter/lawnmower-extra-02";case "05":return "easter/lawnmower-extra-03";case "07":return "easter/lawnmower-extra-04";case "08":return "easter/lawnmower-extra-05";case "09A":return "easter/lawnmower-extra-06";case "12A":return "easter/lawnmower-extra-07";case "14":return "easter/lawnmower-extra-08";case "15":return "easter/lawnmower-extra-09";case "23":return "easter/lawnmower-extra-10";case "25":return "easter/lawnmower-extra-11";case "30":return "easter/lawnmower-extra-12";default:return null;}
        }
        internal static void AddFollowup(List<EasterTurn> turns,int step,string key){
            if(key==null)return;var follow=new EasterTurn(key,true);
            if(step+1<turns.Count&&turns[step+1].Overwatch)turns[step+1]=follow;else turns.Insert(step+1,follow);
        }
        internal static bool PriorityBroadcast(RadioEventType type)
        {
            switch(type)
            {
                case RadioEventType.EasterEggIntro:
                case RadioEventType.EasterEggLossBurst:
                case RadioEventType.EasterEggFinalCall:
                case RadioEventType.EasterEggChatter:
                case RadioEventType.EasterEggControl:
                case RadioEventType.EasterEggEmergency:
                case RadioEventType.EasterEggEvent:
                    return true;
                default: return false;
            }
        }
        internal static bool PreemptsRoutine(RadioEventType type)=>type==RadioEventType.EasterEggIntro||type==RadioEventType.EasterEggFinalCall;
        internal static bool IntroCanInterrupt(RadioRole role,RadioEventType type,int priority)
        {
            if(priority>=3 || RadioRoles.IsPlayerRole(role) || role==RadioRole.Player || role==RadioRole.System || role==RadioRole.Tower)return false;
            switch(type)
            {
                case RadioEventType.GroundSupportHail:
                case RadioEventType.GroundSupportLead:
                case RadioEventType.SupportCoordination:
                case RadioEventType.CounterBatteryOffer:
                case RadioEventType.NavalRequest:
                case RadioEventType.NavalCoordination:
                    return false;
                default: return true;
            }
        }
        internal static bool OperationalWait(TransmissionQueue queue){for(int i=0;i<queue.Count;i++)if(queue[i].Channel==RadioNet.Command&&queue[i].Priority>=CommsDirector.VoiceResponsePriority)return true;return false;}
    }
}
