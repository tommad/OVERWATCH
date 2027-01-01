using System;
using System.Collections.Generic;
using System.Linq;
namespace Overwatch.Comms
{
    internal struct PendingTransmission
    {
        public RadioRole Role;
        public RadioEventType Type;
        public string Text;
        public int Priority;
        public float CreatedAt;
        public float AvailableAt;
        public float ExpiresAt;
        public float DisplaySeconds;
        public uint SubjectId;
        public bool BypassStartupHold;
        public string RecordedVoice;
        public RadioNet Channel;
        public bool ReducedRoutine;
        // Only actual clearances have these callbacks. Holds and queue reports
        // share the same radio event IDs and must not consume a later grant.
        public Func<bool> ClearanceValid;
        public Action ClearanceDropped;
    }


    internal sealed class TransmissionQueue
    {
        const int Capacity=512,HistoryCapacity=2048;
        readonly List<PendingTransmission> pending=new List<PendingTransmission>();
        readonly Dictionary<string,float> textHistory=new Dictionary<string,float>(StringComparer.Ordinal);
        readonly Dictionary<RadioEventType,float> typeHistory=new Dictionary<RadioEventType,float>();
        readonly float retention;
        public TransmissionQueue(float duplicateWindowSeconds){retention=Math.Max(0,duplicateWindowSeconds)*2;}
        public int Count=>pending.Count;
        public PendingTransmission this[int index]=>pending[index];
        public bool Add(PendingTransmission item, bool urgent=false, bool separate=false)
        {
            List<Action> dropped=null;
            if(urgent)
            {
                pending.RemoveAll(old=>{
                    if(old.Priority>=item.Priority || separate && old.Channel!=item.Channel)return false;
                    if(old.ClearanceDropped!=null)
                    {
                        if(dropped==null)dropped=new List<Action>();
                        dropped.Add(old.ClearanceDropped);
                    }
                    return true;
                });
            }
            if(pending.Count>=Capacity)
            {
                int weakest=Enumerable.Range(0,pending.Count).OrderBy(i=>pending[i].Priority).ThenBy(i=>pending[i].CreatedAt).First();
                if(pending[weakest].Priority>=item.Priority)return false;
                var evicted=pending[weakest];
                pending.RemoveAt(weakest);
                if(evicted.ClearanceDropped!=null)
                {
                    if(dropped==null)dropped=new List<Action>();
                    dropped.Add(evicted.ClearanceDropped);
                }
            }
            // An involuntary eviction must rearm the clearance. Admit the new
            // call first because deck withdrawal can itself queue a response.
            pending.Add(item);
            if(dropped!=null)foreach(var notify in dropped)notify();
            return true;
        }
        public void RemoveAt(int index)=>pending.RemoveAt(index);
        public int RemoveAll(Predicate<PendingTransmission> match)=>pending.RemoveAll(match);
        public void Clear()=>pending.Clear();
        public void ClearDedupLog(){textHistory.Clear();typeHistory.Clear();}
        public bool IsOnCooldown(RadioEventType type,float now,float cooldownSeconds)=>cooldownSeconds>0&&typeHistory.TryGetValue(type,out float then)&&now<then+cooldownSeconds;
        public bool IsDuplicate(string text,float now,float duplicateWindowSeconds)=>duplicateWindowSeconds>0&&text!=null&&textHistory.TryGetValue(text,out float then)&&now<then+duplicateWindowSeconds;
        public void MarkQueued(string text,RadioEventType type,float now)
        {
            typeHistory[type]=now;
            if(text==null)return;
            if(textHistory.Count>=HistoryCapacity)
            {
                foreach(string key in textHistory.Where(e=>e.Value+retention<=now).Select(e=>e.Key).ToArray())textHistory.Remove(key);
                if(textHistory.Count>=HistoryCapacity)textHistory.Remove(textHistory.OrderBy(e=>e.Value).First().Key);
            }
            textHistory[text]=now;
        }
        public bool TrySelectNext(float now,Func<PendingTransmission,bool> isStale,Func<PendingTransmission,bool> shouldHold,Action<PendingTransmission> hold,out PendingTransmission next)
        {
            next=default;
            var eligible=new List<PendingTransmission>();
            var deferred=new List<PendingTransmission>();
            var held=new List<PendingTransmission>();
            List<Action> dropped=null;
            foreach(var item in pending)
            {
                if(item.ExpiresAt<now||isStale?.Invoke(item)==true||item.ClearanceValid?.Invoke()==false)
                {
                    if(item.ClearanceDropped!=null){
                        if(dropped==null)dropped=new List<Action>();
                        dropped.Add(item.ClearanceDropped);
                    }
                    continue;
                }
                if(item.AvailableAt>now){deferred.Add(item);continue;}
                if(shouldHold?.Invoke(item)==true){held.Add(item);continue;}
                eligible.Add(item);
            }
            pending.Clear();pending.AddRange(deferred);
            var ordered=eligible.OrderByDescending(item=>item.Priority).ThenBy(item=>item.CreatedAt).ToArray();
            if(ordered.Length>0){next=ordered[0];pending.AddRange(ordered.Skip(1));}
            // Callbacks run after queue mutation so a callback may safely enqueue another call.
            foreach(var item in held)hold?.Invoke(item);
            if(dropped!=null)foreach(var notify in dropped)notify();
            return ordered.Length!=0;
        }
    }
}
