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
        public string DownloadUrlGitee = "";
        public string DownloadUrlGitHub = "";
        public string FileName = "";
        public string Sha256 = "";
        public long PackageSize;
        public string PublishedAt = "";
        public string Notes = "";
        public string Message = "";
        public string Source = "";
        public bool HasDownloadStats;
        public long LatestDownloads;
        public long TotalDownloads;
    }

    /// <summary>
    /// 掌外软件自身的版本检查、官方入口与 GitHub 安装包下载统计。
    /// CheckAsync 只读取 GitHub / Gitee 最新 Release 元数据与 GitHub 下载计数；
    /// 下载、校验和安装由 AppUpdater 负责。
    /// </summary>
    public static class AppUpdateService
    {
        public const string CurrentVersion = "v1.0.11";
        public const string AppDisplayName = "掌外 ZhangwaiHub";
        public const string WebsiteUrl = "https://20200505-1.github.io/zhangwai/";
        public const string GitHubUrl = "https://github.com/20200505-1/zhangwai";
        public const string GiteeUrl = "https://gitee.com/MrZhaoik/zhangwai";
        public const string FeedbackUrl = "https://github.com/20200505-1/zhangwai/issues";
        public const string GitHubLatestApi = "https://api.github.com/repos/20200505-1/zhangwai/releases/latest";
        public const string GitHubReleasesApi = "https://api.github.com/repos/20200505-1/zhangwai/releases?per_page=100";
        public const string GiteeLatestApi = "https://gitee.com/api/v5/repos/MrZhaoik/zhangwai/releases/latest";

        public static void CheckAsync(Action<AppUpdateResult> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                AppUpdateResult res = new AppUpdateResult();
                res.LocalVersion = CurrentVersion;
                string err = "";
                string ua = "ZhangwaiHub/" + StripV(CurrentVersion);
                AppUpdateResult gh = null, gt = null;
                try
                {
                    string json = Fetch(GitHubLatestApi, ua);
                    Dictionary<string, object> root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
                    AppUpdateResult r = new AppUpdateResult();
                    if (Parse(root, r, true, "GitHub"))
                    {
                        r.LocalVersion = CurrentVersion;
                        if (string.IsNullOrEmpty(r.Source)) r.Source = "GitHub";
                        gh = r;
                    }
                }
                catch (Exception ex) { err = ex.Message; }
                try
                {
                    string json2 = Fetch(GiteeLatestApi, ua);
                    Dictionary<string, object> root2 = new JavaScriptSerializer().DeserializeObject(json2) as Dictionary<string, object>;
                    AppUpdateResult r2 = new AppUpdateResult();
                    if (Parse(root2, r2, false, "Gitee"))
                    {
                        r2.LocalVersion = CurrentVersion;
                        if (string.IsNullOrEmpty(r2.Source)) r2.Source = "Gitee";
                        gt = r2;
                    }
                }
                catch (Exception ex2) { if (err.Length == 0) err = ex2.Message; }

                AppUpdateResult chosen = null;
                if (gh != null && gt != null)
                    chosen = CompareVersions(gh.LatestVersion, gt.LatestVersion) >= 0 ? gh : gt;
                else if (gh != null) chosen = gh;
                else if (gt != null) chosen = gt;

                bool got = chosen != null;
                if (got)
                {
                    res.LatestVersion = chosen.LatestVersion;
                    res.ReleaseName = chosen.ReleaseName;
                    res.ReleaseUrl = chosen.ReleaseUrl;
                    res.PublishedAt = chosen.PublishedAt;
                    res.Notes = chosen.Notes;
                    res.FileName = chosen.FileName;
                    if (string.IsNullOrEmpty(res.FileName)) res.FileName = "ZhangwaiHub-" + res.LatestVersion + ".zip";
                    res.DownloadUrlGitHub = PickDownloadUrl(gh, true, res.LatestVersion, res.FileName);
                    res.DownloadUrlGitee = PickDownloadUrl(gt, false, res.LatestVersion, res.FileName);
                    // GitHub Release API 会给出安装包的 SHA-256 与大小；Gitee 若能拿到同一文件也按它校验
                    if (gh != null
                        && string.Equals(gh.LatestVersion, res.LatestVersion, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(gh.FileName, res.FileName, StringComparison.OrdinalIgnoreCase))
                    {
                        res.Sha256 = gh.Sha256;
                        res.PackageSize = gh.PackageSize;
                    }
                    res.DownloadUrl = res.DownloadUrlGitee.Length > 0 ? res.DownloadUrlGitee
                        : (res.DownloadUrlGitHub.Length > 0 ? res.DownloadUrlGitHub : chosen.DownloadUrl);
                    res.Source = gh != null && gt != null ? "GitHub / Gitee" : (gh != null ? "GitHub" : "Gitee");

                    // GitHub 最新 Release 自带 download_count；先记录最新版计数，再聚合历史全部安装包下载次数
                    if (gh != null && string.Equals(gh.LatestVersion, res.LatestVersion, StringComparison.OrdinalIgnoreCase) && gh.HasDownloadStats)
                    {
                        res.HasDownloadStats = true;
                        res.LatestDownloads = gh.LatestDownloads;
                    }
                    try
                    {
                        string relJson = Fetch(GitHubReleasesApi, ua);
                        long total, latest;
                        if (ParseGitHubReleasesDownloadStats(relJson, res.LatestVersion, out total, out latest))
                        {
                            res.TotalDownloads = total;
                            res.LatestDownloads = latest;
                            res.HasDownloadStats = true;
                        }
                    }
                    catch (Exception exd) { if (err.Length == 0) err = exd.Message; }
                }
                res.Ok = got;
                if (got)
                {
                    res.HasUpdate = CompareVersions(res.LatestVersion, res.LocalVersion) > 0;
                    res.UpToDate = !res.HasUpdate;
                    string stats = res.HasDownloadStats
                        ? ("，GitHub 累计下载 " + res.TotalDownloads + " 次")
                        : "";
                    res.Message = res.HasUpdate
                        ? ("发现新版本 " + res.LatestVersion + "（当前 " + res.LocalVersion + "，来源 " + res.Source + stats + "）。")
                        : ("当前已是最新版本 " + res.LocalVersion + "（来源 " + res.Source + stats + "）。");
                }
                else
                {
                    res.Message = "无法连接 GitHub 或 Gitee 更新服务，请检查网络后重试" + (err.Length > 0 ? "（" + err + "）" : "");
                }
                if (done != null) { try { done(res); } catch { } }
            });
        }

        public static bool IsUpdatePackageName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string lower = name.Trim().ToLowerInvariant();
            if (!lower.StartsWith("zhangwaihub-")) return false;
            return lower.EndsWith(".zip") || lower.EndsWith(".7z");
        }

        public static string FormatDownloadStats(long total, long latest, string latestVersion, bool hasStats)
        {
            if (!hasStats && total <= 0 && latest <= 0)
                return "下载次数：联网检查更新后显示（来源 GitHub Releases，Gitee 不公开计数）";
            string v = string.IsNullOrEmpty(latestVersion) ? "最新版" : latestVersion;
            return "GitHub 累计下载 " + total + " 次（最新版 " + v + "：" + latest + " 次；Gitee 不公开计数）";
        }

        private static string PickDownloadUrl(AppUpdateResult known, bool github, string tag, string fileName)
        {
            bool same = known != null && string.Equals(known.LatestVersion, tag, StringComparison.OrdinalIgnoreCase);
            if (same && !string.IsNullOrEmpty(known.DownloadUrl) && IsUpdatePackageName(known.FileName))
                return known.DownloadUrl;
            string name = same && !string.IsNullOrEmpty(known.FileName) ? known.FileName : fileName;
            if (string.IsNullOrEmpty(name)) name = "ZhangwaiHub-" + tag + ".zip";
            string baseUrl = github ? GitHubUrl : GiteeUrl;
            return baseUrl + "/releases/download/" + Uri.EscapeDataString(tag) + "/" + Uri.EscapeDataString(name);
        }

        private static bool Parse(Dictionary<string, object> root, AppUpdateResult res, bool github, string sourceName)
        {
            if (root == null || root.ContainsKey("message")) return false;
            object tv;
            string tag = root.TryGetValue("tag_name", out tv) && tv != null ? Convert.ToString(tv).Trim() : "";
            if (tag.Length == 0) return false;
            res.LatestVersion = tag;
            res.ReleaseName = Str(root, "name");
            res.PublishedAt = Str(root, github ? "published_at" : "created_at");
            res.Notes = CleanNotes(Str(root, "body"));
            res.Source = sourceName;
            string releaseUrl = Str(root, "html_url");
            if (releaseUrl.Length == 0 && github) releaseUrl = GitHubUrl + "/releases/tag/" + Uri.EscapeDataString(tag);
            if (releaseUrl.Length == 0) releaseUrl = GiteeUrl + "/releases/tag/" + Uri.EscapeDataString(tag);
            res.ReleaseUrl = releaseUrl;

            // 优先取 Release 里的掌外安装包（ZhangwaiHub-*），没有时再回落到其它附件与发布页。
            string download = "";
            string pickedName = "";
            string pickedSha = "";
            long pickedSize = 0;
            string fallback = "";
            string fallbackName = "";
            bool hasCountField = false;
            long latestCount = 0;
            object av;
            if (root.TryGetValue("assets", out av))
            {
                System.Collections.IEnumerable list = av as System.Collections.IEnumerable;
                if (list != null && !(list is string))
                {
                    foreach (object item in list)
                    {
                        Dictionary<string, object> a = item as Dictionary<string, object>;
                        if (a == null) continue;
                        string name = Str(a, "name");
                        string url = Str(a, "browser_download_url");
                        if (name.Length == 0) continue;
                        long dc = 0;
                        object dv;
                        if (a.TryGetValue("download_count", out dv) && dv != null)
                        {
                            hasCountField = true;
                            long.TryParse(Convert.ToString(dv), out dc);
                        }
                        if (IsUpdatePackageName(name))
                        {
                            latestCount += dc;
                            if (download.Length == 0)
                            {
                                download = url;
                                pickedName = name;
                                pickedSha = GitHubDownloadMirror.NormalizeSha256(Str(a, "digest"));
                                long sz;
                                long.TryParse(Str(a, "size"), out sz);
                                pickedSize = sz;
                            }
                        }
                        else
                        {
                            string lower = name.ToLowerInvariant();
                            if (fallback.Length == 0 && (lower.EndsWith(".zip") || lower.EndsWith(".7z") || lower.EndsWith(".exe") || lower.EndsWith(".msi")))
                            {
                                fallback = url;
                                fallbackName = name;
                            }
                        }
                    }
                }
            }
            if (download.Length == 0)
            {
                download = fallback;
                pickedName = fallbackName;
            }
            res.DownloadUrl = download.Length > 0 ? download : releaseUrl;
            res.FileName = pickedName;
            res.Sha256 = pickedSha;
            res.PackageSize = pickedSize;
            if (github && hasCountField)
            {
                res.HasDownloadStats = true;
                res.LatestDownloads = latestCount;
            }
            return true;
        }

        /// <summary>聚合 GitHub Releases 中所有掌外安装包的 download_count，用于统计软件累计下载次数。</summary>
        public static bool ParseGitHubReleasesDownloadStats(string json, string latestTag, out long totalDownloads, out long latestDownloads)
        {
            totalDownloads = 0;
            latestDownloads = 0;
            try
            {
                object rootObj = new JavaScriptSerializer().DeserializeObject(json ?? "");
                System.Collections.IEnumerable releases = rootObj as System.Collections.IEnumerable;
                if (releases == null || rootObj is string) return false;
                bool anyRelease = false;
                bool anyAsset = false;
                foreach (object item in releases)
                {
                    Dictionary<string, object> rel = item as Dictionary<string, object>;
                    if (rel == null) continue;
                    anyRelease = true;
                    string tag = Str(rel, "tag_name");
                    object av;
                    if (!rel.TryGetValue("assets", out av)) continue;
                    System.Collections.IEnumerable assets = av as System.Collections.IEnumerable;
                    if (assets == null || av is string) continue;
                    foreach (object aitem in assets)
                    {
                        Dictionary<string, object> a = aitem as Dictionary<string, object>;
                        if (a == null) continue;
                        string name = Str(a, "name");
                        if (!IsUpdatePackageName(name)) continue;
                        object dv;
                        if (!a.TryGetValue("download_count", out dv) || dv == null) continue;
                        long dc;
                        if (!long.TryParse(Convert.ToString(dv), out dc)) continue;
                        anyAsset = true;
                        totalDownloads += dc;
                        if (!string.IsNullOrEmpty(latestTag) && string.Equals(tag, latestTag, StringComparison.OrdinalIgnoreCase))
                            latestDownloads += dc;
                    }
                }
                return anyRelease && anyAsset;
            }
            catch { return false; }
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
            try { ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol | SecurityProtocolType.Tls12; } catch { }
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