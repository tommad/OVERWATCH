using System.Collections.Generic;
using RadioChatter.Game;
using RadioChatter.Speech;

namespace RadioChatter.Comms
{
    internal sealed partial class CommsDirector
    {
        internal static MapTaskRow FindAssignedAssist(MapTaskBoardState board, uint activeTarget)
        {
            if (!board.CanCommand || activeTarget == 0) return null;
            foreach (var row in board.Rows)
                if (row.TargetId == activeTarget && MapTaskBoardPolicy.IsAssist(row.Kind) &&
                    row.Assigned && !row.OtherOwner && !row.Awaiting)
                    return row;
            return null;
        }

        void RespondAssignedAssistVector(Snapshot snapshot, string callsign)
        {
            var board = ReadMapTasks(snapshot);
            if (!board.CanCommand)
            {
                _output.ShowSubtitle(RadioRole.System, board.Notice ?? "Radio tasking is unavailable.", 5f);
                return;
            }

            uint target = SharedActiveTarget;
            var assist = FindAssignedAssist(board, target);
            if (assist == null || !assist.HasPosition || !MapTaskBoardPolicy.Finite(assist.Position))
            {
                _output.ShowSubtitle(RadioRole.System,
                    assist == null ? "No active assist assigned to your aircraft." : "Position of your assigned assist is unavailable.", 5f);
                return;
            }

            var parts = new List<string> { "dialogue/task-recap" };
            RecordedControllerReports.AppendBearingRange(parts, snapshot, assist.Position);
            string prefix = callsign + ", Overwatch. ";
            if (!CasComponentLibrary.Current.Register(prefix, parts, out string body))
            {
                string bearing = NumberSpeech.Bearing(GPos.Bearing(snapshot.Player.Position, assist.Position));
                string range = RadioText.FormatRange(GPos.Distance2D(snapshot.Player.Position, assist.Position), snapshot.Units);
                _output.ShowSubtitle(RadioRole.Awacs, assist.Title + ". Bearing " + bearing + ", range " + range + ".", 8f);
                return;
            }

            _experienceSnapshot = snapshot;
            int faction = snapshot.LocalFactionInstanceId;
            bool shared = MultiplayerRadio.Active;
            QueueExperienceText(prefix + body, snapshot, VoiceResponsePriority, condition: () =>
            {
                if (_experienceSnapshot.LocalFactionInstanceId != faction || SharedActiveTarget != target ||
                    MultiplayerRadio.Active != shared) return false;
                if (!shared) return true;
                uint owner = MultiplayerRadio.MapTaskOwner(target);
                return MultiplayerRadio.LocalId == board.LocalPlayer &&
                    (owner == board.LocalPlayer || owner == 0 && assist.OwnerId == 0);
            });
        }
    }
}
