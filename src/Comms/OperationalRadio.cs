using System;
using System.Collections.Generic;
using RadioChatter.Game;
using RadioChatter.Speech;
using static RadioChatter.Comms.SpeechText;

namespace RadioChatter.Comms
{
    // Offers are based solely on spotted moving ground vehicles. Hidden AA is never ruled out.
    internal sealed class OperationalRadio
    {
        private struct Loss { internal float Time; internal bool Friendly; }
        private readonly Queue<Loss> _losses = new Queue<Loss>();
        private readonly Dictionary<uint, bool> _alive = new Dictionary<uint, bool>();
        private readonly Dictionary<uint, float> _offered = new Dictionary<uint, float>();
        private uint _target;
        private GPos _lastPosition;
        private float _lastObserved, _nextOffer, _offeredAt;
        private bool _accepted;
        private string _base;
        private uint _heardTarget;
        private int _heardAircraft;
        private float _heardAt;
        internal uint OfferedTarget => _target;
        internal void MarkOfferHeard(uint target,int aircraft,float now)
        {
            if (target == 0 || target != _target) return;
            _heardTarget = target; _heardAircraft = aircraft; _heardAt = now;
        }
        internal bool HeardCurrentOffer(int aircraft,float capturedAt,float now)
        {
            return !_accepted && _target != 0 && _heardTarget == _target && _heardAircraft == aircraft &&
                _offeredAt <= _heardAt && _heardAt <= capturedAt && capturedAt <= now &&
                now - _lastObserved <= 60 && now - _offeredAt <= 90;
        }
        internal bool TryGetAcceptedPosition(out GPos position)
        { position = _lastPosition; return _target != 0 && _accepted; }
        internal void ClearTask() { _target=0; _heardTarget=0; _accepted=false; _base=null; }
        internal bool Destroyed(uint id)
        {if(id==0||id!=_target)return false;bool completed=_accepted;ClearTask();return completed;}
        internal void Reset()
        { _losses.Clear(); _alive.Clear(); _offered.Clear(); ClearTask(); _nextOffer=0; }
        internal void Observe(Snapshot snapshot)
        {
            foreach(var unit in snapshot.UnitLifecycles)
            {
                if (unit.IsMissile || (!unit.IsAircraft && !unit.IsGroundVehicle)) continue;
                bool wasAlive;
                if (_alive.TryGetValue(unit.Id, out wasAlive) && wasAlive && unit.Disabled)
                    _losses.Enqueue(new Loss {Time=snapshot.Time, Friendly=unit.IsFriendly});
                _alive[unit.Id] = !unit.Disabled;
            }
            while(_losses.Count>0 && snapshot.Time-_losses.Peek().Time>180f) _losses.Dequeue();
        }
        internal string Mood(float now)
        {
            int friendly=0, enemy=0;
            foreach(var loss in _losses) if(now-loss.Time<=180f) { if(loss.Friendly)friendly++;else enemy++; }
            if(friendly>=4 && friendly>enemy*1.5+2) return "losing";
            if(enemy>=4 && enemy>friendly*1.5+2) return "winning";
            return "steady";
        }
        internal string UpdateOpportunity(Snapshot s, string pilot, string station, bool allowOffers = true)
        {
            if(_target!=0)
            {
                foreach(var u in s.UnitLifecycles) if(u.Id==_target && u.Disabled) { _target=0;_accepted=false;break; }
                foreach(var c in s.Contacts) if(c.Id==_target && c.Observed) { _lastPosition=c.Position;_lastObserved=s.Time; }
                if(s.Time-_lastObserved>60f || (!_accepted && s.Time-_offeredAt>90f)) { _target=0;_accepted=false; }
                if(_target!=0) return null;
            }
            if(!allowOffers || s.Time<_nextOffer || s.Player.Grounded) return null;
            _nextOffer=s.Time+20f;
            foreach(var c in s.Contacts)
            {
                if(!c.Observed || c.IsAircraft || c.IsMissile || c.Velocity.sqrMagnitude<9 ||
                    GPos.Distance2D(s.Player.Position,c.Position)>40000f || !GroundVehicle(s,c.Id)) continue;
                float previous;
                if(_offered.TryGetValue(c.Id,out previous) && s.Time-previous<300f) continue;
                int vehicles=0;bool aa=false;
                foreach(var other in s.Contacts)
                {
                    if(!other.Observed) continue;
                    float distance=GPos.Distance2D(c.Position,other.Position);
                    if(distance<6000f && (other.IsAirDefense || AntiAirName(other.DisplayName))) aa=true;
                    if(distance<1200f && !other.IsAircraft && !other.IsMissile && other.Velocity.sqrMagnitude>=9 && GroundVehicle(s,other.Id)) vehicles++;
                }
                if(aa || vehicles<2) continue;
                foreach(var airbase in s.FriendlyAirbases)
                {
                    float distance=GPos.Distance2D(c.Position,airbase.Position);
                    if(distance<2000f || distance>20000f) continue;
                    float closing=((airbase.Position.x-c.Position.x)*c.Velocity.x+(airbase.Position.z-c.Position.z)*c.Velocity.z)/distance;
                    if(closing<3f) continue;
                    _target=c.Id;_lastPosition=c.Position;_lastObserved=s.Time;_offeredAt=s.Time;_accepted=false;_base=airbase.Name;
                    _offered[c.Id]=s.Time;_nextOffer=s.Time+120f;
                    return pilot+", "+station+". Strike opportunity: moving vehicles heading toward "+_base+". No nearby AA spotted. Say accept strike task for a vector." + (Mood(s.Time) == "winning" && c.Id % 10 == 3 ? " Let's spoil their afternoon." : "");
                }
            }
            return null;
        }
        private static bool GroundVehicle(Snapshot s,uint id)
        { foreach(var u in s.UnitLifecycles)if(u.Id==id)return u.IsGroundVehicle&&!u.Disabled&&!u.IsFriendly;return false; }
        internal static bool AntiAirName(string name)
        {
            string n=(name??"").ToLowerInvariant();
            return n.Contains("sam")||n.Contains("spaag")||n.Contains("aaa")||n.Contains("air defense")||n.Contains("air defence")||n.Contains("aerosentry");
        }
        internal bool TryReply(Snapshot s,string transcript,string pilot,string station,out string reply)
        {
            reply=null;string t=Normalize(transcript);
            if(!t.Contains("strike task")&&!t.Contains("strike opportunity"))return false;
            if(!(t.Contains("accept")||t.Contains("take")||t.Contains("vector")||t.Contains("decline")||t.Contains("unable")))return false;
            if(!VoiceIntentParser.ContainsSpokenCallsign(transcript,pilot))return false;
            if(_target==0 || s.Time-_lastObserved>60f) {reply=pilot+", "+station+". No current strike opportunity. Stand by.";return true;}
            if(t.Contains("decline")||t.Contains("unable")) {_target=0;_accepted=false;reply=pilot+", roger, strike task declined.";return true;}
            _accepted=true;
            reply=pilot+", "+station+". Task: vehicles near "+_base+". Bearing "+
                NumberSpeech.Bearing(GPos.Bearing(s.Player.Position,_lastPosition))+", "+RadioText.FormatRange(GPos.Distance2D(s.Player.Position,_lastPosition),s.Units)+". AA unconfirmed.";
            return true;
        }
    }
}
