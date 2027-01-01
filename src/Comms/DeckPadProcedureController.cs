using System;
using Overwatch.Game;
using Overwatch.Speech;
using Overwatch.Audio;
namespace Overwatch.Comms {
 internal sealed partial class CommsDirector {
  readonly DeckPadProcedureSession _deckPad=new DeckPadProcedureSession();
  static readonly string[] DeckPadActions={"inbound","continue","hold","depart","land","landed","handoff","waveoff"};
  internal static string DeckPadText(bool vertical,string action,string callsign){
   string body;
   switch(action){
    case "inbound":body="Inbound acknowledged. Continue approach.";break;
    case "continue":body=vertical?"Continue approach. Stand by for landing clearance.":"Continue inbound. Stand by for recovery clearance.";break;
    case "hold":body="Hold position. Stand by for departure.";break;
    case "depart":body=vertical?"cleared for vertical departure.":"Deck clear. Cleared for launch.";break;
    case "land":body=vertical?"landing area clear. Cleared for vertical landing.":"Deck clear. Cleared to recover.";break;
    case "landed":body=vertical?"touchdown confirmed.":"Recovery complete. Welcome aboard.";break;
    case "handoff":body="Contact Overwatch on Command.";break;
    case "waveoff":body=vertical?"go around. I say again, go around.":"Wave off. I say again, wave off.";break;
    default:return null;
   }
   return (string.Equals(callsign,"Falcon 1-1",StringComparison.OrdinalIgnoreCase)?"Falcon one-one":callsign)+", "+(vertical?"":"carrier control. ")+body;
  }
  string DeckPadVoice(AirbaseInfo home)=>ProductionCast.Current.TowerVoice(home.Name)??(home.IsCarrier?ProductionCast.Current.TowerVoice("Carrier Control"):null);
  static string DeckPadKey(bool vertical,string action)=>(vertical?"vtol_proc_":"carrier_proc_")+action;
  System.Collections.Generic.Dictionary<string,string> DeckPadSlots(AirbaseInfo home,string callsign,string action){var slots=VoiceSlots(callsign);slots["tower_station"]=home.IsCarrier?"Carrier Control":home.Name;slots["awacs"]=home.IsCarrier?"Carrier Control":"Tower";slots["recorded_delivery"]=action=="waveoff"?"urgent":"composed";return slots;}
  bool TryDeckPadBase(Snapshot snapshot,out AirbaseInfo home){
   home=default;if(!snapshot.Player.Valid||!snapshot.InMission)return false;float best=35000;
   if(TowerDepartureContext.GroundStation(snapshot,out home))return true;
   if(!snapshot.Player.Grounded&&TowerDepartureContext.LocalCarrier(snapshot,out home))return true;
   if(_deckPad.AircraftId==snapshot.Player.AircraftInstanceId&&(_deckPad.Arrival||_deckPad.Stage!="hold"||snapshot.Player.Grounded)&&_deckPad.Stage!=null&&_deckPad.Stage!="landed"&&_deckPad.Stage!="handoff"&&_deckPad.Stage!="waveoff")foreach(var b in snapshot.FriendlyAirbases)if(b.InstanceId==_deckPad.BaseId&&GPos.Distance2D(snapshot.Player.Position,b.Position)<35000){home=b;return true;}
   foreach(var b in snapshot.FriendlyAirbases){float d=GPos.Distance2D(snapshot.Player.Position,b.Position);if(d<best){best=d;home=b;}}
   return home.InstanceId!=0;
  }
  bool UseDeckPadTower(Snapshot snapshot){
   if(!_config.ProceduralTower.Value||!_config.RecordedRadioEnabled.Value||!TryDeckPadBase(snapshot,out var home))return false;
   bool vertical=snapshot.Player.VerticalOperationsSupported;
   if(SelectedDepartureMode(snapshot,home)==TowerDepartureMode.Conventional)return false;
   bool activeVertical=vertical&&_deckPad.Vertical&&_deckPad.AircraftId==snapshot.Player.AircraftInstanceId&&
    _deckPad.BaseId==home.InstanceId&&(_deckPad.Stage=="depart"||_deckPad.Stage=="land");
   if(vertical?!activeVertical&&(home.LandingPads==null||home.LandingPads.Length==0):!home.IsCarrier)return false;
   if(vertical&&!home.IsCarrier){
    bool ongoingRunwayDeparture=!_towerProcedure.Arrival&&_towerProcedure.AircraftId==snapshot.Player.AircraftInstanceId&&
     _towerProcedure.AirbaseId==home.InstanceId&&_towerProcedure.Stage==TowerProcedureStage.DepartureCleared;
    if(snapshot.Player.Grounded&&SelectedDepartureMode(snapshot,home)!=TowerDepartureMode.Vertical&&!DeckPadProcedureSession.UsePadForLandDeparture(snapshot.Player,home)||
       !snapshot.Player.Grounded&&(ongoingRunwayDeparture||!activeVertical&&!DeckPadProcedureSession.UsePadForLandArrival(snapshot.Player,home)))return false;
   }
   string voice=DeckPadVoice(home);if(voice==null)return false;
   foreach(string action in DeckPadActions)if(!RecordedRadioLibrary.Current.HasMatching(voice,DeckPadKey(vertical&&!home.IsCarrier,action),DeckPadSlots(home,_config.EffectivePlayerCallsign,action)))return false;
   return true;
  }
  bool QueueDeckPad(string action,Snapshot snapshot,AirbaseInfo home,string callsign,bool advance=true){
   if(action==null)return false;string voice=DeckPadVoice(home);
   if(voice==null||!RecordedRadioLibrary.Current.TryPick(voice,DeckPadKey(snapshot.Player.VerticalOperationsSupported&&!home.IsCarrier,action),DeckPadSlots(home,callsign,action),out var line))return false;
   string text=line.Text;voice=RecordedRadioLibrary.Current.BindSelected(line);
   RadioEventType type=action=="waveoff"?RadioEventType.TowerGoAround:action=="land"?RadioEventType.TowerFinal:action=="depart"||action=="hold"?RadioEventType.TowerTakeoff:action=="landed"?RadioEventType.TowerLanded:action=="handoff"?RadioEventType.TowerAirborne:RadioEventType.TowerApproach;
   if(action=="waveoff"){CancelTransmissions(RadioEventType.TowerFinal);_finalAnnounced=false;}
   System.Func<bool> valid=null;
   System.Action dropped=null;
   if(action=="depart"||action=="land"){
    int aircraft=_deckPad.AircraftId,field=_deckPad.BaseId,surface=_deckPad.SurfaceIndex;
    System.Func<bool> same=()=>_deckPad.AircraftId==aircraft&&_deckPad.BaseId==field&&
     _deckPad.SurfaceIndex==surface&&_deckPad.Stage==action;
    valid=()=>same()&&_procedureSnapshot!=null&&UseDeckPadTower(_procedureSnapshot)&&
     TryDeckPadBase(_procedureSnapshot,out var current)&&_deckPad.Surface(_procedureSnapshot.Player,current,out bool clear,out _,out _)&&clear;
    dropped=()=>{
     if(!same())return;
     string fallback=action=="land"?"continue":"hold";
     _deckPad.Commit(fallback);
     if(action=="land")_finalAnnounced=false;else _takeoffClearanceAnnounced=false;
     var world=_procedureSnapshot;
     if(world==null||world.Player.AircraftInstanceId!=aircraft||world.Player.Grounded==_deckPad.Arrival||
        !UseDeckPadTower(world)||!TryDeckPadBase(world,out var deck)||deck.InstanceId!=field)return;
     QueueDeckPad(fallback,world,deck,_config.EffectivePlayerCallsign);
     _output.ShowSubtitle(RadioRole.System,"Deck clearance withheld. Await a new clearance.",8);
    };
   }
   if(!QueueText(RadioRole.Tower,type,text,snapshot.Time,action=="waveoff"?100:VoiceResponsePriority,5,0,action=="waveoff",duplicateWindowSeconds:2,bypassStartupHold:true,recordedVoice:VoicePoolPolicy.Prefix+voice,clearanceValid:valid,clearanceDropped:dropped))return false;
   if(advance)_deckPad.Commit(action);BindProcedureStation(home);
   if(action=="depart"){_takeoffClearanceAnnounced=true;_startupGate.NoteTakeoffClearanceQueued(snapshot.Time);}
   if(action=="land"){
    _finalAnnounced=_approachAnnounced=true;
    if(_deckPad.LocalPad&&home.LandingPads!=null)foreach(var pad in home.LandingPads)if(pad.Index==_deckPad.SurfaceIndex){
     int bearing=(int)Math.Round(GPos.Bearing(snapshot.Player.Position,pad.Position));
     string target="Pad "+(pad.Index+1)+" • bearing "+(bearing==0?360:bearing).ToString("000")+" • "+
      GPos.Distance2D(snapshot.Player.Position,pad.Position).ToString("0")+" m";
     _output.ShowSubtitle(RadioRole.System,target,8);
     _log.LogInfo("Local recovery queued: "+home.Name+" "+target);
     break;
    }
   }
   if(action=="depart"&&_deckPad.SpotLift)_log.LogInfo("Carrier spot departure queued: "+home.Name+" aircraft="+snapshot.Player.AircraftName);
   if(action=="landed")_landedAnnounced=true;
   if(action=="handoff"){_departureMode=null;_airborneAnnounced=true;_awaitingAwacsCheckIn=_config.RadioCommandsAvailable&&!_checkedInThisSortie;}
   return true;
  }
  void RespondDeckPad(Snapshot snapshot,string callsign,bool arrival,bool landing){
   if(!TryDeckPadBase(snapshot,out var home)){
    _log.LogInfo("Deck request unavailable: no friendly deck or pad in range.");
    _output.ShowSubtitle(RadioRole.System,"No friendly deck or landing pad in range. No clearance issued.",8);return;
   }
   if(arrival&&!home.IsCarrier&&TowerControlWorld.Available&&(TowerControlWorld.Current==null||TowerControlWorld.Current.Approach||TowerControlWorld.Current.Site.Id!=home.InstanceId)){
    _output.ShowSubtitle(RadioRole.System,"Contact "+TowerAirspacePolicy.ApproachName(TowerControlWorld.Layout.Find(home.Name)?.Parent??home.Name)+" before entering local tower control.",6);return;
   }
   string action=_deckPad.Request(snapshot.Player,home,arrival,landing);
   if(action==null){
    string reason=_deckPad.FailureReason??"Deck surface state is unavailable.";
    _log.LogInfo("Deck request unavailable: "+reason+" aircraft="+snapshot.Player.AircraftInstanceId+" base="+home.InstanceId+" grounded="+snapshot.Player.Grounded+" vertical="+snapshot.Player.VerticalOperationsSupported);
    if(snapshot.Player.Valid&&!snapshot.Player.Destroyed&&!snapshot.Player.Ejected&&snapshot.Player.Grounded!=arrival)
     QueueDeckPad(arrival?"continue":"hold",snapshot,home,callsign,false);
    _output.ShowSubtitle(RadioRole.System,reason+" No clearance issued.",8);return;
   }
   bool queued=QueueDeckPad(action,snapshot,home,callsign);
   _log.LogInfo("Deck request result: action="+action+" queued="+queued+" aircraft="+snapshot.Player.AircraftInstanceId+" base="+home.InstanceId+" surface="+_deckPad.SurfaceIndex);
   if(action=="hold"&&_deckPad.Vertical&&home.LandingPads!=null)
    foreach(var pad in home.LandingPads)if(pad.Index==_deckPad.SurfaceIndex){
     var distance=GPos.Distance2D(snapshot.Player.Position,pad.Position);
     if(distance>pad.RadiusM)
      _output.ShowSubtitle(RadioRole.System,home.IsCarrier&&snapshot.Player.NonTaxiTransport?
       "Hold position. Waiting for a clear deck and confirmed ground contact.":
       "Outside the departure pad ("+distance.ToString("0")+" m away). Move onto the pad and await vertical clearance.",8);
     _log.LogInfo("Pad departure hold: field="+home.Name+" pad="+pad.Index+" distance="+distance.ToString("0")+
      "m radius="+pad.RadiusM.ToString("0")+"m trafficKnown="+pad.TrafficKnown+" occupied="+pad.Occupied+" available="+pad.Available+
      " emptyQueue="+pad.EmptyQueue+" contact="+snapshot.Player.DeckContact+" transport="+snapshot.Player.NonTaxiTransport+
      " liftAreaClear="+pad.DeckLiftAvailable+" heightOffset="+Math.Abs(snapshot.Player.Position.y-pad.Position.y).ToString("0.0"));
     break;
    }
   if(arrival&&_deckPad.Vertical&&action=="continue"){
    string reason=_deckPad.WaitReason;
    string hint=reason=="outside recovery range"||reason=="above recovery height"?
     "Continue within 2 km and 450 m of deck height. Await clearance.":
     reason=="gear up"?"Check landing gear. Await clearance.":
     "Recovery pending ("+reason+"). Await clearance.";
    _output.ShowSubtitle(RadioRole.System,hint,8);
   }
   if(!queued)_output.ShowSubtitle(RadioRole.System,"Deck request received; radio reply could not be queued. No new clearance issued.",8);
  }
  void UpdateDeckPad(Snapshot snapshot){
   if(!UseDeckPadTower(snapshot))return;
   if(!TryDeckPadBase(snapshot,out var home))return;
   if(_deckPad.AircraftId!=snapshot.Player.AircraftInstanceId||_deckPad.BaseId!=home.InstanceId)_deckPad.Reset();
   if(_deckPad.Stage==null){if(snapshot.Player.Grounded&&!RequestDrivenComms()&&_config.TakeoffCalls.Value)RespondDeckPad(snapshot,_config.EffectivePlayerCallsign,false,false);return;}
   string action=_deckPad.Next(snapshot.Player,home);
   if(action==null&&(_deckPad.Stage=="hold"||_deckPad.Stage=="continue"||_deckPad.Stage=="inbound"))
    LogHold(home.Name+" "+_deckPad.Stage+" surface="+_deckPad.SurfaceIndex+" "+_deckPad.WaitReason);
   if(action==null||action!="waveoff"&&(HasQueuedTransmission(RadioRole.Tower)||_output.HasAudioWork(RadioRole.Tower)))return;
   if(_deckPad.Arrival?!_config.LandingCalls.Value:!_config.TakeoffCalls.Value)return;
   QueueDeckPad(action,snapshot,home,_config.EffectivePlayerCallsign);
  }

 }
}
