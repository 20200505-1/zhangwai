using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Threading;

namespace PeripheralBattery
{
    /// <summary>
    /// 掌外测速引擎的测速网（SpeedTest.cn）多节点分支（独立 C# 实现）：
    ///   · 作为信通院官方节点不可用时的第二节点源，不调用任何外部进程或其他软件；
    ///   · 三步选优：加密接口拉取节点池 + 并发 /hello 延迟探测 → 低延迟 4 候选 1 秒下载预筛 →
    ///     按「预筛 Mbps / (1 + 延迟秒数)」综合打分排序；
    ///   · 完整测速：1 次预热 + 8 次 HTTP 首包延迟采样；8 路并发下载 / 4 路并发流式上传，
    ///     2 秒预热 + 8 秒稳态窗口；首选节点失败自动切换后续备选节点（最多 3 个）。
    /// </summary>
    public sealed partial class NetworkSpeedTestEngine
    {
        private const int SpeedTestCnDownloadSizeMB = 25;
        private const int SpeedTestCnUploadRequestBytes = 4 * 1024 * 1024;
        private const int SpeedTestCnMicroDurationMs = 1000;
        private const int SpeedTestCnMicroStreams = 2;

        private volatile HttpTransfer _currentHttpTransfer;

        private sealed class HttpTransfer
        {
            public long[] Counts;
            private readonly object _lock = new object();
            private readonly List<HttpWebRequest> _requests = new List<HttpWebRequest>();
            private volatile bool _stop;
            private volatile string _error = "";

            public HttpTransfer(int n)
            {
                Counts = new long[n];
            }

            public bool Stopped { get { return _stop; } }
            public bool Failed { get { return _error.Length > 0; } }
            public string Error { get { return _error; } }

            public long Total()
            {
                long s = 0;
                for (int i = 0; i < Counts.Length; i++) s += Interlocked.Read(ref Counts[i]);
                return s;
            }

            public bool Register(HttpWebRequest req)
            {
                lock (_lock)
                {
                    if (_stop)
                    {
                        try { req.Abort(); } catch { }
                        return false;
                    }
                    _requests.Add(req);
                    return true;
                }
            }

            public void Unregister(HttpWebRequest req)
            {
                if (req == null) return;
                lock (_lock) { _requests.Remove(req); }
            }

            public void Fail(string error)
            {
                if (_error.Length == 0) _error = string.IsNullOrEmpty(error) ? "测速网节点连接失败" : error;
                Shutdown();
            }

            public void Shutdown()
            {
                HttpWebRequest[] arr;
                lock (_lock)
                {
                    if (_stop) return;
                    _stop = true;
                    arr = _requests.ToArray();
                    _requests.Clear();
                }
                for (int i = 0; i < arr.Length; i++)
                {
                    try { arr[i].Abort(); } catch { }
                }
            }
        }

        private sealed class CnChoice
        {
            public CaictNode Node;
            public double RttMs;
            public double PreMbps;
            public double Score;
        }

        private static CaictNodeSelection CloneSelection(CaictNodeSelection source)
        {
            CaictNodeSelection sel = new CaictNodeSelection();
            if (source == null) return sel;
            if (source.Candidates != null)
            {
                for (int i = 0; i < source.Candidates.Count; i++)
                {
                    if (source.Candidates[i] != null) sel.Candidates.Add(source.Candidates[i].Clone());
                }
            }
            sel.Ip = source.Ip;
            sel.Province = source.Province;
            sel.City = source.City;
            sel.Oper = source.Oper;
            sel.Source = source.Source;
            sel.Note = source.Note;
            sel.FromOfficialMatch = source.FromOfficialMatch;
            sel.ProbedAt = source.ProbedAt;
            return sel;
        }

        private static bool IsPreRankedCnSelection(CaictNodeSelection sel)
        {
            if (sel == null) return false;
            return !string.IsNullOrEmpty(sel.Note) && sel.Note.IndexOf("预筛", StringComparison.Ordinal) >= 0;
        }

