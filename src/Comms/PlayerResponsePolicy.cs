using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace Overwatch.Comms
{
    internal struct PlayerResponse {public RadioRole Role;public string Text;}
    internal sealed class PlayerResponsePolicy
    {
        readonly Random random=new Random();int previous=-1;
        static readonly string[] Acknowledgements={"roger that","copy","copy that","wilco","understood","affirmative"};
        static readonly HashSet<RadioEventType> NoReply=new HashSet<RadioEventType>{RadioEventType.GroundRoutineChatter,RadioEventType.CounterBatteryOffer,RadioEventType.CounterBatteryControl,RadioEventType.SupportCoordination,RadioEventType.LostContactCheck,RadioEventType.PostEngagementRequest,RadioEventType.PostEngagementReport,RadioEventType.PostEngagementAck,RadioEventType.GroundSupportHail,RadioEventType.GroundSupportAcknowledged,RadioEventType.GroundSupportVector,RadioEventType.GroundSupportDeclined,RadioEventType.GroundSupportCompleted,RadioEventType.GroundSupportCanceled};
        public static bool CancelsOutstandingAutomaticAcknowledgements(RadioEventType type,string text)=>NoReply.Contains(type)||(text??"").Contains("?")||Regex.IsMatch(text??"",@"what is your (?:eta|e t a)",RegexOptions.IgnoreCase);
        public static bool SuppressesAutomaticAcknowledgements(RadioEventType type,string text)=>type==RadioEventType.BattlefieldChatter||CancelsOutstandingAutomaticAcknowledgements(type,text);
        public PlayerResponse ResponseFor(RadioRole role,RadioEventType type,string text,bool spokenReadbacksEnabled)
        {
            if(role==RadioRole.System||RadioRoles.IsPlayerRole(role)||SuppressesAutomaticAcknowledgements(type,text))return default;
            string content=text??"";
            if(Regex.IsMatch(content,@"missile|defend",RegexOptions.IgnoreCase)||Regex.IsMatch(content,@" is down.*no chute",RegexOptions.IgnoreCase))return default;
            var response=new PlayerResponse();
            if(role==RadioRole.Tower)
            {
                if(spokenReadbacksEnabled&&TowerReadbackMatcher.TryCreate(content,out _))return default;
                response.Role=RadioRole.PlayerTower;response.Text=TowerReadbackFor(content);
                return response;
            }
            response.Role=role==RadioRole.Awacs?RadioRole.PlayerAwacs:RadioRole.PlayerFlight;
            int choices=previous<0?Acknowledgements.Length:Acknowledgements.Length-1;
            int index=random.Next(choices);if(previous>=0&&index>=previous)index++;
            previous=index;response.Text=Acknowledgements[index];return response;
        }
        public static string TowerReadbackFor(string text)
        {
            if(string.IsNullOrWhiteSpace(text))return null;
            string identity=text.Contains(",")?text.Substring(0,text.IndexOf(',')).Trim().Trim(',', '.', ';', ':').Trim():"";
            Match clearance=Regex.Match(text,@"\bcleared (?:for takeoff|for launch|to land|to recover|for recovery)\b.*",RegexOptions.IgnoreCase);
            string phrase=null;
            if(clearance.Success)phrase=clearance.Value;
            else
            {
                Match switching=Regex.Match(text,@"\bswitch\s+(?<station>.+)",RegexOptions.IgnoreCase);
                Match contact=Regex.Match(text,@"\bcontact\s+(?<station>.+?)(?:,|\.| on |$)",RegexOptions.IgnoreCase);
                Match instruction=switching.Success?switching:contact;
                if(instruction.Success)phrase="switching "+instruction.Groups["station"].Value;
            }
            phrase=phrase?.Trim().Trim(',', '.', ';', ':').Trim();
            return string.IsNullOrEmpty(phrase)?null:phrase+(identity.Length>0?", "+identity:"");
        }
    }
}
