using System;using System.Collections.Generic;using System.Text.RegularExpressions;
namespace RadioChatter.Game {
 internal sealed class AircraftCallsignCycle {
  internal const int NormalFlights=11;
  readonly Dictionary<string,int> _next=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
  readonly HashSet<string> _nativeUsed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  internal string Choose(string pool,string native,Func<string,bool> taken){
   var stems=(pool??"Nomad").Split('/');for(int i=0;i<stems.Length;i++){stems[i]=stems[i].Trim();if(stems[i].Length==0)stems[i]="Nomad";}
   string key=string.Join("/",stems);int capacity=NormalFlights*stems.Length;
   if(!_next.TryGetValue(key,out int start))start=0;
   // A compatible native name may introduce a flight once. A replacement airframe
   // with the same native name advances through the recorded pool instead.
   if(!string.IsNullOrWhiteSpace(native)&&!_nativeUsed.Contains(native)&&!taken(native)){
    var m=Regex.Match(native,@"^(.+?)\s+(\d+)-1$");
    if(m.Success&&int.TryParse(m.Groups[2].Value,out int n)&&n>=1&&n<=NormalFlights){
     for(int i=0;i<stems.Length;i++)if(string.Equals(stems[i],m.Groups[1].Value,StringComparison.OrdinalIgnoreCase)){
      _nativeUsed.Add(native);_next[key]=((n-1)*stems.Length+i+1)%capacity;return native;
     }
    }
   }
   for(int offset=0;offset<capacity;offset++){
    int index=(start+offset)%capacity;string name=stems[index%stems.Length]+" "+(index/stems.Length+1)+"-1";
    if(taken(name))continue;_next[key]=(index+1)%capacity;_nativeUsed.Add(name);return name;
   }
   // Higher numbers are a capacity overflow, not the normal rotation. As soon as
   // a normal flight becomes free, subsequent aircraft return to the 1-11 pool.
   for(int n=NormalFlights+1;;n++)foreach(string stem in stems){string name=stem+" "+n+"-1";if(!taken(name))return name;}
  }
 }
}
