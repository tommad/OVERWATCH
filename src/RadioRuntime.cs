using BepInEx.Logging;
using UnityEngine;
using RadioChatter.Audio;
using RadioChatter.Game;
using RadioChatter.Speech;

namespace RadioChatter
{
    internal static class RadioRuntime
    {
        private static readonly RuntimeFrameGate _frameGate=new RuntimeFrameGate();
        private static StatePoller _poller;
        private static RadioAudioPlayer _output;
        private static VoiceCommandController _voice;
        private static Config _config;
        private static ManualLogSource _log;
        internal static Snapshot RecognitionSnapshot => _poller?.RecognitionSnapshot;
        internal static string DebugRadioStatus => _poller?.DebugRadioStatus ?? "Radio service starting.";
        internal static bool RunDebugCameo(string character, out string message)
        {
            message = "Radio service starting.";
            return _poller != null && _poller.RunDebugCameo(character, out message);
        }
        internal static RadioChatter.Comms.QuickRadioState ReadQuickRadio()=>_poller?.ReadQuickRadio()??new RadioChatter.Comms.QuickRadioState();
        internal static bool RequestQuickRadio(RadioChatter.Comms.QuickRadioRequest request,out string message){message="Radio service starting.";return _poller!=null&&_poller.RequestQuickRadio(request,out message);}
        internal static RadioChatter.Comms.MapTaskBoardState ReadMapTasks() => _poller?.ReadMapTasks() ?? new RadioChatter.Comms.MapTaskBoardState { Notice = "Radio service starting." };
        internal static bool RequestMapTask(RadioChatter.Comms.MapTaskRequest request, out string message)
        {
            message = "Radio service starting.";
            return _poller != null && _poller.RequestMapTask(request, out message);
        }

        public static void Initialize(StatePoller poller, RadioAudioPlayer output, VoiceCommandController voice, Config config, ManualLogSource log)
        {
            _frameGate.Reset();
            _poller = poller;
            _output = output;
            _voice = voice;
            _config = config;
            _log = log;
        }

        internal static string ServiceStatusLine => _output?.ServiceStatusLine??"Radio services starting";

        public static void Tick()
        {
            // Plugin.Update and FlightHud.Update can both enter in the same frame.
            if(!_frameGate.TryEnter(Time.frameCount))return;
            _poller?.Tick();
            _voice?.Tick();
            TowerControlWorld.Tick(_config,RecognitionSnapshot);
            RadioReceptionWorld.Tick(_config,RecognitionSnapshot);
            RadioNetPanel.Tick(_config,RecognitionSnapshot,_voice!=null&&_voice.IsPushToTalkHeld);
            if(_voice!=null&&_voice.IsPushToTalkHeld)RadioNetPanel.LastTransmit=_voice.TransmitNet;
            HeadsetRadioSurface.Tick(_config,RecognitionSnapshot);
            QuickRadioMenu.Tick(_config,RecognitionSnapshot,_voice!=null&&_voice.IsPushToTalkHeld);
            _output?.SetPushToTalkActive(_voice != null && _voice.IsPushToTalkHeld);
            _output?.Tick();
            RadioChatter.Comms.MultiplayerRadio.TickVoice();
            ImmersionMapOptions.Tick(_config);
            MapTaskPanel.Ensure(_config);
            AircraftRosterExport.Tick();
            RunwayRosterExport.Tick();
        }

        public static void LogInfoOnce(ref bool flag, string message)
        {
            if (flag)
                return;

            flag = true;
            _log?.LogInfo(message);
        }

        public static void Shutdown()
        {
            _frameGate.Reset();
            RadioChatter.Comms.MultiplayerRadio.Shutdown();
            RadioNetPanel.Reset();
            TowerControlWorld.Reset();
            TowerCoverageMap.Clear();
            RadioReceptionWorld.Reset();
            RadioRelayMapOverlay.Clear();
            MapTaskPanel.Reset();
            QuickRadioMenu.Reset();HeadsetRadioSurface.Reset();
            _output?.Shutdown();
            _poller = null;
            _output = null;
            _voice = null;
            _config = null;
            _log = null;
        }
    }
}
