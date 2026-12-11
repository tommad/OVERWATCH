using System.Collections.Generic;
namespace RadioChatter.Speech
{
    internal static class RadioSpeechChunks
    {
        internal static List<string> Split(string text)
        {
            var result = new List<string>();
            string remaining = text.Trim();
            while (remaining.Length > 220)
            {
                int end = remaining.LastIndexOfAny(new[] {'.','!','?'}, 199, 160);
                if (end >= 40) end++;
                else end = remaining.LastIndexOf(' ', 199);
                if (end < 1) end = 200;
                result.Add(remaining.Substring(0,end).Trim());
                remaining = remaining.Substring(end).TrimStart();
            }
            if (remaining.Length > 0) result.Add(remaining);
            return result;
        }
    }
}
