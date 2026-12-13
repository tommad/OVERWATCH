using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
namespace RadioChatter.Game
{
    internal static class GroundSupportMapHighlight
    {
        private static readonly HashSet<uint> Members = new HashSet<uint>();
        private static Unit _markerOwner;
        internal static string Callsign;
        internal static void Set(IEnumerable<uint> members, string callsign)
        {
            if (!string.Equals(Callsign, callsign, System.StringComparison.Ordinal)) _markerOwner = null;
            Members.Clear();
            if (members != null) foreach (uint id in members) Members.Add(id);
            Callsign = callsign;
        }
        internal static bool Matches(Unit unit) => Plugin.Cfg != null && Plugin.Cfg.GroundSupportMapHighlight.Value &&
            unit != null && !unit.disabled && Contains(GameAdapter.PersistentId(unit));
        internal static bool Contains(uint id)
        { if (Members.Contains(id)) return true; foreach (var ship in NavalAssistVisuals.Labels) if (ship.Id == id) return true; return false; }
        internal static bool OwnsMarker(Unit unit)
        {
            if (!Matches(_markerOwner)) _markerOwner = unit;
            return _markerOwner == unit;
        }
        internal static void ReleaseMarker(Unit unit) { if (_markerOwner == unit) _markerOwner = null; }
    }
    [HarmonyPatch(typeof(UnitMapIcon), "UpdateIcon")]
    internal static class GroundSupportMapIconPatch
    {
        private static void Postfix(UnitMapIcon __instance, float __0)
        {
            bool active = GroundSupportMapHighlight.Matches(__instance.unit);
            var badge = __instance.GetComponent<GroundSupportMapBadge>();
            if (!active && badge == null) return;
            if (badge == null) badge = __instance.gameObject.AddComponent<GroundSupportMapBadge>();
            badge.Refresh(__instance, active, __0);
        }
    }
    // UI only. Uses the native exclusion-zone map coordinate/radius convention.
    public sealed class GroundSupportMapBadge : MonoBehaviour
    {
        private GameObject _circle;
        private Unit _unit;
        internal void Refresh(UnitMapIcon icon, bool active, float metersToMapUnits)
        {
            _unit = icon.unit;
            if (!active || !icon.isActiveAndEnabled || !icon.gameObject.activeInHierarchy ||
                icon.iconImage == null || !icon.iconImage.isActiveAndEnabled || icon.transform.parent == null ||
                float.IsNaN(metersToMapUnits) || float.IsInfinity(metersToMapUnits) || metersToMapUnits <= 0)
            { Hide(); return; }
            if (!GroundSupportMapHighlight.OwnsMarker(_unit))
            { if (_circle != null) _circle.SetActive(false); return; }
            if (_circle == null)
            {
                _circle = new GameObject("RadioChatter support circle", typeof(RectTransform), typeof(CanvasRenderer), typeof(SupportCircleGraphic));
                _circle.layer = icon.gameObject.layer;
                _circle.GetComponent<SupportCircleGraphic>().raycastTarget = false;
                var rect = (RectTransform)_circle.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
                rect.pivot = new Vector2(.5f, .5f);
                rect.sizeDelta = new Vector2(2f, 2f);
            }
            // A sibling inherits map zoom, but never vehicle size or heading.
            if (_circle.transform.parent != icon.transform.parent) _circle.transform.SetParent(icon.transform.parent, false);
            _circle.transform.localPosition = icon.transform.localPosition;
            _circle.transform.localRotation = Quaternion.identity;
            float radius = Mathf.Clamp(Plugin.Cfg.GroundSupportMarkerRadiusM.Value, 100f, 2000f);
            _circle.transform.localScale = Vector3.one * (radius * metersToMapUnits);
            _circle.transform.SetAsFirstSibling();
            _circle.SetActive(true);
        }
        private void Hide()
        { if (_circle != null) _circle.SetActive(false); GroundSupportMapHighlight.ReleaseMarker(_unit); }
        private void OnDisable() { Hide(); }
        private void OnDestroy()
        { GroundSupportMapHighlight.ReleaseMarker(_unit); if (_circle != null) Destroy(_circle); }
    }
    public sealed class SupportCircleGraphic : MaskableGraphic
    {
        public Color FillColor = new Color(.12f,.55f,1f,.12f);
        public Color BorderColor = new Color(.15f,.65f,1f,.9f);
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            const int segments = 64;
            Rect rect = GetPixelAdjustedRect(); Vector2 center = rect.center;
            float radius = Mathf.Min(rect.width, rect.height) * .5f;
            Color fill = FillColor, border = BorderColor;
            mesh.AddVert(new Vector3(center.x, center.y, 0), fill, Vector2.zero);
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                float x = Mathf.Cos(angle), y = Mathf.Sin(angle);
                mesh.AddVert(new Vector3(center.x + x * radius * .975f, center.y + y * radius * .975f, 0), fill, Vector2.zero);
                mesh.AddVert(new Vector3(center.x + x * radius * .975f, center.y + y * radius * .975f, 0), border, Vector2.zero);
                mesh.AddVert(new Vector3(center.x + x * radius, center.y + y * radius, 0), border, Vector2.zero);
            }
            for (int i = 0; i < segments; i++)
            {
                int a = 1 + i * 3, b = a + 3;
                mesh.AddTriangle(0, a, b);
                mesh.AddTriangle(a + 1, a + 2, b + 2);
                mesh.AddTriangle(a + 1, b + 2, b + 1);
            }
        }
    }
}
