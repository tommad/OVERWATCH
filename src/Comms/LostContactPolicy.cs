using System;
namespace RadioChatter.Comms
{
    internal sealed class LostContactSequence
    {
        internal int Step{get;private set;}
        internal bool Queued{get;private set;}
        internal bool Canceled{get;private set;}
        internal bool Done=>Canceled||Step>=5;
        internal float ReadyAt{get;private set;}
        internal float Deadline{get;private set;}
        private readonly float _endsAt;
        internal LostContactSequence(float now){ReadyAt=now+2;Deadline=now+30;_endsAt=now+75;}
        internal static bool Eligible(bool heard,bool accepted,int members,int confirmedLost,int alive,int unresolved)
        {return accepted&&members>0&&alive==0&&confirmedLost+unresolved==members;}
        internal bool Ready(float now)=>!Done&&!Queued&&now>=ReadyAt&&now<=Deadline&&now<=_endsAt;
        internal bool CanPlay(int step,float now)=>!Done&&Queued&&Step==step&&now<=Deadline&&now<=_endsAt;
        internal void MarkQueued(float now){if(!Ready(now))return;Queued=true;Deadline=Math.Min(_endsAt,now+20);}
        internal void Defer(float now,float seconds)
        {if(Done)return;Queued=false;ReadyAt=now+seconds;Deadline=Math.Min(_endsAt,ReadyAt+20);}
        internal void Finished(int step,float now)
        {if(!CanPlay(step,now))return;Queued=false;Step++;ReadyAt=now+(Step<=2?3:4);Deadline=Math.Min(_endsAt,ReadyAt+20);}
        internal void Tick(float now,bool renewedContact){if(renewedContact||now>Deadline||now>_endsAt)Cancel();}
        internal void Cancel(){Canceled=true;Queued=false;}
    }
}
