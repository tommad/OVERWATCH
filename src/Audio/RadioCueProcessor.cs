using System;
using System.IO;
using RadioChatter.Comms;
using RadioChatter.Speech;

namespace RadioChatter.Audio
{
    internal enum RadioCueStyle { Off, Prc, Mbitr, TowerBeep }

    internal static class RadioCueProcessor
    {
        private static readonly Lazy<ClipData> PrcDouble = new Lazy<ClipData>(() => Load("PrcDouble"));
        private static readonly Lazy<ClipData> PrcSingle = new Lazy<ClipData>(() => Load("PrcSingle"));
        private static readonly Lazy<ClipData> MbitrDouble = new Lazy<ClipData>(() => Load("MbitrDouble"));
        private static readonly Lazy<ClipData> MbitrSingle = new Lazy<ClipData>(() => Load("MbitrSingle"));

        internal static RadioCueStyle ForSpeaker(RadioRole role, RadioEventType type,
            RadioCueStyle awacs, RadioCueStyle ground, RadioCueStyle tower)
        {
            // Identify the speaker, not the unit being discussed by AWACS.
            if (role == RadioRole.Awacs) return awacs;
            if (role == RadioRole.Tower) return tower;
            if(type==RadioEventType.FriendlyFireGround)return ground;
            if(FriendlyFireTypes.Speech(type))return awacs;
            if (role == RadioRole.Game && (type == RadioEventType.EasterEggChatter || type == RadioEventType.EasterEggControl ||
                type == RadioEventType.EasterEggEvent || type == RadioEventType.EasterEggEmergency || type == RadioEventType.EasterEggIntro)) return awacs;
            if(role==RadioRole.Game&&(type==RadioEventType.NavalSupportAcknowledged||type==RadioEventType.NavalContact||type==RadioEventType.NavalRequest||type==RadioEventType.NavalReply||type==RadioEventType.NavalWarning||type==RadioEventType.NavalBrace||type==RadioEventType.NavalDamage||type==RadioEventType.NavalSinking||type==RadioEventType.NavalIntercom||type==RadioEventType.FriendlyPilotRtb))return awacs;
            if (role == RadioRole.Game && (type == RadioEventType.BrokenArrowCall || type == RadioEventType.GroundRoutineChatter || type == RadioEventType.GroundSupportLead || type == RadioEventType.GroundSupportHail ||
                type == RadioEventType.GroundSupportAcknowledged || type == RadioEventType.GroundSupportCompleted ||
                type == RadioEventType.GroundSupportDeclined || type == RadioEventType.PostEngagementReport)) return ground;
            if (role == RadioRole.Game && (type == RadioEventType.BattlefieldChatter ||
                type == RadioEventType.FriendlyWeaponCall || type == RadioEventType.FriendlyDefensiveCall || type == RadioEventType.FriendlyPilotEvent)) return awacs;
            // Unidentified scripted game traffic has no reliable speaker category.
            return RadioCueStyle.Off;
        }

        internal static void MatchPreviewLevel(float[] samples, int rate, bool squelch)
        {
            int first = squelch ? (int)(rate * .045) : 0;
            int last = samples.Length - (squelch ? (int)(rate * .110) : 0);
            if (last <= first) return;
            double sum = 0, peak = 0;
            for (int i = 0; i < samples.Length; i++) peak = Math.Max(peak, Math.Abs(samples[i]));
            for (int i = first; i < last; i++) sum += (double)samples[i] * samples[i];
            double gain = Math.Min(.1 / Math.Max(1e-9, Math.Sqrt(sum / (last - first))), .92 / Math.Max(1e-9, peak));
            for (int i = 0; i < samples.Length; i++) samples[i] *= (float)gain;
        }

