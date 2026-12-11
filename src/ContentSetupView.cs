using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
namespace RadioChatter {
 // Same palette, native TMP font, square controls and row treatment as RadioSettingsPage.
 internal sealed class ContentSetupView:MonoBehaviour {
  static readonly Color Panel=new Color(.045f,.065f,.075f,.98f),Accent=new Color(.36f,.78f,.9f),Dim=new Color(.6f,.68f,.71f),Text=new Color(.9f,.94f,.94f),Row=new Color(.08f,.105f,.12f);
  ContentSetup _owner;TMP_FontAsset _font;TMP_Text _status,_percent,_bytes,_locationHint;TMP_InputField _folder;Button _primary;TMP_Text _primaryText;Image _fill;TMP_Text[] _steps;string _lastState;bool _refreshing;
  internal static ContentSetupView Create(ContentSetup owner) {
   TMP_FontAsset font=null;
   foreach(var button in Resources.FindObjectsOfTypeAll<SettingsMenuButton>()){var label=button.GetComponentInChildren<TMP_Text>(true);if(label?.font!=null){font=label.font;break;}}
   if(font==null)font=TMP_Settings.defaultFontAsset;if(font==null)return null;
   var go=new GameObject("OVERWATCH — Radio Setup",typeof(RectTransform));DontDestroyOnLoad(go);var view=go.AddComponent<ContentSetupView>();view._owner=owner;view._font=font;try{view.Build();return view;}catch{go.SetActive(false);Destroy(go);throw;}
  }
  static RectTransform Rect(string name,Transform parent){var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);return (RectTransform)go.transform;}
  static void Stretch(RectTransform r){r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;}
  static void Place(RectTransform r,float x,float y,float w,float h){r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);r.anchoredPosition=new Vector2(x,-y);r.sizeDelta=new Vector2(w,h);}
  static Image Back(RectTransform r,Color color){var image=r.gameObject.AddComponent<Image>();image.color=color;return image;}
  TMP_Text Label(Transform parent,string text,float size,Color color,float x,float y,float w,float h){var r=Rect("Label",parent);Place(r,x,y,w,h);var t=r.gameObject.AddComponent<TextMeshProUGUI>();t.font=_font;t.text=text;t.fontSize=size;t.color=color;t.richText=false;t.enableWordWrapping=true;t.overflowMode=TextOverflowModes.Ellipsis;t.raycastTarget=false;return t;}
  Button Button(Transform parent,string name,float x,float y,float w,Action click,bool active=false){var r=Rect(name,parent);Place(r,x,y,w,48);var bg=Back(r,active?new Color(.12f,.28f,.32f):new Color(.14f,.19f,.21f));var b=r.gameObject.AddComponent<Button>();b.targetGraphic=bg;var colors=b.colors;colors.highlightedColor=new Color(.55f,.8f,.85f);colors.pressedColor=new Color(.3f,.6f,.65f);b.colors=colors;var text=Label(r,name,18,Text,12,0,w-24,48);text.alignment=TextAlignmentOptions.Center;if(click!=null)b.onClick.AddListener(()=>click());return b;}
  static string Size(long value)=>((double)value/1000000000).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+" GB";
  void Build(){
   var canvas=gameObject.AddComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=32000;
   var scaler=gameObject.AddComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;gameObject.AddComponent<GraphicRaycaster>();
   var shade=Rect("Modal backdrop",transform);Stretch(shade);Back(shade,new Color(0,0,0,.7f));
   var panel=Rect("OVERWATCH setup",transform);panel.anchorMin=panel.anchorMax=panel.pivot=new Vector2(.5f,.5f);panel.sizeDelta=new Vector2(1120,720);Back(panel,Panel);
   Label(panel,"OVERWATCH",29,Text,24,17,720,44);Label(panel,"Radio, voices and local services",17,Dim,24,61,860,28);
   var line=Rect("Header rule",panel);Place(line,24,99,1072,2);Back(line,new Color(.25f,.32f,.35f));
   var side=Rect("Setup stages",panel);Place(side,24,116,216,496);Back(side,Row);Label(side,"FIRST-RUN SETUP",17,Dim,16,14,184,36);
   _steps=new TMP_Text[3];string[] names={"01  DOWNLOAD","02  VERIFY","03  READY"};
   for(int i=0;i<3;i++){var card=Rect(names[i],side);Place(card,12,68+i*76,192,62);Back(card,new Color(.14f,.19f,.21f));_steps[i]=Label(card,names[i],18,Dim,12,0,168,62);_steps[i].alignment=TextAlignmentOptions.MidlineLeft;}
   Label(side,"Prepare once.\nReuse on updates.",17,Text,16,328,184,66);Label(side,"Controls and saved settings stay in place.",15,Dim,16,402,184,70);
   var body=Rect("Setup details",panel);Place(body,264,116,832,496);Back(body,Row);
   Label(body,"PREPARE YOUR RADIO",24,Text,20,13,792,42);Label(body,"Full package · recorded voices and local AI",17,Dim,20,57,792,30);
   var download=Rect("Download size",body);Place(download,20,105,384,88);Back(download,new Color(.07f,.09f,.1f));Label(download,"DOWNLOAD",14,Dim,14,9,356,24);Label(download,Size(_owner.DownloadBytes),24,Accent,14,38,356,36);
   var space=Rect("Disk requirement",body);Place(space,420,105,392,88);Back(space,new Color(.07f,.09f,.1f));Label(space,"FREE SPACE FOR A CLEAN SETUP",14,Dim,14,9,364,24);Label(space,Size(_owner.DiskBytes),24,Text,14,38,364,36);
   Label(body,"RADIO DATA FOLDER",15,Dim,20,216,792,28);
   var input=Rect("Data folder",body);Place(input,20,250,792,48);var image=Back(input,new Color(.14f,.19f,.21f));_folder=input.gameObject.AddComponent<TMP_InputField>();_folder.targetGraphic=image;_folder.characterLimit=2048;_folder.lineType=TMP_InputField.LineType.SingleLine;
   var viewport=Rect("Text viewport",input);Stretch(viewport);viewport.offsetMin=new Vector2(12,4);viewport.offsetMax=new Vector2(-12,-4);viewport.gameObject.AddComponent<RectMask2D>();_folder.textViewport=viewport;
   var value=Label(viewport,_owner.DataDirectory,17,Text,0,0,768,40);Stretch(value.rectTransform);value.overflowMode=TextOverflowModes.Overflow;_folder.textComponent=value;_folder.SetTextWithoutNotify(_owner.DataDirectory);
   _locationHint=Label(body,"NOMM updates reuse this folder. Uninstall keeps it; delete it separately to reclaim the space.",15,Dim,20,307,792,58);
   var rail=Rect("Progress track",body);Place(rail,20,376,792,12);Back(rail,new Color(.25f,.32f,.35f));var fill=Rect("Progress fill",rail);Stretch(fill);_fill=Back(fill,Accent);
   _percent=Label(body,"",19,Accent,20,395,180,30);_bytes=Label(body,"",16,Dim,220,395,592,30);_bytes.alignment=TextAlignmentOptions.Right;
   _status=Label(body,"Checking radio files",17,Text,20,435,792,52);
   Button(panel,"Exit game",264,630,176,()=>Application.Quit());Button(panel,"Copy details",452,630,176,()=>GUIUtility.systemCopyBuffer=_owner.Message??"");
   _primary=Button(panel,"Download radio files",744,630,352,()=>{if(_owner.State=="working")_owner.Pause();else _owner.Begin(_folder.text);},true);_primaryText=_primary.GetComponentInChildren<TMP_Text>();
   Label(panel,"You can pause or close the game and resume later. Radio services start after verification.",14,Dim,264,687,832,25);
   Refresh();
  }
  void Update(){Refresh();}
  void Refresh(){
   if(_owner==null||_primary==null)return;
   string state=_owner.State;bool busy=state=="working"||state=="checking";_folder.interactable=!busy;
   _status.text=_owner.Message;_status.color=state=="error"?new Color(.98f,.55f,.43f):Text;
   _percent.text=busy&&state!="checking"?_owner.Percent.ToString("0")+"%":state=="checking"?"CHECKING":state=="error"?"SETUP PAUSED":state=="paused"?"PAUSED":"READY TO DOWNLOAD";
   var fill=(RectTransform)_fill.transform;fill.anchorMax=new Vector2(Mathf.Clamp01(_owner.Percent/100f),1);fill.offsetMin=fill.offsetMax=Vector2.zero;
   _bytes.text=_owner.Phase=="download"?Size(_owner.Completed)+" / "+Size(_owner.Total):_owner.Phase=="extract"||_owner.Phase=="verify"?_owner.Completed+" / "+_owner.Total+" files":"";
   _primary.interactable=state!="checking";_primaryText.text=state=="working"?"Pause download":state=="paused"?"Resume setup":state=="error"?"Retry setup":"Download radio files";
   int step=state=="working"&&_owner.Phase=="verify"?1:0;for(int i=0;i<_steps.Length;i++)_steps[i].color=i==step?Accent:Dim;
   if(state!=_lastState){if(_lastState==null||_lastState=="checking"){if(EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(_primary.interactable?_primary.gameObject:null);}_lastState=state;}
  }
 }
}
