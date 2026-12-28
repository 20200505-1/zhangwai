using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>液态玻璃风格的二次确认对话框（移除设备 / 清理数据等危险操作前弹出）。</summary>
    public sealed class GlassConfirmDialog : Form
    {
        private const float W = 430f;
        private const float H = 304f;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private readonly string _title;
        private readonly string _message;
        private readonly string _okText;
        private readonly string _cancelText;
        private readonly bool _danger;
        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 13.2f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBody = new Font("Microsoft YaHei UI", 9.8f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly RectangleF _okRect = new RectangleF(W - 24f - 132f, H - 24f - 40f, 132f, 40f);
        private readonly RectangleF _cancelRect = new RectangleF(W - 24f - 132f - 10f - 102f, H - 24f - 40f, 102f, 40f);
        private string _hover = "";
        private string _pressed = "";
        private bool _dragging;
        private Point _dragOffset;

        public GlassConfirmDialog(string title, string message, string okText, string cancelText, bool danger)
        {
            _title = title ?? "请确认";
            _message = message ?? "";
            _okText = string.IsNullOrEmpty(okText) ? "确定" : okText;
            _cancelText = string.IsNullOrEmpty(cancelText) ? "取消" : cancelText;
            _danger = danger;

            Text = _title;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            KeyPreview = true;
            ClientSize = new Size((int)W, (int)H);
            BackColor = Color.FromArgb(238, 246, 255);
            Opacity = 0;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public static bool Show(IWin32Window owner, string title, string message, string okText, string cancelText, bool danger)
        {
            using (GlassConfirmDialog dlg = new GlassConfirmDialog(title, message, okText, cancelText, danger))
            {
                return dlg.ShowDialog(owner) == DialogResult.OK;
            }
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
            try
            {
                int pref = 1;
                DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int));
            }
            catch { }
            ApplyRegion();
        }

        private void ApplyRegion()
        {
            try
            {
                using (GraphicsPath gp = GlassUi.Round(new RectangleF(0, 0, Width, Height), 22f))
                    Region = new Region(gp);
            }
            catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Activate(); } catch { }
            Timer t = new Timer();
            t.Interval = 20;
            t.Tick += delegate
            {
                t.Stop();
                t.Dispose();
                try { if (!IsDisposed) Opacity = 1; } catch { }
            };
            t.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try
            {
                _fTitle.Dispose(); _fBody.Dispose(); _fButton.Dispose();
            }
            catch { }
            base.OnFormClosed(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            else if (e.KeyCode == Keys.Enter) { DialogResult = DialogResult.OK; Close(); }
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
            string h = _okRect.Contains(e.Location) ? "ok" : (_cancelRect.Contains(e.Location) ? "cancel" : "");
            if (h != _hover) { _hover = h; Invalidate(); }
            Cursor = h.Length > 0 ? Cursors.Hand : (e.Y < 58 ? Cursors.SizeAll : Cursors.Default);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover.Length > 0) { _hover = ""; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (e.Y < 58 && !_okRect.Contains(e.Location) && !_cancelRect.Contains(e.Location))
            {
                _dragging = true;
                Point sp = Cursor.Position;
                _dragOffset = new Point(sp.X - Location.X, sp.Y - Location.Y);
                return;
            }
            _pressed = _okRect.Contains(e.Location) ? "ok" : (_cancelRect.Contains(e.Location) ? "cancel" : "");
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging) { _dragging = false; Capture = false; return; }
            if (e.Button != MouseButtons.Left) return;
            string hit = _okRect.Contains(e.Location) ? "ok" : (_cancelRect.Contains(e.Location) ? "cancel" : "");
            string p = _pressed;
            _pressed = "";
            Invalidate();
            if (p.Length == 0 || p != hit) return;
            if (p == "ok") { DialogResult = DialogResult.OK; Close(); }
            else { DialogResult = DialogResult.Cancel; Close(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            RectangleF full = new RectangleF(0, 0, W, H);
            GlassUi.PaintAuroraBackdrop(g, full, null, 0f);
            using (GraphicsPath frame = GlassUi.Round(new RectangleF(0.75f, 0.75f, W - 1.5f, H - 1.5f), 22f))
            using (LinearGradientBrush fb = new LinearGradientBrush(new PointF(0, 0), new PointF(W, H),
                Color.FromArgb(230, 255, 255, 255), Color.FromArgb(108, 255, 255, 255)))
            using (Pen fp = new Pen(fb, 1.5f))
                g.DrawPath(fp, frame);
            using (SolidBrush wash = new SolidBrush(Color.FromArgb(40, 246, 250, 255)))
                g.FillRectangle(wash, 10f, 10f, W - 20f, H - 20f);

            // 顶部警示 / 确认图标
            Color accent = _danger ? Color.FromArgb(255, 225, 29, 72) : GlassUi.Current.Primary;
            Color accent2 = _danger ? Color.FromArgb(255, 190, 18, 60) : GlassUi.Current.PrimaryDeep;
            RectangleF ic = new RectangleF(24f, 24f, 40f, 40f);
            using (GraphicsPath ip = GlassUi.Round(ic, 13f))
            using (LinearGradientBrush ib = new LinearGradientBrush(ic, Color.FromArgb(245, accent), Color.FromArgb(240, accent2), 60f))
                g.FillPath(ib, ip);
            using (Pen ep = new Pen(Color.FromArgb(190, 255, 255, 255), 2.1f))
            {
                ep.StartCap = LineCap.Round; ep.EndCap = LineCap.Round;
                float cx = ic.X + ic.Width / 2f, cy = ic.Y + ic.Height / 2f;
                g.DrawLine(ep, cx, cy - 8f, cx, cy + 2f);
                g.DrawEllipse(ep, cx - 1.4f, cy + 6.2f, 2.8f, 2.8f);
            }

            using (SolidBrush tb = new SolidBrush(GlassUi.Ink))
                g.DrawString(_title, _fTitle, tb, new PointF(76f, 26f));
            using (SolidBrush sb = new SolidBrush(Muted))
                g.DrawString("掌外 ZhangwaiHub · 操作前确认", _fBody, sb, new PointF(77f, 50f));
            using (Pen sep = new Pen(Color.FromArgb(95, 255, 255, 255), 1f))
                g.DrawLine(sep, 24f, 76f, W - 24f, 76f);

            using (SolidBrush mb = new SolidBrush(Color.FromArgb(255, 30, 41, 59)))
            using (StringFormat mf = new StringFormat())
            {
                mf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(_message, _fBody, mb, new RectangleF(24f, 88f, W - 48f, H - 88f - 68f), mf);
            }

            // 取消按钮（玻璃）
            GlassUi.DrawGlassButton(g, _cancelRect, _cancelText, _fButton, _hover == "cancel", _pressed == "cancel", false, false, true);
            // 确认按钮（主题色 / 危险红渐变）
            Color c1 = _danger ? Color.FromArgb(255, 244, 63, 94) : Color.FromArgb(255, GlassUi.Current.Primary);
            Color c2 = _danger ? Color.FromArgb(250, 190, 18, 60) : Color.FromArgb(250, GlassUi.Current.PrimaryDeep);
            if (_pressed == "ok") { c1 = ControlPaint.Dark(c1, 0.10f); c2 = ControlPaint.Dark(c2, 0.10f); }
            else if (_hover == "ok") { c1 = ControlPaint.Light(c1, 0.08f); c2 = ControlPaint.Light(c2, 0.05f); }
            using (GraphicsPath bp = GlassUi.Round(_okRect, 16f))
            using (LinearGradientBrush bb = new LinearGradientBrush(_okRect, c1, c2, 90f))
            {
                g.FillPath(bb, bp);
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(52, 255, 255, 255)))
                {
                    using (GraphicsPath gp = GlassUi.Round(new RectangleF(_okRect.X + 1.5f, _okRect.Y + 1.5f, _okRect.Width - 3f, _okRect.Height * 0.46f), 14f))
                        g.FillPath(glow, gp);
                }
            }
            using (GraphicsPath bp = GlassUi.Round(new RectangleF(_okRect.X + 0.6f, _okRect.Y + 0.6f, _okRect.Width - 1.2f, _okRect.Height - 1.2f), 15.4f))
            using (Pen hp = new Pen(Color.FromArgb(160, 255, 255, 255), 1.1f))
                g.DrawPath(hp, bp);
            using (SolidBrush ob = new SolidBrush(Color.White))
            using (StringFormat cf = new StringFormat())
            {
                cf.Alignment = StringAlignment.Center;
                cf.LineAlignment = StringAlignment.Center;
                g.DrawString(_okText, _fButton, ob, _okRect, cf);
            }
        }

        private static Color Muted { get { return Color.FromArgb(255, 71, 85, 105); } }
    }
}