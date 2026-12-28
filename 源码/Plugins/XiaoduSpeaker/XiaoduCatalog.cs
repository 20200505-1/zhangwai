using System;
using System.Collections.Generic;
using System.Text;

namespace PeripheralBattery
{
    // v18.67：XiaoduDisplayStyle 枚举随插件 UI 一并使用主程序 IconPainter 中的公共定义。


    /// <summary>小度音箱 / 智能屏型号资料条目。</summary>
    public sealed class XiaoduModelSpec
    {
        public string Id = "";
        public string Name = "";
        public string Category = "";
        public string ShortLabel = "";
        public XiaoduDisplayStyle DisplayStyle;
        public string[] Aliases = new string[0];
        public string Screen = "";
        public string Speaker = "";
        public string Power = "";
        public string SizeAndYear = "";
        public string Description = "";
        public string ExtraSourceTitle = "";
        public string ExtraSourceUrl = "";
    }

    /// <summary>
    /// v18.41：小度全系列型号资料库。
    /// 覆盖小度无屏智能音箱、小度在家 / 智能屏、添添智能屏、Xiaodu Sound 与便携蓝牙音箱等型号；
    /// 既作为 DeviceProfileStore 的内置资料（供「设备资料」离线查看），也用于：
    /// 1) 按 description.xml 的 friendlyName / modelName / modelNumber 识别具体型号；
    /// 2) 主界面卡片按型号系列显示不同图标与型号副标题；
    /// 3) 设备设置页按型号显示对应的图标、类型与屏幕信息。
    /// 资料来自公开产品页与规格页，未标注的参数不编造；局域网控制能力仅在真机提供 DuerOS-Render 服务时启用。
    /// </summary>
    public static class XiaoduCatalog
    {
        private const string ZolSpeakerListUrl = "https://detail.zol.com.cn/speaker/xiaodu/zhangzhou/cheap_pic.html";
        private const string ZolHomeListUrl = "https://detail.zol.com.cn/intelligentvoiceassistant/zaijia/shenyang/new_pic.html";
        private const string ZolBaiduListUrl = "https://detail.zol.com.cn/index.php?c=SearchList&keyword=%B0%D9%B6%C8";
        private const string BaikeXiaoduUrl = "https://m.baike.com/wiki/%E5%B0%8F%E5%BA%A6/11855054";
        private const string ZolX9Url = "https://detail.zol.com.cn/1632/1631389/param.shtml";
        private const string Zol8CUrl = "https://detail.zol.com.cn/1774/1773718/param.shtml";
        private const string Zol2IrUrl = "https://detail.zol.com.cn/1327/1326743/param.shtml";
        private const string SoundNewsUrl = "https://finance.sina.com.cn/tech/digi/2023-07-03/doc-imyzkset5139792.shtml";
        private const string SoundLiteTeardownUrl = "https://m.sohu.com/a/810094320_100193168/";
        private const string ColorfulReviewUrl = "https://www.52audio.com/archives/142349.html";

