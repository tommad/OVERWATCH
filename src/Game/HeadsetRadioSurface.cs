using System;
using System.Linq;
using System.Reflection;
using Overwatch.Audio;
using Overwatch.Comms;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
namespace Overwatch.Game {
 internal static class HeadsetSurfacePolicy {
  internal static int Layer(int mask){for(int i=0;i<32;i++)if((mask&(1<<i))!=0)return i;return -1;}
  internal static bool Active(bool enabled,bool live,bool stereo,bool device)=>enabled&&live&&(stereo||device);
  internal static float Distance(float value)=>float.IsNaN(value)||float.IsInfinity(value)?2.2f:Math.Max(1.5f,Math.Min(4,value));
 }
 internal static class HeadsetRadioSurface {
  internal static Canvas Canvas {get;private set;}
  internal static bool Active=>Canvas!=null&&Canvas.gameObject.activeInHierarchy;
  static Camera _camera;static Transform _anchor;static TMP_Text _status;static RectTransform _panel;static float _nextProbe;static string _lastText,_provider;static int _layer=-1;
  internal static void Reset(){if(Canvas!=null)UnityEngine.Object.Destroy(Canvas.gameObject);Canvas=null;_camera=null;_anchor=null;_status=null;_panel=null;_nextProbe=0;_lastText=null;_provider=null;_layer=-1;}
  static bool Novr(out Camera camera,out Transform anchor){
   camera=null;anchor=null;
   foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies()){
    var type=assembly.GetType("NOVR.VrUi.NOUIManager",false);if(type==null)continue;
    var instance=type.GetProperty("I",BindingFlags.Static|BindingFlags.Public)?.GetValue(null,null);if(instance==null)return false;
    camera=type.GetProperty("CockpitHudCamera",BindingFlags.Instance|BindingFlags.Public)?.GetValue(instance,null) as Camera;
    var reference=type.GetProperty("CockpitHudReference",BindingFlags.Instance|BindingFlags.Public)?.GetValue(instance,null) as GameObject;
    anchor=reference==null?camera?.transform:reference.transform;return camera!=null&&anchor!=null;
   }return false;
  }
  static void Probe(){
   if(Novr(out var camera,out var anchor)){_camera=camera;_anchor=anchor;_provider="NOVR cockpit UI";return;}
   _camera=Camera.allCameras.FirstOrDefault(c=>c!=null&&c.isActiveAndEnabled&&c.stereoEnabled&&c.targetTexture==null);
   _anchor=_camera?.transform;_provider="stereo camera";
  }
  static void Ensure(Config cfg){
   int layer=HeadsetSurfacePolicy.Layer(_camera.cullingMask);if(layer<0){if(Canvas!=null)Canvas.gameObject.SetActive(false);return;}
   if(Canvas==null){
    var go=new GameObject("OVERWATCH headset radio",typeof(RectTransform),typeof(Canvas),typeof(CanvasGroup));go.layer=layer;
    Canvas=go.GetComponent<Canvas>();Canvas.renderMode=RenderMode.WorldSpace;Canvas.sortingOrder=125;_lastText=null;
    var rect=(RectTransform)go.transform;rect.sizeDelta=new Vector2(1600,900);
    var group=go.GetComponent<CanvasGroup>();group.blocksRaycasts=false;group.interactable=false;group.ignoreParentGroups=true;
    var panel=new GameObject("Shared radio state",typeof(RectTransform),typeof(Image));panel.layer=layer;_panel=panel.GetComponent<RectTransform>();_panel.SetParent(rect,false);_panel.anchorMin=_panel.anchorMax=new Vector2(.5f,1);_panel.pivot=new Vector2(.5f,1);_panel.sizeDelta=new Vector2(620,132);
    var image=panel.GetComponent<Image>();image.color=new Color(.01f,.04f,.03f,.76f);image.raycastTarget=false;
    var text=new GameObject("Current channel and station",typeof(RectTransform),typeof(TextMeshProUGUI));text.layer=layer;text.transform.SetParent(_panel,false);
    var tr=(RectTransform)text.transform;tr.anchorMin=Vector2.zero;tr.anchorMax=Vector2.one;tr.offsetMin=new Vector2(14,10);tr.offsetMax=new Vector2(-14,-10);
    _status=text.GetComponent<TMP_Text>();_status.font=RadioCaptionCanvas.Font;_status.fontSize=20;_status.richText=false;_status.enableWordWrapping=true;_status.raycastTarget=false;_status.color=new Color(.48f,1,.6f);
    Plugin.Log?.LogInfo("Headset radio surface created using "+_provider+"; camera="+_camera.name+"; layer="+layer+". Headset visibility still requires a user playtest.");
   }
   // NOVR can replace the initial stereo camera after this surface exists.
   // Rebind every child too: captions and the radial menu share this canvas.
   if(_layer!=layer){foreach(var child in Canvas.GetComponentsInChildren<Transform>(true))child.gameObject.layer=layer;_layer=layer;}
   Canvas.gameObject.SetActive(true);Canvas.worldCamera=_camera;
   if(Canvas.transform.parent!=_anchor)Canvas.transform.SetParent(_anchor,false);
   Canvas.transform.localPosition=new Vector3(0,0,HeadsetSurfacePolicy.Distance(cfg.HeadsetRadioDistance.Value));Canvas.transform.localRotation=Quaternion.identity;
   Canvas.transform.localScale=Vector3.one*(.0012f*cfg.HeadsetRadioScale.Value);
   _panel.anchoredPosition=new Vector2((cfg.RadioHudX.Value-.5f)*1100,-Mathf.Clamp(cfg.RadioHudY.Value*900,12,600));
   _panel.gameObject.SetActive(cfg.RadioNetDisplay.Value);
  }
  internal static void Tick(Config cfg,Snapshot world){
   try{
    bool live=world!=null&&world.InMission&&world.Player.Valid&&!world.Player.Destroyed&&!world.Player.Ejected;
    if(cfg==null||!cfg.Enabled.Value||!cfg.HeadsetRadioEnabled.Value||!live){if(Canvas!=null)Canvas.gameObject.SetActive(false);return;}
    if(Time.unscaledTime>=_nextProbe||_camera==null||_anchor==null){_nextProbe=Time.unscaledTime+1;Probe();}
    bool device=XRSettings.enabled&&XRSettings.isDeviceActive;
    if(_camera==null||!_camera.isActiveAndEnabled||!HeadsetSurfacePolicy.Active(true,live,_camera.stereoEnabled,device)){if(Canvas!=null)Canvas.gameObject.SetActive(false);return;}
    Ensure(cfg);if(!Active)return;
    var view=RadioHudCompactView.Build(RadioNetPanel.Activity,RadioNetPanel.Selected,RadioNetPanel.LastTransmit,RadioNetPanel.Transmitting,RadioNetPanel.MonitorCommand,RadioNetPanel.IsMonitored,Time.time);
    string text=view.Title+"   "+RadioReceptionWorld.SignalLabel(RadioNetPanel.Selected)+"   "+view.Badge+"\n"+RadioNetPanel.Station+"\n"+view.Speech+"   "+view.Context+"\n"+string.Join("   ",view.Chips.Select(x=>x.Text));
    if(cfg.SidecarStatusDisplay.Value)text+="\n"+RadioRuntime.ServiceStatusLine;
    string rwr=LocalRadarBearing.Display;if(rwr!=null)text+="\n"+rwr;
    if(PlayerTaskFeedback.Text!=null)text+="\n"+PlayerTaskFeedback.Text;
    if(text!=_lastText){_status.text=text;_lastText=text;_panel.sizeDelta=new Vector2(620,Mathf.Max(132,_status.GetPreferredValues(text,592,0).y+20));}
   }catch(Exception error){if(Canvas!=null)Canvas.gameObject.SetActive(false);if(Time.unscaledTime>=_nextProbe){_nextProbe=Time.unscaledTime+5;Plugin.Log?.LogWarning("Headset radio adapter waiting: "+error.GetType().Name+"; "+error.Message);}}
  }
 }
}
