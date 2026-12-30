using System.Collections.Generic;

namespace PeripheralBattery
{
    /// <summary>
    /// 小米 / REDMI 耳机型号目录（27 款，资料整理自小米商城 / 小米官方产品页公开规格）。
    /// 小米耳机 Android App（com.mi.earphone 1.39.0）为在线配置型客户端，APK 内不含离线型号表或 Windows 驱动。
    /// </summary>
    internal static class XiaomiModels
    {
        private static BrandDeviceModel M(string id, string name, string brand, string hardware, string summary, string[] keywords, string[] features, string[] specs)
        {
            return new BrandDeviceModel
            {
                Id = id,
                Name = name,
                Brand = brand,
                Category = "headset",
                CategoryLabel = "耳机",
                HardwareId = hardware,
                SourceLabel = "小米商城 / 官方产品页公开规格",
                Summary = summary,
                Keywords = keywords,
                Features = features,
                Specs = specs
            };
        }

        public static List<BrandDeviceModel> Create()
        {
            List<BrandDeviceModel> l = new List<BrandDeviceModel>();

            l.Add(M("xiaomi-buds-5-pro", "Xiaomi Buds 5 Pro", "Xiaomi",
                "TWS 入耳式 · 双功放三单元",
                "55dB 超宽频深度降噪 · 哈曼联合调音 · aptX Lossless",
                new string[] { "Xiaomi Buds 5 Pro", "Buds 5 Pro", "小米 Buds 5 Pro" },
                new string[] { "55dB 主动降噪", "5kHz 宽频降噪", "哈曼联合调音", "双功放三单元", "aptX Lossless" },
                new string[] { "音频：aptX Lossless 无损传输 · 双功放三单元声学系统", "调音：哈曼联合调音 · 55dB / 5kHz 超宽频降噪" }));

            l.Add(M("xiaomi-buds-6", "Xiaomi Buds 6", "Xiaomi",
                "TWS 半入耳 · 三磁单元",
                "半入耳舒适降噪 · aptX Lossless 2.1Mbps · 独立录音 2.0",
                new string[] { "Xiaomi Buds 6", "Buds 6", "小米 Buds 6" },
                new string[] { "半入耳舒适降噪", "aptX Lossless 2.1Mbps", "11mm 镀金振膜三磁单元", "耳机独立录音 2.0" },
                new string[] { "音频：2.1Mbps 无损传输 · 11mm 镀金振膜三磁单元", "形态：半入耳式，支持耳机独立录音 2.0" }));

            l.Add(M("redmi-buds-8-pro", "REDMI Buds 8 Pro", "REDMI",
                "TWS 入耳式 · 同轴三单元",
                "55dB 深度降噪 · 同轴三单元 · LHDC / MIHC",
                new string[] { "REDMI Buds 8 Pro", "Redmi Buds 8 Pro", "Buds 8 Pro" },
                new string[] { "55dB 主动降噪", "5kHz 宽频降噪", "同轴三单元", "LHDC / MIHC", "智能查找", "澎湃智联" },
                new string[] { "蓝牙音频：SBC / AAC / LHDC / MIHC / LC3", "降噪：55dB 深度降噪 · 5kHz 宽频覆盖" }));

            l.Add(M("redmi-buds-8", "REDMI Buds 8", "REDMI",
                "TWS 入耳式 · 11mm 动圈",
                "50dB 主动降噪 · 11mm 动圈 · LHDC",
                new string[] { "REDMI Buds 8", "Redmi Buds 8", "Buds 8" },
                new string[] { "50dB 主动降噪", "4kHz 宽频降噪", "11mm 动圈", "LHDC", "澎湃智联" },
                new string[] { "蓝牙音频：SBC / AAC / LHDC", "降噪：50dB / 4kHz 宽频主动降噪" }));

            l.Add(M("redmi-buds-8s", "REDMI Buds 8S", "REDMI",
                "TWS 半入耳 · 舒适降噪",
                "半入耳舒适降噪 · 11mm 动圈 · 澎湃智联",
                new string[] { "REDMI Buds 8S", "Redmi Buds 8S", "Buds 8S" },
                new string[] { "半入耳舒适降噪", "11mm 动圈", "澎湃智联" },
                new string[] { "形态：半入耳式 · 11mm 动圈单元", "生态：支持小米澎湃智联" }));

            l.Add(M("redmi-buds-8-youth", "REDMI Buds 8 青春版", "REDMI",
                "TWS 入耳式 · 12.4mm 镀钛动圈",
                "42dB 主动降噪 · 12.4mm 镀钛动圈",
                new string[] { "REDMI Buds 8 青春版", "Redmi Buds 8 Youth", "Buds 8 青春版" },
                new string[] { "42dB 主动降噪", "12.4mm 镀钛动圈", "澎湃智联" },
                new string[] { "降噪：42dB 主动降噪", "单元：12.4mm 镀钛动圈" }));

            l.Add(M("redmi-buds-8-lite", "REDMI Buds 8 活力版", "REDMI",
                "TWS 半入耳 · 14.2mm 动圈",
                "14.2mm 镀钛动圈 · 不支持主动降噪",
                new string[] { "REDMI Buds 8 活力版", "Redmi Buds 8 Lite", "Buds 8 活力版" },
                new string[] { "14.2mm 镀钛动圈", "SBC / AAC", "澎湃智联", "不支持主动降噪" },
                new string[] { "单元：14.2mm 镀钛动圈", "蓝牙音频：SBC / AAC；本型号不支持主动降噪" }));

            l.Add(M("redmi-buds-7s", "REDMI Buds 7S", "REDMI",
                "TWS 半入耳 · 双单元",
                "半入耳主动降噪 · 12.4mm + 5.5mm 双单元 · 32 小时续航",
                new string[] { "REDMI Buds 7S", "Redmi Buds 7S", "Buds 7S" },
                new string[] { "半入耳主动降噪", "12.4mm + 5.5mm 双单元", "32 小时续航" },
                new string[] { "单元：12.4mm 动圈 + 5.5mm 压电陶瓷双单元", "续航：搭配充电盒最长 32 小时" }));

            l.Add(M("redmi-buds-6-pro", "REDMI Buds 6 Pro", "REDMI",
                "TWS 入耳式 · 同轴三单元",
                "55dB 主动降噪 · 同轴三单元 · LDAC · 空间音频",
                new string[] { "REDMI Buds 6 Pro", "Redmi Buds 6 Pro", "Buds 6 Pro" },
                new string[] { "55dB 主动降噪", "4kHz 宽频降噪", "同轴三单元", "LDAC", "空间音频 / 头部追踪" },
                new string[] { "音频：LDAC 高解析传输 · 同轴三单元声学结构", "降噪：55dB 深度降噪 · 支持空间音频与头部追踪" }));

            l.Add(M("redmi-buds-6", "REDMI Buds 6", "REDMI",
                "TWS 入耳式 · 双单元",
                "49dB 主动降噪 · 12.4mm + 5.5mm 双单元 · 42 小时续航",
                new string[] { "REDMI Buds 6", "Redmi Buds 6", "Buds 6" },
                new string[] { "49dB 主动降噪", "12.4mm + 5.5mm 双单元", "42 小时续航", "360° 空间音效" },
                new string[] { "单元：12.4mm 动圈 + 5.5mm 压电陶瓷双单元", "降噪：49dB 主动降噪 · 续航最长 42 小时" }));

            l.Add(M("redmi-buds-6-youth", "REDMI Buds 6 青春版", "REDMI",
                "TWS 半入耳 · 12.4mm 镀钛动圈",
                "42dB 主动降噪 · 12.4mm 镀钛动圈",
                new string[] { "REDMI Buds 6 青春版", "Redmi Buds 6 Youth", "Buds 6 青春版" },
                new string[] { "42dB 主动降噪", "12.4mm 镀钛动圈" },
                new string[] { "降噪：42dB 主动降噪", "单元：12.4mm 镀钛动圈" }));

            l.Add(M("redmi-buds-6-lite", "REDMI Buds 6 活力版", "REDMI",
                "TWS 半入耳 · 14.2mm 动圈",
                "14.2mm 动圈 · 五种调音模式 · 不支持主动降噪",
                new string[] { "REDMI Buds 6 活力版", "Redmi Buds 6 Lite", "Buds 6 活力版" },
                new string[] { "14.2mm 动圈", "五种调音模式", "不支持主动降噪" },
                new string[] { "单元：14.2mm 动圈 · 支持五种调音模式", "本型号不支持主动降噪" }));

            l.Add(M("redmi-buds-5-pro", "REDMI Buds 5 Pro", "REDMI",
                "TWS 入耳式 · 圈瓷同轴双单元",
                "52dB 主动降噪 · LHDC 5.0 · 空间音频",
                new string[] { "REDMI Buds 5 Pro", "Redmi Buds 5 Pro", "Buds 5 Pro" },
                new string[] { "52dB 主动降噪", "4kHz 宽频降噪", "3 档降噪深度", "LHDC 5.0", "空间音频" },
                new string[] { "音频：LHDC 5.0 · 圈瓷同轴双单元", "降噪：52dB / 4kHz 宽频降噪 · 3 档深度可调" }));

            l.Add(M("redmi-buds-5", "REDMI Buds 5", "REDMI",
                "TWS 入耳式 · 12.4mm 镀钛动圈",
                "46dB 主动降噪 · 12.4mm 镀钛动圈",
                new string[] { "REDMI Buds 5", "Redmi Buds 5", "Buds 5" },
                new string[] { "46dB 主动降噪", "12.4mm 镀钛动圈", "双麦克风通话降噪" },
                new string[] { "降噪：46dB 主动降噪 · 双麦克风通话降噪", "单元：12.4mm 镀钛动圈" }));

            l.Add(M("xiaomi-buds-4-pro", "Xiaomi Buds 4 Pro", "Xiaomi",
                "TWS 入耳式 · 48dB 降噪",
                "48dB 主动降噪 · LDAC · 空间音频 · 双设备连接",
                new string[] { "Xiaomi Buds 4 Pro", "Mi Buds 4 Pro", "小米 Buds 4 Pro", "Buds 4 Pro" },
                new string[] { "48dB 主动降噪", "LDAC 高解析音频", "空间音频", "双设备连接", "无线充电" },
                new string[] { "音频：LDAC 高解析无线音频 · 空间音频", "连接：双设备连接 · 支持无线充电" }));

            l.Add(M("redmi-buds-4-pro", "REDMI Buds 4 Pro", "REDMI",
                "TWS 入耳式 · 43dB 降噪",
                "43dB 主动降噪 · LDAC · 双设备连接 · 59ms 游戏低延迟",
                new string[] { "REDMI Buds 4 Pro", "Redmi Buds 4 Pro", "Buds 4 Pro" },
                new string[] { "43dB 主动降噪", "LDAC 高解析音频", "双设备连接", "59ms 低延迟游戏模式" },
                new string[] { "音频：LDAC 高解析无线音频", "连接：双设备连接 · 游戏模式最低 59ms 延迟" }));

            l.Add(M("redmi-buds-4", "REDMI Buds 4", "REDMI",
                "TWS 入耳式 · 35dB 降噪",
                "35dB 主动降噪 · 双通透模式 · 30 小时续航",
                new string[] { "REDMI Buds 4", "Redmi Buds 4", "Buds 4" },
                new string[] { "35dB 主动降噪", "双通透模式", "10mm 动圈", "30 小时续航" },
                new string[] { "降噪：35dB 主动降噪 · 双通透模式", "单元：10mm 动圈 · 搭配充电盒续航约 30 小时" }));

            l.Add(M("redmi-over-ear-anc", "REDMI 头戴降噪耳机", "REDMI",
                "头戴式 · 40mm 镀钛动圈",
                "42dB 主动降噪 · 40mm 镀钛动圈 · 澎湃智联",
                new string[] { "REDMI 头戴降噪耳机", "Redmi 头戴降噪耳机", "REDMI Headphones", "红米头戴降噪耳机" },
                new string[] { "42dB 主动降噪", "40mm 镀钛动圈", "澎湃智联" },
                new string[] { "形态：头戴式包耳 · 40mm 镀钛动圈单元", "降噪：42dB 主动降噪 · 支持小米澎湃智联" }));

            l.Add(M("redmi-buds-se", "REDMI Buds SE", "REDMI",
                "TWS 半入耳 · 10mm 动圈",
                "10mm 动圈 · 36 小时续航 · 不支持主动降噪",
                new string[] { "REDMI Buds SE", "Redmi Buds SE", "Buds SE" },
                new string[] { "10mm 动圈", "36 小时续航", "不支持主动降噪" },
                new string[] { "单元：10mm 动圈 · 搭配充电盒最长 36 小时", "本型号不支持主动降噪" }));

            l.Add(M("xiaomi-open-ear-pro", "Xiaomi 开放式耳机 Pro", "Xiaomi",
                "开放式不入耳 · 五单元声学系统",
                "开放式不入耳 · 五单元声学系统 · LHDC",
                new string[] { "Xiaomi 开放式耳机 Pro", "小米开放式耳机 Pro", "开放式耳机 Pro" },
                new string[] { "开放式不入耳", "五单元声学系统", "LHDC 高解析音频", "不支持主动降噪" },
                new string[] { "形态：开放式不入耳 · 五单元声学系统", "音频：支持 LHDC 高解析传输；不入耳结构无主动降噪" }));

            l.Add(M("xiaomi-clip-earphone", "Xiaomi 耳夹式耳机", "Xiaomi",
                "耳夹式 · 11mm 动圈",
                "耳夹式不入耳 · 11mm 动圈 · LHDC 5.0 · 超级小爱",
                new string[] { "Xiaomi 耳夹式耳机", "小米耳夹式耳机", "耳夹式耳机" },
                new string[] { "耳夹式不入耳", "11mm 动圈", "LHDC 5.0", "超级小爱", "不支持主动降噪" },
                new string[] { "形态：耳夹式不入耳 · 11mm 动圈单元", "音频：LHDC 5.0 · 支持超级小爱语音助手" }));

            l.Add(M("xiaomi-bone-conduction-2", "Xiaomi 骨传导耳机 2", "Xiaomi",
                "骨传导 · 游泳模式",
                "骨传导不入耳 · 独立音乐播放 · 游泳模式",
                new string[] { "Xiaomi 骨传导耳机 2", "小米骨传导耳机2", "骨传导耳机 2" },
                new string[] { "骨传导不入耳", "独立音乐播放", "游泳模式", "颂拓游泳算法", "不支持主动降噪" },
                new string[] { "形态：骨传导不入耳 · 支持游泳佩戴", "功能：内置独立音乐播放 · 颂拓游泳算法" }));

            l.Add(M("redmi-clip-neo", "REDMI Clip Neo", "REDMI",
                "耳夹式 · 0.6mm 记忆钛丝",
                "耳夹式不入耳 · 跑道型 C 桥 · 0.6mm 记忆钛丝",
                new string[] { "REDMI Clip Neo", "Redmi Clip Neo", "Clip Neo" },
                new string[] { "耳夹式不入耳", "跑道型 C 桥", "0.6mm 记忆钛丝" },
                new string[] { "形态：耳夹式不入耳 · 跑道型 C 桥设计", "结构：0.6mm 记忆钛丝 · 不入耳结构无主动降噪" }));

            l.Add(M("xiaomi-dual-magnet-wired", "Xiaomi 双磁超动态单元耳机", "Xiaomi",
                "有线入耳式 · 双单元",
                "微平板单元 · 双单元声学结构 · Hi-Res Audio",
                new string[] { "Xiaomi 双磁超动态单元耳机", "小米双磁超动态单元耳机", "双磁超动态单元耳机" },
                new string[] { "微平板单元", "双单元声学结构", "Hi-Res Audio 认证", "3.5mm 有线连接" },
                new string[] { "结构：微平板 + 双磁超动态双单元声学结构", "连接：3.5mm 有线 · Hi-Res Audio 认证" }));

            l.Add(M("xiaomi-piston", "小米活塞耳机", "Xiaomi",
                "有线入耳式 · 10mm 动圈",
                "铝合金音腔 · 10mm 动圈 · 3.5mm 有线",
                new string[] { "小米活塞耳机", "Xiaomi 活塞耳机", "活塞耳机" },
                new string[] { "铝合金音腔", "10mm 动圈", "3.5mm 有线连接", "不支持主动降噪" },
                new string[] { "结构：铝合金音腔 · 10mm 动圈单元", "连接：3.5mm 有线 · 无主动降噪" }));

            l.Add(M("xiaomi-buds-3-pro", "Xiaomi Buds 3 Pro", "Xiaomi",
                "TWS 入耳式 · 旧款主动降噪",
                "旧款真无线降噪耳机 · 主动降噪 · 双设备连接",
                new string[] { "Xiaomi Buds 3 Pro", "Mi Buds 3 Pro", "小米 Buds 3 Pro" },
                new string[] { "主动降噪", "双设备连接", "无线充电" },
                new string[] { "说明：旧款型号，具体降噪深度与音频编码以官方页面为准", "形态：TWS 入耳式真无线" }));

            l.Add(M("redmi-buds-3-pro", "REDMI Buds 3 Pro", "REDMI",
                "TWS 入耳式 · 旧款主动降噪",
                "旧款真无线降噪耳机 · 主动降噪 · 双设备连接",
                new string[] { "REDMI Buds 3 Pro", "Redmi Buds 3 Pro", "Buds 3 Pro" },
                new string[] { "主动降噪", "双设备连接" },
                new string[] { "说明：旧款型号，具体降噪深度与音频编码以官方页面为准", "形态：TWS 入耳式真无线" }));

            return l;
        }
    }
}