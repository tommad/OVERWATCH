using System;
using System.Collections.Generic;

namespace Overwatch.Audio
{
    /// <summary>Small bounded jitter window. An end marker declares a final sequence,
    /// rather than cancelling audio still in transit on the unreliable channel.</summary>
    internal sealed class MpVoiceReorderBuffer
    {
        internal const float ReorderSeconds = .24f;
        private readonly SortedDictionary<uint, byte[]> _frames = new SortedDictionary<uint, byte[]>();
        private uint _next = 1, _final, _highest;
        private float _lastAt, _gapSince = -1;
        internal bool Finished { get; private set; }
        internal int Count => _frames.Count;

        internal bool Push(MpVoiceFrame frame, float now)
        {
            if (Finished || frame == null || frame.Sequence < _next || frame.Sequence == 0 ||
                frame.Sequence > 256 || frame.Samples == null || frame.Samples.Length > Comms.MpVoiceCodec.Frame) return false;
            if (!frame.End && frame.Samples.Length == 0) return false;
            if (_final != 0 && frame.Sequence >= _final && !frame.End) return false;
            if (frame.End)
            {
                if (_final != 0 || frame.Sequence <= _highest || frame.Samples.Length != 0) return false;
                _final = frame.Sequence;
            }
            else
            {
                if (_frames.ContainsKey(frame.Sequence) || _frames.Count >= 50) return false;
                _frames.Add(frame.Sequence, frame.Samples);
                _highest = Math.Max(_highest, frame.Sequence);
            }
            _lastAt = now;
            return true;
        }

        internal void Drain(float now, int maximumFrames, Action<byte[]> consume)
        {
            if (Finished) return;
            if (_final == 0 && now - _lastAt > 1) _final = _highest + 1;
            for (int i = 0; i < maximumFrames; i++)
            {
                if (_final != 0 && _next >= _final) { Finished = true; return; }
                if (_frames.TryGetValue(_next, out var data))
                {
                    _frames.Remove(_next++); _gapSince = -1; consume(data); continue;
                }
                if (_frames.Count == 0 && _final == 0) return;
                if (_frames.Count == 0 && _final != 0 && now - _lastAt >= ReorderSeconds)
                { Finished = true; return; } // Do not play an empty, unrecoverable tail as seconds of silence.
                if (_gapSince < 0) _gapSince = now;
                if (now - _gapSince < ReorderSeconds && now - _lastAt < ReorderSeconds) return;
                // Missing data occupies its original time slot instead of compressing
                // every subsequent word and tail cue toward the start of the burst.
                var silence = new byte[Comms.MpVoiceCodec.Frame];
                for (int s = 0; s < silence.Length; s++) silence[s] = 255;
                consume(silence); _next++; _gapSince = now;
            }
        }
    }
}
