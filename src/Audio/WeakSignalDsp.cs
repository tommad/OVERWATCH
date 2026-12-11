using System;
namespace RadioChatter.Audio
{
    // Reception loss acts on speech and noise together. No pitched oscillator.
    internal static class WeakSignalDsp
    {
        internal static float[] Process(float[] input, int rate, float amount, int seed)
        {
            if (input == null || input.Length == 0 || amount <= 0) return input;
            if (rate < 1000) throw new ArgumentOutOfRangeException(nameof(rate));
            double strength = Math.Max(0, Math.Min(1, amount));
            var random = new Random(seed);
            var output = new float[input.Length];
            double sum=0;foreach(float sample in input)sum+=sample*sample;
            double level=Math.Min(.45,Math.Sqrt(sum/input.Length));
            if(level<1e-8)return output;
            double noiseLow=0,noiseSlow=0, rough=0;
            double lowCoeff=1-Math.Exp(-2*Math.PI*Math.Min(3100,rate*.40)/rate);
            double highCoeff=1-Math.Exp(-2*Math.PI*280/rate);
            double gain=1;
            double smooth=1-Math.Exp(-1.0/(rate*.003));
            int next=(int)(rate*.6),end=next,center=next,half=1;
            double depth=0;
            int fade=Math.Min((int)(rate*.008),input.Length/2);
            for(int i=0;i<input.Length;i++)
            {
                if(i>=next)
                {
                    // Irregular short reception dips, rather than evenly spaced digital stutters.
                    int duration=(int)(rate*(.035+random.NextDouble()*.145));
                    center=i+duration/2;half=Math.Max(1,duration/2);end=i+duration;
                    depth=(.35+random.NextDouble()*.60)*strength;
                    next=end+(int)(rate*(.28+random.NextDouble()*.85));
                }
                double loss=0;
                if(i<end)
                {
                    double position=Math.Max(-1,Math.Min(1,(double)(i-center)/half));
                    loss=(.5+.5*Math.Cos(Math.PI*position))*depth;
                }
                double target=1-loss;
                gain+=smooth*(target-gain);
                double noise=random.NextDouble()*2-1;
                noiseLow+=lowCoeff*(noise-noiseLow);
                noiseSlow+=highCoeff*(noiseLow-noiseSlow);
                // Crackle is broadband and irregular, concentrated around reception dips.
                if(random.NextDouble()<(.00035+.0018*loss)*24000/rate)
                    rough=(random.NextDouble()*2-1)*(.25+.75*loss);
                rough*=Math.Exp(-1.0/(rate*.0012));
                double staticLevel=level*(.13*strength+.72*(1-gain));
                double staticSample=(noiseLow-noiseSlow)*staticLevel+rough*level*.32*strength;
                double edge=fade>0?Math.Min(1,Math.Min((double)i/fade,(double)(input.Length-1-i)/fade)):1;
                double mixed=(input[i]*gain+staticSample)*edge;
                output[i]=(float)Math.Max(-.9,Math.Min(.9,mixed));
            }
            return output;
        }
    }
}
