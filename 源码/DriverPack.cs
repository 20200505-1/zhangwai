using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    /// <summary>可导出到其它电脑的驱动信息包（JSON）：包含全部设备资料、适配驱动字段与 GT 宏配置。</summary>
    public sealed class DriverPack
    {
        public string Format = "PeripheralBatteryDriverPack";
        public int FormatVersion = 1;
        public string App = "掌外 ZhangwaiHub v1.0.10";
        public string ExportedUtc = "";
        public string SourceComputer = "";
        public List<DeviceProfile> Profiles = new List<DeviceProfile>();
        public string MacrosJson = "";
    }

    public sealed class DriverUpdateResult
    {
        public bool Ok;
        public bool UpToDate;
        public string LocalVersion = "";
        public string LatestVersion = "";
        public string ReleaseName = "";
        public string ReleaseUrl = "";
        public string HeadsetLocal = "";
        public string HeadsetLatest = "";
        public string HeadsetUrl = "";
        public string Message = "";
        public string CheckedUtc = "";
    }

    /// <summary>驱动信息包导出 / 导入、无用设备数据清理、兼容引擎联网版本检查。</summary>
    public static class DriverPackService
    {
        public const string CompatVersion = "v1.1.0-zh.1";
        private const string MacrosFileName = "huawei-gt-macros.json";

        // ───────────────────────── 导出 / 导入 ─────────────────────────

        public static bool Export(string path, out string message, out int profileCount)
        {
            message = "";
            profileCount = 0;
            try
            {
                DeviceProfileStore.Shared.WarmUp();
                List<DeviceProfile> profiles = DeviceProfileStore.Shared.ExportAll();
                DriverPack pack = new DriverPack();
                pack.ExportedUtc = DateTime.UtcNow.ToString("o");
                pack.SourceComputer = Environment.MachineName;
                pack.Profiles = profiles;
                try
                {
                    string macrosPath = Path.Combine(AppPaths.DataDir, MacrosFileName);
                    if (File.Exists(macrosPath)) pack.MacrosJson = File.ReadAllText(macrosPath, Encoding.UTF8);
                }
                catch { }
                string json = new JavaScriptSerializer().Serialize(pack);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, json, new UTF8Encoding(false));
                profileCount = profiles.Count;
                message = "已导出 " + profiles.Count + " 条设备与驱动适配资料" + (string.IsNullOrEmpty(pack.MacrosJson) ? "" : "（含 GT 宏配置）") + "，可在另一台电脑的「导入驱动信息」中直接读取使用。";
                return true;
            }
            catch (Exception ex)
            {
                message = "导出失败：" + ex.Message;
                return false;
            }
        }

        public static bool Import(string path, out string message, out int mergedCount)
        {
            message = "";
            mergedCount = 0;
            try
            {
                if (!File.Exists(path)) { message = "找不到所选文件"; return false; }
                string json = File.ReadAllText(path, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                DriverPack pack = null;
                try { pack = ser.Deserialize<DriverPack>(json); }
                catch { pack = null; }
                bool hasMarker = json != null && json.IndexOf("PeripheralBatteryDriverPack", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!hasMarker || pack == null || pack.Profiles == null || !string.Equals(pack.Format, "PeripheralBatteryDriverPack", StringComparison.OrdinalIgnoreCase))
                {
                    message = "这不是有效的外设驱动信息包（文件标识不匹配）";
                    return false;
                }
                int merged = DeviceProfileStore.Shared.ImportProfiles(pack.Profiles);
                mergedCount = merged;
                bool macrosImported = false;
                if (!string.IsNullOrEmpty(pack.MacrosJson))
                {
                    try
                    {
                        string macrosPath = Path.Combine(AppPaths.DataDir, MacrosFileName);
                        if (!File.Exists(macrosPath))
                        {
                            Directory.CreateDirectory(AppPaths.DataDir);
                            File.WriteAllText(macrosPath, pack.MacrosJson, new UTF8Encoding(false));
                            macrosImported = true;
                        }
                    }
                    catch { }
                }
                message = "已导入并合并 " + merged + " 条设备与驱动适配资料" + (macrosImported ? "，并恢复了 GT 宏配置" : "") + "；本机已连接的设备会立即套用这些资料。";
                return true;
            }
            catch (Exception ex)
            {
                message = "导入失败：" + ex.Message;
                return false;
            }
        }

        // ───────────────────────── 清理设备数据 ─────────────────────────

        /// <summary>清理某台设备单独保存的本地配置（移除设备时自动调用），返回删除的文件数。</summary>
        public static int CleanDeviceData(string key, string deviceName)
        {
            int removed = 0;
            try
            {
                if (string.Equals(key, "huawei:gt", StringComparison.OrdinalIgnoreCase))
                {
                    string macrosPath = Path.Combine(AppPaths.DataDir, MacrosFileName);
                    if (File.Exists(macrosPath)) { File.Delete(macrosPath); removed++; }
                }
                // 设备级数据目录（如有）：data\device-data\<compact>.*
                string compact = DeviceProfileStore.CompactKey(deviceName ?? "");
                if (compact.Length >= 3)
                {
                    string dir = Path.Combine(AppPaths.DataDir, "device-data");
                    if (Directory.Exists(dir))
                    {
                        string[] files = Directory.GetFiles(dir);
                        for (int i = 0; i < files.Length; i++)
                        {
                            string fn = Path.GetFileName(files[i]).ToLowerInvariant();
                            if (fn.StartsWith(compact + ".", StringComparison.OrdinalIgnoreCase) || fn == compact + ".json")
                            {
                                try { File.Delete(files[i]); removed++; } catch { }
                            }
                        }
                    }
                }
            }
            catch { }
            return removed;
        }

        /// <summary>清理当前没有任何设备使用的缓存资料 / 无效设备数据文件，返回可读的清理结果。</summary>
        public static string CleanUnusedData(AppState state, out int removedItems)
        {
            removedItems = 0;
            StringBuilder sb = new StringBuilder();
            List<string> activeNames = new List<string>();
            bool hasGt = false;
            if (state != null)
            {
                List<DeviceState> snap = state.Snapshot();
                for (int i = 0; i < snap.Count; i++)
                {
                    activeNames.Add(snap[i].Name);
                    if (string.Equals(snap[i].Key, "huawei:gt", StringComparison.OrdinalIgnoreCase)) hasGt = true;
                }
            }
            List<string> pruned = DeviceProfileStore.Shared.PruneUnused(activeNames);
            if (pruned.Count > 0)
            {
                removedItems += pruned.Count;
                sb.Append("已清理 " + pruned.Count + " 条无用设备资料缓存");
                if (pruned.Count <= 4) sb.Append("（" + string.Join("、", pruned.ToArray()) + "）");
            }
            int files = 0;
            if (!hasGt)
            {
                try
                {
                    string macrosPath = Path.Combine(AppPaths.DataDir, MacrosFileName);
                    if (File.Exists(macrosPath)) { File.Delete(macrosPath); files++; }
                }
                catch { }
            }
            try
            {
                string dir = Path.Combine(AppPaths.DataDir, "device-data");
                if (Directory.Exists(dir))
                {
                    HashSet<string> activeCompact = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < activeNames.Count; i++)
                    {
                        string c = DeviceProfileStore.CompactKey(activeNames[i]);
                        if (c.Length >= 3) activeCompact.Add(c);
                    }
                    string[] fs = Directory.GetFiles(dir);
                    for (int i = 0; i < fs.Length; i++)
                    {
                        string fn = Path.GetFileName(fs[i]);
                        int dot = fn.IndexOf('.');
                        string prefix = dot > 0 ? fn.Substring(0, dot) : fn;
                        if (!activeCompact.Contains(prefix)) { try { File.Delete(fs[i]); files++; } catch { } }
                    }
                }
            }
            catch { }
            if (files > 0)
            {
                removedItems += files;
                if (sb.Length > 0) sb.Append("，");
                sb.Append("已清理 " + files + " 个无效设备数据文件");
            }
            if (sb.Length == 0) return "没有发现无用的设备数据，当前资料与设备列表一致。";
            return sb.ToString() + "；被清理的设备如果以后重新连接，会按软件流程重新获取资料与配置。";
        }

        // ───────────────────────── 联网检查驱动文件更新 ─────────────────────────

        public static void CheckUpdatesAsync(Action<DriverUpdateResult> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                DriverUpdateResult res = new DriverUpdateResult();
                res.CheckedUtc = DateTime.UtcNow.ToString("o");
                res.LocalVersion = CompatVersion;
                res.HeadsetLocal = GetHeadsetControlVersion();
                bool gotCompat = false;
                string err = "";
                try
                {
                    string json = Fetch("https://api.github.com/repos/yaoiyiXu/taskbar-wireless-battery-monitor/releases/latest", "PeripheralBattery/17");
                    Dictionary<string, object> root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
                    if (root != null)
                    {
                        res.LatestVersion = Str(root, "tag_name");
                        res.ReleaseUrl = Str(root, "html_url");
                        res.ReleaseName = Str(root, "name");
                        gotCompat = res.LatestVersion.Length > 0;
                    }
                }
                catch (Exception ex) { err = ex.Message; }

                bool gotHeadset = false;
                try
                {
                    string json2 = Fetch("https://api.github.com/repos/Sapd/HeadsetControl/releases/latest", "PeripheralBattery/17");
                    Dictionary<string, object> root2 = new JavaScriptSerializer().DeserializeObject(json2) as Dictionary<string, object>;
                    if (root2 != null)
                    {
                        res.HeadsetLatest = Str(root2, "tag_name");
                        res.HeadsetUrl = Str(root2, "html_url");
                        gotHeadset = res.HeadsetLatest.Length > 0;
                    }
                }
                catch { }

                res.Ok = gotCompat || gotHeadset;
                bool compatNewer = gotCompat && CompareVersions(res.LatestVersion, res.LocalVersion) > 0;
                bool headsetNewer = false;
                if (gotHeadset && res.HeadsetLocal.Length > 0)
                    headsetNewer = CompareVersions(res.HeadsetLatest, res.HeadsetLocal) > 0;
                res.UpToDate = res.Ok && !compatNewer && !headsetNewer;

                StringBuilder sb = new StringBuilder();
                if (!res.Ok)
                {
                    sb.Append("联网检查失败，请检查网络连接后重试");
                    if (err.Length > 0) sb.Append("（" + err + "）");
                }
                else
                {
                    if (gotCompat)
                    {
                        sb.Append("兼容引擎 WirelessBattery：本机 " + res.LocalVersion + "，线上最新 " + res.LatestVersion);
                        sb.Append(compatNewer ? "（有更新可用）" : "（已是最新）");
                    }
                    if (gotHeadset)
                    {
                        if (sb.Length > 0) sb.Append("；");
                        sb.Append("HeadsetControl：本机 " + (res.HeadsetLocal.Length > 0 ? res.HeadsetLocal : "未检测到版本") + "，线上最新 " + res.HeadsetLatest);
                        sb.Append(res.HeadsetLocal.Length == 0 ? "" : (headsetNewer ? "（有更新可用）" : "（已是最新）"));
                    }
                    sb.Append("。在线型号目录：" + OnlineDriverIndex.Shared.EntryCount + " 条。");
                }
                res.Message = sb.ToString();
                if (done != null) { try { done(res); } catch { } }
            });
        }

        private static string GetHeadsetControlVersion()
        {
            try
            {
                string exe = Path.Combine(Path.Combine(AppPaths.AssetDir, "CompatEngine"), "headsetcontrol.exe");
                if (!File.Exists(exe)) return "";
                ProcessStartInfo psi = new ProcessStartInfo(exe, "--version");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string outp = p.StandardOutput.ReadToEnd() + " " + p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(1500)) { try { p.Kill(); } catch { } }
                    Match m = Regex.Match(outp, "([0-9]+\\.[0-9]+(?:\\.[0-9]+)?)");
                    return m.Success ? ("v" + m.Groups[1].Value) : "";
                }
            }
            catch { return ""; }
        }

        private static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null) return Convert.ToString(v);
            return "";
        }

        private static string StripV(string v)
        {
            v = (v ?? "").Trim();
            if (v.StartsWith("v", StringComparison.OrdinalIgnoreCase)) v = v.Substring(1);
            return v;
        }

        private static int CompareVersions(string a, string b)
        {
            string x = StripV(a), y = StripV(b);
            if (x.Length == 0 && y.Length == 0) return 0;
            if (x.Length == 0) return -1;
            if (y.Length == 0) return 1;
            string xMain = x, yMain = y, xSuf = "", ySuf = "";
            int mx = x.IndexOf('-'), my = y.IndexOf('-');
            if (mx >= 0) { xMain = x.Substring(0, mx); xSuf = x.Substring(mx + 1); }
            if (my >= 0) { yMain = y.Substring(0, my); ySuf = y.Substring(my + 1); }
            string[] xp = xMain.Split('.'), yp = yMain.Split('.');
            int n = Math.Max(xp.Length, yp.Length);
            for (int i = 0; i < n; i++)
            {
                int xv = 0, yv = 0;
                if (i < xp.Length) int.TryParse(xp[i], out xv);
                if (i < yp.Length) int.TryParse(yp[i], out yv);
                if (xv != yv) return xv > yv ? 1 : -1;
            }
            return string.Compare(xSuf, ySuf, StringComparison.OrdinalIgnoreCase);
        }

        private static string Fetch(string url, string ua)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = ua;
            req.Accept = "application/vnd.github+json, application/json";
            req.Timeout = 9000;
            req.ReadWriteTimeout = 9000;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (WebResponse resp = req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (StreamReader r = new StreamReader(s, Encoding.UTF8, true))
                return r.ReadToEnd();
        }
    }
}