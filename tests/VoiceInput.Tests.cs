// Offline Unity and service doubles. No physical device, file or network access.
using System;
using System.Threading;
using Overwatch.Audio;
using Overwatch.Game;
using Overwatch.Comms;
using UnityEngine;

namespace UnityEngine {
    class Object { public static void Destroy(AudioClip clip){clip.destroyed=true;} }
    class AudioClip {
        public int frequency,channels,samples;
        public bool destroyed,fail;
        public float amplitude;
        public bool GetData(float[] raw,int offset){
            if(fail||destroyed||offset<0||offset+raw.Length/channels>Microphone.position)return false;
            Array.Fill(raw,amplitude);return true;
        }
    }
    static class Microphone {
        internal const string Headset="Kopfhörer (AirPods)";
        public static string[] devices={Headset,"JBL"};
        public static int low,high,position,accept,opens,ends,channels=1;
        public static string name;
        public static AudioClip clip;
        public static void GetDeviceCaps(string n,out int min,out int max){min=low;max=high;}
        public static AudioClip Start(string n,bool loop,int length,int rate){
            if(loop)throw new Exception("Looping input");
            opens++;name=n;position=0;
            if(accept!=0&&rate!=accept)return null;
            return clip=new AudioClip{frequency=rate,channels=channels,samples=length*rate};
        }
        public static int GetPosition(string n)=>position;
        public static void End(string n){if(n!=name)throw new Exception("wrong device");ends++;}
    }
    static class Time {public static float unscaledTime;}
    static class Application {public static bool isFocused=true;}
    enum KeyCode { Escape }
    static class Input {
        public static bool mouse=true;
        public static bool GetMouseButtonUp(int i)=>mouse;
        public static bool GetKeyDown(KeyCode k)=>false;
    }
    enum TextAnchor {MiddleCenter}
    struct Rect {public Rect(float x,float y,float w,float h){}}
    struct Color {public Color(float a,float b,float c,float d=1){} public static Color white;}
    class GUIContent {public static GUIContent none;public GUIContent(string text){}}
    class GUIStyle {
        public GUIStyle(GUIStyle label){}
        public int fontSize;public TextAnchor alignment;
        public class Style {public Color textColor;}
        public Style normal=new Style();
        public (float x,float y) CalcSize(GUIContent content)=>(0,0);
    }
    static class Screen {public static int width=1280,height=720;}
    static class GUI {
        public class Skin {public GUIStyle label;}
        public static Skin skin=new Skin();
        public static string last;
        public static void Box(Rect box,GUIContent content){}
        public static void Label(Rect box,string text,GUIStyle style){last=text;}
    }
}
namespace TMPro {class TMP_Text {public string text;}}
namespace UnityEngine.UI {class LayoutElement {public float preferredHeight;}}
namespace BepInEx.Logging {
    class ManualLogSource {public void LogWarning(string text){} public void LogInfo(string text){}}
}
namespace Overwatch {
    class Entry<T> {public T Value;public Entry(T value){Value=value;}}
    class Config {
        public Entry<bool> Enabled=new Entry<bool>(true),VoiceCommandsEnabled=new Entry<bool>(true),MultiplayerClientRadio=new Entry<bool>(false),SidecarStatusDisplay=new Entry<bool>(true);
        public Entry<float> VoiceMaxCommandSeconds=new Entry<float>(8);
        public Entry<string> VoiceMicrophoneDevice=new Entry<string>(""),AwacsCallsign=new Entry<string>("Overwatch");
        public string EffectivePlayerCallsign=>"Falcon 1-1";
        public Entry<bool> VoicePushToTalkKey=new Entry<bool>(false),VoiceAirPushToTalkKey=new Entry<bool>(false);
    }
    static class RadioRuntime {internal static Snapshot RecognitionSnapshot=new Snapshot();}
}
namespace Overwatch.Game {
    class Snapshot {
        public bool InMission=true,HasSelectedTarget;
        public int LocalFactionInstanceId=3,MissionInstanceId=2,Mode;
        public float Time;
        public class Pilot {public bool Valid=true,Destroyed,Ejected;public int AircraftInstanceId=1;public uint Id;}
        public Pilot Player=new Pilot(),SelectedTarget=new Pilot();
    }
    class RadioSetting {public object Draft="";}
    static class DirectRadio {public static bool Held(Config cfg,Entry<bool> binding)=>binding.Value;}
    static class RadioNetPanel {public static RadioNet Selected;public static string TowerStation,TowerDisplay;}
    static class RadioSettingsMenu {public static bool IsOpen;}
    internal sealed partial class RadioSettingsPage {
        class Control {
            public Control gameObject=>this;
            public T AddComponent<T>() where T:new()=>new T();
            public T GetComponentInChildren<T>() where T:new()=>new T();
        }
        object _rows;Color Dim;
        object TutorialStack(string name,object parent)=>null;
        void Image(object card,Color color){}
        TMPro.TMP_Text TutorialText(object o,string t,int size,Color c)=>new TMPro.TMP_Text{text=t};
        Control Button(object o,string text,Action click){Click=click;return new Control();}
        void StopCapture(){StopMicCheck();}
        public Action Click;
        public string Result=>testResult.text;
        public void Setup()=>BuildMicCheck(new RadioSetting{Draft=Microphone.Headset});
        public void Tick()=>TickMicCheck();
        public void LoseFocus()=>OnApplicationFocus(false);
    }
}
namespace Overwatch.Comms {
    enum RadioNet {Command,Air,Tower}
    static class MultiplayerRadioPolicy {public static bool ClientAllowed(int mode,bool multiplayer)=>true;}
    static class MultiplayerRadio {public static bool PlayerVoiceEnabled,ClientSynchronized;}
    static class PlayerRadioIdentity {public static bool Waiting;}
    class FriendlyTacticalRegistry {
        public static FriendlyTacticalRegistry Current=new FriendlyTacticalRegistry();
        public string UnitCallsign(uint id)=>"";
    }
    enum RadioEventType {PlayerVoiceCommand}
    class RadioEvent {
        internal RadioEventType Type;internal string Text,SourceStation;internal RadioNet SourceRadioNet;
        internal int PlayerAircraftInstanceId,SourceMissionInstanceId,SourceFactionInstanceId;
        internal float SourceCapturedAt;internal uint SourceSelectedContact;
    }
    static class RadioEventBus {public static int calls;public static void Enqueue(RadioEvent fact){calls++;}}
}
namespace Overwatch.Audio {
    static class MpVoiceCapture {
        public static int starts,ends;
        public static void Begin(RadioNet net){starts++;}
        public static void Pump(AudioClip clip,int frames,bool finish=false){}
        public static void End(){ends++;}
    }
}
namespace Overwatch.Speech {
    class ClipData {public int SampleRate;public float[] Samples;}
    static class VorbisAudio {public static ClipData Read(byte[] data)=>throw new NotSupportedException();}
    static class MiniJson {public static string ExtractString(string a,string b)=>null;}
    static class RadioSpeechContext {public static string Targets(Snapshot world)=>"";}
    static class SpeechRecognitionVocabulary {
        public static string BuildWithPriority(string a,string b,Snapshot world,Func<uint,string> f,string c,string d)=>"";
    }
    class SidecarSupervisor {
        public RadioServiceState RecognitionState=RadioServiceState.Ready;
        public string words="Overwatch, Falcon one one, radio check";
        public int requests,rate;
        public string Transcribe(byte[] wav,string vocabulary){
            requests++;rate=WaveCodec.Decode(wav).SampleRate;
            return words??throw new Exception("simulated service outage");
        }
    }
    public static class VoiceInputTests {
        static void Check(bool pass,string name){
            if(!pass)throw new Exception(name);
            Console.WriteLine("PASS "+name);
        }
        static void Advance(float seconds){Time.unscaledTime+=seconds;}
        public static void Run(){
            var cfg=new Config();
            var worker=new SidecarSupervisor();
            var voice=new VoiceCommandController(cfg,null,worker);
            void Key(bool held){cfg.VoicePushToTalkKey.Value=held;voice.Tick();}
            void Speak(int ms=1000,float value=.1f){
                Microphone.position=Microphone.clip.frequency*ms/1000;
                Microphone.clip.amplitude=value;
                Advance(ms/1000f);voice.Tick();
            }
            void Release(){
                Key(false);
                if(!SpinWait.SpinUntil(()=>!RadioInputHealth.Busy,2000))throw new Exception("recognition timeout");
                Thread.Sleep(10);
            }
            string Hud(){GUI.last="";voice.DrawGui();return GUI.last;}
            void Result(string text){Check(Hud().Contains(text),"cockpit shows "+text);}

            var page=new RadioSettingsPage();
            page.Setup();Input.mouse=false;page.Click();
            Check(Microphone.opens==0,"a joystick UI Submit cannot start a local test");
            Input.mouse=true;page.Click();
            Check(Microphone.name==Microphone.Headset,"check uses the selected Unicode device");
            page.LoseFocus();
            Check(Microphone.clip.destroyed&&Microphone.ends==1,"focus loss closes local test");
            page.Click();Microphone.position=16000;Microphone.clip.amplitude=.1f;
            Advance(1);page.Tick();
            Check(page.Result.Contains("Audio detected"),"live local input meter");
            Advance(4);page.Tick();
            Check(!RadioInputHealth.Busy&&RadioInputHealth.LastDecoded.Ticks==0&&worker.requests==0&&MpVoiceCapture.starts==0&&Microphone.clip.destroyed&&page.Result.Contains("Audio detected"),"local test never transmits, transcribes or verifies speech");
            page.Click();Advance(5);page.Tick();
            Check(page.Result==RadioMicrophone.NoSamples,"no simulated frames after elapsed time");
            page.Click();Microphone.position=48000;Advance(5);page.Tick();
            Check(page.Result==RadioMicrophone.Quiet,"local test distinguishes silence");
            page.Click();page.Click();
            Check(Microphone.clip.destroyed,"manual stop releases microphone");

            cfg.VoiceCommandsEnabled.Value=false;Key(true);Result("Voice commands are off");
            cfg.VoiceCommandsEnabled.Value=true;Key(false);Key(true);
            Check(Microphone.name==null&&Microphone.clip.frequency==16000,"Windows default and 16 kHz preserved");
            Result("MIC STARTING");Advance(1);Release();Result(RadioMicrophone.NoSamples);
            Key(true);Check(Microphone.clip.frequency==48000,"stalled default gets a new rate on the next PTT");
            Speak(100);Release();Result(RadioMicrophone.Short);
            Key(true);Speak(1000,0);Result("MIC QUIET");Release();Result(RadioMicrophone.Quiet);
            Key(true);Speak();Microphone.clip.fail=true;Release();Result(RadioMicrophone.ReadFailed);
            Check(worker.requests==0,"missing, short, silent and unreadable recordings produce no command");
            cfg.VoiceMicrophoneDevice.Value="Disconnected";
            int attempts=Microphone.opens;
            Key(true);Release();Result(RadioMicrophone.Missing);
            Check(Microphone.opens==attempts,"a missing selection cannot open a different microphone");
            cfg.VoiceMicrophoneDevice.Value=Microphone.Headset;
            Microphone.accept=48000;Microphone.channels=2;
            Key(true);Speak();Result("AUDIO DETECTED");Release();
            Check(Microphone.opens==attempts+2&&Microphone.name==Microphone.Headset&&worker.rate==48000&&RadioEventBus.calls==1,"fallback on the same input delivers a 48 kHz stereo recording to recognition once");
            Check(RadioInputHealth.LastDecoded.Ticks>0&&RadioInputHealth.Error==null,"successful transcription verifies the input");
            Microphone.low=Microphone.high=Microphone.accept=44100;Microphone.channels=1;
            attempts=Microphone.opens;Key(true);Speak();Release();
            Check(Microphone.opens==attempts+1&&worker.rate==44100,"fixed 44.1 kHz device opens once");
            Microphone.low=Microphone.high=Microphone.accept=8000;
            Key(true);Speak();Release();
            Check(worker.rate==8000&&worker.requests==3,"narrowband mic keeps actual rate");
            Microphone.low=Microphone.high=0;Microphone.accept=-1;
            Key(true);Release();Result(RadioMicrophone.Failed);
            Microphone.accept=0;worker.RecognitionState=RadioServiceState.Loading;
            Key(true);Speak();Release();Result("Recognition LOADING");
            Check(worker.requests==3,"worker warming up does not receive audio");
            worker.RecognitionState=RadioServiceState.Ready;worker.words="[no speech]";
            Key(true);Speak();Release();Result("No words recognized");
            worker.words=null;Key(true);Speak();Release();Result("Recognition failed");
            cfg.VoiceAirPushToTalkKey.Value=true;Key(false);Speak();
            cfg.VoiceAirPushToTalkKey.Value=false;Release();Result("Air-to-Air");
            Check(worker.requests==5&&RadioEventBus.calls==3,"Air PTT, empty and failed transcripts produce no command");
            Key(true);Speak();Application.isFocused=false;voice.Tick();Application.isFocused=true;Key(true);
            Check(!voice.IsPushToTalkHeld&&Microphone.clip.destroyed,"lost focus cancels capture and requires release");
            Key(false);Key(true);Speak();RadioRuntime.RecognitionSnapshot.MissionInstanceId++;Release();
            Check(worker.requests==5&&Microphone.clip.destroyed,"mission change drops stale recording");
            Key(true);voice.Shutdown();
            Check(MpVoiceCapture.starts==MpVoiceCapture.ends&&Microphone.clip.destroyed,"shutdown balances capture lifetime");
        }
    }
}
