using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;

namespace PeripheralBattery
{
    /// <summary>测速过程中的实时快照（后台线程回调，界面层自行切回 UI 线程）。</summary>
    public sealed class SpeedTestSnapshot
    {
        public string Phase = "idle";       // idle / latency / download / upload / done
        public string Status = "";
        public double CurrentMbps;          // 当前阶段实时速度
        public double DownloadMbps;
        public double UploadMbps;
        public double PingMs;
        public double JitterMs;
        public double Progress;             // 0-100
    }

    /// <summary>一次完整测速的结果。</summary>
    public sealed class SpeedTestResult
    {
        public double DownloadMbps;
        public double UploadMbps;
        public bool UploadFailed;
        public double PingMs;
        public double JitterMs;
        public double MinPingMs;
        public double MaxPingMs;
        public double LossPercent;
        public string Server = NetworkSpeedTestEngine.ServerName;
        public string Grade = "";
        public string Advice = "";
        public string UploadNote = "";
        public DateTime FinishedAt = DateTime.Now;
    }

    /// <summary>
    /// 掌外自研网络测速引擎（纯 C#，无第三方库、无外部进程）：
    ///   · 延迟阶段：同一条 HTTPS 长连接上采集 16 次首字节延迟，剔除 2 次预热，统计最小/平均/抖动/失败率；
    ///   · 下载阶段：8 路并发 HTTPS 流式读取，1.8s 预热（计入连接/TLS 缓冲，不计入结果），之后 8s 稳态窗口取平均吞吐；
    ///   · 上传阶段：8 路并发流式 POST（随机数据、不落盘、不缓存），同样预热后 8s 稳态窗口取平均吞吐；
    ///   · 全程用滑动窗口输出实时速度，最终值取剔除预热后的整段平均，避免瞬时突发虚高。
    /// 测速请求直接连接测速节点（绕过系统代理），不会上传任何设备信息或本地数据。
    /// </summary>
    public sealed class NetworkSpeedTestEngine
    {
        public const string ServerName = "Cloudflare 全球节点（HTTPS）";
        private const string LatencyUrl = "https://speed.cloudflare.com/__down?bytes=0";
        private const string DownloadUrl = "https://speed.cloudflare.com/__down?bytes=52428800";
        private const string UploadUrl = "https://speed.cloudflare.com/__up";
        private const int Connections = 8;
        private const int WarmupMs = 1800;
        private const int MeasureMs = 8000;
        private const int LatencySamples = 16;

        private volatile bool _cancel;
        private volatile bool _phaseStop;
        private readonly object _reqLock = new object();
        private readonly List<HttpWebRequest> _active = new List<HttpWebRequest>();
        private Action<SpeedTestSnapshot> _onProgress;

        public void Cancel()
        {
            _cancel = true;
            _phaseStop = true;
            AbortActive();
        }

        private static double ReadLong(long[] box)
        {
            return (double)Interlocked.CompareExchange(ref box[0], 0L, 0L);
        }

        private static string VersionTag()
        {
            try { return AppUpdateService.CurrentVersion.TrimStart('v', 'V'); } catch { return "1.0"; }
        }

        private static HttpWebRequest CreateRequest(string url)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Proxy = null;
            req.KeepAlive = true;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 15000;
            req.AllowAutoRedirect = true;
            req.UserAgent = "ZhangwaiHub/" + VersionTag() + " NetworkSpeedTest";
            req.Headers["Cache-Control"] = "no-cache";
            try { req.ServicePoint.Expect100Continue = false; } catch { }
            return req;
        }

        private void Track(HttpWebRequest req)
        {
            lock (_reqLock) { _active.Add(req); }
        }

        private void Untrack(HttpWebRequest req)
        {
            lock (_reqLock) { _active.Remove(req); }
        }

        private void AbortActive()
        {
            HttpWebRequest[] arr;
            lock (_reqLock) { arr = _active.ToArray(); }
            for (int i = 0; i < arr.Length; i++)
            {
                try { arr[i].Abort(); } catch { }
            }
        }

        private void Emit(Action<SpeedTestSnapshot> cb, string phase, string status, double cur, double dl, double ul, double ping, double jitter, double progress)
        {
            if (cb == null) return;
            try
            {
                SpeedTestSnapshot s = new SpeedTestSnapshot();
                s.Phase = phase;
                s.Status = status;
                s.CurrentMbps = cur;
                s.DownloadMbps = dl;
                s.UploadMbps = ul;
                s.PingMs = ping;
                s.JitterMs = jitter;
                s.Progress = progress;
                cb(s);
            }
            catch { }
        }

