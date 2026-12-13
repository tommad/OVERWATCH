using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using RadioChatter.Game;
namespace RadioChatter.Comms {
 internal static class NavalResupplyPolicy {
  internal static bool CallerEligible(string callsign)=>NavalRoster.Supports(callsign)&&!NavalRoster.Small(callsign);
  internal static bool NativeRequest(NavalShipFact f,float now)=>f!=null&&!f.Disabled&&!f.Destroyed&&now>=f.At&&now-f.At<=3&&f.Ammunition!=null&&f.Ammunition.Fresh(now)&&f.Ammunition.Requested&&f.Ammunition.LowMask!=0;
  internal static bool Words(string text)=>Regex.IsMatch(SpeechText.Normalize(text),@"\b(resupply|re supply|replenish|replenishment|ammunition delivery|ammo delivery)\b");
  internal static bool Acceptance(string text)=>Words(text)&&VoiceIntentParser.IsGroundSupportAcceptance(text);
 }
 internal sealed class NavalResupplyTask {
  internal bool Active,PositionKnown;internal uint Ship;internal string Callsign;internal GPos Position;
  int _mission,_aircraft,_loadout,_supplySerial;float _recoveredAt=float.NaN,_started;
  NavalAmmoMemory _stock=new NavalAmmoMemory();
  internal void Clear(){Active=PositionKnown=false;Ship=0;Callsign=null;_recoveredAt=float.NaN;NavalResupplyVisual.Clear();}
  internal void Begin(Snapshot s,NavalSession ship,NavalShipFact fact){
   Clear();_stock=new NavalAmmoMemory();Active=true;Ship=ship.Id;Callsign=ship.Callsign;Position=fact.Position;PositionKnown=MapTaskBoardPolicy.Finite(Position);_mission=s.MissionInstanceId;_aircraft=s.Player.AircraftInstanceId;
   _loadout=fact.Ammunition?.Loadout??0;
   _supplySerial=fact.SupplySerial;_started=s.Time;
   if(fact.Ammunition!=null){_stock.Observe(fact.Ammunition);_stock.Report("resupply_request",fact.Ammunition);}
  }
  internal string Tick(Snapshot s,NavalEvidence evidence){
   if(!Active)return null;
   if(s==null||!s.InMission||s.Time<_started||s.MissionInstanceId!=_mission||s.Player.AircraftInstanceId!=_aircraft||!s.Player.Valid||s.Player.Destroyed||s.Player.Ejected){Clear();return "Naval resupply task released.";}
   if(evidence.Dead.Contains(Ship)){Clear();return "Naval resupply task closed: requesting ship lost.";}
   PositionKnown=false;if(!evidence.Ships.TryGetValue(Ship,out var fact)||!evidence.Alive(Ship,s.Time))return null;
   Position=fact.Position;PositionKnown=MapTaskBoardPolicy.Finite(Position);var ammo=fact.Ammunition;
   // Native delivery receipts identify the actual receiving ship. A dropped crate,
   // another ship's pickup, or a delivery before this assignment cannot complete it.
   if(fact.SupplySerial>_supplySerial&&fact.SupplyAt>=_started&&fact.SupplyAt<=s.Time&&fact.SupplyQuantity>0){Clear();return "Naval resupply complete: supply delivery to the assigned ship confirmed.";}
   if(ammo==null||!ammo.Fresh(s.Time))return null;
   if(_loadout==0){_loadout=ammo.Loadout;_stock.Observe(ammo);_stock.Report("resupply_request",ammo);return null;}
   if(ammo.Loadout!=_loadout){Clear();return "Naval resupply task closed: weapon inventory changed. Delivery unconfirmed.";}
   if(!_stock.Recovered(ammo)){_recoveredAt=float.NaN;return null;}
   if(float.IsNaN(_recoveredAt))_recoveredAt=s.Time;
   if(s.Time-_recoveredAt<2)return null;
   Clear();return "Naval resupply complete: ammunition replenishment confirmed.";
  }
 }
 internal sealed partial class CommsDirector {
  readonly NavalResupplyTask _resupplyTask=new NavalResupplyTask();
  bool OpenResupply(NavalSession ship,Snapshot s,out NavalShipFact fact){
   NavalEvidence.Current.Ships.TryGetValue(ship.Id,out fact);
   return NavalResupplyPolicy.CallerEligible(ship.Callsign)&&fact!=null&&NavalEvidence.Current.Alive(ship.Id,s.Time)&&(NavalResupplyPolicy.NativeRequest(fact,s.Time)||MultiplayerRadio.ResupplyRequested(ship.Id));
  }
  void AppendResupplyTasks(Snapshot s,List<MapTaskRow> rows){
   if(_naval==null)return;
   foreach(var ship in _naval.Ships){
    bool own=_resupplyTask.Active&&_resupplyTask.Ship==ship.Id;
    if(!OpenResupply(ship,s,out var fact)&&!own)continue;
    if(fact==null||!NavalEvidence.Current.Alive(ship.Id,s.Time))continue;
    rows.Add(new MapTaskRow{Key=MapTaskBoardPolicy.Key(MapTaskKind.NavalResupply,ship.Id),Kind=MapTaskKind.NavalResupply,TargetId=ship.Id,Callsign=ship.Callsign,
     Title="NAVAL RESUPPLY / "+ship.Callsign,Description="Ammunition requested. Bring a compatible supply load to this ship. Task closes after replenishment is confirmed.",
     Position=fact.Position,HasPosition=true,Assigned=own});
   }
  }
  bool AcceptResupply(Snapshot s,uint id,out string message){
   message="That resupply request is no longer current.";NavalSession ship=null;
   if(_naval!=null)foreach(var candidate in _naval.Ships)if(candidate.Id==id){ship=candidate;break;}
   if(ship==null)return false;
   if(_resupplyTask.Active&&_resupplyTask.Ship==id){QueueResupplyReply(ship,s,true);message="You already have this resupply task.";return true;}
   if(!OpenResupply(ship,s,out var fact))return false;
   _groundSupport.ReleaseForTaskSwitch(s.Time);_naval.ReleaseForSwitch();ResetMissionRoleToGeneral("naval resupply accepted",s.Time,true);
   _resupplyTask.Begin(s,ship,fact);QueueResupplyReply(ship,s);MultiplayerRadio.RefreshMapTaskLease();
   NavalResupplyVisual.Set(_resupplyTask.PositionKnown,_resupplyTask.Position,_resupplyTask.Callsign);RefreshPlayerTaskFeedback(s);
   _log.LogInfo("Naval resupply accepted: player="+_config.EffectivePlayerCallsign+" ship="+ship.Callsign+" id="+ship.Id+"; map and HUD navigation active.");
   message="Naval resupply accepted. Requesting ship marked in blue. Ammunition restoration will confirm completion.";
   _output.ShowSubtitle(RadioRole.System,message,7);return true;
  }
  void QueueResupplyReply(NavalSession ship,Snapshot s,bool reminder=false){
   _experienceSnapshot=s;
   bool queued=QueueExperienceParts(new[]{reminder?"dialogue/resupply-reminder":"dialogue/resupply-assigned"},s,70,()=>_resupplyTask.Active&&_resupplyTask.Ship==ship.Id);
   _log.LogInfo("Player resupply acknowledgement: "+ship.Callsign+"; queued="+queued+"; addressed to "+_config.EffectivePlayerCallsign+" on Command.");
  }
  void UpdateNavalResupply(Snapshot s){
   uint previousShip=_resupplyTask.Ship;string previousName=_resupplyTask.Callsign;
   string notice=_resupplyTask.Tick(s,NavalEvidence.Current);
   if(notice!=null){
    _output.ShowSubtitle(RadioRole.System,(previousName==null?"":previousName+": ")+notice,7);_log.LogInfo((previousName==null?"":previousName+" ["+previousShip+"]: ")+notice);MultiplayerRadio.RefreshMapTaskLease();
    if(notice.StartsWith("Naval resupply complete",StringComparison.Ordinal)){_experienceSnapshot=s;QueueExperienceParts(new[]{"dialogue/resupply-complete"},s,75,()=>!_resupplyTask.Active||_resupplyTask.Ship==previousShip);}
   }
   if(_resupplyTask.Active&&!NavalAssistVisuals.Labels.Exists(x=>x.Id==_resupplyTask.Ship))NavalAssistVisuals.Labels.Add(new FriendlySupportLabel{Id=_resupplyTask.Ship,Callsign=_resupplyTask.Callsign,Position=_resupplyTask.Position});
   NavalResupplyVisual.Set(_resupplyTask.Active&&_resupplyTask.PositionKnown,_resupplyTask.Position,_resupplyTask.Callsign);
  }
  bool HandleNavalResupply(Snapshot s,string text,VoiceIntent intent){
   if(intent.Station==VoiceStation.Tower)return false;
   if(_resupplyTask.Active&&TaskCancelPolicy.Matches(text)){CancelPlayerAssignment(s.Time,_config.EffectivePlayerCallsign);return true;}
   if(_resupplyTask.Active&&Regex.IsMatch(SpeechText.Normalize(text),@"\b(send targets|brief|vector|task status)\b")){
    if(_naval!=null)foreach(var ship in _naval.Ships)if(ship.Id==_resupplyTask.Ship){QueueResupplyReply(ship,s,true);_output.ShowSubtitle(RadioRole.System,"Naval resupply: "+ship.Callsign+". Use TASK > LOCATE for the current ship position.",6);break;}return true;
   }
   if(!NavalResupplyPolicy.Acceptance(text)||!VoiceIntentParser.ContainsSpokenCallsign(text,_config.EffectivePlayerCallsign))return false;
   if(_naval!=null)foreach(var ship in _naval.Ships)if(VoiceIntentParser.ContainsSpokenCallsign(text,ship.Callsign)){
    if(!AcceptResupply(s,ship.Id,out var message)){_experienceSnapshot=s;QueueExperienceParts(new[]{"dialogue/resupply-unavailable"},s,70);_output.ShowSubtitle(RadioRole.System,message,6);}return true;
   }
   _experienceSnapshot=s;QueueExperienceParts(new[]{"dialogue/resupply-name-ship"},s,65);_output.ShowSubtitle(RadioRole.System,"Name the ship requesting resupply.",5);return true;
  }
 }
 internal static partial class MultiplayerRadio {
  internal static bool ResupplyRequested(uint id)=>Active&&!Host&&Offers.TryGetValue(id,out var offer)&&offer.State==0&&offer.Threat=="naval-resupply";
 }
}
