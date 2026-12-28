using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Xml;

namespace PeripheralBattery
{
    public sealed class DeviceFact
    {
        public string Label = "";
        public string Value = "";

        public DeviceFact() { }
        public DeviceFact(string label, string value) { Label = label; Value = value; }
    }

    public sealed class DeviceSource
    {
        public string Title = "";
        public string Url = "";

        public DeviceSource() { }
        public DeviceSource(string title, string url) { Title = title; Url = url; }
    }

    /// <summary>设备资料条目：品牌 / 型号 / 类别 / 规格参数 / 资料来源，可由内置资料库或联网检索得到。</summary>
    public sealed class DeviceProfile
    {
        public string Key = "";
        public string Brand = "";
        public string Model = "";
        public string Category = "";
        public string Summary = "";
        public string Description = "";
        public List<DeviceFact> Facts = new List<DeviceFact>();
        public List<DeviceSource> Sources = new List<DeviceSource>();
        public bool Verified;
        public bool AutoCollected;
        public bool Adaptation;
        public string UpdatedUtc = "";
        public string LastSearchUtc = "";
        public string DriverName = "";
        public string DriverUrl = "";
        public string DriverStatus = "";
        public string DriverSearchUrl = "";
        public string DriverCheckedUtc = "";

        public bool HasFacts()
        {
            return Facts != null && Facts.Count > 0;
        }

        public bool HasSources()
        {
            return Sources != null && Sources.Count > 0;
        }

        public string Signature()
        {
            return (Summary ?? "") + "|" + (Facts != null ? Facts.Count : 0) + "|" + (Sources != null ? Sources.Count : 0)
                + "|" + (Verified ? "1" : "0") + (AutoCollected ? "a" : "") + (Adaptation ? "d" : "")
                + "|" + (DriverName ?? "") + "|" + (DriverStatus ?? "") + "|" + (DriverUrl ?? "");
        }
    }

    /// <summary>
    /// 设备资料库与自动检索：
    /// 1) 内置常见设备的官方规格（如 JBL Flip 6），连接后立即展示；
    /// 2) 遇到资料库里没有的蓝牙音响/音频设备时，后台联网检索并自动提取电池容量、续航、防护等级、蓝牙版本等参数，
    ///    结果缓存到 data/device-profiles.json，之后离线也能查看；
    /// 3) 只做公开网页的只读检索，不执行任何远程脚本，资料仅作参考。
    /// </summary>
    public sealed class DeviceProfileStore
    {
        public static readonly DeviceProfileStore Shared = new DeviceProfileStore();

        private const string CacheFileName = "device-profiles.json";
        private const string MobileUa = "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Mobile Safari/537.36";
        private const string DesktopUa = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36";

        private readonly object _sync = new object();
        private readonly object _ioSync = new object();
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private Dictionary<string, DeviceProfile> _profiles = new Dictionary<string, DeviceProfile>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DeviceProfile> _seedTemplates = new Dictionary<string, DeviceProfile>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _seedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _searching = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _driverChecking = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _loaded;

        static DeviceProfileStore()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            try { ServicePointManager.Expect100Continue = false; } catch { }
        }

        public string CachePath { get { return Path.Combine(AppPaths.DataDir, CacheFileName); } }

        /// <summary>提前加载资料缓存与内置资料，避免首次查询时在 UI 线程做文件 I/O。</summary>
        public void WarmUp() { EnsureLoaded(); }

        // ───────────────────────── 名称与类别识别 ─────────────────────────

