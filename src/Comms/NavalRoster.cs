using System;
using System.Collections.Generic;
namespace RadioChatter.Comms {
 internal static class NavalRoster {
  internal static readonly string[] Families={"Flounder","Leviathan","Gator","Orca","Kraken","Barracuda","Albacore","Mako","Moray","Stingray","Manatee","Skipper","Puffer"};
  internal static bool Supports(string callsign){if(string.IsNullOrEmpty(callsign))return false;int at=callsign.LastIndexOf(' ');if(at<1||!int.TryParse(callsign.Substring(at+1),out int n)||n<1)return false;string family=callsign.Substring(0,at);return Array.IndexOf(Families,family)>=0&&n<=(family=="Mako"?10:5)&&callsign==family+" "+n;}
  internal static bool Small(string callsign)=>callsign!=null&&(callsign.StartsWith("Moray ")||callsign.StartsWith("Stingray ")||callsign.StartsWith("Skipper ")||callsign.StartsWith("Puffer "));
  internal static bool Lifeboats(string callsign)=>callsign!=null&&(callsign.StartsWith("Flounder ")||callsign.StartsWith("Leviathan ")||callsign.StartsWith("Gator ")||callsign.StartsWith("Orca ")||callsign.StartsWith("Barracuda "));
  internal static string SelectHelp(NavalSession ship,string kind,int stage,bool surfaceCombatant=false){
   var candidates=new List<string>();
   if(stage>=2){candidates.Add("help_critical");if(ship.Heard.Contains("help_critical"))candidates.Add("help_critical_followup");}
   else if(stage==1){candidates.Add("help_urgent");if(ship.Heard.Count>0)candidates.Add("help_followup");}
   else {string first="help_"+kind;if((ship.Id&1)==0&&(kind=="air"||kind=="surface"&&surfaceCombatant))candidates.Add(first+"_b");candidates.Add(first);if(kind=="air"||kind=="surface"&&surfaceCombatant)candidates.Add(first+"_b");}
   foreach(string key in candidates)if(!ship.Heard.Contains(key))return key;return null;
  }
 }
}
