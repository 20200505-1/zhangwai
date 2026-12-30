using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// v18.4 设置页面：原主界面底部的「偏好设置」面板整体并入此页，入口为主界面右上角的齿轮按钮。
    /// 沿用液态玻璃风格，包含常规开关、任务栏耳机盒显示、低电量阈值与测试、型号库更新、主题色、背景图、
    /// 驱动信息包导入导出 / 驱动更新检查 / 清理数据，以及打开数据文件夹与退出程序。
    /// 页面打开 / 关闭由 GlassPageMotion 统一驱动：从齿轮位置由小到大展开，关闭时由大到小缩回齿轮。
    /// </summary>
    public sealed class SettingsForm : Form
    {
        private const float W = 840f;
        private float _winH = 712f;
        private const string GeneralNoteText = "提示：开机自启以普通权限运行，不会在登录时接管蓝牙；AirPods 深度控制只在设置页手动确认后临时启用（会短暂重启蓝牙适配器，停止后自动还原）。";
        private float _generalNoteH = 0f;

        private readonly AppState _state;
        private Bitmap _wall;
        // 极光玻璃底图缓存：底图色团漂移很慢，缓存成位图逐帧直接贴图，避免每帧重复做路径渐变（慢机帧耗时的主要来源之一）
        private Bitmap _backdropCache;
        private int _backdropW, _backdropH;
        private float _backdropClock = float.NaN;
        private bool _backdropDirty = true;
        // v18.68.4：滚动内容层缓存 —— 滚动动画进行中时，把全部卡片按 scroll=0 预渲染成一张位图，逐帧只按滚动偏移贴图切片；
        // 停稳后自动回到实时绘制（恢复 ClearType 清晰文字）。仅在“正在滚动且画面无其它动态内容”时启用。
        private Bitmap _contentLayer;
        private int _contentLayerW, _contentLayerH;
        private bool _contentLayerDirty = true;
        private string _contentLayerSig = "";
        private double _contentDirtyAtMs = -1;
        private double _lastContentBuildMs = -1000;
        private bool _fastScrollFrame;
        private bool _audioMsgShown;
        private readonly Timer _animTimer;
        private readonly Stopwatch _sw = Stopwatch.StartNew();
        private double _lastTickMs = -1;
        private float _animClock;

        private bool _updatingIndex;
        private bool _driverChecking;
        private string _driverStatus = "驱动信息包可跨电脑导入使用；点击「检查驱动更新」联网校验驱动文件版本。";

        private string _hoverKey = "";
        private string _pressedKey = "";
        private bool _dragging;
        private Point _dragOffset;

        private readonly float[] _toggleAnim = new float[10];
        // v18.64：过渡动画状态（弹簧速度 / 悬停渐变 / 滚动惯性 / 插件状态过渡）
        private readonly float[] _toggleVel = new float[10];
        private readonly Dictionary<string, float> _hoverAnim = new Dictionary<string, float>(StringComparer.Ordinal);
        private float _scrollVel;

        public Action TestAlertRequested;
        public Action OpenDataFolderRequested;
        public Action ExitRequested;
        // 用户确认立即重启应用已下载的新版本
        public Action ApplyUpdateRequested;

        // v18.22 布局区域（随内容滚动，坐标已叠加 -_scrollY）
        private readonly RectangleF _closeBtn = new RectangleF(W - 56f, 18f, 34f, 34f);
        private RectangleF _cardGeneral, _cardTray, _cardTaskbar, _cardLyrics, _cardLook, _cardClean, _cardPlugins, _cardDriver, _cardDisplay, _cardAudio;
        // v18.69.0：关于卡片（版本、软件更新、反馈入口、感谢捐赠二维码）
        private RectangleF _cardAbout;
        private float _cardAboutBaseY;
        private RectangleF _btnAboutUpdate, _btnAboutFeedback, _btnAboutSite, _btnAboutGithub, _btnAboutGitee;
        private RectangleF _toggleRow9, _switch9;
        private bool _aboutChecking;
        private bool _aboutDownloading;
        private string _aboutStatus = "点击「检查更新」联网获取掌外最新版本；开启自动更新后会在后台自动下载，重启或下次启动时自动安装。";
        private string _aboutUpdateUrl = "";
        private Bitmap _aboutQrWechat, _aboutQrAlipay, _aboutLogo;
        private const string AboutThanksText = "掌外由个人开发者持续维护，坚持绿色免安装、无广告、无强制登录。如果它帮到了你，欢迎扫码请开发者喝杯咖啡；每一份心意都会用于后续开发、设备测试与服务开销，感谢你的理解与支持！";
        private const string AboutFeedbackText = "遇到问题或有功能建议？点击上方「问题反馈」填写描述并附带脱敏运行日志，自动预填 GitHub Issue，也可保存完整日志包供我们排查。";
        private const string AboutDisclaimerText = "免责声明：掌外为个人开发者作品，与华为、Apple、JBL、小度、索尼等品牌无隶属、合作或背书关系；相关品牌与商标归各自权利人所有。功能与可控制项取决于具体设备型号、固件、连接方式与系统环境。";
        private readonly List<RectangleF> _lyricsModeHits = new List<RectangleF>();
        private readonly List<RectangleF> _lyricsStyleHits = new List<RectangleF>();
        private readonly List<RectangleF> _lyricsAlignHits = new List<RectangleF>();
        private readonly List<RectangleF> _lyricsToggleHits = new List<RectangleF>();
        private static readonly string[] LyricsModeKeys = { "embedded", "immersive", "dock", "floating" };
        private static readonly string[] LyricsModeLabels = { "内嵌任务栏", "沉浸任务栏", "Dock 栏", "悬浮歌词" };
        private static readonly string[] LyricsStyleKeys = { "bar", "capsule", "panel" };
        private static readonly string[] LyricsStyleLabels = { "透明歌词条", "胶囊", "灵动岛面板" };
        private static readonly string[] LyricsAlignKeys = { "left", "center", "right" };
        private static readonly string[] LyricsAlignLabels = { "左对齐", "居中", "右对齐" };
        private static readonly string[] LyricsToggleLabels = { "翻译/下一句", "逐字填充", "显示封面", "歌曲信息" };
        private RectangleF _contentClip, _scrollTrack, _scrollThumb;
        private float _scrollY, _scrollTargetY, _maxScroll, _contentHeight;
        private float _cardDisplayBaseY, _cardAudioBaseY, _cardCleanBaseY, _cardPluginsBaseY, _cardDriverBaseY;
        private RectangleF _stripMaxMinus, _stripMaxPlus, _stripMaxPill;
        private RectangleF _mainMaxMinusR, _mainMaxPlusR, _mainMaxPillR;
        private readonly List<RectangleF> _kindHits = new List<RectangleF>();
        private RectangleF _prioPrev, _prioPill, _prioNext;
        // v18.44.5：任务栏电量条文字/图标颜色
        private RectangleF _stripColorAuto, _stripColorLight, _stripColorDark, _stripColorCustom, _stripColorPick, _stripColorSwatch;
        private readonly List<RectangleF> _audioHits = new List<RectangleF>();

        // 音频播放输出
        private List<AudioOutputDevice> _audioEndpoints = new List<AudioOutputDevice>();
        private string _audioSig = "";
        private string _audioMsg = "";
        private double _audioMsgUntilMs = -1;
        private double _lastAudioPollMs = -1;
        private RectangleF _toggleRow0, _toggleRow1, _toggleRow2, _toggleRow3;
        private RectangleF _switch0, _switch1, _switch2, _switch3;
        // v18.44：任务栏透明度卡片交互区域
        private RectangleF _toggleRow4, _toggleRow5, _switch4, _switch5;
        // v18.45：任务栏实时歌词/播放状态开关
        private RectangleF _toggleRow6, _switch6;
        // v18.63：任务栏歌词卡片内的醒目总开关（与 _toggleRow6 共用 ShowTaskbarMedia 配置）
        private RectangleF _toggleRow8, _switch8;
        private RectangleF _tbColorBtn, _tbOpMinus, _tbOpPill, _tbOpPlus;
        // v18.48：系统托盘文字/图标配色
        private RectangleF _tbTraySystem, _tbTrayLight, _tbTrayDark, _tbTrayPick, _tbTraySwatch;
        // v18.48：任务栏歌词主题色
        private RectangleF _lyricsColorApp, _lyricsColorPick, _lyricsColorSwatch;
        // v18.51：任务栏歌词卡片背景与文字配色
        private RectangleF _lyricsBgGlass, _lyricsBgTrans, _lyricsBgCustom, _lyricsBgSwatch;
        private RectangleF _lyricsBgOpMinus, _lyricsBgOpPill, _lyricsBgOpPlus;
        private RectangleF _lyricsPopOpMinus, _lyricsPopOpPill, _lyricsPopOpPlus;
        private RectangleF _lyricsTextAuto, _lyricsTextDark, _lyricsTextLight;
        private RectangleF _lyricsFloatLock, _lyricsFloatReset;
        private readonly List<RectangleF> _tbStateHits = new List<RectangleF>();
        private readonly List<RectangleF> _tbModeHits = new List<RectangleF>();
        private int _selectedTbState = 0;
        private int _tbActiveStateIndex = 0;
        private bool _tbStateTouched = false; // 用户是否手动选过状态场景；未选过时自动跟随当前活跃场景
        private string _tbStatusText = "";
        private double _lastTbPollMs = -1;
        private RectangleF _hsCaseBtn, _hsAllBtn;
        private RectangleF _thPill, _thMinus, _thPlus;
        private RectangleF _btnTest, _btnModelUpdate;
        private RectangleF _btnBgUpload, _btnBgReset;
        private RectangleF _btnExportPack, _btnImportPack, _btnDriverCheck, _btnCleanData, _btnFolder, _btnExit;
        // v18.62：优化与清理卡片
        private RectangleF _toggleRow7, _switch7, _btnOptimize, _btnRescan;
        private CleanupScanResult _cleanScan;
        private string _cleanSig = "";
        private string _cleanStatus = "一键优化：清理歌词封面缓存、运行日志、临时残留与过期系统临时文件，不影响配置、设备资料与插件";
        private bool _cleanBusy;
        private bool _cleanScanBusy;
        private double _lastCleanPollMs = -1;

        // v18.63：插件市场卡片
        private sealed class PluginRowView
        {
            public string Id = "";
            public string Name = "";
            public string Version = "";
            public string Desc = "";
            public bool Installed;
            public bool Running;
            public long SizeBytes;
            public bool SizeIsInstalled;
            public string DepText = "";
            public bool DepInstalled;
            public string HintText = "";
            public RectangleF RowRect;
            public RectangleF BtnStart;
            public RectangleF BtnRemove;
            public RectangleF BtnInstall;
        }
        private List<PluginRowView> _pluginRows = new List<PluginRowView>();
        private string _pluginSig = "";
        private string _pluginStatus = "";
        private string _pluginStatusOld = "";
        private float _pluginStatusAnim = 1f;
        private bool _pluginBusy;
        private string _pluginConfirmId = "";
        private double _pluginConfirmUntilMs = -1;
        private double _lastPluginPollMs = -1;
        // v18.64：每个插件的连续状态（状态胶囊颜色 / 文案、按钮组、确认删除、状态变化脉冲）
        private sealed class PluginVisualState
        {
            public int StateKey;
            public float State;
            public float StateVel;
            public float Installed;
            public float InstalledVel;
            public float Confirm;
            public float ConfirmVel;
            public float Pulse;
        }
        private readonly Dictionary<string, PluginVisualState> _pluginVisuals = new Dictionary<string, PluginVisualState>(StringComparer.OrdinalIgnoreCase);
        private static readonly string[] PluginStateLabels = { "未安装", "待启用", "运行中" };
        private static readonly Color[] PluginStateBg =
        {
            Color.FromArgb(30, 100, 116, 139),
            Color.FromArgb(36, 217, 119, 6),
            Color.FromArgb(34, 16, 185, 129)
        };
        private static readonly Color[] PluginStateFg =
        {
            Color.FromArgb(255, 71, 85, 105),
            Color.FromArgb(255, 180, 83, 9),
            Color.FromArgb(255, 5, 122, 85)
        };
        private readonly List<RectangleF> _themeHits = new List<RectangleF>();

        // 字体
        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 15.2f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fH2 = new Font("Microsoft YaHei UI", 11.4f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fH3 = new Font("Microsoft YaHei UI", 10.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBody = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fToggle = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fThLabel = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fThVal = new Font("Segoe UI", 9.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fHint = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fHub = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Regular, GraphicsUnit.Point);

        public SettingsForm(AppState state)
        {
            _state = state;
            Text = "设置 · 掌外 ZhangwaiHub";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            KeyPreview = true;
            ClientSize = new Size((int)W, (int)_winH);
            BackColor = Color.FromArgb(238, 246, 255);
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { Icon = IconPainter.CreateAppIcon(); } catch { }
            try { _wall = GlassUi.LoadBackdropBlur(96, 105); } catch { _wall = null; }
            _aboutQrWechat = LoadEmbeddedBitmap("PeripheralBattery.donate_wechat.png");
            _aboutQrAlipay = LoadEmbeddedBitmap("PeripheralBattery.donate_alipay.png");
            _aboutLogo = LoadEmbeddedBitmap("PeripheralBattery.app_logo.png");
            GlassUi.AppearanceChanged += OnAppearanceChanged;
            try { AppUpdater.StatusChanged += OnUpdaterStatusChanged; } catch { }

            try
            {
                int preferred = 900;
                int maxH = Screen.PrimaryScreen.WorkingArea.Height - 40;
                if (maxH < 560) maxH = 560;
                _winH = Math.Min(preferred, maxH);
                ClientSize = new Size((int)W, (int)_winH);
            }
            catch { _winH = 712f; }
            RefreshAudioEndpoints(false);
            RefreshTaskbarStatusNow();
            try
            {
                PendingUpdate pend = AppUpdater.LoadPending();
                if (pend != null && AppUpdateService.CompareVersions(pend.Version, AppUpdateService.CurrentVersion) > 0
                    && !string.IsNullOrEmpty(AppUpdater.FindStagedExe(pend.StagedDir)))
                    _aboutStatus = _state.Config.AutoUpdate
                        ? "新版本 " + pend.Version + " 已下载完成，重启或下次启动时自动更新。"
                        : "新版本 " + pend.Version + " 已下载完成，点击「检查软件更新」可立即重启安装。";
            }
            catch { }
            // 默认选中当前真正生效的场景（例如开着设置窗口时是「有窗口」），避免改了「桌面」却看不到变化
            _selectedTbState = _tbActiveStateIndex;
            RefreshPlugins(false);
            LayoutControls();
            SyncToggleAnim();
            _animTimer = new Timer();
            // v18.68.4：动画定时器 33ms → 15ms（约 60fps 刷新节奏）；配合按真实时间推进的弹簧与内容层缓存，滚动更顺滑
            _animTimer.Interval = 15;
            _animTimer.Tick += delegate { OnAnimTick(); };
            _animTimer.Start();
        }

        /// <summary>v18.68.2：从托盘提示跳转时，直接把设置页滚到插件市场卡片。</summary>
        public void FocusPluginMarket()
        {
            try
            {
                LayoutControls();
                float target = _cardPlugins.Y - 104f;
                if (target < 0f) target = 0f;
                if (target > _maxScroll) target = _maxScroll;
                _scrollTargetY = target;
                _scrollY = target;
                _scrollVel = 0f;
                LayoutControls();
                Invalidate();
            }
            catch { }
        }

        /// <summary>v18.69.0：滚动到设置页底部的「关于掌外」卡片。</summary>
        public void FocusAbout()
        {
            try
            {
                LayoutControls();
                _scrollTargetY = _maxScroll;
                _scrollY = _maxScroll;
                _scrollVel = 0f;
                LayoutControls();
                MarkContentDirty();
                Invalidate();
            }
            catch { }
        }

        private void LayoutControls()
        {
            float oy = -_scrollY;
            _contentClip = new RectangleF(0f, 70f, W, Math.Max(100f, _winH - 84f));

            if (_generalNoteH <= 0f)
            {
                try
                {
                    using (Graphics mg = Graphics.FromHwnd(IntPtr.Zero))
                        _generalNoteH = Math.Max(20f, GlassUi.MeasureWrappedNoteHeight(mg, GeneralNoteText, _fHint, W - 48f - 48f));
                }
                catch { _generalNoteH = 38f; }
            }
            float generalH = 122f + _generalNoteH + 16f;
            float trayY = 76f + generalH + 10f;
            const float trayH = 238f;
            float taskbarY = trayY + trayH + 10f;
            const float taskbarH = 300f;
            float lyricsY = taskbarY + taskbarH + 10f;
            const float lyricsH = 492f;
            float displayY = lyricsY + lyricsH + 10f;
            float audioY = displayY + 206f + 10f;
            _cardGeneral = new RectangleF(24f, 76f + oy, W - 48f, generalH);
            _cardTray = new RectangleF(24f, trayY + oy, W - 48f, trayH);
            _cardTaskbar = new RectangleF(24f, taskbarY + oy, W - 48f, taskbarH);
            _cardLyrics = new RectangleF(24f, lyricsY + oy, W - 48f, lyricsH);
            _cardDisplay = new RectangleF(24f, displayY + oy, W - 48f, 206f);
            _cardDisplayBaseY = displayY;
            int audioRows = Math.Max(1, (_audioEndpoints.Count + 1) / 2);
            float audioH = 44f + audioRows * 38f + 28f;
            _cardAudio = new RectangleF(24f, audioY + oy, W - 48f, audioH);
            _cardAudioBaseY = audioY;
            float lookBaseY = audioY + audioH + 10f;
            _cardLook = new RectangleF(24f, lookBaseY + oy, W - 48f, 134f);
            float cleanY = lookBaseY + 144f;
            _cardCleanBaseY = cleanY;
            _cardClean = new RectangleF(24f, cleanY + oy, W - 48f, 150f);
            // v18.63：插件市场卡片（行数随插件数量自适应）
            float pluginCardY = cleanY + 160f;
            _cardPluginsBaseY = pluginCardY;
            float pluginRowsH = 0f;
            for (int i = 0; i < _pluginRows.Count; i++) pluginRowsH += PluginRowHeight(_pluginRows[i]) + 8f;
            float pluginH = 62f + (_pluginRows.Count == 0 ? 66f : pluginRowsH) + 18f;
            _cardPlugins = new RectangleF(24f, pluginCardY + oy, W - 48f, pluginH);
            _cardDriverBaseY = pluginCardY + pluginH + 10f;
            _cardDriver = new RectangleF(24f, _cardDriverBaseY + oy, W - 48f, 148f);
            // v18.69.0：关于卡片（位于驱动与数据下方）
            float aboutY = _cardDriverBaseY + 148f + 10f;
            _cardAboutBaseY = aboutY;
            const float aboutH = 544f;
            _cardAbout = new RectangleF(24f, aboutY + oy, W - 48f, aboutH);
            float abX = _cardAbout.X + 22f, abY = _cardAbout.Y;
            float abGap = 8f;
            float abBtnW = (_cardAbout.Width - 44f - abGap * 4f) / 5f;
            _toggleRow9 = new RectangleF(abX, abY + 140f, _cardAbout.Width - 44f, 30f);
            _switch9 = new RectangleF(abX + _cardAbout.Width - 44f - 44f, abY + 143f, 44f, 24f);
            _btnAboutUpdate = new RectangleF(abX, abY + 180f, abBtnW, 34f);
            _btnAboutFeedback = new RectangleF(abX + (abBtnW + abGap), abY + 180f, abBtnW, 34f);
            _btnAboutSite = new RectangleF(abX + (abBtnW + abGap) * 2f, abY + 180f, abBtnW, 34f);
            _btnAboutGithub = new RectangleF(abX + (abBtnW + abGap) * 3f, abY + 180f, abBtnW, 34f);
            _btnAboutGitee = new RectangleF(abX + (abBtnW + abGap) * 4f, abY + 180f, abBtnW, 34f);
            _contentHeight = aboutY + aboutH + 22f;
            _maxScroll = Math.Max(0f, _contentHeight - (_winH - 16f));
            if (_scrollY > _maxScroll) _scrollY = _maxScroll;
            if (_scrollTargetY > _maxScroll) _scrollTargetY = _maxScroll;

            // 滚动条轨道与滑块
            _scrollTrack = new RectangleF(W - 12f, 78f, 4f, Math.Max(20f, _winH - 96f));
            if (_maxScroll > 0f)
            {
                float thumbH = Math.Max(36f, _scrollTrack.Height * (_winH / _contentHeight));
                float ty = _scrollTrack.Y + (_scrollTrack.Height - thumbH) * (_scrollY / _maxScroll);
                _scrollThumb = new RectangleF(_scrollTrack.X, ty, 4f, thumbH);
            }
            else _scrollThumb = RectangleF.Empty;

            // 常规：两列 × 两行 开关
            float colW = 366f, gap = 16f;
            float x1 = _cardGeneral.X + 22f, x2 = x1 + colW + gap;
            float r1 = _cardGeneral.Y + 44f, r2 = _cardGeneral.Y + 82f;
            _toggleRow0 = new RectangleF(x1, r1, colW, 30f);
            _toggleRow1 = new RectangleF(x1, r2, colW, 30f);
            _toggleRow2 = new RectangleF(x2, r1, colW, 30f);
            _toggleRow3 = new RectangleF(x2, r2, colW, 30f);
            _switch0 = new RectangleF(x1 + colW - 44f, r1 + 3f, 44f, 24f);
            _switch1 = new RectangleF(x1 + colW - 44f, r2 + 3f, 44f, 24f);
            _switch2 = new RectangleF(x2 + colW - 44f, r1 + 3f, 44f, 24f);
            _switch3 = new RectangleF(x2 + colW - 44f, r2 + 3f, 44f, 24f);

            // 任务栏与提醒
            float tx = _cardTray.X, ty2 = _cardTray.Y;
            float tr1 = ty2 + 46f;
            _hsCaseBtn = new RectangleF(tx + 156f, tr1, 150f, 32f);
            _hsAllBtn = new RectangleF(tx + 314f, tr1, 164f, 32f);
            float tr2 = ty2 + 104f;
            _thPill = new RectangleF(tx + 152f, tr2, 112f, 32f);
            _thMinus = new RectangleF(tx + 154f, tr2, 32f, 32f);
            _thPlus = new RectangleF(tx + 250f, tr2, 32f, 32f);
            _btnModelUpdate = new RectangleF(tx + 792f - 22f - 108f, tr2, 108f, 32f);
            _btnTest = new RectangleF(_btnModelUpdate.X - 8f - 102f, tr2, 102f, 32f);
            float tr3 = ty2 + 154f;
            _stripColorAuto = new RectangleF(tx + 150f, tr3, 70f, 30f);
            _stripColorLight = new RectangleF(tx + 226f, tr3, 70f, 30f);
            _stripColorDark = new RectangleF(tx + 302f, tr3, 70f, 30f);
            _stripColorCustom = new RectangleF(tx + 378f, tr3, 84f, 30f);
            _stripColorPick = new RectangleF(tx + 470f, tr3, 104f, 30f);
            _stripColorSwatch = new RectangleF(tx + 582f, tr3 + 4f, 22f, 22f);
            float trayRowW = (W - 48f) - 44f;
            _toggleRow6 = new RectangleF(tx + 22f, ty2 + 198f, trayRowW, 30f);
            _switch6 = new RectangleF(tx + 22f + trayRowW - 44f, ty2 + 201f, 44f, 24f);

            // 状态栏与主界面显示
            float dx = _cardDisplay.X, dy = _cardDisplay.Y;
            float row1Y = dy + 44f, row2Y = dy + 82f, row3Y = dy + 121f, row4Y = dy + 159f;
            _stripMaxMinus = new RectangleF(dx + 152f, row1Y, 30f, 30f);
            _stripMaxPill = new RectangleF(dx + 182f, row1Y, 96f, 30f);
            _stripMaxPlus = new RectangleF(dx + 248f, row1Y, 30f, 30f);
            _mainMaxMinusR = new RectangleF(dx + 152f, row2Y, 30f, 30f);
            _mainMaxPillR = new RectangleF(dx + 182f, row2Y, 96f, 30f);
            _mainMaxPlusR = new RectangleF(dx + 248f, row2Y, 30f, 30f);
            _kindHits.Clear();
            for (int i = 0; i < DeviceDisplayRules.KindOptions.Length; i++)
                _kindHits.Add(new RectangleF(dx + 146f + i * 64f, row3Y, 58f, 28f));
            _prioPrev = new RectangleF(dx + 148f, row4Y, 30f, 30f);
            _prioPill = new RectangleF(dx + 180f, row4Y, 252f, 30f);
            _prioNext = new RectangleF(dx + 434f, row4Y, 30f, 30f);

            // 任务栏透明度：两列开关 + 7 个状态场景 + 5 个外观模式 + 颜色/透明度
            float tbx = _cardTaskbar.X, tby = _cardTaskbar.Y;
            float tcolW = 366f, tgap = 16f;
            float tx1 = tbx + 22f, tx2 = tx1 + tcolW + tgap;
            float tRow1 = tby + 42f;
            _toggleRow4 = new RectangleF(tx1, tRow1, tcolW, 30f);
            _toggleRow5 = new RectangleF(tx2, tRow1, tcolW, 30f);
            _switch4 = new RectangleF(tx1 + tcolW - 44f, tRow1 + 3f, 44f, 24f);
            _switch5 = new RectangleF(tx2 + tcolW - 44f, tRow1 + 3f, 44f, 24f);
            _tbStateHits.Clear();
            float tbInnerRight = tbx + 792f - 22f;
            float stateW = (tbInnerRight - (tbx + 104f) - 6f * 6f) / 7f;
            for (int i = 0; i < TaskbarEngine.States.Length; i++)
                _tbStateHits.Add(new RectangleF(tbx + 104f + i * (stateW + 6f), tby + 80f, stateW, 30f));
            _tbModeHits.Clear();
            float modeW = (tbInnerRight - (tbx + 104f) - 4f * 8f) / 5f;
            for (int i = 0; i < TaskbarEngine.ModeKeys.Length; i++)
                _tbModeHits.Add(new RectangleF(tbx + 104f + i * (modeW + 8f), tby + 118f, modeW, 30f));
            _tbColorBtn = new RectangleF(tbx + 104f, tby + 156f, 112f, 30f);
            _tbOpPill = new RectangleF(tbx + 270f, tby + 156f, 156f, 30f);
            _tbOpMinus = new RectangleF(_tbOpPill.X + 2f, tby + 156f, 32f, 30f);
            _tbOpPlus = new RectangleF(_tbOpPill.Right - 34f, tby + 156f, 32f, 30f);
            // v18.48：系统托盘文字/图标配色行
            float tTrayY = tby + 192f;
            _tbTraySystem = new RectangleF(tbx + 104f, tTrayY, 92f, 30f);
            _tbTrayLight = new RectangleF(tbx + 202f, tTrayY, 64f, 30f);
            _tbTrayDark = new RectangleF(tbx + 272f, tTrayY, 64f, 30f);
            _tbTrayPick = new RectangleF(tbx + 342f, tTrayY, 104f, 30f);
            _tbTraySwatch = new RectangleF(tbx + 456f, tTrayY + 4f, 22f, 22f);

            // 任务栏歌词（v18.46）：展示模式 / 悬浮样式 / 对齐 / 辅助显示开关
            float lyx = _cardLyrics.X, lyy = _cardLyrics.Y;
            float lInnerX = lyx + 116f, lInnerR = lyx + 792f - 22f;
            _lyricsModeHits.Clear();
            float lModeW = (lInnerR - lInnerX - 3f * 8f) / 4f;
            for (int i = 0; i < LyricsModeKeys.Length; i++)
                _lyricsModeHits.Add(new RectangleF(lInnerX + i * (lModeW + 8f), lyy + 42f, lModeW, 30f));
            _lyricsStyleHits.Clear();
            float lStyleW = (lInnerR - lInnerX - 2f * 8f) / 3f;
            for (int i = 0; i < LyricsStyleKeys.Length; i++)
                _lyricsStyleHits.Add(new RectangleF(lInnerX + i * (lStyleW + 8f), lyy + 84f, lStyleW, 30f));
            _lyricsAlignHits.Clear();
            float lAlignW = (lInnerR - lInnerX - 2f * 8f) / 3f;
            for (int i = 0; i < LyricsAlignKeys.Length; i++)
                _lyricsAlignHits.Add(new RectangleF(lInnerX + i * (lAlignW + 8f), lyy + 124f, lAlignW, 30f));
            _lyricsToggleHits.Clear();
            float lTogW = (lInnerR - lInnerX - 3f * 6f) / 4f;
            for (int i = 0; i < LyricsToggleLabels.Length; i++)
                _lyricsToggleHits.Add(new RectangleF(lInnerX + i * (lTogW + 6f), lyy + 164f, lTogW, 28f));
            // v18.48：歌词主题色（跟随软件 / 自定义）
            _lyricsColorApp = new RectangleF(lInnerX, lyy + 202f, 118f, 30f);
            _lyricsColorPick = new RectangleF(lInnerX + 126f, lyy + 202f, 118f, 30f);
            _lyricsColorSwatch = new RectangleF(lInnerX + 252f, lyy + 206f, 22f, 22f);
            // v18.51：卡片背景（玻璃 / 全透明 / 自定义 + 不透明度）与文字配色
            _lyricsBgGlass = new RectangleF(lInnerX, lyy + 242f, 102f, 30f);
            _lyricsBgTrans = new RectangleF(lInnerX + 110f, lyy + 242f, 84f, 30f);
            _lyricsBgCustom = new RectangleF(lInnerX + 202f, lyy + 242f, 112f, 30f);
            _lyricsBgSwatch = new RectangleF(lInnerX + 324f, lyy + 246f, 22f, 22f);
            _lyricsBgOpMinus = new RectangleF(lInnerX, lyy + 282f, 32f, 30f);
            _lyricsBgOpPill = new RectangleF(lInnerX + 36f, lyy + 282f, 128f, 30f);
            _lyricsBgOpPlus = new RectangleF(lInnerX + 132f, lyy + 282f, 32f, 30f);
            // v18.68.10：点击任务栏内嵌媒体卡弹出的深色液态玻璃迷你播放器透明度
            _lyricsPopOpMinus = new RectangleF(lyx + 474f, lyy + 282f, 32f, 30f);
            _lyricsPopOpPill = new RectangleF(lyx + 510f, lyy + 282f, 124f, 30f);
            _lyricsPopOpPlus = new RectangleF(lyx + 602f, lyy + 282f, 32f, 30f);
            _lyricsTextAuto = new RectangleF(lInnerX, lyy + 322f, 96f, 30f);
            _lyricsTextDark = new RectangleF(lInnerX + 104f, lyy + 322f, 86f, 30f);
            _lyricsTextLight = new RectangleF(lInnerX + 198f, lyy + 322f, 86f, 30f);
            // 悬浮位置：鼠标穿透开关 + 一键回到默认位置（歌词条默认停靠任务栏内）
            _lyricsFloatLock = new RectangleF(lInnerX, lyy + 362f, 160f, 30f);
            _lyricsFloatReset = new RectangleF(lInnerX + 168f, lyy + 362f, 108f, 30f);
            // v18.63：歌词卡片底部总开关
            float lyRowW = _cardLyrics.Width - 44f;
            _toggleRow8 = new RectangleF(lyx + 22f, lyy + 410f, lyRowW, 30f);
            _switch8 = new RectangleF(lyx + 22f + lyRowW - 44f, lyy + 413f, 44f, 24f);

            // 音频播放输出：端点胶囊两列排布
            _audioHits.Clear();
            float ax = _cardAudio.X + 22f, ay = _cardAudio.Y + 44f;
            float aw = (_cardAudio.Width - 44f - 10f) / 2f;
            for (int i = 0; i < _audioEndpoints.Count; i++)
            {
                int col = i % 2, row = i / 2;
                _audioHits.Add(new RectangleF(ax + col * (aw + 10f), ay + row * 38f, aw, 34f));
            }

            // 外观
            float lx = _cardLook.X, ly = _cardLook.Y;
            _themeHits.Clear();
            for (int i = 0; i < GlassUi.Themes.Length; i++)
                _themeHits.Add(new RectangleF(lx + 96f + i * 38f, ly + 48f, 26f, 26f));
            _btnBgUpload = new RectangleF(lx + 96f, ly + 88f, 120f, 30f);
            _btnBgReset = new RectangleF(lx + 224f, ly + 88f, 92f, 30f);

            // v18.62：优化与清理
            float clx = _cardClean.X, cly = _cardClean.Y;
            _btnRescan = new RectangleF(clx + _cardClean.Width - 22f - 92f, cly + 38f, 92f, 34f);
            _btnOptimize = new RectangleF(_btnRescan.X - 8f - 124f, cly + 38f, 124f, 34f);
            float cleanRowW = _cardClean.Width - 44f;
            _toggleRow7 = new RectangleF(clx + 22f, cly + 108f, cleanRowW, 30f);
            _switch7 = new RectangleF(clx + 22f + cleanRowW - 44f, cly + 111f, 44f, 24f);

            // v18.63：插件市场行与按钮（手动启动 / 删除 / 安装）
            float plx = _cardPlugins.X, ply = _cardPlugins.Y;
            float pluginRowY = ply + 62f;
            for (int i = 0; i < _pluginRows.Count; i++)
            {
                PluginRowView pr = _pluginRows[i];
                float rowH = PluginRowHeight(pr);
                RectangleF rr = new RectangleF(plx + 16f, pluginRowY, _cardPlugins.Width - 32f, rowH);
                pluginRowY += rowH + 8f;
                pr.RowRect = rr;
                float btnH = 30f, btnY = rr.Y + (rr.Height - btnH) / 2f;
                if (pr.Installed)
                {
                    pr.BtnRemove = new RectangleF(rr.Right - 12f - 72f, btnY, 72f, btnH);
                    pr.BtnStart = new RectangleF(pr.BtnRemove.X - 8f - 64f, btnY, 64f, btnH);
                    pr.BtnInstall = RectangleF.Empty;
                }
                else
                {
                    pr.BtnInstall = new RectangleF(rr.Right - 12f - 76f, btnY, 76f, btnH);
                    pr.BtnStart = RectangleF.Empty;
                    pr.BtnRemove = RectangleF.Empty;
                }
            }

            // 驱动与数据：六等分按钮
            float ddx = _cardDriver.X + 22f, ddy = _cardDriver.Y + 38f;
            float bw = (792f - 44f - 8f * 5f) / 6f;
            _btnExportPack = new RectangleF(ddx, ddy, bw, 32f);
            _btnImportPack = new RectangleF(ddx + (bw + 8f), ddy, bw, 32f);
            _btnDriverCheck = new RectangleF(ddx + (bw + 8f) * 2f, ddy, bw, 32f);
            _btnCleanData = new RectangleF(ddx + (bw + 8f) * 3f, ddy, bw, 32f);
            _btnFolder = new RectangleF(ddx + (bw + 8f) * 4f, ddy, bw, 32f);
            _btnExit = new RectangleF(ddx + (bw + 8f) * 5f, ddy, bw, 32f);
        }

        /// <summary>枚举 Windows 活动播放端点；仅当端点列表/默认标记变化时重排卡片。</summary>
        private void RefreshAudioEndpoints(bool invalidateOnChange)
        {
            try
            {
                List<AudioOutputDevice> list = AudioEndpointSession.ListRenderDevices();
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                for (int i = 0; i < list.Count; i++)
                    sb.Append(list[i].Id).Append('\u0001').Append(list[i].Name).Append('\u0001').Append(list[i].IsDefault ? '1' : '0').Append('\u0002');
                string sig = sb.ToString();
                if (sig != _audioSig)
                {
                    _audioSig = sig;
                    _audioEndpoints = list;
                    MarkContentDirty();
                    LayoutControls();
                    if (invalidateOnChange) Invalidate();
                }
            }
            catch { }
        }

        private static Color Ink { get { return GlassUi.Ink; } }
        private static Color Muted { get { return Color.FromArgb(255, 71, 85, 105); } }
        private static Color SoftInk { get { return Color.FromArgb(255, 30, 41, 59); } }
        private static Color AccentDeep { get { return GlassUi.Current.PrimaryDeep; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyRoundedRegion();
        }

        private void ApplyRoundedRegion()
        {
            if (!IsHandleCreated) return;
            try
            {
                using (GraphicsPath gp = GlassUi.Round(new RectangleF(0, 0, Width, Height), 26f))
                    Region = new Region(gp);
            }
            catch { }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            _backdropDirty = true;
            MarkContentDirty();
            ApplyRoundedRegion();
        }

        private void OnAppearanceChanged()
        {
            try
            {
                Bitmap old = _wall;
                _wall = GlassUi.LoadBackdropBlur(96, 105);
                if (old != null) old.Dispose();
            }
            catch { }
            _backdropDirty = true;
            MarkContentDirty();
            Invalidate();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SyncToggleAnim();
            try { Activate(); BringToFront(); } catch { }
            Invalidate();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { GlassUi.AppearanceChanged -= OnAppearanceChanged; } catch { }
            try { AppUpdater.StatusChanged -= OnUpdaterStatusChanged; } catch { }
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            try { if (_wall != null) { _wall.Dispose(); _wall = null; } } catch { }
            try { if (_backdropCache != null) { _backdropCache.Dispose(); _backdropCache = null; } } catch { }
            try { if (_contentLayer != null) { _contentLayer.Dispose(); _contentLayer = null; } } catch { }
            try
            {
                _fTitle.Dispose(); _fSub.Dispose(); _fH2.Dispose(); _fH3.Dispose(); _fBody.Dispose();
                _fSmall.Dispose(); _fToggle.Dispose(); _fButton.Dispose(); _fThLabel.Dispose();
                _fThVal.Dispose(); _fHint.Dispose(); _fHub.Dispose();
            }
            catch { }
            base.OnFormClosed(e);
        }

        private bool ToggleValue(int idx)
        {
            AppConfig c = _state.Config;
            if (idx == 0) return c.AutoStart;
            if (idx == 1) return c.HideOnAutoStart;
            if (idx == 2) return c.ShowStrip;
            if (idx == 3) return c.ConnectPopup;
            if (idx == 6 || idx == 8) return c.ShowTaskbarMedia;
            if (idx == 7) return c.AutoCleanCache;
            if (idx == 9) return c.AutoUpdate;
            TaskbarTransparencyConfig tb = c.TaskbarTransparency;
            if (tb == null) return false;
            if (idx == 4) return tb.Enabled;
            return tb.HideBorder;
        }

        private void SyncToggleAnim()
        {
            for (int i = 0; i < _toggleAnim.Length; i++)
            {
                _toggleAnim[i] = ToggleValue(i) ? 1f : 0f;
                _toggleVel[i] = 0f;
            }
        }

        // ───────────────────────── v18.64：过渡动画辅助 ─────────────────────────

        /// <summary>读取悬停进度（0~1）：首次读取时登记，随后由 OnAnimTick 平滑过渡。</summary>
        private float HoverT(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0f;
            float v;
            return _hoverAnim.TryGetValue(key, out v) ? v : 0f;
        }

        private static bool IsHoverTarget(string key, string hover)
        {
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(hover)) return false;
            if (string.Equals(key, hover, StringComparison.Ordinal)) return true;
            if (key.StartsWith("plgrow", StringComparison.Ordinal))
            {
                string idx = key.Substring(6);
                return string.Equals(hover, "plgstart" + idx, StringComparison.Ordinal)
                    || string.Equals(hover, "plgdel" + idx, StringComparison.Ordinal)
                    || string.Equals(hover, "plginst" + idx, StringComparison.Ordinal);
            }
            return false;
        }

        /// <summary>近似临界阻尼的弹簧积分：起步柔顺、落地自然，用于开关、滚动与插件状态过渡。</summary>
        private static bool SpringTo(ref float x, ref float v, float target, float dtSec, float stiffness, float damping)
        {
            if (dtSec <= 0f) return false;
            if (Math.Abs(x - target) < 0.0006f && Math.Abs(v) < 0.004f) { x = target; v = 0f; return false; }
            int steps = Math.Max(1, (int)Math.Ceiling(dtSec / 0.012f));
            float h = dtSec / steps;
            for (int s = 0; s < steps; s++)
            {
                v += (-stiffness * (x - target) - damping * v) * h;
                x += v * h;
            }
            if (Math.Abs(x - target) < 0.0006f && Math.Abs(v) < 0.004f) { x = target; v = 0f; return false; }
            return true;
        }

        private static long PluginDirectoryBytes(string dir)
        {
            long total = 0;
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return 0;
                string[] files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
                for (int i = 0; i < files.Length; i++)
                {
                    try { total += new FileInfo(files[i]).Length; } catch { }
                }
            }
            catch { }
            return total;
        }

        private static float PluginRowHeight(PluginRowView r)
        {
            if (r == null) return 58f;
            return (!string.IsNullOrEmpty(r.DepText) || !string.IsNullOrEmpty(r.HintText)) ? 76f : 58f;
        }

        private static string PluginSizeText(PluginRowView r)
        {
            if (r == null || r.SizeBytes <= 0) return "大小未知";
            return (r.SizeIsInstalled ? "占用 " : "下载 ") + CleanupService.FormatBytes(r.SizeBytes);
        }

        private string PluginSummaryText()
        {
            int installed = 0;
            for (int i = 0; i < _pluginRows.Count; i++)
                if (_pluginRows[i].Installed) installed++;
            return "共 " + _pluginRows.Count + " 个插件 · 已安装 " + installed + " 个 · " + PluginManager.Shared.MarketSourceLabel;
        }

        private void SetPluginStatus(string msg)
        {
            msg = msg ?? "";
            if (string.Equals(_pluginStatus, msg, StringComparison.Ordinal)) return;
            _pluginStatusOld = _pluginStatus;
            _pluginStatus = msg;
            _pluginStatusAnim = 0f;
        }

        private static Color PluginStateColor(Color[] palette, float state)
        {
            if (state <= 0f) return palette[0];
            if (state >= 2f) return palette[2];
            int lo = state >= 1f ? 1 : 0;
            float f = state - lo;
            return GlassUi.MixColor(palette[lo], palette[lo + 1], f);
        }

        private void OnAnimTick()
        {
            double nowMs = _sw.Elapsed.TotalMilliseconds;
            // v18.68.3：慢机上一帧可能耗时数百毫秒，原先 80ms 的封顶会让弹簧/滚动按“帧”而不是按真实时间推进，
            // 滚动要拖 4~5 秒才停稳（期间点击会落在错位的命中区上，表现为点了没反应）。放宽封顶让动画按真实时间收敛。
            double dt = _lastTickMs < 0 ? 33 : Math.Max(0, Math.Min(400, nowMs - _lastTickMs));
            _lastTickMs = nowMs;
            _animClock += (float)(dt / 1000.0);
            float dtSec = (float)(dt / 1000.0);
            bool animating = false;

            // 鼠标悬停：由瞬时切换改为约 55ms 时间常数的柔和渐变
            if (Visible)
            {
                float kh = (float)(1.0 - Math.Exp(-dt / 52.0));
                if (_hoverKey.Length > 0 && !_hoverAnim.ContainsKey(_hoverKey)) _hoverAnim[_hoverKey] = 0f;
                List<string> hoverKeys = new List<string>(_hoverAnim.Keys);
                List<string> hoverZero = null;
                for (int i = 0; i < hoverKeys.Count; i++)
                {
                    string key = hoverKeys[i];
                    float target = IsHoverTarget(key, _hoverKey) ? 1f : 0f;
                    float cur;
                    if (!_hoverAnim.TryGetValue(key, out cur)) continue;
                    float nv = cur + (target - cur) * kh;
                    if (Math.Abs(target - nv) < 0.008f) nv = target;
                    if (nv != cur) { _hoverAnim[key] = nv; animating = true; }
                    if (nv == 0f)
                    {
                        if (hoverZero == null) hoverZero = new List<string>();
                        hoverZero.Add(key);
                    }
                }
                if (hoverZero != null)
                    for (int i = 0; i < hoverZero.Count; i++) _hoverAnim.Remove(hoverZero[i]);
            }

            // 开关：轻微弹性落地，带一点自然的回弹余韵
            for (int i = 0; i < _toggleAnim.Length; i++)
            {
                float target = ToggleValue(i) ? 1f : 0f;
                if (SpringTo(ref _toggleAnim[i], ref _toggleVel[i], target, dtSec, 480f, 33f)) animating = true;
            }

            // 滚轮滚动：柔和加速与减速，避免每格步进突然起停
            if (Visible)
            {
                if (_maxScroll > 0f)
                {
                    float prev = _scrollY;
                    bool moving = SpringTo(ref _scrollY, ref _scrollVel, _scrollTargetY, dtSec, 520f, 48f);
                    if (_scrollY < 0f) { _scrollY = 0f; if (_scrollVel < 0f) _scrollVel = 0f; }
                    if (_scrollY > _maxScroll) { _scrollY = _maxScroll; if (_scrollVel > 0f) _scrollVel = 0f; }
                    if (moving || Math.Abs(_scrollY - prev) > 0.001f)
                    {
                        LayoutControls();
                        animating = true;
                    }
                    else if (_fastScrollFrame)
                    {
                        // v18.68.4：滚动刚停稳，补一帧实时绘制（恢复 ClearType 清晰文字）
                        Invalidate();
                    }
                }
                else { _scrollY = 0f; _scrollVel = 0f; }
            }
            // v18.68.4：滚动动画进行中（约 0.3~0.5s）暂缓各类后台轮询（音频端点枚举 / 插件市场扫描 / 清理扫描 / 任务栏引擎快照），
            // 避免这些几毫秒到几十毫秒的调用插进滚动帧里造成掉帧；滚动一停稳会立刻补跑。
            bool scrollBusy = Visible && (Math.Abs(_scrollY - _scrollTargetY) > 0.0005f || Math.Abs(_scrollVel) > 0.004f);
            // 音频端点每 2 秒自动刷新，插拔耳机 / 音响后无需重开设置页
            if (Visible && !scrollBusy && (nowMs - _lastAudioPollMs > 2000.0))
            {
                _lastAudioPollMs = nowMs;
                RefreshAudioEndpoints(true);
            }
            // v18.44：任务栏透明引擎状态每秒刷新一次（引擎在线/PID/当前生效模式）
            if (Visible && !scrollBusy && (nowMs - _lastTbPollMs > 1000.0))
            {
                _lastTbPollMs = nowMs;
                TaskbarEngineSnapshot snap = TaskbarEngine.GetSnapshot(_state.Config);
                string tbText = TaskbarEngine.FormatStatusLine(snap, _state.Config);
                int activeIdx = TaskbarEngine.StateIndexOf(snap != null ? snap.StateKey : "desktop");
                if (!_tbStateTouched && _selectedTbState != activeIdx)
                {
                    _selectedTbState = activeIdx;
                    MarkContentDirty();
                    animating = true;
                }
                if (!string.Equals(tbText, _tbStatusText, StringComparison.Ordinal) || activeIdx != _tbActiveStateIndex)
                {
                    _tbStatusText = tbText;
                    _tbActiveStateIndex = activeIdx;
                    MarkContentDirty();
                    animating = true;
                }
            }
            if (Visible && !scrollBusy && (nowMs - _lastCleanPollMs > 4000.0))
            {
                _lastCleanPollMs = nowMs;
                RefreshCleanScanAsync();
            }
            // v18.63：插件市场每 3 秒刷新一次（设备识别自动装插件后自动反映），删除确认 4.5 秒后自动失效
            if (_pluginConfirmId.Length > 0 && nowMs > _pluginConfirmUntilMs)
            {
                _pluginConfirmId = "";
                _pluginConfirmUntilMs = -1;
                MarkContentDirty();
                if (_pluginStatus.StartsWith("再次点击", StringComparison.Ordinal))
                    SetPluginStatus(PluginSummaryText());
                animating = true;
            }
            if (Visible && !scrollBusy && (nowMs - _lastPluginPollMs > 3000.0))
            {
                _lastPluginPollMs = nowMs;
                string oldSig = _pluginSig;
                RefreshPlugins(false);
                if (!string.Equals(oldSig, _pluginSig, StringComparison.Ordinal)) { MarkContentDirty(); animating = true; }
            }
            // v18.64：插件状态胶囊颜色 / 文案、按钮组与确认删除的连续过渡
            for (int i = 0; i < _pluginRows.Count; i++)
            {
                PluginRowView row = _pluginRows[i];
                PluginVisualState vs;
                if (!_pluginVisuals.TryGetValue(row.Id, out vs)) continue;
                if (SpringTo(ref vs.State, ref vs.StateVel, (float)vs.StateKey, dtSec, 420f, 38f)) animating = true;
                if (SpringTo(ref vs.Installed, ref vs.InstalledVel, row.Installed ? 1f : 0f, dtSec, 420f, 38f)) animating = true;
                bool confirmTarget = _pluginConfirmId.Length > 0 && string.Equals(_pluginConfirmId, row.Id, StringComparison.OrdinalIgnoreCase);
                if (SpringTo(ref vs.Confirm, ref vs.ConfirmVel, confirmTarget ? 1f : 0f, dtSec, 520f, 40f)) animating = true;
                if (vs.Confirm > 0.01f) animating = true;
                if (vs.Pulse > 0.002f)
                {
                    vs.Pulse *= (float)Math.Exp(-dt / 140.0);
                    if (vs.Pulse < 0.008f) vs.Pulse = 0f;
                    animating = true;
                }
            }
            // 插件市场顶部状态文字：旧文字上移淡出、新文字下移淡入
            if (_pluginStatusAnim < 1f)
            {
                _pluginStatusAnim = Math.Min(1f, _pluginStatusAnim + (float)(dt / 230.0));
                animating = true;
            }
            // v18.68.4：不再在悬停静止/提示显示期间每 tick 全窗重绘——此前鼠标停在任意按钮上就会持续全量重绘（单帧 25ms，占满 UI 线程），
            // 是滚动掉帧、点击发黏的主要来源之一。悬停渐变由上面的 _hoverAnim 推进（变化时 animating=true），提示到期补一帧即可。
            bool audioMsgShowing = nowMs < _audioMsgUntilMs;
            if (_audioMsgShown && !audioMsgShowing) animating = true;
            _audioMsgShown = audioMsgShowing;
            // v18.68.4：画面静止片刻（悬停/弹簧/滚动全部停稳 180ms）后，趁机把滚动内容层预渲染好，下一次滚轮从第一帧起就顺滑
            if (Visible && !animating && !_fastScrollFrame && _scrollY == _scrollTargetY && _scrollVel == 0f
                && !_dragging && _pressedKey.Length == 0 && _pluginConfirmId.Length == 0
                && !_pluginBusy && !_cleanBusy && !_driverChecking && !_updatingIndex && !_aboutChecking && !_aboutDownloading
                && nowMs - _lastContentBuildMs > 260.0 && nowMs - _contentDirtyAtMs > 180.0
                && (_contentLayerDirty || !string.Equals(_contentLayerSig, ContentSig(), StringComparison.Ordinal))
                && HoverSettled() && ToggleSettled() && PluginVisualsSettled())
            {
                PrepareContentLayer();
            }
            if (Visible && (animating || _dragging)) Invalidate();
        }

        // ───────────────────────── 命中测试与鼠标交互 ─────────────────────────

        private string HitKey(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            if (_closeBtn.Contains(pt)) return "close";
            if (pt.Y <= 66f)
            {
                if (pt.Y <= 62f) return "title";
                return "";
            }
            if (pt.X < 20f || pt.X > W - 8f) return "";
            if (_toggleRow0.Contains(pt)) return "toggle0";
            if (_toggleRow1.Contains(pt)) return "toggle1";
            if (_toggleRow2.Contains(pt)) return "toggle2";
            if (_toggleRow3.Contains(pt)) return "toggle3";
            if (_toggleRow4.Contains(pt)) return "toggle4";
            if (_toggleRow5.Contains(pt)) return "toggle5";
            if (_toggleRow6.Contains(pt)) return "toggle6";
            if (_toggleRow7.Contains(pt)) return "toggle7";
            if (_toggleRow8.Contains(pt)) return "toggle8";
            if (_toggleRow9.Contains(pt)) return "toggle9";
            for (int i = 0; i < _pluginRows.Count; i++)
            {
                PluginRowView pr = _pluginRows[i];
                if (pr.Installed && pr.BtnStart.Contains(pt)) return "plgstart" + i;
                if (pr.Installed && pr.BtnRemove.Contains(pt)) return "plgdel" + i;
                if (!pr.Installed && pr.BtnInstall.Contains(pt)) return "plginst" + i;
            }
            for (int i = 0; i < _tbStateHits.Count; i++)
                if (_tbStateHits[i].Contains(pt)) return "tbst" + i;
            for (int i = 0; i < _tbModeHits.Count; i++)
                if (_tbModeHits[i].Contains(pt)) return "tbmode" + i;
            for (int i = 0; i < _lyricsModeHits.Count; i++)
                if (_lyricsModeHits[i].Contains(pt)) return "lymode" + i;
            for (int i = 0; i < _lyricsStyleHits.Count; i++)
                if (_lyricsStyleHits[i].Contains(pt)) return "lystyle" + i;
            for (int i = 0; i < _lyricsAlignHits.Count; i++)
                if (_lyricsAlignHits[i].Contains(pt)) return "lyalign" + i;
            for (int i = 0; i < _lyricsToggleHits.Count; i++)
                if (_lyricsToggleHits[i].Contains(pt)) return "lytog" + i;
            if (_tbColorBtn.Contains(pt)) return "tbcolor";
            if (_tbOpMinus.Contains(pt)) return "tbop-";
            if (_tbOpPlus.Contains(pt)) return "tbop+";
            if (_tbOpPill.Contains(pt)) return "tbop0";
            if (_tbTraySystem.Contains(pt)) return "tbtraysys";
            if (_tbTrayLight.Contains(pt)) return "tbtraylight";
            if (_tbTrayDark.Contains(pt)) return "tbtraydark";
            if (_tbTrayPick.Contains(pt)) return "tbtraypick";
            if (_lyricsColorApp.Contains(pt)) return "lycolorapp";
            if (_lyricsColorPick.Contains(pt)) return "lycolorpick";
            if (_lyricsBgGlass.Contains(pt)) return "lybgglass";
            if (_lyricsBgTrans.Contains(pt)) return "lybgtrans";
            if (_lyricsBgCustom.Contains(pt)) return "lybgcustom";
            if (_lyricsBgSwatch.Contains(pt)) return "lybgcustom";
            if (_lyricsBgOpMinus.Contains(pt)) return "lybgop-";
            if (_lyricsBgOpPlus.Contains(pt)) return "lybgop+";
            if (_lyricsBgOpPill.Contains(pt)) return "lybgop0";
            if (_lyricsPopOpMinus.Contains(pt)) return "lypopop-";
            if (_lyricsPopOpPlus.Contains(pt)) return "lypopop+";
            if (_lyricsPopOpPill.Contains(pt)) return "lypopop0";
            if (_lyricsTextAuto.Contains(pt)) return "lytxtauto";
            if (_lyricsTextDark.Contains(pt)) return "lytxtdark";
            if (_lyricsTextLight.Contains(pt)) return "lytxtlight";
            if (_lyricsFloatLock.Contains(pt)) return "lyfloatlock";
            if (_lyricsFloatReset.Contains(pt)) return "lyfloatreset";
            if (_hsCaseBtn.Contains(pt)) return "hscase";
            if (_hsAllBtn.Contains(pt)) return "hsall";
            if (_thMinus.Contains(pt)) return "th-";
            if (_thPlus.Contains(pt)) return "th+";
            if (_thPill.Contains(pt)) return "thpill";
            if (_btnTest.Contains(pt)) return "test";
            if (_btnModelUpdate.Contains(pt)) return "model";
            if (_stripColorAuto.Contains(pt)) return "scauto";
            if (_stripColorLight.Contains(pt)) return "sclight";
            if (_stripColorDark.Contains(pt)) return "scdark";
            if (_stripColorCustom.Contains(pt)) return "sccustom";
            if (_stripColorPick.Contains(pt)) return "scpick";
            if (_stripMaxMinus.Contains(pt)) return "strip-";
            if (_stripMaxPlus.Contains(pt)) return "strip+";
            if (_stripMaxPill.Contains(pt)) return "strip0";
            if (_mainMaxMinusR.Contains(pt)) return "main-";
            if (_mainMaxPlusR.Contains(pt)) return "main+";
            if (_mainMaxPillR.Contains(pt)) return "main0";
            for (int i = 0; i < _kindHits.Count; i++)
                if (_kindHits[i].Contains(pt)) return "kind" + i;
            if (_prioPrev.Contains(pt)) return "prio-";
            if (_prioNext.Contains(pt)) return "prio+";
            if (_prioPill.Contains(pt)) return "prio0";
            for (int i = 0; i < _audioHits.Count; i++)
                if (_audioHits[i].Contains(pt)) return "audio" + i;
            if (_btnBgUpload.Contains(pt)) return "bgup";
            if (_btnBgReset.Contains(pt)) return "bgreset";
            for (int i = 0; i < _themeHits.Count; i++)
            {
                RectangleF hr = _themeHits[i];
                if (hr.Contains(pt) || new RectangleF(hr.X - 3f, hr.Y - 3f, hr.Width + 6f, hr.Height + 6f).Contains(pt)) return "theme" + i;
            }
            if (_btnExportPack.Contains(pt)) return "exportpack";
            if (_btnImportPack.Contains(pt)) return "importpack";
            if (_btnDriverCheck.Contains(pt)) return "drvcheck";
            if (_btnCleanData.Contains(pt)) return "cleandata";
            if (_btnOptimize.Contains(pt)) return "optimize";
            if (_btnRescan.Contains(pt)) return "cleanrescan";
            if (_btnFolder.Contains(pt)) return "folder";
            if (_btnExit.Contains(pt)) return "exit";
            if (_btnAboutUpdate.Contains(pt)) return "aboutupdate";
            if (_btnAboutFeedback.Contains(pt)) return "aboutfeedback";
            if (_btnAboutSite.Contains(pt)) return "aboutsite";
            if (_btnAboutGithub.Contains(pt)) return "aboutgithub";
            if (_btnAboutGitee.Contains(pt)) return "aboutgitee";
            return "";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                Point sp = Cursor.Position;
                Location = new Point(sp.X - _dragOffset.X, sp.Y - _dragOffset.Y);
                return;
            }
            string key = HitKey(e.Location);
            if (key != _hoverKey)
            {
                _hoverKey = key;
                MarkContentDirty();
                Invalidate();
            }
            Cursor = key.Length == 0 ? Cursors.Default : (key == "title" ? Cursors.SizeAll : Cursors.Hand);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_dragging) return;
            if (_hoverKey.Length > 0) { _hoverKey = ""; MarkContentDirty(); Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            // v18.68.3：上一帧之后滚动还没停稳时（慢帧下画面与命中区会短暂错位），先直接落到目标位置再判定命中，
            // 保证“按下就生效”，不再出现点了没反应。
            if (_maxScroll > 0f && (Math.Abs(_scrollY - _scrollTargetY) > 0.5f || Math.Abs(_scrollVel) > 4f))
            {
                _scrollY = _scrollTargetY;
                if (_scrollY < 0f) _scrollY = 0f;
                if (_scrollY > _maxScroll) _scrollY = _maxScroll;
                _scrollVel = 0f;
                LayoutControls();
                Invalidate();
            }
            string k = HitKey(e.Location);
            _hoverKey = k;
            MarkContentDirty();
            if (k == "title")
            {
                _dragging = true;
                Point sp = Cursor.Position;
                _dragOffset = new Point(sp.X - Location.X, sp.Y - Location.Y);
                Capture = true;
                return;
            }
            _pressedKey = k;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                Capture = false;
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            string hit = HitKey(e.Location);
            string pressed = _pressedKey;
            _pressedKey = "";
            MarkContentDirty();   // v18.68.4：任意点击都可能改变配置/状态，内容层缓存一律标脏
            Invalidate();
            if (pressed.Length == 0 || pressed != hit) return;

            if (pressed == "close") { Close(); return; }
            if (pressed == "hscase") { _state.SetHeadsetStripMode("case"); _state.RaiseChanged(); Invalidate(); return; }
            if (pressed == "hsall") { _state.SetHeadsetStripMode("all"); _state.RaiseChanged(); Invalidate(); return; }
            if (pressed == "th-") { SetThreshold(_state.Config.Threshold - 1); return; }
            if (pressed == "th+") { SetThreshold(_state.Config.Threshold + 1); return; }
            if (pressed == "thpill") { SetThreshold(_state.Config.Threshold); return; }
            if (pressed == "scauto") { _state.SetStripColor("auto", _state.Config.StripColorHex); Invalidate(); return; }
            if (pressed == "sclight") { _state.SetStripColor("light", _state.Config.StripColorHex); Invalidate(); return; }
            if (pressed == "scdark") { _state.SetStripColor("dark", _state.Config.StripColorHex); Invalidate(); return; }
            if (pressed == "sccustom") { _state.SetStripColor("custom", _state.Config.StripColorHex); Invalidate(); return; }
            if (pressed == "scpick") { PickStripColor(); return; }
            if (pressed == "strip-") { _state.SetStripMaxDevices(StepMaxCount(_state.Config.StripMaxDevices, -1)); Invalidate(); return; }
            if (pressed == "strip+") { _state.SetStripMaxDevices(StepMaxCount(_state.Config.StripMaxDevices, 1)); Invalidate(); return; }
            if (pressed == "main-") { _state.SetMainMaxDevices(StepMaxCount(_state.Config.MainMaxDevices, -1)); Invalidate(); return; }
            if (pressed == "main+") { _state.SetMainMaxDevices(StepMaxCount(_state.Config.MainMaxDevices, 1)); Invalidate(); return; }
            if (pressed == "prio0") { _state.SetPriorityDeviceKey(""); Invalidate(); return; }
            if (pressed == "prio-") { CyclePriorityDevice(-1); return; }
            if (pressed == "prio+") { CyclePriorityDevice(1); return; }
            if (pressed.StartsWith("kind"))
            {
                int ki;
                if (int.TryParse(pressed.Substring(4), out ki) && ki >= 0 && ki < DeviceDisplayRules.KindOptions.Length)
                {
                    _state.SetPriorityDeviceKind(DeviceDisplayRules.KindOptions[ki].Key);
                    Invalidate();
                }
                return;
            }
            if (pressed.StartsWith("audio"))
            {
                int ai;
                if (int.TryParse(pressed.Substring(5), out ai)) SwitchAudioOutput(ai);
                return;
            }
            if (pressed == "test") { if (TestAlertRequested != null) TestAlertRequested(); return; }
            if (pressed == "model") { UpdateOnlineModelIndex(); return; }
            if (pressed.StartsWith("tbst"))
            {
                int si;
                if (int.TryParse(pressed.Substring(4), out si) && si >= 0 && si < TaskbarEngine.States.Length)
                {
                    _selectedTbState = si;
                    // 点回当前实际状态时恢复自动跟随；只有手动查看其它场景时才锁定选择。
                    _tbStateTouched = si != _tbActiveStateIndex;
                    Invalidate();
                }
                return;
            }
            if (pressed.StartsWith("tbmode"))
            {
                int mi;
                if (int.TryParse(pressed.Substring(6), out mi)) SelectTaskbarMode(mi);
                return;
            }
            if (pressed == "tbcolor") { PickTaskbarColor(); return; }
            if (pressed == "tbop-") { StepTaskbarOpacity(-5); return; }
            if (pressed == "tbop+") { StepTaskbarOpacity(5); return; }
            if (pressed == "tbop0") { StepTaskbarOpacity(0); return; }
            if (pressed == "tbtraysys") { SetTrayColorMode("auto"); return; }
            if (pressed == "tbtraylight") { SetTrayColorMode("light"); return; }
            if (pressed == "tbtraydark") { SetTrayColorMode("dark"); return; }
            if (pressed == "tbtraypick") { PickTrayColor(); return; }
            if (pressed == "lycolorapp") { ApplyLyricsChange(delegate (TaskbarLyricsConfig cfg) { cfg.ColorMode = "app"; }); return; }
            if (pressed == "lycolorpick") { PickLyricsColor(); return; }
            if (pressed == "lybgglass") { ApplyLyricsChange(delegate (TaskbarLyricsConfig cfg) { cfg.BgMode = "glass"; }); return; }
            if (pressed == "lybgtrans") { ApplyLyricsChange(delegate (TaskbarLyricsConfig cfg) { cfg.BgMode = "transparent"; }); return; }
            if (pressed == "lybgcustom") { PickLyricsBgColor(); return; }
            if (pressed == "lybgop-") { StepLyricsBgOpacity(-5); return; }
            if (pressed == "lybgop+") { StepLyricsBgOpacity(5); return; }
            if (pressed == "lypopop-") { StepLyricsPopupOpacity(-5); return; }
            if (pressed == "lypopop+") { StepLyricsPopupOpacity(5); return; }
            if (pressed == "lytxtauto") { ApplyLyricsChange(delegate (TaskbarLyricsConfig cfg) { cfg.TextMode = "auto"; }); return; }
            if (pressed == "lytxtdark") { ApplyLyricsChange(delegate (TaskbarLyricsConfig cfg) { cfg.TextMode = "dark"; }); return; }
            if (pressed == "lytxtlight") { ApplyLyricsChange(delegate (TaskbarLyricsConfig cfg) { cfg.TextMode = "light"; }); return; }
            if (pressed == "lyfloatlock" || pressed == "lyfloatreset")
            {
                TaskbarLyricsConfig cur = _state.Config.TaskbarLyrics;
                bool floatReady = _state.Config.ShowTaskbarMedia && cur != null
                    && string.Equals(TaskbarLyricsConfig.NormalizeMode(cur.Mode), "floating", StringComparison.OrdinalIgnoreCase);
                if (!floatReady) return;
                if (pressed == "lyfloatlock")
                {
                    ApplyLyricsChange(delegate (TaskbarLyricsConfig cfg) { cfg.Locked = !cfg.Locked; });
                }
                else
                {
                    ApplyLyricsChange(delegate (TaskbarLyricsConfig cfg)
                    {
                        cfg.FloatX = -1;
                        cfg.FloatY = -1;
                        if (TaskbarLyricsConfig.NormalizeFloatStyle(cfg.FloatStyle) == "panel")
                        {
                            cfg.IslandCollapse = "taskbar";
                            cfg.IslandTaskbarX = -1;
                            cfg.IslandTaskbarY = -1;
                        }
                    });
                }
                return;
            }
            if (pressed.StartsWith("lymode"))
            {
                int li;
                if (int.TryParse(pressed.Substring(6), out li) && li >= 0 && li < LyricsModeKeys.Length)
                    ApplyLyricsChange(delegate (TaskbarLyricsConfig cfg) { cfg.Mode = LyricsModeKeys[li]; });
                return;
            }
            if (pressed.StartsWith("lystyle"))
            {
                int li;
                if (int.TryParse(pressed.Substring(7), out li) && li >= 0 && li < LyricsStyleKeys.Length)
                    ApplyLyricsChange(delegate (TaskbarLyricsConfig cfg) { cfg.FloatStyle = LyricsStyleKeys[li]; cfg.Mode = "floating"; });
                return;
            }
            if (pressed.StartsWith("lyalign"))
            {
                int li;
                if (int.TryParse(pressed.Substring(7), out li) && li >= 0 && li < LyricsAlignKeys.Length)
                    ApplyLyricsChange(delegate (TaskbarLyricsConfig cfg) { cfg.Align = LyricsAlignKeys[li]; });
                return;
            }
            if (pressed.StartsWith("lytog"))
            {
                int li;
                if (int.TryParse(pressed.Substring(5), out li) && li >= 0 && li < 4)
                {
                    ApplyLyricsChange(delegate (TaskbarLyricsConfig cfg)
                    {
                        if (li == 0) cfg.ShowAux = !cfg.ShowAux;
                        else if (li == 1) cfg.SimulateChar = !cfg.SimulateChar;
                        else if (li == 2) cfg.ShowCover = !cfg.ShowCover;
                        else cfg.ShowInfo = !cfg.ShowInfo;
                    });
                }
                return;
            }
            if (pressed == "bgup") { PickBackgroundImage(); return; }
            if (pressed == "bgreset") { ResetBackgroundImage(); return; }
            if (pressed == "exportpack") { ExportDriverPack(); return; }
            if (pressed == "importpack") { ImportDriverPack(); return; }
            if (pressed == "drvcheck") { CheckDriverUpdates(); return; }
            if (pressed == "cleandata") { CleanUnusedDataAction(); return; }
            if (pressed == "optimize") { RunOptimizeAction(); return; }
            if (pressed == "cleanrescan") { _lastCleanPollMs = -1; RefreshCleanScanAsync(); return; }
            if (pressed == "folder") { if (OpenDataFolderRequested != null) OpenDataFolderRequested(); return; }
            if (pressed == "exit") { if (ExitRequested != null) ExitRequested(); return; }
            if (pressed == "aboutupdate") { CheckAppUpdates(); return; }
            if (pressed == "aboutfeedback") { _pressedKey = ""; FeedbackDialog.Open(this); return; }
            if (pressed == "aboutsite") { OpenUrl(AppUpdateService.WebsiteUrl); return; }
            if (pressed == "aboutgithub") { OpenUrl(AppUpdateService.GitHubUrl); return; }
            if (pressed == "aboutgitee") { OpenUrl(AppUpdateService.GiteeUrl); return; }
            if (pressed.StartsWith("toggle"))
            {
                int idx;
                if (int.TryParse(pressed.Substring(6), out idx)) ToggleConfig(idx);
                return;
            }
            if (pressed.StartsWith("plgstart"))
            {
                int pi;
                if (int.TryParse(pressed.Substring(8), out pi)) StartPluginAt(pi);
                return;
            }
            if (pressed.StartsWith("plgdel"))
            {
                int pi;
                if (int.TryParse(pressed.Substring(6), out pi)) DeletePluginAt(pi);
                return;
            }
            if (pressed.StartsWith("plginst"))
            {
                int pi;
                if (int.TryParse(pressed.Substring(7), out pi)) InstallPluginAt(pi);
                return;
            }
            if (pressed.StartsWith("theme"))
            {
                int ti;
                if (int.TryParse(pressed.Substring(5), out ti) && ti >= 0 && ti < GlassUi.Themes.Length)
                    SetThemeKey(GlassUi.Themes[ti].Key);
                return;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_thPill.Contains(new PointF(e.X, e.Y)) || _thMinus.Contains(new PointF(e.X, e.Y)) || _thPlus.Contains(new PointF(e.X, e.Y)))
            {
                SetThreshold(_state.Config.Threshold + (e.Delta > 0 ? 1 : -1));
                return;
            }
            if (_maxScroll <= 0f) return;
            _scrollTargetY -= (e.Delta / 120f) * 80f;
            if (_scrollTargetY < 0f) _scrollTargetY = 0f;
            if (_scrollTargetY > _maxScroll) _scrollTargetY = _maxScroll;
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                Close();
            }
        }

        // ───────────────────────── 偏好设置逻辑（原主界面底部面板） ─────────────────────────

        private void SetThreshold(int v)
        {
            if (v < 1) v = 1;
            if (v > 50) v = 50;
            if (v == _state.Config.Threshold) return;
            _state.Config.Threshold = v;
            MarkContentDirty();
            _state.SaveConfig();
            _state.RaiseChanged();
            Invalidate();
        }

        private static int StepMaxCount(int cur, int dir)
        {
            if (cur < 0) cur = 0;
            if (cur > 12) cur = 12;
            if (dir > 0) return cur >= 12 ? 0 : cur + 1;
            return cur <= 1 ? (cur == 0 ? 12 : 0) : cur - 1;
        }

        private void CyclePriorityDevice(int dir)
        {
            List<DeviceState> snap = _state.Snapshot();
            List<string> keys = new List<string>();
            List<string> names = new List<string>();
            keys.Add(""); names.Add("自动（跟随类型与当前播放设备）");
            for (int i = 0; i < snap.Count; i++)
            {
                DeviceState d = snap[i];
                if (d == null || string.IsNullOrEmpty(d.Key)) continue;
                if (keys.Contains(d.Key)) continue;
                keys.Add(d.Key);
                names.Add(string.IsNullOrEmpty(d.Name) ? d.Key : d.Name);
            }
            string cur = _state.Config.PriorityDeviceKey ?? "";
            int idx = keys.IndexOf(cur);
            if (idx < 0) idx = 0;
            idx = (idx + dir + keys.Count) % keys.Count;
            _state.SetPriorityDeviceKey(keys[idx]);
            Invalidate();
        }

        private void SwitchAudioOutput(int idx)
        {
            if (idx < 0 || idx >= _audioEndpoints.Count) return;
            AudioOutputDevice ep = _audioEndpoints[idx];
            string err;
            bool ok = false;
            try { ok = AudioEndpointSession.SetDefaultRenderDevice(ep.Id, out err); }
            catch (Exception ex) { err = ex.Message; ok = false; }
            _audioMsgUntilMs = _sw.Elapsed.TotalMilliseconds + 4000.0;
            if (ok)
            {
                _audioMsg = "已切换默认播放设备：" + ep.Name;
                try { _state.Log("audio output switched: " + ep.Name + " (" + ep.Id + ")"); } catch { }
                _audioSig = ""; // 强制重新枚举默认标记
                RefreshAudioEndpoints(false);
                try { _state.RaiseChanged(); } catch { }
            }
            else
            {
                _audioMsg = "切换失败：" + (string.IsNullOrEmpty(err) ? "Windows 拒绝了本次切换" : err);
                try { _state.Log("audio output switch failed: " + _audioMsg); } catch { }
            }
            Invalidate();
        }

        private void ToggleConfig(int idx)
        {
            AppConfig c = _state.Config;
            if (idx == 0)
            {
                bool target = !c.AutoStart;
                string autoMsg = "";
                StartupManager.ToggleInteractive(target, out autoMsg);
                c.AutoStart = target;
                _state.SaveConfig();
            }
            else if (idx == 1)
            {
                c.HideOnAutoStart = !c.HideOnAutoStart;
                _state.SaveConfig();
            }
            else if (idx == 2)
            {
                c.ShowStrip = !c.ShowStrip;
                _state.SaveConfig();
            }
            else if (idx == 3)
            {
                c.ConnectPopup = !c.ConnectPopup;
                _state.SaveConfig();
            }
            else if (idx == 4)
            {
                TaskbarTransparencyConfig tb = EnsureTaskbarConfig();
                tb.Enabled = !tb.Enabled;
                if (tb.Enabled) TaskbarEngine.PrepareForEnable(tb);
                _state.SaveConfig();
                ApplyTaskbarChange();
                return;
            }
            else if (idx == 5)
            {
                TaskbarTransparencyConfig tb = EnsureTaskbarConfig();
                tb.HideBorder = !tb.HideBorder;
                _state.SaveConfig();
                ApplyTaskbarChange();
                return;
            }
            else if (idx == 6 || idx == 8)
            {
                c.ShowTaskbarMedia = !c.ShowTaskbarMedia;
                _state.SaveConfig();
                _state.RaiseChanged();
                Invalidate();
                return;
            }
            else if (idx == 7)
            {
                c.AutoCleanCache = !c.AutoCleanCache;
                _state.SaveConfig();
                _cleanStatus = c.AutoCleanCache
                    ? "已开启自动清理：启动时与每 6 小时维护日志、过期歌词封面与临时文件"
                    : "已关闭自动清理：仍可在本卡片点击「一键优化」手动清理";
                Invalidate();
                return;
            }
            else if (idx == 9)
            {
                c.AutoUpdate = !c.AutoUpdate;
                _state.SaveConfig();
                if (c.AutoUpdate)
                {
                    PendingUpdate pend = AppUpdater.LoadPending();
                    if (pend != null && AppUpdateService.CompareVersions(pend.Version, AppUpdateService.CurrentVersion) > 0)
                        _aboutStatus = "已开启自动更新：新版本 " + pend.Version + " 已下载，重启或下次启动时自动安装。";
                    else
                        _aboutStatus = "已开启自动更新：后台检查并自动下载，重启或下次启动时自动安装。";
                }
                else
                {
                    PendingUpdate pend0 = AppUpdater.LoadPending();
                    bool hasPending = pend0 != null && AppUpdateService.CompareVersions(pend0.Version, AppUpdateService.CurrentVersion) > 0;
                    _aboutStatus = hasPending
                        ? "已关闭自动更新：新版本 " + pend0.Version + " 已下载但不会自动安装，点击「检查软件更新」可立即重启安装。"
                        : "已关闭自动更新：仍可手动点击「检查软件更新」下载并安装。";
                }
                MarkContentDirty();
                Invalidate();
                return;
            }
            _state.RaiseChanged();
            Invalidate();
        }

        // ───────────────────────── v18.44：任务栏透明度设置 ─────────────────────────

        private TaskbarTransparencyConfig EnsureTaskbarConfig()
        {
            TaskbarTransparencyConfig tb = _state.Config.TaskbarTransparency;
            if (tb == null)
            {
                tb = new TaskbarTransparencyConfig();
                _state.Config.TaskbarTransparency = tb;
            }
            tb.EnsureDefaults();
            return tb;
        }

        private TaskbarStateSetting SelectedTaskbarSetting()
        {
            TaskbarTransparencyConfig tb = EnsureTaskbarConfig();
            int idx = _selectedTbState;
            if (idx < 0) idx = 0;
            if (idx >= TaskbarEngine.States.Length) idx = TaskbarEngine.States.Length - 1;
            return tb.Get(TaskbarEngine.States[idx].Key);
        }

        private void RefreshTaskbarStatusNow()
        {
            try
            {
                TaskbarEngineSnapshot snap = TaskbarEngine.GetSnapshot(_state.Config);
                _tbStatusText = TaskbarEngine.FormatStatusLine(snap, _state.Config);
                _tbActiveStateIndex = TaskbarEngine.StateIndexOf(snap != null ? snap.StateKey : "desktop");
            }
            catch { }
        }

        private void ApplyTaskbarChange()
        {
            _state.SaveConfig();
            TaskbarEngine.ApplyNow(_state.Config);
            RefreshTaskbarStatusNow();
            try { _state.RaiseChanged(); } catch { }
            Invalidate();
        }

        private void SelectTaskbarMode(int modeIndex)
        {
            if (modeIndex < 0 || modeIndex >= TaskbarEngine.ModeKeys.Length) return;
            if (!EnsureTaskbarConfig().Enabled) return;
            string mode = TaskbarEngine.ModeKeys[modeIndex];
            if (mode == "blur" && !TaskbarEngine.BlurSupported) return;
            TaskbarStateSetting s = SelectedTaskbarSetting();
            string newMode = TaskbarEngine.NormalizeMode(mode);
            string oldMode = TaskbarEngine.NormalizeMode(s.Mode);
            bool sameMode = string.Equals(oldMode, newMode, StringComparison.OrdinalIgnoreCase);
            int pct = TaskbarEngine.ColorAlphaPercent(s.Color);
            if (sameMode && !(newMode == "clear" && pct > 0)) return;
            s.Mode = newMode;
            Color rgb = TaskbarEngine.ParseRgbColor(s.Color);
            // v18.68.5：Clear 默认全透明、Opaque 固定不透明、Acrylic 限制到可见毛玻璃的 80%，
            // 避免从 100% 实色切过去时因着色不透明度仍是 100% 而看着“改了没反应”。
            if (newMode == "clear")
            {
                s.Color = TaskbarEngine.FormatRgba(rgb.R, rgb.G, rgb.B, 0);
            }
            else if (newMode == "opaque")
            {
                s.Color = TaskbarEngine.FormatRgba(rgb.R, rgb.G, rgb.B, 100);
            }
            else if (newMode == "acrylic")
            {
                if (pct <= 0 && rgb.R == 0 && rgb.G == 0 && rgb.B == 0) rgb = Color.FromArgb(28, 28, 28);
                if (pct <= 0 || pct > 88) s.Color = TaskbarEngine.FormatRgba(rgb.R, rgb.G, rgb.B, 80);
            }
            ApplyTaskbarChange();
        }

        private void PickStripColor()
        {
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.FullOpen = true;
                dlg.AnyColor = true;
                dlg.Color = TaskbarEngine.ParseRgbColor(_state.Config.StripColorHex);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _state.SetStripColor("custom", TaskbarEngine.FormatRgba(dlg.Color.R, dlg.Color.G, dlg.Color.B, 100));
                Invalidate();
            }
        }

        private void PickTaskbarColor()
        {
            if (!EnsureTaskbarConfig().Enabled) return;
            TaskbarStateSetting s = SelectedTaskbarSetting();
            string curMode = TaskbarEngine.NormalizeMode(s.Mode);
            if (curMode == "normal") return;
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.FullOpen = true;
                dlg.AnyColor = true;
                dlg.Color = TaskbarEngine.ParseRgbColor(s.Color);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                int pct = TaskbarEngine.ColorAlphaPercent(s.Color);
                if (curMode == "opaque") pct = 100;
                else if (curMode == "clear") pct = 0;
                else if (pct <= 0) pct = 80;
                s.Color = TaskbarEngine.FormatRgba(dlg.Color.R, dlg.Color.G, dlg.Color.B, pct);
                ApplyTaskbarChange();
            }
        }

        private void SetTrayColorMode(string mode)
        {
            TaskbarTransparencyConfig tb = EnsureTaskbarConfig();
            if (!tb.Enabled) return;
            tb.TrayColorMode = TaskbarEngine.NormalizeTrayColorMode(mode);
            ApplyTaskbarChange();
        }

        private void PickTrayColor()
        {
            TaskbarTransparencyConfig tb = EnsureTaskbarConfig();
            if (!tb.Enabled) return;
            string curRgb = TaskbarEngine.ResolveTrayRgbHex(tb);
            if (curRgb.Length != 7) curRgb = "#FFFFFF";
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.FullOpen = true;
                dlg.AnyColor = true;
                dlg.Color = TaskbarEngine.ParseRgbColor(curRgb + "FF");
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                tb.TrayColorHex = string.Format("#{0:X2}{1:X2}{2:X2}", dlg.Color.R, dlg.Color.G, dlg.Color.B);
                tb.TrayColorMode = "custom";
                ApplyTaskbarChange();
            }
        }

        private void PickLyricsColor()
        {
            TaskbarLyricsConfig cfg = _state.Config.TaskbarLyrics ?? new TaskbarLyricsConfig();
            cfg.EnsureDefaults();
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.FullOpen = true;
                dlg.AnyColor = true;
                dlg.Color = TaskbarLyricsForm.ResolveLyricAccent(cfg);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                ApplyLyricsChange(delegate (TaskbarLyricsConfig c)
                {
                    c.ColorMode = "custom";
                    c.ColorHex = string.Format("#{0:X2}{1:X2}{2:X2}", dlg.Color.R, dlg.Color.G, dlg.Color.B);
                });
            }
        }

        private void PickLyricsBgColor()
        {
            TaskbarLyricsConfig cfg = _state.Config.TaskbarLyrics ?? new TaskbarLyricsConfig();
            cfg.EnsureDefaults();
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.FullOpen = true;
                dlg.AnyColor = true;
                dlg.Color = TaskbarLyricsForm.ResolveCardBgColor(cfg);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                ApplyLyricsChange(delegate (TaskbarLyricsConfig c)
                {
                    c.BgMode = "custom";
                    c.BgHex = string.Format("#{0:X2}{1:X2}{2:X2}", dlg.Color.R, dlg.Color.G, dlg.Color.B);
                });
            }
        }

        private void StepLyricsBgOpacity(int delta)
        {
            TaskbarLyricsConfig cfg = _state.Config.TaskbarLyrics ?? new TaskbarLyricsConfig();
            cfg.EnsureDefaults();
            // v18.68.6：液态玻璃与自定义背景都支持调节透明度；全透明模式保持 0%
            if (TaskbarLyricsConfig.NormalizeBgMode(cfg.BgMode) == "transparent") return;
            if (delta == 0) return;
            int target = cfg.BgOpacity + delta;
            if (target < 0) target = 0;
            if (target > 100) target = 100;
            if (target == cfg.BgOpacity) return;
            ApplyLyricsChange(delegate (TaskbarLyricsConfig c) { c.BgOpacity = target; });
        }

        private void StepLyricsPopupOpacity(int delta)
        {
            TaskbarLyricsConfig cfg = _state.Config.TaskbarLyrics ?? new TaskbarLyricsConfig();
            cfg.EnsureDefaults();
            if (delta == 0) return;
            int target = cfg.PopupOpacity + delta;
            if (target < 0) target = 0;
            if (target > 100) target = 100;
            if (target == cfg.PopupOpacity) return;
            ApplyLyricsChange(delegate (TaskbarLyricsConfig c) { c.PopupOpacity = target; });
        }

        private void StepTaskbarOpacity(int delta)
        {
            if (!EnsureTaskbarConfig().Enabled) return;
            if (delta == 0) return;
            TaskbarStateSetting s = SelectedTaskbarSetting();
            string mode = TaskbarEngine.NormalizeMode(s.Mode);
            if (mode == "normal" || mode == "opaque") return; // Normal 无颜色，Opaque 恒为 100% 实色
            int pct = TaskbarEngine.ColorAlphaPercent(s.Color);
            int target = pct + delta;
            if (target < 0) target = 0;
            if (target > 100) target = 100;
            if (target == pct) return;
            Color rgb = TaskbarEngine.ParseRgbColor(s.Color);
            s.Color = TaskbarEngine.FormatRgba(rgb.R, rgb.G, rgb.B, target);
            ApplyTaskbarChange();
        }

        private void SetThemeKey(string key)
        {
            GlassTheme th = GlassUi.FindTheme(key);
            if (th == null) return;
            if (string.Equals(_state.Config.Theme, th.Key, StringComparison.OrdinalIgnoreCase)) return;
            _state.Config.Theme = th.Key;
            _state.SaveConfig();
            GlassUi.ApplyAppearance(_state.Config.Theme, _state.Config.BackgroundFile);
            _state.RaiseChanged();
        }

        private void PickBackgroundImage()
        {
            try
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Title = "选择背景图（全局生效）";
                    dlg.Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|所有文件 (*.*)|*.*";
                    dlg.CheckFileExists = true;
                    dlg.Multiselect = false;
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    string src = dlg.FileName;
                    using (FileStream fs = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (Image img = Image.FromStream(fs))
                    {
                        if (img.Width < 16 || img.Height < 16) throw new InvalidOperationException("图片尺寸太小，无法作为背景。");
                    }
                    string ext = Path.GetExtension(src);
                    if (string.IsNullOrEmpty(ext)) ext = ".png";
                    ext = ext.ToLowerInvariant();
                    Directory.CreateDirectory(AppPaths.DataDir);
                    string destName = "background" + ext;
                    string destPath = Path.Combine(AppPaths.DataDir, destName);
                    File.Copy(src, destPath, true);
                    _state.Config.BackgroundFile = destName;
                    _state.SaveConfig();
                    GlassUi.ApplyAppearance(_state.Config.Theme, _state.Config.BackgroundFile);
                    _state.RaiseChanged();
                }
            }
            catch (Exception ex)
            {
                try { _state.Log("set background failed: " + ex.Message); } catch { }
                MessageBox.Show(this, "无法读取这张图片作为背景：\n" + ex.Message + "\n\n请选择 PNG / JPG / BMP / GIF 格式的图片。", "掌外 ZhangwaiHub", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ResetBackgroundImage()
        {
            if (string.IsNullOrEmpty(_state.Config.BackgroundFile)) return;
            _state.Config.BackgroundFile = "";
            _state.SaveConfig();
            GlassUi.ApplyAppearance(_state.Config.Theme, _state.Config.BackgroundFile);
            _state.RaiseChanged();
        }

        private void UpdateOnlineModelIndex()
        {
            if (_updatingIndex) return;
            _updatingIndex = true;
            Invalidate();
            OnlineDriverIndex.Shared.RefreshAsync(delegate(bool ok, string msg)
            {
                try
                {
                    if (!IsHandleCreated || IsDisposed) return;
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        _updatingIndex = false;
                        Invalidate();
                        _state.RaiseChanged();
                        string compatExtra = "\n\n兼容目录：BatteryHub / HeadsetControl 共 " + CompatSupportCatalog.Shared.Count
                            + " 条 · 品牌官方入口 " + BrandAccessCatalog.Count + " 个（随包内置，不自动安装第三方程序）。";
                        if (ok)
                            MessageBox.Show(this, msg + compatExtra + "\n\n缓存位置：" + AppPaths.ModelIndexCachePath, "在线型号库与兼容目录", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        else
                            MessageBox.Show(this, msg + compatExtra + "\n\n当前继续使用本地缓存的型号库。", "在线型号库与兼容目录", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }));
                }
                catch { }
            }, delegate(string line) { try { _state.Log(line); } catch { } });
        }

        private void ExportDriverPack()
        {
            try
            {
                using (SaveFileDialog dlg = new SaveFileDialog())
                {
                    dlg.Title = "导出外设驱动信息包";
                    dlg.Filter = "外设驱动信息包 (*.ewdriver.json)|*.ewdriver.json|JSON 文件 (*.json)|*.json";
                    dlg.FileName = "外设驱动信息包_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".ewdriver.json";
                    dlg.OverwritePrompt = true;
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    string msg;
                    int count;
                    bool ok = DriverPackService.Export(dlg.FileName, out msg, out count);
                    _driverStatus = ok ? ("已导出 " + count + " 条驱动/设备资料：" + Path.GetFileName(dlg.FileName)) : msg;
                    _state.Log("driver pack export: " + msg + " -> " + dlg.FileName);
                    Invalidate();
                    MessageBox.Show(this, msg, ok ? "导出驱动信息" : "导出失败", MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "导出失败：\n" + ex.Message, "导出驱动信息", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ImportDriverPack()
        {
            try
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Title = "导入外设驱动信息包";
                    dlg.Filter = "外设驱动信息包 (*.ewdriver.json;*.json)|*.ewdriver.json;*.json|所有文件 (*.*)|*.*";
                    dlg.CheckFileExists = true;
                    dlg.Multiselect = false;
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    string msg;
                    int count;
                    bool ok = DriverPackService.Import(dlg.FileName, out msg, out count);
                    _driverStatus = ok ? ("已导入 " + count + " 条驱动/设备资料：" + Path.GetFileName(dlg.FileName)) : msg;
                    _state.Log("driver pack import: " + msg + " <- " + dlg.FileName);
                    if (ok) _state.RefreshDeviceProfiles();
                    _state.RaiseChanged();
                    Invalidate();
                    MessageBox.Show(this, msg, ok ? "导入驱动信息" : "导入失败", MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "导入失败：\n" + ex.Message, "导入驱动信息", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void CheckDriverUpdates()
        {
            if (_driverChecking) return;
            _driverChecking = true;
            _driverStatus = "正在联网检查驱动文件版本…";
            Invalidate();
            DriverPackService.CheckUpdatesAsync(delegate(DriverUpdateResult res)
            {
                try
                {
                    if (!IsHandleCreated || IsDisposed) return;
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        _driverChecking = false;
                        string stamp = DateTime.Now.ToString("HH:mm:ss");
                        if (res != null && res.Ok)
                        {
                            _state.Config.LastDriverCheckUtc = res.CheckedUtc ?? DateTime.UtcNow.ToString("o");
                            _state.Config.LastDriverCheckStatus = res.Message ?? "";
                            _state.Config.DriverLatestVersion = res.LatestVersion ?? "";
                            _state.Config.DriverReleaseUrl = res.ReleaseUrl ?? "";
                            _state.SaveConfig();
                            _state.Log("driver update check: " + res.Message);
                            _driverStatus = (res.UpToDate ? "驱动文件已是最新（" + stamp + " 检查）：" : "发现驱动文件更新（" + stamp + " 检查）：") + (res.LatestVersion ?? "");
                            _state.RaiseChanged();
                            Invalidate();
                            bool hasNew = !res.UpToDate;
                            string body = res.Message + "\n\n检查时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                            if (hasNew)
                            {
                                body += "\n\n是否打开最新版本发布页？\n（程序不会自动下载或替换正在运行的驱动文件，由你在浏览器确认后手动更新。）";
                                if (MessageBox.Show(this, body, "发现驱动更新", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                                {
                                    if (!string.IsNullOrEmpty(res.ReleaseUrl)) OpenUrl(res.ReleaseUrl);
                                }
                            }
                            else MessageBox.Show(this, body, "检查驱动更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        else
                        {
                            _driverStatus = "联网检查驱动更新失败（" + stamp + "），请稍后重试";
                            Invalidate();
                            MessageBox.Show(this, (res != null ? res.Message : "联网检查失败") + "\n\n检查时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), "检查驱动更新", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    }));
                }
                catch { }
            });
        }

        private void OnUpdaterStatusChanged(string status)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated || string.IsNullOrEmpty(status)) return;
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || _aboutChecking) return;
                    _aboutStatus = status;
                    MarkContentDirty();
                    Invalidate();
                }));
            }
            catch { }
        }

        private void CheckAppUpdates()
        {
            if (_aboutChecking || _aboutDownloading) return;
            _aboutChecking = true;
            _aboutStatus = "正在联网检查掌外最新版本…";
            MarkContentDirty();
            Invalidate();
            AppUpdateService.CheckAsync(delegate(AppUpdateResult res)
            {
                try
                {
                    if (!IsHandleCreated || IsDisposed) return;
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        _aboutChecking = false;
                        string stamp = DateTime.Now.ToString("HH:mm:ss");
                        if (res != null && res.Ok)
                        {
                            _aboutUpdateUrl = res.DownloadUrl ?? "";
                            AppConfig cfg = _state.Config;
                            cfg.LastAppUpdateCheckUtc = DateTime.UtcNow.ToString("o");
                            if (res.HasDownloadStats)
                            {
                                cfg.AppUpdateTotalDownloads = res.TotalDownloads;
                                cfg.AppUpdateLatestDownloads = res.LatestDownloads;
                                cfg.AppUpdateStatsVersion = res.LatestVersion ?? "";
                            }
                            _state.SaveConfig();
                            string statsText = res.HasDownloadStats
                                ? AppUpdateService.FormatDownloadStats(res.TotalDownloads, res.LatestDownloads, res.LatestVersion, true)
                                : AppUpdateService.FormatDownloadStats(cfg.AppUpdateTotalDownloads, cfg.AppUpdateLatestDownloads, cfg.AppUpdateStatsVersion,
                                    cfg.AppUpdateStatsVersion.Length > 0 || cfg.AppUpdateTotalDownloads > 0 || cfg.AppUpdateLatestDownloads > 0);
                            if (res.HasUpdate)
                            {
                                _aboutStatus = "发现新版本 " + res.LatestVersion + "（当前 " + res.LocalVersion + "，" + stamp + " 检查）" + (res.HasDownloadStats ? " · GitHub 累计下载 " + res.TotalDownloads + " 次" : "");
                                _state.Log("app update check: " + res.Message);
                                MarkContentDirty();
                                Invalidate();
                                string body = "发现掌外新版本：" + res.LatestVersion + "\n当前版本：" + res.LocalVersion
                                    + (res.Notes.Length > 0 ? "\n\n更新说明：\n" + res.Notes : "")
                                    + "\n\n" + statsText
                                    + "\n\n选择「是」：立即下载并自动更新（更新完成后自动删除旧的更新安装包；配置、设备资料与任务栏设置保持不变）。"
                                    + "\n选择「否」：打开发布页手动下载。";
                                if (MessageBox.Show(this, body, "发现软件更新", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                                    StartAppUpdateDownload(res);
                                else
                                    OpenUrl(string.IsNullOrEmpty(_aboutUpdateUrl) ? res.ReleaseUrl : _aboutUpdateUrl);
                            }
                            else
                            {
                                _aboutStatus = "已是最新版本 " + res.LocalVersion + "（" + stamp + " 检查）" + (res.HasDownloadStats ? " · GitHub 累计下载 " + res.TotalDownloads + " 次" : "");
                                MarkContentDirty();
                                Invalidate();
                                MessageBox.Show(this, "当前已是最新版本：" + res.LocalVersion + "\n" + statsText
                                    + "\n检查时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                                    "检查更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            }
                        }
                        else
                        {
                            _aboutStatus = "检查更新失败（" + stamp + "），请检查网络后重试";
                            MarkContentDirty();
                            Invalidate();
                            MessageBox.Show(this, (res != null && !string.IsNullOrEmpty(res.Message) ? res.Message : "联网检查失败") + "\n\n检查时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                                "检查更新", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    }));
                }
                catch { }
            });
        }

        private void StartAppUpdateDownload(AppUpdateResult res)
        {
            if (res == null || _aboutDownloading) return;
            if (AppUpdater.IsBusy)
            {
                MessageBox.Show(this, "已有更新任务正在进行，请稍候。", "掌外更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _aboutDownloading = true;
            _aboutStatus = "正在准备下载 " + res.LatestVersion + " 更新包…";
            MarkContentDirty();
            Invalidate();
            AppUpdater.DownloadAndStageAsync(res, delegate(string line) { try { _state.Log("app update: " + line); } catch { } }, delegate(bool ok, string msg)
            {
                try
                {
                    if (!IsHandleCreated || IsDisposed) return;
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        _aboutDownloading = false;
                        if (ok)
                        {
                            _aboutStatus = msg + "；旧更新安装包已清理。";
                            MarkContentDirty();
                            Invalidate();
                            _state.Log("app update ready: " + msg);
                            bool autoOn = _state.Config.AutoUpdate;
                            string body = "新版本 " + res.LatestVersion + " 已下载并校验完成，旧的更新安装包已自动清理。\n\n是否立即重启并应用更新？\n选择「是」：立即关闭掌外并自动完成更新后重新打开。\n选择「否」："
                                + (autoOn ? "稍后更新（下次启动掌外时会自动安装新版本）。" : "稍后更新（开启自动更新或重新点击「检查软件更新」后再安装）。")
                                + "\n\n配置、设备资料、插件与任务栏设置都会保留，更新完成后会清理本次安装包与暂存文件。";
                            if (MessageBox.Show(this, body, "更新已准备就绪", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                            {
                                if (ApplyUpdateRequested != null) ApplyUpdateRequested();
                                else
                                {
                                    string err;
                                    if (!AppUpdater.TryLaunchApply(System.Diagnostics.Process.GetCurrentProcess().Id, out err))
                                        MessageBox.Show(this, "无法启动更新程序：" + err, "掌外更新", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                }
                            }
                            else
                            {
                                _aboutStatus = autoOn
                                    ? "新版本 " + res.LatestVersion + " 已下载完成，下次启动掌外时自动更新。"
                                    : "新版本 " + res.LatestVersion + " 已下载完成，重新点击「检查软件更新」可立即重启安装。";
                                MarkContentDirty();
                                Invalidate();
                            }
                        }
                        else
                        {
                            _aboutStatus = "自动更新失败：" + msg;
                            MarkContentDirty();
                            Invalidate();
                            MessageBox.Show(this, "自动更新失败：" + msg + "\n\n可打开发布页手动下载，或稍后重试。", "更新失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    }));
                }
                catch { }
            });
        }

        private void CleanUnusedDataAction()
        {
            string msg = "将清理没有任何当前设备使用的资料缓存与无效设备数据文件（保留内置资料和当前列表里的设备）。\n\n"
                + "被清理的设备如果以后重新连接，会按照软件流程重新获取该设备的资料与配置。\n\n是否继续？";
            if (!GlassConfirmDialog.Show(this, "清理无用数据", msg, "确认清理", "取消", true)) return;
            int removed = 0;
            string result = DriverPackService.CleanUnusedData(_state, out removed);
            _driverStatus = result;
            _state.Log("clean unused data: " + result);
            _state.RefreshDeviceProfiles();
            _state.RaiseChanged();
            Invalidate();
            MessageBox.Show(this, result, "清理无用数据", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void OpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try { Process.Start(url); }
            catch (Exception ex)
            {
                try { _state.Log("open driver url failed: " + ex.Message + " url=" + url); } catch { }
                MessageBox.Show(this, "无法打开浏览器：\n" + url + "\n\n" + ex.Message, "掌外 ZhangwaiHub", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ───────────────────────── v18.62：优化与清理 ─────────────────────────

        private void RefreshCleanScanAsync()
        {
            if (_cleanScanBusy || _cleanBusy) return;
            _cleanScanBusy = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                CleanupScanResult r = null;
                try { r = CleanupService.Scan(); } catch { }
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _cleanScanBusy = false;
                            if (r != null)
                            {
                                _cleanScan = r;
                                MarkContentDirty();
                                if (!string.Equals(r.Signature, _cleanSig, StringComparison.Ordinal))
                                {
                                    _cleanSig = r.Signature;
                                    Invalidate();
                                }
                            }
                        }));
                    }
                    else _cleanScanBusy = false;
                }
                catch { _cleanScanBusy = false; }
            });
        }

        private void RunOptimizeAction()
        {
            if (_cleanBusy) return;
            _cleanBusy = true;
            _cleanStatus = "正在清理缓存与垃圾文件，并整理内存…";
            Invalidate();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                CleanupResult res = null;
                CleanupScanResult scan = null;
                try { res = CleanupService.Optimize(true); } catch { }
                try { scan = CleanupService.Scan(); } catch { }
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _cleanBusy = false;
                            if (scan != null) { _cleanScan = scan; _cleanSig = scan.Signature; }
                            MarkContentDirty();
                            string msg = res != null ? res.Message : "清理失败";
                            _cleanStatus = msg;
                            try
                            {
                                _state.Config.LastCleanUtc = DateTime.UtcNow.ToString("o");
                                _state.Config.LastCleanFreedBytes = res != null ? res.FreedBytes : 0;
                                _state.SaveConfig();
                                _state.Log("cleanup optimize: " + msg);
                                _state.RaiseChanged();
                            }
                            catch { }
                            _lastCleanPollMs = _sw.Elapsed.TotalMilliseconds;
                            Invalidate();
                        }));
                    }
                }
                catch { }
            });
        }

        private void DrawCleanCard(Graphics g)
        {
            RectangleF card = _cardClean;
            GlassUi.DrawGlassPanel(g, card, 20f, 190, 146, Color.White, true, 58, 7f);
            DrawCardHeader(g, card, "优化与清理", "清理软件缓存与垃圾文件，保持轻快", false);

            CleanupScanResult scan = _cleanScan;
            string headline;
            if (_cleanBusy) headline = "正在清理缓存与垃圾文件…";
            else if (scan != null) headline = "可清理 " + CleanupService.FormatBytes(scan.TotalBytes) + " · " + scan.TotalFiles + " 个文件";
            else headline = "正在统计缓存与垃圾文件…";
            using (SolidBrush hb = new SolidBrush(AccentDeep))
                g.DrawString(headline, _fH2, hb, new PointF(card.X + 22f, card.Y + 34f));

            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.LineAlignment = StringAlignment.Center;
                if (scan != null)
                {
                    using (SolidBrush db = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
                        g.DrawString(scan.DetailLine, _fHint, db, new RectangleF(card.X + 22f, card.Y + 59f, card.Width - 44f, 17f), sf);
                }
                using (SolidBrush sb = new SolidBrush(Muted))
                    g.DrawString(_cleanStatus, _fHint, sb, new RectangleF(card.X + 22f, card.Y + 78f, card.Width - 44f, 18f), sf);
            }

            GlassUi.DrawGlassButton(g, _btnRescan, "重新扫描", _fButton, _hoverKey == "cleanrescan", _pressedKey == "cleanrescan", false, false, !_cleanBusy, _cleanBusy ? 0f : HoverT("cleanrescan"));
            GlassUi.DrawGlassButton(g, _btnOptimize, _cleanBusy ? "清理中…" : "一键优化", _fButton, _hoverKey == "optimize", _pressedKey == "optimize", true, false, !_cleanBusy, _cleanBusy ? 0f : HoverT("optimize"));

            using (Pen p = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                g.DrawLine(p, card.X + 22f, card.Y + 102f, card.Right - 22f, card.Y + 102f);
            DrawToggleRow(g, _toggleRow7, _switch7, 7, "自动清理缓存与垃圾文件");
            using (SolidBrush hb = new SolidBrush(Muted))
                g.DrawString("启动时与每 6 小时：清理旧歌词封面 / 截断大日志 / 清理过期临时文件", _fHint, hb, new PointF(card.X + 246f, card.Y + 115f));
        }

        // ───────────────────────── v18.63：插件市场 ─────────────────────────

        private void RefreshPlugins(bool invalidate)
        {
            List<ZwPluginEntry> entries = new List<ZwPluginEntry>();
            try { entries = PluginManager.Shared.ListMarketEntries(); }
            catch { }
            List<PluginRowView> rows = new List<PluginRowView>();
            string sig = "";
            HashSet<string> aliveIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < entries.Count; i++)
            {
                ZwPluginEntry e = entries[i];
                if (e == null) continue;
                string id = (e.id ?? "").Trim();
                if (id.Length == 0) continue;
                PluginRowView r = new PluginRowView();
                r.Id = id;
                r.Name = string.IsNullOrEmpty((e.name ?? "").Trim()) ? id : e.name.Trim();
                r.Version = (e.version ?? "").Trim();
                r.Desc = (e.description ?? "").Trim();
                r.Installed = PluginManager.Shared.IsInstalled(id);
                r.Running = PluginManager.Shared.IsPluginRunning(id);
                if (r.Installed)
                {
                    long used = PluginDirectoryBytes(PluginManager.GetPluginDir(id));
                    if (used > 0)
                    {
                        r.SizeBytes = used;
                        r.SizeIsInstalled = true;
                    }
                }
                if (r.SizeBytes <= 0 && e.size > 0)
                {
                    r.SizeBytes = e.size;
                    r.SizeIsInstalled = false;
                }
                if (r.SizeBytes <= 0 && !string.IsNullOrEmpty((e.package ?? "").Trim()))
                {
                    try
                    {
                        string pkgPath = Path.Combine(PluginManager.RepoDir, e.package.Trim());
                        if (File.Exists(pkgPath)) r.SizeBytes = new FileInfo(pkgPath).Length;
                    }
                    catch { }
                }
                // v18.66：插件按需运行期依赖（如 Apple 插件的 usbip-win2）单独列出大小与安装状态，不混入插件本体占用
                if (e.dependencies != null && e.dependencies.Length > 0)
                {
                    ZwPluginDependency dep = e.dependencies[0];
                    if (dep != null && !string.IsNullOrEmpty((dep.id ?? "").Trim()))
                    {
                        string depName = string.IsNullOrEmpty((dep.name ?? "").Trim()) ? dep.id.Trim() : dep.name.Trim();
                        bool depInstalled = string.Equals((dep.probe ?? "").Trim(), "usbip", StringComparison.OrdinalIgnoreCase)
                            && !string.IsNullOrEmpty(AirPodsEngineManager.GetUsbipExePath());
                        string depSize = dep.downloadBytes > 0 ? " 约 " + CleanupService.FormatBytes(dep.downloadBytes) : "";
                        r.DepInstalled = depInstalled;
                        r.DepText = "另需 " + depName + depSize + " · " + (depInstalled ? "已安装，不再下载" : "未安装，首次启用时下载");
                    }
                }
                // v18.68.2：未安装插件补一行安装提示；小度音箱只连局域网时主程序不会主动扫描，必须引导手动安装
                if (!r.Installed && string.IsNullOrEmpty(r.DepText))
                    r.HintText = PluginManager.InstallHintForPlugin(id);
                rows.Add(r);
                aliveIds.Add(id);

                // v18.64：为每个插件维护连续视觉状态；首次出现直接到位，之后状态变化才播放过渡
                int stateKey = !r.Installed ? 0 : (r.Running ? 2 : 1);
                PluginVisualState vs;
                if (!_pluginVisuals.TryGetValue(id, out vs))
                {
                    vs = new PluginVisualState();
                    vs.StateKey = stateKey;
                    vs.State = stateKey;
                    vs.StateVel = 0f;
                    vs.Installed = r.Installed ? 1f : 0f;
                    vs.InstalledVel = 0f;
                    vs.Confirm = 0f;
                    vs.ConfirmVel = 0f;
                    vs.Pulse = 0f;
                    _pluginVisuals[id] = vs;
                }
                else if (vs.StateKey != stateKey)
                {
                    vs.StateKey = stateKey;
                    vs.Pulse = 1f;
                }
                sig += id + "|" + r.Name + "|" + r.Version + "|" + r.Installed.ToString() + (r.Running ? "1" : "0") + "|" + r.SizeBytes + "|" + r.DepText + "|" + r.HintText + ";";
            }
            _pluginRows = rows;
            // 清理已不在市场中的插件视觉状态
            List<string> staleIds = null;
            foreach (string key in _pluginVisuals.Keys)
            {
                if (aliveIds.Contains(key)) continue;
                if (staleIds == null) staleIds = new List<string>();
                staleIds.Add(key);
            }
            if (staleIds != null) for (int i = 0; i < staleIds.Count; i++) _pluginVisuals.Remove(staleIds[i]);
            _pluginSig = sig + "|" + PluginManager.Shared.MarketSourceLabel;
            LayoutControls();
            if (invalidate) Invalidate();
        }

        private void StartPluginAt(int index)
        {
            if (index < 0 || index >= _pluginRows.Count) return;
            PluginRowView r = _pluginRows[index];
            string msg = "";
            bool ok = false;
            try { ok = PluginManager.Shared.Activate(r.Id, out msg); }
            catch (Exception ex) { msg = ex.Message; }
            SetPluginStatus((ok ? "已启动 " : "启动失败 ") + r.Name + "：" + msg);
            _pluginConfirmId = "";
            _pluginConfirmUntilMs = -1;
            try { _state.Log("plugin market: " + _pluginStatus); } catch { }
            try { _state.RaiseChanged(); } catch { }
            RefreshPlugins(true);
        }

        private void DeletePluginAt(int index)
        {
            if (index < 0 || index >= _pluginRows.Count) return;
            PluginRowView r = _pluginRows[index];
            double nowMs = _sw.Elapsed.TotalMilliseconds;
            if (!string.Equals(_pluginConfirmId, r.Id, StringComparison.OrdinalIgnoreCase) || nowMs > _pluginConfirmUntilMs)
            {
                _pluginConfirmId = r.Id;
                _pluginConfirmUntilMs = nowMs + 4500.0;
                SetPluginStatus("再次点击「确认删除」将删除 " + r.Name + " 及其本地插件文件");
                Invalidate();
                return;
            }
            _pluginConfirmId = "";
            _pluginConfirmUntilMs = -1;
            string msg = "";
            bool ok = false;
            try { ok = PluginManager.Shared.Uninstall(r.Id, out msg); }
            catch (Exception ex) { msg = ex.Message; }
            SetPluginStatus((ok ? "已删除 " : "删除失败 ") + r.Name + "：" + msg);
            try { _state.Log("plugin market: " + _pluginStatus); } catch { }
            try { _state.RaiseChanged(); } catch { }
            RefreshPlugins(true);
        }

        private void InstallPluginAt(int index)
        {
            if (index < 0 || index >= _pluginRows.Count || _pluginBusy) return;
            PluginRowView r = _pluginRows[index];
            if (r.Installed) return;
            _pluginBusy = true;
            SetPluginStatus("正在安装 " + r.Name + "…");
            string id = r.Id, name = r.Name;
            Invalidate();
            try
            {
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    string msg = "";
                    bool ok = false;
                    try
                    {
                        ZwPluginInstallResult res = PluginManager.Shared.EnsurePlugin(id, true);
                        ok = res != null && res.Ok;
                        msg = res == null ? "" : (res.Message ?? "");
                    }
                    catch (Exception ex) { msg = ex.Message; }
                    try
                    {
                        if (IsHandleCreated && !IsDisposed)
                        {
                            BeginInvoke(new Action(delegate
                            {
                                _pluginBusy = false;
                                SetPluginStatus((ok ? "已安装 " : "安装失败 ") + name + "：" + msg);
                                try { _state.Log("plugin market: " + _pluginStatus); } catch { }
                                try { _state.RaiseChanged(); } catch { }
                                RefreshPlugins(true);
                            }));
                        }
                    }
                    catch { }
                });
            }
            catch (Exception ex)
            {
                _pluginBusy = false;
                SetPluginStatus("安装失败 " + name + "：" + ex.Message);
                Invalidate();
            }
        }

        private static float Clamp01(float v)
        {
            return v < 0f ? 0f : (v > 1f ? 1f : v);
        }

        /// <summary>v18.64：把局部绘制（按钮、文字）放进带透明度的图层做淡入淡出；alpha 为 1 时直接绘制保持清晰。</summary>
        private void DrawAlphaLayer(Graphics g, RectangleF target, float alpha, Action<Graphics, RectangleF> drawCore)
        {
            alpha = Clamp01(alpha);
            if (alpha <= 0.004f) return;
            if (alpha >= 0.996f)
            {
                GraphicsState gs = g.Save();
                try { drawCore(g, target); }
                finally { g.Restore(gs); }
                return;
            }
            const int pad = 1;
            int w = Math.Max(2, (int)Math.Ceiling(target.Width) + pad * 2);
            int h = Math.Max(2, (int)Math.Ceiling(target.Height) + pad * 2);
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics bg = Graphics.FromImage(bmp))
                {
                    bg.Clear(Color.Transparent);
                    bg.SmoothingMode = SmoothingMode.AntiAlias;
                    bg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    bg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    drawCore(bg, new RectangleF(pad, pad, target.Width, target.Height));
                }
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ColorMatrix cm = new ColorMatrix();
                    cm.Matrix33 = alpha;
                    ia.SetColorMatrix(cm);
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    Rectangle dst = Rectangle.Round(new RectangleF(target.X - pad, target.Y - pad, w, h));
                    g.DrawImage(bmp, dst, 0, 0, w, h, GraphicsUnit.Pixel, ia);
                }
            }
        }

        private void DrawPluginGlassButton(Graphics g, RectangleF rect, string text, float hoverT, bool pressed, bool primary, bool enabled, float alpha)
        {
            DrawAlphaLayer(g, rect, alpha, delegate(Graphics bg, RectangleF r)
            {
                GlassUi.DrawGlassButton(bg, r, text, _fButton, false, pressed, primary, false, enabled, hoverT);
            });
        }

        private void DrawPluginDeleteButton(Graphics g, RectangleF rect, float confirmT, float hoverT, bool pressed, float pulse, float alpha)
        {
            DrawAlphaLayer(g, rect, alpha, delegate(Graphics bg, RectangleF r)
            {
                DrawPluginDeleteButtonCore(bg, r, confirmT, hoverT, pressed, pulse);
            });
        }

        /// <summary>删除按钮：正常态为玻璃按钮，确认态柔和过渡到红色警示玻璃并带轻微呼吸光边。</summary>
        private void DrawPluginDeleteButtonCore(Graphics g, RectangleF rect, float confirmT, float hoverT, bool pressed, float pulse)
        {
            float c = Clamp01(confirmT);
            float h = Clamp01(hoverT);
            bool pressedNow = pressed;
            RectangleF body = pressedNow
                ? new RectangleF(rect.X + 0.7f, rect.Y + 0.7f, Math.Max(2f, rect.Width - 1.4f), Math.Max(2f, rect.Height - 1.4f))
                : rect;
            float radius = Math.Min(body.Height / 2f, 18f);

            int nTop = (int)Math.Round(105 + 45 * h);
            int nBot = (int)Math.Round(70 + 45 * h);
            if (pressedNow) { nTop += 20; nBot += 20; }
            Color nTint = GlassUi.MixColor(Color.White, Color.FromArgb(255, 241, 242), h);
            Color nText = GlassUi.MixColor(Color.FromArgb(255, 71, 85, 105), Color.FromArgb(255, 185, 28, 28), h);

            float breath = 0.5f + 0.5f * (float)Math.Sin(_animClock * 5.2);
            int cTop = 214 + (int)Math.Round(16 * h + 8 * breath * c);
            int cBot = 168 + (int)Math.Round(12 * h + 5 * breath * c);
            Color cTint = Color.FromArgb(255, 246, 228, 228);
            Color cText = GlassUi.MixColor(Color.FromArgb(255, 185, 28, 28), Color.FromArgb(255, 153, 27, 27), h);

            int topA = (int)Math.Round(nTop + (cTop - nTop) * c);
            int botA = (int)Math.Round(nBot + (cBot - nBot) * c);
            Color tint = GlassUi.MixColor(nTint, cTint, c);
            GlassUi.DrawGlassPanel(g, body, radius, topA, botA, tint, false, 0, 0f);
            if (c > 0.02f)
            {
                using (GraphicsPath rp = GlassUi.Round(new RectangleF(body.X + 0.8f, body.Y + 0.8f, body.Width - 1.6f, body.Height - 1.6f), Math.Max(1f, radius - 0.8f)))
                using (Pen pen = new Pen(Color.FromArgb((int)(118 * c), 220, 38, 38), 1.1f + 0.22f * c))
                    g.DrawPath(pen, rp);
            }
            using (StringFormat sf = CenterFormat(true))
            {
                if (c <= 0.005f)
                {
                    using (SolidBrush b = new SolidBrush(nText))
                        g.DrawString("删除", _fButton, b, body, sf);
                }
                else if (c >= 0.995f)
                {
                    using (SolidBrush b = new SolidBrush(cText))
                        g.DrawString("确认删除", _fButton, b, body, sf);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb((int)Math.Round(255 * (1f - c)), nText)))
                        g.DrawString("删除", _fButton, b, body, sf);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb((int)Math.Round(255 * c), cText)))
                        g.DrawString("确认删除", _fButton, b, body, sf);
                }
            }
        }

        private void DrawPluginStatusText(Graphics g, RectangleF card)
        {
            bool fading = _pluginStatusAnim < 0.999f;
            bool showOld = fading && _pluginStatusOld.Length > 0;
            bool showCur = _pluginStatus.Length > 0;
            if (!showOld && !showCur) return;
            float e = Clamp01(_pluginStatusAnim);
            e = e * e * (3f - 2f * e);
            RectangleF sr = new RectangleF(card.X + 190f, card.Y + 38f, card.Width - 212f, 22f);
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Far;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                if (showOld)
                {
                    using (SolidBrush stb = new SolidBrush(Color.FromArgb((int)Math.Round(255 * (1f - e)), AccentDeep)))
                        g.DrawString(_pluginStatusOld, _fHint, stb, new RectangleF(sr.X, sr.Y - 2f * e, sr.Width, sr.Height), sf);
                }
                if (showCur)
                {
                    if (!fading)
                    {
                        using (SolidBrush stb = new SolidBrush(AccentDeep))
                            g.DrawString(_pluginStatus, _fHint, stb, sr, sf);
                    }
                    else
                    {
                        using (SolidBrush stb = new SolidBrush(Color.FromArgb((int)Math.Round(255 * e), AccentDeep)))
                            g.DrawString(_pluginStatus, _fHint, stb, new RectangleF(sr.X, sr.Y + 3f * (1f - e), sr.Width, sr.Height), sf);
                    }
                }
            }
        }

        private void DrawPluginCard(Graphics g)
        {
            RectangleF card = _cardPlugins;
            if (card.Height <= 0f) return;
            GlassUi.DrawGlassPanel(g, card, 20f, 190, 146, Color.White, true, 58, 7f);
            DrawCardHeader(g, card, "插件市场", "在线同步最新品牌插件，离线自动回退随包仓库；已安装可启动或删除", false);

            using (SolidBrush sb = new SolidBrush(Muted))
                g.DrawString(PluginSummaryText(), _fHint, sb, new PointF(card.X + 22f, card.Y + 42f));
            DrawPluginStatusText(g, card);

            if (_pluginRows.Count == 0)
            {
                using (SolidBrush eb = new SolidBrush(Muted))
                    g.DrawString("插件仓库与 plugins 目录中暂无可显示的插件", _fHint, eb, new PointF(card.X + 22f, card.Y + 86f));
                return;
            }

            float breath = 0.5f + 0.5f * (float)Math.Sin(_animClock * 5.2);
            for (int i = 0; i < _pluginRows.Count; i++)
            {
                PluginRowView r = _pluginRows[i];
                RectangleF rr = r.RowRect;
                if (rr.Width <= 0f) continue;

                PluginVisualState vs;
                if (!_pluginVisuals.TryGetValue(r.Id, out vs))
                {
                    vs = new PluginVisualState();
                    vs.StateKey = !r.Installed ? 0 : (r.Running ? 2 : 1);
                    vs.State = vs.StateKey;
                    vs.Installed = r.Installed ? 1f : 0f;
                }

                string sk = "plgstart" + i, dk = "plgdel" + i, ik = "plginst" + i;
                float rowHt = Math.Max(HoverT(sk), Math.Max(HoverT(dk), HoverT(ik)));
                rowHt = Clamp01(rowHt);
                GlassUi.DrawGlassPanel(g, rr, 14f,
                    (int)Math.Round(156 + 26 * rowHt), (int)Math.Round(112 + 20 * rowHt), Color.White, false, 0, 0f);
                if (rowHt > 0.01f)
                {
                    using (GraphicsPath hp = GlassUi.Round(new RectangleF(rr.X + 0.7f, rr.Y + 0.7f, rr.Width - 1.4f, rr.Height - 1.4f), 13.4f))
                    using (Pen hpPen = new Pen(Color.FromArgb((int)Math.Round(74 * rowHt), 255, 255, 255), 1f))
                        g.DrawPath(hpPen, hp);
                }

                // 左侧圆角图标（取插件名首字母，配当前主题渐变；悬停时轻微放大）
                float icSize = 34f * (1f + 0.025f * rowHt);
                RectangleF ic = new RectangleF(rr.X + 12f + (34f - icSize) / 2f, rr.Y + (rr.Height - icSize) / 2f, icSize, icSize);
                using (GraphicsPath ip = GlassUi.Round(ic, 11f))
                using (LinearGradientBrush ib = new LinearGradientBrush(ic,
                    Color.FromArgb(242, GlassUi.Current.Primary), Color.FromArgb(232, GlassUi.Current.PrimarySecond), 55f))
                    g.FillPath(ib, ip);
                using (GraphicsPath ip2 = GlassUi.Round(new RectangleF(ic.X + 0.6f, ic.Y + 0.6f, ic.Width - 1.2f, ic.Height - 1.2f), 10.4f))
                using (Pen hp = new Pen(Color.FromArgb(135, 255, 255, 255), 1f))
                    g.DrawPath(hp, ip2);
                string glyph = r.Name.Length > 0 ? r.Name.Substring(0, 1).ToUpperInvariant() : "P";
                using (StringFormat gf = CenterFormat(true))
                using (SolidBrush gb = new SolidBrush(Color.White))
                    g.DrawString(glyph, _fH3, gb, ic, gf);

                float btnLeft = r.Installed ? r.BtnStart.X : r.BtnInstall.X;
                if (btnLeft <= 0f) btnLeft = rr.Right - 12f - 76f;
                float tx = rr.X + 12f + 34f + 10f;
                float tw = Math.Max(80f, btnLeft - 10f - tx);

                // 第一行：插件名 + 版本 + 状态胶囊（状态变化时颜色、文案与光边平滑过渡）
                string targetState = PluginStateLabels[vs.StateKey < 0 ? 0 : (vs.StateKey > 2 ? 2 : vs.StateKey)];
                string nameLine = r.Name + (r.Version.Length > 0 ? "  v" + r.Version : "");
                float pillW = 0f;
                try { pillW = g.MeasureString(targetState, _fHint).Width + 14f; } catch { pillW = 42f; }
                if (pillW < 38f) pillW = 38f;
                if (pillW > 62f) pillW = 62f;
                string sizeText = PluginSizeText(r);
                float sizeW = 0f;
                try { sizeW = g.MeasureString(sizeText, _fHub).Width + 14f; } catch { sizeW = 72f; }
                if (sizeW < 46f) sizeW = 46f;
                if (sizeW > 104f) sizeW = 104f;
                float nameMaxW = Math.Max(48f, tw - pillW - sizeW - 16f);
                float nameW = nameMaxW;
                try
                {
                    float mw = g.MeasureString(nameLine, _fH3).Width;
                    if (mw + 4f < nameW) nameW = mw + 4f;
                }
                catch { }
                using (StringFormat nf = new StringFormat())
                {
                    nf.Trimming = StringTrimming.EllipsisCharacter;
                    nf.FormatFlags = StringFormatFlags.NoWrap;
                    nf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush nb = new SolidBrush(Ink))
                        g.DrawString(nameLine, _fH3, nb, new RectangleF(tx, rr.Y + 6f, nameW, 22f), nf);
                }
                RectangleF pill = new RectangleF(tx + nameW + 4f, rr.Y + 10f, pillW, 17f);
                float sp = vs.State;
                if (sp < 0f) sp = 0f;
                if (sp > 2f) sp = 2f;
                Color stateBg = PluginStateColor(PluginStateBg, sp);
                Color stateFg = PluginStateColor(PluginStateFg, sp);
                if (vs.Pulse > 0.01f)
                {
                    float pr = 2f + (1f - vs.Pulse) * 5f;
                    RectangleF ring = new RectangleF(pill.X - pr, pill.Y - pr * 0.7f, pill.Width + pr * 2f, pill.Height + pr * 1.4f);
                    using (GraphicsPath rp = GlassUi.Round(ring, ring.Height / 2f))
                    using (Pen rpPen = new Pen(Color.FromArgb((int)Math.Round(115 * vs.Pulse), stateFg), 1.2f))
                        g.DrawPath(rpPen, rp);
                }
                using (GraphicsPath pp = GlassUi.Round(pill, 8.5f))
                using (SolidBrush pb = new SolidBrush(stateBg))
                    g.FillPath(pb, pp);
                int s0 = (int)Math.Floor(sp);
                int s1 = (int)Math.Ceiling(sp);
                float sf = sp - s0;
                if (s0 < 0) s0 = 0;
                if (s0 > 2) s0 = 2;
                if (s1 < 0) s1 = 0;
                if (s1 > 2) s1 = 2;
                using (StringFormat pf = CenterFormat(true))
                {
                    if (s0 == s1 || sf <= 0.005f)
                    {
                        using (SolidBrush pfb = new SolidBrush(stateFg))
                            g.DrawString(PluginStateLabels[s0], _fHub, pfb, pill, pf);
                    }
                    else if (sf >= 0.995f)
                    {
                        using (SolidBrush pfb = new SolidBrush(stateFg))
                            g.DrawString(PluginStateLabels[s1], _fHub, pfb, pill, pf);
                    }
                    else
                    {
                        using (SolidBrush pfb0 = new SolidBrush(Color.FromArgb((int)Math.Round(255 * (1f - sf)), PluginStateFg[s0])))
                            g.DrawString(PluginStateLabels[s0], _fHub, pfb0, pill, pf);
                        using (SolidBrush pfb1 = new SolidBrush(Color.FromArgb((int)Math.Round(255 * sf), PluginStateFg[s1])))
                            g.DrawString(PluginStateLabels[s1], _fHub, pfb1, pill, pf);
                    }
                }

                // 状态胶囊右侧：插件大小胶囊（已安装显示实际占用，未安装显示下载包大小）
                RectangleF sizeChip = new RectangleF(pill.Right + 6f, rr.Y + 10f, sizeW, 17f);
                using (GraphicsPath szp = GlassUi.Round(sizeChip, 8.5f))
                {
                    using (SolidBrush szb = new SolidBrush(Color.FromArgb(128, 255, 255, 255)))
                        g.FillPath(szb, szp);
                    using (Pen szpen = new Pen(Color.FromArgb(150, 148, 163, 184), 0.8f))
                        g.DrawPath(szpen, szp);
                }
                using (StringFormat szf = CenterFormat(true))
                using (SolidBrush sztb = new SolidBrush(Muted))
                    g.DrawString(sizeText, _fHub, sztb, sizeChip, szf);

                // 第二行：插件说明（单行省略）；有按需依赖或安装提示时下方再显示一行说明
                bool hasDep = !string.IsNullOrEmpty(r.DepText);
                bool hasHint = !hasDep && !string.IsNullOrEmpty(r.HintText);
                using (StringFormat df = new StringFormat())
                {
                    df.Trimming = StringTrimming.EllipsisCharacter;
                    df.FormatFlags = StringFormatFlags.NoWrap;
                    df.LineAlignment = StringAlignment.Center;
                    using (SolidBrush db = new SolidBrush(Muted))
                        g.DrawString(string.IsNullOrEmpty(r.Desc) ? "掌外设备控制插件" : r.Desc, _fHint, db, new RectangleF(tx, rr.Y + ((hasDep || hasHint) ? 26f : 29f), tw, 20f), df);
                }
                if (hasDep)
                {
                    Color depColor = r.DepInstalled ? Color.FromArgb(255, 5, 122, 85) : Color.FromArgb(255, 180, 83, 9);
                    using (SolidBrush dot = new SolidBrush(Color.FromArgb(215, depColor)))
                        g.FillEllipse(dot, tx, rr.Y + 53f, 6f, 6f);
                    using (StringFormat depF = new StringFormat())
                    {
                        depF.Trimming = StringTrimming.EllipsisCharacter;
                        depF.FormatFlags = StringFormatFlags.NoWrap;
                        depF.LineAlignment = StringAlignment.Center;
                        using (SolidBrush depB = new SolidBrush(depColor))
                            g.DrawString(r.DepText, _fHint, depB, new RectangleF(tx + 11f, rr.Y + 47f, Math.Max(40f, tw - 11f), 18f), depF);
                    }
                }
                else if (hasHint)
                {
                    Color hintColor = Color.FromArgb(255, 180, 83, 9);
                    using (SolidBrush dot = new SolidBrush(Color.FromArgb(220, hintColor)))
                        g.FillEllipse(dot, tx, rr.Y + 53f, 6f, 6f);
                    using (StringFormat hintF = new StringFormat())
                    {
                        hintF.Trimming = StringTrimming.EllipsisCharacter;
                        hintF.FormatFlags = StringFormatFlags.NoWrap;
                        hintF.LineAlignment = StringAlignment.Center;
                        using (SolidBrush hintB = new SolidBrush(hintColor))
                            g.DrawString(r.HintText, _fHint, hintB, new RectangleF(tx + 11f, rr.Y + 47f, Math.Max(40f, tw - 11f), 18f), hintF);
                    }
                }

                // 右侧操作按钮：安装 / 启动 / 删除三态之间按连续进度淡入淡出并交叉过渡
                float it = Clamp01(vs.Installed);
                float btnY = rr.Y + (rr.Height - 30f) / 2f;
                RectangleF installRect = new RectangleF(rr.Right - 12f - 76f, btnY, 76f, 30f);
                RectangleF removeRect = new RectangleF(rr.Right - 12f - 72f, btnY, 72f, 30f);
                RectangleF startRect = new RectangleF(removeRect.X - 8f - 64f, btnY, 64f, 30f);
                if (r.Installed)
                {
                    if (it > 0.004f)
                    {
                        DrawPluginGlassButton(g, startRect, "启动", HoverT(sk), _pressedKey == sk, true, true, it);
                        DrawPluginDeleteButton(g, removeRect, vs.Confirm, HoverT(dk), _pressedKey == dk, breath, it);
                    }
                    if (it < 0.996f)
                        DrawPluginGlassButton(g, installRect, _pluginBusy ? "安装中…" : "安装", HoverT(ik), false, true, !_pluginBusy, 1f - it);
                }
                else
                {
                    if (it < 0.996f)
                        DrawPluginGlassButton(g, installRect, _pluginBusy ? "安装中…" : "安装", HoverT(ik), _pressedKey == ik, true, !_pluginBusy, 1f - it);
                    if (it > 0.004f)
                    {
                        DrawPluginGlassButton(g, startRect, "启动", HoverT(sk), false, true, true, it);
                        DrawPluginDeleteButton(g, removeRect, vs.Confirm, HoverT(dk), false, breath, it);
                    }
                }
            }
        }

        // ───────────────────────── 绘制 ─────────────────────────

        protected override void OnPaintBackground(PaintEventArgs e) { }

        /// <summary>v18.68.4：窗口外框描边 + 玻璃罩层（静态内容，烘焙进底图缓存，滚动帧不再重复画大圆角渐变路径与大面积半透明矩形）。</summary>
        private void DrawFrameWash(Graphics g)
        {
            using (GraphicsPath frame = GlassUi.Round(new RectangleF(0.75f, 0.75f, W - 1.5f, _winH - 1.5f), 26f))
            using (LinearGradientBrush fb = new LinearGradientBrush(new PointF(0, 0), new PointF(W, _winH),
                Color.FromArgb(225, 255, 255, 255), Color.FromArgb(95, 255, 255, 255)))
            using (Pen fp = new Pen(fb, 1.5f))
                g.DrawPath(fp, frame);
            using (SolidBrush wash = new SolidBrush(Color.FromArgb(34, 244, 249, 255)))
                g.FillRectangle(wash, 12f, 12f, W - 24f, _winH - 24f);
        }

        /// <summary>v18.68.3：极光玻璃底图缓存（按 0.9s 刷新一次，色团漂移很慢，肉眼无差别），逐帧只贴图不重算渐变。</summary>
        private bool EnsureBackdropCache()
        {
            int w = (int)Math.Round(W), h = (int)Math.Round(_winH);
            if (w < 16 || h < 16) return false;
            // v18.68.4：滚动动画进行中沿用旧底图（色团漂移 0.9s 肉眼无差别），避免重建底图的 25~35ms 插进滚动帧；停稳后的实时帧会再重建
            bool scrolling = _scrollY != _scrollTargetY || _scrollVel != 0f;
            if (_backdropCache != null && !_backdropDirty && _backdropW == w && _backdropH == h
                && !float.IsNaN(_backdropClock)
                && (scrolling || Math.Abs(_animClock - _backdropClock) < 0.9f))
                return true;
            try
            {
                if (_backdropCache == null || _backdropW != w || _backdropH != h)
                {
                    if (_backdropCache != null) { try { _backdropCache.Dispose(); } catch { } }
                    _backdropCache = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                    _backdropW = w;
                    _backdropH = h;
                }
                using (Graphics bg = Graphics.FromImage(_backdropCache))
                {
                    bg.SmoothingMode = SmoothingMode.AntiAlias;
                    bg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    bg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    GlassUi.PaintAuroraBackdrop(bg, new RectangleF(0, 0, w, h), _wall, _animClock);
                    DrawFrameWash(bg);
                }
                _backdropClock = _animClock;
                _backdropDirty = false;
                return true;
            }
            catch
            {
                try { if (_backdropCache != null) { _backdropCache.Dispose(); _backdropCache = null; } } catch { }
                return false;
            }
        }

        // ───────────────────────── v18.68.4：滚动内容层缓存 ─────────────────────────

        /// <summary>标记滚动内容层过期（悬停/点击/状态变化后调用），并记录时刻用于空闲时预渲染。</summary>
        private void MarkContentDirty()
        {
            _contentLayerDirty = true;
            _contentDirtyAtMs = _sw.Elapsed.TotalMilliseconds;
        }

        /// <summary>画面静止片刻后预先渲染内容层，下一次滚轮从第一帧起即可走贴图快路径。</summary>
        private void PrepareContentLayer()
        {
            int w = (int)Math.Round(W);
            int hNeed = Math.Max(16, (int)Math.Ceiling(_contentHeight) + 2);
            if (BuildContentLayer(w, hNeed, ContentSig())) _contentLayerDirty = false;
        }

        private bool HoverSettled()
        {
            foreach (KeyValuePair<string, float> kv in _hoverAnim)
                if (kv.Value > 0.004f && kv.Value < 0.996f) return false;
            return true;
        }

        private bool ToggleSettled()
        {
            for (int i = 0; i < _toggleAnim.Length; i++)
            {
                float target = ToggleValue(i) ? 1f : 0f;
                if (Math.Abs(_toggleAnim[i] - target) > 0.004f || Math.Abs(_toggleVel[i]) > 0.2f) return false;
            }
            return true;
        }

        private bool PluginVisualsSettled()
        {
            if (_pluginStatusAnim < 0.999f) return false;
            foreach (KeyValuePair<string, PluginVisualState> kv in _pluginVisuals)
            {
                PluginVisualState vs = kv.Value;
                if (vs == null) continue;
                if (Math.Abs(vs.State - (float)vs.StateKey) > 0.02f) return false;
                if (Math.Abs(vs.Installed - (float)Math.Round(vs.Installed)) > 0.02f) return false;
                if (vs.Confirm > 0.004f || vs.Pulse > 0.004f) return false;
            }
            return true;
        }

        /// <summary>内容层缓存依赖的动态文本/状态签名：任一项变化即视为过期（点击、悬停等由 _contentLayerDirty 标脏）。</summary>
        private string ContentSig()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder(320);
            sb.Append((int)W).Append('|').Append(_winH.ToString("F2")).Append('|').Append(_contentHeight.ToString("F2")).Append('|');
            sb.Append(GlassUi.Current != null ? GlassUi.Current.GetHashCode() : 0).Append('|');
            sb.Append(_wall != null ? _wall.GetHashCode() : 0).Append('|');
            sb.Append(_tbStatusText).Append('|').Append(_tbActiveStateIndex).Append('|').Append(_selectedTbState).Append('|');
            sb.Append(_audioSig).Append('|').Append(_audioMsg).Append('|').Append(_sw.Elapsed.TotalMilliseconds < _audioMsgUntilMs ? '1' : '0').Append('|');
            sb.Append(_pluginSig).Append('|').Append(_pluginStatus).Append('|').Append(_pluginRows.Count).Append('|');
            sb.Append(_cleanStatus).Append('|').Append(_cleanScan != null ? _cleanScan.Signature : "").Append('|');
            sb.Append(_driverStatus).Append('|').Append(_driverChecking ? '1' : '0').Append('|').Append(_updatingIndex ? '1' : '0');
            sb.Append(_aboutStatus).Append('|').Append(_aboutChecking ? '1' : '0').Append('|').Append(_aboutDownloading ? '1' : '0').Append('|').Append(_aboutUpdateUrl).Append('|').Append(AppUpdateService.CurrentVersion);
            AppConfig ac = _state != null ? _state.Config : null;
            if (ac != null) sb.Append('|').Append(ac.AppUpdateTotalDownloads).Append('|').Append(ac.AppUpdateLatestDownloads).Append('|').Append(ac.AppUpdateStatsVersion ?? "").Append('|').Append(ac.AutoUpdate ? '1' : '0');
            return sb.ToString();
        }

        /// <summary>把全部滚动卡片按 scroll=0 预渲染到内容层位图（透明底，灰度抗锯齿，仅用于滚动过程中的逐帧贴图）。</summary>
        private bool BuildContentLayer(int w, int h, string sig)
        {
            _lastContentBuildMs = _sw.Elapsed.TotalMilliseconds;
            try
            {
                if (_contentLayer == null || _contentLayerW != w || _contentLayerH != h)
                {
                    if (_contentLayer != null) { try { _contentLayer.Dispose(); } catch { } }
                    _contentLayer = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                    _contentLayerW = w;
                    _contentLayerH = h;
                }
                float keepScroll = _scrollY, keepTarget = _scrollTargetY;
                _scrollY = 0f;
                _scrollTargetY = 0f;
                LayoutControls();
                try
                {
                    using (Graphics cg = Graphics.FromImage(_contentLayer))
                    {
                        cg.Clear(Color.Transparent);
                        cg.SmoothingMode = SmoothingMode.AntiAlias;
                        cg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        // 位图带透明通道：使用灰度抗锯齿，避免 ClearType 在透明背景上留下半透明毛边；停稳后会补一帧实时 ClearType 绘制
                        cg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        DrawGeneralCard(cg);
                        DrawTrayCard(cg);
                        DrawTaskbarCard(cg);
                        DrawLyricsCard(cg);
                        DrawDisplayCard(cg);
                        DrawAudioCard(cg);
                        DrawLookCard(cg);
                        DrawCleanCard(cg);
                        DrawPluginCard(cg);
                        DrawDriverCard(cg);
                        DrawAboutCard(cg);
                    }
                }
                finally
                {
                    _scrollY = keepScroll;
                    _scrollTargetY = keepTarget;
                    LayoutControls();
                }
                _contentLayerSig = sig ?? "";
                _contentLayerDirty = false;
                return true;
            }
            catch
            {
                _contentLayerSig = "";
                return false;
            }
        }

        /// <summary>v18.68.4：滚动动画进行中且画面无其它动态状态时返回 true，只把内容层位图按滚动偏移做 1:1 切片贴图。</summary>
        private bool TryFastScrollPaint(Graphics g)
        {
            if (_scrollY == _scrollTargetY && _scrollVel == 0f) return false;
            if (_pressedKey.Length > 0 || _dragging) return false;
            if (_pluginConfirmId.Length > 0 || _pluginBusy || _cleanBusy || _driverChecking || _updatingIndex || _aboutChecking || _aboutDownloading) return false;
            if (!HoverSettled() || !ToggleSettled() || !PluginVisualsSettled()) return false;
            int w = (int)Math.Round(W);
            int hNeed = Math.Max(16, (int)Math.Ceiling(_contentHeight) + 2);
            string sig = ContentSig();
            if (_contentLayer == null || _contentLayerDirty || _contentLayerW != w || _contentLayerH != hNeed
                || !string.Equals(_contentLayerSig, sig, StringComparison.Ordinal))
            {
                if (!BuildContentLayer(w, hNeed, sig)) return false;
            }
            int clipTop = (int)Math.Floor(_contentClip.Top);
            int clipH = (int)Math.Ceiling(_contentClip.Height);
            int sy = (int)Math.Floor(_scrollY);
            if (sy < 0) sy = 0;
            int srcY = clipTop + sy;
            int avail = _contentLayerH - srcY;
            if (avail <= 0) return false;
            if (clipH > avail) clipH = avail;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(_contentLayer, new Rectangle(0, clipTop, w, clipH), new Rectangle(0, srcY, w, clipH), GraphicsUnit.Pixel);
            _fastScrollFrame = true;
            return true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF full = new RectangleF(0, 0, W, _winH);
            if (EnsureBackdropCache()) g.DrawImageUnscaled(_backdropCache, 0, 0);
            else
            {
                GlassUi.PaintAuroraBackdrop(g, full, _wall, _animClock);
                DrawFrameWash(g);
            }

            // 卡片内容区可滚动，裁剪在标题栏下方
            GraphicsState gs = g.Save();
            g.SetClip(_contentClip, CombineMode.Replace);
            if (!TryFastScrollPaint(g))
            {
                _fastScrollFrame = false;
                DrawGeneralCard(g);
                DrawTrayCard(g);
                DrawTaskbarCard(g);
                DrawLyricsCard(g);
                DrawDisplayCard(g);
                DrawAudioCard(g);
                DrawLookCard(g);
                DrawCleanCard(g);
                DrawPluginCard(g);
                DrawDriverCard(g);
                DrawAboutCard(g);
            }
            g.Restore(gs);

            // 右侧细滚动条
            if (_maxScroll > 0f && !_scrollThumb.IsEmpty)
            {
                using (GraphicsPath tp = GlassUi.Round(_scrollTrack, 2f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(38, 15, 23, 42)))
                    g.FillPath(tb, tp);
                using (GraphicsPath hp = GlassUi.Round(_scrollThumb, 2f))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(155, 255, 255, 255)))
                    g.FillPath(hb, hp);
            }
            // 标题栏固定在最上层
            DrawTitleBar(g);
        }

        private void DrawTitleBar(Graphics g)
        {
            // 图标距上、下、左边界相等（均为 13px，标题栏高 70px），并比旧版更靠左、更紧凑
            RectangleF iconRect = new RectangleF(13f, 13f, 44f, 44f);
            using (GraphicsPath ip = GlassUi.Round(iconRect, 14.5f))
            using (LinearGradientBrush ib = new LinearGradientBrush(iconRect,
                Color.FromArgb(245, GlassUi.Current.Primary), Color.FromArgb(240, GlassUi.Current.PrimarySecond), 60f))
                g.FillPath(ib, ip);
            using (GraphicsPath ip = GlassUi.Round(new RectangleF(iconRect.X + 0.6f, iconRect.Y + 0.6f, iconRect.Width - 1.2f, iconRect.Height - 1.2f), 13.9f))
            using (Pen hp = new Pen(Color.FromArgb(140, 255, 255, 255), 1.1f))
                g.DrawPath(hp, ip);
            IconPainter.DrawGear(g, new RectangleF(iconRect.X + 10f, iconRect.Y + 10f, 24f, 24f), Color.White, 1.8f);

            float titleX = iconRect.Right + 13f;
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("设置", _fTitle, tb, new PointF(titleX, 11f));
            using (SolidBrush sb = new SolidBrush(Muted))
                g.DrawString("掌外 ZhangwaiHub · 常规偏好 / 任务栏提醒 / 歌词 / 外观 / 清理 / 插件市场 / 驱动与数据 / 关于", _fSub, sb, new PointF(titleX + 1f, 39f));

            float ch = HoverT("close");
            if (_pressedKey == "close") ch = Math.Max(ch, 0.85f);
            GlassUi.DrawGlassPanel(g, _closeBtn, _closeBtn.Width / 2f,
                (int)Math.Round(90 + 75 * ch), (int)Math.Round(60 + 65 * ch), Color.White, false, 0, 0f);
            float innerT = Clamp01((ch - 0.45f) / 0.55f);
            if (innerT > 0.01f)
            {
                using (GraphicsPath cp = GlassUi.Round(_closeBtn, _closeBtn.Width / 2f))
                using (Pen pp = new Pen(Color.FromArgb((int)Math.Round(160 * innerT), 255, 255, 255), 1.1f))
                    g.DrawPath(pp, cp);
            }
            float cx = _closeBtn.X + _closeBtn.Width / 2f, cy = _closeBtn.Y + _closeBtn.Height / 2f;
            Color cc = GlassUi.MixColor(Color.FromArgb(220, 30, 41, 59), Color.FromArgb(230, 190, 24, 24), ch);
            using (Pen p = new Pen(cc, 1.7f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawLine(p, cx - 5f, cy - 5f, cx + 5f, cy + 5f);
                g.DrawLine(p, cx - 5f, cy + 5f, cx + 5f, cy - 5f);
            }
        }

        private void DrawCardHeader(Graphics g, RectangleF card, string title, string hint, bool divider)
        {
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString(title, _fH3, tb, new PointF(card.X + 22f, card.Y + 10f));
            if (!string.IsNullOrEmpty(hint))
            {
                using (StringFormat rf = new StringFormat())
                {
                    rf.Alignment = StringAlignment.Far;
                    rf.LineAlignment = StringAlignment.Center;
                    rf.FormatFlags = StringFormatFlags.NoWrap;
                    rf.Trimming = StringTrimming.EllipsisCharacter;
                    using (SolidBrush hb = new SolidBrush(Muted))
                        g.DrawString(hint, _fHint, hb, new RectangleF(card.X + 160f, card.Y + 10f, card.Width - 182f, 22f), rf);
                }
            }
            if (divider)
            {
                using (Pen p = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                    g.DrawLine(p, card.X + 22f, card.Y + 36f, card.Right - 22f, card.Y + 36f);
            }
        }

        private void DrawGeneralCard(Graphics g)
        {
            RectangleF card = _cardGeneral;
            GlassUi.DrawGlassPanel(g, card, 20f, 190, 146, Color.White, true, 60, 7f);
            DrawCardHeader(g, card, "常规", "更改后即时生效", false);

            DrawToggleRow(g, _toggleRow0, _switch0, 0, "开机自启（普通权限，不接管蓝牙）");
            DrawToggleRow(g, _toggleRow1, _switch1, 1, "自启动时隐藏主窗口");
            DrawToggleRow(g, _toggleRow2, _switch2, 2, "在任务栏旁显示外设电量");
            DrawToggleRow(g, _toggleRow3, _switch3, 3, "设备连接时弹出提醒");

            GlassUi.DrawWrappedNote(g, GeneralNoteText, _fHint, Muted,
                new RectangleF(card.X + 24f, card.Y + 122f, card.Width - 48f, Math.Max(20f, _generalNoteH + 6f)));
        }

        private void DrawToggleRow(Graphics g, RectangleF row, RectangleF sw, int idx, string label)
        {
            string key = "toggle" + idx;
            float ht = Clamp01(HoverT(key));
            if (ht > 0.01f)
            {
                using (GraphicsPath hp = GlassUi.Round(row, 12f))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)Math.Round(38 * ht), 255, 255, 255)))
                    g.FillPath(hb, hp);
            }
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush lb = new SolidBrush(SoftInk))
                    g.DrawString(label, _fToggle, lb, new RectangleF(row.X + 6f, row.Y, row.Width - 58f, row.Height), sf);
            }
            DrawSwitch(g, sw, _toggleAnim[idx], _toggleVel[idx]);
        }

        private void DrawSwitch(Graphics g, RectangleF sw, float t, float vel)
        {
            float tc = Clamp01(t);
            float radius = sw.Height / 2f;
            using (GraphicsPath sp = GlassUi.Round(sw, radius))
            {
                if (tc > 0.01f)
                {
                    using (SolidBrush on = new SolidBrush(Color.FromArgb((int)Math.Round(232 * tc), GlassUi.Current.Primary)))
                        g.FillPath(on, sp);
                }
                using (SolidBrush off = new SolidBrush(Color.FromArgb((int)Math.Round(82 * (1f - tc)), 100, 116, 139)))
                    g.FillPath(off, sp);
            }
            using (GraphicsPath sp2 = GlassUi.Round(new RectangleF(sw.X + 0.6f, sw.Y + 0.6f, sw.Width - 1.2f, sw.Height - 1.2f), radius - 0.6f))
            using (Pen pen = new Pen(Color.FromArgb(160, 255, 255, 255), 1f))
                g.DrawPath(pen, sp2);

            // 滑块随弹簧速度轻微拉伸，停稳后回到正圆，运动更接近 iOS 开关的手感
            float knobSize = sw.Height - 4f;
            float travel = sw.Width - knobSize - 4f;
            float pos = Math.Max(-0.035f, Math.Min(1.035f, t));
            float speedFrac = Clamp01(Math.Abs(vel) / 10f);
            float extra = 2.2f * speedFrac;
            float center = sw.X + 2f + knobSize / 2f + pos * travel;
            center += Math.Sign(vel) * extra * 0.12f;
            float kw = knobSize + extra;
            float kx = center - kw / 2f;
            if (kx < sw.X + 1.4f) kx = sw.X + 1.4f;
            if (kx + kw > sw.Right - 1.4f) kx = sw.Right - 1.4f - kw;
            RectangleF knob = new RectangleF(kx, sw.Y + 2f, kw, knobSize);
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(38, 15, 23, 42)))
                g.FillEllipse(sh, knob.X + 0.3f, knob.Y + 1.4f, Math.Max(2f, knob.Width - 0.6f), knob.Height);
            using (SolidBrush wb = new SolidBrush(Color.White))
                g.FillEllipse(wb, knob);
            using (Pen kp = new Pen(Color.FromArgb(26, 15, 23, 42), 0.7f))
                g.DrawEllipse(kp, knob.X + 0.35f, knob.Y + 0.35f, Math.Max(2f, knob.Width - 0.7f), Math.Max(2f, knob.Height - 0.7f));
        }

        private void DrawTrayCard(Graphics g)
        {
            RectangleF card = _cardTray;
            GlassUi.DrawGlassPanel(g, card, 20f, 190, 146, Color.White, true, 58, 7f);
            DrawCardHeader(g, card, "任务栏与低电量提醒", "", true);

            using (StringFormat lf = CenterFormat(true))
            using (SolidBrush lb = new SolidBrush(SoftInk))
                g.DrawString("耳机任务栏显示", _fThLabel, lb, new RectangleF(card.X + 22f, card.Y + 46f, 132f, 32f), lf);
            bool hsCase = _state.HeadsetStripDisplayMode != "all";
            GlassUi.DrawGlassButton(g, _hsCaseBtn, "仅充电盒电量", _fButton, _hoverKey == "hscase", _pressedKey == "hscase", hsCase, false, true, HoverT("hscase"));
            GlassUi.DrawGlassButton(g, _hsAllBtn, "左右耳 + 充电盒", _fButton, _hoverKey == "hsall", _pressedKey == "hsall", !hsCase, false, true, HoverT("hsall"));
            using (SolidBrush hb = new SolidBrush(Muted))
                g.DrawString("切换后任务栏立即生效", _fHint, hb, new PointF(_hsAllBtn.Right + 12f, card.Y + 56f));

            using (Pen p = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                g.DrawLine(p, card.X + 22f, card.Y + 90f, card.Right - 22f, card.Y + 90f);

            using (StringFormat lf = CenterFormat(true))
            using (SolidBrush lb = new SolidBrush(SoftInk))
                g.DrawString("低电量提醒阈值", _fThLabel, lb, new RectangleF(card.X + 22f, card.Y + 104f, 128f, 32f), lf);
            GlassUi.DrawGlassPanel(g, _thPill, 16f, 118, 80, Color.White, false, 0, 0f);
            DrawStepperSymbol(g, _thMinus, false, HoverT("th-"));
            DrawStepperSymbol(g, _thPlus, true, HoverT("th+"));
            using (StringFormat cf = CenterFormat(true))
            using (SolidBrush vb = new SolidBrush(AccentDeep))
                g.DrawString(_state.Config.Threshold + "%", _fThVal, vb, new RectangleF(_thPill.X + 28f, _thPill.Y, _thPill.Width - 56f, _thPill.Height), cf);
            using (SolidBrush hb = new SolidBrush(Muted))
                g.DrawString("≤15% 变红 · 默认 5%", _fHint, hb, new PointF(_thPill.Right + 10f, card.Y + 114f));

            GlassUi.DrawGlassButton(g, _btnTest, "测试提醒", _fButton, _hoverKey == "test", _pressedKey == "test", false, false, true, HoverT("test"));
            string modelText = _updatingIndex ? "更新中…" : "更新型号库";
            GlassUi.DrawGlassButton(g, _btnModelUpdate, modelText, _fButton, _hoverKey == "model", _pressedKey == "model", false, false, !_updatingIndex, _updatingIndex ? 0f : HoverT("model"));

            // v18.44.5：任务栏电量条文字/图标配色
            using (Pen p = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                g.DrawLine(p, card.X + 22f, card.Y + 144f, card.Right - 22f, card.Y + 144f);
            using (StringFormat lf = CenterFormat(true))
            using (SolidBrush lb = new SolidBrush(SoftInk))
                g.DrawString("电量条文字颜色", _fThLabel, lb, new RectangleF(card.X + 22f, card.Y + 154f, 128f, 30f), lf);
            string colorMode = AppState.NormalizeStripColorMode(_state.Config.StripColorMode);
            GlassUi.DrawGlassButton(g, _stripColorAuto, "自动", _fButton, _hoverKey == "scauto", _pressedKey == "scauto", colorMode == "auto", false, true, HoverT("scauto"));
            GlassUi.DrawGlassButton(g, _stripColorLight, "浅色", _fButton, _hoverKey == "sclight", _pressedKey == "sclight", colorMode == "light", false, true, HoverT("sclight"));
            GlassUi.DrawGlassButton(g, _stripColorDark, "深色", _fButton, _hoverKey == "scdark", _pressedKey == "scdark", colorMode == "dark", false, true, HoverT("scdark"));
            GlassUi.DrawGlassButton(g, _stripColorCustom, "自定义", _fButton, _hoverKey == "sccustom", _pressedKey == "sccustom", colorMode == "custom", false, true, HoverT("sccustom"));
            GlassUi.DrawGlassButton(g, _stripColorPick, "选择颜色…", _fButton, _hoverKey == "scpick", _pressedKey == "scpick", false, false, true, HoverT("scpick"));
            Color swatchColor = TaskbarEngine.ParseRgbColor(_state.Config.StripColorHex);
            using (GraphicsPath sp = IconPainter.RoundedRect(_stripColorSwatch, 6f))
            {
                using (SolidBrush sb = new SolidBrush(swatchColor)) g.FillPath(sb, sp);
                using (Pen ring = new Pen(Color.FromArgb(120, 30, 41, 59), 1.2f)) g.DrawPath(ring, sp);
                using (Pen hi = new Pen(Color.FromArgb(185, 255, 255, 255), 1.0f)) g.DrawPath(hi, sp);
            }
            string colorHint = colorMode == "light" ? "浅色字 · 深色底"
                : (colorMode == "dark" ? "深色字 · 浅色底"
                : (colorMode == "custom" ? "自定义颜色" : "跟随任务栏明暗"));
            using (SolidBrush hb = new SolidBrush(Muted))
                g.DrawString(colorHint, _fHint, hb, new PointF(card.X + 612f, card.Y + 164f));

            // v18.45：任务栏实时歌词/播放状态总开关（关闭后停止桌面歌词/媒体会话轮询）
            using (Pen p = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                g.DrawLine(p, card.X + 22f, card.Y + 190f, card.Right - 22f, card.Y + 190f);
            DrawToggleRow(g, _toggleRow6, _switch6, 6, "任务栏实时歌词与播放控制");
            using (SolidBrush hb = new SolidBrush(Muted))
                g.DrawString("下方「任务栏歌词」切换模式，自动识别各播放器", _fHint, hb, new PointF(card.X + 280f, card.Y + 208f));
        }

        private void ApplyLyricsChange(Action<TaskbarLyricsConfig> mutate)
        {
            AppConfig c = _state.Config;
            if (c.TaskbarLyrics == null) c.TaskbarLyrics = new TaskbarLyricsConfig();
            c.TaskbarLyrics.EnsureDefaults();
            mutate(c.TaskbarLyrics);
            c.TaskbarLyrics.EnsureDefaults();
            if (!c.ShowTaskbarMedia) c.ShowTaskbarMedia = true;
            _state.SaveConfig();
            _state.RaiseChanged();
            MarkContentDirty();
            Invalidate();
        }

        private void DrawLyricsCard(Graphics g)
        {
            RectangleF card = _cardLyrics;
            if (card.Height <= 0f) return;
            GlassUi.DrawGlassPanel(g, card, 20f, 190, 146, Color.White, true, 58, 7f);
            DrawCardHeader(g, card, "任务栏歌词", "遵循 Windows 任务栏歌词 v3.5.0 的四类展示模式", true);
            TaskbarLyricsConfig cfg = _state.Config.TaskbarLyrics ?? new TaskbarLyricsConfig();
            cfg.EnsureDefaults();
            bool on = _state.Config.ShowTaskbarMedia;

            using (StringFormat lf = CenterFormat(true))
            using (SolidBrush lb = new SolidBrush(SoftInk))
            {
                g.DrawString("展示模式", _fThLabel, lb, new RectangleF(card.X + 22f, card.Y + 42f, 94f, 30f), lf);
                g.DrawString("悬浮样式", _fThLabel, lb, new RectangleF(card.X + 22f, card.Y + 84f, 94f, 30f), lf);
                g.DrawString("歌词对齐", _fThLabel, lb, new RectangleF(card.X + 22f, card.Y + 124f, 94f, 30f), lf);
                g.DrawString("歌词显示", _fThLabel, lb, new RectangleF(card.X + 22f, card.Y + 164f, 94f, 28f), lf);
            }
            for (int i = 0; i < _lyricsModeHits.Count; i++)
            {
                bool sel = string.Equals(cfg.Mode, LyricsModeKeys[i], StringComparison.OrdinalIgnoreCase);
                string key = "lymode" + i;
                GlassUi.DrawGlassButton(g, _lyricsModeHits[i], LyricsModeLabels[i], _fButton,
                    _hoverKey == key, _pressedKey == key, sel && on, false, on, on ? HoverT(key) : 0f);
            }
            bool floatMode = on && string.Equals(cfg.Mode, "floating", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < _lyricsStyleHits.Count; i++)
            {
                bool sel = string.Equals(cfg.FloatStyle, LyricsStyleKeys[i], StringComparison.OrdinalIgnoreCase);
                string key = "lystyle" + i;
                GlassUi.DrawGlassButton(g, _lyricsStyleHits[i], LyricsStyleLabels[i], _fButton,
                    _hoverKey == key, _pressedKey == key, sel && floatMode, false, floatMode, floatMode ? HoverT(key) : 0f);
            }
            for (int i = 0; i < _lyricsAlignHits.Count; i++)
            {
                bool sel = string.Equals(cfg.Align, LyricsAlignKeys[i], StringComparison.OrdinalIgnoreCase);
                string key = "lyalign" + i;
                GlassUi.DrawGlassButton(g, _lyricsAlignHits[i], LyricsAlignLabels[i], _fButton,
                    _hoverKey == key, _pressedKey == key, sel && on, false, on, on ? HoverT(key) : 0f);
            }
            bool[] tog = { cfg.ShowAux, cfg.SimulateChar, cfg.ShowCover, cfg.ShowInfo };
            for (int i = 0; i < _lyricsToggleHits.Count && i < tog.Length; i++)
            {
                string key = "lytog" + i;
                GlassUi.DrawGlassButton(g, _lyricsToggleHits[i], LyricsToggleLabels[i], _fButton,
                    _hoverKey == key, _pressedKey == key, tog[i] && on, false, on, on ? HoverT(key) : 0f);
            }
            // v18.48：歌词主题色——默认跟随软件主题色，也可自定义
            DrawSettingLabel(g, "歌词主题色", card.X + 22f, card.Y + 202f, 94f, 30f);
            bool customCol = string.Equals((cfg.ColorMode ?? "").Trim(), "custom", StringComparison.OrdinalIgnoreCase);
            GlassUi.DrawGlassButton(g, _lyricsColorApp, "跟随软件", _fButton,
                on && _hoverKey == "lycolorapp", on && _pressedKey == "lycolorapp", !customCol && on, false, on, on ? HoverT("lycolorapp") : 0f);
            GlassUi.DrawGlassButton(g, _lyricsColorPick, customCol ? "更换颜色…" : "自定义…", _fButton,
                on && _hoverKey == "lycolorpick", on && _pressedKey == "lycolorpick", false, false, on, on ? HoverT("lycolorpick") : 0f);
            Color lc = TaskbarLyricsForm.ResolveLyricAccent(cfg);
            using (GraphicsPath swp = GlassUi.Round(_lyricsColorSwatch, 6f))
            {
                using (SolidBrush sb = new SolidBrush(on ? Color.FromArgb(255, lc.R, lc.G, lc.B) : Color.FromArgb(255, 203, 213, 225)))
                    g.FillPath(sb, swp);
                using (Pen spen = new Pen(Color.FromArgb(150, 255, 255, 255), 1.1f))
                    g.DrawPath(spen, swp);
                using (Pen sdp = new Pen(Color.FromArgb(70, 15, 23, 42), 1f))
                    g.DrawPath(sdp, swp);
            }
            using (StringFormat cf2 = new StringFormat())
            {
                cf2.LineAlignment = StringAlignment.Center;
                cf2.FormatFlags = StringFormatFlags.NoWrap;
                cf2.Trimming = StringTrimming.EllipsisCharacter;
                string colorState = customCol
                    ? ("自定义 " + (cfg.ColorHex ?? ""))
                    : "与当前软件主题色一致";
                using (SolidBrush cb2 = new SolidBrush(Muted))
                    g.DrawString(colorState, _fHint, cb2, new RectangleF(_lyricsColorSwatch.Right + 8f, card.Y + 202f, card.Right - 24f - (_lyricsColorSwatch.Right + 8f), 30f), cf2);
            }

            // v18.51：卡片背景——液态玻璃 / 全透明 / 自定义颜色与不透明度（四种模式统一生效）
            DrawSettingLabel(g, "卡片背景", card.X + 22f, card.Y + 242f, 94f, 30f);
            string bgMode = TaskbarLyricsConfig.NormalizeBgMode(cfg.BgMode);
            bool bgCustom = bgMode == "custom";
            GlassUi.DrawGlassButton(g, _lyricsBgGlass, "液态玻璃", _fButton,
                on && _hoverKey == "lybgglass", on && _pressedKey == "lybgglass", bgMode == "glass" && on, false, on, on ? HoverT("lybgglass") : 0f);
            GlassUi.DrawGlassButton(g, _lyricsBgTrans, "透明", _fButton,
                on && _hoverKey == "lybgtrans", on && _pressedKey == "lybgtrans", bgMode == "transparent" && on, false, on, on ? HoverT("lybgtrans") : 0f);
            GlassUi.DrawGlassButton(g, _lyricsBgCustom, bgCustom ? "更换颜色…" : "自定义…", _fButton,
                on && _hoverKey == "lybgcustom", on && _pressedKey == "lybgcustom", bgCustom && on, false, on, on ? HoverT("lybgcustom") : 0f);
            Color bgSw = TaskbarLyricsForm.ResolveCardBgColor(cfg);
            int bgStoredOp = Math.Max(0, Math.Min(100, cfg.BgOpacity));
            int bgAlphaPreview = bgMode == "transparent" ? 0 : bgStoredOp;
            using (GraphicsPath swp = GlassUi.Round(_lyricsBgSwatch, 6f))
            {
                using (SolidBrush sb = new SolidBrush(on ? Color.FromArgb(255, bgSw.R, bgSw.G, bgSw.B) : Color.FromArgb(255, 203, 213, 225)))
                    g.FillPath(sb, swp);
                if (on && bgAlphaPreview < 100)
                {
                    int shade = (bgSw.R * 30 + bgSw.G * 59 + bgSw.B * 11) / 100 > 150 ? 40 : 220;
                    using (Pen dp = new Pen(Color.FromArgb(150, shade, shade, shade), 1.4f))
                    {
                        dp.DashStyle = DashStyle.Dash;
                        g.DrawLine(dp, _lyricsBgSwatch.X + 4f, _lyricsBgSwatch.Bottom - 5f, _lyricsBgSwatch.Right - 4f, _lyricsBgSwatch.Y + 5f);
                    }
                }
                using (Pen spen = new Pen(Color.FromArgb(150, 255, 255, 255), 1.1f))
                    g.DrawPath(spen, swp);
                using (Pen sdp = new Pen(Color.FromArgb(70, 15, 23, 42), 1f))
                    g.DrawPath(sdp, swp);
            }
            using (StringFormat cf3 = new StringFormat())
            {
                cf3.LineAlignment = StringAlignment.Center;
                cf3.FormatFlags = StringFormatFlags.NoWrap;
                cf3.Trimming = StringTrimming.EllipsisCharacter;
                string bgState;
                if (bgMode == "transparent") bgState = "全透明 · 只保留文字/封面/控件（四种模式统一）";
                else if (bgMode == "custom") bgState = "自定义 " + (cfg.BgHex ?? "#FFFFFF") + " · 不透明度 " + bgStoredOp + "%";
                else bgState = "液态玻璃 · 关透明时自动贴合原任务栏 · 不透明度 " + bgStoredOp + "%";
                using (SolidBrush cb3 = new SolidBrush(Muted))
                    g.DrawString(bgState, _fHint, cb3, new RectangleF(_lyricsBgSwatch.Right + 8f, card.Y + 242f, card.Right - 24f - (_lyricsBgSwatch.Right + 8f), 30f), cf3);
            }

            // 背景不透明度（液态玻璃与自定义背景均可调，0% = 全透明）
            DrawSettingLabel(g, "背景不透明度", card.X + 22f, card.Y + 282f, 94f, 30f);
            int bgOp = bgMode == "transparent" ? 0 : bgStoredOp;
            bool opEnabled = on && bgMode != "transparent";
            GlassUi.DrawGlassPanel(g, _lyricsBgOpPill, 15f, opEnabled ? 118 : 72, opEnabled ? 80 : 48, Color.White, false, 0, 0f);
            DrawStepperSymbol(g, _lyricsBgOpMinus, false, opEnabled ? HoverT("lybgop-") : 0f);
            DrawStepperSymbol(g, _lyricsBgOpPlus, true, opEnabled ? HoverT("lybgop+") : 0f);
            using (StringFormat cf4 = CenterFormat(true))
            using (SolidBrush vb = new SolidBrush(opEnabled ? AccentDeep : Muted))
                g.DrawString(bgOp + "%", _fThVal, vb, new RectangleF(_lyricsBgOpPill.X + 34f, _lyricsBgOpPill.Y, _lyricsBgOpPill.Width - 68f, _lyricsBgOpPill.Height), cf4);
            using (StringFormat hf = new StringFormat())
            {
                hf.LineAlignment = StringAlignment.Center;
                hf.FormatFlags = StringFormatFlags.NoWrap;
                hf.Trimming = StringTrimming.EllipsisCharacter;
                string opInfo = bgMode == "transparent" ? "全透明" : "0–100%";
                using (SolidBrush hb = new SolidBrush(Muted))
                    g.DrawString(opInfo, _fHint, hb, new RectangleF(_lyricsBgOpPlus.Right + 10f, card.Y + 282f, 78f, 30f), hf);
            }

            // v18.68.10：点击内嵌媒体卡弹出的深色液态玻璃迷你播放器透明度
            DrawSettingLabel(g, "弹窗不透明度", card.X + 372f, card.Y + 282f, 100f, 30f);
            int popOp = Math.Max(0, Math.Min(100, cfg.PopupOpacity));
            bool popEnabled = on;
            GlassUi.DrawGlassPanel(g, _lyricsPopOpPill, 15f, popEnabled ? 118 : 72, popEnabled ? 80 : 48, Color.White, false, 0, 0f);
            DrawStepperSymbol(g, _lyricsPopOpMinus, false, popEnabled ? HoverT("lypopop-") : 0f);
            DrawStepperSymbol(g, _lyricsPopOpPlus, true, popEnabled ? HoverT("lypopop+") : 0f);
            using (StringFormat cfp = CenterFormat(true))
            using (SolidBrush vp = new SolidBrush(popEnabled ? AccentDeep : Muted))
                g.DrawString(popOp + "%", _fThVal, vp, new RectangleF(_lyricsPopOpPill.X + 34f, _lyricsPopOpPill.Y, _lyricsPopOpPill.Width - 68f, _lyricsPopOpPill.Height), cfp);
            using (StringFormat hfp = new StringFormat())
            {
                hfp.LineAlignment = StringAlignment.Center;
                hfp.FormatFlags = StringFormatFlags.NoWrap;
                hfp.Trimming = StringTrimming.EllipsisCharacter;
                using (SolidBrush hb = new SolidBrush(Muted))
                    g.DrawString("深色液态玻璃", _fHint, hb, new RectangleF(_lyricsPopOpPill.Right + 10f, card.Y + 282f, card.Right - 24f - (_lyricsPopOpPill.Right + 10f), 30f), hfp);
            }

            // 文字配色：自动 / 深色字 / 白色字
            DrawSettingLabel(g, "文字配色", card.X + 22f, card.Y + 322f, 94f, 30f);
            string tm = TaskbarLyricsConfig.NormalizeTextMode(cfg.TextMode);
            GlassUi.DrawGlassButton(g, _lyricsTextAuto, "自动", _fButton,
                on && _hoverKey == "lytxtauto", on && _pressedKey == "lytxtauto", tm == "auto" && on, false, on, on ? HoverT("lytxtauto") : 0f);
            GlassUi.DrawGlassButton(g, _lyricsTextDark, "深色字", _fButton,
                on && _hoverKey == "lytxtdark", on && _pressedKey == "lytxtdark", tm == "dark" && on, false, on, on ? HoverT("lytxtdark") : 0f);
            GlassUi.DrawGlassButton(g, _lyricsTextLight, "白色字", _fButton,
                on && _hoverKey == "lytxtlight", on && _pressedKey == "lytxtlight", tm == "light" && on, false, on, on ? HoverT("lytxtlight") : 0f);
            using (StringFormat hf2 = new StringFormat())
            {
                hf2.LineAlignment = StringAlignment.Center;
                hf2.FormatFlags = StringFormatFlags.NoWrap;
                hf2.Trimming = StringTrimming.EllipsisCharacter;
                string tInfo = tm == "auto"
                    ? "按背景与壁纸明暗自动取深/白字，透明时加描边阴影"
                    : (tm == "dark" ? "固定深色文字，适合浅色壁纸/浅色自定义背景" : "固定白色文字，适合深色壁纸/深色自定义背景");
                using (SolidBrush hb2 = new SolidBrush(Muted))
                    g.DrawString(tInfo, _fHint, hb2, new RectangleF(_lyricsTextLight.Right + 10f, card.Y + 322f, card.Right - 24f - (_lyricsTextLight.Right + 10f), 30f), hf2);
            }

            // 悬浮位置：鼠标穿透锁定开关 + 一键恢复默认位置（歌词条默认停靠任务栏内）；穿透状态下支持按住 Alt 拖动歌词
            DrawSettingLabel(g, "悬浮位置", card.X + 22f, card.Y + 362f, 94f, 30f);
            GlassUi.DrawGlassButton(g, _lyricsFloatLock, cfg.Locked ? "鼠标穿透 · 已锁定" : "鼠标穿透", _fButton,
                floatMode && _hoverKey == "lyfloatlock", floatMode && _pressedKey == "lyfloatlock", floatMode && cfg.Locked, false, floatMode, floatMode ? HoverT("lyfloatlock") : 0f);
            string fsNow = TaskbarLyricsConfig.NormalizeFloatStyle(cfg.FloatStyle);
            string resetLabel = fsNow == "bar" ? "回到任务栏" : (fsNow == "panel" ? "停靠任务栏" : "恢复默认");
            GlassUi.DrawGlassButton(g, _lyricsFloatReset, resetLabel, _fButton,
                floatMode && _hoverKey == "lyfloatreset", floatMode && _pressedKey == "lyfloatreset", false, false, floatMode, floatMode ? HoverT("lyfloatreset") : 0f);
            using (StringFormat hf3 = new StringFormat())
            {
                hf3.LineAlignment = StringAlignment.Center;
                hf3.FormatFlags = StringFormatFlags.NoWrap;
                hf3.Trimming = StringTrimming.EllipsisCharacter;
                string posInfo = !floatMode
                    ? "切到「悬浮歌词」后可调整位置与鼠标穿透"
                    : (cfg.Locked ? "穿透中 · 按住 Alt 拖动自定义" : (fsNow == "panel" ? "拖动胶囊或展开面板到任意位置" : "直接拖动到桌面任意位置"));
                using (SolidBrush hb3 = new SolidBrush(Muted))
                    g.DrawString(posInfo, _fHint, hb3, new RectangleF(_lyricsFloatReset.Right + 10f, card.Y + 362f, card.Right - 24f - (_lyricsFloatReset.Right + 10f), 30f), hf3);
            }

            // v18.63：歌词卡片底部总开关（与「任务栏与低电量提醒」里的开关共用同一配置）
            using (Pen p = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                g.DrawLine(p, card.X + 22f, card.Y + 402f, card.Right - 22f, card.Y + 402f);
            DrawToggleRow(g, _toggleRow8, _switch8, 8, "启用任务栏歌词与播放控制（任务栏胶囊 / 灵动岛 / 悬浮歌词）");
            using (SolidBrush hb = new SolidBrush(Muted))
                g.DrawString("灵动岛面板：点击胶囊弹簧展开，移开或点别处收起；底部可切换任务栏胶囊/悬浮球，胶囊和展开面板都可拖到桌面任意位置", _fHint, hb, new PointF(card.X + 24f, card.Y + 448f));
        }

        private void DrawStepperSymbol(Graphics g, RectangleF r, bool plus, float hoverT)
        {
            float ht = Clamp01(hoverT);
            if (ht > 0.01f)
            {
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(r.X + 2f, r.Y + 2f, r.Width - 4f, r.Height - 4f), 14f))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)Math.Round(80 * ht), 255, 255, 255)))
                    g.FillPath(hb, hp);
            }
            GlassUi.DrawStepGlyph(g, r, plus, true);
        }

        private void DrawDisplayCard(Graphics g)
        {
            RectangleF card = _cardDisplay;
            GlassUi.DrawGlassPanel(g, card, 20f, 190, 146, Color.White, true, 58, 7f);
            DrawCardHeader(g, card, "状态栏与主界面显示", "按优先级保留，超出自动折叠", true);

            AppConfig c = _state.Config;
            float row1Y = card.Y + 44f, row2Y = card.Y + 82f, row3Y = card.Y + 121f, row4Y = card.Y + 159f;

            DrawSettingLabel(g, "任务栏最多显示", card.X + 22f, row1Y, 126f, 30f);
            DrawCountStepper(g, new RectangleF(card.X + 152f, row1Y, 30f, 30f), new RectangleF(card.X + 182f, row1Y, 96f, 30f),
                new RectangleF(card.X + 248f, row1Y, 30f, 30f), c.StripMaxDevices, "strip");
            DrawRowHint(g, "超出的设备不在状态栏显示，优先保留优先设备", card.X + 294f, row1Y, card.Width - 316f);

            DrawSettingLabel(g, "主界面默认显示", card.X + 22f, row2Y, 126f, 30f);
            DrawCountStepper(g, new RectangleF(card.X + 152f, row2Y, 30f, 30f), new RectangleF(card.X + 182f, row2Y, 96f, 30f),
                new RectangleF(card.X + 248f, row2Y, 30f, 30f), c.MainMaxDevices, "main");
            DrawRowHint(g, "超出部分在列表底部折叠，点击即可展开 / 收起", card.X + 294f, row2Y, card.Width - 316f);

            DrawSettingLabel(g, "优先显示类型", card.X + 22f, row3Y, 120f, 28f);
            string curKind = DeviceDisplayRules.NormalizeKind(c.PriorityDeviceKind);
            for (int i = 0; i < DeviceDisplayRules.KindOptions.Length && i < _kindHits.Count; i++)
            {
                DeviceDisplayRules.KindOption opt = DeviceDisplayRules.KindOptions[i];
                bool sel = opt.Key == curKind;
                string k = "kind" + i;
                GlassUi.DrawGlassButton(g, _kindHits[i], opt.Label, _fButton, _hoverKey == k, _pressedKey == k, sel, false, true, HoverT(k));
            }
            DrawRowHint(g, "未指定设备时，优先类型排在前面", card.X + 544f, row3Y, card.Width - 566f);

            DrawSettingLabel(g, "指定优先设备", card.X + 22f, row4Y, 120f, 30f);
            GlassUi.DrawGlassPanel(g, _prioPill, 15f, 112, 76, Color.White, false, 0, 0f);
            DrawChevronGlyph(g, _prioPrev, true, HoverT("prio-"));
            DrawChevronGlyph(g, _prioNext, false, HoverT("prio+"));
            string prioText = "自动（跟随类型与播放设备）";
            if (!string.IsNullOrEmpty(c.PriorityDeviceKey))
            {
                prioText = c.PriorityDeviceKey;
                List<DeviceState> snap = _state.Snapshot();
                for (int i = 0; i < snap.Count; i++)
                {
                    if (snap[i] != null && string.Equals(snap[i].Key, c.PriorityDeviceKey, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(snap[i].Name))
                    { prioText = snap[i].Name; break; }
                }
            }
            using (StringFormat cf = CenterFormat(true))
            using (SolidBrush pb = new SolidBrush(AccentDeep))
                g.DrawString(prioText, _fBody, pb, new RectangleF(_prioPill.X + 24f, _prioPill.Y, _prioPill.Width - 48f, _prioPill.Height), cf);
            DrawRowHint(g, "点击箭头切换，选择「自动」恢复默认", card.X + 478f, row4Y, card.Width - 500f);
        }

        private void DrawTaskbarCard(Graphics g)
        {
            RectangleF card = _cardTaskbar;
            GlassUi.DrawGlassPanel(g, card, 20f, 190, 146, Color.White, true, 58, 7f);
            TaskbarTransparencyConfig tb = EnsureTaskbarConfig();
            DrawCardHeader(g, card, "任务栏透明度", _tbStatusText, true);

            DrawToggleRow(g, _toggleRow4, _switch4, 4, "启用任务栏透明引擎（自研内嵌）");
            DrawToggleRow(g, _toggleRow5, _switch5, 5, "隐藏任务栏边框线");

            bool enabled = tb.Enabled;
            DrawSettingLabel(g, "状态场景", card.X + 22f, card.Y + 80f, 78f, 30f);
            for (int i = 0; i < TaskbarEngine.States.Length && i < _tbStateHits.Count; i++)
            {
                string key = "tbst" + i;
                bool sel = _selectedTbState == i;
                GlassUi.DrawGlassButton(g, _tbStateHits[i], TaskbarEngine.States[i].ShortLabel, _fButton,
                    enabled && _hoverKey == key, enabled && _pressedKey == key, sel, false, enabled, enabled ? HoverT(key) : 0f);
                if (enabled && !sel && i == _tbActiveStateIndex)
                {
                    // v18.68.11：当前正在生效的状态加蓝色描边 + 圆点强调，避免用户选中其它场景后修改外观、
                    // 却因当前场景未变而以为整个模块没有反应。
                    RectangleF ar = _tbStateHits[i];
                    ar.Inflate(-0.8f, -0.8f);
                    using (GraphicsPath ap = GlassUi.Round(ar, 15f))
                    using (Pen ab = new Pen(Color.FromArgb(210, GlassUi.Current.PrimaryDeep), 1.7f))
                        g.DrawPath(ab, ap);
                    using (SolidBrush db = new SolidBrush(Color.FromArgb(235, GlassUi.Current.PrimaryDeep)))
                        g.FillEllipse(db, _tbStateHits[i].X + _tbStateHits[i].Width - 10f, _tbStateHits[i].Y + 5f, 5f, 5f);
                }
            }

            TaskbarStateSetting cur = SelectedTaskbarSetting();
            string curMode = TaskbarEngine.NormalizeMode(cur.Mode);
            DrawSettingLabel(g, "外观模式", card.X + 22f, card.Y + 118f, 78f, 30f);
            for (int i = 0; i < TaskbarEngine.ModeKeys.Length && i < _tbModeHits.Count; i++)
            {
                string mkey = TaskbarEngine.ModeKeys[i];
                string label = TaskbarEngine.ModeLabels[i];
                bool modeEnabled = enabled && (mkey != "blur" || TaskbarEngine.BlurSupported);
                bool sel = string.Equals(curMode, mkey, StringComparison.OrdinalIgnoreCase);
                string hk = "tbmode" + i;
                GlassUi.DrawGlassButton(g, _tbModeHits[i], label, _fButton,
                    modeEnabled && _hoverKey == hk, modeEnabled && _pressedKey == hk, sel, false, modeEnabled, modeEnabled ? HoverT(hk) : 0f);
            }

            Color rgb = TaskbarEngine.ParseRgbColor(cur.Color);
            int pct = TaskbarEngine.ColorAlphaPercent(cur.Color);
            bool colorEditable = enabled && curMode != "normal";
            bool opacityEditable = enabled && curMode != "normal" && curMode != "opaque";
            DrawSettingLabel(g, "颜色与透明度", card.X + 22f, card.Y + 156f, 98f, 30f);
            GlassUi.DrawGlassButton(g, _tbColorBtn, "选择颜色…", _fButton,
                colorEditable && _hoverKey == "tbcolor", colorEditable && _pressedKey == "tbcolor", false, false, colorEditable, colorEditable ? HoverT("tbcolor") : 0f);
            RectangleF swatch = new RectangleF(_tbColorBtn.Right + 10f, card.Y + 160f, 22f, 22f);
            using (GraphicsPath swp = GlassUi.Round(swatch, 6f))
            {
                using (SolidBrush sb = new SolidBrush(enabled ? Color.FromArgb(255, rgb.R, rgb.G, rgb.B) : Color.FromArgb(255, 203, 213, 225)))
                    g.FillPath(sb, swp);
                using (Pen spen = new Pen(Color.FromArgb(150, 255, 255, 255), 1.1f))
                    g.DrawPath(spen, swp);
                using (Pen sdp = new Pen(Color.FromArgb(70, 15, 23, 42), 1f))
                    g.DrawPath(sdp, swp);
            }
            GlassUi.DrawGlassPanel(g, _tbOpPill, 15f, opacityEditable ? 118 : 72, opacityEditable ? 80 : 48, Color.White, false, 0, 0f);
            DrawStepperSymbol(g, _tbOpMinus, false, opacityEditable ? HoverT("tbop-") : 0f);
            DrawStepperSymbol(g, _tbOpPlus, true, opacityEditable ? HoverT("tbop+") : 0f);
            using (StringFormat cf = CenterFormat(true))
            using (SolidBrush vb = new SolidBrush(opacityEditable ? AccentDeep : Muted))
                g.DrawString(pct + "%", _fThVal, vb, new RectangleF(_tbOpPill.X + 34f, _tbOpPill.Y, _tbOpPill.Width - 68f, _tbOpPill.Height), cf);

            string colorInfo;
            if (!enabled) colorInfo = "开启任务栏透明引擎后生效";
            else if (curMode == "normal") colorInfo = TaskbarEngine.FormatRgbHex(cur.Color) + " · Normal 使用系统默认外观";
            else if (curMode == "opaque") colorInfo = TaskbarEngine.FormatRgbHex(cur.Color) + " · Opaque 实色（固定不透明）";
            else if (curMode == "clear") colorInfo = TaskbarEngine.FormatRgbHex(cur.Color) + " · Clear 全透明（0% 完全透视）";
            else colorInfo = TaskbarEngine.FormatRgbHex(cur.Color) + " · 不透明度 " + pct + "%";
            using (StringFormat hf = new StringFormat())
            {
                hf.LineAlignment = StringAlignment.Center;
                hf.FormatFlags = StringFormatFlags.NoWrap;
                hf.Trimming = StringTrimming.EllipsisCharacter;
                using (SolidBrush hb = new SolidBrush(Muted))
                    g.DrawString(colorInfo, _fHint, hb, new RectangleF(_tbOpPill.Right + 12f, card.Y + 156f, card.Right - 22f - (_tbOpPill.Right + 12f), 30f), hf);
            }

            // v18.48：系统托盘（时间/日期/输入法/网络音量等）文字与图标配色
            string trayMode = TaskbarEngine.NormalizeTrayColorMode(tb.TrayColorMode);
            DrawSettingLabel(g, "托盘配色", card.X + 22f, card.Y + 192f, 78f, 30f);
            GlassUi.DrawGlassButton(g, _tbTraySystem, "自动适配", _fButton,
                enabled && _hoverKey == "tbtraysys", enabled && _pressedKey == "tbtraysys", trayMode == "auto" && enabled, false, enabled, enabled ? HoverT("tbtraysys") : 0f);
            GlassUi.DrawGlassButton(g, _tbTrayLight, "浅色", _fButton,
                enabled && _hoverKey == "tbtraylight", enabled && _pressedKey == "tbtraylight", trayMode == "light" && enabled, false, enabled, enabled ? HoverT("tbtraylight") : 0f);
            GlassUi.DrawGlassButton(g, _tbTrayDark, "深色", _fButton,
                enabled && _hoverKey == "tbtraydark", enabled && _pressedKey == "tbtraydark", trayMode == "dark" && enabled, false, enabled, enabled ? HoverT("tbtraydark") : 0f);
            GlassUi.DrawGlassButton(g, _tbTrayPick, "自定义…", _fButton,
                enabled && _hoverKey == "tbtraypick", enabled && _pressedKey == "tbtraypick", trayMode == "custom" && enabled, false, enabled, enabled ? HoverT("tbtraypick") : 0f);
            Color traySw = Color.FromArgb(255, 148, 163, 184);
            if (trayMode == "auto") traySw = TaskbarEngine.ParseRgbColor(TaskbarEngine.ResolveTrayRgbHex(tb) + "FF");
            else if (trayMode == "light") traySw = Color.FromArgb(255, 242, 247, 255);
            else if (trayMode == "dark") traySw = Color.FromArgb(255, 15, 23, 42);
            else if (trayMode == "custom") traySw = TaskbarEngine.ParseRgbColor(TaskbarEngine.ResolveTrayRgbHex(tb) + "FF");
            using (GraphicsPath swp = GlassUi.Round(_tbTraySwatch, 6f))
            {
                using (SolidBrush sb = new SolidBrush(enabled ? traySw : Color.FromArgb(255, 203, 213, 225)))
                    g.FillPath(sb, swp);
                using (Pen spen = new Pen(Color.FromArgb(150, 255, 255, 255), 1.1f))
                    g.DrawPath(spen, swp);
                using (Pen sdp = new Pen(Color.FromArgb(70, 15, 23, 42), 1f))
                    g.DrawPath(sdp, swp);
            }
            string trayInfo;
            if (!enabled) trayInfo = "开启任务栏透明引擎后生效";
            else if (trayMode == "auto") trayInfo = "自动 " + TaskbarEngine.ResolveTrayRgbHex(tb) + " · 随背景明暗切换冷白 / 深色";
            else if (trayMode == "light") trayInfo = "浅色 " + TaskbarEngine.ResolveTrayRgbHex(tb) + " · 作用于时间、日期、输入法与托盘图标";
            else if (trayMode == "dark") trayInfo = "深色 " + TaskbarEngine.ResolveTrayRgbHex(tb) + " · 作用于时间、日期、输入法与托盘图标";
            else trayInfo = "自定义 " + TaskbarEngine.ResolveTrayRgbHex(tb) + " · 作用于时间、日期、输入法与托盘图标";
            using (StringFormat hf2 = new StringFormat())
            {
                hf2.LineAlignment = StringAlignment.Center;
                hf2.FormatFlags = StringFormatFlags.NoWrap;
                hf2.Trimming = StringTrimming.EllipsisCharacter;
                using (SolidBrush hb2 = new SolidBrush(Muted))
                    g.DrawString(trayInfo, _fHint, hb2, new RectangleF(_tbTraySwatch.Right + 10f, card.Y + 192f, card.Right - 22f - (_tbTraySwatch.Right + 10f), 30f), hf2);
            }

            string note = "每个状态场景可分别设置外观，修改后立即生效；动态优先级：省电 > 任务视图 > 开始菜单 > 搜索 > 最大化 > 有可见窗口 > 桌面。Normal 系统默认 · Clear 透明（默认 0% 完全透视，可加淡色）· Opaque 实色（固定 100%）· Acrylic 毛玻璃（默认 80%，可调）；托盘配色默认自动适配壁纸明暗，让透明任务栏下的系统时间、输入法与图标保持清晰，也可手动指定浅色 / 深色 / 自定义颜色。";
            bool editingOtherState = enabled && _selectedTbState != _tbActiveStateIndex
                && _selectedTbState >= 0 && _selectedTbState < TaskbarEngine.States.Length
                && _tbActiveStateIndex >= 0 && _tbActiveStateIndex < TaskbarEngine.States.Length;
            if (editingOtherState)
            {
                string editLabel = TaskbarEngine.States[_selectedTbState].ShortLabel;
                string activeLabel = TaskbarEngine.States[_tbActiveStateIndex].ShortLabel;
                note = "正在编辑「" + editLabel + "」场景，而当前实际状态是「" + activeLabel + "」。这里的修改只作用于「" + editLabel + "」，不会改变当前「" + activeLabel + "」的外观；点击上方蓝框标出的「" + activeLabel + "」可切回当前场景并立即看到效果。";
            }
            if (TaskbarEngine.IsConflictingToolRunning())
                note = "注意：检测到 TranslucentTB 正在运行，它可能覆盖掌外的任务栏透明效果，建议先退出 TranslucentTB 再使用。修改后立即生效。";
            GlassUi.DrawWrappedNote(g, note, _fHint, editingOtherState ? AccentDeep : Muted, new RectangleF(card.X + 24f, card.Y + 236f, card.Width - 48f, 56f));
        }

        private void DrawSettingLabel(Graphics g, string text, float x, float y, float w, float h)
        {
            using (StringFormat lf = new StringFormat())
            {
                lf.LineAlignment = StringAlignment.Center;
                lf.FormatFlags = StringFormatFlags.NoWrap;
                lf.Trimming = StringTrimming.EllipsisCharacter;
                using (SolidBrush lb = new SolidBrush(SoftInk))
                    g.DrawString(text, _fThLabel, lb, new RectangleF(x, y, w, h), lf);
            }
        }

        private void DrawRowHint(Graphics g, string text, float x, float y, float w)
        {
            using (StringFormat hf = new StringFormat())
            {
                hf.LineAlignment = StringAlignment.Center;
                hf.FormatFlags = StringFormatFlags.NoWrap;
                hf.Trimming = StringTrimming.EllipsisCharacter;
                using (SolidBrush hb = new SolidBrush(Muted))
                    g.DrawString(text, _fHint, hb, new RectangleF(x, y, w, 30f), hf);
            }
        }

        private void DrawCountStepper(Graphics g, RectangleF minus, RectangleF pill, RectangleF plus, int value, string prefix)
        {
            GlassUi.DrawGlassPanel(g, pill, 15f, 118, 80, Color.White, false, 0, 0f);
            DrawStepperSymbol(g, minus, false, HoverT(prefix + "-"));
            DrawStepperSymbol(g, plus, true, HoverT(prefix + "+"));
            using (StringFormat cf = CenterFormat(true))
            using (SolidBrush vb = new SolidBrush(AccentDeep))
                g.DrawString(DeviceDisplayRules.FormatCount(value), _fThVal, vb, new RectangleF(pill.X + 26f, pill.Y, pill.Width - 52f, pill.Height), cf);
        }

        private void DrawChevronGlyph(Graphics g, RectangleF r, bool left, float hoverT)
        {
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            float ht = Clamp01(hoverT);
            if (ht > 0.01f)
            {
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(r.X + 1f, r.Y + 1f, r.Width - 2f, r.Height - 2f), 14f))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)Math.Round(72 * ht), 255, 255, 255)))
                    g.FillPath(hb, hp);
            }
            using (Pen p = new Pen(Color.FromArgb(235, AccentDeep), 1.8f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                float dx = left ? 2.3f : -2.3f;
                g.DrawLines(p, new PointF[] { new PointF(cx + dx, cy - 4.6f), new PointF(cx - dx, cy), new PointF(cx + dx, cy + 4.6f) });
            }
        }

        private void DrawAudioCard(Graphics g)
        {
            RectangleF card = _cardAudio;
            GlassUi.DrawGlassPanel(g, card, 20f, 190, 146, Color.White, true, 58, 7f);
            DrawCardHeader(g, card, "音频播放输出", "选择由哪台设备播放，状态栏同步显示当前输出", true);

            if (_audioEndpoints.Count == 0)
            {
                using (SolidBrush hb = new SolidBrush(Muted))
                    g.DrawString("当前没有可用的 Windows 播放设备（请先连接耳机 / 音响或开启系统音频输出）。", _fHint, hb,
                        new RectangleF(card.X + 22f, card.Y + 46f, card.Width - 44f, 30f));
                return;
            }
            string defaultName = "";
            for (int i = 0; i < _audioEndpoints.Count && i < _audioHits.Count; i++)
            {
                AudioOutputDevice ep = _audioEndpoints[i];
                string key = "audio" + i;
                string label = (ep.IsDefault ? "默认 · " : "") + ep.Name;
                GlassUi.DrawGlassButton(g, _audioHits[i], label, _fButton, _hoverKey == key, _pressedKey == key, ep.IsDefault, false, true, HoverT(key));
                if (ep.IsDefault) defaultName = ep.Name;
            }

            bool flash = _audioMsgUntilMs > 0 && _sw.Elapsed.TotalMilliseconds < _audioMsgUntilMs;
            string status = flash && !string.IsNullOrEmpty(_audioMsg)
                ? _audioMsg
                : ("当前默认播放：" + (string.IsNullOrEmpty(defaultName) ? "未识别" : defaultName) + " · 切换后立即生效");
            int rows = Math.Max(1, (_audioEndpoints.Count + 1) / 2);
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush sb = new SolidBrush(flash ? AccentDeep : Muted))
                    g.DrawString(status, _fHint, sb, new RectangleF(card.X + 22f, card.Y + 44f + rows * 38f + 2f, card.Width - 44f, 20f), sf);
            }
        }

        private void DrawLookCard(Graphics g)
        {
            RectangleF card = _cardLook;
            GlassUi.DrawGlassPanel(g, card, 20f, 190, 146, Color.White, true, 58, 7f);
            DrawCardHeader(g, card, "外观", "主题色与背景图全局生效", true);

            GlassTheme theme = GlassUi.Current;
            using (StringFormat lf = CenterFormat(true))
            using (SolidBrush lb = new SolidBrush(SoftInk))
                g.DrawString("主题色", _fThLabel, lb, new RectangleF(card.X + 22f, card.Y + 48f, 70f, 26f), lf);
            for (int i = 0; i < GlassUi.Themes.Length && i < _themeHits.Count; i++)
            {
                GlassTheme th = GlassUi.Themes[i];
                RectangleF sr = _themeHits[i];
                bool selected = string.Equals(theme.Key, th.Key, StringComparison.OrdinalIgnoreCase);
                float hov = HoverT("theme" + i);
                float grow = hov * 1.5f;
                RectangleF cr = new RectangleF(sr.X - grow, sr.Y - grow, sr.Width + grow * 2f, sr.Height + grow * 2f);
                if (selected)
                {
                    using (Pen rp = new Pen(Color.FromArgb(220, th.PrimaryDeep), 1.8f))
                        g.DrawEllipse(rp, cr.X - 4.5f, cr.Y - 4.5f, cr.Width + 9f, cr.Height + 9f);
                }
                using (GraphicsPath cp = new GraphicsPath())
                {
                    cp.AddEllipse(cr);
                    using (LinearGradientBrush cb = new LinearGradientBrush(cr, th.Primary, th.PrimarySecond, 55f))
                        g.FillPath(cb, cp);
                    using (Pen ep = new Pen(Color.FromArgb(140, 255, 255, 255), 1f))
                        g.DrawEllipse(ep, cr.X + 0.5f, cr.Y + 0.5f, cr.Width - 1f, cr.Height - 1f);
                }
                if (selected)
                    IconPainter.DrawCheck(g, new RectangleF(sr.X + 5.5f, sr.Y + 5.5f, 15f, 15f), Color.White, 2.0f);
            }
            using (SolidBrush nb = new SolidBrush(Muted))
                g.DrawString("当前：" + theme.Name, _fSmall, nb, new PointF(card.X + 332f, card.Y + 50f));

            using (StringFormat lf = CenterFormat(true))
            using (SolidBrush lb = new SolidBrush(SoftInk))
                g.DrawString("背景图", _fThLabel, lb, new RectangleF(card.X + 22f, card.Y + 88f, 70f, 30f), lf);
            GlassUi.DrawGlassButton(g, _btnBgUpload, "上传背景图…", _fButton, _hoverKey == "bgup", _pressedKey == "bgup", false, false, true, HoverT("bgup"));
            bool hasBg = !string.IsNullOrEmpty(_state.Config.BackgroundFile);
            GlassUi.DrawGlassButton(g, _btnBgReset, "恢复默认", _fButton, hasBg && _hoverKey == "bgreset", hasBg && _pressedKey == "bgreset", false, false, hasBg, hasBg ? HoverT("bgreset") : 0f);
            string bgText = GlassUi.HasCustomBackground ? ("当前：自定义（" + Path.GetFileName(GlassUi.BackgroundPath) + "）") : "当前：默认（桌面壁纸磨砂）";
            using (StringFormat hf = new StringFormat())
            {
                hf.Trimming = StringTrimming.EllipsisCharacter;
                hf.FormatFlags = StringFormatFlags.NoWrap;
                hf.LineAlignment = StringAlignment.Center;
                using (SolidBrush hb = new SolidBrush(Muted))
                    g.DrawString(bgText, _fHint, hb, new RectangleF(card.X + 330f, card.Y + 88f, card.Width - 352f, 30f), hf);
            }
        }

        private void DrawDriverCard(Graphics g)
        {
            RectangleF card = _cardDriver;
            GlassUi.DrawGlassPanel(g, card, 20f, 190, 146, Color.White, true, 58, 7f);
            DrawCardHeader(g, card, "驱动与数据", "驱动信息包可跨电脑导入使用", false);

            GlassUi.DrawGlassButton(g, _btnExportPack, "导出驱动信息", _fButton, _hoverKey == "exportpack", _pressedKey == "exportpack", false, false, true, HoverT("exportpack"));
            GlassUi.DrawGlassButton(g, _btnImportPack, "导入驱动信息", _fButton, _hoverKey == "importpack", _pressedKey == "importpack", false, false, true, HoverT("importpack"));
            string checkText = _driverChecking ? "检查中…" : "检查驱动更新";
            GlassUi.DrawGlassButton(g, _btnDriverCheck, checkText, _fButton, _hoverKey == "drvcheck", _pressedKey == "drvcheck", false, false, !_driverChecking, _driverChecking ? 0f : HoverT("drvcheck"));
            GlassUi.DrawGlassButton(g, _btnCleanData, "清理无用数据", _fButton, _hoverKey == "cleandata", _pressedKey == "cleandata", false, true, true, HoverT("cleandata"));
            GlassUi.DrawGlassButton(g, _btnFolder, "打开数据文件夹", _fButton, _hoverKey == "folder", _pressedKey == "folder", false, false, true, HoverT("folder"));
            GlassUi.DrawGlassButton(g, _btnExit, "退出程序", _fButton, _hoverKey == "exit", _pressedKey == "exit", false, true, true, HoverT("exit"));

            using (StringFormat df = new StringFormat())
            {
                df.Trimming = StringTrimming.EllipsisCharacter;
                df.FormatFlags = StringFormatFlags.NoWrap;
                df.LineAlignment = StringAlignment.Center;
                using (SolidBrush db = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
                    g.DrawString(_driverStatus, _fHint, db, new RectangleF(card.X + 22f, card.Y + 72f, card.Width - 44f, 17f), df);
                string lastCheck = string.IsNullOrEmpty(_state.Config.LastDriverCheckUtc)
                    ? "驱动更新：尚未联网检查"
                    : "上次检查：" + _state.Config.LastDriverCheckStatus;
                using (SolidBrush db2 = new SolidBrush(Muted))
                    g.DrawString(lastCheck, _fHint, db2, new RectangleF(card.X + 22f, card.Y + 89f, card.Width - 44f, 16f), df);
            }

            string hub = "内置驱动：前行者 / EWEADN、华为（CD26 SE / 星跃 GT）、Compx；蓝牙设备同步 Windows 电池。\r\n"
                + "兼容参考：BatteryHub / HeadsetControl 4.3（耳机电量/部分控制）+ 品牌官方入口（罗技、雷蛇、ROG、VGN/VXE、迈从、狼蛛、前行者、黑爵、达尔优、雷柏、Wooting、Keychron 等）。";
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(255, 30, 41, 59)))
            using (StringFormat hsf = new StringFormat())
            {
                hsf.Trimming = StringTrimming.EllipsisCharacter;
                hsf.FormatFlags = StringFormatFlags.LineLimit;
                g.DrawString(hub, _fHub, hb, new RectangleF(card.X + 22f, card.Y + 107f, card.Width - 44f, 32f), hsf);
            }
        }

        private static Bitmap LoadEmbeddedBitmap(string resourceName)
        {
            try
            {
                using (Stream s = typeof(SettingsForm).Assembly.GetManifestResourceStream(resourceName))
                {
                    if (s == null) return null;
                    using (Image tmp = Image.FromStream(s))
                        return new Bitmap(tmp);
                }
            }
            catch { return null; }
        }

        private static void DrawRoundedImage(Graphics g, Image img, RectangleF rect, float radius)
        {
            if (img == null) return;
            GraphicsState st = g.Save();
            try
            {
                using (GraphicsPath clip = GlassUi.Round(rect, radius))
                {
                    g.SetClip(clip, CombineMode.Intersect);
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(img, Rectangle.Round(rect), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
                    }
                }
            }
            finally { g.Restore(st); }
        }

        private void DrawAboutCard(Graphics g)
        {
            RectangleF card = _cardAbout;
            if (card.Height <= 0f) return;
            GlassUi.DrawGlassPanel(g, card, 20f, 190, 146, Color.White, true, 58, 7f);
            DrawCardHeader(g, card, "关于掌外", "绿色免安装 · 感谢使用", false);

            // 品牌信息面板
            RectangleF hero = new RectangleF(card.X + 22f, card.Y + 46f, card.Width - 44f, 86f);
            GlassUi.DrawGlassPanel(g, hero, 16f, 128, 80, Color.White, false, 0, 0f);
            using (GraphicsPath hp = GlassUi.Round(new RectangleF(hero.X + 0.6f, hero.Y + 0.6f, hero.Width - 1.2f, hero.Height - 1.2f), 15.4f))
            using (Pen hb = new Pen(Color.FromArgb(145, 255, 255, 255), 1f))
                g.DrawPath(hb, hp);

            RectangleF logoRect = new RectangleF(hero.X + 16f, hero.Y + 15f, 56f, 56f);
            using (GraphicsPath lp = GlassUi.Round(logoRect, 15f))
            {
                using (SolidBrush lb = new SolidBrush(Color.FromArgb(240, 255, 255, 255)))
                    g.FillPath(lb, lp);
                GraphicsState ls = g.Save();
                g.SetClip(lp, CombineMode.Intersect);
                if (_aboutLogo != null)
                {
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(_aboutLogo, Rectangle.Round(new RectangleF(logoRect.X + 2f, logoRect.Y + 2f, logoRect.Width - 4f, logoRect.Height - 4f)), 0, 0, _aboutLogo.Width, _aboutLogo.Height, GraphicsUnit.Pixel, ia);
                    }
                }
                else
                {
                    using (StringFormat cf = CenterFormat(true))
                    using (SolidBrush tb = new SolidBrush(AccentDeep))
                        g.DrawString("掌", _fH2, tb, logoRect, cf);
                }
                g.Restore(ls);
                using (Pen lbp = new Pen(Color.FromArgb(70, 255, 255, 255), 1f)) g.DrawPath(lbp, lp);
            }

            float hx = hero.X + 88f;
            float hw = hero.Width - 104f;
            using (SolidBrush nb = new SolidBrush(Ink))
                g.DrawString("掌外 ZhangwaiHub", _fH2, nb, new PointF(hx, hero.Y + 10f));
            using (SolidBrush vb = new SolidBrush(Muted))
                g.DrawString("版本 " + AppUpdateService.CurrentVersion + " · Windows 10 / 11 · 个人开发者作品", _fSmall, vb, new PointF(hx, hero.Y + 34f));
            using (StringFormat tf = new StringFormat())
            {
                tf.Trimming = StringTrimming.EllipsisCharacter;
                tf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush tb = new SolidBrush(SoftInk))
                    g.DrawString("多品牌外设电量与控制 · 插件市场 · 任务栏透明引擎 · 任务栏歌词与灵动岛", _fBody, tb, new RectangleF(hx, hero.Y + 55f, hw, 22f), tf);
            }

            // 自动更新开关
            DrawToggleRow(g, _toggleRow9, _switch9, 9, "自动更新（后台检查并下载安装包，重启或下次启动时自动安装）");

            // 操作按钮
            bool aboutBusy = _aboutChecking || _aboutDownloading;
            string updateText = _aboutChecking ? "检查中…" : (_aboutDownloading ? "下载更新中…" : "检查软件更新");
            GlassUi.DrawGlassButton(g, _btnAboutUpdate, updateText, _fButton, _hoverKey == "aboutupdate", _pressedKey == "aboutupdate", true, false, !aboutBusy, aboutBusy ? 0f : HoverT("aboutupdate"));
            GlassUi.DrawGlassButton(g, _btnAboutFeedback, "问题反馈", _fButton, _hoverKey == "aboutfeedback", _pressedKey == "aboutfeedback", false, false, true, HoverT("aboutfeedback"));
            GlassUi.DrawGlassButton(g, _btnAboutSite, "访问官网", _fButton, _hoverKey == "aboutsite", _pressedKey == "aboutsite", false, false, true, HoverT("aboutsite"));
            GlassUi.DrawGlassButton(g, _btnAboutGithub, "GitHub", _fButton, _hoverKey == "aboutgithub", _pressedKey == "aboutgithub", false, false, true, HoverT("aboutgithub"));
            GlassUi.DrawGlassButton(g, _btnAboutGitee, "Gitee", _fButton, _hoverKey == "aboutgitee", _pressedKey == "aboutgitee", false, false, true, HoverT("aboutgitee"));

            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush sb = new SolidBrush(aboutBusy ? AccentDeep : Color.FromArgb(255, 51, 65, 85)))
                    g.DrawString(_aboutStatus, _fHint, sb, new RectangleF(card.X + 24f, card.Y + 222f, card.Width - 48f, 18f), sf);
            }
            {
                AppConfig cfg = _state.Config;
                string stats = AppUpdateService.FormatDownloadStats(cfg.AppUpdateTotalDownloads, cfg.AppUpdateLatestDownloads, cfg.AppUpdateStatsVersion,
                    cfg.AppUpdateStatsVersion.Length > 0 || cfg.AppUpdateTotalDownloads > 0 || cfg.AppUpdateLatestDownloads > 0);
                using (StringFormat sf2 = new StringFormat())
                {
                    sf2.Trimming = StringTrimming.EllipsisCharacter;
                    sf2.FormatFlags = StringFormatFlags.NoWrap;
                    sf2.LineAlignment = StringAlignment.Center;
                    using (SolidBrush stb = new SolidBrush(Color.FromArgb(255, 86, 104, 126)))
                        g.DrawString(stats, _fHint, stb, new RectangleF(card.X + 24f, card.Y + 242f, card.Width - 48f, 18f), sf2);
                }
            }

            using (Pen p = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                g.DrawLine(p, card.X + 22f, card.Y + 272f, card.Right - 22f, card.Y + 272f);

            // 感谢捐赠
            RectangleF chip = new RectangleF(card.X + 22f, card.Y + 282f, 88f, 26f);
            using (GraphicsPath cp = GlassUi.Round(chip, 13f))
            {
                using (SolidBrush cb = new SolidBrush(Color.FromArgb(34, GlassUi.Current.Primary)))
                    g.FillPath(cb, cp);
                using (Pen cpen = new Pen(Color.FromArgb(95, GlassUi.Current.Primary), 1f))
                    g.DrawPath(cpen, cp);
            }
            using (StringFormat cf = CenterFormat(true))
            using (SolidBrush ctb = new SolidBrush(AccentDeep))
                g.DrawString("感谢捐赠", _fButton, ctb, chip, cf);

            const float qrTile = 106f, qrGap = 10f;
            float qrTotal = qrTile * 2f + qrGap;
            float qrX = card.Right - 22f - qrTotal;
            float leftW = qrX - (card.X + 22f) - 18f;

            GlassUi.DrawWrappedNote(g, AboutThanksText, _fBody, SoftInk,
                new RectangleF(card.X + 22f, card.Y + 316f, leftW, 62f));
            GlassUi.DrawWrappedNote(g, AboutFeedbackText, _fSmall, Muted,
                new RectangleF(card.X + 22f, card.Y + 382f, leftW, 52f));

            float qrY = card.Y + 312f;
            DrawDonateTile(g, new RectangleF(qrX, qrY, qrTile, qrTile), _aboutQrWechat, "微信赞赏 · 感谢支持");
            DrawDonateTile(g, new RectangleF(qrX + qrTile + qrGap, qrY, qrTile, qrTile), _aboutQrAlipay, "支付宝 · 感谢支持");

            using (Pen p = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                g.DrawLine(p, card.X + 22f, card.Y + 452f, card.Right - 22f, card.Y + 452f);

            GlassUi.DrawWrappedNote(g, AboutDisclaimerText, _fHint, Muted,
                new RectangleF(card.X + 22f, card.Y + 464f, card.Width - 44f, 40f));
            using (SolidBrush cb = new SolidBrush(AccentDeep))
                g.DrawString("© 2026 掌外 ZhangwaiHub · 个人开发者作品 · 感谢每一位用户的支持与反馈", _fHint, cb, new PointF(card.X + 22f, card.Y + 510f));
        }

        private void DrawDonateTile(Graphics g, RectangleF tile, Image qr, string caption)
        {
            GlassUi.DrawGlassPanel(g, tile, 16f, 248, 236, Color.White, true, 24, 4f);
            RectangleF imgRect = new RectangleF(tile.X + 6f, tile.Y + 6f, tile.Width - 12f, tile.Height - 12f);
            if (qr != null)
            {
                DrawRoundedImage(g, qr, imgRect, 10f);
                using (GraphicsPath bp = GlassUi.Round(imgRect, 10f))
                using (Pen pen = new Pen(Color.FromArgb(42, 15, 23, 42), 1f))
                    g.DrawPath(pen, bp);
            }
            else
            {
                using (StringFormat cf = CenterFormat(false))
                using (SolidBrush fb = new SolidBrush(Muted))
                    g.DrawString("二维码资源\n未加载", _fHint, fb, imgRect, cf);
            }
            using (StringFormat cf = CenterFormat(true))
            using (SolidBrush cb = new SolidBrush(SoftInk))
                g.DrawString(caption, _fHint, cb, new RectangleF(tile.X - 8f, tile.Y + tile.Height + 8f, tile.Width + 16f, 18f), cf);
        }

        private StringFormat CenterFormat(bool noWrap)
        {
            StringFormat sf = new StringFormat();
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            if (noWrap)
            {
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisCharacter;
            }
            return sf;
        }
    }
}
