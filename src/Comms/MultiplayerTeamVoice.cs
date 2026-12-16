using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Mirage;
using Overwatch.Audio;
using Overwatch.Game;
using UnityEngine;
using NativePlayer = NuclearOption.Networking.Player;

namespace Overwatch.Comms
{
    internal static partial class MultiplayerRadio
    {
        internal const string VoiceHello = "OVERWATCH radio: team voice check.";
        internal const string VoiceReady = "OVERWATCH-TEAM-VOICE-READY";
        static readonly Dictionary<INetworkPlayer, VoicePeer> VoicePeers = new Dictionary<INetworkPlayer, VoicePeer>();
        static readonly MpVoiceFloor VoiceFloor = new MpVoiceFloor();
        static NativePlayer _voiceHost;
        static ulong _voiceNonce, _voiceEpoch;
        static int _voiceFaction;
        static int _voiceHelloAttempts;
        static float _nextVoiceHello, _nextVoiceHeartbeat, _lastVoiceHeartbeat;

        sealed class VoicePeer
        {
            internal readonly uint Owner;
            internal readonly int Faction;
            internal readonly ulong Epoch;

            internal VoicePeer(uint owner, int faction, ulong epoch)
            {
                Owner = owner;
                Faction = faction;
                Epoch = epoch;
            }
        }

        static bool VoiceConfigured => _cfg != null && _cfg.Enabled.Value && _cfg.MultiplayerSync.Value &&
            _cfg.MultiplayerVoice.Value && _manager != null;

        internal static bool PlayerVoiceEnabled => VoiceConfigured && _faction != 0 &&
            LocalVoiceFaction() == _faction &&
            (_host ? _epoch != 0 : _voiceEpoch != 0 && _voiceFaction == _faction &&
                _voiceHost != null && _voiceHost.IsHostPlayer && _manager.Client != null && _manager.Client.IsConnected);

        static int VoiceFaction(NativePlayer player) => player != null && player.HQ != null ? player.HQ.GetInstanceID() : 0;

        static int LocalVoiceFaction() => GameManager.GetLocalPlayer<NativePlayer>(out var player) ? VoiceFaction(player) : 0;

        static bool LiveVoicePeer(INetworkPlayer peer, out VoicePeer registration)
        {
            registration = null;
            if (peer == null || !peer.IsConnected || !peer.IsAuthenticated ||
                !VoicePeers.TryGetValue(peer, out var known)) return false;
            var player = Player(peer);
            if (VoiceFaction(player) != known.Faction || player.PlayerRef.PlayerId != known.Owner) return false;
            registration = known;
            return true;
        }

        // Only the game's server-side player identity can choose a voice routing group.
        internal static void DiscoverTeamVoice(INetworkPlayer peer, string request)
        {
            const int digestLength = 64;
            if (!VoiceConfigured || !_host || _epoch == 0 || peer == null || !peer.IsAuthenticated ||
                !peer.IsConnected || request.Length != digestLength + 1 + 16 || request[digestLength] != ' ' ||
                !ulong.TryParse(request.Substring(digestLength + 1), NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture, out ulong nonce) || nonce == 0) return;
            var player = Player(peer);
            int faction = VoiceFaction(player);
            if (faction == 0 || player.PlayerRef.PlayerId == 0) return;
            var chat = UnityEngine.Object.FindObjectOfType<NuclearOption.Chat.ChatManager>();
            if (chat == null || !GameManager.GetLocalPlayer<NativePlayer>(out var local) || local == null) return;
            if (!string.Equals(request.Substring(0, digestLength), _packSignature, StringComparison.Ordinal))
            {
                if (!SameFaction(player))
                    chat.TargetReceiveMessage(peer, "OVERWATCH: team radio requires the same build and recordings as the host.", local, true);
                return;
            }

            var registration = new VoicePeer(player.PlayerRef.PlayerId, faction, NewEpoch());
            VoicePeers[peer] = registration;
            chat.TargetReceiveMessage(peer, VoiceReady, local, true);
            SendTeamVoicePacket(peer, registration, MpKind.VoiceWelcome, writer => writer.Write(nonce));
        }

        internal static bool TeamVoiceDiscoveryResponse(NativePlayer sender)
        {
            if (!VoiceConfigured || _host || _voiceNonce == 0 || _voiceFaction != LocalVoiceFaction() ||
                sender == null || !sender.IsHostPlayer) return false;
            _voiceHost = sender;
            return true;
        }

        static void TickTeamVoiceDiscovery(Snapshot snapshot)
        {
            if (!VoiceConfigured)
            {
                if (_voiceNonce != 0 || VoicePeers.Count != 0) ResetTeamVoice();
                return;
            }

            float now = Time.unscaledTime;
            if (_host)
            {
                if (now < _nextVoiceHeartbeat) return;
                _nextVoiceHeartbeat = now + 2;
                foreach (var peer in VoicePeers.Keys.ToArray())
                {
                    if (LiveVoicePeer(peer, out var registration))
                        SendTeamVoicePacket(peer, registration, MpKind.VoiceHeartbeat, null);
                    else
                        VoicePeers.Remove(peer);
                }
                return;
            }

            if (_voiceEpoch != 0 && (!PlayerVoiceEnabled || now - _lastVoiceHeartbeat > 12))
                ResetTeamVoiceClient();
            if (_voiceEpoch != 0 || _voiceHelloAttempts >= DiscoveryAttemptLimit || !snapshot.Player.Valid || _faction == 0 || now < _nextVoiceHello ||
                _packSignature?.Length != 64 || UnityEngine.Object.FindObjectOfType<NuclearOption.Chat.ChatManager>() == null)
                return;

            _voiceHelloAttempts++;
            _nextVoiceHello = now + 15;
            _voiceFaction = _faction;
            _voiceNonce = NewEpoch();
            NuclearOption.Chat.ChatManager.SendChatMessage(
                $"{VoiceHello} {_packSignature} {_voiceNonce.ToString("X16", CultureInfo.InvariantCulture)}", true);
        }

