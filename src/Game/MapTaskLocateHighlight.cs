using System;
using HarmonyLib;
using RadioChatter.Comms;
using UnityEngine;
using UnityEngine.UI;

namespace RadioChatter.Game {
 internal sealed class MapTaskLocatePulse {
  const float Duration=6;
  int _mission,_aircraft;uint _target;string _callsign;float _start;bool _active;
  internal void Clear(){_active=false;_callsign=null;}
  internal static bool FriendlyKind(MapTaskKind kind)=>kind==MapTaskKind.Assist||kind==MapTaskKind.Naval||kind==MapTaskKind.CounterBattery||kind==MapTaskKind.BrokenArrow||kind==MapTaskKind.NavalResupply;
  internal bool Begin(MapTaskBoardState board,MapTaskRow row,float now) {
   Clear();if(board==null||board.Mission==0||board.Aircraft==0||row==null||!FriendlyKind(row.Kind)||row.TargetId==0||string.IsNullOrWhiteSpace(row.Callsign)||float.IsNaN(now)||float.IsInfinity(now))return false;
   _mission=board.Mission;_aircraft=board.Aircraft;_target=row.TargetId;_callsign=row.Callsign;_start=now;_active=true;return true;
  }
  internal bool Active(Snapshot s,float now) {
   bool valid=_active&&s!=null&&s.InMission&&s.MissionInstanceId==_mission&&s.Player.Valid&&s.Player.AircraftInstanceId==_aircraft&&!s.Player.Destroyed&&!s.Player.Ejected&&now>=_start&&now<_start+Duration;
   if(!valid)Clear();return valid;
  }
  internal float Opacity(float now)=>.35f+.65f*(float)(.5+.5*Math.Cos((now-_start)*Math.PI*4));
  internal bool Position(Snapshot s,float now,out GPos position) {
   position=default(GPos);if(!Active(s,now))return false;
   foreach(var group in FriendlyTacticalRegistry.Current.Groups)if(string.Equals(group.Callsign,_callsign,StringComparison.OrdinalIgnoreCase)) {
    foreach(var unit in s.UnitLifecycles)if(unit.IsFriendly&&!unit.Disabled&&group.Members.Contains(unit.Id)){position=FriendlyTacticalRegistry.Current.LabelPosition(group);return MapTaskBoardPolicy.Finite(position);}
   }
   foreach(var unit in s.UnitLifecycles)if(unit.IsFriendly&&!unit.Disabled&&unit.Id==_target){position=unit.Position;return MapTaskBoardPolicy.Finite(position);}
   // Never turn a search area's estimate or an enemy position into a blue friendly cue.
   Clear();return false;
  }
 }
 [HarmonyPatch(typeof(DynamicMap),"UpdateIcons")]
 internal static class MapTaskLocateHighlight {
  internal static readonly MapTaskLocatePulse Pulse=new MapTaskLocatePulse();
  static GameObject _ring;static DynamicMap _map;static SupportCircleGraphic _graphic;
  internal static bool Locate(MapTaskBoardState board,MapTaskRow row,out GPos position) {
   float now=Time.unscaledTime;position=default(GPos);
   return Pulse.Begin(board,row,now)&&Pulse.Position(RadioRuntime.RecognitionSnapshot,now,out position);
  }
  static void Hide(){if(_ring!=null)_ring.SetActive(false);}
  static void Postfix(DynamicMap __instance) {
   try {
    var cfg=Plugin.Cfg;float now=Time.unscaledTime;
    if(cfg==null||!cfg.Enabled.Value||__instance==null||__instance.iconLayer==null||!__instance.iconLayer.activeInHierarchy||!Pulse.Position(RadioRuntime.RecognitionSnapshot,now,out var position)){Hide();return;}
    var parent=__instance.iconLayer.transform;var canvas=parent.GetComponentInParent<Canvas>();float factor=__instance.mapDisplayFactor;
    if(canvas==null||factor<=0||float.IsNaN(factor)||float.IsInfinity(factor)){Hide();return;}
    if(_map!=__instance){if(_ring!=null)UnityEngine.Object.Destroy(_ring);_ring=null;_map=__instance;}
    if(_ring==null){
     _ring=new GameObject("OVERWATCH located friendly",typeof(RectTransform),typeof(CanvasRenderer),typeof(SupportCircleGraphic));_ring.layer=parent.gameObject.layer;_ring.transform.SetParent(parent,false);
     var rect=(RectTransform)_ring.transform;rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);rect.sizeDelta=new Vector2(2,2);
     _graphic=_ring.GetComponent<SupportCircleGraphic>();_graphic.raycastTarget=false;_graphic.FillColor=Color.clear;
    }
    _ring.transform.localPosition=new Vector3(position.x*factor,position.z*factor,0);_ring.transform.localRotation=Quaternion.identity;
    // A screen-sized outline remains easy to find at every map zoom.
    float radius=24*Mathf.Abs(canvas.transform.lossyScale.x)/Mathf.Max(.000001f,Mathf.Abs(parent.lossyScale.x));
    _ring.transform.localScale=Vector3.one*radius;_ring.transform.SetAsLastSibling();
    _graphic.BorderColor=new Color(.15f,.65f,1f,Pulse.Opacity(now));_graphic.SetVerticesDirty();_ring.SetActive(true);
   }catch(Exception error){Hide();Pulse.Clear();Plugin.Log?.LogWarning("Task locate highlight unavailable; native map controls retained: "+error.Message);}
  }
 }
}
