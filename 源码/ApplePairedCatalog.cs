using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PeripheralBattery
{
    /// <summary>
    /// 一副已配对 Apple 音频设备在 Windows 蓝牙注册表里的硬件身份。
    /// Windows 允许用户给耳机改名（例如「relink脑机３型 - Find My」），名称里完全看不出是 AirPods；
    /// 因此 Apple 识别不能只看名称，还要按经典蓝牙地址读取 BTHENUM 下的 Apple 厂商 PID。
    /// </summary>
    public sealed class ApplePairedInfo
    {
        public int Pid;
        public bool HasAapService;
        public string ModelName
        {
            get { return AppleBleProtocol.CanonicalNameForPid(Pid); }
        }
        public bool IsKnown { get { return Pid > 0 && ModelName.Length > 0; } }
    }

    /// <summary>按经典蓝牙地址查询已配对 Apple 音频设备的硬件 PID（来自 HKLM\SYSTEM\CurrentControlSet\Enum\BTHENUM）。</summary>
    public static class ApplePairedCatalog
    {
        private static readonly object Gate = new object();
        private static Dictionary<string, ApplePairedInfo> _map = new Dictionary<string, ApplePairedInfo>();
        private static DateTime _lastScanUtc = DateTime.MinValue;
        private const int CacheSeconds = 20;

        public static void Invalidate()
        {
            lock (Gate) { _lastScanUtc = DateTime.MinValue; }
        }

        public static ApplePairedInfo Lookup(string addressHex)
        {
            string addr = WindowsBluetoothBattery.NormalizeAddress(addressHex);
            if (addr == null || addr.Length != 12) return null;
            lock (Gate)
            {
                if (_lastScanUtc == DateTime.MinValue || (DateTime.UtcNow - _lastScanUtc).TotalSeconds > CacheSeconds)
                    RefreshLocked();
                ApplePairedInfo info;
                return _map.TryGetValue(addr, out info) ? info : null;
            }
        }

        /// <summary>把一个已配对设备名解析成 Apple 规范显示名；若不是 Apple 硬件或无法判定，返回原名称且 pid=0。</summary>
        public static string ResolveCardName(string addressHex, string normalizedName, out int pid)
        {
            pid = 0;
            ApplePairedInfo info = Lookup(addressHex);
            if (info != null && info.IsKnown)
            {
                pid = info.Pid;
                return info.ModelName;
            }
            return normalizedName;
        }

        public static int LookupPid(string addressHex)
        {
            ApplePairedInfo info = Lookup(addressHex);
            return info != null && info.IsKnown ? info.Pid : 0;
        }

        private static void RefreshLocked()
        {
            Dictionary<string, ApplePairedInfo> found = new Dictionary<string, ApplePairedInfo>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\BTHENUM"))
                {
                    if (root != null)
                    {
                        string[] svcNames = root.GetSubKeyNames();
                        for (int i = 0; i < svcNames.Length; i++)
                        {
                            string svc = svcNames[i];
                            // 例：{0000110b-0000-1000-8000-00805f9b34fb}_VID&0001004c_PID&2014
                            // 或 AAP 服务：{74EC2172-0BAD-4D01-8F77-997B2BE0722A}_VID&0001004c_PID&2014
                            Match pm = Regex.Match(svc, @"VID&0001004[cC]_PID&([0-9A-Fa-f]{4})(?:&|$)", RegexOptions.IgnoreCase);
                            if (!pm.Success) continue;
                            int pid;
                            if (!int.TryParse(pm.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out pid) || pid == 0) continue;
                            bool aap = svc.StartsWith("{74EC2172-0BAD-4D01-8F77-997B2BE0722A}", StringComparison.OrdinalIgnoreCase);
                            try
                            {
                                using (RegistryKey sk = root.OpenSubKey(svc))
                                {
                                    if (sk == null) continue;
                                    string[] insts = sk.GetSubKeyNames();
                                    for (int j = 0; j < insts.Length; j++)
                                    {
                                        // 例：4&1b6ab71b&0&30821694F7A8_C00000000 或 Dev_30821694F7A8
                                        Match am = Regex.Match(insts[j], @"(?<![0-9A-Fa-f])([0-9A-Fa-f]{12})(?![0-9A-Fa-f])");
                                        if (!am.Success) continue;
                                        string addr = am.Groups[1].Value.ToUpperInvariant();
                                        if (addr == "000000000000") continue;
                                        ApplePairedInfo info;
                                        if (!found.TryGetValue(addr, out info))
                                        {
                                            info = new ApplePairedInfo();
                                            found[addr] = info;
                                        }
                                        // 同一地址只保留一个 Apple PID；已有值时优先保留能在能力表里识别的型号。
                                        if (info.Pid == 0)
                                            info.Pid = pid;
                                        else if (info.Pid != pid)
                                        {
                                            bool oldKnown = AppleBleProtocol.CanonicalNameForPid(info.Pid).Length > 0;
                                            bool newKnown = AppleBleProtocol.CanonicalNameForPid(pid).Length > 0;
                                            if (!oldKnown && newKnown) info.Pid = pid;
                                        }
                                        if (aap) info.HasAapService = true;
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }
            _map = found;
            _lastScanUtc = DateTime.UtcNow;
        }
    }
}