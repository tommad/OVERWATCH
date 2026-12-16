using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Overwatch.Comms
{
    internal static class SpeechText
    {
        static readonly Regex Separators = new Regex(@"[^\p{L}\p{Nd}]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        static readonly Dictionary<string,string> Numerals = CreateNumerals();
        static Dictionary<string,string> CreateNumerals()
        {
            var map = new Dictionary<string,string>(StringComparer.Ordinal);
            var names = "zero one two three four five six seven eight nine".Split(' ');
            for (int number = 0; number != names.Length; ++number) map.Add(names[number], number.ToString());
            map.Add("oh", "0"); map.Add("tree", "3"); map.Add("fife", "5"); map.Add("niner", "9");
            return map;
        }
        public static string Normalize(string value) => Separators.Replace(value ?? "", " ").Trim().ToLowerInvariant();
        public static int IndexOfWord(string text, string word, int start = 0)
        {
            if (string.IsNullOrEmpty(word) || text == null || start < 0 || start > text.Length) return -1;
            // Padding makes matching a phrase use the same boundaries as matching one word.
            int found = (" " + text + " ").IndexOf(" " + word + " ", start, StringComparison.Ordinal);
            return found;
        }
        public static string FoldForCompare(string normalized) => string.Concat(Array.ConvertAll((normalized ?? "").Split(new[]{' '}, StringSplitOptions.RemoveEmptyEntries), FoldNumberToken));
        public static string FoldNumberToken(string token) => token != null && Numerals.TryGetValue(token, out string digit) ? digit : token ?? "";
    }
}
