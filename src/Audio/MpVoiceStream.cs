using System;
using System.Collections.Generic;

namespace RadioChatter.Audio
{
    // Unity reads ahead of the audible cursor. Queue exhaustion is not playback completion.
    internal sealed class MpVoiceStream
    {
        readonly Queue<float> _samples = new Queue<float>();
        readonly Func<float, float> _filter;
        long _rendered, _lastContent;
        bool _ended;
        internal MpVoiceStream(Func<float, float> filter) { _filter = filter; }
        internal int Count { get { lock (_samples) return _samples.Count; } }
        internal void Append(float[] samples) { lock (_samples) foreach (float sample in samples) _samples.Enqueue(sample); }
        internal void Prepend(float[] samples)
        {
            lock (_samples) { var rest = _samples.ToArray(); _samples.Clear(); foreach (float x in samples) _samples.Enqueue(x); foreach (float x in rest) _samples.Enqueue(x); }
        }
        internal void End() { lock (_samples) _ended = true; }
        internal void Read(float[] data)
        {
            lock (_samples)
                for (int i = 0; i < data.Length; i++)
                {
                    bool content = _samples.Count > 0;
                    float x = content ? _samples.Dequeue() : 0;
                    _rendered++;
                    if (content) _lastContent = _rendered;
                    data[i] = _filter == null ? x : _filter(x);
                }
        }
        internal bool Finished(double playedSeconds, double outputSafetySeconds)
        {
            lock (_samples) return _ended && _samples.Count == 0 && playedSeconds >= (double)_lastContent / Comms.MpVoiceCodec.Rate + outputSafetySeconds;
        }
    }
}
