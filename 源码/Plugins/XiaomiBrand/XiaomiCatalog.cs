using System;
using System.Collections.Generic;
using System.Drawing;

namespace PeripheralBattery
{
    /// <summary>
    /// xiaomi-brand 插件型号库：小米 / REDMI 耳机 27 款。
    /// 小米耳机 Android App（com.mi.earphone 1.39.0）为在线配置型客户端，不含离线型号表或 Windows 驱动；
    /// 本插件型号与规格整理自小米商城 / 小米官方产品页公开资料，仅做识别与资料展示。
    /// </summary>
    internal static class XiaomiCatalog
    {
        public static readonly BrandCatalogSpec Spec = BuildSpec();

        private static BrandCatalogSpec BuildSpec()
        {
            List<BrandDeviceModel> models = XiaomiModels.Create();
            int xiaomi = 0, redmi = 0;
            for (int i = 0; i < models.Count; i++)
            {
                if (models[i] == null) continue;
                if (models[i].Brand == "REDMI") redmi++; else xiaomi++;
            }

            BrandCatalogSpec spec = new BrandCatalogSpec();
            spec.PluginId = "xiaomi-brand";
            spec.WindowTitle = "小米 / REDMI 耳机资料";
            spec.HeaderSubtitle = "小米 / REDMI 耳机型号资料 · 官方商城公开规格（" + models.Count + " 款）";
            spec.PickerTitle = "小米 / REDMI 耳机型号库";
            spec.PickerSubtitle = "共 " + models.Count + " 款：Xiaomi " + xiaomi + " · REDMI " + redmi + " · 来源小米商城公开规格";
            spec.IconText = "米";
            spec.SearchHint = "搜索型号，例如 Buds 6 Pro、小米 Buds、Clip Neo";
            spec.SearchEmptyHint = "没有匹配的小米 / REDMI 耳机型号\n试试 Buds、Clip、开放式、骨传导";
            spec.NoMatchTip = "未在小米 / REDMI 耳机型号库中自动匹配，请从型号库手动选择";
            spec.PickerFooter = "点击型号应用到当前设备 · 滚轮/↑↓ 浏览 · Esc 返回";
            spec.BrandColor = Color.FromArgb(255, 255, 105, 0);
            spec.BrandColor2 = Color.FromArgb(255, 245, 158, 11);
            spec.FeatureNote = "小米耳机 App 1.39.0（com.mi.earphone）是在线配置型 Android 客户端，安装包内未提供离线型号表或 Windows 驱动；本插件型号与规格整理自小米商城 / 官方产品页公开资料，仅做识别与资料展示。实际功能、固件升级与控制请以小米耳机 App 与官方页面为准，本插件不发送控制命令。";
            spec.Models = models;
            spec.MatchDevice = MatchDevice;
            spec.ResolveVidPid = delegate(DeviceState d) { return BrandText.VidPidOf(d); };
            spec.ExtraInfo = ExtraInfo;
            return spec;
        }

        public static int TotalCount { get { return Spec != null && Spec.Models != null ? Spec.Models.Count : 0; } }

