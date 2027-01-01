using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// 掌外「网络测速」窗口（液态玻璃风格，自绘）：
    /// 参考华为电脑管家测速页（仪表盘 + 当前网络/节点 + 延迟/抖动/丢包/下载/上传）
    /// 与 SpeedTestWorld 仪表盘（四指标评级、独立下载/上传走势、传输时间估算、测速指南），
    /// 接入信通院官方节点（优先）与测速网多节点（官方不可用时自动切换），自动优选最优节点，接口加密并校验证书。
    /// </summary>
    public sealed class NetSpeedForm : Form
    {
        private const float W = 840f;
        private const float H = 708f;

        private struct CurvePoint
        {
            public double T;
            public double Mbps;
            public CurvePoint(double t, double mbps) { T = t; Mbps = mbps; }
        }

        private readonly System.Windows.Forms.Timer _animTimer;
        private readonly DateTime _swStart = DateTime.UtcNow;
        private float _animClock;
        private Bitmap _wall;

        // 整像素字号（GraphicsUnit.Pixel）让 ClearType 字形网格更稳定；信息密集的卡片仍保持紧凑行高
        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 19f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _fH2 = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fMetric = new Font("Microsoft YaHei UI", 19f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fMetricSmall = new Font("Microsoft YaHei UI", 17f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fUnit = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fGauge = new Font("Microsoft YaHei UI", 28f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fEstimate = new Font("Microsoft YaHei UI", 21f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fBody = new Font("Microsoft YaHei UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _fSmallB = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fTiny = new Font("Microsoft YaHei UI", 10f, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _fTinyB = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fGuideTitle = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fBadge = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold, GraphicsUnit.Pixel);

        private NetworkSpeedTestEngine _engine;
        private volatile bool _stopRequested;
        private bool _running;
        private bool _done;
        private SpeedTestSnapshot _snap = new SpeedTestSnapshot();
        private SpeedTestResult _result;
        private string _error = "";
        private string _idleStatus = "";
        private string _networkName = "";
        private readonly Stopwatch _phaseSw = new Stopwatch();
        private readonly List<CurvePoint> _downPts = new List<CurvePoint>();
        private readonly List<CurvePoint> _upPts = new List<CurvePoint>();
        private bool _copied;
        private readonly Stopwatch _copiedSw = new Stopwatch();
        private string _hoverKey = "";
        private string _pressedKey = "";
        private bool _dragging;
        private Point _dragOffset;

        // 测速节点选择（信通院官方优先 + 测速网多节点备选，默认自动优选，可切换候选节点）
        private CaictNodePreference _pref = new CaictNodePreference();
        private CaictNodeSelection _lastSelection;
        private bool _pickerOpen;
        private bool _pickerLoading;
        private string _pickerError = "";
        private int _pickerGen;
        private CaictNodeSelection _pickerSelection;
        private bool _guideOpen;

        // v1.0.10：测速历史（本地 AES-256 加密，最多 200 条，含汇总结果与速度曲线）
        private const int HistoryPageSize = 6;
        private bool _historyOpen;
        private List<SpeedTestRecord> _history = new List<SpeedTestRecord>();
        private int _historySelected = -1;
        private int _historyPage;
        private int _historyCount;
        private bool _historyCopied;
        private readonly Stopwatch _historyCopiedSw = new Stopwatch();

        // v1.0.11：IPv4/IPv6 双栈检测、连接质量评分、延迟对比、常用服务时延与游戏 / 视频 / 直播 / 网页低时延（参考便民查询网 + 花瓣测速的信息维度）
        private bool _pageDiag;
        private bool _pageLow;
        private NetworkDiagnosticsRunner _diagRunner;
        private volatile bool _diagRunning;
        private volatile bool _diagStopRequested;
        private int _diagGen;
        private DualStackReport _diagReport;
        private string _diagStatus = "";
        private string _diagError = "";
        private bool _diagCopied;
        private readonly Stopwatch _diagCopiedSw = new Stopwatch();
        private static readonly Color V4Color = Color.FromArgb(255, 37, 110, 235);
        private static readonly Color V6Color = Color.FromArgb(255, 22, 163, 74);

        private static Color Ink { get { return GlassUi.Ink; } }
        private static Color Muted { get { return Color.FromArgb(255, 71, 85, 105); } }
        private static Color SoftInk { get { return Color.FromArgb(255, 30, 41, 59); } }
        private static Color Accent { get { return GlassUi.Current.Primary; } }
        private static Color AccentDeep { get { return GlassUi.Current.PrimaryDeep; } }
        private static Color DownBlue { get { return Color.FromArgb(255, 37, 110, 235); } }
        private static Color DownAmber { get { return Color.FromArgb(255, 217, 119, 6); } }
        private static Color DownRed { get { return Color.FromArgb(255, 220, 38, 38); } }
        private static Color UpColor { get { return Color.FromArgb(255, 13, 148, 136); } }
        private static Color LatColor { get { return Color.FromArgb(255, 79, 70, 229); } }
        private static Color JitColor { get { return Color.FromArgb(255, 139, 92, 246); } }

        /// <summary>
        /// 下载展示色：常态使用蓝色（避免红色造成“异常/告警”的误读）；
        /// 仅在没有网速、测速失败或下载评级为“较差”（&lt; 15 Mbps）时使用红色；
        /// 15–50 Mbps（一般）使用琥珀色提示。
        /// </summary>
        private Color DownloadColor()
        {
            if (_error.Length > 0 || _snap.Phase == "error") return DownRed;
            string net = _networkName ?? "";
            if (net.IndexOf("无网络", StringComparison.Ordinal) >= 0 || net.IndexOf("未连接", StringComparison.Ordinal) >= 0) return DownRed;
            if (_done && _result != null)
            {
                double d = _result.DownloadMbps;
                if (d <= 0.0001 || d < 15) return DownRed;
                if (d < 50) return DownAmber;
                return DownBlue;
            }
            if (_running)
            {
                if (_snap.Phase == "download")
                {
                    double d = _snap.DownloadMbps;
                    if (d <= 0.0001)
                        return (_phaseSw.IsRunning && _phaseSw.Elapsed.TotalSeconds > 2.5) ? DownRed : DownBlue;
                    if (_phaseSw.IsRunning && _phaseSw.Elapsed.TotalSeconds > 1.5)
                    {
                        if (d < 15) return DownRed;
                        if (d < 50) return DownAmber;
                    }
                    return DownBlue;
                }
                if (_snap.Phase == "upload")
                {
                    double d = _snap.DownloadMbps;
                    if (d <= 0.0001 || d < 15) return DownRed;
                    if (d < 50) return DownAmber;
                    return DownBlue;
                }
            }
            return DownBlue;
        }

        private Color DownloadGradeColor()
        {
            if (_result == null) return Color.FromArgb(255, 21, 128, 61);
            double d = _result.DownloadMbps;
            if (d <= 0.0001 || d < 15) return DownRed;
            if (d < 50) return DownAmber;
            return Color.FromArgb(255, 21, 128, 61);
        }

        private RectangleF TopCard { get { return new RectangleF(24f, 68f, W - 48f, 176f); } }
        private RectangleF CloseRect { get { return new RectangleF(W - 58f, 15f, 36f, 36f); } }
        private RectangleF SpeedTabRect { get { return new RectangleF(W - 58f - 12f - 264f, 21f, 82f, 30f); } }
        private RectangleF DiagTabRect { get { return new RectangleF(SpeedTabRect.Right + 6f, 21f, 86f, 30f); } }
        private RectangleF LowTabRect { get { return new RectangleF(DiagTabRect.Right + 6f, 21f, 84f, 30f); } }
        private RectangleF DiagStartRect { get { return new RectangleF(W - 24f - 132f, H - 56f, 132f, 38f); } }
        private RectangleF DiagCopyRect { get { return new RectangleF(DiagStartRect.X - 8f - 108f, H - 55f, 108f, 36f); } }
        private RectangleF StartRect { get { return new RectangleF(W - 24f - 152f, H - 56f, 152f, 38f); } }
        private RectangleF HistoryButtonRect { get { return new RectangleF(GuideRect.X - 8f - 96f, H - 52f, 96f, 30f); } }
        private RectangleF CopyRect { get { return new RectangleF(HistoryButtonRect.X - 8f - 106f, H - 55f, 106f, 36f); } }
        private RectangleF GuideRect { get { return new RectangleF(W - 24f - 152f - 12f - 86f, H - 52f, 86f, 30f); } }
        private RectangleF NodeButtonRect { get { return new RectangleF(TopCard.Right - 18f - 88f, TopCard.Y + 12f, 88f, 26f); } }
        private RectangleF PickerPanelRect { get { return new RectangleF((W - 600f) / 2f, 64f, 600f, 556f); } }
        private RectangleF PickerCloseRect { get { RectangleF p = PickerPanelRect; return new RectangleF(p.Right - 46f, p.Y + 12f, 32f, 32f); } }
        private RectangleF GuidePanelRect { get { return new RectangleF((W - 600f) / 2f, 34f, 600f, 640f); } }
        private RectangleF GuideCloseRect { get { RectangleF p = GuidePanelRect; return new RectangleF(p.Right - 46f, p.Y + 12f, 32f, 32f); } }

        private RectangleF HistoryPanelRect { get { return new RectangleF(40f, 42f, W - 80f, 592f); } }
        private RectangleF HistoryCloseRect { get { RectangleF p = HistoryPanelRect; return new RectangleF(p.Right - 46f, p.Y + 12f, 32f, 32f); } }
        private RectangleF HistoryDetailRect { get { RectangleF p = HistoryPanelRect; return new RectangleF(p.X + 14f + 306f + 12f, p.Y + 138f, p.Width - 14f - 306f - 12f - 14f, 430f); } }
        private RectangleF HistoryStatRect(int i) { RectangleF p = HistoryPanelRect; float w = (p.Width - 28f - 27f) / 4f; return new RectangleF(p.X + 14f + i * (w + 9f), p.Y + 62f, w, 64f); }
        private RectangleF HistoryRowRect(int row) { RectangleF p = HistoryPanelRect; return new RectangleF(p.X + 14f, p.Y + 164f + row * 63f, 306f, 58f); }
        private RectangleF HistoryPrevRect { get { RectangleF p = HistoryPanelRect; return new RectangleF(p.X + 14f, p.Y + 542f, 58f, 24f); } }
        private RectangleF HistoryNextRect { get { RectangleF p = HistoryPanelRect; return new RectangleF(p.X + 14f + 306f - 58f, p.Y + 542f, 58f, 24f); } }
        private RectangleF HistoryCopyRect { get { RectangleF r = HistoryDetailRect; return new RectangleF(r.Right - 16f - 96f, r.Bottom - 16f - 28f, 96f, 28f); } }

        private RectangleF PickerRowRect(int index)
        {
            RectangleF p = PickerPanelRect;
            float top = p.Y + 64f;
            if (index <= 0) return new RectangleF(p.X + 14f, top, p.Width - 28f, 40f);
            return new RectangleF(p.X + 14f, top + index * 44f, p.Width - 28f, 40f);
        }

        private int PickerRowAt(PointF pt)
        {
            if (_pickerLoading) return -1;
            if (PickerRowRect(0).Contains(pt)) return 0;
            int cnt = _pickerSelection != null && _pickerSelection.Candidates != null ? Math.Min(8, _pickerSelection.Candidates.Count) : 0;
            for (int i = 0; i < cnt; i++)
            {
                if (PickerRowRect(i + 1).Contains(pt)) return i + 1;
            }
            return -1;
        }

        public NetSpeedForm()
        {
            Text = "网络测速 - 掌外";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = true;
            TopMost = false;
            KeyPreview = true;
            BackColor = Color.FromArgb(238, 246, 255);
            DoubleBuffered = true;
            ClientSize = new Size((int)W, (int)H);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { Icon = IconPainter.CreateAppIcon(); } catch { }
            try { _wall = GlassUi.LoadBackdropBlur(96, 92); } catch { _wall = null; }
            try { _pref = CaictNodeCatalog.LoadPreference(); } catch { _pref = new CaictNodePreference(); }
            try { _networkName = NetworkInfo.GetActiveNetworkName(); } catch { _networkName = "当前网络"; }
            try { _historyCount = SpeedTestHistory.Count(); } catch { _historyCount = 0; }

            _animTimer = new System.Windows.Forms.Timer();
            _animTimer.Interval = 100;
            _animTimer.Tick += delegate
            {
                _animClock = (float)(DateTime.UtcNow - _swStart).TotalSeconds;
                bool dirty = false;
                if (_copied && _copiedSw.ElapsedMilliseconds > 2200) { _copied = false; _copiedSw.Reset(); dirty = true; }
                if (_historyCopied && _historyCopiedSw.ElapsedMilliseconds > 1800) { _historyCopied = false; _historyCopiedSw.Reset(); dirty = true; }
                if (_diagCopied && _diagCopiedSw.ElapsedMilliseconds > 1800) { _diagCopied = false; _diagCopiedSw.Reset(); dirty = true; }
                if (_running || _diagRunning || dirty) Invalidate();
            };
            _animTimer.Start();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try
            {
                Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
                int x = wa.Left + Math.Max(0, (wa.Width - Width) / 2);
                int y = wa.Top + Math.Max(0, (wa.Height - Height) / 2);
                Location = new Point(x, y);
            }
            catch { }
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

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _pickerGen++;
            _diagGen++;
            _diagStopRequested = true;
            try { if (_diagRunner != null) _diagRunner.Cancel(); } catch { }
            try { if (_engine != null) _engine.Cancel(); } catch { }
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            try { if (_wall != null) { _wall.Dispose(); _wall = null; } } catch { }
            _fTitle.Dispose(); _fSub.Dispose(); _fH2.Dispose(); _fMetric.Dispose(); _fMetricSmall.Dispose();
            _fUnit.Dispose(); _fGauge.Dispose(); _fEstimate.Dispose(); _fBody.Dispose(); _fSmall.Dispose();
            _fSmallB.Dispose(); _fTiny.Dispose(); _fTinyB.Dispose(); _fButton.Dispose(); _fGuideTitle.Dispose(); _fBadge.Dispose();
            base.OnFormClosed(e);
        }

        private int HistoryPageCount()
        {
            return Math.Max(1, (_history.Count + HistoryPageSize - 1) / HistoryPageSize);
        }

        private int HistoryRowAt(PointF pt)
        {
            int start = _historyPage * HistoryPageSize;
            for (int i = 0; i < HistoryPageSize; i++)
            {
                int abs = start + i;
                if (abs >= _history.Count) break;
                if (HistoryRowRect(i).Contains(pt)) return abs;
            }
            return -1;
        }

        private string HitAt(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            if (_historyOpen)
            {
                if (HistoryCloseRect.Contains(pt)) return "histclose";
                if (_historySelected >= 0 && _historySelected < _history.Count && HistoryCopyRect.Contains(pt)) return "histcopy";
                if (HistoryPrevRect.Contains(pt) && _historyPage > 0) return "histprev";
                if (HistoryNextRect.Contains(pt) && _historyPage + 1 < HistoryPageCount()) return "histnext";
                int rowAbs = HistoryRowAt(pt);
                if (rowAbs >= 0) return "hist:" + rowAbs;
                return "";
            }
            if (_guideOpen)
            {
                if (GuideCloseRect.Contains(pt) || !GuidePanelRect.Contains(pt)) return "guideclose";
                return "";
            }
            if (_pickerOpen)
            {
                if (PickerCloseRect.Contains(pt)) return "pickerclose";
                int row = PickerRowAt(pt);
                return row >= 0 ? "pick:" + row : "";
            }
            if (CloseRect.Contains(pt)) return "close";
            if (SpeedTabRect.Contains(pt)) return "tab:0";
            if (DiagTabRect.Contains(pt)) return "tab:1";
            if (LowTabRect.Contains(pt)) return "tab:2";
            if (_pageDiag || _pageLow)
            {
                if (DiagStartRect.Contains(pt)) return "diagstart";
                if (DiagCopyRect.Contains(pt) && _diagReport != null && _diagReport.Done) return "diagcopy";
                return "";
            }
            if (CopyRect.Contains(pt) && _done && _result != null) return "copy";
            if (StartRect.Contains(pt)) return "start";
            if (HistoryButtonRect.Contains(pt)) return "histbtn";
            if (GuideRect.Contains(pt)) return "guide";
            if (!_running && NodeButtonRect.Contains(pt)) return "nodebtn";
            return "";
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            PointF pt = new PointF(e.X, e.Y);
            if (_historyOpen)
            {
                if (!HistoryPanelRect.Contains(pt) || HistoryCloseRect.Contains(pt)) { CloseHistory(); return; }
                string hk = HitAt(e.Location);
                if (hk.Length > 0) { _pressedKey = hk; Invalidate(); }
                return;
            }
            if (_guideOpen)
            {
                if (!GuidePanelRect.Contains(pt) || GuideCloseRect.Contains(pt)) CloseGuide();
                return;
            }
            if (_pickerOpen && !PickerPanelRect.Contains(pt) && !PickerCloseRect.Contains(pt))
            {
                CloseNodePicker();
                return;
            }
            string k = HitAt(e.Location);
            if (!_pickerOpen && !_guideOpen && k.Length == 0 && e.Y <= 64f)
            {
                _dragging = true;
                Point sp = Cursor.Position;
                _dragOffset = new Point(sp.X - Location.X, sp.Y - Location.Y);
                Capture = true;
                return;
            }
            if (k.Length > 0) { _pressedKey = k; Invalidate(); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_historyOpen)
            {
                if (e.Delta > 0) ChangeHistoryPage(-1);
                else if (e.Delta < 0) ChangeHistoryPage(1);
                return;
            }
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
            string k = HitAt(e.Location);
            if (k != _hoverKey) { _hoverKey = k; Invalidate(); }
            Cursor = k.Length > 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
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

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_historyOpen)
            {
                if (e.KeyCode == Keys.Escape) { e.Handled = true; CloseHistory(); }
                else if (e.KeyCode == Keys.Up) { e.Handled = true; MoveHistorySelection(-1); }
                else if (e.KeyCode == Keys.Down) { e.Handled = true; MoveHistorySelection(1); }
                else if (e.KeyCode == Keys.PageUp) { e.Handled = true; ChangeHistoryPage(-1); }
                else if (e.KeyCode == Keys.PageDown) { e.Handled = true; ChangeHistoryPage(1); }
                else if (e.KeyCode == Keys.Enter) { e.Handled = true; }
                return;
            }
            if (_guideOpen)
            {
                if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) { e.Handled = true; CloseGuide(); }
                return;
            }
            if (_pickerOpen)
            {
                if (e.KeyCode == Keys.Escape) { e.Handled = true; CloseNodePicker(); }
                else if (e.KeyCode == Keys.Enter) { e.Handled = true; }
                return;
            }
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
            else if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                HandleHit(_pageDiag || _pageLow ? "diagstart" : "start");
            }
        }

        private void HandleHit(string key)
        {
            if (key == "tab:0") { SwitchPageTo(0); return; }
            if (key == "tab:1") { SwitchPageTo(1); return; }
            if (key == "tab:2") { SwitchPageTo(2); return; }
            if (key == "diagstart") { if (_diagRunning) StopDiagCheck(); else StartDiagCheck(); return; }
            if (key == "diagcopy") { CopyDiagReport(); return; }
            if (key == "histbtn") { OpenHistory(); return; }
            if (key == "histclose") { CloseHistory(); return; }
            if (key == "histcopy") { CopyHistoryRecord(); return; }
            if (key == "histprev") { ChangeHistoryPage(-1); return; }
            if (key == "histnext") { ChangeHistoryPage(1); return; }
            if (key.StartsWith("hist:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(key.Substring(5), out idx) && idx >= 0 && idx < _history.Count)
                {
                    _historySelected = idx;
                    _historyCopied = false;
                    Invalidate();
                }
                return;
            }
            if (key == "guideclose") { CloseGuide(); return; }
            if (key == "guide") { OpenGuide(); return; }
            if (key == "pickerclose") { CloseNodePicker(); return; }
            if (key.StartsWith("pick:", StringComparison.Ordinal))
            {
                int row;
                if (int.TryParse(key.Substring(5), out row)) SelectPickerRow(row);
                return;
            }
            if (key == "nodebtn") { OpenNodePicker(); return; }
            if (key == "close") { Close(); return; }
            if (key == "start") { if (_running) StopTest(); else StartTest(); return; }
            if (key == "copy") CopyResult();
        }

        private void OpenGuide()
        {
            _guideOpen = true;
            _hoverKey = "";
            _pressedKey = "";
            Invalidate();
        }

        private void CloseGuide()
        {
            _guideOpen = false;
            _hoverKey = "";
            _pressedKey = "";
            Invalidate();
        }

        // ------------------------------------------------------------------ 测速历史面板

        private void OpenHistory()
        {
            _history = SpeedTestHistory.LoadAll();
            _historyCount = _history.Count;
            _historyPage = 0;
            _historySelected = _history.Count > 0 ? 0 : -1;
            _historyCopied = false;
            _historyOpen = true;
            _guideOpen = false;
            _pickerOpen = false;
            _hoverKey = "";
            _pressedKey = "";
            Invalidate();
        }

        private void CloseHistory()
        {
            _historyOpen = false;
            _historyCopied = false;
            _hoverKey = "";
            _pressedKey = "";
            Invalidate();
        }

        private void ChangeHistoryPage(int delta)
        {
            if (_history.Count == 0) return;
            int np = Math.Max(0, Math.Min(HistoryPageCount() - 1, _historyPage + delta));
            if (np == _historyPage) return;
            _historyPage = np;
            _historySelected = Math.Min(_history.Count - 1, np * HistoryPageSize);
            _historyCopied = false;
            _hoverKey = "";
            _pressedKey = "";
            Invalidate();
        }

        private void MoveHistorySelection(int delta)
        {
            if (_history.Count == 0) return;
            int ns = Math.Max(0, Math.Min(_history.Count - 1, _historySelected + delta));
            if (ns == _historySelected) return;
            _historySelected = ns;
            _historyPage = ns / HistoryPageSize;
            _historyCopied = false;
            Invalidate();
        }

        private void CopyHistoryRecord()
        {
            if (_historySelected < 0 || _historySelected >= _history.Count) return;
            try
            {
                SpeedTestRecord r = _history[_historySelected];
                string up = r.UploadFailed ? "不可用（" + r.UploadNote + "）" : r.UploadMbps.ToString("0.00") + " Mbps";
                string text = "掌外网络测速历史记录\r\n"
                    + "时间：" + r.FullTimeText + "\r\n"
                    + "网络：" + (string.IsNullOrEmpty(r.NetworkName) ? "当前网络" : r.NetworkName) + "\r\n"
                    + "测速节点：" + r.Server + (r.NodeIp.Length > 0 ? "（" + r.NodeIp + ":" + r.NodePort + "）" : "") + (r.NodeAuto ? " · 自动优选" : " · 手动指定") + "\r\n"
                    + "下载速度：" + r.DownloadMbps.ToString("0.00") + " Mbps\r\n"
                    + "上传速度：" + up + "\r\n"
                    + "延迟：" + r.PingMs.ToString("0.0") + " ms（HTTP 首包，最小 " + r.MinPingMs.ToString("0.0") + " / 最大 " + r.MaxPingMs.ToString("0.0") + "）\r\n"
                    + "抖动：" + r.JitterMs.ToString("0.0") + " ms · 丢包率 " + r.LossPercent.ToString("0.0") + "%\r\n"
                    + "评级：" + r.Grade + "\r\n"
                    + "建议：" + r.Advice + "\r\n"
                    + "分析：" + SpeedTestHistory.Analyze(r, _history).Headline;
                Clipboard.SetText(text);
                _historyCopied = true;
                _historyCopiedSw.Restart();
                Invalidate();
            }
            catch { }
        }

        private static List<double[]> ToCurveArrays(List<CurvePoint> pts)
        {
            List<double[]> list = new List<double[]>();
            if (pts == null) return list;
            for (int i = 0; i < pts.Count; i++)
                list.Add(new double[] { Math.Round(pts[i].T, 2), Math.Round(pts[i].Mbps, 2) });
            return list;
        }

        // ------------------------------------------------------------------ 测速节点选择面板

        private void OpenNodePicker()
        {
            if (_running) return;
            _pickerOpen = true;
            _pickerError = "";
            _hoverKey = "";
            _pressedKey = "";
            if (_lastSelection != null && _lastSelection.Candidates != null && _lastSelection.Candidates.Count > 0
                && (DateTime.Now - _lastSelection.ProbedAt).TotalMinutes < 5)
            {
                _pickerSelection = _lastSelection;
                _pickerLoading = false;
                Invalidate();
                return;
            }
            _pickerSelection = null;
            _pickerLoading = true;
            Invalidate();
            StartPickerProbe();
        }

        private void CloseNodePicker()
        {
            _pickerOpen = false;
            _pickerLoading = false;
            _pickerError = "";
            _hoverKey = "";
            _pressedKey = "";
            _pickerGen++;
            Invalidate();
        }

        private void StartPickerProbe()
        {
            int gen = ++_pickerGen;
            ThreadPool.QueueUserWorkItem(delegate
            {
                CaictNodeSelection sel = null;
                string err = "";
                try { sel = CaictNodeCatalog.ResolveAndProbe(new CaictNodePreference(), null, delegate() { return false; }); }
                catch (Exception ex) { err = ex.Message; }
                if (sel == null || sel.Candidates == null || sel.Candidates.Count == 0)
                {
                    try
                    {
                        sel = SpeedTestCnCatalog.ResolveAndProbe(null, delegate() { return false; });
                        err = "";
                    }
                    catch (Exception ex2)
                    {
                        err = (err.Length > 0 ? err + "；" : "") + "测速网：" + ex2.Message;
                    }
                }
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (gen != _pickerGen) return;
                        _pickerLoading = false;
                        if (sel != null && sel.Candidates != null && sel.Candidates.Count > 0)
                        {
                            _pickerSelection = sel;
                            _lastSelection = sel;
                            _pickerError = "";
                        }
                        else
                        {
                            _pickerError = err.Length > 0 ? err : "节点探测失败，请检查网络后重试";
                        }
                        Invalidate();
                    });
                }
                catch { }
            });
        }

        private void ResetResultForNewNode()
        {
            if (_running) return;
            _done = false;
            _result = null;
            _error = "";
            _idleStatus = "";
            _snap = new SpeedTestSnapshot();
            _downPts.Clear();
            _upPts.Clear();
        }

        private void SelectPickerRow(int row)
        {
            if (row == 0)
            {
                _pref = new CaictNodePreference();
                TrySavePreference();
                ResetResultForNewNode();
                CloseNodePicker();
                return;
            }
            if (_pickerSelection == null || _pickerSelection.Candidates == null) return;
            int idx = row - 1;
            if (idx < 0 || idx >= _pickerSelection.Candidates.Count) return;
            CaictNode node = _pickerSelection.Candidates[idx];
            CaictNodePreference p = new CaictNodePreference();
            p.Mode = "manual";
            p.Host = node.Host;
            p.Port = node.Port;
            p.Name = node.DisplayName;
            p.Province = node.Province;
            p.City = node.City;
            p.Oper = node.Oper;
            p.Provider = node.IsSpeedTestCn ? SpeedTestCnCatalog.ProviderKey : "caict";
            p.PingUrl = node.PingUrl ?? "";
            p.DownloadUrl = node.DownloadUrl ?? "";
            p.UploadUrl = node.UploadUrl ?? "";
            _pref = p;
            TrySavePreference();
            ResetResultForNewNode();
            CloseNodePicker();
        }

        private void TrySavePreference()
        {
            try { CaictNodeCatalog.SavePreference(_pref); } catch { }
        }

        private string CurrentNodeSummary()
        {
            if (_running)
            {
                if (_snap != null && !string.IsNullOrEmpty(_snap.NodeName))
                    return _snap.NodeName + (string.IsNullOrEmpty(_snap.NodeLocation) ? "" : " · " + _snap.NodeLocation);
                if (_snap != null && _snap.Phase == "selecting") return "正在按本机线路优选测速节点…";
            }
            if (_pref != null && _pref.IsManual)
            {
                CaictNode n = _pref.ToNode();
                return n.DisplayName + (n.RegionText.Length > 0 ? " · " + n.RegionText : "") + "（手动指定）";
            }
            if (!_running && _done && _result != null && !string.IsNullOrEmpty(_result.NodeName))
                return _result.NodeName + (string.IsNullOrEmpty(_result.NodeLocation) ? "" : " · " + _result.NodeLocation);
            if (_lastSelection != null && _lastSelection.Best != null)
                return _lastSelection.Best.DisplayName + (_lastSelection.Best.RegionText.Length > 0 ? " · " + _lastSelection.Best.RegionText : "");
            return "自动选择（信通院官方优先 + 测速网多节点）";
        }

        private void StartTest()
        {
            if (_running) return;
            _engine = new NetworkSpeedTestEngine();
            NetworkSpeedTestEngine engine = _engine;
            _stopRequested = false;
            _running = true;
            _done = false;
            _result = null;
            _error = "";
            _idleStatus = "";
            _copied = false;
            _snap = new SpeedTestSnapshot();
            _snap.NetworkName = _networkName;
            _downPts.Clear();
            _upPts.Clear();
            _phaseSw.Reset();
            Invalidate();
            CaictNodePreference runPref = new CaictNodePreference();
            try { runPref = CaictNodeCatalog.LoadPreference(); } catch { }
            _pref = runPref;
            ThreadPool.QueueUserWorkItem(delegate
            {
                SpeedTestResult result = null;
                string err = "";
                bool cancelled = false;
                try
                {
                    result = engine.Run(runPref, runPref.IsManual ? null : _lastSelection, delegate(SpeedTestSnapshot s)
                    {
                        if (IsDisposed || !IsHandleCreated) return;
                        try
                        {
                            if (!ReferenceEquals(_engine, engine)) return;
                            BeginInvoke((Action)delegate { ApplySnapshot(engine, s); });
                        }
                        catch { }
                    });
                }
                catch (Exception ex) { err = ex.Message; }
                cancelled = _stopRequested || result == null && err.Length == 0;
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((Action)delegate
                    {
                        if (!ReferenceEquals(_engine, engine)) return;
                        _running = false;
                        if (cancelled)
                        {
                            _idleStatus = "已停止测速";
                            _done = false;
                            _snap = new SpeedTestSnapshot();
                            _snap.Status = _idleStatus;
                            Invalidate();
                            return;
                        }
                        if (err.Length > 0 || result == null)
                        {
                            _done = false;
                            _error = err.Length > 0 ? err : "测速失败，请稍后重试";
                            _snap.Phase = "error";
                            _snap.Status = _error;
                            Invalidate();
                            return;
                        }
                        _result = result;
                        _done = true;
                        if (!string.IsNullOrEmpty(result.NetworkName)) _networkName = result.NetworkName;
                        if (result.NodeAuto && engine.LastSelection != null && engine.LastSelection.Candidates != null && engine.LastSelection.Candidates.Count > 0)
                            _lastSelection = engine.LastSelection;
                        _snap.Phase = "done";
                        _snap.Status = "测速完成";
                        _snap.Progress = 100;
                        _snap.DownloadMbps = result.DownloadMbps;
                        _snap.UploadMbps = result.UploadMbps;
                        _snap.PingMs = result.PingMs;
                        _snap.JitterMs = result.JitterMs;
                        _snap.NetworkName = _networkName;
                        try
                        {
                            SpeedTestHistory.Add(result, ToCurveArrays(_downPts), ToCurveArrays(_upPts));
                            _historyCount = SpeedTestHistory.Count();
                        }
                        catch { }
                        Invalidate();
                    });
                }
                catch { }
            });
        }

        private void StopTest()
        {
            if (!_running) return;
            _stopRequested = true;
            try { if (_engine != null) _engine.Cancel(); } catch { }
            _idleStatus = "正在停止测速…";
            Invalidate();
        }

        private void ApplySnapshot(NetworkSpeedTestEngine engine, SpeedTestSnapshot s)
        {
            if (!ReferenceEquals(_engine, engine) || s == null) return;
            string oldPhase = _snap != null ? _snap.Phase : "";
            if (s.Phase != oldPhase)
            {
                _phaseSw.Restart();
                if (s.Phase == "download") { _downPts.Clear(); _upPts.Clear(); }
                else if (s.Phase == "upload") { _upPts.Clear(); }
            }
            if ((s.Phase == "download" || s.Phase == "upload") && _phaseSw.IsRunning)
            {
                CurvePoint cp = new CurvePoint(_phaseSw.Elapsed.TotalSeconds, s.CurrentMbps);
                if (s.Phase == "download") _downPts.Add(cp);
                else _upPts.Add(cp);
            }
            if (!string.IsNullOrEmpty(s.NetworkName)) _networkName = s.NetworkName;
            _snap = s;
            Invalidate();
        }

        private void CopyResult()
        {
            if (_result == null) return;
            try
            {
                SpeedTestResult r = _result;
                string up = r.UploadFailed ? "不可用（" + r.UploadNote + "）" : r.UploadMbps.ToString("0.00") + " Mbps";
                string text = "掌外网络测速结果\r\n"
                    + "网络：" + (string.IsNullOrEmpty(r.NetworkName) ? _networkName : r.NetworkName) + "\r\n"
                    + "测速节点：" + r.Server + (r.NodeIp.Length > 0 ? "（" + r.NodeIp + ":" + r.NodePort + "）" : "") + (r.NodeAuto ? " · 自动优选" : " · 手动指定") + "\r\n"
                    + "下载速度：" + r.DownloadMbps.ToString("0.00") + " Mbps\r\n"
                    + "上传速度：" + up + "\r\n"
                    + "延迟：" + r.PingMs.ToString("0.0") + " ms（HTTP 首包，最小 " + r.MinPingMs.ToString("0.0") + " / 最大 " + r.MaxPingMs.ToString("0.0") + "）\r\n"
                    + "抖动：" + r.JitterMs.ToString("0.0") + " ms · 丢包率 " + r.LossPercent.ToString("0.0") + "%\r\n"
                    + "评级：" + r.Grade + "\r\n"
                    + "建议：" + r.Advice + "\r\n"
                    + "安全：控制接口 HTTPS/TLS + HMAC 签名 · 站点探测 HTTPS/TLS 1.2+ 证书校验 · 游戏线路 TCP 443 握手 · 本地历史 AES-256 加密\r\n"
                    + (_diagReport != null && _diagReport.FamiliesDone
                        ? "双栈检测：" + _diagReport.ConnectionType + " · 连接质量 " + _diagReport.Score + " 分（" + _diagReport.ScoreLevel + "）\r\n"
                          + BestGameSummaryLine()
                        : "")
                    + "时间：" + r.FinishedAt.ToString("yyyy-MM-dd HH:mm:ss");
                Clipboard.SetText(text);
                _copied = true;
                _copiedSw.Restart();
                Invalidate();
            }
            catch { }
        }

        // ------------------------------------------------------------------ 双栈检测与网络诊断

        private void SwitchPage(bool diag)
        {
            SwitchPageTo(diag ? 1 : 0);
        }

        private void SwitchPageTo(int page)
        {
            page = Math.Max(0, Math.Min(2, page));
            bool diag = page == 1;
            bool low = page == 2;
            if (_pageDiag == diag && _pageLow == low) return;
            if (_historyOpen) CloseHistory();
            if (_guideOpen) CloseGuide();
            if (_pickerOpen) CloseNodePicker();
            _pageDiag = diag;
            _pageLow = low;
            _hoverKey = "";
            _pressedKey = "";
            Invalidate();
            if (page > 0 && !_diagRunning && _diagReport == null) StartDiagCheck();
        }

        private void StartDiagCheck()
        {
            if (_diagRunning) return;
            NetworkDiagnosticsRunner runner = new NetworkDiagnosticsRunner();
            _diagRunner = runner;
            int gen = ++_diagGen;
            _diagRunning = true;
            _diagStopRequested = false;
            _diagCopied = false;
            _diagError = "";
            _diagStatus = "正在并行探测 IPv4 / IPv6 连通性…";
            _diagReport = new DualStackReport();
            _diagReport.Stage = _diagStatus;
            _diagReport.Progress = 2;
            _diagReport.LocalNetworkName = _networkName;
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                DualStackReport result = null;
                string err = "";
                try
                {
                    result = runner.Run(_networkName, delegate(DualStackReport r)
                    {
                        if (IsDisposed || !IsHandleCreated) return;
                        try
                        {
                            if (gen != _diagGen) return;
                            BeginInvoke((Action)delegate
                            {
                                if (gen != _diagGen) return;
                                if (r != null)
                                {
                                    _diagReport = r;
                                    if (!string.IsNullOrEmpty(r.Stage)) _diagStatus = r.Stage;
                                }
                                Invalidate();
                            });
                        }
                        catch { }
                    });
                }
                catch (Exception ex) { err = ex.Message; }
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((Action)delegate
                    {
                        if (gen != _diagGen) return;
                        _diagRunning = false;
                        _diagStopRequested = false;
                        if (err.Length > 0)
                        {
                            _diagError = err;
                            _diagStatus = "检测失败";
                            if (_diagReport == null) _diagReport = new DualStackReport();
                            _diagReport.Stage = "检测失败";
                        }
                        else if (result != null)
                        {
                            _diagReport = result;
                            _diagStatus = result.Cancelled ? "检测已停止" : "检测完成";
                        }
                        Invalidate();
                    });
                }
                catch { }
            });
        }

        private void StopDiagCheck()
        {
            if (!_diagRunning) return;
            _diagStopRequested = true;
            _diagStatus = "正在停止检测…";
            try { if (_diagRunner != null) _diagRunner.Cancel(); } catch { }
            Invalidate();
        }

        private static string DiagDelayText(DiagFamilyResult f)
        {
            if (f == null || !f.Supported || f.BestMs <= 0) return "";
            return "最快 " + f.BestMs.ToString("0.0") + " ms · 平均 " + f.AvgMs.ToString("0.0") + " ms · 抖动 " + Math.Max(0, f.JitterMs).ToString("0.0") + " ms";
        }

        private void CopyDiagReport()
        {
            if (_diagReport == null || !_diagReport.Done) return;
            try
            {
                DualStackReport r = _diagReport;
                StringBuilder sb = new StringBuilder();
                sb.Append("掌外网络双栈与低时延诊断报告\r\n");
                sb.Append("时间：").Append((r.CheckedAt > DateTime.MinValue ? r.CheckedAt : DateTime.Now).ToString("yyyy-MM-dd HH:mm:ss")).Append("\r\n");
                if (!string.IsNullOrEmpty(r.LocalNetworkName)) sb.Append("当前网络：").Append(r.LocalNetworkName).Append("\r\n");
                sb.Append("连接类型：").Append(r.ConnectionType).Append(string.IsNullOrEmpty(r.ConnectionDetail) ? "" : " · " + r.ConnectionDetail).Append("\r\n");
                sb.Append("连接质量评分：").Append(r.Score).Append(" / 100（").Append(r.ScoreLevel).Append("）").Append(string.IsNullOrEmpty(r.ScoreNote) ? "" : " · " + r.ScoreNote).Append("\r\n");
                sb.Append("IPv4：").Append(FamilyReportLine(r.IPv4, "IPv4")).Append("\r\n");
                sb.Append("IPv6：").Append(FamilyReportLine(r.IPv6, "IPv6")).Append("\r\n");
                if (r.Services != null && r.Services.Count > 0)
                {
                    sb.Append("常用服务时延（HTTPS HEAD，3 次取最快）：\r\n");
                    for (int i = 0; i < r.Services.Count; i++)
                    {
                        DiagServiceResult s = r.Services[i];
                        if (s == null) continue;
                        string text = s.Name + "：";
                        if (s.SuccessCount > 0 && s.BestMs > 0) text += s.BestMs.ToString("0.0") + " ms（" + s.SuccessCount + "/" + s.Attempts + " 次成功）";
                        else if (s.Done) text += "超时 / 不可达";
                        else text += "未完成";
                        sb.Append("  ").Append(text).Append("\r\n");
                    }
                }
                if (r.LowLatency != null && r.LowLatency.Count > 0)
                {
                    sb.Append("游戏低时延（官方服务边缘 TCP 443 握手，5 次采样，非游戏内 UDP 实测）：\r\n");
                    for (int i = 0; i < r.LowLatency.Count; i++)
                    {
                        DiagLowLatencyResult s = r.LowLatency[i];
                        if (s == null || s.Category != "游戏") continue;
                        sb.Append("  ").Append(LowLatencyLine(s)).Append("\r\n");
                    }
                    sb.Append("视频 / 直播 / 网页首包时延（HTTPS HEAD，3 次取最快）：\r\n");
                    for (int i = 0; i < r.LowLatency.Count; i++)
                    {
                        DiagLowLatencyResult s = r.LowLatency[i];
                        if (s == null || s.Category == "游戏") continue;
                        sb.Append("  ").Append(LowLatencyLine(s)).Append("\r\n");
                    }
                }
                sb.Append("说明：连接质量评分按最快延迟与协议完整度计算；单栈扣 12 分。\r\n");
                sb.Append("说明：游戏低时延为官方服务边缘 TCP 443 握手时延，受服务调度影响，不等同于游戏内 UDP 实测；常用服务与视频 / 直播 / 网页为 HTTPS HEAD 首包时延。\r\n");
                sb.Append("安全：双栈与站点探测均使用 HTTPS / TLS 1.2+ 并校验证书；游戏低时延仅对官方服务 443 端口做 TCP 握手探测；仅访问公开接口，不上报设备信息。\r\n");
                Clipboard.SetText(sb.ToString());
                _diagCopied = true;
                _diagCopiedSw.Restart();
                Invalidate();
            }
            catch { }
        }

        private static string FamilyReportLine(DiagFamilyResult f, string label)
        {
            if (f == null || !f.Done) return "未完成";
            if (!f.Supported)
                return "未连通" + (string.IsNullOrEmpty(f.Error) ? "" : "（" + f.Error + "）");
            string line = "已连通 · 地址 " + (string.IsNullOrEmpty(f.Ip) ? "未知" : f.Ip)
                + " · " + (string.IsNullOrEmpty(f.Isp) ? "未知运营商" : f.Isp)
                + " · " + (string.IsNullOrEmpty(f.Location) ? "未知归属地" : f.Location);
            if (f.BestMs > 0)
                line += " · " + DiagDelayText(f) + " · " + f.SuccessCount + "/" + f.SampleCount + " 次成功";
            if (!string.IsNullOrEmpty(f.TargetHost)) line += " · 探测目标 " + f.TargetHost;
            return line;
        }

        private DiagLowLatencyResult BestGameResult()
        {
            DualStackReport r = _diagReport;
            if (r == null || r.LowLatency == null) return null;
            DiagLowLatencyResult best = null;
            for (int i = 0; i < r.LowLatency.Count; i++)
            {
                DiagLowLatencyResult s = r.LowLatency[i];
                if (s == null || s.Category != "游戏" || !s.Done || s.SuccessCount <= 0 || s.BestMs <= 0) continue;
                if (best == null || s.BestMs < best.BestMs) best = s;
            }
            return best;
        }

        private static string LowLatencyLine(DiagLowLatencyResult s)
        {
            if (s == null) return "";
            string head = s.Category + " · " + s.Name + (string.IsNullOrEmpty(s.Host) ? "" : "（" + s.Host + "）") + "：";
            if (!s.Done) return head + "未完成";
            if (s.SuccessCount > 0 && s.BestMs > 0)
            {
                int loss = s.Attempts > 0 ? (int)Math.Round((s.Attempts - s.SuccessCount) * 100.0 / s.Attempts) : 0;
                string line = head + "最快 " + s.BestMs.ToString("0.0") + " ms";
                if (s.AvgMs > 0) line += " / 平均 " + s.AvgMs.ToString("0.0") + " ms";
                if (s.JitterMs >= 0) line += " / 抖动 " + Math.Max(0, s.JitterMs).ToString("0.0") + " ms";
                line += " / 失败 " + loss + "% · " + s.SuccessCount + "/" + s.Attempts + " 次成功";
                return line;
            }
            return head + (string.IsNullOrEmpty(s.Error) ? "超时 / 不可达" : s.Error);
        }

        private string BestGameSummaryLine()
        {
            DiagLowLatencyResult g = BestGameResult();
            if (g == null) return "";
            string rating; Color color; int bars;
            GameRating(g.BestMs, g.SuccessCount, out rating, out color, out bars);
            return "游戏低时延：" + g.Name + " " + g.BestMs.ToString("0.0") + " ms（" + rating + "，TCP 443 握手）\r\n";
        }

        // ------------------------------------------------------------------ 绘制基础

        private static StringFormat CenterFormat(bool noWrap)
        {
            StringFormat sf = new StringFormat();
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            if (noWrap) sf.FormatFlags = StringFormatFlags.NoWrap;
            return sf;
        }

        private static void DrawEllipsis(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align)
        {
            using (SolidBrush br = new SolidBrush(color))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = align;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text ?? "", font, br, rect, sf);
            }
        }

        private static void DrawMiniCard(Graphics g, RectangleF r, bool hover)
        {
            using (GraphicsPath gp = GlassUi.Round(r, 12f))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(hover ? 170 : 118, 255, 255, 255)))
                    g.FillPath(b, gp);
                using (Pen p = new Pen(Color.FromArgb(hover ? 170 : 105, 255, 255, 255), 1f))
                    g.DrawPath(p, gp);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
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
            if (_pageDiag)
            {
                DrawDiagPage(g);
                DrawDiagFooter(g);
                return;
            }
            if (_pageLow)
            {
                DrawLowLatencyPage(g);
                DrawDiagFooter(g);
                return;
            }
            DrawDashboard(g);
            DrawCharts(g);
            DrawEstimate(g);
            DrawInfo(g);
            DrawFooter(g);
            if (_pickerOpen) DrawNodePicker(g);
            if (_guideOpen) DrawGuidePanel(g);
            if (_historyOpen) DrawHistoryPanel(g);
        }

        private void DrawHeader(Graphics g)
        {
            RectangleF iconRect = new RectangleF(24f, 14f, 40f, 40f);
            using (GraphicsPath ip = GlassUi.Round(iconRect, 13f))
            using (LinearGradientBrush ib = new LinearGradientBrush(iconRect,
                Color.FromArgb(255, 37, 99, 235), Color.FromArgb(255, 6, 182, 212), 60f))
                g.FillPath(ib, ip);
            using (Pen wp = new Pen(Color.White, 2.1f))
            {
                wp.StartCap = LineCap.Round; wp.EndCap = LineCap.Round;
                float cx = iconRect.X + 20f, cy = iconRect.Y + 22f;
                g.DrawArc(wp, cx - 10.5f, cy - 10.5f, 21f, 21f, 195f, 150f);
                g.DrawLine(wp, cx, cy, cx + 7f, cy - 7f);
                using (SolidBrush dot = new SolidBrush(Color.White)) g.FillEllipse(dot, cx - 2.6f, cy - 2.6f, 5.2f, 5.2f);
            }
            DrawEllipsis(g, "网络测速", _fTitle, Ink, new RectangleF(74f, 10f, W - 160f, 26f), StringAlignment.Near);
            string subTitle = _pageLow
                ? "游戏 / 视频 / 直播 / 网页低时延 · TCP 握手与 HTTPS 首包"
                : (_pageDiag
                    ? "IPv4 / IPv6 双栈检测 · 连接质量评分 · 延迟对比 · 常用服务时延"
                    : "自研多线程测速引擎 · 信通院官方 + 测速网多节点 · 自动优选最优节点");
            DrawEllipsis(g, subTitle, _fSub, Muted, new RectangleF(75f, 36f, SpeedTabRect.X - 86f, 18f), StringAlignment.Near);

            DrawHeaderTab(g, SpeedTabRect, "测速", "tab:0", !_pageDiag && !_pageLow);
            DrawHeaderTab(g, DiagTabRect, "双栈检测", "tab:1", _pageDiag);
            DrawHeaderTab(g, LowTabRect, "低时延", "tab:2", _pageLow);

            bool hov = _hoverKey == "close" || _pressedKey == "close";
            RectangleF cr = CloseRect;
            using (GraphicsPath cp = GlassUi.Round(cr, cr.Width / 2f))
            using (SolidBrush cb = new SolidBrush(Color.FromArgb(hov ? 150 : 95, 255, 255, 255)))
                g.FillPath(cb, cp);
            using (Pen xp = new Pen(Color.FromArgb(255, 51, 65, 85), 1.8f))
            {
                xp.StartCap = LineCap.Round; xp.EndCap = LineCap.Round;
                float cx = cr.X + cr.Width / 2f, cy = cr.Y + cr.Height / 2f;
                g.DrawLine(xp, cx - 5f, cy - 5f, cx + 5f, cy + 5f);
                g.DrawLine(xp, cx + 5f, cy - 5f, cx - 5f, cy + 5f);
            }
        }

        private string GaugeCaption(out Color color)
        {
            color = AccentDeep;
            if (_running)
            {
                if (_snap.Phase == "selecting") { color = Color.FromArgb(255, 67, 56, 202); return "正在优选节点"; }
                if (_snap.Phase == "latency") { color = Color.FromArgb(255, 14, 116, 144); return "测量 HTTP 首包延迟"; }
                if (_snap.Phase == "download") { color = DownloadColor(); return "当前下载速度"; }
                if (_snap.Phase == "upload") { color = UpColor; return "当前上传速度"; }
                return "测速中";
            }
            if (_snap.Phase == "error" || _error.Length > 0) { color = DownRed; return "测速失败"; }
            if (_done && _result != null) { color = DownloadColor(); return "下载速度 · 测速完成"; }
            if (_idleStatus.Length > 0) { color = Muted; return _idleStatus; }
            return "准备就绪";
        }

        private double DisplaySpeed()
        {
            if (_running) return _snap.CurrentMbps;
            if (_done && _result != null) return _result.DownloadMbps;
            return 0;
        }

        private double GaugeMax(double value)
        {
            double need = Math.Max(10.0, value * 1.15);
            double[] steps = new double[] { 10, 20, 50, 100, 200, 300, 500, 800, 1000, 1500, 2000, 2500, 5000, 10000 };
            for (int i = 0; i < steps.Length; i++) if (steps[i] >= need) return steps[i];
            return Math.Ceiling(need / 1000.0) * 1000.0;
        }

        private void DrawDashboard(Graphics g)
        {
            RectangleF card = TopCard;
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 55, 7f);

            // ---------------- 左侧仪表盘（参考华为电脑管家）
            float cx = card.X + 96f, cy = card.Y + 82f, r = 58f;
            using (Pen track = new Pen(Color.FromArgb(42, 100, 116, 139), 9f))
            {
                track.StartCap = LineCap.Round; track.EndCap = LineCap.Round;
                g.DrawArc(track, cx - r, cy - r, r * 2f, r * 2f, 150f, 240f);
            }
            double speed = DisplaySpeed();
            double gmax = GaugeMax(speed);
            float ratio = (float)Math.Max(0.0, Math.Min(1.0, speed / gmax));
            Color capColor;
            string cap = GaugeCaption(out capColor);
            if (ratio > 0.008f)
            {
                using (Pen val = new Pen(capColor, 9f))
                {
                    val.StartCap = LineCap.Round; val.EndCap = LineCap.Round;
                    g.DrawArc(val, cx - r, cy - r, r * 2f, r * 2f, 150f, Math.Max(2f, ratio * 240f));
                }
            }
            // 刻度
            for (int i = 0; i <= 24; i++)
            {
                double deg = 150.0 + i * 10.0;
                double rad = deg * Math.PI / 180.0;
                bool major = (i % 4 == 0);
                float r1 = r - (major ? 17f : 12f);
                float r2 = r - 9f;
                float x1 = cx + (float)Math.Cos(rad) * r1, y1 = cy + (float)Math.Sin(rad) * r1;
                float x2 = cx + (float)Math.Cos(rad) * r2, y2 = cy + (float)Math.Sin(rad) * r2;
                using (Pen tp = new Pen(Color.FromArgb(major ? 120 : 70, 71, 85, 105), major ? 1.5f : 1f))
                    g.DrawLine(tp, x1, y1, x2, y2);
            }
            // 指针
            double na = (150.0 + 240.0 * ratio) * Math.PI / 180.0;
            float nx = cx + (float)Math.Cos(na) * (r - 16f);
            float ny = cy + (float)Math.Sin(na) * (r - 16f);
            using (Pen np = new Pen(Color.FromArgb(235, capColor), 2.2f))
            {
                np.StartCap = LineCap.Round; np.EndCap = LineCap.Round;
                g.DrawLine(np, cx, cy, nx, ny);
            }
            using (SolidBrush hub = new SolidBrush(Color.FromArgb(255, 255, 255, 255))) g.FillEllipse(hub, cx - 5f, cy - 5f, 10f, 10f);
            using (SolidBrush hub2 = new SolidBrush(capColor)) g.FillEllipse(hub2, cx - 2.6f, cy - 2.6f, 5.2f, 5.2f);

            bool hasSpeed = speed > 0.0001;
            string bigText = hasSpeed ? (speed >= 1000 ? speed.ToString("0") : speed.ToString("0.0")) : "--";
            using (StringFormat sf = CenterFormat(true))
            using (SolidBrush bb = new SolidBrush(Ink))
                g.DrawString(bigText, _fGauge, bb, new RectangleF(cx - 62f, cy + 5f, 124f, 32f), sf);
            using (StringFormat uf = CenterFormat(true))
            using (SolidBrush ub = new SolidBrush(capColor))
                g.DrawString("Mbps", _fUnit, ub, new RectangleF(cx - 40f, cy + 34f, 80f, 15f), uf);
            using (StringFormat cf = CenterFormat(true))
            using (SolidBrush cb = new SolidBrush(Muted))
                g.DrawString(cap, _fTiny, cb, new RectangleF(card.X + 8f, card.Bottom - 27f, 190f, 18f), cf);

            // ---------------- 右侧：网络名称 + 服务器节点 + 四个指标卡
            float rx = card.X + 198f;
            float rw = card.Right - 18f - rx;
            float hy = card.Y + 11f;
            // 蓝色定位图标
            using (SolidBrush pb = new SolidBrush(Color.FromArgb(255, 37, 99, 235)))
            {
                g.FillEllipse(pb, rx, hy + 2f, 11f, 11f);
                g.FillPolygon(pb, new PointF[] { new PointF(rx + 1.2f, hy + 10.5f), new PointF(rx + 9.8f, hy + 10.5f), new PointF(rx + 5.5f, hy + 17f) });
                using (SolidBrush wb = new SolidBrush(Color.White)) g.FillEllipse(wb, rx + 3.5f, hy + 5.5f, 4f, 4f);
            }
            string netName = string.IsNullOrEmpty(_networkName) ? "当前网络" : _networkName;
            DrawEllipsis(g, netName, _fSmallB, Ink, new RectangleF(rx + 17f, hy - 1f, rw - 110f, 18f), StringAlignment.Near);
            DrawEllipsis(g, "服务器节点：" + CurrentNodeSummary(), _fTiny, Muted, new RectangleF(rx + 17f, hy + 15f, rw - 110f, 16f), StringAlignment.Near);
            DrawNodeButton(g);

            float my = card.Y + 47f;
            float cw = (rw - 10f) / 2f;
            float ch = 54f;
            double dl = _done && _result != null ? _result.DownloadMbps : _snap.DownloadMbps;
            double ul = _done && _result != null ? (_result.UploadFailed ? -1 : _result.UploadMbps) : _snap.UploadMbps;
            double ping = _done && _result != null ? _result.PingMs : _snap.PingMs;
            double jitter = _done && _result != null ? _result.JitterMs : _snap.JitterMs;
            double loss = _done && _result != null ? _result.LossPercent : 0;
            bool ulFailed = _done && _result != null && _result.UploadFailed;

            DrawMetricCard(g, new RectangleF(rx, my, cw, ch), "下载", 0, dl, dl > 0.0001, PeakOf(_downPts, dl), PeakSub(_downPts, dl, "峰值 "));
            DrawMetricCard(g, new RectangleF(rx + cw + 10f, my, cw, ch), "上传", 1, ul, ul > 0.0001 && !ulFailed, ulFailed ? -1 : PeakOf(_upPts, ul), ulFailed ? "节点未返回数据" : PeakSub(_upPts, ul, "峰值 "));
            string latSub = ping > 0.0001
                ? (GetPingMin() > 0 ? "最小 " + GetPingMin().ToString("0.0") + " / 最大 " + GetPingMax().ToString("0.0") : "HTTP 首包 · 8 次采样")
                : "HTTP 首包 TTFB";
            DrawMetricCard(g, new RectangleF(rx, my + ch + 8f, cw, ch), "延迟", 2, ping, ping > 0.0001, 0, latSub);
            DrawMetricCard(g, new RectangleF(rx + cw + 10f, my + ch + 8f, cw, ch), "抖动", 3, jitter, (_done && _result != null) || jitter > 0.0001, 0,
                (_done && _result != null) ? "丢包 " + loss.ToString("0.0") + "%" : "相邻采样差值平均");
        }

        private double GetPingMin()
        {
            if (_done && _result != null) return _result.MinPingMs;
            return 0;
        }
        private double GetPingMax()
        {
            if (_done && _result != null) return _result.MaxPingMs;
            return 0;
        }
        private double pingMin { get { return GetPingMin(); } }
        private double pingMax { get { return GetPingMax(); } }

        private static double PeakOf(List<CurvePoint> pts, double final)
        {
            double m = final > 0 ? final : 0;
            if (pts != null) for (int i = 0; i < pts.Count; i++) if (pts[i].Mbps > m) m = pts[i].Mbps;
            return m;
        }

        private static string PeakSub(List<CurvePoint> pts, double final, string prefix)
        {
            double p = PeakOf(pts, final);
            if (p <= 0.0001) return "等待测速";
            return prefix + (p >= 1000 ? p.ToString("0") : p.ToString("0.0"));
        }

        private void DrawMetricCard(Graphics g, RectangleF r, string label, int kind, double value, bool available, double peak, string sub)
        {
            DrawMiniCard(g, r, false);
            Color mc = kind == 0 ? DownloadColor() : (kind == 1 ? UpColor : (kind == 2 ? LatColor : JitColor));
            using (SolidBrush dot = new SolidBrush(mc)) g.FillEllipse(dot, r.X + 12f, r.Y + 11f, 6f, 6f);
            using (SolidBrush lb = new SolidBrush(Muted))
                g.DrawString(label, _fTiny, lb, new PointF(r.X + 22f, r.Y + 6f));
            string rating; Color rc;
            RatingOf(kind, available ? value : -1, out rating, out rc);
            // 评级胶囊
            float rw = 40f;
            RectangleF chip = new RectangleF(r.Right - 10f - rw, r.Y + 6f, rw, 17f);
            using (GraphicsPath gp = GlassUi.Round(chip, 8.5f))
            using (SolidBrush cb = new SolidBrush(Color.FromArgb(32, rc)))
                g.FillPath(cb, gp);
            using (StringFormat cf = CenterFormat(true))
            using (SolidBrush tb = new SolidBrush(rc))
                g.DrawString(rating, _fTinyB, tb, chip, cf);

            string val = available ? FormatSpeed(value) : "--";
            Color vc = available ? Ink : Color.FromArgb(160, 100, 116, 139);
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
            using (SolidBrush vb = new SolidBrush(vc))
                g.DrawString(val, _fMetric, vb, new RectangleF(r.X + 11f, r.Y + 18f, 110f, 30f), sf);
            float tw = 0;
            try { tw = g.MeasureString(val, _fMetric).Width; } catch { tw = 70f; }
            string unit = kind <= 1 ? "Mbps" : "ms";
            using (StringFormat uf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
            using (SolidBrush ub = new SolidBrush(Muted))
                g.DrawString(unit, _fUnit, ub, new PointF(r.X + 14f + Math.Min(tw, 104f), r.Y + 31f));
            DrawEllipsis(g, sub, _fTiny, Muted, new RectangleF(r.X + 86f, r.Y + 26f, r.Width - 96f, 18f), StringAlignment.Far);
        }

        private static string FormatSpeed(double v)
        {
            if (v <= 0.0001) return "--";
            return v >= 100 ? v.ToString("0.0") : v.ToString("0.00");
        }

        private static void RatingOf(int kind, double value, out string text, out Color color)
        {
            if (value < 0 || double.IsNaN(value)) { text = "--"; color = Muted; return; }
            if (kind == 0)
            {
                if (value >= 200) { text = "优秀"; color = Color.FromArgb(255, 22, 163, 74); }
                else if (value >= 50) { text = "良好"; color = Color.FromArgb(255, 37, 99, 235); }
                else if (value >= 15) { text = "一般"; color = Color.FromArgb(255, 217, 119, 6); }
                else { text = "较差"; color = Color.FromArgb(255, 220, 38, 38); }
            }
            else if (kind == 1)
            {
                if (value >= 50) { text = "优秀"; color = Color.FromArgb(255, 22, 163, 74); }
                else if (value >= 15) { text = "良好"; color = Color.FromArgb(255, 37, 99, 235); }
                else if (value >= 5) { text = "一般"; color = Color.FromArgb(255, 217, 119, 6); }
                else { text = "较差"; color = Color.FromArgb(255, 220, 38, 38); }
            }
            else if (kind == 2)
            {
                if (value <= 20) { text = "优秀"; color = Color.FromArgb(255, 22, 163, 74); }
                else if (value <= 50) { text = "良好"; color = Color.FromArgb(255, 37, 99, 235); }
                else if (value <= 100) { text = "一般"; color = Color.FromArgb(255, 217, 119, 6); }
                else { text = "较差"; color = Color.FromArgb(255, 220, 38, 38); }
            }
            else
            {
                if (value <= 5) { text = "优秀"; color = Color.FromArgb(255, 22, 163, 74); }
                else if (value <= 15) { text = "良好"; color = Color.FromArgb(255, 37, 99, 235); }
                else if (value <= 30) { text = "一般"; color = Color.FromArgb(255, 217, 119, 6); }
                else { text = "较差"; color = Color.FromArgb(255, 220, 38, 38); }
            }
        }

        private void DrawNodeButton(Graphics g)
        {
            RectangleF r = NodeButtonRect;
            bool hover = _hoverKey == "nodebtn" || _pressedKey == "nodebtn";
            using (GraphicsPath gp = GlassUi.Round(r, r.Height / 2f))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(hover ? 238 : 188, 255, 255, 255)))
                    g.FillPath(b, gp);
                using (Pen p = new Pen(Color.FromArgb(hover ? 185 : 125, AccentDeep), 1.1f))
                    g.DrawPath(p, gp);
            }
            using (StringFormat sf = CenterFormat(true))
            using (SolidBrush tb = new SolidBrush(AccentDeep))
                g.DrawString("切换节点", _fTinyB, tb, r, sf);
        }

        // ------------------------------------------------------------------ 双走势图

        private static double ChartMax(double max)
        {
            double need = Math.Max(10.0, max * 1.15);
            double[] steps = new double[] { 10, 20, 50, 100, 200, 300, 500, 800, 1000, 1500, 2000, 2500, 5000, 10000 };
            for (int i = 0; i < steps.Length; i++) if (steps[i] >= need) return steps[i];
            return Math.Ceiling(need / 1000.0) * 1000.0;
        }

        private void DrawCharts(Graphics g)
        {
            float y = 254f, h = 160f;
            float cw = (W - 48f - 10f) / 2f;
            DrawTrendCard(g, new RectangleF(24f, y, cw, h), false);
            DrawTrendCard(g, new RectangleF(24f + cw + 10f, y, cw, h), true);
        }

        private void DrawTrendCard(Graphics g, RectangleF card, bool upload)
        {
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 50, 6f);
            Color cc = upload ? UpColor : DownloadColor();
            List<CurvePoint> pts = upload ? _upPts : _downPts;
            double value = upload
                ? (_done && _result != null ? (_result.UploadFailed ? 0 : _result.UploadMbps) : _snap.UploadMbps)
                : (_done && _result != null ? _result.DownloadMbps : _snap.DownloadMbps);
            double peak = PeakOf(pts, value);
            double avg = 0;
            if (pts.Count > 0)
            {
                for (int i = 0; i < pts.Count; i++) avg += pts[i].Mbps;
                avg /= pts.Count;
            }
            if (value > 0 && pts.Count == 0) avg = value;

            using (SolidBrush db = new SolidBrush(cc)) g.FillEllipse(db, card.X + 16f, card.Y + 14f, 8f, 8f);
            using (StringFormat nw = new StringFormat { FormatFlags = StringFormatFlags.NoWrap })
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString(upload ? "上传速度走势" : "下载速度走势", _fH2, tb, new PointF(card.X + 29f, card.Y + 8f));
            DrawEllipsis(g, "Mbps", _fTiny, Muted, new RectangleF(card.Right - 52f, card.Y + 10f, 36f, 16f), StringAlignment.Far);
            string stat = peak > 0.0001 ? "峰值 " + FormatSpeed(peak) + " · 均值 " + FormatSpeed(avg) : "等待测速";
            DrawEllipsis(g, stat, _fTiny, Muted, new RectangleF(card.X + 16f, card.Y + 27f, card.Width - 32f, 15f), StringAlignment.Near);

            RectangleF plot = new RectangleF(card.X + 16f, card.Y + 46f, card.Width - 32f, card.Height - 72f);
            // 网格：4 条水平虚线（含底线）+ 5 条竖向虚线
            using (Pen grid = new Pen(Color.FromArgb(54, 100, 116, 139), 0.8f))
            {
                grid.DashStyle = DashStyle.Dash;
                grid.DashPattern = new float[] { 3f, 4f };
                for (int i = 0; i <= 3; i++)
                {
                    float yy = plot.Bottom - plot.Height * i / 3f;
                    g.DrawLine(grid, plot.Left, yy, plot.Right, yy);
                }
                for (int i = 0; i <= 4; i++)
                {
                    float xx = plot.Left + plot.Width * i / 4f;
                    g.DrawLine(grid, xx, plot.Top, xx, plot.Bottom);
                }
            }
            using (SolidBrush xb = new SolidBrush(Muted))
            using (StringFormat xf = CenterFormat(true))
            {
                string[] labels = new string[] { "0s", "2.5s", "5s", "7.5s", "10s" };
                for (int i = 0; i < labels.Length; i++)
                    g.DrawString(labels[i], _fTiny, xb, new RectangleF(plot.Left + plot.Width * i / 4f - 20f, plot.Bottom + 4f, 40f, 14f), xf);
            }

            if (pts.Count >= 2)
            {
                double scale = ChartMax(peak);
                DrawAreaCurve(g, plot, pts, cc, scale);
            }
            else
            {
                string hint;
                if (upload)
                {
                    if (_running && (_snap.Phase == "selecting" || _snap.Phase == "latency")) hint = "选择节点并测量延迟后开始上传测速";
                    else if (_running && _snap.Phase == "download") hint = "下载测速完成后开始上传测速";
                    else if (_done && _result != null && _result.UploadFailed) hint = "上传测速不可用：" + _result.UploadNote;
                    else if (_error.Length > 0) hint = "等待重新测速";
                    else hint = "开始测速后，这里显示上传速度走势";
                }
                else
                {
                    if (_running && _snap.Phase == "selecting") hint = "正在探测官方 / 测速网节点并优选最优节点…";
                    else if (_running && _snap.Phase == "latency") hint = "正在测量 HTTP 首包延迟与抖动，随后开始下载测速…";
                    else if (_error.Length > 0) hint = "等待重新测速";
                    else hint = "开始测速后，这里显示下载速度走势";
                }
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(170, 71, 85, 105)))
                using (StringFormat hf = CenterFormat(true))
                    g.DrawString(hint, _fSmall, hb, plot, hf);
            }
        }

        private static void DrawAreaCurve(Graphics g, RectangleF plot, List<CurvePoint> pts, Color color, double scale)
        {
            const double maxT = 10.2;
            List<PointF> line = new List<PointF>();
            for (int i = 0; i < pts.Count; i++)
            {
                double t = Math.Max(0, Math.Min(maxT, pts[i].T));
                double v = Math.Max(0, pts[i].Mbps);
                float x = plot.Left + (float)(plot.Width * t / maxT);
                float y = plot.Bottom - (float)(plot.Height * Math.Min(1.0, v / scale));
                line.Add(new PointF(x, y));
            }
            if (line.Count < 2) return;
            PointF[] arr = line.ToArray();
            // 面积渐变
            using (GraphicsPath area = new GraphicsPath())
            {
                PointF[] poly = new PointF[arr.Length + 2];
                Array.Copy(arr, poly, arr.Length);
                poly[arr.Length] = new PointF(arr[arr.Length - 1].X, plot.Bottom);
                poly[arr.Length + 1] = new PointF(arr[0].X, plot.Bottom);
                area.AddPolygon(poly);
                using (LinearGradientBrush ab = new LinearGradientBrush(
                    new PointF(0, plot.Top), new PointF(0, plot.Bottom + 1f),
                    Color.FromArgb(92, color), Color.FromArgb(6, color)))
                    g.FillPath(ab, area);
            }
            using (GraphicsPath polyLine = new GraphicsPath())
            {
                polyLine.AddLines(arr);
                using (Pen glow = new Pen(Color.FromArgb(44, color), 5f))
                {
                    glow.LineJoin = LineJoin.Round; glow.StartCap = LineCap.Round; glow.EndCap = LineCap.Round;
                    g.DrawPath(glow, polyLine);
                }
                using (Pen pen = new Pen(Color.FromArgb(246, color), 2.1f))
                {
                    pen.LineJoin = LineJoin.Round; pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawPath(pen, polyLine);
                }
            }
            PointF last = arr[arr.Length - 1];
            using (SolidBrush wb = new SolidBrush(Color.FromArgb(230, 255, 255, 255))) g.FillEllipse(wb, last.X - 5f, last.Y - 5f, 10f, 10f);
            using (SolidBrush dot = new SolidBrush(color)) g.FillEllipse(dot, last.X - 3f, last.Y - 3f, 6f, 6f);
        }

        // ------------------------------------------------------------------ 传输时间估算

        private static string FormatSeconds(double sec)
        {
            if (double.IsNaN(sec) || double.IsInfinity(sec) || sec <= 0) return "--";
            if (sec < 1) return sec.ToString("0.0") + " 秒";
            if (sec < 60) return Math.Round(sec).ToString("0") + " 秒";
            if (sec < 3600) return (sec / 60.0).ToString("0.0") + " 分钟";
            return (sec / 3600.0).ToString("0.0") + " 小时";
        }

        private void DrawEstimate(Graphics g)
        {
            RectangleF card = new RectangleF(24f, 424f, W - 48f, 80f);
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 50, 6f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("传输时间估算", _fH2, tb, new PointF(card.X + 18f, card.Y + 8f));
            DrawEllipsis(g, "按十进制 1GB = 1000MB 计算的理论估算，不含协议开销与网络波动", _fTiny, Muted,
                new RectangleF(card.X + 130f, card.Y + 11f, card.Width - 148f, 16f), StringAlignment.Far);

            double dl = _done && _result != null ? _result.DownloadMbps : _snap.DownloadMbps;
            double ul = _done && _result != null ? (_result.UploadFailed ? 0 : _result.UploadMbps) : _snap.UploadMbps;
            double downSec = dl > 0.0001 ? 1000.0 * 8.0 / dl : 0;
            double upSec = ul > 0.0001 ? 100.0 * 8.0 / ul : 0;
            float colW = (card.Width - 44f) / 2f;
            DrawEstimateColumn(g, new RectangleF(card.X + 18f, card.Y + 30f, colW, 44f), "下载 1 GB 文件", FormatSeconds(downSec), DownloadColor());
            using (SolidBrush sep = new SolidBrush(Color.FromArgb(42, 100, 116, 139)))
                g.FillRectangle(sep, card.X + 18f + colW + 12f, card.Y + 32f, 1f, 36f);
            DrawEstimateColumn(g, new RectangleF(card.X + 18f + colW + 24f, card.Y + 30f, colW - 12f, 44f), "上传 100 MB 文件", FormatSeconds(upSec), UpColor);
        }

        private void DrawEstimateColumn(Graphics g, RectangleF r, string label, string value, Color dotColor)
        {
            using (SolidBrush db = new SolidBrush(dotColor)) g.FillEllipse(db, r.X + 1f, r.Y + 11f, 6f, 6f);
            using (SolidBrush lb = new SolidBrush(Muted))
                g.DrawString(label, _fSmall, lb, new PointF(r.X + 13f, r.Y + 4f));
            using (SolidBrush vb = new SolidBrush(Ink))
                g.DrawString(value, _fEstimate, vb, new PointF(r.X + 12f, r.Y + 17f));
        }

        // ------------------------------------------------------------------ 评级 / 安全信息卡

        private void DrawInfo(Graphics g)
        {
            RectangleF card = new RectangleF(24f, 514f, W - 48f, 106f);
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 50, 6f);
            float leftW = card.Width - 238f;
            float x = card.X + 18f;

            if (_error.Length > 0 && !_running)
            {
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 185, 28, 28)))
                    g.DrawString("测速失败", _fH2, tb, new PointF(x, card.Y + 10f));
                using (SolidBrush eb = new SolidBrush(SoftInk))
                using (StringFormat sf = new StringFormat { Trimming = StringTrimming.Word })
                    g.DrawString(_error + "。请检查网络连接或切换测速节点后点击「重新测速」。", _fBody, eb, new RectangleF(x, card.Y + 34f, leftW, 44f), sf);
                DrawEllipsis(g, "当前网络：" + (string.IsNullOrEmpty(_networkName) ? "当前网络" : _networkName) + " · 节点：" + CurrentNodeSummary(), _fTiny, Muted,
                    new RectangleF(x, card.Bottom - 24f, leftW, 18f), StringAlignment.Near);
            }
            else if (_done && _result != null)
            {
                using (SolidBrush gb = new SolidBrush(DownloadGradeColor()))
                    g.DrawString(_result.Grade, _fH2, gb, new PointF(x, card.Y + 9f));
                DrawEllipsis(g, _result.FinishedAt.ToString("HH:mm:ss") + " · " + (_result.NodeAuto ? "自动优选" : "手动指定"),
                    _fTiny, Muted, new RectangleF(card.X + leftW - 140f, card.Y + 12f, 148f, 16f), StringAlignment.Far);
                using (SolidBrush ab = new SolidBrush(SoftInk))
                using (StringFormat sf = new StringFormat { Trimming = StringTrimming.Word })
                    g.DrawString(_result.Advice, _fBody, ab, new RectangleF(x, card.Y + 33f, leftW, 42f), sf);
                DrawEllipsis(g, "测速节点：" + _result.Server + " · 延迟/抖动由 HTTP 首包采样统计", _fTiny, Muted,
                    new RectangleF(x, card.Bottom - 24f, leftW, 18f), StringAlignment.Near);
            }
            else
            {
                string title;
                Color tc;
                if (_running)
                {
                    if (_snap.Phase == "selecting") { title = "正在优选最优测速节点"; tc = Color.FromArgb(255, 67, 56, 202); }
                    else if (_snap.Phase == "latency") { title = "正在测量 HTTP 首包延迟与抖动"; tc = Color.FromArgb(255, 14, 116, 144); }
                    else if (_snap.Phase == "download") { title = "正在测速 · 下载阶段"; tc = DownloadColor(); }
                    else if (_snap.Phase == "upload") { title = "正在测速 · 上传阶段"; tc = UpColor; }
                    else { title = "正在准备测速"; tc = AccentDeep; }
                }
                else if (_idleStatus.Length > 0) { title = _idleStatus; tc = Muted; }
                else { title = "准备就绪 · 官方优先 / 测速网备选"; tc = AccentDeep; }
                using (SolidBrush tb = new SolidBrush(tc))
                    g.DrawString(title, _fH2, tb, new PointF(x, card.Y + 9f));
                string line1 = _running
                    ? (_snap.Status.Length > 0 ? _snap.Status : "保持网络空闲，正在测速…")
                    : "自动选点：信通院官方优先 → 不可用时切换测速网多节点 → 延迟与下载预筛综合最优";
                using (SolidBrush b1 = new SolidBrush(SoftInk))
                using (StringFormat sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(line1, _fBody, b1, new RectangleF(x, card.Y + 34f, leftW, 20f), sf);
                DrawEllipsis(g, "当前节点：" + CurrentNodeSummary(), _fSmallB, SoftInk, new RectangleF(x, card.Y + 57f, leftW, 18f), StringAlignment.Near);
                DrawEllipsis(g, "说明：约消耗 1GB 级流量；公开节点 + 加密接口，不上报测速结果或真实设备信息。", _fTiny, Muted,
                    new RectangleF(x, card.Bottom - 24f, leftW, 18f), StringAlignment.Near);
            }

            // 右侧安全与选点信息
            float sx = card.Right - 216f;
            using (SolidBrush sep = new SolidBrush(Color.FromArgb(40, 100, 116, 139)))
                g.FillRectangle(sep, sx - 10f, card.Y + 12f, 1f, card.Height - 24f);
            using (SolidBrush hb = new SolidBrush(Ink))
                g.DrawString("安全与选点", _fTinyB, hb, new PointF(sx, card.Y + 7f));
            DrawBadgeLine(g, sx, card.Y + 22f, Color.FromArgb(255, 22, 163, 74), "节点：官方优先 + 测速网多节点");
            DrawBadgeLine(g, sx, card.Y + 39f, Color.FromArgb(255, 37, 99, 235), "控制接口：HTTPS/TLS 1.2+ + HMAC");
            DrawBadgeLine(g, sx, card.Y + 56f, Color.FromArgb(255, 14, 165, 233), "双栈/站点：HTTPS/TLS 证书校验");
            DrawBadgeLine(g, sx, card.Y + 73f, Color.FromArgb(255, 124, 58, 237), "本机历史：AES-256 + HMAC 校验");
            DrawEllipsis(g, "仅公开接口 · 不上报结果或设备信息", _fTiny, Muted, new RectangleF(sx + 11f, card.Y + 91f, 192f, 14f), StringAlignment.Near);
        }

        private void DrawBadgeLine(Graphics g, float x, float y, Color dotColor, string text)
        {
            using (SolidBrush db = new SolidBrush(dotColor)) g.FillEllipse(db, x, y + 4f, 6f, 6f);
            DrawEllipsis(g, text, _fTiny, SoftInk, new RectangleF(x + 11f, y - 2f, 190f, 17f), StringAlignment.Near);
        }

        // ------------------------------------------------------------------ 双栈检测页面绘制

        private void DrawHeaderTab(Graphics g, RectangleF r, string text, string key, bool selected)
        {
            bool hover = _hoverKey == key || _pressedKey == key;
            RectangleF rr = _pressedKey == key ? new RectangleF(r.X, r.Y + 1f, r.Width, r.Height - 1f) : r;
            using (GraphicsPath gp = GlassUi.Round(rr, rr.Height / 2f))
            {
                if (selected)
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(rr,
                        Lighten(Accent, hover ? 0.14f : 0.04f), Color.FromArgb(255, 14, 165, 233), 45f))
                        g.FillPath(b, gp);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(hover ? 225 : 145, 255, 255, 255))) g.FillPath(b, gp);
                    using (Pen p = new Pen(Color.FromArgb(115, 100, 116, 139), 1f)) g.DrawPath(p, gp);
                }
            }
            using (StringFormat sf = CenterFormat(true))
            using (SolidBrush tb = new SolidBrush(selected ? Color.White : SoftInk))
                g.DrawString(text, _fSmallB, tb, rr, sf);
        }

        private static Color DiagScoreColor(int score)
        {
            if (score < 0) return Color.FromArgb(148, 163, 184);
            if (score >= 90) return Color.FromArgb(255, 22, 163, 74);
            if (score >= 75) return Color.FromArgb(255, 37, 110, 235);
            if (score >= 60) return Color.FromArgb(255, 217, 119, 6);
            if (score >= 40) return Color.FromArgb(255, 234, 88, 12);
            return Color.FromArgb(255, 220, 38, 38);
        }

        private void DrawDiagPage(Graphics g)
        {
            float gap = 10f;
            float cw = (W - 48f - gap) / 2f;
            DiagFamilyResult v4 = _diagReport != null ? _diagReport.IPv4 : null;
            DiagFamilyResult v6 = _diagReport != null ? _diagReport.IPv6 : null;
            DrawDiagFamilyCard(g, new RectangleF(24f, 68f, cw, 150f), false, v4);
            DrawDiagFamilyCard(g, new RectangleF(24f + cw + gap, 68f, cw, 150f), true, v6);
            DrawDiagBanner(g, new RectangleF(24f, 228f, W - 48f, 56f));
            DrawDiagScoreCard(g, new RectangleF(24f, 294f, 300f, 200f));
            DrawDiagCompareCard(g, new RectangleF(334f, 294f, W - 24f - 334f, 200f));
            DrawDiagServicesCard(g, new RectangleF(24f, 504f, W - 48f, 132f));
        }

        private void DrawDiagFamilyCard(Graphics g, RectangleF card, bool v6, DiagFamilyResult f)
        {
            Color accent = v6 ? V6Color : V4Color;
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 55, 7f);
            using (SolidBrush dot = new SolidBrush(accent)) g.FillEllipse(dot, card.X + 18f, card.Y + 16f, 7f, 7f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString((v6 ? "IPv6" : "IPv4") + " 连通性", _fH2, tb, new PointF(card.X + 31f, card.Y + 8f));

            bool idle = _diagReport == null && !_diagRunning;
            bool pending = _diagRunning && (f == null || !f.Done);
            bool stopped = !_diagRunning && !idle && (f == null || !f.Done);
            bool supported = f != null && f.Done && f.Supported;
            string badge;
            Color bc, bbg;
            if (idle) { badge = "待检测"; bc = Muted; bbg = Color.FromArgb(30, 100, 116, 139); }
            else if (pending) { badge = "检测中"; bc = AccentDeep; bbg = Color.FromArgb(34, Accent); }
            else if (supported) { badge = "支持"; bc = Color.FromArgb(255, 21, 128, 61); bbg = Color.FromArgb(38, 22, 163, 74); }
            else if (stopped) { badge = "已停止"; bc = Muted; bbg = Color.FromArgb(30, 100, 116, 139); }
            else { badge = "不支持"; bc = Color.FromArgb(255, 185, 28, 28); bbg = Color.FromArgb(32, 220, 38, 38); }

            RectangleF chip = new RectangleF(card.Right - 18f - 62f, card.Y + 10f, 62f, 22f);
            using (GraphicsPath cgp = GlassUi.Round(chip, 11f))
            using (SolidBrush cbg = new SolidBrush(bbg))
                g.FillPath(cbg, cgp);
            using (StringFormat csf = CenterFormat(true))
            using (SolidBrush ctb = new SolidBrush(bc))
                g.DrawString(badge, _fTinyB, ctb, chip, csf);

            using (SolidBrush sep = new SolidBrush(Color.FromArgb(36, 100, 116, 139)))
                g.FillRectangle(sep, card.X + 18f, card.Y + 37f, card.Width - 36f, 1f);

            string addr, isp, loc, delay;
            if (idle)
            {
                addr = "等待检测"; isp = "—"; loc = "—"; delay = "—";
            }
            else if (pending)
            {
                addr = "检测中…"; isp = "检测中…"; loc = "检测中…"; delay = "正在探测多个目标并优选最快线路…";
            }
            else if (supported)
            {
                addr = string.IsNullOrEmpty(f.Ip) ? "未知" : f.Ip;
                isp = string.IsNullOrEmpty(f.Isp) ? "未知" : f.Isp;
                loc = string.IsNullOrEmpty(f.Location) ? "未知" : f.Location;
                delay = f.BestMs > 0 ? DiagDelayText(f) : "采样不可用";
            }
            else if (stopped)
            {
                addr = "未完成"; isp = "未完成"; loc = "未完成"; delay = "未完成检测";
            }
            else
            {
                addr = "未检测到 " + (v6 ? "IPv6" : "IPv4") + " 地址";
                isp = "—"; loc = "—"; delay = "不可达";
            }
            DrawDiagInfoRow(g, card, 44f, "地址", addr, supported, true);
            DrawDiagInfoRow(g, card, 71f, "运营商", isp, supported, false);
            DrawDiagInfoRow(g, card, 98f, "归属地", loc, supported, false);
            DrawDiagInfoRow(g, card, 125f, "延迟", delay, supported && f.BestMs > 0, false);
        }

        private void DrawDiagInfoRow(Graphics g, RectangleF card, float offsetY, string label, string value, bool highlight, bool bold)
        {
            float y = card.Y + offsetY;
            using (SolidBrush lb = new SolidBrush(Muted))
                g.DrawString(label, _fTiny, lb, new PointF(card.X + 18f, y + 2f));
            Font vf = bold ? _fSmallB : _fSmall;
            Color vc = highlight ? SoftInk : (value == "—" || value.IndexOf("未检测", StringComparison.Ordinal) >= 0 ? Muted : SoftInk);
            DrawEllipsis(g, value, vf, vc, new RectangleF(card.X + 66f, y - 1f, card.Width - 66f - 16f, 19f), StringAlignment.Near);
        }

        private void DrawDiagBanner(Graphics g, RectangleF r)
        {
            GlassUi.DrawGlassPanel(g, r, 16f, 176, 136, Color.White, true, 52, 6f);
            using (GraphicsPath gp = GlassUi.Round(new RectangleF(r.X + 1f, r.Y + 1f, r.Width - 2f, r.Height - 2f), 15f))
            using (LinearGradientBrush tint = new LinearGradientBrush(r,
                Color.FromArgb(34, Accent), Color.FromArgb(20, Color.FromArgb(6, 182, 212)), 0f))
                g.FillPath(tint, gp);

            bool has = _diagReport != null && _diagReport.FamiliesDone;
            string type, detail;
            if (has)
            {
                type = _diagReport.ConnectionType;
                detail = _diagReport.ConnectionDetail;
                if (_diagReport.Cancelled)
                {
                    type = "检测已停止 · " + type;
                    detail = "点击「重新检测」继续完整检测";
                }
            }
            else if (_diagRunning)
            {
                type = "正在检测 IPv4 / IPv6 双栈连通性…";
                detail = _diagStopRequested ? "正在停止检测" : _diagStatus;
            }
            else if (_diagReport != null && _diagReport.Cancelled)
            {
                type = "检测已停止";
                detail = "点击「重新检测」继续";
            }
            else if (_diagError.Length > 0)
            {
                type = "检测失败";
                detail = _diagError;
            }
            else
            {
                type = "等待检测";
                detail = "点击「开始检测」";
            }

            using (SolidBrush lb = new SolidBrush(Muted))
                g.DrawString("连接类型" + (string.IsNullOrEmpty(_networkName) ? "" : " · " + _networkName), _fTiny, lb, new PointF(r.X + 18f, r.Y + 5f));
            string main = type + (string.IsNullOrEmpty(detail) ? "" : " · " + detail);
            DrawEllipsis(g, main, _fMetricSmall, has ? Ink : SoftInk,
                new RectangleF(r.X + 18f, r.Y + 18f, r.Width - 18f - 202f, 26f), StringAlignment.Near);

            RectangleF pill = new RectangleF(r.Right - 18f - 184f, r.Y + 14f, 184f, 26f);
            using (GraphicsPath pp = GlassUi.Round(pill, 13f))
            using (SolidBrush pb = new SolidBrush(Color.FromArgb(42, 22, 163, 74)))
                g.FillPath(pb, pp);
            using (SolidBrush pd = new SolidBrush(Color.FromArgb(255, 22, 163, 74)))
                g.FillEllipse(pd, pill.X + 11f, pill.Y + 10f, 6f, 6f);
            using (StringFormat psf = CenterFormat(true))
            using (SolidBrush ptb = new SolidBrush(Color.FromArgb(255, 21, 128, 61)))
                g.DrawString("HTTPS / TLS 1.2+ · 证书校验", _fTinyB, ptb, new RectangleF(pill.X + 16f, pill.Y, pill.Width - 22f, pill.Height), psf);

            if (_diagRunning)
            {
                RectangleF track = new RectangleF(r.X + 18f, r.Bottom - 7f, r.Width - 36f, 3f);
                using (GraphicsPath tg = GlassUi.Round(track, 1.5f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(38, 100, 116, 139)))
                    g.FillPath(tb, tg);
                int pct = _diagReport != null ? (int)Math.Max(0, Math.Min(100, _diagReport.Progress)) : 2;
                if (pct > 0)
                {
                    RectangleF fill = new RectangleF(track.X, track.Y, Math.Max(3f, track.Width * pct / 100f), track.Height);
                    using (GraphicsPath fg = GlassUi.Round(fill, 1.5f))
                    using (LinearGradientBrush fb = new LinearGradientBrush(fill,
                        Accent, Color.FromArgb(255, 6, 182, 212), 0f))
                        g.FillPath(fb, fg);
                }
            }
        }

        private void DrawDiagScoreCard(Graphics g, RectangleF card)
        {
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 55, 7f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("连接质量评分", _fH2, tb, new PointF(card.X + 18f, card.Y + 8f));
            DrawEllipsis(g, "满分 100", _fTiny, Muted, new RectangleF(card.Right - 92f, card.Y + 11f, 74f, 16f), StringAlignment.Far);

            DualStackReport rep = _diagReport;
            bool has = rep != null && rep.FamiliesDone;
            bool pending = _diagRunning && !has;
            int score = has ? rep.Score : -1;
            Color sc = DiagScoreColor(score);
            float cx = card.X + card.Width / 2f, cy = card.Y + 82f, rad = 44f;
            using (Pen track = new Pen(Color.FromArgb(40, 100, 116, 139), 9f))
            {
                track.StartCap = LineCap.Round; track.EndCap = LineCap.Round;
                g.DrawArc(track, cx - rad, cy - rad, rad * 2f, rad * 2f, 135f, 270f);
            }
            if (has)
            {
                using (Pen arc = new Pen(sc, 9f))
                {
                    arc.StartCap = LineCap.Round; arc.EndCap = LineCap.Round;
                    float sweep = Math.Max(3f, 270f * Math.Max(0, Math.Min(100, score)) / 100f);
                    g.DrawArc(arc, cx - rad, cy - rad, rad * 2f, rad * 2f, 135f, sweep);
                }
            }
            using (StringFormat sf = CenterFormat(true))
            using (SolidBrush nb = new SolidBrush(has ? Ink : Color.FromArgb(160, 100, 116, 139)))
                g.DrawString(has ? score.ToString() : "--", _fGauge, nb, new RectangleF(cx - 48f, cy - 24f, 96f, 36f), sf);
            using (StringFormat sf = CenterFormat(true))
            using (SolidBrush sb = new SolidBrush(Muted))
                g.DrawString("分", _fTiny, sb, new RectangleF(cx - 20f, cy + 9f, 40f, 16f), sf);

            string level;
            Color lc, lbg;
            if (has)
            {
                level = string.IsNullOrEmpty(rep.ScoreLevel) ? "—" : rep.ScoreLevel;
                lc = DiagScoreColor(score);
                lbg = Color.FromArgb(30, lc);
            }
            else if (pending)
            {
                level = "检测中"; lc = AccentDeep; lbg = Color.FromArgb(32, Accent);
            }
            else if (rep != null && rep.Cancelled)
            {
                level = "已停止"; lc = Muted; lbg = Color.FromArgb(30, 100, 116, 139);
            }
            else
            {
                level = "待检测"; lc = Muted; lbg = Color.FromArgb(30, 100, 116, 139);
            }
            RectangleF lchip = new RectangleF(cx - 34f, card.Y + 137f, 68f, 22f);
            using (GraphicsPath lgp = GlassUi.Round(lchip, 11f))
            using (SolidBrush lbg2 = new SolidBrush(lbg))
                g.FillPath(lbg2, lgp);
            using (StringFormat lsf = CenterFormat(true))
            using (SolidBrush ltb = new SolidBrush(lc))
                g.DrawString(level, _fTinyB, ltb, lchip, lsf);

            string note;
            if (has) note = string.IsNullOrEmpty(rep.ScoreNote) ? "按最快延迟与协议完整度综合计算。" : rep.ScoreNote;
            else if (pending) note = "正在测量 IPv4 / IPv6 最快延迟与协议完整度…";
            else note = "按最快延迟与协议完整度计算，单栈扣 12 分。";
            using (StringFormat nf = new StringFormat())
            {
                nf.Alignment = StringAlignment.Center;
                nf.LineAlignment = StringAlignment.Center;
                using (SolidBrush nbr = new SolidBrush(Muted))
                    g.DrawString(note, _fTiny, nbr, new RectangleF(card.X + 14f, card.Y + 163f, card.Width - 28f, 32f), nf);
            }
        }

        private void DrawDiagCompareCard(Graphics g, RectangleF card)
        {
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 55, 7f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("IPv4 / IPv6 延迟对比", _fH2, tb, new PointF(card.X + 18f, card.Y + 8f));
            DrawEllipsis(g, "复用 HTTPS 连接 · 最快延迟越低越好", _fTiny, Muted,
                new RectangleF(card.X + 190f, card.Y + 11f, card.Width - 208f, 16f), StringAlignment.Far);

            DiagFamilyResult f4 = _diagReport != null ? _diagReport.IPv4 : null;
            DiagFamilyResult f6 = _diagReport != null ? _diagReport.IPv6 : null;
            double max = 0;
            if (f4 != null && f4.Supported && f4.BestMs > max) max = f4.BestMs;
            if (f6 != null && f6.Supported && f6.BestMs > max) max = f6.BestMs;
            if (max <= 0) max = 1;
            DrawDiagCompareRow(g, new RectangleF(card.X + 18f, card.Y + 42f, card.Width - 36f, 64f), "IPv4", V4Color, f4, max);
            DrawDiagCompareRow(g, new RectangleF(card.X + 18f, card.Y + 108f, card.Width - 36f, 64f), "IPv6", V6Color, f6, max);
            DrawEllipsis(g, "评分：最快延迟 × 0.8 扣分（最高 88 分），单栈再扣 12 分", _fTiny, Muted,
                new RectangleF(card.X + 18f, card.Y + 176f, card.Width - 36f, 16f), StringAlignment.Near);
        }

        private void DrawDiagCompareRow(Graphics g, RectangleF r, string label, Color color, DiagFamilyResult f, double max)
        {
            bool pending = _diagRunning && (f == null || !f.Done);
            bool stopped = !_diagRunning && _diagReport != null && !_diagReport.Cancelled && (f == null || !f.Done);
            bool ok = f != null && f.Done && f.Supported && f.BestMs > 0;
            using (SolidBrush dot = new SolidBrush(color)) g.FillEllipse(dot, r.X, r.Y + 8f, 6f, 6f);
            using (SolidBrush lb = new SolidBrush(Ink))
                g.DrawString(label, _fSmallB, lb, new PointF(r.X + 11f, r.Y + 1f));

            string valText;
            Color valColor;
            if (ok) { valText = f.BestMs.ToString("0.0") + " ms"; valColor = color; }
            else if (pending) { valText = "检测中…"; valColor = Muted; }
            else if (stopped) { valText = "未完成"; valColor = Muted; }
            else { valText = "不支持"; valColor = Muted; }
            using (SolidBrush vb = new SolidBrush(valColor))
                g.DrawString(valText, ok ? _fMetricSmall : _fSmallB, vb, new PointF(r.X + 54f, r.Y - 1f));

            string detail;
            if (ok) detail = "平均 " + f.AvgMs.ToString("0.0") + " ms · 抖动 " + Math.Max(0, f.JitterMs).ToString("0.0") + " ms · " + f.SuccessCount + "/" + f.SampleCount + " 成功";
            else if (pending) detail = "正在探测候选目标并优选最快线路…";
            else if (stopped) detail = "检测已停止";
            else if (f != null && f.Done && !f.Supported && !string.IsNullOrEmpty(f.Error)) detail = f.Error;
            else detail = "等待检测";
            DrawEllipsis(g, detail, _fTiny, Muted, new RectangleF(r.X + 160f, r.Y + 4f, r.Width - 160f, 17f), StringAlignment.Far);

            RectangleF track = new RectangleF(r.X + 54f, r.Y + 26f, r.Width - 54f, 11f);
            using (GraphicsPath tg = GlassUi.Round(track, 5.5f))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(38, 100, 116, 139)))
                g.FillPath(tb, tg);
            if (ok)
            {
                float ratio = (float)Math.Max(0, Math.Min(1.0, f.BestMs / max));
                float fw = Math.Max(18f, track.Width * ratio);
                RectangleF fill = new RectangleF(track.X, track.Y, Math.Min(track.Width, fw), track.Height);
                using (GraphicsPath fg = GlassUi.Round(fill, 5.5f))
                using (LinearGradientBrush fb = new LinearGradientBrush(fill,
                    Lighten(color, 0.34f), color, 0f))
                    g.FillPath(fb, fg);
            }

            string sub;
            if (ok)
            {
                sub = "探测目标 " + (string.IsNullOrEmpty(f.TargetHost) ? "公开 HTTPS 接口" : f.TargetHost) + " · 1 次预热 + " + f.SampleCount + " 次复用连接采样";
            }
            else if (pending) sub = "并行探测多个 IPv4 / IPv6 专用目标，强制使用对应协议族";
            else if (stopped) sub = "点击「重新检测」重新测量";
            else if (f != null && f.Done && !f.Supported) sub = "未检测到 " + label + " 公网连通性";
            else sub = "点击「开始检测」测量 IPv4 / IPv6 连通性与延迟";
            DrawEllipsis(g, sub, _fTiny, Muted, new RectangleF(r.X + 54f, r.Y + 43f, r.Width - 54f, 16f), StringAlignment.Near);
        }

        private static void ServiceRating(double best, int success, out string text, out Color color, out int bars)
        {
            if (success <= 0 || best <= 0)
            {
                text = "超时";
                color = Color.FromArgb(255, 185, 28, 28);
                bars = 0;
                return;
            }
            if (best < 50) { text = "优秀"; color = Color.FromArgb(255, 21, 128, 61); bars = 4; }
            else if (best < 100) { text = "良好"; color = Color.FromArgb(255, 37, 110, 235); bars = 3; }
            else if (best < 200) { text = "一般"; color = Color.FromArgb(255, 217, 119, 6); bars = 2; }
            else { text = "较慢"; color = Color.FromArgb(255, 220, 38, 38); bars = 1; }
        }

        private void DrawDiagServicesCard(Graphics g, RectangleF card)
        {
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 55, 7f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("常用服务时延", _fH2, tb, new PointF(card.X + 18f, card.Y + 8f));
            DrawEllipsis(g, "腾讯 / 百度 / 抖音 / 淘宝 · HTTPS HEAD 3 次取最快", _fTiny, Muted,
                new RectangleF(card.X + 150f, card.Y + 11f, card.Width - 168f, 16f), StringAlignment.Far);

            string[] defaultNames = new string[] { "腾讯", "百度", "抖音", "淘宝" };
            string[] defaultHosts = new string[] { "game.qq.com", "www.baidu.com", "lf1-cdn-tos.bytegoofy.com", "www.taobao.com" };
            float gap = 8f;
            float x = card.X + 18f, y = card.Y + 34f;
            float h = card.Height - 34f - 12f;
            float w = (card.Width - 36f - 3f * gap) / 4f;
            for (int i = 0; i < 4; i++)
            {
                DiagServiceResult s = _diagReport != null && _diagReport.Services != null && i < _diagReport.Services.Count
                    ? _diagReport.Services[i] : null;
                string name = s != null && !string.IsNullOrEmpty(s.Name) ? s.Name : defaultNames[i];
                string host = s != null && !string.IsNullOrEmpty(s.Host) ? s.Host : defaultHosts[i];
                bool pending = _diagRunning && (s == null || !s.Done);
                bool idle = _diagReport == null && !_diagRunning;
                bool stopped = !_diagRunning && !idle && (s == null || !s.Done);
                bool done = s != null && s.Done;
                int success = done ? s.SuccessCount : 0;
                double best = done ? s.BestMs : -1;
                string ratingText; Color ratingColor; int bars;
                ServiceRating(best, success, out ratingText, out ratingColor, out bars);

                RectangleF col = new RectangleF(x + i * (w + gap), y, w, h);
                using (GraphicsPath gp = GlassUi.Round(col, 12f))
                {
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(96, 255, 255, 255))) g.FillPath(bg, gp);
                    using (Pen bp = new Pen(Color.FromArgb(45, 100, 116, 139), 1f)) g.DrawPath(bp, gp);
                }
                using (SolidBrush nb = new SolidBrush(Ink))
                    g.DrawString(name, _fSmallB, nb, new PointF(col.X + 12f, col.Y + 7f));
                DrawEllipsis(g, host, _fTiny, Muted, new RectangleF(col.X + 46f, col.Y + 8f, col.Width - 46f - 40f, 16f), StringAlignment.Far);

                // 信号格
                float baseLine = col.Y + 24f;
                float barsLeft = col.Right - 12f - 25f;
                for (int b = 0; b < 4; b++)
                {
                    float bh = 5f + b * 3f;
                    RectangleF br = new RectangleF(barsLeft + b * 7f, baseLine - bh, 4f, bh);
                    using (SolidBrush bb = new SolidBrush(b < bars && done ? ratingColor : Color.FromArgb(48, 100, 116, 139)))
                        g.FillRectangle(bb, br);
                }

                if (done && success > 0 && best > 0)
                {
                    string val = best >= 100 ? best.ToString("0") : best.ToString("0.0");
                    using (SolidBrush vb = new SolidBrush(Ink))
                        g.DrawString(val, _fEstimate, vb, new PointF(col.X + 12f, col.Y + 25f));
                    float tw = 0;
                    try { tw = g.MeasureString(val, _fEstimate).Width; } catch { tw = 38f; }
                    using (SolidBrush ub = new SolidBrush(ratingColor))
                        g.DrawString("ms", _fUnit, ub, new PointF(col.X + 15f + Math.Min(tw, col.Width - 44f), col.Y + 38f));
                    DrawEllipsis(g, ratingText + " · " + success + "/" + s.Attempts + " 成功", _fTiny, ratingColor,
                        new RectangleF(col.X + 12f, col.Y + 61f, col.Width - 24f, 16f), StringAlignment.Near);
                }
                else
                {
                    string state = idle ? "待检测" : (pending ? "检测中…" : (stopped ? "未完成" : "超时"));
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(160, 100, 116, 139)))
                        g.DrawString(state, _fSmallB, sb, new PointF(col.X + 12f, col.Y + 29f));
                    string sub = idle ? "点击开始检测" : (pending ? "HTTPS HEAD 探测中" : (stopped ? "检测已停止" : "3 次均超时 / 不可达"));
                    DrawEllipsis(g, sub, _fTiny, Muted, new RectangleF(col.X + 12f, col.Y + 61f, col.Width - 24f, 16f), StringAlignment.Near);
                }
            }
        }

        private static void GameRating(double best, int success, out string text, out Color color, out int bars)
        {
            if (success <= 0 || best <= 0)
            {
                text = "超时";
                color = Color.FromArgb(255, 220, 38, 38);
                bars = 0;
                return;
            }
            if (best < 30) { text = "电竞级"; color = Color.FromArgb(255, 21, 128, 61); bars = 4; }
            else if (best < 60) { text = "流畅"; color = Color.FromArgb(255, 37, 110, 235); bars = 3; }
            else if (best < 100) { text = "一般"; color = Color.FromArgb(255, 217, 119, 6); bars = 2; }
            else { text = "偏高"; color = Color.FromArgb(255, 220, 38, 38); bars = 1; }
        }

        private static void ScenarioRating(double best, int success, out string text, out Color color, out int bars)
        {
            if (success <= 0 || best <= 0)
            {
                text = "超时";
                color = Color.FromArgb(255, 220, 38, 38);
                bars = 0;
                return;
            }
            if (best < 50) { text = "极速"; color = Color.FromArgb(255, 21, 128, 61); bars = 4; }
            else if (best < 100) { text = "流畅"; color = Color.FromArgb(255, 37, 110, 235); bars = 3; }
            else if (best < 200) { text = "一般"; color = Color.FromArgb(255, 217, 119, 6); bars = 2; }
            else { text = "偏高"; color = Color.FromArgb(255, 220, 38, 38); bars = 1; }
        }

        private bool HasAnyLowLatencyDone()
        {
            DualStackReport r = _diagReport;
            if (r == null || r.LowLatency == null) return false;
            for (int i = 0; i < r.LowLatency.Count; i++)
                if (r.LowLatency[i] != null && r.LowLatency[i].Done) return true;
            return false;
        }

        private DiagLowLatencyResult LowResultFor(string category, string name)
        {
            DualStackReport r = _diagReport;
            if (r == null || r.LowLatency == null) return null;
            for (int i = 0; i < r.LowLatency.Count; i++)
            {
                DiagLowLatencyResult s = r.LowLatency[i];
                if (s == null) continue;
                if (s.Category == category && s.Name == name) return s;
            }
            return null;
        }

        private void DrawLowLatencyPage(Graphics g)
        {
            DrawLowLatencyBanner(g, new RectangleF(24f, 68f, W - 48f, 56f));
            DrawGamesCard(g, new RectangleF(24f, 134f, W - 48f, 240f));
            DrawScenariosCard(g, new RectangleF(24f, 384f, W - 48f, 230f));
        }

        private void DrawLowLatencyBanner(Graphics g, RectangleF r)
        {
            GlassUi.DrawGlassPanel(g, r, 16f, 176, 136, Color.White, true, 52, 6f);
            using (GraphicsPath gp = GlassUi.Round(new RectangleF(r.X + 1f, r.Y + 1f, r.Width - 2f, r.Height - 2f), 15f))
            using (LinearGradientBrush tint = new LinearGradientBrush(r,
                Color.FromArgb(34, Accent), Color.FromArgb(22, Color.FromArgb(124, 58, 237)), 0f))
                g.FillPath(tint, gp);

            DiagLowLatencyResult best = BestGameResult();
            string type, detail;
            string bestRating = "";
            if (best != null)
            {
                Color bc; int bb;
                GameRating(best.BestMs, best.SuccessCount, out bestRating, out bc, out bb);
            }
            if (_diagRunning)
            {
                type = _diagStopRequested ? "正在停止检测…" : "正在测量游戏与视频 / 直播 / 网页低时延…";
                detail = best != null
                    ? "当前最快游戏：" + best.Name + " " + best.BestMs.ToString("0.0") + " ms"
                    : (_diagReport != null && !_diagReport.FamiliesDone ? _diagStatus : "TCP 443 握手与 HTTPS 首包采样中");
            }
            else if (_diagReport != null && _diagReport.Cancelled)
            {
                type = "检测已停止";
                detail = best != null
                    ? "当前已测最快：" + best.Name + " " + best.BestMs.ToString("0.0") + " ms · 点击「重新检测」继续"
                    : "点击「重新检测」继续完整检测";
            }
            else if (best != null)
            {
                type = "最快游戏线路：" + best.Name + " " + best.BestMs.ToString("0.0") + " ms（" + bestRating + "）";
                detail = "TCP 443 握手 5 次采样";
            }
            else if (_diagError.Length > 0)
            {
                type = "检测失败";
                detail = _diagError;
            }
            else if (_diagReport != null && _diagReport.LowLatencyDone)
            {
                type = "未检测到可用游戏线路";
                detail = "请检查网络连接，或确认防火墙未拦截 443 端口";
            }
            else
            {
                type = "等待检测";
                detail = "点击「开始检测」测量游戏与视频 / 直播 / 网页低时延";
            }

            using (SolidBrush lb = new SolidBrush(Muted))
                g.DrawString("低时延场景" + (string.IsNullOrEmpty(_networkName) ? "" : " · " + _networkName), _fTiny, lb, new PointF(r.X + 18f, r.Y + 5f));
            string main = type + (string.IsNullOrEmpty(detail) ? "" : " · " + detail);
            DrawEllipsis(g, main, _fMetricSmall, best != null && !_diagRunning && !(_diagReport != null && _diagReport.Cancelled) ? Ink : SoftInk,
                new RectangleF(r.X + 18f, r.Y + 18f, r.Width - 18f - 202f, 26f), StringAlignment.Near);

            RectangleF pill = new RectangleF(r.Right - 18f - 188f, r.Y + 14f, 188f, 26f);
            using (GraphicsPath pp = GlassUi.Round(pill, 13f))
            using (SolidBrush pb = new SolidBrush(Color.FromArgb(42, 22, 163, 74)))
                g.FillPath(pb, pp);
            using (SolidBrush pd = new SolidBrush(Color.FromArgb(255, 22, 163, 74)))
                g.FillEllipse(pd, pill.X + 11f, pill.Y + 10f, 6f, 6f);
            using (StringFormat psf = CenterFormat(true))
            using (SolidBrush ptb = new SolidBrush(Color.FromArgb(255, 21, 128, 61)))
                g.DrawString("TCP 443 握手 · HTTPS 证书校验", _fTinyB, ptb, new RectangleF(pill.X + 16f, pill.Y, pill.Width - 22f, pill.Height), psf);

            if (_diagRunning)
            {
                RectangleF track = new RectangleF(r.X + 18f, r.Bottom - 7f, r.Width - 36f, 3f);
                using (GraphicsPath tg = GlassUi.Round(track, 1.5f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(38, 100, 116, 139)))
                    g.FillPath(tb, tg);
                int pct = _diagReport != null ? (int)Math.Max(0, Math.Min(100, _diagReport.Progress)) : 2;
                if (pct > 0)
                {
                    RectangleF fill = new RectangleF(track.X, track.Y, Math.Max(3f, track.Width * pct / 100f), track.Height);
                    using (GraphicsPath fg = GlassUi.Round(fill, 1.5f))
                    using (LinearGradientBrush fb = new LinearGradientBrush(fill,
                        Accent, Color.FromArgb(255, 6, 182, 212), 0f))
                        g.FillPath(fb, fg);
                }
            }
        }

        private void DrawGamesCard(Graphics g, RectangleF card)
        {
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 55, 7f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("热门游戏线路时延", _fH2, tb, new PointF(card.X + 18f, card.Y + 8f));
            DrawEllipsis(g, "官方服务边缘 TCP 443 握手 · 5 次采样 · 电竞级 <30ms", _fTiny, Muted,
                new RectangleF(card.X + 178f, card.Y + 11f, card.Width - 196f, 16f), StringAlignment.Far);

            string[] names = new string[] { "王者荣耀", "和平精英", "英雄联盟", "原神", "永劫无间", "梦幻西游" };
            string[] hosts = new string[] { "pvp.qq.com", "gp.qq.com", "lol.qq.com", "ys.mihoyo.com", "www.yjwujian.cn", "xyq.163.com" };
            float gap = 8f;
            float x = card.X + 18f, y = card.Y + 38f;
            float availW = card.Width - 36f;
            float availH = card.Height - 38f - 12f;
            float w = (availW - 2f * gap) / 3f;
            float h = (availH - gap) / 2f;

            bool idle = _diagReport == null && !_diagRunning;
            bool cancelled = _diagReport != null && _diagReport.Cancelled;
            for (int i = 0; i < 6; i++)
            {
                DiagLowLatencyResult s = _diagReport != null && _diagReport.LowLatency != null && i < _diagReport.LowLatency.Count
                    ? _diagReport.LowLatency[i] : null;
                if (s != null && s.Category != "游戏") s = LowResultFor("游戏", names[i]);
                string name = s != null && !string.IsNullOrEmpty(s.Name) ? s.Name : names[i];
                string host = s != null && !string.IsNullOrEmpty(s.Host) ? s.Host : hosts[i];
                bool done = s != null && s.Done;
                int success = done ? s.SuccessCount : 0;
                double best = done && success > 0 ? s.BestMs : -1;
                bool pending = _diagRunning && !done;
                bool stopped = !_diagRunning && !idle && !done;

                int col = i % 3, row = i / 3;
                RectangleF tile = new RectangleF(x + col * (w + gap), y + row * (h + gap), w, h);
                using (GraphicsPath gp = GlassUi.Round(tile, 12f))
                {
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(96, 255, 255, 255))) g.FillPath(bg, gp);
                    using (Pen bp = new Pen(Color.FromArgb(45, 100, 116, 139), 1f)) g.DrawPath(bp, gp);
                }
                using (SolidBrush nb = new SolidBrush(Ink))
                    g.DrawString(name, _fSmallB, nb, new PointF(tile.X + 12f, tile.Y + 7f));
                DrawEllipsis(g, host, _fTiny, Muted, new RectangleF(tile.X + 84f, tile.Y + 8f, tile.Width - 96f, 16f), StringAlignment.Far);

                if (done && success > 0 && best > 0)
                {
                    string rating; Color ratingColor; int bars;
                    GameRating(best, success, out rating, out ratingColor, out bars);
                    string val = best >= 100 ? best.ToString("0") : best.ToString("0.0");
                    using (SolidBrush vb = new SolidBrush(Ink))
                        g.DrawString(val, _fEstimate, vb, new PointF(tile.X + 12f, tile.Y + 23f));
                    float tw = 0;
                    try { tw = g.MeasureString(val, _fEstimate).Width; } catch { tw = 38f; }
                    using (SolidBrush ub = new SolidBrush(ratingColor))
                        g.DrawString("ms", _fUnit, ub, new PointF(tile.X + 15f + Math.Min(tw, tile.Width - 48f), tile.Y + 36f));
                    DrawEllipsis(g, rating, _fSmallB, ratingColor, new RectangleF(tile.Right - 86f, tile.Y + 33f, 74f, 18f), StringAlignment.Far);
                    int loss = s.Attempts > 0 ? (int)Math.Round((s.Attempts - success) * 100.0 / s.Attempts) : 0;
                    string detail = "平均 " + Math.Max(0, s.AvgMs).ToString("0.0") + " ms · 抖动 " + Math.Max(0, s.JitterMs).ToString("0.0") + " ms · 失败 " + loss + "%";
                    DrawEllipsis(g, detail, _fTiny, Muted, new RectangleF(tile.X + 12f, tile.Y + 65f, tile.Width - 24f, 16f), StringAlignment.Near);
                }
                else
                {
                    string state;
                    Color sc;
                    if (idle) { state = "待检测"; sc = Muted; }
                    else if (pending) { state = "检测中…"; sc = AccentDeep; }
                    else if (stopped || cancelled) { state = "已停止"; sc = Muted; }
                    else { state = "超时"; sc = Color.FromArgb(255, 185, 28, 28); }
                    using (SolidBrush sb = new SolidBrush(sc))
                        g.DrawString(state, _fSmallB, sb, new PointF(tile.X + 12f, tile.Y + 29f));
                    string sub;
                    if (idle) sub = "点击开始检测";
                    else if (pending) sub = "TCP 443 握手采样中";
                    else if (stopped || cancelled) sub = "检测已停止";
                    else sub = string.IsNullOrEmpty(s.Error) ? "5 次握手均失败 / 不可达" : s.Error;
                    DrawEllipsis(g, sub, _fTiny, Muted, new RectangleF(tile.X + 12f, tile.Y + 65f, tile.Width - 24f, 16f), StringAlignment.Near);
                }
            }
        }

        private void DrawScenariosCard(Graphics g, RectangleF card)
        {
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 55, 7f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("视频 / 直播 / 网页首包时延", _fH2, tb, new PointF(card.X + 18f, card.Y + 8f));
            DrawEllipsis(g, "腾讯视频 / 哔哩哔哩 / 斗鱼 / 虎牙 / 百度 / 淘宝 · HTTPS HEAD 3 次取最快", _fTiny, Muted,
                new RectangleF(card.X + 228f, card.Y + 11f, card.Width - 246f, 16f), StringAlignment.Far);

            string[] cats = new string[] { "视频", "直播", "网页" };
            string[] catSub = new string[] { "流媒体首包", "低延迟直播", "日常网页" };
            string[][] names = new string[][]
            {
                new string[] { "腾讯视频", "哔哩哔哩" },
                new string[] { "斗鱼", "虎牙" },
                new string[] { "百度", "淘宝" }
            };
            string[][] hosts = new string[][]
            {
                new string[] { "v.qq.com", "www.bilibili.com" },
                new string[] { "www.douyu.com", "www.huya.com" },
                new string[] { "www.baidu.com", "www.taobao.com" }
            };
            Color[] catColors = new Color[] { DownBlue, LatColor, UpColor };
            float gap = 8f;
            float availW = card.Width - 36f;
            float colW = (availW - 2f * gap) / 3f;
            float colH = card.Height - 38f - 12f;
            bool idle = _diagReport == null && !_diagRunning;
            bool cancelled = _diagReport != null && _diagReport.Cancelled;

            for (int c = 0; c < 3; c++)
            {
                RectangleF col = new RectangleF(card.X + 18f + c * (colW + gap), card.Y + 38f, colW, colH);
                using (GraphicsPath gp = GlassUi.Round(col, 12f))
                {
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(72, 255, 255, 255))) g.FillPath(bg, gp);
                    using (Pen bp = new Pen(Color.FromArgb(45, 100, 116, 139), 1f)) g.DrawPath(bp, gp);
                }
                using (SolidBrush dot = new SolidBrush(catColors[c])) g.FillEllipse(dot, col.X + 12f, col.Y + 12f, 6f, 6f);
                using (SolidBrush nb = new SolidBrush(Ink))
                    g.DrawString(cats[c], _fSmallB, nb, new PointF(col.X + 23f, col.Y + 5f));
                DrawEllipsis(g, catSub[c], _fTiny, Muted, new RectangleF(col.Right - 96f, col.Y + 8f, 86f, 15f), StringAlignment.Far);
                using (SolidBrush sep = new SolidBrush(Color.FromArgb(38, 100, 116, 139)))
                    g.FillRectangle(sep, col.X + 12f, col.Y + 28f, col.Width - 24f, 1f);

                float rowH = (colH - 32f - 10f - 6f) / 2f;
                for (int j = 0; j < 2; j++)
                {
                    DiagLowLatencyResult s = LowResultFor(cats[c], names[c][j]);
                    string name = names[c][j], host = hosts[c][j];
                    bool done = s != null && s.Done;
                    int success = done ? s.SuccessCount : 0;
                    double best = done && success > 0 ? s.BestMs : -1;
                    bool pending = _diagRunning && !done;
                    bool stopped = !_diagRunning && !idle && !done;
                    RectangleF row = new RectangleF(col.X + 8f, col.Y + 34f + j * (rowH + 6f), col.Width - 16f, rowH);
                    using (GraphicsPath rgp = GlassUi.Round(row, 10f))
                    {
                        using (SolidBrush rbg = new SolidBrush(Color.FromArgb(108, 255, 255, 255))) g.FillPath(rbg, rgp);
                        using (Pen rbp = new Pen(Color.FromArgb(40, 100, 116, 139), 1f)) g.DrawPath(rbp, rgp);
                    }
                    using (SolidBrush nb = new SolidBrush(Ink))
                        g.DrawString(name, _fSmallB, nb, new PointF(row.X + 10f, row.Y + 5f));
                    DrawEllipsis(g, host, _fTiny, Muted, new RectangleF(row.X + 78f, row.Y + 6f, row.Width - 88f, 15f), StringAlignment.Far);

                    if (done && success > 0 && best > 0)
                    {
                        string rating; Color ratingColor; int bars;
                        ScenarioRating(best, success, out rating, out ratingColor, out bars);
                        string val = best >= 100 ? best.ToString("0") : best.ToString("0.0");
                        using (SolidBrush vb = new SolidBrush(Ink))
                            g.DrawString(val, _fMetricSmall, vb, new PointF(row.X + 10f, row.Y + 21f));
                        float tw = 0;
                        try { tw = g.MeasureString(val, _fMetricSmall).Width; } catch { tw = 32f; }
                        using (SolidBrush ub = new SolidBrush(ratingColor))
                            g.DrawString("ms", _fUnit, ub, new PointF(row.X + 13f + Math.Min(tw, row.Width - 56f), row.Y + 31f));
                        DrawEllipsis(g, rating, _fSmallB, ratingColor, new RectangleF(row.Right - 72f, row.Y + 29f, 62f, 17f), StringAlignment.Far);
                        string detail = "平均 " + Math.Max(0, s.AvgMs).ToString("0.0") + " · 抖动 " + Math.Max(0, s.JitterMs).ToString("0.0") + " ms · " + success + "/" + s.Attempts + " 成功";
                        DrawEllipsis(g, detail, _fTiny, Muted, new RectangleF(row.X + 10f, row.Y + 47f, row.Width - 20f, 15f), StringAlignment.Near);
                    }
                    else
                    {
                        string state;
                        Color sc;
                        if (idle) { state = "待检测"; sc = Muted; }
                        else if (pending) { state = "检测中…"; sc = AccentDeep; }
                        else if (stopped || cancelled) { state = "已停止"; sc = Muted; }
                        else { state = "超时"; sc = Color.FromArgb(255, 185, 28, 28); }
                        using (SolidBrush sb = new SolidBrush(sc))
                            g.DrawString(state, _fSmallB, sb, new PointF(row.X + 10f, row.Y + 25f));
                        string sub = idle ? "点击开始检测" : (pending ? "HTTPS HEAD 采样中" : (stopped || cancelled ? "检测已停止" : (string.IsNullOrEmpty(s.Error) ? "3 次均超时 / 不可达" : s.Error)));
                        DrawEllipsis(g, sub, _fTiny, Muted, new RectangleF(row.X + 10f, row.Y + 47f, row.Width - 20f, 15f), StringAlignment.Near);
                    }
                }
            }
        }

        private void DrawDiagFooter(Graphics g)
        {
            RectangleF sb = DiagStartRect;
            bool startHover = _hoverKey == "diagstart";
            bool startPressed = _pressedKey == "diagstart";
            string startText = _diagRunning
                ? (_diagStopRequested ? "正在停止…" : "停止检测")
                : (_diagReport != null && _diagReport.Done ? "重新检测" : "开始检测");
            Color c1 = _diagRunning ? Color.FromArgb(239, 68, 68) : Accent;
            Color c2 = _diagRunning ? Color.FromArgb(220, 38, 38) : AccentDeep;
            DrawPillButton(g, sb, startText, c1, c2, startHover, startPressed, true);

            if (_diagReport != null && _diagReport.Done)
            {
                RectangleF cb = DiagCopyRect;
                DrawPillButton(g, cb, _diagCopied ? "已复制报告" : "复制报告", Color.FromArgb(240, 255, 255, 255), Color.FromArgb(230, 255, 255, 255),
                    _hoverKey == "diagcopy", _pressedKey == "diagcopy", false);
            }

            using (SolidBrush hint = new SolidBrush(Muted))
                g.DrawString(_pageLow
                    ? "游戏 / 视频 / 直播 / 网页低时延 · TCP 握手与首包采样"
                    : "IPv4 / IPv6 双栈 · 连接质量评分 · 常用服务时延", _fSmall, hint, new PointF(26f, H - 52f));
            using (SolidBrush hint2 = new SolidBrush(Color.FromArgb(185, 71, 85, 105)))
                g.DrawString("HTTPS / TLS 1.2+ 证书校验 · 游戏 TCP 443 握手 · 仅公开探测接口 · 不上报设备信息", _fTiny, hint2, new PointF(26f, H - 30f));
        }

        // ------------------------------------------------------------------ 底部按钮与提示

        private void DrawFooter(Graphics g)
        {
            RectangleF sb = StartRect;
            bool startHover = _hoverKey == "start";
            bool startPressed = _pressedKey == "start";
            string startText = _running ? "停止测速" : (_done || _error.Length > 0 ? "重新测速" : "开始测速");
            Color c1 = _running ? Color.FromArgb(239, 68, 68) : Accent;
            Color c2 = _running ? Color.FromArgb(220, 38, 38) : AccentDeep;
            DrawPillButton(g, sb, startText, c1, c2, startHover, startPressed, true);

            if (_done && _result != null)
            {
                RectangleF cb = CopyRect;
                DrawPillButton(g, cb, _copied ? "已复制结果" : "复制结果", Color.FromArgb(240, 255, 255, 255), Color.FromArgb(230, 255, 255, 255),
                    _hoverKey == "copy", _pressedKey == "copy", false);
            }
            RectangleF hb = HistoryButtonRect;
            bool histHover = _hoverKey == "histbtn";
            using (GraphicsPath hp = GlassUi.Round(hb, hb.Height / 2f))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(histHover ? 235 : 170, 255, 255, 255))) g.FillPath(b, hp);
                using (Pen p = new Pen(Color.FromArgb(histHover ? 150 : 90, 100, 116, 139), 1f)) g.DrawPath(p, hp);
            }
            using (StringFormat sf = CenterFormat(true))
            using (SolidBrush tb = new SolidBrush(SoftInk))
                g.DrawString("测速历史", _fTinyB, tb, hb, sf);
            if (_historyCount > 0)
            {
                string badge = _historyCount > 99 ? "99+" : _historyCount.ToString();
                float bw = badge.Length >= 3 ? 26f : (badge.Length == 2 ? 18f : 15f);
                RectangleF br = new RectangleF(hb.Right - bw - 3f, hb.Y - 3f, bw, 15f);
                using (GraphicsPath bgp = GlassUi.Round(br, 7.5f))
                using (SolidBrush bb = new SolidBrush(Accent))
                    g.FillPath(bb, bgp);
                using (StringFormat bf = CenterFormat(true))
                using (SolidBrush bt = new SolidBrush(Color.White))
                    g.DrawString(badge, _fBadge, bt, br, bf);
            }
            RectangleF gb = GuideRect;
            bool guideHover = _hoverKey == "guide";
            using (GraphicsPath gp = GlassUi.Round(gb, gb.Height / 2f))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(guideHover ? 235 : 170, 255, 255, 255))) g.FillPath(b, gp);
                using (Pen p = new Pen(Color.FromArgb(guideHover ? 150 : 90, 100, 116, 139), 1f)) g.DrawPath(p, gp);
            }
            using (StringFormat sf = CenterFormat(true))
            using (SolidBrush tb = new SolidBrush(SoftInk))
                g.DrawString("测速指南", _fTinyB, tb, gb, sf);

            using (SolidBrush hint = new SolidBrush(Muted))
                g.DrawString("测速节点：信通院官方节点 + 测速网多节点", _fSmall, hint, new PointF(26f, H - 52f));
            using (SolidBrush hint2 = new SolidBrush(Color.FromArgb(185, 71, 85, 105)))
                g.DrawString("Esc 关闭 · 回车开始/停止 · 自动选择最优节点", _fTiny, hint2, new PointF(26f, H - 30f));
        }

        private void DrawPillButton(Graphics g, RectangleF r, string text, Color c1, Color c2, bool hover, bool pressed, bool primary)
        {
            RectangleF rr = pressed ? new RectangleF(r.X, r.Y + 1f, r.Width, r.Height - 1f) : r;
            using (GraphicsPath gp = GlassUi.Round(rr, rr.Height / 2f))
            {
                if (primary)
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(rr, Lighten(c1, hover ? 0.12f : 0f), Lighten(c2, hover ? 0.06f : 0f), 45f))
                        g.FillPath(b, gp);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(hover ? 245 : 214, c1)))
                        g.FillPath(b, gp);
                    using (Pen p = new Pen(Color.FromArgb(110, AccentDeep), 1.1f)) g.DrawPath(p, gp);
                }
                using (Pen edge = new Pen(primary ? Color.FromArgb(85, 255, 255, 255) : Color.FromArgb(90, 255, 255, 255), 1f))
                    g.DrawPath(edge, gp);
            }
            using (StringFormat sf = CenterFormat(true))
            using (SolidBrush tb = new SolidBrush(primary ? Color.White : AccentDeep))
                g.DrawString(text, _fButton, tb, rr, sf);
        }

        private static Color Lighten(Color c, float t)
        {
            if (t <= 0f) return c;
            return Color.FromArgb(c.A, (int)Math.Min(255, c.R + (255 - c.R) * t), (int)Math.Min(255, c.G + (255 - c.G) * t), (int)Math.Min(255, c.B + (255 - c.B) * t));
        }

        // ------------------------------------------------------------------ 节点面板

        private void DrawNodePicker(Graphics g)
        {
            RectangleF full = new RectangleF(0, 0, W, H);
            using (SolidBrush veil = new SolidBrush(Color.FromArgb(118, 15, 23, 42)))
                g.FillRectangle(veil, full);

            RectangleF p = PickerPanelRect;
            using (GraphicsPath panel = GlassUi.Round(p, 20f))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(248, 248, 251, 255)))
                    g.FillPath(b, panel);
                using (Pen edge = new Pen(Color.FromArgb(190, 255, 255, 255), 1.4f))
                    g.DrawPath(edge, panel);
                using (Pen outline = new Pen(Color.FromArgb(70, Accent), 1f))
                    g.DrawPath(outline, panel);
            }

            float x = p.X + 20f;
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("选择测速节点", _fH2, tb, new PointF(x, p.Y + 14f));
            CaictNodeSelection infoSel = _pickerSelection != null ? _pickerSelection : _lastSelection;
            bool pickerCn = SpeedTestCnCatalog.IsSpeedTestCnSelection(infoSel);
            string sub;
            if (_pickerLoading) sub = "正在识别本机线路并探测信通院 / 测速网候选节点…";
            else if (infoSel != null && !string.IsNullOrEmpty(infoSel.Ip))
                sub = "本机 " + infoSel.Ip + " · " + infoSel.Province + " " + infoSel.City + " " + infoSel.Oper
                    + (pickerCn ? " · 测速网节点延迟 + 预筛排序" : " · 归属分档 + HTTP 首包延迟排序");
            else sub = "信通院官方节点优先，官方不可用时自动切换到测速网多节点";
            DrawEllipsis(g, sub, _fSmall, Muted, new RectangleF(x, p.Y + 40f, p.Width - 78f, 20f), StringAlignment.Near);

            RectangleF cr = PickerCloseRect;
            bool closeHover = _hoverKey == "pickerclose" || _pressedKey == "pickerclose";
            using (GraphicsPath cp = GlassUi.Round(cr, cr.Width / 2f))
            using (SolidBrush cb = new SolidBrush(Color.FromArgb(closeHover ? 230 : 180, 226, 232, 240)))
                g.FillPath(cb, cp);
            using (Pen xp = new Pen(Color.FromArgb(255, 51, 65, 85), 1.8f))
            {
                xp.StartCap = LineCap.Round; xp.EndCap = LineCap.Round;
                float cx = cr.X + cr.Width / 2f, cy = cr.Y + cr.Height / 2f;
                g.DrawLine(xp, cx - 5f, cy - 5f, cx + 5f, cy + 5f);
                g.DrawLine(xp, cx + 5f, cy - 5f, cx - 5f, cy + 5f);
            }

            if (_pickerLoading)
            {
                RectangleF titleBox = new RectangleF(p.X + 30f, p.Y + 206f, p.Width - 60f, 34f);
                using (SolidBrush b = new SolidBrush(SoftInk))
                using (StringFormat sf = CenterFormat(true))
                    g.DrawString("正在探测信通院 / 测速网候选节点…", _fH2, b, titleBox, sf);
                using (SolidBrush b2 = new SolidBrush(Muted))
                using (StringFormat sf2 = CenterFormat(true))
                    g.DrawString("官方节点按归属分档 + HTTP 首包探测；官方不可用时切换测速网加密接口多节点。", _fSmall, b2,
                        new RectangleF(p.X + 36f, p.Y + 250f, p.Width - 72f, 24f), sf2);
                return;
            }

            DrawPickerRow(g, 0, null, true, _pref == null || !_pref.IsManual);
            int cnt = _pickerSelection != null && _pickerSelection.Candidates != null ? Math.Min(8, _pickerSelection.Candidates.Count) : 0;
            for (int i = 0; i < cnt; i++)
            {
                CaictNode n = _pickerSelection.Candidates[i];
                bool selected = _pref != null && _pref.IsManual
                    && string.Equals(_pref.Host, n.Host, StringComparison.OrdinalIgnoreCase) && _pref.Port == n.Port
                    && (_pref.IsSpeedTestCn == n.IsSpeedTestCn);
                DrawPickerRow(g, i + 1, n, false, selected);
            }
            if (_pickerError.Length > 0 && cnt == 0)
            {
                using (SolidBrush eb = new SolidBrush(Color.FromArgb(255, 185, 28, 28)))
                using (StringFormat sf = new StringFormat { Trimming = StringTrimming.Word })
                    g.DrawString("节点探测失败：" + _pickerError + "。可检查网络后重新打开本面板。", _fBody, eb,
                        new RectangleF(p.X + 28f, p.Y + 130f, p.Width - 56f, 80f), sf);
            }
            using (SolidBrush fb = new SolidBrush(Muted))
            using (StringFormat sf = CenterFormat(true))
                g.DrawString("最多 8 个候选 · 官方优先 / 测速网备选 · TLS 1.2 · AES/HMAC 加密 · Esc 返回", _fTiny, fb,
                    new RectangleF(p.X + 12f, p.Bottom - 30f, p.Width - 24f, 20f), sf);
        }

        private void DrawPickerRow(Graphics g, int rowIndex, CaictNode node, bool autoRow, bool selected)
        {
            RectangleF r = PickerRowRect(rowIndex);
            string key = "pick:" + rowIndex;
            bool hover = _hoverKey == key;
            bool pressed = _pressedKey == key;
            if (pressed) r = new RectangleF(r.X, r.Y + 1f, r.Width, r.Height - 1f);
            using (GraphicsPath gp = GlassUi.Round(r, 12f))
            {
                Color bg = selected ? Color.FromArgb(58, Accent) : (hover ? Color.FromArgb(34, Accent) : Color.FromArgb(150, 255, 255, 255));
                using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, gp);
                using (Pen pen = new Pen(Color.FromArgb(selected ? 175 : (hover ? 120 : 55), selected || hover ? Accent : Color.FromArgb(100, 116, 139)), selected ? 1.3f : 1f))
                    g.DrawPath(pen, gp);
            }
            float x = r.X + 14f;
            if (selected)
            {
                using (SolidBrush dot = new SolidBrush(Accent)) g.FillEllipse(dot, x - 5f, r.Y + 16f, 7f, 7f);
                x += 5f;
            }
            if (autoRow)
            {
                using (SolidBrush tb = new SolidBrush(Ink))
                    g.DrawString("自动选择最优节点（信通院官方优先 + 测速网多节点）", _fSmallB, tb, new PointF(x, r.Y + 5f));
                DrawEllipsis(g, "官方：归属分档 + HTTP 首包；不可用时测速网：延迟探测 + 1 秒下载预筛", _fTiny, Muted,
                    new RectangleF(x, r.Y + 23f, r.Width - 100f, 15f), StringAlignment.Near);
                if (selected)
                    DrawEllipsis(g, "当前使用", _fTiny, AccentDeep, new RectangleF(r.Right - 84f, r.Y + 12f, 72f, 16f), StringAlignment.Far);
                return;
            }
            if (node == null) return;
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString(node.DisplayName, _fSmallB, tb, new PointF(x, r.Y + 5f));
            string detail = node.RegionText;
            if (node.IsSpeedTestCn)
            {
                if (node.HttpPingMs >= 0) detail += (detail.Length > 0 ? " · " : "") + "响应 " + node.HttpPingMs + "ms";
                if (node.PreScreenMbps > 0) detail += " · 预筛 " + node.PreScreenMbps.ToString("0.0") + " Mbps";
            }
            else if (node.TcpPingMs >= 0 || node.HttpPingMs >= 0)
                detail += " · TCP " + (node.TcpPingMs >= 0 ? node.TcpPingMs + "ms" : "--") + " / HTTP " + (node.HttpPingMs >= 0 ? node.HttpPingMs + "ms" : "--");
            DrawEllipsis(g, detail, _fTiny, Muted, new RectangleF(x, r.Y + 23f, r.Width - 104f, 15f), StringAlignment.Near);
            Color pingColor;
            if (node.PingMs <= 20) pingColor = Color.FromArgb(255, 21, 128, 61);
            else if (node.PingMs <= 50) pingColor = AccentDeep;
            else pingColor = Color.FromArgb(255, 180, 83, 9);
            string pingText = node.PingMs >= 0 ? node.PingMs + " ms" : "--";
            DrawEllipsis(g, pingText, _fSmallB, pingColor, new RectangleF(r.Right - 86f, r.Y + 6f, 74f, 20f), StringAlignment.Far);
            DrawEllipsis(g, node.HttpPingMs >= 0 ? "HTTP 首包" : "TCP 结果", _fTiny, Muted, new RectangleF(r.Right - 86f, r.Y + 23f, 74f, 14f), StringAlignment.Far);
        }

        // ------------------------------------------------------------------ 测速历史面板

        private static Color DownloadColorForValue(double d)
        {
            if (d <= 0.0001 || d < 15) return DownRed;
            if (d < 50) return DownAmber;
            return DownBlue;
        }

        private static string FormatHistoryMetric(double v, bool speed)
        {
            if (v <= 0.0001) return "--";
            if (speed) return FormatSpeed(v);
            return v >= 100 ? v.ToString("0") : v.ToString("0.0");
        }

        private void DrawHistoryPanel(Graphics g)
        {
            RectangleF full = new RectangleF(0, 0, W, H);
            using (SolidBrush veil = new SolidBrush(Color.FromArgb(118, 15, 23, 42)))
                g.FillRectangle(veil, full);
            RectangleF p = HistoryPanelRect;
            using (GraphicsPath panel = GlassUi.Round(p, 20f))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(248, 248, 251, 255)))
                    g.FillPath(b, panel);
                using (Pen edge = new Pen(Color.FromArgb(190, 255, 255, 255), 1.4f))
                    g.DrawPath(edge, panel);
                using (Pen outline = new Pen(Color.FromArgb(70, Accent), 1f))
                    g.DrawPath(outline, panel);
            }

            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("测速历史与分析", _fGuideTitle, tb, new PointF(p.X + 22f, p.Y + 11f));
            string sub = _history.Count == 0
                ? "暂无测速记录 · 完成测速后自动保存汇总结果与速度曲线 · 本地 AES-256 加密"
                : "已保存 " + _history.Count + " 条（最多 " + SpeedTestHistory.MaxRecords + " 条）· 本地 AES-256 加密 · 点击左侧记录回看当时结果与分析";
            DrawEllipsis(g, sub, _fSmall, Muted, new RectangleF(p.X + 22f, p.Y + 36f, p.Width - 78f, 18f), StringAlignment.Near);

            RectangleF cr = HistoryCloseRect;
            bool closeHover = _hoverKey == "histclose";
            using (GraphicsPath cp = GlassUi.Round(cr, cr.Width / 2f))
            using (SolidBrush cb = new SolidBrush(Color.FromArgb(closeHover ? 230 : 180, 226, 232, 240)))
                g.FillPath(cb, cp);
            using (Pen xp = new Pen(Color.FromArgb(255, 51, 65, 85), 1.8f))
            {
                xp.StartCap = LineCap.Round; xp.EndCap = LineCap.Round;
                float cx = cr.X + cr.Width / 2f, cy = cr.Y + cr.Height / 2f;
                g.DrawLine(xp, cx - 5f, cy - 5f, cx + 5f, cy + 5f);
                g.DrawLine(xp, cx + 5f, cy - 5f, cx - 5f, cy + 5f);
            }

            SpeedHistoryOverview ov = SpeedTestHistory.BuildOverview(_history);
            string rn = ov.RecentCount > 0 ? ("近 " + ov.RecentCount + " 次") : "近期";
            Color neutral = Color.FromArgb(148, 163, 184);
            DrawHistoryStatCard(g, HistoryStatRect(0), rn + "平均下载",
                ov.Count > 0 ? FormatSpeed(ov.RecentAvgDownload) : "--", "Mbps", "", ov.Count > 0 ? DownloadColorForValue(ov.RecentAvgDownload) : neutral);
            DrawHistoryStatCard(g, HistoryStatRect(1), "历史最佳下载",
                ov.Count > 0 ? FormatSpeed(ov.BestDownload) : "--", "Mbps", ov.BestTime, ov.Count > 0 ? DownloadColorForValue(ov.BestDownload) : neutral);
            DrawHistoryStatCard(g, HistoryStatRect(2), rn + "平均上传",
                ov.Count > 0 ? FormatSpeed(ov.RecentAvgUpload) : "--", "Mbps", "", ov.Count > 0 ? UpColor : neutral);
            DrawHistoryStatCard(g, HistoryStatRect(3), rn + "平均延迟",
                ov.Count > 0 ? FormatHistoryMetric(ov.RecentAvgPing, false) : "--", "ms", "", ov.Count > 0 ? LatColor : neutral);

            // 左侧列表
            DrawEllipsis(g, "测速记录（最新在前）", _fSmallB, Ink, new RectangleF(p.X + 16f, p.Y + 138f, 230f, 18f), StringAlignment.Near);
            if (_history.Count == 0)
            {
                RectangleF er = new RectangleF(p.X + 14f, p.Y + 164f, 306f, 373f);
                using (GraphicsPath ep = GlassUi.Round(er, 14f))
                {
                    using (SolidBrush eb = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) g.FillPath(eb, ep);
                    using (Pen epn = new Pen(Color.FromArgb(60, 100, 116, 139), 1f))
                    {
                        epn.DashStyle = DashStyle.Dash;
                        g.DrawPath(epn, ep);
                    }
                }
                float ecx = er.X + er.Width / 2f, ecy = er.Y + 138f;
                using (SolidBrush ib = new SolidBrush(Color.FromArgb(28, Accent))) g.FillEllipse(ib, ecx - 27f, ecy - 27f, 54f, 54f);
                using (Pen ring = new Pen(Color.FromArgb(210, Accent), 2f)) g.DrawEllipse(ring, ecx - 13f, ecy - 13f, 26f, 26f);
                using (Pen hand = new Pen(Color.FromArgb(230, Accent), 2f))
                {
                    hand.StartCap = LineCap.Round; hand.EndCap = LineCap.Round;
                    g.DrawLine(hand, ecx, ecy, ecx, ecy - 7f);
                    g.DrawLine(hand, ecx, ecy, ecx + 6f, ecy + 3f);
                }
                using (SolidBrush tb3 = new SolidBrush(Ink))
                using (StringFormat sf = CenterFormat(true))
                    g.DrawString("暂无测速记录", _fH2, tb3, new RectangleF(er.X + 16f, er.Y + 178f, er.Width - 32f, 26f), sf);
                using (SolidBrush mb2 = new SolidBrush(Muted))
                using (StringFormat sf = CenterFormat(true))
                {
                    g.DrawString("完成一次测速后，结果与速度曲线会自动保存在这里", _fSmall, mb2, new RectangleF(er.X + 16f, er.Y + 216f, er.Width - 32f, 22f), sf);
                    g.DrawString("可回看当时指标与节点，并对比历史均值与排名", _fTiny, mb2, new RectangleF(er.X + 16f, er.Y + 242f, er.Width - 32f, 18f), sf);
                }
            }
            else
            {
                for (int i = 0; i < HistoryPageSize; i++)
                {
                    int idx = _historyPage * HistoryPageSize + i;
                    if (idx >= _history.Count) break;
                    DrawHistoryRow(g, HistoryRowRect(i), idx);
                }
                int pages = HistoryPageCount();
                DrawHistoryPagingButton(g, HistoryPrevRect, "上一页", "histprev", _historyPage > 0);
                DrawHistoryPagingButton(g, HistoryNextRect, "下一页", "histnext", _historyPage + 1 < pages);
                DrawEllipsis(g, "第 " + (_historyPage + 1) + " / " + pages + " 页 · 共 " + _history.Count + " 条", _fTiny, Muted,
                    new RectangleF(HistoryPrevRect.Right + 4f, HistoryPrevRect.Y, HistoryNextRect.X - HistoryPrevRect.Right - 8f, HistoryPrevRect.Height), StringAlignment.Center);
            }

            // 右侧详情
            RectangleF dr = HistoryDetailRect;
            using (GraphicsPath dp = GlassUi.Round(dr, 14f))
            {
                using (SolidBrush db = new SolidBrush(Color.FromArgb(150, 255, 255, 255))) g.FillPath(db, dp);
                using (Pen pen = new Pen(Color.FromArgb(65, 100, 116, 139), 1f)) g.DrawPath(pen, dp);
            }
            if (_historySelected >= 0 && _historySelected < _history.Count)
                DrawHistoryDetail(g, dr, _history[_historySelected]);
            else
            {
                using (SolidBrush tb2 = new SolidBrush(Ink))
                using (StringFormat sf = CenterFormat(true))
                    g.DrawString("还没有测速记录", _fH2, tb2, new RectangleF(dr.X + 20f, dr.Y + 150f, dr.Width - 40f, 24f), sf);
                using (SolidBrush mb = new SolidBrush(Muted))
                using (StringFormat sf = CenterFormat(true))
                {
                    g.DrawString("完成一次测速后，会自动保存当时结果、节点信息与速度曲线", _fSmall, mb, new RectangleF(dr.X + 24f, dr.Y + 182f, dr.Width - 48f, 22f), sf);
                    g.DrawString("可随时回看下载/上传/延迟/抖动，并对比历史均值与排名", _fTiny, mb, new RectangleF(dr.X + 24f, dr.Y + 206f, dr.Width - 48f, 18f), sf);
                }
            }

            using (SolidBrush fb = new SolidBrush(Muted))
            using (StringFormat sf = CenterFormat(true))
            {
                string foot = _history.Count == 0
                    ? "完成测速后会自动保存在本机（AES-256 加密），最多保留最近 " + SpeedTestHistory.MaxRecords + " 条"
                    : "滚轮或 ↑ ↓ 切换记录 · 点击面板外任意位置或按 Esc 返回";
                g.DrawString(foot, _fTiny, fb, new RectangleF(p.X + 16f, p.Bottom - 23f, p.Width - 32f, 18f), sf);
            }
        }

        private void DrawHistoryStatCard(Graphics g, RectangleF r, string label, string value, string unit, string sub, Color accent)
        {
            using (GraphicsPath gp = GlassUi.Round(r, 12f))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(158, 255, 255, 255))) g.FillPath(b, gp);
                using (Pen p = new Pen(Color.FromArgb(65, 100, 116, 139), 1f)) g.DrawPath(p, gp);
            }
            using (SolidBrush db = new SolidBrush(accent)) g.FillEllipse(db, r.X + 12f, r.Y + 12f, 6f, 6f);
            DrawEllipsis(g, label, _fTiny, Muted, new RectangleF(r.X + 22f, r.Y + 6f, r.Width - 30f, 16f), StringAlignment.Near);
            Color vc = value == "--" ? Color.FromArgb(160, 100, 116, 139) : Ink;
            using (SolidBrush vb = new SolidBrush(vc))
                g.DrawString(value, _fMetricSmall, vb, new PointF(r.X + 12f, r.Y + 20f));
            float tw = 0;
            try { tw = g.MeasureString(value, _fMetricSmall).Width; } catch { tw = 60f; }
            using (SolidBrush ub = new SolidBrush(Muted))
                g.DrawString(unit, _fUnit, ub, new PointF(r.X + 14f + Math.Min(tw, r.Width - 48f), r.Y + 32f));
            if (!string.IsNullOrEmpty(sub))
                DrawEllipsis(g, sub, _fTiny, Muted, new RectangleF(r.X + 14f, r.Y + 44f, r.Width - 26f, 14f), StringAlignment.Near);
        }

        private void DrawHistoryRow(Graphics g, RectangleF r, int index)
        {
            SpeedTestRecord rec = _history[index];
            if (rec == null) return;
            string key = "hist:" + index;
            bool selected = index == _historySelected;
            bool hover = _hoverKey == key || _pressedKey == key;
            using (GraphicsPath gp = GlassUi.Round(r, 12f))
            {
                Color bg = selected ? Color.FromArgb(54, Accent) : (hover ? Color.FromArgb(32, Accent) : Color.FromArgb(140, 255, 255, 255));
                using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, gp);
                using (Pen pen = new Pen(Color.FromArgb(selected ? 175 : (hover ? 115 : 50), selected || hover ? Accent : Color.FromArgb(100, 116, 139)), selected ? 1.3f : 1f))
                    g.DrawPath(pen, gp);
            }
            float x = r.X + 12f;
            if (selected)
            {
                using (SolidBrush dot = new SolidBrush(Accent)) g.FillEllipse(dot, r.X + 3f, r.Y + 25f, 5f, 5f);
            }
            DrawEllipsis(g, rec.ShortTime, _fSmallB, Ink, new RectangleF(x, r.Y + 5f, 145f, 18f), StringAlignment.Near);
            DrawEllipsis(g, rec.NodeAuto ? "自动优选" : "手动指定", _fTiny, Muted, new RectangleF(r.Right - 78f, r.Y + 6f, 66f, 16f), StringAlignment.Far);
            string up = rec.UploadFailed ? "失败" : FormatSpeed(rec.UploadMbps);
            string ping = rec.PingMs > 0.0001 ? rec.PingMs.ToString("0.0") : "--";
            string line2 = "↓ " + FormatSpeed(rec.DownloadMbps) + "   ↑ " + up + " Mbps  ·  延迟 " + ping + " ms";
            DrawEllipsis(g, line2, _fTiny, SoftInk, new RectangleF(x, r.Y + 22f, r.Width - 24f, 16f), StringAlignment.Near);
            string net = string.IsNullOrEmpty(rec.NetworkName) ? "当前网络" : rec.NetworkName;
            string node = !string.IsNullOrEmpty(rec.NodeLocation) ? rec.NodeLocation : (string.IsNullOrEmpty(rec.NodeName) ? rec.Server : rec.NodeName);
            DrawEllipsis(g, net + (string.IsNullOrEmpty(node) ? "" : " · " + node), _fTiny, Muted, new RectangleF(x, r.Y + 38f, r.Width - 24f, 15f), StringAlignment.Near);
        }

        private void DrawHistoryPagingButton(Graphics g, RectangleF r, string text, string key, bool enabled)
        {
            bool hover = enabled && _hoverKey == key;
            bool pressed = enabled && _pressedKey == key;
            RectangleF rr = pressed ? new RectangleF(r.X, r.Y + 1f, r.Width, r.Height - 1f) : r;
            using (GraphicsPath gp = GlassUi.Round(rr, r.Height / 2f))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(enabled ? (hover ? 220 : 160) : 80, 255, 255, 255))) g.FillPath(b, gp);
                using (Pen p = new Pen(Color.FromArgb(enabled ? 100 : 40, enabled ? Accent : Color.FromArgb(100, 116, 139)), 1f)) g.DrawPath(p, gp);
            }
            using (StringFormat sf = CenterFormat(true))
            using (SolidBrush tb = new SolidBrush(enabled ? AccentDeep : Color.FromArgb(150, 100, 116, 139)))
                g.DrawString(text, _fTinyB, tb, rr, sf);
        }

        private void DrawHistoryDetail(Graphics g, RectangleF dr, SpeedTestRecord rec)
        {
            SpeedHistoryAnalysis an = SpeedTestHistory.Analyze(rec, _history);
            float x = dr.X + 16f, w = dr.Width - 32f;
            DrawEllipsis(g, rec.FullTimeText, _fH2, Ink, new RectangleF(x, dr.Y + 10f, w - 78f, 22f), StringAlignment.Near);
            // 自动/手动标签
            RectangleF chip = new RectangleF(dr.Right - 16f - 68f, dr.Y + 12f, 68f, 20f);
            using (GraphicsPath cgp = GlassUi.Round(chip, 10f))
            using (SolidBrush cbg = new SolidBrush(Color.FromArgb(34, Accent)))
                g.FillPath(cbg, cgp);
            using (StringFormat csf = CenterFormat(true))
            using (SolidBrush ctb = new SolidBrush(AccentDeep))
                g.DrawString(rec.NodeAuto ? "自动优选" : "手动指定", _fTinyB, ctb, chip, csf);

            string grade = string.IsNullOrEmpty(rec.Grade) ? "未评级" : rec.Grade;
            DrawEllipsis(g, "评级：" + grade, _fTinyB, SoftInk, new RectangleF(x, dr.Y + 34f, w, 16f), StringAlignment.Near);
            string net = string.IsNullOrEmpty(rec.NetworkName) ? "当前网络" : rec.NetworkName;
            string node = !string.IsNullOrEmpty(rec.NodeName) ? rec.NodeName : rec.Server;
            if (!string.IsNullOrEmpty(rec.NodeLocation)) node += " · " + rec.NodeLocation;
            DrawEllipsis(g, "网络：" + net + "  ·  节点：" + node, _fTiny, Muted, new RectangleF(x, dr.Y + 50f, w, 16f), StringAlignment.Near);

            // 四个指标
            float my = dr.Y + 72f, mh = 56f, gap = 7f;
            float cw = (w - 3f * gap) / 4f;
            double ul = rec.UploadFailed ? 0 : rec.UploadMbps;
            DrawHistoryMetricCard(g, new RectangleF(x, my, cw, mh), "下载", FormatHistoryMetric(rec.DownloadMbps, true),
                "Mbps", DownloadColorForValue(rec.DownloadMbps));
            DrawHistoryMetricCard(g, new RectangleF(x + (cw + gap), my, cw, mh), "上传",
                rec.UploadFailed ? "--" : FormatHistoryMetric(ul, true), rec.UploadFailed ? "不可用" : "Mbps",
                rec.UploadFailed ? Muted : UpColor);
            DrawHistoryMetricCard(g, new RectangleF(x + 2f * (cw + gap), my, cw, mh), "延迟",
                FormatHistoryMetric(rec.PingMs, false), "ms", LatColor);
            DrawHistoryMetricCard(g, new RectangleF(x + 3f * (cw + gap), my, cw, mh), "抖动",
                FormatHistoryMetric(rec.JitterMs, false), "ms", JitColor);

            // 当时保存的下载/上传曲线
            float cy = dr.Y + 136f, ch = 92f, cgap = 8f;
            float ccw = (w - cgap) / 2f;
            DrawHistoryCurveCard(g, new RectangleF(x, cy, ccw, ch), "下载走势", rec.DownCurve, rec.DownloadMbps,
                DownloadColorForValue(rec.DownloadMbps), false, false);
            DrawHistoryCurveCard(g, new RectangleF(x + ccw + cgap, cy, ccw, ch), "上传走势", rec.UpCurve, ul,
                UpColor, rec.UploadFailed, true);

            // 当时结果分析
            RectangleF ar = new RectangleF(x, dr.Y + 236f, w, 142f);
            using (GraphicsPath agp = GlassUi.Round(ar, 11f))
            {
                using (SolidBrush ab = new SolidBrush(Color.FromArgb(52, Accent))) g.FillPath(ab, agp);
                using (Pen ap = new Pen(Color.FromArgb(70, Accent), 1f)) g.DrawPath(ap, agp);
            }
            float ax = ar.X + 12f, aw = ar.Width - 24f;
            using (SolidBrush hb = new SolidBrush(AccentDeep))
                g.DrawString("当时结果分析", _fTinyB, hb, new PointF(ax, ar.Y + 7f));
            DrawEllipsis(g, an.Headline, _fTinyB, Ink, new RectangleF(ax, ar.Y + 23f, aw, 16f), StringAlignment.Near);
            DrawEllipsis(g, an.ComparePrevText, _fTiny, SoftInk, new RectangleF(ax, ar.Y + 40f, aw, 15f), StringAlignment.Near);
            DrawEllipsis(g, an.CompareRecentText, _fTiny, SoftInk, new RectangleF(ax, ar.Y + 55f, aw, 15f), StringAlignment.Near);
            DrawEllipsis(g, an.StabilityText, _fTiny, SoftInk, new RectangleF(ax, ar.Y + 70f, aw, 15f), StringAlignment.Near);
            string advice = string.IsNullOrEmpty(rec.Advice) ? "（该记录没有保存当时建议）" : rec.Advice;
            using (SolidBrush ab2 = new SolidBrush(Muted))
            using (StringFormat asf = new StringFormat { Trimming = StringTrimming.Word })
                g.DrawString("当时结论：" + advice, _fTiny, ab2, new RectangleF(ax, ar.Y + 88f, aw, ar.Height - 94f), asf);

            // 底部：保存说明 + 复制按钮
            DrawEllipsis(g, "本地加密保存 · 最多 " + SpeedTestHistory.MaxRecords + " 条", _fTiny, Muted,
                new RectangleF(x, dr.Bottom - 27f, w - 108f, 16f), StringAlignment.Near);
            RectangleF cb = HistoryCopyRect;
            DrawPillButton(g, cb, _historyCopied ? "已复制" : "复制记录", Color.FromArgb(240, 255, 255, 255), Color.FromArgb(230, 255, 255, 255),
                _hoverKey == "histcopy", _pressedKey == "histcopy", false);
        }

        private void DrawHistoryMetricCard(Graphics g, RectangleF r, string label, string value, string unit, Color accent)
        {
            using (GraphicsPath gp = GlassUi.Round(r, 10f))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(165, 255, 255, 255))) g.FillPath(b, gp);
                using (Pen p = new Pen(Color.FromArgb(55, 100, 116, 139), 1f)) g.DrawPath(p, gp);
            }
            using (SolidBrush db = new SolidBrush(accent)) g.FillEllipse(db, r.X + 9f, r.Y + 10f, 5f, 5f);
            using (SolidBrush lb = new SolidBrush(Muted))
                g.DrawString(label, _fTiny, lb, new PointF(r.X + 18f, r.Y + 5f));
            Color vc = value == "--" ? Color.FromArgb(160, 100, 116, 139) : Ink;
            using (SolidBrush vb = new SolidBrush(vc))
                g.DrawString(value, _fMetricSmall, vb, new PointF(r.X + 8f, r.Y + 20f));
            float tw = 0;
            try { tw = g.MeasureString(value, _fMetricSmall).Width; } catch { tw = 42f; }
            using (SolidBrush ub = new SolidBrush(accent))
                g.DrawString(unit, _fUnit, ub, new PointF(r.X + 11f + Math.Min(tw, r.Width - 42f), r.Y + 32f));
        }

        private void DrawHistoryCurveCard(Graphics g, RectangleF r, string label, List<double[]> curve, double finalValue, Color color, bool failed, bool upload)
        {
            using (GraphicsPath gp = GlassUi.Round(r, 10f))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(165, 255, 255, 255))) g.FillPath(b, gp);
                using (Pen p = new Pen(Color.FromArgb(55, 100, 116, 139), 1f)) g.DrawPath(p, gp);
            }
            using (SolidBrush db = new SolidBrush(color)) g.FillEllipse(db, r.X + 10f, r.Y + 11f, 6f, 6f);
            using (SolidBrush lb = new SolidBrush(Ink))
                g.DrawString(label, _fTinyB, lb, new PointF(r.X + 20f, r.Y + 5f));
            double peak = finalValue, sum = 0; int n = 0;
            if (curve != null)
            {
                for (int i = 0; i < curve.Count; i++)
                {
                    if (curve[i] == null || curve[i].Length < 2) continue;
                    double m = curve[i][1];
                    if (m > peak) peak = m;
                    sum += m; n++;
                }
            }
            string stat = failed ? "上传不可用" : (peak > 0.0001 ? "峰值 " + FormatSpeed(peak) : "");
            if (stat.Length > 0)
                DrawEllipsis(g, stat, _fTiny, Muted, new RectangleF(r.X + 66f, r.Y + 6f, r.Width - 76f, 15f), StringAlignment.Far);

            RectangleF plot = new RectangleF(r.X + 10f, r.Y + 26f, r.Width - 20f, r.Height - 36f);
            if (failed)
            {
                using (SolidBrush b = new SolidBrush(Muted))
                using (StringFormat sf = CenterFormat(true))
                    g.DrawString("节点未返回上传数据", _fTiny, b, plot, sf);
                return;
            }
            if (curve != null && curve.Count >= 2)
            {
                double scale = ChartMax(peak);
                DrawStoredCurve(g, plot, curve, color, scale);
                return;
            }
            string hint = upload
                ? (finalValue > 0.0001 ? "未保存曲线 · 当时 " + FormatSpeed(finalValue) + " Mbps" : "无曲线数据")
                : (finalValue > 0.0001 ? "未保存曲线 · 当时 " + FormatSpeed(finalValue) + " Mbps" : "无曲线数据");
            using (SolidBrush hb = new SolidBrush(Muted))
            using (StringFormat sf = CenterFormat(true))
                g.DrawString(hint, _fTiny, hb, plot, sf);
        }

        private static void DrawStoredCurve(Graphics g, RectangleF plot, List<double[]> curve, Color color, double scale)
        {
            double maxT = 0;
            for (int i = 0; i < curve.Count; i++)
            {
                double[] p = curve[i];
                if (p != null && p.Length >= 2 && !double.IsNaN(p[0]) && p[0] > maxT) maxT = p[0];
            }
            if (maxT < 1.0) maxT = 1.0;
            double axisMax = maxT * 1.04;
            List<PointF> line = new List<PointF>();
            for (int i = 0; i < curve.Count; i++)
            {
                double[] p = curve[i];
                if (p == null || p.Length < 2) continue;
                double t = Math.Max(0, Math.Min(axisMax, p[0]));
                double v = Math.Max(0, p[1]);
                float x = plot.Left + (float)(plot.Width * t / axisMax);
                float y = plot.Bottom - (float)(plot.Height * Math.Min(1.0, v / scale));
                line.Add(new PointF(x, y));
            }
            if (line.Count < 2) return;
            PointF[] arr = line.ToArray();
            using (GraphicsPath area = new GraphicsPath())
            {
                PointF[] poly = new PointF[arr.Length + 2];
                Array.Copy(arr, poly, arr.Length);
                poly[arr.Length] = new PointF(arr[arr.Length - 1].X, plot.Bottom);
                poly[arr.Length + 1] = new PointF(arr[0].X, plot.Bottom);
                area.AddPolygon(poly);
                using (LinearGradientBrush ab = new LinearGradientBrush(
                    new PointF(0, plot.Top), new PointF(0, plot.Bottom + 1f),
                    Color.FromArgb(78, color), Color.FromArgb(5, color)))
                    g.FillPath(ab, area);
            }
            using (GraphicsPath pl = new GraphicsPath())
            {
                pl.AddLines(arr);
                using (Pen glow = new Pen(Color.FromArgb(40, color), 4f))
                {
                    glow.LineJoin = LineJoin.Round; glow.StartCap = LineCap.Round; glow.EndCap = LineCap.Round;
                    g.DrawPath(glow, pl);
                }
                using (Pen pen = new Pen(Color.FromArgb(240, color), 1.7f))
                {
                    pen.LineJoin = LineJoin.Round; pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawPath(pen, pl);
                }
            }
            PointF last = arr[arr.Length - 1];
            using (SolidBrush wb = new SolidBrush(Color.FromArgb(230, 255, 255, 255))) g.FillEllipse(wb, last.X - 4f, last.Y - 4f, 8f, 8f);
            using (SolidBrush dot = new SolidBrush(color)) g.FillEllipse(dot, last.X - 2.3f, last.Y - 2.3f, 4.6f, 4.6f);
        }

        // ------------------------------------------------------------------ 测速指南面板

        private void DrawGuidePanel(Graphics g)
        {
            RectangleF full = new RectangleF(0, 0, W, H);
            using (SolidBrush veil = new SolidBrush(Color.FromArgb(118, 15, 23, 42)))
                g.FillRectangle(veil, full);
            RectangleF p = GuidePanelRect;
            using (GraphicsPath panel = GlassUi.Round(p, 20f))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(248, 248, 251, 255)))
                    g.FillPath(b, panel);
                using (Pen edge = new Pen(Color.FromArgb(190, 255, 255, 255), 1.4f))
                    g.DrawPath(edge, panel);
                using (Pen outline = new Pen(Color.FromArgb(70, Accent), 1f))
                    g.DrawPath(outline, panel);
            }
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("如何看懂网络测速", _fGuideTitle, tb, new PointF(p.X + 22f, p.Y + 14f));
            DrawEllipsis(g, "参考 SpeedTestWorld、华为电脑管家、便民查询网与花瓣测速的双栈 / 低时延口径整理", _fSmall, Muted,
                new RectangleF(p.X + 22f, p.Y + 39f, p.Width - 80f, 18f), StringAlignment.Near);

            RectangleF cr = GuideCloseRect;
            bool closeHover = _hoverKey == "guideclose" || _pressedKey == "guideclose";
            using (GraphicsPath cp = GlassUi.Round(cr, cr.Width / 2f))
            using (SolidBrush cb = new SolidBrush(Color.FromArgb(closeHover ? 230 : 180, 226, 232, 240)))
                g.FillPath(cb, cp);
            using (Pen xp = new Pen(Color.FromArgb(255, 51, 65, 85), 1.8f))
            {
                xp.StartCap = LineCap.Round; xp.EndCap = LineCap.Round;
                float cx = cr.X + cr.Width / 2f, cy = cr.Y + cr.Height / 2f;
                g.DrawLine(xp, cx - 5f, cy - 5f, cx + 5f, cy + 5f);
                g.DrawLine(xp, cx + 5f, cy - 5f, cx - 5f, cy + 5f);
            }

            string[] titles = new string[]
            {
                "延迟、抖动与网络使用体验",
                "如何理解测速结果",
                "如何正确测试网络速度"
            };
            string[] bodies = new string[]
            {
                "延迟是每次轻量 HTTP 请求从本机到测速节点再返回的耗时（TTFB），抖动是相邻采样延迟差值的平均。\n低于 20ms 且抖动低于 5ms 属于优秀，适合竞技游戏与视频会议；延迟高于 100ms 或抖动超过 30ms 时，游戏、会议可能感知卡顿。\n丢包率来自 8 次采样的失败比例；丢包大于 0% 时，即使带宽很高也可能出现瞬时卡顿。",
                "下载 / 上传按 2 秒预热 + 8 秒稳态窗口的字节数平均计算，单位 Mbps（1 Byte = 8 bit）；并发 8 路下载、4 路上传以充分跑满带宽。\n评级与华为电脑管家类似，用下载 / 上传 / 延迟 / 抖动四项分别给出优秀、良好、一般、较差。\n传输时间估算按十进制 1GB=1000MB 计算理论值，不含 TCP 开销与网络波动；单次测速不能代表所有时段。",
                "测速时保持网络空闲：暂停下载、在线视频、网盘同步与系统更新；优先用网线或靠近路由器，关闭占满上传的直播 / 备份工具。\n建议不同时段测 2–3 次取中位数；若结果与宽带套餐差距明显，可点「切换节点」查看附近其他测速节点或联系运营商。\n节点选择：信通院官方优先（归属分档 + TCP/HTTP 首包）；不可用时切换测速网多节点（延迟探测 + 1 秒下载预筛，综合选优，异常自动切换备选）。\n右上角「双栈检测」看 IPv4/IPv6 连通性、评分与常用服务时延；「低时延」测游戏官方服务边缘 TCP 443 握手（5 次）及视频/直播/网页首包时延，非游戏内 UDP 实测。"
            };
            float top = p.Y + 70f;
            for (int i = 0; i < 3; i++)
            {
                RectangleF card = new RectangleF(p.X + 18f, top + i * 176f, p.Width - 36f, 166f);
                using (GraphicsPath gp = GlassUi.Round(card, 14f))
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(160, 255, 255, 255))) g.FillPath(b, gp);
                    using (Pen pen = new Pen(Color.FromArgb(70, 100, 116, 139), 1f)) g.DrawPath(pen, gp);
                }
                using (SolidBrush db = new SolidBrush(Accent)) g.FillEllipse(db, card.X + 14f, card.Y + 17f, 7f, 7f);
                using (SolidBrush tb = new SolidBrush(Ink))
                    g.DrawString(titles[i], _fH2, tb, new PointF(card.X + 27f, card.Y + 10f));
                using (SolidBrush bb = new SolidBrush(SoftInk))
                using (StringFormat sf = new StringFormat { Trimming = StringTrimming.Word })
                    g.DrawString(bodies[i], _fBody, bb, new RectangleF(card.X + 16f, card.Y + 36f, card.Width - 32f, card.Height - 46f), sf);
            }
            using (SolidBrush fb = new SolidBrush(Muted))
            using (StringFormat sf = CenterFormat(true))
                g.DrawString("点击面板外任意位置或按 Esc 返回", _fTiny, fb, new RectangleF(p.X + 16f, p.Bottom - 30f, p.Width - 32f, 20f), sf);
        }
    }
}
