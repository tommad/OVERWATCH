using System;
using System.Collections.Generic;
using System.Globalization;
using Overwatch.Game;
using Overwatch.Speech;

namespace Overwatch.Comms
{
    internal sealed partial class CommsDirector
    {
        // One short window from the FIRST kill. A continuous attack cannot
        // postpone the first report indefinitely or create a minute-long read.
        const float SplashWindow = 3f;
        const int SplashLimit = 5;
        readonly List<int> _splashTracks = new List<int>(SplashLimit);
        float _splashStarted;
        string _splashCaller;

        bool CanReportSplash(Snapshot world)
        {
            return _config.SplashCalls.Value && world.InMission && world.Player.Valid
                && !world.Player.Destroyed && !world.Player.Ejected
                && (world.Mode != GameMode.MultiplayerClient || FriendlyTacticalRegistry.Current.SharedRoster);
        }

        void RecordSplash(Snapshot world, RadioEvent fact)
        {
            if (!CanReportSplash(world) || fact.SubjectIsFriendly || fact.SubjectIsMissile
                || !FriendlyTacticalRegistry.Current.TryHostileTrackNumber(fact.SubjectId, out int number)
                || !_announcedPlayerKills.Add(fact.SubjectId)) return;

            // Keep the original immediate stop for obsolete vectors.
            CancelVectorCalls();
            UpdateSplashCalls(world);
            if (_splashTracks.Count == 0)
            {
                _splashCaller = _config.EffectivePlayerCallsign;
                _splashStarted = world.Time;
            }
            if (!_splashTracks.Contains(number)) _splashTracks.Add(number);
            if (_splashTracks.Count == SplashLimit) SendSplash(world.Time);
        }

        void UpdateSplashCalls(Snapshot world)
        {
            if (_splashTracks.Count == 0) return;
            if (!CanReportSplash(world) || _splashCaller != _config.EffectivePlayerCallsign
                || world.Time < _splashStarted)
            {
                _splashTracks.Clear();
                return;
            }
            if (world.Time - _splashStarted >= SplashWindow) SendSplash(world.Time);
        }

        void SendSplash(float now)
        {
            var labels = _splashTracks.ConvertAll(n => n.ToString("D2", CultureInfo.InvariantCulture));
            string numbers = labels.Count <= 2
                ? string.Join(" and ", labels)
                : string.Join(", ", labels.ToArray(), 0, labels.Count - 1) + ", and " + labels[labels.Count - 1];
            string text = _splashCaller + ", splash track " + numbers + ".";
            if (_config.RecordedCasBriefings.Value && string.Equals(_config.AwacsCallsign.Value?.Trim(),
                "Overwatch", StringComparison.OrdinalIgnoreCase))
                CasComponentLibrary.Current.RegisterSplash(text, PlayerCallsignRoster.SlotFor(_splashCaller), _splashTracks);

            // Target destruction, mission completion and CAS credit were handled
            // on receipt. Only this optional personal transmission is delayed.
            QueueText(RadioRole.Awacs, RadioEventType.PlayerKill, text, now, 60, 4f, 0f, false);
            _splashTracks.Clear();
        }
    }
}
