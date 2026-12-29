using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>一次问题反馈的完整产物：脱敏后的反馈正文、GitHub 预填正文与本机日志包。</summary>
    public sealed class FeedbackBundle
    {
        public string Description = "";
        public string Contact = "";
        public string Report = "";
        public string IssueTitle = "";
        public string IssueBody = "";
        public string ZipFileName = "";
        public string ZipPath = "";
        public string LogExcerpt = "";
        public readonly List<string> Included = new List<string>();
        public readonly List<KeyValuePair<string, byte[]>> Files = new List<KeyValuePair<string, byte[]>>();
    }

    /// <summary>
    /// v1.0.5：问题反馈附带运行日志。
    /// 收集脱敏后的版本信息、系统环境、当前任务栏歌词/媒体会话诊断、poll.log 末尾、崩溃记录与插件/引擎日志；
    /// 生成可拖入 Issue 的完整 zip 日志包，并构造带诊断摘要的 GitHub 新建 Issue 预填链接。
    /// </summary>
    public static class FeedbackService
    {
        public const string GitHubNewIssueUrl = "https://github.com/20200505-1/zhangwai/issues/new";
        public const string GiteeNewIssueUrl = "https://gitee.com/MrZhaoik/zhangwai/issues/new";
        private const int MaxIssueUrlBodyEncoded = 6400;

        public static FeedbackBundle Create(string description, string contact, bool includeLogs)
        {
            FeedbackBundle b = new FeedbackBundle();
            b.Description = Sanitize((description ?? "").Trim());
            b.Contact = Sanitize((contact ?? "").Trim());
            if (b.Description.Length > 3000) b.Description = b.Description.Substring(0, 3000) + "…";
            if (b.Contact.Length > 160) b.Contact = b.Contact.Substring(0, 160);

            StringBuilder info = new StringBuilder();
            info.AppendLine("软件版本：" + AppUpdateService.CurrentVersion + "（" + AppUpdateService.AppDisplayName + "）");
            try { info.AppendLine("系统：" + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " x64" : " x86") + " · " + Environment.OSVersion.Platform); } catch { }
            try { info.AppendLine("进程：" + (Environment.Is64BitProcess ? "64 位" : "32 位") + " · .NET " + Environment.Version + " · 区域 " + System.Globalization.CultureInfo.CurrentCulture.Name); } catch { }
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                    info.AppendLine("屏幕：" + g.DpiX.ToString("0") + " DPI · " + Screen.PrimaryScreen.Bounds.Width + "×" + Screen.PrimaryScreen.Bounds.Height);
            }
            catch { }
            try
            {
                Process p = Process.GetCurrentProcess();
                TimeSpan up = DateTime.Now - p.StartTime;
                info.AppendLine("运行时长：" + ((int)up.TotalHours).ToString("0") + " 小时 " + up.Minutes + " 分钟 · 内存 " + (p.WorkingSet64 / 1048576) + " MB");
            }
            catch { }
            try
            {
                TaskbarMediaSnapshot sn = TaskbarMediaMonitor.Snapshot;
                if (sn != null)
                {
                    info.AppendLine("任务栏媒体：HasSession=" + sn.HasSession + " · Playing=" + sn.Playing + " · App=" + (sn.AppId ?? "") + " · 平台=" + TaskbarMediaMonitor.PlatformKey(sn.AppId ?? "")
                        + " · 曲目=" + Sanitize(sn.Title ?? "") + " - " + Sanitize(sn.Artist ?? "") + " · " + sn.PositionMs + "/" + sn.DurationMs + "ms · 封面=" + (sn.Artwork != null && sn.Artwork.Length > 500 ? "有" : "无"));
                }
            }
            catch { }
            try
            {
                string cfgText = ReadTail(AppPaths.ConfigPath, 24 * 1024);
                if (cfgText.Length > 0)
                    info.AppendLine("配置文件：" + cfgText.Length + " 字符");
            }
            catch { }

            StringBuilder excerpt = new StringBuilder();
            string pollText = "";
            if (includeLogs)
            {
                string pollRaw = ReadTail(AppPaths.LogPath, 320 * 1024);
                pollText = Sanitize(pollRaw);
                AddFile(b, "logs/poll.log", pollRaw.Length > 0 ? Sanitize(pollRaw) : "(未找到 poll.log)");
                AddTailFile(b, "logs/crash.txt", Path.Combine(Path.GetTempPath(), "peripheral_battery_crash.txt"), 120 * 1024);
                AddTailFile(b, "logs/airpods-audio.log", Path.Combine(AirPodsEngineManager.LocalStateDir, "airpods-audio.log"), 100 * 1024);
                AddTailFile(b, "logs/airpods-engine.log", AirPodsEngineManager.EngineLogPath, 120 * 1024);
                AddTailFile(b, "logs/taskbar-tap.log", Path.Combine(Path.GetTempPath(), "zwei_taskbar_tap.log"), 80 * 1024);
                try
                {
                    string cfgText = ReadTail(AppPaths.ConfigPath, 32 * 1024);
                    if (cfgText.Length > 0) AddFile(b, "config.sanitized.json", Sanitize(cfgText));
                    // 额外收集 data / plugins 下的小型 .log 文件
                    int extra = 0;
                    string[] patterns = new string[] { "*.log", "*.dmp" };
                    for (int pi = 0; pi < patterns.Length && extra < 8; pi++)
                    {
                        string[] found = Directory.GetFiles(AppPaths.DataDir, patterns[pi], SearchOption.AllDirectories);
                        for (int fi = 0; fi < found.Length && extra < 8; fi++)
                        {
                            string f = found[fi];
                            string lower = f.ToLowerInvariant();
                            if (lower.IndexOf("lyrics_cache") >= 0 || lower.IndexOf("feedback") >= 0) continue;
                            if (string.Equals(f, AppPaths.LogPath, StringComparison.OrdinalIgnoreCase)) continue;
                            string rel = "logs/extra/" + Path.GetFileName(f);
                            AddTailFile(b, rel, f, 80 * 1024);
                            extra++;
                        }
                    }
                }
                catch { }
                excerpt = BuildExcerpt(pollText);
            }

            b.LogExcerpt = excerpt.ToString();
            StringBuilder report = new StringBuilder();
            report.AppendLine("掌外 ZhangwaiHub · 问题反馈");
            report.AppendLine("提交时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"));
            report.AppendLine("——————————————");
            report.AppendLine("【问题描述】");
            report.AppendLine(string.IsNullOrEmpty(b.Description) ? "（未填写）" : b.Description);
            if (b.Contact.Length > 0)
            {
                report.AppendLine();
                report.AppendLine("【联系方式】");
                report.AppendLine(b.Contact);
            }
            report.AppendLine();
            report.AppendLine("【系统与软件环境】");
            report.Append(info.ToString());
            report.AppendLine("【附带日志】" + (includeLogs ? ("已包含 " + b.Files.Count + " 个文件：" + string.Join("、", b.Included.ToArray())) : "未勾选附带日志"));
            if (includeLogs)
            {
                report.AppendLine();
                report.AppendLine("【运行日志摘要（已脱敏）】");
                report.AppendLine(excerpt.Length > 0 ? excerpt.ToString() : "（无日志内容）");
            }
            report.AppendLine();
            report.AppendLine("（日志由掌外自动收集并脱敏：已隐藏用户名路径、MAC 地址、序列号/密码等敏感字段）");
            b.Report = report.ToString();
            b.ZipFileName = "ZhangwaiHub-feedback-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip";

            string title = "[" + (includeLogs ? "附带日志" : "问题反馈") + "] " + FirstLine(b.Description, 40);
            b.IssueTitle = title;
            b.IssueBody = BuildIssueBody(b, info.ToString(), includeLogs ? excerpt.ToString() : "", true, title);
            return b;
        }

        /// <summary>保存 zip 日志包到 data\feedback，返回完整路径。</summary>
        public static string SaveZip(FeedbackBundle b)
        {
            try
            {
                if (b == null) return "";
                string dir = Path.Combine(AppPaths.DataDir, "feedback");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, b.ZipFileName ?? ("ZhangwaiHub-feedback-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip"));
                using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                using (ZipArchive za = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    WriteZipEntry(za, "feedback.txt", Encoding.UTF8.GetBytes(b.Report ?? ""));
                    for (int i = 0; i < b.Files.Count; i++)
                        WriteZipEntry(za, b.Files[i].Key, b.Files[i].Value ?? new byte[0]);
                }
                b.ZipPath = path;
                return path;
            }
            catch { return ""; }
        }

        private static void WriteZipEntry(ZipArchive za, string name, byte[] data)
        {
            try
            {
                ZipArchiveEntry e = za.CreateEntry(name, CompressionLevel.Optimal);
                using (Stream s = e.Open())
                    s.Write(data, 0, data.Length);
            }
            catch { }
        }

        public static string BuildNewIssueUrl(string baseUrl, FeedbackBundle b)
        {
            if (b == null) return baseUrl;
            return baseUrl + "?title=" + Uri.EscapeDataString(b.IssueTitle ?? "问题反馈") + "&body=" + Uri.EscapeDataString(b.IssueBody ?? "");
        }

        private static string BuildIssueBody(FeedbackBundle b, string fullInfo, string excerpt, bool includeLogs, string title)
        {
            string[] infoLines = (fullInfo ?? "").Replace("\r\n", "\n").Split('\n');
            StringBuilder infoShort = new StringBuilder();
            int maxInfoLines = Math.Min(infoLines.Length, 6);
            for (int i = 0; i < maxInfoLines; i++)
            {
                string ln = infoLines[i].Trim();
                if (ln.Length == 0) continue;
                infoShort.Append(infoShort.Length > 0 ? "\n" : "").Append("- ").Append(ln);
            }
            string desc = b.Description.Length > 700 ? b.Description.Substring(0, 700) + "…" : b.Description;
            string contact = b.Contact.Length > 100 ? b.Contact.Substring(0, 100) + "…" : b.Contact;

            string[] rawLines = (excerpt ?? "").Replace("\r\n", "\n").Split('\n');
            List<string> logLines = new List<string>();
            for (int i = 0; i < rawLines.Length; i++)
            {
                string ln = rawLines[i].TrimEnd();
                if (ln.Trim().Length == 0) continue;
                if (ln.Length > 300) ln = ln.Substring(0, 300) + "…";
                logLines.Add(ln);
            }
            int take = Math.Min(logLines.Count, 45);
            while (true)
            {
                StringBuilder body = new StringBuilder();
                body.AppendLine("### 问题描述");
                body.AppendLine(desc);
                if (contact.Length > 0)
                {
                    body.AppendLine();
                    body.AppendLine("### 联系方式");
                    body.AppendLine(contact);
                }
                body.AppendLine();
                body.AppendLine("### 运行环境（掌外自动附带）");
                body.AppendLine(infoShort.ToString());
                body.AppendLine();
                body.AppendLine("### 最近运行日志" + (includeLogs ? "（脱敏摘要）" : ""));
                if (take > 0)
                {
                    body.AppendLine("```text");
                    for (int i = logLines.Count - take; i < logLines.Count; i++) body.AppendLine(logLines[i]);
                    body.AppendLine("```");
                }
                else
                {
                    body.AppendLine(includeLogs ? "（摘要为空，完整日志见随附日志包）" : "（未附带日志）");
                }
                body.AppendLine();
                body.AppendLine("> 完整日志包 `" + (b.ZipFileName ?? "") + "` 已生成：如需完整 `poll.log`/崩溃记录，可将该压缩包直接拖入此 Issue。");
                body.AppendLine("> 完整脱敏反馈内容已复制到剪贴板，可直接粘贴补充。");

                string candidate = body.ToString();
                string encoded = Uri.EscapeDataString(candidate);
                int budget = MaxIssueUrlBodyEncoded;
                if (encoded.Length <= budget) return candidate;
                if (take > 6)
                {
                    take = Math.Max(6, take - 8);
                    continue;
                }
                // 极端长描述 / 超长日志行：按 URL 编码长度硬截断正文，保证 Issue 预填链接可被浏览器与 GitHub 正常接收
                string suffix = "\n\n> 正文较长已截断，完整脱敏反馈内容已复制到剪贴板，可粘贴补充。";
                int lo = 0, hi = candidate.Length;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    string test = candidate.Substring(0, mid) + suffix;
                    if (Uri.EscapeDataString(test).Length <= budget) lo = mid; else hi = mid - 1;
                }
                return candidate.Substring(0, lo) + suffix;
            }
        }

        private static StringBuilder BuildExcerpt(string sanitizedPoll)
        {
            StringBuilder sb = new StringBuilder();
            if (string.IsNullOrEmpty(sanitizedPoll)) return sb;
            string[] lines = sanitizedPoll.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            List<string> errs = new List<string>();
            List<string> tail = new List<string>();
            Regex errRx = new Regex(@"error|exception|fail|failed|timeout|crash|错误|失败|异常|崩溃|超时", RegexOptions.IgnoreCase);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i].Trim();
                if (ln.Length == 0) continue;
                if (errRx.IsMatch(ln))
                {
                    errs.Add(ln);
                    if (errs.Count > 18) errs.RemoveAt(0);
                }
                tail.Add(ln);
                if (tail.Count > 45) tail.RemoveAt(0);
            }
            if (errs.Count > 0)
            {
                sb.AppendLine("【关键错误行（最近 " + errs.Count + " 条）】");
                for (int i = 0; i < errs.Count; i++) sb.AppendLine(errs[i].Length > 400 ? errs[i].Substring(0, 400) + "…" : errs[i]);
            }
            sb.AppendLine("【运行日志末尾（最近 " + tail.Count + " 行）】");
            for (int i = 0; i < tail.Count; i++) sb.AppendLine(tail[i].Length > 400 ? tail[i].Substring(0, 400) + "…" : tail[i]);
            string s = sb.ToString();
            if (s.Length > 6000) s = s.Substring(s.Length - 6000);
            return new StringBuilder(s);
        }

        private static void AddFile(FeedbackBundle b, string entryName, string content)
        {
            byte[] data = Encoding.UTF8.GetBytes(content ?? "");
            b.Files.Add(new KeyValuePair<string, byte[]>(entryName, data));
            b.Included.Add(entryName);
        }

        private static void AddTailFile(FeedbackBundle b, string entryName, string path, int maxBytes)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                string raw = ReadTail(path, maxBytes);
                if (raw.Length == 0) return;
                AddFile(b, entryName, Sanitize(raw));
            }
            catch { }
        }

        private static string ReadTail(string path, int maxBytes)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fs.Length <= 0) return "";
                    int take = (int)Math.Min(fs.Length, Math.Max(1024, maxBytes));
                    fs.Seek(-take, SeekOrigin.End);
                    byte[] buf = new byte[take];
                    int got = 0;
                    while (got < take)
                    {
                        int n = fs.Read(buf, got, take - got);
                        if (n <= 0) break;
                        got += n;
                    }
                    string s = Encoding.UTF8.GetString(buf, 0, got);
                    if (s.Length > 0 && s[0] == '\uFEFF') s = s.Substring(1);
                    // 从末尾截断时第一行可能不完整，去掉首行残片
                    if (fs.Length > take)
                    {
                        int nl = s.IndexOf('\n');
                        if (nl > 0 && nl < s.Length - 1) s = s.Substring(nl + 1);
                    }
                    return s;
                }
            }
            catch { return ""; }
        }

        private static string Sanitize(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            try
            {
                // MAC 地址 / 12 位十六进制标识（蓝牙地址等）
                text = Regex.Replace(text, @"(?i)\b[0-9a-f]{2}([:\-][0-9a-f]{2}){5}\b", "AA:BB:CC:DD:EE:FF");
                text = Regex.Replace(text, @"(?i)\b[0-9a-f]{12}\b", "MAC-REDACTED");
                // Windows / Linux 用户目录中的用户名
                text = Regex.Replace(text, @"(?i)([A-Z]:\\Users\\)[^\\\s""']+", "$1<user>");
                text = Regex.Replace(text, @"(?i)(/home/)[^/\s""']+", "$1<user>");
                // 序列号 / 密码 / 令牌等
                text = Regex.Replace(text, @"(?i)\b(serialnumber|serial_no|serial|sn|序列号|password|passwd|pwd|token|access_token|refresh_token|secret|api_?key)(\s*[:=：]\s*)[^\s,;""']+", "$1$2***");
                return text;
            }
            catch { return text; }
        }

        private static string FirstLine(string s, int maxLen)
        {
            string t = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            while (t.IndexOf("  ") >= 0) t = t.Replace("  ", " ");
            if (t.Length == 0) return "未填写描述";
            if (t.Length > maxLen) t = t.Substring(0, maxLen) + "…";
            return t;
        }
    }
}