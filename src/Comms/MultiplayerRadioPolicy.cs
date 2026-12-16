using Overwatch.Game;
namespace Overwatch.Comms {
 // Phase one is private local radio over the game's replicated world. It does
 // not claim shared task ownership, common roster numbering, or human voice relay.
 internal static class MultiplayerRadioPolicy {
  internal static GameMode MultiplayerMode(bool localPlayerKnown,bool localIsHost)=>localPlayerKnown&&localIsHost?GameMode.MultiplayerHost:GameMode.MultiplayerClient;
  internal static bool MissionMode(GameMode mode)=>mode==GameMode.SinglePlayerOrHost||mode==GameMode.MultiplayerHost||mode==GameMode.MultiplayerClient||mode==GameMode.Editor;
  internal static bool ClientAllowed(GameMode mode,bool enabled)=>mode!=GameMode.MultiplayerClient||enabled;
  internal static bool HumanAircraft(bool nativeLocal,bool hasHumanPilot)=>nativeLocal||hasHumanPilot;
  internal static uint UnitId(bool multiplayer,uint persistent,int localInstance)=>persistent!=0?persistent:multiplayer?0:unchecked((uint)localInstance);
  internal static bool VoiceScope(RadioEvent evt,Snapshot snapshot)=>
   evt.PlayerAircraftInstanceId != 0 && evt.SourceMissionInstanceId != 0 && evt.SourceFactionInstanceId != 0 &&
   evt.PlayerAircraftInstanceId == snapshot.Player.AircraftInstanceId &&
   evt.SourceMissionInstanceId == snapshot.MissionInstanceId &&
   evt.SourceFactionInstanceId == snapshot.LocalFactionInstanceId;
 }
 internal sealed class RadioSessionEpoch {
  bool _known;int _mission,_faction;GameMode _mode;float _time;
  internal bool Observe(Snapshot snapshot){
   bool reset=_known&&(_mode!=snapshot.Mode||_mission!=0&&snapshot.MissionInstanceId!=0&&_mission!=snapshot.MissionInstanceId||_faction!=0&&snapshot.LocalFactionInstanceId!=0&&_faction!=snapshot.LocalFactionInstanceId||snapshot.Time+1f<_time);
   _known=true;_mode=snapshot.Mode;_time=snapshot.Time;
   if(snapshot.MissionInstanceId!=0)_mission=snapshot.MissionInstanceId;
   if(snapshot.LocalFactionInstanceId!=0)_faction=snapshot.LocalFactionInstanceId;
   return reset;
  }
  internal void Reset(){_known=false;_mission=_faction=0;_time=0;}
 }
}
