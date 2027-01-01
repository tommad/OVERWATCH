using Overwatch.Support;
using UnityEngine;

namespace Overwatch.Game
{
    // No pop-ups during play. Settings retains the result after the notice fades.
    internal sealed class UpdateNotice
    {
        MainMenu menu;
        float nextProbe, until;
        System.Version shown;

        internal void Tick(SupportClient desk, Config cfg, Snapshot world)
        {
            if (!cfg.Enabled.Value || !cfg.CheckForUpdates.Value || world?.InMission == true ||
                !cfg.FirstRunWelcomeSeen.Value || RadioSettingsMenu.IsOpen)
            {
                menu = null;
                return;
            }
            float now = Time.unscaledTime;
            if (now < nextProbe || desk.Checked && (desk.NewVersion == null || desk.NewVersion == shown)) return;
            nextProbe = now + 1;
            menu = Object.FindObjectOfType<MainMenu>();
            if (menu == null || !menu.isActiveAndEnabled) return;
            if (!desk.Checked) desk.Check(now);
            if (desk.NewVersion == null || desk.NewVersion == shown) return;
            shown = desk.NewVersion;
            until = now + 16;
        }

        internal void Draw(SupportClient desk)
        {
            if (menu == null || !menu.isActiveAndEnabled || Time.unscaledTime >= until ||
                RadioSettingsMenu.IsOpen || desk == null || desk.NewVersion == null) return;
            float width = Mathf.Min(395, Screen.width - 32);
            GUI.Box(new Rect(Screen.width - width - 16, 16, width, 55),
                "OVERWATCH " + desk.NewVersion + " update available\nSettings  >  OVERWATCH  >  Support");
        }
    }
}
