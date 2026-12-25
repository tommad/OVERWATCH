namespace Overwatch.Comms
{
    // Recording keys are an external content contract. Keep all field/deck
    // variants in one table so adding an operation cannot mix those dialects.
    internal static class CarrierCommsPolicy
    {
        static readonly string[,] Recordings = {
            { "tower_takeoff", "tower_airborne", "tower_approach", "tower_final", "tower_landed", "tower_continue_inbound" },
            { "carrier_launch", "carrier_airborne", "carrier_approach", "carrier_recovery", "carrier_landed", "carrier_continue_inbound" }
        };
        static string Select(bool deck, int operation) => Recordings[deck ? 1 : 0, operation];
        public static bool IsCarrierAirbase(bool attachedAirbase, bool hasSkiJump, bool hasArrestor) =>
            (attachedAirbase ? 1 : 0) + (hasSkiJump ? 1 : 0) + (hasArrestor ? 1 : 0) != 0;
        public static string TakeoffPhraseKey(bool carrier) => Select(carrier, 0);
        public static string AirbornePhraseKey(bool carrier) => Select(carrier, 1);
        public static string ApproachPhraseKey(bool carrier) => Select(carrier, 2);
        public static string FinalPhraseKey(bool carrier) => Select(carrier, 3);
        public static string LandedPhraseKey(bool carrier) => Select(carrier, 4);
        public static string ContinueInboundPhraseKey(bool carrier) => Select(carrier, 5);
    }
}
