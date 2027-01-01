using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace PeripheralBattery
{
    /// <summary>
    /// 单文件 exe 运行时资源包：构建时把 engine / CompatEngine / plugins-repo / 空 plugins 占位与索引等随包资源
    /// 压缩后内嵌到主程序；插件本体不预装，由插件市场按设备识别或手动点击从 plugins-repo / 在线索引按需安装。
    /// 用户只下载一个 掌外.exe 时，首次运行自动解压到 exe 所在目录（不可写时退回
    /// %LOCALAPPDATA%\ZhangwaiHub\runtime），之后所有现有代码仍从 AppPaths.AssetDir 读取随包资源。
    /// 完整压缩包安装目录没有 .runtime-bundle 标记，不会被这里覆盖，保持原有行为。
    /// </summary>
    internal static class RuntimeBundle
    {
        private const string ResourceName = "PeripheralBattery.runtime.zip";
        private const string MarkerName = ".runtime-bundle";
        private static readonly object Gate = new object();
        private static bool _done;
        private static bool _ok;

        public static bool Ensure()
        {
            lock (Gate)
            {
                if (_done) return _ok;
                _done = true;
                try { _ok = EnsureCore(); }
                catch { _ok = false; }
                return _ok;
            }
        }

        private static bool EnsureCore()
        {
            string exeDir = AppPaths.ExeDir;
            string stamp = BuildStamp();
            string exeMarker = Path.Combine(exeDir, MarkerName);
            bool exeHasRuntime = HasRuntime(exeDir);

            // 完整包 / 旧安装目录：已有随包资源且没有单文件解压标记，完全不改动。
            if (exeHasRuntime && !File.Exists(exeMarker))
            {
                AppPaths.AssetDir = exeDir;
                return true;
            }
            // 单文件首次运行或更新了 exe：解压内嵌运行时到 exe 所在目录。
            if (exeHasRuntime && ReadMarker(exeMarker) == stamp)
            {
                AppPaths.AssetDir = exeDir;
                return true;
            }
            if (!exeHasRuntime || File.Exists(exeMarker))
            {
                if (TryExtractTo(exeDir, stamp))
                {
                    AppPaths.AssetDir = exeDir;
                    return true;
                }
            }

            // exe 所在目录不可写（如 Program Files）：退回用户目录的固定运行时目录。
            string fallback = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZhangwaiHub"), "runtime");
            string fallbackMarker = Path.Combine(fallback, MarkerName);
            if (HasRuntime(fallback) && ReadMarker(fallbackMarker) == stamp)
            {
                AppPaths.AssetDir = fallback;
                return true;
            }
            if (TryExtractTo(fallback, stamp))
            {
                AppPaths.AssetDir = fallback;
                return true;
            }
            AppPaths.AssetDir = exeDir;
            return false;
        }

        private static string BuildStamp()
        {
            string exePath = "";
            try
            {
                Assembly a = Assembly.GetEntryAssembly();
                if (a != null && !string.IsNullOrEmpty(a.Location)) exePath = a.Location;
            }
            catch { }
            if (string.IsNullOrEmpty(exePath)) exePath = Path.Combine(AppPaths.ExeDir, "掌外.exe");
            long len = 0;
            long ticks = 0;
            try
            {
                FileInfo fi = new FileInfo(exePath);
                if (fi.Exists) { len = fi.Length; ticks = fi.LastWriteTimeUtc.Ticks; }
            }
            catch { }
            string ver = "";
            try { ver = AppUpdateService.CurrentVersion ?? ""; } catch { }
            return "bundle1|" + ver + "|" + len + "|" + ticks;
        }

        private static string ReadMarker(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8).Trim() : ""; }
            catch { return ""; }
        }

        private static bool HasRuntime(string dir)
        {
            try
            {
                return File.Exists(Path.Combine(dir, Path.Combine(Path.Combine("engine", "taskbar"), "ZweiTaskbarTap.dll")))
                    && File.Exists(Path.Combine(dir, Path.Combine("CompatEngine", "headsetcontrol.exe")))
                    && File.Exists(Path.Combine(dir, Path.Combine("CompatEngine", "WirelessBattery.exe")))
                    && File.Exists(Path.Combine(dir, Path.Combine("plugins-repo", "plugins-index.json")))
                    && File.Exists(Path.Combine(dir, "letmedrive-index.txt"))
                    && File.Exists(Path.Combine(dir, "compat-index-seed.txt"))
                    && Directory.Exists(Path.Combine(dir, "plugins"));
            }
            catch { return false; }
        }

        private static bool TryExtractTo(string dir, string stamp)
        {
            string marker = Path.Combine(dir, MarkerName);
            try
            {
                using (Stream res = typeof(RuntimeBundle).Assembly.GetManifestResourceStream(ResourceName))
                {
                    if (res == null) return false;
                    Directory.CreateDirectory(dir);
                    // 先写“解压中”标记：若中途失败，下次启动仍会继续重试而不是误判为完整包。
                    File.WriteAllText(marker, "extracting", new UTF8Encoding(false));
                    string root = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    using (ZipArchive zip = new ZipArchive(res, ZipArchiveMode.Read))
                    {
                        for (int i = 0; i < zip.Entries.Count; i++)
                        {
                            ZipArchiveEntry entry = zip.Entries[i];
                            string rel = (entry.FullName ?? "").Replace('\\', '/').TrimStart('/');
                            if (rel.Length == 0 || rel.EndsWith("/", StringComparison.Ordinal)) continue;
                            string target = Path.GetFullPath(Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar)));
                            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                            string parent = Path.GetDirectoryName(target);
                            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                            try { if (File.Exists(target)) File.SetAttributes(target, FileAttributes.Normal); } catch { }
                            using (Stream src = entry.Open())
                            using (FileStream dst = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                                src.CopyTo(dst);
                            try { File.SetLastWriteTimeUtc(target, entry.LastWriteTime.UtcDateTime); } catch { }
                        }
                    }
                    Directory.CreateDirectory(Path.Combine(dir, "plugins"));
                    File.WriteAllText(marker, stamp, new UTF8Encoding(false));
                    try { File.SetAttributes(marker, FileAttributes.Hidden); } catch { }
                    return true;
                }
            }
            catch { return false; }
        }
    }
}