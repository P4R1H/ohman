// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman: the update path: ask GitHub for the newest release of the project's own repository. Shared: asking,
// downloading, comparing versions. Putting a build in place of the running one is per system and lives in the
// other half of this class: src\win\Update.cs (download Ohman.exe beside the running one and swap), and
// src\linux\Update.cs (report only: the files are root's, the installer replaces them).
// Nothing is sent but the requests themselves; no identifiers, no telemetry. Successful automatic checks are cached for a day unless a download needs retrying.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace Ohman {

    /// <summary>The newest published release: the version, and where its executable is.</summary>
    public sealed class Release {
        public string Tag;              // "1.0.6", never with the leading v
        public string AssetUrl;         // browser_download_url of the bare exe
        public long Size;               // its exact length, the one thing the download can be measured against
    }

    public static partial class Update {
        public const string Repo = "P4R1H/Ohman";
        public const string RepoUrl = "https://github.com/" + Repo;
        public static string ReleasesUrl { get { return "https://github.com/" + Repo + "/releases/latest"; } }
        // ---------- asking ----------
        /// <summary>The newest release, or null when the check failed.</summary>
        public static Release Latest() { return LatestOf(Repo, AssetName); }

        /// <summary>The newest release of any GitHub repository, and where one named asset on it is. The driver
        /// installer comes from its author's releases through exactly this path.</summary>
        public static Release LatestOf(string repo, string assetName) {
            try {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;      // TLS 1.2: GitHub refuses anything older
                var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + repo + "/releases/latest");
                req.UserAgent = Program.AppName + "/" + Program.Version;                 // GitHub rejects requests without one
                req.Accept = "application/vnd.github+json";
                req.Timeout = req.ReadWriteTimeout = 8000;
                Release r;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var stream = resp.GetResponseStream()) r = ParseRelease(stream, assetName, repo == Repo);
                if (r == null) return null;
                Log.Write(repo + ": latest release " + r.Tag + (repo == Repo ? ", running " + Program.Version : "")
                    + (r.AssetUrl == null ? " (no " + assetName + " asset on it)" : ""));
                return r;
            } catch (Exception ex) { Log.Write(repo + " release check failed: " + ex.Message); return null; }
        }

        [DataContract]
        sealed class GitHubRelease {
            [DataMember(Name = "tag_name")] public string Tag { get; set; }
            [DataMember(Name = "assets")] public GitHubAsset[] Assets { get; set; }
        }
        [DataContract]
        sealed class GitHubAsset {
            [DataMember(Name = "name")] public string Name { get; set; }
            [DataMember(Name = "size")] public long Size { get; set; }
            [DataMember(Name = "browser_download_url")] public string Url { get; set; }
        }

        // GitHub can change JSON whitespace and member order. Keep the name, URL and size on the same asset.
        internal static Release ParseRelease(Stream stream, string assetName, bool ours) {
            var release = (GitHubRelease)new DataContractJsonSerializer(typeof(GitHubRelease)).ReadObject(stream);
            if (release == null || string.IsNullOrWhiteSpace(release.Tag)) return null;
            var result = new Release { Tag = release.Tag.TrimStart('v', 'V') };
            if (release.Assets == null) return result;
            GitHubAsset match = null;
            string prefix = ours && assetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? assetName.Substring(0, assetName.Length - 4) + "-" : null;
            foreach (var asset in release.Assets) {
                if (asset == null || string.IsNullOrEmpty(asset.Name)) continue;
                string name = asset.Name;
                if (name.Equals(assetName, StringComparison.OrdinalIgnoreCase)) { match = asset; break; }
                if (match == null && prefix != null && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("win", StringComparison.OrdinalIgnoreCase) >= 0
                    && name.IndexOf("arm", StringComparison.OrdinalIgnoreCase) < 0) match = asset;
            }
            if (match != null && !string.IsNullOrEmpty(match.Url) && match.Size > 0) {
                result.AssetUrl = match.Url;
                result.Size = match.Size;
            }
            return result;
        }

        /// <summary>The newest release tag ("1.0.6"), or null when the check failed.</summary>
        public static string LatestTag() { var r = Latest(); return r == null ? null : r.Tag; }

        // ---------- downloading ----------
        /// <summary>Fetch one GitHub release asset to a file. Only GitHub's own hosts may answer, the length must
        /// be the one the release declared, and a failure leaves nothing behind. Used for our own builds and for
        /// the driver installer alike.
        ///
        /// A network hiccup gets one more try, the whole fetch over again (#70): the first attempt timed out after
        /// 15 s at boot, and a stall halfway through the body is the same kind of failure. A wrong host or a
        /// wrong length is not a hiccup and is never retried.</summary>
        public static void Download(string url, string dest, long expectedSize) {
            for (int attempt = 1; ; attempt++) {
                try { DownloadOnce(url, dest, expectedSize, attempt == 1 ? 15000 : 30000); return; }
                catch (Exception ex) {
                    if (attempt >= 2 || !Transient(ex)) throw;
                    Log.Write("download: " + ex.Message + "; trying once more in 5 s");
                    Thread.Sleep(5000);
                }
            }
        }

        static void DownloadOnce(string url, string dest, long expectedSize, int timeoutMs) {
            try {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = Program.AppName + "/" + Program.Version;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = 60000;
                using (var resp = (HttpWebResponse)req.GetResponse()) {
                    // GitHub hands release assets off to its own object store, so the URL we end on is not the
                    // one we asked for. Anywhere outside those two names and we are no longer talking to GitHub.
                    Uri u = resp.ResponseUri;
                    string host = u.Host;
                    bool ok = u.Scheme == "https" && (host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
                        || host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase)
                        || host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase));
                    if (!ok) throw new Exception("redirected to " + u.Scheme + "://" + host);
                    using (var src = resp.GetResponseStream())
                    using (var dst = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None)) {
                        var buf = new byte[64 * 1024];
                        int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0) dst.Write(buf, 0, n);
                    }
                }
                long len = new FileInfo(dest).Length;
                if (expectedSize > 0 && len != expectedSize) throw new Exception(len + " bytes arrived, the release says " + expectedSize);
            } catch {
                try { if (File.Exists(dest)) File.Delete(dest); } catch { }
                throw;
            }
        }

        /// <summary>Worth one more try: a timeout, a dropped or refused connection, a name that did not resolve, a
        /// read that stalled mid-body (an IOException around the socket), or a server-side 5xx / 408 / 429.</summary>
        static bool Transient(Exception ex) {
            var we = ex as WebException ?? ex.InnerException as WebException;
            if (we == null) return ex is IOException;
            var hr = we.Response as HttpWebResponse;
            if (hr != null) {
                int code = (int)hr.StatusCode;
                return code >= 500 || code == 408 || code == 429;
            }
            return we.Status == WebExceptionStatus.Timeout || we.Status == WebExceptionStatus.ConnectFailure
                || we.Status == WebExceptionStatus.ReceiveFailure || we.Status == WebExceptionStatus.RequestCanceled
                || we.Status == WebExceptionStatus.NameResolutionFailure || we.Status == WebExceptionStatus.ProxyNameResolutionFailure
                || we.Status == WebExceptionStatus.ConnectionClosed || we.Status == WebExceptionStatus.KeepAliveFailure;
        }

        // ---------- comparing ----------
        /// <summary>True when a is a newer version than b ("1.10" &gt; "1.9"). Unparsable values are never newer.</summary>
        public static bool Newer(string a, string b) {
            if (string.IsNullOrEmpty(a)) return false;
            string[] pa = a.TrimStart('v', 'V').Split('.'), pb = (b ?? "").Split('.');
            for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++) {
                int na = Part(pa, i), nb = Part(pb, i);
                if (na != nb) return na > nb;
            }
            return false;
        }
        static int Part(string[] parts, int i) {
            int n;
            return i < parts.Length && int.TryParse(new string(Array.FindAll(parts[i].ToCharArray(), char.IsDigit)), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0;
        }

        /// <summary>"3 days ago", "2 hours ago", "just now", the design's phrasing for the last check.</summary>
        public static string Ago(DateTime when) {
            if (when == DateTime.MinValue) return L.T("never checked");
            var d = DateTime.Now - when;
            if (d.TotalMinutes < 2) return L.T("checked just now");
            if (d.TotalHours < 1) return L.F("checked {0} min ago", (int)d.TotalMinutes);
            if (d.TotalHours < 24) return L.F(d.TotalHours < 2 ? "checked {0} hour ago" : "checked {0} hours ago", (int)d.TotalHours);
            int days = (int)d.TotalDays;
            return L.F(days == 1 ? "checked {0} day ago" : "checked {0} days ago", days);
        }
    }
}
