using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
#if WINRT_BLE
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Storage.Streams;
#endif

namespace PeripheralBattery
{
    /// <summary>单个 Apple 音频设备的 BLE 广播解析结果（Apple Proximity Pairing，厂商 ID 0x004C，消息 0x07 0x19 0x01）。</summary>
    public sealed class AppleBleDevice
    {
        public ushort ModelCode;
        public string ModelName = "";
        public bool Mono;
        public int Left = -1;
        public int Right = -1;
        public int Case = -1;
        public bool LeftCharging;
        public bool RightCharging;
        public bool CaseCharging;
        public bool LeftInCase;
        public bool RightInCase;
        public bool LidOpen;
        public int InCaseCount;
        public int ColorCode;
        public int Rssi;
        public double AvgRssi;
        public ulong Address;
        public byte Status;
        public byte BatteryByte;
        public byte ChargeByte;
        public byte LidByte;
        public DateTime FirstSeenUtc;
        public DateTime LastSeenUtc;
        public string RawHex = "";

        /// <summary>显示屏、任务栏共用的紧凑文本，例如「左耳 100%（充电中） · 右耳 100%（充电中） · 充电盒 100% · 盒内」。</summary>
        public string Detail
        {
            get
            {
                List<string> parts = new List<string>();
                if (Mono)
                {
                    int v = MonoPercent;
                    if (v >= 0) parts.Add("耳机 " + v + "%" + (MonoCharging ? "（充电中）" : ""));
                }
                else
                {
                    if (Left >= 0) parts.Add("左耳 " + Left + "%" + (LeftCharging ? "（充电中）" : ""));
                    if (Right >= 0) parts.Add("右耳 " + Right + "%" + (RightCharging ? "（充电中）" : ""));
                    if (Case >= 0) parts.Add("充电盒 " + Case + "%" + (CaseCharging ? "（充电中）" : ""));
                    if (InCase) parts.Add("盒内");
                }
                return string.Join(" · ", parts.ToArray());
            }
        }

        public bool InCase { get { return !Mono && Left >= 0 && Right >= 0 && LeftInCase && RightInCase; } }
        public bool AnyInCase { get { return !Mono && (LeftInCase || RightInCase); } }
        public bool MonoCharging { get { return LeftCharging || RightCharging; } }
        public int MonoPercent { get { return Left >= 0 ? Left : (Right >= 0 ? Right : -1); } }

        /// <summary>主卡片显示的单个百分比：双耳取较低的一只；单机头戴取自身；都没有时退回充电盒。</summary>
        public int PrimaryPercent
        {
            get
            {
                if (Mono) return MonoPercent;
                if (Left >= 0 && Right >= 0) return Math.Min(Left, Right);
                if (Left >= 0) return Left;
                if (Right >= 0) return Right;
                return Case;
            }
        }

        public bool AnyCharging { get { return LeftCharging || RightCharging || CaseCharging; } }

        public AppleBleDevice Clone()
        {
            AppleBleDevice c = new AppleBleDevice();
            c.ModelCode = ModelCode; c.ModelName = ModelName; c.Mono = Mono;
            c.Left = Left; c.Right = Right; c.Case = Case;
            c.LeftCharging = LeftCharging; c.RightCharging = RightCharging; c.CaseCharging = CaseCharging;
            c.LeftInCase = LeftInCase; c.RightInCase = RightInCase; c.LidOpen = LidOpen; c.InCaseCount = InCaseCount;
            c.ColorCode = ColorCode; c.Rssi = Rssi; c.AvgRssi = AvgRssi; c.Address = Address; c.Status = Status;
            c.BatteryByte = BatteryByte; c.ChargeByte = ChargeByte; c.LidByte = LidByte;
            c.FirstSeenUtc = FirstSeenUtc; c.LastSeenUtc = LastSeenUtc; c.RawHex = RawHex;
            return c;
        }
    }

    /// <summary>Apple 产品规格（用于设备资料页展示；型号代码表来自 cidermill-apple-ble 的公开逆向整理）。</summary>
    public sealed class AppleProductSpec
    {
        public ushort Code;
        public string Name = "";
        public bool Mono;
        public string Year = "";
        public string Chip = "";
        public string Battery = "";
        public string Extra = "";
    }

    /// <summary>Apple Proximity Pairing 广播解析器，以及 Apple 产品资料库（纯函数，便于自检）。</summary>
    public static class AppleBleProtocol
    {
        private static readonly Dictionary<ushort, AppleProductSpec> Specs = BuildSpecs();

