using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace RadioChatter.Speech
{
    internal sealed class PocketTtsClient
    {
        internal const string OverlordVoiceId = "__overlord_local__";
        internal const string PoolPrefix = "__radio_pool__:";
        internal static bool IsLocalVoice(string voice) => voice == OverlordVoiceId || Audio.TerminalRadioBurst.IsCameoVoice(voice) || Audio.EasterEggAudio.FinalForVoice(voice) != null || (voice != null && voice.StartsWith(PoolPrefix, StringComparison.Ordinal));
        private readonly Config _config;
        private readonly object _gate = new object();
        private readonly DecodedAudioCache _cache = new DecodedAudioCache();
        private readonly HashSet<string> _inFlight = new HashSet<string>();

        public PocketTtsClient(Config config)
        {
            _config = config;
        }

        public bool TryGetCached(string voice, string text, out ClipData clip)
        {
            string key = CacheKey(voice, text);
            lock (_gate)
                return _cache.TryGet(key, Math.Max(0,_config.CacheSize.Value),out clip);
        }

        public bool Request(string voice, string text, Action<ClipData> onSuccess, Action<string> onFailure, bool allowHolding = true)
        {
            string key = CacheKey(voice, text);
            lock (_gate)
            {
                if (_inFlight.Contains(key))
                    return false;

                _inFlight.Add(key);
            }

            Task.Run(() =>
            {
                try
                {
                    ClipData clip = PostSpeak(voice, text, allowHolding);
                    // Keep the original recording's key available after a holding response.
                    if (!clip.HoldingResponse && (!IsLocalVoice(voice) || clip.NativeRadioColor)) AddCache(key, clip);
                    onSuccess?.Invoke(clip);
                }
                catch (Exception ex)
                {
                    onFailure?.Invoke($"{ex.GetType().Name}: {ex.Message}");
                }
                finally
                {
                    lock (_gate)
                        _inFlight.Remove(key);
                }
            });

            return true;
        }

        public bool IsPrepared(string voice, string text)
        {
            if (Audio.TerminalRadioBurst.IsCameoVoice(voice)) return true;
            var final = Audio.EasterEggAudio.FinalForVoice(voice);
            if (final != null) return final.Text == text && final.Audio.Value != null;
            if (!IsLocalVoice(voice)) return false;
            string name = voice == OverlordVoiceId ? "overlord" : voice.Substring(PoolPrefix.Length);
            if (name.EndsWith("~hes", StringComparison.Ordinal)) name = name.Substring(0,name.Length-4);
            return CasComponentLibrary.Current.IsPrepared(name,text)||RecordedRadioLibrary.Current.IsPrepared(name,text);
        }

        private ClipData PostSpeak(string voice, string text, bool allowHolding)
        {
            if (Audio.TerminalRadioBurst.IsCameoVoice(voice)) return Audio.TerminalRadioBurst.CameoClip(voice == Audio.TerminalRadioBurst.PapiCameoVoice);
            var final = Audio.EasterEggAudio.FinalForVoice(voice);
            if (final != null)
            {
                if (final.Text == text && final.Audio.Value != null) return final.Audio.Value;
                throw new InvalidDataException("Missing recorded cameo final call");
            }
            if (IsLocalVoice(voice))
            {
                string name = voice == OverlordVoiceId ? "overlord" : voice.Substring(PoolPrefix.Length);
                bool hesitant = name.EndsWith("~hes", StringComparison.Ordinal);
                if (hesitant) name = name.Substring(0, name.Length - 4);
                try
                {
                    if(CasComponentLibrary.Current.TryRead(name,text,out ClipData composed))return composed;
                    if (RecordedRadioLibrary.Current.TryRead(name,text,out ClipData recorded)) return recorded;
                    int selection=name.IndexOf("~take-",StringComparison.Ordinal);
                    if(selection>=0){name=name.Substring(0,selection);if(RecordedRadioLibrary.Current.TryRead(name,text,out ClipData sameActor))return sameActor;}
                    throw new InvalidDataException("No matching recorded transmission");
                }
                catch (Exception ex)
                {
                    string detail = (ex.Message ?? ex.GetType().Name).Replace("\0", "").Trim();
                    if (detail.Length > 220) detail = detail.Substring(0,220);
                    var holdingSlots=new Dictionary<string,string>{{"callsign",_config.EffectivePlayerCallsign},{"awacs",_config.AwacsCallsign.Value}};
                    if (allowHolding && RecordedRadioLibrary.Current.TryPick(name, "recovery_hold", holdingSlots, out var holding) &&
                        RecordedRadioLibrary.Current.TryRead(name, holding.Text, out var recovered))
                    {
                        recovered.HoldingResponse = true;
                        recovered.SpokenText = holding.Text;
                        Plugin.Log?.LogWarning($"Assigned radio voice {name} unavailable: {detail}. Playing and captioning same-speaker holding response: {holding.Text} Original unspoken reply: {text}");
                        return recovered;
                    }
                    Plugin.Log?.LogWarning($"Assigned radio voice {name} unavailable: {detail}. Keeping speaker identity; subtitle only.");
                    throw new InvalidOperationException("Assigned radio voice unavailable; no substitute speaker", ex);
                }
            }
            throw new InvalidDataException("No recorded speaker assigned");
        }

        private void AddCache(string key, ClipData clip)
        {
            int max = Math.Max(0, _config.CacheSize.Value);
            if (max == 0)
                return;

            lock (_gate)
            {
                _cache.Add(key,clip,max);
            }
        }

        private string CacheKey(string voice, string text)
        {
            if (IsLocalVoice(voice)) return voice + "\n" + "\ncas:" + CasComponentLibrary.Enabled + "\n" + text;
            return voice + "\n" + text;
        }
    }

    internal sealed class ClipData
    {
        internal float GroundCombatLevel;
        internal bool EasterMusic;
        internal int LawnmowerMusicOffsetMs=-1;
        public bool HoldingResponse;
        public string SpokenText;
        public bool NativeRadioColor;
        public int SampleRate;
        public float[] Samples;
    }

    internal static class WavParser
    {
        public static ClipData Parse(byte[] wav)
        {
            if(wav!=null&&wav.Length>=4&&wav[0]==79&&wav[1]==103&&wav[2]==103&&wav[3]==83)return VorbisAudio.Read(wav);
            using (BinaryReader reader = new BinaryReader(new MemoryStream(wav)))
            {
                if (ReadFourCc(reader) != "RIFF")
                    throw new InvalidDataException("Missing RIFF header");

                reader.ReadInt32();
                if (ReadFourCc(reader) != "WAVE")
                    throw new InvalidDataException("Missing WAVE header");

                short audioFormat = 0;
                short channels = 0;
                int sampleRate = 0;
                short bitsPerSample = 0;
                byte[] data = null;

                while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length)
                {
                    string chunk = ReadFourCc(reader);
                    int size = reader.ReadInt32();
                    long next = reader.BaseStream.Position + size + (size & 1);

                    if (chunk == "fmt ")
                    {
                        audioFormat = reader.ReadInt16();
                        channels = reader.ReadInt16();
                        sampleRate = reader.ReadInt32();
                        reader.ReadInt32();
                        reader.ReadInt16();
                        bitsPerSample = reader.ReadInt16();
                    }
                    else if (chunk == "data")
                    {
                        data = reader.ReadBytes(size);
                    }

                    reader.BaseStream.Position = Math.Min(next, reader.BaseStream.Length);
                }

                if (data == null || channels <= 0 || sampleRate <= 0)
                    throw new InvalidDataException("Incomplete WAV data");

                if (audioFormat != 1 || bitsPerSample != 16)
                    throw new InvalidDataException($"Unsupported WAV format {audioFormat}/{bitsPerSample}");

                int bytesPerSample = bitsPerSample / 8;
                int frameCount = data.Length / (bytesPerSample * channels);
                float[] samples = new float[frameCount];

                for (int frame = 0; frame < frameCount; frame++)
                {
                    int frameOffset = frame * bytesPerSample * channels;
                    int sum = 0;
                    for (int channel = 0; channel < channels; channel++)
                    {
                        int offset = frameOffset + channel * bytesPerSample;
                        short value = (short)(data[offset] | (data[offset + 1] << 8));
                        sum += value;
                    }

                    samples[frame] = (sum / (float)channels) / 32768f;
                }

                return new ClipData { SampleRate = sampleRate, Samples = samples };
            }
        }

        private static string ReadFourCc(BinaryReader reader)
        {
            return Encoding.ASCII.GetString(reader.ReadBytes(4));
        }
    }
}

