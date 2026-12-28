using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace PeripheralBattery
{
    /// <summary>Apple AirPods 系列按型号区分的图标类别（与产品资料中的 AirPods / AirPods Pro / AirPods Max 对应）。</summary>
    public enum AppleHeadphoneKind
    {
        None = 0,
        AirPods = 1,
        AirPodsPro = 2,
        AirPodsMax = 3
    }

    /// <summary>v18.67：小度设备图标风格（由 xiaodu-brand 插件通过 DeviceState.PluginIcon 传入，主程序只负责绘制造型）。</summary>
    public enum XiaoduDisplayStyle
    {
        Cylinder,
        CylinderPro,
        Screen,
        BigScreen,
        Soundbar,
        SoundbarClock,
        Portable
    }

    /// <summary>华为耳机按系列区分的图标类别：FreeClip 耳夹、FreeArc 耳挂、FreeBuds Pro 与普通 FreeBuds。</summary>
    public enum HuaweiHeadphoneKind
    {
        None = 0,
        FreeClip = 1,
        FreeArc = 2,
        FreeBudsPro = 3,
        FreeBuds = 4
    }

    public static class IconPainter
    {
        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d <= 0.1f)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Pen MakePen(Color c, float width)
        {
            Pen p = new Pen(c, width);
            p.StartCap = LineCap.Round;
            p.EndCap = LineCap.Round;
            p.LineJoin = LineJoin.Round;
            return p;
        }

        public static void DrawMouse(Graphics g, RectangleF box, Color color, float stroke)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = box.Width / 24f;
            float ox = box.X;
            float oy = box.Y;
            using (Pen pen = MakePen(color, stroke * u))
            {
                // 圆润的鹅卵石机身：肩部饱满、底部宽圆，避免细长胶囊感
                using (GraphicsPath body = new GraphicsPath())
                {
                    body.StartFigure();
                    body.AddBezier(
                        new PointF(ox + 12.0f * u, oy + 2.0f * u),
                        new PointF(ox + 15.6f * u, oy + 2.0f * u),
                        new PointF(ox + 18.2f * u, oy + 3.8f * u),
                        new PointF(ox + 18.5f * u, oy + 7.8f * u));
                    body.AddBezier(
                        new PointF(ox + 18.5f * u, oy + 7.8f * u),
                        new PointF(ox + 18.9f * u, oy + 10.6f * u),
                        new PointF(ox + 18.9f * u, oy + 15.6f * u),
                        new PointF(ox + 17.8f * u, oy + 18.9f * u));
                    body.AddBezier(
                        new PointF(ox + 17.8f * u, oy + 18.9f * u),
                        new PointF(ox + 16.9f * u, oy + 21.0f * u),
                        new PointF(ox + 14.6f * u, oy + 22.0f * u),
                        new PointF(ox + 12.0f * u, oy + 22.0f * u));
                    body.AddBezier(
                        new PointF(ox + 12.0f * u, oy + 22.0f * u),
                        new PointF(ox + 9.4f * u, oy + 22.0f * u),
                        new PointF(ox + 7.1f * u, oy + 21.0f * u),
                        new PointF(ox + 6.2f * u, oy + 18.9f * u));
                    body.AddBezier(
                        new PointF(ox + 6.2f * u, oy + 18.9f * u),
                        new PointF(ox + 5.1f * u, oy + 15.6f * u),
                        new PointF(ox + 5.1f * u, oy + 10.6f * u),
                        new PointF(ox + 5.5f * u, oy + 7.8f * u));
                    body.AddBezier(
                        new PointF(ox + 5.5f * u, oy + 7.8f * u),
                        new PointF(ox + 5.8f * u, oy + 3.8f * u),
                        new PointF(ox + 8.4f * u, oy + 2.0f * u),
                        new PointF(ox + 12.0f * u, oy + 2.0f * u));
                    body.CloseFigure();
                    g.DrawPath(pen, body);
                }
                // 左右按键中缝
                g.DrawLine(pen, ox + 12.0f * u, oy + 2.3f * u, ox + 12.0f * u, oy + 10.3f * u);
                // 中键滚轮：饱满的竖向胶囊
                using (SolidBrush brush = new SolidBrush(color))
                {
                    RectangleF wheel = new RectangleF(ox + 10.85f * u, oy + 4.25f * u, 2.3f * u, 4.5f * u);
                    using (GraphicsPath wp = RoundedRect(wheel, 1.15f * u))
                    {
                        g.FillPath(brush, wp);
                    }
                }
                // 掌托处的弧形装饰线，增加质感
                using (Pen thin = MakePen(color, stroke * 0.72f * u))
                {
                    using (GraphicsPath palm = new GraphicsPath())
                    {
                        palm.AddBezier(
                            new PointF(ox + 9.6f * u, oy + 17.3f * u),
                            new PointF(ox + 10.7f * u, oy + 18.45f * u),
                            new PointF(ox + 13.3f * u, oy + 18.45f * u),
                            new PointF(ox + 14.4f * u, oy + 17.3f * u));
                        g.DrawPath(thin, palm);
                    }
                }
            }
        }

        public static void DrawKeyboard(Graphics g, RectangleF box, Color color, float stroke)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = box.Width / 24f;
            float ox = box.X;
            float oy = box.Y;
            using (Pen pen = MakePen(color, stroke * u))
            {
                RectangleF body = new RectangleF(ox + 1.3f * u, oy + 5.6f * u, 21.4f * u, 12.8f * u);
                using (GraphicsPath path = RoundedRect(body, 2.4f * u))
                {
                    g.DrawPath(pen, path);
                }
            }
            using (SolidBrush brush = new SolidBrush(color))
            {
                // 两排小按键
                for (int row = 0; row < 2; row++)
                {
                    float y = oy + (8.6f + row * 3.0f) * u;
                    for (int i = 0; i < 5; i++)
                    {
                        float x = ox + (3.5f + i * 3.55f) * u;
                        RectangleF key = new RectangleF(x, y, 2.35f * u, 1.55f * u);
                        using (GraphicsPath kp = RoundedRect(key, 0.45f * u))
                        {
                            g.FillPath(brush, kp);
                        }
                    }
                }
                // 底排：左键 + 空格 + 右键
                RectangleF k1 = new RectangleF(ox + 4.6f * u, oy + 14.6f * u, 2.35f * u, 1.45f * u);
                RectangleF k2 = new RectangleF(ox + 8.0f * u, oy + 14.6f * u, 8.0f * u, 1.45f * u);
                RectangleF k3 = new RectangleF(ox + 17.05f * u, oy + 14.6f * u, 2.35f * u, 1.45f * u);
                using (GraphicsPath p1 = RoundedRect(k1, 0.45f * u)) g.FillPath(brush, p1);
                using (GraphicsPath p2 = RoundedRect(k2, 0.45f * u)) g.FillPath(brush, p2);
                using (GraphicsPath p3 = RoundedRect(k3, 0.45f * u)) g.FillPath(brush, p3);
            }
        }

        public static void DrawHeadset(Graphics g, RectangleF box, Color color, float stroke)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = box.Width / 24f;
            float ox = box.X, oy = box.Y;
            using (Pen pen = MakePen(color, stroke * u))
            {
                g.DrawArc(pen, ox + 3.5f * u, oy + 3f * u, 17f * u, 18f * u, 190, 160);
                RectangleF left = new RectangleF(ox + 2.8f * u, oy + 11f * u, 4.4f * u, 8.4f * u);
                RectangleF right = new RectangleF(ox + 16.8f * u, oy + 11f * u, 4.4f * u, 8.4f * u);
                using (GraphicsPath lp = RoundedRect(left, 2f * u)) g.DrawPath(pen, lp);
                using (GraphicsPath rp = RoundedRect(right, 2f * u)) g.DrawPath(pen, rp);
            }
        }

        /// <summary>单只真无线耳机图标（入耳式豆状耳机头 + 耳机柄）；left=true 时镜像为左耳朝向。</summary>
        public static void DrawEarbud(Graphics g, RectangleF box, bool left, Color color, float stroke)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            GraphicsState st = g.Save();
            if (left)
            {
                g.TranslateTransform(box.X + box.Width, box.Y);
                g.ScaleTransform(-1f, 1f);
                g.TranslateTransform(-box.X, -box.Y);
            }
            float u = box.Width / 24f;
            float ox = box.X, oy = box.Y;
            using (Pen pen = MakePen(color, stroke * u))
            {
                // 耳机头（跑道圆）与耳机柄
                RectangleF head = new RectangleF(ox + 6.4f * u, oy + 2.2f * u, 10.2f * u, 9.4f * u);
                using (GraphicsPath hp = RoundedRect(head, 4.5f * u)) g.DrawPath(pen, hp);
                RectangleF stem = new RectangleF(ox + 10.2f * u, oy + 8.8f * u, 3.8f * u, 12.6f * u);
                using (GraphicsPath sp = RoundedRect(stem, 1.9f * u)) g.DrawPath(pen, sp);
                // 出音孔细节
                using (Pen thin = MakePen(color, stroke * 0.75f * u))
                {
                    g.DrawLine(thin, ox + 9.2f * u, oy + 6.0f * u, ox + 13.8f * u, oy + 6.0f * u);
                }
            }
            g.Restore(st);
        }

        /// <summary>真无线耳机充电盒图标：圆角盒体 + 上盖分界线 + 正面指示灯。</summary>
        public static void DrawEarCase(Graphics g, RectangleF box, Color color, float stroke)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = box.Width / 24f;
            float ox = box.X, oy = box.Y;
            using (Pen pen = MakePen(color, stroke * u))
            {
                RectangleF body = new RectangleF(ox + 3.2f * u, oy + 3.6f * u, 17.6f * u, 16.2f * u);
                using (GraphicsPath bp = RoundedRect(body, 4.2f * u)) g.DrawPath(pen, bp);
                // 上盖分界线（略偏上）
                using (Pen thin = MakePen(color, stroke * 0.8f * u))
                {
                    g.DrawLine(thin, ox + 4.4f * u, oy + 10.2f * u, ox + 19.6f * u, oy + 10.2f * u);
                }
                // 正面指示灯
                using (SolidBrush dot = new SolidBrush(color))
                    g.FillEllipse(dot, ox + 10.6f * u, oy + 13.6f * u, 2.6f * u, 2.6f * u);
            }
        }

        public static void DrawSpeaker(Graphics g, RectangleF box, Color color, float stroke)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = box.Width / 24f;
            float ox = box.X, oy = box.Y;
            using (Pen pen = MakePen(color, stroke * u))
            {
                // 竖向便携蓝牙音响：圆角箱体 + 高音单元 + 低音单元 + 右侧声波
                RectangleF body = new RectangleF(ox + 5.6f * u, oy + 2.6f * u, 10.4f * u, 18.4f * u);
                using (GraphicsPath bp = RoundedRect(body, 2.4f * u)) g.DrawPath(pen, bp);
                // 高音单元
                g.DrawEllipse(pen, ox + 8.9f * u, oy + 5.7f * u, 3.8f * u, 3.8f * u);
                // 低音单元
                g.DrawEllipse(pen, ox + 7.9f * u, oy + 11.8f * u, 5.8f * u, 5.8f * u);
                using (SolidBrush dot = new SolidBrush(color))
                {
                    g.FillEllipse(dot, ox + 9.9f * u, oy + 13.8f * u, 1.8f * u, 1.8f * u);
                }
                // 顶部小提手/按键线
                using (Pen thin = MakePen(color, stroke * 0.8f * u))
                {
                    g.DrawLine(thin, ox + 9.4f * u, oy + 4.5f * u, ox + 12.2f * u, oy + 4.5f * u);
                }
                // 声波：右侧两道弧线
                g.DrawArc(pen, ox + 14.2f * u, oy + 7.6f * u, 4.6f * u, 8.8f * u, -48f, 96f);
                using (Pen thin = MakePen(color, stroke * 0.8f * u))
                {
                    g.DrawArc(thin, ox + 16.2f * u, oy + 5.4f * u, 6.6f * u, 13.2f * u, -44f, 88f);
                }
            }
        }

        public static bool IsXiaoduName(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.Contains("xiaodu") || n.Contains("小度") || n.Contains("dueros");
        }

        /// <summary>v18.67：解析插件传入的小度图标风格；无标识时按名称做少量关键词兜底（连接弹窗等场景）。</summary>
        private static XiaoduDisplayStyle ParseXiaoduStyle(string pluginIcon, string name)
        {
            string icon = (pluginIcon ?? "").Trim();
            int idx = icon.IndexOf(':');
            if (idx >= 0 && idx + 1 < icon.Length)
            {
                string tail = icon.Substring(idx + 1).Trim();
                try
                {
                    if (tail.Length > 0)
                        return (XiaoduDisplayStyle)Enum.Parse(typeof(XiaoduDisplayStyle), tail, true);
                }
                catch { }
            }
            string n = (name ?? "").ToLowerInvariant();
            if (n.Contains("sound") && (n.Contains("灵动") || n.Contains("clock"))) return XiaoduDisplayStyle.SoundbarClock;
            if (n.Contains("sound") || n.Contains("电视伴侣")) return XiaoduDisplayStyle.Soundbar;
            if (n.Contains("炫彩") || n.Contains("便携") || n.Contains("蓝牙音箱")) return XiaoduDisplayStyle.Portable;
            if (n.Contains("t10") || n.Contains("自由屏") || n.Contains("闺蜜机")) return XiaoduDisplayStyle.BigScreen;
            if (n.Contains("在家") || n.Contains("屏") || n.Contains("x8") || n.Contains("x9") || n.Contains("x10")) return XiaoduDisplayStyle.Screen;
            if (n.Contains("pro") || n.Contains("大金刚")) return XiaoduDisplayStyle.CylinderPro;
            return XiaoduDisplayStyle.Cylinder;
        }

        public static void DrawXiaoduSpeaker(Graphics g, RectangleF box, Color color, float stroke)
        {
            DrawXiaoduSpeaker(g, box, color, stroke, XiaoduDisplayStyle.Cylinder);
        }

        /// <summary>v18.41：按型号系列绘制不同的小度设备图标，主界面、设置页和资料页共用同一套显示规则。</summary>
        public static void DrawXiaoduSpeaker(Graphics g, RectangleF box, Color color, float stroke, XiaoduDisplayStyle style)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = box.Width / 24f;
            float ox = box.X, oy = box.Y;
            using (Pen pen = MakePen(color, stroke * u))
            using (Pen thin = MakePen(color, stroke * 0.80f * u))
            using (SolidBrush dot = new SolidBrush(color))
            {
                switch (style)
                {
                    case XiaoduDisplayStyle.CylinderPro:
                        {
                            // 专业无屏圆柱（Pro / 大金刚）：高机身 + 顶部灯环 + 正面灯带
                            using (GraphicsPath body = RoundedRect(new RectangleF(ox + 5.2f * u, oy + 5.4f * u, 12.0f * u, 16.0f * u), 4.6f * u))
                                g.DrawPath(pen, body);
                            g.DrawEllipse(pen, ox + 7.4f * u, oy + 2.0f * u, 7.6f * u, 3.6f * u);
                            g.DrawArc(thin, ox + 8.5f * u, oy + 3.0f * u, 5.4f * u, 1.8f * u, 200f, 140f);
                            g.DrawLine(thin, ox + 6.6f * u, oy + 9.3f * u, ox + 15.8f * u, oy + 9.3f * u);
                            g.FillEllipse(dot, ox + 10.9f * u, oy + 11.3f * u, 1.6f * u, 1.6f * u);
                            g.DrawArc(thin, ox + 9.0f * u, oy + 14.2f * u, 4.4f * u, 3.2f * u, -55f, 110f);
                            g.DrawArc(pen, ox + 18.0f * u, oy + 8.0f * u, 3.8f * u, 8.0f * u, -48f, 96f);
                            break;
                        }
                    case XiaoduDisplayStyle.Screen:
                        {
                            // 智能屏 / 小度在家：触屏 + 底座扬声器
                            using (GraphicsPath scr = RoundedRect(new RectangleF(ox + 3.0f * u, oy + 2.4f * u, 15.8f * u, 11.2f * u), 3.2f * u))
                                g.DrawPath(pen, scr);
                            using (GraphicsPath tri = new GraphicsPath())
                            {
                                tri.AddPolygon(new PointF[] { new PointF(ox + 9.7f * u, oy + 5.8f * u), new PointF(ox + 13.6f * u, oy + 8.0f * u), new PointF(ox + 9.7f * u, oy + 10.2f * u) });
                                g.DrawPath(thin, tri);
                            }
                            using (GraphicsPath spk = RoundedRect(new RectangleF(ox + 5.2f * u, oy + 15.0f * u, 11.4f * u, 5.6f * u), 2.2f * u))
                                g.DrawPath(pen, spk);
                            g.DrawLine(thin, ox + 7.2f * u, oy + 16.8f * u, ox + 14.4f * u, oy + 16.8f * u);
                            g.DrawLine(thin, ox + 7.2f * u, oy + 18.0f * u, ox + 14.4f * u, oy + 18.0f * u);
                            g.DrawLine(thin, ox + 7.2f * u, oy + 19.2f * u, ox + 14.4f * u, oy + 19.2f * u);
                            g.DrawArc(pen, ox + 19.2f * u, oy + 7.2f * u, 3.4f * u, 7.2f * u, -48f, 96f);
                            break;
                        }
                    case XiaoduDisplayStyle.BigScreen:
                        {
                            // 大屏 / 可旋转 / 移动智能屏（T10 / 自由屏 / 闺蜜机）
                            using (GraphicsPath scr = RoundedRect(new RectangleF(ox + 2.4f * u, oy + 3.0f * u, 17.4f * u, 12.0f * u), 2.8f * u))
                                g.DrawPath(pen, scr);
                            using (GraphicsPath tri = new GraphicsPath())
                            {
                                tri.AddPolygon(new PointF[] { new PointF(ox + 9.8f * u, oy + 6.3f * u), new PointF(ox + 14.0f * u, oy + 9.0f * u), new PointF(ox + 9.8f * u, oy + 11.7f * u) });
                                g.DrawPath(thin, tri);
                            }
                            g.DrawLine(pen, ox + 11.4f * u, oy + 15.0f * u, ox + 11.4f * u, oy + 17.8f * u);
                            g.DrawLine(pen, ox + 7.2f * u, oy + 19.2f * u, ox + 16.6f * u, oy + 19.2f * u);
                            g.DrawArc(thin, ox + 13.8f * u, oy + 4.8f * u, 4.2f * u, 4.2f * u, 300f, 110f);
                            break;
                        }
                    case XiaoduDisplayStyle.Soundbar:
                        {
                            // 桌面条形音箱（Xiaodu Sound 标准版 / 电视伴侣）
                            using (GraphicsPath body = RoundedRect(new RectangleF(ox + 2.2f * u, oy + 6.8f * u, 19.6f * u, 10.2f * u), 3.2f * u))
                                g.DrawPath(pen, body);
                            g.DrawLine(thin, ox + 7.4f * u, oy + 9.0f * u, ox + 16.2f * u, oy + 9.0f * u);
                            g.FillEllipse(dot, ox + 17.2f * u, oy + 8.3f * u, 1.4f * u, 1.4f * u);
                            g.DrawLine(thin, ox + 5.2f * u, oy + 11.6f * u, ox + 18.8f * u, oy + 11.6f * u);
                            g.DrawLine(thin, ox + 5.2f * u, oy + 13.4f * u, ox + 18.8f * u, oy + 13.4f * u);
                            break;
                        }
                    case XiaoduDisplayStyle.SoundbarClock:
                        {
                            // Xiaodu Sound 灵动版：条形机身 + LED 点阵时钟
                            using (GraphicsPath body = RoundedRect(new RectangleF(ox + 2.2f * u, oy + 6.2f * u, 19.6f * u, 11.6f * u), 3.0f * u))
                                g.DrawPath(pen, body);
                            for (int row = 0; row < 3; row++)
                            {
                                for (int col = 0; col < 7; col++)
                                {
                                    if (col == 3 && row == 1) continue;
                                    if (col == 3 && row == 0) continue;
                                    if (col == 3 && row == 2) continue;
                                    float dx = ox + (7.1f + col * 1.62f) * u;
                                    float dy = oy + (8.9f + row * 1.85f) * u;
                                    g.FillEllipse(dot, dx, dy, 0.72f * u, 0.72f * u);
                                }
                            }
                            g.FillEllipse(dot, ox + 11.86f * u, oy + 9.55f * u, 0.72f * u, 0.72f * u);
                            g.FillEllipse(dot, ox + 11.86f * u, oy + 11.45f * u, 0.72f * u, 0.72f * u);
                            break;
                        }
                    case XiaoduDisplayStyle.Portable:
                        {
                            // 便携蓝牙音箱（炫彩版 / 电池款）：胶囊机身 + 顶部灯效 + 正面单元
                            using (GraphicsPath body = RoundedRect(new RectangleF(ox + 6.0f * u, oy + 2.6f * u, 12.4f * u, 17.8f * u), 5.8f * u))
                                g.DrawPath(pen, body);
                            g.DrawLine(thin, ox + 7.2f * u, oy + 8.4f * u, ox + 17.2f * u, oy + 8.4f * u);
                            g.FillEllipse(dot, ox + 8.4f * u, oy + 5.5f * u, 1.0f * u, 1.0f * u);
                            g.FillEllipse(dot, ox + 11.3f * u, oy + 4.6f * u, 1.0f * u, 1.0f * u);
                            g.FillEllipse(dot, ox + 14.2f * u, oy + 5.5f * u, 1.0f * u, 1.0f * u);
                            g.DrawEllipse(thin, ox + 9.9f * u, oy + 11.4f * u, 4.6f * u, 4.6f * u);
                            g.FillEllipse(dot, ox + 11.4f * u, oy + 12.9f * u, 1.6f * u, 1.6f * u);
                            g.DrawArc(pen, ox + 18.6f * u, oy + 8.0f * u, 3.4f * u, 7.6f * u, -48f, 96f);
                            break;
                        }
                    default:
                        {
                            // 经典无屏圆柱音箱：机身 + 顶部灯环 + 正面声波标识 + 右侧声波
                            using (GraphicsPath body = RoundedRect(new RectangleF(ox + 4.4f * u, oy + 6.4f * u, 12.6f * u, 15.0f * u), 4.2f * u))
                                g.DrawPath(pen, body);
                            g.DrawEllipse(pen, ox + 7.0f * u, oy + 2.2f * u, 7.4f * u, 4.0f * u);
                            g.DrawArc(thin, ox + 8.3f * u, oy + 3.3f * u, 4.8f * u, 2.0f * u, 200f, 140f);
                            g.DrawArc(thin, ox + 9.3f * u, oy + 10.6f * u, 3.2f * u, 3.2f * u, -55f, 110f);
                            g.FillEllipse(dot, ox + 10.4f * u, oy + 11.9f * u, 1.4f * u, 1.4f * u);
                            g.DrawArc(pen, ox + 17.0f * u, oy + 8.2f * u, 4.2f * u, 8.0f * u, -48f, 96f);
                            break;
                        }
                }
            }
        }

        public static void DrawBatteryGeneric(Graphics g, RectangleF box, Color color, float stroke)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = box.Width / 24f;
            float ox = box.X, oy = box.Y;
            using (Pen pen = MakePen(color, stroke * u))
            {
                RectangleF body = new RectangleF(ox + 2.5f * u, oy + 7f * u, 17f * u, 10.5f * u);
                using (GraphicsPath bp = RoundedRect(body, 2.2f * u)) g.DrawPath(pen, bp);
                RectangleF cap = new RectangleF(ox + 20f * u, oy + 10.2f * u, 2.4f * u, 4.1f * u);
                using (GraphicsPath cp = RoundedRect(cap, 0.8f * u)) g.FillPath(new SolidBrush(color), cp);
                RectangleF fill = new RectangleF(ox + 4.8f * u, oy + 9.3f * u, 8.5f * u, 5.9f * u);
                using (GraphicsPath fp = RoundedRect(fill, 1.0f * u)) g.FillPath(new SolidBrush(color), fp);
            }
        }

        public static void DrawPen(Graphics g, RectangleF box, Color color, float stroke)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = box.Width / 24f;
            float cx = box.X + 12f * u;
            float cy = box.Y + 12f * u;
            GraphicsState saved = g.Save();
            try
            {
                // 斜放的手写笔：笔尾在右上，笔尖指向左下
                g.TranslateTransform(cx, cy);
                g.RotateTransform(42f);
                using (Pen pen = MakePen(color, stroke * u))
                {
                    // 笔身：圆角长条，笔尾圆润
                    RectangleF body = new RectangleF(-2.55f * u, -7.9f * u, 5.1f * u, 12.3f * u);
                    using (GraphicsPath bp = RoundedRect(body, 2.55f * u))
                    {
                        g.DrawPath(pen, bp);
                    }
                    // 笔尖：从笔身收窄到尖端
                    using (GraphicsPath tip = new GraphicsPath())
                    {
                        tip.AddLine(-2.35f * u, 4.4f * u, -0.55f * u, 9.7f * u);
                        tip.AddLine(-0.55f * u, 9.7f * u, 0f, 10.9f * u);
                        tip.AddLine(0f, 10.9f * u, 0.55f * u, 9.7f * u);
                        tip.AddLine(0.55f * u, 9.7f * u, 2.35f * u, 4.4f * u);
                        g.DrawPath(pen, tip);
                    }
                    // 笔身与笔尖分界线
                    g.DrawLine(pen, -2.45f * u, 4.4f * u, 2.45f * u, 4.4f * u);
                    // 笔尾装饰线
                    using (Pen thin = MakePen(color, stroke * 0.72f * u))
                    {
                        g.DrawLine(thin, -1.55f * u, -4.8f * u, 1.55f * u, -4.8f * u);
                    }
                }
            }
            finally
            {
                g.Restore(saved);
            }
        }

        public static void DrawDevice(Graphics g, RectangleF box, DeviceKind kind, Color color, float stroke)
        {
            switch (kind)
            {
                case DeviceKind.Mouse: DrawMouse(g, box, color, stroke); break;
                case DeviceKind.Keyboard: DrawKeyboard(g, box, color, stroke); break;
                case DeviceKind.Headset: DrawHeadset(g, box, color, stroke); break;
                case DeviceKind.Speaker: DrawSpeaker(g, box, color, stroke); break;
                case DeviceKind.Pen: DrawPen(g, box, color, stroke); break;
                default: DrawBatteryGeneric(g, box, color, stroke); break;
            }
        }

        /// <summary>是否 Apple 品牌设备（AirPods / Beats / Mac 配件等），用于在设备卡片上显示 Apple 品牌标识而不是通用耳机图标。</summary>
        public static bool IsAppleDevice(DeviceState d)
        {
            if (d == null) return false;
            if (d.ApplePid > 0) return true;
            string key = d.Key ?? "";
            if (key.StartsWith("apple", StringComparison.OrdinalIgnoreCase)) return true;
            return IsAppleName(d.Name);
        }

        private static bool IsAppleName(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.Contains("apple") || n.Contains("airpods") || n.Contains("beats") || n.Contains("powerbeats")
                || n.Contains("macbook") || n.Contains("iphone") || n.Contains("ipad");
        }

        /// <summary>按识别出的设备型号返回 Apple 耳机图标：AirPods Max / AirPods Pro / AirPods（含各代与 AirPods 4）。</summary>
        public static AppleHeadphoneKind ResolveAppleHeadphoneKind(string deviceName)
        {
            if (string.IsNullOrEmpty(deviceName)) return AppleHeadphoneKind.None;
            string n = deviceName.ToLowerInvariant();
            if (n.IndexOf("airpods", StringComparison.Ordinal) < 0) return AppleHeadphoneKind.None;
            if (n.IndexOf("max", StringComparison.Ordinal) >= 0) return AppleHeadphoneKind.AirPodsMax;
            if (n.IndexOf("pro", StringComparison.Ordinal) >= 0) return AppleHeadphoneKind.AirPodsPro;
            return AppleHeadphoneKind.AirPods;
        }

        /// <summary>优先按硬件 PID 决定 AirPods 图标（改名设备也能画对），PID 未知时再按名称判断。</summary>
        public static AppleHeadphoneKind ResolveAppleHeadphoneKind(DeviceState d)
        {
            if (d == null) return AppleHeadphoneKind.None;
            if (d.ApplePid > 0)
            {
                int pid = d.ApplePid;
                if (pid == AirPodsModels.PidAirPodsMaxLightning || pid == AirPodsModels.PidAirPodsMaxUsbC)
                    return AppleHeadphoneKind.AirPodsMax;
                if (pid == AirPodsModels.PidAirPodsPro1 || pid == AirPodsModels.PidAirPodsPro2Lightning
                    || pid == AirPodsModels.PidAirPodsPro2UsbC || pid == AirPodsModels.PidAirPodsPro3)
                    return AppleHeadphoneKind.AirPodsPro;
                if (pid == AirPodsModels.PidAirPods1 || pid == AirPodsModels.PidAirPods2 || pid == AirPodsModels.PidAirPods3
                    || pid == AirPodsModels.PidAirPods4 || pid == AirPodsModels.PidAirPods4Anc
                    || pid == AirPodsModels.PidAirPods5 || pid == AirPodsModels.PidAirPods5Wireless)
                    return AppleHeadphoneKind.AirPods;
                return AppleHeadphoneKind.None; // Beats 等非 AirPods 的 Apple 音频设备使用 Apple 标识
            }
            return ResolveAppleHeadphoneKind(d.Name);
        }

        /// <summary>按识别出的设备型号返回华为耳机图标：FreeClip / FreeArc / FreeBuds Pro / 普通 FreeBuds。</summary>
        public static HuaweiHeadphoneKind ResolveHuaweiHeadphoneKind(string deviceName)
        {
            if (string.IsNullOrEmpty(deviceName)) return HuaweiHeadphoneKind.None;
            string n = deviceName.ToLowerInvariant();
            if (n.IndexOf("freeclip", StringComparison.Ordinal) >= 0) return HuaweiHeadphoneKind.FreeClip;
            if (n.IndexOf("freearc", StringComparison.Ordinal) >= 0) return HuaweiHeadphoneKind.FreeArc;
            if (n.IndexOf("freebuds", StringComparison.Ordinal) >= 0)
            {
                if (n.IndexOf("pro", StringComparison.Ordinal) >= 0) return HuaweiHeadphoneKind.FreeBudsPro;
                return HuaweiHeadphoneKind.FreeBuds;
            }
            return HuaweiHeadphoneKind.None;
        }

        /// <summary>v18.20：是否为索尼 WI-SP500（含“索尼 WI-SP500 / SONY WI-SP500 / WI-SP500”等写法）。</summary>
        public static bool IsSonyWisp500Name(string deviceName)
        {
            if (string.IsNullOrEmpty(deviceName)) return false;
            string n = deviceName.ToLowerInvariant();
            n = n.Replace("-", "").Replace(" ", "").Replace("_", "");
            return n.Contains("wisp500");
        }

        /// <summary>索尼 WI-SP500 专属图标（24 单位网格）：两只斜向胶囊耳机腔体 + 硅胶耳套 + 下方绕颈线缆环，
        /// 取官方产品图的粉色款造型（左小右大、腔体带网纹高光、耳套实心、线缆绕成环）。</summary>
        public static void DrawSonyWisp500(Graphics g, RectangleF box, Color color)
        {
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float u = Math.Min(box.Width, box.Height) / 24f;
            g.TranslateTransform(box.X, box.Y);
            g.ScaleTransform(u, u);
            try
            {
                Color glint = Color.FromArgb(118, 255, 255, 255);
                Color glintSoft = Color.FromArgb(72, 255, 255, 255);

                // 绕颈线缆：左线从腔体底端绕成大 U 形并在右下方回环；右线向下与回环交叉（对应官方粉色款线缆走向）
                using (Pen cable = new Pen(color, 1.0f))
                {
                    cable.StartCap = LineCap.Round;
                    cable.EndCap = LineCap.Round;
                    cable.LineJoin = LineJoin.Round;
                    using (GraphicsPath leftCable = new GraphicsPath())
                    {
                        leftCable.AddBezier(3.95f, 11.8f, 3.0f, 15.3f, 4.2f, 18.4f, 7.4f, 19.9f);
                        leftCable.AddBezier(7.4f, 19.9f, 10.6f, 21.3f, 14.4f, 20.9f, 17.2f, 19.4f);
                        leftCable.AddBezier(17.2f, 19.4f, 19.0f, 18.4f, 20.8f, 17.5f, 21.8f, 18.3f);
                        leftCable.AddBezier(21.8f, 18.3f, 22.6f, 19.0f, 21.8f, 19.9f, 20.5f, 19.7f);
                        g.DrawPath(cable, leftCable);
                    }
                    using (GraphicsPath rightCable = new GraphicsPath())
                    {
                        rightCable.AddBezier(12.7f, 11.25f, 12.2f, 14.3f, 12.5f, 17.1f, 14.5f, 18.9f);
                        rightCable.AddBezier(14.5f, 18.9f, 16.2f, 20.4f, 18.6f, 20.5f, 20.5f, 19.7f);
                        g.DrawPath(cable, rightCable);
                    }
                }

                // 左耳（稍小、靠后）：耳套朝内偏下，只露出小半圈；腔体为清晰斜向胶囊
                FillRotatedEllipse(g, 6.95f, 8.65f, 1.22f, 1.62f, -10f, color);
                FillRotatedEllipse(g, 7.08f, 8.6f, 0.55f, 0.84f, -10f, glint);
                FillRotatedCapsule(g, 5.9f, 9.4f, 2.4f, 6.2f, 1.2f, 42f, color);
                FillRotatedCapsule(g, 5.55f, 9.05f, 0.45f, 2.6f, 0.22f, 42f, glint);
                FillRotatedCapsule(g, 6.25f, 10.35f, 0.36f, 1.7f, 0.18f, 42f, glintSoft);
                FillRotatedEllipse(g, 3.84f, 11.68f, 0.42f, 0.42f, 0f, glintSoft);

                // 右耳（稍大、靠前，带 SONY 网纹感的短高光条）
                FillRotatedEllipse(g, 13.35f, 7.6f, 1.46f, 1.86f, -10f, color);
                FillRotatedEllipse(g, 13.54f, 7.55f, 0.66f, 0.96f, -10f, glint);
                FillRotatedCapsule(g, 15.0f, 8.4f, 2.82f, 7.3f, 1.41f, 42f, color);
                FillRotatedCapsule(g, 14.52f, 8.02f, 0.55f, 3.1f, 0.27f, 42f, glint);
                FillRotatedCapsule(g, 15.45f, 9.55f, 0.42f, 2.05f, 0.21f, 42f, glintSoft);
                FillRotatedEllipse(g, 12.56f, 11.12f, 0.5f, 0.5f, 0f, glintSoft);
            }
            finally
            {
                g.Restore(gs);
            }
        }

        /// <summary>品牌化设备图标：华为 FreeClip / FreeArc / FreeBuds 按识别系列显示专属图标，
        /// Apple 耳机按识别型号显示 AirPods / AirPods Pro / AirPods Max 剪影，
        /// 索尼 WI-SP500 显示专属颈挂耳机图标，其他 Apple 设备显示 Apple 标识，其余设备沿用按设备类型的线稿图标。</summary>
        public static void DrawDevice(Graphics g, RectangleF box, DeviceState d, Color color, float stroke)
        {
            if (d == null) { DrawBatteryGeneric(g, box, color, stroke); return; }
            if (IsXiaoduName(d.Name) || (d.Key ?? "").StartsWith("xiaodu:", StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrEmpty(d.PluginIcon) && d.PluginIcon.StartsWith("xiaodu:", StringComparison.OrdinalIgnoreCase)))
            {
                DrawXiaoduSpeaker(g, box, color, stroke, ParseXiaoduStyle(d.PluginIcon, d.Name));
                return;
            }
            if (IsSonyWisp500Name(d.Name)) { DrawSonyWisp500(g, box, color); return; }
            HuaweiHeadphoneKind hw = ResolveHuaweiHeadphoneKind(d.Name);
            if (hw != HuaweiHeadphoneKind.None) { DrawHuaweiHeadphone(g, box, hw, color); return; }
            if (IsAppleDevice(d))
            {
                AppleHeadphoneKind hk = ResolveAppleHeadphoneKind(d);
                if (hk != AppleHeadphoneKind.None) { DrawAppleHeadphone(g, box, hk, color); return; }
                DrawAppleLogo(g, box, color);
                return;
            }
            DrawDevice(g, box, d.Kind, color, stroke);
        }

        /// <summary>已知设备名称时的品牌化图标（用于连接弹窗等只有名称和类型的场景）。</summary>
        public static void DrawDeviceForName(Graphics g, RectangleF box, DeviceKind kind, string name, Color color, float stroke)
        {
            if (IsXiaoduName(name))
            {
                DrawXiaoduSpeaker(g, box, color, stroke, ParseXiaoduStyle("", name));
                return;
            }
            if (IsSonyWisp500Name(name)) { DrawSonyWisp500(g, box, color); return; }
            HuaweiHeadphoneKind hw = ResolveHuaweiHeadphoneKind(name);
            if (hw != HuaweiHeadphoneKind.None) { DrawHuaweiHeadphone(g, box, hw, color); return; }
            if (IsAppleName(name))
            {
                AppleHeadphoneKind hk = ResolveAppleHeadphoneKind(name);
                if (hk != AppleHeadphoneKind.None) { DrawAppleHeadphone(g, box, hk, color); return; }
                DrawAppleLogo(g, box, color);
                return;
            }
            DrawDevice(g, box, kind, color, stroke);
        }

        private static void FillRotatedEllipse(Graphics g, float cx, float cy, float rx, float ry, float angle, Color color)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, cy);
            if (angle != 0f) g.RotateTransform(angle);
            using (SolidBrush b = new SolidBrush(color))
                g.FillEllipse(b, -rx, -ry, rx * 2f, ry * 2f);
            g.Restore(st);
        }

        private static void FillRotatedCapsule(Graphics g, float cx, float cy, float w, float h, float radius, float angle, Color color)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, cy);
            if (angle != 0f) g.RotateTransform(angle);
            using (GraphicsPath p = RoundedRect(new RectangleF(-w / 2f, -h / 2f, w, h), radius))
            using (SolidBrush b = new SolidBrush(color))
                g.FillPath(b, p);
            g.Restore(st);
        }

        /// <summary>Apple 耳机型号剪影图标（24 单位网格，实心填充，与苹果官方 AirPods / AirPods Pro / AirPods Max 图标造型一致）。</summary>
        public static void DrawAppleHeadphone(Graphics g, RectangleF box, AppleHeadphoneKind kind, Color color)
        {
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float u = Math.Min(box.Width, box.Height) / 24f;
            g.TranslateTransform(box.X, box.Y);
            g.ScaleTransform(u, u);
            if (kind == AppleHeadphoneKind.AirPodsMax) DrawAirPodsMaxShape(g, color);
            else if (kind == AppleHeadphoneKind.AirPodsPro) DrawAirPodsProShape(g, color);
            else DrawAirPodsShape(g, color);
            g.Restore(gs);
        }

        private static void DrawAirPodsShape(Graphics g, Color color)
        {
            Color glint = Color.FromArgb(125, 255, 255, 255);
            Color glintSoft = Color.FromArgb(78, 255, 255, 255);
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                float mx = left ? -1f : 1f;
                // 耳机头：外高内低的圆润豆状，耳机柄位于靠内侧
                FillRotatedEllipse(g, 12f + mx * 4.45f, 8.05f, 4.3f, 3.85f, mx * -22f, color);
                FillRotatedCapsule(g, 12f + mx * 3.2f, 15.25f, 3.55f, 10.6f, 1.78f, 0f, color);
                // 外侧高光与底部小反光（半透明，叠在深色剪影上呈现官方图标的亮面质感）
                FillRotatedEllipse(g, 12f + mx * 5.85f, 6.55f, 1.5f, 0.82f, mx * -22f, glint);
                FillRotatedEllipse(g, 12f + mx * 6.55f, 8.9f, 0.5f, 0.85f, mx * -22f, glintSoft);
            }
        }

        private static void DrawAirPodsProShape(Graphics g, Color color)
        {
            Color glint = Color.FromArgb(140, 255, 255, 255);
            Color glintSoft = Color.FromArgb(88, 255, 255, 255);
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                float mx = left ? -1f : 1f;
                // 耳机柄更短更粗，位于靠内侧
                FillRotatedCapsule(g, 12f + mx * 3.35f, 15.45f, 4.0f, 10.8f, 2.0f, 0f, color);
                // 耳机主体
                FillRotatedEllipse(g, 12f + mx * 3.55f, 8.2f, 4.0f, 3.85f, mx * -12f, color);
                // 外侧硅胶耳塞套（明显向外凸出，区别于普通 AirPods 的豆状耳机头）
                FillRotatedEllipse(g, 12f + mx * 7.75f, 7.55f, 2.55f, 3.2f, mx * 24f, color);
                // 耳塞套环形高光 + 主体小亮点
                FillRotatedEllipse(g, 12f + mx * 8.15f, 7.25f, 0.98f, 1.5f, mx * 24f, glint);
                FillRotatedEllipse(g, 12f + mx * 2.45f, 6.3f, 0.7f, 0.45f, mx * -12f, glintSoft);
            }
        }

        private static void DrawAirPodsMaxShape(Graphics g, Color color)
        {
            Color glint = Color.FromArgb(120, 255, 255, 255);
            Color glintSoft = Color.FromArgb(90, 255, 255, 255);
            // 头梁：粗圆弧 + 靠近顶部的一道细高光弧
            using (Pen band = MakePen(color, 2.05f))
                g.DrawArc(band, 3.55f, 4.15f, 16.9f, 15.5f, 186f, 168f);
            using (Pen shine = new Pen(glint, 0.55f))
            {
                shine.StartCap = LineCap.Round;
                shine.EndCap = LineCap.Round;
                g.DrawArc(shine, 5.55f, 5.85f, 12.9f, 11.7f, 205f, 130f);
            }
            // 左右耳罩：上端略向中间收拢的胶囊，内部细高光条
            FillRotatedCapsule(g, 6.65f, 15.7f, 5.4f, 11.6f, 2.68f, 13f, color);
            FillRotatedCapsule(g, 17.35f, 15.7f, 5.4f, 11.6f, 2.68f, -13f, color);
            FillRotatedCapsule(g, 7.7f, 14.95f, 0.65f, 5.3f, 0.32f, 13f, glintSoft);
            FillRotatedCapsule(g, 16.3f, 14.95f, 0.65f, 5.3f, 0.32f, -13f, glintSoft);
        }

        private static Color WithAlpha(Color c, float factor)
        {
            int a = (int)Math.Round(c.A * factor);
            if (a < 0) a = 0;
            if (a > 255) a = 255;
            return Color.FromArgb(a, c.R, c.G, c.B);
        }

        /// <summary>华为耳机系列图标（24 单位网格）：FreeClip 线稿、FreeArc 耳挂双耳、FreeBuds Pro 入耳式双耳（黑灰双色风格）、普通 FreeBuds 双耳。</summary>
        public static void DrawHuaweiHeadphone(Graphics g, RectangleF box, HuaweiHeadphoneKind kind, Color color)
        {
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float u = Math.Min(box.Width, box.Height) / 24f;
            g.TranslateTransform(box.X, box.Y);
            g.ScaleTransform(u, u);
            if (kind == HuaweiHeadphoneKind.FreeClip) DrawHuaweiFreeClipShape(g, color);
            else if (kind == HuaweiHeadphoneKind.FreeArc) DrawHuaweiFreeArcShape(g, color);
            else if (kind == HuaweiHeadphoneKind.FreeBudsPro) DrawHuaweiFreeBudsProShape(g, color);
            else DrawHuaweiFreeBudsShape(g, color);
            g.Restore(gs);
        }

        /// <summary>FreeClip 耳夹耳机：对照华为官方说明图 1，由顶部 C 形桥拱与左下、右下两个圆形声学球组成的线稿图标。</summary>
        private static void DrawHuaweiFreeClipShape(Graphics g, Color color)
        {
            using (Pen pen = MakePen(color, 2.0f))
            {
                using (GraphicsPath bridge = new GraphicsPath())
                {
                    bridge.AddBezier(9.1f, 12.35f, 9.42f, 8.4f, 9.72f, 4.85f, 12.0f, 4.85f);
                    bridge.AddBezier(12.0f, 4.85f, 14.28f, 4.85f, 14.56f, 8.4f, 14.9f, 12.95f);
                    g.DrawPath(pen, bridge);
                }
                g.DrawEllipse(pen, 3.9f, 10.85f, 8.8f, 8.8f);
                g.DrawEllipse(pen, 11.2f, 12.25f, 8.4f, 8.4f);
            }
        }

        private static void DrawHuaweiFreeArcBud(Graphics g, float cx, float cy, Color tipColor, Color hookColor)
        {
            // 耳挂：C 形弧线从左上绕过顶部、右侧到底部，尾端加粗形成耳挂末端
            using (Pen hook = MakePen(hookColor, 2.05f))
            {
                g.DrawArc(hook, cx - 4.3f, cy - 4.45f, 8.6f, 8.9f, 185f, 300f);
            }
            float tailX = cx + 4.3f * (float)Math.Cos(125.0 * Math.PI / 180.0);
            float tailY = cy + 4.45f * (float)Math.Sin(125.0 * Math.PI / 180.0);
            FillRotatedEllipse(g, tailX - 0.35f, tailY + 0.25f, 1.35f, 1.55f, -35f, hookColor);
            // 声学球（黑色耳塞豆）
            FillRotatedEllipse(g, cx - 0.85f, cy + 0.05f, 2.4f, 3.65f, -32f, tipColor);
            FillRotatedEllipse(g, cx - 1.55f, cy - 1.05f, 0.62f, 1.0f, -32f, Color.FromArgb(80, 255, 255, 255));
        }

        /// <summary>FreeArc 耳挂耳机：对照华为官方说明图 2，斜向排列的两只耳挂耳机（实心声学球 + 半透明耳挂）+ 右侧绿色指示条。</summary>
        private static void DrawHuaweiFreeArcShape(Graphics g, Color color)
        {
            Color hook = WithAlpha(color, 0.56f);
            DrawHuaweiFreeArcBud(g, 7.9f, 9.25f, color, hook);
            DrawHuaweiFreeArcBud(g, 15.8f, 15.95f, color, hook);
            // 官方图标右侧的绿色指示灯条
            FillRotatedCapsule(g, 21.35f, 9.75f, 1.25f, 3.25f, 0.62f, 0f, Color.FromArgb(255, 62, 199, 88));
        }

        /// <summary>FreeBuds Pro 系列：按第二张图（FreeArc）的黑灰双色绘制风格原创的入耳式双耳图标——
        /// 实心硅胶耳塞套 + 半透明耳机主体与耳机柄，保留 FreeBuds Pro 的典型入耳式造型。</summary>
        private static void DrawHuaweiFreeBudsProShape(Graphics g, Color color)
        {
            Color body = WithAlpha(color, 0.56f);
            Color glint = Color.FromArgb(105, 255, 255, 255);
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                float mx = left ? -1f : 1f;
                // 耳机柄与主体（灰色半透明，对应图 2 耳挂的灰色部分）
                FillRotatedCapsule(g, 12f + mx * 3.35f, 15.55f, 3.45f, 10.0f, 1.72f, 0f, body);
                FillRotatedEllipse(g, 12f + mx * 3.65f, 8.95f, 3.65f, 4.05f, mx * -14f, body);
                // 硅胶耳塞套（实心深色，对应图 2 的黑色耳塞豆）
                FillRotatedEllipse(g, 12f + mx * 7.05f, 7.45f, 2.2f, 3.05f, mx * 24f, color);
                // 高光细节：耳塞套环形亮点 + 耳机柄细高光
                FillRotatedEllipse(g, 12f + mx * 7.4f, 7.1f, 0.8f, 1.35f, mx * 24f, glint);
                FillRotatedCapsule(g, 12f + mx * 3.35f, 15.7f, 0.55f, 5.0f, 0.27f, 0f, glint);
            }
        }

        /// <summary>普通 FreeBuds 系列：半入耳式双耳剪影（圆润耳机头 + 短耳机柄）。</summary>
        private static void DrawHuaweiFreeBudsShape(Graphics g, Color color)
        {
            Color glint = Color.FromArgb(120, 255, 255, 255);
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                float mx = left ? -1f : 1f;
                FillRotatedEllipse(g, 12f + mx * 4.15f, 8.35f, 4.0f, 3.75f, mx * -20f, color);
                FillRotatedCapsule(g, 12f + mx * 3.15f, 15.35f, 3.4f, 10.3f, 1.7f, 0f, color);
                FillRotatedEllipse(g, 12f + mx * 5.5f, 6.9f, 1.35f, 0.78f, mx * -20f, glint);
                FillRotatedEllipse(g, 12f + mx * 6.1f, 9.05f, 0.48f, 0.8f, mx * -20f, Color.FromArgb(75, 255, 255, 255));
            }
        }

        private static PointF ApplePoint(RectangleF box, float u, float x, float y)
        {
            // 24 单位坐标系内留 1 单位边距，避免叶片/底部贴到图标框边缘
            return new PointF(box.X + (x * 0.92f + 1.0f) * u, box.Y + (y * 0.92f + 1.0f) * u);
        }

        /// <summary>Apple 品牌标识（实心剪影：带缺口苹果 + 顶部叶片），矢量绘制，24 单位网格。</summary>
        public static void DrawAppleLogo(Graphics g, RectangleF box, Color color)
        {
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = box.Width / 24f;
            using (GraphicsPath p = new GraphicsPath())
            {
                // 苹果主体
                p.StartFigure();
                p.AddBezier(ApplePoint(box, u, 12.152f, 6.896f), ApplePoint(box, u, 11.204f, 6.896f), ApplePoint(box, u, 9.737f, 5.818f), ApplePoint(box, u, 8.192f, 5.856f));
                p.AddBezier(ApplePoint(box, u, 8.192f, 5.856f), ApplePoint(box, u, 6.152f, 5.883f), ApplePoint(box, u, 4.282f, 7.039f), ApplePoint(box, u, 3.231f, 8.870f));
                p.AddBezier(ApplePoint(box, u, 3.231f, 8.870f), ApplePoint(box, u, 1.114f, 12.545f), ApplePoint(box, u, 2.685f, 17.973f), ApplePoint(box, u, 4.750f, 20.960f));
                p.AddBezier(ApplePoint(box, u, 4.750f, 20.960f), ApplePoint(box, u, 5.763f, 22.414f), ApplePoint(box, u, 6.958f, 24.050f), ApplePoint(box, u, 8.542f, 23.999f));
                p.AddBezier(ApplePoint(box, u, 8.542f, 23.999f), ApplePoint(box, u, 10.062f, 23.934f), ApplePoint(box, u, 10.632f, 23.012f), ApplePoint(box, u, 12.477f, 23.012f));
                p.AddBezier(ApplePoint(box, u, 12.477f, 23.012f), ApplePoint(box, u, 14.308f, 23.012f), ApplePoint(box, u, 14.827f, 23.999f), ApplePoint(box, u, 16.437f, 23.960f));
                p.AddBezier(ApplePoint(box, u, 16.437f, 23.960f), ApplePoint(box, u, 18.074f, 23.934f), ApplePoint(box, u, 19.113f, 22.480f), ApplePoint(box, u, 20.113f, 21.012f));
                p.AddBezier(ApplePoint(box, u, 20.113f, 21.012f), ApplePoint(box, u, 21.269f, 19.324f), ApplePoint(box, u, 21.749f, 17.687f), ApplePoint(box, u, 21.775f, 17.597f));
                p.AddBezier(ApplePoint(box, u, 21.775f, 17.597f), ApplePoint(box, u, 21.736f, 17.584f), ApplePoint(box, u, 18.593f, 16.376f), ApplePoint(box, u, 18.555f, 12.740f));
                p.AddBezier(ApplePoint(box, u, 18.555f, 12.740f), ApplePoint(box, u, 18.529f, 9.700f), ApplePoint(box, u, 21.035f, 8.246f), ApplePoint(box, u, 21.152f, 8.181f));
                p.AddBezier(ApplePoint(box, u, 21.152f, 8.181f), ApplePoint(box, u, 19.723f, 6.091f), ApplePoint(box, u, 17.529f, 5.857f), ApplePoint(box, u, 16.762f, 5.805f));
                p.AddBezier(ApplePoint(box, u, 16.762f, 5.805f), ApplePoint(box, u, 14.762f, 5.649f), ApplePoint(box, u, 13.087f, 6.895f), ApplePoint(box, u, 12.152f, 6.895f));
                p.CloseFigure();
                // 顶部叶片
                p.StartFigure();
                p.AddBezier(ApplePoint(box, u, 15.530f, 3.830f), ApplePoint(box, u, 16.373f, 2.818f), ApplePoint(box, u, 16.930f, 1.403f), ApplePoint(box, u, 16.775f, 0.000f));
                p.AddBezier(ApplePoint(box, u, 16.775f, 0.000f), ApplePoint(box, u, 15.568f, 0.052f), ApplePoint(box, u, 14.113f, 0.805f), ApplePoint(box, u, 13.243f, 1.818f));
                p.AddBezier(ApplePoint(box, u, 13.243f, 1.818f), ApplePoint(box, u, 12.463f, 2.714f), ApplePoint(box, u, 11.789f, 4.156f), ApplePoint(box, u, 11.970f, 5.532f));
                p.AddBezier(ApplePoint(box, u, 11.970f, 5.532f), ApplePoint(box, u, 13.308f, 5.636f), ApplePoint(box, u, 14.685f, 4.844f), ApplePoint(box, u, 15.529f, 3.831f));
                p.CloseFigure();
                p.FillMode = FillMode.Winding;
                using (SolidBrush b = new SolidBrush(color))
                    g.FillPath(b, p);
            }
            g.Restore(gs);
        }

        /// <summary>BatteryHub 语义：充电中的蓝色闪电（矢量绘制，任意 DPI 都清晰）。</summary>
        public static void DrawBolt(Graphics g, RectangleF box, Color color)
        {
            float x = box.X, y = box.Y, w = box.Width, h = box.Height;
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddPolygon(new PointF[]
                {
                    new PointF(x + w * 0.60f, y + h * 0.02f),
                    new PointF(x + w * 0.16f, y + h * 0.56f),
                    new PointF(x + w * 0.46f, y + h * 0.56f),
                    new PointF(x + w * 0.36f, y + h * 0.98f),
                    new PointF(x + w * 0.86f, y + h * 0.40f),
                    new PointF(x + w * 0.54f, y + h * 0.40f)
                });
                p.CloseFigure();
                GraphicsState gs = g.Save();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush b = new SolidBrush(color))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(0.8f, w * 0.045f)))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, p);
                }
                g.Restore(gs);
            }
        }

        /// <summary>BatteryHub 语义：充满且仍接通电源时的绿色对勾。</summary>
        public static void DrawCheck(Graphics g, RectangleF box, Color color, float stroke)
        {
            float x = box.X, y = box.Y, w = box.Width, h = box.Height;
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen p = new Pen(color, stroke))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                PointF[] pts = new PointF[]
                {
                    new PointF(x + w * 0.12f, y + h * 0.56f),
                    new PointF(x + w * 0.40f, y + h * 0.82f),
                    new PointF(x + w * 0.90f, y + h * 0.18f)
                };
                g.DrawLines(p, pts);
            }
            g.Restore(gs);
        }

        /// <summary>线描设置齿轮：8 齿外轮廓 + 中心圆环，用于主界面右上角设置入口与设置页标题。</summary>
        public static void DrawGear(Graphics g, RectangleF box, Color color, float stroke)
        {
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float size = Math.Min(box.Width, box.Height);
            float cx = box.X + box.Width / 2f;
            float cy = box.Y + box.Height / 2f;
            float outer = size * 0.43f;
            float root = size * 0.31f;
            int teeth = 8;
            PointF[] pts = new PointF[teeth * 4];
            for (int i = 0; i < teeth; i++)
            {
                double center = i * (Math.PI * 2.0 / teeth);
                double halfTooth = Math.PI / 180.0 * 10.5;
                double halfRoot = Math.PI / 180.0 * 15.5;
                pts[i * 4 + 0] = new PointF(cx + (float)Math.Cos(center - halfRoot) * root, cy + (float)Math.Sin(center - halfRoot) * root);
                pts[i * 4 + 1] = new PointF(cx + (float)Math.Cos(center - halfTooth) * outer, cy + (float)Math.Sin(center - halfTooth) * outer);
                pts[i * 4 + 2] = new PointF(cx + (float)Math.Cos(center + halfTooth) * outer, cy + (float)Math.Sin(center + halfTooth) * outer);
                pts[i * 4 + 3] = new PointF(cx + (float)Math.Cos(center + halfRoot) * root, cy + (float)Math.Sin(center + halfRoot) * root);
            }
            using (Pen pen = new Pen(color, stroke))
            {
                pen.LineJoin = LineJoin.Round;
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawPolygon(pen, pts);
            }
            float hub = size * 0.15f;
            using (Pen hp = new Pen(color, stroke))
                g.DrawEllipse(hp, cx - hub, cy - hub, hub * 2f, hub * 2f);
            g.Restore(gs);
        }

        private static Bitmap _appLogo;

        private static Bitmap AppLogo
        {
            get
            {
                if (_appLogo != null) return _appLogo;
                try
                {
                    using (Stream s = typeof(IconPainter).Assembly.GetManifestResourceStream("PeripheralBattery.app_logo.png"))
                    {
                        if (s != null)
                        {
                            using (Image img = Image.FromStream(s))
                                _appLogo = new Bitmap(img);
                        }
                    }
                }
                catch { }
                return _appLogo;
            }
        }

        /// <summary>绘制“掌外 / ZhangwaiHub”品牌图标；资源缺失时回退主题色圆角块。</summary>
        public static void DrawAppLogo(Graphics g, RectangleF box)
        {
            Bitmap logo = AppLogo;
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (logo != null)
            {
                g.DrawImage(logo, box);
            }
            else
            {
                using (GraphicsPath path = RoundedRect(box, box.Width * 0.22f))
                using (LinearGradientBrush brush = new LinearGradientBrush(box, GlassUi.Current.Primary, GlassUi.Current.PrimarySecond, 60f))
                    g.FillPath(brush, path);
                DrawMouse(g, new RectangleF(box.X + box.Width * 0.24f, box.Y + box.Height * 0.20f, box.Width * 0.46f, box.Height * 0.58f), Color.White, 1.6f);
            }
            g.Restore(gs);
        }

        /// <summary>
        /// v18.44.6：任务栏播放状态矢量图标。state 0=桌面歌词已开启/等待播放（音符），
        /// 1=播放中（随 phase 变化的动态均衡器），2=已暂停（双竖条）。
        /// </summary>
        public static void DrawPlaybackIndicator(Graphics g, RectangleF box, int state, float phase, Color color)
        {
            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float w = box.Width, h = box.Height;
            using (SolidBrush sb = new SolidBrush(color))
            {
                if (state == 2)
                {
                    float bw = Math.Max(2f, w * 0.20f);
                    float bh = h * 0.62f;
                    float y = box.Y + (h - bh) / 2f;
                    using (GraphicsPath p1 = RoundedRect(new RectangleF(box.X + w * 0.22f, y, bw, bh), bw / 2f))
                    using (GraphicsPath p2 = RoundedRect(new RectangleF(box.X + w * 0.58f, y, bw, bh), bw / 2f))
                    {
                        g.FillPath(sb, p1);
                        g.FillPath(sb, p2);
                    }
                }
                else if (state == 1)
                {
                    float bw = Math.Max(2f, w * 0.18f);
                    float x0 = box.X + w * 0.11f;
                    float step = w * 0.35f;
                    for (int i = 0; i < 3; i++)
                    {
                        float ph = phase * (float)Math.PI * 2f + i * 1.85f;
                        float k = 0.5f + 0.5f * (float)Math.Sin(ph);
                        float bh = h * (0.30f + 0.52f * k);
                        float y = box.Y + (h - bh) / 2f;
                        using (GraphicsPath bp = RoundedRect(new RectangleF(x0 + i * step, y, bw, bh), bw / 2f))
                            g.FillPath(sb, bp);
                    }
                }
                else
                {
                    float stemX = box.X + w * 0.62f;
                    float stemTop = box.Y + h * 0.12f;
                    float stemBottom = box.Y + h * 0.70f;
                    using (Pen pen = new Pen(color, Math.Max(1.6f, w * 0.095f)))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        g.DrawLine(pen, stemX, stemTop, stemX, stemBottom);
                        using (GraphicsPath flag = new GraphicsPath())
                        {
                            flag.AddBezier(stemX, stemTop,
                                stemX + w * 0.20f, stemTop + h * 0.04f,
                                stemX + w * 0.30f, stemTop + h * 0.18f,
                                stemX + w * 0.20f, stemTop + h * 0.34f);
                            g.DrawPath(pen, flag);
                        }
                    }
                    FillRotatedEllipse(g, box.X + w * 0.41f, box.Y + h * 0.73f, w * 0.24f, h * 0.15f, -22f, color);
                }
            }
            g.Restore(gs);
        }

        public static Icon CreateAppIcon()
        {
            try
            {
                using (Stream s = typeof(IconPainter).Assembly.GetManifestResourceStream("PeripheralBattery.app.ico"))
                {
                    if (s != null)
                    {
                        using (Icon tmp = new Icon(s))
                            return (Icon)tmp.Clone();
                    }
                }
            }
            catch { }

            using (Bitmap bmp = new Bitmap(64, 64, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    RectangleF bg = new RectangleF(2, 2, 60, 60);
                    GlassTheme th = GlassUi.Current;
                    using (GraphicsPath path = RoundedRect(bg, 15f))
                    using (LinearGradientBrush brush = new LinearGradientBrush(new PointF(0, 0), new PointF(64, 64), th.Primary, th.PrimarySecond))
                    {
                        g.FillPath(brush, path);
                    }
                    DrawMouse(g, new RectangleF(8, 10, 26, 44), Color.White, 2.0f);
                    DrawKeyboard(g, new RectangleF(28, 24, 30, 30), Color.White, 2.0f);
                }
                IntPtr h = bmp.GetHicon();
                try
                {
                    using (Icon tmp = Icon.FromHandle(h))
                    {
                        return (Icon)tmp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(h);
                }
            }
        }
    }
}