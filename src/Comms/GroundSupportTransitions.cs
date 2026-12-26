using System;
using System.Collections.Generic;
using Overwatch.Game;
using Overwatch.Speech;

namespace Overwatch.Comms
{
    internal enum SupportRequestState { Waiting, Accepted, Dismissed, Resolved }
    internal sealed partial class GroundSupportCoordinator
    {
        readonly Dictionary<uint, UnitLifecycleInfo> _supportObservationUnits = new Dictionary<uint, UnitLifecycleInfo>();
        static readonly RadioEventType[] HailTypes = { RadioEventType.SupportCoordination, RadioEventType.GroundSupportLead, RadioEventType.GroundSupportHail };
        static readonly HashSet<RadioEventType> SupportQueueTypes = new HashSet<RadioEventType>(HailTypes) {
            RadioEventType.GroundSupportCompleted, RadioEventType.GroundSupportVector,
            RadioEventType.GroundSupportDeclined, RadioEventType.GroundSupportAcknowledged
        };
        internal static void Transition(GroundSupportGroup group, SupportRequestState state, float now)
        {
            group.Accepted = state == SupportRequestState.Accepted;
            group.Pending = state == SupportRequestState.Waiting;
            group.Resolved = state == SupportRequestState.Resolved;
            group.Dismissed = state == SupportRequestState.Resolved || state == SupportRequestState.Dismissed;
            if (group.Dismissed) group.DismissedAt = now;
            if (group.Accepted) { group.AcceptedAt = now; group.LossesAtAcceptance = group.Delivery.TotalLosses; }
        }
        void ClearActiveSupport(GroundSupportGroup group)
        {
            if (group != _activeGroup) return;
            _activeGroup = null;
            GroundSupportHud.Set(false, default(GPos), null);
            GroundSupportMapHighlight.Set(null, null);
            CancelTransmissions(RadioEventType.GroundSupportVector);
        }
        void AdjustPendingHails(Func<GroundSupportGroup, float> deadline)
        {
            foreach (var group in _groups)
                if (group.Pending && IsAvailableGroup(group)) group.NextHailAt = deadline(group);
        }
        static string RecordingProfile(string voice) => voice != null && voice.StartsWith(Overwatch.Audio.VoicePoolPolicy.Prefix, StringComparison.Ordinal)
            ? voice.Substring(Overwatch.Audio.VoicePoolPolicy.Prefix.Length) : null;
        Dictionary<string, string> SupportFields(GroundSupportGroup group, string pilot)
        {
            var fields = VoiceSlots(pilot); fields.Add("ground_callsign", group.Callsign); return fields;
        }
        static void AddNavigation(Dictionary<string, string> fields, Snapshot world, GroundSupportGroup group)
        {
            fields["range"] = RadioText.FormatRange(GPos.Distance2D(world.Player.Position, group.Position), world.Units);
            fields["bearing"] = NumberSpeech.Bearing(GPos.Bearing(world.Player.Position, group.Position));
        }
        bool SendSupport(GroundSupportGroup group, RadioRole role, RadioEventType type, string key, float now,
            IDictionary<string, string> fields, float seconds = 4, int priority = CommsDirector.VoiceResponsePriority, bool bypass = true) =>
            _sink.QueueCallout(role, type, key, fields, now, priority, seconds, group.Id, 0, bypass);
        void SupportVectorUnavailable(string pilot, float now, string phrase) =>
            _sink.QueueVoiceResponse(RadioRole.Awacs, RadioEventType.VoiceCommandResponse, phrase, VoiceSlots(pilot), now);
        GroundSupportGroup AddressedSupportGroup(string words)
        {
            var full = _groups.FindAll(group => IsAvailableGroup(group) && VoiceIntentParser.ContainsSpokenCallsign(words, group.Callsign));
            if (full.Count != 0) return full.Count == 1 ? full[0] : null;
            var partial = _groups.FindAll(group => IsAvailableGroup(group) && VoiceIntentParser.ContainsSpokenCallsign(words, CallsignStem(group.Callsign)));
            return partial.Count == 1 ? partial[0] : null;
        }
        void TryAcceptedStatus(Snapshot snapshot, GroundSupportGroup group)
        {
            float now = snapshot.Time;
            if (!group.Accepted || group.Dismissed || OwnsBrokenArrow(group) || now < _nextHailAllowedAt || _sink.SuppressGroundSupportHails()) return;
            if (!group.Delivery.ShouldUpdateAccepted(now, group.AcceptedAt, group.LossesAtAcceptance, group.LastHailAt, group.LastDeliveryStage)) return;
            if (GroundSupportHailGate.ShouldHold(_sink.StableGrounded, snapshot.Player.Grounded, _sink.ShouldHoldStartupAwacs(now))) return;
            if (!TryQueueRecordedLocation(snapshot, group, now, true)) return;
            group.LastDeliveryStage = group.Delivery.Stage(now); group.LastHailAt = now;
            StartHailCooldown(now);
        }
        void PublishConfirmedRelief(GroundSupportGroup group, float now)
        {
            string delivery = group.Delivery.CompletionDelivery(now);
            var fields = SupportFields(group, _config.EffectivePlayerCallsign);
            fields.Add("recorded_delivery", delivery);
            fields.Add("recorded_new_loss", group.Delivery.EngagementLosses > 0 ? "true" : "false");
            fields.Add("recorded_player_kill", group.Threats.PlayerKilledFinalAttacker ? "true" : "false");
            string actor = Overwatch.Audio.VoicePoolPolicy.SelectRecorded(RadioRole.Game, RadioEventType.GroundSupportCompleted, group.Callsign, group.Id);
            string profile = RecordingProfile(actor);
            bool enabled = _config.RecordedRadioEnabled.Value && _config.VoicePoolEnabled.Value;
            bool relief = enabled && profile != null && RecordedRadioLibrary.Current.HasMatching(profile, "support_completed_relief", fields);
            bool reaction = relief && RecordedRadioLibrary.Current.HasMatching(profile, "support_kill_reaction", fields) &&
                _killReactions.TryReserve(group.Id, now, group.Threats.PlayerKilledFinalAttacker, group.Delivery.EngagementLosses,
                    group.Delivery.EngagementStrength, delivery, KillReactionRoll());
            bool sent = reaction && SendSupport(group, RadioRole.Game, RadioEventType.GroundSupportCompleted, "ground_support_kill_reaction", now, fields, 6);
            if (!sent) SendSupport(group, RadioRole.Game, RadioEventType.GroundSupportCompleted,
                relief ? "ground_support_completed_relief" : "ground_support_completed", now, fields);
        }
    }
}