        private static Dictionary<ushort, AppleProductSpec> BuildSpecs()
        {
            Dictionary<ushort, AppleProductSpec> d = new Dictionary<ushort, AppleProductSpec>();
            Add(d, 0x0220, "AirPods", false, "2016", "Apple W1", "单耳约 5 小时 / 配合充电盒约 24 小时", "");
            Add(d, 0x0F20, "AirPods (2nd generation)", false, "2019", "Apple H1", "单耳约 5 小时 / 配合充电盒约 24 小时", "支持无线充电盒（选配）");
            Add(d, 0x1320, "AirPods (3rd generation)", false, "2021", "Apple H1", "单耳约 6 小时 / 配合充电盒约 30 小时", "空间音频 · IPX4");
            Add(d, 0x1920, "AirPods (4th generation)", false, "2024", "Apple H2", "单耳约 5 小时 / 配合充电盒约 30 小时", "USB-C 充电盒");
            Add(d, 0x1B20, "AirPods 4 (ANC)", false, "2024", "Apple H2", "单耳约 4 小时（降噪）/ 配合充电盒约 20 小时", "主动降噪 · USB-C 充电盒（带扬声器与无线充电）");
            Add(d, 0x0E20, "AirPods Pro", false, "2019", "Apple H1", "单耳约 4.5 小时（降噪）/ 配合充电盒约 24 小时", "主动降噪 · Lightning 充电盒");
            Add(d, 0x1420, "AirPods Pro 2", false, "2022", "Apple H2", "单耳约 6 小时 / 配合充电盒约 30 小时", "主动降噪 · Lightning 充电盒");
            Add(d, 0x2420, "AirPods Pro 2 (USB-C)", false, "2023", "Apple H2", "单耳约 6 小时 / 配合充电盒约 30 小时", "USB-C 充电盒 · IP54 · 自适应音频");
            Add(d, 0x2720, "AirPods Pro 3", false, "2025", "Apple H2", "单耳约 8 小时（降噪）/ 配合充电盒约 24 小时", "主动降噪 · 心率监测 · IP57");
            Add(d, 0x0A20, "AirPods Max", true, "2020", "Apple H1", "约 20 小时（开启降噪）", "Lightning 充电");
            Add(d, 0x1F20, "AirPods Max (USB-C)", true, "2024", "Apple H1", "约 20 小时（开启降噪）", "USB-C 充电");
            Add(d, 0x0320, "Powerbeats3", true, "2016", "Apple W1", "约 12 小时", "挂耳式运动耳机");
            Add(d, 0x0520, "BeatsX", true, "2017", "Apple W1", "约 8 小时", "颈挂式");
            Add(d, 0x0620, "Beats Solo3", true, "2016", "Apple W1", "约 40 小时", "头戴式");
            Add(d, 0x0920, "Beats Studio3", true, "2017", "Apple W1", "约 22 小时（降噪）/ 约 40 小时（关闭降噪）", "头戴式 · 主动降噪");
            Add(d, 0x0B20, "Powerbeats Pro", false, "2019", "Apple H1", "单耳约 9 小时 / 配合充电盒约 24 小时以上", "挂耳式真无线");
            Add(d, 0x0C20, "Beats Solo Pro", true, "2019", "Apple H1", "约 22 小时（降噪）/ 约 40 小时（关闭降噪）", "头戴式 · 主动降噪");
            Add(d, 0x1020, "Beats Flex", true, "2020", "Apple W1", "约 12 小时", "颈挂式");
            Add(d, 0x0D20, "Powerbeats 4", true, "2020", "Apple H1", "约 15 小时", "挂耳式运动耳机");
            Add(d, 0x1120, "Beats Studio Buds", false, "2021", "Apple 定制芯片", "单耳约 5 小时 / 配合充电盒约 24 小时", "主动降噪 · 真无线");
            Add(d, 0x1220, "Beats Fit Pro", false, "2021", "Apple H1", "单耳约 6 小时 / 配合充电盒约 24 小时", "主动降噪 · 耳翼设计");
            Add(d, 0x1620, "Beats Studio Buds+", false, "2023", "Apple 定制芯片", "单耳约 6 小时 / 配合充电盒约 36 小时", "主动降噪 · 透明设计");
            Add(d, 0x1D20, "Powerbeats Pro 2", false, "2025", "Apple H2", "单耳约 8 小时 / 配合充电盒约 36 小时", "主动降噪 · 心率监测 · 无线充电盒");
            Add(d, 0x1720, "Beats Studio Pro", true, "2023", "Apple 定制芯片", "约 24 小时（降噪）/ 约 40 小时（关闭降噪）", "头戴式 · USB-C 无损音频");
            Add(d, 0x2520, "Beats Solo 4", true, "2024", "Apple 定制芯片", "约 50 小时", "头戴式 · USB-C 无损音频");
            Add(d, 0x2620, "Beats Solo Buds", false, "2024", "Apple 定制芯片", "单耳约 18 小时（充电盒仅收纳不蓄电）", "真无线 · 无内置电池充电盒");
            return d;
        }

        private static void Add(Dictionary<ushort, AppleProductSpec> d, ushort code, string name, bool mono,
            string year, string chip, string battery, string extra)
        {
            AppleProductSpec s = new AppleProductSpec();
            s.Code = code; s.Name = name; s.Mono = mono; s.Year = year; s.Chip = chip; s.Battery = battery; s.Extra = extra;
            d[code] = s;
        }

        public static AppleProductSpec GetSpec(ushort code)
        {
            AppleProductSpec s;
            return Specs.TryGetValue(code, out s) ? s : null;
        }

        /// <summary>由 AAP 产品 ID 得到掌外卡片规范显示名；AirPods Pro 2 两个硬件版本必须区分 Lightning / USB-C。</summary>
        public static string CanonicalNameForPid(int pid)
        {
            if (pid <= 0) return "";
            if (pid == AirPodsModels.PidAirPodsPro2Lightning) return "Apple AirPods Pro 2 (Lightning)";
            if (pid == AirPodsModels.PidAirPodsPro2UsbC) return "Apple AirPods Pro 2 (USB-C)";
            ushort ble = (ushort)((pid >> 8) | ((pid & 0xFF) << 8));
            AppleProductSpec spec = GetSpec(ble);
            if (spec != null && !string.IsNullOrEmpty(spec.Name)) return "Apple " + spec.Name;
            AirPodsCapabilities caps = AirPodsModels.Caps(pid);
            if (caps.IsKnown) return "Apple " + caps.EnglishName;
            return "";
        }

        public static AppleProductSpec MatchSpecByName(string name)
        {
            string lowName = (name ?? "").ToLowerInvariant();
            if (lowName.Contains("airpods pro 2") || lowName.Contains("airpods pro2"))
            {
                if (lowName.Contains("lightning")) return GetSpec(0x1420);
                if (lowName.Contains("usb")) return GetSpec(0x2420);
            }
            string key = ModelKey(name);
            if (key.Length == 0) return null;
            AppleProductSpec best = null;
            int bestLen = 0;
            foreach (KeyValuePair<ushort, AppleProductSpec> kv in Specs)
            {
                string k = ModelKey(kv.Value.Name);
                if (k.Length > 0 && k == key) return kv.Value;
            }
            foreach (KeyValuePair<ushort, AppleProductSpec> kv in Specs)
            {
                string k = ModelKey(kv.Value.Name);
                if (k.Length == 0) continue;
                if ((key.Contains(k) || k.Contains(key)) && k.Length > bestLen)
                {
                    bestLen = k.Length;
                    best = kv.Value;
                }
            }
            return best;
        }

        public static string ModelName(ushort code)
        {
            AppleProductSpec s = GetSpec(code);
            return s != null ? s.Name : "Apple 音频设备 (0x" + code.ToString("X4") + ")";
        }

        public static bool IsKnownModel(ushort code) { return Specs.ContainsKey(code); }
        public static bool IsMono(ushort code)
        {
            AppleProductSpec s = GetSpec(code);
            return s != null && s.Mono;
        }