        private static bool IsXiaomiBrandText(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            string raw = s.ToLowerInvariant();
            if (raw.IndexOf("xiaomi", StringComparison.Ordinal) >= 0) return true;
            if (raw.IndexOf("redmi", StringComparison.Ordinal) >= 0) return true;
            if (raw.IndexOf("小米", StringComparison.Ordinal) >= 0) return true;
            if (raw.IndexOf("红米", StringComparison.Ordinal) >= 0) return true;
            if (raw.IndexOf("mi buds", StringComparison.Ordinal) >= 0) return true;
            if (raw.IndexOf("mi air", StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        public static bool IsXiaomiDevice(DeviceState d)
        {
            if (d == null || d.Kind != DeviceKind.Headset) return false;
            if (IsXiaomiBrandText(d.Name)) return true;
            // 例如只上报 "Redmi Buds 6 Pro" 已命中；这里再兜底已知型号短名
            string norm = BrandText.Normalize(d.Name);
            if (norm.Length < 4) return false;
            List<BrandDeviceModel> models = Spec != null ? Spec.Models : null;
            if (models == null) return false;
            for (int i = 0; i < models.Count; i++)
            {
                BrandDeviceModel m = models[i];
                if (m == null) continue;
                string full = BrandText.Normalize(m.Name);
                string tail = StripBrandPrefix(full);
                if (tail.Length >= 5 && norm.IndexOf(tail, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        private static string StripBrandPrefix(string norm)
        {
            if (norm == null) return "";
            if (norm.StartsWith("xiaomi", StringComparison.Ordinal)) return norm.Substring(6);
            if (norm.StartsWith("redmi", StringComparison.Ordinal)) return norm.Substring(5);
            if (norm.StartsWith("小米", StringComparison.Ordinal)) return norm.Substring(2);
            if (norm.StartsWith("红米", StringComparison.Ordinal)) return norm.Substring(2);
            return norm;
        }

        public static BrandDeviceModel Match(DeviceState d)
        {
            if (d == null) return null;
            return FindByName(d.Name);
        }

        private static BrandDeviceModel MatchDevice(DeviceState d)
        {
            return Match(d);
        }

        public static BrandDeviceModel FindByName(string deviceName)
        {
            if (string.IsNullOrEmpty(deviceName)) return null;
            string norm = BrandText.Normalize(deviceName);
            if (norm.Length < 3) return null;
            List<BrandDeviceModel> models = Spec != null ? Spec.Models : null;
            if (models == null) return null;
            string devTail = StripBrandPrefix(norm);

            // 1) 完整型号名精确匹配
            for (int i = 0; i < models.Count; i++)
            {
                BrandDeviceModel m = models[i];
                if (m == null) continue;
                if (norm == BrandText.Normalize(m.Name)) return m;
            }
            // 2) 去掉品牌前缀后的别名精确匹配（唯一命中才返回）
            BrandDeviceModel exact = null;
            int exactCount = 0;
            for (int i = 0; i < models.Count; i++)
            {
                BrandDeviceModel m = models[i];
                if (m == null) continue;
                string tail = StripBrandPrefix(BrandText.Normalize(m.Name));
                if (tail.Length >= 4 && devTail == tail)
                {
                    exact = m;
                    exactCount++;
                }
            }
            if (exactCount == 1) return exact;

            // 2b) 别名 / 英文别名精确匹配（如 Redmi Buds 6 Youth -> REDMI Buds 6 青春版）
            BrandDeviceModel alias = null;
            int aliasCount = 0;
            for (int i = 0; i < models.Count; i++)
            {
                BrandDeviceModel m = models[i];
                if (m == null || m.Keywords == null) continue;
                bool hit = false;
                for (int k = 0; k < m.Keywords.Length; k++)
                {
                    string kw = BrandText.Normalize(m.Keywords[k]);
                    if (kw.Length >= 4 && (norm == kw || devTail == kw)) { hit = true; break; }
                }
                if (hit) { alias = m; aliasCount++; }
            }
            if (aliasCount == 1) return alias;

            // 3) 最长包含匹配（REDMI Buds 8 Pro 优先于 REDMI Buds 8）
            BrandDeviceModel best = null;
            int bestLen = 0;
            bool tie = false;
            for (int i = 0; i < models.Count; i++)
            {
                BrandDeviceModel m = models[i];
                if (m == null) continue;
                string full = BrandText.Normalize(m.Name);
                string tail = StripBrandPrefix(full);
                int len = 0;
                if (full.Length >= 6 && norm.IndexOf(full, StringComparison.Ordinal) >= 0) len = full.Length;
                else if (tail.Length >= 4 && devTail.IndexOf(tail, StringComparison.Ordinal) >= 0) len = tail.Length;
                if (len > bestLen) { best = m; bestLen = len; tie = false; }
                else if (len == bestLen && len > 0 && best != null && !string.Equals(best.Id, m.Id, StringComparison.OrdinalIgnoreCase)) tie = true;
            }
            if (best != null && !tie) return best;

            // 4) 关键词兜底
            BrandDeviceModel kwBest = null;
            int kwLen = 0;
            for (int i = 0; i < models.Count; i++)
            {
                BrandDeviceModel m = models[i];
                if (m == null || m.Keywords == null) continue;
                for (int k = 0; k < m.Keywords.Length; k++)
                {
                    string kw = BrandText.Normalize(m.Keywords[k]);
                    if (kw.Length >= 5 && norm.IndexOf(kw, StringComparison.Ordinal) >= 0 && kw.Length > kwLen)
                    {
                        kwBest = m;
                        kwLen = kw.Length;
                    }
                }
            }
            return kwBest;
        }

        private static string[] ExtraInfo(BrandDeviceModel m)
        {
            return new string[]
            {
                "官方 App：小米耳机（Xiaomi Earbuds）Android 1.39.0（com.mi.earphone）",
                "驱动说明：使用 Windows 系统蓝牙音频免驱；控制与固件升级请使用小米耳机 App"
            };
        }
    }
}