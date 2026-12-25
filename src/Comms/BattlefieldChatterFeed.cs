using System;
using System.Collections.Generic;
using System.Linq;
using Overwatch.Game;

namespace Overwatch.Comms
{
    internal sealed class BattlefieldChatterFeed
    {
        public delegate bool ChatterSink(string phraseKey, Dictionary<string, string> slots, float now, uint subjectId);
        sealed class Flight { internal bool Grounded, Disabled; internal string Callsign; }
        sealed class Candidate
        {
            internal uint Unit;
            internal string Phrase;
            internal Dictionary<string, string> Slots;
            internal float Created;
            internal int Importance;
            internal long Order;
            internal bool Combat => Phrase == "battlefield_weapon" || Phrase == "battlefield_defensive";
            internal int Score(float now) => Importance + (Phrase == "battlefield_weapon" && now >= Created + 3 ? 2 : 0);
        }
        readonly Config settings;
        readonly ChatterSink publish;
        readonly Action cancel;
        readonly Dictionary<uint, Flight> flights = new Dictionary<uint, Flight>();
        readonly Dictionary<(uint, string, string), Candidate> pending = new Dictionary<(uint, string, string), Candidate>();
        readonly Dictionary<uint, float> defenseHistory = new Dictionary<uint, float>();
        bool observing;
        long serial;
        float routineAt, combatAt;

        public BattlefieldChatterFeed(Config config, ChatterSink queueChatter, Action cancelChatter)
        { settings = config; publish = queueChatter; cancel = cancelChatter; }

        public void Detect(Snapshot snapshot)
        {
            if (!settings.BattlefieldChatter.Value) { Disable(); return; }
            if (!observing) { observing = true; routineAt = snapshot.Time + 12; }
            foreach (var unit in snapshot.UnitLifecycles)
            {
                if (!(unit.IsAircraft && unit.IsFriendly && !unit.IsPlayer && unit.Id != 0)) continue;
                if (flights.TryGetValue(unit.Id, out var previous) && !previous.Disabled)
                {
                    if (unit.Disabled)
                        foreach (var key in pending.Where(row => row.Value.Unit == unit.Id).Select(row => row.Key).ToArray()) pending.Remove(key);
                    else if (unit.Grounded != previous.Grounded)
                        AddCandidate(unit.Id, unit.DisplayName, unit.Grounded ? "battlefield_landed" : "battlefield_airborne", null, snapshot.Time, 1);
                }
                flights[unit.Id] = new Flight { Callsign = FriendlyTacticalRegistry.Current.AirCallsign(unit.Id), Grounded = unit.Grounded, Disabled = unit.Disabled };
            }
            if (snapshot.HasUnitSnapshot)
            {
                var present = new HashSet<uint>(snapshot.UnitLifecycles.Select(unit => unit.Id));
                foreach (uint id in flights.Keys.Where(id => !present.Contains(id)).ToArray()) flights.Remove(id);
            }
        }
        void Expire(float now)
        {
            foreach (var key in pending.Where(row => row.Value.Created + 9 < now).Select(row => row.Key).ToArray()) pending.Remove(key);
        }
        public void AddCandidate(uint subjectId, string subjectName, string phraseKey, IDictionary<string, string> extraSlots, float now, int importance)
        {
            if (!settings.BattlefieldChatter.Value || subjectId == 0 || string.IsNullOrWhiteSpace(phraseKey) || phraseKey == "battlefield_lost") return;
            if (phraseKey == "battlefield_defensive" && defenseHistory.TryGetValue(subjectId, out float prior) && now >= prior && now < prior + 20) return;
            Expire(now);
            string release = null;
            if (phraseKey == "battlefield_weapon" && extraSlots != null) extraSlots.TryGetValue("call", out release);
            var key = (subjectId, phraseKey, release ?? "");
            // An unspecified weapon release represents any pending weapon call.
            bool duplicate = pending.Values.Any(item => item.Unit == subjectId && item.Phrase == phraseKey &&
                (phraseKey != "battlefield_weapon" || release == null || item.Slots.TryGetValue("call", out string old) && old == release));
            if (duplicate) return;
            string identity = FriendlyTacticalRegistry.Current.AirCallsign(subjectId);
            if (identity == null && flights.TryGetValue(subjectId, out var known)) identity = known.Callsign;
            var fields = new Dictionary<string, string>();
            fields.Add("type", identity ?? RadioText.SpokenUnitName(subjectName));
            if (extraSlots != null) foreach (var pair in extraSlots) fields[pair.Key] = pair.Value;
            if (pending.Count == 16) pending.Remove(pending.OrderBy(row => row.Value.Order).First().Key);
            pending[key] = new Candidate { Unit = subjectId, Phrase = phraseKey, Slots = fields, Created = now, Importance = importance, Order = ++serial };
        }
        public void TryQueue(float now, Func<bool> radioIdle, Func<bool> combatAdmission = null)
        {
            if (!observing || !settings.BattlefieldChatter.Value) return;
            Expire(now);
            if (pending.Count == 0) return;
            bool routine = now >= routineAt && radioIdle();
            bool combat = now >= combatAt && combatAdmission != null && combatAdmission();
            var choice = pending.Where(row => routine || combat && row.Value.Combat)
                .OrderByDescending(row => row.Value.Score(now)).ThenBy(row => row.Value.Order).Take(1).ToArray();
            if (choice.Length == 0) return;
            var selected = choice[0].Value;
            pending.Remove(choice[0].Key);
            if (!publish(selected.Phrase, selected.Slots, now, selected.Unit)) return;
            routineAt = now + 18;
            if (selected.Combat) combatAt = now + 4;
            if (selected.Phrase == "battlefield_defensive")
            {
                if (defenseHistory.Count >= 2048) defenseHistory.Clear();
                defenseHistory[selected.Unit] = now;
            }
        }
        public void Disable() { if (observing || pending.Count != 0) Reset(); }
        public void Reset()
        {
            observing = false; serial = 0; routineAt = combatAt = 0;
            pending.Clear(); flights.Clear(); defenseHistory.Clear(); cancel();
        }
    }
}
