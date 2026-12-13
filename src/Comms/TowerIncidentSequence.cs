using System;
namespace RadioChatter.Comms {
 internal sealed class TowerIncidentFact {
  internal int AirbaseId,LossSerial;internal uint TowerId;internal string Name;
  internal bool Known,Offline,Friendly,FriendlyAtLoss,NuclearLoss;internal float LastInbound=-999,LastLoss=-999;internal RadioChatter.Game.GPos Position;
  internal void Observe(bool alive){if(Known&&!Offline&&!alive)ConfirmLoss(0);Known=true;Offline=!alive;if(alive){NuclearLoss=false;FriendlyAtLoss=false;}}
  internal void ConfirmLoss(float now){if(Offline&&Known)return;FriendlyAtLoss=Friendly;Known=true;Offline=true;LossSerial++;LastLoss=now;}
 }
 // Per-type playback receipts are safe here: the first release supports one station, Maris.
 // Main-thread only; neither worker callbacks nor wall-clock time drive the sequence.
 internal static class TowerIncidentPlayback {
  static readonly int[] State=new int[Enum.GetValues(typeof(RadioEventType)).Length];
  internal static bool IsIncident(RadioEventType t)=>t==RadioEventType.TowerThreatReport||t==RadioEventType.TowerImpact||t==RadioEventType.TowerLossCheck||t==RadioEventType.TowerLossBroadcast||t==RadioEventType.TowerCevRequest||t==RadioEventType.TowerNuclearPanic;
  internal static void Expect(RadioEventType t){State[(int)t]=0;}
  internal static void Started(RadioEventType t){if(IsIncident(t))State[(int)t]=1;}
  internal static void Finished(RadioEventType t){if(IsIncident(t))State[(int)t]=2;}
  internal static void Cancelled(RadioEventType t){if(IsIncident(t))State[(int)t]=3;}
  internal static int Status(RadioEventType t)=>State[(int)t];
  internal static void Reset(){Array.Clear(State,0,State.Length);}
 }
 internal sealed class TowerIncidentSequence {
  internal int SeenLoss,Step=-1;internal float Due,PendingSince;internal bool Waiting;
  internal RadioEventType Pending;
  internal static RadioEventType Type(int step)=>step==0?RadioEventType.TowerImpact:step<3?RadioEventType.TowerLossCheck:step==3?RadioEventType.TowerLossBroadcast:RadioEventType.TowerCevRequest;
  internal bool Observe(TowerIncidentFact f,float now){
   if(!f.Offline){Step=-1;Waiting=false;return false;}
   if(f.LossSerial<=SeenLoss)return false;
   SeenLoss=f.LossSerial;Step=0;Waiting=false;Due=now;return true;
  }
  internal bool Ready(float now)=>Step>=0&&Step<5&&!Waiting&&now>=Due;
  internal void Queued(float now){Waiting=true;Pending=Type(Step);PendingSince=now;}
  internal void Advance(float now){int prior=Step++;Waiting=false;Due=now+(prior==0?3f:prior<3?3.2f:.8f);}
  internal void Reset(){SeenLoss=0;Step=-1;Waiting=false;Due=0;}
 }
}
