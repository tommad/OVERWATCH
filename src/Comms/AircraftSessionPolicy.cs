namespace Overwatch.Comms
{
    internal static class AircraftSessionPolicy
    {
        // HUD rebinding is advisory; a changed authoritative snapshot confirms it.
        public static bool ShouldResetFromHudEvent(int currentAircraftId, int eventAircraftId, int snapshotAircraftId)
        {
            if (snapshotAircraftId == 0 || snapshotAircraftId == currentAircraftId) return false;
            return snapshotAircraftId == eventAircraftId;
        }
    }
    internal static class FlightExitPolicy
    {
        public static bool IsNormalAirportExit(bool successfulSortie, bool aircraftDestroyed, bool grounded, bool nearAirbase) =>
            successfulSortie || (grounded && nearAirbase && !aircraftDestroyed);
    }
}
