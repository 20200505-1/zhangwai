using System;
using System.Diagnostics;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PeripheralBattery
{
    /// <summary>
    /// v18.31 开机自启（恢复为普通权限）：
    ///   - 只使用 HKCU Run 启动 掌外.exe --autostart，不申请管理员权限、不在登录时预载 AirPods 引擎；
    ///   - 不再自动接管蓝牙适配器，只有用户在 AirPods 设置页明确确认后才会短暂启用直连控制；
    ///   - 升级自 v18.30 时，如果发现旧的最高权限登录计划任务，会在已提权的情况下自动清理并恢复普通自启。
    /// </summary>
    public static class StartupManager
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "PeripheralBatteryAssistant";
        public const string LegacyTaskName = "ZhangwaiHub-AutoStart";
        private const int TaskQueryTimeoutMs = 2500;

        /// <summary>写入 / 移除普通权限 HKCU Run 自启项；同时清理旧版最高权限登录任务（仅在已提权时可清理）。</summary>
        public static void Apply(bool enabled)
        {
            try { CleanupLegacyTask(); } catch { }
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key == null) return;
                    if (enabled)
                    {
                        key.SetValue(ValueName, "\"" + Application.ExecutablePath + "\" --autostart");
                    }
                    else
                    {
                        key.DeleteValue(ValueName, false);
                    }
                }
            }
            catch { }
        }

        public static bool RunValueExists()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (key == null) return false;
                    object v = key.GetValue(ValueName);
                    return v != null && !string.IsNullOrEmpty(v.ToString());
                }
            }
            catch { return false; }
        }

        /// <summary>界面开关：仅切换普通权限自启，不再请求管理员授权。</summary>
        public static bool ToggleInteractive(bool enable, out string message)
        {
            Apply(enable);
            message = enable ? "已开启开机自启（普通权限，不接管蓝牙）" : "已关闭开机自启";
            return true;
        }

        /// <summary>检测旧版最高权限登录计划任务是否仍存在。</summary>
        public static bool TaskInstalled()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", "/Query /TN \"" + LegacyTaskName + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    if (!p.WaitForExit(TaskQueryTimeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        return false;
                    }
                    return p.ExitCode == 0;
                }
            }
            catch { return false; }
        }

        /// <summary>清理 v18.30 遗留的最高权限登录计划任务；非管理员时静默跳过。</summary>
        public static bool CleanupLegacyTask()
        {
            if (!TaskInstalled()) return true;
            if (!AirPodsEngineManager.IsProcessElevated()) return false;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", "/Delete /TN \"" + LegacyTaskName + "\" /F");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    p.WaitForExit(8000);
                }
            }
            catch { }
            return !TaskInstalled();
        }
    }
}