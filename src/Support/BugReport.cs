using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Overwatch.Support
{
    // The reviewed value is the entire upload. Never reopen the log on Send.
    internal sealed class BugReport
    {
        internal const int DescriptionLimit = 1200, MaximumBytes = 64 * 1024;
        internal const int DiscordLimit = 32;
        internal const string DiscordError = "Use your Discord username (2–32 letters, numbers, periods or underscores), or leave it blank.";
        const int ScanBytes = 256 * 1024, LogLimit = 16000;
        internal readonly string Text;
        internal readonly bool HasLog;
        BugReport(string text, bool hasLog) { Text = text; HasLog = hasLog; }

        static Regex Pattern(string pattern) => new Regex(pattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        static readonly Regex Source = Pattern(@"^\[\s*(?:Info|Message|Warning|Error|Fatal|Debug)\s*:\s*Overwatch(?: \| Dynamic Radio Network)?\s*\]\s*");
        static readonly Regex Private = Pattern(@"https?://|discord(?:app)?\.com/api/|api[ _-]?key|access[ _-]?key|secret|token|authorization|bearer\s|passw(?:or)?d|webhook|cookie|credential|pairing|local-runtime\.json|speech diagnostic|transcript|recognized (?:text|speech)|digital radio menu|(?:\b[a-z]:[\\/]|/home/|/Users/|/mnt/|/var/|/tmp/)|\\\\|\b[A-Za-z0-9_+.-]+@[A-Za-z0-9.-]+|\b[0-9]{15,}\b|\b(?:\d{1,3}\.){3}\d{1,3}\b|\b[A-Za-z0-9_-]{36,}\b");
        static readonly Regex Controls = Pattern(@"[\x00-\x09\x0b-\x1f\x7f\u202a-\u202e\u2066-\u2069]");

        internal static string Clean(string text)
        {
            var result = new StringBuilder();
            using (var reader = new StringReader(text ?? ""))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = Controls.Replace(line, " ").Trim();
                    if (line.Length == 0) continue;
                    if (result.Length > 0) result.Append('\n');
                    result.Append(Private.IsMatch(line) ? "[private line removed]" : line);
                }
            }
            return result.ToString();
        }

        static string Excerpt(string path)
        {
            // Read only a fixed-size tail, even with verbose mods or a locked game log.
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                int size = (int)Math.Min(ScanBytes, stream.Length);
                var buffer = new byte[size];
                bool trimmed = stream.Length > size;
                if (trimmed) stream.Seek(-size, SeekOrigin.End);
                int read = 0;
                while (read < size)
                {
                    int n = stream.Read(buffer, read, size - read);
                    if (n == 0) break;
                    read += n;
                }
                var log = new StringBuilder();
                using (var reader = new StringReader(Encoding.UTF8.GetString(buffer, 0, read).TrimStart('\uFEFF')))
                {
                    if (trimmed) reader.ReadLine();
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.Length > 2048) continue;
                        var match = Source.Match(line);
                        if (!match.Success && !line.TrimStart().StartsWith("at Overwatch.", StringComparison.Ordinal)) continue;
                        // Omit spoken dialogue, raw transcripts and private lines entirely.
                        if (match.Success && line.Length > match.Length && line[match.Length] == '[') continue;
                        string plain = Controls.Replace(line, " ").Trim();
                        if (!Private.IsMatch(plain)) log.Append(plain).Append('\n');
                    }
                }
                string result = log.ToString();
                if (result.Length > LogLimit) result = result.Substring(result.IndexOf('\n', result.Length - LogLimit) + 1);
                return result.TrimEnd();
            }
        }

        internal static bool TryDiscord(string input, out string name)
        {
            name = (input ?? "").Trim();
            if (name.Length == 0) return true;
            if (name.StartsWith("@", StringComparison.Ordinal)) name = name.Substring(1);
            if (name.Length < 2 || name.Length > DiscordLimit || name.Contains("..") ||
                !Regex.IsMatch(name, @"\A[a-zA-Z0-9_.]+\z")) return false;
            name = name.ToLowerInvariant();
            return name != "everyone" && name != "here";
        }

        internal static BugReport Prepare(string description, string modVersion, string gameVersion, string logPath, string discord = null)
        {
            if (!TryDiscord(discord, out var contact)) throw new ArgumentException(DiscordError);
            if (string.IsNullOrWhiteSpace(description) || description.Length > DescriptionLimit)
                throw new ArgumentException("Describe the issue first.");
            string summary = Clean(description);
            if (string.IsNullOrWhiteSpace(summary.Replace("[private line removed]", "")))
                throw new ArgumentException("Describe the issue without private information.");
            string log = "";
            try { log = Excerpt(logPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            bool found = log.Length > 0;
            var body = "OVERWATCH bug report\nMod " + modVersion + " | Nuclear Option " + Clean(gameVersion) +
                "\n\nPlayer report\n" + summary + "\n\n" +
                (contact.Length == 0 ? "" : "Discord username (provided by player)\n" + contact + "\n\n") +
                (found ? "Recent OVERWATCH entries from BepInEx/LogOutput.log (filtered)\n" + log
                       : "No readable OVERWATCH log entries. Description only.");
            if (Encoding.UTF8.GetByteCount(body) > MaximumBytes) throw new InvalidDataException();
            return new BugReport(body, found);
        }
    }
}
