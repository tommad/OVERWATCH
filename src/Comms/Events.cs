using System.Collections.Generic;
using RadioChatter.Game;

namespace RadioChatter.Comms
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
        private static readonly object Gate = new object();
        private static readonly Queue<RadioEvent> Events = new Queue<RadioEvent>(32);

        public static void Enqueue(RadioEvent evt)
        {
            lock (Gate)
            {
                Events.Enqueue(evt);
            }
        }

        public static void Drain(List<RadioEvent> target)
        {
            lock (Gate)
            {
                while (Events.Count > 0)
                    target.Add(Events.Dequeue());
            }
        }

        public static void Clear()
        {
            lock (Gate)
            {
                Events.Clear();
            }
        }
    }
}
