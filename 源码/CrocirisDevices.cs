using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PeripheralBattery
{
    /// <summary>
    /// CROCIRIS HUB（https://hub.crociris.com/connect）官方键鼠网页驱动适配目录。
    /// 官方 HUB 使用浏览器 WebHID：桌面程序无法代替浏览器授予 HID 权限，
    /// 因此掌外负责自动识别 VID:PID / 型号、给出正确的官方网页驱动入口，
    /// 并用 Edge/Chrome 的 --app 独立窗口打开（首次需在浏览器的 HID 设备选择器中确认一次）。
    /// </summary>
    public static class CrocirisDevices
    {
        public const string HubUrl = "https://hub.crociris.com/connect";
        public const string DriverName = "CROCIRIS HUB 官方键鼠网页驱动";

        private sealed class HubDevice
        {
            public string Model;
            public string Category; // keyboard / mouse
            public string Features;
        }

        private static readonly Dictionary<string, HubDevice> ById = BuildCatalog();

        private static void Add(Dictionary<string, HubDevice> d, string vidPid, string model, string category, string features)
        {
            HubDevice h = new HubDevice();
            h.Model = model;
            h.Category = category;
            h.Features = features;
            d[vidPid] = h;
        }

        private static Dictionary<string, HubDevice> BuildCatalog()
        {
            Dictionary<string, HubDevice> d = new Dictionary<string, HubDevice>(StringComparer.OrdinalIgnoreCase);
            string mouse = "DPI · 按键/宏 · 回报率 · 灯效 · 性能设置（以官方网页识别为准）";
            string receiver = "接收器：连接对应键鼠后配置（以官方网页识别为准）";
            string keyboard = "改键 · 宏 · 灯效 · 性能设置（以官方网页识别为准）";
            string keyboardPro = "改键 · 宏 · 灯效 · 性能/职业预设（以官方网页识别为准）";
            string k75 = "75% 配列改键 · 宏 · 灯效 · 性能设置（以官方网页识别为准）";
            string k98 = "98% 配列改键 · 宏 · 灯效 · 性能设置（以官方网页识别为准）";

            // ── 鼠标：CROCIRIS / XIBERIA 自有 VID 36F9（官方 device-core 的鼠标表）──
            Add(d, "36F9:AA01", "EX02 Ultra", "mouse", mouse);
            Add(d, "36F9:AA11", "EX02 Ultra 接收器", "mouse", receiver);
            Add(d, "36F9:AA02", "EX02 PRO", "mouse", mouse);
            Add(d, "36F9:AA03", "EX02 系列鼠标/接收器", "mouse", mouse);
            Add(d, "36F9:AA04", "EX02 系列鼠标/接收器", "mouse", mouse);
            Add(d, "36F9:AA05", "EX02", "mouse", mouse);
            Add(d, "36F9:AA06", "EX02 Receiver WB", "mouse", receiver);
            Add(d, "36F9:AA09", "EX02 Receiver", "mouse", receiver);
            Add(d, "36F9:AA19", "EX02（兼容接口）", "mouse", mouse);
            Add(d, "36F9:AA10", "X7", "mouse", mouse);
            Add(d, "36F9:AA20", "X7 Receiver 8K", "mouse", receiver);
            Add(d, "36F9:AA21", "X7S Ultra Max", "mouse", mouse);
            Add(d, "36F9:AA22", "DS Receiver", "mouse", receiver);
            Add(d, "36F9:AA23", "X7 Pro Max", "mouse", mouse);
            Add(d, "36F9:AA25", "X7 Ultra Max", "mouse", mouse);
            Add(d, "36F9:AA27", "Z7 Pro Max", "mouse", mouse);
            Add(d, "36F9:AA28", "Z7 Ultra Max", "mouse", mouse);
            // 官方 HUB 同时收录的 M7 鼠标（VID 3554）
            Add(d, "3554:1111", "M7", "mouse", mouse);
            Add(d, "3554:1112", "M7 接收器", "mouse", receiver);

            // ── 键盘：CROCIRIS / XIBERIA 36F9:ABxx 与官方 HUB 收录的 NP 系列 VID 19F5 ──
            Add(d, "36F9:AB01", "XP68", "keyboard", keyboard);
            Add(d, "36F9:AB02", "XP68 接收器", "keyboard", receiver);
            Add(d, "36F9:AB04", "XIBERIA NP75", "keyboard", k75);
            Add(d, "36F9:AB05", "XP75 HE-WB", "keyboard", keyboardPro);
            Add(d, "36F9:AB06", "CROCIRIS 兼容键盘", "keyboard", keyboard);
            Add(d, "36F9:AB07", "CROCIRIS HX75", "keyboard", keyboard);
            Add(d, "36F9:AB08", "CROCIRIS 兼容键盘", "keyboard", keyboard);
            Add(d, "36F9:AB09", "CROCIRIS 兼容键盘", "keyboard", keyboard);
            Add(d, "36F9:AB15", "XP75 系列", "keyboard", keyboardPro);
            Add(d, "36F9:AB16", "CROCIRIS 兼容键盘", "keyboard", keyboard);
            Add(d, "36F9:AB17", "XIBERIA GTS68", "keyboard", keyboardPro);
            Add(d, "36F9:AB18", "XIBERIA GTS68 Pro", "keyboard", keyboardPro);
            Add(d, "36F9:AB19", "XIBERIA NP98", "keyboard", k98);
            Add(d, "36F9:AB20", "CROCIRIS HN75X", "keyboard", keyboard);
            Add(d, "36F9:AB25", "XIBERIA GTS68S", "keyboard", keyboardPro);
            Add(d, "19F5:FB10", "NP75 系列", "keyboard", k75);
            Add(d, "19F5:FB2E", "NP98 系列", "keyboard", k98);
            Add(d, "19F5:FB73", "NP75 系列", "keyboard", k75);
            Add(d, "2E3C:5745", "CROCIRIS 兼容键盘", "keyboard", keyboard);
            return d;
        }

        public static string NormalizeVidPid(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0) return "";
            Match m = Regex.Match(s, @"VID[_ =:]?([0-9A-Fa-f]{4}).*?PID[_ =:]?([0-9A-Fa-f]{4})", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value.ToUpperInvariant() + ":" + m.Groups[2].Value.ToUpperInvariant();
            s = s.Replace('-', ':').Replace('_', ':');
            if (s.Length == 9 && s[4] == ':') return s.ToUpperInvariant();
            return s.ToUpperInvariant();
        }

        public static bool IsHubUrl(string url)
        {
            Uri uri;
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri)) return false;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
            return string.Equals(uri.Host, "hub.crociris.com", StringComparison.OrdinalIgnoreCase);
        }

        private static HubDevice Find(string vidPid)
        {
            string id = NormalizeVidPid(vidPid);
            HubDevice h;
            if (ById.TryGetValue(id, out h)) return h;
            // 官方 HUB 的 36F9:AAxx（鼠标）/ 36F9:ABxx（键盘）家族后续新增型号：
            // 仍归到官方 HUB，由网页自行识别；不猜成其它品牌或其它型号。
            if (id.Length == 9 && id.StartsWith("36F9:", StringComparison.OrdinalIgnoreCase))
            {
                string prefix = id.Substring(5, 2);
                if (prefix == "AA")
                {
                    HubDevice m = new HubDevice();
                    m.Model = "CROCIRIS / XIBERIA 鼠标"; m.Category = "mouse"; m.Features = "DPI · 按键/宏 · 灯效 · 性能设置（以官方网页识别为准）";
                    return m;
                }
                if (prefix == "AB")
                {
                    HubDevice k = new HubDevice();
                    k.Model = "CROCIRIS / XIBERIA 键盘"; k.Category = "keyboard"; k.Features = "改键 · 宏 · 灯效 · 性能设置（以官方网页识别为准）";
                    return k;
                }
            }
            return null;
        }

        private static string RefineModel(HubDevice h, string deviceName)
        {
            if (h == null) return "";
            string model = h.Model ?? "";
            string n = (deviceName ?? "").ToUpperInvariant();
            if (model.IndexOf("NP75", StringComparison.OrdinalIgnoreCase) >= 0 && n.Contains("NP75WB"))
                model = "XIBERIA NP75WB";
            return model;
        }

        /// <summary>按 VID:PID 返回 CROCIRIS HUB 官方网页驱动条目；非官方 HUB 设备返回空列表。</summary>
        public static List<OnlineDriverEntry> Lookup(string vidPid, string deviceName)
        {
            List<OnlineDriverEntry> result = new List<OnlineDriverEntry>();
            HubDevice h = Find(vidPid);
            if (h == null) return result;
            OnlineDriverEntry e = new OnlineDriverEntry();
            e.Name = DriverName + " · " + RefineModel(h, deviceName);
            e.Features = h.Features;
            e.Url = HubUrl;
            result.Add(e);
            return result;
        }

        /// <summary>在 Edge（优先）或 Chrome 的 --app 独立窗口中打开官方 HUB，保留默认浏览器的 WebHID 授权。</summary>
        public static bool TryOpenHubInAppWindow(out string error)
        {
            error = "";
            string browser = FindChromiumBrowser();
            if (browser.Length == 0)
            {
                error = "未找到 Microsoft Edge 或 Google Chrome";
                return false;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = browser;
                psi.Arguments = "--app=\"" + HubUrl + "\" --window-size=1320,900";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static string FindChromiumBrowser()
        {
            List<string> candidates = new List<string>();
            try
            {
                string x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
                string x64 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                candidates.Add(Path.Combine(x86, @"Microsoft\Edge\Application\msedge.exe"));
                candidates.Add(Path.Combine(x64, @"Microsoft\Edge\Application\msedge.exe"));
                candidates.Add(Path.Combine(local, @"Microsoft\Edge\Application\msedge.exe"));
                candidates.Add(Path.Combine(x86, @"Google\Chrome\Application\chrome.exe"));
                candidates.Add(Path.Combine(x64, @"Google\Chrome\Application\chrome.exe"));
                candidates.Add(Path.Combine(local, @"Google\Chrome\Application\chrome.exe"));
            }
            catch { }
            string reg;
            if (TryAppPath(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe", out reg)) candidates.Add(reg);
            if (TryAppPath(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe", out reg)) candidates.Add(reg);
            if (TryAppPath(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe", out reg)) candidates.Add(reg);
            if (TryAppPath(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe", out reg)) candidates.Add(reg);
            for (int i = 0; i < candidates.Count; i++)
            {
                string p = candidates[i];
                if (string.IsNullOrEmpty(p)) continue;
                try { p = Environment.ExpandEnvironmentVariables(p.Trim().Trim('"')); if (File.Exists(p)) return p; } catch { }
            }
            return "";
        }

        private static bool TryAppPath(RegistryKey root, string sub, out string path)
        {
            path = "";
            try
            {
                using (RegistryKey k = root.OpenSubKey(sub))
                {
                    if (k == null) return false;
                    object v = k.GetValue("");
                    if (v == null) return false;
                    path = Convert.ToString(v);
                    return !string.IsNullOrEmpty(path);
                }
            }
            catch { return false; }
        }
    }
}
