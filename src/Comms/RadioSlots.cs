using System;
using System.Collections.Generic;
namespace Overwatch.Comms
{
    internal static class RadioSlots
    {
        internal static Dictionary<string,string> Create(string[] pairs)
        {
            var fields=new Dictionary<string,string>(StringComparer.Ordinal);
            if(pairs==null)return fields;
            if((pairs.Length&1)!=0)throw new ArgumentException("Radio fields require key/value pairs.");
            int next=0;while(next<pairs.Length){string key=pairs[next++];fields[key]=pairs[next++]??"";}
            return fields;
        }
    }
}
