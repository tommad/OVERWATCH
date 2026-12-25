using System;
using System.Reflection;
using HarmonyLib;
using Overwatch.Comms;
using UnityEngine;

namespace Overwatch.Game
{
    internal static class NuclearTowerTelemetry
    {
        internal static readonly NuclearTowerEvidence Evidence = new NuclearTowerEvidence();
        static readonly FieldInfo Info = typeof(Missile).GetField("info", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        [ThreadStatic] internal static TowerBlast Warhead;
        [ThreadStatic] internal static TowerBlast Wave;
        internal static bool Nuclear(Missile missile) =>
            missile != null && (Info?.GetValue(missile) as WeaponInfo)?.nuclear == true;
        internal static bool Loss(uint tower, float now) =>
            Evidence.CausedLoss(tower, NavalMissileDamageContext.Current.Projectile, now);
    }

    // Small warheads follow BlastFrag with a missile ID. The larger 0.35
    // warheads spawn a Shockwave whose damage calls carry only the dealer ID.
    [HarmonyPatch(typeof(Missile), "Detonate", new Type[]{typeof(Vector3),typeof(bool),typeof(bool)})]
    internal static class TowerNuclearDetonationPatch
    {
        static void Prefix(Missile __instance)
        {
            try
            {
                if (__instance != null && !__instance.disabled)
                    NuclearTowerTelemetry.Evidence.Detonated(GameAdapter.PersistentId(__instance),
                        GameAdapter.NativeRadioTime(), NuclearTowerTelemetry.Nuclear(__instance), __instance.IsArmed());
            }
            catch (Exception e) { Plugin.Log?.LogDebug("Detonation telemetry " + e.GetType().Name); }
        }
    }

    [HarmonyPatch(typeof(Missile.Warhead), "Detonate")]
    internal static class TowerWarheadPatch
    {
        static void Prefix(Rigidbody __0, PersistentID __1, bool __4, out TowerBlast __state)
        {
            __state = NuclearTowerTelemetry.Warhead;
            NuclearTowerTelemetry.Warhead = default;
            if (!__4 || __0 == null) return;
            try
            {
                var missile = __0.GetComponent<Missile>();
                if (missile != null)
                    NuclearTowerTelemetry.Warhead = new TowerBlast(GameAdapter.PersistentId(missile),
                        __1.Id, NuclearTowerTelemetry.Nuclear(missile), true);
            }
            catch (Exception e) { Plugin.Log?.LogDebug("Warhead telemetry " + e.GetType().Name); }
        }
        static void Finalizer(TowerBlast __state) { NuclearTowerTelemetry.Warhead = __state; }
    }

    [HarmonyPatch(typeof(Shockwave), "SetOwner")]
    internal static class TowerShockwaveOwnerPatch
    {
        static void Postfix(Shockwave __instance, PersistentID __0) =>
            NuclearTowerTelemetry.Evidence.Attach(__instance.GetInstanceID(), __0.Id, NuclearTowerTelemetry.Warhead);
    }

    [HarmonyPatch(typeof(Shockwave), "Update")]
    internal static class TowerShockwaveDamagePatch
    {
        static void Prefix(Shockwave __instance, out TowerBlast __state)
        {
            __state = NuclearTowerTelemetry.Wave;
            NuclearTowerTelemetry.Wave = NuclearTowerTelemetry.Evidence.Source(__instance.GetInstanceID());
        }
        static void Finalizer(TowerBlast __state) { NuclearTowerTelemetry.Wave = __state; }
    }

    [HarmonyPatch(typeof(Shockwave), "OnDestroy")]
    internal static class TowerShockwaveEndPatch
    {
        static void Prefix(Shockwave __instance) => NuclearTowerTelemetry.Evidence.Destroy(__instance.GetInstanceID());
    }

    [HarmonyPatch(typeof(Unit), "RecordDamage", new Type[]{typeof(PersistentID),typeof(float)})]
    internal static class TowerNuclearDamagePatch
    {
        static void Prefix(Unit __instance, PersistentID __0, float __1)
        {
            if (!(__instance is Building) || !NativeTowerIncidents.Enabled || __instance.disabled ||
                !(__1 > 0) || float.IsInfinity(__1)) return;
            var wave = NuclearTowerTelemetry.Wave;
            uint direct = NavalMissileDamageContext.Current.Projectile;
            bool waveHit = direct == 0 && wave.Matches(__0.Id);
            float now = GameAdapter.NativeRadioTime();
            NativeTowerIncidents.Damage(GameAdapter.PersistentId(__instance), now, __1,
                waveHit ? wave.Projectile : direct,
                waveHit ? wave.Nuclear : NuclearTowerTelemetry.Evidence.Projectile(direct, now));
        }
    }
}
