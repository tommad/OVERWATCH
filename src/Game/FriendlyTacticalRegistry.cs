using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Overwatch.Game
{
    internal sealed class FriendlyGroundFormation
    {
        internal uint Id;
        internal string Callsign;
        internal FormationKind Kind;
        internal readonly HashSet<uint> Members = new HashSet<uint>();
        internal readonly Dictionary<uint,float> Separated = new Dictionary<uint,float>();
        internal GPos Position;
        internal float RadiusM;
    }
    internal struct FriendlySupportLabel
    { internal uint Id; internal string Callsign; internal GPos Position; }
    // Mod-side identities only. Never renames native units or changes their orders.
    internal sealed partial class FriendlyTacticalRegistry
    {
        internal static readonly FriendlyTacticalRegistry Current = new FriendlyTacticalRegistry();
        internal readonly List<FriendlyGroundFormation> Groups = new List<FriendlyGroundFormation>();
        internal readonly List<FriendlySupportLabel> SupportLabels = new List<FriendlySupportLabel>();
        internal readonly Dictionary<uint,string> SupportIdentities=new Dictionary<uint,string>();
        private readonly Dictionary<uint,FriendlyGroundFormation> _membership = new Dictionary<uint,FriendlyGroundFormation>();
        private readonly Dictionary<uint,string> _air = new Dictionary<uint,string>();
        private readonly Dictionary<uint,string> _airPools = new Dictionary<uint,string>();
        private AircraftCallsignCycle _airCycle=new AircraftCallsignCycle();
        private bool _worldKnown;private int _worldMission,_worldFaction;private float _worldTime;
        private readonly Dictionary<uint,string> _groundSolo=new Dictionary<uint,string>();
        private readonly HashSet<string> _issuedGroundNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<uint,string> _knownTracks=new Dictionary<uint,string>();
        private int _nextTrack;
        private readonly Dictionary<uint,UnitLifecycleInfo> _alive = new Dictionary<uint,UnitLifecycleInfo>();
        private readonly List<uint> _remove = new List<uint>();
        private int _nextGround, _nextAir;
        private float _nextScan;
        private static readonly string[] AirNames = {"Hawk","Viper","Colt","Eagle","Raven","Lancer"};
        internal bool Active;
        private string _reservedCallsign;
        internal string RolePools,TypeOverrides;
        internal void Reset(){Groups.Clear();SupportLabels.Clear();SupportIdentities.Clear();_membership.Clear();_groundSolo.Clear();_issuedGroundNames.Clear();_retiredAt.Clear();_lastCompleteScan=float.NegativeInfinity;_air.Clear();_airPools.Clear();_knownTracks.Clear();_nextTrack=0;_alive.Clear();_nextGround=0;_nextAir=0;_nextScan=0;Active=false;_airCycle=new AircraftCallsignCycle();_worldKnown=false;}
        internal string UnitCallsign(uint id)
        {if(SharedRoster)return _sharedNames.TryGetValue(id,out var shared)?shared.Name:null;return AirCallsign(id)??(SupportIdentities.TryGetValue(id,out string name)?name:GroundCallsign(id))??(_knownTracks.TryGetValue(id,out string track)?track:null);}
        // KillDisplay can arrive after the unit disappears. Never assign a new
        // number from the kill event or substitute a game's persistent unit ID.
        internal bool TryHostileTrackNumber(uint id, out int number)
        {
            number = 0;
            if (id == 0) return false;
            string name;
            if (SharedRoster) name = SharedName(id, 3);
            else _knownTracks.TryGetValue(id, out name);
            const string prefix = "Track ";
            return name != null && name.StartsWith(prefix, StringComparison.Ordinal)
                && int.TryParse(name.Substring(prefix.Length), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out number) && number > 0;
        }
        internal string EnsureHostileTrack(UnitLifecycleInfo unit)
        {
            if(SharedRoster)return UnitCallsign(unit.Id);
            if(unit.Id==0||unit.IsFriendly||unit.Disabled||unit.IsMissile)return null;
            if(!_knownTracks.TryGetValue(unit.Id,out string track))_knownTracks[unit.Id]=track="Track "+(++_nextTrack).ToString("00");
            return track;
        }
        internal FormationKind SymbolKind(uint id)
        {return _membership.TryGetValue(id,out var group)?group.Kind:_alive.TryGetValue(id,out var u)?FormationSymbolPolicy.ForRole(CallsignRoster.Role(u)):FormationKind.Generic;}
        internal GPos LabelPosition(FriendlyGroundFormation group)
        { return _alive.TryGetValue(group.Id,out var leader) ? leader.Position : group.Position; }
        internal string AirCallsign(uint id) => SharedRoster?SharedName(id,1):_air.TryGetValue(id,out string name) ? name : null;
        internal bool AssignSpecialAircraft(uint id,string name){if(SharedRoster||id==0||string.IsNullOrWhiteSpace(name)||!_air.ContainsKey(id))return false;if(_air[id]==name)return true;if(NameTaken(name))return false;_air[id]=name;return true;}
        internal string GroundCallsign(uint id) => SharedRoster?SharedName(id,2):_membership.TryGetValue(id,out var group) ? group.Callsign : _groundSolo.TryGetValue(id,out string name)?name:null;
        internal string EnsureGroundCallsign(UnitLifecycleInfo unit)
        {
            if(SharedRoster)return GroundCallsign(unit.Id);
            string known=GroundCallsign(unit.Id);if(known!=null)return known;
            if(!unit.IsFriendly||!unit.IsGroundVehicle||unit.Disabled)return null;
            string pool=CallsignRoster.Override(unit,TypeOverrides)??CallsignRoster.Pool(CallsignRoster.Role(unit),RolePools);
            return _groundSolo[unit.Id]=GroundName(pool);
        }
        private string GroundName(string pool)
        {
            string[] stems=pool.Split('/');int index=0;string name;
            do{int n=index++;name=stems[n%stems.Length].Trim()+" "+(n/stems.Length+1);}while(NameTaken(name)||_issuedGroundNames.Contains(name));
            _issuedGroundNames.Add(name);return name;
        }
        internal void AdoptSupportCallsign(uint id,string name)
        { if(!string.IsNullOrEmpty(name)){_issuedGroundNames.Add(name);if(_membership.TryGetValue(id,out var group))group.Callsign=name;} }
        private static bool Moving(UnitLifecycleInfo unit) => unit.Velocity.x*unit.Velocity.x+unit.Velocity.z*unit.Velocity.z>=4f;
        private static bool Aligned(UnitLifecycleInfo a,UnitLifecycleInfo b)
        {
            double aa=a.Velocity.x*a.Velocity.x+a.Velocity.z*a.Velocity.z,bb=b.Velocity.x*b.Velocity.x+b.Velocity.z*b.Velocity.z;
            return aa>=4 && bb>=4 && (a.Velocity.x*b.Velocity.x+a.Velocity.z*b.Velocity.z)/Math.Sqrt(aa*bb)>.8;
        }
        private void UpdateGeometry(FriendlyGroundFormation group)
        {
            float x=0,y=0,z=0;foreach(uint id in group.Members){var p=_alive[id].Position;x+=p.x;y+=p.y;z+=p.z;}
            group.Position=new GPos(x/group.Members.Count,y/group.Members.Count,z/group.Members.Count);
            float radius=250;foreach(uint id in group.Members)radius=Math.Max(radius,GPos.Distance2D(group.Position,_alive[id].Position)+150);
            group.RadiusM=Math.Min(3000,radius);
        }
        private string AircraftName(UnitLifecycleInfo unit)
        {
            string role=CallsignRoster.Role(unit);
            string custom=CallsignRoster.Override(unit,TypeOverrides);
            string pool=custom??CallsignRoster.Pool(role,RolePools);
            string native=unit.NativeName??"";
            bool compatible=role=="aircraft"&&custom==null;
            foreach(string stem in pool.Split('/'))if(native.StartsWith(stem.Trim()+" ",StringComparison.OrdinalIgnoreCase))compatible=true;
            if(!unit.IsShip)return _airCycle.Choose(pool,compatible?native:null,NameTaken);
            if(native.Length<=32 && !string.Equals(native,unit.ModelName,StringComparison.OrdinalIgnoreCase) &&
                compatible && Regex.IsMatch(native,@"^[A-Za-z][A-Za-z ]{1,20}\s+\d+(?:[- ]\d+)?$") && !NameTaken(native))return native;
            string chosen;
            string[] names=pool.Split('/');int number=0;
            do {int n=number++;string stem=names[n%names.Length].Trim();if(stem.Length==0)stem="Nomad";
                chosen=stem+" "+(n/names.Length+1)+(unit.IsShip?"":"-1");} while(NameTaken(chosen));
            return chosen;
        }
        private bool NameTaken(string name)
        {
            if(string.Equals(name,_reservedCallsign,StringComparison.OrdinalIgnoreCase))return true;
            foreach(string current in _air.Values)if(string.Equals(current,name,StringComparison.OrdinalIgnoreCase))return true;
            foreach(string current in _groundSolo.Values)if(string.Equals(current,name,StringComparison.OrdinalIgnoreCase))return true;
            foreach(var group in Groups)if(string.Equals(group.Callsign,name,StringComparison.OrdinalIgnoreCase))return true;
            return false;
        }
        // Only the authoritative roster allocates names. Never reclaim a name
        // from a partial scan, a transient disappearance, or an active exchange.
        private readonly Dictionary<string,float> _retiredAt = new Dictionary<string,float>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _occupied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _reusable = new List<string>();
        private float _lastCompleteScan = float.NegativeInfinity;
        private const float GroundReuseDelay = 30f;

        private void RetireGroundNames(float now, Func<string,bool> held)
        {
            if (now - _lastCompleteScan > 5f) _retiredAt.Clear();
            _lastCompleteScan = now;
            _occupied.Clear();
            foreach (var unit in _groundSolo)
                if (_alive.ContainsKey(unit.Key)) _occupied.Add(unit.Value);
            foreach (var formation in Groups) _occupied.Add(formation.Callsign);
            foreach (string name in SupportIdentities.Values) _occupied.Add(name);
            _reusable.Clear();
            foreach (string name in _issuedGroundNames)
            {
                if (_occupied.Contains(name)) { _retiredAt.Remove(name); continue; }
                if (!_retiredAt.TryGetValue(name, out float since)) { _retiredAt[name] = now; continue; }
                if (now - since < GroundReuseDelay) continue;
                if (held != null && held(name)) { _retiredAt.Remove(name); continue; }
                _reusable.Add(name);
            }
            if (_reusable.Count == 0) return;
            foreach (string name in _reusable)
            {
                _retiredAt.Remove(name);
                _issuedGroundNames.Remove(name);
            }
            _remove.Clear();
            foreach (var unit in _groundSolo)
                if (!_issuedGroundNames.Contains(unit.Value)) _remove.Add(unit.Key);
            foreach (uint id in _remove) _groundSolo.Remove(id);
        }

        internal void Update(Snapshot snapshot,string reservedCallsign=null,Func<string,bool> held=null)
        {
            if(_worldKnown&&(_worldMission!=snapshot.MissionInstanceId||_worldFaction!=snapshot.LocalFactionInstanceId||snapshot.Time<_worldTime-1f))Reset();
            _worldKnown=true;_worldMission=snapshot.MissionInstanceId;_worldFaction=snapshot.LocalFactionInstanceId;_worldTime=snapshot.Time;
            if(SharedRoster){_retiredAt.Clear();UpdateSharedGeometry(snapshot);return;}
            _reservedCallsign=reservedCallsign?.Trim();
            Active=snapshot.InMission && snapshot.Player.Valid;
            if(!snapshot.HasUnitSnapshot)_retiredAt.Clear();
            if(snapshot.Time<_nextScan)return;
            _nextScan=snapshot.Time+1f;
            _alive.Clear();
            _remove.Clear();foreach(var pair in _air)if(string.Equals(pair.Value,_reservedCallsign,StringComparison.OrdinalIgnoreCase))_remove.Add(pair.Key);
            foreach(uint id in _remove)_air.Remove(id);
            var livingAir=new HashSet<uint>();
            // Retire vanished airframes before allocating their replacements, so
            // stale identities cannot falsely exhaust the normal callsign pool.
            foreach(var u in snapshot.UnitLifecycles)
                if(u.IsFriendly&&!u.Disabled&&(u.IsAircraft||u.IsShip)&&!u.IsPlayer&&(!u.IsAircraft||CallsignRoster.Role(u)!="excluded"))livingAir.Add(u.Id);
            _remove.Clear();foreach(uint id in _air.Keys)if(!livingAir.Contains(id))_remove.Add(id);
            foreach(uint id in _remove){_air.Remove(id);_airPools.Remove(id);}
            foreach(var u in snapshot.UnitLifecycles)
            {
                if(u.IsFriendly)_knownTracks.Remove(u.Id);
                if(!u.IsFriendly || u.Disabled)continue;
                if(u.IsAircraft&&CallsignRoster.Role(u)=="excluded")continue;
                if((u.IsAircraft||u.IsShip) && !u.IsPlayer)
                {
                    string pool=CallsignRoster.Override(u,TypeOverrides)??CallsignRoster.Pool(CallsignRoster.Role(u),RolePools);
                    if(!_air.ContainsKey(u.Id)||!_airPools.TryGetValue(u.Id,out string previousPool)||pool!=previousPool)
                    {
                        _air.Remove(u.Id);_air[u.Id]=AircraftName(u);_airPools[u.Id]=pool;
                    }
                }
                if((u.IsAircraft||u.IsShip) && !u.IsPlayer)livingAir.Add(u.Id);
                if(u.IsGroundVehicle)_alive[u.Id]=u;
            }
            _remove.Clear();foreach(uint id in _air.Keys)if(!livingAir.Contains(id))_remove.Add(id);
            foreach(uint id in _remove){_air.Remove(id);_airPools.Remove(id);}
            foreach(var c in snapshot.Contacts)
            {
                if(c.Id==0||!c.Observed||c.IsMissile||_knownTracks.ContainsKey(c.Id))continue;
                bool friendly=false;foreach(var u in snapshot.UnitLifecycles)if(u.Id==c.Id){friendly=u.IsFriendly;break;}
                if(!friendly)_knownTracks[c.Id]="Track "+(++_nextTrack).ToString("00");
            }
            if(!snapshot.HasUnitSnapshot)return;
            for(int g=Groups.Count-1;g>=0;g--)
            {
                var group=Groups[g];_remove.Clear();
                foreach(uint id in group.Members)
                {
                    if(!_alive.TryGetValue(id,out var u)){_remove.Add(id);continue;}
                    if(GPos.Distance2D(u.Position,group.Position)>2500f)
                    {
                        if(!group.Separated.TryGetValue(id,out float since))group.Separated[id]=snapshot.Time;
                        else if(snapshot.Time-since>30f)_remove.Add(id);
                    }
                    else group.Separated.Remove(id);
                }
                foreach(uint id in _remove){group.Members.Remove(id);group.Separated.Remove(id);_membership.Remove(id);}
                if(group.Members.Count==0){Groups.RemoveAt(g);continue;}
                UpdateGeometry(group);
            }
            // Existing memberships are retained when a convoy stops or its leader is lost.
            RetireGroundNames(snapshot.Time, held);
            // New groups require at least two moving, aligned friendly vehicles.
            foreach(var pair in _alive)
            {
                var leader=pair.Value;
                if(_membership.ContainsKey(leader.Id)||!Moving(leader)||Groups.Count>=80)continue;
                var members=new List<uint>{leader.Id};
                foreach(var other in _alive.Values)
                    if(other.Id!=leader.Id && !_membership.ContainsKey(other.Id) && Aligned(leader,other) && GPos.Distance2D(leader.Position,other.Position)<=900f)members.Add(other.Id);
                if(members.Count<2)continue;
                var roles=new Dictionary<string,int>();string primary=CallsignRoster.Role(leader);int most=0;
                foreach(uint id in members){string role=CallsignRoster.Role(_alive[id]);roles[role]=roles.TryGetValue(role,out int count)?count+1:1;if(roles[role]>most){most=roles[role];primary=role;}}
                string pool=CallsignRoster.Override(leader,TypeOverrides)??CallsignRoster.Pool(primary,RolePools);
                string existing=null;foreach(uint id in members)if(_groundSolo.TryGetValue(id,out existing))break;
                var group=new FriendlyGroundFormation {Id=leader.Id,Callsign=existing??GroundName(pool),Kind=FormationSymbolPolicy.ForRole(primary),Position=leader.Position,RadiusM=500};
                foreach(uint id in members){_groundSolo.Remove(id);group.Members.Add(id);_membership[id]=group;}
                UpdateGeometry(group);
                Groups.Add(group);
            }
        }
    }
}
