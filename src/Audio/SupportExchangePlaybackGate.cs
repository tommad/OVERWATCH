using RadioChatter.Comms;
namespace RadioChatter.Audio
{
    // Audio readiness is not conversational order. A holding clip is not a handoff.
    internal sealed class SupportExchangePlaybackGate
    {
        internal static bool IsControllerLead(RadioEventType type)=>type==RadioEventType.SupportHandoff||type==RadioEventType.CounterBatteryControl||type==RadioEventType.CasSupportComplete;
        private string _expected;
        private float _queuedAt;
        private bool _playing;private float _leadFinishedAt=float.NegativeInfinity;
        private bool _replyPending;
        private string _acknowledgement;
        private RadioEventType _replyType=RadioEventType.GroundSupportAcknowledged,_leadType=RadioEventType.SupportHandoff;
        private System.Func<bool> _valid;
        private System.Func<bool> _ackValid;
        internal void Begin(string text,float now){_replyType=RadioEventType.GroundSupportAcknowledged;_leadType=RadioEventType.SupportHandoff;BeginCore(text,now);_valid=null;}
        internal void BeginCounterBattery(string text,float now,System.Func<bool> valid){_replyType=RadioEventType.GroundSupportAcknowledged;_leadType=RadioEventType.CounterBatteryControl;BeginCore(text,now);_valid=valid;}
        internal void BeginCompletion(string text,float now,System.Func<bool> valid=null){_replyType=RadioEventType.GroundSupportCompleted;_leadType=RadioEventType.CasSupportComplete;BeginCore(text,now);_valid=valid;}
        private void BeginCore(string text,float now){_leadFinishedAt=float.NegativeInfinity;_expected=text;_queuedAt=now;_playing=false;_replyPending=true;_acknowledgement=null;_ackValid=null;}
        internal void Started(string text){if(_expected==text)_playing=true;}
        internal void Finished(string text,float now=-1){if(_expected==text){_expected=null;_playing=false;_leadFinishedAt=now<0?_queuedAt:now;}}
        internal void ExpectAcknowledgement(string text,System.Func<bool> valid=null){if(_replyPending){_acknowledgement=text;_ackValid=valid;}}
        internal void Acknowledged(string text){if(_replyPending&&_acknowledgement==text)Cancel();}
        internal void Cancel(){_expected=null;_playing=false;_replyPending=false;_acknowledgement=null;_valid=_ackValid=null;}
        internal bool CanPlay(RadioEventType type,int priority,float now)
        {
            // Global Command traffic must not wait for a unit's pending task handoff.
            // The audio lane still waits for the current transmission to finish.
            if(type==RadioEventType.EasterEggIntro||type==RadioEventType.EasterEggLossBurst||type==RadioEventType.EasterEggFinalCall||type==RadioEventType.CommandAuthorization||type==RadioEventType.CommandMission||type==RadioEventType.TowerAirborne)return true;
            if(_replyPending&&_valid!=null&&!_valid())Cancel();
            if(_replyPending&&_ackValid!=null&&!_ackValid())Cancel();
            if(_replyPending&&!_playing&&now-_queuedAt>=90f)Cancel();
            if(type==_replyType)return CanAcknowledge(now);
            if(_replyPending&&type==RadioEventType.CasBriefing&&_expected==null&&now-_leadFinishedAt<12f)return false;
            return !_replyPending||_expected==null||type==_leadType||type==RadioEventType.SupportHandoff||type==RadioEventType.CriticalThreat||
                type==RadioEventType.MissileThreat||type==RadioEventType.NavalBrace||type==RadioEventType.NavalSinking||type==RadioEventType.PlayerEjectionCall;
        }
        internal bool CanAcknowledge(float now)
        {
            if(_expected==null)return true;
            // Bounded fail-safe if an unavailable handoff never produces real audio.
            if(!_playing&&now-_queuedAt>=90f){Cancel();return true;}
            return false;
        }
    }
}
