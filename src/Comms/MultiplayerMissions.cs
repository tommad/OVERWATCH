using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirage;
using Overwatch.Game;
using UnityEngine;

namespace Overwatch.Comms
{
    internal sealed partial class CommsDirector
    {
        private bool _joiningMission;
        internal uint SharedMissionKey=>_missionTask.Active?_missionTask.KeyId:0;
        internal bool ApplySharedMission(FlightMissionRole role,uint[] targets,uint key=0)
        {
            var snapshot=RadioRuntime.RecognitionSnapshot;
            if(snapshot==null||targets==null||targets.Length==0)return false;
            _mapTaskTarget=targets[0];_mapTaskTargets=targets;
            try{RespondMissionRoleCheckIn(snapshot,role,snapshot.Time,_config.EffectivePlayerCallsign);}
            finally{_mapTaskTarget=0;_mapTaskTargets=null;}
            bool accepted=_missionTask.Active&&_missionTask.Role==role&&_missionTask.TargetIds.OrderBy(id=>id).SequenceEqual(targets.OrderBy(id=>id));
            if(accepted&&key!=0)_missionTask.KeyId=key;
            return accepted;
        }
    }
    internal static partial class MultiplayerRadio
    {
        static readonly SharedMissionLedger MissionLedger=new SharedMissionLedger();
        static readonly Dictionary<uint,SharedMissionContract> RemoteMissions=new Dictionary<uint,SharedMissionContract>();
        static readonly Dictionary<uint,(uint Request,int Aircraft,SharedMissionContract Contract)> MissionPeerAircraft=new Dictionary<uint,(uint,int,SharedMissionContract)>();
        static bool _missionApproved;
        static uint _missionRequest;
        static int _missionAircraft,_missionWorld,_missionTeam;
        static float _missionRequestedAt,_missionLeaseAt,_missionStateAt;
        internal static bool MissionRequestPending=>_missionRequest!=0;
        internal static SharedMissionContract MissionFor(uint target)=>!Active?null:Host?MissionLedger.Find(target):RemoteMissions.Values.FirstOrDefault(c=>c.Targets.Contains(target));
        internal static bool InterceptMission(Snapshot snapshot,FlightMissionRole role,uint[] targets,bool join=false)
        {
            if(!Active||_missionApproved||role==FlightMissionRole.None)return false;
            if(MissionRequestPending||_pendingText!=null){_output.ShowSubtitle(RadioRole.System,"Wait for the current assignment request.",4);return true;}
            uint request=++_request;
            if(Host)
            {
                bool granted=MissionLedger.Reserve(LocalId,request,role,targets,join,Time.unscaledTime,out var contract);
                bool accepted=granted&&ApplyMission(contract.Role,contract.Targets,contract.Key);
                if(granted)MissionLedger.Commit(LocalId,request,accepted,Time.unscaledTime);
                if(!accepted)_output.ShowSubtitle(RadioRole.System,"Target is assigned, unavailable, or awaiting another pilot. Use JOIN TASK to join an existing mission. Previous task retained.",7);
                SendMissionState();return true;
            }
            _missionRequest=request;_missionAircraft=snapshot.Player.AircraftInstanceId;_missionWorld=snapshot.MissionInstanceId;_missionTeam=snapshot.LocalFactionInstanceId;_missionRequestedAt=Time.unscaledTime;
            SendHost(MpKind.MissionClaim,w=>{w.Write(request);w.Write((byte)role);w.Write(join);WriteMissionTargets(w,targets);});
            return true;
        }
        static bool ApplyMission(FlightMissionRole role,uint[] targets,uint key)
        {
            _missionApproved=true;try{return _director.ApplySharedMission(role,targets,key);}finally{_missionApproved=false;}
        }
        static void WriteMissionTargets(BinaryWriter writer,uint[] targets)
        {
            if(targets==null||targets.Length<1||targets.Length>8)throw new InvalidDataException("Invalid shared target count.");
            writer.Write((byte)targets.Length);foreach(uint target in targets)writer.Write(target);
        }
        static uint[] ReadMissionTargets(BinaryReader reader)
        {
            int count=reader.ReadByte();if(count<1||count>8)throw new InvalidDataException("Invalid shared target count.");
            var targets=new uint[count];for(int i=0;i<count;i++)targets[i]=reader.ReadUInt32();
            if(targets.Any(id=>id==0)||targets.Distinct().Count()!=count)throw new InvalidDataException("Invalid shared targets.");return targets;
        }
        static bool HostKnowsMission(INetworkPlayer peer,FlightMissionRole role,uint[] targets)
        {
            var aircraft=Player(peer)?.Aircraft;var world=RadioRuntime.RecognitionSnapshot;
            if(aircraft==null||aircraft.disabled||aircraft.HasEjected()||world==null||!world.InMission)return false;
            var scope=new Snapshot {Player=GameAdapter.ReadPlayer(aircraft)};
            scope.Contacts.AddRange(world.Contacts);scope.UnitLifecycles.AddRange(world.UnitLifecycles);
            return targets.All(id=>MapTaskBoardPolicy.KnownMissionTarget(scope,role,id));
        }
        static bool ReadMissionServer(INetworkPlayer peer,uint owner,MpKind kind,BinaryReader reader)
        {
            float now=Time.unscaledTime;
            if(kind==MpKind.MissionClaim)
            {
                uint request=reader.ReadUInt32();var role=(FlightMissionRole)reader.ReadByte();bool join=reader.ReadBoolean();var targets=ReadMissionTargets(reader);
                if(reader.BaseStream.Position!=reader.BaseStream.Length||!Enum.IsDefined(typeof(FlightMissionRole),role))return true;
                if(PeerRates.TryGetValue(peer,out float previous)&&now-previous<.25f)return true;PeerRates[peer]=now;
                SharedMissionContract contract=null;
                bool granted=HostKnowsMission(peer,role,targets)&&MissionLedger.Reserve(owner,request,role,targets,join,now,out contract);
                // Revalidate the canonical target set too: a partial join cannot bypass range checks.
                if(granted&&!HostKnowsMission(peer,contract.Role,contract.Targets)){MissionLedger.Commit(owner,request,false,now);granted=false;}
                if(granted)MissionPeerAircraft[owner]=(request,Player(peer).Aircraft.GetInstanceID(),contract);
                Send(peer,MpKind.MissionGrant,w=>{w.Write(request);w.Write(granted);if(granted){w.Write(contract.Key);w.Write((byte)contract.Role);WriteMissionTargets(w,contract.Targets);}});
                SendMissionState();return true;
            }
            if(kind==MpKind.MissionCommit)
            {
                uint request=reader.ReadUInt32();bool accepted=reader.ReadBoolean();
                var aircraft=Player(peer)?.Aircraft;
                bool context=MissionPeerAircraft.TryGetValue(owner,out var expected)&&expected.Request==request&&aircraft!=null&&!aircraft.disabled&&!aircraft.HasEjected()&&aircraft.GetInstanceID()==expected.Aircraft;
                if(reader.BaseStream.Position==reader.BaseStream.Length)MissionLedger.Commit(owner,request,accepted&&context&&HostKnowsMission(peer,expected.Contract.Role,expected.Contract.Targets),now);
                if(expected.Request==request)MissionPeerAircraft.Remove(owner);
                SendMissionState();return true;
            }
            if(kind==MpKind.MissionLease)
            {
                uint active=reader.ReadUInt32();
                if(reader.BaseStream.Position==reader.BaseStream.Length)MissionLedger.Lease(owner,Player(peer)?.Aircraft!=null&&!Player(peer).Aircraft.disabled?active:0,now);
                return true;
            }
            return false;
        }
        static bool ReadMissionClient(MpKind kind,BinaryReader reader)
        {
            if(kind==MpKind.MissionGrant)
            {
                uint request=reader.ReadUInt32();bool granted=reader.ReadBoolean();uint key=granted?reader.ReadUInt32():0;var role=granted?(FlightMissionRole)reader.ReadByte():FlightMissionRole.None;uint[] targets=granted?ReadMissionTargets(reader):null;
                if(reader.BaseStream.Position!=reader.BaseStream.Length||request!=_missionRequest)return true;
                _missionRequest=0;var world=RadioRuntime.RecognitionSnapshot;
                bool scope=world!=null&&world.Player.Valid&&!world.Player.Destroyed&&!world.Player.Ejected&&world.Player.AircraftInstanceId==_missionAircraft&&world.MissionInstanceId==_missionWorld&&world.LocalFactionInstanceId==_missionTeam;
                scope=scope&&GameManager.GetLocalAircraft(out var current)&&current!=null&&current.GetInstanceID()==_missionAircraft&&!current.disabled&&!current.HasEjected();
                bool accepted=granted&&key!=0&&scope&&Enum.IsDefined(typeof(FlightMissionRole),role)&&ApplyMission(role,targets,key);
                SendHost(MpKind.MissionCommit,w=>{w.Write(request);w.Write(accepted);});
                if(!accepted)_output.ShowSubtitle(RadioRole.System,"Shared mission unavailable. Use JOIN TASK for another pilot's assignment. Previous task retained.",7);
                return true;
            }
            if(kind!=MpKind.MissionState)return false;
            int count=reader.ReadByte();if(count>32)return true;
            var staged=new Dictionary<uint,SharedMissionContract>();var uniqueTargets=new HashSet<uint>();
            for(int i=0;i<count;i++)
            {
                uint key=reader.ReadUInt32();var role=(FlightMissionRole)reader.ReadByte();var targets=ReadMissionTargets(reader);int members=reader.ReadByte();
                if(key==0||members>8||!Enum.IsDefined(typeof(FlightMissionRole),role)||role==FlightMissionRole.None||staged.ContainsKey(key)||targets.Any(id=>!uniqueTargets.Add(id)))return true;
                var item=new SharedMissionContract{Key=key,Role=role,Targets=targets};
                for(int member=0;member<members;member++){uint player=reader.ReadUInt32();if(player==0||item.Members.ContainsKey(player))return true;item.Members[player]=0;}
                staged.Add(key,item);
            }
            if(reader.BaseStream.Position==reader.BaseStream.Length){RemoteMissions.Clear();foreach(var item in staged)RemoteMissions.Add(item.Key,item.Value);}
            return true;
        }
        static void SendMissionState()
        {
            if(!Host)return;
            foreach(var peer in Peers.Keys.ToArray())Send(peer,MpKind.MissionState,w=>{
                w.Write((byte)MissionLedger.Contracts.Count);
                foreach(var contract in MissionLedger.Contracts.Values){w.Write(contract.Key);w.Write((byte)contract.Role);WriteMissionTargets(w,contract.Targets);w.Write((byte)contract.Members.Count);foreach(uint member in contract.Members.Keys)w.Write(member);}
            });
        }
        static void TickMissions()
        {
            if(!Active)return;float now=Time.unscaledTime;
            MissionLedger.Expire(now);
            if(Host&&RadioRuntime.RecognitionSnapshot?.HasUnitSnapshot==true)
            {
                var world=RadioRuntime.RecognitionSnapshot;
                var unavailable=new HashSet<uint>(world.UnitLifecycles.Where(unit=>unit.Disabled).Select(unit=>unit.Id));
                foreach(var contract in MissionLedger.Contracts.Values)
                    foreach(uint id in contract.Targets)
                        if((contract.Role==FlightMissionRole.Sead||world.UnitLifecycles.Any(u=>u.Id==id&&u.RequiresTrack))&&
                            !world.TryCurrentContact(id,out _))unavailable.Add(id);
                MissionLedger.Reconcile(unavailable);
            }
            foreach(uint owner in MissionPeerAircraft.Keys.Where(id=>!Peers.Values.Contains(id)).ToArray())MissionPeerAircraft.Remove(owner);
            if(_missionRequest!=0&&now-_missionRequestedAt>6){_missionRequest=0;_output?.ShowSubtitle(RadioRole.System,"Mission request timed out. Previous task retained.",5);}
            if(now>=_missionLeaseAt){_missionLeaseAt=now+5;uint active=_director?.SharedMissionKey??0;MissionLedger.Lease(LocalId,active,now);if(!Host)SendHost(MpKind.MissionLease,w=>w.Write(active));}
            if(Host&&now>=_missionStateAt){_missionStateAt=now+2;SendMissionState();}
        }
        internal static bool CancelPendingAssignments()
        {
            bool pending=TaskRequestPending;
            if(_missionRequest!=0){uint request=_missionRequest;_missionRequest=0;SendHost(MpKind.MissionCommit,w=>{w.Write(request);w.Write(false);});}
            if(_pendingText!=null){uint request=_request,target=_pendingTarget;_pendingText=null;SendHost(MpKind.Commit,w=>{w.Write(request);w.Write(target);w.Write(false);});}
            _nextLease=_missionLeaseAt=0;
            return pending;
        }
        static void ResetMissions(){MissionLedger.Reset();RemoteMissions.Clear();MissionPeerAircraft.Clear();_missionRequest=0;_missionLeaseAt=_missionStateAt=0;_missionApproved=false;}
    }
}
