using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using BepInEx.Logging;

namespace RadioChatter.Speech {
 internal sealed class CloneVoiceSupervisor {
  readonly Config _config;readonly ManualLogSource _log;readonly object _gate=new object();
  Process _owned;int _busy;volatile bool _disposed;DateTime _next;
  internal volatile RadioServiceState State=RadioServiceState.Starting;
  internal string Detail="Waiting for approved voice service";
  internal CloneVoiceSupervisor(Config config,ManualLogSource log){_config=config;_log=log;}
  internal static RadioServiceState Health(string body,bool fullPool,out string detail){
   string status=MiniJson.ExtractString(body,"status");
   if(status=="loading"){detail="Loading approved voice model";return RadioServiceState.Loading;}
   if(status!="ok"){detail=MiniJson.ExtractString(body,"error")??"Unexpected voice-service health response";return RadioServiceState.Failed;}
   string version=MiniJson.ExtractString(body,"pool_version");
   var voices=Regex.Match(body??"","\"voices\"\\s*:\\s*\\[([^\\]]*)\\]").Groups[1].Value;
   string[] required=fullPool?new[]{"campo","cole","cujo","evac","gordon","matkovic","montes","mp-backup","mp-command-losing","mp-command-objectives","mp-tank","mp-under-fire","mp-under-fire-alt","overlord","us-announcer","weapons-controller"}:new[]{"overlord"};
   if(string.IsNullOrEmpty(version)){detail="Another voice service is running; approved shared pool not verified";return RadioServiceState.Failed;}
   foreach(string voice in required)if(!Regex.IsMatch(voices,"\""+Regex.Escape(voice)+"\"")){detail="Approved voice profile missing: "+voice;return RadioServiceState.Failed;}
   detail="Approved voice service ready";return RadioServiceState.Ready;
  }
  static string ReadHealth(Stream stream){using(var reader=new StreamReader(stream)){char[] chars=new char[32769];int count=0,n;while(count<chars.Length&&(n=reader.Read(chars,count,chars.Length-count))>0)count+=n;if(count>32768)throw new InvalidDataException("Oversized voice health response");return new string(chars,0,count);}}
  internal static bool Wanted(Config config)=>config!=null&&config.Enabled.Value&&!config.RecordedRepliesOnly.Value&&(config.VoicePoolEnabled.Value||config.OverlordVoiceEnabled.Value);
  internal void Tick(){
   if(_disposed||DateTime.UtcNow<_next||Interlocked.CompareExchange(ref _busy,1,0)!=0)return;
   _next=DateTime.UtcNow.AddSeconds(5);
   Task.Run(()=>{try{
    if(!Wanted(_config)){State=RadioServiceState.Disabled;Detail="Recorded speech only";StopOwned();return;}
    var url=new Uri(_config.OverlordServiceUrl.Value.TrimEnd('/')+"/health");
    bool responding=false;
    try{
     var request=(HttpWebRequest)WebRequest.Create(url);request.Proxy=null;request.Timeout=request.ReadWriteTimeout=1000;
     using(var response=request.GetResponse()){
      string health=ReadHealth(response.GetResponseStream());responding=true;
      State=Health(health,_config.VoicePoolEnabled.Value,out var detail);Detail=detail;
     }
    }catch(WebException error){using(error.Response){responding=error.Response!=null;if(responding){State=Health(ReadHealth(error.Response.GetResponseStream()),_config.VoicePoolEnabled.Value,out var detail);Detail=detail;}else{State=RadioServiceState.Offline;Detail="Voice service not responding";}}}
    if(responding||_disposed)return;
    lock(_gate){
     if(_disposed||!Wanted(_config))return;
     if(_owned!=null&&!_owned.HasExited){State=RadioServiceState.Loading;Detail="Loading approved voice model";return;}
     if(_owned!=null){_owned.Dispose();_owned=null;_next=DateTime.UtcNow.AddSeconds(20);State=RadioServiceState.Failed;Detail="Voice service exited; retry pending";return;}
     if(!_config.AutoStartSidecar.Value||!url.IsLoopback||url.Port!=5076)return;
     string folder=Path.Combine(ContentPaths.Root,"sidecar"),command=Path.Combine(folder,"run_clone.bat");
     if(!File.Exists(command)){State=RadioServiceState.Failed;Detail="Approved voice runtime missing; recordings remain available";return;}
     string system=Environment.GetFolderPath(Environment.SpecialFolder.System);
     var start=new ProcessStartInfo(Path.Combine(system,"cmd.exe"),"/d /s /c \"\""+command+"\"\""){
      UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=folder};
     start.EnvironmentVariables["PYTHONDONTWRITEBYTECODE"]="1";
     if(ContentPaths.RuntimeOverride!=null)start.EnvironmentVariables["OVERWATCH_LOCAL_RUNTIME_CONFIG"]=ContentPaths.RuntimeOverride;
     start.EnvironmentVariables["RADIOCHATTER_GAME_PID"]=Process.GetCurrentProcess().Id.ToString();
     _owned=Process.Start(start);State=RadioServiceState.Starting;Detail="Starting approved voice service";
     _log?.LogInfo("Starting approved local radio voice service; recorded audio remains available.");
    }
   }catch(Exception error){State=RadioServiceState.Failed;Detail="Voice startup: "+error.GetType().Name;_next=DateTime.UtcNow.AddSeconds(20);_log?.LogWarning(Detail);}finally{Interlocked.Exchange(ref _busy,0);}});
  }
  void StopOwned(){
   Process process;lock(_gate){process=_owned;_owned=null;}
   if(process==null)return;
   try{if(!process.HasExited){var start=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"taskkill.exe"),"/PID "+process.Id+" /T /F"){UseShellExecute=false,CreateNoWindow=true};using(var stop=Process.Start(start))stop?.WaitForExit(3000);}}
   catch(Exception error){_log?.LogWarning("Owned voice-service stop: "+error.GetType().Name);}
   finally{process.Dispose();}
  }
  internal void Shutdown(){_disposed=true;StopOwned();}
 }
}
