using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Mirage;
using NuclearOption.Networking;
using Overwatch.Audio;
using Overwatch.Game;
using UnityEngine;

namespace Mirage
{
    internal enum Channel { Unreliable, Reliable }
    internal interface INetworkPlayer { bool IsConnected { get; } bool IsAuthenticated { get; } }
    internal sealed class NetworkPlayer : INetworkPlayer
    {
        public bool IsConnected { get; set; } = true;
        public bool IsAuthenticated { get; set; } = true;
        internal Player Player;
        internal readonly List<byte[]> Sent = new List<byte[]>();
        internal void Send(Overwatch.Comms.OverwatchRadioWire112 wire, Channel channel) => Sent.Add(wire.Data);
    }
}

namespace NuclearOption.Networking
{
    internal sealed class Faction
    {
        readonly int _id;
        internal Faction(int id) { _id = id; }
        internal int GetInstanceID() => _id;
    }
    internal sealed class Player
    {
        internal Faction HQ;
        internal bool IsHostPlayer;
        internal (uint PlayerId, int Index) PlayerRef;
    }
}

namespace NuclearOption.Chat
{
    internal sealed class ChatManager
    {
        internal static string LastDiscovery;
        internal void TargetReceiveMessage(INetworkPlayer peer, string message, Player sender, bool allChat) { }
        internal static void SendChatMessage(string message, bool allChat) => LastDiscovery = message;
    }
}

namespace UnityEngine
{
    internal static class Object
    {
        internal static T FindObjectOfType<T>() where T : new() => new T();
    }
    internal static class Time { internal static float unscaledTime; }
}

namespace Overwatch.Game
{
    internal sealed class Snapshot { internal readonly Pilot Player = new Pilot(); }
    internal sealed class Pilot { internal bool Valid = true; }
    internal static class GameManager
    {
        internal static Player Local;
        internal static bool GetLocalPlayer<T>(out T player) where T : class
        {
            player = Local as T;
            return player != null;
        }
    }
}

namespace Overwatch.Audio
{
    internal sealed class TestPlayback
    {
        internal readonly List<MpVoiceFrame> Received = new List<MpVoiceFrame>();
        internal void Receive(MpVoiceFrame frame) => Received.Add(frame);
        internal void Read(Overwatch.Comms.MpKind kind, BinaryReader reader) =>
            Receive(MpVoiceFrame.Read(kind, reader, true));
        internal void Reset() => Received.Clear();
    }
}

namespace Overwatch.Comms
{
    internal enum RadioNet : byte { Auto, Command, Tactical, Air, Tower }
    internal struct OverwatchRadioWire112 { internal byte[] Data; }
    internal static partial class MultiplayerRadio
    {
        // Stand-ins for the native player, clock and Mirage transport. The candidate
        // supplies the discovery, packet codec, host relay and client receive paths.
        sealed class Setting { internal bool Value = true; }
        sealed class Settings
        {
            internal readonly Setting Enabled = new Setting(), MultiplayerSync = new Setting(), MultiplayerVoice = new Setting();
        }
        sealed class Manager { internal readonly NetworkPlayer Client = new NetworkPlayer(); }
        static readonly Settings _cfg = new Settings();
        static readonly Manager _manager = new Manager();
        static readonly TestPlayback Voice = new TestPlayback();
        static readonly string _packSignature = new string('a', 64);
        static ulong _epoch = 1, _token = 100;
        static uint _serial;
        static bool _host = true;
        static int _faction = 1;
        static uint LocalId => GameManager.Local.PlayerRef.PlayerId;
        static ulong NewEpoch() => ++_token;
        static Player Player(INetworkPlayer peer) => ((NetworkPlayer)peer).Player;
        static bool SameFaction(Player player) => ReferenceEquals(player.HQ, GameManager.Local.HQ);

        static int _checks;
        private const int DiscoveryAttemptLimit = 2;
        static void Check(bool expected, string title)
        {
            if (!expected) throw new Exception(title);
            _checks++;
            Console.WriteLine("PASS " + title);
        }

        static string Join(ulong nonce, string signature = null) =>
            (signature ?? _packSignature) + " " + nonce.ToString("X16", CultureInfo.InvariantCulture);

        static NetworkPlayer Peer(Faction faction, uint id) =>
            new NetworkPlayer { Player = new Player { HQ = faction, PlayerRef = (id, (int)id) } };

        static MpPacket Packet(byte[] bytes)
        {
            if (!MpPacket.TryRead(bytes, out var packet)) throw new InvalidDataException();
            return packet;
        }

