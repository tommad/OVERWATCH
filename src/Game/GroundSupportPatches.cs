using System;
using HarmonyLib;
using RadioChatter.Comms;
using UnityEngine;

namespace RadioChatter.Game
{
    /// <summary>Positive damage is the authoritative fallback for ground-support requests.
    /// The dealer id survives blast/fragment damage and lets us reject friendly fire.</summary>
    [HarmonyPatch(typeof(global::Unit), "RecordDamage", new Type[] { typeof(global::PersistentID), typeof(float) })]
    internal static class UnitRecordDamageGroundSupportPatch
    {
        private static void Postfix(global::Unit __instance, global::PersistentID lastDamagedBy, float damageAmount)
        {
            if (__instance == null || damageAmount <= 0f)
                return;

            global::Unit attacker;
            if (!lastDamagedBy.TryGetUnit(out attacker))
                return;
            EasterRescueTelemetry.Attack(__instance,attacker);
            GroundSupportAttackPatchHelpers.TryEnqueue(__instance, attacker);
        }
    }

    /// <summary>Turrets and guns pass their selected target through WeaponStation.Fire. This
    /// catches a group being fired upon even when the first rounds miss.</summary>
    [HarmonyPatch(typeof(global::WeaponStation), "Fire", new Type[] { typeof(global::Unit), typeof(global::Unit) })]
    internal static class WeaponStationFireGroundSupportPatch
    {
        private static void Prefix(global::WeaponStation __instance,out int __state){__state=__instance==null?0:__instance.GetAmmoTotal();}
        private static void Postfix(global::WeaponStation __instance, global::Unit owner, global::Unit target,int __state)
        {
            if(__instance!=null&&__instance.GetAmmoTotal()<__state)EasterRescueTelemetry.Attack(target,owner,__instance.WeaponInfo!=null&&__instance.WeaponInfo.missile);
            GroundSupportAttackPatchHelpers.TryEnqueue(target, owner);
        }
    }

    /// <summary>Missile/bomb-style stations use LaunchMount rather than Fire.</summary>
    [HarmonyPatch(typeof(global::WeaponStation), "LaunchMount", new Type[] { typeof(global::Unit), typeof(global::Unit), typeof(global::GlobalPosition) })]
    internal static class WeaponStationLaunchGroundSupportPatch
    {
        private static void Prefix(global::WeaponStation __instance, out int __state)
        { __state = GroundSupportAttackPatchHelpers.RemainingWeapons(__instance); }
        private static void Postfix(global::WeaponStation __instance, global::Unit owner, global::Unit target, global::GlobalPosition __2, int __state)
        {
            if (GroundSupportAttackPatchHelpers.RemainingWeapons(__instance) >= __state) return;
            EasterRescueTelemetry.Attack(target,owner,__instance!=null&&__instance.WeaponInfo!=null&&__instance.WeaponInfo.missile);
            GroundSupportAttackPatchHelpers.TryEnqueue(target, owner);
            GroundSupportAttackPatchHelpers.TryStrategic(__instance, owner, target, __2);
        }
    }

    // Silo and VLS launchers dispatch through WeaponStation.Fire, not LaunchMount.
    // Read the actual weapon's ammunition so safety/cooldown/dry-fire calls cannot count.
    [HarmonyPatch(typeof(global::MissileLauncher), "Fire", new Type[] { typeof(global::Unit), typeof(global::Unit), typeof(Vector3), typeof(global::WeaponStation), typeof(global::GlobalPosition) })]
    internal static class MissileLauncherStrategicReleasePatch
    {
        private static void Prefix(global::MissileLauncher __instance,out int __state){__state=__instance==null?0:__instance.ammo;}
        private static void Postfix(global::MissileLauncher __instance,global::Unit __0,global::Unit __1,global::WeaponStation __3,global::GlobalPosition __4,int __state){
            if(__instance==null||__instance.ammo>=__state)return;
            // Fire supplies a default coordinate when no target unit exists; it is not an aimpoint.
            if(__1==null&&__4.x==0&&__4.y==0&&__4.z==0)return;
            GroundSupportAttackPatchHelpers.TryStrategic(__3,__0,__1,__4);
        }
    }

