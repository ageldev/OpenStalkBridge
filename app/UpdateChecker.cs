using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace OpenStalkBridge
{
    /// <summary>Result of a release check.</summary>
    public sealed class UpdateInfo
    {
        public string Version { get; init; } = "";   // e.g. "1.3.0"
        public string PageUrl { get; init; } = "";   // release page on GitHub
        public string SetupUrl { get; init; } = "";  // direct link to OpenStalkBridge-Setup-x.y.z.exe (may be empty)
        public string ZipUrl { get; init; } = "";    // direct link to the portable zip (may be empty)
        public string Notes { get; init; } = "";     // first lines of the release notes
    }

    /// <summary>
    /// Asks the GitHub API for the latest release. Read-only, no data is sent except a normal HTTPS request;
    /// nothing is downloaded or installed automatically.
    /// </summary>
    public static class UpdateChecker
    {
        public const string Repo = "ageldev/OpenStalkBridge";
        private const string Api = "https://api.github.com/repos/" + Repo + "/releases/latest";
        public const string ReleasesPage = "https://github.com/" + Repo + "/releases/latest";

        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            var h = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd("OpenStalkBridge-UpdateCheck");
            h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return h;
        }

        /// <summary>Returns the latest release, or null on any error (offline, rate limit, ...).</summary>
        public static async Task<UpdateInfo?> GetLatestAsync(CancellationToken ct = default)
        {
            try
            {
                using var resp = await Http.GetAsync(Api, ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                {
                    Log.Write($"Update check: GitHub answered {(int)resp.StatusCode}");
                    return null;
                }
                string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(json);
                var r = doc.RootElement;
                if (r.TryGetProperty("draft", out var dr) && dr.GetBoolean()) return null;
                if (r.TryGetProperty("prerelease", out var pr) && pr.GetBoolean()) return null;

                string tag = r.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
                string page = r.TryGetProperty("html_url", out var u) ? u.GetString() ?? ReleasesPage : ReleasesPage;
                string body = r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
                string setup = "", zip = "";
                if (r.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                {
                    foreach (var a in assets.EnumerateArray())
                    {
                        string name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                        string url = a.TryGetProperty("browser_download_url", out var d) ? d.GetString() ?? "" : "";
                        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && name.Contains("Setup", StringComparison.OrdinalIgnoreCase)) setup = url;
                        else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && name.Contains("portable", StringComparison.OrdinalIgnoreCase)) zip = url;
                    }
                }
                string ver = Normalize(tag);
                if (ver.Length == 0) return null;
                return new UpdateInfo { Version = ver, PageUrl = page, SetupUrl = setup, ZipUrl = zip, Notes = Trim(body) };
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Log.Write("Update check failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>"v1.3.0" -> "1.3.0"; anything that is not a version -> "".</summary>
        public static string Normalize(string tag)
        {
            string s = (tag ?? "").Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int dash = s.IndexOf('-');
            if (dash >= 0) s = s.Substring(0, dash);
            return Version.TryParse(s, out _) ? s : "";
        }

        /// <summary>True if <paramref name="latest"/> is newer than <paramref name="current"/>.</summary>
        public static bool IsNewer(string latest, string current)
        {
            if (!Version.TryParse(Normalize(latest), out var l)) return false;
            if (!Version.TryParse(Normalize(current), out var c)) return false;
            return Pad(l) > Pad(c);
        }

        private static Version Pad(Version v) =>
            new Version(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0), Math.Max(v.Revision, 0));

        /// <summary>Plain-text preview of the release notes: a few non-empty lines, markdown marks stripped.</summary>
        private static string Trim(string body)
        {
            var lines = body.Replace("\r", "").Split('\n');
            var sb = new System.Text.StringBuilder();
            int count = 0;
            foreach (var raw in lines)
            {
                string l = raw.Trim();
                if (l.Length == 0 || l.StartsWith("<") || l.StartsWith("![") || l.StartsWith("|") || l.StartsWith("---")) continue;
                l = l.TrimStart('#', ' ', '*', '-').Replace("**", "").Replace("`", "");
                if (l.Length == 0) continue;
                if (l.Length > 140) l = l.Substring(0, 137) + "…";
                sb.Append(l).Append('\n');
                if (++count >= 6) break;
            }
            return sb.ToString().TrimEnd();
        }
    }
}
