using System;
using System.Collections.Generic;
namespace RadioChatter.Comms {
    internal enum EasterThreatKind { Unit, Launch, Missile }
    internal struct EasterRescueTicket { internal int Token; internal string Key,Rescuer; }
    internal sealed class EasterRescueLedger {
        sealed class Threat { internal uint Id,Source; internal EasterThreatKind Kind; internal float At,RemovedAt; internal bool Removed; internal string Rescuer; internal float Credit; }
        readonly Dictionary<uint,Threat> _threats=new Dictionary<uint,Threat>();
        int _mission,_faction,_version,_reservation,_severity;bool _overflow;
        float _lastNow,_lastAttack=float.NegativeInfinity,_lastThanks=float.NegativeInfinity;
        internal uint Subject {get;private set;}
        internal int Count=>_threats.Count;
        internal void Clear(){Subject=0;_mission=_faction=0;_version++;_reservation=_severity=0;_overflow=false;_threats.Clear();_lastNow=0;_lastAttack=_lastThanks=float.NegativeInfinity;}
        internal void Bind(int mission,int faction,uint subject,float now){
            if(Subject!=subject||_mission!=mission||_faction!=faction||now<_lastNow){Clear();Subject=subject;_mission=mission;_faction=faction;}
            _lastNow=now;
        }
        internal void Severity(int rank){_severity=Math.Max(_severity,rank);}
        internal bool Observe(uint threat,uint source,EasterThreatKind kind,float now){
            if(Subject==0||threat==0||threat==Subject||float.IsNaN(now)||float.IsInfinity(now))return false;
            if(now-_lastAttack>90){_threats.Clear();_overflow=false;_reservation=0;_version++;}
            _lastAttack=now;
            if(kind==EasterThreatKind.Launch)foreach(var t in _threats.Values)if(t.Kind==EasterThreatKind.Missile&&t.Source==threat&&!t.Removed)return true;
            if(kind==EasterThreatKind.Missile&&source!=0&&_threats.TryGetValue(source,out var launcher)&&launcher.Kind==EasterThreatKind.Launch)_threats.Remove(source);
            if(_threats.TryGetValue(threat,out var existing)){
                if(existing.Removed)return false;
                existing.At=now;if(kind==EasterThreatKind.Unit)existing.Kind=kind;return true;
            }
            if(_threats.Count>=32){_overflow=true;return false;}
            _threats[threat]=new Threat{Id=threat,Source=source,Kind=kind,At=now};_reservation=0;_version++;return true;
        }
        internal bool Destroyed(uint id,string rescuer,float credit,float now){
            if(!_threats.TryGetValue(id,out var threat)||float.IsNaN(now)||float.IsInfinity(now))return false;
            if(!threat.Removed){threat.Removed=true;threat.RemovedAt=now;}
            if(PlayerCallsignRoster.IsFalcon(rescuer)&&credit>0&&!float.IsNaN(credit)&&!float.IsInfinity(credit)&&credit>threat.Credit){threat.Rescuer=rescuer;threat.Credit=credit;}
            return true;
        }
        internal bool Ready(int token){
            if(token==0||token!=_reservation||_overflow||_threats.Count==0)return false;
            foreach(var t in _threats.Values)if(!t.Removed)return false;return true;
        }
        internal bool TryReserve(float now,bool alive,bool emergency,bool grounded,out EasterRescueTicket ticket){
            ticket=default;if(!alive||Subject==0||_overflow||_reservation!=0||_threats.Count==0||now-_lastThanks<60||emergency&&!grounded)return false;
            Threat winner=null;float removedAt=float.NegativeInfinity;
            foreach(var t in _threats.Values){
                if(!t.Removed||now-t.At>90)return false;
                removedAt=Math.Max(removedAt,t.RemovedAt);
                if(t.Rescuer!=null&&(winner==null||t.RemovedAt>winner.RemovedAt||t.RemovedAt==winner.RemovedAt&&t.Credit>winner.Credit))winner=t;
            }
            if(winner==null||now-removedAt<1||now-removedAt>30)return false;
            _reservation=++_version;
            ticket=new EasterRescueTicket{Token=_reservation,Rescuer=winner.Rescuer,Key=_severity>=2?"easter_saved_critical":winner.Kind==EasterThreatKind.Missile?"easter_saved_relief":"easter_saved_kill"};return true;
        }
        internal void Finished(int token,float now){if(!Ready(token))return;_lastThanks=now;_threats.Clear();_reservation=0;_severity=0;_version++;}
        internal void Release(int token){if(_reservation==token)_reservation=0;}
    }
    internal static class EasterRescueFacts { internal static EasterRescueLedger Current; }
}
