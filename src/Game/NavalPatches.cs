using System;using System.Collections.Generic;using System.Reflection;using HarmonyLib;using RadioChatter.Comms;using UnityEngine;
namespace RadioChatter.Game {
 internal static partial class NavalNativeTelemetry {
  private static readonly FieldInfo CriticalParts=AccessTools.Field(typeof(Ship),"criticalParts"),AllParts=AccessTools.Field(typeof(Ship),"parts"),CriticalRatio=AccessTools.Field(typeof(Ship),"criticalRatio"),MissileTarget=AccessTools.Field(typeof(Missile),"target"),MissileInfo=AccessTools.Field(typeof(Missile),"info");
  private static readonly Dictionary<uint,float> NextScan=new Dictionary<uint,float>();private static float _clock;
  private static bool Friendly(Unit unit){return unit!=null&&GameManager.GetLocalHQ(out var hq)&&hq!=null&&unit.NetworkHQ==hq;}
  private static bool Hostile(Unit unit)=>unit!=null&&unit.NetworkHQ!=null&&!Friendly(unit)&&!unit.disabled;
  private static bool SurfaceCombatant(Unit u){if(!(u is Ship))return false;string role=CallsignRoster.Role(new UnitLifecycleInfo{IsShip=true,ModelName=GameAdapter.DisplayName(u)});return role=="cruiser"||role=="destroyer"||role=="frigate"||role=="corvette"||role=="gunboat"||role=="missile-cutter"||role=="flatdeck"||role=="fleet-carrier"||role=="escort-carrier"||role=="assault-carrier";}
  private static string Kind(Unit u)=>u is Ship?"surface":u is Aircraft?"air":"shore";
  private static bool CrewRadioPossible(Ship ship){bool remaining=false;if(AllParts?.GetValue(ship) is IList<ShipPart> parts)foreach(var part in parts)if(part!=null&&!part.IsCriticallyDamaged()){remaining=true;break;}return remaining&&ship.gameObject.activeInHierarchy&&ship.rb!=null&&ship.transform.position.y>Datum.LocalSeaY-2;}
  internal static float Damage(Ship ship){var parts=CriticalParts?.GetValue(ship) as IList<ShipPart>;if(parts==null||parts.Count==0)return 0;int damaged=0;foreach(var p in parts)if(p==null||p.IsCriticallyDamaged())damaged++;float threshold=CriticalRatio==null?1:Convert.ToSingle(CriticalRatio.GetValue(ship));return Math.Min(1,damaged/Math.Max(1f,parts.Count*Math.Max(.01f,threshold)));}
  internal static void Observe(Unit unit,float now){
   if(Plugin.Cfg==null||!Plugin.Cfg.BattlefieldChatter.Value||unit==null)return;
   if(now<_clock)NextScan.Clear();_clock=now;
   if(unit is Ship ship&&Friendly(ship)){
    uint id=GameAdapter.PersistentId(ship);if(NextScan.TryGetValue(id,out var next)&&now<next)return;if(NextScan.Count>=256)NextScan.Clear();NextScan[id]=now+.5f;
    NavalEvidence.Current.Observe(id,now,GameAdapter.PositionOf(ship),Damage(ship),ship.disabled,ship.unitState==Unit.UnitState.Destroyed);
    if(NavalEvidence.Current.Ships.TryGetValue(id,out var fact))fact.CrewCanTransmit=CrewRadioPossible(ship);ObserveDamageConditions(ship,id,now);ObserveAmmunition(ship,id,now);return;
   }
   if(!(unit is Missile missile)||!Hostile(missile)||!(MissileTarget?.GetValue(missile) is Ship target)||!Friendly(target)||target.disabled)return;
   var a=GameAdapter.PositionOf(missile);var b=GameAdapter.PositionOf(target);float dx=b.x-a.x,dy=b.y-a.y,dz=b.z-a.z;float distance=(float)Math.Sqrt(dx*dx+dy*dy+dz*dz);if(distance<1)return;var velocity=missile.rb==null?Vector3.zero:missile.rb.velocity;if(target.rb!=null)velocity-=target.rb.velocity;float closing=(velocity.x*dx+velocity.y*dy+velocity.z*dz)/distance;var info=MissileInfo?.GetValue(missile) as WeaponInfo;
   NavalEvidence.Current.Inbound(GameAdapter.PersistentId(target),GameAdapter.PersistentId(missile),now,distance,closing,info!=null&&info.effectiveness.antiSurface>0&&info.effectiveness.antiSurface>=info.effectiveness.antiAir,NavalImpactPrediction.IsImminent(dx,dy,dz,velocity.x,velocity.y,velocity.z,target.definition==null?0:target.definition.length));
  }
  internal static void Cannon(Unit owner,WeaponInfo info){if(owner is Ship&&Friendly(owner)&&!owner.disabled&&info!=null&&info.gun)NavalEvidence.Current.Cannon(GameAdapter.PersistentId(owner),GameAdapter.NativeRadioTime());}
  internal static void Foundering(Ship ship){if(ship==null||!Friendly(ship))return;uint id=GameAdapter.PersistentId(ship);float now=GameAdapter.NativeRadioTime();NavalEvidence.Current.Observe(id,now,GameAdapter.PositionOf(ship),Damage(ship),ship.disabled,ship.unitState==Unit.UnitState.Destroyed);if(NavalEvidence.Current.Ships.TryGetValue(id,out var f))f.CrewCanTransmit=CrewRadioPossible(ship);NavalEvidence.Current.Foundering(id,now);Plugin.Log?.LogInfo("Naval foundering evidence: id="+id+"; radioCapable="+(NavalEvidence.Current.Ships.TryGetValue(id,out var radio)&&radio.CrewCanTransmit)+"; sinkingWindow="+NavalEvidence.Current.SinkingTransmission(id,now));}
  internal static void Contact(Unit observer,Unit target,bool fired){if(!(observer is Ship)||!Friendly(observer)||observer.disabled||!Hostile(target)||target is Missile)return;NavalEvidence.Current.Contact(GameAdapter.PersistentId(observer),GameAdapter.PersistentId(target),GameAdapter.NativeRadioTime(),Kind(target),fired);}
  internal static void Attack(Unit victim,Unit attacker,bool hit){if(!(victim is Ship)||victim.disabled||!Friendly(victim)||!Hostile(attacker)||attacker is Missile)return;NavalEvidence.Current.Attack(GameAdapter.PersistentId(victim),GameAdapter.PersistentId(attacker),GameAdapter.NativeRadioTime(),Kind(attacker),hit,SurfaceCombatant(attacker));}
 }
 [HarmonyPatch(typeof(Ship),"UnitDisabled",new Type[]{typeof(bool),typeof(bool)})]
 internal static class NavalFounderingPatch {private static void Postfix(Ship __instance){NavalNativeTelemetry.Foundering(__instance);}}
 [HarmonyPatch(typeof(Unit),"RecordDamage",new Type[]{typeof(PersistentID),typeof(float)})]
 internal static class NavalDamagePatch {private static void Postfix(Unit __instance,PersistentID lastDamagedBy,float damageAmount){if(damageAmount>0){lastDamagedBy.TryGetUnit(out var attacker);NavalNativeTelemetry.DamageHit(__instance,attacker,damageAmount);}}}
}
