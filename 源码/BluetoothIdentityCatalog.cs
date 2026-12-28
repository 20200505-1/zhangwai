using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PeripheralBattery
{
    /// <summary>经典蓝牙注册表里显式带厂商 VID（Bluetooth SIG Company Identifier）的硬件信息。</summary>
    public sealed class BluetoothHardwareVendor
    {
        public int CompanyId;
        public int ProductId;
        public string Brand = "";
    }

    /// <summary>某副蓝牙设备上次被识别出的品牌/规范名称，按经典蓝牙地址记住；改名后仍能沿用。</summary>
    public sealed class BluetoothIdentity
    {
        public string Brand = "";
        public string CanonicalName = "";
        public int ApplePid;
    }

    /// <summary>
    /// 其他品牌蓝牙耳机的识别补充：
    ///   1) 读取 BTHENUM 下形如 _VID&0001XXXX_PID&YYYY 的厂商 ID（Sony、部分华为等会暴露，Huawei FreeBuds / JBL 多数只暴露 LOCALMFG）；
    ///   2) 按蓝牙地址持久记住已识别出的品牌与型号名（data\identity.json），设备后来在手机/电脑上被改名时仍按原型号显示与适配；
    ///   3) 对没有任何硬件标识且首次出现就改了名的设备，只能退化为按设备类型识别（无法凭空判断具体型号）。
    /// </summary>
    public static class BluetoothIdentityCatalog
    {
        private static readonly object Gate = new object();
        private static Dictionary<string, BluetoothIdentity> _memory;
        private static Dictionary<string, BluetoothHardwareVendor> _vendorMap = new Dictionary<string, BluetoothHardwareVendor>(StringComparer.OrdinalIgnoreCase);
        private static DateTime _vendorScanUtc = DateTime.MinValue;
        private const int VendorCacheSeconds = 20;

        public static void ResetForTest()
        {
            lock (Gate)
            {
                _memory = null;
                _vendorMap = new Dictionary<string, BluetoothHardwareVendor>(StringComparer.OrdinalIgnoreCase);
                _vendorScanUtc = DateTime.MinValue;
            }
        }

        /// <summary>Bluetooth SIG Company Identifier → 品牌显示名；只列出已验证的常用音频厂商。</summary>
        public static string BrandForCompanyId(int companyId)
        {
            switch (companyId)
            {
                case 0x004C: return "Apple";
                case 0x0094: return "索尼";
                case 0x027D: return "华为";
                default: return "";
            }
        }

        public static BluetoothHardwareVendor LookupHardware(string addressHex)
        {
            string addr = WindowsBluetoothBattery.NormalizeAddress(addressHex);
            if (addr == null || addr.Length != 12) return null;
            lock (Gate)
            {
                if (_vendorScanUtc == DateTime.MinValue || (DateTime.UtcNow - _vendorScanUtc).TotalSeconds > VendorCacheSeconds)
                    ScanVendorsLocked();
                BluetoothHardwareVendor v;
                return _vendorMap.TryGetValue(addr, out v) ? v : null;
            }
        }

        public static BluetoothIdentity LookupMemory(string addressHex)
        {
            string addr = WindowsBluetoothBattery.NormalizeAddress(addressHex);
            if (addr == null || addr.Length != 12) return null;
            lock (Gate)
            {
                LoadLocked();
                BluetoothIdentity id;
                if (!_memory.TryGetValue(addr, out id)) return null;
                BluetoothIdentity copy = new BluetoothIdentity();
                copy.Brand = id.Brand; copy.CanonicalName = id.CanonicalName; copy.ApplePid = id.ApplePid;
                return copy;
            }
        }

        /// <summary>记住已识别出的品牌与规范名称；不会用 0 覆盖已有的 ApplePid。</summary>
        public static void Remember(string addressHex, string brand, string canonicalName, int applePid)
        {
            string addr = WindowsBluetoothBattery.NormalizeAddress(addressHex);
            if (addr == null || addr.Length != 12) return;
            brand = (brand ?? "").Trim();
            canonicalName = (canonicalName ?? "").Trim();
            if (brand.Length == 0 && canonicalName.Length == 0 && applePid <= 0) return;
            lock (Gate)
            {
                LoadLocked();
                BluetoothIdentity id;
                bool changed = false;
                if (!_memory.TryGetValue(addr, out id))
                {
                    id = new BluetoothIdentity();
                    _memory[addr] = id;
                    changed = true;
                }
                if (brand.Length > 0 && !string.Equals(id.Brand, brand, StringComparison.Ordinal)) { id.Brand = brand; changed = true; }
                if (canonicalName.Length > 0 && !string.Equals(id.CanonicalName, canonicalName, StringComparison.Ordinal)) { id.CanonicalName = canonicalName; changed = true; }
                if (applePid > 0 && id.ApplePid != applePid) { id.ApplePid = applePid; changed = true; }
                if (changed && !AppState.SilentLog) SaveLocked();
            }
        }

        private static string FilePath
        {
            get { return Path.Combine(AppPaths.DataDir, "identity.json"); }
        }

        private static void LoadLocked()
        {
            if (_memory != null) return;
            _memory = new Dictionary<string, BluetoothIdentity>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) return;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (string.IsNullOrEmpty(line) || line.StartsWith("#", StringComparison.Ordinal)) continue;
                    string[] p = line.Split('\t');
                    if (p.Length < 4) continue;
                    string addr = WindowsBluetoothBattery.NormalizeAddress(p[0]);
                    if (addr.Length != 12) continue;
                    BluetoothIdentity id = new BluetoothIdentity();
                    id.Brand = p[1] ?? "";
                    id.CanonicalName = p[2] ?? "";
                    int pid;
                    if (!int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out pid)) pid = 0;
                    id.ApplePid = pid;
                    _memory[addr] = id;
                }
            }
            catch { }
        }

        private static void SaveLocked()
        {
            try
            {
                string dir = AppPaths.DataDir;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# ZhangwaiHub Bluetooth identity memory (address<TAB>brand<TAB>canonical<TAB>applePid)");
                foreach (KeyValuePair<string, BluetoothIdentity> kv in _memory)
                {
                    BluetoothIdentity id = kv.Value;
                    if (id == null || (string.IsNullOrEmpty(id.CanonicalName) && id.ApplePid <= 0)) continue;
                    sb.Append(kv.Key.ToUpperInvariant()).Append('\t')
                      .Append((id.Brand ?? "").Replace("\t", " ")).Append('\t')
                      .Append((id.CanonicalName ?? "").Replace("\t", " ")).Append('\t')
                      .Append(id.ApplePid).AppendLine();
                }
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private static void ScanVendorsLocked()
        {
            Dictionary<string, BluetoothHardwareVendor> found = new Dictionary<string, BluetoothHardwareVendor>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\BTHENUM"))
                {
                    if (root != null)
                    {
                        string[] svcs = root.GetSubKeyNames();
                        for (int i = 0; i < svcs.Length; i++)
                        {
                            string svc = svcs[i];
                            // 例：{0000110b-...}_VID&00010094_PID&4c63（索尼 WI-SP500）、..._VID&0001004c_PID&2014（Apple）
                            Match pm = Regex.Match(svc, @"_VID&0001([0-9A-Fa-f]{4})_PID&([0-9A-Fa-f]{4})(?:&|$)", RegexOptions.IgnoreCase);
                            if (!pm.Success) continue;
                            int company, product;
                            if (!int.TryParse(pm.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out company)) continue;
                            if (!int.TryParse(pm.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out product)) continue;
                            string brand = BrandForCompanyId(company);
                            if (brand.Length == 0) continue;
                            try
                            {
                                using (RegistryKey sk = root.OpenSubKey(svc))
                                {
                                    if (sk == null) continue;
                                    string[] insts = sk.GetSubKeyNames();
                                    for (int j = 0; j < insts.Length; j++)
                                    {
                                        Match am = Regex.Match(insts[j], @"(?<![0-9A-Fa-f])([0-9A-Fa-f]{12})(?![0-9A-Fa-f])");
                                        if (!am.Success) continue;
                                        string addr = am.Groups[1].Value.ToUpperInvariant();
                                        if (addr == "000000000000") continue;
                                        BluetoothHardwareVendor v = new BluetoothHardwareVendor();
                                        v.CompanyId = company; v.ProductId = product; v.Brand = brand;
                                        found[addr] = v;
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }
            _vendorMap = found;
            _vendorScanUtc = DateTime.UtcNow;
        }
    }
}