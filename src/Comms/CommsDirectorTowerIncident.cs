using System;using System.Collections.Generic;using Overwatch.Game;using Overwatch.Speech;
namespace Overwatch.Comms {
 internal sealed partial class CommsDirector {
  readonly TowerIncidentSequence _towerIncident=new TowerIncidentSequence();
  Snapshot _incidentSnapshot;int _incidentBase;float _lastTowerThreat=-999;
  const string IncidentVoice="tower-incident-maris";
  sealed class ConventionalTowerCall {
   internal TowerIncidentFact Fact;internal TowerIncidentSequence Sequence;internal int CompletedStep=-1;
   internal float LastThreat=-999;
  }
  readonly Dictionary<int,ConventionalTowerCall> _towerIncidents=new Dictionary<int,ConventionalTowerCall>();
  bool LocalTowerOffline(){
   if(RadioNetPanel.TowerStation=="Carrier Control")return false;
   if(TowerControlWorld.Available)return TowerControlWorld.Current!=null&&!TowerControlWorld.Current.Operational;
   string station=Overwatch.Audio.ProductionCast.Current.TowerStation??RadioNetPanel.TowerStation;
   if(string.Equals(station,"Carrier Control",StringComparison.OrdinalIgnoreCase))return false;
   if(!string.IsNullOrWhiteSpace(station))foreach(var named in NativeTowerIncidents.Stations.Values)if((named.Friendly||named.FriendlyAtLoss)&&string.Equals(named.Name,station,StringComparison.OrdinalIgnoreCase))return named.Offline;
   if(_incidentSnapshot!=null){AirbaseInfo nearest=default;float best=float.PositiveInfinity;foreach(var b in _incidentSnapshot.RadioLocations){float d=GPos.Distance2D(_incidentSnapshot.Player.Position,b.Position);if(d<best){best=d;nearest=b;}}
    if(nearest.InstanceId!=0&&best<35000)return NativeTowerIncidents.Stations.TryGetValue(nearest.InstanceId,out var nearestFact)&&nearestFact.Friendly&&nearestFact.Offline;}
   foreach(var f in NativeTowerIncidents.Stations.Values)if(f.Friendly&&f.Offline&&(f.AirbaseId==_homeAirbaseInstanceId||f.AirbaseId==_towerProcedure.AirbaseId))return true;
   return false;
  }
  void ResetTowerIncident(){_towerIncident.Reset();_towerIncidents.Clear();_incidentBase=0;_lastTowerThreat=-999;TowerIncidentPlayback.Reset();ResetNuclearTowerIncidents();}
  void CancelTowerClearances(){
   _queue.RemoveAll(item=>item.Role==RadioRole.Tower&&!TowerIncidentPlayback.IsIncident(item.Type));
   if(_output is Overwatch.Audio.RadioAudioPlayer audio)audio.CutTowerForLoss();
   foreach(var t in new[]{RadioEventType.TowerTakeoff,RadioEventType.TowerFinal,RadioEventType.TowerApproach,RadioEventType.TowerAirborne,RadioEventType.TowerLanded,RadioEventType.TowerGoAround})CancelTransmissions(t);
   _towerReplyContext.Clear();_readbacks.Clear();ClearTowerReadbackPrompts();
  }
  void CutTowerThreat(uint towerId){
   _queue.RemoveAll(item=>item.Type==RadioEventType.TowerThreatReport&&item.SubjectId==towerId);
   if(_output is Overwatch.Audio.RadioAudioPlayer audio)audio.CutTowerThreat(towerId);
  }
  bool IncidentPackReady(){foreach(string k in new[]{"threat","impact","check1","check2","offline","cev"})if(!RecordedRadioLibrary.Current.Has(IncidentVoice,k))return false;return true;}
  bool QueueTowerIncident(string key,RadioRole role,RadioEventType type,float now){
   var library=RecordedRadioLibrary.Current;if(!library.TryPick(IncidentVoice,key,null,out var line))return false;
   return QueueText(role,type,line.Text,now,type==RadioEventType.TowerImpact?110:95,8,0,false,duplicateWindowSeconds:0,bypassStartupHold:true,recordedVoice:Overwatch.Audio.VoicePoolPolicy.Prefix+library.BindSelected(line));
  }
  bool TryIncidentLine(TowerIncidentFact fact,string key,out RecordedRadioLine line){
   line=null;var library=RecordedRadioLibrary.Current;
   if(key=="impact")return library.TryPick(IncidentVoice,key,null,out line);
   string voice=key=="threat"?Overwatch.Audio.ProductionCast.Current.TowerVoice(fact.Name):"overlord";
   if(voice!=null&&library.TryPick(voice,"tower_incident_"+key,new Dictionary<string,string>{{"tower_station",fact.Name}},out line))return true;
   return NativeTowerIncidents.IsMaris(fact.Name)&&library.TryPick(IncidentVoice,key,null,out line);
  }
  bool IncidentPackReady(TowerIncidentFact fact){foreach(string key in new[]{"threat","impact","check1","check2","offline","cev"})if(!TryIncidentLine(fact,key,out _))return false;return true;}
  static bool ConventionalLossValid(TowerIncidentFact fact,int serial)=>fact.Known&&fact.Offline&&!fact.NuclearLoss&&fact.LossSerial==serial&&(fact.Friendly||fact.FriendlyAtLoss);
  bool QueueTowerIncident(ConventionalTowerCall call,string key,RadioRole role,RadioEventType type,float now){
   var fact=call.Fact;if(!TryIncidentLine(fact,key,out var line))return false;
   int serial=fact.LossSerial,step=call.Sequence.Step;
   Func<bool> valid=key=="threat"?(Func<bool>)(()=>fact.Known&&!fact.Offline&&fact.Friendly):()=>ConventionalLossValid(fact,serial)&&call.Sequence.Step==step;
   GroundSpeechPlayback.Plan(fact.TowerId,line.Text,new GroundSpeechReceipt{
    SpeakerStation=step<3?fact.Name:"Overwatch",FinishOnCancel=key!="threat",SilentOnDestroyed=true,Valid=valid,CompletionValid=valid,
    OnFinished=()=>{if(key!="threat")call.CompletedStep=step;}
   });
   return QueueText(role,type,line.Text,now,type==RadioEventType.TowerImpact?110:95,8,0,false,duplicateWindowSeconds:0,subjectId:fact.TowerId,bypassStartupHold:true,recordedVoice:Overwatch.Audio.VoicePoolPolicy.Prefix+RecordedRadioLibrary.Current.BindSelected(line));
  }
  void UpdateTowerIncident(Snapshot snapshot){
   _incidentSnapshot=snapshot;NativeTowerIncidents.LocalOffline=LocalTowerOffline();
   if(MultiplayerRadio.ClientSynchronized)return;
   UpdateNuclearTowerIncidents(snapshot);
   if(!_config.RecordedRadioEnabled.Value)return;
   foreach(var fact in NativeTowerIncidents.Stations.Values){
   if((!fact.Friendly&&!fact.FriendlyAtLoss)||fact.NuclearLoss||fact.TowerId==0||!IncidentPackReady(fact))continue;
   if(!_towerIncidents.TryGetValue(fact.AirbaseId,out var call)){
    var sequence=NativeTowerIncidents.IsMaris(fact.Name)?_towerIncident:new TowerIncidentSequence();
    _towerIncidents[fact.AirbaseId]=call=new ConventionalTowerCall{Fact=fact,Sequence=sequence};
   }
   var incident=call.Sequence;
   if(incident.Observe(fact,snapshot.Time)){call.CompletedStep=-1;CutTowerThreat(fact.TowerId);if(LocalTowerOffline())CancelTowerClearances();_log.LogInfo("Tower incident: confirmed loss of "+fact.Name+"; serial="+fact.LossSerial+"; starting station-isolated checks and CEV broadcast.");}
   if(!fact.Offline){
    if(snapshot.Time-fact.LastInbound<2&&snapshot.Time-call.LastThreat>90&&GPos.Distance2D(snapshot.Player.Position,fact.Position)<50000){
     if(QueueTowerIncident(call,"threat",RadioRole.Tower,RadioEventType.TowerThreatReport,snapshot.Time))call.LastThreat=snapshot.Time;
    }continue;
   }
   if(incident.Waiting){
    if(call.CompletedStep==incident.Step)incident.Advance(snapshot.Time);
    else if(snapshot.Time-incident.PendingSince>60){incident.Advance(snapshot.Time);_log.LogInfo("Tower incident: "+fact.Name+" skipped an unheard sequence part after its deadline.");}
    continue;
   }
   if(!incident.Ready(snapshot.Time))continue;
   int step=incident.Step;var type=TowerIncidentSequence.Type(step);var role=step==0?RadioRole.Tower:RadioRole.Awacs;
   if(!MultiplayerRadio.Host&&!RadioNetPanel.CanReceive(role,type,step==0?4:3)){incident.Advance(snapshot.Time);continue;}
   // The playback scheduler owns per-net occupancy; unrelated Command audio must not delay a Tower hail.
   string key=step==0?"impact":step==1?"check1":step==2?"check2":step==3?"offline":"cev";
   if(QueueTowerIncident(call,key,role,type,snapshot.Time))incident.Queued(snapshot.Time);
   }
  }
 }
}

