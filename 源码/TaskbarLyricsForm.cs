using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PeripheralBattery
{
    /// <summary>
    /// v18.46：任务栏歌词窗口。参照 Windows 任务栏歌词 v3.5.0 的展示与操作方式：
    /// 1) 内嵌任务栏（任务栏空闲区媒体卡片，避开居中图标与电量条）；
    /// 2) 沉浸模式（整条任务栏歌词覆盖，左信息 / 控件进度 / 居中歌词 / 右侧时间与菜单）；
    /// 3) Dock 栏（顶部/底部独立 AppBar，支持歌词、播放控制、进度与返回内嵌）；
    /// 4) 悬浮歌词（透明歌词条 / 胶囊 / 多行歌词面板，可拖动，面板支持滚轮浏览与点击跳句）。
    /// 所有模式支持逐字填充高亮、逐行模拟逐字、翻译/下一句辅助歌词、专辑取色与右键菜单。
    /// </summary>
    public sealed class TaskbarLyricsForm : Form
    {
        private sealed class Hit
        {
            public string Key = "";
            public RectangleF Rect;
        }

        private sealed class LyricView
        {
            public bool HasDoc;
            public bool HasLine;
            public bool IsIntro;
            public int Index = -1;
            public string Text = "";
            public string Aux = "";
            // v18.68.23：Aux 是「下一句预告」而非翻译/罗马音；任务栏内嵌卡只显示实时当前句，不能拿下一句冒充当前歌词
            public bool AuxIsNextLine;
            public float Progress;
            // v18.50.0：主歌词超长时的跟随滚动进度（仅向左滚动，按本句演唱进度推进，到句尾停在末尾显示完整歌词）
            public float ScrollProgress;
            public long NowMs;
            public string StateText = "";
        }

        private readonly AppState _state;
        private readonly Timer _timer;
        private readonly List<Hit> _hits = new List<Hit>();
        private readonly List<Hit> _panelLineHits = new List<Hit>();
        public Func<Rectangle> StripBoundsProvider;
        public Action OpenSettingsRequested;
        public Action OpenMainRequested;
        public Action<Point> ContextMenuRequested;

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder sb, int nMaxCount);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        private float _scale = 1f;
        private Font _fTitle, _fArtist, _fLyricMid, _fLyricBig, _fAux, _fTiny, _fClock, _fPanel, _fPanelBig, _fBtn;
        private Font _fIslandTitle, _fIslandArtist, _fIslandTime, _fIslandLyric, _fIslandLyricAux, _fIslandLine, _fIslandPillTitle, _fIslandPillSub, _fMediaSub;
        private Font _fCardTitle, _fCardLyric, _fCardAux;
        // 任务栏内嵌卡专用 GDI 字体（TrueType 提示 + ClearType 子像素采样，轮廓比 GDI+ 灰度抗锯齿更锐利）
        private Font _gdiCardTitle, _gdiCardLyric, _gdiCardAux;
        // 悬浮歌词条（任务栏内默认形态）专用 GDI 提示字体
        private Font _gdiBarLyric, _gdiBarAux, _gdiClock, _gdiSmall;
        // v18.71：灵动岛展开面板专用 GDI 提示字体（与内嵌卡/歌词条/胶囊同一套 Hinted 蒙版渲染，不再用发虚的 GDI+ 灰度抗锯齿）
        private Font _gdiIslandTitle, _gdiIslandArtist, _gdiIslandTime, _gdiIslandLyric, _gdiIslandLine, _gdiIslandPillSub, _gdiIslandAux;
        private const float BarW = 368f, BarH = 44f;
        private readonly Dictionary<string, Bitmap> _gdiTextMaskCache = new Dictionary<string, Bitmap>();
        private readonly Dictionary<string, Bitmap> _gdiTextColorCache = new Dictionary<string, Bitmap>();
        private readonly Dictionary<Font, int> _gdiFontWeights = new Dictionary<Font, int>();
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct GdiLogFont
        {
            public int lfHeight, lfWidth, lfEscapement, lfOrientation, lfWeight;
            public byte lfItalic, lfUnderline, lfStrikeOut, lfCharSet, lfOutPrecision, lfClipPrecision, lfQuality, lfPitchAndFamily;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string lfFaceName;
        }
        private readonly string _fontFamily = "Microsoft YaHei UI";

        // v18.52：悬浮歌词面板 → 灵动岛（收起胶囊 / 点击弹簧展开 / 鼠标移开或点击别处自动收起 / 封面随播放旋转）
        private float _islandT;
        private float _islandVel;
        private float _islandTarget;
        private float _islandAngle;
        private int _islandLastTick;
        private int _coverSpinLastTick;
        private int _islandOutsideSince;
        private bool _islandAnimating;
        private bool _prevLBtn;
        private bool _prevRBtn;
        private string _islandModeKey = "";
        private float _hitDx, _hitDy;
        // v18.55：展开空态的声波呼吸动画 + 展开/收起过渡层缓存（避免过渡期每帧重绘整张面板导致掉帧）
        private float _islandIdlePhase;
        private int _islandIdleLastTick;
        private Bitmap _islandTransBmp;
        private string _islandTransKey = "";
        // v18.55：展开空态的整帧静态缓存（玻璃底+文案+控件），空态动画只重画声波与等待呼吸点，避免逐帧重绘整张面板
        private Bitmap _islandIdleStaticBmp;
        private string _islandIdleStaticKey = "";
        private bool _islandStaticPass;

        private TaskbarMediaSnapshot _snap = TaskbarMediaSnapshot.Empty;
        private LyricsFetchState _lyricsState;
        private string _lastTrackKey = "";
        private long _lastSnapPos = -1;
        private bool _lastSnapPlaying;
        private long _posBaseMs;
        private int _posBaseTick;

        private Image _cover;
        private Image _coverSmall;
        private string _loadedCoverPath = "";
        private Color _accent = Color.FromArgb(37, 99, 235);
        private bool _accentValid;
        private string _lastAccentKey = "";
        // v18.51：当前场景文字配色、阴影与壁纸亮度缓存（透明/自定义背景下保证文字清晰）
        private bool _lightText;
        // 关闭任务栏透明引擎时，内嵌任务栏歌词卡片改用贴合原生任务栏的无底单色样式，与任务栏电量条保持一致。
        private bool _nativeTaskbarStyle;
        private bool _nativeThemeLight;
        private bool _nativeEmbeddedAuto;
        private bool _textShadow;
        private Color _textShadowColor = Color.Black;
        private int _textShadowAlpha = 160;
        // v18.68.8：液态玻璃不透明度越低，灵动岛白字的黑色投影越强，避免透出浅色壁纸时副标题发虚
        private float _islandShadowBoost = 1f;
        private static double _wallpaperLum = -1;
        private static int _wallpaperLumTick;
        private double _barLum = -1;
        private int _barLumTick;
        private Rectangle _barLumRect = Rectangle.Empty;

        private string _mode = "";
        private string _floatStyle = "";
        private string _align = "";
        // 悬浮样式切换时的位置锚定：切换样式/从任务栏进入悬浮歌词时保持在同一位置附近，不再沿用旧样式遗留的过期坐标
        private bool _placementInitDone;
        private string _lastRawFloatStyle = "";
        private string _lastEffectiveMode = "";
        private bool _clickThrough;
        // 鼠标穿透（锁定）状态下按住 Alt 临时接管鼠标以便拖动歌词；松开/拖完自动恢复穿透
        private bool _tempMoveUnlock;
        private bool _altMoveSuppressed;
        private bool _appBarRegistered;
        private string _appBarKey = "";
        private Rectangle _appBarRect;
        private int _appBarEdge = 1;
        private bool _appBarReady;

        private int _curX = -9999, _curY = -9999, _curW = 0, _curH = 0;
        private string _lastSig = "";
        private bool _hasLayout;

        private string _hoverKey = "";
        private string _pressedKey = "";
        private bool _mouseIn;
        private float _reveal = 1f;
        private float _revealTarget = 1f;
        private bool _forceAnim;

        private bool _down;
        private bool _dragging;
        private Point _downPoint;
        private Point _downCursor;
        private int _startX, _startY;
        // v18.70：灵动岛自由拖动锚点——按下时记录收起胶囊（或悬浮球）的起始屏幕位置，拖动全程用「锚点 + 光标相对按下时的总位移」，
        // 不能每帧用已移动后的位置再叠加总位移，否则位移会逐帧累加把面板甩飞。
        private int _dragIslandAnchorX, _dragIslandAnchorY;
        private bool _dragIslandAnchorValid;

        private bool _seekDrag;
        private RectangleF _seekRect = RectangleF.Empty;
        private long _seekPreviewMs = -1;

        private int _panelOffset;
        private DateTime _panelScrollAt = DateTime.MinValue;
        private bool _inSuppress;
        // v18.48：超长歌词自动来回滚动（跑马灯），不再截断成省略号
        private string _marqueeLineKey = "";
        private int _marqueeStartTick = Environment.TickCount;
        private bool _marqueeActive;
        private float _marqueeOffset;
        private bool _ballClickCandidate;
        private bool _openClickCandidate;
        // v18.68.10：任务栏内嵌卡片点击后弹出的深色液态玻璃迷你播放器
        private TaskbarLyricsPopup _lyricsPopup;
        private MediaFavoritesForm _favoritesForm;
        private bool _lyricsPopupOpen;
        private bool _popupPrevLBtn;
        private bool _popupPrevEsc;
        // v18.53：灵动岛展开卡片尺寸与悬浮球外框直径（含柔光边，均按 100% DPI 设计）
        // v18.60：灵动岛整体收紧——展开面板 520×320 更紧凑；任务栏胶囊 320×40 与 48px 任务栏居中对齐
        private const float IslandExpandedW = 520f;
        private const float IslandExpandedH = 320f;
        private const float IslandPillW = 300f;
        private const float IslandPillH = 40f;
        private const float IslandBallSize = 68f;

        public TaskbarLyricsForm(AppState state)
        {
            _state = state;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(420, 50);
            Location = new Point(-4000, -4000);
            Text = "掌外 任务栏歌词";
            BackColor = Color.Black;
            try { _scale = Math.Max(1f, Native.GetDpiForSystem() / 96f); } catch { _scale = 1f; }
            BuildFonts();

            _timer = new Timer();
            _timer.Interval = 50;
            _timer.Tick += delegate { TickFrame(); };
            _timer.Start();
            try { _state.Changed += OnStateChanged; } catch { }
            try { GlassUi.AppearanceChanged += OnAppearanceChanged; } catch { }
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

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _clickThrough = false;
        }

        private void BuildFonts()
        {
            DisposeFonts();
            float s = _scale;
            _fTitle = new Font(_fontFamily, 13.2f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fArtist = new Font(_fontFamily, 10.6f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fLyricMid = new Font(_fontFamily, 15.2f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fLyricBig = new Font(_fontFamily, 21.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fAux = new Font(_fontFamily, 10.0f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fTiny = new Font(_fontFamily, 9.2f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fClock = new Font(_fontFamily, 18.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fPanel = new Font(_fontFamily, 13.0f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fPanelBig = new Font(_fontFamily, 19.0f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fBtn = new Font(_fontFamily, 10.4f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            // v18.68.3：灵动岛文字再大一档并加粗胶囊副歌词，展开面板与任务栏胶囊同步提升清晰度
            _fIslandTitle = new Font(_fontFamily, 21.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fIslandArtist = new Font(_fontFamily, 14.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fIslandTime = new Font(_fontFamily, 11.8f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fIslandLyric = new Font(_fontFamily, 24.0f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fIslandLyricAux = new Font(_fontFamily, 21.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fIslandLine = new Font(_fontFamily, 15.2f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fIslandPillTitle = new Font(_fontFamily, 15.0f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fIslandPillSub = new Font(_fontFamily, 12.4f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fMediaSub = new Font(_fontFamily, 12.2f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            // 任务栏内嵌媒体卡（12px 级别小字在透明层上易发虚）：标题与歌词各放大一档并加粗，歌词改用半粗体提升笔画实度
            _fCardTitle = new Font(_fontFamily, 14.8f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fCardLyric = new Font(_fontFamily, 14.8f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fCardAux = new Font(_fontFamily, 12.4f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            // 内嵌卡文字改用 GDI 提示字体：与任务栏时钟同类的整像素 TrueType 提示轮廓 + 半粗字重，彻底去掉 GDI+ 灰度抗锯齿的软边
            _gdiCardTitle = CreateGdiFont(14.8f * s, 600);
            _gdiCardLyric = CreateGdiFont(14.8f * s, 600);
            _gdiCardAux = CreateGdiFont(12.4f * s, 500);
            _gdiBarLyric = CreateGdiFont(17.0f * s, 600);
            _gdiBarAux = CreateGdiFont(12.0f * s, 500);
            _gdiClock = CreateGdiFont(18.0f * s, 600);
            _gdiSmall = CreateGdiFont(10.8f * s, 500);
            _gdiIslandTitle = CreateGdiFont(18.0f * s, 600);
            _gdiIslandArtist = CreateGdiFont(13.2f * s, 500);
            _gdiIslandTime = CreateGdiFont(11.8f * s, 500);
            _gdiIslandLyric = CreateGdiFont(21.5f * s, 600);
            _gdiIslandLine = CreateGdiFont(14.8f * s, 500);
            _gdiIslandPillSub = CreateGdiFont(12.4f * s, 600);
            _gdiIslandAux = CreateGdiFont(11.8f * s, 500);
        }

        /// <summary>按精确像素高度 + 字重创建 GDI 字体（lfQuality=5 ClearType），用于渲染提示后的字形蒙版。</summary>
        private Font CreateGdiFont(float px, int weight)
        {
            GdiLogFont lf = new GdiLogFont();
            lf.lfHeight = -(int)Math.Round(px);
            lf.lfWeight = weight;
            lf.lfCharSet = 1;
            lf.lfQuality = 5; // CLEARTYPE_QUALITY
            lf.lfFaceName = _fontFamily;
            Font res;
            try { res = Font.FromLogFont(lf); } catch { res = new Font(_fontFamily, px, weight >= 600 ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }
            _gdiFontWeights[res] = weight;
            return res;
        }

        private string GdiFontCacheToken(Font font)
        {
            int wt = 400;
            if (font != null && !_gdiFontWeights.TryGetValue(font, out wt))
                wt = (font.Style & FontStyle.Bold) != 0 ? 700 : 400;
            return (font != null ? font.Name + "|" + font.Height : "null") + "|" + wt;
        }

        /// <summary>把灵动岛面板旧的 GDI+ 字号统一映射到同一套 GDI 提示字体，避免同一面板混用两种抗锯齿栅格化。</summary>
        private Font IslandGdiFont(Font src)
        {
            if (src == null) return _gdiIslandLine;
            if (src == _fIslandTitle || src == _fIslandPillTitle) return _gdiIslandTitle != null ? _gdiIslandTitle : _gdiCardTitle;
            if (src == _fIslandArtist) return _gdiIslandArtist != null ? _gdiIslandArtist : _gdiCardAux;
            if (src == _fIslandTime) return _gdiIslandTime != null ? _gdiIslandTime : _gdiSmall;
            if (src == _fIslandLyric || src == _fIslandLyricAux) return _gdiIslandLyric != null ? _gdiIslandLyric : _gdiCardLyric;
            if (src == _fIslandLine) return _gdiIslandLine != null ? _gdiIslandLine : _gdiBarAux;
            if (src == _fIslandPillSub) return _gdiIslandPillSub != null ? _gdiIslandPillSub : _gdiCardAux;
            if (src == _fAux) return _gdiIslandAux != null ? _gdiIslandAux : _gdiCardAux;
            return _gdiIslandLine != null ? _gdiIslandLine : src;
        }

        private void ClearGdiTextCache()
        {
            foreach (Bitmap b in _gdiTextMaskCache.Values) { try { b.Dispose(); } catch { } }
            _gdiTextMaskCache.Clear();
            foreach (Bitmap b in _gdiTextColorCache.Values) { try { b.Dispose(); } catch { } }
            _gdiTextColorCache.Clear();
        }

        private const TextFormatFlags GdiTextFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        /// <summary>GDI 渲染单行文字到黑底并取亮度为 alpha 蒙版（保留 TrueType 提示的锐利轮廓，不带子像素彩边）。</summary>
        private Bitmap GetGdiTextMask(string text, Font font)
        {
            if (string.IsNullOrEmpty(text) || font == null) return null;
            string key = GdiFontCacheToken(font) + "|" + text;
            Bitmap cached;
            if (_gdiTextMaskCache.TryGetValue(key, out cached)) return cached;
            if (_gdiTextMaskCache.Count > 96) ClearGdiTextCache();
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
            _gdiTextMaskCache[key] = mask;
            return mask;
        }

        /// <summary>把字形蒙版上色（可做水平渐变）并缓存；alphaMul 控制整体透明度/阴影强度。</summary>
        private Bitmap GetGdiColoredText(string text, Font font, Color c1, Color c2, int alphaMul)
        {
            if (string.IsNullOrEmpty(text) || font == null || alphaMul <= 0) return null;
            string key = GdiFontCacheToken(font) + "|" + text + "|" + c1.ToArgb() + "|" + c2.ToArgb() + "|" + alphaMul;
            Bitmap cached;
            if (_gdiTextColorCache.TryGetValue(key, out cached)) return cached;
            Bitmap mask = GetGdiTextMask(text, font);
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
            if (_gdiTextColorCache.Count > 180)
            {
                foreach (Bitmap b in _gdiTextColorCache.Values) { try { b.Dispose(); } catch { } }
                _gdiTextColorCache.Clear();
            }
            _gdiTextColorCache[key] = res;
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

        /// <summary>用 GDI 提示字形绘制单行文字（任务栏内嵌卡专用），返回实际字宽。</summary>
        private float DrawGdiCardText(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align, float s, int shadowAlpha, bool fit)
        {
            if (string.IsNullOrEmpty(text) || font == null || color.A <= 0) return 0f;
            if (fit) text = FitGdiText(text, font, rect.Width);
            if (text.Length == 0) return 0f;
            Bitmap mask = GetGdiTextMask(text, font);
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
                Bitmap sh = GetGdiColoredText(text, font, Color.Black, Color.Black, sa);
                if (sh != null) g.DrawImageUnscaled(sh, ix - 1 + off, iy - 1 + off);
            }
            Bitmap col = GetGdiColoredText(text, font, color, color, color.A);
            if (col != null) g.DrawImageUnscaled(col, ix - 1, iy - 1);
            return w;
        }

        /// <summary>用 GDI 提示字形绘制逐字填充歌词（任务栏内嵌卡专用）：底字 + 进度裁剪的高亮字，超长时按进度单向滚动。</summary>
        private void DrawGdiCardLyricFill(Graphics g, string text, Font font, RectangleF rect, float progress, float scrollProgress, Color played, Color playedEnd, Color rest, StringAlignment align, float s, bool shadow)
        {
            if (string.IsNullOrEmpty(text) || font == null) return;
            Bitmap mask = GetGdiTextMask(text, font);
            if (mask == null) return;
            float fullW = mask.Width - 3f;
            bool overflow = fullW > rect.Width + 0.5f;
            float x;
            if (overflow)
            {
                float sp = Math.Max(0f, Math.Min(1f, scrollProgress));
                float shift = (fullW - rect.Width) * sp;
                _marqueeActive = true;
                _marqueeOffset = shift;
                x = rect.X - shift;
            }
            else
            {
                x = rect.X;
                if (align == StringAlignment.Center) x = rect.X + (rect.Width - fullW) / 2f;
                else if (align == StringAlignment.Far) x = rect.Right - fullW;
            }
            float h = mask.Height - 3f;
            float y = rect.Y + (rect.Height - h) / 2f;
            int ix = (int)Math.Round(x), iy = (int)Math.Round(y);
            float p = Math.Max(0f, Math.Min(1f, progress));
            int off = Math.Max(1, (int)Math.Round(s));
            GraphicsState outer = null;
            if (overflow)
            {
                outer = g.Save();
                g.SetClip(new Rectangle((int)Math.Round(rect.X), (int)Math.Round(rect.Y) - 2, (int)Math.Ceiling(rect.Width), (int)Math.Ceiling(rect.Height) + 4), CombineMode.Intersect);
            }
            try
            {
                if (shadow)
                {
                    Bitmap sh = GetGdiColoredText(text, font, Color.Black, Color.Black, 165);
                    if (sh != null) g.DrawImageUnscaled(sh, ix - 1 + off, iy - 1 + off);
                }
                Bitmap rb = GetGdiColoredText(text, font, rest, rest, rest.A);
                Bitmap pb = p > 0.001f ? GetGdiColoredText(text, font, played, playedEnd, played.A) : null;
                int totalX = ix - 1, totalY = iy - 1, totalW = mask.Width, totalH = mask.Height;
                bool hasPlayed = pb != null && p > 0.001f;
                bool allPlayed = hasPlayed && p >= 0.999f;
                if (!hasPlayed)
                {
                    if (rb != null) g.DrawImageUnscaled(rb, totalX, totalY);
                }
                else if (allPlayed)
                {
                    g.DrawImageUnscaled(pb, totalX, totalY);
                }
                else
                {
                    // 已唱与未唱分区域各画一次（不相叠加叠），避免半透明边缘像素叠加造成蓝字发虚/白边光晕
                    int cut = totalX + (int)Math.Round(fullW * p);
                    if (rb != null && cut < totalX + totalW)
                    {
                        GraphicsState stR = g.Save();
                        g.SetClip(new Rectangle(cut, totalY - 2, totalX + totalW - cut, totalH + 4), CombineMode.Intersect);
                        g.DrawImageUnscaled(rb, totalX, totalY);
                        g.Restore(stR);
                    }
                    GraphicsState stP = g.Save();
                    g.SetClip(new Rectangle(totalX, totalY - 2, Math.Max(0, cut - totalX), totalH + 4), CombineMode.Intersect);
                    g.DrawImageUnscaled(pb, totalX, totalY);
                    g.Restore(stP);
                }
            }
            finally { if (outer != null) g.Restore(outer); }
        }

        private void DisposeFonts()
        {
            try { if (_fTitle != null) _fTitle.Dispose(); } catch { }
            try { if (_fArtist != null) _fArtist.Dispose(); } catch { }
            try { if (_fLyricMid != null) _fLyricMid.Dispose(); } catch { }
            try { if (_fLyricBig != null) _fLyricBig.Dispose(); } catch { }
            try { if (_fAux != null) _fAux.Dispose(); } catch { }
            try { if (_fTiny != null) _fTiny.Dispose(); } catch { }
            try { if (_fClock != null) _fClock.Dispose(); } catch { }
            try { if (_fPanel != null) _fPanel.Dispose(); } catch { }
            try { if (_fPanelBig != null) _fPanelBig.Dispose(); } catch { }
            try { if (_fBtn != null) _fBtn.Dispose(); } catch { }
            try { if (_fIslandTitle != null) _fIslandTitle.Dispose(); } catch { }
            try { if (_fIslandArtist != null) _fIslandArtist.Dispose(); } catch { }
            try { if (_fIslandTime != null) _fIslandTime.Dispose(); } catch { }
            try { if (_fIslandLyric != null) _fIslandLyric.Dispose(); } catch { }
            try { if (_fIslandLyricAux != null) _fIslandLyricAux.Dispose(); } catch { }
            try { if (_fIslandLine != null) _fIslandLine.Dispose(); } catch { }
            try { if (_fIslandPillTitle != null) _fIslandPillTitle.Dispose(); } catch { }
            try { if (_fIslandPillSub != null) _fIslandPillSub.Dispose(); } catch { }
            try { if (_fMediaSub != null) _fMediaSub.Dispose(); } catch { }
            try { if (_fCardTitle != null) _fCardTitle.Dispose(); } catch { }
            try { if (_fCardLyric != null) _fCardLyric.Dispose(); } catch { }
            try { if (_fCardAux != null) _fCardAux.Dispose(); } catch { }
            try { if (_gdiCardTitle != null) _gdiCardTitle.Dispose(); } catch { }
            try { if (_gdiCardLyric != null) _gdiCardLyric.Dispose(); } catch { }
            try { if (_gdiCardAux != null) _gdiCardAux.Dispose(); } catch { }
            try { if (_gdiBarLyric != null) _gdiBarLyric.Dispose(); } catch { }
            try { if (_gdiBarAux != null) _gdiBarAux.Dispose(); } catch { }
            try { if (_gdiClock != null) _gdiClock.Dispose(); } catch { }
            try { if (_gdiSmall != null) _gdiSmall.Dispose(); } catch { }
            _gdiCardTitle = null; _gdiCardLyric = null; _gdiCardAux = null;
            _gdiBarLyric = null; _gdiBarAux = null; _gdiClock = null; _gdiSmall = null;
            try { if (_gdiIslandTitle != null) _gdiIslandTitle.Dispose(); } catch { }
            try { if (_gdiIslandArtist != null) _gdiIslandArtist.Dispose(); } catch { }
            try { if (_gdiIslandTime != null) _gdiIslandTime.Dispose(); } catch { }
            try { if (_gdiIslandLyric != null) _gdiIslandLyric.Dispose(); } catch { }
            try { if (_gdiIslandLine != null) _gdiIslandLine.Dispose(); } catch { }
            try { if (_gdiIslandPillSub != null) _gdiIslandPillSub.Dispose(); } catch { }
            try { if (_gdiIslandAux != null) _gdiIslandAux.Dispose(); } catch { }
            _gdiIslandTitle = null; _gdiIslandArtist = null; _gdiIslandTime = null; _gdiIslandLyric = null;
            _gdiIslandLine = null; _gdiIslandPillSub = null; _gdiIslandAux = null;
            _gdiFontWeights.Clear();
            ClearGdiTextCache();
        }

        private TaskbarLyricsConfig EnsureCfg()
        {
            if (_state == null || _state.Config == null) return new TaskbarLyricsConfig();
            if (_state.Config.TaskbarLyrics == null) _state.Config.TaskbarLyrics = new TaskbarLyricsConfig();
            _state.Config.TaskbarLyrics.EnsureDefaults();
            return _state.Config.TaskbarLyrics;
        }

        private void OnStateChanged()
        {
            try
            {
                if (!IsHandleCreated || IsDisposed) return;
                BeginInvoke(new Action(delegate { _forceAnim = true; Render(true); }));
            }
            catch { }
        }

        private void OnAppearanceChanged()
        {
            try
            {
                _accentValid = false;
                if (!IsHandleCreated || IsDisposed) return;
                BeginInvoke(new Action(delegate { Render(true); }));
            }
            catch { }
        }

        private void TickFrame()
        {
            if (IsDisposed) return;
            try
            {
                TaskbarLyricsConfig cfg = EnsureCfg();
                if (_state == null || _state.Config == null || !_state.Config.ShowTaskbarMedia)
                {
                    if (Visible || _appBarRegistered || _hasLayout) HideAll();
                    // 关闭歌词时无需 20fps 自检，降低为空闲 2fps，仅用事件即时响应开关变化
                    if (_timer.Interval != 500) _timer.Interval = 500;
                    return;
                }
                int nowTick = Environment.TickCount;
                bool islandPanel = IsIslandPanelCfg(cfg);
                UpdateLockedMoveUnlock(cfg, TaskbarLyricsConfig.NormalizeMode(cfg.Mode));

                // v18.52：灵动岛自动收起（点击屏幕其他位置 / 鼠标离开面板）
                if (islandPanel) UpdateIslandAutoCollapse(cfg, nowTick);
                else { _prevLBtn = false; _prevRBtn = false; _islandOutsideSince = 0; }

                // v18.52：灵动岛弹簧动画（展开/收起像苹果 Dynamic Island 一样带一点回弹）
                if (islandPanel)
                {
                    if (_islandLastTick == 0) _islandLastTick = nowTick;
                    float idt = (nowTick - _islandLastTick) / 1000f;
                    _islandLastTick = nowTick;
                    if (idt < 0.006f) idt = 0.006f;
                    if (idt > 0.034f) idt = 0.034f;
                    if (Math.Abs(_islandTarget - _islandT) > 0.0004f || Math.Abs(_islandVel) > 0.004f)
                    {
                        // 用固定子步长积分，避免帧间隔偏大时阻尼把速度直接衰减成 0 导致动画卡在半途
                        int steps = (int)Math.Ceiling(idt / 0.0075f);
                        if (steps < 1) steps = 1;
                        if (steps > 8) steps = 8;
                        float h = idt / steps;
                        float damp = (float)Math.Exp(-36f * h);
                        for (int si = 0; si < steps; si++)
                        {
                            _islandVel += (_islandTarget - _islandT) * 520f * h;
                            _islandVel *= damp;
                            _islandT += _islandVel * h;
                        }
                        if (_islandT < 0f) { _islandT = 0f; if (_islandVel < 0f) _islandVel = 0f; }
                        if (_islandTarget == 0f && _islandT <= 0.0005f && Math.Abs(_islandVel) < 0.08f)
                        {
                            _islandT = 0f; _islandVel = 0f;
                        }
                        else if (Math.Abs(_islandTarget - _islandT) < 0.0022f && Math.Abs(_islandVel) < 0.055f)
                        {
                            _islandT = _islandTarget; _islandVel = 0f;
                        }
                        _islandAnimating = Math.Abs(_islandTarget - _islandT) > 0.0004f || Math.Abs(_islandVel) > 0.004f;
                        _forceAnim = true;
                    }
                    else
                    {
                        _islandT = _islandTarget;
                        _islandVel = 0f;
                        _islandAnimating = false;
                    }

                    // v18.52：封面随播放缓慢旋转，暂停即停
                    TaskbarMediaSnapshot spinSn = _snap ?? TaskbarMediaSnapshot.Empty;
                    float sdt = _coverSpinLastTick == 0 ? 0f : (nowTick - _coverSpinLastTick) / 1000f;
                    _coverSpinLastTick = nowTick;
                    if (sdt < 0f || sdt > 0.25f) sdt = 0f;
                    if (spinSn.HasSession && spinSn.Playing && !_dragging)
                    {
                        _islandAngle += 10f * sdt;
                        if (_islandAngle >= 360f) _islandAngle -= 360f;
                    }

                    // v18.55：展开且无播放时，声波与「等待播放」呼吸点缓慢律动（收起/播放时不额外耗帧）
                    bool islandIdleExpanded = _islandTarget > 0.5f && _islandT >= 0.985f && !spinSn.HasSession
                        && !_dragging && !_seekDrag && !_down;
                    if (islandIdleExpanded)
                    {
                        int idleDt = _islandIdleLastTick == 0 ? 0 : nowTick - _islandIdleLastTick;
                        if (idleDt < 0 || idleDt > 260) idleDt = 0;
                        _islandIdleLastTick = nowTick;
                        if (idleDt > 0)
                        {
                            _islandIdlePhase += idleDt / 1000f * 2.2f;
                            if (_islandIdlePhase >= 6.2831853f) _islandIdlePhase -= 6.2831853f;
                            _forceAnim = true;
                        }
                    }
                    else
                    {
                        _islandIdleLastTick = nowTick;
                    }
                }
                else
                {
                    _coverSpinLastTick = nowTick;
                }

                // 自适应帧率：仅在真正有动画/滚动/播放进度时保持高帧率，静态空态/暂停时显著降频，
                // 避免空闲时每秒 20 次无意义签名计算与窗口同步。
                int wantInterval;
                bool snHas = _snap != null && _snap.HasSession;
                bool snPlaying = snHas && _snap.Playing;
                if (islandPanel)
                {
                    if (_islandAnimating || Math.Abs(_islandTarget - _islandT) > 0.002f) wantInterval = 16;
                    else if (_islandTarget > 0.5f)
                    {
                        // 展开空态约 10fps 驱动柔和声波；播放中约 15fps 让旋转封面/进度平滑
                        wantInterval = (!snHas && _islandT >= 0.985f) ? 100 : 66;
                    }
                    else wantInterval = (snPlaying || _marqueeActive || _forceAnim) ? 66 : 180;
                }
                else
                {
                    bool activeMotion = _marqueeActive || _forceAnim || snPlaying || _lyricsPopupOpen;
                    wantInterval = activeMotion ? 50 : 160;
                }
                // 鼠标穿透模式下按住 Alt 时提高轮询频率，及时临时接管鼠标以支持拖动位置
                if (cfg.Locked && (GetAsyncKeyState(0x12) & 0x8000) != 0 && wantInterval > 20) wantInterval = 20;
                if (_timer.Interval != wantInterval) _timer.Interval = wantInterval;

                // 沉浸模式：鼠标离开时降低底色不透明度，让系统任务栏透出来；移入恢复玻璃覆盖
                bool immersive = TaskbarLyricsConfig.NormalizeMode(cfg.Mode) == "immersive";
                _revealTarget = immersive ? (_mouseIn ? 1f : 0.56f) : 1f;
                if (Math.Abs(_reveal - _revealTarget) > 0.004f)
                {
                    _reveal += (_revealTarget - _reveal) * 0.22f;
                    if (Math.Abs(_reveal - _revealTarget) < 0.004f) _reveal = _revealTarget;
                    _forceAnim = true;
                }
                if (_panelOffset != 0 && (DateTime.UtcNow - _panelScrollAt).TotalSeconds > 4.0)
                {
                    _panelOffset = 0;
                    _forceAnim = true;
                }
                bool anim = _forceAnim || _marqueeActive;
                Render(anim);
                UpdateLyricsPopup(cfg);
                _forceAnim = false;
            }
            catch { }
        }

        private bool IsIslandPanelCfg(TaskbarLyricsConfig cfg)
        {
            if (cfg == null) return false;
            return string.Equals(TaskbarLyricsConfig.NormalizeMode(cfg.Mode), "floating", StringComparison.OrdinalIgnoreCase)
                && string.Equals(TaskbarLyricsConfig.NormalizeFloatStyle(cfg.FloatStyle), "panel", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsPopupMenuForeground()
        {
            try
            {
                IntPtr h = GetForegroundWindow();
                if (h == IntPtr.Zero || h == Handle) return false;
                System.Text.StringBuilder sb = new System.Text.StringBuilder(64);
                GetClassName(h, sb, sb.Capacity);
                string cls = sb.ToString();
                return cls == "#32768";
            }
            catch { return false; }
        }

        private void UpdateIslandAutoCollapse(TaskbarLyricsConfig cfg, int nowTick)
        {
            bool ldown = (GetAsyncKeyState(0x01) & 0x8000) != 0;
            bool rdown = (GetAsyncKeyState(0x02) & 0x8000) != 0;
            bool lEdge = ldown && !_prevLBtn;
            bool rEdge = rdown && !_prevRBtn;
            _prevLBtn = ldown;
            _prevRBtn = rdown;
            if (_islandTarget <= 0.5f)
            {
                _islandOutsideSince = 0;
                return;
            }
            if (cfg.Locked)
            {
                CollapseIsland();
                return;
            }
            Point cp = Cursor.Position;
            bool inside = _curW > 0 && cp.X >= _curX && cp.X < _curX + _curW && cp.Y >= _curY && cp.Y < _curY + _curH;
            // v18.58：从任务栏内胶囊点开后，鼠标往往停在原胶囊位置不动（位于展开面板下方）；
            // 该位置视为「仍在交互中」，不能因为鼠标没移进面板就自动收起。
            bool onDockSpot = false;
            if (!inside && IsIslandPanelCfg(cfg))
            {
                try
                {
                    Rectangle expR, colR;
                    GetIslandRects(cfg, out expR, out colR);
                    int padSpot = (int)Math.Round(10f * _scale);
                    Rectangle hitSpot = Rectangle.Inflate(colR, padSpot, padSpot);
                    onDockSpot = cp.X >= hitSpot.Left && cp.X < hitSpot.Right && cp.Y >= hitSpot.Top && cp.Y < hitSpot.Bottom;
                }
                catch { }
            }
            bool menuOpen = IsPopupMenuForeground();
            bool busy = _down || _dragging || _seekDrag || _pressedKey.Length > 0;
            if (lEdge && !busy && !menuOpen && !inside && onDockSpot)
            {
                // 展开状态下再次点击任务栏里的胶囊原位置：切换为收起
                CollapseIsland();
                return;
            }
            if ((lEdge || rEdge) && !inside && !busy && !menuOpen)
            {
                CollapseIsland();
                return;
            }
            if (!inside && !onDockSpot && !busy && !menuOpen)
            {
                if (_islandOutsideSince == 0) _islandOutsideSince = nowTick == 0 ? 1 : nowTick;
                // v18.58：移开后的停留时间从 0.32 秒放宽到 1.2 秒，给足阅读/操作时间
                else if ((uint)(nowTick - _islandOutsideSince) >= 1200u) CollapseIsland();
            }
            else
            {
                _islandOutsideSince = 0;
            }
        }

        private void ExpandIsland()
        {
            _islandTarget = 1f;
            _islandLastTick = Environment.TickCount;
            _islandOutsideSince = 0;
            _panelOffset = 0;
            _islandAnimating = true;
            _forceAnim = true;
            try { _timer.Interval = 16; } catch { }
        }

        private void CollapseIsland()
        {
            if (_islandTarget <= 0.5f && _islandT <= 0.001f) return;
            _islandTarget = 0f;
            _islandLastTick = Environment.TickCount;
            _islandOutsideSince = 0;
            _panelOffset = 0;
            _hoverKey = "";
            _pressedKey = "";
            _ballClickCandidate = false;
            _openClickCandidate = false;
            _islandAnimating = true;
            _forceAnim = true;
            try { _timer.Interval = 16; } catch { }
        }

        private void HideAll()
        {
            CloseLyricsPopupImmediate();
            try { if (Visible) Hide(); } catch { }
            UnregisterAppBar();
            _hasLayout = false;
            _lastSig = "";
            _lastXReset();
            _hits.Clear();
            _panelLineHits.Clear();
            _hoverKey = "";
            _pressedKey = "";
            _down = false;
            _dragging = false;
            _ballClickCandidate = false;
            _openClickCandidate = false;
            _seekDrag = false;
            _inSuppress = false;
            _islandT = 0f;
            _islandVel = 0f;
            _islandTarget = 0f;
            _islandAnimating = false;
            _islandOutsideSince = 0;
            _prevLBtn = false;
            _prevRBtn = false;
            _islandModeKey = "";
            _islandLastTick = 0;
            _coverSpinLastTick = 0;
            _islandIdlePhase = 0f;
            _islandIdleLastTick = 0;
        }

        private void _lastXReset()
        {
            _curX = -9999; _curY = -9999; _curW = 0; _curH = 0;
        }

        // ───────────────────────── 主渲染流程 ─────────────────────────

        private void Render(bool force)
        {
            if (IsDisposed || _state == null || _state.Config == null) return;
            TaskbarLyricsConfig cfg = EnsureCfg();
            if (!_state.Config.ShowTaskbarMedia)
            {
                HideAll();
                return;
            }
            RefreshAccent(cfg);

            string accentKey = Accent.ToArgb().ToString();
            if (accentKey != _lastAccentKey)
            {
                _lastAccentKey = accentKey;
                force = true;
            }
            try { TaskbarMediaMonitor.SetEnabled(true); TaskbarMediaMonitor.EnsureStarted(); } catch { }

            TaskbarMediaSnapshot snap = null;
            try { snap = TaskbarMediaMonitor.Snapshot; } catch { }
            _snap = snap ?? TaskbarMediaSnapshot.Empty;

            UpdateLyricsState(cfg);

            string mode = TaskbarLyricsConfig.NormalizeMode(cfg.Mode);
            if (mode != _mode)
            {
                if (_mode == "dock") UnregisterAppBar();
                _mode = mode;
                _lastSig = "";
                _panelOffset = 0;
                _hits.Clear();
                _panelLineHits.Clear();
                _hoverKey = "";
            }
            if (mode != "dock") UnregisterAppBar();
            string islandKey = (mode == "floating" && TaskbarLyricsConfig.NormalizeFloatStyle(cfg.FloatStyle) == "panel") ? "1" : "0";
            if (islandKey != _islandModeKey)
            {
                _islandModeKey = islandKey;
                _islandT = 0f;
                _islandVel = 0f;
                _islandTarget = 0f;
                _islandAnimating = false;
                _islandAngle = 0f;
                _islandOutsideSince = 0;
                _islandIdlePhase = 0f;
                _islandIdleLastTick = 0;
                _panelOffset = 0;
                _hitDx = 0f; _hitDy = 0f;
            }
            ApplyClickThrough(mode == "floating" && cfg.Locked && !_tempMoveUnlock);

            // 首次渲染 / 配置被外部修改（如设置页点击「悬浮样式」）时，统一校正悬浮歌词位置
            string rawStyleNow = TaskbarLyricsConfig.NormalizeFloatStyle(cfg.FloatStyle);
            if (!_placementInitDone)
            {
                _placementInitDone = true;
                NormalizeFloatPlacementOnEnter(cfg, mode, rawStyleNow);
                _lastRawFloatStyle = rawStyleNow;
                _lastEffectiveMode = mode;
            }
            else if (rawStyleNow != _lastRawFloatStyle)
            {
                if (mode == "floating")
                    RepositionOnFloatStyleChange(cfg, _lastEffectiveMode, rawStyleNow);
                _lastRawFloatStyle = rawStyleNow;
                _lastEffectiveMode = mode;
            }
            else if (mode == "floating" && _lastEffectiveMode != "floating")
            {
                // 从其它展示模式切回悬浮歌词：若旧坐标已跑出屏幕/压在任务栏下则恢复到统一默认位，否则沿用之前位置
                NormalizeFloatPlacementOnEnter(cfg, mode, rawStyleNow);
                _lastEffectiveMode = mode;
            }
            else
            {
                _lastEffectiveMode = mode;
            }

            Rectangle b;
            int edge = 1;
            if (!ComputeBounds(cfg, mode, out b, out edge))
            {
                HideAll();
                return;
            }
            int W = Math.Max(40, b.Width), H = Math.Max(24, b.Height);
            int X = b.X, Y = b.Y;

            LyricView view = BuildLyricView(cfg);
            string lineKey = view.Index + "|" + (view.Text ?? "");
            if (lineKey != _marqueeLineKey)
            {
                _marqueeLineKey = lineKey;
                _marqueeStartTick = Environment.TickCount;
            }

            UpdateNativeTaskbarState(cfg, mode);

            // 生成内容签名，避免暂停/空闲时无意义地反复刷新整张分层窗口
            string sig = BuildSignature(cfg, mode, view, X, Y, W, H);
            if (!force && sig == _lastSig && _hasLayout && Visible && _curX == X && _curY == Y && _curW == W && _curH == H)
                return;
            _lastSig = sig;

            if (!IsHandleCreated) { IntPtr h = Handle; }
            if (!Visible)
            {
                Bounds = new Rectangle(X, Y, W, H);
                Show();
            }
            _curX = X; _curY = Y; _curW = W; _curH = H; _hasLayout = true;

            try
            {
                using (Bitmap bmp = new Bitmap(W, H, PixelFormat.Format32bppPArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.CompositingQuality = CompositingQuality.HighQuality;
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        g.Clear(Color.Transparent);
                        _hits.Clear();
                        _panelLineHits.Clear();
                        _marqueeActive = false;
                        _hitDx = 0f; _hitDy = 0f;
                        DrawScene(g, W, H, mode, cfg, view);
                    }
                    Blit(bmp, X, Y, W, H);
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

        private string BuildSignature(TaskbarLyricsConfig cfg, string mode, LyricView view, int x, int y, int w, int h)
        {
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            LyricsFetchState ls = _lyricsState;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(160);
            sb.Append((int)_scale).Append('|').Append(GlassUi.Current.Key).Append('|').Append(mode).Append('|')
                .Append(cfg.FloatStyle).Append('|').Append(cfg.IslandCollapse ?? "").Append('|').Append(cfg.DockPosition).Append('|').Append(cfg.Align).Append('|')
                .Append(cfg.ShowCover ? '1' : '0').Append(cfg.ShowInfo ? '1' : '0').Append(cfg.ShowAux ? '1' : '0')
                .Append(cfg.SimulateChar ? '1' : '0').Append(cfg.Effects ? '1' : '0').Append(cfg.Locked ? '1' : '0')
                .Append('|').Append(cfg.ColorMode ?? "").Append('|').Append(cfg.ColorHex ?? "").Append('|').Append(Accent.ToArgb()).Append('|')
                .Append(cfg.BgMode ?? "").Append('|').Append(cfg.BgHex ?? "").Append('|').Append(cfg.BgOpacity).Append('|').Append(cfg.TextMode ?? "").Append('|')
                .Append((int)Math.Round(EstimatedBackdropLuminance() * 12.0)).Append('|')
                .Append(_nativeEmbeddedAuto ? "1" : "0").Append(_nativeThemeLight ? "1" : "0").Append('|')
                .Append(x).Append(',').Append(y).Append(',').Append(w).Append(',').Append(h).Append('|');
            sb.Append(sn.HasSession ? '1' : '0').Append(sn.Playing ? '1' : '0').Append('|')
                .Append(sn.Title ?? "").Append('|').Append(sn.Artist ?? "").Append('|').Append(sn.AppId ?? "").Append('|')
                .Append(sn.DurationMs).Append('|');
            sb.Append(ls != null ? ls.Status : "idle").Append('|').Append(ls != null ? ls.TrackKey : "").Append('|')
                .Append(_cover != null && !string.IsNullOrEmpty(_loadedCoverPath) ? "c" : "").Append('|')
                .Append(_loadedCoverPath ?? "").Append('|');
            sb.Append(view.HasDoc ? '1' : '0').Append(view.HasLine ? '1' : '0').Append(view.Index).Append('|')
                .Append(view.Text ?? "").Append('|').Append(view.Aux ?? "").Append('|').Append(view.StateText ?? "").Append('|');
            bool islandPanelSig = mode == "floating" && TaskbarLyricsConfig.NormalizeFloatStyle(cfg.FloatStyle) == "panel";
            bool islandExpandedSig = islandPanelSig && _islandT > 0.5f;
            int prog;
            if (islandPanelSig)
            {
                // 灵动岛面板：封面旋转按约 1.2° 一档刷新（展开约 8fps、收起约 8fps），比旧版 4fps 更顺滑且负载仍很低
                prog = islandExpandedSig ? (int)Math.Round(_islandAngle / 1.2f) : 0;
            }
            else prog = (int)Math.Round(view.Progress * 400f);
            sb.Append(prog).Append('|');
            if (!cfg.SimulateChar) sb.Append((int)Math.Round(view.ScrollProgress * 600f)).Append('|');
            TaskbarMediaSnapshot sn2 = _snap ?? TaskbarMediaSnapshot.Empty;
            int posBucket;
            if (islandPanelSig)
                posBucket = (sn2.HasSession && sn2.Playing && sn2.DurationMs > 0)
                    ? (int)Math.Min(100000, CurrentPositionMs() / 1000L) : 0;
            else
                posBucket = (sn2.HasSession && sn2.Playing && sn2.DurationMs > 0)
                    ? (int)Math.Min(100000, CurrentPositionMs() * 500L / sn2.DurationMs) : 0;
            sb.Append(posBucket).Append('|').Append(_panelOffset).Append('|').Append(_hoverKey).Append('|').Append(_pressedKey).Append('|')
                .Append((int)Math.Round(_reveal * 40f)).Append('|').Append(_mouseIn ? '1' : '0').Append('|')
                .Append((int)Math.Round(_islandT * 500f)).Append('|')
                .Append(islandPanelSig ? (int)Math.Round(_islandAngle / 1.2f) : (int)Math.Round(_islandAngle * 4f)).Append('|')
                .Append(_seekDrag ? _seekPreviewMs : -1).Append('|');
            DateTime now = DateTime.Now;
            sb.Append(now.Hour).Append(':').Append(now.Minute);
            return sb.ToString();
        }

        private void UpdateLyricsState(TaskbarLyricsConfig cfg)
        {
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            if (sn.HasSession && !string.IsNullOrEmpty(sn.Title))
            {
                bool isLx = string.Equals(sn.AppId ?? "", LxMineBridge.AppId, StringComparison.Ordinal)
                    && !string.IsNullOrEmpty(sn.LxSource) && !string.IsNullOrEmpty(sn.LxId);
                string plainKey = TaskbarLyricsLibrary.TrackKey(sn.Title, sn.Artist);
                string key = isLx ? TaskbarLyricsLibrary.LxTrackKey(sn.LxSource, sn.LxId, sn.Title, sn.Artist) : plainKey;
                bool reuseLx = false;
                if (!isLx && string.Equals(sn.AppId ?? "", LxMineBridge.AppId, StringComparison.Ordinal))
                {
                    // v18.49.0：LxMine announce 短暂不可用时，沿用当前曲目已加载的 LxMine 同源歌词，
                    // 避免跳回在线库造成版本/繁简/时间轴闪烁不一致
                    LyricsFetchState prev = TaskbarLyricsLibrary.Current;
                    if (prev != null && prev.Status == "ready" && prev.TrackKey != null
                        && prev.TrackKey.StartsWith("lx|", StringComparison.Ordinal)
                        && prev.TrackKey.EndsWith("|" + plainKey, StringComparison.Ordinal))
                    {
                        key = prev.TrackKey;
                        reuseLx = true;
                    }
                }
                if (key != _lastTrackKey)
                {
                    _lastTrackKey = key;
                    _panelOffset = 0;
                    if (isLx)
                        TaskbarLyricsLibrary.RequestLxMine(sn.LxSource, sn.LxId, sn.LxMid, sn.LxHash, sn.LxNumericId, sn.LxCoverUrl,
                            sn.Title, sn.Artist, sn.DurationMs, cfg.LocalDir, false);
                    else if (!reuseLx)
                    {
                        string platform = "";
                        try { platform = TaskbarMediaMonitor.PlatformKey(sn.AppId ?? ""); } catch { }
                        // 适配 QQ 音乐/网易云/酷狗等平台：按播放平台优先匹配同源歌词（QQ 音乐优先 QQ 歌词库，酷狗优先酷狗歌词库）
                        TaskbarLyricsLibrary.Request(sn.Title, sn.Artist, sn.DurationMs, cfg.LocalDir, false, platform);
                    }
                }
                LyricsFetchState st = TaskbarLyricsLibrary.Current;
                if (st == null || st.TrackKey != key)
                {
                    st = new LyricsFetchState();
                    st.TrackKey = key;
                    st.Status = "loading";
                }
                _lyricsState = st;
                EnsureCover(st);
            }
            else
            {
                if (_lastTrackKey.Length > 0)
                {
                    _lastTrackKey = "";
                    TaskbarLyricsLibrary.Clear();
                }
                _lyricsState = null;
                ClearCover();
            }
            // 本地进度插值：监控线程约 500~650ms 更新一次位置，这里在两次更新之间平滑推进
            if (!sn.HasSession)
            {
                _lastSnapPos = -1;
                _posBaseMs = 0;
                _posBaseTick = Environment.TickCount;
            }
            else if (sn.PositionMs != _lastSnapPos || sn.Playing != _lastSnapPlaying)
            {
                _lastSnapPos = sn.PositionMs;
                _lastSnapPlaying = sn.Playing;
                _posBaseMs = sn.PositionMs;
                _posBaseTick = Environment.TickCount;
            }
        }

        private long CurrentPositionMs()
        {
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            if (!sn.HasSession) return 0;
            long pos = _posBaseMs;
            if (sn.Playing)
            {
                int dt = Environment.TickCount - _posBaseTick;
                if (dt > 0 && dt < 4000) pos += dt;
            }
            if (pos < 0) pos = 0;
            if (sn.DurationMs > 0 && pos > sn.DurationMs) pos = sn.DurationMs;
            return pos;
        }

        private LyricView BuildLyricView(TaskbarLyricsConfig cfg)
        {
            LyricView v = new LyricView();
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            v.NowMs = CurrentPositionMs();
            if (!sn.HasSession) { v.StateText = "暂无播放"; return v; }
            LyricsFetchState st = _lyricsState;
            if (st == null || st.Status == "idle") { v.StateText = "正在匹配歌词…"; return v; }
            if (st.Status == "loading") { v.StateText = "正在匹配歌词…"; return v; }
            if (st.Status == "none" || st.Doc == null || st.Doc.Lines == null || st.Doc.Lines.Count == 0)
            {
                v.StateText = "未找到匹配歌词";
                return v;
            }
            LyricsDocument doc = st.Doc;
            v.HasDoc = true;
            long pos = v.NowMs + cfg.OffsetMs;
            int idx = doc.FindIndex(pos);
            if (idx < 0)
            {
                v.IsIntro = true;
                v.Index = -1;
                // 前奏阶段直接预告第一句歌词，不再重复显示「歌名 - 歌手」
                if (doc.Lines.Count > 0)
                {
                    v.Text = doc.Lines[0].Text ?? "";
                    if (cfg.ShowAux && doc.Lines.Count > 1)
                    {
                        string next0 = doc.Lines[1].Text ?? "";
                        if (next0.Length > 0 && next0 != v.Text) { v.Aux = next0; v.AuxIsNextLine = true; }
                    }
                }
                v.Progress = 0f;
                v.ScrollProgress = 0f;
                return v;
            }
            LyricLine cur = doc.Lines[idx];
            v.HasLine = true;
            v.Index = idx;
            v.Text = cur.Text ?? "";
            if (cfg.ShowAux)
            {
                if (!string.IsNullOrEmpty(cur.Aux)) v.Aux = cur.Aux;
                else if (idx + 1 < doc.Lines.Count)
                {
                    string next = doc.Lines[idx + 1].Text ?? "";
                    if (next.Length > 0 && next != v.Text) { v.Aux = next; v.AuxIsNextLine = true; }
                }
            }
            float sp = TaskbarLyricsLibrary.LineProgress(cur, pos);
            v.ScrollProgress = sp;
            if (cfg.SimulateChar) v.Progress = sp;
            else v.Progress = 1f;
            return v;
        }

        private void EnsureCover(LyricsFetchState st)
        {
            string path = st != null ? (st.CoverPath ?? "") : "";
            // v18.73：优先使用 Windows 媒体会话（SMTC）自带的官方专辑封面，
            // QQ 音乐 / 网易云 / 酷狗 / 酷我 / 汽水等平台均走同一通道，避免在线歌词库匹配错封面或没有封面
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            byte[] art = sn.HasSession ? sn.Artwork : null;
            bool hasArt = art != null && art.Length > 512;
            string key = hasArt
                ? ("art:" + art.Length + ":" + (sn.Title ?? "") + "|" + (sn.Artist ?? ""))
                : ("file:" + path);
            if (key == _loadedCoverPath) return;
            ClearCover();
            _loadedCoverPath = key;
            if (hasArt)
            {
                try
                {
                    using (MemoryStream ms = new MemoryStream(art))
                    using (Image tmp = Image.FromStream(ms))
                        _cover = new Bitmap(tmp);
                    _coverSmall = MakeCoverSmall(_cover, 128);
                    return;
                }
                catch { _cover = null; _coverSmall = null; }
            }
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image tmp = Image.FromStream(fs))
                    _cover = new Bitmap(tmp);
                _coverSmall = MakeCoverSmall(_cover, 128);
            }
            catch { _cover = null; _coverSmall = null; }
        }

        private static Bitmap MakeCoverSmall(Image src, int size)
        {
            if (src == null) return null;
            try
            {
                Bitmap bmp = new Bitmap(size, size);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.DrawImage(src, 0, 0, size, size);
                }
                return bmp;
            }
            catch { return null; }
        }

        private void ClearCover()
        {
            if (_cover != null) { try { _cover.Dispose(); } catch { } _cover = null; }
            if (_coverSmall != null) { try { _coverSmall.Dispose(); } catch { } _coverSmall = null; }
            _loadedCoverPath = "";
            _accentValid = false;
            _islandAngle = 0f;
            _coverSpinLastTick = 0;
        }

        private void ExtractAccent(Image img)
        {
            try
            {
                if (img == null) return;
                using (Bitmap small = new Bitmap(24, 24))
                {
                    using (Graphics g = Graphics.FromImage(small))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(img, 0, 0, 24, 24);
                    }
                    double sr = 0, sg = 0, sb = 0, wsum = 0;
                    for (int y = 0; y < 24; y++)
                    for (int x = 0; x < 24; x++)
                    {
                        Color c = small.GetPixel(x, y);
                        int max = Math.Max(c.R, Math.Max(c.G, c.B));
                        int min = Math.Min(c.R, Math.Min(c.G, c.B));
                        int sat = max - min;
                        if (max < 28 || sat < 16) continue;
                        double w = sat / 255.0 + 0.15;
                        sr += c.R * w; sg += c.G * w; sb += c.B * w; wsum += w;
                    }
                    if (wsum <= 0.01) return;
                    int r = (int)Math.Round(sr / wsum), gg = (int)Math.Round(sg / wsum), bb = (int)Math.Round(sb / wsum);
                    // 压暗到适合浅色玻璃上作为高亮歌词的颜色（与参考软件的专辑取色观感一致）
                    double lum = 0.2126 * r + 0.7152 * gg + 0.0722 * bb;
                    double target = 108.0;
                    if (lum > 118.0)
                    {
                        double k = target / Math.Max(1.0, lum);
                        r = (int)(r * k); gg = (int)(gg * k); bb = (int)(bb * k);
                    }
                    else if (lum < 42.0)
                    {
                        double k = 1.35;
                        r = Math.Min(255, (int)(r * k)); gg = Math.Min(255, (int)(gg * k)); bb = Math.Min(255, (int)(bb * k));
                    }
                    _accent = Color.FromArgb(255, Math.Max(0, Math.Min(255, r)), Math.Max(0, Math.Min(255, gg)), Math.Max(0, Math.Min(255, bb)));
                    _accentValid = true;
                }
            }
            catch { _accentValid = false; }
        }

        /// <summary>v18.48：歌词主题色默认跟随掌外当前主题色，自定义时使用 ColorHex。</summary>
        public static Color ResolveLyricAccent(TaskbarLyricsConfig cfg)
        {
            try
            {
                if (cfg != null && string.Equals((cfg.ColorMode ?? "").Trim(), "custom", StringComparison.OrdinalIgnoreCase))
                {
                    string h = (cfg.ColorHex ?? "").Trim().TrimStart('#');
                    if (h.Length == 6)
                    {
                        int r = Convert.ToInt32(h.Substring(0, 2), 16);
                        int g = Convert.ToInt32(h.Substring(2, 2), 16);
                        int b = Convert.ToInt32(h.Substring(4, 2), 16);
                        return Color.FromArgb(255, r, g, b);
                    }
                }
            }
            catch { }
            try { return GlassUi.Current.PrimaryDeep; } catch { return Color.FromArgb(37, 99, 235); }
        }

        private void RefreshAccent(TaskbarLyricsConfig cfg)
        {
            _accent = ResolveLyricAccent(cfg);
            _accentValid = true;
        }

        private Color Accent
        {
            get
            {
                if (_accentValid) return _accent;
                try { return GlassUi.Current.PrimaryDeep; } catch { return Color.FromArgb(37, 99, 235); }
            }
        }

        private Color AccentLight
        {
            get
            {
                Color a = Accent;
                int r = a.R + (255 - a.R) * 35 / 100;
                int g = a.G + (255 - a.G) * 35 / 100;
                int b = a.B + (255 - a.B) * 35 / 100;
                return Color.FromArgb(255, r, g, b);
            }
        }

        // ───────────────────────── 几何：四种模式 ─────────────────────────

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string cls, IntPtr title);

        private Rectangle GetTaskbarRect()
        {
            try
            {
                IntPtr shell = FindWindow("Shell_TrayWnd", IntPtr.Zero);
                if (shell != IntPtr.Zero && IsWindowVisible(shell))
                {
                    RECT r;
                    if (GetWindowRect(shell, out r))
                    {
                        int w = r.Right - r.Left, h = r.Bottom - r.Top;
                        if (w > 80 && h > 8) return new Rectangle(r.Left, r.Top, w, h);
                    }
                }
            }
            catch { }
            return Rectangle.Empty;
        }

        private bool ComputeBounds(TaskbarLyricsConfig cfg, string mode, out Rectangle b, out int appBarEdge)
        {
            b = Rectangle.Empty;
            appBarEdge = cfg.DockPosition == "top" ? 1 : 3;
            float s = _scale;
            Rectangle screen = Screen.PrimaryScreen.Bounds;
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Rectangle tb = GetTaskbarRect();
            bool tbOk = tb.Width > 80 && tb.Height > 8 && tb.Height < 160 && tb.Width >= tb.Height * 3;

            if (mode == "embedded")
            {
                if (!tbOk) { mode = "floating"; }
                else
                {
                    int H = Math.Max((int)(32 * s), Math.Min((int)(54 * s), tb.Height - (int)(6 * s)));
                    // 与 Windows 任务栏媒体卡片一致：紧凑横向卡片，停靠在托盘/电量条左侧；v18.68.4 加高加宽以承载更清晰的大一号文字
                    int W = (int)(340 * s);
                    Rectangle anchor = Rectangle.Empty;
                    try { if (StripBoundsProvider != null) anchor = StripBoundsProvider(); } catch { }
                    int leftLimit = tb.Left + (int)(tb.Width * 0.48f) + (int)(6 * s);
                    int rightLimit = tb.Right - (int)(430 * s);
                    if (anchor.Width > 0 && anchor.Y >= tb.Top && anchor.Y <= tb.Bottom) rightLimit = anchor.Left - (int)(8 * s);
                    int avail = rightLimit - leftLimit;
                    if (avail < W) W = avail - (int)(2 * s);
                    if (W < (int)(230 * s))
                    {
                        // 极窄剩余空间：退回整条任务栏左端（仍避免盖住托盘），保证卡片可见
                        leftLimit = tb.Left + (int)(12 * s);
                        int rightBasedW = Math.Min((int)(300 * s), tb.Width - (int)(430 * s));
                        W = Math.Max((int)(230 * s), rightBasedW);
                        rightLimit = tb.Right - (int)(430 * s);
                        if (anchor.Width > 0 && anchor.Y >= tb.Top && anchor.Y <= tb.Bottom) rightLimit = Math.Max(leftLimit + W, anchor.Left - (int)(8 * s));
                    }
                    if (W < (int)(200 * s)) W = Math.Max(80, tb.Width / 4);
                    int x;
                    if (cfg.EmbeddedX >= 0) x = Math.Max(tb.Left + (int)(6 * s), Math.Min(tb.Right - W - (int)(6 * s), cfg.EmbeddedX));
                    else x = rightLimit - W;
                    if (x < tb.Left + (int)(6 * s)) x = tb.Left + (int)(6 * s);
                    int y = tb.Top + (tb.Height - H) / 2;
                    b = new Rectangle(x, y, W, H);
                    return true;
                }
            }

            if (mode == "immersive" && tbOk)
            {
                b = new Rectangle(tb.Left, tb.Top, tb.Width, tb.Height);
                return true;
            }
            if (mode == "immersive" || mode == "embedded") mode = "floating";

            if (mode == "dock")
            {
                int H = (int)(48 * s);
                int W = screen.Width;
                int X = screen.Left;
                int Y = appBarEdge == 1 ? screen.Top : screen.Bottom - H;
                Rectangle rec = TryReserveAppBar(appBarEdge, new Rectangle(X, Y, W, H), screen, tb);
                if (rec.Width > 80 && rec.Height > 20) b = rec;
                else b = new Rectangle(X, Y, W, H);
                return true;
            }

            // floating
            string style = TaskbarLyricsConfig.NormalizeFloatStyle(cfg.FloatStyle);
            if (style == "panel")
            {
                // v18.52：多行歌词面板 → 灵动岛。默认收成任务栏上方的小胶囊，点击后弹簧展开成大卡片。
                // v18.53：也可收成悬浮球；点展开卡片底部的「收起至」即可在 任务栏胶囊 / 悬浮球 之间切换。
                Rectangle expR, colR;
                GetIslandRects(cfg, out expR, out colR);
                float te = _islandT;
                if (te < 0f) te = 0f;
                if (te > 1.025f) te = 1.025f;
                if (TaskbarLyricsConfig.NormalizeIslandCollapse(cfg.IslandCollapse) == "ball")
                {
                    // 悬浮球模式：窗口中心从球心平滑移到展开卡片中心，尺寸同步放大/缩小
                    float uc = Math.Min(1f, te);
                    int iw = (int)Math.Round(colR.Width + (expR.Width - colR.Width) * te);
                    int ih = (int)Math.Round(colR.Height + (expR.Height - colR.Height) * te);
                    if (iw < colR.Width) iw = colR.Width;
                    if (ih < colR.Height) ih = colR.Height;
                    float c0x = colR.X + colR.Width / 2f, c0y = colR.Y + colR.Height / 2f;
                    float c1x = expR.X + expR.Width / 2f, c1y = expR.Y + expR.Height / 2f;
                    float cx = c0x + (c1x - c0x) * uc;
                    float cy = c0y + (c1y - c0y) * uc;
                    b = new Rectangle((int)Math.Round(cx - iw / 2f), (int)Math.Round(cy - ih / 2f), iw, ih);
                    return true;
                }
                int pw = (int)Math.Round(colR.Width + (expR.Width - colR.Width) * te);
                int ph = (int)Math.Round(colR.Height + (expR.Height - colR.Height) * te);
                if (pw < colR.Width) pw = colR.Width;
                if (ph < colR.Height) ph = colR.Height;
                // v18.57：任务栏胶囊停靠任务栏内，展开面板在任务栏上方——同时插值 X 与底边位置，收起时平滑落回任务栏
                float tk = Math.Min(1f, te);
                int px = (int)Math.Round(colR.X + (expR.X - colR.X) * tk);
                int py = (int)Math.Round(colR.Bottom + (expR.Bottom - colR.Bottom) * tk - ph);
                b = new Rectangle(px, py, pw, ph);
                return true;
            }
            int fw, fh;
            if (style == "bar") { fw = (int)Math.Round(BarW * s); fh = (int)Math.Round(BarH * s); }
            else { fw = (int)Math.Round(566 * s); fh = (int)Math.Round(74 * s); }
            if (fw > work.Width - 8) fw = work.Width - 8;
            if (fh > work.Height - 8) fh = work.Height - 8;
            int fx, fy;
            if (cfg.FloatX >= 0 && cfg.FloatY >= 0)
            {
                fx = cfg.FloatX; fy = cfg.FloatY;
                Rectangle vs = SystemInformation.VirtualScreen;
                if (fx > vs.Right - 80) fx = vs.Right - 80;
                if (fy > vs.Bottom - 40) fy = vs.Bottom - 40;
                if (fx + fw < vs.Left + 40) fx = vs.Left + 40;
                if (fy + fh < vs.Top + 20) fy = vs.Top + 20;
            }
            else
            {
                Rectangle def = DefaultFloatRect(style, s);
                fx = def.X;
                fy = def.Y;
            }
            b = new Rectangle(fx, fy, fw, fh);
            return true;
        }

        /// <summary>悬浮歌词默认位置：歌词条默认停靠任务栏内部（托盘/电量条左侧，垂直居中）；胶囊默认贴近任务栏上方。</summary>
        private Rectangle DefaultFloatRect(string style, float s)
        {
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            bool bar = string.Equals(style, "bar", StringComparison.OrdinalIgnoreCase);
            int fw = (int)Math.Round((bar ? BarW : 566f) * s);
            int fh = (int)Math.Round((bar ? BarH : 74f) * s);
            if (bar)
            {
                Rectangle tb = GetTaskbarRect();
                bool tbOk = tb.Width > 80 && tb.Height > 8 && tb.Height < 160 && tb.Width >= tb.Height * 3;
                if (tbOk)
                {
                    if (fw > tb.Width - 16) fw = Math.Max(160, tb.Width - 16);
                    if (fh > tb.Height - 4) fh = Math.Max(24, tb.Height - 4);
                    Rectangle anchor = Rectangle.Empty;
                    try { if (StripBoundsProvider != null) anchor = StripBoundsProvider(); } catch { }
                    int rightLimit = tb.Right - (int)Math.Round(430f * s);
                    if (anchor.Width > 0 && anchor.Y >= tb.Top && anchor.Y <= tb.Bottom) rightLimit = anchor.Left - (int)Math.Round(8f * s);
                    int fx = rightLimit - fw;
                    int minX = tb.Left + (int)Math.Round(8f * s);
                    int maxX = tb.Right - fw - (int)Math.Round(8f * s);
                    if (maxX < minX) maxX = minX;
                    if (fx < minX) fx = minX;
                    if (fx > maxX) fx = maxX;
                    int fy = tb.Top + (tb.Height - fh) / 2;
                    return new Rectangle(fx, fy, fw, fh);
                }
            }
            if (fw > work.Width - 8) fw = Math.Max(80, work.Width - 8);
            if (fh > work.Height - 8) fh = Math.Max(40, work.Height - 8);
            int cx = work.Left + (work.Width - fw) / 2;
            int cy = work.Bottom - fh - (int)Math.Round(14f * s);
            if (cy < work.Top + 10) cy = work.Top + 10;
            return new Rectangle(cx, cy, fw, fh);
        }

        /// <summary>把悬浮歌词直接摆到主屏工作区中央（穿透锁定时也可用，设置页「移到桌面中央」调用）。</summary>
        public static void CenterFloatingOnDesktop(TaskbarLyricsConfig cfg)
        {
            if (cfg == null) return;
            cfg.Mode = "floating";
            float s = 1f;
            try { s = Math.Max(1f, Native.GetDpiForSystem() / 96f); } catch { s = 1f; }
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            string style = TaskbarLyricsConfig.NormalizeFloatStyle(cfg.FloatStyle);
            if (style == "panel")
            {
                // 歌词面板的“收起至任务栏”形态固定停靠任务栏；要放到桌面中央则用可自由摆放的悬浮球形态
                cfg.IslandCollapse = "ball";
                int d = (int)Math.Round(IslandBallSize * s);
                if (d > work.Width - 8) d = Math.Max(40, work.Width - 8);
                if (d > work.Height - 8) d = Math.Max(40, work.Height - 8);
                cfg.BallX = work.Left + Math.Max(0, (work.Width - d) / 2);
                cfg.BallY = work.Top + Math.Max(0, (work.Height - d) / 2);
                int ew = (int)Math.Round(IslandExpandedW * s), eh = (int)Math.Round(IslandExpandedH * s);
                if (ew > work.Width - 16) ew = Math.Max(200, work.Width - 16);
                if (eh > work.Height - 24) eh = Math.Max(160, work.Height - 24);
                cfg.FloatX = work.Left + Math.Max(8, (work.Width - ew) / 2);
                cfg.FloatY = work.Top + Math.Max(8, (work.Height - eh) / 2);
            }
            else
            {
                bool bar = string.Equals(style, "bar", StringComparison.OrdinalIgnoreCase);
                int fw = (int)Math.Round((bar ? BarW : 566f) * s);
                int fh = (int)Math.Round((bar ? BarH : 74f) * s);
                if (fw > work.Width - 8) fw = Math.Max(80, work.Width - 8);
                if (fh > work.Height - 8) fh = Math.Max(40, work.Height - 8);
                cfg.FloatX = work.Left + Math.Max(0, (work.Width - fw) / 2);
                cfg.FloatY = work.Top + Math.Max(0, (work.Height - fh) / 2);
            }
        }

        private void NormalizeFloatPlacementOnEnter(TaskbarLyricsConfig cfg, string mode, string style)
        {
            if (cfg == null || mode != "floating") return;
            if (style != "bar" && style != "capsule") return;
            Rectangle def = DefaultFloatRect(style, _scale);
            if (cfg.FloatX < 0 || cfg.FloatY < 0)
            {
                // 使用默认位置，不写死坐标，后续拖动仍可自由保存
                return;
            }
            Rectangle probe = new Rectangle(cfg.FloatX, cfg.FloatY, def.Width, def.Height);
            Rectangle area;
            try { area = Screen.FromRectangle(probe).Bounds; }
            catch { area = Screen.PrimaryScreen.Bounds; }
            bool bad = cfg.FloatX < area.Left - 60 || cfg.FloatX + def.Width > area.Right + 60
                || cfg.FloatY < area.Top - 20 || cfg.FloatY + def.Height > area.Bottom + 4;
            if (!bad) return;
            // 旧版本遗留坐标（换样式后仍沿用旧 FloatX/Y）大概率已经压在任务栏下方或跑到屏幕边角，回到统一默认位
            cfg.FloatX = def.X;
            cfg.FloatY = def.Y;
            try { _state.SaveConfig(); } catch { }
            _lastSig = "";
        }

        /// <summary>在设置页/右键菜单切换「悬浮样式」时保持当前视觉中心不跳变，并把新形态放进可视范围。</summary>
        private void RepositionOnFloatStyleChange(TaskbarLyricsConfig cfg, string oldMode, string newStyle)
        {
            if (cfg == null) return;
            float s = _scale;
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            bool hadRect = _hasLayout && _curW > 0 && _curH > 0;
            bool fromFloating = string.Equals(oldMode, "floating", StringComparison.OrdinalIgnoreCase);
            float prevCx = hadRect ? (_curX + _curW / 2f) : (work.Left + work.Width / 2f);
            float prevBottom = hadRect ? (_curY + _curH) : work.Bottom;

            if (newStyle == "bar" || newStyle == "capsule")
            {
                Rectangle def = DefaultFloatRect(newStyle, s);
                int fw = def.Width, fh = def.Height;
                int nx, ny;
                if (fromFloating && hadRect)
                {
                    // 胶囊 ↔ 透明歌词条：以原视觉中心对齐并保持底边位置；歌词条允许落在任务栏内部
                    nx = (int)Math.Round(prevCx - fw / 2f);
                    int bottom = (int)Math.Round(prevBottom);
                    Rectangle scr = Screen.PrimaryScreen.Bounds;
                    int maxBottom = newStyle == "bar" ? scr.Bottom - (int)Math.Round(2f * s) : work.Bottom - (int)Math.Round(14f * s);
                    if (bottom > maxBottom || bottom < scr.Top + fh) bottom = maxBottom;
                    ny = bottom - fh;
                }
                else
                {
                    nx = def.X;
                    ny = def.Y;
                }
                Rectangle scr2 = Screen.PrimaryScreen.Bounds;
                int minX = work.Left + 8, maxX = work.Right - fw - 8;
                if (maxX < minX) maxX = minX;
                if (nx < minX) nx = minX;
                if (nx > maxX) nx = maxX;
                int minY = newStyle == "bar" ? scr2.Top + (int)Math.Round(2f * s) : work.Top + 8;
                int maxY = newStyle == "bar" ? scr2.Bottom - fh - (int)Math.Round(2f * s) : work.Bottom - fh - 8;
                if (maxY < minY) maxY = minY;
                if (ny < minY) ny = minY;
                if (ny > maxY) ny = maxY;
                cfg.FloatX = nx;
                cfg.FloatY = ny;
            }
            else if (newStyle == "panel" && fromFloating && hadRect)
            {
                string col = TaskbarLyricsConfig.NormalizeIslandCollapse(cfg.IslandCollapse);
                if (col == "ball")
                {
                    int d = (int)Math.Round(IslandBallSize * s);
                    int bx = (int)Math.Round(prevCx - d / 2f);
                    int by = (int)Math.Round(prevBottom - d);
                    if (bx < work.Left + 4) bx = work.Left + 4;
                    if (bx > work.Right - d - 4) bx = work.Right - d - 4;
                    if (by < work.Top + 4) by = work.Top + 4;
                    if (by > work.Bottom - d - 4) by = work.Bottom - d - 4;
                    cfg.BallX = bx;
                    cfg.BallY = by;
                }
                else
                {
                    // v18.69：切换样式时保持视觉中心与底边位置；胶囊可自由摆放在桌面任意位置（不再强制吸附任务栏）
                    Rectangle vs = SystemInformation.VirtualScreen;
                    int cw = (int)Math.Round(IslandPillW * s), ch = (int)Math.Round(IslandPillH * s);
                    if (cw > vs.Width - 8) cw = Math.Max(120, vs.Width - 8);
                    int nx = (int)Math.Round(prevCx - cw / 2f);
                    int ny = (int)Math.Round(prevBottom - ch);
                    int minX = vs.Left + (int)Math.Round(4f * s);
                    int maxX = vs.Right - cw - (int)Math.Round(4f * s);
                    if (maxX < minX) maxX = minX;
                    int minY = vs.Top + (int)Math.Round(4f * s);
                    int maxY = vs.Bottom - ch - (int)Math.Round(4f * s);
                    if (maxY < minY) maxY = minY;
                    if (nx < minX) nx = minX;
                    if (nx > maxX) nx = maxX;
                    if (ny < minY) ny = minY;
                    if (ny > maxY) ny = maxY;
                    cfg.IslandTaskbarX = nx;
                    cfg.IslandTaskbarY = ny;
                }
            }
            try { _state.SaveConfig(); } catch { }
            _lastSig = "";
            _islandT = 0f; _islandVel = 0f; _islandTarget = 0f; _islandAnimating = false;
            _islandOutsideSince = 0; _islandModeKey = "";
            _hoverKey = ""; _pressedKey = ""; _mouseIn = false;
        }

        private void GetIslandRects(TaskbarLyricsConfig cfg, out Rectangle expanded, out Rectangle collapsed)
        {
            float s = _scale;
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Rectangle vs = SystemInformation.VirtualScreen;
            int ew = (int)Math.Round(IslandExpandedW * s), eh = (int)Math.Round(IslandExpandedH * s);
            if (ew > vs.Width - 16) ew = Math.Max(200, vs.Width - 16);
            if (eh > vs.Height - 24) eh = Math.Max(160, vs.Height - 24);
            bool ballMode = TaskbarLyricsConfig.NormalizeIslandCollapse(cfg != null ? cfg.IslandCollapse : "taskbar") == "ball";
            if (ballMode)
            {
                int d = (int)Math.Round(IslandBallSize * s);
                if (d > vs.Width - 8) d = Math.Max(40, vs.Width - 8);
                if (d > vs.Height - 8) d = Math.Max(40, vs.Height - 8);
                int bx, by;
                if (cfg != null && cfg.BallX >= 0 && cfg.BallY >= 0)
                {
                    bx = cfg.BallX; by = cfg.BallY;
                }
                else
                {
                    // 默认停靠在工作区右侧偏下（任务栏上方），不挡托盘时间与桌面歌词
                    bx = work.Right - d - (int)Math.Round(22f * s);
                    by = work.Bottom - d - (int)Math.Round(92f * s);
                }
                // v18.69：悬浮球可自由拖到整个桌面（含任务栏与多显示器虚拟屏幕）任意位置
                int bMinX = vs.Left + 4, bMaxX = vs.Right - d - 4;
                int bMinY = vs.Top + 4, bMaxY = vs.Bottom - d - 4;
                if (bMaxX < bMinX) bMaxX = bMinX;
                if (bMaxY < bMinY) bMaxY = bMinY;
                if (bx < bMinX) bx = bMinX;
                if (bx > bMaxX) bx = bMaxX;
                if (by < bMinY) by = bMinY;
                if (by > bMaxY) by = bMaxY;
                collapsed = new Rectangle(bx, by, d, d);
                float ccx = bx + d / 2f, ccy = by + d / 2f;
                int ex = (int)Math.Round(ccx - ew / 2f);
                int ey = (int)Math.Round(ccy - eh / 2f);
                int eMinX = vs.Left + 8, eMaxX = vs.Right - ew - 8;
                int eMinY = vs.Top + 8, eMaxY = vs.Bottom - eh - 8;
                if (eMaxX < eMinX) eMaxX = eMinX;
                if (eMaxY < eMinY) eMaxY = eMinY;
                if (ex < eMinX) ex = eMinX;
                if (ex > eMaxX) ex = eMaxX;
                if (ey < eMinY) ey = eMinY;
                if (ey > eMaxY) ey = eMaxY;
                expanded = new Rectangle(ex, ey, ew, eh);
                return;
            }
            // v18.69：任务栏胶囊默认仍停靠在任务栏内（IslandTaskbarY=-1 自动垂直居中），
            // 但支持自由拖动到桌面任意位置：拖动后同时保存 X/Y，展开面板始终跟随胶囊。
            Rectangle tb = GetTaskbarRect();
            bool tbOk = tb.Width > 80 && tb.Height > 8 && tb.Height < 160 && tb.Width >= tb.Height * 3;
            int cw = (int)Math.Round(IslandPillW * s), ch = (int)Math.Round(IslandPillH * s);
            if (tbOk)
            {
                if (cw > tb.Width - 8) cw = Math.Max(120, tb.Width - 8);
                if (ch > tb.Height - 8) ch = Math.Max(28, tb.Height - 8);
            }
            if (cw > vs.Width - 8) cw = Math.Max(120, vs.Width - 8);
            if (ch > vs.Height - 8) ch = Math.Max(28, vs.Height - 8);
            bool freeY = cfg != null && cfg.IslandTaskbarY >= 0;
            int px, py;
            if (cfg != null && cfg.IslandTaskbarX >= 0) px = cfg.IslandTaskbarX;
            else px = tbOk ? tb.Right - cw - (int)Math.Round(430f * s) : work.Right - cw - (int)Math.Round(22f * s);
            if (freeY) py = cfg.IslandTaskbarY;
            else py = tbOk ? tb.Top + (tb.Height - ch) / 2 : work.Bottom - ch - (int)Math.Round(14f * s);
            int minX, maxX, minY, maxY;
            if (!freeY && tbOk)
            {
                minX = tb.Left + (int)Math.Round(4f * s);
                maxX = tb.Right - cw - (int)Math.Round(4f * s);
                minY = tb.Top + (int)Math.Round(2f * s);
                maxY = tb.Bottom - ch - (int)Math.Round(2f * s);
            }
            else
            {
                minX = vs.Left + (int)Math.Round(4f * s);
                maxX = vs.Right - cw - (int)Math.Round(4f * s);
                minY = vs.Top + (int)Math.Round(4f * s);
                maxY = vs.Bottom - ch - (int)Math.Round(4f * s);
            }
            if (maxX < minX) maxX = minX;
            if (maxY < minY) maxY = minY;
            if (px < minX) px = minX;
            if (px > maxX) px = maxX;
            if (py < minY) py = minY;
            if (py > maxY) py = maxY;
            collapsed = new Rectangle(px, py, cw, ch);
            // 展开面板：水平居中对齐胶囊；默认停靠任务栏时下沿与任务栏底边齐平，拖到别处时从胶囊底部上方展开
            int gap = (int)Math.Round(4f * s);
            int exx = px + (cw - ew) / 2;
            int eyy = py + ch + gap - eh;
            int exMin = vs.Left + 8, exMax = vs.Right - ew - 8;
            int eyMin = vs.Top + 8, eyMax = vs.Bottom - eh - 8;
            if (exMax < exMin) exMax = exMin;
            if (eyMax < eyMin) eyMax = eyMin;
            if (exx < exMin) exx = exMin;
            if (exx > exMax) exx = exMax;
            if (eyy < eyMin) eyy = eyMin;
            if (eyy > eyMax) eyy = eyMax;
            expanded = new Rectangle(exx, eyy, ew, eh);
        }

        private Rectangle TryReserveAppBar(int edge, Rectangle draft, Rectangle screen, Rectangle taskbar)
        {
            string key = edge + ":" + draft.Width + ":" + draft.Height + ":" + screen.Left + ":" + screen.Width + ":" + taskbar.Top + ":" + taskbar.Height;
            if (_appBarRegistered && _appBarReady && key == _appBarKey) return _appBarRect;
            try
            {
                if (!IsHandleCreated) { IntPtr h = Handle; }
                if (!_appBarRegistered)
                {
                    APPBARDATA d0 = new APPBARDATA();
                    d0.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                    d0.hWnd = Handle;
                    d0.uCallbackMessage = 0x8051;
                    d0.uEdge = (uint)edge;
                    SHAppBarMessage(0, ref d0); // ABM_NEW
                    _appBarRegistered = true;
                    _appBarReady = false;
                }
                APPBARDATA d = new APPBARDATA();
                d.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                d.hWnd = Handle;
                d.uCallbackMessage = 0x8051;
                d.uEdge = (uint)edge;
                d.rc.Left = draft.Left; d.rc.Top = draft.Top; d.rc.Right = draft.Right; d.rc.Bottom = draft.Bottom;
                SHAppBarMessage(2, ref d); // ABM_QUERYPOS
                int H = draft.Height;
                if (edge == 1) { d.rc.Bottom = d.rc.Top + H; }
                else { d.rc.Top = d.rc.Bottom - H; }
                d.rc.Left = screen.Left; d.rc.Right = screen.Right;
                SHAppBarMessage(3, ref d); // ABM_SETPOS
                Rectangle r = new Rectangle(d.rc.Left, d.rc.Top, d.rc.Right - d.rc.Left, d.rc.Bottom - d.rc.Top);
                if (r.Width > 80 && r.Height > 16)
                {
                    _appBarRect = r;
                    _appBarKey = key;
                    _appBarEdge = edge;
                    _appBarReady = true;
                    return r;
                }
            }
            catch { }
            _appBarReady = false;
            return Rectangle.Empty;
        }

        private void UnregisterAppBar()
        {
            if (!_appBarRegistered) return;
            try
            {
                if (IsHandleCreated)
                {
                    APPBARDATA d = new APPBARDATA();
                    d.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                    d.hWnd = Handle;
                    SHAppBarMessage(1, ref d); // ABM_REMOVE
                }
            }
            catch { }
            _appBarRegistered = false;
            _appBarReady = false;
            _appBarKey = "";
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct APPBARDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uCallbackMessage;
            public uint uEdge;
            public RECT rc;
            public IntPtr lParam;
        }

        [DllImport("shell32.dll")]
        private static extern UIntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

        private void ApplyClickThrough(bool on)
        {
            if (!IsHandleCreated) return;
            if (_clickThrough == on) return;
            try
            {
                int idx = -20; // GWL_EXSTYLE
                long ex;
                if (IntPtr.Size == 8) ex = GetWindowLongPtr64(Handle, idx).ToInt64();
                else ex = GetWindowLong32(Handle, idx);
                long WS_EX_TRANSPARENT = 0x00000020L;
                if (on) ex |= WS_EX_TRANSPARENT; else ex &= ~WS_EX_TRANSPARENT;
                if (IntPtr.Size == 8) SetWindowLongPtr64(Handle, idx, new IntPtr(ex));
                else SetWindowLong32(Handle, idx, (int)ex);
                Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0027); // NOMOVE|NOSIZE|NOZORDER|FRAMECHANGED|NOACTIVATE
                _clickThrough = on;
            }
            catch { }
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        // ───────────────────────── 绘制总入口 ─────────────────────────

        private void DrawScene(Graphics g, int W, int H, string mode, TaskbarLyricsConfig cfg, LyricView view)
        {
            PrepareCardVisual(cfg, mode);
            if (mode == "immersive" && H < 160) DrawImmersive(g, W, H, cfg, view);
            else if (mode == "dock") DrawDock(g, W, H, cfg, view);
            else if (mode == "floating") DrawFloating(g, W, H, cfg, view);
            else DrawEmbedded(g, W, H, cfg, view);
        }

        private void AddHit(string key, RectangleF rect)
        {
            Hit h = new Hit();
            h.Key = key;
            h.Rect = new RectangleF(rect.X + _hitDx, rect.Y + _hitDy, rect.Width, rect.Height);
            _hits.Add(h);
        }

        private string HitAt(Point p)
        {
            for (int i = _hits.Count - 1; i >= 0; i--)
            {
                if (_hits[i].Rect.Contains(p.X, p.Y)) return _hits[i].Key;
            }
            return "";
        }

        private void AddPanelLineHit(int lineIndex, RectangleF rect)
        {
            Hit h = new Hit();
            h.Key = "line:" + lineIndex;
            h.Rect = new RectangleF(rect.X + _hitDx, rect.Y + _hitDy, rect.Width, rect.Height);
            _panelLineHits.Add(h);
            _hits.Add(h);
        }

        // ───────────────────────── 通用绘制辅助 ─────────────────────────

        private static Color A(Color c, int alpha)
        {
            if (alpha < 0) alpha = 0;
            if (alpha > 255) alpha = 255;
            return Color.FromArgb(alpha, c.R, c.G, c.B);
        }

        private Color Tint(Color baseColor, Color tint, float amount)
        {
            int r = (int)(baseColor.R * (1f - amount) + tint.R * amount);
            int gg = (int)(baseColor.G * (1f - amount) + tint.G * amount);
            int b = (int)(baseColor.B * (1f - amount) + tint.B * amount);
            return Color.FromArgb(baseColor.A, Math.Max(0, Math.Min(255, r)), Math.Max(0, Math.Min(255, gg)), Math.Max(0, Math.Min(255, b)));
        }

        private void DrawGlassCard(Graphics g, RectangleF r, float radius, int alpha, float opacity)
        {
            if (opacity <= 0.001f) return;
            Color primary = GlassUi.Current.Primary;
            Color ac = Accent;
            // 顶部接近纯白的柔光，底部混入专辑主色，随封面换色但不抢文字对比度
            Color top = Color.FromArgb(Math.Min(250, Math.Max(180, alpha + 12)), 255, 255, 255);
            Color mid = Tint(Color.FromArgb(Math.Max(160, alpha - 8), 255, 255, 255), primary, 0.12f);
            Color bottom = Tint(Color.FromArgb(Math.Max(140, alpha - 34), 255, 255, 255), ac, 0.16f);
            if (opacity < 0.999f)
            {
                top = Color.FromArgb(ScaleAlpha(top.A, opacity), top.R, top.G, top.B);
                mid = Color.FromArgb(ScaleAlpha(mid.A, opacity), mid.R, mid.G, mid.B);
                bottom = Color.FromArgb(ScaleAlpha(bottom.A, opacity), bottom.R, bottom.G, bottom.B);
            }
            using (GraphicsPath p = GlassUi.Round(r, radius))
            using (LinearGradientBrush b = new LinearGradientBrush(new PointF(r.Left, r.Top), new PointF(r.Right, r.Bottom), top, bottom))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { top, mid, bottom };
                cb.Positions = new float[] { 0f, 0.46f, 1f };
                b.InterpolationColors = cb;
                g.FillPath(b, p);
            }
            // 顶部高光
            using (GraphicsPath p2 = GlassUi.Round(new RectangleF(r.X + 1.4f, r.Y + 1.2f, r.Width - 2.8f, r.Height - 2.4f), Math.Max(2f, radius - 1.2f)))
            using (Pen pen = new Pen(Color.FromArgb(ScaleAlpha(175, opacity), 255, 255, 255), 1.1f))
                g.DrawPath(pen, p2);
            // 轻微投影/底边
            using (GraphicsPath p3 = GlassUi.Round(new RectangleF(r.X + 1f, r.Y + 1f, r.Width - 2f, r.Height - 2f), Math.Max(2f, radius - 1f)))
            using (Pen pen = new Pen(Color.FromArgb(ScaleAlpha(50, opacity), 30, 41, 59), 1.0f))
                g.DrawPath(pen, p3);
            // 顶部柔光条
            using (GraphicsPath hi = GlassUi.Round(new RectangleF(r.X + r.Height * 0.04f, r.Y + 1.5f, r.Width - r.Height * 0.08f, 1.3f), 0.65f))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(ScaleAlpha(170, opacity), 255, 255, 255)))
                g.FillPath(sb, hi);
        }

        // ───────────────────────── v18.51：卡片背景与文字清晰度 ─────────────────────────

        public static Color ResolveCardBgColor(TaskbarLyricsConfig cfg)
        {
            return ParseHexRgb(cfg != null ? cfg.BgHex : "#FFFFFF", Color.White);
        }

        private static Color ParseHexRgb(string hex, Color fallback)
        {
            try
            {
                string h = (hex ?? "").Trim().TrimStart('#');
                if (h.Length == 6)
                {
                    int r = Convert.ToInt32(h.Substring(0, 2), 16);
                    int g = Convert.ToInt32(h.Substring(2, 2), 16);
                    int b = Convert.ToInt32(h.Substring(4, 2), 16);
                    return Color.FromArgb(255, r, g, b);
                }
            }
            catch { }
            return fallback;
        }

        private static double ApparentLuminance(Color c)
        {
            return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
        }

        /// <summary>估算歌词卡片背后的桌面亮度（0 黑 ~ 1 白）：读取桌面壁纸并重点采样底部任务栏区域，15 秒缓存。</summary>
        private static double EstimatedBackdropLuminance()
        {
            int now = Environment.TickCount;
            int age = unchecked(now - _wallpaperLumTick);
            if (_wallpaperLum >= 0 && age >= 0 && age < 15000) return _wallpaperLum;
            double lum = 0.42;
            try
            {
                string path = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", "") as string;
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (Image img = Image.FromStream(fs))
                    using (Bitmap small = new Bitmap(32, 18))
                    {
                        using (Graphics sg = Graphics.FromImage(small))
                        {
                            sg.InterpolationMode = InterpolationMode.HighQualityBilinear;
                            sg.DrawImage(img, new Rectangle(0, 0, 32, 18));
                        }
                        double sum = 0;
                        int n = 0;
                        for (int y = 11; y < 18; y++)
                        {
                            for (int x = 0; x < 32; x++)
                            {
                                sum += ApparentLuminance(small.GetPixel(x, y));
                                n++;
                            }
                        }
                        if (n > 0) lum = sum / n;
                    }
                }
                else
                {
                    string bg = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Colors", "Background", "") as string;
                    string[] parts = (bg ?? "").Split(new char[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
                    int rr, gg, bb;
                    if (parts.Length >= 3 && int.TryParse(parts[0], out rr) && int.TryParse(parts[1], out gg) && int.TryParse(parts[2], out bb))
                    {
                        lum = (0.2126 * rr + 0.7152 * gg + 0.0722 * bb) / 255.0;
                    }
                    else
                    {
                        object th = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
                        lum = (th is int && (int)th == 0) ? 0.12 : 0.88;
                    }
                }
            }
            catch { }
            _wallpaperLum = Math.Max(0.0, Math.Min(1.0, lum));
            _wallpaperLumTick = now;
            return _wallpaperLum;
        }

        private static bool ResolveLightText(TaskbarLyricsConfig cfg, string mode, out bool shadow)
        {
            string bg = TaskbarLyricsConfig.NormalizeBgMode(cfg != null ? cfg.BgMode : "glass");
            bool barGlass = mode == "floating" && TaskbarLyricsConfig.NormalizeFloatStyle(cfg != null ? cfg.FloatStyle : "") == "bar" && bg == "glass";
            if (barGlass) bg = "transparent";
            string tm = TaskbarLyricsConfig.NormalizeTextMode(cfg != null ? cfg.TextMode : "auto");
            if (tm == "light") { shadow = bg != "glass"; return true; }
            if (tm == "dark")
            {
                // 深色字默认不加白晕（小字号会被冲淡）；只有手动把深色字用于深底时才补一层很淡的柔光
                shadow = bg != "glass" && EstimatedBackdropLuminance() < 0.42;
                return false;
            }
            if (bg == "glass")
            {
                // v18.52：歌词面板改为苹果灵动岛深色液态玻璃，玻璃态默认用白色字；手动选深色字时仍走浅色玻璃
                bool panel = mode == "floating" && TaskbarLyricsConfig.NormalizeFloatStyle(cfg != null ? cfg.FloatStyle : "") == "panel";
                shadow = false;
                if (panel) return true;
                // 内嵌任务栏 / Dock 的液态玻璃背景在降低不透明度后，会根据底图明暗自动切换深/白字，避免低透明度下字看不清
                if (cfg != null && (mode == "embedded" || mode == "dock"))
                {
                    float gop = GlassOpacityFactor(cfg);
                    if (gop < 0.995f)
                    {
                        double underLum = EstimatedBackdropLuminance();
                        double effLum = 0.96 * gop + underLum * (1.0 - gop);
                        return effLum < 0.5;
                    }
                }
                return false;
            }
            double under = EstimatedBackdropLuminance();
            if (bg == "transparent") { shadow = true; return under < 0.58; }
            Color c = ParseHexRgb(cfg != null ? cfg.BgHex : "#FFFFFF", Color.White);
            double op = Math.Max(0, Math.Min(100, cfg != null ? cfg.BgOpacity : 100)) / 100.0;
            double eff = ApparentLuminance(c) * op + under * (1.0 - op);
            bool light = eff < 0.56;
            // 浅底深字保持原生锐利，不叠白色描边；深底浅字才加黑描边
            shadow = light && op < 0.995;
            return light;
        }

        /// <summary>采样歌词条四周 4 个窄条区域的实际画面亮度（避开条自身，防止把文字采样进去造成明暗闪烁）。</summary>
        private double SampleBackdropAroundBar()
        {
            Rectangle r = new Rectangle(_curX, _curY, _curW, _curH);
            int now = Environment.TickCount;
            int age = unchecked(now - _barLumTick);
            if (_barLum >= 0 && r == _barLumRect && age >= 0 && age < 1500) return _barLum;
            double sum = 0;
            int n = 0;
            try
            {
                if (r.Width > 0 && r.Height > 0)
                {
                    Rectangle vs = SystemInformation.VirtualScreen;
                    int bandY = r.Y + (int)Math.Round(6f * _scale);
                    int bandH = Math.Max(4, Math.Min(r.Height - (int)Math.Round(12f * _scale), (int)Math.Round(20f * _scale)));
                    int strip = Math.Max(4, (int)Math.Round(6f * _scale));
                    int gap = Math.Max(4, (int)Math.Round(10f * _scale));
                    int edgeW = Math.Min((int)Math.Round(30f * _scale), Math.Max(6, r.Width - 16));
                    Rectangle[] probes = new Rectangle[]
                    {
                        new Rectangle(r.X - gap, bandY, strip, bandH),
                        new Rectangle(r.Right + gap - strip, bandY, strip, bandH),
                        new Rectangle(r.X + 8, r.Y - gap, edgeW, strip),
                        new Rectangle(r.X + 8, r.Bottom + gap - strip, edgeW, strip)
                    };
                    foreach (Rectangle pr in probes)
                    {
                        Rectangle q = Rectangle.Intersect(pr, vs);
                        if (q.Width < 2 || q.Height < 2) continue;
                        using (Bitmap bmp = new Bitmap(q.Width, q.Height, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics sg = Graphics.FromImage(bmp))
                                sg.CopyFromScreen(q.X, q.Y, 0, 0, new Size(q.Width, q.Height), CopyPixelOperation.SourceCopy);
                            for (int y = 0; y < q.Height; y++)
                                for (int x = 0; x < q.Width; x++)
                                    sum += ApparentLuminance(bmp.GetPixel(x, y));
                            n += q.Width * q.Height;
                        }
                    }
                }
            }
            catch { }
            double result = n >= 8 ? sum / n : EstimatedBackdropLuminance();
            _barLum = Math.Max(0.0, Math.Min(1.0, result));
            _barLumTick = now;
            _barLumRect = r;
            return _barLum;
        }

        private static bool IsSystemLightTaskbarTheme()
        {
            try
            {
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
                return Convert.ToInt32(v) == 1;
            }
            catch { return false; }
        }

        /// <summary>
        /// 判断当前任务栏是否为未开启透明的原生外观；关闭透明引擎、引擎未连接或当前场景生效为 Normal 时都算原生任务栏。
        /// 内嵌歌词卡片默认（液态玻璃+自动配色 / 透明+自动配色）会自动切换为原生无底单色样式，与任务栏电量条一致。
        /// </summary>
        private void UpdateNativeTaskbarState(TaskbarLyricsConfig cfg, string mode)
        {
            bool nativeActive = true;
            try
            {
                TaskbarTransparencyConfig tb = _state != null && _state.Config != null ? _state.Config.TaskbarTransparency : null;
                if (tb != null && tb.Enabled)
                {
                    TaskbarEngineSnapshot snap = TaskbarEngine.GetSnapshot(_state.Config);
                    string eff = snap != null && snap.Attached ? (snap.Effective ?? "") : "";
                    nativeActive = !(snap != null && snap.Attached && !string.IsNullOrEmpty(eff)
                        && !string.Equals(eff, "normal", StringComparison.OrdinalIgnoreCase));
                }
            }
            catch { nativeActive = true; }
            _nativeTaskbarStyle = mode == "embedded" && nativeActive;
            _nativeThemeLight = IsSystemLightTaskbarTheme();
            string bgMode = TaskbarLyricsConfig.NormalizeBgMode(cfg != null ? cfg.BgMode : "glass");
            string tm = TaskbarLyricsConfig.NormalizeTextMode(cfg != null ? cfg.TextMode : "auto");
            // 只在自动配色且用户未指定自定义背景色时接管，显式自定义样式继续按用户设置绘制。
            _nativeEmbeddedAuto = _nativeTaskbarStyle && tm == "auto" && (bgMode == "glass" || bgMode == "transparent");
        }

        private void PrepareCardVisual(TaskbarLyricsConfig cfg, string mode)
        {
            if (_nativeEmbeddedAuto)
            {
                _lightText = !_nativeThemeLight;
                _textShadow = false;
                _textShadowColor = Color.Black;
                _textShadowAlpha = 0;
                _islandShadowBoost = 1f;
                return;
            }
            string styleNow = TaskbarLyricsConfig.NormalizeFloatStyle(cfg != null ? cfg.FloatStyle : "");
            if ((mode == "floating" && (styleNow == "bar" || styleNow == "capsule")) || mode == "dock" || mode == "immersive")
            {
                // v18.69：悬浮歌词条 / 胶囊 / Dock / 沉浸任务栏统一为同一种深色烟熏液态玻璃 + 高对比冷白/亮蓝字；
                // 低透明度或透明底时按实际画面亮度自动选深浅字，手动文字配色始终优先
                string tm = TaskbarLyricsConfig.NormalizeTextMode(cfg != null ? cfg.TextMode : "auto");
                string bg = TaskbarLyricsConfig.NormalizeBgMode(cfg != null ? cfg.BgMode : "glass");
                bool light;
                if (tm == "light") light = true;
                else if (tm == "dark") light = false;
                else if (bg == "glass" && GlassOpacityFactor(cfg) >= 0.30f) light = true;
                else if (bg == "custom")
                {
                    Color c = ParseHexRgb(cfg != null ? cfg.BgHex : "#FFFFFF", Color.White);
                    double op = Math.Max(0, Math.Min(100, cfg != null ? cfg.BgOpacity : 100)) / 100.0;
                    double eff = ApparentLuminance(c) * op + SampleBackdropAroundBar() * (1.0 - op);
                    light = eff < 0.56;
                }
                else light = SampleBackdropAroundBar() < 0.55;
                _lightText = light;
                _textShadow = light;
                _textShadowColor = light ? Color.Black : Color.White;
                _textShadowAlpha = light ? 165 : 0;
                _islandShadowBoost = 1f;
                return;
            }
            bool shadow;
            _lightText = ResolveLightText(cfg, mode, out shadow);
            _textShadow = shadow;
            _textShadowColor = _lightText ? Color.Black : Color.White;
            _textShadowAlpha = _lightText ? 190 : 110;
            float glassOp = GlassOpacityFactor(cfg);
            _islandShadowBoost = 1f;
            if (TaskbarLyricsConfig.NormalizeBgMode(cfg != null ? cfg.BgMode : "glass") == "glass" && glassOp < 0.8f)
                _islandShadowBoost = Math.Min(1.5f, 1f + (0.8f - glassOp) * 1.6f);
        }

        private Color CardStrong()
        {
            return _lightText ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(255, 15, 23, 42);
        }

        private Color CardSub()
        {
            return _lightText ? Color.FromArgb(238, 241, 245, 249) : Color.FromArgb(250, 51, 65, 85);
        }

        private Color CardAux()
        {
            return _lightText ? Color.FromArgb(228, 226, 232, 240) : Color.FromArgb(225, 51, 65, 85);
        }

        private Color CardRest()
        {
            return _lightText ? Color.FromArgb(224, 226, 232, 240) : Color.FromArgb(220, 51, 65, 85);
        }

        private Color CardIcon(int alpha)
        {
            return _lightText ? Color.FromArgb(alpha, 248, 250, 252) : Color.FromArgb(alpha, 51, 65, 85);
        }

        private Color CardPlayed()
        {
            return _lightText ? AccentLight : Accent;
        }

        /// <summary>v18.68.6：歌词卡片/胶囊的玻璃不透明度系数（0~1），BgOpacity 对液态玻璃与自定义背景都生效。</summary>
        private static float GlassOpacityFactor(TaskbarLyricsConfig cfg)
        {
            int op = cfg != null ? cfg.BgOpacity : 100;
            if (op < 0) op = 0;
            if (op > 100) op = 100;
            return op / 100f;
        }

        private static int ScaleAlpha(int a, float factor)
        {
            int v = (int)Math.Round(a * factor);
            if (v < 0) return 0;
            if (v > 255) return 255;
            return v;
        }

        /// <summary>按配置绘制卡片背景：液态玻璃 / 全透明（不绘制底板） / 自定义颜色与不透明度。</summary>
        private void DrawCardBackdrop(Graphics g, RectangleF r, float radius, int glassAlpha, TaskbarLyricsConfig cfg)
        {
            string bg = TaskbarLyricsConfig.NormalizeBgMode(cfg != null ? cfg.BgMode : "glass");
            if (bg == "transparent") return;
            if (bg == "glass")
            {
                float op = GlassOpacityFactor(cfg);
                if (op <= 0.001f) return;
                DrawGlassCard(g, r, radius, glassAlpha, op);
                return;
            }
            int a = Math.Max(0, Math.Min(255, (int)Math.Round(Math.Max(0, Math.Min(100, cfg.BgOpacity)) / 100.0 * 255.0)));
            if (a <= 0) return;
            Color c = ParseHexRgb(cfg.BgHex, Color.White);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(a, c.R, c.G, c.B)))
            {
                if (radius < 0.5f) g.FillRectangle(b, r);
                else
                {
                    using (GraphicsPath p = GlassUi.Round(r, radius)) g.FillPath(b, p);
                }
            }
            if (radius < 0.5f || a < 10) return;
            using (GraphicsPath p2 = GlassUi.Round(new RectangleF(r.X + 1.4f, r.Y + 1.2f, r.Width - 2.8f, r.Height - 2.4f), Math.Max(2f, radius - 1.2f)))
            using (Pen pen = new Pen(Color.FromArgb(Math.Min(150, a * 2 / 5), 255, 255, 255), 1.1f))
                g.DrawPath(pen, p2);
            using (GraphicsPath p3 = GlassUi.Round(new RectangleF(r.X + 1f, r.Y + 1f, r.Width - 2f, r.Height - 2f), Math.Max(2f, radius - 1f)))
            using (Pen pen = new Pen(Color.FromArgb(Math.Min(60, a / 5), 0, 0, 0), 1.0f))
                g.DrawPath(pen, p3);
        }

        private void DrawCover(Graphics g, RectangleF r, float radius, bool border)
        {
            // 封面柔和投影，让玻璃上的小封面更有层次
            if (border)
            {
                using (GraphicsPath sp = GlassUi.Round(new RectangleF(r.X + 0.4f, r.Y + 1.4f, r.Width, r.Height), radius))
                using (SolidBrush sh = new SolidBrush(Color.FromArgb(46, 15, 23, 42)))
                    g.FillPath(sh, sp);
            }
            using (GraphicsPath path = GlassUi.Round(r, radius))
            {
                GraphicsState st = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                Image cov = _coverSmall ?? _cover;
                if (cov != null)
                {
                    if (_coverSmall == null) _coverSmall = MakeCoverSmall(_cover, 128);
                    cov = _coverSmall ?? _cover;
                    float ia = (float)cov.Width / Math.Max(1, cov.Height);
                    float ta = r.Width / Math.Max(1f, r.Height);
                    RectangleF src;
                    if (ia > ta)
                    {
                        float sw = cov.Height * ta;
                        src = new RectangleF((cov.Width - sw) / 2f, 0, sw, cov.Height);
                    }
                    else
                    {
                        float sh = cov.Width / Math.Max(0.01f, ta);
                        src = new RectangleF(0, (cov.Height - sh) / 2f, cov.Width, sh);
                    }
                    g.DrawImage(cov, r, src, GraphicsUnit.Pixel);
                }
                else
                {
                    Color ac = Accent;
                    using (LinearGradientBrush b = new LinearGradientBrush(r, A(ac, 245), A(Tint(ac, Color.White, 0.45f), 245), 45f))
                        g.FillPath(b, path);
                    DrawNoteGlyph(g, new RectangleF(r.X + r.Width * 0.20f, r.Y + r.Height * 0.18f, r.Width * 0.60f, r.Height * 0.64f), Color.FromArgb(235, 255, 255, 255));
                }
                g.Restore(st);
            }
            if (border)
            {
                using (GraphicsPath path = GlassUi.Round(r, radius))
                {
                    using (Pen p = new Pen(Color.FromArgb(185, 255, 255, 255), 1f))
                        g.DrawPath(p, path);
                    using (Pen hl = new Pen(Color.FromArgb(60, 255, 255, 255), 1f))
                        g.DrawLine(hl, r.X + radius * 0.6f, r.Y + 1f, r.Right - radius * 0.6f, r.Y + 1f);
                }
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

        private void DrawPlayPause(Graphics g, RectangleF box, bool playing, Color c, float s)
        {
            if (playing)
            {
                float w = box.Width * 0.125f, h = box.Height * 0.40f, gap = box.Width * 0.115f;
                float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
                using (SolidBrush b = new SolidBrush(c))
                using (GraphicsPath p1 = GlassUi.Round(new RectangleF(cx - gap - w, cy - h / 2f, w, h), Math.Max(0.8f, w * 0.32f)))
                using (GraphicsPath p2 = GlassUi.Round(new RectangleF(cx + gap, cy - h / 2f, w, h), Math.Max(0.8f, w * 0.32f)))
                {
                    g.FillPath(b, p1);
                    g.FillPath(b, p2);
                }
            }
            else
            {
                float w = box.Width * 0.40f, h = box.Height * 0.46f;
                float cx = box.X + box.Width * 0.54f, cy = box.Y + box.Height / 2f;
                PointF[] pts = new PointF[]
                {
                    new PointF(cx - w / 2f, cy - h / 2f),
                    new PointF(cx + w / 2f, cy),
                    new PointF(cx - w / 2f, cy + h / 2f)
                };
                using (SolidBrush b = new SolidBrush(c)) g.FillPolygon(b, pts);
            }
        }

        private void DrawPrevIcon(Graphics g, RectangleF box, Color c)
        {
            float w = box.Width * 0.34f, h = box.Height * 0.42f;
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            using (SolidBrush b = new SolidBrush(c))
            {
                PointF[] pts = new PointF[]
                {
                    new PointF(cx + w * 0.55f, cy - h / 2f),
                    new PointF(cx + w * 0.55f, cy + h / 2f),
                    new PointF(cx - w * 0.10f, cy)
                };
                g.FillPolygon(b, pts);
                float bw = Math.Max(1.6f, box.Width * 0.075f);
                g.FillRectangle(b, cx - w * 0.38f, cy - h / 2f, bw, h);
            }
        }

        private void DrawNextIcon(Graphics g, RectangleF box, Color c)
        {
            float w = box.Width * 0.34f, h = box.Height * 0.42f;
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            using (SolidBrush b = new SolidBrush(c))
            {
                PointF[] pts = new PointF[]
                {
                    new PointF(cx - w * 0.55f, cy - h / 2f),
                    new PointF(cx - w * 0.55f, cy + h / 2f),
                    new PointF(cx + w * 0.10f, cy)
                };
                g.FillPolygon(b, pts);
                float bw = Math.Max(1.6f, box.Width * 0.075f);
                g.FillRectangle(b, cx + w * 0.38f - bw, cy - h / 2f, bw, h);
            }
        }

        private void DrawMenuDots(Graphics g, RectangleF box, Color c)
        {
            float r = Math.Max(1.5f, box.Width * 0.085f);
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            using (SolidBrush b = new SolidBrush(c))
            {
                g.FillEllipse(b, cx - box.Width * 0.30f - r, cy - r, r * 2f, r * 2f);
                g.FillEllipse(b, cx - r, cy - r, r * 2f, r * 2f);
                g.FillEllipse(b, cx + box.Width * 0.30f - r, cy - r, r * 2f, r * 2f);
            }
        }

        private StringFormat Sf(StringAlignment align, bool trim)
        {
            StringFormat sf = new StringFormat(StringFormat.GenericTypographic);
            sf.Alignment = align;
            sf.LineAlignment = StringAlignment.Center;
            sf.FormatFlags |= StringFormatFlags.NoWrap;
            if (trim) sf.Trimming = StringTrimming.EllipsisCharacter;
            return sf;
        }

        private StringFormat SfTop()
        {
            StringFormat sf = new StringFormat(StringFormat.GenericTypographic);
            sf.Alignment = StringAlignment.Near;
            sf.LineAlignment = StringAlignment.Near;
            sf.FormatFlags |= StringFormatFlags.NoWrap;
            return sf;
        }

        private float MeasureW(Graphics g, string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
                return g.MeasureString(text, font, 10000, sf).Width;
            }
        }

        private float FontPx(Font f)
        {
            return f.GetHeight();
        }

        private string FitText(Graphics g, string text, Font font, float maxW)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (maxW <= 8f) return "";
            if (MeasureW(g, text, font) <= maxW) return text;
            string ell = "…";
            int lo = 0, hi = text.Length;
            string best = ell;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                string t = mid <= 0 ? "" : text.Substring(0, mid);
                if (MeasureW(g, t + ell, font) <= maxW) { best = t + ell; lo = mid + 1; }
                else hi = mid - 1;
            }
            return best;
        }

        private void DrawText(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align, bool trim)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (trim) text = FitText(g, text, font, rect.Width);
            if (text.Length == 0) return;
            // GDI+ 在布局矩形高度小于字体行高时会整行不绘制；这里按字体行高扩充矩形并保持垂直中心不变
            float fh = font.GetHeight(g) + 3f;
            if (rect.Height < fh)
            {
                float cy = rect.Y + rect.Height / 2f;
                rect = new RectangleF(rect.X, cy - fh / 2f, rect.Width, fh);
            }
            rect.Y = (float)Math.Round(rect.Y);
            if (_textShadow && color.A >= 24)
            {
                float ds = Math.Max(0.75f, _scale);
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(_textShadowAlpha, _textShadowColor)))
                using (StringFormat sf = Sf(align, false))
                {
                    if (_lightText)
                    {
                        g.DrawString(text, font, sb, new RectangleF(rect.X + 0.5f * ds, rect.Y + 1.3f * ds, rect.Width, rect.Height), sf);
                        g.DrawString(text, font, sb, new RectangleF(rect.X - 0.7f * ds, rect.Y + 0.4f * ds, rect.Width, rect.Height), sf);
                    }
                    else g.DrawString(text, font, sb, new RectangleF(rect.X + 0.4f * ds, rect.Y + 0.9f * ds, rect.Width, rect.Height), sf);
                }
            }
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat sf = Sf(align, false))
                g.DrawString(text, font, b, rect, sf);
        }

        private void DrawTextShadow(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align, float s, int shadowAlpha)
        {
            if (string.IsNullOrEmpty(text)) return;
            text = FitText(g, text, font, rect.Width);
            if (text.Length == 0) return;
            float fh2 = font.GetHeight(g) + 3f;
            if (rect.Height < fh2)
            {
                float cy2 = rect.Y + rect.Height / 2f;
                rect = new RectangleF(rect.X, cy2 - fh2 / 2f, rect.Width, fh2);
            }
            rect.Y = (float)Math.Round(rect.Y);
            float dy = Math.Max(1f, 1.4f * s);
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(shadowAlpha, 0, 0, 0)))
            using (StringFormat sf = Sf(align, false))
            {
                g.DrawString(text, font, sb, new RectangleF(rect.X, rect.Y + dy, rect.Width, rect.Height), sf);
                g.DrawString(text, font, sb, new RectangleF(rect.X + 1f, rect.Y + dy * 0.5f, rect.Width, rect.Height), sf);
            }
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat sf = Sf(align, false))
                g.DrawString(text, font, b, rect, sf);
        }

        /// <summary>v18.68.3：灵动岛深色玻璃上的文字——未启用全局描边时补一层柔和的黑色投影，让白字/浅字在透亮玻璃上依然锐利清晰。</summary>
        private void DrawIslandText(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align, float s, int shadowAlpha)
        {
            if (string.IsNullOrEmpty(text) || font == null || color.A <= 0) return;
            Font gf = IslandGdiFont(font);
            int sa = shadowAlpha;
            if (_lightText && _islandShadowBoost > 0f) sa = (int)Math.Round(shadowAlpha * _islandShadowBoost);
            if (sa > 236) sa = 236;
            DrawGdiCardText(g, text, gf, color, rect, align, s, sa, true);
        }

        private static float Ease01(float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return t * t * (3f - 2f * t);
        }

        /// <summary>超长文本的来回滚动位移：左端停顿 → 滚到右端 → 停顿 → 滚回左端。</summary>
        private float MarqueeShift(float travel, float s)
        {
            if (travel <= 0.5f) return 0f;
            int elapsed = unchecked(Environment.TickCount - _marqueeStartTick);
            if (elapsed < 0) elapsed = 0;
            double tsec = elapsed / 1000.0;
            float pause = 1.1f;
            float speed = 46f * Math.Max(0.75f, s);
            double scrollT = Math.Max(0.65, travel / speed);
            double cycle = 2.0 * (pause + scrollT);
            double t = tsec % cycle;
            if (t < pause) return 0f;
            if (t < pause + scrollT) return travel * Ease01((float)((t - pause) / scrollT));
            if (t < 2.0 * pause + scrollT) return travel;
            return travel * (1f - Ease01((float)((t - 2.0 * pause - scrollT) / scrollT)));
        }

        private void DrawScrollingText(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align, float s)
        {
            if (string.IsNullOrEmpty(text) || rect.Width <= 4f) return;
            float tw = MeasureW(g, text, font);
            if (tw <= rect.Width + 0.5f)
            {
                DrawText(g, text, font, color, rect, align, false);
                return;
            }
            float shift = MarqueeShift(tw - rect.Width, s);
            _marqueeActive = true;
            _marqueeOffset = shift;
            GraphicsState outer = g.Save();
            try
            {
                g.SetClip(new RectangleF(rect.X - 0.5f, rect.Y - 1f, rect.Width + 1f, rect.Height + 2f), CombineMode.Intersect);
                float fh = font.GetHeight(g) + 3f;
                RectangleF rr = rect;
                if (rr.Height < fh)
                {
                    float cy = rr.Y + rr.Height / 2f;
                    rr = new RectangleF(rr.X, cy - fh / 2f, rr.Width, fh);
                }
                if (_textShadow)
                {
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(_textShadowAlpha, _textShadowColor)))
                    using (StringFormat sf = Sf(StringAlignment.Near, false))
                    {
                        g.DrawString(text, font, sb, new RectangleF(rr.X - shift + (_lightText ? 1.2f : 0.5f) * s, rr.Y + (_lightText ? 1.4f : 0.9f) * s, tw + 6f, rr.Height), sf);
                        if (_lightText) g.DrawString(text, font, sb, new RectangleF(rr.X - shift - 0.8f * s, rr.Y + 0.5f * s, tw + 6f, rr.Height), sf);
                    }
                }
                using (SolidBrush b = new SolidBrush(color))
                using (StringFormat sf = Sf(StringAlignment.Near, false))
                    g.DrawString(text, font, b, new RectangleF(rr.X - shift, rr.Y, tw + 6f, rr.Height), sf);
            }
            finally { g.Restore(outer); }
        }

        /// <summary>
        /// 逐字/逐行填充歌词：底字 + 按进度裁剪的高亮字 + 可选的笔触下划线。
        /// v18.50.0：超长歌词不再来回跑马灯（会向右滚回导致后半句看不见），改为跟随本句演唱进度单向向左滚动：
        /// 开头从左侧显示，唱到哪就滚到哪，句尾停在末尾完整显示后半句，绝不回滚。
        /// </summary>
        private void DrawLyricFill(Graphics g, string text, Font font, RectangleF rect, float progress, float scrollProgress, Color played, Color rest, StringAlignment align,
            float s, bool shadow, bool underline)
        {
            if (string.IsNullOrEmpty(text)) return;
            float fullW = MeasureW(g, text, font);
            bool overflow = fullW > rect.Width + 0.5f;
            float x;
            if (overflow)
            {
                float sp = Math.Max(0f, Math.Min(1f, scrollProgress));
                float shift = (fullW - rect.Width) * sp;
                _marqueeActive = true;
                _marqueeOffset = shift;
                x = rect.X - shift;
            }
            else
            {
                x = rect.X;
                if (align == StringAlignment.Center) x = rect.X + (rect.Width - fullW) / 2f;
                else if (align == StringAlignment.Far) x = rect.Right - fullW;
            }
            float y = rect.Y + (rect.Height - font.GetHeight(g)) / 2f;
            // 垂直方向贴齐整像素，避免小字号在中文字形上出现半像素重采样发虚
            y = (float)Math.Round(y);
            if (align == StringAlignment.Near) x = (float)Math.Round(x);
            float p = Math.Max(0f, Math.Min(1f, progress));

            GraphicsState outer = null;
            if (overflow)
            {
                outer = g.Save();
                g.SetClip(new RectangleF(rect.X - 0.5f, rect.Y - 2f, rect.Width + 1f, rect.Height + 4f), CombineMode.Intersect);
            }
            try
            {
                if (shadow || _textShadow)
                {
                    Color shc = _textShadow ? _textShadowColor : Color.Black;
                    int sha = _textShadow ? _textShadowAlpha : 165;
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(Math.Max(0, Math.Min(255, sha)), shc)))
                    using (StringFormat sf = SfTop())
                    {
                        g.DrawString(text, font, sb, new PointF(x + 1.2f * s, y + 1.4f * s), sf);
                        if (_textShadow || _lightText) g.DrawString(text, font, sb, new PointF(x - 0.7f * s, y + 0.4f * s), sf);
                    }
                }
                using (SolidBrush rb = new SolidBrush(rest))
                using (StringFormat sf = SfTop())
                    g.DrawString(text, font, rb, new PointF(x, y), sf);

                if (p > 0.001f)
                {
                    GraphicsState st = g.Save();
                    RectangleF clip = new RectangleF(x - 1f, rect.Y - 1f, fullW * p + 1f, rect.Height + 2f);
                    g.SetClip(clip, CombineMode.Intersect);
                    // 已唱部分带一点由主色向浅色的渐变，像参考软件一样有流动感
                    Color playedEnd = Tint(played, Color.White, 0.28f);
                    using (LinearGradientBrush pb = new LinearGradientBrush(
                        new RectangleF(x - 2f, y - 2f, Math.Max(4f, fullW + 4f), Math.Max(4f, font.GetHeight(g) + 4f)),
                        played, playedEnd, 0f))
                    using (StringFormat sf = SfTop())
                        g.DrawString(text, font, pb, new PointF(x, y), sf);
                    g.Restore(st);
                }
                if (underline && p > 0.002f)
                {
                    float ly = y + font.GetHeight(g) - 0.5f * s;
                    using (Pen pen = new Pen(A(played, 165), Math.Max(1.5f, 2.0f * s)))
                    {
                        pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                        g.DrawLine(pen, x + 1f, ly, x + Math.Max(1f, fullW * p), ly);
                    }
                }
            }
            finally { if (outer != null) g.Restore(outer); }
        }

        private void DrawPillButton(Graphics g, RectangleF r, string text, string key, bool primary, float s)
        {
            bool hover = _hoverKey == key;
            bool pressed = _pressedKey == key;
            Color primaryC = GlassUi.Current.Primary;
            using (GraphicsPath p = GlassUi.Round(r, r.Height / 2f))
            {
                if (primary)
                {
                    using (SolidBrush b = new SolidBrush(A(primaryC, hover ? 240 : 215))) g.FillPath(b, p);
                }
                else
                {
                    if (_lightText)
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(hover ? 120 : (pressed ? 90 : 70), 15, 23, 42))) g.FillPath(b, p);
                    else
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(hover ? 215 : (pressed ? 160 : 140), 255, 255, 255))) g.FillPath(b, p);
                    using (Pen pen = new Pen(Color.FromArgb(_lightText ? 120 : 175, 255, 255, 255), 1f)) g.DrawPath(pen, p);
                }
            }
            Color tc = primary ? Color.White : (_lightText ? Color.FromArgb(248, 250, 252) : Color.FromArgb(255, 30, 41, 59));
            if (_gdiCardAux != null) DrawGdiCardText(g, text, _gdiCardAux, tc, r, StringAlignment.Center, s, 0, false);
            else DrawText(g, text, _fBtn, tc, r, StringAlignment.Center, false);
            AddHit(key, r);
        }

        private string FormatTime(long ms)
        {
            if (ms < 0) ms = 0;
            long sec = ms / 1000L;
            return (sec / 60L) + ":" + (sec % 60L).ToString("00");
        }

        private void DrawProgressBar(Graphics g, RectangleF bar, TaskbarMediaSnapshot sn, float s, bool showTimes)
        {
            if (sn == null || !sn.HasSession) return;
            long dur = sn.DurationMs > 0 ? sn.DurationMs : 1;
            float p = (float)Math.Max(0.0, Math.Min(1.0, (double)CurrentPositionMs() / dur));
            bool seeking = _seekDrag && _seekPreviewMs >= 0;
            if (seeking) p = (float)Math.Max(0.0, Math.Min(1.0, (double)_seekPreviewMs / dur));
            Color ac = CardPlayed();
            float h = Math.Max(3f, 4.2f * s);
            RectangleF track = new RectangleF(bar.X, bar.Y + (bar.Height - h) / 2f, bar.Width, h);
            using (GraphicsPath tp = GlassUi.Round(track, h / 2f))
            using (SolidBrush tb = new SolidBrush(_lightText ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(54, 71, 85, 105)))
                g.FillPath(tb, tp);
            float pw = Math.Max(h, track.Width * p);
            if (p > 0.001f)
            {
                using (GraphicsPath pp = GlassUi.Round(new RectangleF(track.X, track.Y, pw, track.Height), h / 2f))
                using (SolidBrush pb = new SolidBrush(ac))
                    g.FillPath(pb, pp);
            }
            float kx = track.X + track.Width * p;
            float kr = Math.Max(4.5f, 5.6f * s);
            using (SolidBrush kb = new SolidBrush(Color.White)) g.FillEllipse(kb, kx - kr, track.Y + track.Height / 2f - kr, kr * 2f, kr * 2f);
            using (Pen kp = new Pen(A(ac, 210), 1.2f)) g.DrawEllipse(kp, kx - kr, track.Y + track.Height / 2f - kr, kr * 2f, kr * 2f);

            AddHit("progress", new RectangleF(bar.X - 4f * s, bar.Y - 8f * s, bar.Width + 8f * s, bar.Height + 16f * s));
            _seekRect = bar;
            if (showTimes)
            {
                long nowMs = seeking ? _seekPreviewMs : CurrentPositionMs();
                string ts = FormatTime(nowMs) + " / " + FormatTime(sn.DurationMs);
                using (SolidBrush tb = new SolidBrush(CardSub()))
                using (StringFormat sf = Sf(StringAlignment.Far, false))
                    g.DrawString(ts, _fTiny, tb, new RectangleF(bar.X, bar.Y + bar.Height - 0.5f * s, bar.Width, 18f * s), sf);
            }
        }

        // ───────────────────────── 模式 1：内嵌任务栏 ─────────────────────────

        private void DrawEmbedded(Graphics g, int W, int H, TaskbarLyricsConfig cfg, LyricView view)
        {
            // 参照 Windows 11 任务栏媒体卡片：紧凑圆角液态玻璃卡（封面 + 歌名/歌手 + 上一首/播放/下一首），
            // 默认可直接内嵌停靠在系统托盘/电量条左侧；关闭「显示歌曲信息」时保留歌词行回退显示。
            float s = _scale;
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            RectangleF full = new RectangleF(0, 0, W, H);
            float radius = Math.Max(8f, Math.Min(H * 0.30f, 14f * s));
            float glassOp = GlassOpacityFactor(cfg);
            string bgMode = TaskbarLyricsConfig.NormalizeBgMode(cfg.BgMode);
            bool nativeAuto = _nativeEmbeddedAuto;
            if (nativeAuto)
            {
                // 原生任务栏模式：不画常驻玻璃/胶囊底，只保留极低透明度的命中底（保证空白区域也能点开播放器），
                // 鼠标悬停时出现类似系统托盘的淡圆角高亮。
                using (SolidBrush hit = new SolidBrush(Color.FromArgb(1, 0, 0, 0)))
                    g.FillRectangle(hit, full);
                if (_mouseIn)
                {
                    RectangleF hoverRect = new RectangleF(1f * s, 2f * s, Math.Max(1f, W - 2f * s), Math.Max(1f, H - 4f * s));
                    using (GraphicsPath hp = GlassUi.Round(hoverRect, Math.Min(8f * s, hoverRect.Height / 2f)))
                    using (SolidBrush hb = new SolidBrush(_lightText ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(20, 0, 0, 0)))
                        g.FillPath(hb, hp);
                }
            }
            else if (bgMode == "glass")
            {
                // 任务栏内媒体卡片：干净的单层浅色磨砂底 + 一圈细描边；不透明度真正按设置 0–100% 生效
                float op = Math.Max(0f, Math.Min(1f, glassOp));
                if (op > 0.001f)
                {
                    Color primary = GlassUi.Current.Primary;
                    Color top = Color.FromArgb(ScaleAlpha(250, op), 255, 255, 255);
                    Color mid = Tint(Color.FromArgb(ScaleAlpha(244, op), 255, 255, 255), primary, 0.07f);
                    Color bottom = Tint(Color.FromArgb(ScaleAlpha(230, op), 255, 255, 255), Accent, 0.10f);
                    RectangleF rIn = new RectangleF(0.5f, 0.5f, Math.Max(1f, W - 1f), Math.Max(1f, H - 1f));
                    using (GraphicsPath p = GlassUi.Round(rIn, Math.Max(2f, radius - 0.5f)))
                    using (LinearGradientBrush b = new LinearGradientBrush(new PointF(0, 0), new PointF(0, H), top, bottom))
                    {
                        ColorBlend cb = new ColorBlend(3);
                        cb.Colors = new Color[] { top, mid, bottom };
                        cb.Positions = new float[] { 0f, 0.48f, 1f };
                        b.InterpolationColors = cb;
                        g.FillPath(b, p);
                        using (Pen rim = new Pen(Color.FromArgb(ScaleAlpha(72, op), 51, 65, 85), 1f))
                            g.DrawPath(rim, p);
                    }
                }
            }
            else
            {
                DrawCardBackdrop(g, full, radius, 236, cfg);
            }

            // 左侧专辑主色柔光：仅液态玻璃模式叠加，透明/自定义背景保持用户设定
            if (!nativeAuto && bgMode == "glass" && glassOp > 0.001f)
            {
                float glowOp = glassOp;
                GraphicsState gs0 = g.Save();
                using (GraphicsPath cp = GlassUi.Round(full, radius)) g.SetClip(cp, CombineMode.Intersect);
                using (LinearGradientBrush glow = new LinearGradientBrush(
                    new RectangleF(0, 0, Math.Max(110f, W * 0.44f), H), A(Accent, (int)Math.Round(20 * glowOp)), A(Accent, 0), 0f))
                    g.FillRectangle(glow, 0, 0, W * 0.44f, H);
                g.Restore(gs0);
            }
            DrawMediaStatusCard(g, full, cfg, view, 1f, sn, sn.HasSession, s, true, false);
        }

        // ───────────────────────── 模式 2：沉浸整条任务栏 ─────────────────────────

        private void DrawHoverPillBg(Graphics g, RectangleF r, string key, float radius, float s)
        {
            if (_hoverKey != key && _pressedKey != key) return;
            bool pressed = _pressedKey == key;
            int alpha = pressed ? (_lightText ? 40 : 24) : (_lightText ? 26 : 14);
            using (GraphicsPath p = GlassUi.Round(r, radius < 0f ? r.Height / 2f : radius))
            using (SolidBrush b = new SolidBrush(_lightText ? Color.FromArgb(alpha, 255, 255, 255) : Color.FromArgb(alpha, 15, 23, 42)))
                g.FillPath(b, p);
        }

        private void DrawImmersive(Graphics g, int W, int H, TaskbarLyricsConfig cfg, LyricView view)
        {
            // v18.69 重做：统一深色烟熏液态玻璃 + GDI 提示字形，左侧封面/歌曲信息与播放控制，中间清晰歌词，
            // 右侧进度/时钟/内嵌/菜单；全部文字与悬浮条、胶囊、Dock 同一套字号、字重与蓝白配色。
            float s = _scale;
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            bool has = sn.HasSession;
            bool playing = has && sn.Playing;
            RectangleF full = new RectangleF(0, 0, W, H);
            float op = GlassOpacityFactor(cfg);
            string bgMode = TaskbarLyricsConfig.NormalizeBgMode(cfg.BgMode);
            DrawFloatingBarBackdrop(g, full, 0f, cfg, s, true);
            if (bgMode != "transparent" && op > 0.001f)
            {
                // 左侧专辑主色柔光，增强液态玻璃的通透层次（不遮挡文字）
                GraphicsState gs0 = g.Save();
                try
                {
                    g.SetClip(full, CombineMode.Intersect);
                    float gw = Math.Max(220f * s, W * 0.30f);
                    using (LinearGradientBrush glow = new LinearGradientBrush(new RectangleF(0, 0, gw, H),
                        A(Accent, (int)Math.Round((_lightText ? 36 : 18) * op)), A(Accent, 0), 0f))
                        g.FillRectangle(glow, 0, 0, gw, H);
                }
                finally { g.Restore(gs0); }
            }

            float pad = 16f * s;
            Font fTitle = _gdiCardTitle ?? _fTitle;
            Font fSub = _gdiCardAux ?? _fArtist;
            Font fMain = _gdiBarLyric ?? _fLyricMid;
            Font fAux = _gdiBarAux ?? _fAux;
            Font fClock = _gdiClock ?? _fClock;
            Font fSmall = _gdiSmall ?? _fTiny;

            // 左侧：封面 + 歌名/歌手
            float x = pad;
            float coverD = Math.Min(H - 14f * s, 34f * s);
            if (coverD < 18f * s) coverD = Math.Max(12f * s, H - 8f * s);
            if (cfg.ShowCover)
            {
                RectangleF cr = new RectangleF(x, (H - coverD) / 2f, coverD, coverD);
                if (has) DrawCover(g, cr, coverD * 0.28f, true);
                else DrawIdleMusicBadge(g, cr, 1f, s);
                if (has) AddHit("open", cr);
                x = cr.Right + 10f * s;
            }
            else
            {
                DrawFloatingBarEqIcon(g, new RectangleF(x + 2f * s, (H - 18f * s) / 2f, 20f * s, 18f * s), CardPlayed());
                x += 28f * s;
            }
            if (cfg.ShowInfo && has)
            {
                float infoW = Math.Min(210f * s, W * 0.18f);
                string title = string.IsNullOrEmpty(sn.Title) ? "未知歌曲" : sn.Title;
                string artist = string.IsNullOrEmpty(sn.Artist) ? (string.IsNullOrEmpty(sn.LyricsAppName) ? "正在播放" : sn.LyricsAppName) : sn.Artist;
                DrawGdiCardText(g, title, fTitle, CardStrong(), new RectangleF(x, 1.5f * s, infoW, 22f * s), StringAlignment.Near, s, _lightText ? 150 : 0, true);
                DrawGdiCardText(g, artist, fSub, CardSub(), new RectangleF(x, 23.5f * s, infoW, 19f * s), StringAlignment.Near, s, _lightText ? 90 : 0, true);
                AddHit("open", new RectangleF(x - 4f * s, 2f * s, infoW + 8f * s, H - 4f * s));
                x += infoW + 8f * s;
            }

            // 播放控制：上一首 / 播放暂停 / 下一首
            float ctrl = Math.Min(28f * s, H - 12f * s);
            float playD = Math.Min(30f * s, H - 10f * s);
            float gapC = 3f * s;
            float ctrlX = x + 2f * s;
            RectangleF prevR = new RectangleF(ctrlX, (H - ctrl) / 2f, ctrl, ctrl);
            RectangleF playR = new RectangleF(prevR.Right + gapC, (H - playD) / 2f, playD, playD);
            RectangleF nextR = new RectangleF(playR.Right + gapC, (H - ctrl) / 2f, ctrl, ctrl);
            Color cOff = _lightText ? Color.FromArgb(104, 226, 232, 240) : Color.FromArgb(95, 100, 116, 139);
            DrawHoverPillBg(g, prevR, "prev", -1f, s);
            DrawHoverPillBg(g, nextR, "next", -1f, s);
            DrawPrevIcon(g, prevR, has ? CardIcon(238) : cOff);
            bool playHover = _hoverKey == "play" || _pressedKey == "play";
            Color playBase = has ? CardPlayed() : cOff;
            int playAlpha = has ? (playHover ? 252 : 234) : 78;
            using (SolidBrush pb = new SolidBrush(A(playBase, playAlpha)))
                g.FillEllipse(pb, playR.X + 1.2f * s, playR.Y + 1.2f * s, playR.Width - 2.4f * s, playR.Height - 2.4f * s);
            using (Pen pr = new Pen(Color.FromArgb(has ? (playHover ? 130 : 78) : 36, 255, 255, 255), 1f))
                g.DrawEllipse(pr, playR.X + 1.4f * s, playR.Y + 1.4f * s, playR.Width - 2.8f * s, playR.Height - 2.8f * s);
            DrawPlayPause(g, playR, playing, Color.White, s);
            DrawNextIcon(g, nextR, has ? CardIcon(238) : cOff);
            if (has)
            {
                AddHit("prev", prevR); AddHit("play", playR); AddHit("next", nextR);
            }
            x = nextR.Right + 16f * s;
            using (Pen sepL = new Pen(_lightText ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(28, 15, 23, 42), 1f))
                g.DrawLine(sepL, x - 8f * s, H * 0.24f, x - 8f * s, H * 0.76f);

            // 右侧：菜单 / 内嵌 / 进度 / 时钟
            float right = W - pad;
            DateTime now = DateTime.Now;
            float clockW = Math.Max(96f * s, Math.Min(112f * s, W * 0.075f));
            DrawGdiCardText(g, now.ToString("HH:mm"), fClock, CardStrong(), new RectangleF(right - clockW, 2f * s, clockW, 24f * s), StringAlignment.Far, s, _lightText ? 150 : 0, false);
            DrawGdiCardText(g, now.ToString("M月d日 ddd"), fSmall, CardSub(), new RectangleF(right - Math.Max(clockW, 110f * s), 25f * s, Math.Max(clockW, 110f * s), 17f * s), StringAlignment.Far, s, _lightText ? 85 : 0, false);
            float clockLeft = right - clockW;
            float embedW = 54f * s, embedH = 26f * s;
            RectangleF embedR = new RectangleF(clockLeft - 12f * s - embedW, (H - embedH) / 2f, embedW, embedH);
            DrawPillButton(g, embedR, "内嵌", "embed", false, s);
            RectangleF menuR = new RectangleF(embedR.X - 8f * s - 28f * s, (H - 28f * s) / 2f, 28f * s, 28f * s);
            DrawHoverPillBg(g, menuR, "menu", -1f, s);
            DrawMenuDots(g, menuR, CardIcon(230));
            AddHit("menu", menuR);

            float progW = Math.Max(90f * s, Math.Min(180f * s, W * 0.085f));
            float progX = menuR.X - 12f * s - progW;
            if (has && progX > x + 80f * s)
            {
                RectangleF progR = new RectangleF(progX, 12f * s, progW, 8f * s);
                DrawProgressBar(g, progR, sn, s, false);
                long dur = sn.DurationMs > 0 ? sn.DurationMs : 0;
                if (dur > 0)
                {
                    bool seeking = _seekDrag && _seekPreviewMs >= 0;
                    long nowMs = seeking ? _seekPreviewMs : CurrentPositionMs();
                    string ts = FormatTime(nowMs) + " / " + FormatTime(dur);
                    DrawGdiCardText(g, ts, fSmall, CardSub(), new RectangleF(progX, 24f * s, progW, 16f * s), StringAlignment.Center, s, _lightText ? 85 : 0, true);
                }
            }
            float lyricRight = has ? progX - 14f * s : menuR.X - 16f * s;
            if (lyricRight - x < 90f * s) lyricRight = menuR.X - 12f * s;
            RectangleF lyricRect = new RectangleF(x, 0, Math.Max(40f, lyricRight - x), H);
            DrawWideLyrics(g, cfg, view, lyricRect, s, fMain, fAux);
        }

        // ───────────────────────── 模式 3：顶部/底部 Dock 栏 ─────────────────────────

        private void DrawDock(Graphics g, int W, int H, TaskbarLyricsConfig cfg, LyricView view)
        {
            // v18.69 重做：与悬浮歌词条/沉浸任务栏统一为深色烟熏液态玻璃 + GDI 提示字形 + 亮蓝/纯白逐字歌词，
            // 顶部/底部停靠均尊重歌词对齐、封面/信息/翻译/逐字等全部设置与不透明度。
            float s = _scale;
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            bool has = sn.HasSession;
            bool playing = has && sn.Playing;
            RectangleF full = new RectangleF(0, 0, W, H);
            bool top = cfg.DockPosition == "top";
            float op = GlassOpacityFactor(cfg);
            string bgMode = TaskbarLyricsConfig.NormalizeBgMode(cfg.BgMode);
            DrawFloatingBarBackdrop(g, full, 0f, cfg, s, true);
            if (bgMode != "transparent" && op > 0.001f)
            {
                GraphicsState gs0 = g.Save();
                try
                {
                    g.SetClip(full, CombineMode.Intersect);
                    float gw = Math.Max(220f * s, W * 0.28f);
                    using (LinearGradientBrush glow = new LinearGradientBrush(new RectangleF(0, 0, gw, H),
                        A(Accent, (int)Math.Round((_lightText ? 34 : 16) * op)), A(Accent, 0), 0f))
                        g.FillRectangle(glow, 0, 0, gw, H);
                }
                finally { g.Restore(gs0); }
                using (Pen edge = new Pen(Color.FromArgb((int)Math.Round(88 * op), Accent), 1f))
                    g.DrawLine(edge, 0, top ? H - 1f : 0.5f, W, top ? H - 1f : 0.5f);
            }

            float pad = 16f * s;
            Font fTitle = _gdiCardTitle ?? _fTitle;
            Font fSub = _gdiCardAux ?? _fArtist;
            Font fMain = _gdiBarLyric ?? _fLyricMid;
            Font fAux = _gdiBarAux ?? _fAux;
            Font fClock = _gdiClock ?? _fClock;
            Font fSmall = _gdiSmall ?? _fTiny;

            float x = pad;
            float coverD = Math.Min(H - 14f * s, 34f * s);
            if (coverD < 18f * s) coverD = Math.Max(12f * s, H - 8f * s);
            if (cfg.ShowCover)
            {
                RectangleF cr = new RectangleF(x, (H - coverD) / 2f, coverD, coverD);
                if (has) DrawCover(g, cr, coverD * 0.28f, true);
                else DrawIdleMusicBadge(g, cr, 1f, s);
                if (has) AddHit("open", cr);
                x = cr.Right + 10f * s;
            }
            else
            {
                DrawFloatingBarEqIcon(g, new RectangleF(x + 2f * s, (H - 18f * s) / 2f, 20f * s, 18f * s), CardPlayed());
                x += 28f * s;
            }
            if (cfg.ShowInfo && has)
            {
                float infoW = Math.Min(160f * s, W * 0.13f);
                string title = string.IsNullOrEmpty(sn.Title) ? "未知歌曲" : sn.Title;
                string artist = string.IsNullOrEmpty(sn.Artist) ? (string.IsNullOrEmpty(sn.LyricsAppName) ? "正在播放" : sn.LyricsAppName) : sn.Artist;
                DrawGdiCardText(g, title, fTitle, CardStrong(), new RectangleF(x, 1.5f * s, infoW, 22f * s), StringAlignment.Near, s, _lightText ? 150 : 0, true);
                DrawGdiCardText(g, artist, fSub, CardSub(), new RectangleF(x, 23.5f * s, infoW, 19f * s), StringAlignment.Near, s, _lightText ? 90 : 0, true);
                AddHit("open", new RectangleF(x - 4f * s, 2f * s, infoW + 8f * s, H - 4f * s));
                x += infoW + 8f * s;
            }

            // 控制按钮
            float ctrl = Math.Min(28f * s, H - 12f * s);
            float playD = Math.Min(30f * s, H - 10f * s);
            float gapC = 3f * s;
            float ctrlX = x + 2f * s;
            RectangleF prevR = new RectangleF(ctrlX, (H - ctrl) / 2f, ctrl, ctrl);
            RectangleF playR = new RectangleF(prevR.Right + gapC, (H - playD) / 2f, playD, playD);
            RectangleF nextR = new RectangleF(playR.Right + gapC, (H - ctrl) / 2f, ctrl, ctrl);
            Color cOff = _lightText ? Color.FromArgb(104, 226, 232, 240) : Color.FromArgb(95, 100, 116, 139);
            DrawHoverPillBg(g, prevR, "prev", -1f, s);
            DrawHoverPillBg(g, nextR, "next", -1f, s);
            DrawPrevIcon(g, prevR, has ? CardIcon(238) : cOff);
            bool playHover = _hoverKey == "play" || _pressedKey == "play";
            Color playBase = has ? CardPlayed() : cOff;
            int playAlpha = has ? (playHover ? 252 : 234) : 78;
            using (SolidBrush pb = new SolidBrush(A(playBase, playAlpha)))
                g.FillEllipse(pb, playR.X + 1.2f * s, playR.Y + 1.2f * s, playR.Width - 2.4f * s, playR.Height - 2.4f * s);
            using (Pen pr = new Pen(Color.FromArgb(has ? (playHover ? 130 : 78) : 36, 255, 255, 255), 1f))
                g.DrawEllipse(pr, playR.X + 1.4f * s, playR.Y + 1.4f * s, playR.Width - 2.8f * s, playR.Height - 2.8f * s);
            DrawPlayPause(g, playR, playing, Color.White, s);
            DrawNextIcon(g, nextR, has ? CardIcon(238) : cOff);
            if (has) { AddHit("prev", prevR); AddHit("play", playR); AddHit("next", nextR); }
            x = nextR.Right + 16f * s;
            using (Pen sepL = new Pen(_lightText ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(28, 15, 23, 42), 1f))
                g.DrawLine(sepL, x - 8f * s, H * 0.24f, x - 8f * s, H * 0.76f);

            // 右侧：时钟 / 内嵌 / 菜单 / 进度
            float right = W - pad;
            float clockW = 84f * s;
            DrawGdiCardText(g, DateTime.Now.ToString("HH:mm"), fClock, CardStrong(), new RectangleF(right - clockW, 0f, clockW, H), StringAlignment.Far, s, _lightText ? 150 : 0, false);
            float clockLeft = right - clockW;
            float embedW = 54f * s, embedH = 26f * s;
            RectangleF embedR = new RectangleF(clockLeft - 12f * s - embedW, (H - embedH) / 2f, embedW, embedH);
            DrawPillButton(g, embedR, "内嵌", "embed", false, s);
            RectangleF menuR = new RectangleF(embedR.X - 8f * s - 28f * s, (H - 28f * s) / 2f, 28f * s, 28f * s);
            DrawHoverPillBg(g, menuR, "menu", -1f, s);
            DrawMenuDots(g, menuR, CardIcon(230));
            AddHit("menu", menuR);

            float progW = Math.Max(90f * s, Math.Min(190f * s, W * 0.10f));
            float progX = menuR.X - 12f * s - progW;
            bool progShown = has && progX > x + 80f * s;
            if (progShown)
            {
                RectangleF progR = new RectangleF(progX, 12f * s, progW, 8f * s);
                DrawProgressBar(g, progR, sn, s, false);
                long dur = sn.DurationMs > 0 ? sn.DurationMs : 0;
                if (dur > 0)
                {
                    bool seeking = _seekDrag && _seekPreviewMs >= 0;
                    long nowMs = seeking ? _seekPreviewMs : CurrentPositionMs();
                    string ts = FormatTime(nowMs) + " / " + FormatTime(dur);
                    DrawGdiCardText(g, ts, fSmall, CardSub(), new RectangleF(progX, 24f * s, progW, 16f * s), StringAlignment.Center, s, _lightText ? 85 : 0, true);
                }
            }
            float lyricRight = progShown ? progX - 14f * s : menuR.X - 16f * s;
            if (lyricRight - x < 90f * s) lyricRight = menuR.X - 12f * s;
            RectangleF lyricRect = new RectangleF(x, 0, Math.Max(40f, lyricRight - x), H);
            DrawWideLyrics(g, cfg, view, lyricRect, s, fMain, fAux);
        }

        // ───────────────────────── 模式 4：悬浮歌词（三样式） ─────────────────────────

        private void DrawFloating(Graphics g, int W, int H, TaskbarLyricsConfig cfg, LyricView view)
        {
            string style = TaskbarLyricsConfig.NormalizeFloatStyle(cfg.FloatStyle);
            if (style == "bar") DrawFloatingBar(g, W, H, cfg, view);
            else if (style == "panel") DrawFloatingPanel(g, W, H, cfg, view);
            else DrawFloatingCapsule(g, W, H, cfg, view);
        }

        private StringAlignment AlignToSf(string align)
        {
            string a = TaskbarLyricsConfig.NormalizeAlign(align);
            if (a == "left") return StringAlignment.Near;
            if (a == "right") return StringAlignment.Far;
            return StringAlignment.Center;
        }

        /// <summary>
        /// v18.69：沉浸任务栏 / Dock / 胶囊共用的 GDI 清晰歌词块。
        /// 主歌词 17px 半粗逐字高亮（已唱亮蓝 #60AAFF、未唱纯白），辅助行 12px 按节拍滚动；尊重歌词对齐、显示翻译/下一句与逐字填充设置。
        /// </summary>
        private void DrawWideLyrics(Graphics g, TaskbarLyricsConfig cfg, LyricView view, RectangleF rect, float s, Font fMain, Font fAux)
        {
            if (rect.Width < 12f || rect.Height < 10f) return;
            if (cfg == null) cfg = new TaskbarLyricsConfig();
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            bool has = sn.HasSession;
            Font mainF = fMain ?? _fLyricMid;
            Font auxF = fAux ?? _fAux;
            StringAlignment al = AlignToSf(cfg.Align);
            int mainShadow = _lightText ? 150 : 0;
            if (!has)
            {
                string m1 = string.IsNullOrEmpty(view.StateText) ? "暂无播放" : view.StateText;
                string m2 = "打开音乐软件即可显示歌词";
                if (cfg.ShowAux)
                {
                    DrawGdiCardText(g, m1, mainF, CardStrong(), new RectangleF(rect.X, rect.Y + 1.5f * s, rect.Width, 23f * s), al, s, mainShadow, true);
                    DrawGdiCardText(g, m2, auxF, CardAux(), new RectangleF(rect.X, rect.Y + 24.5f * s, rect.Width, 17f * s), al, s, _lightText ? 90 : 0, true);
                }
                else
                {
                    DrawGdiCardText(g, m1 + " · " + m2, mainF, CardStrong(), rect, al, s, mainShadow, true);
                }
                return;
            }
            if (view.HasLine || view.IsIntro)
            {
                bool showAux = cfg.ShowAux && !string.IsNullOrEmpty(view.Aux);
                Color played = CardPlayed();
                Color playedEnd = Tint(played, Color.White, 0.24f);
                Color rest = _lightText ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(255, 15, 23, 42);
                Color auxCol = _lightText ? Color.FromArgb(226, 226, 232, 240) : Color.FromArgb(215, 51, 65, 85);
                bool shadow = _lightText;
                float scroll = cfg.SimulateChar ? view.ScrollProgress : 0f;
                if (showAux)
                {
                    float top = rect.Height <= 50f * s ? rect.Y + 1.5f * s : rect.Y + Math.Max(1.5f * s, (rect.Height - 40f * s) / 2f);
                    DrawGdiCardLyricFill(g, view.Text ?? "", mainF, new RectangleF(rect.X, top, rect.Width, 23f * s),
                        view.Progress, scroll, played, playedEnd, rest, al, s, shadow);
                    DrawGdiBarScrollingText(g, view.Aux ?? "", auxF, auxCol, new RectangleF(rect.X, top + 23f * s, rect.Width, 17f * s), al, s, shadow ? 95 : 0);
                }
                else
                {
                    DrawGdiCardLyricFill(g, view.Text ?? "", mainF, rect,
                        view.Progress, scroll, played, playedEnd, rest, al, s, shadow);
                }
            }
            else
            {
                string msg = view.StateText == "未找到匹配歌词" ? "未找到匹配歌词 · 右键重新匹配" : (view.StateText ?? "正在匹配歌词…");
                DrawGdiCardText(g, msg, auxF, CardSub(), rect, al, s, _lightText ? 110 : 0, true);
            }
        }

        private void DrawFloatingBar(Graphics g, int W, int H, TaskbarLyricsConfig cfg, LyricView view)
        {
            float s = _scale;
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            bool has = sn.HasSession;
            bool showCtrl = _mouseIn || _hoverKey.Length > 0 || _dragging || _pressedKey.Length > 0;
            Font fMain = _gdiBarLyric ?? _fLyricMid;
            Font fAux = _gdiBarAux ?? _fAux;
            float radius = H / 2f;

            // 透明/0% 不透明度时玻璃底完全不画，分层窗口透明像素会让鼠标逐像素穿透到任务栏，导致整条歌词条收不到悬停/点击；
            // 先铺一层 alpha=1 的不可见命中底，保证任何不透明度下整条胶囊都可悬停、点击、拖动。
            EnsureBarHitSurface(g, W, H, radius, cfg);
            // 整条深/浅色液态玻璃胶囊底（不只在悬停时出现）：默认深色烟熏玻璃 + 冷白/亮蓝字，自动适配明暗壁纸
            DrawFloatingBarBackdrop(g, new RectangleF(0, 0, W, H), radius, cfg, s, false);

            float padL = 10f * s, padR = 12f * s;
            float x = padL;
            float badge = Math.Min(H - 12f * s, 32f * s);
            if (badge < 18f * s) badge = Math.Max(12f * s, H - 8f * s);
            RectangleF br = new RectangleF(x, (H - badge) / 2f, badge, badge);
            if (cfg.ShowCover && has)
            {
                DrawCover(g, br, badge * 0.30f, true);
                AddHit("open", br);
                x = br.Right + 10f * s;
            }
            else
            {
                DrawFloatingBarEqIcon(g, new RectangleF(x + 2f * s, (H - 16f * s) / 2f, 18f * s, 16f * s), CardPlayed());
                x += 24f * s;
            }

            // 歌词占满胶囊剩余宽度；悬停时右侧控件浮层覆盖显示（不挤压文字、不抖动）
            float lyricR = W - padR;
            float lyricW = Math.Max(20f, lyricR - x);
            StringAlignment al = AlignToSf(cfg.Align);

            if (!has)
            {
                string m1 = string.IsNullOrEmpty(view.StateText) ? "暂无播放" : view.StateText;
                string m2 = "打开音乐软件即可显示歌词";
                if (cfg.ShowAux)
                {
                    DrawGdiCardText(g, m1, fMain, CardStrong(), new RectangleF(x, 1.5f * s, lyricW, 23f * s), al, s, _lightText ? 150 : 0, true);
                    DrawGdiCardText(g, m2, fAux, CardAux(), new RectangleF(x, 24.5f * s, lyricW, 16.5f * s), al, s, _lightText ? 90 : 0, true);
                }
                else
                {
                    DrawGdiCardText(g, m1 + " · " + m2, fMain, CardStrong(), new RectangleF(x, 0, lyricW, H), al, s, _lightText ? 150 : 0, true);
                }
            }
            else if (view.HasLine || view.IsIntro)
            {
                bool showAux = cfg.ShowAux && !string.IsNullOrEmpty(view.Aux);
                Color played = CardPlayed();
                Color playedEnd = Tint(played, Color.White, 0.24f);
                Color rest = _lightText ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(255, 15, 23, 42);
                Color auxCol = _lightText ? Color.FromArgb(226, 226, 232, 240) : Color.FromArgb(215, 51, 65, 85);
                bool shadow = _lightText;
                if (showAux)
                {
                    DrawGdiCardLyricFill(g, view.Text ?? "", fMain, new RectangleF(x, 1.5f * s, lyricW, 23f * s),
                        view.Progress, view.ScrollProgress, played, playedEnd, rest, al, s, shadow);
                    DrawGdiBarScrollingText(g, view.Aux ?? "", fAux, auxCol, new RectangleF(x, 24.5f * s, lyricW, 16.5f * s), al, s, shadow ? 95 : 0);
                }
                else
                {
                    DrawGdiCardLyricFill(g, view.Text ?? "", fMain, new RectangleF(x, 0, lyricW, H),
                        view.Progress, view.ScrollProgress, played, playedEnd, rest, al, s, shadow);
                }
            }
            else
            {
                string msg = view.StateText == "未找到匹配歌词" ? "未找到匹配歌词 · 右键重新匹配" : (view.StateText ?? "正在匹配歌词…");
                DrawGdiCardText(g, msg, fMain, CardSub(), new RectangleF(x, 0, lyricW, H), al, s, _lightText ? 110 : 0, true);
            }

            if (showCtrl && has)
            {
                float ctrl = 24f * s, gap = 2f * s;
                float cy = (H - ctrl) / 2f;
                float bx = W - padR - (ctrl * 3f + gap * 2f);
                // 悬停控件区加一小段同色系玻璃遮罩，避免预览图标叠在歌词文字上显乱
                RectangleF scrimR = new RectangleF(bx - 10f * s, 2f * s, W - bx + 10f * s - 3f * s, H - 4f * s);
                Color sc1 = _lightText ? Color.FromArgb(0, 18, 25, 40) : Color.FromArgb(0, 255, 255, 255);
                Color sc2 = _lightText ? Color.FromArgb(238, 18, 25, 40) : Color.FromArgb(242, 255, 255, 255);
                using (GraphicsPath sp = GlassUi.Round(scrimR, scrimR.Height / 2f))
                using (LinearGradientBrush sb = new LinearGradientBrush(new PointF(scrimR.Left, scrimR.Top), new PointF(scrimR.Left + scrimR.Width, scrimR.Top), sc1, sc2))
                    g.FillPath(sb, sp);
                RectangleF prevR = new RectangleF(bx, cy, ctrl, ctrl);
                RectangleF playR = new RectangleF(bx + ctrl + gap, cy, ctrl, ctrl);
                RectangleF nextR = new RectangleF(bx + (ctrl + gap) * 2f, cy, ctrl, ctrl);
                Color cc = CardIcon(238);
                DrawPrevIcon(g, prevR, cc);
                using (SolidBrush pb = new SolidBrush(A(CardPlayed(), 238))) g.FillEllipse(pb, playR.X + 1f * s, playR.Y + 1f * s, playR.Width - 2f * s, playR.Height - 2f * s);
                DrawPlayPause(g, playR, sn.Playing, Color.White, s);
                DrawNextIcon(g, nextR, cc);
                AddHit("prev", prevR); AddHit("play", playR); AddHit("next", nextR);
            }

            // v18.72：底缘细线改为歌曲播放进度条（轨道 + 已播放进度），不再表示歌词句内进度；拖拽进度条时同步预览
            if (has && sn.DurationMs > 0)
            {
                long durMs = sn.DurationMs;
                long nowMs = (_seekDrag && _seekPreviewMs >= 0) ? _seekPreviewMs : CurrentPositionMs();
                if (nowMs < 0) nowMs = 0;
                if (nowMs > durMs) nowMs = durMs;
                float pp = (float)((double)nowMs / durMs);
                float trackH = 2.0f * s;
                float trackX = x;
                float trackW = Math.Max(20f * s, W - padR - trackX);
                float trackY = H - 3.9f * s;
                using (GraphicsPath tp = GlassUi.Round(new RectangleF(trackX, trackY, trackW, trackH), trackH / 2f))
                using (SolidBrush tb = new SolidBrush(_lightText ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(46, 15, 23, 42)))
                    g.FillPath(tb, tp);
                if (pp > 0.001f)
                {
                    float pw = Math.Max(trackH, trackW * pp);
                    Color pc = CardPlayed();
                    Color pc2 = Tint(pc, Color.White, 0.26f);
                    using (GraphicsPath fp = GlassUi.Round(new RectangleF(trackX, trackY, pw, trackH), trackH / 2f))
                    using (LinearGradientBrush pb = new LinearGradientBrush(new RectangleF(trackX, trackY, Math.Max(trackH * 2f, pw), trackH), pc, pc2, 0f))
                        g.FillPath(pb, fp);
                }
            }
        }

        /// <summary>悬浮歌词条底：深/浅烟熏液态玻璃胶囊，受 BgMode / BgOpacity / TextMode 控制。</summary>
        /// <summary>背景完全透明（BgMode=transparent 或 BgOpacity=0）时，铺一层视觉不可见的圆角命中底，防止鼠标穿透到任务栏。</summary>
        private void EnsureBarHitSurface(Graphics g, int W, int H, float radius, TaskbarLyricsConfig cfg)
        {
            if (g == null || W <= 0 || H <= 0) return;
            string bg = TaskbarLyricsConfig.NormalizeBgMode(cfg != null ? cfg.BgMode : "glass");
            if (bg == "transparent" || GlassOpacityFactor(cfg) <= 0.001f)
            {
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(0, 0, W, H), radius))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(2, 0, 0, 0)))
                    g.FillPath(hb, hp);
            }
        }

        private void DrawFloatingBarBackdrop(Graphics g, RectangleF r, float radius, TaskbarLyricsConfig cfg, float s, bool opaqueBase)
        {
            string bg = TaskbarLyricsConfig.NormalizeBgMode(cfg != null ? cfg.BgMode : "glass");
            if (bg == "transparent") return;
            if (bg == "custom")
            {
                DrawCardBackdrop(g, r, radius, 210, cfg);
                if (opaqueBase)
                {
                    // 全宽沉浸/Dock 栏覆盖在系统任务栏之上：自定义底色也必须压住下方任务栏图标，避免图标透出干扰文字
                    int ca = Math.Max(0, Math.Min(255, (int)Math.Round(Math.Max(0, Math.Min(100, cfg != null ? cfg.BgOpacity : 100)) / 100.0 * 255.0)));
                    if (ca > 0 && ca < 245)
                    {
                        Color cc = ParseHexRgb(cfg != null ? cfg.BgHex : "#FFFFFF", Color.White);
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(245, cc.R, cc.G, cc.B)))
                        {
                            if (radius < 0.5f) g.FillRectangle(sb, r);
                            else using (GraphicsPath cp = GlassUi.Round(r, radius)) g.FillPath(sb, cp);
                        }
                    }
                }
                return;
            }
            float op = GlassOpacityFactor(cfg);
            if (op <= 0.001f) return;
            bool dark = _lightText;
            int aTop, aMid, aBot;
            if (opaqueBase)
            {
                // v18.69：整条任务栏/停靠栏是覆盖在系统任务栏上的全宽顶栏，必须使用高实度烟熏玻璃遮住下方图标，
                // 否则系统任务栏图标会从半透明底板后透出，与歌词/控件重叠。BgOpacity 仍影响玻璃高光与通透层次。
                int baseA = 255;
                aTop = baseA; aMid = baseA; aBot = baseA;
            }
            else
            {
                // v18.72：悬浮歌词条/胶囊的底板不透明度严格按设置里的「背景不透明度」线性映射（78% = 约 199/255），
            // 不再做高实度压缩，也不额外抬底，确保设置值与实际观感一致；0%=全透、100%=完全不透。
                float eff = Math.Max(0f, Math.Min(1f, op));
                int baseA = Math.Min(255, (int)Math.Round(255f * eff));
                aTop = baseA;
                aMid = baseA;
                aBot = baseA;
            }
            Color top = dark ? Color.FromArgb(aTop, 34, 43, 63) : Color.FromArgb(aTop, 255, 255, 255);
            Color mid = dark ? Color.FromArgb(aMid, 20, 27, 43) : Color.FromArgb(aMid, 250, 252, 255);
            Color bot = dark ? Tint(Color.FromArgb(aBot, 13, 19, 33), Accent, 0.16f) : Tint(Color.FromArgb(aBot, 246, 249, 255), Accent, 0.10f);
            if (aTop < 2 && aMid < 2 && aBot < 2) return;
            using (GraphicsPath p = GlassUi.Round(r, radius))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(new PointF(r.Left, r.Top), new PointF(r.Left, r.Bottom), top, bot))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Colors = new Color[] { top, mid, bot };
                    cb.Positions = new float[] { 0f, 0.56f, 1f };
                    b.InterpolationColors = cb;
                    g.FillPath(b, p);
                }
            }
            float k = Math.Min(1f, op * 1.25f);
            // 顶部镜面高光 + 内侧细亮边 + 底部柔和暗边，形成苹果液态玻璃的薄边层次
            using (GraphicsPath hl = GlassUi.Round(new RectangleF(r.X + r.Height * 0.18f, r.Y + 1.4f * s, r.Width - r.Height * 0.36f, 1.35f * s), 0.68f * s))
            using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)Math.Round((dark ? 105 : 190) * k), 255, 255, 255)))
                g.FillPath(hb, hl);
            if (radius < 0.5f)
            {
                // 全宽沉浸/Dock 栏：只画上下细边线，屏幕两侧不画竖框，观感更干净
                using (Pen tp = new Pen(Color.FromArgb((int)Math.Round((dark ? 78 : 175) * k), 255, 255, 255), 1.05f))
                    g.DrawLine(tp, r.Left, r.Top + 1.05f, r.Right, r.Top + 1.05f);
                using (Pen bp = new Pen(Color.FromArgb((int)Math.Round((dark ? 78 : 42) * k), dark ? 0 : 15, dark ? 0 : 23, dark ? 0 : 42), 1f))
                    g.DrawLine(bp, r.Left, r.Bottom - 0.55f, r.Right, r.Bottom - 0.55f);
            }
            else
            {
                using (GraphicsPath rim = GlassUi.Round(new RectangleF(r.X + 1.1f, r.Y + 1.1f, r.Width - 2.2f, r.Height - 2.2f), Math.Max(2f, radius - 1.1f)))
                using (Pen pen = new Pen(Color.FromArgb((int)Math.Round((dark ? 78 : 175) * k), 255, 255, 255), 1.05f))
                    g.DrawPath(pen, rim);
                using (GraphicsPath rim2 = GlassUi.Round(new RectangleF(r.X + 1.2f, r.Y + 0.8f, r.Width - 2.4f, r.Height - 1.6f), Math.Max(2f, radius - 1.0f)))
                using (Pen pen2 = new Pen(Color.FromArgb((int)Math.Round((dark ? 60 : 36) * k), dark ? 0 : 15, dark ? 0 : 23, dark ? 0 : 42), 1f))
                    g.DrawPath(pen2, rim2);
            }
        }

        /// <summary>无封面时左侧的三条小均衡器装饰（亮蓝渐变，静默也清晰）。</summary>
        private void DrawFloatingBarEqIcon(Graphics g, RectangleF r, Color c)
        {
            float barW = Math.Max(2f, r.Width * 0.18f);
            float gap = Math.Max(1f, (r.Width - barW * 3f) / 2f);
            float[] hs = new float[] { 0.46f, 0.94f, 0.66f };
            int[] als = new int[] { 205, 255, 225 };
            for (int i = 0; i < 3; i++)
            {
                float h = r.Height * hs[i];
                RectangleF b = new RectangleF(r.X + i * (barW + gap), r.Y + (r.Height - h) / 2f, barW, h);
                using (GraphicsPath p = GlassUi.Round(b, barW / 2f))
                using (SolidBrush br = new SolidBrush(A(c, als[i])))
                    g.FillPath(br, p);
            }
        }

        /// <summary>悬浮歌词条辅助行：GDI 提示字形，短句按对齐方式排，超长按节拍单向滚动不截断。</summary>
        private void DrawGdiBarScrollingText(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align, float s, int shadowAlpha)
        {
            if (string.IsNullOrEmpty(text) || font == null || color.A <= 0) return;
            Bitmap mask = GetGdiTextMask(text, font);
            if (mask == null) return;
            float w = mask.Width - 3f;
            if (w <= rect.Width + 0.5f)
            {
                DrawGdiCardText(g, text, font, color, rect, align, s, shadowAlpha, false);
                return;
            }
            float shift = MarqueeShift(w - rect.Width, s);
            _marqueeActive = true;
            _marqueeOffset = shift;
            float h = mask.Height - 3f;
            int ix = (int)Math.Round(rect.X - shift);
            int iy = (int)Math.Round(rect.Y + (rect.Height - h) / 2f);
            int off = Math.Max(1, (int)Math.Round(s));
            GraphicsState outer = g.Save();
            try
            {
                g.SetClip(new Rectangle((int)Math.Round(rect.X), (int)Math.Round(rect.Y) - 2, (int)Math.Ceiling(rect.Width), (int)Math.Ceiling(rect.Height) + 4), CombineMode.Intersect);
                if (shadowAlpha > 0)
                {
                    int sa = shadowAlpha * color.A / 255;
                    Bitmap sh = GetGdiColoredText(text, font, Color.Black, Color.Black, sa);
                    if (sh != null) g.DrawImageUnscaled(sh, ix - 1 + off, iy - 1 + off);
                }
                Bitmap col = GetGdiColoredText(text, font, color, color, color.A);
                if (col != null) g.DrawImageUnscaled(col, ix - 1, iy - 1);
            }
            finally { g.Restore(outer); }
        }

        private void DrawFloatingCapsule(Graphics g, int W, int H, TaskbarLyricsConfig cfg, LyricView view)
        {
            // v18.69 重做：与透明歌词条统一为深色烟熏液态玻璃胶囊 + GDI 提示字形，支持对齐/逐字/翻译/封面/歌曲信息与全部外观设置
            float s = _scale;
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            bool has = sn.HasSession;
            bool playing = has && sn.Playing;
            RectangleF full = new RectangleF(0, 0, W, H);
            float radius = H / 2f;
            EnsureBarHitSurface(g, W, H, radius, cfg);
            DrawFloatingBarBackdrop(g, full, radius, cfg, s, false);

            float padL = 16f * s, padR = 16f * s;
            float axisY = H / 2f;
            float x = padL;
            float coverD = Math.Min(H - 24f * s, 48f * s);
            if (coverD < 22f * s) coverD = Math.Max(16f * s, H - 16f * s);
            if (cfg.ShowCover)
            {
                RectangleF cr = new RectangleF(x, (H - coverD) / 2f, coverD, coverD);
                if (has) DrawCover(g, cr, coverD * 0.30f, true);
                else DrawIdleMusicBadge(g, cr, 1f, s);
                if (has) AddHit("open", cr);
                x = cr.Right + 12f * s;
            }
            else
            {
                DrawFloatingBarEqIcon(g, new RectangleF(x + 2f * s, (H - 20f * s) / 2f, 22f * s, 20f * s), CardPlayed());
                x += 32f * s;
            }

            // 右侧播控胶囊按钮（保持与悬浮条/其他模式一致的圆形按钮质感）
            float ctrl = Math.Min(28f * s, H - 24f * s);
            float playD = Math.Min(32f * s, H - 24f * s);
            float gapC = 4f * s;
            float totalC = ctrl * 2f + playD + gapC * 2f;
            float bx = W - padR - totalC;
            RectangleF prevR = new RectangleF(bx, axisY - ctrl / 2f, ctrl, ctrl);
            RectangleF playR = new RectangleF(prevR.Right + gapC, axisY - playD / 2f, playD, playD);
            RectangleF nextR = new RectangleF(playR.Right + gapC, axisY - ctrl / 2f, ctrl, ctrl);
            if (has)
            {
                Color cc = CardIcon(238);
                DrawHoverPillBg(g, prevR, "prev", -1f, s);
                DrawHoverPillBg(g, nextR, "next", -1f, s);
                DrawPrevIcon(g, prevR, cc);
                bool playHover = _hoverKey == "play" || _pressedKey == "play";
                using (SolidBrush pb = new SolidBrush(A(CardPlayed(), playHover ? 255 : 236)))
                    g.FillEllipse(pb, playR.X + 1.2f * s, playR.Y + 1.2f * s, playR.Width - 2.4f * s, playR.Height - 2.4f * s);
                using (Pen pr = new Pen(Color.FromArgb(playHover ? 130 : 78, 255, 255, 255), 1f))
                    g.DrawEllipse(pr, playR.X + 1.4f * s, playR.Y + 1.4f * s, playR.Width - 2.8f * s, playR.Height - 2.8f * s);
                DrawPlayPause(g, playR, playing, Color.White, s);
                DrawNextIcon(g, nextR, cc);
                AddHit("prev", prevR); AddHit("play", playR); AddHit("next", nextR);
            }
            float lyricRight = has ? bx - 14f * s : W - padR;

            // 歌曲信息区（与歌词区用细竖线分隔）
            if (cfg.ShowInfo && has)
            {
                float infoW = Math.Min(128f * s, W * 0.21f);
                Font fTitle = _gdiCardTitle ?? _fTitle;
                Font fSub = _gdiCardAux ?? _fArtist;
                string title = string.IsNullOrEmpty(sn.Title) ? "未知歌曲" : sn.Title;
                string artist = string.IsNullOrEmpty(sn.Artist) ? "正在播放" : sn.Artist;
                DrawGdiCardText(g, title, fTitle, CardStrong(), new RectangleF(x, H * 0.17f, infoW, 23f * s), StringAlignment.Near, s, _lightText ? 150 : 0, true);
                DrawGdiCardText(g, artist, fSub, CardSub(), new RectangleF(x, H * 0.49f, infoW, 20f * s), StringAlignment.Near, s, _lightText ? 90 : 0, true);
                AddHit("open", new RectangleF(x - 4f * s, H * 0.12f, infoW + 8f * s, H * 0.76f));
                x += infoW + 10f * s;
                using (Pen sep = new Pen(_lightText ? Color.FromArgb(48, 255, 255, 255) : Color.FromArgb(40, 71, 85, 105), 1f))
                    g.DrawLine(sep, x, H * 0.25f, x, H * 0.75f);
                x += 12f * s;
            }

            RectangleF lr = new RectangleF(x, 0, Math.Max(40f, lyricRight - x), H);
            Font fMain = _gdiBarLyric ?? _fLyricMid;
            Font fAux = _gdiBarAux ?? _fAux;
            DrawWideLyrics(g, cfg, view, lr, s, fMain, fAux);

            // 歌词进度细线：贴近胶囊底部内侧，与逐字高亮同色
            if (has && cfg.Effects && (view.HasLine || view.IsIntro) && cfg.SimulateChar)
            {
                float p = Math.Max(0f, Math.Min(1f, view.Progress));
                if (p > 0.001f)
                {
                    float lineW = Math.Max(24f * s, Math.Min(lr.Width - 8f * s, 460f * s));
                    StringAlignment al = AlignToSf(cfg.Align);
                    float lx = lr.X;
                    if (al == StringAlignment.Center) lx = lr.X + (lr.Width - lineW) / 2f;
                    else if (al == StringAlignment.Far) lx = lr.Right - lineW;
                    if (lx < lr.X) lx = lr.X;
                    float ly = H - 7.2f * s;
                    using (GraphicsPath lp = GlassUi.Round(new RectangleF(lx, ly, Math.Max(2f * s, lineW * p), 2f * s), 1f * s))
                    using (SolidBrush lb = new SolidBrush(A(CardPlayed(), _lightText ? 205 : 185)))
                        g.FillPath(lb, lp);
                }
            }
        }

        /// <summary>v18.55：空态稳定展开的静态整帧缓存（玻璃底+文案+控件+底栏），只在配置/悬停/配色变化时重绘一次。</summary>
        private Bitmap GetIslandIdleStaticLayer(int W, int H, float radius, float s, TaskbarLyricsConfig cfg, LyricView view, TaskbarMediaSnapshot sn, bool has)
        {
            System.Text.StringBuilder kb = new System.Text.StringBuilder(192);
            kb.Append(W).Append('x').Append(H).Append('|').Append((int)Math.Round(radius * 10f)).Append('|').Append((int)_scale)
                .Append('|').Append(GlassUi.Current.Key).Append('|').Append(Accent.ToArgb()).Append('|').Append(_lightText ? '1' : '0').Append('|')
                .Append(_hoverKey ?? "").Append('|').Append(_pressedKey ?? "").Append('|');
            if (cfg != null)
            {
                kb.Append(cfg.ShowCover ? '1' : '0').Append(cfg.ShowInfo ? '1' : '0')
                    .Append(cfg.ColorMode ?? "").Append('|').Append(cfg.ColorHex ?? "").Append('|')
                    .Append(cfg.BgMode ?? "").Append('|').Append(cfg.BgHex ?? "").Append('|').Append(cfg.BgOpacity).Append('|')
                    .Append(cfg.TextMode ?? "").Append('|').Append(cfg.Align ?? "").Append('|').Append(cfg.IslandCollapse ?? "");
            }
            string key = kb.ToString();
            if (_islandIdleStaticBmp != null && _islandIdleStaticKey == key && _islandIdleStaticBmp.Width == W && _islandIdleStaticBmp.Height == H)
                return _islandIdleStaticBmp;
            if (_islandIdleStaticBmp != null) { try { _islandIdleStaticBmp.Dispose(); } catch { } _islandIdleStaticBmp = null; _islandIdleStaticKey = ""; }
            bool prevPass = _islandStaticPass;
            try
            {
                Bitmap bmp = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
                using (Graphics bg = Graphics.FromImage(bmp))
                {
                    bg.SmoothingMode = SmoothingMode.AntiAlias;
                    bg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    bg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    bg.CompositingQuality = CompositingQuality.HighQuality;
                    bg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    bg.Clear(Color.Transparent);
                    DrawIslandBackdrop(bg, new RectangleF(0, 0, W, H), radius, cfg, false, false, s);
                    GraphicsState st = bg.Save();
                    try
                    {
                        using (GraphicsPath cp = GlassUi.Round(new RectangleF(0, 0, W, H), radius)) bg.SetClip(cp, CombineMode.Intersect);
                        _hitDx = 0f; _hitDy = 0f;
                        _islandStaticPass = true;
                        DrawIslandExpandedBody(bg, W, H, cfg, view, sn, has, false, 1f);
                    }
                    finally { _islandStaticPass = false; _hitDx = 0f; _hitDy = 0f; bg.Restore(st); }
                }
                _islandIdleStaticBmp = bmp;
                _islandIdleStaticKey = key;
                return bmp;
            }
            catch
            {
                _islandStaticPass = prevPass;
                return null;
            }
        }

        /// <summary>v18.55：空态动画叠加层——只绘制呼吸声波与「等待播放」呼吸圆点。</summary>
        // v18.60：空态动画叠加层——紧凑版布局（面板 520×320）
        private void DrawIslandIdleOverlay(Graphics g, int W, int H, float s, float phase)
        {
            float pad = 20f * s;
            float headerCy = 44f * s;
            float waitD = 28f * s, waitPillW = 98f * s;
            RectangleF waitR = new RectangleF(W - pad - waitPillW, headerCy - waitD / 2f, waitPillW, waitD);
            DrawIslandWaitingDot(g, waitR, s, phase);
            float lyrTop = 112f * s;
            float lyrBottom = H - 48f * s;
            float lyrH = Math.Max(50f * s, lyrBottom - lyrTop);
            float lyrW = W - pad * 2f;
            DrawIslandIdleWave(g, new RectangleF(pad, lyrTop, lyrW, lyrH), s, phase);
        }

        /// <summary>v18.60：底栏两个收起形态切换热区（与 DrawIslandFooter 几何保持一致）。</summary>
        private void AddIslandFooterHits(Graphics g, int W, int H, TaskbarLyricsConfig cfg, float s)
        {
            if (cfg == null) return;
            float pad = 20f * s;
            string label = "收起至";
            float lw = MeasureGdiWidth(label, IslandGdiFont(_fIslandTime));
            float chipH = 26f * s, chipW = 86f * s, trackPad = 3f * s, gap = 4f * s;
            float trackW = chipW * 2f + gap + trackPad * 2f;
            float totalW = lw + 9f * s + trackW;
            float x0 = (W - totalW) / 2f;
            float cy = H - 22f * s;
            float trackX = x0 + lw + 9f * s;
            string[] keys = new string[] { "collapse:taskbar", "collapse:ball" };
            for (int i = 0; i < 2; i++)
            {
                RectangleF chip = new RectangleF(trackX + trackPad + i * (chipW + gap), cy - chipH / 2f, chipW, chipH);
                AddHit(keys[i], chip);
            }
        }

        /// <summary>v18.55：构建/复用展开面板整帧缓存（520×320 内容层），仅在内容或尺寸变化时重绘。</summary>
        private Bitmap GetIslandTransitionLayer(int EW, int EH, TaskbarLyricsConfig cfg, LyricView view, TaskbarMediaSnapshot sn, bool has)
        {
            System.Text.StringBuilder kb = new System.Text.StringBuilder(256);
            kb.Append(EW).Append('x').Append(EH).Append('|').Append((int)_scale).Append('|').Append(GlassUi.Current.Key).Append('|')
                .Append(Accent.ToArgb()).Append('|').Append(_lightText ? '1' : '0').Append('|');
            if (cfg != null)
            {
                kb.Append(cfg.ShowCover ? '1' : '0').Append(cfg.ShowInfo ? '1' : '0').Append(cfg.ShowAux ? '1' : '0')
                    .Append(cfg.Effects ? '1' : '0').Append(cfg.SimulateChar ? '1' : '0')
                    .Append(cfg.ColorMode ?? "").Append('|').Append(cfg.ColorHex ?? "").Append('|')
                    .Append(cfg.BgMode ?? "").Append('|').Append(cfg.BgHex ?? "").Append('|').Append(cfg.BgOpacity).Append('|')
                    .Append(cfg.TextMode ?? "").Append('|').Append(cfg.Align ?? "").Append('|').Append(cfg.IslandCollapse ?? "");
            }
            kb.Append('|').Append(has ? '1' : '0').Append('|');
            if (sn != null)
                kb.Append(sn.HasSession ? '1' : '0').Append(sn.Playing ? '1' : '0').Append('|')
                    .Append(sn.Title ?? "").Append('|').Append(sn.Artist ?? "").Append('|').Append(sn.DurationMs).Append('|');
            if (view != null)
                kb.Append(view.HasDoc ? '1' : '0').Append(view.HasLine ? '1' : '0').Append('|').Append(view.Index).Append('|')
                    .Append(view.Text ?? "").Append('|').Append(view.Aux ?? "").Append('|').Append(view.StateText ?? "").Append('|');
            kb.Append(_loadedCoverPath ?? "").Append('|').Append(_lyricsState != null ? _lyricsState.TrackKey : "");
            string key = kb.ToString();
            if (_islandTransBmp != null && _islandTransKey == key && _islandTransBmp.Width == EW && _islandTransBmp.Height == EH)
                return _islandTransBmp;
            if (_islandTransBmp != null) { try { _islandTransBmp.Dispose(); } catch { } _islandTransBmp = null; _islandTransKey = ""; }
            try
            {
                Bitmap bmp = new Bitmap(EW, EH, PixelFormat.Format32bppPArgb);
                using (Graphics lg = Graphics.FromImage(bmp))
                {
                    lg.SmoothingMode = SmoothingMode.AntiAlias;
                    lg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    lg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    lg.CompositingQuality = CompositingQuality.HighQuality;
                    lg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    lg.Clear(Color.Transparent);
                    _hitDx = 0f; _hitDy = 0f;
                    DrawIslandExpandedBody(lg, EW, EH, cfg, view, sn, has, false, _islandT);
                }
                _islandTransBmp = bmp;
                _islandTransKey = key;
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private void DrawFloatingPanel(Graphics g, int W, int H, TaskbarLyricsConfig cfg, LyricView view)
        {
            // v18.52：悬浮歌词面板 → 灵动岛。收起时是任务栏上方的小胶囊（封面随播放旋转），
            // 点击后像苹果 Dynamic Island 一样弹簧展开为大卡片；点击别处或鼠标移开自动平滑收回。
            float s = _scale;
            TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
            bool has = sn.HasSession;
            float t = _islandT;
            if (t < 0f) t = 0f;
            if (t > 1.025f) t = 1.025f;
            float tVis = Math.Min(1f, t);
            float smooth = Smooth01(tVis);
            // v18.60：圆角随形态收紧——任务栏内状态卡半径 12（参考 Windows 任务栏媒体卡片），展开面板半径 30
            string collapseMode = TaskbarLyricsConfig.NormalizeIslandCollapse(cfg != null ? cfg.IslandCollapse : "taskbar");
            bool ballMode = collapseMode == "ball";
            float collapseRadius = ballMode ? Math.Min(IslandBallSize * s, Math.Min(W, H)) / 2f : 12f * s;
            float radius = collapseRadius + (30f * s - collapseRadius) * smooth;
            float maxR = Math.Min(W, H) / 2f;
            if (radius > maxR) radius = maxR;
            RectangleF full = new RectangleF(0, 0, W, H);
            bool collapsed = tVis < 0.02f;
            bool hoverPill = collapsed && _islandTarget < 0.5f && (_hoverKey.Length > 0 || _mouseIn);
            // v18.55：空态稳定展开时走「静态整帧缓存 + 轻量动画叠加」路径，CPU 占用从每帧重绘整张面板降到只画声波/呼吸点
            bool idleStable = !has && !ballMode && tVis >= 0.985f && Math.Abs(_islandTarget - 1f) < 0.01f;
            if (idleStable)
            {
                Bitmap staticBmp = GetIslandIdleStaticLayer(W, H, radius, s, cfg, view, sn, has);
                if (staticBmp != null)
                {
                    g.DrawImageUnscaled(staticBmp, 0, 0);
                    DrawIslandIdleOverlay(g, W, H, s, _islandIdlePhase);
                    AddIslandFooterHits(g, W, H, cfg, s);
                    return;
                }
            }
            float backdropFade = 1f;
            if (ballMode)
            {
                // 收起为悬浮球时去掉最外层玻璃底托，只保留圆形播放进度环与封面；展开/收起过渡中再把底板淡入/淡出
                float aBallForBackdrop = 1f - Smooth01((tVis - 0.02f) / 0.22f);
                backdropFade = 1f - aBallForBackdrop;
            }
            if (backdropFade > 0.002f) DrawIslandBackdrop(g, full, radius, cfg, collapsed, hoverPill, s, backdropFade);

            GraphicsState outer = g.Save();
            try
            {
                using (GraphicsPath cp = GlassUi.Round(full, radius)) g.SetClip(cp, CombineMode.Intersect);

                if (ballMode)
                {
                    // 1b) 收起为悬浮球：静止时是圆形旋转封面+进度环；展开/收起过渡中快速淡出
                    float aBall = 1f - Smooth01((tVis - 0.02f) / 0.22f);
                    if (aBall > 0.015f)
                    {
                        float bd = Math.Min(W, H);
                        float wantD = IslandBallSize * s;
                        if (bd > wantD) bd = wantD;
                        RectangleF br = new RectangleF((W - bd) / 2f, (H - bd) / 2f, bd, bd);
                        bool ballInteractive = collapsed && _islandTarget < 0.5f;
                        DrawIslandBall(g, br, cfg, view, sn, has, aBall, s, ballInteractive, hoverPill);
                    }
                }
                else
                {
                    // 1) 收起胶囊内容：始终锚定在窗口底部中央，展开瞬间快速淡出（减少空窗期，衔接更顺）
                    float aPill = 1f - Smooth01((tVis - 0.015f) / 0.20f);
                    if (aPill > 0.015f)
                    {
                        float cw = IslandPillW * s, ch = IslandPillH * s;
                        if (cw > W) cw = W;
                        if (ch > H) ch = H;
                        RectangleF pr = new RectangleF((W - cw) / 2f, H - ch, cw, ch);
                        bool pillInteractive = collapsed && _islandTarget < 0.5f;
                        DrawIslandPillContent(g, pr, cfg, view, aPill, sn, has, s, pillInteractive);
                    }
                }

                // 2) 展开面板内容：固定在 520×320 设计坐标内，随窗口展开被裁切显示，并轻微淡入
                // v18.55：过渡期复用缓存的整帧图层，只做轻量缩放+淡入+上浮，逐帧不再重绘整张复杂面板，动画更跟手
                if (tVis > 0.025f)
                {
                    int EW = (int)Math.Round(IslandExpandedW * s);
                    int EH = (int)Math.Round(IslandExpandedH * s);
                    if (EW < 120) EW = 120;
                    if (EH < 80) EH = 80;
                    float dx = (W - EW) / 2f;
                    float dy = (H - EH) - (1f - smooth) * 8f * s;
                    float aExp = Smooth01((tVis - 0.04f) / 0.44f);
                    bool stable = tVis >= 0.985f && Math.Abs(_islandTarget - 1f) < 0.01f;
                    if (aExp > 0.01f)
                    {
                        if (stable)
                        {
                            GraphicsState est = g.Save();
                            try
                            {
                                g.TranslateTransform(dx, dy);
                                _hitDx = dx; _hitDy = dy;
                                DrawIslandExpandedBody(g, EW, EH, cfg, view, sn, has, true, tVis);
                            }
                            finally { _hitDx = 0f; _hitDy = 0f; g.Restore(est); }
                        }
                        else
                        {
                            try
                            {
                                Bitmap layer = GetIslandTransitionLayer(EW, EH, cfg, view, sn, has);
                                if (layer != null)
                                {
                                    float contentReveal = Smooth01((tVis - 0.03f) / 0.72f);
                                    float sc = 0.956f + 0.044f * contentReveal;
                                    GraphicsState est = g.Save();
                                    try
                                    {
                                        // 以面板底边中点为锚点做轻微放大，营造内容从胶囊里“生长”出来的层次
                                        g.TranslateTransform(dx + EW / 2f, dy + EH);
                                        g.ScaleTransform(sc, sc);
                                        g.TranslateTransform(-EW / 2f, -EH);
                                        DrawImageAlpha(g, layer, new RectangleF(0, 0, EW, EH), aExp);
                                    }
                                    finally { g.Restore(est); }
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            finally
            {
                _hitDx = 0f; _hitDy = 0f;
                g.Restore(outer);
            }
        }

        // ───────────────────────── v18.52 灵动岛绘制辅助 ─────────────────────────

        private static float Saturate(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        private static float Smooth01(float v)
        {
            v = Saturate(v);
            return v * v * (3f - 2f * v);
        }

        private static Color FadeColor(Color c, float alpha)
        {
            int a = (int)Math.Round(c.A * Saturate(alpha));
            if (a < 0) a = 0;
            if (a > 255) a = 255;
            return Color.FromArgb(a, c.R, c.G, c.B);
        }

        private static void DrawImageAlpha(Graphics g, Image img, RectangleF dst, float alpha)
        {
            if (img == null) return;
            Rectangle rd = Rectangle.Round(dst);
            if (rd.Width <= 0 || rd.Height <= 0) return;
            if (alpha >= 0.995f) { g.DrawImage(img, rd); return; }
            if (alpha <= 0.004f) return;
            using (ImageAttributes ia = new ImageAttributes())
            {
                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = Saturate(alpha);
                ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g.DrawImage(img, rd, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
            }
        }

        private static void DrawImageFaded(Graphics g, Image img, RectangleF dst, RectangleF src, float alpha)
        {
            if (img == null || alpha <= 0.004f) return;
            Rectangle rd = Rectangle.Round(dst);
            if (rd.Width <= 0 || rd.Height <= 0) return;
            if (alpha >= 0.995f)
            {
                g.DrawImage(img, rd, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel);
                return;
            }
            using (ImageAttributes ia = new ImageAttributes())
            {
                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = Saturate(alpha);
                ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g.DrawImage(img, rd, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
        }

        private void DrawIslandBackdrop(Graphics g, RectangleF r, float radius, TaskbarLyricsConfig cfg, bool collapsed, bool hover, float s, float opacityMul = 1f)
        {
            string bg = TaskbarLyricsConfig.NormalizeBgMode(cfg != null ? cfg.BgMode : "glass");
            if (bg == "transparent") return;
            float badgeOp = GlassOpacityFactor(cfg) * Saturate(opacityMul);
            if (badgeOp <= 0.001f) return;
            if (bg == "glass")
            {
                // 停靠在任务栏内的状态卡保证文字可读性，玻璃过稀时补足乳白底；展开面板仍尊重用户不透明度
                if (collapsed && opacityMul >= 0.999f) badgeOp = Math.Max(0.84f, badgeOp);
                if (_lightText) DrawDarkIslandGlass(g, r, radius, collapsed, s, badgeOp);
                else DrawLightIslandGlass(g, r, radius, collapsed, s, badgeOp);
            }
            else
            {
                if (cfg == null || cfg.BgOpacity <= 0) return;
                DrawCardBackdrop(g, r, radius, 240, cfg);
                using (GraphicsPath p = GlassUi.Round(r, radius))
                using (Pen pen = new Pen(_lightText ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(40, 15, 23, 42), 1f))
                    g.DrawPath(pen, p);
            }
            if (collapsed && hover)
            {
                float ins = 2f * s;
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(r.X + ins, r.Y + ins, r.Width - ins * 2f, r.Height - ins * 2f), Math.Max(2f, radius - ins)))
                using (Pen pen = new Pen(_lightText ? Color.FromArgb(92, 255, 255, 255) : Color.FromArgb(62, 15, 23, 42), 1.4f))
                    g.DrawPath(pen, hp);
            }
        }

        private static Bitmap _islandGlowBmp;
        private static int _islandGlowArgb;

        private static Bitmap GetIslandGlow(Color c)
        {
            int argb = c.ToArgb();
            if (_islandGlowBmp != null && _islandGlowArgb == argb) return _islandGlowBmp;
            if (_islandGlowBmp != null) { try { _islandGlowBmp.Dispose(); } catch { } _islandGlowBmp = null; }
            int size = 128;
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddEllipse(0, 0, size, size);
                    using (PathGradientBrush pg = new PathGradientBrush(gp))
                    {
                        pg.CenterPoint = new PointF(size / 2f, size / 2f);
                        pg.CenterColor = Color.FromArgb(255, c.R, c.G, c.B);
                        pg.SurroundColors = new Color[] { Color.FromArgb(0, c.R, c.G, c.B) };
                        g.FillPath(pg, gp);
                    }
                }
            }
            _islandGlowBmp = bmp;
            _islandGlowArgb = argb;
            return bmp;
        }

        private static Bitmap _islandGrainBmp;

        /// <summary>v18.55：极轻微的磨砂颗粒贴图，打散大面积深色渐变的色带，让玻璃底更像真实材质。</summary>
        private static Bitmap GetIslandGrain()
        {
            if (_islandGrainBmp != null) return _islandGrainBmp;
            int size = 64;
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            Random rnd = new Random(20261227);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int pick = rnd.Next(100);
                    if (pick >= 32) continue;
                    bool white = pick < 16;
                    int a = 1 + rnd.Next(0, 3);
                    bmp.SetPixel(x, y, white ? Color.FromArgb(a, 255, 255, 255) : Color.FromArgb(a, 3, 7, 15));
                }
            }
            _islandGrainBmp = bmp;
            return bmp;
        }

        private void DrawDarkIslandGlass(Graphics g, RectangleF r, float radius, bool collapsed, float s, float glassOpacity)
        {
            // v18.56：液态透明玻璃——半透明深空蓝玻璃让桌面壁纸透出来，叠加左上镜面光泽、液态高光团、
            // 顶部与底部双高光边线、主题色底部反光；不使用颗粒贴图，保持通透清澈。
            Color ac = Accent;
            // v18.68.3：底色改为更纯净的深空蓝玻璃（透明度略提高、绿色/杂色透出更少），并降低大块白色镜面反光，避免歌词和标题被壁纸高光冲淡。
            // v18.68.6：所有底色、高光与描边统一乘以 glassOpacity，让「背景不透明度」可实时调节。
            float op = glassOpacity;
            if (op < 0f) op = 0f;
            if (op > 1f) op = 1f;
            // v18.70：底板实度做高实度压缩（78% → 约 95% 实度），避免展开面板/胶囊后方桌面文字透出与标题歌词重叠；
            // 高光、反光与描边仍随 op 线性变化，保留不透明度滑块的层次反馈。
            float baseEff;
            if (op >= 0.78f) baseEff = 0.996f + 0.004f * ((op - 0.78f) / 0.22f);
            else baseEff = (float)Math.Pow(op / 0.78f, 0.55f) * 0.996f;
            baseEff = Math.Max(0f, Math.Min(1f, baseEff));
            int baseA = Math.Min(255, (int)Math.Round(255f * baseEff));
            Color top = Color.FromArgb(baseA, 42, 58, 98);
            Color mid = Color.FromArgb(baseA, 16, 24, 46);
            Color bottom = Tint(Color.FromArgb(baseA, 6, 10, 22), ac, 0.07f);
            using (GraphicsPath path = GlassUi.Round(r, radius))
            using (LinearGradientBrush b = new LinearGradientBrush(new PointF(r.Left, r.Top), new PointF(r.Left, r.Bottom), top, bottom))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { top, mid, bottom };
                cb.Positions = new float[] { 0f, 0.42f, 1f };
                b.InterpolationColors = cb;
                g.FillPath(b, path);
            }
            GraphicsState st = g.Save();
            try
            {
                using (GraphicsPath cp = GlassUi.Round(r, radius)) g.SetClip(cp, CombineMode.Intersect);
                // 1) 左上到右下的镜面光泽（收窄高光带并降低强度，保留液态质感但不遮挡文字）
                using (LinearGradientBrush diag = new LinearGradientBrush(new PointF(r.Left, r.Top), new PointF(r.Right, r.Bottom), Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 255, 255, 255)))
                {
                    ColorBlend dcb = new ColorBlend(4);
                    int a0 = (int)Math.Round((collapsed ? 56 : 42) * op);
                    dcb.Colors = new Color[]
                    {
                        Color.FromArgb(a0, 228, 240, 255),
                        Color.FromArgb((int)(a0 * 0.26f), 228, 240, 255),
                        Color.FromArgb(0, 228, 240, 255),
                        Color.FromArgb(0, 228, 240, 255)
                    };
                    dcb.Positions = new float[] { 0f, 0.14f, 0.36f, 1f };
                    diag.InterpolationColors = dcb;
                    g.FillRectangle(diag, r);
                }
                // 1.5) 右上主题色柔光：给深色玻璃一层克制的极光色，与播放按钮呼应
                RectangleF aur = new RectangleF(r.X + r.Width * 0.46f, r.Y - r.Height * 0.10f, r.Width * 0.64f, r.Height * 0.72f);
                using (LinearGradientBrush ag = new LinearGradientBrush(aur, Color.FromArgb(0, ac.R, ac.G, ac.B), Color.FromArgb(ScaleAlpha(collapsed ? 42 : 36, op), ac.R, ac.G, ac.B), 35f))
                    g.FillEllipse(ag, aur);
                // 2) 左上液态高光团：柔和椭圆反光，像水珠/曲面上的一抹聚光
                RectangleF blob = new RectangleF(r.X - r.Width * 0.10f, r.Y - r.Height * 0.58f, r.Width * 0.86f, r.Height * 0.96f);
                using (LinearGradientBrush bg = new LinearGradientBrush(new PointF(blob.Left, blob.Top), new PointF(blob.Right, blob.Bottom), Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 255, 255, 255)))
                {
                    ColorBlend bcb = new ColorBlend(3);
                    bcb.Colors = new Color[]
                    {
                        Color.FromArgb(ScaleAlpha(collapsed ? 32 : 20, op), 255, 255, 255),
                        Color.FromArgb(ScaleAlpha(collapsed ? 9 : 5, op), 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255)
                    };
                    bcb.Positions = new float[] { 0f, 0.52f, 1f };
                    bg.InterpolationColors = bcb;
                    g.FillEllipse(bg, blob);
                }
                // 3) 底部主题色反光：与声波/图标呼应
                Color bounce = Tint(ac, Color.White, 0.38f);
                RectangleF bot = new RectangleF(r.X, r.Bottom - r.Height * 0.50f, r.Width, r.Height * 0.50f);
                using (LinearGradientBrush bb = new LinearGradientBrush(new PointF(r.X, bot.Y), new PointF(r.X, r.Bottom), Color.FromArgb(0, bounce.R, bounce.G, bounce.B), Color.FromArgb(ScaleAlpha(collapsed ? 40 : 44, op), bounce.R, bounce.G, bounce.B)))
                    g.FillRectangle(bb, bot);
                // 4) 顶部柔光带
                RectangleF sheen = new RectangleF(r.X, r.Y, r.Width, r.Height * 0.22f);
                using (LinearGradientBrush sb = new LinearGradientBrush(new PointF(r.X, r.Y), new PointF(r.X, r.Y + r.Height * 0.22f), Color.FromArgb(ScaleAlpha(22, op), 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                    g.FillRectangle(sb, sheen);
                // 5) 底部轻微压暗，托住切换栏文字但不影响透明观感
                RectangleF vg = new RectangleF(r.X, r.Bottom - r.Height * 0.26f, r.Width, r.Height * 0.26f);
                using (LinearGradientBrush vb = new LinearGradientBrush(new PointF(r.X, vg.Y), new PointF(r.X, r.Bottom), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(ScaleAlpha(48, op), 0, 0, 0)))
                    g.FillRectangle(vb, vg);
            }
            finally { g.Restore(st); }
            // 外描边：细黑边保证在亮色壁纸下轮廓依然清晰
            using (GraphicsPath rimPath = GlassUi.Round(r, radius))
            using (Pen opRim = new Pen(Color.FromArgb(ScaleAlpha(148, op), 0, 0, 0), 1f)) g.DrawPath(opRim, rimPath);
            // 内高光边：上亮、中透、下微亮，形成水滴/玻璃边沿的厚度感
            float inset = 1.15f * s;
            using (GraphicsPath ip = GlassUi.Round(new RectangleF(r.X + inset, r.Y + inset, r.Width - inset * 2f, r.Height - inset * 2f), Math.Max(2f, radius - inset)))
            using (LinearGradientBrush rimB = new LinearGradientBrush(new PointF(r.X, r.Top), new PointF(r.X, r.Bottom), Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 255, 255, 255)))
            {
                ColorBlend rb = new ColorBlend(3);
                rb.Colors = new Color[]
                {
                    Color.FromArgb(ScaleAlpha(collapsed ? 198 : 184, op), 255, 255, 255),
                    Color.FromArgb(ScaleAlpha(30, op), 255, 255, 255),
                    Color.FromArgb(ScaleAlpha(collapsed ? 118 : 102, op), 255, 255, 255)
                };
                rb.Positions = new float[] { 0f, 0.48f, 1f };
                rimB.InterpolationColors = rb;
                using (Pen p = new Pen(rimB, 1.25f)) g.DrawPath(p, ip);
            }
            // 悬浮球为真正圆形（radius=直径/2）时，顶部/底部横向高光线会跑到圆外，改为只保留圆环内描边高光
            bool circularLens = radius >= Math.Min(r.Width, r.Height) / 2f - 0.75f;
            float lx1 = r.X + Math.Min(radius * 0.95f, r.Width * 0.22f);
            float lx2 = r.Right - Math.Min(radius * 0.95f, r.Width * 0.22f);
            if (!circularLens)
            {
                using (LinearGradientBrush hpB = new LinearGradientBrush(new RectangleF(r.X, r.Y, Math.Max(1f, r.Width), 3f), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0f))
                {
                    ColorBlend hb = new ColorBlend(3);
                    hb.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(ScaleAlpha(collapsed ? 190 : 170, op), 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                    hb.Positions = new float[] { 0f, 0.5f, 1f };
                    hpB.InterpolationColors = hb;
                    using (Pen hp = new Pen(hpB, 1.4f))
                    {
                        hp.StartCap = LineCap.Round; hp.EndCap = LineCap.Round;
                        g.DrawLine(hp, lx1, r.Y + 1.5f * s, lx2, r.Y + 1.5f * s);
                    }
                }
                using (Pen bp = new Pen(Color.FromArgb(ScaleAlpha(70, op), Tint(ac, Color.White, 0.45f)), 1.2f))
                {
                    bp.StartCap = LineCap.Round; bp.EndCap = LineCap.Round;
                    g.DrawLine(bp, lx1, r.Bottom - 1.6f * s, lx2, r.Bottom - 1.6f * s);
                }
            }
        }

        private void DrawLightIslandGlass(Graphics g, RectangleF r, float radius, bool collapsed, float s, float glassOpacity)
        {
            // v18.56：浅色液态透明玻璃——半透明乳白玻璃透出壁纸，配高光镜面、白边与主题色微反光
            // v18.68.6：底色、高光与边线统一乘以 glassOpacity，支持「背景不透明度」实时调节。
            float op = glassOpacity;
            if (op < 0f) op = 0f;
            if (op > 1f) op = 1f;
            Color ac = Accent;
            Color top = Color.FromArgb(ScaleAlpha(collapsed ? 186 : 174, op), 255, 255, 255);
            Color mid = Color.FromArgb(ScaleAlpha(collapsed ? 158 : 148, op), 246, 250, 255);
            Color bottom = Tint(Color.FromArgb(ScaleAlpha(collapsed ? 148 : 138, op), 255, 255, 255), ac, 0.055f);
            using (GraphicsPath path = GlassUi.Round(r, radius))
            using (LinearGradientBrush b = new LinearGradientBrush(new PointF(r.Left, r.Top), new PointF(r.Left, r.Bottom), top, bottom))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { top, mid, bottom };
                cb.Positions = new float[] { 0f, 0.44f, 1f };
                b.InterpolationColors = cb;
                g.FillPath(b, path);
            }
            GraphicsState st = g.Save();
            try
            {
                using (GraphicsPath cp = GlassUi.Round(r, radius)) g.SetClip(cp, CombineMode.Intersect);
                using (LinearGradientBrush diag = new LinearGradientBrush(new PointF(r.Left, r.Top), new PointF(r.Right, r.Bottom), Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 255, 255, 255)))
                {
                    ColorBlend dcb = new ColorBlend(4);
                    int a0 = (int)Math.Round((collapsed ? 104 : 92) * op);
                    dcb.Colors = new Color[]
                    {
                        Color.FromArgb(a0, 255, 255, 255),
                        Color.FromArgb((int)(a0 * 0.32f), 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255)
                    };
                    dcb.Positions = new float[] { 0f, 0.26f, 0.58f, 1f };
                    diag.InterpolationColors = dcb;
                    g.FillRectangle(diag, r);
                }
                RectangleF blob = new RectangleF(r.X - r.Width * 0.10f, r.Y - r.Height * 0.58f, r.Width * 0.86f, r.Height * 0.96f);
                using (LinearGradientBrush bg = new LinearGradientBrush(new PointF(blob.Left, blob.Top), new PointF(blob.Right, blob.Bottom), Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 255, 255, 255)))
                {
                    ColorBlend bcb = new ColorBlend(3);
                    bcb.Colors = new Color[]
                    {
                        Color.FromArgb(ScaleAlpha(70, op), 255, 255, 255),
                        Color.FromArgb(ScaleAlpha(20, op), 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255)
                    };
                    bcb.Positions = new float[] { 0f, 0.52f, 1f };
                    bg.InterpolationColors = bcb;
                    g.FillEllipse(bg, blob);
                }
                Color bounce = Tint(ac, Color.White, 0.52f);
                RectangleF bot = new RectangleF(r.X, r.Bottom - r.Height * 0.42f, r.Width, r.Height * 0.42f);
                using (LinearGradientBrush bb = new LinearGradientBrush(new PointF(r.X, bot.Y), new PointF(r.X, r.Bottom), Color.FromArgb(0, bounce.R, bounce.G, bounce.B), Color.FromArgb(ScaleAlpha(collapsed ? 34 : 30, op), bounce.R, bounce.G, bounce.B)))
                    g.FillRectangle(bb, bot);
                RectangleF sheen = new RectangleF(r.X, r.Y, r.Width, r.Height * 0.30f);
                using (LinearGradientBrush sb = new LinearGradientBrush(new PointF(r.X, r.Y), new PointF(r.X, r.Y + r.Height * 0.30f), Color.FromArgb(ScaleAlpha(86, op), 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                    g.FillRectangle(sb, sheen);
            }
            finally { g.Restore(st); }
            using (GraphicsPath rimPath = GlassUi.Round(r, radius))
            using (Pen opRim = new Pen(Color.FromArgb(ScaleAlpha(48, op), 30, 41, 59), 1f)) g.DrawPath(opRim, rimPath);
            float inset = 1.15f * s;
            using (GraphicsPath ip = GlassUi.Round(new RectangleF(r.X + inset, r.Y + inset, r.Width - inset * 2f, r.Height - inset * 2f), Math.Max(2f, radius - inset)))
            using (LinearGradientBrush rimB = new LinearGradientBrush(new PointF(r.X, r.Top), new PointF(r.X, r.Bottom), Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 255, 255, 255)))
            {
                ColorBlend rb = new ColorBlend(3);
                rb.Colors = new Color[]
                {
                    Color.FromArgb(ScaleAlpha(244, op), 255, 255, 255),
                    Color.FromArgb(ScaleAlpha(96, op), 255, 255, 255),
                    Color.FromArgb(ScaleAlpha(176, op), 255, 255, 255)
                };
                rb.Positions = new float[] { 0f, 0.48f, 1f };
                rimB.InterpolationColors = rb;
                using (Pen p = new Pen(rimB, 1.25f)) g.DrawPath(p, ip);
            }
            bool circularLens2 = radius >= Math.Min(r.Width, r.Height) / 2f - 0.75f;
            if (!circularLens2)
            {
                float lx1 = r.X + Math.Min(radius * 0.95f, r.Width * 0.22f);
                float lx2 = r.Right - Math.Min(radius * 0.95f, r.Width * 0.22f);
                using (LinearGradientBrush hpB = new LinearGradientBrush(new RectangleF(r.X, r.Y, Math.Max(1f, r.Width), 3f), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0f))
                {
                    ColorBlend hb = new ColorBlend(3);
                    hb.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(ScaleAlpha(248, op), 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                    hb.Positions = new float[] { 0f, 0.5f, 1f };
                    hpB.InterpolationColors = hb;
                    using (Pen hp = new Pen(hpB, 1.4f))
                    {
                        hp.StartCap = LineCap.Round; hp.EndCap = LineCap.Round;
                        g.DrawLine(hp, lx1, r.Y + 1.5f * s, lx2, r.Y + 1.5f * s);
                    }
                }
            }
        }

        /// <summary>任务栏灵动岛胶囊空态用的液态玻璃音符徽标：柔和主题色渐变 + 细高光边 + 清晰音符，比黑胶占位更精致统一。</summary>
        private void DrawIdleMusicBadge(Graphics g, RectangleF r, float alpha, float s)
        {
            if (r.Width < 6f || r.Height < 6f || alpha <= 0.01f) return;
            float rad = r.Width * 0.31f;
            Color c1 = Tint(Accent, Color.White, 0.38f);
            Color c2 = Accent;
            Color c3 = Tint(Accent, Color.Black, 0.20f);
            // 外层极轻主题色光晕，让徽标融入胶囊玻璃而不形成突兀硬圈
            using (GraphicsPath gp = GlassUi.Round(new RectangleF(r.X - 1.2f * s, r.Y - 1.2f * s, r.Width + 2.4f * s, r.Height + 2.4f * s), rad + 1.2f * s))
            using (SolidBrush gb = new SolidBrush(Color.FromArgb((int)(30 * alpha), AccentLight)))
                g.FillPath(gb, gp);
            // 贴地柔和投影
            using (GraphicsPath sp = GlassUi.Round(new RectangleF(r.X, r.Y + 1.1f * s, r.Width, r.Height), rad))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(66 * alpha), 0, 0, 0)))
                g.FillPath(sb, sp);
            // 主题色液态玻璃主体
            using (GraphicsPath path = GlassUi.Round(r, rad))
            using (LinearGradientBrush body = new LinearGradientBrush(new PointF(r.Left, r.Top), new PointF(r.Right, r.Bottom), FadeColor(c1, alpha), FadeColor(c3, alpha)))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { FadeColor(c1, alpha), FadeColor(c2, alpha), FadeColor(c3, alpha) };
                cb.Positions = new float[] { 0f, 0.46f, 1f };
                body.InterpolationColors = cb;
                g.FillPath(body, path);
            }
            GraphicsState st = g.Save();
            try
            {
                using (GraphicsPath clip = GlassUi.Round(r, rad)) g.SetClip(clip, CombineMode.Intersect);
                // 顶部柔光与左上镜面高光
                RectangleF sheen = new RectangleF(r.X, r.Y, r.Width, r.Height * 0.54f);
                using (LinearGradientBrush sb = new LinearGradientBrush(new PointF(r.X, sheen.Top), new PointF(r.X, sheen.Bottom), Color.FromArgb((int)(86 * alpha), 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                    g.FillRectangle(sb, sheen);
                using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)(38 * alpha), 255, 255, 255)))
                    g.FillEllipse(hb, r.X + r.Width * 0.16f, r.Y + r.Height * 0.10f, r.Width * 0.42f, r.Height * 0.20f);
                // 底部主题色反光
                RectangleF bot = new RectangleF(r.X, r.Bottom - r.Height * 0.34f, r.Width, r.Height * 0.34f);
                using (LinearGradientBrush bb = new LinearGradientBrush(new PointF(r.X, bot.Top), new PointF(r.X, r.Bottom), Color.FromArgb(0, 255, 255, 255), Color.FromArgb((int)(34 * alpha), 255, 255, 255)))
                    g.FillRectangle(bb, bot);
            }
            finally { g.Restore(st); }
            using (GraphicsPath path = GlassUi.Round(r, rad))
            using (Pen border = new Pen(Color.FromArgb((int)(158 * alpha), 255, 255, 255), Math.Max(1f, 1.05f * s)))
                g.DrawPath(border, path);
            DrawNoteGlyph(g, new RectangleF(r.X + r.Width * 0.245f, r.Y + r.Height * 0.205f, r.Width * 0.51f, r.Height * 0.59f), FadeColor(Color.White, 0.98f * alpha));
        }

        private void DrawSpinningCover(Graphics g, RectangleF r, float angle, bool playing, bool glow, float opacity, float s)
        {
            if (r.Width < 4f || opacity <= 0.01f) return;
            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;
            float rad = Math.Min(r.Width, r.Height) / 2f;
            if (glow)
            {
                using (SolidBrush gb2 = new SolidBrush(Color.FromArgb((int)(22 * opacity), AccentLight)))
                    g.FillEllipse(gb2, cx - rad - 6f * s, cy - rad - 5f * s, (rad + 6f * s) * 2f, (rad + 6f * s) * 2f);
                using (SolidBrush gb = new SolidBrush(Color.FromArgb((int)(40 * opacity), Accent)))
                    g.FillEllipse(gb, cx - rad - 2.8f * s, cy - rad - 2.2f * s, (rad + 2.8f * s) * 2f, (rad + 2.8f * s) * 2f);
            }
            using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(72 * opacity), 0, 0, 0)))
                g.FillEllipse(sb, cx - rad + 0.5f * s, cy - rad + 2.2f * s, rad * 2f, rad * 2f);

            GraphicsState outer = g.Save();
            try
            {
                using (GraphicsPath cp = new GraphicsPath())
                {
                    cp.AddEllipse(cx - rad, cy - rad, rad * 2f, rad * 2f);
                    g.SetClip(cp, CombineMode.Intersect);
                    g.TranslateTransform(cx, cy);
                    g.RotateTransform(angle);
                    Image src = _coverSmall ?? _cover;
                    float d = rad * 2f * 1.02f;
                    RectangleF dst = new RectangleF(-d / 2f, -d / 2f, d, d);
                    if (src != null)
                    {
                        DrawImageFaded(g, src, dst, new RectangleF(0, 0, src.Width, src.Height), opacity);
                    }
                    else
                    {
                        // v18.55：无封面时的占位为「黑胶唱片」质感：深蓝石墨渐变、细密唱片纹、左上高光弧与白色音符
                        Color phTop = _lightText ? Color.FromArgb((int)(242 * opacity), 92, 104, 130) : Color.FromArgb((int)(242 * opacity), 255, 255, 255);
                        Color phBottom = _lightText ? Color.FromArgb((int)(242 * opacity), 18, 22, 33) : Color.FromArgb((int)(242 * opacity), 222, 231, 246);
                        using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(-rad, -rad, rad * 2f, rad * 2f), phTop, phBottom, 52f))
                            g.FillEllipse(b, -rad, -rad, rad * 2f, rad * 2f);
                        using (SolidBrush coreB = new SolidBrush(_lightText ? Color.FromArgb((int)(120 * opacity), 8, 10, 16) : Color.FromArgb((int)(64 * opacity), 37, 99, 235)))
                            g.FillEllipse(coreB, -rad * 0.62f, -rad * 0.62f, rad * 1.24f, rad * 1.24f);
                        for (int gi = 1; gi <= 4; gi++)
                        {
                            float gr = rad * (1f - gi * 0.105f);
                            Color gc = _lightText ? Color.FromArgb((int)(34 * opacity), 255, 255, 255) : Color.FromArgb((int)(26 * opacity), 30, 41, 59);
                            using (Pen gp = new Pen(gc, Math.Max(0.7f, 0.75f * s)))
                                g.DrawEllipse(gp, -gr, -gr, gr * 2f, gr * 2f);
                        }
                        using (Pen spec = new Pen(Color.FromArgb((int)(86 * opacity), 255, 255, 255), Math.Max(1f, 1.9f * s)))
                        {
                            spec.StartCap = LineCap.Round; spec.EndCap = LineCap.Round;
                            g.DrawArc(spec, -rad * 0.84f, -rad * 0.84f, rad * 1.68f, rad * 1.68f, 204f, 44f);
                        }
                        DrawNoteGlyph(g, new RectangleF(-rad * 0.42f, -rad * 0.42f, rad * 0.84f, rad * 0.84f),
                            FadeColor(_lightText ? Color.White : Color.FromArgb(51, 65, 85), 0.94f * opacity));
                    }
                }
            }
            finally { g.Restore(outer); }

            using (Pen rim = new Pen(Color.FromArgb((int)(104 * opacity), 255, 255, 255), Math.Max(1f, 1.1f * s)))
                g.DrawEllipse(rim, cx - rad + 0.6f * s, cy - rad + 0.6f * s, (rad - 0.6f * s) * 2f, (rad - 0.6f * s) * 2f);
            using (Pen rim2 = new Pen(Color.FromArgb((int)((playing ? 60 : 28) * opacity), _lightText ? AccentLight : Accent), Math.Max(1.1f, 1.35f * s)))
                g.DrawEllipse(rim2, cx - rad - 1.2f * s, cy - rad - 1.0f * s, (rad + 1.2f * s) * 2f, (rad + 1.2f * s) * 2f);
            float dotR = Math.Max(1.5f * s, rad * 0.085f);
            using (SolidBrush db = new SolidBrush(Color.FromArgb((int)(168 * opacity), 14, 16, 22)))
                g.FillEllipse(db, cx - dotR, cy - dotR, dotR * 2f, dotR * 2f);
            using (Pen dp = new Pen(Color.FromArgb((int)(112 * opacity), 255, 255, 255), Math.Max(1f, 1.0f * s)))
                g.DrawEllipse(dp, cx - dotR, cy - dotR, dotR * 2f, dotR * 2f);
            using (Pen sp = new Pen(Color.FromArgb((int)(105 * opacity), 255, 255, 255), Math.Max(1f, 1.1f * s)))
            {
                sp.StartCap = LineCap.Round; sp.EndCap = LineCap.Round;
                g.DrawArc(sp, cx - rad + 2.4f * s, cy - rad + 2.4f * s, (rad - 2.4f * s) * 2f, (rad - 2.4f * s) * 2f, 205f, 56f);
            }
        }

        /// <summary>内嵌任务栏状态卡与任务栏收起胶囊共用的媒体卡片内容：圆角封面 + 歌名/歌手 + 上一首/播放/下一首。</summary>
        private void DrawMediaStatusCard(Graphics g, RectangleF card, TaskbarLyricsConfig cfg, LyricView view, float alpha, TaskbarMediaSnapshot sn, bool has, float s, bool interactive, bool islandMode)
        {
            if (alpha <= 0.01f || card.Width < 40f || card.Height < 20f) return;
            float pad = 8f * s;
            float coverD = Math.Min(card.Height - 7f * s, 34f * s);
            RectangleF coverR = RectangleF.Empty;
            float x = card.X + pad;
            if (cfg.ShowCover)
            {
                coverR = new RectangleF(x, card.Y + (card.Height - coverD) / 2f, coverD, coverD);
                if (has) DrawCover(g, coverR, coverD * 0.24f, true);
                else DrawIdleMusicBadge(g, coverR, alpha, s);
                x = coverR.Right + 8f * s;
            }

            float ctrlW = 26.5f * s, ctrlH = 30f * s, gap = 2.0f * s;
            float ctrlTotal = ctrlW * 3f + gap * 2f;
            float bx = has ? card.Right - pad - ctrlTotal : card.Right - pad;
            float cy = card.Y + card.Height / 2f;
            float textRight = has ? bx - 7f * s : card.Right - pad;
            float tw = Math.Max(36f * s, textRight - x);
            bool playing = has && sn.Playing;
            bool nativeAuto = _nativeEmbeddedAuto;

            if (interactive)
            {
                if (islandMode) AddHit("island", new RectangleF(card.X, card.Y, card.Width, card.Height));
                // 内嵌任务栏媒体卡片：整张卡片可点击（按钮区域后注册、优先级更高），也支持按住拖动
                else AddHit("open", new RectangleF(card.X, card.Y, card.Width, card.Height));
            }

            if (has && _lightText && !nativeAuto)
            {
                // 文字区柔和暗底：任务栏壁纸/图标从玻璃后透出时压住杂色，让浅色大字更清楚（不动整张卡的透明度）
                float sx0 = x - 4f * s;
                float sx1 = has ? bx - 2f * s : card.Right - pad;
                RectangleF sr = new RectangleF(sx0, card.Y + 3f * s, Math.Max(12f, sx1 - sx0), Math.Max(8f, card.Height - 6f * s));
                using (GraphicsPath sp = GlassUi.Round(sr, Math.Min(11f * s, sr.Height / 2f)))
                using (LinearGradientBrush sb = new LinearGradientBrush(new RectangleF(sr.X, sr.Y, sr.Width, sr.Height),
                    Color.FromArgb(104, 4, 8, 16), Color.FromArgb(0, 4, 8, 16), 0f))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Colors = new Color[] { Color.FromArgb(104, 4, 8, 16), Color.FromArgb(82, 4, 8, 16), Color.FromArgb(0, 4, 8, 16) };
                    cb.Positions = new float[] { 0f, 0.78f, 1f };
                    sb.InterpolationColors = cb;
                    g.FillPath(sb, sp);
                }
            }

            Color cardTextStrong = nativeAuto
                ? FadeColor(_lightText ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(255, 26, 26, 26), alpha)
                : FadeColor(CardStrong(), alpha);
            Color cardTextSub = nativeAuto
                ? FadeColor(_lightText ? Color.FromArgb(230, 235, 238, 244) : Color.FromArgb(205, 45, 45, 45), alpha)
                : FadeColor(CardSub(), alpha);
            int strongShadow = nativeAuto ? 0 : (int)(165 * alpha);
            int subShadow = nativeAuto ? 0 : (int)(120 * alpha);
            int auxShadow = nativeAuto ? 0 : (int)(130 * alpha);
            if (has)
            {
                // 任务栏卡浅色字：唱过部分用明亮主题蓝（与未唱白字形成明显色差），未唱部分保持纯白清晰可读
                // 原生任务栏自动样式：浅色任务栏用深字+亮蓝已唱，深色任务栏用白字+ #60AAFF 已唱；均不加暗底/阴影。
                Color cardPlayed = nativeAuto
                    ? (_lightText ? Color.FromArgb(255, 96, 170, 255) : Color.FromArgb(255, 37, 110, 235))
                    : (_lightText ? Color.FromArgb(255, 96, 170, 255) : CardPlayed());
                Color cardRest = nativeAuto
                    ? (_lightText ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(255, 26, 26, 26))
                    : (_lightText ? Color.FromArgb(255, 255, 255, 255) : CardSub());
                Color cardPlayedEnd = Tint(cardPlayed, nativeAuto ? (_lightText ? Color.White : Color.FromArgb(26, 26, 26)) : Color.White, nativeAuto ? 0.06f : 0.08f);
                if (cfg.ShowInfo)
                {
                    string title = string.IsNullOrEmpty(sn.Title) ? "未知歌曲" : sn.Title;
                    string artist = string.IsNullOrEmpty(sn.Artist) ? "正在播放" : sn.Artist;
                    float titleW = DrawGdiCardText(g, title, _gdiCardTitle, cardTextStrong,
                        new RectangleF(x, card.Y + 0.4f * s, tw, 22f * s), StringAlignment.Near, s, strongShadow, true);
                    // 第二行始终显示实时当前歌词并保留逐字填充；「翻译/下一句」开启时，翻译或下一句预览作为右上角辅助小字展示（不再顶掉当前句）
                    string lyricLine = (view.HasLine || view.IsIntro) ? (view.Text ?? "") : "";
                    string aux = cfg.ShowAux ? (view.Aux ?? "") : "";
                    if (aux.Length > 0)
                    {
                        float auxX = x + Math.Min(tw, titleW) + 9f * s;
                        float auxW = x + tw - auxX;
                        if (auxW >= 30f * s)
                            DrawGdiCardText(g, aux, _gdiCardAux, nativeAuto ? cardTextSub : FadeColor(Color.FromArgb(236, 198, 220, 252), alpha),
                                new RectangleF(auxX, card.Y + 0.8f * s, auxW, 20f * s), StringAlignment.Far, s, auxShadow, true);
                    }
                    if (lyricLine.Length > 0 && (cfg.ShowAux || cfg.SimulateChar))
                    {
                        string second = lyricLine;
                        bool simOn = cfg.SimulateChar;
                        float prog = simOn ? Math.Max(0f, Math.Min(1f, view.Progress)) : 1f;
                        float scroll = simOn ? Math.Max(0f, Math.Min(1f, view.ScrollProgress)) : 0f;
                        DrawGdiCardLyricFill(g, second, _gdiCardLyric, new RectangleF(x, card.Y + 21.2f * s, tw, 19.5f * s), prog, scroll,
                            FadeColor(cardPlayed, alpha), FadeColor(cardPlayedEnd, alpha), FadeColor(cardRest, alpha), StringAlignment.Near, s,
                            nativeAuto ? false : _lightText);
                    }
                    else
                    {
                        DrawGdiCardText(g, artist, _gdiCardLyric, cardTextSub,
                            new RectangleF(x, card.Y + 21.2f * s, tw, 19.5f * s), StringAlignment.Near, s, subShadow, true);
                    }
                }
                else
                {
                    // 关闭「显示歌曲信息」时，状态卡显示当前歌词行；「翻译/下一句」开启且存在翻译或下一句时第二行显示辅助歌词，逐字填充对当前歌词生效
                    string lyricLine = (view.HasLine || view.IsIntro) ? (view.Text ?? "") : "";
                    string aux = cfg.ShowAux ? (view.Aux ?? "") : "";
                    bool simOn = cfg.SimulateChar;
                    float prog = simOn ? Math.Max(0f, Math.Min(1f, view.Progress)) : 1f;
                    float scroll = simOn ? Math.Max(0f, Math.Min(1f, view.ScrollProgress)) : 0f;
                    if (lyricLine.Length > 0)
                    {
                        if (aux.Length > 0)
                        {
                            DrawGdiCardLyricFill(g, lyricLine, _gdiCardLyric, new RectangleF(x, card.Y + 0.4f * s, tw, 22f * s), prog, scroll,
                                FadeColor(cardPlayed, alpha), FadeColor(cardPlayedEnd, alpha), FadeColor(cardRest, alpha), StringAlignment.Near, s,
                                nativeAuto ? false : _lightText);
                            DrawGdiCardText(g, aux, _gdiCardLyric, cardTextSub,
                                new RectangleF(x, card.Y + 21.2f * s, tw, 19.5f * s), StringAlignment.Near, s, subShadow, true);
                        }
                        else
                        {
                            DrawGdiCardLyricFill(g, lyricLine, _gdiCardLyric, new RectangleF(x, card.Y, tw, card.Height), prog, scroll,
                                FadeColor(cardPlayed, alpha), FadeColor(cardPlayedEnd, alpha), FadeColor(cardRest, alpha), StringAlignment.Near, s,
                                nativeAuto ? false : _lightText);
                        }
                    }
                    else
                    {
                        string line = string.IsNullOrEmpty(view.StateText) ? "正在播放" : view.StateText;
                        DrawGdiCardText(g, line, _gdiCardLyric, cardTextSub,
                            new RectangleF(x, card.Y, tw, card.Height), StringAlignment.Near, s, subShadow, true);
                    }
                }
                if (has)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        string key = i == 0 ? "prev" : (i == 1 ? "play" : "next");
                        RectangleF br = new RectangleF(bx + i * (ctrlW + gap), card.Y + (card.Height - ctrlH) / 2f, ctrlW, ctrlH);
                        bool hover = _hoverKey == key;
                        bool pressed = _pressedKey == key;
                        if (hover || pressed)
                        {
                            RectangleF bg = br;
                            if (pressed) bg.Inflate(-1.2f * s, -1.2f * s);
                            Color hovCol = nativeAuto
                                ? (_lightText ? Color.FromArgb(32, 255, 255, 255) : Color.FromArgb(20, 0, 0, 0))
                                : (_lightText ? Color.FromArgb(42, 255, 255, 255) : Color.FromArgb(22, 15, 23, 42));
                            using (GraphicsPath hp = GlassUi.Round(bg, bg.Width * 0.42f))
                            using (SolidBrush hb = new SolidBrush(FadeColor(hovCol, alpha)))
                                g.FillPath(hb, hp);
                        }
                        Color iconBase = nativeAuto
                            ? (_lightText ? Color.FromArgb(242, 255, 255, 255) : Color.FromArgb(hover ? 255 : 230, 26, 26, 26))
                            : (_lightText ? Color.FromArgb(242, 255, 255, 255) : Color.FromArgb(hover ? 255 : 238, 15, 23, 42));
                        Color ic = FadeColor(iconBase, alpha);
                        DrawMediaTransportIcon(g, br, i, playing, ic, s);
                        if (interactive)
                            AddHit(key, new RectangleF(br.X + 1f * s, card.Y + 2f * s, br.Width - 2f * s, card.Height - 4f * s));
                    }
                }
            }
            else
            {
                DrawGdiCardText(g, "暂无播放", _gdiCardTitle, cardTextStrong,
                    new RectangleF(x, card.Y + 0.4f * s, tw, 22f * s), StringAlignment.Near, s, strongShadow, true);
                DrawGdiCardText(g, "打开音乐软件即可显示歌词", _gdiCardLyric, cardTextSub,
                    new RectangleF(x, card.Y + 21.2f * s, tw, 19.5f * s), StringAlignment.Near, s, subShadow, true);
            }
        }

        /// <summary>参考 Windows 任务栏媒体卡片的实心图标（kind：0 上一首 / 1 播放暂停 / 2 下一首）。</summary>
        private static void DrawMediaTransportIcon(Graphics g, RectangleF box, int kind, bool playing, Color color, float s)
        {
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            float h = 14.0f * s, ht = h / 2f;
            using (SolidBrush b = new SolidBrush(color))
            {
                if (kind == 1)
                {
                    if (playing)
                    {
                        float bw = 3.6f * s, gap2 = 3.4f * s;
                        g.FillRectangle(b, cx - gap2 / 2f - bw, cy - ht, bw, h);
                        g.FillRectangle(b, cx + gap2 / 2f, cy - ht, bw, h);
                    }
                    else
                    {
                        float tw2 = 10.8f * s, th2 = 6.9f * s;
                        float ox = cx + 0.8f * s;
                        g.FillPolygon(b, new PointF[]
                        {
                            new PointF(ox - tw2 / 2f, cy - th2),
                            new PointF(ox + tw2 / 2f, cy),
                            new PointF(ox - tw2 / 2f, cy + th2)
                        });
                    }
                }
                else
                {
                    float triW = 7.8f * s, barW = 2.5f * s, gap2 = 1.3f * s;
                    float total = triW + gap2 + barW;
                    if (kind == 0)
                    {
                        float x0 = cx - total / 2f;
                        g.FillRectangle(b, x0, cy - ht, barW, h);
                        g.FillPolygon(b, new PointF[]
                        {
                            new PointF(x0 + barW + gap2, cy),
                            new PointF(x0 + barW + gap2 + triW, cy - ht),
                            new PointF(x0 + barW + gap2 + triW, cy + ht)
                        });
                    }
                    else
                    {
                        float x1 = cx + total / 2f;
                        g.FillRectangle(b, x1 - barW, cy - ht, barW, h);
                        g.FillPolygon(b, new PointF[]
                        {
                            new PointF(x1 - barW - gap2, cy),
                            new PointF(x1 - barW - gap2 - triW, cy - ht),
                            new PointF(x1 - barW - gap2 - triW, cy + ht)
                        });
                    }
                }
            }
        }

        private void DrawIslandPillContent(Graphics g, RectangleF pr, TaskbarLyricsConfig cfg, LyricView view, float alpha, TaskbarMediaSnapshot sn, bool has, float s, bool interactive)
        {
            // 统一为任务栏媒体卡片布局：封面 + 歌名/歌手 + 上一首/播放/下一首，点击非按钮区域展开灵动岛歌词面板
            DrawMediaStatusCard(g, pr, cfg, view, alpha, sn, has, s, interactive, true);
        }

        // ───────────────────────── v18.53 悬浮球 & 收起目标切换 ─────────────────────────

        private void DrawIslandBall(Graphics g, RectangleF r, TaskbarLyricsConfig cfg, LyricView view, TaskbarMediaSnapshot sn, bool has, float alpha, float s, bool interactive, bool hover)
        {
            if (r.Width < 8f || alpha <= 0.01f) return;
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            float rad = r.Width / 2f;
            bool playing = has && sn.Playing;

            // 外圈进度环：底环 + 已播放弧线（暂停时保留当前位置）
            float ringInset = Math.Max(1.6f, 4.6f * s);
            float rr = Math.Max(1f, rad - ringInset);
            RectangleF ringR = new RectangleF(cx - rr, cy - rr, rr * 2f, rr * 2f);
            Color ringTrack = _lightText ? Color.FromArgb(54, 255, 255, 255) : Color.FromArgb(46, 15, 23, 42);
            using (Pen tp = new Pen(FadeColor(ringTrack, alpha), Math.Max(1.4f, 2.0f * s)))
                g.DrawEllipse(tp, ringR);
            if (has && sn.DurationMs > 0)
            {
                double prog = (double)CurrentPositionMs() / sn.DurationMs;
                if (prog < 0) prog = 0;
                if (prog > 1) prog = 1;
                if (prog > 0.002)
                {
                    using (Pen pp = new Pen(FadeColor(_lightText ? AccentLight : Accent, alpha), Math.Max(1.8f, 2.4f * s)))
                    {
                        pp.StartCap = LineCap.Round;
                        pp.EndCap = LineCap.Round;
                        if (prog >= 0.9995) g.DrawEllipse(pp, ringR);
                        else g.DrawArc(pp, ringR, -90f, (float)(360.0 * prog));
                    }
                }
            }

            // 圆形旋转封面
            float inset = Math.Max(3f, 9f * s);
            float cd = r.Width - inset * 2f;
            RectangleF coverR = new RectangleF(cx - cd / 2f, cy - cd / 2f, cd, cd);
            DrawSpinningCover(g, coverR, _islandAngle, playing, false, alpha, s);

            // 悬停时中心浮出「点击展开」上箭头提示（整颗球点击即展开面板）
            if (hover && interactive && alpha > 0.8f)
            {
                float br = Math.Max(8f, 11f * s);
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(128, 8, 10, 16)))
                    g.FillEllipse(hb, cx - br, cy - br, br * 2f, br * 2f);
                using (Pen ep = new Pen(Color.FromArgb(238, 255, 255, 255), Math.Max(1.6f, 2.0f * s)))
                {
                    ep.StartCap = LineCap.Round;
                    ep.EndCap = LineCap.Round;
                    ep.LineJoin = LineJoin.Round;
                    g.DrawLines(ep, new PointF[]
                    {
                        new PointF(cx - 3.8f * s, cy + 2.2f * s),
                        new PointF(cx, cy - 1.8f * s),
                        new PointF(cx + 3.8f * s, cy + 2.2f * s)
                    });
                }
            }

            if (interactive) AddHit("island", r);
        }

        private void DrawIslandFooter(Graphics g, int W, int H, TaskbarLyricsConfig cfg, float s, bool interactive)
        {
            float pad = 20f * s;
            float sepY = H - 43f * s;
            Color hair = _lightText ? Color.FromArgb(54, 255, 255, 255) : Color.FromArgb(30, 15, 23, 42);
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(pad, sepY, W - pad * 2f, 1f), Color.FromArgb(0, hair), hair, 0f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { Color.FromArgb(0, hair), hair, Color.FromArgb(0, hair) };
                cb.Positions = new float[] { 0f, 0.5f, 1f };
                lb.InterpolationColors = cb;
                g.FillRectangle(lb, new RectangleF(pad, sepY, W - pad * 2f, 1f));
            }

            string cur = TaskbarLyricsConfig.NormalizeIslandCollapse(cfg != null ? cfg.IslandCollapse : "taskbar");
            string label = "收起至";
            float lw = MeasureGdiWidth(label, IslandGdiFont(_fIslandTime));
            float chipH = 26f * s, chipW = 86f * s, trackPad = 3f * s, gap = 4f * s;
            float trackW = chipW * 2f + gap + trackPad * 2f;
            float totalW = lw + 9f * s + trackW;
            float x0 = (W - totalW) / 2f;
            float cy = H - 22f * s;

            DrawIslandText(g, label, _fIslandTime, FadeColor(CardSub(), _lightText ? 0.94f : 0.86f), new RectangleF(x0, cy - 10.5f * s, lw + 2f * s, 21f * s), StringAlignment.Near, s, 72);

            RectangleF track = new RectangleF(x0 + lw + 9f * s, cy - chipH / 2f - trackPad, trackW, chipH + trackPad * 2f);
            using (GraphicsPath tp2 = GlassUi.Round(track, track.Height / 2f))
            {
                using (SolidBrush tb = new SolidBrush(_lightText ? Color.FromArgb(62, 3, 7, 20) : Color.FromArgb(24, 15, 23, 42)))
                    g.FillPath(tb, tp2);
                using (Pen pen = new Pen(_lightText ? Color.FromArgb(58, 255, 255, 255) : Color.FromArgb(34, 15, 23, 42), 1f))
                    g.DrawPath(pen, tp2);
            }

            string[] keys = new string[] { "taskbar", "ball" };
            string[] labels = new string[] { "任务栏", "悬浮球" };
            for (int i = 0; i < 2; i++)
            {
                string key = "collapse:" + keys[i];
                bool sel = cur == keys[i];
                bool hover = _hoverKey == key;
                bool pressed = _pressedKey == key;
                RectangleF chip = new RectangleF(track.X + trackPad + i * (chipW + gap), cy - chipH / 2f, chipW, chipH);
                if (sel)
                {
                    using (SolidBrush shadow = new SolidBrush(Color.FromArgb(58, 0, 0, 0)))
                        g.FillEllipse(shadow, chip.X + 2f * s, chip.Y + 2f * s, chip.Width - 4f * s, chip.Height);
                    using (SolidBrush glow = new SolidBrush(Color.FromArgb(_lightText ? 56 : 34, Accent)))
                        g.FillEllipse(glow, chip.X - 2.5f * s, chip.Y - 1.5f * s, chip.Width + 5f * s, chip.Height + 3f * s);
                    Color c1 = pressed ? Tint(Accent, Color.Black, 0.08f) : Tint(Accent, Color.White, hover ? 0.22f : 0.12f);
                    Color c2 = Tint(Accent, Color.Black, 0.06f);
                    using (GraphicsPath cp = GlassUi.Round(chip, chip.Height / 2f))
                    using (LinearGradientBrush gb = new LinearGradientBrush(new RectangleF(chip.X, chip.Y, chip.Width, chip.Height), c1, c2, 90f))
                        g.FillPath(gb, cp);
                    using (GraphicsPath ring = GlassUi.Round(new RectangleF(chip.X + 0.5f, chip.Y + 0.5f, chip.Width - 1f, chip.Height - 1f), (chip.Height - 1f) / 2f))
                    using (Pen rp = new Pen(Color.FromArgb(126, 255, 255, 255), 1f))
                        g.DrawPath(rp, ring);
                }
                else if (hover || pressed)
                {
                    using (GraphicsPath cp = GlassUi.Round(chip, chip.Height / 2f))
                    using (SolidBrush hb = new SolidBrush(_lightText ? Color.FromArgb(pressed ? 34 : 62, 255, 255, 255) : Color.FromArgb(pressed ? 22 : 32, 15, 23, 42)))
                        g.FillPath(hb, cp);
                }

                Color fg = sel ? Color.White : (_lightText ? Color.FromArgb(238, 242, 247, 253) : CardSub());
                if (!sel && !hover) fg = FadeColor(fg, 0.94f);
                string txt = labels[i];
                float tw = MeasureGdiWidth(txt, IslandGdiFont(_fIslandPillSub));
                float iconW = 12f * s;
                float gx = chip.X + (chip.Width - (iconW + 4.5f * s + tw)) / 2f;
                float iy = cy;
                using (Pen ip = new Pen(fg, Math.Max(1.2f, 1.45f * s)))
                {
                    ip.StartCap = LineCap.Round;
                    ip.EndCap = LineCap.Round;
                    ip.LineJoin = LineJoin.Round;
                    if (keys[i] == "taskbar")
                    {
                        RectangleF ic = new RectangleF(gx + 0.3f * s, iy - 5.4f * s, 12f * s, 10f * s);
                        using (GraphicsPath ipath = GlassUi.Round(ic, 2.2f * s)) g.DrawPath(ip, ipath);
                        g.DrawLine(ip, ic.X + 1.8f * s, ic.Y + ic.Height - 2.8f * s, ic.Right - 1.8f * s, ic.Y + ic.Height - 2.8f * s);
                    }
                    else
                    {
                        g.DrawEllipse(ip, gx + 0.8f * s, iy - 5.8f * s, 11.4f * s, 11.4f * s);
                        using (SolidBrush ib = new SolidBrush(fg))
                            g.FillEllipse(ib, gx + 4.6f * s, iy - 2.0f * s, 3.8f * s, 3.8f * s);
                    }
                }
                DrawIslandText(g, txt, _fIslandPillSub, fg, new RectangleF(gx + iconW + 4.5f * s, cy - 10.5f * s, chip.Right - (gx + iconW + 4.5f * s) - 3f * s, 21f * s), StringAlignment.Near, s, sel ? 48 : 76);
                if (interactive) AddHit(key, chip);
            }
        }

        private void DrawIslandGlassCircle(Graphics g, RectangleF r, bool hover, bool pressed)
        {
            if (_lightText)
            {
                // v18.68.3：深色玻璃上的次级按钮提高填充与描边亮度，轮廓更干净
                int fill = pressed ? 56 : (hover ? 92 : 58);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(fill, 255, 255, 255))) g.FillEllipse(b, r);
                using (Pen p = new Pen(Color.FromArgb(hover ? 168 : 108, 255, 255, 255), 1f))
                    g.DrawEllipse(p, r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
            }
            else
            {
                int fill = pressed ? 150 : (hover ? 222 : 172);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(fill, 255, 255, 255))) g.FillEllipse(b, r);
                using (Pen p = new Pen(Color.FromArgb(hover ? 96 : 58, 15, 23, 42), 1f))
                    g.DrawEllipse(p, r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
            }
        }

        private void DrawIslandProgress(Graphics g, RectangleF area, TaskbarMediaSnapshot sn, float s, bool interactive)
        {
            if (sn == null || !sn.HasSession) return;
            long dur = sn.DurationMs > 0 ? sn.DurationMs : 1;
            long nowMs = (_seekDrag && _seekPreviewMs >= 0) ? _seekPreviewMs : CurrentPositionMs();
            if (nowMs < 0) nowMs = 0;
            if (nowMs > dur) nowMs = dur;
            float p = (float)((double)nowMs / dur);
            float h = 4f * s;
            RectangleF track = new RectangleF(area.X, area.Y, area.Width, h);
            using (GraphicsPath tp = GlassUi.Round(track, h / 2f))
            using (SolidBrush tb = new SolidBrush(_lightText ? Color.FromArgb(74, 255, 255, 255) : Color.FromArgb(50, 15, 23, 42)))
                g.FillPath(tb, tp);
            float pw = Math.Max(h, track.Width * p);
            if (p > 0.001f)
            {
                using (GraphicsPath pp = GlassUi.Round(new RectangleF(track.X, track.Y, pw, track.Height), h / 2f))
                using (LinearGradientBrush pb = new LinearGradientBrush(new RectangleF(track.X, track.Y, Math.Max(h * 2f, pw), track.Height),
                    _lightText ? AccentLight : Accent, Tint(_lightText ? AccentLight : Accent, Color.White, 0.42f), 0f))
                    g.FillPath(pb, pp);
            }
            float kx = track.X + track.Width * p;
            float kr = Math.Max(4.2f, 4.8f * s);
            using (SolidBrush ks = new SolidBrush(Color.FromArgb(45, 0, 0, 0)))
                g.FillEllipse(ks, kx - kr, track.Y + track.Height / 2f - kr + 1.1f * s, kr * 2f, kr * 2f);
            using (SolidBrush kb = new SolidBrush(Color.White))
                g.FillEllipse(kb, kx - kr, track.Y + track.Height / 2f - kr, kr * 2f, kr * 2f);
            using (Pen kp = new Pen(A(CardPlayed(), 200), 1.1f))
                g.DrawEllipse(kp, kx - kr, track.Y + track.Height / 2f - kr, kr * 2f, kr * 2f);

            string left = FormatTime(nowMs);
            long remain = Math.Max(0, dur - nowMs);
            string right = "-" + FormatTime(remain);
            DrawIslandText(g, left, _fIslandTime, CardSub(), new RectangleF(area.X, area.Y + 8.2f * s, 120f * s, 17f * s), StringAlignment.Near, s, 70);
            DrawIslandText(g, right, _fIslandTime, CardSub(), new RectangleF(area.Right - 120f * s, area.Y + 8.2f * s, 120f * s, 17f * s), StringAlignment.Far, s, 70);
            if (interactive)
            {
                AddHit("progress", new RectangleF(area.X - 6f * s, area.Y - 8f * s, area.Width + 12f * s, area.Height + 16f * s));
                _seekRect = new RectangleF(area.X + _hitDx, area.Y + _hitDy, area.Width, area.Height);
            }
        }

        /// <summary>v18.54：空态头部右侧「等待播放」状态胶囊。</summary>
        private void DrawIslandWaitingPill(Graphics g, RectangleF r, float s)
        {
            float rad = r.Height / 2f;
            using (GraphicsPath path = GlassUi.Round(r, rad))
            using (SolidBrush b = new SolidBrush(_lightText ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(24, 15, 23, 42)))
                g.FillPath(b, path);
            using (GraphicsPath path = GlassUi.Round(r, rad))
            using (Pen p = new Pen(_lightText ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(34, 15, 23, 42), 1f))
                g.DrawPath(p, path);
            float dot = 5.4f * s;
            float dx = r.X + 10f * s;
            if (!_islandStaticPass) DrawIslandWaitingDot(g, r, s, _islandIdlePhase);
            float tx = dx + dot + 7f * s;
            Color tc = _lightText ? Color.FromArgb(246, 246, 249, 253) : Color.FromArgb(244, 51, 65, 85);
            DrawGdiCardText(g, "等待播放", IslandGdiFont(_fIslandTime), tc, new RectangleF(tx, r.Y, Math.Max(10f, r.Right - tx - 6f * s), r.Height), StringAlignment.Center, s, 72, true);
        }

        /// <summary>v18.55：可单独叠加绘制的「等待播放」呼吸圆点（暗色玻璃里的主题色脉冲点）。</summary>
        private void DrawIslandWaitingDot(Graphics g, RectangleF r, float s, float phase)
        {
            float dot = 5.4f * s;
            float dx = r.X + 10f * s;
            float dy = r.Y + (r.Height - dot) / 2f;
            float pulse = 0.5f + 0.5f * (float)Math.Sin(phase);
            float midX = dx + dot / 2f, midY = dy + dot / 2f;
            float haloR = (4.5f + 1.7f * pulse) * s;
            using (SolidBrush hb = new SolidBrush(A(AccentLight, (int)(20 + 34 * pulse))))
                g.FillEllipse(hb, midX - haloR, midY - haloR, haloR * 2f, haloR * 2f);
            Color dotCol = Tint(AccentLight, Color.White, 0.10f + 0.22f * pulse);
            using (SolidBrush db = new SolidBrush(Color.FromArgb((int)(206 + 49 * pulse), dotCol)))
                g.FillEllipse(db, dx, dy, dot, dot);
        }

        /// <summary>v18.55：无播放时的精致空态——静态轴线与引导文案，声波由 DrawIslandIdleWave 单独绘制（便于静态缓存下做低占用动画）。</summary>
        private void DrawIslandIdleBody(Graphics g, RectangleF area, float s)
        {
            float cx = area.X + area.Width / 2f;
            float waveCy = area.Y + 68f * s;

            // 中轴线：极细的渐隐高光，让声波有悬浮在玻璃上的层次
            Color axis = _lightText ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(26, 190, 210, 245);
            float ax = cx - 150f * s, aw = 300f * s;
            using (LinearGradientBrush ab = new LinearGradientBrush(new PointF(ax, waveCy), new PointF(ax + aw, waveCy), Color.FromArgb(0, axis), Color.FromArgb(0, axis)))
            {
                ColorBlend acb = new ColorBlend(3);
                acb.Colors = new Color[] { Color.FromArgb(0, axis), axis, Color.FromArgb(0, axis) };
                acb.Positions = new float[] { 0f, 0.5f, 1f };
                ab.InterpolationColors = acb;
                using (Pen ap = new Pen(ab, 1f))
                {
                    ap.StartCap = LineCap.Round; ap.EndCap = LineCap.Round;
                    g.DrawLine(ap, ax, waveCy, ax + aw, waveCy);
                }
            }

            if (!_islandStaticPass) DrawIslandIdleWave(g, area, s, _islandIdlePhase);

            Color line1 = _lightText ? Color.FromArgb(250, 247, 250, 254) : Color.FromArgb(242, 30, 41, 59);
            Color line2 = _lightText ? Color.FromArgb(198, 226, 233, 245) : Color.FromArgb(196, 71, 85, 105);
            DrawGdiCardText(g, "播放音乐后，这里会显示实时歌词", IslandGdiFont(_fIslandArtist), line1,
                new RectangleF(area.X, area.Y + 104f * s, area.Width, 22f * s), StringAlignment.Center, s, 78, true);
            DrawGdiCardText(g, "点击外部任意位置，可收回任务栏或悬浮球", IslandGdiFont(_fIslandTime), line2,
                new RectangleF(area.X, area.Y + 130f * s, area.Width, 18f * s), StringAlignment.Center, s, 56, true);
        }

        /// <summary>v18.55：可单独叠加绘制的呼吸声波（对称缓慢波澜 + 轻微不对称呼吸，中间 7 根为主题色高亮）。</summary>
        private void DrawIslandIdleWave(Graphics g, RectangleF area, float s, float phase)
        {
            float cx = area.X + area.Width / 2f;
            float waveCy = area.Y + 68f * s;
            int bars = 25;
            float pitch = 8.8f * s;
            float bw = 3.6f * s;
            float total = (bars - 1) * pitch;
            float startX = cx - total / 2f;
            // v18.55：用圆头粗线绘制声波柱（每帧仅 2 支画笔，避免 27 个 GraphicsPath+渐变笔刷造成空态动画高 CPU）
            Color hotCol = _lightText ? A(Tint(Accent, Color.White, 0.46f), 246) : A(Accent, 232);
            Color coolCol = _lightText ? Color.FromArgb(188, 214, 226, 248) : Color.FromArgb(150, 71, 85, 105);
            using (Pen hotPen = new Pen(hotCol, bw))
            using (Pen coolPen = new Pen(coolCol, bw))
            {
                hotPen.StartCap = LineCap.Round; hotPen.EndCap = LineCap.Round;
                coolPen.StartCap = LineCap.Round; coolPen.EndCap = LineCap.Round;
                for (int i = 0; i < bars; i++)
                {
                    float t = (i - (bars - 1) / 2f) / ((bars - 1) / 2f);
                    float d = Math.Abs(t);
                    float env = 0.24f + 0.76f * (float)Math.Exp(-(t * t) / 0.25f);
                    float w1 = (float)Math.Sin(phase - d * 3.0f);
                    float w2 = (float)Math.Sin(phase * 0.57f + i * 0.72f + 0.4f);
                    float amp = 0.64f + 0.26f * w1 + 0.10f * w2;
                    float h = (7f + 52f * env * amp) * s;
                    if (h < 6.5f * s) h = 6.5f * s;
                    if (h > 60f * s) h = 60f * s;
                    float centerX = startX + i * pitch;
                    float y1 = waveCy - h / 2f + bw / 2f;
                    float y2 = waveCy + h / 2f - bw / 2f;
                    if (y2 < y1) y2 = y1;
                    g.DrawLine(d <= 0.50f ? hotPen : coolPen, centerX, y1, centerX, y2);
                }
            }
        }

        private void DrawIslandExpandedBody(Graphics g, int W, int H, TaskbarLyricsConfig cfg, LyricView view, TaskbarMediaSnapshot sn, bool has, bool interactive, float t)
        {
            // v18.60：紧凑版展开面板（520×320），间距与字号同步收紧
            float s = _scale;
            float pad = 20f * s;
            float headerCy = 44f * s;

            // 头部：旋转圆封面 + 歌名/歌手
            float coverD = 54f * s;
            RectangleF coverR = new RectangleF(pad, headerCy - coverD / 2f, coverD, coverD);
            if (cfg.ShowCover) DrawSpinningCover(g, coverR, _islandAngle, has && sn.Playing, true, 1f, s);

            float menuD = 26f * s, navD = 30f * s, playD = 40f * s;
            RectangleF menuR = new RectangleF(W - pad - menuD, headerCy - menuD / 2f, menuD, menuD);
            RectangleF nextR = new RectangleF(menuR.X - 10f * s - navD, headerCy - navD / 2f, navD, navD);
            RectangleF playR = new RectangleF(nextR.X - 7f * s - playD, headerCy - playD / 2f, playD, playD);
            RectangleF prevR = new RectangleF(playR.X - 7f * s - navD, headerCy - navD / 2f, navD, navD);

            float waitD = 28f * s, waitPillW = 98f * s;
            RectangleF waitR = new RectangleF(W - pad - waitPillW, headerCy - waitD / 2f, waitPillW, waitD);
            float infoX = cfg.ShowCover ? coverR.Right + 12f * s : pad;
            float infoRight = has ? prevR.X - 12f * s : waitR.X - 12f * s;
            float infoW = Math.Max(72f * s, infoRight - infoX);
            if (cfg.ShowInfo)
            {
                if (has)
                {
                    DrawIslandText(g, sn.Title ?? "", _fIslandTitle, CardStrong(), new RectangleF(infoX, 18.0f * s, infoW, 29.0f * s), StringAlignment.Near, s, 118);
                    string sub = string.IsNullOrEmpty(sn.Artist) ? "正在播放" : sn.Artist;
                    // v18.68.8：浅色玻璃 + 深色字时副标题使用 CardSub，不再固定为浅色字，避免浅底浅字看不清
                    Color subCol = _lightText ? Color.FromArgb(248, 232, 239, 250) : CardSub();
                    DrawIslandText(g, sub, _fIslandArtist, subCol, new RectangleF(infoX, 46.0f * s, infoW, 20.0f * s), StringAlignment.Near, s, _lightText ? 100 : 52);
                    if (interactive) AddHit("open", new RectangleF(infoX - 4f * s, 12f * s, infoW + 8f * s, 58f * s));
                }
                else
                {
                    DrawIslandText(g, "暂无播放", _fIslandTitle, CardStrong(), new RectangleF(infoX, 18.0f * s, infoW, 29.0f * s), StringAlignment.Near, s, 118);
                    DrawIslandText(g, "打开音乐软件即可显示歌词", _fIslandArtist, _lightText ? Color.FromArgb(244, 232, 239, 250) : CardSub(), new RectangleF(infoX, 46.0f * s, infoW, 20.0f * s), StringAlignment.Near, s, _lightText ? 98 : 48);
                }
            }
            // v18.54：空态右侧的「等待播放」状态胶囊（小圆点 + 文案），平衡头部留白
            if (!has) DrawIslandWaitingPill(g, waitR, s);

            if (has)
            {
                // 菜单
                bool mHover = _hoverKey == "menu";
                DrawIslandGlassCircle(g, menuR, mHover, _pressedKey == "menu");
                DrawMenuDots(g, menuR, CardIcon(mHover ? 255 : 228));
                // 上一首 / 下一首
                bool pHover = _hoverKey == "prev", nHover = _hoverKey == "next";
                DrawIslandGlassCircle(g, prevR, pHover, _pressedKey == "prev");
                DrawPrevIcon(g, prevR, CardIcon(pHover ? 255 : 242));
                DrawIslandGlassCircle(g, nextR, nHover, _pressedKey == "next");
                DrawNextIcon(g, nextR, CardIcon(nHover ? 255 : 242));
                // 播放主按钮
                bool plHover = _hoverKey == "play", plPressed = _pressedKey == "play";
                RectangleF plDraw = playR;
                if (plHover) plDraw.Inflate(1.5f * s, 1.5f * s);
                if (plPressed) plDraw.Inflate(-1f * s, -1f * s);
                using (SolidBrush ds = new SolidBrush(Color.FromArgb(_lightText ? 76 : 30, 0, 0, 0)))
                    g.FillEllipse(ds, plDraw.X, plDraw.Y + 2.2f * s, plDraw.Width, plDraw.Height);
                using (SolidBrush glowB = new SolidBrush(A(Accent, _lightText ? 66 : 42)))
                    g.FillEllipse(glowB, plDraw.X - 2.6f * s, plDraw.Y - 2.2f * s, plDraw.Width + 5.2f * s, plDraw.Height + 5.2f * s);
                Color p1 = plHover ? Tint(Accent, Color.White, 0.24f) : Tint(Accent, Color.White, 0.10f);
                Color p2 = Tint(Accent, Color.Black, 0.08f);
                using (LinearGradientBrush pb = new LinearGradientBrush(new RectangleF(plDraw.X, plDraw.Y, plDraw.Width, plDraw.Height), p1, p2, 90f))
                    g.FillEllipse(pb, plDraw.X, plDraw.Y, plDraw.Width, plDraw.Height);
                using (Pen ring = new Pen(Color.FromArgb(118, 255, 255, 255), 1f))
                    g.DrawEllipse(ring, plDraw.X + 0.5f, plDraw.Y + 0.5f, plDraw.Width - 1f, plDraw.Height - 1f);
                DrawPlayPause(g, plDraw, sn.Playing, Color.White, s);

                if (interactive)
                {
                    AddHit("menu", menuR);
                    AddHit("prev", prevR);
                    AddHit("play", playR);
                    AddHit("next", nextR);
                }
            }

            // 进度条 + 时间
            float progY = 80f * s;
            if (has && sn.DurationMs > 0)
                DrawIslandProgress(g, new RectangleF(pad, progY, W - pad * 2f, 4f * s), sn, s, interactive);

            // 细分隔线
            float divY = 106f * s;
            RectangleF div = new RectangleF(pad, divY, W - pad * 2f, 1f);
            Color hair = _lightText ? Color.FromArgb(58, 255, 255, 255) : Color.FromArgb(36, 15, 23, 42);
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(div.X, div.Y - 1f, div.Width, 3f), Color.FromArgb(0, hair), hair, 0f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { Color.FromArgb(0, hair), hair, Color.FromArgb(0, hair) };
                cb.Positions = new float[] { 0f, 0.5f, 1f };
                lb.InterpolationColors = cb;
                g.FillRectangle(lb, div);
            }

            // v18.53：底部「收起至」切换（任务栏胶囊 / 悬浮球），即使无歌词/未匹配也始终显示
            DrawIslandFooter(g, W, H, cfg, s, interactive);

            // 多行歌词
            float lyrTop = 112f * s;
            float lyrBottom = H - 48f * s;
            float lyrH = Math.Max(50f * s, lyrBottom - lyrTop);
            float lyrW = W - pad * 2f;
            if (!has)
            {
                DrawIslandIdleBody(g, new RectangleF(pad, lyrTop, lyrW, lyrH), s);
                return;
            }
            // v18.68.3：歌词区中央叠一层柔和暗角，压住壁纸的亮色纹理，让当前句与上下句都更清晰
            if (_lightText)
            {
                RectangleF vr = new RectangleF(pad - 18f * s, lyrTop - 2f * s, lyrW + 36f * s, lyrH + 6f * s);
                using (GraphicsPath vp = new GraphicsPath())
                {
                    vp.AddEllipse(vr);
                    using (PathGradientBrush pgb = new PathGradientBrush(vp))
                    {
                        pgb.CenterPoint = new PointF(W / 2f, lyrTop + lyrH * 0.5f);
                        pgb.CenterColor = Color.FromArgb(92, 2, 6, 16);
                        pgb.SurroundColors = new Color[] { Color.FromArgb(0, 2, 6, 16) };
                        g.FillPath(pgb, vp);
                    }
                }
            }
            if (!view.HasDoc)
            {
                string msg = view.StateText ?? "正在匹配歌词…";
                if (msg == "未找到匹配歌词") msg = "未找到匹配歌词\n右键可重新匹配歌词或指定本地 .lrc 目录";
                Color msgCol = _lightText ? Color.FromArgb(240, 242, 246, 252) : CardSub();
                string[] msgLines = msg.Split(new char[] { '\n' });
                float mlh = 22f * s;
                float mY0 = lyrTop + lyrH / 2f - mlh * msgLines.Length / 2f;
                for (int mi = 0; mi < msgLines.Length; mi++)
                    DrawGdiCardText(g, msgLines[mi], IslandGdiFont(_fIslandArtist), msgCol, new RectangleF(pad, mY0 + mi * mlh, lyrW, mlh), StringAlignment.Center, s, 72, true);
                return;
            }
            LyricsDocument doc = _lyricsState != null ? _lyricsState.Doc : null;
            if (doc == null || doc.Lines.Count == 0) return;
            int curIdx = view.HasLine ? view.Index : -1;
            int centerIdx = (curIdx >= 0 ? curIdx : 0) + _panelOffset;
            if (centerIdx < 0) centerIdx = 0;
            if (centerIdx >= doc.Lines.Count) centerIdx = doc.Lines.Count - 1;

            int rows = 5;
            float rowH = lyrH / rows;
            int first = centerIdx - rows / 2;
            StringAlignment al = AlignToSf(cfg.Align);
            for (int row = 0; row < rows; row++)
            {
                int idx = first + row;
                RectangleF slot = new RectangleF(pad, lyrTop + row * rowH, lyrW, rowH);
                if (idx < 0 || idx >= doc.Lines.Count)
                {
                    if (idx < 0 && row == 0 && view.IsIntro)
                        DrawIslandText(g, view.Text ?? "", _fIslandLine, _lightText ? Color.FromArgb(176, 235, 240, 248) : Color.FromArgb(150, 30, 41, 59), slot, al, s, 54);
                    continue;
                }
                LyricLine ll = doc.Lines[idx];
                int dist = Math.Abs(idx - centerIdx);
                bool isCenter = idx == centerIdx;
                if (isCenter)
                {
                    bool isCurrent = idx == curIdx && view.HasLine;
                    bool showAux = cfg.ShowAux && !string.IsNullOrEmpty(ll.Aux);
                    if (isCurrent)
                    {
                        RectangleF curR = showAux ? new RectangleF(slot.X, slot.Y, slot.Width, rowH * 0.62f) : new RectangleF(slot.X, slot.Y, slot.Width, rowH);
                        Color centerRest = _lightText ? Color.FromArgb(252, 246, 248, 252) : Color.FromArgb(234, 30, 41, 59);
                        Font lyricGdi = _gdiIslandLyric != null ? _gdiIslandLyric : _gdiCardLyric;
                        if (lyricGdi != null)
                        {
                            Color played = CardPlayed();
                            DrawGdiCardLyricFill(g, ll.Text, lyricGdi, curR, view.Progress, view.ScrollProgress, played, Tint(played, Color.White, 0.24f), centerRest, al, s, _lightText);
                        }
                        else DrawLyricFill(g, ll.Text, showAux ? _fIslandLyricAux : _fIslandLyric, curR, view.Progress, view.ScrollProgress, CardPlayed(), centerRest, al, s, true, false);
                        if (showAux)
                            DrawIslandText(g, ll.Aux, _fAux, CardAux(), new RectangleF(slot.X, slot.Y + rowH * 0.64f, slot.Width, rowH * 0.34f), al, s, 70);
                    }
                    else
                    {
                        Color c = _lightText ? Color.FromArgb(246, 244, 247, 252) : Color.FromArgb(236, 30, 41, 59);
                        DrawIslandText(g, ll.Text, _fIslandLyric, c, slot, al, s, 92);
                    }
                }
                else
                {
                    int alpha = dist == 1 ? 228 : 136;
                    Color col = _lightText ? Color.FromArgb(alpha, 240, 244, 251) : Color.FromArgb(alpha, 30, 41, 59);
                    DrawIslandText(g, ll.Text, _fIslandLine, col, slot, al, s, dist == 1 ? 78 : 56);
                }
                if (interactive) AddPanelLineHit(idx, slot);
            }

            if (_panelOffset != 0)
            {
                RectangleF tip = new RectangleF(W - pad - 106f * s, lyrTop + 2f * s, 104f * s, 20f * s);
                using (GraphicsPath tp = GlassUi.Round(tip, 10f * s))
                using (SolidBrush tb = new SolidBrush(_lightText ? Color.FromArgb(58, 255, 255, 255) : Color.FromArgb(58, 15, 23, 42)))
                    g.FillPath(tb, tp);
                DrawGdiCardText(g, "浏览中 · 滚轮复位", IslandGdiFont(_fIslandTime), CardSub(), tip, StringAlignment.Center, s, 60, true);
            }
        }

        // ───────────────────────── 鼠标与菜单交互 ─────────────────────────

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _mouseIn = true;
            _forceAnim = true;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!_dragging)
            {
                _mouseIn = false;
                _hoverKey = "";
                _forceAnim = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragLocked()) return;

            if (_down && _pressedKey.Length == 0)
            {
                int dx = Math.Abs(Cursor.Position.X - _downCursor.X);
                int dy = Math.Abs(Cursor.Position.Y - _downCursor.Y);
                if (!_dragging && (dx > 4 || dy > 4)) { _dragging = true; _ballClickCandidate = false; _openClickCandidate = false; }
                if (_dragging)
                {
                    int nx = _startX + (Cursor.Position.X - _downCursor.X);
                    int ny = _startY + (Cursor.Position.Y - _downCursor.Y);
                    UpdateDragPosition(nx, ny);
                    return;
                }
            }
            if (_seekDrag)
            {
                _seekPreviewMs = SeekFromX(e.X);
                Render(true);
                return;
            }
            string hk = HitAt(e.Location);
            if (hk != _hoverKey)
            {
                _hoverKey = hk;
                _forceAnim = true;
                Render(true);
            }
        }

        private bool _dragLocked()
        {
            return _mode == "floating" && EnsureCfg().Locked && !_tempMoveUnlock;
        }

        /// <summary>
        /// 鼠标穿透（锁定）状态下，按住 Alt 并把光标移到悬浮歌词上时临时去掉 WS_EX_TRANSPARENT，
        /// 让歌词仍可直接拖动到桌面任意位置；松手或拖完自动恢复鼠标穿透。
        /// </summary>
        private void UpdateLockedMoveUnlock(TaskbarLyricsConfig cfg, string mode)
        {
            bool altDown = (GetAsyncKeyState(0x12) & 0x8000) != 0;
            bool lbDown = (GetAsyncKeyState(0x01) & 0x8000) != 0;
            if (!altDown) _altMoveSuppressed = false;
            bool floating = string.Equals(mode, "floating", StringComparison.OrdinalIgnoreCase);
            Point cp = Cursor.Position;
            bool inside = _curW > 0 && _curH > 0 && cp.X >= _curX && cp.X <= _curX + _curW && cp.Y >= _curY && cp.Y <= _curY + _curH;
            bool want = floating && cfg != null && cfg.Locked
                && ((altDown && !_altMoveSuppressed && (inside || _dragging)) || (_dragging && lbDown));
            if (!lbDown && _dragging && !want)
            {
                // 极少数情况下松开鼠标的瞬间已切回穿透、收不到 MouseUp：兜底清掉拖动状态并保存位置
                _dragging = false;
                _down = false;
                _seekDrag = false;
                try { _state.SaveConfig(); } catch { }
                _forceAnim = true;
            }
            if (want == _tempMoveUnlock) return;
            _tempMoveUnlock = want;
            try { Cursor = want ? Cursors.SizeAll : Cursors.Default; } catch { }
            _mouseIn = want;
            if (!want) { _hoverKey = ""; _pressedKey = ""; }
            ApplyClickThrough(floating && cfg != null && cfg.Locked && !_tempMoveUnlock);
            _forceAnim = true;
        }

        private void CaptureIslandDragAnchor()
        {
            _dragIslandAnchorValid = false;
            if (_mode != "floating") return;
            TaskbarLyricsConfig c = EnsureCfg();
            if (!IsIslandPanelCfg(c)) return;
            Rectangle exp, col;
            GetIslandRects(c, out exp, out col);
            _dragIslandAnchorX = col.X;
            _dragIslandAnchorY = col.Y;
            _dragIslandAnchorValid = true;
        }

        private void UpdateDragPosition(int nx, int ny)
        {
            TaskbarLyricsConfig cfg = EnsureCfg();
            if (_mode == "embedded")
            {
                Rectangle tb = GetTaskbarRect();
                if (tb.Width > 80)
                {
                    int minX = tb.Left + 4;
                    int maxX = tb.Right - _curW - 4;
                    if (maxX < minX) maxX = minX;
                    if (nx < minX) nx = minX;
                    if (nx > maxX) nx = maxX;
                    ny = _curY;
                }
                cfg.EmbeddedX = nx;
                _forceAnim = true;
                Render(true);
            }
            else if (_mode == "floating")
            {
                TaskbarLyricsConfig bcfg = EnsureCfg();
                Rectangle vsc = SystemInformation.VirtualScreen;
                if (IsIslandPanelCfg(bcfg) && TaskbarLyricsConfig.NormalizeIslandCollapse(bcfg.IslandCollapse) == "ball")
                {
                    // v18.53：悬浮球模式——拖动收起球移动球位；拖动展开卡片时同步移动球的锚点
                    int d = (int)Math.Round(IslandBallSize * _scale);
                    int bx, by;
                    if (_dragIslandAnchorValid)
                    {
                        bx = _dragIslandAnchorX + (Cursor.Position.X - _downCursor.X);
                        by = _dragIslandAnchorY + (Cursor.Position.Y - _downCursor.Y);
                    }
                    else { bx = nx; by = ny; }
                    if (bx < vsc.Left + 4) bx = vsc.Left + 4;
                    if (bx > vsc.Right - d - 4) bx = vsc.Right - d - 4;
                    if (by < vsc.Top + 4) by = vsc.Top + 4;
                    if (by > vsc.Bottom - d - 4) by = vsc.Bottom - d - 4;
                    bcfg.BallX = bx;
                    bcfg.BallY = by;
                    _lastSig = "";
                    _forceAnim = true;
                    Render(true);
                    return;
                }
                if (IsIslandPanelCfg(bcfg) && TaskbarLyricsConfig.NormalizeIslandCollapse(bcfg.IslandCollapse) == "taskbar")
                {
                    // v18.69：胶囊与展开面板都可自由拖到桌面任意位置（X/Y 同时保存，不再限制在任务栏横轴）
                    int cw = (int)Math.Round(IslandPillW * _scale), ch = (int)Math.Round(IslandPillH * _scale);
                    if (cw > vsc.Width - 8) cw = Math.Max(120, vsc.Width - 8);
                    if (ch > vsc.Height - 8) ch = Math.Max(28, vsc.Height - 8);
                    int px, py;
                    if (_dragIslandAnchorValid)
                    {
                        px = _dragIslandAnchorX + (Cursor.Position.X - _downCursor.X);
                        py = _dragIslandAnchorY + (Cursor.Position.Y - _downCursor.Y);
                    }
                    else { px = nx; py = ny; }
                    if (px < vsc.Left + 4) px = vsc.Left + 4;
                    if (px > vsc.Right - cw - 4) px = vsc.Right - cw - 4;
                    if (py < vsc.Top + 4) py = vsc.Top + 4;
                    if (py > vsc.Bottom - ch - 4) py = vsc.Bottom - ch - 4;
                    bcfg.IslandTaskbarX = px;
                    bcfg.IslandTaskbarY = py;
                    _lastSig = "";
                    _forceAnim = true;
                    Render(true);
                    return;
                }
                Rectangle vs = SystemInformation.VirtualScreen;
                if (nx < vs.Left - _curW + 70) nx = vs.Left - _curW + 70;
                if (nx > vs.Right - 70) nx = vs.Right - 70;
                if (ny < vs.Top - 10) ny = vs.Top - 10;
                if (ny > vs.Bottom - 30) ny = vs.Bottom - 30;
                if (IsIslandPanelCfg(cfg))
                {
                    Rectangle work = Screen.PrimaryScreen.WorkingArea;
                    int ew = (int)Math.Round(IslandExpandedW * _scale), eh = (int)Math.Round(IslandExpandedH * _scale);
                    int maxY = work.Bottom - eh - (int)Math.Round(12f * _scale);
                    if (nx < work.Left) nx = work.Left;
                    if (nx > work.Right - ew) nx = work.Right - ew;
                    if (nx < work.Left) nx = work.Left;
                    if (ny < work.Top + 8) ny = work.Top + 8;
                    if (ny > maxY) ny = maxY;
                }
                cfg.FloatX = nx;
                cfg.FloatY = ny;
                _lastSig = "";
                _forceAnim = true;
                Render(true);
            }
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

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            _mouseIn = true;
            if (_dragLocked()) return;
            if (_tempMoveUnlock && _mode == "floating")
            {
                // Alt 临时解除鼠标穿透：优先作为拖动把手，避免误触歌词条上的播放按钮
                _pressedKey = "";
                _hoverKey = "";
                _down = true;
                _dragging = false;
                _seekDrag = false;
                _openClickCandidate = false;
                _ballClickCandidate = false;
                _downPoint = e.Location;
                _downCursor = Cursor.Position;
                _startX = _curX;
                _startY = _curY;
                CaptureIslandDragAnchor();
                return;
            }
            string hk = HitAt(e.Location);
            _openClickCandidate = false;
            // v18.60：收起为悬浮球时，按下球体先作为可拖动/可点击的候选；松开未拖动则展开面板
            // v18.57：任务栏胶囊同样支持按住拖动（沿任务栏左右移动），松开未拖动则展开面板
            if (hk == "island" && _islandTarget < 0.5f && _islandT < 0.5f)
            {
                TaskbarLyricsConfig bcfg = EnsureCfg();
                if (IsIslandPanelCfg(bcfg))
                {
                    _pressedKey = "";
                    _hoverKey = "island";
                    _down = true;
                    _dragging = false;
                    _ballClickCandidate = true;
                    _downPoint = e.Location;
                    _downCursor = Cursor.Position;
                    _startX = _curX;
                    _startY = _curY;
                    return;
                }
            }
            if (hk == "open" && _mode == "embedded")
            {
                // 内嵌媒体卡：整卡可点击弹出/收起迷你播放器卡片，按住移动超过阈值则改为拖动停靠
                _pressedKey = "";
                _hoverKey = "open";
                _down = true;
                _dragging = false;
                _openClickCandidate = true;
                _downPoint = e.Location;
                _downCursor = Cursor.Position;
                _startX = _curX;
                _startY = _curY;
                CaptureIslandDragAnchor();
                return;
            }
            if (hk == "progress")
            {
                _seekDrag = true;
                _seekPreviewMs = SeekFromX(e.X);
                _forceAnim = true;
                Render(true);
                return;
            }
            if (hk.Length > 0)
            {
                _pressedKey = hk;
                _hoverKey = hk;
                _forceAnim = true;
                Render(true);
                return;
            }
            // 空白区域/歌词文本区域按下：可作为拖动把手（悬浮与内嵌均可拖动；Dock/沉浸固定）
            if (_mode == "floating" || _mode == "embedded")
            {
                _down = true;
                _pressedKey = "";
                _dragging = false;
                _downPoint = e.Location;
                _downCursor = Cursor.Position;
                _startX = _curX;
                _startY = _curY;
                CaptureIslandDragAnchor();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right)
            {
                if (!_dragLocked()) ShowContextMenu(Cursor.Position);
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            if (_seekDrag)
            {
                long target = SeekFromX(e.X);
                _seekDrag = false;
                _seekPreviewMs = -1;
                if (target > 0) { try { TaskbarMediaMonitor.TrySeek(target); } catch { } }
                _forceAnim = true;
                Render(true);
                return;
            }
            if (_dragging)
            {
                _dragging = false;
                _down = false;
                _ballClickCandidate = false;
                _openClickCandidate = false;
                // 拖动结束后若仍按着 Alt，不立刻再次进入临时解锁；等松开 Alt 后下次按住才重新生效
                _altMoveSuppressed = true;
                try { _state.SaveConfig(); } catch { }
                _forceAnim = true;
                Render(true);
                return;
            }
            _down = false;
            if (_openClickCandidate)
            {
                _openClickCandidate = false;
                if (HitAt(e.Location) == "open") ToggleLyricsPopup();
                return;
            }
            if (_ballClickCandidate)
            {
                _ballClickCandidate = false;
                if (HitAt(e.Location) == "island") ExpandIsland();
                return;
            }
            string was = _pressedKey;
            _pressedKey = "";
            if (was.Length > 0 && HitAt(e.Location) == was)
                ExecuteAction(was);
            else if (was.Length > 0)
                Render(true);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_mode != "floating") return;
            TaskbarLyricsConfig cfg = EnsureCfg();
            if (TaskbarLyricsConfig.NormalizeFloatStyle(cfg.FloatStyle) != "panel") return;
            if (_islandTarget < 0.5f || _islandT < 0.8f) return;
            if (_lyricsState == null || _lyricsState.Doc == null || _lyricsState.Doc.Lines.Count == 0) return;
            int dir = e.Delta > 0 ? -1 : 1;
            _panelOffset += dir;
            int maxUp = 0, maxDown = 0;
            LyricView v = BuildLyricView(cfg);
            int cur = v.HasLine ? v.Index : 0;
            maxUp = -cur;
            maxDown = _lyricsState.Doc.Lines.Count - 1 - cur;
            if (_panelOffset < maxUp) _panelOffset = maxUp;
            if (_panelOffset > maxDown) _panelOffset = maxDown;
            _panelScrollAt = DateTime.UtcNow;
            _forceAnim = true;
            Render(true);
        }

        // ───────────────────────── 内嵌媒体卡点击弹窗（深色液态玻璃迷你播放器） ─────────────────────────

        private string[] PopupLyricLines(TaskbarLyricsConfig cfg, out float progress, out float spanMs)
        {
            progress = -1f;
            spanMs = 0f;
            string[] res = new string[] { "", "", "" };
            try
            {
                TaskbarMediaSnapshot sn = _snap ?? TaskbarMediaSnapshot.Empty;
                if (!sn.HasSession) return res;
                LyricView v = BuildLyricView(cfg);
                LyricsFetchState st = _lyricsState;
                if (v.HasDoc && st != null && st.Doc != null && st.Doc.Lines != null && st.Doc.Lines.Count > 0)
                {
                    LyricsDocument doc = st.Doc;
                    long posMs = v.NowMs + (cfg != null ? cfg.OffsetMs : 0);
                    int idx = doc.FindIndex(posMs);
                    if (idx < 0)
                    {
                        // 前奏阶段：中间显示前奏提示，下方预告第一句
                        string first = "";
                        for (int i = 0; i < doc.Lines.Count; i++)
                        {
                            string tx = (doc.Lines[i].Text ?? "").Trim();
                            if (tx.Length > 0) { first = tx; break; }
                        }
                        res[1] = "♪ 前奏";
                        res[2] = first;
                        return res;
                    }
                    if (idx >= doc.Lines.Count) idx = doc.Lines.Count - 1;
                    LyricLine cur = doc.Lines[idx];
                    string curText = (cur.Text ?? "").Trim();
                    bool hasOwnText = curText.Length > 0;
                    if (!hasOwnText)
                    {
                        for (int i = idx - 1; i >= 0; i--)
                        {
                            string tx = (doc.Lines[i].Text ?? "").Trim();
                            if (tx.Length > 0) { curText = tx; break; }
                        }
                    }
                    // 当前句逐字填充进度：与内嵌任务栏卡片同源（本句开始到结束的线性进度），并随弹窗帧率平滑外推
                    if (hasOwnText && cfg != null && cfg.SimulateChar)
                    {
                        spanMs = Math.Max(300, cur.EndMs - cur.TimeMs);
                        progress = TaskbarLyricsLibrary.LineProgress(cur, posMs);
                    }
                    string prevText = "";
                    for (int i = idx - 1; i >= 0; i--)
                    {
                        string tx = (doc.Lines[i].Text ?? "").Trim();
                        if (tx.Length > 0 && tx != curText) { prevText = tx; break; }
                    }
                    string nextText = "";
                    for (int i = idx + 1; i < doc.Lines.Count; i++)
                    {
                        string tx = (doc.Lines[i].Text ?? "").Trim();
                        if (tx.Length > 0 && tx != curText) { nextText = tx; break; }
                    }
                    res[0] = prevText;
                    res[1] = curText.Length > 0 ? curText : "♪";
                    res[2] = nextText;
                    return res;
                }
                string state = (v.StateText ?? "").Trim();
                if (state.Length > 0 && state != "暂无播放") res[1] = state;
                else res[1] = "暂无歌词";
                return res;
            }
            catch { res[1] = "暂无歌词"; progress = -1f; spanMs = 0f; return res; }
        }

        private void ToggleLyricsPopup()
        {
            try
            {
                TaskbarLyricsConfig cfg = EnsureCfg();
                if (!string.Equals(_mode, "embedded", StringComparison.OrdinalIgnoreCase)) return;
                if (_curW <= 0 || _curH <= 0) return;
                if (_lyricsPopupOpen) { CloseLyricsPopup(); return; }
                if (_lyricsPopup == null)
                {
                    _lyricsPopup = new TaskbarLyricsPopup(
                        delegate(string key)
                        {
                            if (key == "open") { ExecuteAction("open"); CloseLyricsPopup(); }
                            else ExecuteAction(key);
                        },
                        delegate(long ms)
                        {
                            try { TaskbarMediaMonitor.TrySeek(ms); } catch { }
                            _posBaseMs = ms;
                            _posBaseTick = Environment.TickCount;
                        },
                        delegate { OpenSystemVolumeMixer(); },
                        delegate { ShowFavoritesWindow(); });
                }
                Rectangle anchor = new Rectangle(_curX, _curY, _curW, _curH);
                _lyricsPopupOpen = true;
                _lyricsPopup.SetAnchor(anchor);
                float popProgress; float popSpan;
                string[] popLines = PopupLyricLines(cfg, out popProgress, out popSpan);
                _lyricsPopup.UpdateState(cfg, _snap, _cover, _accent, _scale, popLines, CurrentPositionMs(), popProgress, popSpan);
                _lyricsPopup.ShowPopup(anchor, _scale);
                _popupPrevLBtn = (GetAsyncKeyState(0x01) & 0x8000) != 0;
                _popupPrevEsc = (GetAsyncKeyState(0x1B) & 0x8000) != 0;
            }
            catch { }
        }

        private void CloseLyricsPopup()
        {
            _lyricsPopupOpen = false;
            try { if (_lyricsPopup != null) _lyricsPopup.HidePopup(); } catch { }
        }

        private void CloseLyricsPopupImmediate()
        {
            _lyricsPopupOpen = false;
            _popupPrevLBtn = false;
            _popupPrevEsc = false;
            try { if (_lyricsPopup != null) _lyricsPopup.Hide(); } catch { }
        }

        /// <summary>打开「我的收藏」玻璃面板（点击空态星标 / 右键星标 / 空闲时左键星标）。</summary>
        private void ShowFavoritesWindow()
        {
            try
            {
                if (_favoritesForm != null && !_favoritesForm.IsDisposed)
                {
                    if (_favoritesForm.Visible)
                    {
                        _favoritesForm.Activate();
                        _favoritesForm.BringToFront();
                        return;
                    }
                    try { _favoritesForm.Dispose(); } catch { }
                    _favoritesForm = null;
                }
                CloseLyricsPopupImmediate();
                MediaFavoritesForm f = new MediaFavoritesForm(_accent);
                _favoritesForm = f;
                Rectangle anchor = (_hasLayout && _curW > 0)
                    ? new Rectangle(_curX, _curY, _curW, _curH)
                    : new Rectangle(Cursor.Position.X - 120, Cursor.Position.Y, 240, 40);
                f.PlaceNear(anchor);
                f.FormClosed += delegate { if (ReferenceEquals(_favoritesForm, f)) _favoritesForm = null; };
                f.Show();
                f.Activate();
            }
            catch { }
        }

        private void UpdateLyricsPopup(TaskbarLyricsConfig cfg)
        {
            if (_lyricsPopup == null) return;
            bool ldown = (GetAsyncKeyState(0x01) & 0x8000) != 0;
            bool esc = (GetAsyncKeyState(0x1B) & 0x8000) != 0;
            bool lEdge = ldown && !_popupPrevLBtn;
            bool escEdge = esc && !_popupPrevEsc;
            _popupPrevLBtn = ldown;
            _popupPrevEsc = esc;
            if (!_lyricsPopupOpen)
            {
                if (_lyricsPopup.Visible && !_lyricsPopup.IsOpen) { /* 关闭动画由弹窗自身计时器收尾 */ }
                return;
            }
            if (!string.Equals(_mode, "embedded", StringComparison.OrdinalIgnoreCase) || !_hasLayout || _curW <= 0 || _curH <= 0)
            {
                CloseLyricsPopup();
                return;
            }
            Point cp = Cursor.Position;
            Rectangle pb = _lyricsPopup.WindowBounds;
            bool inPopup = _lyricsPopup.Visible && pb.Width > 0 && pb.Contains(cp);
            bool inCard = cp.X >= _curX && cp.X < _curX + _curW && cp.Y >= _curY && cp.Y < _curY + _curH;
            if (escEdge || (lEdge && !inPopup && !inCard))
            {
                CloseLyricsPopup();
                return;
            }
            Rectangle anchor = new Rectangle(_curX, _curY, _curW, _curH);
            _lyricsPopup.SetAnchor(anchor);
            float popProgress; float popSpan;
            string[] popLines = PopupLyricLines(cfg, out popProgress, out popSpan);
            _lyricsPopup.UpdateState(cfg, _snap, _cover, _accent, _scale, popLines, CurrentPositionMs(), popProgress, popSpan);
        }

        private void OpenSystemVolumeMixer()
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("sndvol.exe") { UseShellExecute = true });
            }
            catch
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:apps-volume") { UseShellExecute = true }); }
                catch { }
            }
        }

        private void ExecuteAction(string key)
        {
            try
            {
                if (key == "prev") TaskbarMediaMonitor.TrySkipPrevious();
                else if (key == "next") TaskbarMediaMonitor.TrySkipNext();
                else if (key == "play") TaskbarMediaMonitor.TryTogglePlayPause();
                else if (key == "island") ExpandIsland();
                else if (key == "collapse:taskbar" || key == "collapse:ball")
                {
                    // v18.56：面板底部一键切换收起形态；已选中的形态直接平滑弹簧收起，切换形态时立即切换并保存
                    TaskbarLyricsConfig cfg = EnsureCfg();
                    string oldChoice = TaskbarLyricsConfig.NormalizeIslandCollapse(cfg.IslandCollapse);
                    string newChoice = TaskbarLyricsConfig.NormalizeIslandCollapse(key == "collapse:ball" ? "ball" : "taskbar");
                    cfg.IslandCollapse = newChoice;
                    _down = false;
                    _dragging = false;
                    _ballClickCandidate = false;
                    CollapseIsland();
                    _lastSig = "";
                    _forceAnim = true;
                    try { _timer.Interval = 16; } catch { }
                    try { _state.SaveConfig(); } catch { }
                    try { _state.RaiseChanged(); } catch { }
                    if (oldChoice != newChoice)
                    {
                        // 形态切换时收起目标锚点不同，直接复位到新形态，避免面板先横跳再收缩
                        _islandModeKey = "";
                        Render(true);
                    }
                    else
                    {
                        // 同形态收起：保留弹簧动画，让面板平滑收回到任务栏胶囊 / 悬浮球
                        Render(true);
                    }
                    return;
                }
                else if (key == "menu") ShowContextMenu(Cursor.Position);
                else if (key == "embed")
                {
                    TaskbarLyricsConfig cfg = EnsureCfg();
                    cfg.Mode = "embedded";
                    cfg.Locked = false;
                    _state.SaveConfig();
                    try { _state.RaiseChanged(); } catch { }
                    _forceAnim = true;
                    Render(true);
                }
                else if (key == "open")
                {
                    bool ok = false;
                    try { ok = TaskbarMediaMonitor.TryActivateCurrentPlayer(); } catch { }
                    if (!ok && OpenMainRequested != null) OpenMainRequested();
                }
                else if (key.StartsWith("line:", StringComparison.Ordinal))
                {
                    int idx;
                    if (int.TryParse(key.Substring(5), out idx) && _lyricsState != null && _lyricsState.Doc != null
                        && idx >= 0 && idx < _lyricsState.Doc.Lines.Count)
                    {
                        TaskbarLyricsConfig cfg = EnsureCfg();
                        long target = _lyricsState.Doc.Lines[idx].TimeMs - cfg.OffsetMs;
                        if (target < 0) target = 0;
                        TaskbarMediaMonitor.TrySeek(target);
                        _panelOffset = 0;
                    }
                }
            }
            catch { }
            _forceAnim = true;
            Render(true);
        }

        private void ShowContextMenu(Point p)
        {
            if (ContextMenuRequested != null) { try { ContextMenuRequested(p); } catch { } }
            else if (OpenSettingsRequested != null) { try { OpenSettingsRequested(); } catch { } }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 主程序退出时可正常销毁
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _timer.Stop(); _timer.Dispose(); } catch { }
                try { _state.Changed -= OnStateChanged; } catch { }
                try { GlassUi.AppearanceChanged -= OnAppearanceChanged; } catch { }
                try { if (_lyricsPopup != null) { _lyricsPopup.Dispose(); _lyricsPopup = null; } } catch { }
                try { if (_favoritesForm != null) { _favoritesForm.Dispose(); _favoritesForm = null; } } catch { }
                ClearCover();
                DisposeFonts();
                try { if (_islandTransBmp != null) { _islandTransBmp.Dispose(); _islandTransBmp = null; } } catch { }
                try { if (_islandIdleStaticBmp != null) { _islandIdleStaticBmp.Dispose(); _islandIdleStaticBmp = null; } } catch { }
                UnregisterAppBar();
            }
            base.Dispose(disposing);
        }
    }
}
