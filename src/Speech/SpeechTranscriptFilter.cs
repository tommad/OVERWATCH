using System.Collections.Generic;
using Overwatch.Comms;

namespace Overwatch.Speech
{
    internal static class SpeechTranscriptFilter
    {
        static readonly HashSet<string> NonSpeech = new HashSet<string>(new[] {
            "silence", "blank audio", "no audio", "no speech", "inaudible", "unintelligible", "background noise", "noise", "music"
        });
        public static bool HasWords(string transcript)
        {
            string words = SpeechText.Normalize(transcript);
            return words.Length != 0 && !NonSpeech.Contains(words);
        }
    }
}
