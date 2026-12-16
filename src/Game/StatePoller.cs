using BepInEx.Logging;
using Overwatch.Comms;
using UnityEngine;

namespace Overwatch.Game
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

        internal void Suspend()
        {
            _director?.Suspend(); _snapshot.Clear(); _nextPollTime = 0;
        }

        public void Tick()
        {
            bool ready=_adapter!=null&&_director!=null&&_config?.Enabled.Value==true;
            float clock=Time.unscaledTime;
            if(!ready||clock<_nextPollTime)return;
            _nextPollTime=clock+System.Math.Max(.1f,System.Math.Min(2,_config.PollIntervalSeconds.Value));
            try
            {
                if(!_adapter.TryBuildSnapshot(_snapshot)){Suspend();return;}
                MultiplayerRadio.BeforePoll(_snapshot);
                TowerControlWorld.Tick(_config,_snapshot);
                _director.Tick(_snapshot);
                MultiplayerRadio.AfterPoll(_snapshot);
                if(!_firstTickLogged){_firstTickLogged=true;_log?.LogInfo("OVERWATCH world observation is active.");}
            }
            catch(System.Exception failure)
            {
                Suspend();
                if(clock<_nextErrorLogTime)return;
                _nextErrorLogTime=clock+10;
                _log?.LogWarning("World observation failed: "+failure.GetType().Name+": "+failure.Message);
            }
        }

    }
}
