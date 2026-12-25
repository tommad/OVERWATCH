using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Audio;

namespace Overwatch.Audio
{
    // Gain is relative to the user's current music level. No changes to saved game settings.
    internal sealed class RadioMusicEnvelope
    {
        private float _mix, _hold, _original, _written;
        private bool _owns;
        internal bool Active => _mix > 0;

        internal float Step(float currentDb, bool speaking, float level, float seconds)
        {
            if (!_owns || Math.Abs(currentDb - _written) > .001f) _original = currentDb;
            seconds = Math.Max(0, Math.Min(.2f, seconds));
            if (speaking) _hold = .25f;
            else _hold = Math.Max(0, _hold - seconds);
            _mix = speaking || _hold > 0
                ? Math.Min(1, _mix + seconds / .09f)
                : Math.Max(0, _mix - seconds / .55f);
            float gain = 1 - _mix * (1 - Math.Max(0, Math.Min(1, level)));
            _written = _mix <= 0 ? _original : Math.Min(_original,
                Math.Max(-80f, _original + (float)(20 * Math.Log10(Math.Max(.0001f, gain)))));
            _owns = Active;
            return _written;
        }

        internal float Restore(float currentDb)
        {
            float value = _owns && Math.Abs(currentDb - _written) <= .001f ? _original : currentDb;
            _mix = _hold = 0;
            _owns = false;
            return value;
        }
    }

    [HarmonyPatch(typeof(DynamicMusic), "Update")]
    internal static class DynamicRadioMix
    {
        private static readonly RadioMusicEnvelope Envelope = new RadioMusicEnvelope();
        private static int _playingFrame = -1;
        private static AudioMixer _mixer;
        private static bool _warned;

        // Observe existing layers after the game processes its own fades. Never change
        // the sources' volume fields, which the game reads back on the next frame.
        private static void Postfix(bool ___playing, Dictionary<AudioClip, AudioSource> ___sources)
        {
            if (!___playing || ___sources == null) return;
            foreach (var source in ___sources.Values)
            {
                if (source != null && !source.mute && source.isPlaying && source.volume > 0)
                {
                    _playingFrame = Time.frameCount;
                    break;
                }
            }
        }

        internal static void Tick(bool speaking, float level)
        {
            if (_playingFrame != Time.frameCount || level >= 1f || AudioListener.pause || Time.timeScale <= .0001f)
            {
                Restore();
                return;
            }
            if (!speaking && !Envelope.Active) return;
            var sound = SoundManager.i;
            var group = sound == null ? null : sound.MusicMixer;
            var mixer = group == null ? null : group.audioMixer;
            if (_mixer != mixer) Restore();
            if (mixer == null || !mixer.GetFloat(AudioMixerVolume.Music, out float db)) return;
            _mixer = mixer;
            float target = Envelope.Step(db, speaking, level, Time.unscaledDeltaTime);
            if (target != db && !mixer.SetFloat(AudioMixerVolume.Music, target))
            {
                Restore();
                if (!_warned) Plugin.Log?.LogWarning("Game music mixer is unavailable for radio ducking.");
                _warned = true;
            }
            if (!Envelope.Active) _mixer = null;
        }

        internal static void Restore()
        {
            if (_mixer != null && _mixer.GetFloat(AudioMixerVolume.Music, out float db))
            {
                float normal = Envelope.Restore(db);
                if (normal != db) _mixer.SetFloat(AudioMixerVolume.Music, normal);
            }
            else if (Envelope.Active) Envelope.Restore(0);
            _mixer = null;
        }
    }
}
