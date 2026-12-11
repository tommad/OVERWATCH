using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using RadioChatter.Game;
using NativePlayer=NuclearOption.Networking.Player;
namespace RadioChatter.Comms
{
    internal static partial class MultiplayerRadio
    {
        static readonly HashSet<int> DeliveredSlots=new HashSet<int>();static bool _deliveryRequested;static float _nextIdentityScan;
        static PlayerCallsignRoster _playerCallsigns=new PlayerCallsignRoster();
        static void BeginPlayerIdentity(bool host)
        {
            if(!host){PlayerRadioIdentity.AwaitHost();return;}
            NativePlayer local;
            if(GameManager.GetLocalPlayer<NativePlayer>(out local)&&local!=null){_playerCallsigns.Assign(LocalId,local.SteamID,true);PlayerRadioIdentity.Assign(1);}
        }
        static void ReserveJoinOrder(bool force=false){
            if(!_host||(!force&&Time.unscaledTime<_nextIdentityScan))return;_nextIdentityScan=Time.unscaledTime+1;
            // Use the native server join index, independently of radio discovery order.
            foreach(var peer in _manager.GamePlayers.Where(p=>p!=null).OrderBy(p=>p.PlayerIndex).ThenBy(p=>p.PlayerRef.PlayerId))if(SameFaction(peer))_playerCallsigns.Assign(peer.PlayerRef.PlayerId,peer.SteamID,peer.PlayerRef.PlayerId==LocalId);
        }
        static int AssignPeerIdentity(NativePlayer peer){ReserveJoinOrder(true);return _playerCallsigns.Assign(peer.PlayerRef.PlayerId,peer.SteamID);}
        internal static string CallsignForPlayer(NativePlayer player){
            if(player==null)return null;
            if(Active){if(_host)ReserveJoinOrder(true);return _playerCallsigns.Name(player.PlayerRef.PlayerId);}
            NativePlayer local;return GameManager.GetLocalPlayer<NativePlayer>(out local)&&local==player?(_cfg?.EffectivePlayerCallsign??Plugin.Cfg?.EffectivePlayerCallsign):null;
        }
        internal static void RequestClearanceDelivery(){
            if(!Active||PlayerRadioIdentity.Waiting)return;_deliveryRequested=true;
            if(_host){DeliveredSlots.Add(PlayerCallsignRoster.SlotFor(PlayerRadioIdentity.Assigned));CompleteClearanceDelivery();}
            else SendHost(MpKind.ClearanceDelivery,w=>{});
        }
        static void CompleteClearanceDelivery(){if(!_deliveryRequested)return;_deliveryRequested=false;PlayerRadioIdentity.Deliver();_director?.QueuePlayerClearance();}
        static void GrantClearanceDelivery(Mirage.INetworkPlayer peer){var player=Player(peer);if(player==null)return;int slot=AssignPeerIdentity(player);if(slot<1)return;DeliveredSlots.Add(slot);Send(peer,MpKind.ClearanceDelivery,w=>w.Write((byte)slot));}
        static void SendPlayerIdentities(Mirage.INetworkPlayer peer)=>Send(peer,MpKind.PlayerIdentity,w=>_playerCallsigns.Write(w));
        static void ReadPlayerIdentities(BinaryReader r)
        {
            var next=new PlayerCallsignRoster();
            if(!next.Read(r)||_hostPlayer==null||!next.Players.TryGetValue(_hostPlayer.PlayerRef.PlayerId,out int host)||host!=1||!next.Players.TryGetValue(LocalId,out int slot))return;
            _playerCallsigns=next;PlayerRadioIdentity.Assign(slot);
        }
        static void ResetPlayerIdentities(){_playerCallsigns.Reset();PlayerRadioIdentity.Reset();DeliveredSlots.Clear();_deliveryRequested=false;_nextIdentityScan=0;}
    }
}
