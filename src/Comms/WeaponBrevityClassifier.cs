using System;

namespace Overwatch.Comms
{
    internal struct WeaponBrevityProfile
    {
        public string WeaponName, ShortName, Description;
        public float MinimumRadarSignal, MinimumInfraredSignal;
        public float AntiRadarEffectiveness, AntiSurfaceEffectiveness, AntiAirEffectiveness;
        public bool IsMissile, IsGlideBomb, IsBomb, IsGun;
    }

    internal static class WeaponBrevityClassifier
    {
        struct Decision
        {
            int priority;
            internal string Call;
            internal void Consider(bool applies, int rank, string words)
            {
                if (applies && rank > priority) { priority = rank; Call = words; }
            }
        }
        // Decisions are ranked evidence. Concrete ordnance kinds beat generic
        // descriptions; the game's Scythe and ARAD identities beat seeker hints.
        static readonly string[] Gun = { "gun", "cannon", "gatling", "vulcan" };
        static readonly string[] Bomb = { "bomb", "gbu", "jdam" };
        static readonly string[] Aerial = { "air-to-air", "air to air", "aam", "sidewinder", "sparrow", "amraam", "interceptor" };
        static readonly string[] Surface = { "air-to-ground", "air to ground", "agm", "maverick", "anti-ship", "antiship" };
        static readonly string[] Heat = { "infrared", "heat", "ir ", " ir", "fox 2", "fox2", "sidewinder", "heater" };
        static readonly string[] SemiActive = { "semi-active", "semiactive", "sarh", "sparrow", "aim-7", "fox 1", "fox1" };
        static bool Has(string words, params string[] fragments)
        {
            for (int i = fragments.Length; i != 0;)
                if (words.IndexOf(fragments[--i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
        public static string Classify(WeaponBrevityProfile weapon)
        {
            string identity = string.Concat(weapon.WeaponName, " ", weapon.ShortName);
            string description = string.Concat(identity, " ", weapon.Description);
            var decision = new Decision();
            if (weapon.IsMissile)
            {
                bool air = weapon.AntiAirEffectiveness > Math.Max(weapon.AntiSurfaceEffectiveness, weapon.AntiRadarEffectiveness) || Has(description, Aerial);
                decision.Consider(weapon.AntiSurfaceEffectiveness > .01f || Has(description, Surface), 10, "rifle");
                decision.Consider(air, 20, "fox three");
                decision.Consider(air && Has(description, SemiActive), 30, "fox one");
                decision.Consider(air && (weapon.MinimumInfraredSignal > weapon.MinimumRadarSignal || Has(description, Heat)), 40, "fox two");
                decision.Consider(Has(identity, "arad"), 50, "magnum");
                decision.Consider(Has(description, "scythe") && (weapon.AntiAirEffectiveness > .01f || Has(description, "aam", "air-to-air", "air to air")), 60, "fox three");
            }
            decision.Consider(weapon.IsBomb || weapon.IsGlideBomb || Has(description, Bomb), 80, "pickle");
            decision.Consider(weapon.IsGun || Has(description, Gun), 90, "guns guns guns");
            return decision.Call;
        }
    }
}
