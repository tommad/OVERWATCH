using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
namespace RadioChatter.Game {
 // Deliberately samples only configured radio/PTT controls in a focused mission.
 // No text input, global hooks, clipboard, or keys from other applications.
 internal static class RadioInputDiagnostics {
  static readonly Dictionary<string,bool> Held=new Dictionary<string,bool>();
  static bool _focused,_started;static float _window;static int _events;
  internal static void Reset(){Held.Clear();_started=false;_events=0;}
  static void Write(string text){
   float now=Time.unscaledTime;if(now-_window>10f){_window=now;_events=0;}
   if(_events++<40)Plugin.Log?.LogInfo("Radio input diagnostic: "+text);
  }
  static bool Key(KeyCode key)=>key!=KeyCode.None&&UnityInput.Current.GetKey(key);
  static void Probe(string action,KeyCode key,bool matched,bool transmitting,string channel){
   bool held=Key(key);bool previous=Held.TryGetValue(action,out bool old)&&old;
   if(held==previous)return;Held[action]=held;
   string modifiers=" ctrl="+(Key(KeyCode.LeftControl)||Key(KeyCode.RightControl))+" shift="+(Key(KeyCode.LeftShift)||Key(KeyCode.RightShift))+" alt="+(Key(KeyCode.LeftAlt)||Key(KeyCode.RightAlt));
   string reason=!held?"released":transmitting&&action.StartsWith("channel_")?"blocked_by_ptt":matched?"shortcut_matched":"shortcut_not_matched";
   Write("action="+action+" binding="+key+" held="+held+" shortcut="+matched+" ptt="+transmitting+" channel="+channel+" result="+reason+modifiers);
  }
  static void Shortcut(string action,KeyboardShortcut shortcut,bool ptt,string channel){Probe(action,shortcut.MainKey,RadioShortcut.Down(shortcut),ptt,channel);}
  internal static void Tick(Config cfg,bool mission,bool ptt,string channel){
   if(cfg==null||!cfg.RadioInputDiagnostics.Value||!mission){Reset();return;}
   bool focused=Application.isFocused;
   if(!_started||focused!=_focused){_started=true;_focused=focused;Held.Clear();Write("game_focus="+focused+" ptt="+ptt+" channel="+channel);}
   if(!focused)return;
   Shortcut("channel_next",cfg.RadioChannelNext.Value,ptt,channel);Shortcut("channel_previous",cfg.RadioChannelPrevious.Value,ptt,channel);
   Shortcut("monitor_selected",cfg.RadioMonitorSelectedToggle.Value,ptt,channel);Shortcut("command_priority",cfg.RadioMonitorCommandToggle.Value,ptt,channel);
   Probe("ptt_selected",cfg.VoicePushToTalkKey.Value,Key(cfg.VoicePushToTalkKey.Value),ptt,channel);
   Probe("ptt_air",cfg.VoiceAirPushToTalkKey.Value,Key(cfg.VoiceAirPushToTalkKey.Value),ptt,channel);
  }
 }
}
