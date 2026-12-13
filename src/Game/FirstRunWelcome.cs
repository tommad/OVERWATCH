using UnityEngine;
using UnityEngine.EventSystems;

namespace RadioChatter.Game
{
    internal sealed class FirstRunWelcome
    {
        ContentSetupView _view, _tutorial;
        float _nextProbe;
        bool _dismissed;

        internal void Tick(Config config, Snapshot world)
        {
            if (!config.Enabled.Value || world?.InMission == true)
            {
                Dispose();
                return;
            }

            if (_dismissed || config.FirstRunWelcomeSeen.Value || _view != null ||
                Time.unscaledTime < _nextProbe || EventSystem.current == null) return;
            _nextProbe = Time.unscaledTime + 1f;
            var main = Object.FindObjectOfType<MainMenu>();
            if (main == null || !main.isActiveAndEnabled || RadioSettingsMenu.IsOpen) return;
            try
            {
                _view = ContentSetupView.CreateWelcome(() => OpenTutorial(config), () => Acknowledge(config));
                if (_view != null) Plugin.Log?.LogInfo("OVERWATCH first-run welcome shown.");
            }
            catch (System.Exception ex)
            {
                _dismissed = true;
                Plugin.Log?.LogWarning("OVERWATCH first-run welcome unavailable: " + ex.GetType().Name);
            }
        }

        void OpenTutorial(Config config)
        {
            try
            {
                _tutorial = ContentSetupView.CreateTutorial(CloseTutorial);
                if (_tutorial == null) throw new System.InvalidOperationException("Tutorial font is unavailable.");
                Acknowledge(config);
                Plugin.Log?.LogInfo("OVERWATCH first-run tutorial opened.");
            }
            catch (System.Exception ex)
            {
                CloseTutorial();
                _view?.ShowTutorialUnavailable();
                Plugin.Log?.LogWarning("OVERWATCH could not open the tutorial: " + ex);
            }
        }

        void CloseTutorial() => Close(ref _tutorial);

        void Acknowledge(Config config)
        {
            _dismissed = true;
            try { config.FirstRunWelcomeSeen.Value = true; }
            catch (System.Exception ex) { Plugin.Log?.LogWarning("OVERWATCH could not save the first-run choice: " + ex.GetType().Name); }
            Close(ref _view);
        }

        internal void Dispose()
        {
            Close(ref _view);
            CloseTutorial();
        }

        static void Close(ref ContentSetupView view)
        {
            if (view == null) return;
            view.gameObject.SetActive(false);
            Object.Destroy(view.gameObject);
            view = null;
        }
    }
}
