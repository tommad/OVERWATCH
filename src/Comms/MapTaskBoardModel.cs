using System;
using System.Collections.Generic;
using Overwatch.Game;

namespace Overwatch.Comms
{
    internal enum MapTaskKind { Assist, Naval, CounterBattery, BrokenArrow, Mission, NavalResupply }
    internal enum MapTaskFilter { All, Help, Missions, Assigned }
    internal enum MapTaskAction { Accept, Brief, Cancel, Join }

    internal sealed class MapTaskRow
    {
        internal string Key, Callsign, Title, Description, Track, OwnerName;
        internal uint TargetId, OwnerId;
        internal uint[] TargetIds;
        internal FlightMissionRole Role;
        internal MapTaskKind Kind;
        internal GPos Position;
        internal bool HasPosition, Assigned, Awaiting, OwnedElsewhere;
        internal int Priority;
        internal float DistanceM, Age;
        internal bool OtherOwner => OwnedElsewhere;
    }

    internal sealed class MapTaskBoardState
    {
        internal readonly List<MapTaskRow> Rows = new List<MapTaskRow>();
        internal int Mission, Aircraft;
        internal uint LocalPlayer;
        internal string Player, Notice;
        internal bool CanCommand, RequestPending;
    }

    internal struct MapTaskRequest
    {
        internal int Mission, Aircraft;
        internal string Key;
        internal MapTaskAction Action;
    }

    internal static class MapTaskBoardPolicy
    {
        internal const float MaxMissionDistanceM = 80000f;
        internal const int MaxMissionRows = 32;
        internal static string Key(MapTaskKind kind, uint id) => ((int)kind).ToString() + ":" + id;
        internal static bool Finite(GPos p) => Finite(p.x) && Finite(p.y) && Finite(p.z);
        static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        internal static string Clean(string text, int limit = 110)
        {
            text = (text ?? "").Replace('<', '[').Replace('>', ']').Replace('\r', ' ').Replace('\n', ' ').Trim();
            return text.Length > limit ? text.Substring(0, Math.Max(0, limit - 3)) + "..." : text;
        }
        internal static bool Matches(MapTaskRow row, MapTaskFilter filter)
        {
            return filter == MapTaskFilter.All || filter == MapTaskFilter.Assigned && row.Assigned ||
                filter == MapTaskFilter.Missions && !IsAssist(row.Kind) ||
                filter == MapTaskFilter.Help && IsAssist(row.Kind);
        }
        internal static bool IsAssist(MapTaskKind kind) => kind == MapTaskKind.Assist || kind == MapTaskKind.Naval || kind == MapTaskKind.CounterBattery || kind == MapTaskKind.BrokenArrow;
        internal static int Compare(MapTaskRow a, MapTaskRow b)
        {
            int n = IsAssist(b.Kind).CompareTo(IsAssist(a.Kind)); if (n != 0) return n;
            n = b.Assigned.CompareTo(a.Assigned); if (n != 0) return n;
            n = b.Priority.CompareTo(a.Priority); if (n != 0) return n;
            n = a.DistanceM.CompareTo(b.DistanceM); if (n != 0) return n;
            return string.Compare(a.Key, b.Key, StringComparison.Ordinal);
        }
        internal static bool SameScope(MapTaskBoardState state, MapTaskRequest request) =>
            state != null && state.CanCommand && state.Mission == request.Mission && state.Aircraft == request.Aircraft &&
            request.Aircraft != 0 && !string.IsNullOrEmpty(request.Key) && request.Action >= MapTaskAction.Accept && request.Action <= MapTaskAction.Join;

        internal static int FreeMfdSlot(bool[] buttons, bool[] occupied)
        {
            if (buttons == null || occupied == null) return -1;
            for (int i = 0; i < buttons.Length; i++) if (buttons[i] && (i >= occupied.Length || !occupied[i])) return i;
            return -1;
        }

        internal static bool CanJoin(MapTaskRow row) => row != null && row.Kind == MapTaskKind.Mission && row.OtherOwner && !row.Awaiting;
        internal static bool CanAccept(MapTaskRow row) => row != null && !row.Assigned && !row.OtherOwner && !row.Awaiting;

        internal static FlightMissionRole SuggestedRole(UnitLifecycleInfo unit, ContactInfo contact)
        {
            if (contact.IsAircraft) return FlightMissionRole.Cap;
            if (unit.IsShip) return FlightMissionRole.MaritimeStrike;
            if (contact.IsAirDefense) return FlightMissionRole.Sead;
            if (unit.IsGroundVehicle) return FlightMissionRole.Cas;
            return FlightMissionRole.Strike;
        }

        internal static bool MissionEligible(Snapshot s, ContactInfo contact, FlightMissionRole role)
        {
            if (s == null || role == FlightMissionRole.None || contact.Id == 0 || !contact.Observed || contact.IsMissile || !Finite(contact.Position)) return false;
            UnitLifecycleInfo unit = default(UnitLifecycleInfo);
            foreach (var candidate in s.UnitLifecycles) if (candidate.Id == contact.Id) { unit = candidate; break; }
            if (unit.Id != contact.Id || unit.Disabled || unit.IsFriendly || unit.IsMissile) return false;
            if (s.Player.Valid && GPos.Distance2D(s.Player.Position, contact.Position) > MaxMissionDistanceM) return false;
            return role == FlightMissionRole.Cap ? contact.IsAircraft : role == FlightMissionRole.MaritimeStrike ? unit.IsShip :
                role == FlightMissionRole.Sead ? !contact.IsAircraft && contact.IsAirDefense :
                role == FlightMissionRole.Cas ? !contact.IsAircraft && unit.IsGroundVehicle :
                !contact.IsAircraft && (unit.IsGroundVehicle || unit.IsBuilding || unit.IsShip);
        }

        internal static bool KnownMissionTarget(Snapshot s, FlightMissionRole role, uint id)
        {
            foreach (var contact in s.Contacts) if (contact.Id == id && MissionEligible(s, contact, role)) return true;
            if (role != FlightMissionRole.Sead) return false;
            foreach (var emitter in s.RadarEmitters) if (emitter.Id == id && Finite(emitter.Position))
            {
                foreach (var unit in s.UnitLifecycles) if (unit.Id == id && !unit.IsFriendly && !unit.Disabled && !unit.IsMissile && !unit.IsAircraft)
                    return !s.Player.Valid || GPos.Distance2D(s.Player.Position, emitter.Position) <= MaxMissionDistanceM;
            }
            return false;
        }
    }
}
