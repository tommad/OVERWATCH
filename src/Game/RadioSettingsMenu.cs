using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Overwatch.Game {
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
    internal sealed partial class RadioSettingsPage:MonoBehaviour {
        public TMP_FontAsset Font;public Color TextColor=new Color(.9f,.94f,.94f);
        RadioSettingsModel _model;string _group="Audio";RectTransform _root,_rows;TMP_Text _notice;
        RadioSetting _capture;TMP_Text _captureLabel;bool _counted;
        Button _syncRetry;
        static readonly string[] Groups={"Tutorial","Audio","Voice & controls","HUD","Gameplay","Easter eggs","Optional add-ons","Advanced","Debug","Support"};
        static readonly RadioTutorialNavigation TutorialPosition=new RadioTutorialNavigation();
        bool _standaloneTutorial;
        internal void ConfigureStandaloneTutorial()
        {
            _standaloneTutorial = true;
            _group = "Tutorial";
            TutorialPosition.Select(0, 1);
        }
        static readonly Color Panel=new Color(.045f,.065f,.075f,.98f),Accent=new Color(.36f,.78f,.9f),Dim=new Color(.6f,.68f,.71f);
        void OnEnable()
        {
            if(Plugin.Cfg==null)return;
            _counted=true;RadioSettingsMenu.OpenPages++;
            _model=new RadioSettingsModel(Plugin.Cfg);
            Build();
        }
        void OnDisable(){StopCapture();if(_counted){RadioSettingsMenu.OpenPages=Math.Max(0,RadioSettingsMenu.OpenPages-1);_counted=false;}}
        void Build(){
            StopMicCheck();
            if(_root!=null){_root.gameObject.SetActive(false);Object.Destroy(_root.gameObject);}
            _root=Rect("Contents",transform);Stretch(_root);Image(_root,Panel);
            if (!_standaloneTutorial)
            {
                var heading=Label(_root,"OVERWATCH",27);Place(heading.rectTransform,20,12,650,42);
                _shownRelease = null;
                _updateHint=Label(_root,"Radio, voice controls and cockpit display",17,Dim);
                var hint=_updateHint;Place(hint.rectTransform,20,53,650,28);
                // Split crowded menus into two rows so the longer labels fit.
                int columns = _root.rect.width >= 1140 ? Groups.Length : (Groups.Length + 1) / 2;
                RectTransform tabs = null;
                for (int i=0; i<Groups.Length; i++)
                {
                    if (i%columns==0)
                    {
                        tabs=Rect("Sections",_root);
                        tabs.anchorMin=new Vector2(0,1);tabs.anchorMax=new Vector2(1,1);tabs.pivot=new Vector2(0,1);
                        tabs.anchoredPosition=new Vector2(20,-87-42*(i/columns));tabs.sizeDelta=new Vector2(-40,36);
                        var layoutGroup=tabs.gameObject.AddComponent<HorizontalLayoutGroup>();
                        layoutGroup.spacing=6;layoutGroup.childForceExpandWidth=true;layoutGroup.childForceExpandHeight=true;
                    }
                    string selected=Groups[i];
                    Button(tabs,selected=="Optional add-ons"?"Add-ons":selected,()=>{StopCapture();_group=selected;Build();},selected==_group);
                }
            }
            var viewport=Rect("Scroll",_root);viewport.anchorMin=new Vector2(0,0);viewport.anchorMax=Vector2.one;viewport.offsetMin=new Vector2(20,_standaloneTutorial?0:112);viewport.offsetMax=new Vector2(-20,_standaloneTutorial?0:(_root.rect.width>=1140?-135:-177));
            Image(viewport,new Color(.07f,.09f,.1f));viewport.gameObject.AddComponent<RectMask2D>();
            var scroll=viewport.gameObject.AddComponent<ScrollRect>();scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=35;scroll.viewport=viewport;
            _rows=Rect("Rows",viewport);_rows.anchorMin=new Vector2(0,1);_rows.anchorMax=Vector2.one;_rows.pivot=new Vector2(.5f,1);_rows.offsetMin=Vector2.zero;_rows.offsetMax=Vector2.zero;scroll.content=_rows;
            var layout=_rows.gameObject.AddComponent<VerticalLayoutGroup>();layout.padding=new RectOffset(14,14,8,8);layout.spacing=6;layout.childForceExpandHeight=false;layout.childControlHeight=true;layout.childForceExpandWidth=true;
            var fitter=_rows.gameObject.AddComponent<ContentSizeFitter>();fitter.verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            if(_group=="Tutorial")viewport.gameObject.AddComponent<RadioTutorialColumn>().Configure(_rows);
            if(_group=="Tutorial")BuildTutorial();
            else if(_group=="Advanced")BuildAdvanced();
            else if(_group=="Support")BuildSupport();
            else if(_group=="Debug")BuildDebug();
            else if(_group=="Optional add-ons")BuildAddons();
            else {
                if (_group == "Voice & controls") DeviceRow();
                foreach(var item in _model.Items)if(item.Group==_group)Row(item);
            }
            if (_standaloneTutorial) return;
            var footer=Rect("Footer",_root);footer.anchorMin=Vector2.zero;footer.anchorMax=new Vector2(1,0);footer.pivot=Vector2.zero;footer.anchoredPosition=new Vector2(20,14);footer.sizeDelta=new Vector2(-40,85);
            _notice=Label(footer,_group=="Tutorial"?"Guide uses saved bindings. Apply any pending edits before trying them.":
                _group=="Support"?"Support actions take effect immediately. Only Send uploads a report.":
                _group=="Debug"?"Cameo actions apply immediately.":"Changes apply when you select Apply.",16,Dim);Place(_notice.rectTransform,0,0,780,28);
            var cancel=Button(footer,"Cancel changes",()=>{_model.Discard();StopCapture();Build();});Place(cancel.transform as RectTransform,0,37,180,38);
            var apply=Button(footer,"Apply",()=>{StopCapture();if(_model.Apply(out var message)){_notice.color=Accent;}else _notice.color=new Color(1,.5f,.35f);_notice.text=message;},true);Place(apply.transform as RectTransform,194,37,150,38);
            if (Comms.MultiplayerRadio.ShowStatus && !Comms.MultiplayerRadio.Host)
            {
                _syncRetry=Button(footer,"Retry synchronization",()=>{_notice.text=Comms.MultiplayerRadio.RetrySynchronization();});
                Place(_syncRetry.transform as RectTransform,358,37,240,38);
                _syncRetry.interactable=Comms.MultiplayerRadio.CanRetrySynchronization;
            }
            var version=Label(footer,"OVERWATCH "+Plugin.DisplayVersion,14,Dim);var vr=version.rectTransform;vr.anchorMin=new Vector2(1,0);vr.anchorMax=new Vector2(1,0);vr.pivot=new Vector2(1,0);vr.anchoredPosition=Vector2.zero;vr.sizeDelta=new Vector2(230,25);version.alignment=TextAlignmentOptions.Right;
        }
        void BuildAddons()
        {
            var card=TutorialStack("NVIDIA speech recognition",_rows);
            Image(card,new Color(.08f,.105f,.12f));
            TutorialText(card,"NVIDIA speech recognition",24,TextColor);
            var addon=NvidiaSpeechAddon.Current;
            if(addon?.Offered!=true)
            {
                TutorialText(card,"The NVIDIA download is offered on supported Windows installs using an NVIDIA graphics adapter. CPU speech is available.",17,Dim);
                return;
            }
            TutorialText(card,"Download or repair the NVIDIA model here. To repair an active model, switch to CPU speech and restart first.",17,Dim);
            Button(TutorialButtonRow(card),"NVIDIA speech options",addon.ShowOptions,true);
        }
        void BuildDebug()
        {
            var card = TutorialStack("Cameo testing", _rows);
            TutorialText(card, "Cameo testing", 24, TextColor);
            var status = TutorialText(card, RadioRuntime.DebugRadioStatus, 17, Dim);
            bool flying = DebugAircraftSpawner.Allowed(RadioRuntime.RecognitionSnapshot);
            var characters = TutorialButtonRow(card);
            Button(characters, "Spawn Lawnmower 1", () => RunDebug("lawnmower")).interactable = flying;
            Button(characters, "Spawn Dominican Papi 6-9", () => RunDebug("papi")).interactable = flying;
            Button(characters, "Spawn Solo 1", () => RunDebug("solo")).interactable = flying;
            var actions = TutorialButtonRow(card);
            Button(actions, "Replay cameo opening", () => RunDebug(null)).interactable = flying;
            var services = TutorialText(card, RadioRuntime.ServiceStatusLine, 15, Dim);
            Button(actions, "Refresh status", () =>
            {
                status.text = RadioRuntime.DebugRadioStatus;
                services.text = RadioRuntime.ServiceStatusLine;
            });
        }

        void RunDebug(string character)
        {
            bool success = RadioRuntime.RunDebugCameo(character, out var message);
            _notice.color = success ? Accent : new Color(1,.5f,.35f);
            _notice.text = message;
        }
        RadioTutorialContext TutorialContext(){
            string station=TowerControlWorld.Current?.Site.Name??RadioNetPanel.TowerStation;
            return BuildTutorialContext(Plugin.Cfg,station);
        }
        internal static RadioTutorialContext BuildTutorialContext(Config c,string station){
            var view=new RadioTutorialContext{Callsign=c.EffectivePlayerCallsign};
            view.Tower=string.IsNullOrEmpty(station)||station=="No local tower"?"Maris Tower":station=="Carrier Control"?station:Overwatch.Comms.TowerRadioNames.Spoken(station);
            view.Bindings["ptt"]=c.Extended.Text(c.VoicePushToTalkKey);view.Bindings["airPtt"]=c.Extended.Text(c.VoiceAirPushToTalkKey);
            view.Bindings["channelUp"]=c.Extended.Text(c.RadioChannelNext);view.Bindings["channelDown"]=c.Extended.Text(c.RadioChannelPrevious);
            view.Bindings["monitor"]=c.Extended.Text(c.RadioMonitorSelectedToggle);view.Bindings["priority"]=c.Extended.Text(c.RadioMonitorCommandToggle);
            view.Bindings["menuOpen"]=c.Extended.Text(c.QuickRadioOpen);view.Bindings["menuPrevious"]=c.Extended.Text(c.QuickRadioPrevious);view.Bindings["menuNext"]=c.Extended.Text(c.QuickRadioNext);
            view.Bindings["menuUp"]=c.Extended.Text(c.QuickRadioUp);view.Bindings["menuDown"]=c.Extended.Text(c.QuickRadioDown);
            view.Bindings["menuConfirm"]=c.Extended.Text(c.QuickRadioConfirm);view.Bindings["menuCancel"]=c.Extended.Text(c.QuickRadioCancel);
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
        void TutorialSettingsLink(string group){StopCapture();_group=group;Build();}
        void BuildTutorial(){
            var lessons=RadioTutorial.Lessons(TutorialContext());TutorialPosition.Select(TutorialPosition.Index,lessons.Length);var lesson=lessons[TutorialPosition.Index];
            var heading=TutorialStack("Tutorial lesson",_rows);Image(heading,new Color(.075f,.15f,.16f));
            TutorialText(heading,"FLIGHT GUIDE  /  "+(TutorialPosition.Index+1)+" OF "+lessons.Length,14,Accent);
            TutorialText(heading,lesson.Title,25,TextColor);TutorialText(heading,lesson.Summary,17,TextColor);
            TutorialNavigation(heading,lessons.Length);
            for(int start=0;start<lessons.Length;start+=3){
                var topics=TutorialButtonRow(heading);
                for(int index=start;index<Math.Min(start+3,lessons.Length);index++){
                    int selected=index;Button(topics,(index+1)+"  "+lessons[index].ShortTitle,()=>{TutorialPosition.Select(selected,lessons.Length);Build();},index==TutorialPosition.Index);
                }
            }
            if (lesson.Id == RadioTutorial.MapTasksId) BuildTaskBoardExample();
            foreach(var block in lesson.Blocks){
                var card=TutorialStack(block.Heading,_rows);Image(card,block.Example?new Color(.105f,.145f,.10f):new Color(.08f,.105f,.12f));
                TutorialText(card,(block.Example?"SAY  /  ":"")+block.Heading,18,block.Example?new Color(1,.87f,.43f):Accent);
                TutorialText(card,block.Text,18,block.Example?new Color(1,.94f,.72f):TextColor);
            }
            TutorialNavigation(_rows,lessons.Length);
            if (_standaloneTutorial) return;
            var links=TutorialButtonRow(_rows);Button(links,"Voice & controls",()=>TutorialSettingsLink("Voice & controls"));Button(links,"HUD settings",()=>TutorialSettingsLink("HUD"));Button(links,"Gameplay settings",()=>TutorialSettingsLink("Gameplay"));
        }
        void BuildTaskBoardExample()
        {
            var card = TutorialStack("Task board illustration", _rows);
            Image(card, new Color(.08f, .105f, .12f));
            TutorialText(card, "Example task board", 18, Accent);
            var preview = Rect("Map and TASK panel", card);
            preview.gameObject.AddComponent<LayoutElement>().preferredHeight = 238;
            Image(preview, new Color(.02f, .05f, .04f)).raycastTarget = false;

            var map = Rect("Map with friendly Locate highlight", preview);
            map.anchorMin = Vector2.zero;
            map.anchorMax = new Vector2(.43f, 1);
            map.offsetMin = new Vector2(6, 6);
            map.offsetMax = new Vector2(-6, -6);
            Image(map, new Color(.12f, .19f, .15f)).raycastTarget = false;
            var grid = new Color(.26f, .36f, .30f, .65f);
            for (int i = 1; i <= 5; i++)
            {
                float step = i / 6f;
                ExampleGridLine(map, new Vector2(step, 0), new Vector2(step, 1), new Vector2(1, 0), grid);
                ExampleGridLine(map, new Vector2(0, step), new Vector2(1, step), new Vector2(0, 1), grid);
            }
            var blue = new Color(.36f, .72f, 1f);
            var marker = Rect("Hunter 3", map);
            marker.anchorMin = marker.anchorMax = new Vector2(.5f, .54f);
            marker.sizeDelta = new Vector2(66, 66);
            for (int i = 0; i < 32; i++)
            {
                const float step = 2 * Mathf.PI / 32;
                Vector2 from = new Vector2(Mathf.Cos(i * step), Mathf.Sin(i * step));
                Vector2 to = new Vector2(Mathf.Cos((i + 1) * step), Mathf.Sin((i + 1) * step));
                var segment = Rect("Locate circle segment", marker);
                segment.anchorMin = segment.anchorMax = (from + to) * .25f + Vector2.one * .5f;
                Vector2 delta = (to - from) * 33f;
                segment.sizeDelta = new Vector2(delta.magnitude + 1, 2);
                segment.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
                Image(segment, blue).raycastTarget = false;
            }
            ExampleLabel(marker, "◆", 19, blue, 0, 0, 1, 1);
            ExampleLabel(map, "TACTICAL MAP", 15, TextColor, .03f, .82f, .97f, .98f);
            ExampleLabel(map, "HUNTER 3", 16, blue, 0, .19f, 1, .35f);

            var board = Rect("TASK tab and rows", preview);
            board.anchorMin = new Vector2(.43f, 0);
            board.anchorMax = Vector2.one;
            board.offsetMin = new Vector2(6, 6);
            board.offsetMax = new Vector2(-6, -6);
            Image(board, new Color(.01f, .045f, .02f)).raycastTarget = false;
            var green = new Color(.50f, .97f, .56f);
            var amber = new Color(1f, .73f, .37f);
            var button = new Color(.055f, .22f, .085f);
            ExampleLabel(board, "OVERWATCH / TASKING", 17, green, .02f, .82f, .76f, .98f);
            ExampleLabel(board, "TASK", 17, green, .80f, .82f, .98f, .98f, button);
            ExampleLabel(board, "ALL      HELP      TASKS      ASSIGNED", 14, green, .02f, .64f, .98f, .80f, button);
            ExampleLabel(board, "!  HUNTER 3   /   CRITICAL", 16, amber, .02f, .46f, .98f, .62f, new Color(.31f, .18f, .04f));
            ExampleLabel(board, "STRIKE OPPORTUNITY   /   OPEN", 15, green, .02f, .29f, .98f, .44f, new Color(.03f, .09f, .05f));
            ExampleLabel(board, "ACCEPT", 14, green, .02f, .04f, .33f, .22f, button);
            ExampleLabel(board, "LOCATE", 14, green, .35f, .04f, .65f, .22f, button);
            ExampleLabel(board, "BRIEF", 14, Dim, .67f, .04f, .98f, .22f, button);
            TutorialText(card, "Selecting Locate centers the map and briefly circles the friendly requester.", 15, Dim);
        }

        static void ExampleGridLine(RectTransform parent, Vector2 from, Vector2 to, Vector2 thickness, Color color)
        {
            var line = Rect("Map grid line", parent);
            line.anchorMin = from;
            line.anchorMax = to;
            line.sizeDelta = thickness;
            Image(line, color).raycastTarget = false;
        }

        void ExampleLabel(RectTransform parent, string text, float size, Color color,
            float left, float bottom, float right, float top, Color? background = null)
        {
            var container = Rect(text, parent);
            container.anchorMin = new Vector2(left, bottom);
            container.anchorMax = new Vector2(right, top);
            container.offsetMin = container.offsetMax = Vector2.zero;
            if (background.HasValue) Image(container, background.Value).raycastTarget = false;
            var label = Label(container, text, size, color);
            Stretch(label.rectTransform);
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 10;
            label.fontSizeMax = size;
        }

        void Row(RadioSetting item){
            var row=Rect(item.Label,_rows);var le=row.gameObject.AddComponent<LayoutElement>();le.preferredHeight=string.IsNullOrEmpty(item.Help)?55:82;
            Image(row,new Color(.08f,.105f,.12f));
            var label=Label(row,item.Label,19);label.rectTransform.anchorMin=new Vector2(0,1);label.rectTransform.anchorMax=new Vector2(.58f,1);label.rectTransform.pivot=new Vector2(0,1);label.rectTransform.offsetMin=new Vector2(10,-38);label.rectTransform.offsetMax=new Vector2(-5,-4);
            if(!string.IsNullOrEmpty(item.Help)){var help=Label(row,item.Help,14,Dim);help.enableWordWrapping=true;help.rectTransform.anchorMin=Vector2.zero;help.rectTransform.anchorMax=new Vector2(1,0);help.rectTransform.pivot=Vector2.zero;help.rectTransform.anchoredPosition=new Vector2(10,4);help.rectTransform.sizeDelta=new Vector2(-20,34);}
            var control=Rect("Control",row);control.anchorMin=new Vector2(.61f,1);control.anchorMax=new Vector2(1,1);control.pivot=new Vector2(0,1);control.offsetMin=new Vector2(0,-43);control.offsetMax=new Vector2(-10,-5);
            if(item.Draft is bool){var button=Button(control,(bool)item.Draft?"ON":"OFF",null);Stretch(button.transform as RectTransform);var text=button.GetComponentInChildren<TMP_Text>();button.onClick.AddListener(()=>{item.Draft=!(bool)item.Draft;text.text=(bool)item.Draft?"ON":"OFF";});}
            else if(item.Binding){
                var button=Button(control,item.Draft.ToString(),null);
                Stretch(button.transform as RectTransform);
                var text=button.GetComponentInChildren<TMP_Text>();
                button.onClick.AddListener(()=>BeginCapture(item,text));
            }
            else if(item.Draft is int && item.Entry.Description.AcceptableValues is AcceptableValueRange<int> range){
                var button=Button(control,item.Draft.ToString(),null);Stretch(button.transform as RectTransform);
                var text=button.GetComponentInChildren<TMP_Text>();
                button.onClick.AddListener(()=>{int n=(int)item.Draft;item.Draft=n>=range.MaxValue?range.MinValue:n+1;text.text=item.Draft.ToString();});
            }
            else if(item.Draft is float){
                var value=Label(control,Format(item),16,Accent);value.alignment=TextAlignmentOptions.Right;value.rectTransform.anchorMin=new Vector2(.72f,0);value.rectTransform.anchorMax=Vector2.one;value.rectTransform.offsetMin=Vector2.zero;value.rectTransform.offsetMax=Vector2.zero;
                var rail=Rect("Slider",control);rail.anchorMin=Vector2.zero;rail.anchorMax=new Vector2(.68f,1);rail.offsetMin=new Vector2(6,0);rail.offsetMax=new Vector2(-6,0);
                var track=Rect("Track",rail);track.anchorMin=new Vector2(0,.4f);track.anchorMax=new Vector2(1,.6f);track.offsetMin=Vector2.zero;track.offsetMax=Vector2.zero;Image(track,new Color(.25f,.32f,.35f));
                var handleArea=Rect("Handle area",rail);Stretch(handleArea);var handle=Rect("Handle",handleArea);handle.sizeDelta=new Vector2(13,25);var handleImage=Image(handle,Accent);
                var slider=rail.gameObject.AddComponent<Slider>();slider.handleRect=handle;slider.targetGraphic=handleImage;slider.minValue=item.Min;slider.maxValue=item.Max;slider.SetValueWithoutNotify((float)item.Draft);slider.onValueChanged.AddListener(v=>{
                    item.Draft=item.Entry==Plugin.Cfg.RadioRepeatDelayMs ? (float)Math.Round(v/10f)*10f : v;
                    value.text=Format(item);
                });
            }else if(item.Entry.SettingType.IsEnum){
                var options=Enum.GetValues(item.Entry.SettingType);var button=Button(control,item.Draft.ToString(),null);Stretch(button.transform as RectTransform);var text=button.GetComponentInChildren<TMP_Text>();button.onClick.AddListener(()=>{int index=Array.IndexOf(options,item.Draft);item.Draft=options.GetValue((index+1)%options.Length);text.text=item.Draft.ToString();});
            }else if(item.Entry.Description.AcceptableValues is BepInEx.Configuration.AcceptableValueList<string> choices){
                var options=choices.AcceptableValues;var button=Button(control,item.Draft.ToString(),null);Stretch(button.transform as RectTransform);var text=button.GetComponentInChildren<TMP_Text>();button.onClick.AddListener(()=>{int index=Array.IndexOf(options,(string)item.Draft);item.Draft=options[(index+1)%options.Length];text.text=item.Draft.ToString();});
            }else if(item.Entry==Plugin.Cfg.VoiceMicrophoneDevice){
                var button=Button(control,"",null);Stretch(button.transform as RectTransform);
                var text=button.GetComponentInChildren<TMP_Text>();
                text.richText=false;
                string selected=(string)item.Draft??"";
                text.text=selected.Length==0?"Default":selected;
                button.onClick.AddListener(()=>
                {
                    StopCapture();
                    var options=new List<string>{""};
                    foreach(string device in Speech.RadioMicrophone.Devices())
                        if(!string.IsNullOrWhiteSpace(device)&&!options.Contains(device))options.Add(device);
                    selected=options[(options.IndexOf(selected)+1)%options.Count];
                    item.Draft=selected;
                    text.text=selected.Length==0?"Default":selected;
                    testResult.text=TestPrompt;
                });
                BuildMicCheck(item);
            }
        }
        static string Format(RadioSetting x)=>x.Percent?Mathf.RoundToInt((float)x.Draft*100)+"%":((float)x.Draft).ToString("0.###")+(x.Entry.Definition.Key=="ChancePerMissionPercent"?"%":"");
        int _bindingDevice;
        string _deviceName;
        RadioBindingCapture _listener;
        static readonly Func<KeyCode,bool> Held = Input.GetKey, Down = Input.GetKeyDown;

        static string DeviceName(int slot, string[] names)
        {
            if (slot < 0) return "Keyboard / mouse";
            if (slot == 0) return "Any device";
            if (names == null || slot > names.Length || string.IsNullOrWhiteSpace(names[slot-1])) return null;
            return "J" + slot + " · " + names[slot-1];
        }

        void DeviceRow()
        {
            var row = Rect("Binding source", _rows);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 54;
            Image(row, new Color(.08f,.105f,.12f));
            var label = Label(row, "Bind controls from", 19);
            Place(label.rectTransform, 10, 7, 205, 38);
            var button = Button(row, "", null);
            var area = (RectTransform)button.transform;
            Stretch(area);
            area.offsetMin = new Vector2(220, 8);
            area.offsetMax = new Vector2(-10, -8);
            var caption = button.GetComponentInChildren<TMP_Text>();
            if (_bindingDevice > 0 && DeviceName(_bindingDevice,Input.GetJoystickNames()) != _deviceName)
                _bindingDevice = RadioBindingCapture.Auto;
            caption.text = _deviceName = DeviceName(_bindingDevice, Input.GetJoystickNames());
            button.onClick.AddListener(() => {
                StopCapture();
                var names = Input.GetJoystickNames();
                do {
                    _bindingDevice = _bindingDevice >= 8 ? RadioBindingCapture.KeyboardMouse : _bindingDevice + 1;
                    _deviceName = DeviceName(_bindingDevice, names);
                } while (_deviceName == null);
                _source = _bindingDevice == 0 ? PickerSource.Game : PickerSource.Standard;
                caption.text = _deviceName;
                _notice.text = "This filter only affects new bindings.";
            });
        }

        void StopCapture()
        {
            StopMicCheck();
            ClosePicker();
            if (_capture != null && _captureLabel != null) _captureLabel.text = _capture.Draft.ToString();
            _capture = null;
            _listener = null;
            _captureLabel = null;
        }

        void BeginCapture(RadioSetting item, TMP_Text label)
        {
            if (_capture == item) return;
            StopCapture();
            // The UI submit button is often joystick button zero. Deselect
            // the binding row so confirming the button cannot reopen capture.
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
            _capture = item;
            _captureLabel = label;
            StartListener(_bindingDevice);
        }
        void StartListener(int source)
        {
            if (source != RadioBindingCapture.KeyboardMouse && _source!=PickerSource.Standard)
            {
                _listener = null;
                ShowPicker();
                return;
            }
            _listener = new RadioBindingCapture(source, Time.unscaledTime, Held,
                _capture.Entry.SettingType == typeof(KeyboardShortcut));
            if (_listener.Picking) ShowPicker();
            else
            {
                _captureLabel.text = _listener.Prompt;
                _notice.text = "Press and release a key or mouse button. Esc cancels.";
            }
        }
        void CancelBinding(string reason)
        {
            StopCapture();
            _notice.text = reason;
        }
        void Update()
        {
            TickMicCheck();
            if (!_standaloneTutorial) RefreshSupport();
            if (_syncRetry != null) _syncRetry.interactable = Comms.MultiplayerRadio.CanRetrySynchronization;
            if (_capture == null) return;
            float now = Time.unscaledTime;
            if (_directPicker != null || _gamePicker != null)
            {
                if (!Application.isFocused || Input.GetKeyDown(KeyCode.Escape) || now >= _directDeadline)
                {
                    CancelBinding("Binding unchanged.");
                    return;
                }
                if (_gamePicker!=null) _gamePicker.Sample(now);
                else
                {
                    DirectRadio.Sample();
                    _directPicker.Update(DirectRadio.Devices,now);
                }
                DrawChoices(now);
                return;
            }
            _listener.Poll(now, Application.isFocused, Held, Down);
            if (_listener.Cancelled) { CancelBinding("Binding unchanged."); return; }
            if (_listener.Picking) { DrawChoices(now); return; }
            if (_listener.Result == KeyCode.None)
            {
                if (_captureLabel.text != _listener.Prompt) _captureLabel.text = _listener.Prompt;
                return;
            }
            FinishBinding();
        }
        void FinishBinding()
        {
            var key = _listener.Result;
            int slot = RadioBindingCapture.Slot(key);
            var device = DeviceName(slot, Input.GetJoystickNames());
            if (slot > 0 && (device == null || (_bindingDevice > 0 && device != _deviceName)))
            {
                StopCapture();
                _notice.text = "Device changed. Select your controller again.";
                return;
            }
            if (_capture.Entry.SettingType == typeof(KeyboardShortcut))
                _capture.Draft = new KeyboardShortcut(key, _listener.Chord);
            else _capture.Draft = key;
            _notice.text = "Review before Apply — " + _capture.Draft + " · " + (device ?? "J" + slot);
            StopCapture();
        }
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
