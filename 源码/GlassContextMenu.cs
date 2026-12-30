using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// 任务栏托盘 / 电量条的液态玻璃右键菜单：
    /// 支持状态栏电量显示设置、设备显隐，以及按 TranslucentTB 风格修改任务栏透明外观（按状态模式 / 颜色 / 透明度 / 边框）。
    /// </summary>
    public sealed class GlassContextMenu : Form
    {
        private const float W = 356f;
        private sealed class DevRow { public string Key; public RectangleF Rect; }
        private readonly AppState _state;
        private readonly DevRow[] _rows = new DevRow[6];

        // 第 1 页：快捷管理
        private RectangleF _openRect, _refreshRect, _autoRect, _stripRect, _speedRect;
        private RectangleF _secRect, _headsetRect;
        private RectangleF _maxRowRect, _maxMinus, _maxPill, _maxPlus;
        private RectangleF _thRowRect, _thMinus, _thPill, _thPlus;
        private RectangleF _tbSecRect, _tbEnableRect, _tbBorderRect, _tbAppearRect;
        private RectangleF _devSecRect, _emptyRect, _exitRect;

        // 第 2 页：任务栏外观（按状态 / 模式 / 颜色 / 透明度）
        private RectangleF _backRect, _statusRect, _p1EnableRect, _p1BorderRect, _stateHeadRect;
        private readonly RectangleF[] _stateRowRects = new RectangleF[7];
        private readonly RectangleF[] _modeChipRects = new RectangleF[5];
        private RectangleF _stateExpandRect, _colorBtnRect, _colorSwatchRect, _opPillRect, _opMinusRect, _opPlusRect;

        // v18.46：第 3 页「任务栏歌词」
        private RectangleF _lyricsEntryRect;
        private RectangleF _lBackRect, _lStatusRect, _lEnableRect, _lModeHead, _lStyleHead, _lAlignHead;
        private readonly RectangleF[] _lModeChips = new RectangleF[4];
        private readonly RectangleF[] _lStyleChips = new RectangleF[3];
        private readonly RectangleF[] _lAlignChips = new RectangleF[3];
        private RectangleF _lAuxRect, _lCoverRect, _lInfoRect, _lSimRect, _lLockRect, _lRescanRect, _lOpenSettingsRect;
        public Action OpenSettingsRequested;
        public Action OpenSpeedTestRequested;

        private int _page;
        private int _expandedState = -1;
        private float _totalH = 300f;
        private float _anchorBottom;
        private string _hover = "";
        private string _pressed = "";
        private bool _ready;
        private bool _dialogOpen;
        private readonly Timer _guard;
        private readonly Timer _live;

        private string _tbStatus = "";
        private string _tbHeaderStatus = "";
        private string _tbActiveState = "desktop";

        public Action OpenMainRequested;
        public Action RefreshRequested;
        public Action ConfigChanged;
        public Action<bool> StripVisibleChanged;
        public Action ExitRequested;

        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 11.4f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fItem = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fItemB = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmallB = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fPct = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fVal = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold, GraphicsUnit.Point);

        public GlassContextMenu(AppState state)
        {
            _state = state;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            Text = "掌外菜单";
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(240, 246, 252);
            DoubleBuffered = true;
            Opacity = 0.98;
            KeyPreview = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _guard = new Timer();
            _guard.Interval = 160;
            _guard.Tick += delegate { _guard.Stop(); _ready = true; };
            _live = new Timer();
            _live.Interval = 700;
            _live.Tick += delegate { OnLiveTick(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        public void ShowMenu(Point screenPoint)
        {
            ShowPageMenu(screenPoint, 0);
        }

        /// <summary>v18.46：直接打开「任务栏歌词」页（任务栏歌词窗口右键 / 托盘菜单入口使用）。</summary>
        public void ShowLyricsMenu(Point screenPoint)
        {
            ShowPageMenu(screenPoint, 2);
        }

        private void ShowPageMenu(Point screenPoint, int startPage)
        {
            _page = startPage == 2 ? 2 : 0;
            _expandedState = -1;
            RefreshTaskbarStatus();
            RebuildLayout();
            int w = (int)Math.Ceiling(W), h = (int)Math.Ceiling(_totalH);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            try
            {
                Screen sc = Screen.FromPoint(screenPoint);
                if (sc != null) wa = sc.WorkingArea;
            }
            catch { }
            int x = screenPoint.X - w + 18;
            if (x < wa.Left + 6) x = wa.Left + 6;
            if (x + w > wa.Right - 6) x = wa.Right - 6 - w;
            int y = screenPoint.Y - h - 6;
            if (y < wa.Top + 6) y = Math.Min(wa.Top + 6, screenPoint.Y + 8);
            if (y + h > wa.Bottom - 6) y = wa.Bottom - 6 - h;
            ApplyBounds(new Rectangle(x, y, w, h));
            _anchorBottom = Bounds.Bottom;
            _hover = ""; _pressed = "";
            _ready = false;
            if (!Visible) Show();
            try { Activate(); } catch { }
            try { Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); } catch { }
            _guard.Stop();
            _guard.Start();
            if (!_live.Enabled) _live.Start();
            Invalidate();
        }

        /// <summary>按当前布局重新设置窗口大小；内部切换页面/展开状态时保持菜单底部位置不变（向上生长）。</summary>
        private void ResizeKeepingBottom()
        {
            RebuildLayout();
            int w = (int)Math.Ceiling(W), h = (int)Math.Ceiling(_totalH);
            if (!Visible) { Invalidate(); return; }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            try
            {
                Screen sc = Screen.FromRectangle(Bounds);
                if (sc != null) wa = sc.WorkingArea;
            }
            catch { }
            int x = Left;
            int bottom = (int)Math.Round(_anchorBottom);
            int y = bottom - h;
            if (y < wa.Top + 6) y = wa.Top + 6;
            if (y + h > wa.Bottom - 6) y = Math.Max(wa.Top + 6, wa.Bottom - 6 - h);
            _anchorBottom = y + h;
            ApplyBounds(new Rectangle(x, y, w, h));
            _hover = ""; _pressed = "";
            Invalidate();
        }

        private void ApplyBounds(Rectangle r)
        {
            Bounds = r;
            try
            {
                using (GraphicsPath gp = GlassUi.Round(new RectangleF(0, 0, r.Width, r.Height), 18f))
                    Region = new Region(gp);
            }
            catch { }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (_ready && Visible && !_dialogOpen)
            {
                // v18.43.2：菜单只隐藏不 Close。WinForms 对非模态窗调用 Close() 会直接 Dispose，
                // 导致菜单打开一次后再次右键/托盘点击完全没反应（_menu.IsDisposed 后 ShowGlassMenu 静默跳过）。
                try { Hide(); } catch { }
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                if (_page == 1 || _page == 2)
                {
                    _page = 0;
                    _expandedState = -1;
                    RefreshTaskbarStatus();
                    ResizeKeepingBottom();
                }
                else { try { Hide(); } catch { } }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _guard.Stop(); _guard.Dispose(); } catch { }
            try { _live.Stop(); _live.Dispose(); } catch { }
            try { _fTitle.Dispose(); _fSub.Dispose(); _fItem.Dispose(); _fItemB.Dispose(); _fSmall.Dispose(); _fSmallB.Dispose(); _fPct.Dispose(); _fVal.Dispose(); } catch { }
            base.OnFormClosed(e);
        }

        private void OnLiveTick()
        {
            if (!Visible) return;
            string oldStatus = _tbStatus, oldHead = _tbHeaderStatus, oldActive = _tbActiveState;
            RefreshTaskbarStatus();
            if (oldStatus != _tbStatus || oldHead != _tbHeaderStatus || oldActive != _tbActiveState) Invalidate();
        }

        // ───────────────────────── 配置与状态辅助 ─────────────────────────

        private TaskbarTransparencyConfig EnsureTb()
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

        private TaskbarStateSetting ExpandedSetting()
        {
            TaskbarTransparencyConfig tb = EnsureTb();
            int idx = _expandedState;
            if (idx < 0 || idx >= TaskbarEngine.States.Length) idx = 0;
            return tb.Get(TaskbarEngine.States[idx].Key);
        }

        private void RefreshTaskbarStatus()
        {
            try
            {
                TaskbarTransparencyConfig tb = EnsureTb();
                TaskbarEngineSnapshot snap = TaskbarEngine.GetSnapshot(_state.Config);
                _tbStatus = TaskbarEngine.FormatStatusLine(snap, _state.Config);
                int si = TaskbarEngine.StateIndexOf(snap.StateKey);
                _tbActiveState = TaskbarEngine.States[si].Key;
                if (!tb.Enabled) _tbHeaderStatus = "未启用";
                else if (snap.Attached)
                {
                    string eff = string.IsNullOrEmpty(snap.Effective) ? "normal" : snap.Effective;
                    _tbHeaderStatus = "在线 · " + TaskbarEngine.States[si].ShortLabel + " → " + TaskbarEngine.ModeDisplayName(eff);
                }
                else if (!string.IsNullOrEmpty(snap.LastError)) _tbHeaderStatus = "连接异常";
                else _tbHeaderStatus = "连接中…";
            }
            catch { }
        }

        private void ApplyTaskbarChange()
        {
            _state.SaveConfig();
            try { TaskbarEngine.ApplyNow(_state.Config); } catch { }
            RefreshTaskbarStatus();
            if (ConfigChanged != null) ConfigChanged();
            Invalidate();
        }

        private TaskbarLyricsConfig EnsureLyricsConfig()
        {
            if (_state.Config.TaskbarLyrics == null) _state.Config.TaskbarLyrics = new TaskbarLyricsConfig();
            _state.Config.TaskbarLyrics.EnsureDefaults();
            return _state.Config.TaskbarLyrics;
        }

        private void ApplyLyricsChange()
        {
            TaskbarLyricsConfig cfg = EnsureLyricsConfig();
            cfg.EnsureDefaults();
            _state.SaveConfig();
            try { _state.RaiseChanged(); } catch { }
            if (ConfigChanged != null) ConfigChanged();
            Invalidate();
        }

        private void HandleLyricsClick(string p)
        {
            TaskbarLyricsConfig cfg = EnsureLyricsConfig();
            if (p == "lenable")
            {
                _state.Config.ShowTaskbarMedia = !_state.Config.ShowTaskbarMedia;
                ApplyLyricsChange();
                ResizeKeepingBottom();
                return;
            }
            if (p.StartsWith("lmode"))
            {
                int idx;
                string[] keys = new string[] { "embedded", "immersive", "dock", "floating" };
                if (int.TryParse(p.Substring(5), out idx) && idx >= 0 && idx < keys.Length)
                {
                    cfg.Mode = keys[idx];
                    if (cfg.Locked && cfg.Mode != "floating") cfg.Locked = false;
                    ApplyLyricsChange();
                }
                return;
            }
            if (p.StartsWith("lstyle"))
            {
                int idx;
                string[] keys = new string[] { "bar", "capsule", "panel" };
                if (int.TryParse(p.Substring(6), out idx) && idx >= 0 && idx < keys.Length)
                {
                    cfg.FloatStyle = keys[idx];
                    ApplyLyricsChange();
                }
                return;
            }
            if (p.StartsWith("lalign"))
            {
                int idx;
                string[] keys = new string[] { "left", "center", "right" };
                if (int.TryParse(p.Substring(6), out idx) && idx >= 0 && idx < keys.Length)
                {
                    cfg.Align = keys[idx];
                    ApplyLyricsChange();
                }
                return;
            }
            if (p == "laux") { cfg.ShowAux = !cfg.ShowAux; ApplyLyricsChange(); return; }
            if (p == "lcover") { cfg.ShowCover = !cfg.ShowCover; ApplyLyricsChange(); return; }
            if (p == "linfo") { cfg.ShowInfo = !cfg.ShowInfo; ApplyLyricsChange(); return; }
            if (p == "lsim") { cfg.SimulateChar = !cfg.SimulateChar; ApplyLyricsChange(); return; }
            if (p == "llock")
            {
                bool wasFloating = string.Equals(TaskbarLyricsConfig.NormalizeMode(cfg.Mode), "floating", StringComparison.OrdinalIgnoreCase);
                cfg.Locked = !cfg.Locked;
                if (cfg.Locked)
                {
                    cfg.Mode = "floating";
                    // 从其它模式直接开启穿透锁定时使用默认悬浮位置（歌词条停靠任务栏内），不再挪到桌面中央
                    if (!wasFloating)
                    {
                        cfg.FloatX = -1;
                        cfg.FloatY = -1;
                        if (TaskbarLyricsConfig.NormalizeFloatStyle(cfg.FloatStyle) == "panel")
                        {
                            cfg.IslandCollapse = "taskbar";
                            cfg.IslandTaskbarX = -1;
                            cfg.IslandTaskbarY = -1;
                        }
                    }
                }
                ApplyLyricsChange();
                ResizeKeepingBottom();
                return;
            }
            if (p == "lrescan")
            {
                try
                {
                    TaskbarMediaSnapshot sn = TaskbarMediaMonitor.Snapshot;
                    if (sn != null && sn.HasSession && !string.IsNullOrEmpty(sn.Title))
                        TaskbarLyricsLibrary.Request(sn.Title, sn.Artist, sn.DurationMs, cfg.LocalDir, true, TaskbarMediaMonitor.PlatformKey(sn.AppId ?? ""));
                }
                catch { }
                try { Hide(); } catch { }
                return;
            }
            if (p == "lopensettings")
            {
                try { Hide(); } catch { }
                if (OpenSettingsRequested != null) OpenSettingsRequested();
                return;
            }
        }

        private void PickStateColor()
        {
            TaskbarTransparencyConfig tb = EnsureTb();
            if (!tb.Enabled) return;
            TaskbarStateSetting s = ExpandedSetting();
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.FullOpen = true;
                dlg.AnyColor = true;
                dlg.Color = TaskbarEngine.ParseRgbColor(s.Color);
                _dialogOpen = true;
                DialogResult dr;
                try { dr = dlg.ShowDialog(this); }
                finally { _dialogOpen = false; }
                if (dr != DialogResult.OK)
                {
                    try { if (Visible) { Activate(); Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); } } catch { }
                    return;
                }
                int pct = TaskbarEngine.ColorAlphaPercent(s.Color);
                string md = TaskbarEngine.NormalizeMode(s.Mode);
                if (pct <= 0 && (md == "acrylic" || md == "opaque")) pct = md == "opaque" ? 100 : 80;
                s.Color = TaskbarEngine.FormatRgba(dlg.Color.R, dlg.Color.G, dlg.Color.B, pct);
                ApplyTaskbarChange();
            }
            try { if (Visible) { Activate(); Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); } } catch { }
        }

        private void StepStateOpacity(int delta)
        {
            TaskbarTransparencyConfig tb = EnsureTb();
            if (!tb.Enabled) return;
            TaskbarStateSetting s = ExpandedSetting();
            int pct = TaskbarEngine.ColorAlphaPercent(s.Color);
            int target = pct + delta;
            if (target < 0) target = 0;
            if (target > 100) target = 100;
            if (target == pct) return;
            Color rgb = TaskbarEngine.ParseRgbColor(s.Color);
            s.Color = TaskbarEngine.FormatRgba(rgb.R, rgb.G, rgb.B, target);
            ApplyTaskbarChange();
        }

        private void SelectStateMode(int modeIndex)
        {
            TaskbarTransparencyConfig tb = EnsureTb();
            if (!tb.Enabled) return;
            if (modeIndex < 0 || modeIndex >= TaskbarEngine.ModeKeys.Length) return;
            string mode = TaskbarEngine.ModeKeys[modeIndex];
            if (mode == "blur" && !TaskbarEngine.BlurSupported) return;
            TaskbarStateSetting s = ExpandedSetting();
            string newMode = TaskbarEngine.NormalizeMode(mode);
            if (string.Equals(TaskbarEngine.NormalizeMode(s.Mode), newMode, StringComparison.OrdinalIgnoreCase)) return;
            s.Mode = newMode;
            // 从默认（透明色）切到 Acrylic / Opaque 时自动填入深色与合适的透明度，避免看不出效果
            if ((newMode == "acrylic" || newMode == "opaque") && TaskbarEngine.ColorAlphaPercent(s.Color) <= 0)
                s.Color = TaskbarEngine.FormatRgba(28, 28, 28, newMode == "opaque" ? 100 : 80);
            ApplyTaskbarChange();
        }

        private void StepThreshold(int delta)
        {
            int v = _state.Config.Threshold + delta;
            if (v < 1) v = 1;
            if (v > 50) v = 50;
            if (v == _state.Config.Threshold) return;
            _state.Config.Threshold = v;
            _state.SaveConfig();
            try { _state.RaiseChanged(); } catch { }
            if (ConfigChanged != null) ConfigChanged();
            Invalidate();
        }

        private static int StepMaxCount(int cur, int dir)
        {
            if (cur < 0) cur = 0;
            if (cur > 12) cur = 12;
            if (dir > 0) return cur >= 12 ? 0 : cur + 1;
            return cur <= 1 ? (cur == 0 ? 12 : 0) : cur - 1;
        }

        private List<DeviceState> ConnectedDevices()
        {
            List<DeviceState> result = new List<DeviceState>();
            try
            {
                List<DeviceState> all = _state.Snapshot();
                for (int i = 0; i < all.Count && result.Count < 6; i++)
                {
                    DeviceState d = all[i];
                    if (d != null && d.Connected) result.Add(d);
                }
            }
            catch { }
            return result;
        }

        // ───────────────────────── 布局 ─────────────────────────

        private void ClearRects()
        {
            _openRect = _refreshRect = _autoRect = _stripRect = RectangleF.Empty;
            _secRect = _headsetRect = RectangleF.Empty;
            _maxRowRect = _maxMinus = _maxPill = _maxPlus = RectangleF.Empty;
            _thRowRect = _thMinus = _thPill = _thPlus = RectangleF.Empty;
            _tbSecRect = _tbEnableRect = _tbBorderRect = _tbAppearRect = RectangleF.Empty;
            _devSecRect = _emptyRect = _exitRect = RectangleF.Empty;
            _speedRect = RectangleF.Empty;
            _backRect = _statusRect = _p1EnableRect = _p1BorderRect = _stateHeadRect = RectangleF.Empty;
            _stateExpandRect = _colorBtnRect = _colorSwatchRect = _opPillRect = _opMinusRect = _opPlusRect = RectangleF.Empty;
            for (int i = 0; i < _stateRowRects.Length; i++) _stateRowRects[i] = RectangleF.Empty;
            for (int i = 0; i < _modeChipRects.Length; i++) _modeChipRects[i] = RectangleF.Empty;
            _lyricsEntryRect = _lBackRect = _lStatusRect = _lEnableRect = _lModeHead = _lStyleHead = _lAlignHead = RectangleF.Empty;
            for (int i = 0; i < _lModeChips.Length; i++) _lModeChips[i] = RectangleF.Empty;
            for (int i = 0; i < _lStyleChips.Length; i++) _lStyleChips[i] = RectangleF.Empty;
            for (int i = 0; i < _lAlignChips.Length; i++) _lAlignChips[i] = RectangleF.Empty;
            _lAuxRect = _lCoverRect = _lInfoRect = _lSimRect = _lLockRect = _lRescanRect = _lOpenSettingsRect = RectangleF.Empty;
            for (int i = 0; i < _rows.Length; i++) _rows[i] = null;
        }

        private void RebuildLayout()
        {
            ClearRects();
            if (_page == 1) RebuildAppearanceLayout();
            else if (_page == 2) RebuildLyricsLayout();
            else RebuildMainLayout();
        }

        private void RebuildMainLayout()
        {
            float y = 54f;
            float pad = 10f;
            float rw = W - pad * 2f;
            _openRect = new RectangleF(pad, y, rw, 36f); y += 36f;
            _refreshRect = new RectangleF(pad, y, rw, 36f); y += 36f;
            y += 4f;
            _autoRect = new RectangleF(pad, y, rw, 36f); y += 36f;
            _stripRect = new RectangleF(pad, y, rw, 36f); y += 36f;
            _lyricsEntryRect = new RectangleF(pad, y, rw, 36f); y += 36f;
            _speedRect = new RectangleF(pad, y, rw, 36f); y += 36f;

            // 状态栏显示设置
            _secRect = new RectangleF(pad + 6f, y, rw - 12f, 22f); y += 22f;
            _headsetRect = new RectangleF(pad, y, rw, 36f); y += 36f;

            float stepperW = 126f;
            float sx = pad + rw - stepperW;
            _maxRowRect = new RectangleF(pad, y, rw, 36f);
            _maxMinus = new RectangleF(sx, y + 4f, 28f, 28f);
            _maxPill = new RectangleF(sx + 28f, y + 4f, stepperW - 56f, 28f);
            _maxPlus = new RectangleF(sx + stepperW - 28f, y + 4f, 28f, 28f);
            y += 36f;
            _thRowRect = new RectangleF(pad, y, rw, 36f);
            _thMinus = new RectangleF(sx, y + 4f, 28f, 28f);
            _thPill = new RectangleF(sx + 28f, y + 4f, stepperW - 56f, 28f);
            _thPlus = new RectangleF(sx + stepperW - 28f, y + 4f, 28f, 28f);
            y += 36f;

            y += 4f;
            // 任务栏外观
            _tbSecRect = new RectangleF(pad + 6f, y, rw - 12f, 22f); y += 22f;
            _tbEnableRect = new RectangleF(pad, y, rw, 36f); y += 36f;
            _tbBorderRect = new RectangleF(pad, y, rw, 36f); y += 36f;
            _tbAppearRect = new RectangleF(pad, y, rw, 36f); y += 36f;

            y += 4f;
            // 状态栏显示设备
            _devSecRect = new RectangleF(pad + 6f, y, rw - 12f, 22f); y += 22f;
            List<DeviceState> devs = ConnectedDevices();
            for (int i = 0; i < _rows.Length; i++)
            {
                if (i < devs.Count)
                {
                    DevRow row = new DevRow();
                    row.Key = devs[i].Key;
                    row.Rect = new RectangleF(pad, y, rw, 44f);
                    _rows[i] = row;
                    y += 44f;
                }
                else _rows[i] = null;
            }
            if (devs.Count == 0)
            {
                _emptyRect = new RectangleF(pad + 6f, y, rw - 12f, 30f);
                y += 30f;
            }
            y += 4f;
            _exitRect = new RectangleF(pad, y, rw, 34f); y += 34f;
            _totalH = y + 10f;
        }

        private void RebuildLyricsLayout()
        {
            float y = 54f;
            float pad = 10f;
            float rw = W - pad * 2f;
            _lBackRect = new RectangleF(pad, y, rw, 32f); y += 32f + 4f;
            _lStatusRect = new RectangleF(pad, y, rw, 28f); y += 28f + 6f;
            _lEnableRect = new RectangleF(pad, y, rw, 34f); y += 34f;

            _lModeHead = new RectangleF(pad + 6f, y, rw - 12f, 20f); y += 20f;
            float chipW4 = (rw - 3f * 4f) / 4f;
            for (int i = 0; i < 4; i++) _lModeChips[i] = new RectangleF(pad + i * (chipW4 + 4f), y, chipW4, 32f);
            y += 32f + 6f;

            _lStyleHead = new RectangleF(pad + 6f, y, rw - 12f, 20f); y += 20f;
            float chipW3 = (rw - 2f * 4f) / 3f;
            for (int i = 0; i < 3; i++) _lStyleChips[i] = new RectangleF(pad + i * (chipW3 + 4f), y, chipW3, 32f);
            y += 32f + 6f;

            _lAlignHead = new RectangleF(pad + 6f, y, rw - 12f, 20f); y += 20f;
            for (int i = 0; i < 3; i++) _lAlignChips[i] = new RectangleF(pad + i * (chipW3 + 4f), y, chipW3, 32f);
            y += 32f + 5f;

            _lAuxRect = new RectangleF(pad, y, rw, 32f); y += 32f;
            _lCoverRect = new RectangleF(pad, y, rw, 32f); y += 32f;
            _lInfoRect = new RectangleF(pad, y, rw, 32f); y += 32f;
            _lSimRect = new RectangleF(pad, y, rw, 32f); y += 32f;
            _lLockRect = new RectangleF(pad, y, rw, 32f); y += 32f + 4f;

            float half = (rw - 6f) / 2f;
            _lRescanRect = new RectangleF(pad, y, half, 32f);
            _lOpenSettingsRect = new RectangleF(pad + half + 6f, y, half, 32f);
            y += 32f + 6f;
            _totalH = y + 10f;
        }

        private void RebuildAppearanceLayout()
        {
            float y = 54f;
            float pad = 10f;
            float rw = W - pad * 2f;
            TaskbarTransparencyConfig tb = EnsureTb();

            _backRect = new RectangleF(pad, y, rw, 32f); y += 32f;
            y += 4f;
            _statusRect = new RectangleF(pad, y, rw, 28f); y += 28f;
            y += 6f;
            _p1EnableRect = new RectangleF(pad, y, rw, 36f); y += 36f;
            _p1BorderRect = new RectangleF(pad, y, rw, 36f); y += 36f;
            y += 4f;
            _stateHeadRect = new RectangleF(pad + 6f, y, rw - 12f, 20f); y += 20f;

            for (int i = 0; i < TaskbarEngine.States.Length && i < _stateRowRects.Length; i++)
            {
                _stateRowRects[i] = new RectangleF(pad, y, rw, 34f);
                y += 34f;
                if (_expandedState != i) continue;

                float panelTop = y;
                if (tb.Enabled)
                {
                    float innerX = pad + 14f;
                    float innerW = rw - 28f;
                    float chipW = (innerW - 4f * 4f) / 5f;
                    float cy = y + 8f;
                    for (int m = 0; m < 5; m++)
                        _modeChipRects[m] = new RectangleF(innerX + m * (chipW + 4f), cy, chipW, 28f);
                    y += 8f + 28f + 6f;
                    _colorBtnRect = new RectangleF(innerX, y, 112f, 28f);
                    _colorSwatchRect = new RectangleF(innerX + 8f, y + 5f, 18f, 18f);
                    _opPillRect = new RectangleF(innerX + innerW - 124f, y, 124f, 28f);
                    _opMinusRect = new RectangleF(_opPillRect.X + 2f, y + 2f, 26f, 24f);
                    _opPlusRect = new RectangleF(_opPillRect.Right - 28f, y + 2f, 26f, 24f);
                    y += 28f + 8f;
                }
                else
                {
                    _stateExpandRect = new RectangleF(pad + 14f, y + 4f, rw - 28f, 26f);
                    y += 34f;
                }
                _stateExpandRect = RectangleF.Union(_stateExpandRect, new RectangleF(pad + 4f, panelTop, rw - 8f, y - panelTop));
            }
            y += 4f;
            _totalH = y + 10f;
        }

        private string Hit(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            if (_page == 2)
            {
                if (_lBackRect.Contains(pt)) return "back";
                if (_lEnableRect.Contains(pt)) return "lenable";
                for (int i = 0; i < _lModeChips.Length; i++) if (_lModeChips[i].Contains(pt)) return "lmode" + i;
                for (int i = 0; i < _lStyleChips.Length; i++) if (_lStyleChips[i].Contains(pt)) return "lstyle" + i;
                for (int i = 0; i < _lAlignChips.Length; i++) if (_lAlignChips[i].Contains(pt)) return "lalign" + i;
                if (_lAuxRect.Contains(pt)) return "laux";
                if (_lCoverRect.Contains(pt)) return "lcover";
                if (_lInfoRect.Contains(pt)) return "linfo";
                if (_lSimRect.Contains(pt)) return "lsim";
                if (_lLockRect.Contains(pt)) return "llock";
                if (_lRescanRect.Contains(pt)) return "lrescan";
                if (_lOpenSettingsRect.Contains(pt)) return "lopensettings";
                return "";
            }
            if (_page == 1)
            {
                if (_backRect.Contains(pt)) return "back";
                if (_p1EnableRect.Contains(pt)) return "tben2";
                if (_p1BorderRect.Contains(pt)) return "tbborder2";
                for (int i = 0; i < _stateRowRects.Length; i++)
                    if (_stateRowRects[i].Contains(pt)) return "tbst" + i;
                if (_expandedState >= 0)
                {
                    for (int m = 0; m < _modeChipRects.Length; m++)
                        if (_modeChipRects[m].Contains(pt)) return "tbmode" + m;
                    if (_colorBtnRect.Contains(pt)) return "tbcolor";
                    if (_opMinusRect.Contains(pt)) return "tbop-";
                    if (_opPlusRect.Contains(pt)) return "tbop+";
                }
                return "";
            }
            if (_openRect.Contains(pt)) return "open";
            if (_refreshRect.Contains(pt)) return "refresh";
            if (_autoRect.Contains(pt)) return "auto";
            if (_stripRect.Contains(pt)) return "strip";
            if (_lyricsEntryRect.Contains(pt)) return "lyrics";
            if (_speedRect.Contains(pt)) return "speedtest";
            if (_headsetRect.Contains(pt)) return "headset";
            if (_maxMinus.Contains(pt)) return "max-";
            if (_maxPlus.Contains(pt)) return "max+";
            if (_thMinus.Contains(pt)) return "th-";
            if (_thPlus.Contains(pt)) return "th+";
            if (_tbEnableRect.Contains(pt)) return "tben";
            if (_tbBorderRect.Contains(pt)) return "tbborder";
            if (_tbAppearRect.Contains(pt)) return "tbappear";
            if (_exitRect.Contains(pt)) return "exit";
            for (int i = 0; i < _rows.Length; i++)
                if (_rows[i] != null && _rows[i].Rect.Contains(pt)) return "dev" + i;
            return "";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string h = Hit(e.Location);
            if (h != _hover) { _hover = h; Invalidate(); }
            Cursor = h.Length > 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover.Length > 0) { _hover = ""; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { _pressed = Hit(e.Location); Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            string hit = Hit(e.Location);
            string p = _pressed;
            _pressed = "";
            Invalidate();
            if (p.Length == 0 || p != hit) return;

            if (p == "open") { try { Hide(); } catch { } if (OpenMainRequested != null) OpenMainRequested(); return; }
            if (p == "refresh") { try { Hide(); } catch { } if (RefreshRequested != null) RefreshRequested(); return; }
            if (p == "speedtest") { try { Hide(); } catch { } if (OpenSpeedTestRequested != null) OpenSpeedTestRequested(); return; }
            if (p == "exit") { try { Hide(); } catch { } if (ExitRequested != null) ExitRequested(); return; }
            if (p == "lyrics")
            {
                _page = 2;
                _expandedState = -1;
                RefreshTaskbarStatus();
                ResizeKeepingBottom();
                return;
            }
            if (_page == 2 && p != "back")
            {
                HandleLyricsClick(p);
                return;
            }

            if (p == "auto")
            {
                bool target = !_state.Config.AutoStart;
                string autoMsg;
                StartupManager.ToggleInteractive(target, out autoMsg);
                _state.Config.AutoStart = target;
                _state.SaveConfig();
                if (ConfigChanged != null) ConfigChanged();
                Invalidate();
                return;
            }
            if (p == "strip")
            {
                _state.Config.ShowStrip = !_state.Config.ShowStrip;
                _state.SaveConfig();
                if (StripVisibleChanged != null) StripVisibleChanged(_state.Config.ShowStrip);
                if (ConfigChanged != null) ConfigChanged();
                Invalidate();
                return;
            }
            if (p == "headset")
            {
                string mode = _state.HeadsetStripDisplayMode == "all" ? "case" : "all";
                _state.SetHeadsetStripMode(mode);
                if (ConfigChanged != null) ConfigChanged();
                Invalidate();
                return;
            }
            if (p == "max-") { _state.SetStripMaxDevices(StepMaxCount(_state.Config.StripMaxDevices, -1)); if (ConfigChanged != null) ConfigChanged(); Invalidate(); return; }
            if (p == "max+") { _state.SetStripMaxDevices(StepMaxCount(_state.Config.StripMaxDevices, 1)); if (ConfigChanged != null) ConfigChanged(); Invalidate(); return; }
            if (p == "th-") { StepThreshold(-1); return; }
            if (p == "th+") { StepThreshold(1); return; }

            if (p == "tben" || p == "tben2")
            {
                TaskbarTransparencyConfig tb = EnsureTb();
                tb.Enabled = !tb.Enabled;
                if (tb.Enabled) TaskbarEngine.PrepareForEnable(tb);
                ApplyTaskbarChange();
                return;
            }
            if (p == "tbborder" || p == "tbborder2")
            {
                TaskbarTransparencyConfig tb = EnsureTb();
                tb.HideBorder = !tb.HideBorder;
                ApplyTaskbarChange();
                return;
            }
            if (p == "tbappear")
            {
                _page = 1;
                _expandedState = -1;
                RefreshTaskbarStatus();
                ResizeKeepingBottom();
                return;
            }
            if (p == "back")
            {
                _page = 0;
                _expandedState = -1;
                RefreshTaskbarStatus();
                ResizeKeepingBottom();
                return;
            }
            if (p.StartsWith("tbst"))
            {
                int idx;
                if (int.TryParse(p.Substring(4), out idx) && idx >= 0 && idx < TaskbarEngine.States.Length)
                {
                    _expandedState = _expandedState == idx ? -1 : idx;
                    ResizeKeepingBottom();
                }
                return;
            }
            if (p.StartsWith("tbmode"))
            {
                int m;
                if (int.TryParse(p.Substring(6), out m)) SelectStateMode(m);
                return;
            }
            if (p == "tbcolor") { PickStateColor(); return; }
            if (p == "tbop-") { StepStateOpacity(-5); return; }
            if (p == "tbop+") { StepStateOpacity(5); return; }

            if (p.StartsWith("dev"))
            {
                int idx;
                if (int.TryParse(p.Substring(3), out idx) && idx >= 0 && idx < _rows.Length && _rows[idx] != null)
                {
                    string key = _rows[idx].Key;
                    _state.SetStripDeviceHidden(key, !_state.IsStripDeviceHidden(key));
                    if (ConfigChanged != null) ConfigChanged();
                    Invalidate();
                }
            }
        }

        // ───────────────────────── 绘制 ─────────────────────────

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float w = Width, h = Height;
            RectangleF full = new RectangleF(0, 0, w, h);
            GlassUi.PaintAuroraBackdrop(g, full, null, 0f);
            using (GraphicsPath fp = GlassUi.Round(new RectangleF(0.75f, 0.75f, w - 1.5f, h - 1.5f), 18f))
            using (LinearGradientBrush fb = new LinearGradientBrush(new PointF(0, 0), new PointF(w, h),
                Color.FromArgb(240, 255, 255, 255), Color.FromArgb(205, 255, 255, 255)))
            using (Pen pen = new Pen(fb, 1.4f))
                g.DrawPath(pen, fp);
            using (GraphicsPath wp = GlassUi.Round(new RectangleF(3f, 3f, w - 6f, h - 6f), 15.5f))
            using (SolidBrush wash = new SolidBrush(Color.FromArgb(72, 246, 250, 255)))
                g.FillPath(wash, wp);

            // 头部
            RectangleF logo = new RectangleF(14f, 13f, 30f, 30f);
            IconPainter.DrawAppLogo(g, logo);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 15, 23, 42)))
                g.DrawString(_page == 1 ? "任务栏外观" : (_page == 2 ? "任务栏歌词" : "掌外 ZhangwaiHub"), _fTitle, tb, new PointF(52f, 9f));
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(255, 71, 85, 105)))
                g.DrawString(_page == 1 ? "按状态设置模式 · 颜色与透明度"
                    : (_page == 2 ? "内嵌 / 沉浸 / Dock / 悬浮 · 歌词与播放控制" : "状态栏与设备快捷管理"), _fSub, sb, new PointF(53f, 31f));
            using (Pen sep = new Pen(Color.FromArgb(78, 255, 255, 255), 1f))
                g.DrawLine(sep, 14f, 51f, w - 14f, 51f);

            if (_page == 1) OnPaintAppearance(g);
            else if (_page == 2) OnPaintLyrics(g);
            else OnPaintMain(g);
        }

        private void OnPaintMain(Graphics g)
        {
            TaskbarTransparencyConfig tb = EnsureTb();
            DrawItem(g, _openRect, "open", "open", "打开主界面", "", false, false);
            DrawItem(g, _refreshRect, "refresh", "refresh", "立即刷新电量", "", false, false);
            using (Pen sep = new Pen(Color.FromArgb(70, 255, 255, 255), 1f))
                g.DrawLine(sep, 18f, _autoRect.Y - 2f, Width - 18f, _autoRect.Y - 2f);
            DrawItem(g, _autoRect, "auto", "auto", "开机自启（普通权限，不接管蓝牙）", "", false, _state.Config.AutoStart);
            DrawItem(g, _stripRect, "strip", "strip", "在任务栏显示电量", "", false, _state.Config.ShowStrip);
            TaskbarLyricsConfig lcfg = EnsureLyricsConfig();
            string lval = TaskbarLyricsConfig.ModeLabel(lcfg.Mode);
            if (lcfg.Mode == "floating") lval += " · " + TaskbarLyricsConfig.FloatStyleLabel(lcfg.FloatStyle);
            DrawValueRow(g, _lyricsEntryRect, "lyrics", "note", "任务栏歌词与展示模式", lval, true, true);
            DrawItem(g, _speedRect, "speedtest", "speed", "网络测速（自研多线程）", "打开", false, false);

            DrawSectionHeader(g, _secRect, "状态栏显示设置", "");
            DrawValueRow(g, _headsetRect, "headset", "headset", "耳机任务栏电量",
                _state.HeadsetStripDisplayMode == "all" ? "左右耳 + 充电盒" : "仅充电盒电量", true, false);
            DrawStepperRow(g, _maxRowRect, "bars", "任务栏最多显示", _state.Config.StripMaxDevices == 0 ? "全部" : _state.Config.StripMaxDevices + " 台",
                _maxMinus, _maxPill, _maxPlus, "max-", "max+");
            DrawStepperRow(g, _thRowRect, "bell", "低电量提醒阈值", _state.Config.Threshold + "%",
                _thMinus, _thPill, _thPlus, "th-", "th+");

            using (Pen sep = new Pen(Color.FromArgb(70, 255, 255, 255), 1f))
                g.DrawLine(sep, 18f, _tbSecRect.Y - 3f, Width - 18f, _tbSecRect.Y - 3f);
            DrawSectionHeader(g, _tbSecRect, "任务栏外观", _tbHeaderStatus);
            DrawItem(g, _tbEnableRect, "tben", "tb", "启用任务栏透明引擎", "", false, tb.Enabled);
            DrawItem(g, _tbBorderRect, "tbborder", "tbborder", "隐藏任务栏边框线", "", false, tb.HideBorder);
            DrawValueRow(g, _tbAppearRect, "tbappear", "sliders", "外观模式与颜色（按状态）", "", false, true);

            using (Pen sep = new Pen(Color.FromArgb(70, 255, 255, 255), 1f))
                g.DrawLine(sep, 18f, _devSecRect.Y - 3f, Width - 18f, _devSecRect.Y - 3f);
            DrawSectionHeader(g, _devSecRect, "状态栏显示设备（默认全部开启）", "");
            List<DeviceState> devs = ConnectedDevices();
            if (devs.Count == 0)
            {
                using (SolidBrush eb = new SolidBrush(Color.FromArgb(255, 71, 85, 105)))
                using (StringFormat ef = VCenter())
                    g.DrawString("暂无已连接的设备；连接鼠标 / 键盘 / 耳机后可在此单独开关", _fSmall, eb, _emptyRect, ef);
            }
            for (int i = 0; i < _rows.Length && i < devs.Count; i++)
            {
                if (_rows[i] == null) continue;
                DrawDeviceRow(g, _rows[i].Rect, devs[i], _hover == ("dev" + i), _pressed == ("dev" + i));
            }
            using (Pen sep = new Pen(Color.FromArgb(70, 255, 255, 255), 1f))
                g.DrawLine(sep, 18f, _exitRect.Y - 3f, Width - 18f, _exitRect.Y - 3f);
            DrawItem(g, _exitRect, "exit", "exit", "退出程序", "", true, false);
        }

        private void OnPaintLyrics(Graphics g)
        {
            TaskbarLyricsConfig cfg = EnsureLyricsConfig();
            DrawBackRow(g, _lBackRect);
            // 状态条
            using (GraphicsPath sp = GlassUi.Round(_lStatusRect, 12f))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(118, 255, 255, 255)))
                g.FillPath(sb, sp);
            bool on = _state.Config.ShowTaskbarMedia;
            Color stDot = on ? Color.FromArgb(230, GlassUi.Current.Primary) : Color.FromArgb(150, 100, 116, 139);
            using (SolidBrush db = new SolidBrush(stDot))
                g.FillEllipse(db, _lStatusRect.X + 10f, _lStatusRect.Y + (_lStatusRect.Height - 6f) / 2f, 6f, 6f);
            string status;
            if (!on) status = "未启用 · 打开后按下方模式显示任务栏歌词";
            else
            {
                status = "已启用 · 当前：" + TaskbarLyricsConfig.ModeLabel(cfg.Mode);
                if (cfg.Mode == "floating") status += "（" + TaskbarLyricsConfig.FloatStyleLabel(cfg.FloatStyle) + "）";
                if (cfg.Mode == "dock") status += (cfg.DockPosition == "top" ? " · 屏幕顶部" : " · 屏幕底部");
            }
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
            using (StringFormat sf = VCenter())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(status, _fSmall, sb, new RectangleF(_lStatusRect.X + 22f, _lStatusRect.Y, _lStatusRect.Width - 32f, _lStatusRect.Height), sf);
            }

            DrawItem(g, _lEnableRect, "lenable", "note", "启用任务栏歌词", "", false, on);

            string modeLabel = TaskbarLyricsConfig.ModeLabel(cfg.Mode);
            DrawSectionHeader(g, _lModeHead, "展示模式", "当前：" + modeLabel);
            string[] modeKeys = new string[] { "embedded", "immersive", "dock", "floating" };
            string[] modeLabels = new string[] { "内嵌任务栏", "沉浸", "Dock 栏", "悬浮歌词" };
            for (int i = 0; i < _lModeChips.Length; i++)
                DrawModeChip(g, _lModeChips[i], "lmode" + i, modeLabels[i], string.Equals(cfg.Mode, modeKeys[i], StringComparison.OrdinalIgnoreCase), !on);

            DrawSectionHeader(g, _lStyleHead, "悬浮样式", "当前：" + TaskbarLyricsConfig.FloatStyleLabel(cfg.FloatStyle));
            string[] styleKeys = new string[] { "bar", "capsule", "panel" };
            string[] styleLabels = new string[] { "透明歌词条", "胶囊", "歌词面板" };
            for (int i = 0; i < _lStyleChips.Length; i++)
                DrawModeChip(g, _lStyleChips[i], "lstyle" + i, styleLabels[i], string.Equals(cfg.FloatStyle, styleKeys[i], StringComparison.OrdinalIgnoreCase), !on || cfg.Mode != "floating");

            DrawSectionHeader(g, _lAlignHead, "歌词对齐", "当前：" + TaskbarLyricsConfig.AlignLabel(cfg.Align));
            string[] alignKeys = new string[] { "left", "center", "right" };
            string[] alignLabels = new string[] { "左对齐", "居中", "右对齐" };
            for (int i = 0; i < _lAlignChips.Length; i++)
                DrawModeChip(g, _lAlignChips[i], "lalign" + i, alignLabels[i], string.Equals(cfg.Align, alignKeys[i], StringComparison.OrdinalIgnoreCase), !on);

            DrawItem(g, _lAuxRect, "laux", "bars", "翻译 / 下一句辅助歌词", "", false, cfg.ShowAux);
            DrawItem(g, _lCoverRect, "lcover", "sliders", "显示专辑封面（在线自动取色）", "", false, cfg.ShowCover);
            DrawItem(g, _lInfoRect, "linfo", "strip", "显示歌曲标题与歌手", "", false, cfg.ShowInfo);
            DrawItem(g, _lSimRect, "lsim", "note", "逐行歌词模拟逐字高亮", "", false, cfg.SimulateChar);
            DrawItem(g, _lLockRect, "llock", "tb", "锁定悬浮歌词（鼠标穿透）", "", false, cfg.Locked);

            DrawItem(g, _lRescanRect, "lrescan", "refresh", "重新匹配歌词", "", false, false);
            DrawItem(g, _lOpenSettingsRect, "lopensettings", "sliders", "完整设置…", "", false, false);
        }

        private void OnPaintAppearance(Graphics g)
        {
            TaskbarTransparencyConfig tb = EnsureTb();
            // 返回行
            DrawBackRow(g, _backRect);
            // 引擎状态条
            using (GraphicsPath sp = GlassUi.Round(_statusRect, 12f))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(118, 255, 255, 255)))
                g.FillPath(sb, sp);
            Color stDot = tb.Enabled ? Color.FromArgb(230, GlassUi.Current.Primary) : Color.FromArgb(150, 100, 116, 139);
            using (SolidBrush db = new SolidBrush(stDot))
                g.FillEllipse(db, _statusRect.X + 10f, _statusRect.Y + (_statusRect.Height - 6f) / 2f, 6f, 6f);
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
            using (StringFormat sf = VCenter())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(_tbStatus, _fSmall, sb, new RectangleF(_statusRect.X + 22f, _statusRect.Y, _statusRect.Width - 32f, _statusRect.Height), sf);
            }

            DrawItem(g, _p1EnableRect, "tben2", "tb", "启用任务栏透明引擎", "", false, tb.Enabled);
            DrawItem(g, _p1BorderRect, "tbborder2", "tbborder", "隐藏任务栏边框线", "", false, tb.HideBorder);

            int activeIdx = TaskbarEngine.StateIndexOf(_tbActiveState);
            DrawSectionHeader(g, _stateHeadRect, "状态场景（点击展开模式）", "当前：" + TaskbarEngine.States[activeIdx].ShortLabel);

            for (int i = 0; i < TaskbarEngine.States.Length && i < _stateRowRects.Length; i++)
            {
                bool expanded = _expandedState == i;
                DrawStateRow(g, _stateRowRects[i], i, activeIdx == i, expanded);
                if (!expanded) continue;
                RectangleF panel = _stateExpandRect;
                if (panel.Height > 2f)
                {
                    using (GraphicsPath pp = GlassUi.Round(new RectangleF(panel.X, panel.Y + 1f, panel.Width, panel.Height - 2f), 12f))
                    using (SolidBrush pb = new SolidBrush(Color.FromArgb(86, 255, 255, 255)))
                        g.FillPath(pb, pp);
                }
                if (!tb.Enabled)
                {
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(255, 100, 116, 139)))
                    using (StringFormat hf = VCenter())
                    {
                        hf.Alignment = StringAlignment.Center;
                        g.DrawString("开启「启用任务栏透明引擎」后可调整模式、颜色与透明度", _fSmall, hb,
                            new RectangleF(panel.X + 8f, panel.Y + 4f, panel.Width - 16f, Math.Max(24f, panel.Height - 8f)), hf);
                    }
                    continue;
                }
                TaskbarStateSetting s = tb.Get(TaskbarEngine.States[i].Key);
                string curMode = TaskbarEngine.NormalizeMode(s.Mode);
                for (int m = 0; m < TaskbarEngine.ModeKeys.Length && m < _modeChipRects.Length; m++)
                {
                    string mk = TaskbarEngine.ModeKeys[m];
                    bool disabled = (mk == "blur" && !TaskbarEngine.BlurSupported);
                    bool selected = string.Equals(curMode, mk, StringComparison.OrdinalIgnoreCase) && !disabled;
                    DrawModeChip(g, _modeChipRects[m], "tbmode" + m, TaskbarEngine.ModeLabels[m], selected, disabled);
                }
                // 颜色选择按钮
                bool colorHover = _hover == "tbcolor";
                RectangleF cb = _colorBtnRect;
                using (GraphicsPath cp = GlassUi.Round(cb, 14f))
                {
                    using (SolidBrush b = new SolidBrush(colorHover ? Color.FromArgb(215, 255, 255, 255) : Color.FromArgb(160, 255, 255, 255)))
                        g.FillPath(b, cp);
                    using (Pen pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1f))
                        g.DrawPath(pen, cp);
                }
                Color sw = TaskbarEngine.ParseRgbColor(s.Color);
                using (GraphicsPath swp = GlassUi.Round(_colorSwatchRect, 5f))
                using (SolidBrush swb = new SolidBrush(sw))
                    g.FillPath(swb, swp);
                using (Pen swp2 = new Pen(Color.FromArgb(130, 100, 116, 139), 1f))
                using (GraphicsPath swp3 = GlassUi.Round(_colorSwatchRect, 5f))
                    g.DrawPath(swp2, swp3);
                using (SolidBrush tb2 = new SolidBrush(Color.FromArgb(255, 30, 41, 59)))
                using (StringFormat cf = VCenter())
                    g.DrawString("选择颜色…", _fSmall, tb2, new RectangleF(_colorSwatchRect.Right + 6f, cb.Y, cb.Right - _colorSwatchRect.Right - 10f, cb.Height), cf);

                // 透明度标签
                int pct = TaskbarEngine.ColorAlphaPercent(s.Color);
                using (SolidBrush lb = new SolidBrush(Color.FromArgb(255, 71, 85, 105)))
                using (StringFormat lf = VCenter())
                {
                    lf.Alignment = StringAlignment.Center;
                    float lx = cb.Right + 2f;
                    float lw = _opPillRect.X - lx - 2f;
                    if (lw > 18f) g.DrawString("透明度", _fSmall, lb, new RectangleF(lx, cb.Y, lw, cb.Height), lf);
                }
                DrawMiniStepper(g, _opPillRect, _opMinusRect, _opPlusRect, "tbop-", "tbop+", pct + "%");
            }
        }

        private void DrawBackRow(Graphics g, RectangleF r)
        {
            bool hover = _hover == "back";
            if (hover)
            {
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(r.X + 1f, r.Y + 1f, r.Width - 2f, r.Height - 2f), 11f))
                using (SolidBrush hb = new SolidBrush(_pressed == "back" ? Color.FromArgb(86, 255, 255, 255) : Color.FromArgb(64, 255, 255, 255)))
                    g.FillPath(hb, hp);
            }
            Color ic = Color.FromArgb(225, GlassUi.Current.PrimaryDeep);
            using (Pen p = new Pen(ic, 1.7f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                float cx = r.X + 18f, cy = r.Y + r.Height / 2f;
                g.DrawLine(p, cx + 4f, cy - 5f, cx - 2f, cy);
                g.DrawLine(p, cx - 2f, cy, cx + 4f, cy + 5f);
            }
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 15, 23, 42)))
            using (StringFormat sf = VCenter())
                g.DrawString("返回快捷菜单", _fItem, tb, new RectangleF(r.X + 34f, r.Y, r.Width - 42f, r.Height), sf);
        }

        private void DrawSectionHeader(Graphics g, RectangleF r, string text, string rightText)
        {
            using (SolidBrush sec = new SolidBrush(Color.FromArgb(255, 71, 85, 105)))
            using (StringFormat sf = VCenter())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                float rightW = 0f;
                if (!string.IsNullOrEmpty(rightText))
                {
                    rightW = Math.Min(r.Width * 0.7f, g.MeasureString(rightText, _fSmall).Width + 14f);
                    using (StringFormat rf = VCenter())
                    {
                        rf.Alignment = StringAlignment.Far;
                        rf.Trimming = StringTrimming.EllipsisCharacter;
                        using (SolidBrush rb = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
                            g.DrawString(rightText, _fSmall, rb, new RectangleF(r.Right - rightW, r.Y, rightW, r.Height), rf);
                    }
                }
                g.DrawString(text, _fSmall, sec, new RectangleF(r.X, r.Y, r.Width - rightW - 4f, r.Height), sf);
            }
        }

        private void DrawItem(Graphics g, RectangleF r, string key, string glyphKey, string text, string shortcut, bool danger, bool toggleOn)
        {
            bool hover = _hover == key;
            bool pressed = _pressed == key;
            if (hover)
            {
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(r.X + 1f, r.Y + 1f, r.Width - 2f, r.Height - 2f), 12f))
                using (SolidBrush hb = new SolidBrush(danger ? Color.FromArgb(60, 254, 202, 202) : (pressed ? Color.FromArgb(80, 255, 255, 255) : Color.FromArgb(60, 255, 255, 255))))
                    g.FillPath(hb, hp);
            }
            Color ic = danger ? Color.FromArgb(235, 185, 28, 28) : Color.FromArgb(225, GlassUi.Current.PrimaryDeep);
            if (key == "exit") ic = Color.FromArgb(225, 190, 24, 24);
            RectangleF ib = new RectangleF(r.X + 13f, r.Y + (r.Height - 18f) / 2f, 18f, 18f);
            DrawGlyph(g, ib, glyphKey, ic);
            Color tc = danger ? Color.FromArgb(255, 176, 22, 22) : Color.FromArgb(255, 15, 23, 42);
            using (SolidBrush tb = new SolidBrush(tc))
            using (StringFormat sf = VCenter())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text, _fItem, tb, new RectangleF(r.X + 42f, r.Y, r.Width - 104f, r.Height), sf);
            }
            if (key == "auto" || key == "strip" || key == "tben" || key == "tben2" || key == "tbborder" || key == "tbborder2"
                || key == "lenable" || key == "laux" || key == "lcover" || key == "linfo" || key == "lsim" || key == "llock")
                DrawSwitch(g, new RectangleF(r.Right - 14f - 38f, r.Y + (r.Height - 22f) / 2f, 38f, 22f), toggleOn);
        }

        private void DrawValueRow(Graphics g, RectangleF r, string key, string glyphKey, string text, string value, bool pill, bool chevron)
        {
            bool hover = _hover == key;
            if (hover)
            {
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(r.X + 1f, r.Y + 1f, r.Width - 2f, r.Height - 2f), 12f))
                using (SolidBrush hb = new SolidBrush(_pressed == key ? Color.FromArgb(80, 255, 255, 255) : Color.FromArgb(56, 255, 255, 255)))
                    g.FillPath(hb, hp);
            }
            Color ic = Color.FromArgb(225, GlassUi.Current.PrimaryDeep);
            RectangleF ib = new RectangleF(r.X + 13f, r.Y + (r.Height - 18f) / 2f, 18f, 18f);
            DrawGlyph(g, ib, glyphKey, ic);

            float rightReserve = 0f;
            float valueW = 0f;
            if (!string.IsNullOrEmpty(value))
                valueW = g.MeasureString(value, pill ? _fSmallB : _fSmall, 999, StringFormat.GenericTypographic).Width;
            if (pill && !string.IsNullOrEmpty(value)) rightReserve = valueW + 18f + 10f;
            else if (!string.IsNullOrEmpty(value)) rightReserve = valueW + 8f;
            if (chevron) rightReserve += 16f;

            using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 15, 23, 42)))
            using (StringFormat sf = VCenter())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text, _fItem, tb, new RectangleF(r.X + 42f, r.Y, Math.Max(20f, r.Width - 42f - rightReserve - 8f), r.Height), sf);
            }

            float rightEdge = r.Right - 14f;
            if (chevron)
            {
                using (Pen p = new Pen(Color.FromArgb(215, 71, 85, 105), 1.6f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    float cx = rightEdge - 5f, cy = r.Y + r.Height / 2f;
                    g.DrawLine(p, cx - 2.5f, cy - 4.5f, cx + 2f, cy);
                    g.DrawLine(p, cx + 2f, cy, cx - 2.5f, cy + 4.5f);
                }
                rightEdge -= 16f;
            }
            if (!string.IsNullOrEmpty(value))
            {
                if (pill)
                {
                    float pw = valueW + 18f;
                    RectangleF pr = new RectangleF(rightEdge - pw, r.Y + (r.Height - 22f) / 2f, pw, 22f);
                    using (GraphicsPath pp = GlassUi.Round(pr, 11f))
                    using (SolidBrush pb = new SolidBrush(Color.FromArgb(44, GlassUi.Current.Primary)))
                        g.FillPath(pb, pp);
                    using (SolidBrush vb = new SolidBrush(Color.FromArgb(255, GlassUi.Current.PrimaryDeep)))
                    using (StringFormat vf = VCenter())
                    {
                        vf.Alignment = StringAlignment.Center;
                        g.DrawString(value, _fSmallB, vb, pr, vf);
                    }
                }
                else
                {
                    using (SolidBrush vb = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
                    using (StringFormat vf = VCenter())
                    {
                        vf.Alignment = StringAlignment.Far;
                        g.DrawString(value, _fSmall, vb, new RectangleF(rightEdge - valueW - 4f, r.Y, valueW + 4f, r.Height), vf);
                    }
                }
            }
        }

        private void DrawStepperRow(Graphics g, RectangleF r, string glyphKey, string label, string valueText,
            RectangleF minus, RectangleF pill, RectangleF plus, string keyMinus, string keyPlus)
        {
            Color ic = Color.FromArgb(225, GlassUi.Current.PrimaryDeep);
            RectangleF ib = new RectangleF(r.X + 13f, r.Y + (r.Height - 18f) / 2f, 18f, 18f);
            DrawGlyph(g, ib, glyphKey, ic);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 15, 23, 42)))
            using (StringFormat sf = VCenter())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(label, _fItem, tb, new RectangleF(r.X + 42f, r.Y, Math.Max(20f, minus.X - (r.X + 42f) - 6f), r.Height), sf);
            }
            DrawMiniStepper(g, pill, minus, plus, keyMinus, keyPlus, valueText);
        }

        private void DrawMiniStepper(Graphics g, RectangleF pill, RectangleF minus, RectangleF plus, string keyMinus, string keyPlus, string valueText)
        {
            using (GraphicsPath pp = GlassUi.Round(pill, 13f))
            {
                using (SolidBrush pb = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
                    g.FillPath(pb, pp);
                using (Pen pen = new Pen(Color.FromArgb(160, 255, 255, 255), 1f))
                    g.DrawPath(pen, pp);
            }
            DrawStepBtn(g, minus, keyMinus, false);
            DrawStepBtn(g, plus, keyPlus, true);
            using (SolidBrush vb = new SolidBrush(Color.FromArgb(255, 30, 41, 59)))
            using (StringFormat vf = VCenter())
            {
                vf.Alignment = StringAlignment.Center;
                RectangleF vr = new RectangleF(minus.Right, pill.Y, Math.Max(10f, plus.X - minus.Right), pill.Height);
                g.DrawString(valueText, _fVal, vb, vr, vf);
            }
        }

        private void DrawStepBtn(Graphics g, RectangleF r, string key, bool isPlus)
        {
            bool hover = _hover == key;
            if (hover)
            {
                RectangleF cr = new RectangleF(r.X + (r.Width - 20f) / 2f, r.Y + (r.Height - 20f) / 2f, 20f, 20f);
                using (GraphicsPath hp = GlassUi.Round(cr, 10f))
                using (SolidBrush hb = new SolidBrush(_pressed == key ? Color.FromArgb(90, 255, 255, 255) : Color.FromArgb(70, 255, 255, 255)))
                    g.FillPath(hb, hp);
            }
            Color c = hover ? Color.FromArgb(255, GlassUi.Current.PrimaryDeep) : Color.FromArgb(255, 51, 65, 85);
            using (Pen p = new Pen(c, 1.6f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
                g.DrawLine(p, cx - 4f, cy, cx + 4f, cy);
                if (isPlus) g.DrawLine(p, cx, cy - 4f, cx, cy + 4f);
            }
        }

        private void DrawStateRow(Graphics g, RectangleF r, int index, bool active, bool expanded)
        {
            string key = "tbst" + index;
            bool hover = _hover == key;
            if (hover || expanded)
            {
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(r.X + 1f, r.Y + 1f, r.Width - 2f, r.Height - 2f), 11f))
                using (SolidBrush hb = new SolidBrush(expanded ? Color.FromArgb(96, 255, 255, 255) : Color.FromArgb(58, 255, 255, 255)))
                    g.FillPath(hb, hp);
            }
            if (active)
            {
                using (SolidBrush db = new SolidBrush(Color.FromArgb(235, GlassUi.Current.Primary)))
                    g.FillEllipse(db, r.X + 10f, r.Y + (r.Height - 6f) / 2f, 6f, 6f);
            }
            TaskbarTransparencyConfig tb = EnsureTb();
            TaskbarStateSetting s = tb.Get(TaskbarEngine.States[index].Key);
            using (SolidBrush lb = new SolidBrush(Color.FromArgb(255, 15, 23, 42)))
            using (StringFormat lf = VCenter())
            {
                lf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(TaskbarEngine.States[index].ShortLabel, _fItem, lb,
                    new RectangleF(r.X + 24f, r.Y, r.Width - 24f - 124f, r.Height), lf);
            }
            // 当前模式胶囊
            string modeText = TaskbarEngine.ModeDisplayName(TaskbarEngine.NormalizeMode(s.Mode));
            float mw = 92f;
            RectangleF mr = new RectangleF(r.Right - 30f - mw, r.Y + (r.Height - 22f) / 2f, mw, 22f);
            using (GraphicsPath mp = GlassUi.Round(mr, 11f))
            using (SolidBrush mb = new SolidBrush(Color.FromArgb(120, 255, 255, 255)))
                g.FillPath(mb, mp);
            using (SolidBrush mtb = new SolidBrush(Color.FromArgb(255, GlassUi.Current.PrimaryDeep)))
            using (StringFormat mf = VCenter())
            {
                mf.Alignment = StringAlignment.Center;
                g.DrawString(modeText, _fSmallB, mtb, mr, mf);
            }
            // 展开箭头
            using (Pen p = new Pen(Color.FromArgb(215, 71, 85, 105), 1.6f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                float cx = r.Right - 18f, cy = r.Y + r.Height / 2f;
                if (expanded)
                {
                    g.DrawLine(p, cx - 4.5f, cy + 2f, cx, cy - 2.5f);
                    g.DrawLine(p, cx, cy - 2.5f, cx + 4.5f, cy + 2f);
                }
                else
                {
                    g.DrawLine(p, cx - 4.5f, cy - 2f, cx, cy + 2.5f);
                    g.DrawLine(p, cx, cy + 2.5f, cx + 4.5f, cy - 2f);
                }
            }
        }

        private void DrawModeChip(Graphics g, RectangleF r, string key, string text, bool selected, bool disabled)
        {
            bool hover = _hover == key && !disabled;
            if (selected)
            {
                using (GraphicsPath sp = GlassUi.Round(r, 12f))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(235, GlassUi.Current.Primary)))
                    g.FillPath(sb, sp);
            }
            else
            {
                using (GraphicsPath sp = GlassUi.Round(r, 12f))
                {
                    using (SolidBrush sb = new SolidBrush(disabled ? Color.FromArgb(80, 255, 255, 255) : (hover ? Color.FromArgb(210, 255, 255, 255) : Color.FromArgb(150, 255, 255, 255))))
                        g.FillPath(sb, sp);
                    using (Pen pen = new Pen(Color.FromArgb(165, 255, 255, 255), 1f))
                        g.DrawPath(pen, sp);
                }
            }
            Color tc = selected ? Color.White : (disabled ? Color.FromArgb(130, 100, 116, 139) : Color.FromArgb(255, 30, 41, 59));
            using (SolidBrush tb = new SolidBrush(tc))
            using (StringFormat sf = VCenter())
            {
                sf.Alignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text, _fSmallB, tb, r, sf);
            }
        }

        private void DrawDeviceRow(Graphics g, RectangleF r, DeviceState d, bool hover, bool pressed)
        {
            bool hidden = _state.IsStripDeviceHidden(d.Key);
            if (hover)
            {
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(r.X + 1f, r.Y + 1f, r.Width - 2f, r.Height - 2f), 12f))
                using (SolidBrush hb = new SolidBrush(pressed ? Color.FromArgb(80, 255, 255, 255) : Color.FromArgb(56, 255, 255, 255)))
                    g.FillPath(hb, hp);
            }
            GlassTheme th = GlassUi.Current;
            Color ic = hidden ? Color.FromArgb(170, 100, 116, 139) : Color.FromArgb(230, th.PrimaryDeep);
            RectangleF tile = new RectangleF(r.X + 12f, r.Y + 8f, 28f, 28f);
            using (GraphicsPath tp = GlassUi.Round(tile, 9f))
            using (SolidBrush tb = new SolidBrush(hidden ? Color.FromArgb(120, 255, 255, 255) : Color.FromArgb(190, 255, 255, 255)))
                g.FillPath(tb, tp);
            IconPainter.DrawDevice(g, new RectangleF(tile.X + 5f, tile.Y + 5f, 18f, 18f), d, ic, 1.5f);

            string name = string.IsNullOrEmpty(d.Name) ? "未知设备" : d.Name;
            Color nameColor = hidden ? Color.FromArgb(255, 71, 85, 105) : Color.FromArgb(255, 15, 23, 42);
            using (SolidBrush nb = new SolidBrush(nameColor))
            using (StringFormat nf = VCenter())
            {
                nf.Trimming = StringTrimming.EllipsisCharacter;
                nf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(name, _fItemB, nb, new RectangleF(r.X + 48f, r.Y + 4f, r.Width - 48f - 62f, 20f), nf);
            }
            string sub;
            if (d.HasPercent)
            {
                string pctText = (d.Coarse ? "≈" : "") + d.Percent + "%";
                if (d.IsStaleReading)
                {
                    // v18.19：非最新读数明确提示，和主卡片、任务栏提示保持同一语义
                    sub = "上次 " + pctText + " · 非最新";
                    DateTime ts = d.UpdatedUtc > new DateTime(2020, 1, 1) ? d.UpdatedUtc : d.HistoryUtc;
                    if (ts > new DateTime(2020, 1, 1)) sub += "（" + ts.ToLocalTime().ToString("MM-dd HH:mm") + " 获取）";
                }
                else
                {
                    sub = pctText;
                    if (d.UpdatedUtc > new DateTime(2020, 1, 1)) sub += " · 获取 " + d.UpdatedUtc.ToLocalTime().ToString("HH:mm:ss");
                    if (d.Charging) sub += d.ChargingInferred ? (d.Percent >= 100 ? " · 充电完成（推断）" : " · 充电中（按电量上升推断）") : (d.Percent >= 100 ? " · 充电完成" : " · 充电中");
                }
            }
            else if (d.HasHistoryValue)
            {
                // v18.19：任何设备当前读不到实时电量但有历史值，统一显示「上次 xx% · 非最新」
                sub = "上次 " + d.HistoryPercent + "% · 非最新（" + d.HistoryUtc.ToLocalTime().ToString("MM-dd HH:mm") + " 获取）";
            }
            else if (!string.IsNullOrEmpty(d.Note) && d.Note.IndexOf("仅资料", StringComparison.Ordinal) >= 0) sub = "仅资料 · 蓝牙音响";
            else if (d.Kind == DeviceKind.Speaker && !d.HasPercent) sub = "仅资料 · 蓝牙音响";
            else sub = "电量获取中…";
            using (SolidBrush sb = new SolidBrush(hidden ? Color.FromArgb(255, 71, 85, 105) : Color.FromArgb(255, 30, 41, 59)))
            using (StringFormat sf = VCenter())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(sub, _fSmall, sb, new RectangleF(r.X + 48f, r.Y + 22f, r.Width - 48f - 62f, 17f), sf);
            }
            DrawSwitch(g, new RectangleF(r.Right - 14f - 38f, r.Y + 11f, 38f, 22f), !hidden);
        }

        private static void DrawSwitch(Graphics g, RectangleF sw, bool on)
        {
            float radius = sw.Height / 2f;
            using (GraphicsPath sp = GlassUi.Round(sw, radius))
            {
                if (on)
                {
                    using (SolidBrush ob = new SolidBrush(Color.FromArgb(232, GlassUi.Current.Primary)))
                        g.FillPath(ob, sp);
                }
                else
                {
                    using (SolidBrush off = new SolidBrush(Color.FromArgb(96, 100, 116, 139)))
                        g.FillPath(off, sp);
                }
            }
            using (GraphicsPath sp2 = GlassUi.Round(new RectangleF(sw.X + 0.6f, sw.Y + 0.6f, sw.Width - 1.2f, sw.Height - 1.2f), radius - 0.6f))
            using (Pen pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1f))
                g.DrawPath(pen, sp2);
            float ks = sw.Height - 4f;
            float kx = sw.X + 2f + (on ? (sw.Width - ks - 4f) : 0f);
            using (SolidBrush wb = new SolidBrush(Color.White))
                g.FillEllipse(wb, kx, sw.Y + 2f, ks, ks);
        }

        private static void DrawGlyph(Graphics g, RectangleF b, string key, Color c)
        {
            using (Pen p = new Pen(c, 1.55f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                float x = b.X, y = b.Y, w = b.Width, h = b.Height;
                if (key == "open")
                {
                    using (GraphicsPath wp = GlassUi.Round(new RectangleF(x + 1.5f, y + 2.5f, w - 3f, h - 4.5f), 3.5f))
                        g.DrawPath(p, wp);
                    g.DrawLine(p, x + 3.5f, y + 7f, x + w - 3.5f, y + 7f);
                    g.DrawLine(p, x + 5.2f, y + 4.6f, x + 5.6f, y + 4.6f);
                }
                else if (key == "speed")
                {
                    g.DrawArc(p, x + 2.5f, y + 2.5f, w - 5f, h - 5f, 195f, 150f);
                    g.DrawLine(p, x + w / 2f, y + h / 2f + 1f, x + w / 2f + 4.8f, y + h / 2f - 4.4f);
                    using (SolidBrush db = new SolidBrush(c)) g.FillEllipse(db, x + w / 2f - 1.8f, y + h / 2f - 0.8f, 3.6f, 3.6f);
                }
                else if (key == "refresh")
                {
                    g.DrawArc(p, x + 2f, y + 2f, w - 4f, h - 4f, 40f, 285f);
                    g.DrawLine(p, x + w - 4.6f, y + 3.2f, x + w - 3.8f, y + 7.2f);
                    g.DrawLine(p, x + w - 4.6f, y + 3.2f, x + w - 8.2f, y + 4.6f);
                }
                else if (key == "strip")
                {
                    using (GraphicsPath sp = GlassUi.Round(new RectangleF(x + 1.5f, y + 4f, w - 3f, h - 8.5f), 3f))
                        g.DrawPath(p, sp);
                    g.DrawLine(p, x + 5f, y + 11.5f, x + 5.6f, y + 11.5f);
                    g.DrawLine(p, x + 8.4f, y + 9.5f, x + 8.4f, y + 11.5f);
                    g.DrawLine(p, x + 11.4f, y + 7.6f, x + 11.4f, y + 11.5f);
                }
                else if (key == "auto")
                {
                    g.DrawArc(p, x + 3f, y + 2f, w - 6f, h - 4f, -55f, 290f);
                    g.DrawLine(p, x + w / 2f, y + 1.5f, x + w / 2f, y + h / 2f + 2f);
                }
                else if (key == "exit")
                {
                    g.DrawArc(p, x + 2f, y + 2f, w - 4f, h - 4f, -55f, 290f);
                    g.DrawLine(p, x + w / 2f, y + 1.5f, x + w / 2f, y + h / 2f + 2f);
                }
                else if (key == "headset")
                {
                    g.DrawArc(p, x + 2.5f, y + 2.5f, w - 5f, h - 4f, 180f, 180f);
                    g.DrawLine(p, x + 2.5f, y + 9f, x + 2.5f, y + 12.5f);
                    g.DrawLine(p, x + w - 2.5f, y + 9f, x + w - 2.5f, y + 12.5f);
                    g.DrawLine(p, x + 4.5f, y + 12f, x + 4.5f, y + 14.5f);
                    g.DrawLine(p, x + w - 4.5f, y + 12f, x + w - 4.5f, y + 14.5f);
                }
                else if (key == "bell")
                {
                    using (GraphicsPath bp = new GraphicsPath())
                    {
                        bp.AddArc(x + 4f, y + 2.5f, w - 8f, 8f, 180f, 180f);
                        bp.AddLine(x + w - 4f, y + 6.5f, x + w - 3f, y + 11.5f);
                        bp.AddLine(x + w - 3f, y + 11.5f, x + w - 1.5f, y + 13f);
                        bp.AddLine(x + w - 1.5f, y + 13f, x + 1.5f, y + 13f);
                        bp.AddLine(x + 1.5f, y + 13f, x + 3f, y + 11.5f);
                        bp.AddLine(x + 3f, y + 11.5f, x + 4f, y + 6.5f);
                        g.DrawPath(p, bp);
                    }
                    g.DrawLine(p, x + 7f, y + 15.5f, x + w - 7f, y + 15.5f);
                }
                else if (key == "bars")
                {
                    g.DrawLine(p, x + 3f, y + 5f, x + w - 3f, y + 5f);
                    g.DrawLine(p, x + 3f, y + 9f, x + w - 6f, y + 9f);
                    g.DrawLine(p, x + 3f, y + 13f, x + w - 9f, y + 13f);
                }
                else if (key == "tb")
                {
                    using (GraphicsPath wp = GlassUi.Round(new RectangleF(x + 1.5f, y + 2f, w - 3f, h - 4f), 3.5f))
                        g.DrawPath(p, wp);
                    g.DrawLine(p, x + 3.5f, y + 12f, x + w - 3.5f, y + 12f);
                    g.DrawLine(p, x + 6f, y + 7f, x + 11f, y + 7f);
                }
                else if (key == "tbborder")
                {
                    using (GraphicsPath wp = GlassUi.Round(new RectangleF(x + 1.5f, y + 3.5f, w - 3f, h - 6f), 3f))
                        g.DrawPath(p, wp);
                    using (Pen top = new Pen(c, 2.4f)) { top.StartCap = LineCap.Round; top.EndCap = LineCap.Round; g.DrawLine(top, x + 4f, y + 3.5f, x + w - 4f, y + 3.5f); }
                    g.DrawLine(p, x + 4f, y + 10f, x + w - 4f, y + 10f);
                }
                else if (key == "sliders")
                {
                    g.DrawLine(p, x + 2.5f, y + 5f, x + w - 2.5f, y + 5f);
                    g.DrawLine(p, x + 2.5f, y + 9.5f, x + w - 2.5f, y + 9.5f);
                    g.DrawLine(p, x + 2.5f, y + 14f, x + w - 2.5f, y + 14f);
                    using (SolidBrush kb = new SolidBrush(Color.FromArgb(240, 255, 255, 255)))
                    {
                        g.FillEllipse(kb, x + 6f, y + 3.2f, 3.6f, 3.6f);
                        g.FillEllipse(kb, x + 10.5f, y + 7.7f, 3.6f, 3.6f);
                        g.FillEllipse(kb, x + 5.2f, y + 12.2f, 3.6f, 3.6f);
                    }
                }
                else if (key == "note")
                {
                    using (SolidBrush nb = new SolidBrush(c))
                    {
                        g.FillEllipse(nb, x + 2.4f, y + 12.2f, 5.2f, 3.8f);
                        g.FillEllipse(nb, x + 10.0f, y + 10.6f, 5.2f, 3.8f);
                    }
                    g.DrawLine(p, x + 7.4f, y + 14.0f, x + 7.4f, y + 3.6f);
                    g.DrawLine(p, x + 15.0f, y + 12.4f, x + 15.0f, y + 2.8f);
                    g.DrawLine(p, x + 7.4f, y + 3.6f, x + 15.0f, y + 2.8f);
                }
            }
        }

        private static StringFormat VCenter()
        {
            StringFormat sf = new StringFormat();
            sf.LineAlignment = StringAlignment.Center;
            sf.FormatFlags = StringFormatFlags.NoWrap;
            return sf;
        }
    }
}