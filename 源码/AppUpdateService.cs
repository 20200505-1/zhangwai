using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    public sealed class AppUpdateResult
    {
        public bool Ok;
        public bool HasUpdate;
        public bool UpToDate;
        public string LocalVersion = "";
        public string LatestVersion = "";
        public string ReleaseName = "";
        public string ReleaseUrl = "";
        public string DownloadUrl = "";
        public string PublishedAt = "";
        public string Notes = "";
        public string Message = "";
        public string Source = "";
    }

    /// <summary>
    /// 掌外软件自身的版本检查与官方入口。
    /// 版本检查只读取 GitHub / Gitee 最新 Release 的元数据，不自动下载、不替换正在运行的程序。
    /// </summary>
    public static class AppUpdateService
    {
        public const string CurrentVersion = "v18.69.0";
        public const string AppDisplayName = "掌外 ZhangwaiHub";
        public const string WebsiteUrl = "https://20200505-1.github.io/zhangwai/";
        public const string GitHubUrl = "https://github.com/20200505-1/zhangwai";
        public const string GiteeUrl = "https://gitee.com/MrZhaoik/zhangwai";
        public const string FeedbackUrl = "https://github.com/20200505-1/zhangwai/issues";
        public const string GitHubLatestApi = "https://api.github.com/repos/20200505-1/zhangwai/releases/latest";
        public const string GiteeLatestApi = "https://gitee.com/api/v5/repos/MrZhaoik/zhangwai/releases/latest";

        public static void CheckAsync(Action<AppUpdateResult> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                AppUpdateResult res = new AppUpdateResult();
                res.LocalVersion = CurrentVersion;
                string err = "";
                bool got = false;
                try
                {
                    string json = Fetch(GitHubLatestApi, "ZhangwaiHub/" + StripV(CurrentVersion));
                    Dictionary<string, object> root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
                    if (Parse(root, res, true)) { got = true; res.Source = "GitHub"; }
                }
                catch (Exception ex) { err = ex.Message; }
                if (!got)
                {
                    try
                    {
                        string json2 = Fetch(GiteeLatestApi, "ZhangwaiHub/" + StripV(CurrentVersion));
                        Dictionary<string, object> root2 = new JavaScriptSerializer().DeserializeObject(json2) as Dictionary<string, object>;
                        if (Parse(root2, res, false)) { got = true; res.Source = "Gitee"; }
                    }
                    catch (Exception ex2) { if (err.Length == 0) err = ex2.Message; }
                }
                res.Ok = got;
                if (got)
                {
                    res.HasUpdate = CompareVersions(res.LatestVersion, res.LocalVersion) > 0;
                    res.UpToDate = !res.HasUpdate;
                    res.Message = res.HasUpdate
                        ? ("发现新版本 " + res.LatestVersion + "（当前 " + res.LocalVersion + "，来源 " + res.Source + "）。")
                        : ("当前已是最新版本 " + res.LocalVersion + "（来源 " + res.Source + "）。");
                }
                else
                {
                    res.Message = "无法连接 GitHub 或 Gitee 更新服务，请检查网络后重试" + (err.Length > 0 ? "（" + err + "）" : "");
                }
                if (done != null) { try { done(res); } catch { } }
            });
        }

        private static bool Parse(Dictionary<string, object> root, AppUpdateResult res, bool github)
        {
            if (root == null || root.ContainsKey("message")) return false;
            object tv;
            string tag = root.TryGetValue("tag_name", out tv) && tv != null ? Convert.ToString(tv).Trim() : "";
            if (tag.Length == 0) return false;
            res.LatestVersion = tag;
            res.ReleaseName = Str(root, "name");
            res.PublishedAt = Str(root, github ? "published_at" : "created_at");
            res.Notes = CleanNotes(Str(root, "body"));
            string releaseUrl = Str(root, "html_url");
            if (releaseUrl.Length == 0 && github) releaseUrl = GitHubUrl + "/releases/tag/" + Uri.EscapeDataString(tag);
            if (releaseUrl.Length == 0) releaseUrl = GiteeUrl + "/releases/tag/" + Uri.EscapeDataString(tag);
            res.ReleaseUrl = releaseUrl;

            // 优先取 Release 里直接可下载的压缩包附件；没有附件时回落到发布页。
            string download = "";
            object av;
            if (root.TryGetValue("assets", out av))
            {
                System.Collections.IEnumerable list = av as System.Collections.IEnumerable;
                if (list != null)
                {
                    foreach (object item in list)
                    {
                        Dictionary<string, object> a = item as Dictionary<string, object>;
                        if (a == null) continue;
                        string name = Str(a, "name");
                        string url = github ? Str(a, "browser_download_url") : Str(a, "browser_download_url");
                        if (name.Length == 0) continue;
                        string lower = name.ToLowerInvariant();
                        if (lower.EndsWith(".zip") || lower.EndsWith(".7z")) { download = url; break; }
                        if (download.Length == 0 && (lower.EndsWith(".exe") || lower.EndsWith(".msi"))) download = url;
                    }
                }
            }
            res.DownloadUrl = download.Length > 0 ? download : releaseUrl;
            return true;
        }

        private static string CleanNotes(string body)
        {
            if (string.IsNullOrEmpty(body)) return "";
            string t = body.Replace("\r\n", "\n").Replace("\r", "\n").Trim();
            if (t.Length > 360) t = t.Substring(0, 360).TrimEnd() + "…";
            return t;
        }

        private static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null) return Convert.ToString(v);
            return "";
        }

        private static string StripV(string v)
        {
            v = (v ?? "").Trim();
            if (v.StartsWith("v", StringComparison.OrdinalIgnoreCase)) v = v.Substring(1);
            return v;
        }

        public static int CompareVersions(string a, string b)
        {
            string x = StripV(a), y = StripV(b);
            if (x.Length == 0 && y.Length == 0) return 0;
            if (x.Length == 0) return -1;
            if (y.Length == 0) return 1;
            string xMain = x, yMain = y, xSuf = "", ySuf = "";
            int mx = x.IndexOf('-'), my = y.IndexOf('-');
            if (mx >= 0) { xMain = x.Substring(0, mx); xSuf = x.Substring(mx + 1); }
            if (my >= 0) { yMain = y.Substring(0, my); ySuf = y.Substring(my + 1); }
            string[] xp = xMain.Split('.'), yp = yMain.Split('.');
            int n = Math.Max(xp.Length, yp.Length);
            for (int i = 0; i < n; i++)
            {
                int xv = 0, yv = 0;
                if (i < xp.Length) int.TryParse(xp[i], out xv);
                if (i < yp.Length) int.TryParse(yp[i], out yv);
                if (xv != yv) return xv > yv ? 1 : -1;
            }
            return string.Compare(xSuf, ySuf, StringComparison.OrdinalIgnoreCase);
        }

        private static string Fetch(string url, string ua)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = ua;
            req.Accept = "application/vnd.github+json, application/json";
            req.Timeout = 8000;
            req.ReadWriteTimeout = 8000;
            req.AllowAutoRedirect = true;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (WebResponse resp = req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (StreamReader r = new StreamReader(s, Encoding.UTF8, true))
                return r.ReadToEnd();
        }
    }
}