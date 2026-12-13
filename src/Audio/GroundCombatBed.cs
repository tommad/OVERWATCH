using System;
using System.IO;
using RadioChatter.Speech;

namespace RadioChatter.Audio
{
    internal static class GroundCombatBed
    {
        private static readonly Lazy<ClipData> Gun1 = new Lazy<ClipData>(() => Load("Gun1"));
        private static readonly Lazy<ClipData> Gun2 = new Lazy<ClipData>(() => Load("Gun2"));
        private static readonly Lazy<ClipData> Blast = new Lazy<ClipData>(() => Load("Blast"));
        internal static float[] Mix(float[] voice, int rate, int seed, float level)
        {
            if (level <= 0 || voice == null || voice.Length == 0) return voice;
            var output = (float[])voice.Clone();
            double power = 0;
            foreach (float sample in voice) power += sample * sample;
            double rms = Math.Sqrt(power / voice.Length);
            if (rms < .0001) return output;
            var random = new Random(seed);
            double time = .25 + random.NextDouble() * .65;
            int n = 0;
            while (time < (double)voice.Length / rate - .3)
            {
                Add(output, voice, rate, n++ % 2 == 0 ? Gun1.Value : Gun2.Value,
                    (int)(time * rate), rms * level);
                time += .8 + random.NextDouble() * 1.6;
            }
            if (voice.Length > rate * 4 && random.Next(4) != 0)
                Add(output, voice, rate, Blast.Value, (int)((1 + random.NextDouble() * 2) * rate), rms * level * .9);
            return output;
        }
        internal static float[] DeathCutoff(float[] tail,int rate)
        {
            // Existing blast stem, confined to the dying transmission's audio lane.
            var blast=Blast.Value;var y=new float[(int)Math.Round(rate*1.9)];double peak=0;
            foreach(float s in blast.Samples)peak=Math.Max(peak,Math.Abs(s));
            for(int i=0;i<y.Length;i++) {
                double p=(double)i*blast.SampleRate/rate;
                double explosion=(Sample(blast.Samples,p)*1.45+Sample(blast.Samples,p/1.2)*.55)/Math.Max(.001,peak);
                explosion=.95*Math.Tanh(explosion/.95);
                double voice=i<tail.Length&&i<rate*.09?tail[i]*(1-i/(rate*.09)):0;
                y[i]=(float)Math.Max(-.95,Math.Min(.95,voice+explosion));
            }
            int edge=Math.Max(1,rate/1000);for(int i=0;i<edge;i++)y[y.Length-1-i]*=(float)i/edge;
            return y;
        }
        private static double Sample(float[] data,double at)
        {int a=(int)at;if(a<0||a>=data.Length)return 0;int b=Math.Min(a+1,data.Length-1);return data[a]+(data[b]-data[a])*(at-a);}
        private static void Add(float[] output, float[] voice, int rate, ClipData bed, int start, double target)
        {
            double sum = 0, peak = 0;
            foreach (float s in bed.Samples) { sum += s*s; peak = Math.Max(peak, Math.Abs(s)); }
            double gain = Math.Min(target / Math.Max(.00001, Math.Sqrt(sum / bed.Samples.Length)), .12 / Math.Max(.00001, peak));
            int length = (int)((double)bed.Samples.Length * rate / bed.SampleRate);
            double envelope = 0;
            for (int i = 0; i < length && start + i < output.Length; i++)
            {
                int index = start + i;
                envelope = Math.Max(Math.Abs(voice[index]), envelope * .9995);
                double duck = 1 / (1 + envelope * 9);
                double edge = Math.Min(1, Math.Min((double)i / (rate*.015), (double)(output.Length-index-1)/(rate*.08)));
                int source = Math.Min(bed.Samples.Length-1, (int)((double)i * bed.SampleRate / rate));
                output[index] = (float)Math.Max(-1, Math.Min(1, output[index] + bed.Samples[source]*gain*duck*edge));
            }
        }
        private static ClipData Load(string name)
        {
            using (var stream = typeof(GroundCombatBed).Assembly.GetManifestResourceStream("RadioChatter.Audio.Beds." + name + ".wav"))
            using (var copy = new MemoryStream()) { stream.CopyTo(copy); return WavParser.Parse(copy.ToArray()); }
        }
    }
}
