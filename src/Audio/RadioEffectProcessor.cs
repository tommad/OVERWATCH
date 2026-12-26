using UnityEngine;

namespace Overwatch.Audio
{
    /// <summary>Offline radio-effect DSP applied to TTS samples before they become an
    /// AudioClip: band-pass, soft saturation, low-level noise.</summary>
    internal sealed class RadioEffectProcessor
    {
        private const float HighPassCutoffHz = 450f;
        private const float LowPassCutoffHz = 2600f;
        private const float FilterQ = 0.707f;
        private const float SaturationGain = 1.85f;
        private const float OutputGain = 1.15f;
        private const float NoiseScale = 0.18f;
        private const float MaxEffectiveNoise = 0.008f;

        private readonly Config _config;
        private static int NoiseSeed = System.Environment.TickCount;

        public RadioEffectProcessor(Config config)
        {
            _config = config;
        }

        // Capture settings on the game thread; the returned worker uses only plain data.
        // Null retains the original effect path. Bypass is marked prepared too.
        internal System.Func<Overwatch.Speech.ClipData, Overwatch.Speech.ClipData> CaptureWorker(
            Overwatch.Comms.RadioRole role, Overwatch.Comms.RadioEventType type)
        {
            if(type==Overwatch.Comms.RadioEventType.EasterEggLossBurst)return CaptureWorkerCore(role,type,false,false);
            if(type==Overwatch.Comms.RadioEventType.EasterEggFinalCall)return CaptureWorkerCore(role,type,false,false,true);
            bool terminal=type==Overwatch.Comms.RadioEventType.TowerImpact||type==Overwatch.Comms.RadioEventType.TowerNuclearPanic;
            return CaptureWorkerCore(role,type,type!=Overwatch.Comms.RadioEventType.TowerImpact,!terminal);
        }
        internal System.Func<Overwatch.Speech.ClipData, Overwatch.Speech.ClipData> CaptureTerminalWorker()
        { return CaptureWorkerCore(Overwatch.Comms.RadioRole.Game,Overwatch.Comms.RadioEventType.GroundSupportHail,false,false); }
        private System.Func<Overwatch.Speech.ClipData, Overwatch.Speech.ClipData> CaptureWorkerCore(
            Overwatch.Comms.RadioRole role, Overwatch.Comms.RadioEventType type,bool cues,bool ambience,bool noSquelch=false)
        {
            if (_config == null || !_config.RadioEffectEnabled.Value) return clip => clip;
            if (!_config.CinematicRadioEnabled.Value) return null;
            float strength = _config.RadioCharacter.Value;
            float noise = _config.NoiseLevel.Value;
            bool squelch = !noSquelch && _config.RadioSquelchEnabled.Value;
            float distortion = _config.RadioDistortion.Value;
            float breakup = _config.RadioBreakup.Value;
            float nativeStrength = Mathf.Clamp(_config.RecordedRadioStrength.Value, 0f, 1f);
            var style = cues && _config.RadioCuesEnabled.Value
                ? RadioCueProcessor.ForSpeaker(role, type, _config.AwacsCue.Value, _config.GroundCue.Value, _config.TowerCue.Value)
                : RadioCueStyle.Off;
            bool commandCue = CommandRadioCue.IsCommand(type) && _config.RadioCuesEnabled.Value;
            if (CommandRadioCue.IsCommand(type)) style = RadioCueStyle.Off;
            float cueVolume = _config.RadioCueVolume.Value;
            bool start = _config.RadioCueAtStart.Value, end = _config.RadioCueAtEnd.Value;
            if (type == Overwatch.Comms.RadioEventType.MissileThreat) start = false;
            if (type == Overwatch.Comms.RadioEventType.TowerThreatReport || type == Overwatch.Comms.RadioEventType.TowerImpact||type==Overwatch.Comms.RadioEventType.TowerNuclearPanic) end = false;
            float bedLevel = ambience && role == Overwatch.Comms.RadioRole.Game && (type == Overwatch.Comms.RadioEventType.GroundSupportHail || type == Overwatch.Comms.RadioEventType.GroundSupportLead || type == Overwatch.Comms.RadioEventType.BrokenArrowCall)
                ? System.Math.Min(.5f, _config.GroundCombatAmbience.Value * _config.GroundCombatAmbienceBoost.Value) : 0f;
            int seed = System.Threading.Interlocked.Increment(ref NoiseSeed);
            float tacticalBedLevel=ambience&&role==Overwatch.Comms.RadioRole.Game&&type==Overwatch.Comms.RadioEventType.GroundRoutineChatter
                ? System.Math.Min(.5f,_config.GroundCombatAmbience.Value*_config.GroundCombatAmbienceBoost.Value):0f;
            bool easterMusic=_config.EasterEggMusic.Value;
            bool lawnmowerMusic=_config.LawnmowerMusic.Value;
            return clip => {
                var raw = GroundCombatBed.Mix(clip.Samples, clip.SampleRate, seed, System.Math.Max(bedLevel,tacticalBedLevel*clip.GroundCombatLevel));
                if(lawnmowerMusic&&clip.LawnmowerMusicOffsetMs>=0)raw=EasterEggAudio.MixLawnmower(raw,clip.SampleRate,clip.LawnmowerMusicOffsetMs);
                bool processVoice = !clip.NativeRadioColor || nativeStrength > 0;
                var samples = processVoice
                    ? CombatRadioDsp.Process(raw, clip.SampleRate, strength, noise, squelch, seed, distortion)
                    : (float[])raw.Clone();
                if (clip.NativeRadioColor && nativeStrength > 0 && nativeStrength < 1)
                {
                    int leading = squelch ? (int)(clip.SampleRate * .045) : 0;
                    for (int i = 0; i < samples.Length; i++)
                    {
                        int dryIndex = i - leading;
                        float dry = dryIndex >= 0 && dryIndex < raw.Length ? raw[dryIndex] : 0;
                        samples[i] = dry * (1 - nativeStrength) + samples[i] * nativeStrength;
                    }
                }
                if (processVoice) samples = WeakSignalDsp.Process(samples, clip.SampleRate,
                    System.Math.Min(breakup, .35f) * (clip.NativeRadioColor ? nativeStrength : 1), seed ^ 0x59);
                RadioCueProcessor.MatchPreviewLevel(samples, clip.SampleRate, processVoice && squelch);
                if(easterMusic&&clip.EasterMusic)
                {
                    bool impact=type==Overwatch.Comms.RadioEventType.EasterEggLossBurst;
                    samples=impact||type==Overwatch.Comms.RadioEventType.EasterEggFinalCall
                        ? EasterEggAudio.MixPapiCrash(samples,clip.SampleRate,impact)
                        : EasterEggAudio.Mix(samples,clip.SampleRate,seed);
                }
                samples = RadioCueProcessor.Add(samples, clip.SampleRate, style, cueVolume, start, end);
                if (commandCue) samples = CommandRadioCue.Add(samples, clip.SampleRate, type, cueVolume);
                return new Overwatch.Speech.ClipData { SampleRate = clip.SampleRate, Samples = samples };
            };
        }

