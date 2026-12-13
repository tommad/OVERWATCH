using RadioChatter.Game;
using RadioChatter.Speech;
namespace RadioChatter.Comms
{
    internal sealed partial class CommsDirector
    {
        readonly CommandAnnouncementMemory _commandAnnouncements = new CommandAnnouncementMemory();
        readonly CommandBaseAnnouncements _commandBases = new CommandBaseAnnouncements();
        void ObserveCommandBases(Snapshot snapshot)
        {
            _commandBases.Observe(snapshot.BaseControls, snapshot.BaseControlFactionId, snapshot.Time, notice =>
            {
                if (_config.CommandAnnouncementsEnabled.Value && (snapshot.Player.Valid||MultiplayerRadio.Host)) QueueApprovedCommand(snapshot, RadioEventType.CommandMission, notice);
            });
        }
        void HandleCommandAnnouncement(Snapshot snapshot, RadioEvent evt)
        {
            if (!snapshot.InMission || !_config.CommandAnnouncementsEnabled.Value) return;
            if (!CommandAnnouncementPolicy.TryBuild(evt.Text, evt.Type == RadioEventType.CommandMission, out var notice) ||
                notice.Key != evt.SubjectName || !_commandAnnouncements.Observe(notice, snapshot.Time)) return;
            QueueApprovedCommand(snapshot, evt.Type, notice);
        }
        void QueueApprovedCommand(Snapshot snapshot, RadioEventType type, CommandNotice notice)
        {
            _log.LogInfo("Command event: " + notice.Key + "; verified source: " + notice.Source);
            // Only an exact, installed Command recording is eligible. Auditions
            // are held outside the production bank; no generic/Overwatch fallback.
            if (!RecordedRadioLibrary.Current.IsPrepared(CommandAnnouncementPolicy.Voice, notice.Text))
            {
                _log.LogInfo("Command audio held: no approved exact recording for " + notice.Key + ". Native on-screen mission message remains available.");
                return;
            }
            QueueText(RadioRole.Awacs, type, notice.Text, snapshot.Time, notice.Nuclear ? 94 : 88,
                8f, 0f, false, bypassStartupHold:true, recordedVoice:RadioChatter.Audio.VoicePoolPolicy.Prefix + CommandAnnouncementPolicy.Voice);
        }
    }
}
