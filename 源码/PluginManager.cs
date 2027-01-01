using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    /// <summary>插件清单（远程索引、随包 plugins-repo、已安装 plugin.json 共用）。</summary>
    public sealed class ZwPluginEntry
    {
        public string id { get; set; }
        public string name { get; set; }
        public string version { get; set; }
        public string vendor { get; set; }
        public string description { get; set; }
        public string[] devices { get; set; }
        /// <summary>v18.68：设备名称/型号关键词，连上未知设备时据此自动匹配插件（如 "jbl" / "小度" / "airpods"）。</summary>
        public string[] keywords { get; set; }
        public string package { get; set; }
        public string url { get; set; }
        public string sha256 { get; set; }
        public long size { get; set; }
        public string assembly { get; set; }
        public string entryType { get; set; }
        public string entryExe { get; set; }
        public ZwPluginDependency[] dependencies { get; set; }
    }

    /// <summary>插件运行期按需依赖（不随插件包一起分发，例如 Apple 插件首次启用控制时下载的 usbip-win2）。</summary>
    public sealed class ZwPluginDependency
    {
        public string id { get; set; }
        public string name { get; set; }
        public long downloadBytes { get; set; }
        public string probe { get; set; }
        public string note { get; set; }
    }

    public sealed class ZwPluginIndex
    {
        public int version { get; set; }
        public List<ZwPluginEntry> plugins { get; set; }
    }

    public sealed class ZwPluginInstallResult
    {
        public bool Ok;
        public bool AlreadyInstalled;
        public string PluginId = "";
        public string Version = "";
        public string Message = "";
    }

    /// <summary>
    /// v18.31 掌外插件管理器：
    ///   - 设备被识别后，自动从 plugins-repo（随包离线仓库，或配置的远程索引）下载并安装对应插件；
    ///   - 支持 HTTP(S) 远程索引 / 包下载，SHA-256 校验，zip 解压防目录穿越；
    ///   - 安装后自动加载插件 DLL（如 JBL 插件）并向 DevicePageRegistry 注册页面；
    ///   - Apple / JBL 控制能力不再写死在基础包里，缺失插件时不会偷偷接管蓝牙。
    /// </summary>
    public sealed class PluginManager
    {
        public static readonly PluginManager Shared = new PluginManager();
        public const string AppleAirPodsPluginId = "apple-airpods";
        public const string JblPortablePluginId = "jbl-portable";
        public const string LegacyJblPluginId = "jbl-flip6";
        public const string XiaoduBrandPluginId = "xiaodu-brand";
        public const string XiberiaBrandPluginId = "xiberia-brand";

        /// <summary>v18.68.2：未安装插件的引导提示（插件市场行内与托盘提示共用）。</summary>
        public static string InstallHintForPlugin(string id)
        {
            if (string.Equals((id ?? "").Trim(), XiaoduBrandPluginId, StringComparison.OrdinalIgnoreCase))
                return "未安装：家里有小度音箱？点右侧「安装」即可自动发现局域网设备（无需蓝牙）";
            if (string.Equals((id ?? "").Trim(), XiberiaBrandPluginId, StringComparison.OrdinalIgnoreCase))
                return "未安装：连接西伯利亚 XIBERIA 设备后点「安装」，即可按型号匹配官方驱动并控制音量 / 麦克风";
            return "";
        }

        private readonly object _sync = new object();
        private readonly Dictionary<string, ZwPluginEntry> _installed = new Dictionary<string, ZwPluginEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _registered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // v18.67：已加载插件实例（用于卸载/退出时调用 Dispose 停止插件自己维护的后台线程与设备卡片）
        private readonly Dictionary<string, IZwDevicePlugin> _instances = new Dictionary<string, IZwDevicePlugin>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _installing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _suppressed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> _lastAttemptUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private ZwPluginHost _host;
        private Action _onPluginInstalled;
        private bool _loaded;
        private bool _suppressedLoaded;
        private bool _batchUpgrade;

        public string RemoteIndexUrl = "";
        public int AttemptCooldownSeconds = 20;

        // 在线插件市场：默认从官网 / Gitee 的 plugins-repo 索引同步，成功后写入本地缓存；离线时回退随包离线仓库。
        public const string OfficialMarketIndexUrl = "https://20200505-1.github.io/zhangwai/plugins-repo/plugins-index.json";
        public const string OfficialMarketMirrorUrl = "https://gitee.com/MrZhaoik/zhangwai/raw/main/docs/plugins-repo/plugins-index.json";
        private const int MarketRefreshMinutes = 10;
        private readonly object _marketSync = new object();
        private List<ZwPluginEntry> _remoteMarketEntries;
        private string _remoteMarketSourceUrl = "";
        private Uri _remoteMarketBaseUri;
        private DateTime _remoteMarketFetchedUtc = DateTime.MinValue;
        private bool _remoteMarketFetching;
        private bool _marketCacheLoaded;

        public static string RepoDir { get { return Path.Combine(AppPaths.AssetDir, "plugins-repo"); } }
        public static string PluginsDir { get { return Path.Combine(AppPaths.AssetDir, "plugins"); } }
        public static string LocalIndexPath { get { return Path.Combine(RepoDir, "plugins-index.json"); } }
        private static string MarketCachePath { get { return Path.Combine(AppPaths.DataDir, "plugin-market-cache.json"); } }
        private static string MarketCacheSourcePath { get { return Path.Combine(AppPaths.DataDir, "plugin-market-source.txt"); } }

        /// <summary>当前插件市场索引来源标签（用于设置页展示）：在线索引 / 正在同步在线索引 / 随包离线仓库。</summary>
        public string MarketSourceLabel
        {
            get
            {
                lock (_marketSync)
                {
                    EnsureMarketCacheLoadedLocked();
                    if (_remoteMarketEntries != null && _remoteMarketEntries.Count > 0) return "在线索引";
                    if (_remoteMarketFetching) return "正在同步在线索引";
                    return "随包离线仓库";
                }
            }
        }

        private string[] GetRemoteIndexCandidates()
        {
            string custom = SafeStr(RemoteIndexUrl);
            if (custom.Length > 0) return new string[] { custom };
            return new string[] { OfficialMarketIndexUrl, OfficialMarketMirrorUrl };
        }

        private void EnsureMarketCacheLoadedLocked()
        {
            if (_marketCacheLoaded) return;
            _marketCacheLoaded = true;
            try
            {
                if (!File.Exists(MarketCachePath)) return;
                string json = File.ReadAllText(MarketCachePath, Encoding.UTF8);
                ZwPluginIndex idx = NewSerializer().Deserialize<ZwPluginIndex>(json);
                if (idx == null || idx.plugins == null || idx.plugins.Count == 0) return;
                string source = "";
                try { if (File.Exists(MarketCacheSourcePath)) source = File.ReadAllText(MarketCacheSourcePath, Encoding.UTF8).Trim(); } catch { }
                Uri baseUri = null;
                if (source.Length > 0) { try { baseUri = new Uri(source); } catch { } }
                if (baseUri == null) return;
                _remoteMarketEntries = idx.plugins;
                _remoteMarketSourceUrl = source;
                _remoteMarketBaseUri = baseUri;
                _remoteMarketFetchedUtc = File.GetLastWriteTimeUtc(MarketCachePath);
            }
            catch (Exception ex) { Log("读取在线插件市场缓存失败: " + ex.Message); }
        }

        /// <summary>后台刷新在线插件索引（不阻塞 UI）；force=true 立即刷新，否则 10 分钟内复用已同步结果。</summary>
        public void RefreshMarketIndexAsync(bool force)
        {
            lock (_marketSync)
            {
                EnsureMarketCacheLoadedLocked();
                if (_remoteMarketFetching) return;
                bool stale = _remoteMarketEntries == null || _remoteMarketEntries.Count == 0
                    || (DateTime.UtcNow - _remoteMarketFetchedUtc).TotalMinutes >= MarketRefreshMinutes;
                if (!force && !stale) return;
                _remoteMarketFetching = true;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { FetchRemoteMarketAndStore(); }
                catch (Exception ex) { Log("在线插件市场同步异常: " + ex.Message); }
                finally { lock (_marketSync) { _remoteMarketFetching = false; } }
            });
        }

        private bool FetchRemoteMarketAndStore()
        {
            string[] urls = GetRemoteIndexCandidates();
            for (int i = 0; i < urls.Length; i++)
            {
                string url = urls[i];
                try
                {
                    string json = DownloadString(url, 9000);
                    ZwPluginIndex idx = NewSerializer().Deserialize<ZwPluginIndex>(json);
                    if (idx == null || idx.plugins == null || idx.plugins.Count == 0)
                    {
                        Log("在线插件索引为空: " + url);
                        continue;
                    }
                    Uri baseUri = new Uri(url);
                    lock (_marketSync)
                    {
                        _remoteMarketEntries = idx.plugins;
                        _remoteMarketSourceUrl = url;
                        _remoteMarketBaseUri = baseUri;
                        _remoteMarketFetchedUtc = DateTime.UtcNow;
                    }
                    try
                    {
                        Directory.CreateDirectory(AppPaths.DataDir);
                        File.WriteAllText(MarketCachePath, json, new UTF8Encoding(false));
                        File.WriteAllText(MarketCacheSourcePath, url, new UTF8Encoding(false));
                    }
                    catch (Exception ex) { Log("写入在线插件市场缓存失败: " + ex.Message); }
                    Log("在线插件索引已同步: " + url + " (" + idx.plugins.Count + " 个插件)");
                    return true;
                }
                catch (Exception ex) { Log("在线插件索引不可用（" + url + "）: " + ex.Message); }
            }
            return false;
        }

        private List<ZwPluginEntry> HaveRemoteMarketSnapshot(out string sourceUrl, out Uri baseUri)
        {
            lock (_marketSync)
            {
                EnsureMarketCacheLoadedLocked();
                if (_remoteMarketEntries == null || _remoteMarketEntries.Count == 0 || _remoteMarketBaseUri == null)
                {
                    sourceUrl = ""; baseUri = null; return null;
                }
                sourceUrl = _remoteMarketSourceUrl;
                baseUri = _remoteMarketBaseUri;
                return new List<ZwPluginEntry>(_remoteMarketEntries);
            }
        }

        public static string GetPluginDir(string id)
        {
            return Path.Combine(PluginsDir, id ?? "");
        }

        // v18.63：插件市场手动删除后的抑制列表（避免设备刷新时又自动装回）与重启后延迟清理目录列表
        private static string SuppressedPath { get { return Path.Combine(AppPaths.DataDir, "plugins-removed.txt"); } }
        private static string PendingRemovePath { get { return Path.Combine(AppPaths.DataDir, "plugins-pending-remove.txt"); } }

        public static string GetAppleEngineDir()
        {
            // v18.38：自研 AirPods 直连引擎作为 apple-airpods 插件安装到 plugins\apple-airpods，
            // 不再随基础包放在 掌外\AirPodsEngine；引擎 exe 位于插件根目录。
            return GetPluginDir(AppleAirPodsPluginId);
        }

        private static void Log(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            try
            {
                File.AppendAllText(AppPaths.LogPath, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "] [plugin] " + line + "\r\n", Encoding.UTF8);
            }
            catch { }
        }

        private static JavaScriptSerializer NewSerializer()
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = 4 * 1024 * 1024;
            return js;
        }

        private static string SafeStr(string s) { return (s ?? "").Trim(); }

        public void Initialize(ZwPluginHost host, Action onPluginInstalled)
        {
            bool legacyJblMigrated = false;
            lock (_sync)
            {
                _host = host;
                _onPluginInstalled = onPluginInstalled;
                if (!_loaded)
                {
                    _loaded = true;
                    // v18.63：先清理上次删除插件时被占用、延迟到本次启动删除的残留目录
                    CleanupPendingRemovals();
                    LoadSuppressed();
                    // v18.38：老版本把引擎随包放在 掌外\AirPodsEngine；升级后自动迁移为 apple-airpods 插件并清理旧目录。
                    TryMigrateLegacyAppleEngine();
                    // v18.66：jbl-flip6 升级为全系品牌插件 jbl-portable；清理旧型号插件目录，随后自动安装新插件保留原使用体验。
                    legacyJblMigrated = TryMigrateLegacyJblPlugin();
                    ReloadInstalledCache();
                }
            }
            if (legacyJblMigrated && !IsSuppressed(JblPortablePluginId))
            {
                try
                {
                    ZwPluginInstallResult r = EnsurePlugin(JblPortablePluginId, false);
                    if (r != null && !r.Ok) Log("迁移旧 jbl-flip6 后自动安装 jbl-portable 失败: " + r.Message);
                }
                catch (Exception ex) { Log("迁移旧 jbl-flip6 后自动安装 jbl-portable 异常: " + ex.Message); }
            }
            // 启动后后台同步在线插件市场索引（不阻塞启动；失败自动保留本地缓存/随包离线仓库）
            RefreshMarketIndexAsync(false);
        }

        /// <summary>v18.66：删除旧型号插件目录 jbl-flip6，由 jbl-portable 品牌插件接管。</summary>
        private bool TryMigrateLegacyJblPlugin()
        {
            try
            {
                string oldDir = GetPluginDir(LegacyJblPluginId);
                if (!Directory.Exists(oldDir)) return false;
                Directory.Delete(oldDir, true);
                Log("removed legacy jbl-flip6 plugin dir for jbl-portable migration");
                return true;
            }
            catch (Exception ex)
            {
                Log("migrate legacy jbl-flip6 failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>v18.38：把旧版随包 AirPodsEngine 目录迁移为 apple-airpods 插件（离线升级不丢引擎）；迁移成功后清理旧目录。</summary>
        private static void TryMigrateLegacyAppleEngine()
        {
            try
            {
                string oldDir = Path.Combine(AppPaths.ExeDir, "AirPodsEngine");
                string oldExe = Path.Combine(oldDir, "zw-airpods-engine.exe");
                if (!File.Exists(oldExe)) return;
                string newDir = GetAppleEngineDir();
                string newExe = Path.Combine(newDir, "zw-airpods-engine.exe");
                if (!File.Exists(newExe))
                {
                    Directory.CreateDirectory(newDir);
                    foreach (string f in Directory.GetFiles(oldDir))
                    {
                        string n = Path.GetFileName(f);
                        if (n.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
                        if (n.StartsWith("zw-airpods-engine", StringComparison.OrdinalIgnoreCase)) continue;
                        if (n.Equals("plugin.json", StringComparison.OrdinalIgnoreCase)) continue;
                        File.Copy(f, Path.Combine(newDir, n), true);
                    }
                    File.Copy(oldExe, newExe, true);
                    string manifest = "{\"id\":\"apple-airpods\",\"name\":\"Apple AirPods 控制插件\",\"version\":\"1.1.0\",\"vendor\":\"掌外 ZhangwaiHub\","
                        + "\"description\":\"掌外自研 AirPods 直连引擎（WinUSB + usbip-win2 + L2CAP 0x1001 AAP）。识别到 AirPods 后按需下载安装；不自动接管蓝牙。\","
                        + "\"devices\":[\"apple.airpods\"]}";
                    File.WriteAllText(Path.Combine(newDir, "plugin.json"), manifest, new UTF8Encoding(false));
                    Log("migrated legacy AirPodsEngine -> plugins\\apple-airpods");
                }
                if (File.Exists(newExe))
                {
                    try { Directory.Delete(oldDir, true); Log("removed legacy AirPodsEngine dir"); }
                    catch (Exception ex) { Log("remove legacy AirPodsEngine dir failed: " + ex.Message); }
                }
            }
            catch (Exception ex) { Log("migrate legacy AirPodsEngine failed: " + ex.Message); }
        }

        private void ReloadInstalledCache()
        {
            _installed.Clear();
            try
            {
                if (!Directory.Exists(PluginsDir)) return;
                foreach (string dir in Directory.GetDirectories(PluginsDir))
                {
                    string name = Path.GetFileName(dir);
                    if (string.IsNullOrEmpty(name) || name.StartsWith(".")) continue;
                    ZwPluginEntry e = ReadManifest(Path.Combine(dir, "plugin.json"));
                    if (e == null) continue;
                    if (string.IsNullOrEmpty(e.id)) e.id = name;
                    _installed[e.id] = e;
                }
            }
            catch (Exception ex) { Log("扫描已安装插件失败: " + ex.Message); }
        }

        public static ZwPluginEntry ReadManifest(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrEmpty(json)) return null;
                ZwPluginEntry e = NewSerializer().Deserialize<ZwPluginEntry>(json);
                if (e == null || string.IsNullOrEmpty(SafeStr(e.id))) return null;
                return e;
            }
            catch { return null; }
        }

        public bool IsInstalled(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            lock (_sync)
            {
                ZwPluginEntry cached;
                if (_installed.TryGetValue(id, out cached)) return true;
                ZwPluginEntry disk = ReadManifest(Path.Combine(GetPluginDir(id), "plugin.json"));
                if (disk != null && string.Equals(SafeStr(disk.id), id, StringComparison.OrdinalIgnoreCase))
                {
                    _installed[id] = disk;
                    return true;
                }
                return false;
            }
        }

        public ZwPluginEntry GetInstalledManifest(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (_sync)
            {
                ZwPluginEntry e;
                if (_installed.TryGetValue(id, out e)) return e;
            }
            ZwPluginEntry disk = ReadManifest(Path.Combine(GetPluginDir(id), "plugin.json"));
            return disk;
        }

        /// <summary>v18.38：判断设备是否为 Apple AirPods（按硬件 PID 优先，改名设备也能识别；非 AirPods 的 Apple/Beats 音频不匹配）。</summary>
        public static bool IsAirPodsDevice(DeviceState d)
        {
            if (d == null || d.Kind != DeviceKind.Headset) return false;
            try
            {
                if (IconPainter.ResolveAppleHeadphoneKind(d) != AppleHeadphoneKind.None) return true;
            }
            catch { }
            string n = d.Name ?? "";
            return n.IndexOf("airpods", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// v18.68：统一的设备→插件自动匹配。读取已安装/随包仓库插件清单的 keywords 与 devices 类型，
        /// 以后新增品牌插件只需在 plugin.json 里声明关键词和适用类型，不需要再改主程序。
        /// </summary>
        public string MatchPluginByManifest(DeviceState d)
        {
            if (d == null) return "";
            string name = SafeStr(d.Name).ToLowerInvariant();
            if (name.Length < 2) return "";
            List<ZwPluginEntry> entries = null;
            try { entries = ListMarketEntries(); }
            catch { entries = null; }
            if (entries == null) return "";
            for (int i = 0; i < entries.Count; i++)
            {
                ZwPluginEntry e = entries[i];
                if (e == null) continue;
                string id = SafeStr(e.id);
                if (id.Length == 0) continue;
                if (!KindAllowedByDevices(e, d.Kind)) continue;
                string[] kws = EffectiveKeywords(e);
                if (kws == null) continue;
                for (int k = 0; k < kws.Length; k++)
                {
                    string kw = SafeStr(kws[k]).Trim().ToLowerInvariant();
                    if (kw.Length < 2) continue;
                    // 两个纯英文字符的关键词容易误匹配，直接忽略；中文两字（如“小度”）有效
                    if (kw.Length == 2 && kw[0] < 128) continue;
                    if (name.IndexOf(kw, StringComparison.Ordinal) >= 0) return id;
                }
            }
            return "";
        }

        /// <summary>插件清单没有写 keywords 时的内置品牌关键词兜底（兼容旧版插件包）。</summary>
        private static string[] EffectiveKeywords(ZwPluginEntry e)
        {
            if (e != null && e.keywords != null && e.keywords.Length > 0) return e.keywords;
            if (e == null) return null;
            string id = SafeStr(e.id).ToLowerInvariant();
            if (id == AppleAirPodsPluginId) return new string[] { "airpods" };
            if (id == JblPortablePluginId || id == LegacyJblPluginId) return new string[] { "jbl" };
            if (id == "xiaodu-brand") return new string[] { "xiaodu", "小度" };
            if (id == XiberiaBrandPluginId) return new string[] { "xiberia", "西伯利亚" };
            return null;
        }

        /// <summary>检查插件声明的 devices 类型后缀是否覆盖当前设备类型；未声明类型时按不限类型处理。</summary>
        private static bool KindAllowedByDevices(ZwPluginEntry e, DeviceKind kind)
        {
            if (e == null || e.devices == null || e.devices.Length == 0) return true;
            for (int i = 0; i < e.devices.Length; i++)
            {
                string dev = SafeStr(e.devices[i]).ToLowerInvariant();
                if (dev.Length == 0) continue;
                int dot = dev.LastIndexOf('.');
                string suffix = dot >= 0 ? dev.Substring(dot + 1) : dev;
                if (suffix == "*" || suffix == "any" || suffix == "device") return true;
                if (suffix == "airpods" || suffix == "headset" || suffix == "headphone") { if (kind == DeviceKind.Headset) return true; continue; }
                if (suffix == "speaker") { if (kind == DeviceKind.Speaker) return true; continue; }
                if (suffix == "mouse") { if (kind == DeviceKind.Mouse) return true; continue; }
                if (suffix == "keyboard") { if (kind == DeviceKind.Keyboard) return true; continue; }
                if (suffix == "pen") { if (kind == DeviceKind.Pen || kind == DeviceKind.Other) return true; continue; }
                if (suffix == "gamepad") { if (kind == DeviceKind.Gamepad) return true; continue; }
            }
            return false;
        }

        /// <summary>根据已连接设备返回需要的插件 id；不需要插件时返回空字符串。</summary>
        public static string PluginIdForDevice(DeviceState d)
        {
            if (d == null) return "";
            // v18.38：识别到 AirPods 后按需下载/安装 apple-airpods 插件（只安装，不自动接管蓝牙）。
            if (IsAirPodsDevice(d)) return AppleAirPodsPluginId;
            // v18.68：先按插件清单（keywords + devices 类型）统一匹配，未来新增品牌插件无需改主程序
            try
            {
                string matched = Shared.MatchPluginByManifest(d);
                if (!string.IsNullOrEmpty(matched)) return matched;
            }
            catch { }
            // v1.0.1：设备被改名或系统只报告硬件 ID 时，名称关键词匹配不到；
            // 西伯利亚自有 36F9 厂商号 / 10D6:4801 的耳机或音响仍应自动安装品牌音频插件。
            try
            {
                if ((d.Kind == DeviceKind.Headset || d.Kind == DeviceKind.Speaker)
                    && XiberiaDevices.Identify(d.Name, d.VidPid) != null) return XiberiaBrandPluginId;
            }
            catch { }
            // 仓库索引暂不可用时的内置兜底
            if (d.Kind == DeviceKind.Speaker)
            {
                try
                {
                    JblSpeakerModel m = JblCatalog.MatchSpeaker(d.Name);
                    if (m != null) return JblPortablePluginId;
                }
                catch { }
            }
            return "";
        }

        /// <summary>设备识别后自动确保对应插件已安装并运行（后台线程调用，不阻塞界面）。</summary>
        public void EnsureForDevices(List<DeviceState> devices)
        {
            if (devices == null || devices.Count == 0) return;
            HashSet<string> wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < devices.Count; i++)
            {
                string id = PluginIdForDevice(devices[i]);
                if (!string.IsNullOrEmpty(id)) wanted.Add(id);
            }
            if (wanted.Count == 0) return;
            foreach (string id in wanted)
            {
                if (IsSuppressed(id)) continue;
                // v18.33：已安装但随包仓库出现更新版本时也要自动升级（EnsurePlugin 内部比较版本，同版本直接返回）
                DateTime last;
                lock (_sync)
                {
                    if (_lastAttemptUtc.TryGetValue(id, out last) && (DateTime.UtcNow - last).TotalSeconds < AttemptCooldownSeconds) continue;
                    _lastAttemptUtc[id] = DateTime.UtcNow;
                }
                ZwPluginInstallResult r;
                try { r = EnsurePlugin(id, false); }
                catch (Exception ex) { r = new ZwPluginInstallResult { PluginId = id, Ok = false, Message = ex.Message }; }
                if (!r.Ok) { Log("自动安装 " + id + " 失败: " + r.Message); continue; }
                // v18.68：设备已连接但插件还没启动时自动启动（DLL 插件重新注册设备设置页），让“搜索驱动→控制”闭环
                try
                {
                    if (IsInstalled(id) && !IsPluginRunning(id))
                    {
                        string msg;
                        Activate(id, out msg);
                        Log("按设备自动启动插件 " + id + ": " + msg);
                    }
                }
                catch (Exception ex) { Log("自动启动插件 " + id + " 失败: " + ex.Message); }
            }
        }

        /// <summary>同步确保指定插件已安装（打开设备设置页前调用，最多等待 seconds 秒）。</summary>
        public bool EnsurePluginBlocking(string id, int timeoutSeconds, out string message)
        {
            message = "";
            if (IsInstalled(id) && !RepoHasNewerVersion(id)) return true;
            string localMsg = "";
            Thread worker = new Thread(delegate()
            {
                try
                {
                    ZwPluginInstallResult r = EnsurePlugin(id, true);
                    localMsg = r == null ? "" : r.Message;
                }
                catch (Exception ex) { localMsg = ex.Message; }
            });
            worker.IsBackground = true;
            worker.Start();
            if (!worker.Join(Math.Max(1000, timeoutSeconds * 1000)))
            {
                message = "安装插件超时";
                return false;
            }
            message = localMsg;
            return IsInstalled(id);
        }

        /// <summary>v18.66：启动时检查已安装插件；随包仓库出现更新版本时自动覆盖升级（同版本会立即返回）。</summary>
        public void UpgradeInstalledFromRepo()
        {
            List<string> ids = new List<string>();
            lock (_sync) { ids.AddRange(_installed.Keys); }
            bool changed = false;
            _batchUpgrade = true;
            try
            {
                for (int i = 0; i < ids.Count; i++)
                {
                    string id = SafeStr(ids[i]);
                    if (id.Length == 0 || IsSuppressed(id)) continue;
                    try
                    {
                        ZwPluginInstallResult r = EnsurePlugin(id, false);
                        if (r != null && r.Ok && !r.AlreadyInstalled) changed = true;
                        if (r != null && !r.Ok) Log("启动升级插件 " + id + " 失败: " + r.Message);
                    }
                    catch (Exception ex) { Log("启动升级插件 " + id + " 异常: " + ex.Message); }
                }
            }
            finally { _batchUpgrade = false; }
            if (!changed) return;
            // 全部升级完成后再统一通知/加载，避免批次升级途中加载尚未升级的旧 DLL 造成文件占用
            Action cb = _onPluginInstalled;
            if (cb != null)
            {
                try { cb(); } catch (Exception ex) { Log("插件升级回调异常: " + ex.Message); }
            }
            else
            {
                for (int i = 0; i < ids.Count; i++) TryLoadAndRegister(SafeStr(ids[i]));
            }
        }

        /// <summary>
        /// v18.38：确保 apple-airpods 控制插件可用（优先远程索引，失败回退随包 plugins-repo）。
        /// 只有 plugin.json 但缺少引擎文件时视为损坏插件，删除后重新下载安装。
        /// </summary>
        public bool EnsureApplePlugin(int timeoutSeconds, out string message)
        {
            message = "";
            string dir = GetAppleEngineDir();
            string exe = Path.Combine(dir, "zw-airpods-engine.exe");
            if (File.Exists(exe)) return true;
            try
            {
                if (IsInstalled(AppleAirPodsPluginId) || Directory.Exists(dir))
                {
                    try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                    lock (_sync) { _installed.Remove(AppleAirPodsPluginId); _registered.Remove(AppleAirPodsPluginId); }
                    Log("apple-airpods plugin incomplete, will reinstall");
                }
            }
            catch { }
            bool ok = EnsurePluginBlocking(AppleAirPodsPluginId, timeoutSeconds, out message);
            if (ok && !File.Exists(exe))
            {
                message = "插件包缺少引擎文件 zw-airpods-engine.exe";
                ok = false;
            }
            return ok;
        }

        public ZwPluginInstallResult EnsurePlugin(string id, bool forceAttempt)
        {
            ZwPluginInstallResult res = new ZwPluginInstallResult { PluginId = id ?? "" };
            if (string.IsNullOrEmpty(id)) { res.Message = "缺少插件 id"; return res; }
            // v18.63：手动触发安装（forceAttempt=true，如插件市场点击「安装」或设备设置页主动获取）时解除此前的删除抑制
            if (forceAttempt) Unsuppress(id);
            if (IsInstalled(id))
            {
                string installedVersion = GetInstalledVersion(id);
                // v18.33：随包仓库出现更新版本（如 apple-airpods 1.0.0 → 1.0.1）时自动覆盖升级，避免旧引擎一直留在本机。
                if (!RepoHasNewerVersion(id))
                {
                    res.Ok = true; res.AlreadyInstalled = true; res.Version = installedVersion; res.Message = "插件已安装";
                    return res;
                }
                Log("upgrade " + id + " " + installedVersion + " -> newer repo package");
            }
            lock (_sync)
            {
                if (!_installing.Add(id)) { res.Ok = false; res.Message = "插件正在安装中"; return res; }
            }
            try
            {
                string repoDir, indexError;
                Uri indexBase;
                List<ZwPluginEntry> index = LoadIndex(out repoDir, out indexBase, out indexError);
                if (index == null || index.Count == 0)
                {
                    res.Message = string.IsNullOrEmpty(indexError) ? "未找到插件索引" : indexError;
                    return res;
                }
                ZwPluginEntry entry = null;
                for (int i = 0; i < index.Count; i++)
                {
                    if (index[i] != null && string.Equals(SafeStr(index[i].id), id, StringComparison.OrdinalIgnoreCase)) { entry = index[i]; break; }
                }
                if (entry == null && repoDir == null)
                {
                    // 在线索引暂未收录但随包仓库有（例如离线新增插件），回退本地仓库安装
                    List<ZwPluginEntry> localList = ReadLocalIndexEntries();
                    for (int i = 0; i < localList.Count; i++)
                    {
                        if (localList[i] != null && string.Equals(SafeStr(localList[i].id), id, StringComparison.OrdinalIgnoreCase))
                        {
                            entry = localList[i];
                            repoDir = RepoDir;
                            indexBase = null;
                            break;
                        }
                    }
                }
                if (entry == null) { res.Message = "插件索引中没有 " + id; return res; }

                string err;
                bool ok = InstallEntry(entry, repoDir, indexBase, out err);
                res.Ok = ok;
                res.Version = SafeStr(entry.version);
                res.Message = ok ? ("已安装 " + SafeStr(entry.name) + " v" + SafeStr(entry.version)) : err;
                if (ok)
                {
                    Log("installed " + id + " v" + res.Version + " from " + (repoDir ?? "remote"));
                    ReloadInstalledCache();
                    if (!_batchUpgrade)
                    {
                        Action cb = _onPluginInstalled;
                        if (cb != null)
                        {
                            try { cb(); } catch (Exception ex) { Log("插件安装回调异常: " + ex.Message); }
                        }
                        else
                        {
                            TryLoadAndRegister(id);
                        }
                    }
                }
                return res;
            }
            catch (Exception ex)
            {
                res.Ok = false; res.Message = ex.Message;
                return res;
            }
            finally
            {
                lock (_sync) { _installing.Remove(id); }
            }
        }

        private string GetInstalledVersion(string id)
        {
            ZwPluginEntry e = GetInstalledManifest(id);
            return e == null ? "" : SafeStr(e.version);
        }

        private static bool IsNewerVersion(string candidate, string installed)
        {
            candidate = SafeStr(candidate).TrimStart('v', 'V');
            installed = SafeStr(installed).TrimStart('v', 'V');
            if (candidate.Length == 0) return false;
            if (installed.Length == 0) return true;
            Version cv, iv;
            if (Version.TryParse(candidate, out cv) && Version.TryParse(installed, out iv)) return cv > iv;
            return !string.Equals(candidate, installed, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>v18.38：仅当仓库索引版本比本机已装版本更新时才升级，避免远程不可用回退旧离线仓库时反向降级。</summary>
        private bool RepoHasNewerVersion(string id)
        {
            try
            {
                // 升级检查只读内存/磁盘缓存与随包仓库，绝不在启动线程上同步联网
                List<ZwPluginEntry> ridx = GetMarketEntriesForLookupNoNetwork();
                if (ridx == null) return false;
                string installed = GetInstalledVersion(id);
                for (int i = 0; i < ridx.Count; i++)
                {
                    if (ridx[i] != null && string.Equals(SafeStr(ridx[i].id), id, StringComparison.OrdinalIgnoreCase))
                    {
                        string rv = SafeStr(ridx[i].version);
                        return rv.Length > 0 && IsNewerVersion(rv, installed);
                    }
                }
            }
            catch { }
            return false;
        }

        private List<ZwPluginEntry> ReadLocalIndexEntries()
        {
            List<ZwPluginEntry> list = new List<ZwPluginEntry>();
            try
            {
                if (!File.Exists(LocalIndexPath)) return list;
                string json = File.ReadAllText(LocalIndexPath, Encoding.UTF8);
                ZwPluginIndex idx = NewSerializer().Deserialize<ZwPluginIndex>(json);
                if (idx != null && idx.plugins != null) list.AddRange(idx.plugins);
            }
            catch (Exception ex) { Log("读取随包插件索引失败: " + ex.Message); }
            return list;
        }

        private List<ZwPluginEntry> CombineMarketRepoEntries()
        {
            string rsrc; Uri rbase;
            List<ZwPluginEntry> remote = HaveRemoteMarketSnapshot(out rsrc, out rbase);
            List<ZwPluginEntry> local = ReadLocalIndexEntries();
            if (remote == null || remote.Count == 0) return local;
            List<ZwPluginEntry> merged = new List<ZwPluginEntry>(remote.Count + local.Count);
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < remote.Count; i++)
            {
                if (remote[i] == null) continue;
                string id = SafeStr(remote[i].id);
                if (id.Length == 0 || !seen.Add(id)) continue;
                merged.Add(remote[i]);
            }
            // 随包仓库兜底补充远程索引里暂时缺失的插件（例如离线刚新增、尚未同步的条目）
            for (int i = 0; i < local.Count; i++)
            {
                if (local[i] == null) continue;
                string id = SafeStr(local[i].id);
                if (id.Length == 0 || !seen.Add(id)) continue;
                merged.Add(local[i]);
            }
            return merged;
        }

        private List<ZwPluginEntry> GetMarketEntriesForLookupNoNetwork()
        {
            return CombineMarketRepoEntries();
        }

        /// <summary>读取索引：优先使用已同步的在线插件索引（缓存/内存，不在 UI 或启动链路阻塞联网），不可用时回退随包 plugins-repo。</summary>
        private List<ZwPluginEntry> LoadIndex(out string repoDir, out Uri baseUri, out string error)
        {
            repoDir = RepoDir;
            baseUri = null;
            error = "";
            string source;
            Uri remoteBase;
            List<ZwPluginEntry> remote = HaveRemoteMarketSnapshot(out source, out remoteBase);
            if (remote == null && SafeStr(RemoteIndexUrl).Length > 0)
            {
                // 显式配置了自定义远程索引时，首次安装允许同步拉取一次（保持旧行为）
                try { FetchRemoteMarketAndStore(); } catch { }
                remote = HaveRemoteMarketSnapshot(out source, out remoteBase);
            }
            if (remote != null && remote.Count > 0 && remoteBase != null)
            {
                repoDir = null;
                baseUri = remoteBase;
                return remote;
            }
            List<ZwPluginEntry> localList = ReadLocalIndexEntries();
            if (localList.Count > 0) return localList;
            if (!File.Exists(LocalIndexPath)) { error = "未找到插件仓库：" + LocalIndexPath; return null; }
            error = "插件索引格式无效";
            return null;
        }

        private static string DownloadString(string url, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "ZhangwaiHub/1.0.11";
            req.AllowAutoRedirect = true;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (StreamReader r = new StreamReader(s, Encoding.UTF8))
                return r.ReadToEnd();
        }

        /// <summary>
        /// 插件包下载：GitHub 地址先走国内加速镜像（gh-proxy.org / ghfast.top / gh-proxy.com）再回退直连；
        /// 每条线路下载后均检查错误页面与索引 SHA-256，失败自动切换下一条，镜像只作为传输通道。
        /// </summary>
        private static byte[] DownloadBytesWithMirrors(string url, int timeoutMs, long maxBytes, string expectedSha256)
        {
            List<GitHubDownloadCandidate> candidates = GitHubDownloadMirror.Expand(url);
            Exception last = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                GitHubDownloadCandidate cand = candidates[i];
                try
                {
                    byte[] data = DownloadBytes(cand.Url, timeoutMs, maxBytes);
                    if (GitHubDownloadMirror.LooksLikeErrorPage(data)) throw new InvalidOperationException("下载线路返回了错误页面");
                    if (!string.IsNullOrEmpty(expectedSha256)
                        && !string.Equals(Sha256Hex(data), expectedSha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("插件包 SHA-256 校验失败");
                    return data;
                }
                catch (Exception ex)
                {
                    last = ex;
                    try { Log("插件下载线路失败（" + cand.Label + " / " + cand.Host + "）: " + ex.Message); } catch { }
                }
            }
            if (last != null) throw last;
            throw new InvalidOperationException("插件缺少下载地址");
        }

        private static byte[] DownloadBytes(string url, int timeoutMs, long maxBytes)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "ZhangwaiHub/1.0.11";
            req.AllowAutoRedirect = true;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[81920];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    if (ms.Length + n > maxBytes) throw new InvalidOperationException("插件包超过大小限制");
                    ms.Write(buf, 0, n);
                }
                return ms.ToArray();
            }
        }

        private static string Sha256Hex(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(data);
                StringBuilder sb = new StringBuilder(h.Length * 2);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private bool InstallEntry(ZwPluginEntry entry, string repoDir, Uri indexBase, out string error)
        {
            error = "";
            string id = SafeStr(entry.id);
            if (id.Length == 0 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { error = "插件 id 无效"; return false; }
            if (entry.size > 0 && entry.size > 150L * 1024 * 1024) { error = "插件包过大"; return false; }
            string packageSpec = SafeStr(entry.url).Length > 0 ? SafeStr(entry.url) : SafeStr(entry.package);
            if (packageSpec.Length == 0 && repoDir != null) packageSpec = id + "-" + SafeStr(entry.version) + ".zip";
            if (packageSpec.Length == 0) { error = "插件缺少下载地址"; return false; }

            string expected = SafeStr(entry.sha256).ToLowerInvariant();
            byte[] data;
            try
            {
                Uri abs;
                if (Uri.TryCreate(packageSpec, UriKind.Absolute, out abs) && (abs.Scheme == Uri.UriSchemeHttp || abs.Scheme == Uri.UriSchemeHttps))
                {
                    data = DownloadBytesWithMirrors(abs.ToString(), 20000, 150L * 1024 * 1024, expected);
                }
                else if (repoDir != null)
                {
                    string local = Path.IsPathRooted(packageSpec) ? packageSpec : Path.Combine(repoDir, packageSpec.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(local)) { error = "插件包不存在：" + local; return false; }
                    data = File.ReadAllBytes(local);
                }
                else if (indexBase != null)
                {
                    Uri u = new Uri(indexBase, packageSpec);
                    data = DownloadBytesWithMirrors(u.ToString(), 20000, 150L * 1024 * 1024, expected);
                }
                else { error = "无法解析插件包地址"; return false; }
            }
            catch (Exception ex) { error = "下载插件失败：" + ex.Message; return false; }

            if (expected.Length > 0)
            {
                string actual = Sha256Hex(data);
                if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                {
                    error = "插件包 SHA-256 校验失败";
                    return false;
                }
            }

            Directory.CreateDirectory(PluginsDir);
            string cacheDir = Path.Combine(PluginsDir, ".cache");
            Directory.CreateDirectory(cacheDir);
            string zipPath = Path.Combine(cacheDir, id + "-" + Guid.NewGuid().ToString("N") + ".zip");
            string tmpDir = Path.Combine(PluginsDir, ".tmp-" + id + "-" + Guid.NewGuid().ToString("N"));
            string targetDir = GetPluginDir(id);
            string backupDir = targetDir + ".bak";
            try
            {
                File.WriteAllBytes(zipPath, data);
                Directory.CreateDirectory(tmpDir);
                ExtractZipSafe(zipPath, tmpDir);
                string root = tmpDir;
                if (!File.Exists(Path.Combine(root, "plugin.json")))
                {
                    string[] dirs = Directory.GetDirectories(tmpDir);
                    if (dirs.Length == 1 && File.Exists(Path.Combine(dirs[0], "plugin.json"))) root = dirs[0];
                }
                ZwPluginEntry manifest = ReadManifest(Path.Combine(root, "plugin.json"));
                if (manifest == null || !string.Equals(SafeStr(manifest.id), id, StringComparison.OrdinalIgnoreCase))
                {
                    error = "插件包内容与索引不匹配（plugin.json 缺失或 id 不一致）";
                    return false;
                }
                if (Directory.Exists(targetDir))
                {
                    try { if (Directory.Exists(backupDir)) Directory.Delete(backupDir, true); Directory.Move(targetDir, backupDir); } catch { }
                }
                try
                {
                    Directory.Move(root, targetDir);
                }
                catch
                {
                    if (Directory.Exists(backupDir) && !Directory.Exists(targetDir)) { try { Directory.Move(backupDir, targetDir); } catch { } }
                    throw;
                }
                try { if (Directory.Exists(backupDir)) Directory.Delete(backupDir, true); } catch { }
                return true;
            }
            catch (Exception ex)
            {
                error = "解压安装插件失败：" + ex.Message;
                return false;
            }
            finally
            {
                try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
                try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private static void ExtractZipSafe(string zipPath, string destDir)
        {
            string root = Path.GetFullPath(destDir);
            if (!root.EndsWith(Path.DirectorySeparatorChar.ToString())) root += Path.DirectorySeparatorChar;
            using (ZipArchive zip = ZipFile.OpenRead(zipPath))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string rel = entry.FullName.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                    if (string.IsNullOrEmpty(rel)) continue;
                    string full = Path.GetFullPath(Path.Combine(destDir, rel));
                    if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("插件包包含非法路径：" + entry.FullName);
                    if (rel.EndsWith(Path.DirectorySeparatorChar.ToString())) { Directory.CreateDirectory(full); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    entry.ExtractToFile(full, true);
                }
            }
        }

        /// <summary>加载全部已安装且带 DLL 的插件，并注册到设备页面注册表。</summary>
        public void LoadInstalledAndRegister()
        {
            if (_host == null) return;
            List<ZwPluginEntry> list = new List<ZwPluginEntry>();
            lock (_sync)
            {
                if (!_loaded) { _loaded = true; ReloadInstalledCache(); }
                list.AddRange(_installed.Values);
            }
            for (int i = 0; i < list.Count; i++)
            {
                string id = SafeStr(list[i].id);
                if (id.Length == 0 || string.IsNullOrEmpty(SafeStr(list[i].assembly))) continue;
                TryLoadAndRegister(id);
            }
        }

        /// <summary>
        /// v18.67：把插件 DLL（及同目录托管依赖）复制到临时运行目录，加载副本而不锁住插件安装目录。
        /// 旧副本（上次运行/上次加载遗留）在创建新副本前尽力清理，失败忽略。
        /// </summary>
        private string PreparePluginShadow(string id, string pluginDir, string mainDll)
        {
            try
            {
                string root = Path.Combine(Path.Combine(Path.GetTempPath(), "ZhangwaiHubPluginRuntime"), id);
                Directory.CreateDirectory(root);
                try
                {
                    string[] oldDirs = Directory.GetDirectories(root);
                    for (int i = 0; i < oldDirs.Length; i++)
                    {
                        try { Directory.Delete(oldDirs[i], true); } catch { }
                    }
                }
                catch { }
                string shadowDir = Path.Combine(root, Guid.NewGuid().ToString("N").Substring(0, 12));
                Directory.CreateDirectory(shadowDir);
                string[] files = Directory.GetFiles(pluginDir, "*.dll", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < files.Length; i++)
                {
                    try { File.Copy(files[i], Path.Combine(shadowDir, Path.GetFileName(files[i])), true); } catch { }
                }
                string copy = Path.Combine(shadowDir, Path.GetFileName(mainDll));
                return File.Exists(copy) ? copy : mainDll;
            }
            catch
            {
                return mainDll;
            }
        }

        private void TryLoadAndRegister(string id)
        {
            if (_host == null) return;
            lock (_sync)
            {
                if (_registered.Contains(id)) return;
            }
            ZwPluginEntry m = GetInstalledManifest(id);
            if (m == null || string.IsNullOrEmpty(SafeStr(m.assembly))) return;
            string dir = GetPluginDir(id);
            string dll = Path.Combine(dir, SafeStr(m.assembly).Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(dll)) { Log("插件 DLL 不存在: " + dll); return; }
            try
            {
                // v18.67：从插件目录复制到临时影子目录再加载，避免已加载 DLL 锁住 plugins\<id>，
                // 这样插件市场「删除」能立即清掉文件夹，同一会话重新安装也不会因文件占用而失败。
                string loadDll = PreparePluginShadow(id, dir, dll);
                Assembly asm = Assembly.LoadFrom(loadDll);
                Type type = null;
                if (!string.IsNullOrEmpty(SafeStr(m.entryType))) type = asm.GetType(SafeStr(m.entryType), false);
                if (type == null)
                {
                    foreach (Type t in asm.GetTypes())
                    {
                        if (t == null || t.IsAbstract || t.IsInterface) continue;
                        if (typeof(IZwDevicePlugin).IsAssignableFrom(t)) { type = t; break; }
                    }
                }
                if (type == null) { Log("插件未找到 IZwDevicePlugin 实现: " + id); return; }
                IZwDevicePlugin plugin = Activator.CreateInstance(type) as IZwDevicePlugin;
                if (plugin == null) { Log("插件入口创建失败: " + id); return; }
                if (!string.Equals(SafeStr(plugin.Id), id, StringComparison.OrdinalIgnoreCase))
                {
                    Log("插件 Id 不一致: 清单=" + id + " 入口=" + SafeStr(plugin.Id));
                    return;
                }
                plugin.Register(_host);
                lock (_sync) { _instances[id] = plugin; _registered.Add(id); }
                Log("loaded plugin " + id + " v" + SafeStr(plugin.Version));
            }
            catch (Exception ex)
            {
                Log("加载插件 " + id + " 失败: " + ex.Message);
            }
        }

        // ───────────────────────── v18.63：插件市场（列表 / 手动启动 / 删除） ─────────────────────────

        private void LoadSuppressed()
        {
            if (_suppressedLoaded) return;
            _suppressedLoaded = true;
            _suppressed.Clear();
            try
            {
                if (!File.Exists(SuppressedPath)) return;
                string[] lines = File.ReadAllLines(SuppressedPath, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string id = SafeStr(lines[i]);
                    if (id.Length > 0) _suppressed.Add(id);
                }
            }
            catch (Exception ex) { Log("读取插件删除记录失败: " + ex.Message); }
            // v18.66：旧 jbl-flip6 的删除抑制同步到新品牌插件 jbl-portable，避免用户删除过的 JBL 插件被自动装回
            if (_suppressed.Contains(LegacyJblPluginId) && _suppressed.Add(JblPortablePluginId)) SaveSuppressed();
        }

        private void SaveSuppressed()
        {
            try
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                if (_suppressed.Count == 0)
                {
                    if (File.Exists(SuppressedPath)) File.Delete(SuppressedPath);
                    return;
                }
                List<string> list = new List<string>(_suppressed);
                list.Sort(StringComparer.OrdinalIgnoreCase);
                File.WriteAllLines(SuppressedPath, list.ToArray(), new UTF8Encoding(false));
            }
            catch (Exception ex) { Log("保存插件删除记录失败: " + ex.Message); }
        }

        public bool IsSuppressed(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            lock (_sync)
            {
                LoadSuppressed();
                return _suppressed.Contains(id.Trim());
            }
        }

        private void Suppress(string id)
        {
            lock (_sync)
            {
                LoadSuppressed();
                if (_suppressed.Add(id)) SaveSuppressed();
            }
        }

        private void Unsuppress(string id)
        {
            lock (_sync)
            {
                LoadSuppressed();
                if (_suppressed.Remove(id)) SaveSuppressed();
            }
        }

        private static void AddPendingRemoval(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir)) return;
                Directory.CreateDirectory(AppPaths.DataDir);
                string full = Path.GetFullPath(dir);
                List<string> lines = new List<string>();
                if (File.Exists(PendingRemovePath))
                {
                    string[] old = File.ReadAllLines(PendingRemovePath, Encoding.UTF8);
                    for (int i = 0; i < old.Length; i++)
                    {
                        string s = SafeStr(old[i]);
                        if (s.Length > 0) lines.Add(s);
                    }
                }
                bool exists = false;
                for (int i = 0; i < lines.Count; i++)
                    if (string.Equals(lines[i], full, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                if (!exists) lines.Add(full);
                File.WriteAllLines(PendingRemovePath, lines.ToArray(), new UTF8Encoding(false));
            }
            catch (Exception ex) { Log("记录待清理插件目录失败: " + ex.Message); }
        }

        private static void CleanupPendingRemovals()
        {
            try
            {
                if (!File.Exists(PendingRemovePath)) return;
                string[] lines = File.ReadAllLines(PendingRemovePath, Encoding.UTF8);
                List<string> remain = new List<string>();
                for (int i = 0; i < lines.Length; i++)
                {
                    string dir = SafeStr(lines[i]);
                    if (dir.Length == 0) continue;
                    try
                    {
                        if (Directory.Exists(dir)) Directory.Delete(dir, true);
                        Log("cleaned pending plugin dir: " + dir);
                    }
                    catch (Exception ex)
                    {
                        Log("清理待删除插件目录失败: " + dir + " - " + ex.Message);
                        remain.Add(dir);
                    }
                }
                if (remain.Count == 0) File.Delete(PendingRemovePath);
                else File.WriteAllLines(PendingRemovePath, remain.ToArray(), new UTF8Encoding(false));
            }
            catch (Exception ex) { Log("清理待删除插件列表失败: " + ex.Message); }
        }

        private static ZwPluginEntry MergeMarketEntry(string id, ZwPluginEntry repo, ZwPluginEntry inst)
        {
            ZwPluginEntry e = new ZwPluginEntry();
            e.id = id;
            e.name = inst != null && SafeStr(inst.name).Length > 0 ? SafeStr(inst.name) : (repo != null ? SafeStr(repo.name) : id);
            e.version = inst != null && SafeStr(inst.version).Length > 0 ? SafeStr(inst.version) : (repo != null ? SafeStr(repo.version) : "");
            e.vendor = repo != null && SafeStr(repo.vendor).Length > 0 ? SafeStr(repo.vendor) : (inst != null ? SafeStr(inst.vendor) : "");
            e.description = repo != null && SafeStr(repo.description).Length > 0 ? SafeStr(repo.description) : (inst != null ? SafeStr(inst.description) : "");
            e.devices = repo != null && repo.devices != null && repo.devices.Length > 0 ? repo.devices : (inst != null ? inst.devices : null);
            e.keywords = repo != null && repo.keywords != null && repo.keywords.Length > 0 ? repo.keywords : (inst != null ? inst.keywords : null);
            e.package = repo != null ? SafeStr(repo.package) : "";
            e.url = repo != null ? SafeStr(repo.url) : "";
            e.sha256 = repo != null ? SafeStr(repo.sha256) : "";
            e.size = repo != null ? repo.size : 0;
            e.assembly = inst != null && SafeStr(inst.assembly).Length > 0 ? SafeStr(inst.assembly) : (repo != null ? SafeStr(repo.assembly) : "");
            e.entryType = inst != null && SafeStr(inst.entryType).Length > 0 ? SafeStr(inst.entryType) : (repo != null ? SafeStr(repo.entryType) : "");
            e.entryExe = inst != null && SafeStr(inst.entryExe).Length > 0 ? SafeStr(inst.entryExe) : (repo != null ? SafeStr(repo.entryExe) : "");
            e.dependencies = repo != null && repo.dependencies != null && repo.dependencies.Length > 0
                ? repo.dependencies
                : (inst != null ? inst.dependencies : null);
            return e;
        }

        /// <summary>v18.63：插件市场列表（在线索引 + 随包仓库索引 + 已安装插件），已安装的排在前面；后台刷新，不阻塞界面。</summary>
        public List<ZwPluginEntry> ListMarketEntries()
        {
            RefreshMarketIndexAsync(false);
            List<ZwPluginEntry> repoList = new List<ZwPluginEntry>();
            Dictionary<string, ZwPluginEntry> repoById = new Dictionary<string, ZwPluginEntry>(StringComparer.OrdinalIgnoreCase);
            try
            {
                List<ZwPluginEntry> combined = CombineMarketRepoEntries();
                for (int i = 0; i < combined.Count; i++)
                {
                    ZwPluginEntry e = combined[i];
                    if (e == null) continue;
                    string id = SafeStr(e.id);
                    if (id.Length == 0 || repoById.ContainsKey(id)) continue;
                    repoById[id] = e;
                    repoList.Add(e);
                }
            }
            catch (Exception ex) { Log("读取插件市场索引失败: " + ex.Message); }

            Dictionary<string, ZwPluginEntry> installed = new Dictionary<string, ZwPluginEntry>(StringComparer.OrdinalIgnoreCase);
            lock (_sync)
            {
                if (!_loaded)
                {
                    _loaded = true;
                    CleanupPendingRemovals();
                    LoadSuppressed();
                    TryMigrateLegacyAppleEngine();
                    TryMigrateLegacyJblPlugin();
                    ReloadInstalledCache();
                }
                foreach (KeyValuePair<string, ZwPluginEntry> kv in _installed) installed[kv.Key] = kv.Value;
            }

            List<ZwPluginEntry> installedRows = new List<ZwPluginEntry>();
            List<ZwPluginEntry> otherRows = new List<ZwPluginEntry>();
            for (int i = 0; i < repoList.Count; i++)
            {
                string id = SafeStr(repoList[i].id);
                ZwPluginEntry inst;
                installed.TryGetValue(id, out inst);
                ZwPluginEntry merged = MergeMarketEntry(id, repoList[i], inst);
                if (inst != null) installedRows.Add(merged); else otherRows.Add(merged);
                installed.Remove(id);
            }
            foreach (KeyValuePair<string, ZwPluginEntry> kv in installed)
                installedRows.Add(MergeMarketEntry(kv.Key, null, kv.Value));

            List<ZwPluginEntry> result = new List<ZwPluginEntry>(installedRows.Count + otherRows.Count);
            result.AddRange(installedRows);
            result.AddRange(otherRows);
            return result;
        }

        /// <summary>v18.63：插件是否正在运行（带 DLL 的插件已加载注册；引擎插件进程存在）。</summary>
        public bool IsPluginRunning(string id)
        {
            id = SafeStr(id);
            if (id.Length == 0 || !IsInstalled(id)) return false;
            ZwPluginEntry m = GetInstalledManifest(id);
            if (m == null) return false;
            if (!string.IsNullOrEmpty(SafeStr(m.assembly)))
            {
                lock (_sync) { return _registered.Contains(id); }
            }
            string exe = SafeStr(m.entryExe);
            if (exe.Length == 0) exe = "zw-airpods-engine.exe";
            try
            {
                string procName = Path.GetFileNameWithoutExtension(exe);
                return Process.GetProcessesByName(procName).Length > 0;
            }
            catch { return false; }
        }

        /// <summary>v18.67：停止并移除一个已加载插件实例，清理其后台线程与设备卡片。</summary>
        private void StopPluginInstance(string id)
        {
            IZwDevicePlugin inst = null;
            lock (_sync)
            {
                if (_instances.TryGetValue(id, out inst)) _instances.Remove(id);
            }
            if (inst != null)
            {
                try
                {
                    IDisposable d = inst as IDisposable;
                    if (d != null) d.Dispose();
                }
                catch (Exception ex) { Log("停止插件 " + id + " 异常: " + ex.Message); }
            }
            try
            {
                if (_host != null && _host.Devices != null && _host.Devices.RemoveByOwner != null)
                    _host.Devices.RemoveByOwner(id);
            }
            catch { }
        }

        /// <summary>v18.67：程序退出时停止所有已加载插件（不弹 UI）。</summary>
        public void Shutdown()
        {
            List<IZwDevicePlugin> list = new List<IZwDevicePlugin>();
            lock (_sync)
            {
                list.AddRange(_instances.Values);
                _instances.Clear();
                _registered.Clear();
            }
            for (int i = 0; i < list.Count; i++)
            {
                try
                {
                    IDisposable d = list[i] as IDisposable;
                    if (d != null) d.Dispose();
                }
                catch { }
            }
        }

        /// <summary>v18.67：通知已加载插件主程序发生了设备变化（如蓝牙重连），插件可尽快重新探测。</summary>
        public void NotifyDeviceRefresh()
        {
            List<IZwDevicePlugin> list = new List<IZwDevicePlugin>();
            lock (_sync) { list.AddRange(_instances.Values); }
            for (int i = 0; i < list.Count; i++)
            {
                try
                {
                    IZwDeviceRefreshListener l = list[i] as IZwDeviceRefreshListener;
                    if (l != null) l.OnDeviceRefresh();
                }
                catch { }
            }
        }

        /// <summary>
        /// v18.63：插件市场「启动」按钮。带 DLL 的插件重新加载并注册设备设置页；
        /// 引擎型插件（如 apple-airpods）只确认插件完整并提示在设备设置页确认后启动，不自动接管蓝牙。
        /// </summary>
        public bool Activate(string id, out string message)
        {
            message = "";
            id = SafeStr(id);
            if (id.Length == 0) { message = "缺少插件 id"; return false; }
            if (!IsInstalled(id)) { message = "插件尚未安装"; return false; }
            ZwPluginEntry m = GetInstalledManifest(id);
            if (m == null) { message = "插件清单不存在或已损坏"; return false; }

            string asm = SafeStr(m.assembly);
            if (asm.Length > 0)
            {
                bool already;
                lock (_sync) { already = _registered.Contains(id); }
                if (!already) TryLoadAndRegister(id);
                bool now;
                lock (_sync) { now = _registered.Contains(id); }
                if (!now)
                {
                    message = "启动失败：插件加载异常，详见运行日志";
                    Log("manual activate failed: " + id);
                    return false;
                }
                try { if (_host != null && _host.RequestRefresh != null) _host.RequestRefresh(); } catch { }
                message = already ? "已在运行，设备设置页已注册" : "已启动，设备设置页已注册";
                Log("manual activate " + id + ": " + message);
                return true;
            }

            string exe = SafeStr(m.entryExe);
            if (exe.Length == 0) exe = "zw-airpods-engine.exe";
            string exePath = Path.Combine(GetPluginDir(id), exe.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(exePath))
            {
                message = "插件文件不完整，缺少 " + exe;
                return false;
            }
            bool running = false;
            try { running = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exePath)).Length > 0; } catch { }
            message = running
                ? "控制引擎正在运行"
                : "插件已启用；控制引擎在对应设备设置页确认后启动，不自动接管蓝牙";
            Log("manual activate " + id + ": " + message);
            return true;
        }

        /// <summary>
        /// v18.63：删除已安装插件（移除清单与本地文件、注销设备设置页、记录手动删除抑制自动重装）。
        /// 被进程占用的文件（如已加载的 DLL）会在下次启动时自动清理。
        /// </summary>
        public bool Uninstall(string id, out string message)
        {
            message = "";
            id = SafeStr(id);
            if (id.Length == 0 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { message = "插件 id 无效"; return false; }
            lock (_sync)
            {
                if (_installing.Contains(id)) { message = "插件正在安装，请稍后再试"; return false; }
            }
            ZwPluginEntry m = GetInstalledManifest(id);
            if (m != null && string.IsNullOrEmpty(SafeStr(m.assembly)))
            {
                string exe = SafeStr(m.entryExe);
                if (exe.Length == 0) exe = "zw-airpods-engine.exe";
                try
                {
                    if (Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).Length > 0)
                    {
                        message = "控制引擎正在运行，请先在设备设置页停止控制后再删除";
                        return false;
                    }
                }
                catch { }
            }

            string dir = GetPluginDir(id);
            string manifest = Path.Combine(dir, "plugin.json");
            lock (_sync)
            {
                _installed.Remove(id);
                _registered.Remove(id);
            }
            // v18.67：先停止插件自身线程并清理它发布的设备卡片，再删除本地文件
            StopPluginInstance(id);
            try { if (_host != null && _host.Pages != null) _host.Pages.Unregister(id); } catch { }
            bool fullyDeleted = true;
            if (Directory.Exists(dir))
            {
                try { if (File.Exists(manifest)) File.Delete(manifest); } catch { }
                if (Directory.Exists(dir))
                {
                    try { Directory.Delete(dir, true); }
                    catch (Exception ex)
                    {
                        fullyDeleted = false;
                        Log("uninstall " + id + " partial: " + ex.Message);
                    }
                }
            }
            if (!Directory.Exists(dir)) fullyDeleted = true;
            if (!fullyDeleted) AddPendingRemoval(dir);
            Suppress(id);
            try
            {
                if (_host != null)
                {
                    if (_host.PluginRemoved != null) _host.PluginRemoved(id);
                    else if (_host.RequestRefresh != null) _host.RequestRefresh();
                }
            }
            catch { }
            Log("uninstalled plugin " + id + (fullyDeleted ? "" : " (cleanup pending next start)"));
            message = fullyDeleted
                ? "已删除插件及本地文件"
                : "插件已移除，占用中的文件将在重启掌外后自动清理";
            return true;
        }

        /// <summary>当前已安装插件摘要（用于自检 / 设置页显示）。</summary>
        public string InstalledSummary()
        {
            List<string> parts = new List<string>();
            lock (_sync)
            {
                foreach (KeyValuePair<string, ZwPluginEntry> kv in _installed)
                    parts.Add(kv.Key + " v" + SafeStr(kv.Value.version));
            }
            parts.Sort(StringComparer.OrdinalIgnoreCase);
            return string.Join(", ", parts.ToArray());
        }

        // 旧版发行包无条件预装过的 7 个插件；升级到按设备按需安装后，首次刷新设备时清理“当前未匹配设备且未被用户手动保留”的旧预装目录。
        private static readonly string[] LegacyBundledPluginIds = new string[]
        {
            AppleAirPodsPluginId, JblPortablePluginId, "xiaodu-brand", "oppo-brand", "hecate-brand", "xiaomi-brand", "gamepad-hub"
        };

        /// <summary>
        /// v1.0.11：把旧版随包预装的插件迁移为按设备按需安装。
        /// 只执行一次（标记文件 plugins-on-demand-v1.migrated）：当前设备匹配到的插件保留；其余旧预装插件移除，
        /// 但不写入删除抑制（原本被用户删除过的保留抑制），后续设备接入时仍会自动安装。
        /// </summary>
        public void CleanupLegacyPreinstalledPlugins(IEnumerable<string> keepIds)
        {
            try
            {
                string marker = Path.Combine(AppPaths.DataDir, "plugins-on-demand-v1.migrated");
                if (File.Exists(marker)) return;
                HashSet<string> keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (keepIds != null)
                {
                    foreach (string raw in keepIds)
                    {
                        string id = SafeStr(raw);
                        if (id.Length > 0) keep.Add(id);
                    }
                }
                for (int i = 0; i < LegacyBundledPluginIds.Length; i++)
                {
                    string id = LegacyBundledPluginIds[i];
                    string dir = GetPluginDir(id);
                    if (!Directory.Exists(dir)) continue;
                    bool wasSuppressed = IsSuppressed(id);
                    if (keep.Contains(id) && !wasSuppressed) continue;
                    string msg = "";
                    bool removed = Uninstall(id, out msg);
                    Log("on-demand migration: legacy preinstalled plugin " + id + " -> " + (removed ? "removed" : "kept") + " (" + msg + ")");
                    // 只有原本未被用户删除的插件才解除自动安装抑制，这样以后连接对应设备仍能按需装回
                    if (removed && !wasSuppressed) Unsuppress(id);
                }
                Directory.CreateDirectory(AppPaths.DataDir);
                File.WriteAllText(marker, DateTime.UtcNow.ToString("o"), new UTF8Encoding(false));
            }
            catch (Exception ex) { Log("on-demand migration failed: " + ex.Message); }
        }
    }
}
