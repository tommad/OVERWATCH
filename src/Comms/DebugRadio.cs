using RadioChatter.Game;
using RadioChatter.Speech;

namespace RadioChatter.Comms
{
    internal sealed partial class CommsDirector
    {
        internal string DebugRadioStatus(Snapshot world) =>
            !DebugAircraftSpawner.Allowed(world) ? "Cameo tools are available in single-player flight." :
            _easter.SameMission(world) && _easter.Aircraft != 0 ? "Last cameo: " + _easter.Callsign : "No cameo active.";

        internal bool SpawnDebugCameo(Snapshot world, string character, out string message)
        {
            string name = EasterEggSession.Name(character);
            if (name == null || !_config.Enabled.Value || !_config.RecordedRadioEnabled.Value)
            {
                message = "OVERWATCH and recorded radio must be enabled.";
                return false;
            }
            if (!DebugAircraftSpawner.Allowed(world))
            {
                message = "Enter a flyable aircraft in a single-player mission to spawn a cameo.";
                return false;
            }
            if (_easter.SameMission(world) && _easter.Aircraft != 0 &&
                (EasterAlive() || _easter.DebugSpawn && world.Time - _easter.Started < 15))
            {
                message = _easter.Callsign + " already has an aircraft.";
                return false;
            }
            if (!RecordedRadioLibrary.Current.Has("easter_" + character, "easter_intro"))
            {
                message = name + "’s opening recording is missing.";
                return false;
            }
            if (!DebugAircraftSpawner.TrySpawn(world, character, out uint id, out message)) return false;
            CancelEasterSpeech();
            _easter.StartDebug(world, character, id);
            _log.LogInfo("Debug cameo spawned: " + name + " aircraft=" + id);
            message = name + " spawned nearby. Listen on Command for the opening exchange.";
            return true;
        }

        internal bool ReplayDebugCameo(Snapshot world, out string message)
        {
            if (!DebugAircraftSpawner.Allowed(world) || !_easter.DebugSpawn || !_easter.SameMission(world) ||
                !EasterAlive() || EasterGrounded() || _easter.Exited || _easter.DamageRank >= 2)
            {
                message = "Replay requires a debug cameo that is still flying.";
                return false;
            }
            CancelEasterSpeech();
            _easter.IntroQueued = _easter.IntroHeard = _easter.OpeningComplete = false;
            _easter.Start(EasterConversation.Opening(_easter.Character), 0, world.Time);
            message = "Opening exchange queued on Command.";
            return true;
        }
    }
}
