// 由工具生成：游戏手柄 / 游戏外设品牌型号资料库。数据来源：驱动之家游戏手柄分类与型号页、各品牌官方支持页面、致动官方说明书 / HUB 页面、ASUS ROG Centurion 7.1 官方安装包 INF 解析。
using System;
using System.Collections.Generic;

namespace PeripheralBattery
{
    internal sealed class GamepadModelExtra
    {
        public string DriverTitle = "";
        public string DriverMeta = "";
        public string DriverUrl = "";
        public string ExtraLabel = "";
        public string ExtraUrl = "";
        public string ModelPageUrl = "";
        public string WebHubUrl = "";
        public string LocalPackagePath = "";
    }

    internal static class GamepadModels
    {
        public static List<BrandDeviceModel> Create()
        {
            List<BrandDeviceModel> list = new List<BrandDeviceModel>();
            BrandDeviceModel m;
            m = new BrandDeviceModel();
            m.Id = "betop-zeus2"; m.Name = "北通 宙斯2 游戏手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通旗舰光轴精英手柄；驱动之家收录北通游戏厅 1.5.7 安装包，按键映射、宏与固件升级由北通游戏厅完成。";
            m.Keywords = new string[] { "宙斯2", "zeus 2", "zeus2", "betop zeus2" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71555 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-zeus"; m.Name = "北通 宙斯 游戏手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 宙斯 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "宙斯", "zeus" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71556 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-asura2promulti"; m.Name = "北通 阿修罗2 Pro 多模版"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 阿修罗2 Pro 多模版 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "阿修罗2pro多模", "asura2promultimode", "asura 2 pro multi" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71557 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-asura2pro"; m.Name = "北通 阿修罗2 Pro 游戏手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通主流多模手柄；驱动之家收录北通游戏厅 1.5.7 安装包，支持 Windows 设备管理、按键映射与固件升级。";
            m.Keywords = new string[] { "阿修罗2pro", "asura2pro", "asura 2 pro" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71558 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-asura2ns"; m.Name = "北通 阿修罗2 NS 版"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 阿修罗2 NS 版 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "阿修罗2ns", "asura2ns" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71559 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-asura3s"; m.Name = "北通 阿修罗3S 游戏手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 阿修罗3S 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "阿修罗3s", "asura3s" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71560 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-asura3"; m.Name = "北通 阿修罗3 游戏手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 阿修罗3 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "阿修罗3", "asura3" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71561 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-asura2"; m.Name = "北通 阿修罗2 游戏手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 阿修罗2 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "阿修罗2", "asura2" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71562 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-bat4"; m.Name = "北通 蝙蝠4 游戏手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 蝙蝠4 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "蝙蝠4", "bat4" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71563 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-bat3"; m.Name = "北通 蝙蝠3 游戏手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 蝙蝠3 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "蝙蝠3" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71564 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-spartan2"; m.Name = "北通 斯巴达2 游戏手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 斯巴达2 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "斯巴达2", "spartan2" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71565 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-spartanshadow"; m.Name = "北通 斯刺影 游戏手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 斯刺影 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "斯刺影" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71566 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-shenying"; m.Name = "北通 神鹰 游戏手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 神鹰 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "神鹰" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71567 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-g3"; m.Name = "北通 G3 手游手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 G3 手游手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "g3", "betop g3" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71578 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-g2"; m.Name = "北通 G2 手游手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 G2 手游手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "g2", "betop g2" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71579 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-g1"; m.Name = "北通 G1 手游手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 G1 手游手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "g1", "betop g1" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71580 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-h1"; m.Name = "北通 H1 手游手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "北通 H1 手游手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "h1", "betop h1" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71584 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "betop-generic"; m.Name = "北通 其他型号游戏手柄"; m.Brand = "BETOP 北通";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌识别北通手柄（含鲲鹏、新款宙斯 / 阿修罗等未逐一列出的型号）；提供北通官网下载页并支持联网查找具体型号驱动。";
            m.Keywords = new string[] { "betop", "北通", "鲲鹏", "宙斯", "阿修罗", "蝙蝠", "斯巴达", "手柄助手", "北通游戏厅" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "北通官网下载", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "flydigi-apex3"; m.Name = "飞智 八爪鱼3 游戏手柄"; m.Brand = "FLYDIGI 飞智";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "飞智旗舰八爪鱼3 手柄；驱动之家收录手柄工具与飞智空间站 PC 版安装包（2.5.4.8）。";
            m.Keywords = new string[] { "八爪鱼3", "apex 3", "apex3", "八爪鱼 3" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71268 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "flydigi-vader3"; m.Name = "飞智 黑武士3 游戏手柄"; m.Brand = "FLYDIGI 飞智";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "飞智 黑武士3 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "黑武士3", "vader 3", "vader3", "黑武士 3" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71269 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "flydigi-vader3pro"; m.Name = "飞智 黑武士3 Pro 游戏手柄"; m.Brand = "FLYDIGI 飞智";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "飞智黑武士3 Pro 手柄；驱动之家收录手柄工具与飞智空间站 PC 版安装包（2.5.4.8）。";
            m.Keywords = new string[] { "黑武士3pro", "vader 3 pro", "vader3pro", "黑武士 3 pro" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71270 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "flydigi-direwolfmulti"; m.Name = "飞智 冰原狼 多模版"; m.Brand = "FLYDIGI 飞智";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "飞智 冰原狼 多模版 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "冰原狼多模", "direwolf multi" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71271 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "flydigi-direwolf"; m.Name = "飞智 冰原狼 游戏手柄"; m.Brand = "FLYDIGI 飞智";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "飞智 冰原狼 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "冰原狼", "direwolf" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71273 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "flydigi-apex2"; m.Name = "飞智 八爪鱼2 游戏手柄"; m.Brand = "FLYDIGI 飞智";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "飞智 八爪鱼2 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "八爪鱼2", "apex2", "apex 2" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71274 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "flydigi-wasp2"; m.Name = "飞智 黄蜂2 单手手柄"; m.Brand = "FLYDIGI 飞智";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "飞智 黄蜂2 单手手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "黄蜂2", "wasp2", "黄蜂 2" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71275 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "flydigi-yibing"; m.Name = "飞智 壹柄 手游摇杆"; m.Brand = "FLYDIGI 飞智";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "飞智 壹柄 手游摇杆 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "壹柄", "yibing" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71281 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "flydigi-shadow"; m.Name = "飞智 影刺 手游按键"; m.Brand = "FLYDIGI 飞智";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "飞智 影刺 手游按键 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "影刺" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71282 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "flydigi-generic"; m.Name = "飞智 其他型号游戏手柄"; m.Brand = "FLYDIGI 飞智";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌识别飞智手柄（含八爪鱼4/5/6、黑武士4/5 Pro、冰原狼3/4 等新款）；提供飞智官方软件下载页并支持联网查找具体型号驱动。";
            m.Keywords = new string[] { "flydigi", "飞智", "八爪鱼", "黑武士", "冰原狼", "apex", "vader", "direwolf", "黄蜂", "飞智空间站", "飞智游戏厅" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "飞智空间站下载", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-g7se"; m.Name = "盖世小鸡 G7 SE 游戏手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 G7 SE 微软授权有线游戏手柄；驱动之家收录 0.1.6 版 Windows 驱动。";
            m.Keywords = new string[] { "g7se", "g7 se", "gamesir g7 se" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71588 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-g7"; m.Name = "盖世小鸡 G7 游戏手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 G7 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "g7", "gamesir g7", "g7 微软授权" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71589 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-t4huanjing"; m.Name = "盖世小鸡 T4 幻境 游戏手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 T4 幻境 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "t4幻境", "t4 huanjing" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71590 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-t4pro"; m.Name = "盖世小鸡 T4 Pro 游戏手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 T4 Pro 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "t4pro", "t4 pro" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71591 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-x2pro"; m.Name = "盖世小鸡 X2 Pro 拉伸手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 X2 Pro 拉伸手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "x2pro", "x2 pro", "x2pro拉伸手柄" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71592 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-t4mini"; m.Name = "盖世小鸡 T4 Mini 游戏手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 T4 Mini 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "t4mini", "t4 mini" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71593 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-t4start"; m.Name = "盖世小鸡 T4 腾讯 START 定制版"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 T4 腾讯 START 定制版 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "t4start", "腾讯start", "t4 腾讯", "t4腾讯start定制版" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71594 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-t3s"; m.Name = "盖世小鸡 T3S 游戏手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 T3S 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "t3s", "t3 s" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71595 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-t3"; m.Name = "盖世小鸡 T3 游戏手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 T3 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "t3", "gamesir t3", "t3 手柄" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71596 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-x3aurora"; m.Name = "盖世小鸡 X3 北极光 拉伸手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 X3 北极光 拉伸手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "x3北极光", "x3 aurora", "x3北极光游戏手柄" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71597 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-f8pro"; m.Name = "盖世小鸡 F8 Pro 游戏手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 F8 Pro 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "f8pro", "f8 pro" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71598 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-x2"; m.Name = "盖世小鸡 X2 拉伸手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 X2 拉伸手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "x2", "gamesir x2", "x2 拉伸手柄" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71599 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-g6"; m.Name = "盖世小鸡 G6 游戏手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 G6 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "g6", "gamesir g6", "g6 手柄" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71600 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-f4"; m.Name = "盖世小鸡 F4 游戏手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 F4 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "f4", "gamesir f4", "f4 手柄" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71601 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-f5"; m.Name = "盖世小鸡 F5 游戏手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "盖世小鸡 F5 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "f5", "gamesir f5", "f5 手柄" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71602 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "gamesir-generic"; m.Name = "盖世小鸡 其他型号游戏手柄"; m.Brand = "GameSir 盖世小鸡";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "3537:1022";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌 / VID 识别盖世小鸡手柄（含 G7 Pro、启明星、超新星、九尾狐、风行者、天王星、灵狐、T4K 等）；提供官方支持页并支持联网查找具体型号驱动。";
            m.Keywords = new string[] { "gamesir", "盖世小鸡", "xiaoji", "小鸡游戏世界", "g7 pro", "启明星", "超新星", "九尾狐", "风行者", "天王星", "灵狐", "t4k", "g8", "x5" }; m.VidPids = new string[] { "3537:1022", "3537:6700", "3537:6701", "3537:105E", "3537:10C5", "3537:10C6", "3537:1015", "3537:103E", "3537:1050" };
            m.Features = new string[] { "品牌识别", "官方支持页", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-orionlitewireless"; m.Name = "八位堂 猎户座 青春版无线手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 猎户座 青春版无线手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "猎户座青春版无线", "orion lite wireless" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71614 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-orionlitewired"; m.Name = "八位堂 猎户座 青春版有线手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 猎户座 青春版有线手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "猎户座青春版有线", "orion lite wired" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71615 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-orionpc"; m.Name = "八位堂 猎户座 PC 版游戏手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂猎户座 PC 版有线手柄；驱动之家收录 2.00 版固件（蓝牙连接新增 Dinput 模式）。";
            m.Keywords = new string[] { "猎户座pc", "orion pc" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71616 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-orionxbox"; m.Name = "八位堂 猎户座 Xbox 版手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 猎户座 Xbox 版手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "猎户座xbox", "orion xbox" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71617 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-orionns"; m.Name = "八位堂 猎户座 NS 版手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 猎户座 NS 版手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "猎户座ns", "orion ns" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71618 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-orionwiredpc"; m.Name = "八位堂 猎户座 有线 PC 版"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 猎户座 有线 PC 版 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "猎户座有线pc" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71619 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-lite2"; m.Name = "八位堂 Lite2 游戏手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 Lite2 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "lite2", "lite 2" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71620 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-litese"; m.Name = "八位堂 Lite SE 游戏手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 Lite SE 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "litese", "lite se" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71621 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-pro2wired"; m.Name = "八位堂 Pro 2 有线版手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 Pro 2 有线版手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "pro2有线", "pro 2 有线", "pro2wired" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71622 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-pro2xbox"; m.Name = "八位堂 Pro 2 Xbox 版手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 Pro 2 Xbox 版手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "pro2xbox", "pro 2 xbox" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71623 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-m30"; m.Name = "八位堂 M30 游戏手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 M30 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "m30" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71636 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-n30pro2"; m.Name = "八位堂 N30 Pro 2 游戏手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 N30 Pro 2 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "n30pro2", "n30 pro 2" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71638 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-sf30pro2"; m.Name = "八位堂 SF30 Pro 2 游戏手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 SF30 Pro 2 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "sf30pro2", "sf30 pro 2" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71639 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-sn30pro"; m.Name = "八位堂 SN30 Pro 游戏手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 SN30 Pro 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "sn30pro", "sn30 pro" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71677 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-sn30android"; m.Name = "八位堂 SN30 安卓版手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 SN30 安卓版手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "sn30安卓", "sn30 安卓", "sn30android" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71632 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-pro2"; m.Name = "八位堂 Pro 2 游戏手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "八位堂 Pro 2 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "pro2", "pro 2" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71630 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "8bitdo-generic"; m.Name = "八位堂 其他型号游戏手柄"; m.Brand = "8BitDo 八位堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "2DC8:310B";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌 / VID 识别八位堂手柄（含 Ultimate 2 Wireless、Ultimate 2C、Ultimate 3-mode、Pro 3、SN30 Pro、SF30 Pro 等）；提供 8BitDo Ultimate Software V2 入口并支持联网查找。";
            m.Keywords = new string[] { "8bitdo", "八位堂", "ultimate", "ultimate 2", "ultimate 2c", "pro 3", "sn30", "sf30", "lite", "猎户座", "ultimate software" }; m.VidPids = new string[] { "2DC8:310B", "2DC8:6012", "2DC8:3106", "2DC8:2072" };
            m.Features = new string[] { "品牌识别", "Ultimate Software V2", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "pxn-p50"; m.Name = "莱仕达 PXN-P50 游戏手柄"; m.Brand = "PXN 莱仕达";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "莱仕达 PXN-P50 手柄；驱动之家收录 1.0 版固件（解决 Steam 无法识别的问题），官网提供 P50 霍尔版本升级包。";
            m.Keywords = new string[] { "p50", "pxn p50", "pxn-p50", "p50手柄" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71493 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "pxn-9607x"; m.Name = "莱仕达 PXN-9607X 游戏手柄"; m.Brand = "PXN 莱仕达";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "莱仕达 PXN-9607X 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "9607x", "pxn-9607x" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71494 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "pxn-0082"; m.Name = "莱仕达 PXN-0082 游戏摇杆"; m.Brand = "PXN 莱仕达";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "莱仕达 PXN-0082 游戏摇杆 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "0082", "pxn-0082" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71501 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "pxn-f16"; m.Name = "莱仕达 PXN-F16 游戏摇杆"; m.Brand = "PXN 莱仕达";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "莱仕达 PXN-F16 游戏摇杆 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "f16", "pxn-f16" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71502 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "pxn-2113pro"; m.Name = "莱仕达 PXN-2113PRO 游戏摇杆"; m.Brand = "PXN 莱仕达";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "莱仕达 PXN-2113PRO 游戏摇杆 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "2113pro", "pxn-2113pro" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71503 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "pxn-2119pro"; m.Name = "莱仕达 PXN-2119PRO 游戏摇杆"; m.Brand = "PXN 莱仕达";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "莱仕达 PXN-2119PRO 游戏摇杆 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "2119pro", "pxn-2119pro" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71504 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "pxn-v10"; m.Name = "莱仕达 PXN-V10 游戏方向盘"; m.Brand = "PXN 莱仕达";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "莱仕达 PXN-V10 游戏方向盘 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "v10", "pxn-v10", "v10方向盘" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71532 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "pxn-v12"; m.Name = "莱仕达 PXN-V12 游戏方向盘"; m.Brand = "PXN 莱仕达";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "莱仕达 PXN-V12 游戏方向盘 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "v12", "pxn-v12", "v12方向盘" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71533 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "pxn-v9"; m.Name = "莱仕达 PXN-V9 游戏方向盘"; m.Brand = "PXN 莱仕达";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "莱仕达 PXN-V9 游戏方向盘 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "v9", "pxn-v9", "v9方向盘" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71534 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "pxn-v12lite"; m.Name = "莱仕达 PXN-V12Lite 游戏方向盘"; m.Brand = "PXN 莱仕达";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "莱仕达 PXN-V12Lite 游戏方向盘 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "v12lite", "pxn-v12lite" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71539 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "pxn-generic"; m.Name = "莱仕达 其他型号手柄 / 方向盘 / 摇杆"; m.Brand = "PXN 莱仕达";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌识别莱仕达手柄、方向盘与摇杆；提供 PXN 官方下载中心（PXN NEXUS / SimRacing）与旧版驱动固件页，支持联网查找具体型号。";
            m.Keywords = new string[] { "pxn", "莱仕达", "p20", "p30", "9603", "9613", "9618", "v900", "v3", "simracing", "pxn nexus" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "官方下载中心", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "machenike-g5prom"; m.Name = "机械师 G5 Pro 三模版游戏手柄"; m.Brand = "Machenike 机械师";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "机械师 G5 Pro 三模版游戏手柄；驱动之家收录 V1.0_230621a 固件（修复震动手动调节、连发切换与背键问题）。";
            m.Keywords = new string[] { "g5pro三模", "g5 pro 三模", "g5 pro三模版" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71694 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "machenike-g5prod"; m.Name = "机械师 G5 Pro 双模版游戏手柄"; m.Brand = "Machenike 机械师";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "机械师 G5 Pro 双模版游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "g5pro双模", "g5 pro 双模" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71695 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "machenike-g6"; m.Name = "机械师 G6 游戏手柄"; m.Brand = "Machenike 机械师";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "机械师 G6 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "g6", "machenike g6", "g6 手柄" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71696 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "machenike-hg510"; m.Name = "机械师 HG510 游戏手柄"; m.Brand = "Machenike 机械师";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "机械师 HG510 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "hg510" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71699 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "machenike-hg603w"; m.Name = "机械师 HG603W 游戏手柄"; m.Brand = "Machenike 机械师";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "机械师 HG603W 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "hg603w", "hg603" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71700 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "machenike-hg300w"; m.Name = "机械师 HG300W 游戏手柄"; m.Brand = "Machenike 机械师";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "机械师 HG300W 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "hg300w", "hg300" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71697 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "machenike-hg503w"; m.Name = "机械师 HG503W 游戏手柄"; m.Brand = "Machenike 机械师";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "机械师 HG503W 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "hg503w", "hg503" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h71698 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "machenike-generic"; m.Name = "机械师 其他型号游戏手柄"; m.Brand = "Machenike 机械师";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌识别机械师手柄（含新款 G5 / G7 / G9 等）；提供机械师官网与驱动之家品牌页，支持联网查找具体型号驱动。";
            m.Keywords = new string[] { "machenike", "机械师", "g5", "g7", "g9", "hg" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "官网入口", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-superlegendexcellence"; m.Name = "致动 超级传奇卓越 游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动超级传奇卓越手柄；支持 hub.zd2015.com 网页驱动与致动游戏地带 PC/APP 配置（宏录制、摇杆曲线等）。";
            m.Keywords = new string[] { "超级传奇卓越", "超级传奇卓越版", "super legend excellence", "超传卓越" }; m.VidPids = new string[0];
            m.Features = new string[] { "网页驱动 HUB", "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-ultimatelegend"; m.Name = "致动 终极传奇 / 终极传奇U 游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动终极传奇系列手柄；支持 hub.zd2015.com 网页驱动（USB 直连），官方提供 PC/APP 软件与宏录制、8K 回报率调校说明。";
            m.Keywords = new string[] { "终极传奇", "终极传奇u", "ultimate legend" }; m.VidPids = new string[0];
            m.Features = new string[] { "网页驱动 HUB", "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-ds4board"; m.Name = "致动 DS4 改装替换主板"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动 DS4 改装替换主板；支持 hub.zd2015.com 网页驱动与致动游戏地带 APP，可调按键、体感、宏与触摸板功能。";
            m.Keywords = new string[] { "ds4主板", "ds4改装", "ds4替换主板", "ds4 replacement board", "致动ds4" }; m.VidPids = new string[0];
            m.Features = new string[] { "网页驱动 HUB", "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-classicformulaulte"; m.Name = "致动 经典方程 Ultra（CE40U）游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动经典方程 Ultra 竞技版手柄；官方说明书说明可在 P/X 档按背部 FN 一键打开 hub.zd2015.com 网页驱动。";
            m.Keywords = new string[] { "经典方程ultra", "经典方程", "ce40u", "j30u" }; m.VidPids = new string[0];
            m.Features = new string[] { "网页驱动 HUB", "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-classiclegendj30"; m.Name = "致动 经典传奇 J30 游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动经典传奇 J30 手柄；官方提供说明书与致动游戏地带 PC/APP 配置（体感、扳机、宏）。";
            m.Keywords = new string[] { "经典传奇j30", "经典传奇", "j30" }; m.VidPids = new string[0];
            m.Features = new string[] { "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-classiclegendultra"; m.Name = "致动 经典传奇 Ultra（J30U）游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动经典传奇 Ultra 手柄；官方提供说明书、致动游戏地带 PC/APP 与曲线 / 超采样设置。";
            m.Keywords = new string[] { "经典传奇ultra", "j30u" }; m.VidPids = new string[0];
            m.Features = new string[] { "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-legendexcellentl"; m.Name = "致动 传奇卓越 L 游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动 传奇卓越 L 游戏手柄；官方提供说明书与致动游戏地带 PC/APP 配置，支持联网查找驱动、固件与说明书。";
            m.Keywords = new string[] { "传奇卓越l", "传奇l卓越" }; m.VidPids = new string[0];
            m.Features = new string[] { "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-legendlpioneer"; m.Name = "致动 传奇 L 先锋版游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动 传奇 L 先锋版游戏手柄；官方提供说明书与致动游戏地带 PC/APP 配置，支持联网查找驱动、固件与说明书。";
            m.Keywords = new string[] { "传奇l先锋版", "传奇先锋版" }; m.VidPids = new string[0];
            m.Features = new string[] { "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-oplusexcellent"; m.Name = "致动 O+卓越 / 卓越青春版游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动 O+卓越 / 卓越青春版游戏手柄；官方提供说明书与致动游戏地带 PC/APP 配置，支持联网查找驱动、固件与说明书。";
            m.Keywords = new string[] { "o+卓越", "o卓越", "o+青春版", "o+卓越青春版" }; m.VidPids = new string[0];
            m.Features = new string[] { "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-oplusvanguard"; m.Name = "致动 O+先锋版 / 青春版游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动 O+先锋版 / 青春版游戏手柄；官方提供说明书与致动游戏地带 PC/APP 配置，支持联网查找驱动、固件与说明书。";
            m.Keywords = new string[] { "o+先锋版", "o+青春版", "o先锋版" }; m.VidPids = new string[0];
            m.Features = new string[] { "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-oglow"; m.Name = "致动 O炫光 / 马卡龙版游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动 O炫光 / 马卡龙版游戏手柄；官方提供说明书与致动游戏地带 PC/APP 配置，支持联网查找驱动、固件与说明书。";
            m.Keywords = new string[] { "o炫光", "马卡龙", "o马卡龙" }; m.VidPids = new string[0];
            m.Features = new string[] { "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-ohall"; m.Name = "致动 O霍尔版游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动 O霍尔版游戏手柄；官方提供说明书与致动游戏地带 PC/APP 配置，支持联网查找驱动、固件与说明书。";
            m.Keywords = new string[] { "o霍尔", "o霍尔版" }; m.VidPids = new string[0];
            m.Features = new string[] { "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-owired"; m.Name = "致动 O有线版游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动 O有线版游戏手柄；官方提供说明书与致动游戏地带 PC/APP 配置，支持联网查找驱动、固件与说明书。";
            m.Keywords = new string[] { "o有线", "o有线版" }; m.VidPids = new string[0];
            m.Features = new string[] { "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-olite"; m.Name = "致动 O lite 游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动 O lite 游戏手柄；官方提供说明书与致动游戏地带 PC/APP 配置，支持联网查找驱动、固件与说明书。";
            m.Keywords = new string[] { "olite", "o lite", "olight" }; m.VidPids = new string[0];
            m.Features = new string[] { "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-shadowy"; m.Name = "致动 影翼 Y / 影翼 Pro 游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动 影翼 Y / 影翼 Pro 游戏手柄；官方提供说明书与致动游戏地带 PC/APP 配置，支持联网查找驱动、固件与说明书。";
            m.Keywords = new string[] { "影翼y", "影翼pro", "影翼" }; m.VidPids = new string[0];
            m.Features = new string[] { "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-heguangzhe"; m.Name = "致动 荷光者-经典传奇游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "致动 荷光者-经典传奇游戏手柄；官方提供说明书与致动游戏地带 PC/APP 配置，支持联网查找驱动、固件与说明书。";
            m.Keywords = new string[] { "荷光者", "荷光者经典传奇" }; m.VidPids = new string[0];
            m.Features = new string[] { "致动官网", "PC/APP 软件", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com / zd2015.com/qudong · 说明书中心 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "zd-generic"; m.Name = "致动 其他型号游戏手柄"; m.Brand = "致动 ZD";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "致动官网 zd2015.com"; m.Summary = "按品牌识别致动手柄；提供致动网页驱动 hub.zd2015.com、PC/APP 下载页（zd2015.com/qudong）与说明书中心，并支持联网查找具体型号。";
            m.Keywords = new string[] { "zd", "致动", "zhidong", "zd2015", "zd2015.com", "o+", "o lite", "经典方程", "经典传奇", "超级传奇", "终极传奇" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "网页驱动 HUB", "PC/APP 下载", "说明书中心" }; m.Specs = new string[] { "官方入口：hub.zd2015.com · 软件下载 zd2015.com/qudong · 说明书 zd2015.com/page81" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "razer-raijute"; m.Name = "雷蛇 Raiju Tournament Edition 手柄"; m.Brand = "Razer 雷蛇";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "雷蛇 Raiju Tournament Edition 手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "raiju", "raiju tournament", "razer raiju" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h60571 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "razer-hydra"; m.Name = "雷蛇 Hydra 九头灵蛇手柄"; m.Brand = "Razer 雷蛇";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "雷蛇 Hydra 九头灵蛇手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "hydra", "九头灵蛇" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h45529 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "razer-generic"; m.Name = "雷蛇 其他型号游戏手柄"; m.Brand = "Razer 雷蛇";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌识别雷蛇手柄（Wolverine 狼蛛 / Kishi 骑仕 / Raiju 等）；提供雷蛇官方支持（Synapse 雷云）与驱动之家品牌页，支持联网查找具体型号驱动。";
            m.Keywords = new string[] { "razer", "雷蛇", "wolverine", "狼蛛", "kishi", "骑仕", "raiju", "synapse", "雷云" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "Synapse 雷云入口", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "logitech-g923"; m.Name = "罗技 G923 TRUEFORCE 赛车方向盘"; m.Brand = "Logitech 罗技";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "罗技 G923 TRUEFORCE 赛车方向盘 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "g923", "trueforce" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h61273 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "logitech-g920"; m.Name = "罗技 G920 / G29 DRIVING FORCE 方向盘"; m.Brand = "Logitech 罗技";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "罗技 G920 / G29 DRIVING FORCE 方向盘 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "g920", "g29", "driving force" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h61272 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "logitech-wingman"; m.Name = "罗技 WingMan 系列游戏设备"; m.Brand = "Logitech 罗技";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "罗技 WingMan 系列游戏设备 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "wingman" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h45575 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "logitech-g940"; m.Name = "罗技 G940 飞行摇杆"; m.Brand = "Logitech 罗技";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "罗技 G940 飞行摇杆 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "g940" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h45577 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "logitech-generic"; m.Name = "罗技 其他型号游戏手柄"; m.Brand = "Logitech 罗技";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌识别罗技手柄 / 方向盘（F310 / F710 / G920 / G923 等）；提供 Logitech 官方支持与驱动之家品牌页，支持联网查找具体型号驱动。";
            m.Keywords = new string[] { "logitech", "罗技", "f310", "f710", "f510", "g hub", "ghub", "gaming software" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "G HUB / 官方支持", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "xbox-xboxone"; m.Name = "微软 Xbox One 无线控制器"; m.Brand = "Microsoft 微软 Xbox";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "045E:02D1";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "微软 Xbox One 无线控制器；Windows 10/11 通常免驱，可通过 Xbox Accessories（Xbox 配件）应用更新固件与映射按键。";
            m.Keywords = new string[] { "xboxone", "xbox one", "xbox one controller", "xbox one wireless" }; m.VidPids = new string[] { "045E:02D1" };
            m.Features = new string[] { "系统免驱", "Xbox Accessories", "官方支持" }; m.Specs = new string[] { "驱动说明：Win10/11 使用系统 XInput 驱动 · 固件/映射用 Xbox Accessories" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "xbox-xbox360"; m.Name = "微软 Xbox 360 控制器"; m.Brand = "Microsoft 微软 Xbox";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "045E:028E";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "微软 Xbox 360 有线 / 无线控制器；Windows 需要 Xbox 360 Controller for Windows 驱动（无线需要专用接收器驱动）。";
            m.Keywords = new string[] { "xbox360", "xbox 360", "xbox 360 controller", "xbox360controller" }; m.VidPids = new string[] { "045E:028E" };
            m.Features = new string[] { "Xbox 360 驱动", "官方支持", "联网查驱动" }; m.Specs = new string[] { "驱动说明：安装 Xbox 360 Controller for Windows（无线需 Xbox 360 无线接收器）" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "xbox-xboxseries"; m.Name = "微软 Xbox 无线控制器（Series X|S / 新款）"; m.Brand = "Microsoft 微软 Xbox";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "045E:02EA";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "微软 Xbox Series X|S 及新款 Xbox 无线控制器；USB / 蓝牙连接通常免驱，固件与按键映射由 Xbox Accessories 应用管理。";
            m.Keywords = new string[] { "xboxseries", "xbox series", "xbox wireless controller", "xbox 无线控制器", "xbox series x", "xbox series s", "xbox controller" }; m.VidPids = new string[] { "045E:02EA", "045E:0B12" };
            m.Features = new string[] { "系统免驱", "Xbox Accessories", "蓝牙 / USB" }; m.Specs = new string[] { "驱动说明：Win10/11 使用系统 XInput 驱动 · 固件/映射用 Xbox Accessories" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "xbox-xboxelite"; m.Name = "微软 Xbox Elite 精英系列手柄"; m.Brand = "Microsoft 微软 Xbox";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "微软 Xbox Elite 精英系列手柄；Windows 下通过 Xbox Accessories 应用配置拨片、摇杆曲线与固件更新。";
            m.Keywords = new string[] { "xboxelite", "xbox elite", "elite series", "xbox elite series 2", "xbox精英", "精英手柄" }; m.VidPids = new string[0];
            m.Features = new string[] { "Xbox Accessories", "官方支持", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "xbox-generic"; m.Name = "微软 Xbox 其他控制器"; m.Brand = "Microsoft 微软 Xbox";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌识别微软 Xbox 控制器；提供 Xbox 官方支持与联网查找驱动（Xbox 360 / Xbox One / Series / Elite 对应方案不同）。";
            m.Keywords = new string[] { "xbox", "microsoft", "微软" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "Xbox 官方支持", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "sony-dualsense"; m.Name = "索尼 DualSense (PS5) 无线控制器"; m.Brand = "SONY 索尼 PlayStation";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "054C:0CE6";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "索尼 DualSense PS5 手柄；Windows 下 USB / 蓝牙基础输入免驱，触觉反馈、自适应扳机、灯效与固件需 PlayStation Accessories（原 Firmware Updater）等官方支持。";
            m.Keywords = new string[] { "dualsense", "ps5 controller", "ps5手柄", "dualsense wireless controller" }; m.VidPids = new string[] { "054C:0CE6" };
            m.Features = new string[] { "USB / 蓝牙输入", "PlayStation 官方支持", "联网查驱动" }; m.Specs = new string[] { "官方支持：PlayStation 官方页面 · 固件/高级功能需 DualSense 官方工具" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "sony-dualsenseedge"; m.Name = "索尼 DualSense Edge (PS5) 无线控制器"; m.Brand = "SONY 索尼 PlayStation";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "054C:0DF2";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "索尼 DualSense Edge PS5 精英手柄；Windows 基础输入免驱，自定义按键 / 摇杆模块与固件通过官方支持工具管理。";
            m.Keywords = new string[] { "dualsenseedge", "dualsense edge", "dual sense edge" }; m.VidPids = new string[] { "054C:0DF2" };
            m.Features = new string[] { "USB / 蓝牙输入", "PlayStation 官方支持", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "sony-dualshock4"; m.Name = "索尼 DualShock 4 (PS4) 无线控制器"; m.Brand = "SONY 索尼 PlayStation";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "054C:05C4";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "索尼 DualShock 4 PS4 手柄；Windows 下 USB / 蓝牙基础输入免驱，触摸板与体感高级功能可参考 Steam Input 或第三方工具。";
            m.Keywords = new string[] { "dualshock4", "dualshock 4", "dualshock", "ps4 controller", "ps4手柄" }; m.VidPids = new string[] { "054C:05C4", "054C:09CC" };
            m.Features = new string[] { "USB / 蓝牙输入", "PlayStation 官方支持", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "sony-psclassic"; m.Name = "索尼 PS 系列经典手柄"; m.Brand = "SONY 索尼 PlayStation";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "索尼 PS 系列经典手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "psclassic", "ps1", "ps2", "ps3", "playstation classic" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h45525 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "sony-generic"; m.Name = "索尼 PlayStation 其他控制器"; m.Brand = "SONY 索尼 PlayStation";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌识别索尼 PlayStation 控制器（DualShock / DualSense / DualSense Edge 等）；提供 PlayStation 官方支持并支持联网查找驱动与官方工具。";
            m.Keywords = new string[] { "sony", "索尼", "playstation", "ps4", "ps5", "dualshock", "dualsense" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "PlayStation 官方支持", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "nintendo-switchpro"; m.Name = "任天堂 Switch Pro 控制器"; m.Brand = "Nintendo 任天堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "057E:2009";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "任天堂 Switch Pro 控制器；Windows 可通过蓝牙连接，部分游戏需 Steam Input 或第三方映射工具；固件更新由 Switch 主机完成。";
            m.Keywords = new string[] { "switchpro", "switch pro", "pro controller", "switch pro controller", "pro手柄" }; m.VidPids = new string[] { "057E:2009" };
            m.Features = new string[] { "蓝牙连接", "任天堂官方支持", "联网查驱动" }; m.Specs = new string[] { "连接说明：Windows 蓝牙配对（名称 Pro Controller）；固件与配对更新由 Switch 主机完成" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "nintendo-joycon"; m.Name = "任天堂 Joy-Con (L/R) 手柄"; m.Brand = "Nintendo 任天堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "057E:2006";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "任天堂 Switch Joy-Con 左右手柄；Windows 蓝牙可连接单只 Joy-Con，组合握把需第三方工具或 Switch 主机使用。";
            m.Keywords = new string[] { "joycon", "joy-con", "joy con", "joy-con (l)", "joy-con (r)" }; m.VidPids = new string[] { "057E:2006", "057E:2007" };
            m.Features = new string[] { "蓝牙连接", "任天堂官方支持", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "nintendo-wii"; m.Name = "任天堂 Wii 控制器 / 传统手柄"; m.Brand = "Nintendo 任天堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "任天堂 Wii 控制器 / 传统手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "wii", "wii controller", "wii 控制器", "wii传统手柄", "wii classic" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h45538 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "nintendo-generic"; m.Name = "任天堂 其他控制器"; m.Brand = "Nintendo 任天堂";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌识别任天堂 Switch / Wii 控制器；提供任天堂官方支持并支持联网查找驱动与连接说明。";
            m.Keywords = new string[] { "nintendo", "任天堂", "switch", "joy-con", "joycon", "pro controller" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "任天堂官方支持", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "rog-xitepad"; m.Name = "华硕 ROG Xitepad 魔技手柄"; m.Brand = "ASUS ROG 华硕玩家国度";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "华硕 ROG Xitepad 魔技手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "xitepad", "魔技手柄" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h45535 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "rog-centurion71"; m.Name = "华硕 ROG Centurion 7.1 游戏耳机"; m.Brand = "ASUS ROG 华硕玩家国度";
            m.Category = "headset"; m.CategoryLabel = "游戏耳机"; m.HardwareId = "0B05:1815";
            m.SourceLabel = "ASUS ROG 官方安装包解析（HSROGCenturionEJQDv1117.exe）"; m.Summary = "ASUS ROG Centurion 7.1 游戏耳机官方音频驱动安装包（1.1.17）：为 USB Audio 设备安装 A-Volute Nahimic Virtual Home Theater sAPO。";
            m.Keywords = new string[] { "centurion", "rog 7.1", "rog71", "centurion 7.1", "rog centurion" }; m.VidPids = new string[] { "0B05:1815" };
            m.Features = new string[] { "USB 7.1 虚拟环绕声", "A-Volute Nahimic sAPO", "官方 INF 解析" }; m.Specs = new string[] { "硬件 ID：USB\\VID_0B05&PID_1815&MI_00 · 驱动 8.12.12.254（2016-11-24）· 安装包 1.1.17" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "rog-generic"; m.Name = "ASUS ROG 其他游戏手柄"; m.Brand = "ASUS ROG 华硕玩家国度";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌识别 ASUS ROG 游戏手柄 / 游戏外设；提供 ROG 官方支持（Armoury Crate / 驱动下载）并支持联网查找具体型号驱动。";
            m.Keywords = new string[] { "rog", "asus", "华硕", "玩家国度", "raikiri", "雷切", "kunai", "armoury crate", "centurion" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "ROG 官方支持", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "rapoo-v600s"; m.Name = "雷柏 V600S 游戏手柄"; m.Brand = "RAPOO 雷柏";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "雷柏 V600S 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "v600s", "rapoo v600s" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h60631 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "rapoo-v600"; m.Name = "雷柏 V600 游戏手柄"; m.Brand = "RAPOO 雷柏";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "雷柏 V600 游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "v600", "rapoo v600" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h45541 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "rapoo-v30"; m.Name = "雷柏 V30 无线游戏手柄"; m.Brand = "RAPOO 雷柏";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "驱动之家 + 品牌官网"; m.Summary = "雷柏 V30 无线游戏手柄 驱动、固件与官方支持入口；支持联网查找具体型号的最新驱动与说明。";
            m.Keywords = new string[] { "v30", "rapoo v30" }; m.VidPids = new string[0];
            m.Features = new string[] { "驱动之家收录", "官方入口", "联网查驱动" }; m.Specs = new string[] { "驱动之家型号 h45540 · 点击「驱动与信息」查看驱动页与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "rapoo-generic"; m.Name = "雷柏 其他型号游戏手柄"; m.Brand = "RAPOO 雷柏";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌识别雷柏游戏手柄；提供雷柏驱动下载中心与驱动之家品牌页，支持联网查找具体型号驱动。";
            m.Keywords = new string[] { "rapoo", "雷柏", "v600", "v600s" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "雷柏驱动中心", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "steelseries-generic"; m.Name = "赛睿 其他型号游戏手柄"; m.Brand = "SteelSeries 赛睿";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌识别 SteelSeries 赛睿游戏手柄（Stratus Duo / Stratus+ / Nimbus 等）；提供 SteelSeries 官方支持（GG）并支持联网查找具体型号驱动。";
            m.Keywords = new string[] { "steelseries", "赛睿", "stratus", "nimbus", "gg" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "SteelSeries GG", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "thrustmaster-generic"; m.Name = "图马思特 其他游戏手柄 / 方向盘 / 摇杆"; m.Brand = "Thrustmaster 图马思特";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌识别 Thrustmaster 图马思特手柄、方向盘与飞行摇杆；提供 Thrustmaster 官方支持并支持联网查找具体型号驱动与固件。";
            m.Keywords = new string[] { "thrustmaster", "图马思特", "t128", "t248", "t300", "t500", "tx", "eswap", "hotas" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "官方支持", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            m = new BrandDeviceModel();
            m.Id = "a4tech-generic"; m.Name = "双飞燕 / 血手幽灵 其他型号游戏手柄"; m.Brand = "A4Tech 双飞燕";
            m.Category = "gamepad"; m.CategoryLabel = "游戏手柄"; m.HardwareId = "";
            m.SourceLabel = "品牌官网 / 官方入口"; m.Summary = "按品牌识别双飞燕 / 血手幽灵游戏手柄；提供血手幽灵官方驱动下载页与驱动之家品牌页，支持联网查找具体型号驱动。";
            m.Keywords = new string[] { "a4tech", "双飞燕", "bloody", "血手幽灵", "bloody gamepad" }; m.VidPids = new string[0];
            m.Features = new string[] { "品牌识别", "官方驱动下载", "联网查驱动" }; m.Specs = new string[] { "点击「驱动与信息」查看官方入口与联网结果" };
            list.Add(m);
            return list;
        }

        public static Dictionary<string, GamepadModelExtra> CreateExtras()
        {
            Dictionary<string, GamepadModelExtra> d = new Dictionary<string, GamepadModelExtra>(StringComparer.OrdinalIgnoreCase);
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71555-0-0-0-0-1-1.htm";
                x.DriverTitle = "北通宙斯2游戏手柄驱动（北通游戏厅）1.5.7 版 For Windows";
                x.DriverMeta = "1.5.7 · 2021-03-09 · 90.09 MB · 驱动";
                x.DriverUrl = "https://drivers.mydrivers.com/drivers/596_238419.htm";
                x.ExtraLabel = "北通游戏厅 1.5.7";
                x.ExtraUrl = "https://drivers.mydrivers.com/drivers/596_238432.htm";
                d["betop-zeus2"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71556-0-0-0-0-1-1.htm";
                d["betop-zeus"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71557-0-0-0-0-1-1.htm";
                d["betop-asura2promulti"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71558-0-0-0-0-1-1.htm";
                x.DriverTitle = "北通阿修罗2Pro游戏手柄驱动（北通游戏厅）1.5.7 版 For Windows";
                x.DriverMeta = "1.5.7 · 2021-03-09 · 90.09 MB · 驱动";
                x.DriverUrl = "https://drivers.mydrivers.com/drivers/596_238422.htm";
                x.ExtraLabel = "北通游戏厅 1.5.7";
                x.ExtraUrl = "https://drivers.mydrivers.com/drivers/596_238432.htm";
                d["betop-asura2pro"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71559-0-0-0-0-1-1.htm";
                d["betop-asura2ns"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71560-0-0-0-0-1-1.htm";
                d["betop-asura3s"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71561-0-0-0-0-1-1.htm";
                d["betop-asura3"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71562-0-0-0-0-1-1.htm";
                d["betop-asura2"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71563-0-0-0-0-1-1.htm";
                d["betop-bat4"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71564-0-0-0-0-1-1.htm";
                d["betop-bat3"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71565-0-0-0-0-1-1.htm";
                d["betop-spartan2"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71566-0-0-0-0-1-1.htm";
                d["betop-spartanshadow"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71567-0-0-0-0-1-1.htm";
                d["betop-shenying"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71578-0-0-0-0-1-1.htm";
                d["betop-g3"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71579-0-0-0-0-1-1.htm";
                d["betop-g2"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71580-0-0-0-0-1-1.htm";
                d["betop-g1"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1184/h71584-0-0-0-0-1-1.htm";
                d["betop-h1"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2495/h71268-0-0-0-0-1-1.htm";
                x.DriverTitle = "飞智八爪鱼3游戏手柄工具 2.5.4.8 版 For Windows";
                x.DriverMeta = "2.5.4.8 · 2023-05-01 · 95.60 MB · 应用工具";
                x.DriverUrl = "https://drivers.mydrivers.com/drivers/594_237971.htm";
                x.ExtraLabel = "飞智空间站 PC 版 2.5.4.8";
                x.ExtraUrl = "https://drivers.mydrivers.com/drivers/594_237979.htm";
                d["flydigi-apex3"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2495/h71269-0-0-0-0-1-1.htm";
                d["flydigi-vader3"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2495/h71270-0-0-0-0-1-1.htm";
                x.DriverTitle = "飞智黑武士3 Pro游戏手柄工具 2.5.4.8 版 For Windows";
                x.DriverMeta = "2.5.4.8 · 2023-05-01 · 95.60 MB · 应用工具";
                x.DriverUrl = "https://drivers.mydrivers.com/drivers/594_237973.htm";
                x.ExtraLabel = "飞智空间站 PC 版 2.5.4.8";
                x.ExtraUrl = "https://drivers.mydrivers.com/drivers/594_237979.htm";
                d["flydigi-vader3pro"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2495/h71271-0-0-0-0-1-1.htm";
                d["flydigi-direwolfmulti"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2495/h71273-0-0-0-0-1-1.htm";
                d["flydigi-direwolf"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2495/h71274-0-0-0-0-1-1.htm";
                d["flydigi-apex2"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2495/h71275-0-0-0-0-1-1.htm";
                d["flydigi-wasp2"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2495/h71281-0-0-0-0-1-1.htm";
                d["flydigi-yibing"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2495/h71282-0-0-0-0-1-1.htm";
                d["flydigi-shadow"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71588-0-0-0-0-1-1.htm";
                x.DriverTitle = "GameSir 盖世小鸡 G7 SE 游戏手柄驱动 0.1.6 版 For Windows";
                x.DriverMeta = "0.1.6 · 2023-01-01 · 66.71 MB · 驱动";
                x.DriverUrl = "https://drivers.mydrivers.com/drivers/596_238455.htm";
                d["gamesir-g7se"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71589-0-0-0-0-1-1.htm";
                d["gamesir-g7"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71590-0-0-0-0-1-1.htm";
                d["gamesir-t4huanjing"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71591-0-0-0-0-1-1.htm";
                d["gamesir-t4pro"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71592-0-0-0-0-1-1.htm";
                d["gamesir-x2pro"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71593-0-0-0-0-1-1.htm";
                d["gamesir-t4mini"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71594-0-0-0-0-1-1.htm";
                d["gamesir-t4start"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71595-0-0-0-0-1-1.htm";
                d["gamesir-t3s"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71596-0-0-0-0-1-1.htm";
                d["gamesir-t3"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71597-0-0-0-0-1-1.htm";
                d["gamesir-x3aurora"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71598-0-0-0-0-1-1.htm";
                d["gamesir-f8pro"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71599-0-0-0-0-1-1.htm";
                d["gamesir-x2"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71600-0-0-0-0-1-1.htm";
                d["gamesir-g6"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71601-0-0-0-0-1-1.htm";
                d["gamesir-f4"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2499/h71602-0-0-0-0-1-1.htm";
                d["gamesir-f5"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71614-0-0-0-0-1-1.htm";
                d["8bitdo-orionlitewireless"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71615-0-0-0-0-1-1.htm";
                d["8bitdo-orionlitewired"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71616-0-0-0-0-1-1.htm";
                x.DriverTitle = "八位堂猎户座 PC 版游戏手柄固件 2.00 版 For Windows";
                x.DriverMeta = "2.00 · 2023-07-01 · 15.10 MB · 固件";
                x.DriverUrl = "https://drivers.mydrivers.com/drivers/596_238501.htm";
                d["8bitdo-orionpc"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71617-0-0-0-0-1-1.htm";
                d["8bitdo-orionxbox"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71618-0-0-0-0-1-1.htm";
                d["8bitdo-orionns"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71619-0-0-0-0-1-1.htm";
                d["8bitdo-orionwiredpc"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71620-0-0-0-0-1-1.htm";
                d["8bitdo-lite2"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71621-0-0-0-0-1-1.htm";
                d["8bitdo-litese"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71622-0-0-0-0-1-1.htm";
                d["8bitdo-pro2wired"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71623-0-0-0-0-1-1.htm";
                d["8bitdo-pro2xbox"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71636-0-0-0-0-1-1.htm";
                d["8bitdo-m30"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71638-0-0-0-0-1-1.htm";
                d["8bitdo-n30pro2"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71639-0-0-0-0-1-1.htm";
                d["8bitdo-sf30pro2"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71677-0-0-0-0-1-1.htm";
                d["8bitdo-sn30pro"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71632-0-0-0-0-1-1.htm";
                d["8bitdo-sn30android"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2500/h71630-0-0-0-0-1-1.htm";
                d["8bitdo-pro2"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2497/h71493-0-0-0-0-1-1.htm";
                x.DriverTitle = "莱仕达 PXN-P50 游戏手柄固件 1.0 版 For Windows";
                x.DriverMeta = "1.0 · 2023-06-19 · 6.19 MB · 固件";
                x.DriverUrl = "https://drivers.mydrivers.com/drivers/595_238310.htm";
                d["pxn-p50"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2497/h71494-0-0-0-0-1-1.htm";
                d["pxn-9607x"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2497/h71501-0-0-0-0-1-1.htm";
                d["pxn-0082"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2497/h71502-0-0-0-0-1-1.htm";
                d["pxn-f16"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2497/h71503-0-0-0-0-1-1.htm";
                d["pxn-2113pro"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2497/h71504-0-0-0-0-1-1.htm";
                d["pxn-2119pro"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2497/h71532-0-0-0-0-1-1.htm";
                d["pxn-v10"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2497/h71533-0-0-0-0-1-1.htm";
                d["pxn-v12"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2497/h71534-0-0-0-0-1-1.htm";
                d["pxn-v9"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2497/h71539-0-0-0-0-1-1.htm";
                d["pxn-v12lite"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2374/h71694-0-0-0-0-1-1.htm";
                x.DriverTitle = "机械师 G5 Pro 三模版游戏手柄固件 V1.0_230621a 版 For Windows";
                x.DriverMeta = "V1.0_230621a · 2023-06-25 · 64.04 MB · 固件";
                x.DriverUrl = "https://drivers.mydrivers.com/drivers/596_238575.htm";
                d["machenike-g5prom"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2374/h71695-0-0-0-0-1-1.htm";
                d["machenike-g5prod"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2374/h71696-0-0-0-0-1-1.htm";
                d["machenike-g6"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2374/h71699-0-0-0-0-1-1.htm";
                d["machenike-hg510"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2374/h71700-0-0-0-0-1-1.htm";
                d["machenike-hg603w"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2374/h71697-0-0-0-0-1-1.htm";
                d["machenike-hg300w"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-2374/h71698-0-0-0-0-1-1.htm";
                d["machenike-hg503w"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.WebHubUrl = "https://hub.zd2015.com/";
                d["zd-superlegendexcellence"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.WebHubUrl = "https://hub.zd2015.com/";
                d["zd-ultimatelegend"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.WebHubUrl = "https://hub.zd2015.com/";
                d["zd-ds4board"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.WebHubUrl = "https://hub.zd2015.com/";
                d["zd-classicformulaulte"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.WebHubUrl = "https://hub.zd2015.com/";
                d["zd-generic"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1092/h60571-0-0-0-0-1-1.htm";
                d["razer-raijute"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1092/h45529-0-0-0-0-1-1.htm";
                d["razer-hydra"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-577/h61273-0-0-0-0-1-1.htm";
                d["logitech-g923"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-577/h61272-0-0-0-0-1-1.htm";
                d["logitech-g920"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-577/h45575-0-0-0-0-1-1.htm";
                d["logitech-wingman"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-577/h45577-0-0-0-0-1-1.htm";
                d["logitech-g940"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-630/h45566-0-0-0-0-1-1.htm";
                d["xbox-xboxone"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-875/h45525-0-0-0-0-1-1.htm";
                d["sony-psclassic"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1551/h45538-0-0-0-0-1-1.htm";
                d["nintendo-wii"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-139/h45535-0-0-0-0-1-1.htm";
                d["rog-xitepad"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.LocalPackagePath = "D:\\下载\\HSROGCenturionEJQDv1117.exe";
                d["rog-centurion71"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1568/h60631-0-0-0-0-1-1.htm";
                d["rapoo-v600s"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1568/h45541-0-0-0-0-1-1.htm";
                d["rapoo-v600"] = x;
            }
            {
                GamepadModelExtra x = new GamepadModelExtra();
                x.ModelPageUrl = "https://drivers.mydrivers.com/s-32-1568/h45540-0-0-0-0-1-1.htm";
                d["rapoo-v30"] = x;
            }
            return d;
        }
    }
}
