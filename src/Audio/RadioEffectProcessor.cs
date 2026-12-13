using UnityEngine;

namespace RadioChatter.Audio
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
        private readonly System.Random _noise = new System.Random();

        public RadioEffectProcessor(Config config)
        {
            _config = config;
        }

        // Capture settings on the game thread; the returned worker uses only plain data.
        // Null retains the original effect path. Bypass is marked prepared too.
        internal System.Func<RadioChatter.Speech.ClipData, RadioChatter.Speech.ClipData> CaptureWorker(
            RadioChatter.Comms.RadioRole role, RadioChatter.Comms.RadioEventType type)
        {
            if(type==RadioChatter.Comms.RadioEventType.EasterEggLossBurst)return CaptureWorkerCore(role,type,false,false);
            if(type==RadioChatter.Comms.RadioEventType.EasterEggFinalCall)return CaptureWorkerCore(role,type,false,false,true);
            bool terminal=type==RadioChatter.Comms.RadioEventType.TowerImpact||type==RadioChatter.Comms.RadioEventType.TowerNuclearPanic;
            return CaptureWorkerCore(role,type,type!=RadioChatter.Comms.RadioEventType.TowerImpact,!terminal);
        }
        internal System.Func<RadioChatter.Speech.ClipData, RadioChatter.Speech.ClipData> CaptureTerminalWorker()
        { return CaptureWorkerCore(RadioChatter.Comms.RadioRole.Game,RadioChatter.Comms.RadioEventType.GroundSupportHail,false,false); }
        private System.Func<RadioChatter.Speech.ClipData, RadioChatter.Speech.ClipData> CaptureWorkerCore(
            RadioChatter.Comms.RadioRole role, RadioChatter.Comms.RadioEventType type,bool cues,bool ambience,bool noSquelch=false)
        {
            if (_config == null || !_config.RadioEffectEnabled.Value) return clip => clip;
            if (!_config.CinematicRadioEnabled.Value) return null;
            float strength = _config.RadioCharacter.Value;
            float noise = _config.NoiseLevel.Value;
            bool squelch = !noSquelch && _config.RadioSquelchEnabled.Value;
            float distortion = _config.RadioDistortion.Value;
            float breakup = _config.RadioBreakup.Value;
            float nativeStrength = Mathf.Clamp(_config.OverlordRadioStrength.Value, 0f, 1f);
            var style = cues && _config.RadioCuesEnabled.Value
                ? RadioCueProcessor.ForSpeaker(role, type, _config.AwacsCue.Value, _config.GroundCue.Value, _config.TowerCue.Value)
                : RadioCueStyle.Off;
            bool commandCue = CommandRadioCue.IsCommand(type) && _config.RadioCuesEnabled.Value;
            if (CommandRadioCue.IsCommand(type)) style = RadioCueStyle.Off;
            float cueVolume = _config.RadioCueVolume.Value;
            bool start = _config.RadioCueAtStart.Value, end = _config.RadioCueAtEnd.Value;
            if (type == RadioChatter.Comms.RadioEventType.MissileThreat) start = false;
            if (type == RadioChatter.Comms.RadioEventType.TowerThreatReport || type == RadioChatter.Comms.RadioEventType.TowerImpact||type==RadioChatter.Comms.RadioEventType.TowerNuclearPanic) end = false;
            float bedLevel = ambience && role == RadioChatter.Comms.RadioRole.Game && (type == RadioChatter.Comms.RadioEventType.GroundSupportHail || type == RadioChatter.Comms.RadioEventType.GroundSupportLead || type == RadioChatter.Comms.RadioEventType.BrokenArrowCall)
                ? System.Math.Min(.5f, _config.GroundCombatAmbience.Value * _config.GroundCombatAmbienceBoost.Value) : 0f;
            int seed = _noise.Next();
            float tacticalBedLevel=ambience&&role==RadioChatter.Comms.RadioRole.Game&&type==RadioChatter.Comms.RadioEventType.GroundRoutineChatter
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
                    bool impact=type==RadioChatter.Comms.RadioEventType.EasterEggLossBurst;
                    samples=impact||type==RadioChatter.Comms.RadioEventType.EasterEggFinalCall
                        ? EasterEggAudio.MixPapiCrash(samples,clip.SampleRate,impact)
                        : EasterEggAudio.Mix(samples,clip.SampleRate,seed);
                }
                samples = RadioCueProcessor.Add(samples, clip.SampleRate, style, cueVolume, start, end);
                if (commandCue) samples = CommandRadioCue.Add(samples, clip.SampleRate, type, cueVolume);
                return new RadioChatter.Speech.ClipData { SampleRate = clip.SampleRate, Samples = samples };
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
                var worker = CaptureWorker(RadioChatter.Comms.RadioRole.System, RadioChatter.Comms.RadioEventType.VoiceCommandResponse);
                return worker(new RadioChatter.Speech.ClipData { Samples = samples, SampleRate = sampleRate }).Samples;
            }

            return ProcessLegacy(samples, sampleRate);
        }

        internal float[] ProcessLegacy(float[] samples, int sampleRate)
        {
            if (_config == null || !_config.RadioEffectEnabled.Value) return samples;

            float[] processed = new float[samples.Length];
            int rate = Mathf.Max(1, sampleRate);
            BiquadFilter highPass = BiquadFilter.HighPass(HighPassCutoffHz, FilterQ, rate);
            BiquadFilter lowPass = BiquadFilter.LowPass(LowPassCutoffHz, FilterQ, rate);
            float noiseLevel = Mathf.Min(Mathf.Clamp(_config.NoiseLevel.Value, 0f, 0.2f) * NoiseScale, MaxEffectiveNoise);

            for (int i = 0; i < samples.Length; i++)
            {
                float filtered = lowPass.Process(highPass.Process(samples[i]));
                float shaped = (float)System.Math.Tanh(filtered * SaturationGain) * OutputGain;

                if (noiseLevel > 0f)
                    shaped += ((float)_noise.NextDouble() * 2f - 1f) * noiseLevel;

                processed[i] = Mathf.Clamp(shaped, -1f, 1f);
            }

            return processed;
        }
    }

    /// <summary>RBJ biquad filter, direct form II transposed.</summary>
    internal struct BiquadFilter
    {
        private float _b0;
        private float _b1;
        private float _b2;
        private float _a1;
        private float _a2;
        private float _z1;
        private float _z2;

        public static BiquadFilter HighPass(float cutoffHz, float q, int sampleRate)
        {
            float cutoff = ClampCutoff(cutoffHz, sampleRate);
            float omega = 2f * Mathf.PI * cutoff / sampleRate;
            float sin = Mathf.Sin(omega);
            float cos = Mathf.Cos(omega);
            float alpha = sin / (2f * Mathf.Max(0.001f, q));

            float b0 = (1f + cos) * 0.5f;
            float b1 = -(1f + cos);
            float b2 = (1f + cos) * 0.5f;
            float a0 = 1f + alpha;
            float a1 = -2f * cos;
            float a2 = 1f - alpha;
            return FromCoefficients(b0, b1, b2, a0, a1, a2);
        }

        public static BiquadFilter LowPass(float cutoffHz, float q, int sampleRate)
        {
            float cutoff = ClampCutoff(cutoffHz, sampleRate);
            float omega = 2f * Mathf.PI * cutoff / sampleRate;
            float sin = Mathf.Sin(omega);
            float cos = Mathf.Cos(omega);
            float alpha = sin / (2f * Mathf.Max(0.001f, q));

            float b0 = (1f - cos) * 0.5f;
            float b1 = 1f - cos;
            float b2 = (1f - cos) * 0.5f;
            float a0 = 1f + alpha;
            float a1 = -2f * cos;
            float a2 = 1f - alpha;
            return FromCoefficients(b0, b1, b2, a0, a1, a2);
        }

        public float Process(float input)
        {
            float output = _b0 * input + _z1;
            _z1 = _b1 * input - _a1 * output + _z2;
            _z2 = _b2 * input - _a2 * output;
            return output;
        }

        private static BiquadFilter FromCoefficients(float b0, float b1, float b2, float a0, float a1, float a2)
        {
            float invA0 = 1f / a0;
            return new BiquadFilter
            {
                _b0 = b0 * invA0,
                _b1 = b1 * invA0,
                _b2 = b2 * invA0,
                _a1 = a1 * invA0,
                _a2 = a2 * invA0
            };
        }

        private static float ClampCutoff(float cutoffHz, int sampleRate)
        {
            float max = Mathf.Max(20f, sampleRate * 0.45f);
            return Mathf.Clamp(cutoffHz, 20f, max);
        }
    }
}