        /// <summary>执行一次完整测速；被取消时返回 null。</summary>
        public SpeedTestResult Run(Action<SpeedTestSnapshot> onProgress)
        {
            _cancel = false;
            _phaseStop = false;
            _onProgress = onProgress;
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { }
            try { ServicePointManager.DefaultConnectionLimit = Math.Max(ServicePointManager.DefaultConnectionLimit, 64); } catch { }
            try { ServicePointManager.Expect100Continue = false; } catch { }

            Emit(onProgress, "latency", "正在测量延迟与抖动…", 0, 0, 0, 0, 0, 3);
            double ping, jitter, minPing, maxPing, loss;
            MeasureLatency(onProgress, out ping, out jitter, out minPing, out maxPing, out loss);
            if (_cancel) return null;

            double dl = RunTransfer(false, onProgress, ping, jitter, 15, 55, "正在测试下载速度…");
            if (_cancel) return null;

            double ul = 0;
            bool uploadFailed = false;
            string uploadNote = "";
            try
            {
                ul = RunTransfer(true, onProgress, ping, jitter, 55, 95, "正在测试上传速度…");
            }
            catch (Exception ex)
            {
                if (_cancel) return null;
                uploadFailed = true;
                uploadNote = ex.Message;
                Emit(onProgress, "upload", "上传测速不可用：" + ex.Message, 0, dl, 0, ping, jitter, 95);
                Thread.Sleep(180);
            }
            if (_cancel) return null;

            SpeedTestResult r = new SpeedTestResult();
            r.DownloadMbps = dl;
            r.UploadMbps = ul;
            r.UploadFailed = uploadFailed;
            r.UploadNote = uploadNote;
            r.PingMs = ping;
            r.JitterMs = jitter;
            r.MinPingMs = minPing;
            r.MaxPingMs = maxPing;
            r.LossPercent = loss;
            r.FinishedAt = DateTime.Now;
            r.Grade = GradeOf(dl, ul, ping, uploadFailed);
            r.Advice = AdviceOf(dl, ul, ping, jitter, uploadFailed);
            Emit(onProgress, "done", "测速完成", 0, dl, ul, ping, jitter, 100);
            return r;
        }

        private void MeasureLatency(Action<SpeedTestSnapshot> cb, out double ping, out double jitter, out double minPing, out double maxPing, out double loss)
        {
            ping = jitter = minPing = maxPing = loss = 0;
            // 2 次预热，建立并复用 HTTPS 长连接（不统计）
            for (int i = 0; i < 2 && !_cancel; i++)
            {
                try { LatencyOnce(); } catch { }
            }
            List<double> vals = new List<double>();
            int fails = 0;
            for (int i = 0; i < LatencySamples && !_cancel; i++)
            {
                try
                {
                    double ms = LatencyOnce();
                    if (ms > 0 && ms < 10000) vals.Add(ms); else fails++;
                }
                catch { fails++; }
                Emit(cb, "latency", "正在测量延迟与抖动…（" + (i + 1) + "/" + LatencySamples + "）", 0, 0, 0, vals.Count > 0 ? Avg(vals) : 0, 0, 3 + 12.0 * (i + 1) / LatencySamples);
                if (i < LatencySamples - 1 && !_cancel) Thread.Sleep(35);
            }
            if (_cancel) return;
            loss = fails * 100.0 / (LatencySamples + 2);
            if (vals.Count == 0) throw new Exception("无法连接测速节点，请检查网络或稍后重试");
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
            double jsum = 0; int jn = 0;
            for (int i = 1; i < vals.Count; i++) { jsum += Math.Abs(vals[i] - vals[i - 1]); jn++; }
            jitter = jn > 0 ? jsum / jn : 0;
            Emit(cb, "latency", "延迟测试完成", 0, 0, 0, ping, jitter, 15);
        }

