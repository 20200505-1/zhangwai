using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace PeripheralBattery
{
    /// <summary>西伯利亚 XIBERIA 型号对应的官方驱动策略。</summary>
    public enum XiberiaDriverPolicy
    {
        Unknown = 0,
        PlugAndPlay = 1,
        XHub = 2,
        LegacyAudioCenter = 3
    }

    /// <summary>一个西伯利亚 XIBERIA 耳机型号：精确到硬件 ID 时才开放型号专属说明与适用驱动。</summary>
    public sealed class XiberiaModel
    {
        public string Id = "";
        public string Name = "";
        public string HardwareIds = "";
        public string[] Aliases = new string[0];
        public XiberiaDriverPolicy Policy;
        public string DriverName = "";
        public string DriverStatus = "";
        public string DriverPageUrl = "";
        public string Capabilities = "";
        public string Description = "";
        public bool Verified;
        public bool Generic;

        public bool RequiresOfficialInstaller
        {
            get { return Policy == XiberiaDriverPolicy.XHub || Policy == XiberiaDriverPolicy.LegacyAudioCenter; }
        }

        public string ShortDriverLabel
        {
            get
            {
                if (Policy == XiberiaDriverPolicy.XHub) return "X HUB 官方驱动";
                if (Policy == XiberiaDriverPolicy.LegacyAudioCenter) return "官方旧版 7.1 驱动";
                if (Policy == XiberiaDriverPolicy.PlugAndPlay) return "Windows USB Audio 免驱";
                return "待确认型号驱动";
            }
        }
    }

    /// <summary>官方 X HUB 安装包自动下载状态快照（供设备设置页跨线程轮询）。</summary>
    public sealed class XiberiaDownloadSnapshot
    {
        public string Status = "idle"; // idle / resolving / downloading / done / failed
        public int ProgressPercent;
        public long BytesReceived;
        public long TotalBytes;
        public string Version = "";
        public string FilePath = "";
        public string Sha256 = "";
        public string Message = "";
        public string Error = "";
        public DateTime UpdatedUtc = DateTime.MinValue;

        public bool IsRunning { get { return Status == "resolving" || Status == "downloading"; } }
        public bool IsDone { get { return Status == "done" && !string.IsNullOrEmpty(FilePath) && File.Exists(FilePath); } }
    }

    /// <summary>
    /// v1.0.3 西伯利亚 XIBERIA 型号目录与官方驱动匹配。
    /// 识别优先级：具体版本名（超竞版 / V2 Pro / 7.1）→ 硬件 VID:PID → 品牌通用条目。
    /// 标准版 K03S（10D6:4801）官方采用 Windows USB Audio 免驱，绝不能错配成需要重启和登录的 X HUB；
    /// 超竞版 / V2 Pro / T10 / K06S 等 X HUB 型号则自动解析官网当期下载链接并只下载、不静默安装。
    /// </summary>
    public static class XiberiaDevices
    {
        public const string OfficialSupportUrl = "https://www.xiberia.net/h-col-105.html";
        public const string OfficialHubPageUrl = "https://www.xiberia.net/h-col-181.html";
        public const string OfficialOtherDriversPageUrl = "https://www.xiberia.net/h-col-172.html";
        public const string OfficialSoundCenterUrl = "https://www.xiberia.net/";
        public const string BrandName = "西伯利亚 XIBERIA";

        private static readonly XiberiaModel[] Models = BuildModels();

        private static XiberiaModel M(string id, string name, string ids, string aliasesCsv,
            XiberiaDriverPolicy policy, string driverName, string driverStatus, string driverPageUrl,
            string capabilities, string description, bool verified, bool generic)
        {
            XiberiaModel m = new XiberiaModel();
            m.Id = id;
            m.Name = name;
            m.HardwareIds = ids ?? "";
            m.Aliases = (aliasesCsv ?? "").Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            m.Policy = policy;
            m.DriverName = driverName;
            m.DriverStatus = driverStatus;
            m.DriverPageUrl = driverPageUrl;
            m.Capabilities = capabilities;
            m.Description = description;
            m.Verified = verified;
            m.Generic = generic;
            return m;
        }

        private static XiberiaModel[] BuildModels()
        {
            List<XiberiaModel> l = new List<XiberiaModel>();
            l.Add(M("k03s-super", "XIBERIA K03S 超竞版", "36F9:F016",
                "k03s超竞版|k03s 超竞版|k03s超竞|k03s 超竞|k03s-超竞版|36f9:f016",
                XiberiaDriverPolicy.XHub,
                "西伯利亚官方驱动 X HUB",
                "官方 X HUB 支持 · 自动匹配并下载官方安装包，不静默安装",
                OfficialHubPageUrl,
                "官方 X HUB：专业级 PEQ 全频段调音、7.1 空间音频、热门游戏预设、音量增益、低音增强、OTA 固件升级（以官方客户端实际识别为准）",
                "XIBERIA K03S 超竞版（USB 有线 / 36F9:F016）需要西伯利亚 X HUB 才能使用专业 PEQ、7.1 空间音频等进阶功能。掌外会从西伯利亚官网解析当期安装包并在后台下载到本机，下载完成后由你确认运行安装；不会静默安装系统驱动，也不会把标准版 K03S 错配到 X HUB。日常播放音量、静音、麦克风增益/静音与默认设备切换可直接在本页完成。",
                true, false));
            l.Add(M("k03s-v2pro", "XIBERIA K03S V2 Pro", "",
                "k03s v2 pro|k03s v2pro|k03s v2|k03s-v2-pro|k03s二代pro",
                XiberiaDriverPolicy.XHub,
                "西伯利亚官方驱动 X HUB",
                "官方 X HUB 支持 · 自动匹配并下载官方安装包，不静默安装",
                OfficialHubPageUrl,
                "官方 X HUB：专业级 PEQ 全频段调音、7.1 空间音频、热门游戏预设、音量增益、低音增强、OTA 固件升级（以官方客户端实际识别为准）",
                "XIBERIA K03S V2 Pro 属于官方 X HUB 支持型号，需要使用官方 X HUB 配置 PEQ、7.1 空间音频、游戏预设与固件。掌外自动解析并下载官方安装包，不静默安装；播放音量/静音、麦克风增益/静音与默认音频设备可在本页直接用 Windows 核心音频控制。",
                false, false));
            l.Add(M("k03s-wireless71", "XIBERIA K03S 无线版 7.1", "",
                "k03s无线版 7.1|k03s 无线版 7.1|k03s无线版7.1|k03s无线 7.1|k03s wireless 7.1|k03s 7.1|k03s-7.1",
                XiberiaDriverPolicy.LegacyAudioCenter,
                "XIBERIA USB Gaming Headset 驱动（旧版 7.1）",
                "官方旧版 7.1 客户端 · 从官方「其他驱动下载」页面获取，不套用 X HUB",
                OfficialOtherDriversPageUrl,
                "官方旧版 7.1 客户端（虚拟 7.1 / 音效）；Windows 基础播放与录音控制仍可用",
                "XIBERIA K03S 无线版 7.1 对应的是西伯利亚早期 USB Gaming Headset 7.1 驱动，不等同于新款 X HUB 型号。官方把该安装包列在「其他驱动下载」页面；由于旧安装包可能随官网更新或下架，掌外不强推自动安装，提供官方页面直达。若你的实际耳机是标准版、超竞版或 V2 Pro，请按识别出的型号选择对应驱动，避免装错。",
                false, false));
            l.Add(M("k03s-standard", "XIBERIA K03S", "10D6:4801",
                "xiberia k03s|西伯利亚 k03s|西伯利亚k03s|10d6:4801",
                XiberiaDriverPolicy.PlugAndPlay,
                "Windows USB Audio（官方免驱）",
                "2.4G 接收器已识别 · 不支持电量回传 · 播放/麦克风可直接控制",
                OfficialSupportUrl,
                "Windows 播放音量 / 静音 · 麦克风增益 / 静音 · 默认播放与录音设备切换 · 打开系统声音设置 · 电量需在耳机端查看（双击麦克风键语音播报）",
                "已识别为 XIBERIA K03S 的 2.4G 无线接收器（VID 10D6 / PID 4801，Actions HID，接口 FF90:0001）。这只接收器的硬件 HID 通道没有可读的电量回传：本机已实测 0x55 厂商报告的 55 65 01、55 65 00 00、55 10 01 / 10 09 等只读查询、同一句柄异步写入以及 HID 控制传输，均未收到任何电量输入报告，只有默认状态帧 80 BB 00 01 01 或命令回显。官方西伯利亚网页驱动把 K03S 的电量显示设为隐藏，官方 X HUB 只支持 36F9 接收器；开源电池工具 BatteryHub 维护者同样确认 10D6:4801 接收器没有可读电量通道。因此 2.4G 连接时电脑端无法读取真实电量，这不是掌外漏读，也不能显示猜测值。查看电量请以耳机端为准：官方说明可双击麦克风键语音播报电量；如耳机同时支持并已通过蓝牙连接 Windows，系统蓝牙设置里也会显示电量。播放音量 / 静音、麦克风增益 / 静音及默认播放/录音设备切换仍可直接在本页控制。",
                true, false));
            l.Add(M("k03s-g19", "XIBERIA K03S G19 联名版", "",
                "k03s g19|k03s-g19|g19联名|k03s g19版",
                XiberiaDriverPolicy.XHub,
                "西伯利亚官方驱动 X HUB",
                "按官方 X HUB 支持型号处理 · 自动匹配官方安装包",
                OfficialHubPageUrl,
                "官方 X HUB 功能以客户端实际识别为准；Windows 基础音频控制可用",
                "已识别为 XIBERIA K03S G19 联名版。该版本需以官方 X HUB 的实际识别结果为准；掌外提供官方安装包自动下载入口，不伪造 PEQ / 7.1 写入状态。",
                false, false));
            l.Add(M("k03-wired2", "XIBERIA K03 有线二代", "",
                "k03有线二代|k03 有线二代|k03有线版二代|k03 wired 2",
                XiberiaDriverPolicy.XHub,
                "西伯利亚官方驱动 X HUB",
                "官方 X HUB 支持 · 自动匹配并下载官方安装包，不静默安装",
                OfficialHubPageUrl,
                "官方 X HUB 功能以客户端实际识别为准；Windows 基础音频控制可用",
                "XIBERIA K03 有线二代属于官方 X HUB 支持型号，可使用官方客户端配置进阶音效。掌外自动下载官方安装包，并由 Windows 核心音频直接控制播放音量、静音、麦克风增益与默认设备。",
                false, false));
            l.Add(M("k06s", "XIBERIA K06S", "",
                "xiberia k06s|西伯利亚 k06s|西伯利亚k06s|k06s",
                XiberiaDriverPolicy.XHub,
                "西伯利亚官方驱动 X HUB",
                "官方 X HUB 支持 · 自动匹配并下载官方安装包，不静默安装",
                OfficialHubPageUrl,
                "官方 X HUB 功能以客户端实际识别为准；Windows 基础音频控制可用",
                "XIBERIA K06S 属于官方 X HUB 支持型号，进阶音效通过官方客户端配置；掌外负责识别型号、自动下载官方安装包，并提供可直接回读的 Windows 播放/麦克风控制。",
                false, false));
            l.Add(M("t10", "XIBERIA T10 系列", "",
                "xiberia t10|西伯利亚 t10|西伯利亚t10",
                XiberiaDriverPolicy.XHub,
                "西伯利亚官方驱动 X HUB",
                "官方 X HUB 支持 · 自动匹配并下载官方安装包，不静默安装",
                OfficialHubPageUrl,
                "官方 X HUB 功能以客户端实际识别为准；Windows 基础音频控制可用",
                "XIBERIA T10 系列属于官方 X HUB 支持型号。掌外自动下载官方安装包，日常播放音量、静音、麦克风增益/静音与默认设备切换可直接在本页控制。",
                false, false));
            l.Add(M("t7", "XIBERIA T7 系列", "",
                "xiberia t7|西伯利亚 t7|西伯利亚t7",
                XiberiaDriverPolicy.XHub,
                "西伯利亚官方驱动 X HUB",
                "官方 X HUB 支持 · 自动匹配并下载官方安装包，不静默安装",
                OfficialHubPageUrl,
                "官方 X HUB 功能以客户端实际识别为准；Windows 基础音频控制可用",
                "XIBERIA T7 / T7 GT 系列属于官方 X HUB 支持型号。掌外自动下载官方安装包，并提供 Windows 标准播放/录音控制。",
                false, false));
            l.Add(M("s21", "XIBERIA S21 无线智充版", "",
                "xiberia s21|西伯利亚 s21|西伯利亚s21|s21无线智充版|s21 无线智充版|s21无线版",
                XiberiaDriverPolicy.XHub,
                "西伯利亚官方驱动 X HUB",
                "官方 X HUB 支持 · 自动匹配并下载官方安装包，不静默安装",
                OfficialHubPageUrl,
                "官方 X HUB 功能以客户端实际识别为准；Windows 基础音频控制可用",
                "XIBERIA S21 无线智充版属于官方 X HUB 支持型号。进阶音效通过官方客户端配置；掌外提供官方安装包自动下载以及 Windows 标准播放/录音控制。",
                false, false));
            l.Add(M("w30", "XIBERIA W30", "",
                "xiberia w30|西伯利亚 w30|西伯利亚w30",
                XiberiaDriverPolicy.XHub,
                "西伯利亚官方驱动 X HUB",
                "官方 X HUB 支持 · 自动匹配并下载官方安装包，不静默安装",
                OfficialHubPageUrl,
                "官方 X HUB 功能以客户端实际识别为准；Windows 基础音频控制可用",
                "XIBERIA W30 属于官方 X HUB 支持型号。掌外自动下载官方安装包，并提供 Windows 标准播放/录音控制。",
                false, false));
            l.Add(M("generic", "XIBERIA 西伯利亚耳机", "",
                "xiberia|西伯利亚",
                XiberiaDriverPolicy.Unknown,
                "请按具体型号选择官方驱动",
                "已识别品牌，但暂未确认具体型号版本；请查看机身型号或官方驱动页",
                OfficialSupportUrl,
                "Windows 播放音量 / 静音 · 麦克风增益 / 静音 · 默认音频设备切换",
                "已识别为西伯利亚 XIBERIA USB 音频设备，但设备名称中没有可确认的型号版本。掌外不会猜型号或强装不适用的驱动，请对照包装/机身标签或官方驱动页确认是标准版、7.1、超竞版还是 V2 Pro。无论哪种版本，当前设备的 Windows 播放音量/静音、麦克风增益/静音与默认设备切换都可以在本页直接控制。",
                false, true));
            return l.ToArray();
        }

        private static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = char.ToLowerInvariant(s[i]);
                if (char.IsLetterOrDigit(c) || c == ':' || c == '-') sb.Append(c);
            }
            return sb.ToString();
        }

        public static bool IsXiberiaName(string name)
        {
            string n = Norm(name);
            return n.Length > 0 && (n.Contains("xiberia") || n.Contains("西伯利亚"));
        }

        public static bool IsXiberiaDevice(DeviceState d)
        {
            if (d == null) return false;
            if (d.Kind != DeviceKind.Headset && d.Kind != DeviceKind.Speaker) return false;
            // 未知具体型号的西伯利亚设备也进入设置页：至少可使用 Windows 播放/录音控制并查看官方入口
            return Identify(d.Name, d.VidPid) != null;
        }

        public static bool IsKnownHardwareId(string vidPid)
        {
            return FindById(vidPid) != null || IsXiberiaVendorId(vidPid);
        }

        /// <summary>
        /// 西伯利亚自有 USB 厂商号 36F9（X HUB 固件包 SAMSfpu_36F9xxxx.dat 可佐证）。
        /// 未收录的具体 PID 仍归为西伯利亚品牌设备，由插件按品牌通用能力控制，绝不误认成别家或强配错误型号。
        /// </summary>
        public static bool IsXiberiaVendorId(string vidPid)
        {
            string id = (vidPid ?? "").Trim().Replace('-', ':').ToUpperInvariant();
            if (id.Length != 9 || id[4] != ':') return false;
            for (int i = 0; i < id.Length; i++)
                if (i != 4 && !Uri.IsHexDigit(id[i])) return false;
            return id.StartsWith("36F9:", StringComparison.OrdinalIgnoreCase);
        }

        private static XiberiaModel FindById(string vidPid)
        {
            string id = (vidPid ?? "").Trim().Replace('-', ':').ToUpperInvariant();
            if (id.Length == 0) return null;
            for (int i = 0; i < Models.Length; i++)
            {
                XiberiaModel m = Models[i];
                if (string.IsNullOrEmpty(m.HardwareIds)) continue;
                string[] ids = m.HardwareIds.Split(',');
                for (int k = 0; k < ids.Length; k++)
                    if (string.Equals(ids[k].Trim(), id, StringComparison.OrdinalIgnoreCase)) return m;
            }
            return null;
        }

        public static XiberiaModel Identify(string name, string vidPid)
        {
            string n = Norm(name);
            // 先按具体版本名匹配（超竞版 / V2 Pro / 无线 7.1 等），避免被通用「k03s」抢走；
            // 但标准版的通用别名「xiberia k03s」让位给硬件 ID：超竞版实际枚举名有时仍叫 XIBERIA K03S，
            // 必须凭 36F9:F016 判定为超竞版，不能误判成标准版。
            for (int i = 0; i < Models.Length; i++)
            {
                XiberiaModel m = Models[i];
                if (m.Generic) continue;
                if (m.Id == "k03s-standard") continue;
                for (int k = 0; k < m.Aliases.Length; k++)
                {
                    string a = Norm(m.Aliases[k]);
                    if (a.Length >= 4 && n.Contains(a)) return m;
                }
            }
            XiberiaModel byId = FindById(vidPid);
            if (byId != null) return byId;
            // 西伯利亚自有 36F9 厂商号的未知 PID：归入品牌通用设备，不猜成标准版或某个具体型号
            if (IsXiberiaVendorId(vidPid))
            {
                for (int i = 0; i < Models.Length; i++)
                    if (Models[i].Generic) return Models[i];
            }
            // 硬件 ID 未知时，再按标准版 K03S 的名称别名匹配
            for (int i = 0; i < Models.Length; i++)
            {
                XiberiaModel m = Models[i];
                if (m.Id != "k03s-standard") continue;
                for (int k = 0; k < m.Aliases.Length; k++)
                {
                    string a = Norm(m.Aliases[k]);
                    if (a.Length >= 4 && n.Contains(a)) return m;
                }
            }
            bool brand = n.Contains("xiberia") || n.Contains("西伯利亚");
            if (!brand) return null;
            for (int i = 0; i < Models.Length; i++)
                if (Models[i].Generic) return Models[i];
            return null;
        }

        /// <summary>设备卡片/资料页展示用型号名：精确命中时统一为规范型号名，否则保留系统原名称。</summary>
        public static string DisplayName(string originalName, string vidPid)
        {
            XiberiaModel m = Identify(originalName, vidPid);
            if (m == null || m.Generic) return (originalName ?? "").Trim();
            return m.Name;
        }

        /// <summary>卡片上的一行状态：明确区分官方免驱版与 X HUB 生态型号，不伪造电量。</summary>
        public static string CardNote(string name, string vidPid, string fallback)
        {
            XiberiaModel m = Identify(name, vidPid);
            if (m == null) return fallback ?? "";
            if (m.Generic) return "西伯利亚 XIBERIA · 支持音量 / 麦克风控制";
            if (m.Id == "k03s-standard") return "2.4G 接收器不支持电量回传 · 音量/麦克风可控制";
            if (m.Policy == XiberiaDriverPolicy.XHub) return "X HUB 型号 · 支持系统音量 / 麦克风控制";
            if (m.Policy == XiberiaDriverPolicy.LegacyAudioCenter) return "旧版 7.1 型号 · 支持系统音量 / 麦克风控制";
            return fallback ?? "";
        }

        /// <summary>从 usbaudio:vid:pid:hash 键提取硬件 ID，供后台适配线程使用。</summary>
        public static string VidPidFromKey(string key)
        {
            if (string.IsNullOrEmpty(key) || !key.StartsWith("usbaudio:", StringComparison.OrdinalIgnoreCase)) return "";
            string[] parts = key.Split(':');
            if (parts.Length < 3) return "";
            string vid = parts[1].Trim().ToUpperInvariant();
            string pid = parts[2].Trim().ToUpperInvariant();
            if (vid.Length != 4 || pid.Length != 4) return "";
            for (int i = 0; i < vid.Length; i++) if (!Uri.IsHexDigit(vid[i])) return "";
            for (int i = 0; i < pid.Length; i++) if (!Uri.IsHexDigit(pid[i])) return "";
            return vid + ":" + pid;
        }

        private static void SetFact(DeviceProfile p, string label, string value)
        {
            if (p == null || string.IsNullOrEmpty(label)) return;
            if (p.Facts == null) p.Facts = new List<DeviceFact>();
            for (int i = 0; i < p.Facts.Count; i++)
            {
                if (p.Facts[i] != null && string.Equals(p.Facts[i].Label, label, StringComparison.OrdinalIgnoreCase))
                {
                    p.Facts[i] = new DeviceFact(label, value ?? "");
                    return;
                }
            }
            p.Facts.Add(new DeviceFact(label, value ?? ""));
        }

        private static void AddSource(DeviceProfile p, string title, string url)
        {
            if (p == null || string.IsNullOrEmpty(url)) return;
            if (p.Sources == null) p.Sources = new List<DeviceSource>();
            for (int i = 0; i < p.Sources.Count; i++)
                if (p.Sources[i] != null && string.Equals(p.Sources[i].Url, url, StringComparison.OrdinalIgnoreCase)) return;
            p.Sources.Add(new DeviceSource(title, url));
        }

        /// <summary>
        /// 将设备资料改写为权威的 XIBERIA 型号资料（覆盖网页检索给出的错误容量/泛化型号）。
        /// 只有西伯利亚设备或精确已知硬件 ID 才会改写，其它品牌原样返回。
        /// </summary>
        public static DeviceProfile EnrichProfile(DeviceProfile p, string name, string vidPid)
        {
            if (p == null) return null;
            XiberiaModel m = Identify(name, vidPid);
            if (m == null) return p;
            string rawName = (name ?? "").Trim();
            string category = string.IsNullOrEmpty(p.Category) ? "USB / 2.4G 耳机" : p.Category;
            p.Brand = BrandName;
            p.Model = m.Generic ? (rawName.Length > 0 ? rawName : m.Name) : m.Name;
            p.Category = category;
            p.Summary = category + " · " + p.Model + " · " + m.ShortDriverLabel;
            p.Description = m.Description;
            p.Adaptation = true;
            p.AutoCollected = false;
            p.Verified = m.Verified;
            p.UpdatedUtc = DateTime.UtcNow.ToString("o");
            p.DriverName = m.DriverName;
            p.DriverStatus = m.DriverStatus;
            p.DriverUrl = m.DriverPageUrl;
            p.DriverSearchUrl = string.Equals(m.DriverPageUrl, OfficialSupportUrl, StringComparison.OrdinalIgnoreCase)
                ? OfficialHubPageUrl : OfficialSupportUrl;

            // 清掉网页猜测出的容量等事实，只保留可核对的信息
            p.Facts = new List<DeviceFact>();
            SetFact(p, "品牌", BrandName);
            SetFact(p, "型号", p.Model);
            SetFact(p, "设备类型", category);
            string id = string.IsNullOrEmpty(vidPid) ? "" : vidPid.Trim();
            if (!string.IsNullOrEmpty(id)) SetFact(p, "硬件 ID", id);
            else if (!string.IsNullOrEmpty(m.HardwareIds)) SetFact(p, "官方匹配硬件 ID", m.HardwareIds);
            SetFact(p, "适配驱动", m.DriverName);
            SetFact(p, "适配状态", m.DriverStatus);
            SetFact(p, "支持功能", m.Capabilities);
            if (m.Id == "k03s-standard") SetFact(p, "电量", "该 2.4G 接收器硬件无电量回传通道（非漏读，不可显示百分比）；请在耳机端双击麦克风键语音播报，或连接蓝牙后在 Windows 蓝牙设置查看");

            p.Sources = new List<DeviceSource>();
            AddSource(p, "西伯利亚 XIBERIA 官方服务与驱动页", OfficialSupportUrl);
            if (!string.IsNullOrEmpty(m.DriverPageUrl) && !string.Equals(m.DriverPageUrl, OfficialSupportUrl, StringComparison.OrdinalIgnoreCase))
                AddSource(p, m.ShortDriverLabel + " · 官方页面", m.DriverPageUrl);
            if (m.Policy == XiberiaDriverPolicy.Unknown)
                AddSource(p, "官方其他型号驱动下载", OfficialOtherDriversPageUrl);
            return p;
        }

        // ───────────────────────── 官方 X HUB 链接解析 / 校验 / 下载 ─────────────────────────

        public static string DriverCacheDir
        {
            get
            {
                string dir = Path.Combine(Path.Combine(AppPaths.DataDir, "drivers"), "xiberia");
                try { Directory.CreateDirectory(dir); } catch { }
                return dir;
            }
        }

        /// <summary>从官网 HTML 中解析当期 X HUB 安装包地址与版本号（只接受 files.xiberia.net 官方 HTTPS 链接）。</summary>
        public static string ResolveXHubDownloadUrlFromHtml(string html, out string version, out string error)
        {
            version = "";
            error = "";
            if (string.IsNullOrEmpty(html)) { error = "官方页面内容为空"; return ""; }
            string text = WebUtility.HtmlDecode(html).Replace("\\/", "/");
            Match vm = Regex.Match(text, @"版本号\s*[:：]\s*([vV]?\d+(?:\.\d+){1,4})");
            if (vm.Success) version = vm.Groups[1].Value.TrimStart('v', 'V');
            Match urlm = Regex.Match(text,
                @"https://files\.xiberia\.net(?::\d+)?/d/data/alist-share/XIBERIA(?:\+|%20| )X(?:\+|%20| )HUB/[^""'<>\\\s]+?\.exe(?:\?[^""'<>\\\s]*)?",
                RegexOptions.IgnoreCase);
            if (!urlm.Success)
            {
                error = "官方页面中未找到 X HUB 安装包链接（页面结构可能已调整）";
                return "";
            }
            string url = urlm.Value.Replace("&amp;", "&");
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri))
            {
                error = "解析出的 X HUB 安装包链接格式无效";
                return "";
            }
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(uri.Host, "files.xiberia.net", StringComparison.OrdinalIgnoreCase)
                || uri.AbsolutePath.IndexOf("/d/data/alist-share/XIBERIA", StringComparison.OrdinalIgnoreCase) < 0)
            {
                error = "解析出的安装包不是西伯利亚官方文件域名，已拒绝下载";
                return "";
            }
            if (version.Length == 0)
            {
                Match fm = Regex.Match(url, @"Setup[^/]*?v(\d+(?:\.\d+){1,4})", RegexOptions.IgnoreCase);
                if (fm.Success) version = fm.Groups[1].Value;
            }
            return url;
        }

        public static string ResolveXHubDownloadLatest(out string version, out string error)
        {
            version = "";
            error = "";
            string html = "";
            try
            {
                PrepareTls();
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(OfficialHubPageUrl);
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) ZhangwaiHub/1.0";
                req.Timeout = 12000;
                req.ReadWriteTimeout = 12000;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (WebResponse resp = req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (StreamReader r = new StreamReader(s, Encoding.UTF8, true))
                    html = r.ReadToEnd();
            }
            catch (Exception ex)
            {
                error = "读取西伯利亚官方驱动页失败：" + ex.Message;
                return "";
            }
            return ResolveXHubDownloadUrlFromHtml(html, out version, out error);
        }

        /// <summary>.NET Framework 4.x 默认可能没有启用 TLS 1.2；官方站点与文件域名均要求 TLS 1.2。</summary>
        private static void PrepareTls()
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)(ServicePointManager.SecurityProtocol | (SecurityProtocolType)3072); } catch { }
            try { ServicePointManager.Expect100Continue = false; } catch { }
        }

        /// <summary>校验官方安装包：PE 文件 + XIBERIA HUB 产品信息，防止把错误页面/损坏文件当驱动运行。</summary>
        public static bool ValidateXHubInstaller(string path, out string version, out string error)
        {
            version = "";
            error = "";
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) { error = "安装包文件不存在"; return false; }
                FileInfo fi = new FileInfo(path);
                if (fi.Length < 20L * 1024 * 1024) { error = "安装包体积异常（小于 20 MB）"; return false; }
                using (FileStream fs = File.OpenRead(path))
                {
                    int b0 = fs.ReadByte(), b1 = fs.ReadByte();
                    if (b0 != 'M' || b1 != 'Z') { error = "下载内容不是 Windows 可执行安装包"; return false; }
                }
                FileVersionInfo vi = FileVersionInfo.GetVersionInfo(path);
                string product = (vi.ProductName ?? "") + " " + (vi.FileDescription ?? "");
                string company = vi.CompanyName ?? "";
                if (product.IndexOf("XIBERIA HUB", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    error = "安装包产品信息不是 XIBERIA HUB";
                    return false;
                }
                if (company.IndexOf("德声", StringComparison.Ordinal) < 0
                    && company.IndexOf("XIBERIA", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    error = "安装包发行商不是东莞市德声实业有限公司 / XIBERIA";
                    return false;
                }
                version = (vi.FileVersion ?? "").Trim();
                if (version.Length == 0) version = (vi.ProductVersion ?? "").Trim();
                return true;
            }
            catch (Exception ex)
            {
                error = "校验安装包失败：" + ex.Message;
                return false;
            }
        }

        public static bool FindCachedXHubInstaller(out string path, out string version)
        {
            path = "";
            version = "";
            try
            {
                string dir = DriverCacheDir;
                if (!Directory.Exists(dir)) return false;
                string[] files = Directory.GetFiles(dir, "XIBERIA_HUB_Setup_*.exe");
                DateTime newest = DateTime.MinValue;
                for (int i = 0; i < files.Length; i++)
                {
                    string ver, err;
                    if (!ValidateXHubInstaller(files[i], out ver, out err)) continue;
                    DateTime t = File.GetLastWriteTimeUtc(files[i]);
                    if (t > newest) { newest = t; path = files[i]; version = ver; }
                }
            }
            catch { }
            return !string.IsNullOrEmpty(path);
        }

        private static readonly object DownloadGate = new object();
        private static XiberiaDownloadSnapshot _download = new XiberiaDownloadSnapshot();
        private static DateTime _lastFailureUtc = DateTime.MinValue;

        public static XiberiaDownloadSnapshot GetDownloadSnapshot()
        {
            lock (DownloadGate)
            {
                XiberiaDownloadSnapshot s = new XiberiaDownloadSnapshot();
                s.Status = _download.Status; s.ProgressPercent = _download.ProgressPercent;
                s.BytesReceived = _download.BytesReceived; s.TotalBytes = _download.TotalBytes;
                s.Version = _download.Version; s.FilePath = _download.FilePath; s.Sha256 = _download.Sha256;
                s.Message = _download.Message; s.Error = _download.Error; s.UpdatedUtc = _download.UpdatedUtc;
                return s;
            }
        }

        private static void SetDownloadState(string status, long recv, long total, string version, string path, string sha, string message, string error)
        {
            lock (DownloadGate)
            {
                _download.Status = status;
                _download.BytesReceived = recv;
                _download.TotalBytes = total;
                _download.ProgressPercent = total > 0 ? (int)Math.Max(0, Math.Min(100, recv * 100L / total)) : (status == "done" ? 100 : 0);
                _download.Version = version ?? "";
                _download.FilePath = path ?? "";
                _download.Sha256 = sha ?? "";
                _download.Message = message ?? "";
                _download.Error = error ?? "";
                _download.UpdatedUtc = DateTime.UtcNow;
            }
        }

        private static void LogDownload(Action<string> log, string line)
        {
            if (log == null || string.IsNullOrEmpty(line)) return;
            try { log(line); } catch { }
        }

        /// <summary>
        /// 后台解析并下载官方 X HUB 安装包。只下载到 data\drivers\xiberia，不执行、不静默安装。
        /// force=false 时成功后直接复用；失败后 2 分钟内不重复请求官网。
        /// </summary>
        public static void StartXHubDownloadAsync(bool force, Action<string> log)
        {
            lock (DownloadGate)
            {
                if (_download.IsRunning) return;
                if (!force && _download.Status == "done" && File.Exists(_download.FilePath)) return;
                if (!force && _lastFailureUtc > DateTime.MinValue && (DateTime.UtcNow - _lastFailureUtc).TotalSeconds < 120) return;
                _download.Status = "resolving";
                _download.ProgressPercent = 0;
                _download.Error = "";
                _download.Message = "正在解析西伯利亚官网当期的 X HUB 下载地址…";
                _download.UpdatedUtc = DateTime.UtcNow;
            }
            ThreadPool.QueueUserWorkItem(delegate { DownloadWorker(log); });
        }

        private static void DownloadWorker(Action<string> log)
        {
            try
            {
                string version, err;
                string url = ResolveXHubDownloadLatest(out version, out err);
                if (string.IsNullOrEmpty(url))
                {
                    // 官网临时不可达时，回退到本机已校验过的官方安装包
                    string cachedPath, cachedVer;
                    if (FindCachedXHubInstaller(out cachedPath, out cachedVer))
                    {
                        string shaCached = ComputeSha256(cachedPath);
                        SetDownloadState("done", new FileInfo(cachedPath).Length, new FileInfo(cachedPath).Length, cachedVer, cachedPath, shaCached,
                            "官网暂不可达，已复用本机已校验的官方 X HUB 安装包（" + cachedVer + "）", "");
                        LogDownload(log, "xiberia driver: latest page unavailable, reuse cached " + cachedVer);
                        return;
                    }
                    lock (DownloadGate) _lastFailureUtc = DateTime.UtcNow;
                    SetDownloadState("failed", 0, 0, "", "", "", "官方驱动自动下载失败", err);
                    LogDownload(log, "xiberia driver resolve failed: " + err);
                    return;
                }
                string safeVer = Regex.Replace(string.IsNullOrEmpty(version) ? "latest" : version, @"[^0-9A-Za-z\.\-_]", "");
                string dir = DriverCacheDir;
                string finalPath = Path.Combine(dir, "XIBERIA_HUB_Setup_" + safeVer + ".exe");
                string cachedVer2, cachedErr2;
                if (File.Exists(finalPath) && ValidateXHubInstaller(finalPath, out cachedVer2, out cachedErr2))
                {
                    string sha2 = ComputeSha256(finalPath);
                    long len2 = new FileInfo(finalPath).Length;
                    SetDownloadState("done", len2, len2, cachedVer2, finalPath, sha2,
                        "官方 X HUB " + cachedVer2 + " 已就绪（来自本机缓存）", "");
                    LogDownload(log, "xiberia driver: already cached " + cachedVer2);
                    return;
                }
                string part = Path.Combine(dir, "XIBERIA_HUB_Setup_" + safeVer + ".part");
                try { if (File.Exists(part)) File.Delete(part); } catch { }
                long total = 0;
                PrepareTls();
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) ZhangwaiHub/1.0";
                req.Timeout = 30000;
                req.ReadWriteTimeout = 60000;
                req.AllowReadStreamBuffering = false;
                using (WebResponse resp = req.GetResponse())
                {
                    total = resp.ContentLength;
                    if (total > 0 && total < 20L * 1024 * 1024)
                    {
                        lock (DownloadGate) _lastFailureUtc = DateTime.UtcNow;
                        SetDownloadState("failed", 0, total, version, "", "", "官方驱动下载失败", "官方安装包响应体积异常，已取消下载");
                        return;
                    }
                    SetDownloadState("downloading", 0, total, version, "", "", "正在从西伯利亚官网下载 X HUB " + version + "…", "");
                    LogDownload(log, "xiberia driver: downloading X HUB " + version + " (" + total + " bytes)");
                    using (Stream input = resp.GetResponseStream())
                    using (FileStream fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[65536];
                        long received = 0;
                        int lastTick = Environment.TickCount;
                        int n;
                        while ((n = input.Read(buf, 0, buf.Length)) > 0)
                        {
                            fs.Write(buf, 0, n);
                            received += n;
                            if (unchecked(Environment.TickCount - lastTick) >= 250)
                            {
                                lastTick = Environment.TickCount;
                                SetDownloadState("downloading", received, total, version, "", "", "正在从西伯利亚官网下载 X HUB " + version + "…", "");
                            }
                        }
                        fs.Flush();
                        long got = fs.Length;
                        SetDownloadState("downloading", got, total, version, "", "", "下载完成，正在校验官方安装包…", "");
                    }
                }
                string v2, e2;
                if (!ValidateXHubInstaller(part, out v2, out e2))
                {
                    try { File.Delete(part); } catch { }
                    lock (DownloadGate) _lastFailureUtc = DateTime.UtcNow;
                    SetDownloadState("failed", 0, total, version, "", "", "官方 X HUB 下载校验失败", e2);
                    LogDownload(log, "xiberia driver validation failed: " + e2);
                    return;
                }
                if (File.Exists(finalPath)) { try { File.Delete(finalPath); } catch { } }
                File.Move(part, finalPath);
                string shaFinal = ComputeSha256(finalPath);
                long len = new FileInfo(finalPath).Length;
                SetDownloadState("done", len, len, string.IsNullOrEmpty(v2) ? version : v2, finalPath, shaFinal,
                    "官方 X HUB " + (string.IsNullOrEmpty(v2) ? version : v2) + " 已下载并通过校验；请点击“运行官方安装程序”完成安装", "");
                lock (DownloadGate) _lastFailureUtc = DateTime.MinValue;
                LogDownload(log, "xiberia driver: downloaded and verified X HUB " + (string.IsNullOrEmpty(v2) ? version : v2) + " sha256=" + shaFinal);
            }
            catch (Exception ex)
            {
                lock (DownloadGate) _lastFailureUtc = DateTime.UtcNow;
                SetDownloadState("failed", 0, 0, "", "", "", "官方 X HUB 自动下载失败：" + ex.Message, ex.Message);
                LogDownload(log, "xiberia driver download exception: " + ex.Message);
            }
        }

        private static string ComputeSha256(string path)
        {
            try
            {
                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = File.OpenRead(path))
                    return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
            }
            catch { return ""; }
        }
    }
}
