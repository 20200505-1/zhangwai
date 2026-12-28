using System;
using System.Collections.Generic;
using System.Text;

namespace PeripheralBattery
{
    /// <summary>
    /// v18.22：状态栏（任务栏电量条）与主界面的设备显示数量 / 优先级统一规则。
    /// 两个位置共用同一套排序：指定优先设备 → 优先设备类型 → 当前 Windows 默认播放输出对应的设备 →
    /// 已连接/在线设备 → 原有顺序。数量上限为 0 表示全部显示。
    /// </summary>
    public static class DeviceDisplayRules
    {
        public sealed class KindOption
        {
            public string Key;
            public string Label;
            public KindOption(string key, string label) { Key = key; Label = label; }
        }

        public static readonly KindOption[] KindOptions = new KindOption[]
        {
            new KindOption("auto", "自动"),
            new KindOption("speaker", "音响"),
            new KindOption("headset", "耳机"),
            new KindOption("mouse", "鼠标"),
            new KindOption("keyboard", "键盘"),
            new KindOption("other", "其他")
        };

        public static string NormalizeKind(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return "auto";
            string k = kind.Trim().ToLowerInvariant();
            for (int i = 0; i < KindOptions.Length; i++)
                if (KindOptions[i].Key == k) return k;
            return "auto";
        }

        public static string KindLabel(string kind)
        {
            string k = NormalizeKind(kind);
            for (int i = 0; i < KindOptions.Length; i++)
                if (KindOptions[i].Key == k) return KindOptions[i].Label;
            return "自动";
        }

        public static bool MatchesKind(DeviceState d, string kind)
        {
            if (d == null) return false;
            string k = NormalizeKind(kind);
            if (k == "auto") return false;
            if (k == "speaker") return d.Kind == DeviceKind.Speaker;
            if (k == "headset") return d.Kind == DeviceKind.Headset;
            if (k == "mouse") return d.Kind == DeviceKind.Mouse;
            if (k == "keyboard") return d.Kind == DeviceKind.Keyboard;
            if (k == "other") return d.Kind == DeviceKind.Other || d.Kind == DeviceKind.Pen || d.Kind == DeviceKind.Gamepad;
            return false;
        }

        /// <summary>判断设备名与当前 Windows 默认播放输出是否指向同一台设备（含小度这类蓝牙名与局域网友好名不一致的情况）。</summary>
        public static bool AudioOutputNameMatches(string deviceName, string audioOutputName)
        {
            if (string.IsNullOrEmpty(deviceName) || string.IsNullOrEmpty(audioOutputName)) return false;
            try
            {
                if (AudioEndpointSession.MatchScore(audioOutputName, deviceName) > 0) return true;
                if (AudioEndpointSession.MatchScore(deviceName, audioOutputName) > 0) return true;
            }
            catch { }
            // 小度音箱的 Windows 音频端点名（如 xiaodu-A8-3783）与局域网友好名（如 小度智能音箱2S-3783）不含相同型号片段，
            // 但同属小度品牌，按同一设备处理，避免状态栏隐藏/移除后仍以“当前音频输出”文字残留。
            try
            {
                if (IconPainter.IsXiaoduName(deviceName) && IconPainter.IsXiaoduName(audioOutputName)) return true;
            }
            catch { }
            // 兜底：互相包含关键型号片段（去掉品牌噪音后至少 3 个字符）
            string a = Compact(deviceName), b = Compact(audioOutputName);
            if (a.Length >= 3 && b.Length >= 3 && (a.Contains(b) || b.Contains(a))) return true;
            return false;
        }

        /// <summary>判断某设备是否对应当前 Windows 默认播放输出（端点名 ↔ 设备名匹配）。</summary>
        public static bool IsAudioOutputDevice(DeviceState d, string audioOutputName)
        {
            if (d == null || string.IsNullOrEmpty(audioOutputName)) return false;
            if (d.Kind != DeviceKind.Speaker && d.Kind != DeviceKind.Headset && d.Kind != DeviceKind.Other) return false;
            return AudioOutputNameMatches(d.Name, audioOutputName);
        }