        private static void PrepareSpeedTestCnNode(CaictNode node)
        {
            try
            {
                if (ServicePointManager.DefaultConnectionLimit < 64) ServicePointManager.DefaultConnectionLimit = 64;
            }
            catch { }
            try { ServicePointManager.Expect100Continue = false; } catch { }
            try
            {
                string[] urls = new string[] { node.PingUrl, node.DownloadUrl, node.UploadUrl };
                for (int i = 0; i < urls.Length; i++)
                {
                    Uri uri;
                    if (string.IsNullOrEmpty(urls[i]) || !Uri.TryCreate(urls[i], UriKind.Absolute, out uri)) continue;
                    try
                    {
                        ServicePoint sp = ServicePointManager.FindServicePoint(uri);
                        if (sp != null)
                        {
                            sp.ConnectionLimit = 64;
                            sp.Expect100Continue = false;
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static string AppendQuery(string baseUrl, string query)
        {
            if (string.IsNullOrEmpty(baseUrl)) return baseUrl;
            return baseUrl + (baseUrl.IndexOf('?') >= 0 ? "&" : "?") + query;
        }

        // ------------------------------------------------------------------ 下载 / 上传工作线程

        private void SpeedTestCnDownloadWorker(HttpTransfer tr, int idx, CaictNode node, long seed, bool failFast)
        {
            int fails = 0;
            int seq = 0;
            byte[] buf = new byte[128 * 1024];
            while (!tr.Stopped && !_cancel && !_phaseStop)
            {
                seq++;
                string url = AppendQuery(node.DownloadUrl,
                    "size=" + SpeedTestCnDownloadSizeMB.ToString(CultureInfo.InvariantCulture)
                    + "&r=" + seed.ToString(CultureInfo.InvariantCulture) + "-" + seq.ToString(CultureInfo.InvariantCulture));
                HttpWebRequest req = null;
                try
                {
                    req = SpeedTestCnCatalog.CreateNodeRequest(url, "GET", 6000, true);
                    req.ReadWriteTimeout = 5000;
                    if (!tr.Register(req)) break;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    {
                        int code = (int)resp.StatusCode;
                        if (code < 200 || code >= 300) throw new Exception("HTTP " + code);
                        fails = 0;
                        using (Stream s = resp.GetResponseStream())
                        {
                            if (s != null)
                            {
                                while (!tr.Stopped && !_cancel && !_phaseStop)
                                {
                                    int n;
                                    try { n = s.Read(buf, 0, buf.Length); }
                                    catch { break; }
                                    if (n <= 0) break;
                                    Interlocked.Add(ref tr.Counts[idx], n);
                                }
                            }
                        }
                    }
                }
                catch
                {
                    if (tr.Stopped || _cancel || _phaseStop) break;
                    fails++;
                    if (failFast && fails >= 3)
                    {
                        tr.Fail("测速网下载节点连接失败");
                        break;
                    }
                    Thread.Sleep(120);
                }
                finally
                {
                    if (req != null) tr.Unregister(req);
                }
            }
        }

        private void SpeedTestCnUploadWorker(HttpTransfer tr, int idx, CaictNode node, long seed)
        {
            int fails = 0;
            int seq = 0;
            byte[] block = UploadBlock();
            while (!tr.Stopped && !_cancel && !_phaseStop)
            {
                seq++;
                string url = AppendQuery(node.UploadUrl,
                    "r=" + seed.ToString(CultureInfo.InvariantCulture) + "-" + seq.ToString(CultureInfo.InvariantCulture));
                HttpWebRequest req = null;
                try
                {
                    req = SpeedTestCnCatalog.CreateNodeRequest(url, "POST", 8000, true);
                    req.ContentType = "application/octet-stream";
                    req.ContentLength = SpeedTestCnUploadRequestBytes;
                    req.AllowWriteStreamBuffering = false;
                    req.SendChunked = false;
                    try { req.ServicePoint.Expect100Continue = false; } catch { }
                    if (!tr.Register(req)) break;
                    int remaining = SpeedTestCnUploadRequestBytes;
                    using (Stream s = req.GetRequestStream())
                    {
                        while (remaining > 0 && !tr.Stopped && !_cancel && !_phaseStop)
                        {
                            int take = Math.Min(block.Length, remaining);
                            s.Write(block, 0, take);
                            remaining -= take;
                            Interlocked.Add(ref tr.Counts[idx], take);
                        }
                    }
                    if (tr.Stopped || _cancel || _phaseStop) { try { req.Abort(); } catch { } break; }
                    if (remaining > 0) { try { req.Abort(); } catch { } break; }
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    {
                        int code = (int)resp.StatusCode;
                        if (code < 200 || code >= 300) throw new Exception("HTTP " + code);
                        using (Stream s = resp.GetResponseStream())
                        {
                            if (s != null)
                            {
                                byte[] tmp = new byte[2048];
                                try { s.Read(tmp, 0, tmp.Length); } catch { }
                            }
                        }
                    }
                    fails = 0;
                }
                catch
                {
                    if (tr.Stopped || _cancel || _phaseStop) break;
                    fails++;
                    if (fails >= 3)
                    {
                        tr.Fail("测速网上传节点连接失败");
                        break;
                    }
                    Thread.Sleep(120);
                }
                finally
                {
                    if (req != null) tr.Unregister(req);
                }
            }
        }

        // ------------------------------------------------------------------ 1 秒下载预筛

        private double RunSpeedTestCnMicroDownload(CaictNode node)
        {
            if (node == null || string.IsNullOrEmpty(node.DownloadUrl)) return 0;
            PrepareSpeedTestCnNode(node);
            _phaseStop = false;
            HttpTransfer tr = new HttpTransfer(SpeedTestCnMicroStreams);
            _currentHttpTransfer = tr;
            try
            {
                long seed = DateTime.UtcNow.Ticks;
                for (int i = 0; i < SpeedTestCnMicroStreams; i++)
                {
                    int idx = i;
                    Thread th = new Thread(delegate()
                    {
                        try { SpeedTestCnDownloadWorker(tr, idx, node, seed + idx * 7919, false); }
                        catch { }
                    });
                    th.IsBackground = true;
                    th.Start();
                }
                Stopwatch sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < SpeedTestCnMicroDurationMs && !_cancel)
                    Thread.Sleep(25);
                sw.Stop();
                tr.Shutdown();
                Thread.Sleep(60);
                if (_cancel) return 0;
                long total = tr.Total();
                if (total <= 0) return 0;
                double sec = Math.Max(sw.Elapsed.TotalSeconds, 0.2);
                return total * 8.0 / 1e6 / sec;
            }
            catch { return 0; }
            finally
            {
                if (ReferenceEquals(_currentHttpTransfer, tr)) _currentHttpTransfer = null;
                tr.Shutdown();
            }
        }

        // ------------------------------------------------------------------ 候选预筛与综合排序

        private CaictNodeSelection RankSpeedTestCnCandidates(CaictNodeSelection source, Action<SpeedTestSnapshot> cb)
        {
            CaictNodeSelection sel = CloneSelection(source);
            if (sel.Candidates.Count == 0) return sel;
            if (!IsPreRankedCnSelection(sel))
            {
                int shortlist = Math.Min(SpeedTestCnCatalog.ShortlistSize, sel.Candidates.Count);
                List<CnChoice> tested = new List<CnChoice>();
                HashSet<string> testedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < shortlist; i++)
                {
                    if (_cancel) return sel;
                    CaictNode cand = sel.Candidates[i];
                    cand.PreScreenMbps = 0;
                    Emit(cb, "selecting", "正在对低延迟节点做 1 秒下载预筛（" + (i + 1) + "/" + shortlist + "）…",
                        0, 0, 0, 0, 0, 3.5 + 1.5 * i / Math.Max(1, shortlist));
                    double mbps = RunSpeedTestCnMicroDownload(cand);
                    if (_cancel) return sel;
                    if (mbps > 0 && !double.IsNaN(mbps) && !double.IsInfinity(mbps))
                    {
                        cand.PreScreenMbps = mbps;
                        double rtt = cand.PingMs > 0 ? cand.PingMs : (cand.HttpPingMs > 0 ? cand.HttpPingMs : 1);
                        CnChoice ch = new CnChoice();
                        ch.Node = cand;
                        ch.RttMs = rtt;
                        ch.PreMbps = mbps;
                        ch.Score = mbps / (1.0 + rtt / 1000.0);
                        tested.Add(ch);
                        testedKeys.Add(cand.Key);
                    }
                }
                if (tested.Count > 0)
                {
                    tested.Sort(delegate(CnChoice a, CnChoice b)
                    {
                        if (Math.Abs(a.Score - b.Score) > 0.001) return b.Score.CompareTo(a.Score);
                        return a.RttMs.CompareTo(b.RttMs);
                    });
                    List<CaictNode> ranked = new List<CaictNode>();
                    for (int i = 0; i < tested.Count; i++) ranked.Add(tested[i].Node);
                    for (int i = 0; i < sel.Candidates.Count; i++)
                    {
                        CaictNode n = sel.Candidates[i];
                        if (testedKeys.Contains(n.Key)) continue;
                        n.PreScreenMbps = 0;
                        ranked.Add(n);
                    }
                    sel.Candidates = ranked;
                }
                sel.Note = "测速网多节点 · 延迟探测 + 1 秒下载预筛";
                sel.ProbedAt = DateTime.Now;
            }
            CaictNode best = sel.Best;
            if (best != null)
            {
                string msg = "已自动选择测速网节点：" + best.DisplayName;
                if (best.PreScreenMbps > 0)
                    msg += "（预筛 " + best.PreScreenMbps.ToString("0.0", CultureInfo.InvariantCulture) + " Mbps，响应 " + best.PingMs + " ms）";
                else
                    msg += "（响应 " + best.PingMs + " ms）";
                Emit(cb, "selecting", msg, 0, 0, 0, 0, 0, 5.6);
            }
            return sel;
        }

        // ------------------------------------------------------------------ 延迟采样

        private void MeasureSpeedTestCnLatency(CaictNode node, Action<SpeedTestSnapshot> cb,
            out double ping, out double jitter, out double minPing, out double maxPing, out double loss)
        {
            ping = jitter = minPing = maxPing = loss = 0;
            // 1 次预热（复用连接），随后 8 次 GET /hello 首包采样
            try { SpeedTestCnCatalog.ProbeHelloMs(node, 1500, true); } catch { }
            List<double> vals = new List<double>();
            int fails = 0;
            for (int i = 0; i < LatencySamples && !_cancel; i++)
            {
                int ms = SpeedTestCnCatalog.ProbeHelloMs(node, 1500, true);
                if (ms > 0 && ms < 5000) vals.Add(ms); else fails++;
                double cur = Avg(vals);
                Emit(cb, "latency", "正在测量 HTTP 首包延迟…（" + (i + 1) + "/" + LatencySamples + "）",
                    0, 0, 0, cur, 0, 6.0 + 6.0 * (i + 1) / LatencySamples);
                if (i + 1 < LatencySamples && !_cancel) Thread.Sleep(35);
            }
            if (_cancel) return;
            loss = fails * 100.0 / LatencySamples;
            if (vals.Count == 0) throw new Exception("测速网节点 HTTP 无响应，请检查网络或稍后重试");
            double sum = 0, min = double.MaxValue, max = 0;
            for (int i = 0; i < vals.Count; i++)
            {
                sum += vals[i];
                if (vals[i] < min) min = vals[i];
                if (vals[i] > max) max = vals[i];
            }
            ping = sum / vals.Count;
            minPing = min;
            maxPing = max;
            double jsum = 0;
            int jn = 0;
            for (int i = 1; i < vals.Count; i++) { jsum += Math.Abs(vals[i] - vals[i - 1]); jn++; }
            jitter = jn > 0 ? jsum / jn : 0;
            Emit(cb, "latency", "延迟测试完成", 0, 0, 0, ping, jitter, 12.0);
        }

        // ------------------------------------------------------------------ 上下行稳态传输

        private double RunSpeedTestCnTransfer(bool upload, CaictNode node, Action<SpeedTestSnapshot> cb,
            double ping, double jitter, double progFrom, double progTo, string status, double keepDownload)
        {
            _phaseStop = false;
            HttpTransfer tr = new HttpTransfer(upload ? UploadConnections : DownloadConnections);
            _currentHttpTransfer = tr;
            try
            {
                long seed = DateTime.UtcNow.Ticks;
                int nThreads = upload ? UploadConnections : DownloadConnections;
                for (int i = 0; i < nThreads; i++)
                {
                    int idx = i;
                    Thread th = new Thread(delegate()
                    {
                        try
                        {
                            if (upload) SpeedTestCnUploadWorker(tr, idx, node, seed + idx * 7919);
                            else SpeedTestCnDownloadWorker(tr, idx, node, seed + idx * 7919, true);
                        }
                        catch { }
                    });
                    th.IsBackground = true;
                    th.Start();
                }

                Stopwatch sw = Stopwatch.StartNew();
                List<long> ht = new List<long>();
                List<long> hb = new List<long>();
                ht.Add(0);
                hb.Add(0);
                long steadyStartT = -1, steadyStartB = 0, steadyEndT = 0, steadyEndB = 0;
                long totalMs = WarmupMs + MeasureMs;
                long nextSample = 250;
                double lastInst = 0;
                while (!_cancel && !tr.Failed)
                {
                    long now = sw.ElapsedMilliseconds;
                    long wait = nextSample - now;
                    if (wait > 0)
                    {
                        if (wait > 25) wait = 25;
                        Thread.Sleep((int)wait);
                        continue;
                    }
                    long t = sw.ElapsedMilliseconds;
                    nextSample += 250;
                    long total = tr.Total();
                    ht.Add(t);
                    hb.Add(total);
                    long cutoff = t - 1000;
                    int j = 0;
                    while (j + 1 < ht.Count && ht[j + 1] <= cutoff) j++;
                    long dt = t - ht[j];
                    long db = total - hb[j];
                    double inst;
                    if (dt >= 120)
                    {
                        double span = Math.Max(dt, 200) / 1000.0;
                        inst = db * 8.0 / span / 1e6;
                    }
                    else if (t > 0)
                    {
                        inst = total * 8.0 / (t / 1000.0) / 1e6;
                    }
                    else inst = 0;
                    if (inst < 0) inst = 0;
                    lastInst = inst;
                    bool preheat = t < WarmupMs;
                    if (!preheat)
                    {
                        if (steadyStartT < 0) { steadyStartT = t; steadyStartB = total; }
                        steadyEndT = t;
                        steadyEndB = total;
                    }
                    double frac = Math.Min(1.0, (double)t / totalMs);
                    double prog = progFrom + (progTo - progFrom) * frac;
                    Emit(cb, upload ? "upload" : "download", status + (preheat ? "（预热中）  " : "  ") + inst.ToString("0.0") + " Mbps",
                        inst, upload ? keepDownload : inst, upload ? inst : 0, ping, jitter, prog);
                    if (t >= totalMs) break;
                }
                if (_cancel)
                {
                    tr.Shutdown();
                    return 0;
                }
                if (tr.Failed)
                {
                    string err = tr.Error;
                    tr.Shutdown();
                    throw new Exception(string.IsNullOrEmpty(err) ? "测速网传输失败" : err);
                }
                long steadyT = steadyEndT - steadyStartT;
                long steadyB = steadyEndB - steadyStartB;
                tr.Shutdown();
                Thread.Sleep(80);
                if (steadyStartT < 0 || steadyT <= 0)
                    throw new Exception(upload ? "上传测速没有收到有效数据" : "下载测速没有收到有效数据");
                double finalMbps = steadyB * 8.0 / 1e6 / (steadyT / 1000.0);
                if (finalMbps <= 0.0001) finalMbps = lastInst;
                if (finalMbps <= 0.0001)
                    throw new Exception(upload ? "上传测速没有收到有效数据" : "下载测速没有收到有效数据");
                Emit(cb, upload ? "upload" : "download", upload ? "上传测试完成" : "下载测试完成", finalMbps,
                    upload ? keepDownload : finalMbps, upload ? finalMbps : 0, ping, jitter, progTo);
                return finalMbps;
            }
            finally
            {
                if (ReferenceEquals(_currentHttpTransfer, tr)) _currentHttpTransfer = null;
                tr.Shutdown();
            }
        }

        // ------------------------------------------------------------------ 测速网完整流程

        /// <summary>
        /// 执行测速网多节点测速。手动偏好直接测指定节点；自动模式复用 90 秒内已预筛的选点，
        /// 否则重新拉取节点池、探测延迟、预筛并综合排序；首选试速失败自动切换后续备选节点。
        /// </summary>
        private SpeedTestResult RunSpeedTestCn(CaictNodePreference pref, CaictNodeSelection cachedSelection, Action<SpeedTestSnapshot> onProgress)
        {
            if (string.IsNullOrEmpty(_networkName)) _networkName = NetworkInfo.GetActiveNetworkName();
            bool manual = pref != null && pref.IsManual;
            CaictNodeSelection sel = null;

            if (manual)
            {
                Emit(onProgress, "selecting", "正在校验所选测速网节点…", 0, 0, 0, 0, 0, 2.0);
                sel = SpeedTestCnCatalog.ResolveManual(pref);
                if (_cancel) return null;
            }
            else if (cachedSelection != null && SpeedTestCnCatalog.IsSpeedTestCnSelection(cachedSelection)
                && cachedSelection.Candidates != null && cachedSelection.Candidates.Count > 0)
            {
                double age = (DateTime.Now - cachedSelection.ProbedAt).TotalSeconds;
                if (age >= -5 && age <= 90)
                {
                    sel = CloneSelection(cachedSelection);
                    Emit(onProgress, "selecting", "复用刚刚优选的测速网节点…", 0, 0, 0, 0, 0, 3.0);
                }
            }
            if (sel == null)
            {
                Emit(onProgress, "selecting", "正在通过测速网加密接口匹配附近多节点…", 0, 0, 0, 0, 0, 1.0);
                sel = SpeedTestCnCatalog.ResolveAndProbe(delegate(string msg)
                {
                    if (!_cancel) Emit(onProgress, "selecting", msg, 0, 0, 0, 0, 0, 3.0);
                }, delegate() { return _cancel; });
            }
            if (_cancel) return null;
            if (sel == null || sel.Candidates == null || sel.Candidates.Count == 0)
                throw new Exception("没有可用的测速网测速节点，请稍后重试");

            if (!manual)
            {
                sel = RankSpeedTestCnCandidates(sel, onProgress);
                if (_cancel) return null;
                if (sel.Candidates.Count == 0) throw new Exception("测速网节点预筛失败，请稍后重试");
            }
            _lastSelection = sel;

            CaictNode chosen = null;
            double dl = 0, ul = 0, ping = 0, jitter = 0, minPing = 0, maxPing = 0, loss = 0;
            string uploadNote = "";
            string lastErr = "";
            CaictNode prev = null;
            int maxTry = manual ? 1 : Math.Min(SpeedTestCnCatalog.MaxFullAttempts, sel.Candidates.Count);
            for (int i = 0; i < maxTry; i++)
            {
                if (_cancel) return null;
                CaictNode cand = sel.Candidates[i];
                SetNode(cand);
                PrepareSpeedTestCnNode(cand);
                if (i > 0 && prev != null)
                    Emit(onProgress, "selecting", "节点 " + prev.DisplayName + " 试速失败，自动切换备选节点 " + cand.DisplayName + "…",
                        0, 0, 0, 0, 0, 4.0);
                else
                    Emit(onProgress, "selecting", "正在检测测速网节点 " + cand.DisplayName + "…", 0, 0, 0, 0, 0, 4.0);

                double p, j, mi, ma, lo;
                try
                {
                    MeasureSpeedTestCnLatency(cand, onProgress, out p, out j, out mi, out ma, out lo);
                }
                catch (Exception ex)
                {
                    if (_cancel) return null;
                    lastErr = "[" + cand.DisplayName + "] " + ex.Message;
                    prev = cand;
                    continue;
                }
                if (_cancel) return null;

                double down;
                try
                {
                    down = RunSpeedTestCnTransfer(false, cand, onProgress, p, j, 12.0, 53.0, "正在测试下载速度…", 0);
                }
                catch (Exception ex)
                {
                    if (_cancel) return null;
                    lastErr = "[" + cand.DisplayName + "] 下载测速失败：" + ex.Message;
                    prev = cand;
                    continue;
                }
                if (_cancel) return null;

                double up;
                try
                {
                    up = RunSpeedTestCnTransfer(true, cand, onProgress, p, j, 53.0, 94.0, "正在测试上传速度…", down);
                }
                catch (Exception ex)
                {
                    if (_cancel) return null;
                    lastErr = "[" + cand.DisplayName + "] 上传测速失败：" + ex.Message;
                    prev = cand;
                    continue;
                }
                if (_cancel) return null;

                chosen = cand;
                dl = down;
                ul = up;
                ping = p; jitter = j; minPing = mi; maxPing = ma; loss = lo;
                uploadNote = "";
                break;
            }
            if (chosen == null)
                throw new Exception("测速网节点暂时无法完成测速：" + (lastErr.Length > 0 ? lastErr : "节点不可用"));

            SetNode(chosen);
            SpeedTestResult r = new SpeedTestResult();
            r.DownloadMbps = dl;
            r.UploadMbps = ul;
            r.UploadFailed = false;
            r.UploadNote = uploadNote;
            r.PingMs = ping;
            r.JitterMs = jitter;
            r.MinPingMs = minPing;
            r.MaxPingMs = maxPing;
            r.LossPercent = loss;
            r.NodeName = chosen.DisplayName;
            r.NodeLocation = chosen.RegionText;
            r.NodeOper = chosen.Oper;
            r.NodeIp = chosen.Host;
            r.NodePort = chosen.Port;
            r.NodeAuto = !manual;
            r.Server = chosen.DisplayName + (chosen.RegionText.Length > 0 ? " · " + chosen.RegionText : "");
            r.NetworkName = _networkName;
            r.FinishedAt = DateTime.Now;
            r.Grade = GradeOf(dl, ul, ping, false);
            r.Advice = AdviceOf(dl, ul, ping, jitter, false);
            Emit(onProgress, "done", "测速完成", 0, dl, ul, ping, jitter, 100.0);
            return r;
        }
    }
}
