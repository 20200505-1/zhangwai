using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// v18.4 / v18.5 全局页面展开/收起动效：
    /// 设置页、设备资料、设备设置（键盘 / 鼠标 / 耳机 / JBL 均衡器）以及以后新增的任何外设页面
    /// 统一使用同一套分层窗口动画——
    /// 打开时页面从触发控件（右上角齿轮 / 设备卡片 / 按钮）的位置由小到大平滑展开为完整页面；
    /// 关闭时从完整页面由大到小平滑缩回触发控件的位置，并露出背后的主界面。
    /// 主内容页面由 GlassPageHost 统一托管，模态子页面由 PresentModal 统一托管，新页面无需再写动画代码。
    /// 动画使用真实页面快照（DrawToBitmap），不改变页面自身布局，也不依赖 WinForms 自带的淡入淡出。
    /// </summary>
    public static class GlassPageMotion
    {
        private static PageOverlay _active;
        private static readonly HashSet<Form> _forced = new HashSet<Form>();

        public static bool IsBusy { get { return _active != null; } }

        public static bool IsForced(Form f)
        {
            return f != null && _forced.Contains(f);
        }

        /// <summary>绕过关闭动画直接关闭（动画结束后的最终关闭，或退出程序时使用）。</summary>
        public static void ForceClose(Form f)
        {
            if (f == null || f.IsDisposed) return;
            _forced.Add(f);
            try { f.Close(); }
            catch { }
            finally { _forced.Remove(f); }
        }

        /// <summary>退出程序时清理可能仍在播放的动画。</summary>
        public static void CancelAll()
        {
            PageOverlay ov = _active;
            _active = null;
            if (ov != null)
            {
                try { ov.CloseImmediate(); } catch { }
            }
        }

        /// <summary>打开页面：快照由小到大展开，动画结束后执行 reveal 显示真实页面。</summary>
        public static void Open(Form page, Rectangle anchorScreenRect, Action reveal)
        {
            if (page == null || page.IsDisposed || _active != null)
            {
                if (reveal != null) { try { reveal(); } catch { } }
                return;
            }
            Rectangle from = NormalizeAnchor(anchorScreenRect);
            Rectangle to = page.Bounds;
            if (to.Width < 16 || to.Height < 16)
            {
                if (reveal != null) { try { reveal(); } catch { } }
                return;
            }
            Bitmap snap = Capture(page);
            if (snap == null)
            {
                if (reveal != null) { try { reveal(); } catch { } }
                return;
            }
            PageOverlay ov = new PageOverlay(snap, from, to, 380, true, null, delegate
            {
                _active = null;
                if (reveal != null) { try { reveal(); } catch { } }
            });
            _active = ov;
            ov.Begin();
        }

        /// <summary>关闭页面：先盖住原页面，再缩向 anchorScreenRect；回调 showUnderlying 用于先露出背后的主界面。</summary>
        public static void Close(Form page, Rectangle anchorScreenRect, Action showUnderlying, Action finish)
        {
            if (page == null || page.IsDisposed || !page.Visible || _active != null)
            {
                if (finish != null) { try { finish(); } catch { } }
                return;
            }
            Rectangle from = page.Bounds;
            Rectangle to = NormalizeAnchor(anchorScreenRect);
            Bitmap snap = Capture(page);
            if (snap == null)
            {
                if (finish != null) { try { finish(); } catch { } }
                return;
            }
            PageOverlay ov = new PageOverlay(snap, from, to, 260, false, showUnderlying, delegate
            {
                _active = null;
                if (finish != null) { try { finish(); } catch { } }
            });
            _active = ov;
            // 先在原页面位置绘制完全一致的快照并显示，再隐藏真实页面，避免起始帧闪烁
            ov.BeginCoverAndAnimate(page);
        }

        /// <summary>
        /// 全局页面布局计算：任意页面尺寸都在当前主界面与屏幕工作区内自动定位。
        /// alignMainTopLeft=true 用于设置页（与主界面左上对齐）；设备资料 / 设备设置 / 新增外设页面
        /// 默认以主界面中心为展开目标并自动夹紧到屏幕工作区，多显示器和小屏幕下也能保持可见。
        /// </summary>
        public static Rectangle ComputePageBounds(Size pageSize, Rectangle mainBounds, Rectangle workingArea, bool alignMainTopLeft)
        {
            int w = Math.Max(16, pageSize.Width);
            int h = Math.Max(16, pageSize.Height);
            int x, y;
            if (alignMainTopLeft)
            {
                x = mainBounds.Left;
                y = mainBounds.Top;
            }
            else
            {
                x = mainBounds.Left + (mainBounds.Width - w) / 2;
                y = mainBounds.Top + (mainBounds.Height - h) / 2;
            }
            if (w >= workingArea.Width) x = workingArea.Left;
            else
            {
                if (x < workingArea.Left) x = workingArea.Left;
                if (x + w > workingArea.Right) x = workingArea.Right - w;
            }
            if (h >= workingArea.Height) y = workingArea.Top;
            else
            {
                if (y < workingArea.Top) y = workingArea.Top;
                if (y + h > workingArea.Bottom) y = workingArea.Bottom - h;
            }
            return new Rectangle(x, y, w, h);
        }

        /// <summary>
        /// 全局模态子页面（如设备资料页里再打开的 JBL 均衡器）统一入口：
        /// 自动居中于所属页面并夹到当前屏幕工作区，套用与主页面完全一致的展开/收起动画。
        /// </summary>
        public static void PresentModal(Form owner, Form page, Rectangle anchor, Action onClosed = null)
        {
            if (page == null || page.IsDisposed) return;
            Rectangle ownerBounds = new Rectangle(0, 0, 840, 430);
            try { if (owner != null && !owner.IsDisposed) ownerBounds = owner.Bounds; } catch { }
            Rectangle wa;
            try
            {
                if (owner != null && !owner.IsDisposed) wa = Screen.FromControl(owner).WorkingArea;
                else wa = Screen.PrimaryScreen.WorkingArea;
            }
            catch { wa = Screen.PrimaryScreen.WorkingArea; }
            if (anchor.Width <= 0 || anchor.Height <= 0)
                anchor = new Rectangle(ownerBounds.Left + ownerBounds.Width / 2 - 56, ownerBounds.Top + ownerBounds.Height - 104, 112, 34);

            page.StartPosition = FormStartPosition.Manual;
            page.Bounds = ComputePageBounds(page.Size, ownerBounds, wa, false);
            page.FormClosing += delegate(object s, FormClosingEventArgs ce)
            {
                if (IsForced(page)) return;
                if (IsBusy) { ce.Cancel = true; return; }
                ce.Cancel = true;
                Close(page, anchor, null, delegate { ForceClose(page); });
            };
            Open(page, anchor, delegate
            {
                // 先让展开遮罩完成隐藏，再进入 ShowDialog，避免模态循环阻塞遮罩收尾。
                Action show = delegate
                {
                    try
                    {
                        if (owner != null && !owner.IsDisposed && owner.Visible) page.ShowDialog(owner);
                        else page.Show();
                    }
                    catch { }
                    try { page.Dispose(); } catch { }
                    if (owner != null && !owner.IsDisposed)
                    {
                        try { owner.Activate(); owner.BringToFront(); } catch { }
                    }
                    if (onClosed != null) { try { onClosed(); } catch { } }
                };
                try
                {
                    if (owner != null && !owner.IsDisposed && owner.Visible && owner.IsHandleCreated)
                        owner.BeginInvoke(show);
                    else
                        show();
                }
                catch { show(); }
            });
        }

        /// <summary>统一锚点：齿轮 / 按钮 / 卡片都取中心的正方形，保证全局展开与收起形状一致。</summary>
        private static Rectangle NormalizeAnchor(Rectangle r)
        {
            if (r.Width <= 0 || r.Height <= 0)
                return new Rectangle(Screen.PrimaryScreen.WorkingArea.X + Screen.PrimaryScreen.WorkingArea.Width / 2 - 20,
                    Screen.PrimaryScreen.WorkingArea.Y + Screen.PrimaryScreen.WorkingArea.Height / 2 - 20, 40, 40);
            int side = Math.Min(r.Width, r.Height);
            if (side < 30) side = 30;
            if (side > 96) side = 96;
            int cx = r.X + r.Width / 2;
            int cy = r.Y + r.Height / 2;
            return new Rectangle(cx - side / 2, cy - side / 2, side, side);
        }

        /// <summary>把未显示的页面渲染成位图；渲染失败或内容全空时返回 null，调用方会退回无动画显示。</summary>
        public static Bitmap Capture(Form page)
        {
            try
            {
                IntPtr h = page.Handle;
                try { page.PerformLayout(); } catch { }
                int w = page.Width, hgt = page.Height;
                if (w < 8 || hgt < 8) return null;
                Bitmap bmp = new Bitmap(w, hgt, PixelFormat.Format32bppArgb);
                try
                {
                    page.DrawToBitmap(bmp, new Rectangle(0, 0, w, hgt));
                }
                catch { }
                if (HasContent(bmp)) return bmp;
                bmp.Dispose();
                Bitmap pw = CapturePrintWindow(page, w, hgt);
                if (pw != null && HasContent(pw)) return pw;
                if (pw != null) pw.Dispose();
                return null;
            }
            catch { return null; }
        }

        private static bool HasContent(Bitmap bmp)
        {
            try
            {
                int stepX = Math.Max(1, bmp.Width / 28);
                int stepY = Math.Max(1, bmp.Height / 28);
                int bright = 0, distinct = 0;
                int first = 0; bool hasFirst = false;
                for (int y = 0; y < bmp.Height; y += stepY)
                {
                    for (int x = 0; x < bmp.Width; x += stepX)
                    {
                        Color c = bmp.GetPixel(x, y);
                        int v = c.R + c.G + c.B + c.A;
                        if (c.A > 20 && (c.R > 24 || c.G > 24 || c.B > 24)) bright++;
                        int pack = (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;
                        if (!hasFirst) { first = pack; hasFirst = true; }
                        else if (pack != first) distinct++;
                    }
                }
                return bright > 12 && distinct > 10;
            }
            catch { return false; }
        }

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

        private static Bitmap CapturePrintWindow(Form page, int w, int hgt)
        {
            try
            {
                Bitmap bmp = new Bitmap(w, hgt, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    IntPtr hdc = g.GetHdc();
                    try { PrintWindow(page.Handle, hdc, 2); }
                    finally { g.ReleaseHdc(hdc); }
                }
                return bmp;
            }
            catch { return null; }
        }

        private static float EaseOutCubic(float u)
        {
            float v = 1f - u;
            return 1f - v * v * v;
        }

        private static float EaseOutQuart(float u)
        {
            float v = 1f - u;
            return 1f - v * v * v * v;
        }

        /// <summary>v18.64：平滑区间曲线，用于页面内容与液态玻璃底色的渐显 / 渐隐。</summary>
        private static float SmoothStep(float edge0, float edge1, float x)
        {
            if (edge1 <= edge0) return x >= edge1 ? 1f : 0f;
            float t = (x - edge0) / (edge1 - edge0);
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return t * t * (3f - 2f * t);
        }

        /// <summary>无边框、不抢焦点的逐像素分层窗口，用 UpdateLayeredWindow 绘制缩放中的页面快照。</summary>
        private sealed class PageOverlay : Form
        {
            private const int Pad = 28;
            private readonly Bitmap _snap;
            private readonly Rectangle _from;
            private readonly Rectangle _to;
            private readonly int _durationMs;
            private readonly bool _opening;
            private readonly Action _underlying;
            private readonly Action _completed;
            private readonly Stopwatch _sw = new Stopwatch();
            private readonly Timer _timer;
            private bool _done;

            public PageOverlay(Bitmap snap, Rectangle from, Rectangle to, int durationMs, bool opening, Action underlying, Action completed)
            {
                _snap = snap;
                _from = from;
                _to = to;
                _durationMs = durationMs;
                _opening = opening;
                _underlying = underlying;
                _completed = completed;

                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                TopMost = true;
                BackColor = Color.Black;
                DoubleBuffered = true;
                Size = new Size(1, 1);

                _timer = new Timer();
                _timer.Interval = 15;
                _timer.Tick += delegate { Tick(); };
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    // WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT
                    cp.ExStyle |= 0x00080000 | 0x00000080 | 0x08000000 | 0x00000020;
                    return cp;
                }
            }

            public void Begin()
            {
                IntPtr h = Handle; // 先创建分层窗口句柄
                RenderAt(0f);      // 在显示之前写入第一帧，避免闪一下空窗口
                Show();
                _sw.Start();
                _timer.Start();
            }

            /// <summary>关闭动画专用：先在页面原位置铺上快照并显示，再隐藏页面、露出下层主界面，最后开始缩小。</summary>
            public void BeginCoverAndAnimate(Form page)
            {
                IntPtr h = Handle;
                RenderAt(0f);
                Show();
                try { page.Hide(); } catch { }
                if (_underlying != null) { try { _underlying(); } catch { } }
                _sw.Start();
                _timer.Start();
            }

            private void Tick()
            {
                if (_done) return;
                float u = _durationMs <= 0 ? 1f : (float)(_sw.Elapsed.TotalMilliseconds / _durationMs);
                if (u >= 1f)
                {
                    RenderAt(1f);
                    Complete();
                    return;
                }
                RenderAt(u);
            }

            private void Complete()
            {
                if (_done) return;
                _done = true;
                try { _timer.Stop(); _timer.Dispose(); } catch { }
                Action cb = _completed;
                // 先回调（显示真实页面 / 最终关闭页面），再隐藏并销毁遮罩，保证衔接无缝
                if (cb != null) { try { cb(); } catch { } }
                try { Hide(); } catch { }
                try { Close(); } catch { }
            }

            public void CloseImmediate()
            {
                if (_done) return;
                _done = true;
                try { _timer.Stop(); _timer.Dispose(); } catch { }
                try { Hide(); } catch { }
                try { Close(); } catch { }
            }

            private void RenderAt(float u)
            {
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    if (u < 0f) u = 0f;
                    if (u > 1f) u = 1f;

                    // v18.64：展开用快启缓停的四次缓动，收起用三次缓动落地；
                    // 形态先变成一滴液态玻璃，再让页面内容渐显 / 先让内容淡出、玻璃收拢回触发控件。
                    float e = _opening ? EaseOutQuart(u) : EaseOutCubic(u);
                    float contentAlpha = _opening
                        ? SmoothStep(0.16f, 0.78f, u)
                        : 1f - SmoothStep(0.02f, 0.58f, u);
                    float panelAlpha = _opening
                        ? SmoothStep(0f, 0.10f, u)
                        : 1f - SmoothStep(0.76f, 1f, u);

                    double x = _from.X + (_to.X - _from.X) * e;
                    double y = _from.Y + (_to.Y - _from.Y) * e;
                    double w = _from.Width + (_to.Width - _from.Width) * e;
                    double h = _from.Height + (_to.Height - _from.Height) * e;
                    int pw = Math.Max(4, (int)Math.Round(w));
                    int ph = Math.Max(4, (int)Math.Round(h));
                    int px = (int)Math.Round(x);
                    int py = (int)Math.Round(y);

                    float radius;
                    if (_opening)
                    {
                        float startR = Math.Min(_from.Width, _from.Height) / 2f;
                        radius = startR + (26f - startR) * e;
                    }
                    else
                    {
                        float endR = Math.Min(_to.Width, _to.Height) / 2f;
                        radius = 26f + (endR - 26f) * e;
                    }
                    radius = Math.Max(2f, Math.Min(radius, Math.Min(pw, ph) / 2f - 0.5f));

                    int bw = pw + Pad * 2;
                    int bh = ph + Pad * 2;
                    using (Bitmap frame = new Bitmap(bw, bh, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(frame))
                        {
                            g.Clear(Color.FromArgb(0, 0, 0, 0));
                            g.CompositingMode = CompositingMode.SourceOver;
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.InterpolationMode = e < 0.45f ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.CompositingQuality = CompositingQuality.HighQuality;
                            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                            RectangleF panel = new RectangleF(Pad, Pad, pw, ph);
                            float shadowT = _opening ? e : 1f - e;
                            float shadowSpread = 4f + 5f * shadowT;
                            int shadowStrength = (int)(44 + 68 * shadowT);
                            GlassUi.DrawShadow(g, panel, radius, shadowStrength, shadowSpread, 5f);

                            using (GraphicsPath clip = GlassUi.Round(panel, radius))
                            {
                                GraphicsState gs = g.Save();
                                g.SetClip(clip, CombineMode.Replace);

                                // 液态玻璃底：小形态时呈一滴通透的浅冰蓝玻璃，随后页面快照在其上柔和显现
                                using (LinearGradientBrush glass = new LinearGradientBrush(
                                    new PointF(panel.X, panel.Y), new PointF(panel.Right, panel.Bottom),
                                    Color.FromArgb(238, 245, 250, 255), Color.FromArgb(208, 226, 240, 253)))
                                    g.FillRectangle(glass, panel);
                                using (LinearGradientBrush sheen = new LinearGradientBrush(
                                    new PointF(panel.X, panel.Y), new PointF(panel.X, panel.Bottom),
                                    Color.FromArgb(132, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                                    g.FillRectangle(sheen, new RectangleF(panel.X, panel.Y, panel.Width, panel.Height * 0.52f));

                                if (contentAlpha > 0.004f)
                                {
                                    using (ImageAttributes ia = new ImageAttributes())
                                    {
                                        ia.SetWrapMode(WrapMode.TileFlipXY);
                                        if (contentAlpha < 0.996f)
                                        {
                                            ColorMatrix cm = new ColorMatrix();
                                            cm.Matrix33 = contentAlpha;
                                            ia.SetColorMatrix(cm);
                                        }
                                        g.DrawImage(_snap, new Rectangle(Pad, Pad, pw, ph), 0, 0, _snap.Width, _snap.Height, GraphicsUnit.Pixel, ia);
                                    }
                                }
                                g.Restore(gs);
                            }

                            // 外沿高光描边：小液滴到大页面都保持同样的液态玻璃边缘
                            RectangleF br = new RectangleF(panel.X + 0.7f, panel.Y + 0.7f, panel.Width - 1.4f, panel.Height - 1.4f);
                            using (GraphicsPath bp = GlassUi.Round(br, Math.Max(1.5f, radius - 0.7f)))
                            using (LinearGradientBrush pb = new LinearGradientBrush(
                                new PointF(panel.X, panel.Y), new PointF(panel.Right, panel.Bottom),
                                Color.FromArgb(235, 255, 255, 255), Color.FromArgb(120, 255, 255, 255)))
                            using (Pen pen = new Pen(pb, 1.45f))
                                g.DrawPath(pen, bp);
                        }

                        IntPtr hBitmap = frame.GetHbitmap(Color.FromArgb(0));
                        IntPtr memDc = Native.CreateCompatibleDC(IntPtr.Zero);
                        IntPtr oldBitmap = Native.SelectObject(memDc, hBitmap);
                        try
                        {
                            Native.POINT pptDst = new Native.POINT();
                            pptDst.X = px - Pad;
                            pptDst.Y = py - Pad;
                            Native.SIZE psize = new Native.SIZE();
                            psize.Width = bw;
                            psize.Height = bh;
                            Native.POINT pptSrc = new Native.POINT();
                            pptSrc.X = 0;
                            pptSrc.Y = 0;
                            Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                            blend.BlendOp = Native.AC_SRC_OVER;
                            blend.BlendFlags = 0;
                            blend.SourceConstantAlpha = (byte)Math.Round(Math.Max(0f, Math.Min(1f, panelAlpha)) * 255f);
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
                catch { }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    try { if (_timer != null) _timer.Dispose(); } catch { }
                    try { if (_snap != null) _snap.Dispose(); } catch { }
                }
                base.Dispose(disposing);
            }
        }
    }
}