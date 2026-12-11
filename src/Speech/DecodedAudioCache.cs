using System;
using System.Collections.Generic;
namespace RadioChatter.Speech
{
    // Caller holds its existing lock. Bound decoded PCM by bytes as well as count:
    // adding more recorded lines must not turn a long session into unbounded RAM use.
    internal sealed class DecodedAudioCache
    {
        private sealed class Entry {internal ClipData Clip;internal long Bytes;internal LinkedListNode<string> Node;}
        private readonly Dictionary<string,Entry> _items=new Dictionary<string,Entry>();
        private readonly LinkedList<string> _lru=new LinkedList<string>();
        private readonly long _maxBytes;
        internal long Bytes{get;private set;}
        internal int Count=>_items.Count;
        internal DecodedAudioCache(long maxBytes=32L*1024*1024){_maxBytes=Math.Max(0,maxBytes);}
        private void Trim(int count)
        {while((_items.Count>Math.Max(0,count)||Bytes>_maxBytes)&&_lru.First!=null){string key=_lru.First.Value;var entry=_items[key];Bytes-=entry.Bytes;_items.Remove(key);_lru.RemoveFirst();}}
        internal bool TryGet(string key,int maxEntries,out ClipData clip)
        {Trim(maxEntries);clip=null;if(!_items.TryGetValue(key,out var e))return false;_lru.Remove(e.Node);_lru.AddLast(e.Node);clip=e.Clip;return true;}
        internal void Add(string key,ClipData clip,int maxEntries)
        {
            Trim(maxEntries);if(maxEntries<=0||clip?.Samples==null||clip.HoldingResponse)return;
            long bytes=(long)clip.Samples.Length*sizeof(float);
            if(bytes>_maxBytes||_items.ContainsKey(key))return;
            var node=_lru.AddLast(key);_items[key]=new Entry{Clip=clip,Bytes=bytes,Node=node};Bytes+=bytes;Trim(maxEntries);
        }
    }
}
