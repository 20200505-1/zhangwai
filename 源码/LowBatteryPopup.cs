using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// 低电量提醒弹窗（液态玻璃红色通知卡片），与连接弹窗共用同一套毛玻璃/高光/缩放回弹动画：
    /// 从任务栏电量条位置由小到大弹出，停留 15 秒（悬停暂停）后由大到小缩回。
    /// </summary>
    public sealed class LowBatteryPopup : Form
    {
        private const float DesignW = 462f;
        private const float DesignH = 170f;
        private const float ShadowPad = 16f;
        private const float CardX = ShadowPad;
        private const float CardY = ShadowPad;
        private const float CardW = 430f;
        private const float CardH = 138f;
        private const float CardRadius = 30f;
        private const int OpenMs = 560;
        private const int CloseMs = 380;
        private const int DismissMs = 15000;
        // 硬性最长展示时间：即使鼠标一直悬停，到点也自动缩回
        private const int MaxLifetimeMs = 22000;

        private enum Mode { Opening, Idle, Closing }

        private string _title = "";
        private string _message = "";
        private bool _test;
        public Action Clicked;

        private string _headTitle = "低电量提醒";
        private string _subtitle = "";
        private int _percent = -1;
        private int _extraCount;
        private bool _testBranch;

        private static readonly Color Accent = Color.FromArgb(255, 239, 68, 68);
        private static readonly Color AccentDeep = Color.FromArgb(255, 190, 24, 24);
        private static readonly Color AccentLight = Color.FromArgb(255, 252, 165, 165);

        private float _dpi = 1f;
        private int _finalW, _finalH;
        private Rectangle _targetRect;
        private PointF _anchorCenter, _targetCenter;
        private Bitmap _backdrop;
        private RectangleF _backdropDesignRect = RectangleF.Empty;

        private readonly Stopwatch _sw = new Stopwatch();
        private readonly Timer _animTimer = new Timer();
        private Mode _mode = Mode.Opening;
        private double _openStartMs = -1, _closeStartMs = -1;
        private double _closeFromScaleX = 1, _closeFromScaleY = 1, _closeFromCenterX, _closeFromCenterY;
        private double _dismissLeftMs = DismissMs;
        private double _shownAtMs = -1;
        private double _lastTickMs = -1;
        private double _shownPercent;
        private bool _hover, _hoverClose, _pressedClose;
        private float _hoverCloseAnim;
        private int _curPxW = 2, _curPxH = 2;

        private Font _titleFont, _subFont, _pctFont, _pillFont, _testFont;

        public LowBatteryPopup(string title, string message, bool test) : this(title, message, test, Rectangle.Empty) { }

        public LowBatteryPopup(string title, string message, bool test, Rectangle anchor)
        {
            _title = title ?? "";
            _message = message ?? "";
            _test = test;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(2, 2);
            BackColor = Color.White;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            Text = "掌外 ZhangwaiHub Low battery · 低电量提醒";
            try { Icon = IconPainter.CreateAppIcon(); } catch { }

            try
            {
                uint dpi = Native.GetDpiForSystem();
                if (dpi >= 72 && dpi <= 480) _dpi = dpi / 96f;
            }
            catch { _dpi = 1f; }

            _finalW = Math.Max(80, (int)Math.Round(DesignW * _dpi));
            _finalH = Math.Max(80, (int)Math.Round(DesignH * _dpi));

            if (anchor.Width <= 0 || anchor.Height <= 0)
            {
                Rectangle wa0 = Screen.PrimaryScreen.WorkingArea;
                anchor = new Rectangle(wa0.Right - 180, wa0.Bottom - 2, 180, 44);
            }
            _anchorCenter = new PointF(anchor.Left + anchor.Width / 2f, anchor.Top + anchor.Height / 2f);
            Screen scr = Screen.FromRectangle(anchor);
            Rectangle wa = scr.WorkingArea;
            int tx = wa.Right - _finalW + (int)Math.Round(ShadowPad * _dpi) - (int)Math.Round(12f * _dpi);
            int ty = wa.Bottom - _finalH + (int)Math.Round(ShadowPad * _dpi) - (int)Math.Round(10f * _dpi);
            _targetRect = new Rectangle(tx, ty, _finalW, _finalH);
            _targetCenter = new PointF(tx + _finalW / 2f, ty + _finalH / 2f);

            _titleFont = new Font("Microsoft YaHei UI", 14.8f, FontStyle.Bold, GraphicsUnit.Point);
            _subFont = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Regular, GraphicsUnit.Point);
            _pctFont = new Font("Segoe UI", 16.2f, FontStyle.Bold, GraphicsUnit.Point);
            _pillFont = new Font("Microsoft YaHei UI", 7.9f, FontStyle.Bold, GraphicsUnit.Point);
            _testFont = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Regular, GraphicsUnit.Point);

            ParseContent();
            _shownPercent = _percent >= 0 ? _percent : 0;

            _sw.Start();
            _animTimer.Interval = 15;
            _animTimer.Tick += delegate { OnAnimTick(); };
        }

        private void ParseContent()
        {
            _headTitle = _test ? "Low battery · 低电量提醒" : "Low battery · 电量低，请及时充电";
            string cleanTitle = (_title ?? "").Replace("（测试）", "").Replace(" ", "").Trim();
            if (!_test && cleanTitle.Length > 0 && cleanTitle != "低电量提醒" && cleanTitle.IndexOf("Lowbattery", StringComparison.OrdinalIgnoreCase) < 0 && cleanTitle.IndexOf("低电量提醒", StringComparison.Ordinal) < 0)
                _headTitle = cleanTitle;

            List<string> names = new List<string>();
            List<int> values = new List<int>();
            try
            {
                MatchCollection ms = Regex.Matches(_message ?? "", "「(.+?)」电量仅剩\\s*(\\d+)\\s*%");
                foreach (Match m in ms)
                {
                    if (!m.Success) continue;
                    int v;
                    if (int.TryParse(m.Groups[2].Value, out v))
                    {
                        names.Add(m.Groups[1].Value);
                        values.Add(Math.Max(0, Math.Min(100, v)));
                    }
                }
            }
            catch { }

            if (names.Count > 0)
            {
                _testBranch = false;
                _percent = values[0];
                _extraCount = names.Count - 1;
                _subtitle = names[0] + (_extraCount > 0 ? " 等 " + names.Count + " 台设备 · 电量偏低" : " · 电量仅剩 " + values[0] + "%");
            }
            else
            {
                _testBranch = true;
                int threshold = 5;
                try { threshold = Math.Max(1, Math.Min(50, Regex.Match(_message ?? "", "低于\\s*(\\d+)\\s*%").Groups[1].Value.Length > 0 ? int.Parse(Regex.Match(_message ?? "", "低于\\s*(\\d+)\\s*%").Groups[1].Value) : 5)); }
                catch { threshold = 5; }
                _percent = threshold;
                _extraCount = 0;
                _subtitle = (_message ?? "").Trim();
                if (_subtitle.StartsWith("测试提醒：", StringComparison.Ordinal)) _subtitle = _subtitle.Substring(5);
                _headTitle = "Low battery · 低电量提醒";
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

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

        protected override void OnPaintBackground(PaintEventArgs pevent) { }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            CaptureBackdrop();
            _shownAtMs = _sw.Elapsed.TotalMilliseconds;
            _dismissLeftMs = DismissMs;
            try { RenderFrameScaled(0.09, 0.09, _anchorCenter.X, _anchorCenter.Y, 0, _sw.Elapsed.TotalMilliseconds); } catch { }
            try { _animTimer.Start(); } catch { }
        }

        private void CaptureBackdrop()
        {
            try
            {
                Screen scr = Screen.FromRectangle(_targetRect);
                Rectangle cap = Rectangle.Intersect(_targetRect, scr.Bounds);
                if (cap.Width < 16 || cap.Height < 16) return;
                Bitmap b = GlassUi.CaptureBlurredScreen(cap, 104, 38, 2, 2);
                if (b == null) return;
                _backdrop = b;
                float m = 1f / _dpi;
                _backdropDesignRect = new RectangleF((cap.X - _targetRect.X) * m, (cap.Y - _targetRect.Y) * m, cap.Width * m, cap.Height * m);
            }
            catch { _backdrop = null; }
        }

        public void CloseImmediate()
        {
            try { _animTimer.Stop(); } catch { }
            if (!IsDisposed)
            {
                try { Hide(); } catch { }
                try { Close(); } catch { }
            }
        }

        private void BeginClose()
        {
            if (_mode == Mode.Closing || IsDisposed) return;
            double now = _sw.Elapsed.TotalMilliseconds;
            double sx, sy, cx, cy, a;
            ComputeAnimState(now, out sx, out sy, out cx, out cy, out a);
            _closeFromScaleX = sx;
            _closeFromScaleY = sy;
            _closeFromCenterX = cx;
            _closeFromCenterY = cy;
            _closeStartMs = now;
            _mode = Mode.Closing;
            _hoverClose = false;
            _pressedClose = false;
        }

        private void OnAnimTick()
        {
            if (IsDisposed || !IsHandleCreated) return;
            double now = _sw.Elapsed.TotalMilliseconds;
            double rawDt = _lastTickMs < 0 ? 0 : Math.Max(0, now - _lastTickMs);
            double dt = Math.Min(80, rawDt);
            _lastTickMs = now;

            if (_mode != Mode.Closing && _shownAtMs >= 0 && now - _shownAtMs >= MaxLifetimeMs)
                BeginClose();

            if (_mode == Mode.Opening)
            {
                if (_openStartMs < 0) _openStartMs = now;
                if ((now - _openStartMs) / OpenMs >= 1.0)
                {
                    _mode = Mode.Idle;
                    _dismissLeftMs = DismissMs;
                }
            }
            else if (_mode == Mode.Closing)
            {
                if ((now - _closeStartMs) / CloseMs >= 1.0)
                {
                    try { _animTimer.Stop(); } catch { }
                    try { Hide(); } catch { }
                    try { Close(); } catch { }
                    return;
                }
            }
            else
            {
                // 悬停只做高亮反馈，不暂停倒计时；按真实经过时间扣减
                if (_dismissLeftMs > 0)
                {
                    _dismissLeftMs -= rawDt;
                    if (_dismissLeftMs <= 0)
                    {
                        _dismissLeftMs = 0;
                        BeginClose();
                    }
                }
            }

            double k = dt <= 0 ? 0 : 1.0 - Math.Exp(-dt / 95.0);
            if (_percent >= 0)
            {
                _shownPercent += (_percent - _shownPercent) * k;
                if (Math.Abs(_percent - _shownPercent) < 0.05) _shownPercent = _percent;
            }

            float ht = _hoverClose ? 1f : 0f;
            float hs = (float)(dt / 100.0);
            if (_hoverCloseAnim < ht) _hoverCloseAnim = Math.Min(ht, _hoverCloseAnim + hs);
            else if (_hoverCloseAnim > ht) _hoverCloseAnim = Math.Max(ht, _hoverCloseAnim - hs);

            try
            {
                double sx, sy, cx, cy, a;
                ComputeAnimState(now, out sx, out sy, out cx, out cy, out a);
                RenderFrameScaled(sx, sy, cx, cy, a, now);
            }
            catch { }
        }

        private static double EaseOutCubic(double t) { double u = 1.0 - t; return 1.0 - u * u * u; }
        private static double EaseInCubic(double t) { return t * t * t; }
        private static double EaseOutBack(double t, double s)
        {
            double u = t - 1.0;
            return 1.0 + (s + 1.0) * u * u * u + s * u * u;
        }

        private void ComputeAnimState(double now, out double sx, out double sy, out double cx, out double cy, out double alpha)
        {
            const double startScale = 0.09;
            if (_mode == Mode.Opening)
            {
                if (_openStartMs < 0) _openStartMs = now;
                double t = (now - _openStartMs) / OpenMs;
                if (t < 0) t = 0;
                if (t > 1) t = 1;
                double ePos = EaseOutCubic(Math.Min(1.0, t * 1.06));
                double eScale = EaseOutBack(t, 1.08);
                double baseS = startScale + (1.0 - startScale) * eScale;
                double wob = Math.Sin(Math.PI * Math.Min(1.0, t * 1.08)) * Math.Pow(1.0 - t, 0.75);
                sx = baseS * (1.0 + 0.085 * wob);
                sy = baseS * (1.0 - 0.050 * wob);
                cx = _anchorCenter.X + (_targetCenter.X - _anchorCenter.X) * ePos;
                cy = _anchorCenter.Y + (_targetCenter.Y - _anchorCenter.Y) * ePos;
                alpha = Math.Min(1.0, t * 2.4);
                return;
            }
            if (_mode == Mode.Closing)
            {
                double t = (now - _closeStartMs) / CloseMs;
                if (t < 0) t = 0;
                if (t > 1) t = 1;
                double e = EaseInCubic(t);
                double baseS = _closeFromScaleX + (startScale - _closeFromScaleX) * e;
                double wob = Math.Sin(Math.PI * t) * (1.0 - t) * 0.55;
                sx = baseS * (1.0 + 0.05 * wob);
                sy = baseS * (1.0 - 0.03 * wob);
                cx = _closeFromCenterX + (_anchorCenter.X - _closeFromCenterX) * e;
                cy = _closeFromCenterY + (_anchorCenter.Y - _closeFromCenterY) * e;
                alpha = 1.0 - t * t;
                return;
            }
            sx = 1.0; sy = 1.0; cx = _targetCenter.X; cy = _targetCenter.Y; alpha = 1.0;
        }

        private RectangleF CloseButtonRect() { return new RectangleF(CardX + CardW - 40f, CardY + 11f, 28f, 28f); }

        private PointF ClientToLogical(Point p)
        {
            float pxW = Math.Max(1, _curPxW), pxH = Math.Max(1, _curPxH);
            return new PointF(p.X * DesignW / pxW, p.Y * DesignH / pxH);
        }

        private bool InsideCard(PointF lp)
        {
            return lp.X >= CardX && lp.X <= CardX + CardW && lp.Y >= CardY && lp.Y <= CardY + CardH;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF lp = ClientToLogical(e.Location);
            bool inCard = InsideCard(lp);
            _hover = inCard;
            _hoverClose = inCard && CloseButtonRect().Contains(lp);
            Cursor = inCard ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            _hoverClose = false;
            _pressedClose = false;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            PointF lp = ClientToLogical(e.Location);
            _hover = InsideCard(lp);
            _hoverClose = _hover && CloseButtonRect().Contains(lp);
            _pressedClose = _hoverClose;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            PointF lp = ClientToLogical(e.Location);
            bool inCard = InsideCard(lp);
            bool onClose = inCard && CloseButtonRect().Contains(lp);
            bool wasClose = _pressedClose;
            _pressedClose = false;
            if (onClose && wasClose) { BeginClose(); return; }
            if (inCard)
            {
                if (Clicked != null)
                {
                    Action cb = Clicked;
                    Clicked = null;
                    try { cb(); } catch { }
                }
                BeginClose();
            }
        }

        private void RenderFrameScaled(double sx, double sy, double centerX, double centerY, double alpha, double nowMs)
        {
            if (!IsHandleCreated || IsDisposed) return;
            if (sx < 0.02) sx = 0.02;
            if (sy < 0.02) sy = 0.02;
            if (alpha < 0) alpha = 0;
            if (alpha > 1) alpha = 1;
            int pxW = Math.Max(2, (int)Math.Round(_finalW * sx));
            int pxH = Math.Max(2, (int)Math.Round(_finalH * sy));
            int dstX = (int)Math.Round(centerX - pxW / 2.0);
            int dstY = (int)Math.Round(centerY - pxH / 2.0);
            _curPxW = pxW;
            _curPxH = pxH;

            using (Bitmap bmp = new Bitmap(pxW, pxH, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb(0, 0, 0, 0));
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.ScaleTransform(pxW / DesignW, pxH / DesignH);
                    PaintDesign(g, nowMs);
                }
                IntPtr hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                IntPtr memDc = Native.CreateCompatibleDC(IntPtr.Zero);
                IntPtr oldBitmap = Native.SelectObject(memDc, hBitmap);
                try
                {
                    Native.POINT pptDst = new Native.POINT();
                    pptDst.X = dstX;
                    pptDst.Y = dstY;
                    Native.SIZE psize = new Native.SIZE();
                    psize.Width = pxW;
                    psize.Height = pxH;
                    Native.POINT pptSrc = new Native.POINT();
                    pptSrc.X = 0;
                    pptSrc.Y = 0;
                    Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                    blend.BlendOp = Native.AC_SRC_OVER;
                    blend.BlendFlags = 0;
                    blend.SourceConstantAlpha = (byte)Math.Round(alpha * 255.0);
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
        }

        private void PaintDesign(Graphics g, double nowMs)
        {
            float tSec = (float)(nowMs / 1000.0);
            RectangleF card = new RectangleF(CardX, CardY, CardW, CardH);

            GlassUi.DrawShadow(g, card, CardRadius, 150, 11f, 6.5f);

            using (GraphicsPath clip = GlassUi.Round(card, CardRadius))
            {
                GraphicsState gs = g.Save();
                g.SetClip(clip, CombineMode.Replace);
                if (_backdrop != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    RectangleF dr = _backdropDesignRect;
                    if (dr.Width <= 0) dr = new RectangleF(0, 0, DesignW, DesignH);
                    g.DrawImage(_backdrop, dr);
                }
                else
                {
                    using (LinearGradientBrush fb = new LinearGradientBrush(card, Color.FromArgb(255, 205, 224, 255), Color.FromArgb(255, 226, 206, 216), 30f))
                        g.FillRectangle(fb, card);
                }
                using (LinearGradientBrush milk = new LinearGradientBrush(card,
                    Color.FromArgb(178, 255, 255, 255), Color.FromArgb(112, 255, 242, 244), 90f))
                    g.FillRectangle(milk, card);
                using (LinearGradientBrush cool = new LinearGradientBrush(card,
                    Color.FromArgb(62, 255, 228, 230), Color.FromArgb(20, 254, 205, 211), 25f))
                    g.FillRectangle(cool, card);

                float pulse = 1f + 0.07f * (float)Math.Sin(tSec * 2.0 * Math.PI / 2.4);
                DrawSoftBlob(g, card.X + 46f, card.Y + 48f, 112f * pulse, Color.FromArgb(112, Accent));
                DrawSoftBlob(g, card.Right - 50f, card.Y + 108f, 136f, Color.FromArgb(46, 251, 113, 133));
                DrawSoftBlob(g, card.X + CardW * 0.64f, card.Y - 26f, 150f, Color.FromArgb(26, 251, 146, 60));

                float sx0 = card.X + CardW * 0.10f + 14f * (float)Math.Sin(tSec * 0.55f);
                PointF[] sheenPts = new PointF[] {
                    new PointF(sx0, card.Y - 4f),
                    new PointF(sx0 + 96f, card.Y - 4f),
                    new PointF(sx0 + 48f, card.Y + 62f),
                    new PointF(sx0 - 52f, card.Y + 62f)
                };
                using (LinearGradientBrush sb = new LinearGradientBrush(new RectangleF(sx0 - 52f, card.Y - 4f, 160f, 70f),
                    Color.FromArgb(80, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    g.FillPolygon(sb, sheenPts);
                using (SolidBrush b1 = new SolidBrush(Color.FromArgb(30, 255, 255, 255)))
                {
                    g.FillEllipse(b1, card.Right - 108f + 6f * (float)Math.Sin(tSec * 0.7f), card.Y + 16f, 58f, 58f);
                    g.FillEllipse(b1, card.X + 112f, card.Bottom - 34f + 3f * (float)Math.Cos(tSec * 0.8f), 26f, 26f);
                }
                using (LinearGradientBrush vb = new LinearGradientBrush(new RectangleF(card.X, card.Bottom - 42f, card.Width, 42f),
                    Color.FromArgb(0, 60, 10, 12), Color.FromArgb(24, 60, 10, 12), 90f))
                    g.FillRectangle(vb, card.X, card.Bottom - 42f, card.Width, 42f);
                g.Restore(gs);
            }

            using (GraphicsPath edge = GlassUi.Round(new RectangleF(card.X + 0.7f, card.Y + 0.7f, card.Width - 1.4f, card.Height - 1.4f), CardRadius - 0.7f))
            using (LinearGradientBrush eb = new LinearGradientBrush(new PointF(card.X, card.Y), new PointF(card.Right, card.Bottom),
                Color.FromArgb(245, 255, 255, 255), Color.FromArgb(126, 255, 255, 255)))
            using (Pen ep = new Pen(eb, 1.6f))
                g.DrawPath(ep, edge);
            using (GraphicsPath innerEdge = GlassUi.Round(new RectangleF(card.X + 2f, card.Y + 2f, card.Width - 4f, card.Height - 4f), CardRadius - 2f))
            using (Pen ip = new Pen(Color.FromArgb(28, 15, 23, 42), 1f))
                g.DrawPath(ip, innerEdge);
            if (_hover || _mode == Mode.Opening)
            {
                using (GraphicsPath glowEdge = GlassUi.Round(new RectangleF(card.X - 0.8f, card.Y - 0.8f, card.Width + 1.6f, card.Height + 1.6f), CardRadius + 0.8f))
                using (Pen gp = new Pen(Color.FromArgb(_hover ? 120 : 60, Accent), 1.5f))
                    g.DrawPath(gp, glowEdge);
            }

            DrawIconTile(g, card, tSec);
            DrawTexts(g, card);
            DrawBatteryArea(g, card, tSec);
            DrawCloseButton(g, card);
            DrawDismissProgress(g, card);
            if (_test) DrawTestPill(g, card);
        }

        private static void DrawSoftBlob(Graphics g, float cx, float cy, float diameter, Color color)
        {
            try
            {
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddEllipse(cx - diameter / 2f, cy - diameter / 2f, diameter, diameter);
                    using (PathGradientBrush pgb = new PathGradientBrush(gp))
                    {
                        pgb.CenterColor = color;
                        pgb.SurroundColors = new Color[] { Color.FromArgb(0, color.R, color.G, color.B) };
                        pgb.FocusScales = new PointF(0.12f, 0.12f);
                        g.FillPath(pgb, gp);
                    }
                }
            }
            catch { }
        }

        private void DrawIconTile(Graphics g, RectangleF card, float tSec)
        {
            float tileX = card.X + 18f, tileY = card.Y + 20f, size = 58f;
            RectangleF tile = new RectangleF(tileX, tileY, size, size);
            float breath = 1f + 0.04f * (float)Math.Sin(tSec * 2.0 * Math.PI / 1.6);
            GlassUi.DrawGlassPanel(g, tile, 18f, 150, 92, Color.White, false, 0, 0f);
            using (GraphicsPath tp = GlassUi.Round(tile, 18f))
            using (LinearGradientBrush tint = new LinearGradientBrush(tile, Color.FromArgb(86, AccentLight), Color.FromArgb(32, Accent), 90f))
                g.FillPath(tint, tp);

            GraphicsState gs = g.Save();
            g.TranslateTransform(tileX + size / 2f, tileY + size / 2f);
            g.ScaleTransform(breath, breath);
            IconPainter.DrawBatteryGeneric(g, new RectangleF(-16f, -16f, 32f, 32f), AccentDeep, 1.6f);
            g.Restore(gs);

            // 轻微脉冲光环
            float ringPhase = (tSec * 0.55f) % 1f;
            float rr = 30f + 14f * ringPhase;
            using (Pen rp = new Pen(Color.FromArgb((int)((1f - ringPhase) * 90f), Accent), 2f))
                g.DrawEllipse(rp, tileX + size / 2f - rr, tileY + size / 2f - rr, rr * 2f, rr * 2f);

            // 感叹号徽标
            float bx = tileX + size - 5f, by = tileY + size - 5f, br = 11.5f;
            using (SolidBrush wr = new SolidBrush(Color.White))
                g.FillEllipse(wr, bx - br - 3f, by - br - 3f, (br + 3f) * 2f, (br + 3f) * 2f);
            using (SolidBrush rb = new SolidBrush(Accent))
                g.FillEllipse(rb, bx - br, by - br, br * 2f, br * 2f);
            using (Pen ep = new Pen(Color.White, 2.2f))
            {
                ep.StartCap = LineCap.Round;
                ep.EndCap = LineCap.Round;
                g.DrawLine(ep, bx, by - 4.8f, bx, by + 0.8f);
            }
            using (SolidBrush wd = new SolidBrush(Color.White))
                g.FillEllipse(wd, bx - 1.5f, by + 3.2f, 3f, 3f);
        }

        private void DrawTexts(Graphics g, RectangleF card)
        {
            float tx = card.X + 90f;
            float rightLimit = card.X + CardW - (_test ? 86f : 44f);
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush tb = new SolidBrush(GlassUi.Ink))
                    g.DrawString(_headTitle, _titleFont, tb, new RectangleF(tx, card.Y + 14f, rightLimit - tx, 28f), sf);
            }
            if (_testBranch)
            {
                using (StringFormat sf = new StringFormat())
                {
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.LineLimit;
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(225, 30, 41, 59)))
                        g.DrawString(_subtitle, _testFont, sb, new RectangleF(tx, card.Y + 43f, card.X + CardW - 20f - tx, 42f), sf);
                }
            }
            else
            {
                using (StringFormat sf = new StringFormat())
                {
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(225, 30, 41, 59)))
                        g.DrawString(_subtitle, _subFont, sb, new RectangleF(tx, card.Y + 43f, card.X + CardW - 20f - tx, 20f), sf);
                }
            }
        }

        private void DrawBatteryArea(Graphics g, RectangleF card, float tSec)
        {
            float left = card.X + 90f;
            float right = card.X + CardW - 20f;
            float barY = card.Y + 96f;
            float barH = 8f;
            float pctAreaW = 76f;
            RectangleF track = new RectangleF(left, barY, right - left - pctAreaW, barH);
            float r = barH / 2f;

            using (GraphicsPath tp = GlassUi.Round(track, r))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(42, 15, 23, 42)))
                g.FillPath(tb, tp);
            using (GraphicsPath th = GlassUi.Round(new RectangleF(track.X, track.Y + 0.5f, track.Width, barH / 2f), barH / 4f))
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(50, 255, 255, 255)))
                g.FillPath(hb, th);

            float fraction = (float)(Math.Max(0.0, Math.Min(100.0, _shownPercent)) / 100.0);
            if (fraction > 0.001f)
            {
                float fw = Math.Max(barH, track.Width * fraction);
                RectangleF fill = new RectangleF(track.X, track.Y, fw, barH);
                using (GraphicsPath fp = GlassUi.Round(fill, r))
                using (LinearGradientBrush lb = new LinearGradientBrush(track, Color.FromArgb(245, AccentLight), Color.FromArgb(255, AccentDeep), 0f))
                    g.FillPath(lb, fp);
                // 低电量心跳光点
                float pulse = 0.55f + 0.45f * (float)Math.Sin(tSec * 5.2f);
                using (SolidBrush glow = new SolidBrush(Color.FromArgb((int)(90 * pulse), 255, 255, 255)))
                    g.FillEllipse(glow, fill.Right - barH - 1f, fill.Y + 1.5f, barH - 3f, barH - 3f);
                RectangleF gl = new RectangleF(fill.X + 2f, fill.Y + 1.1f, Math.Max(0f, fill.Width - 4f), 2.3f);
                using (GraphicsPath gp = GlassUi.Round(gl, gl.Height / 2f))
                using (SolidBrush gb = new SolidBrush(Color.FromArgb(95, 255, 255, 255)))
                    g.FillPath(gb, gp);
            }

            using (StringFormat rf = new StringFormat())
            {
                rf.Alignment = StringAlignment.Far;
                rf.LineAlignment = StringAlignment.Center;
                rf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush pb = new SolidBrush(AccentDeep))
                {
                    int shown = (int)Math.Round(_shownPercent);
                    if (shown < 0) shown = 0;
                    if (shown > 100) shown = 100;
                    string txt = shown + "%";
                    g.DrawString(txt, _pctFont, pb, new RectangleF(right - pctAreaW + 5f, barY - 12f, pctAreaW + 18f, 32f), rf);
                }
            }
        }

        private void DrawCloseButton(Graphics g, RectangleF card)
        {
            RectangleF cr = CloseButtonRect();
            float a = _hoverCloseAnim;
            using (GraphicsPath cp = GlassUi.Round(cr, cr.Width / 2f))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb((int)(70 + 105 * a), 255, 255, 255)))
            using (Pen pen = new Pen(Color.FromArgb((int)(150 + 80 * a), 255, 255, 255), 1.1f))
            {
                g.FillPath(fill, cp);
                g.DrawPath(pen, cp);
            }
            float cx = cr.X + cr.Width / 2f, cy = cr.Y + cr.Height / 2f;
            using (Pen xp = new Pen(Color.FromArgb((int)(150 + 95 * a), 30, 41, 59), 1.7f))
            {
                xp.StartCap = LineCap.Round;
                xp.EndCap = LineCap.Round;
                g.DrawLine(xp, cx - 5f, cy - 5f, cx + 5f, cy + 5f);
                g.DrawLine(xp, cx - 5f, cy + 5f, cx + 5f, cy - 5f);
            }
        }

        private void DrawDismissProgress(Graphics g, RectangleF card)
        {
            if (_mode != Mode.Idle) return;
            float fraction = (float)(_dismissLeftMs / DismissMs);
            if (fraction < 0) fraction = 0;
            if (fraction > 1) fraction = 1;
            float w = CardW - 64f, h = 3f;
            float x = card.X + (CardW - w) / 2f, y = card.Bottom - 8.5f;
            RectangleF track = new RectangleF(x, y, w, h);
            using (GraphicsPath tp = GlassUi.Round(track, h / 2f))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(72, 255, 255, 255)))
                g.FillPath(tb, tp);
            if (fraction > 0.003f)
            {
                RectangleF fill = new RectangleF(x, y, Math.Max(h, w * fraction), h);
                using (GraphicsPath fp = GlassUi.Round(fill, h / 2f))
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(_hover ? 140 : 205, Accent)))
                    g.FillPath(fb, fp);
            }
        }

        private void DrawTestPill(Graphics g, RectangleF card)
        {
            RectangleF pill = new RectangleF(card.Right - 40f - 8f - 40f, card.Y + 15f, 40f, 20f);
            using (GraphicsPath pp = GlassUi.Round(pill, 10f))
            using (SolidBrush pb = new SolidBrush(Color.FromArgb(215, 254, 242, 242)))
            using (Pen pen = new Pen(Color.FromArgb(210, 252, 165, 165), 1f))
            {
                g.FillPath(pb, pp);
                g.DrawPath(pen, pp);
            }
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 185, 28, 28)))
                    g.DrawString(_test ? "测试" : "", _pillFont, tb, pill, sf);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
                try { if (_backdrop != null) _backdrop.Dispose(); } catch { }
                try { if (_titleFont != null) _titleFont.Dispose(); } catch { }
                try { if (_subFont != null) _subFont.Dispose(); } catch { }
                try { if (_pctFont != null) _pctFont.Dispose(); } catch { }
                try { if (_pillFont != null) _pillFont.Dispose(); } catch { }
                try { if (_testFont != null) _testFont.Dispose(); } catch { }
                try { _sw.Stop(); } catch { }
            }
            base.Dispose(disposing);
        }
    }
}