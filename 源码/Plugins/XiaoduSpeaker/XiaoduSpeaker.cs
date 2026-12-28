using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

namespace PeripheralBattery
{
    /// <summary>小度智能音箱在局域网中暴露的 DuerOS-Render（UPnP MediaRenderer）设备信息。</summary>
    public sealed class XiaoduSpeakerInfo
    {
        public string Udn = "";
        public string FriendlyName = "";
        public string ModelName = "";
        public string ModelNumber = "";
        public string ModelUrl = "";
        public string Manufacturer = "";
        public string LocationUrl = "";
        public string BaseUrl = "";
        public string RenderControlPath = "/upnp/control/rendercontrol1";
        public string TransportControlPath = "/upnp/control/rendertransport1";
        public string RenderControlType = "urn:schemas-upnp-org:service:RenderingControl:1";
        public string TransportControlType = "urn:schemas-upnp-org:service:AVTransport:1";
        public DateTime LastSeenUtc;

        public string Key
        {
            get
            {
                string u = (Udn ?? "").Trim().ToLowerInvariant();
                if (u.StartsWith("uuid:", StringComparison.Ordinal)) u = u.Substring(5);
                if (u.Length == 0) u = "speaker";
                return "xiaodu:" + u;
            }
        }

        public string HostPort
        {
            get
            {
                try
                {
                    Uri u = new Uri(LocationUrl);
                    return u.Host + ":" + u.Port;
                }
                catch { return ""; }
            }
        }
    }

    /// <summary>一次真机回读的小度音箱状态（全部来自音箱本机 UPnP 响应，不缓存伪造）。</summary>
    public sealed class XiaoduSpeakerSnapshot
    {
        public bool Ok;
        public string Error = "";
        public int Volume = -1;
        public bool Muted;
        public string TransportState = "";
        public string CurrentUri = "";
        public string Duration = "";
        public string RelTime = "";
    }

    public sealed class XiaoduSpeakerOpResult
    {
        public bool Ok;
        public string Error = "";
        public string Message = "";
        public int ActualVolume = -1;
        public bool ActualMuted;
        public string ActualState = "";
        public XiaoduSpeakerSnapshot Snapshot;
    }

    /// <summary>
    /// 掌外内置小度音箱控制（v18.40）：
    /// 小度官方 App（com.baidu.duer.superapp v6.1.1）采用百度加固且核心设备控制走云端账号，
    /// 但小度智能音箱本机在局域网提供标准 UPnP MediaRenderer（DuerOS-Render，端口随设备分配，如 49494），
    /// 可直接完成音量 / 静音 / 播放 / 暂停 / 停止 / 投放局域网音频，所有写入后回读真实状态。
    /// 本类不调用任何外部 exe、不接管蓝牙、不需要登录百度账号。
    /// </summary>
    public static class XiaoduSpeaker
    {
        public static bool IsXiaoduName(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.Length == 0) return false;
            return n.Contains("xiaodu") || n.Contains("小度") || n.Contains("dueros");
        }

        public static bool IsXiaoduDevice(DeviceState d)
        {
            if (d == null) return false;
            if ((d.Key ?? "").StartsWith("xiaodu:", StringComparison.OrdinalIgnoreCase)) return true;
            return IsXiaoduName(d.Name);
        }

        public static bool IsXiaoduInfo(XiaoduSpeakerInfo info)
        {
            if (info == null) return false;
            return IsXiaoduName(info.FriendlyName) || IsXiaoduName(info.Manufacturer) || IsXiaoduName(info.ModelName);
        }

        /// <summary>稳定的设备键：优先使用 description.xml 里的 UDN（音箱重新分配 IP 后仍保持同一张卡片）。</summary>
        public static string DeviceKey(XiaoduSpeakerInfo info)
        {
            if (info == null) return "";
            string u = (info.Udn ?? "").Trim().ToLowerInvariant();
            if (u.StartsWith("uuid:", StringComparison.Ordinal)) u = u.Substring(5);
            u = u.Replace(" ", "").Replace("-", "");
            if (u.Length == 0) u = (info.HostPort ?? "").Replace(":", "-");
            return "xiaodu:" + u;
        }

        public static string CleanName(string raw)
        {
            string s = Regex.Replace(raw ?? "", @"\s+", " ").Trim();
            return s.Length == 0 ? "小度智能音箱" : s;
        }

