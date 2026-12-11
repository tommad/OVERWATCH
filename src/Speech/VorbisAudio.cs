using System;
using System.IO;
namespace RadioChatter.Speech {
 // Decoding runs only on the existing speech worker. No external process or GPU.
 internal static class VorbisAudio {
  internal static bool SupportedName(string file)=>file!=null&&(file.EndsWith(".wav",StringComparison.OrdinalIgnoreCase)||file.EndsWith(".ogg",StringComparison.OrdinalIgnoreCase));
  internal static ClipData Read(byte[] bytes) {
   try {
    using(var stream=new MemoryStream(bytes,false))using(var reader=new NVorbis.VorbisReader(stream,false)) {
     int channels=reader.Channels,rate=reader.SampleRate;
     long frames=reader.TotalSamples;
     if(channels<1||channels>2||rate<8000||rate>48000||frames<=0||frames>(long)rate*300)throw new InvalidDataException("Invalid compressed radio dimensions");
     var samples=new float[(int)frames];var buffer=new float[4096*channels];int pos=0,read;
     reader.ClipSamples=true;
     // Ogg's final granule is the authoritative PCM length. Some decoders
     // expose a padded final overlap block when asked for a whole buffer.
     // Request only remaining frames so callsign spans and joins never drift.
     while(pos<samples.Length&&(read=reader.ReadSamples(buffer,0,Math.Min(buffer.Length,(samples.Length-pos)*channels)))>0) {
      if(read%channels!=0||pos+read/channels>samples.Length)throw new InvalidDataException("Compressed radio length changed");
      for(int i=0;i<read;i+=channels){float sum=0;for(int c=0;c<channels;c++){float x=buffer[i+c];if(float.IsNaN(x)||float.IsInfinity(x))throw new InvalidDataException("Invalid compressed sample");sum+=x;}samples[pos++]=Math.Max(-1f,Math.Min(1f,sum/channels));}
     }
     if(pos!=samples.Length)throw new InvalidDataException("Truncated compressed radio");
     return new ClipData{SampleRate=rate,Samples=samples};
    }
   }catch(InvalidDataException){throw;}catch(Exception e){throw new InvalidDataException("Compressed radio decode failed",e);}
  }
 }
}
