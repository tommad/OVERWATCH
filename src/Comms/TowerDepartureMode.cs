using System;
using System.Text.RegularExpressions;
using Overwatch.Game;
using Overwatch.Speech;

namespace Overwatch.Comms {
    internal enum TowerDepartureMode { None, Vertical, Conventional }

    internal static class TowerDepartureModePolicy {
        // These stock STOVL definitions support both rolling and vertical
        // departures. The native vertical-landing flag alone also covers helos.
        internal static bool SupportsBoth(string definitionKey) =>
            definitionKey == "VTOLTrainer1" || definitionKey == "EW1" || definitionKey == "SmallFighter1";

        // Aircraft packs can use their own JSON key. The game also supplies a
        // display name. Only add the named hybrid, never every vertical airframe.
        static bool Fenrir(string name) => !string.IsNullOrEmpty(name) &&
            (name.IndexOf("Fenrir",StringComparison.OrdinalIgnoreCase)>=0 ||
             name.IndexOf("XFA-33",StringComparison.OrdinalIgnoreCase)>=0 ||
             name.IndexOf("XFA 33",StringComparison.OrdinalIgnoreCase)>=0 ||
             name.IndexOf("XFA33",StringComparison.OrdinalIgnoreCase)>=0);

        internal static void SetCapabilities(ref PlayerState player, bool vertical, string key) {
            player.VerticalOperationsSupported = vertical;
            player.NonTaxiTransport = vertical && (key=="QuadVTOL1" ||
                (player.AircraftName??"").IndexOf("Tarantula",StringComparison.OrdinalIgnoreCase)>=0 ||
                (player.AircraftName??"").IndexOf("VL-49",StringComparison.OrdinalIgnoreCase)>=0);
            player.ConventionalVtolDepartureSupported = vertical &&
                (SupportsBoth(key) || Fenrir(key) || Fenrir(player.AircraftName));
            player.RunwayProceduresSupported = !vertical || player.ConventionalVtolDepartureSupported;
        }

        internal static bool CanOffer(PlayerState player, AirbaseInfo field) =>
            player.Valid && player.Grounded && !player.Destroyed && !player.Ejected &&
            player.VerticalOperationsSupported && player.ConventionalVtolDepartureSupported &&
            !field.IsCarrier && field.LandingPads != null && field.LandingPads.Length > 0 &&
            field.Runways != null && Array.Exists(field.Runways, runway => runway.Takeoff);

        internal static bool TryReply(string words, out TowerDepartureMode mode) {
            mode = TowerDepartureMode.None;
            var choice = Regex.Match(words ?? "", @"^(?:request(?:ing)? )?(?:a )?(vertical|vtol|conventional|standard|rolling|runway)(?: (?:take ?off|departure))?(?: please)?(?: over)?$");
            if (!choice.Success) return false;
            mode = choice.Groups[1].Value == "vertical" || choice.Groups[1].Value == "vtol"
                ? TowerDepartureMode.Vertical : TowerDepartureMode.Conventional;
            return true;
        }
    }

    internal sealed class TowerDepartureModeExchange {
        readonly int _aircraft, _mission, _field;
        float _finishedAt = float.PositiveInfinity;
        internal TowerDepartureMode Mode { get; private set; }
        internal TowerDepartureModeExchange(Snapshot world, AirbaseInfo field) {
            _aircraft = world.Player.AircraftInstanceId;
            _mission = world.MissionInstanceId;
            _field = field.InstanceId;
        }

        internal bool Matches(Snapshot world, AirbaseInfo field) =>
            world != null && world.InMission && world.Player.Valid && !world.Player.Destroyed && !world.Player.Ejected &&
            world.MissionInstanceId == _mission && world.Player.AircraftInstanceId == _aircraft && field.InstanceId == _field;

        internal void Heard(float time) { _finishedAt = time; }
        internal bool CanReply(float capturedAt, float now, float lifetime) =>
            Mode == TowerDepartureMode.None && _finishedAt <= capturedAt && capturedAt < _finishedAt + lifetime &&
            capturedAt <= now && now - capturedAt <= lifetime;

        internal bool TrySelect(Snapshot world, AirbaseInfo field, TowerDepartureMode mode, float capturedAt, float now, float lifetime) {
            if ((mode != TowerDepartureMode.Vertical && mode != TowerDepartureMode.Conventional) ||
                !Matches(world, field) || !TowerDepartureModePolicy.CanOffer(world.Player, field) ||
                !CanReply(capturedAt, now, lifetime)) return false;
            Mode = mode;
            return true;
        }
    }