        /// <summary>解析厂商数据（不含 2 字节 Company ID）：07 19 01 [modelHi modelLo] [status] [battery] [charge] [lid] [color] [suffix]。</summary>
        public static bool TryParse(byte[] data, out AppleBleDevice dev)
        {
            dev = null;
            if (data == null || data.Length < 9) return false;
            if (data[0] != 0x07 || data[1] != 0x19 || data[2] != 0x01) return false;
            ushort code = (ushort)((data[3] << 8) | data[4]);
            if (code == 0) return false;
            AppleBleDevice d = new AppleBleDevice();
            d.ModelCode = code;
            d.ModelName = ModelName(code);
            d.Mono = IsMono(code);
            d.Status = data[5];
            d.BatteryByte = data[6];
            d.ChargeByte = data[7];
            d.LidByte = data[8];
            d.ColorCode = data.Length > 9 ? data[9] : 0;
            d.RawHex = BitConverter.ToString(data);

            bool flipped = (d.Status & 0x20) != 0;
            bool caseContext = (d.Status & 0x40) != 0;
            // v18.21：依据 Gumko/airpods-native-win 的实机抓包校正位含义——
            // 电量/充电跟随主广播耳（位5=1 时 primary 为左耳，不受位6影响）；
            // 盒内标志则按 位5 XOR 位6 决定 primary 对应左右。
            bool primaryIsLeft = flipped;
            bool firstIsLeft = flipped != caseContext;
            bool firstInCase = (d.Status & 0x04) != 0;
            bool secondInCase = (d.Status & 0x10) != 0;

            int p1 = NibbleToPercent(d.BatteryByte & 0x0F);
            int p2 = NibbleToPercent((d.BatteryByte >> 4) & 0x0F);
            bool c1 = (d.ChargeByte & 0x10) != 0;
            bool c2 = (d.ChargeByte & 0x20) != 0;
            if (d.Mono)
            {
                int v = p1 >= 0 ? p1 : p2;
                if (v == 0 && p1 == 0 && p2 > 0) v = p2;
                if (v == 0 && p2 == 0 && p1 > 0) v = p1;
                d.Left = v;
                d.Right = -1;
                d.LeftCharging = c1 || c2;
                d.Case = -1;
            }
            else
            {
                if (primaryIsLeft)
                {
                    d.Left = p1; d.Right = p2;
                    d.LeftCharging = c1; d.RightCharging = c2;
                }
                else
                {
                    d.Left = p2; d.Right = p1;
                    d.LeftCharging = c2; d.RightCharging = c1;
                }
                bool leftCaseFlag = firstIsLeft ? firstInCase : secondInCase;
                bool rightCaseFlag = firstIsLeft ? secondInCase : firstInCase;
                // 物理约束：正在充电的耳机必然在充电盒内（实机开盖广播会同时携带充电位与佩戴位）。
                d.LeftInCase = leftCaseFlag || d.LeftCharging;
                d.RightInCase = rightCaseFlag || d.RightCharging;
                d.Case = NibbleToPercent(d.ChargeByte & 0x0F);
                d.CaseCharging = (d.ChargeByte & 0x40) != 0;
            }
            d.LidOpen = d.Case >= 0 && (d.LidByte & 0x08) == 0;
            d.InCaseCount = d.LidByte & 0x07;
            d.FirstSeenUtc = DateTime.UtcNow;
            d.LastSeenUtc = d.FirstSeenUtc;
            dev = d;
            return true;
        }

        private static int NibbleToPercent(int n)
        {
            if (n == 0x0F) return -1;
            if (n >= 10) return 100;
            return n * 10;
        }

        public static bool IsAppleAudioName(string name)
        {
            string low = (name ?? "").ToLowerInvariant();
            return low.Contains("airpods") || low.Contains("beats") || low.Contains("powerbeats");
        }

        /// <summary>去掉 Windows/兼容引擎附加的识别后缀并统一为「Apple 型号」规范名称。</summary>
        public static string CleanName(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0) return "";
            string[] junk = new string[] { "（附近广播）", "(附近广播)", "（附近广播)", " - Find My", " - find my", " – Find My", " — Find My", "-Find My" };
            for (int i = 0; i < junk.Length; i++)
            {
                int idx;
                while ((idx = s.IndexOf(junk[i], StringComparison.OrdinalIgnoreCase)) >= 0)
                    s = (s.Substring(0, idx) + " " + s.Substring(idx + junk[i].Length)).Trim();
            }
            while (s.IndexOf("  ", StringComparison.Ordinal) >= 0) s = s.Replace("  ", " ");
            string low = s.ToLowerInvariant();
            if ((low.Contains("airpods") || low.Contains("beats") || low.Contains("powerbeats"))
                && !low.StartsWith("apple") && !low.StartsWith("beats") && !low.StartsWith("苹果"))
                s = "Apple " + s;
            return s.Trim();
        }

        /// <summary>把型号名压成可比较的家族键：去掉 Apple/Find My/USB-C/附近广播 等修饰，只留字母数字。</summary>
        public static string ModelKey(string name)
        {
            string s = CleanName(name).ToLowerInvariant();
            if (s.StartsWith("apple ", StringComparison.Ordinal)) s = s.Substring(6);
            if (s.StartsWith("苹果 ", StringComparison.Ordinal)) s = s.Substring(3);
            s = s.Replace("find my", "").Replace("findmy", "").Replace("usb-c", "").Replace("usb c", "").Replace("usbc", "");
            s = s.Replace("2nd generation", "2").Replace("3rd generation", "3").Replace("4th generation", "4");
            s = s.Replace("2nd gen", "2").Replace("3rd gen", "3").Replace("4th gen", "4");
            s = s.Replace("+", "plus");
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= 'a' && c <= 'z' || c >= '0' && c <= '9') sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>家族键：同一代但充电盒接口不同（AirPods Pro 2 与 USB-C 版）归为同一代。</summary>
        public static string FamilyKey(string modelName) { return ModelKey(modelName); }

        private static bool HasGenerationDigit(string key)
        {
            for (int i = 0; i < key.Length; i++) if (key[i] >= '0' && key[i] <= '9') return true;
            return false;
        }

        /// <summary>通用名（不含代际数字，如 Windows 的「AirPods Pro」）能否匹配具体代际（如 airpodspro2）。</summary>
        private static bool GenericMatchesGeneration(string generic, string specific)
        {
            if (generic.Length == 0 || specific.Length <= generic.Length) return false;
            if (HasGenerationDigit(generic)) return false;
            if (!specific.StartsWith(generic, StringComparison.Ordinal)) return false;
            for (int i = generic.Length; i < specific.Length; i++)
                if (specific[i] < '0' || specific[i] > '9') return false;
            return true;
        }

