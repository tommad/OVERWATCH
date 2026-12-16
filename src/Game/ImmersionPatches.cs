using HarmonyLib;
namespace Overwatch.Game
{
    [HarmonyPatch(typeof(ObjectiveOverlay),"UpdateOverlay")]
    internal static class ObjectiveOverlayUpdateOverlayPatch
    {
        static bool Prefix(ObjectiveOverlay __instance)
        {
            bool hidden=Plugin.Cfg?.Enabled.Value==true&&Plugin.Cfg.HideObjectiveHudMarkers.Value;
            if(hidden)__instance.HideOverlay();
            return !hidden;
        }
    }
    [HarmonyPatch(typeof(AirbaseOverlay),"DisplayMarkers")]
    internal static class AirbaseOverlayDisplayMarkersPatch
    {
        static void Prefix(ref bool show)=>show=show&&!(Plugin.Cfg?.Enabled.Value==true&&Plugin.Cfg.HideAirbaseHudMarkers.Value);
    }
    internal static class ImmersionMapOptions
    {
        static MapOptions owned;static bool previous;
        internal static void Reset()
        {
            if(owned!=null)owned.showObjectives=previous;
            owned=null;
        }
        public static void Tick(Config cfg)
        {
            var live=SceneSingleton<MapOptions>.i;
            bool hide=cfg?.Enabled.Value==true&&cfg.HideMapObjectiveMarkers.Value;
            if(owned!=null&&(live!=owned||!hide))Reset();
            if(!hide||live==null)return;
            if(owned==null){owned=live;previous=live.showObjectives;}
            live.showObjectives=false;
        }
    }
}
