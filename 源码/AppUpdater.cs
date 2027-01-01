using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    public sealed class PendingUpdate
    {
        public string Version = "";
        public string StagedDir = "";
        public string PackagePath = "";
        public string OldVersion = "";
        public string ReadyUtc = "";
    }

    /// <summary>
    /// 掌外内置在线更新：从 Gitee（优先）/ GitHub 下载安装包、校验 zip、解压到 data\update\staging-*，
    /// 写入 pending.json；可由用户立即重启安装，或在下次启动时由隐藏 PowerShell 脚本替换程序文件并自动清理旧安装包。
    /// 更新过程始终保留 data 目录（配置、设备资料、收藏等用户数据）。
    /// </summary>
    public static class AppUpdater
    {
        private static readonly object _sync = new object();
        private static readonly object _logSync = new object();
        private static bool _busy;
        private static string _status = "";

        public static event Action<string> StatusChanged;

        public static string UpdateDir { get { return Path.Combine(AppPaths.DataDir, "update"); } }
        public static string PendingPath { get { return Path.Combine(UpdateDir, "pending.json"); } }
        public static string LogPath { get { return Path.Combine(UpdateDir, "update.log"); } }
        public static bool IsBusy { get { lock (_sync) { return _busy; } } }
        public static string Status { get { lock (_sync) { return _status; } } }

        public static void Log(string message)
        {
            try
            {
                string dir = UpdateDir;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                lock (_logSync)
                    File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + (message ?? "") + "\r\n", Encoding.UTF8);
            }
            catch { }
        }

        private static void SetStatus(string status)
        {
            lock (_sync) { _status = status ?? ""; }
            Action<string> h = StatusChanged;
            if (h != null) { try { h(status ?? ""); } catch { } }
        }

        public static PendingUpdate LoadPending()
        {
            try
            {
                if (!File.Exists(PendingPath)) return null;
                string text = File.ReadAllText(PendingPath, Encoding.UTF8);
                PendingUpdate p = new JavaScriptSerializer().Deserialize<PendingUpdate>(text);
                if (p == null || string.IsNullOrEmpty(p.Version) || string.IsNullOrEmpty(p.StagedDir)) return null;
                return p;
            }
            catch { return null; }
        }

        public static void SavePending(PendingUpdate p)
        {
            if (p == null) return;
            if (!Directory.Exists(UpdateDir)) Directory.CreateDirectory(UpdateDir);
            string json = new JavaScriptSerializer().Serialize(p);
            string tmp = PendingPath + ".tmp";
            File.WriteAllText(tmp, json, Encoding.UTF8);
            if (File.Exists(PendingPath)) File.Delete(PendingPath);
            File.Move(tmp, PendingPath);
        }

        public static bool HasPendingForVersion(string version)
        {
            PendingUpdate p = LoadPending();
            if (p == null || string.IsNullOrEmpty(version)) return false;
            if (!string.Equals(p.Version, version, StringComparison.OrdinalIgnoreCase)) return false;
            string exe = FindStagedExe(p.StagedDir);
            return !string.IsNullOrEmpty(exe) && File.Exists(exe);
        }

        /// <summary>读取配置里的自动更新开关；旧配置没有该字段时默认开启。</summary>
        public static bool ReadAutoUpdateSetting()
        {
            try
            {
                if (!File.Exists(AppPaths.ConfigPath)) return true;
                string text = File.ReadAllText(AppPaths.ConfigPath, Encoding.UTF8);
                Dictionary<string, object> d = new JavaScriptSerializer().DeserializeObject(text) as Dictionary<string, object>;
                if (d == null) return true;
                object v;
                if (d.TryGetValue("AutoUpdate", out v) && v != null)
                {
                    if (v is bool) return (bool)v;
                    bool b;
                    if (bool.TryParse(Convert.ToString(v), out b)) return b;
                }
                return true;
            }
            catch { return true; }
        }

        private static bool IsUiOrTestArgs(string[] args)
        {
            if (args == null) return false;
            string[] skip = new string[] {
                "--selftest", "--aboutshot", "--eqform", "--eqshot", "--sonyshot", "--jblbrandshot",
                "--airpodsform", "--airpodsshot", "--airpodsrealshot", "--airpodsdiag",
                "--aapbridge-test", "--install-airpods-task", "--airpods-native-host", "--airpods-e2e",
                "--task-start", "--restore-bluetooth", "--record-shot", "--shot", "--demo"
            };
            for (int i = 0; i < args.Length; i++)
            {
                string a = (args[i] ?? "").Trim();
                if (a.Length == 0) continue;
                string lower = a.ToLowerInvariant();
                if (lower.StartsWith("--demo")) return true;
                for (int j = 0; j < skip.Length; j++)
                    if (lower == skip[j] || lower.StartsWith(skip[j] + "=")) return true;
            }
            return false;
        }

        /// <summary>Program.Main 启动入口调用：若已有已下载的新版本且开启自动更新，则拉起更新脚本并让当前进程退出。</summary>
        public static bool TryApplyPendingOnStartup(string[] args)
        {
            try
            {
                if (IsUiOrTestArgs(args)) return false;
                if (!ReadAutoUpdateSetting()) return false;
                PendingUpdate p = LoadPending();
                if (p == null)
                {
                    CleanupStaleOnStartup();
                    return false;
                }
                if (AppUpdateService.CompareVersions(p.Version, AppUpdateService.CurrentVersion) <= 0)
                {
                    Log("pending version is not newer (" + p.Version + " <= " + AppUpdateService.CurrentVersion + "), clearing");
                    ClearPendingAndCleanup();
                    return false;
                }
                string exe = FindStagedExe(p.StagedDir);
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
                {
                    Log("pending invalid: staged exe missing (" + p.StagedDir + "), clearing");
                    ClearPendingAndCleanup();
                    return false;
                }
                string err;
                if (!TryLaunchApply(Process.GetCurrentProcess().Id, out err))
                {
                    Log("pending apply launch failed: " + err);
                    return false;
                }
                Log("pending update launch on startup: " + p.Version);
                return true;
            }
            catch (Exception ex)
            {
                Log("TryApplyPendingOnStartup error: " + ex.Message);
                return false;
            }
        }

        public static void CleanupStaleOnStartup()
        {
            try
            {
                if (!Directory.Exists(UpdateDir)) return;
                PendingUpdate p = LoadPending();
                if (p != null && !string.IsNullOrEmpty(p.Version)
                    && AppUpdateService.CompareVersions(p.Version, AppUpdateService.CurrentVersion) > 0
                    && !string.IsNullOrEmpty(FindStagedExe(p.StagedDir)))
                {
                    CleanupUpdateCache(p.PackagePath, p.StagedDir);
                }
                else
                {
                    ClearPendingAndCleanup();
                }
            }
            catch { }
        }

        public static void ClearPendingAndCleanup()
        {
            try { if (File.Exists(PendingPath)) File.Delete(PendingPath); } catch { }
            CleanupUpdateCache("", "");
        }

        /// <summary>清理 data\update 下的旧安装包/半成品/旧解压目录，仅保留当前待安装版本相关文件。</summary>
        public static void CleanupUpdateCache(string keepPackagePath, string keepStageDir)
        {
            try
            {
                if (!Directory.Exists(UpdateDir)) return;
                string keepZip = string.IsNullOrEmpty(keepPackagePath) ? "" : Path.GetFileName(keepPackagePath);
                string keepStage = "";
                if (!string.IsNullOrEmpty(keepStageDir))
                {
                    string full = Path.GetFullPath(keepStageDir).TrimEnd('\\');
                    keepStage = Path.GetFileName(full);
                }
                foreach (string f in Directory.GetFiles(UpdateDir))
                {
                    string name = Path.GetFileName(f);
                    string lower = name.ToLowerInvariant();
                    if (lower.EndsWith(".part") || lower.EndsWith(".tmp"))
                    {
                        try { File.Delete(f); } catch { }
                        continue;
                    }
                    if (lower.EndsWith(".zip") || lower.EndsWith(".7z"))
                    {
                        if (string.IsNullOrEmpty(keepZip) || !string.Equals(name, keepZip, StringComparison.OrdinalIgnoreCase))
                            try { File.Delete(f); } catch { }
                    }
                }
                foreach (string d in Directory.GetDirectories(UpdateDir))
                {
                    string name = Path.GetFileName(d);
                    bool isStage = name.StartsWith("staging", StringComparison.OrdinalIgnoreCase);
                    bool isBackup = name.StartsWith("backup-", StringComparison.OrdinalIgnoreCase);
                    if (isStage && !string.IsNullOrEmpty(keepStage) && string.Equals(name, keepStage, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (isStage || isBackup)
                    {
                        try { Directory.Delete(d, true); } catch { }
                    }
                }
            }
            catch { }
        }

        public static string FindStagedExe(string stagedDir)
        {
            try
            {
                if (string.IsNullOrEmpty(stagedDir) || !Directory.Exists(stagedDir)) return "";
                string a = Path.Combine(stagedDir, "掌外.exe");
                if (File.Exists(a)) return a;
                string b = Path.Combine(Path.Combine(stagedDir, "掌外"), "掌外.exe");
                if (File.Exists(b)) return b;
            }
            catch { }
            return "";
        }

        private static string ResolveStagedProgramDir(string stagedDir)
        {
            string exe = FindStagedExe(stagedDir);
            if (string.IsNullOrEmpty(exe)) return "";
            return Path.GetDirectoryName(exe);
        }

        private static string ReadApplyScriptResource()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream("PeripheralBattery.apply-update.ps1"))
            {
                if (s == null) return "";
                using (StreamReader r = new StreamReader(s, Encoding.UTF8, true))
                    return r.ReadToEnd();
            }
        }

        public static void WriteApplyScript(string scriptPath)
        {
            string script = ReadApplyScriptResource();
            if (string.IsNullOrEmpty(script)) throw new Exception("更新脚本资源缺失");
            string dir = Path.GetDirectoryName(scriptPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(scriptPath, script, new UTF8Encoding(true));
        }

        public static bool TryLaunchApply(int waitPid, out string error)
        {
            error = "";
            try
            {
                PendingUpdate p = LoadPending();
                if (p == null) { error = "没有待安装的更新"; return false; }
                string sourceDir = ResolveStagedProgramDir(p.StagedDir);
                if (string.IsNullOrEmpty(sourceDir) || !File.Exists(Path.Combine(sourceDir, "掌外.exe")))
                {
                    error = "更新文件已丢失，请重新检查更新";
                    return false;
                }
                if (!Directory.Exists(UpdateDir)) Directory.CreateDirectory(UpdateDir);
                string scriptPath = Path.Combine(UpdateDir, "apply-update.ps1");
                WriteApplyScript(scriptPath);
                string psExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"System32\WindowsPowerShell\v1.0\powershell.exe");
                if (!File.Exists(psExe)) psExe = "powershell.exe";
                string target = AppPaths.ExeDir.TrimEnd('\\');
                string restartExe = Path.Combine(AppPaths.ExeDir, "掌外.exe");
                string args = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\""
                    + " -WaitPid " + waitPid
                    + " -Source \"" + sourceDir + "\""
                    + " -Target \"" + target + "\""
                    + " -WorkDir \"" + UpdateDir + "\""
                    + " -LogPath \"" + LogPath + "\""
                    + " -RestartExe \"" + restartExe + "\"";
                ProcessStartInfo psi = new ProcessStartInfo(psExe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.WorkingDirectory = UpdateDir;
                Process.Start(psi);
                SetStatus("正在重启并更新到 " + p.Version + "…");
                Log("apply script launched: pid=" + waitPid + " version=" + p.Version);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 后台下载并准备更新包。优先从 Gitee 下载，失败后依次尝试 GitHub 国内加速镜像（gh-proxy.org / ghfast.top /
        /// gh-proxy.com），最后回退 GitHub 官方直连；下载后校验大小与 GitHub Release 公布的 SHA-256（若可得）、
        /// 校验 zip 并解压暂存，成功后清理旧安装包并写入 pending.json。done(ok, message) 在后台线程回调。
        /// </summary>
        public static void DownloadAndStageAsync(AppUpdateResult res, Action<string> log, Action<bool, string> done)
        {
            if (res == null || string.IsNullOrEmpty(res.LatestVersion))
            {
                if (done != null) { try { done(false, "缺少版本信息"); } catch { } }
                return;
            }
            lock (_sync)
            {
                if (_busy)
                {
                    if (done != null) { try { done(false, "更新任务正在进行中"); } catch { } }
                    return;
                }
                _busy = true;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = false;
                string msg = "";
                Action<string> logSafe = delegate(string line)
                {
                    Log(line);
                    if (log != null) { try { log(line); } catch { } }
                };
                try
                {
                    // 已存在同版本且校验可用的暂存包：直接复用，清理旧包
                    PendingUpdate existing = LoadPending();
                    if (existing != null && string.Equals(existing.Version, res.LatestVersion, StringComparison.OrdinalIgnoreCase)
                        && !string.IsNullOrEmpty(FindStagedExe(existing.StagedDir)))
                    {
                        CleanupUpdateCache(existing.PackagePath, existing.StagedDir);
                        ok = true;
                        msg = "新版本 " + res.LatestVersion + " 已下载并准备就绪";
                        SetStatus(msg);
                        logSafe("reuse staged package " + res.LatestVersion);
                    }
                    else
                    {
                        if (!Directory.Exists(UpdateDir)) Directory.CreateDirectory(UpdateDir);
                        string fileName = SanitizeFileName(string.IsNullOrEmpty(res.FileName) ? ("ZhangwaiHub-" + res.LatestVersion + ".zip") : res.FileName);
                        if (!fileName.ToLowerInvariant().EndsWith(".zip"))
                            throw new Exception("暂不支持该更新包格式：" + fileName);
                        string packagePath = Path.Combine(UpdateDir, fileName);
                        logSafe("download begin " + res.LatestVersion + " file=" + fileName);

                        bool downloaded = false;
                        bool reusedCached = false;
                        string lastErr = "";
                        string sourceLabel = "";
                        if (File.Exists(packagePath) && IsValidUpdateZip(packagePath))
                        {
                            downloaded = true;
                            reusedCached = true;
                            sourceLabel = "本地缓存";
                            logSafe("reuse cached package " + fileName);
                        }
                        if (!downloaded)
                        {
                            List<GitHubDownloadCandidate> candidates = BuildDownloadCandidates(res);
                            string versionTag = res.LatestVersion;
                            foreach (GitHubDownloadCandidate cand in candidates)
                            {
                                string url = cand.Url;
                                string tempPath = packagePath + ".part";
                                bool movedCurrent = false;
                                try
                                {
                                    logSafe("download try [" + cand.Label + "] host=" + HostOf(url));
                                    SetStatus("正在通过 " + cand.Label + " 下载 " + versionTag + "…");
                                    DownloadToFile(url, tempPath, versionTag, delegate(long read, long total)
                                    {
                                        string pctText = total > 0 ? (" " + (int)Math.Min(99, read * 100 / total) + "%") : "";
                                        SetStatus("正在通过 " + cand.Label + " 下载 " + versionTag + "…" + pctText);
                                    });
                                    long gotSize = new FileInfo(tempPath).Length;
                                    if (res.PackageSize > 0 && gotSize != res.PackageSize)
                                        throw new Exception("更新包大小不一致（" + gotSize + "/" + res.PackageSize + "）");
                                    string gotSha = ComputeSha256File(tempPath);
                                    if (!string.IsNullOrEmpty(res.Sha256)
                                        && !string.Equals(gotSha, res.Sha256, StringComparison.OrdinalIgnoreCase))
                                        throw new Exception("更新包 SHA-256 校验未通过");
                                    if (File.Exists(packagePath)) File.Delete(packagePath);
                                    File.Move(tempPath, packagePath);
                                    movedCurrent = true;
                                    if (!IsValidUpdateZip(packagePath)) throw new Exception("下载的安装包不是有效的掌外更新包");
                                    downloaded = true;
                                    lastErr = "";
                                    sourceLabel = cand.Label;
                                    logSafe("download ok via [" + cand.Label + "] host=" + HostOf(url) + " size=" + gotSize + " sha256=" + gotSha);
                                    break;
                                }
                                catch (Exception dex)
                                {
                                    lastErr = dex.Message;
                                    logSafe("download failed [" + cand.Label + "]: " + dex.Message);
                                    try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                                    try { if (movedCurrent && File.Exists(packagePath)) File.Delete(packagePath); } catch { }
                                }
                            }
                        }
                        if (!downloaded)
                            throw new Exception("从 Gitee / GitHub 国内加速镜像 / GitHub 直连下载更新包均失败" + (lastErr.Length > 0 ? "：" + lastErr : ""));

                        SetStatus("正在校验并准备 " + res.LatestVersion + "…");
                        string stageRoot = Path.Combine(UpdateDir, "staging-" + SanitizeFileToken(res.LatestVersion));
                        string stageExe = StagePackage(packagePath, stageRoot);
                        if (string.IsNullOrEmpty(stageExe)) throw new Exception("更新包校验失败：解压后未找到 掌外.exe");
                        string sha = "";
                        try { using (SHA256 sha256 = SHA256.Create()) using (FileStream fs = File.OpenRead(packagePath)) sha = BitConverter.ToString(sha256.ComputeHash(fs)).Replace("-", ""); } catch { }
                        PendingUpdate p = new PendingUpdate();
                        p.Version = res.LatestVersion;
                        p.StagedDir = stageRoot;
                        p.PackagePath = packagePath;
                        p.OldVersion = AppUpdateService.CurrentVersion;
                        p.ReadyUtc = DateTime.UtcNow.ToString("o");
                        SavePending(p);
                        CleanupUpdateCache(packagePath, stageRoot);
                        logSafe("staged " + res.LatestVersion + " file=" + fileName + " size=" + (File.Exists(packagePath) ? new FileInfo(packagePath).Length : 0) + " sha256=" + sha + " source=" + sourceLabel + " cached=" + reusedCached);
                        ok = true;
                        msg = "新版本 " + res.LatestVersion + " 已下载并校验完成";
                        SetStatus("新版本 " + res.LatestVersion + " 已下载完成，重启或下次启动时自动更新");
                    }
                }
                catch (Exception ex)
                {
                    ok = false;
                    msg = ex.Message;
                    logSafe("update failed: " + ex.Message);
                    SetStatus("自动更新失败：" + ex.Message);
                }
                finally
                {
                    lock (_sync) { _busy = false; }
                }
                if (done != null) { try { done(ok, msg); } catch { } }
            });
        }

        private static List<GitHubDownloadCandidate> BuildDownloadCandidates(AppUpdateResult res)
        {
            List<GitHubDownloadCandidate> list = new List<GitHubDownloadCandidate>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddDownloadCandidate(list, seen, res.DownloadUrlGitee, "Gitee 国内源");
            AddDownloadCandidate(list, seen, res.DownloadUrlGitHub, "");
            AddDownloadCandidate(list, seen, res.DownloadUrl, "");
            return list;
        }

        private static void AddDownloadCandidate(List<GitHubDownloadCandidate> list, HashSet<string> seen, string url, string fixedLabel)
        {
            if (string.IsNullOrEmpty(url) || !IsPackageUrl(url) || seen.Contains(url)) return;
            if (!string.IsNullOrEmpty(fixedLabel))
            {
                if (seen.Add(url))
                {
                    list.Add(new GitHubDownloadCandidate { Url = url, Label = fixedLabel, Host = HostOf(url) });
                }
                return;
            }
            List<GitHubDownloadCandidate> expanded = GitHubDownloadMirror.Expand(url);
            for (int i = 0; i < expanded.Count; i++)
            {
                GitHubDownloadCandidate c = expanded[i];
                if (string.IsNullOrEmpty(c.Url) || !seen.Add(c.Url)) continue;
                if (string.IsNullOrEmpty(c.Label)) c.Label = HostOf(c.Url);
                list.Add(c);
            }
        }

        private static string ComputeSha256File(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
            {
                byte[] h = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(h.Length * 2);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private static void DownloadToFile(string url, string tempPath, string versionTag, Action<long, long> progress)
        {
            try { ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol | SecurityProtocolType.Tls12; } catch { }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "ZhangwaiHub/" + AppUpdateService.CurrentVersion.TrimStart('v', 'V');
            req.Accept = "*/*";
            req.Timeout = 20000;
            req.ReadWriteTimeout = 30000;
            req.AllowAutoRedirect = true;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (WebResponse resp = req.GetResponse())
            {
                string ct = "";
                try { HttpWebResponse hr = resp as HttpWebResponse; if (hr != null && hr.ContentType != null) ct = hr.ContentType; } catch { }
                if (ct.IndexOf("text/html", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new Exception("下载线路返回了网页而不是更新包");
                long total = resp.ContentLength;
                using (Stream input = resp.GetResponseStream())
                using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buf = new byte[65536];
                    long read = 0;
                    int lastPct = -2;
                    DateTime lastNotify = DateTime.MinValue;
                    int n;
                    while ((n = input.Read(buf, 0, buf.Length)) > 0)
                    {
                        fs.Write(buf, 0, n);
                        read += n;
                        int pct = total > 0 ? (int)Math.Min(99, read * 100 / total) : -1;
                        if (pct != lastPct && (pct < 0 || lastPct < 0 || pct - lastPct >= 2 || DateTime.UtcNow - lastNotify > TimeSpan.FromMilliseconds(350)))
                        {
                            lastPct = pct;
                            lastNotify = DateTime.UtcNow;
                            if (progress != null) { try { progress(read, total); } catch { } }
                        }
                    }
                    fs.Flush();
                    if (read < 50000) throw new Exception("更新包过小（" + read + " 字节）");
                    if (total > 0 && read < total) throw new Exception("下载不完整（" + read + "/" + total + "）");
                }
            }
        }

        public static string StagePackage(string zipPath, string stageRoot)
        {
            if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath)) throw new Exception("安装包不存在");
            if (Directory.Exists(stageRoot)) Directory.Delete(stageRoot, true);
            Directory.CreateDirectory(stageRoot);
            using (ZipArchive zip = ZipFile.OpenRead(zipPath))
            {
                bool hasExe = false;
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    string full = (e.FullName ?? "").Replace('\\', '/');
                    if (full.Length == 0) continue;
                    if (full.StartsWith("/") || full.IndexOf("..", StringComparison.Ordinal) >= 0 || full.IndexOf(':') >= 0)
                        throw new Exception("更新包包含异常路径");
                    string lower = full.ToLowerInvariant();
                    if (lower == "掌外/掌外.exe" || lower == "掌外.exe") hasExe = true;
                }
                if (!hasExe) throw new Exception("更新包内未找到 掌外.exe");
            }
            ZipFile.ExtractToDirectory(zipPath, stageRoot);
            string exe = FindStagedExe(stageRoot);
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) throw new Exception("更新包解压后未找到 掌外.exe");
            return exe;
        }

        private static bool IsValidUpdateZip(string zipPath)
        {
            try
            {
                if (!File.Exists(zipPath)) return false;
                using (ZipArchive zip = ZipFile.OpenRead(zipPath))
                {
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        string full = (e.FullName ?? "").Replace('\\', '/').ToLowerInvariant();
                        if (full == "掌外/掌外.exe" || full == "掌外.exe") return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool IsPackageUrl(string url)
        {
            try
            {
                if (string.IsNullOrEmpty(url)) return false;
                Uri u;
                if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
                string path = u.AbsolutePath.ToLowerInvariant();
                return path.EndsWith(".zip") || path.EndsWith(".7z");
            }
            catch { return false; }
        }

        private static string HostOf(string url)
        {
            try { return new Uri(url).Host; } catch { return "?"; }
        }

        private static string SanitizeFileName(string name)
        {
            name = Path.GetFileName((name ?? "").Trim());
            if (name.Length == 0) return "";
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name;
        }

        private static string SanitizeFileToken(string token)
        {
            token = (token ?? "").Trim();
            StringBuilder sb = new StringBuilder();
            foreach (char c in token)
            {
                if (char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_') sb.Append(c);
                else sb.Append('_');
            }
            return sb.Length > 0 ? sb.ToString() : "new";
        }

        /// <summary>更新自检：验证下载计数解析、zip 校验解压与 apply-update.ps1 复制/保留 data/清理旧包流程。</summary>
        public static bool SelfTest(out string detail)
        {
            detail = "";
            string root = Path.Combine(Path.GetTempPath(), "zw_updater_selftest_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                // 1) 下载计数聚合
                string sample = "[{\"tag_name\":\"v1.0.5\",\"assets\":[{\"name\":\"ZhangwaiHub-v1.0.5.zip\",\"download_count\":4}]},"
                    + "{\"tag_name\":\"v1.0.4\",\"assets\":[{\"name\":\"ZhangwaiHub-v1.0.4.zip\",\"download_count\":7}]},"
                    + "{\"tag_name\":\"v1.0.0\",\"assets\":[{\"name\":\"ZhangwaiHub-v1.0.0.zip\",\"download_count\":1}]}]";
                long total, latest;
                bool statsOk = AppUpdateService.ParseGitHubReleasesDownloadStats(sample, "v1.0.5", out total, out latest)
                    && total == 12 && latest == 4;

                // 2) 制作测试安装包并校验/解压
                string zipSource = Path.Combine(root, "zipSource");
                string appDirInZip = Path.Combine(zipSource, "掌外");
                string engineDir = Path.Combine(appDirInZip, "engine");
                Directory.CreateDirectory(engineDir);
                File.WriteAllText(Path.Combine(appDirInZip, "掌外.exe"), "NEW-EXE");
                File.WriteAllText(Path.Combine(appDirInZip, "new-feature.txt"), "new");
                File.WriteAllText(Path.Combine(engineDir, "new.dll"), "new-dll");
                Directory.CreateDirectory(Path.Combine(appDirInZip, "data"));
                File.WriteAllText(Path.Combine(appDirInZip, "data", "should-not-copy.txt"), "x");
                string zipPath = Path.Combine(root, "ZhangwaiHub-v9.9.9.zip");
                ZipFile.CreateFromDirectory(zipSource, zipPath);
                string updateWork = Path.Combine(root, "work");
                Directory.CreateDirectory(updateWork);
                string stageRoot = Path.Combine(updateWork, "staging-v9.9.9");
                string stagedExe = StagePackage(zipPath, stageRoot);
                bool stageOk = File.Exists(stagedExe) && File.ReadAllText(stagedExe) == "NEW-EXE"
                    && File.Exists(Path.Combine(stageRoot, "掌外", "engine", "new.dll"));

                // 3) apply-update.ps1 副本更新流程：替换程序、保留 data、清理旧安装包与暂存目录、不重启
                string targetDir = Path.Combine(root, "target");
                Directory.CreateDirectory(Path.Combine(targetDir, "engine", "taskbar"));
                Directory.CreateDirectory(Path.Combine(targetDir, "data"));
                File.WriteAllText(Path.Combine(targetDir, "掌外.exe"), "OLD-EXE");
                File.WriteAllText(Path.Combine(targetDir, "keep.txt"), "keep");
                File.WriteAllText(Path.Combine(targetDir, "data", "config.json"), "{\"AutoUpdate\":true}");
                File.WriteAllText(Path.Combine(targetDir, "engine", "taskbar", "old.dll"), "old-dll");
                File.WriteAllText(Path.Combine(updateWork, "ZhangwaiHub-v1.0.5.zip"), "old-zip");
                File.WriteAllText(Path.Combine(updateWork, "ZhangwaiHub-v9.9.9.zip.part"), "part");
                File.WriteAllText(Path.Combine(updateWork, "pending.json"), "{\"Version\":\"v9.9.9\"}");
                Directory.CreateDirectory(Path.Combine(updateWork, "staging-v1.0.5"));
                Directory.CreateDirectory(Path.Combine(updateWork, "backup-old"));
                string scriptPath = Path.Combine(updateWork, "apply-update.ps1");
                WriteApplyScript(scriptPath);
                string logPath = Path.Combine(updateWork, "update.log");
                string psExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"System32\WindowsPowerShell\v1.0\powershell.exe");
                string psArgs = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\""
                    + " -WaitPid 0 -Source \"" + Path.GetDirectoryName(stagedExe) + "\" -Target \"" + targetDir + "\""
                    + " -WorkDir \"" + updateWork + "\" -LogPath \"" + logPath + "\" -RestartExe \"" + Path.Combine(targetDir, "掌外.exe") + "\" -NoRestart";
                ProcessStartInfo psi = new ProcessStartInfo(psExe, psArgs);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                bool scriptOk = false;
                int exitCode = -1;
                using (Process p = Process.Start(psi))
                {
                    if (!p.WaitForExit(30000)) { try { p.Kill(); } catch { } }
                    else exitCode = p.ExitCode;
                }
                bool exeOk = File.Exists(Path.Combine(targetDir, "掌外.exe")) && File.ReadAllText(Path.Combine(targetDir, "掌外.exe")) == "NEW-EXE";
                bool featureOk = File.Exists(Path.Combine(targetDir, "new-feature.txt"));
                bool dllOk = File.Exists(Path.Combine(targetDir, "engine", "new.dll")) && File.Exists(Path.Combine(targetDir, "engine", "taskbar", "old.dll"));
                bool keepOk = File.Exists(Path.Combine(targetDir, "keep.txt")) && File.ReadAllText(Path.Combine(targetDir, "keep.txt")) == "keep";
                bool dataOk = File.ReadAllText(Path.Combine(targetDir, "data", "config.json")).Contains("AutoUpdate")
                    && !File.Exists(Path.Combine(targetDir, "data", "should-not-copy.txt"));
                bool cleanupOk = !File.Exists(Path.Combine(updateWork, "ZhangwaiHub-v1.0.5.zip"))
                    && !File.Exists(Path.Combine(updateWork, "ZhangwaiHub-v9.9.9.zip.part"))
                    && !File.Exists(Path.Combine(updateWork, "pending.json"))
                    && !Directory.Exists(Path.Combine(updateWork, "staging-v1.0.5"))
                    && !Directory.Exists(Path.Combine(updateWork, "backup-old"));
                bool logOk = File.Exists(logPath) && File.ReadAllText(logPath).Contains("update applied ok");
                scriptOk = exitCode == 0 && exeOk && featureOk && dllOk && keepOk && dataOk && cleanupOk && logOk;

                // 4) GitHub 国内加速候选：镜像优先、直连兜底；非 GitHub 地址不改写；已是镜像地址不重复套娃
                string ghSample = "https://github.com/20200505-1/zhangwai/releases/download/v1.0.10/ZhangwaiHub-v1.0.10.zip";
                List<GitHubDownloadCandidate> ghCands = GitHubDownloadMirror.Expand(ghSample);
                bool mirrorOk = ghCands.Count >= 3
                    && ghCands[0].Url == "https://gh-proxy.org/" + ghSample && ghCands[0].IsMirror
                    && ghCands[1].Url == "https://ghfast.top/" + ghSample && ghCands[1].IsMirror
                    && ghCands[ghCands.Count - 1].Url == ghSample && !ghCands[ghCands.Count - 1].IsMirror;
                bool alreadyOk = false;
                if (ghCands.Count > 0)
                {
                    List<GitHubDownloadCandidate> again = GitHubDownloadMirror.Expand(ghCands[0].Url);
                    alreadyOk = again.Count == 1 && again[0].Url == ghCands[0].Url && again[0].IsMirror;
                }
                List<GitHubDownloadCandidate> giteeCands = GitHubDownloadMirror.Expand("https://gitee.com/MrZhaoik/zhangwai/releases/download/v1.0.10/ZhangwaiHub-v1.0.10.zip");
                bool nonGhOk = giteeCands.Count == 1 && !giteeCands[0].IsMirror && giteeCands[0].Url.StartsWith("https://gitee.com/", StringComparison.OrdinalIgnoreCase);
                bool shaOk = GitHubDownloadMirror.NormalizeSha256("sha256:" + new string('a', 64)) == new string('a', 64)
                    && GitHubDownloadMirror.NormalizeSha256("bad") == "";
                bool mirrorTestOk = mirrorOk && alreadyOk && nonGhOk && shaOk;

                detail = "stats=" + statsOk + "(" + total + "/" + latest + ") stage=" + stageOk
                    + " script=" + scriptOk + "(exit=" + exitCode + " exe=" + exeOk + " feature=" + featureOk + " dll=" + dllOk
                    + " keep=" + keepOk + " data=" + dataOk + " cleanup=" + cleanupOk + " log=" + logOk + ")"
                    + " mirror=" + mirrorTestOk + "(order=" + mirrorOk + " nodupe=" + alreadyOk + " nongh=" + nonGhOk + " sha=" + shaOk + ")";
                return statsOk && stageOk && scriptOk && mirrorTestOk;
            }
            catch (Exception ex)
            {
                detail = "error=" + ex.Message;
                return false;
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }
    }
}