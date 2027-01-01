using System;
using System.IO;
using System.Collections.Generic;
namespace Overwatch.Comms {
 internal sealed class TowerTrafficRequest {
  internal uint Sequence,Aircraft;internal string Field;internal int Runway;internal bool Reversed,Arrival,Release;
  internal bool Same(TowerTrafficRequest other)=>other!=null&&Aircraft==other.Aircraft&&Field==other.Field&&Runway==other.Runway&&Reversed==other.Reversed&&Arrival==other.Arrival&&Release==other.Release;
  internal void Write(BinaryWriter w){w.Write(Sequence);w.Write(Aircraft);MpPacket.Text(w,Field,128);w.Write((byte)Runway);w.Write(Reversed);w.Write(Arrival);w.Write(Release);}
  internal static TowerTrafficRequest Read(BinaryReader r){var x=new TowerTrafficRequest{Sequence=r.ReadUInt32(),Aircraft=r.ReadUInt32(),Field=MpPacket.Text(r,128),Runway=r.ReadByte(),Reversed=r.ReadBoolean(),Arrival=r.ReadBoolean(),Release=r.ReadBoolean()};return r.BaseStream.Position!=r.BaseStream.Length||x.Sequence==0||x.Aircraft==0||string.IsNullOrWhiteSpace(x.Field)?null:x;}
 }
 internal sealed class TowerTrafficAdvice {
  internal uint Sequence,Aircraft;internal bool Known,LineUp,Takeoff,Land,Conflict;
  internal string Blocker; // Local diagnostic only. Keep the existing network packet.
  internal int Position,AheadSlot;internal float ReceivedAt;
  internal bool Fresh(float now)=>Known&&now>=ReceivedAt&&now-ReceivedAt<=2.5f;
  internal void Write(BinaryWriter w){w.Write(Sequence);w.Write(Aircraft);w.Write(Known);w.Write(LineUp);w.Write(Takeoff);w.Write(Land);w.Write(Conflict);w.Write((ushort)Position);w.Write((byte)AheadSlot);}
  internal static TowerTrafficAdvice Read(BinaryReader r){var x=new TowerTrafficAdvice{Sequence=r.ReadUInt32(),Aircraft=r.ReadUInt32(),Known=r.ReadBoolean(),LineUp=r.ReadBoolean(),Takeoff=r.ReadBoolean(),Land=r.ReadBoolean(),Conflict=r.ReadBoolean(),Position=r.ReadUInt16(),AheadSlot=r.ReadByte()};return r.BaseStream.Position!=r.BaseStream.Length||x.Sequence==0||x.Aircraft==0||x.Position>4096||x.AheadSlot>64||!x.Known&&(x.LineUp||x.Takeoff||x.Land)||x.Position!=1&&(x.LineUp||x.Takeoff||x.Land)||x.Conflict&&(x.LineUp||x.Takeoff||x.Land)?null:x;}
 }
 // A grant reserves the physical runway and its intersections. Direction names
 // and callsign numbers never form runway identity, and a stale grant is a hold.
 internal sealed class TowerRunwayReservations {
  sealed class Grant {internal uint Owner;internal string Key;internal HashSet<string> Conflicts;internal float Until;}
  readonly Dictionary<uint,Grant> _grants=new Dictionary<uint,Grant>();
  internal bool Reserve(uint owner,string key,IEnumerable<string> conflicts,float now){
   Expire(now);var set=new HashSet<string>(conflicts??new string[0],StringComparer.Ordinal);set.Add(key);
   foreach(var g in _grants.Values)if(g.Owner!=owner&&(set.Contains(g.Key)||g.Conflicts.Contains(key)))return false;
   _grants[owner]=new Grant{Owner=owner,Key=key,Conflicts=set,Until=now+2.5f};return true;
  }
  internal void Release(uint owner)=>_grants.Remove(owner);
  internal void Expire(float now){var remove=new List<uint>();foreach(var g in _grants.Values)if(now>g.Until)remove.Add(g.Owner);foreach(uint owner in remove)_grants.Remove(owner);}
  internal void Reset()=>_grants.Clear();
 }
}
