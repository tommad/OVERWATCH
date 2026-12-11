using System;

namespace RadioChatter.Audio
{
    // Pure sample processing: no Unity calls, no model inference, and no cache mutation.
    internal static class CinematicRadioDsp
    {
        internal static float[] Process(float[] input, int rate, float intensity, float noiseLevel, bool squelch, int seed)
        {
            if (input == null || input.Length == 0) return input;
            if (rate < 1000) throw new ArgumentOutOfRangeException(nameof(rate));
            double strength = Clamp(intensity, 0, 1);
            double hiss = Clamp(noiseLevel, 0, .2) * (.12 + .18 * strength);
            int lead = squelch ? (int)(rate * .045) : 0;
            int tail = squelch ? (int)(rate * .110) : 0;
            var output = new float[checked(input.Length + lead + tail)];
            var random = new Random(seed);
            var high = Filter.Create(300 + 250 * strength, rate, true);
            var low = Filter.Create(3200 - 1000 * strength, rate, false);
            var noiseHigh = Filter.Create(600, rate, true);
            var noiseLow = Filter.Create(3500, rate, false);
            double envelope = 0;
            double attack = Math.Exp(-1.0 / (.004 * rate));
            double release = Math.Exp(-1.0 / (.075 * rate));
            double ratio = 2.0 + 2.0 * strength;
            double drive = 1.1 + 1.4 * strength;
            double normalization = Math.Tanh(drive);
            int fade = Math.Min((int)(rate * .004), input.Length / 2);

            for (int i = 0; i < input.Length; i++)
            {
                double sample = input[i];
                if (double.IsNaN(sample) || double.IsInfinity(sample)) sample = 0;
                double filtered = low.Next(high.Next(Clamp(sample, -1, 1)));
                double level = Math.Abs(filtered);
                double coefficient = level > envelope ? attack : release;
                envelope = coefficient * envelope + (1 - coefficient) * level;
                // Soft gain control raises the average speech level without hard clipping.
                double gain = envelope > .12 ? Math.Pow(.12 / envelope, 1 - 1 / ratio) : 1;
                double voice = Math.Tanh(filtered * gain * 1.65 * drive) / normalization * .74;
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
                output[offset + i] = (float)Clamp((burst * (.10 + .10 * strength) * decay + click) * edge, -.9, .9);
            }
        }

        private static double Clamp(double value, double min, double max)
        {
            if (double.IsNaN(value)) return min;
            return Math.Max(min, Math.Min(max, value));
        }

        private struct Filter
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
            internal double Next(double value)
            {
                double output = b0 * value + z1;
                z1 = b1 * value - a1 * output + z2;
                z2 = b2 * value - a2 * output;
                return output;
            }
        }
    }
}
