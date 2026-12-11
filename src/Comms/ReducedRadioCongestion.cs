using System;using System.Collections.Generic;using RadioChatter.Game;
namespace RadioChatter.Comms {
    internal sealed class ReducedRadioCongestionPolicy {
        readonly Dictionary<RadioNet,float> _next=new Dictionary<RadioNet,float>();
        bool _enabled;int _mission,_faction;float _lastTime;
        internal const float RoutineSpacing=60f;
        internal bool Observe(bool enabled,int mission,int faction,float now){
            bool enabledNow=enabled&&!_enabled;
            if(enabled!=_enabled||mission!=_mission||faction!=_faction||now<_lastTime)_next.Clear();
            _enabled=enabled;_mission=mission;_faction=faction;_lastTime=now;return enabledNow;
        }
        internal float NextAllowed(RadioNet net)=>_next.TryGetValue(net,out var next)?next:float.NegativeInfinity;
        internal bool CanQueue(bool enabled,bool routine,RadioNet net,float now){
            if(!enabled||!routine)return true;
            if(float.IsNaN(now)||float.IsInfinity(now))return false;
            return now>=NextAllowed(net);
        }
        internal void Queued(bool enabled,bool routine,RadioNet net,float now){if(enabled&&routine&&!float.IsNaN(now)&&!float.IsInfinity(now))_next[net]=now+RoutineSpacing;}
        internal static bool Routine(RadioRole role,RadioEventType type,int priority,bool quietGround=false,bool routineConversationStart=false){
            if(RadioRoles.IsPlayerRole(role)||role==RadioRole.Tower||priority>=CommsDirector.VoiceResponsePriority)return false;
            if(type==RadioEventType.PictureUpdate)return role==RadioRole.Awacs&&priority<=35;
            if(priority>10)return false;
            if(type==RadioEventType.BattlefieldChatter)return role==RadioRole.Game;
            if(type==RadioEventType.GroundRoutineChatter)return role==RadioRole.Game&&quietGround;
            if(type==RadioEventType.NavalContact)return role==RadioRole.Game;
            return routineConversationStart&&(type==RadioEventType.EasterEggChatter||type==RadioEventType.EasterEggControl);
        }
    }
    internal sealed partial class CommsDirector {
        readonly ReducedRadioCongestionPolicy _radioCongestion=new ReducedRadioCongestionPolicy();
        void UpdateRadioCongestion(Snapshot snapshot){
            if(_radioCongestion.Observe(_config.ReducedRadioCongestion.Value,snapshot.MissionInstanceId,snapshot.LocalFactionInstanceId,snapshot.Time))_queue.RemoveAll(item=>item.ReducedRoutine);
        }
        bool IsReducedRoutineCandidate(RadioRole role,RadioEventType type,int priority){
            bool quietGround=_plannedRoutine!=null&&!_plannedRoutine.UnderAttack&&!_plannedRoutine.Engaging&&_plannedRoutine.Delivery=="composed";
            return ReducedRadioCongestionPolicy.Routine(role,type,priority,quietGround,_easter.Scene==1&&_easter.Step==0);
        }
    }
}
