using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SnowblindMusic
{
    public class UpdateCheckResult
    {
        public bool Success { get; set; }
        public bool UpdateAvailable { get; set; }
        public string CurrentVersion { get; set; }
        public string LatestVersion { get; set; }
        public string ReleaseNotes { get; set; }
        public string ReleasePageUrl { get; set; }
        public string DownloadExeUrl { get; set; }
        public string ErrorMessage { get; set; }

        public UpdateCheckResult()
        {
            CurrentVersion = UpdateManager.CurrentVersion;
            LatestVersion = UpdateManager.CurrentVersion;
            ReleaseNotes = "";
            ReleasePageUrl = UpdateManager.RepoUrl + "/releases";
            DownloadExeUrl = "";
            ErrorMessage = "";
        }
    }

    public static class UpdateManager
    {
        public const string AppName = "panelTrigger";
        public const string Author = "bojler";
        public const string WebsiteUrl = "https://bojler.org";
        public const string RepoOwner = "Jendys777";
        public const string RepoName = "panelTrigger";
        public const string RepoUrl = "https://github.com/Jendys777/panelTrigger";
        public const string CurrentVersion = "1.0.0";

        public static UpdateCheckResult CheckForUpdatesSync()
        {
            UpdateCheckResult res = new UpdateCheckResult();
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
                using (HttpClient client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(8);
                    client.DefaultRequestHeaders.Add("User-Agent", AppName + "/" + CurrentVersion);
                    client.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");

                    string apiUrl = string.Format("https://api.github.com/repos/{0}/{1}/releases/latest", RepoOwner, RepoName);
                    HttpResponseMessage resp = client.GetAsync(apiUrl).GetAwaiter().GetResult();

                    if (resp.StatusCode == HttpStatusCode.NotFound)
                    {
                        res.Success = true;
                        res.UpdateAvailable = false;
                        res.LatestVersion = CurrentVersion;
                        res.ReleaseNotes = Loc.T("about_page.upd_no_release");
                        return res;
                    }

                    if (!resp.IsSuccessStatusCode)
                    {
                        res.Success = false;
                        res.ErrorMessage = "GitHub API vrátilo HTTP " + (int)resp.StatusCode;
                        return res;
                    }

                    string json = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> d = ser.Deserialize<Dictionary<string, object>>(json);
                    if (d == null)
                    {
                        res.Success = false;
                        res.ErrorMessage = "Neplatná odpověď z GitHubu.";
                        return res;
                    }

                    string tag = GetStr(d, "tag_name").Trim().TrimStart('v', 'V');
                    string htmlUrl = GetStr(d, "html_url");
                    string body = GetStr(d, "body");

                    res.LatestVersion = string.IsNullOrEmpty(tag) ? CurrentVersion : tag;
                    if (!string.IsNullOrEmpty(htmlUrl)) res.ReleasePageUrl = htmlUrl;
                    res.ReleaseNotes = body;

                    // Look for direct panelTrigger.exe release asset
                    object rawAssets;
                    if (d.TryGetValue("assets", out rawAssets) && rawAssets is System.Collections.IEnumerable)
                    {
                        foreach (object aObj in (System.Collections.IEnumerable)rawAssets)
                        {
                            Dictionary<string, object> a = aObj as Dictionary<string, object>;
                            if (a == null) continue;
                            string name = GetStr(a, "name").ToLowerInvariant();
                            string dl = GetStr(a, "browser_download_url");
                            if (name.EndsWith(".exe") && !string.IsNullOrEmpty(dl))
                            {
                                res.DownloadExeUrl = dl;
                                break;
                            }
                        }
                    }

                    res.UpdateAvailable = IsNewerVersion(res.LatestVersion, CurrentVersion);
                    res.Success = true;
                    return res;
                }
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.ErrorMessage = ex.Message;
                return res;
            }
        }

        public static bool IsNewerVersion(string candidate, string current)
        {
            try
            {
                Version vNew = ParseVersionSafe(candidate);
                Version vCur = ParseVersionSafe(current);
                return vNew > vCur;
            }
            catch
            {
                return false;
            }
        }

        private static Version ParseVersionSafe(string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return new Version(0, 0, 0);
            string clean = v.Trim().TrimStart('v', 'V');
            int dash = clean.IndexOf('-');
            if (dash > 0) clean = clean.Substring(0, dash);
            string[] parts = clean.Split('.');
            int major = parts.Length > 0 ? SafeInt(parts[0]) : 0;
            int minor = parts.Length > 1 ? SafeInt(parts[1]) : 0;
            int build = parts.Length > 2 ? SafeInt(parts[2]) : 0;
            return new Version(major, minor, build);
        }

        private static int SafeInt(string s)
        {
            int n;
            return int.TryParse(s, out n) ? n : 0;
        }

        public static Task<string> DownloadAndInstallUpdateAsync(string downloadExeUrl)
        {
            return Task.Run(delegate
            {
                if (string.IsNullOrEmpty(downloadExeUrl))
                {
                    return Loc.T("about_page.upd_no_exe");
                }

                try
                {
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
                    string currentExe = Assembly.GetExecutingAssembly().Location;
                    string tempExe = Path.Combine(Path.GetTempPath(), "panelTrigger_update.exe");
                    string batPath = Path.Combine(Path.GetTempPath(), "panelTrigger_updater.cmd");

                    using (HttpClient client = new HttpClient())
                    {
                        client.Timeout = TimeSpan.FromSeconds(45);
                        client.DefaultRequestHeaders.Add("User-Agent", AppName + "/" + CurrentVersion);
                        byte[] bytes = client.GetByteArrayAsync(downloadExeUrl).GetAwaiter().GetResult();
                        if (bytes == null || bytes.Length < 10000)
                        {
                            return "Stažený soubor je příliš malý nebo poškozený.";
                        }
                        File.WriteAllBytes(tempExe, bytes);
                    }

                    // Write clean self-replacing updater batch script
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("@echo off");
                    sb.AppendLine("timeout /t 2 /nobreak >nul");
                    sb.AppendLine("copy /Y \"" + tempExe + "\" \"" + currentExe + "\" >nul");
                    sb.AppendLine("del /F /Q \"" + tempExe + "\" >nul");
                    sb.AppendLine("start \"\" \"" + currentExe + "\"");
                    sb.AppendLine("del /F /Q \"%~f0\"");
                    File.WriteAllText(batPath, sb.ToString(), Encoding.Default);

                    ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/C \"" + batPath + "\"");
                    psi.CreateNoWindow = true;
                    psi.UseShellExecute = false;
                    Process.Start(psi);

                    return "OK";
                }
                catch (Exception ex)
                {
                    return "Aktualizace selhala: " + ex.Message;
                }
            });
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null) return v.ToString();
            return "";
        }
    }
}