        public static string CompactKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = char.ToLowerInvariant(s[i]);
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || (c >= 0x4e00 && c <= 0x9fff)) sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>按设备名判断是否可能是蓝牙音响/音箱（用于 ClassOfDevice 没有给出 loudspeaker 的型号）。</summary>
        public static bool LooksLikeSpeakerName(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.Length == 0) return false;
            if (n.Contains("soundbar") || n.Contains("speaker") || n.Contains("subwoofer") || n.Contains("音响") || n.Contains("音箱") || n.Contains("低音炮") || n.Contains("回音壁")) return true;
            if (n.Contains("xiaodu") || n.Contains("小度") || n.Contains("dueros")) return true;
            if (n.Contains("partybox") || n.Contains("soundlink") || n.Contains("homepod") || n.Contains("sonos"))
            {
                if (!n.Contains("earbud") && !n.Contains("headphone") && !n.Contains("耳机")) return true;
            }
            bool jblLike = n.Contains("jbl") || n.StartsWith("flip") || n.StartsWith("charge") || n.StartsWith("xtreme") || n.StartsWith("boombox") || n.StartsWith("pulse") || n.StartsWith("go 3") || n.StartsWith("go 4") || n.StartsWith("go3") || n.StartsWith("go4");
            if (jblLike)
            {
                // JBL 的耳机/游戏耳机系列不按音响处理
                string[] notSpeaker = new string[] { "tune", "live", "tour", "quantum", "reflect", "vibe", "endurance", "wave", "earbud", "headphone", "耳机" };
                for (int i = 0; i < notSpeaker.Length; i++)
                    if (n.Contains(notSpeaker[i])) return false;
                return true;
            }
            return false;
        }

        public static string CategoryForKind(DeviceKind kind)
        {
            switch (kind)
            {
                case DeviceKind.Speaker: return "蓝牙音响";
                case DeviceKind.Headset: return "蓝牙耳机";
                case DeviceKind.Mouse: return "无线鼠标";
                case DeviceKind.Keyboard: return "无线键盘";
                case DeviceKind.Pen: return "手写笔";
                case DeviceKind.Gamepad: return "游戏手柄";
                default: return "蓝牙设备";
            }
        }

        public static string CategoryForName(string name, DeviceKind kind)
        {
            if (kind == DeviceKind.Speaker || LooksLikeSpeakerName(name)) return "蓝牙音响";
            if (kind != DeviceKind.Other) return CategoryForKind(kind);
            string n = (name ?? "").ToLowerInvariant();
            if (n.Contains("mouse") || n.Contains("鼠标")) return "无线鼠标";
            if (n.Contains("keyboard") || n.Contains("键盘")) return "无线键盘";
            if (n.Contains("headphone") || n.Contains("headset") || n.Contains("airpods") || n.Contains("freebuds") || n.Contains("freeclip") || n.Contains("buds") || n.Contains("beats") || n.Contains("mdr-") || n.Contains("wh-") || n.Contains("wf-") || n.Contains("wi-") || n.Contains("linkbuds") || n.Contains("quietcomfort") || n.Contains("arctis") || n.Contains("blackshark") || n.Contains("kraken") || n.Contains("virtuoso") || n.Contains("cloud") || n.Contains("耳机")) return "蓝牙耳机";
            return "蓝牙设备";
        }

        // ───────────────────────── 加载 / 保存 / 查询 ─────────────────────────

        private void EnsureLoaded()
        {
            lock (_sync)
            {
                if (_loaded) return;
                Dictionary<string, DeviceProfile> loaded = new Dictionary<string, DeviceProfile>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    string cachePath = CachePath;
                    if (File.Exists(cachePath))
                    {
                        string text = File.ReadAllText(cachePath, Encoding.UTF8);
                        if (!string.IsNullOrEmpty(text))
                        {
                            List<DeviceProfile> list = _json.Deserialize<List<DeviceProfile>>(text);
                            if (list != null)
                            {
                                for (int i = 0; i < list.Count; i++)
                                {
                                    DeviceProfile p = list[i];
                                    if (p == null || string.IsNullOrEmpty(p.Key)) continue;
                                    if (p.Facts == null) p.Facts = new List<DeviceFact>();
                                    if (p.Sources == null) p.Sources = new List<DeviceSource>();
                                    loaded[p.Key] = p;
                                }
                            }
                        }
                    }
                }
                catch { }

                List<DeviceProfile> seeds = CreateSeedProfiles();
                for (int i = 0; i < seeds.Count; i++)
                {
                    DeviceProfile seed = seeds[i];
                    _seedKeys.Add(seed.Key);
                    _seedTemplates[seed.Key] = CloneProfile(seed);
                    DeviceProfile saved;
                    if (loaded.TryGetValue(seed.Key, out saved))
                    {
                        // 内置官方规格优先，只合并用户端搜索到的额外来源 / 驱动字段
                        if (saved.Sources != null)
                        {
                            for (int j = 0; j < saved.Sources.Count; j++)
                                if (saved.Sources[j] != null) AddSourceUnique(seed.Sources, saved.Sources[j]);
                        }
                        if (!string.IsNullOrEmpty(saved.DriverCheckedUtc)) seed.DriverCheckedUtc = saved.DriverCheckedUtc;
                        seed.LastSearchUtc = saved.LastSearchUtc ?? "";
                    }
                    loaded[seed.Key] = seed;
                }
                // v18.20：旧版把 WI-SP500 归到 Sony 通用适配资料（键为 索尼wisp500 / sonywisp500），
                // 迁移到新的 WI-SP500 官方内置资料，避免旧缓存继续显示通用 Sound Connect 文案。
                loaded.Remove("索尼wisp500");
                loaded.Remove("sonywisp500");
                _profiles = loaded;
                _loaded = true;
            }
        }

        private static DeviceProfile CloneProfile(DeviceProfile src)
        {
            DeviceProfile p = new DeviceProfile();
            if (src == null) return p;
            p.Key = src.Key ?? ""; p.Brand = src.Brand ?? ""; p.Model = src.Model ?? "";
            p.Category = src.Category ?? ""; p.Summary = src.Summary ?? ""; p.Description = src.Description ?? "";
            p.Verified = src.Verified; p.AutoCollected = src.AutoCollected; p.Adaptation = src.Adaptation;
            p.UpdatedUtc = src.UpdatedUtc ?? ""; p.LastSearchUtc = src.LastSearchUtc ?? "";
            p.DriverName = src.DriverName ?? ""; p.DriverUrl = src.DriverUrl ?? "";
            p.DriverStatus = src.DriverStatus ?? ""; p.DriverSearchUrl = src.DriverSearchUrl ?? "";
            p.DriverCheckedUtc = src.DriverCheckedUtc ?? "";
            if (src.Facts != null)
                for (int i = 0; i < src.Facts.Count; i++)
                    if (src.Facts[i] != null) p.Facts.Add(new DeviceFact(src.Facts[i].Label, src.Facts[i].Value));
            if (src.Sources != null)
                for (int i = 0; i < src.Sources.Count; i++)
                    if (src.Sources[i] != null) p.Sources.Add(new DeviceSource(src.Sources[i].Title, src.Sources[i].Url));
            return p;
        }

        private void Save()
        {
            List<DeviceProfile> copy;
            lock (_sync)
            {
                copy = new List<DeviceProfile>(_profiles.Values);
            }
            lock (_ioSync)
            {
                try
                {
                    Directory.CreateDirectory(AppPaths.DataDir);
                    string json = _json.Serialize(copy);
                    File.WriteAllText(CachePath, json, new UTF8Encoding(false));
                }
                catch { }
            }
        }

        /// <summary>查询内置或已缓存的设备资料；音响/耳机会自动匹配内置适配资料（品牌、官方驱动/客户端、支持功能）。</summary>
        public DeviceProfile Lookup(string name, bool speakerHint)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(name)) return null;
            string norm = CompactKey(name);
            if (norm.Length == 0) return null;
            DeviceProfile hit = null;
            lock (_sync)
            {
                DeviceProfile exact;
                if (_profiles.TryGetValue(norm, out exact)) hit = exact;
                if (hit == null)
                {
                    int best = 0;
                    foreach (KeyValuePair<string, DeviceProfile> kv in _profiles)
                    {
                        string k = kv.Key;
                        if (k.Length < 4) continue;
                        if (norm.Contains(k) || (norm.Length >= 4 && k.Contains(norm)))
                        {
                            if (k.Length > best) { best = k.Length; hit = kv.Value; }
                        }
                    }
                }
            }
            if (hit != null) return hit;
            if (speakerHint) return AudioAdaptationCatalog.BuildProfile(name, DeviceKind.Speaker);
            return null;
        }

        /// <summary>获取资料；音响/耳机无缓存时返回内置适配资料（官方客户端/驱动信息）；其它设备返回基础占位资料。</summary>
        public DeviceProfile GetOrCreateBasic(string name, DeviceKind kind)
        {
            if (kind == DeviceKind.Speaker)
            {
                DeviceProfile sp = Lookup(name, true);
                if (sp != null) return sp;
                return AudioAdaptationCatalog.BuildProfile(name, DeviceKind.Speaker);
            }
            if (kind == DeviceKind.Headset)
            {
                DeviceProfile hp = Lookup(name, false);
                if (hp != null) return hp;
                return AudioAdaptationCatalog.BuildProfile(name, DeviceKind.Headset);
            }
            DeviceProfile p = Lookup(name, false);
            if (p != null) return p;
            return CreateBasicInternal(name, kind);
        }

        // ───────────────────────── 导出 / 导入 / 清理 / 联网查驱动 ─────────────────────────

        /// <summary>导出全部设备资料（内置种子 + 本地检索/适配结果），供驱动信息包导出到其它电脑。</summary>
        public List<DeviceProfile> ExportAll()
        {
            EnsureLoaded();
            lock (_sync) return new List<DeviceProfile>(_profiles.Values);
        }

        /// <summary>合并导入外部驱动信息包中的设备资料；返回实际合并（新增或补充）的条数。</summary>
        public int ImportProfiles(List<DeviceProfile> incoming)
        {
            EnsureLoaded();
            if (incoming == null || incoming.Count == 0) return 0;
            int merged = 0;
            lock (_sync)
            {
                for (int i = 0; i < incoming.Count; i++)
                {
                    DeviceProfile inc = incoming[i];
                    if (inc == null) continue;
                    string key = !string.IsNullOrEmpty(inc.Key) ? inc.Key : CompactKey(inc.Model);
                    if (string.IsNullOrEmpty(key)) continue;
                    if (inc.Facts == null) inc.Facts = new List<DeviceFact>();
                    if (inc.Sources == null) inc.Sources = new List<DeviceSource>();
                    DeviceProfile cur;
                    if (!_profiles.TryGetValue(key, out cur))
                    {
                        foreach (KeyValuePair<string, DeviceProfile> kv in _profiles)
                            if (string.Equals(kv.Value.Model, inc.Model, StringComparison.OrdinalIgnoreCase) && kv.Value.Model.Length > 0) { cur = kv.Value; break; }
                    }
                    if (cur != null)
                    {
                        if (!_seedKeys.Contains(cur.Key) || !cur.Verified)
                        {
                            MergeFacts(cur.Facts, inc.Facts);
                            if (string.IsNullOrEmpty(cur.Brand)) cur.Brand = inc.Brand ?? "";
                            if (string.IsNullOrEmpty(cur.Summary) || inc.Summary.Length > cur.Summary.Length) cur.Summary = inc.Summary ?? cur.Summary;
                            if (string.IsNullOrEmpty(cur.Description)) cur.Description = inc.Description ?? "";
                            if (string.IsNullOrEmpty(cur.DriverName) && !string.IsNullOrEmpty(inc.DriverName)) cur.DriverName = inc.DriverName;
                            if (string.IsNullOrEmpty(cur.DriverUrl) && !string.IsNullOrEmpty(inc.DriverUrl)) cur.DriverUrl = inc.DriverUrl;
                            if (string.IsNullOrEmpty(cur.DriverStatus) && !string.IsNullOrEmpty(inc.DriverStatus)) cur.DriverStatus = inc.DriverStatus;
                            if (string.IsNullOrEmpty(cur.DriverSearchUrl) && !string.IsNullOrEmpty(inc.DriverSearchUrl)) cur.DriverSearchUrl = inc.DriverSearchUrl;
                            if (inc.Adaptation) cur.Adaptation = true;
                            cur.AutoCollected = true;
                            cur.UpdatedUtc = DateTime.UtcNow.ToString("o");
                        }
                        for (int s = 0; s < inc.Sources.Count; s++) AddSourceUnique(cur.Sources, inc.Sources[s]);
                        merged++;
                    }
                    else
                    {
                        inc.Key = key;
                        inc.AutoCollected = true;
                        _profiles[key] = inc;
                        merged++;
                    }
                }
            }
            if (merged > 0) Save();
            return merged;
        }

        /// <summary>移除某台设备单独保存的资料：缓存条目删除；内置种子恢复默认，重新连接后重新联网获取。</summary>
        public bool RemoveDeviceProfile(string deviceName)
        {
            EnsureLoaded();
            string key = CompactKey(deviceName);
            if (key.Length == 0) return false;
            bool changed = false;
            lock (_sync)
            {
                List<string> toReset = new List<string>();
                foreach (KeyValuePair<string, DeviceProfile> kv in _profiles)
                {
                    if (kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase)
                        || (kv.Value.Model != null && string.Equals(kv.Value.Model.Trim(), (deviceName ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                        || (kv.Key.Length >= 5 && (key.Contains(kv.Key) || kv.Key.Contains(key))))
                    {
                        toReset.Add(kv.Key);
                    }
                }
                for (int i = 0; i < toReset.Count; i++)
                {
                    string k = toReset[i];
                    DeviceProfile template;
                    if (_seedKeys.Contains(k) && _seedTemplates.TryGetValue(k, out template))
                    {
                        _profiles[k] = CloneProfile(template);
                        changed = true;
                    }
                    else if (!_seedKeys.Contains(k))
                    {
                        _profiles.Remove(k);
                        changed = true;
                    }
                }
            }
            if (changed) Save();
            return changed;
        }

        /// <summary>清理没有任何当前设备使用的缓存资料（内置种子保留），返回被清理的型号列表。</summary>
        public List<string> PruneUnused(List<string> activeNames)
        {
            EnsureLoaded();
            List<string> removed = new List<string>();
            List<string> activeCompact = new List<string>();
            if (activeNames != null)
                for (int i = 0; i < activeNames.Count; i++)
                {
                    string c = CompactKey(activeNames[i]);
                    if (c.Length >= 3) activeCompact.Add(c);
                }
            lock (_sync)
            {
                List<string> keys = new List<string>(_profiles.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    string k = keys[i];
                    if (_seedKeys.Contains(k)) continue;
                    DeviceProfile p = _profiles[k];
                    string pk = CompactKey(!string.IsNullOrEmpty(p.Model) ? p.Model : k);
                    bool used = false;
                    for (int a = 0; a < activeCompact.Count; a++)
                    {
                        if (activeCompact[a] == pk || activeCompact[a].Contains(pk) || (pk.Length >= 4 && pk.Contains(activeCompact[a]))) { used = true; break; }
                    }
                    if (!used)
                    {
                        removed.Add(string.IsNullOrEmpty(p.Model) ? k : p.Model);
                        _profiles.Remove(k);
                    }
                }
            }
            if (removed.Count > 0) Save();
            return removed;
        }

        /// <summary>
        /// 联网查找官方驱动 / 客户端：请求 360 搜索并记录驱动搜索来源；内置适配条目已有官方驱动页时保留原官方链接。
        /// 回调在线程池线程执行。
        /// </summary>
        public void EnsureDriverLookupAsync(string name, DeviceKind kind, bool force, Action<DeviceProfile> done, Action<string> log)
        {
            if (string.IsNullOrEmpty(name)) { if (done != null) done(null); return; }
            EnsureLoaded();
            string key = CompactKey(name);
            if (key.Length == 0) { if (done != null) done(null); return; }
            DeviceProfile profile = GetOrCreateBasic(name, kind);
            if (!force && profile != null && IsRecent(profile.DriverCheckedUtc))
            {
                if (done != null) { try { done(profile); } catch { } }
                return;
            }
            lock (_sync)
            {
                if (_driverChecking.Contains(key))
                {
                    if (done != null) { try { done(profile); } catch { } }
                    return;
                }
                _driverChecking.Add(key);
            }
            DeviceKind kindCopy = kind;
            ThreadPool.QueueUserWorkItem(delegate
            {
                DeviceProfile result = profile;
                try
                {
                    string query = name.Trim() + " 官方驱动 客户端 下载";
                    string soUrl = "https://www.so.com/s?q=" + Uri.EscapeDataString(query);
                    string bingUrl = "https://www.bing.com/search?q=" + Uri.EscapeDataString(query) + "&setlang=zh-Hans";
                    string usedUrl = "";
                    string usedEngine = "";
                    try
                    {
                        string html = Fetch(soUrl, DesktopUa, 8000);
                        string visible = VisibleText(html);
                        if (!string.IsNullOrEmpty(visible) && visible.Length >= 300)
                        {
                            usedUrl = soUrl;
                            usedEngine = "360搜索";
                        }
                    }
                    catch (Exception ex)
                    {
                        if (log != null) { try { log("driver lookup: 360 failed for " + name.Trim() + " (" + ex.Message + ")"); } catch { } }
                    }
                    // v18.20：360 不可用/被拦截时改用必应搜索
                    if (usedUrl.Length == 0)
                    {
                        try
                        {
                            string html = Fetch(bingUrl, DesktopUa, 8000);
                            string visible = VisibleText(html);
                            if (!string.IsNullOrEmpty(visible) && visible.Length >= 300)
                            {
                                usedUrl = bingUrl;
                                usedEngine = "必应搜索";
                            }
                        }
                        catch (Exception ex)
                        {
                            if (log != null) { try { log("driver lookup: bing failed for " + name.Trim() + " (" + ex.Message + ")"); } catch { } }
                        }
                    }
                    if (usedUrl.Length > 0)
                    {
                        lock (_sync)
                        {
                            DeviceProfile p = GetOrCreateBasic(name, kindCopy);
                            if (p != null)
                            {
                                AddSourceUnique(p.Sources, new DeviceSource(usedEngine + "：" + name.Trim() + " 驱动", usedUrl));
                                // 360 与必应两个搜索入口都保留在资料来源中，方便手动复核
                                if (usedEngine != "360搜索") AddSourceUnique(p.Sources, new DeviceSource("360搜索：" + name.Trim() + " 驱动", soUrl));
                                else AddSourceUnique(p.Sources, new DeviceSource("必应搜索：" + name.Trim() + " 驱动", bingUrl));
                                if (string.IsNullOrEmpty(p.DriverSearchUrl)) p.DriverSearchUrl = usedUrl;
                                if (string.IsNullOrEmpty(p.DriverUrl) || p.DriverStatus == "待联网匹配")
                                {
                                    p.DriverUrl = usedUrl;
                                    if (string.IsNullOrEmpty(p.DriverName) || p.DriverName.IndexOf("联网查找", StringComparison.Ordinal) >= 0)
                                        p.DriverName = "官方驱动 / 客户端（联网搜索）";
                                    p.DriverStatus = "已联网查找";
                                }
                                p.DriverCheckedUtc = DateTime.UtcNow.ToString("o");
                                p.UpdatedUtc = p.DriverCheckedUtc;
                                string pk = !string.IsNullOrEmpty(p.Key) ? p.Key : key;
                                _profiles[pk] = p;
                                result = p;
                            }
                        }
                        Save();
                    }
                    if (log != null) { try { log("driver lookup: " + name.Trim() + " -> " + (result != null ? result.DriverName + " / " + result.DriverStatus : "none")); } catch { } }
                }
                catch (Exception ex)
                {
                    if (log != null) { try { log("driver lookup failed for " + name.Trim() + ": " + ex.Message); } catch { } }
                }
                finally
                {
                    lock (_sync) { _driverChecking.Remove(key); }
                }
                if (done != null) { try { done(result); } catch { } }
            });
        }

        private static DeviceProfile CreateBasicInternal(string name, DeviceKind kind)
        {
            return CreateBasicInternal(name, CategoryForName(name, kind));
        }

        private static DeviceProfile CreateBasicInternal(string name, string category)
        {
            DeviceProfile apple;
            if (AppleCatalog.TryBuildPeripheralProfile(name, category, out apple)) return apple;
            DeviceProfile p = new DeviceProfile();
            p.Key = CompactKey(name);
            p.Model = (name ?? "").Trim();
            p.Category = string.IsNullOrEmpty(category) ? "蓝牙设备" : category;
            p.Summary = p.Category;
            p.AutoCollected = true;
            return p;
        }

        // ───────────────────────── 后台自动检索 ─────────────────────────

        /// <summary>
        /// 在后台为设备补充资料：若已有带参数的资料（或 24 小时内已检索过）则直接回调；否则联网搜索并缓存。
        /// 回调在线程池线程执行，调用方需自行切回 UI 线程。
        /// </summary>
        public void EnsureProfileAsync(string name, DeviceKind kind, Action<DeviceProfile> done, Action<string> log)
        {
            if (string.IsNullOrEmpty(name)) { if (done != null) done(null); return; }
            EnsureLoaded();
            string key = CompactKey(name);
            if (key.Length == 0) { if (done != null) done(null); return; }

            DeviceProfile existing = null;
            lock (_sync)
            {
                DeviceProfile p;
                if (_profiles.TryGetValue(key, out p))
                {
                    if ((p.HasFacts() && !p.Adaptation) || IsRecent(p.LastSearchUtc)) existing = p;
                }
                if (existing == null)
                {
                    if (_searching.Contains(key))
                    {
                        if (done != null) { try { done(GetOrCreateBasic(name, kind)); } catch { } }
                        return;
                    }
                    _searching.Add(key);
                }
            }
            if (existing != null)
            {
                if (done != null) { try { done(existing); } catch { } }
                return;
            }

            string category = CategoryForName(name, kind);
            ThreadPool.QueueUserWorkItem(delegate
            {
                DeviceProfile result = null;
                try { result = SearchCore(name, category, log); }
                catch (Exception ex)
                {
                    if (log != null) { try { log("device profile search exception: " + ex.Message); } catch { } }
                }
                finally
                {
                    lock (_sync) { _searching.Remove(key); }
                }
                if (done != null) { try { done(result); } catch { } }
            });
        }

        /// <summary>手动“重新联网搜索”：强制联网检索并合并到资料库；回调在线程池线程执行。</summary>
        public void SearchProfileAsync(string name, DeviceKind kind, Action<DeviceProfile> done, Action<string> log)
        {
            if (string.IsNullOrEmpty(name)) { if (done != null) done(null); return; }
            EnsureLoaded();
            string key = CompactKey(name);
            lock (_sync)
            {
                if (_searching.Contains(key)) return;
                _searching.Add(key);
            }
            string category = CategoryForName(name, kind);
            ThreadPool.QueueUserWorkItem(delegate
            {
                DeviceProfile result = null;
                try { result = SearchCore(name, category, log); }
                catch (Exception ex)
                {
                    if (log != null) { try { log("device profile search exception: " + ex.Message); } catch { } }
                }
                finally
                {
                    lock (_sync) { _searching.Remove(key); }
                }
                if (done != null) { try { done(result); } catch { } }
            });
        }

        public bool IsSearching(string name)
        {
            string key = CompactKey(name);
            lock (_sync) return _searching.Contains(key);
        }

        private static bool IsRecent(string isoUtc)
        {
            if (string.IsNullOrEmpty(isoUtc)) return false;
            DateTime t;
            if (!DateTime.TryParse(isoUtc, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out t)) return false;
            return (DateTime.UtcNow - t.ToUniversalTime()).TotalHours < 24.0;
        }

        // ───────────────────────── 联网搜索与参数提取 ─────────────────────────

        private static string BuildQuery(string name, string category)
        {
            string q = (name ?? "").Trim();
            if (!string.IsNullOrEmpty(category) && q.IndexOf(category, StringComparison.OrdinalIgnoreCase) < 0) q += " " + category;
            q += " 参数 电池 续航 规格";
            return q;
        }

        private DeviceProfile SearchCore(string name, string category, Action<string> log)
        {
            EnsureLoaded();
            string key = CompactKey(name);
            List<DeviceFact> onlineFacts = new List<DeviceFact>();
            List<DeviceSource> onlineSources = new List<DeviceSource>();
            string query = BuildQuery(name, category);
            bool networkOk = false;

            // 1) 360 搜索（桌面页）：摘要里常直接带型号的电池/续航/防护等规格，作为首选来源
            try
            {
                string soUrl = "https://www.so.com/s?q=" + Uri.EscapeDataString(query);
                string html = Fetch(soUrl, DesktopUa, 8000);
                string visible = VisibleText(html);
                if (!string.IsNullOrEmpty(visible))
                {
                    networkOk = true;
                    if (visible.Length > 30000) visible = visible.Substring(0, 30000);
                    if (visible.Length >= 300)
                    {
                        onlineFacts = ExtractFacts(visible, name);
                        onlineSources.Add(new DeviceSource("360搜索：" + query, soUrl));
                    }
                }
            }
            catch (Exception ex)
            {
                if (log != null) { try { log("device profile search: 360 failed for " + name + " (" + ex.Message + ")"); } catch { } }
            }

            // 2) 必应搜索（桌面页）：v18.20 新增的独立搜索源；360 命中不足时抓取摘要补充参数，
            //    同时无论是否抓取都保留一条「必应搜索」来源，便于在设备资料页直接打开复核。
            string bingUrl = "https://www.bing.com/search?q=" + Uri.EscapeDataString(query) + "&setlang=zh-Hans";
            bool bingFetched = false;
            if (onlineFacts.Count < 2)
            {
                try
                {
                    string html = Fetch(bingUrl, DesktopUa, 8000);
                    string visible = VisibleText(html);
                    if (!string.IsNullOrEmpty(visible))
                    {
                        networkOk = true;
                        if (visible.Length > 26000) visible = visible.Substring(0, 26000);
                        bingFetched = visible.Length >= 300;
                        MergeFacts(onlineFacts, ExtractFacts(visible, name));
                        if (visible.Length >= 300)
                            onlineSources.Add(new DeviceSource("必应搜索：" + query, bingUrl));
                    }
                }
                catch (Exception ex)
                {
                    if (log != null) { try { log("device profile search: bing failed for " + name + " (" + ex.Message + ")"); } catch { } }
                }
            }
            // 3) 百度：在 360 与必应命中仍不足时补充（移动页优先，遇频控返回空白页时换桌面页重试一次）
            if (onlineFacts.Count < 2)
            {
                string baiduUrl = "https://m.baidu.com/s?wd=" + Uri.EscapeDataString(query);
                try
                {
                    string html = Fetch(baiduUrl, MobileUa, 8000);
                    string visible = VisibleText(html);
                    if (visible.Length < 300)
                    {
                        string desktopUrl = "https://www.baidu.com/s?wd=" + Uri.EscapeDataString(query) + "&rn=20";
                        string html2 = Fetch(desktopUrl, DesktopUa, 8000);
                        string visible2 = VisibleText(html2);
                        if (visible2.Length > visible.Length)
                        {
                            visible = visible2;
                            baiduUrl = desktopUrl;
                        }
                    }
                    if (!string.IsNullOrEmpty(visible))
                    {
                        networkOk = true;
                        if (visible.Length > 26000) visible = visible.Substring(0, 26000);
                        MergeFacts(onlineFacts, ExtractFacts(visible, name));
                        if (visible.Length >= 300)
                        {
                            bool already = false;
                            for (int i = 0; i < onlineSources.Count; i++)
                                if (onlineSources[i].Url == baiduUrl) already = true;
                            if (!already) onlineSources.Add(new DeviceSource("百度搜索：" + query, baiduUrl));
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (log != null) { try { log("device profile search: baidu failed for " + name + " (" + ex.Message + ")"); } catch { } }
                }
            }

            // 在已有任一搜索来源时补一条必应搜索入口；离线时保持来源为空，避免把失败请求当成已检索结果
            if (!bingFetched && onlineSources.Count > 0)
            {
                bool hasBing2 = false;
                for (int i = 0; i < onlineSources.Count; i++)
                    if (onlineSources[i].Url == bingUrl) hasBing2 = true;
                if (!hasBing2) onlineSources.Add(new DeviceSource("必应搜索：" + query, bingUrl));
            }

            // 4) Bing RSS 兜底：只在没有任何可收录来源时补充参考链接
            if (onlineSources.Count == 0)
            {
                try
                {
                    string rssUrl = "https://www.bing.com/search?q=" + Uri.EscapeDataString(query) + "&format=rss&count=20";
                    string xml = Fetch(rssUrl, DesktopUa, 6000);
                    if (!string.IsNullOrEmpty(xml))
                    {
                        networkOk = true;
                        XmlDocument doc = new XmlDocument();
                        try { doc.XmlResolver = null; } catch { }
                        doc.LoadXml(xml);
                        XmlNodeList items = doc.SelectNodes("//item");
                        int addedSources = 0;
                        string deviceCompact = CompactKey(name);
                        if (items != null)
                        {
                            for (int i = 0; i < items.Count && addedSources < 3; i++)
                            {
                                string title = SafeXml(items[i], "title");
                                string link = SafeXml(items[i], "link");
                                // 只收录标题明确指向该型号的网页作为参考来源；不从 RSS 摘要里提取参数，避免抓到其它型号的数字
                                bool strongTitle = title.Length > 0 && (CompactKey(title).Contains(deviceCompact) || IsRelevantWindow(title, name));
                                if (!strongTitle) continue;
                                if (link.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                                {
                                    onlineSources.Add(new DeviceSource(string.IsNullOrEmpty(title) ? "搜索结果" : title, link));
                                    addedSources++;
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            DeviceProfile profile;
            lock (_sync)
            {
                DeviceProfile existing;
                _profiles.TryGetValue(key, out existing);
                if (existing == null)
                {
                    // 名称带前缀/后缀时，尝试匹配已有的内置型号（例如 "JBL Flip 6 (xxx)"）
                    int best = 0;
                    foreach (KeyValuePair<string, DeviceProfile> kv in _profiles)
                    {
                        string k = kv.Key;
                        if (k.Length < 4) continue;
                        if ((key.Contains(k) || k.Contains(key)) && k.Length > best) { best = k.Length; existing = kv.Value; }
                    }
                }
                if (existing == null)
                {
                    // 没有缓存时，以内置适配资料（官方客户端/驱动）为底，再合并联网检索到的规格参数
                    existing = GetOrCreateBasic(name, category == "蓝牙音响" ? DeviceKind.Speaker : (category == "蓝牙耳机" ? DeviceKind.Headset : DeviceKind.Other));
                    if (existing != null && (existing.Adaptation || string.IsNullOrEmpty(existing.Model) || existing.Key == key)) existing = CloneProfile(existing);
                    if (existing != null && existing.Key == "jblgeneric") existing = null;
                }

                if (existing != null)
                {
                    profile = existing;
                    for (int i = 0; i < onlineSources.Count; i++) AddSourceUnique(profile.Sources, onlineSources[i]);
                    if (!profile.Verified && onlineFacts.Count > 0)
                    {
                        MergeFacts(profile.Facts, onlineFacts);
                        PrioritizeAudioFacts(profile);
                        if (string.IsNullOrEmpty(profile.Model)) profile.Model = name;
                        profile.Summary = BuildSummary(profile.Category, profile.Facts);
                        if (!profile.Adaptation)
                            profile.Description = "由联网搜索自动提取的型号资料，仅供参考；不同地区或固件版本可能略有差异。";
                        profile.AutoCollected = true;
                    }
                }
                else
                {
                    profile = CreateBasicInternal(name, category);
                    if (string.IsNullOrEmpty(profile.Model)) profile.Model = name;
                    if (string.IsNullOrEmpty(profile.Category)) profile.Category = category;
                    if (!string.IsNullOrEmpty(category) && profile.Category != category) profile.Category = category;
                    if (onlineFacts.Count > 0)
                    {
                        profile.Facts = onlineFacts;
                        profile.Summary = BuildSummary(profile.Category, profile.Facts);
                        profile.Description = "由联网搜索自动提取的型号资料，仅供参考；不同地区或固件版本可能略有差异。";
                        profile.AutoCollected = true;
                    }
                    for (int i = 0; i < onlineSources.Count; i++) AddSourceUnique(profile.Sources, onlineSources[i]);
                }
                string nowIso = DateTime.UtcNow.ToString("o");
                profile.LastSearchUtc = nowIso;
                profile.UpdatedUtc = nowIso;
                if (string.IsNullOrEmpty(profile.Key)) profile.Key = key;
                _profiles[profile.Key] = profile;
                if (!profile.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) _profiles[key] = profile;
            }
            Save();

            if (log != null)
            {
                try
                {
                    log("device profile search: " + name + " -> " + (profile.HasFacts() ? profile.Summary : "no structured facts") + (networkOk ? "" : " (network unavailable)"));
                }
                catch { }
            }
            return profile;
        }

        private static string SafeXml(XmlNode item, string name)
        {
            XmlNode n = item != null ? item.SelectSingleNode(name) : null;
            return n != null ? (n.InnerText ?? "").Trim() : "";
        }

        private static bool IsRelevant(string text, string deviceName)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(deviceName)) return false;
            string lower = text.ToLowerInvariant();
            string compact = CompactKey(deviceName);
            // 型号里的字母词（如 jbl / flip / charge）和数字（如 6 / 5）
            MatchCollection ms = Regex.Matches(deviceName, "[A-Za-z]{2,}|\\d{1,4}");
            int matched = 0;
            for (int i = 0; i < ms.Count; i++)
            {
                string tok = ms[i].Value.ToLowerInvariant();
                if (tok.Length >= 2 && lower.Contains(tok)) matched++;
            }
            if (ms.Count > 0 && matched >= Math.Min(2, ms.Count)) return true;
            if (compact.Length >= 4 && CompactKey(text).Contains(compact)) return true;
            return false;
        }

        private static void AddSourceUnique(List<DeviceSource> list, DeviceSource s)
        {
            if (list == null || s == null || string.IsNullOrEmpty(s.Url)) return;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Url, s.Url, StringComparison.OrdinalIgnoreCase)) return;
            list.Add(s);
        }

        private static void MergeFacts(List<DeviceFact> target, List<DeviceFact> more)
        {
            if (target == null || more == null) return;
            for (int i = 0; i < more.Count; i++)
            {
                bool exists = false;
                for (int j = 0; j < target.Count; j++)
                    if (string.Equals(target[j].Label, more[i].Label, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                if (!exists) target.Add(more[i]);
            }
        }

        private static void PrioritizeAudioFacts(DeviceProfile p)
        {
            if (p == null || p.Facts == null || p.Facts.Count < 2) return;
            List<string> labelOrder = new List<string>(new string[] {
                "电池容量", "电池能量", "续航时间", "充电时间", "蓝牙版本", "防护等级", "输出功率", "发声单元", "尺寸 / 重量"
            });
            List<DeviceFact> sorted = new List<DeviceFact>();
            for (int o = 0; o < labelOrder.Count; o++)
                for (int i = 0; i < p.Facts.Count; i++)
                    if (string.Equals(p.Facts[i].Label, labelOrder[o], StringComparison.OrdinalIgnoreCase) && !sorted.Contains(p.Facts[i]))
                        sorted.Add(p.Facts[i]);
            for (int i = 0; i < p.Facts.Count; i++)
                if (!sorted.Contains(p.Facts[i])) sorted.Add(p.Facts[i]);
            p.Facts = sorted;
        }

        private static string BuildSummary(string category, List<DeviceFact> facts)
        {
            if (string.IsNullOrEmpty(category)) category = "蓝牙设备";
            List<string> parts = new List<string>();
            parts.Add(category);
            string[] prefer = new string[] { "续航时间", "电池容量", "防护等级", "蓝牙版本", "输出功率" };
            for (int i = 0; i < prefer.Length && parts.Count < 4; i++)
            {
                for (int j = 0; j < facts.Count; j++)
                {
                    if (string.Equals(facts[j].Label, prefer[i], StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(facts[j].Value))
                    {
                        parts.Add(facts[j].Value);
                        break;
                    }
                }
            }
            return string.Join(" · ", parts.ToArray());
        }

        private static string Fetch(string url, string ua, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = ua;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.Accept = "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8";
            try { req.Headers["Accept-Language"] = "zh-CN,zh;q=0.9,en;q=0.6"; } catch { }
            using (WebResponse resp = req.GetResponse())
            using (Stream stream = resp.GetResponseStream())
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                return reader.ReadToEnd();
        }

        private static string VisibleText(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            string s = Regex.Replace(html, "(?is)<script[^>]*>.*?</script>", " ");
            s = Regex.Replace(s, "(?is)<style[^>]*>.*?</style>", " ");
            s = Regex.Replace(s, "(?is)<noscript[^>]*>.*?</noscript>", " ");
            s = Regex.Replace(s, "(?s)<[^>]+>", " ");
            try { s = WebUtility.HtmlDecode(s); } catch { }
            s = Regex.Replace(s, "\\s+", " ");
            return s;
        }

        private static bool HasLabel(List<DeviceFact> list, string label)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Label, label, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static void AddFact(List<DeviceFact> list, string label, string value)
        {
            if (string.IsNullOrEmpty(value) || HasLabel(list, label)) return;
            list.Add(new DeviceFact(label, value.Trim()));
        }

        private static string MatchValue(string text, string pattern)
        {
            try
            {
                Match m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
                if (m.Success && m.Groups.Count > 1) return m.Groups[1].Value.Trim();
            }
            catch { }
            return "";
        }

        private const string BrandWords = "|jbl|sony|bose|apple|huawei|xiaomi|redmi|honor|samsung|logitech|razer|corsair|steelseries|keychron|edifier|marshall|sonos|beats|sennheiser|audio-technica|technics|anker|soundcore|baseus|ugreen|dareu|rapoo|vgn|compx|eweadn|attackshark|";

        private static bool IsBrandToken(string token)
        {
            return token.Length > 0 && BrandWords.IndexOf("|" + token + "|", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>判断某段文字是否确实在描述这台设备（至少命中型号词 + 品牌/数字词，避免抓到其它型号的续航/电池数字）。</summary>
        private static bool IsRelevantWindow(string window, string deviceName)
        {
            if (string.IsNullOrEmpty(window)) return false;
            string low = window.ToLowerInvariant();
            string comp = CompactKey(window);
            string compactName = CompactKey(deviceName);
            if (compactName.Length >= 5 && comp.Contains(compactName)) return true;

            MatchCollection ms = Regex.Matches(deviceName ?? "", "[A-Za-z]{2,}|\\d{1,4}");
            bool hasBrand = false, brandHit = false;
            bool hasModel = false, modelHit = false;
            bool hasDigit = false, digitHit = false;
            string modelCompact = "";
            for (int i = 0; i < ms.Count; i++)
            {
                string tok = ms[i].Value.ToLowerInvariant();
                bool digits = true;
                for (int k = 0; k < tok.Length; k++) if (tok[k] < '0' || tok[k] > '9') { digits = false; break; }
                if (digits)
                {
                    hasDigit = true;
                    modelCompact += tok;
                    if (Regex.IsMatch(low, "(?<![0-9])" + tok + "(?![0-9])")) digitHit = true;
                }
                else if (IsBrandToken(tok))
                {
                    hasBrand = true;
                    if (low.Contains(tok)) brandHit = true;
                }
                else
                {
                    hasModel = true;
                    modelCompact += tok;
                    if (low.Contains(tok)) modelHit = true;
                }
            }
            // 型号词与数字连写（如 "CHARGE5"）同样视为命中型号
            if (modelCompact.Length >= 4 && comp.Contains(modelCompact)) return true;
            if (hasModel)
                return modelHit && (brandHit || digitHit || !hasBrand);
            if (hasDigit && hasBrand)
                return brandHit && digitHit;
            if (hasBrand) return brandHit;
            if (ms.Count == 0)
            {
                // 纯中文设备名：要求窗口里出现名称本身
                return low.Contains((deviceName ?? "").Trim().ToLowerInvariant());
            }
            return brandHit || modelHit || digitHit;
        }

        private static string WindowAround(string text, int index, int radius)
        {
            int start = Math.Max(0, index - radius);
            int end = Math.Min(text.Length, index + radius);
            return text.Substring(start, end - start);
        }

        private static string MatchRelevant(string text, string pattern, string deviceName)
        {
            return MatchRelevant(text, pattern, deviceName, null);
        }

        private static string MatchRelevant(string text, string pattern, string deviceName, string excludeWindowPattern)
        {
            try
            {
                MatchCollection ms = Regex.Matches(text, pattern, RegexOptions.IgnoreCase);
                for (int i = 0; i < ms.Count && i < 30; i++)
                {
                    Match m = ms[i];
                    if (m.Groups.Count <= 1) continue;
                    string win = WindowAround(text, m.Index, 100);
                    // 排除属于同名衍生型号（如 "Charge 5 Wi-Fi"）的参数窗口
                    if (!string.IsNullOrEmpty(excludeWindowPattern) && Regex.IsMatch(win, excludeWindowPattern, RegexOptions.IgnoreCase)) continue;
                    if (IsRelevantWindow(win, deviceName))
                        return m.Groups[1].Value.Trim();
                }
            }
            catch { }
            return "";
        }

        private static List<DeviceFact> ExtractFacts(string text, string deviceName)
        {
            List<DeviceFact> list = new List<DeviceFact>();
            if (string.IsNullOrEmpty(text)) return list;
            if (string.IsNullOrEmpty(deviceName)) deviceName = "";

            // 电池容量（mAh）：过滤明显不合理的数值，且必须出现在与设备型号相关的上下文里
            string mah = MatchRelevant(text, "(?<![0-9])(\\d{3,5})\\s*mAh", deviceName);
            int mahVal;
            if (int.TryParse(mah, out mahVal) && mahVal >= 300 && mahVal <= 30000)
                AddFact(list, "电池容量", mahVal + " mAh");

            // 电池能量（Wh）：设备本身不是 Wi-Fi 版时，跳过上下文里提到 Wi-Fi / WiFi 衍生型号的窗口
            string whBlock = Regex.IsMatch(deviceName, "wi-?fi", RegexOptions.IgnoreCase) ? null : "wi-?fi";
            string wh = MatchRelevant(text, "(?<![0-9])(\\d{1,3}(?:\\.\\d+)?)\\s*Wh", deviceName, whBlock);
            double whVal;
            if (!string.IsNullOrEmpty(wh) && double.TryParse(wh, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out whVal) && whVal > 0.5 && whVal <= 200)
                AddFact(list, "电池能量", wh + " Wh");

            // 续航时间：需要“续航/播放/音乐”语义配合，且上下文与本设备相关
            string play = MatchRelevant(text, "(\\d{1,3}(?:\\.\\d+)?)\\s*小时[^。，,.;]{0,14}(?:续航|播放|音乐)", deviceName);
            if (string.IsNullOrEmpty(play))
                play = MatchRelevant(text, "(?:续航|播放|音乐)[^0-9]{0,12}(\\d{1,3}(?:\\.\\d+)?)\\s*(?:小时|h)", deviceName);
            double playVal;
            if (!string.IsNullOrEmpty(play) && double.TryParse(play, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out playVal) && playVal >= 1 && playVal <= 120)
                AddFact(list, "续航时间", "最长 " + play + " 小时");

            // 充电时间
            string chg = MatchRelevant(text, "充电[^0-9]{0,12}(\\d{1,2}(?:\\.\\d+)?)\\s*(?:小时|h)", deviceName);
            double chgVal;
            if (!string.IsNullOrEmpty(chg) && double.TryParse(chg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out chgVal) && chgVal >= 0.5 && chgVal <= 12)
                AddFact(list, "充电时间", "约 " + chg + " 小时");

            // 防护等级
            string ip = MatchRelevant(text, "(?<![A-Za-z0-9])(IP[X0-9]{2})(?![0-9])", deviceName);
            if (!string.IsNullOrEmpty(ip)) AddFact(list, "防护等级", ip.ToUpperInvariant());

            // 蓝牙版本：只接受 4.0–6.0 的现代版本，过滤旧商品页里的过时写法
            string bt = MatchRelevant(text, "蓝牙\\s*(?:版本)?\\s*[vV]?([0-9]\\.[0-9])", deviceName);
            double btVal;
            if (!string.IsNullOrEmpty(bt) && double.TryParse(bt, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out btVal) && btVal >= 4.0 && btVal < 6.0)
                AddFact(list, "蓝牙版本", "蓝牙 " + bt);

            // 输出功率：只在“功率/输出/RMS/低音/高音”上下文附近取 W 数值
            try
            {
                MatchCollection wm = Regex.Matches(text, "(\\d{1,3}(?:\\.\\d+)?)\\s*W(?![A-Za-z])");
                for (int i = 0; i < wm.Count && i < 20; i++)
                {
                    int idx = wm[i].Index;
                    int start = Math.Max(0, idx - 32);
                    int len = Math.Min(text.Length - start, 70);
                    string ctx = text.Substring(start, len);
                    if (ctx.IndexOf("功率", StringComparison.Ordinal) >= 0 || ctx.IndexOf("输出", StringComparison.Ordinal) >= 0
                        || ctx.IndexOf("RMS", StringComparison.OrdinalIgnoreCase) >= 0 || ctx.IndexOf("低音", StringComparison.Ordinal) >= 0
                        || ctx.IndexOf("高音", StringComparison.Ordinal) >= 0)
                    {
                        if (!IsRelevantWindow(WindowAround(text, idx, 100), deviceName)) continue;
                        string v = wm[i].Groups[1].Value;
                        double wv;
                        if (double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out wv) && wv >= 1 && wv <= 300)
                        {
                            AddFact(list, "输出功率", v + "W");
                            break;
                        }
                    }
                }
            }
            catch { }

            return list;
        }

        // ───────────────────────── 内置资料库 ─────────────────────────

        private static List<DeviceProfile> CreateSeedProfiles()
        {
            List<DeviceProfile> list = new List<DeviceProfile>();

            // v18.20：索尼 WI-SP500 官方内置资料（来源：索尼中国服务页 / 索尼官方规格页 / 索尼中国使用指南）
            DeviceProfile sp500 = new DeviceProfile();
            sp500.Key = "wisp500";
            sp500.Brand = "Sony";
            sp500.Model = "索尼 WI-SP500";
            sp500.Category = "蓝牙耳机";
            sp500.Summary = "蓝牙耳机 · 开放型运动耳机 · IPX4 防泼溅 · 续航 8 小时";
            sp500.Description = "索尼 WI-SP500 是面向运动场景的开放型无线入耳式耳机：13.5 mm 开放型动圈单元可保留环境声，约 18 g 轻量颈挂设计与硅胶耳翼让佩戴更稳固，IPX4 防汗防泼溅。蓝牙 4.2，支持 A2DP / AVRCP / HFP / HSP 与 SBC / AAC，支持 NFC 一触即连；音乐/通话续航最长 8 小时，待机最长 200 小时，USB 充电约 2 小时（充电 15 分钟约可播放 60 分钟）。官方没有为 WI-SP500 提供 Sound Connect / Headphones Connect 客户端，也没有 EQ、降噪或固件升级写入通道；Windows 端提供标准 AVRCP 媒体控制与播放端点音量/静音控制，「设备设置」页已接入这些控制。";
            sp500.Facts.Add(new DeviceFact("设备类型", "开放型无线运动入耳式耳机（颈挂式）"));
            sp500.Facts.Add(new DeviceFact("发声单元", "13.5 mm 开放型动圈单元（穹顶型）"));
            sp500.Facts.Add(new DeviceFact("频响范围", "20 Hz–20,000 Hz（蓝牙采样 44.1 kHz）"));
            sp500.Facts.Add(new DeviceFact("重量", "约 18 g"));
            sp500.Facts.Add(new DeviceFact("防护等级", "IPX4 防汗 / 防泼溅"));
            sp500.Facts.Add(new DeviceFact("蓝牙版本", "蓝牙 4.2（2.4 GHz，Power Class 2）"));
            sp500.Facts.Add(new DeviceFact("支持协议", "A2DP / AVRCP / HFP / HSP"));
            sp500.Facts.Add(new DeviceFact("音频编码", "SBC / AAC（支持 SCMS-T 内容保护）"));
            sp500.Facts.Add(new DeviceFact("续航时间", "音乐播放 / 通话最长 8 小时；待机最长 200 小时"));
            sp500.Facts.Add(new DeviceFact("充电时间", "约 2 小时（USB；充电 15 分钟约可播放 60 分钟）"));
            sp500.Facts.Add(new DeviceFact("连接距离", "约 10 m（无遮挡）"));
            sp500.Facts.Add(new DeviceFact("NFC", "支持一触即连（One-touch）"));
            sp500.Facts.Add(new DeviceFact("官方客户端", "无（不支持 Sound Connect / Headphones Connect）"));
            sp500.Facts.Add(new DeviceFact("本软件控制", "标准 AVRCP 媒体键 + 播放端点音量 / 静音"));
            sp500.Sources.Add(new DeviceSource("索尼中国服务页 · WI-SP500", "https://service.sony.com.cn/products/pa/WI-SP500.html"));
            sp500.Sources.Add(new DeviceSource("索尼 WI-SP500 官方规格（Sony Canada）", "https://www.sony.ca/en/electronics/support/wireless-headphones-bluetooth-headphones/wi-sp500/specifications"));
            sp500.Sources.Add(new DeviceSource("索尼中国 · 无线运动耳机使用指南（WI-SP500 不支持 Headphones Connect）", "https://www.sony.com/zh-cn/electronics/support/articles/00200102"));
            sp500.Sources.Add(new DeviceSource("索尼 WI-SP500 帮助指南 · 配对与连接", "https://helpguide.sony.net/mdr/wisp500/v1/zh-cn/contents/TP0001616085.html"));
            sp500.Sources.Add(new DeviceSource("360搜索：索尼 WI-SP500 驱动", "https://www.so.com/s?q=" + Uri.EscapeDataString("索尼 WI-SP500 官方驱动 客户端 下载")));
            sp500.Sources.Add(new DeviceSource("必应搜索：索尼 WI-SP500 驱动", "https://www.bing.com/search?q=" + Uri.EscapeDataString("索尼 WI-SP500 官方驱动 客户端 下载")));
            sp500.Sources.Add(new DeviceSource("必应搜索：索尼 WI-SP500 参数", "https://www.bing.com/search?q=" + Uri.EscapeDataString("索尼 WI-SP500 参数 电池 续航 规格")));
            sp500.DriverName = "无需专用客户端（标准蓝牙 4.2 音频）";
            sp500.DriverUrl = "https://service.sony.com.cn/products/pa/WI-SP500.html";
            sp500.DriverStatus = "标准蓝牙控制（AVRCP 媒体键 / 系统音量）· 无专用 App / 无固件写入";
            sp500.DriverSearchUrl = "https://www.bing.com/search?q=" + Uri.EscapeDataString("索尼 WI-SP500 官方驱动 客户端 下载");
            sp500.Verified = true;
            list.Add(sp500);

            DeviceProfile flip6 = new DeviceProfile();
            flip6.Key = "jblflip6";
            flip6.Brand = "JBL";
            flip6.Model = "JBL Flip 6";
            flip6.Category = "蓝牙音响";
            flip6.Summary = "蓝牙音响 · 续航 12 小时 · 4800mAh · IP67";
            flip6.Description = "JBL Flip 6 便携式蓝牙音响：双单元 30W 输出、IP67 防尘防水，USB-C 充电约 2.5 小时，支持 JBL Portable 与 PartyBoost 串联。电量：本软件常驻被动监听 BLE 广播（Harman 0x0057），连接后数秒内按 byte[3] bit4–2 的 3 位档位刷新粗电量，界面显示“≈XX%”区间（粗档位，不伪造精确百分比）。控制：「设备设置」页已接入 JBL Portable 官方控制协议——SimpleEQ 三段均衡器（命令 108/109/110，低音/中音/高音 -2…+2 五档，松手即写入，可一键恢复官方默认）与按键提示音 Feedback Tone（命令 101/102/103），以及 PartyBoost 串联（RoleCheck 命令 23/22 读取角色，SetLinkMode 命令 106/107 开启/关闭并回读确认，可查看普通模式、主机、从机、待机状态）；官方 Android 走经典蓝牙 GATT，本软件经 Flip 6 的 BLE 侧同一 JBL 自定义 GATT 服务（65786365-6C70-6F69-6E74-2E636F6D0000）实机读写（连接官方控制通道时暂停其他 BLE 扫描以独占射频），并叠加 Windows AVRCP 系统音量/静音。";
            flip6.Facts.Add(new DeviceFact("电池容量", "4800mAh（17.28Wh / 3.6V）"));
            flip6.Facts.Add(new DeviceFact("续航时间", "最长 12 小时（视音量而定）"));
            flip6.Facts.Add(new DeviceFact("充电时间", "约 2.5 小时（5V/3A，USB-C）"));
            flip6.Facts.Add(new DeviceFact("蓝牙版本", "蓝牙 5.1（A2DP 1.3 / AVRCP 1.6）"));
            flip6.Facts.Add(new DeviceFact("防护等级", "IP67 防尘防水"));
            flip6.Facts.Add(new DeviceFact("输出功率", "20W RMS 低音 + 10W RMS 高音"));
            flip6.Facts.Add(new DeviceFact("通信协议", "GATT over BR/EDR + BLE 广播"));
            flip6.Facts.Add(new DeviceFact("电量读取", "粗档位 · BLE 广播 0x0057（常驻）"));
            flip6.Facts.Add(new DeviceFact("JBL 产品 PID", "204F"));
            flip6.Facts.Add(new DeviceFact("发声单元", "45×80mm 低音 + 16mm 高音"));
            flip6.Facts.Add(new DeviceFact("尺寸 / 重量", "178×68×72mm / 0.55kg"));
            flip6.Facts.Add(new DeviceFact("JBL Portable 功能", "均衡器 / 提示音 / PartyBoost"));
            flip6.Facts.Add(new DeviceFact("PartyBoost", "支持 · 本软件可查看角色并开关"));
            flip6.Sources.Add(new DeviceSource("JBL 官方支持页 · Flip 6", "https://support.jbl.com/nz/en/speakers/speakers-portable/FLIP-6-.html?color=White"));
            flip6.Sources.Add(new DeviceSource("JBL Flip 6 规格表（PDF）", "https://ca.jbl.com/on/demandware.static/-/Sites-masterCatalog_Harman/default/dwb5342d9a/pdfs/JBL_Flip_6_SpecSheet_English.pdf"));
            flip6.Sources.Add(new DeviceSource("JBL Portable 6.9.33 内置产品配置与广播解析（本机 APK 提取）", "https://play.google.com/store/apps/details?id=com.harman.ble.jbllink"));
            flip6.Sources.Add(new DeviceSource("Sumi · JBL 蓝牙 LE 电量读取实现（MIT）", "https://github.com/Rateur/sumi"));
            flip6.Sources.Add(new DeviceSource("JBLControl · Windows/macOS 控制实现（MIT，Flip 6 标记 Experimental）", "https://github.com/ffrafat/JBLControl"));
            flip6.DriverName = "JBL Portable 6.9.33（官方 App）";
            flip6.DriverUrl = "https://www.jbl.com/support.html";
            flip6.DriverStatus = "广播粗电量 · AVRCP 音量 · 官方 SimpleEQ / 按键提示音 / PartyBoost（BLE 独占射频）";
            flip6.DriverSearchUrl = "https://www.so.com/s?q=" + Uri.EscapeDataString("JBL Flip 6 官方驱动 客户端 下载");
            flip6.Verified = true;
            list.Add(flip6);

            // JBL 便携音响全系列（39 款，提取自 JBL Portable 6.9.33 内置 product_list_config.json）
            list.AddRange(JblCatalog.CreateSeedProfiles());

            // v18.67：小度全系列型号资料库已迁入 plugins\xiaodu-brand 品牌插件，随插件安装包分发，主程序不再内置。

            return list;
        }
    }
}