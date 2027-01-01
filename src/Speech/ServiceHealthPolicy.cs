using System;
using System.Threading;
namespace Overwatch.Speech {
 internal enum RadioServiceState { Starting, Loading, Warming, Ready, Offline, Failed, Disabled }
 internal sealed class RadioServiceReport {
  internal RadioServiceState State;internal string Detail,Device;
  internal RadioServiceReport(RadioServiceState state,string detail,string device=null){State=state;Detail=detail;Device=device;}
 }
 internal static class ServiceHealthPolicy {
  internal static RadioServiceReport Recognition(string body,bool enabled){
   if(!enabled)return new RadioServiceReport(RadioServiceState.Disabled,"Voice commands disabled");
   if(string.IsNullOrEmpty(body))return new RadioServiceReport(RadioServiceState.Failed,"Empty speech-service health response");
   string status=MiniJson.ExtractString(body,"status"),stt=MiniJson.ExtractString(body,"stt"),device=MiniJson.ExtractString(body,"stt_device");
   if(stt=="error")return new RadioServiceReport(RadioServiceState.Failed,MiniJson.ExtractString(body,"stt_error")??"Recognition failed; check speech.log",device);
   if(stt=="loading")return new RadioServiceReport(MiniJson.ExtractString(body,"stt_phase")=="warming"?RadioServiceState.Warming:RadioServiceState.Loading,"Recognition preparing",device);
   if(status=="ok"&&stt=="ok")return new RadioServiceReport(RadioServiceState.Ready,"Ready",device);
   if(status=="loading")return new RadioServiceReport(RadioServiceState.Loading,"Speech service preparing",device);
   if(stt=="disabled")return new RadioServiceReport(RadioServiceState.Failed,"Recognition disabled in speech service",device);
   return new RadioServiceReport(RadioServiceState.Failed,MiniJson.ExtractString(body,"error")??"Incompatible speech service; recognition health missing",device);
  }
  internal static string Label(RadioServiceState state){switch(state){case RadioServiceState.Ready:return "READY";case RadioServiceState.Starting:return "STARTING";case RadioServiceState.Loading:return "LOADING";case RadioServiceState.Warming:return "WARMING UP";case RadioServiceState.Disabled:return "DISABLED";case RadioServiceState.Failed:return "FAILED";default:return "NOT RESPONDING";}}
 }
 internal static class RadioInputHealth {
  internal static volatile bool Busy;internal static volatile string Error;
  static long _noticeUntil;
  static volatile string _notice;
  internal static string Recent=>DateTime.UtcNow.Ticks<Interlocked.Read(ref _noticeUntil)?_notice:null;
  internal static void ClearNotice(){_notice=null;Error=null;}
  internal static void Report(string message,bool error=true){
   Error=error?message:null;_notice=message;
   Interlocked.Exchange(ref _noticeUntil,DateTime.UtcNow.AddSeconds(6).Ticks);
  }
  static long _lastDecoded;internal static DateTime LastDecoded=>new DateTime(Interlocked.Read(ref _lastDecoded),DateTimeKind.Utc);
  internal static void Success(){Interlocked.Exchange(ref _lastDecoded,DateTime.UtcNow.Ticks);ClearNotice();}
  internal static void ResetInput(){Interlocked.Exchange(ref _lastDecoded,0);ClearNotice();}
 }
}
