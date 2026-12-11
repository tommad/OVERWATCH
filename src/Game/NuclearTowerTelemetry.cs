using System;using System.Reflection;using HarmonyLib;using RadioChatter.Comms;
namespace RadioChatter.Game {
 internal static class NuclearTowerTelemetry {
  internal static readonly NuclearTowerEvidence Evidence=new NuclearTowerEvidence();static readonly FieldInfo Info=AccessTools.Field(typeof(Missile),"info");
  internal static bool Nuclear(Missile missile)=>missile!=null&&(Info?.GetValue(missile) as WeaponInfo)?.nuclear==true;
  internal static bool Loss(uint tower,float now)=>Evidence.CausedLoss(tower,NavalMissileDamageContext.Current.Projectile,now);
 }
 [HarmonyPatch(typeof(Missile),"Detonate",new Type[]{typeof(UnityEngine.Vector3),typeof(bool),typeof(bool)})]
 internal static class TowerNuclearDetonationPatch {
  static void Prefix(Missile __instance){try{if(__instance!=null&&!__instance.disabled)NuclearTowerTelemetry.Evidence.Detonated(GameAdapter.PersistentId(__instance),GameAdapter.NativeRadioTime(),NuclearTowerTelemetry.Nuclear(__instance),__instance.IsArmed());}catch(Exception e){Plugin.Log?.LogDebug("Nuclear detonation telemetry: "+e.GetType().Name);}}
 }
 [HarmonyPatch(typeof(Unit),"RecordDamage",new Type[]{typeof(PersistentID),typeof(float)})]
 internal static class TowerNuclearDamagePatch {
  static void Prefix(Unit __instance,float damageAmount){if(__instance is Building)NuclearTowerTelemetry.Evidence.Damage(GameAdapter.PersistentId(__instance),NavalMissileDamageContext.Current.Projectile,GameAdapter.NativeRadioTime(),damageAmount);}
 }
}
