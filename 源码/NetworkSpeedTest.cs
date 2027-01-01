using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace PeripheralBattery
{
    /// <summary>测速过程中的实时快照（后台线程回调，界面层自行切回 UI 线程）。</summary>
    public sealed class SpeedTestSnapshot
    {
        public string Phase = "idle";       // idle / selecting / latency / download / upload / done
        public string Status = "";
        public double CurrentMbps;          // 当前阶段实时速度
        public double DownloadMbps;
        public double UploadMbps;
        public double PingMs;
        public double JitterMs;
        public double Progress;             // 0-100
        public string NodeName = "";
        public string NodeLocation = "";
        public int NodeLatencyMs = -1;
        public string NetworkName = "";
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
        public DateTime FinishedAt = DateTime.Now;
    }

    /// <summary>
    /// 掌外自研网络测速引擎（纯 C#，无第三方库、无外部进程），节点源独立实现：
    ///   · 首选：中国信通院「全球网测」官方节点（控制接口 HTTPS + HMAC 签名；官方匹配/内置节点表、
    ///           归属分档 → TCP 探测 → 前 6 候选 HTTP HEAD 首包测速）；
    ///   · 备选：官方节点不可用时自动切换到测速网（SpeedTest.cn）多节点（AES 加密节点接口 → /hello 延迟探测
    ///           → 4 候选 1 秒下载预筛 → 按吞吐 / 延迟综合选优 → 首选异常自动切换备选）；
    ///   · 延迟：1 次预热 + 8 次 HTTP 首包采样（TTFB），统计最小/平均/抖动/失败率；
    ///   · 下行：8 路并发，2s 预热 + 8s 稳态窗口，250ms 采样 + 1s 滑动窗口；
    ///   · 上行：4 路并发流式上传（随机数据、不落盘），同样 2s 预热 + 8s 稳态窗口；
    ///   · 安全：信通院会话为随机标识 + AES-256/HMAC 缓存；测速网节点地址仅允许测速网域名或公网 IP；不上报设备信息。
    /// </summary>
    public sealed partial class NetworkSpeedTestEngine
    {
        public const string ServerName = CaictNodeCatalog.OfficialLabel;
        private const int DownloadConnections = 8;
        private const int UploadConnections = 4;
        private const int WarmupMs = 2000;
        private const int MeasureMs = 8000;
        private const int LatencySamples = 8;
        private const int Bandwidth = 200;
        private const string AppName = "globalspeed";
        private const string Pkg = CaictNodeCatalog.PackageName;
        private const string Salt = "12345555";
        private const string Boundary = "00content0boundary00";
        private const string DownloadUa = "Mozilla/5.0 (Windows NT 10.0; WOW64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/100.0.4896.60 Safari/537.36";
        private const string UploadUa = "Dalvik/1.6.0 (Linux; U; Android 4.2.2; GT-I9505 Build/JDQ39)";

        private static readonly object ImeiLock = new object();
        private static string _imei;
        private static byte[] _uploadBlock;

        private volatile bool _cancel;
        private volatile bool _phaseStop;
        private volatile Transfer _currentTransfer;
        private volatile CaictNodeSelection _lastSelection;
        private string _nodeName = "";
        private string _nodeLocation = "";
        private int _nodeLatency = -1;
        private string _networkName = "";

        public CaictNodeSelection LastSelection { get { return _lastSelection; } }

        public void Cancel()
        {
            _cancel = true;
            _phaseStop = true;
            Transfer tr = _currentTransfer;
            if (tr != null) { try { tr.Shutdown(); } catch { } }
            HttpTransfer htr = _currentHttpTransfer;
            if (htr != null) { try { htr.Shutdown(); } catch { } }
        }

        private static string Md5Hex(string s)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(s));
                StringBuilder sb = new StringBuilder(h.Length * 2);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private static long UnixNow()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        private static string HostHeader(string host)
        {
            return host.IndexOf(':') >= 0 && !host.StartsWith("[") ? "[" + host + "]" : host;
        }

        private static string LoadImei()
        {
            lock (ImeiLock)
            {
                if (_imei != null) return _imei;
                string path = Path.Combine(AppPaths.DataDir, "caict-device-id");
                try
                {
                    if (File.Exists(path))
                    {
                        string plain = SpeedTestSecurity.ReadFile(path, true);
                        string v = (plain ?? "").Trim().ToUpperInvariant();
                        if (IsValidImei(v))
                        {
                            _imei = v;
                            // 旧版明文设备标识首次读取后自动迁移为加密存储
                            try
                            {
                                if (!SpeedTestSecurity.IsEncryptedText(File.ReadAllText(path, Encoding.UTF8)))
                                    SpeedTestSecurity.WriteFile(path, v);
                            }
                            catch { }
                            return _imei;
                        }
                    }
                }
                catch { }
                string id = SpeedTestSecurity.NewPseudoImei();
                _imei = id;
                try { SpeedTestSecurity.WriteFile(path, id); } catch { }
                return _imei;
            }
        }

        private static bool IsValidImei(string v)
        {
            if (string.IsNullOrEmpty(v) || v.Length != 18 || !v.StartsWith("TS", StringComparison.OrdinalIgnoreCase)) return false;
            for (int i = 2; i < v.Length; i++)
            {
                char c = v[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            return true;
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
                s.NodeName = _nodeName;
                s.NodeLocation = _nodeLocation;
                s.NodeLatencyMs = _nodeLatency;
                s.NetworkName = _networkName;
                cb(s);
            }
            catch { }
        }

        private void SetNode(CaictNode node)
        {
            if (node == null) return;
            _nodeName = node.DisplayName;
            _nodeLocation = node.RegionText;
            _nodeLatency = node.PingMs;
        }

        /// <summary>执行一次完整测速；pref 为空或自动模式时优先优选官方节点，官方不可用时自动切换测速网多节点；被取消时返回 null。</summary>
        public SpeedTestResult Run(CaictNodePreference pref, Action<SpeedTestSnapshot> onProgress)
        {
            return Run(pref, null, onProgress);
        }

        /// <summary>
        /// 执行一次完整测速。自动模式优先使用信通院官方节点；官方节点不可用时自动切换到
        /// 测速网多节点（AES 加密节点接口 → 延迟探测 → 短时下载预筛 → 吞吐与延迟综合选优）。
        /// auto 模式下若 cachedSelection 是 90 秒内刚探测过的结果则直接复用。
        /// </summary>
        public SpeedTestResult Run(CaictNodePreference pref, CaictNodeSelection cachedSelection, Action<SpeedTestSnapshot> onProgress)
        {
            _cancel = false;
            _phaseStop = false;
            _nodeName = "";
            _nodeLocation = "";
            _nodeLatency = -1;
            _networkName = NetworkInfo.GetActiveNetworkName();
            if (string.Equals(_networkName, "当前无网络", StringComparison.Ordinal))
                throw new Exception("网络未连接，请检查网络设置");
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288; }
            catch { try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { } }

            bool manual = pref != null && pref.IsManual;
            CaictNodePreference autoPref = pref != null ? pref : new CaictNodePreference();
            if (manual)
            {
                if (pref.IsSpeedTestCn) return RunSpeedTestCn(pref, null, onProgress);
                return RunCaict(pref, null, onProgress);
            }

            if (cachedSelection != null && SpeedTestCnCatalog.IsSpeedTestCnSelection(cachedSelection))
            {
                double age = (DateTime.Now - cachedSelection.ProbedAt).TotalSeconds;
                if (age >= -5 && age <= 90)
                    return RunSpeedTestCn(autoPref, cachedSelection, onProgress);
            }

            CaictNodeSelection caictCached = cachedSelection;
            if (caictCached != null && SpeedTestCnCatalog.IsSpeedTestCnSelection(caictCached)) caictCached = null;
            try
            {
                return RunCaict(autoPref, caictCached, onProgress);
            }
            catch (Exception ex)
            {
                if (_cancel) return null;
                // 掌外独立回退链：信通院官方不可用时切换测速网多节点；不调用任何外部程序或其他软件。
                Emit(onProgress, "selecting", "信通院官方节点暂不可用，切换到测速网多节点…", 0, 0, 0, 0, 0, 1.0);
                try
                {
                    return RunSpeedTestCn(autoPref, null, onProgress);
                }
                catch (Exception ex2)
                {
                    if (_cancel) return null;
                    throw new Exception("信通院官方节点暂不可用（" + ex.Message + "）；测速网节点也不可用（" + ex2.Message + "）");
                }
            }
        }

        private SpeedTestResult RunCaict(CaictNodePreference pref, CaictNodeSelection cachedSelection, Action<SpeedTestSnapshot> onProgress)
        {
            bool manual = pref != null && pref.IsManual;
            CaictNodeSelection sel = null;
            if (!manual && cachedSelection != null && cachedSelection.Candidates != null && cachedSelection.Candidates.Count > 0)
            {
                double age = (DateTime.Now - cachedSelection.ProbedAt).TotalSeconds;
                if (age >= -5 && age <= 90)
                {
                    sel = new CaictNodeSelection();
                    for (int i = 0; i < cachedSelection.Candidates.Count; i++) sel.Candidates.Add(cachedSelection.Candidates[i].Clone());
                    sel.Ip = cachedSelection.Ip;
                    sel.Province = cachedSelection.Province;
                    sel.City = cachedSelection.City;
                    sel.Oper = cachedSelection.Oper;
                    sel.Source = cachedSelection.Source;
                    sel.Note = cachedSelection.Note;
                    sel.FromOfficialMatch = cachedSelection.FromOfficialMatch;
                    sel.ProbedAt = cachedSelection.ProbedAt;
                    Emit(onProgress, "selecting", "复用刚刚优选的信通院官方节点…", 0, 0, 0, 0, 0, 3.0);
                }
            }
            if (sel == null)
            {
                Emit(onProgress, "selecting", "正在加载中国信通院官方测速节点…", 0, 0, 0, 0, 0, 1.0);
                sel = CaictNodeCatalog.ResolveAndProbe(pref, delegate(string msg)
                {
                    if (!_cancel) Emit(onProgress, "selecting", msg, 0, 0, 0, 0, 0, 3.0);
                }, delegate() { return _cancel; });
            }
            if (_cancel) return null;
            _lastSelection = sel;
            if (sel == null || sel.Candidates == null || sel.Candidates.Count == 0)
                throw new Exception("没有可用的中国信通院官方测速节点，请稍后重试");

            string uuid = null;
            CaictNode chosen = null;
            string lastErr = "";
            int maxTry = manual ? 1 : Math.Min(6, sel.Candidates.Count);
            double ping = 0, jitter = 0, minPing = 0, maxPing = 0, loss = 0;
            for (int i = 0; i < maxTry; i++)
            {
                if (_cancel) return null;
                CaictNode cand = sel.Candidates[i];
                SetNode(cand);
                Emit(onProgress, "selecting", "正在连接 " + cand.DisplayName + " 并申请测速会话…", 0, 0, 0, 0, 0, 4.5 + i * 0.3);
                string err;
                string u = TryOpenSession(cand, out err);
                if (u == null)
                {
                    lastErr = "[" + cand.DisplayName + "] " + (err ?? "节点拒绝会话");
                    continue;
                }
                Emit(onProgress, "latency", "正在测量 " + cand.DisplayName + " 的 HTTP 首包延迟与抖动…", 0, 0, 0, 0, 0, 6.0);
                double p, j, mi, ma, lo;
                try
                {
                    MeasureLatency(cand, onProgress, out p, out j, out mi, out ma, out lo);
                }
                catch (Exception ex)
                {
                    CloseSession(cand, u);
                    if (_cancel) return null;
                    lastErr = "[" + cand.DisplayName + "] " + ex.Message;
                    continue;
                }
                if (_cancel) { CloseSession(cand, u); return null; }
                // 自动模式下，若候选节点延迟明显异常且还有后续候选，直接换下一个，避免带着坏节点进入下载/上传
                bool badLatency = !manual && (p > 120.0 || lo >= 25.0) && i + 1 < maxTry;
                if (badLatency)
                {
                    CloseSession(cand, u);
                    lastErr = "[" + cand.DisplayName + "] HTTP 首包延迟异常（平均 " + p.ToString("0") + " ms，失败率 " + lo.ToString("0") + "%）";
                    continue;
                }
                chosen = cand;
                uuid = u;
                ping = p; jitter = j; minPing = mi; maxPing = ma; loss = lo;
                break;
            }
            if (uuid == null)
            {
                throw new Exception("信通院官方节点暂时无法完成测速：" + (lastErr.Length > 0 ? lastErr : "节点拒绝") + "，请稍后重试或切换节点");
            }

            try
            {
                SetNode(chosen);
                double dl;
                try
                {
                    dl = RunTransfer(false, chosen, uuid, onProgress, ping, jitter, 12.0, 53.0, "正在测试下载速度…", 0);
                }
                catch (Exception ex)
                {
                    if (_cancel) return null;
                    throw new Exception("下载测速失败：" + ex.Message);
                }
                if (_cancel) return null;

                double ul = 0;
                bool uploadFailed = false;
                string uploadNote = "";
                try
                {
                    ul = RunTransfer(true, chosen, uuid, onProgress, ping, jitter, 53.0, 94.0, "正在测试上传速度…", dl);
                }
                catch (Exception ex)
                {
                    if (_cancel) return null;
                    uploadFailed = true;
                    uploadNote = ex.Message;
                    Emit(onProgress, "upload", "上传测速不可用：" + ex.Message, 0, dl, 0, ping, jitter, 94.0);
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
                r.NodeName = chosen.DisplayName;
                r.NodeLocation = chosen.RegionText;
                r.NodeOper = chosen.Oper;
                r.NodeIp = chosen.Host;
                r.NodePort = chosen.Port;
                r.NodeAuto = !manual;
                r.Server = chosen.DisplayName + (chosen.RegionText.Length > 0 ? " · " + chosen.RegionText : "");
                r.NetworkName = _networkName;
                r.FinishedAt = DateTime.Now;
                r.Grade = GradeOf(dl, ul, ping, uploadFailed);
                r.Advice = AdviceOf(dl, ul, ping, jitter, uploadFailed);
                Emit(onProgress, "done", "测速完成", 0, dl, ul, ping, jitter, 100.0);
                return r;
            }
            finally
            {
                if (uuid != null && chosen != null) CloseSession(chosen, uuid);
            }
        }

        // ------------------------------------------------------------------ 节点 HTTP 控制协议（明文 HTTP/1.1）

        private static TcpClient ConnectTcp(string host, int port, int timeoutMs)
        {
            TcpClient c = new TcpClient();
            try
            {
                IAsyncResult ar = c.BeginConnect(host, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs, false))
                {
                    try { c.Close(); } catch { }
                    return null;
                }
                c.EndConnect(ar);
                return c;
            }
            catch
            {
                try { c.Close(); } catch { }
                return null;
            }
        }

        private static int FindHeaderEnd(byte[] data, int len)
        {
            for (int i = 0; i + 3 < len; i++)
            {
                if (data[i] == 13 && data[i + 1] == 10 && data[i + 2] == 13 && data[i + 3] == 10) return i;
            }
            return -1;
        }

        private static byte[] ExtractHttpBody(byte[] data, int len)
        {
            int he = FindHeaderEnd(data, len);
            if (he < 0) return new byte[0];
            string headers = Encoding.ASCII.GetString(data, 0, he);
            int bodyStart = he + 4;
            bool chunked = headers.ToLowerInvariant().IndexOf("transfer-encoding: chunked", StringComparison.Ordinal) >= 0;
            int contentLength = -1;
            string[] lines = headers.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].ToLowerInvariant().StartsWith("content-length:"))
                {
                    int.TryParse(lines[i].Substring(lines[i].IndexOf(':') + 1).Trim(), out contentLength);
                }
            }
            if (!chunked)
            {
                int take = contentLength >= 0 ? Math.Min(contentLength, len - bodyStart) : len - bodyStart;
                if (take < 0) take = 0;
                byte[] body = new byte[take];
                Array.Copy(data, bodyStart, body, 0, take);
                return body;
            }
            using (MemoryStream ms = new MemoryStream())
            {
                int pos = bodyStart;
                while (pos < len)
                {
                    int lineEnd = -1;
                    for (int i = pos; i + 1 < len; i++)
                    {
                        if (data[i] == 13 && data[i + 1] == 10) { lineEnd = i; break; }
                    }
                    if (lineEnd < 0) break;
                    string sizeLine = Encoding.ASCII.GetString(data, pos, lineEnd - pos);
                    int semi = sizeLine.IndexOf(';');
                    if (semi >= 0) sizeLine = sizeLine.Substring(0, semi);
                    int size;
                    try { size = int.Parse(sizeLine.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture); }
                    catch { break; }
                    pos = lineEnd + 2;
                    if (size == 0) break;
                    int avail = Math.Min(size, len - pos);
                    if (avail > 0) ms.Write(data, pos, avail);
                    pos += size + 2;
                }
                return ms.ToArray();
            }
        }

        private static string HttpRawText(string host, int port, string request, int timeoutMs)
        {
            TcpClient c = ConnectTcp(host, port, timeoutMs);
            if (c == null) throw new Exception("连接超时");
            try
            {
                c.NoDelay = true;
                c.ReceiveTimeout = timeoutMs;
                c.SendTimeout = timeoutMs;
                NetworkStream ns = c.GetStream();
                byte[] req = Encoding.ASCII.GetBytes(request);
                ns.Write(req, 0, req.Length);
                byte[] buf = new byte[16384];
                using (MemoryStream ms = new MemoryStream())
                {
                    while (ms.Length < 65536)
                    {
                        int n;
                        try { n = ns.Read(buf, 0, buf.Length); }
                        catch (IOException) { break; }
                        catch (SocketException) { break; }
                        if (n <= 0) break;
                        ms.Write(buf, 0, n);
                    }
                    byte[] all = ms.ToArray();
                    byte[] body = ExtractHttpBody(all, all.Length);
                    return Encoding.UTF8.GetString(body);
                }
            }
            finally
            {
                try { c.Close(); } catch { }
            }
        }

        private static string SecurityHeaders(string method, string pathAndQuery, string imei, long ts)
        {
            string nonce = SpeedTestSecurity.NewNonce();
            string sig = SpeedTestSecurity.SignRequest(method, pathAndQuery, imei, ts, nonce);
            return "X-ZW-Ts: " + ts.ToString(CultureInfo.InvariantCulture) + "\r\n"
                + "X-ZW-Nonce: " + nonce + "\r\n"
                + "X-ZW-Signature: " + sig + "\r\n"
                + "X-ZW-Client: ZhangwaiHub/1.0.11\r\n";
        }

        private static string OpenSession(CaictNode node, bool withToken, out string err)
        {
            err = "";
            string imei = LoadImei();
            long ts = UnixNow();
            string token = "";
            if (withToken)
            {
                string h1 = Md5Hex("model=Android&imei=" + imei);
                string h2 = Md5Hex("stime=" + ts.ToString(CultureInfo.InvariantCulture) + "&band=" + Bandwidth.ToString(CultureInfo.InvariantCulture) + "&rand=" + Salt);
                token = Md5Hex(h1 + h2);
            }
            string path = "/speed/dovalid?key=&flag=true&bandwidth=" + Bandwidth.ToString(CultureInfo.InvariantCulture)
                + "&model=Android&imei=" + imei
                + "&time=" + ts.ToString(CultureInfo.InvariantCulture)
                + "&app=" + AppName + "&token=" + token + "&pkg=" + Pkg;
            string req = "GET " + path + " HTTP/1.1\r\n"
                + "Accept: */*\r\nConnection: close\r\n"
                + SecurityHeaders("GET", path, imei, ts)
                + "User-Agent: " + DownloadUa + "\r\n"
                + "Host: " + HostHeader(node.Host) + ":" + node.Port.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n";
            string body;
            try { body = HttpRawText(node.Host, node.Port, req, 4500); }
            catch (Exception ex)
            {
                err = "连接节点失败：" + ex.Message;
                return null;
            }
            body = (body ?? "").Trim();
            if (body.Length > 2 && body[0] == '1')
            {
                int i = 1;
                while (i < body.Length && (body[i] == '-' || body[i] == '|' || body[i] == ' ' || body[i] == ',')) i++;
                int st = i;
                while (i < body.Length && !char.IsWhiteSpace(body[i])) i++;
                if (i > st)
                {
                    string uuid = body.Substring(st, i - st).Trim();
                    if (uuid.Length >= 8) return uuid;
                }
            }
            if (body.Length == 0) body = "(空响应)";
            err = "节点拒绝会话：" + body.Substring(0, Math.Min(body.Length, 60));
            return null;
        }

        private static string TryOpenSession(CaictNode node, out string err)
        {
            string e1;
            string uuid = OpenSession(node, true, out e1);
            if (uuid != null) { err = ""; return uuid; }
            // 与官方客户端一致的兼容退路：带 token 被拒时用空 token 再试一次
            if (e1 != null && e1.IndexOf("拒绝", StringComparison.Ordinal) >= 0)
            {
                string e2;
                string uuid2 = OpenSession(node, false, out e2);
                if (uuid2 != null) { err = ""; return uuid2; }
                err = e2 ?? e1;
                return null;
            }
            err = e1;
            return null;
        }

        private static void CloseSession(CaictNode node, string uuid)
        {
            if (node == null || string.IsNullOrEmpty(uuid)) return;
            string path = "/speed/dovalid?key=" + uuid;
            string req = "POST " + path + " HTTP/1.1\r\n"
                + "Host: " + HostHeader(node.Host) + ":" + node.Port.ToString(CultureInfo.InvariantCulture) + "\r\n"
                + SecurityHeaders("POST", path, "", UnixNow())
                + "Connection: close\r\nContent-Length: 0\r\n\r\n";
            try { HttpRawText(node.Host, node.Port, req, 2500); } catch { }
        }

        // ------------------------------------------------------------------ 延迟

        private void MeasureLatency(CaictNode node, Action<SpeedTestSnapshot> cb, out double ping, out double jitter, out double minPing, out double maxPing, out double loss)
        {
            ping = jitter = minPing = maxPing = loss = 0;
            // 1 次预热（丢弃第一次建连结果），随后 8 次 HTTP HEAD 首包采样：
            // 口径参考 SpeedTestWorld TTFB 与华为/花瓣的轻量探测，统计 HTTP 响应首字节延迟、抖动、丢包率
            try { CaictNodeCatalog.HttpFirstByteMs(node.Host, node.Port, 1200); } catch { }
            List<double> vals = new List<double>();
            int fails = 0;
            for (int i = 0; i < LatencySamples && !_cancel; i++)
            {
                double ms = CaictNodeCatalog.HttpFirstByteMs(node.Host, node.Port, 1200);
                if (ms > 0 && ms < 5000) vals.Add(ms); else fails++;
                double cur = vals.Count > 0 ? Avg(vals) : 0;
                Emit(cb, "latency", "正在测量 HTTP 首包延迟…（" + (i + 1) + "/" + LatencySamples + "）", 0, 0, 0, cur, 0, 6.0 + 6.0 * (i + 1) / LatencySamples);
                if (i + 1 < LatencySamples && !_cancel) Thread.Sleep(35);
            }
            if (_cancel) return;
            loss = fails * 100.0 / LatencySamples;
            if (vals.Count == 0) throw new Exception("测速节点 HTTP 无响应，请检查网络或稍后重试");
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

        // ------------------------------------------------------------------ 上下行传输

        private sealed class Transfer
        {
            public long[] Counts;
            private readonly object _lock = new object();
            private readonly List<TcpClient> _clients = new List<TcpClient>();
            private volatile bool _stop;

            public Transfer(int n)
            {
                Counts = new long[n];
            }

            public bool Stopped { get { return _stop; } }

            public long Total()
            {
                long s = 0;
                for (int i = 0; i < Counts.Length; i++) s += Interlocked.Read(ref Counts[i]);
                return s;
            }

            public bool Register(TcpClient c)
            {
                lock (_lock)
                {
                    if (_stop)
                    {
                        try { c.Close(); } catch { }
                        return false;
                    }
                    _clients.Add(c);
                    return true;
                }
            }

            public void Unregister(TcpClient c)
            {
                lock (_lock) { _clients.Remove(c); }
            }

            public void Shutdown()
            {
                TcpClient[] arr;
                lock (_lock)
                {
                    if (_stop) return;
                    _stop = true;
                    arr = _clients.ToArray();
                    _clients.Clear();
                }
                for (int i = 0; i < arr.Length; i++)
                {
                    try { arr[i].Client.LingerState = new LingerOption(true, 0); } catch { }
                    try { arr[i].Close(); } catch { }
                }
            }
        }

        private static byte[] UploadBlock()
        {
            if (_uploadBlock != null) return _uploadBlock;
            byte[] b = new byte[256 * 1024];
            try
            {
                using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(b);
            }
            catch
            {
                Random rnd = new Random(Environment.TickCount);
                rnd.NextBytes(b);
            }
            _uploadBlock = b;
            return b;
        }

        private double RunTransfer(bool upload, CaictNode node, string uuid, Action<SpeedTestSnapshot> cb, double ping, double jitter, double progFrom, double progTo, string status, double keepDownload)
        {
            _phaseStop = false;
            Transfer tr = new Transfer(upload ? UploadConnections : DownloadConnections);
            _currentTransfer = tr;
            try
            {
                long seed = DateTime.UtcNow.Ticks;
                int nThreads = upload ? UploadConnections : DownloadConnections;
                for (int i = 0; i < nThreads; i++)
                {
                    int idx = i;
                    Thread th = new Thread(delegate()
                    {
                        if (upload) UploadWorker(tr, idx, node, uuid, seed + idx * 7919);
                        else DownloadWorker(tr, idx, node, uuid, seed + idx * 7919);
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
                while (!_cancel)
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
                long steadyT = steadyEndT - steadyStartT;
                long steadyB = steadyEndB - steadyStartB;
                tr.Shutdown();
                // 等待工作线程收尾（关闭 socket 后最多 600ms）
                Thread.Sleep(80);
                if (steadyStartT < 0 || steadyT <= 0)
                    throw new Exception(upload ? "上传测速没有收到有效数据" : "下载测速没有收到有效数据");
                double finalMbps = steadyB * 8.0 / 1e6 / (steadyT / 1000.0);
                if (finalMbps <= 0.0001)
                {
                    finalMbps = lastInst;
                }
                if (finalMbps <= 0.0001)
                    throw new Exception(upload ? "上传测速没有收到有效数据" : "下载测速没有收到有效数据");
                Emit(cb, upload ? "upload" : "download", upload ? "上传测试完成" : "下载测试完成", finalMbps,
                    upload ? keepDownload : finalMbps, upload ? finalMbps : 0, ping, jitter, progTo);
                return finalMbps;
            }
            finally
            {
                _currentTransfer = null;
                tr.Shutdown();
            }
        }

        private void DownloadWorker(Transfer tr, int idx, CaictNode node, string uuid, long seed)
        {
            int round = 0;
            while (!tr.Stopped && !_cancel && !_phaseStop && round < 16)
            {
                round++;
                TcpClient c = null;
                try
                {
                    c = ConnectTcp(node.Host, node.Port, 4000);
                    if (c == null)
                    {
                        if (round <= 2 && !tr.Stopped) Thread.Sleep(60);
                        continue;
                    }
                    c.NoDelay = true;
                    c.ReceiveTimeout = 1500;
                    c.SendTimeout = 3000;
                    if (!tr.Register(c)) { c = null; break; }
                    string path = "/speed/File(1G).dl?r=" + UnixNow().ToString(CultureInfo.InvariantCulture) + "&key=" + uuid;
                    string req = "GET " + path + " HTTP/1.1\r\n"
                        + "Accept: */*\r\nConnection: close\r\n"
                        + SecurityHeaders("GET", path, "", UnixNow())
                        + "User-Agent: " + DownloadUa + "\r\n"
                        + "Host: " + HostHeader(node.Host) + ":" + node.Port.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n";
                    byte[] rb = Encoding.ASCII.GetBytes(req);
                    NetworkStream ns = c.GetStream();
                    ns.Write(rb, 0, rb.Length);
                    byte[] buf = new byte[128 * 1024];
                    while (!tr.Stopped && !_cancel && !_phaseStop)
                    {
                        int n;
                        try { n = ns.Read(buf, 0, buf.Length); }
                        catch { break; }
                        if (n <= 0) break;
                        Interlocked.Add(ref tr.Counts[idx], n);
                    }
                    tr.Unregister(c);
                    try { c.Close(); } catch { }
                    c = null;
                }
                catch
                {
                    if (c != null) { tr.Unregister(c); try { c.Close(); } catch { } c = null; }
                    if (!tr.Stopped && !_cancel && !_phaseStop) Thread.Sleep(40);
                }
            }
        }

        private void UploadWorker(Transfer tr, int idx, CaictNode node, string uuid, long seed)
        {
            TcpClient c = null;
            try
            {
                c = ConnectTcp(node.Host, node.Port, 4000);
                if (c == null) return;
                c.NoDelay = true;
                c.SendTimeout = 2500;
                c.ReceiveTimeout = 2500;
                if (!tr.Register(c)) { c = null; return; }
                string uploadPath = "/speed/doAnalsLoad.do";
                string head = "POST " + uploadPath + " HTTP/1.1\r\n"
                    + "Connection: close\r\nCache-Control: no-cache\r\nCharset: UTF-8\r\n"
                    + SecurityHeaders("POST", uploadPath, "", UnixNow())
                    + "Key: " + uuid + "\r\n"
                    + "Content-Type: multipart/form-data;boundary=" + Boundary + "\r\n"
                    + "User-Agent: " + UploadUa + "\r\n"
                    + "Host: " + HostHeader(node.Host) + ":" + node.Port.ToString(CultureInfo.InvariantCulture) + "\r\n"
                    + "Accept-Encoding: gzip\r\nContent-Length: 900000000\r\n\r\n"
                    + "--" + Boundary + "\r\n"
                    + "Content-Disposition: form-data; name=\"upload\";filename=\"SPEED_" + UnixNow().ToString(CultureInfo.InvariantCulture) + "\"\r\n\r\n";
                byte[] hb = Encoding.ASCII.GetBytes(head);
                NetworkStream ns = c.GetStream();
                ns.Write(hb, 0, hb.Length);
                byte[] block = UploadBlock();
                long written = 0;
                while (!tr.Stopped && !_cancel && !_phaseStop && written < 895000000L)
                {
                    ns.Write(block, 0, block.Length);
                    written += block.Length;
                    Interlocked.Add(ref tr.Counts[idx], block.Length);
                    if (written >= 895000000L) break;
                }
            }
            catch { }
            finally
            {
                if (c != null)
                {
                    tr.Unregister(c);
                    try { c.Close(); } catch { }
                }
            }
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
            if (ping <= 30 && jitter <= 12) latency = "到测速节点延迟低且稳定，适合在线游戏、视频会议";
            else if (ping <= 60 && jitter <= 25) latency = "响应良好，日常游戏与视频会议可用";
            else if (ping <= 100) latency = "到测速节点延迟略高，游戏可能感知卡顿，建议靠近路由器或用网线";
            else latency = "到测速节点延迟偏高，建议检查本机网络或切换到更近的测速节点";
            string uploadPart = uploadFailed ? "上传测速不可用（节点未返回数据）" :
                (up >= 20 ? "上传可满足高清直播 / 网盘同步" : (up >= 5 ? "上传可满足日常会议与社交分享" : "上传带宽较窄，大文件上传会较慢"));
            return video + "；" + latency + "；" + uploadPart + "。";
        }
    }
}
