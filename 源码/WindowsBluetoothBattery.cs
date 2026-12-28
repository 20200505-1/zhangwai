using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PeripheralBattery
{
    public sealed class WinBtBatteryDevice
    {
        public string AddressHex = "";
        public string Name = "";
        public int Percent = -1;
        public bool IsBle;
    }

    /// <summary>
    /// 读取 Windows 系统（设置 → 蓝牙和其他设备 / 设备连接中心）中显示的电量。
    /// Windows 10 1809+ 会把蓝牙设备通过 GATT Battery Service（0x180F/0x2A19）或 HFP 上报的电量
    /// 写入 PnP 设备属性 DEVPKEY_Bluetooth_Battery = {104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2。
    /// 该属性可能挂在 BTHENUM\DEV_ 节点、BTHLE\DEV_ 节点、蓝牙服务节点（如 Hands-Free AG）、
    /// 或蓝牙 HID 子节点上，因此这里枚举全部在线设备节点：先读电量属性，再沿父设备链确认属于蓝牙设备并提取蓝牙地址。
    /// 只读取 Windows 已缓存并显示给用户的系统电量，不打开设备、不干扰蓝牙连接。
    /// </summary>
    public static class WindowsBluetoothBattery
    {
        private const int DIGCF_PRESENT = 0x02;
        private const int DIGCF_ALLCLASSES = 0x04;
        private const int CR_SUCCESS = 0;
        private const int CR_BUFFER_SMALL = 0x1A;

        private static readonly Guid BatteryPropertyFmtid = new Guid("104ea319-6ee2-4701-bd47-8ddbf425bbe5");
        private const uint BatteryPropertyPid = 2;
        private static readonly Guid DeviceFriendlyNameFmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0");
        private const uint DeviceFriendlyNamePid = 14;
        private static readonly Guid DevpkeyNameFmtid = new Guid("b725f130-47ef-101a-a5f1-02608c9eebac");
        private const uint DevpkeyNamePid = 10;

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVINFO_DATA
        {
            public int cbSize;
            public Guid ClassGuid;
            public uint DevInst;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DEVPROPKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        private static extern IntPtr SetupDiGetClassDevsW(IntPtr ClassGuid, IntPtr Enumerator, IntPtr hwndParent, int Flags);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr DeviceInfoSet, uint MemberIndex, ref SP_DEVINFO_DATA DeviceInfoData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        private static extern bool SetupDiGetDeviceInstanceIdW(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData,
            StringBuilder DeviceInstanceId, int DeviceInstanceIdSize, out int RequiredSize);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        private static extern bool SetupDiGetDevicePropertyW(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData,
            ref DEVPROPKEY PropertyKey, out uint PropertyType, IntPtr PropertyBuffer, int PropertyBufferSize,
            out int RequiredSize, uint Flags);

        [DllImport("setupapi.dll", SetLastError = true, ExactSpelling = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int CM_Get_Parent(out uint pdnDevInst, uint dnDevInst, uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int CM_Get_Device_IDW(uint dnDevInst, StringBuilder Buffer, int BufferLen, uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int CM_Get_DevNode_PropertyW(uint dnDevInst, ref DEVPROPKEY PropertyKey, out uint PropertyType,
            IntPtr PropertyBuffer, ref uint PropertyBufferSize, uint ulFlags);

        public static string NormalizeAddress(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == ':') continue;
                if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')) sb.Append(char.ToUpperInvariant(c));
            }
            string v = sb.ToString();
            return v.Length == 12 ? v : "";
        }

        /// <summary>从实例 ID 中提取蓝牙地址：优先 DEV_XXXXXXXXXXXX，其次最后一段路径里的 12 位十六进制地址。</summary>
        public static string AddressFromInstanceId(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            Match m = Regex.Match(id, @"DEV_([0-9A-Fa-f]{12})", RegexOptions.IgnoreCase);
            if (m.Success) return NormalizeAddress(m.Groups[1].Value);
            int slash = id.LastIndexOf('\\');
            string tail = slash >= 0 ? id.Substring(slash + 1) : id;
            foreach (Match t in Regex.Matches(tail, @"(?<![0-9A-Fa-f])([0-9A-Fa-f]{12})(?![0-9A-Fa-f])"))
            {
                string addr = NormalizeAddress(t.Groups[1].Value);
                if (addr.Length == 12 && addr != "00805F9B34FB") return addr;
            }
            return "";
        }

        private static bool LooksBluetoothId(string id)
        {
            return !string.IsNullOrEmpty(id) && id.IndexOf("BTH", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsGenericName(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            string n = name.Trim();
            return n == "蓝牙设备" || n == "Bluetooth Device" || n == "蓝牙外围设备"
                || n.IndexOf("HID-compliant", StringComparison.OrdinalIgnoreCase) == 0
                || n.IndexOf("HID  compliant", StringComparison.OrdinalIgnoreCase) == 0
                || n == "HID Keyboard Device" || n == "HID-compliant consumer control device"
                || n == "蓝牙低功耗设备" || n == "Bluetooth Low Energy Device"
                || n == "Microsoft Bluetooth Enumerator" || n == "Microsoft Bluetooth LE Enumerator"
                || n == "AAP Server" || n.IndexOf("Avrcp", StringComparison.OrdinalIgnoreCase) >= 0
                || n == "Bluetooth Device (RFCOMM Protocol TDI)"
                || n == "Bluetooth Device (Personal Area Network)";
        }

        private static string CleanName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string n = name.Trim();
            int idx = n.IndexOf(" Hands-Free AG", StringComparison.OrdinalIgnoreCase);
            if (idx > 0) n = n.Substring(0, idx).Trim();
            idx = n.IndexOf(" Hands-Free", StringComparison.OrdinalIgnoreCase);
            if (idx > 0) n = n.Substring(0, idx).Trim();
            idx = n.IndexOf(" Avrcp", StringComparison.OrdinalIgnoreCase);
            if (idx > 0) n = n.Substring(0, idx).Trim();
            return n;
        }

        private static bool GetProperty(IntPtr set, ref SP_DEVINFO_DATA data, Guid fmtid, uint pid,
            out uint propType, byte[] buffer, out int size)
        {
            propType = 0;
            size = 0;
            DEVPROPKEY key = new DEVPROPKEY();
            key.fmtid = fmtid;
            key.pid = pid;
            IntPtr buf = Marshal.AllocHGlobal(buffer.Length);
            try
            {
                int req;
                bool ok = SetupDiGetDevicePropertyW(set, ref data, ref key, out propType, buf, buffer.Length, out req, 0);
                if (!ok && req > 0 && req <= buffer.Length)
                    ok = SetupDiGetDevicePropertyW(set, ref data, ref key, out propType, buf, buffer.Length, out req, 0);
                if (!ok) return false;
                size = Math.Min(req, buffer.Length);
                if (size > 0) Marshal.Copy(buf, buffer, 0, size);
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        private static string ReadStringProperty(IntPtr set, ref SP_DEVINFO_DATA data, Guid fmtid, uint pid)
        {
            byte[] buf = new byte[512];
            uint type;
            int size;
            if (!GetProperty(set, ref data, fmtid, pid, out type, buf, out size)) return "";
            if (size <= 0) return "";
            if (type == 18) // DEVPROP_TYPE_STRING
            {
                int chars = size / 2;
                return Encoding.Unicode.GetString(buf, 0, Math.Min(size, chars * 2)).TrimEnd('\0').Trim();
            }
            return "";
        }

        private static int ParsePropValue(uint type, byte[] buf, int size)
        {
            if (size <= 0) return -1;
            // DEVPROP_TYPE_BYTE=3, UINT16=4, UINT32=7, INT32=8, STRING=18
            if (type == 3) return buf[0];
            if (type == 4) return BitConverter.ToUInt16(buf, 0);
            if (type == 7) return (int)BitConverter.ToUInt32(buf, 0);
            if (type == 8) return BitConverter.ToInt32(buf, 0);
            if (type == 18)
            {
                string s = Encoding.Unicode.GetString(buf, 0, Math.Min(size, buf.Length) & ~1).TrimEnd('\0').Trim();
                int p;
                if (int.TryParse(s, out p)) return p;
                return -1;
            }
            if (size == 1) return buf[0];
            if (size == 2) return BitConverter.ToUInt16(buf, 0);
            if (size >= 4)
            {
                uint v = BitConverter.ToUInt32(buf, 0);
                if (v <= 100) return (int)v;
                v = buf[0];
                if (v <= 100) return (int)v;
            }
            return -1;
        }

        private static int ReadBatteryProperty(IntPtr set, ref SP_DEVINFO_DATA data)
        {
            byte[] buf = new byte[64];
            uint type;
            int size;
            if (!GetProperty(set, ref data, BatteryPropertyFmtid, BatteryPropertyPid, out type, buf, out size)) return -1;
            return ParsePropValue(type, buf, size);
        }

        private static string GetDevNodeIdCfg(uint devInst)
        {
            try
            {
                StringBuilder sb = new StringBuilder(512);
                if (CM_Get_Device_IDW(devInst, sb, sb.Capacity, 0) == CR_SUCCESS) return sb.ToString();
            }
            catch { }
            return "";
        }

        private static string GetDevNodeFriendlyNameCfg(uint devInst)
        {
            try
            {
                DEVPROPKEY key = new DEVPROPKEY();
                key.fmtid = DeviceFriendlyNameFmtid;
                key.pid = DeviceFriendlyNamePid;
                IntPtr buf = Marshal.AllocHGlobal(1024);
                try
                {
                    uint type = 0;
                    uint size = 1024;
                    int cr = CM_Get_DevNode_PropertyW(devInst, ref key, out type, buf, ref size, 0);
                    if (cr == CR_SUCCESS && size > 2 && type == 18)
                    {
                        string s = Marshal.PtrToStringUni(buf, (int)(size / 2)).TrimEnd('\0').Trim();
                        if (s.Length > 0) return s;
                    }
                    if (cr == CR_BUFFER_SMALL)
                    {
                        key.fmtid = DevpkeyNameFmtid;
                        key.pid = DevpkeyNamePid;
                        cr = CM_Get_DevNode_PropertyW(devInst, ref key, out type, buf, ref size, 0);
                        if (cr == CR_SUCCESS && size > 2 && type == 18)
                            return Marshal.PtrToStringUni(buf, (int)(size / 2)).TrimEnd('\0').Trim();
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
            catch { }
            return "";
        }

        private struct Discovered
        {
            public string Address;
            public string Name;
            public int Percent;
            public string InstanceId;
            public bool IsBle;
        }

        private static string _lastError = "";

        // 只扫描蓝牙设备所属的枚举器，避免每 3.5 秒遍历整机 200+ 个 PnP 节点（性能热点）。
        // 电池属性节点通常位于 BTHENUM（蓝牙服务）/ BTHLE（低功耗）/ BTHHFENUM（免提）之下，
        // 这里把常见蓝牙枚举器全部覆盖，并对实例 ID 去重。
        private static readonly string[] BluetoothEnumerators = new string[]
        {
            "BTHENUM", "BTHLE", "BTHHFENUM", "BTHPAN", "BTHMODEM", "BTH"
        };

        private static List<Discovered> EnumerateDevices(bool onlyWithBattery)
        {
            List<Discovered> list = new List<Discovered>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int en = 0; en < BluetoothEnumerators.Length; en++)
            {
                IntPtr enumPtr = IntPtr.Zero;
                IntPtr set = new IntPtr(-1);
                try
                {
                    enumPtr = Marshal.StringToHGlobalUni(BluetoothEnumerators[en]);
                    set = SetupDiGetClassDevsW(IntPtr.Zero, enumPtr, IntPtr.Zero, DIGCF_ALLCLASSES | DIGCF_PRESENT);
                    if (set == new IntPtr(-1) || set == IntPtr.Zero) continue;
                    for (uint idx = 0; ; idx++)
                    {
                        SP_DEVINFO_DATA data = new SP_DEVINFO_DATA();
                        data.cbSize = Marshal.SizeOf(typeof(SP_DEVINFO_DATA));
                        if (!SetupDiEnumDeviceInfo(set, idx, ref data)) break;

                        StringBuilder sb = new StringBuilder(512);
                        int req;
                        if (!SetupDiGetDeviceInstanceIdW(set, ref data, sb, sb.Capacity, out req)) continue;
                        string selfId = sb.ToString();
                        if (!seen.Add(selfId)) continue;

                        int pct = ReadBatteryProperty(set, ref data);
                        bool hasBattery = pct >= 0 && pct <= 100;
                        if (onlyWithBattery && !hasBattery) continue;

                        // 沿父设备链判断是否属于蓝牙设备，同时收集地址和最合适的名字
                        bool isBluetooth = false;
                        bool isBle = false;
                        string addr = "";
                        string selfName = CleanName(ReadStringProperty(set, ref data, DeviceFriendlyNameFmtid, DeviceFriendlyNamePid));
                        if (string.IsNullOrEmpty(selfName)) selfName = CleanName(ReadStringProperty(set, ref data, DevpkeyNameFmtid, DevpkeyNamePid));
                        string bestName = IsGenericName(selfName) ? "" : selfName;

                        uint cur = data.DevInst;
                        string curId = selfId;
                        for (int depth = 0; depth < 8 && cur != 0; depth++)
                        {
                            bool curIsBth = LooksBluetoothId(curId);
                            if (curIsBth)
                            {
                                isBluetooth = true;
                                if (curId.StartsWith("BTHLE", StringComparison.OrdinalIgnoreCase)) isBle = true;
                                if (addr.Length != 12) addr = AddressFromInstanceId(curId);
                                if (bestName.Length == 0 && depth > 0)
                                {
                                    string n = CleanName(GetDevNodeFriendlyNameCfg(cur));
                                    if (!IsGenericName(n)) bestName = n;
                                }
                            }
                            uint parent;
                            if (CM_Get_Parent(out parent, cur, 0) != CR_SUCCESS || parent == 0 || parent == cur) break;
                            cur = parent;
                            curId = GetDevNodeIdCfg(cur);
                            if (string.IsNullOrEmpty(curId)) break;
                        }
                        if (!isBluetooth) continue;
                        if (onlyWithBattery && !hasBattery) continue;
                        if (bestName.Length == 0) bestName = selfName;

                        Discovered d = new Discovered();
                        d.Address = addr;
                        d.Name = bestName;
                        d.Percent = hasBattery ? pct : -1;
                        d.InstanceId = selfId;
                        d.IsBle = isBle;
                        list.Add(d);
                    }
                }
                catch (Exception ex) { _lastError = ex.GetType().Name + ": " + ex.Message; }
                finally
                {
                    if (set != new IntPtr(-1) && set != IntPtr.Zero) SetupDiDestroyDeviceInfoList(set);
                    if (enumPtr != IntPtr.Zero) Marshal.FreeHGlobal(enumPtr);
                }
            }
            return list;
        }

        /// <summary>查询 Windows 当前上报了电量的蓝牙设备；同名/同地址的多个设备节点会合并。</summary>
        public static List<WinBtBatteryDevice> Query()
        {
            List<WinBtBatteryDevice> result = new List<WinBtBatteryDevice>();
            List<Discovered> all = EnumerateDevices(true);
            Dictionary<string, WinBtBatteryDevice> byKey = new Dictionary<string, WinBtBatteryDevice>();
            for (int i = 0; i < all.Count; i++)
            {
                Discovered d = all[i];
                if (d.Percent < 0 || d.Percent > 100) continue;
                string addr = NormalizeAddress(d.Address);
                string key = addr.Length == 12 ? "addr:" + addr : "name:" + (d.Name ?? "").ToUpperInvariant();
                WinBtBatteryDevice dev;
                if (!byKey.TryGetValue(key, out dev))
                {
                    dev = new WinBtBatteryDevice();
                    dev.AddressHex = addr;
                    dev.Name = d.Name ?? "";
                    dev.Percent = d.Percent;
                    dev.IsBle = d.IsBle;
                    byKey[key] = dev;
                    result.Add(dev);
                }
                else
                {
                    // 同一设备多个节点都报电量时，优先保留非通用名并采用最新值
                    if (!string.IsNullOrEmpty(d.Name) && !IsGenericName(d.Name)) dev.Name = d.Name;
                    dev.Percent = d.Percent;
                }
            }
            return result;
        }

        /// <summary>诊断：列出所有蓝牙设备节点（含电量，无电量记为 -），用于确认 PnP 枚举与匹配是否正常。</summary>
        public static string DumpForLog()
        {
            StringBuilder sb = new StringBuilder();
            List<Discovered> all = EnumerateDevices(false);
            for (int i = 0; i < all.Count && i < 24; i++)
            {
                if (sb.Length > 0) sb.Append("; ");
                sb.Append(string.IsNullOrEmpty(all[i].Name) ? "?" : all[i].Name);
                sb.Append(" [").Append(all[i].Address).Append("] ")
                  .Append(all[i].Percent >= 0 ? all[i].Percent + "%" : "no-batt");
            }
            if (all.Count > 24) sb.Append("; ...(").Append(all.Count).Append(")");
            if (_lastError.Length > 0) sb.Append(" | err=").Append(_lastError);
            return all.Count == 0 ? "none" : sb.ToString();
        }
    }
}