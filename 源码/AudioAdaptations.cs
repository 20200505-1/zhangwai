using System;
using System.Collections.Generic;
using System.Text;

namespace PeripheralBattery
{
    /// <summary>单个音响/耳机品牌的适配条目：识别关键词、官方客户端/驱动信息与功能说明。</summary>
    public sealed class AudioAdaptation
    {
        public string Key = "";
        public string Brand = "";
        public bool Speaker;
        public string[] Keywords = new string[0];
        public string DriverName = "";
        public string DriverUrl = "";
        public string Features = "";
        public string SupportUrl = "";
        public string Status = "";
        public string Notes = "";
    }

    /// <summary>
    /// 音响 / 耳机适配目录：
    /// 根据蓝牙设备名识别品牌与类型，给出官方客户端（驱动）名称、官方支持页与可用功能说明；
    /// 未命中具体品牌时也提供通用适配资料，并生成联网搜索驱动的入口。
    /// </summary>
    public static class AudioAdaptationCatalog
    {
        private static readonly List<AudioAdaptation> Entries = BuildEntries();

        public static string DriverSearchUrl(string deviceName)
        {
            string q = ((deviceName ?? "").Trim()) + " 官方驱动 客户端 下载";
            return "https://www.so.com/s?q=" + Uri.EscapeDataString(q);
        }

        /// <summary>v18.20：必应搜索入口（与 360 搜索并列的联网搜索源）。</summary>
        public static string BingDriverSearchUrl(string deviceName)
        {
            string q = ((deviceName ?? "").Trim()) + " 官方驱动 客户端 下载";
            return "https://www.bing.com/search?q=" + Uri.EscapeDataString(q);
        }

