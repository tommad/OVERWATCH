using System;
using System.Text.RegularExpressions;
using Overwatch.Game;
using Overwatch.Speech;
using Overwatch.Audio;
namespace Overwatch.Comms {
 internal static class PlayerDialoguePolicy {
  internal static bool Courtesy(string text,string player){
   string n=TowerRadioNames.DestinationWords(text);
   bool other=false;
   n=Regex.Replace(n,@"\bfalcon\s+(?:(?:\d+|zero|oh|one|two|three|four|five|six|seven|eight|nine|niner|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|thirty|forty|fifty|sixty)\s*){1,5}",m=>{if(!VoiceIntentParser.ContainsSpokenCallsign(m.Value,player)){other=true;return m.Value;}return " ";});
   if(other)return false;
   n=Regex.Replace(n,@"\b(?:south boscali|north boscali|maris|sandrift|agrapol|dustbowl|vigil cay)?\s*(?:tower|overwatch|awacs)\b"," ");
   n=Regex.Replace(n,@"\s+"," ").Trim();
   return Regex.IsMatch(n,@"^(?:(?:copy|solid copy|roger|wilco|understood|thanks|thank you|affirm|affirmative)(?: (?:copy|roger|thanks|thank you))?(?: (?:over|out))?|over|out)$");
  }
  internal static bool ReportAirborne(string text){string n=SpeechText.Normalize(text);return !RequestOrNegative(n)&&Regex.IsMatch(n,@"\b(airborne|taking off|wheels up|departing)\b");}
  internal static bool ReportTouchdown(string text){string n=SpeechText.Normalize(text);return !RequestOrNegative(n)&&Regex.IsMatch(n,@"\b(touchdown|touched down|we (?:have )?landed|on the ground)\b");}
  static bool RequestOrNegative(string n)=>Regex.IsMatch(n,@"\b(request|requesting|clearance|cleared|not|negative|unable|confirm|are we|am i|can|could|should|would|did|what|when)\b");
  internal static bool TaskStatus(string text)=>Regex.IsMatch(SpeechText.Normalize(text),@"\b(my (?:task|tasking|assignment|mission)|task status|mission status|who am i (?:assisting|supporting)|what (?:is|s) my (?:task|assignment)|repeat (?:my |the )?briefing|recap (?:my |the )?(?:task|briefing))\b")&&!Regex.IsMatch(SpeechText.Normalize(text),@"\b(cancel|abort|drop|terminate|switch|change|accept|decline|unable)\b");
  internal static bool AmbiguousCas(string text)=>Regex.IsMatch(SpeechText.Normalize(text),@"\b(give me|send me|need|want) (?:some |a )?close air(?: support)?$");
  internal static bool TaskingRequest(string text){
   string n=SpeechText.Normalize(text);
   return !Regex.IsMatch(n,@"\b(not|negative|unable|never|don t|dont|do not|cancel|abort|what|how|why|when|if|whether)\b")&&
    Regex.IsMatch(n,@"\b(?:request(?:ing)?|need|want|give me|assign me|can (?:i|we) (?:get|have)) (?:a |some |new |fresh )?(?:tasking|task|mission|assignment)(?: please)?$");
  }
 }
 internal sealed class TaskingChoiceExchange {
  readonly int _mission, _aircraft;
  float _openedAt = float.PositiveInfinity;
  internal TaskingChoiceExchange(Snapshot world){_mission=world.MissionInstanceId;_aircraft=world.Player.AircraftInstanceId;}
  internal bool AppliesTo(Snapshot world)=>world!=null&&world.InMission&&world.Player.Valid&&!world.Player.Destroyed&&
   !world.Player.Ejected&&world.MissionInstanceId==_mission&&world.Player.AircraftInstanceId==_aircraft;
  internal void Open(float finishedAt){_openedAt=finishedAt;}
  internal bool CanReply(Snapshot world,float capturedAt,float now,float lifetime)=>
   AppliesTo(world)&&_openedAt<=capturedAt&&capturedAt<_openedAt+lifetime&&capturedAt<=now&&now-capturedAt<=lifetime;
 }
 internal sealed partial class CommsDirector {
  const float RadioConfirmationLifetime=20;
  float _clarifyCasUntil,_confirmCheckInUntil;int _clarifyAircraft;
  TaskingChoiceExchange _taskingChoices;
  void PromptTaskingChoices(Snapshot world,float now){
   var exchange=new TaskingChoiceExchange(world);
   if(!exchange.AppliesTo(world))return;
   const string text=RecordedAudioProvider.TaskingChoicesText;
   if(!QueueText(RadioRole.Awacs,RadioEventType.VoiceCommandResponse,text,now,VoiceResponsePriority,
    12,0,false,duplicateWindowSeconds:3,bypassStartupHold:true,recordedVoice:RecordedAudioProvider.CommandRadioVoiceId))return;
   _taskingChoices=exchange;
   GroundSpeechPlayback.Plan(0,text,new GroundSpeechReceipt{
    SilentOnDestroyed=true,
    Valid=()=>_taskingChoices==exchange&&exchange.AppliesTo(_experienceSnapshot),
    OnFinished=()=>{
     exchange.Open(_experienceSnapshot.Time);
     _output.ShowSubtitle(RadioRole.System,"Choose CAS, CAP, SEAD, strike, maritime strike, or search and destroy.",RadioConfirmationLifetime);
    }
   });
   _log.LogInfo("Tasking request understood; waiting for the recorded mission choices. Current assignment retained.");
  }
  bool TryPlayerDialogue(Snapshot s,string text,VoiceIntent intent,RadioNet net,float now){
   _experienceSnapshot=s;
   bool awacs=intent.Station==VoiceStation.Awacs;
   string n=SpeechText.Normalize(text);
   if(TryExpandedDialogue(s,text,intent,now))return true;
    if(awacs&&PlayerDialoguePolicy.TaskingRequest(text)){
     _clarifyCasUntil=_confirmCheckInUntil=0;
     PromptTaskingChoices(s,now);return true;
    }
   if(_clarifyAircraft==s.Player.AircraftInstanceId&&net==RadioNet.Command){
    if(now<_clarifyCasUntil&&Regex.IsMatch(n,@"^(?:a |the )?(?:cas |close air support )?(?:task|mission)(?: please)?$")){
     _clarifyCasUntil=0;HandleVoiceCommand(s,"Overwatch, "+_config.EffectivePlayerCallsign+", requesting a CAS mission",now,true,net);return true;
    }
    if(now<_confirmCheckInUntil&&Regex.IsMatch(n,@"^(?:yes|affirm|affirmative|correct|copy)(?: overwatch)?$")){
     _confirmCheckInUntil=0;HandleVoiceCommand(s,"Overwatch, "+_config.EffectivePlayerCallsign+", checking in",now,true,net);return true;
    }
   }
   if(awacs&&PlayerRecoveryPolicy.Cancel(text)){
    _playerRecovery.Clear();QueueExperienceParts(new[]{"recovery/cancelled"},s,85);return true;
   }
   if(awacs&&PlayerRecoveryPolicy.Query(text)){
    if(_playerRecovery.Same(s))SendRecoveryVector(s,false,false);
    else if(PlayerRecoveryPolicy.Nearest(s,out var field)&&PlayerRecoveryPolicy.RegisterVector(s,field,_config.EffectivePlayerCallsign,false,false,out var directions,false))QueueExperienceText(directions,s,70,field.InstanceId);
    else QueueExperienceParts(new[]{"recovery/no-field"},s,70);
    return true;
   }
   if(awacs&&_awaitingAwacsCheckIn&&Regex.IsMatch(n,@"\bchicken$")){
    _clarifyAircraft=s.Player.AircraftInstanceId;_clarifyCasUntil=0;_confirmCheckInUntil=now+RadioConfirmationLifetime;
    QueueExperienceParts(new[]{"dialogue/confirm-checkin"},s,65);return true;
   }
   if(awacs&&PlayerDialoguePolicy.AmbiguousCas(text)){
    _clarifyAircraft=s.Player.AircraftInstanceId;_confirmCheckInUntil=0;_clarifyCasUntil=now+RadioConfirmationLifetime;
    QueueExperienceParts(new[]{"dialogue/clarify-cas"},s,65);return true;
   }
   if(awacs&&Regex.IsMatch(n,@"\b(?:i|we) (?:need|require|request|are requesting) (?:air )?(?:support|assistance|help)\b|\brequest(?:ing)? (?:air cover|immediate assistance|support for (?:me|us))\b")&&!Regex.IsMatch(n,@"\b(not|no|dont|don t|do not|never|unable)\b")&&!RadioConversation.Emergency(text)){
    QueueExperienceParts(new[]{"dialogue/request-support"},s,75);return true;
   }
   if(awacs&&PlayerDialoguePolicy.TaskStatus(text)){
    if(_playerRecovery.Same(s)){SendRecoveryVector(s,false,false);return true;}
    bool active=_resupplyTask.Active||_groundSupport.HasActiveTask||_missionTask.Active||_naval!=null&&_naval.ActiveTask;
    if(!active)QueueExperienceParts(new[]{"dialogue/no-task"},s,65);
    else HandleVoiceCommand(s,"Overwatch, "+_config.EffectivePlayerCallsign+", send targets",now,true,net);
    return true;
   }
   if(awacs&&Regex.IsMatch(n,@"\b(status|situation|sit rep|sitrep)\b")){
    string name=null;bool active=false,found=false;
    foreach(var u in s.UnitLifecycles)if(u.IsFriendly&&!u.IsPlayer){string candidate=FriendlyTacticalRegistry.Current.UnitCallsign(u.Id);
     if(candidate!=null&&VoiceIntentParser.ContainsSpokenCallsign(text,candidate)){found=true;name=candidate;if(!u.Disabled&&!IsKnownDestroyed(u.Id))active=true;}}
    if(found){QueueExperienceParts(new[]{active?"dialogue/unit-active":"dialogue/unit-inactive"},s,60);_log.LogInfo("Friendly status: "+name+"; active="+active);return true;}
   }
   if(intent.Station!=VoiceStation.Tower)return false;
   if(RadioConversation.Emergency(text)&&s.Player.Grounded){QueueVoiceResponse(RadioRole.Tower,RadioEventType.VoiceCommandResponse,"tower_ground_emergency",VoiceSlots(_config.EffectivePlayerCallsign),now);return true;}
   if(RadioConversation.Emergency(text))return false;
   bool airborne=PlayerDialoguePolicy.ReportAirborne(text),touchdown=PlayerDialoguePolicy.ReportTouchdown(text);
   if(!airborne&&!touchdown)return false;
   if(!s.Player.Valid||s.Player.Destroyed||s.Player.Ejected)return true;
   if(TryDeckPadBase(s,out var deck)&&deck.IsCarrier&&((airborne&&!s.Player.Grounded)||(touchdown&&s.Player.Grounded))&&QueueDeckPad(airborne?"handoff":"landed",s,deck,_config.EffectivePlayerCallsign))return true;
   if(airborne&&!s.Player.Grounded){
    CancelTransmissions(RadioEventType.TowerAirborne);_airborneAnnounced=true;
    _awaitingAwacsCheckIn=!_checkedInThisSortie;
    if(_awaitingAwacsCheckIn)_checkInReminderDue=Math.Min(_checkInReminderDue,now+8);
    QueueVoiceResponse(RadioRole.Tower,RadioEventType.TowerAirborne,"tower_departure_report",VoiceSlots(_config.EffectivePlayerCallsign),now);
   }else if(touchdown&&s.Player.Grounded){
    CancelTransmissions(RadioEventType.TowerGoAround);CancelTransmissions(RadioEventType.TowerLanded);_landedAnnounced=true;
    QueueVoiceResponse(RadioRole.Tower,RadioEventType.TowerLanded,"tower_touchdown_report",VoiceSlots(_config.EffectivePlayerCallsign),now);
   }else QueueVoiceResponse(RadioRole.Tower,RadioEventType.VoiceCommandResponse,"tower_report_unconfirmed",VoiceSlots(_config.EffectivePlayerCallsign),now);
   _log.LogInfo("Tower flight report: airborne="+airborne+" touchdown="+touchdown+" grounded="+s.Player.Grounded+"; no new clearance granted.");return true;
  }
 }
}
