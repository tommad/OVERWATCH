using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using Overwatch.Comms;
namespace Overwatch.Game {
 internal static class TowerCoveragePolicy {internal const float RangeMeters=35000;internal static bool Visible(bool friendly,bool hasTower,bool attached)=>friendly&&hasTower&&!attached;}
 [HarmonyPatch(typeof(DynamicMap),"UpdateIcons")]
 internal static class TowerCoverageMap {
  sealed class Entry {internal GameObject Object;internal TowerAirspaceGraphic Graphic;internal bool Seen;}
  static readonly Dictionary<string,Entry> Entries=new Dictionary<string,Entry>();
  static readonly List<string> Remove=new List<string>();
  static readonly Dictionary<int,Entry> Ships=new Dictionary<int,Entry>();
  static readonly Dictionary<int,CarrierTowerRing> Rings=new Dictionary<int,CarrierTowerRing>();
  static readonly List<int> RemoveShips=new List<int>();
  static int _activeShip;
  static DynamicMap _map;static int _mission,_faction;
  static TowerAirspaceLayout _drawnLayout;static float _drawnFactor,_drawnWidth;static string _drawnController;
  static void Postfix(DynamicMap __instance){try{Render(__instance);}catch(Exception error){Clear();Plugin.Log?.LogWarning("Tower airspace overlay paused; map controls retained: "+error.GetType().Name);}}
  internal static void Clear(){foreach(var entry in Entries.Values)if(entry.Object!=null)UnityEngine.Object.Destroy(entry.Object);Entries.Clear();
   foreach(var entry in Ships.Values)if(entry.Object!=null)UnityEngine.Object.Destroy(entry.Object);
   Ships.Clear();Rings.Clear();RemoveShips.Clear();_activeShip=0;_map=null;_drawnLayout=null;_drawnController=null;}
  static void Render(DynamicMap map){
   if(map==null||map.iconLayer==null||!map.isActiveAndEnabled)return;
   var cfg=Plugin.Cfg;var world=RadioRuntime.RecognitionSnapshot;
   if(cfg==null||!cfg.Enabled.Value||!cfg.TowerAirspaceEnabled.Value||world==null||!world.InMission){Clear();return;}
   TowerControlWorld.Tick(cfg,world);
   if(_map!=map||_mission!=world.MissionInstanceId||_faction!=world.LocalFactionInstanceId){Clear();_map=map;_mission=world.MissionInstanceId;_faction=world.LocalFactionInstanceId;}
   float factor=map.mapDisplayFactor;if(!TowerAirspacePolicy.Finite(factor)||factor<=0)return;
   var parent=map.iconLayer.transform;var canvas=parent.GetComponentInParent<Canvas>();if(canvas==null)return;
   float mapToCanvas=Mathf.Abs(parent.lossyScale.x)/Mathf.Max(.000001f,Mathf.Abs(canvas.transform.lossyScale.x));
   float width=1.1f/Mathf.Max(.000001f,mapToCanvas);
   // The land layout is cached. Moving ships still need a position update every map tick.
   _activeShip=CarrierTowerRing.Collect(world,factor,Rings);
   DrawShips(map,parent,factor,width);
   string controller=_activeShip!=0?null:TowerControlWorld.Current?.Key;
   if(_drawnLayout==TowerControlWorld.Layout&&_drawnFactor==factor&&_drawnWidth==width&&_drawnController==controller)return;
   foreach(var entry in Entries.Values)entry.Seen=false;
   var visible=new List<TowerAirspaceArea>(TowerControlWorld.Layout.ApproachAreas);
   // Local tower sectors remain visible at every map zoom, alongside approach areas.
   visible.AddRange(TowerControlWorld.Layout.LocalAreas);
   var edges=new HashSet<string>(StringComparer.Ordinal);
   foreach(var area in visible.OrderByDescending(Priority).ThenBy(x=>x.Site.Name,StringComparer.Ordinal))Draw(map,area,factor,width,parent,edges);
   Remove.Clear();foreach(var pair in Entries)if(!pair.Value.Seen)Remove.Add(pair.Key);
   foreach(string key in Remove){if(Entries[key].Object!=null)UnityEngine.Object.Destroy(Entries[key].Object);Entries.Remove(key);}
   _drawnLayout=TowerControlWorld.Layout;_drawnFactor=factor;_drawnWidth=width;_drawnController=controller;
  }
  static Entry NewEntry(DynamicMap map,Transform parent,string name){
   var obj=new GameObject("Radio control area "+name,typeof(RectTransform),typeof(CanvasRenderer),typeof(TowerAirspaceGraphic));
   obj.layer=map.iconLayer.layer;
   var rect=(RectTransform)obj.transform;
   rect.SetParent(parent,false);
   rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);
   rect.localRotation=Quaternion.identity;rect.localScale=Vector3.one;
   rect.SetAsFirstSibling();
   var graphic=obj.GetComponent<TowerAirspaceGraphic>();
   graphic.raycastTarget=false;
   return new Entry{Object=obj,Graphic=graphic};
  }
  static void DrawShips(DynamicMap map,Transform parent,float factor,float width){
   foreach(var pair in Rings){
    if(!Ships.TryGetValue(pair.Key,out var entry)||entry.Object==null)
     Ships[pair.Key]=entry=NewEntry(map,parent,"carrier/"+pair.Key);
    var ring=pair.Value;
    var rect=(RectTransform)entry.Object.transform;
    rect.localPosition=new Vector3(ring.X,ring.Z,0);
    float stroke=width*(ring.Selected?1.8f:1.15f);
    float size=Mathf.Max(2,2*(ring.Radius+stroke));
    rect.sizeDelta=new Vector2(size,size);
    entry.Graphic.Set(CarrierTowerRing.Outline,null,0,0,factor,stroke,true,ring.Selected,false,true);
   }
   RemoveShips.Clear();
   foreach(var ship in Ships)if(!Rings.ContainsKey(ship.Key))RemoveShips.Add(ship.Key);
   foreach(int id in RemoveShips){
    if(Ships[id].Object!=null)UnityEngine.Object.Destroy(Ships[id].Object);
    Ships.Remove(id);
   }
  }
  static bool Selected(TowerAirspaceArea area)=>_activeShip==0&&TowerControlWorld.Current!=null&&(area.Approach?TowerControlWorld.Current.Site.Parent==area.Site.Name:!TowerControlWorld.Current.Approach&&TowerControlWorld.Current.Site.Id==area.Site.Id);
  static int Priority(TowerAirspaceArea area)=>!area.Site.Operational?4:Selected(area)?area.Approach?2:3:area.Approach?0:1;
  static string Vertex(AirspacePoint point)=>Math.Round(point.X,2).ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+","+Math.Round(point.Z,2).ToString("F2",System.Globalization.CultureInfo.InvariantCulture);
  static void Draw(DynamicMap map,TowerAirspaceArea area,float factor,float width,Transform parent,HashSet<string> edges){
   if(!area.Site.Friendly||area.Boundary==null||area.Boundary.Length<3)return;
   string key=(area.Approach?"approach/":"tower/")+area.Site.Name;
   if(!Entries.TryGetValue(key,out var entry)||entry.Object==null){
    Entries[key]=entry=NewEntry(map,parent,key);
   }
   double minX=double.PositiveInfinity,maxX=double.NegativeInfinity,minZ=double.PositiveInfinity,maxZ=double.NegativeInfinity;
   foreach(var point in area.Boundary){minX=Math.Min(minX,point.X);maxX=Math.Max(maxX,point.X);minZ=Math.Min(minZ,point.Z);maxZ=Math.Max(maxZ,point.Z);}
   double centerX=(minX+maxX)*.5,centerZ=(minZ+maxZ)*.5;
   var rect=(RectTransform)entry.Object.transform;
   rect.localPosition=new Vector3((float)centerX*factor,(float)centerZ*factor,0);
   rect.sizeDelta=new Vector2(Mathf.Max(2,(float)(maxX-minX)*factor+width*2),Mathf.Max(2,(float)(maxZ-minZ)*factor+width*2));
   var mask=new bool[area.Boundary.Length];
   for(int i=0;i<mask.Length;i++){string a=Vertex(area.Boundary[i]),b=Vertex(area.Boundary[(i+1)%mask.Length]);mask[i]=edges.Add(string.CompareOrdinal(a,b)<0?a+"/"+b:b+"/"+a);}
   entry.Graphic.Set(area.Boundary,mask,centerX,centerZ,factor,width,area.Site.Operational,Selected(area),area.Approach);rect.SetAsFirstSibling();entry.Seen=true;
  }
 }
 public sealed class TowerAirspaceGraphic:MaskableGraphic {
  AirspacePoint[] _points;bool[] _mask;double _x,_z;float _factor,_width;bool _online,_selected,_approach,_carrier;
  internal void Set(AirspacePoint[] points,bool[] mask,double x,double z,float factor,float width,bool online,bool selected,bool approach,bool carrier=false){
   if(_points==points&&_carrier==carrier&&(_mask==mask||_mask!=null&&mask!=null&&_mask.SequenceEqual(mask))&&_x==x&&_z==z&&_factor==factor&&Mathf.Abs(_width-width)<.001f&&_online==online&&_selected==selected&&_approach==approach)return;
   _points=points;_mask=mask;_x=x;_z=z;_factor=factor;_width=width;_online=online;_selected=selected;_approach=approach;_carrier=carrier;SetVerticesDirty();
  }
  protected override void OnPopulateMesh(VertexHelper mesh){
   mesh.Clear();if(_points==null||_points.Length<3)return;
   Color color=!_online?new Color(.58f,.61f,.6f,.62f):_selected?new Color(.43f,.8f,1f,.82f):new Color(1,1,1,_approach ? .45f : .32f);
   if(_carrier)color=_selected?new Color(.32f,1f,.96f,.98f):new Color(.22f,.88f,.88f,.62f);
   for(int i=0;i<_points.Length;i++){
    if(_mask!=null&&!_mask[i])continue;
    var p=_points[i];var q=_points[(i+1)%_points.Length];Vector2 a=new Vector2((float)(p.X-_x)*_factor,(float)(p.Z-_z)*_factor),b=new Vector2((float)(q.X-_x)*_factor,(float)(q.Z-_z)*_factor);
    float length=Vector2.Distance(a,b);if(length<.001f)continue;Vector2 direction=(b-a)/length,normal=new Vector2(-direction.y,direction.x)*_width*.5f;
    if(_online){Segment(mesh,a,b,normal,color);continue;}
    float dash=Mathf.Max(_width*7,.1f);for(float offset=0;offset<length;offset+=dash*1.8f)Segment(mesh,a+direction*offset,a+direction*Mathf.Min(length,offset+dash),normal,color);
   }
  }
  static void Segment(VertexHelper mesh,Vector2 a,Vector2 b,Vector2 normal,Color color){int n=mesh.currentVertCount;mesh.AddVert(a-normal,color,Vector2.zero);mesh.AddVert(a+normal,color,Vector2.zero);mesh.AddVert(b+normal,color,Vector2.zero);mesh.AddVert(b-normal,color,Vector2.zero);mesh.AddTriangle(n,n+1,n+2);mesh.AddTriangle(n,n+2,n+3);}
 }
}
