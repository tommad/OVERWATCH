using System;using System.Collections.Generic;using HarmonyLib;using RadioChatter.Comms;using UnityEngine;
namespace RadioChatter.Game {
 internal static class ConfirmedCombatTelemetry {
  private static readonly Dictionary<ulong,float> LastAirCall=new Dictionary<ulong,float>();private static float _time;
  internal static void Ground(Unit owner,Unit target,bool fired){
   NavalNativeTelemetry.Contact(owner,target,fired);
   if(fired)NavalNativeTelemetry.Attack(target,owner,false);
   if(!(owner is GroundVehicle)||owner.disabled||target==null||target.disabled||target is Missile||Plugin.Cfg==null||!Plugin.Cfg.BattlefieldChatter.Value)return;
   if(!GameManager.GetLocalHQ(out var hq)||hq==null||owner.NetworkHQ!=hq||target.NetworkHQ==null||target.NetworkHQ==hq)return;
   string kind=target is Aircraft?(CallsignRoster.Role(new UnitLifecycleInfo{IsAircraft=true,ModelName=GameAdapter.DisplayName(target)})=="light-coin"?"aircraft":"jet"):target is GroundVehicle?"ground":null;
   if(target is Aircraft a&&a.definition!=null&&(a.definition.code??"").ToLowerInvariant().Contains("sah"))kind="helicopter";
   if(target is Aircraft h&&CallsignRoster.Role(new UnitLifecycleInfo{IsAircraft=true,ModelName=GameAdapter.DisplayName(h)}).Contains("helicopter"))kind="helicopter";
   if(kind==null)return;
   TacticalCombatEvidence.Current.Observe(GameAdapter.PersistentId(owner),GameAdapter.PersistentId(target),GameAdapter.NativeRadioTime(),GameAdapter.PositionOf(owner),GameAdapter.PositionOf(target),owner.transform.eulerAngles.y,kind,fired);
  }
  internal static bool AirAdmit(uint id,string call,float now){if(now<_time){LastAirCall.Clear();}_time=now;ulong key=((ulong)id<<32)|(uint)call.GetHashCode();if(LastAirCall.TryGetValue(key,out var at)&&now-at<.8f)return false;if(LastAirCall.Count>=2048)LastAirCall.Clear();LastAirCall[key]=now;return true;}
  internal static void Air(Unit owner,WeaponInfo info){if(!WeaponPatchHelpers.IsFriendlyAiAircraft(owner))return;string call=WeaponFirePatch.ClassifyPlayerWeaponCall(info);uint id=GameAdapter.PersistentId(owner);if(string.IsNullOrEmpty(call)||!AirAdmit(id,call,GameAdapter.NativeRadioTime()))return;RadioEventBus.Enqueue(new RadioEvent{Type=RadioEventType.FriendlyWeaponCall,SubjectId=id,SubjectName=GameAdapter.RadioName(owner),Text=call});}
 }
 [HarmonyPatch(typeof(TargetDetector),"DetectTarget")]
 internal static class LocalTacticalDetectionPatch {
  private static void Postfix(Unit target,Unit ___attachedUnit){ConfirmedCombatTelemetry.Ground(___attachedUnit,target,false);}
 }
 [HarmonyPatch(typeof(WeaponStation),"Fire")]
 internal static class ConfirmedStationFirePatch {
  private static void Prefix(WeaponStation __instance,out int __state){__state=__instance==null?-1:__instance.GetAmmoTotal();}
  private static void Postfix(WeaponStation __instance,Unit __0,Unit __1,int __state){
   if(__instance==null||__0==null||__state<0||__instance.GetAmmoTotal()>=__state)return;
   NavalNativeTelemetry.Cannon(__0,__instance.WeaponInfo);
   ConfirmedCombatTelemetry.Ground(__0,__1,true);
   ConfirmedCombatTelemetry.Air(__0,__instance.WeaponInfo);
  }
 }
 [HarmonyPatch(typeof(WeaponStation),"LaunchMount",new Type[]{typeof(Unit),typeof(Unit),typeof(GlobalPosition)})]
 internal static class ConfirmedStationLaunchPatch {
  private static void Prefix(WeaponStation __instance,out int __state){__state=GroundSupportAttackPatchHelpers.RemainingWeapons(__instance);}
  private static void Postfix(WeaponStation __instance,Unit __0,Unit __1,int __state){if(__instance==null||__0==null||GroundSupportAttackPatchHelpers.RemainingWeapons(__instance)>=__state)return;ConfirmedCombatTelemetry.Ground(__0,__1,true);ConfirmedCombatTelemetry.Air(__0,__instance.WeaponInfo);}
 }
}
