using System;
using System.Collections.Generic;
using Overwatch.Game;

namespace Overwatch.Comms
{
    internal sealed partial class CommsDirector
    {
        delegate void EventRoute(CommsDirector director,Snapshot world,RadioEvent fact);
        static readonly Dictionary<RadioEventType,EventRoute> EventRoutes=CreateEventRoutes();
        static Dictionary<RadioEventType,EventRoute> CreateEventRoutes()
        {
            var routes=new Dictionary<RadioEventType,EventRoute>();
            routes.Add(RadioEventType.FriendlyFireEvidence,(d,s,e)=>d.ObserveFriendlyFire(e,s));
            routes.Add(RadioEventType.PlayerAircraftChanged,(d,s,e)=>{
                if(AircraftSessionPolicy.ShouldResetFromHudEvent(d._aircraftInstanceId,e.PlayerAircraftInstanceId,s.Player.AircraftInstanceId))d.ResetForAircraft(e.PlayerAircraftInstanceId);
            });
            routes.Add(RadioEventType.PlayerAircraftDestroyed,(d,s,e)=>d.StopAudioForPlayerDestroyed(s));
            routes.Add(RadioEventType.UnitDestroyed,(d,s,e)=>{
                if(e.SubjectId!=0)d._announcedDestroyedUnits.Add(e.SubjectId);
                d._groundSupport.HandleAttackerDestroyed(e.SubjectId);d._groundSupport.HandleMemberDestroyed(e.SubjectId,s.Time);d.CompleteAssignedTarget(e.SubjectId,s.Time);
            });
            routes.Add(RadioEventType.CriticalThreat,(d,s,e)=>d.AnnounceCriticalAttack(s,e,s.Time));
            routes.Add(RadioEventType.GroundUnitUnderAttack,(d,s,e)=>d._groundSupport.HandleGroundUnitUnderAttack(s,e,s.Time));
            routes.Add(RadioEventType.PlayerKill,(d,s,e)=>d.ObservePlayerKill(s,e));
            routes.Add(RadioEventType.MissileThreat,(d,s,e)=>{if(e.SubjectId!=0&&d._warnedMissiles.Add(e.SubjectId))d.AnnounceMissileThreat(s,e.BearingDeg,s.Time);});
            routes.Add(RadioEventType.SortieSuccessful,(d,s,e)=>{
                d._successfulAirportLanding=true;
                if(!d.UseProceduralTower(s)&&d._config.LandingCalls.Value&&!d._landedAnnounced)
                {
                    d._landedAnnounced=true;
                    d.Queue(RadioRole.Tower,RadioEventType.TowerLanded,CarrierCommsPolicy.LandedPhraseKey(d.IsCarrierHome(s)),d.CommonSlots(),s.Time,70,4,0,false);
                }
            });
            routes.Add(RadioEventType.TowerFinal,(d,s,e)=>{
                if(d.UseProceduralTower(s)||!d._config.LandingCalls.Value||d._finalAnnounced||!s.InMission||!s.Player.Valid||d.RequestDrivenComms())return;
                d._finalAnnounced=true;
                bool carrier=d.IsCarrierHome(s);
                d.Queue(RadioRole.Tower,RadioEventType.TowerFinal,CarrierCommsPolicy.FinalPhraseKey(carrier),d.LandingClearanceSlots(s,e.Text,carrier),s.Time,70,4,0,false);
            });
            foreach(var type in new[]{RadioEventType.CommandAuthorization,RadioEventType.CommandMission})routes.Add(type,(d,s,e)=>d.HandleCommandAnnouncement(s,e));
            routes.Add(RadioEventType.InGameComms,(d,s,e)=>{
                if(!d._config.InGameComms.Value||!s.InMission||!s.Player.Valid)return;
                string content=RadioText.SanitizeGameComms(e.Text);
                if(content.Length>0&&!d._startupGate.TryHoldMissionComms(s,content,s.Time))d.QueueText(RadioRole.Game,e.Type,content,s.Time,45,4,1,false);
            });
            routes.Add(RadioEventType.PlayerVoiceCommand,(d,s,e)=>d.ObservePlayerVoice(s,e));
            routes.Add(RadioEventType.TowerReadbackRequired,(d,s,e)=>{
                if(d.SpokenTowerReadbacksEnabled()&&TowerReadbackMatcher.TryCreate(e.Text,out var expected))d._readbacks.Add(expected,s.Time);
            });
            routes.Add(RadioEventType.PlayerWeaponCall,(d,s,e)=>{
                if(!d._config.PlayerWeaponCalls.Value||!s.InMission||!s.Player.Valid)return;
                string content=RadioText.FormatPlayerWeaponCall(e.Text);
                if(content.Length==0||d.SuppressHeldPlayerWeaponCall(content,s.Time))return;
                d.QueueText(RadioRole.Player,e.Type,content,s.Time,65,2.5f,.5f,false,RadioText.IsGunsCall(content)?PlayerGunsDuplicateSeconds:PlayerWeaponDuplicateSeconds);
            });
            routes.Add(RadioEventType.FriendlyWeaponCall,(d,s,e)=>{
                if(d.TryEasterEggEvent(s,e))return;
                string content=RadioText.FormatPlayerWeaponCall(e.Text);
                if(content.Length>0)d._chatter.AddCandidate(e.SubjectId,e.SubjectName,"battlefield_weapon",Slots("call",content),s.Time,2);
            });
            routes.Add(RadioEventType.FriendlyDefensiveCall,(d,s,e)=>{
                if(!d.TryEasterEggEvent(s,e))d._chatter.AddCandidate(e.SubjectId,e.SubjectName,"battlefield_defensive",Slots("missile_confirmed","true"),s.Time,3);
            });
            routes.Add(RadioEventType.FriendlyPilotEvent,(d,s,e)=>{if(!d.TryEasterEggEvent(s,e))d.QueuePilotEvent(s,e);});
            routes.Add(RadioEventType.FriendlyPilotRtb,(d,s,e)=>{if(!d.TryEasterEggEvent(s,e))d.QueuePilotRtb(s,e);});
            return routes;
        }
        void ObservePlayerKill(Snapshot world,RadioEvent fact)
        {
            _groundSupport.HandlePlayerKill(fact.SubjectId);CompleteAssignedTarget(fact.SubjectId,world.Time);
            if(!_config.SplashCalls.Value||fact.SubjectId==0||!_announcedPlayerKills.Add(fact.SubjectId))return;
            CancelVectorCalls();
            var detail=CommonSlots();detail["type"]=RadioText.SpokenUnitName(fact.SubjectName);
            Queue(RadioRole.Awacs,fact.Type,fact.SubjectIsAircraft?"awacs_splash_air":"awacs_splash_ground",detail,world.Time,60,4,15,false);
        }
        void ObservePlayerVoice(Snapshot world,RadioEvent fact)
        {
            bool available=_config.Enabled.Value&&_config.RadioCommandsAvailable&&world.InMission&&world.Player.Valid;
            bool multiplayer=MultiplayerRadioPolicy.ClientAllowed(world.Mode,_config.MultiplayerClientRadio.Value||MultiplayerRadio.ClientSynchronized);
            if(!available||!multiplayer||!MultiplayerRadioPolicy.VoiceScope(fact,world))return;
            if(fact.SourceRadioNet==RadioNet.Tower&&!string.Equals(fact.SourceStation,RadioNetPanel.TowerStation,StringComparison.OrdinalIgnoreCase))
            {_output.ShowSubtitle(RadioRole.System,"Tower station changed during recognition. Transmit again to the current station.",5);return;}
            HandleMicrophoneCommand(world,fact.Text,world.Time,fact.SourceRadioNet,fact.SourceCapturedAt,fact.SourceSelectedContact);
        }
    }
}
