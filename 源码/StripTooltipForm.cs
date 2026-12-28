using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>任务栏电量条的悬浮详情提示：液态玻璃卡片，紧邻对应设备图标/电量上方，鼠标移开即自动消失。</summary>
    public sealed class StripTooltipForm : Form
    {
        private const float W = 320f;
        private DeviceState _device;
        public int Threshold = 15;
        private readonly Font _fName = new Font("Microsoft YaHei UI", 10.4f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fPct = new Font("Microsoft YaHei UI", 13.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBody = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular, GraphicsUnit.Point);

        public StripTooltipForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            Text = "设备详情";
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(240, 246, 252);
            DoubleBuffered = true;
            Opacity = 0.97;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT：不拦截鼠标，离开电量条即隐藏
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        public void ShowFor(DeviceState d, Rectangle itemScreen)
        {
            if (d == null || itemScreen.Width <= 0) { HideTip(); return; }
            _device = d;
            bool histOnly = !d.HasPercent && d.HasHistoryValue;
            bool hasHint = histOnly || d.IsStaleReading || d.ChargingInferred;
            float h = d.HasParts ? 150f : 132f;
            if (hasHint) h += 18f; // v18.19：为非最新电量/推断充电提示预留一行，任何设备都通用
            int w = (int)Math.Ceiling(W);
            int hh = (int)Math.Ceiling(h);
            Rectangle wa = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.WorkingArea : new Rectangle(0, 0, 1920, 1080);
            try
            {
                Screen sc = Screen.FromRectangle(itemScreen);
                if (sc != null) wa = sc.WorkingArea;
            }
            catch { }
            int x = itemScreen.Left + itemScreen.Width / 2 - w / 2;
            if (x < wa.Left + 6) x = wa.Left + 6;
            if (x + w > wa.Right - 6) x = wa.Right - 6 - w;
            int y = itemScreen.Top - hh - 10;
            if (y < wa.Top + 6) y = itemScreen.Bottom + 10;
            Rectangle screen = new Rectangle(x, y, w, hh);
            if (Visible && Bounds == screen)
            {
                Size = new Size(w, hh);
                Invalidate();
                return;
            }
            Bounds = screen;
            try
            {
                using (GraphicsPath gp = GlassUi.Round(new RectangleF(0, 0, w, hh), 16f))
                    Region = new Region(gp);
            }
            catch { }
            if (!Visible) Show();
            Invalidate();
            try
            {
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            catch { }
        }

        public void HideTip()
        {
            if (Visible) Hide();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _fName.Dispose(); _fPct.Dispose(); _fBody.Dispose(); _fSmall.Dispose(); } catch { }
            base.OnFormClosed(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            DeviceState d = _device;
            if (d == null) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            RectangleF full = new RectangleF(0, 0, Width, Height);
            GlassUi.PaintAuroraBackdrop(g, full, null, 0f);
            using (GraphicsPath fp = GlassUi.Round(new RectangleF(0.75f, 0.75f, Width - 1.5f, Height - 1.5f), 16f))
            using (LinearGradientBrush fb = new LinearGradientBrush(new PointF(0, 0), new PointF(Width, Height),
                Color.FromArgb(238, 255, 255, 255), Color.FromArgb(200, 255, 255, 255)))
            using (Pen pen = new Pen(fb, 1.4f))
                g.DrawPath(pen, fp);
            using (SolidBrush wash = new SolidBrush(Color.FromArgb(64, 246, 250, 255)))
            using (GraphicsPath wp = GlassUi.Round(new RectangleF(3f, 3f, Width - 6f, Height - 6f), 14f))
                g.FillPath(wash, wp);

            GlassTheme th = GlassUi.Current;
            // 图标
            RectangleF tile = new RectangleF(14f, 14f, 36f, 36f);
            using (GraphicsPath tp = GlassUi.Round(tile, 11f))
            using (LinearGradientBrush ib = new LinearGradientBrush(tile, Color.FromArgb(242, th.Primary), Color.FromArgb(236, th.PrimarySecond), 60f))
                g.FillPath(ib, tp);
            IconPainter.DrawDevice(g, new RectangleF(tile.X + 8f, tile.Y + 8f, 20f, 20f), d, Color.White, 1.6f);

            // 名称
            using (SolidBrush nb = new SolidBrush(Color.FromArgb(255, 15, 23, 42)))
            using (StringFormat nf = new StringFormat())
            {
                nf.Trimming = StringTrimming.EllipsisCharacter;
                nf.FormatFlags = StringFormatFlags.NoWrap;
                nf.LineAlignment = StringAlignment.Center;
                g.DrawString(string.IsNullOrEmpty(d.Name) ? "未知设备" : d.Name, _fName, nb, new RectangleF(58f, 13f, Width - 58f - 14f, 22f), nf);
            }
            // 连接状态小字
            string conn = d.Connected ? (string.IsNullOrEmpty(d.Via) ? "已连接" : "已连接 · " + d.Via) : "未连接 · 已配对";
            using (SolidBrush cb = new SolidBrush(Color.FromArgb(255, 71, 85, 105)))
            using (StringFormat cf = new StringFormat())
            {
                cf.Trimming = StringTrimming.EllipsisCharacter;
                cf.FormatFlags = StringFormatFlags.NoWrap;
                cf.LineAlignment = StringAlignment.Center;
                g.DrawString(conn, _fSmall, cb, new RectangleF(58f, 33f, Width - 58f - 14f, 16f), cf);
            }

            using (Pen sep = new Pen(Color.FromArgb(80, 255, 255, 255), 1f))
                g.DrawLine(sep, 14f, 56f, Width - 14f, 56f);

            // 电量行（v18.19：全局适配——有实时值显示实时/上次读数，无实时值但有历史值显示「上次 xx%」，
            // 并对非最新读数给出明确文字提示，不再只显示未知/--）
            bool histOnly = !d.HasPercent && d.HasHistoryValue;
            bool staleNow = d.IsStaleReading;
            bool chargeInferred = d.ChargingInferred;
            string pct;
            Color pctColor;
            if (d.HasPercent)
            {
                pct = (d.Coarse ? "≈" : "") + d.Percent + "%";
                pctColor = d.Charging ? Color.FromArgb(255, 37, 99, 235) : ((d.Live && d.Connected) ? Color.FromArgb(255, 5, 150, 105) : Color.FromArgb(255, 100, 116, 139));
                if (!d.Charging && d.Percent <= Math.Max(15, Threshold) && d.Live) pctColor = Color.FromArgb(255, 220, 38, 38);
            }
            else if (histOnly)
            {
                pct = "上次 " + d.HistoryPercent + "%";
                pctColor = Color.FromArgb(255, 100, 116, 139);
            }
            else
            {
                pct = (d.Note != null && d.Note.IndexOf("仅资料", StringComparison.Ordinal) >= 0) ? "仅资料" : "未知电量";
                pctColor = Color.FromArgb(255, th.PrimaryDeep);
            }
            using (SolidBrush pb = new SolidBrush(pctColor))
                g.DrawString(pct, _fPct, pb, new PointF(14f, 60f));

            string time = "";
            if (d.HasPercent)
            {
                DateTime ts = d.UpdatedUtc > new DateTime(2020, 1, 1) ? d.UpdatedUtc : d.HistoryUtc;
                if (staleNow)
                    time = ts > new DateTime(2020, 1, 1) ? ("上次 " + ts.ToLocalTime().ToString("MM-dd HH:mm") + " 获取 · 非最新") : "非最新读数";
                else
                    time = d.UpdatedUtc > new DateTime(2020, 1, 1) ? ("获取时间 " + d.UpdatedUtc.ToLocalTime().ToString("HH:mm:ss")) : "尚未记录获取时间";
            }
            else if (histOnly)
            {
                time = "上次 " + d.HistoryUtc.ToLocalTime().ToString("MM-dd HH:mm") + " 获取 · 非最新";
            }
            if (time.Length > 0)
            {
                using (StringFormat tf = new StringFormat())
                {
                    tf.Alignment = StringAlignment.Far;
                    tf.LineAlignment = StringAlignment.Center;
                    tf.FormatFlags = StringFormatFlags.NoWrap;
                    tf.Trimming = StringTrimming.EllipsisCharacter;
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(240, 51, 65, 85)))
                        g.DrawString(time, _fSmall, tb, new RectangleF(102f, 65f, Width - 102f - 14f, 18f), tf);
                }
            }

            // 细节
            string line = "";
            if (d.HasParts)
            {
                string l = d.LeftPercent >= 0 ? ("左耳 " + d.LeftPercent + "%") : "左耳 --";
                string r = d.RightPercent >= 0 ? ("右耳 " + d.RightPercent + "%") : "右耳 --";
                string c = d.CasePercent >= 0 ? ("充电盒 " + d.CasePercent + "%") : "充电盒 --";
                line = l + " · " + r + " · " + c;
            }
            else if (!string.IsNullOrEmpty(d.Note))
            {
                line = d.Note;
                // 推断充电的说明由下方提示行单独展示，正文字段只保留型号/档位，避免被省略号截断
                if (chargeInferred) line = line.Replace(" · 充电中（按电量连续上升推断）", "");
            }
            using (StringFormat lf = new StringFormat())
            {
                lf.Trimming = StringTrimming.EllipsisCharacter;
                lf.FormatFlags = StringFormatFlags.NoWrap;
                lf.LineAlignment = StringAlignment.Center;
                using (SolidBrush lb = new SolidBrush(Color.FromArgb(245, 30, 41, 59)))
                    g.DrawString(line, _fBody, lb, new RectangleF(14f, 90f, Width - 28f, 18f), lf);
            }
            if (d.HasParts)
            {
                using (StringFormat nf = new StringFormat())
                {
                    nf.Trimming = StringTrimming.EllipsisCharacter;
                    nf.FormatFlags = StringFormatFlags.NoWrap;
                    nf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush nb = new SolidBrush(Color.FromArgb(255, 71, 85, 105)))
                        g.DrawString(d.Note ?? "", _fSmall, nb, new RectangleF(14f, 108f, Width - 28f, 16f), nf);
                }
            }

            string hint = "";
            if (histOnly) hint = "提示：非最新电量，仅供参考（当前未读到实时值）";
            else if (staleNow) hint = "提示：电量不是最新时间获取的，仅供参考";
            else if (chargeInferred) hint = "提示：广播电量近期连续上升，推断正在充电";
            float hintY = d.HasParts ? 126f : 108f;
            if (hint.Length > 0)
            {
                using (StringFormat hf = new StringFormat())
                {
                    hf.Trimming = StringTrimming.EllipsisCharacter;
                    hf.FormatFlags = StringFormatFlags.NoWrap;
                    hf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(255, 166, 76, 8)))
                        g.DrawString(hint, _fSmall, hb, new RectangleF(14f, hintY, Width - 28f, 16f), hf);
                }
            }

            string drv = d.Profile != null && !string.IsNullOrEmpty(d.Profile.DriverName)
                ? ("适配驱动：" + d.Profile.DriverName)
                : ((d.Profile != null && d.Profile.Adaptation) ? "适配：已收录品牌资料，可联网查找驱动" : "适配：系统蓝牙通用电量");
            float drvY = hint.Length > 0 ? (hintY + 18f) : (d.HasParts ? 126f : 108f);
            using (StringFormat lf2 = new StringFormat())
            {
                lf2.Trimming = StringTrimming.EllipsisCharacter;
                lf2.FormatFlags = StringFormatFlags.NoWrap;
                lf2.LineAlignment = StringAlignment.Center;
                using (SolidBrush lb = new SolidBrush(Color.FromArgb(255, 71, 85, 105)))
                    g.DrawString(drv, _fSmall, lb, new RectangleF(14f, drvY, Width - 28f, 16f), lf2);
            }
        }
    }
}