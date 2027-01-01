using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Overwatch.Game;
using Mirage;
namespace Overwatch.Comms {
 internal static partial class MultiplayerRadio {
  static TowerTrafficRequest _localTowerRequest;static TowerTrafficAdvice _localTowerAdvice;
  static uint _towerRequestSerial;static float _nextTowerRequest;
  static uint _towerRequestMinimum;
  static readonly Dictionary<uint,float> TowerSentAt=new Dictionary<uint,float>();
  static readonly Dictionary<uint,uint> TowerRequests=new Dictionary<uint,uint>();
  static readonly Dictionary<uint,float> TowerRequestAt=new Dictionary<uint,float>();
  internal static TowerTrafficAdvice QueryTowerTraffic(TowerTrafficRequest request){
   float now=Time.unscaledTime;
   if(!Active||Host){if(!Active)NativeTowerTraffic.Tick(now,owner=>true);request.Sequence=++_towerRequestSerial;return NativeTowerTraffic.Query(LocalId==0?uint.MaxValue:LocalId,request,now);}
   bool changed=!request.Same(_localTowerRequest);
   if(changed||now>=_nextTowerRequest){
    request.Sequence=++_towerRequestSerial;_localTowerRequest=request;_nextTowerRequest=now+.5f;
    if(changed){_localTowerAdvice=null;_towerRequestMinimum=request.Sequence;TowerSentAt.Clear();}
    // Retain recent in-flight replies across the rolling history boundary.
    // At two polls per second this covers the entire 2.5 second advice lifetime.
    TowerSentAt.Remove(unchecked(request.Sequence-16u));
    TowerSentAt[request.Sequence]=now;
    SendHost(MpKind.TowerTrafficRequest,w=>request.Write(w));
   }
   return _localTowerAdvice!=null&&_localTowerAdvice.Fresh(now)&&_localTowerAdvice.Aircraft==request.Aircraft?_localTowerAdvice:null;
  }
  internal static void ReleaseTowerTraffic(){
   NativeTowerTraffic.Release(LocalId==0?uint.MaxValue:LocalId);
   if(ClientSynchronized&&_localTowerRequest!=null){var old=_localTowerRequest;old.Release=true;old.Sequence=++_towerRequestSerial;SendHost(MpKind.TowerTrafficRequest,w=>old.Write(w));}
   _localTowerRequest=null;_localTowerAdvice=null;_nextTowerRequest=0;TowerSentAt.Clear();
  }
  static void ReadTowerTrafficRequest(INetworkPlayer peer,uint owner,BinaryReader reader){
   var request=TowerTrafficRequest.Read(reader);if(request==null)return;float now=Time.unscaledTime;
   if(TowerRequests.TryGetValue(owner,out uint seen)&&request.Sequence<=seen)return;
   if(!request.Release&&TowerRequestAt.TryGetValue(owner,out float at)&&now-at<.25f)return;
   TowerRequests[owner]=request.Sequence;TowerRequestAt[owner]=now;
   var advice=NativeTowerTraffic.Query(owner,request,now);Send(peer,MpKind.TowerTrafficAdvice,w=>advice.Write(w));
  }
  static void ReadTowerTrafficAdvice(BinaryReader reader){
   var answer=TowerTrafficAdvice.Read(reader);
   if(answer==null||_localTowerRequest==null||answer.Sequence<_towerRequestMinimum||answer.Sequence>_localTowerRequest.Sequence||answer.Aircraft!=_localTowerRequest.Aircraft||!TowerSentAt.TryGetValue(answer.Sequence,out float sent)||_localTowerAdvice!=null&&answer.Sequence<=_localTowerAdvice.Sequence)return;
   // A newer "unknown" answer must immediately invalidate a cached grant.
   // Keep its sequence as a watermark against delayed older replies.
   answer.ReceivedAt=sent;_localTowerAdvice=answer;
  }
  static void ForgetTowerPeer(uint owner){
   if(Peers.ContainsValue(owner))return;
   TowerRequests.Remove(owner);TowerRequestAt.Remove(owner);
   NativeTowerTraffic.Release(owner);
  }
  static void TickTowerTraffic(){if(!Active||Host)NativeTowerTraffic.Tick(Time.unscaledTime,owner=>owner==(LocalId==0?uint.MaxValue:LocalId)||Peers.ContainsValue(owner));}
  static void ResetTowerTraffic(){NativeTowerTraffic.Reset();_localTowerRequest=null;_localTowerAdvice=null;_towerRequestSerial=_towerRequestMinimum=0;_nextTowerRequest=0;TowerRequests.Clear();TowerRequestAt.Clear();TowerSentAt.Clear();}
 }
}
