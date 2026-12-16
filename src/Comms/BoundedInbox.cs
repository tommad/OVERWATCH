using System;
using System.Collections.Generic;

namespace Overwatch.Comms
{
    internal sealed class BoundedInbox<T>
    {
        readonly object gate=new object();
        readonly T[] storage;
        int start,count;
        internal long Dropped{get;private set;}
        internal BoundedInbox(int capacity){if(capacity<1)throw new ArgumentOutOfRangeException(nameof(capacity));storage=new T[capacity];}
        internal void Push(T item)
        {
            lock(gate)
            {
                if(count==storage.Length){storage[start]=default;start=(start+1)%storage.Length;count--;Dropped++;}
                storage[(start+count)%storage.Length]=item;count++;
            }
        }
        internal int Drain(List<T> destination,int maximum)
        {
            if(destination==null)throw new ArgumentNullException(nameof(destination));
            lock(gate)
            {
                int take=Math.Min(count,Math.Max(0,maximum));
                for(int index=0;index<take;++index)
                {
                    destination.Add(storage[start]);storage[start]=default;start=(start+1)%storage.Length;
                }
                count-=take;return take;
            }
        }
        internal void Clear(){lock(gate){Array.Clear(storage,0,storage.Length);start=count=0;}}
    }
}
