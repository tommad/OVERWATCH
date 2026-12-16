using BepInEx.Logging;
using UnityEngine;
using Overwatch.Audio;
using Overwatch.Game;
using Overwatch.Speech;

namespace Overwatch
{
    internal static class RadioRuntime
    {
        private static readonly RuntimeFrameGate _frameGate=new RuntimeFrameGate();
        private static StatePoller _poller;
        private static RadioAudioPlayer _output;
        private static VoiceCommandController _voice;
        private static Config _config;
        private static ManualLogSource _log;
        private static bool _enabled;
        internal static bool AwaitingTowerRecognition => _voice?.AwaitingTowerRecognition == true;
        internal static Snapshot RecognitionSnapshot => _poller?.RecognitionSnapshot;
        internal static string DebugRadioStatus => _poller?.DebugRadioStatus ?? "Radio service starting.";
        internal static bool RunDebugCameo(string character, out string message)
        {
            message = "Radio service starting.";
            return _poller != null && _poller.RunDebugCameo(character, out message);
        }
        internal static Overwatch.Comms.QuickRadioState ReadQuickRadio()=>_poller?.ReadQuickRadio()??new Overwatch.Comms.QuickRadioState();
        internal static bool RequestQuickRadio(Overwatch.Comms.QuickRadioRequest request,out string message){message="Radio service starting.";return _poller!=null&&_poller.RequestQuickRadio(request,out message);}
        internal static Overwatch.Comms.MapTaskBoardState ReadMapTasks() => _poller?.ReadMapTasks() ?? new Overwatch.Comms.MapTaskBoardState { Notice = "Radio service starting." };
        internal static bool RequestMapTask(Overwatch.Comms.MapTaskRequest request, out string message)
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
            _enabled = true;
        }

        internal static string ServiceStatusLine => _output?.ServiceStatusLine??"Radio services starting";

        public static void Tick()
        {
            // Plugin.Update and FlightHud.Update can both enter in the same frame.
            if(!_frameGate.TryEnter(Time.frameCount))return;
            if (_config == null) return;
            if (!_config.Enabled.Value)
            {
                if (_enabled)
                {
                    _enabled = false;
                    _voice?.Suspend(); _poller?.Suspend(); _output?.Suspend();
                    Overwatch.Comms.MultiplayerRadio.Reset();
                    Overwatch.Comms.RadioEventBus.Clear();
                    RadioNetPanel.Reset(); TowerControlWorld.Reset(); RadioReceptionWorld.Reset();
                    MapTaskPanel.Reset(); QuickRadioMenu.Reset(); HeadsetRadioSurface.Reset();
                }
                ImmersionMapOptions.Tick(_config);
                return;
            }
            _enabled = true;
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
            Overwatch.Comms.MultiplayerRadio.TickVoice();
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
            _voice?.Shutdown(); _poller?.Suspend();
            Overwatch.Comms.RadioEventBus.Clear();
            ImmersionMapOptions.Reset();
            Overwatch.Comms.MultiplayerRadio.Shutdown();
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
