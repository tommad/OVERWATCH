using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RadioChatter.Audio;
using RadioChatter.Game;
using Mirage;
using UnityEngine;

namespace RadioChatter.Comms
{
    // Addressed replies remain locally controlled, but their audio belongs on the shared net.
    internal sealed class MpStationReply
    {
        internal uint Origin, Sequence;
        internal RadioRole Role;
        internal RadioEventType Type;
        internal string Station, Text, Voice;
        internal string[] Components = new string[0];
        internal float Seconds;
        internal int Priority;
        internal static bool Shared(RadioRole role, RadioEventType type)
        {
            if (role == RadioRole.Awacs)
                switch (type)
                {
                    case RadioEventType.PlayerAircraftDestroyed:case RadioEventType.VoiceCommandResponse: case RadioEventType.RequestedPicture:
                    case RadioEventType.GroundSupportAcknowledged: case RadioEventType.GroundSupportCompleted:
                    case RadioEventType.GroundSupportDeclined: case RadioEventType.GroundSupportCanceled:
                    case RadioEventType.GroundSupportVector: case RadioEventType.SupportHandoff:
                    case RadioEventType.CasBriefing: case RadioEventType.CasProgress: case RadioEventType.CasSupportComplete:
                    case RadioEventType.CounterBatteryControl: case RadioEventType.PostEngagementRequest:
                    case RadioEventType.PostEngagementReport: case RadioEventType.PostEngagementAck:
                    case RadioEventType.LostContactCheck: case RadioEventType.NavalReply:case RadioEventType.FriendlyFireControl: return true;
                    default: return false;
                }
            if (role == RadioRole.Game)
                return type == RadioEventType.GroundSupportAcknowledged || type == RadioEventType.GroundSupportCompleted
                    || type == RadioEventType.GroundSupportDeclined || type == RadioEventType.PostEngagementReport || type == RadioEventType.NavalReply || type == RadioEventType.NavalSupportAcknowledged;
            if (role != RadioRole.Tower) return false;
            switch (type)
            {
                case RadioEventType.TowerNuclearPanic:case RadioEventType.TowerThreatReport:case RadioEventType.TowerImpact:case RadioEventType.FriendlyFireTower:return true;
                case RadioEventType.TowerTakeoff: case RadioEventType.TowerAirborne:
                case RadioEventType.TowerSectorHandoff: case RadioEventType.TowerApproach: case RadioEventType.TowerFinal:
                case RadioEventType.TowerLanded: case RadioEventType.TowerGoAround:
                case RadioEventType.VoiceCommandResponse: return true;
                default: return false;
            }
        }
        internal void Write(BinaryWriter w, bool origin)
        {
            if (origin) w.Write(Origin);
            w.Write(Sequence); w.Write((int)Role); w.Write((int)Type);
            MpPacket.Text(w, Station, 128); MpPacket.Text(w, Text, 2048); MpPacket.Text(w, Voice, 256);
            w.Write(Seconds); w.Write(Priority); WriteComponents(w, Components);
        }
        internal static MpStationReply Read(BinaryReader r, bool origin,bool publicCalls=false)
        {
            var reply = new MpStationReply { Origin = origin ? r.ReadUInt32() : 0,
                Sequence = r.ReadUInt32(), Role = (RadioRole)r.ReadInt32(), Type = (RadioEventType)r.ReadInt32(),
                Station = MpPacket.Text(r, 128), Text = MpPacket.Text(r, 2048), Voice = MpPacket.Text(r, 256),
                Seconds = r.ReadSingle(), Priority = r.ReadInt32(), Components = ReadComponents(r) };
            return reply.Sequence == 0 || origin && reply.Origin == 0 || !Enum.IsDefined(typeof(RadioRole),reply.Role)||!Enum.IsDefined(typeof(RadioEventType),reply.Type)||!(Shared(reply.Role, reply.Type)||publicCalls&&MultiplayerRadio.Public(reply.Role,reply.Type))
                || string.IsNullOrWhiteSpace(reply.Text) || string.IsNullOrWhiteSpace(reply.Voice)
                || reply.Role == RadioRole.Tower && string.IsNullOrWhiteSpace(reply.Station)
                || float.IsNaN(reply.Seconds) || float.IsInfinity(reply.Seconds) || reply.Seconds < 0 || reply.Seconds > 90
                || reply.Priority < 0 || reply.Priority > 1000 || r.BaseStream.Position != r.BaseStream.Length ? null : reply;
        }
        internal bool Audible(bool enabled, RadioNet selected, bool monitor, string tower)
        {
            var net = RadioNetPolicy.For(Role, Type);
            return (!enabled || selected == net || monitor) && (!enabled||net!=RadioNet.Tower||string.Equals(Station, tower, StringComparison.OrdinalIgnoreCase));
        }
        internal bool AudibleNow() => Audible(RadioNetPanel.Active, RadioNetPanel.Selected,
            RadioNetPanel.IsMonitored(RadioNetPolicy.For(Role, Type)), RadioNetPanel.TowerStation);
        internal bool ObserverFor(uint local) => Origin != 0 && Origin != local;
        internal GroundSpeechReceipt ObserverReceipt() => new GroundSpeechReceipt { Observer = true, Valid = AudibleNow, SilentOnDestroyed = true };
        internal static void WriteComponents(BinaryWriter w, string[] keys)
        {
            keys = keys ?? new string[0]; if (keys.Length > 64) throw new InvalidDataException("Too many shared audio components");
            w.Write((byte)keys.Length); foreach (string key in keys) MpPacket.Text(w, key, 96);
        }
        internal static string[] ReadComponents(BinaryReader r)
        {
            int count = r.ReadByte(); if (count > 64) throw new InvalidDataException("Too many shared audio components");
            var keys = new string[count]; for (int i = 0; i < count; i++) keys[i] = MpPacket.Text(r, 96); return keys;
        }
    }

