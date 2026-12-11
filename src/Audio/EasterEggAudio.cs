using System;
using System.IO;
using RadioChatter.Speech;
namespace RadioChatter.Audio {
    internal static class EasterEggAudio {
        static readonly Lazy<ClipData> Mama=new Lazy<ClipData>(()=>Read("Easter-Papi-Mama.wav"));
        static readonly Lazy<ClipData> Fuentes=new Lazy<ClipData>(()=>Read("Easter-Lawnmower-Fuentes.wav"));
        static ClipData Read(string name){using(var stream=typeof(EasterEggAudio).Assembly.GetManifestResourceStream("RadioChatter.Audio.Beds."+name)){if(stream==null)return null;using(var bytes=new MemoryStream()){stream.CopyTo(bytes);return WavParser.Parse(bytes.ToArray());}}}
        internal static float[] Mix(float[] speech,int rate,int seed){
            var bed=Mama.Value;if(bed==null||bed.Samples.Length==0)return speech;
            return MixBed(speech,rate,bed,(seed&0x7fffffff)%bed.Samples.Length);
        }
        internal static float[] MixLawnmower(float[] speech,int rate,int offsetMs){
            var bed=Fuentes.Value;if(offsetMs<0||bed==null||bed.Samples.Length==0)return speech;
            return MixBed(speech,rate,bed,(int)(((long)offsetMs*bed.SampleRate/1000)%bed.Samples.Length));
        }
        static float[] MixBed(float[] speech,int rate,ClipData bed,int offset){
            var mixed=(float[])speech.Clone();float peak=0;
            for(int i=0;i<mixed.Length;i++){int source=(offset+(int)((long)i*bed.SampleRate/rate))%bed.Samples.Length;float fade=Math.Min(1,Math.Min(i/(rate*.02f),(mixed.Length-i-1)/(rate*.035f)));mixed[i]+=bed.Samples[source]*Math.Max(0,fade);peak=Math.Max(peak,Math.Abs(mixed[i]));}
            if(peak>.95f){float gain=.95f/peak;for(int i=0;i<mixed.Length;i++)mixed[i]*=gain;}
            return mixed;
        }
    }
}