        private static readonly XiaoduModelSpec[] Models = new XiaoduModelSpec[]
        {
            // ── 小度在家 / 智能屏系列 ──
            Make("home", "小度在家", "智能屏", "小度在家", XiaoduDisplayStyle.Screen,
                new string[] { "小度在家", "小度在家初代", "小度视频音箱" },
                "7 英寸触屏", "内置全频扬声器", "外接电源", "2018 年 3 月发布",
                "百度首款带屏智能音箱，7 英寸触屏，支持六麦远场语音、视频通话与家庭看护，是小度智能屏系列的第一代产品。",
                "", ""),
            Make("home1s", "小度在家 1S", "智能屏", "小度在家 1S", XiaoduDisplayStyle.Screen,
                new string[] { "小度在家1s", "在家1s" },
                "7 英寸触屏", "10W 扬声器", "外接电源", "190×109×185mm · 1.5kg · 2019 年",
                "2019 年发布的带屏智能音箱，7 英寸屏、200 万像素摄像头、10W 扬声器，面向家庭视频通话、儿童模式与看护场景。",
                "", ""),
            Make("home1c", "小度在家 1C", "智能屏", "小度在家 1C", XiaoduDisplayStyle.Screen,
                new string[] { "小度在家1c", "在家1c", "小度音箱1c" },
                "7 英寸触屏 1024×600", "10W 扬声器", "外接电源", "2019 年 · 200 万像素摄像头",
                "7 英寸 1024×600 触屏，200 万像素摄像头与 3 麦克风全向拾音，支持视频通话、儿童模式和智能家居控制。",
                "", ""),
            Make("home1c4g", "小度在家 1C 4G 版", "智能屏", "小度在家 1C 4G", XiaoduDisplayStyle.Screen,
                new string[] { "小度在家1c4g", "在家1c4g", "1c4g版", "小度在家1c4g版" },
                "7 英寸触屏 1024×600", "10W 扬声器", "外接电源 · 支持 4G 网络", "2019 年",
                "小度在家 1C 的 4G 版本，内置 4G 联网能力，7 英寸 1024×600 触屏，支持视频通话与家庭看护。",
                "", ""),
            Make("homeair", "小度在家 Air", "智能屏", "小度在家 Air", XiaoduDisplayStyle.Screen,
                new string[] { "小度在家air", "在家air" },
                "5.45 英寸触屏", "内置扬声器", "12V/1A", "约 2019 年",
                "小尺寸带屏智能音箱，5.45 英寸屏与 200 万像素摄像头，支持远场语音、隔空手势和眼神唤醒。",
                "", ""),
            Make("homevs1", "小度在家 VS1", "智能屏", "小度在家 VS1", XiaoduDisplayStyle.Screen,
                new string[] { "小度在家vs1", "在家vs1" },
                "7 英寸触屏 1024×600", "10W 高保真发声单元", "220V/50Hz", "约 1.4kg · 6 麦克风环形阵列",
                "面向家庭场景的带屏智能音箱，7 英寸 1024×600 屏，6 麦克风环形阵列与 10W 扬声器，运行 Android 6.0。",
                "中关村在线 · 小度在家 VS1 参数", ZolHomeListUrl),
            Make("screenx8", "小度智能屏 X8", "智能屏", "智能屏 X8", XiaoduDisplayStyle.Screen,
                new string[] { "小度智能屏x8", "小度在家x8", "小度x8", "小度音箱x8", "小度x8升级版", "智能屏x8", "x8升级版" },
                "8 英寸 IPS 触屏 1280×800", "8W 全频扬声器", "DC 12V/1.5A（无电池）", "200×196×115mm · 2019 年",
                "小度智能屏主力型号：8 英寸 1280×800 IPS 屏、500 万像素摄像头、4 麦线性阵列，105° 屏幕倾角，支持眼神唤醒与手势控制。",
                "中关村在线 · 小度智能屏 X8 参数", ZolHomeListUrl),
            Make("screenx9", "小度智能屏 X9", "智能屏", "智能屏 X9", XiaoduDisplayStyle.Screen,
                new string[] { "小度智能屏x9", "小度x9", "智能屏x9", "x9", "xdsdd082201", "xd-sdd08-2201" },
                "8 英寸触屏（水平旋转云台）", "8W · 4Ω", "外接电源", "205×115×146mm · 2023 年 · XD-SDD08-2201",
                "带水平旋转云台的 8 英寸触屏机型，支持 360° 全景视野、120° 超广角、红外夜视与家庭看护，型号 XD-SDD08-2201。",
                "中关村在线 · 小度智能屏 X9 参数", ZolX9Url),
            Make("screenx10", "小度智能屏 X10", "智能屏", "智能屏 X10", XiaoduDisplayStyle.Screen,
                new string[] { "小度智能屏x10", "小度x10", "智能屏x10", "x10" },
                "10.1 英寸 IPS 触屏 1280×800", "8W 扬声器 · 300cc 音腔", "外接电源", "2020 年 · 16GB 存储",
                "10.1 英寸 1280×800 IPS 大屏、500 万像素摄像头、8W 扬声器和 300cc 音腔，16GB 存储，支持全语音操控。",
                "", ""),
            Make("screenx10g2", "小度智能屏 X10 第二代", "智能屏", "智能屏 X10 二代", XiaoduDisplayStyle.Screen,
                new string[] { "小度智能屏x10第二代", "小度智能屏x10二代", "小度x10第二代", "x10第二代", "x10二代" },
                "触屏大屏（10 英寸级）", "8W 全频扬声器", "DC 12V/1.5A", "313×252×140mm · 2.132kg · 金属质感边框",
                "小度智能屏 X10 第二代：大屏带屏音箱，8W 全频扬声器、金属质感边框和蓝牙 Mesh 网关，支持长辈模式与儿童模式。",
                "", ""),
            Make("screen8c", "小度智能屏 8C", "智能屏", "智能屏 8C", XiaoduDisplayStyle.Screen,
                new string[] { "小度智能屏8c", "小度8c", "智能屏8c", "8c" },
                "8 英寸 IPS 触屏 1280×800", "8W 全频扬声器", "DC 12V/1.5A（无电池）", "200×196×115mm",
                "8 英寸 IPS 高清屏、8W 扬声器，支持视频通话、看护助手、长辈模式、声纹识别与蓝牙 Mesh 配网。",
                "中关村在线 · 小度智能屏 8C 参数", Zol8CUrl),
            Make("screen8s", "小度智能屏 8S", "智能屏", "智能屏 8S", XiaoduDisplayStyle.Screen,
                new string[] { "小度智能屏8s", "小度8s", "智能屏8s", "8s" },
                "8 英寸触屏", "5W 扬声器", "DC 12V/1.5A", "200×196×115mm",
                "8 英寸触屏带屏音箱，5W 扬声器，支持视频通话、看护助手、长辈模式、手势识别与连续对话。",
                "", ""),
            Make("healthscreen", "小度智能健康屏", "智能屏", "智能健康屏", XiaoduDisplayStyle.Screen,
                new string[] { "小度智能健康屏", "小度健康屏", "智能健康屏", "健康屏" },
                "触屏（适老化长辈机型）", "内置扬声器", "外接电源", "2025 年 5 月发布",
                "面向长辈的适老化智能屏，2025 年 5 月发布，采用科学的适老化交互设计，重点服务长辈通话、健康与陪伴场景。",
                "抖音百科 · 小度品牌与系列产品", BaikeXiaoduUrl),
            Make("tiantiant10", "添添旋转智能屏 T10", "智能屏", "添添旋转屏 T10", XiaoduDisplayStyle.BigScreen,
                new string[] { "添添旋转智能屏t10", "添添旋转智能屏", "旋转智能屏t10", "t10" },
                "可横竖旋转触屏", "内置扬声器", "外接电源", "2021 年 · 德国 iF 设计奖",
                "小度旗下添添旋转智能屏 T10：屏幕可横竖旋转，横屏追剧、竖屏刷短视频，2021 年发布并获德国 iF 设计奖。",
                "", ""),
            Make("tiantianfree", "添添自由屏", "大屏智能屏", "添添自由屏", XiaoduDisplayStyle.BigScreen,
                new string[] { "添添自由屏", "小度添添自由屏", "自由屏" },
                "15.6 英寸类纸护眼大屏", "六扬声器系统（2×44.5mm 中低频 + 4 高频单元）", "外接电源", "380×229×8.8mm · 2.116kg · 6GB+128GB",
                "15.6 英寸类纸护眼大屏，六扬声器音响系统，8 核处理器、6GB+128GB，支持 AI 健身、移动 K 歌、投屏与高清通话。",
                "", ""),
            Make("tiantianGuimi", "添添闺蜜机", "大屏智能屏", "添添闺蜜机", XiaoduDisplayStyle.BigScreen,
                new string[] { "添添闺蜜机", "小度添添闺蜜机", "闺蜜机" },
                "24 / 27 / 32 英寸 4K 触控屏", "2.1 声道（2×5W 中低频 + 2×5W 高频）", "锂电池供电（可移动支架）", "635×1280×420mm · 2023 年",
                "带可移动支架的一体式大屏，提供 24/27/32 英寸 4K 版本，2.1 声道扬声器、内置电池，支持横竖旋转、K 歌、健身与轻办公。",
                "", ""),

            // ── 无屏智能音箱系列 ──
            Make("speaker1", "小度智能音箱（初代）", "无屏智能音箱", "智能音箱", XiaoduDisplayStyle.Cylinder,
                new string[] { "小度智能音箱", "小度智能音箱初代", "小度智能音箱一代", "小度ai音箱" },
                "无屏", "1.75 英寸全频扬声器 · 5W", "外接电源", "90×90×102.4mm · 2018 年",
                "2018 年 6 月发布的小度首款自有品牌智能音箱，1.75 英寸 5W 全频扬声器，支持 2.4G Wi-Fi 与蓝牙 4.2，带儿童模式。",
                "", ""),
            Make("flagship", "小度智能音箱 旗舰版", "无屏智能音箱", "智能音箱 旗舰版", XiaoduDisplayStyle.Cylinder,
                new string[] { "小度智能音箱旗舰版", "小度音箱旗舰版", "小度智能音箱旗舰", "小度旗舰版音箱" },
                "无屏", "1.75 英寸全频钕铁硼扬声器", "12V/1A", "89×89×105mm · 约 227g",
                "89×89×105mm 小圆柱机身，1.75 英寸全频钕铁硼扬声器，支持 7+1 红外遥控与 2.4G Wi-Fi / 蓝牙 4.2。",
                "", ""),
            Make("speaker2ir", "小度智能音箱 2 红外版", "无屏智能音箱", "智能音箱 2 红外版", XiaoduDisplayStyle.Cylinder,
                new string[] { "小度智能音箱2红外版", "小度智能音箱2", "小度音箱2代红外版", "小度音箱2", "小度智能音箱二代", "2红外版" },
                "无屏", "1.5 英寸全频扬声器 · 底部导音锥 360° 出音", "12V/1A", "89×89×105mm · 约 228g · 2020 年",
                "黑色圆柱机身，内置 7 个红外发射器 + 1 个球面红外接收器，可语音控制红外老家电；1.5 英寸全频扬声器搭配底部导音锥实现 360° 出音。",
                "中关村在线 · 小度智能音箱 2 红外版参数", Zol2IrUrl),
            Make("speaker1s", "小度人工智能音箱 1S", "无屏智能音箱", "人工智能音箱 1S", XiaoduDisplayStyle.Cylinder,
                new string[] { "小度人工智能音箱1s", "小度智能音箱1s", "小度ai音箱1s", "小度音箱1s" },
                "无屏", "1.75 英寸全频扬声器 · 5W", "外接电源", "φ90×105.8mm · ARM Cortex-A53",
                "无屏圆柱智能音箱，1.75 英寸 5W 全频扬声器，ARM Cortex-A53 处理器，支持 Wi-Fi 与蓝牙 4.2。",
                "", ""),
            Make("speakerpro", "小度智能音箱 Pro", "无屏智能音箱", "智能音箱 Pro", XiaoduDisplayStyle.CylinderPro,
                new string[] { "小度智能音箱pro", "小度音箱pro", "小度智能音箱pro版", "小度pro音箱" },
                "无屏", "2.25 英寸全频扬声器 · 8W · 6 麦克风阵列", "外接电源", "2018 年",
                "采用声波反射锥、环形 6 麦克风阵列与 2.25 英寸 8W 全频扬声器，信噪比 83dB，支持主动降噪与远场拾音。",
                "", ""),
            Make("speakerdajingang", "小度智能音箱 大金刚", "无屏智能音箱", "智能音箱 大金刚", XiaoduDisplayStyle.CylinderPro,
                new string[] { "小度智能音箱大金刚", "小度大金刚", "大金刚音箱", "小度智能音箱金刚" },
                "无屏", "2×2 英寸全频钕铁硼扬声器 · 10W", "外接电源", "2019 年 · 金属机身",
                "金属机身与 12 颗三色 LED 动感灯带，2×2 英寸 10W 全频扬声器、3 麦克风阵列，内置 6+1 红外发射器并支持蓝牙 Mesh。",
                "", ""),
            Make("speakerplay", "小度智能音箱 Play", "无屏智能音箱", "智能音箱 Play", XiaoduDisplayStyle.Cylinder,
                new string[] { "小度智能音箱play", "小度音箱play", "小度play", "小度智能音箱play版" },
                "无屏", "1.75 英寸全频扬声器 · 5W", "外接电源", "DuerOS 5.0 · 蓝牙 4.2",
                "面向年轻用户的入门无屏音箱，1.75 英寸 5W 全频扬声器，运行 DuerOS 5.0，支持 2.4G Wi-Fi 与蓝牙 4.2。",
                "", ""),
            Make("speaker2s", "小度智能音箱 2S", "无屏智能音箱", "智能音箱 2S", XiaoduDisplayStyle.Cylinder,
                new string[] { "小度智能音箱2s", "小度音箱2s", "小度智能音箱2s版" },
                "无屏", "公开零售资料未标注", "外接电源", "以真机 description.xml 识别为准",
                "小度智能音箱 2S 属于小度无屏智能音箱系列，零售公开参数较少；掌外通过局域网 DuerOS-Render 服务识别并控制，页面显示以真机回读为准。",
                "", ""),

            // ── 桌面条形 / 便携蓝牙音箱 ──
            Make("soundstd", "Xiaodu Sound 标准版", "桌面条形音箱", "Xiaodu Sound 标准版", XiaoduDisplayStyle.Soundbar,
                new string[] { "xiaodusound标准版", "小度sound标准版", "小度sound", "小度智能音箱sound", "xiaodusound", "小度sound标准" },
                "无屏", "2 英寸 5W 双磁铁全频单元 · 350CC 音腔", "Type-C 供电（5V，无内置电池）", "161×59×69mm · 2023 年",
                "2023 年 7 月发布的小度 Xiaodu Sound 标准版，极简条形机身与金属面网，2 英寸 5W 全频单元和 350CC 前倒相管音腔，支持 2.4G Wi-Fi / 蓝牙。",
                "IT之家 · Xiaodu Sound 发布信息", SoundNewsUrl),
            Make("soundlite", "Xiaodu Sound 灵动版", "桌面条形音箱", "Xiaodu Sound 灵动版", XiaoduDisplayStyle.SoundbarClock,
                new string[] { "xiaodusound灵动版", "小度sound灵动版", "小度智能音箱灵动版", "小度sound畅享版", "sound灵动版", "xdsda122301", "xd-sda12-2301" },
                "5×17 LED 点阵屏（智能时钟 / 趣味表情）", "2 英寸 5W 双磁铁全频单元 · 350CC 音腔", "Type-C 供电（5V/2A，无内置电池）", "161×59×69mm · 约 378g · XD-SDA12-2301",
                "Xiaodu Sound 灵动版：在标准版基础上增加 5×17 LED 点阵屏，可显示智能时钟和趣味表情；2 英寸 5W 全频单元、350CC 音腔、双 MEMS 麦克风，型号 XD-SDA12-2301。",
                "我爱音频网 · Xiaodu Sound 灵动版拆解", SoundLiteTeardownUrl),
            Make("colorful", "小度智能蓝牙音箱 炫彩版", "便携智能音箱", "炫彩版便携音箱", XiaoduDisplayStyle.Portable,
                new string[] { "小度智能蓝牙音箱炫彩版", "小度智能音箱炫彩版", "小度炫彩版", "炫彩版", "xdssa012201", "xd-ssa01-2201" },
                "RGB 灯效（4 种模式）· 无屏", "57mm 全频单元 · 8W · 穹顶振膜 + 导音锥", "2000mAh 锂电池 · 约 10 小时续航 · Type-C", "约 482g · 蓝牙 5.3 · XD-SSA01-2201",
                "便携 RGB 灯效音箱，57mm 8W 全频单元与导音锥 360° 出音，2000mAh 电池约 10 小时续航，支持 TF 卡播放，型号 XD-SSA01-2201。",
                "我爱音频网 · 小度智能蓝牙音箱炫彩版评测", ColorfulReviewUrl),
            Make("portablessa2301", "小度便携智能音箱（XD-SSA01-2301）", "便携智能音箱", "便携智能音箱", XiaoduDisplayStyle.Portable,
                new string[] { "xdssa012301", "xd-ssa01-2301", "小度便携音箱", "小度智能蓝牙音箱", "小度便携蓝牙音箱", "小度智能蓝牙音箱标准版" },
                "无屏", "内置扬声器", "电池供电", "蓝牙 5.0 · XD-SSA01-2301",
                "小度便携智能音箱（型号 XD-SSA01-2301）：电池供电的小度便携音箱，蓝牙 5.0；公开参数有限，识别信息以设备标注与实际连接为准。",
                "中关村在线 · 小度便携音箱产品页", ZolSpeakerListUrl),
            Make("tvcompanion", "小度电视伴侣", "电视回音壁", "小度电视伴侣", XiaoduDisplayStyle.Soundbar,
                new string[] { "小度电视伴侣", "电视伴侣" },
                "无屏", "2 个低频 + 2 个高频单元 · 24W · 72Hz–20kHz", "24W 外接电源", "850×100×60mm · 2GB+8GB · Amlogic S905X2",
                "家庭影院 / 4K 盒子 / 智能音箱三合一，2 低频 + 2 高频扬声器、24W 功率，2GB+8GB 存储，Amlogic S905X2 四核处理器。",
                "", "")
        };

