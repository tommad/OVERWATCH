using UnityEngine;
using Overwatch.Game;

namespace Overwatch.Comms
{
    internal static partial class MultiplayerRadio
    {
        static float _lastManualRetry = float.NegativeInfinity;
        internal static bool CanRetrySynchronization => _hadSession && !_host && !ClientSynchronized && !_discovering && _syncHelloAttempts >= DiscoveryAttemptLimit && Time.unscaledTime - _lastManualRetry >= 5;
        internal static string RetrySynchronization()
        {
            if (!CanRetrySynchronization) return ClientSynchronized ? "Already synchronized." : "Synchronization is in progress or unavailable.";
            _lastManualRetry = Time.unscaledTime;
            ResetRadioTimeline();
            _trustedHost = false;
            _hostPlayer = null;
            _epoch = 0;
            _syncHelloAttempts = 0;
            _nextHello = Time.unscaledTime;
            PlayerRadioIdentity.AwaitHost();
            FriendlyTacticalRegistry.Current.ClearShared();
            return "Retrying synchronization. The host must use the same build and recordings.";
        }
    }
}
