using System;
using System.Collections.Generic;
using HarmonyLib;
using RadioChatter.Comms;
using UnityEngine;
namespace RadioChatter.Game {
 internal static class FriendlyFireTelemetry {
  static readonly Dictionary<uint,Unit> Victims=new Dictionary<uint,Unit>();
  static readonly Dictionary<ulong,float> NearAt=new Dictionary<ulong,float>();static float _time;
  internal static bool Enabled=>Plugin.Cfg!=null&&Plugin.Cfg.Enabled.Value&&Plugin.Cfg.RecordedRadioEnabled.Value&&Plugin.Cfg.BattlefieldChatter.Value&&!MultiplayerRadio.ClientSynchronized;
  internal static void Reset(){Victims.Clear();NearAt.Clear();_time=0;}
  internal static bool Destroyed(uint id)=>!Victims.TryGetValue(id,out var victim)||victim==null||victim.unitState==Unit.UnitState.Destroyed;
  internal static bool PlayerSource(Unit source)=>Enabled&&source is Aircraft a&&a.Player!=null&&a.NetworkHQ!=null;
  internal static bool CanTransmit(uint id){
   if(!Victims.TryGetValue(id,out var victim)||victim==null||!victim.gameObject.activeInHierarchy)return false;
   if(victim is Aircraft a){if(a.HasEjected()||a.pilots==null)return false;foreach(var p in a.pilots)if(p!=null&&!p.dead)return true;return false;}
   return !victim.disabled;
  }
  internal static void Observe(Unit victim,Unit source,bool hit,float damage){
   if(source is Missile missile)source=NavalNativeTelemetry.OwnerOf(missile);
   if(!PlayerSource(source)||victim==null||victim==source||victim.NetworkHQ!=source.NetworkHQ||victim is Missile||victim is Aircraft player&&player.Player!=null)return;
   if(!GameManager.GetLocalHQ(out var hq)||hq==null||victim.NetworkHQ!=hq)return;
   uint id=GameAdapter.PersistentId(victim),attacker=GameAdapter.PersistentId(source);if(id==0||attacker==0)return;
   string caller=FriendlyTacticalRegistry.Current.UnitCallsign(id);FriendlyVictimKind kind=victim is Aircraft?FriendlyVictimKind.Aircraft:victim is Ship?FriendlyVictimKind.Naval:victim is GroundVehicle?FriendlyVictimKind.Ground:FriendlyVictimKind.Tower;
   if(kind==FriendlyVictimKind.Tower){if(!(victim is Building))return;caller=TowerName(victim);}
   if(string.IsNullOrEmpty(caller))return;if(Victims.Count>=1024)Victims.Clear();Victims[id]=victim;if(!CanTransmit(id))return;
   string playerName=MultiplayerRadio.CallsignForPlayer(((Aircraft)source).Player);if(PlayerCallsignRoster.SlotFor(playerName)==0)return;
   RadioEventBus.Enqueue(new RadioEvent{Type=RadioEventType.FriendlyFireEvidence,SubjectId=id,SubjectName=caller,AttackerId=attacker,AttackerDescription=playerName,SubjectIsFriendly=true,FriendlyFireHit=hit,FriendlyFireDamage=damage,FriendlyFireKind=kind,LaunchTime=GameAdapter.NativeRadioTime()});
  }
  static string TowerName(Unit victim){
   // Only a native control tower receives a controller voice, never arbitrary scenery.
   foreach(var field in NativeTowerIncidents.Stations.Values)if(field.Friendly&&field.Known&&!field.Offline&&field.TowerId==GameAdapter.PersistentId(victim))return field.Name;
   return null;
  }
  internal static void NearPass(BulletSim.Bullet bullet,Unit source,GlobalPosition start){
   if(!PlayerSource(source)||bullet==null||bullet.impacted||bullet.target!=null&&bullet.target.NetworkHQ!=source.NetworkHQ)return;
   float now=GameAdapter.NativeRadioTime();if(now<_time)Reset();_time=now;
   var end=bullet.position;var a=new GPos((float)start.x,(float)start.y,(float)start.z);var b=new GPos((float)end.x,(float)end.y,(float)end.z);
   foreach(var aircraft in UnitRegistry.allAircraft){
    if(aircraft==null||aircraft==source||aircraft.Player!=null||aircraft.NetworkHQ!=source.NetworkHQ||aircraft.HasEjected()||aircraft.disabled)continue;
    if(FastMath.InRange(source.GlobalPosition(),aircraft.GlobalPosition(),75))continue;
    uint id=GameAdapter.PersistentId(aircraft);ulong key=((ulong)GameAdapter.PersistentId(source)<<32)|id;if(NearAt.TryGetValue(key,out float heard)&&now-heard<1)continue;
    var pos=aircraft.GlobalPosition();if(!FriendlyFireMemory.NearPass(a,b,new GPos((float)pos.x,(float)pos.y,(float)pos.z),Math.Min(25,Math.Max(8,aircraft.maxRadius*.75f+6))))continue;
    if(NearAt.Count>=2048)NearAt.Clear();NearAt[key]=now;Observe(aircraft,source,false,0);
   }
  }
 }
 [HarmonyPatch(typeof(Unit),"RecordDamage",new Type[]{typeof(PersistentID),typeof(float)})]
 internal static class FriendlyDamageEvidencePatch {
  static void Postfix(Unit __instance,PersistentID lastDamagedBy,float damageAmount){if(!FriendlyFireTelemetry.Enabled||damageAmount<=0||float.IsNaN(damageAmount)||float.IsInfinity(damageAmount))return;if(lastDamagedBy.TryGetUnit(out var source))FriendlyFireTelemetry.Observe(__instance,source,true,damageAmount);}
 }
 [HarmonyPatch(typeof(WeaponStation),"LaunchMount",new Type[]{typeof(Unit),typeof(Unit),typeof(GlobalPosition)})]
 internal static class FriendlyTargetedLaunchPatch {
  static void Prefix(WeaponStation __instance,out int __state){__state=GroundSupportAttackPatchHelpers.RemainingWeapons(__instance);}
  static void Postfix(WeaponStation __instance,Unit owner,Unit target,int __state){if(target is Aircraft&&GroundSupportAttackPatchHelpers.RemainingWeapons(__instance)<__state)FriendlyFireTelemetry.Observe(target,owner,false,0);}
 }
 [HarmonyPatch(typeof(BulletSim.Bullet),"TrajectoryTrace")]
 internal static class FriendlyBulletNearPassPatch {
  static void Prefix(BulletSim.Bullet __instance,Transform muzzle,Unit owner,out GlobalPosition __state){__state=__instance.position;if(muzzle!=null)__state=muzzle.position.ToGlobalPosition();}
  static void Postfix(BulletSim.Bullet __instance,Unit owner,GlobalPosition __state){FriendlyFireTelemetry.NearPass(__instance,owner,__state);}
 }
}
