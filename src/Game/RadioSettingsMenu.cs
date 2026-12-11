using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace RadioChatter.Game {
    [HarmonyPatch(typeof(SettingsMenu),"Start")]
    internal static class RadioSettingsMenu {
        internal static int OpenPages;
        internal static bool IsOpen=>OpenPages>0;
        static readonly FieldInfo Owner=AccessTools.Field(typeof(SettingsMenuButton),"menu");
        static void Postfix(SettingsMenu __instance)=>EnsureAttached(__instance);
        internal static void EnsureAttached(SettingsMenu __instance) {
            if(Plugin.Cfg==null||__instance.transform.Find("OVERWATCH-Templates")!=null)return;
            try {
                var source=__instance.GetComponentInChildren<SettingsMenuButton>(true);
                if(source==null){Plugin.Log?.LogWarning("OVERWATCH settings: native category button not found.");return;}
                var store=new GameObject("OVERWATCH-Templates");store.transform.SetParent(__instance.transform,false);store.SetActive(false);
                var template=new GameObject("OVERWATCH-Settings",typeof(RectTransform));template.transform.SetParent(store.transform,false);
                var bounds=(RectTransform)template.transform;bounds.anchorMin=Vector2.zero;bounds.anchorMax=Vector2.one;bounds.offsetMin=bounds.offsetMax=Vector2.zero;
                var view=template.AddComponent<RadioSettingsPage>();
                var label=source.GetComponentInChildren<TMP_Text>(true);if(label!=null){view.Font=label.font;view.TextColor=label.color;}
                var button=Object.Instantiate(source,source.transform.parent);button.name="OVERWATCH";
                Owner.SetValue(button,__instance);button.MenuPrefab=template;
                foreach(var text in button.GetComponentsInChildren<TMP_Text>(true)){text.text="OVERWATCH";text.enableAutoSizing=true;text.fontSizeMin=12;}
                foreach(var text in button.GetComponentsInChildren<Text>(true))text.text="OVERWATCH";
                button.transform.SetAsLastSibling();
                LayoutRebuilder.MarkLayoutForRebuild(button.transform.parent as RectTransform);
                Plugin.Log?.LogInfo("OVERWATCH settings category attached to native Settings menu.");
            }catch(Exception e){Plugin.Log?.LogWarning("OVERWATCH settings unavailable: "+e.GetType().Name);}
        }
    }
    [HarmonyPatch(typeof(SettingsMenu),"OpenMenu")]
    internal static class RadioSettingsMenuOpen {
        static void Postfix(SettingsMenu __instance,SettingsMenuButton __0) {
            // The native Settings object can have run Start before the plugin
            // is ready. Retry when a category is actually opened as well.
            RadioSettingsMenu.EnsureAttached(__instance);
            if(__0==null||__0.MenuPrefab==null||__0.MenuPrefab.GetComponent<RadioSettingsPage>()==null)return;
            var field=AccessTools.Field(typeof(SettingsMenu),"currentSubmenu");var content=field.GetValue(__instance) as GameObject;
            if(content!=null){content.SetActive(true);var rect=content.transform as RectTransform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=Vector2.zero;rect.offsetMax=Vector2.zero;}
        }
    }
    internal sealed class RadioSettingsPage:MonoBehaviour {
        public TMP_FontAsset Font;public Color TextColor=new Color(.9f,.94f,.94f);
        RadioSettingsModel _model;string _group="Audio";RectTransform _root,_rows;TMP_Text _notice;
        RadioSetting _capture;TMP_Text _captureLabel;int _armedFrame;bool _counted;
        static readonly string[] Groups={"Tutorial","Audio","Voice & controls","HUD","Gameplay","Easter eggs"};
        static readonly RadioTutorialNavigation TutorialPosition=new RadioTutorialNavigation();
        static readonly Color Panel=new Color(.045f,.065f,.075f,.98f),Accent=new Color(.36f,.78f,.9f),Dim=new Color(.6f,.68f,.71f);
        void OnEnable(){if(Plugin.Cfg==null)return;_counted=true;RadioSettingsMenu.OpenPages++;_model=new RadioSettingsModel(Plugin.Cfg);Build();}
        void OnDisable(){_capture=null;if(_counted){RadioSettingsMenu.OpenPages=Math.Max(0,RadioSettingsMenu.OpenPages-1);_counted=false;}}
        void Build(){
            if(_root!=null){_root.gameObject.SetActive(false);Object.Destroy(_root.gameObject);}
            _root=Rect("Contents",transform);Stretch(_root);Image(_root,Panel);
            var heading=Label(_root,"OVERWATCH",27);Place(heading.rectTransform,20,12,650,42);
            var hint=Label(_root,"Radio, voice controls and cockpit display",17,Dim);Place(hint.rectTransform,20,53,650,28);
            var tabs=Rect("Sections",_root);tabs.anchorMin=new Vector2(0,1);tabs.anchorMax=new Vector2(1,1);tabs.pivot=new Vector2(0,1);tabs.anchoredPosition=new Vector2(20,-91);tabs.sizeDelta=new Vector2(-40,38);
            var tabLayout=tabs.gameObject.AddComponent<HorizontalLayoutGroup>();tabLayout.spacing=6;tabLayout.childForceExpandWidth=true;tabLayout.childForceExpandHeight=true;
            foreach(var group in Groups){string selected=group;Button(tabs,group,()=>{_capture=null;_group=selected;Build();},group==_group);}
            var viewport=Rect("Scroll",_root);viewport.anchorMin=new Vector2(0,0);viewport.anchorMax=Vector2.one;viewport.offsetMin=new Vector2(20,112);viewport.offsetMax=new Vector2(-20,-143);
            Image(viewport,new Color(.07f,.09f,.1f));viewport.gameObject.AddComponent<RectMask2D>();
            var scroll=viewport.gameObject.AddComponent<ScrollRect>();scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=35;scroll.viewport=viewport;
            _rows=Rect("Rows",viewport);_rows.anchorMin=new Vector2(0,1);_rows.anchorMax=Vector2.one;_rows.pivot=new Vector2(.5f,1);_rows.offsetMin=Vector2.zero;_rows.offsetMax=Vector2.zero;scroll.content=_rows;
            var layout=_rows.gameObject.AddComponent<VerticalLayoutGroup>();layout.padding=new RectOffset(14,14,8,8);layout.spacing=6;layout.childForceExpandHeight=false;layout.childControlHeight=true;layout.childForceExpandWidth=true;
            var fitter=_rows.gameObject.AddComponent<ContentSizeFitter>();fitter.verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            if(_group=="Tutorial")viewport.gameObject.AddComponent<RadioTutorialColumn>().Configure(_rows);
            if(_group=="Tutorial")BuildTutorial();
            else foreach(var item in _model.Items)if(item.Group==_group)Row(item);
            var footer=Rect("Footer",_root);footer.anchorMin=Vector2.zero;footer.anchorMax=new Vector2(1,0);footer.pivot=Vector2.zero;footer.anchoredPosition=new Vector2(20,14);footer.sizeDelta=new Vector2(-40,85);
            _notice=Label(footer,_group=="Tutorial"?"Guide uses saved bindings. Apply any pending edits before trying them.":"Changes apply when you select Apply.",16,Dim);Place(_notice.rectTransform,0,0,610,28);
            var cancel=Button(footer,"Cancel changes",()=>{_model.Discard();_capture=null;Build();});Place(cancel.transform as RectTransform,0,37,180,38);
            var apply=Button(footer,"Apply",()=>{if(_model.Apply(out var message)){_notice.color=Accent;}else _notice.color=new Color(1,.5f,.35f);_notice.text=message;},true);Place(apply.transform as RectTransform,194,37,150,38);
            var version=Label(footer,"OVERWATCH "+Plugin.Version,14,Dim);var vr=version.rectTransform;vr.anchorMin=new Vector2(1,0);vr.anchorMax=new Vector2(1,0);vr.pivot=new Vector2(1,0);vr.anchoredPosition=Vector2.zero;vr.sizeDelta=new Vector2(230,25);version.alignment=TextAlignmentOptions.Right;
        }
        RadioTutorialContext TutorialContext(){
            string station=TowerControlWorld.Current?.Site.Name??RadioNetPanel.TowerStation;
            return BuildTutorialContext(Plugin.Cfg,station);
        }
        internal static RadioTutorialContext BuildTutorialContext(Config c,string station){
            var view=new RadioTutorialContext{Callsign=c.EffectivePlayerCallsign};
            view.Tower=string.IsNullOrEmpty(station)||station=="No local tower"?"Maris Tower":station=="Carrier Control"?station:RadioChatter.Comms.TowerRadioNames.Spoken(station);
            view.Bindings["ptt"]=c.VoicePushToTalkKey.Value.ToString();view.Bindings["airPtt"]=c.VoiceAirPushToTalkKey.Value.ToString();
            view.Bindings["channelUp"]=c.RadioChannelNext.Value.ToString();view.Bindings["channelDown"]=c.RadioChannelPrevious.Value.ToString();
            view.Bindings["monitor"]=c.RadioMonitorSelectedToggle.Value.ToString();view.Bindings["priority"]=c.RadioMonitorCommandToggle.Value.ToString();
            view.Bindings["menuOpen"]=c.QuickRadioOpen.Value.ToString();view.Bindings["menuPrevious"]=c.QuickRadioPrevious.Value.ToString();view.Bindings["menuNext"]=c.QuickRadioNext.Value.ToString();
            view.Bindings["menuUp"]=c.QuickRadioUp.Value.ToString();view.Bindings["menuDown"]=c.QuickRadioDown.Value.ToString();
            view.Bindings["menuConfirm"]=c.QuickRadioConfirm.Value.ToString();view.Bindings["menuCancel"]=c.QuickRadioCancel.Value.ToString();
            return view;
        }
        void TutorialMove(int direction,int count){TutorialPosition.Move(direction,count);Build();}
        RectTransform TutorialStack(string name,Transform parent,int padding=12){
            var rect=Rect(name,parent);var layout=rect.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding=new RectOffset(padding,padding,padding,padding);layout.spacing=8;layout.childControlWidth=true;layout.childForceExpandWidth=true;layout.childControlHeight=true;layout.childForceExpandHeight=false;
            return rect;
        }
        TMP_Text TutorialText(Transform parent,string value,float size,Color color){
            var text=Label(parent,value,size,color);text.enableWordWrapping=true;text.overflowMode=TextOverflowModes.Overflow;
            var layout=text.gameObject.AddComponent<LayoutElement>();layout.minHeight=size+5;layout.flexibleWidth=1;
            return text;
        }
        RectTransform TutorialButtonRow(Transform parent){
            var rect=Rect("Tutorial navigation",parent);var height=rect.gameObject.AddComponent<LayoutElement>();height.minHeight=38;height.preferredHeight=38;
            var layout=rect.gameObject.AddComponent<HorizontalLayoutGroup>();layout.spacing=7;layout.childControlHeight=true;layout.childForceExpandHeight=true;layout.childControlWidth=true;layout.childForceExpandWidth=true;
            return rect;
        }
        void TutorialNavigation(Transform parent,int count){
            var row=TutorialButtonRow(parent);var previous=Button(row,"Previous lesson",()=>TutorialMove(-1,count));previous.interactable=TutorialPosition.HasPrevious;
            var progress=Label(row,(TutorialPosition.Index+1)+" / "+count,17,Dim);progress.alignment=TextAlignmentOptions.Center;
            var next=Button(row,TutorialPosition.HasNext(count)?"Next lesson":"Back to start",()=>{if(TutorialPosition.HasNext(count))TutorialMove(1,count);else{TutorialPosition.Select(0,count);Build();}},true);
        }
        void TutorialSettingsLink(string group){_capture=null;_group=group;Build();}
        void BuildTutorial(){
            var lessons=RadioTutorial.Lessons(TutorialContext());TutorialPosition.Select(TutorialPosition.Index,lessons.Length);var lesson=lessons[TutorialPosition.Index];
            var heading=TutorialStack("Tutorial lesson",_rows);Image(heading,new Color(.075f,.15f,.16f));
            TutorialText(heading,"FLIGHT GUIDE  /  "+(TutorialPosition.Index+1)+" OF "+lessons.Length,14,Accent);
            TutorialText(heading,lesson.Title,25,TextColor);TutorialText(heading,lesson.Summary,17,TextColor);
            TutorialNavigation(heading,lessons.Length);
            for(int start=0;start<lessons.Length;start+=4){
                var topics=TutorialButtonRow(heading);
                for(int index=start;index<Math.Min(start+4,lessons.Length);index++){
                    int selected=index;Button(topics,(index+1)+"  "+lessons[index].ShortTitle,()=>{TutorialPosition.Select(selected,lessons.Length);Build();},index==TutorialPosition.Index);
                }
            }
            foreach(var block in lesson.Blocks){
                var card=TutorialStack(block.Heading,_rows);Image(card,block.Example?new Color(.105f,.145f,.10f):new Color(.08f,.105f,.12f));
                TutorialText(card,(block.Example?"SAY  /  ":"")+block.Heading,18,block.Example?new Color(1,.87f,.43f):Accent);
                TutorialText(card,block.Text,18,block.Example?new Color(1,.94f,.72f):TextColor);
            }
            TutorialNavigation(_rows,lessons.Length);
            var links=TutorialButtonRow(_rows);Button(links,"Voice & controls",()=>TutorialSettingsLink("Voice & controls"));Button(links,"HUD settings",()=>TutorialSettingsLink("HUD"));Button(links,"Gameplay settings",()=>TutorialSettingsLink("Gameplay"));
        }
        void Row(RadioSetting item){
            var row=Rect(item.Label,_rows);var le=row.gameObject.AddComponent<LayoutElement>();le.preferredHeight=string.IsNullOrEmpty(item.Help)?55:82;
            Image(row,new Color(.08f,.105f,.12f));
            var label=Label(row,item.Label,19);label.rectTransform.anchorMin=new Vector2(0,1);label.rectTransform.anchorMax=new Vector2(.58f,1);label.rectTransform.pivot=new Vector2(0,1);label.rectTransform.offsetMin=new Vector2(10,-38);label.rectTransform.offsetMax=new Vector2(-5,-4);
            if(!string.IsNullOrEmpty(item.Help)){var help=Label(row,item.Help,14,Dim);help.enableWordWrapping=true;help.rectTransform.anchorMin=Vector2.zero;help.rectTransform.anchorMax=new Vector2(1,0);help.rectTransform.pivot=Vector2.zero;help.rectTransform.anchoredPosition=new Vector2(10,4);help.rectTransform.sizeDelta=new Vector2(-20,34);}
            var control=Rect("Control",row);control.anchorMin=new Vector2(.61f,1);control.anchorMax=new Vector2(1,1);control.pivot=new Vector2(0,1);control.offsetMin=new Vector2(0,-43);control.offsetMax=new Vector2(-10,-5);
            if(item.Draft is bool){var button=Button(control,(bool)item.Draft?"ON":"OFF",null);Stretch(button.transform as RectTransform);var text=button.GetComponentInChildren<TMP_Text>();button.onClick.AddListener(()=>{item.Draft=!(bool)item.Draft;text.text=(bool)item.Draft?"ON":"OFF";});}
            else if(item.Binding){var button=Button(control,item.Draft.ToString(),null);Stretch(button.transform as RectTransform);var text=button.GetComponentInChildren<TMP_Text>();button.onClick.AddListener(()=>{if(_captureLabel!=null&&_capture!=null)_captureLabel.text=_capture.Draft.ToString();_capture=item;_captureLabel=text;_armedFrame=Time.frameCount+2;text.text="Press a key…";_notice.text="Press a keyboard, mouse or joystick button. Escape cancels.";});}
            else if(item.Draft is float){
                var value=Label(control,Format(item),16,Accent);value.alignment=TextAlignmentOptions.Right;value.rectTransform.anchorMin=new Vector2(.72f,0);value.rectTransform.anchorMax=Vector2.one;value.rectTransform.offsetMin=Vector2.zero;value.rectTransform.offsetMax=Vector2.zero;
                var rail=Rect("Slider",control);rail.anchorMin=Vector2.zero;rail.anchorMax=new Vector2(.68f,1);rail.offsetMin=new Vector2(6,0);rail.offsetMax=new Vector2(-6,0);
                var track=Rect("Track",rail);track.anchorMin=new Vector2(0,.4f);track.anchorMax=new Vector2(1,.6f);track.offsetMin=Vector2.zero;track.offsetMax=Vector2.zero;Image(track,new Color(.25f,.32f,.35f));
                var handleArea=Rect("Handle area",rail);Stretch(handleArea);var handle=Rect("Handle",handleArea);handle.sizeDelta=new Vector2(13,25);var handleImage=Image(handle,Accent);
                var slider=rail.gameObject.AddComponent<Slider>();slider.handleRect=handle;slider.targetGraphic=handleImage;slider.minValue=item.Min;slider.maxValue=item.Max;slider.SetValueWithoutNotify((float)item.Draft);slider.onValueChanged.AddListener(v=>{item.Draft=v;value.text=Format(item);});
            }else if(item.Entry.SettingType.IsEnum){
                var options=Enum.GetValues(item.Entry.SettingType);var button=Button(control,item.Draft.ToString(),null);Stretch(button.transform as RectTransform);var text=button.GetComponentInChildren<TMP_Text>();button.onClick.AddListener(()=>{int index=Array.IndexOf(options,item.Draft);item.Draft=options.GetValue((index+1)%options.Length);text.text=item.Draft.ToString();});
            }else if(item.Entry.Description.AcceptableValues is BepInEx.Configuration.AcceptableValueList<string> choices){
                var options=choices.AcceptableValues;var button=Button(control,item.Draft.ToString(),null);Stretch(button.transform as RectTransform);var text=button.GetComponentInChildren<TMP_Text>();button.onClick.AddListener(()=>{int index=Array.IndexOf(options,(string)item.Draft);item.Draft=options[(index+1)%options.Length];text.text=item.Draft.ToString();});
            }else if(item.Entry==Plugin.Cfg.VoiceMicrophoneDevice){
                var options=new List<string>{"Default"};foreach(string device in Microphone.devices)if(!options.Contains(device))options.Add(device);
                string selected=string.IsNullOrWhiteSpace((string)item.Draft)?"Default":(string)item.Draft;if(!options.Contains(selected))options.Add(selected);
                var button=Button(control,selected,null);Stretch(button.transform as RectTransform);var text=button.GetComponentInChildren<TMP_Text>();button.onClick.AddListener(()=>{selected=options[(options.IndexOf(selected)+1)%options.Count];item.Draft=selected=="Default"?"":selected;text.text=selected;});
            }
        }
        static string Format(RadioSetting x)=>x.Percent?Mathf.RoundToInt((float)x.Draft*100)+"%":((float)x.Draft).ToString("0.##")+(x.Entry.Definition.Key=="ChancePerMissionPercent"?"%":"");
        void Update(){if(_capture==null||Time.frameCount<_armedFrame)return;if(Input.GetKeyDown(KeyCode.Escape)){_captureLabel.text=_capture.Draft.ToString();_capture=null;_notice.text="Binding unchanged.";return;}
            foreach(KeyCode key in Enum.GetValues(typeof(KeyCode))){if(key==KeyCode.None||Modifier(key)||!Input.GetKeyDown(key))continue;
                if(_capture.Entry.SettingType==typeof(KeyboardShortcut)){var mods=new List<KeyCode>();foreach(var mod in new[]{KeyCode.LeftControl,KeyCode.RightControl,KeyCode.LeftShift,KeyCode.RightShift,KeyCode.LeftAlt,KeyCode.RightAlt})if(Input.GetKey(mod))mods.Add(mod);_capture.Draft=new KeyboardShortcut(key,mods.ToArray());}
                else _capture.Draft=key;
                _captureLabel.text=_capture.Draft.ToString();_capture=null;_notice.text="Binding ready. Select Apply to save.";break;}}
        static bool Modifier(KeyCode key)=>key==KeyCode.LeftControl||key==KeyCode.RightControl||key==KeyCode.LeftShift||key==KeyCode.RightShift||key==KeyCode.LeftAlt||key==KeyCode.RightAlt;
        static RectTransform Rect(string name,Transform parent){var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);return (RectTransform)go.transform;}
        static void Stretch(RectTransform r){r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=Vector2.zero;r.offsetMax=Vector2.zero;}
        static void Place(RectTransform r,float x,float y,float width,float height){r.anchorMin=new Vector2(0,1);r.anchorMax=new Vector2(0,1);r.pivot=new Vector2(0,1);r.anchoredPosition=new Vector2(x,-y);r.sizeDelta=new Vector2(width,height);}
        static Image Image(RectTransform r,Color color){var image=r.gameObject.AddComponent<Image>();image.color=color;return image;}
        TMP_Text Label(Transform parent,string text,float size,Color? color=null){var r=Rect("Label",parent);var label=r.gameObject.AddComponent<TextMeshProUGUI>();if(Font!=null)label.font=Font;label.text=text;label.richText=false;label.fontSize=size;label.color=color??TextColor;label.raycastTarget=false;label.enableWordWrapping=false;label.overflowMode=TextOverflowModes.Ellipsis;return label;}
        Button Button(Transform parent,string caption,UnityEngine.Events.UnityAction action,bool active=false){var r=Rect(caption,parent);var image=Image(r,active?new Color(.12f,.28f,.32f):new Color(.14f,.19f,.21f));var button=r.gameObject.AddComponent<Button>();button.targetGraphic=image;var colors=button.colors;colors.highlightedColor=new Color(.55f,.8f,.85f);colors.pressedColor=new Color(.3f,.6f,.65f);button.colors=colors;var label=Label(r,caption,17);label.alignment=TextAlignmentOptions.Center;label.enableAutoSizing=true;label.fontSizeMin=12;label.fontSizeMax=17;Stretch(label.rectTransform);if(action!=null)button.onClick.AddListener(action);return button;}
    }
    internal sealed class RadioTutorialColumn:MonoBehaviour {
        RectTransform _column;
        internal void Configure(RectTransform column){_column=column;Fit();}
        void OnRectTransformDimensionsChange(){Fit();}
        void Fit(){
            if(_column==null)return;var viewport=transform as RectTransform;if(viewport==null)return;
            _column.anchorMin=_column.anchorMax=new Vector2(.5f,1);_column.pivot=new Vector2(.5f,1);
            _column.anchoredPosition=Vector2.zero;float width=Mathf.Min(1040,Mathf.Max(100,viewport.rect.width));
            _column.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,width);
        }
    }
}
