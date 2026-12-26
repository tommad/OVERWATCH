using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Overwatch.Speech
{
    internal sealed partial class CasComponentLibrary
    {
        // The full CAS opening includes the controller name. Use just the
        // requesting pilot's address, then the paced "splash track" take.
        void AddSplashParts(PlayerAddressBook addresses)
        {
            AddSplashPart("splash/track", () => ReadEmbedded("overwatch-splash-track.wav"));
            AddSplashPart("splash/and", () => ReadEmbedded("overwatch-splash-and.wav"));
            AddSplashPart("splash/address/1", () => ReadEmbedded("overwatch-falcon-one-one.wav"));
            if (addresses == null) return;
            for (int n = 2; n <= 64; n++)
            {
                int slot = n;
                if (!addresses.HasHeader("control01", slot)) continue;
                AddSplashPart("splash/address/" + slot, () => new ClipData {
                    SampleRate = 24000, Samples = addresses.HeaderSamples("control01", slot)
                });
            }
        }

        void AddSplashPart(string key, Func<ClipData> load)
        {
            _parts[key] = new Part { Key = key, Contour = "continuation", LocalClip = load };
        }

        static ClipData ReadEmbedded(string name)
        {
            using (var input = typeof(CasComponentLibrary).Assembly.GetManifestResourceStream("Overwatch.Audio.Cues." + name))
            using (var output = new MemoryStream())
            {
                if (input == null) throw new InvalidDataException("Missing command recording.");
                input.CopyTo(output);
                return WavParser.Parse(output.ToArray());
            }
        }

        internal bool RegisterSplash(string text, int slot, IList<int> numbers)
        {
            if (!Enabled || slot < 1 || slot > 64 || numbers == null || numbers.Count == 0) return false;
            var keys = new List<string> { "splash/address/" + slot, "splash/track" };
            for (int i = 0; i < numbers.Count; i++)
            {
                bool final = i == numbers.Count - 1;
                if (i > 0 && final) keys.Add("splash/and");
                if (!AppendTrack(keys, numbers[i], true, final)) return false;
            }
            return ImportPlan(text, keys.ToArray());
        }

        // CAS and kill confirmations use the same numbering and inflection.
        // Above the recorded range read every digit, never modulo or renumber.
        internal bool AppendTrack(List<string> keys, int number, bool bare, bool final)
        {
            if (number <= 0) return false;
            string digits = number.ToString(CultureInfo.InvariantCulture);
            string key = (bare ? "track-number/" : "track/") + digits + (final ? "/final" : "/continuing");
            if (Has(key)) { keys.Add(key); return true; }
            if (!bare) keys.Add("track/prefix");
            for (int i = 0; i < digits.Length; i++)
                keys.Add("digit/" + digits[i] + (final && i == digits.Length-1 ? "/final" : "/continuing"));
            return true;
        }
    }
}
