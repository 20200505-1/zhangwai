using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using Microsoft.Win32;

namespace PeripheralBattery
{
    /// <summary>
    /// hecate-brand 插件型号库：从 HECATE 1.2.2 官方 Windows 客户端 data\devices\*.json 整理，
    /// 共 34 条配置（耳机 27、音响 2、鼠标 5），按 VID:PID 与型号名识别，只展示资料与能力声明。
    /// </summary>
    internal static class HecateCatalog
    {
        private static readonly object _sync = new object();
        private static readonly Dictionary<string, BrandDeviceModel> _byVidPid = new Dictionary<string, BrandDeviceModel>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, BrandDeviceModel> _byId = new Dictionary<string, BrandDeviceModel>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _vidCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> _vidCacheUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static string _clientPath;
        private static bool _clientChecked;
        private static DateTime _clientCheckedUtc = DateTime.MinValue;

        public static readonly BrandCatalogSpec Spec = BuildSpec();

        private static BrandCatalogSpec BuildSpec()
        {
            List<BrandDeviceModel> models = HecateModels.Create();
            int headset = 0, speaker = 0, mouse = 0;
            for (int i = 0; i < models.Count; i++)
            {
                BrandDeviceModel m = models[i];
                if (m == null) continue;
                _byId[m.Id] = m;
                if (m.VidPids != null)
                {
                    for (int k = 0; k < m.VidPids.Length; k++)
                    {
                        string vp = BrandText.ParseVidPid(m.VidPids[k]);
                        if (vp.Length == 0 || vp.EndsWith(":0000", StringComparison.Ordinal)) continue;
                        if (!_byVidPid.ContainsKey(vp)) _byVidPid[vp] = m;
                    }
                }
                if (m.Category == "headset") headset++;
                else if (m.Category == "speaker") speaker++;
                else if (m.Category == "mouse") mouse++;
            }

            BrandCatalogSpec spec = new BrandCatalogSpec();
            spec.PluginId = "hecate-brand";
            spec.WindowTitle = "HECATE 设备资料";
            spec.HeaderSubtitle = "HECATE（漫步者电竞）耳机 / 音响 / 鼠标 · 官方客户端 34 条型号配置";
            spec.PickerTitle = "HECATE 型号资料库";
            spec.PickerSubtitle = "共 " + models.Count + " 条配置：耳机 " + headset + " · 音响 " + speaker + " · 鼠标 " + mouse;
            spec.IconText = "H";
            spec.SearchHint = "搜索型号，例如 G2 PRO、G5M、G2000、鼠标";
            spec.SearchEmptyHint = "没有匹配的 HECATE 型号\n试试 G2、G3、G5、G3M、G2000 或 VID";
            spec.NoMatchTip = "未在 HECATE 34 条配置中自动匹配，请从型号库手动选择";
            spec.PickerFooter = "点击型号应用到当前设备 · 滚轮/↑↓ 浏览 · Esc 返回";
            spec.BrandColor = Color.FromArgb(255, 225, 29, 72);
            spec.BrandColor2 = Color.FromArgb(255, 249, 115, 22);
            spec.FeatureNote = "资料来自 HECATE 1.2.2 官方 Windows 客户端 data\\devices 配置，仅表示官方客户端声明的能力。基础 USB 音频 / HID 通常免驱；THX、7.1、灯效、DPI、固件与接收器配对需安装 HECATE 官方客户端。本插件只展示资料与掌外读取到的连接 / 电量，不安装驱动、不发送控制命令。";
            spec.Models = models;
            spec.MatchDevice = MatchDevice;
            spec.ResolveVidPid = ResolveVidPid;
            spec.ExtraInfo = ExtraInfo;
            return spec;
        }

        public static int TotalCount { get { return Spec != null && Spec.Models != null ? Spec.Models.Count : 0; } }

