using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// 任务栏内嵌媒体卡片点击后弹出的紧凑音乐卡片：
    /// 深色液态玻璃底 + 圆角封面 + 歌名/歌手 + 当前歌词 + 进度/时间 + 收藏/上一首/播放/下一首/输出。
    /// 独立分层窗口，不抢焦点；透明度从 TaskbarLyricsConfig.PopupOpacity 读取。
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
        private Font _fTitle, _fArtist, _fLyric, _fLyricCur, _fTime;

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

        private void RebuildFontsIfNeeded()
        {
            if (_fTitle != null && Math.Abs(_fontScale - _scale) < 0.01f) return;
            _fontScale = _scale;
            DisposeFonts();
            float s = _scale;
            _fTitle = new Font("Microsoft YaHei UI", 17.4f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fArtist = new Font("Microsoft YaHei UI", 12.4f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fLyric = new Font("Microsoft YaHei UI", 12.8f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fLyricCur = new Font("Microsoft YaHei UI", 15.8f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fTime = new Font("Microsoft YaHei UI", 11.8f * s, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        private float _fontScale;
        private void DisposeFonts()
        {
            try { if (_fTitle != null) _fTitle.Dispose(); } catch { }
            try { if (_fArtist != null) _fArtist.Dispose(); } catch { }
            try { if (_fLyric != null) _fLyric.Dispose(); } catch { }
            try { if (_fLyricCur != null) _fLyricCur.Dispose(); } catch { }
            try { if (_fTime != null) _fTime.Dispose(); } catch { }
            _fTitle = null; _fArtist = null; _fLyric = null; _fLyricCur = null; _fTime = null;
        }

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
            long pos = _seekDrag && _seekPreviewMs >= 0 ? _seekPreviewMs : _positionMs;
            int op = _cfg != null ? Math.Max(0, Math.Min(100, _cfg.PopupOpacity)) : 86;
            return (int)Math.Round(_scale * 100f) + "|" + op + "|"
                + _accent.ToArgb() + "|" + _winBounds.X + "," + _winBounds.Y + "|"
                + (has ? "1" : "0") + (sn.Playing ? "1" : "0") + "|"
                + (sn.Title ?? "") + "|" + (sn.Artist ?? "") + "|" + string.Join("\u0001", _lyricLines) + "|"
                + ((int)Math.Round(_lyricProgressNow * 200f)).ToString() + "|"
                + (sn.DurationMs > 0 ? (pos * 500L / sn.DurationMs).ToString() : "0") + "|"
                + (sn.DurationMs > 0 ? (pos / 1000L).ToString() : "0") + "|"
                + (_fav ? "1" : "0") + "|" + ((int)Math.Round(_favPop * 100f)) + "|"
                + _toastText + "|" + ((int)Math.Round(ToastOpacity() * 24f)) + "|"
                + _hoverKey + "|" + _pressedKey + "|"
                + TableSig(_hoverAnim) + "|" + TableSig(_pressAnim) + "|"
                + (_coverTrackKey ?? "") + "|" + (_seekDrag ? "s" : "");
        }

        private string BuildSig()
        {
            return (int)Math.Round(_t * 1000f) + "|" + BuildSceneSig();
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

        private void DrawScene(Graphics g, int W, int H)
        {
            float s = _scale;
            RectangleF r = new RectangleF(CardMargin * s, CardMargin * s, CardW * s, CardH * s);
            float radius = 27f * s;
            float op = _cfg != null ? Math.Max(0, Math.Min(100, _cfg.PopupOpacity)) / 100f : 0.86f;
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            bool has = sn.HasSession;
            bool playing = has && sn.Playing;
            _hits.Clear();
            _seekRect = RectangleF.Empty;

            DrawGlass(g, r, radius, op, s);

            float pad = 22f * s;
            // 顶部：封面略收小，歌名 / 歌手分两行；给下方多行歌词腾出空间
            float coverD = 78f * s;
            RectangleF coverR = new RectangleF(r.X + pad, r.Y + 18f * s, coverD, coverD);
            DrawCoverArt(g, coverR, 16f * s, has, s);

            float waveW = 28f * s;
            RectangleF waveR = new RectangleF(r.Right - pad - waveW, r.Y + 22f * s, waveW, 22f * s);
            DrawWaveform(g, waveR, playing, s);

            float infoX = coverR.Right + 16f * s;
            float infoR = waveR.X - 10f * s;
            float infoW = Math.Max(60f * s, infoR - infoX);
            if (has)
            {
                string title = string.IsNullOrEmpty(sn.Title) ? "未知歌曲" : sn.Title;
                string artist = (sn.Artist ?? "").Trim();
                DrawTrim(g, title, _fTitle, Color.FromArgb(255, 250, 250, 252),
                    new RectangleF(infoX, coverR.Y + 10f * s, infoW, 27f * s), StringAlignment.Near);
                DrawTrim(g, artist.Length > 0 ? artist : "未知歌手", _fArtist, Color.FromArgb(208, 214, 228, 244),
                    new RectangleF(infoX, coverR.Y + 38f * s, infoW, 20f * s), StringAlignment.Near);
            }
            else
            {
                DrawTrim(g, "暂无播放", _fTitle, Color.FromArgb(255, 250, 250, 252),
                    new RectangleF(infoX, coverR.Y + 10f * s, infoW, 27f * s), StringAlignment.Near);
                DrawTrim(g, "打开音乐软件即可显示歌词", _fArtist, Color.FromArgb(208, 214, 228, 244),
                    new RectangleF(infoX, coverR.Y + 38f * s, infoW, 20f * s), StringAlignment.Near);
            }
            AddHit("open", new RectangleF(r.X + pad * 0.5f, r.Y + 8f * s, r.Width - pad, 92f * s));

            // 三行歌词：上一句（淡） / 当前句（高亮加粗） / 下一句（淡），整行铺满卡片宽度并居中
            float lyricX = r.X + pad;
            float lyricW = r.Width - pad * 2f;
            if (has)
            {
                string curLine = _lyricLines[1];
                DrawTrim(g, _lyricLines[0], _fLyric, Color.FromArgb(118, 214, 226, 244),
                    new RectangleF(lyricX, r.Y + 99f * s, lyricW, 20f * s), StringAlignment.Center);
                bool stateLine = curLine.StartsWith("暂无") || curLine.StartsWith("正在匹配") || curLine.StartsWith("未找到") || curLine.StartsWith("♪");
                if (stateLine)
                {
                    DrawTrim(g, curLine, _fLyric, Color.FromArgb(184, 214, 226, 244),
                        new RectangleF(lyricX, r.Y + 120f * s, lyricW, 29f * s), StringAlignment.Center);
                }
                else
                {
                    RectangleF curRect = new RectangleF(lyricX, r.Y + 120f * s, lyricW, 29f * s);
                    if (_lyricProgressNow >= 0f)
                        DrawLyricFill(g, curLine, _fLyricCur, curRect, _lyricProgressNow, s);
                    else
                        DrawTrim(g, curLine, _fLyricCur, Color.FromArgb(255, 250, 250, 252), curRect, StringAlignment.Center);
                }
                DrawTrim(g, _lyricLines[2], _fLyric, Color.FromArgb(150, 214, 226, 244),
                    new RectangleF(lyricX, r.Y + 151f * s, lyricW, 20f * s), StringAlignment.Center);
            }

            // 进度条行：已播时间 + 进度条 + 剩余时间（整体下移，给三行歌词留出完整区域）
            long dur = has ? Math.Max(0, sn.DurationMs) : 0;
            long nowMs = _seekDrag && _seekPreviewMs >= 0 ? _seekPreviewMs : _positionMs;
            if (nowMs < 0) nowMs = 0;
            if (dur > 0 && nowMs > dur) nowMs = dur;
            float progY = r.Y + 200f * s;
            float timeW = 44f * s;
            float timeHR = 18f * s;
            DrawTrim(g, FormatTime(nowMs), _fTime, Color.FromArgb(212, 224, 232, 246),
                new RectangleF(r.X + pad, progY - timeHR / 2f, timeW, timeHR), StringAlignment.Near);
            DrawTrim(g, "-" + FormatTime(Math.Max(0, dur - nowMs)), _fTime, Color.FromArgb(212, 224, 232, 246),
                new RectangleF(r.Right - pad - timeW, progY - timeHR / 2f, timeW, timeHR), StringAlignment.Far);

            // 两侧时间宽度一致、间距一致，进度条与播放暂停键严格共用同一条中轴线
            float barX = r.X + pad + timeW + 10f * s;
            float barR = r.Right - pad - timeW - 10f * s;
            float barW = Math.Max(40f * s, barR - barX);
            float barH = 5.5f * s;
            RectangleF bar = new RectangleF(barX, progY - barH / 2f, barW, barH);
            float prog = dur > 0 ? (float)Math.Max(0.0, Math.Min(1.0, (double)nowMs / dur)) : 0f;
            float progHover = _seekDrag ? 1f : AnimVal(_hoverAnim, "progress");
            DrawProgress(g, bar, prog, s, progHover);
            _seekRect = new RectangleF(bar.X, bar.Y - 12f * s, bar.Width, 24f * s);
            AddHit("progress", _seekRect);

            // 底部控件：收藏 / 上一首 / 播放暂停 / 下一首 / 输出（整体下移，收紧底部留白控制总高度）
            float ctrlY = r.Y + 262f * s;
            float cx = r.X + r.Width / 2f;
            RectangleF starR = new RectangleF(r.X + pad + 4f * s, ctrlY - 22f * s, 44f * s, 44f * s);
            RectangleF prevR = new RectangleF(cx - 88f * s - 25f * s, ctrlY - 25f * s, 50f * s, 50f * s);
            RectangleF playR = new RectangleF(cx - 32f * s, ctrlY - 32f * s, 64f * s, 64f * s);
            RectangleF nextR = new RectangleF(cx + 88f * s - 25f * s, ctrlY - 25f * s, 50f * s, 50f * s);
            RectangleF outR = new RectangleF(r.Right - pad - 4f * s - 44f * s, ctrlY - 22f * s, 44f * s, 44f * s);

            bool ctrlEnabled = has;
            DrawCircleButton(g, starR, "star", false, s);
            DrawStar(g, starR, _fav, s);

            if (ctrlEnabled)
            {
                DrawCircleButton(g, prevR, "prev", false, s);
                DrawSkipIcon(g, prevR, -1, s);
            }
            else DrawSkipIcon(g, prevR, -1, s, 92);

            float playHover = AnimVal(_hoverAnim, "play");
            float playPress = AnimVal(_pressAnim, "play");
            int playHalo = (int)Math.Round(28f * playHover + 22f * playPress);
            if (playHalo > 1)
            {
                float inset = 2.5f * s - 2f * s * playHover + 1.5f * s * playPress;
                RectangleF pr = new RectangleF(playR.X + inset, playR.Y + inset, playR.Width - inset * 2f, playR.Height - inset * 2f);
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(playHalo, 255, 255, 255)))
                    g.FillEllipse(hb, pr);
            }
            DrawPlayPauseGlyph(g, playR, playing, ctrlEnabled ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(92, 255, 255, 255), s);

            if (ctrlEnabled)
            {
                DrawCircleButton(g, nextR, "next", false, s);
                DrawSkipIcon(g, nextR, 1, s);
            }
            else DrawSkipIcon(g, nextR, 1, s, 92);

            DrawCircleButton(g, outR, "output", false, s);
            DrawOutputIcon(g, outR, s);

            AddHit("star", starR);
            AddHit("prev", prevR);
            AddHit("play", playR);
            AddHit("next", nextR);
            AddHit("output", outR);

            DrawToast(g, r, s);
        }

        private void DrawGlass(Graphics g, RectangleF r, float radius, float op, float s)
        {
            // 柔和投影（只随窗口外扩一圈，不产生硬边）
            if (op > 0.001f)
            {
                for (int i = 3; i >= 1; i--)
                {
                    float inset = i * 2.2f * s;
                    RectangleF sr = new RectangleF(r.X - inset + 0.5f * s, r.Y - inset + 4f * s, r.Width + inset * 2f, r.Height + inset * 2f);
                    using (GraphicsPath sp = GlassUi.Round(sr, radius + inset))
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)Math.Round((i == 1 ? 34 : (i == 2 ? 22 : 12)) * op), 0, 0, 0)))
                        g.FillPath(sb, sp);
                }
            }
            if (op <= 0.001f) return;

            Color ac = _accent;
            Color warm = Color.FromArgb(255, 146, 96);
            Color topC = Color.FromArgb(ScaleA(252, op), 26, 29, 39);
            Color midC = Color.FromArgb(ScaleA(246, op), 13, 15, 24);
            Color botC = Tint(Color.FromArgb(ScaleA(240, op), 6, 8, 14), ac, 0.07f);
            using (GraphicsPath path = GlassUi.Round(r, radius))
            using (LinearGradientBrush b = new LinearGradientBrush(new PointF(r.Left, r.Top), new PointF(r.Left, r.Bottom), topC, botC))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { topC, midC, botC };
                cb.Positions = new float[] { 0f, 0.44f, 1f };
                b.InterpolationColors = cb;
                g.FillPath(b, path);
            }
            GraphicsState st = g.Save();
            try
            {
                using (GraphicsPath cp = GlassUi.Round(r, radius)) g.SetClip(cp, CombineMode.Intersect);

                // 蜜桃橙/主题色舞台柔光：顶部左侧偏主题色，右上偏暖色，底部少量反光
                RectangleF aurL = new RectangleF(r.X - r.Width * 0.12f, r.Y - r.Height * 0.32f, r.Width * 0.62f, r.Height * 0.72f);
                using (LinearGradientBrush lb = new LinearGradientBrush(aurL, Color.FromArgb(ScaleA(46, op), ac.R, ac.G, ac.B), Color.FromArgb(0, ac.R, ac.G, ac.B), 32f))
                    g.FillEllipse(lb, aurL);
                RectangleF aurR = new RectangleF(r.X + r.Width * 0.50f, r.Y - r.Height * 0.34f, r.Width * 0.64f, r.Height * 0.78f);
                using (LinearGradientBrush rb = new LinearGradientBrush(aurR, Color.FromArgb(ScaleA(36, op), warm.R, warm.G, warm.B), Color.FromArgb(0, warm.R, warm.G, warm.B), 140f))
                    g.FillEllipse(rb, aurR);

                // 左上到右下的玻璃镜面
                using (LinearGradientBrush diag = new LinearGradientBrush(new PointF(r.Left, r.Top), new PointF(r.Right, r.Bottom), Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 255, 255, 255)))
                {
                    ColorBlend dcb = new ColorBlend(4);
                    dcb.Colors = new Color[]
                    {
                        Color.FromArgb(ScaleA(48, op), 230, 240, 255),
                        Color.FromArgb(ScaleA(12, op), 230, 240, 255),
                        Color.FromArgb(0, 230, 240, 255),
                        Color.FromArgb(0, 230, 240, 255)
                    };
                    dcb.Positions = new float[] { 0f, 0.16f, 0.40f, 1f };
                    diag.InterpolationColors = dcb;
                    g.FillRectangle(diag, r);
                }
                // 左上液态高光团
                RectangleF blob = new RectangleF(r.X - r.Width * 0.10f, r.Y - r.Height * 0.62f, r.Width * 0.86f, r.Height * 0.98f);
                using (LinearGradientBrush bg = new LinearGradientBrush(new PointF(blob.Left, blob.Top), new PointF(blob.Right, blob.Bottom), Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 255, 255, 255)))
                {
                    ColorBlend bcb = new ColorBlend(3);
                    bcb.Colors = new Color[]
                    {
                        Color.FromArgb(ScaleA(20, op), 255, 255, 255),
                        Color.FromArgb(ScaleA(6, op), 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255)
                    };
                    bcb.Positions = new float[] { 0f, 0.5f, 1f };
                    bg.InterpolationColors = bcb;
                    g.FillEllipse(bg, blob);
                }
                // 顶部高光带 + 底部暖/主题反光
                RectangleF sheen = new RectangleF(r.X, r.Y, r.Width, r.Height * 0.22f);
                using (LinearGradientBrush sb = new LinearGradientBrush(new PointF(r.X, r.Y), new PointF(r.X, r.Y + r.Height * 0.22f), Color.FromArgb(ScaleA(24, op), 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                    g.FillRectangle(sb, sheen);
                Color bounce = Tint(ac, warm, 0.35f);
                RectangleF bot = new RectangleF(r.X, r.Bottom - r.Height * 0.42f, r.Width, r.Height * 0.42f);
                using (LinearGradientBrush bb = new LinearGradientBrush(new PointF(r.X, bot.Y), new PointF(r.X, r.Bottom), Color.FromArgb(0, bounce.R, bounce.G, bounce.B), Color.FromArgb(ScaleA(42, op), bounce.R, bounce.G, bounce.B)))
                    g.FillRectangle(bb, bot);
            }
            finally { g.Restore(st); }

            // 外描边 + 内高光边，形成暗色液态玻璃的轮廓与厚度
            using (GraphicsPath rim = GlassUi.Round(r, radius))
            using (Pen p = new Pen(Color.FromArgb(ScaleA(142, op), 0, 0, 0), 1f)) g.DrawPath(p, rim);
            float rimInset = 1.15f * s;
            using (GraphicsPath ip = GlassUi.Round(new RectangleF(r.X + rimInset, r.Y + rimInset, r.Width - rimInset * 2f, r.Height - rimInset * 2f), Math.Max(2f, radius - rimInset)))
            using (LinearGradientBrush rimB = new LinearGradientBrush(new PointF(r.X, r.Top), new PointF(r.X, r.Bottom), Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 255, 255, 255)))
            {
                ColorBlend rb = new ColorBlend(3);
                rb.Colors = new Color[]
                {
                    Color.FromArgb(ScaleA(186, op), 255, 255, 255),
                    Color.FromArgb(ScaleA(26, op), 255, 255, 255),
                    Color.FromArgb(ScaleA(96, op), 255, 255, 255)
                };
                rb.Positions = new float[] { 0f, 0.46f, 1f };
                rimB.InterpolationColors = rb;
                using (Pen p = new Pen(rimB, 1.25f)) g.DrawPath(p, ip);
            }
            float lx1 = r.X + Math.Min(radius * 0.96f, r.Width * 0.22f);
            float lx2 = r.Right - Math.Min(radius * 0.96f, r.Width * 0.22f);
            using (LinearGradientBrush hpB = new LinearGradientBrush(new RectangleF(r.X, r.Y, Math.Max(1f, r.Width), 3f), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0f))
            {
                ColorBlend hb = new ColorBlend(3);
                hb.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(ScaleA(174, op), 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                hb.Positions = new float[] { 0f, 0.5f, 1f };
                hpB.InterpolationColors = hb;
                using (Pen hp = new Pen(hpB, 1.4f))
                {
                    hp.StartCap = LineCap.Round; hp.EndCap = LineCap.Round;
                    g.DrawLine(hp, lx1, r.Y + 1.5f * s, lx2, r.Y + 1.5f * s);
                }
            }
            using (Pen bp = new Pen(Color.FromArgb(ScaleA(74, op), Tint(ac, warm, 0.5f)), 1.2f))
            {
                bp.StartCap = LineCap.Round; bp.EndCap = LineCap.Round;
                g.DrawLine(bp, lx1, r.Bottom - 1.6f * s, lx2, r.Bottom - 1.6f * s);
            }
        }

        private static int ScaleA(int a, float f)
        {
            int v = (int)Math.Round(a * f);
            if (v < 0) return 0;
            if (v > 255) return 255;
            return v;
        }

        private void DrawCoverArt(Graphics g, RectangleF r, float radius, bool hasCover, float s)
        {
            using (GraphicsPath sp = GlassUi.Round(new RectangleF(r.X + 0.5f, r.Y + 2f * s, r.Width, r.Height), radius))
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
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
                    }
                    else
                    {
                        Color ac = _accent;
                        using (LinearGradientBrush b = new LinearGradientBrush(r, A(Tint(ac, Color.White, 0.25f), 245), A(Tint(ac, Color.Black, 0.25f), 245), 45f))
                            g.FillPath(b, path);
                        DrawNoteGlyph(g, new RectangleF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.20f, r.Width * 0.56f, r.Height * 0.60f), Color.FromArgb(232, 255, 255, 255));
                    }
                    // 顶部细微高光
                    using (LinearGradientBrush hl = new LinearGradientBrush(new PointF(r.X, r.Y), new PointF(r.X, r.Y + r.Height * 0.5f), Color.FromArgb(34, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                        g.FillRectangle(hl, r);
                }
                finally { g.Restore(st); }
            }
            using (GraphicsPath path = GlassUi.Round(r, radius))
            {
                using (Pen p = new Pen(Color.FromArgb(84, 255, 255, 255), 1.1f)) g.DrawPath(p, path);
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

        private void DrawWaveform(Graphics g, RectangleF r, bool playing, float s)
        {
            float[] baseH = { 6f, 13f, 19f, 10f, 16f };
            float barW = 2.8f * s;
            float gap = 3.1f * s;
            float total = baseH.Length * barW + (baseH.Length - 1) * gap;
            float x0 = r.X + (r.Width - total) / 2f;
            float cy = r.Y + r.Height / 2f;
            double phase = Environment.TickCount / 1000.0 * 4.2;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 250, 250, 252)))
            {
                for (int i = 0; i < baseH.Length; i++)
                {
                    float h = baseH[i] * s;
                    if (playing) h += (float)Math.Sin(phase + i * 1.37) * 2.6f * s;
                    if (h < 3f * s) h = 3f * s;
                    if (h > r.Height) h = r.Height;
                    using (GraphicsPath bp = GlassUi.Round(new RectangleF(x0 + i * (barW + gap), cy - h / 2f, barW, h), barW / 2f))
                        g.FillPath(b, bp);
                }
            }
        }

        private void DrawProgress(Graphics g, RectangleF bar, float prog, float s, float hoverAmt)
        {
            float rad = bar.Height / 2f;
            using (GraphicsPath bgp = GlassUi.Round(bar, rad))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(46, 255, 255, 255)))
                g.FillPath(bg, bgp);
            if (prog > 0.001f)
            {
                float fw = Math.Max(bar.Height, bar.Width * prog);
                RectangleF fill = new RectangleF(bar.X, bar.Y, Math.Min(bar.Width, fw), bar.Height);
                Color c1 = Color.FromArgb(255, 255, 255, 255);
                Color c2 = Tint(_accent, Color.White, 0.42f);
                using (GraphicsPath fp = GlassUi.Round(fill, rad))
                using (LinearGradientBrush fb = new LinearGradientBrush(new PointF(bar.X, bar.Y), new PointF(bar.Right, bar.Y), c1, c2))
                    g.FillPath(fb, fp);
                if (hoverAmt > 0.015f)
                {
                    float tx = bar.X + bar.Width * prog;
                    float tr = 5.2f * s * (0.6f + 0.4f * Math.Min(1f, hoverAmt));
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb((int)Math.Round(255 * Math.Min(1f, hoverAmt)), 255, 255, 255)))
                        g.FillEllipse(tb, tx - tr, bar.Y + bar.Height / 2f - tr, tr * 2f, tr * 2f);
                    using (Pen tp = new Pen(Color.FromArgb((int)Math.Round(70 * Math.Min(1f, hoverAmt)), _accent.R, _accent.G, _accent.B), 2f))
                        g.DrawEllipse(tp, tx - tr - 2f * s, bar.Y + bar.Height / 2f - tr - 2f * s, (tr + 2f * s) * 2f, (tr + 2f * s) * 2f);
                }
            }
        }

        private void DrawCircleButton(Graphics g, RectangleF r, string key, bool disabled, float s)
        {
            float hover = AnimVal(_hoverAnim, key);
            float pressed = AnimVal(_pressAnim, key);
            if (hover > 0.015f || pressed > 0.015f)
            {
                float inset = 2f * s + 1.2f * s * pressed - 0.8f * s * hover;
                RectangleF hr = new RectangleF(r.X + inset, r.Y + inset, r.Width - inset * 2f, r.Height - inset * 2f);
                int alpha = (int)Math.Round(24f * hover + 20f * pressed);
                if (alpha > 1)
                {
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
                        g.FillEllipse(hb, hr);
                }
            }
        }

        private void DrawStar(Graphics g, RectangleF box, bool filled, float s)
        {
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            float pop = _favPop;
            if (filled)
            {
                float gr = (17.5f + 5.5f * pop) * s;
                int ga = (int)Math.Round(Math.Min(78f, 40f + 32f * pop));
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(ga, _accent.R, _accent.G, _accent.B)))
                    g.FillEllipse(glow, cx - gr, cy - gr + 0.6f * s, gr * 2f, gr * 2f);
            }
            float k = 1f + 0.30f * pop;
            float outer = 13f * s * k, inner = 5.9f * s * k;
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
                using (Pen p = new Pen(Color.FromArgb(232, 250, 250, 252), 1.9f * s))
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
            if (op <= 0.01f || _toastText.Length == 0) return;
            using (Font f = new Font("Microsoft YaHei UI", 12.4f * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (StringFormat sf = new StringFormat())
            using (SolidBrush tb = new SolidBrush(Color.FromArgb((int)Math.Round(252 * op), 250, 250, 252)))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                SizeF ts = g.MeasureString(_toastText, f);
                float maxW = card.Width - 56f * s;
                float w = Math.Min(maxW, Math.Max(92f * s, ts.Width + 34f * s));
                float h = 27f * s;
                RectangleF tr = new RectangleF(card.X + (card.Width - w) / 2f, card.Y + 216.5f * s - h / 2f, w, h);
                using (GraphicsPath path = GlassUi.Round(tr, h / 2f))
                {
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)Math.Round(224 * op), 16, 19, 29)))
                        g.FillPath(bg, path);
                    using (Pen border = new Pen(Color.FromArgb((int)Math.Round(66 * op), 255, 255, 255), 1f * s))
                        g.DrawPath(border, path);
                }
                g.DrawString(_toastText, f, tb, tr, sf);
            }
        }

        private void DrawSkipIcon(Graphics g, RectangleF box, int dir, float s)
        {
            DrawSkipIcon(g, box, dir, s, 255);
        }

        private void DrawSkipIcon(Graphics g, RectangleF box, int dir, float s, int alpha)
        {
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            float h = 21f * s, ht = h / 2f;
            float barW = 3.2f * s, gap = 1.6f * s, triW = 9.2f * s;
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
                    float bw = 5.4f * s, gap = 4.6f * s, h = 27f * s;
                    using (GraphicsPath p1 = GlassUi.Round(new RectangleF(cx - gap / 2f - bw, cy - h / 2f, bw, h), 1.5f * s))
                    using (GraphicsPath p2 = GlassUi.Round(new RectangleF(cx + gap / 2f, cy - h / 2f, bw, h), 1.5f * s))
                    {
                        g.FillPath(b, p1);
                        g.FillPath(b, p2);
                    }
                }
                else
                {
                    float w = 21f * s, h = 25f * s;
                    float ox = cx + 2f * s;
                    g.FillPolygon(b, new PointF[]
                    {
                        new PointF(ox - w * 0.42f, cy - h / 2f),
                        new PointF(ox + w * 0.58f, cy),
                        new PointF(ox - w * 0.42f, cy + h / 2f)
                    });
                }
            }
        }

        private void DrawOutputIcon(Graphics g, RectangleF box, float s)
        {
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            using (Pen p = new Pen(Color.FromArgb(232, 250, 250, 252), 1.8f * s))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                // 底部朝上的实心/描边三角
                PointF[] tri = new PointF[]
                {
                    new PointF(cx, cy + 2.6f * s),
                    new PointF(cx + 6.2f * s, cy + 10.8f * s),
                    new PointF(cx - 6.2f * s, cy + 10.8f * s)
                };
                g.DrawPolygon(p, tri);
                // 顶部同心弧（音频输出/投放）
                for (int i = 0; i < 2; i++)
                {
                    float rad = (8.2f + i * 5.0f) * s;
                    g.DrawArc(p, cx - rad, cy + 9.2f * s - rad, rad * 2f, rad * 2f, 198f, 144f);
                }
            }
        }

        /// <summary>当前句逐字高亮：底字为柔和灰蓝，已唱部分按进度裁剪为高亮白，支持居中与超长省略。</summary>
        private void DrawLyricFill(Graphics g, string text, Font font, RectangleF rect, float progress, float s)
        {
            if (string.IsNullOrEmpty(text) || rect.Width < 4f) return;
            float fullW;
            string shown = FitCenteredText(g, text, font, rect.Width, out fullW);
            float x = rect.X + (rect.Width - fullW) / 2f;
            float y = rect.Y + (rect.Height - font.GetHeight(g)) / 2f;
            float p = Math.Max(0f, Math.Min(1f, progress));
            Color played = Color.FromArgb(255, 250, 250, 252);
            Color rest = Color.FromArgb(148, 200, 214, 236);
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                sf.Alignment = StringAlignment.Near;
                sf.LineAlignment = StringAlignment.Near;
                using (SolidBrush rb = new SolidBrush(rest)) g.DrawString(shown, font, rb, new PointF(x, y), sf);
                if (p > 0.001f)
                {
                    GraphicsState st = g.Save();
                    try
                    {
                        g.SetClip(new RectangleF(x - 1f, rect.Y - 2f, fullW * p + 1f, rect.Height + 4f), CombineMode.Intersect);
                        using (LinearGradientBrush pb = new LinearGradientBrush(
                            new RectangleF(x - 2f, y - 2f, Math.Max(4f, fullW + 4f), Math.Max(4f, font.GetHeight(g) + 4f)),
                            played, Color.White, 0f))
                            g.DrawString(shown, font, pb, new PointF(x, y), sf);
                    }
                    finally { g.Restore(st); }
                }
            }
        }

        private string FitCenteredText(Graphics g, string text, Font font, float maxW, out float width)
        {
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                width = g.MeasureString(text, font, 10000, sf).Width;
                if (width <= maxW) return text;
                for (int len = text.Length - 1; len >= 1; len--)
                {
                    string cand = text.Substring(0, len).TrimEnd() + "…";
                    float w = g.MeasureString(cand, font, 10000, sf).Width;
                    if (w <= maxW) { width = w; return cand; }
                }
                width = g.MeasureString("…", font, 10000, sf).Width;
                return "…";
            }
        }

        private void DrawTrim(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align)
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
                try { if (_cover != null) { _cover.Dispose(); _cover = null; } } catch { }
                DisposeFonts();
            }
            base.Dispose(disposing);
        }
    }
}