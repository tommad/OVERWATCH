using System;using System.Collections.Generic;
using RadioChatter.Game;using RadioChatter.Audio;using RadioChatter.Speech;
namespace RadioChatter.Comms {
    internal sealed class EasterEggSession {
        internal uint Aircraft;internal string Character,Callsign,Voice;
        internal bool Rolled,Selected,IntroQueued,IntroHeard,Acknowledged,OpeningComplete,Pending,LossQueued,Exited,WasGrounded,WasEnabled,RadioFound,DebugSpawn,FinalCallQueued;
        internal float RadioFoundAt,RescueUntil,FinalCallUntil,LossSeenAt=float.PositiveInfinity;internal int RescueToken;internal bool HumanLawnmower;
        internal float Started,LastCall=float.NegativeInfinity,NextTurn,PendingUntil,LossDue=float.PositiveInfinity,LastWeapon=float.NegativeInfinity,LastDefensive=float.NegativeInfinity;
        internal int Mission,Faction,Generation,Step,Scene,ChatterCycle,DamageRank,PanicRemaining;
        internal int MusicOffset(uint aircraft,float now)=>Character=="lawnmower"&&Aircraft==aircraft&&RadioFound?(int)Math.Min(86400000,Math.Max(0,now-RadioFoundAt)*1000d):-1;
        internal RadioEvent? DeferredThreat;
        internal float DeferredThreatUntil;
        internal readonly List<EasterTurn> Plan=new List<EasterTurn>();
        internal void Reset(){Generation++;Aircraft=0;Character=Callsign=Voice=null;Rolled=Selected=IntroQueued=IntroHeard=Acknowledged=OpeningComplete=Pending=LossQueued=Exited=WasGrounded=WasEnabled=RadioFound=HumanLawnmower=DebugSpawn=FinalCallQueued=false;Started=NextTurn=PendingUntil=RadioFoundAt=RescueUntil=FinalCallUntil=0;LastCall=LastWeapon=LastDefensive=float.NegativeInfinity;LossDue=LossSeenAt=float.PositiveInfinity;DeferredThreat=null;DeferredThreatUntil=0;Mission=Faction=Step=Scene=ChatterCycle=DamageRank=PanicRemaining=RescueToken=0;Plan.Clear();}
        internal static string Name(string key)=>key=="lawnmower"?"Lawnmower 1":key=="papi"?"Dominican Papi 6-9":key=="solo"?"Solo 1":null;
        internal bool SameMission(Snapshot s)=>s!=null&&s.InMission&&Mission==s.MissionInstanceId&&Faction==s.LocalFactionInstanceId&&s.Time>=Started;
        internal void StartDebug(Snapshot s,string character,uint aircraft){
            Reset();Rolled=Selected=DebugSpawn=true;Mission=s.MissionInstanceId;Faction=s.LocalFactionInstanceId;Started=s.Time;
            Aircraft=aircraft;Character=character;Callsign=Name(character);Voice="easter_"+character;
        }
        internal bool Observe(Snapshot s,bool enabled,bool lawn,bool papi,float percent,double roll,int selection)=>Observe(s,enabled,lawn,papi,false,percent,roll,selection);
        internal bool Observe(Snapshot s,bool enabled,bool lawn,bool papi,bool solo,float percent,double roll,int selection){
            if(!s.InMission){Reset();return false;}
            if(!Rolled||Mission!=s.MissionInstanceId||Faction!=s.LocalFactionInstanceId||s.Time<Started){
                Reset();Rolled=true;Mission=s.MissionInstanceId;Faction=s.LocalFactionInstanceId;Started=s.Time;
                Selected=enabled&&(lawn||papi||solo)&&roll<Math.Max(0,Math.Min(10,percent))/100d;
                if(Selected){var choices=new List<string>();if(lawn)choices.Add("lawnmower");if(papi)choices.Add("papi");if(solo)choices.Add("solo");Character=choices[(selection&int.MaxValue)%choices.Count];Callsign=Name(Character);Voice="easter_"+Character;}
            }
            return Selected&&enabled&&(Character=="lawnmower"?lawn:Character=="papi"?papi:solo);
        }
        internal static bool Eligible(Snapshot s,UnitLifecycleInfo u)=>u.Id!=0&&u.IsFriendly&&u.IsAircraft&&!u.IsPlayer&&!u.Disabled&&!u.Grounded&&CallsignRoster.Role(u)=="light-coin"&&GPos.Distance2D(s.Player.Position,u.Position)<25000;
        internal static bool Eligible(Snapshot s,UnitLifecycleInfo u,string character)=>u.Id!=0&&u.IsFriendly&&u.IsAircraft&&!u.IsPlayer&&!u.Disabled&&!u.Grounded&&CallsignRoster.Role(u)==(character=="solo"?"compass":"light-coin")&&GPos.Distance2D(s.Player.Position,u.Position)<25000;
        internal void Start(List<EasterTurn> turns,int scene,float now){Generation++;Plan.Clear();Plan.AddRange(turns);Step=0;Scene=scene;Pending=false;NextTurn=now;}
        internal void Cancel(){Generation++;Plan.Clear();Step=0;Pending=false;}
    }
    internal sealed partial class CommsDirector {
        readonly EasterEggSession _easter=new EasterEggSession();readonly Random _easterRandom=new Random();Snapshot _easterSnapshot;readonly EasterRescueLedger _easterRescue=new EasterRescueLedger();
        void UpdateEasterEggs(Snapshot s){
            _easterSnapshot=s;if(MultiplayerRadio.ClientSynchronized)return;EasterRescueFacts.Current=_easterRescue;
            bool enabled=_config.Enabled.Value&&_config.EasterEggsEnabled.Value&&_config.BattlefieldChatter.Value&&_config.RecordedRadioEnabled.Value;
            if(_easter.DebugSpawn&&!_easter.SameMission(s)){CancelEasterSpeech();_easter.Reset();}
            bool selected=_easter.DebugSpawn?_config.Enabled.Value&&_config.RecordedRadioEnabled.Value:
                _easter.Observe(s,enabled,_config.LawnmowerEnabled.Value,_config.DominicanPapiEnabled.Value,_config.SoloEnabled.Value,_config.EasterEggChancePercent.Value,_easterRandom.NextDouble(),_easterRandom.Next(int.MaxValue));
            if(!selected){if(_easter.WasEnabled)CancelEasterSpeech();_easter.WasEnabled=false;_easterRescue.Clear();return;}
            _easter.WasEnabled=true;_easterRescue.Bind(s.MissionInstanceId,s.LocalFactionInstanceId,_easter.Aircraft,s.Time);if(!_easter.DebugSpawn&&s.Time-_easter.Started<60)return;
            if(_easter.Aircraft==0)foreach(var u in s.UnitLifecycles)if(EasterEggSession.Eligible(s,u,_easter.Character)&&RecordedRadioLibrary.Current.Has(_easter.Voice,"easter_intro")&&FriendlyTacticalRegistry.Current.AssignSpecialAircraft(u.Id,_easter.Callsign)){
                _easter.Aircraft=u.Id;_log.LogInfo("Rare pilot assigned: "+_easter.Callsign+"; aircraft="+u.Id+"; Command conversations; existing friendly "+(_easter.Character=="solo"?"Compass":"Cricket")+", no spawn.");break;
            }
            _easterRescue.Bind(s.MissionInstanceId,s.LocalFactionInstanceId,_easter.Aircraft,s.Time);
            if(_easter.Aircraft==0)return;
            bool falling=false,airborne=false;
            bool ejected=PilotEventMemory.Ejected(_easter.Aircraft);
            foreach(var unit in s.UnitLifecycles){
                if(unit.Id!=_easter.Aircraft)continue;
                ejected|=unit.PilotEjected;
                airborne=unit.CameoAirborne;
                falling=unit.CameoFallingOnFire;
                break;
            }
            if(ejected)_easter.Exited=true;
            if(_easter.Exited||falling)QueueEasterFinal(s.Time);
            if(EasterDestroyed(_easter.Aircraft)){UpdateEasterLoss(s,airborne);return;}
            if(!EasterAlive()||_easter.Exited||falling||s.Time<_easter.FinalCallUntil)return;
            if(_easter.IntroHeard&&_easter.DeferredThreat.HasValue){
                var threat=_easter.DeferredThreat.Value;
                _easter.DeferredThreat=null;
                if(s.Time<=_easter.DeferredThreatUntil){TryEasterEggEvent(s,threat);return;}
            }
            if(!FriendlyTacticalRegistry.Current.AssignSpecialAircraft(_easter.Aircraft,_easter.Callsign)&&_easter.DebugSpawn)return;
            bool grounded=EasterGrounded();
            if(grounded&&!_easter.WasGrounded){CancelEasterSpeech();_easter.PanicRemaining=0;_easter.DamageRank=0;_easter.Start(EasterConversation.Landing(_easter.Character),4,s.Time);}
            _easter.WasGrounded=grounded;
            if(_easter.Scene==6&&_easter.Plan.Count>0&&(!_easterRescue.Ready(_easter.RescueToken)||s.Time>_easter.RescueUntil)){CancelEasterSpeech();_easter.NextTurn=s.Time+1;return;}
            if(_easter.Pending&&s.Time<_easter.PendingUntil)return;
            if(_easter.Pending){_easter.Generation++;_easter.Pending=false;_easter.NextTurn=s.Time+1;}
            if(_easter.Plan.Count==0&&!EasterConversation.OperationalWait(_queue)&&!_output.HasAudioWork(RadioRole.Awacs))TryBeginEasterRescue(s,grounded);
            if(s.Time<_easter.NextTurn)return;
            if(_easter.Plan.Count==0){
                if(grounded)return;
                if(_easter.PanicRemaining>0){_easter.PanicRemaining--;_easter.Start(new List<EasterTurn>{new EasterTurn("easter_panic_follow")},3,s.Time);}
                else if(_easter.DamageRank>=3||_easter.Character=="solo"&&_easter.DamageRank>=2)return;
                else if(!_easter.OpeningComplete&&_easter.DamageRank<2){_easter.Start(EasterConversation.Opening(_easter.Character),0,s.Time);if(_easter.IntroHeard)_easter.Step=1;}
                else if(_easter.Character=="lawnmower"&&_easter.OpeningComplete&&_easter.ChatterCycle>=1&&!_easter.RadioFound&&_easter.DamageRank<2){_easter.Start(EasterConversation.FindRadio(),5,s.Time);}
                else{_easter.Start(EasterConversation.Routine(_easter.Character,_easter.ChatterCycle++,_easter.DamageRank>=2),1,s.Time);}
            }
            if(_easter.Step>=_easter.Plan.Count)return;
            var turn=_easter.Plan[_easter.Step];
            bool intro=turn.Key=="easter_intro",urgent=_easter.Scene==3;
            var type=intro?RadioEventType.EasterEggIntro:urgent?RadioEventType.EasterEggEmergency:
                _easter.Scene==2||_easter.Scene==6?RadioEventType.EasterEggEvent:RadioEventType.EasterEggChatter;
            QueueEasterTurn(turn,s.Time,type,intro?95:urgent?85:_easter.Scene==6?50:45);
        }
        void TryBeginEasterRescue(Snapshot s,bool grounded){
            if(!_easterRescue.TryReserve(s.Time,EasterAlive()&&!_easter.Exited,_easter.DamageRank>=3,grounded,out var ticket))return;
            string key=ticket.Key;if(!RecordedRadioLibrary.Current.Has(_easter.Voice,key))key="easter_saved_relief";
            if(!RecordedRadioLibrary.Current.Has(_easter.Voice,key)){_easterRescue.Release(ticket.Token);return;}
            _easter.Start(new List<EasterTurn>{new EasterTurn(key)},6,s.Time);_easter.RescueToken=ticket.Token;_easter.RescueUntil=s.Time+30;
            _log.LogInfo("Character rescue confirmed: "+_easter.Callsign+"; credited "+ticket.Rescuer+"; "+key+".");
        }
        bool EasterAlive(){if(!_easter.DebugSpawn&&(!_config.EasterEggsEnabled.Value||!_config.BattlefieldChatter.Value||(_easter.Character=="lawnmower"?!_config.LawnmowerEnabled.Value:_easter.Character=="papi"?!_config.DominicanPapiEnabled.Value:!_config.SoloEnabled.Value))||!_easter.SameMission(_easterSnapshot))return false;foreach(var u in _easterSnapshot.UnitLifecycles)if(u.Id==_easter.Aircraft)return u.IsFriendly&&!u.Disabled&&!u.IsPlayer;return false;}
        bool EasterGrounded(){if(_easterSnapshot!=null)foreach(var u in _easterSnapshot.UnitLifecycles)if(u.Id==_easter.Aircraft)return u.Grounded;return false;}
        bool EasterDestroyed(uint id){if(_easterSnapshot==null||_easterSnapshot.MissionInstanceId!=_easter.Mission)return false;foreach(var u in _easterSnapshot.UnitLifecycles)if(u.Id==id)return u.Disabled;return PilotEventMemory.Dead(id);}
        void CancelEasterSpeech(){_easterRescue.Release(_easter.RescueToken);_easter.RescueToken=0;_easter.Cancel();foreach(var type in new[]{RadioEventType.EasterEggChatter,RadioEventType.EasterEggControl,RadioEventType.EasterEggEvent,RadioEventType.EasterEggEmergency,RadioEventType.EasterEggIntro,RadioEventType.EasterEggLossBurst})CancelTransmissions(type);}
        bool QueueEasterTurn(EasterTurn turn,float now,RadioEventType type,int priority){
            string text,voice,followup=null;float speechSeconds=0;
            if(turn.Overwatch){if(!CasComponentLibrary.Current.RegisterStandalone(turn.Key,out text))return false;voice=PocketTtsClient.OverlordVoiceId;type=type==RadioEventType.EasterEggEmergency?type:RadioEventType.EasterEggControl;if(turn.Key=="easter/lawnmower-ack"&&_easter.HumanLawnmower)followup="easter/lawnmower-extra-01";}
            else{if(!RecordedRadioLibrary.Current.TryPick(_easter.Voice,turn.Key,null,out var line))return false;text=line.Text;speechSeconds=line.Seconds;if(_easter.Character=="lawnmower"){followup=EasterConversation.LawnmowerFollowup(line.File);if(turn.Key=="easter_intro")_easter.HumanLawnmower=System.IO.Path.GetFileName(line.File).StartsWith("LM-THOMAS-",StringComparison.Ordinal);}int music=_easter.Character=="lawnmower"&&_easter.RadioFound?(int)Math.Min(86400000,Math.Max(0,now-_easter.RadioFoundAt)*1000d):-1;voice=VoicePoolPolicy.Prefix+RecordedRadioLibrary.Current.BindSelected(line,music);}
            int mission=_easter.Mission,version=_easter.Generation,step=_easter.Step;uint id=_easter.Aircraft;
            GroundSpeechPlayback.Plan(id,text,new GroundSpeechReceipt{Valid=()=>_easter.Mission==mission&&_easter.Aircraft==id&&_easter.Generation==version&&EasterAlive()&&!_easter.Exited&&(_easter.Scene==4||_easter.Scene==6||!EasterGrounded())&&(_easter.Scene!=6||_easterRescue.Ready(_easter.RescueToken)&&_easterSnapshot.Time<=_easter.RescueUntil),ConfirmedDestroyed=turn.Overwatch?(Func<bool>)null:()=>_easter.Mission==mission&&EasterDestroyed(id),SilentOnDestroyed=true,FinishOnCancel=turn.Overwatch,
                OnFinished=()=>{if(_easter.Generation!=version||_easter.Step!=step||!EasterAlive())return;_easter.Pending=false;_easter.LastCall=_easterSnapshot.Time;if(turn.Key=="easter_intro")_easter.IntroHeard=true;if(turn.Key=="easter_find_radio"){_easter.RadioFound=true;_easter.RadioFoundAt=_easterSnapshot.Time;}_easter.Step++;
                    if(_easter.Step>=_easter.Plan.Count){if(_easter.Scene==0)_easter.OpeningComplete=true;int scene=_easter.Scene;if(scene==6){_easterRescue.Finished(_easter.RescueToken,_easterSnapshot.Time);_easter.RescueToken=0;}_easter.Plan.Clear();_easter.Step=0;_easter.NextTurn=_easterSnapshot.Time+(scene==3?1.5f:_config.EasterEggTalkIntervalSeconds.Value+_easterRandom.Next(0,11));}
                    else _easter.NextTurn=_easterSnapshot.Time+.5f;
                }});
            bool queued=QueueText(turn.Overwatch?RadioRole.Awacs:RadioRole.Game,type,text,now,priority,Math.Max(8,speechSeconds+1),0,false,duplicateWindowSeconds:0,subjectId:id,bypassStartupHold:true,recordedVoice:voice);
            if(queued){if(followup!=null&&CasComponentLibrary.Current.RegisterStandalone(followup,out _))EasterConversation.AddFollowup(_easter.Plan,_easter.Step,followup);_easter.Pending=true;_easter.PendingUntil=now+Math.Max(24,speechSeconds+12);if(turn.Key=="easter_intro")_easter.IntroQueued=true;if(turn.Overwatch&&_easter.Scene==0)_easter.Acknowledged=true;}
            return queued;
        }
        void QueueEasterFinal(float now)
        {
            if (_easter.FinalCallQueued || !EasterEggAudio.TryFinalLine(_easter.Character, out var line)) return;
            CancelEasterSpeech();
            _easter.PanicRemaining = 0;
            _easter.DeferredThreat = null;
            int generation = _easter.Generation;
            uint id = _easter.Aircraft;
            float expires = now + 8;
            bool Current() => _easter.Aircraft == id && _easter.Generation == generation && _easter.SameMission(_easterSnapshot);
            GroundSpeechPlayback.Plan(id, line.Text, new GroundSpeechReceipt
            {
                SpeakerStation = _easter.Callsign,
                SharedSpeaker = _easter.Callsign,
                FinishOnCancel = true,
                SilentOnDestroyed = true,
                Valid = () => Current() && _easterSnapshot.Time < expires,
                CompletionValid = Current,
                OnFinished = () => _easter.FinalCallUntil = _easterSnapshot.Time + .2f,
            });
            if (!QueueText(RadioRole.Game, RadioEventType.EasterEggFinalCall, line.Text, now, 97, line.Seconds, 0, false,
                duplicateWindowSeconds: 0, subjectId: id, bypassStartupHold: true, recordedVoice: line.Voice)) return;
            _easter.FinalCallQueued = true;
            _easter.FinalCallUntil = expires + line.Seconds + .5f;
        }

