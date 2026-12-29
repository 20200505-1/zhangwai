using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PeripheralBattery
{
    /// <summary>品牌官方入口条目：只提供官网 / 网页驱动 / 支持页链接，不自动下载或安装第三方程序。</summary>
    public sealed class BrandPortalEntry
    {
        public string Brand = "";
        public string[] Aliases = new string[0];
        public string Name = "";
        public string Url = "";
        public string Features = "";
        public bool WebApp;
    }

    /// <summary>兼容目录条目：来自 BatteryHub / HeadsetControl 公开支持列表的型号或硬件 ID。</summary>
    public sealed class CompatModelEntry
    {
        public string Source = "";
        public string Kind = "";
        public string Name = "";
        public string Features = "";
        public string Url = "";
        public List<string> HardwareIds = new List<string>();
        public bool ExactId;
    }

    public sealed class CompatLookupResult
    {
        public List<CompatModelEntry> Entries = new List<CompatModelEntry>();

        public bool HasAny { get { return Entries.Count > 0; } }

        public bool HasBatteryHub
        {
            get
            {
                for (int i = 0; i < Entries.Count; i++)
                    if (string.Equals(Entries[i].Source, "BatteryHub", StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }
        }

        public bool HasHeadsetControl
        {
            get
            {
                for (int i = 0; i < Entries.Count; i++)
                    if (string.Equals(Entries[i].Source, "HeadsetControl", StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }
        }

        public bool HasExactId
        {
            get
            {
                for (int i = 0; i < Entries.Count; i++)
                    if (Entries[i].ExactId) return true;
                return false;
            }
        }

        public string BestHeadsetControlFeatures()
        {
            for (int i = 0; i < Entries.Count; i++)
                if (string.Equals(Entries[i].Source, "HeadsetControl", StringComparison.OrdinalIgnoreCase))
                    return Entries[i].Features ?? "";
            return "";
        }
    }

    /// <summary>
    /// 品牌官方 / 同类工具接入口目录：
    /// 覆盖主流键鼠、游戏外设、音频品牌的官方 HUB、网页驱动与支持页。
    /// 仅做型号匹配与链接索引，不执行远程脚本，也不代替官方客户端安装。
    /// </summary>
    public static class BrandAccessCatalog
    {
        public const string VgnHubUrl = "https://hub.vgnclub.com/";
        public const string CrocirisUrl = "https://hub.crociris.com/connect";

        private static readonly List<BrandPortalEntry> Portals = BuildPortals();

        public static int Count { get { return Portals.Count; } }

        private static BrandPortalEntry P(string brand, string aliasesCsv, string name, string url, string features, bool webApp)
        {
            BrandPortalEntry p = new BrandPortalEntry();
            p.Brand = brand;
            p.Aliases = aliasesCsv.Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            p.Name = name;
            p.Url = url;
            p.Features = features;
            p.WebApp = webApp;
            return p;
        }

        private static List<BrandPortalEntry> BuildPortals()
        {
            List<BrandPortalEntry> l = new List<BrandPortalEntry>();
            // 鼠标 / 键盘 / 游戏外设官方 HUB 与网页驱动入口（已联网核对）
            l.Add(P("Logitech", "logitech|罗技", "Logitech G HUB / 官方支持", "https://support.logi.com/",
                "G HUB 客户端 · 驱动下载 · 设备支持（官方）", false));
            l.Add(P("Razer", "razer|雷蛇", "Razer Synapse 雷云 / 官方支持", "https://www.razer.com/cn-zh/support",
                "Synapse 雷云 · 固件 · 设备支持（官方）", false));
            l.Add(P("SteelSeries", "steelseries|赛睿", "SteelSeries GG / 官方支持", "https://support.steelseries.com/",
                "GG / Sonar · 固件 · 设备支持（官方）", false));
            l.Add(P("Corsair", "corsair|海盗船", "Corsair iCUE / 官方支持", "https://www.corsair.com/cn/zh/support",
                "iCUE 客户端 · 固件 · 设备支持（官方）", false));
            l.Add(P("HyperX", "hyperx", "HyperX NGENUITY / 官方支持", "https://hyperx.com/pages/support",
                "NGENUITY 客户端 · 固件 · 设备支持（官方）", false));
            l.Add(P("ASUS ROG", "rog|asus|华硕", "ASUS ROG Armoury Crate / 官方支持", "https://rog.asus.com/cn/support/",
                "Armoury Crate · 驱动与固件 · 设备支持（官方）", false));
            l.Add(P("Wooting", "wooting", "Wootility 网页驱动", "https://wootility.io/",
                "改键 · Rapid Trigger · 灯效 · 固件（网页版）", true));
            l.Add(P("Keychron", "keychron", "Keychron Launcher 网页驱动", "https://launcher.keychron.com/",
                "改键 · 宏 · 灯效 · 固件（网页版）", true));
            l.Add(P("NuPhy", "nuphy", "NuPhy IO 网页驱动", "https://www.nuphy.io/zh-CN",
                "改键 · 灯效 · 固件（网页版）", true));
            l.Add(P("ZSA", "zsa", "ZSA Keymapp", "https://www.zsa.io/keymapp",
                "改键 · 灯效 · 固件（官方客户端）", false));
            l.Add(P("8BitDo", "8bitdo|八位堂", "8BitDo Ultimate Software V2", "https://app.8bitdo.cn/Ultimate-Software-V2/",
                "改键 · 摇杆 · 宏 · 固件（官方）", false));
            l.Add(P("VGN / VXE", "vgn|vxe", "V HUB 网页驱动", VgnHubUrl,
                "鼠标 / 键盘改键 · 性能 · 灯效（网页版）", true));
            l.Add(P("VGN / VXE", "vgn|vxe", "V HUB 客户端下载", "https://download.vgnlab.com.cn/",
                "V HUB 5.0 客户端与固件下载（官方）", false));
            l.Add(P("ATK / VXE", "atk|vxe", "ATK V HUB", "https://www.atk.store/",
                "鼠标 / 键盘 / 耳机配置 · 固件（官方）", false));
            l.Add(P("MCHOSE 迈从", "mchose|迈从", "M HUB（迈从官方）", "https://www.mchose.com.cn/",
                "键鼠 / 音频（仅 2.4G 或有线）配置与固件（官方）", false));
            l.Add(P("AULA 狼蛛", "aula|狼蛛", "A HUB 网页驱动", "https://www.aulacn.com/index/index/webdriver",
                "键盘 / 鼠标改键 · 宏 · 灯效（网页版）", true));
            l.Add(P("EWEADN 前行者", "eweadn|前行者", "E HUB 驱动入口", "https://site.eweadn.cn/driver",
                "键盘 / 鼠标改键 · 宏 · 灯效 · 音频（客户端）", false));
            l.Add(P("AJAZZ 黑爵", "ajazz|黑爵", "AHUB 网页驱动", "https://ajazz.x.isparkchip.com/",
                "鼠标 / 键盘改键 · DPI · 灯效（网页版）", true));
            l.Add(P("Dareu 达尔优", "dareu|达尔优", "达尔优驱动下载中心", "https://cn.dareu.com/drivers/",
                "键盘 / 鼠标驱动 · 固件（官方）", false));
            l.Add(P("Rapoo 雷柏", "rapoo|雷柏", "雷柏驱动下载中心", "https://www.rapoo.cn/downloadcenter",
                "键盘 / 鼠标驱动 · 固件（官方）", false));
            l.Add(P("Bloody 双飞燕", "bloody|血手幽灵|双飞燕|a4tech", "血手幽灵 / 双飞燕驱动下载", "https://www.bloody.cn/Download.php",
                "鼠标 / 键盘驱动 · 宏 · 灯效（官方）", false));
            l.Add(P("Attack Shark 攻击鲨", "attackshark|attack shark|攻击鲨", "攻击鲨驱动下载", "https://attackshark.cn/system.aspx?ClassID=18",
                "鼠标 / 键盘驱动 · 固件（官方）", false));
            l.Add(P("Glorious", "glorious", "Glorious CORE", "https://www.gloriousgaming.com/pages/software",
                "鼠标 / 键盘 DPI · 灯效 · 固件（官方）", false));
            l.Add(P("Pulsar", "pulsar", "Pulsar 驱动下载", "https://pulsargg.cn/pages/download",
                "鼠标 DPI · 回报率 · 固件（官方）", false));
            l.Add(P("Lamzu", "lamzu", "Lamzu 驱动下载", "https://lamzu.com/pages/download",
                "鼠标 DPI · 回报率 · 固件（官方）", false));
            l.Add(P("Endgame Gear", "endgame|endgame gear", "Endgame Gear 驱动下载", "https://endgamegear.com/pages/downloads",
                "鼠标 / 键盘配置 · 固件（官方）", false));
            l.Add(P("XIBERIA 西伯利亚", "xiberia|西伯利亚", "西伯利亚 XIBERIA 官方支持", "https://www.xiberia.net/h-col-105.html",
                "按具体型号匹配 X HUB / 旧版 7.1 驱动（官方）", false));
            return l;
        }

        private static string NormalizeForMatch(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string low = s.ToLowerInvariant();
            StringBuilder sb = new StringBuilder(low.Length + 2);
            sb.Append(' ');
            bool lastSpace = true;
            for (int i = 0; i < low.Length; i++)
            {
                char c = low[i];
                if (char.IsLetterOrDigit(c) || c == '.' || c >= 0x4e00 && c <= 0x9fff)
                {
                    sb.Append(c);
                    lastSpace = false;
                }
                else if (!lastSpace)
                {
                    sb.Append(' ');
                    lastSpace = true;
                }
            }
            if (!lastSpace) sb.Append(' ');
            return sb.ToString();
        }

        public static List<OnlineDriverEntry> Lookup(string deviceName)
        {
            List<OnlineDriverEntry> result = new List<OnlineDriverEntry>();
            if (string.IsNullOrEmpty(deviceName)) return result;
            string padded = NormalizeForMatch(deviceName);
            HashSet<string> seenUrl = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Portals.Count && result.Count < 4; i++)
            {
                BrandPortalEntry p = Portals[i];
                bool hit = false;
                for (int k = 0; k < p.Aliases.Length; k++)
                {
                    string alias = (p.Aliases[k] ?? "").Trim().ToLowerInvariant();
                    if (alias.Length == 0) continue;
                    if (padded.IndexOf(" " + alias + " ", StringComparison.Ordinal) >= 0) { hit = true; break; }
                }
                if (!hit) continue;
                if (!seenUrl.Add(p.Url)) continue;
                OnlineDriverEntry e = new OnlineDriverEntry();
                e.Name = p.Name;
                e.Url = p.Url;
                e.Features = p.Features;
                e.Portal = true;
                result.Add(e);
            }
            return result;
        }
    }

    /// <summary>
    /// 同类软件兼容目录（BatteryHub / HeadsetControl）：
    /// 1) 用 VID:PID 精确匹配 BatteryHub 支持列表里的硬件 ID；
    /// 2) 用品牌 + 型号词匹配 HeadsetControl 支持列表里的耳机型号；
    /// 3) 为设备资料提供“同类软件兼容”事实与支持列表来源，不把兼容列表冒充已实测能力。
    /// </summary>
    public sealed class CompatSupportCatalog
    {
        public static readonly CompatSupportCatalog Shared = new CompatSupportCatalog();

        public const string BatteryHubUrl = "https://github.com/krisgfx9/Wireless-Device-Battery-Monitor#supported-devices";
        public const string HeadsetControlUrl = "https://github.com/Sapd/HeadsetControl#supported-devices";
        public const string CrocirisUrl = "https://hub.crociris.com/connect";

        private readonly object _sync = new object();
        private bool _loaded;
        private string _loadedFrom = "";
        private List<CompatModelEntry> _all = new List<CompatModelEntry>();
        private Dictionary<string, List<CompatModelEntry>> _byId = new Dictionary<string, List<CompatModelEntry>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, CompatLookupResult> _lookupCache = new Dictionary<string, CompatLookupResult>(StringComparer.OrdinalIgnoreCase);

        private static readonly string[] GenericTokens = new string[]
        {
            "keyboard", "mouse", "headset", "headphone", "headphones", "earphone", "earphone", "wireless", "wired",
            "gaming", "usb", "audio", "stereo", "surround", "lightspeed", "dongle", "receiver", "bluetooth",
            "with", "and", "the", "for", "series", "edition", "version", "model", "gen", "pc", "ps4", "ps5", "xbox",
            "mobile", "android", "ios", "black", "white", "new",
            "键盘", "鼠标", "耳机", "耳麦", "无线", "有线", "接收器", "游戏", "蓝牙", "降噪", "头戴", "入耳"
        };

        private static readonly Dictionary<string, string[]> BrandAliases = BuildBrandAliases();

        private static Dictionary<string, string[]> BuildBrandAliases()
        {
            Dictionary<string, string[]> d = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            AddAlias(d, "logitech", "罗技");
            AddAlias(d, "razer", "雷蛇");
            AddAlias(d, "steelseries", "赛睿");
            AddAlias(d, "corsair", "海盗船");
            AddAlias(d, "hyperx", "");
            AddAlias(d, "roccat", "冰豹");
            AddAlias(d, "audeze", "");
            AddAlias(d, "jabra", "捷波朗");
            AddAlias(d, "sennheiser", "森海塞尔");
            AddAlias(d, "epos", "");
            AddAlias(d, "sony", "索尼");
            AddAlias(d, "plantronics", "缤特力");
            AddAlias(d, "poly", "博诣");
            AddAlias(d, "lenovo", "联想");
            AddAlias(d, "mchose", "迈从");
            AddAlias(d, "atk", "");
            AddAlias(d, "vxe", "");
            AddAlias(d, "fifine", "");
            AddAlias(d, "moondrop", "水月雨");
            AddAlias(d, "creative", "创新");
            AddAlias(d, "microsoft", "微软");
            AddAlias(d, "turtle beach", "乌龟海岸");
            AddAlias(d, "skullcandy", "");
            AddAlias(d, "astro", "");
            AddAlias(d, "aula", "狼蛛");
            AddAlias(d, "eweadn", "前行者");
            AddAlias(d, "dareu", "达尔优");
            AddAlias(d, "rapoo", "雷柏");
            AddAlias(d, "ajazz", "黑爵");
            AddAlias(d, "keychron", "");
            AddAlias(d, "glorious", "");
            AddAlias(d, "pulsar", "");
            AddAlias(d, "lamzu", "");
            AddAlias(d, "nuphy", "");
            AddAlias(d, "wooting", "");
            AddAlias(d, "endgame", "");
            return d;
        }

        private static void AddAlias(Dictionary<string, string[]> d, string en, string cn)
        {
            if (string.IsNullOrEmpty(en)) return;
            if (string.IsNullOrEmpty(cn))
            {
                d[en] = new string[] { en };
                return;
            }
            d[en] = new string[] { en, cn };
            d[cn] = new string[] { en, cn };
        }

        public int Count { get { EnsureLoaded(); lock (_sync) return _all.Count; } }
        public int IdCount { get { EnsureLoaded(); lock (_sync) return _byId.Count; } }
        public string LoadedFrom { get { EnsureLoaded(); lock (_sync) return _loadedFrom; } }

        public void Load()
        {
            lock (_sync)
            {
                if (_loaded) return;
                _loaded = true;
            }
            string[] candidates = new string[]
            {
                AppPaths.CompatIndexSeedPath,
                Path.Combine(AppPaths.DataDir, "compat-index-seed.txt")
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                string path = candidates[i];
                try
                {
                    if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                    string text = File.ReadAllText(path, Encoding.UTF8);
                    List<CompatModelEntry> all;
                    Dictionary<string, List<CompatModelEntry>> byId;
                    if (!TryBuild(text, out byId, out all) || all.Count == 0) continue;
                    lock (_sync)
                    {
                        _all = all;
                        _byId = byId;
                        _lookupCache.Clear();
                        _loadedFrom = path;
                    }
                    return;
                }
                catch { }
            }
            lock (_sync)
            {
                _all = new List<CompatModelEntry>();
                _byId = new Dictionary<string, List<CompatModelEntry>>(StringComparer.OrdinalIgnoreCase);
                _loadedFrom = "未找到兼容索引";
            }
        }

        private void EnsureLoaded()
        {
            bool need;
            lock (_sync) need = !_loaded;
            if (need) Load();
        }

        private static bool TryBuild(string text, out Dictionary<string, List<CompatModelEntry>> byId, out List<CompatModelEntry> all)
        {
            byId = new Dictionary<string, List<CompatModelEntry>>(StringComparer.OrdinalIgnoreCase);
            all = new List<CompatModelEntry>();
            if (string.IsNullOrEmpty(text)) return false;
            Regex idRx = new Regex("([0-9A-Fa-f]{4})\\s*:\\s*([0-9A-Fa-f]{4})", RegexOptions.Compiled);
            string[] lines = text.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None);
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line)) continue;
                string t = line.Trim();
                if (t.Length == 0 || t[0] == '#') continue;
                string[] cols = t.Split('\t');
                if (cols.Length < 6) continue;
                string source = cols[0].Trim();
                if (!string.Equals(source, "BatteryHub", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(source, "HeadsetControl", StringComparison.OrdinalIgnoreCase)) continue;
                string url = cols[5].Trim();
                if (url.IndexOf("http", StringComparison.OrdinalIgnoreCase) != 0) continue;
                CompatModelEntry e = new CompatModelEntry();
                e.Source = source;
                e.Kind = cols[1].Trim().ToLowerInvariant();
                e.Name = cols[2].Trim();
                e.Features = cols[4].Trim();
                e.Url = url;
                if (e.Name.Length == 0) continue;
                string dedupe = e.Source + "|" + e.Name + "|" + url;
                if (!seen.Add(dedupe)) continue;
                MatchCollection ids = idRx.Matches(cols[3] + " " + cols[2]);
                HashSet<string> uniqueIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int k = 0; k < ids.Count; k++)
                {
                    string vidpid = (ids[k].Groups[1].Value + ":" + ids[k].Groups[2].Value).ToUpperInvariant();
                    if (uniqueIds.Add(vidpid)) e.HardwareIds.Add(vidpid);
                }
                all.Add(e);
                for (int k = 0; k < e.HardwareIds.Count; k++)
                {
                    List<CompatModelEntry> list;
                    if (!byId.TryGetValue(e.HardwareIds[k], out list))
                    {
                        list = new List<CompatModelEntry>();
                        byId[e.HardwareIds[k]] = list;
                    }
                    list.Add(e);
                }
            }
            return all.Count > 0;
        }

        private static List<string> Tokenize(string s)
        {
            List<string> tokens = new List<string>();
            if (string.IsNullOrEmpty(s)) return tokens;
            StringBuilder word = new StringBuilder();
            string low = s.ToLowerInvariant();
            for (int i = 0; i <= low.Length; i++)
            {
                char c = i < low.Length ? low[i] : ' ';
                bool isCjk = c >= 0x4e00 && c <= 0x9fff;
                if (char.IsLetterOrDigit(c) || c == '.')
                {
                    if (isCjk)
                    {
                        if (word.Length > 0) { tokens.Add(word.ToString()); word.Length = 0; }
                        tokens.Add(c.ToString());
                    }
                    else word.Append(c);
                }
                else
                {
                    if (word.Length > 0) { tokens.Add(word.ToString()); word.Length = 0; }
                }
            }
            // 连续中文合并
            List<string> merged = new List<string>();
            StringBuilder cjk = new StringBuilder();
            for (int i = 0; i <= tokens.Count; i++)
            {
                string t = i < tokens.Count ? tokens[i] : "";
                bool singleCjk = t.Length == 1 && t[0] >= 0x4e00 && t[0] <= 0x9fff;
                if (singleCjk) cjk.Append(t);
                else
                {
                    if (cjk.Length >= 2) merged.Add(cjk.ToString());
                    cjk.Length = 0;
                    if (t.Length > 0) merged.Add(t);
                }
            }
            return merged;
        }

        private static bool IsCjkToken(string t)
        {
            return t.Length > 0 && t[0] >= 0x4e00 && t[0] <= 0x9fff;
        }

        private static bool IsBrandToken(string t)
        {
            return t.Length > 0 && BrandAliases.ContainsKey(t);
        }

        private static bool IsGenericToken(string t)
        {
            if (string.IsNullOrEmpty(t)) return true;
            string s = t.ToLowerInvariant().TrimEnd('.');
            if (s.Length == 0) return true;
            for (int i = 0; i < GenericTokens.Length; i++)
            {
                if (s == GenericTokens[i]) return true;
                if (GenericTokens[i] == "dongle" && s.EndsWith("dongle", StringComparison.Ordinal)) return true;
            }
            if (s == "2.4" || s == "2.4g" || s == "2.4ghz" || s == "ghz" || s == "4g") return true;
            return false;
        }

        private static bool IsModelToken(string t)
        {
            if (string.IsNullOrEmpty(t) || IsBrandToken(t) || IsGenericToken(t)) return false;
            if (IsCjkToken(t)) return t.Length >= 2;
            return t.Length >= 2 || HasDigit(t);
        }

        private static bool HasDigit(string s)
        {
            for (int i = 0; i < s.Length; i++) if (s[i] >= '0' && s[i] <= '9') return true;
            return false;
        }

        private static string NormalizeCompact(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder();
            string low = s.ToLowerInvariant();
            for (int i = 0; i < low.Length; i++)
            {
                char c = low[i];
                if (char.IsLetterOrDigit(c)) sb.Append(c);
            }
            return sb.ToString();
        }

        private static List<CompatModelEntry> FindNameMatches(string deviceName, DeviceKind kind, List<CompatModelEntry> pool)
        {
            List<CompatModelEntry> result = new List<CompatModelEntry>();
            if (string.IsNullOrEmpty(deviceName) || pool == null || pool.Count == 0) return result;
            List<string> devTokens = Tokenize(deviceName);
            HashSet<string> devBrands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> devModels = new List<string>();
            for (int i = 0; i < devTokens.Count; i++)
            {
                string t = devTokens[i];
                if (IsBrandToken(t))
                {
                    string[] aliases = BrandAliases[t];
                    for (int k = 0; k < aliases.Length; k++) devBrands.Add(aliases[k]);
                }
                else if (IsModelToken(t)) devModels.Add(t);
            }
            if (devModels.Count == 0) return result;

            string devNorm = NormalizeCompact(deviceName);
            List<KeyValuePair<int, CompatModelEntry>> scored = new List<KeyValuePair<int, CompatModelEntry>>();
            for (int i = 0; i < pool.Count; i++)
            {
                CompatModelEntry e = pool[i];
                if (e == null) continue;
                if (!string.Equals(e.Source, "HeadsetControl", StringComparison.OrdinalIgnoreCase)) continue;
                if (kind != DeviceKind.Headset && kind != DeviceKind.Other) continue;
                if (kind == DeviceKind.Headset && !string.Equals(e.Kind, "headset", StringComparison.OrdinalIgnoreCase)) continue;
                List<string> candTokens = Tokenize(e.Name);
                HashSet<string> candBrands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool candHasBrand = false;
                bool brandMatch = false;
                List<string> candModels = new List<string>();
                for (int k = 0; k < candTokens.Count; k++)
                {
                    string ct = candTokens[k];
                    if (IsBrandToken(ct))
                    {
                        candHasBrand = true;
                        string[] aliases = BrandAliases[ct];
                        for (int a = 0; a < aliases.Length; a++)
                        {
                            if (devBrands.Contains(aliases[a])) brandMatch = true;
                            candBrands.Add(aliases[a]);
                        }
                    }
                    else if (IsModelToken(ct)) candModels.Add(ct);
                }
                if (candModels.Count == 0) continue;
                bool devHasBrand = devBrands.Count > 0;
                // 设备和候选都带品牌时，必须品牌一致；设备无品牌时要求至少命中两个型号词，避免“7.1”“Wireless”等词误匹配。
                if (devHasBrand && candHasBrand && !brandMatch) continue;
                int matchedModels = 0;
                for (int a = 0; a < devModels.Count; a++)
                    for (int b = 0; b < candModels.Count; b++)
                        if (devModels[a] == candModels[b]) { matchedModels++; break; }
                if (matchedModels == 0) continue;
                if (!devHasBrand && matchedModels < 2) continue;
                // 带有数字的型号词冲突时（如 G733 vs G535、Nova 7 vs Nova 7P）直接排除
                bool conflictingDigit = false;
                for (int a = 0; a < devModels.Count && !conflictingDigit; a++)
                {
                    string dm = devModels[a];
                    if (!HasDigit(dm)) continue;
                    bool dmMatched = false;
                    for (int b = 0; b < candModels.Count; b++) if (dm == candModels[b]) { dmMatched = true; break; }
                    if (dmMatched) continue;
                    for (int b = 0; b < candModels.Count; b++)
                    {
                        string cm = candModels[b];
                        if (!HasDigit(cm)) continue;
                        // 型号词本身像数字/字母数字混合时才视为冲突（如 7 与 7p、G535 与 G733）；
                        // 4 和 5 这类代际数字允许设备名省略代际时匹配。
                        bool dmSingleDigit = dm.Length == 1 && dm[0] >= '0' && dm[0] <= '9';
                        bool cmSingleDigit = cm.Length == 1 && cm[0] >= '0' && cm[0] <= '9';
                        if (dmSingleDigit || cmSingleDigit) continue;
                        if (dm != cm) { conflictingDigit = true; break; }
                    }
                }
                if (conflictingDigit) continue;
                int score = 20;
                if (brandMatch) score += 45;
                else if (!devHasBrand) score -= 10;
                score += matchedModels * 30;
                string candNorm = NormalizeCompact(e.Name);
                if (candNorm.Length >= 4 && devNorm.IndexOf(candNorm, StringComparison.Ordinal) >= 0) score += 30;
                if (matchedModels >= Math.Min(devModels.Count, 3)) score += 8;
                // 设备名显著包含候选型号且无其它数字冲突时，候选越简洁越优先（如 Arctis Nova 7 优于 Nova 7X）
                if (candModels.Count - matchedModels >= 2) score -= 14;
                scored.Add(new KeyValuePair<int, CompatModelEntry>(score, e));
            }
            if (scored.Count == 0) return result;
            scored.Sort(delegate(KeyValuePair<int, CompatModelEntry> a, KeyValuePair<int, CompatModelEntry> b)
            {
                int c = b.Key.CompareTo(a.Key);
                if (c != 0) return c;
                return string.Compare(a.Value.Name, b.Value.Name, StringComparison.OrdinalIgnoreCase);
            });
            int best = scored[0].Key;
            for (int i = 0; i < scored.Count && i < 4; i++)
            {
                if (scored[i].Key < best) break;
                bool dup = false;
                for (int j = 0; j < result.Count; j++)
                    if (string.Equals(result[j].Name, scored[i].Value.Name, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                if (!dup) result.Add(scored[i].Value);
            }
            return result;
        }

        public CompatLookupResult Lookup(string vidPid, string deviceName, DeviceKind kind)
        {
            EnsureLoaded();
            string id = OnlineDriverIndex.ExtractVidPid(vidPid ?? "");
            string cacheKey = id + "|" + (deviceName ?? "").Trim().ToLowerInvariant() + "|" + ((int)kind).ToString();
            lock (_sync)
            {
                CompatLookupResult cached;
                if (_lookupCache.TryGetValue(cacheKey, out cached)) return cached;
            }
            CompatLookupResult res = new CompatLookupResult();
            List<CompatModelEntry> all;
            List<CompatModelEntry> exact = null;
            lock (_sync)
            {
                all = _all;
                if (id.Length == 9) _byId.TryGetValue(id, out exact);
            }
            HashSet<string> seenKey = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (exact != null)
            {
                for (int i = 0; i < exact.Count && res.Entries.Count < 6; i++)
                {
                    CompatModelEntry src = exact[i];
                    string key = src.Source + "|" + src.Name + "|" + src.Url;
                    if (!seenKey.Add(key)) continue;
                    CompatModelEntry copy = CloneWithExact(src, true);
                    res.Entries.Add(copy);
                }
            }
            if (!string.IsNullOrEmpty(deviceName))
            {
                List<CompatModelEntry> byName = FindNameMatches(deviceName, kind, all);
                for (int i = 0; i < byName.Count && res.Entries.Count < 8; i++)
                {
                    CompatModelEntry src = byName[i];
                    string key = src.Source + "|" + src.Name + "|" + src.Url;
                    if (!seenKey.Add(key)) continue;
                    res.Entries.Add(CloneWithExact(src, false));
                }
            }
            lock (_sync)
            {
                if (_lookupCache.Count > 512) _lookupCache.Clear();
                _lookupCache[cacheKey] = res;
            }
            return res;
        }

        private static CompatModelEntry CloneWithExact(CompatModelEntry src, bool exact)
        {
            CompatModelEntry e = new CompatModelEntry();
            e.Source = src.Source; e.Kind = src.Kind; e.Name = src.Name; e.Features = src.Features; e.Url = src.Url;
            e.HardwareIds = new List<string>(src.HardwareIds);
            e.ExactId = exact;
            return e;
        }

        public bool HasHeadsetControlMatch(string vidPid, string deviceName)
        {
            CompatLookupResult r = Lookup(vidPid, deviceName, DeviceKind.Headset);
            return r.HasHeadsetControl;
        }

        public bool HasAnyLocalEntry(string vidPid, string deviceName, DeviceKind kind)
        {
            if (BrandAccessCatalog.Lookup(deviceName).Count > 0) return true;
            return Lookup(vidPid, deviceName, kind).HasAny;
        }

        public List<OnlineDriverEntry> ToOnlineEntries(CompatLookupResult r)
        {
            List<OnlineDriverEntry> result = new List<OnlineDriverEntry>();
            if (r == null || !r.HasAny) return result;
            if (r.HasBatteryHub)
            {
                OnlineDriverEntry e = new OnlineDriverEntry();
                e.Name = "BatteryHub 支持列表（同类软件兼容参考）";
                e.Url = BatteryHubUrl;
                e.Features = r.HasExactId ? "按 VID:PID 命中该外设；支持读取电量/充电状态（以支持列表与实际设备为准，不自动安装）"
                    : "型号名称匹配；支持读取电量/充电状态（以支持列表与实际设备为准，不自动安装）";
                e.Compat = true;
                result.Add(e);
            }
            if (r.HasHeadsetControl)
            {
                OnlineDriverEntry e = new OnlineDriverEntry();
                e.Name = "HeadsetControl 4.3 支持列表（同类软件兼容参考）";
                e.Url = HeadsetControlUrl;
                string feat = r.BestHeadsetControlFeatures();
                e.Features = ("内置 HeadsetControl 4.3 可尝试读取/控制：" + (string.IsNullOrEmpty(feat) ? "电量与部分控制（以官方支持列表为准）" : feat));
                e.Compat = true;
                result.Add(e);
            }
            return result;
        }

        /// <summary>
        /// 为设备资料合并官方入口、同类软件兼容事实与来源；仅当现有驱动为空或仍是占位文案时才填充驱动信息。
        /// 返回资料是否发生变化。
        /// </summary>
        public bool EnrichProfile(DeviceProfile p, string vidPid, string deviceName, DeviceKind kind)
        {
            if (p == null) return false;
            if (p.Facts == null) p.Facts = new List<DeviceFact>();
            if (p.Sources == null) p.Sources = new List<DeviceSource>();
            bool changed = false;
            string name = !string.IsNullOrEmpty(deviceName) ? deviceName : (p.Model ?? "");
            List<OnlineDriverEntry> portals = BrandAccessCatalog.Lookup(name);
            CompatLookupResult compat = Lookup(vidPid ?? "", name, kind);
            bool needsDriver = IsPlaceholderDriver(p, portals.Count > 0);

            // 官方入口来源
            for (int i = 0; i < portals.Count && i < 2; i++)
            {
                OnlineDriverEntry pe = portals[i];
                if (AddSourceUnique(p, pe.Name, pe.Url)) changed = true;
            }
            if (needsDriver && portals.Count > 0)
            {
                OnlineDriverEntry pe = portals[0];
                p.DriverName = pe.Name;
                p.DriverUrl = pe.Url;
                p.DriverStatus = "品牌官方入口（驱动 / 客户端 / 支持页）";
                if (string.IsNullOrEmpty(p.DriverSearchUrl)) p.DriverSearchUrl = pe.Url;
                AddFactUnique(p, "官方入口", pe.Name);
                changed = true;
            }
            else if (portals.Count > 0)
            {
                // 已有官方驱动资料（如音频品牌客户端）时，仅保留来源，不覆盖原驱动名
            }

            if (compat.HasAny)
            {
                string fact = BuildCompatFact(compat);
                if (AddFactUnique(p, "同类软件兼容", fact)) changed = true;
                if (compat.HasBatteryHub && AddSourceUnique(p, "BatteryHub 支持列表（同类软件兼容参考）", BatteryHubUrl)) changed = true;
                if (compat.HasHeadsetControl && AddSourceUnique(p, "HeadsetControl 支持列表（同类软件兼容参考）", HeadsetControlUrl)) changed = true;
                if (needsDriver)
                {
                    string compatDriver = compat.HasHeadsetControl && compat.HasBatteryHub
                        ? "HeadsetControl / BatteryHub 兼容（电量 / 部分控制）"
                        : (compat.HasHeadsetControl ? "HeadsetControl 兼容（电量 / 部分控制）" : "BatteryHub 兼容（电量 / 充电）");
                    string url = compat.HasHeadsetControl ? HeadsetControlUrl : BatteryHubUrl;
                    p.DriverName = compatDriver;
                    p.DriverUrl = url;
                    p.DriverStatus = "同类软件兼容参考（不自动安装第三方程序，是否可用以实际设备为准）";
                    if (string.IsNullOrEmpty(p.DriverSearchUrl)) p.DriverSearchUrl = url;
                    changed = true;
                }
            }
            return changed;
        }

        private static string BuildCompatFact(CompatLookupResult r)
        {
            List<string> parts = new List<string>();
            if (r.HasBatteryHub)
                parts.Add("BatteryHub 电量/充电" + (r.HasExactId ? "（硬件 ID 命中）" : "（型号匹配）"));
            if (r.HasHeadsetControl)
                parts.Add("HeadsetControl 4.3 电量/部分控制（型号匹配）");
            return string.Join(" · ", parts.ToArray());
        }

        private static bool IsPlaceholderDriver(DeviceProfile p, bool hasPortal)
        {
            string dn = p.DriverName ?? "";
            string ds = p.DriverStatus ?? "";
            if (dn.Trim().Length == 0) return true;
            if (dn.IndexOf("联网查找", StringComparison.Ordinal) >= 0) return true;
            if (dn.IndexOf("未匹配", StringComparison.Ordinal) >= 0) return true;
            if (ds.IndexOf("待联网匹配", StringComparison.Ordinal) >= 0) return true;
            if (dn.IndexOf("Windows 通用驱动", StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        private static bool AddSourceUnique(DeviceProfile p, string title, string url)
        {
            if (p == null || string.IsNullOrEmpty(url)) return false;
            for (int i = 0; i < p.Sources.Count; i++)
                if (string.Equals(p.Sources[i].Url, url, StringComparison.OrdinalIgnoreCase)) return false;
            p.Sources.Add(new DeviceSource(title ?? url, url));
            return true;
        }

        private static bool AddFactUnique(DeviceProfile p, string label, string value)
        {
            if (p == null || string.IsNullOrEmpty(value)) return false;
            for (int i = 0; i < p.Facts.Count; i++)
                if (string.Equals(p.Facts[i].Label, label, StringComparison.OrdinalIgnoreCase)) return false;
            p.Facts.Add(new DeviceFact(label, value));
            return true;
        }
    }
}