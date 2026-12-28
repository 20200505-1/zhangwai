using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    /// <summary>掌外 AirPods 直连引擎状态快照（zw-airpods-engine.exe --status-json）。</summary>
    internal sealed class AirPodsEngineStatus
    {
        public bool EnginePresent;
        public string EnginePath = "";
        public bool PipePresent;
        public bool EngineRunning;
        public bool Elevated;
        public bool TargetFound = true;
        public string AdapterName = "";
        public string AdapterService = "";
        public string AirPodsName = "";
        public bool AirPodsConnected;
        public bool UsbipPresent;
        public string UsbipExe = "";
        public string UsbipInstaller = "";
        public bool TakeoverAllowed;
        public string TakeoverReason = "";
        public bool HasBackup;
        public string Version = "";
        public string Error = "";
    }

    /// <summary>v18.38.7：接管蓝牙前 Windows 的默认播放输出（用于停止控制后恢复原默认输出）。</summary>
    internal sealed class AirPodsAudioOrigin
    {
        public string Id = "";
        public string Name = "";
        public string BtAddr = "";
    }

    /// <summary>
    /// 掌外自研 AirPods 直连引擎宿主（v18.38 / 引擎 v1.1.0）：
    ///   * 控制核心是独立 GUI 子系统引擎 exe（plugins\apple-airpods\zw-airpods-engine.exe，Rust，WinUSB + usbip-win2 + L2CAP 0x1001 AAP），
    ///     作为 apple-airpods 插件按需下载安装，不随基础包分发；它不分配控制台窗口、不注册 Windows 服务、不依赖任何外部桥接软件。
    ///   * 查询类命令由掌外以隐藏子进程（CreateNoWindow + 重定向 stdout）调用，绝不出黑框。
    ///   * 接管蓝牙适配器时由掌外自身以隐藏宿主（掌外.exe --airpods-native-host --task-start，经按需任务提权）拉起引擎，
    ///     用户每次启用前都会在设置页看到明确的蓝牙接管提示并确认；退出掌外或点击停止时引擎自动还原 OEM 蓝牙驱动。
    /// </summary>
    internal static class AirPodsEngineManager
    {
        public const string PipePath = @"\\.\pipe\zw-airpods-v1";
        private const string EngineExeFileName = "zw-airpods-engine.exe";
        private static readonly object _sync = new object();
        private static readonly Queue<string> _logTail = new Queue<string>();

        // v18.38：控制核心为 apple-airpods 插件内的 GUI 子系统引擎（plugins\apple-airpods\zw-airpods-engine.exe）。
        public static string EngineDir { get { return PluginManager.GetAppleEngineDir(); } }
        public static string EngineExePath { get { return Path.Combine(EngineDir, EngineExeFileName); } }

        /// <summary>v18.38：确保 apple-airpods 插件已下载安装（远程索引优先，失败回退随包 plugins-repo）；只安装，不动蓝牙。</summary>
        public static bool EnsureEnginePlugin(int timeoutSeconds, out string message)
        {
            message = "";
            if (File.Exists(EngineExePath)) return true;
            bool ok = false;
            try { ok = PluginManager.Shared.EnsureApplePlugin(timeoutSeconds, out message); }
            catch (Exception ex)
            {
                message = "获取 Apple AirPods 控制插件失败：" + ex.Message;
                return false;
            }
            if (ok && File.Exists(EngineExePath)) return true;
            if (ok) message = "插件已安装但缺少引擎文件：" + EngineExePath;
            if (string.IsNullOrEmpty(message)) message = "未能安装 Apple AirPods 控制插件（请检查网络或插件仓库配置）";
            return false;
        }

        // v18.37.1：usbip-win2 官方安装包不再随包携带（节省约 25 MB 绿色包体积），
        // 首次启用且系统未安装时自动从官方 GitHub Release 下载到 D:\Software\USBip，校验 SHA-256 后静默安装，
        // 安装成功后自动清理安装包与 Program Files\USBip 下的 .pdb 调试符号（不影响功能）。
        public const string UsbipInstallerFileName = "USBip-0.9.8.1-x64.exe";
        public const string UsbipInstallerUrl = "https://github.com/vadimgrn/usbip-win2/releases/download/v.0.9.8.1/USBip-0.9.8.1-x64.exe";
        public const string UsbipInstallerSha256 = "38CAD6D4432B52D5BB9409D9AD03B72FDFFC4ADA4CD3A48FBECA1A2752A8518A";

        /// <summary>usbip-win2 安装包下载缓存目录：优先 D:\Software\USBip，否则退回用户本地状态目录。</summary>
        public static string UsbipCacheDir
        {
            get
            {
                try { if (Directory.Exists(@"D:\")) return @"D:\Software\USBip"; }
                catch { }
                return Path.Combine(LocalStateDir, "USBip");
            }
        }

        /// <summary>本地已有的 usbip-win2 安装包（下载缓存、旧版随包残留或本地缓存），没有则返回空串。</summary>
        public static string BundledUsbipInstaller
        {
            get
            {
                try
                {
                    string[] candidates = new string[]
                    {
                        Path.Combine(UsbipCacheDir, UsbipInstallerFileName),
                        Path.Combine(EngineDir ?? "", UsbipInstallerFileName),
                        Path.Combine(LocalStateDir, "USBip", UsbipInstallerFileName)
                    };
                    for (int i = 0; i < candidates.Length; i++)
                        if (!string.IsNullOrEmpty(candidates[i]) && File.Exists(candidates[i])) return candidates[i];
                }
                catch { }
                return "";
            }
        }

        public static string StopRequestPath
        {
            get
            {
                string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(Path.Combine(baseDir, "ZhangwaiHub"), "airpods-stop.request");
            }
        }

        // ───────────── v18.33/v18.34：免重复 UAC 的按需控制任务 ─────────────
        // 只在用户点击「启用 AirPods 控制」时通过 schtasks /Run 启动（任务无登录触发器、不随开机自启），
        // 任务动作是掌外自身：掌外.exe --airpods-native-host --task-start（极简隐藏宿主模式，不加载主界面、无命令框）。
        //   ZhangwaiHub-AirPodsEngine  → 掌外.exe --airpods-native-host --task-start
        //   ZhangwaiHub-AirPodsRestore → 掌外.exe --airpods-native-host --restore-bluetooth
        // 旧版（zw-airpods-engine.exe）任务存在时，沿用旧任务路径放置掌外自身副本自动迁移，不再弹 UAC。
        public const string EngineTaskName = "ZhangwaiHub-AirPodsEngine";
        public const string RestoreTaskName = "ZhangwaiHub-AirPodsRestore";
        private const string TaskStampFileName = "airpods-task.stamp";
        private const string LegacyBridgeMarkerFileName = "airpods-native-bridge.txt";
        private static bool? _tasksReady;

        public static string LocalStateDir
        {
            get
            {
                string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(baseDir, "ZhangwaiHub");
            }
        }

        public static string StartRequestPath { get { return Path.Combine(LocalStateDir, "airpods-start.request"); } }
        public static string AudioOriginPath { get { return Path.Combine(LocalStateDir, "airpods-audio-origin.txt"); } }

        public static void SaveAudioOrigin(AudioOutputDevice d)
        {
            try
            {
                if (d == null || string.IsNullOrEmpty(d.Id)) return;
                Directory.CreateDirectory(LocalStateDir);
                string nm = (d.Name ?? "").Replace("\r", " ").Replace("\n", " ");
                File.WriteAllText(AudioOriginPath, d.Id + "\n" + nm + "\n" + (d.BluetoothAddress ?? ""), new UTF8Encoding(false));
            }
            catch { }
        }

        public static AirPodsAudioOrigin LoadAudioOrigin()
        {
            try
            {
                if (!File.Exists(AudioOriginPath)) return null;
                string[] lines = File.ReadAllLines(AudioOriginPath, Encoding.UTF8);
                if (lines.Length < 1 || string.IsNullOrEmpty(lines[0])) return null;
                AirPodsAudioOrigin o = new AirPodsAudioOrigin();
                o.Id = lines[0].Trim();
                o.Name = lines.Length > 1 ? lines[1] : "";
                o.BtAddr = lines.Length > 2 ? lines[2].Trim().ToUpperInvariant() : "";
                return o;
            }
            catch { return null; }
        }

        public static void ClearAudioOrigin()
        {
            try { if (File.Exists(AudioOriginPath)) File.Delete(AudioOriginPath); }
            catch { }
        }
        private static string TaskStampPath { get { return Path.Combine(LocalStateDir, TaskStampFileName); } }
        private static string LegacyBridgeMarkerPath { get { return Path.Combine(LocalStateDir, LegacyBridgeMarkerFileName); } }
        private static string SchtasksPath
        {
            get
            {
                try
                {
                    string p = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
                    if (File.Exists(p)) return p;
                }
                catch { }
                return "schtasks.exe";
            }
        }

        private static string CurrentExePath
        {
            get
            {
                try { return Path.GetFullPath(Process.GetCurrentProcess().MainModule.FileName); }
                catch
                {
                    try { return Path.GetFullPath(System.Reflection.Assembly.GetExecutingAssembly().Location); }
                    catch { return ""; }
                }
            }
        }

        private static string TaskStampValue { get { return CurrentExePath + "|native-v2"; } }

        /// <summary>
        /// v18.37：以隐藏子进程运行自研引擎 CLI（引擎为 Windows GUI 子系统，不弹控制台；
        /// stdout/stderr 通过异步重定向管道读取，避免大量输出把管道写满导致死锁）。
        /// </summary>
        public static int RunEngineProcess(string args, int timeoutMs, out string stdout, out string stderr, out string error)
        {
            stdout = "";
            stderr = "";
            error = "";
            string exe = EngineExePath;
            if (!File.Exists(exe))
            {
                error = "未安装 AirPods 控制插件（缺少引擎文件）：" + exe;
                return -1;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args ?? "");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                psi.WorkingDirectory = EngineDir;
                using (Process p = Process.Start(psi))
                {
                    StringBuilder so = new StringBuilder();
                    StringBuilder se = new StringBuilder();
                    ManualResetEvent outDone = new ManualResetEvent(false);
                    ManualResetEvent errDone = new ManualResetEvent(false);
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data == null) { try { outDone.Set(); } catch { } }
                        else { lock (so) so.AppendLine(e.Data); }
                    };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data == null) { try { errDone.Set(); } catch { } }
                        else { lock (se) se.AppendLine(e.Data); }
                    };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(Math.Max(1000, timeoutMs)))
                    {
                        try { p.Kill(); } catch { }
                        error = "AirPods 直连引擎响应超时";
                        return -1;
                    }
                    outDone.WaitOne(1200);
                    errDone.WaitOne(1200);
                    stdout = so.ToString();
                    stderr = se.ToString();
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return -1;
            }
        }

        /// <summary>兼容旧调用名的查询/控制入口：把旧 DLL 命令名转换为引擎 CLI 参数并返回 stdout。</summary>
        public static string RunNative(string command, int timeoutMs, out string error)
        {
            string cmd = (command ?? "").Trim();
            string cli;
            if (string.Equals(cmd, "selftest", StringComparison.OrdinalIgnoreCase)) cli = "--selftest";
            else if (string.Equals(cmd, "reconnect-audio", StringComparison.OrdinalIgnoreCase)) cli = "--reconnect-audio";
            else if (string.Equals(cmd, "disconnect-audio", StringComparison.OrdinalIgnoreCase)) cli = "--disconnect-audio";
            else if (string.Equals(cmd, "restore-bluetooth", StringComparison.OrdinalIgnoreCase)) cli = "--restore-bluetooth";
            else if (cmd.StartsWith("status-json", StringComparison.OrdinalIgnoreCase)) cli = "--status-json" + cmd.Substring("status-json".Length);
            else cli = cmd;
            string so, se, err;
            int code = RunEngineProcess(cli, timeoutMs, out so, out se, out err);
            if (code < 0 && string.IsNullOrEmpty(err) && !string.IsNullOrEmpty(se)) err = se.Trim();
            error = err ?? "";
            return so ?? "";
        }

        public static bool NativeSelfTest(out string output, out string error)
        {
            string err;
            string o = RunNative("selftest", 6000, out err);
            output = o ?? "";
            error = err ?? "";
            return o != null
                && o.IndexOf("hex_roundtrip=true", StringComparison.Ordinal) >= 0
                && o.IndexOf("bad_hex_rejected=true", StringComparison.Ordinal) >= 0;
        }

        /// <summary>
        /// 隐藏宿主入口（由 --airpods-native-host 调用，经按需计划任务以最高权限运行）：
        /// 掌外自身已是 GUI 进程（winexe，无控制台），这里再以隐藏方式拉起 GUI 子系统的 zw-airpods-engine.exe 并等待其退出。
        /// 引擎的 parent-pid 看门狗监视真正的主界面掌外进程，因此主程序退出时仍会立即还原原厂蓝牙驱动。
        /// </summary>
        public static int RunNativeHost(string[] args)
        {
            try
            {
                string exe = EngineExePath;
                if (!File.Exists(exe))
                {
                    AppendLog("engine host: missing " + exe);
                    return 1;
                }
                string joined = string.Join(" ", args ?? new string[0]);
                ProcessStartInfo psi = new ProcessStartInfo(exe, joined);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.WorkingDirectory = EngineDir;
                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                AppendLog("engine host exception: " + ex.Message);
                return 1;
            }
        }

        /// <summary>旧任务迁移桥：旧版按需任务以管理员身份启动放在旧路径的掌外自身副本时进入这里（无控制台）。</summary>
        public static int RunLegacyBridge(string[] args)
        {
            try
            {
                bool restore = false;
                if (args != null)
                    for (int i = 0; i < args.Length; i++)
                        if (string.Equals(args[i], "--restore-bluetooth", StringComparison.OrdinalIgnoreCase)) restore = true;
                string self = CurrentExePath;
                string realExe = "";
                try
                {
                    if (File.Exists(LegacyBridgeMarkerPath))
                    {
                        string[] lines = File.ReadAllLines(LegacyBridgeMarkerPath);
                        if (lines.Length >= 1) realExe = lines[0].Trim();
                    }
                }
                catch { }
                if (string.IsNullOrEmpty(realExe) || !File.Exists(realExe)
                    || string.Equals(Path.GetFullPath(realExe), self, StringComparison.OrdinalIgnoreCase))
                    realExe = GuessMainExeFromBridgePath(self);
                if (string.IsNullOrEmpty(realExe) || !File.Exists(realExe))
                {
                    AppendLog("legacy bridge: main exe not found");
                    return 1;
                }
                if (IsProcessElevated())
                    RegisterEngineTasksElevatedTo(realExe);
                ProcessStartInfo psi = new ProcessStartInfo(realExe, restore ? "--airpods-native-host --restore-bluetooth" : "--airpods-native-host --task-start");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.WorkingDirectory = Path.GetDirectoryName(realExe);
                using (Process p = Process.Start(psi))
                {
                    if (restore)
                    {
                        try { p.WaitForExit(28000); } catch { }
                    }
                }
                return 0;
            }
            catch (Exception ex)
            {
                AppendLog("legacy bridge failed: " + ex.Message);
                return 1;
            }
        }

        private static string GuessMainExeFromBridgePath(string bridgeExe)
        {
            try
            {
                string dir = Path.GetDirectoryName(bridgeExe);
                for (int i = 0; i < 4 && !string.IsNullOrEmpty(dir); i++)
                    dir = Path.GetDirectoryName(dir);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return "";
                string[] names = new string[] { "掌外.exe", "ZhangwaiHub.exe" };
                for (int i = 0; i < names.Length; i++)
                {
                    string cand = Path.Combine(dir, names[i]);
                    if (File.Exists(cand)) return cand;
                }
                string[] exes = Directory.GetFiles(dir, "*.exe");
                for (int i = 0; i < exes.Length; i++)
                    if (!string.Equals(Path.GetFullPath(exes[i]), Path.GetFullPath(bridgeExe), StringComparison.OrdinalIgnoreCase))
                        return exes[i];
            }
            catch { }
            return "";
        }

        /// <summary>迁移完成后清理放在旧插件目录里的掌外副本（仅当任务已指向真实掌外.exe）。</summary>
        public static void CleanupLegacyBridge()
        {
            try
            {
                if (!File.Exists(LegacyBridgeMarkerPath)) return;
                if (!TasksReady()) return;
                string[] lines = File.ReadAllLines(LegacyBridgeMarkerPath);
                if (lines.Length < 2)
                {
                    try { File.Delete(LegacyBridgeMarkerPath); } catch { }
                    return;
                }
                string bridge = lines[1].Trim();
                try { if (Process.GetProcessesByName("zw-airpods-engine").Length > 0) return; } catch { }
                if (!string.IsNullOrEmpty(bridge) && File.Exists(bridge))
                {
                    try { File.Delete(bridge); } catch { return; }
                    try
                    {
                        string dir = Path.GetDirectoryName(bridge);
                        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0)
                            Directory.Delete(dir);
                    }
                    catch { }
                }
                try { File.Delete(LegacyBridgeMarkerPath); } catch { }
            }
            catch { }
        }

        private static string ReadLegacyEngineExePath()
        {
            try
            {
                if (!File.Exists(TaskStampPath)) return "";
                string stamp = File.ReadAllText(TaskStampPath).Trim();
                int idx = stamp.LastIndexOf('|');
                if (idx <= 0) return "";
                if (!stamp.EndsWith("|engine-v1", StringComparison.OrdinalIgnoreCase)) return "";
                return stamp.Substring(0, idx).Trim();
            }
            catch { return ""; }
        }

        /// <summary>把掌外自身复制到旧引擎 exe 路径，让仍存在的旧按需任务（管理员身份）自动变成迁移桥，无需再次 UAC。</summary>
        private static bool TryPrepareLegacyMigration(out string legacyExePath)
        {
            legacyExePath = "";
            try
            {
                string legacy = ReadLegacyEngineExePath();
                if (string.IsNullOrEmpty(legacy)) return false;
                if (!QueryTaskExists(EngineTaskName) || !QueryTaskExists(RestoreTaskName)) return false;
                string cur = CurrentExePath;
                if (string.IsNullOrEmpty(cur) || !File.Exists(cur)) return false;
                string legacyFull = Path.GetFullPath(legacy);
                if (string.Equals(legacyFull, cur, StringComparison.OrdinalIgnoreCase)) return false;
                try { if (Process.GetProcessesByName("zw-airpods-engine").Length > 0) return false; } catch { }
                string dir = Path.GetDirectoryName(legacyFull);
                if (string.IsNullOrEmpty(dir)) return false;
                Directory.CreateDirectory(dir);
                File.WriteAllText(LegacyBridgeMarkerPath, cur + "\r\n" + legacyFull, new UTF8Encoding(false));
                File.Copy(cur, legacyFull, true);
                legacyExePath = legacyFull;
                AppendLog("legacy task bridge prepared: " + legacyFull);
                return true;
            }
            catch (Exception ex)
            {
                AppendLog("legacy task bridge prepare failed: " + ex.Message);
                return false;
            }
        }

        private static string RunTool(string exe, string args, int timeoutMs, out int exitCode)
        {
            exitCode = -1;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                using (Process p = Process.Start(psi))
                {
                    string so = p.StandardOutput.ReadToEnd();
                    string se = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(Math.Max(1000, timeoutMs)))
                    {
                        try { p.Kill(); } catch { }
                        return so + se;
                    }
                    exitCode = p.ExitCode;
                    return so + se;
                }
            }
            catch (Exception ex) { return ex.Message; }
        }

        private static bool QueryTaskExists(string taskName)
        {
            int code;
            RunTool(SchtasksPath, "/Query /TN \"" + taskName + "\"", 8000, out code);
            return code == 0;
        }

        private static bool RunScheduledTask(string taskName, out string output)
        {
            int code;
            output = RunTool(SchtasksPath, "/Run /TN \"" + taskName + "\"", 8000, out code);
            return code == 0;
        }

        /// <summary>两个按需任务是否已注册且指向当前掌外.exe 的原生隐藏宿主（不弹任何授权）。</summary>
        private static bool TasksReady()
        {
            try
            {
                if (!File.Exists(TaskStampPath)) return false;
                string stamp = File.ReadAllText(TaskStampPath).Trim();
                if (!string.Equals(stamp, TaskStampValue, StringComparison.OrdinalIgnoreCase)) return false;
            }
            catch { return false; }
            return QueryTaskExists(EngineTaskName) && QueryTaskExists(RestoreTaskName);
        }

        private static string XmlEscape(string s)
        {
            return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        private static string BuildTaskXml(string exePath, string arguments, string description)
        {
            string user = "";
            try { using (WindowsIdentity id = WindowsIdentity.GetCurrent()) user = id.Name; } catch { }
            if (string.IsNullOrEmpty(user)) user = Environment.UserDomainName + "\\" + Environment.UserName;
            StringBuilder sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n");
            sb.Append("<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n");
            sb.Append("  <RegistrationInfo>\r\n");
            sb.Append("    <Author>").Append(XmlEscape(user)).Append("</Author>\r\n");
            sb.Append("    <Description>").Append(XmlEscape(description)).Append("</Description>\r\n");
            sb.Append("  </RegistrationInfo>\r\n");
            sb.Append("  <Triggers />\r\n");
            sb.Append("  <Principals>\r\n");
            sb.Append("    <Principal id=\"Author\">\r\n");
            sb.Append("      <UserId>").Append(XmlEscape(user)).Append("</UserId>\r\n");
            sb.Append("      <LogonType>InteractiveToken</LogonType>\r\n");
            sb.Append("      <RunLevel>HighestAvailable</RunLevel>\r\n");
            sb.Append("    </Principal>\r\n");
            sb.Append("  </Principals>\r\n");
            sb.Append("  <Settings>\r\n");
            sb.Append("    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n");
            sb.Append("    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n");
            sb.Append("    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n");
            sb.Append("    <AllowHardTerminate>true</AllowHardTerminate>\r\n");
            sb.Append("    <StartWhenAvailable>false</StartWhenAvailable>\r\n");
            sb.Append("    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n");
            sb.Append("    <IdleSettings>\r\n      <StopOnIdleEnd>false</StopOnIdleEnd>\r\n      <RestartOnIdle>false</RestartOnIdle>\r\n    </IdleSettings>\r\n");
            sb.Append("    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n");
            sb.Append("    <Enabled>true</Enabled>\r\n");
            sb.Append("    <Hidden>false</Hidden>\r\n");
            sb.Append("    <RunOnlyIfIdle>false</RunOnlyIfIdle>\r\n");
            sb.Append("    <WakeToRun>false</WakeToRun>\r\n");
            sb.Append("    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n");
            sb.Append("    <Priority>7</Priority>\r\n");
            sb.Append("  </Settings>\r\n");
            sb.Append("  <Actions Context=\"Author\">\r\n");
            sb.Append("    <Exec>\r\n");
            sb.Append("      <Command>\"").Append(XmlEscape(exePath)).Append("\"</Command>\r\n");
            sb.Append("      <Arguments>").Append(XmlEscape(arguments)).Append("</Arguments>\r\n");
            sb.Append("    </Exec>\r\n");
            sb.Append("  </Actions>\r\n");
            sb.Append("</Task>\r\n");
            return sb.ToString();
        }

        /// <summary>以管理员身份注册/更新两个按需任务，目标是真正的掌外.exe（原生隐藏宿主模式）。</summary>
        public static bool RegisterEngineTasksElevatedTo(string exePath)
        {
            try
            {
                if (!IsProcessElevated()) return false;
                exePath = string.IsNullOrEmpty(exePath) ? "" : Path.GetFullPath(exePath);
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return false;
                Directory.CreateDirectory(LocalStateDir);
                string t1 = Path.Combine(Path.GetTempPath(), "zw-airpods-native-task-" + Guid.NewGuid().ToString("N") + ".xml");
                string t2 = Path.Combine(Path.GetTempPath(), "zw-airpods-restore-task-" + Guid.NewGuid().ToString("N") + ".xml");
                File.WriteAllText(t1, BuildTaskXml(exePath, "--airpods-native-host --task-start",
                    "掌外 ZhangwaiHub AirPods 原生直连控制（由掌外自身隐藏宿主运行，仅用户启用时按需启动，不在登录时运行）"), Encoding.Unicode);
                File.WriteAllText(t2, BuildTaskXml(exePath, "--airpods-native-host --restore-bluetooth",
                    "掌外 ZhangwaiHub AirPods 蓝牙驱动还原（异常退出后由掌外按需启动）"), Encoding.Unicode);
                int c1, c2;
                string o1 = RunTool(SchtasksPath, "/Create /TN \"" + EngineTaskName + "\" /XML \"" + t1 + "\" /F", 15000, out c1);
                string o2 = RunTool(SchtasksPath, "/Create /TN \"" + RestoreTaskName + "\" /XML \"" + t2 + "\" /F", 15000, out c2);
                try { File.Delete(t1); } catch { }
                try { File.Delete(t2); } catch { }
                if (c1 != 0 || c2 != 0)
                {
                    AppendLog("register task failed: engine=" + c1 + " " + (o1 ?? "").Trim() + " restore=" + c2 + " " + (o2 ?? "").Trim());
                    return false;
                }
                File.WriteAllText(TaskStampPath, exePath + "|native-v2", new UTF8Encoding(false));
                _tasksReady = true;
                return QueryTaskExists(EngineTaskName) && QueryTaskExists(RestoreTaskName);
            }
            catch (Exception ex)
            {
                AppendLog("register task exception: " + ex.Message);
                return false;
            }
        }

        /// <summary>以管理员身份运行（--install-airpods-task 入口）：任务指向当前掌外.exe。返回是否全部成功。</summary>
        public static bool RegisterEngineTasksElevated()
        {
            return RegisterEngineTasksElevatedTo(CurrentExePath);
        }

        /// <summary>确保按需任务已注册；旧引擎任务存在时免 UAC 迁移；全新安装才弹出一次 UAC。</summary>
        private static bool EnsureEngineTasks(out string message)
        {
            message = "";
            if (TasksReady()) { _tasksReady = true; return true; }
            string legacyPath;
            if (TryPrepareLegacyMigration(out legacyPath)) { return true; }
            if (IsProcessElevated())
            {
                if (RegisterEngineTasksElevated()) { _tasksReady = true; CleanupLegacyBridge(); return true; }
                message = "注册 AirPods 按需控制任务失败，请检查系统任务计划程序权限";
                return false;
            }
            try
            {
                string exe = CurrentExePath;
                if (string.IsNullOrEmpty(exe)) exe = Process.GetCurrentProcess().MainModule.FileName;
                ProcessStartInfo psi = new ProcessStartInfo(exe, "--install-airpods-task");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(psi))
                {
                    if (!p.WaitForExit(30000))
                    {
                        message = "等待管理员授权超时，请重新点击「启用 AirPods 控制」";
                        return false;
                    }
                    if (p.ExitCode != 0)
                    {
                        message = "注册 AirPods 按需控制任务失败（请在系统提示中允许管理员授权）";
                        return false;
                    }
                }
            }
            catch (System.ComponentModel.Win32Exception wex)
            {
                if (wex.NativeErrorCode == 1223)
                    message = "已取消管理员授权：首次启用需要授权一次以注册 AirPods 按需控制任务（之后启用 / 停止不再弹出授权提示）";
                else
                    message = "请求管理员授权失败：" + wex.Message;
                return false;
            }
            catch (Exception ex)
            {
                message = "注册 AirPods 按需控制任务失败：" + ex.Message;
                return false;
            }
            bool ready = TasksReady();
            _tasksReady = ready;
            if (!ready) message = "AirPods 按需控制任务注册后仍不可用，请重试";
            return ready;
        }

        public static bool IsProcessElevated()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal p = new WindowsPrincipal(id);
                    return p.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        public static string GetUsbipExePath()
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string[] candidates = new string[]
            {
                Path.Combine(Path.Combine(pf, "USBip"), "usbip.exe"),
                Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "USBip"), "usbip.exe")
            };
            for (int i = 0; i < candidates.Length; i++)
                if (File.Exists(candidates[i])) return candidates[i];
            return "";
        }

        public static string LogTail()
        {
            lock (_sync)
            {
                if (_logTail.Count == 0) return "";
                return string.Join(" | ", _logTail.ToArray());
            }
        }

        /// <summary>v18.38.7：记录 AirPods 音频路由事件到状态目录，便于诊断默认输出切换问题。</summary>
        public static void LogAudioEvent(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            AppendLog(line);
            try
            {
                Directory.CreateDirectory(LocalStateDir);
                string path = Path.Combine(LocalStateDir, "airpods-audio.log");
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + line + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
        }

        private static void AppendLog(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            lock (_sync)
            {
                _logTail.Enqueue(line.Trim());
                while (_logTail.Count > 8) _logTail.Dequeue();
            }
        }

        private static Dictionary<string, object> AsDict(object o)
        {
            return o as Dictionary<string, object>;
        }

        private static string DictString(Dictionary<string, object> d, string key)
        {
            if (d == null) return "";
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return "";
            return Convert.ToString(v);
        }

        private static bool DictBool(Dictionary<string, object> d, string key)
        {
            if (d == null) return false;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return false;
            try { return Convert.ToBoolean(v); } catch { return false; }
        }

        public static AirPodsEngineStatus GetStatus() { return GetStatus(""); }

        /// <summary>v18.26：可指定目标 AirPods 的经典蓝牙地址（卡片 key btcon:XXXX），避免多副 AirPods 时选错设备。</summary>
        public static AirPodsEngineStatus GetStatus(string targetBtAddr)
        {
            AirPodsEngineStatus st = new AirPodsEngineStatus();
            st.EnginePath = EngineExePath;
            st.EnginePresent = File.Exists(EngineExePath);
            st.UsbipInstaller = BundledUsbipInstaller;
            st.UsbipExe = GetUsbipExePath();
            st.UsbipPresent = !string.IsNullOrEmpty(st.UsbipExe);
            if (!st.EnginePresent)
            {
                st.PipePresent = AirPodsAapBridge.IsPipePresent();
                st.Error = "未安装 Apple AirPods 控制插件（apple-airpods）：" + EngineExePath;
                return st;
            }
            string err;
            string statusArgs = "--status-json";
            if (!string.IsNullOrEmpty(targetBtAddr)) statusArgs += " --target-addr " + targetBtAddr;
            string json = RunNative(statusArgs, 6000, out err);
            if (string.IsNullOrEmpty(json))
            {
                st.PipePresent = AirPodsAapBridge.IsPipePresent();
                st.Error = "读取 AirPods 直连引擎状态失败：" + (string.IsNullOrEmpty(err) ? "无输出" : err.Trim());
                return st;
            }
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 1024 * 1024;
                Dictionary<string, object> root = ser.DeserializeObject(json.Trim()) as Dictionary<string, object>;
                if (root == null) { st.Error = "AirPods 直连引擎状态格式无效"; return st; }
                st.Version = DictString(root, "version");
                st.Elevated = DictBool(root, "elevated");
                st.EngineRunning = DictBool(root, "engine_running");
                st.TargetFound = !root.ContainsKey("target_found") || DictBool(root, "target_found");
                st.TakeoverAllowed = DictBool(root, "takeover_allowed");
                st.TakeoverReason = DictString(root, "takeover_reason");
                st.HasBackup = DictBool(root, "has_backup");
                Dictionary<string, object> ad = AsDict(root.ContainsKey("adapter") ? root["adapter"] : null);
                if (ad != null)
                {
                    st.AdapterName = DictString(ad, "name");
                    st.AdapterService = DictString(ad, "service");
                }
                Dictionary<string, object> ap = AsDict(root.ContainsKey("airpods") ? root["airpods"] : null);
                if (ap != null)
                {
                    st.AirPodsName = DictString(ap, "name");
                    st.AirPodsConnected = DictBool(ap, "connected");
                }
                string u = DictString(root, "usbip_exe");
                if (!string.IsNullOrEmpty(u)) { st.UsbipExe = u; st.UsbipPresent = true; }
                // engine_running 只表示隐藏宿主持有互斥量（可能仍在接管适配器，命名管道尚未创建），
                // 管道只认实际探测，且放在读取 JSON 之后再探测。
                st.PipePresent = AirPodsAapBridge.IsPipePresent();
            }
            catch (Exception ex)
            {
                st.PipePresent = AirPodsAapBridge.IsPipePresent();
                st.Error = "解析 AirPods 直连引擎状态失败：" + ex.Message;
            }
            return st;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenMutexW(uint desiredAccess, bool inheritHandle, string name);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        /// <summary>引擎运行期间持有全局互斥量 Global\ZWAirPodsEngine；直接查询它，无需反复启动子进程。</summary>
        private static bool IsEngineHostRunning()
        {
            try
            {
                IntPtr h = OpenMutexW(0x00100000, false, @"Global\ZWAirPodsEngine");
                if (h == IntPtr.Zero) return false;
                CloseHandle(h);
                return true;
            }
            catch { return false; }
        }

        public static string EngineLogPath
        {
            get
            {
                try
                {
                    string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
                    return Path.Combine(Path.Combine(baseDir, "ZW-AirPods"), "engine.log");
                }
                catch { return ""; }
            }
        }

        /// <summary>读取直连引擎持久化日志末尾（引擎无控制台，用它把真实失败原因呈现给用户）。</summary>
        public static string ReadEngineLogTail(int maxChars)
        {
            try
            {
                string path = EngineLogPath;
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return LogTail();
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long len = fs.Length;
                    int take = (int)Math.Min(len, Math.Max(1024, maxChars * 3));
                    fs.Seek(-take, SeekOrigin.End);
                    byte[] buf = new byte[take];
                    int got = fs.Read(buf, 0, take);
                    string text = Encoding.UTF8.GetString(buf, 0, got).Trim();
                    if (text.Length > maxChars) text = text.Substring(text.Length - maxChars);
                    return text.Replace("\r\n", " | ").Replace("\n", " | ");
                }
            }
            catch
            {
                string mem = LogTail();
                return mem;
            }
        }

        /// <summary>启动原生直连隐藏宿主（旧任务可免除 UAC），返回后应立即轮询命名管道是否出现。</summary>
        public static bool LaunchEngine(out string message) { return LaunchEngine("", out message); }

        public static bool LaunchEngine(string targetBtAddr, out string message)
        {
            message = "";
            lock (_sync)
            {
                if (AirPodsAapBridge.IsPipePresent())
                {
                    message = "AirPods 直连引擎已在线";
                    return true;
                }
                if (!File.Exists(EngineExePath))
                {
                    message = "未安装 Apple AirPods 控制插件（缺少引擎文件）：" + EngineExePath;
                    return false;
                }
                AirPodsEngineStatus st = GetStatus(targetBtAddr);
                // 上次异常退出/关机导致蓝牙适配器停留在 WinUSB：先自动还原原厂蓝牙驱动再继续
                if (!st.PipePresent && !st.EngineRunning && string.Equals(st.AdapterService, "WINUSB", StringComparison.OrdinalIgnoreCase))
                {
                    string rmsg;
                    RestoreBluetooth(25000, out rmsg);
                    st = GetStatus(targetBtAddr);
                }
                if (st.PipePresent)
                {
                    message = "AirPods 直连引擎已在线";
                    return true;
                }
                if (st.EngineRunning)
                {
                    // 已有隐藏宿主持有互斥量（正在接管适配器/初始化，管道还没出现）：直接等待同一宿主。
                    message = "AirPods 直连引擎正在启动中";
                    return true;
                }
                if (string.IsNullOrEmpty(st.AdapterName))
                {
                    message = "未检测到 USB 蓝牙适配器（仅支持 Intel / 常见 USB 蓝牙；MediaTek 13D3:3563 仅 BLE 电量）";
                    return false;
                }
                if (string.IsNullOrEmpty(st.AirPodsName))
                {
                    message = "未在 Windows 蓝牙中发现已配对的 AirPods：请先配对并连接一次 AirPods";
                    return false;
                }
                if (!st.UsbipPresent)
                {
                    message = "缺少 usbip-win2 驱动组件（用于 L2CAP 0x1001 内核通道），请先安装官方 usbip-win2";
                    return false;
                }
                if (!st.TakeoverAllowed && !string.IsNullOrEmpty(st.TakeoverReason))
                {
                    message = "当前无法接管蓝牙适配器：" + st.TakeoverReason;
                    return false;
                }

                // 按需控制任务启动掌外自身隐藏宿主：
                //   1) 写 airpods-start.request（target=耳机经典地址，parent=当前掌外 PID）
                //   2) schtasks /Run ZhangwaiHub-AirPodsEngine → 掌外.exe --airpods-native-host --task-start（无命令框）
                //   3) 旧版任务存在时自动把掌外自身副本放到旧路径完成免 UAC 迁移；只有全新安装才需授权一次
                try
                {
                    Directory.CreateDirectory(LocalStateDir);
                    string target = (targetBtAddr ?? "").Trim();
                    File.WriteAllText(StartRequestPath,
                        "target=" + target + "\r\nparent=" + Process.GetCurrentProcess().Id.ToString() + "\r\n",
                        new UTF8Encoding(false));
                }
                catch (Exception ex)
                {
                    message = "无法写入 AirPods 启动请求：" + ex.Message;
                    return false;
                }
                string ensureMsg;
                if (!EnsureEngineTasks(out ensureMsg))
                {
                    try { File.Delete(StartRequestPath); } catch { }
                    message = ensureMsg;
                    return false;
                }
                string runOut;
                if (!RunScheduledTask(EngineTaskName, out runOut))
                {
                    // 任务可能被外部删除或已失效：清缓存后重试一次（若任务确已丢失会重新请求一次授权）
                    _tasksReady = false;
                    if (!EnsureEngineTasks(out ensureMsg))
                    {
                        try { File.Delete(StartRequestPath); } catch { }
                        message = ensureMsg;
                        return false;
                    }
                    if (!RunScheduledTask(EngineTaskName, out runOut))
                    {
                        try { File.Delete(StartRequestPath); } catch { }
                        message = "无法启动 AirPods 按需控制任务：" + (string.IsNullOrEmpty(runOut) ? "未知错误" : runOut.Trim());
                        return false;
                    }
                }
                message = "已通过掌外按需任务启动 AirPods 直连引擎（无窗口隐藏运行）";
                return true;
            }
        }

        /// <summary>用户态请求 Windows 蓝牙回连 AirPods A2DP（CoreAudio KSPROPSETID_BtAudio，不需要管理员）。</summary>
        public static bool RequestAudioReconnect() { return RequestAudioReconnect(""); }

        /// <summary>
        /// v18.38.7：按经典蓝牙地址回连 A2DP 端点（12 位十六进制）。Windows 允许给端点改名
        /// （例如「relink脑机３型」），引擎按地址匹配真实端点，改名后依然有效；空地址回退按名称匹配。
        /// </summary>
        public static bool RequestAudioReconnect(string targetBtAddr)
        {
            if (!File.Exists(EngineExePath)) return false;
            string addr = (targetBtAddr ?? "").Trim().ToUpperInvariant();
            bool valid = addr.Length == 12;
            if (valid)
            {
                for (int i = 0; i < addr.Length; i++)
                    if (!Uri.IsHexDigit(addr[i])) { valid = false; break; }
            }
            if (!valid) addr = "";
            string cli = "--reconnect-audio" + (addr.Length == 12 ? " --target-addr " + addr : "");
            string so, se, err;
            int code = RunEngineProcess(cli, 5000, out so, out se, out err);
            return code == 0 && (so ?? "").IndexOf("OK", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>还原原厂蓝牙驱动。用于退出/关机/崩溃后适配器停留在 WinUSB 的自动修复。</summary>
        public static bool RestoreBluetooth(int timeoutMs, out string message)
        {
            message = "";
            if (!File.Exists(EngineExePath)) { message = "缺少 AirPods 直连引擎"; return false; }
            int total = Math.Max(5000, timeoutMs);
            try
            {
                // 已注册按需任务时优先走 ZhangwaiHub-AirPodsRestore（免 UAC）；旧任务则借道免 UAC 迁移；都没有才退回一次 UAC。
                bool viaTask = false;
                if (!IsProcessElevated() && TasksReady())
                {
                    string tout;
                    if (RunScheduledTask(RestoreTaskName, out tout)) viaTask = true;
                }
                if (!viaTask && !IsProcessElevated())
                {
                    string legacyExe;
                    string tout;
                    if (TryPrepareLegacyMigration(out legacyExe) && RunScheduledTask(RestoreTaskName, out tout)) viaTask = true;
                }
                if (!viaTask)
                {
                    string exe = CurrentExePath;
                    ProcessStartInfo psi = new ProcessStartInfo(exe, "--airpods-native-host --restore-bluetooth");
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                    if (IsProcessElevated())
                    {
                        psi.UseShellExecute = false;
                        psi.CreateNoWindow = true;
                    }
                    else
                    {
                        psi.UseShellExecute = true;
                        psi.Verb = "runas";
                    }
                    using (Process p = Process.Start(psi))
                    {
                        if (!p.WaitForExit(total))
                        {
                            message = "还原蓝牙驱动超时，请稍候重试";
                            return false;
                        }
                    }
                }
                // 任务模式没有子进程句柄：轮询适配器驱动服务直到恢复 BTHUSB
                int waited = 0;
                AirPodsEngineStatus st = GetStatus("");
                while (waited < total
                    && !string.Equals(st.AdapterService, "BTHUSB", StringComparison.OrdinalIgnoreCase)
                    && !(waited >= 1500 && !string.Equals(st.AdapterService, "WINUSB", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(st.AdapterService)))
                {
                    Thread.Sleep(250);
                    waited += 250;
                    CleanupLegacyBridge();
                    st = GetStatus("");
                }
                CleanupLegacyBridge();
                if (string.Equals(st.AdapterService, "BTHUSB", StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(st.AdapterService, "WINUSB", StringComparison.OrdinalIgnoreCase))
                {
                    message = "蓝牙驱动仍处于接管状态，请重启电脑后再试";
                    return false;
                }
                return true;
            }
            catch (System.ComponentModel.Win32Exception wex)
            {
                if (wex.NativeErrorCode == 1223) message = "已取消管理员授权：无法还原蓝牙驱动";
                else message = "还原蓝牙驱动失败：" + wex.Message;
                return false;
            }
            catch (Exception ex)
            {
                message = "还原蓝牙驱动失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>启动时检查：若适配器停留在 WinUSB 且没有宿主在运行，自动请求还原（免 UAC 或仅异常时弹一次 UAC）。</summary>
        public static bool RepairStaleAdapterIfNeeded()
        {
            try
            {
                if (AirPodsAapBridge.PipeExists()) return false;
                AirPodsEngineStatus st = GetStatus("");
                if (!st.EnginePresent || st.EngineRunning) return false;
                if (!string.Equals(st.AdapterService, "WINUSB", StringComparison.OrdinalIgnoreCase)) return false;
                string msg;
                return RestoreBluetooth(25000, out msg);
            }
            catch { return false; }
        }

        /// <summary>等待原生直连命名管道上线；若隐藏宿主提前退出，返回日志尾部。</summary>
        public static bool WaitForPipe(int timeoutMs, out string message)
        {
            message = "";
            int waited = 0;
            int noHost = 0;
            while (waited < timeoutMs)
            {
                if (AirPodsAapBridge.IsPipePresent())
                {
                    CleanupLegacyBridge();
                    message = "AirPods 直连引擎已上线";
                    return true;
                }
                if (waited >= 8000)
                {
                    if (!IsEngineHostRunning())
                    {
                        noHost += 250;
                        if (noHost >= 1500)
                        {
                            string tail = ReadEngineLogTail(300);
                            if (string.IsNullOrEmpty(tail)) tail = "可能是驱动接管失败、未配对 AirPods 或管理员授权被取消";
                            message = "原生直连宿主已退出：" + tail;
                            return false;
                        }
                    }
                    else noHost = 0;
                }
                Thread.Sleep(250);
                waited += 250;
            }
            string t2 = ReadEngineLogTail(160);
            message = "AirPods 直连引擎仍在启动：首次接管蓝牙适配器约需 10–40 秒，完成后会自动连接；如长时间无反应可点「重新检测」"
                + (string.IsNullOrEmpty(t2) ? "" : "（最近日志：" + t2 + "）");
            return false;
        }

        public static bool StartAndWaitForPipe(int timeoutMs, out string message) { return StartAndWaitForPipe(timeoutMs, "", out message); }

        public static bool StartAndWaitForPipe(int timeoutMs, string targetBtAddr, out string message)
        {
            if (AirPodsAapBridge.IsPipePresent()) { message = "AirPods 直连引擎已在线"; return true; }
            if (!File.Exists(EngineExePath))
            {
                string pmsg;
                if (!EnsureEnginePlugin(45000, out pmsg))
                {
                    message = "未安装 Apple AirPods 控制插件，且自动下载失败：" + (string.IsNullOrEmpty(pmsg) ? "请检查网络连接" : pmsg);
                    return false;
                }
            }
            if (!LaunchEngine(targetBtAddr, out message)) return false;
            return WaitForPipe(timeoutMs, out message);
        }

        /// <summary>请求隐藏宿主干净退出（恢复 OEM 蓝牙驱动）；不强制结束进程，避免驱动停留在 WinUSB。</summary>
        public static bool StopEngine(int timeoutMs, out string message)
        {
            message = "";
            bool running = AirPodsAapBridge.IsPipePresent() || IsEngineHostRunning();
            if (!running)
            {
                CleanupLegacyBridge();
                message = "AirPods 直连引擎未运行";
                return true;
            }
            try
            {
                string dir = Path.GetDirectoryName(StopRequestPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(StopRequestPath, DateTime.Now.ToString("o"));
            }
            catch (Exception ex)
            {
                message = "无法写入停止请求：" + ex.Message;
                return false;
            }
            int waited = 0;
            while (waited < timeoutMs)
            {
                if (!AirPodsAapBridge.IsPipePresent() && !IsEngineHostRunning())
                {
                    CleanupLegacyBridge();
                    message = "AirPods 直连引擎已停止，原厂蓝牙驱动已还原";
                    return true;
                }
                Thread.Sleep(250);
                waited += 250;
            }
            message = "已发送停止请求：AirPods 直连引擎正在还原原厂蓝牙驱动，请稍候片刻";
            return false;
        }

        private static string Sha256Hex(string path)
        {
            using (FileStream fs = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("X2"));
                return sb.ToString();
            }
        }

        private static bool VerifyUsbipInstaller(string path, out string message)
        {
            message = "";
            try
            {
                if (!File.Exists(path)) { message = "未找到 usbip-win2 安装包"; return false; }
                string actual = Sha256Hex(path);
                if (!string.Equals(actual, UsbipInstallerSha256, StringComparison.OrdinalIgnoreCase))
                {
                    message = "usbip-win2 安装包校验失败（SHA-256 不匹配，已拒绝执行）：" + path;
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                message = "校验 usbip-win2 安装包失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 从 usbip-win2 官方 GitHub Release 下载安装包到 UsbipCacheDir，并强制校验 SHA-256。
        /// 先走国内可达的 GitHub 加速镜像（仅传输原文件，是否可信由 SHA-256 校验决定），失败再回退 GitHub 官方直连。
        /// </summary>
        private static bool DownloadUsbipInstaller(out string installer, out string message)
        {
            installer = "";
            message = "";
            string dir = UsbipCacheDir;
            string final = Path.Combine(dir, UsbipInstallerFileName);
            string part = final + ".part";
            string[] sources = new string[]
            {
                "https://gh-proxy.com/" + UsbipInstallerUrl,
                UsbipInstallerUrl
            };
            string lastErr = "";
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            }
            catch (Exception ex)
            {
                message = "无法创建 usbip-win2 下载目录 " + dir + "：" + ex.Message;
                return false;
            }
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)(ServicePointManager.SecurityProtocol | (SecurityProtocolType)3072); } catch { }
            for (int si = 0; si < sources.Length; si++)
            {
                string src = sources[si];
                try
                {
                    try { if (File.Exists(part)) File.Delete(part); } catch { }
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(src);
                    req.UserAgent = "ZhangwaiHub/18.38.6";
                    req.Timeout = 20000;
                    req.ReadWriteTimeout = 30000;
                    req.AllowAutoRedirect = true;
                    Stopwatch sw = Stopwatch.StartNew();
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream rs = resp.GetResponseStream())
                    using (FileStream fs = File.Create(part))
                    {
                        byte[] buf = new byte[81920];
                        int n;
                        while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                        {
                            fs.Write(buf, 0, n);
                            if (sw.ElapsedMilliseconds > 360000) throw new TimeoutException("下载超过 6 分钟");
                        }
                    }
                    string vmsg;
                    if (!VerifyUsbipInstaller(part, out vmsg))
                    {
                        try { File.Delete(part); } catch { }
                        lastErr = vmsg;
                        continue;
                    }
                    if (File.Exists(final)) File.Delete(final);
                    File.Move(part, final);
                    installer = final;
                    message = "usbip-win2 官方安装包下载并校验完成";
                    return true;
                }
                catch (Exception ex)
                {
                    lastErr = ex.Message;
                    try { if (File.Exists(part)) File.Delete(part); } catch { }
                }
            }
            message = "下载 usbip-win2 官方安装包失败：" + lastErr
                + "。可手动下载 " + UsbipInstallerUrl + " 放到 " + dir + " 后重试";
            return false;
        }

        /// <summary>安装成功后清理安装包与 usbip-win2 安装目录里的 .pdb 调试符号（不影响功能），返回释放的字节数。</summary>
        private static long CleanupUsbipExtras(string installerPath)
        {
            long freed = 0;
            try
            {
                if (!string.IsNullOrEmpty(installerPath) && File.Exists(installerPath))
                {
                    string full = Path.GetFullPath(installerPath);
                    bool ours = full.StartsWith(Path.GetFullPath(UsbipCacheDir), StringComparison.OrdinalIgnoreCase)
                        || full.StartsWith(Path.GetFullPath(EngineDir), StringComparison.OrdinalIgnoreCase)
                        || full.StartsWith(Path.GetFullPath(Path.Combine(LocalStateDir, "USBip")), StringComparison.OrdinalIgnoreCase);
                    if (ours)
                    {
                        long len = new FileInfo(full).Length;
                        File.Delete(full);
                        freed += len;
                    }
                }
            }
            catch { }
            try
            {
                string installdir = GetUsbipInstallDir();
                if (!string.IsNullOrEmpty(installdir) && Directory.Exists(installdir))
                {
                    string[] pdbs = Directory.GetFiles(installdir, "*.pdb");
                    for (int i = 0; i < pdbs.Length; i++)
                    {
                        try
                        {
                            long len = new FileInfo(pdbs[i]).Length;
                            File.Delete(pdbs[i]);
                            freed += len;
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return freed;
        }

        private static string GetUsbipInstallDir()
        {
            try
            {
                string exe = GetUsbipExePath();
                if (!string.IsNullOrEmpty(exe)) return Path.GetDirectoryName(exe);
            }
            catch { }
            return "";
        }

        /// <summary>静默安装 usbip-win2（首次自动下载官方签名安装包，需要管理员权限；不再随绿色包携带 25 MB 安装包）。</summary>
        public static bool InstallUsbip(int timeoutMs, out string message)
        {
            message = "";
            if (!string.IsNullOrEmpty(GetUsbipExePath()))
            {
                string cached = BundledUsbipInstaller;
                if (!string.IsNullOrEmpty(cached)) CleanupUsbipExtras(cached);
                message = "usbip-win2 已安装";
                return true;
            }
            string installer = BundledUsbipInstaller;
            if (string.IsNullOrEmpty(installer))
            {
                string dmsg;
                if (!DownloadUsbipInstaller(out installer, out dmsg))
                {
                    message = dmsg;
                    return false;
                }
                message = dmsg;
            }
            string vmsg;
            if (!VerifyUsbipInstaller(installer, out vmsg))
            {
                message = vmsg;
                return false;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(installer, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(psi))
                {
                    if (!p.WaitForExit(Math.Max(1000, timeoutMs)))
                    {
                        message = "usbip-win2 安装程序仍在运行，请完成安装后点击「重新检测」";
                        return false;
                    }
                    if (p.ExitCode != 0)
                    {
                        message = "usbip-win2 安装程序返回错误码 " + p.ExitCode.ToString();
                        return false;
                    }
                }
                for (int i = 0; i < 20; i++)
                {
                    if (!string.IsNullOrEmpty(GetUsbipExePath()))
                    {
                        long freed = CleanupUsbipExtras(installer);
                        message = "usbip-win2 安装完成" + (freed > 0 ? "（已清理安装包与调试符号，释放约 " + (freed / 1048576) + " MB）" : "");
                        return true;
                    }
                    Thread.Sleep(300);
                }
                message = "usbip-win2 安装结束，但未找到 usbip.exe（请重启后重试）";
                return false;
            }
            catch (System.ComponentModel.Win32Exception wex)
            {
                if (wex.NativeErrorCode == 1223) message = "已取消 usbip-win2 驱动安装的管理员授权";
                else message = "启动 usbip-win2 安装失败：" + wex.Message;
                return false;
            }
            catch (Exception ex)
            {
                message = "安装 usbip-win2 失败：" + ex.Message;
                return false;
            }
        }
    }
}