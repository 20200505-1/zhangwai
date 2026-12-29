using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// 液态玻璃（Liquid Glass）设备通知卡片，所有外设共用：
    /// 参考“电池已充满 / 电量低”胶囊通知的布局（左侧图标 + 标题副标题 + 底部电量条），
    /// 使用实时截屏模糊的毛玻璃底图、高光玻璃边、流动光斑与按电量变色的液态强调色。
    /// 从任务栏电量条位置由小到大带轻微液态拉伸弹出，停留后由大到小沿原路缩回。
    /// </summary>
    public sealed class ConnectPopup : Form
    {
        // 设计稿逻辑尺寸（100% DPI，含 16px 阴影留白）
        private const float DesignW = 462f;
        private const float DesignH = 170f;
        private const float ShadowPad = 16f;
        private const float CardX = ShadowPad;
        private const float CardY = ShadowPad;
        private const float CardW = 430f;
        private const float CardH = 138f;
        private const float CardRadius = 30f;

        // v18.69.0：弹出/缩回更快更利落（弹出 560→340ms，缩回 380→240ms），首帧即有明显可见度，不再像慢吞吞淡入
        private const int OpenMs = 340;
        private const int CloseMs = 240;
        private const float PopStartScale = 0.46f;
        private const int DismissMs = 7000;
        private const int DismissReadingMs = 12000;
        // 无论是否有悬停、内容更新，弹窗最长展示时间（到点强制缩回，避免一直停留）
        private const int MaxLifetimeMs = 16000;

        private enum Mode { Opening, Idle, Closing }

        private struct GaugePart
        {
            public string Label;
            public int Value;
        }

        private string _title;
        private string _message;
        private DeviceKind _kind;
        private string _noticeKey = "";

        // 解析后的展示内容
        private string _name = "";
        private string _status = "";
        private string _statusPlain = "";
        private string _subtitle = "";
        private string _headTitle = "设备已连接";
        private bool _reading;
        private bool _charging;
        private bool _demo;
        private bool _low;
        private bool _offline;
        private bool _approx;
        private bool _staleValue; // v18.19：提示里的历史电量（非最新），不当成实时电量展示
        private int _percent = -1;
        private int _percentCount;
        private readonly List<GaugePart> _parts = new List<GaugePart>();
        private readonly float[] _shownParts = new float[4];

        // 视觉强调色
        private Color _accent = Color.FromArgb(255, 22, 163, 74);
        private Color _accentDeep = Color.FromArgb(255, 10, 132, 61);
        private Color _accentLight = Color.FromArgb(255, 110, 231, 183);

        private float _dpi = 1f;
        private int _finalW;
        private int _finalH;
        private Rectangle _targetRect;
        private PointF _anchorCenter;
        private PointF _targetCenter;

        // 毛玻璃底图（截取弹窗背后的屏幕并模糊）
        private Bitmap _backdrop;
        private RectangleF _backdropDesignRect = RectangleF.Empty;

        private readonly Stopwatch _sw = new Stopwatch();
        private readonly Timer _animTimer = new Timer();
        private Mode _mode = Mode.Opening;
        private double _openStartMs = -1;
        private double _closeStartMs = -1;
        private double _closeFromScaleX = 1;
        private double _closeFromScaleY = 1;
        private double _closeFromCenterX;
        private double _closeFromCenterY;
        private double _updatePulseStartMs = -10000;
        private double _contentChangeMs = -10000;

        private double _dismissLeftMs = DismissMs;
        private double _dismissTotalMs = DismissMs;
        private double _shownAtMs = -1;
        private double _lastTickMs = -1;
        private bool _hover;
        private bool _hoverClose;
        private bool _pressedClose;
        private float _hoverCloseAnim;

        private double _shownPercent;
        private int _curPxW = 2;
        private int _curPxH = 2;

        private Font _titleFont;
        private Font _subFont;
        private Font _pctFont;
        private Font _colLabelFont;
        private Font _colValueFont;
        private Font _pillFont;
        private Font _hintFont;

        public Action Clicked;

        public string NoticeKey
        {
            get { return _noticeKey; }
            set { _noticeKey = value ?? ""; }
        }

        public string CurrentMessage
        {
            get { return _message ?? ""; }
        }

        public ConnectPopup(string title, string message, DeviceKind kind, Rectangle anchor)
        {
            _title = title ?? "";
            _message = message ?? "";
            _kind = kind;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(2, 2);
            BackColor = Color.White;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            Text = "掌外 ZhangwaiHub 连接提示";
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
            // 卡片本体右边缘距工作区右侧 12px、下边缘距底部 10px；阴影留白允许略微超出工作区
            int tx = wa.Right - _finalW + (int)Math.Round(ShadowPad * _dpi) - (int)Math.Round(12f * _dpi);
            int ty = wa.Bottom - _finalH + (int)Math.Round(ShadowPad * _dpi) - (int)Math.Round(10f * _dpi);
            _targetRect = new Rectangle(tx, ty, _finalW, _finalH);
            _targetCenter = new PointF(tx + _finalW / 2f, ty + _finalH / 2f);

            _titleFont = new Font("Microsoft YaHei UI", 14.8f, FontStyle.Bold, GraphicsUnit.Point);
            _subFont = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Regular, GraphicsUnit.Point);
            _pctFont = new Font("Segoe UI", 16.2f, FontStyle.Bold, GraphicsUnit.Point);
            _colLabelFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
            _colValueFont = new Font("Segoe UI", 9.6f, FontStyle.Bold, GraphicsUnit.Point);
            _pillFont = new Font("Microsoft YaHei UI", 7.9f, FontStyle.Bold, GraphicsUnit.Point);
            _hintFont = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold, GraphicsUnit.Point);

            ParseContent(true);
            _shownPercent = _percent >= 0 ? _percent : 0;
            for (int i = 0; i < 4; i++)
                _shownParts[i] = i < _parts.Count ? _parts[i].Value : 0;

            _sw.Start();
            _animTimer.Interval = 12;
            _animTimer.Tick += delegate { OnAnimTick(); };
        }

        // ───────────────────────── 对外接口 ─────────────────────────

        public void UpdateContent(string message, DeviceKind kind)
        {
            if (IsDisposed || _mode == Mode.Closing) return;
            int oldCount = _percentCount;
            int oldPercent = _percent;
            _message = message ?? "";
            _kind = kind;
            ParseContent(false);
            if (oldPercent < 0 || oldCount == 0)
                _shownPercent = 0;
            if (oldCount != _percentCount)
            {
                for (int i = 0; i < 4; i++) _shownParts[i] = 0;
            }
            double now = _sw.Elapsed.TotalMilliseconds;
            _updatePulseStartMs = now;
            _contentChangeMs = now;
            _dismissTotalMs = _reading ? DismissReadingMs : DismissMs;
            _dismissLeftMs = _dismissTotalMs;
        }

        public void Dismiss(bool openMain)
        {
            if (IsDisposed) return;
            if (_mode == Mode.Closing) return;
            if (openMain && Clicked != null)
            {
                Action cb = Clicked;
                Clicked = null;
                try { cb(); } catch { }
            }
            BeginClose();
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

        // ───────────────────────── 内容解析 ─────────────────────────

        private void ParseContent(bool initial)
        {
            string msg = (_message ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = msg.Split('\n');
            string first = "";
            List<string> rest = new List<string>();
            for (int i = 0; i < lines.Length; i++)
            {
                string s = (lines[i] ?? "").Trim();
                if (s.Length == 0) continue;
                if (first.Length == 0) first = s;
                else rest.Add(s);
            }
            _name = first.Length > 0 ? first : (_title ?? "设备已连接");
            _status = rest.Count > 0 ? string.Join(" · ", rest.ToArray()) : "";
            if (_status.Length == 0)
            {
                string t = (_title ?? "").Replace("（演示）", "").Trim();
                _status = t.Length > 0 ? t : "已连接";
            }
            _demo = (_title ?? "").IndexOf("演示", StringComparison.Ordinal) >= 0;

            _reading = _status.IndexOf("正在读取", StringComparison.Ordinal) >= 0
                || _status.IndexOf("读取中", StringComparison.Ordinal) >= 0
                || _status.IndexOf("连接中", StringComparison.Ordinal) >= 0;
            _offline = _status.IndexOf("未连接", StringComparison.Ordinal) >= 0
                && _status.IndexOf("已配对", StringComparison.Ordinal) >= 0;
            _staleValue = _status.IndexOf("上次电量", StringComparison.Ordinal) >= 0
                || _status.IndexOf("非最新", StringComparison.Ordinal) >= 0;

            // 充电判定：排除“充电盒”这个部件名称造成的误报
            string chargeProbe = _status.Replace("充电盒", "");
            _charging = chargeProbe.IndexOf("充电", StringComparison.Ordinal) >= 0;

            _parts.Clear();
            List<string> plain = new List<string>();
            string[] segs = _status.Split(new string[] { " · " }, StringSplitOptions.None);
            for (int si = 0; si < segs.Length; si++)
            {
                string seg = (segs[si] ?? "").Trim();
                if (seg.Length == 0) continue;
                int pctIdx = seg.IndexOf('%');
                if (pctIdx < 0)
                {
                    if (_demo && seg.IndexOf("演示数据", StringComparison.Ordinal) >= 0) continue;
                    plain.Add(seg);
                    continue;
                }
                int end = pctIdx - 1;
                while (end >= 0 && seg[end] == ' ') end--;
                int digitStart = end;
                int val = 0, mul = 1;
                while (digitStart >= 0 && seg[digitStart] >= '0' && seg[digitStart] <= '9' && end - digitStart < 3)
                {
                    val += (seg[digitStart] - '0') * mul;
                    mul *= 10;
                    digitStart--;
                }
                digitStart++;
                if (digitStart <= end && end >= 0 && val >= 0 && val <= 100)
                {
                    string label = seg.Substring(0, digitStart).Trim();
                    string tail = pctIdx + 1 < seg.Length ? seg.Substring(pctIdx + 1) : "";
                    if (tail.IndexOf("充电中", StringComparison.Ordinal) >= 0 || tail.IndexOf("正在充电", StringComparison.Ordinal) >= 0)
                        plain.Add("充电中");
                    GaugePart gp = new GaugePart();
                    gp.Label = label.Length > 0 ? label : "电量";
                    gp.Value = val;
                    _parts.Add(gp);
                }
            }
            _percentCount = _parts.Count;
            _percent = _parts.Count > 0 ? _parts[0].Value : -1;
            _approx = _percent >= 0 && (_status.IndexOf("粗档位", StringComparison.Ordinal) >= 0 || _status.IndexOf("≈", StringComparison.Ordinal) >= 0);
            _low = _percent >= 0 && _percent <= 15 && !_charging && !_approx && !_staleValue;
            if (_percent >= 0) _reading = false;

            if (_reading)
            {
                _statusPlain = "";
                _subtitle = _name + " · 已连接";
            }
            else
            {
                _statusPlain = string.Join(" · ", plain.ToArray());
                if (_staleValue) _statusPlain = "上次电量非最新";
                if (_offline) _subtitle = _name + " · 已配对";
                else _subtitle = _name + (_statusPlain.Length > 0 ? " · " + _statusPlain : "");
            }

            // 标题：仿「电池已充满 / 电量低」动态摘要
            if (_reading) _headTitle = "正在读取电量";
            else if (_offline) _headTitle = "设备已配对";
            else if (_low) _headTitle = "电量低，请及时充电";
            else if (_charging && _percent >= 100) _headTitle = "电池已充满";
            else if (_charging) _headTitle = "正在充电";
            else if (_percent == 100 && !_staleValue) _headTitle = _approx ? "电量接近满电" : "电池已充满";
            else if (_percentCount > 0) _headTitle = "设备已连接";
            else _headTitle = "设备已连接";

            // 蓝牙音响（无电量百分比）：标题改为音响语义，副标题保留精简后的资料摘要
            if (_kind == DeviceKind.Speaker && _percent < 0 && !_offline)
            {
                bool searching = _status.IndexOf("正在联网", StringComparison.Ordinal) >= 0;
                _headTitle = searching ? "正在检索设备资料" : "蓝牙音响已连接";
                string summary = "";
                for (int i = 0; i < plain.Count; i++)
                {
                    if (plain[i] == "已连接") continue;
                    if (summary.Length > 0) summary += " · ";
                    summary += plain[i];
                }
                _subtitle = _name + (summary.Length > 0 ? " · " + summary : " · 已连接");
            }

            // 液态强调色：按设备状态切换
            if (_reading)
            {
                GlassTheme th = GlassUi.Current;
                _accent = th.Primary;
                _accentDeep = th.PrimaryDeep;
                _accentLight = th.PrimaryLight;
            }
            else if (_offline)
            {
                _accent = Color.FromArgb(255, 148, 163, 184);
                _accentDeep = Color.FromArgb(255, 100, 116, 139);
                _accentLight = Color.FromArgb(255, 203, 213, 225);
            }
            else if (_low)
            {
                _accent = Color.FromArgb(255, 239, 68, 68);
                _accentDeep = Color.FromArgb(255, 190, 24, 24);
                _accentLight = Color.FromArgb(255, 252, 165, 165);
            }
            else if (_charging && _percent < 100)
            {
                // BatteryHub：充电中为蓝色（配蓝色闪电）
                _accent = Color.FromArgb(255, 59, 130, 246);
                _accentDeep = Color.FromArgb(255, 37, 99, 235);
                _accentLight = Color.FromArgb(255, 147, 197, 253);
            }
            else
            {
                _accent = Color.FromArgb(255, 34, 197, 94);
                _accentDeep = Color.FromArgb(255, 10, 132, 61);
                _accentLight = Color.FromArgb(255, 134, 239, 172);
            }
        }

        // ───────────────────────── 窗口与动画 ─────────────────────────

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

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

        protected override void OnPaintBackground(PaintEventArgs pevent)
        {
            // 分层窗口由 UpdateLayeredWindow 负责绘制。
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            CaptureBackdrop();
            _shownAtMs = _sw.Elapsed.TotalMilliseconds;
            _dismissTotalMs = _reading ? DismissReadingMs : DismissMs;
            _dismissLeftMs = _dismissTotalMs;
            try { RenderFrameScaled(PopStartScale, PopStartScale, _anchorCenter.X, _anchorCenter.Y, 0.5, _sw.Elapsed.TotalMilliseconds); } catch { }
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
                _backdropDesignRect = new RectangleF(
                    (cap.X - _targetRect.X) * m,
                    (cap.Y - _targetRect.Y) * m,
                    cap.Width * m,
                    cap.Height * m);
            }
            catch { _backdrop = null; }
        }

        private void OnAnimTick()
        {
            if (IsDisposed || !IsHandleCreated) return;
            double now = _sw.Elapsed.TotalMilliseconds;
            double rawDt = _lastTickMs < 0 ? 0 : Math.Max(0, now - _lastTickMs);
            double dt = Math.Min(80, rawDt);
            _lastTickMs = now;

            // 硬性最长展示时间：即使鼠标一直悬停或内容持续更新，到点也自动缩回
            if (_mode != Mode.Closing && _shownAtMs >= 0 && now - _shownAtMs >= MaxLifetimeMs)
                BeginClose();

            if (_mode == Mode.Opening)
            {
                if (_openStartMs < 0) _openStartMs = now;
                double t = (now - _openStartMs) / OpenMs;
                if (t >= 1.0)
                {
                    _mode = Mode.Idle;
                    _dismissLeftMs = _reading ? DismissReadingMs : DismissMs;
                    _dismissTotalMs = _dismissLeftMs;
                }
            }
            else if (_mode == Mode.Closing)
            {
                double t = (now - _closeStartMs) / CloseMs;
                if (t >= 1.0)
                {
                    try { _animTimer.Stop(); } catch { }
                    try { Hide(); } catch { }
                    try { Close(); } catch { }
                    return;
                }
            }
            else
            {
                // 悬停只做高亮反馈，不暂停倒计时；按真实经过时间扣减，不受定时器抖动影响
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

            // 平滑追踪电量读数，形成数字与进度条的流动动画
            double k = dt <= 0 ? 0 : 1.0 - Math.Exp(-dt / 95.0);
            if (_percent >= 0)
            {
                _shownPercent += (_percent - _shownPercent) * k;
                if (Math.Abs(_percent - _shownPercent) < 0.05) _shownPercent = _percent;
            }
            else if (_shownPercent > 0.05)
            {
                _shownPercent += (0 - _shownPercent) * k;
            }
            for (int i = 0; i < Math.Min(4, _parts.Count); i++)
            {
                float target = _parts[i].Value;
                _shownParts[i] += (target - _shownParts[i]) * (float)k;
                if (Math.Abs(target - _shownParts[i]) < 0.05f) _shownParts[i] = target;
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

        private static double EaseOutCubic(double t)
        {
            double u = 1.0 - t;
            return 1.0 - u * u * u;
        }

        private static double EaseInCubic(double t)
        {
            return t * t * t;
        }

        private static double EaseOutBack(double t, double s)
        {
            double u = t - 1.0;
            return 1.0 + (s + 1.0) * u * u * u + s * u * u;
        }

        private void ComputeAnimState(double now, out double sx, out double sy, out double cx, out double cy, out double alpha)
        {
            const double startScale = PopStartScale;
            if (_mode == Mode.Opening)
            {
                if (_openStartMs < 0) _openStartMs = now;
                double t = (now - _openStartMs) / OpenMs;
                if (t < 0) t = 0;
                if (t > 1) t = 1;
                double ePos = EaseOutCubic(Math.Min(1.0, t * 1.12));
                double eScale = EaseOutBack(Math.Min(1.0, t * 1.02), 0.72);
                double baseS = startScale + (1.0 - startScale) * eScale;
                double wob = Math.Sin(Math.PI * Math.Min(1.0, t * 1.06)) * Math.Pow(1.0 - t, 0.75);
                sx = baseS * (1.0 + 0.048 * wob);
                sy = baseS * (1.0 - 0.030 * wob);
                cx = _anchorCenter.X + (_targetCenter.X - _anchorCenter.X) * ePos;
                cy = _anchorCenter.Y + (_targetCenter.Y - _anchorCenter.Y) * ePos;
                alpha = Math.Min(1.0, 0.5 + t * 1.9);
                return;
            }
            if (_mode == Mode.Closing)
            {
                double t = (now - _closeStartMs) / CloseMs;
                if (t < 0) t = 0;
                if (t > 1) t = 1;
                double e = EaseInCubic(t);
                double baseS = _closeFromScaleX + (0.34 - _closeFromScaleX) * e;
                double wob = Math.Sin(Math.PI * t) * (1.0 - t) * 0.35;
                sx = baseS * (1.0 + 0.032 * wob);
                sy = baseS * (1.0 - 0.020 * wob);
                cx = _closeFromCenterX + (_anchorCenter.X - _closeFromCenterX) * e;
                cy = _closeFromCenterY + (_anchorCenter.Y - _closeFromCenterY) * e;
                alpha = 1.0 - t * t;
                return;
            }
            sx = 1.0; sy = 1.0;
            cx = _targetCenter.X;
            cy = _targetCenter.Y;
            alpha = 1.0;
        }

        // ───────────────────────── 鼠标交互 ─────────────────────────

        private RectangleF CloseButtonRect()
        {
            return new RectangleF(CardX + CardW - 40f, CardY + 11f, 28f, 28f);
        }

        private PointF ClientToLogical(Point p)
        {
            float pxW = Math.Max(1, _curPxW);
            float pxH = Math.Max(1, _curPxH);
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
            bool onClose = inCard && CloseButtonRect().Contains(lp);
            _hoverClose = onClose;
            _hover = inCard;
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
            if (onClose && wasClose)
            {
                Dismiss(false);
                return;
            }
            if (inCard)
                Dismiss(true);
        }

        // ───────────────────────── 绘制 ─────────────────────────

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

            // 1) 柔和投影
            GlassUi.DrawShadow(g, card, CardRadius, 150, 11f, 6.5f);

            // 2) 卡片内部：实时模糊桌面 + 液态玻璃层
            using (GraphicsPath clip = GlassUi.Round(card, CardRadius))
            {
                GraphicsState gs = g.Save();
                g.SetClip(clip, CombineMode.Replace);

                // 2.1 截屏模糊底图（对齐最终屏幕位置）
                GlassTheme thPop = GlassUi.Current;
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
                    using (LinearGradientBrush fb = new LinearGradientBrush(card, thPop.PrimaryLight, Color.FromArgb(255, 226, 232, 255), 30f))
                        g.FillRectangle(fb, card);
                }

                // 2.2 乳白玻璃雾面 + 主题色光泽
                using (LinearGradientBrush milk = new LinearGradientBrush(
                    new PointF(card.X, card.Y - 2f), new PointF(card.X, card.Bottom + 2f),
                    Color.FromArgb(178, 255, 255, 255), Color.FromArgb(112, 244, 248, 255)))
                {
                    g.FillRectangle(milk, card);
                }
                using (LinearGradientBrush cool = new LinearGradientBrush(
                    card,
                    Color.FromArgb(54, thPop.PrimaryLight), Color.FromArgb(18, thPop.Primary), 25f))
                {
                    g.FillRectangle(cool, card);
                }

                // 2.3 液态强调色光团（随状态变色，缓慢呼吸）
                float pulse = 1f + 0.06f * (float)Math.Sin(tSec * 2.0 * Math.PI / 3.2);
                DrawSoftBlob(g, card.X + 46f, card.Y + 48f, 108f * pulse, Color.FromArgb(92, _accent));
                DrawSoftBlob(g, card.Right - 56f, card.Y + 108f, 132f, Color.FromArgb(44, thPop.PrimaryLight));
                DrawSoftBlob(g, card.X + CardW * 0.62f, card.Y - 26f, 150f, Color.FromArgb(32, thPop.PrimarySecond));

                // 2.4 顶部流动镜面高光带
                float sx0 = card.X + CardW * 0.10f + 14f * (float)Math.Sin(tSec * 0.55f);
                PointF[] sheenPts = new PointF[] {
                    new PointF(sx0, card.Y - 4f),
                    new PointF(sx0 + 96f, card.Y - 4f),
                    new PointF(sx0 + 48f, card.Y + 62f),
                    new PointF(sx0 - 52f, card.Y + 62f)
                };
                using (LinearGradientBrush sb = new LinearGradientBrush(
                    new RectangleF(sx0 - 52f, card.Y - 4f, 160f, 70f),
                    Color.FromArgb(80, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                {
                    g.FillPolygon(sb, sheenPts);
                }

                // 2.5 玻璃内部液滴气泡
                using (SolidBrush b1 = new SolidBrush(Color.FromArgb(30, 255, 255, 255)))
                {
                    g.FillEllipse(b1, card.Right - 108f + 6f * (float)Math.Sin(tSec * 0.7f), card.Y + 16f, 58f, 58f);
                    g.FillEllipse(b1, card.X + 112f, card.Bottom - 34f + 3f * (float)Math.Cos(tSec * 0.8f), 26f, 26f);
                }

                // 2.6 底部轻微暗角，增强玻璃厚度
                using (LinearGradientBrush vb = new LinearGradientBrush(
                    new RectangleF(card.X, card.Bottom - 42f, card.Width, 42f),
                    Color.FromArgb(0, 15, 23, 42), Color.FromArgb(22, 15, 23, 42), 90f))
                {
                    g.FillRectangle(vb, card.X, card.Bottom - 42f, card.Width, 42f);
                }

                g.Restore(gs);
            }

            // 3) 玻璃边缘：渐变亮白描边 + 内暗边 + 悬停强调光环
            using (GraphicsPath edge = GlassUi.Round(new RectangleF(card.X + 0.7f, card.Y + 0.7f, card.Width - 1.4f, card.Height - 1.4f), CardRadius - 0.7f))
            using (LinearGradientBrush eb = new LinearGradientBrush(
                new PointF(card.X, card.Y), new PointF(card.Right, card.Bottom),
                Color.FromArgb(245, 255, 255, 255), Color.FromArgb(120, 255, 255, 255)))
            using (Pen ep = new Pen(eb, 1.6f))
            {
                g.DrawPath(ep, edge);
            }
            using (GraphicsPath innerEdge = GlassUi.Round(new RectangleF(card.X + 2.0f, card.Y + 2.0f, card.Width - 4f, card.Height - 4f), CardRadius - 2f))
            using (Pen ip = new Pen(Color.FromArgb(28, 15, 23, 42), 1f))
            {
                g.DrawPath(ip, innerEdge);
            }
            if (_hover || _mode == Mode.Opening)
            {
                using (GraphicsPath glowEdge = GlassUi.Round(new RectangleF(card.X - 0.8f, card.Y - 0.8f, card.Width + 1.6f, card.Height + 1.6f), CardRadius + 0.8f))
                using (Pen gp = new Pen(Color.FromArgb(_hover ? 110 : 55, _accent), 1.5f))
                {
                    g.DrawPath(gp, glowEdge);
                }
            }

            // 4) 内容
            DrawIconTile(g, card, tSec);
            DrawTextBlock(g, card, tSec);
            DrawBatteryArea(g, card, tSec);
            DrawCloseButton(g, card);
            DrawDismissProgress(g, card);
            if (_demo) DrawDemoPill(g, card);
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
            float tileX = card.X + 18f;
            float tileY = card.Y + 20f;
            float size = 58f;
            RectangleF tile = new RectangleF(tileX, tileY, size, size);

            // 更新时的图标轻弹
            float bounce = 0f;
            double ct = _sw.Elapsed.TotalMilliseconds - _contentChangeMs;
            if (ct >= 0 && ct < 620)
            {
                double bt = ct / 620.0;
                bounce = -(float)(Math.Sin(bt * Math.PI) * 5.5 * (1.0 - bt * 0.35));
            }
            float breath = 1f + 0.018f * (float)Math.Sin(tSec * 2.0 * Math.PI / 2.6);

            // 玻璃底座
            GlassUi.DrawGlassPanel(g, tile, 18f, 150, 92, Color.White, false, 0, 0f);
            using (GraphicsPath tp = GlassUi.Round(tile, 18f))
            using (LinearGradientBrush tint = new LinearGradientBrush(tile,
                Color.FromArgb(58, _accentLight), Color.FromArgb(20, _accent), 90f))
            {
                g.FillPath(tint, tp);
            }

            // 图标
            GraphicsState gs = g.Save();
            g.TranslateTransform(tileX + size / 2f, tileY + size / 2f + bounce);
            g.ScaleTransform(breath, breath);
            IconPainter.DrawDeviceForName(g, new RectangleF(-16f, -16f, 32f, 32f), _kind, _name, _accentDeep, 1.55f);
            g.Restore(gs);

            // 读取中：围着图标底座的旋转光环
            if (_reading)
            {
                float ang = (tSec * 260f) % 360f;
                using (Pen ringBg = new Pen(Color.FromArgb(52, _accent), 2.2f))
                    g.DrawEllipse(ringBg, tileX - 5f, tileY - 5f, size + 10f, size + 10f);
                using (Pen ring = new Pen(Color.FromArgb(235, _accent), 2.8f))
                {
                    ring.StartCap = LineCap.Round;
                    ring.EndCap = LineCap.Round;
                    g.DrawArc(ring, tileX - 5f, tileY - 5f, size + 10f, size + 10f, ang, 85f);
                }
            }

            // 状态徽标
            float bx = tileX + size - 5f;
            float by = tileY + size - 5f;
            float br = 11.5f;

            double pt = _sw.Elapsed.TotalMilliseconds - _updatePulseStartMs;
            if (pt >= 0 && pt < 720)
            {
                float p = (float)(pt / 720.0);
                float rr = br + 3f + 24f * (float)EaseOutCubic(p);
                int a = (int)((1f - p) * 135f);
                using (Pen rp = new Pen(Color.FromArgb(Math.Max(0, a), _accent), 3f))
                    g.DrawEllipse(rp, bx - rr, by - rr, rr * 2f, rr * 2f);
            }

            using (SolidBrush whiteRing = new SolidBrush(Color.White))
                g.FillEllipse(whiteRing, bx - br - 3f, by - br - 3f, (br + 3f) * 2f, (br + 3f) * 2f);

            if (_reading)
            {
                using (SolidBrush wb = new SolidBrush(Color.White))
                    g.FillEllipse(wb, bx - br, by - br, br * 2f, br * 2f);
                using (Pen bp = new Pen(Color.FromArgb(255, 219, 234, 254), 1.8f))
                    g.DrawEllipse(bp, bx - br + 1.0f, by - br + 1.0f, (br - 1.0f) * 2f, (br - 1.0f) * 2f);
                float ang = (tSec * 320f) % 360f;
                using (Pen sp = new Pen(_accent, 2.3f))
                {
                    sp.StartCap = LineCap.Round;
                    sp.EndCap = LineCap.Round;
                    g.DrawArc(sp, bx - br + 2.8f, by - br + 2.8f, (br - 2.8f) * 2f, (br - 2.8f) * 2f, ang, 100f);
                }
            }
            else
            {
                using (SolidBrush b = new SolidBrush(_accent))
                    g.FillEllipse(b, bx - br, by - br, br * 2f, br * 2f);
                if (_charging)
                {
                    using (GraphicsPath bolt = new GraphicsPath())
                    using (SolidBrush wb = new SolidBrush(Color.White))
                    {
                        float w = 10f, h = 13f;
                        float ox = bx - w / 2f + 0.4f, oy = by - h / 2f;
                        bolt.AddPolygon(new PointF[] {
                            new PointF(ox + 0.62f * w, oy),
                            new PointF(ox + 0.14f * w, oy + 0.56f * h),
                            new PointF(ox + 0.46f * w, oy + 0.56f * h),
                            new PointF(ox + 0.36f * w, oy + h),
                            new PointF(ox + 0.88f * w, oy + 0.40f * h),
                            new PointF(ox + 0.54f * w, oy + 0.40f * h)
                        });
                        g.FillPath(wb, bolt);
                    }
                }
                else if (_low)
                {
                    using (Pen ep = new Pen(Color.White, 2.2f))
                    {
                        ep.StartCap = LineCap.Round;
                        ep.EndCap = LineCap.Round;
                        g.DrawLine(ep, bx, by - 4.8f, bx, by + 0.8f);
                    }
                    using (SolidBrush wb = new SolidBrush(Color.White))
                        g.FillEllipse(wb, bx - 1.5f, by + 3.2f, 3f, 3f);
                }
                else if (_offline)
                {
                    using (Pen ep = new Pen(Color.White, 2.0f))
                    {
                        ep.StartCap = LineCap.Round;
                        ep.EndCap = LineCap.Round;
                        g.DrawLine(ep, bx - 4.2f, by, bx + 4.2f, by);
                    }
                }
                else
                {
                    using (Pen cp = new Pen(Color.White, 2.2f))
                    {
                        cp.StartCap = LineCap.Round;
                        cp.EndCap = LineCap.Round;
                        cp.LineJoin = LineJoin.Round;
                        g.DrawLines(cp, new PointF[] {
                            new PointF(bx - 4.4f, by + 0.3f),
                            new PointF(bx - 1.2f, by + 3.5f),
                            new PointF(bx + 4.7f, by - 3.1f)
                        });
                    }
                }
            }
        }

        private void DrawTextBlock(Graphics g, RectangleF card, float tSec)
        {
            float tx = card.X + 90f;
            float rightLimit = card.X + CardW - (_demo ? 86f : 44f);

            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.LineAlignment = StringAlignment.Center;

                using (SolidBrush tb = new SolidBrush(GlassUi.Ink))
                    g.DrawString(_headTitle, _titleFont, tb, new RectangleF(tx, card.Y + 14f, rightLimit - tx, 28f), sf);

                using (SolidBrush sb = new SolidBrush(Color.FromArgb(225, 30, 41, 59)))
                    g.DrawString(_subtitle, _subFont, sb, new RectangleF(tx, card.Y + 43f, card.X + CardW - 20f - tx, 20f), sf);
            }
        }

        private void DrawBatteryArea(Graphics g, RectangleF card, float tSec)
        {
            float left = card.X + 90f;
            float right = card.X + CardW - 20f;

            if (_percentCount >= 2)
            {
                int n = Math.Min(4, _parts.Count);
                float gap = 12f;
                float colW = (right - left - gap * (n - 1)) / n;
                float rowY = card.Y + 78f;
                for (int i = 0; i < n; i++)
                {
                    GaugePart gp = _parts[i];
                    float x = left + i * (colW + gap);
                    using (StringFormat lf = new StringFormat())
                    {
                        lf.FormatFlags = StringFormatFlags.NoWrap;
                        lf.Trimming = StringTrimming.EllipsisCharacter;
                        lf.LineAlignment = StringAlignment.Center;
                        using (SolidBrush lb = new SolidBrush(GlassUi.Muted))
                            g.DrawString(gp.Label, _colLabelFont, lb, new RectangleF(x, rowY, colW * 0.62f, 16f), lf);
                    }
                    using (StringFormat rf = new StringFormat())
                    {
                        rf.Alignment = StringAlignment.Far;
                        rf.LineAlignment = StringAlignment.Center;
                        rf.FormatFlags = StringFormatFlags.NoWrap;
                        using (SolidBrush vb = new SolidBrush(_accentDeep))
                        {
                            int shown = (int)Math.Round(_shownParts[i]);
                            if (shown < 0) shown = 0;
                            if (shown > 100) shown = 100;
                            g.DrawString(shown + "%", _colValueFont, vb, new RectangleF(x, rowY, colW, 16f), rf);
                        }
                    }
                    DrawProgressBar(g, new RectangleF(x, rowY + 23f, colW, 6f), Math.Max(0f, Math.Min(1f, _shownParts[i] / 100f)), false);
                }
                return;
            }

            // 单电量 / 读取中 / 未知
            float barY = card.Y + 96f;
            float barH = 8f;
            float pctAreaW = 76f;
            RectangleF track = new RectangleF(left, barY, right - left - pctAreaW, barH);
            if (_reading)
            {
                DrawIndeterminateBar(g, track, tSec);
                using (StringFormat rf = new StringFormat())
                {
                    rf.Alignment = StringAlignment.Far;
                    rf.LineAlignment = StringAlignment.Center;
                    rf.FormatFlags = StringFormatFlags.NoWrap;
                    using (SolidBrush hb = new SolidBrush(_accentDeep))
                    using (Font hf = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold, GraphicsUnit.Point))
                        g.DrawString("读取中", hf, hb, new RectangleF(right - pctAreaW + 6f, barY - 10f, pctAreaW - 6f, 28f), rf);
                }
                return;
            }

            if (_percent >= 0)
            {
                if (_staleValue) DrawProgressBar(g, track, (float)(Math.Max(0.0, Math.Min(100.0, _shownPercent)) / 100.0), false);
                else DrawProgressBar(g, track, (float)(Math.Max(0.0, Math.Min(100.0, _shownPercent)) / 100.0), true);
                using (StringFormat rf = new StringFormat())
                {
                    rf.Alignment = StringAlignment.Far;
                    rf.LineAlignment = StringAlignment.Center;
                    rf.FormatFlags = StringFormatFlags.NoWrap;
                    int shown = (int)Math.Round(_shownPercent);
                    if (shown < 0) shown = 0;
                    if (shown > 100) shown = 100;
                    if (_staleValue)
                    {
                        using (SolidBrush pb = new SolidBrush(Color.FromArgb(255, 100, 116, 139)))
                        using (Font hf = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold, GraphicsUnit.Point))
                            g.DrawString("上次" + shown + "%", hf, pb, new RectangleF(right - pctAreaW + 2f, barY - 10f, pctAreaW - 2f, 28f), rf);
                    }
                    else
                    {
                        using (SolidBrush pb = new SolidBrush(_accentDeep))
                            g.DrawString((_approx ? "≈" : "") + shown + "%", _pctFont, pb, new RectangleF(right - pctAreaW + 4f, barY - 12f, pctAreaW - 4f, 32f), rf);
                    }
                }
            }
            else if (_offline)
            {
                DrawProgressBar(g, track, 0f, false);
                using (StringFormat rf = new StringFormat())
                {
                    rf.Alignment = StringAlignment.Far;
                    rf.LineAlignment = StringAlignment.Center;
                    rf.FormatFlags = StringFormatFlags.NoWrap;
                    using (SolidBrush pb = new SolidBrush(Color.FromArgb(255, 71, 85, 105)))
                        g.DrawString("--", _pctFont, pb, new RectangleF(right - pctAreaW + 4f, barY - 12f, pctAreaW - 4f, 32f), rf);
                }
            }
            else if (_kind == DeviceKind.Speaker)
            {
                // 蓝牙音响：Windows 不公开剩余电量，这里展示“仅资料”而不是假装读取电量
                DrawProgressBar(g, track, 0f, false);
                using (StringFormat rf = new StringFormat())
                {
                    rf.Alignment = StringAlignment.Far;
                    rf.LineAlignment = StringAlignment.Center;
                    rf.FormatFlags = StringFormatFlags.NoWrap;
                    using (SolidBrush pb = new SolidBrush(_accentDeep))
                    using (Font sfFont = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold, GraphicsUnit.Point))
                        g.DrawString("仅资料", sfFont, pb, new RectangleF(right - pctAreaW + 2f, barY - 10f, pctAreaW - 2f, 28f), rf);
                }
            }
            else
            {
                // 已连接但暂未读到电量：轻柔流动条
                DrawIndeterminateBar(g, track, tSec);
                using (StringFormat rf = new StringFormat())
                {
                    rf.Alignment = StringAlignment.Far;
                    rf.LineAlignment = StringAlignment.Center;
                    rf.FormatFlags = StringFormatFlags.NoWrap;
                    using (SolidBrush pb = new SolidBrush(Color.FromArgb(255, 71, 85, 105)))
                        g.DrawString("--", _pctFont, pb, new RectangleF(right - pctAreaW + 4f, barY - 12f, pctAreaW - 4f, 32f), rf);
                }
            }
        }

        private void DrawProgressBar(Graphics g, RectangleF track, float fraction, bool withShine)
        {
            float r = track.Height / 2f;
            using (GraphicsPath tp = GlassUi.Round(track, r))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(42, 15, 23, 42)))
            {
                g.FillPath(tb, tp);
            }
            using (GraphicsPath tp2 = GlassUi.Round(new RectangleF(track.X, track.Y + 0.5f, track.Width, Math.Max(1f, track.Height / 2f)), Math.Max(1f, track.Height / 4f)))
            using (SolidBrush hi = new SolidBrush(Color.FromArgb(50, 255, 255, 255)))
            {
                g.FillPath(hi, tp2);
            }
            if (fraction <= 0.001f) return;
            float fw = Math.Max(track.Height, track.Width * Math.Min(1f, fraction));
            RectangleF fill = new RectangleF(track.X, track.Y, fw, track.Height);
            using (GraphicsPath fp = GlassUi.Round(fill, r))
            using (LinearGradientBrush lb = new LinearGradientBrush(track,
                Color.FromArgb(245, _accentLight), Color.FromArgb(255, _accentDeep), 0f))
            {
                g.FillPath(lb, fp);
            }
            if (withShine)
            {
                RectangleF gl = new RectangleF(fill.X + 2f, fill.Y + 1.1f, Math.Max(0f, fill.Width - 4f), Math.Max(1f, fill.Height * 0.34f));
                using (GraphicsPath gp = GlassUi.Round(gl, gl.Height / 2f))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(95, 255, 255, 255)))
                {
                    g.FillPath(sb, gp);
                }
            }
        }

        private void DrawIndeterminateBar(Graphics g, RectangleF track, float tSec)
        {
            float r = track.Height / 2f;
            using (GraphicsPath tp = GlassUi.Round(track, r))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(42, 15, 23, 42)))
            {
                g.FillPath(tb, tp);
            }
            GraphicsState gs = g.Save();
            using (GraphicsPath clip = GlassUi.Round(track, r))
            {
                g.SetClip(clip, CombineMode.Replace);
                float segW = Math.Max(46f, track.Width * 0.30f);
                float phase = (tSec * 0.62f) % 1f;
                float span = track.Width + segW;
                float segX = track.X - segW + span * phase;
                RectangleF seg = new RectangleF(segX, track.Y, segW, track.Height);
                using (LinearGradientBrush lb = new LinearGradientBrush(seg,
                    Color.FromArgb(0, _accent), Color.FromArgb(235, _accent), 0f))
                {
                    g.FillRectangle(lb, seg);
                }
            }
            g.Restore(gs);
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
            Color xc = Color.FromArgb((int)(150 + 95 * a), 30, 41, 59);
            using (Pen xp = new Pen(xc, 1.7f))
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
            float fraction = _dismissTotalMs > 0 ? (float)(_dismissLeftMs / _dismissTotalMs) : 0f;
            if (fraction < 0) fraction = 0;
            if (fraction > 1) fraction = 1;
            float w = CardW - 64f;
            float h = 3f;
            float x = card.X + (CardW - w) / 2f;
            float y = card.Bottom - 8.5f;
            RectangleF track = new RectangleF(x, y, w, h);
            using (GraphicsPath tp = GlassUi.Round(track, h / 2f))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(72, 255, 255, 255)))
                g.FillPath(tb, tp);
            if (fraction > 0.005f)
            {
                RectangleF fill = new RectangleF(x, y, Math.Max(h, w * fraction), h);
                using (GraphicsPath fp = GlassUi.Round(fill, h / 2f))
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(_hover ? 140 : 205, _accent)))
                    g.FillPath(fb, fp);
            }
        }

        private void DrawDemoPill(Graphics g, RectangleF card)
        {
            RectangleF pill = new RectangleF(card.Right - 40f - 8f - 40f, card.Y + 15f, 40f, 20f);
            using (GraphicsPath pp = GlassUi.Round(pill, 10f))
            using (SolidBrush pb = new SolidBrush(Color.FromArgb(215, 255, 247, 237)))
            using (Pen pen = new Pen(Color.FromArgb(210, 253, 186, 116), 1f))
            {
                g.FillPath(pb, pp);
                g.DrawPath(pen, pp);
            }
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 180, 83, 9)))
                    g.DrawString("演示", _pillFont, tb, pill, sf);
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
                try { if (_colLabelFont != null) _colLabelFont.Dispose(); } catch { }
                try { if (_colValueFont != null) _colValueFont.Dispose(); } catch { }
                try { if (_pillFont != null) _pillFont.Dispose(); } catch { }
                try { if (_hintFont != null) _hintFont.Dispose(); } catch { }
                try { _sw.Stop(); } catch { }
            }
            base.Dispose(disposing);
        }
    }
}