        const float EasterLossBurstWindow=12f;

        void QueueEasterLossBurst(Snapshot s){
            int generation=_easter.Generation;
            uint id=_easter.Aircraft;
            float deadline=s.Time+EasterLossBurstWindow;
            string text="[Explosion. Transmission cuts out.]";
            GroundSpeechPlayback.Plan(id,text,new GroundSpeechReceipt{
                SpeakerStation=_easter.Callsign,SharedSpeaker=_easter.Callsign,SilentOnDestroyed=true,
                Valid=()=>_easter.Generation==generation&&_easter.Aircraft==id&&_easter.SameMission(_easterSnapshot)
                    &&_easterSnapshot.Time<deadline&&EasterDestroyed(id),
                OnFinished=()=>_easter.LossDue=_easterSnapshot.Time+.5f
            });
            string voice=_easter.Character=="papi"?TerminalRadioBurst.PapiCameoVoice:TerminalRadioBurst.CameoVoice;
            if(QueueText(RadioRole.Game,RadioEventType.EasterEggLossBurst,text,s.Time,88,1.9f,0,false,
                duplicateWindowSeconds:0,subjectId:id,bypassStartupHold:true,recordedVoice:voice))
                _easter.LossDue=deadline;
        }

        void UpdateEasterLoss(Snapshot s,bool airborne){
            if(float.IsPositiveInfinity(_easter.LossSeenAt))_easter.LossSeenAt=s.Time;
            if(float.IsPositiveInfinity(_easter.LossDue)){
                if(!_easter.WasGrounded)QueueEasterFinal(s.Time);
                if(s.Time<_easter.FinalCallUntil||(!_easter.Exited&&airborne&&s.Time-_easter.LossSeenAt<8))return;
                _easter.LossDue=s.Time+3;
                if(!_easter.Exited)QueueEasterLossBurst(s);
            }
            if(_easter.LossQueued||s.Time<_easter.LossDue)return;
            if(!CasComponentLibrary.Current.RegisterStandalone("easter/"+_easter.Character+"-lost",out var text))return;
            int mission=_easter.Mission;uint id=_easter.Aircraft;
            GroundSpeechPlayback.Plan(id,text,new GroundSpeechReceipt{SilentOnDestroyed=true,FinishOnCancel=true,Valid=()=>_easter.Mission==mission&&_easter.Aircraft==id&&_easterSnapshot!=null&&_easterSnapshot.InMission&&EasterDestroyed(id)});
            _easter.LossQueued=QueueText(RadioRole.Awacs,RadioEventType.EasterEggControl,text,s.Time,60,7,0,false,duplicateWindowSeconds:0,subjectId:id,bypassStartupHold:true,recordedVoice:PocketTtsClient.OverlordVoiceId);
        }
        bool TryEasterEggEvent(Snapshot s,RadioEvent evt){
            if(!_config.BattlefieldChatter.Value||_easter.Aircraft==0||evt.SubjectId!=_easter.Aircraft||MultiplayerRadio.ClientSynchronized||!EasterAlive())return false;
            _easterSnapshot=s;string key=null;bool emergency=false;
            if(evt.Type==RadioEventType.FriendlyPilotEvent&&evt.PilotRank==4){
                _easter.Exited=true;QueueEasterFinal(s.Time);return true;
            }
            if(_easter.FinalCallQueued&&s.Time<_easter.FinalCallUntil)return true;
            if(!_easter.IntroHeard){
                if(evt.Type==RadioEventType.FriendlyPilotEvent||evt.Type==RadioEventType.FriendlyDefensiveCall){
                    if(!_easter.DeferredThreat.HasValue||s.Time>_easter.DeferredThreatUntil||evt.PilotRank>=_easter.DeferredThreat.Value.PilotRank){
                        _easter.DeferredThreat=evt;
                        _easter.DeferredThreatUntil=s.Time+18;
                    }
                    return true;
                }
                if(evt.Type==RadioEventType.FriendlyWeaponCall||evt.Type==RadioEventType.FriendlyPilotRtb)return true;
            }
            bool reactionPending=_easter.Scene==2&&_easter.Plan.Count>0;
            if(evt.Type==RadioEventType.FriendlyPilotEvent){
                if(evt.PilotRank<_easter.DamageRank&&_easter.PanicRemaining>0)return true;
                _easter.DamageRank=Math.Max(_easter.DamageRank,evt.PilotRank);_easterRescue.Severity(evt.PilotRank);emergency=evt.PilotRank>=3;key=emergency?"easter_critical":"easter_damage";
            }else if(evt.Type==RadioEventType.FriendlyDefensiveCall){if(reactionPending||s.Time-_easter.LastDefensive<8)return true;_easter.LastDefensive=s.Time;key="easter_defensive";}
            else if(evt.Type==RadioEventType.FriendlyWeaponCall){if(reactionPending||!_easter.OpeningComplete)return true;if(_easter.Character=="lawnmower"&&!EasterConversation.MissileRelease(evt.Text))return true;if(s.Time-_easter.LastWeapon<6||_easter.PanicRemaining>0)return true;_easter.LastWeapon=s.Time;key=_easter.Character=="papi"&&SpeechText.Normalize(RadioText.FormatPlayerWeaponCall(evt.Text))=="rifle"?"easter_rifle":"easter_weapon";}
            else if(evt.Type==RadioEventType.FriendlyPilotRtb){if(reactionPending)return true;key="easter_rtb";}
            else return false;
            if(!RecordedRadioLibrary.Current.Has(_easter.Voice,key))return true;
            if(!emergency&&_easter.Scene==3&&(_easter.Pending||_easter.Plan.Count>0))return true;
            CancelEasterSpeech();
            if(emergency){_easter.PanicRemaining=_easter.Character=="solo"?1:2;_easter.Start(EasterConversation.Critical(_easter.Character),3,s.Time);}
            else _easter.Start(new List<EasterTurn>{new EasterTurn(key)},2,s.Time);
            QueueEasterTurn(_easter.Plan[0],s.Time,emergency?RadioEventType.EasterEggEmergency:RadioEventType.EasterEggEvent,emergency?85:50);return true;
        }
    }
}
