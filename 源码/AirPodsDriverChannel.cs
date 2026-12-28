using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace PeripheralBattery
{
/// <summary>
/// 掌外 AirPods 蓝牙配置文件驱动（ZwAap.sys）枚举与驱动包定位。
/// 驱动只绑定 AirPods 的 “AAP Server” BTHENUM 服务节点
/// （BTHENUM\{74EC2172-0BAD-4D01-8F77-997B2BE0722A}），暴露设备接口
/// {8F1A6C2E-4B7D-4C3A-9E5B-2A1F7C9D3E40}。不接管蓝牙适配器。
/// </summary>
public static class AirPodsDriver
{
    public const string InterfaceGuidString = "{8f1a6c2e-4b7d-4c3a-9e5b-2a1f7c9d3e40}";
    public const string ServiceName = "ZwAap";
    public const string HardwareIdPrefix = @"BTHENUM\{74EC2172-0BAD-4D01-8F77-997B2BE0722A}";
    public const uint IoctlGetInfo = 0x00222000; // CTL_CODE(FILE_DEVICE_UNKNOWN=0x22, 0x800, METHOD_BUFFERED=0, FILE_ANY_ACCESS=0)

    public sealed class Entry
    {
        public string Path = "";
        public string Address = "";
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_List_SizeW(out int pulLen, ref Guid pInterfaceClassGuid, string pDeviceID, int ulFlags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_ListW(ref Guid pInterfaceClassGuid, string pDeviceID, [Out] char[] buffer, int bufferLen, int ulFlags);

    private const int CM_GET_DEVICE_INTERFACE_LIST_PRESENT = 0;
    private static readonly Regex AddrRegex = new Regex(@"&0&([0-9A-Fa-f]{12})(?:_|#|\{|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>当前系统中已启动并注册了 ZwAap 设备接口的 AirPods（每个配对设备一个）。</summary>
    public static List<Entry> Enumerate()
    {
        List<Entry> list = new List<Entry>();
        try
        {
            Guid g = new Guid(InterfaceGuidString);
            int len;
            int cr = CM_Get_Device_Interface_List_SizeW(out len, ref g, null, CM_GET_DEVICE_INTERFACE_LIST_PRESENT);
            if (cr != 0 || len <= 1) return list;
            char[] buf = new char[len];
            cr = CM_Get_Device_Interface_ListW(ref g, null, buf, len, CM_GET_DEVICE_INTERFACE_LIST_PRESENT);
            if (cr != 0) return list;
            string all = new string(buf);
            string[] parts = all.Split(new char[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string p in parts)
            {
                if (string.IsNullOrWhiteSpace(p)) continue;
                Entry e = new Entry();
                e.Path = p;
                e.Address = ExtractAddress(p);
                list.Add(e);
            }
        }
        catch { }
        return list;
    }

    private static string ExtractAddress(string path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        try
        {
            Match m = AddrRegex.Match(path);
            if (m.Success) return m.Groups[1].Value.ToUpperInvariant();
        }
        catch { }
        return "";
    }

    public static bool HasInterfaceFor(string btAddr)
    {
        List<Entry> list = Enumerate();
        if (list.Count == 0) return false;
        if (string.IsNullOrEmpty(btAddr)) return true;
        foreach (Entry e in list)
            if (string.Equals(e.Address, btAddr, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static Entry FindFor(string btAddr)
    {
        List<Entry> list = Enumerate();
        if (list.Count == 0) return null;
        if (!string.IsNullOrEmpty(btAddr))
        {
            foreach (Entry e in list)
                if (string.Equals(e.Address, btAddr, StringComparison.OrdinalIgnoreCase)) return e;
            return null;
        }
        return list[0];
    }

    /// <summary>驱动服务是否已注册（INF 至少成功安装过一次；驱动文件位于 DriverStore，不一定复制到 System32\drivers）。</summary>
    public static bool ServiceExists()
    {
        try
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\ZwAap"))
                return k != null;
        }
        catch { return false; }
    }

    /// <summary>驱动包是否已安装到系统：服务已注册，或驱动文件已复制到系统驱动目录。</summary>
    public static bool IsDriverInstalled()
    {
        try
        {
            string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "ZwAap.sys");
            if (File.Exists(p)) return true;
        }
        catch { }
        return ServiceExists();
    }

    // ── v18.36.1：驱动节点状态（是否被安全启动 / 测试签名 / 问题码拦截）──

    public const int CM_PROB_FAILED_START = 0x0A;
    public const int CM_PROB_DISABLED = 0x16;
    public const int CM_PROB_FAILED_INSTALL = 0x1C;
    public const int CM_PROB_HARDWARE_DISABLED = 0x1D;
    public const int CM_PROB_DRIVER_FAILED_LOAD = 0x27;
    public const int CM_PROB_DRIVER_BLOCKED = 0x30;
    public const int CM_PROB_UNSIGNED_DRIVER = 0x34;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_List_SizeW(out int pulLen, string pszFilter, int ulFlags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_ListW(string pszFilter, [Out] char[] buffer, int pulLen, int ulFlags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNodeW(out int pdnDevInst, string pDeviceID, int ulFlags);
    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Get_DevNode_Status(out int pulStatus, out int pulProblemNumber, int dnDevInst, int ulFlags);

    private const int CM_GETIDLIST_FILTER_PRESENT = 0x00000100; // present devices only (um\cfgmgr32.h)

    public sealed class DriverStatusInfo
    {
        public bool Installed;
        public bool SysFile;
        public bool Service;
        public bool SecureBoot;
        public bool TestSigning;
        public int DeviceCount;       // 与本副耳机（或全部）匹配的 AAP 服务设备节点数
        public int TotalDeviceCount;  // 系统里全部 AirPods AAP 服务设备节点数
        public int WorstProblem;      // 首个非 0 的配置管理器问题码（0 表示正常）
        public bool DeviceOk;         // 至少一个节点已正常启动（problem == 0）
        public bool InterfacePresent; // 设备接口是否已在线
        public string DeviceIdSample = "";
        public string Reason = "";    // 被阻止加载时的中文原因（空表示无阻止）

        public bool Blocked { get { return Installed && !InterfacePresent && DeviceCount > 0 && !DeviceOk && Reason.Length > 0; } }
        public bool WaitingForDevice { get { return Installed && DeviceCount == 0; } }
    }

    private static List<string> EnumerateAaPodsNodes()
    {
        List<string> ids = new List<string>();
        try
        {
            // v18.36.1：直接按枚举器 BTHENUM + PRESENT 枚举当前在位的蓝牙设备，再按 AAP 服务节点前缀过滤，
            // 避免把历史幽灵节点（CM_PROB_PHANTOM）也算进设备数。
            string filter = "BTHENUM";
            int len;
            int cr = CM_Get_Device_ID_List_SizeW(out len, filter, CM_GETIDLIST_FILTER_PRESENT);
            if (cr != 0 || len <= 1) return ids;
            char[] buf = new char[len];
            cr = CM_Get_Device_ID_ListW(filter, buf, len, CM_GETIDLIST_FILTER_PRESENT);
            if (cr != 0) return ids;
            string all = new string(buf);
            foreach (string id in all.Split(new char[] { '\0' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!string.IsNullOrEmpty(id) && id.StartsWith(HardwareIdPrefix, StringComparison.OrdinalIgnoreCase))
                    ids.Add(id);
            }
        }
        catch { }
        return ids;
    }

    public static string ProblemName(int code)
    {
        switch (code)
        {
            case 0: return "正常";
            case CM_PROB_UNSIGNED_DRIVER: return "CM_PROB_UNSIGNED_DRIVER（未签名驱动被拒绝加载）";
            case CM_PROB_DRIVER_BLOCKED: return "CM_PROB_DRIVER_BLOCKED（驱动被系统策略阻止）";
            case CM_PROB_DRIVER_FAILED_LOAD: return "CM_PROB_DRIVER_FAILED_LOAD（驱动加载失败）";
            case CM_PROB_FAILED_START: return "CM_PROB_FAILED_START（设备启动失败）";
            case CM_PROB_FAILED_INSTALL: return "CM_PROB_FAILED_INSTALL（驱动安装失败）";
            case CM_PROB_DISABLED: return "CM_PROB_DISABLED（设备已禁用）";
            case CM_PROB_HARDWARE_DISABLED: return "CM_PROB_HARDWARE_DISABLED（硬件被禁用）";
            default: return "问题码 " + code + "（0x" + code.ToString("X") + "）";
        }
    }

    /// <summary>读取当前驱动完整状态：是否安装、安全启动/测试签名、AirPods AAP 服务节点问题码、设备接口是否在线。</summary>
    public static DriverStatusInfo GetStatus(string btAddr)
    {
        DriverStatusInfo st = new DriverStatusInfo();
        try
        {
            string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "ZwAap.sys");
            st.SysFile = File.Exists(p);
        }
        catch { }
        st.Service = ServiceExists();
        st.Installed = st.Service || st.SysFile;
        bool sb, ts;
        CheckBootPrerequisites(out sb, out ts);
        st.SecureBoot = sb;
        st.TestSigning = ts;
        try
        {
            List<string> all = EnumerateAaPodsNodes();
            st.TotalDeviceCount = all.Count;
            List<string> match = new List<string>();
            if (!string.IsNullOrEmpty(btAddr))
            {
                string needle = "&0&" + btAddr.ToUpperInvariant();
                foreach (string id in all)
                    if (id.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0) match.Add(id);
            }
            // 指定了目标耳机地址却找不到它的在位节点：不拿其他蓝牙设备的节点充数，按“等待设备连接”处理
            if (match.Count == 0 && string.IsNullOrEmpty(btAddr)) match = all;
            st.DeviceCount = match.Count;
            if (match.Count > 0) st.DeviceIdSample = match[0];
            foreach (string id in match)
            {
                int devInst, status, problem;
                if (CM_Locate_DevNodeW(out devInst, id, 0) == 0 && CM_Get_DevNode_Status(out status, out problem, devInst, 0) == 0)
                {
                    if (problem == 0) st.DeviceOk = true;
                    else if (st.WorstProblem == 0) st.WorstProblem = problem;
                }
            }
        }
        catch { }
        st.InterfacePresent = HasInterfaceFor(btAddr);
        st.Reason = BuildBlockReason(st);
        return st;
    }

    private static string BuildBlockReason(DriverStatusInfo st)
    {
        if (st == null || !st.Installed || st.InterfacePresent || st.DeviceCount == 0 || st.DeviceOk) return "";
        if (st.SecureBoot && !st.TestSigning)
            return "驱动包已安装，但安全启动（Secure Boot）仍开启，Windows 拒绝加载自签名驱动（" + ProblemName(st.WorstProblem) + "），测试签名也因安全启动策略无法开启。请重启进入 BIOS 关闭 Secure Boot 后，再运行安装脚本并重启电脑。";
        if (!st.SecureBoot && !st.TestSigning)
            return "驱动包已安装，但测试签名（testsigning）尚未启用，驱动无法加载（" + ProblemName(st.WorstProblem) + "）。请运行安装脚本开启测试签名并重启电脑。";
        if (st.SecureBoot && st.TestSigning)
            return "安全启动（Secure Boot）仍在生效，Windows 不会加载测试签名驱动。请在 BIOS 中关闭 Secure Boot 后重启电脑。";
        if (st.TestSigning && !st.SecureBoot)
            return "测试签名已开启，但驱动仍未加载（" + ProblemName(st.WorstProblem) + "）。请重启电脑后再打开本页；若仍失败请重新运行安装脚本。";
        return "驱动包已安装，但设备未启动（" + ProblemName(st.WorstProblem) + "）。请重启电脑；若仍失败请重新运行安装脚本。";
    }

    /// <summary>简短一行的被阻止原因（界面正文 / 状态栏用）。</summary>
    public static string ShortBlockReason(DriverStatusInfo st)
    {
        if (st == null || st.Reason.Length == 0) return "";
        if (st.SecureBoot && !st.TestSigning)
            return "驱动已安装但被安全启动（Secure Boot）拦截：请重启进入 BIOS 关闭 Secure Boot，再点击「修复驱动加载」并重启电脑。";
        if (!st.SecureBoot && !st.TestSigning)
            return "驱动已安装但测试签名未启用：点击「修复驱动加载」开启测试签名，然后重启电脑一次即可生效。";
        if (st.SecureBoot && st.TestSigning)
            return "安全启动仍开启，测试签名驱动无法加载：请在 BIOS 中关闭 Secure Boot 后重启电脑。";
        return "驱动已安装但设备未启动（" + ProblemName(st.WorstProblem) + "）：请重启电脑，或点击「修复驱动加载」重装后重启。";
    }

    /// <summary>当前主板进入 BIOS 关闭 Secure Boot 的具体按键与菜单路径。</summary>
    public static string FirmwareHint()
    {
        string m = "";
        try
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
            {
                if (k != null)
                {
                    m = ((k.GetValue("BaseBoardManufacturer") as string) ?? "") + " "
                        + ((k.GetValue("SystemManufacturer") as string) ?? "") + " "
                        + ((k.GetValue("BIOSVendor") as string) ?? "");
                }
            }
        }
        catch { }
        string u = m.ToUpperInvariant();
        if (u.Contains("MSI") || u.Contains("MICRO-STAR"))
            return "微星主板：重启后在开机出现 MSI 标志时连续按 Del 进入 BIOS → 切到 Settings（设置）→ Advanced（高级）→ Windows OS Configuration（Windows 操作系统配置）→ Secure Boot 改为 Disabled（禁用）→ 按 F10 保存并退出。";
        if (u.Contains("ASUS"))
            return "华硕主板：重启后在开机时按 Del 或 F2 进入 BIOS → 按 F7 进高级模式 → Boot（启动）→ Secure Boot → 将 OS Type 设为 Other OS（或 Secure Boot 设为 Disabled）→ 按 F10 保存并退出。";
        if (u.Contains("GIGABYTE"))
            return "技嘉主板：重启后在开机时按 Del 进入 BIOS → Boot（启动）→ Secure Boot → 设为 Disabled（禁用）→ 按 F10 保存并退出。";
        return "重启后在开机时按 Del 或 F2 进入 BIOS/UEFI → 在 Security（安全）或 Boot（启动）页面找到 Secure Boot（安全启动）→ 设为 Disabled（禁用）→ 按 F10 保存并退出。";
    }

    /// <summary>当前系统是否开启了安全启动（用于界面提示）。</summary>
    public static bool IsSecureBootEnabled()
    {
        bool sb, ts;
        CheckBootPrerequisites(out sb, out ts);
        return sb;
    }

    /// <summary>把驱动状态写入 data\poll.log（[aap-drv] 前缀），便于现场排查。</summary>
    public static void LogStatus(string tag, DriverStatusInfo st)
    {
        try
        {
            if (st == null) return;
            string problem = st.WorstProblem == 0 ? "none" : ProblemName(st.WorstProblem);
            string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "] [aap-drv] " + tag
                + ": installed=" + st.Installed + " service=" + st.Service + " sysFile=" + st.SysFile
                + " secureBoot=" + st.SecureBoot + " testSigning=" + st.TestSigning
                + " nodes=" + st.DeviceCount + "/" + st.TotalDeviceCount + " problem=" + problem
                + " iface=" + st.InterfacePresent + (st.Reason.Length > 0 ? " reason=" + st.Reason : "") + "\r\n";
            File.AppendAllText(AppPaths.LogPath, line, Encoding.UTF8);
        }
        catch { }
    }

    /// <summary>当前系统是否开启了测试签名 / 是否关闭了安全启动，仅用于界面提示。</summary>
    public static void CheckBootPrerequisites(out bool secureBoot, out bool testSigning)
    {
        secureBoot = false;
        testSigning = false;
        try
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State"))
            {
                if (k != null)
                {
                    object v = k.GetValue("UEFISecureBootEnabled");
                    if (v is int) secureBoot = ((int)v) != 0;
                }
            }
        }
        catch { }
        try
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control"))
            {
                if (k != null)
                {
                    string opts = k.GetValue("SystemStartOptions") as string;
                    if (!string.IsNullOrEmpty(opts) && opts.IndexOf("TESTSIGNING", StringComparison.OrdinalIgnoreCase) >= 0) testSigning = true;
                }
            }
        }
        catch { }
    }
}

/// <summary>驱动包安装脚本定位与一次性管理员安装入口（需测试签名；脚本负责创建/信任测试证书并安装驱动）。</summary>
public static class AirPodsDriverInstaller
{
    public static string FindScript()
    {
        string[] dirs = new string[]
        {
            AppDomain.CurrentDomain.BaseDirectory,
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "驱动"),
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "driver"),
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins", "apple-airpods", "driver")
        };
        foreach (string d in dirs)
        {
            try
            {
                string p = Path.Combine(d, "install-driver.ps1");
                if (File.Exists(p)) return p;
            }
            catch { }
        }
        return "";
    }

    /// <summary>以管理员身份静默运行随包安装脚本（仅用户点击安装时触发一次 UAC）。
    /// 返回：0=已安装可用；3=已安装但安全启动仍开启（需先关 Secure Boot 后重跑）；4=已安装需重启；
    /// 2=未获得管理员权限；5=包文件缺失；1223=用户取消 UAC；-1=启动失败；-3=等待超时。</summary>
    public static int RunElevatedEx(int timeoutMs, out string message, out string logTail)
    {
        message = "";
        logTail = "";
        string script = FindScript();
        if (string.IsNullOrEmpty(script))
        {
            message = "未在软件目录找到驱动安装脚本（驱动\\install-driver.ps1），请使用完整压缩包。";
            return 5;
        }
        string logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ZwAapDriver");
        try { Directory.CreateDirectory(logDir); } catch { }
        string logPath = Path.Combine(logDir, "install.log");
        try { if (File.Exists(logPath)) File.Delete(logPath); } catch { }
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\" -Quiet");
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process p = Process.Start(psi))
            {
                if (p == null) { message = "无法启动驱动安装程序"; return -1; }
                if (!p.WaitForExit(Math.Max(20000, timeoutMs)))
                {
                    message = "驱动安装仍在进行中，请稍候查看系统提示；安装完成后按提示重启电脑。";
                    return -3;
                }
                string tail = "";
                try { if (File.Exists(logPath)) tail = File.ReadAllText(logPath); } catch { }
                tail = (tail ?? "").Trim();
                if (tail.Length > 900) tail = tail.Substring(tail.Length - 900);
                logTail = tail;
                int code = p.ExitCode;
                switch (code)
                {
                    case 0:
                        message = "Apple AAP 驱动已安装并生效，可以直接控制 AirPods。";
                        break;
                    case 3:
                        message = "驱动包与证书已安装，但安全启动（Secure Boot）仍开启，驱动被 Windows 拒绝加载（尚未生效）。";
                        break;
                    case 4:
                        message = "驱动与测试签名已配置好，需要重启电脑一次后生效。";
                        break;
                    case 2:
                        message = "需要管理员权限：未获得管理员授权，驱动未安装。";
                        break;
                    case 5:
                        message = "驱动包文件不完整（缺少 ZwAap.sys / ZwAap.inf / ZwAap.cat / ZwAapTest.cer），请重新解压完整压缩包。";
                        break;
                    default:
                        message = "驱动安装未完成（脚本退出码 " + code + "），请查看下方安装日志。";
                        break;
                }
                return code;
            }
        }
        catch (Win32Exception wex)
        {
            if (wex.NativeErrorCode == 1223) message = "已取消管理员授权：安装驱动需要一次管理员权限。";
            else message = "启动驱动安装程序失败：" + wex.Message;
            return wex.NativeErrorCode == 1223 ? 1223 : -1;
        }
        catch (Exception ex)
        {
            message = "启动驱动安装程序失败：" + ex.Message;
            return -1;
        }
    }

    /// <summary>兼容旧调用：仅返回是否完全成功（退出码 0）。</summary>
    public static bool RunElevated(int timeoutMs, out string message)
    {
        string tail;
        int code = RunElevatedEx(timeoutMs, out message, out tail);
        return code == 0;
    }

    /// <summary>立即重启并进入 BIOS/UEFI 设置（shutdown /r /fw，需要 UEFI + 管理员授权）。</summary>
    public static bool RebootToFirmware(out string message)
    {
        message = "";
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo("shutdown.exe", "/r /fw /t 0");
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process p = Process.Start(psi))
            {
                if (p == null) { message = "无法启动重启命令，请手动重启电脑并在开机时按 Del/F2 进入 BIOS。"; return false; }
                if (!p.WaitForExit(15000))
                {
                    message = "已请求重启进入 BIOS 设置，请先保存所有工作。";
                    return true;
                }
                if (p.ExitCode != 0)
                {
                    message = "自动重启进入 BIOS 失败（shutdown 退出码 " + p.ExitCode + "）：请手动重启电脑，开机时按 Del 或 F2 进入 BIOS。";
                    return false;
                }
                message = "已请求重启进入 BIOS 设置。";
                return true;
            }
        }
        catch (Win32Exception wex)
        {
            if (wex.NativeErrorCode == 1223) message = "已取消管理员授权。";
            else message = "重启进入 BIOS 失败：" + wex.Message + "；请手动重启电脑，开机时按 Del 或 F2 进入 BIOS。";
            return false;
        }
        catch (Exception ex)
        {
            message = "重启进入 BIOS 失败：" + ex.Message + "；请手动重启电脑。";
            return false;
        }
    }

    /// <summary>立即重启电脑（需要管理员授权）。</summary>
    public static bool RebootNow(out string message)
    {
        message = "";
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo("shutdown.exe", "/r /t 0");
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process p = Process.Start(psi))
            {
                if (p == null) { message = "无法启动重启命令，请手动重启电脑。"; return false; }
                if (!p.WaitForExit(15000))
                {
                    message = "已请求重启电脑，请先保存所有工作。";
                    return true;
                }
                if (p.ExitCode != 0)
                {
                    message = "自动重启失败（shutdown 退出码 " + p.ExitCode + "）：请手动重启电脑。";
                    return false;
                }
                message = "已请求重启电脑。";
                return true;
            }
        }
        catch (Win32Exception wex)
        {
            if (wex.NativeErrorCode == 1223) message = "已取消管理员授权。";
            else message = "重启失败：" + wex.Message + "；请手动重启电脑。";
            return false;
        }
        catch (Exception ex)
        {
            message = "重启失败：" + ex.Message + "；请手动重启电脑。";
            return false;
        }
    }
}

