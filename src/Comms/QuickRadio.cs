using System;
using System.Linq;
using Overwatch.Game;
using Overwatch.Audio;
namespace Overwatch.Comms {
 internal enum QuickRadioAction { CheckIn,Repeat,AcceptAssist,DeclineAssist,Callsign,Departure,Approach,Landing,FieldInSight,RunwayVacated,Readback,Mayday,RtbRearm,RtbFuel,RtbDamage,RtbRoutine,CancelMayday,Picture,CasTask,CapTask,SeadTask,StrikeTask,MaritimeTask,SearchTask,TargetVector,SupportVector,RecoveryVector,TargetBrief,CancelTask,RadioCheck,RadioQuiet,RadioResume,VerticalTakeoff,ConventionalTakeoff }
 internal sealed class QuickRadioState {
  internal MapTaskBoardState Board=new MapTaskBoardState();internal string Tower,Readback,Notice;
  internal bool Valid,TowerAvailable,CanCommand,TowerBusy;internal RadioNet Selected;
  internal TowerDepartureModeExchange DepartureChoice;
 }
 internal struct QuickRadioRequest {
  internal int Mission,Aircraft;internal string Target;internal QuickRadioAction Action;
  internal TowerDepartureModeExchange DepartureChoice;
 }
 internal static class QuickRadioPolicy {
  internal static TowerDepartureMode DepartureMode(QuickRadioAction action) =>
   action==QuickRadioAction.VerticalTakeoff ? TowerDepartureMode.Vertical :
   action==QuickRadioAction.ConventionalTakeoff ? TowerDepartureMode.Conventional : TowerDepartureMode.None;
  internal static bool TowerAction(QuickRadioAction action)=>(action>=QuickRadioAction.Callsign&&action<=QuickRadioAction.Readback)||DepartureMode(action)!=TowerDepartureMode.None;
  internal static bool Assist(MapTaskRow row)=>row!=null&&row.Kind!=MapTaskKind.Mission&&row.Kind!=MapTaskKind.NavalResupply;
  internal static bool Allowed(QuickRadioState state,QuickRadioAction action,out string reason){
   reason=null;if(state==null||!state.Valid){reason="Select a live aircraft first.";return false;}
   if(!Enum.IsDefined(typeof(QuickRadioAction),action)){reason="Unknown radio menu action.";return false;}
   bool tower=TowerAction(action)||action==QuickRadioAction.Repeat&&state.Selected==RadioNet.Tower;
   if(state.Selected!=(tower?RadioNet.Tower:RadioNet.Command)){reason=tower?"Tune Tower for this request.":"Tune Command for this request.";return false;}
   if(tower&&!state.TowerAvailable){reason="No local tower or approach controller is available.";return false;}
   if(action!=QuickRadioAction.Callsign&&action!=QuickRadioAction.Mayday&&!state.CanCommand){reason=state.Notice??"Contact Tower for your callsign first.";return false;}
   if(DepartureMode(action)!=TowerDepartureMode.None){
    if(state.DepartureChoice==null){reason="Tower is no longer waiting for a takeoff choice.";return false;}
    if(state.TowerBusy){reason="Wait for Tower to finish speaking.";return false;}
   }
   if((action==QuickRadioAction.AcceptAssist||action==QuickRadioAction.DeclineAssist)&&state.Board.RequestPending){reason="A request is already awaiting the host.";return false;}
   if(action==QuickRadioAction.Readback&&(state.TowerBusy||string.IsNullOrEmpty(state.Readback))){reason=state.TowerBusy?"Wait for Tower to finish speaking.":"No readback is currently required.";return false;}return true;
  }
  internal static string Words(QuickRadioAction action,string player,string awacs,string tower,string target=null,string readback=null){
   string station=TowerAction(action)?tower:awacs;
   if(action==QuickRadioAction.Repeat&&tower!=null)station=tower;
   string opening=station+", "+player+", ";
   switch(action){
    case QuickRadioAction.CheckIn:return opening+"checking in.";
    case QuickRadioAction.Repeat:return opening+"say again your last.";
    case QuickRadioAction.AcceptAssist:return target+", "+player+", inbound to assist.";
    case QuickRadioAction.DeclineAssist:return target+", "+player+", unable to assist.";
    case QuickRadioAction.Callsign:return tower+", unassigned aircraft. Requesting departure clearance and callsign.";
    case QuickRadioAction.Departure:return opening+"ready for departure, requesting takeoff.";
    case QuickRadioAction.Approach:return opening+"requesting approach.";
    case QuickRadioAction.Landing:return opening+"requesting landing.";
    case QuickRadioAction.FieldInSight:return opening+"field in sight.";
    case QuickRadioAction.RunwayVacated:return opening+"runway vacated.";
    case QuickRadioAction.Readback:return readback;
    case QuickRadioAction.Mayday:return opening+"Mayday, Mayday, Mayday. Requesting emergency assistance.";
    case QuickRadioAction.RtbRearm:return opening+"returning to base for rearm.";
    case QuickRadioAction.RtbFuel:return opening+"returning to base for fuel.";
    case QuickRadioAction.RtbDamage:return opening+"returning to base for repairs.";
    case QuickRadioAction.RtbRoutine:return opening+"returning to base.";
    case QuickRadioAction.CancelMayday:return opening+"cancel my Mayday.";
    case QuickRadioAction.Picture:return opening+"request picture.";
    case QuickRadioAction.CasTask:return opening+"request close air support tasking.";
    case QuickRadioAction.CapTask:return opening+"request combat air patrol tasking.";
    case QuickRadioAction.SeadTask:return opening+"request suppression of enemy air defenses tasking.";
    case QuickRadioAction.StrikeTask:return opening+"request strike tasking.";
    case QuickRadioAction.MaritimeTask:return opening+"request maritime strike tasking.";
    case QuickRadioAction.SearchTask:return opening+"request search and destroy tasking.";
    case QuickRadioAction.TargetVector:return opening+"request vector to target.";
    case QuickRadioAction.SupportVector:return opening+"request vector to my assigned assist.";
    case QuickRadioAction.RecoveryVector:return opening+"request nearest airfield.";
    case QuickRadioAction.TargetBrief:return opening+"send the targets.";
    case QuickRadioAction.CancelTask:return opening+"cancel my current task.";
    case QuickRadioAction.RadioCheck:return opening+"radio check.";
    case QuickRadioAction.RadioQuiet:return opening+"radio quiet.";
    case QuickRadioAction.RadioResume:return opening+"resume normal calls.";
    default:return null;
   }
  }
 }
 internal sealed partial class CommsDirector {
  internal QuickRadioState ReadQuickRadio(Snapshot world){
   var result=new QuickRadioState{Board=ReadMapTasks(world),Selected=RadioNetPanel.Selected};
   result.Valid=world!=null&&world.InMission&&world.Mode!=GameMode.Editor&&world.Player.Valid&&!world.Player.Destroyed&&!world.Player.Ejected&&_config.Enabled.Value;
   result.CanCommand=result.Board.CanCommand;result.Notice=result.Board.Notice;
   result.Tower=RadioNetPanel.TowerDisplay;result.TowerAvailable=TowerControlWorld.Available?TowerControlWorld.Current?.Operational==true||RadioNetPanel.TowerStation=="Carrier Control":TowerVoiceStation.Supports(world?.FriendlyAirbases.FirstOrDefault(x=>x.Name==ProductionCast.Current.TowerStation)??default);
   result.Readback=_readbacks.MenuReadback;result.TowerBusy=_output.HasAudioWork(RadioRole.Tower);
   if(result.Valid && result.Selected==RadioNet.Tower && result.TowerAvailable && result.CanCommand &&
      CanReplyToDepartureMode(world,world.Time,world.Time)) result.DepartureChoice=_departureMode;
   return result;
  }
  internal bool RequestQuickRadio(Snapshot world,QuickRadioRequest request,out string message){
   var state=ReadQuickRadio(world);message=null;
   if(!_config.QuickRadioEnabled.Value){message="Digital radio menu is disabled.";return false;}
   if(world==null||world.MissionInstanceId!=request.Mission||world.Player.AircraftInstanceId!=request.Aircraft){message="Your aircraft or mission changed. Reopen the radio menu.";return false;}
   if(!QuickRadioPolicy.Allowed(state,request.Action,out message))return false;
   var mode=QuickRadioPolicy.DepartureMode(request.Action);
   if(mode!=TowerDepartureMode.None){
    // Never apply a selection from an earlier question to a replacement prompt.
    if(request.DepartureChoice!=state.DepartureChoice ||
       !SelectDepartureMode(world,_config.EffectivePlayerCallsign,mode,world.Time,world.Time)){
     message="The takeoff question changed. Select again.";return false;
    }
    _log.LogInfo("Digital radio menu: "+request.Action);
    message="Takeoff choice sent to Tower.";return true;
   }
   string target=null;
   if(request.Action==QuickRadioAction.AcceptAssist||request.Action==QuickRadioAction.DeclineAssist){
    var row=state.Board.Rows.FirstOrDefault(x=>x.Key==request.Target&&QuickRadioPolicy.Assist(x));
    if(row==null||row.Assigned||row.OtherOwner||row.Awaiting){message="That help call is no longer available.";return false;}
    if(request.Action==QuickRadioAction.AcceptAssist)return RequestMapTask(world,new MapTaskRequest{Mission=request.Mission,Aircraft=request.Aircraft,Key=request.Target,Action=MapTaskAction.Accept},out message);
    target=row.Callsign;
   }
   string words=QuickRadioPolicy.Words(request.Action,_config.EffectivePlayerCallsign,_config.AwacsCallsign.Value,state.Selected==RadioNet.Tower?state.Tower:null,target,state.Readback);
   if(string.IsNullOrWhiteSpace(words)){message="No matching radio request is available.";return false;}
   _log.LogInfo("Digital radio menu: "+request.Action+"; "+words);
   HandleVoiceCommand(world,words,world.Time,true,state.Selected,commandSource:"digital-menu");
   message="Request sent on "+RadioNetPolicy.Name(state.Selected)+".";return true;
  }
 }
}
