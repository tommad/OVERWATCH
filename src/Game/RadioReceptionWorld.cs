using System;using System.Collections.Generic;using RadioChatter.Comms;
namespace RadioChatter.Game {
 public struct RadioRelayInfo{public uint Id;public int AirbaseId;public string Name;public GPos Position;public float HeightM;public bool Friendly,Operational,Airborne,Naval,Airfield,CommandPost;internal ulong Key=>Airfield&&AirbaseId!=0?(1UL<<32)|unchecked((uint)AirbaseId):Id;}
 internal static class ReceptionPolicy{
  internal static float Clamp(float x)=>float.IsNaN(x)||float.IsInfinity(x)?1:Math.Max(0,Math.Min(1,x));
  internal static float RadiusMeters(float receiverAgl,float height,float rangeKm){
   double baseRange=float.IsNaN(rangeKm)||float.IsInfinity(rangeKm)?30000:Math.Max(1000,Math.Min(500000,rangeKm*1000));
   double agl=float.IsNaN(receiverAgl)||float.IsInfinity(receiverAgl)?0:Math.Max(0,receiverAgl),relayHeight=float.IsNaN(height)||float.IsInfinity(height)?0:Math.Max(0,height);
   // Modest bounded altitude advantage; never hundreds of extra kilometres.
   return (float)(baseRange*(1+.25*(1-Math.Exp(-agl/1500))+.15*(1-Math.Exp(-relayHeight/300))));
  }
  internal static float Path(float distance,float receiverAgl,float height,float rangeKm){
   if(float.IsNaN(distance)||float.IsInfinity(distance)||distance<0)return 0;
   double ratio=distance/RadiusMeters(receiverAgl,height,rangeKm);return Clamp((float)(1-Math.Max(0,ratio-.5)*2));
  }
  internal static bool Filter(RadioRole role,RadioEventType type)=>role!=RadioRole.System&&!RadioRoles.IsPlayerRole(role)&&type!=RadioEventType.MissileThreat;
  internal static string Label(bool known,float quality,string path)=>!known?"SIG --":"SIG "+Math.Max(0,Math.Min(100,(int)Math.Round(Clamp(quality)*100)))+"% "+path;
 }
 internal sealed class ReceptionCoverage {
  readonly Dictionary<ulong,RadioRelayInfo> _known=new Dictionary<ulong,RadioRelayInfo>();
  readonly List<ulong> _destroyedKeys=new List<ulong>();
  internal IEnumerable<RadioRelayInfo> Relays=>_known.Values;
  internal float Command=1,Tower=1;internal bool Valid;internal int LiveRelays;internal uint SelectedRelayId;ulong _selectedKey;internal string Path="DIRECT";float _clock=-1;bool _hadGroundRelay;
  internal string Connection(RadioNet net){
   if(!Valid)return "LINK --";
   if(net==RadioNet.Air)return "DIRECT AIR/AIR";
   if(net==RadioNet.Tower)return "LOCAL TOWER";
   if(_selectedKey!=0&&_known.TryGetValue(_selectedKey,out var relay)&&relay.Friendly&&relay.Operational)return "VIA "+RadioReceptionWorld.RelayName(relay);
   return Path=="DIRECT"?"DIRECT":"NO RELAY";
  }
  internal void Reset(){_known.Clear();Command=Tower=1;Valid=false;LiveRelays=0;SelectedRelayId=0;_selectedKey=0;Path="DIRECT";_clock=-1;_hadGroundRelay=false;}
  internal void Destroyed(uint id){
   // Airfield keys occupy a separate namespace, so a native unit cannot collide with a command post.
   _destroyedKeys.Clear();foreach(var pair in _known)if(pair.Value.Id==id&&!pair.Value.CommandPost)_destroyedKeys.Add(pair.Key);
   foreach(var key in _destroyedKeys){var relay=_known[key];relay.Operational=false;_known[key]=relay;if(_selectedKey==key){SelectedRelayId=0;_selectedKey=0;Path="RLY LOST";}}
  }
  internal void Observe(Snapshot s,float radarRange,float airborneRange,float navalRange=20,float airfieldRange=30,float commandPostRange=20){
   if(s==null||!s.InMission){Reset();return;}if(s.Time<_clock)Reset();_clock=s.Time;
   foreach(var n in s.RadioRelays){if(!n.Friendly&&!_known.ContainsKey(n.Key))continue;_known[n.Key]=n;if(n.Friendly&&(!n.Airborne||n.Operational))_hadGroundRelay=true;}
   Valid=s.Player.Valid&&s.HasUnitSnapshot;Command=Tower=1;LiveRelays=0;SelectedRelayId=0;_selectedKey=0;Path="DIRECT";if(!Valid)return;
   float best=0,bestDistance=float.PositiveInfinity;foreach(var n in _known.Values){if(!n.Friendly||!n.Operational)continue;LiveRelays++;float distance=GPos.Distance2D(s.Player.Position,n.Position);float q=ReceptionPolicy.Path(distance,s.Player.AltitudeAglM,n.HeightM,RadioRelayPolicy.RangeKm(n,radarRange,airborneRange,navalRange,airfieldRange,commandPostRange));if(q>best||(q>0&&q==best&&(distance<bestDistance||(distance==bestDistance&&n.Key<_selectedKey)))){best=q;bestDistance=distance;SelectedRelayId=n.Id;_selectedKey=n.Key;Path=n.Airborne?"AIR RLY":n.Naval?"SHIP RLY":n.CommandPost?"CP RLY":n.Airfield?"BASE RLY":"RLY";}}
   // A mission without deployed infrastructure retains its existing direct comms.
   if(LiveRelays==0&&!_hadGroundRelay){Command=1;Path="DIRECT";}
   else {float direct=0;foreach(var b in s.FriendlyAirbases)direct=Math.Max(direct,ReceptionPolicy.Path(GPos.Distance2D(s.Player.Position,b.Position),s.Player.AltitudeAglM,10,12));Command=Math.Max(.12f,Math.Max(best,direct*.6f));if(best<direct*.6f){Path="DIRECT";SelectedRelayId=0;_selectedKey=0;}else if(best<=.12f){SelectedRelayId=0;_selectedKey=0;Path="RLY LOST";}if(LiveRelays==0)Path="RLY LOST";}
   float nearest=float.PositiveInfinity,carrierDistance=6000;bool localCarrier=false;
   foreach(var field in s.FriendlyAirbases)if(field.IsCarrier){float distance=GPos.Distance2D(s.Player.Position,field.Position);if(distance<carrierDistance){carrierDistance=distance;localCarrier=true;}}
   if(localCarrier)nearest=carrierDistance;
   else if(TowerControlWorld.Current!=null)nearest=GPos.Distance2D(s.Player.Position,TowerControlWorld.Current.Site.Position);
   else foreach(var field in s.FriendlyAirbases)nearest=Math.Min(nearest,GPos.Distance2D(s.Player.Position,field.Position));
   if(!float.IsPositiveInfinity(nearest))Tower=Math.Max(.12f,ReceptionPolicy.Path(nearest,s.Player.AltitudeAglM,25,18));
   if(!localCarrier&&TowerControlWorld.Current!=null&&!TowerControlWorld.Current.Operational)Tower=0;
  }
  internal float Quality(RadioNet net)=>!Valid?1:net==RadioNet.Command||net==RadioNet.Tactical?Command:net==RadioNet.Tower?Tower:1;
 }
 internal static class RadioReceptionWorld {
  internal static readonly ReceptionCoverage Coverage=new ReceptionCoverage();static float _stamp=float.NaN;static bool _enabled;static float _range,_airRange,_navalRange,_airfieldRange,_commandPostRange,_nextLog;static int _loggedSignal=-1,_loggedRelays=-1;static string _loggedPath;
  internal static bool Enabled=>_enabled;
  internal static void Reset(){Coverage.Reset();_stamp=float.NaN;_enabled=false;_nextLog=0;_loggedSignal=_loggedRelays=-1;_loggedPath=null;}
  internal static void Destroyed(uint id)=>Coverage.Destroyed(id);
  internal static void Tick(Config cfg,Snapshot s){bool enabled=cfg!=null&&cfg.RadioReceptionEnabled.Value;float range=cfg==null?30:cfg.RadioRelayRangeKm.Value,air=cfg==null?120:cfg.RadioAirRelayRangeKm.Value,naval=cfg==null?20:cfg.RadioNavalRelayRangeKm.Value,airfield=cfg==null?30:cfg.RadioAirfieldRelayRangeKm.Value,commandPost=cfg==null?20:cfg.RadioCommandPostRelayRangeKm.Value;if(!enabled||s==null||!s.InMission){Reset();return;}if(_enabled&&s.Time==_stamp&&range==_range&&air==_airRange&&naval==_navalRange&&airfield==_airfieldRange&&commandPost==_commandPostRange)return;if(s.Time<_stamp){_nextLog=0;_loggedSignal=-1;}_enabled=true;_stamp=s.Time;_range=range;_airRange=air;_navalRange=naval;_airfieldRange=airfield;_commandPostRange=commandPost;Coverage.Observe(s,range,air,naval,airfield,commandPost);int signal=(int)Math.Round(Coverage.Command*5);if(Coverage.Valid&&s.Time>=_nextLog&&(signal!=_loggedSignal||Coverage.Path!=_loggedPath||Coverage.LiveRelays!=_loggedRelays)){Plugin.Log?.LogInfo("Radio reception: "+Label(RadioNet.Command)+"; quality="+Coverage.Command.ToString("0.00")+"; activeRelays="+Coverage.LiveRelays+"; receiverAGL="+s.Player.AltitudeAglM.ToString("0")+"m; strength="+cfg.RadioReceptionStrength.Value.ToString("0.00"));_loggedSignal=signal;_loggedPath=Coverage.Path;_loggedRelays=Coverage.LiveRelays;_nextLog=s.Time+5;}}
  internal static float Quality(RadioNet net)=>_enabled?Coverage.Quality(net):1;
  internal static string RelayName(RadioRelayInfo relay){string assigned=relay.Airborne||relay.Naval?FriendlyTacticalRegistry.Current.UnitCallsign(relay.Id):null;return !string.IsNullOrWhiteSpace(assigned)?assigned:!string.IsNullOrWhiteSpace(relay.Name)?relay.Name:relay.Naval?"SHIP RELAY "+relay.Id:relay.Airborne?"AIR RELAY "+relay.Id:"RADAR RELAY "+relay.Id;}
  internal static string SignalLabel(RadioNet net)=>!_enabled?"":ReceptionPolicy.Label(Coverage.Valid,Quality(net),"").TrimEnd();
  internal static string ConnectionLabel(RadioNet net)=>!_enabled?"":Coverage.Connection(net);
  internal static string Label(RadioNet net)=>!_enabled?"":ReceptionPolicy.Label(Coverage.Valid,Quality(net),net==RadioNet.Air?"DIRECT":net==RadioNet.Tower?"LOCAL":Coverage.Path);
 }
}
