using System;
using System.Collections.Generic;
namespace RadioChatter.Comms {
    internal static class PilotEventMemory {
        private sealed class State {internal bool Dead,Ejected;internal int Rank;internal float At=float.NegativeInfinity;}
        private static readonly Dictionary<uint,State> States=new Dictionary<uint,State>();
        internal static int Epoch {get;private set;}
        internal static void Reset(){States.Clear();Epoch++;}
        internal static bool Track(uint id){if(id==0)return false;if(States.ContainsKey(id))return true;if(States.Count>=4096)return false;States[id]=new State();return true;}
        internal static int Severity(float before,float after,float detached,bool criticalPart) {
            if(float.IsNaN(before)||float.IsNaN(after)||float.IsNaN(detached)||float.IsInfinity(before)||float.IsInfinity(after)||float.IsInfinity(detached)||before-after<2)return 0;
            float basis=Math.Max(100,before),remaining=after/basis,hit=(before-after)/basis;
            if((criticalPart&&remaining<=.15f)||detached>=.35f)return 3;
            if((criticalPart&&remaining<=.5f)||detached>=.10f||hit>=.30f)return 2;
            return 1;
        }
        internal static bool Offer(uint id,int rank,float now) {
            if(id==0||rank<1||rank>4||float.IsNaN(now))return false;
            if(!States.TryGetValue(id,out var s)){if(States.Count>=4096)return false;States[id]=s=new State();}
            if(s.Dead||s.Ejected)return false;
            if(rank==4){s.Ejected=true;s.Rank=4;s.At=now;return true;}
            if(rank<=s.Rank&&now-s.At<60)return false;
            s.Rank=rank;s.At=now;return true;
        }
        internal static void Destroyed(uint id){if(Track(id))States[id].Dead=true;}
        internal static bool Dead(uint id)=>States.TryGetValue(id,out var s)&&s.Dead;
        internal static bool Ejected(uint id)=>States.TryGetValue(id,out var s)&&s.Ejected;
        internal static bool ChatterAllowed(uint id)=>!States.TryGetValue(id,out var s)||(!s.Dead&&!s.Ejected);
        internal static bool Valid(uint id,int rank,int epoch,float at,float now) {
            if(epoch!=Epoch||now-at>10||!States.TryGetValue(id,out var s)||s.Rank!=rank)return false;
            return rank==4?s.Ejected:!s.Dead&&!s.Ejected;
        }
    }
}