        static bool IsVoiceFrame(MpKind kind) => kind == MpKind.Voice || kind == MpKind.VoiceEnd;

        static bool IsTeamVoicePacket(MpKind kind) =>
            IsVoiceFrame(kind) || kind == MpKind.VoiceWelcome || kind == MpKind.VoiceHeartbeat;

        static void ReadTeamVoiceClient(MpPacket packet)
        {
            if (!VoiceConfigured || _host || _voiceHost == null || !_voiceHost.IsHostPlayer ||
                _voiceFaction == 0 || _voiceFaction != LocalVoiceFaction()) return;

            using (var reader = packet.Reader())
            {
                if (packet.Kind == MpKind.VoiceWelcome)
                {
                    if (_voiceEpoch != 0 || packet.Epoch == 0 || packet.Body.Length != sizeof(ulong) ||
                        reader.ReadUInt64() != _voiceNonce) return;
                    _voiceEpoch = packet.Epoch;
                    _voiceHelloAttempts = 0;
                    _lastVoiceHeartbeat = Time.unscaledTime;
                    return;
                }

                if (!PlayerVoiceEnabled || packet.Epoch != _voiceEpoch) return;
                if (packet.Kind == MpKind.VoiceHeartbeat && packet.Body.Length == 0)
                    _lastVoiceHeartbeat = Time.unscaledTime;
                else if (IsVoiceFrame(packet.Kind))
                    Voice.Read(packet.Kind, reader);
            }
        }

        static void SendTeamVoicePacket(INetworkPlayer peer, VoicePeer registration, MpKind kind, Action<BinaryWriter> body)
        {
            if (!LiveVoicePeer(peer, out var current) || current != registration || !(peer is NetworkPlayer native)) return;
            native.Send(TeamVoiceWire(kind, current.Epoch, body), kind == MpKind.Voice ? Channel.Unreliable : Channel.Reliable);
        }

        static OverwatchRadioWire112 TeamVoiceWire(MpKind kind, ulong epoch, Action<BinaryWriter> body)
        {
            return new OverwatchRadioWire112
            {
                Data = new MpPacket
                {
                    Kind = kind,
                    Epoch = epoch,
                    Serial = ++_serial,
                    Body = body == null ? null : MpPacket.Data(body),
                }.Encode(),
            };
        }

        internal static void SendVoice(MpKind kind, Action<BinaryWriter> body)
        {
            if (!PlayerVoiceEnabled || !IsVoiceFrame(kind)) return;
            if (!_host)
            {
                _manager.Client.Send(TeamVoiceWire(kind, _voiceEpoch, body),
                    kind == MpKind.Voice ? Channel.Unreliable : Channel.Reliable);
                return;
            }

            using (var reader = new BinaryReader(new MemoryStream(MpPacket.Data(body))))
                RelayTeamVoice(null, LocalId, _faction, kind, reader);
        }

        static void ReadTeamVoiceServer(INetworkPlayer peer, MpPacket packet)
        {
            if (!IsVoiceFrame(packet.Kind) || !VoiceConfigured || !_host || _epoch == 0 ||
                !LiveVoicePeer(peer, out var sender) || packet.Epoch != sender.Epoch) return;
            using (var reader = packet.Reader())
                RelayTeamVoice(peer, sender.Owner, sender.Faction, packet.Kind, reader);
        }

        static void RelayTeamVoice(INetworkPlayer sender, uint owner, int faction, MpKind kind, BinaryReader reader)
        {
            var frame = MpVoiceFrame.Read(kind, reader);
            if (reader.BaseStream.Position != reader.BaseStream.Length ||
                !VoiceFloor.Admit(faction, owner, frame, Time.unscaledTime)) return;

            frame.Owner = owner;
            foreach (var peer in VoicePeers.Keys)
            {
                if (peer != sender && LiveVoicePeer(peer, out var recipient) && faction == recipient.Faction)
                    SendTeamVoicePacket(peer, recipient, kind, writer => frame.Write(writer, true));
            }
            if (sender != null && faction == LocalVoiceFaction()) Voice.Receive(frame);
        }

        static void ResetTeamVoiceClient()
        {
            _voiceHost = null;
            _voiceNonce = _voiceEpoch = 0;
            _voiceFaction = 0;
            _nextVoiceHello = _lastVoiceHeartbeat = 0;
            Voice.Reset();
        }

        static void ResetTeamVoice()
        {
            _voiceHelloAttempts = 0;
            VoicePeers.Clear();
            VoiceFloor.Reset();
            _nextVoiceHeartbeat = 0;
            ResetTeamVoiceClient();
        }
    }
}