/// <summary>
/// 驱动直连 AAP 通道（v18.36 路线二）：经 ZwAap.sys 的蓝牙配置文件接口直接收发 Apple AAP 帧。
/// 打开 = CreateFile（驱动绑定到同一副 AirPods 的 AAP Server 服务节点后，经 Windows BthPort 打开到该 AirPods 的
/// L2CAP PSM 0x1001 通道）；ReadFile = 收 1 个 AAP 帧；WriteFile = 发 1 个 AAP 帧；关闭句柄 = 关闭 L2CAP。
/// 不接管蓝牙适配器，不动 A2DP / HFP 音频，不需要 usbip-win2、不需要独立引擎或后台服务。
/// AAP 会话初始化（Handshake → Features 0x4D → Subscribe + OwnsConnection）在本类中完成（与原引擎 L2CAP 状态机一致）。
/// </summary>
public sealed class AirPodsDriverChannel : IAirPodsAapChannel
{
    private static readonly IntPtr InvalidHandle = new IntPtr(-1);
    private const int ERROR_IO_PENDING = 997;

    private static void AapLog(string msg)
    {
        try
        {
            File.AppendAllText(AppPaths.LogPath,
                "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "] [aap-drv] " + msg + "\r\n",
                Encoding.UTF8);
        }
        catch { }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadFile(IntPtr h, IntPtr buf, int toRead, IntPtr bytesRead, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteFile(IntPtr h, IntPtr buf, int toWrite, IntPtr bytesWritten, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(IntPtr h, uint code, IntPtr inBuf, int inSize, IntPtr outBuf, int outSize, IntPtr bytesReturned, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetOverlappedResult(IntPtr h, IntPtr ov, out int transferred, bool wait);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CancelIoEx(IntPtr h, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr h, uint ms);

    [StructLayout(LayoutKind.Sequential)]
    private struct ZwAapDeviceInfo
    {
        public uint Size;
        public uint Version;
        public ulong RemoteAddress;
        public ulong LocalAddress;
        public uint Psm;
        public uint LocalFeatures;
        public uint ChannelOpen;
        public uint Reserved;
    }

    /// <summary>自己分配在非托管堆上的 OVERLAPPED + 事件，避免 ref 结构在异步完成期间被移动。</summary>
    private sealed class IoSlot : IDisposable
    {
        public readonly ManualResetEvent Ev = new ManualResetEvent(false);
        public readonly IntPtr OvPtr;
        public IoSlot()
        {
            OvPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
            Reset();
        }
        public void Reset()
        {
            Ev.Reset();
            NativeOverlapped ov = new NativeOverlapped();
            ov.EventHandle = Ev.SafeWaitHandle.DangerousGetHandle();
            Marshal.StructureToPtr(ov, OvPtr, false);
        }
        public void Dispose()
        {
            try { Marshal.FreeHGlobal(OvPtr); } catch { }
            try { Ev.Close(); } catch { }
        }
    }

    private IntPtr _h = InvalidHandle;
    private string _btAddr = "";
    private string _devicePath = "";
    private ZwAapDeviceInfo _info;
    private bool _hasInfo;

    private readonly object _sync = new object();
    private readonly object _writeSync = new object();
    private Thread _reader;
    private volatile bool _running;
    private IoSlot _readSlot;
    private int _readSlotBusy; // 1 while the reader has a pending OVERLAPPED ReadFile on _readSlot
    private IoSlot _writeSlot;
    private IoSlot _ioctlSlot;

    private bool _serviceOnline, _aapConnected, _safeMode, _aclPresent;
    private long _packetsRx, _packetsTx;
    private int _lastDisconnectReason = -1;
    private string _lastError = "";
    private readonly ManualResetEvent _frameEvent = new ManualResetEvent(false);

    private AirPodsH2State _state = new AirPodsH2State();
    private bool _hasEarRaw;
    private int _lastEarPrimary, _lastEarSecondary;
    private readonly Dictionary<int, int> _evtSeq = new Dictionary<int, int>();

    // 本类负责的 AAP 会话初始化：0=未开始 1=已发 Handshake 2=已发 Features(0x4D) 3=已订阅+OwnsConnection
    private int _initStage;
    private bool _reasked;
    private bool _settingsBurstSeen;
    private bool _frameLogCountMax;
    private int _frameLogCount;
    private int _connectedAtMs;

    public bool IsSimulated { get { return false; } }
    public bool IsOpen { get { return _h != InvalidHandle; } }
    public bool ServiceOnline { get { lock (_sync) return _serviceOnline; } }
    public bool AapConnected { get { lock (_sync) return _aapConnected && !_safeMode; } }
    public bool SafeMode { get { lock (_sync) return _safeMode; } }
    public bool AdapterTaken { get { return false; } }
    public bool AclPresent { get { lock (_sync) return _aclPresent; } }
    public long PacketsRx { get { lock (_sync) return _packetsRx; } }
    public long PacketsTx { get { lock (_sync) return _packetsTx; } }
    public int LastDisconnectReason { get { lock (_sync) return _lastDisconnectReason; } }
    public string LastError { get { lock (_sync) return _lastError ?? ""; } }
    public AirPodsH2State State { get { lock (_sync) return _state.Clone(); } }
    public string InitStage
    {
        get
        {
            lock (_sync)
            {
                switch (_initStage)
                {
                    case 1: return "Handshake 已发送";
                    case 2: return "Features(0x4D) 已发送";
                    case 3: return "已订阅通知";
                    default: return _aapConnected ? "等待初始化" : "未开始";
                }
            }
        }
    }

    public void SetTarget(string btAddr)
    {
        _btAddr = string.IsNullOrEmpty(btAddr) ? "" : btAddr.Trim().ToUpperInvariant();
    }

    public void SetModel(int pid)
    {
        lock (_sync)
        {
            _state.ProductId = pid;
            _state.Caps = AirPodsModels.Caps(pid);
        }
    }

    public static bool IsDriverChannelPresent(string btAddr)
    {
        return AirPodsDriver.HasInterfaceFor(btAddr);
    }

    private static int RunOverlapped(IntPtr h, IoSlot slot, Func<bool> start, out int err)
    {
        err = 0;
        if (slot == null) { err = 6; return -1; }
        slot.Reset();
        bool ok = start();
        if (!ok)
        {
            err = Marshal.GetLastWin32Error();
            if (err != ERROR_IO_PENDING) return -1;
            err = 0;
        }
        int transferred;
        if (!GetOverlappedResult(h, slot.OvPtr, out transferred, true))
        {
            err = Marshal.GetLastWin32Error();
            return -1;
        }
        return transferred;
    }

    private static string ErrText(int err)
    {
        try { return new Win32Exception(err).Message + " (" + err + ")"; } catch { return "错误码 " + err; }
    }

    private bool TryQueryInfo(out ZwAapDeviceInfo info)
    {
        info = new ZwAapDeviceInfo();
        IntPtr h = _h;
        if (h == InvalidHandle || _ioctlSlot == null) return false;
        IntPtr buf = Marshal.AllocHGlobal(64);
        try
        {
            for (int i = 0; i < 64; i++) Marshal.WriteByte(buf, i, 0);
            int err;
            int n = RunOverlapped(h, _ioctlSlot, delegate
            {
                return DeviceIoControl(h, AirPodsDriver.IoctlGetInfo, IntPtr.Zero, 0, buf, 64, IntPtr.Zero, _ioctlSlot.OvPtr);
            }, out err);
            if (n < 0) return false;
            info = (ZwAapDeviceInfo)Marshal.PtrToStructure(buf, typeof(ZwAapDeviceInfo));
            if (info.Size < 40) return false;
            return true;
        }
        catch { return false; }
        finally { try { Marshal.FreeHGlobal(buf); } catch { } }
    }

    /// <summary>
    /// 打开驱动通道（会阻塞到驱动完成到该 AirPods 的 L2CAP 0x1001 连接或失败，请放到后台线程调用）。
    /// 成功后立即发送 AAP Handshake，随后按 Handshake ACK → Features(0x4D) → ACK 0x2B → Subscribe+OwnsConnection 推进。
    /// </summary>
    public bool Open(int waitStatusMs)
    {
        if (IsOpen) return true;
        AirPodsDriver.Entry ent = AirPodsDriver.FindFor(_btAddr);
        if (ent == null)
        {
            lock (_sync)
            {
                _lastError = string.IsNullOrEmpty(_btAddr)
                    ? "未找到 AirPods 的 AAP 蓝牙配置文件驱动接口（请先安装并启用 ZwAap 驱动）"
                    : "未找到该 AirPods 的 AAP 驱动接口：驱动未安装，或这副耳机当前未在系统蓝牙中连接";
            }
            return false;
        }
        _devicePath = ent.Path;
        if (!string.IsNullOrEmpty(ent.Address)) _btAddr = ent.Address;

        // 驱动 EvtDeviceFileCreate 会同步发起 L2CAP 连接，因此这里可能等待数秒；调用方必须在后台线程执行。
        // FILE_FLAG_OVERLAPPED 仅用于后续 ReadFile/WriteFile/DeviceIoControl，Create 本身仍同步返回。
        IntPtr h = CreateFileW(ent.Path, 0x80000000u | 0x40000000u, 3u, IntPtr.Zero, 3u, 0x40000000u, IntPtr.Zero);
        if (h == InvalidHandle)
        {
            int err = Marshal.GetLastWin32Error();
            lock (_sync)
            {
                _lastError = "打开 AAP 驱动通道失败：" + ErrText(err);
                _lastDisconnectReason = err;
            }
            AapLog("CreateFile failed path=" + ent.Path + " err=" + err);
            return false;
        }

        _h = h;
        _readSlot = new IoSlot();
        _writeSlot = new IoSlot();
        _ioctlSlot = new IoSlot();
        _readSlotBusy = 0;

        ZwAapDeviceInfo info;
        _hasInfo = TryQueryInfo(out info);
        if (_hasInfo) _info = info;

        _frameEvent.Reset();
        lock (_sync)
        {
            _serviceOnline = true;
            _aapConnected = true;
            _safeMode = false;
            _aclPresent = true;
            _lastDisconnectReason = -1;
            _lastError = "";
            _initStage = 0;
            _reasked = false;
            _settingsBurstSeen = false;
            _frameLogCount = 0;
            _frameLogCountMax = false;
            _connectedAtMs = Environment.TickCount;
            _packetsRx = 0;
            _packetsTx = 0;
            _state.ResetForDisconnect();
            if (_state.ProductId != 0) _state.Caps = AirPodsModels.Caps(_state.ProductId);
        }
        _running = true;
        _reader = new Thread(ReadLoop);
        _reader.IsBackground = true;
        _reader.Name = "AirPodsAapDriverReader";
        _reader.Start();

        AapLog("driver channel opened addr=" + _btAddr + " path=" + ent.Path
            + (_hasInfo ? (" remote=0x" + info.RemoteAddress.ToString("X") + " local=0x" + info.LocalAddress.ToString("X") + " psm=0x" + info.Psm.ToString("X") + " ver=0x" + info.Version.ToString("X")) : ""));

        // 与原引擎 L2CAP 状态机一致：通道 OPEN 后先只发 Handshake，等 ACK 再发 Features(0x4D)。
        lock (_sync) { _initStage = 1; }
        try
        {
            WriteRaw(AirPodsAapProtocol.BuildHandshake());
            AapLog("init -> send Handshake");
        }
        catch (Exception ex)
        {
            lock (_sync) { _lastError = "发送 AAP Handshake 失败：" + ex.Message; }
            AapLog("send Handshake failed: " + ex.Message);
        }
        return true;
    }

    private bool WriteRaw(byte[] frame)
    {
        if (frame == null || frame.Length == 0) return false;
        IntPtr h = _h;
        if (h == InvalidHandle) throw new InvalidOperationException("驱动通道未打开");
        lock (_writeSync)
        {
            IoSlot slot = _writeSlot;
            if (slot == null) throw new InvalidOperationException("驱动通道写入槽不可用");
            GCHandle pin = GCHandle.Alloc(frame, GCHandleType.Pinned);
            try
            {
                IntPtr ptr = pin.AddrOfPinnedObject();
                int err;
                int n = RunOverlapped(h, slot, delegate
                {
                    return WriteFile(h, ptr, frame.Length, IntPtr.Zero, slot.OvPtr);
                }, out err);
                if (n < 0) throw new IOException("WriteFile 失败：" + ErrText(err));
                if (n != frame.Length) throw new IOException("WriteFile 仅写入 " + n + "/" + frame.Length + " 字节");
                return true;
            }
            finally { pin.Free(); }
        }
    }

    public void SendFrame(byte[] frame)
    {
        if (frame == null) return;
        WriteRaw(frame);
        lock (_sync) { _packetsTx++; }
    }

    /// <summary>声明本端接管连接（OwnsConnection 0x06）：每次切换聆听模式前发送，让耳机把音频控制权交回本机。</summary>
    public void ClaimConnection()
    {
        if (!AapConnected) return;
        try
        {
            byte[] frame = AirPodsAapProtocol.BuildClaimConnection();
            SendFrame(frame);
            AapLog("send claim (owns connection) hex=" + AirPodsAapProtocol.Hex(frame));
        }
        catch { }
    }

    private void ReadLoop()
    {
        byte[] chunk = new byte[2048];
        GCHandle pin = GCHandle.Alloc(chunk, GCHandleType.Pinned);
        IntPtr ptr = pin.AddrOfPinnedObject();
        IoSlot slot = _readSlot;
        try
        {
            while (_running)
            {
                IntPtr h = _h;
                if (h == InvalidHandle) break;
                int err;
                Interlocked.Exchange(ref _readSlotBusy, 1);
                int got;
                try
                {
                    got = RunOverlapped(h, slot, delegate
                    {
                        return ReadFile(h, ptr, chunk.Length, IntPtr.Zero, slot.OvPtr);
                    }, out err);
                }
                finally { Interlocked.Exchange(ref _readSlotBusy, 0); }
                if (got < 0)
                {
                    if (_running) MarkDisconnected("读取 AAP 驱动通道失败：" + ErrText(err), err);
                    break;
                }
                if (got == 0) continue;
                byte[] raw = new byte[got];
                Buffer.BlockCopy(chunk, 0, raw, 0, got);
                lock (_sync) { _packetsRx++; }
                try { HandleFrame(raw); }
                catch (Exception ex) { AapLog("handle frame error: " + ex.Message); }
            }
        }
        catch (Exception ex)
        {
            if (_running) MarkDisconnected("AAP 驱动通道读线程异常：" + ex.Message, -1);
        }
        finally
        {
            try { pin.Free(); } catch { }
            if (_running)
            {
                MarkDisconnected("AAP 驱动通道已断开", -1);
            }
        }
        AapLog("reader exited");
    }

    private void MarkDisconnected(string reason, int err)
    {
        bool changed = false;
        lock (_sync)
        {
            if (_aapConnected || _serviceOnline) changed = true;
            _aapConnected = false;
            _serviceOnline = false;
            _lastError = reason ?? "";
            if (err > 0) _lastDisconnectReason = err;
            _initStage = 0;
            _state.ResetForDisconnect();
            _hasEarRaw = false;
            _reasked = false;
            _settingsBurstSeen = false;
        }
        // 关闭句柄 → 驱动 EvtFileCleanup 断 L2CAP 通道（不触碰音频）。
        IntPtr h = TakeHandle();
        if (h != InvalidHandle)
        {
            try { CancelIoEx(h, IntPtr.Zero); } catch { }
            try { CloseHandle(h); } catch { }
        }
        if (changed) AapLog("disconnected: " + reason);
    }

    private void HandleFrame(byte[] raw)
    {
        AirPodsAapEvent ev;
        bool decoded = AirPodsAapProtocol.TryDecode(raw, out ev);
        if (!_frameLogCountMax && _frameLogCount < 400)
        {
            _frameLogCount++;
            AapLog("rx " + (decoded ? ("kind=" + ev.Kind + " opcode=0x" + ev.Opcode.ToString("X4")) : "undecoded") + " len=" + raw.Length + " hex=" + AirPodsAapProtocol.Hex(raw));
            if (_frameLogCount >= 400) _frameLogCountMax = true;
        }

        bool sendFeatures = false, sendSubscribe = false, sendReask = false;
        lock (_sync)
        {
            // 1) AAP 会话初始化状态机（与引擎 L2CAP 状态机一致）
            if (_initStage == 1 && raw.Length >= 4 && raw[0] == 0x01 && raw[1] == 0x00 && raw[2] == 0x04 && raw[3] == 0x00)
            {
                _initStage = 2;
                sendFeatures = true;
            }
            else if (_initStage == 2 && raw.Length >= 6 && raw[0] == 0x04 && raw[1] == 0x00 && raw[2] == 0x04 && raw[3] == 0x00
                && raw[4] == 0x2B && raw[5] == 0x00)
            {
                _initStage = 3;
                sendSubscribe = true;
            }
            else if (_initStage == 3 && raw.Length >= 6 && raw[0] == 0x04 && raw[1] == 0x00 && raw[2] == 0x04 && raw[3] == 0x00)
            {
                int op = raw[4] | (raw[5] << 8);
                if (op == 0x0009 || op == 0x001D)
                {
                    _settingsBurstSeen = true;
                }
                else if (op == 0x0006 && !_settingsBurstSeen && !_reasked && raw.Length >= 8 && (raw[6] == 0x00 || raw[7] == 0x00))
                {
                    // 两只耳机都在盒内订阅时，耳机可能延迟很久才推 0x1D+0x09 设置包；一旦有耳机入耳就重新订阅一次（只做一次）。
                    _reasked = true;
                    sendReask = true;
                }
            }

            // 2) H2 状态融合
            if (decoded)
            {
                bool dataFrame = false;
                if (ev.Kind == AirPodsAapEventKind.HandshakeAck)
                {
                    if (_initStage < 2) _initStage = 2;
                }
                else if (ev.Kind == AirPodsAapEventKind.FeaturesAck)
                {
                    if (_initStage < 3) _initStage = 3;
                }
                else if (ev.Kind != AirPodsAapEventKind.Unknown)
                {
                    dataFrame = true;
                }
                if (dataFrame || ev.Opcode == AirPodsAapProtocol.OpcodeNotifications)
                {
                    int kindId = (int)ev.Kind;
                    int seq = 1;
                    _evtSeq.TryGetValue(kindId, out seq);
                    _evtSeq[kindId] = seq + 1;
                    AirPodsH2Logic.ApplyEvent(_state, ev, ref _hasEarRaw, ref _lastEarPrimary, ref _lastEarSecondary);
                    if (ev.Opcode == AirPodsAapProtocol.OpcodeControlCommand || ev.Opcode == AirPodsAapProtocol.OpcodeMetadata)
                        _state.SettingsBurstSeen = true;
                }
            }
        }

        if (sendFeatures)
        {
            try
            {
                WriteRaw(AirPodsAapProtocol.BuildEnableFeatures());
                lock (_sync) { _packetsTx++; }
                AapLog("init: Handshake ACK -> send Features(0x4D)");
            }
            catch (Exception ex) { lock (_sync) { _lastError = "发送 Features(0x4D) 失败：" + ex.Message; } }
        }
        if (sendSubscribe)
        {
            try
            {
                WriteRaw(AirPodsAapProtocol.BuildSubscribeNotifications());
                WriteRaw(AirPodsAapProtocol.BuildClaimConnection());
                lock (_sync) { _packetsTx += 2; }
                AapLog("init: Features ACK(0x2B) -> send Subscribe(0x0F) + OwnsConnection(0x06)");
            }
            catch (Exception ex) { lock (_sync) { _lastError = "发送订阅/所有权声明失败：" + ex.Message; } }
        }
        if (sendReask)
        {
            try
            {
                WriteRaw(AirPodsAapProtocol.BuildSubscribeNotifications());
                WriteRaw(AirPodsAapProtocol.BuildClaimConnection());
                lock (_sync) { _packetsTx += 2; }
                AapLog("ear event before settings burst -> re-send Subscribe(0x0F) + OwnsConnection(0x06)");
            }
            catch { }
        }
        try { _frameEvent.Set(); } catch { }
    }

    public void Tick()
    {
    }

    private int EventSeq(AirPodsAapEventKind kind)
    {
        lock (_sync)
        {
            int v;
            return _evtSeq.TryGetValue((int)kind, out v) ? v : 0;
        }
    }

    private bool EnsureConnected(out string why)
    {
        why = "";
        if (!AirPodsDriver.HasInterfaceFor(_btAddr)) { why = "未检测到 Apple AAP 蓝牙配置文件驱动（ZwAap）的 AirPods 接口"; return false; }
        if (!IsOpen) { why = "AAP 驱动通道尚未打开"; return false; }
        if (SafeMode) { why = "当前处于安全 / 游戏模式：AAP 控制通道已关闭（蓝牙音频不受影响）"; return false; }
        if (!AapConnected) { why = "AAP 驱动通道未连接：请确认 AirPods 已与 Windows 蓝牙连接"; return false; }
        return true;
    }

    private void ApplyOptimistic(AirPodsAapEventKind kind, int value, bool boolValue, string text)
    {
        lock (_sync)
        {
            switch (kind)
            {
                case AirPodsAapEventKind.ListeningModeCycle: _state.CycleMask = value; break;
                case AirPodsAapEventKind.ClickSpeed: _state.ClickSpeed = value; break;
                case AirPodsAapEventKind.HoldDuration: _state.HoldDuration = value; break;
                case AirPodsAapEventKind.ToneVolume: _state.ToneVolume = value; break;
                case AirPodsAapEventKind.CaseSounds: _state.CaseSounds = boolValue ? 1 : 0; break;
                case AirPodsAapEventKind.AllowOffMode: _state.AllowOffMode = boolValue ? 1 : 0; break;
                case AirPodsAapEventKind.ConversationAwareness: _state.ConversationAwareness = boolValue ? 1 : 0; break;
                case AirPodsAapEventKind.PersonalizedVolume: _state.PersonalizedVolume = boolValue ? 1 : 0; break;
                case AirPodsAapEventKind.AdaptiveNoiseLevel: _state.AdaptiveNoiseLevel = value; break;
                case AirPodsAapEventKind.OneBudAnc: _state.OneBudAnc = boolValue ? 1 : 0; break;
                case AirPodsAapEventKind.SwipeVolume: _state.SwipeVolume = boolValue ? 1 : 0; break;
                case AirPodsAapEventKind.MicMode: _state.MicMode = value; break;
                case AirPodsAapEventKind.DeviceNameChanged:
                    if (!string.IsNullOrEmpty(text)) _state.DeviceName = text;
                    break;
            }
            _state.SettingsBurstSeen = true;
        }
    }

    private AirPodsControlResult SendConfigSilent(byte[] frame, AirPodsAapEventKind kind,
        int value, bool boolValue, string text, string successMsg)
    {
        AirPodsControlResult r = new AirPodsControlResult();
        r.Available = AirPodsDriver.HasInterfaceFor(_btAddr);
        string why;
        if (!EnsureConnected(out why))
        {
            r.Connected = false;
            r.Mode = State.ListeningMode;
            r.Message = why;
            return r;
        }
        r.Connected = true;
        if (frame == null) { r.Message = "无效的命令参数"; return r; }
        try { SendFrame(frame); }
        catch (Exception ex) { r.Message = "发送 AAP 配置失败：" + ex.Message; return r; }
        ApplyOptimistic(kind, value, boolValue, text);
        AapLog("send config kind=" + kind + " hex=" + AirPodsAapProtocol.Hex(frame) + " (H2 静默写入，镜像本地状态)");
        r.Mode = State.ListeningMode;
        r.Ok = true;
        r.Message = successMsg;
        return r;
    }

    private AirPodsControlResult SendControlAndConfirm(byte[] frame, AirPodsAapEventKind kind,
        int expectedValue, bool expectBool, int timeoutMs, string successMsg, string mismatchPrefix, string timeoutMsg)
    {
        AirPodsControlResult r = new AirPodsControlResult();
        r.Available = AirPodsDriver.HasInterfaceFor(_btAddr);
        string why;
        if (!EnsureConnected(out why))
        {
            r.Connected = false;
            r.Mode = State.ListeningMode;
            r.Message = why;
            return r;
        }
        r.Connected = true;
        if (frame == null) { r.Message = "无效的命令参数"; return r; }
        int before = EventSeq(kind);
        try { SendFrame(frame); }
        catch (Exception ex) { r.Message = "发送 AAP 命令失败：" + ex.Message; return r; }
        AapLog("send control kind=" + kind + " hex=" + AirPodsAapProtocol.Hex(frame));
        DateTime start = DateTime.UtcNow;
        bool got = false;
        bool match = false;
        int waitMs = Math.Max(300, timeoutMs);
        // 与 AirPodsAapBridge 相同：忽略切换过程中先到的旧模式回声，持续等待直到收到目标值或超时。
        while ((DateTime.UtcNow - start).TotalMilliseconds < waitMs)
        {
            if (EventSeq(kind) != before)
            {
                before = EventSeq(kind);
                got = true;
                if (State.MatchesControl(kind, expectedValue, expectBool)) { match = true; break; }
            }
            Thread.Sleep(12);
        }
        AirPodsH2State st = State;
        r.Mode = st.ListeningMode;
        if (!match)
        {
            if (!got)
            {
                AapLog("control timeout kind=" + kind + " aap=" + AapConnected + " burst=" + st.SettingsBurstSeen
                    + " leftEar=" + st.LeftEar + " rightEar=" + st.RightEar + " init=" + InitStage);
                r.Ok = false;
                r.Message = timeoutMsg;
                return r;
            }
            AapLog("control mismatch kind=" + kind + " expected=" + expectedValue + " actual=" + st.ListeningMode + " msg=" + mismatchPrefix);
            r.Ok = false;
            r.Message = mismatchPrefix + "（耳机回报与目标不一致）";
            return r;
        }
        AapLog("control ok kind=" + kind + " " + successMsg);
        r.Ok = true;
        r.Message = successMsg;
        return r;
    }

    /// <summary>打开驱动通道并读取当前 H2 状态（供 AirPodsForm 在后台线程调用）。</summary>
    public AirPodsControlResult ConnectAndRead(int timeoutMs)
    {
        AirPodsControlResult r = new AirPodsControlResult();
        if (!Open(1500))
        {
            r.Available = AirPodsDriver.HasInterfaceFor(_btAddr);
            r.Connected = false;
            r.Message = LastError;
            return r;
        }
        r.Available = true;
        if (!AapConnected)
        {
            r.Connected = false;
            r.Message = string.IsNullOrEmpty(LastError)
                ? "AAP 驱动通道已打开，但耳机未响应"
                : ("AAP 驱动通道已打开，但通道未就绪：" + LastError);
            return r;
        }
        r.Connected = true;
        _frameEvent.Reset();
        _frameEvent.WaitOne(Math.Max(500, timeoutMs));
        Tick();
        AirPodsH2State st = State;
        r.Mode = st.ListeningMode;
        r.Ok = true;
        if (st.SettingsBurstSeen)
            r.Message = "AAP 驱动直连已连接（蓝牙配置文件通道）；已读取设置与聆听模式";
        else if (st.ListeningMode != AirPodsAapProtocol.ModeUnknown)
            r.Message = "AAP 驱动直连已连接；已读取当前模式：" + AirPodsAapProtocol.ModeName(st.ListeningMode);
        else
            r.Message = "AAP 驱动直连已连接；正在等待耳机回报设置与聆听模式（可稍等或点击重新检测）";
        return r;
    }

    public AirPodsControlResult SetListeningMode(int mode, int timeoutMs)
    {
        AirPodsH2State st = State;
        bool worn = st.LeftEar == (int)AirPodsEarState.InEar || st.RightEar == (int)AirPodsEarState.InEar;
        bool earKnown = st.LeftEar != (int)AirPodsEarState.Unknown || st.RightEar != (int)AirPodsEarState.Unknown;
        if (earKnown && !worn)
        {
            AirPodsControlResult skip = new AirPodsControlResult();
            skip.Available = AirPodsDriver.HasInterfaceFor(_btAddr);
            skip.Connected = AapConnected;
            skip.Ok = false;
            skip.Mode = st.ListeningMode;
            skip.Message = "耳机当前未在耳：请先取出并佩戴耳机，再切换「" + AirPodsAapProtocol.ModeName(mode) + "」（未佩戴时耳机不会响应降噪 / 通透切换）";
            return skip;
        }
        if (mode == AirPodsAapProtocol.ModeOff && st.AllowOffMode != 1)
        {
            SendConfigSilent(AirPodsAapProtocol.BuildSetAllowOffMode(true), AirPodsAapEventKind.AllowOffMode,
                0, true, null, "已允许在聆听模式中关闭降噪");
            Thread.Sleep(45);
        }
        ClaimConnection();
        Thread.Sleep(35);
        return SendControlAndConfirm(AirPodsAapProtocol.BuildSetListeningMode(mode), AirPodsAapEventKind.ListeningMode,
            mode, false, timeoutMs,
            "已切换为「" + AirPodsAapProtocol.ModeName(mode) + "」，耳机已回报确认",
            "已发送切换命令，但耳机回报为「" + AirPodsAapProtocol.ModeName(State.ListeningMode) + "」",
            "切换命令已发送，但在超时时间内未收到耳机回报确认");
    }

    public AirPodsControlResult SetAdaptiveNoiseLevel(int level, int timeoutMs)
    {
        int v = level < 0 ? 0 : (level > 100 ? 100 : level);
        return SendConfigSilent(AirPodsAapProtocol.BuildSetAdaptiveNoiseLevel(v), AirPodsAapEventKind.AdaptiveNoiseLevel,
            v, false, null, "自适应噪声等级已设为 " + v + "%");
    }

    public AirPodsControlResult SetConversationAwareness(bool on, int timeoutMs)
    {
        return SendConfigSilent(AirPodsAapProtocol.BuildSetConversationAwareness(on), AirPodsAapEventKind.ConversationAwareness,
            0, on, null, "对话感知已" + (on ? "开启" : "关闭"));
    }

    public AirPodsControlResult SetPersonalizedVolume(bool on, int timeoutMs)
    {
        return SendConfigSilent(AirPodsAapProtocol.BuildSetPersonalizedVolume(on), AirPodsAapEventKind.PersonalizedVolume,
            0, on, null, "个性化音量已" + (on ? "开启" : "关闭"));
    }

    public AirPodsControlResult SetOneBudAnc(bool on, int timeoutMs)
    {
        return SendConfigSilent(AirPodsAapProtocol.BuildSetOneBudAnc(on), AirPodsAapEventKind.OneBudAnc,
            0, on, null, "单耳降噪已" + (on ? "开启" : "关闭"));
    }

    public AirPodsControlResult SetSwipeVolume(bool on, int timeoutMs)
    {
        return SendConfigSilent(AirPodsAapProtocol.BuildSetSwipeVolume(on), AirPodsAapEventKind.SwipeVolume,
            0, on, null, "滑动调音量已" + (on ? "开启" : "关闭"));
    }

    public AirPodsControlResult SetCaseSounds(bool on, int timeoutMs)
    {
        return SendConfigSilent(AirPodsAapProtocol.BuildSetCaseSounds(on), AirPodsAapEventKind.CaseSounds,
            0, on, null, "充电盒提示音已" + (on ? "开启" : "关闭"));
    }

    public AirPodsControlResult SetAllowOffMode(bool on, int timeoutMs)
    {
        return SendConfigSilent(AirPodsAapProtocol.BuildSetAllowOffMode(on), AirPodsAapEventKind.AllowOffMode,
            0, on, null, "允许在聆听模式中关闭降噪已" + (on ? "开启" : "关闭"));
    }

    public AirPodsControlResult SetMicMode(int mode, int timeoutMs)
    {
        if (mode < AirPodsAapProtocol.MicAuto || mode > AirPodsAapProtocol.MicAlwaysLeft)
            return new AirPodsControlResult { Available = AirPodsDriver.HasInterfaceFor(_btAddr), Message = "无效的麦克风侧参数" };
        return SendConfigSilent(AirPodsAapProtocol.BuildSetMicMode(mode), AirPodsAapEventKind.MicMode,
            mode, false, null, "麦克风已设为「" + AirPodsAapProtocol.MicName(mode) + "」");
    }

    public AirPodsControlResult SetClickSpeed(int speed, int timeoutMs)
    {
        if (speed < AirPodsAapProtocol.ClickDefault || speed > AirPodsAapProtocol.ClickSlowest)
            return new AirPodsControlResult { Available = AirPodsDriver.HasInterfaceFor(_btAddr), Message = "无效的连按速度参数" };
        return SendConfigSilent(AirPodsAapProtocol.BuildSetClickSpeed(speed), AirPodsAapEventKind.ClickSpeed,
            speed, false, null, "连按速度已设为「" + AirPodsAapProtocol.ClickSpeedName(speed) + "」");
    }

    public AirPodsControlResult SetHoldDuration(int duration, int timeoutMs)
    {
        if (duration < AirPodsAapProtocol.HoldDefault || duration > AirPodsAapProtocol.HoldShortest)
            return new AirPodsControlResult { Available = AirPodsDriver.HasInterfaceFor(_btAddr), Message = "无效的按住时长参数" };
        return SendConfigSilent(AirPodsAapProtocol.BuildSetHoldDuration(duration), AirPodsAapEventKind.HoldDuration,
            duration, false, null, "按住时长已设为「" + AirPodsAapProtocol.HoldDurationName(duration) + "」");
    }

    public AirPodsControlResult SetListeningModeCycle(int mask, int timeoutMs)
    {
        int clean = mask & AirPodsAapProtocol.CycleAllMask;
        if (AirPodsAapProtocol.PopCount4(clean) < 2)
        {
            AirPodsControlResult bad = new AirPodsControlResult();
            bad.Available = AirPodsDriver.HasInterfaceFor(_btAddr);
            bad.Connected = AapConnected;
            bad.Message = "长按切换至少需要保留 2 种聆听模式（H2 协议要求）";
            return bad;
        }
        return SendConfigSilent(AirPodsAapProtocol.BuildSetListeningModeCycle(clean), AirPodsAapEventKind.ListeningModeCycle,
            clean, false, null, "长按切换的模式已设为「" + AirPodsAapProtocol.CycleMaskText(clean) + "」");
    }

    public AirPodsControlResult SetToneVolume(int percent, int timeoutMs)
    {
        int v = percent < 15 ? 15 : (percent > 100 ? 100 : percent);
        return SendConfigSilent(AirPodsAapProtocol.BuildSetToneVolume(v), AirPodsAapEventKind.ToneVolume,
            v, false, null, "提示音音量已设为 " + v + "%");
    }

    public AirPodsControlResult Rename(string name, int timeoutMs)
    {
        string trimmed = (name ?? "").Trim();
        if (Encoding.UTF8.GetByteCount(trimmed) > 60)
        {
            AirPodsControlResult bad = new AirPodsControlResult();
            bad.Available = AirPodsDriver.HasInterfaceFor(_btAddr);
            bad.Message = "名称过长：UTF-8 编码后最多 60 字节（约 20 个汉字）";
            return bad;
        }
        byte[] frame = AirPodsAapProtocol.BuildRenameDevice(trimmed);
        if (frame == null)
        {
            AirPodsControlResult bad = new AirPodsControlResult();
            bad.Available = AirPodsDriver.HasInterfaceFor(_btAddr);
            bad.Message = "名称无效（不能为空或包含控制字符）";
            return bad;
        }
        return SendConfigSilent(frame, AirPodsAapEventKind.DeviceNameChanged,
            0, false, trimmed, "设备名称已改为「" + trimmed + "」");
    }

    /// <summary>安全 / 游戏模式：仅关闭本进程的 AAP 驱动通道（L2CAP），蓝牙音频与其它蓝牙设备完全不受影响；退出后重新打开通道。</summary>
    public AirPodsControlResult SetSafeMode(bool enabled, int timeoutMs)
    {
        AirPodsControlResult r = new AirPodsControlResult();
        r.Available = AirPodsDriver.HasInterfaceFor(_btAddr);
        if (enabled)
        {
            bool already;
            lock (_sync) { already = _safeMode; }
            if (already) { r.Ok = true; r.Message = "已处于安全 / 游戏模式"; return r; }
            IntPtr h = TakeHandle();
            _running = false;
            if (h != InvalidHandle)
            {
                try { CancelIoEx(h, IntPtr.Zero); } catch { }
                try { CloseHandle(h); } catch { }
            }
            Thread t = _reader;
            if (t != null && t.IsAlive && t != Thread.CurrentThread)
            {
                try { t.Join(1200); } catch { }
            }
            lock (_sync)
            {
                _safeMode = true;
                _aapConnected = false;
                _serviceOnline = true; // 驱动接口仍在，只是本句柄已断开
                _aclPresent = false;
                _initStage = 0;
                _state.ResetForDisconnect();
            }
            r.Connected = false;
            r.Ok = true;
            r.Message = "已进入安全 / 游戏模式：AAP 控制通道已关闭，蓝牙音频保持原样（仅保留 BLE 电量）";
            AapLog("safe mode ON: channel closed");
            return r;
        }

        // 退出安全模式：重新打开驱动通道
        lock (_sync) { _safeMode = false; }
        bool ok = Open(1500);
        r.Connected = AapConnected;
        r.Mode = State.ListeningMode;
        r.Ok = ok && AapConnected;
        r.Message = r.Ok
            ? "已退出安全 / 游戏模式：AAP 驱动控制通道已恢复"
            : ("退出安全模式失败：" + (string.IsNullOrEmpty(LastError) ? "无法重新打开 AAP 驱动通道" : LastError));
        return r;
    }

    /// <summary>原子地取走当前句柄并把 _h 置为无效。</summary>
    private IntPtr TakeHandle()
    {
        lock (_sync)
        {
            IntPtr h = _h;
            _h = InvalidHandle;
            return h;
        }
    }

    public void Dispose()
    {
        _running = false;
        IntPtr h = TakeHandle();
        if (h != InvalidHandle)
        {
            try { CancelIoEx(h, IntPtr.Zero); } catch { }
            try { CloseHandle(h); } catch { }
        }
        Thread t = _reader;
        if (t != null && t.IsAlive && t != Thread.CurrentThread)
        {
            try { t.Join(1500); } catch { }
        }
        lock (_sync)
        {
            _aapConnected = false;
            _serviceOnline = false;
            _aclPresent = false;
        }
    }
}
}
