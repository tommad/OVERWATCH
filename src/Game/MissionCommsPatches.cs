using System;
using System.Reflection;
using RadioChatter.Speech;
using HarmonyLib;
using RadioChatter.Comms;

namespace RadioChatter.Game
{
    // Native escalation uses MessageManager, independently of mission outcomes.
    // HQMessageInternal runs after the native local-faction/RPC filter on both peers.
    [HarmonyPatch(typeof(global::MessageManager), "HQMessageInternal", new Type[] { typeof(global::FactionHQ), typeof(string) })]
    internal static class LocalHqAuthorizationPatch
    {
        static void Postfix(string __1) => Capture(__1);
        internal static void Capture(string message)
        {
            if (CommandAnnouncementPolicy.TryBuild(message, false, out var notice) && notice.Nuclear)
                RadioEventBus.Enqueue(new RadioEvent { Type=RadioEventType.CommandAuthorization, Text=notice.Source, SubjectName=notice.Key });
        }
    }
    // Local receipt covers both host and RPC delivery without emitting the same
    // message once at ShowMessage and again when its local display is invoked.
    [HarmonyPatch(typeof(global::MissionMessages), "ShowMessgeLocal", new Type[] { typeof(string), typeof(bool), typeof(global::FactionHQ) })]
    internal static class MissionMessagesShowMessagePatch
    {
        private static void Postfix(string message, bool playsound, global::FactionHQ filterFaction)
        {
            if (string.IsNullOrWhiteSpace(message) || !IsForLocalFaction(filterFaction))
                return;

            bool replicatedKnown=MissionRpcMessageScope.Depth>0&&CommandAnnouncementPolicy.TryBuild(message,true,out var rpcNotice)&&!rpcNotice.Nuclear&&RecordedRadioLibrary.Current.IsPrepared(CommandAnnouncementPolicy.Voice,rpcNotice.Text);
            if (CommandAnnouncementPolicy.TryBuild(message, MissionOutcomeMessageScope.Depth > 0||replicatedKnown, out var notice))
            {
                RadioEventBus.Enqueue(new RadioEvent { Type = notice.Nuclear ? RadioEventType.CommandAuthorization : RadioEventType.CommandMission,
                    Text = notice.Source, SubjectName = notice.Key });
                return;
            }

            RadioEventBus.Enqueue(new RadioEvent
            {
                Type = LandingClearanceText.IsLandingClearance(message) ? RadioEventType.TowerFinal : RadioEventType.InGameComms,
                Text = message
            });
        }

        private static bool IsForLocalFaction(global::FactionHQ faction)
        {
            if (faction == null)
                return true;

            try
            {
                global::FactionHQ localHq;
                return global::GameManager.GetLocalHQ(out localHq) && localHq == faction;
            }
            catch
            {
                return false;
            }
        }
    }

    // The mission outcome executes on the server. The client's actual received RPC
    // needs its own scope; only an exact installed Command recording is promoted.
    [HarmonyPatch]
    internal static class MissionRpcMessageScope {
        [ThreadStatic] internal static int Depth;
        static MethodBase Find(){foreach(var method in typeof(global::MissionMessages).GetMethods(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic))if(method.Name.StartsWith("UserCode_RpcShowMessage_",StringComparison.Ordinal)&&method.GetParameters().Length==3)return method;return null;}
        static bool Prepare()=>Find()!=null;
        static MethodBase TargetMethod()=>Find();
        static void Prefix(out int __state){__state=Depth;Depth++;}
        static Exception Finalizer(Exception __exception,int __state){Depth=__state;return __exception;}
    }

    [HarmonyPatch(typeof(NuclearOption.SavedMission.Outcomes.ShowMessageOutcome), "Complete")]
    internal static class MissionOutcomeMessageScope
    {
        [ThreadStatic] internal static int Depth;
        private static void Prefix(out int __state) { __state = Depth; Depth++; }
        private static Exception Finalizer(Exception __exception, int __state) { Depth = __state; return __exception; }
    }

    [HarmonyPatch(typeof(global::AircraftActionsReport), "ReportText", new Type[] { typeof(string), typeof(float) })]
    internal static class AircraftActionsReportReportTextPatch
    {
        private static void Postfix(string report)
        {
            if (!LandingClearanceText.IsLandingClearance(report))
                return;

            RadioEventBus.Enqueue(new RadioEvent
            {
                Type = RadioEventType.TowerFinal,
                Text = report
            });
        }
    }

    internal static class LandingClearanceText
    {
        public static bool IsLandingClearance(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return false;

            if (message.IndexOf("cleared for landing on", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            return message.IndexOf("cleared to land", StringComparison.OrdinalIgnoreCase) >= 0 &&
                   (message.IndexOf("runway", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    message.IndexOf("rwy", StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }

    [HarmonyPatch(typeof(global::Aircraft), "SuccessfulSortie")]
    internal static class AircraftSuccessfulSortiePatch
    {
        private static void Postfix(global::Aircraft __instance)
        {
            if (__instance == null || !global::GameManager.IsLocalAircraft(__instance))
                return;

            RadioEventBus.Enqueue(new RadioEvent
            {
                Type = RadioEventType.SortieSuccessful,
                PlayerAircraftInstanceId = __instance.GetInstanceID(),
                SubjectName = GameAdapter.DisplayName(__instance),
                Position = GameAdapter.PositionOf(__instance)
            });
        }
    }
}

