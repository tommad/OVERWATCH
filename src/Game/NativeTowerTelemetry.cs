using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
namespace RadioChatter.Game {
 // Observe the player's existing runway assignment. Never register/dequeue AI here.
 internal static class NativeTowerTelemetry {
  static readonly FieldInfo BaseField=Field("nearestAirbase"),UsageField=Field("runwayUsage"),LandingField=Field("landing"),ReadyField=Field("reachedRunway");
  static FieldInfo Field(string name)=>typeof(AirbaseOverlay).GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
  static int _aircraft;static float _at=-100;static Airbase _base;static Airbase.Runway.RunwayUsage? _usage;static bool _landing,_ready;
  internal static void Invalidate(){_aircraft=0;_usage=null;_landing=_ready=false;}
  internal static void Capture(AirbaseOverlay overlay){
   if(BaseField==null||UsageField==null||LandingField==null||ReadyField==null)return;
   if(!GameManager.GetLocalAircraft(out Aircraft aircraft)||aircraft==null){_aircraft=0;_usage=null;return;}
   _aircraft=aircraft.GetInstanceID();_base=BaseField.GetValue(overlay) as Airbase;
   _usage=(Airbase.Runway.RunwayUsage?)UsageField.GetValue(overlay);
   _landing=(bool)LandingField.GetValue(overlay);_ready=(bool)ReadyField.GetValue(overlay);_at=Time.timeSinceLevelLoad;
  }
  internal static bool TryAssigned(Airbase airbase,Aircraft aircraft,out Airbase.Runway.RunwayUsage usage,out bool landing,out bool ready){
   usage=default;landing=ready=false;float age=Time.timeSinceLevelLoad-_at;
   if(aircraft==null||_aircraft!=aircraft.GetInstanceID()||_base!=airbase||age<0||age>2||!_usage.HasValue)return false;
   usage=_usage.Value;landing=_landing;ready=_ready;return usage.Runway!=null;
  }
 }
 [HarmonyPatch(typeof(AirbaseOverlay),"UpdateNearestAirbase")]
 internal static class NativeTowerTelemetryPatch {
  static bool _warned;
  static void Postfix(AirbaseOverlay __instance){try{NativeTowerTelemetry.Capture(__instance);}catch(Exception e){NativeTowerTelemetry.Invalidate();if(!_warned){_warned=true;Plugin.Log?.LogDebug("Tower telemetry unavailable: "+e.Message);}}}
 }
}
