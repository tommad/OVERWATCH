using HarmonyLib;
using Overwatch.Comms;
namespace Overwatch.Game
{
    [HarmonyPatch(typeof(FlightHud),"Update")]
    internal static class FlightHudUpdatePatch
    {
        static void Postfix(FlightHud __instance){Audio.RadioCaptionCanvas.Seed(__instance);RadioRuntime.Tick();}
    }
    [HarmonyPatch(typeof(FlightHud),"SetAircraft")]
    internal static class FlightHudSetAircraftPatch
    {
        static void Postfix(FlightHud __instance,Aircraft aircraft)
        {
            WeaponPatchHelpers.CacheHud(__instance);
            var fact=NativeEventFacts.Unit(RadioEventType.PlayerAircraftChanged,aircraft,true);
            fact.PlayerAircraftInstanceId=aircraft==null?0:aircraft.GetInstanceID();
            RadioEventBus.Enqueue(fact);
        }
    }
}
