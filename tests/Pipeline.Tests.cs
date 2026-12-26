using System;
using System.Collections.Generic;
namespace BepInEx.Logging { public class ManualLogSource { public void LogWarning(object x){} } }
namespace Overwatch.Comms {
 internal enum RadioRole { Awacs,Game,Player }
 internal enum RadioEventType { VoiceCommandResponse,GroundSupportCompleted,Other }
 internal class GroundSpeechReceipt { internal bool Observer;internal bool Valid=true;internal object Memory;internal Action OnFinished;internal Func<bool> CompletionValid;internal GroundSpeechReceipt Copy()=>(GroundSpeechReceipt)MemberwiseClone(); }
 internal static class GroundSpeechPlayback { internal static bool IsValid(GroundSpeechReceipt r)=>r==null||r.Valid; }
 internal static class RadioRoles { internal static bool IsPlayerRole(RadioRole r)=>r==RadioRole.Player; }
}
namespace Overwatch.Speech {
 internal class ClipData { public bool HoldingResponse,NativeRadioColor,EasterMusic;public string SpokenText;public int SampleRate,LawnmowerMusicOffsetMs;public float GroundCombatLevel;public float[] Samples=new float[8]; }
 internal class RecordedAudioProvider {
  internal bool Busy;
  internal readonly List<Action<ClipData>> Success=new List<Action<ClipData>>();
  internal readonly List<Action<string>> Fail=new List<Action<string>>();
  internal bool TryGetCached(string voice,string text,out ClipData clip){clip=null;return false;}
  internal bool IsPrepared(string voice,string text)=>false;
  internal bool Request(string voice,string text,Action<ClipData> success,Action<string> failure,bool holding){if(Busy)return false;Success.Add(success);Fail.Add(failure);return true;}
 }
}
namespace Overwatch.Audio {
 using Overwatch.Comms;using Overwatch.Speech;
 internal static class RadioSpeechPriority { internal static int Resolve(RadioEventType t,int priority)=>priority<0?1:priority; }
 internal static class RadioHoldingPolicy {internal static bool Allows(RadioEventType t)=>true;}
 public static class PipelineTests {
  static int checks;
  static void Check(bool condition,string name){if(!condition)throw new Exception(name);checks++;System.Console.WriteLine("PASS "+name);}
  static RecordedSpeechPipeline Pipeline(RecordedAudioProvider client){var result=new RecordedSpeechPipeline();result.Initialize(client,null);return result;}
  static void Submit(RecordedSpeechPipeline p,string text,GroundSpeechReceipt receipt=null,float expires=20,int priority=10){p.Submit(RadioRole.Awacs,RadioEventType.VoiceCommandResponse,"voice",text,5,expires,10,receipt,priority);}
  public static string Run(){
   var client=new RecordedAudioProvider();var p=Pipeline(client);
   p.PurgeType(RadioEventType.VoiceCommandResponse,10);Submit(p,"fresh");client.Success[0](new ClipData());p.Tick(10);
   Check(p.TryTakeReady(10,c=>true,out var ready)&&ready.Text=="fresh","Same-clock purge keeps the new reply");
   Submit(p,"cancelled");p.PurgeType(RadioEventType.VoiceCommandResponse,10);client.Success[1](new ClipData());p.Tick(10);
   Check(!p.TryTakeReady(10,c=>true,out _),"Late cancelled worker cannot revive a reply");
   var receipt=new GroundSpeechReceipt();Submit(p,"dead crew",receipt);receipt.Valid=false;client.Fail[2]("failure");p.Tick(10);
   Check(p.ReadyCount==0,"Invalid crew receipt remains silent");
   Submit(p,"expired",expires:11);client.Fail[3]("failure");p.Tick(12);
   Check(p.ReadyCount==0,"Expired failure never becomes a current subtitle");
   Submit(p,"live failure");client.Fail[4]("failure");p.Tick(12);
   Check(p.ReadyCount==0,"A live failure cannot produce a caption or playable clip");
   var completion=new GroundSpeechReceipt {Memory=new object(),OnFinished=()=>{}};Submit(p,"report",completion);
   client.Success[5](new ClipData {HoldingResponse=true,SpokenText="stand by"});p.Tick(12);
   Check(p.TryTakeReady(12,c=>true,out ready)&&ready.CaptionText=="stand by","Holding audio is captioned with what it says");
   Check(ready.GroundReceipt.Memory==null&&ready.GroundReceipt.OnFinished==null&&!ready.GroundReceipt.CompletionValid(),"Holding audio cannot commit the original crew report");
   p.PurgeAll();int before=client.Success.Count;
   for(int i=0;i<4;i++)Submit(p,"worker"+i);
   p.PurgeAll();for(int i=0;i<20;i++)Submit(p,"replacement"+i);
   Check(client.Success.Count-before==4,"Purge retains physical worker concurrency slots");
   foreach(var callback in client.Success.GetRange(before,4))callback(new ClipData());p.Tick(12);
   Check(client.Success.Count-before==8,"Cancelled workers release their slots only after completion");
   var broken=new RecordedAudioProvider();var q=Pipeline(broken);
   Submit(q,"Aircraft overhead, Sentinel 58. Enemy A-19 Brawler is hammering us! We need that threat off us!");
   broken.Fail[0]("no recording");q.Tick(10);
   Submit(q,"null");broken.Success[1](null);q.Tick(10);
   Submit(q,"empty");broken.Success[2](new ClipData{Samples=Array.Empty<float>()});q.Tick(10);
   Check(q.ReadyCount==0,"Missing, null and empty clips cannot start a caption");
   Submit(q,"recovered");broken.Success[3](new ClipData{SpokenText="Voice restored"});q.Tick(10);
   Check(q.TryTakeReady(10,c=>true,out ready)&&ready.CaptionText=="Voice restored","Next valid audio has its own caption");
   var fx=new RecordedAudioProvider();q=new RecordedSpeechPipeline();q.Initialize(fx,null,(role,type)=>clip=>throw new InvalidOperationException());
   Submit(q,"broken filter");fx.Success[0](new ClipData());q.Tick(10);
   Check(q.ReadyCount==0,"Failed radio effect leaves no caption");
   return checks+" pipeline regression checks passed";
  }
 }
}
