using System.Collections.Generic;
namespace RadioChatter.Comms
{
    internal sealed class KillReactionGate
    {
        private float _nextAt=float.NegativeInfinity;
        private readonly Dictionary<uint,float> _groups=new Dictionary<uint,float>();
        internal bool TryReserve(uint group,float now,bool playerKill,int losses,int strength,string delivery,double roll)
        {
            if(!playerKill||strength<1||delivery=="desperate"||(losses>0&&losses*2>=strength)||!(roll>=0&&roll<.15)||float.IsNaN(now)||float.IsInfinity(now)||now<_nextAt||(_groups.TryGetValue(group,out float at)&&now<at))return false;
            if(_groups.Count>=512&&!_groups.ContainsKey(group))return false;
            _nextAt=now+90;_groups[group]=now+300;return true;
        }
        internal void Reset(){_nextAt=float.NegativeInfinity;_groups.Clear();}
    }
}
