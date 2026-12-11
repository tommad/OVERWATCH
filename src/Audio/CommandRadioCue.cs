using System;
using System.IO;
using RadioChatter.Comms;
using RadioChatter.Speech;
namespace RadioChatter.Audio
{
    internal static class CommandRadioCue
    {
        static readonly Lazy<ClipData> Steady = new Lazy<ClipData>(() => Load("CommandSteady"));
        static readonly Lazy<ClipData> Nuclear = new Lazy<ClipData>(() => Load("CommandNuclear"));
        internal static bool IsCommand(RadioEventType type) => type == RadioEventType.CommandAuthorization || type == RadioEventType.CommandMission || type == RadioEventType.FriendlyFireCommand;
        static ClipData Load(string name)
        {
            using (var stream = typeof(CommandRadioCue).Assembly.GetManifestResourceStream("RadioChatter.Audio.Cues." + name + ".wav"))
            {
                if (stream == null) throw new InvalidDataException("Missing approved Command tone: " + name);
                using (var copy = new MemoryStream()) { stream.CopyTo(copy); return WavParser.Parse(copy.ToArray()); }
            }
        }
        internal static float[] Add(float[] speech, int rate, RadioEventType type, float volume)
        {
            if (!IsCommand(type) || speech == null || speech.Length == 0 || volume <= 0) return speech;
            var tone = (type == RadioEventType.CommandAuthorization ? Nuclear : Steady).Value;
            int length = (int)Math.Round((double)tone.Samples.Length * rate / tone.SampleRate), gap = (int)(rate * .14);
            var output = new float[length + gap + speech.Length];
            double sum = 0, peak = 0;
            foreach (float v in tone.Samples) { sum += (double)v * v; peak = Math.Max(peak, Math.Abs(v)); }
            double gain = Math.Min(.85 / Math.Max(.001, peak), .32 * Math.Min(1, volume) / Math.Max(.001, Math.Sqrt(sum / tone.Samples.Length)));
            int fade = Math.Max(1, (int)(rate * .004));
            for (int i = 0; i < length; i++)
            {
                double position = (double)i * tone.SampleRate / rate;
                int a = Math.Min((int)position, tone.Samples.Length - 1), b = Math.Min(a + 1, tone.Samples.Length - 1);
                double edge = Math.Min(1, Math.Min((double)i / fade, (double)(length - 1 - i) / fade));
                output[i] = (float)((tone.Samples[a] + (tone.Samples[b] - tone.Samples[a]) * (position - a)) * gain * edge);
            }
            Array.Copy(speech, 0, output, length + gap, speech.Length);
            return output;
        }
    }
}
