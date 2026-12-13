using System;
using System.Diagnostics;
using System.IO;
using BepInEx.Logging;
using RadioChatter.Speech;
using UnityEngine;
namespace RadioChatter {
 // Setup owns only its downloader process. Radio services start after verified data.
 internal sealed class ContentSetup:IDisposable {
  readonly Config _cfg;readonly ManualLogSource _log;readonly string _setup,_descriptor;
  Process _worker;string _status,_cancel,_path,_message="Checking radio files",_state="checking",_bank,_phase;float _next,_percent;long _download,_disk,_completed,_total;
  internal bool Ready{get;private set;}
  internal string VerifiedNvidiaPath{get;private set;}
  internal bool BundledCore{get;private set;}
  internal bool IsManaged=>File.Exists(_descriptor);
  ContentSetupView _view;float _nextView;
  internal string State=>_state;internal string Message=>_message;internal string DataDirectory=>_path;internal string Phase=>_phase;
  internal long DownloadBytes=>_download;internal long DiskBytes=>_disk;internal long Completed=>_completed;internal long Total=>_total;internal float Percent=>_percent;
  internal void Begin(string folder){try{_path=folder;Start(true);}catch(Exception e){Fail(e);}}
  internal void Pause(){try{File.WriteAllText(_cancel,"cancel");_message="Pausing; downloaded files will be kept";}catch(Exception e){Fail(e);}}
  internal ContentSetup(Config cfg,ManualLogSource log) {
   _cfg=cfg;_log=log;_path=cfg.ContentDirectory.Value;
   _setup=Path.Combine(ContentPaths.PluginRoot,"Setup");_descriptor=Path.Combine(_setup,"release.json");
   if(!File.Exists(_descriptor)) {
    // Legacy/manual banks remain usable while migration is staged separately.
    if(File.Exists(ContentPaths.At("RecordedRadio/catalog.jsonl"))&&File.Exists(ContentPaths.At("CasComponents/catalog.jsonl"))){Ready=true;return;}
    _state="error";_message="This package is missing its radio setup descriptor.";return;
   }
   try{string row=File.ReadAllText(_descriptor);_bank=MiniJson.ExtractString(row,"bank_id");BundledCore=MiniJson.ExtractString(row,"delivery")=="catalog";long.TryParse(Number(row,"download_bytes"),out _download);long.TryParse(Number(row,"required_free_bytes"),out _disk);Start(false);}catch(Exception e){Fail(e);}
  }
  static string Q(string value){if(value.IndexOf('"')>=0)throw new IOException("A setup path contains an unsupported quote");return "\""+value+"\"";}
  internal static string Number(string row,string key)=>System.Text.RegularExpressions.Regex.Match(row,"\""+key+"\"\\s*:\\s*([0-9]+(?:\\.[0-9]+)?)").Groups[1].Value;
  void Start(bool download) {
   if(_worker!=null&&!_worker.HasExited)return;
   _worker?.Dispose();_worker=null;
   string root=Path.GetFullPath(_path);if(Path.GetPathRoot(root)==root)throw new IOException("Choose a dedicated OVERWATCH data folder");
   _cfg.ContentDirectory.Value=root;_cfg.Save();_path=root;
   _worker=StartWorker(_descriptor,root,download,out _status,out _cancel);
   _state=download?"working":"checking";_message=download?"Starting radio download":"Checking radio files";_percent=0;
   _log?.LogInfo("OVERWATCH setup: "+_state+"; data folder "+root);
  }
  internal static Process StartWorker(string descriptor,string root,bool download,out string status,out string cancel) {
   string setup=Path.GetDirectoryName(descriptor);
   string control=Path.Combine(BepInEx.Paths.ConfigPath,"OVERWATCH","Setup");Directory.CreateDirectory(control);
   string id=Guid.NewGuid().ToString("N");status=Path.Combine(control,id+".json");cancel=Path.Combine(control,id+".cancel");
   string python=Path.Combine(setup,"runtime","pythonw.exe");if(!File.Exists(python))throw new FileNotFoundException("The portable setup runtime is missing",python);
   string arguments=Q(Path.Combine(setup,"setup.py"))+" --descriptor "+Q(descriptor)+" --root "+Q(root)+" --status "+Q(status)+" --cancel "+Q(cancel)+" --parent "+Process.GetCurrentProcess().Id+(download?" --install":"");
#if OVERWATCH_LAB_SETUP
   if(Environment.GetEnvironmentVariable("OVERWATCH155_LOOPBACK_TEST")=="1")arguments+=" --loopback-test";
#endif
   var start=new ProcessStartInfo(python,arguments){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=setup};
   start.EnvironmentVariables.Remove("PYTHONPATH");start.EnvironmentVariables.Remove("PYTHONHOME");start.EnvironmentVariables["PYTHONNOUSERSITE"]="1";start.EnvironmentVariables["PYTHONDONTWRITEBYTECODE"]="1";
   return Process.Start(start);
  }
  void Fail(Exception e){_state="error";_message=e.Message;_log?.LogWarning("OVERWATCH setup: "+e.GetType().Name+": "+e.Message);}
  internal static string ReadStatus(string path){try{using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))using(var reader=new StreamReader(stream))return reader.ReadToEnd();}catch(IOException){return null;}}
  internal void Tick() {
   if(Ready||Time.unscaledTime<_next)return;_next=Time.unscaledTime+.25f;
   try {
    if(_view==null&&Time.unscaledTime>=_nextView){_nextView=Time.unscaledTime+30;_view=ContentSetupView.Create(this);}
    if(_status!=null&&File.Exists(_status)) {
     string row=ReadStatus(_status);if(row==null)return;_state=MiniJson.ExtractString(row,"state")??_state;_message=MiniJson.ExtractString(row,"message")??_message;
     float.TryParse(Number(row,"percent"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out _percent);
     _phase=MiniJson.ExtractString(row,"phase");long.TryParse(Number(row,"completed"),out _completed);long.TryParse(Number(row,"total"),out _total);
     if(_state=="ready") {
      string returned=MiniJson.ExtractString(row,"bank_path");
      string expected=Path.GetFullPath(Path.Combine(BundledCore?ContentPaths.PluginRoot:_path,_bank??""));
      if(!string.Equals(returned,expected,StringComparison.OrdinalIgnoreCase))throw new IOException("Setup returned another bank path");
      VerifiedNvidiaPath=MiniJson.ExtractString(row,"nvidia_path");
      ContentPaths.Root=expected;
      string saved=Path.Combine(_path,"local-runtime.json"),legacy=Path.Combine(ContentPaths.PluginRoot,"sidecar","local-runtime.json");
      if(!File.Exists(saved)&&File.Exists(legacy))File.Copy(legacy,saved,false);
      if(File.Exists(saved))ContentPaths.RuntimeOverride=saved;
      Ready=true;if(_view!=null){_view.gameObject.SetActive(false);UnityEngine.Object.Destroy(_view.gameObject);_view=null;}_log?.LogInfo("OVERWATCH verified data ready: "+expected);return;
     }
    }
    if(_worker!=null&&_worker.HasExited&&(_state=="working"||_state=="checking")){_state="error";_message="Radio setup stopped before reporting a result (exit "+_worker.ExitCode+"). Retry to continue.";}
   }catch(Exception e){Fail(e);}
  }
  static string Size(long bytes)=>((double)bytes/1000000000).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+" GB";
  internal void Draw() {
   if(_view!=null)return;
   float w=Math.Min(700,Screen.width-32),h=Math.Min(440,Screen.height-32);var r=new Rect((Screen.width-w)/2,Math.Max(16,(Screen.height-h)/2),w,h);
   GUI.Box(r,"");GUILayout.BeginArea(new Rect(r.x+20,r.y+16,w-40,h-32));
   var body=new GUIStyle(GUI.skin.label){wordWrap=true};var heading=new GUIStyle(body){fontSize=20};
   GUILayout.Label("OVERWATCH — RADIO SETUP",heading);GUILayout.Space(10);
   if(BundledCore){
    GUILayout.Label("The catalog package includes the radio files and CPU speech model.",body);
    GUILayout.Space(10);GUILayout.Label(_message??"",body);
    if(_state=="error"&&GUILayout.Button("Verify again")){try{Start(false);}catch(Exception e){Fail(e);}}
    GUILayout.EndArea();return;
   }
   GUILayout.Label("Prepare radio files once before playing. Future updates reuse these files.",body);
   GUILayout.Label("Download: "+Size(_download)+"    Free space for a clean setup: "+Size(_disk),body);
   GUILayout.Label("Files stay here across normal NOMM updates. Removing the mod keeps them; delete this folder separately to reclaim the space.",body);
   GUI.enabled=_state!="working"&&_state!="checking";_path=GUILayout.TextField(_path??"",2048);GUI.enabled=true;
   GUILayout.Space(12);GUILayout.Label(_message??"",body);
   if(_state=="working") {GUI.enabled=false;GUILayout.HorizontalSlider(_percent,0,100);GUI.enabled=true;GUILayout.Label(_percent.ToString("0")+"%"+(_phase=="download"?"   "+Size(_completed)+" / "+Size(_total):_phase=="extract"?"   "+_completed+" / "+_total+" files":""),body);if(GUILayout.Button("Pause download")){try{File.WriteAllText(_cancel,"cancel");_message="Pausing; downloaded files will be kept";}catch(Exception e){Fail(e);}}}
   else if(_state!="checking") {if(GUILayout.Button(_state=="needed"?"Download radio files":_state=="paused"?"Resume setup":"Retry setup")){try{Start(true);}catch(Exception e){Fail(e);}}}
   GUILayout.Space(8);GUILayout.Label("Radio services start after verification. You can close the game and resume setup later.",body);GUILayout.EndArea();
  }
  public void Dispose(){try{if(_worker!=null&&!_worker.HasExited){if(_cancel!=null)File.WriteAllText(_cancel,"cancel");if(!_worker.WaitForExit(1200)){_worker.Kill();_worker.WaitForExit(1000);}}if(_view!=null)UnityEngine.Object.Destroy(_view.gameObject);}catch{}finally{_worker?.Dispose();_worker=null;}}
 }
}
