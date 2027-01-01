using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace Overwatch.Comms
{
    // The host assigns people, not airframes. Steam identity stays on the host;
    // only the existing session player ID and a callsign slot cross the radio link.
    internal sealed class PlayerCallsignRoster
    {
        readonly Dictionary<ulong, int> _people = new Dictionary<ulong, int>();
        readonly Dictionary<uint,ulong> _owners=new Dictionary<uint,ulong>();
        readonly Dictionary<uint, int> _players = new Dictionary<uint, int>();
        int _next = 2;
        internal IReadOnlyDictionary<uint, int> Players => _players;
        internal int Assign(uint player, ulong person, bool host = false)
        {
            if (player == 0) return 0;
            if (_players.TryGetValue(player, out int existing)) {
                if(person==0||!_owners.TryGetValue(player,out ulong owner)||owner==person)return existing;
                // A recycled session ID is a different person, not a reconnect.
                _players.Remove(player);_owners.Remove(player);
            }
            int slot;
            if (host) slot = 1;
            else if (person != 0 && _people.TryGetValue(person, out existing)) slot = existing;
            else { if (_next > 64) return 0; slot = _next++; }
            // A reconnect replaces its former session ID, retaining its callsign.
            var old = new List<uint>(); foreach (var row in _players) if (row.Value == slot) old.Add(row.Key);
            foreach (uint id in old){_players.Remove(id);_owners.Remove(id);}
            _players[player] = slot;_owners[player]=person; if (person != 0) _people[person] = slot;
            return slot;
        }
        internal string Name(uint player) => _players.TryGetValue(player, out int slot) ? NameFor(slot) : null;
        internal static string NameFor(int slot) => slot >= 1 && slot <= 64 ? "Falcon 1-" + slot : null;
        internal static bool IsFalcon(string callsign) => Regex.IsMatch(callsign ?? "", @"^Falcon 1-(?:[1-9]|[1-5][0-9]|6[0-4])$", RegexOptions.IgnoreCase);
        internal static int SlotFor(string callsign)
        {
            string name=Regex.Replace((callsign??"").ToLowerInvariant(),@"[^a-z0-9]+"," ").Trim();
            if(name=="falcon one one")return 1;
            var match=Regex.Match(name,@"^falcon 1 ([0-9]+)$");
            return match.Success&&int.TryParse(match.Groups[1].Value,out int slot)&&NameFor(slot)!=null?slot:0;
        }
        internal void Write(BinaryWriter w)
        {
            w.Write((byte)_players.Count);
            foreach (var row in _players) { w.Write(row.Key); w.Write((byte)row.Value); }
        }
        internal bool Read(BinaryReader r)
        {
            int count = r.ReadByte(); if (count < 1 || count > 64) return false;
            var next = new Dictionary<uint, int>(); var slots = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                uint player = r.ReadUInt32(); int slot = r.ReadByte();
                if (player == 0 || NameFor(slot) == null || next.ContainsKey(player) || !slots.Add(slot)) return false;
                next[player] = slot;
            }
            if (r.BaseStream.Position != r.BaseStream.Length) return false;
            _players.Clear(); foreach (var row in next) _players[row.Key] = row.Value; return true;
        }
        internal void Reset() { _people.Clear(); _players.Clear();_owners.Clear(); _next = 2; }
    }

    internal static class PlayerRadioIdentity
    {
        static volatile string _local;
        internal static bool Waiting { get; private set; }
        internal static bool Delivered {get;private set;}
        internal static void Deliver(){if(_local!=null)Delivered=true;}
        // Only host-assigned Falcon slots have matching recorded addresses.
        // Old [General] PlayerCallsign entries must never override the local slot.
        static readonly string SinglePlayer = PlayerCallsignRoster.NameFor(1);
        internal static string Effective => _local ?? SinglePlayer;
        internal static string Assigned => _local;
        internal static void AwaitHost() { _local = null; Waiting = true;Delivered=false; }
        internal static bool Assign(int slot)
        {
            string name = PlayerCallsignRoster.NameFor(slot); if (name == null) return false;
            if(_local!=name)Delivered=false;_local = name; Waiting = false; return true;
        }
        internal static void Reset() { _local = null; Waiting = false;Delivered=false; }
    }
}
