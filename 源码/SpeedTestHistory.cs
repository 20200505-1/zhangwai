using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    /// <summary>一条已保存的测速记录（汇总结果 + 当时的速度曲线采样点）。</summary>
    public sealed class SpeedTestRecord
    {
        public string Id = "";
        public string Time = "";
        public long UnixMs;
        public double DownloadMbps;
        public double UploadMbps;
        public bool UploadFailed;
        public double PingMs;
        public double JitterMs;
        public double MinPingMs;
        public double MaxPingMs;
        public double LossPercent;
        public string Server = "";
        public string NodeName = "";
        public string NodeLocation = "";
        public string NodeOper = "";
        public string NodeIp = "";
        public int NodePort;
        public bool NodeAuto = true;
        public string Grade = "";
        public string Advice = "";
        public string UploadNote = "";
        public string NetworkName = "";
        // 每个采样点为 [秒, Mbps]；缺失时仍可查看汇总结果，只是不能还原当时曲线。
        public List<double[]> DownCurve = new List<double[]>();
        public List<double[]> UpCurve = new List<double[]>();

        [ScriptIgnore]
        public string ShortTime
        {
            get
            {
                if (string.IsNullOrEmpty(Time)) return "--";
                if (Time.Length >= 16) return Time.Substring(5, 11);
                return Time;
            }
        }

        [ScriptIgnore]
        public string FullTimeText { get { return string.IsNullOrEmpty(Time) ? "--" : Time; } }
    }

    /// <summary>历史记录总览（历史面板顶部的四张统计卡）。</summary>
    public sealed class SpeedHistoryOverview
    {
        public int Count;
        public int RecentCount;
        public double RecentAvgDownload;
        public double RecentAvgUpload;
        public double RecentAvgPing;
        public double BestDownload;
        public string BestTime = "";
    }

    /// <summary>对某一条历史记录的当时表现分析。</summary>
    public sealed class SpeedHistoryAnalysis
    {
        public int Total;
        public int Rank;
        public int RecentCount;
        public double RecentAvgDownload;
        public string Headline = "";
        public string ComparePrevText = "";
        public string CompareRecentText = "";
        public string StabilityText = "";
    }

    /// <summary>
    /// 测速历史存储：AES-256-CBC + HMAC-SHA256 加密（复用 SpeedTestSecurity），
    /// 最多保留最近 200 条；每条只保存汇总指标、节点/网络信息和压缩采样点，不保存截图。
    /// </summary>
    public static class SpeedTestHistory
    {
        public const int MaxRecords = 200;
        private const int MaxCurvePoints = 48;
        private static readonly object Gate = new object();
        private static readonly JavaScriptSerializer Json = CreateJson();
        private static List<SpeedTestRecord> _cache;
        private static bool _cacheLoaded;

        private static JavaScriptSerializer CreateJson()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = 8 * 1024 * 1024;
            return s;
        }

        public static string HistoryPath
        {
            get
            {
                try { return Path.Combine(AppPaths.DataDir, "speed-history.json"); }
                catch { return Path.Combine(Path.GetTempPath(), "speed-history.json"); }
            }
        }

        private static long ToUnixMs(DateTime dt)
        {
            DateTime utc = dt.Kind == DateTimeKind.Utc ? dt : dt.ToUniversalTime();
            return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        private static List<double[]> CopyCurve(IList<double[]> src)
        {
            List<double[]> dst = new List<double[]>();
            if (src == null || src.Count == 0) return dst;
            List<double[]> valid = new List<double[]>();
            for (int i = 0; i < src.Count; i++)
            {
                double[] p = src[i];
                if (p == null || p.Length < 2) continue;
                double t = p[0], m = p[1];
                if (double.IsNaN(t) || double.IsInfinity(t) || t < 0 || t > 60) continue;
                if (double.IsNaN(m) || double.IsInfinity(m) || m < 0 || m > 100000) continue;
                valid.Add(new double[] { t, m });
            }
            if (valid.Count <= MaxCurvePoints)
            {
                for (int i = 0; i < valid.Count; i++)
                    dst.Add(new double[] { Math.Round(valid[i][0], 2), Math.Round(valid[i][1], 2) });
                return dst;
            }
            // 均匀降采样并保留首尾点：历史缩略曲线最多 48 个采样点，单条记录约 2–4 KB
            for (int i = 0; i < MaxCurvePoints; i++)
            {
                int idx = (int)Math.Round((double)i * (valid.Count - 1) / (MaxCurvePoints - 1));
                if (idx < 0) idx = 0;
                if (idx >= valid.Count) idx = valid.Count - 1;
                dst.Add(new double[] { Math.Round(valid[idx][0], 2), Math.Round(valid[idx][1], 2) });
            }
            return dst;
        }

        private static void SanitizeList(List<SpeedTestRecord> list)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                SpeedTestRecord r = list[i];
                if (r == null) continue;
                if (r.Id == null) r.Id = "";
                if (r.Time == null) r.Time = "";
                if (r.Server == null) r.Server = "";
                if (r.NodeName == null) r.NodeName = "";
                if (r.NodeLocation == null) r.NodeLocation = "";
                if (r.NodeOper == null) r.NodeOper = "";
                if (r.NodeIp == null) r.NodeIp = "";
                if (r.Grade == null) r.Grade = "";
                if (r.Advice == null) r.Advice = "";
                if (r.UploadNote == null) r.UploadNote = "";
                if (r.NetworkName == null) r.NetworkName = "";
                r.DownCurve = CopyCurve(r.DownCurve);
                r.UpCurve = CopyCurve(r.UpCurve);
            }
        }

        private static List<SpeedTestRecord> LoadAllUnlocked()
        {
            if (_cacheLoaded) return _cache != null ? new List<SpeedTestRecord>(_cache) : new List<SpeedTestRecord>();
            List<SpeedTestRecord> list = null;
            try
            {
                string path = HistoryPath;
                if (File.Exists(path))
                {
                    // false：历史文件必须是本机加密格式，明文注入会被拒绝
                    string plain = SpeedTestSecurity.ReadFile(path, false);
                    if (!string.IsNullOrEmpty(plain)) list = Json.Deserialize<List<SpeedTestRecord>>(plain);
                }
            }
            catch { list = null; }
            List<SpeedTestRecord> clean = new List<SpeedTestRecord>();
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++) if (list[i] != null) clean.Add(list[i]);
                clean.Sort(delegate(SpeedTestRecord a, SpeedTestRecord b) { return b.UnixMs.CompareTo(a.UnixMs); });
                if (clean.Count > MaxRecords) clean.RemoveRange(MaxRecords, clean.Count - MaxRecords);
                SanitizeList(clean);
            }
            _cache = clean;
            _cacheLoaded = true;
            return new List<SpeedTestRecord>(clean);
        }

        private static bool SaveAllUnlocked(List<SpeedTestRecord> list)
        {
            try
            {
                if (list == null) list = new List<SpeedTestRecord>();
                if (list.Count > MaxRecords) list.RemoveRange(MaxRecords, list.Count - MaxRecords);
                string plain = Json.Serialize(list);
                if (!SpeedTestSecurity.WriteFile(HistoryPath, plain)) return false;
                _cache = new List<SpeedTestRecord>(list);
                _cacheLoaded = true;
                return true;
            }
            catch { return false; }
        }

        public static List<SpeedTestRecord> LoadAll()
        {
            lock (Gate) { return LoadAllUnlocked(); }
        }

        public static int Count()
        {
            lock (Gate)
            {
                if (!_cacheLoaded) LoadAllUnlocked();
                return _cache != null ? _cache.Count : 0;
            }
        }

        public static bool Add(SpeedTestResult result, IList<double[]> downCurve, IList<double[]> upCurve)
        {
            if (result == null) return false;
            lock (Gate)
            {
                List<SpeedTestRecord> list = LoadAllUnlocked();
                SpeedTestRecord r = new SpeedTestRecord();
                r.Id = Guid.NewGuid().ToString("N");
                r.Time = result.FinishedAt.ToString("yyyy-MM-dd HH:mm:ss");
                r.UnixMs = ToUnixMs(result.FinishedAt);
                r.DownloadMbps = Math.Max(0, result.DownloadMbps);
                r.UploadMbps = Math.Max(0, result.UploadMbps);
                r.UploadFailed = result.UploadFailed;
                r.PingMs = Math.Max(0, result.PingMs);
                r.JitterMs = Math.Max(0, result.JitterMs);
                r.MinPingMs = Math.Max(0, result.MinPingMs);
                r.MaxPingMs = Math.Max(0, result.MaxPingMs);
                r.LossPercent = Math.Max(0, result.LossPercent);
                r.Server = result.Server ?? "";
                r.NodeName = result.NodeName ?? "";
                r.NodeLocation = result.NodeLocation ?? "";
                r.NodeOper = result.NodeOper ?? "";
                r.NodeIp = result.NodeIp ?? "";
                r.NodePort = result.NodePort;
                r.NodeAuto = result.NodeAuto;
                r.Grade = result.Grade ?? "";
                r.Advice = result.Advice ?? "";
                r.UploadNote = result.UploadNote ?? "";
                r.NetworkName = result.NetworkName ?? "";
                r.DownCurve = CopyCurve(downCurve);
                r.UpCurve = result.UploadFailed ? new List<double[]>() : CopyCurve(upCurve);
                list.Insert(0, r);
                if (list.Count > MaxRecords) list.RemoveRange(MaxRecords, list.Count - MaxRecords);
                return SaveAllUnlocked(list);
            }
        }

        public static bool DeleteAt(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            lock (Gate)
            {
                List<SpeedTestRecord> list = LoadAllUnlocked();
                int removed = list.RemoveAll(delegate(SpeedTestRecord r) { return r != null && string.Equals(r.Id, id, StringComparison.Ordinal); });
                if (removed <= 0) return false;
                return SaveAllUnlocked(list);
            }
        }

        public static SpeedHistoryOverview BuildOverview(List<SpeedTestRecord> all)
        {
            SpeedHistoryOverview o = new SpeedHistoryOverview();
            if (all == null || all.Count == 0) return o;
            o.Count = all.Count;
            int recent = Math.Min(10, all.Count);
            o.RecentCount = recent;
            double dlSum = 0, upSum = 0, upN = 0, pingSum = 0, pingN = 0;
            double best = -1;
            for (int i = 0; i < recent; i++)
            {
                SpeedTestRecord r = all[i];
                if (r == null) continue;
                dlSum += Math.Max(0, r.DownloadMbps);
                if (!r.UploadFailed && r.UploadMbps > 0) { upSum += r.UploadMbps; upN++; }
                if (r.PingMs > 0) { pingSum += r.PingMs; pingN++; }
            }
            o.RecentAvgDownload = dlSum / recent;
            o.RecentAvgUpload = upN > 0 ? upSum / upN : 0;
            o.RecentAvgPing = pingN > 0 ? pingSum / pingN : 0;
            for (int i = 0; i < all.Count; i++)
            {
                SpeedTestRecord r = all[i];
                if (r == null) continue;
                if (r.DownloadMbps > best) { best = r.DownloadMbps; o.BestTime = r.ShortTime; }
            }
            o.BestDownload = best > 0 ? best : 0;
            return o;
        }

        public static SpeedHistoryAnalysis Analyze(SpeedTestRecord rec, List<SpeedTestRecord> all)
        {
            SpeedHistoryAnalysis a = new SpeedHistoryAnalysis();
            if (rec == null) return a;
            int total = all != null ? all.Count : 0;
            a.Total = total;
            if (total == 0) total = 1;
            int rank = 1;
            for (int i = 0; i < (all != null ? all.Count : 0); i++)
            {
                SpeedTestRecord r = all[i];
                if (r != null && r.DownloadMbps > rec.DownloadMbps + 0.0001) rank++;
            }
            a.Rank = rank;

            int idx = -1;
            if (all != null)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    if (ReferenceEquals(all[i], rec) || (!string.IsNullOrEmpty(rec.Id) && all[i] != null && all[i].Id == rec.Id)) { idx = i; break; }
                }
            }
            SpeedTestRecord prev = (idx >= 0 && idx + 1 < all.Count) ? all[idx + 1] : null;
            if (prev != null)
            {
                double diff = rec.DownloadMbps - prev.DownloadMbps;
                if (Math.Abs(diff) < 0.05)
                    a.ComparePrevText = "与上次下载基本持平";
                else if (prev.DownloadMbps <= 0.0001)
                    a.ComparePrevText = "上次下载数据不可用，本次 " + FormatMbps(rec.DownloadMbps) + " Mbps";
                else
                {
                    double pct = diff / prev.DownloadMbps * 100.0;
                    a.ComparePrevText = "较上次下载 " + (pct >= 0 ? "+" : "") + pct.ToString("0.0") + "%（" + (diff >= 0 ? "+" : "") + diff.ToString("0.0") + " Mbps）";
                }
            }
            else
            {
                a.ComparePrevText = "这是目前最早的一条记录，暂无更早结果可对比";
            }

            // 最近 10 条（不含当前）作为对照
            double sum = 0; int n = 0;
            if (all != null)
            {
                for (int i = 0; i < all.Count && n < 10; i++)
                {
                    SpeedTestRecord r = all[i];
                    if (r == null) continue;
                    if (ReferenceEquals(r, rec) || (!string.IsNullOrEmpty(rec.Id) && r.Id == rec.Id)) continue;
                    sum += Math.Max(0, r.DownloadMbps); n++;
                }
            }
            a.RecentCount = n;
            if (n > 0)
            {
                double avg = sum / n;
                a.RecentAvgDownload = avg;
                if (avg > 0.0001)
                {
                    double pct = (rec.DownloadMbps - avg) / avg * 100.0;
                    if (Math.Abs(pct) < 2.0)
                        a.CompareRecentText = "与最近 " + n + " 次均值接近（" + FormatMbps(avg) + " Mbps）";
                    else
                        a.CompareRecentText = (pct > 0 ? "高于" : "低于") + "最近 " + n + " 次均值 " + Math.Abs(pct).ToString("0.0") + "%";
                }
                else a.CompareRecentText = "最近记录下载均值暂不可用";
            }
            else
            {
                a.CompareRecentText = "暂无其他记录可对比，继续测速后可看趋势";
            }

            // 曲线稳定性：优先使用当时保存的下载曲线；没有曲线时退回抖动/丢包描述
            a.StabilityText = BuildStabilityText(rec);

            if (total <= 1)
                a.Headline = "首条测速记录已保存 · 当时下载 " + FormatMbps(rec.DownloadMbps) + " Mbps";
            else
            {
                string rankPart = rank == 1 ? ("下载排名第 1 / " + total) : ("下载排名第 " + rank + " / " + total);
                string prevPart = "";
                if (prev != null)
                {
                    double diff = rec.DownloadMbps - prev.DownloadMbps;
                    if (Math.Abs(diff) < 0.05) prevPart = " · 与上次持平";
                    else if (prev.DownloadMbps > 0.0001)
                    {
                        double pct = diff / prev.DownloadMbps * 100.0;
                        prevPart = " · 较上次 " + (pct >= 0 ? "+" : "") + pct.ToString("0.0") + "%";
                    }
                }
                a.Headline = rankPart + prevPart;
            }
            return a;
        }

        private static string FormatMbps(double v)
        {
            if (v <= 0.0001) return "0";
            if (v >= 100) return v.ToString("0.0");
            return v.ToString("0.00");
        }

        private static string BuildStabilityText(SpeedTestRecord rec)
        {
            string loss = rec.LossPercent > 0.05 ? "；丢包率 " + rec.LossPercent.ToString("0.0") + "%" : "；丢包率 0%";
            List<double[]> curve = rec.DownCurve;
            if (curve != null && curve.Count >= 4)
            {
                // 排除开始阶段约 1 秒的爬升过程，用稳定段评估下载波动，避免把正常爬升误判成“波动大”
                double maxT = 0;
                for (int i = 0; i < curve.Count; i++)
                    if (curve[i] != null && curve[i].Length >= 2) maxT = Math.Max(maxT, curve[i][0]);
                double tMin = maxT >= 2.5 ? 1.0 : 0.0;
                for (int pass = 0; pass < 2; pass++)
                {
                    double sum = 0; int n = 0;
                    for (int i = 0; i < curve.Count; i++)
                    {
                        if (curve[i] == null || curve[i].Length < 2) continue;
                        if (curve[i][0] < tMin) continue;
                        sum += Math.Max(0, curve[i][1]); n++;
                    }
                    if (n >= 4 && sum > 0.1)
                    {
                        double mean = sum / n;
                        double var = 0;
                        for (int i = 0; i < curve.Count; i++)
                        {
                            if (curve[i] == null || curve[i].Length < 2) continue;
                            if (curve[i][0] < tMin) continue;
                            double d = Math.Max(0, curve[i][1]) - mean;
                            var += d * d;
                        }
                        var /= n;
                        double cv = Math.Sqrt(var) / mean;
                        string level;
                        if (cv < 0.06) level = "稳定";
                        else if (cv < 0.16) level = "较平稳";
                        else if (cv < 0.32) level = "有明显波动";
                        else level = "波动较大";
                        return "下载过程" + level + "（波动 " + (cv * 100.0).ToString("0") + "%）" + loss;
                    }
                    tMin = 0.0; // 样本不足时退回整条曲线
                }
            }
            return "未保存曲线采样；抖动 " + rec.JitterMs.ToString("0.0") + " ms" + loss;
        }
    }
}
