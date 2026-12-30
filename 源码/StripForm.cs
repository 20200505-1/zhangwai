using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// 贴在任务栏通知区域（托盘）左侧的电量条，使用分层窗口 + 逐像素透明，外观与系统任务栏图标一致。
    /// </summary>
    public sealed class StripForm : Form
    {
        private sealed class StripItem
        {
            public DeviceState Device;
            public string Text;
            public string Symbol;
            public bool Low;
            public bool Asleep;
            public bool Charging;
            public bool Full;
        }

        private readonly AppState _state;
        private readonly Timer _timer;
        private readonly StripTooltipForm _tipForm;
        private RectangleF _audioRect = RectangleF.Empty;
        private string _audioText = "";
        private readonly List<RectangleF> _itemRects = new List<RectangleF>();
        private List<DeviceState> _itemsCache = new List<DeviceState>();
        private int _hoverIndex = -1;
        // v18.43.2：右键菜单打开期间不让悬浮详情重新弹出（它也是 TopMost，会盖住菜单底部）；
        // 鼠标离开电量条后自动恢复悬浮提示。
        private bool _suppressHover = false;
        private float _scale;
        private Font _font;
        private Font _symFont;
        private Font _smallFont;
        // 关闭任务栏透明引擎时，电量条改为贴合原生任务栏的无底胶囊样式（类似系统托盘图标）。
        private Font _nativeFont;
        private Font _nativeSymFont;
        private Font _nativeSmallFont;
        private bool _useNativeStyle;
        private bool _lastNativeStyle;
        private bool _pointerInside;
        // v18.44.6：桌面歌词打开时的任务栏实时播放状态段
        private RectangleF _mediaRect = RectangleF.Empty;
        private float _mediaLabelW = 0f;
        private float _mediaTimeW = 0f;
        private string _mediaLabel = "";
        private string _mediaTimeText = "";
        private int _mediaState = 0;
        private TaskbarMediaSnapshot _mediaSnap;
        private bool _darkText = true;
        private bool _sampledDarkText = true;
        private string _lastItemSig = "";
        private int _lastW = 0;
        private int _lastH = 0;
        private int _lastX = -99999;
        private int _lastY = -99999;

        public Action OpenMainRequested;
        public Action ContextMenuRequested;
        public ContextMenuStrip PopupMenu;

        public StripForm(AppState state)
        {
            _state = state;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(200, 32);
            Location = new Point(-3000, -3000);
            Text = "掌外 ZhangwaiHub 任务栏电量条";
            BackColor = Color.Black;
            _scale = DetectScale();
            _font = new Font("Segoe UI", 14.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            _symFont = new Font("Segoe UI Symbol", 12.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
            _smallFont = new Font("Segoe UI", 12.0f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            _nativeFont = new Font("Segoe UI", 13.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            _nativeSymFont = new Font("Segoe UI Symbol", 11.6f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
            _nativeSmallFont = new Font("Segoe UI", 11.2f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            if (_state != null && _state.Config != null && _state.Config.ShowTaskbarMedia) TryStartMediaMonitor();
            _tipForm = new StripTooltipForm();

            _timer = new Timer();
            _timer.Interval = 500;
            _timer.Tick += delegate { EnsureTopMostAboveTaskbar(); Render(false); };
            _timer.Start();
            try { _state.Changed += OnStateChanged; } catch { }
        }

        private static void TryStartMediaMonitor()
        {
            try { TaskbarMediaMonitor.EnsureStarted(); } catch { }
        }

        /// <summary>
        /// v18.43.2：Win11 透明任务栏（Shell_TrayWnd）本身也是 TopMost，用户点一下任务栏或托盘后
        /// 它可能排到电量条前面；因为任务栏背景透明，电量条看起来还在，但鼠标点击全被任务栏截走（无反应）。
        /// 定时把电量条重新置顶，保证左键打开主界面 / 右键菜单始终能收到点击。
        /// </summary>
        private void EnsureTopMostAboveTaskbar()
        {
            try
            {
                if (!IsHandleCreated || !Visible) return;
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            catch { }
        }

        private void OnStateChanged()
        {
            RefreshNow();
        }

        /// <summary>配置或设备显隐变化后立即刷新一次电量条，避免等待 400ms 定时器导致状态栏与界面不同步。</summary>
        public void RefreshNow()
        {
            if (IsDisposed) return;
            try
            {
                if (!IsHandleCreated) return;
                if (InvokeRequired)
                {
                    BeginInvoke(new Action(delegate { if (!IsDisposed) Render(true); }));
                    return;
                }
                Render(true);
            }
            catch { }
        }

        /// <summary>
        /// 返回任务栏电量条当前所在的屏幕矩形，用作连接弹窗缩放动画的起点与归宿。
        /// 电量条隐藏时回退到系统托盘通知区域，保证弹窗始终从右下角“本软件的位置”进出。
        /// </summary>
        public Rectangle GetAnchorBounds()
        {
            if (Visible && _lastW > 0 && _lastH > 0 && _lastX > -100000 && _lastY > -100000)
                return new Rectangle(_lastX, _lastY, _lastW, _lastH);
            try
            {
                IntPtr shell = Native.FindWindowW("Shell_TrayWnd", null);
                if (shell != IntPtr.Zero)
                {
                    IntPtr tray = Native.FindWindowExW(shell, IntPtr.Zero, "TrayNotifyWnd", null);
                    Native.RECT tr;
                    if (tray != IntPtr.Zero && Native.GetWindowRect(tray, out tr) && tr.Right - tr.Left > 8 && tr.Bottom - tr.Top > 8)
                        return new Rectangle(tr.Left, tr.Top, tr.Right - tr.Left, tr.Bottom - tr.Top);
                    Native.RECT tb;
                    if (Native.GetWindowRect(shell, out tb) && tb.Right - tb.Left > 8)
                    {
                        int w = (int)(140 * _scale);
                        int h = Math.Max(24, (int)(40 * _scale));
                        return new Rectangle(tb.Right - w, tb.Bottom - h, w, h);
                    }
                }
            }
            catch { }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            return new Rectangle(wa.Right - 150, wa.Bottom - 2, 150, 40);
        }

        private static float DetectScale()
        {
            try
            {
                uint dpi = Native.GetDpiForSystem();
                if (dpi >= 72 && dpi <= 480) return dpi / 96f;
            }
            catch { }
            return 1f;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00080000; // WS_EX_LAYERED
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs pevent)
        {
            // 分层窗口由 UpdateLayeredWindow 负责绘制，不需要 WinForms 背景。
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) { _hoverIndex = -1; HideTooltipNow(); }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Render(true);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_suppressHover) return;
            int idx = -1;
            PointF pt = new PointF(e.X, e.Y);
            if (_mediaRect != RectangleF.Empty && _mediaRect.Contains(pt))
            {
                _hoverIndex = -1;
                HideTooltipNow();
                return;
            }
            for (int i = 0; i < _itemRects.Count && i < _itemsCache.Count; i++)
            {
                if (_itemRects[i].Contains(pt)) { idx = i; break; }
            }
            _hoverIndex = idx;
            if (idx >= 0) ShowTooltipFor(idx);
            else HideTooltipNow();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _pointerInside = true;
            if (_useNativeStyle && IsHandleCreated) Render(true);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _suppressHover = false;
            _hoverIndex = -1;
            HideTooltipNow();
            bool wasInside = _pointerInside;
            _pointerInside = false;
            if (wasInside && _useNativeStyle && IsHandleCreated) Render(true);
        }

        private void ShowTooltipFor(int idx)
        {
            if (idx < 0 || idx >= _itemsCache.Count || idx >= _itemRects.Count) { HideTooltipNow(); return; }
            try
            {
                _tipForm.Threshold = _state.Config.Threshold;
                RectangleF ir = _itemRects[idx];
                Rectangle screenRect = new Rectangle(Left + (int)ir.X, Top + (int)ir.Y, (int)Math.Max(1f, ir.Width), (int)Math.Max(1f, ir.Height));
                _tipForm.ShowFor(_itemsCache[idx], screenRect);
            }
            catch (Exception ex) { try { _state.Log("strip tooltip error: " + ex.Message); } catch { } }
        }

        private void HideTooltipNow()
        {
            try { if (_tipForm != null) _tipForm.HideTip(); } catch { }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
            {
                if (_mediaRect != RectangleF.Empty && _mediaRect.Contains(new PointF(e.X, e.Y)))
                {
                    TaskbarMediaSnapshot ms = _mediaSnap;
                    if (ms != null && ms.HasSession)
                    {
                        try { TaskbarMediaMonitor.TryTogglePlayPause(); } catch { }
                        return;
                    }
                }
                if (OpenMainRequested != null) OpenMainRequested();
            }
            else if (e.Button == MouseButtons.Right)
            {
                _suppressHover = true;
                _hoverIndex = -1;
                HideTooltipNow();
                if (ContextMenuRequested != null) ContextMenuRequested();
                else if (PopupMenu != null) PopupMenu.Show(Cursor.Position);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _state.Changed -= OnStateChanged; } catch { }
                _timer.Stop();
                _timer.Dispose();
                try { if (_tipForm != null) { _tipForm.Dispose(); } } catch { }
                if (_font != null) _font.Dispose();
                if (_symFont != null) _symFont.Dispose();
                if (_smallFont != null) _smallFont.Dispose();
                if (_nativeFont != null) _nativeFont.Dispose();
                if (_nativeSymFont != null) _nativeSymFont.Dispose();
                if (_nativeSmallFont != null) _nativeSmallFont.Dispose();
            }
            base.Dispose(disposing);
        }

        public void SetVisibleForConfig(bool show)
        {
            if (show)
            {
                if (!Visible)
                {
                    Show();
                    Render(true);
                }
            }
            else
            {
                if (Visible) Hide();
            }
        }

        /// <summary>v18.3：按耳机显示模式生成任务栏电量文字（独立静态方法，便于自检与界面共用同一套逻辑）。</summary>
        public static string ComposeStripText(DeviceState d, string headsetMode, out int shownMin, out bool anyCharging, out bool anyShown)
        {
            shownMin = 100;
            anyCharging = false;
            anyShown = false;
            if (d == null) return "--";
            // v18.39.1：任务栏显示模式不再依赖不可靠的“盒内”判定（耳机满电放回盒内时充电位为 0，
            // 旧逻辑会误判为盒外，导致「左右耳 + 充电盒」切换后任务栏仍只显示单个电量）。
            // 只要设备上报了分项电量（左/右/盒），就按用户选择的模式显示；无分项时回退原有单电量逻辑。
            bool multi = d.HasParts
                && (d.LeftPercent >= 0 || d.RightPercent >= 0 || d.CasePercent >= 0);
            if (multi && headsetMode == "all")
            {
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                if (d.LeftPercent >= 0) { sb.Append("左").Append(d.LeftPercent).Append("% "); shownMin = Math.Min(shownMin, d.LeftPercent); anyShown = true; anyCharging |= d.LeftCharging; }
                if (d.RightPercent >= 0) { sb.Append("右").Append(d.RightPercent).Append("% "); shownMin = Math.Min(shownMin, d.RightPercent); anyShown = true; anyCharging |= d.RightCharging; }
                if (d.CasePercent >= 0) { sb.Append("盒").Append(d.CasePercent).Append("%"); shownMin = Math.Min(shownMin, d.CasePercent); anyShown = true; anyCharging |= d.CaseCharging; }
                return anyShown ? sb.ToString().Trim() : "--";
            }
            if (multi && d.CasePercent >= 0)
            {
                // 「仅充电盒电量」模式：有充电盒读数时只显示充电盒电量，任务栏更紧凑。
                shownMin = d.CasePercent;
                anyCharging = d.CaseCharging;
                anyShown = true;
                return "盒" + d.CasePercent + "%";
            }
            if (d.HasPercent)
            {
                shownMin = d.Percent;
                anyCharging = d.Charging;
                anyShown = true;
                return (d.Coarse ? "≈" : "") + d.Percent + "%";
            }
            // v18.19：当前读不到实时电量但留有上一次成功获取值——全局通用（鼠标/键盘/耳机/音响等），
            // 不再显示 "--"，以灰色“上次 NN%”展示并配合悬浮提示说明它不是最新电量。
            if (d.HasHistoryValue)
            {
                shownMin = d.HistoryPercent;
                anyCharging = false;
                anyShown = true;
                return "上次" + d.HistoryPercent + "%";
            }
            return "--";
        }

        private void Render(bool force)
        {
            if (!IsHandleCreated) return;
            try { RenderCore(force); }
            catch (Exception ex)
            {
                try { _state.Log("strip render error: " + ex.Message); } catch { }
            }
        }

        private void RenderCore(bool force)
        {
            if (!_state.Config.ShowStrip)
            {
                if (Visible) Hide();
                return;
            }

            // 是否处于原生任务栏外观：透明引擎未开启、未连接到任务栏，或当前场景本来就生效为 Normal。
            // 原生任务栏没有胶囊底，托盘文字/图标是单色系统前景色；此时电量条也必须用无底单色样式，
            // 否则半透明深色/亮色胶囊会像贴在系统任务栏上的外挂浮层，非常突兀。
            bool transparentTaskbarActive = false;
            try
            {
                TaskbarTransparencyConfig tbCfg = _state.Config.TaskbarTransparency;
                if (tbCfg != null && tbCfg.Enabled)
                {
                    TaskbarEngineSnapshot tbSnap = TaskbarEngine.GetSnapshot(_state.Config);
                    string eff = tbSnap != null && tbSnap.Attached ? (tbSnap.Effective ?? "") : "";
                    transparentTaskbarActive = tbSnap != null && tbSnap.Attached
                        && !string.IsNullOrEmpty(eff)
                        && !string.Equals(eff, "normal", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { transparentTaskbarActive = false; }
            bool useNativeStyle = !transparentTaskbarActive;
            _useNativeStyle = useNativeStyle;
            bool systemLightTheme = IsSystemLightTheme();

            List<DeviceState> all = _state.Snapshot();
            string headsetMode = _state.HeadsetStripDisplayMode;
            AudioOutputDevice audioOut = _state.CurrentAudioOutputDevice;
            string audioName = audioOut != null && !string.IsNullOrEmpty(audioOut.Name) ? audioOut.Name : _state.CurrentAudioOutputName;
            string audioShort = DeviceDisplayRules.ShortOutputName(audioName);
            List<DeviceState> eligible = new List<DeviceState>();
            for (int i = 0; i < all.Count; i++)
            {
                DeviceState d = all[i];
                if (d.IsExtra && !d.Connected) continue; // 未连接的已配对蓝牙耳机不在任务栏占位
                if (d.IsExtra && !d.HasPercent && !d.HasHistoryValue) continue; // 未读到电量且无历史值的其他外设不在任务栏显示空占位
                if (_state.IsStripDeviceHidden(d.Key)) continue; // 用户右键菜单关闭了该设备的状态栏显示
                eligible.Add(d);
            }
            List<DeviceState> ordered = audioOut != null
                ? DeviceDisplayRules.OrderForDisplay(eligible, _state.Config, audioOut)
                : DeviceDisplayRules.OrderForDisplay(eligible, _state.Config, audioName);
            int hiddenByLimit;
            List<DeviceState> limited = DeviceDisplayRules.LimitForDisplay(ordered, _state.Config.StripMaxDevices, out hiddenByLimit);
            // v18.38.2 / v18.43.1：当前音频输出与下方可见电量条目是同一台设备时（含改名蓝牙耳机、小度蓝牙名 ↔ 局域网名），
            // 不再单独显示左侧音频输出文字；如果对应设备被用户在状态栏关闭、移除，或因数量上限/筛选未显示，
            // 音频输出文字也必须同步隐藏，避免“设备已隐藏但状态栏还残留名称”。只有系统本机扬声器等未纳入设备卡片的输出才保留文字。
            bool audioCoveredByDevice = false;
            bool audioMatchedAny = false;
            bool audioMatchedHidden = false;
            bool audioMatchedEligible = false;
            for (int i = 0; i < all.Count; i++)
            {
                DeviceState d = all[i];
                if (!(audioOut != null ? DeviceDisplayRules.IsAudioOutputDevice(d, audioOut)
                    : DeviceDisplayRules.IsAudioOutputDevice(d, audioName))) continue;
                audioMatchedAny = true;
                if (_state.IsStripDeviceHidden(d.Key)) audioMatchedHidden = true;
                for (int j = 0; j < eligible.Count; j++)
                    if (string.Equals(eligible[j].Key, d.Key, StringComparison.OrdinalIgnoreCase)) { audioMatchedEligible = true; break; }
            }
            for (int i = 0; i < limited.Count; i++)
            {
                if (audioOut != null ? DeviceDisplayRules.IsAudioOutputDevice(limited[i], audioOut)
                    : DeviceDisplayRules.IsAudioOutputDevice(limited[i], audioName))
                {
                    audioCoveredByDevice = true;
                    break;
                }
            }
            bool audioRemoved = _state.IsAudioOutputOfRemovedDevice(audioName);
            // v18.43.2：小度音箱启动后需要一段时间做局域网 SSDP 发现，期间快照里还没有它的设备卡片；
            // 如果用户已在状态栏关闭小度，音频输出文字不能在这段空窗期（或离线期间）重新露出来。
            // 按“隐藏列表里的已知小度 → 当前音频输出也是小度品牌”匹配；其他设备仍走上面的设备卡片匹配。
            bool audioHiddenKnown = false;
            if (!audioMatchedAny && audioShort.Length > 0)
            {
                try
                {
                    List<string> hiddenKeys = _state.Config.StripHiddenDevices;
                    if (hiddenKeys != null && hiddenKeys.Count > 0)
                    {
                        if (IconPainter.IsXiaoduName(audioName))
                        {
                            for (int i = 0; i < hiddenKeys.Count; i++)
                            {
                                string hk = hiddenKeys[i] ?? "";
                                if (hk.StartsWith("xiaodu:", StringComparison.OrdinalIgnoreCase)) { audioHiddenKnown = true; break; }
                            }
                        }
                    }
                }
                catch { }
            }
            bool audioOverflowed = audioMatchedEligible && !audioCoveredByDevice;
            bool showAudio = audioShort.Length > 0 && !audioCoveredByDevice
                && !(audioMatchedAny && audioMatchedHidden) && !audioHiddenKnown && !audioRemoved && !audioOverflowed;
            List<StripItem> items = new List<StripItem>();
            for (int i = 0; i < limited.Count; i++)
            {
                DeviceState d = limited[i];
                StripItem it = new StripItem();
                it.Device = d;
                int shownMin;
                bool anyCharging, anyShown;
                it.Text = ComposeStripText(d, headsetMode, out shownMin, out anyCharging, out anyShown);
                it.Asleep = anyShown && !d.Live && d.Connected && !anyCharging;
                it.Full = anyCharging && anyShown && shownMin >= 100;
                it.Charging = anyCharging && !it.Full;
                it.Low = anyShown && !anyCharging && shownMin <= Math.Max(15, _state.Config.Threshold) && (d.HasPercent || d.HasParts); // 历史值只做灰色参考，不触发低电量醒目色
                it.Symbol = it.Charging ? "⚡" : (it.Full ? "✓" : "");
                items.Add(it);
            }
            _itemsCache = new List<DeviceState>();
            for (int i = 0; i < items.Count; i++) _itemsCache.Add(items[i].Device);

            // v18.44.6：在任务栏电量条左侧追加实时播放状态段；v18.45 起由设置页开关控制，
            // 并支持未打开桌面歌词的主流音乐平台（通过系统媒体会话显示曲目/播放状态）。
            bool mediaEnabled = _state != null && _state.Config != null && _state.Config.ShowTaskbarMedia;
            try
            {
                TaskbarMediaMonitor.SetEnabled(mediaEnabled);
                if (mediaEnabled) TaskbarMediaMonitor.EnsureStarted();
            }
            catch { }
            TaskbarMediaSnapshot mediaSnap = null;
            try { if (mediaEnabled) mediaSnap = TaskbarMediaMonitor.Snapshot; } catch { mediaSnap = null; }
            // v18.46：任务栏歌词改由独立的任务栏歌词窗口（内嵌 / 沉浸 / Dock / 悬浮）显示，
            // 电量条只保留电量与音频输出信息，避免同一任务栏出现两段重复播放状态。
            bool showMedia = false;
            string mediaRaw = "";
            string mediaTime = "";
            int mediaState = 0;
            if (showMedia)
            {
                if (mediaSnap.HasSession)
                {
                    mediaState = mediaSnap.Playing ? 1 : 2;
                    // v18.45.1：桌面歌词已在桌面显示时任务栏只显示播放状态（曲名-歌手 + 进度 + 播放/暂停），
                    // 不在任务栏重复显示同一句歌词，避免两处文字重复。
                    if (!string.IsNullOrEmpty(mediaSnap.Title))
                    {
                        mediaRaw = mediaSnap.Artist.Length > 0 ? (mediaSnap.Title + " - " + mediaSnap.Artist) : mediaSnap.Title;
                    }
                    else
                    {
                        mediaRaw = mediaSnap.Playing ? "正在播放" : "已暂停";
                    }
                    if (mediaSnap.DurationMs > 0)
                    {
                        long mpos = mediaSnap.PositionMs;
                        if (mpos > mediaSnap.DurationMs) mpos = mediaSnap.DurationMs;
                        mediaTime = FormatMediaTime(mpos) + " / " + FormatMediaTime(mediaSnap.DurationMs);
                    }
                }
                else
                {
                    mediaRaw = "桌面歌词已开启";
                    mediaState = 0;
                }
            }

            // 内容未变化时跳过整块分层窗口重绘（原先每 400ms 重建位图并 UpdateLayeredWindow，空闲时也持续占用 GDI/CPU）
            System.Text.StringBuilder sigB = new System.Text.StringBuilder();
            sigB.Append(GlassUi.Current.Key).Append('|').Append(_state.Config.Threshold).Append('|').Append(headsetMode).Append('|')
                .Append("native=").Append(useNativeStyle ? "1" : "0").Append(':').Append(systemLightTheme ? "1" : "0").Append(':')
                .Append(_pointerInside ? "1" : "0").Append('|')
                .Append("audio=").Append(showAudio ? "1:" : "0:").Append(audioName).Append('|');
            sigB.Append("media=").Append(showMedia ? "1" : "0").Append(':').Append(mediaState).Append(':')
                .Append(showMedia ? mediaRaw : "").Append(':').Append(showMedia ? mediaTime : "").Append(':')
                .Append(showMedia && mediaState == 1 ? ((Environment.TickCount / 170) % 6).ToString() : "").Append('|');
            for (int i = 0; i < items.Count; i++)
            {
                StripItem si = items[i];
                sigB.Append(si.Device.Key).Append(':').Append((int)si.Device.Kind).Append(':').Append(si.Text).Append(':')
                    .Append(si.Symbol).Append(':').Append(si.Low ? '1' : '0').Append(si.Asleep ? '1' : '0')
                    .Append(si.Charging ? '1' : '0').Append(si.Full ? '1' : '0').Append(';');
            }
            string itemSig = sigB.ToString();
            if (!force && itemSig == _lastItemSig && _lastW > 0 && _lastH > 0)
            {
                int px, py;
                if (!FindTaskbarAnchor(_lastW, _lastH, out px, out py))
                {
                    if (Visible) Hide();
                    return;
                }
                if (px == _lastX && py == _lastY && Visible)
                {
                    RefreshTooltip();
                    return;
                }
            }

            float s = _scale;
            float padL = (useNativeStyle ? 8f : 5f) * s;
            float padR = (useNativeStyle ? 8f : 5f) * s;
            float iconSize = (useNativeStyle ? 21f : 22f) * s;
            float iconGap = (useNativeStyle ? 4f : 3f) * s;
            float groupGap = (useNativeStyle ? 12f : 10f) * s;
            float height = 27f * s;
            Font font = useNativeStyle ? _nativeFont : _font;
            Font symFont = useNativeStyle ? _nativeSymFont : _symFont;
            Font smallFont = useNativeStyle ? _nativeSmallFont : _smallFont;

            float totalW = padL + padR;
            List<float> widths = new List<float>();
            List<float> symWidths = new List<float>();
            float audioTextW = 0f, audioW = 0f;
            float mediaLabelW = 0f, mediaTimeW = 0f, mediaW = 0f;
            string mediaLabel = "";
            _audioText = showAudio ? audioShort : "";
            using (Bitmap measureBmp = new Bitmap(1, 1))
            using (Graphics mg = Graphics.FromImage(measureBmp))
            using (StringFormat mf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                mf.FormatFlags |= StringFormatFlags.NoWrap;
                if (showMedia)
                {
                    mediaLabel = FitMediaText(mg, mediaRaw, font, 300f * s, mf);
                    mediaLabelW = string.IsNullOrEmpty(mediaLabel) ? 0f : mg.MeasureString(mediaLabel, font, 1000, mf).Width + 1f * s;
                    mediaTimeW = string.IsNullOrEmpty(mediaTime) ? 0f : mg.MeasureString(mediaTime, smallFont, 1000, mf).Width + 1f * s;
                    mediaW = iconSize + 4f * s + mediaLabelW + (mediaTimeW > 0f ? 8f * s + mediaTimeW : 0f) + 2f * s;
                    totalW += mediaW;
                    if (showAudio || items.Count > 0) totalW += groupGap;
                }
                if (showAudio)
                {
                    audioTextW = mg.MeasureString(audioShort, font, 1000, mf).Width;
                    audioW = iconSize + iconGap + audioTextW + 1f * s;
                    totalW += audioW;
                    if (items.Count > 0) totalW += groupGap;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    if (i > 0) totalW += groupGap;
                    float tw = mg.MeasureString(items[i].Text, font, 1000, mf).Width;
                    float sw2 = string.IsNullOrEmpty(items[i].Symbol) ? 0f : mg.MeasureString(items[i].Symbol, symFont, 1000, mf).Width + 1.0f * s;
                    widths.Add(tw);
                    symWidths.Add(sw2);
                    totalW += iconSize + iconGap + sw2 + tw + 1f * s;
                }
            }
            int W = (int)Math.Ceiling(totalW);
            int H = (int)Math.Ceiling(height);
            _mediaLabel = showMedia ? mediaLabel : "";
            _mediaLabelW = showMedia ? mediaLabelW : 0f;
            _mediaTimeText = showMedia ? mediaTime : "";
            _mediaTimeW = showMedia ? mediaTimeW : 0f;
            _mediaState = mediaState;
            _mediaSnap = mediaSnap;

            // 记录每个“图标+电量”条目的命中区域（悬浮提示用）；音频输出段不参与设备悬浮提示
            float cursorX = padL;
            _mediaRect = RectangleF.Empty;
            if (showMedia)
            {
                _mediaRect = new RectangleF(cursorX, 0f, mediaW, H);
                cursorX += mediaW;
                if (showAudio || items.Count > 0) cursorX += groupGap;
            }
            float itemsStartX = cursorX;
            _audioRect = RectangleF.Empty;
            if (showAudio)
            {
                _audioRect = new RectangleF(itemsStartX, 0f, audioW, H);
                itemsStartX += audioW + (items.Count > 0 ? groupGap : 0f);
            }
            _itemRects.Clear();
            {
                float rx = itemsStartX;
                for (int i = 0; i < items.Count; i++)
                {
                    if (i > 0) rx += groupGap;
                    float iw = iconSize + iconGap + symWidths[i] + widths[i] + 1f * s;
                    _itemRects.Add(new RectangleF(rx, 0f, iw, H));
                    rx += iw;
                }
            }

            int x, y;
            bool taskbarVisible = FindTaskbarAnchor(W, H, out x, out y);
            if (!taskbarVisible)
            {
                if (Visible) Hide();
                return;
            }

            if (force || x != _lastX || y != _lastY || W != _lastW || H != _lastH || useNativeStyle != _lastNativeStyle)
            {
                _sampledDarkText = SampleTaskbarIsLight(x, y, W, H);
            }
            // v18.44.5：文字/图标配色——自动跟随任务栏明暗，或强制浅色/深色/自定义颜色
            string colorMode = AppState.NormalizeStripColorMode(_state.Config.StripColorMode);
            Color customBase;
            bool hasCustom = TryParseStripColor(_state.Config.StripColorHex, out customBase);
            bool autoColor = colorMode == "auto" || string.IsNullOrEmpty(colorMode);
            if (useNativeStyle && autoColor) _darkText = systemLightTheme;
            else if (colorMode == "dark") _darkText = true;
            else if (colorMode == "light") _darkText = false;
            else if (colorMode == "custom" && hasCustom) _darkText = PerceivedLuma(customBase) < 145f;
            else _darkText = _sampledDarkText;
            if (!Visible && _state.Config.ShowStrip)
            {
                Location = new Point(x, y);
                Size = new Size(W, H);
                Show();
            }

            using (Bitmap bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb(0, 0, 0, 0));
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                    Color normal, muted, lowColor, symBlue, symGreen, outColor;
                    bool customActive = colorMode == "custom" && hasCustom;
                    if (useNativeStyle && autoColor)
                    {
                        // 原生任务栏托盘风格：单色前景，不用主题色的蓝/绿图标，避免破坏系统任务栏统一感。
                        if (_darkText)
                        {
                            normal = Color.FromArgb(255, 26, 26, 26);
                            muted = Color.FromArgb(150, 26, 26, 26);
                            lowColor = Color.FromArgb(255, 196, 43, 28);
                        }
                        else
                        {
                            normal = Color.FromArgb(255, 255, 255, 255);
                            muted = Color.FromArgb(170, 255, 255, 255);
                            lowColor = Color.FromArgb(255, 255, 153, 164);
                        }
                        symBlue = normal;
                        symGreen = normal;
                        outColor = normal;
                    }
                    else if (customActive)
                    {
                        normal = Color.FromArgb(255, customBase.R, customBase.G, customBase.B);
                        Color mixTarget = _darkText ? Color.FromArgb(255, 52, 64, 84) : Color.FromArgb(255, 170, 184, 204);
                        muted = BlendStripColor(normal, mixTarget, 0.42f);
                        lowColor = _darkText ? Color.FromArgb(255, 185, 28, 28) : Color.FromArgb(255, 255, 132, 122);
                        symBlue = normal;
                        symGreen = normal;
                        outColor = normal;
                    }
                    else
                    {
                        normal = _darkText ? Color.FromArgb(255, 4, 90, 42) : Color.FromArgb(255, 134, 239, 172);
                        muted = _darkText ? Color.FromArgb(255, 28, 38, 54) : Color.FromArgb(255, 196, 208, 224);
                        lowColor = _darkText ? Color.FromArgb(255, 185, 28, 28) : Color.FromArgb(255, 255, 120, 110);
                        symBlue = _darkText ? Color.FromArgb(255, 29, 78, 216) : Color.FromArgb(255, 125, 211, 252);
                        symGreen = _darkText ? Color.FromArgb(255, 21, 128, 61) : Color.FromArgb(255, 134, 239, 172);
                        outColor = _darkText ? Color.FromArgb(255, 29, 78, 216) : Color.FromArgb(255, 147, 197, 253);
                    }
                    GlassTheme thStrip = GlassUi.Current;

                    // 透明任务栏开启时保留液态玻璃小胶囊；关闭透明（原生任务栏）时不画常驻底，
                    // 鼠标悬停才出现系统托盘同款淡圆角高亮，让电量条自然融入原任务栏。
                    if (useNativeStyle)
                    {
                        // 1/255 的命中底：视觉上完全透明，但保证分层窗口空白处仍能接收悬停/点击事件。
                        using (SolidBrush hit = new SolidBrush(Color.FromArgb(1, 0, 0, 0)))
                            g.FillRectangle(hit, 0, 0, W, H);
                        if (_pointerInside)
                        {
                            RectangleF hoverRect = new RectangleF(2f * s, 2f * s, W - 4f * s, H - 4f * s);
                            using (GraphicsPath hp = IconPainter.RoundedRect(hoverRect, 6f * s))
                            using (SolidBrush hb = new SolidBrush(_darkText ? Color.FromArgb(24, 0, 0, 0) : Color.FromArgb(34, 255, 255, 255)))
                                g.FillPath(hb, hp);
                        }
                    }
                    else
                    {
                        RectangleF capRect = new RectangleF(0.5f, 0.5f, W - 1f, H - 1f);
                        Color capTop = _darkText ? Color.FromArgb(162, 255, 255, 255) : Color.FromArgb(164, 15, 23, 42);
                        Color capBottom = _darkText ? Color.FromArgb(124, thStrip.PrimaryLight) : Color.FromArgb(132, 30, 41, 59);
                        Color capEdge = _darkText ? Color.FromArgb(205, 255, 255, 255) : Color.FromArgb(116, 255, 255, 255);
                        using (GraphicsPath cap = IconPainter.RoundedRect(capRect, (H - 1f) / 2f))
                        using (LinearGradientBrush capFill = new LinearGradientBrush(capRect, capTop, capBottom, 90f))
                        using (Pen capPen = new Pen(capEdge, 1.1f))
                        {
                            g.FillPath(capFill, cap);
                            g.DrawPath(capPen, cap);
                        }
                    }

                    using (StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone())
                    {
                        sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                        sf.Alignment = StringAlignment.Near;
                        sf.LineAlignment = StringAlignment.Center;
                        float cx = padL;
                        if (showMedia)
                        {
                            // 实时播放状态：动态均衡器（播放中）/ 双竖条（已暂停）/ 音符（仅桌面歌词开启）
                            Color mediaMain = mediaState == 0 ? muted : normal;
                            RectangleF ib = new RectangleF(_mediaRect.X, (H - iconSize) / 2f + 0.5f * s, iconSize, iconSize);
                            float phase = (Environment.TickCount % 1000) / 1000f;
                            IconPainter.DrawPlaybackIndicator(g, ib, mediaState, phase, mediaMain);
                            float mtx = _mediaRect.X + iconSize + 4f * s;
                            using (SolidBrush mb = new SolidBrush(mediaMain))
                                g.DrawString(_mediaLabel, font, mb, new RectangleF(mtx, -1.0f * s, _mediaLabelW + 4f * s, H + 2f * s), sf);
                            mtx += _mediaLabelW;
                            if (_mediaTimeW > 0f)
                            {
                                mtx += 8f * s;
                                using (SolidBrush tb = new SolidBrush(mediaState == 1 ? normal : muted))
                                    g.DrawString(_mediaTimeText, smallFont, tb, new RectangleF(mtx, 0.2f * s, _mediaTimeW + 4f * s, H), sf);
                            }
                            if (mediaSnap != null && mediaSnap.HasSession && mediaSnap.DurationMs > 0 && mediaState != 0)
                            {
                                float pct = (float)mediaSnap.PositionMs / (float)mediaSnap.DurationMs;
                                if (pct < 0f) pct = 0f;
                                if (pct > 1f) pct = 1f;
                                float lx = _mediaRect.X + 3f * s;
                                float lw = _mediaRect.Width - 6f * s;
                                float ly = H - 4.2f * s;
                                using (Pen bgp = new Pen(Color.FromArgb(58, mediaMain), 1.5f * s))
                                {
                                    bgp.StartCap = LineCap.Round;
                                    bgp.EndCap = LineCap.Round;
                                    g.DrawLine(bgp, lx, ly, lx + lw, ly);
                                }
                                if (pct > 0.005f)
                                {
                                    using (Pen fgp = new Pen(Color.FromArgb(225, mediaMain), 1.5f * s))
                                    {
                                        fgp.StartCap = LineCap.Round;
                                        fgp.EndCap = LineCap.Round;
                                        g.DrawLine(fgp, lx, ly, lx + lw * pct, ly);
                                    }
                                }
                            }
                            if (showAudio || items.Count > 0)
                            {
                                float dvx = _mediaRect.Right + groupGap / 2f;
                                using (Pen dp = new Pen(Color.FromArgb(_darkText ? 70 : 78, 255, 255, 255), 1f))
                                    g.DrawLine(dp, dvx, 6f * s, dvx, H - 6f * s);
                            }
                            cx = itemsStartX;
                        }
                        if (showAudio)
                        {
                            float ax = _audioRect.X;
                            RectangleF spkRect = new RectangleF(ax, (H - iconSize) / 2f + 0.5f * s, iconSize, iconSize);
                            IconPainter.DrawSpeaker(g, spkRect, outColor, 1.7f * s);
                            ax += iconSize + iconGap;
                            using (SolidBrush ab = new SolidBrush(outColor))
                                g.DrawString(_audioText, font, ab, new RectangleF(ax, -1.0f * s, audioTextW + 6f * s, H + 2f * s), sf);
                            cx = itemsStartX;
                        }
                        for (int i = 0; i < items.Count; i++)
                        {
                            if (i > 0) cx += groupGap;
                            StripItem it = items[i];
                            Color color = it.Low ? lowColor : (it.Device.HasPercent ? (it.Asleep ? muted : normal) : muted);
                            RectangleF iconRect = new RectangleF(cx, (H - iconSize) / 2f + 0.5f * s, iconSize, iconSize);
                            IconPainter.DrawDevice(g, iconRect, it.Device, color, 1.75f);
                            cx += iconSize + iconGap;
                            float sw2 = symWidths[i];
                            if (sw2 > 0f)
                            {
                                using (SolidBrush sb2 = new SolidBrush(it.Full ? symGreen : symBlue))
                                    g.DrawString(it.Symbol, symFont, sb2, new RectangleF(cx - 1f * s, -0.6f * s, sw2 + 4f * s, H + 2f * s), sf);
                                cx += sw2;
                            }
                            float tw = widths[i];
                            RectangleF textRect = new RectangleF(cx, -1.0f * s, tw + 6f * s, H + 2f * s);
                            using (SolidBrush brush = new SolidBrush(color))
                            {
                                g.DrawString(it.Text, font, brush, textRect, sf);
                            }
                            cx += tw + 1f * s;
                        }
                    }
                }

                IntPtr hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                IntPtr memDc = Native.CreateCompatibleDC(IntPtr.Zero);
                IntPtr oldBitmap = Native.SelectObject(memDc, hBitmap);
                try
                {
                    Native.POINT pptDst = new Native.POINT();
                    pptDst.X = x; pptDst.Y = y;
                    Native.SIZE psize = new Native.SIZE();
                    psize.Width = W; psize.Height = H;
                    Native.POINT pptSrc = new Native.POINT();
                    pptSrc.X = 0; pptSrc.Y = 0;
                    Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                    blend.BlendOp = Native.AC_SRC_OVER;
                    blend.BlendFlags = 0;
                    blend.SourceConstantAlpha = 255;
                    blend.AlphaFormat = Native.AC_SRC_ALPHA;
                    Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref pptDst, ref psize, memDc, ref pptSrc, 0, ref blend, Native.ULW_ALPHA);
                }
                finally
                {
                    Native.SelectObject(memDc, oldBitmap);
                    Native.DeleteObject(hBitmap);
                    Native.DeleteDC(memDc);
                }
            }

            _lastX = x; _lastY = y; _lastW = W; _lastH = H;
            _lastItemSig = itemSig;
            _lastNativeStyle = useNativeStyle;
            EnsureTopMostAboveTaskbar();

            RefreshTooltip();
        }

        private void RefreshTooltip()
        {
            if (_hoverIndex >= 0 && _hoverIndex < _itemsCache.Count && _hoverIndex < _itemRects.Count && Visible)
            {
                Point cp = PointToClient(Cursor.Position);
                if (_itemRects[_hoverIndex].Contains(new PointF(cp.X, cp.Y))) { ShowTooltipFor(_hoverIndex); return; }
            }
            HideTooltipNow();
        }

        private void UpdateTooltip(List<StripItem> items, List<DeviceState> all)
        {
            RefreshTooltip();
        }

        private bool FindTaskbarAnchor(int W, int H, out int x, out int y)
        {
            x = 0; y = 0;
            IntPtr shell = Native.FindWindowW("Shell_TrayWnd", null);
            if (shell == IntPtr.Zero) return false;
            Native.RECT tb;
            if (!Native.GetWindowRect(shell, out tb)) return false;
            Screen screen = Screen.FromHandle(shell);
            Rectangle bounds = screen.Bounds;
            // 自动隐藏或任务栏不在底部可视范围时不显示
            if (tb.Bottom <= bounds.Top + 2 || tb.Top >= bounds.Bottom - 2) return false;
            if (tb.Height < 20 || tb.Width < 200) return false;

            float s = _scale;
            IntPtr tray = Native.FindWindowExW(shell, IntPtr.Zero, "TrayNotifyWnd", null);
            Native.RECT tr = new Native.RECT();
            bool hasTray = tray != IntPtr.Zero && Native.GetWindowRect(tray, out tr) && tr.Right > tr.Left + 4 && tr.Left >= tb.Left && tr.Left <= tb.Right;
            if (tb.Width > tb.Height)
            {
                // 横向任务栏（底部或顶部）
                if (hasTray) x = tr.Left - W - (int)Math.Round(2f * s);
                else x = tb.Right - W - (int)Math.Round(190f * s);
                y = tb.Top + (tb.Height - H) / 2;
            }
            else
            {
                // 纵向任务栏（较少见）
                x = tb.Left + (tb.Width - W) / 2;
                if (hasTray) y = tr.Top - H - (int)Math.Round(2f * s);
                else y = tb.Bottom - H - (int)Math.Round(120f * s);
            }
            if (x < tb.Left + 2) x = tb.Left + 2;
            return true;
        }

        private bool SampleTaskbarIsLight(int x, int y, int W, int H)
        {
            try
            {
                IntPtr shell = Native.FindWindowW("Shell_TrayWnd", null);
                Native.RECT tb;
                if (shell != IntPtr.Zero && Native.GetWindowRect(shell, out tb))
                {
                    // 多点采样电量条左侧空白任务栏区域，避免单点落到托盘图标/文字或电量条自身产生误判。
                    int py = tb.Top + Math.Max(4, (int)Math.Round(Math.Min(H * 0.22f, tb.Height * 0.2f)));
                    int[] offsets = new int[] { 18, 42, 66, 90, 114 };
                    List<double> lums = new List<double>();
                    for (int i = 0; i < offsets.Length; i++)
                    {
                        int px = x - (int)Math.Round(offsets[i] * _scale);
                        if (px <= tb.Left + 6 || px >= tb.Right - 6) continue;
                        if (py <= tb.Top + 2 || py >= tb.Bottom - 2) continue;
                        using (Bitmap pxBmp = new Bitmap(1, 1))
                        using (Graphics g = Graphics.FromImage(pxBmp))
                        {
                            g.CopyFromScreen(px, py, 0, 0, new Size(1, 1));
                            Color c = pxBmp.GetPixel(0, 0);
                            lums.Add(0.299 * c.R + 0.587 * c.G + 0.114 * c.B);
                        }
                    }
                    if (lums.Count > 0)
                    {
                        lums.Sort();
                        return lums[lums.Count / 2] > 135;
                    }
                }
            }
            catch { }
            return IsSystemLightTheme();
        }

        private static bool IsSystemLightTheme()
        {
            try
            {
                object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
                return Convert.ToInt32(v) == 1;
            }
            catch { }
            return false;
        }

        private static bool TryParseStripColor(string hex, out Color color)
        {
            color = Color.White;
            if (string.IsNullOrEmpty(hex)) return false;
            string s = hex.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6 && s.Length != 8) return false;
            int v;
            if (!int.TryParse(s.Substring(0, 6), System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
            color = Color.FromArgb(255, (v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);
            return true;
        }

        private static float PerceivedLuma(Color c)
        {
            return 0.299f * c.R + 0.587f * c.G + 0.114f * c.B;
        }

        private static Color BlendStripColor(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return Color.FromArgb(255,
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        private static string FormatMediaTime(long ms)
        {
            if (ms < 0) ms = 0;
            long totalSec = ms / 1000;
            long h = totalSec / 3600;
            long m = (totalSec % 3600) / 60;
            long sec = totalSec % 60;
            if (h > 0) return string.Format("{0}:{1:00}:{2:00}", h, m, sec);
            return string.Format("{0}:{1:00}", m, sec);
        }

        private static string FitMediaText(Graphics mg, string text, Font font, float maxW, StringFormat fmt)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (mg.MeasureString(text, font, 1000, fmt).Width <= maxW) return text;
            const string ell = "…";
            for (int len = text.Length - 1; len >= 1; len--)
            {
                string cand = text.Substring(0, len).TrimEnd() + ell;
                if (mg.MeasureString(cand, font, 1000, fmt).Width <= maxW) return cand;
            }
            return ell;
        }
    }
}
