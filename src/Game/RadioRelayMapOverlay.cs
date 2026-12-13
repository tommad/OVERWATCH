using System;using System.Collections.Generic;using HarmonyLib;using TMPro;using UnityEngine;using UnityEngine.UI;
namespace RadioChatter.Game {
 [HarmonyPatch(typeof(DynamicMap),"UpdateIcons")]
 internal static class RadioRelayMapOverlay {
  sealed class Entry {internal GameObject Ring,Caption,Badge;internal RadioRelayRingGraphic Graphic;internal RadioRelayBadgeGraphic Antenna;internal TextMeshProUGUI Text;internal string Label;internal bool Used;internal int State=-1;internal float Range=-1;}
  static readonly Dictionary<ulong,Entry> Entries=new Dictionary<ulong,Entry>();static readonly List<ulong> Remove=new List<ulong>();static DynamicMap _map,_failedMap;
  static DynamicMap _hoverMap;static MapIcon _hoverIcon;
  internal static void HoverEnter(DynamicMap map,MapIcon icon){_hoverMap=map;_hoverIcon=icon;HideGraphics();}
  internal static void HoverExit(DynamicMap map){if(_hoverMap!=map)return;_hoverMap=null;_hoverIcon=null;HideGraphics();}
  static void HideGraphics(){foreach(var e in Entries.Values){if(e.Ring!=null)e.Ring.SetActive(false);if(e.Caption!=null)e.Caption.SetActive(false);}}
  static void Postfix(DynamicMap __instance){
   if(_failedMap!=null&&_failedMap==__instance)return;
   try{Render(__instance);}catch(Exception e){_failedMap=__instance;Clear();Plugin.Log?.LogWarning("Radio coverage overlay disabled after error; native map controls retained: "+e.Message);}
  }
  static void Render(DynamicMap map){
   var cfg=Plugin.Cfg;if(map==null||map.iconLayer==null)return;
   if(_map!=map){Clear(false);_map=map;}
   var canvas=map.iconLayer.GetComponentInParent<Canvas>();
   if(canvas==null||cfg==null||!cfg.Enabled.Value||!cfg.RadioReceptionEnabled.Value||!cfg.RadioRelayMapCoverage.Value||!RadioReceptionWorld.Enabled||!map.isActiveAndEnabled){Clear();return;}
   float factor=map.mapDisplayFactor;if(float.IsNaN(factor)||float.IsInfinity(factor)||factor<=0){Clear();return;}
   foreach(var e in Entries.Values)e.Used=false;
   Transform parent=map.iconLayer.transform;var cs=canvas.transform.lossyScale;var ps=parent.lossyScale;
   var inv=new Vector3(Mathf.Abs(cs.x)/Mathf.Max(.000001f,Mathf.Abs(ps.x)),Mathf.Abs(cs.y)/Mathf.Max(.000001f,Mathf.Abs(ps.y)),1);
   uint hovered=0;int hoveredField=0;
   if(_hoverMap==map&&_hoverIcon!=null&&_hoverIcon.isActiveAndEnabled&&_hoverIcon.gameObject.activeInHierarchy&&_hoverIcon.transform.IsChildOf(parent)){
    if(_hoverIcon is UnitMapIcon unitIcon&&unitIcon.unit!=null)hovered=GameAdapter.PersistentId(unitIcon.unit);
    if(_hoverIcon is AirbaseMapIcon baseIcon&&baseIcon.airbase!=null)hoveredField=baseIcon.airbase.GetInstanceID();
   }
   foreach(var relay in RadioReceptionWorld.Coverage.Relays){
    if(!RadioRelayPolicy.MapVisible(relay))continue;
    if(float.IsNaN(relay.Position.x)||float.IsInfinity(relay.Position.x)||float.IsNaN(relay.Position.z)||float.IsInfinity(relay.Position.z))continue;
    if(!Entries.TryGetValue(relay.Key,out var e)||e.Ring==null||e.Caption==null||e.Badge==null){
     if(e!=null)Destroy(e);
     e=new Entry();Entries[relay.Key]=e;
     e.Ring=new GameObject("Radio relay coverage "+relay.Id,typeof(RectTransform),typeof(CanvasRenderer),typeof(RadioRelayRingGraphic));e.Ring.layer=map.iconLayer.layer;e.Ring.transform.SetParent(parent,false);
     var rect=(RectTransform)e.Ring.transform;rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);rect.sizeDelta=new Vector2(2,2);
     e.Graphic=e.Ring.GetComponent<RadioRelayRingGraphic>();e.Graphic.raycastTarget=false;
     e.Caption=new GameObject("Radio relay state "+relay.Id,typeof(RectTransform),typeof(CanvasRenderer),typeof(TextMeshProUGUI));e.Caption.layer=map.iconLayer.layer;e.Caption.transform.SetParent(parent,false);
     e.Text=e.Caption.GetComponent<TextMeshProUGUI>();var native=canvas.GetComponentInChildren<TextMeshProUGUI>(true);if(native!=null&&native.font!=null)e.Text.font=native.font;
     e.Text.fontSize=9;e.Text.enableWordWrapping=false;e.Text.richText=false;e.Text.raycastTarget=false;e.Text.alignment=TextAlignmentOptions.Left;e.Text.overflowMode=TextOverflowModes.Overflow;e.Text.rectTransform.pivot=new Vector2(0,.5f);e.Text.rectTransform.sizeDelta=new Vector2(230,18);
     e.Badge=new GameObject("Radio relay antenna "+relay.Id,typeof(RectTransform),typeof(CanvasRenderer),typeof(RadioRelayBadgeGraphic));e.Badge.layer=map.iconLayer.layer;e.Badge.transform.SetParent(parent,false);
     var badgeRect=(RectTransform)e.Badge.transform;badgeRect.anchorMin=badgeRect.anchorMax=badgeRect.pivot=new Vector2(.5f,.5f);badgeRect.sizeDelta=new Vector2(10,10);e.Antenna=e.Badge.GetComponent<RadioRelayBadgeGraphic>();e.Antenna.raycastTarget=false;
    }
    float baseRange=RadioRelayPolicy.RangeKm(relay,cfg.RadioRelayRangeKm.Value,cfg.RadioAirRelayRangeKm.Value,cfg.RadioNavalRelayRangeKm.Value,cfg.RadioAirfieldRelayRangeKm.Value,cfg.RadioCommandPostRelayRangeKm.Value);
    float range=ReceptionPolicy.RadiusMeters(RadioRuntime.RecognitionSnapshot?.Player.AltitudeAglM??0,relay.HeightM,baseRange)/1000;
    bool showRange=(hovered!=0&&!relay.CommandPost&&relay.Id==hovered)||(hoveredField!=0&&relay.Airfield&&relay.AirbaseId==hoveredField);
    e.Used=true;e.Ring.SetActive(showRange);e.Caption.SetActive(showRange);e.Badge.SetActive(true);float radius=range*1000*factor;
    e.Ring.transform.localPosition=new Vector3(relay.Position.x*factor,relay.Position.z*factor,0);e.Ring.transform.localRotation=Quaternion.identity;e.Ring.transform.localScale=Vector3.one*radius;e.Ring.transform.SetAsFirstSibling();
    float canvasRadius=radius*Mathf.Max(Mathf.Abs(ps.x),Mathf.Abs(ps.y))/Mathf.Max(.000001f,Mathf.Max(Mathf.Abs(cs.x),Mathf.Abs(cs.y)));
    e.Graphic.Style(relay.Operational,Mathf.Clamp(1.25f/Mathf.Max(1,canvasRadius),.0001f,.25f));
    e.Caption.transform.localScale=inv;e.Caption.transform.rotation=canvas.transform.rotation;e.Caption.transform.position=parent.TransformPoint(e.Ring.transform.localPosition)+canvas.transform.right*10*Mathf.Abs(cs.x)-canvas.transform.up*13*Mathf.Abs(cs.y);
    e.Badge.transform.localScale=inv;e.Badge.transform.rotation=canvas.transform.rotation;e.Badge.transform.position=parent.TransformPoint(e.Ring.transform.localPosition)+canvas.transform.right*9*Mathf.Abs(cs.x)+canvas.transform.up*8*Mathf.Abs(cs.y);e.Badge.transform.SetAsLastSibling();
    e.Antenna.color=relay.Operational?new Color(.38f,1,.48f,.95f):new Color(.55f,.55f,.55f,.8f);
    string label=RadioReceptionWorld.RelayName(relay);int state=(relay.Operational?1:0)+(relay.Airborne?2:0)+(relay.Naval?4:0);if(e.State!=state||e.Range!=range||e.Label!=label){e.Text.text=label+" · "+RadioRelayPolicy.MapLabel(relay,range);e.Label=label;e.State=state;e.Range=range;e.Text.color=relay.Operational?new Color(1,1,1,.9f):new Color(.65f,.65f,.65f,.65f);}
   }
   Remove.Clear();foreach(var pair in Entries)if(!pair.Value.Used)Remove.Add(pair.Key);foreach(ulong id in Remove){Destroy(Entries[id]);Entries.Remove(id);}
  }
  static void Destroy(Entry e){if(e.Ring!=null)UnityEngine.Object.Destroy(e.Ring);if(e.Caption!=null)UnityEngine.Object.Destroy(e.Caption);if(e.Badge!=null)UnityEngine.Object.Destroy(e.Badge);}
  internal static void Clear(bool resetHover=true){foreach(var e in Entries.Values)Destroy(e);Entries.Clear();Remove.Clear();_map=null;if(resetHover){_hoverMap=null;_hoverIcon=null;}}
 }
 [HarmonyPatch(typeof(DynamicMap),"DisplayTooltip",new Type[]{typeof(MapIcon)})]
 internal static class RadioRelayHoverEnterPatch {static void Postfix(DynamicMap __instance,MapIcon __0)=>RadioRelayMapOverlay.HoverEnter(__instance,__0);}
 [HarmonyPatch(typeof(DynamicMap),"HideTooltip")]
 internal static class RadioRelayHoverExitPatch {static void Postfix(DynamicMap __instance)=>RadioRelayMapOverlay.HoverExit(__instance);}
 public sealed class RadioRelayBadgeGraphic:MaskableGraphic {
  void Line(VertexHelper mesh,Vector2 from,Vector2 to,float width){Vector2 side=new Vector2(-(to-from).y,(to-from).x).normalized*(width*.5f);int start=mesh.currentVertCount;mesh.AddVert(from-side,color,Vector2.zero);mesh.AddVert(from+side,color,Vector2.zero);mesh.AddVert(to+side,color,Vector2.zero);mesh.AddVert(to-side,color,Vector2.zero);mesh.AddTriangle(start,start+1,start+2);mesh.AddTriangle(start,start+2,start+3);}
  void Arc(VertexHelper mesh,float radius){const int steps=6;for(int i=0;i<steps;i++){float a=(25+i*130f/steps)*Mathf.Deg2Rad,b=(25+(i+1)*130f/steps)*Mathf.Deg2Rad;Line(mesh,new Vector2(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius-1),new Vector2(Mathf.Cos(b)*radius,Mathf.Sin(b)*radius-1),1);}}
  protected override void OnPopulateMesh(VertexHelper mesh){mesh.Clear();Line(mesh,new Vector2(0,-4),new Vector2(0,1),1.2f);Line(mesh,new Vector2(-2,-4),new Vector2(2,-4),1);Arc(mesh,2.5f);Arc(mesh,4.5f);}
 }
 public sealed class RadioRelayRingGraphic:MaskableGraphic {
  bool _active=true;float _width=.01f;
  internal void Style(bool active,float width){if(_active==active&&Mathf.Abs(_width-width)<.00001f)return;_active=active;_width=width;SetVerticesDirty();}
  protected override void OnPopulateMesh(VertexHelper mesh){
   mesh.Clear();const int segments=96;var rect=GetPixelAdjustedRect();Vector2 c=rect.center;float r=Mathf.Min(rect.width,rect.height)*.5f;Color border=_active?new Color(1,1,1,.48f):new Color(.65f,.65f,.65f,.23f);Color fill=new Color(1,1,1,_active?.018f:0);
   mesh.AddVert(new Vector3(c.x,c.y,0),fill,Vector2.zero);
   for(int i=0;i<=segments;i++){float a=i*Mathf.PI*2/segments,x=Mathf.Cos(a),y=Mathf.Sin(a);mesh.AddVert(new Vector3(c.x+x*r,c.y+y*r,0),fill,Vector2.zero);mesh.AddVert(new Vector3(c.x+x*r*(1-_width),c.y+y*r*(1-_width),0),border,Vector2.zero);mesh.AddVert(new Vector3(c.x+x*r,c.y+y*r,0),border,Vector2.zero);}
   for(int i=0;i<segments;i++){int a=1+i*3,b=a+3;if(_active)mesh.AddTriangle(0,a,b);if(!_active&&i%2!=0)continue;mesh.AddTriangle(a+1,a+2,b+2);mesh.AddTriangle(a+1,b+2,b+1);}
  }
 }
}
