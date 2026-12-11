using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using RadioChatter.Game;
using Object=UnityEngine.Object;

namespace RadioChatter.Audio {
 internal sealed class RadioCaptionCanvas {
  static Canvas _hudCanvas;static TMP_FontAsset _hudFont;
  internal static TMP_FontAsset Font=>_hudFont!=null?_hudFont:TMP_Settings.defaultFontAsset;
  internal static void Seed(global::FlightHud hud){
   if(hud==null)return;
   var canvas=hud.GetComponentInParent<Canvas>();if(canvas==null)canvas=hud.GetComponentInChildren<Canvas>(true);
   if(canvas==null)return;_hudCanvas=canvas.rootCanvas;
   if(_hudFont==null){var text=hud.GetComponentInChildren<TMP_Text>(true);if(text!=null)_hudFont=text.font;}
  }
  sealed class Row {
   internal RectTransform Root;internal Image Back,Stripe;internal TMP_Text Header,Body;internal CanvasGroup Group;
   internal string LastHeader,LastBody;internal float LastFont,LastWidth,Height;
  }
  readonly List<Row> _cards=new List<Row>(4),_prompts=new List<Row>(5);
  RectTransform _root;Canvas _parent,_standalone;float _nextEnsure,_lastClock;int _layer;
  internal bool Visible=>_root!=null&&_root.gameObject.activeInHierarchy&&_parent!=null&&_parent.enabled;
  internal void Hide(){if(_root!=null&&_root.gameObject.activeSelf)_root.gameObject.SetActive(false);}
  internal void Destroy(){if(_root!=null)Object.Destroy(_root.gameObject);if(_standalone!=null)Object.Destroy(_standalone.gameObject);_root=null;_standalone=null;_parent=null;_cards.Clear();_prompts.Clear();}
  bool Ensure(float now){
   if(now<_lastClock)_nextEnsure=0;_lastClock=now;
   if(_hudFont==null&&TMP_Settings.defaultFontAsset==null)return false;
   Canvas desired=HeadsetRadioSurface.Active?HeadsetRadioSurface.Canvas:_hudCanvas!=null&&_hudCanvas.isActiveAndEnabled?_hudCanvas:null;
   if(desired==null&&_standalone!=null)desired=_standalone;
   if(_root!=null&&_parent==desired&&desired!=null)return true;
   if(now<_nextEnsure)return false;_nextEnsure=now+1;
   if(_root!=null)Object.Destroy(_root.gameObject);_cards.Clear();_prompts.Clear();_root=null;
   if(desired==null){
    var camera=Camera.main;
    // Avoid a desktop-only overlay in a headset. Prefer the canvas supplied by the native HUD.
    if(camera!=null&&camera.stereoEnabled)return false;
    var host=new GameObject("OVERWATCH radio captions",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));Object.DontDestroyOnLoad(host);
    _standalone=host.GetComponent<Canvas>();_standalone.renderMode=RenderMode.ScreenSpaceOverlay;_standalone.sortingOrder=120;
    var scaler=host.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;desired=_standalone;
   }
   _parent=desired;_layer=desired.gameObject.layer;
   var go=new GameObject("OVERWATCH dialogue",typeof(RectTransform),typeof(Canvas),typeof(CanvasGroup),typeof(VerticalLayoutGroup),typeof(ContentSizeFitter));go.layer=_layer;
   var captionCanvas=go.GetComponent<Canvas>();captionCanvas.overrideSorting=true;captionCanvas.sortingLayerID=desired.sortingLayerID;captionCanvas.sortingOrder=120;
   _root=go.GetComponent<RectTransform>();_root.SetParent(desired.transform,false);_root.anchorMin=_root.anchorMax=new Vector2(.5f,0);_root.pivot=new Vector2(.5f,0);
   var group=go.GetComponent<CanvasGroup>();group.interactable=false;group.blocksRaycasts=false;group.ignoreParentGroups=true;
   var layout=go.GetComponent<VerticalLayoutGroup>();layout.spacing=7;layout.childControlWidth=true;layout.childForceExpandWidth=true;layout.childControlHeight=true;layout.childForceExpandHeight=false;
   var fitter=go.GetComponent<ContentSizeFitter>();fitter.horizontalFit=ContentSizeFitter.FitMode.Unconstrained;fitter.verticalFit=ContentSizeFitter.FitMode.PreferredSize;
   for(int i=0;i<4;i++)_cards.Add(Create("Radio speaker "+i));for(int i=0;i<5;i++)_prompts.Add(Create("Radio instruction "+i));
   _root.SetAsLastSibling();return true;
  }
  RectTransform Rect(string name,Transform parent){var go=new GameObject(name,typeof(RectTransform));go.layer=_layer;var rect=go.GetComponent<RectTransform>();rect.SetParent(parent,false);return rect;}
  TMP_Text Text(string name,Transform parent,float size){
   var rect=Rect(name,parent);var text=rect.gameObject.AddComponent<TextMeshProUGUI>();text.raycastTarget=false;text.richText=false;text.fontSize=size;
   text.font=_hudFont!=null?_hudFont:TMP_Settings.defaultFontAsset;text.enableWordWrapping=true;text.overflowMode=TextOverflowModes.Overflow;text.margin=Vector4.zero;
   text.alignment=TextAlignmentOptions.TopLeft;text.color=Color.white;return text;
  }
  Row Create(string name){
   var row=new Row{Root=Rect(name,_root)};row.Root.gameObject.AddComponent<LayoutElement>();row.Group=row.Root.gameObject.AddComponent<CanvasGroup>();row.Group.interactable=false;row.Group.blocksRaycasts=false;
   row.Back=row.Root.gameObject.AddComponent<Image>();row.Back.raycastTarget=false;
   var stripe=Rect("Speaker colour",row.Root);stripe.anchorMin=Vector2.zero;stripe.anchorMax=new Vector2(0,1);stripe.pivot=Vector2.zero;stripe.sizeDelta=new Vector2(2,0);stripe.anchoredPosition=Vector2.zero;
   row.Stripe=stripe.gameObject.AddComponent<Image>();row.Stripe.raycastTarget=false;
   var content=Rect("Dialogue",row.Root);content.anchorMin=Vector2.zero;content.anchorMax=Vector2.one;content.offsetMin=new Vector2(15,9);content.offsetMax=new Vector2(-15,-8);
   var vertical=content.gameObject.AddComponent<VerticalLayoutGroup>();vertical.spacing=3;vertical.childControlWidth=true;vertical.childControlHeight=true;vertical.childForceExpandHeight=false;vertical.childForceExpandWidth=true;
   row.Header=Text("Speaker and radio net",content,14);row.Body=Text("Spoken dialogue",content,21);
   row.Root.gameObject.SetActive(false);return row;
  }
  void Show(Row row,string header,string body,float font,float width,Color accent,Color ink,float backdrop,float alpha){
   row.Root.gameObject.SetActive(true);row.Group.alpha=alpha;row.Back.color=new Color(.012f,.025f,.035f,backdrop);row.Stripe.color=accent;row.Header.color=accent;row.Body.color=ink;
   bool changed=row.LastHeader!=header||row.LastBody!=body||row.LastFont!=font||row.LastWidth!=width;
   row.Header.fontSize=Mathf.Max(11,font*.67f);row.Body.fontSize=font;
   if(row.LastHeader!=header){row.Header.text=header;row.LastHeader=header;}if(row.LastBody!=body){row.Body.text=body;row.LastBody=body;}
   if(!changed)return;row.LastFont=font;row.LastWidth=width;
   float contentWidth=Mathf.Max(100,width-30);float headingHeight=row.Header.GetPreferredValues(header,contentWidth,0).y;
   float bodyHeight=row.Body.GetPreferredValues(body,contentWidth,0).y;
   row.Height=headingHeight+bodyHeight+20;row.Root.GetComponent<LayoutElement>().preferredHeight=row.Height;
  }
  internal void Render(SubtitleOverlay owner,Config config,float now){
   if(owner.Model.Count==0&&owner.Model.PromptCount==0){Hide();return;}
   if(!Ensure(now)){Hide();return;}
   var parentRect=_parent.transform as RectTransform;if(parentRect==null){Hide();return;}
   float nativeWidth=parentRect.rect.width,nativeHeight=parentRect.rect.height;if(nativeWidth<=0||nativeHeight<=0){Hide();return;}
   bool metres=nativeWidth<200||nativeHeight<200;float referenceWidth=metres?1920:nativeWidth,referenceHeight=metres?1080:nativeHeight;
   float width=Mathf.Clamp(referenceWidth*config.SubtitleWidth.Value,Mathf.Min(280,referenceWidth-24),Mathf.Min(1200,referenceWidth-24));
   float font=20*Mathf.Clamp(referenceHeight/1080f,.85f,1.45f)*config.SubtitleScale.Value;
   int maximum=Mathf.Clamp((int)(referenceHeight*.4f/Mathf.Max(40,font*3.4f)),1,4);
   var frame=owner.Frame(now,width,font,maximum);if(frame.Empty){Hide();return;}
   _root.gameObject.SetActive(true);_root.sizeDelta=new Vector2(width,_root.sizeDelta.y);_root.anchoredPosition=new Vector2(0,nativeHeight*config.SubtitleBottom.Value);
   _root.localScale=metres?new Vector3(nativeWidth/1920,nativeHeight/1080,1):Vector3.one;
   Color normal=config.SubtitleHudGreen.Value?new Color(.48f,1,.58f):new Color(.5f,.82f,1),ink=config.SubtitleHudGreen.Value?new Color(.75f,1,.79f):new Color(.96f,.98f,1);
   for(int i=0;i<_prompts.Count;i++){
    if(i>=frame.Prompts.Count){_prompts[i].Root.gameObject.SetActive(false);continue;}
    var prompt=frame.Prompts[i];Show(_prompts[i],prompt.Label,prompt.Text,font,width,new Color(1,.8f,.32f),new Color(1,.91f,.64f),Mathf.Max(.72f,config.SubtitleBackdrop.Value),1);
   }
   for(int i=0;i<_cards.Count;i++){
    if(i>=frame.Cards.Count){_cards[i].Root.gameObject.SetActive(false);continue;}
    var card=frame.Cards[i];Color accent=card.Urgent?new Color(1,.5f,.32f):normal;
    Show(_cards[i],SubtitleOverlay.Header(card),card.Text,card.Primary?font:font*.88f,width,accent,ink,config.SubtitleBackdrop.Value,card.Alpha*(card.Primary?1:.9f));
   }
   float prompts=0;for(int i=0;i<frame.Prompts.Count;i++)prompts+=_prompts[i].Height+(i>0?7:0);
   var heights=new float[frame.Cards.Count];for(int i=0;i<heights.Length;i++)heights[i]=_cards[i].Height;
   int visible=CaptionLayoutBudget.VisibleCards(referenceHeight*(1-config.SubtitleBottom.Value)-32,prompts,heights);
   for(int i=visible;i<frame.Cards.Count;i++)_cards[i].Root.gameObject.SetActive(false);
  }
 }
}
