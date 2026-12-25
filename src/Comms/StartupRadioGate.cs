using System;
using System.Collections.Generic;
using BepInEx.Logging;
using Overwatch.Game;

namespace Overwatch.Comms
{
    internal interface IStartupGateContext
    {
        bool TakeoffClearanceAnnounced { get; }
        bool AirborneAnnounced { get; }
        bool AwaitingAwacsCheckIn { get; }
        bool IsStartupTakeoffCandidate(Snapshot snapshot);
        bool SpokenTowerReadbacksEnabled();
        bool HasPendingReadback(TowerReadbackKind kind);
        bool HasQueuedTransmission(RadioRole role);
        bool HasQueuedTransmission(RadioEventType type);
        void ReleasePendingGroundSupportHails(float now);
        void QueueHeldWingmanLine(string text, float now, float availableAt);
    }

    // One bounded opening exchange per aircraft. Gathering holds routine
    // traffic, then transitions irreversibly to Open until Reset is called.
    internal sealed class StartupRadioGate
    {
        enum Phase { Dormant, Gathering, Open }
        readonly IStartupGateContext context;
        readonly IRadioOutput output;
        readonly TransmissionQueue dispatch;
        readonly Config settings;
        readonly ManualLogSource log;
        readonly Queue<string> missionLines = new Queue<string>(8);
        readonly Queue<PendingTransmission> controllerLines = new Queue<PendingTransmission>(8);
        Phase phase;
        bool missionDecision, missionSeen;
        float? entered, clearance, finishedDeparture, missionHeldSince;

        public StartupRadioGate(Config config, ManualLogSource log, TransmissionQueue queue, IRadioOutput output, IStartupGateContext context)
        {
            this.log = log; settings = config; this.context = context;
            this.output = output; dispatch = queue;
        }
        public bool IsActive => phase == Phase.Gathering;

        void Gather(float now)
        {
            if (phase == Phase.Open) return;
            entered = entered ?? now;
            phase = Phase.Gathering;
            ParkControllers();
            log?.LogDebug("Opening exchange owns routine radio until departure and mission dialogue finish.");
        }
        public void Begin(Snapshot snapshot)
        {
            if (phase == Phase.Gathering) { entered = entered ?? snapshot.Time; return; }
            if (phase == Phase.Dormant && (DepartureReplyPending(snapshot.Time) || context.IsStartupTakeoffCandidate(snapshot)))
                Gather(snapshot.Time);
        }
        public void OnAutomaticTakeoffClearance(float now) { clearance = now; Gather(now); }
        public void NoteTakeoffClearanceQueued(float now) => clearance = now;

        bool WaitingForBases(Snapshot snapshot) => snapshot.FriendlyAirbases.Count == 0 &&
            (!entered.HasValue || snapshot.Time < entered.Value + 6);
        bool TowerBusy => context.HasQueuedTransmission(RadioRole.Tower) || output.HasAudioWork(RadioRole.Tower);
        bool DepartureReplyPending(float now)
        {
            if (!context.TakeoffClearanceAnnounced || !clearance.HasValue || now > clearance.Value + 65) return false;
            bool spoken = context.SpokenTowerReadbacksEnabled();
            return context.HasQueuedTransmission(RadioEventType.TowerTakeoff) || output.HasAudioWork(RadioRole.Tower)
                || (spoken && (context.HasQueuedTransmission(RadioRole.Tower) || context.HasPendingReadback(TowerReadbackKind.Takeoff)))
                || (settings.PlayerAcknowledgements.Value && output.HasAudioWork(RadioRole.PlayerTower));
        }
        bool HandoffPending()
        {
            if (context.AwaitingAwacsCheckIn) return true;
            if (!context.TakeoffClearanceAnnounced) return false;
            if (!context.AirborneAnnounced || context.HasQueuedTransmission(RadioEventType.TowerAirborne)) return true;
            return output.HasAudioWork(RadioRole.Tower) || output.HasAudioWork(RadioRole.PlayerTower)
                || (context.SpokenTowerReadbacksEnabled() &&
                    (context.HasQueuedTransmission(RadioRole.Tower) || context.HasPendingReadback(TowerReadbackKind.Handoff)));
        }

