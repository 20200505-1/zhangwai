using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PeripheralBattery
{
    /// <summary>v18.62：清理项占用统计。</summary>
    public sealed class CleanupCategory
    {
        public string Key = "";
        public string Label = "";
        public long Bytes;
        public int Files;
    }

    public sealed class CleanupScanResult
    {
        public readonly List<CleanupCategory> Categories = new List<CleanupCategory>();
        public long TotalBytes;
        public int TotalFiles;

        public string DetailLine
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < Categories.Count; i++)
                {
                    CleanupCategory c = Categories[i];
                    if (i > 0) sb.Append(" · ");
                    sb.Append(c.Label).Append(' ').Append(CleanupService.FormatBytes(c.Bytes));
                }
                return sb.ToString();
            }
        }

        public string Signature
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                sb.Append(TotalBytes).Append('|').Append(TotalFiles);
                for (int i = 0; i < Categories.Count; i++)
                    sb.Append('|').Append(Categories[i].Key).Append(':').Append(Categories[i].Bytes).Append(':').Append(Categories[i].Files);
                return sb.ToString();
            }
        }
    }

    public sealed class CleanupResult
    {
        public long FreedBytes;
        public int RemovedFiles;
        public int SkippedFiles;
        public readonly List<CleanupCategory> Categories = new List<CleanupCategory>();

        public string Message
        {
            get
            {
                if (RemovedFiles <= 0)
                    return SkippedFiles > 0
                        ? "没有可释放的缓存与垃圾文件（" + SkippedFiles + " 个文件被占用，已跳过）"
                        : "当前没有可清理的缓存与垃圾文件，已整理内存";
                StringBuilder sb = new StringBuilder();
                sb.Append("已清理 ").Append(RemovedFiles).Append(" 个文件，释放 ").Append(CleanupService.FormatBytes(FreedBytes));
                StringBuilder parts = new StringBuilder();
                for (int i = 0; i < Categories.Count; i++)
                {
                    CleanupCategory c = Categories[i];
                    if (c.Bytes <= 0 && c.Files <= 0) continue;
                    if (parts.Length > 0) parts.Append(" · ");
                    parts.Append(c.Label).Append(' ').Append(CleanupService.FormatBytes(c.Bytes));
                }
                if (parts.Length > 0) sb.Append("（").Append(parts).Append("）");
                if (SkippedFiles > 0) sb.Append("；").Append(SkippedFiles).Append(" 个文件被占用已跳过");
                sb.Append(" · 已整理内存");
                return sb.ToString();
            }
        }
    }

    /// <summary>
    /// v18.62：掌外自带的缓存与垃圾清理。只处理本软件自己的缓存 / 日志 / 临时残留，
    /// 以及 Windows 用户临时目录中 7 天前且未被占用的过期临时文件；不动配置、设备资料、插件与用户文件。
    /// </summary>
    public static class CleanupService
    {
        private static readonly object _sync = new object();
        private const long LogAutoTrimBytes = 1536L * 1024L;
        private const long LyricsCacheHighBytes = 48L * 1024L * 1024L;
        private const long LyricsCacheLowBytes = 28L * 1024L * 1024L;
        private const int SystemJunkAgeDays = 7;
        private const int OwnTempAgeHours = 24;

        private static readonly string[] AppJunkPatterns = { "*.tmp", "*.bak", "*.old", "*.dmp", "*.log" };

        public static string FormatBytes(long bytes)
        {
            if (bytes >= 1073741824L) return (bytes / 1073741824.0).ToString("0.00") + " GB";
            if (bytes >= 1048576L) return (bytes / 1048576.0).ToString("0.00") + " MB";
            if (bytes >= 1024L) return (bytes / 1024.0).ToString("0.0") + " KB";
            return bytes + " B";
        }

        private static string LocalStateDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZhangwaiHub"); }
        }

        private static string LyricsCacheDir
        {
            get { return Path.Combine(AppPaths.DataDir, "lyrics_cache"); }
        }

        private static string TempDir
        {
            get { return Path.GetTempPath(); }
        }

        /// <summary>本软件在 %TEMP% 下的已知临时残留文件名（不含日志与用户/调试截图）。</summary>
        private static bool IsOwnTempName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.ToLowerInvariant();
            return n.StartsWith("zw-airpods-")
                || n.StartsWith("zw_airpods_e2e")
                || n == "zw_eq_shot.png"
                || n.StartsWith("ew_selftest_")
                || n == "zw_lyrics_tmp";
        }

        /// <summary>本软件在 %TEMP% 下产生的日志 / 崩溃 / 自检输出文件名（用于从系统临时垃圾中排除，避免重复统计）。</summary>
        private static bool IsOwnLogTempName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.ToLowerInvariant();
            return n == "zwei_taskbar_tap.log" || n == "peripheral_battery_crash.txt" || n == "peripheral_battery_selftest.txt";
        }

        private static bool IsOwnTempAnyName(string name)
        {
            return IsOwnTempName(name) || IsOwnLogTempName(name);
        }

        private static List<string> OwnLogFiles()
        {
            List<string> list = new List<string>();
            list.Add(AppPaths.LogPath);
            list.Add(Path.Combine(LocalStateDir, "airpods-audio.log"));
            list.Add(Path.Combine(TempDir, "zwei_taskbar_tap.log"));
            list.Add(Path.Combine(TempDir, "peripheral_battery_crash.txt"));
            list.Add(Path.Combine(TempDir, "peripheral_battery_selftest.txt"));
            return list;
        }

        private static long MeasureFile(string path, out bool exists)
        {
            exists = false;
            try
            {
                if (!File.Exists(path)) return 0;
                FileInfo fi = new FileInfo(path);
                exists = true;
                return fi.Length;
            }
            catch { return 0; }
        }

        private static long MeasureDir(string dir, out int files)
        {
            files = 0;
            long total = 0;
            try
            {
                if (!Directory.Exists(dir)) return 0;
                string[] list = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
                for (int i = 0; i < list.Length; i++)
                {
                    try { total += new FileInfo(list[i]).Length; files++; }
                    catch { }
                }
            }
            catch { }
            return total;
        }

        private static List<string> FindOwnTempItems()
        {
            List<string> list = new List<string>();
            try
            {
                string dir = TempDir;
                foreach (string path in Directory.GetFiles(dir))
                {
                    if (IsOwnTempName(Path.GetFileName(path))) list.Add(path);
                }
                foreach (string path in Directory.GetDirectories(dir))
                {
                    if (IsOwnTempName(Path.GetFileName(path))) list.Add(path);
                }
            }
            catch { }
            return list;
        }

        private static long MeasurePath(string path, out int files)
        {
            files = 0;
            try
            {
                if (File.Exists(path))
                {
                    FileInfo fi = new FileInfo(path);
                    files = 1;
                    return fi.Length;
                }
                if (Directory.Exists(path))
                {
                    int cnt;
                    long len = MeasureDir(path, out cnt);
                    files = cnt;
                    return len;
                }
            }
            catch { }
            return 0;
        }

        private static List<string> FindAppJunkFiles()
        {
            List<string> list = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] dirs = { AppPaths.ExeDir, AppPaths.DataDir };
            for (int d = 0; d < dirs.Length; d++)
            {
                string dir = dirs[d];
                for (int p = 0; p < AppJunkPatterns.Length; p++)
                {
                    try
                    {
                        foreach (string f in Directory.GetFiles(dir, AppJunkPatterns[p], SearchOption.TopDirectoryOnly))
                        {
                            if (string.Equals(f, AppPaths.LogPath, StringComparison.OrdinalIgnoreCase)) continue;
                            if (seen.Add(f)) list.Add(f);
                        }
                    }
                    catch { }
                }
            }
            return list;
        }

        private static List<string> FindOldSystemTempFiles()
        {
            List<string> list = new List<string>();
            try
            {
                DateTime cutoff = DateTime.UtcNow.AddDays(-SystemJunkAgeDays);
                foreach (string path in Directory.GetFiles(TempDir))
                {
                    try
                    {
                        string name = Path.GetFileName(path);
                        if (IsOwnTempAnyName(name)) continue;
                        FileInfo fi = new FileInfo(path);
                        if (fi.LastWriteTimeUtc < cutoff) list.Add(path);
                    }
                    catch { }
                }
            }
            catch { }
            return list;
        }

        /// <summary>只读扫描：统计歌词封面缓存、运行日志、临时残留、目录残留与系统临时垃圾的占用。</summary>
        public static CleanupScanResult Scan()
        {
            CleanupScanResult r = new CleanupScanResult();

            CleanupCategory lyrics = new CleanupCategory();
            lyrics.Key = "lyrics"; lyrics.Label = "歌词封面";
            int lf;
            lyrics.Bytes = MeasureDir(LyricsCacheDir, out lf); lyrics.Files = lf;
            r.Categories.Add(lyrics);

            CleanupCategory logs = new CleanupCategory();
            logs.Key = "logs"; logs.Label = "运行日志";
            List<string> logFiles = OwnLogFiles();
            for (int i = 0; i < logFiles.Count; i++)
            {
                bool ex;
                long len = MeasureFile(logFiles[i], out ex);
                if (ex) { logs.Bytes += len; logs.Files++; }
            }
            r.Categories.Add(logs);

            CleanupCategory ownTemp = new CleanupCategory();
            ownTemp.Key = "temp"; ownTemp.Label = "临时残留";
            List<string> ownTempItems = FindOwnTempItems();
            for (int i = 0; i < ownTempItems.Count; i++)
            {
                int cnt;
                long len = MeasurePath(ownTempItems[i], out cnt);
                ownTemp.Bytes += len; ownTemp.Files += cnt;
            }
            r.Categories.Add(ownTemp);

            CleanupCategory appJunk = new CleanupCategory();
            appJunk.Key = "app"; appJunk.Label = "目录残留";
            List<string> appJunkFiles = FindAppJunkFiles();
            for (int i = 0; i < appJunkFiles.Count; i++)
            {
                bool ex;
                long len = MeasureFile(appJunkFiles[i], out ex);
                if (ex) { appJunk.Bytes += len; appJunk.Files++; }
            }
            r.Categories.Add(appJunk);

            CleanupCategory sys = new CleanupCategory();
            sys.Key = "sys"; sys.Label = "系统临时";
            List<string> sysFiles = FindOldSystemTempFiles();
            for (int i = 0; i < sysFiles.Count; i++)
            {
                bool ex;
                long len = MeasureFile(sysFiles[i], out ex);
                if (ex) { sys.Bytes += len; sys.Files++; }
            }
            r.Categories.Add(sys);

            for (int i = 0; i < r.Categories.Count; i++)
            {
                r.TotalBytes += r.Categories[i].Bytes;
                r.TotalFiles += r.Categories[i].Files;
            }
            return r;
        }

        private static void Track(CleanupResult res, CleanupCategory cat, long bytes)
        {
            res.FreedBytes += bytes;
            res.RemovedFiles++;
            int idx = res.Categories.FindIndex(delegate(CleanupCategory c) { return c.Key == cat.Key; });
            CleanupCategory target;
            if (idx >= 0) target = res.Categories[idx];
            else
            {
                target = new CleanupCategory();
                target.Key = cat.Key; target.Label = cat.Label;
                res.Categories.Add(target);
            }
            target.Bytes += bytes;
            target.Files++;
        }

        private static CleanupCategory EnsureCategory(CleanupResult res, string key, string label)
        {
            for (int i = 0; i < res.Categories.Count; i++)
                if (res.Categories[i].Key == key) return res.Categories[i];
            CleanupCategory c = new CleanupCategory();
            c.Key = key; c.Label = label;
            res.Categories.Add(c);
            return c;
        }

        private static bool TryDeleteFile(string path, CleanupResult res, CleanupCategory cat)
        {
            try
            {
                if (!File.Exists(path)) return true;
                long len = 0;
                try { len = new FileInfo(path).Length; } catch { }
                File.Delete(path);
                Track(res, cat, len);
                return true;
            }
            catch { return false; }
        }

        private static bool TryTruncateFile(string path, CleanupResult res, CleanupCategory cat)
        {
            try
            {
                if (!File.Exists(path)) return true;
                long len = new FileInfo(path).Length;
                if (len <= 0) return true;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                    fs.SetLength(0);
                Track(res, cat, len);
                return true;
            }
            catch { return false; }
        }

        /// <summary>手动「一键优化」：清理上述可安全清理的缓存与垃圾文件，并整理内存。</summary>
        public static CleanupResult Optimize(bool includeSystemJunk)
        {
            CleanupResult res = new CleanupResult();
            lock (_sync)
            {
                // 1) 歌词与封面缓存（整目录清空，下次播放自动按需重新缓存）
                CleanupCategory lyrics = EnsureCategory(res, "lyrics", "歌词封面");
                try
                {
                    if (Directory.Exists(LyricsCacheDir))
                    {
                        foreach (string f in Directory.GetFiles(LyricsCacheDir))
                        {
                            if (!TryDeleteFile(f, res, lyrics)) res.SkippedFiles++;
                        }
                    }
                }
                catch { }

                // 2) 运行日志：poll.log 截断（正在写入也能安全清空），其余日志文件删除
                CleanupCategory logs = EnsureCategory(res, "logs", "运行日志");
                List<string> logFiles = OwnLogFiles();
                for (int i = 0; i < logFiles.Count; i++)
                {
                    try
                    {
                        if (!File.Exists(logFiles[i])) continue;
                        if (string.Equals(logFiles[i], AppPaths.LogPath, StringComparison.OrdinalIgnoreCase))
                        {
                            if (!TryTruncateFile(logFiles[i], res, logs) && !TryDeleteFile(logFiles[i], res, logs)) res.SkippedFiles++;
                        }
                        else
                        {
                            if (!TryDeleteFile(logFiles[i], res, logs))
                            {
                                if (!TryTruncateFile(logFiles[i], res, logs)) res.SkippedFiles++;
                            }
                        }
                    }
                    catch { res.SkippedFiles++; }
                }

                // 3) 本软件临时残留
                CleanupCategory ownTemp = EnsureCategory(res, "temp", "临时残留");
                List<string> ownTempItems = FindOwnTempItems();
                for (int i = 0; i < ownTempItems.Count; i++)
                {
                    string path = ownTempItems[i];
                    try
                    {
                        if (File.Exists(path))
                        {
                            // 引擎日志可能被任务栏进程占用：先尝试删除，失败再尝试清空
                            if (!TryDeleteFile(path, res, ownTemp))
                            {
                                if (!TryTruncateFile(path, res, ownTemp)) res.SkippedFiles++;
                            }
                        }
                        else if (Directory.Exists(path))
                        {
                            string[] inner = Directory.GetFiles(path, "*", SearchOption.AllDirectories);
                            for (int k = 0; k < inner.Length; k++)
                                if (!TryDeleteFile(inner[k], res, ownTemp)) res.SkippedFiles++;
                            try { Directory.Delete(path, true); } catch { }
                        }
                    }
                    catch { }
                }

                // 4) 安装目录 / data 目录中的临时、备份、转储残留
                CleanupCategory appJunk = EnsureCategory(res, "app", "目录残留");
                List<string> appJunkFiles = FindAppJunkFiles();
                for (int i = 0; i < appJunkFiles.Count; i++)
                {
                    if (!TryDeleteFile(appJunkFiles[i], res, appJunk)) res.SkippedFiles++;
                }

                // 5) 系统临时目录中 7 天前且未被占用的过期文件
                if (includeSystemJunk)
                {
                    CleanupCategory sys = EnsureCategory(res, "sys", "系统临时");
                    List<string> sysFiles = FindOldSystemTempFiles();
                    for (int i = 0; i < sysFiles.Count; i++)
                    {
                        try
                        {
                            string path = sysFiles[i];
                            FileInfo fi = new FileInfo(path);
                            long len = fi.Length;
                            File.Delete(path);
                            Track(res, sys, len);
                        }
                        catch { /* 正被占用的系统临时文件直接跳过，不计入跳过数以免提示嘈杂 */ }
                    }
                }
            }
            try { MemoryTidy.Trim(0); } catch { }
            return res;
        }

        /// <summary>
        /// 自动维护（后台静默执行，可在设置里关闭）：
        /// 截断超过 1.5 MB 的 poll.log；歌词封面缓存超过 48 MB 时按最旧优先清到 28 MB 以下；
        /// 清理 1 天前本软件临时残留，以及 Windows 临时目录中 7 天前的过期文件。
        /// </summary>
        public static void MaintainQuietly()
        {
            lock (_sync)
            {
                try
                {
                    if (File.Exists(AppPaths.LogPath))
                    {
                        FileInfo fi = new FileInfo(AppPaths.LogPath);
                        if (fi.Length > LogAutoTrimBytes)
                        {
                            using (FileStream fs = new FileStream(AppPaths.LogPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                                fs.SetLength(0);
                        }
                    }
                }
                catch { }

                try
                {
                    if (Directory.Exists(LyricsCacheDir))
                    {
                        List<FileInfo> files = new List<FileInfo>();
                        long total = 0;
                        foreach (string f in Directory.GetFiles(LyricsCacheDir))
                        {
                            try { FileInfo fi = new FileInfo(f); files.Add(fi); total += fi.Length; }
                            catch { }
                        }
                        if (total > LyricsCacheHighBytes)
                        {
                            files.Sort(delegate(FileInfo a, FileInfo b) { return a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc); });
                            for (int i = 0; i < files.Count && total > LyricsCacheLowBytes; i++)
                            {
                                try { long len = files[i].Length; files[i].Delete(); total -= len; }
                                catch { }
                            }
                        }
                    }
                }
                catch { }

                CleanupResult tmp = new CleanupResult();
                CleanupCategory ownTemp = EnsureCategory(tmp, "temp", "临时残留");
                CleanupCategory sys = EnsureCategory(tmp, "sys", "系统临时");
                try
                {
                    DateTime ownCutoff = DateTime.UtcNow.AddHours(-OwnTempAgeHours);
                    List<string> items = FindOwnTempItems();
                    for (int i = 0; i < items.Count; i++)
                    {
                        try
                        {
                            string path = items[i];
                            if (File.Exists(path))
                            {
                                if (new FileInfo(path).LastWriteTimeUtc < ownCutoff) TryDeleteFile(path, tmp, ownTemp);
                            }
                            else if (Directory.Exists(path))
                            {
                                if (new DirectoryInfo(path).LastWriteTimeUtc < ownCutoff) Directory.Delete(path, true);
                            }
                        }
                        catch { }
                    }
                }
                catch { }

                try
                {
                    List<string> sysFiles = FindOldSystemTempFiles();
                    for (int i = 0; i < sysFiles.Count; i++)
                    {
                        try
                        {
                            long len = new FileInfo(sysFiles[i]).Length;
                            File.Delete(sysFiles[i]);
                            Track(tmp, sys, len);
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }
    }
}