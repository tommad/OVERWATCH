using System;

namespace RadioChatter.Audio
{
    // Pure sample processing: no Unity calls, no model inference, and no cache mutation.
    internal static class CombatRadioDsp
    {
        internal static float[] Process(float[] input, int rate, float intensity, float noiseLevel, bool squelch, int seed, float distortion = 0)
        {
            if (input == null || input.Length == 0) return input;
            if (rate < 1000) throw new ArgumentOutOfRangeException(nameof(rate));
            double strength = Clamp(intensity, 0, 1);
            double overload = Clamp(distortion, 0, 1);
            double hiss = Clamp(noiseLevel, 0, .2) * (.6 + .8 * strength);
            int lead = squelch ? (int)(rate * .045) : 0;
            int tail = squelch ? (int)(rate * .110) : 0;
            var output = new float[checked(input.Length + lead + tail)];
            double inputEnergy = 0;
            foreach (float value in input)
                if (!float.IsNaN(value) && !float.IsInfinity(value)) inputEnergy += (double)value * value;
            if (inputEnergy / input.Length < 1e-12) return output;
            var random = new Random(seed);
            var voiceFilter = new VoiceFilter(rate, intensity, distortion);
            var noiseHigh = Filter.Create(600, rate, true);
            var noiseLow = Filter.Create(3500, rate, false);
            int fade = Math.Min((int)(rate * .004), input.Length / 2);

            for (int i = 0; i < input.Length; i++)
            {
                double voice = voiceFilter.Next(input[i]);
                double edge = fade > 0 ? Math.Min(1, Math.Min((double)i / fade, (double)(input.Length - 1 - i) / fade)) : 1;
                double noise = noiseLow.Next(noiseHigh.Next(random.NextDouble() * 2 - 1)) * hiss;
                output[lead + i] = (float)Clamp((voice + noise) * edge, -.90, .90);
            }

            if (squelch)
            {
                Burst(output, 0, lead, rate, strength, random, false);
                Burst(output, lead + input.Length, tail, rate, strength, random, true);
            }
            return output;
        }

        // Shared streaming radio character for speech and reception-breakup noise.
        internal struct VoiceFilter
        {
            Filter high, low, high2, low2, speaker, finalLow;
            double envelope, held;
            readonly double overload, attack, release, ratio, drive, steps;
            readonly int hold;
            int phase;
            internal VoiceFilter(int rate, float intensity, float distortion)
            {
                double strength = Clamp(intensity, 0, 1);
                overload = Clamp(distortion, 0, 1);
                high = Filter.Create(480 + 220 * strength, rate, true);
                low = Filter.Create(2600 - 650 * strength, rate, false);
                high2 = Filter.Create(480 + 220 * strength, rate, true);
                low2 = Filter.Create(2600 - 650 * strength, rate, false);
                speaker = Filter.Peak(1550, rate, 6 + 4 * strength);
                finalLow = Filter.Create(3200 + 1000 * overload, rate, false);
                envelope = held = 0; phase = 0;
                hold = Math.Max(1, (int)(rate / (8000 - 2400 * overload)));
                attack = Math.Exp(-1.0 / (.001 * rate));
                release = Math.Exp(-1.0 / (.045 * rate));
                ratio = 5.0 + 5.0 * strength;
                drive = 4.0 + 5.0 * strength;
                steps = 320 - 288 * overload;
            }
            internal double Next(double sample)
            {
                if (double.IsNaN(sample) || double.IsInfinity(sample)) sample = 0;
                double filtered = speaker.Next(low2.Next(high2.Next(low.Next(high.Next(Clamp(sample, -1, 1))))));
                double level = Math.Abs(filtered);
                double coefficient = level > envelope ? attack : release;
                envelope = coefficient * envelope + (1 - coefficient) * level;
                double gain = envelope > .065 ? Math.Pow(.065 / envelope, 1 - 1 / ratio) : 1;
                double driven = filtered * gain * 3.8 * drive;
                double saturated = Math.Tanh(driven + .12) - Math.Tanh(.12);
                double clipped = Math.Sign(saturated) * Math.Min(1, Math.Max(0, (Math.Abs(saturated) - .18) * 2.8));
                saturated = saturated * (1 - overload) + clipped * overload;
                if (phase == 0) held = Math.Round(saturated * steps) / steps;
                if (++phase == hold) phase = 0;
                return finalLow.Next(held) * .56;
            }
        }

        private static void Burst(float[] output, int offset, int count, int rate, double strength, Random random, bool closing)
        {
            var high = Filter.Create(700, rate, true);
            var low = Filter.Create(3800, rate, false);
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / rate;
                double edge = Math.Sin(Math.PI * i / Math.Max(1, count - 1));
                double decay = Math.Exp(-t / (closing ? .030 : .016));
                double burst = low.Next(high.Next(random.NextDouble() * 2 - 1));
                double click = Math.Sin(2 * Math.PI * 1350 * t) * Math.Exp(-t / .0025) * .08;
                output[offset + i] = (float)Clamp((burst * (.30 + .25 * strength) * decay + click) * edge, -.9, .9);
            }
        }

        private static double Clamp(double value, double min, double max)
        {
            if (double.IsNaN(value)) return min;
            return Math.Max(min, Math.Min(max, value));
        }

        internal struct Filter
        {
            private double b0, b1, b2, a1, a2, z1, z2;
            internal static Filter Create(double cutoff, int rate, bool high)
            {
                double omega = 2 * Math.PI * Math.Min(cutoff, rate * .45) / rate;
                double cos = Math.Cos(omega), alpha = Math.Sin(omega) / (2 * .707);
                double a0 = 1 + alpha;
                double b = high ? (1 + cos) / 2 : (1 - cos) / 2;
                return new Filter { b0 = b / a0, b1 = (high ? -2 : 2) * b / a0,
                    b2 = b / a0, a1 = -2 * cos / a0, a2 = (1 - alpha) / a0 };
            }
            internal static Filter Peak(double frequency, int rate, double gainDb) { double omega=2*Math.PI*Math.Min(frequency,rate*.4)/rate; double a=Math.Pow(10,gainDb/40), alpha=Math.Sin(omega)/(2*.9), c=Math.Cos(omega), norm=1+alpha/a; return new Filter { b0=(1+alpha*a)/norm,b1=-2*c/norm,b2=(1-alpha*a)/norm,a1=-2*c/norm,a2=(1-alpha/a)/norm }; } internal double Next(double value)
            {
                double output = b0 * value + z1;
                z1 = b1 * value - a1 * output + z2;
                z2 = b2 * value - a2 * output;
                return output;
            }
        }
    }
}