        private double LatencyOnce()
        {
            string url = LatencyUrl + "&r=" + Guid.NewGuid().ToString("N");
            HttpWebRequest req = CreateRequest(url);
            req.Method = "GET";
            req.Timeout = 5000;
            req.ReadWriteTimeout = 5000;
            Track(req);
            try
            {
                Stopwatch sw = Stopwatch.StartNew();
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    sw.Stop();
                    try
                    {
                        using (Stream s = resp.GetResponseStream())
                        {
                            if (s != null) { byte[] buf = new byte[64]; s.Read(buf, 0, buf.Length); }
                        }
                    }
                    catch { }
                    if ((int)resp.StatusCode < 200 || (int)resp.StatusCode >= 400) throw new Exception("HTTP " + (int)resp.StatusCode);
                }
                return sw.Elapsed.TotalMilliseconds;
            }
            finally { Untrack(req); }
        }

        private double RunTransfer(bool upload, Action<SpeedTestSnapshot> cb, double ping, double jitter, double progFrom, double progTo, string status)
        {
            _phaseStop = false;
            long[] counter = new long[1];
            int[] errors = new int[1];
            Thread[] threads = new Thread[Connections];
            long seed = DateTime.UtcNow.Ticks;
            for (int i = 0; i < Connections; i++)
            {
                int idx = i;
                threads[i] = new Thread(delegate()
                {
                    if (upload) UploadWorker(idx, seed + idx * 7919, counter, errors);
                    else DownloadWorker(idx, seed + idx * 7919, counter, errors);
                });
                threads[i].IsBackground = true;
                threads[i].Start();
            }
            // 预热：等待连接建立与 TCP/TLS 缓冲稳定，同时让慢启动结束
            Stopwatch warm = Stopwatch.StartNew();
            while (warm.ElapsedMilliseconds < WarmupMs && !_cancel)
            {
                Thread.Sleep(60);
            }
            if (_cancel) { StopTransfer(threads); return 0; }

            long baseBytes = (long)ReadLong(counter);
            Stopwatch sw = Stopwatch.StartNew();
            List<long> tms = new List<long>();
            List<long> bts = new List<long>();
            double dl = 0, ul = 0;
            double avg = 0, inst = 0;
            while (sw.ElapsedMilliseconds < MeasureMs && !_cancel)
            {
                Thread.Sleep(180);
                long el = sw.ElapsedMilliseconds;
                if (el <= 0) el = 1;
                long nowBytes = (long)ReadLong(counter) - baseBytes;
                if (nowBytes < 0) nowBytes = 0;
                avg = nowBytes * 8.0 / 1000000.0 / (el / 1000.0);
                tms.Add(el); bts.Add(nowBytes);
                int j = 0;
                while (j < tms.Count - 1 && el - tms[j] > 2200) j++;
                long dt = el - tms[j];
                long db = nowBytes - bts[j];
                inst = dt > 120 ? db * 8.0 / 1000000.0 / (dt / 1000.0) : avg;
                if (upload) ul = avg; else dl = avg;
                double prog = progFrom + (progTo - progFrom) * Math.Min(1.0, (double)el / MeasureMs);
                Emit(cb, upload ? "upload" : "download", upload ? status + "  " + inst.ToString("0.0") + " Mbps" : status + "  " + inst.ToString("0.0") + " Mbps",
                    inst, dl, ul, ping, jitter, prog);
            }
            if (_cancel) { StopTransfer(threads); return 0; }

            long elapsed = sw.ElapsedMilliseconds;
            if (elapsed <= 0) elapsed = 1;
            long finalBytes = (long)ReadLong(counter) - baseBytes;
            if (finalBytes < 0) finalBytes = 0;
            double finalMbps = finalBytes * 8.0 / 1000000.0 / (elapsed / 1000.0);
            StopTransfer(threads);
            if (finalBytes <= 0)
                throw new Exception(upload ? "上传测速没有收到有效数据" : "下载测速没有收到有效数据");
            if (upload) ul = finalMbps; else dl = finalMbps;
            Emit(cb, upload ? "upload" : "download", upload ? "上传测试完成" : "下载测试完成", finalMbps, dl, ul, ping, jitter, progTo);
            return finalMbps;
        }

        private void StopTransfer(Thread[] threads)
        {
            _phaseStop = true;
            AbortActive();
            for (int i = 0; i < threads.Length; i++)
            {
                try { if (threads[i] != null && threads[i].IsAlive) threads[i].Join(500); } catch { }
            }
        }

        private void DownloadWorker(int idx, long seed, long[] counter, int[] errors)
        {
            // 单次请求 50MB（节点上限），下完立即续下一个请求，保证高速网络下测速窗口内持续有数据
            for (int round = 0; round < 400 && !_phaseStop && !_cancel; round++)
            {
                HttpWebRequest req = null;
                try
                {
                    string sep = DownloadUrl.IndexOf('?') >= 0 ? "&" : "?";
                    string url = DownloadUrl + sep + "r=" + seed.ToString("x") + "_" + idx + "_" + round;
                    req = CreateRequest(url);
                    req.Method = "GET";
                    req.AllowReadStreamBuffering = false;
                    req.Timeout = 15000;
                    req.ReadWriteTimeout = 15000;
                    Track(req);
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream s = resp.GetResponseStream())
                    {
                        if (s == null) return;
                        byte[] buf = new byte[65536];
                        while (!_phaseStop && !_cancel)
                        {
                            int n = s.Read(buf, 0, buf.Length);
                            if (n <= 0) break;
                            Interlocked.Add(ref counter[0], n);
                        }
                    }
                }
                catch
                {
                    if (!_phaseStop && !_cancel) { Interlocked.Increment(ref errors[0]); return; }
                }
                finally { if (req != null) Untrack(req); }
            }
        }

        private void UploadWorker(int idx, long seed, long[] counter, int[] errors)
        {
            HttpWebRequest req = null;
            try
            {
                string sep = UploadUrl.IndexOf('?') >= 0 ? "&" : "?";
                string url = UploadUrl + sep + "r=" + seed.ToString("x") + "_" + idx;
                req = CreateRequest(url);
                req.Method = "POST";
                req.SendChunked = true;
                req.AllowWriteStreamBuffering = false;
                req.ContentType = "application/octet-stream";
                req.Timeout = 15000;
                req.ReadWriteTimeout = 15000;
                try { req.ServicePoint.Expect100Continue = false; } catch { }
                Track(req);
                byte[] buf = new byte[65536];
                Random rnd = new Random((int)(seed & 0x7fffffff));
                rnd.NextBytes(buf);
                using (Stream s = req.GetRequestStream())
                {
                    while (!_phaseStop && !_cancel)
                    {
                        s.Write(buf, 0, buf.Length);
                        Interlocked.Add(ref counter[0], buf.Length);
                    }
                }
            }
            catch
            {
                if (!_phaseStop && !_cancel) Interlocked.Increment(ref errors[0]);
            }
            finally { if (req != null) Untrack(req); }
        }

        private static double Avg(List<double> vals)
        {
            if (vals == null || vals.Count == 0) return 0;
            double s = 0;
            for (int i = 0; i < vals.Count; i++) s += vals[i];
            return s / vals.Count;
        }

        public static string GradeOf(double down, double up, double ping, bool uploadFailed)
        {
            string grade;
            if (down >= 900) grade = "千兆级宽带";
            else if (down >= 450) grade = "500M 级宽带";
            else if (down >= 250) grade = "300M 级宽带";
            else if (down >= 120) grade = "100M+ 宽带";
            else if (down >= 50) grade = "50M 级宽带";
            else if (down >= 20) grade = "20M 级宽带";
            else if (down >= 5) grade = "基础宽带";
            else grade = "窄带 / 弱网";
            if (!uploadFailed && up > 0)
            {
                if (up >= 40) grade += " · 上传充裕";
                else if (up >= 10) grade += " · 上传良好";
                else grade += " · 上传偏窄";
            }
            return grade;
        }

        public static string AdviceOf(double down, double up, double ping, double jitter, bool uploadFailed)
        {
            string video;
            if (down >= 100) video = "可流畅观看 4K 超清视频，支持多设备同时在线";
            else if (down >= 40) video = "可流畅观看 4K 视频";
            else if (down >= 15) video = "可流畅观看 1080P 视频";
            else if (down >= 5) video = "可观看标清视频，高清可能缓冲";
            else video = "仅适合网页浏览与文字聊天";
            string latency;
            if (ping <= 30 && jitter <= 12) latency = "延迟低且稳定，适合在线游戏、视频会议";
            else if (ping <= 60 && jitter <= 25) latency = "响应良好，日常游戏与视频会议可用";
            else if (ping <= 100) latency = "到测速节点延迟略高，游戏可能感知卡顿，建议靠近路由器或用网线";
            else latency = "到测速节点延迟偏高（节点较远或线路拥塞），视频/下载不受影响，游戏可换近区节点";
            string uploadPart = uploadFailed ? "上传测速不可用（节点未返回数据）" :
                (up >= 20 ? "上传可满足高清直播 / 网盘同步" : (up >= 5 ? "上传可满足日常会议与社交分享" : "上传带宽较窄，大文件上传会较慢"));
            return video + "；" + latency + "；" + uploadPart + "。";
        }
    }
}