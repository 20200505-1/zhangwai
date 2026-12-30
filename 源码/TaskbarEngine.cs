using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    /// <summary>单个任务栏状态场景的外观配置（模式 + #RRGGBBAA 颜色）。</summary>
    public sealed class TaskbarStateSetting
    {
        public string Key = "";
        public string Mode = "normal";
        public string Color = "#00000000";
    }

    /// <summary>
    /// v18.44：任务栏透明度配置（对齐 TranslucentTB 的能力：总开关、按状态配置 Normal/Opaque/Clear/Blur/Acrylic、颜色与透明度、边框）。
    /// </summary>
    public sealed class TaskbarTransparencyConfig
    {
        public bool Enabled = false;
        // true = 隐藏任务栏顶部边框线（对应引擎配置 border=0）
        public bool HideBorder = false;
        // v18.59：系统托盘配色——auto=自动适应当前任务栏背后的明暗（深色壁纸用与液态玻璃一致的冷白，亮色壁纸用深色），
        // light/dark=浅/深色，custom=自定义颜色；旧配置的 system 自动迁移为 auto，避免透明任务栏下系统时间/图标看不清
        public string TrayColorMode = "auto";
        public string TrayColorHex = "#FFFFFF";
        // v18.44.2：旧配置会自动迁移一次「桌面 / 有窗口」默认 Acrylic，避免开启引擎后看起来没变化
        public int PresetVersion = 0;
        public List<TaskbarStateSetting> States = CreateDefaults();

        public static List<TaskbarStateSetting> CreateDefaults()
        {
            List<TaskbarStateSetting> list = new List<TaskbarStateSetting>();
            string[] keys = new string[] { "desktop", "visible", "maximized", "start", "search", "taskview", "battery" };
            for (int i = 0; i < keys.Length; i++)
            {
                TaskbarStateSetting s = new TaskbarStateSetting();
                s.Key = keys[i];
                if (keys[i] == "desktop" || keys[i] == "visible")
                {
                    // 默认桌面与「有窗口」：深色 Acrylic 毛玻璃（约 80% 不透明度），开启总开关即可立刻看到效果
                    s.Mode = "acrylic";
                    s.Color = "#1C1C1CCC";
                }
                else
                {
                    s.Mode = "normal";
                    s.Color = "#00000000";
                }
                list.Add(s);
            }
            return list;
        }

        public void EnsureDefaults()
        {
            List<TaskbarStateSetting> defaults = CreateDefaults();
            TrayColorMode = TaskbarEngine.NormalizeTrayColorMode(TrayColorMode);
            string th = (TrayColorHex ?? "").Trim();
            if (th.StartsWith("#")) th = th.Substring(1);
            if (th.Length != 6 || !TaskbarEngine.IsHex(th)) TrayColorHex = "#FFFFFF";
            else TrayColorHex = "#" + th.ToUpperInvariant();
            if (States == null) States = defaults;
            for (int i = 0; i < defaults.Count; i++)
            {
                TaskbarStateSetting found = null;
                for (int j = 0; j < States.Count; j++)
                {
                    if (States[j] != null && string.Equals(States[j].Key, defaults[i].Key, StringComparison.OrdinalIgnoreCase))
                    {
                        found = States[j];
                        break;
                    }
                }
                if (found == null)
                {
                    States.Add(defaults[i]);
                }
                else
                {
                    found.Key = defaults[i].Key;
                    if (string.IsNullOrEmpty(found.Key)) found.Key = defaults[i].Key;
                    if (string.IsNullOrEmpty(found.Mode)) found.Mode = "normal";
                    if (string.IsNullOrEmpty(found.Color)) found.Color = "#00000000";
                }
            }
        }

        public TaskbarStateSetting Get(string key)
        {
            EnsureDefaults();
            for (int i = 0; i < States.Count; i++)
                if (States[i] != null && string.Equals(States[i].Key, key, StringComparison.OrdinalIgnoreCase)) return States[i];
            return States[0];
        }
    }

    public sealed class TaskbarStateInfo
    {
        public string Key;
        public string Label;
        public string ShortLabel;
        public TaskbarStateInfo(string key, string label, string shortLabel)
        {
            Key = key; Label = label; ShortLabel = shortLabel;
        }
    }

    public sealed class TaskbarEngineStatus
    {
        public bool Valid;
        public int Pid;
        public bool Attached;
        public int Fills;
        public int Borders;
        public string Mode = "";
        public string Effective = "";
        public int OwnerPid;
        public bool OwnerAlive;
        public long Updated;
    }

    public sealed class TaskbarEngineSnapshot
    {
        public string StateKey = "desktop";
        public bool Attached;
        public int ExplorerPid;
        public int Fills;
        public int Borders;
        public string Effective = "";
        public string LastError = "";
    }

    /// <summary>
    /// v18.44：掌外自研任务栏透明引擎的宿主管理器（完全内嵌、独立运行，不依赖 TranslucentTB）。
    /// 工作流程：按 TTB 规则检测当前桌面状态 → 计算该状态的生效外观 → 原子写入配置到 %LOCALAPPDATA%\ZhangwaiHub\taskbar_appearance.cfg
    /// → 通过 WH_CALLWNDPROC 将随包的 Rust TAP 模块（engine\taskbar\ZweiTaskbarTap.dll）注入 explorer.exe → TAP 实时替换任务栏
    /// TaskbarFrame 下 BackgroundFill / BackgroundStroke 的画刷；Explorer 重启后自动重新注入，掌外退出 / 关闭总开关后自动还原系统默认。
    /// </summary>
    public static class TaskbarEngine
    {
        public static readonly TaskbarStateInfo[] States = new TaskbarStateInfo[]
        {
            new TaskbarStateInfo("desktop", "桌面（无窗口时）", "桌面"),
            new TaskbarStateInfo("visible", "打开任何窗口时", "有窗口"),
            new TaskbarStateInfo("maximized", "窗口最大化时", "最大化"),
            new TaskbarStateInfo("start", "打开开始菜单时", "开始菜单"),
            new TaskbarStateInfo("search", "打开搜索时", "搜索"),
            new TaskbarStateInfo("taskview", "打开任务视图时", "任务视图"),
            new TaskbarStateInfo("battery", "省电模式时", "省电模式")
        };

        public static readonly string[] ModeKeys = new string[] { "normal", "opaque", "clear", "blur", "acrylic" };
        public static readonly string[] ModeLabels = new string[] { "Normal", "Opaque", "Clear", "Blur", "Acrylic" };
        public static readonly bool BlurSupported = DetectBlurSupported();

        private static readonly object _gate = new object();
        private static string _lastCfgText = null;
        private static string _lastStateKey = "desktop";
        private static string _lastError = "";
        private static IntPtr _dllModule = IntPtr.Zero;
        // v18.44.3：保留 WH_CALLWNDPROC 钩子句柄，避免注入端 DLL 在初始化线程完成前被卸载导致 explorer 崩溃
        private static IntPtr _hook = IntPtr.Zero;
        private static int _hookExplorerPid = 0;
        private static int _hookInstalledTick = 0;
        private static int _lastAliveProbeTick = -100000;
        private static int _ageGatePid = 0;
        private static int _ageGateTick = 0;
        private static int _rearmWaitPid = 0;
        private static int _rearmWaitUntilTick = 0;
        private static int _lastAttemptExplorerPid = 0;
        private static int _lastAttemptTick = -100000;
        private static int _selfPid = 0;
        // v18.54：启动加速线程——在 AppState/主界面构造之前就开始写入透明配置并连接任务栏，
        // UI 就绪后立即取消，由主定时器接管，避免与用户后续设置修改竞争。
        private static volatile bool _kickCancel = false;
        private static int _kickStarted = 0;

        private const int WH_CALLWNDPROC = 4;
        private const uint WM_NULL = 0;
        private const uint SMTO_BLOCK = 0x0001;
        private const uint SMTO_ABORTIFHUNG = 0x0002;
        private const int DWMWA_CLOAKED = 14;
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public uint BatteryLifeTime;
            public uint BatteryFullLifeTime;
        }

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string lpFileName);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string lpProcName);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, IntPtr lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, UIntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);
        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);
        [DllImport("kernel32.dll")]
        private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr hObject);
        [DllImport("kernel32.dll")]
        private static extern int GetCurrentProcessId();

        public static string CfgDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZhangwaiHub"); }
        }
        public static string CfgPath { get { return Path.Combine(CfgDir, "taskbar_appearance.cfg"); } }
        public static string StatusPath { get { return Path.Combine(CfgDir, "taskbar_engine_status.txt"); } }
        // 任务栏引擎 DLL 固定放到共享目录：XAML 诊断会把首次注入的 DLL 一直留在 explorer 里，
        // 如果从不同目录（完整包 / 单文件 exe / 其他副本）各自加载，会同时驻留多份引擎互相覆盖。
        public static string DllPath { get { return Path.Combine(Path.Combine(Path.Combine(CfgDir, "engine"), "taskbar"), "ZweiTaskbarTap.dll"); } }

        private static readonly object _engineDllEnsureLock = new object();
        private static string _engineDllEnsureErr = "";
        private static int _engineDllLastTryTick;

        /// <summary>
        /// 把随包内置的 ZweiTaskbarTap.dll 同步到共享目录（%LOCALAPPDATA%\ZhangwaiHub\engine\taskbar），
        /// 所有安装位置/单文件副本共用同一份路径，避免 explorer 里驻留多份任务栏引擎互相抢占；
        /// 若旧版本 DLL 已被 explorer 占用锁住，则继续复用已驻留的版本，不再往 explorer 里叠加第二份。
        /// </summary>
        public static bool EnsureEngineDll(out string error)
        {
            error = "";
            string path = DllPath;
            lock (_engineDllEnsureLock)
            {
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    string tmp = path + ".new";
                    try
                    {
                        // 始终以主程序内嵌引擎为准：旧完整包 / 旧运行时目录升级到新 exe 时，随包外部 DLL 可能仍是旧版，
                        // 不能把旧 DLL 再同步到共享目录，否则透明死锁修复不会生效。
                        using (Stream res = typeof(TaskbarEngine).Assembly.GetManifestResourceStream("PeripheralBattery.ZweiTaskbarTap.dll"))
                        {
                            if (res == null)
                            {
                                if (File.Exists(path) && new FileInfo(path).Length > 65536) return true;
                                error = "缺少任务栏引擎文件（engine\\taskbar\\ZweiTaskbarTap.dll）";
                                _engineDllEnsureErr = error;
                                return false;
                            }
                            using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                byte[] buf = new byte[81920];
                                int n;
                                while ((n = res.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
                            }
                        }
                        bool same = false;
                        if (File.Exists(path) && new FileInfo(path).Length > 65536)
                        {
                            try { same = FilesEqual(tmp, path); }
                            catch { same = false; }
                        }
                        if (same) return true;
                        if (File.Exists(path))
                        {
                            try { File.SetAttributes(path, FileAttributes.Normal); } catch { }
                            File.Delete(path);
                        }
                        File.Move(tmp, path);
                    }
                    catch
                    {
                        // 共享 DLL 正在被 explorer 使用（旧版本驻留）时无法覆盖：复用已驻留版本即可，不能换路径再注入一份。
                        if (File.Exists(path) && new FileInfo(path).Length > 65536) return true;
                        throw;
                    }
                    finally
                    {
                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    }
                    _engineDllEnsureErr = "";
                    return true;
                }
                catch (Exception ex)
                {
                    error = "缺少任务栏引擎文件（engine\\taskbar\\ZweiTaskbarTap.dll），自动恢复失败（可能被杀毒软件拦截）：" + ex.Message;
                    _engineDllEnsureErr = error;
                    return false;
                }
            }
        }

        private static bool FilesEqual(string a, string b)
        {
            FileInfo fa = new FileInfo(a), fb = new FileInfo(b);
            if (fa.Length != fb.Length) return false;
            using (FileStream sa = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (FileStream sb = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                byte[] ba = new byte[81920], bb = new byte[81920];
                while (true)
                {
                    int na = sa.Read(ba, 0, ba.Length);
                    int nb = sb.Read(bb, 0, bb.Length);
                    if (na != nb) return false;
                    if (na == 0) return true;
                    for (int i = 0; i < na; i++) if (ba[i] != bb[i]) return false;
                }
            }
        }

        public static int SelfPid
        {
            get
            {
                if (_selfPid == 0) { try { _selfPid = GetCurrentProcessId(); } catch { _selfPid = Process.GetCurrentProcess().Id; } }
                return _selfPid;
            }
        }

        // ───────────────────────── 配置格式化与解析 ─────────────────────────

        private static bool DetectBlurSupported()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("CurrentBuildNumber");
                        int build;
                        if (v != null && int.TryParse(v.ToString(), out build)) return build < 26100;
                    }
                }
            }
            catch { }
            try
            {
                Version ver = Environment.OSVersion.Version;
                if (ver.Major >= 10) return ver.Build < 26100;
            }
            catch { }
            return false;
        }

        public static string ModeDisplayName(string mode)
        {
            if (string.IsNullOrEmpty(mode)) return "Normal";
            if (mode == "normal") return "Normal";
            if (mode == "opaque") return "Opaque";
            if (mode == "clear") return "Clear";
            if (mode == "blur") return "Blur";
            if (mode == "acrylic") return "Acrylic";
            return mode;
        }

        public static string NormalizeMode(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "opaque" || m == "clear" || m == "acrylic") return m;
            if (m == "blur") return BlurSupported ? "blur" : "acrylic";
            return "normal";
        }

        public static string NormalizeColor(string hex)
        {
            int r, g, b, a;
            if (!ParseColor(hex, out r, out g, out b, out a)) return "#00000000";
            return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", r, g, b, a);
        }

        public static string NormalizeTrayColorMode(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "light" || m == "dark" || m == "custom") return m;
            // v18.59：system 与未知值统一走自动适配
            return "auto";
        }

        public static bool IsHex(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
            }
            return true;
        }

        private static string _autoTrayHex = "";
        private static int _autoTrayTick = 0;

        /// <summary>v18.59：自动托盘配色——采样任务栏右侧系统托盘区域的明暗，深色背景配冷白（与掌外液态玻璃一致），亮色背景配深色。</summary>
        private static string ResolveAutoTrayRgb()
        {
            int now = Environment.TickCount;
            if (_autoTrayHex.Length == 7 && unchecked(now - _autoTrayTick) >= 0 && unchecked(now - _autoTrayTick) < 900)
                return _autoTrayHex;
            string picked = "#F2F7FF";
            try
            {
                IntPtr h = FindWindow("Shell_TrayWnd", null);
                RECT rc;
                int x = 0, y = 0, w = 0, hh = 0;
                if (h != IntPtr.Zero && GetWindowRect(h, out rc))
                {
                    int tbw = rc.Right - rc.Left, tbh = rc.Bottom - rc.Top;
                    if (tbw > 200 && tbh >= 16)
                    {
                        w = Math.Min(460, Math.Max(180, tbw / 5));
                        x = rc.Right - w;
                        y = rc.Top;
                        hh = tbh;
                    }
                }
                if (w >= 40 && hh >= 12)
                {
                    using (Bitmap bmp = new Bitmap(w, hh))
                    {
                        using (Graphics g = Graphics.FromImage(bmp))
                            g.CopyFromScreen(x, y, 0, 0, new Size(w, hh));
                        double sum = 0.0;
                        int count = 0;
                        for (int py = 1; py < hh; py += 3)
                        {
                            for (int px = 1; px < w; px += 3)
                            {
                                Color c = bmp.GetPixel(px, py);
                                sum += 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
                                count++;
                            }
                        }
                        if (count > 0)
                        {
                            double avg = sum / count;
                            picked = avg < 150.0 ? "#F2F7FF" : "#0F172A";
                        }
                    }
                }
            }
            catch { }
            _autoTrayHex = picked;
            _autoTrayTick = Environment.TickCount;
            return picked;
        }

        /// <summary>系统托盘配色模式最终使用的 #RRGGBB。</summary>
        public static string ResolveTrayRgbHex(TaskbarTransparencyConfig cfg)
        {
            if (cfg == null) return "";
            string m = NormalizeTrayColorMode(cfg.TrayColorMode);
            if (m == "auto") return ResolveAutoTrayRgb();
            if (m == "light") return "#F2F7FF";
            if (m == "dark") return "#0F172A";
            string h = (cfg.TrayColorHex ?? "").Trim().TrimStart('#');
            if (h.Length != 6 || !IsHex(h)) return "#F2F7FF";
            return "#" + h.ToUpperInvariant();
        }

        public static bool ParseColor(string hex, out int r, out int g, out int b, out int a)
        {
            r = g = b = a = 0;
            if (string.IsNullOrEmpty(hex)) return false;
            string s = hex.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 8) return false;
            int v;
            if (!int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
            r = (v >> 24) & 0xFF;
            g = (v >> 16) & 0xFF;
            b = (v >> 8) & 0xFF;
            a = v & 0xFF;
            return true;
        }

        public static Color ParseRgbColor(string hex)
        {
            int r, g, b, a;
            if (!ParseColor(hex, out r, out g, out b, out a)) return Color.FromArgb(28, 28, 28);
            return Color.FromArgb(r, g, b);
        }

        public static int ColorAlphaPercent(string hex)
        {
            int r, g, b, a;
            if (!ParseColor(hex, out r, out g, out b, out a)) return 0;
            return (a * 100 + 127) / 255;
        }

        public static string FormatRgba(int r, int g, int b, int alphaPercent)
        {
            if (alphaPercent < 0) alphaPercent = 0;
            if (alphaPercent > 100) alphaPercent = 100;
            int a = (alphaPercent * 255 + 50) / 100;
            return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", r & 0xFF, g & 0xFF, b & 0xFF, a & 0xFF);
        }

        public static string FormatRgbHex(string hex)
        {
            int r, g, b, a;
            if (!ParseColor(hex, out r, out g, out b, out a)) return "#000000";
            return string.Format("#{0:X2}{1:X2}{2:X2}", r, g, b);
        }

        public static int StateIndexOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            for (int i = 0; i < States.Length; i++)
                if (string.Equals(States[i].Key, key, StringComparison.OrdinalIgnoreCase)) return i;
            return 0;
        }

        public static string StateLabel(string key)
        {
            return States[StateIndexOf(key)].Label;
        }

        /// <summary>生成 TAP 侧读取的纯 ASCII key=value 配置文本（原子写入，避免 TAP 读到半截）。</summary>
        public static string BuildConfigText(TaskbarTransparencyConfig cfg, string activeStateKey)
        {
            if (cfg == null) return "enabled=0\nmode=normal\ncolor=#00000000\nborder=1\nowner_pid=0\n";
            cfg.EnsureDefaults();
            bool enabled = cfg.Enabled;
            string mode = "normal";
            string color = "#00000000";
            if (enabled)
            {
                TaskbarStateSetting s = cfg.Get(activeStateKey);
                mode = NormalizeMode(s.Mode);
                color = NormalizeColor(s.Color);
            }
            StringBuilder sb = new StringBuilder();
            sb.Append("enabled=").Append(enabled ? "1" : "0").Append('\n');
            sb.Append("mode=").Append(mode).Append('\n');
            sb.Append("color=").Append(color).Append('\n');
            sb.Append("border=").Append(cfg.HideBorder ? "0" : "1").Append('\n');
            string trayRgb = enabled ? ResolveTrayRgbHex(cfg) : "";
            bool trayOn = trayRgb.Length == 7;
            sb.Append("tray_enabled=").Append(trayOn ? "1" : "0").Append('\n');
            sb.Append("tray_color=").Append(trayOn ? trayRgb + "FF" : "#FFFFFFFF").Append('\n');
            sb.Append("owner_pid=").Append(enabled ? SelfPid : 0).Append('\n');
            return sb.ToString();
        }

        private static void WriteConfigIfChanged(string text, bool force)
        {
            lock (_gate)
            {
                if (!force && _lastCfgText != null && string.Equals(_lastCfgText, text, StringComparison.Ordinal)) return;
                try
                {
                    Directory.CreateDirectory(CfgDir);
                    string tmp = CfgPath + ".tmp";
                    File.WriteAllText(tmp, text, Encoding.ASCII);
                    if (File.Exists(CfgPath))
                    {
                        try { File.Replace(tmp, CfgPath, null); }
                        catch
                        {
                            try { File.Copy(tmp, CfgPath, true); } catch { }
                            try { File.Delete(tmp); } catch { }
                        }
                    }
                    else
                    {
                        try { File.Move(tmp, CfgPath); }
                        catch
                        {
                            try { File.Copy(tmp, CfgPath, true); } catch { }
                            try { File.Delete(tmp); } catch { }
                        }
                    }
                    _lastCfgText = text;
                }
                catch { }
            }
        }

        public static TaskbarEngineStatus ReadStatus()
        {
            TaskbarEngineStatus st = new TaskbarEngineStatus();
            try
            {
                if (!File.Exists(StatusPath)) return st;
                string text;
                using (FileStream fs = new FileStream(StatusPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                    text = sr.ReadToEnd();
                string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < lines.Length; i++)
                {
                    int eq = lines[i].IndexOf('=');
                    if (eq <= 0) continue;
                    string k = lines[i].Substring(0, eq).Trim();
                    string v = lines[i].Substring(eq + 1).Trim();
                    if (k == "pid") { int n; if (int.TryParse(v, out n)) st.Pid = n; }
                    else if (k == "attached") st.Attached = (v == "1");
                    else if (k == "fills") { int n; if (int.TryParse(v, out n)) st.Fills = n; }
                    else if (k == "borders") { int n; if (int.TryParse(v, out n)) st.Borders = n; }
                    else if (k == "mode") st.Mode = v;
                    else if (k == "effective") st.Effective = v;
                    else if (k == "owner_pid") { int n; if (int.TryParse(v, out n)) st.OwnerPid = n; }
                    else if (k == "owner_alive") st.OwnerAlive = (v == "1");
                    else if (k == "updated") { long n; if (long.TryParse(v, out n)) st.Updated = n; }
                }
                st.Valid = st.Pid > 0 && st.Updated > 0;
            }
            catch { }
            return st;
        }

        private static long UnixNow()
        {
            try { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }
            catch { return 0; }
        }

        // ───────────────────────── 注入与心跳 ─────────────────────────

        private static bool ProcessAlive(int pid)
        {
            if (pid <= 0) return false;
            IntPtr h = IntPtr.Zero;
            try
            {
                h = OpenProcess(0x1000, false, pid);
                if (h == IntPtr.Zero) return false;
                uint code;
                if (!GetExitCodeProcess(h, out code)) return false;
                return code == 259; // STILL_ACTIVE
            }
            catch { return false; }
            finally { if (h != IntPtr.Zero) try { CloseHandle(h); } catch { } }
        }

        /// <summary>v18.54：任务栏 XAML 任务栏内容是否已经创建（用于 explorer 重启/登录后尽早安全连接，不必死等 5 秒）。</summary>
        private static bool IsTaskbarXamlReady(IntPtr tray)
        {
            bool ready = false;
            try
            {
                EnumChildWindows(tray, delegate(IntPtr h, IntPtr l)
                {
                    if (GetParent(h) != tray) return true;
                    StringBuilder sb = new StringBuilder(96);
                    GetClassName(h, sb, sb.Capacity);
                    if (string.Equals(sb.ToString(), "Windows.UI.Composition.DesktopWindowContentBridge", StringComparison.OrdinalIgnoreCase)
                        && IsWindowVisible(h))
                    {
                        RECT rc;
                        if (GetClientRect(h, out rc) && rc.Right - rc.Left > 120 && rc.Bottom - rc.Top > 16)
                        {
                            ready = true;
                            return false;
                        }
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return ready;
        }

        /// <summary>
        /// v18.54：启动早期预热。AppState 构造、主界面/托盘/歌词窗口初始化通常要数百毫秒到 1 秒多，
        /// 这里在独立高优先级线程里直接从磁盘读任务栏透明配置并立即写入生效外观、开始连接 explorer，
        /// 让任务栏在掌外界面出现前就变为透明（对齐 TranslucentTB 的启动观感）。
        /// </summary>
        public static void KickStartup()
        {
            if (Interlocked.CompareExchange(ref _kickStarted, 1, 0) != 0) return;
            _kickCancel = false;
            try
            {
                Thread t = new Thread(delegate()
                {
                    JavaScriptSerializer js = new JavaScriptSerializer();
                    for (int i = 0; i < 120 && !_kickCancel; i++)
                    {
                        try
                        {
                            AppConfig cfg = null;
                            try
                            {
                                if (File.Exists(AppPaths.ConfigPath))
                                {
                                    string text = File.ReadAllText(AppPaths.ConfigPath, Encoding.UTF8);
                                    cfg = js.Deserialize<AppConfig>(text);
                                }
                            }
                            catch { cfg = null; }
                            if (cfg == null) cfg = new AppConfig();
                            if (cfg.TaskbarTransparency == null) cfg.TaskbarTransparency = new TaskbarTransparencyConfig();
                            cfg.TaskbarTransparency.EnsureDefaults();
                            MigrateConfig(cfg.TaskbarTransparency);
                            Tick(cfg, false);
                            if (!cfg.TaskbarTransparency.Enabled) return;
                            TaskbarEngineStatus st = ReadStatus();
                            bool fresh = st.Valid && st.Attached && st.Pid > 0 && st.Updated > 0
                                && Math.Abs(UnixNow() - st.Updated) <= 6 && st.Fills > 0;
                            if (fresh) return;
                        }
                        catch { }
                        try { Thread.Sleep(i < 24 ? 70 : 160); } catch { return; }
                    }
                });
                t.IsBackground = true;
                t.Priority = ThreadPriority.AboveNormal;
                t.Name = "TaskbarEngineWarmup";
                t.Start();
            }
            catch { }
        }

        /// <summary>UI 主定时器开始工作后调用：停止早期预热线程，避免继续用磁盘旧配置覆盖后续修改。</summary>
        public static void CancelKickStartup()
        {
            _kickCancel = true;
        }

        private static bool EnsureAttached(out string error)
        {
            error = "";
            IntPtr tray = FindWindow("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero) { error = "未能找到 Windows 任务栏"; return false; }
            uint trayPidU;
            uint tid = GetWindowThreadProcessId(tray, out trayPidU);
            int trayPid = (int)trayPidU;
            // explorer 重启后旧钩子随旧进程失效，清理句柄记录
            if (_hook != IntPtr.Zero && _hookExplorerPid != trayPid)
            {
                try { UnhookWindowsHookEx(_hook); } catch { }
                _hook = IntPtr.Zero;
                _hookExplorerPid = 0;
                _hookInstalledTick = 0;
            }

            TaskbarEngineStatus st = ReadStatus();
            long now = UnixNow();
            bool fresh = st.Valid && st.Attached && st.Pid > 0 && st.Updated > 0 && Math.Abs(now - st.Updated) <= 6;
            if (fresh && st.Pid == trayPid && st.Fills > 0)
            {
                // 已由当前 explorer 实例加载（无论是本进程还是历史测试注入的同一模块），无需重复注入
                return true;
            }

            // explorer 重启/登录后等待任务栏 XAML 服务就绪；过早调用 InitializeXamlDiagnosticsEx 会失败
            int explorerAgeMs = -1;
            try
            {
                using (Process ep = Process.GetProcessById(trayPid))
                {
                    explorerAgeMs = (int)(DateTime.Now - ep.StartTime).TotalMilliseconds;
                }
            }
            catch { explorerAgeMs = -1; }
            if (explorerAgeMs < 0)
            {
                int ageTick = Environment.TickCount;
                if (_ageGatePid != trayPid)
                {
                    _ageGatePid = trayPid;
                    _ageGateTick = ageTick;
                }
                explorerAgeMs = unchecked(ageTick - _ageGateTick);
            }
            // v18.54：不再死等 explorer 满 5 秒——登录/explorer 重启后只要任务栏窗口和 XAML 内容已就绪
            // （DesktopWindowContentBridge 可见且有尺寸），1.5 秒起即可安全连接，透明效果随任务栏一起出现；
            // 若 XAML 尚未就绪则继续按原规则等到 explorer 满 5 秒再注入，避免过早调用导致连接失败。
            if (explorerAgeMs < 5000)
            {
                bool readyEarly = explorerAgeMs >= 1500 && IsTaskbarXamlReady(tray);
                if (!readyEarly)
                {
                    error = "正在等待任务栏初始化";
                    _lastError = error;
                    return false;
                }
            }

            int tick = Environment.TickCount;
            // 仅在没有存活钩子时做最低间隔保护；钩子等待初始化期间交给下面的超时/重挂逻辑，避免一次失败被拖成数秒一轮
            if (_hook == IntPtr.Zero && _lastAttemptExplorerPid == trayPid && unchecked(tick - _lastAttemptTick) >= 0 && unchecked(tick - _lastAttemptTick) < 200)
            {
                error = _lastError;
                return false;
            }

            if (!File.Exists(DllPath))
            {
                string ensureErr;
                if (!EnsureEngineDll(out ensureErr))
                {
                    error = ensureErr;
                    _lastError = error;
                    return false;
                }
            }
            try
            {
                if (_dllModule == IntPtr.Zero) _dllModule = LoadLibrary(DllPath);
                if (_dllModule == IntPtr.Zero)
                {
                    error = "加载任务栏引擎 DLL 失败（错误码 " + Marshal.GetLastWin32Error() + "）";
                    _lastError = error;
                    return false;
                }
                IntPtr fn = GetProcAddress(_dllModule, "ZweiTapHookProc");
                if (fn == IntPtr.Zero)
                {
                    error = "任务栏引擎缺少导出函数";
                    _lastError = error;
                    return false;
                }
                if (_hook != IntPtr.Zero && _hookExplorerPid == trayPid)
                {
                    // 一次注入 2 秒后仍未生效：卸载旧 hook 并刷新消息队列让 DLL 干净卸载，稍后以全新 DLL 重新尝试
                    if (unchecked(Environment.TickCount - _hookInstalledTick) >= 2000)
                    {
                        try { UnhookWindowsHookEx(_hook); } catch { }
                        _hook = IntPtr.Zero;
                        _hookExplorerPid = 0;
                        _hookInstalledTick = 0;
                        _rearmWaitPid = trayPid;
                        _rearmWaitUntilTick = unchecked(Environment.TickCount + 120);
                        try
                        {
                            UIntPtr flushResult;
                            SendMessageTimeout(tray, WM_NULL, UIntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG | SMTO_BLOCK, 600, out flushResult);
                        }
                        catch { }
                        error = "正在重新连接任务栏初始化";
                        _lastError = error;
                        return false;
                    }
                }
                if (_rearmWaitPid == trayPid && unchecked(Environment.TickCount - _rearmWaitUntilTick) < 0)
                {
                    error = "正在等待任务栏重新连接";
                    _lastError = error;
                    return false;
                }
                if (_hook != IntPtr.Zero && _hookExplorerPid == trayPid)
                {
                    // 已向当前 explorer 注入，保持钩子存活；初始化线程完成注册前需要它钉住 DLL。
                    // v18.68.7：存活探测（跨进程 SendMessageTimeout WM_NULL）每 1.2 秒一次即可，
                    // 之前每个 300ms 节拍都发一次会持续占用 UI 线程与 explorer 消息循环。
                    int probeTick = Environment.TickCount;
                    if (_lastAliveProbeTick != -100000 && unchecked(probeTick - _lastAliveProbeTick) >= 0 && unchecked(probeTick - _lastAliveProbeTick) < 1200)
                    {
                        _lastError = "";
                        return true;
                    }
                    _lastAliveProbeTick = probeTick;
                    try
                    {
                        UIntPtr result;
                        SendMessageTimeout(tray, WM_NULL, UIntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG | SMTO_BLOCK, 600, out result);
                    }
                    catch { }
                    _lastError = "";
                    return true;
                }
                IntPtr hook = SetWindowsHookEx(WH_CALLWNDPROC, fn, _dllModule, tid);
                if (hook == IntPtr.Zero)
                {
                    error = "连接任务栏引擎失败（Win32 错误 " + Marshal.GetLastWin32Error() + "）";
                    _lastError = error;
                    return false;
                }
                _hook = hook;
                _hookExplorerPid = trayPid;
                _hookInstalledTick = Environment.TickCount;
                _lastAliveProbeTick = _hookInstalledTick;
                _lastAttemptExplorerPid = trayPid;
                _lastAttemptTick = tick;
                try
                {
                    UIntPtr result;
                    SendMessageTimeout(tray, WM_NULL, UIntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG | SMTO_BLOCK, 600, out result);
                }
                catch { }
                _lastError = "";
                return true;
            }
            catch (Exception ex)
            {
                error = "连接任务栏引擎异常：" + ex.Message;
                _lastError = error;
                return false;
            }
        }

        /// <summary>主循环节拍（约 600ms 一次）：检测当前桌面状态、按需写入生效配置并确保引擎已注入。</summary>
        public static void Tick(AppConfig appConfig, bool force)
        {
            if (appConfig == null) return;
            TaskbarTransparencyConfig tb = appConfig.TaskbarTransparency;
            if (tb == null) return;
            tb.EnsureDefaults();
            string stateKey = "desktop";
            if (tb.Enabled)
            {
                try { stateKey = DetectStateKey(); } catch { stateKey = "desktop"; }
                _lastStateKey = stateKey;
            }
            string text = BuildConfigText(tb, stateKey);
            WriteConfigIfChanged(text, force);
            if (tb.Enabled)
            {
                string err;
                EnsureAttached(out err);
            }
            else
            {
                _lastError = "";
            }
        }

        public static void ApplyNow(AppConfig appConfig)
        {
            try { Tick(appConfig, true); } catch { }
        }

        /// <summary>v18.44.3：检测是否有 TranslucentTB 等外部任务栏透明工具正在运行（同时挂钩可能覆盖掌外效果）。</summary>
        /// v18.68.3：结果缓存 5 秒——此前每次设置页重绘都会枚举一遍进程（约 20ms/帧），是慢机滚动卡顿的来源之一。
        private static bool _conflictCacheValue;
        private static int _conflictCacheTick;
        private static bool _conflictCacheReady;
        public static bool IsConflictingToolRunning()
        {
            int now = Environment.TickCount;
            if (_conflictCacheReady && unchecked(now - _conflictCacheTick) >= 0 && unchecked(now - _conflictCacheTick) < 5000)
                return _conflictCacheValue;
            bool running = false;
            try { running = Process.GetProcessesByName("TranslucentTB").Length > 0; }
            catch { running = false; }
            _conflictCacheValue = running;
            _conflictCacheTick = now;
            _conflictCacheReady = true;
            return running;
        }

        /// <summary>v18.44.2：开启任务栏透明引擎时调用——若当前场景仍是 Normal（看不出任何变化），自动改为 Acrylic。</summary>
        public static void PrepareForEnable(TaskbarTransparencyConfig tb)
        {
            if (tb == null) return;
            tb.EnsureDefaults();
            string active = "desktop";
            try { active = DetectStateKey(); } catch { active = "desktop"; }
            TaskbarStateSetting s = tb.Get(active);
            if (string.Equals(NormalizeMode(s.Mode), "normal", StringComparison.OrdinalIgnoreCase))
            {
                s.Mode = "acrylic";
                int r, g, b, a;
                if (ParseColor(s.Color, out r, out g, out b, out a) && a > 0)
                    s.Color = FormatRgba(r, g, b, a > 88 ? 80 : a * 100 / 255);
                else
                    s.Color = "#1C1C1CCC";
            }
        }

        /// <summary>v18.44.2：旧配置首次运行时迁移——开启引擎且「桌面 / 有窗口」都是 Normal 时自动改为 Acrylic；返回是否需要保存配置。</summary>
        public static bool MigrateConfig(TaskbarTransparencyConfig tb)
        {
            if (tb == null) return false;
            tb.EnsureDefaults();
            bool changed = false;
            if (tb.PresetVersion < 1)
            {
                if (tb.Enabled)
                {
                    TaskbarStateSetting d = tb.Get("desktop");
                    TaskbarStateSetting v = tb.Get("visible");
                    if (string.Equals(NormalizeMode(d.Mode), "normal", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(NormalizeMode(v.Mode), "normal", StringComparison.OrdinalIgnoreCase))
                    {
                        d.Mode = "acrylic";
                        if (ColorAlphaPercent(d.Color) <= 0) d.Color = "#1C1C1CCC";
                        v.Mode = "acrylic";
                        v.Color = d.Color;
                    }
                }
                tb.PresetVersion = 1;
                changed = true;
            }
            if (tb.PresetVersion < 2)
            {
                // v18.68.5：Clear 不能沿用 100% 不透明颜色（否则选 Clear 仍是一块实色，看起来设置没反应）；
                // Acrylic 的 100% 着色同样会变成实色，迁移为 80% 让毛玻璃可见；Opaque 统一按 100% 处理。
                if (tb.States != null)
                {
                    for (int i = 0; i < tb.States.Count; i++)
                    {
                        TaskbarStateSetting s = tb.States[i];
                        if (s == null) continue;
                        string mode = NormalizeMode(s.Mode);
                        int r, g, b, a;
                        if (!ParseColor(s.Color, out r, out g, out b, out a)) continue;
                        if (mode == "clear" && a != 0)
                            s.Color = FormatRgba(r, g, b, 0);
                        else if (mode == "acrylic" && a >= 250)
                            s.Color = FormatRgba(r, g, b, 80);
                        else if (mode == "opaque" && a != 255)
                            s.Color = FormatRgba(r, g, b, 100);
                    }
                }
                tb.PresetVersion = 2;
                changed = true;
            }
            return changed;
        }

        /// <summary>退出掌外时调用：关闭引擎生效开关并清空所有者 PID，TAP 在一个心跳内把任务栏恢复为系统默认外观。</summary>
        public static void Shutdown()
        {
            lock (_gate)
            {
                _lastCfgText = null;
            }
            try
            {
                WriteConfigIfChanged("enabled=0\nmode=normal\ncolor=#00000000\nborder=1\nowner_pid=0\n", true);
            }
            catch { }
            _lastError = "";
        }

        public static TaskbarEngineSnapshot GetSnapshot(AppConfig appConfig)
        {
            TaskbarEngineSnapshot s = new TaskbarEngineSnapshot();
            s.StateKey = _lastStateKey ?? "desktop";
            s.LastError = _lastError;
            TaskbarEngineStatus st = ReadStatus();
            long now = UnixNow();
            int trayPid = 0;
            IntPtr tray = FindWindow("Shell_TrayWnd", null);
            if (tray != IntPtr.Zero)
            {
                uint p;
                GetWindowThreadProcessId(tray, out p);
                trayPid = (int)p;
            }
            if (st.Valid && st.Attached && st.Updated > 0 && Math.Abs(now - st.Updated) <= 6 && (trayPid == 0 || st.Pid == trayPid))
            {
                s.Attached = true;
                s.ExplorerPid = st.Pid;
                s.Fills = st.Fills;
                s.Borders = st.Borders;
                s.Effective = st.Effective;
            }
            return s;
        }

        public static string FormatStatusLine(TaskbarEngineSnapshot snap, AppConfig appConfig)
        {
            TaskbarTransparencyConfig tb = appConfig != null ? appConfig.TaskbarTransparency : null;
            if (tb == null || !tb.Enabled) return "未启用 · 打开开关后自动连接任务栏引擎";
            if (snap != null && snap.Attached)
            {
                string eff = snap.Effective;
                if (string.IsNullOrEmpty(eff)) eff = "normal";
                return "引擎在线 · 当前：" + StateLabel(snap.StateKey) + " → " + ModeDisplayName(eff);
            }
            if (snap != null && !string.IsNullOrEmpty(snap.LastError)) return snap.LastError;
            return "正在连接任务栏引擎…";
        }

        // ───────────────────────── 桌面状态检测（对齐 TranslucentTB 优先级） ─────────────────────────

        private sealed class WinEntry
        {
            public IntPtr Hwnd;
            public uint Pid;
            public string Cls = "";
            public string Title = "";
            public int W;
            public int H;
            public bool Zoomed;
            public bool Cloaked;
        }

        private static bool IsCloakedWindow(IntPtr hwnd)
        {
            try
            {
                int cloaked;
                if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0) return cloaked != 0;
            }
            catch { }
            return false;
        }

        private static string GetProcNameCached(uint pid, Dictionary<uint, string> cache)
        {
            string name;
            if (cache.TryGetValue(pid, out name)) return name;
            name = "";
            try
            {
                Process p = Process.GetProcessById((int)pid);
                name = p.ProcessName;
            }
            catch { }
            cache[pid] = name;
            return name;
        }

        private static bool IsBatterySaverOn()
        {
            try
            {
                SYSTEM_POWER_STATUS sps;
                if (!GetSystemPowerStatus(out sps)) return false;
                return sps.SystemStatusFlag == 1;
            }
            catch { return false; }
        }

        private static readonly string[] IgnoredClasses = new string[]
        {
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
            "Windows.UI.Composition.DesktopWindowContentBridge", "ForegroundStaging",
            "MultitaskingViewFrame", "ApplicationManager_ImmersiveShellWindow",
            "Shell_InputSwitchTopLevelWindow", "NotifyIconOverflowWindow",
            "TopLevelWindowForOverflowXamlIsland", "Windows.Internal.Shell.TabProxyWindow",
            "TaskListThumbnailWnd", "tooltips_class32", "IME", "MSCTFIME UI",
            "Base_PresenceWnd", "EdgeUiInputTopWndClass", "DummyDWMListenerWindow",
            "SysShadow", "Button", "Static", "Edit",
            // 常驻全屏/浮层（NVIDIA 游戏内覆盖、系统输入与弹层宿主），不能算作「有可见窗口」
            "CEF-OSC-WIDGET", "Microsoft.UI.Content.PopupWindowSiteBridge",
            "Microsoft.UI.Content.DesktopChildSiteBridge", "Xaml_WindowedPopupClass",
            "NVIDIA GeForce Overlay", "Windows.UI.Core.CoreWindow"
        };

        private static bool IsIgnoredClass(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return true;
            for (int i = 0; i < IgnoredClasses.Length; i++)
                if (string.Equals(cls, IgnoredClasses[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>检测当前任务栏应使用的状态 key。优先级：省电 > 任务视图 > 开始菜单 > 搜索 > 最大化 > 有可见窗口 > 桌面。</summary>
        public static string DetectStateKey()
        {
            if (IsBatterySaverOn()) return "battery";
            IntPtr fg = GetForegroundWindow();
            uint fgPid = 0;
            if (fg != IntPtr.Zero) GetWindowThreadProcessId(fg, out fgPid);

            List<WinEntry> list = new List<WinEntry>();
            try
            {
                EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
                {
                    try
                    {
                        if (!IsWindowVisible(hwnd)) return true;
                        if (IsIconic(hwnd)) return true;
                        RECT rc;
                        if (!GetWindowRect(hwnd, out rc)) return true;
                        int w = rc.Right - rc.Left;
                        int h = rc.Bottom - rc.Top;
                        if (w <= 0 || h <= 0) return true;
                        StringBuilder sb = new StringBuilder(128);
                        GetClassName(hwnd, sb, sb.Capacity);
                        string cls = sb.ToString();
                        int ex = 0;
                        try { ex = GetWindowLong(hwnd, GWL_EXSTYLE); } catch { }
                        // 开始菜单 / 搜索 / 任务视图窗口常带 TOOLWINDOW / NOACTIVATE 样式，需先放行再由进程名判定
                        bool shellHostClass = string.Equals(cls, "Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(cls, "MultitaskingViewFrame", StringComparison.OrdinalIgnoreCase);
                        if (!shellHostClass)
                        {
                            if ((ex & WS_EX_TOOLWINDOW) != 0) return true;
                            if ((ex & WS_EX_NOACTIVATE) != 0) return true;
                        }
                        WinEntry e = new WinEntry();
                        e.Hwnd = hwnd;
                        e.Cls = cls;
                        e.W = w;
                        e.H = h;
                        e.Cloaked = IsCloakedWindow(hwnd);
                        if (e.Cloaked) return true;
                        uint pid;
                        GetWindowThreadProcessId(hwnd, out pid);
                        e.Pid = pid;
                        e.Zoomed = IsZoomed(hwnd);
                        StringBuilder tb = new StringBuilder(160);
                        GetWindowText(hwnd, tb, tb.Capacity);
                        e.Title = tb.ToString();
                        if (e.Title.IndexOf("NVIDIA GeForce Overlay", StringComparison.OrdinalIgnoreCase) >= 0
                            || e.Title.IndexOf("NVIDIA Overlay", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                        list.Add(e);
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { return "desktop"; }

            Dictionary<uint, string> procCache = new Dictionary<uint, string>();
            bool startVisible = false, searchVisible = false, taskViewVisible = false;
            for (int i = 0; i < list.Count; i++)
            {
                WinEntry e = list[i];
                if (e.Cls == "MultitaskingViewFrame" && e.W > 200 && e.H > 200) { taskViewVisible = true; continue; }
                if (e.Cls == "Windows.UI.Core.CoreWindow")
                {
                    string pn = GetProcNameCached(e.Pid, procCache);
                    if (string.Equals(pn, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase) && e.W > 100 && e.H > 100) startVisible = true;
                    else if (string.Equals(pn, "SearchHost", StringComparison.OrdinalIgnoreCase) && e.W > 100 && e.H > 100) searchVisible = true;
                    else if (string.Equals(pn, "ShellExperienceHost", StringComparison.OrdinalIgnoreCase) && e.W > 200 && e.H > 200) taskViewVisible = true;
                }
            }
            if (taskViewVisible) return "taskview";
            if (startVisible) return "start";
            if (searchVisible) return "search";

            WinEntry topApp = null;
            WinEntry fgEntry = null;
            for (int i = 0; i < list.Count; i++)
            {
                WinEntry e = list[i];
                if (e.Hwnd == fg) fgEntry = e;
                if (IsAppWindow(e, procCache))
                {
                    if (topApp == null) topApp = e;
                }
            }
            if (fgEntry != null && IsAppWindow(fgEntry, procCache))
            {
                return fgEntry.Zoomed ? "maximized" : "visible";
            }
            if (topApp != null)
            {
                return topApp.Zoomed ? "maximized" : "visible";
            }
            return "desktop";
        }

        private static bool IsAppWindow(WinEntry e, Dictionary<uint, string> procCache)
        {
            if (e == null) return false;
            if (IsIgnoredClass(e.Cls)) return false;
            if (e.W < 120 || e.H < 80) return false;
            if (e.Cls == "Windows.UI.Core.CoreWindow" || e.Cls == "MultitaskingViewFrame") return false;
            if (e.Cls == "ShellExperienceHost" || e.Cls == "SearchApp") return false;
            if (e.Title != null && (e.Title.IndexOf("NVIDIA GeForce Overlay", StringComparison.OrdinalIgnoreCase) >= 0 || e.Title.IndexOf("NVIDIA Overlay", StringComparison.OrdinalIgnoreCase) >= 0)) return false;
            // 掌外自己的普通窗口（主界面、设置页等）按普通应用窗口计入「有窗口 / 最大化」场景：
            // 在设置页里调「有窗口」外观时，任务栏应立即显示对应效果，而不是仍停留在「桌面」导致看起来毫无变化。
            // 任务栏电量条/歌词/弹窗等浮层是 TOOLWINDOW/NOACTIVATE，已在前面被过滤，不会误算。
            if (e.Cls == "ApplicationFrameWindow" && e.W >= 300 && e.H >= 200) return true;
            if (!string.IsNullOrEmpty(e.Title))
            {
                if (e.Title == "Program Manager" || e.Title == "任务视图" || e.Title == "Task View" || e.Title == "开始" || e.Title == "Start" || e.Title == "搜索" || e.Title == "Search") return false;
                return true;
            }
            string pn = GetProcNameCached(e.Pid, procCache);
            if (pn == "explorer" || pn == "ShellExperienceHost" || pn == "StartMenuExperienceHost" || pn == "SearchHost" || pn == "TextInputHost" || pn == "LockApp") return false;
            if (e.W >= 240 && e.H >= 160) return true;
            return false;
        }
    }
}