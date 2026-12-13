using System;
using RadioChatter.Game;
using RadioChatter.Speech;
using RadioChatter.Audio;
namespace RadioChatter.Comms {
 internal static class EmergencyArrivalPolicy {
  internal static string Text(string callsign,int variant){
   string call=string.Equals(callsign,"Falcon 1-1",StringComparison.OrdinalIgnoreCase)?"Falcon one-one":callsign;
   return call+(variant%2==0?", roger, and I have you as an emergency aircraft. Continue inbound.":", copy. I have you inbound as an emergency aircraft. Continue approach.");
  }
 }
 internal sealed partial class CommsDirector {
  int _emergencyAircraft,_emergencyBase,_emergencyVariant;
  float _emergencyAcknowledgedAt=-100;
  void RespondEmergencyArrival(Snapshot snapshot,string callsign){
   if(!snapshot.InMission||!snapshot.Player.Valid||snapshot.Player.Grounded||!TryDeckPadBase(snapshot,out var home))return;
   var approach=TowerControlWorld.Current;
   string voice=approach?.Approach==true?ProductionCast.Current.TowerVoice(approach.Site.Name):DeckPadVoice(home);if(voice==null||!_config.RecordedRadioEnabled.Value||!_config.ExpandedCastEnabled.Value)return;
   if(_emergencyAircraft==snapshot.Player.AircraftInstanceId&&_emergencyBase==home.InstanceId&&snapshot.Time>=_emergencyAcknowledgedAt&&snapshot.Time-_emergencyAcknowledgedAt<15)return;
   string text=EmergencyArrivalPolicy.Text(callsign,_emergencyVariant);
   if(!RecordedRadioLibrary.Current.IsPrepared(voice,text))return;
   if(approach!=null)GroundSpeechPlayback.Plan(0,text,new GroundSpeechReceipt{SpeakerStation=approach.Key,SharedSpeaker=approach.Display,SilentOnDestroyed=true});
   if(!QueueText(RadioRole.Tower,RadioEventType.TowerApproach,text,snapshot.Time,96,7,0,false,duplicateWindowSeconds:2,bypassStartupHold:true,recordedVoice:VoicePoolPolicy.Prefix+voice))return;
   _emergencyAircraft=snapshot.Player.AircraftInstanceId;_emergencyBase=home.InstanceId;_emergencyAcknowledgedAt=snapshot.Time;_emergencyVariant++;
   BindProcedureStation(home);_approachAnnounced=true;
   if(approach?.Approach==true&&!home.IsCarrier){_approachDestination=home.InstanceId;_approachContact=true;_approachHandoffQueued=_approachHandoffFinished=false;_approachReplyStation=approach.Key;_approachLastReply=snapshot.Time;}
   // Acknowledge the declared emergency; never fabricate an AI traffic priority,
   // runway clearance, rescue dispatch or damage state. Native clearance gates remain.
   if(UseDeckPadTower(snapshot))_deckPad.Begin(snapshot.Player,home,true);
   else if(UseProceduralTower(snapshot))_towerProcedure.Begin(snapshot.Player,home,true);
  }
  void ResetEmergencyArrival(){_emergencyAircraft=_emergencyBase=_emergencyVariant=0;_emergencyAcknowledgedAt=-100;}
 }
}
