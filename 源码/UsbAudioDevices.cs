using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PeripheralBattery
{
    /// <summary>一个当前处于活动状态的 USB 音频设备（USB 有线耳机/音响或 2.4G 接收器）。</summary>
    public sealed class UsbAudioDeviceInfo
    {
        public string Key = "";
        public string Name = "";
        public string VidPid = "";
        public string InstanceId = "";
        public bool HasCapture;
    }

    /// <summary>
    /// 通用 USB / 2.4G 耳机与 USB 音响发现：读取 Windows 音频端点注册表，
    /// 只统计「当前活动（DeviceState=1）」且底层路径为 USB\VID_xxxx&PID_xxxx 的播放端点；
    /// 同一硬件实例同时提供麦克风采集端点时归类为耳机（耳麦），否则归类为音响。
    /// 只读取连接状态与设备资料，不猜测、不伪造电量。
    /// </summary>
    public static class UsbAudioDeviceFinder
    {
        private const string RenderRoot = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";
        private const string CaptureRoot = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture";
        private const string DevicePathValue = "{b3f8fa53-0004-438e-9003-51a46e139bfc},2";
        private const string FriendlyValue = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";
        private const string LegacyFriendlyValue = "{a45c254e-df1c-4efd-8020-67d146a850e0},14";
        private const string DescriptionValue = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";

        private static readonly Regex UsbIdRx = new Regex(
            @"USB\\VID_([0-9A-Fa-f]{4})&PID_([0-9A-Fa-f]{4})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static List<UsbAudioDeviceInfo> EnumeratePresent()
        {
            List<UsbAudioDeviceInfo> result = new List<UsbAudioDeviceInfo>();
            try
            {
                HashSet<string> captureInstances = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                CollectActiveUsbInstances(CaptureRoot, captureInstances);
                Dictionary<string, UsbAudioDeviceInfo> byInstance = new Dictionary<string, UsbAudioDeviceInfo>(StringComparer.OrdinalIgnoreCase);

                using (RegistryKey root = Registry.LocalMachine.OpenSubKey(RenderRoot))
                {
                    if (root == null) return result;
                    string[] subs = root.GetSubKeyNames();
                    for (int i = 0; i < subs.Length; i++)
                    {
                        string subName = subs[i];
                        if (string.IsNullOrEmpty(subName) || subName[0] != '{') continue;
                        using (RegistryKey ep = root.OpenSubKey(subName))
                        {
                            if (ep == null) continue;
                            object stateObj = ep.GetValue("DeviceState");
                            if (stateObj != null)
                            {
                                int state;
                                try { state = Convert.ToInt32(stateObj); } catch { state = 0; }
                                if (state != 1) continue; // 只认当前活动的音频端点，忽略已拔出/禁用留下的旧端点
                            }
                            using (RegistryKey props = ep.OpenSubKey("Properties"))
                            {
                                if (props == null) continue;
                                string rawPath = props.GetValue(DevicePathValue) as string;
                                string instance = NormalizeUsbInstance(rawPath);
                                if (instance.Length == 0) continue;
                                if (byInstance.ContainsKey(instance)) continue;

                                Match m = UsbIdRx.Match(instance);
                                if (!m.Success) continue;
                                string vid = m.Groups[1].Value.ToUpperInvariant();
                                string pid = m.Groups[2].Value.ToUpperInvariant();

                                string name = (props.GetValue(FriendlyValue) as string) ?? "";
                                if (name.Trim().Length == 0) name = (props.GetValue(LegacyFriendlyValue) as string) ?? "";
                                name = name.Trim();
                                if (name.Length == 0)
                                {
                                    string desc = ((props.GetValue(DescriptionValue) as string) ?? "").Trim();
                                    name = desc.Length > 0 ? desc + " (USB 音频)" : "USB 音频设备";
                                }

                                UsbAudioDeviceInfo info = new UsbAudioDeviceInfo();
                                info.InstanceId = instance;
                                info.VidPid = vid + ":" + pid;
                                info.Key = "usbaudio:" + vid.ToLowerInvariant() + ":" + pid.ToLowerInvariant() + ":" + StableHash(instance.ToLowerInvariant());
                                info.Name = name;
                                info.HasCapture = captureInstances.Contains(instance);
                                byInstance[instance] = info;
                            }
                        }
                    }
                }
                foreach (KeyValuePair<string, UsbAudioDeviceInfo> kv in byInstance)
                    result.Add(kv.Value);
            }
            catch { }
            // 保持稳定顺序，避免界面卡片次序抖动
            result.Sort(delegate(UsbAudioDeviceInfo a, UsbAudioDeviceInfo b)
            {
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        private static void CollectActiveUsbInstances(string rootPath, HashSet<string> target)
        {
            try
            {
                using (RegistryKey root = Registry.LocalMachine.OpenSubKey(rootPath))
                {
                    if (root == null) return;
                    string[] subs = root.GetSubKeyNames();
                    for (int i = 0; i < subs.Length; i++)
                    {
                        string subName = subs[i];
                        if (string.IsNullOrEmpty(subName) || subName[0] != '{') continue;
                        using (RegistryKey ep = root.OpenSubKey(subName))
                        {
                            if (ep == null) continue;
                            object stateObj = ep.GetValue("DeviceState");
                            if (stateObj != null)
                            {
                                int state;
                                try { state = Convert.ToInt32(stateObj); } catch { state = 0; }
                                if (state != 1) continue;
                            }
                            using (RegistryKey props = ep.OpenSubKey("Properties"))
                            {
                                if (props == null) continue;
                                string instance = NormalizeUsbInstance(props.GetValue(DevicePathValue) as string);
                                if (instance.Length > 0 && UsbIdRx.IsMatch(instance)) target.Add(instance);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        /// <summary>从端点设备路径（如 "{1}.USB\VID_10D6&PID_4801&MI_01\7&...&0001"）取出 USB 实例 ID。</summary>
        internal static string NormalizeUsbInstance(string rawPath)
        {
            if (string.IsNullOrEmpty(rawPath)) return "";
            int usb = rawPath.IndexOf("USB\\", StringComparison.OrdinalIgnoreCase);
            if (usb < 0) return "";
            return rawPath.Substring(usb).Trim();
        }

        private static string StableHash(string s)
        {
            uint h = 2166136261u;
            for (int i = 0; i < s.Length; i++)
            {
                h ^= s[i];
                h *= 16777619u;
            }
            return h.ToString("x8");
        }
    }
}