using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace PeripheralBattery
{
    public sealed class BatteryAppContext : ApplicationContext
    {
        private readonly AppState _state;
        private readonly MainForm _main;
        private readonly StripForm _strip;
        private readonly TaskbarLyricsForm _lyricsForm;
        private readonly NotifyIcon _tray;
        private readonly GlassContextMenu _menu;
        private readonly Timer _alertTimer;
        private readonly Timer _memTimer;
        private readonly Timer _taskbarTimer;
        private Timer _cleanTimer;
                private LowBatteryPopup _popup;
        private ConnectPopup _connectPopup;
        private NetSpeedForm _netSpeedForm;
        private BluetoothMonitor _btMonitor;
        // v18.5：全局页面宿主 + 设备页面注册表——不再为每种设备硬编码表单字段，
        // 以后新增外设只需在 RegisterDevicePages() 里注册一条记录即可自动适配布局与展开动画。
        private readonly DevicePageRegistry _devicePages = new DevicePageRegistry();
        private readonly GlassPageHost _pages;
        private bool _demoMode;
        private bool _exiting;
        // v18.68：插件+资料/驱动自动适配任务合并标记，避免状态高频刷新时排队大量后台线程
        private int _adaptQueueBusy;
        private int _adaptPending;
        // v18.68.2：小度插件未安装时的一次性托盘提示
        private bool _openPluginHintOnBalloon;
        private Timer _pluginHintTimer;
        // 内置在线更新：后台自动检查定时器与「更新已就绪」托盘气泡标记
        private Timer _appUpdateTimer;
        private bool _updateReadyBalloon;

        public BatteryAppContext(string[] args)
        {
            _state = new AppState();
            // 在创建任何窗口 / 图标之前先应用主题色与背景图，保证全局一致
            GlassUi.ApplyAppearance(_state.Config.Theme, _state.Config.BackgroundFile);
            // v18.54：任务栏透明引擎尽早启动——配置迁移 + 150ms 快速节拍（约 2 秒后回到 300ms），
            // 配合 Program.Main 的 KickStartup 预热线程，让任务栏透明在界面构造完成前就生效。
            try
            {
                if (TaskbarEngine.MigrateConfig(_state.Config.TaskbarTransparency)) _state.SaveConfig();
            }
            catch { }
            _taskbarTimer = new Timer();
            _taskbarTimer.Interval = 150;
            int taskbarWarmTicks = 0;
            _taskbarTimer.Tick += delegate
            {
                try { TaskbarEngine.Tick(_state.Config, false); } catch { }
                // v18.68.9：复用 400ms 任务栏节拍检测“空闲后恢复输入”，唤醒休眠中的 2.4G 键鼠轮询以加快连接弹窗
                try { _state.CheckUserInputResume(); } catch { }
                taskbarWarmTicks++;
                if (taskbarWarmTicks == 1) TaskbarEngine.CancelKickStartup();
                // v18.68.8：预热结束后稳定节拍由 300ms 放宽到 400ms，减少空闲定时器唤醒；状态切换仍即时写入
                if (taskbarWarmTicks == 14 && _taskbarTimer.Interval < 400) _taskbarTimer.Interval = 400;
            };
            _taskbarTimer.Start();
            bool demo = HasArg(args, "--demo");
            bool demoLow = HasArg(args, "--demo-low");
            bool demoConnect = HasArg(args, "--demo-connect");
            bool demoConnectMouse = HasArg(args, "--demo-connect-mouse");
            bool demoCd26Bt = HasArg(args, "--demo-cd26-bt");
            bool demoPaired = HasArg(args, "--demo-paired");
            bool demoCompx = HasArg(args, "--demo-compx");
            bool demoHuawei = HasArg(args, "--demo-huawei");
            bool demoGt = HasArg(args, "--demo-gt");
            bool demoGtSettings = HasArg(args, "--demo-gt-settings");
            bool demoGtKeys = HasArg(args, "--demo-gt-keys");
            bool demoGtMacros = HasArg(args, "--demo-gt-macros");
            int demoTab = demoGtKeys ? 1 : (demoGtMacros ? 2 : 0);
            bool demoEw = HasArg(args, "--demo-eweadn");
            bool demoEwSettings = HasArg(args, "--demo-eweadn-settings");
            bool demoEwLight = HasArg(args, "--demo-eweadn-light");
            bool demoEwKeys = HasArg(args, "--demo-eweadn-keys");
            bool demoEwSocd = HasArg(args, "--demo-eweadn-socd");
            int demoEwTab = demoEwLight ? 1 : (demoEwKeys ? 2 : (demoEwSocd ? 3 : 0));
            bool demoBuds = HasArg(args, "--demo-buds");
            bool demoBudsSettings = HasArg(args, "--demo-buds-settings");
            bool demoBudsSound = HasArg(args, "--demo-buds-sound");
            bool demoBudsGestures = HasArg(args, "--demo-buds-gestures");
            bool demoBudsConnect = HasArg(args, "--demo-buds-connect");
            bool demoBudsFind = HasArg(args, "--demo-buds-find");
            int demoBudsTab = demoBudsSound ? 1 : (demoBudsGestures ? 2 : (demoBudsConnect ? 3 : (demoBudsFind ? 4 : 0)));
            bool demoJbl = HasArg(args, "--demo-jbl");
            bool demoJblInfo = HasArg(args, "--demo-jbl-info");
            bool demoSettings = HasArg(args, "--demo-settings");
            bool demoFold = HasArg(args, "--demo-fold");
            _demoMode = demo || demoLow || demoConnect || demoConnectMouse || demoCd26Bt || demoPaired || demoCompx || demoHuawei || demoGt || demoGtSettings || demoGtKeys || demoGtMacros
                || demoEw || demoEwSettings || demoEwLight || demoEwKeys || demoEwSocd
                || demoBuds || demoBudsSettings || demoBudsSound || demoBudsGestures || demoBudsConnect || demoBudsFind
                || demoJbl || demoJblInfo || demoSettings || demoFold;
            if (demoLow) _state.EnableDemo(4, 78);
            else if (demoFold) _state.EnableDemo(55, 78);
            else if (demo) _state.EnableDemo(55, 78);
            else if (demoSettings) _state.EnableDemo(55, 78);
            else if (demoHuawei) _state.EnableDemo(55, 78);
            else if (demoGt || demoGtSettings || demoGtKeys || demoGtMacros) _state.EnableDemo(46, 78);
            else if (demoCompx) _state.EnableDemo(0, 78);
            else if (demoConnectMouse) _state.EnableDemo(0, 78);
            else if (demoCd26Bt) _state.EnableDemo(0, 78);
            else if (demoBuds || demoBudsSettings || demoBudsSound || demoBudsGestures || demoBudsConnect || demoBudsFind) _state.EnableDemo(55, 78);
            else if (demoConnect || demoPaired) _state.EnableDemo(55, 78);

            // v18.31：彻底取消登录时请求管理员权限与后台预载 AirPods 引擎，避免每次登录都接管蓝牙适配器。
            // 升级用户如果还留有 v18.30 的最高权限登录任务，StartupManager.Apply 会在已提权时自动清理并恢复普通自启。
            StartupManager.Apply(_state.Config.AutoStart);

            _main = new MainForm(_state);
            // 仅创建句柄（不显示主窗口），让后台线程也能安全地 BeginInvoke 到 UI 线程。
            IntPtr forceHandle = _main.Handle;
            // v18.68.9：系统设备节点变化 → 立即唤醒 HID 轮询与蓝牙监听，连接弹窗不再等 4~5 秒轮询间隔
            _main.DeviceChanged = delegate(int wp)
            {
                try { _state.NotifyDeviceChange(wp == 0x7FFF ? "power-resume" : "devicechange"); } catch { }
                try { if (_btMonitor != null) _btMonitor.Poke(); } catch { }
            };
            _pages = new GlassPageHost(_main, delegate { _main.ShowMainWindow(); }, delegate { return _exiting; });
            RegisterDevicePages();
            _main.TestAlertRequested = delegate { ShowTestAlert(); };
            _main.OpenDataFolderRequested = delegate
            {
                try { Process.Start("explorer.exe", "\"" + AppPaths.DataDir + "\""); }
                catch { }
            };
            // 全局路由：主界面不再区分具体设备型号，所有可控制设备的入口/卡片点击都走注册表统一打开。
            _main.CanControlDevice = delegate(DeviceState d) { return _devicePages.CanShowEntry(d); };
            _main.OpenDeviceSettingsRequested = delegate(DeviceState d) { OpenDeviceSettings(d, 0); };
            _main.OpenDeviceInfoRequested = delegate(DeviceState d) { OpenDeviceInfo(d); };
            _main.SettingsRequested = delegate { OpenSettings(); };
            _main.SpeedTestRequested = delegate { OpenNetSpeed(); };

            _menu = BuildMenu();

            _strip = new StripForm(_state);
            _strip.OpenMainRequested = delegate { ShowPrimaryWindow(); };
            _strip.ContextMenuRequested = delegate { ShowGlassMenu(Cursor.Position); };

            // v18.46：任务栏歌词独立窗口（内嵌 / 沉浸 / Dock / 悬浮）
            _lyricsForm = new TaskbarLyricsForm(_state);
            _lyricsForm.StripBoundsProvider = delegate { try { return _strip.GetAnchorBounds(); } catch { return Rectangle.Empty; } };
            _lyricsForm.OpenMainRequested = delegate { ShowPrimaryWindow(); };
            _lyricsForm.OpenSettingsRequested = delegate { OpenSettings(); };
            _lyricsForm.ContextMenuRequested = delegate(Point p) { ShowGlassLyricsMenu(p); };

            _tray = new NotifyIcon();
            _tray.Icon = IconPainter.CreateAppIcon();
            _tray.Text = "掌外 ZhangwaiHub";
            _tray.ContextMenuStrip = null;
            _tray.Visible = true;
            _tray.MouseDoubleClick += delegate { ShowPrimaryWindow(); };
            _tray.MouseUp += delegate(object sender, MouseEventArgs me)
            {
                if (me.Button == MouseButtons.Right)
                {
                    try { Native.SetForegroundWindow(_menu.Handle); } catch { }
                    ShowGlassMenu(Cursor.Position);
                }
            };
            _tray.BalloonTipClicked += delegate
            {
                if (_updateReadyBalloon)
                {
                    _updateReadyBalloon = false;
                    BeginApplyUpdateAndExit();
                }
                else if (_openPluginHintOnBalloon)
                {
                    _openPluginHintOnBalloon = false;
                    try { OpenSettings(true); } catch { }
                }
                else ShowPrimaryWindow();
            };
            // 主题色 / 背景图切换后同步刷新托盘图标、设置窗与任务栏电量条
            GlassUi.AppearanceChanged += delegate
            {
                try { _tray.Icon = IconPainter.CreateAppIcon(); } catch { }
                try { if (_strip != null && _strip.Visible) _strip.Invalidate(); } catch { }
                try
                {
                    if (_pages != null) _pages.InvalidateAll();
                }
                catch { }
            };

            _state.Changed += delegate
            {
                try
                {
                    if (_main.IsHandleCreated && !_main.IsDisposed)
                    {
                        _main.BeginInvoke(new Action(delegate
                        {
                            _main.RefreshCards(false);
                            // 状态一变就同步连接弹窗的电量/状态，不依赖 700ms 定时器，避免出现弹窗读数落后于任务栏的瞬间
                            SyncConnectPopup();
                        }));
                    }
                }
                catch { }
                // v18.31：识别到 Apple / JBL 设备时自动确保对应插件已安装（后台执行，不阻塞界面）
                EnsurePluginsForState();
            };

            _state.ConnectionNotice += OnConnectionNotice;

            if (!_demoMode)
            {
                try { AppUpdater.CleanupStaleOnStartup(); } catch { }
                _state.Start();
                EnsurePluginsForState();
                _state.Log("online model index loaded: " + OnlineDriverIndex.Shared.EntryCount + " models / " + OnlineDriverIndex.Shared.IdCount + " vid:pid (" + OnlineDriverIndex.Shared.LoadedFrom + ")");
                try
                {
                    CompatSupportCatalog.Shared.Load();
                    _state.Log("compat support catalog loaded: " + CompatSupportCatalog.Shared.Count + " models / " + CompatSupportCatalog.Shared.IdCount
                        + " vid:pid, brand portals " + BrandAccessCatalog.Count + " (" + CompatSupportCatalog.Shared.LoadedFrom + ")");
                }
                catch (Exception cex) { _state.Log("compat support catalog load failed: " + cex.Message); }
                OnlineDriverIndex.Shared.RefreshIfStaleAsync(delegate
                {
                    try
                    {
                        if (_main.IsHandleCreated && !_main.IsDisposed)
                        {
                            _main.BeginInvoke(new Action(delegate
                            {
                                _main.RefreshCards(true);
                                _state.RaiseChanged();
                            }));
                        }
                    }
                    catch { }
                }, delegate(string line) { _state.Log(line); });
                try
                {
                    _btMonitor = new BluetoothMonitor();
                    _btMonitor.Connected = delegate(BtDeviceInfo info) { _state.HandleBluetoothConnected(info); };
                    _btMonitor.Disconnected = delegate(BtDeviceInfo info) { _state.HandleBluetoothDisconnected(info); };
                    _btMonitor.PairedAudio = delegate(List<BtDeviceInfo> list) { _state.HandleBluetoothPairedDevices(list); };
                    _btMonitor.Log = delegate(string line) { _state.Log(line); };
                    _btMonitor.Start();
                }
                catch { }
            }
            _strip.SetVisibleForConfig(_state.Config.ShowStrip);

            // v18.62：缓存与垃圾自动维护——启动后低优先级静默执行一次，之后每 6 小时维护一次（设置页可关闭）
            if (!_demoMode)
            {
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        System.Threading.Thread.Sleep(4500);
                        if (_exiting || _state.Config == null || !_state.Config.AutoCleanCache) return;
                        CleanupService.MaintainQuietly();
                    }
                    catch { }
                });
                _cleanTimer = new Timer();
                _cleanTimer.Interval = 6 * 60 * 60 * 1000;
                _cleanTimer.Tick += delegate
                {
                    try
                    {
                        if (_exiting || _state.Config == null || !_state.Config.AutoCleanCache) return;
                        System.Threading.ThreadPool.QueueUserWorkItem(delegate
                        {
                            try { if (!_exiting) CleanupService.MaintainQuietly(); } catch { }
                        });
                    }
                    catch { }
                };
                _cleanTimer.Start();
            }

            // 内置在线更新：启动后后台检查一次，之后每 6 小时检查；是否下载/安装由配置 AutoUpdate 控制
            if (!_demoMode)
            {
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        System.Threading.Thread.Sleep(9000);
                        if (!_exiting) RunAutoAppUpdateCheck();
                    }
                    catch { }
                });
                _appUpdateTimer = new Timer();
                _appUpdateTimer.Interval = 6 * 60 * 60 * 1000;
                _appUpdateTimer.Tick += delegate
                {
                    try
                    {
                        if (_exiting) return;
                        System.Threading.ThreadPool.QueueUserWorkItem(delegate
                        {
                            try { if (!_exiting) RunAutoAppUpdateCheck(); } catch { }
                        });
                    }
                    catch { }
                };
                _appUpdateTimer.Start();
            }

            // v18.31：不再在后台预载 AirPods 直连引擎，也不自动接管蓝牙适配器。
            // 只有用户在 AirPods 设置页明确确认「启用深度控制」后，才会临时启动引擎，退出/停止后自动还原原厂蓝牙驱动。

            _alertTimer = new Timer();
            _alertTimer.Interval = 1000;
            _alertTimer.Tick += delegate
            {
                try { CheckLowBatteryAlerts(); } catch { }
                try { SyncConnectPopup(); } catch { }
            };
            _alertTimer.Start();

            // v18.54：任务栏透明引擎的定时器已提前到构造开头启动（见上），这里只保留低电量/弹窗定时器
            // v18.68.7：低内存整理间隔由 25s 放宽到 75s，减少空闲时频繁 Gen2 GC 停顿；隐藏到托盘时仍会主动整理一次
            _memTimer = new Timer();
            _memTimer.Interval = 75000;
            _memTimer.Tick += delegate
            {
                try
                {
                    if (GlassPageMotion.IsBusy) return;
                    MemoryTidy.Trim(20000);
                }
                catch { }
            };
            Timer settleTimer = new Timer();
            settleTimer.Interval = 3200;
            settleTimer.Tick += delegate
            {
                try
                {
                    settleTimer.Stop();
                    settleTimer.Dispose();
                    if (!GlassPageMotion.IsBusy) MemoryTidy.Trim(0);
                    _memTimer.Start();
                }
                catch { }
            };
            settleTimer.Start();

            // v18.68.2：小度音箱只连局域网且插件未安装时，给一次托盘提示并引导到插件市场
            StartPluginInstallHintCheck();

            bool autoStart = HasArg(args, "--autostart");
            bool hidden = HasArg(args, "--hidden");
            if (autoStart && _state.Config.HideOnAutoStart)
            {
                // 静默自启参数：只显示任务栏电量条和托盘图标（不显示主窗口）。
            }
            else if (hidden)
            {
                // 手动要求隐藏。
            }
            else
            {
                _main.Show();
            }

            if (_demoMode)
            {
                _main.RefreshCards(true);
                _state.RaiseChanged();
                if (demoFold)
                {
                    // v18.22 主界面折叠 / 展开演示：6 台演示设备，主界面默认只显示 3 台并折叠其余，任务栏同样上限 3 台；仅内存生效不写配置
                    _state.SimulatePairedHeadsets();
                    _state.SimulateJblConnectedDemo(false);
                    _state.Config.MainMaxDevices = 3;
                    _state.Config.StripMaxDevices = 3;
                    _state.Config.PriorityDeviceKind = "speaker";
                    try { _state.Config.PriorityDeviceKey = "btcon:JBLDEMO00001"; } catch { }
                    _main.RefreshCards(true);
                }
                else if (demoConnect)
                {
                    _state.SimulateBudsConnected("华为 FreeBuds Pro 2", 82, 81, 90);
                    _state.SimulatePairedHeadsets();
                }
                else if (demoConnectMouse)
                {
                    _state.SimulateMouseConnectedDemo();
                    _state.SimulatePairedHeadsets();
                    _main.BeginInvoke((Action)delegate
                    {
                        System.Windows.Forms.Timer demoTimer = new System.Windows.Forms.Timer();
                        demoTimer.Interval = 1400;
                        demoTimer.Tick += delegate
                        {
                            demoTimer.Stop();
                            demoTimer.Dispose();
                            try { _state.UpdateMouseConnectedDemo(78); } catch { }
                        };
                        demoTimer.Start();
                    });
                }
                else if (demoPaired)
                {
                    _state.SimulatePairedHeadsets();
                }
                else if (demoCd26Bt)
                {
                    _state.SimulateWindowsBtBatteryDemo();
                }
                else if (demoJbl || demoJblInfo)
                {
                    _state.SimulateJblConnectedDemo(demoJbl && !demoJblInfo);
                    if (demoJblInfo)
                    {
                        Timer openTimer = new Timer();
                        openTimer.Interval = 1400;
                        openTimer.Tick += delegate
                        {
                            openTimer.Stop();
                            openTimer.Dispose();
                            DeviceState dev = null;
                            List<DeviceState> snap = _state.Snapshot();
                            for (int i = 0; i < snap.Count; i++)
                                if (snap[i].Kind == DeviceKind.Speaker) { dev = snap[i]; break; }
                            if (dev != null) OpenDeviceInfo(dev);
                        };
                        openTimer.Start();
                    }
                }
                else if (demoSettings)
                {
                    Timer openTimer = new Timer();
                    openTimer.Interval = 1200;
                    openTimer.Tick += delegate
                    {
                        openTimer.Stop();
                        openTimer.Dispose();
                        OpenSettings();
                    };
                    openTimer.Start();
                }
                else if (demoCompx)
                {
                    _state.SimulateCompxKeyboard("惠普 HP GT87 键盘（演示）", 100);
                }
                else if (demoHuawei)
                {
                    _state.SimulateHuaweiMcu(82, 64);
                }
                else if (demoGt || demoGtSettings || demoGtKeys || demoGtMacros)
                {
                    _state.EnableDemoGt(78);
                    if (demoGtSettings || demoGtKeys || demoGtMacros)
                    {
                        Timer openTimer = new Timer();
                        openTimer.Interval = 1500;
                        openTimer.Tick += delegate
                        {
                            openTimer.Stop();
                            openTimer.Dispose();
                            OpenGtSettings(demoTab);
                        };
                        openTimer.Start();
                    }
                }
                else if (demoEw || demoEwSettings || demoEwLight || demoEwKeys || demoEwSocd)
                {
                    _state.EnableDemoEweadn(62, demoEwSocd);
                    if (demoEwSettings || demoEwLight || demoEwKeys || demoEwSocd)
                    {
                        Timer openTimer = new Timer();
                        openTimer.Interval = 1500;
                        openTimer.Tick += delegate
                        {
                            openTimer.Stop();
                            openTimer.Dispose();
                            OpenEweadnSettings(demoEwTab);
                        };
                        openTimer.Start();
                    }
                }
                else if (demoBuds || demoBudsSettings || demoBudsSound || demoBudsGestures || demoBudsConnect || demoBudsFind)
                {
                    _state.SimulateBudsConnected("华为 FreeBuds Pro 2", 82, 81, 90);
                    _state.SimulatePairedHeadsets();
                    if (demoBudsSettings || demoBudsSound || demoBudsGestures || demoBudsConnect || demoBudsFind)
                    {
                        Timer openTimer = new Timer();
                        openTimer.Interval = 1500;
                        openTimer.Tick += delegate
                        {
                            openTimer.Stop();
                            openTimer.Dispose();
                            DeviceState demoDev = new DeviceState();
                            demoDev.Key = "btcon:DEMO00000001";
                            demoDev.Name = "华为 FreeBuds Pro 2";
                            demoDev.Kind = DeviceKind.Headset;
                            demoDev.Connected = true;
                            OpenHuaweiBudsSettings(demoDev, demoBudsTab);
                        };
                        openTimer.Start();
                    }
                }
            }
        }

        /// <summary>把当前应该显示的窗口带到前台：任意已打开页面优先于主界面（统一由 GlassPageHost 管理）。</summary>
        private void ShowPrimaryWindow()
        {
            try
            {
                if (_pages != null)
                {
                    Form active = _pages.ActivePage;
                    if (active != null)
                    {
                        _pages.Activate(active);
                        return;
                    }
                }
            }
            catch { }
            _main.ShowMainWindow();
        }

        /// <summary>取设备卡片在屏幕上的锚点；找不到时退回到主窗口内容区中心。</summary>
        private Rectangle AnchorForDevice(DeviceState d)
        {
            try
            {
                if (d != null)
                {
                    Rectangle r = _main.GetDeviceAnchorScreenRect(d);
                    if (r.Width > 8 && r.Height > 8) return r;
                }
            }
            catch { }
            try
            {
                return new Rectangle(_main.Left + _main.Width / 2 - 44, _main.Top + 164, 88, 88);
            }
            catch { return new Rectangle(400, 200, 88, 88); }
        }

        /// <summary>v18.31：初始化插件管理器，加载已安装的设备插件并注册它们的设置页。</summary>
        private void InitPluginManager()
        {
            try
            {
                ZwPluginHost host = new ZwPluginHost();
                host.Pages = _devicePages;
                host.Log = delegate(string line) { try { _state.Log(line); } catch { } };
                host.RequestRefresh = delegate
                {
                    try
                    {
                        if (_main != null && _main.IsHandleCreated && !_main.IsDisposed)
                            _main.BeginInvoke(new Action(delegate { try { _main.RefreshCards(true); } catch { } }));
                    }
                    catch { }
                };
                // v18.63：插件市场删除插件后，注销该插件注册的设备设置页并刷新主界面卡片
                // v18.67：插件离线发布设备卡片（如小度品牌插件），同时清理该插件拥有的设备卡片
                host.Devices = new ZwPluginDeviceBridge
                {
                    Upsert = delegate(string pluginId, DeviceState d)
                    {
                        try { return _state.UpsertPluginDevice(pluginId, d); } catch { return false; }
                    },
                    RemoveByOwner = delegate(string pluginId)
                    {
                        try { _state.RemovePluginDevices(pluginId); } catch { }
                    },
                    IsRemovedByUser = delegate(string key)
                    {
                        try { return _state.IsKeyRemoved(key); } catch { return false; }
                    },
                    Log = host.Log,
                    RequestRefresh = host.RequestRefresh
                };
                // v18.67：插件可自行维护后台发现循环（如小度局域网 SSDP），由 PluginManager.NotifyDeviceRefresh 通知刷新
                host.PluginRemoved = delegate(string pluginId)
                {
                    try
                    {
                        try { _state.RemovePluginDevices(pluginId); } catch { }
                        if (!string.Equals(pluginId, PluginManager.AppleAirPodsPluginId, StringComparison.OrdinalIgnoreCase))
                        {
                            try { _devicePages.Unregister(pluginId); } catch { }
                        }
                        if (_main != null && _main.IsHandleCreated && !_main.IsDisposed)
                            _main.BeginInvoke(new Action(delegate { try { _main.RefreshCards(true); } catch { } }));
                        try { _state.RaiseChanged(); } catch { }
                    }
                    catch { }
                };
                PluginManager.Shared.RemoteIndexUrl = _state.Config.PluginIndexUrl ?? "";
                PluginManager.Shared.Initialize(host, delegate { RegisterNewPluginsOnUi(); });
                // v18.66：先完成已安装随包插件升级（如 apple-airpods 1.1.0 → 1.2.0），再加载插件 DLL，避免占用旧 DLL 导致升级失败
                PluginManager.Shared.UpgradeInstalledFromRepo();
                PluginManager.Shared.LoadInstalledAndRegister();
            }
            catch (Exception ex) { try { _state.Log("plugin init failed: " + ex.Message); } catch { } }
        }

        private void RegisterNewPluginsOnUi()
        {
            try
            {
                if (_main != null && _main.IsHandleCreated && !_main.IsDisposed)
                {
                    _main.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            PluginManager.Shared.LoadInstalledAndRegister();
                            _main.RefreshCards(true);
                            _state.RaiseChanged();
                        }
                        catch { }
                    }));
                }
                else
                {
                    PluginManager.Shared.LoadInstalledAndRegister();
                }
            }
            catch { }
        }

        private void EnsurePluginsForState()
        {
            try
            {
                if (System.Threading.Interlocked.Exchange(ref _adaptQueueBusy, 1) == 1)
                {
                    // 后台正在跑时又有新设备/状态变化：只记一个待处理标记，当前任务结束后用最新快照补跑一次
                    System.Threading.Interlocked.Exchange(ref _adaptPending, 1);
                    return;
                }
                List<DeviceState> snap = _state.Snapshot();
                List<DeviceState> pluginSnap = new List<DeviceState>(snap);
                try { pluginSnap.AddRange(_state.PluginDiscoveryHintsSnapshot()); } catch { }
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        // v1.0.11：旧版随包预装的 7 个插件首次升级时按当前设备匹配结果清理；未被设备匹配的插件不再默认常驻，
                        // 之后连接对应设备或手动点「安装」时再从 plugins-repo / 在线索引按需安装。
                        try
                        {
                            System.Collections.Generic.HashSet<string> matchedPluginIds = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            if (pluginSnap != null)
                            {
                                for (int mi = 0; mi < pluginSnap.Count; mi++)
                                {
                                    string pid = PluginManager.PluginIdForDevice(pluginSnap[mi]);
                                    if (!string.IsNullOrEmpty(pid)) matchedPluginIds.Add(pid);
                                }
                            }
                            PluginManager.Shared.CleanupLegacyPreinstalledPlugins(matchedPluginIds);
                        }
                        catch { }
                        // v18.68：任何已连接设备都自动匹配插件（安装+启动）；特殊跳过的设备（如小度）用名称线索一并匹配
                        try { PluginManager.Shared.EnsureForDevices(pluginSnap); } catch { }
                        // 资料/驱动后台补充只针对主界面真实设备，避免给仅作插件线索的名称提前写入通用网页资料
                        try { _state.EnsureAdaptationForDevices(snap); } catch { }
                    }
                    finally
                    {
                        System.Threading.Interlocked.Exchange(ref _adaptQueueBusy, 0);
                        if (System.Threading.Interlocked.Exchange(ref _adaptPending, 0) == 1)
                        {
                            try { EnsurePluginsForState(); } catch { }
                        }
                    }
                });
            }
            catch { System.Threading.Interlocked.Exchange(ref _adaptQueueBusy, 0); }
        }

        /// <summary>
        /// 注册内置设备设置页。以后新增外设时只需在这里追加一条 DevicePageRegistration
        /// （匹配条件 + 页面工厂 + 页面类型），主界面的设备设置入口、卡片点击、页面定位、
        /// 主题刷新与全局展开/收起动画都会自动适配，无需修改 MainForm / GlassPageMotion。
        /// </summary>
        private void RegisterDevicePages()
        {
            _devicePages.Register(new DevicePageRegistration
            {
                Id = "huawei-gt",
                DisplayName = "华为星跃鼠标 GT 设备设置",
                PageType = typeof(HuaweiGtForm),
                Match = delegate(DeviceState d) { return d != null && string.Equals(d.Key, "huawei:gt", StringComparison.Ordinal); },
                Create = delegate(AppState st, DeviceState d, int initialTab)
                {
                    IHuaweiGtSession session = null;
                    try
                    {
                        session = st.CreateGtSession();
                        AppState.GtUiBusy = true;
                        HuaweiGtForm f = new HuaweiGtForm(session, initialTab);
                        f.Saved = delegate
                        {
                            try { _state.TriggerRefresh(); } catch { }
                            try { _main.RefreshCards(true); } catch { }
                        };
                        return new DevicePageSession
                        {
                            Page = f,
                            OnClosed = delegate
                            {
                                AppState.GtUiBusy = false;
                                try { _main.RefreshCards(true); } catch { }
                            },
                            OnOpenFailed = delegate
                            {
                                AppState.GtUiBusy = false;
                                if (session != null) { try { session.Dispose(); } catch { } }
                            }
                        };
                    }
                    catch
                    {
                        AppState.GtUiBusy = false;
                        if (session != null) { try { session.Dispose(); } catch { } }
                        throw;
                    }
                }
            });

            _devicePages.Register(new DevicePageRegistration
            {
                Id = "eweadn-x87",
                DisplayName = "前行者 X87 键盘设备设置",
                PageType = typeof(EweadnForm),
                Match = delegate(DeviceState d) { return d != null && string.Equals(d.Key, "eweadn:x87", StringComparison.Ordinal); },
                Create = delegate(AppState st, DeviceState d, int initialTab)
                {
                    IEweadnSession session = null;
                    try
                    {
                        session = st.CreateEweadnSession();
                        AppState.EweadnUiBusy = true;
                        EweadnForm f = new EweadnForm(session, initialTab);
                        f.Saved = delegate
                        {
                            try { _state.TriggerRefresh(); } catch { }
                            try { _main.RefreshCards(true); } catch { }
                        };
                        return new DevicePageSession
                        {
                            Page = f,
                            OnClosed = delegate
                            {
                                AppState.EweadnUiBusy = false;
                                try { _main.RefreshCards(true); } catch { }
                            },
                            OnOpenFailed = delegate
                            {
                                AppState.EweadnUiBusy = false;
                                if (session != null) { try { session.Dispose(); } catch { } }
                            }
                        };
                    }
                    catch
                    {
                        AppState.EweadnUiBusy = false;
                        if (session != null) { try { session.Dispose(); } catch { } }
                        throw;
                    }
                }
            });

            // v18.66：JBL 品牌插件 jbl-portable（plugins\jbl-portable\JblPlugin.dll，原 jbl-flip6 自动迁移），
            // 识别任意 JBL 便携音响后自动安装加载并由插件向本注册表注册设置页（全系资料 + 系统音量，Flip 6 完整控制）；
            // Apple 深度控制引擎也已移入 apple-airpods 插件（plugins\apple-airpods\zw-airpods-engine.exe，v18.38），
            // 基础包不内置；识别到 AirPods 后按需下载安装，只安装不自动启动 / 不自动接管蓝牙。
            InitPluginManager();

            _devicePages.Register(new DevicePageRegistration
            {
                Id = "huawei-buds",
                DisplayName = "华为 FreeBuds 耳机设置",
                PageType = typeof(HuaweiBudsForm),
                Match = delegate(DeviceState d)
                {
                    return d != null && d.Kind == DeviceKind.Headset && HuaweiBudsDriver.IsHuaweiBudsName(d.Name);
                },
                Create = delegate(AppState st, DeviceState d, int initialTab)
                {
                    IHuaweiBudsSession session = null;
                    string key = d != null ? (d.Key ?? "") : "";
                    string selfMac = ""; // 本机识别改由计算机名匹配（btcon: 后是耳机地址，不是本机蓝牙地址）
                    bool marked = false;
                    try
                    {
                        session = st.CreateHuaweiBudsSession(d);
                        // v18.38.4：控制页打开时独占 SPP，后台不再另开连接查电量；页面读数直接回写主状态
                        try { st.SetBudsControlActive(key, true); marked = true; } catch { }
                        Func<bool> connCheck = session.IsDemo
                            ? (Func<bool>)delegate { return true; }
                            : delegate { return st.IsDeviceConnected(key); };
                        HuaweiBudsForm f = new HuaweiBudsForm(session, initialTab, connCheck, selfMac);
                        f.StateRead = delegate(HuaweiBudsState s)
                        {
                            try { st.ApplyBudsControlSnapshot(key, s); } catch { }
                            try { _main.RefreshCards(false); } catch { }
                        };
                        f.Saved = delegate
                        {
                            try { _main.RefreshCards(true); } catch { }
                        };
                        return new DevicePageSession
                        {
                            Page = f,
                            OnClosed = delegate
                            {
                                if (marked) { marked = false; try { st.SetBudsControlActive(key, false); } catch { } }
                                try { st.TriggerRefresh(); } catch { }
                                try { _main.RefreshCards(true); } catch { }
                            },
                            OnOpenFailed = delegate
                            {
                                if (marked) { marked = false; try { st.SetBudsControlActive(key, false); } catch { } }
                                if (session != null) { try { session.Dispose(); } catch { } }
                            }
                        };
                    }
                    catch
                    {
                        if (marked) { try { st.SetBudsControlActive(key, false); } catch { } }
                        if (session != null) { try { session.Dispose(); } catch { } }
                        throw;
                    }
                }
            });

            // Apple AirPods Pro 2 设备设置页：分项电量 + AAP 聆听模式（降噪/通透/自适应/关闭）
            // 匹配全部 Apple 音频耳机；是否支持降噪切换取决于 AirPods 型号与可选的 AAP 桥接通道，页面会如实显示状态。
            _devicePages.Register(new DevicePageRegistration
            {
                Id = "apple-airpods",
                DisplayName = "Apple AirPods 设备设置",
                PageType = typeof(AirPodsForm),
                Match = delegate(DeviceState d)
                {
                    if (d == null || d.Kind != DeviceKind.Headset) return false;
                    return AppleBleProtocol.IsAppleAudioName(d.Name);
                },
                Create = delegate(AppState st, DeviceState d, int initialTab)
                {
                    // v18.21：传入实时快照提供器，AirPods 设置页打开期间持续同步分项电量、盒内/充电状态与更新时间
                    string liveKey = d.Key;
                    AirPodsForm f = new AirPodsForm(d.Name, d.Clone(), delegate { return st != null ? st.SnapshotOne(liveKey) : null; });
                    return new DevicePageSession
                    {
                        Page = f,
                        OnClosed = delegate
                        {
                            try { _state.TriggerRefresh(); } catch { }
                            try { _main.RefreshCards(true); } catch { }
                        }
                    };
                }
            });

            // v18.67：小度智能音箱设备设置页已迁入 plugins\xiaodu-brand 品牌插件，由插件自行注册，
            // 主程序不再内置小度页面、发现循环与型号目录（未安装插件时不加载、不扫描）。

            // 索尼 WI-SP500 设备设置页（v18.20）：官方资料 + 标准 AVRCP 媒体键 / 播放端点音量控制。
            // 注册后主界面卡片自动出现「设备设置 ›」入口，未连接时由全局框架置灰并禁止进入。
            _devicePages.Register(new DevicePageRegistration
            {
                Id = "sony-wisp500",
                DisplayName = "索尼 WI-SP500 设备设置",
                PageType = typeof(SonySpForm),
                Match = delegate(DeviceState d)
                {
                    if (d == null || d.Kind != DeviceKind.Headset) return false;
                    return IconPainter.IsSonyWisp500Name(d.Name);
                },
                Create = delegate(AppState st, DeviceState d, int initialTab)
                {
                    SonySpForm f = new SonySpForm(d.Name, d.Clone());
                    return new DevicePageSession
                    {
                        Page = f,
                        OnClosed = delegate
                        {
                            try { _state.TriggerRefresh(); } catch { }
                            try { _main.RefreshCards(true); } catch { }
                        }
                    };
                }
            });
        }

        /// <summary>
        /// 从设备资料页内打开已注册的设备设置页：仍走全局注册表创建页面（与卡片入口同一工厂、同一套初始参数），
        /// 由 GlassPageMotion.PresentModal 托管，展开/收起动画与主页面一致，关闭后回到设备资料页。
        /// </summary>
        private void OpenDeviceSettingsModal(DeviceInfoForm owner, DeviceState d, Rectangle anchor)
        {
            if (d == null || owner == null || owner.IsDisposed) return;
            if (!_devicePages.CanOperate(d)) return;
            DevicePageRegistration reg = _devicePages.Find(d);
            if (reg == null) return;
            if (GlassPageMotion.IsBusy) return;
            DevicePageSession session = null;
            try
            {
                session = reg.Create(_state, d, 0);
                if (session == null || session.Page == null) return;
                if (reg.PageType == null) reg.PageType = session.Page.GetType();
                DevicePageSession captured = session;
                GlassPageMotion.PresentModal(owner, captured.Page, anchor, delegate
                {
                    if (captured.OnClosed != null) { try { captured.OnClosed(); } catch { } }
                    try { _main.RefreshCards(true); } catch { }
                });
            }
            catch (Exception ex)
            {
                if (session != null && session.OnOpenFailed != null) { try { session.OnOpenFailed(); } catch { } }
                try
                {
                    MessageBox.Show("无法打开" + reg.DisplayName + "：\n" + ex.Message, "掌外 ZhangwaiHub", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch { }
            }
        }

        /// <summary>按注册表统一打开任意设备的设置页：自动取当前卡片锚点、套用全局展开/收起动画并适配屏幕布局。</summary>
        private void OpenDeviceSettings(DeviceState d, int initialTab)
        {
            if (d == null) return;
            if (!_devicePages.CanOperate(d)) return;
            DevicePageRegistration reg = _devicePages.Find(d);
            if (reg == null) return;
            if (!d.Connected) return;
            Form existing = reg.PageType != null ? _pages.Find(reg.PageType) : null;
            if (existing != null)
            {
                _pages.Activate(existing);
                return;
            }
            if (GlassPageMotion.IsBusy) return;
            bool mainWasVisible = _main.Visible;
            Rectangle anchor = AnchorForDevice(d);
            DevicePageSession session = null;
            try
            {
                session = reg.Create(_state, d, initialTab);
                if (session == null || session.Page == null) return;
                // 新外设注册时即使没写 PageType，首次创建后也会自动补全，之后重复点击会复用同一页面。
                if (reg.PageType == null) reg.PageType = session.Page.GetType();
                DevicePageSession captured = session;
                _pages.Present(captured.Page, anchor, delegate(Form closed)
                {
                    if (captured.OnClosed != null) { try { captured.OnClosed(); } catch { } }
                    try { _main.RefreshCards(true); } catch { }
                });
            }
            catch (Exception ex)
            {
                if (session != null && session.OnOpenFailed != null) { try { session.OnOpenFailed(); } catch { } }
                if (mainWasVisible) { try { ShowPrimaryWindow(); } catch { } }
                try
                {
                    MessageBox.Show("无法打开" + reg.DisplayName + "：\n" + ex.Message, "掌外 ZhangwaiHub", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch { }
            }
        }

        private DeviceState FindRegisteredDevice(string pageId, DeviceState preferred, DeviceState fallback)
        {
            if (preferred != null) return preferred;
            DevicePageRegistration reg = _devicePages.FindById(pageId);
            if (reg != null)
            {
                try
                {
                    List<DeviceState> snap = _state.Snapshot();
                    for (int i = 0; i < snap.Count; i++)
                        if (reg.Match(snap[i])) return snap[i];
                }
                catch { }
            }
            return fallback;
        }

        // ── v18.68.2：缺失插件提示 ──
        private void StartPluginInstallHintCheck()
        {
            if (_demoMode) return;
            try
            {
                _pluginHintTimer = new Timer();
                _pluginHintTimer.Interval = 2600;
                _pluginHintTimer.Tick += delegate
                {
                    try
                    {
                        _pluginHintTimer.Stop();
                        _pluginHintTimer.Dispose();
                        _pluginHintTimer = null;
                    }
                    catch { }
                    ShowPluginInstallHintIfNeeded();
                };
                _pluginHintTimer.Start();
            }
            catch { }
        }

        /// <summary>v18.68.2：判断是否需要弹出“小度插件未安装”的一次性托盘提示（可单独自检）。</summary>
        internal static bool ShouldShowPluginInstallHint(bool xiaoduInstalled, List<ZwPluginEntry> entries, string markerPath)
        {
            if (xiaoduInstalled) return false;
            bool available = false;
            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    ZwPluginEntry e = entries[i];
                    if (e != null && string.Equals((e.id ?? "").Trim(), PluginManager.XiaoduBrandPluginId, StringComparison.OrdinalIgnoreCase))
                    {
                        available = true;
                        break;
                    }
                }
            }
            if (!available) return false;
            try { if (!string.IsNullOrEmpty(markerPath) && File.Exists(markerPath)) return false; }
            catch { }
            return true;
        }

        private void ShowPluginInstallHintIfNeeded()
        {
            if (_exiting || _demoMode || _tray == null) return;
            try
            {
                bool installed = PluginManager.Shared.IsInstalled(PluginManager.XiaoduBrandPluginId);
                List<ZwPluginEntry> entries = null;
                try { entries = PluginManager.Shared.ListMarketEntries(); } catch { }
                string marker = Path.Combine(AppPaths.DataDir, "plugin-hint-xiaodu.seen");
                if (!ShouldShowPluginInstallHint(installed, entries, marker)) return;
                _openPluginHintOnBalloon = true;
                _tray.ShowBalloonTip(7000, "掌外插件提示",
                    "小度音箱已改为按需插件，当前尚未安装。\r\n如果家里有小度音箱，请点击此提示打开「设置 → 插件市场」点「安装」；无需蓝牙，安装后会自动发现局域网设备。",
                    ToolTipIcon.Info);
                try
                {
                    if (!Directory.Exists(AppPaths.DataDir)) Directory.CreateDirectory(AppPaths.DataDir);
                    File.WriteAllText(marker, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                }
                catch { }
                _state.Log("plugin hint: xiaodu-brand not installed; tray notice shown");
            }
            catch { }
        }

        private void OpenSettings(bool focusPlugins = false)
        {
            SettingsForm existing = _pages.Find<SettingsForm>();
            if (existing != null)
            {
                if (focusPlugins) { try { existing.FocusPluginMarket(); } catch { } }
                _pages.Activate(existing);
                return;
            }
            if (GlassPageMotion.IsBusy) return;
            try
            {
                SettingsForm f = new SettingsForm(_state);
                if (focusPlugins) { try { f.FocusPluginMarket(); } catch { } }
                f.TestAlertRequested = delegate { ShowTestAlert(); };
                f.OpenDataFolderRequested = delegate
                {
                    try { Process.Start("explorer.exe", "\"" + AppPaths.DataDir + "\""); }
                    catch { }
                };
                f.ExitRequested = delegate { ExitApp(); };
                f.ApplyUpdateRequested = delegate { BeginApplyUpdateAndExit(); };
                Rectangle anchor = _main.GetSettingsAnchorScreenRect();
                _pages.Present(f, anchor, delegate(Form closed)
                {
                    try { _main.LoadConfigToUi(); } catch { }
                });
            }
            catch (Exception ex)
            {
                try
                {
                    MessageBox.Show("无法打开设置：\n" + ex.Message, "掌外 ZhangwaiHub", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch { }
            }
        }

        // ── 兼容旧调用名的薄封装：实际页面创建、布局、动画全部走全局注册表 + GlassPageHost ──
        private void OpenEweadnSettings(int initialTab = 0, DeviceState d = null)
        {
            DeviceState dev = FindRegisteredDevice("eweadn-x87", d, new DeviceState
            {
                Key = "eweadn:x87", Name = "前行者 X87 键盘", Kind = DeviceKind.Keyboard, Connected = true
            });
            OpenDeviceSettings(dev, initialTab);
        }

        private void OpenGtSettings(int initialTab = 0, DeviceState d = null)
        {
            DeviceState dev = FindRegisteredDevice("huawei-gt", d, new DeviceState
            {
                Key = "huawei:gt", Name = "华为星跃鼠标 GT（专业版）", Kind = DeviceKind.Mouse, Connected = true
            });
            OpenDeviceSettings(dev, initialTab);
        }

        private void OpenHuaweiBudsSettings(DeviceState d, int initialTab = 0)
        {
            DeviceState dev = FindRegisteredDevice("huawei-buds", d, new DeviceState
            {
                Key = "btcon:DEMO00000001", Name = "华为 FreeBuds Pro 2", Kind = DeviceKind.Headset, Connected = true
            });
            OpenDeviceSettings(dev, initialTab);
        }

        /// <summary>打开设备资料窗口：统一由 GlassPageHost 托管，隐藏主界面、关闭后恢复主界面，保持同一时间只有一个可见窗口。</summary>
        private void OpenDeviceInfo(DeviceState d)
        {
            if (d == null) return;
            DeviceInfoForm existing = _pages.Find<DeviceInfoForm>();
            if (existing != null)
            {
                _pages.Activate(existing);
                return;
            }
            if (GlassPageMotion.IsBusy) return;
            bool mainWasVisible = _main.Visible;
            Rectangle anchor = AnchorForDevice(d);
            try
            {
                DeviceInfoForm f = new DeviceInfoForm(d);
                DeviceInfoForm infoOwner = f;
                f.ProfileUpdated = delegate(DeviceProfile p)
                {
                    try { _state.RefreshDeviceProfiles(); } catch { }
                    try { _main.RefreshCards(true); } catch { }
                };
                // 全局一致：设备资料页底部的「设备设置」按钮直接复用设备设置注册表（JBL / X87 / 星跃 GT / FreeBuds ...）
                f.SettingsAvailable = delegate(DeviceState dd) { return _devicePages.CanShowEntry(dd); };
                f.SettingsRequested = delegate(DeviceState dd, Rectangle anchorRect) { OpenDeviceSettingsModal(infoOwner, dd, anchorRect); };
                _pages.Present(f, anchor, delegate(Form closed)
                {
                    try { _state.RefreshDeviceProfiles(); } catch { }
                    try { _main.RefreshCards(true); } catch { }
                });
            }
            catch (Exception ex)
            {
                if (mainWasVisible) { try { ShowPrimaryWindow(); } catch { } }
                try
                {
                    MessageBox.Show("无法打开设备资料：\n" + ex.Message, "掌外 ZhangwaiHub", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch { }
            }
        }

        private static bool HasArg(string[] args, string flag)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private void ShowGlassMenu(Point screenPoint)
        {
            try
            {
                if (_menu != null && !_menu.IsDisposed) _menu.ShowMenu(screenPoint);
            }
            catch { }
        }

        private void ShowGlassLyricsMenu(Point screenPoint)
        {
            try
            {
                if (_menu != null && !_menu.IsDisposed) _menu.ShowLyricsMenu(screenPoint);
            }
            catch { }
        }

        private void OpenNetSpeed()
        {
            try
            {
                if (_netSpeedForm != null && !_netSpeedForm.IsDisposed)
                {
                    if (_netSpeedForm.WindowState == FormWindowState.Minimized) _netSpeedForm.WindowState = FormWindowState.Normal;
                    _netSpeedForm.Show();
                    _netSpeedForm.Activate();
                    _netSpeedForm.BringToFront();
                    return;
                }
                _netSpeedForm = new NetSpeedForm();
                _netSpeedForm.FormClosed += delegate { _netSpeedForm = null; };
                _netSpeedForm.Show();
                _netSpeedForm.Activate();
            }
            catch (Exception ex)
            {
                try { _state.Log("open net speed failed: " + ex.Message); } catch { }
            }
        }

        private GlassContextMenu BuildMenu()
        {
            GlassContextMenu menu = new GlassContextMenu(_state);
            menu.OpenMainRequested = delegate { ShowPrimaryWindow(); };
            menu.RefreshRequested = delegate { _state.TriggerRefresh(); };
            menu.ConfigChanged = delegate
            {
                try { _main.LoadConfigToUi(); } catch { }
                try { _strip.RefreshNow(); } catch { }
            };
            menu.StripVisibleChanged = delegate(bool show) { try { _strip.SetVisibleForConfig(show); } catch { } };
            menu.ExitRequested = delegate { ExitApp(); };
            menu.OpenSettingsRequested = delegate { try { OpenSettings(); } catch { } };
            menu.OpenSpeedTestRequested = delegate { try { OpenNetSpeed(); } catch { } };
            return menu;
        }

        private void CheckLowBatteryAlerts()
        {
            List<DeviceState> alerts = _state.CollectLowBatteryAlerts();
            if (alerts.Count == 0) return;
            int threshold = _state.Config.Threshold;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < alerts.Count; i++)
            {
                if (i > 0) sb.Append("\n");
                DeviceState d = alerts[i];
                sb.Append("「").Append(d.Name).Append("」电量仅剩 ").Append(d.Percent).Append("%（阈值 ").Append(threshold).Append("%），请及时充电或更换电池。");
            }
            string msg = sb.ToString();
            ShowPopup("Low battery · 低电量提醒", msg, false);
            // 自定义液态玻璃提醒弹窗已直接展示，不再弹出系统托盘气泡，避免遮挡。
            try { System.Media.SystemSounds.Exclamation.Play(); }
            catch { }
        }

        private void ShowTestAlert()
        {
            int threshold = _state.Config.Threshold;
            string msg = "测试提醒：外设电量低于 " + threshold + "% 时，会像这样在屏幕右下角弹出提示，并在托盘显示气泡提醒。";
            ShowPopup("低电量提醒（测试）", msg, true);
            try { System.Media.SystemSounds.Exclamation.Play(); }
            catch { }
        }

        private void OnConnectionNotice(ConnectionNotice n)
        {
            if (n == null) return;
            try
            {
                if (_main.IsHandleCreated && !_main.IsDisposed)
                {
                    // v18.68.9：记录“检测到连接 → 弹窗已创建”的耗时，便于区分是设备检测慢还是界面创建慢。
                    Stopwatch sw = n.IsUpdate ? null : Stopwatch.StartNew();
                    _main.BeginInvoke(new Action(delegate
                    {
                        ShowConnectPopup(n);
                        if (sw != null)
                        {
                            try { _state.Log("connect popup shown: [" + n.Key + "] " + sw.ElapsedMilliseconds + "ms after notice"); } catch { }
                        }
                    }));
                }
            }
            catch { }
        }

        private void SyncConnectPopup()
        {
            try
            {
                if (_connectPopup == null || _connectPopup.IsDisposed || !_connectPopup.Visible) return;
                string key = _connectPopup.NoticeKey;
                if (string.IsNullOrEmpty(key)) return;
                string msg;
                DeviceKind kind;
                if (!_state.TryGetLiveNoticeMessage(key, out msg, out kind) || string.IsNullOrEmpty(msg)) return;
                if (string.Equals(msg, _connectPopup.CurrentMessage, StringComparison.Ordinal)) return;
                _connectPopup.UpdateContent(msg, kind);
                try { _state.Log("connect popup synced: [" + key + "] " + msg.Replace("\n", " | ")); } catch { }
            }
            catch { }
        }

        private void ShowConnectPopup(ConnectionNotice n)
        {
            if (!_state.Config.ConnectPopup) return;
            if (n.IsUpdate)
            {
                if (_connectPopup != null && !_connectPopup.IsDisposed && _connectPopup.NoticeKey == n.Key)
                {
                    try { _connectPopup.UpdateContent(n.Message, n.Kind); } catch { }
                }
                return;
            }
            // 进入 UI 线程前状态可能已经刷新（例如刚弹出时电量从 53% 更新到 56%）：优先用此刻最新的状态建立弹窗
            string liveMsg;
            DeviceKind liveKind;
            if (!string.IsNullOrEmpty(n.Key) && _state.TryGetLiveNoticeMessage(n.Key, out liveMsg, out liveKind)
                && !string.IsNullOrEmpty(liveMsg))
            {
                n.Message = liveMsg;
                n.Kind = liveKind;
            }
            if (_connectPopup != null && !_connectPopup.IsDisposed)
            {
                try { _connectPopup.CloseImmediate(); } catch { }
            }
            Rectangle anchor;
            try { anchor = _strip != null ? _strip.GetAnchorBounds() : Rectangle.Empty; }
            catch { anchor = Rectangle.Empty; }
            ConnectPopup p = new ConnectPopup(n.Title, n.Message, n.Kind, anchor);
            p.NoticeKey = n.Key;
            p.Clicked = delegate { ShowPrimaryWindow(); };
            _connectPopup = p;
            p.Show();
            try { System.Media.SystemSounds.Asterisk.Play(); }
            catch { }
        }

        private void ShowPopup(string title, string message, bool test)
        {
            if (_popup != null && !_popup.IsDisposed)
            {
                try { _popup.CloseImmediate(); } catch { }
            }
            Rectangle anchor = Rectangle.Empty;
            try { anchor = _strip != null ? _strip.GetAnchorBounds() : Rectangle.Empty; }
            catch { anchor = Rectangle.Empty; }
            LowBatteryPopup p = new LowBatteryPopup(title, message, test, anchor);
            p.Clicked = delegate { ShowPrimaryWindow(); };
            _popup = p;
            p.Show();
        }

        // ───────────────────────── 内置在线更新（自动检查 / 后台下载 / 重启安装） ─────────────────────────

        private void RunAutoAppUpdateCheck()
        {
            try
            {
                if (_exiting || _state == null || _state.Config == null) return;
                if (!AppUpdater.ReadAutoUpdateSetting()) return;
                if (AppUpdater.IsBusy) return;
                string last = _state.Config.LastAppUpdateCheckUtc ?? "";
                DateTime lastDt;
                if (DateTime.TryParse(last, null, System.Globalization.DateTimeStyles.RoundtripKind, out lastDt))
                {
                    double hours = (DateTime.UtcNow - lastDt.ToUniversalTime()).TotalHours;
                    if (hours >= 0 && hours < 6) return;
                }
                _state.Log("app auto update check: begin");
                AppUpdateService.CheckAsync(delegate(AppUpdateResult res)
                {
                    try
                    {
                        if (_exiting || res == null) return;
                        _state.Log("app auto update check: " + (res.Message ?? ""));
                        if (!res.Ok) return;
                        try
                        {
                            if (_main.IsHandleCreated && !_main.IsDisposed)
                            {
                                _main.BeginInvoke(new Action(delegate
                                {
                                    try
                                    {
                                        if (_exiting) return;
                                        AppConfig cfg = _state.Config;
                                        cfg.LastAppUpdateCheckUtc = DateTime.UtcNow.ToString("o");
                                        if (res.HasDownloadStats)
                                        {
                                            cfg.AppUpdateTotalDownloads = res.TotalDownloads;
                                            cfg.AppUpdateLatestDownloads = res.LatestDownloads;
                                            cfg.AppUpdateStatsVersion = res.LatestVersion ?? "";
                                        }
                                        _state.SaveConfig();
                                        try { if (_pages != null) _pages.InvalidateAll(); } catch { }
                                    }
                                    catch { }
                                }));
                            }
                        }
                        catch { }
                        if (!res.HasUpdate) return;
                        if (!AppUpdater.ReadAutoUpdateSetting()) return;
                        if (AppUpdater.HasPendingForVersion(res.LatestVersion))
                        {
                            try
                            {
                                if (!string.Equals(_state.Config.LastAppUpdateNotified, res.LatestVersion, StringComparison.OrdinalIgnoreCase))
                                {
                                    if (_main.IsHandleCreated && !_main.IsDisposed)
                                    {
                                        _main.BeginInvoke(new Action(delegate
                                        {
                                            try
                                            {
                                                if (_exiting) return;
                                                _state.Config.LastAppUpdateNotified = res.LatestVersion;
                                                _state.SaveConfig();
                                                _updateReadyBalloon = true;
                                                _tray.ShowBalloonTip(9000, "掌外更新已就绪", "新版本 " + res.LatestVersion + " 已下载校验完成，点击此提示立即重启并更新。", ToolTipIcon.Info);
                                            }
                                            catch { }
                                        }));
                                    }
                                }
                            }
                            catch { }
                            return;
                        }
                        _state.Log("app auto update: downloading " + res.LatestVersion + " (" + res.Source + ")");
                        AppUpdater.DownloadAndStageAsync(res, delegate(string line) { try { _state.Log("app auto update: " + line); } catch { } }, delegate(bool ok, string msg)
                        {
                            try
                            {
                                if (_exiting) return;
                                _state.Log("app auto update: " + (ok ? "ready " : "failed ") + msg);
                                if (!ok) return;
                                if (!AppUpdater.ReadAutoUpdateSetting()) return;
                                if (string.Equals(_state.Config.LastAppUpdateNotified, res.LatestVersion, StringComparison.OrdinalIgnoreCase)) return;
                                if (_main.IsHandleCreated && !_main.IsDisposed)
                                {
                                    _main.BeginInvoke(new Action(delegate
                                    {
                                        try
                                        {
                                            if (_exiting) return;
                                            _state.Config.LastAppUpdateNotified = res.LatestVersion;
                                            _state.SaveConfig();
                                            try { if (_pages != null) _pages.InvalidateAll(); } catch { }
                                            _updateReadyBalloon = true;
                                            _tray.ShowBalloonTip(9000, "掌外更新已就绪", "新版本 " + res.LatestVersion + " 已下载校验完成，点击此提示立即重启并更新。", ToolTipIcon.Info);
                                        }
                                        catch { }
                                    }));
                                }
                            }
                            catch { }
                        });
                    }
                    catch (Exception ex) { try { _state.Log("app auto update check error: " + ex.Message); } catch { } }
                });
            }
            catch { }
        }

        private void BeginApplyUpdateAndExit()
        {
            if (_exiting) return;
            string err;
            if (!AppUpdater.TryLaunchApply(System.Diagnostics.Process.GetCurrentProcess().Id, out err))
            {
                try { MessageBox.Show("无法启动更新程序：" + err, "掌外更新", MessageBoxButtons.OK, MessageBoxIcon.Warning); } catch { }
                return;
            }
            try { _state.Log("app update: updater launched, exiting for restart"); } catch { }
            ExitApp();
        }

        private void ExitApp()
        {
            _exiting = true;
            try { GlassPageMotion.CancelAll(); } catch { }
            try { _alertTimer.Stop(); _alertTimer.Dispose(); } catch { }
            try { if (_taskbarTimer != null) { _taskbarTimer.Stop(); _taskbarTimer.Dispose(); } } catch { }
            try { TaskbarEngine.Shutdown(); } catch { }
            try { if (_memTimer != null) { _memTimer.Stop(); _memTimer.Dispose(); } } catch { }
            try { if (_cleanTimer != null) { _cleanTimer.Stop(); _cleanTimer.Dispose(); } } catch { }
            try { if (_appUpdateTimer != null) { _appUpdateTimer.Stop(); _appUpdateTimer.Dispose(); } } catch { }
            try { if (_btMonitor != null) { _btMonitor.Dispose(); _btMonitor = null; } } catch { }
            try { PluginManager.Shared.Shutdown(); } catch { }
            try { _state.Stop(); } catch { }
            try { _tray.Visible = false; _tray.Dispose(); } catch { }
            try { if (_popup != null && !_popup.IsDisposed) _popup.Close(); } catch { }
            try { if (_connectPopup != null && !_connectPopup.IsDisposed) _connectPopup.Close(); } catch { }
            try { if (_lyricsForm != null) { if (!_lyricsForm.IsDisposed) _lyricsForm.Close(); _lyricsForm.Dispose(); } } catch { }
            try { if (_menu != null) { if (!_menu.IsDisposed) _menu.Close(); } } catch { }
            try { if (_pages != null) _pages.CloseAll(); } catch { }
            try { _strip.Close(); _strip.Dispose(); } catch { }
            _main.ExitApplication();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (_taskbarTimer != null) { _taskbarTimer.Stop(); _taskbarTimer.Dispose(); } } catch { }
                try { TaskbarEngine.Shutdown(); } catch { }
                try { _tray.Visible = false; _tray.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }
}
