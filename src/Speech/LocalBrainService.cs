using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
namespace RadioChatter.Speech {
 public enum InterpreterHardwareMode {Auto,CPU,Nvidia}
 internal static class InterpreterHardwarePolicy {
  internal static bool Cpu(InterpreterHardwareMode mode,string vendor,int memoryMb)=>!Enum.IsDefined(typeof(InterpreterHardwareMode),mode)||mode==InterpreterHardwareMode.CPU||mode==InterpreterHardwareMode.Auto&&((vendor??"").IndexOf("NVIDIA",StringComparison.OrdinalIgnoreCase)<0||memoryMb<10000);
 }
 internal static class LocalBrainService {
  internal static volatile RadioServiceState State=RadioServiceState.Starting;
  internal static string Detail="Waiting for local interpreter";
  static volatile bool _requestsAllowed=true;
  // Only a confirmed external-profile mismatch blocks inference. Offline/loading
  // states still permit normal bounded requests and recorded clarification.
  internal static bool RequestsAllowed=>_requestsAllowed;
  static readonly object Gate=new object();
  static Process _owned;static BrainProcessJob _ownership;static int _busy;static volatile bool _stopped;static DateTime _next;static string _ownedModel;
  static bool Wanted(Config cfg)=>cfg!=null&&cfg.Enabled.Value&&cfg.LocalLlmEnabled.Value;
  static string SelectedModel(Config cfg,string vendor,int memory)=>InterpreterHardwarePolicy.Cpu(cfg.InterpreterHardware.Value,vendor,memory)?"Qwen3-0.6B-Q8_0.gguf":"Qwen3-4B-Instruct-2507-Q4_K_M.gguf";
  internal static void Tick(Config cfg,string graphicsVendor=null,int graphicsMemoryMb=0){
   TickAtEndpoint(cfg,graphicsVendor,graphicsMemoryMb,"http://127.0.0.1:5080");
  }
  internal static void TickAtEndpoint(Config cfg,string graphicsVendor,int graphicsMemoryMb,string endpoint){
   if(cfg==null||_stopped)return;
   if(DateTime.UtcNow<_next)return;
   _next=DateTime.UtcNow.AddSeconds(5);
   if(Interlocked.CompareExchange(ref _busy,1,0)!=0)return;
   Task.Run(()=>{try{
    if(!Wanted(cfg)){StopOwned();_requestsAllowed=true;State=RadioServiceState.Disabled;Detail="Disabled in settings";return;}
    string modelName=SelectedModel(cfg,graphicsVendor,graphicsMemoryMb);
    bool changed;lock(Gate){changed=_owned!=null&&_ownedModel!=modelName;}
    if(changed)StopOwned();
    bool reachable=false;RadioServiceState healthState=RadioServiceState.Offline;string healthDetail="Not responding";
    try{string body=Get(endpoint,"/health");reachable=true;healthState=ServiceHealthPolicy.Interpreter(body);healthDetail=healthState==RadioServiceState.Ready?"Ready":"Unexpected health response";}
    catch(WebException e){using(e.Response){reachable=e.Response!=null;bool loading=reachable&&((HttpWebResponse)e.Response).StatusCode==HttpStatusCode.ServiceUnavailable;healthState=loading?RadioServiceState.Loading:reachable?RadioServiceState.Failed:RadioServiceState.Offline;healthDetail=loading?"Loading local model":reachable?"Interpreter health check failed":"Not responding";}}
    if(_stopped)return;
    if(!Wanted(cfg)){StopOwned();_requestsAllowed=true;State=RadioServiceState.Disabled;Detail="Disabled in settings";return;}
    if(modelName!=SelectedModel(cfg,graphicsVendor,graphicsMemoryMb)){_next=DateTime.MinValue;State=RadioServiceState.Starting;Detail="Applying interpreter profile";return;}
    if(reachable){
     bool owned;lock(Gate){owned=_owned!=null&&!_owned.HasExited&&_ownedModel==modelName;}
     if(owned){_requestsAllowed=true;State=healthState;Detail=healthDetail;return;}
     if(healthState!=RadioServiceState.Ready){_requestsAllowed=true;State=healthState;Detail="External interpreter: "+healthDetail;return;}
     string path=null;try{path=MiniJson.ExtractString(Get(endpoint,"/props"),"model_path");}catch{}
     if(_stopped)return;
     if(!Wanted(cfg)){StopOwned();_requestsAllowed=true;State=RadioServiceState.Disabled;Detail="Disabled in settings";return;}
     string current=SelectedModel(cfg,graphicsVendor,graphicsMemoryMb);
     if(!string.IsNullOrEmpty(path)&&string.Equals(Path.GetFileName(path),current,StringComparison.OrdinalIgnoreCase)){_requestsAllowed=true;State=RadioServiceState.Ready;Detail="External interpreter ready; requested model matches";}
     else {_requestsAllowed=false;State=RadioServiceState.Failed;Detail=string.IsNullOrEmpty(path)?"External interpreter model unverified; requests held":"External interpreter uses another model; requests held";}
     return;
    }
    lock(Gate){
     if(_stopped)return;
     _requestsAllowed=true;
     if(!Wanted(cfg)){StopOwnedLocked();State=RadioServiceState.Disabled;Detail="Disabled in settings";return;}
     if(modelName!=SelectedModel(cfg,graphicsVendor,graphicsMemoryMb)){_next=DateTime.MinValue;return;}
     if(_owned!=null&&!_owned.HasExited){State=RadioServiceState.Loading;Detail="Loading local model";return;}
     if(_owned!=null){int exit=_owned.ExitCode;StopOwnedLocked();State=RadioServiceState.Failed;Detail="Interpreter exited ("+exit+"); retrying";_next=DateTime.UtcNow.AddSeconds(20);return;}
     string root=Path.Combine(ContentPaths.Root,"Brain");
     string server=Path.Combine(root,"runtime","llama-server.exe"),model=Path.Combine(root,modelName);
     if(!File.Exists(server)||!File.Exists(model)){State=RadioServiceState.Failed;Detail="Interpreter files missing";Plugin.Log?.LogWarning("Local command interpreter runtime missing; recorded clarification remains available.");return;}
     bool cpu=InterpreterHardwarePolicy.Cpu(cfg.InterpreterHardware.Value,graphicsVendor,graphicsMemoryMb);
     var start=new ProcessStartInfo(server,"-m \""+model+"\" --host 127.0.0.1 --port 5080 -c 4096 -np 1 -ngl "+(cpu?"0":"99")+" -t 2 --batch-size 256 --ubatch-size 128 --no-ui --chat-template-kwargs \"{\\\"enable_thinking\\\":false}\""){
      UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=Path.GetDirectoryName(server)};
     var process=Process.Start(start);
     if(!BrainProcessJob.TryAttach(process,out var ownership,out var error)){Stop(process);State=RadioServiceState.Failed;Detail="Interpreter ownership failed; startup held";Plugin.Log?.LogWarning(Detail+": "+error);_next=DateTime.UtcNow.AddSeconds(20);return;}
     _owned=process;_ownership=ownership;_ownedModel=modelName;State=RadioServiceState.Starting;Detail=cpu?"Starting compact CPU interpreter":"Starting GPU interpreter";
     if(_stopped||!Wanted(cfg)){StopOwnedLocked();State=RadioServiceState.Disabled;Detail="Disabled in settings";return;}
     Plugin.Log?.LogInfo("Started owned local command interpreter; Windows closes its process tree with the game.");
    }
   }catch(Exception ex){State=RadioServiceState.Failed;Detail="Startup failed: "+ex.GetType().Name;Plugin.Log?.LogWarning("Local command interpreter startup: "+ex.GetType().Name);}finally{Interlocked.Exchange(ref _busy,0);}});
  }
  static string Get(string endpoint,string route){var q=(HttpWebRequest)WebRequest.Create(endpoint.TrimEnd('/')+route);q.Proxy=null;q.Timeout=q.ReadWriteTimeout=1000;using(var response=q.GetResponse())using(var reader=new StreamReader(response.GetResponseStream())){var chars=new char[32769];int read=0,count;while(read<chars.Length&&(count=reader.Read(chars,read,chars.Length-read))>0)read+=count;if(read>32768)throw new InvalidDataException("Oversized interpreter health response");return new string(chars,0,read);}}
  static void Stop(Process p){try{if(p!=null&&!p.HasExited){p.Kill();p.WaitForExit(500);}}catch{}try{p?.Dispose();}catch{}}
  static void StopOwnedLocked(){var p=_owned;var job=_ownership;_owned=null;_ownership=null;_ownedModel=null;job?.Dispose();Stop(p);}
  static void StopOwned(){lock(Gate)StopOwnedLocked();}
  internal static void Shutdown(){lock(Gate){_stopped=true;_requestsAllowed=true;StopOwnedLocked();}}
 }
}