        /// <summary>解析设备 description.xml（纯函数，供真机与自检共用）。</summary>
        public static XiaoduSpeakerInfo ParseDescription(string xml, string locationUrl)
        {
            if (string.IsNullOrEmpty(xml)) return null;
            try
            {
                XmlDocument doc = new XmlDocument();
                doc.XmlResolver = null;
                doc.LoadXml(xml);
                XmlNode root = doc.DocumentElement;
                if (root == null) return null;
                XmlNode device = FirstChild(root, "device");
                if (device == null) return null;

                string friendly = CleanName(TextOf(device, "friendlyName"));
                string model = (TextOf(device, "modelName") ?? "").Trim();
                string manufacturer = (TextOf(device, "manufacturer") ?? "").Trim();
                string udn = (TextOf(device, "UDN") ?? "").Trim();
                string urlBase = (TextOf(root, "URLBase") ?? "").Trim();

                string lowModel = model.ToLowerInvariant();
                string lowManu = manufacturer.ToLowerInvariant();
                bool duer = lowModel.Contains("dueros") || lowManu.Contains("dueros")
                    || IsXiaoduName(friendly);
                if (!duer) return null;

                XiaoduSpeakerInfo info = new XiaoduSpeakerInfo();
                info.FriendlyName = friendly;
                info.ModelName = model;
                info.ModelNumber = (TextOf(device, "modelNumber") ?? "").Trim();
                info.ModelUrl = (TextOf(device, "modelURL") ?? "").Trim();
                info.Manufacturer = manufacturer;
                info.Udn = udn;
                info.LocationUrl = locationUrl ?? "";
                info.LastSeenUtc = DateTime.UtcNow;

                Uri loc;
                if (!Uri.TryCreate(locationUrl ?? "", UriKind.Absolute, out loc)) return null;

                Uri baseUri;
                if (urlBase.Length > 0 && Uri.TryCreate(urlBase, UriKind.Absolute, out baseUri)) { }
                else baseUri = new Uri(loc.GetLeftPart(UriPartial.Authority) + "/");
                info.BaseUrl = baseUri.ToString().TrimEnd('/');

                XmlNode serviceList = FirstChild(device, "serviceList");
                if (serviceList != null)
                {
                    foreach (XmlNode svc in serviceList.ChildNodes)
                    {
                        if (svc.NodeType != XmlNodeType.Element || svc.LocalName != "service") continue;
                        string stype = (TextOf(svc, "serviceType") ?? "").Trim();
                        string curl = (TextOf(svc, "controlURL") ?? "").Trim();
                        if (curl.Length == 0) continue;
                        if (stype.IndexOf("RenderingControl", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            info.RenderControlType = stype;
                            info.RenderControlPath = ResolvePath(curl);
                        }
                        else if (stype.IndexOf("AVTransport", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            info.TransportControlType = stype;
                            info.TransportControlPath = ResolvePath(curl);
                        }
                    }
                }
                return info;
            }
            catch { return null; }
        }

        private static string ResolvePath(string controlUrl)
        {
            try
            {
                if (controlUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    || controlUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    Uri u = new Uri(controlUrl);
                    return u.AbsolutePath;
                }
                if (!controlUrl.StartsWith("/", StringComparison.Ordinal)) controlUrl = "/" + controlUrl;
                return controlUrl;
            }
            catch { return controlUrl; }
        }

        internal static XmlNode FirstChild(XmlNode parent, string localName)
        {
            if (parent == null) return null;
            foreach (XmlNode c in parent.ChildNodes)
                if (c.NodeType == XmlNodeType.Element && string.Equals(c.LocalName, localName, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        internal static string TextOf(XmlNode parent, string localName)
        {
            XmlNode c = FirstChild(parent, localName);
            return c != null ? c.InnerText : "";
        }

        /// <summary>从 HTTP 读取 description.xml 并解析；失败返回 null。</summary>
        public static XiaoduSpeakerInfo FetchInfo(string locationUrl, int timeoutMs)
        {
            if (string.IsNullOrEmpty(locationUrl)) return null;
            try
            {
                string xml = HttpGet(locationUrl, timeoutMs);
                return ParseDescription(xml, locationUrl);
            }
            catch { return null; }
        }

        internal static string HttpGet(string url, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.Proxy = null;
            req.KeepAlive = false;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        /// <summary>为小度音箱生成设备资料（显示在主界面与设备资料页）。</summary>
        public static DeviceProfile BuildProfile(XiaoduSpeakerInfo info)
        {
            string name = info != null ? CleanName(info.FriendlyName) : "小度智能音箱";
            XiaoduModelSpec spec = XiaoduCatalog.Match(info);
            DeviceProfile p = new DeviceProfile();
            p.Key = spec != null ? "xiaodu:model:" + spec.Id : "xiaodu:device";
            p.Brand = "百度小度";
            p.Model = spec != null ? spec.Name : name;
            p.Category = spec != null ? spec.Category : "智能音箱";
            p.Summary = spec != null
                ? spec.Category + (spec.Screen != "无屏" && !string.IsNullOrEmpty(spec.Screen) ? " · " + spec.Screen : "") + " · 局域网控制"
                : "智能音箱 · 局域网控制（音量 / 播放 / 投放）";
            string baseDesc = "通过音箱本机 DuerOS-Render（UPnP MediaRenderer）服务直接控制音量、静音、播放/暂停/停止，并可把本机音频经局域网投放到音箱播放；每次写入后回读音箱真实状态。";
            if (spec != null)
            {
                string kindPart = spec.Category + (spec.Screen != "无屏" && !string.IsNullOrEmpty(spec.Screen) ? " · " + spec.Screen : "");
                p.Description = "识别型号：小度「" + spec.Name + "」（" + kindPart + "）。" + spec.Description + " " + baseDesc;
            }
            else
                p.Description = "小度智能音箱（未收录具体型号，按 DuerOS-Render 通用能力显示）。" + baseDesc;
            p.Verified = false;
            p.DriverName = "小度官方 App + 掌外内置 DuerOS-Render 控制";
            p.DriverStatus = "已适配局域网控制" + (spec != null ? " · 型号资料已收录" : " · 型号资料待补充");
            p.Facts.Clear();
            p.Facts.Add(new DeviceFact("产品型号", spec != null ? spec.Name : name));
            p.Facts.Add(new DeviceFact("设备类型", spec != null ? spec.Category : "智能音箱"));
            p.Facts.Add(new DeviceFact("屏幕", spec != null && !string.IsNullOrEmpty(spec.Screen) ? spec.Screen : "无屏 / 以真机为准"));
            if (spec != null && !string.IsNullOrEmpty(spec.Speaker)) p.Facts.Add(new DeviceFact("扬声器", spec.Speaker));
            if (spec != null && !string.IsNullOrEmpty(spec.Power)) p.Facts.Add(new DeviceFact("供电", spec.Power));
            if (spec != null && !string.IsNullOrEmpty(spec.SizeAndYear)) p.Facts.Add(new DeviceFact("尺寸 / 发布", spec.SizeAndYear));
            p.Facts.Add(new DeviceFact("连接方式", "局域网 UPnP · " + (info != null && !string.IsNullOrEmpty(info.HostPort) ? info.HostPort : "自动发现")));
            p.Facts.Add(new DeviceFact("已适配控制", "音量 / 播放 / 本机投放"));
            p.Sources.Clear();
            p.Sources.Add(new DeviceSource("小度官方 App v6.1.1（com.baidu.duer.superapp）能力对照", "https://xiaodu.baidu.com/"));
            if (spec != null)
            {
                p.Sources.Add(new DeviceSource("中关村在线 · 小度智能音箱/智能屏型号库", "https://detail.zol.com.cn/speaker/xiaodu/zhangzhou/cheap_pic.html"));
                p.Sources.Add(new DeviceSource("抖音百科 · 小度品牌与系列产品", "https://m.baike.com/wiki/%E5%B0%8F%E5%BA%A6/11855054"));
                if (!string.IsNullOrEmpty(spec.ExtraSourceUrl))
                    p.Sources.Add(new DeviceSource(spec.ExtraSourceTitle, spec.ExtraSourceUrl));
            }
            return p;
        }
    }

    /// <summary>记录最近一次发现到的小度音箱（供设置页打开时复用，避免重复 SSDP 扫描）。</summary>
    public static class XiaoduSpeakerDirectory
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, XiaoduSpeakerInfo> Map = new Dictionary<string, XiaoduSpeakerInfo>(StringComparer.OrdinalIgnoreCase);

        public static void Remember(XiaoduSpeakerInfo info)
        {
            if (info == null || string.IsNullOrEmpty(info.Key)) return;
            lock (Sync) { Map[info.Key] = info; }
        }

        public static XiaoduSpeakerInfo Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            lock (Sync)
            {
                XiaoduSpeakerInfo info;
                return Map.TryGetValue(key, out info) ? info : null;
            }
        }

        public static XiaoduSpeakerInfo First()
        {
            lock (Sync)
            {
                foreach (KeyValuePair<string, XiaoduSpeakerInfo> kv in Map) return kv.Value;
                return null;
            }
        }

        public static List<XiaoduSpeakerInfo> All()
        {
            lock (Sync) { return new List<XiaoduSpeakerInfo>(Map.Values); }
        }

        public static void Clear() { lock (Sync) { Map.Clear(); } }
    }

    /// <summary>SSDP 发现局域网内的小度 DuerOS-Render 设备。</summary>
    public static class XiaoduSpeakerDiscovery
    {
        private static List<IPAddress> LocalIPv4Addresses()
        {
            List<IPAddress> list = new List<IPAddress>();
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic == null || nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties props;
                    try { props = nic.GetIPProperties(); } catch { continue; }
                    if (props == null) continue;
                    UnicastIPAddressInformationCollection addrs = props.UnicastAddresses;
                    if (addrs == null) continue;
                    for (int j = 0; j < addrs.Count; j++)
                    {
                        IPAddress ip = addrs[j].Address;
                        if (ip == null || ip.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (IPAddress.IsLoopback(ip)) continue;
                        string s = ip.ToString();
                        if (s.StartsWith("169.254.", StringComparison.Ordinal)) continue;
                        bool dup = false;
                        for (int k = 0; k < list.Count; k++) if (list[k].Equals(ip)) { dup = true; break; }
                        if (!dup) list.Add(ip);
                    }
                }
            }
            catch { }
            return list;
        }

        /// <summary>
        /// 每个活跃 IPv4 网卡分别发送 SSDP 探测。多网卡（如同时插网线 + Wi-Fi）时，
        /// 系统默认路由可能不在音箱所在网段，只发一个默认接口会永久找不到音箱或误判离线。
        /// </summary>
        public static List<XiaoduSpeakerInfo> Discover(int timeoutMs)
        {
            List<XiaoduSpeakerInfo> result = new List<XiaoduSpeakerInfo>();
            List<string> locations = new List<string>();
            List<UdpClient> socks = new List<UdpClient>();
            try
            {
                string msg = "M-SEARCH * HTTP/1.1\r\n"
                    + "HOST: 239.255.255.250:1900\r\n"
                    + "MAN: \"ssdp:discover\"\r\n"
                    + "MX: 1\r\n"
                    + "ST: urn:schemas-upnp-org:device:MediaRenderer:1\r\n"
                    + "USER-AGENT: Windows/10 UPnP/1.0 ZhangwaiHub/18.40\r\n\r\n";
                byte[] data = Encoding.ASCII.GetBytes(msg);
                IPEndPoint mcast = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
                List<IPAddress> ips = LocalIPv4Addresses();
                if (ips.Count == 0) ips.Add(IPAddress.Any);
                for (int i = 0; i < ips.Count; i++)
                {
                    IPAddress ip = ips[i];
                    UdpClient udp = null;
                    try
                    {
                        udp = new UdpClient(AddressFamily.InterNetwork);
                        udp.Client.Bind(new IPEndPoint(ip, 0));
                        if (!ip.Equals(IPAddress.Any))
                        {
                            try { udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, ip.GetAddressBytes()); } catch { }
                        }
                        try { udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 4); } catch { }
                        udp.Send(data, data.Length, mcast);
                        udp.Client.Blocking = false;
                        socks.Add(udp);
                    }
                    catch
                    {
                        if (udp != null) { try { udp.Close(); } catch { } }
                    }
                }
                DateTime until = DateTime.UtcNow.AddMilliseconds(Math.Max(400, timeoutMs));
                while (DateTime.UtcNow < until)
                {
                    bool gotAny = false;
                    for (int i = 0; i < socks.Count; i++)
                    {
                        UdpClient udp = socks[i];
                        try
                        {
                            while (udp.Available > 0)
                            {
                                IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);
                                byte[] resp = udp.Receive(ref ep);
                                gotAny = true;
                                string text = Encoding.ASCII.GetString(resp);
                                string loc = HeaderValue(text, "LOCATION");
                                if (loc.Length > 0 && !ContainsIgnoreCase(locations, loc)) locations.Add(loc);
                            }
                        }
                        catch { }
                    }
                    if (!gotAny) Thread.Sleep(25);
                }
            }
            catch { }
            finally
            {
                for (int i = 0; i < socks.Count; i++) { try { socks[i].Close(); } catch { } }
            }

            for (int i = 0; i < locations.Count; i++)
            {
                XiaoduSpeakerInfo info = XiaoduSpeaker.FetchInfo(locations[i], 1100);
                if (info != null && XiaoduSpeaker.IsXiaoduInfo(info))
                {
                    XiaoduSpeakerDirectory.Remember(info);
                    result.Add(info);
                }
            }
            return result;
        }

