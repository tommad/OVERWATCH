using System;
using System.Text.RegularExpressions;
using Overwatch.Game;
namespace Overwatch.Comms {
 internal interface IClearancePromptOutput {void ShowClearancePrompt(string station,bool grounded);}
 internal static class PlayerClearanceRequest {
  internal static string Station(AirbaseInfo home)=>home.IsCarrier?"Carrier Control":home.Name;
  internal static string Prompt(string station,bool grounded){
   string position=station=="Carrier Control"?" on the flight deck":" on the apron";
   return "[RADIO] Say: \""+station+", unassigned aircraft"+(grounded?position+". Requesting departure clearance and callsign.":". Requesting a callsign.")+"\"";
  }
  internal static bool Matches(string text){string t=Regex.Replace(SpeechText.Normalize(text),@"\bcall\s+sign\b","callsign");return !Regex.IsMatch(t,@"\b(cancel|negative|unable|do not|dont|don t|never|not)\b")&&Regex.IsMatch(t,@"\b(clearance delivery|request(?:ing)? (?:(?:departure|takeoff|take off) )?clearance and (?:a )?callsign|request(?:ing)? (?:a )?callsign|assign (?:me )?(?:a )?callsign)\b");}
 }
 internal sealed class LocalClearanceSession {
  int _mission,_faction;bool _begun;internal bool Delivered{get;private set;}
  internal bool Needs(Snapshot s){
   if(s==null||!s.InMission||s.Mode!=GameMode.SinglePlayerOrHost)return false;
   if(!_begun||_mission!=s.MissionInstanceId||_faction!=s.LocalFactionInstanceId){_begun=true;_mission=s.MissionInstanceId;_faction=s.LocalFactionInstanceId;Delivered=false;}
   return !Delivered;
  }
  internal void Deliver(Snapshot s){if(Needs(s))Delivered=true;}
  internal void Reset(){_begun=Delivered=false;_mission=_faction=0;}
 }
 internal sealed partial class CommsDirector {
  readonly LocalClearanceSession _localClearance=new LocalClearanceSession();
  bool HandlePlayerClearance(Snapshot world,string text,RadioNet source){
   if(world==null||!world.InMission||PlayerRadioIdentity.Waiting)return false;
   bool multiplayer=MultiplayerRadio.Active;
   bool firstAssignment=multiplayer?!PlayerRadioIdentity.Delivered:_localClearance.Needs(world);
   if(!multiplayer&&world.Mode!=GameMode.SinglePlayerOrHost)return false;
   bool request=PlayerClearanceRequest.Matches(text);
   if(!request){
    if(multiplayer&&firstAssignment&&!RadioConversation.Emergency(text)){
     _output.ShowSubtitle(RadioRole.System,"Contact Tower: ‘Tower, requesting clearance delivery.’",6);return true;
    }
    return false;
   }
   RadioNet net=source!=RadioNet.Auto?source:RadioNetPanel.Active?RadioNetPanel.LastTransmit:RadioNet.Tower;
   if(net!=RadioNet.Tower){_output.ShowSubtitle(RadioRole.System,"Select Tower to request clearance delivery.",5);return true;}
   if(!world.Player.Valid||!TryGetHomeBase(world,out var home,out var distance)||distance>35000){_output.ShowSubtitle(RadioRole.System,"No friendly tower in range for clearance delivery.",5);return true;}
   if(multiplayer&&firstAssignment)MultiplayerRadio.RequestClearanceDelivery();
   else {
    if(!multiplayer&&firstAssignment){
     _localClearance.Deliver(world);
     _log.LogInfo("Singleplayer clearance delivery: "+_config.EffectivePlayerCallsign+"; preserved across aircraft respawns.");
    }
    // An explicit repeat uses the current assignment. Only the original request allocates a slot.
    QueuePlayerClearance(world);
   }
   return true;
  }
  internal void QueuePlayerClearance(Snapshot world=null){
   world=world??RadioRuntime.RecognitionSnapshot;if(world==null||!world.Player.Valid)return;
   if(!TryGetHomeBase(world,out var home,out var distance)||distance>35000)return;
   string station=PlayerClearanceRequest.Station(home);
   Overwatch.Audio.ProductionCast.Current.TowerStation=station;
   string callsign=_config.EffectivePlayerCallsign;var slots=VoiceSlots(callsign);slots["tower_station"]=station;
   var deliveryRunway=new TowerProcedureSession();
   if(!home.IsCarrier&&world.Player.Grounded&&
      (!world.Player.VerticalOperationsSupported||!DeckPadProcedureSession.UsePadForLandDeparture(world.Player,home))&&
      distance<Math.Max(2000,home.RadiusM+500)&&deliveryRunway.Begin(world.Player,home,false)&&deliveryRunway.TryRunway(home,out var runway)&&TowerRunwaySelection.DistanceFromSegment(world.Player.Position,runway.Start,runway.End)<2000)slots["runway"]=RadioText.RunwayReference(runway.Name);
   string text="Unassigned aircraft, "+TowerRadioNames.Spoken(station)+". Your callsign is "+callsign+". Contact Tower when ready for departure.";
   string voice=PrepareRecorded(RadioRole.Tower,RadioEventType.VoiceCommandResponse,"tower_player_delivery",slots,0,ref text);
   if(voice==null){_log.LogWarning("Clearance recording unavailable: station="+station+" callsign="+callsign+" runway="+(slots.TryGetValue("runway",out string attemptedRunway)?attemptedRunway:"unspecified"));_output.ShowSubtitle(RadioRole.System,"Your assigned callsign is "+callsign+". Tower recording unavailable.",7);return;}
   // The land-sector controller can still be populated while tuned to a moving carrier.
   string replyStation=home.IsCarrier?station:TowerControlWorld.Current?.Key;
   if(replyStation!=null)GroundSpeechPlayback.Plan(0,text,new GroundSpeechReceipt{SpeakerStation=replyStation,SharedSpeaker=TowerRadioNames.Spoken(station),SilentOnDestroyed=true});
   QueueText(RadioRole.Tower,RadioEventType.VoiceCommandResponse,text,world.Time,VoiceResponsePriority,7,0,false,duplicateWindowSeconds:2,bypassStartupHold:true,recordedVoice:voice);
  }
 }
}
