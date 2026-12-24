using System;
using Overwatch.Audio;
using Overwatch.Comms;

namespace Overwatch.Comms
{
    internal enum RadioRole { Awacs, Tower, Game, Player }
    internal enum RadioEventType
    {
        GroundRoutineChatter, GroundSupportLead, GroundSupportHail, GroundSupportAcknowledged,
        GroundSupportDeclined, GroundSupportCompleted, PostEngagementReport, BattlefieldChatter,
        FriendlyWeaponCall, FriendlyDefensiveCall, InGameComms, NewContact, PictureUpdate,
        VoiceCommandResponse
    }
}

namespace Overwatch.Audio
{
    internal sealed class ProductionCast
    {
        internal static ProductionCast Current = new ProductionCast();
        internal string VoiceForRecorded, VoiceForPlayback;
        internal string Select(RadioRole role, RadioEventType type, string text, uint id) => VoiceForPlayback;
        internal string SelectRecorded(RadioRole role, RadioEventType type, string text, uint id) => VoiceForRecorded;
    }

    public static class AssignedCastChecks
    {
        public static void Run()
        {
            string p = VoicePoolPolicy.Prefix;
            int count = 0;
            void Check(string found, string expected)
            {
                count++;
                if (found != expected) throw new Exception($"Expected {expected}, got {found}");
            }
            Check(VoicePoolPolicy.Select(RadioRole.Game, RadioEventType.InGameComms, "Going defensive!", 0), p + "wingman-unassigned");
            Check(VoicePoolPolicy.Select(RadioRole.Game, RadioEventType.FriendlyWeaponCall, "Rifle", 1), p + "bf3-actor-2");
            Check(VoicePoolPolicy.Select(RadioRole.Tower, RadioEventType.VoiceCommandResponse, "Radio check", 0), p + "high-roller");
            Check(VoicePoolPolicy.Select(RadioRole.Awacs, RadioEventType.PictureUpdate, "Request picture", 0), p + "overlord");
            Check(VoicePoolPolicy.SelectRecorded(RadioRole.Game, RadioEventType.GroundSupportHail, "Hunter 3", 7), p + "gordon");
            Check(VoicePoolPolicy.SelectRecorded(RadioRole.Game, RadioEventType.GroundSupportHail, "Hunter 7", 0), p + "bf3-actor-12");
            Check(VoicePoolPolicy.SelectRecorded(RadioRole.Game, RadioEventType.GroundSupportHail, "Ghost 2", 1), p + "bf3-actor-11");
            Check(VoicePoolPolicy.SelectRecorded(RadioRole.Game, RadioEventType.GroundSupportHail, "Unidentified", 1), p + "bf3-actor-12");
            ProductionCast.Current.VoiceForRecorded = p + "cast-ground";
            ProductionCast.Current.VoiceForPlayback = p + "cast-tower";
            Check(VoicePoolPolicy.SelectRecorded(RadioRole.Game, RadioEventType.GroundRoutineChatter, "Hunter 3", 0), p + "cast-ground");
            Check(VoicePoolPolicy.Select(RadioRole.Tower, RadioEventType.VoiceCommandResponse, "Radio check", 0), p + "cast-tower");
            Console.WriteLine($"{count} assigned-cast routing checks passed.");
        }
    }
}
