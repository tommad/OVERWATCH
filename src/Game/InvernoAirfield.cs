using System;
using Overwatch.Comms;

namespace Overwatch.Game {
    // Palace Arrest leaves Pathara's map key in the display-name field. Read the
    // underlying scenery only for that placeholder. Airport1 is reused on other maps.
    internal static class InvernoAirfield {
        internal static string Name(Airbase field) {
            string display = field.SavedAirbase?.DisplayName;
            if (display == "Airport1" && field.gameObject.scene.name == "Terrain_inland_additive")
                return "Pathara Airport";
            string name = RadioLocation.Name(display, field.name);
            return InvernoAtc.Find(name)?.Name ?? name;
        }

        // The 0.35 game API names both parallel strips 23 (or 05). Use the
        // relative midpoints along the pilot's right vector, independent of array
        // order and of the operating direction chosen for the other runway.
        internal static void LabelParallel(string field, RunwayInfo[] runways) {
            if (field != "Borealis International Airport" || runways == null || runways.Length != 2) return;
            for (int i = 0; i < 2; i++) {
                RunwayInfo strip = runways[i], other = runways[1-i];
                if (strip.Name != "Runway 23" && strip.Name != "Runway 05") continue;
                double dx = strip.End.x - strip.Start.x, dz = strip.End.z - strip.Start.z;
                double length = Math.Sqrt(dx*dx + dz*dz);
                double offset = ((strip.Start.x - other.Start.x + strip.End.x - other.End.x)*dz
                               - (strip.Start.z - other.Start.z + strip.End.z - other.End.z)*dx) / 2;
                if (length > 1 && Math.Abs(offset) > 10 * length)
                    runways[i].Name += offset > 0 ? "R" : "L";
            }
        }
    }
}
