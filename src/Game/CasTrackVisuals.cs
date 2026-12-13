using System.Collections.Generic;
using RadioChatter.Comms;
namespace RadioChatter.Game
{
    internal static class CasTrackVisuals
    {
        private static readonly Dictionary<string,List<CasTarget>> Owners=new Dictionary<string,List<CasTarget>>();
        private static readonly HashSet<uint> Seen=new HashSet<uint>();
        internal static readonly List<CasTarget> Visible=new List<CasTarget>();
        internal static bool HasMission=>Owners.ContainsKey("mission")||Owners.ContainsKey("counterbattery");
        internal static void Set(string owner,CasBriefingSession session)
        {
            if(!Owners.TryGetValue(owner,out var list))Owners[owner]=list=new List<CasTarget>();list.Clear();
            foreach(var t in session.Targets)if(!t.Destroyed&&!t.Lost)list.Add(t);
            if(list.Count==0)Owners.Remove(owner);Rebuild();
        }
        internal static void Clear(string owner){Owners.Remove(owner);Rebuild();}
        internal static void ClearAll(){Owners.Clear();Visible.Clear();}
        private static void Rebuild()
        {Visible.Clear();Seen.Clear();foreach(var list in Owners.Values)foreach(var t in list)if(Seen.Add(t.Id)&&Visible.Count<8)Visible.Add(t);}
    }
}
