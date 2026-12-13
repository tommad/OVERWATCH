using System;
using System.Collections.Generic;
namespace RadioChatter.Comms {
 // Only native, ammunition-confirmed hostile nuclear missile releases may enter here.
 internal sealed class MassNuclearLaunch {
  sealed class Launch {internal long Id;internal uint Launcher;internal float Time;internal string Target;}
  readonly List<Launch> _launches=new List<Launch>();
  readonly HashSet<string> _reported=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  float _until;
  internal bool Active(float now)=>now<_until;
  internal bool Observe(RadioEvent e,string target,float now){
   if(!e.StrategicNuclearLaunch||!e.SubjectIsMissile||e.LaunchSerial<=0||e.AttackerId==0||float.IsNaN(now)||float.IsInfinity(now)||string.IsNullOrWhiteSpace(target)||float.IsNaN(e.LaunchTime)||float.IsInfinity(e.LaunchTime)||e.LaunchTime>now+.5f||now-e.LaunchTime>20)return false;
   _launches.RemoveAll(x=>now-x.Time>120);
   foreach(var x in _launches)if(x.Id==e.LaunchSerial)return false;
   if(_launches.Count>=256)_launches.RemoveAt(0);
   _launches.Add(new Launch{Id=e.LaunchSerial,Time=e.LaunchTime,Launcher=e.AttackerId,Target=target});return true;
  }
  internal bool Ready(float now){if(Active(now))return false;int count=0;uint first=0;bool multiple=false;foreach(var x in _launches)if(now-x.Time<=20){count++;if(first==0)first=x.Launcher;else if(first!=x.Launcher)multiple=true;}return count>=6&&multiple;}
  internal string Progress(float now){int count=0;var launchers=new HashSet<uint>();foreach(var x in _launches)if(now-x.Time<=20){count++;launchers.Add(x.Launcher);}return count+"/6 releases, "+launchers.Count+"/2 launchers in 20 seconds";}
  internal void Begin(float now){_until=now+120;_reported.Clear();}
  internal List<string> Targets(float now){var names=new List<string>();foreach(var x in _launches)if(now-x.Time<=60&&!_reported.Contains(x.Target)&&!names.Exists(n=>string.Equals(n,x.Target,StringComparison.OrdinalIgnoreCase)))names.Add(x.Target);return names;}
  internal void Reported(IEnumerable<string> names){foreach(string name in names)_reported.Add(name);}
  internal void Reset(){_launches.Clear();_reported.Clear();_until=0;}
 }
 // Receipts match the exact utterance; a queued/failed/cancelled alert is not a completed alert.
 internal static class NuclearBroadcastPlayback {
  static string _expected;static RadioEventType _type;static int _state;
  internal static int State=>_state;
  internal static bool IsNuclear(RadioEventType t)=>t==RadioEventType.NuclearMassLaunch||t==RadioEventType.NuclearImpactLocations;
  internal static void Expect(RadioEventType t,string text){_type=t;_expected=text;_state=0;}
  internal static void Started(RadioEventType t,string text){if(t==_type&&text==_expected)_state=1;}
  internal static void Finished(RadioEventType t,string text){if(t==_type&&text==_expected&&_state==1)_state=2;}
  internal static void Cancelled(RadioEventType t,string text){if(t==_type&&text==_expected)_state=3;}
  internal static void Reset(){_expected=null;_state=0;}
 }
}
