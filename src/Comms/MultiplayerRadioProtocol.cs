using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
namespace Overwatch.Comms {
 internal enum MpKind:byte { Welcome=1,Roster=2,Broadcast=3,Offers=4,Claim=5,Grant=6,Commit=7,Lease=8,Voice=9,VoiceEnd=10,Heard=11,TaskOwner=12,StationReply=13,PlayerIdentity=14,ClearanceDelivery=15,TimelineRequest=16,TimelineOffer=17,TimelineReady=18,TimelineStart=19,TimelineEnd=20,ClockPing=21,ClockPong=22,GeneratedAudio=23,TimelineHeard=24,TowerTrafficRequest=25,TowerTrafficAdvice=26,VoiceWelcome=27,VoiceHeartbeat=28,MissionClaim=29,MissionGrant=30,MissionCommit=31,MissionState=32,MissionLease=33 }
 internal sealed class MpPacket {
  // Reliable controller metadata can contain 64 component keys plus its caption.
  // The previous 7 KiB envelope was smaller than those independently valid fields.
  internal const int Version=149,MaxBytes=16384;
  internal MpKind Kind;internal ulong Epoch;internal uint Serial;internal byte[] Body;
  internal byte[] Encode(){using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){w.Write(Version);w.Write((byte)Kind);w.Write(Epoch);w.Write(Serial);w.Write(Body??new byte[0]);if(m.Length>MaxBytes)throw new InvalidDataException();return m.ToArray();}}
  internal static bool TryRead(byte[] bytes,out MpPacket p){p=null;if(bytes==null||bytes.Length<17||bytes.Length>MaxBytes)return false;try{using(var m=new MemoryStream(bytes))using(var r=new BinaryReader(m)){if(r.ReadInt32()!=Version)return false;var k=(MpKind)r.ReadByte();if(k<MpKind.Welcome||k>MpKind.MissionLease)return false;p=new MpPacket{Kind=k,Epoch=r.ReadUInt64(),Serial=r.ReadUInt32(),Body=r.ReadBytes((int)(m.Length-m.Position))};return true;}}catch{return false;}}
  internal static byte[] Data(Action<BinaryWriter> write){using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){write(w);if(m.Length>MaxBytes-17)throw new InvalidDataException();return m.ToArray();}}
  internal static void Text(BinaryWriter w,string value,int max=512){byte[] b=Encoding.UTF8.GetBytes(value??"");if(b.Length>max)throw new InvalidDataException();w.Write((ushort)b.Length);w.Write(b);}
  internal static string Text(BinaryReader r,int max=512){int n=r.ReadUInt16();if(n>max||n>r.BaseStream.Length-r.BaseStream.Position)throw new InvalidDataException();return new UTF8Encoding(false,true).GetString(r.ReadBytes(n));}
  internal BinaryReader Reader()=>new BinaryReader(new MemoryStream(Body??new byte[0]));
 }
 internal sealed class MpRosterEntry {internal uint Id,Leader;internal string Name;internal byte Kind;}
 internal sealed class MpRosterAssembler {
  uint _revision,_completed;int _pages;float _started;readonly Dictionary<int,List<MpRosterEntry>> _parts=new Dictionary<int,List<MpRosterEntry>>();
  internal List<MpRosterEntry> Add(uint revision,int page,int pages,List<MpRosterEntry> entries,float now){
   if(revision==0||revision<=_completed||pages<1||pages>64||page<0||page>=pages||entries==null||entries.Count>64)return null;
   if(revision<_revision)return null;
   if(revision!=_revision||now-_started>8){_parts.Clear();_revision=revision;_pages=pages;_started=now;}
   if(pages!=_pages)return null;_parts[page]=entries;if(_parts.Count!=pages)return null;
   var result=new List<MpRosterEntry>();var ids=new HashSet<uint>();for(int i=0;i<pages;i++)foreach(var e in _parts[i]){if(e.Id==0||e.Kind>3||string.IsNullOrWhiteSpace(e.Name)||e.Name.Length>64||!ids.Add(e.Id)){_parts.Clear();return null;}result.Add(e);}
   if(result.Count>4096)return null;_parts.Clear();_completed=revision;return result;
  }
  internal void Reset(){_revision=_completed=0;_parts.Clear();}
 }
 internal sealed class MpTaskLedger {
  internal sealed class Claim {internal uint Owner,Request;internal float Until;internal bool Committed;}
  internal readonly Dictionary<uint,Claim> Claims=new Dictionary<uint,Claim>();
  internal bool Reserve(uint target,uint owner,uint request,float now){Expire(now);if(target==0||owner==0||request==0)return false;if(Claims.TryGetValue(target,out var old)&&old.Owner!=owner)return false;Claims[target]=new Claim{Owner=owner,Request=request,Until=now+6,Committed=old!=null&&old.Committed};return true;}
  internal bool Commit(uint target,uint owner,uint request,bool accepted,float now){if(!Claims.TryGetValue(target,out var c)||c.Owner!=owner||c.Request!=request||c.Until<now)return false;if(!accepted){if(c.Committed)c.Until=now+30;else Claims.Remove(target);return false;}var remove=new List<uint>();foreach(var x in Claims)if(x.Key!=target&&x.Value.Owner==owner)remove.Add(x.Key);foreach(uint id in remove)Claims.Remove(id);c.Committed=true;c.Until=now+30;return true;}
  internal void Lease(uint owner,uint active,float now){
   var remove=new List<uint>();
   foreach(var x in Claims){
    var claim=x.Value;
    if(claim.Owner!=owner||!claim.Committed)continue;
    if(x.Key==active&&claim.Until>=now)claim.Until=now+30;
    else remove.Add(x.Key);
   }
   foreach(uint id in remove)Claims.Remove(id);
  }
  internal void Release(uint owner){var remove=new List<uint>();foreach(var x in Claims)if(x.Value.Owner==owner)remove.Add(x.Key);foreach(uint id in remove)Claims.Remove(id);}
  internal void Expire(float now){var remove=new List<uint>();foreach(var x in Claims)if(now>x.Value.Until)remove.Add(x.Key);foreach(uint id in remove)Claims.Remove(id);}
  internal bool OtherOwns(uint target,uint local,float now){Expire(now);return Claims.TryGetValue(target,out var c)&&c.Owner!=local;}
  internal void Reset()=>Claims.Clear();
 }
 // Independently decodable 80 ms G.711 frames: packet loss never corrupts the next frame.
 internal static class MpVoiceCodec {
  internal const int Rate=8000,Frame=640;
  internal static int CaptureFrames(int available,int frequency,bool finish){int frame=frequency*Frame/Rate;return available<=0||!finish&&available<frame?0:Math.Min(frame,available);}
  internal static byte[] EncodeFrames(float[] raw,int count,int channels,int frequency){
   var samples=new byte[Math.Max(1,count*Rate/frequency)];
   for(int i=0;i<samples.Length;i++){int offset=i*count/samples.Length*channels;float x=0;for(int c=0;c<channels;c++)x+=raw[offset+c];samples[i]=Encode(x/channels);}return samples;
  }
  internal static byte Encode(float value){int pcm=(int)(Math.Max(-1,Math.Min(1,value))*32767);int sign=pcm<0?128:0;if(pcm<0)pcm=-pcm;pcm=Math.Min(32635,pcm)+132;int exponent=7;for(int mask=16384;(pcm&mask)==0&&exponent>0;mask>>=1)exponent--;int mantissa=(pcm>>(exponent+3))&15;return (byte)~(sign|(exponent<<4)|mantissa);}
  internal static float Decode(byte value){int u=(~value)&255;int v=(((u&15)<<3)+132)<<((u>>4)&7);return ((u&128)!=0?132-v:v-132)/32768f;}
 }
}
