using System;
using System.Collections.Generic;
using RadioChatter.Game;
namespace RadioChatter.Comms {
 internal enum FriendlyVictimKind { Ground,Aircraft,Naval,Tower }
 internal sealed class FriendlyFireReaction {
  internal uint Victim,Source;internal string Caller,Player,Variant;internal FriendlyVictimKind Kind;
  internal int Rank,Token,HeardCount;internal bool Hit,Command,CommandAvailable;internal float Due;
 }
 // Only completed warnings establish a repeat/escalation. Native evidence, not
 // speech emotion, establishes whether a weapon actually hit its friendly target.
 internal sealed class FriendlyFireMemory {
  sealed class Entry {internal FriendlyFireReaction Call;internal float LastAttack,LastHeard=float.NegativeInfinity,HitAt=float.NegativeInfinity,QueuedAt,Damage,LastAttempt=float.NegativeInfinity;internal bool Pending,Queued,CommandUsed;internal int Heard;}
  sealed class Crew {internal int Token,Rank;internal uint Source;internal float At;}
  readonly Dictionary<string,Crew> _crews=new Dictionary<string,Crew>();
  readonly Dictionary<string,Entry> _entries=new Dictionary<string,Entry>();int _token;float _now;
  static string Key(string caller,uint source)=>caller+"\n"+source;
  internal void Reset(){_entries.Clear();_crews.Clear();_token++;_now=0;}
  internal bool Observe(uint victim,uint source,string caller,string player,FriendlyVictimKind kind,bool hit,float damage,float now,bool friendly=true,bool actualShot=true){
   if(victim==0||source==0||victim==source||string.IsNullOrWhiteSpace(caller)||PlayerCallsignRoster.SlotFor(player)==0||!friendly||!actualShot||!Finite(now)||now<0||!Finite(damage)||damage<0||hit&&damage<=0||!hit&&kind!=FriendlyVictimKind.Aircraft)return false;
   if(now<_now)Reset();_now=now;string key=Key(caller,source);
   if(!_entries.TryGetValue(key,out var e)||now-e.LastAttack>90){if(_entries.Count>=512){_entries.Clear();_crews.Clear();}_entries[key]=e=new Entry();}
   bool separateBurst=now-e.LastAttack>10;e.LastAttack=now;e.Damage=(separateBurst?0:e.Damage)+(hit?damage:0);if(hit)e.HitAt=now;
   int rank=hit&&(kind==FriendlyVictimKind.Aircraft||damage>=25||e.Damage>=50)?2:1;
   bool escalation=e.Call!=null&&rank>e.Call.Rank;
   if(!escalation&&(e.Pending||e.Queued&&now-e.QueuedAt<18||now-e.LastHeard<(rank==2?20:8)||now-e.LastAttempt<.5f))return false;
   // A near-pass after a real hit cannot downgrade the incident to a miss.
   if(!hit&&now-e.HitAt<30)return false;
   if(_crews.TryGetValue(caller,out var crew)&&crew.Source!=source&&now-crew.At<(crew.Rank==2?20:8)&&rank<=crew.Rank)return false;
   string variant=kind==FriendlyVictimKind.Aircraft?(hit?"hit":"miss"):rank==2?"critical":e.Heard>0?"repeat":"initial";
   e.Call=new FriendlyFireReaction{Victim=victim,Source=source,Caller=caller,Player=player,Kind=kind,Hit=hit,Rank=rank,Variant=variant,Token=++_token,Due=now+.18f,HeardCount=e.Heard,CommandAvailable=!e.CommandUsed};
   if(_crews.Count>=512)_crews.Clear();_crews[caller]=new Crew{Token=e.Call.Token,Rank=rank,Source=source,At=now};
   e.Pending=true;e.Queued=false;return true;
  }
  internal bool TryTake(float now,out FriendlyFireReaction call){
   call=null;Entry chosen=null;
   foreach(var e in _entries.Values)if(e.Pending&&Valid(e.Call)&&now>=e.Call.Due&&(call==null||e.Call.Rank>call.Rank||e.Call.Rank==call.Rank&&e.Call.Due<call.Due)){call=e.Call;chosen=e;}
   if(chosen==null)return false;chosen.Pending=false;chosen.Queued=true;chosen.QueuedAt=now;chosen.LastAttempt=now;return true;
  }
  internal bool Valid(FriendlyFireReaction call)=>call!=null&&_entries.TryGetValue(Key(call.Caller,call.Source),out var e)&&e.Call.Token==call.Token&&_crews.TryGetValue(call.Caller,out var crew)&&crew.Token==call.Token;
  internal void Finished(FriendlyFireReaction call,float now){if(!Valid(call))return;var e=_entries[Key(call.Caller,call.Source)];e.Queued=false;e.LastHeard=now;e.Heard++;e.CommandUsed|=call.Command;_crews[call.Caller].At=now;}
  internal void Rejected(FriendlyFireReaction call){if(Valid(call))_entries[Key(call.Caller,call.Source)].Queued=false;}
  internal bool SuppressPilotDamage(uint victim,int rank,float now){
   if(rank>=4)return false;
   foreach(var e in _entries.Values)if(e.Call!=null&&e.Call.Victim==victim&&now>=e.HitAt&&now-e.HitAt<=2)return true;
   return false;
  }
  static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
  internal static bool NearPass(GPos a,GPos b,GPos aircraft,float radius){
   if(!Finite(a.x)||!Finite(a.y)||!Finite(a.z)||!Finite(b.x)||!Finite(b.y)||!Finite(b.z)||!Finite(aircraft.x)||!Finite(aircraft.y)||!Finite(aircraft.z)||!Finite(radius)||radius<=0)return false;
   double x=b.x-a.x,y=b.y-a.y,z=b.z-a.z,length=x*x+y*y+z*z;if(length<.0001)return false;
   double t=((aircraft.x-a.x)*x+(aircraft.y-a.y)*y+(aircraft.z-a.z)*z)/length;t=Math.Max(0,Math.Min(1,t));
   double dx=a.x+x*t-aircraft.x,dy=a.y+y*t-aircraft.y,dz=a.z+z*t-aircraft.z;return dx*dx+dy*dy+dz*dz<=radius*radius;
  }
 }
 internal static class FriendlyFireTypes {
  internal static bool Speech(RadioEventType type)=>type>=RadioEventType.FriendlyFireGround&&type<=RadioEventType.FriendlyFireCommand;
  internal static RadioEventType Victim(FriendlyVictimKind kind)=>kind==FriendlyVictimKind.Aircraft?RadioEventType.FriendlyFireAir:kind==FriendlyVictimKind.Naval?RadioEventType.FriendlyFireNaval:kind==FriendlyVictimKind.Tower?RadioEventType.FriendlyFireTower:RadioEventType.FriendlyFireGround;
 }
}
