using System;
using System.Collections.Generic;
using Overwatch.Game;
using Overwatch.Speech;
namespace Overwatch.Comms {
 internal sealed partial class CommsDirector {
  readonly TowerProcedureSession _towerProcedure=new TowerProcedureSession();
  Snapshot _procedureSnapshot;
  string _procedureStationSetting;
  readonly HashSet<string> _procedureStations=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  int _towerQueuePosition,_towerQueueAhead;float _towerQueueAnnounced=-999;
  int _towerQueueActualPosition,_towerQueueActualAhead;
  bool _towerQueueActualOnRunway;
  sealed class TowerClearancePermit {internal int Aircraft,Base,Index;internal string Runway;internal bool LineUp,Takeoff,Land;}
  volatile TowerClearancePermit _towerPermit;
  string _lastHoldLog;
  float _nextHoldLog;
  void LogHold(string reason){
   float now=UnityEngine.Time.unscaledTime;
   if(now<_nextHoldLog&&reason==_lastHoldLog)return;
   _lastHoldLog=reason;_nextHoldLog=now+30;
   _log.LogInfo("ATC waiting for clearance: "+reason);
  }
  AirbaseInfo ApplyTowerTraffic(Snapshot snapshot,AirbaseInfo home){
   if(!_towerProcedure.HasTrafficRequest(snapshot.Player)){
    // On touchdown the host retires its ticket. Keep the local occupancy
    // observation so the vacate and runway-clear calls can still progress.
    if(_towerPermit!=null||_towerQueueActualPosition>0)MultiplayerRadio.ReleaseTowerTraffic();
    _towerPermit=null;_towerQueueActualPosition=_towerQueueActualAhead=0;_towerQueueActualOnRunway=false;
    return home;
   }
   if(_towerProcedure.Refresh(snapshot.Player,home)){
    _towerPermit=null;_towerQueuePosition=_towerQueueAhead=0;_towerQueueAnnounced=-999;
   }
   if(!_towerProcedure.TryRunway(home,out var runway)){if(_towerPermit!=null)MultiplayerRadio.ReleaseTowerTraffic();_towerPermit=null;_towerQueueActualPosition=_towerQueueActualAhead=0;_towerQueueActualOnRunway=false;return home;}
   TowerTrafficAdvice advice=null;
   try{
    if(GameManager.GetLocalAircraft(out Aircraft aircraft)&&aircraft!=null&&aircraft.GetInstanceID()==snapshot.Player.AircraftInstanceId)
     advice=MultiplayerRadio.QueryTowerTraffic(new TowerTrafficRequest{Aircraft=GameAdapter.PersistentId(aircraft),Field=home.Name,Runway=runway.Index,Reversed=runway.OperatingReversed,Arrival=_towerProcedure.Arrival});
   }catch(Exception error){_log.LogDebug("Tower authority unavailable: "+error.GetType().Name);}
   var copy=(RunwayInfo[])home.Runways.Clone();
   for(int i=0;i<copy.Length;i++)if(copy[i].Index==runway.Index&&copy[i].Name==runway.Name){
    var r=copy[i];r.QueueRequired=true;r.QueueKnown=advice!=null&&advice.Fresh(UnityEngine.Time.unscaledTime);
    r.QueuePosition=r.QueueKnown?advice.Position:0;r.QueueAheadSlot=r.QueueKnown?advice.AheadSlot:0;
    r.QueueLineUp=r.QueueKnown&&advice.LineUp;r.QueueTakeoff=r.QueueKnown&&advice.Takeoff;r.QueueLand=r.QueueKnown&&advice.Land;
    r.TrafficKnown=r.QueueKnown;r.TrafficConflict=r.QueueKnown&&(advice.Conflict||_towerProcedure.Arrival&&advice.Position>1&&r.PlayerOnFinal);
    r.TrafficBlocker=r.QueueKnown?advice.Blocker:null;
    copy[i]=r;
    _towerQueueActualPosition=r.QueuePosition;_towerQueueActualAhead=r.QueueAheadSlot;_towerQueueActualOnRunway=r.PlayerOnRunway;
    _towerPermit=new TowerClearancePermit{Aircraft=snapshot.Player.AircraftInstanceId,Base=home.InstanceId,Index=r.Index,Runway=r.Name,LineUp=TowerProcedureSession.CanLineUp(snapshot.Player,r),Takeoff=TowerProcedureSession.CanDepart(snapshot.Player,r),Land=TowerProcedureSession.CanLand(snapshot.Player,r)};
   }
   home.Runways=copy;return home;
  }
  bool QueueTowerPosition(Snapshot snapshot,AirbaseInfo home,string callsign,bool force=false){
   if(!_towerProcedure.TryRunway(home,out var runway)||!TowerDepartureOccupancyPolicy.AnnounceQueue(_towerProcedure.Arrival,runway.PlayerOnRunway)||!runway.QueueKnown||runway.QueuePosition<1||runway.QueuePosition==1&&_towerQueuePosition<=1)return false;
   if(!force&&(runway.QueuePosition==_towerQueuePosition&&runway.QueueAheadSlot==_towerQueueAhead||snapshot.Time-_towerQueueAnnounced<15))return false;
   string voice=Overwatch.Audio.ProductionCast.Current.TowerVoice(home.Name);if(voice==null)return false;
   string key="tower_queue_"+(_towerProcedure.Arrival?"arrival_":"departure_")+Math.Min(20,runway.QueuePosition)+"_"+(runway.QueueAheadSlot>0?"ahead_"+runway.QueueAheadSlot:"generic");
   if(runway.QueuePosition>20)key="tower_queue_"+(_towerProcedure.Arrival?"arrival":"departure")+"_overflow";
   var slots=VoiceSlots(callsign);slots["tower_station"]=home.Name;
   if(!RecordedRadioLibrary.Current.TryPick(voice,key,slots,out var line))return false;
   GroundSpeechPlayback.Plan(0,line.Text,new GroundSpeechReceipt{SpeakerStation=home.Name,SilentOnDestroyed=true,Valid=()=>_towerProcedure.AircraftId==snapshot.Player.AircraftInstanceId&&_towerProcedure.AirbaseId==home.InstanceId&&TowerDepartureOccupancyPolicy.AnnounceQueue(_towerProcedure.Arrival,_towerQueueActualOnRunway)&&_towerQueueActualPosition==runway.QueuePosition&&_towerQueueActualAhead==runway.QueueAheadSlot});
   if(!QueueText(RadioRole.Tower,_towerProcedure.Arrival?RadioEventType.TowerApproach:RadioEventType.TowerTakeoff,line.Text,snapshot.Time,VoiceResponsePriority,6,0,false,duplicateWindowSeconds:2,bypassStartupHold:true,recordedVoice:Overwatch.Audio.VoicePoolPolicy.Prefix+RecordedRadioLibrary.Current.BindSelected(line)))return false;
   _towerQueuePosition=runway.QueuePosition;_towerQueueAhead=runway.QueueAheadSlot;_towerQueueAnnounced=snapshot.Time;
   _log.LogInfo("Tower traffic: "+home.Name+"; physical runway="+runway.Index+"; number="+runway.QueuePosition+"; ahead="+(PlayerCallsignRoster.NameFor(runway.QueueAheadSlot)??"native traffic")+"; host authority="+!MultiplayerRadio.ClientSynchronized);
   return true;
  }
  bool ProcedureStationAllowed(AirbaseInfo home){
   string setting=_config.ProceduralTowerStations.Value??"";
   if(setting!=_procedureStationSetting){_procedureStations.Clear();foreach(var station in setting.Split(';'))if(!string.IsNullOrWhiteSpace(station))_procedureStations.Add(station.Trim());_procedureStationSetting=setting;}
   bool listed=_procedureStations.Contains("*")||(!string.IsNullOrEmpty(home.Name)&&_procedureStations.Contains(home.Name));
   if(!listed)return false;
   // Preserve the established South Boscali pilot; new fields require the complete assigned voice bank.
   if(string.Equals(home.Name,"South Boscali General Aviation",StringComparison.OrdinalIgnoreCase))return true;
   return _config.RecordedRadioEnabled.Value&&TowerProcedureCoverage.Ready(home,_config.EffectivePlayerCallsign);
  }
  void UpdateTowerVoiceStation(Snapshot snapshot){
   if(TowerDepartureContext.LocalCarrier(snapshot,out _)){Overwatch.Audio.ProductionCast.Current.TowerStation="Carrier Control";return;}
   if(TowerControlWorld.Available){Overwatch.Audio.ProductionCast.Current.TowerStation=TowerControlWorld.Current?.Site.Name;return;}
   if(TowerDepartureContext.GroundStation(snapshot,out var ground)){Overwatch.Audio.ProductionCast.Current.TowerStation=ground.Name;return;}
   var stage=_towerProcedure.Stage;bool active=stage!=TowerProcedureStage.None&&stage!=TowerProcedureStage.Vacated&&stage!=TowerProcedureStage.Airborne&&stage!=TowerProcedureStage.GoAround;
   Overwatch.Audio.ProductionCast.Current.TowerStation=TowerVoiceStation.Select(snapshot,active?_towerProcedure.AirbaseId:0);
  }
  bool UseProceduralTower(Snapshot snapshot){
   if(UseDeckPadTower(snapshot))return true;
   if(!_config.ProceduralTower.Value)return false;
   if(!snapshot.Player.RunwayProceduresSupported&&(!TryDeckPadBase(snapshot,out var modeField)||
      SelectedDepartureMode(snapshot,modeField)!=TowerDepartureMode.Conventional))return false;
   if(TowerDepartureContext.GroundStation(snapshot,out var ground))return !ground.IsCarrier&&ProcedureStationAllowed(ground);
   if(_towerProcedure.AircraftId==snapshot.Player.AircraftInstanceId&&_towerProcedure.Stage!=TowerProcedureStage.None&&_towerProcedure.Stage!=TowerProcedureStage.Vacated&&_towerProcedure.Stage!=TowerProcedureStage.Airborne&&_towerProcedure.Stage!=TowerProcedureStage.GoAround)
    foreach(var b in snapshot.FriendlyAirbases)if(b.InstanceId==_towerProcedure.AirbaseId&&GPos.Distance2D(snapshot.Player.Position,b.Position)<35000)return !b.IsCarrier&&ProcedureStationAllowed(b);
   AirbaseInfo nearest=default;float best=float.PositiveInfinity;
   foreach(var b in snapshot.FriendlyAirbases){float d=GPos.Distance2D(snapshot.Player.Position,b.Position);if(d<best){best=d;nearest=b;}}
   return nearest.InstanceId!=0&&!nearest.IsCarrier&&ProcedureStationAllowed(nearest);
  }
  bool TryProcedureBase(Snapshot snapshot,bool arrival,out AirbaseInfo home){
   home=default;float distance=float.PositiveInfinity;
   if(!arrival&&TowerDepartureContext.GroundStation(snapshot,out home))return !home.IsCarrier&&ProcedureStationAllowed(home);
   if(arrival&&_approachContact&&ApproachDestination(snapshot,out home))return !home.IsCarrier;
   if(_towerProcedure.AircraftId==snapshot.Player.AircraftInstanceId&&_towerProcedure.Arrival==arrival&&_towerProcedure.Stage!=TowerProcedureStage.Vacated&&_towerProcedure.Stage!=TowerProcedureStage.Airborne&&_towerProcedure.Stage!=TowerProcedureStage.GoAround)
    foreach(var b in snapshot.FriendlyAirbases)if(b.InstanceId==_towerProcedure.AirbaseId&&GPos.Distance2D(snapshot.Player.Position,b.Position)<35000){home=b;return !b.IsCarrier;}
   foreach(var b in snapshot.FriendlyAirbases){if(b.IsCarrier||!ProcedureStationAllowed(b))continue;float d=GPos.Distance2D(snapshot.Player.Position,b.Position);if(d<distance){distance=d;home=b;}}
   return home.InstanceId!=0&&distance<35000;
  }
  void BindProcedureStation(AirbaseInfo home){_homeAirbaseInstanceId=home.InstanceId;_homeAirbaseIsCarrier=home.IsCarrier;Overwatch.Audio.ProductionCast.Current.TowerStation=home.Name;}
  bool QueueProcedure(TowerProcedureAction action,Snapshot snapshot,AirbaseInfo home,string callsign){
   if(action==TowerProcedureAction.None)return false;
   string key;RadioEventType type;
   switch(action){
    case TowerProcedureAction.Inbound:key="tower_proc_inbound";type=RadioEventType.TowerApproach;break;
    case TowerProcedureAction.ContinueApproach:key="tower_proc_continue";type=RadioEventType.TowerApproach;break;
    case TowerProcedureAction.LandClear:key="tower_proc_land";type=RadioEventType.TowerFinal;break;
    case TowerProcedureAction.Vacate:key="tower_proc_vacate";type=RadioEventType.TowerLanded;break;
    case TowerProcedureAction.Vacated:key="tower_proc_vacated";type=RadioEventType.TowerLanded;break;
    case TowerProcedureAction.DepartureClear:key="tower_proc_takeoff";type=RadioEventType.TowerTakeoff;break;
    case TowerProcedureAction.LineUp:key="tower_queue_lineup";type=RadioEventType.TowerTakeoff;break;
    case TowerProcedureAction.HoldShort:key=_towerProcedure.TryRunway(home,out var holdRunway)&&holdRunway.PlayerOnRunway?"tower_proc_hold_position":"tower_proc_hold";type=RadioEventType.TowerTakeoff;break;
    case TowerProcedureAction.Airborne:key="tower_proc_handoff";type=RadioEventType.TowerAirborne;break;
    default:key="tower_proc_goaround";type=RadioEventType.TowerGoAround;break;
   }
   var slots=VoiceSlots(callsign);slots["tower"]=TowerRadioNames.Spoken(home.Name);
   string runway=_towerProcedure.RunwayName;
   slots["runway_designator"]=RadioText.SpeakRunway(runway);
   slots["runway"]=" "+RadioText.RunwayReference(runway);
   if((action==TowerProcedureAction.LandClear||action==TowerProcedureAction.DepartureClear||action==TowerProcedureAction.HoldShort)&&string.IsNullOrWhiteSpace(slots["runway_designator"]))return false;
   if(action==TowerProcedureAction.GoAround){CancelTransmissions(RadioEventType.TowerFinal);_finalAnnounced=false;}
   BindProcedureStation(home);
   string text=_phrases.Render(key,slots);string voice=PrepareRecorded(RadioRole.Tower,type,key,slots,0,ref text);
   if(action==TowerProcedureAction.LineUp&&voice==null)return false;
   Func<bool> valid=null;Action dropped=null;
   if(action==TowerProcedureAction.LineUp||action==TowerProcedureAction.DepartureClear||action==TowerProcedureAction.LandClear){
    int aircraft=snapshot.Player.AircraftInstanceId,field=home.InstanceId;string assigned=runway;
    int index=_towerProcedure.RunwayIndex;
    var expected=action==TowerProcedureAction.LineUp?TowerProcedureStage.LineUp:
     action==TowerProcedureAction.DepartureClear?TowerProcedureStage.DepartureCleared:TowerProcedureStage.LandingCleared;
    Func<bool> same=()=>_towerProcedure.AircraftId==aircraft&&_towerProcedure.AirbaseId==field&&
     _towerProcedure.RunwayIndex==index&&_towerProcedure.RunwayName==assigned&&_towerProcedure.Stage==expected;
    Func<bool> permit=()=>{
     var current=_towerPermit;
     return current!=null&&current.Aircraft==aircraft&&current.Base==field&&current.Index==index&&current.Runway==assigned&&
      (action==TowerProcedureAction.LineUp?current.LineUp:action==TowerProcedureAction.DepartureClear?current.Takeoff:current.Land);
    };
    GroundSpeechPlayback.Plan(0,text,new GroundSpeechReceipt{SpeakerStation=home.Name,SilentOnDestroyed=true,Valid=permit});
    valid=()=>{
     var world=_procedureSnapshot;
     if(!same()||world==null||!UseProceduralTower(world)||UseDeckPadTower(world)||ApproachOwnsArrival(world))return false;
     foreach(var b in world.FriendlyAirbases)if(b.InstanceId==field){
      ApplyTowerTraffic(world,b);
      return same()&&permit();
     }
     return false;
    };
    dropped=()=>{
     if(!same())return;
     _towerProcedure.Commit(type==RadioEventType.TowerFinal?TowerProcedureAction.ContinueApproach:TowerProcedureAction.HoldShort);
     if(type==RadioEventType.TowerFinal)_finalAnnounced=false;else _takeoffClearanceAnnounced=false;
     _log.LogInfo("Tower clearance expired or traffic changed: "+assigned);
    };
   }
   bool queued=QueueText(RadioRole.Tower,type,text,snapshot.Time,action==TowerProcedureAction.GoAround?100:VoiceResponsePriority,5,0,action==TowerProcedureAction.GoAround,duplicateWindowSeconds:2,bypassStartupHold:true,recordedVoice:voice,clearanceValid:valid,clearanceDropped:dropped);
   if(!queued)return false;
   _towerProcedure.Commit(action,snapshot.Time);
   if((action==TowerProcedureAction.ContinueApproach||action==TowerProcedureAction.Inbound)&&
      _towerProcedure.TryRunway(home,out var pending)&&!TowerProcedureSession.CanLand(snapshot.Player,pending)){
    _output.ShowSubtitle(RadioRole.System,home.Name+" / "+pending.Name+" — "+TowerProcedureSession.LandingHold(snapshot.Player,pending),7);
   }
   if(action==TowerProcedureAction.LandClear){_finalAnnounced=_approachAnnounced=true;_towerReplyContext.Clear();}
   if(action==TowerProcedureAction.DepartureClear){_takeoffClearanceAnnounced=true;_startupGate.NoteTakeoffClearanceQueued(snapshot.Time);}
   if(action==TowerProcedureAction.Airborne){_departureMode=null;_airborneAnnounced=true;_awaitingAwacsCheckIn=_config.RadioCommandsAvailable&&!_checkedInThisSortie;MultiplayerRadio.ReleaseTowerTraffic();}
   if(action==TowerProcedureAction.Vacated||action==TowerProcedureAction.GoAround){
    MultiplayerRadio.ReleaseTowerTraffic();
    if(_approachContact)LeaveApproachArrival();
   }
   if(action==TowerProcedureAction.Vacate||action==TowerProcedureAction.Vacated)_landedAnnounced=true;
   _log.LogInfo("Procedural Tower: "+home.Name+" / "+runway+" / "+_towerProcedure.Stage);
   return true;
  }
  void RespondProcedure(Snapshot snapshot,string callsign,bool arrival,bool landingRequest=false){
   if(UseDeckPadTower(snapshot)){RespondDeckPad(snapshot,callsign,arrival,landingRequest);return;}
   if(snapshot.Player.Grounded==arrival||!TryProcedureBase(snapshot,arrival,out var home)||!_towerProcedure.Begin(snapshot.Player,home,arrival)){
    QueueVoiceResponse(RadioRole.Tower,RadioEventType.VoiceCommandResponse,"tower_unable",VoiceSlots(callsign),snapshot.Time);return;
   }
   if(arrival&&TowerControlWorld.Available&&(TowerControlWorld.Current==null||TowerControlWorld.Current.Approach||TowerControlWorld.Current.Site.Id!=home.InstanceId)){
    _towerPermit=null;_output.ShowSubtitle(RadioRole.System,"Contact "+TowerAirspacePolicy.ApproachName(TowerControlWorld.Layout.Find(home.Name)?.Parent??home.Name)+" for this arrival. No landing clearance issued.",6);return;
   }
   // Explicit requests may reopen a revoked procedure, but they must
   // reacquire a fresh host ticket before evaluating any clearance.
   _towerProcedure.ReadbackRevoked=false;
   home=ApplyTowerTraffic(snapshot,home);
   var action=!arrival?_towerProcedure.RequestDeparture(snapshot.Player,home):landingRequest?_towerProcedure.RequestLanding(snapshot.Player,home):TowerProcedureAction.Inbound;
   // A repeat approach request must not revoke an already granted clearance.
   if(arrival&&!landingRequest&&_towerProcedure.Stage==TowerProcedureStage.LandingCleared)action=_towerProcedure.RequestLanding(snapshot.Player,home);
   if(action==TowerProcedureAction.HoldShort&&QueueTowerPosition(snapshot,home,callsign,true))return;
   QueueProcedure(action,snapshot,home,callsign);
  }
  void UpdateProcedure(Snapshot snapshot){
   _procedureSnapshot=snapshot;
   _deckPad.RetireGroundHold(snapshot.Player);
   if(!snapshot.Player.Grounded&&_departureMode!=null&&
      _towerProcedure.Stage!=TowerProcedureStage.DepartureCleared&&_deckPad.Stage!="depart")_departureMode=null;
   if(ApproachOwnsArrival(snapshot)){_towerPermit=null;return;}
   if(snapshot.Player.Grounded&&_departureMode!=null&&_departureMode.Mode==TowerDepartureMode.None&&
      TryDepartureModeField(snapshot,out var pendingField)&&_departureMode.Matches(snapshot,pendingField)){
    _towerPermit=null;return;
   }
   if(UseDeckPadTower(snapshot)){_towerPermit=null;UpdateDeckPad(snapshot);return;}
   if(!UseProceduralTower(snapshot)){_towerPermit=null;return;}
   if(_towerProcedure.Stage==TowerProcedureStage.None&&snapshot.Player.Grounded&&!RequestDrivenComms()&&_config.TakeoffCalls.Value){
    if(TryProcedureBase(snapshot,false,out var departure)&&departure.Runways!=null)foreach(var r in departure.Runways)if(r.NativeAssigned&&r.NativeDepartureReady){_towerProcedure.Begin(snapshot.Player,departure,false);break;}
   }
   if(_towerProcedure.Stage==TowerProcedureStage.None){_towerPermit=null;return;}
   AirbaseInfo home=default;foreach(var b in snapshot.FriendlyAirbases)if(b.InstanceId==_towerProcedure.AirbaseId){home=b;break;}
   if(home.InstanceId==0||GPos.Distance2D(snapshot.Player.Position,home.Position)>35000){_towerPermit=null;_towerProcedure.Reset();MultiplayerRadio.ReleaseTowerTraffic();return;}
   if(_towerProcedure.Arrival&&!snapshot.Player.Grounded&&TowerControlWorld.Available&&(TowerControlWorld.Current==null||TowerControlWorld.Current.Approach||TowerControlWorld.Current.Site.Id!=home.InstanceId)){_towerPermit=null;return;}
   home=ApplyTowerTraffic(snapshot,home);
   var action=_towerProcedure.Next(snapshot.Player,home);
   if(action==TowerProcedureAction.None){
    if(_towerProcedure.HasTrafficRequest(snapshot.Player)&&
       (_towerProcedure.Stage==TowerProcedureStage.DepartureHold||_towerProcedure.Stage==TowerProcedureStage.LineUp||
        _towerProcedure.Stage==TowerProcedureStage.Inbound||_towerProcedure.Stage==TowerProcedureStage.FinalPending)){
     if(!_towerProcedure.TryRunway(home,out var check))LogHold(home.Name+" surface unavailable");
     else LogHold(home.Name+" "+check.Name+" "+_towerProcedure.Stage+
      " queueKnown="+check.QueueKnown+" position="+check.QueuePosition+" conflict="+check.TrafficConflict+
      " lineup="+check.QueueLineUp+" takeoff="+check.QueueTakeoff+" land="+check.QueueLand+
      " onRunway="+check.PlayerOnRunway+" final="+check.PlayerOnFinal+" gear="+snapshot.Player.GearDown+
      " nativeReady="+check.NativeDepartureReady+" nativeLanding="+check.NativeLandingClearance+
      " assigned="+check.NativeAssigned+" registered="+check.NativeArrivalRegistered+" aligned="+check.CenterlineFinal+
      " blocker="+(check.TrafficBlocker??(check.TrafficConflict?"traffic":"none")));
    }
    if(HasQueuedTransmission(RadioRole.Tower)||_output.HasAudioWork(RadioRole.Tower))return;
    string callsign=_config.EffectivePlayerCallsign;
    if(_towerProcedure.HasTrafficRequest(snapshot.Player)&&!QueueTowerPosition(snapshot,home,callsign)&&_config.TakeoffCalls.Value&&
       _towerProcedure.TryRunway(home,out _)&&_towerProcedure.DepartureHoldUpdateDue(snapshot.Player,snapshot.Time,_towerQueueAnnounced))
     QueueProcedure(TowerProcedureAction.HoldShort,snapshot,home,callsign);
    return;
   }
   if(action!=TowerProcedureAction.GoAround&&(HasQueuedTransmission(RadioRole.Tower)||_output.HasAudioWork(RadioRole.Tower)))return;
   if((_towerProcedure.Arrival&&!_config.LandingCalls.Value)||(!_towerProcedure.Arrival&&!_config.TakeoffCalls.Value))return;
   QueueProcedure(action,snapshot,home,_config.EffectivePlayerCallsign);
  }
  void RespondProcedureReport(Snapshot snapshot,string callsign,VoiceIntentKind kind){
   if(kind==VoiceIntentKind.ReportGoAround)_arrivalVisualUntil=float.NegativeInfinity;
   if(UseDeckPadTower(snapshot)&&!snapshot.Player.Grounded&&TryDeckPadBase(snapshot,out var deckHome)){
    if(kind==VoiceIntentKind.ReportGoAround){QueueDeckPad("waveoff",snapshot,deckHome,callsign);return;}
    if(kind==VoiceIntentKind.ReportFieldInSight){RespondDeckPad(snapshot,callsign,true,true);return;}
   }
   if(!UseProceduralTower(snapshot)||!TryProcedureBase(snapshot,true,out var home)||_towerProcedure.AirbaseId!=home.InstanceId||!_towerProcedure.TryRunway(home,out var runway)){
    QueueVoiceResponse(RadioRole.Tower,RadioEventType.VoiceCommandResponse,"tower_unable",VoiceSlots(callsign),snapshot.Time);return;
   }
   if(kind==VoiceIntentKind.ReportRunwayVacated){
    if(snapshot.Player.Grounded&&runway.TrafficKnown&&!runway.PlayerOnRunway)QueueProcedure(TowerProcedureAction.Vacated,snapshot,home,callsign);
    else QueueVoiceResponse(RadioRole.Tower,RadioEventType.VoiceCommandResponse,"say_again_tower",VoiceSlots(callsign),snapshot.Time);
   }else if(kind==VoiceIntentKind.ReportGoAround&&!snapshot.Player.Grounded)QueueProcedure(TowerProcedureAction.GoAround,snapshot,home,callsign);
   else if(kind==VoiceIntentKind.ReportFieldInSight&&!snapshot.Player.Grounded&&_towerProcedure.Arrival&&!_towerProcedure.ReadbackRevoked){home=ApplyTowerTraffic(snapshot,home);QueueProcedure(_towerProcedure.RequestLanding(snapshot.Player,home),snapshot,home,callsign);}
  }

 }
}
