using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    /// <summary>单个地址族（IPv4 / IPv6）的连通性检测结果。</summary>
    public sealed class DiagFamilyResult
    {
        public bool Done;
        public bool Supported;
        public string Ip = "";
        public string Isp = "";
        public string Location = "";
        public string TargetHost = "";
        public double BestMs = -1;
        public double AvgMs = -1;
        public double JitterMs = -1;
        public int SuccessCount;
        public int SampleCount;
        public string Error = "";

        public DiagFamilyResult Clone()
        {
            DiagFamilyResult c = new DiagFamilyResult();
            c.Done = Done; c.Supported = Supported; c.Ip = Ip; c.Isp = Isp; c.Location = Location;
            c.TargetHost = TargetHost; c.BestMs = BestMs; c.AvgMs = AvgMs; c.JitterMs = JitterMs;
            c.SuccessCount = SuccessCount; c.SampleCount = SampleCount; c.Error = Error;
            return c;
        }
    }

    /// <summary>常用服务 HTTPS HEAD 时延结果。</summary>
    public sealed class DiagServiceResult
    {
        public string Name = "";
        public string Host = "";
        public string Url = "";
        public bool Done;
        public double BestMs = -1;
        public int SuccessCount;
        public int Attempts = 3;
        public string Error = "";

        public DiagServiceResult Clone()
        {
            DiagServiceResult c = new DiagServiceResult();
            c.Name = Name; c.Host = Host; c.Url = Url; c.Done = Done; c.BestMs = BestMs;
            c.SuccessCount = SuccessCount; c.Attempts = Attempts; c.Error = Error;
            return c;
        }
    }

    /// <summary>游戏 / 视频 / 直播 / 网页低时延结果。</summary>
    public sealed class DiagLowLatencyResult
    {
        public string Category = "";
        public string Name = "";
        public string Host = "";
        public string Url = "";
        public string ProbeKind = "tcp";
        public bool Done;
        public double BestMs = -1;
        public double AvgMs = -1;
        public double JitterMs = -1;
        public int SuccessCount;
        public int Attempts = 5;
        public string Error = "";

        public DiagLowLatencyResult Clone()
        {
            DiagLowLatencyResult c = new DiagLowLatencyResult();
            c.Category = Category; c.Name = Name; c.Host = Host; c.Url = Url; c.ProbeKind = ProbeKind;
            c.Done = Done; c.BestMs = BestMs; c.AvgMs = AvgMs; c.JitterMs = JitterMs;
            c.SuccessCount = SuccessCount; c.Attempts = Attempts; c.Error = Error;
            return c;
        }
    }

    /// <summary>IPv4/IPv6 双栈检测 + 连接质量评分 + 常用服务时延 + 游戏 / 视频 / 直播 / 网页低时延的完整报告。</summary>
    public sealed class DualStackReport
    {
        public DiagFamilyResult IPv4 = new DiagFamilyResult();
        public DiagFamilyResult IPv6 = new DiagFamilyResult();
        public List<DiagServiceResult> Services = new List<DiagServiceResult>();
        public List<DiagLowLatencyResult> LowLatency = new List<DiagLowLatencyResult>();
        public bool FamiliesDone;
        public bool ServicesDone;
        public bool LowLatencyDone;
        public bool Done;
        public bool Cancelled;
        public string ConnectionType = "";
        public string ConnectionDetail = "";
        public int Score;
        public string ScoreLevel = "";
        public string ScoreNote = "";
        public string Stage = "";
        public double Progress;
        public string LocalNetworkName = "";
        public DateTime CheckedAt = DateTime.MinValue;

        public DualStackReport Clone()
        {
            DualStackReport c = new DualStackReport();
            c.IPv4 = IPv4 != null ? IPv4.Clone() : new DiagFamilyResult();
            c.IPv6 = IPv6 != null ? IPv6.Clone() : new DiagFamilyResult();
            if (Services != null)
            {
                for (int i = 0; i < Services.Count; i++)
                    if (Services[i] != null) c.Services.Add(Services[i].Clone());
            }
            if (LowLatency != null)
            {
                for (int i = 0; i < LowLatency.Count; i++)
                    if (LowLatency[i] != null) c.LowLatency.Add(LowLatency[i].Clone());
            }
            c.FamiliesDone = FamiliesDone; c.ServicesDone = ServicesDone; c.LowLatencyDone = LowLatencyDone;
            c.Done = Done; c.Cancelled = Cancelled;
            c.ConnectionType = ConnectionType; c.ConnectionDetail = ConnectionDetail;
            c.Score = Score; c.ScoreLevel = ScoreLevel; c.ScoreNote = ScoreNote;
            c.Stage = Stage; c.Progress = Progress; c.LocalNetworkName = LocalNetworkName; c.CheckedAt = CheckedAt;
            return c;
        }
    }

    /// <summary>
    /// 掌外网络双栈与诊断引擎（纯 C#，无第三方库）：
    ///   · 参考便民查询网 IPv4/IPv6 双栈检测思路：并行探测多个 IPv4 / IPv6 专用目标，按“最快延迟 + 协议完整度”计算 0-100 连接质量评分；
    ///   · 每个地址族强制使用对应协议族（IPv4 仅 A 记录、IPv6 仅 AAAA 记录）建立 HTTPS 连接，严格校验证书与 TLS 1.2+；
    ///   · 选中最快目标后 1 次预热 + 4 次复用连接的 HTTPS 采样，统计最快/平均/抖动/成功率，并解析 IP、运营商、归属地；
    ///   · 常用服务时延（腾讯 / 百度 / 抖音 / 淘宝）HTTPS HEAD，每个站点 3 次取最快，参考便民查询网与花瓣测速的体验指标；
    ///   · 游戏低时延（热门游戏官方服务边缘 TCP 443 握手 5 次采样，统计最快 / 平均 / 抖动 / 失败比例）与视频 / 直播 / 网页首包时延，参考花瓣测速的游戏 / 视频 / 直播 / 网页测速维度；
    ///   · 仅访问公开 HTTPS / TCP 探测接口，不上报测速结果或设备信息。
    /// </summary>
    public sealed class NetworkDiagnosticsRunner
    {
        private const string UserAgent = "ZhangwaiHub/1.0.11";
        private const int ProbeTimeoutMs = 4000;
        private const int SampleCount = 4;
        private const int ServiceTimeoutMs = 3000;
        private const int ServiceAttempts = 3;
        private const int GameAttempts = 5;
        private const int GameConnectTimeoutMs = 1500;

        private static readonly string[] IPv4Targets = new string[]
        {
            "https://myip.ipip.net/",
            "https://www.taobao.com/favicon.ico",
            "https://game.qq.com/favicon.ico",
            "https://v4.ident.me/",
            "https://ipv4.icanhazip.com/",
            "https://ipv4.ip.sb/",
            "https://api4.ipify.org/"
        };

        private static readonly string[] IPv6Targets = new string[]
        {
            "https://myip.ipip.net/",
            "https://www.taobao.com/favicon.ico",
            "https://game.qq.com/favicon.ico",
            "https://api6.ipify.org/",
            "https://v6.ident.me/",
            "https://ipv6.icanhazip.com/",
            "https://ipv6.ip.sb/"
        };

        private static bool IsServiceLatencyTarget(string url)
        {
            return url != null && url.IndexOf("/favicon.ico", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private sealed class ServiceDefinition
        {
            public string Name;
            public string Host;
            public string Url;
            public ServiceDefinition(string name, string host, string url) { Name = name; Host = host; Url = url; }
        }

        private static readonly ServiceDefinition[] ServiceDefinitions = new ServiceDefinition[]
        {
            new ServiceDefinition("腾讯", "game.qq.com", "https://game.qq.com/favicon.ico"),
            new ServiceDefinition("百度", "www.baidu.com", "https://www.baidu.com/favicon.ico"),
            new ServiceDefinition("抖音", "lf1-cdn-tos.bytegoofy.com", "https://lf1-cdn-tos.bytegoofy.com/goofy/ies/douyin_web/public/favicon.ico"),
            new ServiceDefinition("淘宝", "www.taobao.com", "https://www.taobao.com/favicon.ico")
        };

        private sealed class GameDefinition
        {
            public string Name;
            public string Host;
            public GameDefinition(string name, string host) { Name = name; Host = host; }
        }

        private static readonly GameDefinition[] GameDefinitions = new GameDefinition[]
        {
            new GameDefinition("王者荣耀", "pvp.qq.com"),
            new GameDefinition("和平精英", "gp.qq.com"),
            new GameDefinition("英雄联盟", "lol.qq.com"),
            new GameDefinition("原神", "ys.mihoyo.com"),
            new GameDefinition("永劫无间", "www.yjwujian.cn"),
            new GameDefinition("梦幻西游", "xyq.163.com")
        };

        private sealed class ScenarioDefinition
        {
            public string Category;
            public string Name;
            public string Host;
            public string Url;
            public ScenarioDefinition(string category, string name, string host, string url)
            { Category = category; Name = name; Host = host; Url = url; }
        }

        private static readonly ScenarioDefinition[] ScenarioDefinitions = new ScenarioDefinition[]
        {
            new ScenarioDefinition("视频", "腾讯视频", "v.qq.com", "https://v.qq.com/favicon.ico"),
            new ScenarioDefinition("视频", "哔哩哔哩", "www.bilibili.com", "https://www.bilibili.com/favicon.ico"),
            new ScenarioDefinition("直播", "斗鱼", "www.douyu.com", "https://www.douyu.com/favicon.ico"),
            new ScenarioDefinition("直播", "虎牙", "www.huya.com", "https://www.huya.com/favicon.ico"),
            new ScenarioDefinition("网页", "百度", "www.baidu.com", "https://www.baidu.com/favicon.ico"),
            new ScenarioDefinition("网页", "淘宝", "www.taobao.com", "https://www.taobao.com/favicon.ico")
        };

        private sealed class CandidateResult
        {
            public bool Ok;
            public double Ms = -1;
            public string Ip = "";
            public string Isp = "";
            public string Location = "";
            public string Error = "";
            public string Url = "";
            public string Host = "";
            public int Port = 443;
            public string PathAndQuery = "/";
        }

        private sealed class HttpResult
        {
            public int Status;
            public string Body = "";
            public double Ms;
            public bool CloseAfter;
        }

        private sealed class FormalResult
        {
            public bool Ok;
            public double Best = -1;
            public double Avg = -1;
            public double Jitter = -1;
            public int Success;
            public int Samples = SampleCount;
            public string Error = "";
        }

        private readonly object _gate = new object();
        private volatile bool _cancel;

        public void Cancel() { _cancel = true; }

        private static void EnsureTls()
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288; }
            catch { try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { } }
            try { ServicePointManager.ServerCertificateValidationCallback = null; } catch { }
        }

        private void Emit(DualStackReport report, Action<DualStackReport> cb)
        {
            if (cb == null) return;
            DualStackReport c;
            lock (_gate) { c = report.Clone(); }
            try { cb(c); } catch { }
        }

        private void Update(DualStackReport report, Action<DualStackReport> cb, Action<DualStackReport> mutate)
        {
            lock (_gate)
            {
                if (mutate != null) mutate(report);
            }
            Emit(report, cb);
        }

        public DualStackReport Run(string localNetworkName, Action<DualStackReport> onProgress)
        {
            DualStackReport report = new DualStackReport();
            report.LocalNetworkName = localNetworkName ?? "";
            report.Stage = "正在并行探测 IPv4 / IPv6 连通性…";
            report.Progress = 4;
            for (int i = 0; i < ServiceDefinitions.Length; i++)
            {
                ServiceDefinition d = ServiceDefinitions[i];
                report.Services.Add(new DiagServiceResult { Name = d.Name, Host = d.Host, Url = d.Url, Attempts = ServiceAttempts });
            }
            for (int i = 0; i < GameDefinitions.Length; i++)
            {
                GameDefinition g = GameDefinitions[i];
                report.LowLatency.Add(new DiagLowLatencyResult
                {
                    Category = "游戏", Name = g.Name, Host = g.Host, ProbeKind = "tcp", Attempts = GameAttempts
                });
            }
            for (int i = 0; i < ScenarioDefinitions.Length; i++)
            {
                ScenarioDefinition s = ScenarioDefinitions[i];
                report.LowLatency.Add(new DiagLowLatencyResult
                {
                    Category = s.Category, Name = s.Name, Host = s.Host, Url = s.Url, ProbeKind = "head", Attempts = ServiceAttempts
                });
            }
            Emit(report, onProgress);

            Thread t4 = new Thread(delegate() { ProbeFamily(report, false, onProgress); });
            Thread t6 = new Thread(delegate() { ProbeFamily(report, true, onProgress); });
            t4.IsBackground = true; t6.IsBackground = true;
            t4.Start(); t6.Start();
            t4.Join(26000); t6.Join(26000);

            if (_cancel)
            {
                lock (_gate)
                {
                    report.Cancelled = true;
                    report.Done = true;
                    report.Stage = "检测已停止";
                }
                return report.Clone();
            }

            Update(report, onProgress, delegate(DualStackReport r)
            {
                r.FamiliesDone = true;
                Summarize(r);
                r.Progress = 52;
                r.Stage = "正在测试常用服务并测量游戏 / 视频 / 直播 / 网页低时延…";
            });

            List<Thread> workers = new List<Thread>();
            for (int i = 0; i < ServiceDefinitions.Length; i++)
            {
                int idx = i;
                Thread t = new Thread(delegate() { ProbeService(report, idx, onProgress); });
                t.IsBackground = true;
                workers.Add(t);
                t.Start();
            }
            // 低时延测量降低并发，避免大量线程同时握手/MS 级调度误差；常用服务仍并行
            Thread gameThread = new Thread(delegate()
            {
                for (int i = 0; i < GameDefinitions.Length; i++)
                {
                    if (_cancel) break;
                    ProbeGame(report, i, onProgress);
                }
            });
            gameThread.IsBackground = true;
            workers.Add(gameThread);
            gameThread.Start();
            for (int c = 0; c < 3; c++)
            {
                int cat = c;
                Thread t = new Thread(delegate()
                {
                    for (int j = 0; j < 2; j++)
                    {
                        if (_cancel) break;
                        int sIdx = cat * 2 + j;
                        ScenarioDefinition def = ScenarioDefinitions[sIdx];
                        ProbeLowLatencyHead(report, GameDefinitions.Length + sIdx, def, onProgress);
                    }
                });
                t.IsBackground = true;
                workers.Add(t);
                t.Start();
            }
            for (int i = 0; i < workers.Count; i++) workers[i].Join(13000);

            if (_cancel)
            {
                lock (_gate)
                {
                    report.Cancelled = true;
                    report.Done = true;
                    report.Stage = "检测已停止";
                }
                return report.Clone();
            }

            Update(report, onProgress, delegate(DualStackReport r)
            {
                r.ServicesDone = true;
                r.LowLatencyDone = true;
                r.Done = true;
                r.Progress = 100;
                r.CheckedAt = DateTime.Now;
                r.Stage = "检测完成";
            });
            return report.Clone();
        }

        private void ProbeFamily(DualStackReport report, bool ipv6, Action<DualStackReport> onProgress)
        {
            string[] urls = ipv6 ? IPv6Targets : IPv4Targets;
            AddressFamily family = ipv6 ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork;
            CandidateResult[] probes = new CandidateResult[urls.Length];
            Thread[] workers = new Thread[urls.Length];
            for (int i = 0; i < urls.Length; i++)
            {
                int idx = i;
                workers[i] = new Thread(delegate()
                {
                    probes[idx] = ProbeCandidate(urls[idx], family);
                });
                workers[i].IsBackground = true;
                workers[i].Start();
            }
            for (int i = 0; i < workers.Length; i++) workers[i].Join(ProbeTimeoutMs + 1800);

            List<CandidateResult> ok = new List<CandidateResult>();
            lock (_gate)
            {
                for (int i = 0; i < probes.Length; i++)
                    if (probes[i] != null && probes[i].Ok) ok.Add(probes[i]);
            }
            ok.Sort(delegate(CandidateResult a, CandidateResult b) { return a.Ms.CompareTo(b.Ms); });

            if (_cancel || ok.Count == 0)
            {
                DiagFamilyResult empty = new DiagFamilyResult();
                empty.Done = true;
                empty.Supported = false;
                empty.Error = _cancel ? "已停止检测" : ("未检测到 " + (ipv6 ? "IPv6" : "IPv4") + " 公网连接");
                Update(report, onProgress, delegate(DualStackReport r)
                {
                    if (ipv6) r.IPv6 = empty; else r.IPv4 = empty;
                    r.Progress = Math.Min(48, r.Progress + 18);
                    r.Stage = (ipv6 ? "IPv6" : "IPv4") + " 连通性检测完成";
                });
                return;
            }

            FormalResult formal = null;
            CandidateResult chosen = null;
            for (int i = 0; i < ok.Count; i++)
            {
                if (_cancel) break;
                FormalResult fr = MeasureFormal(ok[i], family);
                if (fr.Ok) { formal = fr; chosen = ok[i]; break; }
            }
            if (formal == null || chosen == null || _cancel)
            {
                DiagFamilyResult failed = new DiagFamilyResult();
                failed.Done = true;
                failed.Supported = false;
                failed.Error = _cancel ? "已停止检测" : "公网地址可达，但 HTTPS 延迟采样失败";
                Update(report, onProgress, delegate(DualStackReport r)
                {
                    if (ipv6) r.IPv6 = failed; else r.IPv4 = failed;
                    r.Progress = Math.Min(48, r.Progress + 18);
                });
                return;
            }

            string ip = chosen.Ip;
            string loc = chosen.Location;
            string isp = chosen.Isp;
            if (string.IsNullOrEmpty(ip) || string.IsNullOrEmpty(loc))
            {
                for (int i = 0; i < ok.Count && string.IsNullOrEmpty(ip); i++)
                    if (!string.IsNullOrEmpty(ok[i].Ip)) ip = ok[i].Ip;
            }
            if (!string.IsNullOrEmpty(ip) && (string.IsNullOrEmpty(loc) || string.IsNullOrEmpty(isp)))
            {
                string gLoc, gIsp;
                ResolveGeo(ip, family, out gLoc, out gIsp);
                if (string.IsNullOrEmpty(loc) && !string.IsNullOrEmpty(gLoc)) loc = gLoc;
                if (string.IsNullOrEmpty(isp) && !string.IsNullOrEmpty(gIsp)) isp = gIsp;
            }
            if (string.IsNullOrEmpty(loc)) loc = "未知";
            if (string.IsNullOrEmpty(isp)) isp = "未知";

            DiagFamilyResult done = new DiagFamilyResult();
            done.Done = true;
            done.Supported = true;
            done.Ip = ip ?? "";
            done.Isp = isp;
            done.Location = loc;
            done.TargetHost = chosen.Host;
            done.BestMs = formal.Best;
            done.AvgMs = formal.Avg;
            done.JitterMs = formal.Jitter;
            done.SuccessCount = formal.Success;
            done.SampleCount = formal.Samples;
            done.Error = "";
            Update(report, onProgress, delegate(DualStackReport r)
            {
                if (ipv6) r.IPv6 = done; else r.IPv4 = done;
                r.Progress = Math.Min(49, r.Progress + 18);
                r.Stage = (ipv6 ? "IPv6" : "IPv4") + " 连通性检测完成";
            });
        }

        private CandidateResult ProbeCandidate(string url, AddressFamily family)
        {
            CandidateResult cr = new CandidateResult();
            cr.Url = url;
            try
            {
                Uri uri = new Uri(url);
                cr.Host = uri.Host;
                cr.Port = uri.Port;
                cr.PathAndQuery = string.IsNullOrEmpty(uri.PathAndQuery) ? "/" : uri.PathAndQuery;
                Stopwatch sw = Stopwatch.StartNew();
                using (FamilyHttpSession sess = new FamilyHttpSession(uri.Host, uri.Port, family, ProbeTimeoutMs))
                {
                    sess.Open();
                    HttpResult res = sess.Send("GET", cr.PathAndQuery, false);
                    sw.Stop();
                    bool serviceProbe = IsServiceLatencyTarget(url);
                    if (serviceProbe)
                    {
                        // 国内大站点边缘 favicon 作为低延迟参考目标（仅强制地址族，不解析返回内容）
                        if (res.Status < 200 || res.Status >= 400) throw new IOException("HTTP " + res.Status.ToString(CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        if (res.Status < 200 || res.Status >= 300) throw new IOException("HTTP " + res.Status.ToString(CultureInfo.InvariantCulture));
                        string ip, isp, loc;
                        if (!TryParseEcho(url, res.Body, family, out ip, out isp, out loc))
                            throw new IOException("返回内容校验失败");
                        cr.Ip = ip;
                        cr.Isp = isp;
                        cr.Location = loc;
                    }
                    cr.Ok = true;
                    cr.Ms = sw.Elapsed.TotalMilliseconds;
                }
            }
            catch (Exception ex)
            {
                cr.Ok = false;
                cr.Error = ShortError(ex);
            }
            return cr;
        }

        private static string ShortError(Exception ex)
        {
            if (ex == null) return "";
            string m = ex.Message ?? ex.GetType().Name;
            if (ex.InnerException != null && ex.InnerException.Message != null && ex.InnerException.Message.Length > 0)
                m = ex.InnerException.Message;
            return m.Length > 80 ? m.Substring(0, 80) : m;
        }

        private static bool TryParseEcho(string url, string body, AddressFamily family, out string ip, out string isp, out string loc)
        {
            ip = ""; isp = ""; loc = "";
            if (string.IsNullOrEmpty(body)) return false;
            Uri uri;
            Uri.TryCreate(url, UriKind.Absolute, out uri);
            string host = uri != null ? uri.Host.ToLowerInvariant() : "";
            if (host == "myip.ipip.net")
            {
                if (!ParseIpip(body, out ip, out loc, out isp)) return false;
                return IsFamilyIp(ip, family);
            }
            string text = body.Trim();
            int nl = text.IndexOf('\n');
            if (nl >= 0) text = text.Substring(0, nl).Trim();
            if (text.Length > 80) return false;
            IPAddress parsed;
            if (!IPAddress.TryParse(text, out parsed)) return false;
            if (parsed.AddressFamily != family) return false;
            ip = text;
            return true;
        }

        private static bool IsFamilyIp(string text, AddressFamily family)
        {
            IPAddress ip;
            if (string.IsNullOrEmpty(text) || !IPAddress.TryParse(text.Trim(), out ip)) return false;
            return ip.AddressFamily == family;
        }

        private static bool ParseIpip(string body, out string ip, out string location, out string isp)
        {
            ip = ""; location = ""; isp = "";
            if (string.IsNullOrEmpty(body)) return false;
            int idx = body.IndexOf("当前 IP：", StringComparison.Ordinal);
            if (idx < 0) idx = body.IndexOf("当前IP：", StringComparison.Ordinal);
            if (idx < 0) idx = body.IndexOf("IP", StringComparison.Ordinal);
            if (idx < 0) return false;
            int colon = body.IndexOf('：', idx);
            if (colon < 0) colon = body.IndexOf(':', idx);
            string after = colon >= 0 ? body.Substring(colon + 1) : body.Substring(idx);
            after = after.TrimStart();
            int sp = 0;
            while (sp < after.Length && !char.IsWhiteSpace(after[sp])) sp++;
            if (sp <= 0) return false;
            ip = after.Substring(0, sp).Trim();
            IPAddress addr;
            if (!IPAddress.TryParse(ip, out addr)) return false;
            int from = after.IndexOf("来自于：", StringComparison.Ordinal);
            if (from < 0) from = after.IndexOf("来自于:", StringComparison.Ordinal);
            if (from >= 0)
            {
                string rest = after.Substring(from + 4).Trim();
                string[] parts = rest.Split(new char[] { ' ', '\t', '\r', '\n', '\u3000' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 1)
                {
                    isp = parts[parts.Length - 1];
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < parts.Length - 1; i++)
                    {
                        if (sb.Length > 0) sb.Append(' ');
                        sb.Append(parts[i]);
                    }
                    location = sb.ToString();
                }
            }
            if (location.Length == 0) location = "未知";
            if (isp.Length == 0) isp = "未知";
            return true;
        }

        private FormalResult MeasureFormal(CandidateResult cand, AddressFamily family)
        {
            FormalResult fr = new FormalResult();
            List<double> samples = new List<double>();
            try
            {
                Uri uri = new Uri(cand.Url);
                string basePath = string.IsNullOrEmpty(uri.PathAndQuery) ? "/" : uri.PathAndQuery;
                FamilyHttpSession sess = null;
                try
                {
                    // 预热一次，建立连接与 TLS 会话，不计入样本
                    try
                    {
                        sess = new FamilyHttpSession(uri.Host, uri.Port, family, ProbeTimeoutMs);
                        sess.Open();
                        string warmPath = AppendNonce(basePath);
                        HttpResult wr = sess.Send("GET", warmPath, true);
                        if (wr.Status < 200 || wr.Status >= 400) { sess.Dispose(); sess = null; }
                        else if (wr.CloseAfter) { sess.Dispose(); sess = null; }
                    }
                    catch
                    {
                        if (sess != null) { try { sess.Dispose(); } catch { } sess = null; }
                    }

                    for (int i = 0; i < SampleCount; i++)
                    {
                        if (_cancel) break;
                        bool got = false;
                        for (int retry = 0; retry < 2 && !got; retry++)
                        {
                            try
                            {
                                if (sess == null)
                                {
                                    sess = new FamilyHttpSession(uri.Host, uri.Port, family, ProbeTimeoutMs);
                                    sess.Open();
                                }
                                HttpResult res = sess.Send("GET", AppendNonce(basePath), true);
                                if (res.Status < 200 || res.Status >= 400) throw new IOException("HTTP " + res.Status.ToString(CultureInfo.InvariantCulture));
                                if (res.Status >= 200 && res.Status < 300 && string.IsNullOrEmpty(res.Body)) throw new IOException("空响应");
                                samples.Add(res.Ms);
                                got = true;
                                if (res.CloseAfter) { sess.Dispose(); sess = null; }
                            }
                            catch
                            {
                                if (sess != null) { try { sess.Dispose(); } catch { } sess = null; }
                            }
                        }
                    }
                }
                finally
                {
                    if (sess != null) { try { sess.Dispose(); } catch { } }
                }
            }
            catch (Exception ex)
            {
                fr.Error = ShortError(ex);
            }
            fr.Success = samples.Count;
            fr.Samples = SampleCount;
            if (samples.Count > 0)
            {
                double best = double.MaxValue, sum = 0;
                for (int i = 0; i < samples.Count; i++) { if (samples[i] < best) best = samples[i]; sum += samples[i]; }
                double jitterSum = 0;
                for (int i = 1; i < samples.Count; i++) jitterSum += Math.Abs(samples[i] - samples[i - 1]);
                fr.Ok = true;
                fr.Best = best;
                fr.Avg = sum / samples.Count;
                fr.Jitter = samples.Count > 1 ? jitterSum / (samples.Count - 1) : 0;
            }
            return fr;
        }

        private static string AppendNonce(string pathAndQuery)
        {
            string sep = pathAndQuery.IndexOf('?') >= 0 ? "&" : "?";
            return pathAndQuery + sep + "_zwts=" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
        }

        private void ResolveGeo(string ip, AddressFamily family, out string location, out string isp)
        {
            location = ""; isp = "";
            if (string.IsNullOrEmpty(ip)) return;
            try
            {
                using (FamilyHttpSession sess = new FamilyHttpSession("myip.ipip.net", 443, family, 3500))
                {
                    sess.Open();
                    HttpResult res = sess.Send("GET", "/?_zwts=" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture), false);
                    if (res.Status >= 200 && res.Status < 400)
                    {
                        string gotIp, loc, isp2;
                        if (ParseIpip(res.Body, out gotIp, out loc, out isp2) && string.Equals(gotIp, ip, StringComparison.OrdinalIgnoreCase))
                        {
                            location = loc;
                            isp = isp2;
                            if (!string.IsNullOrEmpty(location) && location != "未知") return;
                        }
                    }
                }
            }
            catch { }
            try
            {
                string url = "https://ipwho.is/" + ip + "?lang=zh-CN";
                string json = HttpGetText(url, 4000);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.DeserializeObject(json) as Dictionary<string, object>;
                if (root == null) return;
                object okObj;
                if (root.TryGetValue("success", out okObj) && okObj is bool && !((bool)okObj)) return;
                string country = GetDictString(root, "country");
                string region = GetDictString(root, "region");
                string city = GetDictString(root, "city");
                string loc = JoinParts(country, region, city);
                string ispText = "";
                object connObj;
                if (root.TryGetValue("connection", out connObj))
                {
                    Dictionary<string, object> conn = connObj as Dictionary<string, object>;
                    if (conn != null)
                    {
                        ispText = GetDictString(conn, "isp");
                        if (string.IsNullOrEmpty(ispText)) ispText = GetDictString(conn, "org");
                    }
                }
                if (!string.IsNullOrEmpty(loc)) location = loc;
                if (!string.IsNullOrEmpty(ispText)) isp = ispText;
            }
            catch { }
        }

        private static string GetDictString(Dictionary<string, object> d, string key)
        {
            if (d == null) return "";
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return "";
            return v.ToString();
        }

        private static string JoinParts(params string[] parts)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                string s = (parts[i] ?? "").Trim();
                if (s.Length == 0) continue;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(s);
            }
            return sb.ToString();
        }

        private static string HttpGetText(string url, int timeoutMs)
        {
            EnsureTls();
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Proxy = null;
            req.KeepAlive = false;
            req.AllowAutoRedirect = true;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = UserAgent;
            req.Accept = "application/json, text/plain, */*";
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private void ProbeService(DualStackReport report, int index, Action<DualStackReport> onProgress)
        {
            ServiceDefinition def = ServiceDefinitions[index];
            double best = -1;
            int success = 0;
            string error = "";
            for (int attempt = 0; attempt < ServiceAttempts; attempt++)
            {
                if (_cancel) break;
                double ms;
                bool ok = ProbeHead(def.Url, out ms, out error);
                if (ok)
                {
                    success++;
                    if (best < 0 || ms < best) best = ms;
                }
            }
            DiagServiceResult res = new DiagServiceResult();
            res.Name = def.Name; res.Host = def.Host; res.Url = def.Url;
            res.Done = true; res.BestMs = success > 0 ? best : -1;
            res.SuccessCount = success; res.Attempts = ServiceAttempts;
            res.Error = success > 0 ? "" : error;
            Update(report, onProgress, delegate(DualStackReport r)
            {
                while (r.Services.Count <= index)
                {
                    ServiceDefinition d = ServiceDefinitions[r.Services.Count];
                    r.Services.Add(new DiagServiceResult { Name = d.Name, Host = d.Host, Url = d.Url, Attempts = ServiceAttempts });
                }
                r.Services[index] = res;
                RecalcProgress(r);
            });
        }

        private static void RecalcProgress(DualStackReport r)
        {
            int done = 0;
            int total = ServiceDefinitions.Length + GameDefinitions.Length + ScenarioDefinitions.Length;
            for (int i = 0; i < r.Services.Count; i++) if (r.Services[i] != null && r.Services[i].Done) done++;
            for (int i = 0; i < r.LowLatency.Count; i++) if (r.LowLatency[i] != null && r.LowLatency[i].Done) done++;
            r.Progress = 52 + 46.0 * done / Math.Max(1, total);
        }

        private static void ComputeLatencyStats(List<double> samples, out double best, out double avg, out double jitter)
        {
            best = -1; avg = -1; jitter = -1;
            if (samples == null || samples.Count == 0) return;
            double min = double.MaxValue, sum = 0;
            for (int i = 0; i < samples.Count; i++)
            {
                if (samples[i] < min) min = samples[i];
                sum += samples[i];
            }
            best = min;
            avg = sum / samples.Count;
            if (samples.Count > 1)
            {
                double jit = 0;
                for (int i = 1; i < samples.Count; i++) jit += Math.Abs(samples[i] - samples[i - 1]);
                jitter = jit / (samples.Count - 1);
            }
            else jitter = 0;
        }

        private static bool TcpHandshakeOnce(IPAddress addr, int port, int timeoutMs, out double ms, out string error)
        {
            ms = -1; error = "";
            TcpClient tcp = null;
            try
            {
                Stopwatch sw = Stopwatch.StartNew();
                tcp = new TcpClient(addr.AddressFamily);
                IAsyncResult ar = tcp.BeginConnect(addr, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs))
                {
                    error = "连接超时";
                    return false;
                }
                tcp.EndConnect(ar);
                sw.Stop();
                ms = sw.Elapsed.TotalMilliseconds;
                return true;
            }
            catch (Exception ex)
            {
                error = ShortError(ex);
                return false;
            }
            finally
            {
                try { if (tcp != null) tcp.Close(); } catch { }
            }
        }

        private void MeasureTcpHandshake(string host, int port, int attempts, int timeoutMs,
            out double best, out double avg, out double jitter, out int success, out int sampledAttempts, out string error)
        {
            best = -1; avg = -1; jitter = -1; success = 0; sampledAttempts = 0; error = "";
            if (_cancel) { error = "已停止检测"; return; }
            List<double> samples = new List<double>();
            IPAddress[] all;
            try { all = Dns.GetHostAddresses(host); }
            catch (Exception ex) { error = ShortError(ex); return; }
            List<IPAddress> addrs = new List<IPAddress>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null || IPAddress.IsLoopback(all[i])) continue;
                bool dup = false;
                for (int j = 0; j < addrs.Count; j++) if (addrs[j].Equals(all[i])) { dup = true; break; }
                if (!dup) addrs.Add(all[i]);
            }
            if (addrs.Count == 0) { error = "未解析到可用地址"; return; }

            // 并行探测解析到的每个地址（IPv4 / IPv6），选握手最快的地址再做正式采样
            bool[] probeOk = new bool[addrs.Count];
            double[] probeMs = new double[addrs.Count];
            string[] probeErr = new string[addrs.Count];
            Thread[] probeThreads = new Thread[addrs.Count];
            for (int i = 0; i < addrs.Count; i++)
            {
                int idx = i;
                probeThreads[i] = new Thread(delegate()
                {
                    double ms; string err;
                    probeOk[idx] = TcpHandshakeOnce(addrs[idx], port, timeoutMs, out ms, out err);
                    probeMs[idx] = ms; probeErr[idx] = err;
                });
                probeThreads[i].IsBackground = true;
                probeThreads[i].Start();
            }
            for (int i = 0; i < probeThreads.Length; i++) probeThreads[i].Join(timeoutMs + 600);

            int chosen = -1;
            double fastest = double.MaxValue;
            for (int i = 0; i < addrs.Count; i++)
            {
                if (probeOk[i] && probeMs[i] >= 0 && probeMs[i] < fastest) { fastest = probeMs[i]; chosen = i; }
                if (!probeOk[i] && string.IsNullOrEmpty(error)) error = probeErr[i] ?? "";
            }
            if (chosen < 0) { if (string.IsNullOrEmpty(error)) error = "TCP 连接失败"; return; }

            IPAddress target = addrs[chosen];
            for (int i = 0; i < attempts; i++)
            {
                if (_cancel) break;
                sampledAttempts++;
                double ms; string err;
                if (TcpHandshakeOnce(target, port, timeoutMs, out ms, out err))
                {
                    success++;
                    samples.Add(ms);
                }
                else if (string.IsNullOrEmpty(error)) error = err;
            }
            ComputeLatencyStats(samples, out best, out avg, out jitter);
        }

        private void ProbeGame(DualStackReport report, int index, Action<DualStackReport> onProgress)
        {
            GameDefinition def = GameDefinitions[index];
            double best, avg, jitter; int success, sampled; string err;
            MeasureTcpHandshake(def.Host, 443, GameAttempts, GameConnectTimeoutMs,
                out best, out avg, out jitter, out success, out sampled, out err);
            DiagLowLatencyResult res = new DiagLowLatencyResult();
            res.Category = "游戏"; res.Name = def.Name; res.Host = def.Host; res.ProbeKind = "tcp";
            res.Done = true; res.Attempts = GameAttempts; res.SuccessCount = success;
            res.BestMs = success > 0 ? best : -1;
            res.AvgMs = success > 0 ? avg : -1;
            res.JitterMs = success > 0 ? jitter : -1;
            res.Error = success > 0 ? "" : (string.IsNullOrEmpty(err) ? "连接失败" : err);
            Update(report, onProgress, delegate(DualStackReport r)
            {
                while (r.LowLatency.Count <= index)
                    r.LowLatency.Add(new DiagLowLatencyResult { Attempts = GameAttempts });
                r.LowLatency[index] = res;
                RecalcProgress(r);
            });
        }

        private void ProbeLowLatencyHead(DualStackReport report, int index, ScenarioDefinition def, Action<DualStackReport> onProgress)
        {
            List<double> samples = new List<double>();
            int sampled = 0;
            string err = "";
            for (int i = 0; i < ServiceAttempts; i++)
            {
                if (_cancel) break;
                sampled++;
                double ms; string e;
                if (ProbeHead(def.Url, out ms, out e))
                {
                    samples.Add(ms);
                }
                else if (string.IsNullOrEmpty(err)) err = e;
            }
            double best, avg, jitter;
            ComputeLatencyStats(samples, out best, out avg, out jitter);
            DiagLowLatencyResult res = new DiagLowLatencyResult();
            res.Category = def.Category; res.Name = def.Name; res.Host = def.Host; res.Url = def.Url; res.ProbeKind = "head";
            res.Done = true; res.Attempts = ServiceAttempts; res.SuccessCount = samples.Count;
            res.BestMs = samples.Count > 0 ? best : -1;
            res.AvgMs = samples.Count > 0 ? avg : -1;
            res.JitterMs = samples.Count > 0 ? jitter : -1;
            res.Error = samples.Count > 0 ? "" : (string.IsNullOrEmpty(err) ? "超时 / 不可达" : err);
            Update(report, onProgress, delegate(DualStackReport r)
            {
                while (r.LowLatency.Count <= index)
                    r.LowLatency.Add(new DiagLowLatencyResult { Attempts = ServiceAttempts });
                r.LowLatency[index] = res;
                RecalcProgress(r);
            });
        }

        private static bool ProbeHead(string url, out double ms, out string error)
        {
            ms = -1; error = "";
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                EnsureTls();
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "HEAD";
                req.Proxy = null;
                req.KeepAlive = false;
                req.AllowAutoRedirect = false;
                req.Timeout = ServiceTimeoutMs;
                req.ReadWriteTimeout = ServiceTimeoutMs;
                req.UserAgent = UserAgent;
                req.Accept = "*/*";
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    sw.Stop();
                    int code = (int)resp.StatusCode;
                    if (code >= 200 && code < 400) { ms = sw.Elapsed.TotalMilliseconds; return true; }
                    error = "HTTP " + code.ToString(CultureInfo.InvariantCulture);
                    return false;
                }
            }
            catch (WebException we)
            {
                sw.Stop();
                HttpWebResponse resp = we.Response as HttpWebResponse;
                if (resp != null)
                {
                    try
                    {
                        int code = (int)resp.StatusCode;
                        if (code >= 200 && code < 400)
                        {
                            ms = sw.Elapsed.TotalMilliseconds;
                            return true;
                        }
                        error = "HTTP " + code.ToString(CultureInfo.InvariantCulture);
                    }
                    finally { try { resp.Close(); } catch { } }
                    return false;
                }
                error = we.Status == WebExceptionStatus.Timeout ? "超时" : (we.Message ?? "请求失败");
                return false;
            }
            catch (Exception ex)
            {
                sw.Stop();
                error = ex.Message ?? "请求失败";
                return false;
            }
            finally { }
        }

        private static void Summarize(DualStackReport r)
        {
            bool v4 = r.IPv4 != null && r.IPv4.Supported;
            bool v6 = r.IPv6 != null && r.IPv6.Supported;
            if (v4 && v6)
            {
                r.ConnectionType = "双栈连接 (Dual Stack)";
                r.ConnectionDetail = "同时支持 IPv4 和 IPv6";
            }
            else if (v4)
            {
                r.ConnectionType = "IPv4 单栈连接";
                r.ConnectionDetail = "仅支持 IPv4，未检测到 IPv6";
            }
            else if (v6)
            {
                r.ConnectionType = "IPv6 单栈连接";
                r.ConnectionDetail = "仅支持 IPv6，未检测到 IPv4";
            }
            else
            {
                r.ConnectionType = "未检测到网络连接";
                r.ConnectionDetail = "IPv4 与 IPv6 均无法连通";
            }

            double minMs = double.MaxValue;
            if (v4 && r.IPv4.BestMs > 0 && r.IPv4.BestMs < minMs) minMs = r.IPv4.BestMs;
            if (v6 && r.IPv6.BestMs > 0 && r.IPv6.BestMs < minMs) minMs = r.IPv6.BestMs;
            if (minMs == double.MaxValue)
            {
                r.Score = 0;
                r.ScoreLevel = "不可用";
                r.ScoreNote = "未检测到可用的 IPv4 / IPv6 连接，请检查网络设置。";
                return;
            }
            // 与便民查询网一致的思路：最快延迟越低分越高（最高扣 88 分），单栈额外扣 12 分
            double score = 100.0 - Math.Min(88.0, minMs * 0.8);
            if (!(v4 && v6)) score -= 12.0;
            score = Math.Max(0.0, Math.Min(100.0, Math.Round(score)));
            r.Score = (int)score;
            if (r.Score >= 90) r.ScoreLevel = "优秀";
            else if (r.Score >= 75) r.ScoreLevel = "良好";
            else if (r.Score >= 60) r.ScoreLevel = "一般";
            else if (r.Score >= 40) r.ScoreLevel = "偏弱";
            else r.ScoreLevel = "较差";
            r.ScoreNote = (v4 && v6)
                ? "双栈能力完整，本项不扣分。"
                : "当前为单栈连接，协议完整度额外扣 12 分。";
        }

        // ------------------------------------------------------------------ 强制地址族的 HTTPS 客户端

        private sealed class FamilyHttpSession : IDisposable
        {
            private readonly string _host;
            private readonly int _port;
            private readonly AddressFamily _family;
            private readonly int _timeoutMs;
            private TcpClient _tcp;
            private SslStream _ssl;
            private byte[] _buf;
            private int _bufPos;
            private int _bufLen;
            private bool _closeAfter;
            private bool _disposed;

            public FamilyHttpSession(string host, int port, AddressFamily family, int timeoutMs)
            {
                _host = host;
                _port = port > 0 ? port : 443;
                _family = family;
                _timeoutMs = timeoutMs > 0 ? timeoutMs : 4000;
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                try { if (_ssl != null) _ssl.Dispose(); } catch { }
                try { if (_tcp != null) _tcp.Close(); } catch { }
                _ssl = null;
                _tcp = null;
            }

            public void Open()
            {
                if (_disposed) throw new ObjectDisposedException("FamilyHttpSession");
                IPAddress[] all = Dns.GetHostAddresses(_host);
                List<IPAddress> addrs = new List<IPAddress>();
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i].AddressFamily == _family && !IPAddress.IsLoopback(all[i])) addrs.Add(all[i]);
                }
                if (addrs.Count == 0)
                    throw new IOException("未解析到 " + (_family == AddressFamily.InterNetworkV6 ? "IPv6 (AAAA)" : "IPv4 (A)") + " 记录");

                Exception last = null;
                for (int i = 0; i < addrs.Count; i++)
                {
                    try
                    {
                        OpenAddress(addrs[i], true);
                        return;
                    }
                    catch (Exception ex1)
                    {
                        last = ex1;
                        CloseSocket();
                        try
                        {
                            OpenAddress(addrs[i], false);
                            return;
                        }
                        catch (Exception ex2) { last = ex2; CloseSocket(); }
                    }
                }
                string msg = last != null ? ShortError(last) : "连接失败";
                throw new IOException("HTTPS 连接失败：" + msg);
            }

            private void CloseSocket()
            {
                try { if (_ssl != null) _ssl.Dispose(); } catch { }
                try { if (_tcp != null) _tcp.Close(); } catch { }
                _ssl = null;
                _tcp = null;
                _bufPos = 0;
                _bufLen = 0;
            }

            private void OpenAddress(IPAddress addr, bool allowTls13)
            {
                _tcp = new TcpClient(addr.AddressFamily);
                IAsyncResult ar = _tcp.BeginConnect(addr, _port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(_timeoutMs))
                {
                    throw new TimeoutException("连接超时");
                }
                _tcp.EndConnect(ar);
                _tcp.NoDelay = true;
                try
                {
                    _tcp.Client.ReceiveTimeout = _timeoutMs;
                    _tcp.Client.SendTimeout = _timeoutMs;
                }
                catch { }
                _ssl = new SslStream(_tcp.GetStream(), false);
                SslProtocols protocols = SslProtocols.Tls12;
                if (allowTls13) protocols = (SslProtocols)((int)SslProtocols.Tls12 | 12288);
                IAsyncResult tls = _ssl.BeginAuthenticateAsClient(_host, null, protocols, true, null, null);
                if (!tls.AsyncWaitHandle.WaitOne(_timeoutMs))
                {
                    throw new TimeoutException("TLS 握手超时");
                }
                _ssl.EndAuthenticateAsClient(tls);
                _buf = new byte[8192];
                _bufPos = 0;
                _bufLen = 0;
                _closeAfter = false;
            }

            public HttpResult Send(string method, string pathAndQuery, bool keepAlive)
            {
                if (_ssl == null) throw new IOException("连接未建立");
                _closeAfter = false;
                string path = string.IsNullOrEmpty(pathAndQuery) ? "/" : pathAndQuery;
                string hostHeader = _host.IndexOf(':') >= 0 && !_host.StartsWith("[", StringComparison.Ordinal)
                    ? "[" + _host + "]" : _host;
                StringBuilder sb = new StringBuilder();
                sb.Append(method).Append(' ').Append(path).Append(" HTTP/1.1\r\n");
                sb.Append("Host: ").Append(hostHeader).Append("\r\n");
                sb.Append("User-Agent: ").Append(UserAgent).Append("\r\n");
                sb.Append("Accept: */*\r\n");
                sb.Append("Accept-Encoding: identity\r\n");
                sb.Append("Cache-Control: no-cache\r\n");
                sb.Append("Connection: ").Append(keepAlive ? "keep-alive" : "close").Append("\r\n\r\n");
                byte[] reqBytes = Encoding.ASCII.GetBytes(sb.ToString());
                Stopwatch sw = Stopwatch.StartNew();
                _ssl.Write(reqBytes, 0, reqBytes.Length);
                _ssl.Flush();
                string headers = ReadHeaderBlock(16384);
                double headerMs = sw.Elapsed.TotalMilliseconds;

                string[] lines = headers.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                if (lines.Length == 0) throw new IOException("空响应");
                string[] statusParts = lines[0].Split(' ');
                if (statusParts.Length < 2) throw new IOException("响应状态无效");
                int status;
                if (!int.TryParse(statusParts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out status))
                    throw new IOException("响应状态无效");
                long contentLength = -1;
                bool chunked = false;
                bool connClose = false;
                for (int i = 1; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (line.Length == 0) continue;
                    int colon = line.IndexOf(':');
                    if (colon <= 0) continue;
                    string name = line.Substring(0, colon).Trim().ToLowerInvariant();
                    string val = line.Substring(colon + 1).Trim();
                    if (name == "content-length")
                    {
                        long cl;
                        if (long.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out cl)) contentLength = cl;
                    }
                    else if (name == "transfer-encoding" && val.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0)
                        chunked = true;
                    else if (name == "connection" && val.IndexOf("close", StringComparison.OrdinalIgnoreCase) >= 0)
                        connClose = true;
                }

                string body = "";
                if (string.Equals(method, "HEAD", StringComparison.OrdinalIgnoreCase))
                {
                    _closeAfter = true;
                }
                else if (status >= 200 && status < 300 || status == 304)
                {
                    if (status == 204 || status == 304) { }
                    else if (chunked) body = ReadChunkedBody(65536);
                    else if (contentLength >= 0)
                    {
                        if (contentLength > 65536)
                        {
                            body = ReadFixedBody(4096);
                            _closeAfter = true;
                        }
                        else body = ReadFixedBody((int)contentLength);
                    }
                    else
                    {
                        body = ReadUntilClose(65536);
                        _closeAfter = true;
                    }
                }
                if (connClose || statusParts[0].IndexOf("HTTP/1.0", StringComparison.OrdinalIgnoreCase) >= 0)
                    _closeAfter = true;
                if (!keepAlive) _closeAfter = true;
                if (!_closeAfter)
                {
                    // 正常 keep-alive 响应读取完 body 后不应有残留字节
                    _bufPos = 0;
                    _bufLen = 0;
                }
                HttpResult res = new HttpResult();
                res.Status = status;
                res.Body = body;
                res.Ms = headerMs;
                res.CloseAfter = _closeAfter;
                return res;
            }

            private string ReadHeaderBlock(int maxBytes)
            {
                byte[] data = new byte[maxBytes];
                int n = 0;
                while (n < maxBytes)
                {
                    int b = ReadByteBuffered();
                    if (b < 0) throw new EndOfStreamException("连接被关闭");
                    data[n++] = (byte)b;
                    if (n >= 4 && data[n - 4] == 13 && data[n - 3] == 10 && data[n - 2] == 13 && data[n - 1] == 10)
                        return Encoding.ASCII.GetString(data, 0, n - 4);
                }
                throw new IOException("响应头过长");
            }

            private string ReadLine(int maxBytes)
            {
                byte[] data = new byte[maxBytes];
                int n = 0;
                while (n < maxBytes)
                {
                    int b = ReadByteBuffered();
                    if (b < 0) break;
                    if (b == 10)
                    {
                        int len = n;
                        if (len > 0 && data[len - 1] == 13) len--;
                        return Encoding.ASCII.GetString(data, 0, len);
                    }
                    data[n++] = (byte)b;
                }
                return Encoding.ASCII.GetString(data, 0, n);
            }

            private string ReadFixedBody(int length)
            {
                if (length <= 0) return "";
                byte[] data = new byte[length];
                for (int i = 0; i < length; i++)
                {
                    int b = ReadByteBuffered();
                    if (b < 0) break;
                    data[i] = (byte)b;
                }
                return Encoding.UTF8.GetString(data);
            }

            private string ReadChunkedBody(int maxBytes)
            {
                MemoryStream ms = new MemoryStream();
                while (true)
                {
                    string line = ReadLine(256);
                    if (line.Length == 0) continue;
                    int semi = line.IndexOf(';');
                    if (semi >= 0) line = line.Substring(0, semi);
                    int size;
                    if (!int.TryParse(line.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out size))
                        throw new IOException("分块响应格式无效");
                    if (size <= 0)
                    {
                        while (true)
                        {
                            string trailer = ReadLine(1024);
                            if (trailer.Length == 0) break;
                        }
                        break;
                    }
                    if (ms.Length + size > maxBytes) throw new IOException("响应体过大");
                    for (int i = 0; i < size; i++)
                    {
                        int b = ReadByteBuffered();
                        if (b < 0) throw new EndOfStreamException("连接被关闭");
                        ms.WriteByte((byte)b);
                    }
                    ReadLine(16);
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }

            private string ReadUntilClose(int maxBytes)
            {
                MemoryStream ms = new MemoryStream();
                while (ms.Length < maxBytes)
                {
                    int b;
                    try { b = ReadByteBuffered(); }
                    catch { break; }
                    if (b < 0) break;
                    ms.WriteByte((byte)b);
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }

            private int ReadByteBuffered()
            {
                if (_bufPos >= _bufLen)
                {
                    _bufPos = 0;
                    _bufLen = 0;
                    int n = _ssl.Read(_buf, 0, _buf.Length);
                    if (n <= 0) return -1;
                    _bufLen = n;
                }
                return _buf[_bufPos++];
            }
        }
    }
}
