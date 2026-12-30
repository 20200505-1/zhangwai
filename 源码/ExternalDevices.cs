using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PeripheralBattery
{
    /// <summary>一个当前连接的外部即插即用外设（USB / 2.4G 接收器 / HID 等，不含已由专用通道管理的音频设备）。</summary>
    public sealed class ExternalDeviceInfo
    {
        public string Key = "";
        public string Name = "";
        public DeviceKind Kind = DeviceKind.Other;
        public string Category = "";
        public string Via = "";
        public string VidPid = "";
        public string InstanceId = "";
        public string PnpClass = "";
        public string Manufacturer = "";
    }

    /// <summary>
    /// 通用外接设备自动发现：用 Windows SetupAPI 枚举当前在线的 USB 物理设备（按物理 USB 父节点聚合复合设备与 HID 子设备），
    /// 过滤集线器、主板内部 RGB 控制器、已由音频监听处理的 USB 音频设备等，返回真实外设的名称、类别与硬件 ID。
    /// </summary>
    public static class ExternalDeviceFinder
    {
        private const int DIGCF_PRESENT = 0x02;
        private const int DIGCF_ALLCLASSES = 0x04;
        private const int SPDRP_DEVICEDESC = 0x00;
        private const int SPDRP_CLASS = 0x07;
        private const int SPDRP_MFG = 0x0B;
        private const int SPDRP_FRIENDLYNAME = 0x0C;
        private const int SPDRP_BUSREPORTEDDEVICEDESC = 0x1D;

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVINFO_DATA
        {
            public int cbSize;
            public Guid ClassGuid;
            public uint DevInst;
            public IntPtr Reserved;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr deviceInfoSet, uint memberIndex, ref SP_DEVINFO_DATA deviceInfoData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInstanceId(IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData, StringBuilder deviceInstanceId, int deviceInstanceIdSize, out int requiredSize);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceRegistryProperty(IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData, uint property, out uint propertyRegDataType, byte[] propertyBuffer, uint propertyBufferSize, out uint requiredSize);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Get_Parent(out uint parentDevInst, uint devInst, int flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_Device_ID(uint devInst, StringBuilder buffer, int bufferLen, int flags);

        private static readonly Regex PhysicalUsbRx = new Regex(
            @"^USB\\VID_([0-9A-Fa-f]{4})&PID_([0-9A-Fa-f]{4})\\", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private sealed class Node
        {
            public string Instance = "";
            public string ClassName = "";
            public string Friendly = "";
            public string Desc = "";
            public string BusDesc = "";
            public string Mfg = "";
        }

        private sealed class Group
        {
            public string ParentInstance = "";
            public string Vid = "";
            public string Pid = "";
            public List<Node> Nodes = new List<Node>();
        }

        public static List<ExternalDeviceInfo> EnumeratePresent()
        {
            List<ExternalDeviceInfo> result = new List<ExternalDeviceInfo>();
            try
            {
                IntPtr set = SetupDiGetClassDevs(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
                if (set == IntPtr.Zero || set == new IntPtr(-1)) return result;
                Dictionary<string, Group> groups = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    for (uint index = 0; ; index++)
                    {
                        SP_DEVINFO_DATA data = new SP_DEVINFO_DATA();
                        data.cbSize = Marshal.SizeOf(typeof(SP_DEVINFO_DATA));
                        if (!SetupDiEnumDeviceInfo(set, index, ref data)) break;
                        StringBuilder idBuf = new StringBuilder(512);
                        int req;
                        if (!SetupDiGetDeviceInstanceId(set, ref data, idBuf, idBuf.Capacity, out req)) continue;
                        string instance = idBuf.ToString();
                        if (!IsCandidateInstance(instance)) continue;
                        string parentUsb = FindPhysicalUsbParent(data.DevInst);
                        if (parentUsb.Length == 0) continue;
                        Match m = PhysicalUsbRx.Match(parentUsb);
                        if (!m.Success) continue;

                        Node node = new Node();
                        node.Instance = instance;
                        node.ClassName = ReadProp(set, ref data, SPDRP_CLASS);
                        node.Friendly = ReadProp(set, ref data, SPDRP_FRIENDLYNAME);
                        node.Desc = ReadProp(set, ref data, SPDRP_DEVICEDESC);
                        node.BusDesc = ReadProp(set, ref data, SPDRP_BUSREPORTEDDEVICEDESC);
                        node.Mfg = ReadProp(set, ref data, SPDRP_MFG);

                        Group g;
                        if (!groups.TryGetValue(parentUsb, out g))
                        {
                            g = new Group();
                            g.ParentInstance = parentUsb;
                            g.Vid = m.Groups[1].Value.ToUpperInvariant();
                            g.Pid = m.Groups[2].Value.ToUpperInvariant();
                            groups[parentUsb] = g;
                        }
                        g.Nodes.Add(node);
                    }
                }
                finally { try { SetupDiDestroyDeviceInfoList(set); } catch { } }

                foreach (KeyValuePair<string, Group> kv in groups)
                {
                    ExternalDeviceInfo info = Analyze(kv.Value);
                    if (info != null) result.Add(info);
                }
            }
            catch { }
            result.Sort(delegate(ExternalDeviceInfo a, ExternalDeviceInfo b)
            {
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        private static bool IsCandidateInstance(string instance)
        {
            if (string.IsNullOrEmpty(instance)) return false;
            return instance.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase)
                || instance.StartsWith("HID\\", StringComparison.OrdinalIgnoreCase)
                || instance.StartsWith("USBSTOR\\", StringComparison.OrdinalIgnoreCase)
                || instance.StartsWith("WPD\\", StringComparison.OrdinalIgnoreCase);
        }

        private static string FindPhysicalUsbParent(uint devInst)
        {
            try
            {
                uint cur = devInst;
                for (int depth = 0; depth < 8; depth++)
                {
                    StringBuilder sb = new StringBuilder(512);
                    if (CM_Get_Device_ID(cur, sb, sb.Capacity, 0) == 0)
                    {
                        string id = sb.ToString();
                        if (PhysicalUsbRx.IsMatch(id)) return id;
                    }
                    uint parent;
                    if (CM_Get_Parent(out parent, cur, 0) != 0 || parent == 0) break;
                    cur = parent;
                }
            }
            catch { }
            return "";
        }

        private static string ReadProp(IntPtr set, ref SP_DEVINFO_DATA data, uint prop)
        {
            try
            {
                byte[] buf = new byte[2048];
                uint type, req;
                if (!SetupDiGetDeviceRegistryProperty(set, ref data, prop, out type, buf, (uint)buf.Length, out req)) return "";
                int bytes = (int)Math.Min((uint)buf.Length, req);
                if (bytes <= 0) return "";
                return Encoding.Unicode.GetString(buf, 0, bytes).TrimEnd('\0').Trim();
            }
            catch { return ""; }
        }

        private static ExternalDeviceInfo Analyze(Group g)
        {
            if (g == null || g.Nodes == null || g.Nodes.Count == 0) return null;
            if (g.Vid == "8087") return null; // Intel 主板内置蓝牙控制器
            bool keyboard = false, mouse = false, gamepad = false, camera = false, storage = false;
            bool phone = false, bluetooth = false, hub = false, audio = false, internalKnown = false;
            string specificName = "";
            string manufacturer = "";
            string pnpClass = "";
            List<string> allNames = new List<string>();

            for (int i = 0; i < g.Nodes.Count; i++)
            {
                Node n = g.Nodes[i];
                if (!string.IsNullOrEmpty(n.Friendly)) allNames.Add(n.Friendly);
                if (!string.IsNullOrEmpty(n.Desc)) allNames.Add(n.Desc);
                if (!string.IsNullOrEmpty(n.BusDesc)) allNames.Add(n.BusDesc);

                string cls = (n.ClassName ?? "").Trim();
                if (cls.Length > 0 && pnpClass.Length == 0) pnpClass = cls;
                string combined = ((n.Friendly ?? "") + " " + (n.Desc ?? "") + " " + (n.BusDesc ?? "") + " " + cls).ToLowerInvariant();

                if (cls.Equals("Keyboard", StringComparison.OrdinalIgnoreCase) || combined.Contains("keyboard") || combined.Contains("键盘")) keyboard = true;
                if (cls.Equals("Mouse", StringComparison.OrdinalIgnoreCase) || combined.Contains("mouse") || combined.Contains("鼠标")) mouse = true;
                if (combined.Contains("gamepad") || combined.Contains("controller") || combined.Contains("手柄") || combined.Contains("joystick")
                    || combined.Contains("dualsense") || combined.Contains("dualshock") || combined.Contains("xbox") || combined.Contains("8bitdo")
                    || combined.Contains("game controller")) gamepad = true;
                if (cls.Equals("Camera", StringComparison.OrdinalIgnoreCase) || cls.Equals("Image", StringComparison.OrdinalIgnoreCase)
                    || combined.Contains("camera") || combined.Contains("webcam") || combined.Contains("摄像头")) camera = true;
                if (n.Instance.StartsWith("USBSTOR\\", StringComparison.OrdinalIgnoreCase) || combined.Contains("mass storage") || combined.Contains("大容量存储") || combined.Contains("闪存盘")) storage = true;
                if (n.Instance.StartsWith("WPD\\", StringComparison.OrdinalIgnoreCase) || combined.Contains("android") || combined.Contains("iphone") || combined.Contains("mtp") || combined.Contains("手机")) phone = true;
                if (cls.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase) || combined.Contains("bluetooth") || combined.Contains("蓝牙")) bluetooth = true;
                if (cls.Equals("MEDIA", StringComparison.OrdinalIgnoreCase) || combined.Contains("audio") || combined.Contains("音频") || combined.Contains("耳机")
                    || combined.Contains("headphone") || combined.Contains("headset") || combined.Contains("earphone") || combined.Contains("扬声器")
                    || combined.Contains("speaker") || combined.Contains("麦克风")) audio = true;
                if (combined.Contains("集线器") || combined.Contains("hub") || combined.Contains("host controller") || combined.Contains("主机控制器")) hub = true;
                if (combined.Contains("mystic light") || combined.Contains("aura ") || combined.Contains("gigabyte")) internalKnown = true;

                if (manufacturer.Length == 0 && !string.IsNullOrEmpty(n.Mfg))
                {
                    string m = n.Mfg.Trim();
                    if (m.Length > 0 && !m.Contains("标准系统设备") && !m.Equals("Microsoft", StringComparison.OrdinalIgnoreCase)
                        && !m.Equals("(Standard System Devices)", StringComparison.OrdinalIgnoreCase)) manufacturer = m;
                }
                if (specificName.Length == 0)
                {
                    string cand = PickSpecific(n.Friendly);
                    if (cand.Length == 0) cand = PickSpecific(n.BusDesc);
                    if (cand.Length == 0) cand = PickSpecific(n.Desc);
                    if (cand.Length > 0) specificName = cand;
                }
            }

            if (hub) return null;
            if (audio) return null; // USB 音频已有专用监听（UsbAudioDeviceFinder），不重复建卡
            if (bluetooth && (g.Vid == "8087" || manufacturer.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0
                || manufacturer.Contains("英特尔") || string.Join(" ", allNames.ToArray()).IndexOf("英特尔", StringComparison.Ordinal) >= 0))
                return null;
            if (internalKnown && !keyboard && !mouse && !gamepad) return null;

            bool knownType = keyboard || mouse || gamepad || camera || storage || phone || bluetooth;
            if (!knownType && specificName.Length == 0) return null; // 只有通用 HID 输入设备/供应商定义设备的内部节点，不建卡

            string display;
            DeviceKind kind;
            string category;
            if (specificName.Length > 0)
            {
                display = specificName;
            }
            else if (keyboard) display = "USB 键盘";
            else if (mouse) display = "USB 鼠标";
            else if (gamepad) display = "USB 游戏手柄";
            else if (camera) display = "USB 摄像头";
            else if (storage) display = "USB 存储设备";
            else if (phone) display = "USB 移动设备";
            else if (bluetooth) display = "USB 蓝牙适配器";
            else display = "USB 外接设备";

            if (keyboard) { kind = DeviceKind.Keyboard; category = "USB 键盘"; }
            else if (mouse) { kind = DeviceKind.Mouse; category = "USB 鼠标"; }
            else if (gamepad) { kind = DeviceKind.Gamepad; category = "USB 游戏手柄"; }
            else if (camera) { kind = DeviceKind.Other; category = "USB 摄像头"; }
            else if (storage) { kind = DeviceKind.Other; category = "USB 存储设备"; }
            else if (phone) { kind = DeviceKind.Other; category = "USB 移动设备"; }
            else if (bluetooth) { kind = DeviceKind.Other; category = "USB 蓝牙适配器"; }
            else { kind = DeviceKind.Other; category = "USB 外接设备"; }

            ExternalDeviceInfo info = new ExternalDeviceInfo();
            info.InstanceId = g.ParentInstance;
            info.VidPid = g.Vid + ":" + g.Pid;
            info.Key = "ext:" + g.Vid.ToLowerInvariant() + ":" + g.Pid.ToLowerInvariant() + ":" + StableHash(g.ParentInstance.ToLowerInvariant());
            info.Name = display;
            info.Kind = kind;
            info.Category = category;
            info.Via = (keyboard || mouse || gamepad) ? "USB / 2.4G" : "USB 即插即用";
            info.PnpClass = pnpClass.Length > 0 ? pnpClass : "USB";
            info.Manufacturer = manufacturer;
            return info;
        }

        private static string PickSpecific(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            if (s.Length == 0) return "";
            string l = s.ToLowerInvariant();
            if (l == "usb" || l == "hid" || l == "hidclass" || l == "鼠标" || l == "键盘" || l == "keyboard" || l == "mouse"
                || l == "usb 设备" || l == "usb device" || l == "usb 输入设备" || l == "usb input device"
                || l == "usb composite device" || l == "usb 复合设备" || l == "composite device"
                || l == "usb 大容量存储设备" || l == "usb mass storage device" || l == "磁盘驱动器" || l == "disk drive"
                || l == "hid 设备" || l == "hid device" || l == "hid keyboard device" || l == "hid-compliant mouse"
                || l == "输入设备" || l == "input device"
                || l.StartsWith("符合 hid 标准") || l.StartsWith("符合hid标准") || l.StartsWith("hid-compliant")
                || l.StartsWith("通用 usb") || l.StartsWith("generic usb") || l.Contains("集线器") || l.Contains("hub"))
                return "";
            return s;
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

    /// <summary>外接设备的设备资料：内置 PnP 识别信息 + 在线驱动索引匹配 + 官网搜索入口。</summary>
    public static class ExternalDeviceCatalog
    {
        public static DeviceProfile BuildProfile(ExternalDeviceInfo info)
        {
            if (info == null) return null;
            string category = string.IsNullOrEmpty(info.Category) ? "USB 外接设备" : info.Category;
            DeviceProfile p = new DeviceProfile();
            p.Key = DeviceProfileStore.CompactKey(info.Name);
            p.Model = info.Name;
            p.Brand = string.IsNullOrEmpty(info.Manufacturer) ? "即插即用外设" : info.Manufacturer;
            p.Category = category;
            p.Summary = category + " · 硬件 ID " + info.VidPid;
            p.Description = "掌外通过 Windows 即插即用自动识别为「" + category + "」，硬件 ID " + info.VidPid
                + (string.IsNullOrEmpty(info.PnpClass) ? "" : "，Windows 类别 " + info.PnpClass)
                + "。已自动匹配驱动索引与官方资料入口，并会在后台用厂商名 + 硬件 ID 联网查找对应的专用驱动/官方客户端；通用驱动由 Windows 提供，专用驱动可从设备资料中打开官方下载页或联网检索。";
            string lookupName = info.Name;
            string mfg = (info.Manufacturer ?? "").Trim();
            if (mfg.Length > 0 && mfg.IndexOf("即插即用", StringComparison.Ordinal) < 0 && mfg.IndexOf("标准", StringComparison.Ordinal) < 0
                && mfg.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) < 0 && lookupName.IndexOf(mfg, StringComparison.OrdinalIgnoreCase) < 0)
                lookupName = mfg + " " + lookupName;
            p.Facts = new List<DeviceFact>();
            p.Facts.Add(new DeviceFact("设备类型", category));
            p.Facts.Add(new DeviceFact("连接方式", info.Via ?? "USB 即插即用"));
            p.Facts.Add(new DeviceFact("硬件 ID", info.VidPid));
            if (!string.IsNullOrEmpty(info.PnpClass)) p.Facts.Add(new DeviceFact("Windows 类别", info.PnpClass));
            if (!string.IsNullOrEmpty(info.Manufacturer)) p.Facts.Add(new DeviceFact("制造商", info.Manufacturer));
            p.Sources = new List<DeviceSource>();
            p.Adaptation = true;
            p.Verified = false;
            p.UpdatedUtc = DateTime.UtcNow.ToString("o");

            bool driverFound = false;
            DeviceKind extKind = DeviceKind.Other;
            if (category.IndexOf("鼠标", StringComparison.Ordinal) >= 0) extKind = DeviceKind.Mouse;
            else if (category.IndexOf("键盘", StringComparison.Ordinal) >= 0) extKind = DeviceKind.Keyboard;
            else if (category.IndexOf("手柄", StringComparison.Ordinal) >= 0) extKind = DeviceKind.Gamepad;
            else if (category.IndexOf("耳机", StringComparison.Ordinal) >= 0) extKind = DeviceKind.Headset;
            try
            {
                OnlineLookupResult lk = OnlineDriverIndex.Shared.Lookup(info.VidPid, lookupName, extKind);
                if (lk != null)
                {
                    List<OnlineDriverEntry> entries = lk.WebPreferred;
                    if (entries != null && entries.Count > 0)
                    {
                        OnlineDriverEntry first = entries[0];
                        p.DriverName = string.IsNullOrEmpty(first.Name) ? "网页驱动" : first.Name;
                        p.DriverUrl = first.Url ?? "";
                        p.DriverStatus = lk.Exact.Count > 0 ? "网页驱动索引匹配（名称 + VID:PID）" : "网页驱动索引匹配（VID:PID）";
                        p.DriverSearchUrl = first.Url ?? "";
                        p.Verified = true;
                        driverFound = true;
                        p.Facts.Add(new DeviceFact("适配驱动", p.DriverName + "（" + p.DriverStatus + "）"));
                        if (!string.IsNullOrEmpty(first.Features)) p.Facts.Add(new DeviceFact("支持功能", first.Features));
                        for (int i = 0; i < entries.Count && i < 4; i++)
                            if (entries[i] != null && !string.IsNullOrEmpty(entries[i].Url))
                                p.Sources.Add(new DeviceSource(string.IsNullOrEmpty(entries[i].Name) ? "网页驱动" : entries[i].Name, entries[i].Url));
                    }
                    // 品牌官方入口 / 同类软件兼容参考也进入资料来源，便于在资料页查看
                    for (int i = 0; i < lk.Portals.Count && p.Sources.Count < 9; i++)
                        if (lk.Portals[i] != null && !string.IsNullOrEmpty(lk.Portals[i].Url)) p.Sources.Add(new DeviceSource(lk.Portals[i].Name, lk.Portals[i].Url));
                    for (int i = 0; i < lk.Compat.Count && p.Sources.Count < 9; i++)
                        if (lk.Compat[i] != null && !string.IsNullOrEmpty(lk.Compat[i].Url)) p.Sources.Add(new DeviceSource(lk.Compat[i].Name, lk.Compat[i].Url));
                }
            }
            catch { }
            try
            {
                if (CompatSupportCatalog.Shared.EnrichProfile(p, info.VidPid, lookupName, extKind)) driverFound = driverFound || !string.IsNullOrEmpty(p.DriverName);
                if (!driverFound && !string.IsNullOrEmpty(p.DriverName) && p.DriverName.IndexOf("Windows 通用驱动", StringComparison.Ordinal) < 0) driverFound = true;
                if (driverFound && !string.IsNullOrEmpty(p.DriverName) && p.DriverName.IndexOf("Windows 通用驱动", StringComparison.Ordinal) < 0)
                {
                    bool hasDriverFact = false;
                    for (int i = 0; i < p.Facts.Count; i++)
                        if (string.Equals(p.Facts[i].Label, "适配驱动", StringComparison.OrdinalIgnoreCase)) { hasDriverFact = true; break; }
                    if (!hasDriverFact) p.Facts.Add(new DeviceFact("适配驱动", p.DriverName + (string.IsNullOrEmpty(p.DriverStatus) ? "" : "（" + p.DriverStatus + "）")));
                }
            }
            catch { }

            if (!driverFound)
            {
                string query = lookupName + " " + info.VidPid + " 驱动 下载";
                string bing = "https://www.bing.com/search?q=" + Uri.EscapeDataString(query) + "&setlang=zh-Hans";
                string so = "https://www.so.com/s?q=" + Uri.EscapeDataString(query);
                p.DriverName = "Windows 通用驱动（即插即用）";
                p.DriverStatus = "已识别 · 未在驱动索引中匹配到专用驱动，可联网检索";
                p.DriverUrl = "";
                p.DriverSearchUrl = bing;
                p.Facts.Add(new DeviceFact("适配驱动", "Windows 通用驱动（即插即用）/ 专用驱动可联网检索"));
                p.Sources.Add(new DeviceSource("必应搜索：" + query, bing));
                p.Sources.Add(new DeviceSource("360搜索：" + query, so));
            }
            return p;
        }

        /// <summary>把联网检索/缓存里的通用资料统一改成 USB 外设类别，避免出现“蓝牙设备”字样（复制一份，不污染共享缓存）。</summary>
        public static DeviceProfile AsExternalProfile(DeviceProfile src, string category)
        {
            if (src == null) return null;
            string cat = string.IsNullOrEmpty(category) ? "USB 外接设备" : category;
            if (string.Equals(src.Category, cat, StringComparison.Ordinal)) return src;
            DeviceProfile p = new DeviceProfile();
            p.Key = src.Key; p.Brand = src.Brand; p.Model = src.Model;
            p.Category = cat;
            p.Summary = string.IsNullOrEmpty(src.Summary) ? cat : src.Summary.Replace("蓝牙设备", cat).Replace("蓝牙耳机", cat).Replace("蓝牙音响", cat);
            p.Description = (src.Description ?? "").Replace("蓝牙设备", cat).Replace("蓝牙耳机", cat).Replace("蓝牙音响", cat);
            p.Facts = new List<DeviceFact>();
            if (src.Facts != null)
                for (int i = 0; i < src.Facts.Count; i++)
                    if (src.Facts[i] != null)
                        p.Facts.Add(new DeviceFact(src.Facts[i].Label, (src.Facts[i].Value ?? "").Replace("蓝牙设备", cat).Replace("蓝牙耳机", cat).Replace("蓝牙音响", cat)));
            p.Sources = new List<DeviceSource>();
            if (src.Sources != null)
                for (int i = 0; i < src.Sources.Count; i++)
                    if (src.Sources[i] != null) p.Sources.Add(new DeviceSource(src.Sources[i].Title, src.Sources[i].Url));
            p.Verified = src.Verified; p.AutoCollected = src.AutoCollected; p.Adaptation = src.Adaptation;
            p.UpdatedUtc = src.UpdatedUtc; p.LastSearchUtc = src.LastSearchUtc;
            p.DriverName = src.DriverName; p.DriverUrl = src.DriverUrl; p.DriverStatus = src.DriverStatus;
            p.DriverSearchUrl = src.DriverSearchUrl; p.DriverCheckedUtc = src.DriverCheckedUtc;
            return p;
        }

        /// <summary>联网检索返回后，保留外接设备已经识别出的硬件 ID / 类别 / 驱动来源，并统一 USB 外设类别。</summary>
        public static DeviceProfile MergeExternalFacts(DeviceProfile existing, DeviceProfile web)
        {
            if (existing == null) return web;
            if (web == null) return existing;
            string cat = string.IsNullOrEmpty(existing.Category) ? "USB 外接设备" : existing.Category;
            DeviceProfile p = AsExternalProfile(web, cat);
            if (p == null) return existing;
            if (p.Facts == null) p.Facts = new List<DeviceFact>();
            if (existing.Facts != null)
            {
                for (int i = 0; i < existing.Facts.Count; i++)
                {
                    DeviceFact f = existing.Facts[i];
                    if (f == null) continue;
                    bool exists = false;
                    for (int j = 0; j < p.Facts.Count; j++)
                        if (p.Facts[j] != null && string.Equals(p.Facts[j].Label, f.Label, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                    if (!exists) p.Facts.Add(new DeviceFact(f.Label, f.Value));
                }
            }
            if (p.Sources == null) p.Sources = new List<DeviceSource>();
            if (existing.Sources != null)
            {
                for (int i = 0; i < existing.Sources.Count; i++)
                {
                    DeviceSource s = existing.Sources[i];
                    if (s == null || string.IsNullOrEmpty(s.Url)) continue;
                    bool exists = false;
                    for (int j = 0; j < p.Sources.Count; j++)
                        if (p.Sources[j] != null && string.Equals(p.Sources[j].Url, s.Url, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                    if (!exists) p.Sources.Add(new DeviceSource(s.Title, s.Url));
                }
            }
            if (string.IsNullOrEmpty(p.Brand) && !string.IsNullOrEmpty(existing.Brand)) p.Brand = existing.Brand;
            if (string.IsNullOrEmpty(p.Summary) || string.Equals(p.Summary, cat, StringComparison.Ordinal)) p.Summary = existing.Summary;
            if (string.IsNullOrEmpty(p.Description)) p.Description = existing.Description;
            if (string.IsNullOrEmpty(p.Model)) p.Model = existing.Model;
            if (string.IsNullOrEmpty(p.DriverName) && !string.IsNullOrEmpty(existing.DriverName))
            {
                p.DriverName = existing.DriverName;
                p.DriverStatus = existing.DriverStatus;
                p.DriverUrl = existing.DriverUrl;
                p.DriverSearchUrl = existing.DriverSearchUrl;
            }
            p.Category = cat;
            return p;
        }
    }
}