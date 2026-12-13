using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using RadioChatter.Game;
using RadioChatter.Speech;
using UnityEngine;
namespace RadioChatter.Comms
{
    internal sealed partial class CasBriefingSession
    {
        private static int TrackNumber(CasTarget target)
        {return int.TryParse((target.Track??"").Replace("Track ",""),out int n)&&n>0?n:0;}
        private static string KindKey(string kind)
        {switch(kind){case "armored vehicle":return "armor";case "ground vehicle":return "vehicle";case "helicopter":return "helicopter";case "aircraft":return "aircraft";case "vessel":return "vessel";case "structure":return "structure";default:return "target";}}
        private static void Counts(List<string> keys,IList<CasTarget> targets)
        {
            var counts=new Dictionary<string,int>();foreach(var t in targets){string k=KindKey(t.Kind);counts[k]=counts.TryGetValue(k,out int n)?n+1:1;}
            foreach(string k in new[]{"armor","vehicle","helicopter","aircraft","vessel","structure","target"})if(counts.TryGetValue(k,out int n))keys.Add("count/"+k+"/"+n);
        }
        private static bool TrackKeys(List<string> keys,CasTarget target,bool bare,bool final)
        {
            int n=TrackNumber(target);if(n==0)return false;string key=(bare?"track-number/":"track/")+n+(final?"/final":"/continuing");
            if(CasComponentLibrary.Current.Has(key)){keys.Add(key);return true;}
            // Higher existing IDs keep all digits. Never modulo or renumber.
            if(!bare)keys.Add("track/prefix");string digits=n.ToString();
            for(int i=0;i<digits.Length;i++)keys.Add("digit/"+digits[i]+(final&&i==digits.Length-1?"/final":"/continuing"));return true;
        }
        private static bool Assignment(List<string> keys,IList<CasTarget> targets)
        {
            if(targets.Count<1||targets.Count>8)return false;
            keys.Add(targets.Count==1?"targets/single-is":"targets/tracks-are");
            for(int i=0;i<targets.Count;i++){if(i>0&&i==targets.Count-1)keys.Add("targets/and");if(!TrackKeys(keys,targets[i],targets.Count>1,i==targets.Count-1))return false;}return true;
        }
        internal bool TryRecorded(Snapshot snapshot,CasReport report,string player,string awacs,bool markers,out string body)
        {
            body=null;if(!CasComponentLibrary.Enabled||report.Revision!=Revision)return false;
            string normalized=Regex.Replace((player??"").ToLowerInvariant(),@"[^a-z0-9]+"," ").Trim();
            if(PlayerCallsignRoster.SlotFor(player)==0||!string.Equals(awacs?.Trim(),"Overwatch",StringComparison.OrdinalIgnoreCase))return false;
            var keys=new List<string>();var bank=CasComponentLibrary.Current;
            if(report.Complete)keys.Add("remaining/complete");
            else if(report.IsBrief)
            {
                var targets=Current();if(targets.Count==0||Remaining!=targets.Count)return false;
                if(!string.IsNullOrWhiteSpace(FriendlyCallsign))
                {string[] name=FriendlyCallsign.ToLowerInvariant().Split(' ');if(name.Length!=2)return false;keys.Add("group/"+name[0]+"/"+name[1]);}
                Counts(keys,targets);if(!Assignment(keys,targets))return false;
                GPos center=default(GPos);foreach(var t in targets){center.x+=t.Position.x;center.y+=t.Position.y;center.z+=t.Position.z;}center.x/=targets.Count;center.y/=targets.Count;center.z/=targets.Count;
                string location=RadioLocation.ForRecording(snapshot,center);
                if(!string.IsNullOrWhiteSpace(location))
                {
                    // An optional landmark must never silence the factual tracks,
                    // bearings and range. The registered caption uses only spoken parts.
                    string phrase="Target area "+(location.StartsWith("at ")?"inside "+location.Substring(3):location)+".";
                    string[] locationKeys=bank.LocationKeys(phrase);if(locationKeys.Length>0)keys.AddRange(locationKeys);
                    else Plugin.Log?.LogWarning("CAS landmark recording unavailable; continuing recorded tracks/bearing/range: "+phrase);
                }
                if(snapshot.Player.Valid&&Finite(snapshot.Player.Position))
                {
                    int bearing=Mathf.RoundToInt(GPos.Bearing(snapshot.Player.Position,center))%360;keys.Add("bearing/"+bearing.ToString("000"));
                    int range=Mathf.Max(1,Mathf.RoundToInt(GPos.Distance2D(snapshot.Player.Position,center)/(snapshot.Units==UnitsSystem.Imperial?1852f:1000f)));
                    string rangeKey="range/"+(snapshot.Units==UnitsSystem.Imperial?"imperial":"metric")+"/"+range;if(bank.Has(rangeKey))keys.Add(rangeKey);else{keys.Add("report/range");string digits=range.ToString();foreach(char digit in digits)keys.Add("digit/"+digit+"/continuing");keys.Add(snapshot.Units==UnitsSystem.Imperial?"report/nautical-miles":"report/klicks");}
                }
                if(FriendlyPosition.HasValue&&Finite(FriendlyPosition.Value))
                {float distance=GPos.Distance2D(center,FriendlyPosition.Value);keys.Add(distance<100?"friendlies/within-100":"friendlies/"+(distance<1000?"close-":"")+Direction(center,FriendlyPosition.Value));}
                // The existing marker phrase mentions the map. Omit it now that
                // assigned tracks appear only on the HUD; keep approved audio intact.
            }
            else
            {
                var destroyed=report.Destroyed;
                if(destroyed.Length>0)
                {
                    if(destroyed.Length<=2){foreach(var t in destroyed){int number=TrackNumber(t);if(number==0)return false;string whole="track-state/"+number+"/destroyed";if(bank.Has(whole))keys.Add(whole);else{if(!TrackKeys(keys,t,false,false))return false;keys.Add("state/destroyed");}}}
                    else keys.Add("kills/summary/"+destroyed.Length);
                    keys.Add("remaining-short/"+Remaining);
                }
                if(report.Added.Length>0)
                {
                    if(report.Added.Length==1){keys.Add("targets/new");if(!TrackKeys(keys,report.Added[0],false,true))return false;Counts(keys,report.Added);}
                    else {Counts(keys,report.Added);if(!Assignment(keys,report.Added))return false;}
                }
                foreach(var t in report.Lost){if(!TrackKeys(keys,t,false,false))return false;keys.Add("state/lost");}
                foreach(var t in report.Reacquired){if(!TrackKeys(keys,t,false,false))return false;keys.Add("state/reacquired");}
            }
            return bank.Register(player+", "+awacs+". ",keys,out body);
        }
    }
}
