using System;
using System.Linq;
using Overwatch.Comms;
using Overwatch.Game;
using UnityEngine;

namespace Overwatch.Audio {
 internal sealed class SubtitleOverlay {
  internal readonly RadioCaptionModel Model=new RadioCaptionModel();
  readonly RadioCaptionCanvas _canvas=new RadioCaptionCanvas();
  Config _config;GUIStyle _body,_header;float _nextNativeAttempt,_nextNativeLog,_lastNativeClock;
  internal void Configure(Config config)=>_config=config;
  internal int Begin(RadioRole role,RadioEventType type,string text,string speaker,float now,float duration,int priority,bool readback,TowerReadbackKind kind,float elapsed=0){
   int id=Model.Begin(RadioNetPolicy.For(role,type),speaker,text,now,duration,priority,RadioCaptionText.Urgent(type,priority));
   Model.Progress(id,elapsed);if(readback)Model.Readback(kind,text,now,id);return id;
  }
  internal void Progress(int id,float elapsed)=>Model.Progress(id,elapsed);
  internal void End(int id,float now,bool interrupted)=>Model.End(id,now,interrupted);
  internal void Interrupt(int id,float now)=>Model.Interrupt(id,now);
  internal void Message(RadioRole role,string text,float now,float seconds){
   // Unvoiced UI is limited to system notices and the pilot's own transcript.
   if(role!=RadioRole.System&&!RadioRoles.IsPlayerRole(role))return;
   var net=RadioRoles.IsPlayerRole(role)?RadioNetPanel.LastTransmit:role==RadioRole.System?RadioNet.Auto:RadioNetPolicy.For(role,RadioEventType.VoiceCommandResponse);
   string speaker=RadioCaptionIdentity.Speaker(role,RadioEventType.VoiceCommandResponse,text,RadioRuntime.RecognitionSnapshot,player:_config?.EffectivePlayerCallsign??"Falcon 1-1");
   float duration=Math.Max(seconds,Math.Min(35,1+RadioCaptionText.Words(text)*.28f));
   Model.Begin(net,speaker,text,now,duration,0,false,RadioRoles.IsPlayerRole(role)?RadioCaptionKind.Transcript:RadioCaptionKind.Notice);
  }
  public void Add(string text,float now,float displaySeconds,bool requiresReadback=false,TowerReadbackKind readbackKind=default,bool isAwacsCheckInPrompt=false){
   if(isAwacsCheckInPrompt){ShowRadioInstruction(text,now);return;}
   RadioRole role=RadioRole.System;string body=text??"";
   foreach(RadioRole candidate in Enum.GetValues(typeof(RadioRole))){string prefix=PrefixForRole(candidate);if(body.StartsWith(prefix+" ",StringComparison.Ordinal)){role=candidate;body=body.Substring(prefix.Length+1);break;}}
   if(requiresReadback)Model.Readback(readbackKind,body,now);else Message(role,body,now,displaySeconds);
  }
  public void ClearReadbackPrompt(TowerReadbackKind kind)=>Model.ClearReadback(kind);
  public void ShowAwacsCheckInPrompt(string awacs,string player,float now)=>ShowRadioInstruction("Report to "+(string.IsNullOrWhiteSpace(awacs)?"Overwatch":awacs)+": \""+awacs+", "+player+", checking in\"",now);
  internal void ShowRadioInstruction(string text,float now){if(text!=null&&text.StartsWith("[RADIO] ",StringComparison.Ordinal))text=text.Substring(8);Model.Instruction(text,now);}
  public void ClearAwacsCheckInPrompt()=>Model.ClearInstruction();
  public void Clear(){Model.Clear();_canvas.Hide();}
  internal void Shutdown(){Model.Clear();_canvas.Destroy();}
  internal static int PageCapacity(float width,float font)=>Math.Max(32,Math.Min(160,(int)(Math.Max(100,width)/Math.Max(8,font*.56f)*2)));
  internal RadioCaptionFrame Frame(float now,float width,float font,int maximum=4)=>Model.Frame(now,RadioNetPanel.Selected,_config==null||_config.SubtitleMonitored.Value,PageCapacity(width,font),maximum);
  internal void Tick(float now){
   if(now<_lastNativeClock){_nextNativeAttempt=0;_nextNativeLog=0;}_lastNativeClock=now;
   if(_config==null||!_config.SubtitlesEnabled.Value||!_config.StyledSubtitles.Value&&!HeadsetRadioSurface.Active){_canvas.Hide();return;}
   if(now<_nextNativeAttempt)return;
   try{_canvas.Render(this,_config,now);}catch(Exception error){_canvas.Hide();_nextNativeAttempt=now+2;if(now>=_nextNativeLog){_nextNativeLog=now+10;Plugin.Log?.LogWarning("Native radio captions unavailable; keeping the desktop text fallback: "+error.GetType().Name);}}
  }
  public void Draw(float now){
   if(HeadsetRadioSurface.Active||_config!=null&&_config.StyledSubtitles.Value&&_canvas.Visible)return;
   if(Event.current!=null&&Event.current.type!=EventType.Repaint)return;
   bool styled=_config==null||_config.StyledSubtitles.Value;
   float scale=_config?.SubtitleScale.Value??1,width=Mathf.Min(Screen.width-32,Mathf.Min(1200,Screen.width*(_config?.SubtitleWidth.Value??.7f)));
   if(width<=0)return;EnsureStyles(scale);int maximum=Mathf.Clamp((int)(Screen.height*.4f/Mathf.Max(40,_body.fontSize*3.4f)),1,4);var frame=Frame(now,width,_body.fontSize,maximum);if(frame.Empty)return;
   float y=Screen.height*(1-(_config?.SubtitleBottom.Value??.09f));var previous=GUI.color;
   float promptHeight=0;foreach(var p in frame.Prompts)promptHeight+=_body.CalcHeight(new GUIContent(p.Text),width-32)+42;
   var heights=frame.Cards.Select(c=>_body.CalcHeight(new GUIContent(c.Text),width-32)+(styled?37:18)).ToArray();
   int visible=CaptionLayoutBudget.VisibleCards(y-6,promptHeight,heights);if(visible<frame.Cards.Count)frame.Cards.RemoveRange(visible,frame.Cards.Count-visible);
   try{
    for(int i=frame.Prompts.Count-1;i>=0;i--){var prompt=frame.Prompts[i];float h=_body.CalcHeight(new GUIContent(prompt.Text),width-32)+35;y-=h;
     var rect=new Rect((Screen.width-width)*.5f,Math.Max(6,y),width,h);Fill(rect,new Color(.09f,.065f,.015f,.88f));GUI.color=new Color(1,.8f,.32f);GUI.Label(new Rect(rect.x+14,rect.y+5,width-28,22),prompt.Label,_header);GUI.Label(new Rect(rect.x+14,rect.y+28,width-28,h-30),prompt.Text,_body);y-=7;
    }
    for(int i=frame.Cards.Count-1;i>=0;i--){var card=frame.Cards[i];float bodyHeight=_body.CalcHeight(new GUIContent(card.Text),width-32),height=bodyHeight+(styled?37:18);y-=height;
     var rect=new Rect((Screen.width-width)*.5f,Math.Max(6,y),width,height);Fill(rect,new Color(.015f,.03f,.04f,(_config?.SubtitleBackdrop.Value??.62f)*card.Alpha));
     if(styled){Color accent=card.Urgent?new Color(1,.48f,.3f):_config?.SubtitleHudGreen.Value==true?new Color(.45f,1,.55f):new Color(.5f,.82f,1);
      Fill(new Rect(rect.x,rect.y,2,rect.height),accent);GUI.color=accent;GUI.Label(new Rect(rect.x+14,rect.y+6,width-28,22),Header(card),_header);
     }
     GUI.color=_config?.SubtitleHudGreen.Value==true?new Color(.65f,1,.7f,card.Alpha):new Color(1,1,1,card.Alpha);
     GUI.Label(new Rect(rect.x+14,rect.y+(styled?29:8),width-28,bodyHeight),card.Text,_body);y-=7;
    }
   }finally{GUI.color=previous;}
  }
  internal static string Header(RadioCaptionCard card)=>RadioCaptionText.Clean(card.Speaker).ToUpperInvariant()+"   /   "+RadioCaptionText.NetName(card.Net)+(card.Monitored?" · MON":"")+(card.Urgent?" · PRIORITY":"")+(card.Status.Length>0?" · "+card.Status:"")+(card.Pages>1?" · "+card.Page+"/"+card.Pages:"");
  void EnsureStyles(float scale){
   if(_body==null){_body=new GUIStyle(GUI.skin.label){wordWrap=true,richText=false,padding=new RectOffset(0,0,0,0),alignment=TextAnchor.UpperLeft};_header=new GUIStyle(_body){wordWrap=false,fontStyle=FontStyle.Bold};}
   _body.fontSize=Math.Max(14,Mathf.RoundToInt(20*Mathf.Clamp(Screen.height/1080f,.85f,1.45f)*scale));_header.fontSize=Math.Max(11,Mathf.RoundToInt(_body.fontSize*.67f));
  }
  static void Fill(Rect rect,Color color){var old=GUI.color;GUI.color=color;GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=old;}
  public static string PrefixForRole(RadioRole role)=>role==RadioRole.Tower?"[TWR]":role==RadioRole.Awacs?"[AWACS]":role==RadioRole.Player?"[PILOT]":role==RadioRole.PlayerTower?"[PLAYER-TWR]":role==RadioRole.PlayerFlight?"[PLAYER-FLIGHT]":role==RadioRole.PlayerAwacs?"[PLAYER-AWACS]":role==RadioRole.Game?"[COMMS]":"[Overwatch]";
 }
}
