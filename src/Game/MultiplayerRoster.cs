using System.Collections.Generic;
using RadioChatter.Comms;
namespace RadioChatter.Game {
 internal sealed partial class FriendlyTacticalRegistry {
  internal bool SharedRoster;readonly Dictionary<uint,MpRosterEntry> _sharedNames=new Dictionary<uint,MpRosterEntry>();
  internal void ClearShared(){SharedRoster=false;_sharedNames.Clear();}
  string SharedName(uint id,byte kind)=>_sharedNames.TryGetValue(id,out var e)&&e.Kind==kind?e.Name:null;
  internal List<MpRosterEntry> ExportRoster(){if(SharedRoster)return new List<MpRosterEntry>(_sharedNames.Values);var rows=new Dictionary<uint,MpRosterEntry>();foreach(var e in _air)rows[e.Key]=new MpRosterEntry{Id=e.Key,Name=e.Value,Kind=1};foreach(var e in _groundSolo)rows[e.Key]=new MpRosterEntry{Id=e.Key,Name=e.Value,Kind=2,Leader=e.Key};foreach(var e in _membership)rows[e.Key]=new MpRosterEntry{Id=e.Key,Name=e.Value.Callsign,Kind=2,Leader=e.Value.Id};foreach(var e in SupportIdentities)rows[e.Key]=new MpRosterEntry{Id=e.Key,Name=e.Value,Kind=2,Leader=_membership.TryGetValue(e.Key,out var g)?g.Id:e.Key};foreach(var e in _knownTracks)rows[e.Key]=new MpRosterEntry{Id=e.Key,Name=e.Value,Kind=3};return new List<MpRosterEntry>(rows.Values);}
  internal void ApplyRoster(List<MpRosterEntry> rows){_sharedNames.Clear();foreach(var e in rows)_sharedNames[e.Id]=e;SharedRoster=true;_nextScan=0;}
  void UpdateSharedGeometry(Snapshot s){Active=s.InMission&&s.Player.Valid;Groups.Clear();_membership.Clear();_alive.Clear();SupportIdentities.Clear();var groups=new Dictionary<uint,FriendlyGroundFormation>();foreach(var u in s.UnitLifecycles){if(!u.IsFriendly||u.Disabled||!u.IsGroundVehicle||!_sharedNames.TryGetValue(u.Id,out var e)||e.Kind!=2)continue;_alive[u.Id]=u;SupportIdentities[u.Id]=e.Name;uint leader=e.Leader==0?e.Id:e.Leader;if(!groups.TryGetValue(leader,out var g)){g=new FriendlyGroundFormation{Id=leader,Callsign=e.Name,Kind=FormationSymbolPolicy.ForRole(CallsignRoster.Role(u)),Position=u.Position};groups[leader]=g;Groups.Add(g);}g.Members.Add(u.Id);_membership[u.Id]=g;}foreach(var g in Groups)UpdateGeometry(g);}
 }
}
