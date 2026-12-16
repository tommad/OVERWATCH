using System;
using System.IO;
using System.Text;

namespace Overwatch.Speech
{
    internal static class WaveCodec
    {
        const int MaxBytes=64*1024*1024;
        public static ClipData Decode(byte[] bytes)
        {
            if(bytes==null||bytes.Length<12||bytes.Length>MaxBytes)throw new InvalidDataException("Recording size is invalid.");
            if(Tag(bytes,0)=="OggS")return VorbisAudio.Read(bytes);
            if(Tag(bytes,0)!="RIFF"||Tag(bytes,8)!="WAVE")throw new InvalidDataException("Recording is not a RIFF wave.");
            uint declared=BitConverter.ToUInt32(bytes,4);
            if(declared<4||declared+8L>bytes.Length)throw new InvalidDataException("Truncated RIFF container.");
            long limit=declared+8L;
            int format=0,channels=0,rate=0,bits=0,alignment=0,dataAt=-1,dataSize=0;
            for(long position=12;position+8<=limit;)
            {
                int at=(int)position;
                string name=Tag(bytes,at);
                uint size=BitConverter.ToUInt32(bytes,at+4);
                long next=position+8+size+(size&1);
                if(position+8+size>limit||next<=position)throw new InvalidDataException("Truncated wave chunk.");
                if(name=="fmt ")
                {
                    if(size<16)throw new InvalidDataException("Short wave format chunk.");
                    format=BitConverter.ToUInt16(bytes,at+8);channels=BitConverter.ToUInt16(bytes,at+10);
                    rate=BitConverter.ToInt32(bytes,at+12);alignment=BitConverter.ToUInt16(bytes,at+20);bits=BitConverter.ToUInt16(bytes,at+22);
                }
                if(name=="data"&&dataAt<0){dataAt=at+8;dataSize=(int)size;}
                position=next;
            }
            if(format!=1||bits!=16||channels<1||channels>8||rate<8000||rate>192000||alignment!=channels*2||dataAt<0||dataSize%alignment!=0)
                throw new InvalidDataException("Expected complete 16-bit PCM with 1–8 channels and a supported sample rate.");
            int count=dataSize/alignment;
            if(count>300L*rate)throw new InvalidDataException("Recording exceeds five minutes.");
            var mono=new float[count];
            for(int sample=0;sample<count;++sample)
            {
                double total=0;
                for(int channel=0;channel<channels;++channel)total+=BitConverter.ToInt16(bytes,dataAt+sample*alignment+channel*2)/32768d;
                mono[sample]=(float)(total/channels);
            }
            return new ClipData {SampleRate=rate,Samples=mono};
        }
        public static byte[] Encode(float[] samples,int rate,int channels)
        {
            if(samples==null||channels<1||channels>8||rate<8000||rate>192000||samples.Length%channels!=0)throw new ArgumentException("Invalid microphone sample format.");
            int count=samples.Length/channels;
            if(count>300L*rate||count*2L+44>MaxBytes)throw new ArgumentException("Microphone capture is too long.");
            byte[] output=new byte[44+count*2];
            using(var stream=new MemoryStream(output))
            using(var writer=new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));writer.Write(output.Length-8);writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);writer.Write((ushort)1);writer.Write((ushort)1);writer.Write(rate);writer.Write(checked(rate*2));writer.Write((ushort)2);writer.Write((ushort)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));writer.Write(count*2);
                for(int index=0;index<count;++index)
                {
                    double sum=0;
                    for(int channel=0;channel<channels;++channel){float value=samples[index*channels+channel];sum+=float.IsNaN(value)||float.IsInfinity(value)?0:value;}
                    double amplitude=Math.Max(-1,Math.Min(1,sum/channels));
                    writer.Write((short)Math.Round(amplitude*32767,MidpointRounding.ToEven));
                }
            }
            return output;
        }
        static string Tag(byte[] bytes,int at)=>Encoding.ASCII.GetString(bytes,at,4);
    }
}
