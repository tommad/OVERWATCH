using System;
using System.Collections.Generic;
using System.Linq;
using Overwatch.Audio;
using Overwatch.Game;
using Overwatch.Speech;

namespace Overwatch.Comms {
 internal sealed partial class CommsDirector {
  int _approachDestination;
  bool _approachContact,_approachHandoffQueued,_approachHandoffFinished;
  string _approachReplyStation;
  float _approachLastReply=-999,_approachHandoffAt=-999;
  float _arrivalVisualUntil=float.NegativeInfinity;
  void ResetApproachControl(){_approachDestination=0;_approachContact=_approachHandoffQueued=_approachHandoffFinished=false;_approachReplyStation=null;_approachLastReply=-999;_arrivalVisualUntil=float.NegativeInfinity;TowerControlWorld.Reset();}
  void LeaveApproachArrival(){
   if(_approachContact){_towerPermit=null;_towerProcedure.Reset();MultiplayerRadio.ReleaseTowerTraffic();}
   _approachContact=_approachHandoffQueued=_approachHandoffFinished=false;_approachDestination=0;_approachReplyStation=null;_arrivalVisualUntil=float.NegativeInfinity;TowerControlWorld.Guidance=null;
  }
  bool ApproachDestination(Snapshot world,out AirbaseInfo home){
   home=default;foreach(var field in world.FriendlyAirbases)if(field.InstanceId==_approachDestination&&!field.IsCarrier){home=field;return true;}return false;
  }
  bool ApproachOwnsArrival(Snapshot world)=>TowerControlWorld.Available&&_approachContact&&ApproachDestination(world,out var field)&&
   (TowerControlWorld.Current==null||TowerControlWorld.Current.Approach||TowerControlWorld.Current.Site.Id!=field.InstanceId||!_approachHandoffFinished);
  bool AirspaceAudible()=>!RadioNetPanel.Active||RadioNetPanel.Selected==RadioNet.Tower||RadioNetPanel.MonitorTower;
  bool AirspaceRecorded(string key,string voiceStation,string matchStation,string scope,Snapshot world,RadioEventType type,Action finished=null){
   string voice=ProductionCast.Current.TowerVoice(voiceStation);if(voice==null)return false;
   var slots=new Dictionary<string,string>{{"callsign",_config.EffectivePlayerCallsign}};if(matchStation!=null)slots["tower_station"]=matchStation;
   if(!RecordedRadioLibrary.Current.TryPick(voice,key,slots,out var line))return false;
   int aircraft=world.Player.AircraftInstanceId,mission=world.MissionInstanceId,faction=world.LocalFactionInstanceId,destination=_approachDestination;
   string speaker=key=="approach_tower_handoff"?TowerAirspacePolicy.ApproachName(voiceStation):TowerControlWorld.Current?.Display??TowerAirspacePolicy.ApproachName(voiceStation);
   GroundSpeechPlayback.Plan(0,line.Text,new GroundSpeechReceipt{SpeakerStation=scope,SharedSpeaker=speaker,SilentOnDestroyed=true,
    Valid=()=>_approachContact&&_sharedSnapshot!=null&&_sharedSnapshot.Player.Valid&&!_sharedSnapshot.Player.Destroyed&&!_sharedSnapshot.Player.Ejected&&_sharedSnapshot.Player.AircraftInstanceId==aircraft&&_sharedSnapshot.MissionInstanceId==mission&&_sharedSnapshot.LocalFactionInstanceId==faction&&
      _approachDestination==destination&&ApproachDestination(_sharedSnapshot,out _)&&(type==RadioEventType.TowerSectorHandoff||TowerControlWorld.Current?.Key==scope),
    OnFinished=finished});
   return QueueText(RadioRole.Tower,type,line.Text,world.Time,type==RadioEventType.TowerSectorHandoff?VoiceResponsePriority+1:VoiceResponsePriority,type==RadioEventType.TowerSectorHandoff?15:6,0,false,duplicateWindowSeconds:2,bypassStartupHold:true,
    recordedVoice:VoicePoolPolicy.Prefix+RecordedRadioLibrary.Current.BindSelected(line));
  }
  bool SuitableApproachField(Snapshot world,AirbaseInfo field)=>!field.IsCarrier&&TowerControlWorld.Layout.Find(field.Name)?.Friendly==true&&
   (world.Player.VerticalOperationsSupported&&field.LandingPads!=null&&field.LandingPads.Length>0||
    world.Player.RunwayProceduresSupported&&field.Runways!=null&&field.Runways.Any(x=>x.Landing));
  bool ChooseApproachField(Snapshot world,string text,out AirbaseInfo home){
   home=default;
   // Prefer an explicitly named destination after the addressed controller, then preserve the active arrival.
   string remainder=TowerRadioNames.DestinationWords(text);
   foreach(var field in world.FriendlyAirbases.OrderByDescending(x=>(x.Name??"").Length))if(SuitableApproachField(world,field)&&TowerRadioNames.Mentions(remainder,field.Name)){home=field;return true;}
   if(ApproachDestination(world,out home)&&SuitableApproachField(world,home))return true;
   if(_towerProcedure.Arrival)foreach(var field in world.FriendlyAirbases)if(field.InstanceId==_towerProcedure.AirbaseId&&SuitableApproachField(world,field)){home=field;return true;}
   string parent=TowerControlWorld.Current?.Site.Name;
   var choices=world.FriendlyAirbases.Where(x=>SuitableApproachField(world,x)).ToArray();
   var inSector=choices.Where(x=>TowerControlWorld.Layout.Find(x.Name)?.Parent==parent).ToArray();if(inSector.Length>0)choices=inSector;
   foreach(var field in choices.OrderBy(x=>GPos.Distance2D(world.Player.Position,x.Position)).ThenBy(x=>x.Name,StringComparer.Ordinal)){home=field;return true;}return false;
  }
  bool HandleApproachRequest(Snapshot world,string text,VoiceIntent intent,string callsign){
   if(!TowerControlWorld.Available||intent.Station!=VoiceStation.Tower||world.Player.Grounded)return false;
   if(intent.Kind!=VoiceIntentKind.RequestApproach&&intent.Kind!=VoiceIntentKind.RequestLanding&&intent.Kind!=VoiceIntentKind.ReportFieldInSight&&intent.Kind!=VoiceIntentKind.CheckIn)return false;
   bool visual=intent.Kind==VoiceIntentKind.ReportFieldInSight;
   if(SpeechText.IndexOfWord(SpeechText.Normalize(text),"carrier")>=0||SpeechText.IndexOfWord(SpeechText.Normalize(text),"deck")>=0){LeaveApproachArrival();return false;}
   var current=TowerControlWorld.Current;
   if(TowerDepartureContext.LocalCarrier(world,out _)){LeaveApproachArrival();return false;}
   if(current!=null&&!current.Approach){
    if(_approachContact&&ApproachDestination(world,out var other)&&other.InstanceId!=current.Site.Id){
     _output.ShowSubtitle(RadioRole.System,"Continue toward "+other.Name+". Approach will resume control outside "+TowerRadioNames.Spoken(current.Site.Name)+"'s local area.",6);return true;
    }
    if(_approachContact&&ApproachDestination(world,out var destination)&&destination.InstanceId==current.Site.Id&&!_approachHandoffFinished){
     if(visual&&current.Operational)_arrivalVisualUntil=world.Time+20;
     UpdateApproachControl(world);return true;
    }
    return false;
   }
   if(current==null||!current.Operational){_output.ShowSubtitle(RadioRole.System,"Approach control unavailable in this area. No landing clearance issued.",6);return true;}
   AirbaseInfo home;
   if(visual){
    if(!_approachContact||!ApproachDestination(world,out home)||!SuitableApproachField(world,home)){
     _output.ShowSubtitle(RadioRole.System,"Request approach before reporting the field in sight.",6);return true;
    }
   }else if(!ChooseApproachField(world,text,out home)){_output.ShowSubtitle(RadioRole.System,"No compatible friendly landing site in this approach area.",6);return true;}
   if(_approachDestination!=home.InstanceId){
    _towerPermit=null;_towerProcedure.Reset();MultiplayerRadio.ReleaseTowerTraffic();
    _approachDestination=home.InstanceId;_approachHandoffQueued=_approachHandoffFinished=false;_arrivalVisualUntil=float.NegativeInfinity;CancelTransmissions(RadioEventType.TowerFinal);_finalAnnounced=false;
   }
   _approachContact=true;_approachAnnounced=true;_homeAirbaseInstanceId=home.InstanceId;_homeAirbaseIsCarrier=false;
   if(world.Player.RunwayProceduresSupported&&!DeckPadProcedureSession.UsePadForLandArrival(world.Player,home)&&ProcedureStationAllowed(home)&&_towerProcedure.Begin(world.Player,home,true))home=ApplyTowerTraffic(world,home);
   _towerPermit=null;
   string key=visual||_approachReplyStation==current.Key&&world.Time-_approachLastReply<40?"approach_sequence":"approach_inbound";
   if(AirspaceRecorded(key,current.Site.Name,key=="approach_inbound"?current.Key:null,current.Key,world,RadioEventType.TowerApproach)){
    _approachReplyStation=current.Key;_approachLastReply=world.Time;
    _log.LogInfo("Approach arrival: controller="+current.Display+"; destination="+home.Name+"; caller="+callsign+"; runway clearance withheld until Tower handoff.");
   }
   UpdateApproachGuidance(world,home);return true;
  }
  void UpdateApproachGuidance(Snapshot world,AirbaseInfo home){
   GPos target=home.Position;
   if(_towerProcedure.TryRunway(home,out var runway)){
    double radians=runway.HeadingDeg*Math.PI/180;
    var fix=new GPos(runway.Start.x-(float)Math.Sin(radians)*8000,runway.Start.y,runway.Start.z-(float)Math.Cos(radians)*8000);
    target=GPos.Distance2D(world.Player.Position,fix)>1800&&GPos.Distance2D(world.Player.Position,runway.Start)>5000?fix:runway.Start;
   }
   int heading=(int)Math.Round(GPos.Bearing(world.Player.Position,target));if(heading==0)heading=360;
   string queue=_towerQueueActualPosition>0?" | NO "+_towerQueueActualPosition+(_towerQueueActualAhead>0?" BEHIND "+PlayerCallsignRoster.NameFor(_towerQueueActualAhead):""):"";
   TowerControlWorld.Guidance="HDG "+heading.ToString("000")+" | "+RadioText.FormatRange(GPos.Distance2D(world.Player.Position,target),world.Units)+queue;
  }
  void UpdateApproachControl(Snapshot world){
   if(!TowerControlWorld.Available||!_approachContact){TowerControlWorld.Guidance=null;return;}
   if(!ApproachDestination(world,out var home)||TowerControlWorld.Layout.Find(home.Name)?.Operational!=true){
    _approachContact=false;_approachDestination=0;_arrivalVisualUntil=float.NegativeInfinity;_towerPermit=null;_towerProcedure.Reset();MultiplayerRadio.ReleaseTowerTraffic();TowerControlWorld.Guidance=null;return;
   }
   if(world.Player.Grounded){
    // A landing before the handoff still ends approach control. Do not let
    // an old destination block the next departure.
    _arrivalVisualUntil=float.NegativeInfinity;_approachContact=_approachHandoffQueued=_approachHandoffFinished=false;
    _approachDestination=0;_approachReplyStation=null;TowerControlWorld.Guidance=null;return;
   }
   if(world.Player.RunwayProceduresSupported&&!DeckPadProcedureSession.UsePadForLandArrival(world.Player,home)&&ProcedureStationAllowed(home)&&_towerProcedure.Begin(world.Player,home,true))home=ApplyTowerTraffic(world,home);
   if(!_approachHandoffFinished)_towerPermit=null;
   UpdateApproachGuidance(world,home);var current=TowerControlWorld.Current;
   if(current==null||current.Approach||current.Site.Id!=home.InstanceId||!current.Operational||world.Time>_arrivalVisualUntil)
    _arrivalVisualUntil=float.NegativeInfinity;
   if(current==null||!current.Operational||!AirspaceAudible())return;
   if(_approachHandoffFinished&&world.Time<=_arrivalVisualUntil&&!HasQueuedTransmission(RadioRole.Tower)&&!_output.HasAudioWork(RadioRole.Tower)){
    _arrivalVisualUntil=float.NegativeInfinity;
    RespondProcedureReport(world,_config.EffectivePlayerCallsign,VoiceIntentKind.ReportFieldInSight);
    return;
   }
   if(_approachHandoffQueued&&!_approachHandoffFinished&&world.Time-_approachHandoffAt>20&&!HasQueuedTransmission(RadioRole.Tower)&&!_output.HasAudioWork(RadioRole.Tower))_approachHandoffQueued=false;
   if(current.Approach){
    if(_approachHandoffFinished){_approachHandoffFinished=_approachHandoffQueued=false;}
    if(_approachReplyStation!=current.Key&&world.Time-_approachLastReply>=8&&!HasQueuedTransmission(RadioRole.Tower)&&!_output.HasAudioWork(RadioRole.Tower)){
     if(AirspaceRecorded("approach_inbound",current.Site.Name,current.Key,current.Key,world,RadioEventType.TowerSectorHandoff)){
      _approachReplyStation=current.Key;_approachLastReply=world.Time;
      _log.LogInfo("Approach sector handoff: "+current.Display+"; remaining on Tower net.");
     }
    }return;
   }
   if(current.Site.Id!=home.InstanceId||_approachHandoffFinished||_approachHandoffQueued)return;
   var parent=TowerControlWorld.Layout.Find(current.Site.Parent);if(parent==null||!parent.Friendly||!parent.Operational){_approachHandoffFinished=true;return;}
   int destination=_approachDestination;
   if(AirspaceRecorded("approach_tower_handoff",parent.Name,home.Name,current.Key,world,RadioEventType.TowerSectorHandoff,()=>{if(_approachDestination==destination)_approachHandoffFinished=true;})){
    _approachHandoffQueued=true;_approachHandoffAt=world.Time;_log.LogInfo("Approach to Tower handoff: "+TowerAirspacePolicy.ApproachName(parent.Name)+" -> "+TowerRadioNames.Spoken(home.Name)+"; same Tower net.");
   }
  }
 }
}
