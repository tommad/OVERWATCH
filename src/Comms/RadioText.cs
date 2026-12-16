using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Overwatch.Game;
using Overwatch.Speech;

namespace Overwatch.Comms
{
    internal static class RadioText
    {
        static readonly Regex Markup = new Regex(@"<[^>]*>", RegexOptions.Compiled);
        static readonly Regex Spaces = new Regex(@"\s+", RegexOptions.Compiled);
        static readonly Regex Designator = new Regex(@"^(?:runway\s*|rwy\s*)?(?<prefix>[LRC])?\s*(?<number>\d{1,2})\s*(?<side>left|right|center|centre|[LRC])?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Compact = new Regex(@"(?<![\w.])(?<n>\d[\d,.]*)\s*(?<u>m/s|mps|ft|m)(?![\w/])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static string StripRichTextAndCollapseWhitespace(string text) => Spaces.Replace(Markup.Replace(text ?? "", ""), " ").Trim();
        public static int CountWords(string text) => string.IsNullOrWhiteSpace(text) ? 0 : Regex.Matches(text, @"\S+").Count;
        public static string SpellDigits(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            var words = value.Select(c => c >= '0' && c <= '9' ? NumberSpeech.RadioDigits[c-'0'] : char.ToUpperInvariant(c) == 'L' ? "left" : char.ToUpperInvariant(c) == 'R' ? "right" : char.ToUpperInvariant(c) == 'C' ? "center" : "").Where(w => w.Length > 0).ToArray();
            return words.Length > 0 ? string.Join(" ", words) : value;
        }
        public static string FormatRange(float meters, UnitsSystem units)
        {
            int amount = Math.Max(1, (int)Math.Round(meters / (units == UnitsSystem.Imperial ? 1852d : 1000d)));
            return NumberSpeech.Natural(amount) + (amount >= 10 ? " " + SpellDigits(amount.ToString(CultureInfo.InvariantCulture)) : "") + (units == UnitsSystem.Imperial ? " nautical" : " kilometers");
        }
        public static string FormatAltitude(float meters, UnitsSystem units) => units == UnitsSystem.Imperial
            ? "angels " + NumberSpeech.Natural(Math.Max(1, meters * .00328084f))
            : "altitude " + NumberSpeech.Natural(Math.Max(0, (int)Math.Round(meters / 100d) * 100)) + " meters";
        public static string SpeakRunway(string name)
        {
            string clean = StripRichTextAndCollapseWhitespace(name);
            clean = Regex.Replace(clean, @"\s+short$", "", RegexOptions.IgnoreCase);
            Match parsed = Designator.Match(clean);
            if (!parsed.Success) return clean.Any(char.IsDigit) ? "" : Regex.Replace(clean, @"^(runway|rwy)\s+", "", RegexOptions.IgnoreCase);
            if (!int.TryParse(parsed.Groups["number"].Value, out int number) || number < 1 || number > 36) return "";
            string before = parsed.Groups["prefix"].Value.ToUpperInvariant();
            string after = parsed.Groups["side"].Value.ToUpperInvariant();
            if (before.Length > 0 && after.Length > 0 && before[0] != after[0]) return "";
            string side = after.Length > 0 ? after.Substring(0,1) : before;
            return SpellDigits(parsed.Groups["number"].Value) + (side.Length == 0 ? "" : " " + SpellDigits(side));
        }
        internal static string RunwayReference(string name)
        {
            string spoken = SpeakRunway(name);
            return spoken.Length == 0 ? "" : (name.Any(char.IsDigit) ? Regex.IsMatch(name, @"\s+short$", RegexOptions.IgnoreCase) ? "short runway " : "runway " : "") + spoken;
        }
        public static string FormatRunway(AirbaseInfo home)
        {
            string reference = RunwayReference(home.RunwayName ?? "");
            if (reference.Length == 0 && !float.IsNaN(home.RunwayHeadingDeg)) reference = "runway " + SpellDigits(NumberSpeech.HeadingRunway(home.RunwayHeadingDeg));
            return reference.Length == 0 ? "" : " " + reference;
        }
        public static string ExtractRunwayName(string text)
        {
            Match match = Regex.Match(StripRichTextAndCollapseWhitespace(text), @"\b(?:runway|rwy|cleared for landing on)\s*[:#-]?\s*(?:runway\s+)?(?<n>\d{1,2})(?!\d)\s*(?<s>left|right|center|centre|[LRC])?\b", RegexOptions.IgnoreCase);
            if (!match.Success) return "";
            string name = match.Groups["n"].Value;
            if (match.Groups["s"].Success) name += char.ToUpperInvariant(match.Groups["s"].Value[0]);
            return SpeakRunway(name).Length == 0 ? "" : name;
        }
        public static string SpokenUnitName(string displayName)
        {
            if (string.IsNullOrEmpty(displayName)) return "target";
            string[] models = {"SmallFighter1", "Multirole1", "EW1"};
            string[] names = {"Vortex", "Ifrit", "Medusa"};
            for (int index = 0; index < models.Length; ++index) if (displayName.Contains(models[index])) return names[index];
            return displayName.Replace('_',' ').Replace('-',' ');
        }
        public static string SanitizeGameComms(string text) => Compact.Replace(StripRichTextAndCollapseWhitespace(text), match => {
            string numeral = match.Groups["n"].Value;
            bool one = double.TryParse(numeral, NumberStyles.Number, CultureInfo.InvariantCulture, out double number) && number == 1;
            string unit = match.Groups["u"].Value.ToLowerInvariant();
            return numeral + " " + (unit == "ft" ? one ? "foot" : "feet" : unit == "m" ? one ? "meter" : "meters" : "meters per second");
        });
        public static bool IsGunsCall(string text) => Regex.IsMatch(text ?? "", @"^guns!", RegexOptions.IgnoreCase);
        public static string FormatPlayerWeaponCall(string text)
        {
            var words = StripRichTextAndCollapseWhitespace(text).Split(new[]{' '}, StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('!','.',',',';',':').ToLowerInvariant()).Where(w => w.Length > 0).ToArray();
            if (words.Length == 0) return "";
            return words.Length > 1 && words.All(w => w == "guns") ? string.Join(" ", words.Select(w => w + "!")) : string.Join(" ", words) + "!";
        }
    }
}