        /// <summary>判断两个名称是否指向同一 Apple 音频型号（容忍 Windows 的“- Find My”和兼容引擎的“（附近广播）”后缀）。</summary>
        public static bool SameModelName(string a, string b)
        {
            string x = ModelKey(a);
            string y = ModelKey(b);
            if (x.Length == 0 || y.Length == 0) return false;
            if (x == y) return true;
            if (x.StartsWith("airpods", StringComparison.Ordinal) && y.StartsWith("airpods", StringComparison.Ordinal))
            {
                return GenericMatchesGeneration(x, y) || GenericMatchesGeneration(y, x);
            }
            return false;
        }

        /// <summary>
        /// 卡片名是否可以接收某条 BLE 广播型号：通用名（如 Windows 配对的「Apple AirPods Pro」）可接收任意代际；
        /// 一旦卡片已明确到具体代际（如「Apple AirPods Pro 2 (USB-C)」），就不再被其他代际的广播覆盖。
        /// </summary>
        public static bool MatchesCardModel(string cardName, string bleModelName)
        {
            string x = ModelKey(cardName);
            string y = ModelKey(bleModelName);
            if (x.Length == 0 || y.Length == 0) return false;
            if (x == y) return true;
            if (x.StartsWith("airpods", StringComparison.Ordinal) && y.StartsWith("airpods", StringComparison.Ordinal))
                return GenericMatchesGeneration(x, y);
            return false;
        }
    }

    /// <summary>Apple 品牌外设资料补充：AirPods/Beats 规格增强，以及妙控键鼠、AirTag 等其他 Apple 外设条目。</summary>
    public static class AppleCatalog
    {
        public const string FamilyNote = "掌外内置 Apple BLE 驱动：读取苹果蓝牙广播中的左耳、右耳、充电盒电量与充电/盒内状态（每 10% 一档）；AirPods 4、AirPods Pro 3、AirPods Max USB-C、Beats Fit Pro、Beats Studio Pro、Beats Solo 4 等 AirPods / Beats 型号同样适用。聆听模式（降噪/通透/自适应/关闭）与 H2 智能功能可在设备设置页通过掌外自研 AirPods 原生直连模块（Rust 原生 DLL，由掌外自身隐藏宿主加载，无独立引擎程序和命令框，不依赖外部桥接软件）下发的 AAP 命令切换。";

        public static void EnrichAudioProfile(DeviceProfile p, string displayName)
        {
            if (p == null) return;
            AppleProductSpec spec = AppleBleProtocol.MatchSpecByName(displayName);
            bool pro2 = spec != null && (spec.Code == 0x1420 || spec.Code == 0x2420);
            if (spec != null)
            {
                p.Verified = true;
                p.Brand = "Apple";
                AddFact(p, "型号代码", "0x" + spec.Code.ToString("X4"));
                AddFact(p, "发布年份", spec.Year);
                AddFact(p, "续航与充电", spec.Battery + (spec.Extra.Length > 0 ? " · " + spec.Extra : ""));
                p.Description = "Apple " + spec.Name + "（蓝牙型号代码 0x" + spec.Code.ToString("X4") + "）：" + spec.Chip + "，"
                    + spec.Battery + (spec.Extra.Length > 0 ? "；" + spec.Extra : "") + "。\n" + FamilyNote;
            }
            else
            {
                p.Brand = "Apple";
                AddFact(p, "支持范围", "AirPods / AirPods Pro / AirPods Max / Beats 全系广播电量");
                if (string.IsNullOrEmpty(p.Description) || p.Description.IndexOf("Apple", StringComparison.Ordinal) < 0)
                    p.Description = "Apple AirPods / Beats 蓝牙音频设备：\n" + FamilyNote;
            }
            // v18.68.11：AirPods Pro 2（Lightning / USB-C）补充 Apple 官方硬件规格，资料页不再只有适配说明
            if (pro2)
            {
                bool usbC = spec.Code == 0x2420;
                AddFact(p, "芯片", "Apple H2 耳机芯片 + Apple U1 超宽带芯片（充电盒内置）");
                AddFact(p, "蓝牙版本", "蓝牙 5.3");
                AddFact(p, "发声单元", "Apple 定制高振幅驱动单元 + 定制高动态范围放大器");
                AddFact(p, "续航与充电", "单次最长 6 小时（空间音频 + 头部追踪 5.5 小时）/ 配合充电盒最长 30 小时；盒内充电 5 分钟约可聆听 1 小时");
                AddFact(p, "单耳重量", "约 5.3 g（每只）");
                AddFact(p, "防护等级", usbC ? "耳机与充电盒 IP54（防尘、抗汗、抗水）" : "耳机与充电盒 IPX4（抗汗、抗水）");
                AddFact(p, "充电盒", usbC
                    ? "MagSafe 充电盒（USB-C，内置扬声器、挂绳孔与 U1 芯片；支持 USB-C / MagSafe / Qi / Apple Watch 充电）"
                    : "MagSafe 充电盒（Lightning 接口，内置扬声器、挂绳孔与 U1 芯片；支持 Lightning / MagSafe / Qi / Apple Watch 充电）");
                AddFact(p, "聆听与降噪", usbC
                    ? "主动降噪 · 自适应音频 · 对话感知 · 个性化音量 · 自适应通透模式 · 个性化空间音频（动态头部追踪）· 自适应均衡"
                    : "主动降噪 · 自适应通透模式 · 个性化空间音频（动态头部追踪）· 自适应均衡");
                AddFact(p, "操控", "力度感应器按压操作（播放/暂停、切歌、切换聆听模式）· 耳机柄触控上下轻扫调节音量");
                p.Summary = usbC
                    ? "蓝牙耳机 · AirPods Pro 2（USB-C）· 主动降噪 · IP54 · 单次 6 小时 / 综合 30 小时"
                    : "蓝牙耳机 · AirPods Pro 2（Lightning）· 主动降噪 · IPX4 · 单次 6 小时 / 综合 30 小时";
                p.Description = "Apple AirPods Pro（第二代，" + (usbC ? "USB-C 充电盒" : "Lightning 充电盒") + "，蓝牙型号代码 0x" + spec.Code.ToString("X4") + "）："
                    + "Apple H2 耳机芯片与 Apple U1 芯片（充电盒），蓝牙 5.3，单耳约 5.3 g；"
                    + (usbC ? "耳机与充电盒 IP54 防尘抗汗抗水；" : "耳机与充电盒 IPX4 抗汗抗水；")
                    + "主动降噪、自适应通透模式、个性化空间音频与自适应均衡，单次聆听最长 6 小时、配合充电盒最长 30 小时（盒内充电 5 分钟约可聆听 1 小时）。\n" + FamilyNote;
                AddSource(p, usbC ? "Apple 官方技术规格 · AirPods Pro 2 (USB-C)" : "Apple 官方技术规格 · AirPods Pro 2",
                    usbC ? "https://support.apple.com/zh-cn/111834" : "https://support.apple.com/zh-cn/111851");
            }
            AddFact(p, "驱动直连控制（降噪 / H2 功能）", "掌外自研 AirPods 直连引擎 zw-airpods-engine.exe（Rust，GUI 子系统无控制台，独立 apple-airpods 插件：识别到 AirPods 后按需下载安装到 plugins\\apple-airpods，不随基础包分发；只安装插件，不自动接管蓝牙）· 首次启用按需从 GitHub 官方发布页下载官方签名 usbip-win2 安装包（约 25 MB）到 D:\\Software\\USBip，安装后自动清理安装包与调试符号 · 按需临时把 USB 蓝牙适配器切到 WinUSB，经 usbip-win2 在本机 127.0.0.1 挂回 Windows 蓝牙栈 · 仅对这副 AirPods 拦截 L2CAP PSM 0x1001 的 Apple AAP 控制通道，其它蓝牙设备与 A2DP / HFP 音频原样透传 · 不安装常驻服务、不依赖 airpods-hci-service · Secure Boot 可保持开启（无需改 BIOS / 无需测试签名）· 接管前会明确提示并确认，停止或退出时自动还原原厂蓝牙驱动，3 次异常看门狗自动恢复");
            AddFact(p, "AAP 协议通道", "L2CAP PSM 0x1001（basic 模式，MTU 1024）· 引擎在 USB/IP 虚拟蓝牙栈中用私有本地 CID 0x7F01 注入 AAP 信令，对目标 AirPods 的 ACL 做 L2CAP 中间人，其余流量透传 · 掌外经命名管道 \\\\.\\pipe\\zw-airpods-v1 收发 JSON 与 AAP 帧；会话初始化 Handshake → Features 0x4D → Subscribe 0x0F + OwnsConnection 0x06");
            AddSource(p, "参考协议工程 AirPods Native for Windows · GitHub（MIT）", "https://github.com/Gumko/airpods-native-win");
            if (pro2)
            {
                // 硬件规格前置，掌外适配/协议说明置后，资料页优先展示型号参数
                List<string> order = new List<string>(new string[] {
                    "型号代码", "发布年份", "芯片", "蓝牙版本", "发声单元", "续航与充电", "单耳重量", "防护等级", "充电盒", "聆听与降噪", "操控",
                    "品牌", "设备类型", "适配驱动", "支持功能", "适配状态", "驱动直连控制（降噪 / H2 功能）", "AAP 协议通道"
                });
                List<DeviceFact> sorted = new List<DeviceFact>();
                for (int o = 0; o < order.Count; o++)
                    for (int i = 0; i < p.Facts.Count; i++)
                        if (p.Facts[i] != null && !sorted.Contains(p.Facts[i]) && string.Equals(p.Facts[i].Label, order[o], StringComparison.OrdinalIgnoreCase))
                            sorted.Add(p.Facts[i]);
                for (int i = 0; i < p.Facts.Count; i++)
                    if (p.Facts[i] != null && !sorted.Contains(p.Facts[i])) sorted.Add(p.Facts[i]);
                p.Facts = sorted;
            }
        }

        private static void AddFact(DeviceProfile p, string label, string value)
        {
            if (p == null || string.IsNullOrEmpty(value)) return;
            for (int i = 0; i < p.Facts.Count; i++)
                if (string.Equals(p.Facts[i].Label, label, StringComparison.OrdinalIgnoreCase))
                {
                    p.Facts[i].Value = value;
                    return;
                }
            p.Facts.Add(new DeviceFact(label, value));
        }

        private static void AddSource(DeviceProfile p, string title, string url)
        {
            if (p == null || string.IsNullOrEmpty(url)) return;
            for (int i = 0; i < p.Sources.Count; i++)
                if (string.Equals(p.Sources[i].Url, url, StringComparison.OrdinalIgnoreCase)) return;
            p.Sources.Add(new DeviceSource(title, url));
        }

        /// <summary>为 Apple 非音频外设（妙控键盘/鼠标/触控板、AirTag、Watch、Pencil）生成内置资料。</summary>
        public static bool TryBuildPeripheralProfile(string name, string category, out DeviceProfile p)
        {
            p = null;
            string low = (name ?? "").ToLowerInvariant();
            string model = ""; string desc = ""; string driver = ""; string status = ""; string year = ""; string conn = ""; string power = "";
            if (low.Contains("magic keyboard") || low.Contains("妙控键盘"))
            {
                model = "Apple Magic Keyboard";
                year = "2015 起（2021/2024 改款）"; conn = "蓝牙 5.1（旧款 4.0）+ USB-C / Lightning 充电";
                power = "内置锂聚合物电池，USB-C/Lightning 充电";
                driver = "蓝牙 HID（Windows 免驱）"; status = "系统免驱 · 蓝牙 HID 电量";
                desc = "Apple 妙控键盘：Windows 下通过标准蓝牙 HID 连接即可打字，无需安装驱动；本软件可按系统蓝牙 HID/兼容引擎显示电量。F1–F12 媒体键在 Windows 下功能受限，需在 macOS 中配置。";
            }
            else if (low.Contains("magic mouse") || low.Contains("妙控鼠标"))
            {
                model = "Apple Magic Mouse";
                year = "2009 起（2021/2024 改款）"; conn = "蓝牙 5.1（旧款 4.0）+ USB-C / Lightning 充电";
                power = "内置锂聚合物电池，USB-C/Lightning 充电";
                driver = "蓝牙 HID（Windows 免驱）"; status = "系统免驱 · 蓝牙 HID 电量";
                desc = "Apple 妙控鼠标：Windows 下作为标准蓝牙鼠标使用（左右键与滚轮滚动可用），无需驱动；本软件可按系统蓝牙 HID/兼容引擎显示电量。多点触控手势在 Windows 下不受支持。";
            }
            else if (low.Contains("magic trackpad") || low.Contains("妙控板"))
            {
                model = "Apple Magic Trackpad";
                year = "2015 起（2021/2024 改款）"; conn = "蓝牙 5.1（旧款 4.0）+ USB-C / Lightning 充电";
                power = "内置锂聚合物电池，USB-C/Lightning 充电";
                driver = "蓝牙 HID（Windows 免驱）"; status = "系统免驱 · 蓝牙 HID 电量";
                desc = "Apple 妙控触控板：Windows 可将其作为蓝牙指针设备使用，但缺少 Boot Camp 精准触控驱动时仅支持基础移动与点击，多点手势与压感受限；电量按蓝牙 HID 读取。";
            }
            else if (low.Contains("airtag"))
            {
                model = "Apple AirTag";
                year = "2021"; conn = "蓝牙 LE + U1 超宽带（UWB）";
                power = "CR2032 可更换纽扣电池，约 1 年";
                driver = "查找网络（需 Apple 设备）"; status = "仅资料 · Windows 不支持配对";
                desc = "Apple AirTag 物品防丢器：通过蓝牙 LE 与 Apple 查找网络定位，Windows 没有官方配对/查找客户端，本软件只能在其广播时被动发现，不显示电量（电池为可更换 CR2032，系统仅报告低电量提示）。";
            }
            else if (low.Contains("apple watch"))
            {
                model = "Apple Watch";
                year = "2015 起"; conn = "蓝牙 + Wi-Fi（需 iPhone 配对）";
                power = "内置不可拆卸锂离子电池，磁吸充电";
                driver = "Watch App（需 iPhone）"; status = "仅资料 · Windows 不支持连接";
                desc = "Apple Watch 只能与 iPhone 配对激活和管理，Windows 无法连接或读取其电量；本软件仅提供型号资料与适配说明。";
            }
            else if (low.Contains("apple pencil"))
            {
                model = "Apple Pencil";
                year = "2015 起（Lightning / USB-C / Pro）"; conn = "蓝牙 + 磁吸配对（仅 iPad）";
                power = "内置锂电池，磁吸或 USB-C 充电";
                driver = "iPadOS 系统驱动"; status = "仅资料 · Windows 不支持配对";
                desc = "Apple Pencil 仅支持 iPad 配对与充电，Windows 无驱动、无法读取电量；本软件仅提供型号资料与适配说明。";
            }
            if (model.Length == 0) return false;

            p = new DeviceProfile();
            p.Key = DeviceProfileStore.CompactKey(name);
            p.Model = string.IsNullOrEmpty(name) ? model : name.Trim();
            p.Brand = "Apple";
            p.Category = string.IsNullOrEmpty(category) ? "Apple 外设" : category;
            p.Summary = p.Category + " · Apple · " + model;
            p.Description = desc;
            p.DriverName = driver;
            p.DriverStatus = status;
            p.DriverUrl = "https://support.apple.com/zh-cn";
            p.DriverSearchUrl = "https://support.apple.com/zh-cn";
            p.Adaptation = true;
            p.AutoCollected = true;
            p.Verified = true;
            AddFact(p, "品牌", "Apple");
            AddFact(p, "产品型号", model);
            AddFact(p, "发布年份", year);
            AddFact(p, "连接方式", conn);
            AddFact(p, "供电方式", power);
            AddFact(p, "适配驱动", driver);
            AddFact(p, "适配状态", status);
            AddSource(p, "Apple 官方支持", "https://support.apple.com/zh-cn");
            return true;
        }
    }

    /// <summary>在后台持续被动监听 Apple 邻近配对广播，并按型号聚合左右耳/充电盒电量。</summary>
    public static class AppleBleReader
    {
        private static readonly object Gate = new object();
        private static readonly Dictionary<ulong, AppleBleDevice> LatestByAddress = new Dictionary<ulong, AppleBleDevice>();
        private static readonly Dictionary<string, AppleBleDevice> Published = new Dictionary<string, AppleBleDevice>();
        private static readonly Dictionary<string, DateTime> LastPublishUtc = new Dictionary<string, DateTime>();
        private static Thread _thread;
        private static ManualResetEvent _stop;
        private static volatile bool _running;
        private static readonly object SuspendGate = new object();
        private static bool _suspendForGatt;
        private static int _activeWatchers;
        public static event Action<AppleBleDevice> Updated;

        // 远处邻居的 AirPods 也会广播；低于该信号强度不参与展示，避免把别人的耳机混进自己的卡片。
        private const double PublishMinRssi = -75.0;
        // 没有 Windows 配对记录、仅靠 BLE 发现新建卡片时，要求设备离电脑更近。
        public const double MinStandaloneRssi = -68.0;
        private const double StaleSeconds = 25.0;
        private const double IncumbentFreshSeconds = 8.0;
        // 原发布地址超过该时长没有再广播，且新地址的盒内/充电状态不同：立即切换，避免拿出耳机后继续显示“在盒内”
        private const double IncumbentSilentSeconds = 3.5;
        private const double HysteresisDb = 6.0;

        public static bool Running { get { return _running; } }

        private static bool IsSuspendedForGatt
        {
            get { lock (SuspendGate) { return _suspendForGatt; } }
        }

        private static void WatcherStarted()
        {
            lock (SuspendGate) { _activeWatchers++; }
        }

        private static void WatcherStopped()
        {
            lock (SuspendGate) { if (_activeWatchers > 0) _activeWatchers--; }
        }

        /// <summary>暂停 Apple 邻近广播扫描，等待当前扫描器真正停止，把蓝牙射频让给 JBL GATT 连接。</summary>
        public static void SuspendForGatt()
        {
            lock (SuspendGate) { _suspendForGatt = true; }
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(1000);
            while (DateTime.UtcNow < deadline)
            {
                lock (SuspendGate) { if (_activeWatchers == 0) return; }
                Thread.Sleep(25);
            }
        }

        public static void ResumeAfterGatt()
        {
            lock (SuspendGate) { _suspendForGatt = false; }
        }

        public static void Start()
        {
            lock (Gate)
            {
                if (_running) return;
                _stop = new ManualResetEvent(false);
                _running = true;
                _thread = new Thread(Loop);
                _thread.IsBackground = true;
                _thread.Name = "AppleBleProximityReader";
                _thread.Start();
            }
        }

        public static void Stop()
        {
            ManualResetEvent s;
            lock (Gate)
            {
                _running = false;
                s = _stop;
            }
            try { if (s != null) s.Set(); } catch { }
        }

        /// <summary>
        /// 重新创建 BLE 广播监听器。兼容引擎 WirelessBattery.exe --list 启动扫描后会抢占/中断系统 BLE 广播通道，
        /// 因此每次外部兼容引擎查询结束后调用一次，确保内置 Apple 驱动的监听器恢复接收。
        /// </summary>
        public static void Restart()
        {
            Thread old;
            ManualResetEvent oldStop;
            ManualResetEvent fresh;
            lock (Gate)
            {
                old = _thread;
                oldStop = _stop;
                _running = false;
                fresh = new ManualResetEvent(false);
                _stop = fresh;
                _running = true;
                _thread = new Thread(Loop);
                _thread.IsBackground = true;
                _thread.Name = "AppleBleProximityReader";
            }
            try { if (oldStop != null) oldStop.Set(); } catch { }
            if (old != null && old != Thread.CurrentThread)
            {
                try { old.Join(1200); } catch { }
            }
            lock (Gate)
            {
                if (_running && _stop == fresh)
                {
                    try { _thread.Start(); } catch { }
                }
            }
        }

        /// <summary>按 AAP 产品 ID 精确取广播（0x2014 Lightning 只匹配 0x1420，0x2024 USB-C 只匹配 0x2420）。</summary>
        public static AppleBleDevice GetLatestForPid(int pid)
        {
            if (pid <= 0) return null;
            lock (Gate)
            {
                DateTime now = DateTime.UtcNow;
                PruneLocked(now);
                AppleBleDevice best = null;
                foreach (KeyValuePair<ulong, AppleBleDevice> kv in LatestByAddress)
                {
                    AppleBleDevice d = kv.Value;
                    if ((now - d.LastSeenUtc).TotalSeconds > StaleSeconds) continue;
                    if (d.AvgRssi < PublishMinRssi) continue;
                    if (AirPodsModels.FromAppleBleCode(d.ModelCode) != pid) continue;
                    if (best == null || d.AvgRssi > best.AvgRssi + 0.001
                        || (Math.Abs(d.AvgRssi - best.AvgRssi) <= 0.001 && d.LastSeenUtc > best.LastSeenUtc)) best = d;
                }
                return best != null ? best.Clone() : null;
            }
        }

        public static AppleBleDevice GetLatestForName(string name)
        {
            if (!AppleBleProtocol.IsAppleAudioName(name)) return null;
            lock (Gate)
            {
                DateTime now = DateTime.UtcNow;
                PruneLocked(now);
                AppleBleDevice best = null;
                foreach (KeyValuePair<ulong, AppleBleDevice> kv in LatestByAddress)
                {
                    AppleBleDevice d = kv.Value;
                    if ((now - d.LastSeenUtc).TotalSeconds > StaleSeconds) continue;
                    if (d.AvgRssi < PublishMinRssi) continue;
                    if (!AppleBleProtocol.MatchesCardModel(name, d.ModelName)) continue;
                    if (best == null || d.AvgRssi > best.AvgRssi + 0.001
                        || (Math.Abs(d.AvgRssi - best.AvgRssi) <= 0.001 && d.LastSeenUtc > best.LastSeenUtc)) best = d;
                }
                return best != null ? best.Clone() : null;
            }
        }

        public static List<AppleBleDevice> Snapshot()
        {
            List<AppleBleDevice> l = new List<AppleBleDevice>();
            DateTime now = DateTime.UtcNow;
            lock (Gate)
            {
                PruneLocked(now);
                foreach (KeyValuePair<ulong, AppleBleDevice> kv in LatestByAddress) l.Add(kv.Value.Clone());
            }
            return l;
        }

        public static void ClearForTest()
        {
            lock (Gate)
            {
                LatestByAddress.Clear();
                Published.Clear();
                LastPublishUtc.Clear();
            }
        }

        public static bool FeedForTest(byte[] manufacturerData, out AppleBleDevice dev)
        {
            return FeedForTest(manufacturerData, 0xAAAAAAAAAAAAUL, -55, out dev);
        }

        public static bool FeedForTest(byte[] manufacturerData, ulong address, int rssi, out AppleBleDevice dev)
        {
            dev = null;
            if (!AppleBleProtocol.TryParse(manufacturerData, out dev)) return false;
            dev.Address = address;
            dev.Rssi = rssi;
            Store(dev);
            return true;
        }

        private static void Store(AppleBleDevice parsed)
        {
            AppleBleDevice toNotify = null;
            bool notify = false;
            lock (Gate)
            {
                DateTime now = DateTime.UtcNow;
                PruneLocked(now);
                int rssi = parsed.Rssi;
                if (rssi == 0) rssi = -55; // 单元测试/自检直接构造时没有 RSSI，按近场处理
                if (parsed.Address == 0) parsed.Address = 0xAAAAAAAA0000UL | (ulong)parsed.ModelCode;

                AppleBleDevice old;
                if (LatestByAddress.TryGetValue(parsed.Address, out old))
                {
                    parsed.FirstSeenUtc = old.FirstSeenUtc;
                    parsed.AvgRssi = old.AvgRssi == 0 ? rssi : old.AvgRssi * 0.65 + rssi * 0.35;
                }
                else
                {
                    parsed.FirstSeenUtc = now;
                    parsed.AvgRssi = rssi;
                }
                parsed.LastSeenUtc = now;
                LatestByAddress[parsed.Address] = parsed;

                string family = AppleBleProtocol.FamilyKey(parsed.ModelName);
                AppleBleDevice best = SelectBestLocked(family, now);
                if (best != null)
                {
                    // 刚收到的广播来自另一地址（如耳机离开充电盒后由耳机自身发射），且状态与旧地址不同；
                    // 旧发射源已经安静一段时间时立即采信刚收到的读数，不再让高 RSSI 的旧“盒内”缓存拖住展示。
                    if (best.Address != parsed.Address && PresenceDiffers(best, parsed)
                        && (now - best.LastSeenUtc).TotalSeconds > IncumbentSilentSeconds
                        && parsed.AvgRssi >= PublishMinRssi)
                        best = parsed;
                    AppleBleDevice last;
                    Published.TryGetValue(family, out last);
                    bool changed = last == null || !SameReading(last, best);
                    DateTime lastPub;
                    bool due = !LastPublishUtc.TryGetValue(family, out lastPub) || (now - lastPub).TotalSeconds >= 2.0;
                    if (changed || due)
                    {
                        Published[family] = best.Clone();
                        LastPublishUtc[family] = now;
                        toNotify = best.Clone();
                        notify = true;
                    }
                }
            }
            if (notify && toNotify != null)
            {
                Action<AppleBleDevice> h = Updated;
                if (h != null) { try { h(toNotify); } catch { } }
            }
        }

        private static bool PresenceDiffers(AppleBleDevice a, AppleBleDevice b)
        {
            if (a == null || b == null) return true;
            return a.LeftInCase != b.LeftInCase || a.RightInCase != b.RightInCase
                || a.LeftCharging != b.LeftCharging || a.RightCharging != b.RightCharging
                || a.CaseCharging != b.CaseCharging || a.Mono != b.Mono;
        }

        private static bool SameReading(AppleBleDevice a, AppleBleDevice b)
        {
            if (a == null || b == null) return false;
            return a.Address == b.Address && a.ModelCode == b.ModelCode
                && a.Left == b.Left && a.Right == b.Right && a.Case == b.Case
                && a.LeftCharging == b.LeftCharging && a.RightCharging == b.RightCharging && a.CaseCharging == b.CaseCharging
                && a.LeftInCase == b.LeftInCase && a.RightInCase == b.RightInCase
                && a.LidOpen == b.LidOpen && a.InCaseCount == b.InCaseCount;
        }

        private static AppleBleDevice SelectBestLocked(string family, DateTime now)
        {
            AppleBleDevice best = null;
            foreach (KeyValuePair<ulong, AppleBleDevice> kv in LatestByAddress)
            {
                AppleBleDevice d = kv.Value;
                if (AppleBleProtocol.FamilyKey(d.ModelName) != family) continue;
                if ((now - d.LastSeenUtc).TotalSeconds > StaleSeconds) continue;
                if (d.AvgRssi < PublishMinRssi) continue;
                if (best == null || d.AvgRssi > best.AvgRssi + 0.001
                    || (Math.Abs(d.AvgRssi - best.AvgRssi) <= 0.001 && d.LastSeenUtc > best.LastSeenUtc)) best = d;
            }
            if (best == null) return null;
            // 当前展示的设备仍在近场时，只有其他地址明显更强（>6dB）才切换，避免同一副耳机的充电盒/耳机地址来回跳。
            AppleBleDevice published;
            if (Published.TryGetValue(family, out published) && published.Address != best.Address)
            {
                AppleBleDevice inc;
                if (LatestByAddress.TryGetValue(published.Address, out inc)
                    && (now - inc.LastSeenUtc).TotalSeconds <= IncumbentFreshSeconds
                    && inc.AvgRssi >= best.AvgRssi - HysteresisDb
                    && !PresenceDiffers(inc, best))
                    return inc;
            }
            return best;
        }

        private static void PruneLocked(DateTime now)
        {
            List<ulong> dead = null;
            foreach (KeyValuePair<ulong, AppleBleDevice> kv in LatestByAddress)
            {
                if ((now - kv.Value.LastSeenUtc).TotalSeconds > StaleSeconds)
                {
                    if (dead == null) dead = new List<ulong>();
                    dead.Add(kv.Key);
                }
            }
            if (dead != null) for (int i = 0; i < dead.Count; i++) LatestByAddress.Remove(dead[i]);
        }

        private static void Loop()
        {
#if WINRT_BLE
            ManualResetEvent stop = _stop;
            while (_running && !stop.WaitOne(0))
            {
                if (IsSuspendedForGatt)
                {
                    stop.WaitOne(80);
                    continue;
                }
                BluetoothLEAdvertisementWatcher watcher = null;
                bool started = false;
                try
                {
                    watcher = new BluetoothLEAdvertisementWatcher();
                    watcher.ScanningMode = BluetoothLEScanningMode.Active;
                    watcher.Received += OnReceived;
                    watcher.Start();
                    WatcherStarted();
                    started = true;
                    DateTime until = DateTime.UtcNow.AddMilliseconds(500);
                    while (_running && !stop.WaitOne(0))
                    {
                        if (IsSuspendedForGatt) break;
                        try { if (watcher.Status == BluetoothLEAdvertisementWatcherStatus.Aborted) break; } catch { break; }
                        if (DateTime.UtcNow >= until) break;
                        if (stop.WaitOne(60)) break;
                    }
                }
                catch { }
                finally
                {
                    try
                    {
                        if (watcher != null)
                        {
                            watcher.Received -= OnReceived;
                            watcher.Stop();
                        }
                    }
                    catch { }
                    if (started) WatcherStopped();
                }
                if (!_running) break;
                if (IsSuspendedForGatt) continue;
                // 每 500ms 采一段广播，再间隔 1.5 秒；拆成 80ms 小块以便 GATT 连接时立即让出射频
                int gapBudget = 0;
                while (_running && !stop.WaitOne(0) && !IsSuspendedForGatt && gapBudget < 1500)
                {
                    Thread.Sleep(80);
                    gapBudget += 80;
                }
            }
#else
            // 无 WinRT 元数据时不做后台扫描；界面按仅资料展示。
#endif
        }

#if WINRT_BLE
        private static void OnReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
        {
            try
            {
                if (args == null) return;
                BluetoothLEAdvertisement adv = args.Advertisement;
                if (adv == null || adv.ManufacturerData == null) return;
                var mds = adv.ManufacturerData;
                for (int i = 0; i < mds.Count; i++)
                {
                    BluetoothLEManufacturerData md = mds[i];
                    if (md == null || md.CompanyId != 0x004C) continue;
                    byte[] data = BufferToBytes(md.Data);
                    AppleBleDevice dev;
                    if (!AppleBleProtocol.TryParse(data, out dev)) continue;
                    dev.Address = args.BluetoothAddress;
                    dev.Rssi = args.RawSignalStrengthInDBm;
                    Store(dev);
                }
            }
            catch { }
        }

        private static byte[] BufferToBytes(IBuffer buffer)
        {
            if (buffer == null) return new byte[0];
            uint len = buffer.Length;
            if (len == 0 || len > 256) return new byte[0];
            byte[] data = new byte[(int)len];
            DataReader r = DataReader.FromBuffer(buffer);
            try { r.ReadBytes(data); }
            finally { r.Dispose(); }
            return data;
        }
#endif
    }
}