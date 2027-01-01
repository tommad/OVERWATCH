using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Overwatch.Speech;
using UnityEngine;

namespace Overwatch
{
    internal sealed class NvidiaSpeechAddon : IDisposable
    {
        const string Bank = "overwatch-nvidia-stt-1";
        readonly Config _config;
        readonly string _descriptor, _root, _servicePath;
        readonly bool _managed, _compatible;
        Process _worker;
        ContentSetupView _view;
        string _statusFile, _cancelFile;
        float _nextPoll;
        bool _installed;

        internal static NvidiaSpeechAddon Current { get; private set; }
        internal static void Initialize(Config config, bool managed, string verifiedPath)
        {
            Current = new NvidiaSpeechAddon(config, managed, verifiedPath);
        }

        internal bool Offered => _compatible && File.Exists(_descriptor) && DownloadBytes > 0;
        internal string State { get; private set; } = "available";
        internal string Message { get; private set; }
        internal long DownloadBytes { get; }
        internal long RequiredBytes { get; }
        internal float Percent { get; private set; }
        internal bool Working => State == "working" || State == "pausing";
        internal bool CanUseCpu => _installed && !Working;
        internal bool GpuSelected => _config.NvidiaSpeechEnabled.Value;

        NvidiaSpeechAddon(Config config, bool managed, string verifiedPath)
        {
            _config = config;
            _managed = managed;
            _compatible = Application.platform == RuntimePlatform.WindowsPlayer && SystemInfo.graphicsDeviceVendorID == 0x10DE;
            _root = Path.Combine(config.ContentDirectory.Value, "Addons", "NvidiaSpeech");
            _descriptor = Path.Combine(ContentPaths.PluginRoot, "Setup", "gpu-release.json");
            if (!managed || !File.Exists(_descriptor)) return;
            try
            {
                var descriptor = File.ReadAllText(_descriptor);
                if (MiniJson.ExtractString(descriptor, "bank_id") != Bank)
                    throw new IOException("Unexpected NVIDIA add-on identity.");
                if (long.TryParse(ContentSetup.Number(descriptor, "download_bytes"), out var bytes)) DownloadBytes = bytes;
                if (long.TryParse(ContentSetup.Number(descriptor, "required_free_bytes"), out var space)) RequiredBytes = space;
                _installed = IsExpectedPath(verifiedPath);
                if (_compatible && _installed && GpuSelected) _servicePath = verifiedPath;
                if (_installed) State = "installed";
            }
            catch (Exception error) { Fail(error); }
        }

        bool IsExpectedPath(string path) =>
            string.Equals(path, Path.GetFullPath(Path.Combine(_root, Bank)), StringComparison.OrdinalIgnoreCase);

        internal void ConfigureService(ProcessStartInfo launch)
        {
            if (!_managed) return;
            launch.EnvironmentVariables.Remove("OVERWATCH_VERIFIED_NVIDIA_SPEECH");
            launch.EnvironmentVariables["OVERWATCH_STT_BACKEND"] = _servicePath == null ? "cpu" : "auto";
            if (_servicePath != null) launch.EnvironmentVariables["OVERWATCH_VERIFIED_NVIDIA_SPEECH"] = _servicePath;
        }

        internal void ShowOptions()
        {
            if (!Offered || _view != null) return;
            try { _view = ContentSetupView.CreateNvidiaOptions(this, CloseView); }
            catch (Exception error) { Fail(error); }
        }

        void CloseView()
        {
            if (_view == null) return;
            _view.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(_view.gameObject);
            _view = null;
        }

        internal void ToggleBackend()
        {
            if (!CanUseCpu) return;
            _config.NvidiaSpeechEnabled.Value = !GpuSelected;
            _config.Save();
            Message = GpuSelected ? "NVIDIA speech selected. Restart Nuclear Option to switch." :
                "CPU speech selected. Restart Nuclear Option to switch.";
        }

        internal void DownloadOrPause()
        {
            if (!Offered || State == "pausing") return;
            if (_servicePath != null)
            {
                Message = "Switch to CPU speech and restart the game before repairing NVIDIA files.";
                return;
            }
            try
            {
                if (Working)
                {
                    File.WriteAllText(_cancelFile, "cancel");
                    State = "pausing";
                    Message = "Pausing. Downloaded files will be kept.";
                    return;
                }
                if (_worker != null && !_worker.HasExited) return;
                _worker?.Dispose();
                _worker = null;
                bool repair = _installed || Directory.Exists(Path.Combine(_root, Bank));
                _worker = ContentSetup.StartWorker(_descriptor, _root, true, out _statusFile, out _cancelFile, repair);
                State = "working";
                Percent = 0;
                Message = repair ? "Checking NVIDIA files. Only damaged components will download." : "Preparing the NVIDIA download.";
            }
            catch (Exception error) { Fail(error); }
        }

        internal void Tick()
        {
            if (!Working || Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + .25f;
            try
            {
                // Sample process state first so the final atomic status update
                // cannot race a subsequent HasExited check.
                bool exited = _worker.HasExited;
                string status = ContentSetup.ReadStatus(_statusFile);
                if (status != null)
                {
                    string state = MiniJson.ExtractString(status, "state");
                    if (state == "ready")
                    {
                        if (!IsExpectedPath(MiniJson.ExtractString(status, "bank_path")))
                            throw new IOException("Setup returned another NVIDIA add-on path.");
                        _installed = true;
                        Percent = 100;
                        State = "installed";
                        Message = GpuSelected ? "Verified. Restart Nuclear Option to use NVIDIA speech."
                            : "Verified. CPU speech remains selected. Switch to NVIDIA speech to enable it.";
                        return;
                    }
                    if (state == "paused" || state == "error" || State == "working")
                    {
                        State = state ?? State;
                        Message = MiniJson.ExtractString(status, "message") ?? Message;
                    }
                    if (float.TryParse(ContentSetup.Number(status, "percent"), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out var progress)) Percent = Mathf.Clamp(progress, 0, 100);
                }
                if (Working && exited)
                    throw new IOException("The NVIDIA setup stopped. Retry to resume the download.");
            }
            catch (Exception error) { Fail(error); }
        }

        void Fail(Exception error)
        {
            State = "error";
            Message = error.Message;
            Plugin.Log?.LogWarning("OVERWATCH NVIDIA speech setup: " + error.Message);
        }

        public void Dispose()
        {
            CloseView();
            try
            {
                if (_worker != null && !_worker.HasExited) File.WriteAllText(_cancelFile, "cancel");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            finally { _worker?.Dispose(); Current = null; }
        }
    }
}
