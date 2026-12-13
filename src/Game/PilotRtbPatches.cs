using System;using System.Collections.Generic;using System.Reflection;using HarmonyLib;using RadioChatter.Comms;using UnityEngine;
namespace RadioChatter.Game {
 [HarmonyPatch]
 internal static class PilotFuelReasonPatch {
  private static MethodBase TargetMethod()=>AccessTools.Method(AccessTools.TypeByName("PilotBaseState+FuelChecker"),"HasEnoughFuel");
  private static void Postfix(bool __result,Aircraft ___aircraft){if(!__result&&WeaponPatchHelpers.IsFriendlyAiAircraft(___aircraft))PilotRtbMemory.Current.FuelInsufficient(GameAdapter.PersistentId(___aircraft),GameAdapter.NativeRadioTime());}
 }
 [HarmonyPatch(typeof(Unit),"RequestRearm")]
 internal static class PilotRearmReasonPatch {
  private static void Postfix(Unit __instance){if(WeaponPatchHelpers.IsFriendlyAiAircraft(__instance))PilotRtbMemory.Current.RearmRequested(GameAdapter.PersistentId(__instance),GameAdapter.NativeRadioTime());}
 }
 [HarmonyPatch]
 internal static class PilotReturnStatePatch {
  internal static bool Depleted(Aircraft aircraft){
   if(aircraft?.weaponStations==null)return false;bool known=false;
   foreach(var station in aircraft.weaponStations){var info=station?.WeaponInfo;if(info==null||station.Cargo||!(info.gun||info.bomb||info.glideBomb||info.missile))continue;known=true;if(station.GetAmmoTotal()>0||!info.gun&&GroundSupportAttackPatchHelpers.RemainingWeapons(station)>0)return false;}
   return known;
  }
  private static IEnumerable<MethodBase> TargetMethods(){yield return AccessTools.Method(typeof(Pilot),"SwitchState");yield return AccessTools.Method(typeof(Pilot),"SwitchStateNew");}
  private static bool Landing(PilotBaseState s)=>s is AIPilotLandingState||s is AIHeloLandingState;
  private static void Prefix(PilotBaseState __0,PilotBaseState ___currentState,Aircraft ___aircraft,out bool __state){
   __state=false;if(!WeaponPatchHelpers.IsFriendlyAiAircraft(___aircraft)||ReferenceEquals(___currentState,__0))return;
   if(Landing(___currentState)&&!Landing(__0))PilotRtbMemory.Current.Leave(GameAdapter.PersistentId(___aircraft),GameAdapter.NativeRadioTime());
   __state=Landing(__0)&&(___currentState is AIPilotCombatModes||___currentState is AIHeloCombatState);
  }
  private static void Postfix(bool __state,PilotBaseState ___currentState,Aircraft ___aircraft){
   var a=___aircraft;if(!__state||a==null||!Landing(___currentState)||!WeaponPatchHelpers.IsFriendlyAiAircraft(a))return;
   uint id=GameAdapter.PersistentId(a);bool alive=false;if(a.pilots!=null)foreach(var p in a.pilots)if(p!=null&&!p.dead&&!p.ejected){alive=true;break;}
   bool damaged=a.partDamageTracker!=null&&a.partDamageTracker.GetDetachedRatio()>.05f;
   string key=PilotRtbMemory.Current.Enter(id,GameAdapter.NativeRadioTime(),true,!a.IsLanded(),alive&&!a.HasEjected(),damaged,Depleted(a));if(key==null)return;
   string name=FriendlyTacticalRegistry.Current.AirCallsign(id);if(string.IsNullOrEmpty(name))return;
   RadioEventBus.Enqueue(new RadioEvent{Type=RadioEventType.FriendlyPilotRtb,SubjectId=id,SubjectName=name,Text=key,SubjectIsAircraft=true,SubjectIsFriendly=true});
  }
 }
}
