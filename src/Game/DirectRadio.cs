using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace Overwatch.Game
{
    internal static class DirectRadio
    {
        static WindowsJoystick input;
        static readonly GameControllers game = new GameControllers();
        static int gameFrame=-1;
        static void EndGameInput()
        {
            if(gameFrame>=0) game.Clear();
            gameFrame=-1;
        }
        static readonly DirectState[] Empty = Array.Empty<DirectState>();
        static int lastFrame=-1;
        static float retryAt;
        static bool picking;
        static string failure;
        internal static IReadOnlyList<DirectState> Devices => input?.Devices ?? Empty;
        internal static string Status => input?.Status ?? failure ?? "Waiting for game focus";

        static void Close()
        {
            input?.Dispose();
            input=null;
            lastFrame=-1;
        }
        internal static void SetPicker(bool open)
        {
            EndGameInput();
            picking=open;
            Close();
            retryAt=0;
            failure=null;
        }
        internal static void BeforeFlight(Config cfg,bool inMission)
        {
            if (picking) return;
            if(!inMission || !cfg.Enabled.Value || !cfg.Extended.Any || RadioSettingsMenu.IsOpen || !Application.isFocused)
            {
                EndGameInput();
                if(input!=null)Close();
                return;
            }
            bool windows=false, native=false;
            foreach(var key in cfg.Extended.Active)
                if(key.IsGame)native=true;else windows=true;
            if(native){
                if(gameFrame!=Time.frameCount){
                    game.Sample(Time.unscaledTime,cfg.Extended);
                    gameFrame=Time.frameCount;
                }
            }else EndGameInput();
            if(windows) Sample();
            else if(input!=null)Close();
        }
        internal static void Sample()
        {
            if(lastFrame==Time.frameCount)return;
            if(!Application.isFocused){Close();return;}
            float now=Time.unscaledTime;
            if(input==null && now<retryAt)return;
            if(Environment.OSVersion.Platform!=PlatformID.Win32NT)
            {failure="Windows DirectInput is unavailable on this platform.";return;}
            try
            {
                var window=WindowsJoystick.GameWindow();
                if(window==IntPtr.Zero){Close();return;}
                if(input!=null && input.Window!=window && now<retryAt){Close();return;}
                if(input==null || input.Window!=window || (input.Devices.Count==0 && now>=retryAt))
                {
                    Close();
                    input=new WindowsJoystick();
                    input.Start(window);
                    retryAt=now+5;
                }
                input.Tick();
                lastFrame=Time.frameCount;
            }
            catch(Exception ex)
            {
                Close();
                failure="DirectInput unavailable ("+ex.GetType().Name+"). Use the standard picker.";
                retryAt=now+10;
            }
        }
        internal static bool Signal(DirectBinding binding,bool edge)
        {
            return !picking && Application.isFocused && !RadioSettingsMenu.IsOpen &&
                (binding.IsGame ? gameFrame==Time.frameCount && game.Signal(binding,edge)
                                : lastFrame==Time.frameCount && DirectPicker.Read(Devices,binding,edge));
        }
        // Only action edges enter this filter. Leave the picker, raw diagnostics
        // and both hold-to-talk paths independent of menu repeat suppression.
        static readonly Dictionary<ConfigEntry<KeyboardShortcut>,float> lastPress =
            new Dictionary<ConfigEntry<KeyboardShortcut>,float>();
        internal static bool Down(Config cfg, ConfigEntry<KeyboardShortcut> entry)
        {
            bool pressed = cfg.Extended.Get(entry,out var binding) ? Signal(binding,true) : RadioShortcut.Down(entry.Value);
            if (!pressed) return false;
            float now = Time.unscaledTime;
            bool seen = lastPress.TryGetValue(entry,out float previous);
            // Count rejected pulses too so a chattering switch cannot walk
            // through the menu by producing a fresh command every 200 ms.
            lastPress[entry] = now;
            return !seen || now < previous || now >= previous + cfg.RadioRepeatDelayMs.Value / 1000f;
        }
        internal static bool Held(Config cfg,ConfigEntry<KeyCode> entry) =>
            cfg.Extended.Get(entry,out var binding) ? Signal(binding,false) : UnityInput.Current.GetKey(entry.Value);
    }
}
