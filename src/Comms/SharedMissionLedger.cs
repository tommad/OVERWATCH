using System;
using System.Collections.Generic;
using System.Linq;

namespace Overwatch.Comms
{
    internal sealed class SharedMissionContract
    {
        internal uint Key;
        internal FlightMissionRole Role;
        internal uint[] Targets;
        internal readonly Dictionary<uint,float> Members=new Dictionary<uint,float>();
    }
    internal sealed class SharedMissionLedger
    {
        sealed class Reservation {internal uint Owner,Request;internal float Until;internal SharedMissionContract Contract;}
        readonly Dictionary<uint,Reservation> waiting=new Dictionary<uint,Reservation>();
        internal readonly Dictionary<uint,SharedMissionContract> Contracts=new Dictionary<uint,SharedMissionContract>();
        internal SharedMissionContract Find(uint target)=>Contracts.TryGetValue(target,out var keyed)?keyed:Contracts.Values.FirstOrDefault(c=>c.Targets.Contains(target));
        internal bool Reserve(uint owner,uint request,FlightMissionRole role,uint[] targets,bool join,float now,out SharedMissionContract contract)
        {
            Expire(now);contract=null;
            if(owner==0||request==0||role==FlightMissionRole.None||targets==null||targets.Length<1||targets.Length>8||targets.Any(id=>id==0)||targets.Distinct().Count()!=targets.Length)return false;
            if(waiting.ContainsKey(owner))return false;
            var conflicts=Contracts.Values.Where(c=>c.Targets.Intersect(targets).Any()).ToArray();
            if(conflicts.Length>1)return false;
            if(conflicts.Length==1)
            {
                contract=conflicts[0];
                var existing=contract;
                bool member=contract.Members.ContainsKey(owner);
                if(contract.Role!=role||!member&&!join)return false;
                int joining=waiting.Values.Count(r=>r.Contract==existing&&!existing.Members.ContainsKey(r.Owner));
                if(!member&&contract.Members.Count+joining>=8)return false;
                // Joining uses the existing contract's full target set, never a parallel copy.
                if(join&&contract.Members.Count==0)return false;
            }
            else
            {
                if(join||Contracts.Count>=32||Contracts.ContainsKey(targets[0]))return false;
                contract=new SharedMissionContract{Key=targets[0],Role=role,Targets=(uint[])targets.Clone()};Contracts.Add(contract.Key,contract);
            }
            waiting.Add(owner,new Reservation {Owner=owner,Request=request,Until=now+8,Contract=contract});
            return true;
        }
        internal bool Commit(uint owner,uint request,bool accepted,float now)
        {
            if(!waiting.TryGetValue(owner,out var reserve)||reserve.Request!=request)return false;
            waiting.Remove(owner);
            if(!accepted||now>reserve.Until){Prune();return false;}
            foreach(var contract in Contracts.Values)if(contract!=reserve.Contract)contract.Members.Remove(owner);
            reserve.Contract.Members[owner]=now+30;Prune();return true;
        }
        internal void Lease(uint owner,uint active,float now)
        {
            foreach(var contract in Contracts.Values)
            {
                if(!contract.Members.TryGetValue(owner,out var until))continue;
                if(contract.Key==active&&until>=now)contract.Members[owner]=now+30;
                else contract.Members.Remove(owner);
            }
            Prune();
        }
        internal void Release(uint owner){waiting.Remove(owner);foreach(var contract in Contracts.Values)contract.Members.Remove(owner);Prune();}
        internal void Reconcile(ISet<uint> destroyed)
        {
            foreach(var contract in Contracts.Values.ToArray())
            {
                contract.Targets=contract.Targets.Where(id=>!destroyed.Contains(id)).ToArray();
                if(contract.Targets.Length!=0)continue;
                foreach(uint owner in waiting.Where(r=>r.Value.Contract==contract).Select(r=>r.Key).ToArray())waiting.Remove(owner);
                Contracts.Remove(contract.Key);
            }
        }
        internal void Expire(float now)
        {
            foreach(uint owner in waiting.Where(r=>r.Value.Until<now).Select(r=>r.Key).ToArray())waiting.Remove(owner);
            foreach(var contract in Contracts.Values)foreach(uint owner in contract.Members.Where(m=>m.Value<now).Select(m=>m.Key).ToArray())contract.Members.Remove(owner);
            Prune();
        }
        void Prune(){foreach(uint key in Contracts.Where(c=>c.Value.Members.Count==0&&!waiting.Values.Any(r=>r.Contract==c.Value)).Select(c=>c.Key).ToArray())Contracts.Remove(key);}
        internal void Reset(){waiting.Clear();Contracts.Clear();}
    }
}
