using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    /// <summary>测速节点：既用于信通院「全球网测」官方节点，也用于测速网（SpeedTest.cn）多节点。</summary>
    public sealed class CaictNode
    {
        public string Host { get; set; }
        public int Port { get; set; }
        public string Name { get; set; }
        public string Province { get; set; }
        public string City { get; set; }
        public string Oper { get; set; }
        /// <summary>节点来源：caict（信通院官方）或 speedtestcn（测速网多节点）。</summary>
        public string Provider { get; set; }
        /// <summary>测速网节点专属接口地址（信通院节点为空）。</summary>
        public string PingUrl { get; set; }
        public string DownloadUrl { get; set; }
        public string UploadUrl { get; set; }
        /// <summary>测速网选点短时下载预筛吞吐（Mbps，0 表示未预筛）。</summary>
        public double PreScreenMbps { get; set; }
        /// <summary>展示与排序使用的最终延迟（优先 HTTP 首包延迟，HTTP 不可用时回退 TCP 握手延迟；-1 表示未探测/不可达）。</summary>
        public int PingMs { get; set; }
        /// <summary>TCP 握手延迟（毫秒）。</summary>
        public int TcpPingMs { get; set; }
        /// <summary>HTTP HEAD 首包响应延迟（毫秒，-1 表示未探测）。</summary>
        public int HttpPingMs { get; set; }
        /// <summary>HTTP 首包抖动（毫秒）。</summary>
        public int HttpJitterMs { get; set; }

        public CaictNode()
        {
            Host = "";
            Port = 65499;
            Name = "";
            Province = "";
            City = "";
            Oper = "";
            Provider = "caict";
            PingUrl = "";
            DownloadUrl = "";
            UploadUrl = "";
            PreScreenMbps = 0;
            PingMs = -1;
            TcpPingMs = -1;
            HttpPingMs = -1;
            HttpJitterMs = 0;
        }

        [ScriptIgnore]
        public bool IsSpeedTestCn
        {
            get { return string.Equals(Provider, SpeedTestCnCatalog.ProviderKey, StringComparison.OrdinalIgnoreCase); }
        }

        [ScriptIgnore]
        public string DisplayName { get { return string.IsNullOrEmpty(Name) ? Host : Name; } }

        [ScriptIgnore]
        public string RegionText
        {
            get
            {
                string city = string.IsNullOrEmpty(City) ? Province : City;
                string region;
                if (string.IsNullOrEmpty(Province)) region = city;
                else if (string.Equals(Province, city, StringComparison.Ordinal)) region = city;
                else region = Province + "·" + city;
                if (!string.IsNullOrEmpty(Oper))
                {
                    if (region.Length > 0) region += "·";
                    region += Oper;
                }
                return region;
            }
        }

        [ScriptIgnore]
        public string Key { get { return Host + ":" + Port.ToString(CultureInfo.InvariantCulture); } }

        public CaictNode Clone()
        {
            CaictNode n = new CaictNode();
            n.Host = Host;
            n.Port = Port;
            n.Name = Name;
            n.Province = Province;
            n.City = City;
            n.Oper = Oper;
            n.Provider = string.IsNullOrEmpty(Provider) ? "caict" : Provider;
            n.PingUrl = PingUrl ?? "";
            n.DownloadUrl = DownloadUrl ?? "";
            n.UploadUrl = UploadUrl ?? "";
            n.PreScreenMbps = PreScreenMbps;
            n.PingMs = PingMs;
            n.TcpPingMs = TcpPingMs;
            n.HttpPingMs = HttpPingMs;
            n.HttpJitterMs = HttpJitterMs;
            return n;
        }
    }

    /// <summary>用户选择的测速节点偏好。</summary>
    public sealed class CaictNodePreference
    {
        public string Mode { get; set; }
        public string Host { get; set; }
        public int Port { get; set; }
        public string Name { get; set; }
        public string Province { get; set; }
        public string City { get; set; }
        public string Oper { get; set; }
        public string Provider { get; set; }
        public string PingUrl { get; set; }
        public string DownloadUrl { get; set; }
        public string UploadUrl { get; set; }

        public CaictNodePreference()
        {
            Mode = "auto";
            Host = "";
            Port = 65499;
            Name = "";
            Province = "";
            City = "";
            Oper = "";
            Provider = "caict";
            PingUrl = "";
            DownloadUrl = "";
            UploadUrl = "";
        }

        [ScriptIgnore]
        public bool IsManual { get { return string.Equals(Mode, "manual", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(Host); } }

        [ScriptIgnore]
        public bool IsSpeedTestCn { get { return string.Equals(Provider, SpeedTestCnCatalog.ProviderKey, StringComparison.OrdinalIgnoreCase); } }

        public CaictNode ToNode()
        {
            CaictNode n = new CaictNode();
            n.Host = Host;
            n.Port = Port > 0 ? Port : 65499;
            n.Name = Name;
            n.Province = Province;
            n.City = City;
            n.Oper = Oper;
            n.Provider = IsSpeedTestCn ? SpeedTestCnCatalog.ProviderKey : "caict";
            n.PingUrl = PingUrl ?? "";
            n.DownloadUrl = DownloadUrl ?? "";
            n.UploadUrl = UploadUrl ?? "";
            return n;
        }
    }

    /// <summary>一次节点解析/探测的结果。</summary>
    public sealed class CaictNodeSelection
    {
        public List<CaictNode> Candidates = new List<CaictNode>();
        public string Ip = "";
        public string Province = "";
        public string City = "";
        public string Oper = "";
        public string Source = "";
        public string Note = "";
        public bool FromOfficialMatch;
        public DateTime ProbedAt = DateTime.MinValue;

        [ScriptIgnore]
        public CaictNode Best
        {
            get
            {
                if (Candidates == null || Candidates.Count == 0) return null;
                return Candidates[0];
            }
        }
    }

    /// <summary>
    /// 中国信通院「全球网测」官方节点目录与选点服务（纯 C#）：
    ///   · 内置官方 v4.4.8 节点表（596 个，已实网校验），离线可用；
    ///   · 控制接口仅走 HTTPS + TLS 1.2+ 证书校验，并附加时间戳/随机 Nonce/HMAC-SHA256 请求签名；
    ///   · 官方 getIpLocSP.php 识别本机出口，mobilematch_many.php 获取官方推荐节点；
    ///   · 自动选点参考华为电脑管家/花瓣测速：候选按本机运营商与归属分档 → TCP 握手探测 → 前 6 个候选再做 HTTP HEAD 首包测速，
    ///     综合首包延迟与抖动选最优节点；
    ///   · 位置、推荐、偏好与设备标识均经 AES-256-CBC + HMAC-SHA256 加密落盘，防止本地缓存被篡改后导向任意地址。
    /// </summary>
    public static class CaictNodeCatalog
    {
        public const string OfficialLabel = "中国信通院 · 全球网测官方节点";
        public const string PackageName = "com.cnspeedtest.globalspeed";

        // 控制面强制 HTTPS，禁止降级到明文 HTTP；接口不可用时使用本地加密缓存与内置节点表
        private static readonly string[] ControlBases = new string[]
        {
            "https://dlcv2.cnspeedtest.cn:8443"
        };

        private static readonly object Gate = new object();
        private static List<CaictNode> _nodes;
        private static readonly JavaScriptSerializer Json = CreateSerializer();

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = 8 * 1024 * 1024;
            return s;
        }

        private static string DataPath(string fileName)
        {
            try { return Path.Combine(AppPaths.DataDir, fileName); }
            catch { return Path.Combine(Path.GetTempPath(), fileName); }
        }

        private static long UnixNow()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        // ------------------------------------------------------------------ 节点表

        public static List<CaictNode> LoadNodes()
        {
            lock (Gate)
            {
                if (_nodes != null) return _nodes;
                List<CaictNode> list = null;
                // 1) 随程序内嵌的官方节点表（v4.4.8，596 个）
                try
                {
                    Assembly asm = Assembly.GetExecutingAssembly();
                    using (Stream s = asm.GetManifestResourceStream("PeripheralBattery.caict-nodes.json"))
                    {
                        if (s != null)
                        {
                            using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                                list = ParseNodeArray(sr.ReadToEnd());
                        }
                    }
                }
                catch { list = null; }
                // 2) 运行目录 data\caict-nodes.json（便于热更新）
                if (list == null || list.Count == 0)
                {
                    try
                    {
                        string p = DataPath("caict-nodes.json");
                        if (File.Exists(p)) list = ParseNodeArray(File.ReadAllText(p, Encoding.UTF8));
                    }
                    catch { list = null; }
                }
                _nodes = list != null ? list : new List<CaictNode>();
                return _nodes;
            }
        }

        private static string GetString(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return "";
            return Convert.ToString(v, CultureInfo.InvariantCulture).Trim();
        }

        private static string InferOper(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            if (name.IndexOf("电信", StringComparison.Ordinal) >= 0) return "电信";
            if (name.IndexOf("联通", StringComparison.Ordinal) >= 0) return "联通";
            if (name.IndexOf("移动", StringComparison.Ordinal) >= 0) return "移动";
            if (name.IndexOf("广电", StringComparison.Ordinal) >= 0) return "广电网";
            if (name.IndexOf("教育", StringComparison.Ordinal) >= 0) return "教育网";
            return "";
        }

        private static List<CaictNode> ParseNodeArray(string text)
        {
            List<CaictNode> result = new List<CaictNode>();
            if (string.IsNullOrEmpty(text)) return result;
            object raw = null;
            try { raw = Json.DeserializeObject(text); } catch { return result; }
            object[] arr = raw as object[];
            if (arr == null) return result;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < arr.Length; i++)
            {
                Dictionary<string, object> d = arr[i] as Dictionary<string, object>;
                if (d == null) continue;
                CaictNode n = new CaictNode();
                n.Host = GetString(d, "hostip");
                if (n.Host.Length == 0) continue;
                string portText = GetString(d, "port");
                int port;
                if (!int.TryParse(portText, NumberStyles.Integer, CultureInfo.InvariantCulture, out port) || port <= 0 || port > 65535)
                    port = 65499;
                n.Port = port;
                // 只接受公网 IP + 合法端口，阻断官方接口/缓存被污染后导向内网或任意主机
                if (!SpeedTestSecurity.IsValidPublicNodeHost(n.Host, n.Port)) continue;
                n.Name = GetString(d, "hostname");
                n.Province = GetString(d, "pname");
                n.City = GetString(d, "location");
                if (n.City.Length == 0) n.City = GetString(d, "city");
                if (n.City.Length == 0) n.City = n.Province;
                n.Oper = GetString(d, "oper");
                if (n.Oper.Length == 0) n.Oper = InferOper(n.Name);
                if (n.Name.Length == 0) n.Name = n.City + n.Oper;
                n.PingMs = -1;
                n.TcpPingMs = -1;
                n.HttpPingMs = -1;
                n.HttpJitterMs = 0;
                if (seen.Add(n.Key)) result.Add(n);
            }
            return result;
        }

        // ------------------------------------------------------------------ 本地偏好与缓存 DTO

        private sealed class LocationCache
        {
            public string Ip { get; set; }
            public string Province { get; set; }
            public string City { get; set; }
            public string Oper { get; set; }
            public long SavedAt { get; set; }
        }

        private sealed class MatchCache
        {
            public string Key { get; set; }
            public long SavedAt { get; set; }
            public List<CaictNode> Nodes { get; set; }
        }

        public static CaictNodePreference LoadPreference()
        {
            try
            {
                string p = DataPath("caict-node-pref.json");
                if (File.Exists(p))
                {
                    string plain = SpeedTestSecurity.ReadFile(p, true);
                    CaictNodePreference pref = string.IsNullOrEmpty(plain) ? null : Json.Deserialize<CaictNodePreference>(plain);
                    if (pref != null)
                    {
                        if (string.IsNullOrEmpty(pref.Mode)) pref.Mode = "auto";
                        if (string.IsNullOrEmpty(pref.Provider)) pref.Provider = "caict";
                        if (pref.Port <= 0 || pref.Port > 65535) pref.Port = 65499;
                        // 只接受信通院官方或测速网节点；被篡改/非法的偏好自动回退到自动优选
                        if (!pref.IsSpeedTestCn && !string.Equals(pref.Provider, "caict", StringComparison.OrdinalIgnoreCase))
                            return new CaictNodePreference();
                        if (pref.IsManual && !IsValidManualPreference(pref))
                            pref = new CaictNodePreference();
                        return pref;
                    }
                }
            }
            catch { }
            return new CaictNodePreference();
        }

        private static bool IsValidManualPreference(CaictNodePreference pref)
        {
            if (pref == null || !pref.IsManual) return false;
            if (pref.IsSpeedTestCn) return SpeedTestCnCatalog.IsValidManualPreference(pref);
            return SpeedTestSecurity.IsValidPublicNodeHost(pref.Host, pref.Port);
        }

        public static void SavePreference(CaictNodePreference pref)
        {
            if (pref == null) return;
            try
            {
                if (string.IsNullOrEmpty(pref.Provider)) pref.Provider = "caict";
                if (!pref.IsSpeedTestCn && !string.Equals(pref.Provider, "caict", StringComparison.OrdinalIgnoreCase))
                    pref = new CaictNodePreference();
                if (pref.IsManual && !IsValidManualPreference(pref))
                    pref = new CaictNodePreference();
                string p = DataPath("caict-node-pref.json");
                SpeedTestSecurity.WriteFile(p, Json.Serialize(pref));
            }
            catch { }
        }

        private static LocationCache LoadLocation()
        {
            try
            {
                string p = DataPath("caict-loc.json");
                if (File.Exists(p))
                {
                    string plain = SpeedTestSecurity.ReadFile(p, true);
                    if (!string.IsNullOrEmpty(plain)) return Json.Deserialize<LocationCache>(plain);
                }
            }
            catch { }
            return null;
        }

        private static void SaveLocation(LocationCache loc)
        {
            try
            {
                string p = DataPath("caict-loc.json");
                SpeedTestSecurity.WriteFile(p, Json.Serialize(loc));
            }
            catch { }
        }

        private static MatchCache LoadMatch()
        {
            try
            {
                string p = DataPath("caict-match.json");
                if (File.Exists(p))
                {
                    string plain = SpeedTestSecurity.ReadFile(p, true);
                    if (!string.IsNullOrEmpty(plain))
                    {
                        MatchCache mc = Json.Deserialize<MatchCache>(plain);
                        if (mc == null || mc.Nodes == null) return null;
                        List<CaictNode> clean = new List<CaictNode>();
                        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < mc.Nodes.Count; i++)
                        {
                            CaictNode n = mc.Nodes[i];
                            if (n == null) continue;
                            if (!SpeedTestSecurity.IsValidPublicNodeHost(n.Host, n.Port)) continue;
                            CaictNode c = n.Clone();
                            c.PingMs = -1; c.TcpPingMs = -1; c.HttpPingMs = -1; c.HttpJitterMs = 0;
                            if (seen.Add(c.Key)) clean.Add(c);
                        }
                        mc.Nodes = clean;
                        return mc;
                    }
                }
            }
            catch { }
            return null;
        }

        private static void SaveMatch(MatchCache cache)
        {
            try
            {
                string p = DataPath("caict-match.json");
                SpeedTestSecurity.WriteFile(p, Json.Serialize(cache));
            }
            catch { }
        }

        // ------------------------------------------------------------------ 官方 HTTP 接口

        private static void EnsureEncryptedControlChannel()
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288; }
            catch { try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { } }
            // 使用系统默认严格证书校验，不接受自签名或不受信任证书
            try { ServicePointManager.ServerCertificateValidationCallback = null; } catch { }
        }

        private static string HttpGetText(string url, int timeoutMs, int maxBytes)
        {
            if (string.IsNullOrEmpty(url) || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("控制接口仅允许 HTTPS 加密连接");
            EnsureEncryptedControlChannel();
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Proxy = null;
            req.KeepAlive = false;
            req.AllowAutoRedirect = false;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "Dalvik/2.1.0 (Linux; U; Android 14)";
            req.Accept = "*/*";
            // 控制请求完整性签名：时间戳 + 随机 Nonce + HMAC-SHA256（密钥由本机 DPAPI 保护的随机主密钥派生）
            long reqTs = UnixNow();
            string nonce = SpeedTestSecurity.NewNonce();
            req.Headers["X-ZW-Ts"] = reqTs.ToString(CultureInfo.InvariantCulture);
            req.Headers["X-ZW-Nonce"] = nonce;
            req.Headers["X-ZW-Signature"] = SpeedTestSecurity.SignRequest("GET", req.RequestUri.PathAndQuery, "", reqTs, nonce);
            req.Headers["X-ZW-Client"] = "ZhangwaiHub/1.0.10";
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[8192];
                while (true)
                {
                    int n = s.Read(buf, 0, buf.Length);
                    if (n <= 0) break;
                    ms.Write(buf, 0, n);
                    if (ms.Length > maxBytes) break;
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        private static LocationCache ParseLocation(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            text = text.Trim();
            if (text.StartsWith("<") || text.StartsWith("{")) return null;
            int bar = text.IndexOf('|');
            int lb = text.IndexOf('[');
            int rb = text.IndexOf(']');
            if (bar <= 0 || lb < 0 || rb <= lb + 1) return null;
            string ip = text.Substring(0, bar).Trim();
            if (ip.Length < 7 || ip.IndexOf('.') < 0) return null;
            string inner = text.Substring(lb + 1, rb - lb - 1);
            string[] parts = inner.Split(',');
            for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim().Trim('"').Trim();
            LocationCache loc = new LocationCache();
            loc.Ip = ip;
            loc.Province = parts.Length > 1 ? parts[1] : "";
            loc.City = parts.Length > 2 ? parts[2] : loc.Province;
            loc.Oper = parts.Length > 4 ? parts[4] : "";
            if (loc.Oper.Length == 0 && parts.Length > 3) loc.Oper = parts[3];
            if (string.IsNullOrEmpty(loc.City)) loc.City = loc.Province;
            return loc;
        }

        private static LocationCache GetLocalInfo(Action<string> status, Func<bool> cancelled)
        {
            long now = UnixNow();
            LocationCache cached = LoadLocation();
            if (cached != null && !string.IsNullOrEmpty(cached.Ip) && now - cached.SavedAt > 0 && now - cached.SavedAt < 86400)
                return cached;
            if (status != null) status("正在识别本机出口线路（信通院官方接口）…");
            for (int i = 0; i < ControlBases.Length; i++)
            {
                if (cancelled != null && cancelled()) break;
                try
                {
                    string txt = HttpGetText(ControlBases[i] + "/dataServer/getIpLocSP.php", 5000, 16384);
                    LocationCache loc = ParseLocation(txt);
                    if (loc != null)
                    {
                        loc.SavedAt = now;
                        SaveLocation(loc);
                        return loc;
                    }
                }
                catch { }
            }
            if (cached != null && !string.IsNullOrEmpty(cached.Ip)) return cached;
            return null;
        }

        private static string Esc(string s)
        {
            return Uri.EscapeDataString(s ?? "");
        }

        private static List<CaictNode> RequestOfficialMatch(LocationCache loc)
        {
            string qs = "ip=" + Esc(loc.Ip)
                + "&network=5&province=" + Esc(loc.Province)
                + "&city=" + Esc(loc.City)
                + "&wifioper=" + Esc(loc.Oper)
                + "&mobileoperid=0&ipv6=0&model=Android&pkg=" + Esc(PackageName);
            for (int i = 0; i < ControlBases.Length; i++)
            {
                try
                {
                    string txt = HttpGetText(ControlBases[i] + "/dataServer/mobilematch_many.php?" + qs, 6000, 262144);
                    List<CaictNode> nodes = ParseNodeArray(txt);
                    if (nodes.Count > 0) return nodes;
                }
                catch { }
            }
            return null;
        }

        private static List<CaictNode> GetOfficialMatch(LocationCache loc, Action<string> status, Func<bool> cancelled)
        {
            if (loc == null || string.IsNullOrEmpty(loc.Ip)) return null;
            long now = UnixNow();
            string key = loc.Ip + "|" + loc.Province + "|" + loc.City + "|" + loc.Oper;
            MatchCache cache = LoadMatch();
            if (cache != null && cache.Nodes != null && cache.Nodes.Count > 0 && string.Equals(cache.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                if (now - cache.SavedAt > 0 && now - cache.SavedAt < 6 * 3600)
                {
                    List<CaictNode> cloned = new List<CaictNode>();
                    for (int i = 0; i < cache.Nodes.Count; i++) { CaictNode n = cache.Nodes[i].Clone(); n.PingMs = -1; n.TcpPingMs = -1; n.HttpPingMs = -1; n.HttpJitterMs = 0; cloned.Add(n); }
                    return cloned;
                }
            }
            if (status != null) status("正在向信通院官方匹配附近测速节点…");
            List<CaictNode> fresh = null;
            if (cancelled == null || !cancelled()) fresh = RequestOfficialMatch(loc);
            if (fresh != null && fresh.Count > 0)
            {
                MatchCache mc = new MatchCache();
                mc.Key = key;
                mc.SavedAt = now;
                mc.Nodes = CloneList(fresh);
                SaveMatch(mc);
                return fresh;
            }
            // 官方接口暂时不可用：回退到上次成功的推荐缓存
            if (cache != null && cache.Nodes != null && cache.Nodes.Count > 0)
            {
                List<CaictNode> cloned = new List<CaictNode>();
                for (int i = 0; i < cache.Nodes.Count; i++) { CaictNode n = cache.Nodes[i].Clone(); n.PingMs = -1; n.TcpPingMs = -1; n.HttpPingMs = -1; n.HttpJitterMs = 0; cloned.Add(n); }
                return cloned;
            }
            return null;
        }

        private static List<CaictNode> CloneList(List<CaictNode> src)
        {
            List<CaictNode> list = new List<CaictNode>();
            if (src == null) return list;
            for (int i = 0; i < src.Count; i++) list.Add(src[i].Clone());
            return list;
        }

        // ------------------------------------------------------------------ 目录回退与候选合并

        private static List<CaictNode> BuildCatalogFallback(LocationCache loc)
        {
            List<CaictNode> all = LoadNodes();
            List<CaictNode> sameProvOper = new List<CaictNode>();
            List<CaictNode> sameProv = new List<CaictNode>();
            List<CaictNode> sameOper = new List<CaictNode>();
            for (int i = 0; i < all.Count; i++)
            {
                CaictNode n = all[i];
                bool provOk = loc != null && !string.IsNullOrEmpty(loc.Province) && string.Equals(n.Province, loc.Province, StringComparison.Ordinal);
                bool operOk = loc != null && !string.IsNullOrEmpty(loc.Oper) && string.Equals(n.Oper, loc.Oper, StringComparison.Ordinal);
                if (provOk && operOk) sameProvOper.Add(n.Clone());
                if (provOk) sameProv.Add(n.Clone());
                if (operOk) sameOper.Add(n.Clone());
            }
            if (sameProvOper.Count > 0) return sameProvOper;
            if (sameProv.Count > 0) return sameProv;
            if (sameOper.Count > 0)
            {
                // 没有本省节点时，取前 8 个同运营商节点交给延迟探测筛选
                if (sameOper.Count > 8) sameOper = sameOper.GetRange(0, 8);
                return sameOper;
            }
            // 连位置都识别不到：探测一组枢纽节点（去重）
            List<CaictNode> hubs = new List<CaictNode>();
            string[] wanted = new string[] { "北京", "上海", "广州", "成都", "武汉", "西安", "杭州", "南京" };
            for (int i = 0; i < wanted.Length; i++)
            {
                for (int j = 0; j < all.Count; j++)
                {
                    if (string.Equals(all[j].City, wanted[i], StringComparison.Ordinal) || string.Equals(all[j].Province, wanted[i], StringComparison.Ordinal))
                    {
                        if (all[j].Port == 65499 && all[j].Oper == "电信") { hubs.Add(all[j].Clone()); break; }
                    }
                }
            }
            if (hubs.Count == 0 && all.Count > 0) hubs.Add(all[0].Clone());
            return hubs;
        }

        private static int ProbeAffinityTier(CaictNode n, LocationCache loc)
        {
            bool sameProv = loc != null && !string.IsNullOrEmpty(loc.Province) && string.Equals(n.Province, loc.Province, StringComparison.Ordinal);
            bool sameOper = loc != null && !string.IsNullOrEmpty(loc.Oper) && string.Equals(n.Oper, loc.Oper, StringComparison.Ordinal);
            if (sameProv && sameOper) return 0;
            if (sameProv) return 1;
            if (sameOper) return 2;
            return 3;
        }

        private static bool SameCity(CaictNode n, LocationCache loc)
        {
            return loc != null && !string.IsNullOrEmpty(loc.City) && string.Equals(n.City, loc.City, StringComparison.Ordinal);
        }

        /// <summary>
        /// 合并官方推荐与内置目录中的本省/同运营商节点，按归属分档后截取前 limit 个候选；
        /// 保证本省同运营商节点在进入 TCP/HTTP 探测前不会被官方推荐里的外省节点挤掉。
        /// </summary>
        private static List<CaictNode> MergeCandidates(List<CaictNode> raw, LocationCache loc, int limit)
        {
            List<CaictNode> all = new List<CaictNode>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (raw != null)
            {
                for (int i = 0; i < raw.Count && all.Count < 64; i++)
                {
                    CaictNode n = raw[i].Clone();
                    n.PingMs = -1; n.TcpPingMs = -1; n.HttpPingMs = -1; n.HttpJitterMs = 0;
                    if (SpeedTestSecurity.IsValidPublicNodeHost(n.Host, n.Port) && seen.Add(n.Key)) all.Add(n);
                }
            }
            if (loc != null)
            {
                List<CaictNode> catalog = LoadNodes();
                for (int i = 0; i < catalog.Count && all.Count < 64; i++)
                {
                    CaictNode n = catalog[i];
                    bool sameProv = string.Equals(n.Province, loc.Province, StringComparison.Ordinal);
                    bool sameOper = string.Equals(n.Oper, loc.Oper, StringComparison.Ordinal);
                    if (!sameProv && !sameOper) continue;
                    if (!seen.Contains(n.Key) && SpeedTestSecurity.IsValidPublicNodeHost(n.Host, n.Port))
                    {
                        CaictNode c = n.Clone();
                        c.PingMs = -1; c.TcpPingMs = -1; c.HttpPingMs = -1; c.HttpJitterMs = 0;
                        seen.Add(c.Key);
                        all.Add(c);
                    }
                }
            }
            List<KeyValuePair<int, CaictNode>> indexed = new List<KeyValuePair<int, CaictNode>>();
            for (int i = 0; i < all.Count; i++) indexed.Add(new KeyValuePair<int, CaictNode>(i, all[i]));
            indexed.Sort(delegate(KeyValuePair<int, CaictNode> a, KeyValuePair<int, CaictNode> b)
            {
                int ta = ProbeAffinityTier(a.Value, loc);
                int tb = ProbeAffinityTier(b.Value, loc);
                if (ta != tb) return ta.CompareTo(tb);
                bool ca = SameCity(a.Value, loc);
                bool cb = SameCity(b.Value, loc);
                if (ca != cb) return ca ? -1 : 1;
                return a.Key.CompareTo(b.Key);
            });
            List<CaictNode> result = new List<CaictNode>();
            int take = Math.Min(limit, indexed.Count);
            for (int i = 0; i < take; i++) result.Add(indexed[i].Value);
            return result;
        }

        // ------------------------------------------------------------------ TCP 握手 / HTTP 首包延迟探测

        private static string HostHeader(string host)
        {
            return host.IndexOf(':') >= 0 && !host.StartsWith("[") ? "[" + host + "]" : host;
        }

        private static TcpClient BeginConnectClient(string host, int port, int timeoutMs, out double elapsedMs)
        {
            elapsedMs = -1;
            Stopwatch sw = Stopwatch.StartNew();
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
                sw.Stop();
                elapsedMs = sw.Elapsed.TotalMilliseconds;
                return c;
            }
            catch
            {
                try { c.Close(); } catch { }
                return null;
            }
        }

        /// <summary>单次 TCP 握手 RTT（毫秒）；失败返回 -1。</summary>
        public static double TcpConnectMs(string host, int port, int timeoutMs)
        {
            double ms;
            TcpClient c = BeginConnectClient(host, port, timeoutMs, out ms);
            if (c == null) return -1;
            try { c.Close(); } catch { }
            return ms;
        }

        /// <summary>
        /// 单次 HTTP 首包响应延迟（从发起连接到收到 HTTP 响应首字节，毫秒）；失败返回 -1。
        /// 参考花瓣测速 / 华为电脑管家的「向候选节点发一个小请求取最小延迟」与 SpeedTestWorld 的 TTFB 延迟口径，
        /// 用 HEAD / 小请求同时验证节点 HTTP 服务可用性，比单纯 TCP SYN 更能反映真实测速响应。
        /// </summary>
        public static double HttpFirstByteMs(string host, int port, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            TcpClient c = new TcpClient();
            try
            {
                IAsyncResult ar = c.BeginConnect(host, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs, false))
                {
                    try { c.Close(); } catch { }
                    return -1;
                }
                c.EndConnect(ar);
                c.NoDelay = true;
                c.ReceiveTimeout = timeoutMs;
                c.SendTimeout = timeoutMs;
                NetworkStream ns = c.GetStream();
                string req = "HEAD / HTTP/1.1\r\n"
                    + "Host: " + HostHeader(host) + ":" + port.ToString(CultureInfo.InvariantCulture) + "\r\n"
                    + "User-Agent: Dalvik/2.1.0 (Linux; U; Android 14)\r\n"
                    + "Accept: */*\r\nConnection: close\r\n\r\n";
                byte[] rb = Encoding.ASCII.GetBytes(req);
                ns.Write(rb, 0, rb.Length);
                byte[] buf = new byte[64];
                int n = ns.Read(buf, 0, buf.Length);
                if (n < 5) return -1;
                string head = Encoding.ASCII.GetString(buf, 0, 5);
                if (!head.StartsWith("HTTP/", StringComparison.OrdinalIgnoreCase)) return -1;
                sw.Stop();
                return sw.Elapsed.TotalMilliseconds;
            }
            catch { return -1; }
            finally { try { c.Close(); } catch { } }
        }

        private static int ProbeRtt(CaictNode node, int attempts, int timeoutMs, Func<bool> cancelled)
        {
            double sum = 0;
            int ok = 0;
            for (int i = 0; i < attempts; i++)
            {
                if (cancelled != null && cancelled()) break;
                double ms = TcpConnectMs(node.Host, node.Port, timeoutMs);
                if (ms > 0 && ms < timeoutMs + 500)
                {
                    sum += ms;
                    ok++;
                }
                if (i + 1 < attempts)
                {
                    if (cancelled != null && cancelled()) break;
                    Thread.Sleep(35);
                }
            }
            return ok > 0 ? (int)Math.Round(sum / ok) : -1;
        }

        private static int ProbeHttpMs(CaictNode node, int attempts, int timeoutMs, Func<bool> cancelled, out int jitterMs)
        {
            double sum = 0;
            double prev = -1;
            double jsum = 0;
            int ok = 0;
            int jn = 0;
            for (int i = 0; i < attempts; i++)
            {
                if (cancelled != null && cancelled()) break;
                double ms = HttpFirstByteMs(node.Host, node.Port, timeoutMs);
                if (ms > 0 && ms < timeoutMs + 500)
                {
                    sum += ms;
                    if (prev > 0) { jsum += Math.Abs(ms - prev); jn++; }
                    prev = ms;
                    ok++;
                }
                if (i + 1 < attempts)
                {
                    if (cancelled != null && cancelled()) break;
                    Thread.Sleep(30);
                }
            }
            jitterMs = (ok > 1 && jn > 0) ? (int)Math.Round(jsum / jn) : 0;
            return ok > 0 ? (int)Math.Round(sum / ok) : -1;
        }

        private static List<CaictNode> ProbeCandidates(List<CaictNode> input, int maxCount, int attempts, int timeoutMs, Func<bool> cancelled)
        {
            int count = Math.Min(input != null ? input.Count : 0, maxCount);
            if (count <= 0) return new List<CaictNode>();
            int[] rtts = new int[count];
            bool[] done = new bool[count];
            Thread[] threads = new Thread[count];
            for (int i = 0; i < count; i++)
            {
                int idx = i;
                rtts[idx] = -1;
                CaictNode node = input[idx];
                threads[idx] = new Thread(delegate()
                {
                    try { rtts[idx] = ProbeRtt(node, attempts, timeoutMs, cancelled); }
                    catch { rtts[idx] = -1; }
                    done[idx] = true;
                });
                threads[idx].IsBackground = true;
                threads[idx].Start();
            }
            for (int i = 0; i < count; i++)
            {
                try { if (threads[i] != null) threads[i].Join(3500); } catch { }
            }
            List<KeyValuePair<int, CaictNode>> indexed = new List<KeyValuePair<int, CaictNode>>();
            for (int i = 0; i < count; i++)
            {
                CaictNode c = input[i].Clone();
                c.TcpPingMs = done[i] ? rtts[i] : -1;
                if (!done[i]) c.TcpPingMs = -1;
                c.HttpPingMs = -1;
                c.HttpJitterMs = 0;
                c.PingMs = c.TcpPingMs;
                indexed.Add(new KeyValuePair<int, CaictNode>(i, c));
            }
            indexed.Sort(delegate(KeyValuePair<int, CaictNode> a, KeyValuePair<int, CaictNode> b)
            {
                bool ra = a.Value.TcpPingMs >= 0;
                bool rb = b.Value.TcpPingMs >= 0;
                if (ra != rb) return ra ? -1 : 1;
                if (ra && rb && a.Value.TcpPingMs != b.Value.TcpPingMs) return a.Value.TcpPingMs.CompareTo(b.Value.TcpPingMs);
                return a.Key.CompareTo(b.Key);
            });
            List<CaictNode> sorted = new List<CaictNode>();
            for (int i = 0; i < indexed.Count; i++) sorted.Add(indexed[i].Value);
            return sorted;
        }

        /// <summary>对前 maxCount 个候选并发做 HTTP HEAD 首包往返探测（每个候选 2 次，取均值 + 抖动）。</summary>
        private static void ProbeHttpBatch(List<CaictNode> candidates, int maxCount, int attempts, int timeoutMs, Func<bool> cancelled)
        {
            int count = Math.Min(maxCount, candidates != null ? candidates.Count : 0);
            if (count <= 0) return;
            int[] avgs = new int[count];
            int[] jits = new int[count];
            bool[] done = new bool[count];
            Thread[] threads = new Thread[count];
            for (int i = 0; i < count; i++)
            {
                int idx = i;
                CaictNode node = candidates[idx];
                avgs[idx] = -1;
                threads[idx] = new Thread(delegate()
                {
                    try
                    {
                        int jit;
                        avgs[idx] = ProbeHttpMs(node, attempts, timeoutMs, cancelled, out jit);
                        jits[idx] = jit;
                    }
                    catch { avgs[idx] = -1; jits[idx] = 0; }
                    done[idx] = true;
                });
                threads[idx].IsBackground = true;
                threads[idx].Start();
            }
            for (int i = 0; i < count; i++)
            {
                try { if (threads[i] != null) threads[i].Join(3500); } catch { }
            }
            for (int i = 0; i < count; i++)
            {
                if (!done[i] || avgs[i] < 0) continue;
                candidates[i].HttpPingMs = avgs[i];
                candidates[i].HttpJitterMs = jits[i];
                candidates[i].PingMs = avgs[i];
            }
        }

        private static int NodeScore(CaictNode n)
        {
            if (n.HttpPingMs >= 0)
                return (int)Math.Round(n.HttpPingMs + n.HttpJitterMs * 0.35);
            if (n.TcpPingMs >= 0)
                return n.TcpPingMs + 2; // HTTP 未响应但端口可达：排在正常 HTTP 节点之后
            return n.PingMs >= 0 ? n.PingMs + 2 : int.MaxValue;
        }

        private static void SortByScoreInPlace(List<CaictNode> list)
        {
            list.Sort(delegate(CaictNode a, CaictNode b)
            {
                int sa = NodeScore(a);
                int sb = NodeScore(b);
                if (sa != sb) return sa.CompareTo(sb);
                int ta = a.TcpPingMs, tb = b.TcpPingMs;
                if (ta != tb) return ta.CompareTo(tb);
                int h = string.Compare(a.Host, b.Host, StringComparison.OrdinalIgnoreCase);
                if (h != 0) return h;
                return a.Port.CompareTo(b.Port);
            });
        }

        /// <summary>
        /// 最终排序：优先「本省 + 本机同运营商」，其次本省其他运营商、外省同运营商、其他；
        /// 同档内按 HTTP 首包延迟 + 0.35×抖动（HTTP 不可用时回退 TCP 握手）升序。
        /// </summary>
        private static List<CaictNode> RankByLocalAffinity(List<CaictNode> reachable, LocationCache loc)
        {
            List<CaictNode> t0 = new List<CaictNode>();
            List<CaictNode> t1 = new List<CaictNode>();
            List<CaictNode> t2 = new List<CaictNode>();
            List<CaictNode> t3 = new List<CaictNode>();
            for (int i = 0; i < reachable.Count; i++)
            {
                CaictNode n = reachable[i];
                bool sameProv = loc != null && !string.IsNullOrEmpty(loc.Province) && string.Equals(n.Province, loc.Province, StringComparison.Ordinal);
                bool sameOper = loc != null && !string.IsNullOrEmpty(loc.Oper) && string.Equals(n.Oper, loc.Oper, StringComparison.Ordinal);
                if (sameProv && sameOper) t0.Add(n);
                else if (sameProv) t1.Add(n);
                else if (sameOper) t2.Add(n);
                else t3.Add(n);
            }
            SortByScoreInPlace(t0);
            SortByScoreInPlace(t1);
            SortByScoreInPlace(t2);
            SortByScoreInPlace(t3);
            List<CaictNode> result = new List<CaictNode>();
            result.AddRange(t0);
            result.AddRange(t1);
            result.AddRange(t2);
            result.AddRange(t3);
            return result;
        }

        public static bool TcpReachable(string host, int port)
        {
            return TcpConnectMs(host, port, 1000) > 0;
        }

        // ------------------------------------------------------------------ 对外入口

        /// <summary>
        /// 解析并探测候选节点。手动偏好只返回该节点；自动模式优先用官方推荐，再并发探测选最低延迟。
        /// 返回的 Candidates 已按延迟升序排列，首项为推荐节点；不可达节点会被剔除。
        /// </summary>
        public static CaictNodeSelection ResolveAndProbe(CaictNodePreference pref, Action<string> status, Func<bool> cancelled)
        {
            CaictNodeSelection sel = new CaictNodeSelection();
            if (pref != null && pref.IsManual)
            {
                CaictNode node = pref.ToNode();
                if (string.IsNullOrEmpty(node.Name) || string.IsNullOrEmpty(node.Province))
                {
                    List<CaictNode> all = LoadNodes();
                    for (int i = 0; i < all.Count; i++)
                    {
                        if (string.Equals(all[i].Host, node.Host, StringComparison.OrdinalIgnoreCase) && all[i].Port == node.Port)
                        {
                            if (string.IsNullOrEmpty(node.Name)) node.Name = all[i].Name;
                            if (string.IsNullOrEmpty(node.Province)) node.Province = all[i].Province;
                            if (string.IsNullOrEmpty(node.City)) node.City = all[i].City;
                            if (string.IsNullOrEmpty(node.Oper)) node.Oper = all[i].Oper;
                            break;
                        }
                    }
                }
                if (!SpeedTestSecurity.IsValidPublicNodeHost(node.Host, node.Port))
                    throw new Exception("所选测速节点地址无效，请重新选择官方节点");
                if (status != null) status("正在检测所选官方节点的 TCP / HTTP 首包延迟…");
                node.TcpPingMs = ProbeRtt(node, 2, 1500, cancelled);
                int jit = 0;
                node.HttpPingMs = ProbeHttpMs(node, 2, 1500, cancelled, out jit);
                node.HttpJitterMs = jit;
                node.PingMs = node.HttpPingMs >= 0 ? node.HttpPingMs : node.TcpPingMs;
                if (node.PingMs < 0)
                    throw new Exception("所选官方节点无法连接：" + node.DisplayName + "（" + node.Host + ":" + node.Port + "）");
                sel.Candidates.Add(node);
                sel.Source = "manual";
                sel.Note = "手动指定节点 · 已加密校验";
                sel.ProbedAt = DateTime.Now;
                return sel;
            }

            LocationCache loc = GetLocalInfo(status, cancelled);
            if (cancelled != null && cancelled()) return sel;
            if (loc != null)
            {
                sel.Ip = loc.Ip ?? "";
                sel.Province = loc.Province ?? "";
                sel.City = loc.City ?? "";
                sel.Oper = loc.Oper ?? "";
            }
            List<CaictNode> raw = null;
            bool fromMatch = false;
            if (loc != null && !string.IsNullOrEmpty(loc.Ip))
            {
                raw = GetOfficialMatch(loc, status, cancelled);
                if (raw != null && raw.Count > 0) fromMatch = true;
            }
            if ((raw == null || raw.Count == 0) && loc != null) raw = BuildCatalogFallback(loc);
            if (raw == null || raw.Count == 0) raw = BuildCatalogFallback(null);
            if (raw == null || raw.Count == 0)
                throw new Exception("无法获取中国信通院官方测速节点，请检查网络后重试");

            List<CaictNode> merged = MergeCandidates(raw, loc, 12);
            if (status != null) status("正在探测附近官方节点 TCP 延迟…");
            // 第一步：每个候选做 1 次 TCP 握手，快速剔除不可达节点；
            // 第二步：按归属分档对前 6 个可达候选并发做 2 次 HTTP HEAD 首包探测（参考华为/花瓣的 5 节点 1 字节探测思路），
            // 用「HTTP 首包均值 + 0.35×抖动」作为同档内排序依据，避免只测 TCP 握手选到 HTTP 响应慢的节点。
            List<CaictNode> probed = ProbeCandidates(merged, merged.Count, 1, 1200, cancelled);
            List<CaictNode> reachable = new List<CaictNode>();
            for (int i = 0; i < probed.Count; i++) if (probed[i].TcpPingMs >= 0) reachable.Add(probed[i]);
            if (reachable.Count == 0)
                throw new Exception("附近的中国信通院官方测速节点均无法连接，请检查网络或切换网络后重试");
            reachable.Sort(delegate(CaictNode a, CaictNode b)
            {
                int ta = ProbeAffinityTier(a, loc);
                int tb = ProbeAffinityTier(b, loc);
                if (ta != tb) return ta.CompareTo(tb);
                bool ca = SameCity(a, loc), cb = SameCity(b, loc);
                if (ca != cb) return ca ? -1 : 1;
                if (a.TcpPingMs != b.TcpPingMs) return a.TcpPingMs.CompareTo(b.TcpPingMs);
                return string.Compare(a.Host, b.Host, StringComparison.OrdinalIgnoreCase);
            });
            if (status != null) status("正在测量候选节点 HTTP 首包延迟并优选最优节点…");
            ProbeHttpBatch(reachable, 6, 2, 1200, cancelled);
            if (cancelled != null && cancelled()) return sel;
            // 自动选点优先「本省 + 本机同运营商」，其次本省其他运营商、外省同运营商，最后其他；
            // 同档内按 HTTP 首包延迟 + 抖动升序（HTTP 不可用时回退 TCP 握手延迟）。
            sel.Candidates = RankByLocalAffinity(reachable, loc);
            sel.FromOfficialMatch = fromMatch;
            sel.Source = fromMatch ? "official-match" : "catalog-fallback";
            sel.Note = fromMatch ? "信通院官方推荐 + HTTP 首包优选" : "内置官方节点表 + HTTP 首包优选";
            sel.ProbedAt = DateTime.Now;
            return sel;
        }
    }
}
