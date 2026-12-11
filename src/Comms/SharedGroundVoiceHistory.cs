using System;using System.Collections.Generic;using System.Text.RegularExpressions;
namespace RadioChatter.Comms
{
    internal sealed class SharedGroundVoiceHistory
    {
        private readonly Dictionary<string,float> _heard=new Dictionary<string,float>();
        private static string Key(string voice,string callsign,string text)
        {
            if(string.IsNullOrEmpty(voice)||string.IsNullOrEmpty(callsign))return null;
            string spoken=callsign;int at=callsign.LastIndexOf(' ');if(at>=0&&int.TryParse(callsign.Substring(at+1),out int n))spoken=callsign.Substring(0,at+1)+RadioChatter.Speech.NumberSpeech.Natural(n);
            string body=Regex.Replace(text??"",@"\b"+Regex.Escape(callsign)+@"\b"," ",RegexOptions.IgnoreCase);body=Regex.Replace(body,@"\b"+Regex.Escape(spoken)+@"\b"," ",RegexOptions.IgnoreCase);
            return voice+"\n"+Regex.Replace(body.ToLowerInvariant(),@"[^a-z0-9]+"," ").Trim();
        }
        internal bool Allows(string voice,string callsign,string text,float now){string key=Key(voice,callsign,text);return key==null||!_heard.TryGetValue(key,out float at)||now-at>=180;}
        internal void Heard(string voice,string callsign,string text,float now){string key=Key(voice,callsign,text);if(key==null)return;if(_heard.Count>=512&&!_heard.ContainsKey(key)){string oldest=null;float at=float.PositiveInfinity;foreach(var p in _heard)if(p.Value<at){at=p.Value;oldest=p.Key;}if(oldest!=null)_heard.Remove(oldest);}_heard[key]=now;}
        internal void Clear(){_heard.Clear();}
    }
}
