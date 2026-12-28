using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PeripheralBattery
{
    public sealed class BridgeDevice
    {
        public string Key;
        public string Name;
        public string Kind;
        public string Via;
        public string Detail;
        public int Percent;
        public bool Charging;
        public bool Connected;
        public bool Asleep;
    }

    /// <summary>
    /// 多品牌兼容引擎桥接：调用 v1.1.0-zh.1 发布版的 WirelessBattery.exe --list，
    /// 解析其全部适配驱动（罗技、雷蛇、赛睿、海盗船、ROG、卓威、雷柏、ATK/VXE、迈从、前行者、狼蛛、
    /// Keychron、Kysona、Lamzu、G-Wolves、AirPods 广播等）的文本输出。
    /// </summary>
    public static class BatteryHubBridge
    {
        private static readonly Regex LineRx = new Regex(
            @"^(?<name>.+?)\s*\[(?<via>[^\]]+)\]\s*(?<rest>.+?)\s*\((?<key>[^()]+)\)\s*$",
            RegexOptions.Compiled);

        public static List<BridgeDevice> Query(string exePath)
        {
            List<BridgeDevice> result = new List<BridgeDevice>();
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return result;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exePath;
                psi.Arguments = "--list";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                StringBuilder outBuf = new StringBuilder();
                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) { lock (outBuf) outBuf.AppendLine(e.Data); }
                    };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(20000))
                    {
                        try { p.Kill(); } catch { }
                        try { p.WaitForExit(1500); } catch { }
                    }
                    else
                    {
                        p.WaitForExit();
                    }
                    string output;
                    lock (outBuf) output = outBuf.ToString();
                    if (string.IsNullOrEmpty(output)) return result;
                    string[] lines = output.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                    for (int i = 0; i < lines.Length; i++)
                    {
                        BridgeDevice dev = ParseLine(lines[i]);
                        if (dev != null) result.Add(dev);
                    }
                }
            }
            catch
            {
                // 兼容引擎是可选的多品牌扩展，失败不影响内置驱动。
            }
            return result;
        }

        private static BridgeDevice ParseLine(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string line = raw.Trim();
            if (line.Length < 8) return null;
            if (line.IndexOf('[') < 0 || line.IndexOf('(') < 0) return null;
            Match m = LineRx.Match(line);
            if (!m.Success) return null;
            string name = m.Groups["name"].Value.Trim();
            string via = m.Groups["via"].Value.Trim();
            string rest = m.Groups["rest"].Value.Trim();
            string key = m.Groups["key"].Value.Trim();
            if (name.Length == 0 || key.Length == 0) return null;

            BridgeDevice dev = new BridgeDevice();
            dev.Name = name;
            dev.Via = LocalizeVia(via);
            dev.Key = key;
            dev.Kind = InferKind(key, name);

            string status = rest;
            string detail = "";
            int bar = rest.IndexOf(" | ", StringComparison.Ordinal);
            if (bar >= 0)
            {
                status = rest.Substring(0, bar).Trim();
                detail = rest.Substring(bar + 3).Trim();
            }

            bool charging = status.IndexOf("充电中", StringComparison.Ordinal) >= 0
                || status.IndexOf("charging", StringComparison.OrdinalIgnoreCase) >= 0;
            dev.Charging = charging;
            status = Regex.Replace(status, "[，,]\\s*充电中", "").Trim();
            status = Regex.Replace(status, "[，,]\\s*\\d+\\s*mV", "", RegexOptions.IgnoreCase).Trim();

            bool offline = status.IndexOf("已关闭", StringComparison.Ordinal) >= 0
                || status.IndexOf("未连接", StringComparison.Ordinal) >= 0
                || status.IndexOf("not connected", StringComparison.OrdinalIgnoreCase) >= 0;
            bool asleep = status.IndexOf("休眠", StringComparison.Ordinal) >= 0
                || status.IndexOf("asleep", StringComparison.OrdinalIgnoreCase) >= 0;
            dev.Asleep = asleep;
            dev.Connected = !offline;

            MatchCollection pcts = Regex.Matches(status, @"(\d{1,3})\s*%");
            int pct = -1;
            if (pcts.Count > 0)
            {
                int.TryParse(pcts[0].Groups[1].Value, out pct);
                if (pct < 0 || pct > 100) pct = -1;
            }
            // BatteryHub 休眠规则：设备休眠时仍保留最后一次已知电量（由界面变暗显示）
            dev.Percent = offline ? -1 : pct;
            if (asleep)
            {
                dev.Connected = true;
                detail = detail.Length > 0 ? "休眠中 · " + detail : "休眠中 · 显示最后已知电量";
            }
            else if (offline)
            {
                dev.Connected = false;
                dev.Percent = -1;
                if (detail.Length == 0) detail = "已关闭 / 未连接";
            }
            else if (pcts.Count > 1 && pcts.Count <= 4)
            {
                // AirPods 等“左/右/仓”多部件电量，保留原始三段值到副标题
                detail = "多部件电量 " + status.Replace(" ", "");
            }
            else if (pct < 0 && detail.Length == 0)
            {
                detail = status;
            }
            dev.Detail = detail;
            return dev;
        }

        private static string LocalizeVia(string via)
        {
            if (string.IsNullOrEmpty(via)) return "";
            string v = via;
            if (v.Equals("2.4 GHz receiver", StringComparison.OrdinalIgnoreCase)) return "2.4 GHz 接收器";
            if (v.Equals("USB cable", StringComparison.OrdinalIgnoreCase)) return "USB 有线";
            if (v.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase)) return "蓝牙";
            if (v.Equals("Apple BLE", StringComparison.OrdinalIgnoreCase)) return "苹果蓝牙广播";
            if (v.Equals("USB / Bluetooth", StringComparison.OrdinalIgnoreCase)) return "USB / 蓝牙";
            if (v.Equals("Bluetooth device", StringComparison.OrdinalIgnoreCase)) return "蓝牙设备";
            return v.Replace("2.4 GHz receiver", "2.4 GHz 接收器");
        }

        private static string InferKind(string key, string name)
        {
            string k = (key ?? "").ToLowerInvariant();
            string n = (name ?? "").ToLowerInvariant();
            string prefix = k;
            int colon = k.IndexOf(':');
            if (colon > 0) prefix = k.Substring(0, colon);

            if (prefix == "ps" || prefix == "xbox" || prefix == "xinput" || prefix == "gamesir"
                || n.Contains("dualsense") || n.Contains("dualshock") || n.Contains("xbox") || n.Contains("手柄") || n.Contains("controller"))
                return "gamepad";

            if (prefix == "airpods" || prefix == "blackshark" || prefix == "inzone" || prefix == "hsc"
                || n.Contains("airpods") || n.Contains("耳机") || n.Contains("headset") || n.Contains("headphone")
                || n.Contains("freebuds") || n.Contains("buds") || n.Contains("wi-sp") || n.Contains("wh-1000")
                || n.Contains("arctis") || n.Contains("virtuoso") || n.Contains("kraken") || n.Contains("blackshark")
                || n.Contains("inzone") || n.Contains("beats") || n.Contains("soundcore") || n.Contains("barracuda"))
                return "headset";

            if (k.Contains(":kb") || n.Contains("keyboard") || n.Contains("键盘"))
                return "keyboard";

            if (prefix == "aula" || prefix == "mchose" || prefix == "keychron")
            {
                // AULA / MCHOSE / Keychron 以键盘为主；如名称明确为 mouse 则保持 mouse
                if (n.Contains("mouse") || n.Contains("鼠标")) return "mouse";
                return "keyboard";
            }
            if (prefix == "logi" || prefix == "razer" || prefix == "corsair" || prefix == "steelseries"
                || prefix == "coolermaster" || prefix == "hyperx")
            {
                if (n.Contains("键") || n.Contains("keyboard")) return "keyboard";
                if (k.Contains("kb")) return "keyboard";
            }
            if (n.Contains("mouse") || n.Contains("鼠标")) return "mouse";
            return "mouse";
        }
    }
}