        private static string HeaderValue(string http, string name)
        {
            if (string.IsNullOrEmpty(http)) return "";
            string[] lines = http.Replace("\r\n", "\n").Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                int c = lines[i].IndexOf(':');
                if (c <= 0) continue;
                string k = lines[i].Substring(0, c).Trim();
                if (string.Equals(k, name, StringComparison.OrdinalIgnoreCase)) return lines[i].Substring(c + 1).Trim();
            }
            return "";
        }

        private static bool ContainsIgnoreCase(List<string> list, string v)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], v, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }

    /// <summary>小度音箱本机 UPnP 控制客户端（每次写入后回读确认）。</summary>
    public sealed class XiaoduSpeakerClient
    {
        private readonly object _io = new object();
        private XiaoduSpeakerInfo _info;

        public XiaoduSpeakerInfo Info { get { return _info; } }

        public XiaoduSpeakerClient(XiaoduSpeakerInfo info)
        {
            _info = info;
        }

        static XiaoduSpeakerClient()
        {
            try { ServicePointManager.Expect100Continue = false; } catch { }
        }

        public bool Refresh()
        {
            if (_info == null) return false;
            XiaoduSpeakerInfo fresh = XiaoduSpeaker.FetchInfo(_info.LocationUrl, 1500);
            if (fresh == null) return false;
            _info = fresh;
            XiaoduSpeakerDirectory.Remember(fresh);
            return true;
        }

        public static XiaoduSpeakerClient Open(string key, int discoverTimeoutMs)
        {
            XiaoduSpeakerInfo info = XiaoduSpeakerDirectory.Get(key);
            if (info == null) info = XiaoduSpeakerDirectory.First();
            if (info != null)
            {
                XiaoduSpeakerInfo fresh = XiaoduSpeaker.FetchInfo(info.LocationUrl, 900);
                if (fresh != null)
                {
                    XiaoduSpeakerDirectory.Remember(fresh);
                    return new XiaoduSpeakerClient(fresh);
                }
            }
            List<XiaoduSpeakerInfo> list = XiaoduSpeakerDiscovery.Discover(discoverTimeoutMs);
            if (list.Count > 0) return new XiaoduSpeakerClient(list[0]);
            return null;
        }

        private string Url(string path)
        {
            string b = _info.BaseUrl ?? "";
            if (b.EndsWith("/", StringComparison.Ordinal)) b = b.Substring(0, b.Length - 1);
            return b + path;
        }

        private bool Call(string controlPath, string serviceType, string action, string args,
            out Dictionary<string, string> values, out string error)
        {
            values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            error = "";
            string body = "<?xml version=\"1.0\" encoding=\"utf-8\"?>"
                + "<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\">"
                + "<s:Body><u:" + action + " xmlns:u=\"" + XmlEscape(serviceType) + "\">" + (args ?? "") + "</u:" + action + "></s:Body></s:Envelope>";
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(Url(controlPath));
                req.Method = "POST";
                req.Timeout = 2500;
                req.ReadWriteTimeout = 2500;
                req.Proxy = null;
                req.KeepAlive = false;
                req.ContentType = "text/xml; charset=\"utf-8\"";
                req.Headers["SOAPACTION"] = "\"" + serviceType + "#" + action + "\"";
                req.ContentLength = bytes.Length;
                using (Stream s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string text = sr.ReadToEnd();
                    ParseSoapValues(text, values);
                    return true;
                }
            }
            catch (WebException wex)
            {
                string fault = "";
                try
                {
                    if (wex.Response != null)
                    {
                        using (StreamReader sr = new StreamReader(wex.Response.GetResponseStream(), Encoding.UTF8))
                            fault = sr.ReadToEnd();
                    }
                }
                catch { }
                error = ParseSoapFault(fault);
                if (error.Length == 0) error = "连接音箱失败：" + wex.Message;
                return false;
            }
            catch (Exception ex)
            {
                error = "连接音箱失败：" + ex.Message;
                return false;
            }
        }

        internal static void ParseSoapValues(string xml, Dictionary<string, string> values)
        {
            if (string.IsNullOrEmpty(xml)) return;
            try
            {
                XmlDocument doc = new XmlDocument();
                doc.XmlResolver = null;
                doc.LoadXml(xml);
                XmlNode env = doc.DocumentElement;
                XmlNode body = XiaoduSpeaker.FirstChild(env, "Body");
                XmlNode resp = body != null ? body.FirstChild : null;
                if (resp == null) return;
                foreach (XmlNode c in resp.ChildNodes)
                    if (c.NodeType == XmlNodeType.Element) values[c.LocalName] = c.InnerText;
            }
            catch { }
        }

        internal static string ParseSoapFault(string xml)
        {
            if (string.IsNullOrEmpty(xml)) return "";
            try
            {
                XmlDocument doc = new XmlDocument();
                doc.XmlResolver = null;
                doc.LoadXml(xml);
                string code = "";
                string desc = "";
                foreach (XmlNode n in doc.GetElementsByTagName("*"))
                {
                    if (string.Equals(n.LocalName, "errorCode", StringComparison.OrdinalIgnoreCase)) code = (n.InnerText ?? "").Trim();
                    else if (string.Equals(n.LocalName, "errorDescription", StringComparison.OrdinalIgnoreCase)) desc = (n.InnerText ?? "").Trim();
                }
                if (code.Length > 0 || desc.Length > 0) return "UPnP 错误 " + code + "：" + desc;
            }
            catch { }
            return "";
        }

        private static string XmlEscape(string s)
        {
            return SecurityElement.Escape(s ?? "");
        }

        public XiaoduSpeakerSnapshot ReadSnapshot()
        {
            XiaoduSpeakerSnapshot st = new XiaoduSpeakerSnapshot();
            lock (_io)
            {
                if (_info == null) { st.Error = "尚未发现小度音箱"; return st; }
                Dictionary<string, string> v;
                string err;
                if (!Call(_info.RenderControlPath, _info.RenderControlType, "GetVolume",
                    "<InstanceID>0</InstanceID><Channel>Master</Channel>", out v, out err))
                { st.Error = err; return st; }
                string sv;
                int vol;
                if (!v.TryGetValue("CurrentVolume", out sv) || !int.TryParse(sv, out vol))
                { st.Error = "音箱未返回音量"; return st; }
                st.Volume = vol;

                if (Call(_info.RenderControlPath, _info.RenderControlType, "GetMute",
                    "<InstanceID>0</InstanceID><Channel>Master</Channel>", out v, out err))
                {
                    string sm;
                    if (v.TryGetValue("CurrentMute", out sm)) st.Muted = sm == "1" || sm.Equals("true", StringComparison.OrdinalIgnoreCase);
                }

                if (Call(_info.TransportControlPath, _info.TransportControlType, "GetTransportInfo",
                    "<InstanceID>0</InstanceID>", out v, out err))
                {
                    string ts;
                    if (v.TryGetValue("CurrentTransportState", out ts)) st.TransportState = ts;
                }
                else
                {
                    st.Error = err.Length > 0 ? err : "音箱未返回播放状态";
                    return st;
                }

                Dictionary<string, string> mi;
                string e2;
                if (Call(_info.TransportControlPath, _info.TransportControlType, "GetMediaInfo",
                    "<InstanceID>0</InstanceID>", out mi, out e2))
                {
                    string uri;
                    if (mi.TryGetValue("CurrentURI", out uri)) st.CurrentUri = uri;
                    string dur;
                    if (mi.TryGetValue("MediaDuration", out dur)) st.Duration = dur;
                }
                Dictionary<string, string> pi;
                string e3;
                if (Call(_info.TransportControlPath, _info.TransportControlType, "GetPositionInfo",
                    "<InstanceID>0</InstanceID>", out pi, out e3))
                {
                    string rel;
                    if (pi.TryGetValue("RelTime", out rel)) st.RelTime = rel;
                    string dur2;
                    if (pi.TryGetValue("TrackDuration", out dur2) && !string.IsNullOrEmpty(dur2) && dur2 != "NOT_IMPLEMENTED") st.Duration = dur2;
                }
                st.Ok = true;
                _info.LastSeenUtc = DateTime.UtcNow;
            }
            return st;
        }

        public XiaoduSpeakerOpResult SetVolume(int target)
        {
            if (target < 0) target = 0;
            if (target > 100) target = 100;
            XiaoduSpeakerOpResult r = new XiaoduSpeakerOpResult();
            lock (_io)
            {
                Dictionary<string, string> v; string err;
                if (!Call(_info.RenderControlPath, _info.RenderControlType, "SetVolume",
                    "<InstanceID>0</InstanceID><Channel>Master</Channel><DesiredVolume>" + target + "</DesiredVolume>", out v, out err))
                { r.Error = err; return r; }
                if (!Call(_info.RenderControlPath, _info.RenderControlType, "GetVolume",
                    "<InstanceID>0</InstanceID><Channel>Master</Channel>", out v, out err))
                { r.Error = "写入后回读失败：" + err; return r; }
                string sv; int actual;
                if (!v.TryGetValue("CurrentVolume", out sv) || !int.TryParse(sv, out actual))
                { r.Error = "写入后未回读到音量"; return r; }
                r.ActualVolume = actual;
                r.Ok = actual == target;
                if (!r.Ok) r.Error = "回读音量 " + actual + "% 与目标 " + target + "% 不一致";
                else r.Message = "音量已设为 " + actual + "%（音箱回读确认）";
                _info.LastSeenUtc = DateTime.UtcNow;
            }
            return r;
        }

        public XiaoduSpeakerOpResult SetMute(bool mute)
        {
            XiaoduSpeakerOpResult r = new XiaoduSpeakerOpResult();
            lock (_io)
            {
                Dictionary<string, string> v; string err;
                if (!Call(_info.RenderControlPath, _info.RenderControlType, "SetMute",
                    "<InstanceID>0</InstanceID><Channel>Master</Channel><DesiredMute>" + (mute ? "1" : "0") + "</DesiredMute>", out v, out err))
                { r.Error = err; return r; }
                if (!Call(_info.RenderControlPath, _info.RenderControlType, "GetMute",
                    "<InstanceID>0</InstanceID><Channel>Master</Channel>", out v, out err))
                { r.Error = "写入后回读失败：" + err; return r; }
                string sm;
                bool actual = false;
                if (v.TryGetValue("CurrentMute", out sm)) actual = sm == "1" || sm.Equals("true", StringComparison.OrdinalIgnoreCase);
                r.ActualMuted = actual;
                r.Ok = actual == mute;
                if (!r.Ok) r.Error = "回读静音状态与目标不一致";
                else r.Message = mute ? "已静音（音箱回读确认）" : "已取消静音（音箱回读确认）";
                _info.LastSeenUtc = DateTime.UtcNow;
            }
            return r;
        }

        public XiaoduSpeakerOpResult Transport(string action)
        {
            XiaoduSpeakerOpResult r = new XiaoduSpeakerOpResult();
            string args = action == "Play" ? "<InstanceID>0</InstanceID><Speed>1</Speed>" : "<InstanceID>0</InstanceID>";
            lock (_io)
            {
                Dictionary<string, string> v; string err;
                if (!Call(_info.TransportControlPath, _info.TransportControlType, action, args, out v, out err))
                { r.Error = err; return r; }
                if (!Call(_info.TransportControlPath, _info.TransportControlType, "GetTransportInfo",
                    "<InstanceID>0</InstanceID>", out v, out err))
                { r.Error = "写入后回读失败：" + err; return r; }
                string st;
                if (v.TryGetValue("CurrentTransportState", out st)) r.ActualState = st;
                r.Ok = true;
                r.Message = "播放状态回读：" + XiaoduSpeakerStateLabel(r.ActualState);
                _info.LastSeenUtc = DateTime.UtcNow;
            }
            return r;
        }

        public XiaoduSpeakerOpResult SetMediaUri(string url, string title, string mime)
        {
            XiaoduSpeakerOpResult r = new XiaoduSpeakerOpResult();
            string safeTitle = XmlEscape(string.IsNullOrEmpty(title) ? "掌外投放音频" : title);
            string safeUrl = XmlEscape(url);
            string safeMime = XmlEscape(string.IsNullOrEmpty(mime) ? "audio/mpeg" : mime);
            string meta = "<DIDL-Lite xmlns=\"urn:schemas-upnp-org:metadata-1-0/DIDL-Lite/\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:upnp=\"urn:schemas-upnp-org:metadata-1-0/upnp/\">"
                + "<item id=\"1\" parentID=\"0\" restricted=\"1\"><dc:title>" + safeTitle + "</dc:title>"
                + "<upnp:class>object.item.audioItem.musicTrack</upnp:class>"
                + "<res protocolInfo=\"http-get:*:" + safeMime + ":*\">" + safeUrl + "</res></item></DIDL-Lite>";
            string args = "<InstanceID>0</InstanceID><CurrentURI>" + safeUrl + "</CurrentURI><CurrentURIMetaData>" + XmlEscape(meta) + "</CurrentURIMetaData>";
            lock (_io)
            {
                Dictionary<string, string> v; string err;
                if (!Call(_info.TransportControlPath, _info.TransportControlType, "SetAVTransportURI", args, out v, out err))
                { r.Error = err; return r; }
                if (!Call(_info.TransportControlPath, _info.TransportControlType, "GetMediaInfo",
                    "<InstanceID>0</InstanceID>", out v, out err))
                { r.Error = "投放后回读失败：" + err; return r; }
                string cur;
                v.TryGetValue("CurrentURI", out cur);
                r.Ok = cur == url;
                if (!r.Ok) r.Error = "音箱回读的媒体地址与投放地址不一致";
                else r.Message = "音源地址已写入音箱（回读确认）";
                _info.LastSeenUtc = DateTime.UtcNow;
            }
            return r;
        }

        public static string XiaoduSpeakerStateLabel(string state)
        {
            switch ((state ?? "").ToUpperInvariant())
            {
                case "PLAYING": return "播放中";
                case "PAUSED_PLAYBACK": return "已暂停";
                case "STOPPED": return "已停止";
                case "TRANSITIONING": return "缓冲中";
                case "NO_MEDIA_PRESENT": return "待机";
                case "": return "未知";
                default: return state;
            }
        }
    }

    /// <summary>
    /// 本机局域网音频投放服务：在掌外进程内监听一个随机高端口，把选中的音频文件提供给音箱拉流。
    /// 不安装服务、不调用外部 exe；支持 HEAD / Range 请求，便于音箱边下边播。
    /// </summary>
    public sealed class XiaoduMediaServer : IDisposable
    {
        private readonly string _filePath;
        private readonly string _localIp;
        private readonly string _token;
        private TcpListener _listener;
        private Thread _thread;
        private volatile bool _stopping;
        private TcpClient _activeClient;
        private long _hitCount;
        private DateTime _lastRequestUtc = DateTime.MinValue;

        public int Port { get; private set; }
        public string Url { get; private set; }
        public long HitCount { get { return Interlocked.Read(ref _hitCount); } }
        public DateTime LastRequestUtc { get { return _lastRequestUtc; } }
        public string FileName { get { return Path.GetFileName(_filePath); } }
        public string Mime { get { return MimeFor(_filePath); } }

        /// <summary>判断音箱当前回读的媒体地址是否由本实例提供。</summary>
        public bool OwnsUri(string uri)
        {
            if (string.IsNullOrEmpty(uri) || Port == 0) return false;
            return uri.IndexOf(":" + Port + "/" + _token + "/", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public XiaoduMediaServer(string filePath, string localIp)
        {
            _filePath = filePath;
            _localIp = localIp;
            _token = Guid.NewGuid().ToString("N").Substring(0, 10);
        }

        /// <summary>选择与音箱同网段的本机 IPv4 地址（由系统路由表决定）。</summary>
        public static string PickLocalIp(string remoteIp)
        {
            try
            {
                IPAddress rip;
                if (!IPAddress.TryParse(remoteIp, out rip)) return "";
                using (Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.Connect(new IPEndPoint(rip, 49494));
                    IPEndPoint ep = s.LocalEndPoint as IPEndPoint;
                    return ep != null ? ep.Address.ToString() : "";
                }
            }
            catch { return ""; }
        }

        public static string MimeFor(string path)
        {
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            switch (ext)
            {
                case ".mp3": return "audio/mpeg";
                case ".wav": return "audio/wav";
                case ".flac": return "audio/flac";
                case ".m4a": return "audio/mp4";
                case ".aac": return "audio/aac";
                case ".ogg": return "audio/ogg";
                case ".wma": return "audio/x-ms-wma";
                default: return "audio/mpeg";
            }
        }

        public bool Start(out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(_filePath) || !File.Exists(_filePath)) { error = "音频文件不存在"; return false; }
            if (string.IsNullOrEmpty(_localIp)) { error = "未找到与音箱同网段的本机 IPv4 地址"; return false; }
            try
            {
                int start = 39100 + (Math.Abs(_token.GetHashCode()) % 700);
                for (int i = 0; i < 60; i++)
                {
                    int port = start + i;
                    if (port > 39999) port = 39100 + (port - 40000);
                    try
                    {
                        TcpListener l = new TcpListener(IPAddress.Any, port);
                        l.Start(8);
                        _listener = l;
                        Port = port;
                        break;
                    }
                    catch { }
                }
                if (_listener == null) { error = "本机没有可用的局域网投放端口"; return false; }
                string name = Path.GetFileName(_filePath);
                Url = "http://" + _localIp + ":" + Port + "/" + _token + "/" + Uri.EscapeDataString(name);
                _thread = new Thread(AcceptLoop);
                _thread.IsBackground = true;
                _thread.Name = "XiaoduMediaServer";
                _thread.Start();
                return true;
            }
            catch (Exception ex) { error = "启动本机投放服务失败：" + ex.Message; return false; }
        }

        private void AcceptLoop()
        {
            while (!_stopping)
            {
                try
                {
                    TcpClient c = _listener.AcceptTcpClient();
                    _activeClient = c;
                    ThreadPool.QueueUserWorkItem(delegate(object o) { HandleClient((TcpClient)o); }, c);
                }
                catch
                {
                    if (_stopping) break;
                    Thread.Sleep(30);
                }
            }
        }

        private void HandleClient(TcpClient client)
        {
            try
            {
                client.ReceiveTimeout = 4000;
                client.SendTimeout = 8000;
                using (client)
                using (NetworkStream ns = client.GetStream())
                {
                    string header = ReadHeaders(ns);
                    if (header.Length == 0) return;
                    string[] lines = header.Replace("\r\n", "\n").Split('\n');
                    string[] first = lines[0].Split(' ');
                    if (first.Length < 2) return;
                    string method = first[0].ToUpperInvariant();
                    string path = first[1];
                    int q = path.IndexOf('?');
                    if (q >= 0) path = path.Substring(0, q);

                    if (!path.Contains("/" + _token + "/"))
                    {
                        WriteSimple(ns, "404 Not Found", "Not Found", "text/plain", "not found");
                        return;
                    }

                    bool head = method == "HEAD";
                    string range = "";
                    for (int i = 1; i < lines.Length; i++)
                    {
                        int c = lines[i].IndexOf(':');
                        if (c <= 0) continue;
                        if (string.Equals(lines[i].Substring(0, c).Trim(), "Range", StringComparison.OrdinalIgnoreCase))
                            range = lines[i].Substring(c + 1).Trim();
                    }

                    long total = new FileInfo(_filePath).Length;
                    long start = 0, end = total - 1;
                    bool partial = false;
                    if (range.Length > 0 && range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
                    {
                        string spec = range.Substring(6).Split(',')[0].Trim();
                        int dash = spec.IndexOf('-');
                        if (dash >= 0)
                        {
                            string a = spec.Substring(0, dash).Trim();
                            string b = spec.Substring(dash + 1).Trim();
                            if (a.Length == 0 && b.Length > 0)
                            {
                                long suffix;
                                if (long.TryParse(b, out suffix)) { start = Math.Max(0, total - suffix); partial = true; }
                            }
                            else
                            {
                                long s0, e0;
                                if (long.TryParse(a, out s0)) start = s0;
                                if (b.Length > 0 && long.TryParse(b, out e0)) end = Math.Min(e0, total - 1);
                                partial = true;
                            }
                        }
                    }
                    if (start < 0) start = 0;
                    if (end < start || end >= total) end = total - 1;
                    long len = end - start + 1;
                    if (len < 0) len = 0;

                    Interlocked.Increment(ref _hitCount);
                    _lastRequestUtc = DateTime.UtcNow;

                    StringBuilder h = new StringBuilder();
                    h.Append(partial ? "HTTP/1.1 206 Partial Content\r\n" : "HTTP/1.1 200 OK\r\n");
                    h.Append("Content-Type: ").Append(Mime).Append("\r\n");
                    h.Append("Accept-Ranges: bytes\r\n");
                    h.Append("Content-Length: ").Append(len).Append("\r\n");
                    if (partial) h.Append("Content-Range: bytes ").Append(start).Append("-").Append(end).Append("/").Append(total).Append("\r\n");
                    h.Append("Connection: close\r\n\r\n");
                    byte[] hb = Encoding.ASCII.GetBytes(h.ToString());
                    ns.Write(hb, 0, hb.Length);
                    if (head) return;

                    using (FileStream fs = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        fs.Seek(start, SeekOrigin.Begin);
                        byte[] buf = new byte[65536];
                        long left = len;
                        while (left > 0 && !_stopping)
                        {
                            int want = (int)Math.Min(buf.Length, left);
                            int read = fs.Read(buf, 0, want);
                            if (read <= 0) break;
                            ns.Write(buf, 0, read);
                            left -= read;
                        }
                    }
                }
            }
            catch { }
            finally
            {
                try { if (client != null) client.Close(); } catch { }
            }
        }

        private static void WriteSimple(NetworkStream ns, string status, string title, string mime, string text)
        {
            try
            {
                byte[] b = Encoding.UTF8.GetBytes(text ?? "");
                string h = "HTTP/1.1 " + status + "\r\nContent-Type: " + mime + "\r\nContent-Length: " + b.Length + "\r\nConnection: close\r\n\r\n";
                byte[] hb = Encoding.ASCII.GetBytes(h);
                ns.Write(hb, 0, hb.Length);
                ns.Write(b, 0, b.Length);
            }
            catch { }
        }

        private static string ReadHeaders(NetworkStream ns)
        {
            MemoryStream ms = new MemoryStream();
            byte[] one = new byte[1];
            int matched = 0;
            while (ms.Length < 16384)
            {
                int n = ns.Read(one, 0, 1);
                if (n <= 0) break;
                ms.WriteByte(one[0]);
                if ((matched == 0 || matched == 2) && one[0] == (byte)'\r') matched++;
                else if ((matched == 1 || matched == 3) && one[0] == (byte)'\n') matched++;
                else matched = (one[0] == (byte)'\r') ? 1 : 0;
                if (matched == 4) break;
            }
            return Encoding.ASCII.GetString(ms.ToArray());
        }

        public void Stop()
        {
            _stopping = true;
            try { if (_activeClient != null) _activeClient.Close(); } catch { }
            try { if (_listener != null) _listener.Stop(); } catch { }
            _listener = null;
            _activeClient = null;
            try { if (_thread != null && _thread.IsAlive) _thread.Join(500); } catch { }
        }

        public void Dispose() { Stop(); }
    }
}