    internal sealed partial class CommsDirector {
        TowerDepartureModeExchange _departureMode;
        string DepartureModeHint {
            get {
                if (!_config.QuickRadioEnabled.Value) return "Say vertical takeoff, conventional takeoff, or standard.";
                string menu = _config.Extended.Text(_config.QuickRadioOpen) + " on Tower";
                return _config.VoiceCommandsEnabled.Value
                    ? "Say vertical or conventional, or choose with " + menu + "."
                    : "Choose vertical or conventional takeoff with " + menu + ".";
            }
        }

        bool TryDepartureModeField(Snapshot world, out AirbaseInfo field) {
            field = default;
            return _config.ProceduralTower.Value && _config.RecordedRadioEnabled.Value && LocalDepartureController(world, out field) &&
                !LocalTowerOffline() && TowerDepartureModePolicy.CanOffer(world.Player, field);
        }

        TowerDepartureMode SelectedDepartureMode(Snapshot world, AirbaseInfo field) =>
            _departureMode != null && _departureMode.Matches(world, field) ? _departureMode.Mode : TowerDepartureMode.None;

        bool CanReplyToDepartureMode(Snapshot world, float capturedAt, float now) =>
            _departureMode != null && TryDepartureModeField(world, out var field) &&
            _departureMode.Matches(world, field) && _departureMode.CanReply(capturedAt, now, RadioConfirmationLifetime);

        bool PromptDepartureMode(Snapshot world) {
            if (!TryDepartureModeField(world, out var field) || SelectedDepartureMode(world,field)!=TowerDepartureMode.None) return false;
            string voice = RecordedAudioProvider.DepartureChoiceVoiceFor(DeckPadVoice(field));
            if (voice == null && !_config.SubtitlesEnabled.Value) return false;
            var exchange = new TowerDepartureModeExchange(world, field);
            if (voice != null) {
                const string text = RecordedAudioProvider.DepartureChoiceText;
                if (!QueueText(RadioRole.Tower, RadioEventType.VoiceCommandResponse, text, world.Time,
                    VoiceResponsePriority, 5, 0, false, duplicateWindowSeconds:3, bypassStartupHold:true,
                    recordedVoice:voice)) return true;
                BindProcedureStation(field);
                GroundSpeechPlayback.Plan(0, text, new GroundSpeechReceipt {
                    SpeakerStation = field.Name,
                    SilentOnDestroyed = true,
                    Valid = () => _departureMode == exchange && _procedureSnapshot != null &&
                        _procedureSnapshot.Player.Grounded && exchange.Matches(_procedureSnapshot, field),
                    OnFinished = () => {
                        exchange.Heard(_procedureSnapshot.Time);
                        _output.ShowSubtitle(RadioRole.System, DepartureModeHint, RadioConfirmationLifetime);
                    }
                });
            } else {
                exchange.Heard(world.Time);
                _output.ShowSubtitle(RadioRole.System, RecordedAudioProvider.DepartureChoiceText + " " + DepartureModeHint, RadioConfirmationLifetime);
            }
            _departureMode = exchange;
            return true;
        }

        bool SelectDepartureMode(Snapshot world, string callsign, TowerDepartureMode mode, float capturedAt, float now) {
            if (_departureMode == null || !TryDepartureModeField(world,out var field) ||
                !_departureMode.TrySelect(world, field, mode, capturedAt, now, RadioConfirmationLifetime)) return false;
            _departureConfirmation = default;
            _towerPermit=null;
            _deckPad.Reset();
            _towerProcedure.Reset();
            MultiplayerRadio.ReleaseTowerTraffic();
            BindProcedureStation(field);
            _log.LogInfo("Tower departure selected: " + field.Name + " / " + mode);
            _output.ShowSubtitle(RadioRole.System, mode + " takeoff requested. Await Tower clearance.", 3);
            if (mode == TowerDepartureMode.Vertical)
                RespondDeckPad(world,callsign,false,false);
            else if (_towerProcedure.Begin(world.Player,field,false))
                RespondProcedure(world,callsign,false);
            else
                QueueVoiceResponse(RadioRole.Tower, RadioEventType.VoiceCommandResponse, "tower_unable", VoiceSlots(callsign), now);
            return true;
        }
    }
}
