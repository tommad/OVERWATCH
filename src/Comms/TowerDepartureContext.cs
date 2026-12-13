using System;
using RadioChatter.Game;

namespace RadioChatter.Comms {
 internal static class TowerDepartureContext {
  internal const string Advisory = "You're outside local tower control. Departure from your present position is at your discretion. Contact Overwatch on Command once airborne.";
  static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
  static bool Position(GPos p) => Finite(p.x) && Finite(p.y) && Finite(p.z);
  static float Radius(AirbaseInfo field) => Finite(field.RadiusM) && field.RadiusM > 0 ? field.RadiusM : 0;
  internal static bool TryLocalController(Snapshot s, Predicate<AirbaseInfo> supports, out AirbaseInfo field) {
   field = default;
   if(s == null || !s.InMission || !s.Player.Valid || s.Player.Destroyed || s.Player.Ejected || !Position(s.Player.Position) || supports == null) return false;
   float best = float.PositiveInfinity;
   foreach(var candidate in s.FriendlyAirbases) {
    if(candidate.InstanceId == 0 || !Position(candidate.Position) || !supports(candidate)) continue;
    float distance = GPos.Distance2D(s.Player.Position, candidate.Position);
    if(distance <= Math.Max(1500, Radius(candidate) + 2500) && distance < best) { field = candidate; best = distance; }
   }
   return field.InstanceId != 0;
  }
  internal static bool AtFriendlyDepartureSite(Snapshot s) {
   if(s == null || !s.InMission || !s.Player.Valid || s.Player.Destroyed || s.Player.Ejected || !Position(s.Player.Position)) return false;
   foreach(var field in s.FriendlyAirbases)
    if(field.InstanceId != 0 && Position(field.Position) && GPos.Distance2D(s.Player.Position, field.Position) <= Math.Max(500, Radius(field) + 500)) return true;
   return false;
  }
 }

 internal sealed partial class CommsDirector {
  bool LocalDepartureController(Snapshot snapshot, out AirbaseInfo field) =>
   TowerDepartureContext.TryLocalController(snapshot, candidate => !_config.ExpandedCastEnabled.Value || TowerVoiceStation.Supports(candidate), out field);

  bool RespondRemoteDeparture(Snapshot snapshot, string callsign) {
   if(!snapshot.Player.Grounded) return false;
   LeaveApproachArrival();
   if(LocalDepartureController(snapshot, out var local)) { BindProcedureStation(local); return false; }
   var slots = VoiceSlots(callsign);
   string controller = "none"; float distance = float.PositiveInfinity;
   if(TowerControlWorld.Available){
    var current=TowerControlWorld.Current;
    if(current!=null&&current.Operational){
     RadioChatter.Audio.ProductionCast.Current.TowerStation=current.Site.Name;
     GroundSpeechPlayback.Plan(0,TowerDepartureContext.Advisory,new GroundSpeechReceipt{SpeakerStation=current.Key,SharedSpeaker=current.Display,SilentOnDestroyed=true});
     QueueVoiceResponse(RadioRole.Tower,RadioEventType.VoiceCommandResponse,"tower_remote_departure",slots,snapshot.Time);
    }else _output.ShowSubtitle(RadioRole.System,"Outside active local control. After departure, select Command and check in with Overwatch.",8);
    _log.LogInfo("Remote departure advisory: airspace="+(current?.Display??"uncontrolled")+"; no runway clearance issued.");return true;
   }
   if(TryGetHomeBase(snapshot, out var remote, out distance) && distance < 35000) {
    BindProcedureStation(remote); controller = remote.Name;
    QueueVoiceResponse(RadioRole.Tower, RadioEventType.VoiceCommandResponse, "tower_remote_departure", slots, snapshot.Time);
   } else {
    _output.ShowSubtitle(RadioRole.System, "Outside local tower control. After departure, select Command and check in with Overwatch.", 8);
   }
   _log.LogInfo("Remote departure advisory: controller=" + controller + "; distanceM=" + distance.ToString("0") + "; aircraft=" + snapshot.Player.AircraftInstanceId + "; no runway clearance issued.");
   return true;
  }
 }
}
