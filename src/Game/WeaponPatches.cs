using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Overwatch.Comms;
using UnityEngine;

namespace Overwatch.Game
{
    internal static class WeaponFirePatch
    {
        internal static string ClassifyPlayerWeaponCall(WeaponInfo info)
        {
            if(info==null)return null;
            var facts=new WeaponBrevityProfile();
            facts.WeaponName=info.weaponName;facts.ShortName=info.shortName;facts.Description=info.description;
            facts.IsBomb=info.bomb;facts.IsGlideBomb=info.glideBomb;facts.IsMissile=info.missile;
            facts.IsGun=info.gun;facts.AntiAirEffectiveness=info.effectiveness.antiAir;
            facts.AntiSurfaceEffectiveness=info.effectiveness.antiSurface;facts.AntiRadarEffectiveness=info.effectiveness.antiRadar;
            facts.MinimumInfraredSignal=info.targetRequirements.minIR;facts.MinimumRadarSignal=info.targetRequirements.minRadar;
            return WeaponBrevityClassifier.Classify(facts);
        }
        internal static string WeaponDisplayName(WeaponInfo info)=>info==null?"unknown weapon":new[]{info.shortName,info.weaponName}.FirstOrDefault(name=>!string.IsNullOrEmpty(name))??"unknown weapon";
    }
    internal struct PlayerReleaseCapture {internal int Ammunition;internal Aircraft Aircraft;internal string Call,Name;}
    internal static class PlayerReleaseObserver
    {
        internal static PlayerReleaseCapture Before(WeaponStation station,Unit owner)
        {
            if(station==null||!WeaponPatchHelpers.IsLocalPlayerAircraft(owner))return default;
            var info=station.WeaponInfo;
            return new PlayerReleaseCapture {Ammunition=GroundSupportAttackPatchHelpers.RemainingWeapons(station),Aircraft=owner as Aircraft,Call=WeaponFirePatch.ClassifyPlayerWeaponCall(info),Name=WeaponFirePatch.WeaponDisplayName(info)};
        }
        internal static void After(WeaponStation station,PlayerReleaseCapture capture)
        {
            if(capture.Aircraft==null||string.IsNullOrEmpty(capture.Call)||station==null||GroundSupportAttackPatchHelpers.RemainingWeapons(station)>=capture.Ammunition)return;
            var fact=new RadioEvent();fact.Type=RadioEventType.PlayerWeaponCall;fact.Text=capture.Call;fact.SubjectName=capture.Name;
            RadioEventBus.Enqueue(fact);
        }
    }
    [HarmonyPatch(typeof(WeaponStation),"Fire",new[]{typeof(Unit),typeof(Unit)})]
    internal static class PlayerStationFirePatch
    {
        static void Prefix(WeaponStation __instance,Unit owner,out PlayerReleaseCapture __state)=>__state=PlayerReleaseObserver.Before(__instance,owner);
        static void Postfix(WeaponStation __instance,PlayerReleaseCapture __state)=>PlayerReleaseObserver.After(__instance,__state);
    }
    [HarmonyPatch(typeof(WeaponStation),"LaunchMount",new[]{typeof(Unit),typeof(Unit),typeof(GlobalPosition)})]
    internal static class PlayerStationLaunchPatch
    {
        static void Prefix(WeaponStation __instance,Unit owner,out PlayerReleaseCapture __state)=>__state=PlayerReleaseObserver.Before(__instance,owner);
        static void Postfix(WeaponStation __instance,PlayerReleaseCapture __state)=>PlayerReleaseObserver.After(__instance,__state);
    }
    internal static class WeaponPatchHelpers
    {
        static readonly FieldInfo HudAircraft=AccessTools.Field(typeof(FlightHud),"aircraft");
        static FlightHud hud;
        static int searched=-1;
        public static void CacheHud(FlightHud instance)=>hud=instance;
        public static bool IsLocalPlayerAircraft(Unit unit)
        {
            if(!(unit is Aircraft aircraft))return false;
            if(GameManager.gameState==GameState.Multiplayer)
                return GameManager.GetLocalPlayer<NuclearOption.Networking.Player>(out var local)&&local!=null&&local.Aircraft==aircraft;
            if(GameManager.IsLocalAircraft(aircraft))return true;
            if(hud==null&&searched!=Time.frameCount){searched=Time.frameCount;hud=UnityEngine.Object.FindObjectOfType<FlightHud>();}
            return hud!=null&&HudAircraft?.GetValue(hud)==aircraft;
        }
        internal static bool HasHumanPilot(Aircraft aircraft)
        {
            if(aircraft==null)return false;
            try{return aircraft.Player!=null||aircraft.NetworkplayerRef.Valid();}
            catch(Exception){return true;}
        }
        public static bool IsFriendlyAiAircraft(Unit unit)=>Friendly(unit,true);
        public static bool IsFriendlyAiAircraftIncludingDisabled(Unit unit)=>Friendly(unit,false);
        static bool Friendly(Unit unit,bool active)
        {
            if(!(unit is Aircraft aircraft)||Plugin.Cfg?.BattlefieldChatter.Value!=true||active&&unit.disabled)return false;
            if(IsLocalPlayerAircraft(unit)||HasHumanPilot(aircraft))return false;
            return GameManager.GetLocalHQ(out var team)&&team!=null&&unit.NetworkHQ==team;
        }
    }
}
