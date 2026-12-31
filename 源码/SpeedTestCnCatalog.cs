using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    /// <summary>
    /// 测速网（SpeedTest.cn）多节点目录与加密接口（掌外独立实现，纯 C#，不依赖其他软件）：
    ///   · 定位与节点列表接口均按测速网页端协议使用 AES-128-CBC + PKCS7 加密请求参数与响应；
    ///   · 节点池分页拉取并过滤 CDN 边缘节点、App 专享节点与不可用节点，按距离排序去重；
    ///   · 对候选节点并发请求 /hello 探测响应延迟，供测速引擎做短时下载预筛与综合选优。
    /// </summary>
    public static class SpeedTestCnCatalog
    {
        public const string ProviderKey = "speedtestcn";
        public const string ServerLabelPrefix = "测速网 · ";
        public const string NodesEndpoint = "https://nodes-api.speedtest.cn";
        public const string IpEndpoint = "https://api-v3.speedtest.cn/ip";

        private const string AesKeyText = "5ECC5D62140EC099";
        private const string AesIvText = "E63EA892A702EEAA";
        private const int MaxCandidates = 30;
        private const int MaxPages = 3;
        private const int PageSize = 15;
        private const int ProbeTimeoutMs = 1200;
        public const int ShortlistSize = 4;
        public const int MaxFullAttempts = 3;
        private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";
        private const string Referer = "https://www.speedtest.cn/";
        private const string Origin = "https://www.speedtest.cn";

        private sealed class LocationInfo
        {
            public string Ip = "";
            public string Province = "";
            public string City = "";
            public string Oper = "";
            public double Lat;
            public double Lon;
        }

        private sealed class NodeEntry
        {
            public CaictNode Node;
            public int Distance;
            public string Id = "";
            public int Order;
        }

        private static JavaScriptSerializer NewJson()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = 8 * 1024 * 1024;
            return s;
        }

        private static void EnsureTls()
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288; }
            catch { try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { } }
            try { ServicePointManager.ServerCertificateValidationCallback = null; } catch { }
        }

        // ------------------------------------------------------------------ AES 接口加解密

        /// <summary>按测速网页端协议加密 JSON 文本：AES-128-CBC/PKCS7 + Base64。</summary>
        public static string AesEncryptBase64(string plainText)
        {
            byte[] key = Encoding.ASCII.GetBytes(AesKeyText);
            byte[] iv = Encoding.ASCII.GetBytes(AesIvText);
            byte[] data = Encoding.UTF8.GetBytes(plainText ?? "");
            using (RijndaelManaged aes = new RijndaelManaged())
            {
                aes.KeySize = 128;
                aes.BlockSize = 128;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = key;
                aes.IV = iv;
                using (ICryptoTransform enc = aes.CreateEncryptor())
                using (MemoryStream ms = new MemoryStream())
                {
                    using (CryptoStream cs = new CryptoStream(ms, enc, CryptoStreamMode.Write))
                    {
                        cs.Write(data, 0, data.Length);
                        cs.FlushFinalBlock();
                    }
                    return Convert.ToBase64String(ms.ToArray());
                }
            }
        }

        /// <summary>解密测速网接口 Base64 密文（AES-128-CBC/PKCS7）。</summary>
        public static string AesDecryptBase64(string cipherBase64)
        {
            if (string.IsNullOrEmpty(cipherBase64)) throw new InvalidOperationException("测速网接口密文为空");
            byte[] raw;
            try { raw = Convert.FromBase64String(cipherBase64.Trim()); }
            catch { throw new InvalidOperationException("测速网接口密文不是有效的 Base64"); }
            if (raw.Length == 0 || raw.Length % 16 != 0)
                throw new InvalidOperationException("测速网接口密文长度无效");
            byte[] key = Encoding.ASCII.GetBytes(AesKeyText);
            byte[] iv = Encoding.ASCII.GetBytes(AesIvText);
            try
            {
                using (RijndaelManaged aes = new RijndaelManaged())
                {
                    aes.KeySize = 128;
                    aes.BlockSize = 128;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    aes.Key = key;
                    aes.IV = iv;
                    using (ICryptoTransform dec = aes.CreateDecryptor())
                    using (MemoryStream ms = new MemoryStream())
                    {
                        using (CryptoStream cs = new CryptoStream(ms, dec, CryptoStreamMode.Write))
                        {
                            cs.Write(raw, 0, raw.Length);
                            cs.FlushFinalBlock();
                        }
                        return Encoding.UTF8.GetString(ms.ToArray());
                    }
                }
            }
            catch (CryptographicException) { throw new InvalidOperationException("测速网接口密文解密失败"); }
        }

        // ------------------------------------------------------------------ JSON 辅助

        private static Dictionary<string, object> AsObject(object o)
        {
            return o as Dictionary<string, object>;
        }

        private static string StrOf(Dictionary<string, object> d, string key)
        {
            if (d == null) return "";
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return "";
            return Convert.ToString(v, CultureInfo.InvariantCulture).Trim();
        }

        private static double DoubleOf(Dictionary<string, object> d, string key)
        {
            if (d == null) return 0;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return 0;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        private static int IntOf(Dictionary<string, object> d, string key)
        {
            double v = DoubleOf(d, key);
            if (double.IsNaN(v) || double.IsInfinity(v)) return 0;
            if (v > int.MaxValue) return int.MaxValue;
            if (v < int.MinValue) return int.MinValue;
            return (int)Math.Round(v);
        }

        private static bool ActiveOf(object v)
        {
            if (v == null) return true;
            if (v is bool) return (bool)v;
            if (v is string)
            {
                string s = ((string)v).Trim();
                if (s.Length == 0) return true;
                if (string.Equals(s, "1", StringComparison.Ordinal)) return true;
                if (string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(s, "0", StringComparison.Ordinal)) return false;
                if (string.Equals(s, "false", StringComparison.OrdinalIgnoreCase)) return false;
                double num;
                if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out num)) return num != 0;
                return false;
            }
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture) != 0; }
            catch { return true; }
        }

        private static bool IsCdnNode(Dictionary<string, object> d)
        {
            if (d == null) return false;
            object v;
            if (!d.TryGetValue("is_cdn", out v) || v == null) return false;
            if (v is string)
            {
                string s = ((string)v).Trim();
                return s == "1" || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase);
            }
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture) != 0; }
            catch { return false; }
        }

        // ------------------------------------------------------------------ 节点合法性校验

        /// <summary>校验测速网节点接口地址：仅允许 http/https、测速网域名或公网单播 IP。</summary>
        public static bool IsValidNodeUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            Uri u;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out u)) return false;
            if (!string.Equals(u.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(u.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrEmpty(u.UserInfo)) return false;
            if (u.Port <= 0 || u.Port > 65535) return false;
            string host = (u.Host ?? "").Trim().TrimEnd('.').ToLowerInvariant();
            if (host.Length == 0) return false;
            if (host == "speedtest.cn" || host.EndsWith(".speedtest.cn", StringComparison.Ordinal)) return true;
            IPAddress ip;
            if (IPAddress.TryParse(host, out ip))
                return SpeedTestSecurity.IsValidPublicNodeHost(host, u.Port);
            return false;
        }

        /// <summary>校验手动保存/加载的测速网节点偏好，防止缓存被篡改后把测速流量导向任意主机。</summary>
        public static bool IsValidManualPreference(CaictNodePreference pref)
        {
            if (pref == null || !pref.IsManual || !pref.IsSpeedTestCn) return false;
            if (!IsValidNodeUrl(pref.PingUrl) || !IsValidNodeUrl(pref.DownloadUrl) || !IsValidNodeUrl(pref.UploadUrl)) return false;
            if (string.IsNullOrEmpty(pref.Host)) return false;
            return pref.Port > 0 && pref.Port <= 65535;
        }

        // ------------------------------------------------------------------ HTTP 基础请求

        private static string HttpGetApiText(string url, int timeoutMs)
        {
            EnsureTls();
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Proxy = null;
            req.KeepAlive = false;
            req.AllowAutoRedirect = false;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = UserAgent;
            req.Accept = "application/json, text/plain, */*";
            req.Referer = Referer;
            req.Headers["Origin"] = Origin;
            req.Headers["ENCRYPT"] = "true";
            req.Headers["CLIENTECTYPE"] = "66";
            req.Headers["Accept-Language"] = "zh-CN,zh;q=0.9";
            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (MemoryStream ms = new MemoryStream())
                {
                    if (s != null)
                    {
                        byte[] buf = new byte[8192];
                        while (ms.Length < 2 * 1024 * 1024)
                        {
                            int n = s.Read(buf, 0, buf.Length);
                            if (n <= 0) break;
                            ms.Write(buf, 0, n);
                        }
                    }
                    return Encoding.UTF8.GetString(ms.ToArray());
                }
            }
            catch (WebException ex)
            {
                throw new Exception("测速网接口请求失败：" + ex.Message);
            }
            finally
            {
                try { req.Abort(); } catch { }
            }
        }

        internal static HttpWebRequest CreateNodeRequest(string url, string method, int timeoutMs, bool keepAlive)
        {
            if (!IsValidNodeUrl(url)) throw new InvalidOperationException("测速节点地址无效");
            EnsureTls();
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.Proxy = null;
            req.KeepAlive = keepAlive;
            req.AllowAutoRedirect = false;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = UserAgent;
            req.Accept = "*/*";
            req.Referer = Referer;
            req.AutomaticDecompression = DecompressionMethods.None;
            req.Headers["Accept-Language"] = "zh-CN,zh;q=0.9";
            req.Headers["Cache-Control"] = "no-cache";
            return req;
        }

        /// <summary>单次 GET /hello 探测节点响应延迟（毫秒）；失败返回 -1。</summary>
        public static int ProbeHelloMs(CaictNode node, int timeoutMs)
        {
            return ProbeHelloMs(node, timeoutMs, false);
        }

        internal static int ProbeHelloMs(CaictNode node, int timeoutMs, bool keepAlive)
        {
            if (node == null || string.IsNullOrEmpty(node.PingUrl)) return -1;
            Stopwatch sw = Stopwatch.StartNew();
            HttpWebRequest req = null;
            bool success = false;
            try
            {
                req = CreateNodeRequest(node.PingUrl, "GET", timeoutMs, keepAlive);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)resp.StatusCode;
                    using (Stream s = resp.GetResponseStream())
                    {
                        if (s != null)
                        {
                            byte[] buf = new byte[1024];
                            int drained = 0;
                            try
                            {
                                while (drained < 4096)
                                {
                                    int n = s.Read(buf, 0, buf.Length);
                                    if (n <= 0) break;
                                    drained += n;
                                }
                            }
                            catch { }
                        }
                    }
                    sw.Stop();
                    if (code >= 200 && code < 300)
                    {
                        success = true;
                        int ms = (int)Math.Round(sw.Elapsed.TotalMilliseconds);
                        return ms < 1 ? 1 : ms;
                    }
                }
            }
            catch { }
            finally
            {
                if (req != null && !success) { try { req.Abort(); } catch { } }
            }
            return -1;
        }

        // ------------------------------------------------------------------ 加密定位 / 节点接口

        private static LocationInfo FetchLocation(Action<string> status, Func<bool> cancelled)
        {
            try
            {
                if (cancelled != null && cancelled()) return null;
                if (status != null) status("正在识别本机出口线路（测速网加密接口）…");
                string encrypted = AesEncryptBase64("{}");
                string raw = HttpGetApiText(IpEndpoint + "?data=" + Uri.EscapeDataString(encrypted), 4000);
                Dictionary<string, object> env = AsObject(NewJson().DeserializeObject(raw));
                if (env == null) return null;
                object dataObj;
                if (!env.TryGetValue("data", out dataObj) || dataObj == null) return null;
                Dictionary<string, object> payload = null;
                if (dataObj is string)
                {
                    string plain = AesDecryptBase64((string)dataObj);
                    payload = AsObject(NewJson().DeserializeObject(plain));
                }
                else
                {
                    payload = dataObj as Dictionary<string, object>;
                }
                if (payload == null) return null;
                LocationInfo loc = new LocationInfo();
                loc.Ip = StrOf(payload, "ip");
                loc.Province = StrOf(payload, "province");
                loc.City = StrOf(payload, "city");
                loc.Oper = StrOf(payload, "isp");
                if (loc.Oper.Length == 0) loc.Oper = StrOf(payload, "operator");
                loc.Lat = DoubleOf(payload, "lat");
                loc.Lon = DoubleOf(payload, "lon");
                if (loc.Ip.Length == 0 && loc.Province.Length == 0 && loc.City.Length == 0) return null;
                return loc;
            }
            catch { return null; }
        }

        private static string NodeDisplayName(string sponsor, string city, string province, string oper, string host)
        {
            string name = (sponsor ?? "").Trim();
            if (name.Length > 0 && !string.Equals(name, "云测节点", StringComparison.Ordinal)) return name;
            string loc = (city ?? "").Trim();
            if (loc.Length == 0) loc = (province ?? "").Trim();
            string op = (oper ?? "").Trim();
            if (loc.Length > 0 && op.Length > 0) return loc + op;
            if (loc.Length > 0) return loc;
            if (op.Length > 0) return op;
            if (!string.IsNullOrEmpty(host)) return host;
            return "测速节点";
        }

        /// <summary>解析测速网节点接口响应，过滤并规范化为掌外可用的直连候选节点。</summary>
        public static List<CaictNode> ParseNodesPayload(string rawJson)
        {
            List<NodeEntry> entries = ParseNodeEntries(rawJson);
            return NormalizeEntries(entries);
        }

        private static List<NodeEntry> ParseNodeEntries(string rawJson)
        {
            List<NodeEntry> entries = new List<NodeEntry>();
            if (string.IsNullOrEmpty(rawJson)) throw new Exception("测速网节点接口返回为空");
            object root = NewJson().DeserializeObject(rawJson.Trim());
            object data = null;
            Dictionary<string, object> rootObj = root as Dictionary<string, object>;
            if (rootObj != null)
            {
                if (!rootObj.TryGetValue("data", out data)) throw new Exception("测速网节点接口响应缺少 data");
            }
            else
            {
                data = root;
            }
            if (data is string)
            {
                string plain = AesDecryptBase64((string)data);
                object inner = NewJson().DeserializeObject(plain);
                Dictionary<string, object> innerObj = inner as Dictionary<string, object>;
                object innerData;
                if (innerObj != null && innerObj.TryGetValue("data", out innerData)) data = innerData;
                else data = inner;
            }
            object[] arr = data as object[];
            if (arr == null)
            {
                Dictionary<string, object> d = data as Dictionary<string, object>;
                if (d != null)
                {
                    object innerArr;
                    if (d.TryGetValue("data", out innerArr)) arr = innerArr as object[];
                }
            }
            if (arr == null) return entries;

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int order = 0;
            for (int i = 0; i < arr.Length; i++)
            {
                Dictionary<string, object> d = arr[i] as Dictionary<string, object>;
                if (d == null) continue;
                string pingUrl = StrOf(d, "pingUrl");
                string downloadUrl = StrOf(d, "downloadUrl");
                string uploadUrl = StrOf(d, "uploadUrl");
                if (pingUrl.Length == 0 || downloadUrl.Length == 0 || uploadUrl.Length == 0) continue;
                if (IntOf(d, "limitNodeType") == 1) continue;
                if (IsCdnNode(d)) continue;
                object activeObj;
                d.TryGetValue("active", out activeObj);
                if (!ActiveOf(activeObj)) continue;
                if (!IsValidNodeUrl(pingUrl) || !IsValidNodeUrl(downloadUrl) || !IsValidNodeUrl(uploadUrl)) continue;
                Uri pingUri;
                if (!Uri.TryCreate(pingUrl, UriKind.Absolute, out pingUri)) continue;

                string host = StrOf(d, "host");
                if (host.Length == 0 || host.IndexOf("://", StringComparison.Ordinal) >= 0 || host.IndexOf(':') >= 0)
                    host = pingUri.Host;
                string key = host.Trim().ToLowerInvariant();
                if (key.Length == 0) key = downloadUrl;
                if (!seen.Add(key)) continue;

                string sponsor = StrOf(d, "sponsor");
                string province = StrOf(d, "province");
                string city = StrOf(d, "city");
                string oper = StrOf(d, "operator");
                CaictNode n = new CaictNode();
                n.Provider = ProviderKey;
                n.Host = host;
                n.Port = pingUri.Port;
                n.Name = ServerLabelPrefix + NodeDisplayName(sponsor, city, province, oper, host);
                n.Province = province;
                n.City = city;
                n.Oper = oper;
                n.PingUrl = pingUrl;
                n.DownloadUrl = downloadUrl;
                n.UploadUrl = uploadUrl;
                n.PingMs = -1;
                n.TcpPingMs = -1;
                n.HttpPingMs = -1;
                n.HttpJitterMs = 0;
                n.PreScreenMbps = 0;

                NodeEntry e = new NodeEntry();
                e.Node = n;
                e.Distance = IntOf(d, "distance");
                e.Id = StrOf(d, "id");
                e.Order = order++;
                entries.Add(e);
            }
            return entries;
        }

        private static List<CaictNode> NormalizeEntries(List<NodeEntry> entries)
        {
            List<CaictNode> result = new List<CaictNode>();
            if (entries == null || entries.Count == 0) return result;
            List<NodeEntry> sorted = new List<NodeEntry>(entries);
            sorted.Sort(delegate(NodeEntry a, NodeEntry b)
            {
                bool da = a.Distance > 0, db = b.Distance > 0;
                if (da && db && a.Distance != b.Distance) return a.Distance.CompareTo(b.Distance);
                if (da != db) return da ? -1 : 1;
                int idc = string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
                if (idc != 0) return idc;
                return a.Order.CompareTo(b.Order);
            });
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < sorted.Count && result.Count < MaxCandidates; i++)
            {
                CaictNode n = sorted[i].Node;
                if (n == null) continue;
                string key = string.IsNullOrEmpty(n.Host) ? n.DownloadUrl : n.Host;
                if (!seen.Add(key)) continue;
                result.Add(n);
            }
            return result;
        }

        private static List<CaictNode> FetchNodes(double lat, double lon, Action<string> status, Func<bool> cancelled)
        {
            List<NodeEntry> all = new List<NodeEntry>();
            for (int page = 1; page <= MaxPages; page++)
            {
                if (cancelled != null && cancelled()) break;
                try
                {
                    Dictionary<string, object> p = new Dictionary<string, object>();
                    p["type"] = "multi";
                    p["https"] = 1;
                    p["browser"] = 1;
                    p["domainType"] = 2;
                    p["use_cdn"] = 1;
                    p["short_sign"] = 1;
                    p["limitNodePage"] = 1;
                    p["page"] = page;
                    if (Math.Abs(lat) > 0.0001 || Math.Abs(lon) > 0.0001)
                    {
                        p["lat"] = lat;
                        p["lon"] = lon;
                    }
                    string plain = NewJson().Serialize(p);
                    string encrypted = AesEncryptBase64(plain);
                    string url = NodesEndpoint + "?data=" + Uri.EscapeDataString(encrypted);
                    string raw = HttpGetApiText(url, 8000);
                    List<NodeEntry> pageEntries = ParseNodeEntries(raw);
                    if (pageEntries.Count == 0) break;
                    // 重新编号，保证跨页顺序稳定
                    for (int i = 0; i < pageEntries.Count; i++)
                    {
                        pageEntries[i].Order = all.Count;
                        all.Add(pageEntries[i]);
                    }
                    if (pageEntries.Count < PageSize) break;
                }
                catch (Exception ex)
                {
                    if (page == 1) throw new Exception("获取测速网节点失败：" + ex.Message);
                    break;
                }
            }
            List<CaictNode> nodes = NormalizeEntries(all);
            if (nodes.Count == 0) throw new Exception("测速网节点列表为空");
            return nodes;
        }

        private static List<CaictNode> ProbeNodes(List<CaictNode> nodes, int timeoutMs, Func<bool> cancelled)
        {
            List<CaictNode> reachable = new List<CaictNode>();
            if (nodes == null || nodes.Count == 0) return reachable;
            int count = nodes.Count;
            int[] rtts = new int[count];
            bool[] done = new bool[count];
            Thread[] threads = new Thread[count];
            for (int i = 0; i < count; i++)
            {
                int idx = i;
                rtts[idx] = -1;
                CaictNode node = nodes[idx];
                threads[idx] = new Thread(delegate()
                {
                    try
                    {
                        if (cancelled != null && cancelled()) return;
                        rtts[idx] = ProbeHelloMs(node, timeoutMs);
                    }
                    catch { rtts[idx] = -1; }
                    finally { done[idx] = true; }
                });
                threads[idx].IsBackground = true;
                threads[idx].Start();
            }
            int joinMs = timeoutMs + 900;
            for (int i = 0; i < count; i++)
            {
                try { if (threads[i] != null) threads[i].Join(joinMs); } catch { }
            }
            for (int i = 0; i < count; i++)
            {
                if (!done[i] || rtts[i] <= 0) continue;
                CaictNode c = nodes[i].Clone();
                c.PingMs = rtts[i];
                c.HttpPingMs = rtts[i];
                c.TcpPingMs = -1;
                c.HttpJitterMs = 0;
                reachable.Add(c);
            }
            reachable.Sort(delegate(CaictNode a, CaictNode b)
            {
                if (a.PingMs != b.PingMs) return a.PingMs.CompareTo(b.PingMs);
                return string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
            });
            return reachable;
        }

        /// <summary>自动获取测速网定位与多节点，并发探测 /hello 延迟并按响应时间升序返回。</summary>
        public static CaictNodeSelection ResolveAndProbe(Action<string> status, Func<bool> cancelled)
        {
            CaictNodeSelection sel = new CaictNodeSelection();
            sel.Source = ProviderKey;
            LocationInfo loc = FetchLocation(status, cancelled);
            if (cancelled != null && cancelled()) return sel;
            if (loc != null)
            {
                sel.Ip = loc.Ip ?? "";
                sel.Province = loc.Province ?? "";
                sel.City = loc.City ?? "";
                sel.Oper = loc.Oper ?? "";
            }
            if (status != null) status("正在通过测速网加密接口获取附近候选节点…");
            List<CaictNode> nodes = FetchNodes(loc != null ? loc.Lat : 0, loc != null ? loc.Lon : 0, status, cancelled);
            if (cancelled != null && cancelled()) return sel;
            if (status != null) status("已获取 " + nodes.Count + " 个测速网候选节点，正在探测响应延迟…");
            List<CaictNode> reachable = ProbeNodes(nodes, ProbeTimeoutMs, cancelled);
            if (cancelled != null && cancelled()) return sel;
            sel.Candidates = reachable;
            sel.Note = "测速网多节点 · 延迟探测";
            sel.ProbedAt = DateTime.Now;
            if (reachable.Count == 0) throw new Exception("没有可连接的测速网节点");
            return sel;
        }

        /// <summary>手动测速网节点：校验 URL 合法性并确认 /hello 可达。</summary>
        public static CaictNodeSelection ResolveManual(CaictNodePreference pref)
        {
            if (!IsValidManualPreference(pref))
                throw new Exception("所选测速网节点配置无效，请重新选择测速节点");
            CaictNode node = pref.ToNode();
            Uri pingUri;
            if (Uri.TryCreate(pref.PingUrl, UriKind.Absolute, out pingUri))
            {
                node.Host = pingUri.Host;
                node.Port = pingUri.Port;
            }
            node.Provider = ProviderKey;
            node.PingUrl = pref.PingUrl.Trim();
            node.DownloadUrl = pref.DownloadUrl.Trim();
            node.UploadUrl = pref.UploadUrl.Trim();
            node.PreScreenMbps = 0;
            int ms = ProbeHelloMs(node, 1600);
            if (ms <= 0)
                throw new Exception("所选测速网节点无法连接：" + node.DisplayName + "（" + node.Host + "）");
            node.PingMs = ms;
            node.HttpPingMs = ms;
            node.TcpPingMs = -1;
            node.HttpJitterMs = 0;
            CaictNodeSelection sel = new CaictNodeSelection();
            sel.Candidates.Add(node);
            sel.Source = ProviderKey + "-manual";
            sel.Note = "手动指定测速网节点 · 已校验节点地址";
            sel.ProbedAt = DateTime.Now;
            return sel;
        }

        /// <summary>判断选点结果是否来自测速网多节点。</summary>
        public static bool IsSpeedTestCnSelection(CaictNodeSelection sel)
        {
            if (sel == null) return false;
            if (!string.IsNullOrEmpty(sel.Source) && sel.Source.IndexOf(ProviderKey, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (sel.Candidates != null && sel.Candidates.Count > 0 && sel.Candidates[0] != null && sel.Candidates[0].IsSpeedTestCn) return true;
            return false;
        }
    }
}