        static MpPacket Frame(ulong epoch, uint burst, uint sequence = 1, MpKind kind = MpKind.Voice)
        {
            var samples = kind == MpKind.Voice ? new byte[] { 0x80 } : new byte[0];
            var frame = new MpVoiceFrame { Burst = burst, Sequence = sequence, Net = RadioNet.Air, Samples = samples };
            return new MpPacket { Kind = kind, Epoch = epoch, Body = MpPacket.Data(w => frame.Write(w, false)) };
        }

        static (ulong playerToken, uint sender) LastVoice(NetworkPlayer peer)
        {
            var packet = Packet(peer.Sent[peer.Sent.Count - 1]);
            using (var reader = packet.Reader()) return (packet.Epoch, MpVoiceFrame.Read(packet.Kind, reader, true).Owner);
        }

        public static void Run()
        {
            var pala = new Faction(1);
            var bdf = new Faction(2);
            var host = Peer(pala, 1).Player;
            host.IsHostPlayer = true;
            GameManager.Local = host;
            var palaWingman = Peer(pala, 2);
            var bdfLead = Peer(bdf, 3);
            var bdfWingman = Peer(bdf, 4);
            var spectator = Peer(null, 5);
            var oldBuild = Peer(bdf, 6);
            var unauthenticated = Peer(bdf, 7);
            unauthenticated.IsAuthenticated = false;
            DiscoverTeamVoice(spectator, Join(51));
            DiscoverTeamVoice(oldBuild, Join(52, new string('b', 64)));
            DiscoverTeamVoice(unauthenticated, Join(53));
            Check(VoicePeers.Count == 0, "No voice membership for unassigned, mismatched or unauthenticated peers");
            DiscoverTeamVoice(palaWingman, Join(21));
            DiscoverTeamVoice(bdfLead, Join(31));
            DiscoverTeamVoice(bdfWingman, Join(41));
            Check(VoicePeers.Count == 3 && VoicePeers[bdfLead].Faction == 2, "Both factions can join voice");
            ulong palaToken = Packet(palaWingman.Sent[0]).Epoch;
            ulong leadToken = Packet(bdfLead.Sent[0]).Epoch;
            ulong wingToken = Packet(bdfWingman.Sent[0]).Epoch;
            Check(palaToken != leadToken && leadToken != wingToken, "Each connection receives a distinct voice session");

            Time.unscaledTime = 10;
            ReadTeamVoiceServer(palaWingman, Frame(palaToken, 1));
            ReadTeamVoiceServer(bdfLead, Frame(leadToken, 1));
            Check(Voice.Received.Count == 1 && Voice.Received[0].Owner == 2,
                "PALA host hears only PALA while both sides use Air-to-Air simultaneously");
            Check(LastVoice(bdfWingman) == (wingToken, 3u) && bdfLead.Sent.Count == 1 && palaWingman.Sent.Count == 1,
                "BDF voice reaches its teammate only, using the recipient session");
            ReadTeamVoiceServer(bdfWingman, Frame(wingToken, 1));
            Check(bdfLead.Sent.Count == 1, "One speaker at a time on the same team and net");

            ReadTeamVoiceServer(bdfLead, Frame(leadToken, 1, 2, MpKind.VoiceEnd));
            ReadTeamVoiceServer(palaWingman, Frame(palaToken, 1, 2, MpKind.VoiceEnd));
            Time.unscaledTime = 11;
            ReadTeamVoiceServer(bdfWingman, Frame(wingToken, 2));
            Check(LastVoice(bdfLead) == (leadToken, 4u), "The other BDF player can answer");
            SendVoice(MpKind.Voice, writer => writer.Write(Frame(0, 9).Body));
            Check(LastVoice(palaWingman) == (palaToken, 1u), "Host can answer on PALA without forwarding to BDF");
            Check(bdfWingman.Sent.Count == 3, "Host voice did not reach the BDF wingman");

            Time.unscaledTime = 12;
            bdfLead.Player.HQ = pala;
            int bdfFrames = bdfWingman.Sent.Count;
            int heard = Voice.Received.Count;
            ReadTeamVoiceServer(bdfLead, Frame(leadToken, 5));
            Check(Voice.Received.Count == heard && bdfWingman.Sent.Count == bdfFrames,
                "Frames from a switched player's old registration are dropped");
            int leadFrames = bdfLead.Sent.Count;
            ReadTeamVoiceServer(bdfWingman, Frame(wingToken, 5));
            Check(bdfLead.Sent.Count == leadFrames, "A switched player stops receiving its old team immediately");
            DiscoverTeamVoice(bdfLead, Join(33));
            ulong switchedToken = Packet(bdfLead.Sent[leadFrames]).Epoch;
            Check(switchedToken != leadToken && VoicePeers[bdfLead].Faction == 1, "Rediscovery binds the new team to a new token");
            ReadTeamVoiceServer(bdfLead, Frame(leadToken, 6));
            Check(Voice.Received.Count == heard, "Old in-flight packets remain invalid after rediscovery");
            ReadTeamVoiceServer(bdfLead, Frame(switchedToken, 6));
            Check(LastVoice(palaWingman) == (palaToken, 3u) && Voice.Received.Count == heard + 1,
                "After rediscovery the switched player reaches its new team");

            bdfWingman.IsConnected = false;
            TickTeamVoiceDiscovery(new Snapshot());
            Check(!VoicePeers.ContainsKey(bdfWingman), "A disconnect clears the old registration");
            bdfWingman = Peer(bdf, 4);
            DiscoverTeamVoice(bdfWingman, Join(42));
            Check(VoicePeers[bdfWingman].Epoch != wingToken, "A reconnect receives a new session token");

            ResetTeamVoice();
            host.HQ = null;
            _faction = 0;
            bdfLead.Player.HQ = bdf;
            DiscoverTeamVoice(bdfLead, Join(34));
            DiscoverTeamVoice(bdfWingman, Join(43));
            ReadTeamVoiceServer(bdfLead, Frame(VoicePeers[bdfLead].Epoch, 10));
            Check(LastVoice(bdfWingman).sender == 3u && Voice.Received.Count == 0 && !PlayerVoiceEnabled,
                "A spectator host with a native player identity relays teammate voice without hearing it locally");

            // Simulate the same binary as an opposing client receiving from the native host connection.
            ResetTeamVoice();
            _host = false;
            _faction = 2;
            GameManager.Local = bdfWingman.Player;
            TickTeamVoiceDiscovery(new Snapshot());
            Check(NuclearOption.Chat.ChatManager.LastDiscovery.StartsWith(VoiceHello + " "),
                "The opposing client starts voice discovery without shared co-op state");
            Check(!TeamVoiceDiscoveryResponse(palaWingman.Player) && TeamVoiceDiscoveryResponse(host),
                "The client trusts voice discovery from the game host only");
            ReadTeamVoiceClient(new MpPacket { Kind = MpKind.VoiceWelcome, Epoch = 90, Body = BitConverter.GetBytes(_voiceNonce + 1) });
            Check(!PlayerVoiceEnabled, "A welcome for an old discovery request cannot enable voice");
            ReadTeamVoiceClient(new MpPacket { Kind = MpKind.VoiceWelcome, Epoch = 91, Body = BitConverter.GetBytes(_voiceNonce) });
            Check(PlayerVoiceEnabled, "An opposing client can enable PTT from its voice welcome alone");
            var forwarded = new MpVoiceFrame { Owner = 3, Burst = 1, Sequence = 1, Net = RadioNet.Air, Samples = new byte[1] };
            byte[] body = MpPacket.Data(w => forwarded.Write(w, true));
            ReadTeamVoiceClient(new MpPacket { Kind = MpKind.Voice, Epoch = 90, Body = body });
            Check(Voice.Received.Count == 0, "Client discards relayed frames for a stale token");
            ReadTeamVoiceClient(new MpPacket { Kind = MpKind.Voice, Epoch = 91, Body = body });
            Check(Voice.Received.Count == 1 && Voice.Received[0].Owner == 3, "Client plays the host's matching teammate frame");
            GameManager.Local.HQ = pala;
            ReadTeamVoiceClient(new MpPacket { Kind = MpKind.Voice, Epoch = 91, Body = body });
            Check(!PlayerVoiceEnabled && Voice.Received.Count == 1, "Client rejects old-team traffic as soon as its faction changes");
            ResetTeamVoice();
            TickTeamVoiceDiscovery(new Snapshot());
            Check(_voiceHelloAttempts == 1, "First discovery is sent");
            _nextVoiceHello = 0;
            TickTeamVoiceDiscovery(new Snapshot());
            Check(_voiceHelloAttempts == 2, "Second discovery is sent");
            _nextVoiceHello = 0;
            var previous = NuclearOption.Chat.ChatManager.LastDiscovery;
            TickTeamVoiceDiscovery(new Snapshot());
            Check(previous == NuclearOption.Chat.ChatManager.LastDiscovery && _voiceHelloAttempts == 2,
                "An unresponsive host does not receive recurring discovery messages");
            Console.WriteLine($"{_checks} checks passed");
        }
    }
}

