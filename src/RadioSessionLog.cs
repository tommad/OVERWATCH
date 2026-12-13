using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using BepInEx.Logging;
namespace RadioChatter {
 // Keep OVERWATCH evidence out of other mods' log floods. The game thread only
 // enqueues bounded text; a background timer writes and rotates the files.
 internal sealed class RadioSessionLog : ILogListener {
  readonly ConcurrentQueue<string> _pending=new ConcurrentQueue<string>();
  readonly object _gate=new object();readonly string _path;Timer _timer;StreamWriter _writer;
  int _count,_disposed;long _bytes;
  internal const long MaximumBytes=5*1024*1024;
  internal RadioSessionLog(string folder){
   Directory.CreateDirectory(folder);_path=Path.Combine(folder,"Radio-session.log");
   Rotate();_timer=new Timer(_=>Drain(),null,1000,1000);
  }
  void Rotate(){
   _writer?.Dispose();string previous=Path.Combine(Path.GetDirectoryName(_path),"Radio-session-previous.log");
   if(File.Exists(previous))File.Delete(previous);if(File.Exists(_path))File.Move(_path,previous);
   _writer=new StreamWriter(new FileStream(_path,FileMode.Create,FileAccess.Write,FileShare.ReadWrite),new System.Text.UTF8Encoding(false));_bytes=0;
   _writer.WriteLine("OVERWATCH session log | runtime "+Plugin.Version+" | UTC "+DateTime.UtcNow.ToString("o"));_writer.Flush();
  }
  public void LogEvent(object sender,LogEventArgs e){
   if(Volatile.Read(ref _disposed)!=0||e?.Source?.SourceName!="RadioChatter")return;
   if(Interlocked.Increment(ref _count)>2048){Interlocked.Decrement(ref _count);return;}
   string value=Convert.ToString(e.Data)??"";if(value.Length>4096)value=value.Substring(0,4096);
   _pending.Enqueue(DateTime.UtcNow.ToString("o")+" ["+e.Level+"] "+value);
  }
  void Drain(){lock(_gate){if(_writer==null)return;try{while(_pending.TryDequeue(out var line)){Interlocked.Decrement(ref _count);if(_bytes>MaximumBytes)Rotate();_writer.WriteLine(line);_bytes+=System.Text.Encoding.UTF8.GetByteCount(line)+2;}_writer?.Flush();}catch(IOException){}catch(UnauthorizedAccessException){}}}
  public void Dispose(){if(Interlocked.Exchange(ref _disposed,1)!=0)return;_timer?.Dispose();Drain();lock(_gate){_writer?.Dispose();_writer=null;}}
 }
}
