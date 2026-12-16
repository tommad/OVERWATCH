using System.IO;
using Overwatch.Comms;

namespace Overwatch.Audio {
 internal sealed class MpVoiceFrame {
  internal uint Owner,Burst,Sequence;internal RadioNet Net;internal string Station;internal byte[] Samples;internal bool End;
  internal void Write(BinaryWriter w,bool owner){if(owner)w.Write(Owner);w.Write(Burst);w.Write(Sequence);w.Write((byte)Net);MpPacket.Text(w,Station,64);w.Write((ushort)(Samples?.Length??0));if(Samples!=null)w.Write(Samples);}
  internal static MpVoiceFrame Read(MpKind kind,BinaryReader r,bool owner=false){var f=new MpVoiceFrame{Owner=owner?r.ReadUInt32():0,Burst=r.ReadUInt32(),Sequence=r.ReadUInt32(),Net=(RadioNet)r.ReadByte(),Station=MpPacket.Text(r,64),End=kind==MpKind.VoiceEnd};int n=r.ReadUInt16();if(f.Burst==0||f.Sequence==0||f.Sequence>256||f.Net<RadioNet.Command||f.Net>RadioNet.Tower||n>MpVoiceCodec.Frame||n>r.BaseStream.Length-r.BaseStream.Position||f.End&&n!=0||!f.End&&n==0)return null;f.Samples=r.ReadBytes(n);return f;}
 }
}
