using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// v18.20：索尼 WI-SP500 设备设置页。
    /// WI-SP500 仅支持标准蓝牙 4.2 音频/控制服务（A2DP / AVRCP / HFP / HSP），
    /// 官方没有 Sound Connect / Headphones Connect 客户端，也没有私有 GATT/SPP 配置或固件写入通道。
    /// 因此本页只提供真实可用的控制：Windows 标准媒体传输键（播放/暂停、上一曲、下一曲）与
    /// WI-SP500 活动播放端点的音量 / 静音（由系统经 AVRCP 发送到耳机）；失败时如实提示，不伪造成功。
    /// </summary>
    public sealed class SonySpForm : Form
    {
        private const float W = 580f;
        private const float H = 748f;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private readonly string _deviceName;
        private AudioEndpointSession _vol;
        private string _volError = "";
        private string _volEndpoint = "";
        private int _volValue = -1;
        private bool _volMuted;
        private DateTime _lastVolPollUtc = DateTime.MinValue;
        private bool _shotPreview;

        private string _status = "正在检测 WI-SP500 播放端点…";
        private string _statusKind = "info";
        private string _hoverKey = "";
        private string _pressedKey = "";
        private bool _dragging;
        private Point _dragOffset;
        private float _animClock;
        private DateTime _swStart = DateTime.UtcNow;
        private double _lastTickMs = -1;
        private Bitmap _wall;
        private readonly Timer _animTimer;

        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 14.4f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fH2 = new Font("Microsoft YaHei UI", 11.0f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmallB = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBig = new Font("Segoe UI", 17.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fVal = new Font("Segoe UI", 13.0f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold, GraphicsUnit.Point);

        public SonySpForm(string deviceName, DeviceState d)
        {
            _deviceName = string.IsNullOrEmpty(deviceName) ? "索尼 WI-SP500" : deviceName.Trim();
            Text = _deviceName + " · 设备设置";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            TopMost = false;
            KeyPreview = true;
            BackColor = Color.FromArgb(238, 246, 255);
            DoubleBuffered = true;
            ClientSize = new Size((int)W, (int)H);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { Icon = IconPainter.CreateAppIcon(); } catch { }
            try { _wall = GlassUi.LoadBackdropBlur(96, 92); } catch { _wall = null; }
            _animTimer = new Timer();
            _animTimer.Interval = 40;
            _animTimer.Tick += delegate { OnAnimTick(); };
            _animTimer.Start();
        }

        /// <summary>仅用于 --sonyshot 截图预览：在未连接真机时展示有音量数据的页面外观，不代表真实设备读数。</summary>
        public void ApplyShotPreview(int volumePercent, bool muted, string endpointName)
        {
            _shotPreview = true;
            _volValue = Math.Max(0, Math.Min(100, volumePercent));
            _volMuted = muted;
            _volEndpoint = endpointName ?? "";
            _volError = "";
            _statusKind = "ok";
            _status = "标准媒体键与播放端点音量控制已就绪（AVRCP / Windows 媒体会话）";
        }

        public bool IsBusy { get { return false; } }

        private static Color Ink { get { return GlassUi.Ink; } }
        private static Color Muted { get { return Color.FromArgb(255, 71, 85, 105); } }
        private static Color Accent { get { return GlassUi.Current.Primary; } }
        private static Color AccentDeep { get { return GlassUi.Current.PrimaryDeep; } }

        private bool VolReady { get { return _shotPreview || (_vol != null && _vol.IsOpen); } }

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
            try { int pref = 1; DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int)); } catch { }
            ApplyRoundedRegion();
        }

        private void ApplyRoundedRegion()
        {
            if (!IsHandleCreated) return;
            try
            {
                using (GraphicsPath gp = GlassUi.Round(new RectangleF(0, 0, Width, Height), 26f))
                    Region = new Region(gp);
            }
            catch { }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ApplyRoundedRegion(); }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Activate(); BringToFront(); } catch { }
            if (!_shotPreview) RefreshVolumeSession(true);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            try { if (_vol != null) { _vol.Dispose(); _vol = null; } } catch { }
            try { if (_wall != null) { _wall.Dispose(); _wall = null; } } catch { }
            try
            {
                _fTitle.Dispose(); _fSub.Dispose(); _fH2.Dispose(); _fSmall.Dispose();
                _fSmallB.Dispose(); _fBig.Dispose(); _fVal.Dispose(); _fButton.Dispose();
            }
            catch { }
            base.OnFormClosed(e);
        }

        private void OnAnimTick()
        {
            double ms = (DateTime.UtcNow - _swStart).TotalMilliseconds;
            if (_lastTickMs >= 0) _animClock += (float)((ms - _lastTickMs) / 1000.0);
            _lastTickMs = ms;
            if (!_shotPreview && (DateTime.UtcNow - _lastVolPollUtc).TotalMilliseconds >= 900)
            {
                _lastVolPollUtc = DateTime.UtcNow;
                if (!VolReady) RefreshVolumeSession(false);
                else PollVolume();
            }
            Invalidate();
        }

        // ───────────────────────── 音量与媒体控制 ─────────────────────────

        private void RefreshVolumeSession(bool initial)
        {
            try { if (_vol != null) { _vol.Dispose(); _vol = null; } } catch { }
            string err;
            _vol = AudioEndpointSession.Open(_deviceName, out err);
            _volError = _vol == null ? (err ?? "未找到系统播放端点") : "";
            if (_vol != null)
            {
                AudioEndpointState st = _vol.Read();
                if (st.Ok)
                {
                    _volValue = st.VolumePercent;
                    _volMuted = st.Muted;
                    _volEndpoint = _vol.EndpointName ?? "";
                    if (initial)
                    {
                        _statusKind = "ok";
                        _status = "标准媒体键与播放端点音量控制已就绪（AVRCP / Windows 媒体会话）";
                    }
                }
                else
                {
                    _volError = st.Error ?? "读取音量失败";
                    if (initial)
                    {
                        _statusKind = "err";
                        _status = "未找到 WI-SP500 的活动播放端点：" + _volError;
                    }
                }
            }
            else if (initial)
            {
                _statusKind = "err";
                _status = "未找到 WI-SP500 的活动播放端点：" + _volError;
            }
        }

        private void PollVolume()
        {
            if (_vol == null || !_vol.IsOpen) return;
            try
            {
                AudioEndpointState st = _vol.Read();
                if (!st.Ok) return;
                if (st.VolumePercent != _volValue || st.Muted != _volMuted)
                {
                    _volValue = st.VolumePercent;
                    _volMuted = st.Muted;
                    Invalidate();
                }
            }
            catch { }
        }

        private void SendMedia(MediaCommand cmd)
        {
            string err;
            if (MediaTransport.TrySend(cmd, out err))
            {
                _statusKind = "ok";
                _status = "已发送「" + MediaTransport.CommandLabel(cmd) + "」媒体键（由 Windows 媒体会话 / AVRCP 转发到当前播放器）";
            }
            else
            {
                _statusKind = "err";
                _status = err;
            }
            Invalidate();
        }

        private void ChangeVolume(int delta)
        {
            if (!VolReady || _vol == null)
            {
                _statusKind = "err";
                _status = "未找到 WI-SP500 的活动播放端点：" + (_volError.Length > 0 ? _volError : "请确认 WI-SP500 立体声音频输出已在系统中启用");
                Invalidate();
                return;
            }
            int target = Math.Max(0, Math.Min(100, (_volValue < 0 ? 50 : _volValue) + delta));
            string err;
            if (_vol.TrySetVolume(target, out err))
            {
                _volValue = target;
                _statusKind = "ok";
                _status = "音量已设置为 " + target + "%（WI-SP500 播放端点 · Windows 经 AVRCP 发送）";
            }
            else
            {
                _statusKind = "err";
                _status = "设置音量失败：" + err;
            }
            Invalidate();
        }

        private void ToggleMute()
        {
            if (!VolReady || _vol == null)
            {
                _statusKind = "err";
                _status = "未找到 WI-SP500 的活动播放端点：" + (_volError.Length > 0 ? _volError : "请确认 WI-SP500 立体声音频输出已在系统中启用");
                Invalidate();
                return;
            }
            bool target = !_volMuted;
            string err;
            if (_vol.TrySetMute(target, out err))
            {
                _volMuted = target;
                _statusKind = "ok";
                _status = target ? "耳机播放端点已静音（Windows 经 AVRCP 发送）" : "已取消静音（Windows 经 AVRCP 发送）";
            }
            else
            {
                _statusKind = "err";
                _status = "静音设置失败：" + err;
            }
            Invalidate();
        }

        // ───────────────────────── 布局与命中区 ─────────────────────────

        private RectangleF CloseRect { get { return new RectangleF(W - 56f, 20f, 34f, 34f); } }
        private RectangleF CardInfo { get { return new RectangleF(22f, 78f, W - 44f, 136f); } }
        private RectangleF CardMedia { get { return new RectangleF(22f, 222f, W - 44f, 170f); } }
        private RectangleF CardVol { get { return new RectangleF(22f, 400f, W - 44f, 166f); } }
        private RectangleF CardNote { get { return new RectangleF(22f, 574f, W - 44f, 112f); } }

        private RectangleF BtnPrev
        {
            get { float x0 = CardMedia.X + (CardMedia.Width - 486f) / 2f; return new RectangleF(x0, CardMedia.Y + 54f, 150f, 48f); }
        }
        private RectangleF BtnPlay
        {
            get { float x0 = CardMedia.X + (CardMedia.Width - 486f) / 2f; return new RectangleF(x0 + 168f, CardMedia.Y + 54f, 150f, 48f); }
        }
        private RectangleF BtnNext
        {
            get { float x0 = CardMedia.X + (CardMedia.Width - 486f) / 2f; return new RectangleF(x0 + 336f, CardMedia.Y + 54f, 150f, 48f); }
        }
        private RectangleF BtnVolDown { get { return new RectangleF(CardVol.X + 18f, CardVol.Y + 90f, 136f, 36f); } }
        private RectangleF BtnVolUp { get { return new RectangleF(CardVol.X + 164f, CardVol.Y + 90f, 136f, 36f); } }
        private RectangleF BtnMute { get { return new RectangleF(CardVol.X + 310f, CardVol.Y + 90f, 208f, 36f); } }

        private string HitAt(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            if (CloseRect.Contains(pt)) return "close";
            if (BtnPrev.Contains(pt)) return "prev";
            if (BtnPlay.Contains(pt)) return "play";
            if (BtnNext.Contains(pt)) return "next";
            if (BtnVolDown.Contains(pt)) return "voldown";
            if (BtnVolUp.Contains(pt)) return "volup";
            if (BtnMute.Contains(pt)) return "mute";
            return "";
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            string k = HitAt(e.Location);
            if (k == "" && e.Y <= 76)
            {
                _dragging = true;
                Point sp = Cursor.Position;
                _dragOffset = new Point(sp.X - Location.X, sp.Y - Location.Y);
                Capture = true;
                return;
            }
            _pressedKey = k;
            Invalidate();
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
            string k = HitAt(e.Location);
            if (k != _hoverKey) { _hoverKey = k; Invalidate(); }
            Cursor = k.Length > 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging) { _dragging = false; Capture = false; return; }
            if (e.Button != MouseButtons.Left) return;
            string hit = HitAt(e.Location);
            string pressed = _pressedKey;
            _pressedKey = "";
            Invalidate();
            if (pressed.Length == 0 || pressed != hit) return;
            if (pressed == "close") { Close(); return; }
            if (_shotPreview) return;
            if (pressed == "prev") { SendMedia(MediaCommand.Previous); return; }
            if (pressed == "play") { SendMedia(MediaCommand.PlayPause); return; }
            if (pressed == "next") { SendMedia(MediaCommand.Next); return; }
            if (pressed == "voldown") { ChangeVolume(-5); return; }
            if (pressed == "volup") { ChangeVolume(5); return; }
            if (pressed == "mute") { ToggleMute(); return; }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverKey.Length > 0) { _hoverKey = ""; Invalidate(); }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
        }

        // ───────────────────────── 绘制 ─────────────────────────

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF full = new RectangleF(0, 0, W, H);
            GlassUi.PaintAuroraBackdrop(g, full, _wall, _animClock);
            using (GraphicsPath frame = GlassUi.Round(new RectangleF(0.75f, 0.75f, W - 1.5f, H - 1.5f), 26f))
            using (LinearGradientBrush fb = new LinearGradientBrush(new PointF(0, 0), new PointF(W, H),
                Color.FromArgb(225, 255, 255, 255), Color.FromArgb(95, 255, 255, 255)))
            using (Pen fp = new Pen(fb, 1.5f))
                g.DrawPath(fp, frame);
            using (SolidBrush wash = new SolidBrush(Color.FromArgb(34, 244, 249, 255)))
                g.FillRectangle(wash, 12f, 12f, W - 24f, H - 24f);

            DrawHeader(g);
            DrawInfoCard(g);
            DrawMediaCard(g);
            DrawVolumeCard(g);
            DrawNoteCard(g);
            DrawStatus(g);
        }

        private void DrawHeader(Graphics g)
        {
            RectangleF iconRect = new RectangleF(26f, 20f, 44f, 44f);
            using (GraphicsPath ip = GlassUi.Round(iconRect, 14.5f))
            using (LinearGradientBrush ib = new LinearGradientBrush(iconRect,
                Color.FromArgb(245, GlassUi.Current.Primary), Color.FromArgb(240, GlassUi.Current.PrimarySecond), 60f))
                g.FillPath(ib, ip);
            IconPainter.DrawDeviceForName(g, new RectangleF(iconRect.X + 7f, iconRect.Y + 7f, 30f, 30f),
                DeviceKind.Headset, _deviceName, Color.White, 1.9f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString(_deviceName + " · 设备设置", _fTitle, tb, new PointF(84f, 19f));
            using (SolidBrush sb = new SolidBrush(Muted))
                g.DrawString("标准蓝牙 4.2 · AVRCP 媒体键 / 播放端点音量 · 无专用 App", _fSub, sb, new PointF(85f, 49f));

            bool hov = _hoverKey == "close" || _pressedKey == "close";
            RectangleF cr = CloseRect;
            using (GraphicsPath cp = GlassUi.Round(cr, cr.Width / 2f))
            using (SolidBrush cb = new SolidBrush(Color.FromArgb(hov ? 150 : 95, 255, 255, 255)))
                g.FillPath(cb, cp);
            using (Pen xp = new Pen(Color.FromArgb(255, 51, 65, 85), 1.9f))
            {
                xp.StartCap = LineCap.Round; xp.EndCap = LineCap.Round;
                float cx = cr.X + cr.Width / 2f, cy = cr.Y + cr.Height / 2f;
                g.DrawLine(xp, cx - 5.5f, cy - 5.5f, cx + 5.5f, cy + 5.5f);
                g.DrawLine(xp, cx + 5.5f, cy - 5.5f, cx - 5.5f, cy + 5.5f);
            }
        }

        private void DrawHeaderRow(Graphics g, RectangleF card, string title, string right)
        {
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString(title, _fH2, tb, new PointF(card.X + 18f, card.Y + 14f));
            if (!string.IsNullOrEmpty(right))
            {
                using (StringFormat rf = new StringFormat())
                {
                    rf.Alignment = StringAlignment.Far;
                    rf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush rb = new SolidBrush(Color.FromArgb(228, 71, 85, 105)))
                        g.DrawString(right, _fSmall, rb, new RectangleF(card.X + 150f, card.Y + 15f, card.Width - 168f, 22f), rf);
                }
            }
        }

        private void DrawInfoCard(Graphics g)
        {
            RectangleF card = CardInfo;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawHeaderRow(g, card, "设备资料", "索尼中国官方资料 · v18.20 更新");

            string[] vals = new string[] { "13.5mm", "18g", "IPX4", "8h" };
            string[] caps = new string[] { "开放型动圈单元", "轻量颈挂设计", "防汗防泼溅", "音乐 / 通话续航" };
            float cellW = (card.Width - 36f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                float x = card.X + 18f + i * cellW;
                using (SolidBrush vb = new SolidBrush(AccentDeep))
                    g.DrawString(vals[i], _fVal, vb, new PointF(x, card.Y + 45f));
                using (SolidBrush cb = new SolidBrush(Muted))
                    g.DrawString(caps[i], _fSmall, cb, new PointF(x, card.Y + 72f));
            }
            using (SolidBrush lb = new SolidBrush(Color.FromArgb(235, 51, 65, 85)))
            {
                g.DrawString("蓝牙 4.2 · SBC / AAC · A2DP / AVRCP / HFP / HSP · NFC 一触即连", _fSmall, lb, new PointF(card.X + 18f, card.Y + 96f));
                using (SolidBrush mb = new SolidBrush(Muted))
                    g.DrawString("USB 充电约 2 小时（快充 15 分钟约 60 分钟播放）· 待机最长 200 小时", _fSmall, mb, new PointF(card.X + 18f, card.Y + 114f));
            }
        }

        private void DrawMediaCard(Graphics g)
        {
            RectangleF card = CardMedia;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawHeaderRow(g, card, "媒体控制", "标准媒体键 · Windows 转发");

            DrawActionButton(g, BtnPrev, "上一曲", "prev", false);
            DrawActionButton(g, BtnPlay, "播放 / 暂停", "play", true);
            DrawActionButton(g, BtnNext, "下一曲", "next", false);

            string hint = "WI-SP500 官方没有专用 App，也不提供 EQ / 降噪写入；本页发送 Windows 标准媒体传输键，"
                + "由系统媒体会话与 AVRCP 控制当前播放器。若耳机未连接或未选中为播放输出，按键不会到达耳机。";
            DrawWrapped(g, hint, card.X + 18f, card.Y + 112f, card.Width - 36f, 50f, _fSmall, Color.FromArgb(225, 71, 85, 105));
        }

        private void DrawActionButton(Graphics g, RectangleF r, string text, string key, bool primary)
        {
            bool hover = _hoverKey == key;
            bool pressed = _pressedKey == key;
            RectangleF rr = new RectangleF(r.X, r.Y + (pressed ? 1.5f : 0f), r.Width, r.Height);
            GlassUi.DrawGlassButton(g, rr, text, _fButton, hover, pressed, primary, false, true);
        }

        private void DrawVolumeCard(Graphics g)
        {
            RectangleF card = CardVol;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            string right = VolReady
                ? (!string.IsNullOrEmpty(_volEndpoint) ? "端点：" + _volEndpoint : "WI-SP500 播放端点")
                : "未找到活动播放端点";
            DrawHeaderRow(g, card, "音量与静音", right);

            string volTxt = _volValue < 0 ? "--" : _volMuted ? _volValue + "% · 已静音" : _volValue + "%";
            Color volColor = !VolReady ? Color.FromArgb(255, 148, 163, 184) : (_volMuted ? Color.FromArgb(255, 180, 83, 9) : AccentDeep);
            using (SolidBrush vb = new SolidBrush(volColor))
                g.DrawString(volTxt, _fBig, vb, new PointF(card.X + 20f, card.Y + 40f));
            using (SolidBrush nb = new SolidBrush(Muted))
                g.DrawString(VolReady ? "播放端点音量 · AVRCP" : "请确认 WI-SP500 立体声输出已启用", _fSmall, nb,
                    new PointF(card.X + 20f, card.Y + 72f));

            DrawActionButton(g, BtnVolDown, "音量 -", "voldown", false);
            DrawActionButton(g, BtnVolUp, "音量 +", "volup", false);
            DrawActionButton(g, BtnMute, _volMuted ? "取消静音" : "静音", "mute", false);

            string hint = "通过 WI-SP500 在 Windows 中的活动播放端点控制音量 / 静音，系统经 AVRCP 发送到耳机；"
                + "未找到端点时如实提示，不改用其它设备音量。";
            DrawWrapped(g, hint, card.X + 18f, card.Y + 132f, card.Width - 36f, 30f, _fSmall, Color.FromArgb(225, 71, 85, 105));
        }

        private void DrawNoteCard(Graphics g)
        {
            RectangleF card = CardNote;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawHeaderRow(g, card, "控制能力说明", "不伪造写入");

            string text = "本机实测 Windows 为 WI-SP500 安装的服务只有 A2DP（音频）、AVRCP（遥控）、HFP（免提通话），"
                + "没有 SPP / 厂商私有配置服务；索尼官方也未提供 WI-SP500 的 Sound Connect / Headphones Connect 客户端。"
                + "因此不能向耳机写入 EQ、降噪或固件配置；本页仅做标准媒体键与播放端点音量 / 静音控制。";
            DrawWrapped(g, text, card.X + 18f, card.Y + 44f, card.Width - 36f, 62f, _fSmall, Color.FromArgb(235, 51, 65, 85));
        }

        private void DrawStatus(Graphics g)
        {
            GlassUi.DrawStatusFooter(g, W, H, _status, _statusKind, _fSmall);
        }

        private static void DrawWrapped(Graphics g, string text, float x, float y, float w, float h, Font font, Color color)
        {
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.Character;
                sf.FormatFlags = StringFormatFlags.LineLimit;
                using (SolidBrush b = new SolidBrush(color))
                    g.DrawString(text, font, b, new RectangleF(x, y, w, h), sf);
            }
        }
    }
}