    internal static class GroundSupportAttackPatchHelpers
    {
        private static long _launchSerial;
        private static readonly StrategicReleaseDedup StrategicReleases=new StrategicReleaseDedup();
        internal static int RemainingWeapons(global::WeaponStation station)
        {
            int count = 0;
            if (station != null && station.Weapons != null)
                foreach (var weapon in station.Weapons)
                    if (weapon != null) count += System.Math.Max(0, weapon.ammo) + (weapon.IsAttached() ? 1 : 0);
            return count;
        }
        internal static void TryStrategic(global::WeaponStation station, global::Unit owner, global::Unit target, global::GlobalPosition position)
        {
            try
            {
                global::FactionHQ hq;
                if (station == null || station.WeaponInfo == null || owner == null ||
                    !GameManager.GetLocalHQ(out hq) || hq == null) return;
                if(station.WeaponInfo.nuclear)Plugin.Log?.LogInfo("Native nuclear release: launcher="+GameAdapter.PersistentId(owner)+"; side="+(owner.NetworkHQ==hq?"friendly":"hostile")+"; target="+(target==null?"coordinate":GameAdapter.DisplayName(target))+".");
                if (owner.NetworkHQ == hq ||
                    (target != null && target.NetworkHQ != hq) ||
                    (target != null && !(target is global::Building)) ||
                    !(station.WeaponInfo.missile || station.WeaponInfo.nuclear)) return;
                float launchTime=GameAdapter.ReadMissionTime();
                if(!StrategicReleases.Admit(((long)owner.GetInstanceID()<<8)|station.Number,RemainingWeapons(station),launchTime))return;
                RadioEventBus.Enqueue(new RadioEvent {
                    Type = RadioEventType.CriticalThreat,
                    SubjectId = target == null ? 0 : GameAdapter.PersistentId(target),
                    SubjectIsFriendly = target != null,
                    SubjectIsMissile = station.WeaponInfo.nuclear,
                    StrategicNuclearLaunch = station.WeaponInfo.nuclear && station.WeaponInfo.missile,
                    LaunchSerial = System.Threading.Interlocked.Increment(ref _launchSerial),
                    LaunchTime = launchTime,
                    AttackerId = GameAdapter.PersistentId(owner),
                    AttackerDescription = DescribeAttacker(owner),
                    Position = target == null ? new GPos(position.x, position.y, position.z) : GameAdapter.PositionOf(target),
                    Text = station.WeaponInfo.nuclear ? "nuclear weapon" : "missile"
                });
            }
            catch { }
        }
        // Automatic weapons call WeaponStation.Fire repeatedly. The director performs the
        // longer group-level suppression; this short throttle keeps the event bus itself quiet.
        private const float PerVehicleEventSeconds = 2f;
        // Throttle entries are useless after PerVehicleEventSeconds, but nothing else ever
        // removes them, so sweep once the table grows past a bound to keep long hosted
        // sessions from accumulating one entry per victim/attacker pair forever.
        private const int SweepThreshold = 256;
        private static readonly System.Collections.Generic.Dictionary<ulong, float> LastEventAt =
            new System.Collections.Generic.Dictionary<ulong, float>(64);
        private static readonly System.Collections.Generic.List<ulong> StaleKeys =
            new System.Collections.Generic.List<ulong>(64);

        private static void EvictStale(float now)
        {
            if (LastEventAt.Count < SweepThreshold)
                return;

            StaleKeys.Clear();
            foreach (System.Collections.Generic.KeyValuePair<ulong, float> pair in LastEventAt)
            {
                if (now - pair.Value >= PerVehicleEventSeconds)
                    StaleKeys.Add(pair.Key);
            }

            for (int i = 0; i < StaleKeys.Count; i++)
                LastEventAt.Remove(StaleKeys[i]);
        }

        public static void TryEnqueue(global::Unit victim, global::Unit attacker)
        {
            if (victim == null || attacker == null || victim == attacker ||
                !(victim is global::GroundVehicle) || victim.disabled ||
                Plugin.Cfg == null || !Plugin.Cfg.GroundSupportRequests.Value ||
                !Plugin.Cfg.VoiceCommandsEnabled.Value)
            {
                return;
            }

            try
            {
                global::FactionHQ localHq;
                if (!global::GameManager.GetLocalHQ(out localHq) || localHq == null ||
                    victim.NetworkHQ != localHq || attacker.NetworkHQ == localHq)
                {
                    return;
                }

                uint victimId = GameAdapter.PersistentId(victim);
                uint attackerId = GameAdapter.PersistentId(attacker);
                ulong attackKey = ((ulong)victimId << 32) | attackerId;
                float now = Time.unscaledTime;
                EvictStale(now);
                float last;
                if (victimId == 0 ||
                    (LastEventAt.TryGetValue(attackKey, out last) && now - last < PerVehicleEventSeconds))
                {
                    return;
                }

                LastEventAt[attackKey] = now;
                RadioEventBus.Enqueue(new RadioEvent
                {
                    Type = RadioEventType.GroundUnitUnderAttack,
                    SubjectId = victimId,
                    SubjectName = GameAdapter.RadioName(victim),
                    SubjectIsFriendly = true,
                    Position = GameAdapter.PositionOf(victim),
                    AttackerId = attackerId,
                    AttackerDescription = DescribeAttacker(attacker),
                    Text = GameAdapter.RadioName(attacker)
                });
            }
            catch
            {
                // Combat hooks must never disrupt the game's own weapon/damage path.
            }
        }

        private static string DescribeAttacker(global::Unit unit)
        {
            string model = GameAdapter.DisplayName(unit);
            string kind = "hostile unit";
            if (unit is global::Aircraft)
                kind = unit.GetComponentInChildren<global::SwashRotor>(true) != null ||
                       unit.GetComponentInChildren<global::SoftBodyRotor>(true) != null
                    ? "enemy helicopter" : "enemy aircraft";
            else if (unit is global::GroundVehicle)
            {
                string category=GroundThreatCategory.FromDefinition(model,unit.definition==null?null:unit.definition.code,unit.definition==null?null:unit.definition.jsonKey);
                kind=category=="tank"?"enemy tank":category=="armor"?"enemy armor":"enemy ground vehicle";
            }
            else if (unit is global::Missile) kind = "enemy missile";
            // The model is the game's definition, not an invented radio identity.
            return kind + (string.IsNullOrWhiteSpace(model) ? "" : ", " + model);
        }
    }
}