        private static XiaoduModelSpec Make(string id, string name, string category, string shortLabel,
            XiaoduDisplayStyle style, string[] aliases, string screen, string speaker, string power,
            string sizeAndYear, string description, string extraSourceTitle, string extraSourceUrl)
        {
            XiaoduModelSpec s = new XiaoduModelSpec();
            s.Id = id;
            s.Name = name;
            s.Category = category;
            s.ShortLabel = shortLabel;
            s.DisplayStyle = style;
            s.Aliases = aliases ?? new string[0];
            s.Screen = screen ?? "";
            s.Speaker = speaker ?? "";
            s.Power = power ?? "";
            s.SizeAndYear = sizeAndYear ?? "";
            s.Description = description ?? "";
            s.ExtraSourceTitle = extraSourceTitle ?? "";
            s.ExtraSourceUrl = extraSourceUrl ?? "";
            return s;
        }

        public static List<XiaoduModelSpec> All()
        {
            return new List<XiaoduModelSpec>(Models);
        }

        public static XiaoduModelSpec FindById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Models.Length; i++)
                if (string.Equals(Models[i].Id, id, StringComparison.OrdinalIgnoreCase)) return Models[i];
            return null;
        }

        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = char.ToLowerInvariant(s[i]);
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || (c >= 0x4e00 && c <= 0x9fff)) sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>按设备 description.xml 信息识别具体型号；优先长别名，避免「2S」被泛化成「智能音箱」。</summary>
        public static XiaoduModelSpec Match(XiaoduSpeakerInfo info)
        {
            if (info == null) return null;
            return MatchText(info.FriendlyName, info.ModelName, info.ModelNumber, info.ModelUrl);
        }

        public static XiaoduModelSpec MatchText(params string[] texts)
        {
            if (texts == null || texts.Length == 0) return null;
            StringBuilder all = new StringBuilder();
            for (int i = 0; i < texts.Length; i++)
            {
                if (string.IsNullOrEmpty(texts[i])) continue;
                if (all.Length > 0) all.Append(' ');
                all.Append(texts[i]);
            }
            string hay = Normalize(all.ToString());
            if (hay.Length == 0) return null;

            XiaoduModelSpec best = null;
            int bestScore = 0;
            for (int i = 0; i < Models.Length; i++)
            {
                XiaoduModelSpec s = Models[i];
                string nName = Normalize(s.Name);
                if (nName.Length > 0 && hay == nName && bestScore < 1000)
                {
                    best = s; bestScore = 1000;
                }
                for (int j = 0; j < s.Aliases.Length; j++)
                {
                    string a = Normalize(s.Aliases[j]);
                    if (a.Length == 0) continue;
                    bool hit = false;
                    if (hay == a) hit = true;
                    else if (a.Length >= 4 && hay.IndexOf(a, StringComparison.Ordinal) >= 0) hit = true;
                    if (!hit) continue;
                    int score = a.Length * 10 + (a.Length >= 4 ? 5 : 0);
                    if (score > bestScore) { bestScore = score; best = s; }
                }
            }
            return best;
        }

        public static bool LooksLikeXiaoduModelName(string name)
        {
            return MatchText(name) != null;
        }

        /// <summary>主界面 / 设置页图标显示风格：先按设备当前记录匹配型号，其次按资料键，最后按设备名匹配。</summary>
        public static XiaoduDisplayStyle DisplayStyleFor(DeviceState d)
        {
            XiaoduModelSpec spec = MatchForDevice(d);
            return spec != null ? spec.DisplayStyle : XiaoduDisplayStyle.Cylinder;
        }

        public static XiaoduModelSpec MatchForDevice(DeviceState d)
        {
            if (d == null) return null;
            try
            {
                XiaoduSpeakerInfo info = XiaoduSpeakerDirectory.Get(d.Key);
                if (info != null)
                {
                    XiaoduModelSpec s = Match(info);
                    if (s != null) return s;
                }
            }
            catch { }
            if (d.Profile != null && !string.IsNullOrEmpty(d.Profile.Key))
            {
                string k = d.Profile.Key;
                const string prefix = "xiaodu:model:";
                if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    XiaoduModelSpec s = FindById(k.Substring(prefix.Length));
                    if (s != null) return s;
                }
            }
            XiaoduModelSpec byName = MatchText(d.Name, d.Profile != null ? d.Profile.Model : "");
            if (byName != null) return byName;
            return null;
        }

        /// <summary>主界面副标题（型号短名 + 本机控制说明），不同型号可见地区分。</summary>
        public static string CardNote(XiaoduSpeakerInfo info)
        {
            XiaoduModelSpec spec = Match(info);
            string prefix = spec != null ? spec.ShortLabel + " · " : "";
            return prefix + "音量 / 播放 / 本机投放（不占用蓝牙）";
        }

        /// <summary>设置页副标题（型号类别 + 屏幕 / 形态 + 连接方式）。</summary>
        public static string SettingsSubtitle(XiaoduModelSpec spec)
        {
            if (spec == null) return "小度官方 App 音箱能力 · 局域网 UPnP 本机直连 · 不占用蓝牙";
            string form = spec.Category;
            if (!string.IsNullOrEmpty(spec.Screen) && spec.Screen != "无屏") form += " · " + spec.Screen;
            return form + " · 局域网 UPnP · 不占用蓝牙";
        }

        /// <summary>为 DeviceProfileStore 提供小度全系列内置资料（与 JBL 系列相同机制，可离线查看、可随驱动包导出）。</summary>
        public static List<DeviceProfile> CreateSeedProfiles()
        {
            List<DeviceProfile> list = new List<DeviceProfile>();
            for (int i = 0; i < Models.Length; i++)
            {
                XiaoduModelSpec s = Models[i];
                DeviceProfile p = new DeviceProfile();
                p.Key = DeviceProfileStore.CompactKey(s.Name);
                p.Brand = "百度小度";
                p.Model = s.Name;
                p.Category = s.Category;
                p.Summary = s.Category + " · " + s.Screen;
                p.Description = s.Description + " 连接同一局域网并被掌外识别为 DuerOS-Render 后，可使用音量、静音、播放/暂停/停止与本机音频投放，所有写入均由音箱回读确认；未提供该服务的型号仅展示资料，不伪造控制。";
                p.DriverName = "小度官方 App + 掌外内置 DuerOS-Render 控制";
                p.DriverStatus = "型号资料已收录 · 局域网识别到 DuerOS-Render 后自动启用本机控制";
                p.DriverSearchUrl = "https://www.bing.com/search?q=" + Uri.EscapeDataString(s.Name + " 官方 参数");
                p.Verified = false;
                p.Facts.Add(new DeviceFact("产品型号", s.Name));
                p.Facts.Add(new DeviceFact("设备类型", s.Category));
                p.Facts.Add(new DeviceFact("屏幕", s.Screen));
                if (!string.IsNullOrEmpty(s.Speaker)) p.Facts.Add(new DeviceFact("扬声器", s.Speaker));
                if (!string.IsNullOrEmpty(s.Power)) p.Facts.Add(new DeviceFact("供电", s.Power));
                if (!string.IsNullOrEmpty(s.SizeAndYear)) p.Facts.Add(new DeviceFact("尺寸 / 发布", s.SizeAndYear));
                p.Facts.Add(new DeviceFact("控制方式", "DuerOS-Render（局域网）"));
                p.Sources.Add(new DeviceSource("中关村在线 · 小度智能音箱/智能屏型号库", ZolSpeakerListUrl));
                p.Sources.Add(new DeviceSource("中关村在线 · 小度在家系列型号库", ZolHomeListUrl));
                p.Sources.Add(new DeviceSource("抖音百科 · 小度品牌与系列产品", BaikeXiaoduUrl));
                if (!string.IsNullOrEmpty(s.ExtraSourceUrl))
                    AddSourceUnique(p.Sources, new DeviceSource(s.ExtraSourceTitle, s.ExtraSourceUrl));
                if (s.Screen != null && s.Screen.IndexOf("智能屏", StringComparison.Ordinal) < 0 && (s.Name.IndexOf("小度在家", StringComparison.Ordinal) >= 0))
                    AddSourceUnique(p.Sources, new DeviceSource("中关村在线 · 百度品牌产品库", ZolBaiduListUrl));
                list.Add(p);
            }
            return list;
        }

        private static void AddSourceUnique(List<DeviceSource> list, DeviceSource src)
        {
            if (src == null || string.IsNullOrEmpty(src.Url)) return;
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && string.Equals(list[i].Url, src.Url, StringComparison.OrdinalIgnoreCase)) return;
            list.Add(src);
        }
    }
}