using System.Text.RegularExpressions;
using RadioChatter.Game;
using RadioChatter.Speech;
namespace RadioChatter.Comms{
 internal static class TaskCancelPolicy{
  internal static bool Matches(string text){
   string n=SpeechText.Normalize(text);
   if(LocalCommandInterpreter.QuestionOrReport(n))return false;
   if(Regex.IsMatch(n,@"\b(do not|don t|dont|never)\s+(cancel|abort|terminate|drop)\b"))return false;
   return Regex.IsMatch(n,@"\b(cancel|abort|terminate|drop)\s+(?:(?:my|the|current|active|assigned|this|that)\s+)*(?:(?:cas|cap|sead|strike|maritime strike|search and destroy)\s+)?(?:task|tasking|assignment|mission|assist|support task|counter battery|counterbattery|broken arrow)\b");
  }
 }
 internal sealed partial class GroundSupportCoordinator{
  internal bool CancelPlayerTask(float now){
   bool broken=ReleaseBrokenArrow(now);
   bool pendingBattery=_counterBattery.Active||_counterBattery.Phase==CounterBatteryPhase.Complete&&!_counterBattery.CompletionHeard;
   bool cancelled=broken||pendingBattery||_activeGroup!=null||_lostContact!=null&&!_lostContact.Done;
   if(pendingBattery)CancelCounterBattery(now,false);
   CancelLostContactChecks();
   var group=_activeGroup;
   if(group!=null){
    CancelCasSupport(group);CancelStatus(group);group.Accepted=false;group.Pending=false;group.Dismissed=true;group.DismissedAt=now;
    RemoveQueuedGroundSupport(group.Id);CancelHailAudioAndRescheduleOthers(group,now);_activeGroup=null;
    CancelTransmissions(RadioEventType.SupportHandoff);CancelTransmissions(RadioEventType.GroundSupportAcknowledged);CancelTransmissions(RadioEventType.GroundSupportVector);
    GroundSupportMapHighlight.Set(null,null);GroundSupportHud.Set(false,default(GPos),null);
   }
   return cancelled;
  }
 }
 internal sealed partial class CommsDirector{
  private void CancelPlayerAssignment(float now,string callsign){
   bool existed=_resupplyTask.Active||_missionTask.Active||_flightMissionRole!=FlightMissionRole.None;
   existed=_groundSupport.CancelPlayerTask(now)||existed;
   ResetMissionRoleToGeneral("player cancelled task",now,true);
   _localLlm=new LocalRadioLlm();_llmRequestedAt=float.NegativeInfinity;_llmAircraft=0;
   foreach(var type in new[]{RadioEventType.VoiceCommandResponse,RadioEventType.CasBriefing,RadioEventType.CasProgress,RadioEventType.CasSupportComplete,RadioEventType.VectorToTarget})CancelTransmissions(type);
   Queue(RadioRole.Awacs,RadioEventType.VoiceCommandResponse,existed?"task_cancelled":"awacs_no_objective",VoiceSlots(callsign),now,VoiceResponsePriority,5f,0f,false,bypassStartupHold:true);
  }
 }
}
