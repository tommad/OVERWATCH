using RadioChatter.Game;
namespace RadioChatter.Comms {
 internal sealed partial class CommsDirector {
  bool QueueUntrackedDepartureHandoff(Snapshot snapshot,AirbaseInfo home){
   if(home.IsCarrier||home.InstanceId==0||LocalTowerOffline())return false;
   foreach(var control in snapshot.BaseControls)if(control.Id==home.InstanceId&&(!control.Friendly||control.Disabled))return false;
   BindProcedureStation(home);
   var slots=VoiceSlots(_config.EffectivePlayerCallsign);slots["tower_station"]=home.Name;
   string text=_phrases.Render("tower_proc_handoff",slots);
   string voice=PrepareRecorded(RadioRole.Tower,RadioEventType.TowerAirborne,"tower_proc_handoff",slots,0,ref text);
   if(voice==null){_log.LogWarning("Post-takeoff Tower handoff recording unavailable: "+home.Name+"; visual check-in prompt retained.");return false;}
   bool queued=QueueText(RadioRole.Tower,RadioEventType.TowerAirborne,text,snapshot.Time,VoiceResponsePriority,5,0,false,duplicateWindowSeconds:2,bypassStartupHold:true,recordedVoice:voice);
   _log.LogInfo("Post-takeoff recorded Tower handoff: "+home.Name+"; queued="+queued+"; no departure clearance invented.");return queued;
  }
 }
}
