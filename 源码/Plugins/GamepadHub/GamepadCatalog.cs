using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace PeripheralBattery
{
    internal sealed class GamepadBrandProfile
    {
        public string Brand = "";
        public string OfficialLabel = "";
        public string OfficialUrl = "";
        public string MyDriversUrl = "";
        public List<DriverLinkItem> ExtraLinks = new List<DriverLinkItem>();
        public string Note = "";
    }

    /// <summary>
    /// gamepad-hub 插件资料库：覆盖主流游戏手柄 / 游戏外设品牌的型号资料与官方入口，
    /// 支持按 VID:PID / 型号名自动识别、手动选择型号，并通过「驱动与信息」窗口打开官方驱动页或联网检索最新驱动。
    /// 数据来源：驱动之家游戏手柄分类与型号页、品牌官方支持页面、致动官网 / HUB、ASUS ROG Centurion 7.1 安装包 INF。
    /// </summary>
    internal static class GamepadCatalog
    {
        private static readonly object _sync = new object();
        private static readonly Dictionary<string, BrandDeviceModel> _byVidPid = new Dictionary<string, BrandDeviceModel>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, BrandDeviceModel> _byId = new Dictionary<string, BrandDeviceModel>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, GamepadModelExtra> _extras = new Dictionary<string, GamepadModelExtra>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, GamepadBrandProfile> _brands = new Dictionary<string, GamepadBrandProfile>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _vidCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> _vidCacheUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        public static readonly BrandCatalogSpec Spec = BuildSpec();

        private static void AddBrand(GamepadBrandProfile b)
        {
            if (b != null && !string.IsNullOrEmpty(b.Brand)) _brands[b.Brand] = b;
        }

        private static void BuildBrands()
        {
            AddBrand(new GamepadBrandProfile
            {
                Brand = "BETOP 北通",
                OfficialLabel = "北通官网下载页（北通游戏厅 / 手柄助手）",
                OfficialUrl = "https://www.betop-cn.com/#/down",
                MyDriversUrl = "https://drivers.mydrivers.com/s-32-1184/h0-0-0-0-0-10-1.htm",
                Note = "北通游戏厅安装后会自动升级至最新版本；按键映射、宏与固件升级均在北通游戏厅内完成。"
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "FLYDIGI 飞智",
                OfficialLabel = "飞智官方软件下载页（飞智空间站 / 游戏厅）",
                OfficialUrl = "https://www.flydigi.com/download?lang=zh",
                MyDriversUrl = "https://drivers.mydrivers.com/s-32-2495/h0-0-0-0-0-10-1.htm",
                Note = "飞智手柄的按键映射、体感、摇杆曲线与固件升级由飞智空间站 / 飞智游戏厅管理。"
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "GameSir 盖世小鸡",
                OfficialLabel = "盖世小鸡官方支持 / 软件下载",
                OfficialUrl = "https://www24.xiaoji.com/support",
                MyDriversUrl = "https://drivers.mydrivers.com/s-32-2499/h0-0-0-0-0-10-1.htm",
                Note = "盖世小鸡 PC 端工具包括 GameSir Connect / Nexus / 小鸡游戏世界，按型号选择对应版本。"
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "8BitDo 八位堂",
                OfficialLabel = "8BitDo Ultimate Software V2",
                OfficialUrl = "https://app.8bitdo.cn/Ultimate-Software-V2/",
                MyDriversUrl = "https://drivers.mydrivers.com/s-32-2500/h0-0-0-0-0-10-1.htm",
                Note = "八位堂手柄的按键映射与固件升级以 8BitDo Ultimate Software V2 为准，不同型号的固件包不能混用。"
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "致动 ZD",
                OfficialLabel = "致动网页驱动 HUB（hub.zd2015.com）",
                OfficialUrl = "https://hub.zd2015.com/",
                Note = "致动网页驱动需用 USB 数据线直连电脑（勿通过 USB HUB），在 Chrome / Edge 中打开 hub.zd2015.com 点击 Connect；安卓 / PC 软件及说明书在 zd2015.com 下载。",
                ExtraLinks = new List<DriverLinkItem>
                {
                    new DriverLinkItem { Label = "PC / APP 软件下载", Url = "https://www.zd2015.com/qudong" },
                    new DriverLinkItem { Label = "说明书中心", Url = "https://www.zd2015.com/page81" }
                }
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "PXN 莱仕达",
                OfficialLabel = "PXN 官方下载中心（PXN NEXUS / SimRacing）",
                OfficialUrl = "https://www.e-pxn.com.cn/support/downloadCenter",
                MyDriversUrl = "https://drivers.mydrivers.com/s-32-2497/h0-0-0-0-0-10-1.htm",
                Note = "方向盘 / 摇杆产品使用 PXN SimRacing，手柄使用 PXN NEXUS；旧型号驱动固件可在 PXN 旧版下载通道查找。",
                ExtraLinks = new List<DriverLinkItem>
                {
                    new DriverLinkItem { Label = "PXN 旧版驱动 / 固件通道", Url = "http://old.e-pxn.com.cn/view-channel-cid-14.html" }
                }
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "Machenike 机械师",
                OfficialLabel = "机械师官网（服务与支持）",
                OfficialUrl = "https://www.machenike.com/",
                MyDriversUrl = "https://drivers.mydrivers.com/s-32-2374/h0-0-0-0-0-10-1.htm",
                Note = "机械师手柄的固件升级包需严格对应型号与版本（三模 / 双模 / 有线），升级前保持供电充足。"
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "Razer 雷蛇",
                OfficialLabel = "Razer 雷蛇官方支持（Synapse 雷云）",
                OfficialUrl = "https://www.razer.com/cn-zh/support",
                MyDriversUrl = "https://drivers.mydrivers.com/s-32-1092/h0-0-0-0-0-10-1.htm",
                Note = "雷蛇手柄的按键映射、扳机行程与固件由 Razer Synapse 雷云管理。"
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "Logitech 罗技",
                OfficialLabel = "Logitech 官方支持（G HUB）",
                OfficialUrl = "https://support.logi.com/",
                MyDriversUrl = "https://drivers.mydrivers.com/s-32-577/h0-0-0-0-0-10-1.htm",
                Note = "罗技游戏手柄 / 方向盘 / 摇杆使用 G HUB（旧款使用 Logitech Gaming Software），按型号在官方支持页选择对应版本。"
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "Microsoft 微软 Xbox",
                OfficialLabel = "Xbox 官方支持（Xbox Accessories 配件应用）",
                OfficialUrl = "https://support.xbox.com/zh-CN/",
                MyDriversUrl = "https://drivers.mydrivers.com/s-32-630/h0-0-0-0-0-10-1.htm",
                Note = "Xbox One / Series / Elite 控制器在 Windows 10/11 通常免驱，通过微软商店的 Xbox Accessories 应用更新固件与映射按键；Xbox 360 有线手柄需 Xbox 360 Controller for Windows 驱动，无线手柄还需专用 Xbox 360 无线接收器驱动。"
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "SONY 索尼 PlayStation",
                OfficialLabel = "PlayStation 官方支持（DualSense / DualShock）",
                OfficialUrl = "https://www.playstation.com/zh-hans-cn/support/",
                MyDriversUrl = "https://drivers.mydrivers.com/s-32-875/h0-0-0-0-0-10-1.htm",
                Note = "DualSense / DualShock 4 在 Windows 下 USB / 蓝牙基础输入免驱；固件更新、自适应扳机与触觉反馈需索尼官方 PC 工具（PlayStation Accessories / DualSense 固件更新程序）或支持该特性的游戏。"
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "Nintendo 任天堂",
                OfficialLabel = "任天堂官方支持（Switch 控制器）",
                OfficialUrl = "https://www.nintendo.com.hk/",
                MyDriversUrl = "https://drivers.mydrivers.com/s-32-1551/h0-0-0-0-0-10-1.htm",
                Note = "Switch Pro 控制器 / Joy-Con 没有独立 Windows 驱动安装包，Windows 通过蓝牙配对使用；固件与配对被记录在 Switch 主机上，部分游戏需要 Steam Input 或第三方映射工具。"
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "ASUS ROG 华硕玩家国度",
                OfficialLabel = "ASUS ROG 官方支持（Armoury Crate / 驱动下载）",
                OfficialUrl = "https://rog.asus.com/cn/support/",
                MyDriversUrl = "https://drivers.mydrivers.com/s-32-139/h0-0-0-0-0-10-1.htm",
                Note = "ROG 手柄与外设的按键映射、灯效、固件由 Armoury Crate（奥创中心）管理。附件 HSROGCenturionEJQDv1117.exe 经解析为 ROG Centurion 7.1 游戏耳机音频驱动安装包（ROG71_Setup_1.1.17.exe，A-Volute Nahimic sAPO），并非游戏手柄驱动。"
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "RAPOO 雷柏",
                OfficialLabel = "雷柏驱动下载中心",
                OfficialUrl = "https://www.rapoo.cn/downloadcenter",
                MyDriversUrl = "https://drivers.mydrivers.com/s-32-1568/h0-0-0-0-0-10-1.htm",
                Note = "雷柏 V 系列手柄的按键映射与固件由雷柏官方驱动 / 固件升级工具管理。"
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "SteelSeries 赛睿",
                OfficialLabel = "SteelSeries 官方支持（SteelSeries GG）",
                OfficialUrl = "https://support.steelseries.com/",
                Note = "赛睿手柄使用 SteelSeries GG 配置按键与固件；旧款 Stratus 系列在官方支持页按型号查找驱动。"
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "Thrustmaster 图马思特",
                OfficialLabel = "Thrustmaster 官方支持（驱动 / 固件）",
                OfficialUrl = "https://support.thrustmaster.com/zh/",
                Note = "图马思特手柄、方向盘与飞行摇杆需按具体型号在官方支持页下载对应驱动与固件包，不同型号不可混用。"
            });
            AddBrand(new GamepadBrandProfile
            {
                Brand = "A4Tech 双飞燕",
                OfficialLabel = "双飞燕 / 血手幽灵官方驱动下载",
                OfficialUrl = "https://www.bloody.cn/Download.php",
                MyDriversUrl = "https://drivers.mydrivers.com/s-32-25/h0-0-0-0-0-10-1.htm",
                Note = "血手幽灵手柄的按键映射、连发与固件由血手宝典 / 官方驱动管理。"
            });
        }

        private static BrandCatalogSpec BuildSpec()
        {
            BuildBrands();
            List<BrandDeviceModel> models = GamepadModels.Create();
            Dictionary<string, GamepadModelExtra> extras = GamepadModels.CreateExtras();
            foreach (KeyValuePair<string, GamepadModelExtra> kv in extras) _extras[kv.Key] = kv.Value;

            int gamepads = 0, headsets = 0;
            for (int i = 0; i < models.Count; i++)
            {
                BrandDeviceModel m = models[i];
                if (m == null) continue;
                _byId[m.Id] = m;
                if (m.Category == "headset") headsets++; else gamepads++;
                if (m.VidPids != null && !m.Id.EndsWith("-generic", StringComparison.OrdinalIgnoreCase))
                {
                    for (int k = 0; k < m.VidPids.Length; k++)
                    {
                        string vp = NormVidPid(m.VidPids[k]);
                        if (vp.Length == 0 || vp.EndsWith(":0000", StringComparison.Ordinal)) continue;
                        if (!_byVidPid.ContainsKey(vp)) _byVidPid[vp] = m;
                    }
                }
            }
            // 没有独立 VIDs 的品牌兜底型号在 VID 层也参与识别（若有）
            for (int i = 0; i < models.Count; i++)
            {
                BrandDeviceModel m = models[i];
                if (m == null || !m.Id.EndsWith("-generic", StringComparison.OrdinalIgnoreCase) || m.VidPids == null) continue;
                for (int k = 0; k < m.VidPids.Length; k++)
                {
                    string vp = NormVidPid(m.VidPids[k]);
                    if (vp.Length == 0 || vp.EndsWith(":0000", StringComparison.Ordinal)) continue;
                    if (!_byVidPid.ContainsKey(vp)) _byVidPid[vp] = m;
                }
            }

            BrandCatalogSpec spec = new BrandCatalogSpec();
            spec.PluginId = "gamepad-hub";
            spec.WindowTitle = "游戏外设驱动与信息";
            spec.HeaderSubtitle = "游戏手柄 / 游戏外设 · 品牌与型号识别 + 官方驱动入口 + 联网查找";
            spec.PickerTitle = "游戏手柄型号资料库";
            spec.PickerSubtitle = "共 " + models.Count + " 条资料：游戏手柄 " + gamepads + " · 游戏耳机 " + headsets + " · 覆盖 17 个品牌";
            spec.IconText = "驱";
            spec.SearchHint = "搜索品牌或型号：北通、飞智、G7 SE、致动、Xbox、DualSense、ROG";
            spec.SearchEmptyHint = "没有匹配的型号\n试试 北通、飞智、盖世小鸡、八位堂、致动、Xbox 或 VID";
            spec.NoMatchTip = "未在型号库中自动匹配，请从型号库手动选择；也可直接点击「联网查找驱动与信息」按设备名检索";
            spec.PickerFooter = "点击型号应用到当前设备 · 滚轮/↑↓ 浏览 · Esc 返回";
            spec.BrandColor = Color.FromArgb(255, 37, 99, 235);
            spec.BrandColor2 = Color.FromArgb(255, 14, 165, 233);
            spec.FeatureNote = "资料来自驱动之家游戏手柄分类 / 型号页、各品牌官方支持页、致动官网与 hub.zd2015.com 网页驱动说明、ASUS ROG Centurion 7.1 官方安装包 INF 解析。插件不内置驱动安装包、不静默安装驱动；点击「驱动与信息」可打开官方驱动 / 固件入口，或通过 360 搜索（失败时回退必应 RSS）联网检索当前型号的最新驱动、固件与说明。联网结果与第三方下载页请核对型号后再使用。";
            spec.Models = models;
            spec.MatchDevice = MatchDevice;
            spec.ResolveVidPid = ResolveVidPid;
            spec.ExtraInfo = ExtraInfo;
            spec.OpenDriverInfo = OpenDriverInfo;
            return spec;
        }

        public static int TotalCount { get { return Spec != null && Spec.Models != null ? Spec.Models.Count : 0; } }

        /// <summary>是否为游戏手柄类设备（含被枚举为 Other 的 XInput / HID 手柄，以及 ROG Centurion 7.1 游戏耳机）。</summary>
        public static bool IsGamepadDevice(DeviceState d)
        {
            if (d == null) return false;
            if (d.Kind == DeviceKind.Gamepad) return true;
            if (IsRogCenturion(d)) return true;
            string raw = (d.Name ?? "").ToLowerInvariant();
            string[] hints = new string[] { "gamepad", "game pad", "controller", "手柄", "joystick", "dualsense", "dualshock", "xbox", "8bitdo", "gamesir", "flydigi", "betop", "xinput" };
            for (int i = 0; i < hints.Length; i++)
                if (raw.IndexOf(hints[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        public static bool IsRogCenturion(DeviceState d)
        {
            if (d == null) return false;
            string vp = ResolveVidPid(d);
            if (string.Equals(vp, "0B05:1815", StringComparison.OrdinalIgnoreCase)) return true;
            string raw = (d.Name ?? "").ToLowerInvariant();
            if (raw.IndexOf("centurion", StringComparison.Ordinal) >= 0) return true;
            if (raw.IndexOf("rog 7.1", StringComparison.Ordinal) >= 0 || raw.IndexOf("rog71", StringComparison.Ordinal) >= 0) return true;
            if (raw.IndexOf("rog", StringComparison.Ordinal) >= 0 && (raw.IndexOf("7.1", StringComparison.Ordinal) >= 0 || raw.IndexOf("headset", StringComparison.Ordinal) >= 0 || raw.IndexOf("耳机", StringComparison.Ordinal) >= 0)) return true;
            return false;
        }

        public static BrandDeviceModel Match(DeviceState d)
        {
            if (d == null) return null;
            string vp = ResolveVidPid(d);
            BrandDeviceModel byVp = FindByVidPid(vp);
            if (byVp != null) return byVp;
            return FindByName(d.Name);
        }

        private static BrandDeviceModel MatchDevice(DeviceState d) { return Match(d); }

        public static BrandDeviceModel FindByVidPid(string vidPid)
        {
            string vp = NormVidPid(vidPid);
            if (vp.Length == 0 || vp.EndsWith(":0000", StringComparison.Ordinal)) return null;
            BrandDeviceModel m;
            return _byVidPid.TryGetValue(vp, out m) ? m : null;
        }

        public static BrandDeviceModel FindById(string id)
        {
            BrandDeviceModel m;
            return !string.IsNullOrEmpty(id) && _byId.TryGetValue(id, out m) ? m : null;
        }

        private static readonly Dictionary<string, string[]> _brandAnchors = BuildBrandAnchors();

        private static Dictionary<string, string[]> BuildBrandAnchors()
        {
            Dictionary<string, string[]> d = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            d["BETOP 北通"] = new string[] { "betop", "北通" };
            d["FLYDIGI 飞智"] = new string[] { "flydigi", "飞智" };
            d["GameSir 盖世小鸡"] = new string[] { "gamesir", "盖世小鸡", "xiaoji", "小鸡" };
            d["8BitDo 八位堂"] = new string[] { "8bitdo", "八位堂" };
            d["致动 ZD"] = new string[] { "致动", "zhidong", "zd2015" };
            d["PXN 莱仕达"] = new string[] { "pxn", "莱仕达" };
            d["Machenike 机械师"] = new string[] { "machenike", "机械师" };
            d["Razer 雷蛇"] = new string[] { "razer", "雷蛇" };
            d["Logitech 罗技"] = new string[] { "logitech", "罗技" };
            d["Microsoft 微软 Xbox"] = new string[] { "xbox", "microsoft", "微软" };
            d["SONY 索尼 PlayStation"] = new string[] { "sony", "索尼", "playstation", "ps4", "ps5", "dualsense", "dualshock" };
            d["Nintendo 任天堂"] = new string[] { "nintendo", "任天堂", "switch", "joycon", "joycon" };
            d["ASUS ROG 华硕玩家国度"] = new string[] { "rog", "asus", "华硕", "玩家国度" };
            d["RAPOO 雷柏"] = new string[] { "rapoo", "雷柏" };
            d["SteelSeries 赛睿"] = new string[] { "steelseries", "赛睿" };
            d["Thrustmaster 图马思特"] = new string[] { "thrustmaster", "图马思特" };
            d["A4Tech 双飞燕"] = new string[] { "a4tech", "双飞燕", "bloody", "血手幽灵" };
            return d;
        }

        /// <summary>统一把 VID/PID 规范成 XXXX:XXXX（支持冒号、&、- /、VID_/PID_ 与完整实例 ID）。</summary>
        public static string NormVidPid(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.ToUpperInvariant().Replace("VID_", "").Replace("PID_", "").Replace("USB\\", "");
            string first = "";
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if ((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F')) first += c;
                else if (first.Length >= 8) break;
            }
            if (first.Length < 8)
            {
                // 混入了非十六进制字符（例如完整 InstanceId 前缀）时，只取十六进制字符
                StringBuilder hex = new StringBuilder();
                for (int i = 0; i < s.Length && hex.Length < 8; i++)
                {
                    char c = s[i];
                    if ((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F')) hex.Append(c);
                }
                first = hex.ToString();
            }
            if (first.Length < 8) return "";
            return first.Substring(0, 4) + ":" + first.Substring(4, 4);
        }

        private static bool HasBrandAnchor(BrandDeviceModel m, string normName)
        {
            string brand = (m != null && m.Brand != null) ? m.Brand : "";
            string[] aliases;
            if (!_brandAnchors.TryGetValue(brand, out aliases)) return true;
            for (int i = 0; i < aliases.Length; i++)
            {
                string a = BrandText.Normalize(aliases[i]);
                if (a.Length >= 2 && normName.IndexOf(a, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        private static bool IsBrandAliasKeyword(BrandDeviceModel m, string normKw)
        {
            if (m == null || m.Brand == null) return false;
            string[] aliases;
            if (!_brandAnchors.TryGetValue(m.Brand, out aliases)) return false;
            for (int i = 0; i < aliases.Length; i++)
            {
                if (string.Equals(BrandText.Normalize(aliases[i]), normKw, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static bool IsAsciiLetterOrDigit(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
        }

        /// 右边界判断：关键词后面紧跟型号后缀（如 G7→G7 Pro、宙斯→宙斯2、阿修罗2→阿修罗2 Pro）时不算命中；
        /// 但后面是常见描述词（wireless / wired / controller / gamepad 等）时放行，避免 DualSense Edge Wireless Controller 这类名称漏匹配。</summary>
        private static bool IsBlockedBoundary(string normName, int idx, int len)
        {
            int end = idx + len;
            if (end >= normName.Length) return false;
            if (!IsAsciiLetterOrDigit(normName[len - 1])) return false;
            if (!IsAsciiLetterOrDigit(normName[end])) return false;
            string rest = normName.Substring(end);
            string[] allowed = new string[] { "wireless", "wired", "controller", "gamepad", "gaming", "gamepad" };
            for (int i = 0; i < allowed.Length; i++)
                if (rest.StartsWith(allowed[i], StringComparison.Ordinal)) return false;
            return true;
        }

        /// <summary>按设备名称匹配：先在品牌锚点（或足够独特的长关键词）内匹配具体型号，再回退品牌兜底型号。</summary>
        public static BrandDeviceModel FindByName(string deviceName)
        {
            if (string.IsNullOrEmpty(deviceName)) return null;
            string norm = BrandText.Normalize(deviceName);
            if (norm.Length < 2) return null;
            List<BrandDeviceModel> models = Spec != null ? Spec.Models : null;
            if (models == null) return null;

            BrandDeviceModel best = null;
            int bestScore = 0;
            // 1) 具体型号
            for (int i = 0; i < models.Count; i++)
            {
                BrandDeviceModel m = models[i];
                if (m == null || m.Id.EndsWith("-generic", StringComparison.OrdinalIgnoreCase) || m.Keywords == null) continue;
                bool anchored = HasBrandAnchor(m, norm);
                int score = 0;
                string full = BrandText.Normalize(m.Name);
                if (anchored && full.Length >= 4 && norm == full) score = 5000;
                else if (full.Length >= 5 && norm.IndexOf(full, StringComparison.Ordinal) >= 0 && !IsBlockedBoundary(norm, norm.IndexOf(full, StringComparison.Ordinal), full.Length))
                    score = 1200 + full.Length;
                for (int k = 0; k < m.Keywords.Length; k++)
                {
                    string kw = BrandText.Normalize(m.Keywords[k]);
                    if (kw.Length < 2) continue;
                    if (norm == kw)
                    {
                        if (kw.Length >= 6 || anchored)
                        {
                            int exact = 2000 + kw.Length * 10;
                            if (exact > score) score = exact;
                        }
                        continue;
                    }
                    if (!anchored && kw.Length < 6) continue;
                    int idx = norm.IndexOf(kw, StringComparison.Ordinal);
                    while (idx >= 0)
                    {
                        if (!IsBlockedBoundary(norm, idx, kw.Length))
                        {
                            int sc = kw.Length * 10 + (kw.Length >= 4 ? 20 : 0);
                            if (sc > score) score = sc;
                            break;
                        }
                        idx = norm.IndexOf(kw, idx + 1, StringComparison.Ordinal);
                    }
                }
                if (score > bestScore) { best = m; bestScore = score; }
            }
            if (best != null) return best;

            // 2) 品牌兜底型号
            for (int i = 0; i < models.Count; i++)
            {
                BrandDeviceModel m = models[i];
                if (m == null || !m.Id.EndsWith("-generic", StringComparison.OrdinalIgnoreCase) || m.Keywords == null) continue;
                for (int k = 0; k < m.Keywords.Length; k++)
                {
                    string kw = BrandText.Normalize(m.Keywords[k]);
                    if (kw.Length < 2) continue;
                    int idx = norm.IndexOf(kw, StringComparison.Ordinal);
                    while (idx >= 0)
                    {
                        if (IsBrandAliasKeyword(m, kw) || !IsBlockedBoundary(norm, idx, kw.Length))
                        {
                            int sc = kw.Length;
                            if (norm == kw) sc += 1000;
                            if (sc > bestScore) { best = m; bestScore = sc; }
                            break;
                        }
                        idx = norm.IndexOf(kw, idx + 1, StringComparison.Ordinal);
                    }
                }
            }
            return best;
        }

        public static string ResolveVidPid(DeviceState d)
        {
            if (d == null) return "";
            string direct = NormVidPid(d.VidPid);
            if (direct.Length > 0) return direct;
            string cacheKey = (!string.IsNullOrEmpty(d.Key) ? d.Key : "") + "|" + (d.Name ?? "");
            lock (_sync)
            {
                DateTime t;
                if (_vidCacheUtc.TryGetValue(cacheKey, out t) && (DateTime.UtcNow - t).TotalSeconds < 5)
                {
                    string cached;
                    if (_vidCache.TryGetValue(cacheKey, out cached)) return cached;
                }
            }
            string found = "";
            try
            {
                List<ExternalDeviceInfo> list = ExternalDeviceFinder.EnumeratePresent();
                for (int i = 0; i < list.Count; i++)
                {
                    ExternalDeviceInfo info = list[i];
                    if (info == null) continue;
                    if ((!string.IsNullOrEmpty(d.Key) && string.Equals(info.Key, d.Key, StringComparison.OrdinalIgnoreCase))
                        || (!string.IsNullOrEmpty(d.Name) && string.Equals(info.Name, d.Name, StringComparison.OrdinalIgnoreCase)))
                    {
                        found = NormVidPid(info.VidPid);
                        if (found.Length > 0) break;
                    }
                }
            }
            catch { }
            if (found.Length == 0)
            {
                try
                {
                    List<UsbAudioDeviceInfo> audios = UsbAudioDeviceFinder.EnumeratePresent();
                    for (int i = 0; i < audios.Count; i++)
                    {
                        UsbAudioDeviceInfo info = audios[i];
                        if (info == null) continue;
                        if ((!string.IsNullOrEmpty(d.Key) && string.Equals(info.Key, d.Key, StringComparison.OrdinalIgnoreCase))
                            || (!string.IsNullOrEmpty(d.Name) && string.Equals(info.Name, d.Name, StringComparison.OrdinalIgnoreCase)))
                        {
                            found = NormVidPid(info.VidPid);
                            if (found.Length > 0) break;
                        }
                    }
                }
                catch { }
            }
            lock (_sync)
            {
                _vidCache[cacheKey] = found;
                _vidCacheUtc[cacheKey] = DateTime.UtcNow;
            }
            return found;
        }

        private static GamepadBrandProfile ProfileOf(BrandDeviceModel m)
        {
            if (m == null) return null;
            GamepadBrandProfile p;
            return _brands.TryGetValue(m.Brand ?? "", out p) ? p : null;
        }

        private static GamepadModelExtra ExtraOf(BrandDeviceModel m)
        {
            if (m == null) return null;
            GamepadModelExtra e;
            return _extras.TryGetValue(m.Id ?? "", out e) ? e : null;
        }

        private static string Trim(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }

        private static string[] ExtraInfo(BrandDeviceModel m)
        {
            List<string> lines = new List<string>();
            if (m == null)
            {
                lines.Add("未自动匹配型号：可从型号库手动选择品牌 / 型号");
                lines.Add("也可点击「驱动与信息」按当前设备名联网检索驱动与说明");
                return lines.ToArray();
            }
            GamepadBrandProfile p = ProfileOf(m);
            GamepadModelExtra e = ExtraOf(m);
            if (string.Equals(m.Id, "rog-centurion71", StringComparison.OrdinalIgnoreCase))
            {
                lines.Add("官方安装包：HSROGCenturionEJQDv1117.exe（1.1.17，已提取 INF 核对）");
                lines.Add("驱动版本：8.12.12.254（2016-11-24）· A-Volute Nahimic sAPO");
                lines.Add("硬件 ID：USB\\VID_0B05&PID_1815&MI_00 · 点击「驱动与信息」查看本机安装包");
                return lines.ToArray();
            }
            if (p != null && !string.IsNullOrEmpty(p.OfficialLabel))
                lines.Add("官方入口：" + p.OfficialLabel);
            if (e != null && !string.IsNullOrEmpty(e.DriverMeta))
                lines.Add("驱动资料：" + e.DriverMeta + " · " + Trim(e.DriverTitle, 30));
            else if (e != null && !string.IsNullOrEmpty(e.ModelPageUrl))
                lines.Add("驱动之家：已收录型号专页，可查看驱动 / 固件版本与下载页");
            else
                lines.Add("驱动资料：由官方入口与联网查找获取最新版本");
            if (string.Equals(m.Brand ?? "", "致动 ZD", StringComparison.Ordinal))
                lines.Add("网页驱动：hub.zd2015.com（Chrome / Edge，USB 直连）· PC/APP：zd2015.com/qudong");
            else
                lines.Add("点击「驱动与信息」打开官方 / 驱动下载入口，并联网查找最新驱动与说明");
            return lines.ToArray();
        }

        private static void OpenDriverInfo(BrandDeviceModel model, string deviceName, IWin32Window owner)
        {
            DriverLookupSpec ls = BuildLookupSpec(model, deviceName);
            DriverLinksForm f = new DriverLinksForm(ls);
            try { if (owner != null) f.Show(owner); else f.Show(); } catch { f.ShowDialog(); }
        }

        public static DriverLookupSpec BuildLookupSpec(BrandDeviceModel model, string deviceName)
        {
            GamepadBrandProfile p = ProfileOf(model);
            GamepadModelExtra e = ExtraOf(model);
            DriverLookupSpec spec = new DriverLookupSpec();
            spec.IconText = "驱";
            spec.Title = "驱动与信息";
            bool rog = model != null && string.Equals(model.Id, "rog-centurion71", StringComparison.OrdinalIgnoreCase);
            bool zd = model != null && string.Equals(model.Brand ?? "", "致动 ZD", StringComparison.Ordinal);
            if (model != null) spec.Subtitle = model.Name + " · " + model.Brand;
            else spec.Subtitle = "未匹配型号 · " + (string.IsNullOrEmpty(deviceName) ? "游戏手柄" : deviceName);

            List<string> lines = new List<string>();
            List<DriverLinkItem> links = new List<DriverLinkItem>();
            string query = "";

            if (rog)
            {
                query = "ASUS ROG Centurion 7.1 游戏耳机 驱动 8.12.12.254 Nahimic 下载";
                lines.Add("官方安装包：ROG71_Setup_1.1.17.exe（118 MB）· 本机 D:\\下载\\HSROGCenturionEJQDv1117.exe");
                lines.Add("驱动版本：8.12.12.254（2016-11-24）· 发布厂商 A-Volute / ASUSTeK · Class=MEDIA");
                lines.Add("硬件 ID：USB\\VID_0B05&PID_1815&MI_00 · 安装 Nahimic Virtual Home Theater sAPO");
                lines.Add("安装提示：INF 要求使用 USB 2.0 模式连接并移除旧 ASUS Phoebus 驱动；插件不会自动运行安装包");
                if (p != null) links.Add(new DriverLinkItem { Label = p.OfficialLabel, Url = p.OfficialUrl });
                links.Add(new DriverLinkItem { Label = "查看本机安装包", LocalPath = (e != null ? e.LocalPackagePath : "") });
                if (p != null) links.Add(new DriverLinkItem { Label = "驱动之家 ASUS 品牌页", Url = p.MyDriversUrl });
                links.Add(new DriverLinkItem { Label = "浏览器搜索", Url = "https://www.bing.com/search?q=" + Uri.EscapeDataString(query) });
            }
            else if (zd)
            {
                bool hubSupported = e != null && !string.IsNullOrEmpty(e.WebHubUrl);
                query = (model.Name ?? "致动 手柄") + " 驱动 固件 hub.zd2015.com 说明书 下载";
                lines.Add("网页驱动：hub.zd2015.com（USB 数据线直连，勿用 USB HUB；Chrome / Edge 打开后点 Connect）");
                lines.Add("官方软件：致动游戏地带 PC / APP 下载（zd2015.com/qudong）· 说明书中心（zd2015.com/page81）");
                if (hubSupported)
                    lines.Add("本型号：支持致动网页驱动 HUB（官方页面 / 说明书标注）");
                else
                    lines.Add("本型号：建议使用致动游戏地带 PC / APP 配置，或打开 HUB 页确认当前固件支持型号");
                lines.Add("说明：官方 HUB 支持的型号以其页面实时显示为准；如无法连接请先更新固件或查看说明书");
                links.Add(new DriverLinkItem { Label = "打开致动网页驱动 HUB", Url = "https://hub.zd2015.com/" });
                links.Add(new DriverLinkItem { Label = "PC / APP 软件下载", Url = "https://www.zd2015.com/qudong" });
                links.Add(new DriverLinkItem { Label = "说明书中心", Url = "https://www.zd2015.com/page81" });
                links.Add(new DriverLinkItem { Label = "浏览器搜索", Url = "https://www.bing.com/search?q=" + Uri.EscapeDataString(query) });
            }
            else if (model != null)
            {
                query = model.Name + " 驱动 固件 官方下载";
                if (p != null && !string.IsNullOrEmpty(p.OfficialLabel))
                    lines.Add("官方入口：" + p.OfficialLabel);
                if (e != null && !string.IsNullOrEmpty(e.DriverMeta))
                    lines.Add("驱动资料：" + e.DriverMeta + " · " + Trim(e.DriverTitle, 42));
                else if (e != null && !string.IsNullOrEmpty(e.ModelPageUrl))
                    lines.Add("驱动之家：已收录型号专页，可查看最新驱动 / 固件版本与下载页");
                else
                    lines.Add("驱动资料：由官方入口与联网查找获取最新版本");
                if (p != null && !string.IsNullOrEmpty(p.Note)) lines.Add(Trim(p.Note, 62));
                lines.Add("联网查找：点击「联网查找」按当前型号检索最新驱动、固件与安装说明；下载前请核对型号与系统版本");
                if (p != null && !string.IsNullOrEmpty(p.OfficialUrl))
                    links.Add(new DriverLinkItem { Label = p.OfficialLabel, Url = p.OfficialUrl });
                if (e != null && !string.IsNullOrEmpty(e.DriverUrl))
                    links.Add(new DriverLinkItem { Label = "打开驱动下载页", Url = e.DriverUrl });
                if (e != null && !string.IsNullOrEmpty(e.ExtraUrl))
                    links.Add(new DriverLinkItem { Label = e.ExtraLabel, Url = e.ExtraUrl });
                if (e != null && !string.IsNullOrEmpty(e.ModelPageUrl))
                    links.Add(new DriverLinkItem { Label = "驱动之家型号页", Url = e.ModelPageUrl });
                if (p != null && !string.IsNullOrEmpty(p.MyDriversUrl))
                    links.Add(new DriverLinkItem { Label = "驱动之家品牌列表", Url = p.MyDriversUrl });
                if (p != null && p.ExtraLinks != null)
                {
                    for (int i = 0; i < p.ExtraLinks.Count && links.Count < 6; i++)
                        links.Add(p.ExtraLinks[i]);
                }
                links.Add(new DriverLinkItem { Label = "浏览器搜索", Url = "https://www.bing.com/search?q=" + Uri.EscapeDataString(query) });
            }
            else
            {
                string dn = string.IsNullOrEmpty(deviceName) ? "游戏手柄" : deviceName;
                query = dn + " 游戏手柄 驱动 官方下载 固件";
                lines.Add("当前设备：" + dn);
                lines.Add("未自动匹配到型号库中的具体型号，可直接按设备名联网查找驱动与说明");
                lines.Add("也可返回上一页后从型号库手动选择品牌 / 型号（例如 北通、飞智、盖世小鸡、八位堂、致动、Xbox、DualSense）");
                links.Add(new DriverLinkItem { Label = "浏览器搜索", Url = "https://www.bing.com/search?q=" + Uri.EscapeDataString(query) });
            }

            // 控制摘要行数与按钮数量，避免窗口内容溢出
            while (lines.Count > 4) lines.RemoveAt(3);
            if (links.Count > 6) links.RemoveRange(6, links.Count - 6);
            // 过滤掉空的 LocalPath 链接
            for (int i = links.Count - 1; i >= 0; i--)
            {
                if (links[i] == null || (string.IsNullOrEmpty(links[i].Url) && string.IsNullOrEmpty(links[i].LocalPath)))
                    links.RemoveAt(i);
            }
            spec.SummaryLines = lines.ToArray();
            spec.Links = links;
            spec.Query = query;
            spec.AutoSearch = true;
            spec.SearchIntro = "正在按「" + query + "」检索驱动与说明；请核对兼容型号后再下载安装。";
            return spec;
        }

        /// <summary>供自检 / 数据探针使用：返回型号 + 官方 / 驱动链接结构。</summary>
        public static DriverLookupSpec Describe(string modelId, string deviceName)
        {
            return BuildLookupSpec(FindById(modelId), deviceName);
        }
    }
}