using RadioChatter.Game;
namespace RadioChatter.Comms {
 internal sealed partial class GroundSupportCoordinator {
  internal string ActiveTaskLabel=>_activeGroup!=null?"ASSIST "+_activeGroup.Callsign:_counterBattery.Active?"COUNTER-BATTERY "+_counterBattery.Phase:_brokenEmergency!=null&&_brokenEmergency.Accepted&&!_brokenEmergency.Closed?"BROKEN ARROW":null;
 }
 internal sealed partial class CommsDirector {
  void RefreshPlayerTaskFeedback(Snapshot s){
   if(s==null||!s.InMission||!s.Player.Valid||s.Player.Destroyed||s.Player.Ejected){PlayerTaskFeedback.Clear();return;}
   if(_playerRecovery.Same(s)){PlayerTaskFeedback.Set("EMERGENCY · "+(_playerRecovery.FieldName??"RECOVERY FIELD UNCONFIRMED"));return;}
   string task=_resupplyTask.Active?"RESUPPLY "+_resupplyTask.Callsign:_groundSupport.ActiveTaskLabel;
   if(task==null&&_naval!=null)foreach(var ship in _naval.Ships)if(ship.Accepted&&!ship.Closed&&!ship.Resolved){task="ASSIST "+ship.Callsign;break;}
   if(task==null&&_missionTask.Active)task=MissionTaskCoordinator.Name(_missionTask.Role)+" · "+_missionTask.Label;
   if(task==null){if(_interpretPending)PlayerTaskFeedback.Set("REQUEST · UNDERSTANDING");else PlayerTaskFeedback.Clear();return;}
   bool briefing=false;for(int i=0;i<_queue.Count;i++)if(_queue[i].Type==RadioEventType.CasBriefing||_queue[i].Type==RadioEventType.SupportHandoff||_queue[i].Type==RadioEventType.CounterBatteryControl)briefing=true;
   PlayerTaskFeedback.Set(task+(_interpretPending?" · REQUEST PROCESSING":briefing?" · BRIEFING QUEUED":" · ASSIGNED"));
  }
 }
}
