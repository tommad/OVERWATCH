using System;
using System.Collections.Generic;
using System.Globalization;

namespace Overwatch.Speech
{
    internal static class NumberSpeech
    {
        internal static readonly string[] RadioDigits = "zero one two three four five six seven eight niner".Split(' ');
        static readonly string[] Small = "zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen".Split(' ');
        static readonly string[] Decades = "zero ten twenty thirty forty fifty sixty seventy eighty ninety".Split(' ');

        static double Circle(float angle) => float.IsNaN(angle) || float.IsInfinity(angle) ? 0 : ((double)angle % 360 + 360) % 360;
        public static string Bearing(float degrees)
        {
            string digits = ((int)Math.Round(Circle(degrees), MidpointRounding.ToEven) % 360).ToString("D3", CultureInfo.InvariantCulture);
            return string.Join(" ", Array.ConvertAll(digits.ToCharArray(), c => RadioDigits[c - '0']));
        }
        public static string HeadingRunway(float degrees)
        {
            int designator = (int)Math.Round(Circle(degrees) / 10, MidpointRounding.ToEven);
            return (designator == 0 ? 36 : designator).ToString("D2", CultureInfo.InvariantCulture);
        }
        public static string Natural(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return "unknown";
            double rounded = Math.Round(value, MidpointRounding.ToEven);
            return rounded < int.MinValue || rounded > int.MaxValue ? "unknown" : Natural((int)rounded);
        }
        public static string Natural(int value)
        {
            // Work in a wider type: negating int.MinValue in an int overflows.
            long remaining = Math.Abs((long)value);
            var words = new List<string>();
            if (value < 0) words.Add("minus");
            foreach (long scale in new long[] {1000000000, 1000000, 1000, 1})
            {
                int group = (int)(remaining / scale);
                remaining %= scale;
                if (group == 0) continue;
                if (group >= 100) { words.Add(Small[group / 100]); words.Add("hundred"); group %= 100; }
                if (group >= 20) { words.Add(Decades[group / 10]); group %= 10; }
                if (group != 0) words.Add(Small[group]);
                if (scale > 1) words.Add(scale == 1000 ? "thousand" : scale == 1000000 ? "million" : "billion");
            }
            return words.Count == 0 ? Small[0] : string.Join(" ", words);
        }
    }
}