        public static AudioAdaptation Match(string name, DeviceKind kind)
        {
            string low = (name ?? "").ToLowerInvariant();
            if (low.Length == 0) return null;
            bool speaker = kind == DeviceKind.Speaker;
            AudioAdaptation best = null;
            int bestScore = 0;
            for (int i = 0; i < Entries.Count; i++)
            {
                AudioAdaptation e = Entries[i];
                if (e.Speaker != speaker) continue;
                int score = 0;
                for (int k = 0; k < e.Keywords.Length; k++)
                {
                    string kw = e.Keywords[k];
                    if (kw.Length > 0 && low.Contains(kw) && kw.Length > score) score = kw.Length;
                }
                if (score > bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

        /// <summary>为音响/耳机生成内置适配资料（品牌、官方客户端、支持功能、官方页面）。</summary>
        public static DeviceProfile BuildProfile(string name, DeviceKind kind)
        {
            return BuildProfile(name, kind, null);
        }

        /// <summary>同上，可指定连接类别（例如 USB / 2.4G 耳机、USB 音响），避免把 USB 音频写成蓝牙。</summary>
        public static DeviceProfile BuildProfile(string name, DeviceKind kind, string categoryOverride)
        {
            bool speaker = kind == DeviceKind.Speaker;
            string displayName = string.IsNullOrEmpty(name) ? "音频设备" : name.Trim();
            string category = !string.IsNullOrEmpty(categoryOverride) ? categoryOverride : (speaker ? "蓝牙音响" : "蓝牙耳机");
            AudioAdaptation a = Match(displayName, speaker ? DeviceKind.Speaker : DeviceKind.Headset);
            string searchUrl = DriverSearchUrl(displayName);

            DeviceProfile p = new DeviceProfile();
            p.Key = DeviceProfileStore.CompactKey(displayName);
            p.Model = displayName;
            p.Category = category;
            p.Adaptation = true;
            p.AutoCollected = true;
            p.Verified = false;
            if (a != null)
            {
                p.Brand = a.Brand;
                p.DriverName = string.IsNullOrEmpty(a.DriverName) ? "官方驱动 / 客户端" : a.DriverName;
                p.DriverUrl = !string.IsNullOrEmpty(a.DriverUrl) ? a.DriverUrl : (!string.IsNullOrEmpty(a.SupportUrl) ? a.SupportUrl : searchUrl);
                p.DriverStatus = string.IsNullOrEmpty(a.Status) ? "官方客户端" : a.Status;
                p.DriverSearchUrl = searchUrl;
                p.Summary = category + " · " + a.Brand + " · " + ShortDriverLabel(p.DriverName);
                p.Description = !string.IsNullOrEmpty(a.Notes)
                    ? a.Notes
                    : "已识别为 " + a.Brand + " " + category + "：官方客户端为「" + p.DriverName + "」，用于固件更新、音效/降噪等设置；本软件不自动下载或安装第三方驱动。";
                AddFact(p, "品牌", a.Brand);
                AddFact(p, "设备类型", category);
                AddFact(p, "适配驱动", p.DriverName);
                if (!string.IsNullOrEmpty(a.Features)) AddFact(p, "支持功能", a.Features);
                if (!string.IsNullOrEmpty(p.DriverStatus)) AddFact(p, "适配状态", p.DriverStatus);
                if (!string.IsNullOrEmpty(a.SupportUrl)) AddSource(p, a.Brand + " 官方支持页", a.SupportUrl);
                if (!string.IsNullOrEmpty(p.DriverUrl) && p.DriverUrl != a.SupportUrl && p.DriverUrl != searchUrl)
                    AddSource(p, p.DriverName + "（官方页面）", p.DriverUrl);
                AddSource(p, "360搜索：" + displayName + " 驱动", searchUrl);
                AddSource(p, "必应搜索：" + displayName + " 驱动", BingDriverSearchUrl(displayName));
                if (string.Equals(a.Key, "apple", StringComparison.OrdinalIgnoreCase)) AppleCatalog.EnrichAudioProfile(p, displayName);
                // v1.0.3：西伯利亚按具体型号与硬件 ID 给权威资料；标准版 K03S 与 X HUB 型号严格区分
                if (string.Equals(a.Key, "xiberia", StringComparison.OrdinalIgnoreCase))
                    p = XiberiaDevices.EnrichProfile(p, displayName, "");
            }
            else
            {
                p.Brand = "";
                p.DriverName = "官方驱动 / 客户端（联网查找）";
                p.DriverUrl = searchUrl;
                p.DriverStatus = "待联网匹配";
                p.DriverSearchUrl = searchUrl;
                p.Summary = category + " · 适配资料";
                p.Description = "已识别为" + category + "，暂未匹配到内置品牌客户端条目；点击「联网查找驱动」会自动搜索官方驱动/客户端页面，点击「联网搜索并更新资料」可补充该型号的规格参数。";
                AddFact(p, "设备类型", category);
                AddFact(p, "适配驱动", "官方驱动 / 客户端（联网查找）");
                AddFact(p, "适配状态", "待联网匹配");
                AddSource(p, "360搜索：" + displayName + " 驱动", searchUrl);
                AddSource(p, "必应搜索：" + displayName + " 驱动", BingDriverSearchUrl(displayName));
            }
            // 同类软件兼容目录 + 品牌官方入口（BatteryHub / HeadsetControl）：仅补充事实/来源，占位驱动才回填
            try { CompatSupportCatalog.Shared.EnrichProfile(p, "", displayName, speaker ? DeviceKind.Speaker : DeviceKind.Headset); } catch { }
            return p;
        }

        /// <summary>把联网检索回来的资料整理成 USB 音频设备语义（复制一份，不污染共享缓存中的同名蓝牙设备条目）。</summary>
        public static DeviceProfile AsUsbAudioProfile(DeviceProfile src, DeviceKind kind)
        {
            string cat = kind == DeviceKind.Speaker ? "USB 音响" : "USB / 2.4G 耳机";
            if (src == null) return BuildProfile("", kind, cat);
            if (string.Equals(src.Category, cat, StringComparison.Ordinal)) return src;
            DeviceProfile p = new DeviceProfile();
            p.Key = src.Key; p.Brand = src.Brand; p.Model = src.Model;
            p.Category = cat;
            p.Summary = string.IsNullOrEmpty(src.Summary) ? cat : src.Summary.Replace("蓝牙耳机", cat).Replace("蓝牙音响", cat);
            p.Description = (src.Description ?? "").Replace("蓝牙耳机", cat).Replace("蓝牙音响", cat);
            p.Facts = new List<DeviceFact>();
            if (src.Facts != null)
                for (int i = 0; i < src.Facts.Count; i++)
                    if (src.Facts[i] != null)
                        p.Facts.Add(new DeviceFact(src.Facts[i].Label, (src.Facts[i].Value ?? "").Replace("蓝牙耳机", cat).Replace("蓝牙音响", cat)));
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

        private static string ShortDriverLabel(string driverName)
        {
            if (string.IsNullOrEmpty(driverName)) return "官方客户端";
            int cut = driverName.IndexOf('（');
            if (cut > 0) return driverName.Substring(0, cut).Trim();
            cut = driverName.IndexOf('(');
            if (cut > 0) return driverName.Substring(0, cut).Trim();
            return driverName.Length > 18 ? driverName.Substring(0, 18) : driverName;
        }

        private static void AddFact(DeviceProfile p, string label, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            for (int i = 0; i < p.Facts.Count; i++)
                if (string.Equals(p.Facts[i].Label, label, StringComparison.OrdinalIgnoreCase)) return;
            p.Facts.Add(new DeviceFact(label, value));
        }

        private static void AddSource(DeviceProfile p, string title, string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            for (int i = 0; i < p.Sources.Count; i++)
                if (string.Equals(p.Sources[i].Url, url, StringComparison.OrdinalIgnoreCase)) return;
            p.Sources.Add(new DeviceSource(title, url));
        }

        private static AudioAdaptation E(string key, string brand, bool speaker, string keywordsCsv,
            string driverName, string driverUrl, string features, string supportUrl, string status, string notes)
        {
            AudioAdaptation a = new AudioAdaptation();
            a.Key = key; a.Brand = brand; a.Speaker = speaker;
            a.Keywords = keywordsCsv.Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            a.DriverName = driverName; a.DriverUrl = driverUrl; a.Features = features;
            a.SupportUrl = supportUrl; a.Status = status; a.Notes = notes;
            return a;
        }

        private static List<AudioAdaptation> BuildEntries()
        {
            List<AudioAdaptation> l = new List<AudioAdaptation>();
            // ── 耳机 / 头戴 ──
            l.Add(E("apple", "Apple", false, "airpods|powerbeats|beats|apple 耳机|apple耳机|apple",
                "掌外内置 Apple BLE 广播驱动（Proximity Pairing 0x07）", "https://support.apple.com/zh-cn/airpods",
                "左耳 / 右耳 / 充电盒分项电量 · 充电与盒内状态 · AirPods 与 Beats 全系",
                "https://www.apple.com.cn/airpods/", "已适配电量（掌外内置 · 10% 步进；AirPods 可选用原生直连切换降噪与 H2 功能）",
                "Apple AirPods / AirPods Pro / AirPods Max 与 Beats 耳机在 Windows 上使用系统蓝牙免驱播放；掌外内置 Apple BLE 广播驱动，可直接解析苹果邻近配对广播中的左耳、右耳、充电盒分项电量与充电/盒内状态（每 10% 一档），耳机拿出/放回充电盒后设置页实时同步。降噪 / 通透 / 自适应 / 关闭及 H2 智能功能可在设备设置页由掌外自研 AirPods 直连引擎（WinUSB + usbip-win2 + L2CAP 0x1001，按需启动、无控制台、不依赖 airpods-hci-service）控制；首次启用按需下载并安装官方签名 usbip-win2 组件（保持 Secure Boot 开启、无需 Test Mode），MediaTek 13D3:3563 适配器仅支持 BLE 电量模式。固件更新与查找仍需搭配 Apple 设备。"));
            l.Add(E("sony-wisp500", "Sony", false, "wi-sp500|wi sp500|wisp500",
                "无需专用客户端（标准蓝牙 4.2 音频）", "https://service.sony.com.cn/products/pa/WI-SP500.html",
                "A2DP 音乐播放 · AVRCP 播放控制 · HFP/HSP 免提通话 · NFC 一触即连 · IPX4 防泼溅（无专用 App / 无 EQ 降噪写入）",
                "https://service.sony.com.cn/products/pa/WI-SP500.html", "标准蓝牙控制（媒体键 / 系统音量）",
                "索尼 WI-SP500 为 2018 年发布的开放型运动蓝牙耳机：13.5 mm 开放型动圈单元、约 18 g 轻量颈挂设计、IPX4 防汗防泼溅、蓝牙 4.2（SBC/AAC，A2DP/AVRCP/HFP/HSP）、NFC 一触即连，音乐/通话最长 8 小时，待机最长 200 小时，充电约 2 小时（充电 15 分钟约可播放 60 分钟）。官方未提供 Sound Connect / Headphones Connect 适配，没有 App 均衡器、降噪或固件写入通道；本软件提供 Windows 标准媒体键与播放端点音量/静音控制。"));
            l.Add(E("sony-headset", "Sony", false, "wi-sp|wi-c|wi-1000|wi-|wh-1000|wh-ch|wh-|wf-1000|wf-c|wf-|linkbuds|inzone|sony|索尼",
                "Sony | Sound Connect（原 Headphones Connect）", "https://www.sony.com/electronics/support/headphones",
                "降噪/环境音 · EQ 均衡器 · 固件与电量查看（视型号）",
                "https://www.sony.com/electronics/support/headphones", "官方客户端",
                "Sony 耳机官方客户端为 Sound Connect（INZONE 游戏耳机使用 INZONE Hub）；Windows 下部分型号支持客户端调音，电量同步自 Windows 或兼容引擎。"));
            l.Add(E("bose-headset", "Bose", false, "quietcomfort|qc35|qc45|qc ultra|bose 700|bose",
                "Bose 音乐 / Bose Connect（官方）", "https://www.bose.cn/support",
                "降噪/模式切换 · EQ · 固件更新",
                "https://www.bose.cn/support", "官方客户端",
                "Bose 耳机官方客户端为 Bose 音乐（旧款使用 Bose Connect），用于降噪、音效与固件更新；Windows 电量由系统或兼容引擎读取。"));
            l.Add(E("huawei", "华为", false, "freebuds|freeclip|free lace|huawei|华为",
                "华为智慧生活 + 本软件内置 FreeBuds 控制（SPP）", "https://consumer.huawei.com/cn/support/",
                "FreeBuds Pro 2 已适配本软件：降噪 / 降噪强度 / 音效 / 手势；其余型号支持电量与适配资料",
                "https://consumer.huawei.com/cn/support/", "已适配控制（FreeBuds Pro 2）",
                "华为 FreeBuds 系列由 Windows 蓝牙电量或内置 SPP 协议读取；FreeBuds Pro 2 可在本软件「设备设置」里直接修改降噪与手势，无需安装华为电脑管家。"));
            l.Add(E("honor", "荣耀", false, "honor|荣耀",
                "荣耀智慧空间（官方）", "https://www.honor.com/cn/support/",
                "降噪/音效 · 固件更新 · 设备电量",
                "https://www.honor.com/cn/support/", "官方客户端",
                "荣耀耳机官方客户端为荣耀智慧空间；Windows 下由本软件读取系统蓝牙电量并提供适配资料。"));
            l.Add(E("xiaomi", "小米 / Redmi", false, "redmi|xiaomi|小米|红米",
                "小米耳机 App / 小米澎湃智联（官方）", "https://www.mi.com/support/",
                "降噪/音效 · 固件更新 · 弹窗连接",
                "https://www.mi.com/support/", "官方客户端",
                "小米 / Redmi 耳机官方客户端为小米耳机 App（部分型号使用小米澎湃智联）；Windows 电量由系统蓝牙或兼容引擎读取。"));
            l.Add(E("iqoo", "iQOO / vivo", false, "iqoo|vivo|tws 1e",
                "Windows 系统蓝牙免驱（手机端 iQOO 耳机 App）", "https://shop.vivo.com.cn/product/10009286",
                "智能主动降噪 · 11mm 动圈 · 蓝牙 5.3 双设备连接 · 55ms 全链路游戏低延迟 · IP54 防尘防水 · 44 小时综合续航",
                "https://shop.vivo.com.cn/product/10009286", "已适配电量（Windows 系统蓝牙免驱）",
                "iQOO TWS 1e 官方未提供 Windows 电脑端控制客户端或 PC 驱动；Windows 下使用标准蓝牙音频免驱连接，掌外读取并显示 Windows 系统蓝牙电量与型号资料。主动降噪、音效、游戏低延迟等设置需在 iQOO / vivo 手机端「iQOO 耳机 App」中调整。"));
            l.Add(E("edifier", "漫步者", false, "edifier|lollipods|neobuds|漫步者",
                "Edifier Connect（官方）", "https://www.edifier.com/cn/zh/support",
                "EQ 音效 · 降噪 · 固件更新",
                "https://www.edifier.com/cn/zh/support", "官方客户端",
                "漫步者耳机官方客户端为 Edifier Connect；Windows 下由本软件提供电量与适配资料，不自动下载驱动。"));
            l.Add(E("sennheiser", "Sennheiser", false, "sennheiser|momentum|accentum|森海塞尔",
                "Smart Control（森海塞尔官方）", "https://www.sennheiser-hearing.com/zh-CN/support/",
                "EQ 均衡器 · 降噪 · 固件更新",
                "https://www.sennheiser-hearing.com/zh-CN/support/", "官方客户端",
                "森海塞尔耳机官方客户端为 Smart Control；Windows 电量由系统蓝牙或兼容引擎读取。"));
            l.Add(E("soundcore", "Anker Soundcore", false, "soundcore|anker|声阔",
                "Soundcore App（官方）", "https://www.soundcore.com/pages/support",
                "EQ · 降噪 · 固件更新",
                "https://www.soundcore.com/pages/support", "官方客户端",
                "Anker Soundcore / 声阔耳机官方客户端为 Soundcore App；Windows 下由本软件读取电量与适配资料。"));
            l.Add(E("marshall", "Marshall", false, "marshall|major|minor|mode eq|马歇尔",
                "Marshall Bluetooth（官方）", "https://www.marshall.com/cn/zh/support",
                "EQ · 固件更新 · 电量",
                "https://www.marshall.com/cn/zh/support", "官方客户端",
                "Marshall 耳机官方客户端为 Marshall Bluetooth；Windows 电量由系统蓝牙或兼容引擎读取。"));
            l.Add(E("jlab", "JLab", false, "jlab",
                "JLab 官方 App", "https://www.jlab.com/pages/help",
                "EQ · 固件更新 · 电量",
                "https://www.jlab.com/pages/help", "官方客户端",
                "JLab 耳机官方客户端为 JLab App；Windows 下由本软件读取电量并展示适配资料。"));
            l.Add(E("jbl-quantum", "JBL", false, "quantum",
                "JBL QuantumENGINE（PC 官方客户端）", "https://www.jbl.com/support.html",
                "QuantumSURROUND 空间音效 · EQ · 麦克风降噪 · 灯效与固件更新（PC 端）",
                "https://www.jbl.com/support.html", "官方 PC 客户端",
                "JBL Quantum 系列游戏耳机在 Windows 上使用官方 JBL QuantumENGINE 客户端调节空间音效、EQ 与麦克风；电量由系统蓝牙或兼容引擎读取。"));
            l.Add(E("jbl-headset", "JBL", false, "tune|reflect|vibe|endurance|tour|live|wave|jbl",
                "JBL Headphones（官方 App）", "https://www.jbl.com/support.html",
                "主动降噪/环境音 · EQ 均衡器 · 智能手势 · 固件更新（手机 App）；Windows 下读取系统电量与适配资料",
                "https://www.jbl.com/support.html", "官方客户端",
                "JBL 耳机（Tune / Live / Tour / Vibe / Endurance / Wave / Reflect 等）使用官方 JBL Headphones App 管理音效、降噪与固件；Windows 下本软件负责电量与设备资料，便携音响请使用 JBL Portable。"));
            l.Add(E("jbl-headset-other", "JBL", false, "jbl",
                "JBL Headphones（官方 App）", "https://www.jbl.com/support.html",
                "音效 · 固件更新（按型号）",
                "https://www.jbl.com/support.html", "官方客户端",
                "JBL 耳机官方客户端为 JBL Headphones App；Windows 下由本软件读取系统电量并展示适配资料。"));
            l.Add(E("logitech", "Logitech G", false, "logitech|astro|g733|g535|g435|g pro|pro x|罗技",
                "Logitech G HUB（官方）", "https://support.logi.com/",
                "音效 EQ · 麦克风 · 灯效 · 固件更新；部分型号电量由兼容引擎读取",
                "https://support.logi.com/", "官方客户端",
                "罗技 G 系列耳机可在 G HUB 中调整音效、麦克风与灯效；本软件通过兼容引擎读取支持的型号电量。"));
            l.Add(E("razer", "Razer", false, "razer|blackshark|kraken|barracuda|雷蛇",
                "Razer Synapse 雷云（官方）", "https://www.razer.com/cn-zh/support",
                "EQ · THX 空间音效 · 灯效 · 固件更新",
                "https://www.razer.com/cn-zh/support", "官方客户端",
                "雷蛇耳机在 Razer Synapse 雷云中管理音效与灯效；兼容引擎支持部分型号电量读取。"));
            l.Add(E("steelseries", "SteelSeries", false, "steelseries|arctis|nova|赛睿",
                "SteelSeries GG（官方）", "https://support.steelseries.com/",
                "Sonar 音效 · EQ · 降噪麦 · 固件更新",
                "https://support.steelseries.com/", "官方客户端",
                "赛睿耳机在 SteelSeries GG 中调整音效与麦克风；本软件通过兼容引擎读取支持型号的电量。"));
            l.Add(E("corsair", "Corsair", false, "corsair|virtuoso|void|海盗船",
                "Corsair iCUE（官方）", "https://www.corsair.com/cn/zh/support",
                "音效 EQ · 灯效 · 麦克风 · 固件更新",
                "https://www.corsair.com/cn/zh/support", "官方客户端",
                "海盗船耳机在 iCUE 中管理音效与灯效；本软件通过兼容引擎读取支持型号的电量。"));
            l.Add(E("hyperx", "HyperX", false, "hyperx|cloud|alpha",
                "HyperX NGENUITY（官方）", "https://hyperx.com/pages/support",
                "EQ · 电量 · 固件更新（视型号）",
                "https://hyperx.com/pages/support", "官方客户端",
                "HyperX 耳机在 NGENUITY 中更新固件与查看电量；其他型号由兼容引擎读取系统电量。"));
            l.Add(E("rog", "ASUS ROG", false, "rog|asus|华硕",
                "Armoury Crate（官方）", "https://rog.asus.com/cn/support/",
                "音效 · ANC · 灯效 · 固件更新",
                "https://rog.asus.com/cn/support/", "官方客户端",
                "华硕 ROG 耳机在 Armoury Crate 中管理音效与灯效；本软件读取系统/兼容引擎电量。"));
            l.Add(E("xiberia", "西伯利亚 XIBERIA", false, "xiberia|西伯利亚|k03s|k03|k06s|k05s|s21|gts68",
                "西伯利亚官方驱动（按具体型号匹配：标准版免驱 / X HUB / 旧版 7.1）", "https://www.xiberia.net/h-col-105.html",
                "Windows 播放音量 / 静音 · 麦克风增益 / 静音 · 默认音频设备切换；X HUB 型号的 PEQ / 7.1 / 预设 / OTA 通过官方客户端配置",
                "https://www.xiberia.net/h-col-105.html", "按型号版本匹配官方驱动（不混装）",
                "西伯利亚 XIBERIA 不同版本的驱动不通用：标准版 / 进阶版 K03S 使用 Windows USB Audio 免驱；X HUB 适用于 T10 系列、T7 系列、K03S V2 Pro、K03S 超竞版、K03 有线二代、K06S、S21 无线智充版、W30 等型号；K03S 无线版 7.1 使用早期 USB Gaming Headset 7.1 驱动。掌外按设备名与 VID:PID 精确匹配型号，只对需要 X HUB 的型号自动下载官方安装包，并为所有版本提供可直接回读的 Windows 播放 / 麦克风控制。通用 USB 音频没有标准电量上报协议，不伪造电量读数。"));
            l.Add(E("atk", "ATK / VXE", false, "atk|vxe|vgn",
                "ATK V HUB（官方）", "https://www.atk.store/",
                "EQ · 固件更新 · 电量",
                "https://www.atk.store/", "官方客户端",
                "ATK / VXE 耳机官方工具为 ATK V HUB；本软件通过兼容引擎读取受支持型号的电量。"));
            l.Add(E("tribit", "Tribit", false, "tribit",
                "Tribit 官方 App", "https://www.tribit.com/pages/support",
                "EQ · 固件更新",
                "https://www.tribit.com/pages/support", "官方客户端",
                "Tribit 耳机官方客户端为 Tribit App；Windows 下由本软件读取电量并展示适配资料。"));
            l.Add(E("baseus", "Baseus", false, "baseus|倍思",
                "Baseus 官方 App", "https://www.baseus.com/pages/support",
                "降噪 · EQ · 固件更新",
                "https://www.baseus.com/pages/support", "官方客户端",
                "倍思耳机官方客户端为 Baseus App；Windows 下由本软件读取电量与适配资料。"));
            l.Add(E("ugreen", "UGREEN", false, "ugreen|绿联",
                "UGREEN 官方 App", "https://www.ugreen.com/pages/support",
                "降噪 · EQ · 固件更新",
                "https://www.ugreen.com/pages/support", "官方客户端",
                "绿联耳机官方客户端为 UGREEN App；Windows 下由本软件读取电量与适配资料。"));

            // ── 音响 ──
            l.Add(E("jbl-speaker", "JBL", true, "flip|charge|xtreme|boombox|pulse|partybox|go 3|go 4|go3|go4|jblgo|jbl",
                "JBL Portable（官方 App）", "https://www.jbl.com/support.html",
                "均衡器 · 按键提示音 · PartyBoost 串联（本软件已支持）· 灯效 · 固件更新（官方 App）；蓝牙 LE 型号可由本软件通过 BLE 广播 + GATT 设备信息（AA 11 00）读取电量；Flip 6 支持常驻 BLE 广播粗电量、Windows AVRCP 音量/静音，以及经 BLE 侧官方 GATT 的 SimpleEQ / Feedback Tone / PartyBoost 开关与角色读取",
                "https://www.jbl.com/support.html", "设备资料",
                "JBL 便携音响官方客户端为 JBL Portable（手机端）；已内置 JBL 全系列 39 款产品配置（PID / 协议 / 固件平台 / 功能）。本软件已移植开源项目 Sumi/JBLControl 的 JBL 蓝牙 LE 方案：监听 Harman 广播识别音箱，短暂连接自定义 GATT 服务并发送 AA 11 00 读取真实电量，名单覆盖 27 个 PID；其中走蓝牙 LE 的型号（Go 4、Flip 7、Charge 5/6、Xtreme 4、Clip 5 等）可在 Windows 读取。走经典蓝牙 GATT 的型号（Flip 6、Pulse 5、Boombox 2/3）中，Flip 6 额外支持常驻监听 BLE 广播读取 3 位粗电量档位（约 60%–70%，界面显示 ≈65%）、Windows AVRCP 系统音量/静音，并已实测经 BLE 侧同一 JBL 自定义 GATT 服务读写官方 SimpleEQ、Feedback Tone 与 PartyBoost（角色读取 23/22、开关 106/107）；精确 GATT 电量仍受 Windows 经典蓝牙 GATT 限制，不伪造读数。"));
            l.Add(E("sony-speaker", "Sony", true, "srs-|sony|索尼",
                "Sony | Music Center（官方）", "https://www.sony.com/electronics/support/audio-components",
                "音效 · 灯光 · 固件更新",
                "https://www.sony.com/electronics/support/audio-components", "官方客户端",
                "Sony 音响官方客户端为 Music Center；Windows 下本软件展示设备资料与适配信息。"));
            l.Add(E("bose-speaker", "Bose", true, "soundlink|bose",
                "Bose 音乐 / Bose Connect（官方）", "https://www.bose.cn/support",
                "音效 · 多音箱联动 · 固件更新",
                "https://www.bose.cn/support", "官方客户端",
                "Bose 音响官方客户端为 Bose 音乐（旧款 Bose Connect）；Windows 下本软件展示设备资料与适配信息。"));
            l.Add(E("marshall-speaker", "Marshall", true, "emberton|stanmore|kilburn|willen|middleton|marshall|马歇尔",
                "Marshall Bluetooth（官方）", "https://www.marshall.com/cn/zh/support",
                "EQ · 固件更新 · 多设备连接",
                "https://www.marshall.com/cn/zh/support", "官方客户端",
                "Marshall 音响官方客户端为 Marshall Bluetooth；Windows 下本软件展示设备资料与适配信息。"));
            l.Add(E("soundcore-speaker", "Anker Soundcore", true, "motion|boom|soundcore|anker|声阔",
                "Soundcore App（官方）", "https://www.soundcore.com/pages/support",
                "EQ · 灯光 · 固件更新",
                "https://www.soundcore.com/pages/support", "官方客户端",
                "Anker Soundcore 音响官方客户端为 Soundcore App；Windows 下本软件展示设备资料与适配信息。"));
            l.Add(E("edifier-speaker", "漫步者", true, "edifier|漫步者",
                "Edifier Connect（官方）", "https://www.edifier.com/cn/zh/support",
                "EQ · 灯光 · 固件更新",
                "https://www.edifier.com/cn/zh/support", "官方客户端",
                "漫步者音响官方客户端为 Edifier Connect；Windows 下本软件展示设备资料与适配信息。"));
            l.Add(E("tribit-speaker", "Tribit", true, "stormbox|tribit",
                "Tribit 官方 App", "https://www.tribit.com/pages/support",
                "EQ · 灯光 · 固件更新",
                "https://www.tribit.com/pages/support", "官方客户端",
                "Tribit 音响官方客户端为 Tribit App；Windows 下本软件展示设备资料与适配信息。"));
            // v18.40：小度智能音箱（依据官方小度 App v6.1.1 分析与音箱本机 DuerOS-Render 实测接入）
            l.Add(E("xiaodu-speaker", "百度小度", false, "xiaodu|小度|dueros",
                "小度 App 6.1.1（官方）", "https://xiaodu.baidu.com/",
                "音量 · 静音 · 播放 / 暂停 / 停止 · 投放本机音频（本软件已接入）",
                "https://xiaodu.baidu.com/", "设备资料",
                "小度智能音箱官方控制软件为小度 App（com.baidu.duer.superapp v6.1.1，百度加固，设备控制依赖云端账号）。掌外通过音箱本机 DuerOS-Render（UPnP MediaRenderer）局域网直连接入：音量 0–100、静音、播放 / 暂停 / 停止、投放本机 MP3 / WAV / FLAC / M4A 音频，写入后均由音箱回读确认；不启动外部引擎、不占用蓝牙、不需要登录百度账号。云音乐曲库、闹钟提醒、语音助手训练、WiFi 配网与固件升级依赖云端，仍请在官方 App 内设置。"));
            return l;
        }
    }
}
