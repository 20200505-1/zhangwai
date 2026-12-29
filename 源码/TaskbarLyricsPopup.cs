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
    /// 任务栏内嵌媒体卡片点击后弹出的紧凑音乐卡片：
    /// 毛玻璃液态玻璃底（显示前抓取弹窗背后屏幕并重度模糊）+ 圆角封面 + 歌名/歌手
    /// + 三行歌词（当前句逐字高亮）+ 进度/时间 + 收藏/上一首/播放/下一首/音量输出。
    /// 独立分层窗口，不抢焦点；背景浓度从 TaskbarLyricsConfig.PopupOpacity 读取。
    /// </summary>
    public sealed class TaskbarLyricsPopup : Form
    {
        private sealed class Hit
        {
            public string Key = "";
            public RectangleF Rect;
        }

        private const float CardW = 460f;
        private const float CardH = 310f;
        private const float CardMargin = 10f;
        private const string FontFamily = "Microsoft YaHei UI";

        private readonly Timer _timer;
        private readonly List<Hit> _hits = new List<Hit>();
        private readonly Action<string> _onAction;
        private readonly Action<long> _onSeek;
        private readonly Action _onOutput;
        private readonly Action _onFavorites;

        private TaskbarLyricsConfig _cfg = new TaskbarLyricsConfig();
        private TaskbarMediaSnapshot _snap = TaskbarMediaSnapshot.Empty;
        private Image _coverSrc;
        private Image _cover;
        private string _coverTrackKey = "";
        private Color _accent = Color.FromArgb(255, 82, 60);
        private float _scale = 1f;
        private string[] _lyricLines = new string[] { "", "", "" };
        private long _positionMs;
        private float _lyricProgressBase = -1f;
        private float _lyricSpanMs;
        private int _lyricProgressTick;
        private float _lyricProgressNow = -1f;
        private Rectangle _anchor = Rectangle.Empty;
        private Rectangle _winBounds = Rectangle.Empty;
        private bool _open;
        private float _t;
        private float _v;
        private int _lastTick;
        private readonly Dictionary<string, float> _hoverAnim = new Dictionary<string, float>();
        private readonly Dictionary<string, float> _pressAnim = new Dictionary<string, float>();
        private Bitmap _sceneCache;
        private string _sceneCacheSig = "";
        private Bitmap _backdrop;
        private Rectangle _backdropBounds = Rectangle.Empty;
        private int _backdropSeq;
        private Bitmap _glass;
        private string _glassKey = "";
        private bool _fav;
        private string _favKey = "";
        private float _favPop;
        private string _toastText = "";
        private int _toastStart;
        private bool _dirty = true;
        private string _hoverKey = "";
        private string _pressedKey = "";
        private bool _seekDrag;
        private long _seekPreviewMs = -1;
        private RectangleF _seekRect = RectangleF.Empty;
        private string _lastSig = "";

        // GDI 提示字形（与任务栏内嵌卡同源：TrueType 提示轮廓转灰度蒙版，避免分层窗口上的彩边/发虚）
        private Font _gdiTitle, _gdiArtist, _gdiLyric, _gdiLyricCur, _gdiTime, _gdiToast;
        private float _fontScale;
        private readonly Dictionary<string, Bitmap> _gdiMaskCache = new Dictionary<string, Bitmap>();
        private readonly Dictionary<string, Bitmap> _gdiColorCache = new Dictionary<string, Bitmap>();
        private const TextFormatFlags GdiTextFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct GdiLogFont
        {
            public int lfHeight, lfWidth, lfEscapement, lfOrientation, lfWeight;
            public byte lfItalic, lfUnderline, lfStrikeOut, lfCharSet, lfOutPrecision, lfClipPrecision, lfQuality, lfPitchAndFamily;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string lfFaceName;
        }

        public TaskbarLyricsPopup(Action<string> onAction, Action<long> onSeek, Action onOutput, Action onFavorites)
        {
            _onAction = onAction;
            _onSeek = onSeek;
            _onOutput = onOutput;
            _onFavorites = onFavorites;
            try { MediaFavoritesStore.Changed += OnFavoritesChanged; } catch { }
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(480, 326);
            Location = new Point(-4000, -4000);
            Text = "掌外 媒体弹窗";
            BackColor = Color.Black;
            _timer = new Timer();
            _timer.Interval = 33;
            _timer.Tick += delegate { Tick(); };
        }

        private void OnFavoritesChanged()
        {
            if (IsDisposed) return;
            try
            {
                TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
                string key = MediaFavoritesStore.BuildKey(sn);
                bool fav = MediaFavoritesStore.IsFavoriteKey(key);
                if (key != _favKey || fav != _fav)
                {
                    _favKey = key;
                    _fav = fav;
                    _dirty = true;
                    KickAnim();
                    RenderNow();
                }
            }
            catch { }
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

        public bool IsOpen { get { return _open; } }
        public Rectangle WindowBounds { get { return _winBounds; } }
        public Rectangle AnchorBounds { get { return _anchor; } }

        public void SetAnchor(Rectangle anchor)
        {
            if (_anchor == anchor) return;
            _anchor = anchor;
            _dirty = true;
        }

        public void ShowPopup(Rectangle anchor, float scale)
        {
            _anchor = anchor;
            if (scale > 0f) _scale = scale;
            _open = true;
            _lastTick = Environment.TickCount;
            _dirty = true;
            RebuildFontsIfNeeded();
            if (!Visible)
            {
                _t = 0f;
                _v = 0f;
                _lastSig = "";
                UpdateWindowBounds();
                if (_winBounds.Width > 0)
                {
                    // 显示前抓取弹窗背后的桌面并做模糊烘焙，窗体弹出后直接当磨砂玻璃底用
                    CaptureBackdrop();
                    ClearSceneCache();
                    Bounds = _winBounds;
                    Show();
                }
            }
            else if (_v < 0f) _v *= 0.4f;
            try { _timer.Interval = 16; _timer.Start(); } catch { }
            RenderNow();
        }

        public void HidePopup()
        {
            if (!_open && !Visible) return;
            _open = false;
            _seekDrag = false;
            _pressedKey = "";
            _hoverKey = "";
            _lastTick = Environment.TickCount;
            _dirty = true;
            try { _timer.Interval = 16; _timer.Start(); } catch { }
        }

        private void KickAnim()
        {
            _lastTick = Environment.TickCount;
            _dirty = true;
            try { _timer.Interval = 16; if (!_timer.Enabled) _timer.Start(); } catch { }
        }

        public void UpdateState(TaskbarLyricsConfig cfg, TaskbarMediaSnapshot sn, Image cover,
            Color accent, float scale, string[] lyricLines, long positionMs,
            float lyricProgress = -1f, float lyricSpanMs = 0f)
        {
            if (cfg != null) _cfg = cfg;
            if (sn != null) _snap = sn;
            {
                string fk = MediaFavoritesStore.BuildKey(_snap);
                bool fv = MediaFavoritesStore.IsFavoriteKey(fk);
                if (fk != _favKey || fv != _fav)
                {
                    _favKey = fk;
                    _fav = fv;
                    _dirty = true;
                }
            }
            if (scale > 0f && Math.Abs(scale - _scale) > 0.01f) { _scale = scale; RebuildFontsIfNeeded(); }
            _accent = accent;
            _lyricLines = NormalizeLyricLines(lyricLines);
            _positionMs = positionMs < 0 ? 0 : positionMs;
            _lyricProgressBase = lyricProgress < 0f ? -1f : Math.Max(0f, Math.Min(1f, lyricProgress));
            _lyricProgressNow = _lyricProgressBase;
            _lyricSpanMs = lyricSpanMs > 0f ? lyricSpanMs : 0f;
            _lyricProgressTick = Environment.TickCount;
            string key = (sn != null && sn.HasSession) ? ((sn.Title ?? "") + "|" + (sn.Artist ?? "")) : "";
            if (!ReferenceEquals(cover, _coverSrc) || key != _coverTrackKey)
            {
                _coverSrc = cover;
                _coverTrackKey = key;
                if (_cover != null) { try { _cover.Dispose(); } catch { } _cover = null; }
                if (cover != null)
                {
                    try
                    {
                        Bitmap bmp = new Bitmap(176, 176);
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.CompositingQuality = CompositingQuality.HighQuality;
                            g.DrawImage(cover, 0, 0, 176, 176);
                        }
                        _cover = bmp;
                    }
                    catch { _cover = null; }
                }
            }
            _dirty = true;
            // 展开/收起动画进行中交给弹窗自己的 16ms 定时器刷新，避免父窗口轮询打断动画帧节奏
            if (Visible && _t >= 0.995f && Math.Abs(_v) <= 0.002f) RenderNow();
        }

        public void RefreshNow()
        {
            _dirty = true;
            if (Visible) RenderNow();
        }

        private static string[] NormalizeLyricLines(string[] src)
        {
            string[] res = new string[] { "", "", "" };
            if (src == null) return res;
            for (int i = 0; i < 3 && i < src.Length; i++) res[i] = (src[i] ?? "").Trim();
            return res;
        }

        // ───────────────────────── 字体 / GDI 文字 ─────────────────────────

        private void RebuildFontsIfNeeded()
        {
            if (_gdiTitle != null && Math.Abs(_fontScale - _scale) < 0.01f) return;
            _fontScale = _scale;
            DisposeFonts();
            float s = _scale;
            _gdiTitle = CreateGdiFont(18f * s, 700);
            _gdiArtist = CreateGdiFont(13f * s, 400);
            _gdiLyric = CreateGdiFont(13f * s, 400);
            _gdiLyricCur = CreateGdiFont(17.6f * s, 700);
            _gdiTime = CreateGdiFont(12f * s, 400);
            _gdiToast = CreateGdiFont(12.6f * s, 600);
        }

        /// <summary>按精确像素高度 + 字重创建 GDI 字体（lfQuality=5 ClearType），用于渲染提示后的字形蒙版。</summary>
        private Font CreateGdiFont(float px, int weight)
        {
            GdiLogFont lf = new GdiLogFont();
            lf.lfHeight = -(int)Math.Round(px);
            lf.lfWeight = weight;
            lf.lfCharSet = 1;
            lf.lfQuality = 5; // CLEARTYPE_QUALITY
            lf.lfFaceName = FontFamily;
            try { return Font.FromLogFont(lf); }
            catch { return new Font(FontFamily, px, weight >= 600 ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }
        }

        private void ClearGdiCaches()
        {
            foreach (Bitmap b in _gdiMaskCache.Values) { try { b.Dispose(); } catch { } }
            _gdiMaskCache.Clear();
            foreach (Bitmap b in _gdiColorCache.Values) { try { b.Dispose(); } catch { } }
            _gdiColorCache.Clear();
        }

        private void DisposeFonts()
        {
            ClearGdiCaches();
            try { if (_gdiTitle != null) _gdiTitle.Dispose(); } catch { }
            try { if (_gdiArtist != null) _gdiArtist.Dispose(); } catch { }
            try { if (_gdiLyric != null) _gdiLyric.Dispose(); } catch { }
            try { if (_gdiLyricCur != null) _gdiLyricCur.Dispose(); } catch { }
            try { if (_gdiTime != null) _gdiTime.Dispose(); } catch { }
            try { if (_gdiToast != null) _gdiToast.Dispose(); } catch { }
            _gdiTitle = null; _gdiArtist = null; _gdiLyric = null; _gdiLyricCur = null; _gdiTime = null; _gdiToast = null;
        }

        private static string GdiFontKey(Font font)
        {
            return font.Name + "|" + font.SizeInPoints.ToString("F2") + "|" + font.Style + "|" + font.Height;
        }

        /// <summary>GDI 渲染单行文字到黑底并取亮度为 alpha 蒙版（保留 TrueType 提示的锐利轮廓，不带子像素彩边）。</summary>
        private Bitmap GetGdiMask(string text, Font font)
        {
            if (string.IsNullOrEmpty(text) || font == null) return null;
            string key = GdiFontKey(font) + "|" + text;
            Bitmap cached;
            if (_gdiMaskCache.TryGetValue(key, out cached)) return cached;
            if (_gdiMaskCache.Count > 64) ClearGdiCaches();
            Size sz = TextRenderer.MeasureText(text, font, new Size(4000, 200), GdiTextFlags);
            int w = Math.Max(1, sz.Width + 4), h = Math.Max(1, sz.Height + 4);
            Bitmap raw = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics rg = Graphics.FromImage(raw))
            {
                rg.Clear(Color.Black);
                TextRenderer.DrawText(rg, text, font, new Point(1, 0), Color.White, Color.Black, GdiTextFlags);
            }
            Bitmap mask = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            BitmapData md = raw.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData ad = mask.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            byte[] row = new byte[md.Stride];
            byte[] outRow = new byte[ad.Stride];
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(md.Scan0 + y * md.Stride, row, 0, md.Stride);
                for (int x = 0; x < w; x++)
                {
                    int cov = (row[x * 4] + row[x * 4 + 1] + row[x * 4 + 2]) / 3;
                    if (cov > 255) cov = 255;
                    outRow[x * 4] = 255; outRow[x * 4 + 1] = 255; outRow[x * 4 + 2] = 255; outRow[x * 4 + 3] = (byte)cov;
                }
                Marshal.Copy(outRow, 0, ad.Scan0 + y * ad.Stride, ad.Stride);
            }
            raw.UnlockBits(md); mask.UnlockBits(ad); raw.Dispose();
            _gdiMaskCache[key] = mask;
            return mask;
        }

        /// <summary>把字形蒙版上色（支持水平渐变）并缓存；alphaMul 控制整体透明度。</summary>
        private Bitmap GetGdiColored(string text, Font font, Color c1, Color c2, int alphaMul)
        {
            if (string.IsNullOrEmpty(text) || font == null || alphaMul <= 0) return null;
            string key = GdiFontKey(font) + "|" + text + "|" + c1.ToArgb() + "|" + c2.ToArgb() + "|" + alphaMul;
            Bitmap cached;
            if (_gdiColorCache.TryGetValue(key, out cached)) return cached;
            Bitmap mask = GetGdiMask(text, font);
            if (mask == null) return null;
            int w = mask.Width, h = mask.Height;
            Bitmap res = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            BitmapData md = mask.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData rd = res.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            byte[] row = new byte[md.Stride], outRow = new byte[rd.Stride];
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(md.Scan0 + y * md.Stride, row, 0, md.Stride);
                for (int x = 0; x < w; x++)
                {
                    int cov = row[x * 4 + 3];
                    float t = w > 1 ? x / (float)(w - 1) : 0f;
                    int r = (int)Math.Round(c1.R + (c2.R - c1.R) * t);
                    int gg = (int)Math.Round(c1.G + (c2.G - c1.G) * t);
                    int b = (int)Math.Round(c1.B + (c2.B - c1.B) * t);
                    outRow[x * 4] = (byte)b; outRow[x * 4 + 1] = (byte)gg; outRow[x * 4 + 2] = (byte)r;
                    outRow[x * 4 + 3] = (byte)(cov * alphaMul / 255);
                }
                Marshal.Copy(outRow, 0, rd.Scan0 + y * rd.Stride, rd.Stride);
            }
            mask.UnlockBits(md); res.UnlockBits(rd);
            if (_gdiColorCache.Count > 220)
            {
                foreach (Bitmap b in _gdiColorCache.Values) { try { b.Dispose(); } catch { } }
                _gdiColorCache.Clear();
            }
            _gdiColorCache[key] = res;
            return res;
        }

        private static int MeasureGdiWidth(string text, Font font)
        {
            if (string.IsNullOrEmpty(text) || font == null) return 0;
            return TextRenderer.MeasureText(text, font, new Size(4000, 200), GdiTextFlags).Width;
        }

        private string FitGdiText(string text, Font font, float maxWidth)
        {
            if (string.IsNullOrEmpty(text) || font == null) return "";
            if (MeasureGdiWidth(text, font) <= maxWidth + 0.25f) return text;
            for (int len = text.Length - 1; len > 0; len--)
            {
                string t = text.Substring(0, len).TrimEnd() + "…";
                if (MeasureGdiWidth(t, font) <= maxWidth + 0.25f) return t;
            }
            return "…";
        }

        /// <summary>用 GDI 提示字形绘制单行文字，返回实际字宽。</summary>
        private float DrawGdiText(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align, float s, int shadowAlpha, bool fit)
        {
            if (string.IsNullOrEmpty(text) || font == null || color.A <= 0) return 0f;
            if (fit) text = FitGdiText(text, font, rect.Width);
            if (text.Length == 0) return 0f;
            Bitmap mask = GetGdiMask(text, font);
            if (mask == null) return 0f;
            float w = mask.Width - 3f, h = mask.Height - 3f;
            float x = rect.X;
            if (align == StringAlignment.Center) x = rect.X + (rect.Width - w) / 2f;
            else if (align == StringAlignment.Far) x = rect.Right - w;
            float y = rect.Y + (rect.Height - h) / 2f;
            int ix = (int)Math.Round(x), iy = (int)Math.Round(y);
            int off = Math.Max(1, (int)Math.Round(s));
            if (shadowAlpha > 0 && color.A >= 24)
            {
                int sa = shadowAlpha * color.A / 255;
                Bitmap sh = GetGdiColored(text, font, Color.Black, Color.Black, sa);
                if (sh != null) g.DrawImageUnscaled(sh, ix - 1 + off, iy - 1 + off);
            }
            Bitmap col = GetGdiColored(text, font, color, color, color.A);
            if (col != null) g.DrawImageUnscaled(col, ix - 1, iy - 1);
            return w;
        }

        /// <summary>当前句逐字高亮：底字柔和灰蓝，已唱部分按进度整像素裁剪，已唱/未唱分区各画一次避免边缘叠光。</summary>
        private void DrawGdiLyricFill(Graphics g, string text, Font font, RectangleF rect, float progress, float s)
        {
            if (string.IsNullOrEmpty(text) || font == null) return;
            text = FitGdiText(text, font, rect.Width);
            if (text.Length == 0) return;
            Bitmap mask = GetGdiMask(text, font);
            if (mask == null) return;
            float fullW = mask.Width - 3f;
            float h = mask.Height - 3f;
            float x = rect.X + (rect.Width - fullW) / 2f;
            float y = rect.Y + (rect.Height - h) / 2f;
            int ix = (int)Math.Round(x), iy = (int)Math.Round(y);
            int totalX = ix - 1, totalY = iy - 1, totalW = mask.Width, totalH = mask.Height;
            float p = Math.Max(0f, Math.Min(1f, progress));
            int off = Math.Max(1, (int)Math.Round(s));
            Bitmap sh = GetGdiColored(text, font, Color.Black, Color.Black, 110);
            if (sh != null) g.DrawImageUnscaled(sh, totalX + off, totalY + off);

            Color played = Color.FromArgb(255, 252, 253, 255);
            Color playedEnd = Color.FromArgb(255, 230, 241, 255);
            Color rest = Color.FromArgb(132, 206, 220, 242);

            if (p <= 0.001f)
            {
                Bitmap rb0 = GetGdiColored(text, font, rest, rest, rest.A);
                if (rb0 != null) g.DrawImageUnscaled(rb0, totalX, totalY);
                return;
            }
            if (p >= 0.999f)
            {
                Bitmap pb0 = GetGdiColored(text, font, played, playedEnd, 255);
                if (pb0 != null) g.DrawImageUnscaled(pb0, totalX, totalY);
                return;
            }

            Bitmap rb = GetGdiColored(text, font, rest, rest, rest.A);
            Bitmap pb = GetGdiColored(text, font, played, playedEnd, 255);
            int cut = totalX + (int)Math.Round(fullW * p);
            if (rb != null && cut < totalX + totalW)
            {
                GraphicsState stR = g.Save();
                g.SetClip(new Rectangle(cut, totalY - 2, totalX + totalW - cut, totalH + 4), CombineMode.Intersect);
                g.DrawImageUnscaled(rb, totalX, totalY);
                g.Restore(stR);
            }
            if (pb != null && cut > totalX)
            {
                GraphicsState stP = g.Save();
                g.SetClip(new Rectangle(totalX, totalY - 2, cut - totalX, totalH + 4), CombineMode.Intersect);
                g.DrawImageUnscaled(pb, totalX, totalY);
                g.Restore(stP);
            }
        }

        private static void DrawMaskFaded(Graphics g, Bitmap bmp, int x, int y, float opacity)
        {
            if (bmp == null) return;
            if (opacity >= 0.995f) { g.DrawImageUnscaled(bmp, x, y); return; }
            using (ImageAttributes ia = new ImageAttributes())
            {
                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = Math.Max(0f, Math.Min(1f, opacity));
                ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g.DrawImage(bmp, new Rectangle(x, y, bmp.Width, bmp.Height), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
            }
        }

        // ───────────────────────── 毛玻璃背景 ─────────────────────────

        private void ClearBackdrop()
        {
            if (_backdrop != null) { try { _backdrop.Dispose(); } catch { } _backdrop = null; }
            _backdropBounds = Rectangle.Empty;
            _backdropSeq++;
            ClearGlassCache();
        }

        private void ClearGlassCache()
        {
            if (_glass != null) { try { _glass.Dispose(); } catch { } _glass = null; }
            _glassKey = "";
        }

        /// <summary>抓取弹窗目标区域的屏幕内容并重度模糊，作为磨砂玻璃的透过底色（避免背后文字直接透出干扰阅读）。</summary>
        private void CaptureBackdrop()
        {
            ClearBackdrop();
            if (_winBounds.Width <= 0 || _winBounds.Height <= 0) return;
            try
            {
                int w = _winBounds.Width, h = _winBounds.Height;
                using (Bitmap shot = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
                {
                    using (Graphics g = Graphics.FromImage(shot))
                    {
                        g.CopyFromScreen(_winBounds.X, _winBounds.Y, 0, 0, new Size(w, h), CopyPixelOperation.SourceCopy);
                    }
                    int sw = Math.Max(8, w / 16), sh = Math.Max(6, h / 16);
                    using (Bitmap small = new Bitmap(sw, sh, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics sg = Graphics.FromImage(small))
                        {
                            sg.CompositingMode = CompositingMode.SourceCopy;
                            sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            sg.CompositingQuality = CompositingQuality.HighQuality;
                            using (ImageAttributes ia = new ImageAttributes())
                            {
                                ia.SetWrapMode(WrapMode.TileFlipXY);
                                sg.DrawImage(shot, new Rectangle(0, 0, sw, sh), 0, 0, w, h, GraphicsUnit.Pixel, ia);
                            }
                        }
                        BoxBlurBitmap(small, 2, 3);
                        Bitmap blur = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                        using (Graphics bg = Graphics.FromImage(blur))
                        {
                            bg.CompositingMode = CompositingMode.SourceCopy;
                            bg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            bg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            bg.CompositingQuality = CompositingQuality.HighQuality;
                            using (ImageAttributes ia = new ImageAttributes())
                            {
                                ia.SetWrapMode(WrapMode.TileFlipXY);
                                bg.DrawImage(small, new Rectangle(0, 0, w, h), 0, 0, sw, sh, GraphicsUnit.Pixel, ia);
                            }
                        }
                        _backdrop = blur;
                        _backdropBounds = _winBounds;
                        _backdropSeq++;
                    }
                }
            }
            catch { _backdrop = null; _backdropBounds = Rectangle.Empty; }
        }

        /// <summary>小尺寸位图上的可分离盒式模糊（多趟近似高斯）。</summary>
        private static void BoxBlurBitmap(Bitmap bmp, int radius, int passes)
        {
            if (bmp == null || radius < 1 || passes < 1) return;
            int w = bmp.Width, h = bmp.Height;
            if (w < 2 || h < 2) return;
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = bd.Stride;
                byte[] buf = new byte[stride * h];
                byte[] tmp = new byte[stride * h];
                Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
                int win = radius * 2 + 1;
                for (int pass = 0; pass < passes; pass++)
                {
                    for (int y = 0; y < h; y++)
                    {
                        int row = y * stride;
                        for (int x = 0; x < w; x++)
                        {
                            int sb = 0, sg = 0, sr = 0;
                            for (int k = -radius; k <= radius; k++)
                            {
                                int xx = x + k;
                                if (xx < 0) xx = 0; else if (xx >= w) xx = w - 1;
                                int i = row + xx * 4;
                                sb += buf[i]; sg += buf[i + 1]; sr += buf[i + 2];
                            }
                            int o = row + x * 4;
                            tmp[o] = (byte)(sb / win); tmp[o + 1] = (byte)(sg / win); tmp[o + 2] = (byte)(sr / win); tmp[o + 3] = 255;
                        }
                    }
                    for (int y = 0; y < h; y++)
                    {
                        for (int x = 0; x < w; x++)
                        {
                            int sb = 0, sg = 0, sr = 0;
                            for (int k = -radius; k <= radius; k++)
                            {
                                int yy = y + k;
                                if (yy < 0) yy = 0; else if (yy >= h) yy = h - 1;
                                int i = yy * stride + x * 4;
                                sb += tmp[i]; sg += tmp[i + 1]; sr += tmp[i + 2];
                            }
                            int o = y * stride + x * 4;
                            buf[o] = (byte)(sb / win); buf[o + 1] = (byte)(sg / win); buf[o + 2] = (byte)(sr / win); buf[o + 3] = 255;
                        }
                    }
                }
                Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
            }
            finally { bmp.UnlockBits(bd); }
        }

        // ───────────────────────── 窗口定位 / 动画循环 ─────────────────────────

        private void UpdateWindowBounds()
        {
            if (_anchor.Width <= 0) return;
            int w = (int)Math.Round((CardW + CardMargin * 2f) * _scale);
            int h = (int)Math.Round((CardH + CardMargin * 2f) * _scale);
            int cardH = (int)Math.Round(CardH * _scale);
            int margin = (int)Math.Round(CardMargin * _scale);
            int gap = (int)Math.Round(7f * _scale);
            Rectangle work = Screen.FromRectangle(_anchor).WorkingArea;
            int center = _anchor.X + _anchor.Width / 2;
            int x = center - w / 2;
            int y = _anchor.Top - gap - cardH - margin;
            if (x < work.Left + 8) x = work.Left + 8;
            if (x > work.Right - w - 8) x = work.Right - w - 8;
            if (y < work.Top + 8) y = work.Top + 8;
            if (y + h > work.Bottom) y = work.Bottom - h;
            _winBounds = new Rectangle(x, y, w, h);
        }

        private void Tick()
        {
            if (IsDisposed) return;
            int now = Environment.TickCount;
            int dt = _lastTick == 0 ? 16 : now - _lastTick;
            _lastTick = now;
            if (dt < 0) dt = 16;
            if (dt > 50) dt = 50;
            float dtSec = dt / 1000f;

            bool changed = false;
            bool moving = false;
            float target = _open ? 1f : 0f;
            if (Math.Abs(_t - target) > 0.0006f || Math.Abs(_v) > 0.002f)
            {
                // 阻尼弹簧驱动弹出/收起：子步长积分保证不同帧率下手感一致
                int steps = (int)Math.Ceiling(dtSec / 0.004f);
                if (steps < 1) steps = 1;
                if (steps > 16) steps = 16;
                float h = dtSec / steps;
                float k = _open ? 235f : 560f;
                float damp = _open ? 26.8f : 46f;
                for (int si = 0; si < steps; si++)
                {
                    float acc = k * (target - _t) - damp * _v;
                    _v += acc * h;
                    _t += _v * h;
                }
                if (_open)
                {
                    if (_t >= 0.994f)
                    {
                        _t = 1f;
                        _v = 0f;
                    }
                    else moving = true;
                }
                else
                {
                    if (_t <= 0.018f) { _t = 0f; _v = 0f; }
                    else moving = true;
                }
                changed = true;
            }
            if (!_open && _t <= 0.0005f)
            {
                _t = 0f;
                _v = 0f;
                _toastText = "";
                _toastStart = 0;
                _favPop = 0f;
                try { _timer.Stop(); } catch { }
                try { if (Visible) Hide(); } catch { }
                return;
            }
            if (!Visible) return;

            bool uiAnim = StepFades(_hoverAnim, _hoverKey, dtSec, 0.055f);
            uiAnim |= StepFades(_pressAnim, _pressedKey, dtSec, 0.032f);
            changed |= uiAnim;

            // 收藏星标弹跳 + 轻提示淡入淡出
            if (_favPop > 0.0005f)
            {
                _favPop -= dtSec * 4.8f;
                if (_favPop < 0f) _favPop = 0f;
                changed = true;
            }
            bool toastActive = _toastText.Length > 0;
            if (toastActive)
            {
                // 不能用 ToastOpacity<=0 判断清除：提示刚弹出的同一毫秒内淡入透明度和 0 相同，会被定时器立刻清掉
                int toastElapsed = unchecked(Environment.TickCount - _toastStart);
                if (toastElapsed < 0) toastElapsed = 0;
                if (toastElapsed >= 1500) { _toastText = ""; _toastStart = 0; changed = true; }
                else changed = true;
            }

            // 播放中：音频波形/进度条以约 30fps 小幅刷新；暂停后降频，降低占用
            bool playing = _snap != null && _snap.HasSession && _snap.Playing;
            // 两次父窗口同步之间按真实时间外推当前句演唱进度，让逐字高亮平滑跟随
            if (playing && !_seekDrag && _lyricProgressBase >= 0f && _lyricSpanMs > 1f)
            {
                int el = Environment.TickCount - _lyricProgressTick;
                if (el < 0) el = 0;
                _lyricProgressNow = Math.Max(0f, Math.Min(1f, _lyricProgressBase + el / _lyricSpanMs));
            }
            else
            {
                _lyricProgressNow = _lyricProgressBase;
            }
            int want = (moving || uiAnim || toastActive) ? 16 : ((playing || _seekDrag || _favPop > 0.0005f) ? 33 : 200);
            if (_timer.Interval != want) { try { _timer.Interval = want; } catch { } }
            if (changed || _dirty || playing || _seekDrag)
            {
                RenderNow();
            }
        }

        private static bool StepFades(Dictionary<string, float> table, string active, float dt, float tau)
        {
            bool anim = false;
            List<string> keys = new List<string>(table.Keys);
            if (!string.IsNullOrEmpty(active) && !table.ContainsKey(active))
            {
                table[active] = 0f;
                keys.Add(active);
            }
            float f = 1f - (float)Math.Exp(-dt / tau);
            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                float target = string.Equals(key, active, StringComparison.Ordinal) ? 1f : 0f;
                float v = table[key];
                if (Math.Abs(v - target) < 0.001f)
                {
                    if (v != target) { table[key] = target; anim = true; }
                    continue;
                }
                v += (target - v) * f;
                if (Math.Abs(v - target) < 0.001f) v = target;
                table[key] = v;
                anim = true;
            }
            return anim;
        }

        private static float AnimVal(Dictionary<string, float> table, string key)
        {
            float v;
            if (!string.IsNullOrEmpty(key) && table.TryGetValue(key, out v)) return v;
            return 0f;
        }

        private static string TableSig(Dictionary<string, float> table)
        {
            string s = "";
            foreach (KeyValuePair<string, float> kv in table)
                s += kv.Key + ":" + ((int)Math.Round(kv.Value * 100f)).ToString() + ",";
            return s;
        }

        private string BuildSceneSig()
        {
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            bool has = sn.HasSession;
            bool playing = has && sn.Playing;
            long pos = _seekDrag && _seekPreviewMs >= 0 ? _seekPreviewMs : _positionMs;
            int op = _cfg != null ? Math.Max(0, Math.Min(100, _cfg.PopupOpacity)) : 86;
            return (int)Math.Round(_scale * 100f) + "|" + op + "|"
                + _accent.ToArgb() + "|" + _winBounds.X + "," + _winBounds.Y + "|"
                + (has ? "1" : "0") + (sn.Playing ? "1" : "0") + "|"
                + (sn.Title ?? "") + "|" + (sn.Artist ?? "") + "|" + string.Join("\u0001", _lyricLines) + "|"
                + ((int)Math.Round(_lyricProgressNow * 200f)).ToString() + "|"
                + (sn.DurationMs > 0 ? (pos * 500L / sn.DurationMs).ToString() : "0") + "|"
                + (sn.DurationMs > 0 ? (pos / 1000L).ToString() : "0") + "|"
                + (playing ? ((Environment.TickCount / 33) & 0x3FF).ToString() : "-") + "|"
                + (_fav ? "1" : "0") + "|" + ((int)Math.Round(_favPop * 100f)) + "|"
                + _toastText + "|" + ((int)Math.Round(ToastOpacity() * 24f)) + "|"
                + _hoverKey + "|" + _pressedKey + "|"
                + TableSig(_hoverAnim) + "|" + TableSig(_pressAnim) + "|"
                + (_coverTrackKey ?? "") + "|" + (_seekDrag ? "s" : "");
        }

        private void ClearSceneCache()
        {
            if (_sceneCache != null)
            {
                try { _sceneCache.Dispose(); } catch { }
                _sceneCache = null;
            }
            _sceneCacheSig = "";
        }

        private static void SetupGraphics(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }

        private void RenderNow()
        {
            if (IsDisposed) return;
            UpdateWindowBounds();
            if (_winBounds.Width <= 0 || _winBounds.Height <= 0) return;
            string sceneSig = BuildSceneSig();
            string sig = ((int)Math.Round(_t * 1000f)) + "|" + sceneSig;
            if (!_dirty && sig == _lastSig) return;
            _lastSig = sig;
            _dirty = false;
            if (!IsHandleCreated) { IntPtr h = Handle; }
            if (Bounds != _winBounds) Bounds = _winBounds;
            if (!Visible) return;

            try
            {
                int w = _winBounds.Width, h = _winBounds.Height;
                bool animating = _t < 0.995f;
                if (animating)
                {
                    // 动画期间场景内容缓存复用，仅做轻量变换合成，保证 60fps 连贯
                    if (_sceneCache == null || _sceneCacheSig != sceneSig)
                    {
                        ClearSceneCache();
                        Bitmap scene = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                        using (Graphics sg = Graphics.FromImage(scene))
                        {
                            SetupGraphics(sg);
                            sg.Clear(Color.Transparent);
                            DrawScene(sg, w, h);
                        }
                        _sceneCache = scene;
                        _sceneCacheSig = sceneSig;
                    }
                    using (Bitmap final = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
                    {
                        using (Graphics fg = Graphics.FromImage(final))
                        {
                            fg.SmoothingMode = SmoothingMode.AntiAlias;
                            fg.InterpolationMode = InterpolationMode.Bilinear;
                            fg.PixelOffsetMode = PixelOffsetMode.Half;
                            fg.CompositingQuality = CompositingQuality.HighSpeed;
                            fg.Clear(Color.Transparent);
                            // 以底边中点为锚点：轻微上滑 + 放大，透明度先于位移到位，像从任务栏卡片自然展开
                            float scale = 0.935f + 0.065f * _t;
                            float opacity = Math.Max(0.01f, Math.Min(1f, _t * 1.18f));
                            float anchorY = h - 6f * _scale;
                            float dy = (1f - _t) * 4f * _scale;
                            fg.TranslateTransform(w / 2f, anchorY + dy);
                            fg.ScaleTransform(scale, scale);
                            fg.TranslateTransform(-w / 2f, -anchorY);
                            using (ImageAttributes ia = new ImageAttributes())
                            {
                                ColorMatrix cm = new ColorMatrix();
                                cm.Matrix33 = opacity;
                                ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                                fg.DrawImage(_sceneCache, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel, ia);
                            }
                        }
                        Blit(final, _winBounds.X, _winBounds.Y, w, h);
                    }
                }
                else
                {
                    ClearSceneCache();
                    using (Bitmap final = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
                    {
                        using (Graphics fg = Graphics.FromImage(final))
                        {
                            SetupGraphics(fg);
                            fg.Clear(Color.Transparent);
                            DrawScene(fg, w, h);
                        }
                        Blit(final, _winBounds.X, _winBounds.Y, w, h);
                    }
                }
            }
            catch { }
            try
            {
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            catch { }
        }

        private void Blit(Bitmap bmp, int x, int y, int w, int h)
        {
            IntPtr hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr memDc = Native.CreateCompatibleDC(IntPtr.Zero);
            IntPtr oldBitmap = Native.SelectObject(memDc, hBitmap);
            try
            {
                Native.POINT pptDst = new Native.POINT();
                pptDst.X = x; pptDst.Y = y;
                Native.SIZE psize = new Native.SIZE();
                psize.Width = w; psize.Height = h;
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
                try { Native.SelectObject(memDc, oldBitmap); } catch { }
                try { Native.DeleteObject(hBitmap); } catch { }
                try { Native.DeleteDC(memDc); } catch { }
            }
        }

        // ───────────────────────── 绘制 ─────────────────────────

        private static Color A(Color c, int a)
        {
            if (a < 0) a = 0;
            if (a > 255) a = 255;
            return Color.FromArgb(a, c.R, c.G, c.B);
        }

        private static Color Tint(Color baseColor, Color tint, float amount)
        {
            int r = (int)(baseColor.R * (1f - amount) + tint.R * amount);
            int gg = (int)(baseColor.G * (1f - amount) + tint.G * amount);
            int b = (int)(baseColor.B * (1f - amount) + tint.B * amount);
            return Color.FromArgb(baseColor.A, Math.Max(0, Math.Min(255, r)), Math.Max(0, Math.Min(255, gg)), Math.Max(0, Math.Min(255, b)));
        }

        private static int ScaleA(int a, float f)
        {
            int v = (int)Math.Round(a * f);
            if (v < 0) return 0;
            if (v > 255) return 255;
            return v;
        }

        /// <summary>径向柔光（中心色 → 边缘透明，无椭圆硬边和斜向条带）。</summary>
        private static void FillRadialGlow(Graphics g, RectangleF rect, Color center, Color edge)
        {
            if (rect.Width <= 1f || rect.Height <= 1f) return;
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddEllipse(rect);
                using (PathGradientBrush b = new PathGradientBrush(p))
                {
                    b.CenterColor = center;
                    Color[] surround = new Color[p.PointCount];
                    for (int i = 0; i < surround.Length; i++) surround[i] = edge;
                    b.SurroundColors = surround;
                    b.CenterPoint = new PointF(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f);
                    g.FillPath(b, p);
                }
            }
        }

        private void DrawScene(Graphics g, int W, int H)
        {
            float s = _scale;
            RectangleF r = new RectangleF(CardMargin * s, CardMargin * s, CardW * s, CardH * s);
            float radius = 26f * s;
            float op = _cfg != null ? Math.Max(0, Math.Min(100, _cfg.PopupOpacity)) / 100f : 0.86f;
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            bool has = sn.HasSession;
            bool playing = has && sn.Playing;
            _hits.Clear();
            _seekRect = RectangleF.Empty;

            DrawGlass(g, r, radius, op, s, W, H);

            float pad = 24f * s;
            // ── 顶部：封面 + 歌名/歌手 + 右上角均衡器 ──
            float coverD = 80f * s;
            RectangleF coverR = new RectangleF(r.X + pad, r.Y + 20f * s, coverD, coverD);
            DrawCoverArt(g, coverR, 18f * s, has && _cover != null, s);

            float waveW = 32f * s;
            RectangleF waveR = new RectangleF(r.Right - pad - waveW, r.Y + 30f * s, waveW, 22f * s);
            DrawWaveform(g, waveR, playing, has, s);

            float infoX = coverR.Right + 16f * s;
            float infoR = waveR.X - 12f * s;
            float infoW = Math.Max(60f * s, infoR - infoX);
            if (has)
            {
                string title = string.IsNullOrEmpty(sn.Title) ? "未知歌曲" : sn.Title;
                string artist = (sn.Artist ?? "").Trim();
                DrawGdiText(g, title, _gdiTitle, Color.FromArgb(255, 252, 253, 255),
                    new RectangleF(infoX, coverR.Y + 8f * s, infoW, 28f * s), StringAlignment.Near, s, 115, true);
                DrawGdiText(g, artist.Length > 0 ? artist : "未知歌手", _gdiArtist, Color.FromArgb(200, 202, 210, 222),
                    new RectangleF(infoX, coverR.Y + 39f * s, infoW, 22f * s), StringAlignment.Near, s, 70, true);
            }
            else
            {
                DrawGdiText(g, "暂无播放", _gdiTitle, Color.FromArgb(255, 252, 253, 255),
                    new RectangleF(infoX, coverR.Y + 8f * s, infoW, 28f * s), StringAlignment.Near, s, 115, false);
                DrawGdiText(g, "打开音乐软件即可显示歌词", _gdiArtist, Color.FromArgb(200, 202, 210, 222),
                    new RectangleF(infoX, coverR.Y + 39f * s, infoW, 22f * s), StringAlignment.Near, s, 70, true);
            }
            AddHit("open", new RectangleF(r.X + pad * 0.5f, r.Y + 8f * s, r.Width - pad, 93f * s));

            // 顶部分隔细线，将歌曲信息与歌词区分开
            DrawHairline(g, r.X + pad, r.Right - pad, r.Y + 101f * s, 28, s);

            // ── 三行歌词：上一句（淡）/ 当前句（加粗逐字高亮）/ 下一句（淡）──
            float lyrX = r.X + pad + 2f * s;
            float lyrW = r.Width - (pad + 2f * s) * 2f;
            if (has)
            {
                string curLine = _lyricLines[1];
                DrawGdiText(g, _lyricLines[0], _gdiLyric, Color.FromArgb(140, 206, 220, 243),
                    new RectangleF(lyrX, r.Y + 106f * s, lyrW, 20f * s), StringAlignment.Center, s, 48, true);
                bool stateLine = curLine.StartsWith("暂无") || curLine.StartsWith("正在匹配") || curLine.StartsWith("未找到") || curLine.StartsWith("♪");
                RectangleF curRect = new RectangleF(lyrX, r.Y + 126f * s, lyrW, 34f * s);
                if (stateLine)
                {
                    DrawGdiText(g, curLine, _gdiLyricCur, Color.FromArgb(208, 220, 234, 248), curRect, StringAlignment.Center, s, 70, true);
                }
                else if (_lyricProgressNow >= 0f)
                {
                    DrawGdiLyricFill(g, curLine, _gdiLyricCur, curRect, _lyricProgressNow, s);
                }
                else
                {
                    DrawGdiText(g, curLine, _gdiLyricCur, Color.FromArgb(255, 252, 253, 255), curRect, StringAlignment.Center, s, 120, true);
                }
                DrawGdiText(g, _lyricLines[2], _gdiLyric, Color.FromArgb(156, 206, 220, 243),
                    new RectangleF(lyrX, r.Y + 162f * s, lyrW, 20f * s), StringAlignment.Center, s, 52, true);
            }

            // ── 进度条行：已播时间 + 进度条 + 剩余时间 ──
            long dur = has ? Math.Max(0, sn.DurationMs) : 0;
            long nowMs = _seekDrag && _seekPreviewMs >= 0 ? _seekPreviewMs : _positionMs;
            if (nowMs < 0) nowMs = 0;
            if (dur > 0 && nowMs > dur) nowMs = dur;
            float progY = r.Y + 198f * s;
            float timeW = 44f * s;
            float timeHR = 18f * s;
            DrawGdiText(g, FormatTime(nowMs), _gdiTime, Color.FromArgb(232, 234, 240, 252),
                new RectangleF(r.X + pad, progY - timeHR / 2f, timeW, timeHR), StringAlignment.Near, s, 80, false);
            DrawGdiText(g, "-" + FormatTime(Math.Max(0, dur - nowMs)), _gdiTime, Color.FromArgb(178, 224, 234, 250),
                new RectangleF(r.Right - pad - timeW, progY - timeHR / 2f, timeW, timeHR), StringAlignment.Far, s, 70, false);

            float barX = r.X + pad + timeW + 12f * s;
            float barR = r.Right - pad - timeW - 12f * s;
            float barW = Math.Max(40f * s, barR - barX);
            float progHover = _seekDrag ? 1f : AnimVal(_hoverAnim, "progress");
            float barH = (4.2f + 1.8f * progHover) * s;
            RectangleF bar = new RectangleF(barX, progY - barH / 2f, barW, barH);
            float prog = dur > 0 ? (float)Math.Max(0.0, Math.Min(1.0, (double)nowMs / dur)) : 0f;
            DrawProgress(g, bar, prog, s, progHover, dur > 0);
            _seekRect = new RectangleF(bar.X - 4f * s, progY - 14f * s, bar.Width + 8f * s, 28f * s);
            AddHit("progress", _seekRect);

            // ── 底部控件：收藏 / 上一首 / 播放暂停（白瓷主按钮）/ 下一首 / 音量输出 ──
            float ctrlY = r.Y + 256f * s;
            float cx = r.X + r.Width / 2f;
            RectangleF starR = new RectangleF(r.X + pad, ctrlY - 21f * s, 42f * s, 42f * s);
            RectangleF prevR = new RectangleF(cx - 84f * s - 21f * s, ctrlY - 21f * s, 42f * s, 42f * s);
            RectangleF playR = new RectangleF(cx - 29f * s, ctrlY - 29f * s, 58f * s, 58f * s);
            RectangleF nextR = new RectangleF(cx + 84f * s - 21f * s, ctrlY - 21f * s, 42f * s, 42f * s);
            RectangleF outR = new RectangleF(r.Right - pad - 42f * s, ctrlY - 21f * s, 42f * s, 42f * s);

            bool ctrlEnabled = has;
            DrawGlassButtonBase(g, starR, "star", true, s);
            DrawStar(g, starR, _fav, s);

            DrawGlassButtonBase(g, prevR, "prev", ctrlEnabled, s);
            DrawGlassButtonBase(g, nextR, "next", ctrlEnabled, s);
            DrawSkipIcon(g, prevR, -1, s, ctrlEnabled ? 236 : 88);
            DrawSkipIcon(g, nextR, 1, s, ctrlEnabled ? 236 : 88);

            DrawPlayButton(g, playR, playing, ctrlEnabled, s);

            DrawGlassButtonBase(g, outR, "output", true, s);
            DrawOutputIcon(g, outR, s);

            AddHit("star", starR);
            AddHit("prev", prevR);
            AddHit("play", playR);
            AddHit("next", nextR);
            AddHit("output", outR);

            DrawToast(g, r, s);
        }

        private void DrawGlass(Graphics g, RectangleF r, float radius, float op, float s, int W, int H)
        {
            string key = string.Format("{0}|{1}|{2}|{3}|{4}|{5}",
                _accent.ToArgb(), _cfg != null ? _cfg.PopupOpacity : -1, W, H, s, _backdropSeq);
            if (_glass == null || _glass.Width != W || _glass.Height != H || _glassKey != key)
            {
                ClearGlassCache();
                if (op > 0.001f)
                {
                    Bitmap bmp = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
                    bool ok = false;
                    try
                    {
                        using (Graphics bg = Graphics.FromImage(bmp))
                        {
                            SetupGraphics(bg);
                            DrawGlassBody(bg, r, radius, op, s, W, H);
                        }
                        DitherGlass(bmp);
                        ok = true;
                    }
                    catch { ok = false; }
                    if (ok) { _glass = bmp; _glassKey = key; }
                    else { try { bmp.Dispose(); } catch { } }
                }
                else
                {
                    _glassKey = key;
                }
            }
            if (_glass != null) g.DrawImageUnscaled(_glass, 0, 0);
        }

        /// <summary>对烘焙好的毛玻璃位图做 ±1 级有序抖动，打散 8bit 渐变产生的等高线/条带。</summary>
        private static void DitherGlass(Bitmap bmp)
        {
            if (bmp == null) return;
            Rectangle rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            BitmapData bd = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                int stride = bd.Stride;
                byte[] buf = new byte[stride * bd.Height];
                Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
                for (int y = 0; y < bd.Height; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < bd.Width; x++)
                    {
                        int i = row + x * 4;
                        int a = buf[i + 3];
                        if (a < 48) continue;
                        int d;
                        unchecked
                        {
                            uint h = (uint)(x * 374761393 + y * 668265263);
                            h = (h ^ (h >> 13)) * 1274126177u;
                            h ^= h >> 16;
                            d = ((h & 1u) == 0u) ? 1 : -1;
                        }
                        int b = buf[i] + d; if (b < 0) b = 0; else if (b > a) b = a;
                        int gg = buf[i + 1] + d; if (gg < 0) gg = 0; else if (gg > a) gg = a;
                        int rr = buf[i + 2] + d; if (rr < 0) rr = 0; else if (rr > a) rr = a;
                        buf[i] = (byte)b; buf[i + 1] = (byte)gg; buf[i + 2] = (byte)rr;
                    }
                }
                Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
            }
            finally { bmp.UnlockBits(bd); }
        }

        private void DrawGlassBody(Graphics g, RectangleF r, float radius, float op, float s, int W, int H)
        {
            // 柔和投影（只随窗口外扩一圈，不产生硬边）
            if (op > 0.001f)
            {
                for (int i = 3; i >= 1; i--)
                {
                    float inset = i * 2.2f * s;
                    RectangleF sr = new RectangleF(r.X - inset + 0.5f * s, r.Y - inset + 4f * s, r.Width + inset * 2f, r.Height + inset * 2f);
                    using (GraphicsPath sp = GlassUi.Round(sr, radius + inset))
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)Math.Round((i == 1 ? 40 : (i == 2 ? 26 : 14)) * op), 0, 0, 0)))
                        g.FillPath(sb, sp);
                }
            }
            if (op <= 0.001f) return;

            Color ac = _accent;
            Color warm = Color.FromArgb(255, 146, 96);
            int baseA = ScaleA(255, op);
            Color topC = Color.FromArgb(baseA, 20, 24, 36);
            Color midC = Color.FromArgb(baseA, 12, 15, 25);
            Color botC = Tint(Color.FromArgb(baseA, 8, 10, 18), ac, 0.10f);

            using (GraphicsPath path = GlassUi.Round(r, radius))
            {
                GraphicsState st = g.Save();
                try
                {
                    g.SetClip(path, CombineMode.Intersect);
                    bool useBackdrop = _backdrop != null && _backdrop.Width == W && _backdrop.Height == H;
                    if (useBackdrop)
                    {
                        g.DrawImage(_backdrop, 0, 0);
                        // 轻压暗模糊底，避免浅色网页透过毛玻璃后发白发灰、削弱文字对比
                        using (SolidBrush dim = new SolidBrush(Color.FromArgb(72, 6, 9, 18)))
                            g.FillRectangle(dim, r);
                    }
                    using (LinearGradientBrush b = new LinearGradientBrush(new PointF(r.Left, r.Top), new PointF(r.Left, r.Bottom), topC, botC))
                    {
                        ColorBlend cb = new ColorBlend(3);
                        cb.Colors = new Color[] { topC, midC, botC };
                        cb.Positions = new float[] { 0f, 0.46f, 1f };
                        b.InterpolationColors = cb;
                        g.FillPath(b, path);
                    }
                    // 主题色/暖色气氛柔光（低浓度径向渐变，边缘自然消失，避免脏雾和椭圆硬边）
                    FillRadialGlow(g,
                        new RectangleF(r.X + r.Width * 0.16f - r.Width * 0.56f, r.Y + r.Height * 0.12f - r.Height * 0.70f, r.Width * 1.12f, r.Height * 1.40f),
                        Color.FromArgb(ScaleA(44, op), ac.R, ac.G, ac.B), Color.FromArgb(0, ac.R, ac.G, ac.B));
                    FillRadialGlow(g,
                        new RectangleF(r.Right - r.Width * 0.12f - r.Width * 0.44f, r.Y + r.Height * 0.06f - r.Height * 0.58f, r.Width * 0.88f, r.Height * 1.16f),
                        Color.FromArgb(ScaleA(24, op), warm.R, warm.G, warm.B), Color.FromArgb(0, warm.R, warm.G, warm.B));
                    // 左上液态高光团
                    FillRadialGlow(g,
                        new RectangleF(r.X + r.Width * 0.24f - r.Width * 0.46f, r.Y + r.Height * 0.08f - r.Height * 0.42f, r.Width * 0.92f, r.Height * 0.84f),
                        Color.FromArgb(ScaleA(16, op), 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
                    // 底部中央主题色氛围光（托住播放控件区域）
                    FillRadialGlow(g,
                        new RectangleF(r.X + r.Width * 0.50f - r.Width * 0.42f, r.Y + r.Height * 0.84f - r.Height * 0.34f, r.Width * 0.84f, r.Height * 0.68f),
                        Color.FromArgb(ScaleA(26, op), ac.R, ac.G, ac.B), Color.FromArgb(0, ac.R, ac.G, ac.B));
                    // 顶部高光带
                    RectangleF sheen = new RectangleF(r.X, r.Y, r.Width, r.Height * 0.22f);
                    using (LinearGradientBrush sb = new LinearGradientBrush(new PointF(r.X, r.Y), new PointF(r.X, r.Y + r.Height * 0.22f), Color.FromArgb(ScaleA(12, op), 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                        g.FillRectangle(sb, sheen);
                    // 底部主题反光
                    Color bounce = Tint(ac, warm, 0.35f);
                    RectangleF bot = new RectangleF(r.X, r.Bottom - r.Height * 0.42f, r.Width, r.Height * 0.42f);
                    using (LinearGradientBrush bb = new LinearGradientBrush(new PointF(r.X, bot.Y), new PointF(r.X, r.Bottom), Color.FromArgb(0, bounce.R, bounce.G, bounce.B), Color.FromArgb(ScaleA(26, op), bounce.R, bounce.G, bounce.B)))
                        g.FillRectangle(bb, bot);
                    // 底部轻微压暗，让底部控件更稳
                    RectangleF vg = new RectangleF(r.X, r.Bottom - r.Height * 0.30f, r.Width, r.Height * 0.30f);
                    using (LinearGradientBrush vb = new LinearGradientBrush(new PointF(r.X, vg.Y), new PointF(r.X, r.Bottom), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(ScaleA(52, op), 0, 0, 0)))
                        g.FillRectangle(vb, vg);
                }
                finally { g.Restore(st); }
            }

            // 外描边 + 内高光边，形成暗色液态玻璃的轮廓与厚度
            using (GraphicsPath rim = GlassUi.Round(r, radius))
            using (Pen p = new Pen(Color.FromArgb(ScaleA(140, op), 0, 0, 0), 1f)) g.DrawPath(p, rim);
            float rimInset = 1.1f * s;
            using (GraphicsPath ip = GlassUi.Round(new RectangleF(r.X + rimInset, r.Y + rimInset, r.Width - rimInset * 2f, r.Height - rimInset * 2f), Math.Max(2f, radius - rimInset)))
            using (LinearGradientBrush rimB = new LinearGradientBrush(new PointF(r.X, r.Top), new PointF(r.X, r.Bottom), Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 255, 255, 255)))
            {
                ColorBlend rb = new ColorBlend(3);
                rb.Colors = new Color[]
                {
                    Color.FromArgb(ScaleA(168, op), 255, 255, 255),
                    Color.FromArgb(ScaleA(20, op), 255, 255, 255),
                    Color.FromArgb(ScaleA(72, op), 255, 255, 255)
                };
                rb.Positions = new float[] { 0f, 0.46f, 1f };
                rimB.InterpolationColors = rb;
                using (Pen p = new Pen(rimB, 1.2f)) g.DrawPath(p, ip);
            }
            float lx1 = r.X + Math.Min(radius * 0.96f, r.Width * 0.22f);
            float lx2 = r.Right - Math.Min(radius * 0.96f, r.Width * 0.22f);
            using (LinearGradientBrush hpB = new LinearGradientBrush(new RectangleF(r.X, r.Y, Math.Max(1f, r.Width), 3f), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0f))
            {
                ColorBlend hb = new ColorBlend(3);
                hb.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(ScaleA(150, op), 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                hb.Positions = new float[] { 0f, 0.5f, 1f };
                hpB.InterpolationColors = hb;
                using (Pen hp = new Pen(hpB, 1.4f))
                {
                    hp.StartCap = LineCap.Round; hp.EndCap = LineCap.Round;
                    g.DrawLine(hp, lx1, r.Y + 1.4f * s, lx2, r.Y + 1.4f * s);
                }
            }
            using (Pen bp = new Pen(Color.FromArgb(ScaleA(54, op), Tint(ac, warm, 0.5f)), 1.1f))
            {
                bp.StartCap = LineCap.Round; bp.EndCap = LineCap.Round;
                g.DrawLine(bp, lx1, r.Bottom - 1.5f * s, lx2, r.Bottom - 1.5f * s);
            }
        }

        private void DrawHairline(Graphics g, float x1, float x2, float y, int alpha, float s)
        {
            if (x2 <= x1 + 2f || alpha <= 0) return;
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(x1, y - 1f, x2 - x1, 2.5f), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(alpha, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                cb.Positions = new float[] { 0f, 0.5f, 1f };
                lb.InterpolationColors = cb;
                using (Pen p = new Pen(lb, 1f * s))
                    g.DrawLine(p, x1, y, x2, y);
            }
        }

        private void DrawCoverArt(Graphics g, RectangleF r, float radius, bool hasCover, float s)
        {
            // 封面背后主题色柔光（径向渐隐，不留椭圆硬边）
            if (hasCover)
            {
                FillRadialGlow(g,
                    new RectangleF(r.X - 18f * s, r.Y - 14f * s, r.Width + 36f * s, r.Height + 40f * s),
                    Color.FromArgb(74, _accent.R, _accent.G, _accent.B), Color.FromArgb(0, _accent.R, _accent.G, _accent.B));
            }
            using (GraphicsPath sp = GlassUi.Round(new RectangleF(r.X + 0.5f, r.Y + 2.5f * s, r.Width, r.Height), radius))
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(78, 0, 0, 0)))
                g.FillPath(sh, sp);
            using (GraphicsPath path = GlassUi.Round(r, radius))
            {
                GraphicsState st = g.Save();
                try
                {
                    g.SetClip(path, CombineMode.Intersect);
                    if (hasCover && _cover != null)
                    {
                        float ia = (float)_cover.Width / Math.Max(1, _cover.Height);
                        float ta = r.Width / Math.Max(1f, r.Height);
                        RectangleF src;
                        if (ia > ta)
                        {
                            float sw = _cover.Height * ta;
                            src = new RectangleF((_cover.Width - sw) / 2f, 0, sw, _cover.Height);
                        }
                        else
                        {
                            float sh = _cover.Width / Math.Max(0.01f, ta);
                            src = new RectangleF(0, (_cover.Height - sh) / 2f, _cover.Width, sh);
                        }
                        g.DrawImage(_cover, r, src, GraphicsUnit.Pixel);
                        // 底部微暗渐变（渐变跨度覆盖整个封面高度，避免 GDI+ 在渐变范围外平铺造成横向断层）
                        using (LinearGradientBrush dk = new LinearGradientBrush(new PointF(r.X, r.Top), new PointF(r.X, r.Bottom), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(42, 0, 0, 0)))
                        {
                            ColorBlend dcb = new ColorBlend(3);
                            dcb.Colors = new Color[] { Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(42, 0, 0, 0) };
                            dcb.Positions = new float[] { 0f, 0.55f, 1f };
                            dk.InterpolationColors = dcb;
                            g.FillRectangle(dk, r);
                        }
                    }
                    else
                    {
                        Color ac = _accent;
                        using (LinearGradientBrush b = new LinearGradientBrush(r, A(Tint(ac, Color.White, 0.25f), 245), A(Tint(ac, Color.Black, 0.25f), 245), 45f))
                            g.FillPath(b, path);
                        DrawNoteGlyph(g, new RectangleF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.20f, r.Width * 0.56f, r.Height * 0.60f), Color.FromArgb(232, 255, 255, 255));
                    }
                    // 顶部细微高光（同样让渐变跨越整个封面高度，后半段保持全透明）
                    using (LinearGradientBrush hl = new LinearGradientBrush(new PointF(r.X, r.Top), new PointF(r.X, r.Bottom), Color.FromArgb(30, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                    {
                        ColorBlend hcb = new ColorBlend(3);
                        hcb.Colors = new Color[] { Color.FromArgb(30, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                        hcb.Positions = new float[] { 0f, 0.5f, 1f };
                        hl.InterpolationColors = hcb;
                        g.FillRectangle(hl, r);
                    }
                }
                finally { g.Restore(st); }
            }
            using (GraphicsPath edge = GlassUi.Round(r, radius))
            using (Pen ep = new Pen(Color.FromArgb(86, 0, 0, 0), 1f)) g.DrawPath(ep, edge);
            float inset = 0.9f * s;
            using (GraphicsPath ip = GlassUi.Round(new RectangleF(r.X + inset, r.Y + inset, r.Width - inset * 2f, r.Height - inset * 2f), Math.Max(2f, radius - inset)))
            using (LinearGradientBrush ib = new LinearGradientBrush(new PointF(r.X, r.Y), new PointF(r.X, r.Bottom), Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 255, 255, 255)))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { Color.FromArgb(150, 255, 255, 255), Color.FromArgb(34, 255, 255, 255), Color.FromArgb(64, 255, 255, 255) };
                cb.Positions = new float[] { 0f, 0.5f, 1f };
                ib.InterpolationColors = cb;
                using (Pen p = new Pen(ib, 1.1f * s)) g.DrawPath(p, ip);
            }
        }

        private static void DrawNoteGlyph(Graphics g, RectangleF b, Color c)
        {
            using (SolidBrush sb = new SolidBrush(c))
            using (Pen p = new Pen(c, Math.Max(1.6f, b.Width * 0.085f)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                float x = b.X, y = b.Y, w = b.Width, h = b.Height;
                g.FillEllipse(sb, x + w * 0.14f, y + h * 0.63f, w * 0.27f, h * 0.18f);
                g.DrawLine(p, x + w * 0.41f, y + h * 0.70f, x + w * 0.41f, y + h * 0.20f);
                g.DrawLine(p, x + w * 0.41f, y + h * 0.20f, x + w * 0.82f, y + h * 0.13f);
                g.DrawLine(p, x + w * 0.82f, y + h * 0.16f, x + w * 0.82f, y + h * 0.62f);
                g.FillEllipse(sb, x + w * 0.56f, y + h * 0.56f, w * 0.27f, h * 0.18f);
            }
        }

        private void DrawWaveform(Graphics g, RectangleF r, bool playing, bool hasSession, float s)
        {
            float[] baseH = { 5f, 10f, 17f, 8f, 13f };
            float barW = 3f * s;
            float gap = 3.6f * s;
            float total = baseH.Length * barW + (baseH.Length - 1) * gap;
            float x0 = r.X + (r.Width - total) / 2f;
            float cy = r.Y + r.Height / 2f;
            double t = Environment.TickCount / 1000.0;
            int alphaTop = !hasSession ? 84 : (playing ? 242 : 152);
            int alphaBot = !hasSession ? 54 : (playing ? 214 : 108);
            Color topC = Color.FromArgb(alphaTop, 255, 255, 255);
            Color botC = A(Tint(_accent, Color.White, 0.58f), alphaBot);
            using (LinearGradientBrush lb = new LinearGradientBrush(new PointF(0, r.Top), new PointF(0, r.Bottom), topC, botC))
            {
                for (int i = 0; i < baseH.Length; i++)
                {
                    float h = baseH[i] * s;
                    if (playing)
                    {
                        double ph = t * 5.4 + i * 1.31;
                        h += (float)(Math.Sin(ph) * 2.0 + Math.Sin(ph * 1.73 + 0.9) * 1.15) * s;
                    }
                    else if (hasSession) h *= 0.66f;
                    else h *= 0.72f;
                    if (h < 3f * s) h = 3f * s;
                    if (h > r.Height) h = r.Height;
                    using (GraphicsPath bp = GlassUi.Round(new RectangleF(x0 + i * (barW + gap), cy - h / 2f, barW, h), barW / 2f))
                        g.FillPath(lb, bp);
                }
            }
        }

        private void DrawProgress(Graphics g, RectangleF bar, float prog, float s, float hoverAmt, bool showThumb)
        {
            float rad = bar.Height / 2f;
            using (GraphicsPath bgp = GlassUi.Round(bar, rad))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(38, 255, 255, 255)))
                g.FillPath(bg, bgp);
            Color c2 = Tint(_accent, Color.White, 0.55f);
            if (prog > 0.0005f)
            {
                float fw = Math.Max(bar.Height, bar.Width * prog);
                fw = Math.Min(bar.Width, fw);
                if (hoverAmt > 0.02f)
                {
                    RectangleF gl = new RectangleF(bar.X, bar.Y - 1.6f * s, fw, bar.Height + 3.2f * s);
                    using (GraphicsPath gp = GlassUi.Round(gl, gl.Height / 2f))
                    using (SolidBrush gb = new SolidBrush(Color.FromArgb((int)Math.Round(34 * hoverAmt), c2.R, c2.G, c2.B)))
                        g.FillPath(gb, gp);
                }
                RectangleF fill = new RectangleF(bar.X, bar.Y, fw, bar.Height);
                Color c1 = Color.FromArgb(255, 255, 255, 255);
                using (GraphicsPath fp = GlassUi.Round(fill, rad))
                using (LinearGradientBrush fb = new LinearGradientBrush(new PointF(bar.X, 0), new PointF(bar.Right, 0), c1, c2))
                    g.FillPath(fb, fp);
            }
            if (showThumb)
            {
                float tx = bar.X + bar.Width * Math.Max(0f, Math.Min(1f, prog));
                if (tx < bar.X + 1f) tx = bar.X + 1f;
                if (tx > bar.Right - 1f) tx = bar.Right - 1f;
                float tr = (3.8f + 1.7f * hoverAmt) * s;
                float tcy = bar.Y + bar.Height / 2f;
                using (SolidBrush sh = new SolidBrush(Color.FromArgb(76, 0, 0, 0)))
                    g.FillEllipse(sh, tx - tr, tcy - tr + 1.2f * s, tr * 2f, tr * 2f);
                if (hoverAmt > 0.02f)
                {
                    float hr = tr + 2.8f * s;
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)Math.Round(64 * hoverAmt), 255, 255, 255)))
                        g.FillEllipse(hb, tx - hr, tcy - hr, hr * 2f, hr * 2f);
                }
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 255, 255, 255)))
                    g.FillEllipse(tb, tx - tr, tcy - tr, tr * 2f, tr * 2f);
            }
        }

        private void DrawGlassButtonBase(Graphics g, RectangleF r, string key, bool enabled, float s)
        {
            float hover = enabled ? AnimVal(_hoverAnim, key) : 0f;
            float press = enabled ? AnimVal(_pressAnim, key) : 0f;
            float k = 1f + 0.03f * hover - 0.045f * press;
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            float rad = r.Width / 2f * k;
            RectangleF br = new RectangleF(cx - rad, cy - rad, rad * 2f, rad * 2f);
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(38, 0, 0, 0)))
                g.FillEllipse(sh, new RectangleF(br.X, br.Y + 1.5f * s, br.Width, br.Height));
            int topA = (int)Math.Round((enabled ? 18 : 10) + 44 * hover + 24 * press);
            int botA = (int)Math.Round((enabled ? 8 : 5) + 22 * hover + 14 * press);
            if (topA < 0) topA = 0; if (topA > 255) topA = 255;
            if (botA < 0) botA = 0; if (botA > 255) botA = 255;
            using (LinearGradientBrush bg = new LinearGradientBrush(new PointF(0, br.Top), new PointF(0, br.Bottom),
                Color.FromArgb(topA, 255, 255, 255), Color.FromArgb(botA, 255, 255, 255)))
                g.FillEllipse(bg, br);
            int rimA = (int)Math.Round((enabled ? 32 : 16) + 46 * hover);
            if (rimA > 255) rimA = 255;
            using (Pen rim = new Pen(Color.FromArgb(rimA, 255, 255, 255), 1f * s))
                g.DrawEllipse(rim, br);
        }

        private void DrawPlayButton(Graphics g, RectangleF r, bool playing, bool enabled, float s)
        {
            float hover = AnimVal(_hoverAnim, "play");
            float press = AnimVal(_pressAnim, "play");
            float k = 1f + 0.035f * hover - 0.05f * press;
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            float rad = r.Width / 2f * k;
            RectangleF br = new RectangleF(cx - rad, cy - rad, rad * 2f, rad * 2f);
            if (hover > 0.015f)
            {
                float hr = rad + 4f * s;
                using (Pen hp = new Pen(Color.FromArgb((int)Math.Round(56 * hover), 255, 255, 255), 1.5f * s))
                    g.DrawEllipse(hp, new RectangleF(cx - hr, cy - hr, hr * 2f, hr * 2f));
            }
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(92, 0, 0, 0)))
                g.FillEllipse(sh, new RectangleF(br.X + 0.5f * s, br.Y + 3f * s, br.Width, br.Height));
            Color top = enabled ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(160, 240, 244, 252);
            Color bot = enabled ? A(Tint(Color.FromArgb(232, 235, 244), _accent, 0.14f), 255) : Color.FromArgb(120, 210, 216, 228);
            using (LinearGradientBrush bg = new LinearGradientBrush(new PointF(0, br.Top), new PointF(0, br.Bottom), top, bot))
                g.FillEllipse(bg, br);
            using (Pen rim = new Pen(Color.FromArgb(205, 255, 255, 255), 1.2f * s))
                g.DrawEllipse(rim, new RectangleF(br.X + 0.6f * s, br.Y + 0.6f * s, br.Width - 1.2f * s, br.Height - 1.2f * s));
            DrawPlayPauseGlyph(g, br, playing, enabled ? Color.FromArgb(255, 18, 24, 40) : Color.FromArgb(150, 18, 24, 40), s);
        }

        private void DrawStar(Graphics g, RectangleF box, bool filled, float s)
        {
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            float pop = _favPop;
            if (filled)
            {
                float gr = (15.5f + 4.5f * pop) * s;
                int ga = (int)Math.Round(Math.Min(84f, 42f + 34f * pop));
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(ga, _accent.R, _accent.G, _accent.B)))
                    g.FillEllipse(glow, cx - gr, cy - gr + 0.6f * s, gr * 2f, gr * 2f);
            }
            float k = 1f + 0.28f * pop;
            float outer = 11.3f * s * k, inner = 5.0f * s * k;
            PointF[] pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double ang = -Math.PI / 2.0 + i * Math.PI / 5.0;
                float rad = (i % 2 == 0) ? outer : inner;
                pts[i] = new PointF(cx + (float)Math.Cos(ang) * rad, cy + (float)Math.Sin(ang) * rad + 0.6f * s);
            }
            if (filled)
            {
                Color top = Color.FromArgb(255, 255, 255, 255);
                Color bot = Tint(_accent, Color.White, 0.30f);
                using (LinearGradientBrush sb = new LinearGradientBrush(new PointF(cx, cy - outer), new PointF(cx, cy + outer), top, bot))
                    g.FillPolygon(sb, pts);
                using (Pen edge = new Pen(Color.FromArgb(120, 255, 255, 255), 1.1f * s))
                {
                    edge.LineJoin = LineJoin.Round;
                    g.DrawPolygon(edge, pts);
                }
            }
            else
            {
                using (Pen p = new Pen(Color.FromArgb(232, 250, 250, 252), 1.8f * s))
                {
                    p.LineJoin = LineJoin.Round;
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.DrawPolygon(p, pts);
                }
            }
        }

        private float ToastOpacity()
        {
            if (_toastText.Length == 0) return 0f;
            int elapsed = unchecked(Environment.TickCount - _toastStart);
            if (elapsed < 0) elapsed = 0;
            const int Hold = 1500;
            if (elapsed >= Hold) return 0f;
            if (elapsed < 140) return elapsed / 140f;
            if (elapsed > Hold - 320) return Math.Max(0f, (Hold - elapsed) / 320f);
            return 1f;
        }

        private void ShowToast(string text)
        {
            _toastText = text ?? "";
            _toastStart = _toastText.Length > 0 ? Environment.TickCount : 0;
            KickAnim();
        }

        private void DrawToast(Graphics g, RectangleF card, float s)
        {
            float op = ToastOpacity();
            if (op <= 0.01f || _toastText.Length == 0 || _gdiToast == null) return;
            string fitted = FitGdiText(_toastText, _gdiToast, card.Width - 84f * s);
            Bitmap mask = GetGdiMask(fitted, _gdiToast);
            if (mask == null) return;
            int tw = mask.Width - 3;
            float w = Math.Min(card.Width - 48f * s, Math.Max(96f * s, tw + 34f * s));
            float h = 28f * s;
            RectangleF tr = new RectangleF(card.X + (card.Width - w) / 2f, card.Y + 198f * s - h / 2f, w, h);
            using (GraphicsPath path = GlassUi.Round(tr, h / 2f))
            {
                using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)Math.Round(236 * op), 14, 17, 27)))
                    g.FillPath(bg, path);
                using (Pen border = new Pen(Color.FromArgb((int)Math.Round(64 * op), 255, 255, 255), 1f * s))
                    g.DrawPath(border, path);
            }
            Bitmap col = GetGdiColored(fitted, _gdiToast, Color.FromArgb(255, 250, 251, 253), Color.FromArgb(255, 250, 251, 253), 255);
            int ix = (int)Math.Round(tr.X + (tr.Width - tw) / 2f) - 1;
            int iy = (int)Math.Round(tr.Y + (tr.Height - (mask.Height - 3)) / 2f) - 1;
            DrawMaskFaded(g, col, ix, iy, op);
        }

        private void DrawSkipIcon(Graphics g, RectangleF box, int dir, float s)
        {
            DrawSkipIcon(g, box, dir, s, 255);
        }

        private void DrawSkipIcon(Graphics g, RectangleF box, int dir, float s, int alpha)
        {
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            float h = 18f * s, ht = h / 2f;
            float barW = 3f * s, gap = 1.5f * s, triW = 7.6f * s;
            float total = barW + gap + triW + gap + triW;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, 250, 250, 252)))
            {
                if (dir < 0)
                {
                    float x0 = cx - total / 2f;
                    g.FillRectangle(b, x0, cy - ht, barW, h);
                    float x1 = x0 + barW + gap;
                    g.FillPolygon(b, new PointF[]
                    {
                        new PointF(x1 + triW, cy - ht),
                        new PointF(x1 + triW, cy + ht),
                        new PointF(x1, cy)
                    });
                    float x2 = x1 + triW + gap;
                    g.FillPolygon(b, new PointF[]
                    {
                        new PointF(x2 + triW, cy - ht),
                        new PointF(x2 + triW, cy + ht),
                        new PointF(x2, cy)
                    });
                }
                else
                {
                    float x0 = cx + total / 2f;
                    g.FillRectangle(b, x0 - barW, cy - ht, barW, h);
                    float x1 = x0 - barW - gap;
                    g.FillPolygon(b, new PointF[]
                    {
                        new PointF(x1 - triW, cy - ht),
                        new PointF(x1 - triW, cy + ht),
                        new PointF(x1, cy)
                    });
                    float x2 = x1 - triW - gap;
                    g.FillPolygon(b, new PointF[]
                    {
                        new PointF(x2 - triW, cy - ht),
                        new PointF(x2 - triW, cy + ht),
                        new PointF(x2, cy)
                    });
                }
            }
        }

        private void DrawPlayPauseGlyph(Graphics g, RectangleF box, bool playing, Color color, float s)
        {
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            using (SolidBrush b = new SolidBrush(color))
            {
                if (playing)
                {
                    float bw = 5.6f * s, gap = 4.8f * s, h = 23f * s;
                    using (GraphicsPath p1 = GlassUi.Round(new RectangleF(cx - gap / 2f - bw, cy - h / 2f, bw, h), 1.6f * s))
                    using (GraphicsPath p2 = GlassUi.Round(new RectangleF(cx + gap / 2f, cy - h / 2f, bw, h), 1.6f * s))
                    {
                        g.FillPath(b, p1);
                        g.FillPath(b, p2);
                    }
                }
                else
                {
                    float h = 21f * s;
                    float half = 9.6f * s;
                    float ox = cx + 2.4f * s;
                    g.FillPolygon(b, new PointF[]
                    {
                        new PointF(ox - half, cy - h / 2f),
                        new PointF(ox + half, cy),
                        new PointF(ox - half, cy + h / 2f)
                    });
                }
            }
        }

        private void DrawOutputIcon(Graphics g, RectangleF box, float s)
        {
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            float ox = cx - 3.8f * s;
            int alpha = 232;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, 250, 250, 252)))
            using (Pen p = new Pen(Color.FromArgb(alpha, 250, 250, 252), 1.7f * s))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                float x0 = ox - 10.2f * s, x1 = ox - 5.4f * s, x2 = ox + 0.8f * s;
                using (GraphicsPath body = new GraphicsPath())
                {
                    body.AddPolygon(new PointF[]
                    {
                        new PointF(x0, cy - 2.9f * s),
                        new PointF(x1, cy - 2.9f * s),
                        new PointF(x2, cy - 7.8f * s),
                        new PointF(x2, cy + 7.8f * s),
                        new PointF(x1, cy + 2.9f * s),
                        new PointF(x0, cy + 2.9f * s)
                    });
                    g.FillPath(b, body);
                }
                // 两道声波
                g.DrawArc(p, ox + 1.8f * s, cy - 5.4f * s, 10.8f * s, 10.8f * s, -48f, 96f);
                g.DrawArc(p, ox + 1.8f * s, cy - 9.0f * s, 18.0f * s, 18.0f * s, -48f, 96f);
            }
        }

        private static string FormatTime(long ms)
        {
            if (ms < 0) ms = 0;
            long total = ms / 1000L;
            long m = total / 60L;
            long sec = total % 60L;
            return m + ":" + sec.ToString("00");
        }

        private void AddHit(string key, RectangleF rect)
        {
            Hit h = new Hit();
            h.Key = key;
            h.Rect = rect;
            _hits.Add(h);
        }

        private string HitAt(Point p)
        {
            for (int i = _hits.Count - 1; i >= 0; i--)
                if (_hits[i].Rect.Contains(p.X, p.Y)) return _hits[i].Key;
            return "";
        }

        private long SeekFromX(int x)
        {
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            if (sn == null || !sn.HasSession || sn.DurationMs <= 0 || _seekRect.Width <= 1f) return 0;
            float f = (x - _seekRect.X) / _seekRect.Width;
            if (f < 0f) f = 0f;
            if (f > 1f) f = 1f;
            return (long)(sn.DurationMs * f);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_seekDrag)
            {
                _seekPreviewMs = SeekFromX(e.X);
                _dirty = true;
                RenderNow();
                return;
            }
            string hk = HitAt(e.Location);
            if (hk != _hoverKey)
            {
                _hoverKey = hk;
                KickAnim();
                RenderNow();
            }
            try { Cursor = (hk.Length > 0 && hk != "open") ? Cursors.Hand : Cursors.Default; } catch { }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverKey.Length > 0 && !_seekDrag)
            {
                _hoverKey = "";
                KickAnim();
                RenderNow();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                TaskbarMediaSnapshot rsn = _snap ?? TaskbarMediaSnapshot.Empty;
                if (HitAt(e.Location) == "star" || !rsn.HasSession)
                {
                    _pressedKey = "";
                    _hoverKey = "";
                    KickAnim();
                    OpenFavorites();
                }
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            string hk = HitAt(e.Location);
            if (hk == "progress")
            {
                TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
                if (!sn.HasSession || sn.DurationMs <= 0) return;
                _seekDrag = true;
                _seekPreviewMs = SeekFromX(e.X);
                KickAnim();
                RenderNow();
                return;
            }
            if (hk.Length > 0)
            {
                _pressedKey = hk;
                _hoverKey = hk;
                KickAnim();
                RenderNow();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (_seekDrag)
            {
                long target = SeekFromX(e.X);
                _seekDrag = false;
                _seekPreviewMs = -1;
                _hoverKey = HitAt(e.Location);
                KickAnim();
                RenderNow();
                if (target > 0 && _onSeek != null) { try { _onSeek(target); } catch { } }
                return;
            }
            string was = _pressedKey;
            _pressedKey = "";
            if (was.Length > 0) KickAnim();
            _dirty = true;
            if (was.Length > 0 && HitAt(e.Location) == was)
            {
                if (was == "star")
                {
                    TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
                    if (!sn.HasSession) OpenFavorites();
                    else
                    {
                        string key = MediaFavoritesStore.BuildKey(sn);
                        if (key.Length == 0) ShowToast("未识别到当前歌曲");
                        else
                        {
                            bool nowFav = MediaFavoritesStore.Toggle(sn);
                            _favKey = key;
                            _fav = nowFav;
                            _favPop = 1f;
                            ShowToast(nowFav ? "已收藏 · 右键星标可查看收藏夹" : "已取消收藏");
                            KickAnim();
                        }
                    }
                }
                else if (was == "output") { if (_onOutput != null) { try { _onOutput(); } catch { } } }
                else if (_onAction != null)
                {
                    TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
                    if ((was == "prev" || was == "play" || was == "next") && !sn.HasSession) { RenderNow(); return; }
                    try { _onAction(was); } catch { }
                }
            }
            RenderNow();
        }

        private void OpenFavorites()
        {
            if (_onFavorites != null) { try { _onFavorites(); } catch { } }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { MediaFavoritesStore.Changed -= OnFavoritesChanged; } catch { }
                try { _timer.Stop(); _timer.Dispose(); } catch { }
                try { ClearSceneCache(); } catch { }
                try { ClearBackdrop(); } catch { }
                try { ClearGlassCache(); } catch { }
                try { if (_cover != null) { _cover.Dispose(); _cover = null; } } catch { }
                DisposeFonts();
            }
            base.Dispose(disposing);
        }
    }
}