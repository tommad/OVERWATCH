using System;
using System.Collections.Generic;
using System.Text;
using RadioChatter.Game;
namespace RadioChatter.Speech
{
    internal static class SpeechRecognitionVocabulary
    {
        internal const int MaxChars=850;
        internal static string Build(string player,string controller,Snapshot snapshot,Func<uint,string> callsign)=>BuildWithPriority(player,controller,snapshot,callsign,null);
        internal static string BuildWithPriority(string player,string controller,Snapshot snapshot,Func<uint,string> callsign,IEnumerable<string> priorityCallsigns,string activeTower = null)
        {
            var prompt=new StringBuilder("Military radio vocabulary: ");var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string> add=value=>{
                if(string.IsNullOrWhiteSpace(value))return;
                value=value.Replace('\r',' ').Replace('\n',' ').Trim();
                if(value.Length>80||!seen.Add(value)||prompt.Length+value.Length+2>MaxChars)return;
                prompt.Append(value).Append(", ");
            };
            add(player);add(controller);add("Tower");add("request clearance delivery, request a callsign");
            if(activeTower!=null){add(activeTower);add("field in sight, runway in sight, negative visual, go around");}
            if(priorityCallsigns!=null)foreach(string target in priorityCallsigns)add(target);
            add("CAS, CAP, SEAD, RTB, Winchester, ETA");
            add("radio check, check in, request approach, takeoff, landing, runway");
            add("picture, vector, inbound, assist, support, bearing, missile, helicopter, convoy");
            if(snapshot!=null&&snapshot.InMission&&snapshot.Player.Valid)
            {
                var units=new List<UnitLifecycleInfo>();
                foreach(var u in snapshot.UnitLifecycles)if(u.IsFriendly&&!u.Disabled&&!u.IsPlayer)units.Add(u);
                units.Sort((a,b)=>Distance(a.Position,snapshot.Player.Position).CompareTo(Distance(b.Position,snapshot.Player.Position)));
                int count=0;
                foreach(var unit in units){string name=callsign?.Invoke(unit.Id);if(string.IsNullOrEmpty(name)||seen.Contains(name))continue;add(name);if(++count>=8)break;}
                var places=new List<AirbaseInfo>(snapshot.RadioLocations);
                places.Sort((a,b)=>Distance(a.Position,snapshot.Player.Position).CompareTo(Distance(b.Position,snapshot.Player.Position)));
                for(int i=0;i<Math.Min(3,places.Count);i++)add(places[i].Name);
            }
            foreach(string name in new[]{"Hunter","Ghost","Sentinel","Wrench","Packhorse","Pathfinder","Mako","Kraken","Albacore","Shard","Junebug","Viper","Hornet","Colt","Cujo","Gunfighter","Bigbird","Mystic","Warlock","Wizard","Mage","Flounder","Puffer","Skipper"})add(name);
            if(prompt.Length>=2)prompt.Length-=2;
            return prompt.ToString();
        }
        private static double Distance(GPos a,GPos b){double x=a.x-b.x,z=a.z-b.z;return x*x+z*z;}
    }
}
