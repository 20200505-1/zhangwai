using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    public sealed class HeadsetControlBattery
    {
        public bool Ok;
        public int Level = -1;
        public bool Charging;
        public int VoltageMv;
        public int TimeToEmptyMin = -1;
        public string DeviceName = "";
        public string Error = "";
    }

    /// <summary>
    /// HeadsetControl 4.3.0 命令行兼容桥：
    /// 只对内置支持列表里可识别的 USB / 2.4G 耳机按 VID:PID 查询真实电量，不伪造读数；
    /// 采用后台隐藏进程 + 短超时，未命中支持列表或设备不响应时静默跳过。
    /// </summary>
    public static class HeadsetControlBridge
    {
        public const string VersionLabel = "HeadsetControl 4.3.0";

        public static HeadsetControlBattery QueryBattery(string exePath, string vidPid, int timeoutMs)
        {
            string id = OnlineDriverIndex.ExtractVidPid(vidPid ?? "");
            if (id.Length != 9) return Fail("无效的 VID:PID");
            List<string> args = new List<string>();
            args.Add("-d");
            args.Add(id);
            args.Add("-b");
            args.Add("-o");
            args.Add("json");
            return RunAndParse(exePath, args, timeoutMs);
        }

        /// <summary>自检用：查询 HeadsetControl 内置测试设备（不接触真实硬件）。</summary>
        public static HeadsetControlBattery QueryTestDevice(string exePath, int timeoutMs)
        {
            List<string> args = new List<string>();
            args.Add("--test-device");
            args.Add("-b");
            args.Add("-o");
            args.Add("json");
            return RunAndParse(exePath, args, timeoutMs);
        }

        private static HeadsetControlBattery Fail(string error)
        {
            HeadsetControlBattery r = new HeadsetControlBattery();
            r.Error = error ?? "";
            return r;
        }

        private static HeadsetControlBattery RunAndParse(string exePath, List<string> args, int timeoutMs)
        {
            try
            {
                if (string.IsNullOrEmpty(exePath) || !System.IO.File.Exists(exePath)) return Fail("未找到 HeadsetControl");
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exePath;
                psi.Arguments = string.Join(" ", args.ToArray());
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                StringBuilder stdout = new StringBuilder();
                StringBuilder stderr = new StringBuilder();
                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) stdout.AppendLine(e.Data); };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) stderr.AppendLine(e.Data); };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    int wait = timeoutMs <= 0 ? 4500 : timeoutMs;
                    if (!p.WaitForExit(wait))
                    {
                        try { p.Kill(); } catch { }
                        return Fail("HeadsetControl 查询超时");
                    }
                    try { p.WaitForExit(); } catch { }
                }
                if (stdout.Length == 0)
                {
                    string err = stderr.ToString().Trim();
                    return Fail(err.Length > 0 ? err : "HeadsetControl 无输出");
                }
                HeadsetControlBattery parsed;
                string perr;
                if (!TryParseJson(stdout.ToString(), out parsed, out perr)) return Fail(perr);
                return parsed;
            }
            catch (Exception ex)
            {
                return Fail(ex.Message);
            }
        }

        public static bool TryParseJson(string json, out HeadsetControlBattery result, out string error)
        {
            result = new HeadsetControlBattery();
            error = "";
            if (string.IsNullOrEmpty(json)) { error = "空输出"; return false; }
            try
            {
                int start = json.IndexOf('{');
                int end = json.LastIndexOf('}');
                if (start < 0 || end <= start) { error = "输出不是 JSON"; return false; }
                string body = json.Substring(start, end - start + 1);
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 4 * 1024 * 1024;
                Dictionary<string, object> root = js.DeserializeObject(body) as Dictionary<string, object>;
                if (root == null) { error = "JSON 结构无效"; return false; }
                object devicesObj;
                if (!root.TryGetValue("devices", out devicesObj)) { error = "JSON 中没有 devices"; return false; }
                object[] devices = devicesObj as object[];
                if (devices == null || devices.Length == 0) { error = "未发现设备"; return false; }
                Dictionary<string, object> dev = devices[0] as Dictionary<string, object>;
                if (dev == null) { error = "设备条目无效"; return false; }
                result.DeviceName = GetString(dev, "device");
                if (string.IsNullOrEmpty(result.DeviceName)) result.DeviceName = GetString(dev, "product");
                object batObj;
                if (!dev.TryGetValue("battery", out batObj) || batObj == null) { error = "设备没有电量字段"; return false; }
                Dictionary<string, object> bat = batObj as Dictionary<string, object>;
                if (bat == null) { error = "电量字段无效"; return false; }
                string status = GetString(bat, "status");
                int level = GetInt(bat, "level", -1);
                if (status.Length > 0 && status.IndexOf("BATTERY_AVAILABLE", StringComparison.OrdinalIgnoreCase) < 0
                    && status.IndexOf("AVAILABLE", StringComparison.OrdinalIgnoreCase) < 0
                    && status.IndexOf("CHARG", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    error = "电量不可用（" + status + "）";
                    return false;
                }
                if (level < 0 || level > 100) { error = "电量值无效"; return false; }
                result.Level = level;
                if (status.IndexOf("CHARG", StringComparison.OrdinalIgnoreCase) >= 0) result.Charging = true;
                object chargeObj;
                if (bat.TryGetValue("charging", out chargeObj) && chargeObj is bool) result.Charging = (bool)chargeObj;
                result.VoltageMv = GetInt(bat, "voltage_mv", 0);
                result.TimeToEmptyMin = GetInt(bat, "time_to_empty_min", -1);
                result.Ok = true;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static string GetString(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return "";
            return Convert.ToString(v) ?? "";
        }

        private static int GetInt(Dictionary<string, object> d, string key, int fallback)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return fallback;
            try
            {
                if (v is int) return (int)v;
                if (v is long) return (int)(long)v;
                if (v is decimal) return (int)(decimal)v;
                if (v is double) return (int)(double)v;
                int parsed;
                if (int.TryParse(Convert.ToString(v), out parsed)) return parsed;
            }
            catch { }
            return fallback;
        }
    }
}