using RadioChatter.Audio;
using RadioChatter.Game;
using RadioChatter.Speech;
namespace RadioChatter.Comms {
    internal sealed partial class CommsDirector {
        private float _pilotNow;
        private void QueuePilotRtb(Snapshot snapshot,RadioEvent evt){
            if(!_config.BattlefieldChatter.Value||!_config.RecordedRadioEnabled.Value||!_config.VoicePoolEnabled.Value||!snapshot.InMission||evt.SubjectId==0)return;
            if(evt.Text!="air_rtb_fuel"&&evt.Text!="air_rtb_rearm"&&evt.Text!="air_rtb_winchester"&&evt.Text!="air_rtb_damage"&&evt.Text!="air_rtb_generic")return;
            string voice=ProductionCast.Current.CapturedPilotVoice(evt.SubjectName);
            if(voice==null)return;
            string key=evt.Text;
            var slots=Slots("type",evt.SubjectName,"recorded_delivery","composed");
            if(key=="air_rtb_winchester"&&!RecordedRadioLibrary.Current.HasMatching(voice.Substring(VoicePoolPolicy.Prefix.Length),key,slots))key="air_rtb_rearm";
            if(!RecordedRadioLibrary.Current.TryPick(voice.Substring(VoicePoolPolicy.Prefix.Length),key,slots,out var line))return;
            float at=snapshot.Time;
            GroundSpeechPlayback.Plan(evt.SubjectId,line.Text,new GroundSpeechReceipt{Valid=()=>_config.BattlefieldChatter.Value&&_pilotNow>=at&&_pilotNow-at<=35&&PilotRtbMemory.Current.Returning(evt.SubjectId,_pilotNow)&&PilotEventMemory.ChatterAllowed(evt.SubjectId),ConfirmedDestroyed=()=>PilotEventMemory.Dead(evt.SubjectId)});
            QueueText(RadioRole.Game,RadioEventType.FriendlyPilotRtb,line.Text,snapshot.Time,40,6f,0f,false,duplicateWindowSeconds:0,subjectId:evt.SubjectId,bypassStartupHold:false,recordedVoice:VoicePoolPolicy.Prefix+RecordedRadioLibrary.Current.BindSelected(line));
        }
        private void PlanPilotChatter(uint id,string text) {
            if(!PilotEventMemory.Track(id))return;int epoch=PilotEventMemory.Epoch;float at=_pilotNow;
            GroundSpeechPlayback.Plan(id,text,new GroundSpeechReceipt{
                Valid=()=>_config.BattlefieldChatter.Value&&epoch==PilotEventMemory.Epoch&&PilotEventMemory.ChatterAllowed(id)&&_pilotNow-at<=10,
                ConfirmedDestroyed=()=>epoch==PilotEventMemory.Epoch&&PilotEventMemory.Dead(id)
            });
        }
        private void QueuePilotEvent(Snapshot snapshot,RadioEvent evt) {
            if(_friendlyFire.SuppressPilotDamage(evt.SubjectId,evt.PilotRank,snapshot.Time))return;
            if(!_config.BattlefieldChatter.Value||!_config.RecordedRadioEnabled.Value||!_config.VoicePoolEnabled.Value||!snapshot.InMission||evt.SubjectId==0||evt.PilotRank<1||evt.PilotRank>4)return;
            string expected=evt.PilotRank==4?"air_eject":evt.PilotRank==3?"air_critical":evt.PilotRank==2?"air_damage_urgent":"air_damage_controlled";
            if(evt.Text!=expected)return;
            string voice=ProductionCast.Current.CapturedPilotVoice(evt.SubjectName);
            if(voice==null||!RecordedRadioLibrary.Current.TryPick(voice.Substring(VoicePoolPolicy.Prefix.Length),expected,Slots("type",evt.SubjectName),out var line)) {
                _log.LogInfo("Pilot recording unavailable; no generic voice substitution: "+evt.SubjectName+" / "+expected);return;
            }
            int epoch=PilotEventMemory.Epoch;float at=snapshot.Time;
            GroundSpeechPlayback.Plan(evt.SubjectId,line.Text,new GroundSpeechReceipt {
                Valid=()=>_config.BattlefieldChatter.Value&&!_friendlyFire.SuppressPilotDamage(evt.SubjectId,evt.PilotRank,_pilotNow)&&PilotEventMemory.Valid(evt.SubjectId,evt.PilotRank,epoch,at,_pilotNow),
                ConfirmedDestroyed=()=>epoch==PilotEventMemory.Epoch&&evt.PilotRank!=4&&PilotEventMemory.Dead(evt.SubjectId)
            });
            _queue.RemoveAll(x=>x.SubjectId==evt.SubjectId&&x.Type==RadioEventType.FriendlyPilotEvent);
            if(QueueText(RadioRole.Game,RadioEventType.FriendlyPilotEvent,line.Text,snapshot.Time,evt.PilotRank>=3?80:evt.PilotRank==2?60:40,6f,0f,false,duplicateWindowSeconds:0,subjectId:evt.SubjectId,bypassStartupHold:true,recordedVoice:VoicePoolPolicy.Prefix+RecordedRadioLibrary.Current.BindSelected(line)))
                _log.LogInfo("Recorded pilot event: "+evt.SubjectName+" / "+expected+"; event-time voice preserved.");
        }
    }
}