        /// <summary>
        /// v18.38.2：音频输出端点与设备卡片匹配。优先按显示名，其次按蓝牙端点路径解析出的经典蓝牙地址匹配
        /// （Windows 允许把 AirPods 音频端点改成「relink脑机３型」等任意名称，卡片显示的是 Apple 规范型号名）。
        /// </summary>
        public static bool IsAudioOutputDevice(DeviceState d, AudioOutputDevice audioOutput)
        {
            if (d == null || audioOutput == null) return false;
            if (d.Kind != DeviceKind.Speaker && d.Kind != DeviceKind.Headset && d.Kind != DeviceKind.Other) return false;
            if (IsAudioOutputDevice(d, audioOutput.Name)) return true;
            string addr = audioOutput.BluetoothAddress;
            if (string.IsNullOrEmpty(addr) || string.IsNullOrEmpty(d.Key)) return false;
            if (d.Key.StartsWith("btcon:", StringComparison.OrdinalIgnoreCase)
                && string.Equals(d.Key.Substring(6).Trim(), addr, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string Compact(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = char.ToLowerInvariant(s[i]);
                if (char.IsLetterOrDigit(c)) sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>按全局优先级排序（不修改原列表）。</summary>
        public static List<DeviceState> OrderForDisplay(List<DeviceState> source, AppConfig cfg, string audioOutputName)
        {
            AudioOutputDevice outDev = new AudioOutputDevice();
            outDev.Name = audioOutputName ?? "";
            return OrderForDisplay(source, cfg, outDev);
        }

        /// <summary>按全局优先级排序；音频输出按名称或蓝牙地址匹配设备，改名后的耳机同样能排到最前。</summary>
        public static List<DeviceState> OrderForDisplay(List<DeviceState> source, AppConfig cfg, AudioOutputDevice audioOutput)
        {
            List<DeviceState> result = new List<DeviceState>();
            if (source == null) return result;
            string prioKey = cfg != null && cfg.PriorityDeviceKey != null ? cfg.PriorityDeviceKey : "";
            string prioKind = cfg != null ? NormalizeKind(cfg.PriorityDeviceKind) : "auto";
            List<Ranked> ranked = new List<Ranked>();
            for (int i = 0; i < source.Count; i++)
            {
                DeviceState d = source[i];
                if (d == null) continue;
                Ranked r = new Ranked();
                r.Device = d;
                r.Index = i;
                bool exact = !string.IsNullOrEmpty(prioKey)
                    && (string.Equals(d.Key, prioKey, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(d.Name, prioKey, StringComparison.OrdinalIgnoreCase));
                bool kind = MatchesKind(d, prioKind);
                bool output = IsAudioOutputDevice(d, audioOutput);
                bool online = d.Connected || !d.IsExtra;
                // 数字越小越靠前；每档留出空间，最后用原始顺序稳定排序
                int tier = 5;
                if (exact) tier = 0;
                else if (prioKind != "auto")
                {
                    if (kind) tier = 1;
                    else if (output) tier = 2;
                    else tier = 4;
                }
                else
                {
                    if (output) tier = 1;
                    else tier = 4;
                }
                r.SortKey = tier * 100000 + (online ? 0 : 10000) + i;
                ranked.Add(r);
            }
            ranked.Sort(delegate(Ranked a, Ranked b)
            {
                if (a.SortKey != b.SortKey) return a.SortKey.CompareTo(b.SortKey);
                return a.Index.CompareTo(b.Index);
            });
            for (int i = 0; i < ranked.Count; i++) result.Add(ranked[i].Device);
            return result;
        }

        private sealed class Ranked
        {
            public DeviceState Device;
            public int Index;
            public int SortKey;
        }

        /// <summary>按数量上限截取，并在 collapsed 时输出被折叠的台数；maxCount &lt;= 0 表示全部显示。</summary>
        public static List<DeviceState> LimitForDisplay(List<DeviceState> ordered, int maxCount, out int hiddenCount)
        {
            hiddenCount = 0;
            if (ordered == null) return new List<DeviceState>();
            if (maxCount <= 0 || ordered.Count <= maxCount) return new List<DeviceState>(ordered);
            hiddenCount = ordered.Count - maxCount;
            return ordered.GetRange(0, maxCount);
        }

        /// <summary>从 Windows 端点全名提取适合任务栏状态栏的短名称（如「耳机 (JBL Flip 6)」→「JBL Flip 6」）。</summary>
        public static string ShortOutputName(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return "";
            string s = fullName.Trim();
            // 去掉常见端点的“设备类型 (硬件名)”外层，优先显示硬件型号
            int lp = s.IndexOf('(');
            int rp = s.LastIndexOf(')');
            if (lp >= 0 && rp > lp + 1)
            {
                string inner = s.Substring(lp + 1, rp - lp - 1).Trim();
                if (inner.Length > 0) s = inner;
            }
            // Realtek(R) Audio → Realtek Audio 之类的嵌套括号去掉
            s = s.Replace("(R)", "").Replace("（R）", "").Trim();
            if (s.Length > 12) s = s.Substring(0, 11).TrimEnd() + "…";
            return s;
        }

        public static string FormatCount(int maxCount)
        {
            return maxCount <= 0 ? "全部" : (maxCount + " 台");
        }
    }
}