        internal static float[] Add(float[] speech, int rate, RadioCueStyle style, float volume, bool start, bool end)
        {
            if (speech == null || speech.Length == 0 || style == RadioCueStyle.Off || volume <= 0 || (!start && !end)) return speech;
            float[] lead = null, tail = null;
            if (style == RadioCueStyle.Prc)
            {
                if (start) lead = Resample(PrcDouble.Value, rate);
                if (end) tail = Resample(PrcSingle.Value, rate);
            }
            else if (style == RadioCueStyle.Mbitr)
            {
                if (start) lead = Resample(MbitrDouble.Value, rate);
                if (end) tail = Resample(MbitrSingle.Value, rate);
            }
            else if (style == RadioCueStyle.TowerBeep && end) tail = Beep(rate);
            if (lead == null && tail == null) return speech;
            int gap = (int)(rate * .025);
            int prefix = lead == null ? 0 : checked(lead.Length + gap);
            int suffix = tail == null ? 0 : checked(tail.Length + gap);
            var output = new float[checked(prefix + speech.Length + suffix)];
            Array.Copy(speech, 0, output, prefix, speech.Length);
            double sum = 0;
            foreach (float sample in speech) sum += (double)sample * sample;
            if (sum / speech.Length < 1e-12) return speech;
            double target = Math.Sqrt(sum / speech.Length) * Math.Max(0, Math.Min(1, volume));
            if (lead != null) CopyCue(lead, output, 0, target);
            if (tail != null) CopyCue(tail, output, prefix + speech.Length + gap, target);
            return output;
        }

        // Live player radio uses the same recorded cue assets as recorded dialogue.
        internal static float[] Edge(int rate, RadioCueStyle style, float volume, bool start)
        {
            if (style == RadioCueStyle.Off || volume <= 0) return new float[0];
            float[] cue = style == RadioCueStyle.Prc ? Resample(start ? PrcDouble.Value : PrcSingle.Value, rate)
                : style == RadioCueStyle.Mbitr ? Resample(start ? MbitrDouble.Value : MbitrSingle.Value, rate)
                : !start ? Beep(rate) : null;
            if (cue == null) return new float[0];
            int gap = (int)(rate * .025);
            var output = new float[cue.Length + gap];
            CopyCue(cue, output, start ? 0 : gap, .1 * Math.Max(0, Math.Min(1, volume)));
            return output;
        }

        private static void CopyCue(float[] cue, float[] output, int offset, double target)
        {
            double sum = 0, peak = 0;
            foreach (float sample in cue) { sum += (double)sample * sample; peak = Math.Max(peak, Math.Abs(sample)); }
            double gain = Math.Min(target / Math.Max(1e-9, Math.Sqrt(sum / cue.Length)), .3 / Math.Max(1e-9, peak));
            for (int i = 0; i < cue.Length; i++) output[offset + i] = (float)(cue[i] * gain);
        }

        private static float[] Resample(ClipData clip, int rate)
        {
            int count = Math.Max(1, (int)Math.Round((double)clip.Samples.Length * rate / clip.SampleRate));
            var output = new float[count];
            for (int i = 0; i < count; i++)
            {
                double position = (double)i * clip.SampleRate / rate;
                int a = Math.Min((int)position, clip.Samples.Length - 1), b = Math.Min(a + 1, clip.Samples.Length - 1);
                output[i] = (float)(clip.Samples[a] + (clip.Samples[b] - clip.Samples[a]) * (position - a));
            }
            return output;
        }

        private static float[] Beep(int rate)
        {
            var output = new float[(int)(rate * .050)];
            int fade = Math.Max(1, (int)(rate * .003));
            for (int i = 0; i < output.Length; i++)
            {
                double edge = Math.Min(1, Math.Min((double)i / fade, (double)(output.Length - 1 - i) / fade));
                output[i] = (float)(Math.Sin(2 * Math.PI * 1550 * i / rate) * edge);
            }
            return output;
        }

        private static ClipData Load(string name)
        {
            using (Stream stream = typeof(RadioCueProcessor).Assembly.GetManifestResourceStream("RadioChatter.Audio.Cues." + name + ".wav"))
            {
                if (stream == null) throw new InvalidDataException("Missing radio cue: " + name);
                using (var copy = new MemoryStream()) { stream.CopyTo(copy); return WavParser.Parse(copy.ToArray()); }
            }
        }
    }
}
