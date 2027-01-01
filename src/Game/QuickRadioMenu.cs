using System;
using System.Collections.Generic;
using Overwatch.Audio;
using Overwatch.Comms;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace Overwatch.Game {
 internal static class QuickRadioMenu {
  internal static readonly QuickRadioMenuModel Model=new QuickRadioMenuModel();
  internal static bool IsOpen=>Model.Open;
  static Canvas _desktop;static RectTransform _root;static Canvas _parent;static QuickRadioRing _ring;static TMP_Text _title,_hint;static readonly List<TMP_Text> Labels=new List<TMP_Text>(8);
  static float _nextRefresh;static int _inputFrame=-1;
  internal static void Reset(){Model.Close();if(_root!=null)UnityEngine.Object.Destroy(_root.gameObject);if(_desktop!=null)UnityEngine.Object.Destroy(_desktop.gameObject);_desktop=null;_root=null;_parent=null;Labels.Clear();_inputFrame=-1;}
  static bool Typing(){var selected=EventSystem.current?.currentSelectedGameObject;return selected!=null&&(selected.GetComponent<InputField>()!=null||selected.GetComponent<TMP_InputField>()!=null);}
  internal static void Tick(Config cfg,Snapshot world,bool ptt){
   if(Time.frameCount==_inputFrame)return;_inputFrame=Time.frameCount;
   bool allowed=cfg!=null&&cfg.Enabled.Value&&cfg.QuickRadioEnabled.Value&&world!=null&&world.InMission&&world.Player.Valid&&!world.Player.Destroyed&&!world.Player.Ejected&&world.Mode!=GameMode.Editor&&Application.isFocused&&!RadioSettingsMenu.IsOpen&&!Typing()&&Time.timeScale>.0001f&&!DynamicMap.mapMaximized;
   if(!allowed||ptt){Model.Close();Hide();return;}
   bool toggled=DirectRadio.Down(cfg,cfg.QuickRadioOpen);
   if(toggled){if(Model.Open)Model.Close();else Model.Show(RadioRuntime.ReadQuickRadio());_nextRefresh=0;}
   if(!Model.Open){Hide();return;}
   if(Model.Mission!=world.MissionInstanceId||Model.Aircraft!=world.Player.AircraftInstanceId){Model.Close();Hide();return;}
   if(Time.unscaledTime>=_nextRefresh){Model.Refresh(RadioRuntime.ReadQuickRadio());_nextRefresh=Time.unscaledTime+.2f;}
   // Render the newly opened page before it can accept another input.
   if(!toggled)ReadSelection(cfg);
   if(!Model.Open){Hide();return;}
   try{Render(cfg);}catch(Exception error){Model.Close();Hide();Plugin.Log?.LogWarning("Digital radio menu display paused: "+error.GetType().Name+"; "+error.Message);}
  }
  static void ReadSelection(Config cfg){
   if(DirectRadio.Down(cfg,cfg.QuickRadioCancel))Model.Cancel();
   else if(DirectRadio.Down(cfg,cfg.QuickRadioPrevious)||DirectRadio.Down(cfg,cfg.QuickRadioUp))Model.Move(-1);
   else if(DirectRadio.Down(cfg,cfg.QuickRadioNext)||DirectRadio.Down(cfg,cfg.QuickRadioDown))Model.Move(1);
   else if(DirectRadio.Down(cfg,cfg.QuickRadioConfirm)){
    Model.Refresh(RadioRuntime.ReadQuickRadio());
    if(Model.Confirm(out var request)){if(RadioRuntime.RequestQuickRadio(request,out string message))Model.Close();else Model.Notice=message;}
   }
  }
  static void Hide(){if(_root!=null)_root.gameObject.SetActive(false);}
  static TMP_Text Text(string name,Transform parent,Vector2 position,Vector2 size,float font){
   var go=new GameObject(name,typeof(RectTransform),typeof(TextMeshProUGUI));go.layer=parent.gameObject.layer;var rect=(RectTransform)go.transform;rect.SetParent(parent,false);rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);rect.anchoredPosition=position;rect.sizeDelta=size;
   var text=go.GetComponent<TMP_Text>();text.font=RadioCaptionCanvas.Font;text.fontSize=font;text.richText=false;text.enableWordWrapping=true;text.alignment=TextAlignmentOptions.Center;text.raycastTarget=false;return text;
  }
  static void Ensure(){
   Canvas desired=HeadsetRadioSurface.Active?HeadsetRadioSurface.Canvas:_desktop;
   if(_root!=null&&_parent==desired&&desired!=null)return;
   if(_root!=null)UnityEngine.Object.Destroy(_root.gameObject);_root=null;Labels.Clear();
   if(desired==null){var go=new GameObject("OVERWATCH digital radio menu",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(CanvasGroup));_desktop=go.GetComponent<Canvas>();_desktop.renderMode=RenderMode.ScreenSpaceOverlay;_desktop.sortingOrder=170;var scale=go.GetComponent<CanvasScaler>();scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scale.referenceResolution=new Vector2(1600,900);scale.matchWidthOrHeight=.5f;var group=go.GetComponent<CanvasGroup>();group.blocksRaycasts=false;group.interactable=false;desired=_desktop;}
   _parent=desired;var root=new GameObject("Digital radial choices",typeof(RectTransform),typeof(CanvasGroup),typeof(QuickRadioRing));root.layer=desired.gameObject.layer;_root=(RectTransform)root.transform;_root.SetParent(desired.transform,false);_root.anchorMin=_root.anchorMax=_root.pivot=new Vector2(.5f,.5f);_root.sizeDelta=new Vector2(540,590);_root.SetAsLastSibling();var canvasGroup=root.GetComponent<CanvasGroup>();canvasGroup.blocksRaycasts=false;canvasGroup.interactable=false;
   _ring=root.GetComponent<QuickRadioRing>();_ring.raycastTarget=false;
   _title=Text("Current radio station",_root,new Vector2(0,5),new Vector2(175,110),18);_hint=Text("Digital navigation and result",_root,new Vector2(0,-265),new Vector2(510,80),15);
   for(int i=0;i<8;i++)Labels.Add(Text("Radio choice "+(i+1),_root,Vector2.zero,new Vector2(144,54),16));
  }
  static void Render(Config cfg){
   if(RadioCaptionCanvas.Font==null){Hide();return;}Ensure();_root.gameObject.SetActive(true);
   var parent=(RectTransform)_parent.transform;float scale=Mathf.Min(1,Mathf.Min((parent.rect.width-24)/560,(parent.rect.height-30)/630));_root.localScale=Vector3.one*Mathf.Max(.2f,scale);
   _ring.Set(Model.Items.Count,Model.Selected);_title.color=new Color(.5f,1,.62f);_title.text=(Model.Title==null?"":Model.Title+"\n")+RadioNetPolicy.Name(RadioNetPanel.Selected)+"\n"+RadioNetPanel.Station;
   var selected=Model.Selected>=0&&Model.Selected<Model.Items.Count?Model.Items[Model.Selected]:null;
   _hint.color=new Color(.9f,.96f,.92f);_hint.text=Model.Notice??(selected?.Reason??(cfg.Extended.Text(cfg.QuickRadioPrevious)+" / "+cfg.Extended.Text(cfg.QuickRadioNext)+" SELECT\n"+cfg.Extended.Text(cfg.QuickRadioConfirm)+" CONFIRM   "+cfg.Extended.Text(cfg.QuickRadioCancel)+" BACK"));
   for(int i=0;i<Labels.Count;i++){
    var label=Labels[i];bool show=i<Model.Items.Count;label.gameObject.SetActive(show);if(!show)continue;
    float angle=(90-i*360f/Model.Items.Count)*Mathf.Deg2Rad;label.rectTransform.anchoredPosition=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*177;
    var item=Model.Items[i];label.text=(i+1)+"\n"+item.Label;label.color=!item.Enabled?new Color(.5f,.57f,.55f):i==Model.Selected?new Color(1,.89f,.5f):new Color(.82f,.96f,.88f);
   }
  }
 }
 public sealed class QuickRadioRing:MaskableGraphic {
  int _count,_selected;internal void Set(int count,int selected){if(_count==count&&_selected==selected)return;_count=count;_selected=selected;SetVerticesDirty();}
  protected override void OnPopulateMesh(VertexHelper mesh){
   mesh.Clear();if(_count<1)return;
   for(int index=0;index<_count;index++){
    float middle=90-index*360f/_count,half=180f/_count-1.5f;Color color=index==_selected?new Color(.08f,.3f,.21f,.96f):new Color(.015f,.045f,.04f,.94f);
    for(int part=0;part<10;part++){
     float a=(middle-half+2*half*part/10)*Mathf.Deg2Rad,b=(middle-half+2*half*(part+1)/10)*Mathf.Deg2Rad;int start=mesh.currentVertCount;
     mesh.AddVert(new Vector3(Mathf.Cos(a)*112,Mathf.Sin(a)*112),color,Vector2.zero);mesh.AddVert(new Vector3(Mathf.Cos(a)*250,Mathf.Sin(a)*250),color,Vector2.zero);mesh.AddVert(new Vector3(Mathf.Cos(b)*250,Mathf.Sin(b)*250),color,Vector2.zero);mesh.AddVert(new Vector3(Mathf.Cos(b)*112,Mathf.Sin(b)*112),color,Vector2.zero);mesh.AddTriangle(start,start+1,start+2);mesh.AddTriangle(start,start+2,start+3);
    }
   }
  }
 }
}
