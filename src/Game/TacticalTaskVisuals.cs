using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace RadioChatter.Game
{
    internal static class TacticalTaskVisual
    {
        internal static bool Active;
        internal static GPos Position;
        internal static string Label;
        internal static string MapCaption;
        internal static FormationKind MapKind;
        internal static uint MapTargetId;
        internal static float RadiusM=1000;
        internal static void Set(bool active,GPos position,string label,float radius)
        {Active=active;Position=position;Label=label;RadiusM=radius;}
        internal static void Clear(){Active=false;Label=null;MapCaption=null;MapTargetId=0;}
        internal static void DescribeMap(string caption,FormationKind kind,uint target=0){MapCaption=caption;MapKind=kind;MapTargetId=target;}
    }

    [HarmonyPatch(typeof(DynamicMap),"UpdateIcons")]
    internal static class TacticalMapOverlayPatch
    {
        private sealed class Entry
        { internal GameObject Circle,LabelObject;internal SupportCircleGraphic Graphic;internal TextMeshProUGUI Text;internal bool Used;internal NativeFormationMarker Native; }
        private static readonly Dictionary<string,Entry> Entries=new Dictionary<string,Entry>();
        private static readonly List<string> Remove=new List<string>();
        private static readonly HashSet<string> Named=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static DynamicMap _map;
        private static DynamicMap _failedMap;
        private static readonly TacticalLabelLayout LabelBounds=new TacticalLabelLayout();
        internal static Type MarkerGraphicType(bool brackets)=>brackets?typeof(AssignedTrackGraphic):typeof(SupportCircleGraphic);
        internal static bool UsesNativeMarker(bool red,string key)=>!red||key=="mission";
        private static void Postfix(DynamicMap __instance)
        {
            if(_failedMap!=null&&_failedMap==__instance)return;
            try{Render(__instance);}catch(Exception error){_failedMap=__instance;try{Clear();}catch{}Plugin.Log?.LogWarning("Tactical map overlay disabled after error; native map controls retained: "+error.Message);}
        }
        private static void Render(DynamicMap __instance)
        {
            var cfg=Plugin.Cfg;if(cfg==null||__instance==null||__instance.iconLayer==null)return;
            if(_map!=__instance){Clear();_map=__instance;}
            var canvas=__instance.iconLayer.transform.GetComponentInParent<Canvas>();
            if(canvas==null){Clear();return;}
            foreach(var entry in Entries.Values)entry.Used=false;
            LabelBounds.Clear();
            float factor=__instance.mapDisplayFactor;
            if(cfg.Enabled.Value && factor>0 && !float.IsNaN(factor)&&!float.IsInfinity(factor))
            {
                // Standalone tasks share the compact native convoy marker layout.
                // Assists retain their blue friendly cue and hostile track brackets.
                if(cfg.MissionMapZone.Value&&CounterBatterySearchVisual.Active)
                    Draw(__instance,canvas,"counterbattery-search",CounterBatterySearchVisual.Position,CounterBatterySearchVisual.Radius,"Counter-battery search — approximate",true,false);
                if(cfg.MissionMapZone.Value&&TacticalTaskVisual.Active)
                    Draw(__instance,canvas,"mission",TacticalTaskVisual.Position,0,TacticalTaskVisual.MapCaption??"Strike task",true,false);
                if(cfg.CasBriefings.Value&&cfg.CasTrackMarkers.Value)foreach(var t in CasTrackVisuals.Visible)
                    if(!cfg.MissionMapZone.Value||!TacticalTaskVisual.Active||t.Id!=TacticalTaskVisual.MapTargetId)Draw(__instance,canvas,"cas:"+t.Id,t.Position,0,t.Track,true,true);
                if(cfg.FriendlyFormationLabels.Value&&FriendlyTacticalRegistry.Current.Active)
                {
                    Named.Clear();
                    foreach(var caller in NavalAssistVisuals.Labels)
                        if(Named.Add(caller.Callsign))Draw(__instance,canvas,"naval:"+caller.Id,caller.Position,0,caller.Callsign,false,true);
                    foreach(var caller in FriendlyTacticalRegistry.Current.SupportLabels)
                    {
                        if(Named.Add(caller.Callsign))Draw(__instance,canvas,"support:"+caller.Id,caller.Position,0,caller.Callsign,false,true);
                    }
                    foreach(var group in FriendlyTacticalRegistry.Current.Groups)
                        if(group.Members.Count>0 && Named.Add(group.Callsign))Draw(__instance,canvas,"group:"+group.Id,FriendlyTacticalRegistry.Current.LabelPosition(group),0,group.Callsign,false,true);
                }
            }
            Remove.Clear();foreach(var pair in Entries)if(!pair.Value.Used)Remove.Add(pair.Key);
            foreach(string key in Remove){Destroy(Entries[key]);Entries.Remove(key);}
        }
        private static void Draw(DynamicMap map,Canvas canvas,string key,GPos position,float radius,string label,bool red,bool hideRing)
        {
            Transform parent=map.iconLayer.transform;
            if(UsesNativeMarker(red,key))
            {
                if(!Entries.TryGetValue(key,out var nativeEntry))
                {
                    var native=NativeFormationMarker.Create(parent);if(native==null)return;
                    Entries[key]=nativeEntry=new Entry{Native=native};
                }
                nativeEntry.Used=true;
                uint id;int colon=key.IndexOf(':');uint.TryParse(colon<0?"":key.Substring(colon+1),out id);
                var tint=red?new Color(1,.3f,.2f,.95f):new Color(.25f,.72f,1,.95f);
                nativeEntry.Native.Update(map,position,label,red?TacticalTaskVisual.MapKind:FriendlyTacticalRegistry.Current.SymbolKind(id),true,tint);
                var point=canvas.transform.InverseTransformPoint(nativeEntry.Native.Root.transform.position);
                bool show=LabelBounds.Reserve(point.x,point.y+8,Mathf.Max(14,(label??"").Length*2.5f),20,true);
                nativeEntry.Native.Root.SetActive(show);
                return;
            }
            if(!Entries.TryGetValue(key,out var entry))
            {
                entry=new Entry();Entries[key]=entry;
                entry.Circle=new GameObject("RadioChatter zone "+key,typeof(RectTransform),typeof(CanvasRenderer),MarkerGraphicType(hideRing));
                entry.Circle.layer=map.iconLayer.layer;entry.Circle.transform.SetParent(parent,false);
                var rect=(RectTransform)entry.Circle.transform;rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);rect.sizeDelta=new Vector2(2,2);
                if(hideRing){var brackets=entry.Circle.GetComponent<AssignedTrackGraphic>();brackets.raycastTarget=false;brackets.color=new Color(1,.3f,.2f,.95f);}
                else {entry.Graphic=entry.Circle.GetComponent<SupportCircleGraphic>();entry.Graphic.raycastTarget=false;
                    entry.Graphic.FillColor=new Color(.35f,.015f,.01f,.24f);entry.Graphic.BorderColor=new Color(.95f,.16f,.1f,.85f);}
                var nativeText=canvas.GetComponentInChildren<TextMeshProUGUI>(true);
                entry.LabelObject=new GameObject("RadioChatter group label "+key,typeof(RectTransform),typeof(CanvasRenderer),typeof(TextMeshProUGUI));
                entry.LabelObject.layer=map.iconLayer.layer;entry.LabelObject.transform.SetParent(parent,false);
                entry.Text=entry.LabelObject.GetComponent<TextMeshProUGUI>();entry.Text.fontSize=14;entry.Text.alignment=TextAlignmentOptions.Center;
                if(nativeText!=null && nativeText.font!=null)entry.Text.font=nativeText.font;
                entry.Text.enableWordWrapping=false;entry.Text.overflowMode=TextOverflowModes.Overflow;entry.Text.richText=false;entry.Text.raycastTarget=false;
                entry.Text.color=red?new Color(1,.3f,.2f,.95f):new Color(.3f,.75f,1,.95f);
                entry.Text.rectTransform.sizeDelta=new Vector2(260,28);
            }
            entry.Used=true;float scale=Mathf.Clamp(radius,150,key=="counterbattery-search"?100000:5000)*map.mapDisplayFactor;
            entry.Circle.transform.localPosition=new Vector3(position.x*map.mapDisplayFactor,position.z*map.mapDisplayFactor,0);
            entry.Circle.transform.localRotation=Quaternion.identity;entry.Circle.transform.localScale=Vector3.one*scale;
            entry.Circle.transform.SetAsFirstSibling();entry.Circle.SetActive(true);
            var cs=canvas.transform.lossyScale;var ps=parent.lossyScale;
            if(hideRing){entry.Circle.transform.localScale=new Vector3(cs.x/Mathf.Max(.000001f,Mathf.Abs(ps.x)),cs.y/Mathf.Max(.000001f,Mathf.Abs(ps.y)),1);entry.Circle.transform.rotation=canvas.transform.rotation;}
            // Cancel map zoom/rotation, while retaining the canvas's own UI scale.
            entry.LabelObject.transform.localScale=new Vector3(cs.x/Mathf.Max(.000001f,Mathf.Abs(ps.x)),cs.y/Mathf.Max(.000001f,Mathf.Abs(ps.y)),1);
            entry.LabelObject.transform.rotation=canvas.transform.rotation;
            float offset=hideRing?0:scale*Mathf.Max(Mathf.Abs(ps.x),Mathf.Abs(ps.y))+12*cs.y;
            var anchor=parent.TransformPoint(entry.Circle.transform.localPosition)+canvas.transform.up*offset;
            if(hideRing)anchor+=canvas.transform.right*14*cs.x+canvas.transform.up*12*cs.y;
            entry.LabelObject.transform.position=anchor;
            entry.Text.fontSize=key=="counterbattery-search"?10:red?(hideRing?10:14):4.5f;
            entry.Text.alignment=red?TextAlignmentOptions.Center:TextAlignmentOptions.Left;
            entry.Text.rectTransform.pivot=red?new Vector2(.5f,.5f):new Vector2(0,.5f);
            entry.Text.color=red?new Color(1,.3f,.2f,.95f):new Color(1,1,1,.9f);
            var local=canvas.transform.InverseTransformPoint(anchor);
            float width=red?150:Mathf.Max(16,(label??"").Length*2.7f);
            bool visible=LabelBounds.Reserve(local.x+(red?0:width*.5f),local.y,width,red?28:9,red);
            entry.LabelObject.SetActive(visible);
            entry.LabelObject.transform.SetAsLastSibling();entry.Text.text=label??"";
        }
        private static void Destroy(Entry entry)
        {entry.Native?.Destroy();if(entry.Circle!=null)UnityEngine.Object.Destroy(entry.Circle);if(entry.LabelObject!=null)UnityEngine.Object.Destroy(entry.LabelObject);}
        private static void Clear(){foreach(var entry in Entries.Values)Destroy(entry);Entries.Clear();}
    }

    [HarmonyPatch(typeof(UnitMapIcon),"GetInfoText")]
    internal static class FriendlyShipIconInfoPatch
    {
        private static void Postfix(UnitMapIcon __instance,ref string __result)
        {
            if(Plugin.Cfg==null||!Plugin.Cfg.Enabled.Value||!Plugin.Cfg.FriendlyAircraftCallsigns.Value||!FriendlyTacticalRegistry.Current.Active||!(__instance.unit is Ship)||__instance.unit.disabled)return;
            string name=FriendlyTacticalRegistry.Current.AirCallsign(GameAdapter.PersistentId(__instance.unit));
            if(!string.IsNullOrWhiteSpace(name)&&!(__result??"").Contains(name))__result=name.Replace('<','[').Replace('>',']')+"\n"+__result;
        }
    }
    [HarmonyPatch(typeof(MapToolTip),"RefreshGroundUnitTooltip")]
    internal static class FriendlyShipMapTooltipPatch
    {
        private static void Postfix(Unit __0,UnityEngine.UI.Text ___infoText)
        {
            if(Plugin.Cfg==null||!Plugin.Cfg.Enabled.Value||!Plugin.Cfg.FriendlyAircraftCallsigns.Value||!FriendlyTacticalRegistry.Current.Active||___infoText==null||!(__0 is Ship)||__0.disabled)return;
            string name=FriendlyTacticalRegistry.Current.AirCallsign(GameAdapter.PersistentId(__0));
            if(!string.IsNullOrWhiteSpace(name)&&!___infoText.text.Contains(name))___infoText.text+="\n"+name.Replace('<','[').Replace('>',']');
        }
    }

    [HarmonyPatch(typeof(MapToolTip),"RefreshAirUnitTooltip")]
    internal static class FriendlyAircraftMapTooltipPatch
    {
        private static void Postfix(Unit __0,UnityEngine.UI.Text ___infoText)
        {
            if(Plugin.Cfg==null||!Plugin.Cfg.Enabled.Value||!Plugin.Cfg.FriendlyAircraftCallsigns.Value||!FriendlyTacticalRegistry.Current.Active||___infoText==null||!(__0 is Aircraft)||__0.disabled)return;
            string name=FriendlyTacticalRegistry.Current.AirCallsign(GameAdapter.PersistentId(__0));
            if(!string.IsNullOrWhiteSpace(name)&&!___infoText.text.Contains(name))
                ___infoText.text+="\n"+name.Replace('<','[').Replace('>',']');
        }
    }

    internal static class AircraftCallsignText
    {
        internal static string Insert(string native,string code,string callsign)
        {
            if(string.IsNullOrWhiteSpace(callsign)||string.IsNullOrEmpty(code)||string.IsNullOrEmpty(native))return native;
            callsign=callsign.Replace('<','[').Replace('>',']');
            if(native.Contains(callsign))return native;
            int end=native.LastIndexOf(code,StringComparison.Ordinal);if(end<0)return native;end+=code.Length;
            string tail=native.Substring(end);if(tail.StartsWith("\n\n"))tail=tail.Substring(1);
            return native.Substring(0,end)+"\n"+callsign+tail;
        }
    }
    [HarmonyPatch(typeof(CombatHUD),"ShowTargetInfo")]
    internal static class FriendlyAircraftInfoPatch
    {
        private static void Postfix(bool __result,List<Unit> ___targetList,TextMeshProUGUI ___targetInfo)
        {
            if(!__result||Plugin.Cfg==null||!Plugin.Cfg.FriendlyAircraftCallsigns.Value||!Plugin.Cfg.Enabled.Value||!FriendlyTacticalRegistry.Current.Active||___targetInfo==null||___targetList==null||___targetList.Count==0)return;
            var unit=___targetList[0];if(unit==null||unit.disabled||unit.definition==null||unit is Missile)return;
            string name=FriendlyTacticalRegistry.Current.UnitCallsign(GameAdapter.PersistentId(unit));
            string original=___targetInfo.text;
            string updated=AircraftCallsignText.Insert(original,unit.definition.unitName,name);
            if(updated==original)updated=AircraftCallsignText.Insert(original,unit.definition.code,name);
            ___targetInfo.text=updated;
        }
    }
    [HarmonyPatch(typeof(HUDUnitMarker),"UpdatePosition")]
    internal static class FriendlyAircraftLookPatch
    {
        private sealed class Seen {internal HUDUnitMarker Marker;internal float At;}
        private static readonly Dictionary<uint,Seen> Visible=new Dictionary<uint,Seen>();
        private static readonly List<uint> Expired=new List<uint>();
        internal static void Clear(){Visible.Clear();}
        private static GUIStyle _style;
        private static void Postfix(HUDUnitMarker __instance,bool ___hidden)
        {
            if(__instance==null||!(__instance.unit is Aircraft))return;
            uint id=GameAdapter.PersistentId(__instance.unit);
            if(___hidden||__instance.unit.disabled||FriendlyTacticalRegistry.Current.AirCallsign(id)==null){Visible.Remove(id);return;}
            if(!Visible.TryGetValue(id,out var seen))Visible[id]=seen=new Seen();seen.Marker=__instance;seen.At=Time.unscaledTime;
        }
        internal static void Draw(Camera camera)
        {
            if(camera==null||Plugin.Cfg==null||!Plugin.Cfg.FriendlyAircraftCallsigns.Value||!FriendlyTacticalRegistry.Current.Active)return;
            Seen best=null;float score=.995f;Expired.Clear();
            var cameraPosition=camera.transform.position;var cameraForward=camera.transform.forward;
            foreach(var pair in Visible)
            {
                var seen=pair.Value;var marker=seen.Marker;
                if(marker==null||marker.unit==null||marker.unit.disabled||Time.unscaledTime-seen.At>2f){Expired.Add(pair.Key);continue;}
                if(marker.selected||marker.outdated||marker.image==null||!marker.image.isActiveAndEnabled||!marker.image.gameObject.activeInHierarchy)continue;
                var p=GameAdapter.PositionOf(marker.unit);Vector3 world=GlobalPositionExtensions.ToLocalPosition(new GlobalPosition(p.x,p.y,p.z));
                Vector3 direction=(world-cameraPosition).normalized;float dot=Vector3.Dot(cameraForward,direction);
                if(dot>score){score=dot;best=seen;}
            }
            foreach(uint id in Expired)Visible.Remove(id);
            if(best==null)return;
            var pos=GameAdapter.PositionOf(best.Marker.unit);var screen=camera.WorldToScreenPoint(GlobalPositionExtensions.ToLocalPosition(new GlobalPosition(pos.x,pos.y,pos.z)));
            if(screen.z<=0)return;
            if(_style==null)_style=new GUIStyle(GUI.skin.label){alignment=TextAnchor.UpperCenter,fontSize=14};
            var old=GUI.color;GUI.color=new Color(.3f,.75f,1,.95f);
            GUI.Label(new Rect(screen.x-130,Screen.height-screen.y+30,260,24),FriendlyTacticalRegistry.Current.AirCallsign(GameAdapter.PersistentId(best.Marker.unit)),_style);GUI.color=old;
        }
    }
}