        public bool TryHoldMissionComms(Snapshot snapshot, string text, float now)
        {
            missionSeen = true;
            bool hold = missionLines.Count > 0 || DepartureReplyPending(snapshot.Time);
            if (!missionDecision && settings.TakeoffCalls.Value && !context.TakeoffClearanceAnnounced)
                hold |= context.IsStartupTakeoffCandidate(snapshot) || WaitingForBases(snapshot);
            missionDecision = true;
            if (!hold) return false;
            if (!string.IsNullOrWhiteSpace(text))
            {
                missionHeldSince = missionHeldSince ?? now;
                RetainNewest(missionLines, text);
            }
            return true;
        }
        static void RetainNewest<T>(Queue<T> queue, T item)
        {
            if (queue.Count == 8) queue.Dequeue();
            queue.Enqueue(item);
        }
        public void ReleaseWingmanFallback(Snapshot snapshot)
        {
            if (missionLines.Count == 0) return;
            bool release = context.TakeoffClearanceAnnounced ? !DepartureReplyPending(snapshot.Time)
                : !snapshot.Player.Grounded || snapshot.Time >= missionHeldSince.GetValueOrDefault(snapshot.Time) + 10;
            if (!release) return;
            float slot = snapshot.Time;
            while (missionLines.Count != 0)
            {
                context.QueueHeldWingmanLine(missionLines.Dequeue(), snapshot.Time, slot);
                slot += .25f;
            }
            missionHeldSince = null;
        }
        public bool ShouldHoldAwacs(float now, bool urgent) =>
            !urgent && phase == Phase.Gathering && (!entered.HasValue || now <= entered.Value + 90);
        public static bool IsAwacsHoldCandidate(PendingTransmission transmission) =>
            transmission.Type != RadioEventType.MissileThreat && !transmission.BypassStartupHold && transmission.Role == RadioRole.Awacs;
        public void HoldAwacs(PendingTransmission transmission) => RetainNewest(controllerLines, transmission);
        public void RemoveHeldAwacs(Predicate<PendingTransmission> match)
        {
            int count = controllerLines.Count;
            while (count-- > 0)
            {
                var item = controllerLines.Dequeue();
                if (!match(item)) controllerLines.Enqueue(item);
            }
        }
        void ParkControllers()
        {
            if (phase != Phase.Gathering) return;
            // Traverse forward: the bounded hold retains the newest lines in
            // their existing FIFO order when the dispatch queue is migrated.
            for (int i = 0; i < dispatch.Count;)
            {
                var item = dispatch[i];
                if (!IsAwacsHoldCandidate(item)) { ++i; continue; }
                dispatch.RemoveAt(i); HoldAwacs(item);
            }
        }
        public void TryRelease(Snapshot snapshot)
        {
            if (phase != Phase.Gathering) return;
            float now = snapshot.Time;
            if (context.TakeoffClearanceAnnounced && !context.AirborneAnnounced && snapshot.Player.Grounded) entered = now;
            bool expired = entered.HasValue && now > entered.Value + 90;
            if (!expired)
            {
                if (DepartureReplyPending(now) || HandoffPending() || missionLines.Count > 0) return;
                if (context.HasQueuedTransmission(RadioRole.Game) || output.HasAudioWork(RadioRole.Game)) return;
                if (!context.TakeoffClearanceAnnounced && (context.IsStartupTakeoffCandidate(snapshot) || WaitingForBases(snapshot))) return;
                if (!missionSeen)
                {
                    finishedDeparture = finishedDeparture ?? now;
                    if (now < finishedDeparture.Value + 15) return;
                }
            }
            int order = 0;
            while (controllerLines.Count != 0)
            {
                var item = controllerLines.Dequeue();
                bool positional = item.Type == RadioEventType.RequestedPicture || item.Type == RadioEventType.VectorToTarget
                    || item.Type == RadioEventType.PictureUpdate || item.Type == RadioEventType.NewContact;
                if (positional && item.ExpiresAt < now) continue;
                item.CreatedAt = now; item.AvailableAt = now + .25f * order++;
                item.ExpiresAt = item.AvailableAt + Math.Max(15, item.DisplaySeconds + 10);
                dispatch.Add(item);
            }
            phase = Phase.Open;
            context.ReleasePendingGroundSupportHails(now);
        }
        public void Reset()
        {
            phase = Phase.Gathering;
            entered = clearance = finishedDeparture = missionHeldSince = null;
            missionDecision = missionSeen = false;
            controllerLines.Clear(); missionLines.Clear();
        }
    }
}
