using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// 「我的收藏」玻璃面板：展示任务栏歌词迷你播放器里星标收藏的歌曲，
    /// 支持滚轮浏览、单曲移除、双击复制歌名信息；数据来自 MediaFavoritesStore（本地持久保存）。
    /// </summary>
    public sealed class MediaFavoritesForm : Form
    {
        private const float W = 460f;
        private const float H = 540f;
        private const float RowH = 66f;
        private const float RowGap = 8f;

        private readonly Color _accent;
        private readonly Timer _toastTimer;
        private readonly Font _fTitle;
        private readonly Font _fSub;
        private readonly Font _fRowTitle;
        private readonly Font _fRowSub;
        private readonly Font _fBtn;
        private readonly Font _fFooter;
        private readonly Font _fEmptyTitle;
        private readonly Font _fEmptyHint;
        private readonly Font _fToast;

        private List<MediaFavoriteItem> _items = new List<MediaFavoriteItem>();
        private float _scroll;
        private string _hoverKey = "";
        private string _pressedKey = "";
        private bool _dragging;
        private Point _dragOffset;
        private string _toastText = "";
        private int _toastStart;
        private int _shownTick;
        private RectangleF _closeRect;
        private RectangleF _viewRect;

        public MediaFavoritesForm(Color accent)
        {
            _accent = accent;
            Text = "我的收藏 · 掌外";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            ClientSize = new Size((int)W, (int)H);
            BackColor = Color.FromArgb(15, 17, 26);
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            _fTitle = new Font("Microsoft YaHei UI", 18.5f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fSub = new Font("Microsoft YaHei UI", 12.2f, FontStyle.Regular, GraphicsUnit.Pixel);
            _fRowTitle = new Font("Microsoft YaHei UI", 15.2f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fRowSub = new Font("Microsoft YaHei UI", 12.0f, FontStyle.Regular, GraphicsUnit.Pixel);
            _fBtn = new Font("Microsoft YaHei UI", 11.8f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fFooter = new Font("Microsoft YaHei UI", 11.4f, FontStyle.Regular, GraphicsUnit.Pixel);
            _fEmptyTitle = new Font("Microsoft YaHei UI", 16.0f, FontStyle.Bold, GraphicsUnit.Pixel);
            _fEmptyHint = new Font("Microsoft YaHei UI", 12.4f, FontStyle.Regular, GraphicsUnit.Pixel);
            _fToast = new Font("Microsoft YaHei UI", 12.4f, FontStyle.Bold, GraphicsUnit.Pixel);

            _toastTimer = new Timer();
            _toastTimer.Interval = 33;
            _toastTimer.Tick += delegate
            {
                if (ToastOpacity() <= 0.001f)
                {
                    _toastText = "";
                    _toastTimer.Stop();
                }
                Invalidate();
            };

            try { MediaFavoritesStore.Changed += OnStoreChanged; } catch { }
            ReloadItems();
        }

        public void PlaceNear(Rectangle anchor)
        {
            Rectangle work = anchor.Width > 0 ? Screen.FromRectangle(anchor).WorkingArea : Screen.PrimaryScreen.WorkingArea;
            int ax = anchor.Width > 0 ? anchor.X + anchor.Width / 2 : work.Right - 260;
            int ay = anchor.Width > 0 ? anchor.Top : work.Bottom - 40;
            int x = ax - Width / 2;
            int y = ay - 12 - Height;
            if (x < work.Left + 8) x = work.Left + 8;
            if (x > work.Right - Width - 8) x = work.Right - Width - 8;
            if (y < work.Top + 8) y = work.Top + 8;
            if (y + Height > work.Bottom - 8) y = work.Bottom - Height - 8;
            Location = new Point(x, y);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyRegion();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ApplyRegion();
        }

        private void ApplyRegion()
        {
            try
            {
                Region old = Region;
                using (GraphicsPath gp = GlassUi.Round(new RectangleF(0, 0, Width, Height), 26f))
                    Region = new Region(gp);
                if (old != null) old.Dispose();
            }
            catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _shownTick = Environment.TickCount;
            try { Activate(); BringToFront(); } catch { }
        }

        private void OnStoreChanged()
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(OnStoreChanged)); } catch { }
                return;
            }
            ReloadItems();
            Invalidate();
        }

        private void ReloadItems()
        {
            _items = MediaFavoritesStore.GetItems();
            ClampScroll();
        }

        private float ContentHeight
        {
            get { return _items.Count <= 0 ? 0f : _items.Count * (RowH + RowGap) - RowGap; }
        }

        private float MaxScroll
        {
            get { return Math.Max(0f, ContentHeight - _viewRect.Height); }
        }

        private void ClampScroll()
        {
            if (_scroll < 0f) _scroll = 0f;
            float max = MaxScroll;
            if (_scroll > max) _scroll = max;
        }

        private float ToastOpacity()
        {
            if (_toastText.Length == 0) return 0f;
            int el = unchecked(Environment.TickCount - _toastStart);
            if (el < 0) el = 0;
            const int Hold = 1450;
            if (el >= Hold) return 0f;
            if (el < 130) return el / 130f;
            if (el > Hold - 300) return Math.Max(0f, (Hold - el) / 300f);
            return 1f;
        }

        private void ShowToast(string text)
        {
            _toastText = text ?? "";
            _toastStart = _toastText.Length > 0 ? Environment.TickCount : 0;
            if (_toastText.Length > 0)
            {
                try { _toastTimer.Start(); } catch { }
            }
            Invalidate();
        }

        private RectangleF RowRect(int index)
        {
            return new RectangleF(16f, _viewRect.Y - _scroll + index * (RowH + RowGap), W - 32f, RowH);
        }

        private RectangleF RemoveRect(RectangleF row)
        {
            return new RectangleF(row.Right - 14f - 56f, row.Y + (RowH - 30f) / 2f, 56f, 30f);
        }

        private int RowIndexAt(Point p)
        {
            if (!_viewRect.Contains(p)) return -1;
            for (int i = 0; i < _items.Count; i++)
            {
                RectangleF r = RowRect(i);
                if (r.Bottom < _viewRect.Top || r.Top > _viewRect.Bottom) continue;
                if (r.Contains(p)) return i;
            }
            return -1;
        }

        private static Color Tint(Color baseColor, Color tint, float amount)
        {
            int r = (int)(baseColor.R * (1f - amount) + tint.R * amount);
            int gg = (int)(baseColor.G * (1f - amount) + tint.G * amount);
            int b = (int)(baseColor.B * (1f - amount) + tint.B * amount);
            return Color.FromArgb(255, Math.Max(0, Math.Min(255, r)), Math.Max(0, Math.Min(255, gg)), Math.Max(0, Math.Min(255, b)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            _closeRect = new RectangleF(W - 22f - 34f, 20f, 34f, 34f);
            _viewRect = new RectangleF(16f, 82f, W - 32f, H - 82f - 48f);
            ClampScroll();

            DrawBackdrop(g);

            // 顶部图标 + 标题
            RectangleF ic = new RectangleF(22f, 20f, 40f, 40f);
            using (GraphicsPath ip = GlassUi.Round(ic, 13f))
            using (LinearGradientBrush ib = new LinearGradientBrush(ic, Tint(_accent, Color.White, 0.12f), Tint(_accent, Color.Black, 0.18f), 55f))
                g.FillPath(ib, ip);
            DrawStarShape(g, ic.X + ic.Width / 2f, ic.Y + ic.Height / 2f + 0.5f, 10.2f, 4.7f, Color.White, true);

            DrawText(g, "我的收藏", _fTitle, Color.FromArgb(255, 250, 250, 252), new RectangleF(74f, 18f, 240f, 26f), StringAlignment.Near);
            string sub = _items.Count > 0
                ? ("共 " + _items.Count + " 首 · 本地收藏已保存在掌外")
                : "本地收藏 · 保存在掌外";
            DrawText(g, sub, _fSub, Color.FromArgb(205, 214, 228, 244), new RectangleF(75f, 44f, 310f, 18f), StringAlignment.Near);

            // 关闭按钮
            bool closeHover = _hoverKey == "close";
            bool closePress = _pressedKey == "close";
            if (closeHover || closePress)
            {
                using (SolidBrush cb = new SolidBrush(Color.FromArgb(closePress ? 46 : 28, 255, 255, 255)))
                    g.FillEllipse(cb, _closeRect);
            }
            using (Pen xp = new Pen(Color.FromArgb(closeHover ? 255 : 214, 250, 250, 252), 1.9f))
            {
                xp.StartCap = LineCap.Round; xp.EndCap = LineCap.Round;
                float cx = _closeRect.X + _closeRect.Width / 2f, cy = _closeRect.Y + _closeRect.Height / 2f;
                g.DrawLine(xp, cx - 5.5f, cy - 5.5f, cx + 5.5f, cy + 5.5f);
                g.DrawLine(xp, cx + 5.5f, cy - 5.5f, cx - 5.5f, cy + 5.5f);
            }

            using (Pen sep = new Pen(Color.FromArgb(44, 255, 255, 255), 1f))
                g.DrawLine(sep, 22f, 72f, W - 22f, 72f);

            if (_items.Count == 0) DrawEmptyState(g);
            else DrawRows(g);

            // 底部提示
            DrawText(g, "滚轮浏览 · 点击移除取消收藏 · 双击歌曲复制歌名", _fFooter,
                Color.FromArgb(168, 182, 201, 222), new RectangleF(22f, H - 32f, W - 44f, 18f), StringAlignment.Near);

            DrawToast(g);
        }

        private void DrawBackdrop(Graphics g)
        {
            RectangleF full = new RectangleF(0, 0, W, H);
            Color ac = _accent;
            Color topC = Color.FromArgb(252, 25, 28, 38);
            Color midC = Color.FromArgb(248, 13, 15, 24);
            Color botC = Color.FromArgb(246, 7, 9, 15);
            using (GraphicsPath path = GlassUi.Round(full, 26f))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(new PointF(0, 0), new PointF(0, H), topC, botC))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Colors = new Color[] { topC, midC, botC };
                    cb.Positions = new float[] { 0f, 0.42f, 1f };
                    b.InterpolationColors = cb;
                    g.FillPath(b, path);
                }
                GraphicsState st = g.Save();
                try
                {
                    g.SetClip(path, CombineMode.Intersect);
                    Color warm = Color.FromArgb(255, 146, 96);
                    RectangleF aurL = new RectangleF(-130f, -190f, 360f, 400f);
                    FillRadialGlow(g, aurL, Color.FromArgb(58, ac.R, ac.G, ac.B), new PointF(aurL.X + aurL.Width * 0.42f, aurL.Y + aurL.Height * 0.40f));
                    RectangleF aurR = new RectangleF(250f, -210f, 390f, 420f);
                    FillRadialGlow(g, aurR, Color.FromArgb(44, warm.R, warm.G, warm.B), new PointF(aurR.X + aurR.Width * 0.58f, aurR.Y + aurR.Height * 0.38f));
                    using (LinearGradientBrush hl = new LinearGradientBrush(new PointF(0, 0), new PointF(0, 64f), Color.FromArgb(20, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                        g.FillRectangle(hl, 0f, 0f, W, 64f);
                }
                finally { g.Restore(st); }
            }
            using (GraphicsPath border = GlassUi.Round(new RectangleF(0.7f, 0.7f, W - 1.4f, H - 1.4f), 25.4f))
            using (Pen bp = new Pen(Color.FromArgb(78, 255, 255, 255), 1.2f))
                g.DrawPath(bp, border);
        }

        private static void FillRadialGlow(Graphics g, RectangleF ellipse, Color center, PointF centerPoint)
        {
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(ellipse);
                using (PathGradientBrush pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterPoint = centerPoint;
                    pgb.CenterColor = center;
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, center.R, center.G, center.B) };
                    g.FillPath(pgb, gp);
                }
            }
        }

        private void DrawRows(Graphics g)
        {
            GraphicsState st = g.Save();
            try
            {
                using (GraphicsPath clip = GlassUi.Round(_viewRect, 4f))
                    g.SetClip(clip, CombineMode.Intersect);

                for (int i = 0; i < _items.Count; i++)
                {
                    RectangleF row = RowRect(i);
                    if (row.Bottom < _viewRect.Top - 8f || row.Top > _viewRect.Bottom + 8f) continue;
                    MediaFavoriteItem item = _items[i];
                    string rkey = "row:" + i;
                    string rmKey = "rm:" + i;
                    bool hoverRow = _hoverKey == rkey || _hoverKey == rmKey;
                    bool pressRm = _pressedKey == rmKey && _hoverKey == rmKey;

                    using (GraphicsPath rp = GlassUi.Round(row, 18f))
                    {
                        using (SolidBrush bg = new SolidBrush(Color.FromArgb(hoverRow ? 46 : 26, 255, 255, 255)))
                            g.FillPath(bg, rp);
                        using (Pen bp = new Pen(Color.FromArgb(hoverRow ? 62 : 32, 255, 255, 255), 1f))
                            g.DrawPath(bp, rp);
                    }

                    // 左侧星标徽章
                    RectangleF badge = new RectangleF(row.X + 12f, row.Y + (RowH - 36f) / 2f, 36f, 36f);
                    using (GraphicsPath bp = GlassUi.Round(badge, 11f))
                    using (LinearGradientBrush bb = new LinearGradientBrush(badge, Tint(_accent, Color.White, 0.14f), Tint(_accent, Color.Black, 0.20f), 55f))
                        g.FillPath(bb, bp);
                    DrawStarShape(g, badge.X + badge.Width / 2f, badge.Y + badge.Height / 2f + 0.4f, 9.4f, 4.3f, Color.White, true);

                    RectangleF removeRect = RemoveRect(row);
                    float textX = row.X + 60f;
                    float textW = Math.Max(40f, removeRect.X - textX - 10f);
                    string title = string.IsNullOrEmpty(item.Title) ? "未知歌曲" : item.Title;
                    DrawText(g, title, _fRowTitle, Color.FromArgb(255, 250, 250, 252),
                        new RectangleF(textX, row.Y + 11f, textW, 21f), StringAlignment.Near);

                    string artist = string.IsNullOrEmpty(item.Artist) ? "未知歌手" : item.Artist;
                    string source = MediaFavoritesStore.FriendlySource(item.Source, item.AppId);
                    string date = "";
                    try
                    {
                        if (item.SavedUtcTicks > 0)
                            date = new DateTime(item.SavedUtcTicks, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                    }
                    catch { }
                    string sub = artist + " · " + source + (date.Length > 0 ? " · " + date : "");
                    DrawText(g, sub, _fRowSub, Color.FromArgb(198, 208, 224, 242),
                        new RectangleF(textX, row.Y + 35f, textW, 18f), StringAlignment.Near);

                    // 移除按钮
                    using (GraphicsPath rmp = GlassUi.Round(removeRect, 12f))
                    {
                        Color rmBg = pressRm
                            ? Color.FromArgb(120, 244, 63, 94)
                            : (_hoverKey == rmKey ? Color.FromArgb(84, 244, 63, 94) : Color.FromArgb(34, 255, 255, 255));
                        Color rmBorder = _hoverKey == rmKey ? Color.FromArgb(150, 255, 158, 172) : Color.FromArgb(42, 255, 255, 255);
                        using (SolidBrush rb = new SolidBrush(rmBg)) g.FillPath(rb, rmp);
                        using (Pen rp2 = new Pen(rmBorder, 1f)) g.DrawPath(rp2, rmp);
                    }
                    DrawText(g, "移除", _fBtn, Color.FromArgb(_hoverKey == rmKey ? 255 : 224, 250, 250, 252), removeRect, StringAlignment.Center);
                }
            }
            finally { g.Restore(st); }

            // 细滚动条
            float max = MaxScroll;
            if (max > 0.5f)
            {
                float trackX = W - 10.5f;
                float trackY = _viewRect.Y + 2f;
                float trackH = _viewRect.Height - 4f;
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(28, 255, 255, 255)))
                using (GraphicsPath tp = GlassUi.Round(new RectangleF(trackX, trackY, 3.5f, trackH), 1.75f))
                    g.FillPath(tb, tp);
                float thumbH = Math.Max(38f, trackH * (_viewRect.Height / Math.Max(_viewRect.Height, ContentHeight)));
                float thumbY = trackY + (trackH - thumbH) * (_scroll / max);
                using (SolidBrush thb = new SolidBrush(Color.FromArgb(150, 226, 233, 244)))
                using (GraphicsPath thp = GlassUi.Round(new RectangleF(trackX, thumbY, 3.5f, thumbH), 1.75f))
                    g.FillPath(thb, thp);
            }
        }

        private void DrawEmptyState(Graphics g)
        {
            float cx = W / 2f;
            float cy = _viewRect.Y + _viewRect.Height * 0.36f;
            RectangleF ring = new RectangleF(cx - 42f, cy - 56f, 84f, 84f);
            using (GraphicsPath rp = GlassUi.Round(ring, 26f))
            using (LinearGradientBrush rb = new LinearGradientBrush(ring, Color.FromArgb(40, 255, 255, 255), Color.FromArgb(14, 255, 255, 255), 90f))
            using (Pen border = new Pen(Color.FromArgb(56, 255, 255, 255), 1f))
            {
                g.FillPath(rb, rp);
                g.DrawPath(border, rp);
            }
            DrawStarShape(g, cx, cy - 14f + 0.5f, 20f, 9.2f, Color.FromArgb(222, 236, 242, 252), false);

            DrawText(g, "还没有收藏歌曲", _fEmptyTitle, Color.FromArgb(246, 250, 250, 252),
                new RectangleF(24f, cy + 46f, W - 48f, 24f), StringAlignment.Center);
            DrawText(g, "播放歌曲时点击弹窗左下角星标即可收藏", _fEmptyHint, Color.FromArgb(190, 204, 220, 240),
                new RectangleF(24f, cy + 76f, W - 48f, 20f), StringAlignment.Center);
        }

        private void DrawToast(Graphics g)
        {
            float op = ToastOpacity();
            if (op <= 0.01f || _toastText.Length == 0) return;
            using (StringFormat sf = new StringFormat())
            using (SolidBrush tb = new SolidBrush(Color.FromArgb((int)Math.Round(252 * op), 250, 250, 252)))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                SizeF ts = g.MeasureString(_toastText, _fToast);
                float w = Math.Min(W - 60f, Math.Max(92f, ts.Width + 34f));
                float h = 28f;
                RectangleF tr = new RectangleF((W - w) / 2f, H - 84f - h / 2f, w, h);
                using (GraphicsPath path = GlassUi.Round(tr, h / 2f))
                {
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)Math.Round(226 * op), 28, 32, 44)))
                        g.FillPath(bg, path);
                    using (Pen border = new Pen(Color.FromArgb((int)Math.Round(80 * op), 255, 255, 255), 1f))
                        g.DrawPath(border, path);
                }
                g.DrawString(_toastText, _fToast, tb, tr, sf);
            }
        }

        private static void DrawText(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align)
        {
            if (string.IsNullOrEmpty(text) || rect.Width < 4f) return;
            using (StringFormat sf = new StringFormat())
            using (SolidBrush b = new SolidBrush(color))
            {
                sf.Alignment = align;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text, font, b, rect, sf);
            }
        }

        private static PointF[] StarPoints(float cx, float cy, float outer, float inner)
        {
            PointF[] pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double ang = -Math.PI / 2.0 + i * Math.PI / 5.0;
                float rad = (i % 2 == 0) ? outer : inner;
                pts[i] = new PointF(cx + (float)Math.Cos(ang) * rad, cy + (float)Math.Sin(ang) * rad);
            }
            return pts;
        }

        private static void DrawStarShape(Graphics g, float cx, float cy, float outer, float inner, Color color, bool filled)
        {
            PointF[] pts = StarPoints(cx, cy, outer, inner);
            if (filled)
            {
                using (SolidBrush b = new SolidBrush(color)) g.FillPolygon(b, pts);
            }
            else
            {
                using (Pen p = new Pen(color, 1.9f))
                {
                    p.LineJoin = LineJoin.Round;
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.DrawPolygon(p, pts);
                }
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
            string key = "";
            int rowIdx = RowIndexAt(e.Location);
            if (_closeRect.Contains(e.Location)) key = "close";
            else if (rowIdx >= 0)
            {
                RectangleF row = RowRect(rowIdx);
                if (RemoveRect(row).Contains(e.Location)) key = "rm:" + rowIdx;
                else key = "row:" + rowIdx;
            }
            if (key != _hoverKey)
            {
                _hoverKey = key;
                Invalidate();
            }
            if (key == "close" || key.StartsWith("rm:", StringComparison.Ordinal)) Cursor = Cursors.Hand;
            else if (e.Y < 72f) Cursor = Cursors.SizeAll;
            else Cursor = Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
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
            if (_closeRect.Contains(e.Location)) { _pressedKey = "close"; Invalidate(); return; }
            int rowIdx = RowIndexAt(e.Location);
            if (rowIdx >= 0 && RemoveRect(RowRect(rowIdx)).Contains(e.Location))
            {
                _pressedKey = "rm:" + rowIdx;
                Invalidate();
                return;
            }
            if (e.Y < 72f)
            {
                _dragging = true;
                Point sp = Cursor.Position;
                _dragOffset = new Point(sp.X - Location.X, sp.Y - Location.Y);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging) { _dragging = false; Capture = false; return; }
            if (e.Button != MouseButtons.Left) return;
            string pressed = _pressedKey;
            _pressedKey = "";
            string hit = "";
            int rowIdx = RowIndexAt(e.Location);
            if (_closeRect.Contains(e.Location)) hit = "close";
            else if (rowIdx >= 0 && RemoveRect(RowRect(rowIdx)).Contains(e.Location)) hit = "rm:" + rowIdx;
            Invalidate();
            if (pressed.Length == 0 || pressed != hit) return;
            if (pressed == "close") { Close(); return; }
            if (pressed.StartsWith("rm:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(pressed.Substring(3), out idx) && idx >= 0 && idx < _items.Count)
                {
                    string title = _items[idx].Title;
                    if (MediaFavoritesStore.Remove(_items[idx].Key))
                        ShowToast("已移除：" + (string.IsNullOrEmpty(title) ? "未知歌曲" : title));
                }
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || e.Y < 72f) return;
            int idx = RowIndexAt(e.Location);
            if (idx < 0 || idx >= _items.Count) return;
            if (RemoveRect(RowRect(idx)).Contains(e.Location)) return;
            MediaFavoriteItem item = _items[idx];
            string text = (item.Title ?? "").Trim();
            if (!string.IsNullOrEmpty(item.Artist)) text = (text.Length > 0 ? text + " - " : "") + item.Artist.Trim();
            if (text.Length == 0) return;
            try
            {
                Clipboard.SetText(text);
                ShowToast("已复制歌曲信息");
            }
            catch { ShowToast("复制失败，请重试"); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_items.Count == 0) return;
            _scroll -= (e.Delta / 120f) * 76f;
            ClampScroll();
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { Close(); return; }
            if (e.KeyCode == Keys.PageDown) { _scroll += _viewRect.Height - 30f; ClampScroll(); Invalidate(); }
            else if (e.KeyCode == Keys.PageUp) { _scroll -= _viewRect.Height - 30f; ClampScroll(); Invalidate(); }
            else if (e.KeyCode == Keys.Down) { _scroll += 40f; ClampScroll(); Invalidate(); }
            else if (e.KeyCode == Keys.Up) { _scroll -= 40f; ClampScroll(); Invalidate(); }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            // 点击别处自动收起，避免遮挡桌面；刚弹出 250ms 内的失活忽略，避免激活尚未完成时误关
            int age = unchecked(Environment.TickCount - _shownTick);
            if (age >= 0 && age < 250) return;
            try { if (!IsDisposed && Visible) BeginInvoke(new Action(delegate { try { if (!IsDisposed && Visible) Close(); } catch { } })); } catch { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { MediaFavoritesStore.Changed -= OnStoreChanged; } catch { }
            try { _toastTimer.Stop(); _toastTimer.Dispose(); } catch { }
            try
            {
                _fTitle.Dispose(); _fSub.Dispose(); _fRowTitle.Dispose(); _fRowSub.Dispose();
                _fBtn.Dispose(); _fFooter.Dispose(); _fEmptyTitle.Dispose(); _fEmptyHint.Dispose(); _fToast.Dispose();
            }
            catch { }
            base.OnFormClosed(e);
        }
    }
}