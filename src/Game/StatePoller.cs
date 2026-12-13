using BepInEx.Logging;
using RadioChatter.Comms;
using UnityEngine;

namespace RadioChatter.Game
{
    internal sealed class StatePoller
    {
        private readonly Snapshot _snapshot = new Snapshot();
        internal Snapshot RecognitionSnapshot => _snapshot;
        internal string DebugRadioStatus => _director?.DebugRadioStatus(_snapshot) ?? "Radio service starting.";
        internal bool RunDebugCameo(string character, out string message)
        {
            message = "Radio service starting.";
            if (_director == null) return false;
            return character == null ? _director.ReplayDebugCameo(_snapshot, out message) :
                _director.SpawnDebugCameo(_snapshot, character, out message);
        }
        internal QuickRadioState ReadQuickRadio()=>_director?.ReadQuickRadio(_snapshot)??new QuickRadioState();
        internal bool RequestQuickRadio(QuickRadioRequest request,out string message){message="Radio service starting.";return _director!=null&&_director.RequestQuickRadio(_snapshot,request,out message);}
        internal MapTaskBoardState ReadMapTasks() => _director?.ReadMapTasks(_snapshot) ?? new MapTaskBoardState { Notice = "Radio service starting." };
        internal bool RequestMapTask(MapTaskRequest request, out string message)
        {
            message = "Radio service starting.";
            return _director != null && _director.RequestMapTask(_snapshot, request, out message);
        }
        private IGameAdapter _adapter;
        private CommsDirector _director;
        private Config _config;
        private ManualLogSource _log;
        private float _nextPollTime;
        private float _nextErrorLogTime;
        private bool _firstTickLogged;

        public void Initialize(IGameAdapter adapter, CommsDirector director, Config config, ManualLogSource log)
        {
            _adapter = adapter;
            _director = director;
            _config = config;
            _log = log;
            _log.LogInfo("StatePoller initialized.");
        }

        public void Tick()
        {
            if (_adapter == null || _director == null || _config == null || !_config.Enabled.Value)
                return;

            float now = Time.unscaledTime;
            if (now < _nextPollTime)
                return;

            _nextPollTime = now + Mathf.Clamp(_config.PollIntervalSeconds.Value, 0.1f, 2f);

            try
            {
                if (_adapter.TryBuildSnapshot(_snapshot))
                {
                    if (!_firstTickLogged)
                    {
                        _firstTickLogged = true;
                        _log.LogInfo($"StatePoller first snapshot: mode={_snapshot.Mode}, inMission={_snapshot.InMission}, playerValid={_snapshot.Player.Valid}");
                    }

                    MultiplayerRadio.BeforePoll(_snapshot);
                    TowerControlWorld.Tick(_config,_snapshot);
                    _director.Tick(_snapshot);
                    MultiplayerRadio.AfterPoll(_snapshot);
                }
            }
            catch (System.Exception ex)
            {
                if (now >= _nextErrorLogTime)
                {
                    _nextErrorLogTime = now + 10f;
                    _log.LogWarning($"RadioChatter state polling failed: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

    }
}
