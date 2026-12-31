using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    public sealed class AppConfig
    {
        public int Threshold = 5;
        public bool AutoStart = false;
        // v18.30：是否已尝试把旧 HKCU Run 自启升级为最高权限登录计划任务（只提示一次 UAC，避免每次启动都弹）
        public bool AutoStartTaskTried = false;
        public bool HideOnAutoStart = true;
        public bool ShowStrip = true;
        // v18.44.5：任务栏电量条文字/图标配色——auto=自动跟随任务栏明暗，light/dark=强制浅/深色，custom=自定义颜色
        public string StripColorMode = "auto";
        public string StripColorHex = "#FFFFFFFF";
        public bool ConnectPopup = true;
        // v18.45：任务栏电量条左侧是否显示实时歌词/播放状态（关闭后停止媒体会话与桌面歌词轮询）
        public bool ShowTaskbarMedia = true;
        public int PollSeconds = 10;
        // v18.3：任务栏耳机电量显示方式——case=耳机在盒内时只显示充电盒电量，all=同时显示左右耳 + 充电盒电量
        public string HeadsetStripMode = "case";
        // 外观：主题色 key（blue/green/purple/pink/orange/graphite）与 data 目录下的背景图文件名
        public string Theme = "blue";
        public string BackgroundFile = "";
        // v17：偏好设置折叠状态、任务栏电量条隐藏的设备 key、用户移除的设备 key（重新连接后恢复）、驱动检查记录
        public bool PrefsCollapsed = false;
        public List<string> StripHiddenDevices = new List<string>();
        public List<string> RemovedDeviceKeys = new List<string>();
        // 被用户移除的设备显示名，用于判断当前 Windows 音频输出是否属于已移除设备（避免状态栏仍显示其输出文字）
        public List<string> RemovedDeviceNames = new List<string>();
        public string LastDriverCheckUtc = "";
        public string LastDriverCheckStatus = "";
        public string DriverLatestVersion = "";
        public string DriverReleaseUrl = "";
        // v18.22：状态栏/主界面显示设备数量上限（0=全部）、优先设备类型与指定优先设备
        public int StripMaxDevices = 0;
        public int MainMaxDevices = 0;
        public string PriorityDeviceKind = "auto";
        public string PriorityDeviceKey = "";
        // v18.31：可选远程插件索引地址（为空时使用随包的 plugins-repo 离线仓库）
        public string PluginIndexUrl = "";
        // v18.44：任务栏透明度（自研内嵌引擎）配置——总开关、隐藏边框、各桌面状态的模式与颜色
        public TaskbarTransparencyConfig TaskbarTransparency = new TaskbarTransparencyConfig();
        // v18.46：任务栏歌词配置（内嵌 / 沉浸 / Dock / 悬浮及悬浮三样式）
        public TaskbarLyricsConfig TaskbarLyrics = new TaskbarLyricsConfig();
        // v18.62：缓存与垃圾自动清理（启动时与每 6 小时维护：截断过大日志、清理过期歌词封面缓存与临时文件）
        public bool AutoCleanCache = true;
        public string LastCleanUtc = "";
        public long LastCleanFreedBytes = 0;
        // 掌外内置在线更新：自动更新开关、最近检查时间、下载计数缓存与已提示版本
        public bool AutoUpdate = true;
        public string LastAppUpdateCheckUtc = "";
        public long AppUpdateTotalDownloads = 0;
        public long AppUpdateLatestDownloads = 0;
        public string AppUpdateStatsVersion = "";
        public string LastAppUpdateNotified = "";
    }

    public sealed class ConnectionNotice
    {
        public string Key = "";
        public string Title = "设备已连接";
        public string Message = "";
        public DeviceKind Kind = DeviceKind.Other;
        public bool IsUpdate;
    }

    public sealed class DeviceState
    {
        public string Key;
        public string Name;
        public string Via;
        public string Note;
        public string Source;
        public string VidPid;
        public OnlineLookupResult Online;
        public DeviceProfile Profile;
        public DeviceKind Kind;
        public bool HasPercent;
        public int Percent;
        public bool Charging;
        // v18.19：粗档位广播没有硬件充电位，由近期电量连续上升推断出的“充电中”，仅作提示
        public bool ChargingInferred;
        public bool Coarse;
        public string CoarseRange;
        // v18.3：耳机分项电量（左耳/右耳/充电盒），供主界面、设备资料与任务栏显示
        public bool HasParts;
        public int LeftPercent = -1;
        public int RightPercent = -1;
        public int CasePercent = -1;
        public bool LeftCharging;
        public bool RightCharging;
        public bool CaseCharging;
        public bool HeadsetInCase;
        // v18.21：左右耳各自的盒内状态（来自 Apple BLE 广播，供 AirPods 设置页实时显示「已取出 / 单耳在盒内」）
        public bool LeftInCase;
        public bool RightInCase;
        // v18.3.1：记录当前卡片所采纳的 Apple 广播地址与平滑信号强度，防止邻居耳机覆盖本机设备
        public ulong AppleBleAddress;
        public double AppleBleAvgRssi;
        // v18.27：按经典蓝牙注册表识别出的 Apple 硬件 PID（如 0x2014 Lightning / 0x2024 USB-C），改名后也能正确识别
        public int ApplePid;
        public bool Live;
        public bool Connected;
        public bool IsExtra;
        // v18.67：插件提供的品牌图标标识（如 "xiaodu:Screen"），主程序图标绘制按标识选择对应造型
        public string PluginIcon;
        public DateTime UpdatedUtc;
        // v18.12：上一次成功获取的电量（历史），当前读不到实时电量时在卡片上以「上次 xx% · 非最新」展示
        public bool HasHistory;
        public int HistoryPercent = -1;
        public DateTime HistoryUtc;

        /// <summary>v18.19：是否存在可展示的“上一次成功获取”电量（全局统一判定，供卡片/任务栏/提示/菜单共用）。</summary>
        public bool HasHistoryValue
        {
            get
            {
                return HasHistory && HistoryPercent >= 0 && HistoryPercent <= 100
                    && HistoryUtc > new DateTime(2020, 1, 1);
            }
        }

        /// <summary>v18.19：当前电量读数是否为非实时/非最新（连接中但已休眠、断连或走缓存）。</summary>
        public bool IsStaleReading
        {
            get { return HasPercent && (!Live || !Connected); }
        }

        public void RememberCurrentAsHistory()
        {
            if (!HasPercent || Percent < 0 || Percent > 100) return;
            if (UpdatedUtc <= new DateTime(2020, 1, 1)) return;
            if (HasHistory && HistoryPercent == Percent && HistoryUtc == UpdatedUtc) return;
            HasHistory = true;
            HistoryPercent = Percent;
            HistoryUtc = UpdatedUtc;
        }

        public DeviceState Clone()
        {
            DeviceState c = new DeviceState();
            c.Key = Key; c.Name = Name; c.Via = Via; c.Note = Note; c.Source = Source;
            c.VidPid = VidPid; c.Online = Online; c.Profile = Profile;
            c.Kind = Kind; c.HasPercent = HasPercent; c.Percent = Percent; c.Charging = Charging; c.ChargingInferred = ChargingInferred;
            c.Coarse = Coarse; c.CoarseRange = CoarseRange;
            c.HasParts = HasParts; c.LeftPercent = LeftPercent; c.RightPercent = RightPercent; c.CasePercent = CasePercent;
            c.LeftCharging = LeftCharging; c.RightCharging = RightCharging; c.CaseCharging = CaseCharging; c.HeadsetInCase = HeadsetInCase;
            c.LeftInCase = LeftInCase; c.RightInCase = RightInCase;
            c.AppleBleAddress = AppleBleAddress; c.AppleBleAvgRssi = AppleBleAvgRssi; c.ApplePid = ApplePid;
            c.Live = Live; c.Connected = Connected; c.IsExtra = IsExtra; c.PluginIcon = PluginIcon; c.UpdatedUtc = UpdatedUtc;
            c.HasHistory = HasHistory; c.HistoryPercent = HistoryPercent; c.HistoryUtc = HistoryUtc;
            if (HasPercent && Percent >= 0 && UpdatedUtc > new DateTime(2020, 1, 1))
            {
                // 保证离开页面/写入缓存前，历史电量始终记录最新一次成功读数
                if (!c.HasHistory || c.HistoryUtc < c.UpdatedUtc) { c.HasHistory = true; c.HistoryPercent = c.Percent; c.HistoryUtc = c.UpdatedUtc; }
            }
            return c;
        }
    }

    public static class AppPaths
    {
        public static readonly string ExeDir = AppDomain.CurrentDomain.BaseDirectory;
        // v1.0.9：单文件 exe 模式首次运行会把内嵌运行时资源解压到 exe 目录（不可写时退回用户目录），
        // 随包资源（CompatEngine / plugins / plugins-repo / 索引）统一从 AssetDir 读取；完整包模式下即 ExeDir。
        public static string AssetDir = ExeDir;
        public static readonly string DataDir = ResolveDataDir();

        private static string ResolveDataDir()
        {
            try
            {
                string local = Path.Combine(ExeDir, "data");
                Directory.CreateDirectory(local);
                return local;
            }
            catch
            {
                string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PeripheralBattery");
                try { Directory.CreateDirectory(appData); } catch { }
                return appData;
            }
        }

        public static string ConfigPath { get { return Path.Combine(DataDir, "config.json"); } }
        public static string CachePath { get { return Path.Combine(DataDir, "cache.json"); } }
        public static string LogPath { get { return Path.Combine(DataDir, "poll.log"); } }
        public static string ModelIndexCachePath { get { return Path.Combine(DataDir, "letmedrive-index.txt"); } }
        public static string ModelIndexSeedPath { get { return Path.Combine(AssetDir, "letmedrive-index.txt"); } }
        public static string HubExePath { get { return Path.Combine(Path.Combine(AssetDir, "CompatEngine"), "WirelessBattery.exe"); } }
        public static string HeadsetControlExePath { get { return Path.Combine(Path.Combine(AssetDir, "CompatEngine"), "headsetcontrol.exe"); } }
        public static string CompatIndexSeedPath { get { return Path.Combine(AssetDir, "compat-index-seed.txt"); } }
    }

    public sealed class AppState
    {
        private readonly object _lock = new object();
        private readonly Dictionary<string, DeviceState> _map = new Dictionary<string, DeviceState>();
        private readonly Dictionary<string, DateTime> _lastAlert = new Dictionary<string, DateTime>();
        private readonly Dictionary<string, DateTime> _lastLiveUtc = new Dictionary<string, DateTime>();
        // v18.19：JBL 粗档位音响的充电趋势推断状态（仅内存，不落盘）
        private readonly Dictionary<string, JblChargeTrend> _jblChargeTrends = new Dictionary<string, JblChargeTrend>();
        private readonly HashSet<string> _pairedAudioKeys = new HashSet<string>();
        private readonly HashSet<string> _removedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _removedConnectedGuard = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _winBtRemovedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _profileEnsureBusy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // v18.68：统一设备自动适配的节流表（key|name|kind -> 上次触发时间），避免每次状态刷新都重复联网
        private readonly Dictionary<string, DateTime> _adaptationAttemptUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        // v18.68.1：被特殊处理、不会生成普通卡片的设备（如小度音箱只走局域网插件）也要留下名称线索，
        // 让「此前从未连接过、插件尚未安装」的新设备也能触发插件自动安装与启动，而不是被静默跳过。
        private readonly Dictionary<string, DeviceState> _pluginDiscoveryHints = new Dictionary<string, DeviceState>(StringComparer.OrdinalIgnoreCase);
        // v18.67：插件发布的设备卡片归属（pluginId），用于插件卸载/停用时统一清理
        private readonly Dictionary<string, string> _pluginDeviceOwners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private string _activeNoticeKey = "";
        private readonly ManualResetEvent _stop = new ManualResetEvent(false);
        private readonly ManualResetEvent _refresh = new ManualResetEvent(false);
        private readonly WaitHandle[] _waitHandles;
        // v18.68.9：设备连接弹窗提速——每个 HID 轮询线程独立唤醒句柄，设备变化/空闲后恢复输入时立即重查。
        private readonly AutoResetEvent _wakeKeyboard = new AutoResetEvent(false);
        private readonly AutoResetEvent _wakeMouse = new AutoResetEvent(false);
        private readonly AutoResetEvent _wakeCompx = new AutoResetEvent(false);
        private readonly AutoResetEvent _wakeGt = new AutoResetEvent(false);
        // v1.0.1：通用 USB / 2.4G 接收器耳机（USB 音频设备）发现线程的即时唤醒句柄
        private readonly AutoResetEvent _wakeUsbAudio = new AutoResetEvent(false);
        // v1.0.2：通用外接设备（USB / 2.4G 接收器 / HID 等 PnP 外设）发现线程的即时唤醒句柄
        private readonly AutoResetEvent _wakeExternal = new AutoResetEvent(false);
        // v18.69.0：蓝牙连接/设备变化时立即刷新 Windows 蓝牙电量与 JBL 电量，不再干等 5~6 秒轮询周期
        private readonly AutoResetEvent _wakeWinBtBattery = new AutoResetEvent(false);
        private readonly AutoResetEvent _wakeJblBattery = new AutoResetEvent(false);
        private readonly AutoResetEvent _wakeHsc = new AutoResetEvent(false);
        private readonly Dictionary<string, DateTime> _hscAttemptUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private bool _hscVersionLogged;
        private long _lastDeviceChangePulseTicks;
        private long _lastInputWakeTicks;
        private long _fastPollUntilTicks;
        private bool _inputWasIdle;
        private int _deviceSettleScheduled;
        private int _deviceSettleReschedule;
        private int _inputResumeBurstScheduled;
        private int _batteryKickScheduled;
        private Thread _keyboardThread;
        private Thread _mouseThread;
        private Thread _compxThread;
        private Thread _gtThread;
        private Thread _hubThread;
        private Thread _hscThread;
        private Thread _winBtThread;
        private Thread _jblThread;
        private Thread _usbAudioThread;
        private Thread _externalThread;
        private volatile bool _jblForceRefresh;
        private sealed class JblAdvTarget { public string Key; public string Name; public JblSpeakerModel Model; }
        private readonly Dictionary<ulong, JblAdvTarget> _jblAdvTargets = new Dictionary<ulong, JblAdvTarget>();
        private readonly HashSet<string> _winBtOwnedKeys = new HashSet<string>();
        private readonly Dictionary<string, DateTime> _winBtLastSeen = new Dictionary<string, DateTime>();
        // v18.38.3：已连接的华为 FreeBuds 上次 SPP 电量查询时间，避免启动基线与连接事件重复查询
        private readonly Dictionary<string, DateTime> _budsQueryUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        // v18.38.4：控制页打开期间由设置页独占 SPP 连接，后台电量查询让路，避免两条 RFCOMM 抢占导致 no reply
        private readonly HashSet<string> _budsControlKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private long _cd26BtLastSeenTicks;
        private bool _cd26BtShown;
        private string _winBtSig = "";
        private string _winBtRawSig = "";
        private string _compxModelCode = "";
        private string _compxModelName = "";
        private int _compxIdentifySilent = 0;
        private GtDemoSession _demoGt;
        private EweadnDemoSession _demoEweadn;
        public static volatile bool GtUiBusy;
        public static volatile bool EweadnUiBusy;
        private const string CompxKey = "compx:kbd";
        private const string HuaweiGtKey = "huawei:gt";
        private const string HuaweiMcuPenKey = "huawei:mcu:pen";
        private const string HuaweiMcuKbdKey = "huawei:mcu:kbd";
        private HuaweiMcuClient _huaweiMcu;
        private bool _started;
        private DateTime _lastCacheSave = DateTime.MinValue;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        public AppConfig Config;
        public string LastHubSummary = "尚未刷新";

        public event Action Changed;
        public event Action<ConnectionNotice> ConnectionNotice;

        public AppState()
        {
            _waitHandles = new WaitHandle[] { _stop, _refresh };
            Config = LoadConfig();
            if (Config.TaskbarTransparency == null) Config.TaskbarTransparency = new TaskbarTransparencyConfig();
            Config.TaskbarTransparency.EnsureDefaults();
            if (Config.TaskbarLyrics == null) Config.TaskbarLyrics = new TaskbarLyricsConfig();
            Config.TaskbarLyrics.EnsureDefaults();
            if (Config.RemovedDeviceKeys != null)
                for (int i = 0; i < Config.RemovedDeviceKeys.Count; i++)
                    if (!string.IsNullOrEmpty(Config.RemovedDeviceKeys[i])) _removedKeys.Add(Config.RemovedDeviceKeys[i]);
            // 不在启动时预置任何设备卡片：前行者 X87、华为 CD26 SE 等内置 2.4G / 蓝牙设备
            // 只有在实际检测到接收器或真实蓝牙连接后才动态建档，避免在未连接这些设备的电脑上出现幽灵卡片。
            try { OnlineDriverIndex.Shared.Load(); } catch { }
            try { DeviceProfileStore.Shared.WarmUp(); } catch { }
            LoadCache();
        }

        /// <summary>实际检测到前行者 X87 2.4G 接收器时动态创建内置卡片。</summary>
        private bool EnsureEweadnX87Locked()
        {
            lock (_lock)
            {
                if (_map.ContainsKey("eweadn:x87")) return true;
                if (_removedKeys.Contains("eweadn:x87")) return false;
                DeviceState d = new DeviceState();
                d.Key = "eweadn:x87"; d.Name = "前行者 X87 键盘"; d.Kind = DeviceKind.Keyboard;
                d.Via = "2.4G 接收器"; d.Source = "内置 EWEADN / Sonix 驱动";
                d.VidPid = "0C45:FEFE"; d.IsExtra = false; d.Note = "等待设备唤醒";
                _map[d.Key] = d;
                return true;
            }
        }

        /// <summary>实际检测到华为 CD26 SE 的 2.4G 接收器或蓝牙连接时动态创建内置卡片。</summary>
        private bool EnsureHuaweiCd26SeLocked()
        {
            lock (_lock)
            {
                if (_map.ContainsKey("huawei:cd26se")) return true;
                if (_removedKeys.Contains("huawei:cd26se")) return false;
                DeviceState d = new DeviceState();
                d.Key = "huawei:cd26se"; d.Name = "华为 CD26 SE 鼠标"; d.Kind = DeviceKind.Mouse;
                d.Via = "2.4G 接收器"; d.Source = "内置华为 FF1C 驱动";
                d.VidPid = "12D1:10D1"; d.IsExtra = false; d.Note = "等待设备唤醒";
                _map[d.Key] = d;
                return true;
            }
        }

        private AppConfig LoadConfig()
        {
            try
            {
                if (File.Exists(AppPaths.ConfigPath))
                {
                    string text = File.ReadAllText(AppPaths.ConfigPath, Encoding.UTF8);
                    AppConfig cfg = _json.Deserialize<AppConfig>(text);
                    if (cfg != null)
                    {
                        if (text.IndexOf("ConnectPopup", StringComparison.Ordinal) < 0) cfg.ConnectPopup = true;
                        if (text.IndexOf("ShowTaskbarMedia", StringComparison.Ordinal) < 0) cfg.ShowTaskbarMedia = true;
                        if (cfg.Threshold < 1) cfg.Threshold = 1;
                        if (cfg.Threshold > 50) cfg.Threshold = 50;
                        if (cfg.PollSeconds < 3) cfg.PollSeconds = 5;
                        if (string.IsNullOrEmpty(cfg.Theme)) cfg.Theme = "blue";
                        if (cfg.HeadsetStripMode != "all") cfg.HeadsetStripMode = "case";
                        cfg.StripColorMode = NormalizeStripColorMode(cfg.StripColorMode);
                        int scr, scg, scb, sca;
                        if (!TaskbarEngine.ParseColor(cfg.StripColorHex, out scr, out scg, out scb, out sca)) { scr = 255; scg = 255; scb = 255; }
                        cfg.StripColorHex = string.Format("#{0:X2}{1:X2}{2:X2}FF", scr & 0xFF, scg & 0xFF, scb & 0xFF);
                        if (cfg.BackgroundFile == null) cfg.BackgroundFile = "";
                        if (cfg.StripHiddenDevices == null) cfg.StripHiddenDevices = new List<string>();
                        if (cfg.RemovedDeviceKeys == null) cfg.RemovedDeviceKeys = new List<string>();
                        if (cfg.RemovedDeviceNames == null) cfg.RemovedDeviceNames = new List<string>();
                        if (cfg.LastDriverCheckUtc == null) cfg.LastDriverCheckUtc = "";
                        if (cfg.LastDriverCheckStatus == null) cfg.LastDriverCheckStatus = "";
                        if (cfg.DriverLatestVersion == null) cfg.DriverLatestVersion = "";
                        if (cfg.DriverReleaseUrl == null) cfg.DriverReleaseUrl = "";
                        if (cfg.StripMaxDevices < 0) cfg.StripMaxDevices = 0;
                        if (cfg.StripMaxDevices > 12) cfg.StripMaxDevices = 12;
                        if (cfg.MainMaxDevices < 0) cfg.MainMaxDevices = 0;
                        if (cfg.MainMaxDevices > 12) cfg.MainMaxDevices = 12;
                        cfg.PriorityDeviceKind = DeviceDisplayRules.NormalizeKind(cfg.PriorityDeviceKind);
                        if (cfg.PriorityDeviceKey == null) cfg.PriorityDeviceKey = "";
                        if (cfg.TaskbarTransparency == null) cfg.TaskbarTransparency = new TaskbarTransparencyConfig();
                        cfg.TaskbarTransparency.EnsureDefaults();
                        if (cfg.TaskbarLyrics == null) cfg.TaskbarLyrics = new TaskbarLyricsConfig();
                        cfg.TaskbarLyrics.EnsureDefaults();
                        if (text.IndexOf("AutoCleanCache", StringComparison.Ordinal) < 0) cfg.AutoCleanCache = true;
                        if (cfg.LastCleanUtc == null) cfg.LastCleanUtc = "";
                        if (cfg.LastCleanFreedBytes < 0) cfg.LastCleanFreedBytes = 0;
                        if (text.IndexOf("AutoUpdate", StringComparison.Ordinal) < 0) cfg.AutoUpdate = true;
                        if (cfg.LastAppUpdateCheckUtc == null) cfg.LastAppUpdateCheckUtc = "";
                        if (cfg.AppUpdateTotalDownloads < 0) cfg.AppUpdateTotalDownloads = 0;
                        if (cfg.AppUpdateLatestDownloads < 0) cfg.AppUpdateLatestDownloads = 0;
                        if (cfg.AppUpdateStatsVersion == null) cfg.AppUpdateStatsVersion = "";
                        if (cfg.LastAppUpdateNotified == null) cfg.LastAppUpdateNotified = "";
                        return cfg;
                    }
                }
            }
            catch { }
            return new AppConfig();
        }

        public void SaveConfig()
        {
            try
            {
                File.WriteAllText(AppPaths.ConfigPath, _json.Serialize(Config), Encoding.UTF8);
            }
            catch { }
        }

        // ───────────────────────── 任务栏电量条：显示哪些设备 ─────────────────────────

        public bool IsStripDeviceHidden(string key)
        {
            if (string.IsNullOrEmpty(key) || Config.StripHiddenDevices == null) return false;
            for (int i = 0; i < Config.StripHiddenDevices.Count; i++)
                if (string.Equals(Config.StripHiddenDevices[i], key, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>当前 Windows 音频输出是否属于被用户移除的设备（按名称/品牌匹配，含小度蓝牙名与局域网名不一致的情况）。</summary>
        public bool IsAudioOutputOfRemovedDevice(string audioOutputName)
        {
            if (string.IsNullOrEmpty(audioOutputName) || Config == null || Config.RemovedDeviceNames == null) return false;
            for (int i = 0; i < Config.RemovedDeviceNames.Count; i++)
                if (DeviceDisplayRules.AudioOutputNameMatches(Config.RemovedDeviceNames[i], audioOutputName)) return true;
            return false;
        }

        /// <summary>设置某台设备是否在任务栏电量条隐藏（默认不隐藏 = 显示已连接设备）。</summary>
        public void SetStripDeviceHidden(string key, bool hidden)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (Config.StripHiddenDevices == null) Config.StripHiddenDevices = new List<string>();
            bool exists = IsStripDeviceHidden(key);
            if (hidden && !exists) Config.StripHiddenDevices.Add(key);
            else if (!hidden && exists) Config.StripHiddenDevices.RemoveAll(delegate(string s) { return string.Equals(s, key, StringComparison.OrdinalIgnoreCase); });
            SaveConfig();
            RaiseChanged();
        }

        /// <summary>任务栏耳机显示方式：case=耳机在盒内时仅显示充电盒电量；all=左右耳 + 充电盒。</summary>
        public string HeadsetStripDisplayMode { get { return Config.HeadsetStripMode == "all" ? "all" : "case"; } }

        // ───────────────────────── v18.22：音频输出与显示数量 / 优先级 ─────────────────────────

        /// <summary>当前 Windows 默认播放输出设备名（短缓存，供主界面 / 状态栏 / 排序共用）。</summary>
        public string CurrentAudioOutputName
        {
            get
            {
                try { return AudioEndpointSession.GetDefaultRenderNameCached(1200); }
                catch { return ""; }
            }
        }

        /// <summary>v18.38.2：当前 Windows 默认播放输出设备（含蓝牙地址，供识别改名后的同一设备）。</summary>
        public AudioOutputDevice CurrentAudioOutputDevice
        {
            get
            {
                try { return AudioEndpointSession.GetDefaultRenderDeviceCached(1200); }
                catch { return null; }
            }
        }

        public void SetStripMaxDevices(int value)
        {
            if (value < 0) value = 0;
            if (value > 12) value = 12;
            if (Config.StripMaxDevices == value) return;
            Config.StripMaxDevices = value;
            SaveConfig();
            RaiseChanged();
        }

        public static string NormalizeStripColorMode(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "light" || m == "dark" || m == "custom") return m;
            return "auto";
        }

        /// <summary>v18.44.5：设置任务栏电量条文字/图标颜色模式与自定义颜色（#RRGGBBFF）。</summary>
        public void SetStripColor(string mode, string hex)
        {
            string m = NormalizeStripColorMode(mode);
            int r, g, b, a;
            if (!TaskbarEngine.ParseColor(hex, out r, out g, out b, out a)) { r = 255; g = 255; b = 255; }
            string norm = string.Format("#{0:X2}{1:X2}{2:X2}FF", r & 0xFF, g & 0xFF, b & 0xFF);
            if (string.Equals(Config.StripColorMode, m, StringComparison.OrdinalIgnoreCase)
                && string.Equals(Config.StripColorHex, norm, StringComparison.OrdinalIgnoreCase)) return;
            Config.StripColorMode = m;
            Config.StripColorHex = norm;
            SaveConfig();
            RaiseChanged();
        }

        public void SetMainMaxDevices(int value)
        {
            if (value < 0) value = 0;
            if (value > 12) value = 12;
            if (Config.MainMaxDevices == value) return;
            Config.MainMaxDevices = value;
            SaveConfig();
            RaiseChanged();
        }

        public void SetPriorityDeviceKind(string kind)
        {
            kind = DeviceDisplayRules.NormalizeKind(kind);
            if (string.Equals(Config.PriorityDeviceKind, kind, StringComparison.Ordinal)) return;
            Config.PriorityDeviceKind = kind;
            SaveConfig();
            RaiseChanged();
        }

        public void SetPriorityDeviceKey(string key)
        {
            if (key == null) key = "";
            if (string.Equals(Config.PriorityDeviceKey, key, StringComparison.Ordinal)) return;
            Config.PriorityDeviceKey = key;
            SaveConfig();
            RaiseChanged();
        }

        public void SetHeadsetStripMode(string mode)
        {
            string m = mode == "all" ? "all" : "case";
            if (string.Equals(Config.HeadsetStripMode, m, StringComparison.Ordinal)) return;
            Config.HeadsetStripMode = m;
            SaveConfig();
            raiseChangedSafe();
        }

        private void raiseChangedSafe()
        {
            Action h = Changed;
            if (h != null) { try { h(); } catch { } }
        }

        // ───────────────────────── 移除设备（二次确认后由界面调用） ─────────────────────────

        public bool IsKeyRemoved(string key)
        {
            lock (_lock) return _removedKeys.Contains(key ?? "");
        }

        // ───────────────────────── v18.67：插件设备卡片桥 ─────────────────────────

        private static void CopyPluginString(ref string dst, string src, ref bool changed)
        {
            string v = src ?? "";
            if (!string.Equals(dst ?? "", v, StringComparison.Ordinal)) { dst = v; changed = true; }
        }

        private static void CopyPluginInt(ref int dst, int src, ref bool changed)
        {
            if (dst != src) { dst = src; changed = true; }
        }

        private static void CopyPluginBool(ref bool dst, bool src, ref bool changed)
        {
            if (dst != src) { dst = src; changed = true; }
        }

        /// <summary>
        /// v18.67：插件发布/更新一张设备卡片（例如小度智能音箱品牌插件发现到的局域网音箱）。
        /// 卡片按 key 合并到主状态，沿用主程序的排序、任务栏、卡片点击与设备设置页入口；
        /// 已被用户手动移除的 key 不会再被插件写回。
        /// </summary>
        public bool UpsertPluginDevice(string pluginId, DeviceState s)
        {
            if (s == null || string.IsNullOrEmpty(s.Key)) return false;
            bool changed = false;
            lock (_lock)
            {
                if (_removedKeys.Contains(s.Key)) return false;
                DeviceState d;
                if (!_map.TryGetValue(s.Key, out d))
                {
                    d = new DeviceState();
                    d.Key = s.Key;
                    d.IsExtra = true;
                    _map[s.Key] = d;
                    changed = true;
                }
                if (!string.IsNullOrEmpty(pluginId)) _pluginDeviceOwners[s.Key] = pluginId;
                if (!d.IsExtra) { d.IsExtra = true; changed = true; }
                CopyPluginString(ref d.Name, s.Name, ref changed);
                CopyPluginString(ref d.Via, s.Via, ref changed);
                CopyPluginString(ref d.Note, s.Note, ref changed);
                CopyPluginString(ref d.Source, s.Source, ref changed);
                CopyPluginString(ref d.VidPid, s.VidPid, ref changed);
                CopyPluginString(ref d.PluginIcon, s.PluginIcon, ref changed);
                if (d.Kind != s.Kind) { d.Kind = s.Kind; changed = true; }
                CopyPluginBool(ref d.HasPercent, s.HasPercent, ref changed);
                CopyPluginInt(ref d.Percent, s.Percent, ref changed);
                CopyPluginBool(ref d.Charging, s.Charging, ref changed);
                CopyPluginBool(ref d.ChargingInferred, s.ChargingInferred, ref changed);
                CopyPluginBool(ref d.Coarse, s.Coarse, ref changed);
                CopyPluginString(ref d.CoarseRange, s.CoarseRange, ref changed);
                CopyPluginBool(ref d.HasParts, s.HasParts, ref changed);
                CopyPluginInt(ref d.LeftPercent, s.LeftPercent, ref changed);
                CopyPluginInt(ref d.RightPercent, s.RightPercent, ref changed);
                CopyPluginInt(ref d.CasePercent, s.CasePercent, ref changed);
                CopyPluginBool(ref d.LeftCharging, s.LeftCharging, ref changed);
                CopyPluginBool(ref d.RightCharging, s.RightCharging, ref changed);
                CopyPluginBool(ref d.CaseCharging, s.CaseCharging, ref changed);
                CopyPluginBool(ref d.HeadsetInCase, s.HeadsetInCase, ref changed);
                CopyPluginBool(ref d.LeftInCase, s.LeftInCase, ref changed);
                CopyPluginBool(ref d.RightInCase, s.RightInCase, ref changed);
                CopyPluginBool(ref d.Connected, s.Connected, ref changed);
                CopyPluginBool(ref d.Live, s.Live, ref changed);
                if (s.Profile != null)
                {
                    string oldSig = d.Profile != null ? d.Profile.Signature() : "";
                    if (oldSig != s.Profile.Signature()) { d.Profile = s.Profile; changed = true; }
                }
                if (s.HasHistory && (!d.HasHistory || s.HistoryUtc > d.HistoryUtc))
                {
                    d.HasHistory = true;
                    d.HistoryPercent = s.HistoryPercent;
                    d.HistoryUtc = s.HistoryUtc;
                    changed = true;
                }
                d.UpdatedUtc = s.UpdatedUtc > new DateTime(2020, 1, 1) ? s.UpdatedUtc : DateTime.UtcNow;
                if (d.HasPercent && d.Connected && d.Live) d.RememberCurrentAsHistory();
            }
            if (changed) RaiseChanged();
            return changed;
        }

        /// <summary>v18.67：移除某个插件拥有的全部设备卡片（插件卸载/停用时调用）。</summary>
        public int RemovePluginDevices(string pluginId)
        {
            if (string.IsNullOrEmpty(pluginId)) return 0;
            List<string> remove = new List<string>();
            lock (_lock)
            {
                foreach (KeyValuePair<string, string> kv in _pluginDeviceOwners)
                {
                    if (string.Equals(kv.Value, pluginId, StringComparison.OrdinalIgnoreCase)) remove.Add(kv.Key);
                }
                for (int i = 0; i < remove.Count; i++)
                {
                    string k = remove[i];
                    _map.Remove(k);
                    _lastLiveUtc.Remove(k);
                    _lastAlert.Remove(k);
                    _pairedAudioKeys.Remove(k);
                    _winBtOwnedKeys.Remove(k);
                    _winBtLastSeen.Remove(k);
                    if (_activeNoticeKey == k) _activeNoticeKey = "";
                    _pluginDeviceOwners.Remove(k);
                }
            }
            if (remove.Count > 0)
            {
                SaveCache();
                Log("plugin devices removed: " + pluginId + " count=" + remove.Count);
                RaiseChanged();
            }
            return remove.Count;
        }

        private void ClearRemovedKeyLocked(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (_removedKeys.Remove(key) || _removedConnectedGuard.Remove(key))
            {
                if (Config.RemovedDeviceKeys != null)
                    Config.RemovedDeviceKeys.RemoveAll(delegate(string s) { return string.Equals(s, key, StringComparison.OrdinalIgnoreCase); });
                SaveConfig();
            }
            else _removedConnectedGuard.Remove(key);
        }

        /// <summary>
        /// 从设备列表移除一台设备：立即隐藏卡片并清理该设备单独保存的资料 / 配置；
        /// 标记会保留到设备断开后重新连接，届时重新识别并重新获取资料（相当于按新设备处理）。
        /// </summary>
        public bool RemoveDevice(string key, out string removedName, out bool wasConnected)
        {
            removedName = "";
            wasConnected = false;
            if (string.IsNullOrEmpty(key)) return false;
            lock (_lock)
            {
                DeviceState d;
                if (_map.TryGetValue(key, out d))
                {
                    removedName = d.Name ?? "";
                    wasConnected = d.Connected;
                    _map.Remove(key);
                }
                else
                {
                    // 即使不在 map（例如已被隐藏），也允许清理数据
                    for (int i = 0; i < Config.RemovedDeviceKeys.Count; i++)
                        if (string.Equals(Config.RemovedDeviceKeys[i], key, StringComparison.OrdinalIgnoreCase)) removedName = key;
                }
                bool wasPairedAudio = _pairedAudioKeys.Contains(key);
                _removedKeys.Add(key);
                if (wasConnected)
                {
                    _removedConnectedGuard.Add(key);
                    if (!wasPairedAudio && key.StartsWith("btcon:", StringComparison.Ordinal)) _winBtRemovedKeys.Add(key);
                }
                _pairedAudioKeys.Remove(key);
                _winBtOwnedKeys.Remove(key);
                _winBtLastSeen.Remove(key);
                _lastLiveUtc.Remove(key);
                _lastAlert.Remove(key);
                if (_activeNoticeKey == key) _activeNoticeKey = "";
                if (Config.RemovedDeviceKeys == null) Config.RemovedDeviceKeys = new List<string>();
                bool exists = false;
                for (int i = 0; i < Config.RemovedDeviceKeys.Count; i++)
                    if (string.Equals(Config.RemovedDeviceKeys[i], key, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                if (!exists && (key.StartsWith("btcon:", StringComparison.OrdinalIgnoreCase) || key.StartsWith("hub:", StringComparison.OrdinalIgnoreCase)
                    || key.StartsWith("appleble:", StringComparison.OrdinalIgnoreCase) || key.StartsWith("xiaodu:", StringComparison.OrdinalIgnoreCase)
                    || key.StartsWith("usbaudio:", StringComparison.OrdinalIgnoreCase)
                    || key.StartsWith("ext:", StringComparison.OrdinalIgnoreCase))) Config.RemovedDeviceKeys.Add(key);
                if (!string.IsNullOrEmpty(removedName))
                {
                    if (Config.RemovedDeviceNames == null) Config.RemovedDeviceNames = new List<string>();
                    bool nameExists = false;
                    for (int i = 0; i < Config.RemovedDeviceNames.Count; i++)
                        if (string.Equals(Config.RemovedDeviceNames[i], removedName, StringComparison.OrdinalIgnoreCase)) { nameExists = true; break; }
                    if (!nameExists) Config.RemovedDeviceNames.Add(removedName);
                }
                // 同一副 Apple 耳机还可能由内置 Apple BLE 广播驱动重新识别；同步记住按型号清理的隐藏标记，重新蓝牙连接时再解除
                if (AppleBleProtocol.IsAppleAudioName(removedName))
                {
                    string appleRem = "appleble:" + AppleBleProtocol.ModelKey(removedName);
                    _removedKeys.Add(appleRem);
                    bool aex = false;
                    for (int i = 0; i < Config.RemovedDeviceKeys.Count; i++)
                        if (string.Equals(Config.RemovedDeviceKeys[i], appleRem, StringComparison.OrdinalIgnoreCase)) { aex = true; break; }
                    if (!aex) Config.RemovedDeviceKeys.Add(appleRem);
                }
            }
            SaveConfig();
            int cleanedFiles = 0;
            try { if (!string.IsNullOrEmpty(removedName)) DeviceProfileStore.Shared.RemoveDeviceProfile(removedName); } catch { }
            try { cleanedFiles = DriverPackService.CleanDeviceData(key, removedName); } catch { }
            SaveCache();
            Log("device removed by user: " + removedName + " [" + key + "]" + (wasConnected ? " (was connected, hidden until reconnect)" : "") + ", cleaned data files=" + cleanedFiles);
            RaiseChanged();
            return true;
        }

        private void LoadCache()
        {
            try
            {
                if (!File.Exists(AppPaths.CachePath)) return;
                string text = File.ReadAllText(AppPaths.CachePath, Encoding.UTF8);
                Dictionary<string, object> root = _json.DeserializeObject(text) as Dictionary<string, object>;
                if (root == null) return;
                object devicesObj;
                if (!root.TryGetValue("devices", out devicesObj)) return;
                Dictionary<string, object> devices = devicesObj as Dictionary<string, object>;
                if (devices == null) return;
                foreach (KeyValuePair<string, object> kv in devices)
                {
                    DeviceState dev;
                    if (!_map.TryGetValue(kv.Key, out dev) || dev.IsExtra) continue;
                    Dictionary<string, object> entry = kv.Value as Dictionary<string, object>;
                    if (entry == null) continue;
                    object hObj, hpObj, htObj;
                    if (entry.TryGetValue("history", out hObj) && entry.TryGetValue("historyPercent", out hpObj) && entry.TryGetValue("historyUtc", out htObj))
                    {
                        try
                        {
                            int p = Convert.ToInt32(hpObj);
                            long ticks = Convert.ToInt64(htObj);
                            if (p >= 0 && p <= 100 && ticks > 0)
                            {
                                dev.HasHistory = true;
                                dev.HistoryPercent = p;
                                dev.HistoryUtc = new DateTime(ticks, DateTimeKind.Utc);
                            }
                        }
                        catch { }
                    }
                    else
                    {
                        // 兼容旧版缓存：{percent, utc} 是上一次成功读取值，按「历史电量（非最新）」载入，不再冒充实时电量
                        object pObj, tObj;
                        if (entry.TryGetValue("percent", out pObj) && entry.TryGetValue("utc", out tObj))
                        {
                            try
                            {
                                int p = Convert.ToInt32(pObj);
                                long ticks = Convert.ToInt64(tObj);
                                if (p >= 0 && p <= 100 && ticks > 0)
                                {
                                    dev.HasHistory = true;
                                    dev.HistoryPercent = p;
                                    dev.HistoryUtc = new DateTime(ticks, DateTimeKind.Utc);
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }
            RecoverHistoryFromLog();
        }

        /// <summary>
        /// v18.12：旧版只把当前实时读数写入缓存，鼠标切到 2.4G 后缓存里的历史被清空。
        /// 若某设备当前仍没有历史电量，则从软件自己的 poll.log 中找回最近一次成功读取的「xx%」与时间，
        /// 在卡片上明确标注为「上次 xx% · 非最新」，不冒充实时电量。
        /// </summary>
        private void RecoverHistoryFromLog()
        {
            string[] lines;
            try
            {
                if (!File.Exists(AppPaths.LogPath)) return;
                lines = File.ReadAllLines(AppPaths.LogPath, Encoding.UTF8);
            }
            catch { return; }
            if (lines == null || lines.Length == 0) return;
            try
            {
                lock (_lock)
                {
                    foreach (KeyValuePair<string, DeviceState> kv in _map)
                    {
                        DeviceState dev = kv.Value;
                        if (dev == null || dev.IsExtra) continue;
                        if (dev.HasHistory && dev.HistoryUtc > new DateTime(2020, 1, 1)) continue;
                        bool isCd26 = string.Equals(kv.Key, "huawei:cd26se", StringComparison.Ordinal);
                        for (int i = lines.Length - 1; i >= 0; i--)
                        {
                            string line = lines[i];
                            if (string.IsNullOrEmpty(line) || line.Length < 26) continue;
                            string prefix = line.Substring(0, 23);
                            string tail = line.Substring(23);
                            bool match = false;
                            if (tail.IndexOf("  " + kv.Key + " -> ", StringComparison.Ordinal) == 0) match = true;
                            else if (isCd26 && tail.IndexOf("  cd26se via windows bluetooth: ", StringComparison.Ordinal) == 0) match = true;
                            if (!match) continue;
                            // 取行内最后一个 "NN%"（日志尾部可能附加备注，但百分比在该行数值位置）
                            int pctIdx = line.IndexOf('%', isCd26 && line.IndexOf("cd26se via windows bluetooth:", StringComparison.Ordinal) >= 0
                                ? line.IndexOf("cd26se via windows bluetooth:", StringComparison.Ordinal) : 23);
                            if (pctIdx <= 0) continue;
                            int pStart = pctIdx - 1;
                            while (pStart > 0 && char.IsDigit(line[pStart - 1])) pStart--;
                            int len = pctIdx - pStart;
                            if (len <= 0 || len > 3 || pStart < 23) continue;
                            int p;
                            if (!int.TryParse(line.Substring(pStart, len), out p) || p < 0 || p > 100) continue;
                            DateTime local;
                            if (!DateTime.TryParseExact(prefix, "yyyy-MM-dd HH:mm:ss.fff",
                                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out local)) continue;
                            dev.HasHistory = true;
                            dev.HistoryPercent = p;
                            dev.HistoryUtc = local.ToUniversalTime();
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        private void SaveCache()
        {
            try
            {
                Dictionary<string, object> devices = new Dictionary<string, object>();
                foreach (KeyValuePair<string, DeviceState> kv in _map)
                {
                    DeviceState d = kv.Value;
                    if (d.IsExtra) continue;
                    bool hasLive = d.HasPercent && d.Percent >= 0 && d.Percent <= 100 && d.UpdatedUtc > new DateTime(2020, 1, 1);
                    bool hasHist = d.HasHistory && d.HistoryPercent >= 0 && d.HistoryPercent <= 100 && d.HistoryUtc > new DateTime(2020, 1, 1);
                    if (!hasLive && !hasHist) continue;
                    Dictionary<string, object> entry = new Dictionary<string, object>();
                    if (hasLive)
                    {
                        entry["history"] = true;
                        entry["historyPercent"] = d.Percent;
                        entry["historyUtc"] = d.UpdatedUtc.Ticks;
                    }
                    else
                    {
                        entry["history"] = true;
                        entry["historyPercent"] = d.HistoryPercent;
                        entry["historyUtc"] = d.HistoryUtc.Ticks;
                    }
                    devices[d.Key] = entry;
                }
                Dictionary<string, object> root = new Dictionary<string, object>();
                root["devices"] = devices;
                File.WriteAllText(AppPaths.CachePath, _json.Serialize(root), Encoding.UTF8);
                _lastCacheSave = DateTime.UtcNow;
            }
            catch { }
        }

        private static readonly object LogSync = new object();
        /// <summary>自检模式下置 true，避免把测试用的虚拟设备写入真实的 poll.log。</summary>
        public static volatile bool SilentLog;

        public void Log(string line)
        {
            if (SilentLog) return;
            try
            {
                string text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + line + Environment.NewLine;
                lock (LogSync)
                {
                    using (FileStream fs = new FileStream(AppPaths.LogPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(text);
                        fs.Write(bytes, 0, bytes.Length);
                    }
                }
            }
            catch { }
        }

        public void Start()
        {
            lock (_lock)
            {
                if (_started) return;
                _started = true;
            }
            _keyboardThread = new Thread(KeyboardLoop);
            _keyboardThread.IsBackground = true;
            _keyboardThread.Name = "EweadnX87Poller";
            _keyboardThread.Start();
            _mouseThread = new Thread(MouseLoop);
            _mouseThread.IsBackground = true;
            _mouseThread.Name = "HuaweiCd26Poller";
            _mouseThread.Start();
            _compxThread = new Thread(CompxLoop);
            _compxThread.IsBackground = true;
            _compxThread.Name = "CompxByKeyboardPoller";
            _compxThread.Start();
            _gtThread = new Thread(HuaweiGtLoop);
            _gtThread.IsBackground = true;
            _gtThread.Name = "HuaweiStarryMouseGtPoller";
            _gtThread.Start();
            _usbAudioThread = new Thread(UsbAudioLoop);
            _usbAudioThread.IsBackground = true;
            _usbAudioThread.Name = "UsbAudioDeviceWatcher";
            _usbAudioThread.Start();
            _externalThread = new Thread(ExternalDeviceLoop);
            _externalThread.IsBackground = true;
            _externalThread.Name = "ExternalPnpDeviceWatcher";
            _externalThread.Start();
            _hubThread = new Thread(HubLoop);
            _hubThread.IsBackground = true;
            _hubThread.Name = "CompatEngineBridge";
            _hubThread.Start();
            _hscThread = new Thread(HeadsetControlLoop);
            _hscThread.IsBackground = true;
            _hscThread.Name = "HeadsetControlCompat";
            _hscThread.Start();
            _winBtThread = new Thread(WinBtBatteryLoop);
            _winBtThread.IsBackground = true;
            _winBtThread.Name = "WindowsBluetoothBattery";
            _winBtThread.Start();
            try { JblAdvBatteryWatcher.Updated += OnJblAdvBatteryUpdated; }
            catch { }
            _jblThread = new Thread(JblBatteryLoop);
            _jblThread.IsBackground = true;
            _jblThread.Name = "JblPortableBattery";
            _jblThread.Start();
            // v18.67：小度智能音箱的局域网发现与控制已拆出为 plugins\xiaodu-brand 品牌插件，
            // 主程序不再常驻小度扫描线程；未安装/未启动插件时不会进行 SSDP 发现。
            try
            {
                AppleBleReader.Updated += OnAppleBleUpdated;
                AppleBleReader.Start();
            }
            catch (Exception ex) { Log("apple ble start exception: " + ex.Message); }
            try
            {
                _huaweiMcu = new HuaweiMcuClient(new Action<HuaweiMcuState>(HandleHuaweiMcu), delegate(string line) { Log(line); });
                _huaweiMcu.Start();
            }
            catch (Exception ex)
            {
                Log("huawei mcu start exception: " + ex.Message);
            }
        }

        public void Stop()
        {
            try { AppleBleReader.Updated -= OnAppleBleUpdated; AppleBleReader.Stop(); } catch { }
            try
            {
                if (_huaweiMcu != null)
                {
                    _huaweiMcu.Stop();
                    _huaweiMcu = null;
                }
            }
            catch { }
            _stop.Set();
        }

        public void TriggerRefresh()
        {
            _jblForceRefresh = true;
            try { DeviceFinder.InvalidateHidCache(); } catch { }
            // 手动“立即刷新”时同步唤醒 USB 音频 / 通用外接设备监听，立刻重新扫描即插即用设备
            try { _wakeUsbAudio.Set(); } catch { }
            try { _wakeExternal.Set(); } catch { }
            // v18.69.0：连接/刷新时立即补查 Windows 蓝牙电量与 JBL 电量，避免弹窗长时间停在“正在读取电量”
            KickBatteryRefresh();
            // v18.38.3：启动基线已连接 / 手动刷新时同步查询 FreeBuds 分项电量（带节流，不重复连 SPP）
            try { RefreshConnectedHuaweiBuds(); } catch { }
            _refresh.Set();
            ThreadPool.QueueUserWorkItem(delegate(object o)
            {
                Thread.Sleep(120);
                _refresh.Reset();
            });
        }

        private bool WaitAny(int ms)
        {
            return WaitAny(ms, null);
        }

        private bool WaitAny(int ms, WaitHandle wake)
        {
            int idx = wake == null
                ? WaitHandle.WaitAny(_waitHandles, ms)
                : WaitHandle.WaitAny(new WaitHandle[] { _stop, _refresh, wake }, ms);
            if (idx == 0) return false;
            if (idx == 1) _refresh.Reset();
            return true;
        }

        // ------------------------------------------------------------------
        // v18.68.9：设备连接提示提速
        // 以前 2.4G 键鼠/星跃要等各自 3.5~5 秒的轮询休眠结束，且 HID 3 秒共享缓存还可能拿到连接前的旧列表，
        // 所以弹窗常在设备连上 4~5 秒后才出现。这里用两种即时信号唤醒轮询：
        // 1) WM_DEVICECHANGE（系统设备节点变化，USB/2.4G 接收器插拔、蓝牙接入等）；
        // 2) 空闲 ≥2.6 秒后的第一次键鼠输入（无线键鼠从休眠唤醒时立刻补查，不增加日常空闲开销）。
        // ------------------------------------------------------------------

        private void PulseHidWake()
        {
            try { DeviceFinder.InvalidateHidCache(); } catch { }
            try { _wakeKeyboard.Set(); } catch { }
            try { _wakeMouse.Set(); } catch { }
            try { _wakeCompx.Set(); } catch { }
            try { _wakeGt.Set(); } catch { }
            try { _wakeUsbAudio.Set(); } catch { }
            try { _wakeExternal.Set(); } catch { }
            try { _wakeHsc.Set(); } catch { }
        }

        /// <summary>系统设备节点发生变化时调用（MainForm.WM_DEVICECHANGE 转发），合并突发事件并追加落定复查。</summary>
        public void NotifyDeviceChange(string reason)
        {
            if (!_started) return;
            long now = DateTime.UtcNow.Ticks;
            ExtendFastPolling(12);
            KickBatteryRefresh();
            long prev = Interlocked.Read(ref _lastDeviceChangePulseTicks);
            if (now - prev > TimeSpan.TicksPerMillisecond * 200)
            {
                Interlocked.Exchange(ref _lastDeviceChangePulseTicks, now);
                Log("device wake: " + (reason ?? "devicechange"));
                PulseHidWake();
                StartSettleBurst();
            }
            else
            {
                // v18.69.0：同一批热插拔事件里的后续广播（例如音频端点稍晚到达）也要延长落定复查。
                Interlocked.Exchange(ref _deviceSettleReschedule, 1);
            }
        }

        /// <summary>v18.69.0：设备变化后的密集复查窗口——多接口/2.4G 设备通常在 0.3~4 秒内逐个就绪，不能只查一两次就回去睡 3.5~5 秒。</summary>
        private void StartSettleBurst()
        {
            if (Interlocked.Exchange(ref _deviceSettleScheduled, 1) != 0)
            {
                Interlocked.Exchange(ref _deviceSettleReschedule, 1);
                return;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    while (!_stop.WaitOne(0))
                    {
                        Interlocked.Exchange(ref _deviceSettleReschedule, 0);
                        // 首次事件已经立即 PulseHidWake；随后在约 4 秒内持续唤醒，覆盖 HID / 音频端点分步就绪。
                        int[] delays = { 320, 480, 600, 700, 800, 900 };
                        for (int i = 0; i < delays.Length; i++)
                        {
                            if (_stop.WaitOne(delays[i])) return;
                            PulseHidWake();
                        }
                        if (Interlocked.Exchange(ref _deviceSettleReschedule, 0) == 0) break;
                    }
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref _deviceSettleScheduled, 0);
                    if (Interlocked.Exchange(ref _deviceSettleReschedule, 0) != 0) StartSettleBurst();
                }
            });
        }

        /// <summary>由 UI 定时器低频调用（约 400ms 一次）：仅在“长时间空闲 → 恢复输入”的瞬间唤醒轮询。</summary>
        public void CheckUserInputResume()
        {
            if (!_started) return;
            Native.LASTINPUTINFO lii = new Native.LASTINPUTINFO();
            lii.cbSize = (uint)Marshal.SizeOf(typeof(Native.LASTINPUTINFO));
            if (!Native.GetLastInputInfo(ref lii)) return;
            uint idleMs = unchecked((uint)Environment.TickCount - lii.dwTime);
            if (idleMs > 2600)
            {
                _inputWasIdle = true;
                return;
            }
            if (!_inputWasIdle) return;
            _inputWasIdle = false;
            long now = DateTime.UtcNow.Ticks;
            long prev = Interlocked.Exchange(ref _lastInputWakeTicks, now);
            if (now - prev < TimeSpan.TicksPerMillisecond * 1200) return;
            Log("device wake: input-resume");
            PulseHidWake();
            StartInputResumeBurst();
        }

        /// <summary>v18.69.0：无线键鼠从休眠唤醒时射频链路与电量通道可能要 1~3 秒才稳定，在首次唤醒后补查几次。</summary>
        private void StartInputResumeBurst()
        {
            if (Interlocked.Exchange(ref _inputResumeBurstScheduled, 1) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    int[] delays = { 420, 650, 900 };
                    for (int i = 0; i < delays.Length; i++)
                    {
                        if (_stop.WaitOne(delays[i])) return;
                        PulseHidWake();
                    }
                }
                catch { }
                finally { Interlocked.Exchange(ref _inputResumeBurstScheduled, 0); }
            });
        }

        // v18.69.0：热插拔/唤醒后短时间内改用高频轮询（USB 音频 200ms、外接 PnP 550ms），
        // 抓住 Windows 音频端点或驱动延后就绪的瞬间，不等下一次长周期。
        private void ExtendFastPolling(int seconds)
        {
            long until = DateTime.UtcNow.Ticks + TimeSpan.TicksPerSecond * Math.Max(1, seconds);
            long cur = Interlocked.Read(ref _fastPollUntilTicks);
            if (until > cur) Interlocked.Exchange(ref _fastPollUntilTicks, until);
        }

        private bool IsFastPolling()
        {
            return DateTime.UtcNow.Ticks < Interlocked.Read(ref _fastPollUntilTicks);
        }

        /// <summary>v18.69.0：收到蓝牙连接或设备变化后立即刷新 Windows 蓝牙电量 / JBL 电量，并在链路稳定后补查两次。</summary>
        private void KickBatteryRefresh()
        {
            try { _wakeWinBtBattery.Set(); } catch { }
            try { _wakeJblBattery.Set(); } catch { }
            if (Interlocked.Exchange(ref _batteryKickScheduled, 1) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    int[] delays = { 650, 1050, 1450 };
                    for (int i = 0; i < delays.Length; i++)
                    {
                        if (_stop.WaitOne(delays[i])) return;
                        try { _wakeWinBtBattery.Set(); } catch { }
                        try { _wakeJblBattery.Set(); } catch { }
                    }
                }
                catch { }
                finally { Interlocked.Exchange(ref _batteryKickScheduled, 0); }
            });
        }

        private void KeyboardLoop()
        {
            while (true)
            {
                if (EweadnUiBusy)
                {
                    if (!WaitAny(450, _wakeKeyboard)) return;
                    continue;
                }
                bool ok = false;
                try
            {
                List<HidDeviceInfo> all = DeviceFinder.EnumerateHid();
                HidDeviceInfo coll = DeviceFinder.FindEweadnKeyboard(all);
                if (coll == null)
                {
                    UpdateDirect("eweadn:x87", new DeviceQueryResult { Answered = false, Detail = "未找到前行者 X87 2.4G 接收器" }, "eweadn");
                }
                else
                {
                    EnsureEweadnX87Locked();
                    EweadnX87Driver driver = new EweadnX87Driver();
                    DeviceQueryResult r = driver.Query(coll);
                    ok = r.HasPercent;
                    UpdateDirect("eweadn:x87", r, "eweadn");
                }
            }
                catch (Exception ex)
                {
                    Log("keyboard exception: " + ex.Message);
                }
                int wait = ok ? Math.Max(4000, Config.PollSeconds * 1000) : 4000;
                if (!WaitAny(wait, _wakeKeyboard)) return;
            }
        }

        private bool IsCd26BtActive()
        {
            long t = Interlocked.Read(ref _cd26BtLastSeenTicks);
            return t > 0 && (DateTime.UtcNow.Ticks - t) < TimeSpan.TicksPerSecond * 12;
        }

        internal static bool IsCd26SeName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return false;
            string s = raw.ToUpperInvariant().Replace(" ", "").Replace("-", "").Replace("_", "");
            return s.Contains("CD26SE") || s.Contains("MOUSECD26") || (s.Contains("HUAWEI") && s.Contains("CD26"));
        }

        private static DeviceKind GuessBtKind(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.Contains("mouse") || n.Contains("鼠标") || n.Contains("cd26")) return DeviceKind.Mouse;
            if (n.Contains("keyboard") || n.Contains("键盘") || n.Contains("keychron")) return DeviceKind.Keyboard;
            if (DeviceProfileStore.LooksLikeSpeakerName(name)) return DeviceKind.Speaker;
            if (n.Contains("airpods") || n.Contains("freebuds") || n.Contains("wi-sp") || n.Contains("wh-") || n.Contains("wf-")
                || n.Contains("mdr-") || n.Contains("headphone") || n.Contains("headset") || n.Contains("buds")
                || n.Contains("tws") || n.Contains("耳机"))
                return DeviceKind.Headset;
            return DeviceKind.Other;
        }

        /// <summary>
        /// 后台读取 Windows 系统蓝牙电量（设置 → 蓝牙和其他设备中显示的电量），
        /// 用于 CD26 SE 蓝牙模式以及其它只通过系统蓝牙暴露电量的鼠标 / 键盘 / 耳机。
        /// </summary>
        private void WinBtBatteryLoop()
        {
            if (!WaitAny(1200)) return;
            while (true)
            {
                try
                {
                    List<WinBtBatteryDevice> wins = WindowsBluetoothBattery.Query();
                    List<BtDeviceInfo> paired = BluetoothMonitor.Enumerate();
                    Dictionary<string, BtDeviceInfo> byAddr = new Dictionary<string, BtDeviceInfo>();
                    bool cd26Bt = false;
                    for (int i = 0; i < paired.Count; i++)
                    {
                        BtDeviceInfo p = paired[i];
                        string addr = WindowsBluetoothBattery.NormalizeAddress(p.AddressHex);
                        if (addr.Length == 12) byAddr[addr] = p;
                        if (p.Connected && IsCd26SeName(p.Name)) cd26Bt = true;
                    }
                    // Windows 会把上次连接时的电量缓存在 PnP 属性里（断开的耳机也会有旧值），
                    // 因此必须结合当前蓝牙连接状态：已配对设备以 bthprops 的 fConnected 为准；
                    // 未出现在 bthprops 列表里的纯 BLE 设备，只接受当前在线的 BTHLE 节点。
                    List<WinBtBatteryDevice> active = new List<WinBtBatteryDevice>();
                    string rawDiag = "";
                    for (int i = 0; i < wins.Count; i++)
                    {
                        WinBtBatteryDevice w = wins[i];
                        BtDeviceInfo p = null;
                        if (!string.IsNullOrEmpty(w.AddressHex))
                        {
                            BtDeviceInfo cand;
                            if (byAddr.TryGetValue(w.AddressHex, out cand)) p = cand;
                        }
                        if (p == null)
                        {
                            for (int j = 0; j < paired.Count; j++)
                            {
                                if (SameDeviceName(paired[j].Name, w.Name)) { p = paired[j]; break; }
                            }
                        }
                        bool keep;
                        if (p != null)
                        {
                            if (!string.IsNullOrEmpty(p.Name)) w.Name = p.Name;
                            keep = p.Connected; // 已配对设备一律以蓝牙真实连接状态 fConnected 为准；断开时忽略 Windows 缓存的历史电量
                        }
                        else
                        {
                            // PnP 树里的 BTHENUM / BTHLE 节点「存在」只代表已配对过，Battery 属性可能是上次连接留下的缓存值。
                            // 纯 BLE 设备（不在 bthprops 配对列表里）必须确认其 HID over GATT 接口当前真实在线，才允许使用 Windows 蓝牙电量。
                            keep = w.IsBle && DeviceFinder.IsBleHidConnected(w.AddressHex);
                        }
                        if (rawDiag.Length > 0) rawDiag += "; ";
                        rawDiag += (string.IsNullOrEmpty(w.Name) ? "?" : w.Name) + " " + w.Percent + "% " + (keep ? "ok" : "stale");
                        if (!keep) continue;
                        active.Add(w);
                        if (IsCd26SeName(w.Name)) cd26Bt = true;
                    }
                    if (rawDiag != _winBtRawSig)
                    {
                        _winBtRawSig = rawDiag;
                        Log("windows bt battery raw: " + (rawDiag.Length == 0 ? "none" : rawDiag));
                    }
                    ApplyWindowsBluetoothBattery(active, cd26Bt);
                }
                catch (Exception ex)
                {
                    Log("windows bt battery exception: " + ex.Message);
                }
                // v18.68.7：Windows 蓝牙电量变化缓慢，轮询放宽到 5s；v18.69.0：连接/设备变化时由 KickBatteryRefresh 立即唤醒补查
                if (!WaitAny(5000, _wakeWinBtBattery)) return;
            }
        }

        /// <summary>
        /// JBL 便携音响轮询：识别 JBL 型号并记录适配结论；
        /// 支持 AA 11 00 设备信息协议的型号（含 Flip 6）通过蓝牙 LE 被动广播 + GATT 读取真实电量
        /// （端口自 Rateur/sumi jbl.rs，成功读取后每 15 分钟刷新一次，失败 30 秒后重试，手动刷新立即重读）；
        /// 旧版 PROTOCOL_BLE 型号在广播方案不可用时回退到原有 Win32 GATT（AA 13 02 00 44）读取。
        /// 未读取到的型号只记录“仅资料”，不伪造电量。
        /// </summary>
        private void JblBatteryLoop()
        {
            if (!WaitAny(3200)) return;
            Dictionary<string, string> logged = new Dictionary<string, string>();
            Dictionary<string, DateTime> nextTryUtc = new Dictionary<string, DateTime>();
            Dictionary<ulong, string> activeCoarse = new Dictionary<ulong, string>();
            while (true)
            {
                try
                {
                    bool force = _jblForceRefresh;
                    _jblForceRefresh = false;
                    activeCoarse.Clear();
                    List<BtDeviceInfo> paired = BluetoothMonitor.Enumerate();
                    HashSet<string> presentKeys = new HashSet<string>();
                    for (int i = 0; i < paired.Count; i++)
                    {
                        BtDeviceInfo info = paired[i];
                        if (!info.Connected || info.Address == 0) continue;
                        int jblPidIgnored;
                        string jblName = ResolveBluetoothIdentity(info.AddressHex, info.Name, out jblPidIgnored);
                        JblSpeakerModel model = JblCatalog.MatchSpeaker(jblName);
                        if (model == null) continue;
                        string key = "btcon:" + info.AddressHex;
                        presentKeys.Add(key);
                        lock (_lock)
                        {
                            if (!_map.ContainsKey(key) || _removedKeys.Contains(key)) continue;
                        }
                        if (model.CoarseAdvSupported)
                        {
                            // Flip 6：注册常驻被动广播监听目标，收到任意一条 Harman 广播即可秒级更新电量
                            ulong coarseKey = info.Address & 0xFFFFFFFFFFUL;
                            activeCoarse[coarseKey] = key;
                            lock (_lock)
                            {
                                _jblAdvTargets[coarseKey] = new JblAdvTarget { Key = key, Name = info.Name, Model = model };
                            }
                            if (!JblAdvBatteryWatcher.IsRunning) JblAdvBatteryWatcher.Start();
                        }
                        string prev;
                        if (!model.BatteryReadSupported)
                        {
                            string tag = "nosupport:" + model.Pid;
                            if (!logged.TryGetValue(key, out prev) || prev != tag)
                            {
                                logged[key] = tag;
                                Log("jbl adapter: " + model.Name + " [" + model.Pid + "] " + model.Protocol + " -> 仅资料（" + JblCatalog.BatterySupportLabel(model) + "）");
                            }
                            continue;
                        }
                        DateTime due;
                        if (!force && nextTryUtc.TryGetValue(key, out due) && DateTime.UtcNow < due) continue;

                        JblBleBatteryResult r = null;
                        if (model.CoarseAdvSupported)
                        {
                            JblBleBatteryResult cached = null;
                            // 常驻监听缓存优先：通常已是 1–2 秒内的最新广播，无需再开启一次临时扫描
                            if (JblAdvBatteryWatcher.TryGetLatest(info.Address, force ? 4000 : 12000, out cached)
                                && cached != null && cached.Ok)
                                r = cached;
                            else
                                r = JblSumiBleReader.QueryCoarseAdvertisement(info.Address, model.Pid, force ? 3600 : 2800);
                        }
                        else
                        {
                            if (model.SumiBleSupported)
                                r = JblSumiBleReader.Query(info.Address, model.Pid, 5000, 3000);
                            if ((r == null || !r.Ok) && model.BleBatterySupported)
                            {
                                JblBleBatteryResult legacy = JblBleGattReader.Query(info.Address, 3200);
                                if (legacy != null && legacy.Ok) r = legacy;
                                else if (r == null) r = legacy;
                            }
                        }

                        if (r != null && r.Ok)
                        {
                            logged.Remove(key);
                            nextTryUtc[key] = DateTime.UtcNow.AddMinutes(15);
                            ApplyJblBattery(key, info.Name, model, r);
                        }
                        else
                        {
                            nextTryUtc[key] = DateTime.UtcNow.AddSeconds(30);
                            string err = r != null && !string.IsNullOrEmpty(r.Error) ? r.Error : "读取失败";
                            if (!logged.TryGetValue(key, out prev) || prev != err)
                            {
                                logged[key] = err;
                                Log("jbl battery " + model.Name + " [" + info.AddressHex + "]: " + err);
                            }
                        }
                    }

                    // 清理已断开设备的计划，重新连接后可立即读取
                    List<string> stale = new List<string>();
                    foreach (KeyValuePair<string, DateTime> kv in nextTryUtc)
                        if (!presentKeys.Contains(kv.Key)) stale.Add(kv.Key);
                    for (int i = 0; i < stale.Count; i++)
                    {
                        nextTryUtc.Remove(stale[i]);
                        logged.Remove(stale[i]);
                    }
                    // 清理已断开 Flip 6 的监听目标；没有任何粗档位音响在线时关闭被动监听，避免空耗
                    lock (_lock)
                    {
                        List<ulong> staleTargets = new List<ulong>();
                        foreach (KeyValuePair<ulong, JblAdvTarget> kv in _jblAdvTargets)
                            if (!activeCoarse.ContainsKey(kv.Key)) staleTargets.Add(kv.Key);
                        for (int i = 0; i < staleTargets.Count; i++) _jblAdvTargets.Remove(staleTargets[i]);
                    }
                    if (activeCoarse.Count == 0 && JblAdvBatteryWatcher.IsRunning) JblAdvBatteryWatcher.Stop();
                }
                catch (Exception ex)
                {
                    Log("jbl battery loop exception: " + ex.Message);
                }
                try { ExpireJblChargeInferenceOnTick(); } catch { }
                // v18.68.7：仅做蓝牙设备列表识别（连接事件由 BluetoothMonitor 独立监听），轮询放宽到 6s
                // v18.69.0：蓝牙连接时立即唤醒，JBL 电量/监听目标不必再等 6 秒
                if (!WaitAny(6000, _wakeJblBattery))
                {
                    try { JblAdvBatteryWatcher.Stop(); } catch { }
                    return;
                }
            }
        }

        // v18.67：小度智能音箱的局域网发现/控制已迁入 plugins\xiaodu-brand 品牌插件，这里仅保留旧缓存蓝牙卡片清理。
        /// <summary>清理旧缓存或旧版本遗留的小度蓝牙卡片（btcon:...），避免与小度局域网控制卡片重复。</summary>
        private bool RemoveXiaoduBluetoothCardsLocked()
        {
            bool removed = false;
            List<string> keys = new List<string>();
            foreach (KeyValuePair<string, DeviceState> kv in _map)
            {
                if (!kv.Key.StartsWith("btcon:", StringComparison.OrdinalIgnoreCase)) continue;
                if (!IconPainter.IsXiaoduName(kv.Value.Name)) continue;
                keys.Add(kv.Key);
            }
            for (int i = 0; i < keys.Count; i++)
            {
                string k = keys[i];
                DeviceState gone;
                _map.TryGetValue(k, out gone);
                _map.Remove(k);
                _winBtOwnedKeys.Remove(k);
                _winBtLastSeen.Remove(k);
                _pairedAudioKeys.Remove(k);
                _winBtRemovedKeys.Remove(k);
                if (_activeNoticeKey == k) _activeNoticeKey = "";
                removed = true;
                Log("removed xiaodu bluetooth card (handled via LAN UPnP): " + (gone != null ? gone.Name : "") + " [" + k + "]");
            }
            return removed;
        }

        /// <summary>常驻广播监听线程回调：Flip 6 广播电量档位出现/变化时立即写回设备状态。</summary>
        private void OnJblAdvBatteryUpdated(ulong low40, JblBleBatteryResult r)
        {
            if (r == null || !r.Ok) return;
            JblAdvTarget t = null;
            lock (_lock)
            {
                _jblAdvTargets.TryGetValue(low40, out t);
            }
            if (t == null) return;
            try { ApplyJblBattery(t.Key, t.Name, t.Model, r); }
            catch { }
        }

        private void ApplyJblBattery(string key, string name, JblSpeakerModel model, JblBleBatteryResult r)
        {
            if (r == null || !r.Ok) return;
            bool changed = false;
            bool valueChanged = false;
            bool charging = r.Charging;
            bool chargingInferred = false;
            DateTime nowUtc = DateTime.UtcNow;
            lock (_lock)
            {
                DeviceState d;
                if (!_map.TryGetValue(key, out d) || _removedKeys.Contains(key)) return;
                if (!d.Connected) return;

                // v18.19：粗档位广播没有硬件充电位；用短时间内粗档位连续上升的趋势推断“可能正在充电”。
                // 真正详细的硬件充电位仍只在 JBL GATT 命令 AA 13 02 00 44 的回复里（r.Charging）。
                bool inferred = false;
                if (r.Coarse)
                {
                    JblChargeTrend trend;
                    if (!_jblChargeTrends.TryGetValue(key, out trend) || trend == null)
                    {
                        trend = new JblChargeTrend();
                        SeedJblChargeTrendFromLog(trend, name, nowUtc);
                        _jblChargeTrends[key] = trend;
                    }
                    inferred = trend.Observe(r.Percent, nowUtc);
                }
                else
                {
                    _jblChargeTrends.Remove(key);
                }
                charging = r.Charging || inferred;
                chargingInferred = inferred && !r.Charging;

                bool oldHas = d.HasPercent; int oldPct = d.Percent; bool oldChg = d.Charging; bool oldInfer = d.ChargingInferred;
                bool oldCoarse = d.Coarse; string oldRange = d.CoarseRange ?? "";
                string newRange = r.RangeText ?? "";
                if (!oldHas || oldPct != r.Percent || oldChg != charging || oldInfer != chargingInferred || oldCoarse != r.Coarse || oldRange != newRange)
                {
                    d.HasPercent = true;
                    d.Percent = r.Percent;
                    d.Charging = charging;
                    d.ChargingInferred = chargingInferred;
                    d.Coarse = r.Coarse;
                    d.CoarseRange = newRange;
                    d.Live = true;
                    d.UpdatedUtc = DateTime.UtcNow;
                    changed = true;
                    valueChanged = true;
                }
                string src = !string.IsNullOrEmpty(r.Source) ? r.Source : "JBL BLE GATT 协议（AA 13 02 00 44）";
                if (d.Source != src) { d.Source = src; changed = true; }
                string note = r.Coarse
                    ? ("蓝牙音响 · JBL " + model.Name.Replace("JBL ", "") + " 广播粗档位 " + newRange)
                    : ("蓝牙音响 · JBL " + model.Name.Replace("JBL ", "") + " BLE 电量");
                if (chargingInferred) note += " · 充电中（按电量连续上升推断）";
                else if (r.Charging) note += (r.Percent >= 100 ? " · 充电完成 · 仍接电源" : " · 充电中");
                if (d.Note != note && (string.IsNullOrEmpty(d.Note) || d.Note.StartsWith("蓝牙音响", StringComparison.Ordinal) || d.Note.IndexOf("正在联网", StringComparison.Ordinal) >= 0))
                {
                    d.Note = note;
                    changed = true;
                }
            }
            if (!changed) return;
            if (valueChanged)
            {
                Log("jbl ble battery: " + name + " -> " + (r.Coarse ? "≈" : "") + r.Percent + "%" + (r.Coarse ? " [" + r.RangeText + " coarse]" : "")
                    + (chargingInferred ? " charging-inferred" : (r.Charging ? " charging" : "")));
            }
            RaiseChanged();
            EmitUpdateFor(key);
        }

        /// <summary>v18.19：从 poll.log 恢复最近 90 分钟内的 JBL 粗档位变化，应用重启后仍能识别正在上升的充电趋势。</summary>
        private void SeedJblChargeTrendFromLog(JblChargeTrend trend, string name, DateTime nowUtc)
        {
            try
            {
                if (trend == null || string.IsNullOrEmpty(name) || !File.Exists(AppPaths.LogPath)) return;
                string[] lines = File.ReadAllLines(AppPaths.LogPath, Encoding.UTF8);
                if (lines == null || lines.Length == 0) return;
                List<KeyValuePair<DateTime, int>> obs = new List<KeyValuePair<DateTime, int>>();
                string marker = "jbl ble battery: ";
                string namePrefix = name + " -> ";
                DateTime cutoff = nowUtc.AddMinutes(-(JblChargeTrend.SessionGapMinutes + JblChargeTrend.HoldMinutes));
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (string.IsNullOrEmpty(line) || line.Length < 40) continue;
                    int mi = line.IndexOf(marker, StringComparison.Ordinal);
                    if (mi < 0) continue;
                    string rest = line.Substring(mi + marker.Length);
                    if (!rest.StartsWith(namePrefix, StringComparison.Ordinal)) continue;
                    DateTime local;
                    if (!DateTime.TryParseExact(line.Substring(0, 23), "yyyy-MM-dd HH:mm:ss.fff",
                        System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out local)) continue;
                    DateTime tsUtc = local.ToUniversalTime();
                    if (tsUtc < cutoff || tsUtc > nowUtc.AddMinutes(2)) continue;
                    string after = rest.Substring(namePrefix.Length);
                    if (after.StartsWith("≈", StringComparison.Ordinal)) after = after.Substring(1);
                    int pctEnd = after.IndexOf('%');
                    if (pctEnd <= 0 || pctEnd > 4) continue;
                    int p;
                    if (!int.TryParse(after.Substring(0, pctEnd).Trim(), out p) || p < 0 || p > 100) continue;
                    obs.Add(new KeyValuePair<DateTime, int>(tsUtc, p));
                }
                if (obs.Count > 24) obs.RemoveRange(0, obs.Count - 24);
                if (obs.Count > 0) trend.Seed(obs, nowUtc);
            }
            catch { }
        }

        /// <summary>v18.19：电量不再上升超过保留期后，自动取消“按电量上升推断的充电中”，避免长期误报。</summary>
        private void ExpireJblChargeInferenceOnTick()
        {
            DateTime nowUtc = DateTime.UtcNow;
            List<string> expired = null;
            lock (_lock)
            {
                foreach (KeyValuePair<string, DeviceState> kv in _map)
                {
                    DeviceState d = kv.Value;
                    if (d == null || !d.ChargingInferred) continue;
                    JblChargeTrend tr;
                    if (_jblChargeTrends.TryGetValue(kv.Key, out tr) && tr != null && tr.IsInferred(nowUtc)) continue;
                    d.ChargingInferred = false;
                    if (d.Charging) d.Charging = false;
                    if (!string.IsNullOrEmpty(d.Note))
                        d.Note = d.Note.Replace(" · 充电中（按电量连续上升推断）", "");
                    if (expired == null) expired = new List<string>();
                    expired.Add(kv.Key);
                }
            }
            if (expired == null || expired.Count == 0) return;
            RaiseChanged();
            for (int i = 0; i < expired.Count; i++) EmitUpdateFor(expired[i]);
        }

        private void ApplyWindowsBluetoothBattery(List<WinBtBatteryDevice> wins, bool cd26BtConnected)
        {
            bool changed = false;
            string diag = "";
            lock (_lock)
            {
                DateTime now = DateTime.UtcNow;
                WinBtBatteryDevice cd26Win = null;
                string cd26Addr = "";
                for (int i = 0; i < wins.Count; i++)
                {
                    WinBtBatteryDevice w = wins[i];
                    if (w.Percent < 0 || w.Percent > 100) continue;
                    if (diag.Length > 0) diag += "; ";
                    diag += (string.IsNullOrEmpty(w.Name) ? "?" : w.Name) + "[" + w.AddressHex + "] " + w.Percent + "%";
                    if (IsCd26SeName(w.Name))
                    {
                        cd26Win = w;
                        // 连接状态只认 bthprops 的真实 fConnected（cd26BtConnected），不能仅凭 PnP 电池节点存在就判定已连接
                        string a = WindowsBluetoothBattery.NormalizeAddress(w.AddressHex);
                        if (a.Length == 12) cd26Addr = a;
                    }
                }

                if (cd26BtConnected) EnsureHuaweiCd26SeLocked();
                DeviceState cd;
                if (_map.TryGetValue("huawei:cd26se", out cd))
                {
                    bool wasShown = _cd26BtShown;
                    if (cd26BtConnected)
                    {
                        Interlocked.Exchange(ref _cd26BtLastSeenTicks, now.Ticks);
                        _cd26BtShown = true;
                        bool oldConn = cd.Connected; bool oldHas = cd.HasPercent; int oldPct = cd.Percent;
                        bool oldLive = cd.Live; string oldNote = cd.Note; string oldVia = cd.Via; string oldSource = cd.Source;
                        cd.Via = "蓝牙";
                        cd.Connected = true;
                        if (cd26Win != null)
                        {
                            cd.HasPercent = true;
                            cd.Percent = cd26Win.Percent;
                            cd.Charging = false;
                            cd.Live = true;
                            cd.UpdatedUtc = now;
                            cd.Source = "Windows 系统蓝牙电量";
                            cd.Note = "Windows 蓝牙电量（系统设置同步）";
                        }
                        else
                        {
                            cd.Live = false;
                            cd.Source = "Windows 系统蓝牙电量";
                            if (!cd.HasPercent) cd.Note = "蓝牙已连接 · 正在读取 Windows 蓝牙电量…";
                            else cd.Note = "蓝牙已连接 · 等待 Windows 更新电量";
                        }
                        if (oldConn != cd.Connected || oldHas != cd.HasPercent || oldPct != cd.Percent
                            || oldLive != cd.Live || oldNote != cd.Note || oldVia != cd.Via || oldSource != cd.Source)
                        {
                            changed = true;
                            Log("cd26se via windows bluetooth: " + (cd.HasPercent ? cd.Percent + "%" : "no reading") + " | " + cd.Note);
                        }
                        // CD26 SE 只保留「华为 CD26 SE 鼠标」这一张卡片，清理旧的/误建的 btcon 重复卡片
                        if (RemoveCd26DuplicateBtLocked(cd26Addr)) changed = true;
                    }
                    else if (wasShown || IsCd26BtActive())
                    {
                        // 蓝牙断开或鼠标切回 2.4G 模式：恢复 2.4G 接收器状态，保留最后一次电量读数
                        _cd26BtShown = false;
                        Interlocked.Exchange(ref _cd26BtLastSeenTicks, 0);
                        if (!string.IsNullOrEmpty(cd.Via) && cd.Via.IndexOf("蓝牙", StringComparison.Ordinal) >= 0)
                        {
                            cd.Via = "2.4G 接收器";
                            cd.Connected = false;
                            cd.Live = false;
                            cd.Source = "内置华为 FF1C 驱动";
                            cd.Note = cd.HasPercent ? "上次电量（设备休眠或已切换连接）" : "等待设备唤醒";
                            changed = true;
                            Log("cd26se bluetooth battery source ended; fallback to 2.4G receiver");
                        }
                    }
                }

                HashSet<string> seen = new HashSet<string>();
                for (int i = 0; i < wins.Count; i++)
                {
                    WinBtBatteryDevice w = wins[i];
                    if (w.Percent < 0 || w.Percent > 100) continue;
                    if (IsCd26SeName(w.Name)) continue;
                    if (IconPainter.IsXiaoduName(w.Name)) continue;
                    string addr = WindowsBluetoothBattery.NormalizeAddress(w.AddressHex);
                    if (addr.Length != 12) continue;
                    string rawName = (w.Name ?? "").Trim();
                    if (rawName.Length == 0 || rawName == "蓝牙设备" || rawName == "Bluetooth Device" || rawName == "蓝牙外围设备")
                        rawName = "蓝牙设备 " + addr.Substring(8);
                    string key = "btcon:" + addr;
                    seen.Add(key);
                    _winBtLastSeen[key] = now;
                    if (_removedKeys.Contains(key)) continue;
                    DeviceState d;
                    if (_map.TryGetValue(key, out d))
                    {
                        bool need = !d.Connected || !d.HasPercent || !d.Live || d.Percent != w.Percent;
                        if (d.Connected && d.HasPercent && d.Live && d.Percent == w.Percent)
                        {
                            // 电量值未变也刷新“获取时间”，界面由定时刷新同步
                            d.UpdatedUtc = now;
                        }
                        if (need)
                        {
                            d.HasPercent = true;
                            d.Percent = w.Percent;
                            d.Connected = true;
                            d.Live = true;
                            d.UpdatedUtc = now;
                            if (string.IsNullOrEmpty(d.Note) || d.Note == "已连接" || d.Note == "已连接，正在读取电量…"
                                || d.Note == "已连接（暂未读到电量）" || d.Note == "系统蓝牙电量" || d.Note.IndexOf("Windows 蓝牙", StringComparison.Ordinal) >= 0)
                                d.Note = "Windows 蓝牙电量（系统设置同步）";
                            changed = true;
                            Log("windows bt battery update: " + d.Name + " -> " + w.Percent + "%");
                        }
                    }
                    else
                    {
                        bool duplicateNative = false;
                        foreach (KeyValuePair<string, DeviceState> kv in _map)
                        {
                            if (kv.Value.IsExtra) continue;
                            if (SameDeviceName(kv.Value.Name, rawName)) { duplicateNative = true; break; }
                        }
                        if (duplicateNative) continue;
                        d = new DeviceState();
                        d.Key = key;
                        d.IsExtra = true;
                        d.Kind = GuessBtKind(rawName);
                        d.Via = "蓝牙";
                        int winPid;
                        d.Name = ResolveBluetoothIdentity(addr, rawName, out winPid);
                        if (winPid > 0) d.ApplePid = winPid;
                        d.Connected = true;
                        d.Live = true;
                        d.HasPercent = true;
                        d.Percent = w.Percent;
                        d.Charging = false;
                        d.UpdatedUtc = now;
                        d.Note = "Windows 蓝牙电量（系统设置同步）";
                        d.Source = "Windows 系统蓝牙电量";
                        _map[key] = d;
                        _winBtOwnedKeys.Add(key);
                        changed = true;
                        Log("windows bt battery device added: " + d.Name + " [" + addr + "] " + w.Percent + "%");
                    }
                }

                // 清理已断开且非蓝牙监听管理的 Windows 蓝牙电量卡片
                List<string> stale = new List<string>();
                foreach (string k in _winBtOwnedKeys)
                {
                    if (seen.Contains(k) || _pairedAudioKeys.Contains(k)) continue;
                    DateTime last;
                    if (!_winBtLastSeen.TryGetValue(k, out last) || (now - last).TotalSeconds > 30)
                        stale.Add(k);
                }
                for (int i = 0; i < stale.Count; i++)
                {
                    _map.Remove(stale[i]);
                    _winBtOwnedKeys.Remove(stale[i]);
                    _winBtLastSeen.Remove(stale[i]);
                    changed = true;
                    Log("windows bt battery device removed: " + stale[i]);
                }
                // 仅通过 Windows 蓝牙电量发现的设备：用户移除后若从系统列表消失，则清除移除标记，下次出现时按新设备重新识别
                List<string> goneBle = new List<string>();
                foreach (string rk in _winBtRemovedKeys)
                    if (!seen.Contains(rk)) goneBle.Add(rk);
                for (int i = 0; i < goneBle.Count; i++)
                {
                    _winBtRemovedKeys.Remove(goneBle[i]);
                    ClearRemovedKeyLocked(goneBle[i]);
                }

                if (diag != _winBtSig)
                {
                    _winBtSig = diag;
                    Log("windows bt battery: " + (diag.Length == 0 ? "none" : diag));
                }
            }
            if (changed) RaiseChanged();
        }

        /// <summary>演示模式：模拟 Windows 系统蓝牙电量回传到 CD26 SE 卡片（非真实读数）。</summary>
        public void SimulateWindowsBtBatteryDemo()
        {
            DeviceState d;
            lock (_lock)
            {
                if (_map.TryGetValue("huawei:cd26se", out d))
                {
                    d.Name = "华为 CD26 SE 鼠标";
                    d.Via = "2.4G 接收器";
                    d.Connected = false;
                    d.Live = false;
                    d.HasPercent = false;
                    d.Note = "不提供电量 · 切蓝牙可由 Windows 读取";
                }
            }
            List<WinBtBatteryDevice> wins = new List<WinBtBatteryDevice>();
            WinBtBatteryDevice w = new WinBtBatteryDevice();
            w.AddressHex = "AABBCCDDEEFF";
            w.Name = "HUAWEI Mouse CD26 SE";
            w.Percent = 64;
            wins.Add(w);
            ApplyWindowsBluetoothBattery(wins, true);
            lock (_lock)
            {
                if (_map.TryGetValue("huawei:cd26se", out d))
                {
                    d.Name = "华为 CD26 SE 鼠标";
                    d.Source = "演示模式 · Windows 蓝牙电量（非真实读数）";
                    d.Note = "Windows 蓝牙电量（系统设置同步 · 演示数据）";
                }
            }
            Log("demo: simulated Windows Bluetooth battery for 华为 CD26 SE 64%");
            RaiseChanged();
        }

        private void MouseLoop()
        {
            while (true)
            {
                if (IsCd26BtActive())
                {
                    if (!WaitAny(Math.Max(3000, Config.PollSeconds * 1000), _wakeMouse)) return;
                    continue;
                }
                bool ok = false;
                try
                {
                    List<HidDeviceInfo> all = DeviceFinder.EnumerateHid();
                    HidDeviceInfo coll = DeviceFinder.FindHuaweiMouse(all);
                    if (coll == null)
                    {
                        UpdateDirect("huawei:cd26se", new DeviceQueryResult { Answered = false, Detail = "未检测到设备 · 可切蓝牙模式读取电量" }, "huawei");
                    }
                    else
                    {
                        EnsureHuaweiCd26SeLocked();
                        HuaweiCd26Driver driver = new HuaweiCd26Driver();
                        DeviceQueryResult r = driver.Query(coll);
                        ok = r.HasPercent;
                        UpdateDirect("huawei:cd26se", r, "huawei");
                    }
                }
                catch (Exception ex)
                {
                    Log("mouse exception: " + ex.Message);
                }
                int wait = ok ? Math.Max(4000, Config.PollSeconds * 1000) : 3500;
                if (!WaitAny(wait, _wakeMouse)) return;
            }
        }

        private void ResetCompxIdentity()
        {
            _compxModelCode = "";
            _compxModelName = "";
            _compxIdentifySilent = 0;
        }

        private void CompxLoop()
        {
            while (true)
            {
                bool ok = false;
                bool present = false;
                try
                {
                    List<HidDeviceInfo> all = DeviceFinder.EnumerateHid();
                    HidDeviceInfo coll = DeviceFinder.FindCompxKeyboard(all);
                    present = coll != null || DeviceFinder.HasCompxReceiver(all);
                    if (!present)
                    {
                        ResetCompxIdentity();
                        RemoveCompxDevice();
                    }
                    else if (coll == null)
                    {
                        UpdateCompx(new CompxQueryResult { ReceiverPresent = true, Detail = "接收器缺少厂商控制通道，暂不支持读取" });
                    }
                    else
                    {
                        bool needIdentify = string.IsNullOrEmpty(_compxModelCode) && _compxIdentifySilent < 3;
                        CompxByKeyboardDriver driver = new CompxByKeyboardDriver();
                        CompxQueryResult r = driver.Query(coll, needIdentify);
                        if (needIdentify)
                        {
                            if (r.IdentityAnswered)
                            {
                                _compxIdentifySilent = 0;
                                _compxModelCode = r.ModelCode;
                                _compxModelName = r.ModelName;
                            }
                            else
                            {
                                _compxIdentifySilent++;
                            }
                        }
                        ok = r.HasPercent;
                        UpdateCompx(r);
                    }
                }
                catch (Exception ex)
                {
                    Log("compx keyboard exception: " + ex.Message);
                }
                int wait = ok ? Math.Max(4000, Config.PollSeconds * 1000) : (present ? 2500 : 5000);
                if (!WaitAny(wait, _wakeCompx)) return;
            }
        }

        private void RemoveCompxDevice()
        {
            bool changed = false;
            lock (_lock)
            {
                if (_map.Remove(CompxKey)) changed = true;
                _lastLiveUtc.Remove(CompxKey);
            }
            if (changed)
            {
                Log("compx:kbd -> receiver removed");
                RaiseChanged();
            }
        }

        private void UpdateCompx(CompxQueryResult r)
        {
            bool changed = false;
            bool needSave = false;
            string noticeMsg = null;
            lock (_lock)
            {
                DeviceState d;
                bool isNew = !_map.TryGetValue(CompxKey, out d);
                if (isNew)
                {
                    d = new DeviceState();
                    d.Key = CompxKey;
                    d.IsExtra = true;
                    d.Kind = DeviceKind.Keyboard;
                    d.Via = "2.4G 接收器";
                    d.Name = "Compx 2.4G 键盘";
                    d.Note = "等待键盘唤醒";
                    d.Source = "内置 Compx / BY 2.4G 驱动";
                    d.VidPid = "3554:FA09";
                    _map[CompxKey] = d;
                    changed = true;
                }
                if (string.IsNullOrEmpty(d.VidPid)) { d.VidPid = "3554:FA09"; changed = true; }
                string newName = string.IsNullOrEmpty(_compxModelName) ? "Compx 2.4G 键盘" : _compxModelName;
                bool oldPct = d.HasPercent; int oldVal = d.Percent; bool oldLive = d.Live; bool oldCharging = d.Charging; bool oldConnected = d.Connected;
                string oldNote = d.Note; string oldName = d.Name;
                DateTime prevLive;
                bool hadPrevLive = _lastLiveUtc.TryGetValue(CompxKey, out prevLive);
                d.Source = "内置 Compx / BY 2.4G 驱动";
                d.Name = newName;
                d.Connected = true;
                d.Live = false;
                if (r.HasPercent)
                {
                    d.HasPercent = true;
                    d.Percent = r.Percent;
                    d.Charging = r.Charging;
                    d.Live = true;
                    d.UpdatedUtc = DateTime.UtcNow;
                    d.Note = "在线";
                    if (!oldLive && hadPrevLive && (DateTime.UtcNow - prevLive).TotalSeconds >= 20)
                    {
                        noticeMsg = d.Name + "\n已连接 · 当前电量 " + d.Percent + "%";
                    }
                    _lastLiveUtc[CompxKey] = DateTime.UtcNow;
                    if (!oldPct || oldVal != d.Percent) needSave = true;
                }
                else
                {
                    d.Note = string.IsNullOrEmpty(r.Detail) ? "接收器在线 · 等待键盘唤醒（按任意键）" : r.Detail;
                }
                if (oldPct != d.HasPercent || oldVal != d.Percent || oldLive != d.Live || oldNote != d.Note || oldCharging != d.Charging || oldConnected != d.Connected || oldName != d.Name)
                    changed = true;
                if (oldLive != d.Live || oldVal != d.Percent || oldNote != d.Note || oldName != d.Name)
                {
                    string modelTag = string.IsNullOrEmpty(r.ModelCode) ? "" : " | model=" + r.ModelCode + (r.ModelName.Length > 0 ? " (" + r.ModelName + ")" : " (unknown)");
                    Log("compx:kbd -> " + (r.HasPercent ? r.Percent + "%" : "no reading") + " | " + d.Note + modelTag);
                }
                if (needSave && (DateTime.UtcNow - _lastCacheSave).TotalSeconds > 10) SaveCache();
            }
            if (noticeMsg != null)
                EmitNotice(new ConnectionNotice { Key = CompxKey, Title = "设备已连接", Kind = DeviceKind.Keyboard, IsUpdate = false, Message = noticeMsg });
            if (changed) RaiseChanged();
        }

        // ------------------------------------------------------------------
        // 华为 USB MCU 配件（M-Pencil 手写笔 / 智能磁吸键盘）
        // 仅当机器存在开放接口 {dd0ebedb-f1d6-4cfa-acca-71e66d3178ca} 时由客户端上报状态。
        // ------------------------------------------------------------------

        private void HandleHuaweiMcu(HuaweiMcuState s)
        {
            if (s == null) return;
            bool changed = false;
            List<ConnectionNotice> notices = new List<ConnectionNotice>();
            lock (_lock)
            {
                if (!s.ChannelAvailable)
                {
                    bool removed = _map.Remove(HuaweiMcuPenKey);
                    removed = _map.Remove(HuaweiMcuKbdKey) || removed;
                    _lastLiveUtc.Remove(HuaweiMcuPenKey);
                    _lastLiveUtc.Remove(HuaweiMcuKbdKey);
                    if (removed)
                    {
                        changed = true;
                        Log("huawei mcu -> channel closed");
                    }
                }
                else
                {
                    if (s.PenSeen)
                    {
                        string name = HuaweiMcuProtocol.ResolvePenName(s.PenModuleId, s.PenFirmware);
                        string notice;
                        bool c = ApplyHuaweiMcuDeviceLocked(HuaweiMcuPenKey, name, DeviceKind.Pen,
                            s.PenHasBattery, s.PenBattery, s.PenCharging, true, false, out notice);
                        if (c) changed = true;
                        if (!string.IsNullOrEmpty(notice))
                            notices.Add(new ConnectionNotice { Key = HuaweiMcuPenKey, Title = "设备已连接", Kind = DeviceKind.Pen, IsUpdate = false, Message = notice });
                    }
                    else
                    {
                        if (_map.Remove(HuaweiMcuPenKey))
                        {
                            _lastLiveUtc.Remove(HuaweiMcuPenKey);
                            changed = true;
                            Log("huawei mcu: pen -> removed");
                        }
                    }

                    if (s.KbdSeen)
                    {
                        string name = HuaweiMcuProtocol.ResolveKeyboardName(s.KbdFirmware);
                        bool connected = s.KbdHasConnected ? s.KbdConnected : true;
                        bool detached = s.KbdHasDetached && s.KbdDetached;
                        string notice;
                        bool c = ApplyHuaweiMcuDeviceLocked(HuaweiMcuKbdKey, name, DeviceKind.Keyboard,
                            s.KbdHasBattery, s.KbdBattery, s.KbdCharging, connected, detached, out notice);
                        if (c) changed = true;
                        if (!string.IsNullOrEmpty(notice))
                            notices.Add(new ConnectionNotice { Key = HuaweiMcuKbdKey, Title = "设备已连接", Kind = DeviceKind.Keyboard, IsUpdate = false, Message = notice });
                    }
                    else
                    {
                        if (_map.Remove(HuaweiMcuKbdKey))
                        {
                            _lastLiveUtc.Remove(HuaweiMcuKbdKey);
                            changed = true;
                            Log("huawei mcu: keyboard -> removed");
                        }
                    }
                }
            }
            for (int i = 0; i < notices.Count; i++) EmitNotice(notices[i]);
            if (changed) RaiseChanged();
        }

        private bool ApplyHuaweiMcuDeviceLocked(string key, string name, DeviceKind kind,
            bool hasBattery, int percent, bool charging, bool connected, bool detached, out string noticeMsg)
        {
            noticeMsg = null;
            DeviceState d;
            bool isNew = !_map.TryGetValue(key, out d);
            if (isNew)
            {
                d = new DeviceState();
                d.Key = key;
                d.IsExtra = true;
                d.Via = "USB MCU 通道";
                d.Source = "华为 USB MCU 驱动";
                d.Note = "已连接，正在读取电量…";
                _map[key] = d;
            }

            bool oldPct = d.HasPercent; int oldVal = d.Percent; bool oldLive = d.Live;
            bool oldCharging = d.Charging; bool oldConnected = d.Connected;
            string oldNote = d.Note; string oldName = d.Name; string oldSource = d.Source; string oldVia = d.Via;
            DateTime prevLive;
            bool hadPrevLive = _lastLiveUtc.TryGetValue(key, out prevLive);

            d.Name = name;
            d.Kind = kind;
            d.Via = "USB MCU 通道";
            d.Source = "华为 USB MCU 驱动";
            d.Connected = connected;
            if (hasBattery)
            {
                d.HasPercent = true;
                d.Percent = Math.Max(0, Math.Min(100, percent));
                d.Charging = charging;
                d.Live = connected;
                d.UpdatedUtc = DateTime.UtcNow;
                if (!connected) d.Note = "未连接";
                else if (charging) d.Note = "正在充电";
                else if (detached) d.Note = "已分离 · 无线连接";
                else d.Note = "在线";
                if (connected)
                {
                    if (!oldLive && hadPrevLive && (DateTime.UtcNow - prevLive).TotalSeconds >= 20)
                        noticeMsg = d.Name + "\n已连接 · 当前电量 " + d.Percent + "%";
                    _lastLiveUtc[key] = DateTime.UtcNow;
                }
            }
            else
            {
                d.HasPercent = false;
                d.Percent = 0;
                d.Charging = false;
                d.Live = false;
                d.Note = connected ? "已连接，正在读取电量…" : "未连接";
            }

            bool changed = isNew || oldPct != d.HasPercent || oldVal != d.Percent || oldLive != d.Live
                || oldCharging != d.Charging || oldConnected != d.Connected || oldNote != d.Note
                || oldName != d.Name || oldSource != d.Source || oldVia != d.Via;
            if (changed)
            {
                string line = "huawei mcu: " + key + " -> " + (d.HasPercent ? d.Percent + "%" : "no reading") + " | " + d.Note;
                if (isNew || oldName != d.Name) line += " | " + d.Name;
                Log(line);
            }
            return changed;
        }

        // ------------------------------------------------------------------
        // 华为星跃鼠标 GT（CD28 / CD28S，GoPlay 协议）
        // ------------------------------------------------------------------

        public IHuaweiGtSession CreateGtSession()
        {
            lock (_lock)
            {
                if (_demoGt != null) return _demoGt;
            }
            return new HuaweiGtSession();
        }

        /// <summary>为已连接的华为 FreeBuds 耳机创建蓝牙 SPP 控制会话；演示设备返回内存演示会话。</summary>
        public IHuaweiBudsSession CreateHuaweiBudsSession(DeviceState d)
        {
            if (d == null) throw new InvalidOperationException("设备信息为空");
            string key = d.Key ?? "";
            if (key == "btcon:DEMO00000001") return new HuaweiBudsDemoSession();
            if (!key.StartsWith("btcon:", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("该设备不是蓝牙耳机，无法打开耳机设置");
            string hex = key.Substring(6);
            ulong addr;
            try { addr = Convert.ToUInt64(hex, 16); }
            catch { throw new InvalidOperationException("蓝牙地址格式无效：" + hex); }
            if (addr == 0) throw new InvalidOperationException("蓝牙地址无效");
            return new HuaweiBudsSession(addr, d.Name);
        }

        public bool IsGtDemo
        {
            get { lock (_lock) { return _demoGt != null; } }
        }

        private void HuaweiGtLoop()
        {
            if (!WaitAny(2600, _wakeGt)) return;
            while (true)
            {
                int wait = 4500;
                try
                {
                    if (GtUiBusy)
                    {
                        if (!WaitAny(600, _wakeGt)) return;
                        continue;
                    }
                    List<HidDeviceInfo> all = DeviceFinder.EnumerateHid();
                    GtBatteryInfo info = HuaweiGtBatteryQuery.Query(all);
                    UpdateHuaweiGt(info);
                    if (info.Found)
                        wait = !info.Awake ? 2500 : (info.Percent >= 0 ? Math.Max(4000, Config.PollSeconds * 500) : 2500);
                    else
                        wait = 5000;
                }
                catch (Exception ex)
                {
                    Log("huawei gt exception: " + ex.Message);
                }
                if (!WaitAny(wait, _wakeGt)) return;
            }
        }

        private void UpdateHuaweiGt(GtBatteryInfo info)
        {
            bool changed = false;
            string noticeKey = null;
            string noticeMsg = null;
            lock (_lock)
            {
                DeviceState d;
                bool exists = _map.TryGetValue(HuaweiGtKey, out d);
                if (!info.Found && !exists) return;
                if (!exists)
                {
                    d = new DeviceState();
                    d.Key = HuaweiGtKey;
                    d.IsExtra = true;
                    d.Kind = DeviceKind.Mouse;
                    d.Name = "华为星跃鼠标 GT";
                    _map[HuaweiGtKey] = d;
                    changed = true;
                }
                string oldName = d.Name; string oldNote = d.Note; bool oldPct = d.HasPercent; int oldVal = d.Percent;
                bool oldLive = d.Live; bool oldConnected = d.Connected; bool oldCharging = d.Charging;
                d.IsExtra = true;
                d.Kind = DeviceKind.Mouse;
                d.Source = "内置华为 GoPlay 协议驱动";
                if (!info.Found)
                {
                    d.Connected = false;
                    d.Live = false;
                    d.Note = "未检测到设备（USB / 星闪接收器）";
                }
                else
                {
                    string pidHex = info.ProductId.ToString("X4");
                    d.VidPid = "12D1:" + pidHex;
                    d.Name = GtProtocol.ProductNameForPid(info.ProductId);
                    d.Via = GtProtocol.IsDonglePid(info.ProductId) ? "星闪 · NearLink" : "USB 有线";
                    d.Connected = true;
                    d.Live = false;
                    if (info.Percent >= 0)
                    {
                        bool wasLive = oldLive && oldPct;
                        d.HasPercent = true;
                        d.Percent = info.Percent;
                        d.Charging = info.Charging;
                        d.Live = true;
                        d.UpdatedUtc = DateTime.UtcNow;
                        d.Note = info.Charging ? "在线 · 充电中 · 可进入「设备设置」" : "在线 · 可进入「设备设置」";
                        if (!wasLive && oldConnected)
                        {
                            DateTime prevLive;
                            if (_lastLiveUtc.TryGetValue(HuaweiGtKey, out prevLive)
                                && (DateTime.UtcNow - prevLive).TotalSeconds >= 20)
                            {
                                noticeKey = HuaweiGtKey;
                                noticeMsg = d.Name + "\n已连接 · 当前电量 " + d.Percent + "%";
                            }
                        }
                        _lastLiveUtc[HuaweiGtKey] = DateTime.UtcNow;
                    }
                    else if (!info.Awake)
                    {
                        d.Charging = false;
                        d.Live = false;
                        d.Note = "星闪接收器在线 · 鼠标休眠中（唤醒后可读取与设置）";
                    }
                    else
                    {
                        d.Charging = false;
                        d.Live = false;
                        d.Note = "设备已连接 · 等待读取电量";
                    }
                }
                if (oldName != d.Name || oldNote != d.Note || oldPct != d.HasPercent || oldVal != d.Percent
                    || oldLive != d.Live || oldConnected != d.Connected || oldCharging != d.Charging)
                {
                    changed = true;
                    Log("huawei:gt -> " + (d.HasPercent ? d.Percent + "%" : "no reading") + " | " + d.Name + " | " + d.Note);
                }
            }
            if (noticeKey != null)
                EmitNotice(new ConnectionNotice { Key = noticeKey, Title = "设备已连接", Kind = DeviceKind.Mouse, IsUpdate = false, Message = noticeMsg });
            if (changed) RaiseChanged();
        }

        /// <summary>演示模式：注入一台华为星跃鼠标 GT（专业版 · 星闪接收器），并启用内存设置会话。</summary>
        public void EnableDemoGt(int percent)
        {
            lock (_lock)
            {
                _demoGt = new GtDemoSession();
                DeviceState d = new DeviceState();
                d.Key = HuaweiGtKey;
                d.IsExtra = true;
                d.Kind = DeviceKind.Mouse;
                d.Name = "华为星跃鼠标 GT（专业版）";
                d.Via = "星闪 · NearLink";
                d.Source = "演示模式（非真实读数）";
                d.VidPid = "12D1:10DD";
                d.Connected = true;
                d.Live = true;
                d.HasPercent = true;
                d.Percent = Math.Max(1, Math.Min(100, percent));
                d.Charging = false;
                d.Note = "演示模式（非真实读数） · 可进入「设备设置」";
                d.UpdatedUtc = DateTime.UtcNow;
                _map[HuaweiGtKey] = d;
                _lastLiveUtc[HuaweiGtKey] = DateTime.UtcNow;
            }
            Log("demo: simulated HUAWEI Starry Mouse GT (CD28, dongle, " + percent + "%)");
            RaiseChanged();
        }

        // ------------------------------------------------------------------
        // 前行者 X87（EWEADN 2.4G 接收器，FF60 厂商通道）
        // ------------------------------------------------------------------

        public IEweadnSession CreateEweadnSession()
        {
            lock (_lock)
            {
                if (_demoEweadn != null) return _demoEweadn;
            }
            return new EweadnHidSession();
        }

        public bool IsEweadnDemo
        {
            get { lock (_lock) { return _demoEweadn != null; } }
        }

        /// <summary>演示模式：注入前行者 X87 键盘（演示数据），并启用内存设置会话。</summary>
        public void EnableDemoEweadn(int percent, bool withSocd)
        {
            lock (_lock)
            {
                _demoEweadn = new EweadnDemoSession(withSocd);
                DeviceState d;
                if (!_map.TryGetValue("eweadn:x87", out d))
                {
                    d = new DeviceState();
                    d.Key = "eweadn:x87";
                    d.Kind = DeviceKind.Keyboard;
                    _map["eweadn:x87"] = d;
                }
                d.Kind = DeviceKind.Keyboard;
                d.Name = "前行者 X87 键盘（演示）";
                d.Via = "2.4G 接收器";
                d.Source = "演示模式（非真实读数）";
                d.VidPid = "0C45:FEFE";
                d.Connected = true;
                d.Live = true;
                d.HasPercent = true;
                d.Percent = Math.Max(1, Math.Min(100, percent));
                d.Charging = false;
                d.Note = "演示模式（非真实读数） · 可进入「设备设置」";
                d.UpdatedUtc = DateTime.UtcNow;
                _lastLiveUtc["eweadn:x87"] = DateTime.UtcNow;
            }
            Log("demo: simulated EWEADN X87 keyboard (2.4G, " + percent + "%" + (withSocd ? ", socd" : "") + ")");
            RaiseChanged();
        }

        private void HubLoop()
        {
            if (!WaitAny(4000)) return;
            // 兼容引擎 --list 是外部进程（单次约 5 秒）；没有发现在线设备时降低扫描频率，避免频繁拉起子进程。
            int wait = 45000;
            while (true)
            {
                try
                {
                    List<BridgeDevice> list = BatteryHubBridge.Query(AppPaths.HubExePath);
                    // 兼容引擎扫描会抢占系统 BLE 广播通道，查询结束后重建内置 Apple BLE 监听器，避免收不到广播。
                    AppleBleReader.Restart();
                    ApplyBridge(list);
                    wait = (list != null && list.Count > 0) ? 45000 : 120000;
                }
                catch (Exception ex)
                {
                    wait = 120000;
                    Log("hub exception: " + ex.Message);
                }
                if (!WaitAny(wait)) return;
            }
        }

        /// <summary>
        /// HeadsetControl 4.3.0 兼容轮询：
        /// 仅对 BatteryHub / HeadsetControl 支持列表里可识别的 USB / 2.4G 耳机按 VID:PID 查询真实电量，
        /// 每轮最多查 2 台、单台 20 秒冷却、4.5 秒超时；查询失败或无电量字段时静默跳过，不伪造读数。
        /// </summary>
        private void HeadsetControlLoop()
        {
            if (!WaitAny(3500)) return;
            while (true)
            {
                try
                {
                    if (!_hscVersionLogged)
                    {
                        _hscVersionLogged = true;
                        string ver = HeadsetControlBridge.VersionLabel;
                        if (!File.Exists(AppPaths.HeadsetControlExePath)) ver += "（未找到 exe）";
                        Log("headsetcontrol compat loop started: " + ver + ", compat seed=" + CompatSupportCatalog.Shared.Count
                            + " models / " + CompatSupportCatalog.Shared.IdCount + " vid:pid (" + CompatSupportCatalog.Shared.LoadedFrom + ")");
                    }
                    List<string> keys = new List<string>();
                    List<string> vids = new List<string>();
                    List<string> names = new List<string>();
                    DateTime now = DateTime.UtcNow;
                    lock (_lock)
                    {
                        foreach (KeyValuePair<string, DeviceState> kv in _map)
                        {
                            DeviceState d = kv.Value;
                            if (d == null || !d.Connected || d.HasPercent || d.HasParts) continue;
                            if (d.Kind != DeviceKind.Headset) continue;
                            string key = d.Key ?? "";
                            if (!key.StartsWith("usbaudio:", StringComparison.OrdinalIgnoreCase)
                                && !key.StartsWith("ext:", StringComparison.OrdinalIgnoreCase)) continue;
                            string id = OnlineDriverIndex.ExtractVidPid(d.VidPid);
                            if (id.Length != 9) continue;
                            DateTime last;
                            if (_hscAttemptUtc.TryGetValue(key, out last) && (now - last).TotalSeconds < 20.0) continue;
                            keys.Add(key); vids.Add(id); names.Add(d.Name ?? "");
                        }
                    }
                    int queried = 0;
                    for (int i = 0; i < keys.Count && queried < 2; i++)
                    {
                        if (!CompatSupportCatalog.Shared.HasHeadsetControlMatch(vids[i], names[i])) continue;
                        lock (_lock) { _hscAttemptUtc[keys[i]] = DateTime.UtcNow; }
                        queried++;
                        HeadsetControlBattery bat = HeadsetControlBridge.QueryBattery(AppPaths.HeadsetControlExePath, vids[i], 4500);
                        if (!bat.Ok) continue;
                        bool updated = false;
                        lock (_lock)
                        {
                            DeviceState d;
                            if (!_map.TryGetValue(keys[i], out d) || d == null || !d.Connected || d.Kind != DeviceKind.Headset) continue;
                            // 其它引擎已提供更准确的分项电量（AirPods / JBL / 华为等）时不覆盖
                            if (d.HasPercent || d.HasParts) continue;
                            d.HasPercent = true;
                            d.Percent = Math.Max(0, Math.Min(100, bat.Level));
                            d.Charging = bat.Charging;
                            d.Live = true;
                            d.Connected = true;
                            d.UpdatedUtc = DateTime.UtcNow;
                            d.Note = "HeadsetControl 兼容（电量）";
                            updated = true;
                        }
                        if (updated)
                        {
                            Log("headsetcontrol battery: " + names[i] + " -> " + bat.Level + "% (" + vids[i] + ")");
                            try { SaveCache(); } catch { }
                            RaiseChanged();
                            EmitUpdateFor(keys[i]);
                        }
                    }
                    if (!WaitAny(12000, _wakeHsc)) return;
                }
                catch (Exception ex)
                {
                    Log("headsetcontrol loop exception: " + ex.Message);
                    if (!WaitAny(30000, _wakeHsc)) return;
                }
            }
        }

        // ------------------------------------------------------------------
        // 设备连接提醒（蓝牙设备由 BluetoothMonitor 触发；键鼠由轮询恢复触发）
        // ------------------------------------------------------------------

        private void EmitNotice(ConnectionNotice n)
        {
            Action<ConnectionNotice> h = ConnectionNotice;
            if (h == null) return;
            try { h(n); } catch { }
        }

        private string BuildNoticeMessageLocked(DeviceState d, bool pending)
        {
            string second;
            if (pending) second = "已连接，正在读取电量…";
            else if (d.HasPercent && d.Coarse)
            {
                second = "已连接 · 当前电量 ≈" + d.Percent + "% · 广播粗档位";
                if (d.Charging) second += d.ChargingInferred ? " · 充电中（按电量上升推断）" : (d.Percent >= 100 ? " · 充电完成 · 仍接电源" : " · 充电中");
            }
            else if (d.HasPercent)
                second = (!string.IsNullOrEmpty(d.Note) && d.Note.IndexOf('%') >= 0) ? d.Note : ("已连接 · 当前电量 " + d.Percent + "%");
            else if (d.HasHistoryValue)
                second = "已连接 · 上次电量 " + d.HistoryPercent + "%（非最新）";
            else if (d.Kind == DeviceKind.Speaker)
            {
                string note = !string.IsNullOrEmpty(d.Note) ? d.Note : "蓝牙音响";
                second = "已连接 · " + note;
            }
            else if (d.Key != null && d.Key.StartsWith("usbaudio:", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(d.Note))
                second = "已连接 · " + d.Note;
            else if (d.Key != null && d.Key.StartsWith("ext:", StringComparison.OrdinalIgnoreCase))
                second = "已自动识别 · " + (string.IsNullOrEmpty(d.Note) ? "已匹配驱动与设备资料" : d.Note);
            else second = "已连接";
            return d.Name + "\n" + second;
        }

        /// <summary>连接弹窗打开期间实时取该设备的最新展示文案，避免弹窗电量与主界面/任务栏不一致。</summary>
        public bool TryGetLiveNoticeMessage(string key, out string message, out DeviceKind kind)
        {
            message = null;
            kind = DeviceKind.Other;
            if (string.IsNullOrEmpty(key)) return false;
            lock (_lock)
            {
                DeviceState d;
                // 设备在轮询间隙休眠时 Connected 会短暂变成 false，但界面（主界面/任务栏）仍显示最后一次电量；
                // 弹窗同步不能因此停住，否则弹窗会停在旧电量，与任务栏/主界面不一致。
                if (!_map.TryGetValue(key, out d) || string.IsNullOrEmpty(d.Name))
                    return false;
                if (!d.Connected && !d.HasPercent) return false;
                bool pending = !d.HasPercent && !string.IsNullOrEmpty(d.Note)
                    && d.Note.IndexOf("正在读取", StringComparison.Ordinal) >= 0;
                message = BuildNoticeMessageLocked(d, pending);
                if (d.HasPercent && !string.IsNullOrEmpty(d.Source) && d.Source.IndexOf("演示", StringComparison.Ordinal) >= 0
                    && message.IndexOf("演示数据", StringComparison.Ordinal) < 0)
                    message += "（演示数据）";
                kind = d.Kind;
                return true;
            }
        }

        private void EmitUpdateFor(string key)
        {
            string msg = null;
            DeviceKind kind = DeviceKind.Other;
            lock (_lock)
            {
                DeviceState d;
                if (_map.TryGetValue(key, out d) && d.Connected && _activeNoticeKey == key)
                {
                    kind = d.Kind;
                    msg = BuildNoticeMessageLocked(d, false);
                }
            }
            if (msg != null)
                EmitNotice(new ConnectionNotice { Key = key, Title = "设备已连接", Kind = kind, IsUpdate = true, Message = msg });
        }

        private static string CompactDeviceName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string low = s.ToLowerInvariant()
                .Replace("huawei", "").Replace("华为", "")
                .Replace("apple", "").Replace("苹果", "")
                .Replace("sony", "").Replace("索尼", "");
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < low.Length; i++)
            {
                char c = low[i];
                if (char.IsLetterOrDigit(c)) sb.Append(c);
            }
            return sb.ToString();
        }

        private static bool SameDeviceName(string a, string b)
        {
            string x = CompactDeviceName(a);
            string y = CompactDeviceName(b);
            if (x.Length == 0 || y.Length == 0) return false;
            if (x == y) return true;
            if (x.Length >= 6 && y.Length >= 6 && (x.Contains(y) || y.Contains(x))) return true;
            return false;
        }

        private static string NormalizeBluetoothName(string raw)
        {
            string name = (raw ?? "").Trim();
            if (name.Length == 0) return "蓝牙设备";
            string low = name.ToLowerInvariant();
            if (low.Contains("freebuds") || low.Contains("freeclip") || low.Contains("flypods"))
            {
                string model = name;
                if (model.StartsWith("HUAWEI ", StringComparison.OrdinalIgnoreCase)) model = model.Substring(7).Trim();
                else if (model.StartsWith("HUAWEI", StringComparison.OrdinalIgnoreCase)) model = model.Substring(6).Trim();
                if (model.StartsWith("华为", StringComparison.Ordinal)) model = model.Substring(2).Trim();
                if (model.Length == 0) model = "FreeBuds";
                return "华为 " + model;
            }
            if (low.Contains("airpods") || low.Contains("beats") || low.Contains("powerbeats"))
            {
                // 去掉 Windows 的「- Find My」/兼容引擎的「（附近广播）」后缀；避免同一副耳机出现两张卡片。
                string cleaned = AppleBleProtocol.CleanName(name);
                return cleaned.Length > 0 ? cleaned : name;
            }
            if (low.StartsWith("wi-") || low.StartsWith("wh-") || low.StartsWith("wf-") || low.StartsWith("mdr-") || low.Contains("linkbuds"))
            {
                if (low.StartsWith("sony") || low.StartsWith("索尼")) return name;
                return "索尼 " + name;
            }
            return name;
        }

        /// <summary>
        /// v18.28：跨品牌蓝牙设备身份解析。依次依据硬件 PID（Apple）、名称线索（华为 FreeBuds/FreeClip、JBL 音响、索尼 WI-SP500、AirPods）、
        /// 硬件厂商 VID（BTHENUM 的 VID&0001XXXX，如索尼 0x0094、华为 0x027D）和按蓝牙地址记住的历史身份，
        /// 让耳机即使被改名（在手机/电脑上改蓝牙名称）也尽量保持原来的品牌、型号、图标与适配入口。
        /// </summary>
        internal static string ResolveBluetoothIdentity(string addressHex, string rawName, out int applePid)
        {
            applePid = 0;
            string addr = WindowsBluetoothBattery.NormalizeAddress(addressHex);
            string normalized = NormalizeBluetoothName(rawName);
            if (addr == null || addr.Length != 12) return normalized;

            // 1) Apple：按 BTHENUM 的 Apple 硬件 PID，最准确（改名也有效）
            ApplePairedInfo apple = ApplePairedCatalog.Lookup(addr);
            if (apple != null && apple.IsKnown)
            {
                applePid = apple.Pid;
                string canon = apple.ModelName;
                BluetoothIdentityCatalog.Remember(addr, "Apple", canon, apple.Pid);
                return canon;
            }

            // 2) 名称本身已经能明确识别品牌/型号：采用名称，并记住该蓝牙地址对应的身份
            if (AppleBleProtocol.IsAppleAudioName(rawName) || AppleBleProtocol.IsAppleAudioName(normalized))
            {
                BluetoothIdentity oldApple = BluetoothIdentityCatalog.LookupMemory(addr);
                if (oldApple != null && oldApple.Brand == "Apple" && oldApple.ApplePid > 0)
                {
                    applePid = oldApple.ApplePid;
                    string pc = AppleBleProtocol.CanonicalNameForPid(applePid);
                    if (!string.IsNullOrEmpty(pc))
                    {
                        BluetoothIdentityCatalog.Remember(addr, "Apple", pc, applePid);
                        return pc;
                    }
                }
                BluetoothIdentityCatalog.Remember(addr, "Apple", normalized, 0);
                return normalized;
            }
            if (HuaweiBudsDriver.IsHuaweiBudsName(rawName) || HuaweiBudsDriver.IsHuaweiBudsName(normalized))
            {
                BluetoothIdentityCatalog.Remember(addr, "华为", normalized, 0);
                return normalized;
            }
            JblSpeakerModel jbl = null;
            try { jbl = JblCatalog.MatchSpeaker(normalized); } catch { }
            if (jbl != null)
            {
                BluetoothIdentityCatalog.Remember(addr, "JBL", normalized, 0);
                return normalized;
            }
            if (IconPainter.IsSonyWisp500Name(rawName) || IconPainter.IsSonyWisp500Name(normalized))
            {
                BluetoothIdentityCatalog.Remember(addr, "索尼", normalized, 0);
                return normalized;
            }

            // 3) 名称看不出品牌：看硬件厂商 VID（BTHENUM 的 _VID&0001XXXX，如索尼 0x0094）
            BluetoothHardwareVendor hv = BluetoothIdentityCatalog.LookupHardware(addr);
            BluetoothIdentity mem = BluetoothIdentityCatalog.LookupMemory(addr);
            if (hv != null && !string.IsNullOrEmpty(hv.Brand))
            {
                if (hv.Brand == "Apple")
                {
                    if (mem != null && mem.ApplePid > 0)
                    {
                        applePid = mem.ApplePid;
                        string pc = AppleBleProtocol.CanonicalNameForPid(applePid);
                        if (!string.IsNullOrEmpty(pc)) return pc;
                        if (!string.IsNullOrEmpty(mem.CanonicalName)) return mem.CanonicalName;
                    }
                    return normalized;
                }
                if (mem != null && mem.Brand == hv.Brand && !string.IsNullOrEmpty(mem.CanonicalName)) return mem.CanonicalName;
                if (hv.Brand == "索尼")
                {
                    string low = normalized.ToLowerInvariant();
                    if (normalized.StartsWith("索尼", StringComparison.Ordinal) || low.StartsWith("sony")
                        || low.StartsWith("wi-") || low.StartsWith("wh-") || low.StartsWith("wf-") || low.StartsWith("mdr-")
                        || low.Contains("linkbuds")) return normalized;
                    return "索尼 " + normalized;
                }
                if (hv.Brand == "华为")
                {
                    if (normalized.StartsWith("华为", StringComparison.Ordinal) || normalized.StartsWith("HUAWEI", StringComparison.OrdinalIgnoreCase)
                        || normalized.StartsWith("freebuds", StringComparison.OrdinalIgnoreCase)) return normalized;
                    return "华为 " + normalized;
                }
                return normalized;
            }

            // 4) 名称和 VID 都认不出时，沿用该蓝牙地址上次成功识别的品牌/型号（例如之前叫 HUAWEI FreeBuds Pro 2，后来改名）
            if (mem != null && !string.IsNullOrEmpty(mem.CanonicalName))
            {
                applePid = mem.ApplePid;
                return mem.CanonicalName;
            }
            return normalized;
        }

        private static string FormatHubDetail(string detail)
        {
            if (string.IsNullOrEmpty(detail)) return "";
            string s = detail.Replace("\u26A1", "").Replace("\uFE0F", "").Trim();
            // 去掉 BatteryHub 的协议后缀标记（如 " · AAP"）
            int dot = s.LastIndexOf(" \u00B7 ", StringComparison.Ordinal);
            if (dot > 0)
            {
                string tail = s.Substring(dot + 3).Trim();
                bool allTag = tail.Length > 0 && tail.Length <= 8;
                for (int i = 0; allTag && i < tail.Length; i++)
                    if (!char.IsLetter(tail[i])) allTag = false;
                if (allTag) s = s.Substring(0, dot).Trim();
            }
            if (s.Length == 0) return "";
            string[] parts = s.Split(new char[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> outp = new List<string>();
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Length == 0) continue;
                string item = p;
                if (p.StartsWith("L ", StringComparison.OrdinalIgnoreCase)) item = "左耳 " + p.Substring(2).Trim();
                else if (p.StartsWith("R ", StringComparison.OrdinalIgnoreCase)) item = "右耳 " + p.Substring(2).Trim();
                else if (p.StartsWith("case ", StringComparison.OrdinalIgnoreCase)) item = "充电盒 " + p.Substring(5).Trim();
                // 丢弃没有数字的占位项（例如左耳未取下时的 "--"）
                bool hasDigit = false;
                for (int k = 0; k < item.Length; k++) if (char.IsDigit(item[k])) { hasDigit = true; break; }
                if (!hasDigit) continue;
                outp.Add(item);
            }
            return string.Join(" · ", outp.ToArray());
        }

        private static string SpeakerNoteForProfile(DeviceProfile p)
        {
            if (p != null && p.HasFacts() && !string.IsNullOrEmpty(p.Summary)) return p.Summary;
            return "蓝牙音响";
        }

        private static string SpeakerPendingNote(DeviceProfile p)
        {
            if (p != null && p.HasFacts() && !string.IsNullOrEmpty(p.Summary)) return p.Summary;
            return "蓝牙音响 · 正在联网检索资料…";
        }

        /// <summary>蓝牙音响：后台联网检索资料（已有型号参数或 24 小时内检索过则不重复），完成后刷新卡片。</summary>
        private void EnsureSpeakerProfileAsync(string key, string name)
        {
            EnsureAudioProfileAsync(key, name, DeviceKind.Speaker);
        }

        /// <summary>v18.68.1：记录一个仅用于插件自动匹配的设备名称线索（不生成界面卡片）。返回是否新增。</summary>
        private bool AddPluginDiscoveryHintLocked(string name, DeviceKind kind)
        {
            string n = (name ?? "").Trim();
            if (n.Length == 0) return false;
            string k = "hint:" + n.ToLowerInvariant();
            if (_pluginDiscoveryHints.ContainsKey(k)) return false;
            if (_pluginDiscoveryHints.Count >= 32) return false;
            DeviceState h = new DeviceState();
            h.Key = k;
            h.Name = n;
            h.Kind = kind;
            h.Connected = true;
            h.Source = "plugin-hint";
            _pluginDiscoveryHints[k] = h;
            return true;
        }

        /// <summary>v18.68.1：给插件自动匹配用的名称线索快照（只包含对应插件尚未安装的条目）。</summary>
        public List<DeviceState> PluginDiscoveryHintsSnapshot()
        {
            List<DeviceState> list = new List<DeviceState>();
            lock (_lock)
            {
                foreach (KeyValuePair<string, DeviceState> kv in _pluginDiscoveryHints)
                {
                    DeviceState h = kv.Value;
                    if (h == null) continue;
                    try
                    {
                        string pid = PluginManager.PluginIdForDevice(h);
                        if (pid.Length > 0 && PluginManager.Shared.IsInstalled(pid)) continue;
                    }
                    catch { }
                    list.Add(h.Clone());
                }
            }
            return list;
        }

        /// <summary>
        /// v18.68：统一的设备自动适配入口——任何已连接设备（耳机、音响、键鼠、手柄、其他外设），
        /// 都会按需后台补充型号资料与驱动/客户端信息；同一设备 15 分钟内最多触发一次，失败也不会刷请求。
        /// 插件匹配与安装由 BatteryAppContext 的 EnsurePluginsForState 同步触发。
        /// </summary>
        public void EnsureAdaptationForDevices(List<DeviceState> devices)
        {
            if (devices == null || devices.Count == 0) return;
            DateTime now = DateTime.UtcNow;
            for (int i = 0; i < devices.Count; i++)
            {
                DeviceState d = devices[i];
                if (d == null) continue;
                string name = (d.Name ?? "").Trim();
                if (name.Length == 0) continue;
                string token = d.Key + "|" + name + "|" + ((int)d.Kind);
                lock (_lock)
                {
                    if (_removedKeys.Contains(d.Key)) continue;
                    DateTime last;
                    if (_adaptationAttemptUtc.TryGetValue(token, out last) && (now - last).TotalMinutes < 15.0) continue;
                    _adaptationAttemptUtc[token] = now;
                }
                // 资料与驱动都走后台线程，不阻塞界面；内部有 24 小时本地缓存与 20 秒连接冷却。
                // 插件发布过精确资料（如小度按 description.xml 识别的型号，PluginIcon 非空）时，
                // 不再用通用网页搜索结果覆盖插件资料/驱动，避免把“小度智能音箱 2S”错写成通用蓝牙音响参数。
                DeviceProfile prof = d.Profile;
                bool pluginOwnedProfile = !string.IsNullOrEmpty(d.PluginIcon) && prof != null && prof.HasFacts();
                bool needsDriver = DeviceProfileStore.NeedsDriverLookup(prof);
                if (d.Key != null && d.Key.StartsWith("ext:", StringComparison.OrdinalIgnoreCase))
                {
                    // 外接设备：连接时已用 PnP + 在线驱动索引即时生成名称/硬件 ID/驱动/资料来源；
                    // 未命中专用驱动时后台自动用「厂商名 + 通用名 + 硬件 ID」联网查找，不拿通用名称覆盖已识别的硬件信息。
                    if (!pluginOwnedProfile && needsDriver)
                        EnsureAudioDriverAsync(d.Key, name, d.Kind);
                    continue;
                }
                if (!pluginOwnedProfile) EnsureAudioProfileAsync(d.Key, name, d.Kind);
                if (!pluginOwnedProfile && needsDriver)
                    EnsureAudioDriverAsync(d.Key, name, d.Kind);
            }
        }

        /// <summary>任何已连接设备：后台补充型号规格资料（已有型号参数或 24 小时内检索过则不重复）。</summary>
        private void EnsureAudioProfileAsync(string key, string name, DeviceKind kind)
        {
            lock (_lock)
            {
                if (_profileEnsureBusy.Contains(key) || _removedKeys.Contains(key)) return;
                _profileEnsureBusy.Add(key);
            }
            DeviceProfileStore.Shared.EnsureProfileAsync(name, kind, delegate(DeviceProfile p)
            {
                lock (_lock) { _profileEnsureBusy.Remove(key); }
                if (p == null) return;
                if (key.StartsWith("usbaudio:", StringComparison.OrdinalIgnoreCase))
                {
                    p = AudioAdaptationCatalog.AsUsbAudioProfile(p, kind);
                    // v1.0.3：西伯利亚各版本驱动不通用，资料由型号目录权威给出；网页检索不能把标准版 K03S 猜成 2000mAh 或 X HUB 型号
                    string xibId = XiberiaDevices.VidPidFromKey(key);
                    if (XiberiaDevices.IsXiberiaName(name) || XiberiaDevices.IsKnownHardwareId(xibId))
                    {
                        DeviceProfile bp = AudioAdaptationCatalog.BuildProfile(name, kind, kind == DeviceKind.Speaker ? "USB 音响" : "USB / 2.4G 耳机");
                        if (bp != null) p = XiberiaDevices.EnrichProfile(bp, name, xibId);
                    }
                    else if (p != null && !p.HasFacts())
                    {
                        DeviceProfile bp = AudioAdaptationCatalog.BuildProfile(name, kind, kind == DeviceKind.Speaker ? "USB 音响" : "USB / 2.4G 耳机");
                        if (bp != null) p = bp;
                    }
                    try { CompatSupportCatalog.Shared.EnrichProfile(p, XiberiaDevices.VidPidFromKey(key), name, kind); } catch { }
                }
                bool changed = false;
                lock (_lock)
                {
                    DeviceState d;
                    if (!_map.TryGetValue(key, out d) || _removedKeys.Contains(key) || d.Kind != kind) return;
                    // 插件已发布的精确资料优先级最高，后台通用联网检索不得覆盖
                    if (!string.IsNullOrEmpty(d.PluginIcon) && d.Profile != null && d.Profile.HasFacts()) return;
                    string oldSig = d.Profile != null ? d.Profile.Signature() : "";
                    if (oldSig != p.Signature())
                    {
                        d.Profile = p;
                        changed = true;
                    }
                    if (kind == DeviceKind.Speaker && d.Connected)
                    {
                        string note = SpeakerNoteForProfile(p);
                        if (!string.IsNullOrEmpty(note) && d.Note != note && (d.Note == "已连接" || d.Note == "蓝牙音响" || d.Note.StartsWith("蓝牙音响", StringComparison.Ordinal) || d.Note.IndexOf("正在联网", StringComparison.Ordinal) >= 0))
                        {
                            d.Note = note;
                            changed = true;
                        }
                    }
                }
                if (changed)
                {
                    Log("device profile updated: " + name + " -> " + (p.HasFacts() ? p.Summary : "无结构化参数"));
                    RaiseChanged();
                    EmitUpdateFor(key);
                }
            }, Log);
        }

        /// <summary>任何已连接设备：联网查找官方驱动/客户端页面并更新适配资料。</summary>
        private void EnsureAudioDriverAsync(string key, string name, DeviceKind kind)
        {
            string lookupVidPid = "";
            string lookupBrand = "";
            lock (_lock)
            {
                DeviceState cur;
                if (_map.TryGetValue(key, out cur) && cur != null)
                {
                    if (!string.IsNullOrEmpty(cur.VidPid)) lookupVidPid = cur.VidPid;
                    if (cur.Profile != null && !string.IsNullOrEmpty(cur.Profile.Brand)) lookupBrand = cur.Profile.Brand;
                }
            }
            if (string.IsNullOrEmpty(lookupVidPid)) lookupVidPid = XiberiaDevices.VidPidFromKey(key);
            DeviceProfileStore.Shared.EnsureDriverLookupAsync(name, kind, lookupVidPid, false, delegate(DeviceProfile p)
            {
                if (p == null) return;
                if (key.StartsWith("usbaudio:", StringComparison.OrdinalIgnoreCase))
                {
                    p = AudioAdaptationCatalog.AsUsbAudioProfile(p, kind);
                    string xibId = XiberiaDevices.VidPidFromKey(key);
                    if (XiberiaDevices.IsXiberiaName(name) || XiberiaDevices.IsKnownHardwareId(xibId))
                    {
                        DeviceProfile bp = AudioAdaptationCatalog.BuildProfile(name, kind, kind == DeviceKind.Speaker ? "USB 音响" : "USB / 2.4G 耳机");
                        if (bp != null) p = XiberiaDevices.EnrichProfile(bp, name, xibId);
                    }
                    try { CompatSupportCatalog.Shared.EnrichProfile(p, lookupVidPid, name, kind); } catch { }
                }
                else if (key.StartsWith("ext:", StringComparison.OrdinalIgnoreCase))
                {
                    DeviceProfile existingExt = null;
                    lock (_lock) { DeviceState cur; if (_map.TryGetValue(key, out cur)) existingExt = cur.Profile; }
                    p = ExternalDeviceCatalog.MergeExternalFacts(existingExt, p);
                }
                bool changed = false;
                lock (_lock)
                {
                    DeviceState d;
                    if (!_map.TryGetValue(key, out d) || _removedKeys.Contains(key) || d.Kind != kind) return;
                    if (!string.IsNullOrEmpty(d.PluginIcon) && d.Profile != null && d.Profile.HasFacts()) return;
                    string oldSig = d.Profile != null ? d.Profile.Signature() : "";
                    if (oldSig != p.Signature())
                    {
                        d.Profile = p;
                        changed = true;
                    }
                }
                if (changed)
                {
                    Log("driver info updated: " + name + " -> " + p.DriverName + " / " + p.DriverStatus);
                    RaiseChanged();
                    EmitUpdateFor(key);
                }
            }, Log, lookupBrand);
        }

        /// <summary>手动联网检索结束后，把最新资料同步到主界面卡片并触发重绘（所有设备类型）。</summary>
        public void RefreshDeviceProfiles()
        {
            bool any = false;
            lock (_lock)
            {
                foreach (KeyValuePair<string, DeviceState> kv in _map)
                {
                    DeviceState d = kv.Value;
                    if (_removedKeys.Contains(d.Key)) continue;
                    if (!string.IsNullOrEmpty(d.PluginIcon) && d.Profile != null && d.Profile.HasFacts()) continue;
                    DeviceProfile p = d.Kind == DeviceKind.Speaker
                        ? DeviceProfileStore.Shared.Lookup(d.Name, true)
                        : DeviceProfileStore.Shared.GetOrCreateBasic(d.Name, d.Kind);
                    if (p == null) p = DeviceProfileStore.Shared.GetOrCreateBasic(d.Name, d.Kind);
                    if (d.Key != null && d.Key.StartsWith("usbaudio:", StringComparison.OrdinalIgnoreCase))
                    {
                        string xibId = XiberiaDevices.VidPidFromKey(d.Key);
                        if (XiberiaDevices.IsXiberiaName(d.Name) || XiberiaDevices.IsKnownHardwareId(xibId))
                        {
                            DeviceProfile xp = AudioAdaptationCatalog.BuildProfile(d.Name, d.Kind, d.Kind == DeviceKind.Speaker ? "USB 音响" : "USB / 2.4G 耳机");
                            if (xp != null) p = XiberiaDevices.EnrichProfile(xp, d.Name, xibId);
                        }
                    }
                    if (p != null && d.Key != null && d.Key.StartsWith("ext:", StringComparison.OrdinalIgnoreCase))
                        p = ExternalDeviceCatalog.MergeExternalFacts(d.Profile, p);
                    if (p != null)
                    {
                        string oldSig = d.Profile != null ? d.Profile.Signature() : "";
                        if (oldSig != p.Signature()) { d.Profile = p; any = true; }
                        if (d.Connected && d.Kind == DeviceKind.Speaker)
                        {
                            string note = SpeakerNoteForProfile(p);
                            if (!string.IsNullOrEmpty(note) && d.Note != note) { d.Note = note; any = true; }
                        }
                    }
                }
            }
            if (any) RaiseChanged();
        }

        // ───────────────────────── 通用 USB / 2.4G 音频设备（USB 音频耳机 / 音响）─────────────────────────

        /// <summary>
        /// v1.0.1：后台低频轮询活动 USB 音频端点，识别所有免驱 USB 耳机 / 2.4G 接收器耳机 / USB 音响；
        /// 只维护连接卡片、连接弹窗与适配资料/驱动检索，通用 USB 音频没有标准电量协议时不伪造电量。
        /// </summary>
        private void UsbAudioLoop()
        {
            while (true)
            {
                try { HandleUsbAudioDevices(UsbAudioDeviceFinder.EnumeratePresent()); }
                catch (Exception ex) { Log("usb audio exception: " + ex.Message); }
                // v18.69.0：常态 800ms 轻量读注册表；设备变化/唤醒后的 12 秒窗口内改用 200ms 快速轮询
                if (!WaitAny(IsFastPolling() ? 200 : 800, _wakeUsbAudio)) return;
            }
        }

        private void HandleUsbAudioDevices(List<UsbAudioDeviceInfo> list)
        {
            if (list == null) list = new List<UsbAudioDeviceInfo>();
            bool changed = false;
            List<string> newKeys = new List<string>();
            List<string> newNames = new List<string>();
            List<DeviceKind> newKinds = new List<DeviceKind>();
            List<string> newVidPids = new List<string>();
            List<string> removedLog = new List<string>();
            lock (_lock)
            {
                HashSet<string> present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < list.Count; i++)
                {
                    UsbAudioDeviceInfo info = list[i];
                    if (info == null || string.IsNullOrEmpty(info.Key)) continue;
                    present.Add(info.Key);
                    // 用户手动移除过的设备：本次连接期间保持隐藏，拔出后清除标记，下次插入重新识别并弹窗
                    if (_removedKeys.Contains(info.Key)) continue;
                    DeviceKind kind = info.HasCapture ? DeviceKind.Headset : DeviceKind.Speaker;
                    string via = "USB / 2.4G 接收器";
                    string note = "免驱音频 · 暂无电量";
                    string category = kind == DeviceKind.Speaker ? "USB 音响" : "USB / 2.4G 耳机";
                    DeviceState d;
                    if (!_map.TryGetValue(info.Key, out d))
                    {
                        d = new DeviceState();
                        d.Key = info.Key;
                        d.Name = string.IsNullOrEmpty(info.Name) ? "USB 音频设备" : info.Name;
                        d.Kind = kind;
                        d.IsExtra = true;
                        d.Via = via;
                        d.Note = note;
                        d.Source = "USB 音频设备监听";
                        d.VidPid = info.VidPid;
                        d.Connected = true;
                        d.Live = false;
                        d.HasPercent = false;
                        d.Percent = 0;
                        d.Charging = false;
                        d.Profile = AudioAdaptationCatalog.BuildProfile(d.Name, kind, category);
                        XiberiaModel xibModel = XiberiaDevices.Identify(d.Name, info.VidPid);
                        if (xibModel != null)
                        {
                            d.Profile = XiberiaDevices.EnrichProfile(d.Profile, d.Name, info.VidPid);
                            string xibNote = XiberiaDevices.CardNote(d.Name, info.VidPid, note);
                            if (!string.IsNullOrEmpty(xibNote)) d.Note = xibNote;
                        }
                        try { CompatSupportCatalog.Shared.EnrichProfile(d.Profile, info.VidPid, d.Name, kind); } catch { }
                        d.UpdatedUtc = DateTime.UtcNow;
                        _map[d.Key] = d;
                        changed = true;
                        _activeNoticeKey = d.Key;
                        newKeys.Add(d.Key);
                        newNames.Add(d.Name);
                        newKinds.Add(kind);
                        newVidPids.Add(info.VidPid);
                    }
                    else
                    {
                        bool itemChanged = false;
                        string name = string.IsNullOrEmpty(info.Name) ? "USB 音频设备" : info.Name;
                        if (d.Name != name) { d.Name = name; itemChanged = true; }
                        if (d.Kind != kind) { d.Kind = kind; itemChanged = true; }
                        if (d.Via != via) { d.Via = via; itemChanged = true; }
                        if (d.Source != "USB 音频设备监听") { d.Source = "USB 音频设备监听"; itemChanged = true; }
                        if (d.VidPid != info.VidPid) { d.VidPid = info.VidPid; itemChanged = true; }
                        if (!d.Connected) { d.Connected = true; itemChanged = true; }
                        if (string.IsNullOrEmpty(d.Note)) { d.Note = note; itemChanged = true; }
                        if (d.Profile == null)
                        {
                            d.Profile = AudioAdaptationCatalog.BuildProfile(name, kind, category);
                            itemChanged = true;
                        }
                        if (d.Profile != null)
                        {
                            string oldCompatSig = d.Profile.Signature();
                            try
                            {
                                if (CompatSupportCatalog.Shared.EnrichProfile(d.Profile, info.VidPid, name, kind)
                                    && d.Profile.Signature() != oldCompatSig) itemChanged = true;
                            }
                            catch { }
                        }
                        XiberiaModel xibModel = XiberiaDevices.Identify(name, info.VidPid);
                        if (xibModel != null)
                        {
                            DeviceProfile xibProfile = AudioAdaptationCatalog.BuildProfile(name, kind, category);
                            if (xibProfile != null) xibProfile = XiberiaDevices.EnrichProfile(xibProfile, name, info.VidPid);
                            string oldSig = d.Profile != null ? d.Profile.Signature() : "";
                            if (xibProfile != null && oldSig != xibProfile.Signature())
                            {
                                d.Profile = xibProfile;
                                itemChanged = true;
                            }
                            string xibNote = XiberiaDevices.CardNote(name, info.VidPid, note);
                            if (!string.IsNullOrEmpty(xibNote) && d.Note != xibNote)
                            {
                                d.Note = xibNote;
                                itemChanged = true;
                            }
                        }
                        if (itemChanged) changed = true;
                    }
                }
                // 已拔出 / 关闭的 USB 音频设备：移除卡片；若用户曾手动移除，清除隐藏标记等待下次重新插入
                List<string> gone = new List<string>();
                foreach (KeyValuePair<string, DeviceState> kv in _map)
                    if (kv.Key.StartsWith("usbaudio:", StringComparison.OrdinalIgnoreCase) && !present.Contains(kv.Key))
                        gone.Add(kv.Key);
                foreach (string rk in _removedKeys)
                    if (rk.StartsWith("usbaudio:", StringComparison.OrdinalIgnoreCase) && !present.Contains(rk) && !gone.Contains(rk))
                        gone.Add(rk);
                for (int i = 0; i < gone.Count; i++)
                {
                    string gk = gone[i];
                    if (_removedKeys.Contains(gk)) { ClearRemovedKeyLocked(gk); removedLog.Add(gk + " (removed marker cleared)"); }
                    DeviceState old;
                    if (_map.TryGetValue(gk, out old))
                    {
                        removedLog.Add((old.Name ?? "") + " [" + gk + "]");
                        _map.Remove(gk);
                        changed = true;
                    }
                }
            }
            if (changed) RaiseChanged();
            if (newKeys.Count > 0) { try { _wakeHsc.Set(); } catch { } }
            for (int i = 0; i < newKeys.Count; i++)
            {
                Log("usb audio connected: " + newNames[i] + " (" + newVidPids[i] + ") [" + newKeys[i] + "]");
                EmitNotice(new ConnectionNotice
                {
                    Key = newKeys[i],
                    Title = "设备已连接",
                    Kind = newKinds[i],
                    IsUpdate = false,
                    Message = newNames[i] + "\n已连接 · " + (XiberiaDevices.CardNote(newNames[i], newVidPids[i], "USB / 2.4G 接收器 · 免驱音频 · 暂无电量") ?? "免驱音频")
                });
            }
            for (int i = 0; i < removedLog.Count; i++) Log("usb audio removed: " + removedLog[i]);
        }

        // ───────────────────────── 通用外接设备（USB / 2.4G 接收器 / HID 等 PnP 外设）─────────────────────────

        /// <summary>
        /// v1.0.2：自动发现任意外接即插即用设备（USB 外接设备、2.4G/HID 接收器、手柄、摄像头、存储、手机等），
        /// 按物理 USB 设备聚合，识别后即时建卡、弹窗并匹配在线驱动索引与设备资料；已由专用通道管理的设备不重复显示。
        /// </summary>
        private void ExternalDeviceLoop()
        {
            while (true)
            {
                try { HandleExternalDevices(ExternalDeviceFinder.EnumeratePresent()); }
                catch (Exception ex) { Log("external device exception: " + ex.Message); }
                // v18.69.0：常态 1800ms；热插拔/唤醒后的快速窗口内 550ms，及时抓住分步就绪的 PnP 节点
                if (!WaitAny(IsFastPolling() ? 550 : 1800, _wakeExternal)) return;
            }
        }

        private void HandleExternalDevices(List<ExternalDeviceInfo> list)
        {
            if (list == null) list = new List<ExternalDeviceInfo>();
            HashSet<string> audioVidPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                List<UsbAudioDeviceInfo> audios = UsbAudioDeviceFinder.EnumeratePresent();
                for (int i = 0; i < audios.Count; i++)
                    if (audios[i] != null && !string.IsNullOrEmpty(audios[i].VidPid)) audioVidPids.Add(audios[i].VidPid);
            }
            catch { }

            // 前行者 X87 2.4G 接收器是一拖二的复合 USB 设备：0C45:FEFE 是厂商控制接口（由内置 EWEADN 驱动建卡），
            // 0C45:8006 是同一接收器的 HID 键盘/鼠标接口。两者同时在线时把后者视为同一设备的伴随接口，
            // 避免主界面重复出现一张“USB 键盘”卡。
            HashSet<string> presentVidPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < list.Count; i++)
            {
                ExternalDeviceInfo pi = list[i];
                if (pi != null && !string.IsNullOrEmpty(pi.VidPid)) presentVidPids.Add(pi.VidPid);
            }
            bool eweadnReceiverPresent = presentVidPids.Contains("0C45:FEFE");

            bool changed = false;
            List<ExternalDeviceInfo> newInfos = new List<ExternalDeviceInfo>();
            List<string> removedLog = new List<string>();
            lock (_lock)
            {
                HashSet<string> present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < list.Count; i++)
                {
                    ExternalDeviceInfo info = list[i];
                    if (info == null || string.IsNullOrEmpty(info.Key) || string.IsNullOrEmpty(info.VidPid)) continue;
                    if (_removedKeys.Contains(info.Key)) { present.Add(info.Key); continue; } // 用户手动移除的设备：拔出重插后再提示
                    // 已由 USB 音频监听 / 固定 2.4G 键鼠种子 / 其他卡片或插件管理的设备，不重复建卡
                    if (audioVidPids.Contains(info.VidPid)) continue;
                    if (string.Equals(info.VidPid, "0C45:FEFE", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(info.VidPid, "12D1:10D1", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(info.VidPid, "12D1:10DD", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(info.VidPid, "3554:FA09", StringComparison.OrdinalIgnoreCase)) continue;
                    if (eweadnReceiverPresent && string.Equals(info.VidPid, "0C45:8006", StringComparison.OrdinalIgnoreCase)) continue;
                    bool covered = false;
                    foreach (KeyValuePair<string, DeviceState> kv in _map)
                    {
                        if (kv.Key.Equals(info.Key, StringComparison.OrdinalIgnoreCase)) continue;
                        if (!string.IsNullOrEmpty(kv.Value.VidPid) && string.Equals(kv.Value.VidPid, info.VidPid, StringComparison.OrdinalIgnoreCase))
                        { covered = true; break; }
                    }
                    if (covered) continue;
                    present.Add(info.Key);

                    DeviceState d;
                    if (!_map.TryGetValue(info.Key, out d))
                    {
                        d = new DeviceState();
                        d.Key = info.Key;
                        d.Name = info.Name;
                        d.Kind = info.Kind;
                        d.IsExtra = true;
                        d.Via = info.Via;
                        d.Note = "点击设备资料查看驱动与信息";
                        d.Source = "Windows 即插即用（PNP）";
                        d.VidPid = info.VidPid;
                        d.Connected = true;
                        d.Live = false;
                        d.HasPercent = false;
                        d.Percent = 0;
                        d.Charging = false;
                        d.Profile = ExternalDeviceCatalog.BuildProfile(info);
                        d.UpdatedUtc = DateTime.UtcNow;
                        _map[d.Key] = d;
                        changed = true;
                        _activeNoticeKey = d.Key;
                        newInfos.Add(info);
                    }
                    else
                    {
                        bool itemChanged = false;
                        if (d.Name != info.Name) { d.Name = info.Name; itemChanged = true; }
                        if (d.Kind != info.Kind) { d.Kind = info.Kind; itemChanged = true; }
                        if (d.Via != info.Via) { d.Via = info.Via; itemChanged = true; }
                        if (d.VidPid != info.VidPid) { d.VidPid = info.VidPid; itemChanged = true; }
                        if (!d.Connected) { d.Connected = true; itemChanged = true; }
                        if (d.Profile == null) { d.Profile = ExternalDeviceCatalog.BuildProfile(info); itemChanged = true; }
                        else if (itemChanged || d.Profile.Category == null || d.Profile.Category.IndexOf("USB", StringComparison.OrdinalIgnoreCase) < 0)
                            d.Profile = ExternalDeviceCatalog.AsExternalProfile(d.Profile, info.Category);
                        if (itemChanged) changed = true;
                    }
                }
                // 已拔出的外接设备移除卡片；用户曾移除的设备拔出后清除标记，下次插入重新识别
                List<string> gone = new List<string>();
                foreach (KeyValuePair<string, DeviceState> kv in _map)
                    if (kv.Key.StartsWith("ext:", StringComparison.OrdinalIgnoreCase) && !present.Contains(kv.Key))
                        gone.Add(kv.Key);
                foreach (string rk in _removedKeys)
                    if (rk.StartsWith("ext:", StringComparison.OrdinalIgnoreCase) && !present.Contains(rk) && !gone.Contains(rk))
                        gone.Add(rk);
                for (int i = 0; i < gone.Count; i++)
                {
                    string gk = gone[i];
                    if (_removedKeys.Contains(gk)) { ClearRemovedKeyLocked(gk); removedLog.Add(gk + " (removed marker cleared)"); }
                    DeviceState old;
                    if (_map.TryGetValue(gk, out old))
                    {
                        removedLog.Add((old.Name ?? "") + " [" + gk + "]");
                        _map.Remove(gk);
                        changed = true;
                    }
                }
            }
            if (changed) RaiseChanged();
            for (int i = 0; i < newInfos.Count; i++)
            {
                ExternalDeviceInfo info = newInfos[i];
                Log("external device connected: " + info.Name + " (" + info.VidPid + ", " + info.PnpClass + ") [" + info.Key + "]");
                EmitNotice(new ConnectionNotice
                {
                    Key = info.Key,
                    Title = "发现外接设备",
                    Kind = info.Kind,
                    IsUpdate = false,
                    Message = info.Name + "\n已自动识别 · 点击设备资料查看驱动与信息"
                });
            }
            for (int i = 0; i < removedLog.Count; i++) Log("external device removed: " + removedLog[i]);
        }

        /// <summary>
        /// 蓝牙监听上报当前已配对的音频设备（耳机 / 头戴 / 蓝牙音响），即使未连接也保留在主界面卡片列表中，
        /// 方便识别 AirPods Pro、WI-SP500、JBL Flip 6 等已配对但暂未连接的设备；连接时再点亮电量或显示设备资料。
        /// </summary>
        public void HandleBluetoothPairedDevices(List<BtDeviceInfo> list)
        {
            if (list == null) return;
            bool changed = false;
            string logLine = "";
            List<string[]> audioEnsure = new List<string[]>();
            List<string[]> driverEnsure = new List<string[]>();
            lock (_lock)
            {
                HashSet<string> keep = new HashSet<string>();
                List<string> parts = new List<string>();
                for (int i = 0; i < list.Count; i++)
                {
                    BtDeviceInfo info = list[i];
                    if (info == null || info.Address == 0) continue;
                    string key = "btcon:" + info.AddressHex;
                    // 用户手动移除的设备在重新连接前不显示、不纳入配对音频列表
                    if (_removedKeys.Contains(key)) continue;
                    // v18.40：小度音箱由局域网 UPnP 发现循环单独维护一张卡片；它自带的经典蓝牙只是音频通道，
                    // 不生成 btcon 蓝牙卡片、不读写蓝牙电量，避免重复卡片与干扰蓝牙连接。
                    int xdHwPid;
                    string xdResolved = ResolveBluetoothIdentity(info.AddressHex, info.Name, out xdHwPid);
                    if (IconPainter.IsXiaoduName(info.Name) || IconPainter.IsXiaoduName(xdResolved))
                    {
                        lock (_lock)
                        {
                            if (AddPluginDiscoveryHintLocked(info.Name, DeviceKind.Speaker) | AddPluginDiscoveryHintLocked(xdResolved, DeviceKind.Speaker))
                                changed = true;
                            if (RemoveXiaoduBluetoothCardsLocked()) changed = true;
                        }
                        continue;
                    }
                    keep.Add(key);
                    // v18.27/18.28：名称可被随意修改，但 BTHENUM 硬件 Apple PID / 厂商 VID / 历史地址记忆不会变；
                    // 据此识别品牌型号，改名 AirPods 仍显示 Apple AirPods Pro 2 (Lightning)/(USB-C)。
                    int appleHwPid;
                    string name = ResolveBluetoothIdentity(info.AddressHex, info.Name, out appleHwPid);
                    bool speaker = info.IsLoudspeaker || DeviceProfileStore.LooksLikeSpeakerName(name);
                    DeviceKind audioKind = speaker ? DeviceKind.Speaker : DeviceKind.Headset;
                    parts.Add(name + (info.Connected ? "（已连接）" : "（未连接）"));
                    bool appleAudio = AppleBleProtocol.IsAppleAudioName(name);
                    if (appleAudio)
                    {
                        // 同一副 AirPods 可能同时被 Windows 登记为音频设备与 Find My 设备；按 Apple 型号族只保留一张卡片：
                        // 优先保留「已连接」的那条；另一条如果还在 _map 中（历史遗留）直接移除，不再新增。
                        // v18.27：不同硬件 PID 的实体耳机（如同时配对 Pro 2 Lightning 与 USB-C）绝不能按型号名互相合并。
                        string dupKey = null;
                        foreach (KeyValuePair<string, DeviceState> ex in _map)
                        {
                            if (!ex.Key.StartsWith("btcon:", StringComparison.Ordinal) || ex.Key == key) continue;
                            if (_removedKeys.Contains(ex.Key)) continue;
                            if (appleHwPid > 0 && ex.Value.ApplePid > 0 && ex.Value.ApplePid != appleHwPid) continue;
                            if (AppleBleProtocol.SameModelName(ex.Value.Name, name)) { dupKey = ex.Key; break; }
                        }
                        if (dupKey != null)
                        {
                            DeviceState dup;
                            _map.TryGetValue(dupKey, out dup);
                            if (info.Connected && (dup == null || !dup.Connected))
                            {
                                _map.Remove(dupKey);
                                _pairedAudioKeys.Remove(dupKey);
                                changed = true;
                                Log("removed duplicate Apple paired card: " + dupKey);
                            }
                            else
                            {
                                DeviceState oldDup;
                                if (_map.TryGetValue(key, out oldDup) && !oldDup.Connected)
                                {
                                    _map.Remove(key);
                                    changed = true;
                                }
                                keep.Remove(key);
                                Log("skip duplicate Apple paired card: " + name + " [" + key + "]");
                                continue;
                            }
                        }
                    }
                    DeviceState d;
                    if (!_map.TryGetValue(key, out d))
                    {
                        d = new DeviceState();
                        d.Key = key;
                        d.IsExtra = true;
                        d.Kind = audioKind;
                        d.Via = "蓝牙";
                        d.Name = name;
                        d.ApplePid = appleHwPid;
                        d.Connected = info.Connected;
                        d.Live = false;
                        d.HasPercent = false;
                        DeviceProfile p = appleAudio ? AudioAdaptationCatalog.BuildProfile(name, audioKind) : DeviceProfileStore.Shared.GetOrCreateBasic(name, audioKind);
                        d.Profile = p;
                        if (speaker)
                            d.Note = info.Connected ? SpeakerPendingNote(p) : "已配对 · 未连接";
                        else
                            d.Note = info.Connected ? "已连接" : "已配对 · 未连接";
                        if (!appleAudio && info.Connected && (p == null || !p.HasFacts() || (p.Adaptation && !p.Verified)))
                            audioEnsure.Add(new string[] { key, name, speaker ? "s" : "h" });
                        if (!appleAudio && info.Connected)
                            driverEnsure.Add(new string[] { key, name, speaker ? "s" : "h" });
                        d.Source = "蓝牙已配对设备";
                        d.UpdatedUtc = DateTime.UtcNow;
                        if (appleAudio) ApplyCachedAppleBleLocked(d, name);
                        _map[key] = d;
                        changed = true;
                    }
                    else if (!d.Connected)
                    {
                        bool localChanged = false;
                        if (appleHwPid > 0 && d.ApplePid != appleHwPid) { d.ApplePid = appleHwPid; localChanged = true; }
                        bool needRename = appleHwPid > 0
                            ? d.Name != name
                            : (!appleAudio || string.IsNullOrEmpty(d.Name) || !AppleBleProtocol.SameModelName(d.Name, name)) && d.Name != name;
                        if (needRename)
                        {
                            d.Name = name; localChanged = true;
                        }
                        if (d.Kind != audioKind) { d.Kind = audioKind; localChanged = true; }
                        if (info.Connected)
                        {
                            // 已配对且当前已连接（例如基线时就连着）：按已连接展示，不弹窗
                            d.Connected = true;
                            d.Source = "蓝牙已配对设备";
                            DeviceProfile p = appleAudio ? AudioAdaptationCatalog.BuildProfile(name, audioKind) : DeviceProfileStore.Shared.GetOrCreateBasic(name, audioKind);
                            d.Profile = p;
                            if (speaker)
                                d.Note = SpeakerPendingNote(p);
                            else
                                d.Note = "已连接";
                            if (!appleAudio && (p == null || !p.HasFacts() || (p.Adaptation && !p.Verified)))
                                audioEnsure.Add(new string[] { key, name, speaker ? "s" : "h" });
                            if (!appleAudio) driverEnsure.Add(new string[] { key, name, speaker ? "s" : "h" });
                            if (appleAudio) ApplyCachedAppleBleLocked(d, name);
                            localChanged = true;
                        }
                        if (localChanged) changed = true;
                    }
                    else if (speaker)
                    {
                        // 已连接状态下的蓝牙音响：补全资料与文案
                        DeviceProfile p = d.Profile != null ? d.Profile : DeviceProfileStore.Shared.Lookup(name, true);
                        if (p == null) p = DeviceProfileStore.Shared.GetOrCreateBasic(name, DeviceKind.Speaker);
                        string oldSig = d.Profile != null ? d.Profile.Signature() : "";
                        if (p != null && oldSig != p.Signature()) { d.Profile = p; changed = true; }
                        if (p != null && p.HasFacts())
                        {
                            string note = SpeakerNoteForProfile(p);
                            if (d.Kind != DeviceKind.Speaker) { d.Kind = DeviceKind.Speaker; changed = true; }
                            if (d.Note != note && (d.Note == "已连接" || d.Note == "蓝牙音响" || d.Note.IndexOf("正在联网", StringComparison.Ordinal) >= 0))
                            {
                                d.Note = note;
                                changed = true;
                            }
                        }
                        if (d.Profile == null || (d.Profile.Adaptation && !d.Profile.Verified))
                            audioEnsure.Add(new string[] { key, name, "s" });
                    }
                    else
                    {
                        // 已连接状态下的蓝牙耳机：补充适配资料（不覆盖电量/连接文案）
                        if (appleAudio)
                        {
                            if (appleHwPid > 0 && d.ApplePid != appleHwPid) { d.ApplePid = appleHwPid; changed = true; }
                            bool needAppleName = appleHwPid > 0
                                ? d.Name != name
                                : (string.IsNullOrEmpty(d.Name) || !AppleBleProtocol.SameModelName(d.Name, name)) && d.Name != name;
                            if (needAppleName) { d.Name = name; changed = true; }
                            DeviceProfile ap = AudioAdaptationCatalog.BuildProfile(name, DeviceKind.Headset);
                            string oldAppleSig = d.Profile != null ? d.Profile.Signature() : "";
                            if (ap != null && oldAppleSig != ap.Signature()) { d.Profile = ap; changed = true; }
                            if (ApplyCachedAppleBleLocked(d, name)) changed = true;
                        }
                        else
                        {
                            DeviceProfile p = d.Profile != null ? d.Profile : DeviceProfileStore.Shared.GetOrCreateBasic(name, DeviceKind.Headset);
                            string oldSig = d.Profile != null ? d.Profile.Signature() : "";
                            if (p != null && oldSig != p.Signature()) { d.Profile = p; changed = true; }
                            if (d.Profile == null || (d.Profile.Adaptation && !d.Profile.Verified) || !d.Profile.HasFacts())
                                audioEnsure.Add(new string[] { key, name, "h" });
                        }
                    }
                }
                List<string> stale = new List<string>();
                foreach (string k in _pairedAudioKeys)
                    if (!keep.Contains(k)) stale.Add(k);
                for (int i = 0; i < stale.Count; i++)
                {
                    DeviceState d;
                    if (_map.TryGetValue(stale[i], out d) && !d.Connected)
                    {
                        _map.Remove(stale[i]);
                        changed = true;
                    }
                }
                _pairedAudioKeys.Clear();
                foreach (string k in keep) _pairedAudioKeys.Add(k);
                logLine = "bluetooth paired audio: " + (parts.Count == 0 ? "none" : string.Join(", ", parts.ToArray()));
            }
            if (changed)
            {
                Log(logLine);
                RaiseChanged();
            }
            // v18.38.3：启动时已连接的 FreeBuds 不会触发 Connected 事件，这里补发一次 SPP 分项电量查询
            try { RefreshConnectedHuaweiBuds(); } catch { }
            for (int i = 0; i < audioEnsure.Count; i++)
                EnsureAudioProfileAsync(audioEnsure[i][0], audioEnsure[i][1], audioEnsure[i][2] == "s" ? DeviceKind.Speaker : DeviceKind.Headset);
            for (int i = 0; i < driverEnsure.Count; i++)
                EnsureAudioDriverAsync(driverEnsure[i][0], driverEnsure[i][1], driverEnsure[i][2] == "s" ? DeviceKind.Speaker : DeviceKind.Headset);
        }

        private bool RemoveCd26DuplicateBtLocked(string addr)
        {
            bool removed = false;
            List<string> dups = new List<string>();
            foreach (KeyValuePair<string, DeviceState> kv in _map)
            {
                if (kv.Key == "huawei:cd26se") continue;
                // 除蓝牙监听建的 btcon: 卡片外，兼容引擎的 hub:bt:{GUID} 卡片也可能是同一只鼠标的重复项
                if (!kv.Key.StartsWith("btcon:", StringComparison.Ordinal)
                    && !kv.Key.StartsWith("hub:", StringComparison.OrdinalIgnoreCase)) continue;
                bool match = !string.IsNullOrEmpty(addr) && kv.Key.EndsWith(addr, StringComparison.OrdinalIgnoreCase);
                if (!match && IsCd26SeName(kv.Value.Name)) match = true;
                if (match) dups.Add(kv.Key);
            }
            for (int i = 0; i < dups.Count; i++)
            {
                string k = dups[i];
                _map.Remove(k);
                _winBtOwnedKeys.Remove(k);
                _winBtLastSeen.Remove(k);
                _pairedAudioKeys.Remove(k);
                if (_activeNoticeKey == k) _activeNoticeKey = "";
                removed = true;
                Log("removed duplicate CD26 SE bluetooth card: " + k);
            }
            return removed;
        }

        private void HandleCd26BluetoothConnected(BtDeviceInfo info, string name)
        {
            const string key = "huawei:cd26se";
            string msg;
            lock (_lock)
            {
                string addr = WindowsBluetoothBattery.NormalizeAddress(info.AddressHex);
                RemoveCd26DuplicateBtLocked(addr);
                DeviceState d;
                if (!_map.TryGetValue(key, out d))
                {
                    d = new DeviceState();
                    d.Key = key;
                    d.Kind = DeviceKind.Mouse;
                    d.Name = "华为 CD26 SE 鼠标";
                    _map[key] = d;
                }
                Interlocked.Exchange(ref _cd26BtLastSeenTicks, DateTime.UtcNow.Ticks);
                _cd26BtShown = true;
                bool alreadyLiveBt = d.Connected && !string.IsNullOrEmpty(d.Via) && d.Via.IndexOf("蓝牙", StringComparison.Ordinal) >= 0
                    && d.HasPercent && d.Source == "Windows 系统蓝牙电量";
                if (!alreadyLiveBt)
                {
                    d.Kind = DeviceKind.Mouse;
                    d.Via = "蓝牙";
                    d.Connected = true;
                    d.Live = false;
                    d.Source = "Windows 系统蓝牙电量";
                    if (!d.HasPercent) d.Percent = 0;
                    d.Note = d.HasPercent ? "蓝牙已连接 · 等待 Windows 更新电量" : "蓝牙已连接 · 正在读取 Windows 蓝牙电量…";
                }
                _activeNoticeKey = key;
                if (d.HasPercent)
                    msg = d.Name + "\n已连接 · 当前电量 " + d.Percent + "%";
                else
                    msg = d.Name + "\n已连接，正在读取电量…";
            }
            Log("bluetooth connected: " + name + " (" + info.AddressHex + ") [CD26 SE -> 蓝牙主卡片]");
            EmitNotice(new ConnectionNotice { Key = key, Title = "设备已连接", Kind = DeviceKind.Mouse, IsUpdate = false, Message = msg });
            RaiseChanged();
            TriggerRefresh();
        }

        public void HandleBluetoothConnected(BtDeviceInfo info)
        {
            if (info == null || info.Address == 0) return;
            string key = "btcon:" + info.AddressHex;
            string name = NormalizeBluetoothName(info.Name);
            if (IsCd26SeName(info.Name) || IsCd26SeName(name))
            {
                HandleCd26BluetoothConnected(info, name);
                return;
            }
            // v18.27/18.28：改名 AirPods / 其他品牌耳机按硬件身份与地址记忆识别，不被当成普通蓝牙耳机
            int appleHwPid;
            string rawKeyName = name;
            name = ResolveBluetoothIdentity(info.AddressHex, info.Name, out appleHwPid);
            if (IconPainter.IsXiaoduName(info.Name) || IconPainter.IsXiaoduName(name))
            {
                // v18.40/18.67：小度音箱只用局域网 UPnP 控制，不创建蓝牙卡片、不弹蓝牙连接提示；蓝牙重连时顺便提醒局域网发现插件
                bool xdRemoved = false;
                bool xdHint = false;
                lock (_lock)
                {
                    // v18.68.1：即使小度插件尚未安装（全新包首次遇到新音箱），也留下名称线索触发插件自动安装启动
                    if (AddPluginDiscoveryHintLocked(info.Name, DeviceKind.Speaker) | AddPluginDiscoveryHintLocked(name, DeviceKind.Speaker))
                        xdHint = true;
                    xdRemoved = RemoveXiaoduBluetoothCardsLocked();
                }
                Log("bluetooth connected: " + name + " (" + info.AddressHex + ") [xiaodu handled via LAN UPnP plugin, no bluetooth card]");
                try { PluginManager.Shared.NotifyDeviceRefresh(); } catch { }
                if (xdRemoved || xdHint) RaiseChanged();
                return;
            }
            bool speaker = info.IsLoudspeaker || DeviceProfileStore.LooksLikeSpeakerName(name)
                || (!string.IsNullOrEmpty(rawKeyName) && DeviceProfileStore.LooksLikeSpeakerName(rawKeyName));
            bool appleAudio = !speaker && (AppleBleProtocol.IsAppleAudioName(name) || AppleBleProtocol.IsAppleAudioName(info.Name) || appleHwPid > 0);
            if (appleHwPid > 0 && AppleBleProtocol.IsAppleAudioName(name)) speaker = false;
            bool buds = !speaker && !appleAudio && (HuaweiBudsDriver.IsHuaweiBudsName(info.Name) || HuaweiBudsDriver.IsHuaweiBudsName(name));
            DeviceKind noticeKind = speaker ? DeviceKind.Speaker : DeviceKind.Headset;
            bool needProfileSearch = false;
            string noticeMsg;
            lock (_lock)
            {
                // 用户之前移除过该设备：真正关闭后重新连接（不是移除时仍在连接的同一连接）时清除标记，按新设备重新获取资料
                if (_removedKeys.Contains(key))
                {
                    if (_removedConnectedGuard.Contains(key)) return;
                    ClearRemovedKeyLocked(key);
                }
                if (appleAudio) ClearRemovedKeyLocked("appleble:" + AppleBleProtocol.ModelKey(name)); // 重新连接后解除 Apple BLE 隐藏标记
                DeviceState d;
                if (!_map.TryGetValue(key, out d))
                {
                    d = new DeviceState();
                    d.Key = key;
                    d.IsExtra = true;
                    d.Kind = noticeKind;
                    d.Via = "蓝牙";
                    _map[key] = d;
                }
                d.Kind = noticeKind;
                d.Via = "蓝牙";
                d.Source = "蓝牙连接监听";
                if (appleHwPid > 0) d.ApplePid = appleHwPid;
                if (!appleAudio || string.IsNullOrEmpty(d.Name) || !AppleBleProtocol.SameModelName(d.Name, name)
                    || (appleHwPid > 0 && d.Name != name))
                    d.Name = name;
                d.Connected = true;
                d.Live = false;
                d.RememberCurrentAsHistory();
                d.HasPercent = false;
                d.Percent = 0;
                d.Charging = false;
                d.HasParts = false;
                d.LeftPercent = -1; d.RightPercent = -1; d.CasePercent = -1;
                d.LeftCharging = false; d.RightCharging = false; d.CaseCharging = false; d.HeadsetInCase = false;
                DeviceProfile p = appleAudio ? AudioAdaptationCatalog.BuildProfile(name, noticeKind) : DeviceProfileStore.Shared.GetOrCreateBasic(name, noticeKind);
                d.Profile = p;
                needProfileSearch = !appleAudio && (p == null || !p.HasFacts() || (p.Adaptation && !p.Verified));
                if (speaker)
                {
                    d.Note = SpeakerPendingNote(p);
                }
                else
                {
                    d.Note = "已连接，正在读取电量…";
                }
                d.UpdatedUtc = DateTime.UtcNow;
                if (appleAudio) ApplyCachedAppleBleLocked(d, name);
                _activeNoticeKey = key;
                noticeMsg = BuildNoticeMessageLocked(d, !speaker);
            }
            Log("bluetooth connected: " + name + " (" + info.AddressHex + ")" + (buds ? " [Huawei buds]" : (speaker ? " [speaker]" : "")));
            EmitNotice(new ConnectionNotice { Key = key, Title = "设备已连接", Kind = noticeKind, IsUpdate = false, Message = noticeMsg });
            RaiseChanged();
            TriggerRefresh();

            string keyCopy = key;
            if (appleAudio)
            {
                // Apple 耳机由掌外内置 Apple BLE 广播驱动负责电量与资料，不触发通用联网驱动搜索。
                ThreadPool.QueueUserWorkItem(delegate
                {
                    if (_stop.WaitOne(6500)) return;
                    bool needUpdate = false;
                    string msg = null;
                    lock (_lock)
                    {
                        DeviceState d;
                        if (_map.TryGetValue(keyCopy, out d) && d.Connected && !d.HasPercent && _activeNoticeKey == keyCopy)
                        {
                            d.Note = "已连接（等待苹果蓝牙广播电量）";
                            msg = BuildNoticeMessageLocked(d, false);
                            needUpdate = true;
                        }
                    }
                    if (needUpdate && msg != null)
                    {
                        EmitNotice(new ConnectionNotice { Key = keyCopy, Title = "设备已连接", Kind = DeviceKind.Headset, IsUpdate = true, Message = msg });
                        RaiseChanged();
                    }
                });
            }
            else if (buds)
            {
                ulong addr = info.Address;
                ScheduleBudsQuery(keyCopy, addr, name, true);
                EnsureAudioProfileAsync(keyCopy, name, DeviceKind.Headset);
                EnsureAudioDriverAsync(keyCopy, name, DeviceKind.Headset);
            }
            else if (speaker)
            {
                if (needProfileSearch) EnsureAudioProfileAsync(keyCopy, name, DeviceKind.Speaker);
                EnsureAudioDriverAsync(keyCopy, name, DeviceKind.Speaker);
            }
            else
            {
                if (needProfileSearch) EnsureAudioProfileAsync(keyCopy, name, DeviceKind.Headset);
                EnsureAudioDriverAsync(keyCopy, name, DeviceKind.Headset);
                // 等待 BatteryHub 扫描补充电量；若仍没有读数，稍后把“读取中”改为“已连接”
                ThreadPool.QueueUserWorkItem(delegate
                {
                    if (_stop.WaitOne(6500)) return;
                    bool needUpdate = false;
                    string msg = null;
                    lock (_lock)
                    {
                        DeviceState d;
                        if (_map.TryGetValue(keyCopy, out d) && d.Connected && !d.HasPercent && _activeNoticeKey == keyCopy)
                        {
                            d.Note = "已连接";
                            msg = BuildNoticeMessageLocked(d, false);
                            needUpdate = true;
                        }
                    }
                    if (needUpdate && msg != null)
                    {
                        EmitNotice(new ConnectionNotice { Key = keyCopy, Title = "设备已连接", Kind = DeviceKind.Headset, IsUpdate = true, Message = msg });
                        RaiseChanged();
                    }
                });
            }
        }

        public void HandleBluetoothDisconnected(BtDeviceInfo info)
        {
            if (info == null || info.Address == 0) return;
            string key = "btcon:" + info.AddressHex;
            bool changed = false;
            bool pairedCard = false;
            string name = "";
            lock (_lock)
            {
                bool wasRemoved = _removedKeys.Contains(key);
                if (wasRemoved)
                {
                    // 移除时仍连接的设备：断开后保留移除标记，等下次真正重新连接再恢复
                    _removedConnectedGuard.Remove(key);
                    _winBtRemovedKeys.Remove(key);
                    DeviceState rd;
                    if (_map.TryGetValue(key, out rd))
                    {
                        name = rd.Name;
                        _map.Remove(key);
                        changed = true;
                    }
                    if (_activeNoticeKey == key) _activeNoticeKey = "";
                }
                else
                {
                    DeviceState d;
                    if (_map.TryGetValue(key, out d))
                    {
                        name = d.Name;
                        changed = true;
                        if (_pairedAudioKeys.Contains(key))
                        {
                            // 已配对的蓝牙耳机/音响断开后保留卡片，显示为“已配对 · 未连接”
                            pairedCard = true;
                            d.Connected = false;
                            d.Live = false;
                            d.RememberCurrentAsHistory();
                            d.HasPercent = false;
                            d.Percent = 0;
                            d.Charging = false;
                            d.HasParts = false;
                            d.LeftPercent = -1; d.RightPercent = -1; d.CasePercent = -1;
                            d.LeftCharging = false; d.RightCharging = false; d.CaseCharging = false; d.HeadsetInCase = false;
                            d.Note = "已配对 · 未连接";
                            d.Source = "蓝牙已配对设备";
                        }
                        else
                        {
                            _map.Remove(key);
                        }
                        if (_activeNoticeKey == key) _activeNoticeKey = "";
                    }
                }
            }
            if (changed)
            {
                Log("bluetooth disconnected: " + name + " (" + info.AddressHex + ")" + (pairedCard ? " [kept as paired]" : "") + (_removedKeys.Contains(key) ? " [removed]" : ""));
                RaiseChanged();
            }
        }

        /// <summary>v18.38.3：对当前已连接的华为 FreeBuds 发起 SPP 分项电量查询（按 key 节流，避免重复连接）。</summary>
        public void RefreshConnectedHuaweiBuds()
        {
            List<object[]> todo = new List<object[]>();
            lock (_lock)
            {
                foreach (KeyValuePair<string, DeviceState> kv in _map)
                {
                    DeviceState d = kv.Value;
                    if (d == null || !d.Connected || d.Kind != DeviceKind.Headset) continue;
                    if (_budsControlKeys.Contains(kv.Key)) continue;
                    if (!kv.Key.StartsWith("btcon:", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!HuaweiBudsDriver.IsHuaweiBudsName(d.Name)) continue;
                    ulong addr;
                    try { addr = Convert.ToUInt64(kv.Key.Substring(6), 16); }
                    catch { continue; }
                    if (addr == 0) continue;
                    DateTime last;
                    if (_budsQueryUtc.TryGetValue(kv.Key, out last) && (DateTime.UtcNow - last).TotalSeconds < 8) continue;
                    _budsQueryUtc[kv.Key] = DateTime.UtcNow;
                    todo.Add(new object[] { kv.Key, addr, d.Name });
                }
            }
            for (int i = 0; i < todo.Count; i++)
            {
                object[] item = todo[i];
                ThreadPool.QueueUserWorkItem(delegate(object o)
                {
                    object[] a = (object[])o;
                    QueryBudsAndUpdate((string)a[0], (ulong)a[1], (string)a[2]);
                }, item);
            }
        }

        private void ScheduleBudsQuery(string key, ulong addr, string name, bool force)
        {
            lock (_lock)
            {
                if (_budsControlKeys.Contains(key)) return;
                DateTime last;
                if (!force && _budsQueryUtc.TryGetValue(key, out last) && (DateTime.UtcNow - last).TotalSeconds < 8) return;
                _budsQueryUtc[key] = DateTime.UtcNow;
            }
            ThreadPool.QueueUserWorkItem(delegate { QueryBudsAndUpdate(key, addr, name); });
        }

        /// <summary>v18.38.4：标记某个 FreeBuds 控制页是否占用 SPP；占用期间后台电量查询跳过，避免多连接争抢。</summary>
        public void SetBudsControlActive(string key, bool active)
        {
            if (string.IsNullOrEmpty(key)) return;
            lock (_lock)
            {
                if (active) _budsControlKeys.Add(key);
                else _budsControlKeys.Remove(key);
            }
        }

        /// <summary>v18.38.4：按设备 Key 实时查询当前是否仍连接（供设置页断连看门狗使用，避免持有旧快照）。</summary>
        public bool IsDeviceConnected(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            lock (_lock)
            {
                DeviceState d;
                return _map.TryGetValue(key, out d) && d != null && d.Connected;
            }
        }

        /// <summary>v18.38.4：控制页每次 ReadState 后把最新电量直接写回主界面状态，不再另开 SPP 连接重复查询。</summary>
        public void ApplyBudsControlSnapshot(string key, HuaweiBudsState s)
        {
            if (string.IsNullOrEmpty(key) || s == null) return;
            BudsBattery b = new BudsBattery();
            b.Left = s.Left; b.Right = s.Right; b.Case = s.Case;
            b.LeftCharging = s.LeftCharging; b.RightCharging = s.RightCharging; b.CaseCharging = s.CaseCharging;
            if (!b.HasAny) return;
            bool changed = false;
            lock (_lock)
            {
                DeviceState d;
                if (_map.TryGetValue(key, out d) && d != null && d.Connected)
                {
                    int pct = b.RepresentativePercent();
                    d.HasPercent = pct >= 0;
                    if (pct >= 0) d.Percent = Math.Max(0, Math.Min(100, pct));
                    d.Charging = b.AnyCharging;
                    d.Live = pct >= 0;
                    d.Note = b.Detail();
                    ApplyBudsParts(d, b);
                    d.UpdatedUtc = DateTime.UtcNow;
                    _budsQueryUtc[key] = DateTime.UtcNow;
                    changed = true;
                }
            }
            if (changed)
            {
                RaiseChanged();
                EmitUpdateFor(key);
            }
        }

        /// <summary>v18.38.3：把华为 FreeBuds 等真无线耳机的左/右耳/充电盒读数写入统一的分项字段，卡片与任务栏共用同一布局。</summary>
        internal static void ApplyBudsParts(DeviceState d, BudsBattery b)
        {
            if (d == null || b == null || !b.HasAny) return;
            d.HasParts = true;
            d.LeftPercent = b.Left;
            d.RightPercent = b.Right;
            d.CasePercent = b.Case;
            d.LeftCharging = b.LeftCharging;
            d.RightCharging = b.RightCharging;
            d.CaseCharging = b.CaseCharging;
            // 真无线耳机只有在充电盒内才会充电，充电位可安全用于判断该耳是否在盒内
            d.LeftInCase = b.LeftCharging;
            d.RightInCase = b.RightCharging;
            d.HeadsetInCase = b.Left >= 0 && b.Right >= 0 && b.LeftCharging && b.RightCharging;
        }

        private void QueryBudsAndUpdate(string key, ulong addr, string name)
        {
            BudsBattery b = null;
            try
            {
                Thread.Sleep(350);
                if (_stop.WaitOne(0)) return;
                lock (_lock) { if (_budsControlKeys.Contains(key)) return; }
                b = HuaweiBudsDriver.Query(addr);
            }
            catch (Exception ex)
            {
                Log("huawei buds exception: " + ex.Message);
            }
            if (b != null && b.HasAny)
            {
                int pct = b.RepresentativePercent();
                string detail = b.Detail();
                bool ok = false;
                lock (_lock)
                {
                    DeviceState d;
                    if (_map.TryGetValue(key, out d) && d.Connected)
                    {
                        d.HasPercent = pct >= 0;
                        if (pct >= 0) d.Percent = Math.Max(0, Math.Min(100, pct));
                        d.Charging = b.AnyCharging;
                        d.Live = pct >= 0;
                        d.Note = detail;
                        ApplyBudsParts(d, b);
                        d.UpdatedUtc = DateTime.UtcNow;
                        ok = true;
                    }
                }
                Log("huawei buds battery: " + name + " -> " + detail + " (" + pct + "%)");
                if (ok)
                {
                    RaiseChanged();
                    EmitUpdateFor(key);
                }
                return;
            }

            Log("huawei buds battery: " + name + " -> no reply");
            // SPP 没读到：先等 BatteryHub 扫描补充；仍无读数则更新提示文案
            if (_stop.WaitOne(7000)) return;
            bool needUpdate = false;
            string msg = null;
            lock (_lock)
            {
                DeviceState d;
                if (_map.TryGetValue(key, out d) && d.Connected && !d.HasPercent && _activeNoticeKey == key)
                {
                    d.Note = "已连接（暂未读到电量）";
                    msg = BuildNoticeMessageLocked(d, false);
                    needUpdate = true;
                }
            }
            if (needUpdate && msg != null)
            {
                EmitNotice(new ConnectionNotice { Key = key, Title = "设备已连接", Kind = DeviceKind.Headset, IsUpdate = true, Message = msg });
                RaiseChanged();
            }
        }

        public void SimulateBudsConnected(string name, int left, int right, int box)
        {
            string key = "btcon:DEMO00000001";
            string msg;
            lock (_lock)
            {
                DeviceState d = new DeviceState();
                d.Key = key;
                d.IsExtra = true;
                d.Kind = DeviceKind.Headset;
                d.Via = "蓝牙";
                d.Source = "演示模式（非真实读数）";
                d.Name = name;
                d.Connected = true;
                d.Live = true;
                d.HasPercent = true;
                d.Percent = Math.Max(0, Math.Min(Math.Min(left, right), 100));
                d.HasParts = true;
                d.LeftPercent = left; d.RightPercent = right; d.CasePercent = box;
                d.Note = "左耳 " + left + "% · 右耳 " + right + "% · 充电盒 " + box + "%";
                d.UpdatedUtc = DateTime.UtcNow;
                _map[key] = d;
                _activeNoticeKey = key;
                msg = d.Name + "\n" + d.Note + "（演示数据）";
            }
            Log("demo-connect: simulated bluetooth connection for " + name);
            EmitNotice(new ConnectionNotice { Key = key, Title = "设备已连接（演示）", Kind = DeviceKind.Headset, IsUpdate = false, Message = msg });
            RaiseChanged();
        }

        /// <summary>演示模式：模拟华为无线鼠标 CD26 SE 以 2.4G 连接，先显示“正在读取电量…”，随后由 UpdateMouseConnectedDemo 更新为 78%。</summary>
        public void SimulateMouseConnectedDemo()
        {
            string key = "huawei:cd26se";
            string msg;
            lock (_lock)
            {
                DeviceState d;
                if (!_map.TryGetValue(key, out d))
                {
                    d = new DeviceState();
                    d.Key = key;
                    d.Kind = DeviceKind.Mouse;
                    d.Via = "2.4G";
                    _map[key] = d;
                }
                d.Source = "演示模式（非真实读数）";
                d.Name = "华为无线鼠标 CD26 SE";
                d.Connected = true;
                d.Live = false;
                d.HasPercent = false;
                d.Percent = -1;
                d.Charging = false;
                d.Note = "已连接，正在读取电量…";
                d.UpdatedUtc = DateTime.UtcNow;
                _activeNoticeKey = key;
                msg = d.Name + "\n" + d.Note;
            }
            Log("demo-connect-mouse: simulated 2.4G mouse connection for 华为无线鼠标 CD26 SE (reading)");
            EmitNotice(new ConnectionNotice { Key = key, Title = "设备已连接（演示）", Kind = DeviceKind.Mouse, IsUpdate = false, Message = msg });
            RaiseChanged();
        }

        /// <summary>演示模式：把连接弹窗与卡片原地更新为读到 78% 的最终状态。</summary>
        public void UpdateMouseConnectedDemo(int pct)
        {
            string key = "huawei:cd26se";
            string msg;
            lock (_lock)
            {
                DeviceState d;
                if (!_map.TryGetValue(key, out d) || !d.Connected) return;
                d.HasPercent = true;
                d.Percent = pct;
                d.Live = true;
                d.Note = "已连接 · 当前电量 " + pct + "%";
                d.UpdatedUtc = DateTime.UtcNow;
                msg = d.Name + "\n" + d.Note + "（演示数据）";
            }
            Log("demo-connect-mouse: simulated battery update for 华为无线鼠标 CD26 SE -> " + pct + "%");
            EmitNotice(new ConnectionNotice { Key = key, Title = "设备已连接（演示）", Kind = DeviceKind.Mouse, IsUpdate = true, Message = msg });
            RaiseChanged();
        }

        /// <summary>演示模式：模拟连接 JBL Flip 6 蓝牙音响，展示设备资料卡片与连接弹窗（不伪造电量）。</summary>
        public void SimulateJblConnectedDemo(bool withNotice)
        {
            const string key = "btcon:JBLDEMO00001";
            string msg = "";
            DeviceProfile p = DeviceProfileStore.Shared.Lookup("JBL Flip 6", true);
            lock (_lock)
            {
                DeviceState d = new DeviceState();
                d.Key = key;
                d.IsExtra = true;
                d.Kind = DeviceKind.Speaker;
                d.Via = "蓝牙";
                d.Name = "JBL Flip 6";
                d.Connected = true;
                d.Live = false;
                d.HasPercent = false;
                d.Profile = p;
                d.Note = SpeakerNoteForProfile(p);
                d.Source = "演示模式（非真实读数）";
                d.UpdatedUtc = DateTime.UtcNow;
                _map[key] = d;
                _pairedAudioKeys.Add(key);
                if (withNotice)
                {
                    _activeNoticeKey = key;
                    msg = BuildNoticeMessageLocked(d, false);
                }
            }
            Log("demo-jbl: simulated connected JBL Flip 6 speaker");
            if (withNotice && msg.Length > 0)
                EmitNotice(new ConnectionNotice { Key = key, Title = "设备已连接（演示）", Kind = DeviceKind.Speaker, IsUpdate = false, Message = msg });
            RaiseChanged();
        }

        /// <summary>演示模式：模拟已配对但暂未连接的 AirPods Pro 与索尼 WI-SP500。</summary>
        public void SimulatePairedHeadsets()
        {
            lock (_lock)
            {
                AddSimulatedPairedLocked("btcon:DEMO00000002", "Apple AirPods Pro");
                AddSimulatedPairedLocked("btcon:DEMO00000003", "索尼 WI-SP500");
            }
            Log("demo: simulated paired offline headsets (Apple AirPods Pro, 索尼 WI-SP500)");
            RaiseChanged();
        }

        public void SimulatePairedHeadset(string key, string name)
        {
            lock (_lock)
            {
                AddSimulatedPairedLocked(key, name);
            }
            Log("demo: simulated paired offline headset (" + name + ")");
            RaiseChanged();
        }

        /// <summary>演示模式：模拟第二把 2.4G 键盘（3554:FA09 / Compx 接收器）。</summary>
        public void SimulateCompxKeyboard(string name, int percent)
        {
            lock (_lock)
            {
                DeviceState d = new DeviceState();
                d.Key = CompxKey;
                d.IsExtra = true;
                d.Kind = DeviceKind.Keyboard;
                d.Via = "2.4G 接收器";
                d.Name = name;
                d.Source = "演示模式（非真实读数）";
                d.VidPid = "3554:FA09";
                d.Connected = true;
                d.Live = true;
                d.HasPercent = true;
                d.Percent = Math.Max(0, Math.Min(100, percent));
                d.Charging = false;
                d.Note = "演示模式（非真实读数）";
                d.UpdatedUtc = DateTime.UtcNow;
                _map[CompxKey] = d;
            }
            Log("demo: simulated second keyboard " + name + " " + percent + "%");
            RaiseChanged();
        }

        public void SimulateHuaweiMcu(int penPercent, int keyboardPercent)
        {
            lock (_lock)
            {
                DeviceState p = new DeviceState();
                p.Key = HuaweiMcuPenKey;
                p.IsExtra = true;
                p.Kind = DeviceKind.Pen;
                p.Via = "USB MCU 通道";
                p.Source = "演示模式（非真实读数）";
                p.Name = "HUAWEI M-Pencil（第二代）";
                p.Connected = true;
                p.Live = true;
                p.HasPercent = true;
                p.Percent = Math.Max(0, Math.Min(100, penPercent));
                p.Charging = false;
                p.Note = "在线";
                p.UpdatedUtc = DateTime.UtcNow;
                _map[HuaweiMcuPenKey] = p;

                DeviceState k = new DeviceState();
                k.Key = HuaweiMcuKbdKey;
                k.IsExtra = true;
                k.Kind = DeviceKind.Keyboard;
                k.Via = "USB MCU 通道";
                k.Source = "演示模式（非真实读数）";
                k.Name = "华为智能磁吸键盘";
                k.Connected = true;
                k.Live = true;
                k.HasPercent = true;
                k.Percent = Math.Max(0, Math.Min(100, keyboardPercent));
                k.Charging = false;
                k.Note = "在线";
                k.UpdatedUtc = DateTime.UtcNow;
                _map[HuaweiMcuKbdKey] = k;
            }
            Log("demo: simulated Huawei MCU accessories (M-Pencil " + penPercent + "%, smart magnetic keyboard " + keyboardPercent + "%)");
            RaiseChanged();
        }

        private void AddSimulatedPairedLocked(string key, string name)
        {
            DeviceState d = new DeviceState();
            d.Key = key;
            d.IsExtra = true;
            d.Kind = DeviceKind.Headset;
            d.Via = "蓝牙";
            d.Source = "演示模式（非真实读数）";
            d.Name = name;
            d.Connected = false;
            d.Live = false;
            d.HasPercent = false;
            d.Note = "已配对 · 未连接（演示）";
            d.UpdatedUtc = DateTime.UtcNow;
            _map[key] = d;
            _pairedAudioKeys.Add(key);
        }

        private void UpdateDirect(string key, DeviceQueryResult r, string logTag)
        {
            bool changed = false;
            bool needSave = false;
            string noticeMsg = null;
            DeviceKind noticeKind = DeviceKind.Other;
            lock (_lock)
            {
                DeviceState d;
                if (!_map.TryGetValue(key, out d)) return;
                bool oldPct = d.HasPercent; int oldVal = d.Percent; bool oldLive = d.Live; string oldNote = d.Note; bool oldCharging = d.Charging; bool oldConnected = d.Connected;
                bool oldCoarse = d.Coarse; string oldVia = d.Via; string oldSource = d.Source;
                DateTime prevLive;
                bool hadPrevLive = _lastLiveUtc.TryGetValue(key, out prevLive);
                bool isCd26 = string.Equals(key, "huawei:cd26se", StringComparison.Ordinal);
                // 竞态保护：2.4G 查询期间蓝牙若刚被判定为真实在线，本轮 2.4G 结果不再覆盖蓝牙状态
                if (isCd26 && !r.HasPercent && IsCd26BtActive()) return;
                d.Live = false;
                d.Connected = false;
                if (r.HasPercent)
                {
                    d.HasPercent = true;
                    d.Percent = r.Percent;
                    d.Charging = r.Charging;
                    d.Live = true;
                    d.Connected = true;
                    d.UpdatedUtc = DateTime.UtcNow;
                    d.Note = string.IsNullOrEmpty(r.Detail) ? "已读取" : r.Detail;
                    if (isCd26) d.Via = "2.4G 接收器";
                    if (!oldPct || oldVal != d.Percent) needSave = true;
                    if (!oldLive && hadPrevLive && (DateTime.UtcNow - prevLive).TotalSeconds >= 20)
                    {
                        noticeMsg = d.Name + "\n已连接 · 当前电量 " + d.Percent + "%";
                        noticeKind = d.Kind;
                    }
                    _lastLiveUtc[key] = DateTime.UtcNow;
                }
                else
                {
                    d.Note = string.IsNullOrEmpty(r.Detail) ? "等待设备唤醒" : r.Detail;
                    if (isCd26 && r.Answered)
                    {
                        // 2.4G 接收器真实应答：当前连接方式就是 2.4G；该固件不提供电量时清掉来自蓝牙的旧缓存读数
                        d.Via = "2.4G 接收器";
                        d.Connected = true;
                        if (!r.HasPercent)
                        {
                            d.RememberCurrentAsHistory();
                            d.HasPercent = false;
                            d.Percent = 0;
                            d.Charging = false;
                            d.Coarse = false;
                        }
                    }
                }
                d.Source = logTag == "huawei" ? "内置华为 FF1C 驱动" : "内置 EWEADN / Sonix 驱动";
                if (oldPct != d.HasPercent || oldVal != d.Percent || oldLive != d.Live || oldNote != d.Note || oldCharging != d.Charging || oldConnected != d.Connected
                    || oldCoarse != d.Coarse || oldVia != d.Via || oldSource != d.Source)
                    changed = true;
                if (oldLive != d.Live || oldVal != d.Percent || oldNote != d.Note)
                {
                    Log(key + " -> " + (r.HasPercent ? r.Percent + "%" : "no reading") + " | " + d.Note);
                }
                if (needSave && (DateTime.UtcNow - _lastCacheSave).TotalSeconds > 10) SaveCache();
            }
            if (noticeMsg != null)
                EmitNotice(new ConnectionNotice { Key = key, Title = "设备已连接", Kind = noticeKind, IsUpdate = false, Message = noticeMsg });
            if (changed) RaiseChanged();
        }

        // ───────────────────────── Apple BLE 广播驱动（AirPods / Beats） ─────────────────────────

        private void OnAppleBleUpdated(AppleBleDevice dev)
        {
            ApplyAppleBle(dev);
        }

        public void ApplyAppleBle(AppleBleDevice dev)
        {
            if (dev == null) return;
            bool changed = false;
            string logLine = "";
            lock (_lock)
            {
                try { changed = ApplyAppleBleLocked(dev, out logLine); }
                catch (Exception ex) { logLine = "apple ble apply exception: " + ex.Message; Log(logLine); }
            }
            if (changed)
            {
                if (!string.IsNullOrEmpty(logLine)) Log(logLine);
                RaiseChanged();
            }
        }

        private bool ApplyAppleBleLocked(AppleBleDevice dev, out string logLine)
        {
            logLine = "";
            int devPid = 0;
            try { devPid = AirPodsModels.FromAppleBleCode(dev.ModelCode); } catch { }
            string canonical = AppleBleProtocol.CanonicalNameForPid(devPid);
            if (string.IsNullOrEmpty(canonical)) canonical = "Apple " + dev.ModelName;
            string appleKey = "appleble:" + dev.ModelCode.ToString("X4");
            string appleRem = "appleble:" + AppleBleProtocol.ModelKey(canonical);
            string appleRemOld = "appleble:" + AppleBleProtocol.ModelKey(dev.ModelName);
            if (_removedKeys.Contains(appleKey) || _removedKeys.Contains(appleRem) || _removedKeys.Contains(appleRemOld)) return false; // 用户已移除该 Apple 型号，等待重新连接解除
            DeviceState target = null;
            // 优先合并到 Windows 已配对/已连接的那一张 Apple 卡片（例如 Apple AirPods Pro - Find My），
            // 彻底避免同一副耳机同时出现「附近广播」和「Find My」两张卡片。
            // v18.27：配对卡片已有硬件 PID 时只按 PID 归属（0x1420→0x2014 Lightning、0x2420→0x2024 USB-C），
            // 同系列的两副 Pro 2 各拿各的电量，不再按型号名串卡；没有 PID 的旧卡片才退回按名称匹配。
            foreach (KeyValuePair<string, DeviceState> kv in _map)
            {
                if (!kv.Key.StartsWith("btcon:", StringComparison.Ordinal)) continue;
                if (_removedKeys.Contains(kv.Key)) continue;
                int cardPid = kv.Value.ApplePid;
                if (cardPid <= 0 && kv.Key.Length > 6)
                {
                    int p = ApplePairedCatalog.LookupPid(kv.Key.Substring(6));
                    if (p > 0) { cardPid = p; kv.Value.ApplePid = p; }
                }
                if (cardPid > 0)
                {
                    if (devPid > 0 && cardPid == devPid) { target = kv.Value; break; }
                    continue;
                }
                if (AppleBleProtocol.MatchesCardModel(kv.Value.Name, canonical) || AppleBleProtocol.MatchesCardModel(kv.Value.Name, dev.ModelName))
                {
                    target = kv.Value;
                    break;
                }
            }
            if (target == null) _map.TryGetValue(appleKey, out target);
            bool created = false;
            if (target == null)
            {
                // 已有 Windows 配对的 Apple 音频卡片时，不再为其他代际/附近邻居的广播另建卡片。
                bool hasPairedApple = false;
                foreach (KeyValuePair<string, DeviceState> kv in _map)
                {
                    if (!kv.Key.StartsWith("btcon:", StringComparison.Ordinal)) continue;
                    if (_removedKeys.Contains(kv.Key)) continue;
                    if (kv.Value.ApplePid > 0 || AppleBleProtocol.IsAppleAudioName(kv.Value.Name)) { hasPairedApple = true; break; }
                }
                if (hasPairedApple) return false;
                // 只有靠得很近的 Apple 设备才允许单独建卡，避免把附近邻居的 AirPods 当成新设备。
                if (dev.AvgRssi != 0 && dev.AvgRssi < AppleBleReader.MinStandaloneRssi) return false;
                target = new DeviceState();
                target.Key = appleKey;
                target.IsExtra = true;
                target.Via = "蓝牙 · 苹果 BLE 驱动";
                target.Source = "内置 Apple BLE 驱动";
                target.Kind = DeviceKind.Headset;
                target.Connected = true;
                _map[appleKey] = target;
                created = true;
            }
            if (_removedKeys.Contains(target.Key)) return false;
            double incomingRssi = dev.AvgRssi != 0 ? dev.AvgRssi : dev.Rssi;
            if (!created && target.AppleBleAvgRssi != 0 && dev.Address != 0 && dev.Address != target.AppleBleAddress
                && (DateTime.UtcNow - target.UpdatedUtc).TotalSeconds < 8
                && dev.InCase == target.HeadsetInCase && dev.AnyCharging == target.Charging
                && incomingRssi != 0 && incomingRssi < target.AppleBleAvgRssi - 6.0) return false;
            bool ch = ApplyAppleBleFieldsLocked(target, dev, canonical);
            // 清理同型号的重复「附近广播」/「hub:」卡片（不同代际的 Apple 型号不互相删除）
            List<string> dups = new List<string>();
            foreach (KeyValuePair<string, DeviceState> kv in _map)
            {
                if (kv.Key == target.Key) continue;
                bool isAppleExtra = kv.Key.StartsWith("appleble:", StringComparison.Ordinal)
                    || (kv.Key.StartsWith("hub:", StringComparison.Ordinal) && AppleBleProtocol.IsAppleAudioName(kv.Value.Name));
                if (!isAppleExtra) continue;
                if (kv.Key == appleKey
                    || (devPid > 0 && kv.Value.ApplePid == devPid)
                    || AppleBleProtocol.SameModelName(kv.Value.Name, canonical))
                    dups.Add(kv.Key);
            }
            for (int i = 0; i < dups.Count; i++)
            {
                _map.Remove(dups[i]);
                Log("removed duplicate Apple card: " + dups[i]);
                ch = true;
            }
            logLine = "apple ble: " + canonical + (dev.Address != 0 ? " @" + dev.Address.ToString("X12") : "")
                + " rssi=" + dev.Rssi.ToString("0") + "(avg " + dev.AvgRssi.ToString("0.0") + ")"
                + " -> " + (dev.PrimaryPercent >= 0 ? dev.PrimaryPercent + "%" : "no pct") + " | " + dev.Detail
                + " | raw=" + dev.RawHex;
            return ch || created;
        }

        private bool ApplyAppleBleFieldsLocked(DeviceState d, AppleBleDevice dev, string canonical)
        {
            bool ch = false;
            int devPid = 0;
            try { devPid = AirPodsModels.FromAppleBleCode(dev.ModelCode); } catch { }
            if (devPid > 0 && d.ApplePid != devPid && d.Key.StartsWith("appleble:", StringComparison.Ordinal)) { d.ApplePid = devPid; ch = true; }
            if (d.Name != canonical) { d.Name = canonical; ch = true; }
            if (d.Kind != DeviceKind.Headset) { d.Kind = DeviceKind.Headset; ch = true; }
            if (d.Via != "蓝牙 · 苹果 BLE 驱动") { d.Via = "蓝牙 · 苹果 BLE 驱动"; ch = true; }
            if (d.Source != "内置 Apple BLE 驱动") { d.Source = "内置 Apple BLE 驱动"; ch = true; }
            if (d.Profile == null || d.Profile.Model != canonical || d.Profile.DriverName == null || d.Profile.DriverName.IndexOf("Apple BLE", StringComparison.Ordinal) < 0)
            {
                d.Profile = AudioAdaptationCatalog.BuildProfile(canonical, DeviceKind.Headset);
                ch = true;
            }
            int pct = dev.PrimaryPercent;
            bool has = pct >= 0;
            bool charging = dev.AnyCharging;
            if (d.HasPercent != has || (has && d.Percent != pct) || d.Charging != charging
                || !d.Connected || !d.Live || d.Coarse
                || !d.HasParts || d.LeftPercent != dev.Left || d.RightPercent != dev.Right || d.CasePercent != dev.Case
                || d.LeftCharging != dev.LeftCharging || d.RightCharging != dev.RightCharging || d.CaseCharging != dev.CaseCharging
                || d.HeadsetInCase != dev.InCase || d.LeftInCase != dev.LeftInCase || d.RightInCase != dev.RightInCase)
                ch = true;
            d.RememberCurrentAsHistory();
            d.HasPercent = has;
            if (has) d.Percent = pct;
            d.Charging = charging;
            d.Connected = true;
            d.Live = true;
            d.Coarse = false;
            d.CoarseRange = "";
            d.AppleBleAddress = dev.Address;
            d.AppleBleAvgRssi = dev.AvgRssi != 0 ? dev.AvgRssi : dev.Rssi;
            d.UpdatedUtc = dev.LastSeenUtc;
            d.HasParts = true;
            d.LeftPercent = dev.Left;
            d.RightPercent = dev.Right;
            d.CasePercent = dev.Case;
            d.LeftCharging = dev.LeftCharging;
            d.RightCharging = dev.RightCharging;
            d.CaseCharging = dev.CaseCharging;
            d.HeadsetInCase = dev.InCase;
            d.LeftInCase = dev.LeftInCase;
            d.RightInCase = dev.RightInCase;
            // 主卡片副标题空间有限：用紧凑格式（左100% · 右100% · 盒100% · 盒内），避免关键电量被截断；完整说明在设备资料/悬浮提示中。
            StringBuilder nb = new StringBuilder();
            if (dev.Left >= 0) nb.Append("左").Append(dev.Left).Append('%');
            if (dev.Right >= 0) { if (nb.Length > 0) nb.Append(" · "); nb.Append("右").Append(dev.Right).Append('%'); }
            if (dev.Case >= 0) { if (nb.Length > 0) nb.Append(" · "); nb.Append("盒").Append(dev.Case).Append('%'); }
            if (dev.InCase) { if (nb.Length > 0) nb.Append(" · "); nb.Append("盒内"); }
            if (dev.MonoPercent >= 0 && dev.Left < 0 && dev.Right < 0) { if (nb.Length > 0) nb.Append(" · "); nb.Append(dev.MonoPercent).Append('%'); }
            string note = nb.ToString();
            if (string.IsNullOrEmpty(note)) note = "Apple 蓝牙广播";
            if (d.Note != note) { d.Note = note; ch = true; }
            return ch;
        }

        /// <summary>设备刚被 Windows 上报连接/配对时，把已缓存的 Apple 广播电量立即补回，避免卡片短暂只剩「正在读取」或名称回退。</summary>
        private bool ApplyCachedAppleBleLocked(DeviceState d, string name)
        {
            if (d == null) return false;
            if (!AppleBleProtocol.IsAppleAudioName(name) && d.ApplePid <= 0) return false;
            int pid = d.ApplePid;
            AppleBleDevice cached = pid > 0 ? AppleBleReader.GetLatestForPid(pid) : null;
            if (cached == null && pid <= 0) cached = AppleBleReader.GetLatestForName(name);
            if (cached == null) return false;
            if ((DateTime.UtcNow - cached.LastSeenUtc).TotalMinutes > 15) return false;
            int cachedPid = AirPodsModels.FromAppleBleCode(cached.ModelCode);
            if (pid > 0 && cachedPid != pid) return false;
            string canonical = AppleBleProtocol.CanonicalNameForPid(cachedPid);
            if (string.IsNullOrEmpty(canonical)) canonical = "Apple " + cached.ModelName;
            return ApplyAppleBleFieldsLocked(d, cached, canonical);
        }

        /// <summary>从兼容引擎的多部件文本中解析左耳/右耳/充电盒电量与充电状态（例如「左耳约100%（充电中）；右耳约100%（充电中）；充电盒约100%」）。</summary>
        internal static void ParseEarPartsFromText(string text, DeviceState d)
        {
            if (string.IsNullOrEmpty(text) || d == null) return;
            string[] segs = text.Split(new char[] { ';', '；', '·', ',', '，' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < segs.Length; i++)
            {
                string seg = segs[i].Trim();
                if (seg.Length == 0) continue;
                bool isLeft = seg.IndexOf("左耳", StringComparison.Ordinal) >= 0 || seg.StartsWith("L ", StringComparison.OrdinalIgnoreCase);
                bool isRight = seg.IndexOf("右耳", StringComparison.Ordinal) >= 0 || seg.StartsWith("R ", StringComparison.OrdinalIgnoreCase);
                bool isCase = seg.IndexOf("充电盒", StringComparison.Ordinal) >= 0 || seg.IndexOf("耳机盒", StringComparison.Ordinal) >= 0 || seg.IndexOf("case", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isLeft && !isRight && !isCase) continue;
                int pct = ExtractFirstPercent(seg);
                if (pct < 0) continue;
                string cleanSeg = seg.Replace("充电盒", "").Replace("耳机盒", "");
                bool charging = cleanSeg.IndexOf("充电中", StringComparison.Ordinal) >= 0 || cleanSeg.IndexOf("充电", StringComparison.Ordinal) >= 0;
                if (isLeft) { d.LeftPercent = pct; d.LeftCharging = charging; }
                else if (isRight) { d.RightPercent = pct; d.RightCharging = charging; }
                else if (isCase) { d.CasePercent = pct; d.CaseCharging = charging; }
            }
            if (d.LeftPercent >= 0 || d.RightPercent >= 0 || d.CasePercent >= 0)
            {
                d.HasParts = true;
                // 真无线耳机只有在盒内才会充电，充电位用于判断该耳是否在盒内
                d.LeftInCase = d.LeftCharging;
                d.RightInCase = d.RightCharging;
                d.HeadsetInCase = text.IndexOf("盒内", StringComparison.Ordinal) >= 0
                    || text.IndexOf("in case", StringComparison.OrdinalIgnoreCase) >= 0
                    || (d.LeftPercent >= 0 && d.RightPercent >= 0 && d.LeftCharging && d.RightCharging);
            }
        }

        private static int ExtractFirstPercent(string text)
        {
            if (string.IsNullOrEmpty(text)) return -1;
            int pct = text.IndexOf('%');
            if (pct < 0) return -1;
            int end = pct - 1;
            while (end >= 0 && !char.IsDigit(text[end])) end--;
            if (end < 0) return -1;
            int start = end;
            while (start > 0 && char.IsDigit(text[start - 1])) start--;
            int val;
            if (int.TryParse(text.Substring(start, end - start + 1), out val) && val >= 0 && val <= 100) return val;
            return -1;
        }

        private void ApplyBridge(List<BridgeDevice> list)
        {
            bool changed = false;
            bool kbFallbackUsed = false;
            List<string> updatedBtKeys = new List<string>();
            HashSet<string> bridgeExtraKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            lock (_lock)
            {
                List<DeviceState> btOwned = new List<DeviceState>();
                foreach (KeyValuePair<string, DeviceState> kv in _map)
                    if (kv.Key.StartsWith("btcon:", StringComparison.Ordinal)) btOwned.Add(kv.Value);

                List<DeviceState> extras = new List<DeviceState>();
                foreach (BridgeDevice bd in list)
                {
                    string via = bd.Via ?? "";
                    bool isBluetooth = via.IndexOf("bluetooth", StringComparison.OrdinalIgnoreCase) >= 0 || via.Contains("蓝牙");
                    string keyUpper = (bd.Key ?? "").ToUpperInvariant();
                    string nameUpper = (bd.Name ?? "").ToUpperInvariant();
                    // 华为 CD26 SE 由内置 huawei:cd26se 主卡片统一管理（2.4G 接收器 / 蓝牙双模）。
                    // 兼容引擎会通过系统蓝牙把它报告成 "HUAWEI Mouse CD26 SE [蓝牙] ... (bt:{GUID})"，
                    // 名字与主卡片「华为 CD26 SE 鼠标」不完全相同，且 key 不是 btcon:，以前会落到下面另建一张 hub: 卡片。
                    // 这里直接把蓝牙读数回填到主卡片并跳过后面的通用分支，避免主界面和任务栏出现两个鼠标。
                    if (IsCd26SeName(bd.Name) || IsCd26SeName(bd.Detail))
                    {
                        DeviceState cd26;
                        bool cd26BtVia = isBluetooth || via.Contains("蓝牙");
                        if (cd26BtVia && bd.Connected && bd.Percent >= 0 && bd.Percent <= 100
                            && _map.TryGetValue("huawei:cd26se", out cd26))
                        {
                            DateTime nowCd = DateTime.UtcNow;
                            bool liveNow = !bd.Asleep;
                            bool cdChanged = false;
                            if (!cd26.Connected || !cd26.HasPercent || cd26.Percent != bd.Percent
                                || cd26.Charging != bd.Charging || cd26.Live != liveNow
                                || cd26.Via != "蓝牙" || cd26.Source != "Windows 系统蓝牙电量"
                                || cd26.Note != "Windows 蓝牙电量（系统设置同步）")
                            {
                                cd26.Via = "蓝牙";
                                cd26.Connected = true;
                                cd26.HasPercent = true;
                                cd26.Percent = Math.Max(0, Math.Min(100, bd.Percent));
                                cd26.Charging = bd.Charging;
                                cd26.Live = liveNow;
                                cd26.Source = "Windows 系统蓝牙电量";
                                cd26.Note = "Windows 蓝牙电量（系统设置同步）";
                                cdChanged = true;
                            }
                            if (liveNow)
                            {
                                cd26.UpdatedUtc = nowCd;
                                Interlocked.Exchange(ref _cd26BtLastSeenTicks, nowCd.Ticks);
                                _cd26BtShown = true;
                            }
                            if (cdChanged)
                            {
                                changed = true;
                                if (!updatedBtKeys.Contains("huawei:cd26se")) updatedBtKeys.Add("huawei:cd26se");
                            }
                        }
                        continue;
                    }
                    if (isBluetooth)
                    {
                        // 蓝牙设备卡片由蓝牙连接监听统一管理，这里只把 BatteryHub 读到的电量回填到已存在的设备上；
                        // 若监听未捕获到该设备（例如纯 BLE 设备），仍交给下面按普通兼容设备展示。
                        bool matchedBluetooth = false;
                        bool appleBridge = AppleBleProtocol.IsAppleAudioName(bd.Name) || AppleBleProtocol.IsAppleAudioName(bd.Detail)
                            || via.IndexOf("苹果", StringComparison.Ordinal) >= 0 || via.IndexOf("apple", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (appleBridge)
                        {
                            // Apple 耳机统一由内置 Apple BLE 驱动按设备地址 + RSSI 单独读取；跳过兼容引擎的 Apple 广播条目，
                            // 避免它把附近其他 AirPods 的「右耳约100%、左耳未知」合并进已配对卡片或另建「附近广播」卡。
                            continue;
                        }
                        if (bd.Connected && bd.Percent >= 0 && bd.Percent <= 100)
                        {
                            DeviceState match = null;
                            for (int i = 0; i < btOwned.Count; i++)
                                if (SameDeviceName(btOwned[i].Name, bd.Name)) { match = btOwned[i]; break; }
                            if (match != null)
                            {
                                matchedBluetooth = true;
                                if (!match.Connected) continue; // 监听判定为未连接，忽略过期的电量数据
                                bool devChanged = false;
                                string det = FormatHubDetail(bd.Detail);
                                bool liveNow = !bd.Asleep;
                                if (liveNow) match.UpdatedUtc = DateTime.UtcNow;
                                if (!match.HasPercent || match.Percent != bd.Percent || match.Charging != bd.Charging || match.Live != liveNow)
                                {
                                    match.HasPercent = true;
                                    match.Percent = Math.Max(0, Math.Min(100, bd.Percent));
                                    match.Charging = bd.Charging;
                                    match.Live = liveNow;
                                    if (liveNow) match.UpdatedUtc = DateTime.UtcNow;
                                    devChanged = true;
                                }
                                if (det.Length > 0)
                                {
                                    if (match.Note != det) { match.Note = det; devChanged = true; }
                                    bool hadParts = match.HasParts;
                                    int oldL = match.LeftPercent, oldR = match.RightPercent, oldC = match.CasePercent;
                                    ParseEarPartsFromText(det, match);
                                    if (!hadParts && match.HasParts || oldL != match.LeftPercent || oldR != match.RightPercent || oldC != match.CasePercent)
                                        devChanged = true;
                                }
                                else if (match.Note == "已连接，正在读取电量…" || match.Note == "已连接（暂未读到电量）" || match.Note == "已连接")
                                {
                                    match.Note = "系统蓝牙电量";
                                    devChanged = true;
                                }
                                if (devChanged)
                                {
                                    if (!updatedBtKeys.Contains(match.Key)) updatedBtKeys.Add(match.Key);
                                    changed = true;
                                }
                            }
                        }
                        if (matchedBluetooth) continue;
                    }
                    bool isKeyboardChip = keyUpper.Contains("0C45:FEFE") || (bd.Kind == "keyboard" && nameUpper.Contains("2.4G DONGLE"));
                    if (isKeyboardChip)
                    {
                        DeviceState kb;
                        if (bd.Connected && bd.Percent >= 0 && bd.Percent <= 100 && _map.TryGetValue("eweadn:x87", out kb))
                        {
                            if (!kb.Live)
                            {
                                kb.HasPercent = true;
                                kb.Percent = bd.Percent;
                                kb.Charging = bd.Charging;
                                kb.Live = true;
                                kb.Connected = true;
                                kb.UpdatedUtc = DateTime.UtcNow;
                                kb.Note = "多品牌兼容引擎（v1.1.0-zh.1）";
                                kbFallbackUsed = true;
                                changed = true;
                            }
                        }
                        continue;
                    }
                    // 第二把 2.4G 键盘（3554:FA09 Compx 接收器，如惠普 HP GT87）由内置 Compx 驱动统一负责，
                    // BatteryHub 会把它识别成 "AULA wireless keyboard"（key: aula:3554:FA09），这里必须过滤掉，避免出现重复键盘卡片。
                    bool isCompxReceiver = keyUpper.Contains("3554:FA09")
                        || (bd.Kind == "keyboard" && nameUpper.Contains("AULA WIRELESS KEYBOARD") && via.IndexOf("2.4", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (isCompxReceiver)
                    {
                        DeviceState ck;
                        if (bd.Connected && bd.Percent >= 0 && bd.Percent <= 100 && _map.TryGetValue(CompxKey, out ck))
                        {
                            // 内置驱动暂时没读到时，用 BatteryHub 的同一颗接收器读数兜底，仍只更新这一张卡片。
                            if (!ck.Live)
                            {
                                ck.HasPercent = true;
                                ck.Percent = bd.Percent;
                                ck.Charging = bd.Charging;
                                ck.Live = true;
                                ck.Connected = true;
                                ck.UpdatedUtc = DateTime.UtcNow;
                                ck.Note = "在线";
                                _lastLiveUtc[CompxKey] = DateTime.UtcNow;
                                changed = true;
                            }
                        }
                        continue;
                    }
                    if (keyUpper.Contains("12D1:10D1")) continue; // 华为 CD26 SE 由内置驱动负责
                    if (keyUpper.Contains("12D1:10DA") || keyUpper.Contains("12D1:10DB")
                        || keyUpper.Contains("12D1:10DC") || keyUpper.Contains("12D1:10DD")) continue; // 华为星跃 GT 由内置 GoPlay 协议驱动负责
                    if (keyUpper.Contains("12D1:10B8")) continue; // 华为 MCU 配件（手写笔 / 磁吸键盘）由内置华为 MCU 驱动负责
                    if (!bd.Connected) continue;
                    if (bd.Percent < 0 || bd.Percent > 100) continue;
                    string bridgeVidPid = OnlineDriverIndex.ExtractVidPid(bd.Key);
                    bool duplicateNative = false;
                    foreach (KeyValuePair<string, DeviceState> existing in _map)
                    {
                        if (existing.Value.IsExtra) continue;
                        if (!string.IsNullOrEmpty(bridgeVidPid) && string.Equals(existing.Value.VidPid, bridgeVidPid, StringComparison.OrdinalIgnoreCase))
                        { duplicateNative = true; break; }
                        if (SameDeviceName(existing.Value.Name, bd.Name)) { duplicateNative = true; break; }
                    }
                    if (duplicateNative) continue;
                    DeviceState e = new DeviceState();
                    e.Key = "hub:" + (string.IsNullOrEmpty(bd.Key) ? bd.Name : bd.Key);
                    bridgeExtraKeys.Add(e.Key);
                    if (_removedKeys.Contains(e.Key)) continue;
                    e.Name = string.IsNullOrEmpty(bd.Name) ? "无线外设" : bd.Name;
                    e.VidPid = bridgeVidPid;
                    e.Via = string.IsNullOrEmpty(bd.Via) ? "系统识别" : bd.Via;
                    e.Source = "多品牌兼容引擎（v1.1.0-zh.1）";
                    e.Kind = ParseKind(bd.Kind);
                    e.HasPercent = true;
                    e.Percent = bd.Percent;
                    e.Charging = bd.Charging;
                    e.Live = !bd.Asleep;
                    e.Connected = true;
                    e.IsExtra = true;
                    if (!bd.Asleep) e.UpdatedUtc = DateTime.UtcNow;
                    string bridgeDet = string.IsNullOrEmpty(bd.Detail) ? "" : bd.Detail.Trim();
                    if (bd.Asleep)
                        e.Note = string.IsNullOrEmpty(bridgeDet) ? "休眠中 · 显示最后已知电量" : (bridgeDet.IndexOf("休眠", StringComparison.Ordinal) >= 0 ? bridgeDet : "休眠中 · " + bridgeDet);
                    else
                        e.Note = string.IsNullOrEmpty(bridgeDet) ? "已连接" : bridgeDet;
                    extras.Add(e);
                }
                // replace extras（保留蓝牙连接监听、USB 音频监听、Compx、华为 MCU 与华为星跃 GT）
                List<string> oldExtraKeys = new List<string>();
                List<string> oldExtraSig = new List<string>();
                foreach (KeyValuePair<string, DeviceState> kv in _map)
                {
                    if (kv.Value.IsExtra && !kv.Key.StartsWith("btcon:", StringComparison.Ordinal)
                        && !kv.Key.StartsWith("appleble:", StringComparison.Ordinal)
                        && !kv.Key.StartsWith("xiaodu:", StringComparison.OrdinalIgnoreCase)
                        && !kv.Key.StartsWith("usbaudio:", StringComparison.OrdinalIgnoreCase)
                        && !kv.Key.StartsWith("ext:", StringComparison.OrdinalIgnoreCase)
                        && kv.Key != CompxKey && kv.Key != HuaweiGtKey
                        && !kv.Key.StartsWith("huawei:mcu:", StringComparison.Ordinal))
                    {
                        oldExtraKeys.Add(kv.Key);
                        DeviceState od = kv.Value;
                        oldExtraSig.Add(kv.Key + "|" + od.Name + "|" + (od.HasPercent ? od.Percent.ToString() : "-") + "|"
                            + (od.Charging ? "1" : "0") + "|" + (od.Connected ? "1" : "0") + "|" + (od.Live ? "1" : "0") + "|" + od.Note);
                    }
                }
                List<string> newExtraSig = new List<string>();
                for (int i = 0; i < extras.Count; i++)
                {
                    DeviceState nd = extras[i];
                    newExtraSig.Add(nd.Key + "|" + nd.Name + "|" + (nd.HasPercent ? nd.Percent.ToString() : "-") + "|"
                        + (nd.Charging ? "1" : "0") + "|" + (nd.Connected ? "1" : "0") + "|" + (nd.Live ? "1" : "0") + "|" + nd.Note);
                }
                oldExtraSig.Sort(StringComparer.Ordinal);
                newExtraSig.Sort(StringComparer.Ordinal);
                bool extrasChanged = string.Join("\n", oldExtraSig.ToArray()) != string.Join("\n", newExtraSig.ToArray());
                foreach (string k in oldExtraKeys) _map.Remove(k);
                foreach (DeviceState e in extras) _map[e.Key] = e;
                LastHubSummary = "兼容引擎扫描到 " + extras.Count + " 个其他外设";
                if (extrasChanged) changed = true;
                if (kbFallbackUsed) SaveCache();
                // 兼容引擎不再上报的已移除设备（hub: 开头）清除移除标记，下次出现时重新识别
                List<string> goneHub = new List<string>();
                foreach (string rk in _removedKeys)
                    if (rk.StartsWith("hub:", StringComparison.OrdinalIgnoreCase) && !bridgeExtraKeys.Contains(rk)) goneHub.Add(rk);
                for (int i = 0; i < goneHub.Count; i++) ClearRemovedKeyLocked(goneHub[i]);
            }
            if (changed) RaiseChanged();
            for (int i = 0; i < updatedBtKeys.Count; i++) EmitUpdateFor(updatedBtKeys[i]);
        }

        private static DeviceKind ParseKind(string kind)
        {
            switch ((kind ?? "").ToLowerInvariant())
            {
                case "mouse": return DeviceKind.Mouse;
                case "keyboard": return DeviceKind.Keyboard;
                case "headset": return DeviceKind.Headset;
                case "gamepad": return DeviceKind.Gamepad;
                default: return DeviceKind.Other;
            }
        }

        public List<DeviceState> Snapshot()
        {
            List<DeviceState> list = new List<DeviceState>();
            lock (_lock)
            {
                DateTime now = DateTime.UtcNow;
                // 固定的主设备排在最前：鼠标、华为星跃 GT（检测到时）、前行者键盘、第二把 2.4G 键盘
                AddSnapshot(list, "huawei:cd26se", now);
                AddSnapshot(list, HuaweiGtKey, now);
                AddSnapshot(list, "eweadn:x87", now);
                AddSnapshot(list, CompxKey, now);
                foreach (KeyValuePair<string, DeviceState> kv in _map)
                {
                    if (kv.Key == "huawei:cd26se" || kv.Key == HuaweiGtKey || kv.Key == "eweadn:x87" || kv.Key == CompxKey) continue;
                    if (_removedKeys.Contains(kv.Key)) continue;
                    if (kv.Key.StartsWith("appleble:", StringComparison.Ordinal) && (now - kv.Value.UpdatedUtc).TotalMinutes > 15) continue;
                    DeviceState c = kv.Value.Clone();
                    list.Add(c);
                }
            }
            // 已连接的设备优先显示；同组内保持原有顺序（稳定插入排序）
            for (int i = 1; i < list.Count; i++)
            {
                DeviceState cur = list[i];
                if (!cur.Connected) continue;
                int j = i - 1;
                while (j >= 0 && !list[j].Connected)
                {
                    list[j + 1] = list[j];
                    j--;
                }
                list[j + 1] = cur;
            }
            return list;
        }

        private void AddSnapshot(List<DeviceState> list, string key, DateTime now)
        {
            DeviceState d;
            if (!_map.TryGetValue(key, out d)) return;
            if (_removedKeys.Contains(key)) return;
            DeviceState c = d.Clone();
            // BatteryHub 语义：设备休眠时不再清空电量，保留最后一次已知读数，由界面变暗显示
            if (!c.IsExtra && c.HasPercent && !c.Live && string.IsNullOrEmpty(c.Note))
                c.Note = "休眠中 · 显示最后已知电量";
            list.Add(c);
        }

        public DeviceState SnapshotOne(string key)
        {
            lock (_lock)
            {
                if (_removedKeys.Contains(key ?? "")) return null;
                DeviceState d;
                if (!_map.TryGetValue(key, out d)) return null;
                return d.Clone();
            }
        }

        /// <summary>返回需要弹出低电量提醒的设备（每个设备 10 分钟内最多一次）。</summary>
        public List<DeviceState> CollectLowBatteryAlerts()
        {
            List<DeviceState> alerts = new List<DeviceState>();
            lock (_lock)
            {
                DateTime now = DateTime.UtcNow;
                foreach (KeyValuePair<string, DeviceState> kv in _map)
                {
                    DeviceState d = kv.Value;
                    if (!d.Live || !d.HasPercent || d.Charging) continue;
                    if (d.Percent >= Config.Threshold) continue;
                    DateTime last;
                    if (_lastAlert.TryGetValue(d.Key, out last) && (now - last).TotalMinutes < 10) continue;
                    _lastAlert[d.Key] = now;
                    alerts.Add(d.Clone());
                }
            }
            return alerts;
        }

        public void EnableDemo(int mousePercent, int keyboardPercent)
        {
            lock (_lock)
            {
                DeviceState m, k;
                if (_map.TryGetValue("huawei:cd26se", out m))
                {
                    if (mousePercent > 0)
                    {
                        m.HasPercent = true; m.Percent = mousePercent; m.Live = true; m.Connected = true; m.Charging = false;
                        m.UpdatedUtc = DateTime.UtcNow; m.Note = "演示模式（非真实读数）";
                    }
                    else
                    {
                        m.HasPercent = false; m.Percent = 0; m.Live = false; m.Connected = true; m.Charging = false;
                        m.Note = "休眠或未上报（蓝牙模式可看电量）";
                    }
                }
                if (_map.TryGetValue("eweadn:x87", out k))
                {
                    k.HasPercent = true; k.Percent = keyboardPercent; k.Live = true; k.Connected = true; k.Charging = false;
                    k.UpdatedUtc = DateTime.UtcNow; k.Note = "演示模式（非真实读数）";
                }
            }
        }

        /// <summary>自检用：模拟 X87 在休眠/唤醒之间切换时的状态，验证连接弹窗实时同步不中断。</summary>
        internal void SetEweadnNoticeStateForTest(int percent, bool live, bool connected)
        {
            lock (_lock)
            {
                DeviceState d;
                if (!_map.TryGetValue("eweadn:x87", out d)) return;
                d.HasPercent = true;
                d.Percent = percent;
                d.Live = live;
                d.Connected = connected;
                d.Note = live ? "2.4G 接收器" : "等待键盘唤醒";
            }
        }

        public void RaiseChanged()
        {
            Action handler = Changed;
            if (handler != null)
            {
                try { handler(); }
                catch { }
            }
        }
    }
}
