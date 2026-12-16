using System.Collections.Generic;
using Overwatch.Game;

namespace Overwatch.Comms
{
    // RadioRole / RadioEventType live in RadioTypes.cs so Unity-free code can use them.

    internal struct RadioEvent
    {
        public RadioEventType Type;
        public uint SubjectId;
        public string SubjectName;
        public bool SubjectIsAircraft;
        public bool SubjectIsMissile;
        public bool SubjectIsFriendly;
        public bool StrategicNuclearLaunch;
        public long LaunchSerial;
        public float LaunchTime;
        public int PlayerAircraftInstanceId;
        public int SourceMissionInstanceId,SourceFactionInstanceId;
        public RadioNet SourceRadioNet;
        public string SourceStation;
        public float SourceCapturedAt;
        public uint SourceSelectedContact;
        public GPos Position;
        public float BearingDeg;
        public float DistanceM;
        /// <summary>Hostile ground unit responsible for a GroundUnitUnderAttack event.</summary>
        public uint AttackerId;
        public string AttackerDescription;
        public string Text;
        public int PilotRank;
        public bool FriendlyFireHit;
        public float FriendlyFireDamage;
        public FriendlyVictimKind FriendlyFireKind;
    }

    internal interface IPriorityRadioOutput
    {
        void TransmitPriority(RadioRole role, RadioEventType type, string text, float displaySeconds, uint subjectId, string voice, int priority);
    }
    internal interface IRecordedRadioOutput
    {
        void TransmitRecorded(RadioRole role, RadioEventType type, string text, float displaySeconds, uint subjectId, string voice);
    }
    internal interface ISpeakerRadioOutput
    {
        void TransmitSpeaker(RadioRole role, RadioEventType type, string text, float displaySeconds, uint subjectId);
    }
    internal interface IRadioOutput
    {
        void Transmit(RadioRole role, RadioEventType type, string text, float displaySeconds);
        void TransmitImmediate(RadioRole role, RadioEventType type, string text, float displaySeconds);
        /// <summary>Stops playing/pending audio of one event type, e.g. stale vector calls after a kill.</summary>
        void StopTransmissions(RadioEventType type);
        bool HasAudioWork(RadioRole role);
        /// <summary>Shows a subtitle without synthesizing audio, e.g. the player's own recognized speech.</summary>
        void ShowSubtitle(RadioRole role, string text, float displaySeconds);
        /// <summary>Clears the persistent highlighted subtitle for a completed/failed Tower readback.</summary>
        void ClearReadbackPrompt(TowerReadbackKind kind);
        /// <summary>Shows or refreshes the persistent, subtitle-only prompt for the post-handoff AWACS check-in.</summary>
        void ShowAwacsCheckInPrompt(string awacsCallsign, string playerCallsign);
        /// <summary>Clears the AWACS check-in prompt after check-in, landing, or reset.</summary>
        void ClearAwacsCheckInPrompt();
        /// <summary>Stops every playing/pending transmission except one event type.</summary>
        void StopAllExcept(RadioEventType type);
        void StopAll();
    }

    internal static class RadioEventBus
    {
        static readonly BoundedInbox<RadioEvent> inbox=new BoundedInbox<RadioEvent>(4096);
        static readonly BoundedInbox<RadioEvent> urgent=new BoundedInbox<RadioEvent>(1024);
        public static void Enqueue(RadioEvent fact)
        {
            if(Plugin.Cfg?.Enabled.Value!=true)return;
            bool critical=fact.Type==RadioEventType.PlayerVoiceCommand||fact.Type==RadioEventType.TowerReadbackRequired||fact.Type==RadioEventType.PlayerAircraftChanged||fact.Type==RadioEventType.PlayerAircraftDestroyed||fact.Type==RadioEventType.CriticalThreat||fact.Type==RadioEventType.MissileThreat||fact.Type==RadioEventType.CommandAuthorization;
            if(critical)urgent.Push(fact);else inbox.Push(fact);
        }
        public static void Drain(List<RadioEvent> destination){urgent.Drain(destination,256);inbox.Drain(destination,512);}
        public static void Clear(){urgent.Clear();inbox.Clear();}
    }
}
