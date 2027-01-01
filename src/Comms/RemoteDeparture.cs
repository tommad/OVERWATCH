using Overwatch.Game;

namespace Overwatch.Comms {
 internal sealed partial class CommsDirector {
  bool LocalDepartureController(Snapshot snapshot, out AirbaseInfo field) =>
   TowerDepartureContext.TryLocalController(snapshot,TowerVoiceStation.Supports,out field);

  bool RespondRemoteDeparture(Snapshot snapshot, string callsign) {
   if(!snapshot.Player.Grounded) return false;
   LeaveApproachArrival();
   if(LocalDepartureController(snapshot, out var local)) { BindProcedureStation(local); return false; }
   var slots = VoiceSlots(callsign);
   string controller = "none"; float distance = float.PositiveInfinity;
   if(TowerControlWorld.Available){
    var current=TowerControlWorld.Current;
    if(current!=null&&current.Operational){
     Overwatch.Audio.ProductionCast.Current.TowerStation=current.Site.Name;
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
