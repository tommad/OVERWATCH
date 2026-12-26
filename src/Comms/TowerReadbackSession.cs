using System;
using System.Collections.Generic;
using BepInEx.Logging;

namespace Overwatch.Comms
{
    internal enum FailedReadbackEffect { None, CancelDeparture, ReopenLandingSequence, CancelAwacsCheckIn }

    // Each instruction has its own deadline and attempt budget. Mutable entries
    // survive timer refreshes without replacing list elements, and callbacks
    // run only after the resolved entry has been removed.
    internal sealed class TowerReadbackSession
    {
        public delegate void VoiceResponseSink(RadioRole role, string phraseKey, Dictionary<string, string> slots, float now);
        sealed class Awaiting
        {
            internal TowerReadbackExpectation Instruction;
            internal float Deadline;
            internal int Failures;
        }
        readonly List<Awaiting> ordered = new List<Awaiting>(4);
        readonly Config settings;
        readonly ManualLogSource log;
        readonly IRadioOutput output;
        readonly VoiceResponseSink respond;
        readonly Action<FailedReadbackEffect> abandon;

        public TowerReadbackSession(Config config, ManualLogSource log, IRadioOutput output,
            VoiceResponseSink queueVoiceResponse, Action<FailedReadbackEffect> applyFailedReadbackEffect)
        {
            settings = config; this.log = log; this.output = output;
            respond = queueVoiceResponse; abandon = applyFailedReadbackEffect;
        }
        public int Count => ordered.Count;
        public void Clear() => ordered.Clear();
        public bool Has(TowerReadbackKind kind) => ordered.Exists(entry => entry.Instruction.Kind == kind);
        public void Add(TowerReadbackExpectation expectation, float now)
        {
            ordered.RemoveAll(entry => entry.Instruction.Kind == expectation.Kind);
            ordered.Add(new Awaiting { Instruction = expectation, Deadline = now + 10 });
        }
        internal string MenuReadback
        {
            get
            {
                if (ordered.Count == 0) return null;
                var command = ordered[0].Instruction;
                string[] action = { "cleared for takeoff", "cleared to land", "contact", "line up and wait" };
                string detail = command.Kind == TowerReadbackKind.Handoff ? command.HandoffStation :
                    string.IsNullOrWhiteSpace(command.Runway) ? "" : "runway " + command.Runway;
                return action[(int)command.Kind] + " " + detail + ", " + command.Callsign + ".";
            }
        }
        public bool TryHandle(string text, VoiceIntent intent, float now)
        {
            if (ordered.Count == 0 || intent.Kind == VoiceIntentKind.RequestRepeatLast) return false;
            var matching = ordered.Find(entry => TowerReadbackMatcher.IsMatch(text, entry.Instruction));
            if (matching != null)
            {
                ordered.Remove(matching);
                output.ClearReadbackPrompt(matching.Instruction.Kind);
                log?.LogInfo("Tower readback accepted: " + matching.Instruction.Kind);
                return true;
            }
            if (intent.Station == VoiceStation.Awacs) return false;
            var waiting = ordered[0];
            if (!TowerReadbackMatcher.LooksLikeAttempt(text, waiting.Instruction)) return false;
            Fail(waiting, now, true);
            return true;
        }
        public void PromptForMissing(float now, bool towerBusy)
        {
            // Snapshot permits response callbacks to add or clear instructions.
            var candidates = ordered.ToArray();
            for (int i = candidates.Length; i > 0;)
            {
                var waiting = candidates[--i];
                if (!ordered.Contains(waiting)) continue;
                if (towerBusy) waiting.Deadline = Math.Max(waiting.Deadline, now + 10);
                else if (now >= waiting.Deadline) Fail(waiting, now, false);
            }
        }
        static FailedReadbackEffect Effect(TowerReadbackKind kind) =>
            kind == TowerReadbackKind.Landing ? FailedReadbackEffect.ReopenLandingSequence :
            kind == TowerReadbackKind.Handoff ? FailedReadbackEffect.CancelAwacsCheckIn : FailedReadbackEffect.CancelDeparture;
        static string Outcome(TowerReadbackKind kind)
        {
            switch (kind)
            {
                case TowerReadbackKind.Takeoff: return "cancel takeoff clearance, hold position";
                case TowerReadbackKind.Landing: return "go around";
                case TowerReadbackKind.Handoff: return "handoff unconfirmed, radio failure suspected";
                default: return "radio failure suspected";
            }
        }
        static string Instruction(TowerReadbackKind kind) => kind == TowerReadbackKind.Takeoff ? "the takeoff clearance" :
            kind == TowerReadbackKind.Landing ? "the landing clearance" : kind == TowerReadbackKind.Handoff ? "the handoff instruction" : "the instruction";
        void Fail(Awaiting waiting, float now, bool incorrect)
        {
            var command = waiting.Instruction;
            var slots = new Dictionary<string, string>();
            slots.Add("awacs", settings.AwacsCallsign.Value);
            slots.Add("callsign", command.Callsign);
            waiting.Deadline = now + 10;
            bool exhausted = ++waiting.Failures == 2;
            string key;
            if (exhausted)
            {
                ordered.Remove(waiting);
                output.ClearReadbackPrompt(command.Kind);
                abandon(Effect(command.Kind));
                slots.Add("outcome", Outcome(command.Kind));
                key = "tower_readback_failed";
            }
            else
            {
                key = incorrect ? "tower_readback_incorrect" : "tower_readback_missing";
                if (!incorrect) slots.Add("instruction", Instruction(command.Kind));
            }
            respond(RadioRole.Tower, key, slots, now);
            log?.LogInfo("Tower readback attempt: " + command.Kind + "; failures=" + waiting.Failures);
        }
    }
}
