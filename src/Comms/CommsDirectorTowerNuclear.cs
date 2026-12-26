using System;using System.Collections.Generic;using Overwatch.Game;using Overwatch.Speech;using Overwatch.Audio;
namespace Overwatch.Comms {
 internal sealed partial class CommsDirector {
  sealed class NuclearTowerCall {internal TowerIncidentFact Fact;internal int Serial;internal float Due,QueuedAt;internal bool PanicQueued,PanicFinished,Confirmed;}
  readonly Dictionary<int,NuclearTowerCall> _nuclearTowers=new Dictionary<int,NuclearTowerCall>();
  void ResetNuclearTowerIncidents()=>_nuclearTowers.Clear();
  void UpdateNuclearTowerIncidents(Snapshot snapshot){
   if(!_config.RecordedRadioEnabled.Value||MultiplayerRadio.ClientSynchronized)return;
   foreach(var fact in NativeTowerIncidents.Stations.Values){
    if((!fact.Friendly&&!fact.FriendlyAtLoss)||!fact.Offline||!fact.NuclearLoss||fact.LossSerial<1||fact.TowerId==0)continue;
    if(!_nuclearTowers.TryGetValue(fact.AirbaseId,out var call)||call.Fact!=fact||call.Serial!=fact.LossSerial)_nuclearTowers[fact.AirbaseId]=call=new NuclearTowerCall{Fact=fact,Serial=fact.LossSerial,Due=snapshot.Time};
    var slots=new Dictionary<string,string>{{"tower_station",fact.Name}};
    if(!call.PanicQueued){
     CutTowerThreat(fact.TowerId);
     if(LocalTowerOffline())CancelTowerClearances();
     string voice=ProductionCast.Current.TowerVoice(fact.Name);
     if(ReceiveIncident(fact,RadioRole.Tower,RadioEventType.TowerNuclearPanic,4)&&voice!=null&&RecordedRadioLibrary.Current.TryPick(voice,"tower_nuclear_panic",slots,out var line)){
      var pending=call;
      Func<bool> valid=()=>fact.Known&&fact.Offline&&fact.NuclearLoss&&fact.LossSerial==pending.Serial;
      GroundSpeechPlayback.Plan(fact.TowerId,line.Text,new GroundSpeechReceipt{FinishOnCancel=true,SilentOnDestroyed=true,SpeakerStation=fact.Name,Valid=valid,CompletionValid=valid,OnFinished=()=>{pending.PanicFinished=true;pending.Due=_incidentSnapshot==null?pending.QueuedAt+3:_incidentSnapshot.Time+3;}});
      if(!QueueText(RadioRole.Tower,RadioEventType.TowerNuclearPanic,line.Text,snapshot.Time,110,10,0,false,duplicateWindowSeconds:0,subjectId:fact.TowerId,bypassStartupHold:true,recordedVoice:VoicePoolPolicy.Prefix+RecordedRadioLibrary.Current.BindSelected(line)))continue;
      call.QueuedAt=snapshot.Time;call.Due=snapshot.Time+60;
     }else{
      call.PanicFinished=true;call.Due=snapshot.Time+3;
     }
     call.PanicQueued=true;
     // Suppress the conventional struck/check/CEV sequence for this nuclear loss.
     if(_towerIncidents.TryGetValue(fact.AirbaseId,out var conventional))conventional.Sequence.Reset();
     _log?.LogInfo("Tower incident: nuclear loss of "+fact.Name+"; serial="+fact.LossSerial);
    }else if(!call.PanicFinished&&!ReceiveIncident(fact,RadioRole.Tower,RadioEventType.TowerNuclearPanic,4)){
     call.PanicFinished=true;call.Due=snapshot.Time+3;
    }
    if(call.Confirmed||snapshot.Time<call.Due)continue;
    if(RecordedRadioLibrary.Current.TryPick("control01","tower_nuclear_confirm",slots,out var confirmation)){
     var pending=call;
     GroundSpeechPlayback.Plan(fact.TowerId,confirmation.Text,new GroundSpeechReceipt{FinishOnCancel=true,SilentOnDestroyed=true,SpeakerStation="Overwatch",Valid=()=>fact.Offline&&fact.NuclearLoss&&fact.LossSerial==pending.Serial});
     if(QueueText(RadioRole.Awacs,RadioEventType.TowerLossBroadcast,confirmation.Text,snapshot.Time,105,12,0,false,duplicateWindowSeconds:0,subjectId:fact.TowerId,bypassStartupHold:true,recordedVoice:VoicePoolPolicy.Prefix+RecordedRadioLibrary.Current.BindSelected(confirmation)))call.Confirmed=true;
    }
   }
  }
 }
}
