namespace RadioChatter.Comms {
 internal static class TowerDepartureOccupancyPolicy {
  internal static bool KeepsFirst(bool arrival,bool granted,bool onRunway)=>!arrival&&granted&&onRunway;
  internal static bool AnnounceQueue(bool arrival,bool onRunway)=>arrival||!onRunway;
 }
}