        /// <summary>Returns the processed samples, or the input array unchanged when the
        /// effect is disabled.</summary>
        public float[] Process(float[] samples, int sampleRate)
        {
            if (_config == null || !_config.RadioEffectEnabled.Value)
                return samples;

            if (_config.CinematicRadioEnabled.Value)
            {
                var worker = CaptureWorker(Overwatch.Comms.RadioRole.System, Overwatch.Comms.RadioEventType.VoiceCommandResponse);
                return worker(new Overwatch.Speech.ClipData { Samples = samples, SampleRate = sampleRate }).Samples;
            }

            return ProcessLegacy(samples, sampleRate);
        }

        internal float[] ProcessLegacy(float[] samples,int sampleRate)
        {
            if(_config?.RadioEffectEnabled.Value!=true||samples==null)return samples;
            var high=BiquadFilter.HighPass(HighPassCutoffHz,FilterQ,Mathf.Max(1,sampleRate));
            var low=BiquadFilter.LowPass(LowPassCutoffHz,FilterQ,Mathf.Max(1,sampleRate));
            double noise=System.Math.Min(MaxEffectiveNoise,System.Math.Max(0,System.Math.Min(.2,_config.NoiseLevel.Value))*NoiseScale);
            var generator=new System.Random(System.Threading.Interlocked.Increment(ref NoiseSeed));
            var result=new float[samples.Length];
            for(int position=0;position<result.Length;++position)
            {
                double band=low.Process(high.Process(samples[position]));
                double colored=System.Math.Tanh(band*SaturationGain)*OutputGain+(generator.NextDouble()*2-1)*noise;
                result[position]=(float)System.Math.Max(-1,System.Math.Min(1,colored));
            }
            return result;
        }
    }


    // Two-pole Butterworth-style sections using the bilinear transform.
    // Filter equations are standard DSP; state and coefficient handling are owned here.
    internal struct BiquadFilter
    {
        double feed0,feed1,feed2,feedback1,feedback2,x1,x2,y1,y2;
        static BiquadFilter Design(float cutoff,float q,int rate,bool high)
        {
            if(rate<=0)throw new System.ArgumentOutOfRangeException(nameof(rate));
            double frequency=System.Math.Max(1,System.Math.Min(cutoff,rate*.45));
            double k=System.Math.Tan(System.Math.PI*frequency/rate),quality=System.Math.Max(.001,q);
            double scale=1/(1+k/quality+k*k);
            double numerator=high?scale:k*k*scale;
            return new BiquadFilter {feed0=numerator,feed1=(high?-2:2)*numerator,feed2=numerator,feedback1=2*(k*k-1)*scale,feedback2=(1-k/quality+k*k)*scale};
        }
        public static BiquadFilter HighPass(float cutoffHz,float q,int sampleRate)=>Design(cutoffHz,q,sampleRate,true);
        public static BiquadFilter LowPass(float cutoffHz,float q,int sampleRate)=>Design(cutoffHz,q,sampleRate,false);
        public float Process(float input)
        {
            double signal=float.IsNaN(input)||float.IsInfinity(input)?0:input;
            double result=feed0*signal+feed1*x1+feed2*x2-feedback1*y1-feedback2*y2;
            x2=x1;x1=signal;y2=y1;y1=result;
            return (float)result;
        }
    }
}
