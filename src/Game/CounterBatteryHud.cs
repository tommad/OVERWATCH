using UnityEngine;
namespace RadioChatter.Game{
 internal static class CounterBatteryHud{
  internal static bool Active;internal static string Phase,Requester;private static GUIStyle _style;
  internal static void Set(bool active,string phase,string requester){Active=active;Phase=phase;Requester=requester;}
  internal static void Draw(){
   if(!Active||Plugin.Cfg==null||!Plugin.Cfg.Enabled.Value||!Plugin.Cfg.MissionHudMarker.Value||DynamicMap.mapMaximized)return;
   if(_style==null)_style=new GUIStyle(GUI.skin.label){fontSize=14,alignment=TextAnchor.UpperRight};
   Color old=GUI.color;GUI.color=new Color(1f,.7f,.25f,.95f);
   GUI.Label(new Rect(Screen.width-410,120,385,70),"COUNTER-BATTERY · "+Phase+"\nRequested by "+Requester,_style);GUI.color=old;
  }
 }
}
