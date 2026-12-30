using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// 掌外「网络测速」窗口（液态玻璃风格，自绘）：
    /// 实时显示当前速度、下载/上传/延迟/抖动与实时曲线，完成后给出网络评级与场景建议。
    /// </summary>
    public sealed class NetSpeedForm : Form
    {
        private const float W = 600f;
        private const float H = 636f;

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

        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 14.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 8.7f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fPhase = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBig = new Font("Microsoft YaHei UI", 39f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fUnit = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fH2 = new Font("Microsoft YaHei UI", 10.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fMetric = new Font("Microsoft YaHei UI", 10.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBody = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmallB = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fTiny = new Font("Microsoft YaHei UI", 7.6f, FontStyle.Regular, GraphicsUnit.Point);

        private NetworkSpeedTestEngine _engine;
        private volatile bool _stopRequested;
        private bool _running;
        private bool _done;
        private SpeedTestSnapshot _snap = new SpeedTestSnapshot();
        private SpeedTestResult _result;
        private string _error = "";
        private string _idleStatus = "";
        private readonly Stopwatch _phaseSw = new Stopwatch();
        private readonly List<CurvePoint> _downPts = new List<CurvePoint>();
        private readonly List<CurvePoint> _upPts = new List<CurvePoint>();
        private bool _copied;
        private readonly Stopwatch _copiedSw = new Stopwatch();
        private string _hoverKey = "";
        private string _pressedKey = "";
        private bool _dragging;
        private Point _dragOffset;

        // v1.0.8：信通院官方节点选择（默认自动优选，可切换附近官方节点）
        private CaictNodePreference _pref = new CaictNodePreference();
        private CaictNodeSelection _lastSelection;
        private bool _pickerOpen;
        private bool _pickerLoading;
        private string _pickerError = "";
        private int _pickerGen;
        private CaictNodeSelection _pickerSelection;

        private static Color Ink { get { return GlassUi.Ink; } }
        private static Color Muted { get { return Color.FromArgb(255, 71, 85, 105); } }
        private static Color SoftInk { get { return Color.FromArgb(255, 30, 41, 59); } }
        private static Color Accent { get { return GlassUi.Current.Primary; } }
        private static Color AccentDeep { get { return GlassUi.Current.PrimaryDeep; } }
        private static Color UploadColor { get { return Color.FromArgb(255, 234, 138, 20); } }

        private RectangleF CloseRect { get { return new RectangleF(W - 60f, 18f, 38f, 38f); } }
        private RectangleF StartRect { get { return new RectangleF(W - 24f - 152f, H - 62f, 152f, 40f); } }
        private RectangleF CopyRect { get { return new RectangleF(W - 24f - 152f - 12f - 108f, H - 62f, 108f, 40f); } }
        private RectangleF NodeButtonRect { get { return new RectangleF(24f + (W - 48f) - 18f - 88f, 448f, 88f, 26f); } }
        private RectangleF DoneNodeRect { get { return new RectangleF(42f + 190f, 446f, (W - 48f) - 36f - 190f, 30f); } }
        private RectangleF PickerPanelRect { get { return new RectangleF(24f, 56f, W - 48f, H - 88f); } }
        private RectangleF PickerCloseRect { get { RectangleF p = PickerPanelRect; return new RectangleF(p.Right - 46f, p.Y + 12f, 32f, 32f); } }

        private RectangleF PickerRowRect(int index)
        {
            RectangleF p = PickerPanelRect;
            float top = p.Y + 64f;
            if (index <= 0) return new RectangleF(p.X + 14f, top, p.Width - 28f, 40f);
            return new RectangleF(p.X + 14f, top + 44f + (index - 1) * 44f, p.Width - 28f, 40f);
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
            StartPosition = FormStartPosition.CenterScreen;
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

            _animTimer = new System.Windows.Forms.Timer();
            _animTimer.Interval = 100;
            _animTimer.Tick += delegate
            {
                _animClock = (float)(DateTime.UtcNow - _swStart).TotalSeconds;
                if (_copied && _copiedSw.ElapsedMilliseconds > 2200) { _copied = false; _copiedSw.Reset(); Invalidate(); }
                else if (_running) Invalidate();
            };
            _animTimer.Start();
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
            try { if (_engine != null) _engine.Cancel(); } catch { }
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            try { if (_wall != null) { _wall.Dispose(); _wall = null; } } catch { }
            _fTitle.Dispose(); _fSub.Dispose(); _fPhase.Dispose(); _fBig.Dispose(); _fUnit.Dispose(); _fH2.Dispose();
            _fMetric.Dispose(); _fBody.Dispose(); _fSmall.Dispose(); _fSmallB.Dispose(); _fButton.Dispose(); _fTiny.Dispose();
            base.OnFormClosed(e);
        }

        private string HitAt(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            if (_pickerOpen)
            {
                if (PickerCloseRect.Contains(pt)) return "pickerclose";
                int row = PickerRowAt(pt);
                return row >= 0 ? "pick:" + row : "";
            }
            if (CloseRect.Contains(pt)) return "close";
            if (CopyRect.Contains(pt) && _done && _result != null) return "copy";
            if (StartRect.Contains(pt)) return "start";
            if (!_running && !_done && NodeButtonRect.Contains(pt)) return "nodebtn";
            if (!_running && _done && _result != null && DoneNodeRect.Contains(pt)) return "nodebtn";
            return "";
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            PointF pt = new PointF(e.X, e.Y);
            if (_pickerOpen && !PickerPanelRect.Contains(pt) && !PickerCloseRect.Contains(pt))
            {
                CloseNodePicker();
                return;
            }
            string k = HitAt(e.Location);
            if (!_pickerOpen && k.Length == 0 && e.Y <= 76f)
            {
                _dragging = true;
                Point sp = Cursor.Position;
                _dragOffset = new Point(sp.X - Location.X, sp.Y - Location.Y);
                Capture = true;
                return;
            }
            if (k.Length > 0) { _pressedKey = k; Invalidate(); }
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
            if (_pickerOpen)
            {
                if (e.KeyCode == Keys.Escape) { e.Handled = true; CloseNodePicker(); }
                else if (e.KeyCode == Keys.Enter) { e.Handled = true; }
                return;
            }
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
            else if (e.KeyCode == Keys.Enter) { e.Handled = true; HandleHit("start"); }
        }

        private void HandleHit(string key)
        {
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

        // ------------------------------------------------------------------ 官方节点选择面板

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
                if (_snap != null && _snap.Phase == "selecting") return "正在按本机线路优选信通院官方节点…";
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
            return "自动选择（本机线路匹配 + 延迟优选）";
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
                        if (result.NodeAuto && engine.LastSelection != null && engine.LastSelection.Candidates != null && engine.LastSelection.Candidates.Count > 0)
                            _lastSelection = engine.LastSelection;
                        _snap.Phase = "done";
                        _snap.Status = "测速完成";
                        _snap.Progress = 100;
                        _snap.DownloadMbps = result.DownloadMbps;
                        _snap.UploadMbps = result.UploadMbps;
                        _snap.PingMs = result.PingMs;
                        _snap.JitterMs = result.JitterMs;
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
                    + "测速节点：" + r.Server + (r.NodeIp.Length > 0 ? "（" + r.NodeIp + ":" + r.NodePort + "）" : "") + (r.NodeAuto ? " · 自动优选" : " · 手动指定") + "\r\n"
                    + "下载速度：" + r.DownloadMbps.ToString("0.00") + " Mbps\r\n"
                    + "上传速度：" + up + "\r\n"
                    + "延迟：" + r.PingMs.ToString("0.0") + " ms（最小 " + r.MinPingMs.ToString("0.0") + " / 最大 " + r.MaxPingMs.ToString("0.0") + "）\r\n"
                    + "抖动：" + r.JitterMs.ToString("0.0") + " ms · 失败率 " + r.LossPercent.ToString("0.0") + "%\r\n"
                    + "评级：" + r.Grade + "\r\n"
                    + "建议：" + r.Advice + "\r\n"
                    + "时间：" + r.FinishedAt.ToString("yyyy-MM-dd HH:mm:ss");
                Clipboard.SetText(text);
                _copied = true;
                _copiedSw.Restart();
                Invalidate();
            }
            catch { }
        }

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
            DrawMainCard(g);
            DrawChartCard(g);
            DrawInfoCard(g);
            DrawButtons(g);
            if (_pickerOpen) DrawNodePicker(g);
        }

        private void DrawHeader(Graphics g)
        {
            RectangleF iconRect = new RectangleF(24f, 18f, 46f, 46f);
            using (GraphicsPath ip = GlassUi.Round(iconRect, 15f))
            using (LinearGradientBrush ib = new LinearGradientBrush(iconRect,
                Color.FromArgb(255, 37, 99, 235), Color.FromArgb(255, 6, 182, 212), 60f))
                g.FillPath(ib, ip);
            // 简洁测速仪表图标
            using (Pen wp = new Pen(Color.White, 2.4f))
            {
                wp.StartCap = LineCap.Round; wp.EndCap = LineCap.Round;
                float cx = iconRect.X + 23f, cy = iconRect.Y + 26f;
                g.DrawArc(wp, cx - 12f, cy - 12f, 24f, 24f, 195f, 150f);
                g.DrawLine(wp, cx, cy, cx + 8f, cy - 8f);
                using (SolidBrush dot = new SolidBrush(Color.White)) g.FillEllipse(dot, cx - 3f, cy - 3f, 6f, 6f);
            }
            DrawEllipsis(g, "网络测速", _fTitle, Ink, new RectangleF(82f, 14f, W - 160f, 28f), StringAlignment.Near);
            DrawEllipsis(g, "掌外自研多线程测速引擎 · 信通院官方节点 · 下载 / 上传 / 延迟 / 实时曲线", _fSub, Muted, new RectangleF(83f, 44f, W - 158f, 20f), StringAlignment.Near);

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

        private string PhaseLabel(out Color labelColor)
        {
            labelColor = AccentDeep;
            if (_running)
            {
                if (_snap.Phase == "selecting") { labelColor = Color.FromArgb(255, 67, 56, 202); return "选择节点中"; }
                if (_snap.Phase == "latency") { labelColor = Color.FromArgb(255, 14, 116, 144); return "延迟测试中"; }
                if (_snap.Phase == "download") { labelColor = AccentDeep; return "下载测速中"; }
                if (_snap.Phase == "upload") { labelColor = Color.FromArgb(255, 180, 83, 9); return "上传测速中"; }
                return "测速中";
            }
            if (_snap.Phase == "error" || _error.Length > 0) { labelColor = Color.FromArgb(255, 185, 28, 28); return "测速失败"; }
            if (_done && _result != null) { labelColor = Color.FromArgb(255, 21, 128, 61); return "测速完成"; }
            if (_idleStatus.Length > 0) { labelColor = Muted; return _idleStatus; }
            return "准备就绪";
        }

        private void DrawMainCard(Graphics g)
        {
            RectangleF card = new RectangleF(24f, 82f, W - 48f, 158f);
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 55, 7f);

            Color phaseColor;
            string phaseLabel = PhaseLabel(out phaseColor);
            float pillW = 92f;
            RectangleF pill = new RectangleF(card.X + 20f, card.Y + 16f, pillW, 23f);
            using (GraphicsPath pp = GlassUi.Round(pill, 11.5f))
            using (SolidBrush pb = new SolidBrush(Color.FromArgb(32, phaseColor)))
                g.FillPath(pb, pp);
            using (Pen ppen = new Pen(Color.FromArgb(110, phaseColor), 1f))
            using (GraphicsPath pp2 = GlassUi.Round(pill, 11.5f))
                g.DrawPath(ppen, pp2);
            using (StringFormat pf = CenterFormat(true))
            using (SolidBrush ptb = new SolidBrush(phaseColor))
                g.DrawString(phaseLabel, _fPhase, ptb, pill, pf);

            double big = 0;
            string caption = "准备测速";
            if (_running)
            {
                big = _snap.CurrentMbps;
                if (_snap.Phase == "upload") caption = "当前上传速度";
                else if (_snap.Phase == "download") caption = "当前下载速度";
                else if (_snap.Phase == "latency") caption = "正在测量 TCP 握手延迟";
                else if (_snap.Phase == "selecting") caption = "正在选择信通院官方节点";
                else caption = "正在准备测速";
            }
            else if (_done && _result != null)
            {
                big = _result.DownloadMbps;
                caption = "下载速度";
            }
            string bigText = big >= 1000 ? big.ToString("0") : big.ToString("0.0");

            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Near;
                sf.LineAlignment = StringAlignment.Near;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush bb = new SolidBrush(Ink))
                    g.DrawString(bigText, _fBig, bb, new RectangleF(card.X + 22f, card.Y + 42f, 196f, 62f), sf);
                float tw = 0;
                try { tw = g.MeasureString(bigText, _fBig).Width; } catch { tw = 120f; }
                using (SolidBrush ub = new SolidBrush(PhaseUnitColor()))
                    g.DrawString("Mbps", _fUnit, ub, new PointF(card.X + 24f + Math.Min(tw, 190f), card.Y + 78f));
                using (SolidBrush cb = new SolidBrush(Muted))
                    g.DrawString(caption, _fSmall, cb, new RectangleF(card.X + 22f, card.Y + 116f, 260f, 20f), sf);
            }

            // 右侧指标列
            float rx = card.X + 300f;
            float rw = card.Right - 22f - rx;
            float y = card.Y + 16f;
            double dl = _done && _result != null ? _result.DownloadMbps : _snap.DownloadMbps;
            double ul = _done && _result != null ? _result.UploadMbps : _snap.UploadMbps;
            bool ulUnavailable = _done && _result != null && _result.UploadFailed;
            double ping = _done && _result != null ? _result.PingMs : _snap.PingMs;
            double jitter = _done && _result != null ? _result.JitterMs : _snap.JitterMs;
            DrawMetricRow(g, rx, y, rw, "下载", (dl > 0.0001 ? dl.ToString("0.00") : "--") + " Mbps", AccentDeep); y += 36f;
            DrawMetricRow(g, rx, y, rw, "上传", ulUnavailable ? "不可用" : ((ul > 0.0001 ? ul.ToString("0.00") : "--") + " Mbps"), UploadColor); y += 36f;
            DrawMetricRow(g, rx, y, rw, "延迟", (ping > 0.0001 ? ping.ToString("0") + " ms" : "-- ms") + " · 抖动 " + (jitter > 0.0001 ? jitter.ToString("0.0") + " ms" : "--"), Muted);
        }

        private Color PhaseUnitColor()
        {
            if (_running && _snap.Phase == "upload") return Color.FromArgb(255, 180, 83, 9);
            return AccentDeep;
        }

        private void DrawMetricRow(Graphics g, float x, float y, float w, string label, string value, Color valueColor)
        {
            using (SolidBrush lb = new SolidBrush(Muted))
                g.DrawString(label, _fSmall, lb, new PointF(x, y + 3f));
            DrawEllipsis(g, value, _fMetric, valueColor, new RectangleF(x + 42f, y, w - 42f, 25f), StringAlignment.Far);
        }

        private void DrawChartCard(Graphics g)
        {
            RectangleF card = new RectangleF(24f, 250f, W - 48f, 178f);
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 55, 7f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("实时速度曲线", _fH2, tb, new PointF(card.X + 18f, card.Y + 10f));
            // 图例
            float lx = card.Right - 164f;
            using (SolidBrush db = new SolidBrush(AccentDeep)) g.FillEllipse(db, lx, card.Y + 17f, 8f, 8f);
            using (SolidBrush dbt = new SolidBrush(Muted)) g.DrawString("下载", _fSmall, dbt, new PointF(lx + 12f, card.Y + 11f));
            using (SolidBrush ub = new SolidBrush(UploadColor)) g.FillEllipse(ub, lx + 58f, card.Y + 17f, 8f, 8f);
            using (SolidBrush ubt = new SolidBrush(Muted)) g.DrawString("上传", _fSmall, ubt, new PointF(lx + 70f, card.Y + 11f));

            RectangleF plot = new RectangleF(card.X + 48f, card.Y + 44f, card.Width - 68f, card.Height - 74f);
            using (SolidBrush plotBg = new SolidBrush(Color.FromArgb(56, 255, 255, 255)))
                g.FillRectangle(plotBg, plot);
            using (Pen grid = new Pen(Color.FromArgb(46, 100, 116, 139), 0.8f))
            {
                for (int i = 0; i <= 4; i++)
                {
                    float yy = plot.Y + plot.Height * i / 4f;
                    g.DrawLine(grid, plot.Left, yy, plot.Right, yy);
                    if (i > 0 && i < 4) g.DrawLine(grid, plot.Left, yy, plot.Right, yy);
                }
                for (int i = 0; i <= 4; i++)
                {
                    float xx = plot.Left + plot.Width * i / 4f;
                    g.DrawLine(grid, xx, plot.Top, xx, plot.Bottom);
                }
            }

            double maxSpeed = 0;
            for (int i = 0; i < _downPts.Count; i++) if (_downPts[i].Mbps > maxSpeed) maxSpeed = _downPts[i].Mbps;
            for (int i = 0; i < _upPts.Count; i++) if (_upPts[i].Mbps > maxSpeed) maxSpeed = _upPts[i].Mbps;
            double maxScale = Math.Max(10.0, maxSpeed * 1.15);
            // Y 轴刻度
            using (SolidBrush yb = new SolidBrush(Muted))
            using (StringFormat yf = new StringFormat())
            {
                yf.Alignment = StringAlignment.Far;
                yf.LineAlignment = StringAlignment.Center;
                for (int i = 0; i <= 2; i++)
                {
                    double v = maxScale * (2 - i) / 2.0;
                    g.DrawString(v.ToString(v >= 100 ? "0" : "0.0") + "M", _fTiny, yb, new RectangleF(card.X + 2f, plot.Y + plot.Height * i / 2f - 8f, 42f, 16f), yf);
                }
            }
            using (SolidBrush xb = new SolidBrush(Muted))
            using (StringFormat xf = CenterFormat(true))
            {
                for (int i = 0; i <= 4; i++)
                {
                    double sec = i * 2.5;
                    g.DrawString(sec.ToString("0.#") + "s", _fTiny, xb, new RectangleF(plot.Left + plot.Width * i / 4f - 18f, plot.Bottom + 4f, 36f, 14f), xf);
                }
            }

            bool hasData = _downPts.Count >= 2 || _upPts.Count >= 2;
            if (!hasData)
            {
                string hint;
                if (_running && _snap.Phase == "selecting") hint = "正在匹配附近的信通院官方测速节点并探测握手延迟…";
                else if (_running && _snap.Phase == "latency") hint = "正在测量到官方节点的 TCP 握手延迟与抖动，稍后开始下载测速…";
                else hint = "点击下方「开始测速」，实时曲线会显示在这里";
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(178, 71, 85, 105)))
                using (StringFormat hf = CenterFormat(true))
                    g.DrawString(hint, _fBody, hb, plot, hf);
            }
            else
            {
                DrawCurve(g, plot, _upPts, UploadColor, maxScale);
                DrawCurve(g, plot, _downPts, Accent, maxScale);
            }

            // 进度条
            float progW = card.Width - 36f;
            RectangleF track = new RectangleF(card.X + 18f, card.Bottom - 13f, progW, 4f);
            using (GraphicsPath tp = GlassUi.Round(track, 2f))
            using (SolidBrush tb2 = new SolidBrush(Color.FromArgb(40, 100, 116, 139)))
                g.FillPath(tb2, tp);
            double p = _done ? 100 : (_running ? Math.Max(0, Math.Min(100, _snap.Progress)) : 0);
            if (p > 0.5)
            {
                RectangleF fill = new RectangleF(track.X, track.Y, Math.Max(4f, (float)(progW * p / 100.0)), track.Height);
                using (GraphicsPath fp = GlassUi.Round(fill, 2f))
                using (LinearGradientBrush fb = new LinearGradientBrush(track,
                    Color.FromArgb(230, Accent), Color.FromArgb(230, UploadColor), 0f))
                    g.FillPath(fb, fp);
            }
        }

        private static void DrawCurve(Graphics g, RectangleF plot, List<CurvePoint> pts, Color color, double scale)
        {
            if (pts == null || pts.Count < 2) return;
            // 只画最近 10.2 秒阶段数据（含 2s 预热），X 轴映射 0–10.2s；Y 轴与网格共用同一个 maxScale
            double maxT = 10.2;
            List<PointF> line = new List<PointF>();
            for (int i = 0; i < pts.Count; i++)
            {
                double t = Math.Min(maxT, Math.Max(0, pts[i].T));
                double v = Math.Max(0, pts[i].Mbps);
                float x = plot.Left + (float)(plot.Width * t / maxT);
                float y = plot.Bottom - (float)(plot.Height * Math.Min(1.0, v / scale));
                line.Add(new PointF(x, y));
            }
            if (line.Count < 2) return;
            using (GraphicsPath poly = new GraphicsPath())
            {
                poly.AddLines(line.ToArray());
                using (Pen glow = new Pen(Color.FromArgb(48, color), 5.2f))
                {
                    glow.LineJoin = LineJoin.Round; glow.StartCap = LineCap.Round; glow.EndCap = LineCap.Round;
                    g.DrawPath(glow, poly);
                }
                using (Pen pen = new Pen(Color.FromArgb(245, color), 2.1f))
                {
                    pen.LineJoin = LineJoin.Round; pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawPath(pen, poly);
                }
            }
            PointF last = line[line.Count - 1];
            using (SolidBrush dot = new SolidBrush(color))
                g.FillEllipse(dot, last.X - 3f, last.Y - 3f, 6f, 6f);
        }

        private void DrawInfoCard(Graphics g)
        {
            RectangleF card = new RectangleF(24f, 440f, W - 48f, 124f);
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 55, 7f);
            float x = card.X + 18f;
            float w = card.Width - 36f;
            if (_error.Length > 0)
            {
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 185, 28, 28)))
                    g.DrawString("测速失败", _fH2, tb, new PointF(x, card.Y + 12f));
                if (!_running) DrawNodeButton(g);
                using (SolidBrush eb = new SolidBrush(SoftInk))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Trimming = StringTrimming.EllipsisWord;
                    g.DrawString(_error + "。请检查网络连接后点击「重新测速」。", _fBody, eb, new RectangleF(x, card.Y + 42f, w, 68f), sf);
                }
                return;
            }
            if (_done && _result != null)
            {
                using (SolidBrush gb = new SolidBrush(Color.FromArgb(255, 21, 128, 61)))
                    g.DrawString(_result.Grade, _fH2, gb, new PointF(x, card.Y + 11f));
                bool nodeHover = _hoverKey == "nodebtn" || _pressedKey == "nodebtn";
                DrawEllipsis(g, "测速节点：" + _result.Server + " · " + _result.FinishedAt.ToString("HH:mm:ss"), _fSmall, nodeHover ? AccentDeep : Muted,
                    DoneNodeRect, StringAlignment.Far);
                using (SolidBrush ab = new SolidBrush(SoftInk))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    g.DrawString(_result.Advice, _fBody, ab, new RectangleF(x, card.Y + 42f, w, 54f), sf);
                }
                using (SolidBrush nb = new SolidBrush(Muted))
                    g.DrawString("下载 " + _result.DownloadMbps.ToString("0.00") + " Mbps · 上传 " + (_result.UploadFailed ? "不可用" : _result.UploadMbps.ToString("0.00") + " Mbps")
                        + " · 延迟 " + _result.PingMs.ToString("0.0") + " ms · 抖动 " + _result.JitterMs.ToString("0.0") + " ms · 失败率 " + _result.LossPercent.ToString("0.0") + "%",
                        _fSmall, nb, new RectangleF(x, card.Bottom - 28f, w, 18f), new StringFormat() { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
                return;
            }
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("信通院官方测速节点", _fH2, tb, new PointF(x, card.Y + 10f));
            if (!_running) DrawNodeButton(g);
            string nodeLine = "当前节点：" + CurrentNodeSummary();
            string line2 = _running
                ? "正在测速，请保持网络空闲，不要同时下载或观看视频…"
                : "算法：官方推荐 + 延迟优选 · 2s 预热 + 8s 稳态 · 250ms 采样 / 1s 滑动窗口";
            string line3 = "说明：测速约消耗 1GB 级流量；仅使用信通院官方节点与官方测速协议，不上报结果。";
            using (SolidBrush b1 = new SolidBrush(SoftInk))
            using (SolidBrush b2 = new SolidBrush(Muted))
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(nodeLine, _fSmallB, b1, new RectangleF(x, card.Y + 38f, w, 20f), sf);
                g.DrawString(line2, _fSmall, b2, new RectangleF(x, card.Y + 59f, w, 20f), sf);
                g.DrawString(line3, _fSmall, b2, new RectangleF(x, card.Y + 80f, w, 20f), sf);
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
                g.DrawString("切换节点", _fSmallB, tb, r, sf);
        }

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
                g.DrawString("选择信通院官方节点", _fH2, tb, new PointF(x, p.Y + 14f));
            CaictNodeSelection infoSel = _pickerSelection != null ? _pickerSelection : _lastSelection;
            string sub;
            if (_pickerLoading) sub = "正在识别本机线路并探测附近官方节点…";
            else if (infoSel != null && !string.IsNullOrEmpty(infoSel.Ip))
                sub = "本机 " + infoSel.Ip + " · " + infoSel.Province + " " + infoSel.City + " " + infoSel.Oper + " · 按实测 TCP 握手延迟排序";
            else sub = "按本机线路匹配 + TCP 握手延迟优选，仅显示可达的官方节点";
            DrawEllipsis(g, sub, _fSmall, Muted, new RectangleF(x, p.Y + 40f, p.Width - 78f, 20f), StringAlignment.Near);

            // 关闭按钮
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
                    g.DrawString("正在探测附近信通院官方节点延迟…", _fH2, b, titleBox, sf);
                using (SolidBrush b2 = new SolidBrush(Muted))
                using (StringFormat sf2 = CenterFormat(true))
                    g.DrawString("首次打开约需 1–2 秒；只用信通院官方接口识别线路与匹配节点，不会扫描全网。", _fSmall, b2,
                        new RectangleF(p.X + 46f, p.Y + 250f, p.Width - 92f, 24f), sf2);
                return;
            }

            // 自动选择行
            DrawPickerRow(g, 0, null, true, _pref == null || !_pref.IsManual);

            int cnt = _pickerSelection != null && _pickerSelection.Candidates != null ? Math.Min(8, _pickerSelection.Candidates.Count) : 0;
            for (int i = 0; i < cnt; i++)
            {
                CaictNode n = _pickerSelection.Candidates[i];
                bool selected = _pref != null && _pref.IsManual
                    && string.Equals(_pref.Host, n.Host, StringComparison.OrdinalIgnoreCase) && _pref.Port == n.Port;
                DrawPickerRow(g, i + 1, n, false, selected);
            }

            if (_pickerError.Length > 0 && cnt == 0)
            {
                using (SolidBrush eb = new SolidBrush(Color.FromArgb(255, 185, 28, 28)))
                using (StringFormat sf = new StringFormat { Trimming = StringTrimming.EllipsisWord })
                    g.DrawString("节点探测失败：" + _pickerError + "。可检查网络后重新打开本面板。", _fBody, eb,
                        new RectangleF(p.X + 28f, p.Y + 130f, p.Width - 56f, 80f), sf);
            }
            using (SolidBrush fb = new SolidBrush(Muted))
            using (StringFormat sf = CenterFormat(true))
                g.DrawString("仅显示附近延迟最低的官方节点（最多 8 个） · 点击即可切换，Esc 返回", _fTiny, fb,
                    new RectangleF(p.X + 16f, p.Bottom - 32f, p.Width - 32f, 20f), sf);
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
                    g.DrawString("自动选择（官方推荐 · 本机同运营商优先）", _fSmallB, tb, new PointF(x, r.Y + 5f));
                DrawEllipsis(g, "优先本省本机同运营商，其次附近同运营商 / 本省节点，同档取握手延迟最低的可达节点", _fTiny, Muted,
                    new RectangleF(x, r.Y + 23f, r.Width - 100f, 15f), StringAlignment.Near);
                if (selected)
                    DrawEllipsis(g, "当前使用", _fTiny, AccentDeep, new RectangleF(r.Right - 84f, r.Y + 12f, 72f, 16f), StringAlignment.Far);
                return;
            }
            if (node == null) return;
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString(node.DisplayName, _fSmallB, tb, new PointF(x, r.Y + 5f));
            DrawEllipsis(g, node.RegionText, _fTiny, Muted, new RectangleF(x, r.Y + 23f, r.Width - 100f, 15f), StringAlignment.Near);
            Color pingColor;
            if (node.PingMs <= 20) pingColor = Color.FromArgb(255, 21, 128, 61);
            else if (node.PingMs <= 50) pingColor = AccentDeep;
            else pingColor = Color.FromArgb(255, 180, 83, 9);
            string pingText = node.PingMs >= 0 ? node.PingMs + " ms" : "--";
            DrawEllipsis(g, pingText, _fSmallB, pingColor, new RectangleF(r.Right - 86f, r.Y + 8f, 74f, 22f), StringAlignment.Far);
        }

        private void DrawButtons(Graphics g)
        {
            // 主按钮
            RectangleF sb = StartRect;
            bool startHover = _hoverKey == "start";
            bool startPressed = _pressedKey == "start";
            string startText = _running ? "停止测速" : (_done || _error.Length > 0 ? "重新测速" : "开始测速");
            Color c1 = _running ? Color.FromArgb(239, 68, 68) : Accent;
            Color c2 = _running ? Color.FromArgb(220, 38, 38) : AccentDeep;
            DrawPillButton(g, sb, startText, c1, c2, startHover, startPressed, true);

            // 复制结果按钮
            if (_done && _result != null)
            {
                RectangleF cb = CopyRect;
                bool copyHover = _hoverKey == "copy";
                DrawPillButton(g, cb, _copied ? "已复制结果" : "复制结果", Color.FromArgb(240, 255, 255, 255), Color.FromArgb(230, 255, 255, 255), copyHover, _pressedKey == "copy", false);
            }
            using (SolidBrush hint = new SolidBrush(Muted))
                g.DrawString("测速节点：中国信通院 · 全球网测官方节点", _fSmall, hint, new PointF(26f, H - 50f));
            using (SolidBrush hint2 = new SolidBrush(Color.FromArgb(185, 71, 85, 105)))
                g.DrawString("Esc 关闭 · 回车开始/停止", _fTiny, hint2, new PointF(26f, H - 28f));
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
    }
}