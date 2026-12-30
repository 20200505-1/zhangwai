using System;
using System.Collections.Generic;

namespace PeripheralBattery
{
    /// <summary>HECATE 1.2.2 官方 Windows 客户端 data\\devices\\*.json 提取的静态型号资料（34 条配置）。</summary>
    internal static class HecateModels
    {
        public static List<BrandDeviceModel> Create()
        {
            List<BrandDeviceModel> list = new List<BrandDeviceModel>();
            list.Add(new BrandDeviceModel
            {
                Id = "g2pro",
                Name = "HECATE G2 PRO",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A100（有线/USB） · C-Media USB 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 连接 · 7.1 环绕声",
                Keywords = new string[] { "g2pro", "HECATE G2 PRO", "G2 PRO" },
                VidPids = new string[] { "35BB:A100" },
                Features = new string[] { "主音量调节", "通话音量", "均衡器 EQ", "通话降噪", "麦克风降噪", "智能音量", "音频增强", "动态低音", "人声清晰", "7.1 环绕声", "7.1 线控", "麦克风音量", "麦克风静音线控", "魔音变声", "监听音量", "有线连接" },
                Specs = new string[] { "音频方案 C-Media USB · 控制中心可调 EQ / 麦克风降噪", "灯效 3 种：Constant / Breathe / Repeat Color" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g1500bar",
                Name = "HECATE G1500 BAR",
                Brand = "HECATE",
                Category = "speaker",
                CategoryLabel = "音响",
                HardwareId = "VID:PID 35BB:B001（有线/USB） · C-Media Xear 音效方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 连接 · 7.1 环绕声",
                Keywords = new string[] { "g1500bar", "HECATE G1500 BAR", "G1500 BAR" },
                VidPids = new string[] { "35BB:B001" },
                Features = new string[] { "主音量调节", "均衡器 EQ", "智能音量", "音频增强", "动态低音", "人声清晰", "7.1 环绕声", "7.1 环绕声增强", "麦克风音量", "魔音变声", "有线连接", "蓝牙连接" },
                Specs = new string[] { "音频方案 C-Media Xear · 7.1 虚拟环绕 / 音效", "灯效 5 种：Constant / Breathe / Blink Slow / Blink Fast …" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g3mpro_upgrades",
                Name = "HECATE G3M PRO升级版",
                Brand = "HECATE",
                Category = "mouse",
                CategoryLabel = "鼠标",
                HardwareId = "VID:PID 35BB:D3FC（有线/USB） / 35BB:D3FB（2.4G） · HID USB 控制方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "32000 DPI · PAW3395 · 有线 / 无线 连接",
                Keywords = new string[] { "g3mpro_upgrades", "HECATE G3M PRO升级版", "G3M PRO升级版" },
                VidPids = new string[] { "35BB:D3FC", "35BB:D3FB" },
                Features = new string[] { "电量显示", "2.4G 连接", "有线连接" },
                Specs = new string[] { "DPI 32000 · 传感器 PAW3395", "控制方案 HID USB · 2.4G 接收器 / 有线双模" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g2wireless",
                Name = "HECATE G2无线7.1版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A009（2.4G） · C-Media Xear 音效方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "无线 连接 · 7.1 环绕声",
                Keywords = new string[] { "g2wireless", "HECATE G2无线7.1版", "G2无线7.1版" },
                VidPids = new string[] { "35BB:A009" },
                Features = new string[] { "主音量调节", "均衡器 EQ", "智能音量", "音频增强", "动态低音", "人声清晰", "7.1 环绕声", "7.1 环绕声增强", "麦克风音量", "魔音变声", "2.4G 连接", "蓝牙连接" },
                Specs = new string[] { "音频方案 C-Media Xear · 7.1 虚拟环绕 / 音效" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g4pro",
                Name = "HECATE G4 PRO",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:0000（有线/USB） · C-Media USB 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 连接 · 7.1 环绕声",
                Keywords = new string[] { "g4pro", "HECATE G4 PRO", "G4 PRO" },
                VidPids = new string[] { "35BB:0000" },
                Features = new string[] { "主音量调节", "通话音量", "均衡器 EQ", "通话降噪", "麦克风降噪", "智能音量", "音频增强", "动态低音", "人声清晰", "7.1 环绕声", "7.1 线控", "麦克风音量", "麦克风静音线控", "魔音变声", "麦克风灯效", "有线连接" },
                Specs = new string[] { "音频方案 C-Media USB · 控制中心可调 EQ / 麦克风降噪", "灯效 4 种：Constant / Breathe / Repeat Color / Rainbow" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g5max",
                Name = "HECATE G5 MAX无线版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A211（有线/USB） / 35BB:A00B（2.4G） · THX 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 / 无线 连接 · THX 空间音频",
                Keywords = new string[] { "g5max", "HECATE G5 MAX无线版", "G5 MAX无线版" },
                VidPids = new string[] { "35BB:A211", "35BB:A00B" },
                Features = new string[] { "电量显示", "主音量调节", "均衡器 EQ", "麦克风音量", "THX 空间音频", "THX 上混", "THX 音量均衡", "THX 低音增强", "THX 人声清晰", "麦克风 EQ", "设备信息", "2.4G 连接", "有线连接", "蓝牙连接" },
                Specs = new string[] { "音频方案 THX · hecate_g5max · 空间音频 / 上混 / 音量均衡", "灯效 3 种：Constant / Breathe / Repeat Color", "支持接收器配对 · 支持固件升级 · 接收器固件升级" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g2c",
                Name = "HECATE G2高清版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A215（有线/USB） · THX 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 连接 · THX 空间音频",
                Keywords = new string[] { "g2c", "HECATE G2高清版", "G2高清版" },
                VidPids = new string[] { "35BB:A215" },
                Features = new string[] { "主音量调节", "均衡器 EQ", "麦克风音量", "THX 空间音频", "THX 上混", "THX 音量均衡", "THX 低音增强", "THX 人声清晰", "麦克风 EQ", "有线连接" },
                Specs = new string[] { "音频方案 THX · hecate_g2c · 空间音频 / 上混 / 音量均衡" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g2wirelessthx",
                Name = "HECATE G2 无线 THX",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:0000（有线/USB） / 35BB:0000（2.4G） · THX 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 / 无线 连接 · THX 空间音频",
                Keywords = new string[] { "g2wirelessthx", "HECATE G2 无线 THX", "G2 无线 THX" },
                VidPids = new string[] { "35BB:0000" },
                Features = new string[] { "电量显示", "主音量调节", "均衡器 EQ", "麦克风音量", "THX 空间音频", "THX 上混", "THX 音量均衡", "THX 低音增强", "THX 人声清晰", "麦克风 EQ", "设备信息", "2.4G 连接", "有线连接" },
                Specs = new string[] { "音频方案 THX · hecate_g2wireless · 空间音频 / 上混 / 音量均衡", "灯效 3 种：Constant / Breathe / Repeat Color" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "air3",
                Name = "HECATE AIR3",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A213（2.4G）",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "无线 连接",
                Keywords = new string[] { "air3", "HECATE AIR3", "AIR3" },
                VidPids = new string[] { "35BB:A213" },
                Features = new string[] { "电量显示", "主音量调节", "均衡器 EQ", "麦克风音量", "设备信息", "2.4G 连接" },
                Specs = new string[] { "控制方式 官方客户端 HECATE 1.2.2 按型号配置" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g5mpro",
                Name = "HECATE G5M PRO",
                Brand = "HECATE",
                Category = "mouse",
                CategoryLabel = "鼠标",
                HardwareId = "VID:PID 35BB:D012（有线/USB） / 35BB:D013（2.4G） · HID USB 控制方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "26000 DPI · PAW3395 · 有线 / 无线 连接",
                Keywords = new string[] { "g5mpro", "HECATE G5M PRO", "G5M PRO" },
                VidPids = new string[] { "35BB:D012", "35BB:D013" },
                Features = new string[] { "电量显示", "2.4G 连接", "有线连接" },
                Specs = new string[] { "DPI 26000 · 传感器 PAW3395", "控制方案 HID USB · 2.4G 接收器 / 有线双模", "支持接收器配对" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g3wirelessthx",
                Name = "HECATE G3无线版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A21F（有线/USB） / 35BB:A220（2.4G） · THX 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 / 无线 连接 · THX 空间音频",
                Keywords = new string[] { "g3wirelessthx", "HECATE G3无线版", "G3无线版" },
                VidPids = new string[] { "35BB:A21F", "35BB:A220" },
                Features = new string[] { "电量显示", "主音量调节", "均衡器 EQ", "麦克风音量", "THX 空间音频", "THX 上混", "THX 音量均衡", "THX 低音增强", "THX 人声清晰", "麦克风 EQ", "设备信息", "2.4G 连接", "有线连接", "蓝牙连接" },
                Specs = new string[] { "音频方案 THX · hecate_g3wireless · 空间音频 / 上混 / 音量均衡", "支持接收器配对 · 支持固件升级 · 接收器固件升级" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g5c",
                Name = "HECATE G5 MAX声卡版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A21B（有线/USB） · THX 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 连接 · THX 空间音频",
                Keywords = new string[] { "g5c", "HECATE G5 MAX声卡版", "G5 MAX声卡版" },
                VidPids = new string[] { "35BB:A21B" },
                Features = new string[] { "主音量调节", "通话音量", "均衡器 EQ", "7.1 线控", "麦克风音量", "THX 空间音频", "THX 上混", "THX 音量均衡", "THX 低音增强", "THX 人声清晰", "有线连接" },
                Specs = new string[] { "音频方案 THX · hecate_g5c · 空间音频 / 上混 / 音量均衡", "灯效 3 种：Constant / Breathe / Repeat Color" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g2mpro",
                Name = "HECATE G2M PRO",
                Brand = "HECATE",
                Category = "mouse",
                CategoryLabel = "鼠标",
                HardwareId = "VID:PID 35BB:D010（有线/USB） / 35BB:D011（2.4G） · HID USB 控制方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "24000 DPI · PAW3311 · 有线 / 无线 连接",
                Keywords = new string[] { "g2mpro", "HECATE G2M PRO", "G2M PRO" },
                VidPids = new string[] { "35BB:D010", "35BB:D011" },
                Features = new string[] { "电量显示", "2.4G 连接", "有线连接" },
                Specs = new string[] { "DPI 24000 · 传感器 PAW3311", "控制方案 HID USB · 2.4G 接收器 / 有线双模", "支持接收器配对" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g5wired",
                Name = "HECATE G5有线版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 2D99:0028（有线/USB） · C-Media USB 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 连接 · 7.1 环绕声",
                Keywords = new string[] { "g5wired", "HECATE G5有线版", "G5有线版" },
                VidPids = new string[] { "2D99:0028" },
                Features = new string[] { "主音量调节", "均衡器 EQ", "智能音量", "音频增强", "动态低音", "人声清晰", "7.1 环绕声", "7.1 环绕声增强", "麦克风音量", "魔音变声", "有线连接" },
                Specs = new string[] { "音频方案 C-Media USB · 控制中心可调 EQ / 麦克风降噪" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g5wireless",
                Name = "HECATE G5无线版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A008（2.4G） · C-Media Xear 音效方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "无线 连接 · 7.1 环绕声",
                Keywords = new string[] { "g5wireless", "HECATE G5无线版", "G5无线版" },
                VidPids = new string[] { "35BB:A008" },
                Features = new string[] { "主音量调节", "均衡器 EQ", "智能音量", "音频增强", "动态低音", "人声清晰", "7.1 环绕声", "7.1 环绕声增强", "麦克风音量", "魔音变声", "2.4G 连接" },
                Specs = new string[] { "音频方案 C-Media Xear · 7.1 虚拟环绕 / 音效" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g3max",
                Name = "HECATE G3 MAX无线版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A225（有线/USB） / 35BB:A226（2.4G） · THX 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 / 无线 连接 · THX 空间音频",
                Keywords = new string[] { "g3max", "HECATE G3 MAX无线版", "G3 MAX无线版" },
                VidPids = new string[] { "35BB:A225", "35BB:A226" },
                Features = new string[] { "电量显示", "主音量调节", "均衡器 EQ", "麦克风音量", "THX 空间音频", "THX 上混", "THX 音量均衡", "THX 低音增强", "THX 人声清晰", "麦克风 EQ", "设备信息", "2.4G 连接", "有线连接", "蓝牙连接" },
                Specs = new string[] { "音频方案 THX · hecate_g3max · 空间音频 / 上混 / 音量均衡", "灯效 3 种：Constant / Breathe / Repeat Color", "支持接收器配对 · 支持固件升级 · 接收器固件升级" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "gx03",
                Name = "HECATE GX03 ULTRA",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A217（2.4G）",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "无线 连接",
                Keywords = new string[] { "gx03", "HECATE GX03 ULTRA", "GX03 ULTRA" },
                VidPids = new string[] { "35BB:A217" },
                Features = new string[] { "hid tws", "充电盒电量", "电量显示", "主音量调节", "均衡器 EQ", "麦克风音量", "设备信息", "双模在线", "2.4G 连接", "蓝牙连接" },
                Specs = new string[] { "控制方式 官方客户端 HECATE 1.2.2 按型号配置", "支持固件升级" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g5multra",
                Name = "HECATE G5M ULTRA",
                Brand = "HECATE",
                Category = "mouse",
                CategoryLabel = "鼠标",
                HardwareId = "VID:PID 35BB:D016（有线/USB） / 35BB:D017（2.4G） · HID USB 控制方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "42000 DPI · PAW3950 · 有线 / 无线 连接",
                Keywords = new string[] { "g5multra", "HECATE G5M ULTRA", "G5M ULTRA" },
                VidPids = new string[] { "35BB:D016", "35BB:D017" },
                Features = new string[] { "电量显示", "20K FPS 回报", "2.4G 连接", "有线连接" },
                Specs = new string[] { "DPI 42000 · 传感器 PAW3950", "控制方案 HID USB · 2.4G 接收器 / 有线双模", "支持接收器配对" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g3maxdock",
                Name = "HECATE G3 MAX底座版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A22A（有线/USB） / 35BB:A22B（2.4G） · THX 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 / 无线 连接 · THX 空间音频",
                Keywords = new string[] { "g3maxdock", "HECATE G3 MAX底座版", "G3 MAX底座版" },
                VidPids = new string[] { "35BB:A22A", "35BB:A22B" },
                Features = new string[] { "电量显示", "主音量调节", "均衡器 EQ", "麦克风音量", "THX 空间音频", "THX 上混", "THX 音量均衡", "THX 低音增强", "THX 人声清晰", "麦克风 EQ", "设备信息", "2.4G 连接", "有线连接", "蓝牙连接" },
                Specs = new string[] { "音频方案 THX · hecate_g3maxstand · 空间音频 / 上混 / 音量均衡", "灯效 3 种：Constant / Breathe / Repeat Color", "支持接收器配对 · 支持固件升级 · 接收器固件升级" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "v5max",
                Name = "HECATE V5 MAX声卡版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A22E（有线/USB）",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 连接",
                Keywords = new string[] { "v5max", "HECATE V5 MAX声卡版", "V5 MAX声卡版" },
                VidPids = new string[] { "35BB:A22E" },
                Features = new string[] { "主音量调节", "通话音量", "均衡器 EQ", "设备信息", "有线连接" },
                Specs = new string[] { "控制方式 官方客户端 HECATE 1.2.2 按型号配置", "灯效 3 种：Constant / Breathe / Repeat Color" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "gm500",
                Name = "HECATE 猎刃S",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A236（有线/USB） · THX 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 连接 · THX 空间音频",
                Keywords = new string[] { "gm500", "HECATE 猎刃S", "猎刃S" },
                VidPids = new string[] { "35BB:A236" },
                Features = new string[] { "主音量调节", "均衡器 EQ", "麦克风音量", "THX 空间音频", "THX 上混", "THX 音量均衡", "THX 低音增强", "THX 人声清晰", "麦克风 EQ", "有线连接" },
                Specs = new string[] { "音频方案 THX · hecate_gm500 · 空间音频 / 上混 / 音量均衡" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g4maxdock",
                Name = "HECATE G4 MAX底座版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A22C（有线/USB） / 35BB:A22D（2.4G） · THX 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 / 无线 连接 · THX 空间音频",
                Keywords = new string[] { "g4maxdock", "HECATE G4 MAX底座版", "G4 MAX底座版" },
                VidPids = new string[] { "35BB:A22C", "35BB:A22D" },
                Features = new string[] { "电量显示", "调音模式", "灯效电量提示", "场景模式同步", "主音量调节", "均衡器 EQ", "麦克风音量", "THX 空间音频", "THX 上混", "THX 音量均衡", "THX 低音增强", "THX 人声清晰", "麦克风 EQ", "设备信息", "2.4G 连接", "有线连接", "蓝牙连接" },
                Specs = new string[] { "音频方案 THX · hecate_g4max · 空间音频 / 上混 / 音量均衡", "灯效 4 种：Constant / Breathe / Repeat Color / Racing horse", "支持接收器配对 · 支持固件升级 · 接收器固件升级" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "gx05",
                Name = "HECATE GX05 大师版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A221（2.4G）",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "无线 连接",
                Keywords = new string[] { "gx05", "HECATE GX05 大师版", "GX05 大师版" },
                VidPids = new string[] { "35BB:A221" },
                Features = new string[] { "hid tws", "电量显示", "调音模式", "主音量调节", "均衡器 EQ", "麦克风音量", "设备信息", "双模在线", "2.4G 连接", "蓝牙连接" },
                Specs = new string[] { "控制方式 官方客户端 HECATE 1.2.2 按型号配置", "支持固件升级" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "v3maxdock",
                Name = "HECATE V3 MAX底座版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A234（有线/USB） / 35BB:A235（2.4G）",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 / 无线 连接",
                Keywords = new string[] { "v3maxdock", "HECATE V3 MAX底座版", "V3 MAX底座版" },
                VidPids = new string[] { "35BB:A234", "35BB:A235" },
                Features = new string[] { "底座灯效", "电量显示", "主音量调节", "均衡器 EQ", "麦克风音量", "设备信息", "2.4G 连接", "有线连接" },
                Specs = new string[] { "控制方式 官方客户端 HECATE 1.2.2 按型号配置", "灯效 3 种：Constant / Breathe / Repeat Color", "支持接收器配对 · 支持固件升级 · 接收器固件升级" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g5maxdock",
                Name = "HECATE G5 MAX底座版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A229（有线/USB） / 35BB:A228（2.4G） · THX 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 / 无线 连接 · THX 空间音频",
                Keywords = new string[] { "g5maxdock", "HECATE G5 MAX底座版", "G5 MAX底座版" },
                VidPids = new string[] { "35BB:A229", "35BB:A228" },
                Features = new string[] { "底座灯效", "电量显示", "调音模式", "底座全灯效", "场景模式同步", "主音量调节", "均衡器 EQ", "本地 EQ", "麦克风降噪", "麦克风音量", "THX 空间音频", "THX 上混", "THX 音量均衡", "THX 低音增强", "THX 人声清晰", "麦克风 EQ", "设备信息", "2.4G 连接", "有线连接", "蓝牙连接" },
                Specs = new string[] { "音频方案 THX · hecate_g5maxbase · 空间音频 / 上混 / 音量均衡", "灯效 3 种：Constant / Breathe / Repeat Color", "支持接收器配对 · 支持固件升级" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "v3max",
                Name = "HECATE V3 MAX声卡版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A231（有线/USB）",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 连接",
                Keywords = new string[] { "v3max", "HECATE V3 MAX声卡版", "V3 MAX声卡版" },
                VidPids = new string[] { "35BB:A231" },
                Features = new string[] { "主音量调节", "通话音量", "均衡器 EQ", "设备信息", "有线连接" },
                Specs = new string[] { "控制方式 官方客户端 HECATE 1.2.2 按型号配置", "灯效 3 种：Constant / Breathe / Repeat Color" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g3maxwired",
                Name = "HECATE G3 MAX声卡版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A227（有线/USB） · THX 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 连接 · THX 空间音频",
                Keywords = new string[] { "g3maxwired", "HECATE G3 MAX声卡版", "G3 MAX声卡版" },
                VidPids = new string[] { "35BB:A227" },
                Features = new string[] { "主音量调节", "均衡器 EQ", "7.1 线控", "麦克风音量", "THX 空间音频", "THX 上混", "THX 音量均衡", "THX 低音增强", "THX 人声清晰", "有线连接" },
                Specs = new string[] { "音频方案 THX · hecate_g3maxwired · 空间音频 / 上混 / 音量均衡", "灯效 3 种：Constant / Breathe / Repeat Color" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g2000bar",
                Name = "HECATE G2000 BAR",
                Brand = "HECATE",
                Category = "speaker",
                CategoryLabel = "音响",
                HardwareId = "VID:PID 35BB:B0C9（有线/USB） · THX 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 连接 · THX 空间音频",
                Keywords = new string[] { "g2000bar", "HECATE G2000 BAR", "G2000 BAR" },
                VidPids = new string[] { "35BB:B0C9" },
                Features = new string[] { "通知音量同步", "场景模式同步", "主音量调节", "均衡器 EQ", "麦克风音量", "THX 空间音频", "THX 上混", "THX 音量均衡", "THX 低音增强", "THX 人声清晰", "麦克风 EQ", "设备信息", "有线连接", "蓝牙连接" },
                Specs = new string[] { "音频方案 THX · hecate_g2000 · 空间音频 / 上混 / 音量均衡", "灯效 12 种：Racing horse / Flowing Light / Rolling Clouds / Lava …", "支持固件升级" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "v5maxdock",
                Name = "HECATE V5 MAX底座版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A232（有线/USB） / 35BB:A233（2.4G）",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 / 无线 连接",
                Keywords = new string[] { "v5maxdock", "HECATE V5 MAX底座版", "V5 MAX底座版" },
                VidPids = new string[] { "35BB:A232", "35BB:A233" },
                Features = new string[] { "底座灯效", "电量显示", "底座全灯效", "通知音量同步", "场景模式同步", "主音量调节", "通话音量", "均衡器 EQ", "麦克风降噪", "设备信息", "2.4G 连接", "有线连接" },
                Specs = new string[] { "控制方式 官方客户端 HECATE 1.2.2 按型号配置", "灯效 3 种：Constant / Breathe / Repeat Color", "支持接收器配对 · 支持固件升级" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g5maxv2",
                Name = "HECATE G5 MAX无线版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A23E（有线/USB） / 35BB:A23F（2.4G） · THX 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 / 无线 连接 · THX 空间音频",
                Keywords = new string[] { "g5maxv2", "HECATE G5 MAX无线版", "G5 MAX无线版" },
                VidPids = new string[] { "35BB:A23E", "35BB:A23F" },
                Features = new string[] { "电量显示", "主音量调节", "均衡器 EQ", "麦克风降噪", "麦克风音量", "THX 空间音频", "THX 上混", "THX 音量均衡", "THX 低音增强", "THX 人声清晰", "麦克风 EQ", "设备信息", "2.4G 连接", "有线连接", "蓝牙连接" },
                Specs = new string[] { "音频方案 THX · hecate_g5max_v2 · 空间音频 / 上混 / 音量均衡", "灯效 3 种：Constant / Breathe / Repeat Color", "支持接收器配对 · 支持固件升级" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g2maxwireless",
                Name = "HECATE G2 MAX无线版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A238（有线/USB） / 35BB:A239（2.4G） · THX 音频方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 / 无线 连接 · THX 空间音频",
                Keywords = new string[] { "g2maxwireless", "HECATE G2 MAX无线版", "G2 MAX无线版" },
                VidPids = new string[] { "35BB:A238", "35BB:A239" },
                Features = new string[] { "电量显示", "调音模式", "场景模式同步", "主音量调节", "均衡器 EQ", "本地 EQ", "麦克风降噪", "麦克风音量", "THX 空间音频", "THX 上混", "THX 音量均衡", "THX 低音增强", "THX 人声清晰", "麦克风 EQ", "设备信息", "FPS 游戏模式", "2.4G 连接", "有线连接", "蓝牙连接" },
                Specs = new string[] { "音频方案 THX · hecate_g2maxwireless · 空间音频 / 上混 / 音量均衡", "支持接收器配对 · 支持固件升级 · 接收器固件升级" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g3multra",
                Name = "HECATE G3M ULTRA",
                Brand = "HECATE",
                Category = "mouse",
                CategoryLabel = "鼠标",
                HardwareId = "VID:PID 35BB:D018（有线/USB） / 35BB:D019（2.4G） · HID USB 控制方案",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "42000 DPI · PAW3950 · 有线 / 无线 连接",
                Keywords = new string[] { "g3multra", "HECATE G3M ULTRA", "G3M ULTRA" },
                VidPids = new string[] { "35BB:D018", "35BB:D019" },
                Features = new string[] { "电量显示", "2.4G 连接", "有线连接" },
                Specs = new string[] { "DPI 42000 · 传感器 PAW3950", "控制方案 HID USB · 2.4G 接收器 / 有线双模" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "gx07ultra",
                Name = "HECATE GX07 ULTRA",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A22F（2.4G）",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "无线 连接",
                Keywords = new string[] { "gx07ultra", "HECATE GX07 ULTRA", "GX07 ULTRA" },
                VidPids = new string[] { "35BB:A22F" },
                Features = new string[] { "hid tws", "充电盒电量", "电量显示", "调音模式", "场景模式同步", "主音量调节", "均衡器 EQ", "麦克风音量", "设备信息", "降噪/通透档位", "双模在线", "EQ 增益锁定", "FPS 游戏模式", "2.4G 连接", "蓝牙连接" },
                Specs = new string[] { "控制方式 官方客户端 HECATE 1.2.2 按型号配置", "支持固件升级" }
            });
            list.Add(new BrandDeviceModel
            {
                Id = "g2maxwireless_standard",
                Name = "HECATE G2 MAX标准版",
                Brand = "HECATE",
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = "VID:PID 35BB:A249（有线/USB） / 35BB:A24A（2.4G）",
                SourceLabel = "HECATE 1.2.2 官方 Windows 客户端型号配置",
                Summary = "有线 / 无线 连接",
                Keywords = new string[] { "g2maxwireless_standard", "HECATE G2 MAX标准版", "G2 MAX标准版" },
                VidPids = new string[] { "35BB:A249", "35BB:A24A" },
                Features = new string[] { "电量显示", "调音模式", "场景模式同步", "主音量调节", "均衡器 EQ", "本地 EQ", "麦克风降噪", "麦克风音量", "麦克风 EQ", "设备信息", "FPS 游戏模式", "2.4G 连接", "有线连接", "蓝牙连接" },
                Specs = new string[] { "控制方式 官方客户端 HECATE 1.2.2 按型号配置", "支持接收器配对 · 支持固件升级 · 接收器固件升级" }
            });
            return list;
        }
    }
}
