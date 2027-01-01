using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Overwatch.Support
{
    internal static class SupportHttp
    {
        internal const string Releases = "https://github.com/tommad/OVERWATCH/releases";
        internal static Uri Relay(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                uri.HostNameType != UriHostNameType.Dns || uri.IsLoopback || !uri.Host.Contains(".") ||
                uri.AbsolutePath != "/v1/reports" || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
                uri.Host.EndsWith("discord.com", StringComparison.OrdinalIgnoreCase) ||
                uri.Host.EndsWith("discordapp.com", StringComparison.OrdinalIgnoreCase)) return null;
            return uri;
        }

        internal static Uri LoadRelay(string directory)
        {
            try
            {
                var file = new FileInfo(Path.Combine(directory, "report-endpoint.txt"));
                return file.Exists && file.Length <= 512 ? Relay(File.ReadAllText(file.FullName)) : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        internal static Version ReleaseVersion(string location)
        {
            if (string.IsNullOrWhiteSpace(location) || !Uri.TryCreate(new Uri(Releases + "/latest"), location, out var uri)
                || uri.Scheme != Uri.UriSchemeHttps || uri.Host != "github.com" || !uri.IsDefaultPort ||
                uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0) return null;
            var m = Regex.Match(uri.AbsolutePath,
                @"^/tommad/OVERWATCH/releases/tag/(?:overwatch-)?v?([0-9]{1,6}\.[0-9]{1,6}(?:\.[0-9]{1,6})?)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!m.Success || !Version.TryParse(m.Groups[1].Value, out var version)) return null;
            return new Version(version.Major, version.Minor, Math.Max(0, version.Build));
        }

        // Use the game's existing .NET networking stack. Never follow an
        // upload redirect or change process-wide certificate/TLS settings.
        static HttpWebRequest Request(Uri uri, string method)
        {
            var request = (HttpWebRequest)WebRequest.Create(uri);
            request.Method = method;
            request.UserAgent = "OVERWATCH-Nuclear-Option";
            request.AllowAutoRedirect = false;
            request.Timeout = request.ReadWriteTimeout = 10000;
            return request;
        }

        static HttpWebResponse Response(HttpWebRequest request)
        {
            try { return (HttpWebResponse)request.GetResponse(); }
            catch (WebException failure) { failure.Response?.Close(); throw; }
        }

        internal static Version Check()
        {
            // GitHub resolves this URL to the latest published stable release.
            var request = Request(new Uri(Releases + "/latest"), "HEAD");
            using (var response = Response(request))
            {
                int status = (int)response.StatusCode;
                return status >= 300 && status < 400 ? ReleaseVersion(response.Headers["Location"]) : null;
            }
        }

        internal static bool Post(Uri uri, string reviewed)
        {
            if (uri == null || Relay(uri.AbsoluteUri) == null) return false;
            var bytes = Encoding.UTF8.GetBytes(reviewed);
            if (bytes.Length == 0 || bytes.Length > BugReport.MaximumBytes) return false;
            var request = Request(uri, "POST");
            request.ContentType = "text/plain; charset=utf-8";
            request.ContentLength = bytes.Length;
            using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
            using (var response = Response(request))
                return response.StatusCode == HttpStatusCode.NoContent && response.Headers["X-Overwatch-Report"] == "delivered";
        }
    }

    // All state transitions are polled on Unity's main thread. Worker tasks
    // receive only an immutable snapshot and never touch Unity or the UI.
    internal sealed class SupportClient
    {
        readonly Version installed;
        readonly bool prerelease;
        readonly Func<Version> check;
        readonly Func<Uri,string,bool> post;
        Task<Version> checking;
        Task<bool> sending;
        float nextCheck, nextSend;
        internal readonly Uri Endpoint;
        internal Version NewVersion { get; private set; }
        internal string UpdateStatus { get; private set; } = "No update check yet.";
        internal string DeliveryStatus { get; private set; } = "";
        internal bool Checking => checking != null;
        internal bool Sending => sending != null;
        internal bool Checked { get; private set; }
        internal bool Sent { get; private set; }

        internal SupportClient(string version, Uri endpoint, Func<Version> checkRelease, Func<Uri,string,bool> send, bool isPrerelease = false)
        {
            installed = new Version(version);
            prerelease = isPrerelease;
            Endpoint = endpoint;
            check = checkRelease;
            post = send;
        }

        internal bool CanCheck(float now) => !Checking && now >= nextCheck;
        internal void Check(float now)
        {
            if (!CanCheck(now)) return;
            Checked = true;
            nextCheck = now + 15;
            UpdateStatus = "Checking GitHub for a stable release…";
            checking = Task.Run(() => { try { return check(); } catch (Exception) { return null; } });
        }

        internal bool CanSend(float now) => Endpoint != null && !Sending && !Sent && now >= nextSend;
        internal void Send(BugReport report, float now)
        {
            if (report == null || !CanSend(now)) return;
            nextSend = now + 15;
            DeliveryStatus = "Sending to OVERWATCH support…";
            sending = Task.Run(() => { try { return post(Endpoint, report.Text); } catch (Exception) { return false; } });
        }

        internal void NewReport()
        {
            if (Sending) return;
            Sent = false;
            DeliveryStatus = "";
        }

        internal void Tick()
        {
            if (checking != null && checking.IsCompleted)
            {
                var latest = checking.Result;
                checking = null;
                if (latest != null) NewVersion = latest > installed || (prerelease && latest == installed) ? latest : null;
                UpdateStatus = latest == null ? "Could not check GitHub. Try again later." :
                    NewVersion != null ? "Update available! OVERWATCH " + latest + " is ready. Open releases to update." :
                    "No newer stable release is available.";
            }
            if (sending != null && sending.IsCompleted)
            {
                Sent = sending.Result;
                sending = null;
                DeliveryStatus = Sent ? "Delivered to OVERWATCH support on Discord." :
                    "Delivery unconfirmed. Copy the report or retry in a moment.";
            }
        }
    }
}
