using System;
using System.IO;
using RadioChatter.Speech;
namespace RadioChatter.Audio {
    internal static class EasterEggAudio {
        internal sealed class FinalLine
        {
            internal readonly string Voice, Text;
            internal readonly float Seconds;
            internal readonly Lazy<ClipData> Audio;

            internal FinalLine(string actor,string text,float seconds)
            {
                Voice="__overwatch_final_"+actor.ToLowerInvariant()+"__";
                Text=text;
                Seconds=seconds;
                Audio=new Lazy<ClipData>(()=>{
                    var clip=Read("Easter-Final-"+actor+".wav");
                    if(clip!=null)clip.EasterMusic=actor=="Papi";
                    return clip;
                });
            }
        }
        static readonly FinalLine PapiFinal=new FinalLine("Papi","Oh shit! No, no, no! [Screams]",3.40f);
        static readonly FinalLine SoloFinal=new FinalLine("Solo","I can't stop it! I can't— [Screams]",3.40f);
        static readonly FinalLine LawnmowerFinal=new FinalLine("Lawnmower","¡No, no, no! ¡No, no, no, no, no! ¡Por favor! ¡Ayúdame! ¡Ayúdame, por favor!",4.65f);

        internal static bool TryFinalLine(string character,out FinalLine line)
        {
            line=character=="papi"?PapiFinal:character=="solo"?SoloFinal:character=="lawnmower"?LawnmowerFinal:null;
            return line!=null;
        }

        internal static FinalLine FinalForVoice(string voice)
        {
            return voice==PapiFinal.Voice?PapiFinal:voice==SoloFinal.Voice?SoloFinal:voice==LawnmowerFinal.Voice?LawnmowerFinal:null;
        }

        static readonly Lazy<ClipData> Mama=new Lazy<ClipData>(()=>Read("Easter-Papi-Mama.wav"));
        static readonly Lazy<ClipData> Fuentes=new Lazy<ClipData>(()=>Read("Easter-Lawnmower-Fuentes.wav"));
        static ClipData Read(string name){using(var stream=typeof(EasterEggAudio).Assembly.GetManifestResourceStream("RadioChatter.Audio.Beds."+name)){if(stream==null)return null;using(var bytes=new MemoryStream()){stream.CopyTo(bytes);return WavParser.Parse(bytes.ToArray());}}}
        internal static float[] Mix(float[] speech,int rate,int seed){
            var bed=Mama.Value;if(bed==null||bed.Samples.Length==0)return speech;
            return MixBed(speech,rate,bed,(seed&0x7fffffff)%bed.Samples.Length);
        }
        internal static float[] MixPapiCrash(float[] audio,int rate,bool impact)
        {
            var bed=Mama.Value;
            if(bed==null||bed.Samples.Length==0)return audio;
            var call=PapiFinal.Audio.Value;
            double seconds=impact&&call!=null?call.Samples.Length/(double)call.SampleRate:0;
            int offset=(int)(seconds*bed.SampleRate)%bed.Samples.Length;
            // Resume the song under the impact and drop the cockpit feed before the blast tail.
            int end=impact?Math.Min(audio.Length,(int)(rate*.55f)):audio.Length;
            return MixBed(audio,rate,bed,offset,impact?1.65f:1.4f,end);
        }
        internal static float[] MixLawnmower(float[] speech,int rate,int offsetMs){
            var bed=Fuentes.Value;if(offsetMs<0||bed==null||bed.Samples.Length==0)return speech;
            return MixBed(speech,rate,bed,(int)(((long)offsetMs*bed.SampleRate/1000)%bed.Samples.Length));
        }
        static float[] MixBed(float[] speech,int rate,ClipData bed,int offset,float level=1f,int musicEnd=-1){
            if(musicEnd<0)musicEnd=speech.Length;
            var mixed=(float[])speech.Clone();float peak=0;
            for(int i=0;i<mixed.Length;i++){
                if(i<musicEnd){
                    int source=(offset+(int)((long)i*bed.SampleRate/rate))%bed.Samples.Length;
                    float fade=Math.Min(1,Math.Min(i/(rate*.02f),(musicEnd-i-1)/(rate*.035f)));
                    mixed[i]+=bed.Samples[source]*Math.Max(0,fade)*level;
                }
                peak=Math.Max(peak,Math.Abs(mixed[i]));
            }
            if(peak>.95f){float gain=.95f/peak;for(int i=0;i<mixed.Length;i++)mixed[i]*=gain;}
            return mixed;
        }
    }
}
