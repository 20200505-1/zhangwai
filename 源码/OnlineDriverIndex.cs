using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace PeripheralBattery
{
    public sealed class OnlineDriverEntry
    {
        public string Name;
        public string Url;
        public string Features;
        // 品牌官方入口（官网 / 官方 HUB / 支持页），与网页驱动、同类软件兼容参考区分
        public bool Portal;
        // 同类软件兼容参考（BatteryHub / HeadsetControl 支持列表）
        public bool Compat;
    }

    public sealed class OnlineLookupResult
    {
        public string VidPid = "";
        public List<OnlineDriverEntry> Exact = new List<OnlineDriverEntry>();
        public List<OnlineDriverEntry> SameId = new List<OnlineDriverEntry>();
        public List<OnlineDriverEntry> Portals = new List<OnlineDriverEntry>();
        public List<OnlineDriverEntry> Compat = new List<OnlineDriverEntry>();

        public List<OnlineDriverEntry> WebPreferred
        {
            get { return Exact.Count > 0 ? Exact : SameId; }
        }

        public bool HasAny
        {
            get { return Exact.Count > 0 || SameId.Count > 0 || Portals.Count > 0 || Compat.Count > 0; }
        }

        /// <summary>卡片点击后统一展示的候选入口：网页驱动 > 品牌官方入口 > 同类软件兼容参考。</summary>
        public List<OnlineDriverEntry> Preferred
        {
            get
            {
                List<OnlineDriverEntry> list = new List<OnlineDriverEntry>();
                List<OnlineDriverEntry> web = WebPreferred;
                for (int i = 0; i < web.Count; i++) list.Add(web[i]);
                for (int i = 0; i < Portals.Count; i++) list.Add(Portals[i]);
                for (int i = 0; i < Compat.Count; i++) list.Add(Compat[i]);
                return list;
            }
        }

        public string BadgeText
        {
            get
            {
                if (Exact.Count > 0) return "网页驱动 \u2197";
                if (Portals.Count > 0)
                    return Portals.Count > 1 ? ("官方入口 \u00B7 " + Portals.Count + " 个 \u2197") : "官方入口 \u2197";
                if (SameId.Count > 0) return "网页驱动 \u00B7 " + SameId.Count + " 款 \u2197";
                if (Compat.Count > 0) return "兼容支持 \u2197";
                return "";
            }
        }

        public string Signature
        {
            get
            {
                if (!HasAny) return "";
                StringBuilder sb = new StringBuilder();
                sb.Append(Exact.Count).Append('/').Append(SameId.Count).Append('/').Append(Portals.Count).Append('/').Append(Compat.Count).Append(':');
                List<OnlineDriverEntry> list = Preferred;
                int n = Math.Min(list.Count, 5);
                for (int i = 0; i < n; i++) sb.Append(list[i].Url).Append(',');
                return sb.ToString();
            }
        }
    }

    /// <summary>
    /// Let Me Drive（letmedrive.cn）在线键盘驱动索引：
    /// 根据 VID:PID 与设备名称匹配对应的网页驱动页，离线使用内置种子索引，联网时可按需更新。
    /// 只读取公开的型号目录文本，不在本程序内执行任何远程脚本。
    /// </summary>
    public sealed class OnlineDriverIndex
    {
        public static readonly OnlineDriverIndex Shared = new OnlineDriverIndex();

        public const string IndexUrl = "https://letmedrive.cn/llms-full.txt";
        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

        private readonly object _sync = new object();
        private readonly object _updateSync = new object();
        private bool _loaded;
        private bool _updating;
        private Dictionary<string, List<OnlineDriverEntry>> _byId = new Dictionary<string, List<OnlineDriverEntry>>(StringComparer.OrdinalIgnoreCase);
        private List<OnlineDriverEntry> _all = new List<OnlineDriverEntry>();
        private DateTime _cacheTimeUtc = DateTime.MinValue;
        private string _loadedFrom = "";
        private readonly Dictionary<string, OnlineLookupResult> _lookupCache = new Dictionary<string, OnlineLookupResult>(StringComparer.OrdinalIgnoreCase);

        public int EntryCount { get { lock (_sync) return _all.Count; } }
        public int IdCount { get { lock (_sync) return _byId.Count; } }
        public string LoadedFrom { get { lock (_sync) return _loadedFrom; } }

        public bool IsUpdating { get { lock (_updateSync) return _updating; } }

        public static string ExtractVidPid(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            Match m = Regex.Match(text, "([0-9A-Fa-f]{4})\\s*:\\s*([0-9A-Fa-f]{4})");
            if (!m.Success) return "";
            return (m.Groups[1].Value + ":" + m.Groups[2].Value).ToUpperInvariant();
        }

        /// <summary>是否为标准 USB/HID 的 4:4 硬件 ID（蓝牙地址、名称等不算）。</summary>
        public static bool IsConcreteVidPid(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return Regex.IsMatch(text.Trim(), "^[0-9A-Fa-f]{4}:[0-9A-Fa-f]{4}$");
        }

        public void Load()
        {
            lock (_sync)
            {
                if (_loaded) return;
                _loaded = true;
            }
            string cachePath = AppPaths.ModelIndexCachePath;
            string seedPath = AppPaths.ModelIndexSeedPath;
            try
            {
                if (File.Exists(cachePath))
                {
                    LoadFile(cachePath, "在线缓存");
                    _cacheTimeUtc = File.GetLastWriteTimeUtc(cachePath);
                    return;
                }
            }
            catch { }
            try
            {
                if (File.Exists(seedPath))
                {
                    LoadFile(seedPath, "内置种子索引");
                    _cacheTimeUtc = File.GetLastWriteTimeUtc(seedPath);
                }
            }
            catch { }
        }

        private void LoadFile(string path, string source)
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            if (!Parse(text)) return;
            lock (_sync) { _loadedFrom = source; }
        }

        public void RefreshIfStaleAsync(Action onUpdated, Action<string> log)
        {
            bool need = false;
            lock (_sync)
            {
                if (!File.Exists(AppPaths.ModelIndexCachePath)) need = true;
                else if ((DateTime.UtcNow - _cacheTimeUtc) > MaxAge) need = true;
            }
            if (!need) return;
            RefreshAsync(delegate(bool ok, string message)
            {
                if (log != null) log("online model index refresh: " + message);
                if (ok && onUpdated != null)
                {
                    try { onUpdated(); } catch { }
                }
            }, log);
        }

        public void RefreshAsync(Action<bool, string> done, Action<string> log)
        {
            lock (_updateSync)
            {
                if (_updating)
                {
                    if (done != null) done(false, "正在更新中，请稍候");
                    return;
                }
                _updating = true;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = false;
                string msg = "更新失败";
                try
                {
                    string text = DownloadIndex();
                    if (!ValidateIndex(text)) throw new Exception("下载内容不是有效的 Let Me Drive 型号索引");
                    // 先解析验证，再写缓存并替换内存索引
                    Dictionary<string, List<OnlineDriverEntry>> newById;
                    List<OnlineDriverEntry> newAll;
                    if (!TryBuild(text, out newById, out newAll) || newAll.Count < 100)
                        throw new Exception("型号索引格式无法解析");
                    Directory.CreateDirectory(AppPaths.DataDir);
                    string tmp = AppPaths.ModelIndexCachePath + ".tmp";
                    File.WriteAllText(tmp, text, Encoding.UTF8);
                    if (File.Exists(AppPaths.ModelIndexCachePath)) File.Delete(AppPaths.ModelIndexCachePath);
                    File.Move(tmp, AppPaths.ModelIndexCachePath);
                    lock (_sync)
                    {
                        _byId = newById;
                        _all = newAll;
                        _lookupCache.Clear();
                        _cacheTimeUtc = DateTime.UtcNow;
                        _loadedFrom = "在线缓存";
                        _loaded = true;
                    }
                    ok = true;
                    msg = "在线型号库已更新：共 " + newAll.Count + " 款型号、" + newById.Count + " 个 VID:PID";
                }
                catch (Exception ex)
                {
                    msg = "更新失败：" + ex.Message;
                }
                finally
                {
                    lock (_updateSync) { _updating = false; }
                }
                if (log != null) { try { log("online model index: " + msg); } catch { } }
                if (done != null) { try { done(ok, msg); } catch { } }
            });
        }

        private static string DownloadIndex()
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(IndexUrl);
            req.Method = "GET";
            req.UserAgent = "PeripheralBattery/1.0 (Windows; LetMeDrive model lookup)";
            req.Timeout = 15000;
            req.ReadWriteTimeout = 15000;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
            {
                string text = sr.ReadToEnd();
                if (text.Length > 8 * 1024 * 1024) throw new Exception("索引文件过大");
                return text;
            }
        }

        private static bool ValidateIndex(string text)
        {
            return !string.IsNullOrEmpty(text)
                && text.IndexOf("Let Me Drive", StringComparison.OrdinalIgnoreCase) >= 0
                && text.IndexOf("VID:PID", StringComparison.OrdinalIgnoreCase) >= 0
                && text.IndexOf("letmedrive.cn", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool Parse(string text)
        {
            Dictionary<string, List<OnlineDriverEntry>> byId;
            List<OnlineDriverEntry> all;
            if (!TryBuild(text, out byId, out all)) return false;
            lock (_sync)
            {
                _byId = byId;
                _all = all;
            }
            return true;
        }

        private static bool TryBuild(string text, out Dictionary<string, List<OnlineDriverEntry>> byId, out List<OnlineDriverEntry> all)
        {
            byId = new Dictionary<string, List<OnlineDriverEntry>>(StringComparer.OrdinalIgnoreCase);
            all = new List<OnlineDriverEntry>();
            if (string.IsNullOrEmpty(text)) return false;
            Dictionary<string, OnlineDriverEntry> seenUrl = new Dictionary<string, OnlineDriverEntry>(StringComparer.OrdinalIgnoreCase);
            string[] lines = text.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None);
            Regex popular = new Regex("^- \\[(.+?)\\]\\((https://letmedrive\\.cn/k/[^)]+)\\)[:：]\\s*(.+)$", RegexOptions.Compiled);
            Regex idRx = new Regex("[0-9A-Fa-f]{4}:[0-9A-Fa-f]{4}", RegexOptions.Compiled);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length < 8 || line[0] != '-') continue;
                string name = null, url = null, features = null, idPart = null;
                int bar = line.IndexOf('|');
                if (bar > 0)
                {
                    string[] parts = line.Split('|');
                    if (parts.Length >= 4)
                    {
                        name = parts[0].StartsWith("- ") ? parts[0].Substring(2).Trim() : parts[0].Trim();
                        url = parts[1].Trim();
                        features = parts[2].Trim();
                        if (features.StartsWith("功能:", StringComparison.Ordinal) || features.StartsWith("功能：", StringComparison.Ordinal))
                            features = features.Substring(3).Trim();
                        idPart = parts[3].Trim();
                        int idx = idPart.IndexOf("VID:PID", StringComparison.OrdinalIgnoreCase);
                        if (idx >= 0) idPart = idPart.Substring(idx + 7).Trim();
                    }
                }
                else
                {
                    Match m = popular.Match(line);
                    if (m.Success)
                    {
                        name = m.Groups[1].Value.Trim();
                        url = m.Groups[2].Value.Trim();
                        string tail = m.Groups[3].Value.Trim();
                        idPart = tail;
                        int usb = tail.IndexOf("（USB", StringComparison.OrdinalIgnoreCase);
                        if (usb < 0) usb = tail.IndexOf("(USB", StringComparison.OrdinalIgnoreCase);
                        features = usb > 0 ? tail.Substring(0, usb).Trim() : "";
                        if (features.StartsWith("支持", StringComparison.Ordinal)) features = features.Substring(2).Trim();
                    }
                }
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(url) || string.IsNullOrEmpty(idPart)) continue;
                if (url.IndexOf("letmedrive.cn/k/", StringComparison.OrdinalIgnoreCase) < 0) continue;
                OnlineDriverEntry entry;
                if (!seenUrl.TryGetValue(url, out entry))
                {
                    entry = new OnlineDriverEntry();
                    entry.Name = name;
                    entry.Url = url;
                    entry.Features = features ?? "";
                    seenUrl[url] = entry;
                    all.Add(entry);
                }
                MatchCollection ids = idRx.Matches(idPart);
                for (int k = 0; k < ids.Count; k++)
                {
                    string vidpid = ids[k].Value.ToUpperInvariant();
                    List<OnlineDriverEntry> list;
                    if (!byId.TryGetValue(vidpid, out list))
                    {
                        list = new List<OnlineDriverEntry>();
                        byId[vidpid] = list;
                    }
                    bool exists = false;
                    for (int j = 0; j < list.Count; j++) if (string.Equals(list[j].Url, url, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                    if (!exists) list.Add(entry);
                }
            }
            return all.Count > 0;
        }

        public OnlineLookupResult Lookup(string vidPid, string deviceName)
        {
            return Lookup(vidPid, deviceName, DeviceKind.Other);
        }

        /// <summary>
        /// 统一出口查询：
        /// 1) 键鼠（及未知外接设备）匹配 CROCIRIS 官方网页驱动 / Let Me Drive 网页驱动索引；
        /// 2) 所有带具体 VID:PID 或明确品牌名的设备匹配品牌官方 HUB / 支持页；
        /// 3) 用 BatteryHub 硬件 ID 与 HeadsetControl 型号列表给出同类软件兼容参考。
        /// 结果带短缓存，避免主界面高频刷新时重复分词匹配。
        /// </summary>
        public OnlineLookupResult Lookup(string vidPid, string deviceName, DeviceKind kind)
        {
            string id = ExtractVidPid(vidPid ?? "");
            string normalizedName = (deviceName ?? "").Trim();
            string cacheKey = id + "|" + normalizedName.ToLowerInvariant() + "|" + ((int)kind).ToString();
            lock (_sync)
            {
                OnlineLookupResult cached;
                if (_lookupCache.TryGetValue(cacheKey, out cached)) return cached;
            }
            OnlineLookupResult res = new OnlineLookupResult();
            res.VidPid = id.Length == 9 ? id : (vidPid ?? "").Trim().ToUpperInvariant();
            bool allowWeb = kind == DeviceKind.Keyboard || kind == DeviceKind.Mouse || kind == DeviceKind.Other;
            if (allowWeb)
            {
                // v1.0.4：CROCIRIS HUB 官方键鼠网页驱动优先于第三方 Let Me Drive 索引；
                // 官方支持 VID:PID 时直接给官方入口，不再混入其它网页驱动候选。
                List<OnlineDriverEntry> official = CrocirisDevices.Lookup(res.VidPid, deviceName);
                if (official.Count > 0)
                {
                    res.Exact = official;
                    res.SameId = new List<OnlineDriverEntry>(official);
                }
                else if (id.Length == 9 || IsConcreteVidPid(res.VidPid))
                {
                    Dictionary<string, List<OnlineDriverEntry>> byId;
                    List<OnlineDriverEntry> all;
                    lock (_sync)
                    {
                        byId = _byId;
                        all = _all;
                    }
                    List<OnlineDriverEntry> sameId;
                    if (id.Length == 9 && byId.TryGetValue(id, out sameId))
                        res.SameId = sameId;
                    if (!string.IsNullOrEmpty(deviceName))
                    {
                        List<OnlineDriverEntry> pool = res.SameId.Count > 0 ? res.SameId : all;
                        res.Exact = FindNameMatches(deviceName, pool);
                        // 如果同 VID:PID 里没有名称匹配（例如某些 2.4G 接收器共用通用 VID:PID），
                        // 再按型号名称到全量索引里找一次（如 前行者 X87 -> EWEADN X87 网页驱动）。
                        if (res.Exact.Count == 0 && res.SameId.Count > 0)
                            res.Exact = FindNameMatches(deviceName, all);
                    }
                }
            }

            // 品牌官方入口（键鼠 / 耳机 / 游戏外设等）：不限制种类，按品牌名匹配
            HashSet<string> seenUrl = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(normalizedName))
            {
                List<OnlineDriverEntry> portals = BrandAccessCatalog.Lookup(normalizedName);
                for (int i = 0; i < portals.Count; i++)
                {
                    if (!seenUrl.Add(portals[i].Url)) continue;
                    res.Portals.Add(portals[i]);
                }
            }
            // 同类软件兼容参考（BatteryHub / HeadsetControl）
            try
            {
                CompatLookupResult compat = CompatSupportCatalog.Shared.Lookup(id, normalizedName, kind);
                List<OnlineDriverEntry> compatEntries = CompatSupportCatalog.Shared.ToOnlineEntries(compat);
                for (int i = 0; i < compatEntries.Count; i++)
                {
                    if (!seenUrl.Add(compatEntries[i].Url)) continue;
                    res.Compat.Add(compatEntries[i]);
                }
            }
            catch { }

            lock (_sync)
            {
                if (_lookupCache.Count > 512) _lookupCache.Clear();
                _lookupCache[cacheKey] = res;
            }
            return res;
        }

        private static readonly string[] GenericTokens = new string[]
        {
            "keyboard", "mouse", "wireless", "wired", "dongle", "receiver", "usb", "gaming", "mechanical", "tri", "mode", "keypad", "pad",
            "键盘", "鼠标", "无线", "有线", "接收器", "三模", "双模", "游戏", "机械", "磁轴", "演示"
        };

        private static readonly Dictionary<string, string[]> BrandAliases = BuildBrandAliases();

        private static Dictionary<string, string[]> BuildBrandAliases()
        {
            Dictionary<string, string[]> d = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            AddAlias(d, "eweadn", "前行者");
            AddAlias(d, "hp", "惠普");
            AddAlias(d, "aula", "狼蛛");
            AddAlias(d, "mchose", "迈从");
            AddAlias(d, "ajazz", "黑爵");
            AddAlias(d, "dareu", "达尔优");
            AddAlias(d, "razer", "雷蛇");
            AddAlias(d, "logitech", "罗技");
            AddAlias(d, "langtu", "狼途");
            AddAlias(d, "xinmeng", "新盟");
            AddAlias(d, "xiberia", "西伯利亚");
            AddAlias(d, "attack shark", "攻击鲨");
            return d;
        }

        private static void AddAlias(Dictionary<string, string[]> d, string en, string cn)
        {
            d[en] = new string[] { en, cn };
            d[cn] = new string[] { en, cn };
        }

        private static List<string> Tokenize(string s)
        {
            List<string> tokens = new List<string>();
            if (string.IsNullOrEmpty(s)) return tokens;
            StringBuilder word = new StringBuilder();
            string low = s.ToLowerInvariant();
            for (int i = 0; i <= low.Length; i++)
            {
                char c = i < low.Length ? low[i] : ' ';
                bool isCjk = c >= 0x4e00 && c <= 0x9fff;
                if (char.IsLetterOrDigit(c) || c == '.')
                {
                    if (isCjk)
                    {
                        if (word.Length > 0) { tokens.Add(word.ToString()); word.Length = 0; }
                        tokens.Add(c.ToString());
                    }
                    else word.Append(c);
                }
                else
                {
                    if (word.Length > 0) { tokens.Add(word.ToString()); word.Length = 0; }
                }
            }
            // 连续中文合并成 2~4 字词，便于品牌匹配（如 "前行者" / "惠普" / "狼蛛"）
            List<string> merged = new List<string>();
            StringBuilder cjk = new StringBuilder();
            for (int i = 0; i <= tokens.Count; i++)
            {
                string t = i < tokens.Count ? tokens[i] : "";
                bool singleCjk = t.Length == 1 && t[0] >= 0x4e00 && t[0] <= 0x9fff;
                if (singleCjk)
                {
                    cjk.Append(t);
                }
                else
                {
                    if (cjk.Length >= 2) merged.Add(cjk.ToString());
                    cjk.Length = 0;
                    if (t.Length > 0) merged.Add(t);
                }
            }
            return merged;
        }

        private static bool IsGenericToken(string t)
        {
            if (string.IsNullOrEmpty(t)) return true;
            string s = t.ToLowerInvariant().TrimEnd('.');
            if (s.Length == 0) return true;
            for (int i = 0; i < GenericTokens.Length; i++)
            {
                string g = GenericTokens[i];
                if (s == g) return true;
                // 允许像 "2.4g" "2.4ghz" 这样的连接方式词
                if (g == "dongle" && s.EndsWith("dongle", StringComparison.Ordinal)) return true;
            }
            if (s == "2.4" || s == "2.4g" || s == "2.4ghz" || s == "ghz" || s == "4g") return true;
            return false;
        }

        private static bool IsBrandToken(string t)
        {
            return t.Length > 0 && BrandAliases.ContainsKey(t);
        }

        private static List<OnlineDriverEntry> FindNameMatches(string deviceName, List<OnlineDriverEntry> pool)
        {
            List<OnlineDriverEntry> result = new List<OnlineDriverEntry>();
            if (pool == null || pool.Count == 0 || string.IsNullOrEmpty(deviceName)) return result;
            List<string> devTokens = Tokenize(deviceName);
            HashSet<string> devBrandAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hasDevBrand = false;
            List<string> devModels = new List<string>();
            for (int i = 0; i < devTokens.Count; i++)
            {
                string t = devTokens[i];
                if (IsBrandToken(t))
                {
                    hasDevBrand = true;
                    string[] aliases = BrandAliases[t];
                    for (int k = 0; k < aliases.Length; k++) devBrandAliases.Add(aliases[k]);
                }
                else if (!IsGenericToken(t) && t.Length >= 2)
                {
                    if (t.Length >= 3 || HasDigit(t)) devModels.Add(t);
                }
            }
            if (devModels.Count == 0) return result;

            List<KeyValuePair<int, OnlineDriverEntry>> scored = new List<KeyValuePair<int, OnlineDriverEntry>>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string devNorm = NormalizeCompact(deviceName);
            for (int i = 0; i < pool.Count; i++)
            {
                OnlineDriverEntry e = pool[i];
                if (e == null || !seen.Add(e.Url)) continue;
                List<string> candTokens = Tokenize(e.Name);
                string candNorm = NormalizeCompact(e.Name);
                bool candidateHasBrand = false;
                bool brandMatch = false;
                List<string> candModels = new List<string>();
                for (int k = 0; k < candTokens.Count; k++)
                {
                    string ct = candTokens[k];
                    if (IsBrandToken(ct))
                    {
                        candidateHasBrand = true;
                        if (devBrandAliases.Contains(ct)) brandMatch = true;
                        string[] aliases = BrandAliases[ct];
                        for (int a = 0; a < aliases.Length; a++) if (devBrandAliases.Contains(aliases[a])) brandMatch = true;
                    }
                    else if (!IsGenericToken(ct) && ct.Length >= 2)
                    {
                        if (ct.Length >= 3 || HasDigit(ct)) candModels.Add(ct);
                    }
                }
                bool modelMatch = false;
                int matchedModels = 0;
                for (int a = 0; a < devModels.Count; a++)
                {
                    for (int b = 0; b < candModels.Count; b++)
                    {
                        if (devModels[a] == candModels[b]) { modelMatch = true; matchedModels++; break; }
                    }
                }
                if (!modelMatch) continue;
                // 候选和设备都带品牌时，要求品牌也匹配，避免把别的品牌的同型号键盘认成自己的
                if (hasDevBrand && candidateHasBrand && !brandMatch) continue;
                int score = 50;
                if (brandMatch) score += 40;
                else if (hasDevBrand && candidateHasBrand) continue;
                if (candNorm.Length >= 4 && devNorm.IndexOf(candNorm, StringComparison.Ordinal) >= 0) score += 30;
                if (matchedModels >= devModels.Count) score += 5;
                if (candModels.Count == matchedModels) score += 5; // 型号后缀完全一致（如 X87 优于 X87 HE）
                scored.Add(new KeyValuePair<int, OnlineDriverEntry>(score, e));
            }
            if (scored.Count == 0) return result;
            scored.Sort(delegate(KeyValuePair<int, OnlineDriverEntry> a, KeyValuePair<int, OnlineDriverEntry> b)
            {
                int c = b.Key.CompareTo(a.Key);
                if (c != 0) return c;
                return string.Compare(a.Value.Name, b.Value.Name, StringComparison.OrdinalIgnoreCase);
            });
            int best = scored[0].Key;
            for (int i = 0; i < scored.Count && i < 8; i++)
            {
                if (scored[i].Key < best) break;
                result.Add(scored[i].Value);
            }
            return result;
        }

        private static string NormalizeCompact(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string low = s.ToLowerInvariant();
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < low.Length; i++)
            {
                char c = low[i];
                if (char.IsLetterOrDigit(c)) sb.Append(c);
            }
            return sb.ToString();
        }

        private static bool HasDigit(string s)
        {
            for (int i = 0; i < s.Length; i++) if (s[i] >= '0' && s[i] <= '9') return true;
            return false;
        }
    }
}
