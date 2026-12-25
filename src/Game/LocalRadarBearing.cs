using System;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace Overwatch.Game
{
    // HUD only. Retain a short-lived angular sector, never an emitter, a
    // position, a vector magnitude, or an entry in the network radio queue.
    internal sealed class LocalRadarBearing
    {
        internal static readonly LocalRadarBearing Current = new LocalRadarBearing();
        int pilot, mission, team;
        float received;
        string label;
        internal void Clear() { pilot=mission=team=0; received=0; label=null; }

        internal void Observe(Snapshot world, int aircraft, float x, float z, float now)
        {
            if (world == null || !world.InMission || !world.Player.Valid ||
                world.Player.Destroyed || world.Player.Ejected || aircraft == 0 ||
                aircraft != world.Player.AircraftInstanceId || !Finite(x) || !Finite(z) ||
                !Finite(now) || (x == 0 && z == 0)) return;
            double degrees = Math.Atan2(x,z) * 180 / Math.PI;
            int sector = (int)Math.Floor((degrees+367.5)/15) % 24;
            label = "RWR  " + (sector*15).ToString("000", CultureInfo.InvariantCulture) + "\u00b0";
            pilot=aircraft; mission=world.MissionInstanceId; team=world.LocalFactionInstanceId;
            received=now;
        }

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        internal string Read(Snapshot world, float now)
        {
            if (label == null) return null;
            if (world == null || !world.InMission || !world.Player.Valid || world.Player.Destroyed ||
                world.Player.Ejected || pilot != world.Player.AircraftInstanceId ||
                mission != world.MissionInstanceId || team != world.LocalFactionInstanceId ||
                !Finite(now) || now < received || now-received >= 4) Clear();
            return label;
        }
        internal static string Display => Current.Read(RadioRuntime.RecognitionSnapshot, Time.timeSinceLevelLoad);
    }

    // In 0.35.4 the stock HUD calls this only when its detected RWR contact
    // has no existing combat marker. Leave all native alert and audio logic intact.
    [HarmonyPatch(typeof(RadarWarning), "ShowDirectionalWarning", new Type[]{typeof(Vector3)})]
    internal static class LocalRadarBearingPatch
    {
        static void Postfix(Aircraft ___aircraft, Vector3 __0)
        {
            if (!RadioNetPanel.Active || ___aircraft == null || !GameManager.IsLocalAircraft(___aircraft)) return;
            LocalRadarBearing.Current.Observe(RadioRuntime.RecognitionSnapshot,
                ___aircraft.GetInstanceID(), __0.x, __0.z, Time.timeSinceLevelLoad);
        }
    }
}
