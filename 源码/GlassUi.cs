using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PeripheralBattery
{
    /// <summary>一套主题色：决定主色渐变、图标底色、开关与极光背景色团。</summary>
    public sealed class GlassTheme
    {
        public string Key;
        public string Name;
        public Color Primary;
        public Color PrimaryDeep;
        public Color PrimaryLight;
        public Color PrimarySecond;
        public Color Soft;
        public Color Aurora1;
        public Color Aurora2;
        public Color Aurora3;
        public Color Aurora4;
    }

    /// <summary>
    /// 苹果液态玻璃（Liquid Glass）绘制辅助：磨砂背景、圆角玻璃面板、渐变高光描边、柔和投影、主题与自定义背景。
    /// </summary>
    public static class GlassUi
    {
        public static readonly Color Ink = Color.FromArgb(255, 15, 23, 42);
        public static readonly Color InkSoft = Color.FromArgb(255, 51, 65, 85);
        public static readonly Color Muted = Color.FromArgb(255, 92, 108, 130);
        public static readonly Color Green = Color.FromArgb(255, 22, 163, 74);
        public static readonly Color GreenDeep = Color.FromArgb(255, 10, 132, 61);
        public static readonly Color Blue = Color.FromArgb(255, 37, 99, 235);
        public static readonly Color Red = Color.FromArgb(255, 220, 38, 38);
        public static readonly Color Amber = Color.FromArgb(255, 217, 119, 6);

        public static readonly GlassTheme[] Themes = new GlassTheme[]
        {
            new GlassTheme { Key = "blue", Name = "冰川蓝",
                Primary = Color.FromArgb(255, 10, 132, 255), PrimaryDeep = Color.FromArgb(255, 29, 78, 216),
                PrimaryLight = Color.FromArgb(255, 147, 197, 253), PrimarySecond = Color.FromArgb(255, 0, 199, 190),
                Soft = Color.FromArgb(255, 219, 234, 254),
                Aurora1 = Color.FromArgb(86, 56, 189, 248), Aurora2 = Color.FromArgb(76, 167, 139, 250),
                Aurora3 = Color.FromArgb(78, 125, 211, 252), Aurora4 = Color.FromArgb(58, 244, 114, 182) },
            new GlassTheme { Key = "green", Name = "极光绿",
                Primary = Color.FromArgb(255, 16, 185, 129), PrimaryDeep = Color.FromArgb(255, 5, 130, 95),
                PrimaryLight = Color.FromArgb(255, 167, 243, 208), PrimarySecond = Color.FromArgb(255, 132, 204, 22),
                Soft = Color.FromArgb(255, 209, 250, 229),
                Aurora1 = Color.FromArgb(84, 52, 211, 153), Aurora2 = Color.FromArgb(74, 163, 230, 53),
                Aurora3 = Color.FromArgb(74, 45, 212, 191), Aurora4 = Color.FromArgb(52, 250, 204, 21) },
            new GlassTheme { Key = "purple", Name = "星河紫",
                Primary = Color.FromArgb(255, 139, 92, 246), PrimaryDeep = Color.FromArgb(255, 109, 40, 217),
                PrimaryLight = Color.FromArgb(255, 196, 181, 253), PrimarySecond = Color.FromArgb(255, 236, 72, 153),
                Soft = Color.FromArgb(255, 237, 233, 254),
                Aurora1 = Color.FromArgb(88, 139, 92, 246), Aurora2 = Color.FromArgb(76, 236, 72, 153),
                Aurora3 = Color.FromArgb(74, 99, 102, 241), Aurora4 = Color.FromArgb(56, 192, 132, 252) },
            new GlassTheme { Key = "pink", Name = "樱霞粉",
                Primary = Color.FromArgb(255, 236, 72, 153), PrimaryDeep = Color.FromArgb(255, 190, 24, 93),
                PrimaryLight = Color.FromArgb(255, 251, 207, 232), PrimarySecond = Color.FromArgb(255, 251, 146, 60),
                Soft = Color.FromArgb(255, 252, 231, 243),
                Aurora1 = Color.FromArgb(86, 244, 114, 182), Aurora2 = Color.FromArgb(74, 251, 146, 60),
                Aurora3 = Color.FromArgb(72, 232, 121, 249), Aurora4 = Color.FromArgb(56, 244, 63, 94) },
            new GlassTheme { Key = "orange", Name = "落日橙",
                Primary = Color.FromArgb(255, 249, 115, 22), PrimaryDeep = Color.FromArgb(255, 194, 65, 12),
                PrimaryLight = Color.FromArgb(255, 253, 186, 116), PrimarySecond = Color.FromArgb(255, 245, 158, 11),
                Soft = Color.FromArgb(255, 255, 237, 213),
                Aurora1 = Color.FromArgb(86, 251, 146, 60), Aurora2 = Color.FromArgb(74, 245, 158, 11),
                Aurora3 = Color.FromArgb(70, 244, 63, 94), Aurora4 = Color.FromArgb(56, 234, 179, 8) },
            new GlassTheme { Key = "graphite", Name = "石墨灰",
                Primary = Color.FromArgb(255, 71, 85, 105), PrimaryDeep = Color.FromArgb(255, 30, 41, 59),
                PrimaryLight = Color.FromArgb(255, 203, 213, 225), PrimarySecond = Color.FromArgb(255, 100, 116, 139),
                Soft = Color.FromArgb(255, 226, 232, 240),
                Aurora1 = Color.FromArgb(70, 100, 116, 139), Aurora2 = Color.FromArgb(60, 148, 163, 184),
                Aurora3 = Color.FromArgb(58, 71, 85, 105), Aurora4 = Color.FromArgb(44, 203, 213, 225) }
        };

        public static GlassTheme Current = Themes[0];
        public static string BackgroundFile = "";
        /// <summary>主题色或自定义背景变化时触发，所有已打开的窗口据此刷新背景缓存并重绘。</summary>
        public static event Action AppearanceChanged;

        public static GlassTheme FindTheme(string key)
        {
            if (!string.IsNullOrEmpty(key))
            {
                for (int i = 0; i < Themes.Length; i++)
                    if (string.Equals(Themes[i].Key, key, StringComparison.OrdinalIgnoreCase)) return Themes[i];
            }
            return Themes[0];
        }

        public static string BackgroundPath
        {
            get
            {
                if (string.IsNullOrEmpty(BackgroundFile)) return "";
                try
                {
                    if (Path.IsPathRooted(BackgroundFile)) return BackgroundFile;
                    return Path.Combine(AppPaths.DataDir, BackgroundFile);
                }
                catch { return ""; }
            }
        }

        public static bool HasCustomBackground
        {
            get
            {
                try
                {
                    string p = BackgroundPath;
                    return !string.IsNullOrEmpty(p) && File.Exists(p);
                }
                catch { return false; }
            }
        }

        /// <summary>同时应用主题色与背景图配置；配置加载、用户切换主题或上传背景后调用。</summary>
        public static void ApplyAppearance(string themeKey, string backgroundFile)
        {
            Current = FindTheme(themeKey);
            BackgroundFile = backgroundFile ?? "";
            Action handler = AppearanceChanged;
            if (handler != null)
            {
                try { handler(); }
                catch { }
            }
        }

        public static void NotifyAppearanceChanged()
        {
            Action handler = AppearanceChanged;
            if (handler != null)
            {
                try { handler(); }
                catch { }
            }
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            return IconPainter.RoundedRect(r, radius);
        }

        /// <summary>把任意图片按目标比例居中裁切缩小并模糊，返回磨砂底图。</summary>
        public static Bitmap LoadImageBlur(string path, int w, int h, int blurRadius, int blurPasses)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (Image img = Image.FromStream(fs))
                {
                    Bitmap small = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(small))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        // 按目标比例居中裁切（cover）
                        double targetAspect = (double)w / h;
                        double imgAspect = (double)img.Width / img.Height;
                        RectangleF src;
                        if (imgAspect > targetAspect)
                        {
                            float cw = (float)(img.Height * targetAspect);
                            src = new RectangleF((img.Width - cw) / 2f, 0, cw, img.Height);
                        }
                        else
                        {
                            float ch = (float)(img.Width / targetAspect);
                            src = new RectangleF(0, (img.Height - ch) / 2f, img.Width, ch);
                        }
                        g.DrawImage(img, new Rectangle(0, 0, w, h), src, GraphicsUnit.Pixel);
                    }
                    if (blurRadius <= 0 || blurPasses <= 0) return small;
                    Bitmap blurred = BoxBlur(small, blurRadius, blurPasses);
                    small.Dispose();
                    return blurred;
                }
            }
            catch { return null; }
        }

        /// <summary>读取当前桌面壁纸并生成小尺寸高斯近似模糊图，用作主窗口磨砂底图。</summary>
        public static Bitmap LoadWallpaperBlur(int w, int h)
        {
            try
            {
                string path = null;
                try { path = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", null) as string; }
                catch { }
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                return LoadImageBlur(path, w, h, 2, 2);
            }
            catch { return null; }
        }

        /// <summary>统一底图入口：优先使用用户上传的背景图（轻度磨砂保留画面细节），否则用桌面壁纸模糊版。</summary>
        public static Bitmap LoadBackdropBlur(int w, int h)
        {
            try
            {
                if (HasCustomBackground)
                {
                    // 2 倍尺寸 + 轻磨砂，放大到窗口后仍能看清用户上传的画面
                    Bitmap b = LoadImageBlur(BackgroundPath, w * 2, h * 2, 2, 1);
                    if (b != null) return b;
                }
            }
            catch { }
            return LoadWallpaperBlur(w, h);
        }

        /// <summary>截取屏幕指定区域，缩小并模糊，用于弹窗实时毛玻璃底图。</summary>
        public static Bitmap CaptureBlurredScreen(Rectangle screenRect, int smallW, int smallH, int radius, int passes)
        {
            try
            {
                if (screenRect.Width < 8 || screenRect.Height < 8) return null;
                using (Bitmap full = new Bitmap(screenRect.Width, screenRect.Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(full))
                        g.CopyFromScreen(screenRect.X, screenRect.Y, 0, 0, screenRect.Size);
                    Bitmap small = new Bitmap(smallW, smallH, PixelFormat.Format32bppArgb);
                    using (Graphics sg = Graphics.FromImage(small))
                    {
                        sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        sg.DrawImage(full, new Rectangle(0, 0, smallW, smallH), new Rectangle(0, 0, full.Width, full.Height), GraphicsUnit.Pixel);
                    }
                    Bitmap blurred = BoxBlur(small, radius, passes);
                    small.Dispose();
                    return blurred;
                }
            }
            catch { return null; }
        }

        /// <summary>可分离盒式模糊（执行多次近似高斯），用于小尺寸底图。</summary>
        public static Bitmap BoxBlur(Bitmap src, int radius, int passes)
        {
            int w = src.Width, h = src.Height;
            if (radius <= 0 || w < 2 || h < 2)
                return new Bitmap(src);

            Rectangle rect = new Rectangle(0, 0, w, h);
            Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(src, new Rectangle(0, 0, w, h), new Rectangle(0, 0, src.Width, src.Height), GraphicsUnit.Pixel);
            }

            BitmapData bd = dst.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            int count = w * h;
            int[] pixels = new int[count];
            int[] temp = new int[count];
            try
            {
                Marshal.Copy(bd.Scan0, pixels, 0, count);
                for (int p = 0; p < passes; p++)
                {
                    BlurHorizontal(pixels, temp, w, h, radius);
                    BlurVertical(temp, pixels, w, h, radius);
                }
                Marshal.Copy(pixels, 0, bd.Scan0, count);
            }
            finally
            {
                dst.UnlockBits(bd);
            }
            return dst;
        }

        private static void BlurHorizontal(int[] src, int[] dst, int w, int h, int r)
        {
            int win = r * 2 + 1;
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                int sr = 0, sg = 0, sb = 0;
                for (int k = -r; k <= r; k++)
                {
                    int x = k < 0 ? 0 : (k >= w ? w - 1 : k);
                    int c = src[row + x];
                    sr += (c >> 16) & 0xFF; sg += (c >> 8) & 0xFF; sb += c & 0xFF;
                }
                for (int x = 0; x < w; x++)
                {
                    dst[row + x] = unchecked((int)(0xFF000000u | ((uint)(sr / win) << 16) | ((uint)(sg / win) << 8) | (uint)(sb / win)));
                    int xOut = x - r; if (xOut < 0) xOut = 0;
                    int xIn = x + r + 1; if (xIn >= w) xIn = w - 1;
                    int co = src[row + xOut];
                    int ci = src[row + xIn];
                    sr += ((ci >> 16) & 0xFF) - ((co >> 16) & 0xFF);
                    sg += ((ci >> 8) & 0xFF) - ((co >> 8) & 0xFF);
                    sb += (ci & 0xFF) - (co & 0xFF);
                }
            }
        }

        private static void BlurVertical(int[] src, int[] dst, int w, int h, int r)
        {
            int win = r * 2 + 1;
            for (int x = 0; x < w; x++)
            {
                int sr = 0, sg = 0, sb = 0;
                for (int k = -r; k <= r; k++)
                {
                    int y = k < 0 ? 0 : (k >= h ? h - 1 : k);
                    int c = src[y * w + x];
                    sr += (c >> 16) & 0xFF; sg += (c >> 8) & 0xFF; sb += c & 0xFF;
                }
                for (int y = 0; y < h; y++)
                {
                    dst[y * w + x] = unchecked((int)(0xFF000000u | ((uint)(sr / win) << 16) | ((uint)(sg / win) << 8) | (uint)(sb / win)));
                    int yOut = y - r; if (yOut < 0) yOut = 0;
                    int yIn = y + r + 1; if (yIn >= h) yIn = h - 1;
                    int co = src[yOut * w + x];
                    int ci = src[yIn * w + x];
                    sr += ((ci >> 16) & 0xFF) - ((co >> 16) & 0xFF);
                    sg += ((ci >> 8) & 0xFF) - ((co >> 8) & 0xFF);
                    sb += (ci & 0xFF) - (co & 0xFF);
                }
            }
        }

        /// <summary>柔和外投影（多层圆角描边近似）。</summary>
        public static void DrawShadow(Graphics g, RectangleF rect, float radius, int strength, float spread, float offsetY)
        {
            for (int i = 8; i >= 1; i--)
            {
                float grow = spread * i / 8f;
                RectangleF r = new RectangleF(rect.X - grow, rect.Y - grow + offsetY, rect.Width + grow * 2f, rect.Height + grow * 2f);
                int a = (int)(strength * (1f - i / 9.5f) * 0.42f);
                using (GraphicsPath p = Round(r, radius + grow))
                using (Pen pen = new Pen(Color.FromArgb(Math.Max(0, a), 15, 23, 42), 2.2f))
                    g.DrawPath(pen, p);
            }
        }

        /// <summary>绘制一块圆角液态玻璃面板（半透明渐变 + 顶部高光 + 渐变描边）。</summary>
        public static void DrawGlassPanel(Graphics g, RectangleF rect, float radius, int topAlpha, int bottomAlpha, Color tint, bool shadow, int shadowStrength, float shadowSpread)
        {
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (shadow)
                DrawShadow(g, rect, radius, shadowStrength, shadowSpread, 6f);

            using (GraphicsPath path = Round(rect, radius))
            {
                Color top = Color.FromArgb(Math.Max(0, Math.Min(255, topAlpha)), tint);
                Color bot = Color.FromArgb(Math.Max(0, Math.Min(255, bottomAlpha)), tint);
                using (LinearGradientBrush lb = new LinearGradientBrush(new PointF(rect.X, rect.Y - 1f), new PointF(rect.X, rect.Bottom + 1f), top, bot))
                    g.FillPath(lb, path);

                // 顶部镜面高光
                GraphicsState inner = g.Save();
                g.SetClip(path, CombineMode.Replace);
                RectangleF gloss = new RectangleF(rect.X, rect.Y, rect.Width, rect.Height * 0.46f);
                using (LinearGradientBrush gb = new LinearGradientBrush(gloss, Color.FromArgb(62, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    g.FillRectangle(gb, gloss);
                g.Restore(inner);

                // 渐变描边：左上亮白、右下透明
                RectangleF br = new RectangleF(rect.X + 0.6f, rect.Y + 0.6f, rect.Width - 1.2f, rect.Height - 1.2f);
                using (GraphicsPath bp = Round(br, Math.Max(1f, radius - 0.6f)))
                using (LinearGradientBrush penBrush = new LinearGradientBrush(
                    new PointF(rect.X, rect.Y), new PointF(rect.Right, rect.Bottom),
                    Color.FromArgb(230, 255, 255, 255), Color.FromArgb(95, 255, 255, 255)))
                using (Pen pen = new Pen(penBrush, 1.25f))
                    g.DrawPath(pen, bp);

                // 内底部微暗边，增强玻璃厚度
                using (GraphicsPath ip = Round(new RectangleF(rect.X + 1.4f, rect.Y + 1.4f, rect.Width - 2.8f, rect.Height - 2.8f), Math.Max(1f, radius - 1.4f)))
                using (Pen pen = new Pen(Color.FromArgb(36, 15, 23, 42), 1f))
                    g.DrawPath(pen, ip);
            }
            g.Restore(gs);
        }

        /// <summary>v18.64：颜色线性混合，用于主题色、状态色与悬停过渡。</summary>
        public static Color MixColor(Color a, Color b, float t)
        {
            if (t <= 0f) return a;
            if (t >= 1f) return b;
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        /// <summary>绘制玻璃胶囊按钮（布尔悬停版本：其余页面保持原有的即时反馈）。</summary>
        public static void DrawGlassButton(Graphics g, RectangleF rect, string text, Font font, bool hover, bool pressed, bool primary, bool danger, bool enabled)
        {
            DrawGlassButton(g, rect, text, font, hover, pressed, primary, danger, enabled, hover ? 1f : 0f);
        }

        /// <summary>绘制玻璃胶囊按钮（v18.64：支持 0~1 连续悬停进度，配合设置页过渡动画）。</summary>
        public static void DrawGlassButton(Graphics g, RectangleF rect, string text, Font font, bool hover, bool pressed, bool primary, bool danger, bool enabled, float hoverT)
        {
            float h = hoverT < 0f ? 0f : (hoverT > 1f ? 1f : hoverT);
            bool pressedNow = pressed && enabled;
            // 按下时轻微内收，形成更自然的按压反馈；文字随按钮一起收缩
            RectangleF body = pressedNow
                ? new RectangleF(rect.X + 0.7f, rect.Y + 0.7f, Math.Max(2f, rect.Width - 1.4f), Math.Max(2f, rect.Height - 1.4f))
                : rect;
            float radius = Math.Min(body.Height / 2f, 18f);
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color textColor = Ink;
            if (primary)
            {
                // 主题色液态渐变主按钮：悬停时轻微提亮，按下时轻微收暗
                GlassTheme th = Current;
                Color p1 = MixColor(th.Primary, Color.White, 0.08f * h);
                Color p2 = MixColor(th.PrimarySecond, Color.White, 0.08f * h);
                if (pressedNow) { p1 = MixColor(p1, Color.Black, 0.06f); p2 = MixColor(p2, Color.Black, 0.06f); }
                using (GraphicsPath path = Round(body, radius))
                {
                    using (LinearGradientBrush lb = new LinearGradientBrush(new PointF(body.X, body.Y), new PointF(body.X, body.Bottom),
                        Color.FromArgb(pressedNow ? 238 : 245, p1), Color.FromArgb(pressedNow ? 232 : 240, p2)))
                        g.FillPath(lb, path);
                    if (h > 0.01f)
                    {
                        GraphicsState hs = g.Save();
                        g.SetClip(path, CombineMode.Replace);
                        using (LinearGradientBrush hb = new LinearGradientBrush(new PointF(body.X, body.Y), new PointF(body.X, body.Bottom),
                            Color.FromArgb((int)(26 * h), 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                            g.FillRectangle(hb, body);
                        g.Restore(hs);
                    }
                }
                using (GraphicsPath path = Round(new RectangleF(body.X + 0.6f, body.Y + 0.6f, body.Width - 1.2f, body.Height - 1.2f), radius))
                using (Pen hp = new Pen(Color.FromArgb(150 + (int)(24 * h), 255, 255, 255), 1.1f))
                    g.DrawPath(hp, path);
                textColor = Color.White;
            }
            else
            {
                int topA = (int)Math.Round(105 + 45 * h);
                int botA = (int)Math.Round(70 + 45 * h);
                if (pressedNow) { topA += 20; botA += 20; }
                if (!enabled) { topA -= 30; botA -= 30; }
                Color cTint = danger ? MixColor(Color.White, Color.FromArgb(255, 241, 242), h) : Color.White;
                DrawGlassPanel(g, body, radius, topA, botA, cTint, false, 0, 0f);
                if (danger) textColor = MixColor(Color.FromArgb(255, 71, 85, 105), Color.FromArgb(255, 185, 28, 28), h);
                if (!enabled) textColor = Color.FromArgb(160, textColor);
            }

            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                using (SolidBrush b = new SolidBrush(textColor))
                    g.DrawString(text, font, b, body, sf);
            }
            g.Restore(gs);
        }

        /// <summary>通用 − / + 步进符号：统一圆头矢量线条，不依赖字体，跨页面观感一致。</summary>
        public static void DrawStepGlyph(Graphics g, RectangleF rect, bool plus, bool enabled)
        {
            Color color = enabled ? InkSoft : Color.FromArgb(135, Muted);
            float size = Math.Min(rect.Width, rect.Height);
            float shrink = 0f;
            DrawStepGlyphCore(g, rect, plus, color, size, shrink);
        }

        private static void DrawStepGlyphCore(Graphics g, RectangleF rect, bool plus, Color color, float size, float shrink)
        {
            float half = (float)Math.Round(Math.Max(4f, Math.Min(7f, size * 0.16f))) - shrink;
            if (half < 3.5f) half = 3.5f;
            float stroke = Math.Max(2f, Math.Min(2.6f, size * 0.058f));
            float cx = (float)Math.Round(rect.X + rect.Width / 2f);
            float cy = (float)Math.Round(rect.Y + rect.Height / 2f);
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(color, stroke))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLine(pen, cx - half, cy, cx + half, cy);
                if (plus) g.DrawLine(pen, cx, cy - half, cx, cy + half);
            }
            g.Restore(gs);
        }

        /// <summary>通用 − / + 玻璃按钮：使用与普通玻璃按钮一致的底色、悬停高光与按下反馈，符号改为矢量绘制。</summary>
        public static void DrawStepButton(Graphics g, RectangleF rect, bool plus, bool hover, bool pressed, bool enabled)
        {
            float radius = Math.Min(rect.Height / 2f, 18f);
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int topA = hover ? 160 : 110;
            int botA = hover ? 126 : 76;
            if (pressed) { topA += 18; botA += 18; }
            if (!enabled) { topA -= 34; botA -= 34; }
            DrawGlassPanel(g, rect, radius, topA, botA, Color.White, false, 0, 0f);

            GlassTheme th = Current;
            if (enabled && hover)
            {
                using (GraphicsPath hp = Round(new RectangleF(rect.X + 1f, rect.Y + 1f, rect.Width - 2f, rect.Height - 2f), Math.Max(1f, radius - 1f)))
                using (LinearGradientBrush hb = new LinearGradientBrush(new PointF(rect.X, rect.Y), new PointF(rect.X, rect.Bottom),
                    Color.FromArgb(46, th.PrimaryLight), Color.FromArgb(18, th.PrimarySecond)))
                    g.FillPath(hb, hp);
            }
            if (pressed)
            {
                using (GraphicsPath pp = Round(rect, radius))
                using (SolidBrush pb = new SolidBrush(Color.FromArgb(26, 15, 23, 42)))
                    g.FillPath(pb, pp);
            }

            float size = Math.Min(rect.Width, rect.Height);
            Color glyphColor = enabled ? (hover ? th.PrimaryDeep : InkSoft) : Color.FromArgb(135, Muted);
            DrawStepGlyphCore(g, rect, plus, glyphColor, size, pressed ? 0.5f : 0f);
            g.Restore(gs);
        }

        /// <summary>
        /// v18.41.2：页面底部状态栏统一绘制。所有设备设置页共用同一套底部安全边距、圆点尺寸与文字对齐，
        /// 避免状态行贴住卡片阴影或被窗口底部圆角裁切。
        /// </summary>
        public static void DrawStatusFooter(Graphics g, float width, float height, string text, string kind, Font font)
        {
            Color c = kind == "ok" ? Color.FromArgb(255, 5, 150, 105)
                : (kind == "err" ? Color.FromArgb(255, 185, 28, 28) : Color.FromArgb(255, 71, 85, 105));
            float textTop = height - 42f;
            using (SolidBrush b = new SolidBrush(c))
                g.FillEllipse(b, 26f, textTop + 10f, 8f, 8f);
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush tb = new SolidBrush(c))
                    g.DrawString(text ?? "", font, tb, new RectangleF(40f, textTop, width - 66f, 28f), sf);
            }
        }

        /// <summary>v18.41.2：用与 DrawWrappedNote 相同的字体度量测量自动换行后的文本高度，供卡片布局预留足够空间。</summary>
        public static float MeasureWrappedNoteHeight(Graphics g, string text, Font font, float width)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.Character;
                sf.FormatFlags = StringFormatFlags.LineLimit;
                SizeF sz = g.MeasureString(text, font, new SizeF(width, 4096f), sf);
                return (float)Math.Ceiling(sz.Height);
            }
        }

        /// <summary>v18.41.2：多行说明文字统一换行绘制，与 MeasureWrappedNoteHeight 配套，避免固定高度裁切第二行。</summary>
        public static void DrawWrappedNote(Graphics g, string text, Font font, Color color, RectangleF rect)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.Character;
                sf.FormatFlags = StringFormatFlags.LineLimit;
                using (SolidBrush b = new SolidBrush(color))
                    g.DrawString(text, font, b, rect, sf);
            }
        }

        private static int ScaleAlpha(int alpha, float factor)
        {
            int v = (int)Math.Round(alpha * factor);
            return v < 0 ? 0 : (v > 255 ? 255 : v);
        }

        /// <summary>
        /// v18.42：全局统一的轻量玻璃提示条。与连接弹窗、低电量弹窗、设备提示共用同一套浅色液态玻璃语言：
        /// 圆角玻璃底、柔和投影、主题色图标块、深色正文，不再使用与全局界面割裂的深色胶囊。
        /// kind 支持 lock（未连接/受保护）、ok（成功）、err（错误）、info（普通提示）。
        /// </summary>
        public static void DrawGlassToast(Graphics g, RectangleF body, string text, string kind, Font font, float alpha)
        {
            float a = Math.Max(0f, Math.Min(1f, alpha));
            if (a <= 0.01f) return;
            float radius = Math.Min(16f, body.Height / 2f);
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            try
            {
                DrawShadow(g, body, radius, (int)(120f * a), 8f, 4f);
            }
            catch { }

            GlassTheme th = Current;
            Color iconFrom = th.Primary, iconTo = th.PrimarySecond;
            if (kind == "err") { iconFrom = Color.FromArgb(255, 248, 113, 113); iconTo = Color.FromArgb(255, 220, 38, 38); }
            else if (kind == "warn") { iconFrom = Color.FromArgb(255, 252, 211, 77); iconTo = Color.FromArgb(255, 245, 158, 11); }

            using (GraphicsPath path = Round(body, radius))
            {
                using (LinearGradientBrush lb = new LinearGradientBrush(new PointF(body.X, body.Y - 1f), new PointF(body.X, body.Bottom + 1f),
                    Color.FromArgb(ScaleAlpha(246, a), 255, 255, 255), Color.FromArgb(ScaleAlpha(222, a), 244, 249, 255)))
                    g.FillPath(lb, path);

                GraphicsState inner = g.Save();
                g.SetClip(path, CombineMode.Replace);
                // 左侧主题色柔光，和全局卡片/弹窗的极光背景保持同一色系
                float tintW = Math.Min(body.Width, 210f);
                using (LinearGradientBrush tb = new LinearGradientBrush(new PointF(body.X, body.Y), new PointF(body.X + tintW, body.Y),
                    Color.FromArgb(ScaleAlpha(52, a), th.PrimaryLight), Color.FromArgb(0, th.PrimaryLight)))
                    g.FillRectangle(tb, new RectangleF(body.X, body.Y, tintW, body.Height));
                if (kind == "err")
                {
                    using (LinearGradientBrush rb = new LinearGradientBrush(new PointF(body.X, body.Y), new PointF(body.X + tintW, body.Y),
                        Color.FromArgb(ScaleAlpha(56, a), Color.FromArgb(255, 254, 202, 202)), Color.FromArgb(0, Color.FromArgb(255, 254, 202, 202))))
                        g.FillRectangle(rb, new RectangleF(body.X, body.Y, tintW, body.Height));
                }
                // 顶部镜面高光
                RectangleF gloss = new RectangleF(body.X, body.Y, body.Width, body.Height * 0.52f);
                using (LinearGradientBrush gb = new LinearGradientBrush(gloss, Color.FromArgb(ScaleAlpha(76, a), 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    g.FillRectangle(gb, gloss);
                g.Restore(inner);

                // 玻璃渐变描边与内底边
                RectangleF br = new RectangleF(body.X + 0.6f, body.Y + 0.6f, body.Width - 1.2f, body.Height - 1.2f);
                using (GraphicsPath bp = Round(br, Math.Max(1f, radius - 0.6f)))
                using (LinearGradientBrush penBrush = new LinearGradientBrush(new PointF(body.X, body.Y), new PointF(body.Right, body.Bottom),
                    Color.FromArgb(ScaleAlpha(238, a), 255, 255, 255), Color.FromArgb(ScaleAlpha(132, a), 255, 255, 255)))
                using (Pen pen = new Pen(penBrush, 1.25f))
                    g.DrawPath(pen, bp);
                using (GraphicsPath ip = Round(new RectangleF(body.X + 1.4f, body.Y + 1.4f, body.Width - 2.8f, body.Height - 2.8f), Math.Max(1f, radius - 1.4f)))
                using (Pen pen = new Pen(Color.FromArgb(ScaleAlpha(32, a), 15, 23, 42), 1f))
                    g.DrawPath(pen, ip);
            }

            // 主题色图标块（与设备卡片、连接弹窗的图标底座一致）
            float ts = Math.Min(28f, body.Height - 12f);
            RectangleF tile = new RectangleF(body.X + 12f, body.Y + (body.Height - ts) / 2f, ts, ts);
            using (GraphicsPath tp = Round(tile, 9f))
            using (LinearGradientBrush ib = new LinearGradientBrush(tile,
                Color.FromArgb(ScaleAlpha(246, a), iconFrom), Color.FromArgb(ScaleAlpha(240, a), iconTo), 56f))
                g.FillPath(ib, tp);
            using (GraphicsPath tip = Round(new RectangleF(tile.X + 0.6f, tile.Y + 0.6f, tile.Width - 1.2f, tile.Height - 1.2f), 8.4f))
            using (Pen hp = new Pen(Color.FromArgb(ScaleAlpha(150, a), 255, 255, 255), 1f))
                g.DrawPath(hp, tip);

            float glyph = Math.Max(12f, ts - 12f);
            DrawToastGlyph(g, kind, new RectangleF(tile.X + (ts - glyph) / 2f, tile.Y + (ts - glyph) / 2f, glyph, glyph), a);

            using (SolidBrush tb = new SolidBrush(Color.FromArgb(ScaleAlpha(255, a), 15, 23, 42)))
            using (StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                sf.FormatFlags |= StringFormatFlags.NoWrap;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text ?? "", font, tb, new RectangleF(tile.Right + 9f, body.Y, body.Width - (tile.Right - body.X) - 9f - 14f, body.Height), sf);
            }
            g.Restore(gs);
        }

        private static void DrawToastGlyph(Graphics g, string kind, RectangleF box, float alpha)
        {
            Color white = Color.FromArgb(ScaleAlpha(248, alpha), 255, 255, 255);
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (kind == "ok")
            {
                using (Pen p = new Pen(white, 2.2f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                    float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
                    float s = box.Width / 16f;
                    g.DrawLines(p, new PointF[] {
                        new PointF(cx - 5.2f * s, cy + 0.2f * s),
                        new PointF(cx - 1.4f * s, cy + 4.0f * s),
                        new PointF(cx + 5.4f * s, cy - 3.8f * s)
                    });
                }
            }
            else if (kind == "err")
            {
                using (Pen p = new Pen(white, 2.2f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    float cx = box.X + box.Width / 2f;
                    float top = box.Y + box.Height * 0.20f;
                    float bot = box.Y + box.Height * 0.60f;
                    g.DrawLine(p, cx, top, cx, bot);
                    using (SolidBrush b = new SolidBrush(white))
                        g.FillEllipse(b, cx - 1.45f, box.Y + box.Height * 0.74f, 2.9f, 2.9f);
                }
            }
            else if (kind == "lock")
            {
                using (Pen p = new Pen(white, 1.8f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    float w = box.Width, h = box.Height, x = box.X, y = box.Y;
                    g.DrawArc(p, x + w * 0.25f, y + h * 0.08f, w * 0.50f, h * 0.52f, 180f, 180f);
                    using (GraphicsPath body = Round(new RectangleF(x + w * 0.17f, y + h * 0.44f, w * 0.66f, h * 0.46f), 2.2f))
                        g.DrawPath(p, body);
                    using (SolidBrush dot = new SolidBrush(white))
                        g.FillEllipse(dot, x + w * 0.44f, y + h * 0.61f, Math.Max(2f, w * 0.12f), Math.Max(2f, h * 0.14f));
                }
            }
            else
            {
                using (Pen p = new Pen(white, 1.9f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    float cx = box.X + box.Width / 2f;
                    g.DrawLine(p, cx, box.Y + box.Height * 0.42f, cx, box.Y + box.Height * 0.74f);
                    using (SolidBrush b = new SolidBrush(white))
                        g.FillEllipse(b, cx - 1.45f, box.Y + box.Height * 0.20f, 2.9f, 2.9f);
                }
            }
            g.Restore(gs);
        }

        /// <summary>给整块画布铺上底图（用户上传背景图或当前桌面壁纸模糊版），再叠加主题色极光色团，作为液态玻璃的折射背景。</summary>
        public static void PaintAuroraBackdrop(Graphics g, RectangleF rect, Bitmap wallpaperBlur, float tSec)
        {
            GlassTheme th = Current;
            bool custom = HasCustomBackground && wallpaperBlur != null;
            g.CompositingMode = CompositingMode.SourceOver;
            if (wallpaperBlur != null)
            {
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(wallpaperBlur, Rectangle.Round(rect), 0, 0, wallpaperBlur.Width, wallpaperBlur.Height, GraphicsUnit.Pixel, ia);
                }
            }
            else
            {
                using (LinearGradientBrush lb = new LinearGradientBrush(rect, th.PrimaryLight, th.PrimarySecond, 38f))
                    g.FillRectangle(lb, rect);
                using (LinearGradientBrush lb2 = new LinearGradientBrush(rect, Color.FromArgb(0, 255, 255, 255), Color.FromArgb(140, 195, 245, 255), 120f))
                    g.FillRectangle(lb2, rect);
            }

            // 奶白玻璃雾面：默认壁纸下浓一些保证文字清晰；自定义背景图下减薄，让用户图片仍清晰可见
            int veilTop = custom ? 104 : 190;
            int veilBottom = custom ? 132 : 204;
            using (LinearGradientBrush veil = new LinearGradientBrush(rect,
                Color.FromArgb(veilTop, 250, 252, 255), Color.FromArgb(veilBottom, 238, 246, 255), 115f))
            {
                g.FillRectangle(veil, rect);
            }

            // 缓慢漂移的主题色极光色团（自定义背景图下减弱强度，避免盖住画面）
            float k = custom ? 0.42f : 1f;
            DrawAuroraBlob(g, rect.Width * (0.22f + 0.05f * (float)Math.Sin(tSec * 0.21)), rect.Height * 0.18f,
                rect.Width * 0.62f, WithAlpha(th.Aurora1, k), tSec * 0.13f);
            DrawAuroraBlob(g, rect.Width * (0.84f + 0.06f * (float)Math.Cos(tSec * 0.17)), rect.Height * 0.30f,
                rect.Width * 0.58f, WithAlpha(th.Aurora2, k), tSec * 0.11f + 2f);
            DrawAuroraBlob(g, rect.Width * (0.62f + 0.05f * (float)Math.Sin(tSec * 0.19 + 1.7)), rect.Height * 0.88f,
                rect.Width * 0.66f, WithAlpha(th.Aurora3, k), tSec * 0.12f + 4f);
            DrawAuroraBlob(g, rect.Width * (0.10f + 0.04f * (float)Math.Cos(tSec * 0.15 + 0.8)), rect.Height * 0.78f,
                rect.Width * 0.52f, WithAlpha(th.Aurora4, k), tSec * 0.10f + 1f);
        }

        private static Color WithAlpha(Color c, float factor)
        {
            int a = (int)Math.Max(0, Math.Min(255, c.A * factor));
            return Color.FromArgb(a, c.R, c.G, c.B);
        }

        private static void DrawAuroraBlob(Graphics g, float cx, float cy, float diameter, Color color, float phase)
        {
            try
            {
                float driftX = 24f * (float)Math.Sin(phase);
                float driftY = 16f * (float)Math.Cos(phase * 1.3f);
                RectangleF r = new RectangleF(cx - diameter / 2f + driftX, cy - diameter / 2f + driftY, diameter, diameter);
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddEllipse(r);
                    using (PathGradientBrush pgb = new PathGradientBrush(gp))
                    {
                        pgb.CenterColor = color;
                        pgb.SurroundColors = new Color[] { Color.FromArgb(0, color.R, color.G, color.B) };
                        pgb.FocusScales = new PointF(0.15f, 0.15f);
                        g.FillPath(pgb, gp);
                    }
                }
            }
            catch { }
        }
    }
}