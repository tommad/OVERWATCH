using System;
using RadioChatter.Speech;
using RadioChatter.Comms;
using UnityEngine;
namespace RadioChatter.Audio {
 internal sealed class SidecarStatusHud {
  GUIStyle _style;RadioServiceState _last=RadioServiceState.Starting;float _since,_micNext;string _mic="Input not checked",_inputStamp;bool _micPresent;
  static Color Tone(RadioServiceState state)=>state==RadioServiceState.Ready?new Color(.45f,1f,.6f):state==RadioServiceState.Failed||state==RadioServiceState.Offline?new Color(1f,.5f,.4f):state==RadioServiceState.Disabled?new Color(.65f,.7f,.7f):new Color(1f,.85f,.4f);
  static string Clip(string text,int n=65){if(string.IsNullOrEmpty(text))return "";text=text.Replace('\r',' ').Replace('\n',' ');return text.Length>n?text.Substring(0,n-3)+"...":text;}
  public void Draw(SidecarSupervisor sidecar,Config cfg,float now,CloneVoiceSupervisor clone=null){
   if(sidecar==null||cfg==null)return;
   if(_style==null)_style=new GUIStyle(GUI.skin.label){fontSize=13,alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip};
   var recognition=!cfg.VoiceCommandsEnabled.Value?RadioServiceState.Disabled:sidecar.RecognitionState;
   if(recognition!=_last){_last=recognition;_since=now;}
   if(now>=_micNext){_micNext=now+2;try{var devices=Microphone.devices;_micPresent=devices!=null&&devices.Length>0;string selected=cfg.VoiceMicrophoneDevice.Value;string stamp=selected+"|"+string.Join(";",devices??new string[0]);if(stamp!=_inputStamp){RadioInputHealth.ResetInput();_inputStamp=stamp;}if(!string.IsNullOrEmpty(selected)){_micPresent=Array.Exists(devices??new string[0],x=>x==selected);_mic=_micPresent?"Selected input detected":"Selected input missing";}else _mic=_micPresent?"Default input detected":"No input device detected";}catch{_micPresent=false;_mic="Input device check failed";}}
   float width=Mathf.Min(470,Screen.width-20),height=176;var rect=new Rect(Screen.width-width-10,Screen.height-height-10,width,height);
   Color saved=GUI.color;GUI.color=new Color(.65f,1f,.75f,.96f);GUI.Box(rect,GUIContent.none);GUI.color=saved;
   float y=rect.y+4;Row(rect.x,y,width,"OVERWATCH  |  RADIO SERVICES",RadioServiceState.Ready);y+=21;
   int clips=RecordedRadioLibrary.Current?.Count??0;
   Row(rect.x,y,width,"Recordings: "+(cfg.RecordedRadioEnabled.Value?clips>0?clips+" clips indexed":"BANK MISSING":"DISABLED"),!cfg.RecordedRadioEnabled.Value?RadioServiceState.Disabled:clips>0?RadioServiceState.Ready:RadioServiceState.Failed);y+=19;
   string timer=recognition==RadioServiceState.Loading||recognition==RadioServiceState.Starting||recognition==RadioServiceState.Warming?" ("+Mathf.Max(0,Mathf.FloorToInt(now-_since))+"s)":"";
   string device=recognition==RadioServiceState.Ready?sidecar.RecognitionDevice=="cuda"?" / GPU":sidecar.RecognitionDevice=="cpu"?" / CPU":"":"";
   Row(rect.x,y,width,"Recognition: "+ServiceHealthPolicy.Label(recognition)+device+timer,recognition);y+=19;
   var brain=cfg.LocalLlmEnabled.Value?LocalBrainService.State:RadioServiceState.Disabled;
   Row(rect.x,y,width,"Interpreter: "+ServiceHealthPolicy.Label(brain),brain);y+=19;
   var fallback=!CloneVoiceSupervisor.Wanted(cfg)?RadioServiceState.Disabled:clone?.State??RadioServiceState.Starting;
   Row(rect.x,y,width,"Voice fallback: "+ServiceHealthPolicy.Label(fallback),fallback);y+=19;
   bool input=cfg.VoiceCommandsEnabled.Value||MultiplayerRadio.PlayerVoiceEnabled;
   string mic=!input?"DISABLED":RadioInputHealth.Busy?"DECODING":!string.IsNullOrEmpty(RadioInputHealth.Error)?RadioInputHealth.Error:RadioInputHealth.LastDecoded.Ticks>0?"Speech decoded "+Math.Max(0,(int)(DateTime.UtcNow-RadioInputHealth.LastDecoded).TotalSeconds)+"s ago":_mic+"; untested";
   Row(rect.x,y,width,"Microphone: "+mic,!input?RadioServiceState.Disabled:!string.IsNullOrEmpty(RadioInputHealth.Error)||!_micPresent?RadioServiceState.Failed:RadioInputHealth.Busy?RadioServiceState.Loading:RadioInputHealth.LastDecoded.Ticks>0?RadioServiceState.Ready:RadioServiceState.Loading);y+=19;
   bool panel=cfg.RadioNetsEnabled.Value&&cfg.RadioNetDisplay.Value;
   Row(rect.x,y,width,"Radio panel: "+(panel?"ENABLED (cockpit)":"DISABLED - see OVERWATCH settings"),panel?RadioServiceState.Ready:RadioServiceState.Disabled);y+=19;
   string detail=recognition==RadioServiceState.Failed||recognition==RadioServiceState.Offline?sidecar.FailureReason:brain==RadioServiceState.Failed||brain==RadioServiceState.Offline?LocalBrainService.Detail:recognition==RadioServiceState.Loading||recognition==RadioServiceState.Warming?"First recognition load can take 1-2 minutes.":"Use PTT to verify microphone input.";
   if((fallback==RadioServiceState.Failed||fallback==RadioServiceState.Offline)&&recognition==RadioServiceState.Ready&&brain==RadioServiceState.Ready)detail=clone?.Detail??detail;
   Row(rect.x,y,width,detail,RadioServiceState.Disabled);
  }
  void Row(float x,float y,float width,string text,RadioServiceState state){_style.normal.textColor=Tone(state);GUI.Label(new Rect(x+8,y,width-16,18),Clip(text),_style);}
 }
}
