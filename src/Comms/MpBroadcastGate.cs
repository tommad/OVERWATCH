using System;
using System.Collections.Generic;
namespace RadioChatter.Comms {
 // Retries of the same public announcement share audible completion. A queued
 // or filtered announcement never counts as heard. Entry objects survive expiry
 // so finishing an old clip cannot complete a newer announcement with the same text.
 internal sealed class MpBroadcastGate {
  internal sealed class Entry {
   internal readonly float At;internal bool Completed;readonly List<Action> _waiters=new List<Action>();
   internal Entry(float at){At=at;}
   internal void WhenCompleted(Action action){if(action==null)return;if(Completed)action();else if(_waiters.Count<128)_waiters.Add(action);}
   internal void Complete(){if(Completed)return;Completed=true;var callbacks=_waiters.ToArray();_waiters.Clear();foreach(var callback in callbacks)callback();}
  }
  readonly Dictionary<string,Entry> _items=new Dictionary<string,Entry>();
  readonly Queue<KeyValuePair<string,Entry>> _order=new Queue<KeyValuePair<string,Entry>>();
  internal int Count=>_items.Count;
  internal static string Key(RadioRole role,RadioEventType type,uint subject,string text)=>((int)role)+"/"+((int)type)+"/"+subject+"/"+text;
  internal static float Window(RadioEventType type,string text)=>type==RadioEventType.NavalCoordination&&(text??"").IndexOf("confirmed lost",StringComparison.OrdinalIgnoreCase)>=0?120:type==RadioEventType.NavalCoordination||type==RadioEventType.NavalIntercom?30:3;
  internal bool Begin(string key,float now,float window,out Entry entry){
   if(_items.TryGetValue(key,out entry)&&now>=entry.At&&now-entry.At<window)return false;
   entry=new Entry(now);_items[key]=entry;_order.Enqueue(new KeyValuePair<string,Entry>(key,entry));
   while(_order.Count>512){var old=_order.Dequeue();if(_items.TryGetValue(old.Key,out var current)&&ReferenceEquals(current,old.Value))_items.Remove(old.Key);}
   return true;
  }
  internal void Clear(){_items.Clear();_order.Clear();}
 }
 internal static class NavalSpeechPolicy {
  internal static bool RequestOffer(string key,RadioEventType type)=>type==RadioEventType.NavalRequest&&key!=null&&key.StartsWith("help_",StringComparison.Ordinal)||type==RadioEventType.NavalCoordination&&key=="ow_coordinate";
 }
}
