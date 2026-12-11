using UnityEngine;

namespace RadioChatter.Game
{
    internal static class NavalResupplyVisual
    {
        internal static bool Active;internal static GPos Position;internal static string Callsign;
        internal static void Set(bool active,GPos position,string callsign){Active=active;Position=position;Callsign=callsign;}
        internal static void Clear(){Active=false;Callsign=null;}
    }
    // Read-only navigation cue. Never changes selected targets or targeting state.
    internal static class GroundSupportHud
    {
        private static bool _active;
        private static GPos _position;
        private static string _callsign;
        private static GUIStyle _style;
        internal static void Set(bool active, GPos position, string callsign)
        { _active = active; _position = position; _callsign = callsign; }

        internal static void Draw()
        {
            if (Plugin.Cfg == null || !Plugin.Cfg.Enabled.Value || DynamicMap.mapMaximized) return;
            var manager = CameraStateManager.i;
            Camera camera = manager == null ? Camera.main : manager.mainCamera;
            if (camera == null) return;
            if (_active && Plugin.Cfg.GroundSupportRequests.Value && Plugin.Cfg.GroundSupportHudMarker.Value)
                DrawMarker(camera,_position,"ASSIST "+_callsign,new Color(.2f,.65f,1f,.95f));
            if(NavalResupplyVisual.Active&&Plugin.Cfg.MissionHudMarker.Value)
                DrawMarker(camera,NavalResupplyVisual.Position,"RESUPPLY "+NavalResupplyVisual.Callsign,new Color(.2f,.65f,1f,.95f));
            if (TacticalTaskVisual.Active && Plugin.Cfg.MissionHudMarker.Value&&!CasTrackVisuals.HasMission)
                DrawMarker(camera,TacticalTaskVisual.Position,"TASK "+TacticalTaskVisual.Label,new Color(1f,.2f,.12f,.95f));
            if(Plugin.Cfg.CasBriefings.Value&&Plugin.Cfg.CasTrackMarkers.Value)foreach(var t in CasTrackVisuals.Visible)
                DrawMarker(camera,t.Position,t.Track,new Color(1f,.25f,.15f,.95f));
            FriendlyAircraftLookPatch.Draw(camera);
        }
        private static void DrawMarker(Camera camera,GPos position,string label,Color color)
        {
            Vector3 world = GlobalPositionExtensions.ToLocalPosition(new GlobalPosition(position.x, position.y, position.z));
            Vector3 screen = camera.WorldToScreenPoint(world);
            if (screen.z <= 0 || screen.x < 24 || screen.x > Screen.width - 24 ||
                screen.y < 24 || screen.y > Screen.height - 24) return;
            float x = screen.x, y = Screen.height - screen.y;
            Color old = GUI.color;
            GUI.color = color;
            const float r = 12, arm = 7;
            for (int sx = -1; sx <= 1; sx += 2) for (int sy = -1; sy <= 1; sy += 2)
            {
                GUI.DrawTexture(new Rect(x + sx*r - (sx > 0 ? arm : 0), y + sy*r, arm, 2), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(x + sx*r, y + sy*r - (sy > 0 ? arm : 0), 2, arm), Texture2D.whiteTexture);
            }
            if (_style == null) _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontSize = 14 };
            float km = Vector3.Distance(camera.transform.position, world) / 1000f;
            GUI.Label(new Rect(x - 180, y + 17, 360, 45), label + "\n" + km.ToString("0.0") + " km", _style);
            GUI.color = old;
        }
    }
}