        public static bool IsHecateDevice(DeviceState d)
        {
            if (d == null) return false;
            string vp = BrandText.VidPidOf(d);
            if (vp.Length > 0)
            {
                if (vp.StartsWith("35BB:", StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(vp, "2D99:0028", StringComparison.OrdinalIgnoreCase)) return true;
            }
            string raw = (d.Name ?? "").ToLowerInvariant();
            if (raw.IndexOf("hecate", StringComparison.Ordinal) >= 0 || raw.IndexOf("猎刃", StringComparison.Ordinal) >= 0) return true;
            string norm = BrandText.Normalize(d.Name);
            if (norm.Length >= 4)
            {
                List<BrandDeviceModel> models = Spec != null ? Spec.Models : null;
                if (models == null) return false;
                for (int i = 0; i < models.Count; i++)
                {
                    BrandDeviceModel m = models[i];
                    if (m == null) continue;
                    string mn = BrandText.Normalize(m.Name);
                    string ms = mn.StartsWith("hecate", StringComparison.Ordinal) ? mn.Substring(6) : mn;
                    if (ms.Length >= 4 && norm.IndexOf(ms, StringComparison.Ordinal) >= 0) return true;
                }
            }
            return false;
        }

        public static BrandDeviceModel Match(DeviceState d)
        {
            if (d == null) return null;
            string vp = ResolveVidPid(d);
            BrandDeviceModel m = FindByVidPid(vp);
            if (m != null) return m;
            return FindByName(d.Name);
        }

        private static BrandDeviceModel MatchDevice(DeviceState d)
        {
            return Match(d);
        }

        public static BrandDeviceModel FindByVidPid(string vidPid)
        {
            string vp = BrandText.ParseVidPid(vidPid);
            if (vp.Length == 0 || vp.EndsWith(":0000", StringComparison.Ordinal)) return null;
            BrandDeviceModel m;
            return _byVidPid.TryGetValue(vp, out m) ? m : null;
        }

        public static BrandDeviceModel FindById(string id)
        {
            BrandDeviceModel m;
            return !string.IsNullOrEmpty(id) && _byId.TryGetValue(id, out m) ? m : null;
        }

        public static BrandDeviceModel FindByName(string deviceName)
        {
            if (string.IsNullOrEmpty(deviceName)) return null;
            string norm = BrandText.Normalize(deviceName);
            if (norm.Length < 3) return null;
            List<BrandDeviceModel> models = Spec != null ? Spec.Models : null;
            if (models == null) return null;

            BrandDeviceModel best = null;
            int bestLen = 0;
            bool tie = false;
            for (int i = 0; i < models.Count; i++)
            {
                BrandDeviceModel m = models[i];
                if (m == null) continue;
                string full = BrandText.Normalize(m.Name);
                string shortName = full.StartsWith("hecate", StringComparison.Ordinal) ? full.Substring(6) : full;
                int len = 0;
                if (full.Length > 0 && norm == full) len = 1000;
                else if (shortName.Length >= 4 && norm == shortName) len = 900;
                else if (full.Length >= 6 && norm.IndexOf(full, StringComparison.Ordinal) >= 0) len = full.Length;
                else if (shortName.Length >= 4 && norm.IndexOf(shortName, StringComparison.Ordinal) >= 0) len = shortName.Length;
                if (len > bestLen) { best = m; bestLen = len; tie = false; }
                else if (len == bestLen && len > 0 && best != null && !string.Equals(best.Id, m.Id, StringComparison.OrdinalIgnoreCase)) tie = true;
            }
            if (best != null) return best;
            if (tie) return null;

            // 关键词命中（例如 "G3M ULTRA" / "G5M"）
            for (int i = 0; i < models.Count; i++)
            {
                BrandDeviceModel m = models[i];
                if (m == null || m.Keywords == null) continue;
                for (int k = 0; k < m.Keywords.Length; k++)
                {
                    string kw = BrandText.Normalize(m.Keywords[k]);
                    if (kw.Length >= 4 && norm.IndexOf(kw, StringComparison.Ordinal) >= 0)
                    {
                        if (best == null || kw.Length > bestLen) { best = m; bestLen = kw.Length; }
                    }
                }
            }
            return best;
        }

        /// <summary>设备状态里没有 VidPid 时，在本机 USB 音频 / PnP 列表里查找同一个设备（带 5 秒缓存）。</summary>
        public static string ResolveVidPid(DeviceState d)
        {
            if (d == null) return "";
            string direct = BrandText.VidPidOf(d);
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
                List<UsbAudioDeviceInfo> audios = UsbAudioDeviceFinder.EnumeratePresent();
                for (int i = 0; i < audios.Count; i++)
                {
                    UsbAudioDeviceInfo info = audios[i];
                    if (info == null) continue;
                    if ((!string.IsNullOrEmpty(d.Key) && string.Equals(info.Key, d.Key, StringComparison.OrdinalIgnoreCase))
                        || (!string.IsNullOrEmpty(d.Name) && string.Equals(info.Name, d.Name, StringComparison.OrdinalIgnoreCase)))
                    {
                        found = BrandText.ParseVidPid(info.VidPid);
                        if (found.Length > 0) break;
                    }
                }
            }
            catch { }
            if (found.Length == 0)
            {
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
                            found = BrandText.ParseVidPid(info.VidPid);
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

        public static string DetectClientPath()
        {
            lock (_sync)
            {
                if (_clientChecked && (DateTime.UtcNow - _clientCheckedUtc).TotalSeconds < 8) return _clientPath;
            }
            string path = "";
            try
            {
                string[] candidates = new string[]
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "HECATE", "HECATE.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "HECATE", "HECATE.exe")
                };
                for (int i = 0; i < candidates.Length; i++)
                    if (File.Exists(candidates[i])) { path = candidates[i]; break; }
                if (path.Length == 0)
                {
                    using (RegistryKey baseKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                    {
                        if (baseKey != null)
                        {
                            string[] subs = baseKey.GetSubKeyNames();
                            for (int i = 0; i < subs.Length; i++)
                            {
                                try
                                {
                                    using (RegistryKey k = baseKey.OpenSubKey(subs[i]))
                                    {
                                        if (k == null) continue;
                                        string dn = (k.GetValue("DisplayName") as string) ?? "";
                                        if (dn.IndexOf("HECATE", StringComparison.OrdinalIgnoreCase) < 0) continue;
                                        string loc = (k.GetValue("InstallLocation") as string) ?? "";
                                        if (!string.IsNullOrEmpty(loc))
                                        {
                                            string exe = Path.Combine(loc.Trim('"'), "HECATE.exe");
                                            if (File.Exists(exe)) { path = exe; break; }
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                }
            }
            catch { }
            lock (_sync)
            {
                _clientPath = path;
                _clientChecked = true;
                _clientCheckedUtc = DateTime.UtcNow;
            }
            return path;
        }

        private static string[] ExtraInfo(BrandDeviceModel m)
        {
            List<string> lines = new List<string>();
            string client = DetectClientPath();
            if (!string.IsNullOrEmpty(client))
                lines.Add("官方客户端：已检测到 HECATE（" + Path.GetDirectoryName(client) + "）");
            else
                lines.Add("官方客户端：未检测到 HECATE 1.2.2（请安装官方控制中心以启用完整功能）");
            if (m != null && m.Category == "mouse")
                lines.Add("驱动说明：2.4G / 有线 HID 鼠标通常免驱；DPI、回报率与固件由 HECATE 官方客户端配置");
            else
                lines.Add("驱动说明：USB Audio / HID 基础免驱；THX、7.1、灯效与固件由 HECATE 官方客户端按需配置");
            return lines.ToArray();
        }
    }
}