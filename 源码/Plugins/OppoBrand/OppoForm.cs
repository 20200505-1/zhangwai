using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// OPPO / OnePlus / realme / vivo / iQOO 耳机资料页（oppo-brand v1.0.0）：
    /// 型号识别与手动选择、系统蓝牙连接/电量、官方型号表能力声明与开源来源说明。
    /// 只读取掌外已有 DeviceState 快照，不连接蓝牙、不写入任何耳机控制协议。
    /// </summary>
    public sealed class OppoForm : Form
    {
        private const float W = 660f;
        private const float H = 860f;
        private const int VisibleRows = 13;
        private const float RowH = 46f;
        private const float RowsTop = 170f;
        private const float ListW = 612f;
        private const float ListX = 24f;
        private static readonly Color SearchBack = Color.FromArgb(248, 251, 255);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
        private const int EM_SETCUEBANNER = 0x1501;
        private const string SearchHintText = "搜索型号，例如 Enco X2、Buds Pro、iQOO TWS";

        private readonly AppState _state;
        private readonly DeviceState _deviceSeed;
        private DeviceState _live;
        private readonly string _deviceKey;
        private readonly string _deviceName;
        private readonly Action<string> _log;

        private OppoModel _model;
        private bool _manual;
        private string _mode = "device"; // device / picker
        private List<OppoModel> _results = new List<OppoModel>();
        private int _scroll;
        private readonly TextBox _searchBox;
        private string _searchText = "";

        private string _status = "";
        private string _statusKind = "info";
        private string _hoverKey = "";
        private string _pressedKey = "";
        private bool _draggingWindow;
        private Point _dragOffset;
        private readonly Dictionary<string, RectangleF> _hits = new Dictionary<string, RectangleF>(StringComparer.Ordinal);
        private readonly Dictionary<string, OppoModel> _rowTargets = new Dictionary<string, OppoModel>(StringComparer.Ordinal);

        private float _animClock;
        private readonly DateTime _swStart = DateTime.UtcNow;
        private readonly Timer _animTimer;
        private DateTime _lastLivePollUtc = DateTime.MinValue;
        private Bitmap _wall;

        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 14.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fH2 = new Font("Microsoft YaHei UI", 11.2f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fH3 = new Font("Microsoft YaHei UI", 9.9f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fModel = new Font("Microsoft YaHei UI", 14.0f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBody = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmallB = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBig = new Font("Segoe UI", 22f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fMoney = new Font("Segoe UI", 15.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold, GraphicsUnit.Point);

        private RectangleF CloseRect { get { return new RectangleF(W - 58f, 18f, 38f, 38f); } }
        private RectangleF SearchRect { get { return new RectangleF(40f, 94f, 580f, 38f); } }
        private RectangleF ListCard { get { return new RectangleF(ListX, 158f, ListW, 642f); } }

        public OppoForm(AppState state, DeviceState device, Action<string> log)
        {
            _state = state;
            _deviceSeed = device;
            _live = device;
            _log = log;
            _deviceName = (device != null && !string.IsNullOrEmpty(device.Name)) ? device.Name.Trim() : "OPPO / vivo 蓝牙耳机";
            _deviceKey = OppoOverrides.DeviceKeyOf(device);

            // 手动指定优先；否则按 Windows 设备名自动匹配。
            string overrideName = OppoOverrides.Get(_deviceKey);
            if (!string.IsNullOrEmpty(overrideName))
            {
                OppoModel picked = OppoCatalog.FindByName(overrideName);
                if (picked != null) { _model = picked; _manual = true; }
            }
            if (_model == null) _model = OppoCatalog.Match(_deviceName);
            _status = _model != null
                ? (_manual ? "已手动指定型号：" + _model.Name : "已匹配型号：" + _model.Name)
                : "未在 178 款型号库中自动匹配，请从型号库中手动选择";
            _statusKind = _model != null ? "ok" : "info";

            Text = "OPPO / vivo 耳机资料";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            TopMost = false;
            KeyPreview = true;
            BackColor = Color.FromArgb(238, 246, 255);
            DoubleBuffered = true;
            ClientSize = new Size((int)W, (int)H);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { Icon = IconPainter.CreateAppIcon(); } catch { }
            try { _wall = GlassUi.LoadBackdropBlur(96, 92); } catch { _wall = null; }

            _searchBox = new TextBox();
            _searchBox.BorderStyle = BorderStyle.None;
            _searchBox.Font = new Font("Microsoft YaHei UI", 10.2f, FontStyle.Regular);
            _searchBox.BackColor = SearchBack;
            _searchBox.ForeColor = Color.FromArgb(15, 23, 42);
            _searchBox.Visible = false;
            _searchBox.TextChanged += delegate
            {
                _searchText = _searchBox.Text ?? "";
                _scroll = 0;
                RebuildResults();
                Invalidate();
            };
            _searchBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                {
                    e.Handled = true; e.SuppressKeyPress = true;
                    LeavePicker();
                }
                else if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true; e.SuppressKeyPress = true;
                    if (_results != null && _results.Count > 0) ApplyPick(_results[0]);
                }
                else if (e.KeyCode == Keys.Down)
                {
                    e.Handled = true; e.SuppressKeyPress = true;
                    ScrollList(-1);
                }
                else if (e.KeyCode == Keys.Up)
                {
                    e.Handled = true; e.SuppressKeyPress = true;
                    ScrollList(1);
                }
            };
            _searchBox.MouseWheel += delegate(object s, MouseEventArgs e) { ScrollList(e.Delta); };
            Controls.Add(_searchBox);

            _animTimer = new Timer();
            _animTimer.Interval = 60;
            _animTimer.Tick += delegate { OnAnimTick(); };
            _animTimer.Start();
        }

        private static Color Ink { get { return GlassUi.Ink; } }
        private static Color Muted { get { return Color.FromArgb(255, 71, 85, 105); } }
        private static Color SoftInk { get { return Color.FromArgb(255, 30, 41, 59); } }
        private static Color Accent { get { return GlassUi.Current.Primary; } }
        private static Color AccentDeep { get { return GlassUi.Current.PrimaryDeep; } }
        private static Color Green { get { return Color.FromArgb(255, 22, 128, 96); } }
        private static Color Amber { get { return Color.FromArgb(255, 180, 83, 9); } }

        private static Color BrandColor(string brand)
        {
            if (string.Equals(brand, "OPPO", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(255, 15, 138, 106);
            if (string.Equals(brand, "OnePlus", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(255, 206, 36, 36);
            if (string.Equals(brand, "realme", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(255, 190, 125, 0);
            if (string.Equals(brand, "vivo", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(255, 37, 99, 235);
            if (string.Equals(brand, "iQOO", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(255, 217, 119, 6);
            return AccentDeep;
        }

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
            try { int pref = 1; DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int)); } catch { }
            ApplyRoundedRegion();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ApplyRoundedRegion(); }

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

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Activate(); BringToFront(); } catch { }
            LayoutChildControls();
            RefreshLive(true);
            Invalidate();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            try { if (_wall != null) { _wall.Dispose(); _wall = null; } } catch { }
            try { _searchBox.Font.Dispose(); } catch { }
            _fTitle.Dispose(); _fSub.Dispose(); _fH2.Dispose(); _fH3.Dispose(); _fModel.Dispose();
            _fBody.Dispose(); _fSmall.Dispose(); _fSmallB.Dispose(); _fBig.Dispose(); _fMoney.Dispose(); _fButton.Dispose();
            base.OnFormClosed(e);
        }

        private void OnAnimTick()
        {
            _animClock = (float)(DateTime.UtcNow - _swStart).TotalSeconds;
            if ((DateTime.UtcNow - _lastLivePollUtc).TotalMilliseconds >= 1000)
                RefreshLive(false);
            Invalidate();
        }

        private void RefreshLive(bool force)
        {
            _lastLivePollUtc = DateTime.UtcNow;
            if (_state == null || string.IsNullOrEmpty(_deviceKey)) return;
            try
            {
                DeviceState n = _state.SnapshotOne(_deviceKey);
                if (n == null) return;
                bool changed = force || _live == null || _live.Connected != n.Connected || _live.HasPercent != n.HasPercent
                    || _live.Percent != n.Percent || _live.Charging != n.Charging || _live.HasParts != n.HasParts
                    || _live.LeftPercent != n.LeftPercent || _live.RightPercent != n.RightPercent || _live.CasePercent != n.CasePercent
                    || _live.LeftCharging != n.LeftCharging || _live.RightCharging != n.RightCharging || _live.CaseCharging != n.CaseCharging
                    || !string.Equals(_live.Via ?? "", n.Via ?? "", StringComparison.Ordinal)
                    || !string.Equals(_live.Source ?? "", n.Source ?? "", StringComparison.Ordinal);
                _live = n;
                if (changed) Invalidate();
            }
            catch { }
        }

        private void Log(string line)
        {
            try { if (_log != null) _log(line); } catch { }
        }

        private void RebuildResults()
        {
            try { _results = OppoCatalog.Search(_searchText); }
            catch { _results = new List<OppoModel>(); }
            int max = Math.Max(0, _results.Count - VisibleRows);
            if (_scroll > max) _scroll = max;
            if (_scroll < 0) _scroll = 0;
        }

        private void EnsureSearchCue()
        {
            try
            {
                if (_searchBox != null && _searchBox.IsHandleCreated)
                    SendMessage(_searchBox.Handle, EM_SETCUEBANNER, (IntPtr)1, SearchHintText);
            }
            catch { }
        }

        private void EnterPicker()
        {
            _mode = "picker";
            _scroll = 0;
            _searchText = "";
            _searchBox.Text = "";
            _searchBox.ForeColor = Color.FromArgb(15, 23, 42);
            LayoutChildControls();
            _searchBox.Visible = true;
            EnsureSearchCue();
            RebuildResults();
            try { _searchBox.Focus(); } catch { }
            _searchBox.BringToFront();
            _status = "点击型号应用到当前设备 · 滚轮/↑↓ 浏览 · Esc 返回";
            _statusKind = "info";
            Invalidate();
        }

        private void LeavePicker()
        {
            _mode = "device";
            _searchBox.Visible = false;
            _searchText = "";
            _results = new List<OppoModel>();
            _scroll = 0;
            _status = _model != null
                ? (_manual ? "已手动指定型号：" + _model.Name : "已匹配型号：" + _model.Name)
                : "未在 178 款型号库中自动匹配，请从型号库中手动选择";
            _statusKind = _model != null ? "ok" : "info";
            try { Focus(); } catch { }
            Invalidate();
        }

        private void ApplyPick(OppoModel m)
        {
            if (m == null) return;
            _model = m;
            _manual = true;
            OppoOverrides.Set(_deviceKey, m.Name);
            _status = "已手动指定型号：" + m.Name + "（已保存）";
            _statusKind = "ok";
            Log("oppo-brand: " + _deviceName + " 手动指定型号 " + m.Name);
            _searchBox.Visible = false;
            _mode = "device";
            _searchText = "";
            _results = new List<OppoModel>();
            try { Focus(); } catch { }
            Invalidate();
        }

        private void ClearOverride()
        {
            _manual = false;
            OppoOverrides.Remove(_deviceKey);
            string name = (_live != null && !string.IsNullOrEmpty(_live.Name)) ? _live.Name : _deviceName;
            _model = OppoCatalog.Match(name);
            if (_model != null)
            {
                _status = "已恢复自动识别：" + _model.Name;
                _statusKind = "ok";
            }
            else
            {
                _status = "已清除手动型号，当前设备名仍未匹配到型号库";
                _statusKind = "info";
            }
            Log("oppo-brand: " + name + " 清除手动型号");
            Invalidate();
        }

        private void ScrollList(int delta)
        {
            if (_mode != "picker" || _results == null || _results.Count <= VisibleRows) return;
            int step = delta > 0 ? 3 : -3;
            if (delta == -1) step = 1;
            else if (delta == 1) step = -1;
            int max = Math.Max(0, _results.Count - VisibleRows);
            _scroll = Math.Max(0, Math.Min(max, _scroll + step));
            Invalidate();
        }

        private RectangleF SearchBoxChildBounds()
        {
            return new RectangleF(SearchRect.X + 32f, SearchRect.Y + 9f, SearchRect.Width - 44f, 24f);
        }

        private void LayoutChildControls()
        {
            if (_searchBox == null) return;
            RectangleF r = SearchBoxChildBounds();
            _searchBox.SetBounds((int)Math.Round(r.X), (int)Math.Round(r.Y), (int)Math.Round(r.Width), (int)Math.Round(r.Height));
            _searchBox.BringToFront();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_mode == "picker") ScrollList(e.Delta);
        }

        private string HitAt(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            if (CloseRect.Contains(pt)) return "close";
            foreach (KeyValuePair<string, RectangleF> kv in _hits)
            {
                if (kv.Value.Contains(pt)) return kv.Key;
            }
            return "";
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            string k = HitAt(e.Location);
            if (k == "" && e.Y <= 74)
            {
                _draggingWindow = true;
                Point sp = Cursor.Position;
                _dragOffset = new Point(sp.X - Location.X, sp.Y - Location.Y);
                Capture = true;
                return;
            }
            if (k != "")
            {
                _pressedKey = k;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_draggingWindow)
            {
                Point sp = Cursor.Position;
                Location = new Point(sp.X - _dragOffset.X, sp.Y - _dragOffset.Y);
                return;
            }
            string k = HitAt(e.Location);
            if (k != _hoverKey) { _hoverKey = k; Invalidate(); }
            Cursor = k.Length > 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_draggingWindow)
            {
                _draggingWindow = false;
                if (Capture) Capture = false;
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            string hit = HitAt(e.Location);
            string pressed = _pressedKey;
            _pressedKey = "";
            Invalidate();
            if (pressed.Length == 0 || pressed != hit) return;
            HandleHit(pressed);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverKey.Length > 0) { _hoverKey = ""; Invalidate(); }
        }

        private void HandleHit(string key)
        {
            if (key == "close") { Close(); return; }
            if (key == "pick") { EnterPicker(); return; }
            if (key == "auto") { ClearOverride(); return; }
            if (key != null && key.StartsWith("row:", StringComparison.Ordinal))
            {
                OppoModel m;
                if (_rowTargets.TryGetValue(key, out m)) ApplyPick(m);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                if (_mode == "picker") LeavePicker();
                else Close();
            }
        }

        // ───────────────────────── 绘制 ─────────────────────────

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            _hits.Clear();
            _rowTargets.Clear();

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF full = new RectangleF(0, 0, W, H);
            GlassUi.PaintAuroraBackdrop(g, full, _wall, _animClock);
            using (GraphicsPath frame = GlassUi.Round(new RectangleF(0.75f, 0.75f, W - 1.5f, H - 1.5f), 26f))
            using (LinearGradientBrush fb = new LinearGradientBrush(new PointF(0, 0), new PointF(W, H),
                Color.FromArgb(225, 255, 255, 255), Color.FromArgb(95, 255, 255, 255)))
            using (Pen fp = new Pen(fb, 1.5f))
                g.DrawPath(fp, frame);
            using (SolidBrush wash = new SolidBrush(Color.FromArgb(34, 244, 249, 255)))
                g.FillRectangle(wash, 12f, 12f, W - 24f, H - 24f);

            DrawHeader(g);
            if (_mode == "picker") DrawPicker(g);
            else DrawDevice(g);
            GlassUi.DrawStatusFooter(g, W, H, _status, _statusKind, _fSmall);
        }

        private void DrawHeader(Graphics g)
        {
            RectangleF iconRect = new RectangleF(24f, 18f, 46f, 46f);
            using (GraphicsPath ip = GlassUi.Round(iconRect, 15f))
            using (LinearGradientBrush ib = new LinearGradientBrush(iconRect,
                Color.FromArgb(245, GlassUi.Current.Primary), Color.FromArgb(240, GlassUi.Current.PrimarySecond), 60f))
                g.FillPath(ib, ip);
            using (SolidBrush glyph = new SolidBrush(Color.White))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(_mode == "picker" ? "库" : "耳", _fH2, glyph, iconRect, sf);
                sf.Dispose();
            }

            string title = _mode == "picker"
                ? "耳机型号资料库"
                : ((_model != null ? _model.Name : _deviceName) + " · 耳机资料");
            RectangleF tr = new RectangleF(82f, 14f, W - 158f, 28f);
            DrawEllipsis(g, title, _fTitle, Ink, tr, StringAlignment.Near);

            string sub = _mode == "picker"
                ? ("共 " + OppoCatalog.TotalCount + " 款：OPPO / OnePlus / realme " + OppoCatalog.OplusCount + " 款 · vivo / iQOO " + OppoCatalog.VivoCount + " 款")
                : "OPPO / OnePlus / realme · vivo / iQOO 型号资料与系统蓝牙状态";
            DrawEllipsis(g, sub, _fSub, Muted, new RectangleF(83f, 44f, W - 160f, 20f), StringAlignment.Near);

            bool hov = _hoverKey == "close" || _pressedKey == "close";
            RectangleF cr = CloseRect;
            using (GraphicsPath cp = GlassUi.Round(cr, cr.Width / 2f))
            using (SolidBrush cb = new SolidBrush(Color.FromArgb(hov ? 150 : 95, 255, 255, 255)))
                g.FillPath(cb, cp);
            using (Pen xp = new Pen(Color.FromArgb(255, 51, 65, 85), 1.9f))
            {
                xp.StartCap = LineCap.Round; xp.EndCap = LineCap.Round;
                float cx = cr.X + cr.Width / 2f, cy = cr.Y + cr.Height / 2f;
                g.DrawLine(xp, cx - 5.5f, cy - 5.5f, cx + 5.5f, cy + 5.5f);
                g.DrawLine(xp, cx + 5.5f, cy - 5.5f, cx - 5.5f, cy + 5.5f);
            }
        }

        private void DrawDevice(Graphics g)
        {
            DrawModelCard(g, new RectangleF(24f, 84f, 612f, 190f));
            DrawLiveCard(g, new RectangleF(24f, 288f, 612f, 176f));
            DrawFeaturesCard(g, new RectangleF(24f, 478f, 612f, 312f));
        }

        private void DrawCardHeader(Graphics g, RectangleF card, string title, string right, Color? rightColor)
        {
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString(title, _fH2, tb, new PointF(card.X + 18f, card.Y + 11f));
            if (!string.IsNullOrEmpty(right))
            {
                Color c = rightColor.HasValue ? rightColor.Value : Color.FromArgb(228, 71, 85, 105);
                DrawEllipsis(g, right, _fSmall, c, new RectangleF(card.X + 180f, card.Y + 13f, card.Width - 198f, 22f), StringAlignment.Far);
            }
        }

        private void DrawModelCard(Graphics g, RectangleF card)
        {
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            string right = _manual ? "手动指定" : (_model != null ? "自动识别" : "未匹配型号");
            Color rc = _model == null ? Amber : (_manual ? Amber : Green);
            DrawCardHeader(g, card, "型号与设备资料", right, rc);

            if (_model != null)
            {
                DrawEllipsis(g, _model.Name, _fModel, SoftInk, new RectangleF(card.X + 18f, card.Y + 35f, card.Width - 36f, 28f), StringAlignment.Near);

                float chipX = card.X + 18f;
                float chipY = card.Y + 69f;
                SizeF bs = g.MeasureString(_model.Brand, _fSmallB);
                RectangleF brandChip = new RectangleF(chipX, chipY, Math.Max(50f, bs.Width + 18f), 22f);
                DrawChip(g, brandChip, _model.Brand, BrandColor(_model.Brand), Color.FromArgb(36, BrandColor(_model.Brand)), Color.FromArgb(80, BrandColor(_model.Brand)));
                string line2 = "产品 ID " + _model.ProductId + " · 类型 " + _model.Series + " · SPP " + (_model.Spp ? "支持" : "未声明");
                DrawEllipsis(g, line2, _fSmall, SoftInk, new RectangleF(brandChip.Right + 8f, chipY + 1f, card.Right - brandChip.Right - 26f, 20f), StringAlignment.Near);

                string sourceLine = "资料：" + _model.SourceLabel + " · 声明 " + _model.Features.Length + " 项能力";
                DrawEllipsis(g, sourceLine, _fSmall, Muted, new RectangleF(card.X + 18f, card.Y + 98f, card.Width - 36f, 20f), StringAlignment.Near);
                if (!string.IsNullOrEmpty(_model.Uuid))
                {
                    DrawEllipsis(g, "协议 UUID " + _model.Uuid, _fSmall, Muted, new RectangleF(card.X + 18f, card.Y + 119f, card.Width - 36f, 20f), StringAlignment.Near);
                }
            }
            else
            {
                using (SolidBrush b = new SolidBrush(SoftInk))
                {
                    g.DrawString("未在 " + OppoCatalog.TotalCount + " 款型号库中自动匹配到该设备名", _fBody, b, new PointF(card.X + 18f, card.Y + 42f));
                    g.DrawString("可能是系统蓝牙只上报了简称或被改过名；点击下方按钮手动指定型号，", _fSmall, b, new PointF(card.X + 18f, card.Y + 67f));
                    g.DrawString("插件只展示你选定型号的官方能力，不会猜测或伪造控制结果。", _fSmall, b, new PointF(card.X + 18f, card.Y + 87f));
                }
            }

            RectangleF pick = new RectangleF(card.X + 18f, card.Y + 148f, 174f, 30f);
            string pickText = _model == null ? "从型号库选择型号" : "更换 / 选择型号";
            GlassUi.DrawGlassButton(g, pick, pickText, _fButton, _hoverKey == "pick", _pressedKey == "pick", true, false, true);
            _hits["pick"] = pick;

            if (_manual)
            {
                RectangleF auto = new RectangleF(pick.Right + 10f, pick.Y, 136f, 30f);
                GlassUi.DrawGlassButton(g, auto, "恢复自动识别", _fButton, _hoverKey == "auto", _pressedKey == "auto", false, false, true);
                _hits["auto"] = auto;
            }
        }

        private void DrawLiveCard(Graphics g, RectangleF card)
        {
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DeviceState d = _live;
            bool connected = d != null && d.Connected;
            string right = connected ? "已连接 · 实时" : "未连接 · 上次状态";
            DrawCardHeader(g, card, "连接与电量", right, connected ? Green : Muted);

            if (d == null)
            {
                using (SolidBrush b = new SolidBrush(Muted))
                    g.DrawString("正在等待掌外蓝牙状态…", _fBody, b, new PointF(card.X + 18f, card.Y + 52f));
                return;
            }

            using (SolidBrush dot = new SolidBrush(connected ? Green : Color.FromArgb(255, 148, 163, 184)))
                g.FillEllipse(dot, card.X + 20f, card.Y + 45f, 8f, 8f);
            DrawEllipsis(g, (d.Name ?? _deviceName), _fSmall, Muted, new RectangleF(card.X + 34f, card.Y + 38f, card.Width - 52f, 20f), StringAlignment.Near);

            bool hasParts = d.HasParts || d.LeftPercent >= 0 || d.RightPercent >= 0 || d.CasePercent >= 0;
            if (hasParts)
            {
                float colW = (card.Width - 36f) / 3f;
                DrawBatteryColumn(g, card.X + 18f + colW * 0f, card.Y + 64f, colW, "左耳", d.LeftPercent, d.LeftCharging);
                DrawBatteryColumn(g, card.X + 18f + colW * 1f, card.Y + 64f, colW, "右耳", d.RightPercent, d.RightCharging);
                DrawBatteryColumn(g, card.X + 18f + colW * 2f, card.Y + 64f, colW, "充电盒", d.CasePercent, d.CaseCharging);
            }
            else if (d.HasPercent || d.Percent >= 0)
            {
                string val = d.HasPercent ? (d.Percent.ToString() + "%") : "--";
                using (SolidBrush vb = new SolidBrush(SoftInk))
                    g.DrawString(val, _fBig, vb, new PointF(card.X + 18f, card.Y + 58f));
                string note = d.Coarse && !string.IsNullOrEmpty(d.CoarseRange) ? ("粗档位电量 · " + d.CoarseRange) : (d.Charging || d.ChargingInferred ? "充电中" : "系统蓝牙电量");
                using (SolidBrush nb = new SolidBrush(Muted))
                    g.DrawString(note, _fSmall, nb, new PointF(card.X + 132f, card.Y + 78f));
            }
            else
            {
                using (SolidBrush b = new SolidBrush(SoftInk))
                    g.DrawString("系统暂未上报电量", _fBody, b, new PointF(card.X + 18f, card.Y + 60f));
                using (SolidBrush b = new SolidBrush(Muted))
                    g.DrawString("取出耳机播放音频唤醒后通常会出现；部分设备需靠系统蓝牙电量回报。", _fSmall, b, new PointF(card.X + 18f, card.Y + 82f));
            }

            string via = string.IsNullOrEmpty(d.Via) ? "-" : d.Via;
            string src = string.IsNullOrEmpty(d.Source) ? "Windows 蓝牙" : d.Source;
            string upd = d.UpdatedUtc > new DateTime(2020, 1, 1) ? d.UpdatedUtc.ToLocalTime().ToString("HH:mm:ss") : "-";
            DrawEllipsis(g, "通道 " + via + " · 来源 " + src + " · 更新 " + upd, _fSmall, Muted, new RectangleF(card.X + 18f, card.Y + 143f, card.Width - 36f, 20f), StringAlignment.Near);
        }

        private void DrawBatteryColumn(Graphics g, float x, float y, float width, string label, int percent, bool charging)
        {
            using (SolidBrush lb = new SolidBrush(Muted))
                g.DrawString(label + (charging ? " · 充电中" : ""), _fSmall, lb, new PointF(x, y));
            string val = percent >= 0 ? (percent.ToString() + "%") : "--";
            using (SolidBrush vb = new SolidBrush(percent >= 0 ? SoftInk : Muted))
                g.DrawString(val, _fMoney, vb, new PointF(x, y + 19f));
        }

        private void DrawFeaturesCard(Graphics g, RectangleF card)
        {
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawCardHeader(g, card, "型号表声明的能力", _model != null ? (_model.Features.Length + " 项") : "未匹配", _model != null ? AccentDeep : Amber);

            float left = card.X + 18f;
            float right = card.Right - 18f;
            float y = card.Y + 44f;
            if (_model == null)
            {
                using (SolidBrush b = new SolidBrush(Muted))
                    g.DrawString("选定型号后，这里会显示官方型号表声明的进阶能力。", _fBody, b, new RectangleF(left, y, right - left, 60f));
            }
            else if (_model.Features.Length == 0)
            {
                using (SolidBrush b = new SolidBrush(Muted))
                    g.DrawString("该型号在官方型号表中未声明进阶能力，仅使用系统蓝牙连接与电量。", _fBody, b, new RectangleF(left, y, right - left, 60f));
            }
            else
            {
                float x = left;
                for (int i = 0; i < _model.Features.Length; i++)
                {
                    string f = _model.Features[i] ?? "";
                    if (f.Length == 0) continue;
                    SizeF sz = g.MeasureString(f, _fSmallB);
                    float cw = Math.Min(right - left, Math.Max(44f, sz.Width + 18f));
                    if (x + cw > right)
                    {
                        x = left;
                        y += 34f;
                    }
                    if (y > card.Bottom - 108f)
                    {
                        using (SolidBrush more = new SolidBrush(Muted))
                            g.DrawString("…", _fSmallB, more, new PointF(x, y + 5f));
                        break;
                    }
                    RectangleF chip = new RectangleF(x, y, cw, 26f);
                    DrawChip(g, chip, f, Color.FromArgb(255, 30, 64, 110), Color.FromArgb(120, 255, 255, 255), Color.FromArgb(150, 255, 255, 255));
                    x += cw + 7f;
                }
            }

            float sepY = card.Bottom - 94f;
            using (Pen pen = new Pen(Color.FromArgb(42, 71, 85, 105), 1f))
                g.DrawLine(pen, left, sepY, right, sepY);

            string note = "能力来自 OppoPodsManager（GPL-3.0）开源项目整理的官方型号表，仅表示型号具备该能力，实际可用功能取决于固件与手机官方耳机 App。当前插件只展示设备资料和掌外读取到的系统蓝牙电量，不写入耳机控制命令；降噪、音效与固件请在手机官方 App 调整。";
            GlassUi.DrawWrappedNote(g, note, _fSmall, Muted, new RectangleF(left, sepY + 8f, right - left, card.Bottom - sepY - 12f));
        }

        private void DrawPicker(Graphics g)
        {
            GlassUi.DrawGlassPanel(g, new RectangleF(24f, 82f, 612f, 64f), 18f, 172, 132, Color.White, true, 55, 7f);

            // 搜索框外框与放大镜（内部输入控件由子 TextBox 负责）
            using (GraphicsPath sp = GlassUi.Round(SearchRect, 12f))
            using (SolidBrush sb = new SolidBrush(SearchBack))
                g.FillPath(sb, sp);
            using (Pen border = new Pen(Color.FromArgb(120, Accent), 1.2f))
            using (GraphicsPath sp2 = GlassUi.Round(SearchRect, 12f))
                g.DrawPath(border, sp2);
            using (Pen mp = new Pen(Color.FromArgb(230, 71, 85, 105), 1.6f))
            {
                mp.StartCap = LineCap.Round; mp.EndCap = LineCap.Round;
                g.DrawEllipse(mp, SearchRect.X + 12f, SearchRect.Y + 11f, 11f, 11f);
                g.DrawLine(mp, SearchRect.X + 21f, SearchRect.Y + 20f, SearchRect.X + 26f, SearchRect.Y + 25f);
            }

            RectangleF card = ListCard;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);

            if (_results == null || _results.Count == 0)
            {
                using (SolidBrush b = new SolidBrush(Muted))
                {
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("没有匹配的型号\n试试 Enco、Buds、TWS 或具体型号名", _fBody, b, new RectangleF(card.X + 20f, card.Y + 80f, card.Width - 40f, 100f), sf);
                    sf.Dispose();
                }
                return;
            }

            int start = Math.Max(0, Math.Min(_scroll, Math.Max(0, _results.Count - 1)));
            int end = Math.Min(_results.Count, start + VisibleRows);
            RectangleF clipRect = new RectangleF(card.X + 6f, RowsTop - 2f, card.Width - 12f, VisibleRows * RowH + 4f);
            GraphicsState oldState = g.Save();
            g.SetClip(clipRect);
            for (int i = start; i < end; i++)
            {
                OppoModel m = _results[i];
                if (m == null) continue;
                RectangleF row = new RectangleF(card.X + 12f, RowsTop + (i - start) * RowH, card.Width - 30f, RowH - 3f);
                string key = "row:" + m.Name;
                bool hover = _hoverKey == key;
                bool current = _model != null && string.Equals(_model.Name, m.Name, StringComparison.OrdinalIgnoreCase);
                if (current || hover)
                {
                    using (GraphicsPath rp = GlassUi.Round(row, 11f))
                    using (SolidBrush rb = new SolidBrush(current ? Color.FromArgb(66, Accent) : Color.FromArgb(95, 255, 255, 255)))
                        g.FillPath(rb, rp);
                    if (current)
                    {
                        using (GraphicsPath rp2 = GlassUi.Round(row, 11f))
                        using (Pen op = new Pen(Color.FromArgb(130, Accent), 1.2f))
                            g.DrawPath(op, rp2);
                    }
                }

                DrawEllipsis(g, m.Name, _fH3, SoftInk, new RectangleF(row.X + 12f, row.Y + 5f, row.Width - 122f, 20f), StringAlignment.Near);
                Color bc = BrandColor(m.Brand);
                DrawEllipsis(g, m.Brand + (current ? " · 当前" : ""), _fSmallB, bc, new RectangleF(row.Right - 108f, row.Y + 6f, 98f, 20f), StringAlignment.Far);

                string sub = "ID " + m.ProductId + " · " + m.FeatureSummary;
                DrawEllipsis(g, sub, _fSmall, Muted, new RectangleF(row.X + 12f, row.Y + 24f, row.Width - 24f, 18f), StringAlignment.Near);
                using (Pen div = new Pen(Color.FromArgb(32, 71, 85, 105), 1f))
                    g.DrawLine(div, row.X + 8f, row.Bottom, row.Right - 6f, row.Bottom);

                _hits[key] = row;
                _rowTargets[key] = m;
            }
            g.Restore(oldState);

            // 滚动条
            if (_results.Count > VisibleRows)
            {
                float trackX = card.Right - 14f;
                float trackY = RowsTop;
                float trackH = VisibleRows * RowH - 4f;
                using (GraphicsPath tp = GlassUi.Round(new RectangleF(trackX, trackY, 4f, trackH), 2f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(46, 71, 85, 105)))
                    g.FillPath(tb, tp);
                float thumbH = Math.Max(36f, trackH * VisibleRows / (float)_results.Count);
                int max = Math.Max(1, _results.Count - VisibleRows);
                float thumbY = trackY + (trackH - thumbH) * (start / (float)max);
                using (GraphicsPath tp2 = GlassUi.Round(new RectangleF(trackX, thumbY, 4f, thumbH), 2f))
                using (SolidBrush tb2 = new SolidBrush(Color.FromArgb(150, Accent)))
                    g.FillPath(tb2, tp2);
            }

            string count = "显示 " + (start + 1) + "–" + end + " / 共 " + _results.Count + " 款";
            DrawEllipsis(g, "点击型号应用到当前设备", _fSmall, Muted, new RectangleF(card.X + 18f, card.Bottom - 31f, 260f, 20f), StringAlignment.Near);
            DrawEllipsis(g, count, _fSmall, Muted, new RectangleF(card.Right - 218f, card.Bottom - 31f, 200f, 20f), StringAlignment.Far);
        }

        private void DrawChip(Graphics g, RectangleF rect, string text, Color fg, Color bg, Color border)
        {
            using (GraphicsPath p = GlassUi.Round(rect, rect.Height / 2f))
            using (SolidBrush b = new SolidBrush(bg))
                g.FillPath(b, p);
            using (GraphicsPath p2 = GlassUi.Round(rect, rect.Height / 2f))
            using (Pen pen = new Pen(border, 1f))
                g.DrawPath(pen, p2);
            using (SolidBrush tb = new SolidBrush(fg))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text, _fSmallB, tb, rect, sf);
            }
        }

        private void DrawEllipsis(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align)
        {
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = align;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text ?? "", font, b, rect, sf);
            }
        }
    }
}