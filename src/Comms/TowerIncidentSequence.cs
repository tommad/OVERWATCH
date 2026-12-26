using System;
namespace Overwatch.Comms {
 internal sealed class TowerIncidentFact {
  internal int AirbaseId,LossSerial;internal uint TowerId;internal string Name;
  internal bool Known,Offline,Friendly,FriendlyAtLoss,NuclearLoss;internal float LastInbound=-999,LastLoss=-999;internal Overwatch.Game.GPos Position;
  internal float LastHit=-999;
  internal uint LastProjectile;
  internal int HitSerial;
  internal bool Hit(uint tower,uint missile,float now){
   if(!Known||!Friendly||Offline||TowerId==0||tower!=TowerId||missile==0)return false;
   if(now-LastHit<1.5f||missile==LastProjectile&&now-LastHit<10f)return false;
   LastHit=now;LastProjectile=missile;HitSerial++;LastInbound=-999;return true;
  }
  internal void Observe(bool alive){
   if(Known&&!Offline&&!alive)ConfirmLoss(0);
   if(alive&&Offline){LastHit=LastInbound=-999;LastProjectile=0;}
   Known=true;Offline=!alive;if(alive){NuclearLoss=false;FriendlyAtLoss=false;}
  }
  internal bool ConfirmStrike(float now,bool nuclear){
   if(Offline&&Known)return false;
   NuclearLoss=nuclear;ConfirmLoss(now);return true;
  }
  internal void ConfirmLoss(float now){if(Offline&&Known)return;FriendlyAtLoss=Friendly;Known=true;Offline=true;LossSerial++;LastLoss=now;}
 }
 // Diagnostics only. Each tower advances using its own playback receipt.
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
