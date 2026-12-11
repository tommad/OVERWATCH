using System;
using System.Text.RegularExpressions;
using RadioChatter.Audio;
using RadioChatter.Game;
using RadioChatter.Speech;

namespace RadioChatter.Comms {
 internal enum PlayerRtbReason {None,Rearm,Fuel,Damage,Routine}
 internal static class PlayerRtbReportPolicy {
  internal static bool VectorsRequested(string text) {
   string n=SpeechText.Normalize(text);
   return Regex.IsMatch(n,@"\b(vectors?|directions?|bearing|route|guide me|bring me home|get me home|take me home|way home|how (?:do|can|should) (?:i|we) (?:return|get|go))\b|\b(?:request(?:ing)?|give me|send|need|what|which|confirm) (?:a |the |my )?heading\b");
  }
  internal static PlayerRtbReason Reason(string text) {
   string n=SpeechText.Normalize(text);
   if(VectorsRequested(n)||Regex.IsMatch(n,@"\b(not|negative|never|cancel|cancelled|canceled|no longer|do not|dont|don t|can i|could i|should i|would i|what if|when)\b"))return PlayerRtbReason.None;
   if(!Regex.IsMatch(n,@"\b(r t b|rtb|return(?:ing)? (?:back )?(?:to (?:the )?base|home)|head(?:ing)? (?:back )?(?:to (?:the )?base|home)|going (?:back )?(?:to (?:the )?base|home)|(?:return(?:ing)?|head(?:ing)? back) (?:for|to) (?:rearm(?:ing)?|re arm(?:ing)?|refuel(?:ing)?|repairs?))\b"))return PlayerRtbReason.None;
   // A rearm report does not establish Winchester, Bingo or an emergency.
   if(Regex.IsMatch(n,@"\b(rearm(?:ing)?|re arm(?:ing)?|reload|replenish(?:ing)? (?:our )?(?:ordnance|weapons|ammunition))\b"))return PlayerRtbReason.Rearm;
   if(Regex.IsMatch(n,@"\b(fuel|refuel(?:ing)?|bingo)\b"))return PlayerRtbReason.Fuel;
   if(Regex.IsMatch(n,@"\b(damage(?:d)?|repairs?|hit)\b"))return PlayerRtbReason.Damage;
   return PlayerRtbReason.Routine;
  }
  internal static string Recording(PlayerRtbReason reason)=>reason==PlayerRtbReason.None?null:"awacs_player_rtb_"+(reason==PlayerRtbReason.Routine?"generic":reason.ToString().ToLowerInvariant());
 }
 internal sealed partial class CommsDirector {
  readonly PlayerSortieHome _sortieHome=new PlayerSortieHome();
  bool RespondPlayerRtb(Snapshot s,string text,VoiceIntent intent,float now,string callsign) {
   if(intent.Station!=VoiceStation.Awacs)return QueueVoiceResponse(RadioRole.Tower,RadioEventType.VoiceCommandResponse,"tower_player_help",VoiceSlots(callsign),now);
   string key=PlayerRtbReportPolicy.Recording(PlayerRtbReportPolicy.Reason(text));
   if(key==null)return false;
   _experienceSnapshot=s;
   string acknowledgement="rtb/report/"+key.Substring("awacs_player_rtb_".Length);
   if(PlayerRecoveryPolicy.Nearest(s,out var home)) {
    bool homePlate=_sortieHome.IsHome(s,home);
    if(PlayerRecoveryPolicy.RegisterVector(s,home,callsign,true,false,out var directions,false,acknowledgement,homePlate:homePlate)) {
     _log.LogInfo("Player RTB recovery: reason="+key+"; nearest usable friendly field="+home.Name+"; confirmed home plate="+homePlate+"; normal arrival, no emergency or task cancellation.");
     return QueueExperienceText(directions,s,VoiceResponsePriority,home.InstanceId);
    }
    _log.LogWarning("RTB recovery composition unavailable for "+home.Name+"; using the recorded acknowledgement.");
   }else if(CasComponentLibrary.Current.Has(acknowledgement))return QueueExperienceParts(new[]{acknowledgement,"recovery/no-field"},s,VoiceResponsePriority);
   var slots=VoiceSlots(callsign);slots["recorded_delivery"]="composed";
   if(!RecordedRadioLibrary.Current.TryPick("overlord",key,slots,out var line)) {
    _log.LogWarning("Player RTB acknowledgement recording unavailable: "+key);
    return QueueRecordedController("awacs_unable","say_again_awacs",now);
   }
   _experienceSnapshot=s;
   int aircraft=s.Player.AircraftInstanceId,mission=s.MissionInstanceId;
   GroundSpeechPlayback.Plan(0,line.Text,new GroundSpeechReceipt{SilentOnDestroyed=true,Valid=()=>_experienceSnapshot!=null&&_experienceSnapshot.InMission&&_experienceSnapshot.Player.Valid&&_experienceSnapshot.Player.AircraftInstanceId==aircraft&&_experienceSnapshot.MissionInstanceId==mission&&!_experienceSnapshot.Player.Destroyed&&!_experienceSnapshot.Player.Ejected});
   bool queued=QueueText(RadioRole.Awacs,RadioEventType.VoiceCommandResponse,line.Text,now,VoiceResponsePriority,6,0,false,duplicateWindowSeconds:3,bypassStartupHold:true,recordedVoice:VoicePoolPolicy.Prefix+RecordedRadioLibrary.Current.BindSelected(line));
   _log.LogInfo("Player RTB report: "+key+"; recorded acknowledgement "+(queued?"queued":"duplicate or unavailable")+"; assignment and emergency state retained.");
   return queued;
  }
 }
}
