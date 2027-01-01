using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// 掌外 ZhangwaiHub 主界面（苹果液态玻璃风格）：
    /// 以当前桌面壁纸的磨砂版本 + 缓慢流动的极光光团为底，叠加多块带高光描边、
    /// 柔和投影和半透明雾面的玻璃面板；全部控件自绘，带悬停/按压/开关滑动/滚动与刷新旋转动效。
    /// </summary>
    public sealed class MainForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private const int DesignW = 840;
        private const int DesignH = 920;
        private const float CardH = 88f;
        private const float CardGap = 8f;

        private readonly AppState _state;
        private readonly Timer _timer;
        private readonly Timer _animTimer;
        private readonly Stopwatch _sw = new Stopwatch();
        private double _lastAnimMs = -1;
        private float _animClock = 0f;
        private Bitmap _wallpaperBlur;
        private Bitmap _backdropCache;
        private string _backdropSig = "";
        private float _backdropClock = -999f;
        private bool _animWasActive;
        private bool _allowExit;
        private bool _shownOnce;
        private bool _useRegionFallback;
        private int _layoutRows = -1;
        private bool _layoutCollapsed;
        private string _signature = "";
        private bool _updatingIndex;
        private bool _driverChecking;
        private string _driverStatus = "驱动信息包可跨电脑导入使用；点击「检查驱动更新」联网校验驱动文件版本。";

        private List<DeviceState> _devices = new List<DeviceState>();
        // v18.22：按设置的数量上限 / 优先级裁剪、排序后的实际显示列表
        private List<DeviceState> _displayDevices = new List<DeviceState>();
        private bool _listExpanded;
        private bool _showCollapseRow;
        private int _collapsedHiddenCount;
        private string _lastListCfg = "";
        private string _layoutKey = "";
        private const float FooterH = 40f;
        private List<RectangleF> _driveHits = new List<RectangleF>();
        private List<RectangleF> _setupHits = new List<RectangleF>();
        private List<RectangleF> _infoHits = new List<RectangleF>();
        private List<RectangleF> _removeHits = new List<RectangleF>();
        private int _onlineCount;
        private string _updatedTime = "--:--:--";

        // 布局区域
        private RectangleF _minBtn;
        private RectangleF _closeBtn;
        private RectangleF _refreshBtn;
        private RectangleF _settingsBtn;
        private RectangleF _speedBtn;
        private RectangleF _cardsViewport;
        private RectangleF _settingsRect;
        private RectangleF _prefsHeader;
        private RectangleF _toggleRow0, _toggleRow1, _toggleRow2, _toggleRow3;
        private RectangleF _switch0, _switch1, _switch2, _switch3;
        private RectangleF _thMinus, _thPlus, _thPill;
        private RectangleF _hsCaseBtn, _hsAllBtn;
        private RectangleF _btnTest, _btnModelUpdate;
        private RectangleF _btnFolder, _btnExit;
        private RectangleF _btnBgUpload, _btnBgReset;
        private RectangleF _btnExportPack, _btnImportPack, _btnDriverCheck, _btnCleanData;
        private readonly List<RectangleF> _themeHits = new List<RectangleF>();

        // 交互状态
        private string _hoverKey = "";
        private string _pressedKey = "";
        private bool _dragging;
        private Point _dragOffset;
        private float _scrollY;
        private float _scrollTargetY;
        private readonly float[] _toggleAnim = new float[4];
        private float _refreshSpinMsLeft;
        private float _refreshSpinAngle;
        private float _hoverCloseAnim;
        // v18.13：设备是否已连接的「设备设置」按钮状态过渡（0=灰置禁用，1=可用），所有设备卡片共用同一缓动
        private readonly Dictionary<string, float> _setupAnim = new Dictionary<string, float>(StringComparer.Ordinal);
        // v18.13：未连接设备点击「设备设置」时的浮层提示（从按钮位置由小到大弹出，与页面展开同缓动）
        private string _hintKey = "";
        private string _hintText = "";
        private string _hintKind = "info";
        private RectangleF _hintAnchor = RectangleF.Empty;
        private double _hintStartMs = -1;
        private Font _fHintToast;

        // 字体
        private Font _fAppTitle;
        private Font _fAppSub;
        private Font _fSection;
        private Font _fSummary;
        private Font _fCardName;
        private Font _fCardSub;
        private Font _fPct;
        // v18.12：便携耳机分项电量（左/右/盒）与历史电量（上次 xx% · 非最新）
        private Font _fPartVal;
        private Font _fHistPct;
        private Font _fTinyHint;
        private Font _fPill;
        private Font _fPillBig;
        private Font _fToggle;
        private Font _fButton;
        private Font _fButtonSm;
        private Font _fThVal;
        private Font _fThLabel;
        private Font _fHint;
        private Font _fHub;

        public Action TestAlertRequested;
        public Action OpenDataFolderRequested;
        public Action SettingsRequested;
        public Action SpeedTestRequested;
        // v18.5 全局设备适配：主界面不再硬编码具体设备型号，是否显示「设备设置」入口与打开哪个页面
        // 统一由设备页面注册表提供，新增外设时自动获得卡片入口、点击跳转和全局展开/收起动画。
        public Func<DeviceState, bool> CanControlDevice;
        public Action<DeviceState> OpenDeviceSettingsRequested;
        public Action<DeviceState> OpenDeviceInfoRequested;

        public MainForm(AppState state)
        {
            _state = state;
            Text = "掌外 ZhangwaiHub";
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(DesignW, DesignH);
            BackColor = Color.FromArgb(238, 246, 255);
            Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { Icon = IconPainter.CreateAppIcon(); } catch { }

            GlassUi.ApplyAppearance(_state.Config.Theme, _state.Config.BackgroundFile);
            _wallpaperBlur = GlassUi.LoadBackdropBlur(96, 105);
            GlassUi.AppearanceChanged += OnAppearanceChanged;

            // 统一整像素字号（GraphicsUnit.Pixel）：避免小数 em 字高让 GDI+ 文本发虚，小字提示略有放大提升可读性
            _fAppTitle = new Font("Microsoft YaHei UI", 19f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fAppSub = new Font("Microsoft YaHei UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
            _fSection = new Font("Microsoft YaHei UI", 22f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fSummary = new Font("Microsoft YaHei UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
            _fCardName = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fCardSub = new Font("Microsoft YaHei UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
            _fPct = new Font("Segoe UI", 24f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fPartVal = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fHistPct = new Font("Microsoft YaHei UI", 18f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fTinyHint = new Font("Microsoft YaHei UI", 10f, FontStyle.Regular, GraphicsUnit.Pixel);
            _fPill = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fPillBig = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fToggle = new Font("Microsoft YaHei UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
            _fButton = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fButtonSm = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fThVal = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fThLabel = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fHint = new Font("Microsoft YaHei UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
            _fHintToast = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fHub = new Font("Microsoft YaHei UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel);

            LayoutRects();
            LoadConfigToUi();

            _timer = new Timer();
            _timer.Interval = 500;
            _timer.Tick += delegate { RefreshCards(false); };

            _animTimer = new Timer();
            // 滚动/开关弹簧动画按 60fps 推进，配合整像素滚动偏移，滚动过程文字不糊、不抖动
            _animTimer.Interval = 15;
            _animTimer.Tick += delegate { OnAnimTick(); };
            _sw.Start();
        }

        private void LayoutRects()
        {
            _minBtn = new RectangleF(DesignW - 84f, 20f, 30f, 30f);
            _closeBtn = new RectangleF(DesignW - 46f, 20f, 30f, 30f);
            _settingsBtn = new RectangleF(DesignW - 30f - 36f, 76f, 36f, 36f);
            _refreshBtn = new RectangleF(_settingsBtn.X - 10f - 122f, 76f, 122f, 36f);
            _speedBtn = new RectangleF(326f, 22f, 108f, 32f);
        }

        private float ListContentHeight()
        {
            int n = _displayDevices.Count;
            if (n <= 0) return CardH + CardGap;
            return n * (CardH + CardGap) + (_showCollapseRow ? FooterH + 8f : 0f);
        }

        private RectangleF CollapseRectForScroll(float scrollOffset)
        {
            if (!_showCollapseRow) return RectangleF.Empty;
            float y = _cardsViewport.Top + 4f + _displayDevices.Count * (CardH + CardGap) + 2f - scrollOffset;
            return new RectangleF(30f, y, 780f, FooterH);
        }

        /// <summary>按设置重新排列并折叠/展开主界面设备列表。</summary>
        private void RebuildDisplayList()
        {
            AudioOutputDevice mainAudioOut = _state.CurrentAudioOutputDevice;
            List<DeviceState> ordered = mainAudioOut != null
                ? DeviceDisplayRules.OrderForDisplay(_devices, _state.Config, mainAudioOut)
                : DeviceDisplayRules.OrderForDisplay(_devices, _state.Config, _state.CurrentAudioOutputName);
            int max = _state.Config.MainMaxDevices;
            _showCollapseRow = max > 0 && ordered.Count > max;
            if (_showCollapseRow && !_listExpanded)
            {
                int hidden;
                _displayDevices = DeviceDisplayRules.LimitForDisplay(ordered, max, out hidden);
                _collapsedHiddenCount = hidden;
            }
            else
            {
                _displayDevices = ordered;
                _collapsedHiddenCount = 0;
            }
        }

        private void ResetCardHits()
        {
            _driveHits.Clear(); _setupHits.Clear(); _infoHits.Clear(); _removeHits.Clear();
            for (int i = 0; i < _displayDevices.Count; i++)
            {
                _driveHits.Add(RectangleF.Empty);
                _setupHits.Add(RectangleF.Empty);
                _infoHits.Add(RectangleF.Empty);
                _removeHits.Add(RectangleF.Empty);
            }
        }

        /// <summary>按实际设备数量、折叠行与当前屏幕可用高度动态决定卡片区高度。</summary>
        private void UpdateLayout()
        {
            int n = _displayDevices.Count;
            int maxRows = 6;
            try
            {
                Rectangle wa = Screen.FromControl(this).WorkingArea;
                int fit = (wa.Height - 150) / (int)(CardH + CardGap);
                if (fit < 3) fit = 3;
                if (fit > 7) fit = 7;
                maxRows = fit;
            }
            catch { }
            string key = n + "|" + (_showCollapseRow ? "1" : "0") + "|" + maxRows + "|" + _state.Config.MainMaxDevices;
            float step = CardH + CardGap;
            float fullH = Math.Max(step, n * step + (_showCollapseRow ? FooterH + 8f : 0f));
            float maxH = Math.Max(step, maxRows * step + (_showCollapseRow ? FooterH + 8f : 0f));
            float viewH = Math.Min(fullH, maxH);

            if (key == _layoutKey && Math.Abs(_cardsViewport.Height - viewH) < 0.01f && Math.Abs(_cardsViewport.Width - (DesignW - 48f)) < 0.01f)
                return;
            _layoutKey = key;
            _layoutRows = n;
            _cardsViewport = new RectangleF(24f, 124f, DesignW - 48f, viewH);

            int newH = (int)Math.Round(_cardsViewport.Bottom + 18f);
            if (ClientSize.Height != newH || ClientSize.Width != DesignW)
                ClientSize = new Size(DesignW, newH);
            ApplyRoundedRegion();
            // 设备数量变化导致窗口高度变化时，自动把窗口夹回当前屏幕工作区，避免底部卡片超出屏幕。
            try
            {
                if (IsHandleCreated)
                {
                    Rectangle wa = Screen.FromControl(this).WorkingArea;
                    int x = Left, y = Top;
                    if (Width >= wa.Width) x = wa.Left;
                    else
                    {
                        if (x < wa.Left) x = wa.Left;
                        if (x + Width > wa.Right) x = wa.Right - Width;
                    }
                    if (Height >= wa.Height) y = wa.Top;
                    else
                    {
                        if (y < wa.Top) y = wa.Top;
                        if (y + Height > wa.Bottom) y = wa.Bottom - Height;
                    }
                    if (x != Left || y != Top) Location = new Point(x, y);
                }
            }
            catch { }
        }

        /// <summary>第 index 张设备卡片的统一几何（绘制、命中、页面展开锚点共用，布局调整时自动保持一致）。</summary>
        private RectangleF CardRectForIndex(int index, float scrollOffset)
        {
            return new RectangleF(30f, _cardsViewport.Top + 4f + index * (CardH + CardGap) - scrollOffset, 780f, CardH);
        }

        /// <summary>设置齿轮按钮的屏幕矩形（设置页展开/收起动画的锚点）。</summary>
        public Rectangle GetSettingsAnchorScreenRect()
        {
            try
            {
                if (!IsHandleCreated) return new Rectangle(Left + Width - 66, Top + 76, 36, 36);
                return RectangleToScreen(Rectangle.Round(_settingsBtn));
            }
            catch { return new Rectangle(Left + Width - 66, Top + 76, 36, 36); }
        }

        /// <summary>指定设备卡片当前在屏幕上的可见矩形（设备详情页展开/收起动画的锚点）。</summary>
        public Rectangle GetDeviceAnchorScreenRect(DeviceState d)
        {
            try
            {
                if (d != null)
                {
                    for (int i = 0; i < _displayDevices.Count; i++)
                    {
                        if (!string.Equals(_displayDevices[i].Key, d.Key, StringComparison.Ordinal)) continue;
                        RectangleF card = CardRectForIndex(i, VisualScrollY());
                        RectangleF vis = RectangleF.Intersect(card, _cardsViewport);
                        if (vis.Width > 24f && vis.Height > 24f)
                            return RectangleToScreen(Rectangle.Round(vis));
                    }
                }
                if (IsHandleCreated && Visible)
                    return RectangleToScreen(new Rectangle(DesignW / 2 - 44, 164, 88, 88));
            }
            catch { }
            return new Rectangle(Left + Width / 2 - 44, Top + 164, 88, 88);
        }

        /// <summary>用 30px 圆角 Region 精确裁剪窗口外形：不依赖 DWM 的 8px 系统圆角，四个角不再露出方角残边。</summary>
        private void ApplyRoundedRegion()
        {
            if (!IsHandleCreated) return;
            try
            {
                using (GraphicsPath gp = GlassUi.Round(new RectangleF(0, 0, Width, Height), 30f))
                    Region = new Region(gp);
            }
            catch { }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ApplyRoundedRegion();
            // 最小化时释放整窗底图缓存，恢复显示时按需重建，降低常驻内存。
            if (WindowState == FormWindowState.Minimized)
            {
                ReleaseBackdropCache();
                MemoryTidy.Trim(1500);
            }
        }

        private void ReleaseBackdropCache()
        {
            try { if (_backdropCache != null) { _backdropCache.Dispose(); _backdropCache = null; } } catch { }
            _backdropSig = "";
            _backdropClock = -999f;
        }

        private void EnsureNotTopMost()
        {
            try
            {
                TopMost = false;
                if (IsHandleCreated)
                    Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            catch { }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW：随窗口圆角轮廓生成柔和外阴影
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                // 告诉 DWM 不要再用系统 8px 圆角，外轮廓完全交给 30px Region，避免两套圆角叠加露出方角
                int pref = 1; // DWMWCP_DONOTROUND
                DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int));
            }
            catch { }
            ApplyRoundedRegion();
        }

        // ───────────────────────── 对外接口 ─────────────────────────

        public void LoadConfigToUi()
        {
            AppConfig c = _state.Config;
            _toggleAnim[0] = c.AutoStart ? 1f : 0f;
            _toggleAnim[1] = c.HideOnAutoStart ? 1f : 0f;
            _toggleAnim[2] = c.ShowStrip ? 1f : 0f;
            _toggleAnim[3] = c.ConnectPopup ? 1f : 0f;
            RefreshCards(true);
            Invalidate();
        }

        public void ShowMainWindow()
        {
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            EnsureNotTopMost();
            Activate();
            BringToFront();
            LoadConfigToUi();
        }

        /// <summary>主题色或自定义背景图变化：重新生成磨砂底图并刷新界面。</summary>
        private void OnAppearanceChanged()
        {
            try
            {
                Bitmap old = _wallpaperBlur;
                _wallpaperBlur = GlassUi.LoadBackdropBlur(96, 105);
                if (old != null) old.Dispose();
            }
            catch { }
            try
            {
                if (_backdropCache != null) { _backdropCache.Dispose(); _backdropCache = null; }
                _backdropSig = "";
                _backdropClock = -999f;
            }
            catch { }
            try { Icon = IconPainter.CreateAppIcon(); } catch { }
            RefreshCards(true);
            Invalidate();
        }

        /// <summary>低电量红色阈值：按 BatteryHub 图标语义固定 ≤15%，用户把提醒阈值调高时跟随取更大值。</summary>
        private int LowMarkPercent
        {
            get { return Math.Max(15, _state.Config.Threshold); }
        }

        public void RefreshCards(bool force)
        {
            List<DeviceState> snap = _state.Snapshot();
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            string audioOutName = _state.CurrentAudioOutputName;
            sb.Append(_state.Config.Threshold).Append('|').Append(_state.Config.PrefsCollapsed ? 'C' : 'E').Append('|').Append(_state.HeadsetStripDisplayMode).Append('|')
              .Append("dsp=").Append(_state.Config.MainMaxDevices).Append('|').Append(_state.Config.PriorityDeviceKind).Append('|').Append(_state.Config.PriorityDeviceKey).Append('|')
              .Append("out=").Append(audioOutName).Append('|');
            int online = 0;
            foreach (DeviceState d in snap)
            {
                try
                {
                    string onlineId = OnlineDriverIndex.ExtractVidPid(d.VidPid);
                    // 所有带具体 VID:PID 的设备都参与匹配：键鼠命中网页驱动，音频 / 外设命中品牌官方入口，
                    // 支持列表内的型号再附带 BatteryHub / HeadsetControl 兼容参考；蓝牙地址等非 4:4 硬件 ID 跳过。
                    if (onlineId.Length == 9)
                        d.Online = OnlineDriverIndex.Shared.Lookup(onlineId, d.Name, d.Kind);
                    else
                        d.Online = null;
                }
                catch { d.Online = null; }
                if (!(d.IsExtra && !d.Connected)) online++;
                sb.Append(d.Key).Append(':').Append(d.HasPercent ? d.Percent.ToString() : "-").Append(':')
                  .Append(d.Live ? '1' : '0').Append(':').Append(d.Charging ? '1' : '0').Append(':')
                  .Append(d.Connected ? '1' : '0').Append(':')
                  .Append(d.Note).Append(':').Append(d.Online != null ? d.Online.Signature : "").Append(':')
                  .Append(d.Profile != null ? d.Profile.Signature() : "").Append(':')
                  .Append(d.HasPercent ? d.UpdatedUtc.ToLocalTime().ToString("HH:mm:ss") : "").Append(':')
                  .Append(d.HasParts ? (d.LeftPercent + "/" + d.RightPercent + "/" + d.CasePercent + (d.HeadsetInCase ? "C" : "")) : "").Append(':')
                  .Append(d.HasHistory ? (d.HistoryPercent + "@" + d.HistoryUtc.Ticks) : "").Append(';');
            }
            string sig = sb.ToString();
            if (!force && sig == _signature) return;
            _signature = sig;
            _devices = snap;
            // 显示数量 / 优先级配置变化时，重新从“收起”状态开始展示；仅设备电量变化则保留用户的展开/收起选择
            string listCfg = _state.Config.MainMaxDevices + "|" + _state.Config.PriorityDeviceKind + "|" + _state.Config.PriorityDeviceKey;
            if (listCfg != _lastListCfg)
            {
                _lastListCfg = listCfg;
                _listExpanded = false;
                _scrollTargetY = 0f;
                _scrollY = 0f;
            }
            _onlineCount = online;
            _updatedTime = DateTime.Now.ToString("HH:mm:ss");
            RebuildDisplayList();
            UpdateLayout();
            ResetCardHits();
            ClampScroll();
            Invalidate();
        }

        public void ExitApplication()
        {
            _allowExit = true;
            try { _timer.Stop(); } catch { }
            try { _animTimer.Stop(); } catch { }
            Close();
            Application.Exit();
        }

        private void ClampScroll()
        {
            float contentH = ListContentHeight();
            float maxScroll = Math.Max(0f, contentH - _cardsViewport.Height);
            if (_scrollTargetY > maxScroll) _scrollTargetY = maxScroll;
            if (_scrollTargetY < 0) _scrollTargetY = 0;
            if (_scrollY > maxScroll) _scrollY = maxScroll;
            if (_scrollY < 0) _scrollY = 0;
        }

        /// <summary>渲染/命中共用的整像素滚动偏移：物理滚动量仍为 float 连续弹簧，绘制时吸附整像素，防止 ClearType 文字在半像素位置发虚。</summary>
        private float VisualScrollY()
        {
            float contentH = ListContentHeight();
            float maxScroll = Math.Max(0f, contentH - _cardsViewport.Height);
            float s = _scrollY;
            if (s < 0f) s = 0f;
            if (s > maxScroll) s = maxScroll;
            return (float)Math.Floor(s + 0.5f);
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
                    if (IsHandleCreated && !IsDisposed)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _updatingIndex = false;
                            RefreshCards(true);
                            Invalidate();
                            if (ok)
                                MessageBox.Show(this, msg + "\n\n缓存位置：" + AppPaths.ModelIndexCachePath, "在线型号库", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            else
                                MessageBox.Show(this, msg + "\n\n当前继续使用本地缓存的型号库。", "在线型号库", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }));
                    }
                }
                catch { }
            }, delegate(string line) { try { _state.Log(line); } catch { } });
        }

        // ───────────────────────── v17：驱动信息包 / 驱动更新 / 清理数据 / 移除设备 ─────────────────────────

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
                    if (ok)
                    {
                        _state.RefreshDeviceProfiles();
                        RefreshCards(true);
                    }
                    else Invalidate();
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
                            RefreshCards(true);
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
                            RefreshCards(true);
                            MessageBox.Show(this, (res != null ? res.Message : "联网检查失败") + "\n\n检查时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), "检查驱动更新", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
            RefreshCards(true);
            MessageBox.Show(this, result, "清理无用数据", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void RemoveDeviceAction(DeviceState d)
        {
            if (d == null) return;
            string name = string.IsNullOrEmpty(d.Name) ? "该设备" : d.Name;
            string msg = "确定要从设备列表移除「" + name + "」吗？\n\n"
                + (d.Connected
                    ? "该设备当前已连接：移除后会立即从列表隐藏，并自动清理本软件中保存的该设备资料/配置；等它断开并重新连接后，会按新设备重新识别并重新获取信息。\n\n"
                    : "将从软件列表移除，并自动清理本软件中保存的该设备资料/配置；以后重新连接时会按新设备重新识别并重新获取信息。\n\n")
                + "仅影响本软件，不会取消 Windows 系统里的蓝牙配对。";
            if (!GlassConfirmDialog.Show(this, "移除设备", msg, "确认移除", "取消", true)) return;
            string removedName;
            bool wasConnected;
            bool ok = _state.RemoveDevice(d.Key, out removedName, out wasConnected);
            if (ok)
            {
                _driverStatus = "已移除「" + name + "」并清理其本地资料；重新连接后会重新识别。";
                _state.Log("ui remove device confirmed: " + name);
            }
            _hoverKey = "";
            _pressedKey = "";
            RefreshCards(true);
        }

        private void ShowOnlineDriver(DeviceState d)
        {
            if (d == null || d.Online == null || !d.Online.HasAny) return;
            List<OnlineDriverEntry> all = d.Online.Preferred;
            if (all.Count == 1)
            {
                OpenUrl(all[0].Url);
                return;
            }
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            int added = 0;
            List<OnlineDriverEntry> web = d.Online.WebPreferred;
            if (web.Count > 0)
            {
                bool usingExact = d.Online.Exact.Count > 0;
                ToolStripMenuItem head = new ToolStripMenuItem(usingExact ? "网页驱动（选择对应入口）：" : "同 VID:PID 候选（不保证全部适配你的具体型号）：");
                head.Enabled = false;
                menu.Items.Add(head);
                int maxWeb = Math.Min(web.Count, 30);
                for (int i = 0; i < maxWeb; i++) AddOnlineDriverMenuItem(menu, web[i]);
                added += maxWeb;
                if (web.Count > maxWeb)
                {
                    ToolStripMenuItem more = new ToolStripMenuItem("…… 仅显示前 " + maxWeb + " 款，共 " + web.Count + " 款");
                    more.Enabled = false;
                    menu.Items.Add(more);
                }
            }
            if (d.Online.Portals.Count > 0)
            {
                if (menu.Items.Count > 0) menu.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem head = new ToolStripMenuItem("品牌官方入口（驱动 / 客户端 / 支持页）：");
                head.Enabled = false;
                menu.Items.Add(head);
                int maxPortal = Math.Min(d.Online.Portals.Count, 6);
                for (int i = 0; i < maxPortal; i++) AddOnlineDriverMenuItem(menu, d.Online.Portals[i]);
                added += maxPortal;
            }
            if (d.Online.Compat.Count > 0)
            {
                if (menu.Items.Count > 0) menu.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem head = new ToolStripMenuItem("同类软件兼容参考（不自动安装，以支持列表为准）：");
                head.Enabled = false;
                menu.Items.Add(head);
                for (int i = 0; i < d.Online.Compat.Count; i++) AddOnlineDriverMenuItem(menu, d.Online.Compat[i]);
                added += d.Online.Compat.Count;
            }
            if (added == 0) return;
            menu.Show(Cursor.Position);
        }

        private void AddOnlineDriverMenuItem(ContextMenuStrip menu, OnlineDriverEntry e)
        {
            if (menu == null || e == null || string.IsNullOrEmpty(e.Url)) return;
            string label = string.IsNullOrEmpty(e.Name) ? "打开入口" : e.Name;
            if (!string.IsNullOrEmpty(e.Features)) label += "  ·  " + e.Features;
            ToolStripMenuItem item = new ToolStripMenuItem(label);
            string url = e.Url;
            item.Click += delegate { OpenUrl(url); };
            menu.Items.Add(item);
        }

        private void OpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            if (CrocirisDevices.IsHubUrl(url))
            {
                string appErr;
                if (CrocirisDevices.TryOpenHubInAppWindow(out appErr)) return;
                try { _state.Log("open official web driver app-window failed, fallback browser: " + appErr + " url=" + url); } catch { }
            }
            try { Process.Start(url); }
            catch (Exception ex)
            {
                try { _state.Log("open driver url failed: " + ex.Message + " url=" + url); } catch { }
                MessageBox.Show(this, "无法打开浏览器：\n" + url + "\n\n" + ex.Message, "掌外 ZhangwaiHub", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ───────────────────────── 配置修改 ─────────────────────────

        private void SetThreshold(int v)
        {
            if (v < 1) v = 1;
            if (v > 50) v = 50;
            if (v == _state.Config.Threshold) return;
            _state.Config.Threshold = v;
            _state.SaveConfig();
            RefreshCards(true);
            _state.RaiseChanged();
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
                _hintText = string.IsNullOrEmpty(autoMsg) ? (target ? "已开启开机自启" : "已关闭开机自启") : autoMsg;
                _hintKind = autoMsg != null && (autoMsg.IndexOf("失败", StringComparison.Ordinal) >= 0 || autoMsg.IndexOf("错误", StringComparison.Ordinal) >= 0) ? "err" : "ok";
                _hintKey = "";
                _hintAnchor = RectangleF.Empty;
                _hintStartMs = _sw.Elapsed.TotalMilliseconds;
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
                _state.RaiseChanged();
            }
            else if (idx == 3)
            {
                c.ConnectPopup = !c.ConnectPopup;
                _state.SaveConfig();
            }
            Invalidate();
        }

        private bool ToggleValue(int idx)
        {
            AppConfig c = _state.Config;
            if (idx == 0) return c.AutoStart;
            if (idx == 1) return c.HideOnAutoStart;
            if (idx == 2) return c.ShowStrip;
            return c.ConnectPopup;
        }

        // ───────────────────────── 外观：主题色与背景图 ─────────────────────────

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

        // ───────────────────────── 命中测试与鼠标交互 ─────────────────────────

        private string HitKey(Point p, out int cardIndex)
        {
            cardIndex = -1;
            PointF pt = new PointF(p.X, p.Y);
            if (_closeBtn.Contains(pt)) return "close";
            if (_minBtn.Contains(pt)) return "min";
            if (_settingsBtn.Contains(pt)) return "settings";
            if (_refreshBtn.Contains(pt)) return "refresh";
            if (_speedBtn.Contains(pt)) return "speedtest";
            if (_prefsHeader.Contains(pt)) return "prefstoggle";
            if (_toggleRow0.Contains(pt)) return "toggle0";
            if (_toggleRow1.Contains(pt)) return "toggle1";
            if (_toggleRow2.Contains(pt)) return "toggle2";
            if (_toggleRow3.Contains(pt)) return "toggle3";
            if (_hsCaseBtn.Contains(pt)) return "hscase";
            if (_hsAllBtn.Contains(pt)) return "hsall";
            if (_thMinus.Contains(pt)) return "th-";
            if (_thPlus.Contains(pt)) return "th+";
            if (_thPill.Contains(pt)) return "thpill";
            if (_btnTest.Contains(pt)) return "test";
            if (_btnModelUpdate.Contains(pt)) return "model";
            if (_btnBgUpload.Contains(pt)) return "bgup";
            if (_btnBgReset.Contains(pt)) return "bgreset";
            if (_btnExportPack.Contains(pt)) return "exportpack";
            if (_btnImportPack.Contains(pt)) return "importpack";
            if (_btnDriverCheck.Contains(pt)) return "drvcheck";
            if (_btnCleanData.Contains(pt)) return "cleandata";
            for (int i = 0; i < _themeHits.Count; i++)
            {
                RectangleF hr = _themeHits[i];
                if (hr.Contains(pt) || new RectangleF(hr.X - 3f, hr.Y - 3f, hr.Width + 6f, hr.Height + 6f).Contains(pt)) return "theme" + i;
            }
            if (_btnFolder.Contains(pt)) return "folder";
            if (_btnExit.Contains(pt)) return "exit";

            if (_cardsViewport.Contains(pt))
            {
                if (_showCollapseRow)
                {
                    RectangleF cr = CollapseRectForScroll(VisualScrollY());
                    if (cr.Contains(pt)) return "collapse";
                }
                float rel = pt.Y - _cardsViewport.Top + VisualScrollY() - 4f;
                if (rel >= 0)
                {
                    int idx = (int)(rel / (CardH + CardGap));
                    float inCard = rel - idx * (CardH + CardGap);
                    if (idx >= 0 && idx < _displayDevices.Count && inCard <= CardH)
                    {
                        cardIndex = idx;
                        if (idx < _removeHits.Count && _removeHits[idx].Width > 0 && _removeHits[idx].Contains(pt))
                            return "remove" + idx;
                        if (idx < _setupHits.Count && _setupHits[idx].Width > 0 && _setupHits[idx].Contains(pt))
                            return "setup" + idx;
                        if (idx < _driveHits.Count && _driveHits[idx].Width > 0 && _driveHits[idx].Contains(pt))
                            return "drive" + idx;
                        if (idx < _infoHits.Count && _infoHits[idx].Width > 0 && _infoHits[idx].Contains(pt))
                            return "info" + idx;
                        return "card" + idx;
                    }
                }
                return "viewport";
            }
            if (pt.Y <= 62f) return "title";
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
            int ci;
            string key = HitKey(e.Location, out ci);
            if (key != _hoverKey)
            {
                _hoverKey = key;
                Invalidate();
            }
            bool isCard = key.StartsWith("card");
            bool cardClickable = isCard && ci >= 0 && ci < _displayDevices.Count && CanOpenCard(_displayDevices[ci]);
            bool disabledTarget = false;
            if (key.StartsWith("setup"))
            {
                int si;
                if (int.TryParse(key.Substring(5), out si) && si >= 0 && si < _displayDevices.Count && !_displayDevices[si].Connected)
                    disabledTarget = true;
            }
            else if (isCard && ci >= 0 && ci < _displayDevices.Count && IsControllableDevice(_displayDevices[ci]) && !_displayDevices[ci].Connected)
            {
                disabledTarget = true;
            }
            bool hand = key.Length > 0 && key != "title" && key != "viewport" && !disabledTarget && (!isCard || cardClickable);
            Cursor = disabledTarget ? Cursors.Default : (hand ? Cursors.Hand : (key == "title" ? Cursors.SizeAll : Cursors.Default));
        }

        /// <summary>每张设备卡片都有「设备资料」：没有本地资料时资料页会自动联网检索补充。</summary>
        private static bool CanOpenInfo(DeviceState d)
        {
            return d != null;
        }

        /// <summary>卡片主入口（全局统一）：已注册设备设置页的优先打开设备设置，其余打开设备资料。</summary>
        private bool CanOpenCard(DeviceState d)
        {
            return CanOpenInfo(d) || IsControllableDevice(d);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_dragging) return;
            if (_hoverKey.Length > 0)
            {
                _hoverKey = "";
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int ci;
            string key = HitKey(e.Location, out ci);
            _hoverKey = key;
            if (key == "title")
            {
                _dragging = true;
                Point sp = Cursor.Position;
                _dragOffset = new Point(sp.X - Location.X, sp.Y - Location.Y);
                Capture = true;
                return;
            }
            _pressedKey = key;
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
            int ci;
            string hit = HitKey(e.Location, out ci);
            string pressed = _pressedKey;
            _pressedKey = "";
            Invalidate();
            if (pressed.Length == 0 || pressed != hit) return;

            if (pressed == "close") { Hide(); return; }
            if (pressed == "min") { WindowState = FormWindowState.Minimized; return; }
            if (pressed == "settings") { _pressedKey = ""; if (SettingsRequested != null) SettingsRequested(); return; }
            if (pressed == "speedtest") { _pressedKey = ""; if (SpeedTestRequested != null) SpeedTestRequested(); return; }
            if (pressed == "refresh")
            {
                _state.TriggerRefresh();
                _refreshSpinMsLeft = 900f;
                Invalidate();
                return;
            }
            if (pressed == "collapse")
            {
                _listExpanded = !_listExpanded;
                _scrollTargetY = 0f;
                _scrollY = 0f;
                RefreshCards(true);
                return;
            }
            if (pressed == "hscase") { _state.SetHeadsetStripMode("case"); RefreshCards(true); return; }
            if (pressed == "hsall") { _state.SetHeadsetStripMode("all"); RefreshCards(true); return; }
            if (pressed == "th-") { SetThreshold(_state.Config.Threshold - 1); return; }
            if (pressed == "th+") { SetThreshold(_state.Config.Threshold + 1); return; }
            if (pressed == "prefstoggle")
            {
                _state.Config.PrefsCollapsed = !_state.Config.PrefsCollapsed;
                _state.SaveConfig();
                _scrollTargetY = 0f; _scrollY = 0f;
                RefreshCards(true);
                return;
            }
            if (pressed == "exportpack") { ExportDriverPack(); return; }
            if (pressed == "importpack") { ImportDriverPack(); return; }
            if (pressed == "drvcheck") { CheckDriverUpdates(); return; }
            if (pressed == "cleandata") { CleanUnusedDataAction(); return; }
            if (pressed == "test") { if (TestAlertRequested != null) TestAlertRequested(); return; }
            if (pressed == "model") { UpdateOnlineModelIndex(); return; }
            if (pressed == "bgup") { PickBackgroundImage(); return; }
            if (pressed == "bgreset") { ResetBackgroundImage(); return; }
            if (pressed.StartsWith("theme"))
            {
                int ti;
                if (int.TryParse(pressed.Substring(5), out ti) && ti >= 0 && ti < GlassUi.Themes.Length)
                    SetThemeKey(GlassUi.Themes[ti].Key);
                return;
            }
            if (pressed == "folder") { if (OpenDataFolderRequested != null) OpenDataFolderRequested(); return; }
            if (pressed == "exit")
            {
                _allowExit = true;
                Close();
                return;
            }
            if (pressed.StartsWith("toggle"))
            {
                int idx;
                if (int.TryParse(pressed.Substring(6), out idx)) ToggleConfig(idx);
                return;
            }
            if (pressed.StartsWith("setup"))
            {
                int idx;
                if (int.TryParse(pressed.Substring(5), out idx) && idx >= 0 && idx < _displayDevices.Count)
                {
                    DeviceState sd = _displayDevices[idx];
                    if (sd == null) return;
                    // 全局统一：未连接设备的「设备设置」置灰不可进入，点击只弹出平滑提示，不打开页面也不修改任何设置。
                    if (!sd.Connected)
                    {
                        ShowDisabledSettingsHint(sd, idx);
                        return;
                    }
                    // 全局路由：不再判断具体型号，任何已注册设备都走统一设置页与展开动画。
                    if (OpenDeviceSettingsRequested != null) OpenDeviceSettingsRequested(sd);
                }
                return;
            }
            if (pressed.StartsWith("drive"))
            {
                int idx;
                if (int.TryParse(pressed.Substring(5), out idx) && idx >= 0 && idx < _displayDevices.Count)
                    ShowOnlineDriver(_displayDevices[idx]);
                return;
            }
            if (pressed.StartsWith("info"))
            {
                int idx;
                if (int.TryParse(pressed.Substring(4), out idx) && idx >= 0 && idx < _displayDevices.Count)
                {
                    if (OpenDeviceInfoRequested != null) OpenDeviceInfoRequested(_displayDevices[idx]);
                }
                return;
            }
            if (pressed.StartsWith("remove"))
            {
                int idx;
                if (int.TryParse(pressed.Substring(6), out idx) && idx >= 0 && idx < _displayDevices.Count)
                    RemoveDeviceAction(_displayDevices[idx]);
                return;
            }
            if (pressed.StartsWith("card"))
            {
                int idx;
                if (int.TryParse(pressed.Substring(4), out idx) && idx >= 0 && idx < _displayDevices.Count)
                {
                    DeviceState d = _displayDevices[idx];
                    // 全局统一路由：可控制设备点卡片 -> 设备设置页；未连接时置灰并弹出提示，不进入设置；其余设备点卡片 -> 设备资料页。
                    if (IsControllableDevice(d) && OpenDeviceSettingsRequested != null)
                    {
                        if (!d.Connected) { ShowDisabledSettingsHint(d, idx); return; }
                        OpenDeviceSettingsRequested(d);
                    }
                    else if (CanOpenInfo(d) && OpenDeviceInfoRequested != null)
                    {
                        OpenDeviceInfoRequested(d);
                    }
                }
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            PointF pt = new PointF(e.X, e.Y);
            if (_thPill.Contains(pt))
            {
                SetThreshold(_state.Config.Threshold + (e.Delta > 0 ? 1 : -1));
                return;
            }
            float contentH = ListContentHeight();
            float maxScroll = Math.Max(0f, contentH - _cardsViewport.Height);
            if (maxScroll <= 0f) return;
            _scrollTargetY -= (e.Delta / 120f) * 96f;
            if (_scrollTargetY < 0f) _scrollTargetY = 0f;
            if (_scrollTargetY > maxScroll) _scrollTargetY = maxScroll;
            Invalidate();
        }

        // ───────────────────────── 动画定时器 ─────────────────────────

        private void OnAnimTick()
        {
            double now = _sw.Elapsed.TotalMilliseconds;
            double dt = _lastAnimMs < 0 ? 16 : Math.Max(0, Math.Min(80, now - _lastAnimMs));
            _lastAnimMs = now;
            _animClock += (float)(dt / 1000.0);

            float k = (float)(1.0 - Math.Exp(-dt / 85.0));
            bool animating = false;
            for (int i = 0; i < 4; i++)
            {
                float target = ToggleValue(i) ? 1f : 0f;
                _toggleAnim[i] += (target - _toggleAnim[i]) * k;
                if (Math.Abs(target - _toggleAnim[i]) < 0.01f) _toggleAnim[i] = target;
                if (_toggleAnim[i] != target) animating = true;
            }
            _scrollY += (_scrollTargetY - _scrollY) * (float)(1.0 - Math.Exp(-dt / 90.0));
            if (Math.Abs(_scrollTargetY - _scrollY) < 0.25f) _scrollY = _scrollTargetY;
            if (Math.Abs(_scrollTargetY - _scrollY) > 0.01f) animating = true;

            // 设备设置按钮的已连接/未连接状态过渡：与开关同一指数缓动，断开渐灰、连接渐亮
            for (int i = 0; i < _devices.Count; i++)
            {
                DeviceState sd = _devices[i];
                if (sd == null) continue;
                string sk = sd.Key ?? "";
                float target = sd.Connected ? 1f : 0f;
                float cur;
                if (!_setupAnim.TryGetValue(sk, out cur))
                {
                    _setupAnim[sk] = target;
                }
                else
                {
                    cur += (target - cur) * k;
                    if (Math.Abs(target - cur) < 0.01f) cur = target;
                    if (cur != _setupAnim[sk])
                    {
                        _setupAnim[sk] = cur;
                        animating = true;
                    }
                }
            }
            // 未连接提示浮层：260ms 由小到大展开、停留 1.9s、240ms 淡出
            if (_hintStartMs >= 0)
            {
                if (now - _hintStartMs >= 2400.0)
                {
                    _hintStartMs = -1;
                    _hintKey = "";
                    _hintText = "";
                    _hintKind = "info";
                }
                animating = true;
            }

            float hoverTarget = (!string.IsNullOrEmpty(_hoverKey) && _hoverKey == "close") || _pressedKey == "close" ? 1f : 0f;
            _hoverCloseAnim += (hoverTarget - _hoverCloseAnim) * (float)(1.0 - Math.Exp(-dt / 70.0));
            if (Math.Abs(hoverTarget - _hoverCloseAnim) < 0.005f) _hoverCloseAnim = hoverTarget;
            if (_hoverCloseAnim != hoverTarget) animating = true;

            if (_refreshSpinMsLeft > 0f)
            {
                float step = (float)dt;
                _refreshSpinMsLeft = Math.Max(0f, _refreshSpinMsLeft - step);
                _refreshSpinAngle = (_refreshSpinAngle + step * 0.55f) % 360f;
                animating = true;
            }
            // 只在开关滑动 / 滚动 / 悬停 / 刷新旋转等动效进行时 60fps 重绘；
            // 界面静止时不再持续整窗重绘（极光背景在交互时缓慢流动，静止时保持画面，节省 CPU/GPU）。
            if (Visible && WindowState != FormWindowState.Minimized)
            {
                if (animating || _animWasActive) Invalidate();
            }
            _animWasActive = animating;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!_shownOnce)
            {
                _shownOnce = true;
                RefreshCards(true);
            }
            EnsureNotTopMost();
            _lastAnimMs = -1;
            _animWasActive = false;
            if (_timer != null) _timer.Start();
            _animTimer.Start();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                _lastAnimMs = -1;
                _animWasActive = false;
                if (_timer != null) _timer.Start();
                if (_animTimer != null) _animTimer.Start();
            }
            else
            {
                if (_timer != null) _timer.Stop();
                if (_animTimer != null) _animTimer.Stop();
                // 隐藏到托盘 / 页面覆盖主窗时：释放底图缓存并归还工作集（后台轮询仍继续，不受影响）。
                ReleaseBackdropCache();
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                        BeginInvoke((Action)delegate { MemoryTidy.Trim(1200); });
                    else MemoryTidy.Trim(1200);
                }
                catch { }
            }
        }

        // v18.68.9：系统设备节点变化（USB/2.4G 接收器插入拔出、蓝牙设备接入等）广播给后台轮询，
        // 立即重查并弹出连接提示，不再等 4~5 秒的休眠轮询间隔。
        public Action<int> DeviceChanged;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x0219) // WM_DEVICECHANGE
            {
                Action<int> h = DeviceChanged;
                if (h != null)
                {
                    try { h(m.WParam.ToInt32()); } catch { }
                }
            }
            else if (m.Msg == 0x0218 && m.WParam.ToInt32() == 0x0012) // WM_POWERBROADCAST / PBT_APMRESUMEAUTOMATIC
            {
                // v18.69.0：睡眠唤醒后蓝牙/2.4G 设备常稍后才回连，唤醒轮询提前进入落定复查窗口
                Action<int> h = DeviceChanged;
                if (h != null)
                {
                    try { h(0x7FFF); } catch { }
                }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // 全部由 OnPaint 自绘
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintAll(e.Graphics);
        }

        private void EnsureBackdropCache()
        {
            GlassTheme th = GlassUi.Current;
            int bw = Math.Max(1, Width), bh = Math.Max(1, Height);
            string sig = (th != null ? th.Key : "") + "|" + (GlassUi.HasCustomBackground ? GlassUi.BackgroundPath : "") + "|" + bw + "x" + bh;
            // 滚动动画期间冻结底图（极光色团漂移很慢），避免在滚动帧里重建底图造成卡顿；停稳后再按节拍更新
            bool scrolling = Math.Abs(_scrollTargetY - _scrollY) > 0.01f;
            if (_backdropCache != null && _backdropSig == sig && _backdropCache.Width == bw && _backdropCache.Height == bh
                && (scrolling || Math.Abs(_animClock - _backdropClock) < 0.15f)) return;
            try
            {
                if (_backdropCache != null && (_backdropCache.Width != bw || _backdropCache.Height != bh))
                {
                    try { _backdropCache.Dispose(); } catch { }
                    _backdropCache = null;
                }
                if (_backdropCache == null) _backdropCache = new Bitmap(bw, bh);
                using (Graphics cg = Graphics.FromImage(_backdropCache))
                {
                    cg.SmoothingMode = SmoothingMode.AntiAlias;
                    cg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    cg.CompositingQuality = CompositingQuality.HighQuality;
                    GlassUi.PaintAuroraBackdrop(cg, new RectangleF(0, 0, bw, bh), _wallpaperBlur, _animClock);
                }
                _backdropSig = sig;
                _backdropClock = _animClock;
            }
            catch
            {
                if (_backdropCache != null) { try { _backdropCache.Dispose(); } catch { } _backdropCache = null; }
            }
        }

        private void PaintAll(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            float pw = Math.Max(1, Width), ph = Math.Max(1, Height);
            RectangleF full = new RectangleF(0, 0, pw, ph);
            EnsureBackdropCache();
            if (_backdropCache != null)
                g.DrawImageUnscaled(_backdropCache, 0, 0);
            else
                GlassUi.PaintAuroraBackdrop(g, full, _wallpaperBlur, _animClock);

            // 窗口四周的玻璃高光边
            using (GraphicsPath frame = GlassUi.Round(new RectangleF(0.75f, 0.75f, pw - 1.5f, ph - 1.5f), 30f))
            using (LinearGradientBrush fb = new LinearGradientBrush(
                new PointF(0, 0), new PointF(pw, ph),
                Color.FromArgb(225, 255, 255, 255), Color.FromArgb(95, 255, 255, 255)))
            using (Pen fp = new Pen(fb, 1.5f))
            {
                g.DrawPath(fp, frame);
            }

            DrawTitleBar(g);
            DrawHeader(g);
            DrawCards(g);
            DrawCardHint(g);
        }

        // ───────────────────────── 绘制：标题栏与页头 ─────────────────────────

        private void DrawTitleBar(Graphics g)
        {
            // 应用品牌图标：掌外 / ZhangwaiHub 官方图标
            RectangleF iconRect = new RectangleF(28f, 16f, 44f, 44f);
            IconPainter.DrawAppLogo(g, iconRect);

            using (SolidBrush tb = new SolidBrush(GlassUi.Ink))
                g.DrawString("掌外 ZhangwaiHub", _fAppTitle, tb, new PointF(80f, 16f));
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
                g.DrawString("实时电量 · 低电量提醒 · 多品牌兼容", _fAppSub, sb, new PointF(81f, 40f));

            // 网络测速入口（标题栏胶囊按钮）
            bool spHover = _hoverKey == "speedtest" || _pressedKey == "speedtest";
            GlassUi.DrawGlassButton(g, _speedBtn, "", _fButton, spHover, _pressedKey == "speedtest", false, false, true);
            RectangleF spIcon = new RectangleF(_speedBtn.X + 12f, _speedBtn.Y + 8.5f, 15f, 15f);
            using (Pen sp = new Pen(Color.FromArgb(255, GlassUi.Current.PrimaryDeep), 1.6f))
            {
                sp.StartCap = LineCap.Round; sp.EndCap = LineCap.Round;
                g.DrawArc(sp, spIcon.X, spIcon.Y + 1f, spIcon.Width, spIcon.Height, 195f, 150f);
                g.DrawLine(sp, spIcon.X + 7.5f, spIcon.Y + 8.5f, spIcon.X + 11f, spIcon.Y + 5f);
            }
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, GlassUi.Current.PrimaryDeep)))
            using (StringFormat sf = new StringFormat())
            {
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString("网络测速", _fButtonSm, tb, new RectangleF(_speedBtn.X + 32f, _speedBtn.Y, _speedBtn.Width - 36f, _speedBtn.Height), sf);
            }

            // 窗口按钮（最小化 / 关闭）
            DrawWindowButton(g, _minBtn, false);
            DrawWindowButton(g, _closeBtn, true);
        }

        private void DrawWindowButton(Graphics g, RectangleF r, bool isClose)
        {
            bool hover;
            if (isClose) hover = _hoverKey == "close" || _pressedKey == "close";
            else hover = _hoverKey == "min" || _pressedKey == "min";
            bool pressed = (isClose && _pressedKey == "close") || (!isClose && _pressedKey == "min");
            if (isClose)
            {
                int a = (int)(72 + 120 * _hoverCloseAnim);
                using (GraphicsPath cp = GlassUi.Round(r, r.Width / 2f))
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(a, 255, 255, 255)))
                using (Pen pp = new Pen(Color.FromArgb(180, 255, 255, 255), 1.1f))
                {
                    g.FillPath(fb, cp);
                    g.DrawPath(pp, cp);
                }
            }
            else
            {
                GlassUi.DrawGlassPanel(g, r, r.Width / 2f, hover ? 155 : 80, hover ? 120 : 55, Color.White, false, 0, 0f);
            }
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            Color c = isClose && hover ? Color.FromArgb(230, 190, 24, 24) : Color.FromArgb(220, 30, 41, 59);
            using (Pen p = new Pen(c, 1.7f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                if (isClose)
                {
                    g.DrawLine(p, cx - 5f, cy - 5f, cx + 5f, cy + 5f);
                    g.DrawLine(p, cx - 5f, cy + 5f, cx + 5f, cy - 5f);
                }
                else
                {
                    g.DrawLine(p, cx - 5.5f, cy + 0.5f, cx + 5.5f, cy + 0.5f);
                }
            }
            if (pressed) { }
        }

        private void DrawHeader(Graphics g)
        {
            using (SolidBrush sb = new SolidBrush(GlassUi.Ink))
                g.DrawString("设备电量", _fSection, sb, new PointF(30f, 74f));
            string summary = _onlineCount + " 台在线 · 共 " + _devices.Count + " 台设备";
            if (_devices.Count > 0 && _state.Config.MainMaxDevices > 0)
            {
                if (_showCollapseRow && !_listExpanded)
                    summary += " · 显示 " + _displayDevices.Count + " 台（已折叠 " + _collapsedHiddenCount + " 台）";
                else
                    summary += " · 显示全部 " + _displayDevices.Count + " 台";
            }
            summary += " · " + _updatedTime + " 更新";
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
                g.DrawString(summary, _fSummary, sb, new PointF(31f, 102f));

            // 刷新按钮
            bool hover = _hoverKey == "refresh";
            bool pressed = _pressedKey == "refresh";
            GlassUi.DrawGlassButton(g, _refreshBtn, "", _fButton, hover, pressed, false, false, true);
            // 旋转刷新图标：两段圆弧 + 实心箭头（同步/刷新符号）
            float iconCx = _refreshBtn.X + 24f;
            float iconCy = _refreshBtn.Y + _refreshBtn.Height / 2f;
            GraphicsState gs = g.Save();
            g.TranslateTransform(iconCx, iconCy);
            g.RotateTransform(_refreshSpinMsLeft > 0f ? _refreshSpinAngle : 0f);
            DrawRefreshGlyph(g, Color.FromArgb(255, GlassUi.Current.PrimaryDeep));
            g.Restore(gs);
            string rtext = _refreshSpinMsLeft > 0f ? "刷新中…" : "立即刷新";
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, GlassUi.Current.PrimaryDeep)))
            using (StringFormat sf = new StringFormat())
            {
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(rtext, _fButtonSm, tb, new RectangleF(_refreshBtn.X + 38f, _refreshBtn.Y, _refreshBtn.Width - 44f, _refreshBtn.Height), sf);
            }

            // v18.4 设置入口：右上角圆形液态玻璃齿轮按钮
            bool setHover = _hoverKey == "settings" || _pressedKey == "settings";
            GlassUi.DrawGlassPanel(g, _settingsBtn, _settingsBtn.Width / 2f,
                setHover ? 185 : 100, setHover ? 140 : 68, Color.White, false, 0, 0f);
            if (setHover)
            {
                using (GraphicsPath gp = GlassUi.Round(_settingsBtn, _settingsBtn.Width / 2f))
                using (SolidBrush gb = new SolidBrush(Color.FromArgb(52, GlassUi.Current.Primary)))
                    g.FillPath(gb, gp);
                using (GraphicsPath gp = GlassUi.Round(new RectangleF(_settingsBtn.X + 0.6f, _settingsBtn.Y + 0.6f, _settingsBtn.Width - 1.2f, _settingsBtn.Height - 1.2f), _settingsBtn.Width / 2f))
                using (Pen gp2 = new Pen(Color.FromArgb(130, GlassUi.Current.PrimaryDeep), 1.2f))
                    g.DrawPath(gp2, gp);
            }
            Color gearColor = Color.FromArgb(255, GlassUi.Current.PrimaryDeep);
            IconPainter.DrawGear(g, new RectangleF(_settingsBtn.X + 8.5f, _settingsBtn.Y + 8.5f, 19f, 19f), gearColor, 1.65f);
        }

        /// <summary>清晰的“同步箭头”刷新图标：两段 125° 圆弧，末端为实心三角形箭头。</summary>
        private static void DrawRefreshGlyph(Graphics g, Color color)
        {
            float r = 6.2f;
            RectangleF rect = new RectangleF(-r, -r, r * 2f, r * 2f);
            using (Pen p = new Pen(color, 1.85f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawArc(p, rect, 200f, 125f);
                g.DrawArc(p, rect, 20f, 125f);
            }
            DrawArcArrowHead(g, r, 325f, color);
            DrawArcArrowHead(g, r, 145f, color);
        }

        private static void DrawArcArrowHead(Graphics g, float radius, float endDeg, Color color)
        {
            double a = endDeg * Math.PI / 180.0;
            float ex = (float)(Math.Cos(a) * radius);
            float ey = (float)(Math.Sin(a) * radius);
            // GDI+ 角度顺时针增大，圆弧前进方向的切线为 (-sin, cos)
            float tx = (float)(-Math.Sin(a));
            float ty = (float)(Math.Cos(a));
            float nx = -ty, ny = tx;
            float tipX = ex + tx * 3.3f, tipY = ey + ty * 3.3f;
            float baseX = ex - tx * 1.7f, baseY = ey - ty * 1.7f;
            float halfW = 2.55f;
            PointF[] pts = new PointF[]
            {
                new PointF(tipX, tipY),
                new PointF(baseX + nx * halfW, baseY + ny * halfW),
                new PointF(baseX - nx * halfW, baseY - ny * halfW)
            };
            using (SolidBrush b = new SolidBrush(color))
                g.FillPolygon(b, pts);
        }

        // ───────────────────────── 绘制：设备卡片 ─────────────────────────

        /// <summary>分项耳机卡片主进度条的主电量：在盒内取充电盒电量；取出后取在用左右耳中较低的一只（先耗尽的一侧）。</summary>
        internal static int HeadsetMainPercent(DeviceState d, out bool charging)
        {
            charging = false;
            if (d == null) return -1;
            bool bothInCase = d.HeadsetInCase || (d.LeftInCase && d.RightInCase);
            if (bothInCase)
            {
                charging = d.CaseCharging;
                return d.CasePercent;
            }
            int best = -1;
            bool bestCharging = false;
            if (d.LeftPercent >= 0 && !d.LeftInCase)
            {
                best = d.LeftPercent;
                bestCharging = d.LeftCharging;
            }
            if (d.RightPercent >= 0 && !d.RightInCase && (best < 0 || d.RightPercent < best))
            {
                best = d.RightPercent;
                bestCharging = d.RightCharging;
            }
            if (best >= 0)
            {
                charging = bestCharging;
                return best;
            }
            // 左右耳都没有读数时（例如只读到盒子电量）退回充电盒；有耳机读数但都不可用则留空，不拿盒电量冒充耳机主电量
            if (d.LeftPercent < 0 && d.RightPercent < 0)
            {
                charging = d.CaseCharging;
                return d.CasePercent;
            }
            return -1;
        }

        private void GetPartBarAccent(int pct, bool charging, bool asleep, bool offline, out Color deep, out Color light)
        {
            if (offline || asleep)
            {
                deep = Color.FromArgb(255, 100, 116, 139);
                light = Color.FromArgb(255, 203, 213, 225);
            }
            else if (charging && pct < 100)
            {
                deep = Color.FromArgb(255, 37, 99, 235);
                light = Color.FromArgb(255, 147, 197, 253);
            }
            else if (!charging && pct <= LowMarkPercent)
            {
                deep = Color.FromArgb(255, 220, 38, 38);
                light = Color.FromArgb(255, 252, 165, 165);
            }
            else if (!charging && pct < 20)
            {
                deep = Color.FromArgb(255, 180, 90, 6);
                light = Color.FromArgb(255, 253, 224, 150);
            }
            else
            {
                deep = Color.FromArgb(255, 10, 132, 61);
                light = Color.FromArgb(255, 134, 239, 172);
            }
        }

        private void GetAccent(DeviceState d, bool offlinePaired, bool low, bool asleep, out Color accent, out Color deep, out Color light)
        {
            bool full = d.Charging && d.HasPercent && d.Percent >= 100;
            if (offlinePaired)
            {
                accent = Color.FromArgb(255, 148, 163, 184);
                deep = Color.FromArgb(255, 100, 116, 139);
                light = Color.FromArgb(255, 203, 213, 225);
            }
            else if (asleep)
            {
                if (low)
                {
                    accent = Color.FromArgb(255, 239, 68, 68);
                    deep = Color.FromArgb(255, 185, 28, 28);
                    light = Color.FromArgb(255, 252, 165, 165);
                }
                else
                {
                    accent = Color.FromArgb(255, 148, 163, 184);
                    deep = Color.FromArgb(255, 100, 116, 139);
                    light = Color.FromArgb(255, 203, 213, 225);
                }
            }
            else if (d.Charging && !full)
            {
                // BatteryHub：充电中 → 蓝色（数字旁配蓝色闪电）
                accent = Color.FromArgb(255, 59, 130, 246);
                deep = Color.FromArgb(255, 37, 99, 235);
                light = Color.FromArgb(255, 147, 197, 253);
            }
            else if (full)
            {
                // BatteryHub：充电完成且仍供电 → 绿色（⚡ 变 ✓）
                accent = Color.FromArgb(255, 34, 197, 94);
                deep = Color.FromArgb(255, 21, 128, 61);
                light = Color.FromArgb(255, 134, 239, 172);
            }
            else if (low)
            {
                // BatteryHub：低电量 ≤15% → 红色
                accent = Color.FromArgb(255, 239, 68, 68);
                deep = Color.FromArgb(255, 220, 38, 38);
                light = Color.FromArgb(255, 252, 165, 165);
            }
            else if (d.HasPercent && d.Percent < 20)
            {
                accent = Color.FromArgb(255, 245, 158, 11);
                deep = Color.FromArgb(255, 180, 90, 6);
                light = Color.FromArgb(255, 253, 224, 150);
            }
            else if (d.HasPercent)
            {
                accent = Color.FromArgb(255, 34, 197, 94);
                deep = Color.FromArgb(255, 10, 132, 61);
                light = Color.FromArgb(255, 134, 239, 172);
            }
            else
            {
                accent = Color.FromArgb(255, 59, 130, 246);
                deep = Color.FromArgb(255, 29, 78, 216);
                light = Color.FromArgb(255, 147, 197, 253);
            }
        }

        private void DrawCards(Graphics g)
        {
            GraphicsState gsClip = g.Save();
            RectangleF clip = _cardsViewport;
            g.SetClip(clip, CombineMode.Replace);

            for (int i = 0; i < _displayDevices.Count; i++)
            {
                RectangleF rect = CardRectForIndex(i, VisualScrollY());
                if (rect.Bottom < _cardsViewport.Top - 12f || rect.Top > _cardsViewport.Bottom + 12f) continue;
                DrawOneCard(g, rect, i, _displayDevices[i]);
            }
            if (_showCollapseRow)
            {
                RectangleF cr = CollapseRectForScroll(VisualScrollY());
                if (cr.Bottom >= _cardsViewport.Top - 8f && cr.Top <= _cardsViewport.Bottom + 8f)
                    DrawCollapseRow(g, cr);
            }

            // 右侧细滚动条
            float contentH = ListContentHeight();
            if (contentH > _cardsViewport.Height - 4f)
            {
                float trackX = DesignW - 25f;
                float trackTop = _cardsViewport.Top + 6f;
                float trackH = _cardsViewport.Height - 12f;
                using (GraphicsPath tp = GlassUi.Round(new RectangleF(trackX, trackTop, 4f, trackH), 2f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(42, 15, 23, 42)))
                    g.FillPath(tb, tp);
                float thumbH = Math.Max(34f, trackH * _cardsViewport.Height / contentH);
                float maxScroll = Math.Max(1f, contentH - _cardsViewport.Height);
                float thumbY = trackTop + (trackH - thumbH) * (VisualScrollY() / maxScroll);
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(trackX, thumbY, 4f, thumbH), 2f))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
                    g.FillPath(hb, hp);
            }
            g.Restore(gsClip);
        }

        /// <summary>折叠行：液态玻璃胶囊，点击在「仅显示前 N 台」与「展开全部」之间切换。</summary>
        private void DrawCollapseRow(Graphics g, RectangleF r)
        {
            bool hover = _hoverKey == "collapse";
            bool pressed = _pressedKey == "collapse";
            GlassUi.DrawGlassButton(g, r, "", _fButton, hover, pressed, false, false, false);
            GlassTheme tc = GlassUi.Current;
            string label;
            if (_listExpanded)
                label = "已显示全部 " + _displayDevices.Count + " 台设备 · 点击收起";
            else
                label = "还有 " + _collapsedHiddenCount + " 台设备 · 点击展开全部";
            Color ink = Color.FromArgb(255, tc.PrimaryDeep);
            Color inkSoft = Color.FromArgb(190, tc.PrimaryDeep.R, tc.PrimaryDeep.G, tc.PrimaryDeep.B);
            using (Font f = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush b = new SolidBrush(ink))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                // 左侧留出小箭头位置，文字整体居中
                g.DrawString(label, f, b, new RectangleF(r.X, r.Y, r.Width, r.Height), sf);
            }
            // 右侧小箭头（展开=向下，收起=向上）
            float ax = r.Right - 28f;
            float ay = r.Y + r.Height / 2f;
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(inkSoft, 1.7f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                if (_listExpanded)
                    g.DrawLines(pen, new PointF[] { new PointF(ax - 4.5f, ay + 2.2f), new PointF(ax, ay - 2.2f), new PointF(ax + 4.5f, ay + 2.2f) });
                else
                    g.DrawLines(pen, new PointF[] { new PointF(ax - 4.5f, ay - 2.2f), new PointF(ax, ay + 2.2f), new PointF(ax + 4.5f, ay - 2.2f) });
            }
            g.Restore(gs);
        }

        private float SetupAnimFor(DeviceState d)
        {
            if (d == null) return 0f;
            float v;
            if (_setupAnim.TryGetValue(d.Key ?? "", out v)) return v;
            return d.Connected ? 1f : 0f;
        }

        /// <summary>未连接设备点击「设备设置」：不进入页面，弹出从按钮位置展开的玻璃提示（与页面展开使用同一 EaseOutCubic）。</summary>
        private void ShowDisabledSettingsHint(DeviceState d, int idx)
        {
            if (d == null) return;
            _hintKey = d.Key ?? "";
            _hintText = "设备未连接，连接后才能修改设置";
            _hintKind = "lock";
            _hintAnchor = RectangleF.Empty;
            if (idx >= 0 && idx < _setupHits.Count && _setupHits[idx].Width > 4f) _hintAnchor = _setupHits[idx];
            else if (idx >= 0 && idx < _cardsViewport.Height && idx < _displayDevices.Count)
                _hintAnchor = new RectangleF(CardRectForIndex(idx, VisualScrollY()).X + 120f, CardRectForIndex(idx, VisualScrollY()).Y + 8f, 90f, 26f);
            _hintStartMs = _sw.Elapsed.TotalMilliseconds;
            Invalidate();
        }

        private static void DrawLockGlyph(Graphics g, RectangleF box, Color color)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(color, 1.7f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                float w = box.Width, h = box.Height, x = box.X, y = box.Y;
                g.DrawArc(pen, x + w * 0.24f, y + h * 0.06f, w * 0.52f, h * 0.56f, 180f, 180f);
                using (GraphicsPath body = GlassUi.Round(new RectangleF(x + w * 0.14f, y + h * 0.42f, w * 0.72f, h * 0.50f), 2.2f))
                    g.DrawPath(pen, body);
                using (SolidBrush dot = new SolidBrush(color))
                    g.FillEllipse(dot, x + w * 0.44f, y + h * 0.60f, Math.Max(2f, w * 0.12f), Math.Max(2f, h * 0.14f));
            }
        }

        private void DrawCardHint(Graphics g)
        {
            if (_hintStartMs < 0 || string.IsNullOrEmpty(_hintText)) return;
            double now = _sw.Elapsed.TotalMilliseconds;
            double e = now - _hintStartMs;
            if (e < 0 || e >= 2400.0) return;
            float uIn = (float)Math.Min(1.0, e / 260.0);
            float inEase = 1f - (1f - uIn) * (1f - uIn) * (1f - uIn);
            float uOut = (float)Math.Max(0.0, Math.Min(1.0, (e - 2160.0) / 240.0));
            float outA = 1f - uOut * uOut;
            float alpha = Math.Max(0f, Math.Min(1f, inEase * outA));
            if (alpha <= 0.01f) return;
            float scale = 0.92f + 0.08f * inEase - 0.04f * uOut;

            float tw;
            using (StringFormat msf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                msf.FormatFlags |= StringFormatFlags.NoWrap;
                tw = g.MeasureString(_hintText, _fHintToast, 1000, msf).Width;
            }
            float h = 44f;
            float maxW = Math.Max(120f, ClientSize.Width - 24f);
            float w = Math.Min(maxW, tw + 67f);
            float cx, cy;
            if (!_hintAnchor.IsEmpty)
            {
                cx = _hintAnchor.X + _hintAnchor.Width / 2f;
                cy = _hintAnchor.Bottom + 8f + h / 2f;
                if (cy + h / 2f > ClientSize.Height - 14f) cy = _hintAnchor.Top - 8f - h / 2f;
            }
            else
            {
                cx = ClientSize.Width / 2f;
                cy = _cardsViewport.Y + 44f;
            }
            if (cy - h / 2f < 10f) cy = 10f + h / 2f;
            float x = cx - w / 2f;
            if (x < 12f) x = 12f;
            if (x + w > ClientSize.Width - 12f) x = ClientSize.Width - 12f - w;
            if (x < 12f) x = 12f;
            cx = x + w / 2f;

            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(cx, cy);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-cx, -cy);
            GlassUi.DrawGlassToast(g, new RectangleF(x, cy - h / 2f, w, h), _hintText, _hintKind, _fHintToast, alpha);
            g.Restore(gs);
        }

        /// <summary>是否可控制：完全由全局设备页面注册表回调决定，不再硬编码任何型号。</summary>
        private bool IsControllableDevice(DeviceState d)
        {
            if (d == null || CanControlDevice == null) return false;
            try { return CanControlDevice(d); } catch { return false; }
        }

        private string AdaptationTag(DeviceState d)
        {
            if (d == null) return "";
            bool online = d.Online != null && d.Online.HasAny;
            if (IsControllableDevice(d)) return "已适配控制";
            if (d.Kind == DeviceKind.Speaker) return d.HasPercent ? (d.Coarse ? "已适配 JBL 粗电量" : "已适配 JBL 电量") : (d.Profile != null ? "设备资料" : "蓝牙音响");
            if (d.Kind == DeviceKind.Headset) return (d.Profile != null && d.Profile.HasFacts()) ? "适配资料" : "蓝牙耳机";
            if (d.Key == "huawei:cd26se" && !d.HasPercent) return "仅连接";
            if (online) return "仅电量 · 可用网页驱动";
            return "仅电量";
        }

        /// <summary>便携式真无线耳机（AirPods / FreeBuds 等）统一使用分项电量卡片：连接且有任一分项读数即可。</summary>
        internal static bool IsPartsCard(DeviceState d)
        {
            return d != null && d.Connected && d.HasParts && (d.LeftPercent >= 0 || d.RightPercent >= 0 || d.CasePercent >= 0);
        }

        private void DrawOneCard(Graphics g, RectangleF rect, int index, DeviceState d)
        {
            float W = rect.Width, H = rect.Height;
            bool offline = d.IsExtra && !d.Connected;
            bool asleep = d.HasPercent && !d.Live && d.Connected && !d.Charging && !offline;
            bool low = d.HasPercent && !d.Charging && !offline && d.Percent <= LowMarkPercent;
            bool full = d.Charging && d.HasPercent && d.Percent >= 100;
            // 便携耳机（AirPods / FreeBuds 等）实时分项电量：卡片右侧直接显示左耳 / 右耳 / 充电盒图标与电量
            bool showParts = IsPartsCard(d);
            // 当前没有实时电量，但有上一次成功读取的电量：显示「上次 xx%」+ 获取时间 + 非最新提示，不再只显示 --
            bool showHist = !d.HasPercent && d.HasHistory && d.HistoryPercent >= 0 && d.HistoryPercent <= 100
                && d.HistoryUtc > new DateTime(2020, 1, 1);
            Color accent, deep, light;
            GetAccent(d, offline, low, asleep, out accent, out deep, out light);
            bool driveHover = _hoverKey == ("drive" + index);
            bool setupHover = _hoverKey == ("setup" + index) && d.Connected;
            bool hover = _hoverKey == ("card" + index) || _hoverKey == ("drive" + index) || setupHover || _hoverKey == ("info" + index) || _hoverKey == ("remove" + index);
            bool infoHover = _hoverKey == ("info" + index);
            bool removeHover = _hoverKey == ("remove" + index);
            _removeHits[index] = RectangleF.Empty;
            bool customBg = GlassUi.HasCustomBackground;
            GlassTheme theme = GlassUi.Current;

            // 卡片玻璃底：自定义背景图下提高不透明度，保证叠在图上的文字依然清晰
            int cardTop = hover ? 184 : (customBg ? 190 : 146);
            int cardBot = hover ? 152 : (customBg ? 162 : 106);
            GlassUi.DrawGlassPanel(g, rect, 22f, cardTop, cardBot, Color.White, true, hover ? 85 : 60, hover ? 7.5f : 6f);
            if (hover)
            {
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(rect.X + 0.7f, rect.Y + 0.7f, rect.Width - 1.4f, rect.Height - 1.4f), 21.3f))
                using (Pen pen = new Pen(Color.FromArgb(96, accent), 1.4f))
                    g.DrawPath(pen, hp);
            }

            // 图标玻璃底座（休眠时整体降透明度）
            RectangleF tile = new RectangleF(rect.X + 14f, rect.Y + 20f, 48f, 48f);
            GlassUi.DrawGlassPanel(g, tile, 15f, asleep ? 120 : 155, asleep ? 72 : 95, Color.White, false, 0, 0f);
            using (GraphicsPath tp = GlassUi.Round(tile, 15f))
            using (LinearGradientBrush tint = new LinearGradientBrush(tile,
                Color.FromArgb(asleep ? 44 : 72, light), Color.FromArgb(asleep ? 18 : 26, accent), 90f))
            {
                g.FillPath(tint, tp);
            }
            Color iconColor = asleep ? Color.FromArgb(155, deep) : deep;
            if (offline) iconColor = Color.FromArgb(255, 100, 116, 139);
            IconPainter.DrawDevice(g, new RectangleF(tile.X + 12f, tile.Y + 12f, 24f, 24f), d, iconColor, 1.75f);

            // 适配状态文案
            string sub = d.Via ?? "";
            if (!string.IsNullOrEmpty(d.Note))
            {
                string note = d.Note;
                if (sub.Length == 0) sub = note;
                else if (note == sub) { }
                else if (note.StartsWith(sub + " · ", StringComparison.Ordinal)) sub = note;
                else if (sub.StartsWith(note + " · ", StringComparison.Ordinal)) { }
                else sub += " · " + note;
            }
            // 蓝牙音响：直接用资料摘要作为副标题（避免出现重复的“蓝牙 · 蓝牙音响”）
            if (d.Kind == DeviceKind.Speaker && d.Connected && !string.IsNullOrEmpty(d.Note)
                && d.Note.StartsWith("蓝牙音响", StringComparison.Ordinal))
                sub = d.Note;
            if (d.Charging)
            {
                if (d.ChargingInferred)
                {
                    // v18.19：粗档位广播没有硬件充电位，明确标注是按电量上升推断，避免被当成硬件充电状态
                    if (sub.IndexOf("充电中", StringComparison.Ordinal) < 0 && sub.IndexOf("正在充电", StringComparison.Ordinal) < 0)
                        sub += (sub.Length > 0 ? " · " : "") + (full ? "充电完成（按电量连续上升推断）· 仍接电源" : "充电中（按电量连续上升推断）");
                }
                else if (full)
                {
                    if (sub.IndexOf("充电完成", StringComparison.Ordinal) < 0)
                        sub += (sub.Length > 0 ? " · " : "") + "充电完成 · 仍接电源";
                }
                else if (sub.IndexOf("充电中", StringComparison.Ordinal) < 0 && sub.IndexOf("正在充电", StringComparison.Ordinal) < 0)
                {
                    sub += (sub.Length > 0 ? " · " : "") + "充电中";
                }
            }
            if (asleep && sub.IndexOf("休眠", StringComparison.Ordinal) < 0)
                sub += (sub.Length > 0 ? " · " : "") + "休眠中 · 最后已知电量";

            // 适配状态标注：已适配控制 / 仅电量 / 可用网页驱动
            string adaptTag = AdaptationTag(d);
            if (adaptTag.Length > 0 && !sub.StartsWith(adaptTag, StringComparison.Ordinal))
                sub = sub.Length > 0 ? adaptTag + " · " + sub : adaptTag;
            if (showParts)
            {
                // 左/右/盒分项已用图标与百分比展示在第二行右侧，副标题不再重复数字，避免与分项区挤在一起
                string core = d.HeadsetInCase ? "蓝牙 · 耳机在盒内 · 分项电量" : "蓝牙 · 左右耳与充电盒分项电量";
                DateTime ptTs = d.UpdatedUtc > new DateTime(2020, 1, 1) ? d.UpdatedUtc : d.HistoryUtc;
                if (ptTs > new DateTime(2020, 1, 1))
                    core += (!d.Live ? " · 上次 " : " · ") + ptTs.ToLocalTime().ToString("HH:mm");
                sub = (adaptTag.Length > 0 ? adaptTag + " · " : "") + core;
            }

            // 分项耳机：顶行不再放百分比/时间，仅保留右上角移除按钮的空间；其余设备在右侧预留百分比与获取时间区域
            float pctAreaW = showParts ? 0f : 152f;
            float maxTextRight = showParts ? (rect.Right - 66f) : (rect.Right - pctAreaW - 8f);
            float nameX = rect.X + 74f;
            float nameY = rect.Y + 9f;

            // 设备名
            string devName = string.IsNullOrEmpty(d.Name) ? "未知设备" : d.Name;
            float nameW;
            Font nf = _fCardName;
            {
                nameW = g.MeasureString(devName, nf).Width;
                float maxNameW = Math.Max(80f, maxTextRight - nameX - 60f);
                Color nameColor = offline ? Color.FromArgb(255, 71, 85, 105)
                    : (asleep ? Color.FromArgb(255, 51, 65, 85) : GlassUi.Ink);
                using (SolidBrush nb = new SolidBrush(nameColor))
                using (StringFormat df = new StringFormat())
                {
                    df.Trimming = StringTrimming.EllipsisCharacter;
                    df.FormatFlags = StringFormatFlags.NoWrap;
                    df.LineAlignment = StringAlignment.Center;
                    g.DrawString(devName, nf, nb, new RectangleF(nameX, nameY, maxNameW, 24f), df);
                    nameW = Math.Min(nameW, maxNameW);
                }
            }

            // 连接方式胶囊
            string viaTag = "";
            string v = d.Via ?? "";
            if (v.IndexOf("星闪", StringComparison.Ordinal) >= 0) viaTag = "星闪";
            else if (v.IndexOf("2.4G", StringComparison.OrdinalIgnoreCase) >= 0) viaTag = "2.4G";
            else if (v.IndexOf("蓝牙", StringComparison.Ordinal) >= 0) viaTag = "蓝牙";
            else if (v.IndexOf("局域网", StringComparison.Ordinal) >= 0) viaTag = "局域网";
            else if (v.Length > 0) viaTag = v.Length > 6 ? v.Substring(0, 6) : v;
            if (viaTag.Length > 0)
            {
                float vw = MeasurePill(g, viaTag) + 14f;
                float vx = nameX + nameW + 7f;
                if (vx + vw <= maxTextRight - 4f)
                {
                    bool is24 = viaTag == "2.4G";
                    Color vbg = is24 ? Color.FromArgb(asleep ? 160 : 215, 237, 233, 254) : Color.FromArgb(asleep ? 160 : 215, 224, 242, 254);
                    Color vfg = is24 ? Color.FromArgb(255, 109, 40, 217) : Color.FromArgb(255, 3, 105, 161);
                    DrawPill(g, new RectangleF(vx, nameY + 3f, vw, 18f), viaTag, vbg, vfg);
                    nameW = (vx + vw) - nameX;

                    // BatteryHub 低电量红色标签（≤15% 且未在充电；休眠时只变暗不报警）
                    if (low && !asleep)
                    {
                        string lt = "低电量";
                        float lw = MeasurePill(g, lt) + 14f;
                        float lx = nameX + nameW + 6f;
                        if (lx + lw <= maxTextRight - 4f)
                        {
                            DrawPill(g, new RectangleF(lx, nameY + 3f, lw, 18f), lt, Color.FromArgb(220, 254, 226, 226), Color.FromArgb(255, 185, 28, 28));
                            nameW = (lx + lw) - nameX;
                        }
                    }

                    // 全局统一入口：所有已在 DevicePageRegistry 注册设置页的设备（华为星跃 GT / 前行者 X87 / 华为 FreeBuds / JBL Flip 6 …）都显示「设备设置」胶囊
                    _setupHits[index] = RectangleF.Empty;
                    if (IsControllableDevice(d))
                    {
                        string sbadge = "设备设置";
                        float swd = MeasureActionPill(g, sbadge);
                        float sbx = nameX + nameW + 8f;
                        if (sbx + swd <= maxTextRight - 2f)
                        {
                            RectangleF sr = new RectangleF(sbx, rect.Y + 7f, swd, ActionPillH);
                            _setupHits[index] = sr;
                            // 未连接设备：灰色禁用态（断开/连接时用统一缓动过渡），点击不进入页面，改为弹出提示
                            DrawCardActionPill(g, sr, sbadge, 0, false, setupHover, theme, SetupAnimFor(d));
                            nameW = sr.Right - nameX;
                        }
                    }

                    // 设备资料入口胶囊（v18.8 全局统一：每张设备卡片都有设备资料入口）
                    _infoHits[index] = RectangleF.Empty;
                    bool showInfo = CanOpenInfo(d);
                    if (showInfo)
                    {
                        string ibadge = "设备资料";
                        float iw = MeasureActionPill(g, ibadge);
                        float ibx = nameX + nameW + 8f;
                        if (ibx + iw <= maxTextRight - 2f)
                        {
                            RectangleF ir = new RectangleF(ibx, rect.Y + 7f, iw, ActionPillH);
                            _infoHits[index] = ir;
                            DrawCardActionPill(g, ir, ibadge, 1, false, infoHover, theme);
                            nameW = ir.Right - nameX;
                        }
                    }

                    // 网页驱动入口胶囊（玻璃描边风格，跟随主题色）
                    _driveHits[index] = RectangleF.Empty;
                    if (d.Online != null && d.Online.HasAny && !offline)
                    {
                        string badge = string.IsNullOrEmpty(d.Online.BadgeText) ? "网页驱动" : d.Online.BadgeText;
                        badge = badge.Replace("↗", "").Trim();
                        if (badge.Length == 0) badge = "网页驱动";
                        float bw = MeasureActionPill(g, badge);
                        if (bw > 180f) bw = 180f;
                        float bx = nameX + nameW + 8f;
                        if (bx + bw <= maxTextRight - 2f)
                        {
                            RectangleF br = new RectangleF(bx, rect.Y + 7f, bw, ActionPillH);
                            _driveHits[index] = br;
                            DrawCardActionPill(g, br, badge, 2, true, driveHover, theme);
                        }
                    }
                }
            }

            // 副标题（休眠/离线时文字用更深的灰，保证清晰可读）
            Color subColor = offline ? Color.FromArgb(255, 71, 85, 105)
                : (asleep ? Color.FromArgb(255, 51, 65, 85) : Color.FromArgb(255, 30, 41, 59));
            float subRight = showParts ? (rect.Right - 58f - 186f - 10f) : maxTextRight;
            using (SolidBrush sb = new SolidBrush(subColor))
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(sub, _fCardSub, sb, new RectangleF(nameX, rect.Y + 38f, Math.Max(80f, subRight - nameX), 19f), sf);
            }

            if (showParts)
            {
                // ── 便携耳机：第二行右侧 左耳 / 右耳 / 充电盒 三槽位主电量显示（不与顶行操作胶囊重叠）──
                // v18.14：带充电盒的耳机始终保留充电盒槽位，便于在主卡片直接看到盒子电量；
                // 充电盒没有广播（耳机戴在耳内/盒盖合上）时如实显示 --，不伪造读数。
                float areaRight = rect.Right - 58f;
                float areaW = 186f;
                float areaLeft = areaRight - areaW;
                float cellW = areaW / 3f;
                for (int part = 0; part < 3; part++)
                {
                    int pp = part == 0 ? d.LeftPercent : (part == 1 ? d.RightPercent : d.CasePercent);
                    bool missing = pp < 0;
                    bool partCharging = !missing && (part == 0 ? d.LeftCharging : (part == 1 ? d.RightCharging : d.CaseCharging));
                    float cx = areaLeft + part * cellW;
                    float rowY = rect.Y + 34f;
                    bool zero = !missing && pp <= 0;
                    Color partColor = missing ? Color.FromArgb(255, 148, 163, 184)
                        : (partCharging ? Color.FromArgb(255, 37, 99, 235) : (zero ? Color.FromArgb(255, 100, 116, 139) : Color.FromArgb(255, deep)));
                    RectangleF ib = new RectangleF(cx + 1f, rowY + 2f, 15f, 15f);
                    if (part == 0) IconPainter.DrawEarbud(g, ib, true, partColor, 1.65f);
                    else if (part == 1) IconPainter.DrawEarbud(g, ib, false, partColor, 1.65f);
                    else IconPainter.DrawEarCase(g, ib, partColor, 1.65f);
                    using (StringFormat psf = (StringFormat)StringFormat.GenericTypographic.Clone())
                    {
                        psf.LineAlignment = StringAlignment.Center;
                        psf.FormatFlags |= StringFormatFlags.NoWrap;
                        using (SolidBrush pb2 = new SolidBrush(partColor))
                            g.DrawString(missing ? "--" : (pp + "%"), _fPartVal, pb2, new RectangleF(cx + 19f, rowY - 1f, cellW - 19f, 20f), psf);
                    }
                    if (partCharging)
                        IconPainter.DrawBolt(g, new RectangleF(cx + 1f, rowY + 16f, 6f, 6f), Color.FromArgb(255, 37, 99, 235));
                }
            }
            else
            {
                // 电量获取时间（实时获取后记录，显示在百分比下方；历史/非实时读数明确标注「非最新」）
                if (d.HasPercent && d.UpdatedUtc > new DateTime(2020, 1, 1))
                {
                    bool staleVal = !d.Live || !d.Connected || asleep;
                    string gotAt = staleVal ? "上次 " + d.UpdatedUtc.ToLocalTime().ToString("HH:mm:ss")
                        : "获取时间 " + d.UpdatedUtc.ToLocalTime().ToString("HH:mm:ss");
                    using (StringFormat tf2 = new StringFormat())
                    {
                        tf2.Alignment = StringAlignment.Far;
                        tf2.LineAlignment = StringAlignment.Center;
                        tf2.FormatFlags = StringFormatFlags.NoWrap;
                        using (SolidBrush gb = new SolidBrush(Color.FromArgb(225, 71, 85, 105)))
                            g.DrawString(gotAt, _fHint, gb, new RectangleF(rect.Right - 168f, rect.Y + 39f, 148f, 16f), tf2);
                    }
                }
                else if (showHist)
                {
                    string histTime = d.HistoryUtc.ToLocalTime().ToString("MM-dd HH:mm") + " 获取 · 非最新";
                    using (StringFormat tf2 = new StringFormat())
                    {
                        tf2.Alignment = StringAlignment.Far;
                        tf2.LineAlignment = StringAlignment.Center;
                        tf2.FormatFlags = StringFormatFlags.NoWrap;
                        using (SolidBrush gb = new SolidBrush(Color.FromArgb(255, 100, 116, 139)))
                            g.DrawString(histTime, _fTinyHint, gb, new RectangleF(rect.Right - 188f, rect.Y + 39f, 168f, 16f), tf2);
                    }
                }

                // 百分比 + BatteryHub 状态符号（充电中蓝色⚡ / 已充满且仍供电绿色✓）；无实时读数但有历史值时显示「上次 xx%」
                string pct;
                Color pctColor;
                Font pctFont;
                if (d.HasPercent)
                {
                    pct = (d.Coarse ? "≈" : "") + d.Percent + "%";
                    pctColor = asleep ? Color.FromArgb(255, 100, 116, 139) : Color.FromArgb(255, deep);
                    pctFont = _fPct;
                }
                else if (showHist)
                {
                    pct = "上次 " + d.HistoryPercent + "%";
                    pctColor = Color.FromArgb(255, 100, 116, 139);
                    pctFont = _fHistPct;
                }
                else
                {
                    // 小度等无电量但已注册设备设置页（含插件注册）的设备：右侧明确展示「可控制」；USB 音频仅识别连接与资料；其余无电量设备保持原有显示
                    bool xiaoduControllable = IsControllableDevice(d);
                    bool usbAudioOnly = d.Key != null && d.Key.StartsWith("usbaudio:", StringComparison.OrdinalIgnoreCase);
                    bool externalOnly = d.Key != null && d.Key.StartsWith("ext:", StringComparison.OrdinalIgnoreCase);
                    pct = xiaoduControllable ? "可控制" : ((d.Kind == DeviceKind.Speaker || usbAudioOnly || externalOnly) ? "仅资料" : "--");
                    pctColor = (xiaoduControllable || d.Kind == DeviceKind.Speaker || usbAudioOnly || externalOnly) ? Color.FromArgb(255, deep) : Color.FromArgb(255, 100, 116, 139);
                    pctFont = (xiaoduControllable || d.Kind == DeviceKind.Speaker || usbAudioOnly || externalOnly) ? _fCardName : _fPct;
                }

                float textW;
                using (StringFormat tf = (StringFormat)StringFormat.GenericTypographic.Clone())
                {
                    tf.FormatFlags |= StringFormatFlags.NoWrap;
                    textW = g.MeasureString(pct, pctFont, 1000, tf).Width;
                }
                float pctRightEdge = rect.Right - 62f;
                float pctCenterY = rect.Y + (showHist ? 22f : 24f);
                using (StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone())
                {
                    sf.Alignment = StringAlignment.Far;
                    sf.LineAlignment = StringAlignment.Center;
                    sf.FormatFlags |= StringFormatFlags.NoWrap;
                    using (SolidBrush pb = new SolidBrush(pctColor))
                        g.DrawString(pct, pctFont, pb, new RectangleF(rect.Right - 228f, rect.Y + (showHist ? 5f : 6f), 166f, 34f), sf);
                }
                if (d.Charging && d.HasPercent && !asleep)
                {
                    float symSize = 17f;
                    float symX = pctRightEdge - textW - 6f - symSize;
                    float symY = pctCenterY - symSize / 2f - 0.5f;
                    if (full)
                        IconPainter.DrawCheck(g, new RectangleF(symX, symY, symSize, symSize), Color.FromArgb(255, 22, 163, 74), 2.4f);
                    else
                        IconPainter.DrawBolt(g, new RectangleF(symX, symY, symSize, symSize), Color.FromArgb(255, 37, 99, 235));
                }
            }

            // 移除设备按钮（右上角玻璃圆钮，悬停变红，点击后二次确认并清理该设备资料）
            RectangleF rmRect = new RectangleF(rect.Right - 20f - 30f, rect.Y + 9f, 30f, 30f);
            _removeHits[index] = rmRect;
            using (GraphicsPath rp = GlassUi.Round(rmRect, 15f))
            {
                using (SolidBrush rb = new SolidBrush(removeHover ? Color.FromArgb(240, 254, 226, 226) : Color.FromArgb(155, 255, 255, 255)))
                    g.FillPath(rb, rp);
                using (Pen rpen = new Pen(removeHover ? Color.FromArgb(210, 248, 113, 113) : Color.FromArgb(170, 255, 255, 255), 1.1f))
                    g.DrawPath(rpen, rp);
            }
            {
                Color rc = removeHover ? Color.FromArgb(255, 220, 38, 38) : Color.FromArgb(205, 100, 116, 139);
                float cx = rmRect.X + rmRect.Width / 2f, cy = rmRect.Y + rmRect.Height / 2f;
                using (Pen tp = new Pen(rc, 1.55f))
                {
                    tp.StartCap = LineCap.Round; tp.EndCap = LineCap.Round;
                    g.DrawLine(tp, cx - 6.2f, cy - 4.6f, cx + 6.2f, cy - 4.6f);
                    g.DrawLine(tp, cx - 2.4f, cy - 6.2f, cx + 2.4f, cy - 6.2f);
                    g.DrawLine(tp, cx - 4.9f, cy - 4.4f, cx - 4.2f, cy + 6.2f);
                    g.DrawLine(tp, cx + 4.9f, cy - 4.4f, cx + 4.2f, cy + 6.2f);
                    g.DrawLine(tp, cx - 4.2f, cy + 6.2f, cx + 4.2f, cy + 6.2f);
                    g.DrawLine(tp, cx - 1.6f, cy - 1.4f, cx - 1.6f, cy + 3.4f);
                    g.DrawLine(tp, cx + 1.6f, cy - 1.4f, cx + 1.6f, cy + 3.4f);
                }
            }

            // 电量进度条（横贯卡片底部）
            float barX = nameX;
            float barY = rect.Y + 62f;
            float barW = rect.Right - 20f - barX;
            float barH = 8f;
            RectangleF track = new RectangleF(barX, barY, barW, barH);
            using (GraphicsPath tp = GlassUi.Round(track, barH / 2f))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(40, 15, 23, 42)))
                g.FillPath(tb, tp);
            using (GraphicsPath th = GlassUi.Round(new RectangleF(barX, barY + 0.5f, barW, barH / 2f), barH / 4f))
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(48, 255, 255, 255)))
                g.FillPath(hb, th);
            if (showParts)
            {
                // v18.38.1：分项耳机主进度条不再取三项平均：
                // 耳机在充电盒内时显示充电盒电量；取出后显示在用左右耳中较低的一只（先耗尽的那侧）。
                bool mainCharging;
                int mainPct = HeadsetMainPercent(d, out mainCharging);
                if (mainPct > 0 && !offline)
                {
                    Color barDeep, barLight;
                    GetPartBarAccent(mainPct, mainCharging, asleep, offline, out barDeep, out barLight);
                    float fw = Math.Max(barH, barW * Math.Min(100, mainPct) / 100f);
                    RectangleF fr = new RectangleF(barX, barY, fw, barH);
                    using (GraphicsPath fp = GlassUi.Round(fr, barH / 2f))
                    using (LinearGradientBrush lb = new LinearGradientBrush(track, Color.FromArgb(230, barLight), Color.FromArgb(255, edgeColor(barDeep)), 0f))
                        g.FillPath(lb, fp);
                }
            }
            else if (d.HasPercent && d.Percent > 0 && !offline)
            {
                float fw = Math.Max(barH, barW * Math.Min(100, d.Percent) / 100f);
                RectangleF fr = new RectangleF(barX, barY, fw, barH);
                using (GraphicsPath fp = GlassUi.Round(fr, barH / 2f))
                using (LinearGradientBrush lb = new LinearGradientBrush(track,
                    Color.FromArgb(asleep ? 150 : 230, light), Color.FromArgb(asleep ? 175 : 255, edgeColor(deep)), 0f))
                {
                    g.FillPath(lb, fp);
                }
                RectangleF gl = new RectangleF(fr.X + 2f, fr.Y + 1.1f, Math.Max(0f, fr.Width - 4f), 2.2f);
                using (GraphicsPath gp = GlassUi.Round(gl, 1.1f))
                using (SolidBrush gb = new SolidBrush(Color.FromArgb(92, 255, 255, 255)))
                    g.FillPath(gb, gp);
            }
            else if (showHist && d.HistoryPercent > 0)
            {
                // 历史电量：以灰蓝色低对比度条表示「非当前实时值」
                float fw = Math.Max(barH, barW * Math.Min(100, d.HistoryPercent) / 100f);
                RectangleF fr = new RectangleF(barX, barY, fw, barH);
                using (GraphicsPath fp = GlassUi.Round(fr, barH / 2f))
                using (SolidBrush hb2 = new SolidBrush(Color.FromArgb(95, 148, 163, 184)))
                    g.FillPath(hb2, fp);
            }
        }

        private static Color edgeColor(Color c)
        {
            return Color.FromArgb(255, c.R, c.G, c.B);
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

        private float MeasurePill(Graphics g, string text)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            return g.MeasureString(text, _fPill).Width;
        }

        private void DrawPill(Graphics g, RectangleF r, string text, Color bg, Color fg)
        {
            using (GraphicsPath p = GlassUi.Round(r, r.Height / 2f))
            using (SolidBrush b = new SolidBrush(bg))
            using (Pen pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1f))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            using (SolidBrush tb = new SolidBrush(fg))
            using (StringFormat sf = CenterFormat(true))
                g.DrawString(text, _fPill, tb, r, sf);
        }

        // ───────────────────────── 卡片功能按钮（v18.6 加大美化） ─────────────────────────

        private const float ActionPillH = 27f;
        private const float ActionIconSize = 14f;
        private const float ActionArrowW = 7f;

        private static Color MixColor(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return Color.FromArgb(a.A,
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        private float MeasureActionPill(Graphics g, string text)
        {
            float tw = 0f;
            if (!string.IsNullOrEmpty(text))
            {
                using (StringFormat msf = (StringFormat)StringFormat.GenericTypographic.Clone())
                {
                    msf.FormatFlags |= StringFormatFlags.NoWrap;
                    tw = g.MeasureString(text, _fPillBig, 2000, msf).Width;
                }
            }
            return 12f + ActionIconSize + 4f + tw + 3f + ActionArrowW + 12f;
        }

        /// <summary>
        /// 卡片上的功能按钮（设备设置 / 设备资料 / 网页驱动）：
        /// 27px 高的大号胶囊，带渐变填充、顶部玻璃高光、柔和投影、矢量图标与箭头的统一质感。
        /// icon：0=齿轮设置，1=资料卡，2=网页地球；ghost=true 为白底玻璃描边风格。
        /// </summary>
        private void DrawCardActionPill(Graphics g, RectangleF r, string label, int icon, bool ghost, bool hover, GlassTheme theme, float enabled = 1f)
        {
            float rad = r.Height / 2f;
            float on = Math.Max(0f, Math.Min(1f, enabled));
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 柔和投影（悬停时略深，产生轻微浮起感；禁用态更轻更灰）
            RectangleF sh = new RectangleF(r.X, r.Y + (hover ? 2.2f : 1.5f), r.Width, r.Height);
            Color shadowColor = MixColor(theme.PrimaryDeep, Color.FromArgb(100, 116, 139), 1f - on);
            int shadowAlpha = (int)((ghost ? (hover ? 44 : 26) : (hover ? 84 : 52)) * (0.45f + 0.55f * on));
            using (GraphicsPath sp = GlassUi.Round(sh, rad))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(shadowAlpha, shadowColor)))
                g.FillPath(sb, sp);

            // 主体渐变
            Color top, bottom, fg;
            if (ghost)
            {
                top = hover ? Color.FromArgb(255, 255, 255) : Color.FromArgb(246, 255, 255, 255);
                bottom = hover ? Color.FromArgb(255, theme.Soft) : Color.FromArgb(238, 250, 252, 255);
                fg = Color.FromArgb(255, theme.PrimaryDeep);
            }
            else
            {
                Color t0 = MixColor(theme.Primary, Color.White, hover ? 0.26f : 0.12f);
                Color b0 = MixColor(theme.PrimaryDeep, Color.Black, hover ? 0.0f : 0.08f);
                top = Color.FromArgb(255, t0);
                bottom = Color.FromArgb(255, b0);
                fg = Color.White;
            }
            if (on < 0.999f)
            {
                // 未连接：统一过渡到低对比灰色禁用态（颜色随连接状态缓动，而不是硬切）
                top = MixColor(top, Color.FromArgb(244, 247, 251), 1f - on);
                bottom = MixColor(bottom, Color.FromArgb(225, 232, 241), 1f - on);
                fg = MixColor(fg, Color.FromArgb(148, 163, 184), 1f - on);
            }
            using (GraphicsPath bp = GlassUi.Round(r, rad))
            using (LinearGradientBrush lb = new LinearGradientBrush(
                new RectangleF(r.X, r.Y - 0.5f, r.Width, r.Height + 1f), top, bottom, 90f))
                g.FillPath(lb, bp);

            // 顶部玻璃高光
            RectangleF gloss = new RectangleF(r.X + 1.4f, r.Y + 1.1f, r.Width - 2.8f, r.Height * 0.46f);
            using (GraphicsPath gp = GlassUi.Round(gloss, gloss.Height / 2f + 0.4f))
            using (LinearGradientBrush gb = new LinearGradientBrush(gloss,
                Color.FromArgb((int)((ghost ? 0 : (hover ? 124 : 92)) * (0.35f + 0.65f * on)), 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillPath(gb, gp);

            // 描边：实心主题按钮用白色内高光，白底按钮用主题色细描边；禁用态描边转灰
            RectangleF brd = new RectangleF(r.X + 0.55f, r.Y + 0.55f, r.Width - 1.1f, r.Height - 1.1f);
            using (GraphicsPath dp = GlassUi.Round(brd, rad - 0.55f))
            using (Pen pen = new Pen(ghost
                ? Color.FromArgb((int)((hover ? 235 : 180) * (0.55f + 0.45f * on)), MixColor(theme.Primary, Color.FromArgb(148, 163, 184), 1f - on))
                : Color.FromArgb((int)((hover ? 210 : 160) * (0.55f + 0.45f * on)), MixColor(Color.White, Color.FromArgb(203, 213, 225), 1f - on)), 1.1f))
                g.DrawPath(pen, dp);

            // 内容布局：图标 + 文字 + 箭头
            float tw = 0f;
            using (StringFormat msf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                msf.FormatFlags |= StringFormatFlags.NoWrap;
                tw = g.MeasureString(label, _fPillBig, 2000, msf).Width;
            }
            float contentW = ActionIconSize + 4f + tw + 3f + ActionArrowW;
            float cx = r.X + (r.Width - contentW) / 2f;
            float cy = r.Y + r.Height / 2f;

            RectangleF ibox = new RectangleF(cx, cy - ActionIconSize / 2f, ActionIconSize, ActionIconSize);
            DrawActionPillIcon(g, ibox, icon, fg);

            RectangleF trect = new RectangleF(cx + ActionIconSize + 4f, r.Y - 0.5f, tw + 2f, r.Height);
            using (SolidBrush tb = new SolidBrush(fg))
            using (StringFormat tsf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                tsf.FormatFlags |= StringFormatFlags.NoWrap;
                tsf.Alignment = StringAlignment.Near;
                tsf.LineAlignment = StringAlignment.Center;
                g.DrawString(label, _fPillBig, tb, trect, tsf);
            }

            float ax = cx + ActionIconSize + 4f + tw + 3f;
            using (Pen ap = new Pen(Color.FromArgb(ghost ? 225 : 242, fg), 1.75f))
            {
                ap.StartCap = LineCap.Round;
                ap.EndCap = LineCap.Round;
                ap.LineJoin = LineJoin.Round;
                if (icon == 2)
                {
                    // ↗ 外链箭头
                    g.DrawLine(ap, ax + 0.4f, cy + 2.8f, ax + 5.4f, cy - 2.4f);
                    g.DrawLine(ap, ax + 1.6f, cy - 2.6f, ax + 5.6f, cy - 2.6f);
                    g.DrawLine(ap, ax + 5.5f, cy - 2.6f, ax + 5.5f, cy + 1.4f);
                }
                else if (icon == 0 && on < 0.5f)
                {
                    // 未连接禁用态：用锁形图标代替进入箭头，明确表示当前不可修改
                    DrawLockGlyph(g, new RectangleF(ax - 1.2f, cy - 5.6f, 10.5f, 11.2f), fg);
                }
                else
                {
                    // › 进入箭头
                    g.DrawLine(ap, ax + 1.0f, cy - 3.4f, ax + 4.0f, cy);
                    g.DrawLine(ap, ax + 4.0f, cy, ax + 1.0f, cy + 3.4f);
                }
            }
            g.Restore(gs);
        }

        private static void DrawActionPillIcon(Graphics g, RectangleF box, int icon, Color color)
        {
            if (icon == 0)
            {
                IconPainter.DrawGear(g, box, color, 1.25f);
                return;
            }
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = box.X + box.Width / 2f;
            float cy = box.Y + box.Height / 2f;
            using (Pen pen = new Pen(color, 1.35f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                if (icon == 1)
                {
                    // 资料卡 / 小册子
                    RectangleF page = new RectangleF(box.X + 1.4f, box.Y + 0.9f, box.Width - 2.8f, box.Height - 1.8f);
                    using (GraphicsPath pp = GlassUi.Round(page, 2.2f))
                        g.DrawPath(pen, pp);
                    g.DrawLine(pen, box.X + 4.4f, box.Y + 4.7f, box.Right - 4.2f, box.Y + 4.7f);
                    g.DrawLine(pen, box.X + 4.4f, box.Y + 7.2f, box.Right - 4.2f, box.Y + 7.2f);
                    g.DrawLine(pen, box.X + 4.4f, box.Y + 9.7f, box.Right - 6.0f, box.Y + 9.7f);
                }
                else
                {
                    // 地球 / 网页
                    float rr = box.Width * 0.42f;
                    g.DrawEllipse(pen, cx - rr, cy - rr, rr * 2f, rr * 2f);
                    g.DrawEllipse(pen, cx - rr * 0.48f, cy - rr, rr * 0.96f, rr * 2f);
                    g.DrawLine(pen, cx - rr, cy, cx + rr, cy);
                }
            }
            g.Restore(gs);
        }

        // ───────────────────────── 绘制：偏好设置面板 ─────────────────────────

        private void DrawSettings(Graphics g)
        {
            RectangleF r = _settingsRect;
            float sy = r.Y;
            bool customBg = GlassUi.HasCustomBackground;
            GlassTheme theme = GlassUi.Current;
            GlassUi.DrawGlassPanel(g, r, 28f, customBg ? 198 : 148, customBg ? 174 : 110, Color.White, true, 85, 10f);

            bool collapsed = _state.Config.PrefsCollapsed;
            bool headerHover = _hoverKey == "prefstoggle" || _pressedKey == "prefstoggle";
            if (headerHover)
            {
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(r.X + 10f, sy + 6f, r.Width - 20f, 34f), 14f))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(52, 255, 255, 255)))
                    g.FillPath(hb, hp);
            }
            using (SolidBrush tb = new SolidBrush(GlassUi.Ink))
                g.DrawString("偏好设置", _fThLabel, tb, new PointF(r.X + 24f, sy + 14f));
            // 折叠箭头（朝下=展开，朝右=折叠）
            {
                float cx = r.X + 112f, cy = sy + 23f;
                using (Pen cp = new Pen(Color.FromArgb(235, theme.PrimaryDeep), 1.9f))
                {
                    cp.StartCap = LineCap.Round; cp.EndCap = LineCap.Round;
                    if (collapsed)
                    {
                        g.DrawLine(cp, cx - 2.4f, cy - 4.6f, cx + 3.6f, cy);
                        g.DrawLine(cp, cx - 2.4f, cy + 4.6f, cx + 3.6f, cy);
                    }
                    else
                    {
                        g.DrawLine(cp, cx - 4.8f, cy - 2.2f, cx, cy + 3.6f);
                        g.DrawLine(cp, cx + 4.8f, cy - 2.2f, cx, cy + 3.6f);
                    }
                }
            }
            using (StringFormat rf = new StringFormat())
            {
                rf.Alignment = StringAlignment.Far;
                rf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
                    g.DrawString(collapsed ? "已折叠 · 点击展开驱动与偏好设置" : "更改后即时生效 · 点击标题折叠",
                        _fHint, sb, new RectangleF(r.Right - 300f, sy + 15f, 276f, 18f), rf);
            }
            if (collapsed) return;

            DrawToggleRow(g, _toggleRow0, _switch0, 0, "开机自启（普通权限，不接管蓝牙）");
            DrawToggleRow(g, _toggleRow1, _switch1, 1, "自启动时隐藏主窗口，只在任务栏显示电量");
            DrawToggleRow(g, _toggleRow2, _switch2, 2, "在任务栏托盘旁显示鼠标 / 键盘 / 手写笔电量");
            DrawToggleRow(g, _toggleRow3, _switch3, 3, "设备连接时弹出提醒（含蓝牙耳机等）");

            // 分隔线 1
            using (Pen p = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                g.DrawLine(p, r.X + 24f, sy + 114f, r.Right - 24f, sy + 114f);

            // 耳机在盒内时任务栏显示方式（v18.3）
            using (StringFormat lf = CenterFormat(true))
            using (SolidBrush lb = new SolidBrush(GlassUi.InkSoft))
                g.DrawString("耳机任务栏显示", _fThLabel, lb, new RectangleF(r.X + 24f, sy + 118f, 172f, 32f), lf);
            bool hsCase = _state.HeadsetStripDisplayMode != "all";
            GlassUi.DrawGlassButton(g, _hsCaseBtn, "仅充电盒电量", _fButtonSm, _hoverKey == "hscase", _pressedKey == "hscase", hsCase, false, true);
            GlassUi.DrawGlassButton(g, _hsAllBtn, "左右耳 + 充电盒", _fButtonSm, _hoverKey == "hsall", _pressedKey == "hsall", !hsCase, false, true);
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
                g.DrawString("切换后任务栏立即生效", _fHint, hb, new PointF(_hsAllBtn.Right + 12f, sy + 127f));

            // 阈值行
            using (SolidBrush lb = new SolidBrush(GlassUi.InkSoft))
                g.DrawString("低电量提醒阈值", _fThLabel, lb, new PointF(r.X + 24f, sy + 171f));

            // 步进器玻璃胶囊
            GlassUi.DrawGlassPanel(g, _thPill, 16f, 118, 80, Color.White, false, 0, 0f);
            DrawStepperSymbol(g, _thMinus, false, _hoverKey == "th-" || _pressedKey == "th-");
            DrawStepperSymbol(g, _thPlus, true, _hoverKey == "th+" || _pressedKey == "th+");
            using (StringFormat cf = CenterFormat(true))
            using (SolidBrush vb = new SolidBrush(Color.FromArgb(255, theme.PrimaryDeep)))
                g.DrawString(_state.Config.Threshold + "%", _fThVal, vb, new RectangleF(_thPill.X + 28f, _thPill.Y, _thPill.Width - 56f, _thPill.Height), cf);
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
                g.DrawString("≤15% 变红，低于此值弹提醒（默认 5%）", _fHint, hb, new PointF(_thPill.Right + 12f, _thPill.Y + 8f));

            // 测试提醒 / 更新型号库
            GlassUi.DrawGlassButton(g, _btnTest, "测试低电量提醒", _fButtonSm, _hoverKey == "test", _pressedKey == "test", false, false, true);
            string modelText = _updatingIndex ? "更新中…" : "更新型号库";
            GlassUi.DrawGlassButton(g, _btnModelUpdate, modelText, _fButtonSm, _hoverKey == "model", _pressedKey == "model", false, false, !_updatingIndex);

            // 分隔线 2
            using (Pen p = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                g.DrawLine(p, r.X + 24f, sy + 212f, r.Right - 24f, sy + 212f);

            // 主题色行
            using (StringFormat lf = CenterFormat(true))
            using (SolidBrush lb = new SolidBrush(GlassUi.InkSoft))
                g.DrawString("主题色", _fThLabel, lb, new RectangleF(r.X + 24f, sy + 212f, 70f, 30f), lf);
            for (int i = 0; i < GlassUi.Themes.Length && i < _themeHits.Count; i++)
            {
                GlassTheme th = GlassUi.Themes[i];
                RectangleF sr = _themeHits[i];
                bool selected = string.Equals(theme.Key, th.Key, StringComparison.OrdinalIgnoreCase);
                bool hov = _hoverKey == ("theme" + i);
                float grow = hov ? 1.5f : 0f;
                RectangleF cr = new RectangleF(sr.X - grow, sr.Y - grow, sr.Width + grow * 2f, sr.Height + grow * 2f);
                if (selected)
                {
                    using (Pen rp = new Pen(Color.FromArgb(220, th.PrimaryDeep), 1.8f))
                        g.DrawEllipse(rp, cr.X - 4.5f, cr.Y - 4.5f, cr.Width + 9f, cr.Height + 9f);
                    using (Pen rp = new Pen(Color.FromArgb(235, 255, 255, 255), 1.4f))
                        g.DrawEllipse(rp, cr.X - 2.2f, cr.Y - 2.2f, cr.Width + 4.4f, cr.Height + 4.4f);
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
                    IconPainter.DrawCheck(g, new RectangleF(sr.X + 5f, sr.Y + 5f, 14f, 14f), Color.White, 2.0f);
            }

            // 背景图行
            using (StringFormat lf = CenterFormat(true))
            using (SolidBrush lb = new SolidBrush(GlassUi.InkSoft))
                g.DrawString("背景图", _fThLabel, lb, new RectangleF(_btnBgUpload.X - 76f, sy + 212f, 70f, 30f), lf);
            GlassUi.DrawGlassButton(g, _btnBgUpload, "上传背景图…", _fButtonSm, _hoverKey == "bgup", _pressedKey == "bgup", false, false, true);
            bool hasBg = !string.IsNullOrEmpty(_state.Config.BackgroundFile);
            GlassUi.DrawGlassButton(g, _btnBgReset, "恢复默认", _fButtonSm, hasBg && _hoverKey == "bgreset", _pressedKey == "bgreset", false, false, hasBg);

            // 当前外观提示
            string bgText = customBg ? ("自定义：" + Path.GetFileName(GlassUi.BackgroundPath)) : "默认（桌面壁纸磨砂）";
            string lookHint = "主题色与背景图全局生效（主界面 / 设备设置 / 弹窗 / 任务栏电量条） · 当前背景：" + bgText;
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
            using (StringFormat hf = CenterFormat(true))
                g.DrawString(lookHint, _fHint, hb, new RectangleF(r.X + 24f, sy + 246f, r.Width - 48f, 22f), hf);

            // 分隔线 3
            using (Pen p = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                g.DrawLine(p, r.X + 24f, sy + 274f, r.Right - 24f, sy + 274f);

            // 多品牌说明
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(255, 30, 41, 59)))
            using (StringFormat hsf = new StringFormat())
            {
                hsf.Trimming = StringTrimming.EllipsisCharacter;
                hsf.FormatFlags = StringFormatFlags.LineLimit;
                string hub = "多品牌兼容：内置前行者 / EWEADN、华为（CD26 SE / 星跃 GT）、Compx（惠普 / 迈从 / 狼蛛等）驱动；蓝牙设备同步 Windows 电池。"
                    + "\r\n罗技、雷蛇、ROG、雷柏、ATK/VXE、迈从、前行者、狼蛛、Keychron、AirPods 等由兼容引擎 v1.1.0-zh.1 识别。"
                    + "\r\n状态语义同 BatteryHub：≤15% 数字变红并提醒 · 充电中蓝色⚡ · 充满仍供电绿色✓ · 休眠变暗显示最后电量。";
                g.DrawString(hub, _fHub, hb, new RectangleF(r.X + 24f, sy + 282f, r.Width - 48f, 52f), hsf);
            }

            // 分隔线 4
            using (Pen p = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                g.DrawLine(p, r.X + 24f, sy + 342f, r.Right - 24f, sy + 342f);

            // 驱动信息包 / 驱动更新 / 清理数据
            GlassUi.DrawGlassButton(g, _btnExportPack, "导出驱动信息", _fButtonSm, _hoverKey == "exportpack", _pressedKey == "exportpack", false, false, true);
            GlassUi.DrawGlassButton(g, _btnImportPack, "导入驱动信息", _fButtonSm, _hoverKey == "importpack", _pressedKey == "importpack", false, false, true);
            string checkText = _driverChecking ? "检查中…" : "检查驱动更新";
            GlassUi.DrawGlassButton(g, _btnDriverCheck, checkText, _fButtonSm, _hoverKey == "drvcheck", _pressedKey == "drvcheck", false, false, !_driverChecking);
            GlassUi.DrawGlassButton(g, _btnCleanData, "清理无用数据", _fButtonSm, _hoverKey == "cleandata", _pressedKey == "cleandata", false, true, true);

            using (StringFormat df = new StringFormat())
            {
                df.Trimming = StringTrimming.EllipsisCharacter;
                df.FormatFlags = StringFormatFlags.NoWrap;
                df.LineAlignment = StringAlignment.Center;
                using (SolidBrush db = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
                    g.DrawString(_driverStatus, _fHint, db, new RectangleF(r.X + 24f, sy + 390f, r.Width - 48f, 20f), df);
                string lastCheck = string.IsNullOrEmpty(_state.Config.LastDriverCheckUtc)
                    ? "驱动更新：尚未联网检查"
                    : "上次检查：" + _state.Config.LastDriverCheckStatus;
                using (SolidBrush db2 = new SolidBrush(Color.FromArgb(225, 100, 116, 139)))
                    g.DrawString(lastCheck, _fHint, db2, new RectangleF(r.X + 24f, sy + 409f, r.Width - 48f, 18f), df);
            }
        }

        private void DrawToggleRow(Graphics g, RectangleF row, RectangleF sw, int idx, string label)
        {
            string key = "toggle" + idx;
            bool hover = _hoverKey == key;
            if (hover)
            {
                using (GraphicsPath hp = GlassUi.Round(row, 12f))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(34, 255, 255, 255)))
                    g.FillPath(hb, hp);
            }
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush lb = new SolidBrush(Color.FromArgb(255, 30, 41, 59)))
                    g.DrawString(label, _fToggle, lb, new RectangleF(row.X + 4f, row.Y, row.Width - 58f, row.Height), sf);
            }
            DrawSwitch(g, sw, _toggleAnim[idx]);
        }

        private void DrawSwitch(Graphics g, RectangleF sw, float t)
        {
            float radius = sw.Height / 2f;
            using (GraphicsPath sp = GlassUi.Round(sw, radius))
            {
                if (t > 0.01f)
                {
                    using (SolidBrush on = new SolidBrush(Color.FromArgb((int)(232 * t), GlassUi.Current.Primary)))
                        g.FillPath(on, sp);
                }
                using (SolidBrush off = new SolidBrush(Color.FromArgb((int)(82 * (1f - t)), 100, 116, 139)))
                    g.FillPath(off, sp);
            }
            using (GraphicsPath sp2 = GlassUi.Round(new RectangleF(sw.X + 0.6f, sw.Y + 0.6f, sw.Width - 1.2f, sw.Height - 1.2f), radius - 0.6f))
            using (Pen pen = new Pen(Color.FromArgb(160, 255, 255, 255), 1f))
                g.DrawPath(pen, sp2);

            // 玻璃圆钮
            float knobSize = sw.Height - 4f;
            float knobX = sw.X + 2f + t * (sw.Width - knobSize - 4f);
            RectangleF knob = new RectangleF(knobX, sw.Y + 2f, knobSize, knobSize);
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(40, 15, 23, 42)))
                g.FillEllipse(sh, knob.X, knob.Y + 1.2f, knob.Width, knob.Height);
            using (SolidBrush wb = new SolidBrush(Color.White))
                g.FillEllipse(wb, knob);
            using (Pen kp = new Pen(Color.FromArgb(110, 255, 255, 255), 1f))
                g.DrawEllipse(kp, knob.X + 1f, knob.Y + 1f, knob.Width - 2f, knob.Height - 2f);
        }

        private void DrawStepperSymbol(Graphics g, RectangleF r, bool plus, bool hover)
        {
            if (hover)
            {
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(r.X + 2f, r.Y + 2f, r.Width - 4f, r.Height - 4f), 14f))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(80, 255, 255, 255)))
                    g.FillPath(hb, hp);
            }
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (Pen p = new Pen(Color.FromArgb(235, GlassUi.Current.PrimaryDeep), 1.8f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawLine(p, cx - 5.5f, cy, cx + 5.5f, cy);
                if (plus) g.DrawLine(p, cx, cy - 5.5f, cx, cy + 5.5f);
            }
        }

        // ───────────────────────── 绘制：底部操作栏 ─────────────────────────

        private void DrawBottomRow(Graphics g)
        {
            GlassUi.DrawGlassButton(g, _btnFolder, "打开数据文件夹", _fButtonSm, _hoverKey == "folder", _pressedKey == "folder", false, false, true);
            GlassUi.DrawGlassButton(g, _btnExit, "退出程序", _fButtonSm, _hoverKey == "exit", _pressedKey == "exit", false, true, true);

            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Far;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
                    g.DrawString("提示：无线外设休眠时文字变暗并显示最后已知电量，唤醒后自动刷新。", _fHint, fb,
                        new RectangleF(300f, _btnFolder.Y, DesignW - 30f - 300f, 34f), sf);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { GlassUi.AppearanceChanged -= OnAppearanceChanged; } catch { }
                try { if (_timer != null) { _timer.Stop(); _timer.Dispose(); } } catch { }
                try { if (_animTimer != null) { _animTimer.Stop(); _animTimer.Dispose(); } } catch { }
                try { if (_wallpaperBlur != null) _wallpaperBlur.Dispose(); } catch { }
                try { if (_backdropCache != null) _backdropCache.Dispose(); } catch { }
                try { if (_fAppTitle != null) _fAppTitle.Dispose(); } catch { }
                try { if (_fAppSub != null) _fAppSub.Dispose(); } catch { }
                try { if (_fSection != null) _fSection.Dispose(); } catch { }
                try { if (_fSummary != null) _fSummary.Dispose(); } catch { }
                try { if (_fCardName != null) _fCardName.Dispose(); } catch { }
                try { if (_fCardSub != null) _fCardSub.Dispose(); } catch { }
                try { if (_fPct != null) _fPct.Dispose(); } catch { }
                try { if (_fPartVal != null) _fPartVal.Dispose(); } catch { }
                try { if (_fHistPct != null) _fHistPct.Dispose(); } catch { }
                try { if (_fTinyHint != null) _fTinyHint.Dispose(); } catch { }
                try { if (_fPill != null) _fPill.Dispose(); } catch { }
                try { if (_fPillBig != null) _fPillBig.Dispose(); } catch { }
                try { if (_fToggle != null) _fToggle.Dispose(); } catch { }
                try { if (_fButton != null) _fButton.Dispose(); } catch { }
                try { if (_fButtonSm != null) _fButtonSm.Dispose(); } catch { }
                try { if (_fThVal != null) _fThVal.Dispose(); } catch { }
                try { if (_fThLabel != null) _fThLabel.Dispose(); } catch { }
                try { if (_fHint != null) _fHint.Dispose(); } catch { }
                try { if (_fHintToast != null) _fHintToast.Dispose(); } catch { }
                try { if (_fHub != null) _fHub.Dispose(); } catch { }
                try { _sw.Stop(); } catch { }
            }
            base.Dispose(disposing);
        }
    }
}
