using System;using System.Collections.Generic;using System.IO;using System.Security.Cryptography;
namespace RadioChatter.Comms {
 internal sealed class SharedRadioClock {
  internal bool Known{get;private set;}internal double Offset{get;private set;}double _best=double.PositiveInfinity;
  internal bool Observe(double sent,double received,double host){
   if(double.IsNaN(sent)||double.IsInfinity(sent)||double.IsNaN(received)||double.IsInfinity(received)||double.IsNaN(host)||double.IsInfinity(host)||received<sent||received-sent>5||host<0)return false;
   double rtt=received-sent;if(!Known||rtt<=_best+.002){Offset=host-(sent+received)*.5;_best=Math.Min(_best,rtt);Known=true;}return true;
  }
  internal double At(double local)=>local+Offset;
  internal void Reset(){Known=false;Offset=0;_best=double.PositiveInfinity;}
 }
 internal sealed class SharedRadioFloor {
  readonly double[] _until=new double[5];
  readonly Dictionary<string,double> _towerUntil=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
  internal bool Free(RadioNet net,double now,string station=null)=>!double.IsNaN(now)&&!double.IsInfinity(now)&&now>=0&&(net==RadioNet.Tower&&!string.IsNullOrWhiteSpace(station)?!_towerUntil.TryGetValue(station,out double end)||now>=end:(int)net>=1&&(int)net<=4&&now>=_until[(int)net]);
  internal double Reserve(RadioNet net,double now,double duration,string station=null){
   if(!Free(net,now,station)||double.IsNaN(duration)||double.IsInfinity(duration)||duration<=0||duration>90)return -1;
   double start=now+.4;if(net==RadioNet.Tower&&!string.IsNullOrWhiteSpace(station)){
    if(_towerUntil.Count>256){var expired=new List<string>();foreach(var pair in _towerUntil)if(now>=pair.Value)expired.Add(pair.Key);foreach(string old in expired)_towerUntil.Remove(old);}
    _towerUntil[station]=start+duration+.15;
   }else _until[(int)net]=start+duration+.15;return start;
  }
  internal void Release(RadioNet net,double expectedEnd,double now,string station=null){
   if(double.IsNaN(now)||double.IsInfinity(now)||now<0||double.IsNaN(expectedEnd)||double.IsInfinity(expectedEnd))return;
   if(net==RadioNet.Tower&&!string.IsNullOrWhiteSpace(station)){if(_towerUntil.TryGetValue(station,out double until)&&Math.Abs(until-expectedEnd-.15)<.00001)_towerUntil[station]=Math.Min(until,now+.15);}
   else if((int)net>=1&&(int)net<=4&&Math.Abs(_until[(int)net]-expectedEnd-.15)<.00001)_until[(int)net]=Math.Min(_until[(int)net],now+.15);
  }
  internal void Reset(){Array.Clear(_until,0,_until.Length);_towerUntil.Clear();}
 }
 // Full-quality PCM is shared only for generated fallback speech. Recorded calls
 // exchange their exact take/component IDs and use installed local audio.
 internal static class SharedRadioPcm {
  internal const int Chunk=6000,MaximumBytes=4320000;
  internal static byte[] Encode(float[] samples,int rate){
   if(samples==null||rate<8000||rate>48000||samples.Length==0||(long)samples.Length*2>MaximumBytes||samples.Length/(double)rate>90)throw new InvalidDataException();
   var data=new byte[samples.Length*2];for(int i=0;i<samples.Length;i++){float v=samples[i];if(float.IsNaN(v)||float.IsInfinity(v))throw new InvalidDataException();short n=(short)Math.Round(Math.Max(-1,Math.Min(1,v))*32767);data[i*2]=(byte)n;data[i*2+1]=(byte)(n>>8);}return data;
  }
  internal static float[] Decode(byte[] bytes){if(bytes==null||bytes.Length==0||bytes.Length%2!=0||bytes.Length>MaximumBytes)throw new InvalidDataException();var a=new float[bytes.Length/2];for(int i=0;i<a.Length;i++)a[i]=(short)(bytes[i*2]|bytes[i*2+1]<<8)/32768f;return a;}
  internal static byte[] Hash(byte[] data){using(var h=SHA256.Create())return h.ComputeHash(data);}
 }
 internal sealed class SharedRadioPcmAssembly {
  readonly byte[][] _chunks;readonly byte[] _hash;readonly int _bytes;int _count;
  internal readonly int Rate;
  internal SharedRadioPcmAssembly(int rate,int bytes,byte[] hash){if(rate<8000||rate>48000||bytes<=0||bytes%2!=0||bytes>SharedRadioPcm.MaximumBytes||bytes/(double)(rate*2)>90||hash==null||hash.Length!=32)throw new InvalidDataException();Rate=rate;_bytes=bytes;_hash=hash;_chunks=new byte[(bytes+SharedRadioPcm.Chunk-1)/SharedRadioPcm.Chunk][];}
  internal byte[] Add(int index,byte[] data){
   if(index<0||index>=_chunks.Length||data==null||data.Length!=Math.Min(SharedRadioPcm.Chunk,_bytes-index*SharedRadioPcm.Chunk))throw new InvalidDataException();
   if(_chunks[index]!=null)return null;_chunks[index]=data;_count++;if(_count!=_chunks.Length)return null;
   var all=new byte[_bytes];for(int i=0;i<_chunks.Length;i++)Buffer.BlockCopy(_chunks[i],0,all,i*SharedRadioPcm.Chunk,_chunks[i].Length);
   var hash=SharedRadioPcm.Hash(all);for(int i=0;i<hash.Length;i++)if(hash[i]!=_hash[i])throw new InvalidDataException("Shared generated audio checksum mismatch");return all;
  }
 }
}