    internal sealed class MpReplyAdmission
    {
        sealed class Entry { internal uint Sequence; internal float At, Tokens; }
        readonly Dictionary<uint, Entry> _owners = new Dictionary<uint, Entry>();
        internal bool Admit(uint owner, uint sequence, float now)
        {
            if (owner == 0 || sequence == 0) return false;
            if (!_owners.TryGetValue(owner, out var entry))
            {
                if (_owners.Count >= 64) return false;
                _owners[owner] = new Entry { Sequence = sequence, At = now, Tokens = 5 }; return true;
            }
            if (sequence <= entry.Sequence) return false;
            entry.Tokens = Math.Min(6, entry.Tokens + Math.Max(0, now - entry.At) * 4);
            entry.At = now;
            if (entry.Tokens < 1) return false;
            entry.Tokens--; entry.Sequence = sequence; return true;
        }
        internal void Reset() => _owners.Clear();
    }

    internal static partial class MultiplayerRadio
    {
        static uint _stationReplySequence;
        static readonly MpReplyAdmission StationReplyAdmission = new MpReplyAdmission();
        static bool ShareStationReply(RadioRole role, RadioEventType type, string text, string voice, float seconds, int priority)
        {
            if (!MpStationReply.Shared(role, type)) return false;
            var reply = new MpStationReply { Origin = LocalId, Sequence = ++_stationReplySequence, Role = role, Type = type,
                Station = role == RadioRole.Tower ? ProductionCast.Current.TowerStation ?? RadioNetPanel.TowerStation : "Overwatch",
                Text = text, Voice = voice, Seconds = seconds, Priority = priority,
                Components = Speech.CasComponentLibrary.Current.ExportPlan(text) };
            if (_host) RelayStationReply(null, reply.Origin, reply);
            else SendHost(MpKind.StationReply, w => reply.Write(w, false));
            return true;
        }
        static void RelayStationReply(INetworkPlayer sender, uint owner, MpStationReply reply)
        {
            if (reply == null || !StationReplyAdmission.Admit(owner, reply.Sequence, Time.unscaledTime)) return;
            reply.Origin = owner;
            foreach (var peer in Peers.Keys.ToArray()) if (peer != sender) Send(peer, MpKind.StationReply, w => reply.Write(w, true));
            if (reply.ObserverFor(LocalId)) _output?.TransmitObservedReply(reply);
            _log?.LogInfo("MP controller reply shared: player=" + owner + " role=" + reply.Role + " type=" + reply.Type + " station=" + reply.Station);
        }
        static void ReadStationReply(BinaryReader r)
        {
            var reply = MpStationReply.Read(r, true);
            if (reply != null && reply.ObserverFor(LocalId)) _output?.TransmitObservedReply(reply);
        }
        static void ResetStationReplies() { _stationReplySequence = 0; StationReplyAdmission.Reset(); }
    }
}
