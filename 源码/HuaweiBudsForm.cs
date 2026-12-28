using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// 华为 FreeBuds 系列（重点适配 FreeBuds Pro 2）耳机设置窗口。
    /// 通过蓝牙 SPP 协议读取/写入：噪声控制（关闭/降噪/透传 + 三档降噪强度）、
    /// 均衡器预设、音质偏好、长按手势、长按噪声循环、上下滑动手势、摘下自动暂停。
    /// 沿用主界面的苹果液态玻璃风格，作为独立单窗口与主界面切换。
    /// </summary>
    public sealed class HuaweiBudsForm : Form
    {
        private const float W = 1000f;
        private const float H = 704f;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private readonly IHuaweiBudsSession _session;
        private readonly Func<bool> _isDeviceConnected;
        private readonly string _selfMac;
        private bool _deviceConnected = true;
        private long _lastConnCheckMs;
        private HuaweiBudsState _state;
        private readonly Dictionary<string, RectangleF> _hits = new Dictionary<string, RectangleF>();
        private readonly List<string> _hitOrder = new List<string>();

        private int _activeTab = 0;
        private bool _loading;
        private bool _applying;
        private bool _loadedOnce;
        private bool _disposedSession;
        private string _loadError = "";
        private string _status = "正在初始化…";
        private string _statusKind = "info"; // info / ok / err / warn
        private float _savedFlashUntil = -1f;

        private Bitmap _wall;
        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fH2 = new Font("Microsoft YaHei UI", 11.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fH3 = new Font("Microsoft YaHei UI", 10.3f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBody = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fBodyB = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmallB = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fTiny = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fVal = new Font("Microsoft YaHei UI", 10.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fPct = new Font("Microsoft YaHei UI", 13.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fTab = new Font("Microsoft YaHei UI", 10.2f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);

        private readonly System.Windows.Forms.Timer _animTimer;
        private readonly DateTime _swStart = DateTime.UtcNow;
        private double _lastTickMs = -1;
        private float _animClock;

        private string _hoverKey = "";
        private string _pressedKey = "";
        private bool _dragging;
        private Point _dragOffset;

        private static readonly Color Ink = Color.FromArgb(255, 15, 23, 42);
        private static readonly Color Muted = Color.FromArgb(255, 71, 85, 105);
        private static readonly Color SoftInk = Color.FromArgb(255, 30, 41, 59);
        private static Color Accent { get { return GlassUi.Current.Primary; } }
        private static Color AccentDeep { get { return GlassUi.Current.PrimaryDeep; } }
        private static readonly Color Green = Color.FromArgb(255, 5, 150, 105);
        private static readonly Color GreenBright = Color.FromArgb(255, 16, 185, 129);
        private static readonly Color Amber = Color.FromArgb(255, 217, 119, 6);
        private static readonly Color Red = Color.FromArgb(255, 220, 38, 38);
        private static readonly Color Blue = Color.FromArgb(255, 37, 99, 235);

        public Action Saved;
        /// <summary>v18.38.4：每次成功读取到耳机状态后回调，用于把电量分项回写主界面状态（不另开 SPP 连接）。</summary>
        public Action<HuaweiBudsState> StateRead;

        public HuaweiBudsForm(IHuaweiBudsSession session, int initialTab = 0, Func<bool> isDeviceConnected = null, string selfMacHex = "")
        {
            if (session == null) throw new ArgumentNullException("session");
            _session = session;
            _isDeviceConnected = isDeviceConnected;
            _selfMac = selfMacHex ?? "";
            _activeTab = Math.Max(0, Math.Min(4, initialTab));
            try { _deviceConnected = _isDeviceConnected == null || _isDeviceConnected(); } catch { _deviceConnected = true; }
            Text = "华为 FreeBuds 耳机 · 设备设置";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            KeyPreview = true;
            ClientSize = new Size((int)W, (int)H);
            BackColor = Color.FromArgb(238, 246, 255);
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { _wall = GlassUi.LoadBackdropBlur(96, 105); } catch { _wall = null; }
            GlassUi.AppearanceChanged += OnAppearanceChanged;
            // 打开 / 关闭展开动画统一由 GlassPageMotion 处理
            _animTimer = new System.Windows.Forms.Timer();
            _animTimer.Interval = 33;
            _animTimer.Tick += delegate { OnAnimTick(); };
            _animTimer.Start();
            _status = "正在准备…";
        }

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
            try
            {
                int pref = 1; // DWMWCP_DONOTROUND：外轮廓由 26px Region 精确裁出
                DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int));
            }
            catch { }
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

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ApplyRoundedRegion();
        }

        private void OnAppearanceChanged()
        {
            try
            {
                Bitmap old = _wall;
                _wall = GlassUi.LoadBackdropBlur(96, 105);
                if (old != null) old.Dispose();
            }
            catch { }
            Invalidate();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Activate(); BringToFront(); } catch { }
            BeginLoad();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { GlassUi.AppearanceChanged -= OnAppearanceChanged; } catch { }
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            try { if (_wall != null) { _wall.Dispose(); _wall = null; } } catch { }
            try { StopFindIfRingingSync(); } catch { }
            try
            {
                if (!_disposedSession) { _disposedSession = true; _session.Dispose(); }
            }
            catch { }
            try
            {
                _fTitle.Dispose(); _fSub.Dispose(); _fH2.Dispose(); _fH3.Dispose(); _fBody.Dispose(); _fBodyB.Dispose();
                _fSmall.Dispose(); _fSmallB.Dispose(); _fTiny.Dispose(); _fVal.Dispose(); _fPct.Dispose(); _fTab.Dispose(); _fButton.Dispose();
            }
            catch { }
            base.OnFormClosed(e);
        }

        // ───────────────────────── 动画与状态 ─────────────────────────

        private static long NowMs()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        /// <summary>v18.38.4：从主状态读取当前设备是否仍连接；断开时暂停控制并保留页面，重连后自动恢复。</summary>
        private void PumpConnectionState(bool allowResume)
        {
            if (_isDeviceConnected == null) return;
            bool nowConn;
            try { nowConn = _isDeviceConnected(); } catch { nowConn = false; }
            if (nowConn == _deviceConnected) return;
            _deviceConnected = nowConn;
            _hoverKey = "";
            _pressedKey = "";
            if (!nowConn)
            {
                _status = "耳机已断开连接 · 控制已暂停，重新连接后自动恢复";
                _statusKind = "warn";
                Invalidate();
            }
            else
            {
                _status = "耳机已重新连接，正在恢复读取…";
                _statusKind = "info";
                Invalidate();
                if (allowResume && !_loading && !_applying) BeginLoad();
            }
        }

        private void OnAnimTick()
        {
            double nowMs = (DateTime.UtcNow - _swStart).TotalMilliseconds;
            double dt = _lastTickMs < 0 ? 33 : Math.Max(0, Math.Min(90, nowMs - _lastTickMs));
            _lastTickMs = nowMs;
            _animClock += (float)(dt / 1000.0);
            if (_savedFlashUntil > 0 && _animClock > _savedFlashUntil) _savedFlashUntil = -1f;
            long nowTick = NowMs();
            if (nowTick - _lastConnCheckMs >= 300)
            {
                _lastConnCheckMs = nowTick;
                PumpConnectionState(true);
            }
            if (Visible) Invalidate();
        }

        private void SetStatus(string text, bool error)
        {
            _status = text ?? "";
            _statusKind = error ? "err" : "ok";
        }

        private void SetStatus(string text)
        {
            SetStatus(text, false);
        }

        private static string OneLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private void BeginLoad()
        {
            if (_loading || _applying) return;
            if (_isDeviceConnected != null)
            {
                try { _deviceConnected = _isDeviceConnected(); } catch { _deviceConnected = false; }
            }
            if (!_deviceConnected )
            {
                _loading = false;
                SetStatus("耳机尚未重新连接 · 请重新连接后再试", true);
                _statusKind = "warn";
                Invalidate();
                return;
            }
            _loading = true;
            _loadError = "";
            _status = "正在读取耳机状态…";
            _statusKind = "info";
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    HuaweiBudsState s = _session.ReadState();
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _loading = false;
                            if (_isDeviceConnected != null)
                            {
                                bool nowConn;
                                try { nowConn = _isDeviceConnected(); } catch { nowConn = false; }
                                if (!nowConn )
                                {
                                    PumpConnectionState(false);
                                    return;
                                }
                            }
                            ApplyState(s, "已读取耳机状态 · " + DateTime.Now.ToString("HH:mm:ss"));
                        }));
                    }
                    catch { }
                }
                catch (Exception ex)
                {
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _loading = false;
                            bool nowConn = true;
                            if (_isDeviceConnected != null)
                            {
                                try { nowConn = _isDeviceConnected(); } catch { nowConn = false; }
                            }
                            if (!nowConn )
                            {
                                PumpConnectionState(false);
                                // 设备断开时保留旧状态并显示断连遮罩，不把 SPP 超时误报成设置读取失败
                                if (_state == null) _loadError = "";
                                _status = "耳机已断开连接 · 控制已暂停，重新连接后自动恢复";
                                _statusKind = "warn";
                                Invalidate();
                                return;
                            }
                            if (_state == null)
                            {
                                _loadError = ex.Message;
                                _status = "读取失败";
                                _statusKind = "err";
                            }
                            else
                            {
                                SetStatus("读取失败：" + OneLine(ex.Message), true);
                            }
                            Invalidate();
                        }));
                    }
                    catch { }
                }
            });
        }

        private void ApplyState(HuaweiBudsState s, string status)
        {
            if (s == null) { _loadError = "耳机没有返回设置数据"; _loading = false; Invalidate(); return; }
            _state = s;
            _loadError = "";
            _loadedOnce = true;
            _status = status;
            _statusKind = "ok";
            try { if (StateRead != null) StateRead(s); } catch { }
            Invalidate();
        }

        /// <summary>v18.38.4：切换连接 / 解除配对后耳机需要一点时间生效，延迟再回读一次，避免界面停留在旧列表。</summary>
        private void ScheduleFollowUpLoad()
        {
            System.Windows.Forms.Timer uiTimer = new System.Windows.Forms.Timer();
            uiTimer.Interval = 1300;
            uiTimer.Tick += delegate
            {
                uiTimer.Stop();
                uiTimer.Dispose();
                if (IsDisposed || !IsHandleCreated) return;
                if (_loading || _applying || !Visible) return;
                bool conn = true;
                if (_isDeviceConnected != null)
                {
                    try { conn = _isDeviceConnected(); } catch { conn = false; }
                }
                if (conn) BeginLoad();
            };
            uiTimer.Start();
        }

        private void RunAction(string pending, string done, Action<IHuaweiBudsSession> work, bool followUpReload = false)
        {
            if (_loading || _applying || _state == null) return;
            if (!_deviceConnected )
            {
                _status = "耳机已断开连接 · 请重新连接后再操作";
                _statusKind = "warn";
                Invalidate();
                return;
            }
            _applying = true;
            _status = pending;
            _statusKind = "info";
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    work(_session);
                    HuaweiBudsState s = _session.ReadState();
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _applying = false;
                            ApplyState(s, done + " · " + DateTime.Now.ToString("HH:mm:ss"));
                            _savedFlashUntil = _animClock + 0.9f;
                            if (Saved != null) { try { Saved(); } catch { } }
                            if (followUpReload) ScheduleFollowUpLoad();
                        }));
                    }
                    catch { }
                }
                catch (Exception ex)
                {
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _applying = false;
                            bool nowConn = true;
                            if (_isDeviceConnected != null)
                            {
                                try { nowConn = _isDeviceConnected(); } catch { nowConn = false; }
                            }
                            if (!nowConn )
                            {
                                PumpConnectionState(false);
                                _status = "耳机已断开连接 · 写入未完成，重新连接后请重试";
                                _statusKind = "warn";
                            }
                            else
                            {
                                SetStatus("写入失败：" + OneLine(ex.Message), true);
                            }
                            Invalidate();
                        }));
                    }
                    catch { }
                }
            });
        }

        // ───────────────────────── 交互 ─────────────────────────

        private void Reg(string key, RectangleF rect)
        {
            _hits[key] = rect;
            _hitOrder.Add(key);
        }

        private string HitAt(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            for (int i = _hitOrder.Count - 1; i >= 0; i--)
            {
                string k = _hitOrder[i];
                RectangleF r;
                if (_hits.TryGetValue(k, out r) && r.Contains(pt)) return k;
            }
            if (p.Y <= 62) return "title";
            return "";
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
            if (k != _hoverKey)
            {
                _hoverKey = k;
                Invalidate();
            }
            Cursor = (k.Length > 0 && k != "title") ? Cursors.Hand : (k == "title" ? Cursors.SizeAll : Cursors.Default);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_dragging) return;
            if (_hoverKey.Length > 0) { _hoverKey = ""; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            string k = HitAt(e.Location);
            if (k == "title")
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

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                Capture = false;
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            string hit = HitAt(e.Location);
            string pressed = _pressedKey;
            _pressedKey = "";
            Invalidate();
            if (pressed.Length == 0 || pressed != hit) return;
            HandleClick(hit);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                RequestClose();
            }
        }

        private void StopFindIfRingingSync()
        {
            if (_state == null || _session == null) return;
            if (!_state.FindLeftRinging && !_state.FindRightRinging) return;
            try { _session.StopFindRinging(); } catch { }
            _state.FindLeftRinging = false;
            _state.FindRightRinging = false;
            _status = "已停止响铃（离开查找页）";
        }

        private void RequestClose()
        {
            // 断连状态允许随时关闭页面，不因后台 SPP 超时把用户困在设置页里
            if (_deviceConnected && (_applying || _loading))
            {
                SetStatus("正在与耳机通信，请稍候…", true);
                Invalidate();
                return;
            }
            Close();
        }

        private static string NormalizeMac(string mac)
        {
            if (string.IsNullOrEmpty(mac)) return "";
            return mac.Replace(":", "").Replace("-", "").Trim().ToUpperInvariant();
        }

        private static string ReverseMacHex(string hex)
        {
            if (hex == null || hex.Length != 12) return hex ?? "";
            StringBuilder sb = new StringBuilder(12);
            for (int i = 10; i >= 0; i -= 2) sb.Append(hex.Substring(i, 2));
            return sb.ToString();
        }

        private bool IsSelfMac(string mac)
        {
            string self = NormalizeMac(_selfMac);
            string m = NormalizeMac(mac);
            if (self.Length != 12 || m.Length != 12) return false;
            return m == self || ReverseMacHex(m) == self || m == ReverseMacHex(self);
        }

        /// <summary>识别列表中的本机电脑：耳机记录的是电脑蓝牙名称（通常等于 Windows 计算机名），避免本机误删自己的配对。</summary>
        private static bool IsSelfDevice(HuaweiDualDevice d)
        {
            if (d == null) return false;
            string machine = Environment.MachineName;
            if (string.IsNullOrEmpty(machine) || string.IsNullOrEmpty(d.Name)) return false;
            return string.Equals(d.Name.Trim(), machine.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private HuaweiDualDevice FindDualDevice(string mac)
        {
            if (_state == null || _state.DualDevices == null) return null;
            string target = NormalizeMac(mac);
            for (int i = 0; i < _state.DualDevices.Count; i++)
            {
                HuaweiDualDevice d = _state.DualDevices[i];
                if (d != null && NormalizeMac(d.Mac) == target) return d;
            }
            return null;
        }

        private void HandleClick(string key)
        {
            if (string.IsNullOrEmpty(key) || key == "title") return;
            if (key == "close" || key == "done") { RequestClose(); return; }
            if (key == "reload" || key == "retry")
            {
                if (_loading || _applying) return;
                if (_isDeviceConnected != null)
                {
                    try { _deviceConnected = _isDeviceConnected(); } catch { _deviceConnected = false; }
                }
                if (!_deviceConnected )
                {
                    SetStatus("耳机尚未重新连接 · 请先重新连接耳机", true);
                    _statusKind = "warn";
                    Invalidate();
                    return;
                }
                BeginLoad();
                return;
            }
            if (key.StartsWith("tab:"))
            {
                int idx;
                if (int.TryParse(key.Substring(4), out idx) && !_loading && !_applying)
                {
                    int next = Math.Max(0, Math.Min(4, idx));
                    if (_activeTab == 4 && next != 4) StopFindIfRingingSync();
                    _activeTab = next;
                    Invalidate();
                }
                return;
            }
            if (!_deviceConnected )
            {
                SetStatus("耳机已断开连接 · 请重新连接后再操作", true);
                _statusKind = "warn";
                Invalidate();
                return;
            }
            if (_state == null || _loading || _applying) return;
            if (key.StartsWith("anc:"))
            {
                int mode;
                if (!int.TryParse(key.Substring(4), out mode) || mode < 0 || mode > 2) return;
                if (_state.AncMode == mode) return;
                int m = mode;
                string label = m == 1 ? "降噪" : (m == 2 ? "透传" : "关闭");
                RunAction("正在切换噪声模式…", "已切换到「" + label + "」", delegate(IHuaweiBudsSession s) { s.SetAncMode(m); });
                return;
            }
            if (key.StartsWith("level:"))
            {
                int code;
                if (!int.TryParse(key.Substring(6), out code)) return;
                if (_state.AncMode == 1)
                {
                    if (code < 0 || code > 2) return;
                    if (_state.AncCancelLevel == code) return;
                    int c = code;
                    string label = c == 1 ? "舒适" : (c == 2 ? "深度" : "均衡");
                    RunAction("正在调整降噪强度…", "降噪强度已设为「" + label + "」", delegate(IHuaweiBudsSession s) { s.SetAncLevel(c); });
                    return;
                }
                if (_state.AncMode == 2)
                {
                    if (code != 1 && code != 2) return;
                    if (_state.AncCancelLevel == code) return;
                    int c = code;
                    string label = c == 1 ? "人声增强" : "标准透传";
                    RunAction("正在调整透传模式…", "透传已设为「" + label + "」", delegate(IHuaweiBudsSession s) { s.SetAncLevel(c); });
                    return;
                }
                SetStatus("请先切换到「降噪」或「透传」模式，再调整档位", true);
                Invalidate();
                return;
            }
            if (key.StartsWith("eq:"))
            {
                int id;
                if (!int.TryParse(key.Substring(3), out id)) return;
                HuaweiEqPresetInfo info = HuaweiEqCatalog.Find(_state, _state.Model, id);
                if (info == null || _state.EqPreset == id) return;
                int pid = id;
                string title = info.Title;
                RunAction("正在切换均衡器预设…", "已切换均衡器「" + title + "」", delegate(IHuaweiBudsSession s) { s.SetEqPreset(pid); });
                return;
            }
            if (key.StartsWith("quality:"))
            {
                int q;
                if (!int.TryParse(key.Substring(8), out q) || (q != 0 && q != 1)) return;
                if (_state.QualityPref < 0)
                {
                    SetStatus("当前耳机未返回音质偏好设置", true);
                    Invalidate();
                    return;
                }
                if (_state.QualityPref == q) return;
                int qv = q;
                RunAction("正在切换音质偏好…", q == 0 ? "已设为「连接优先」" : "已设为「音质优先」", delegate(IHuaweiBudsSession s) { s.SetQualityPref(qv); });
                return;
            }
            if (key.StartsWith("longtap:"))
            {
                string[] parts = key.Split(':');
                if (parts.Length != 3) return;
                int ear, act;
                if (!int.TryParse(parts[1], out ear) || !int.TryParse(parts[2], out act)) return;
                bool right = ear == 1;
                int cur = right ? _state.LongTapRight : _state.LongTapLeft;
                if (cur == act) return;
                bool r = right; int a = act;
                RunAction("正在写入长按手势…", (right ? "右耳" : "左耳") + (act == 10 ? "长按已设为「切换噪声控制」" : "长按已设为「关闭」"),
                    delegate(IHuaweiBudsSession s) { s.SetLongTap(r, a); });
                return;
            }
            if (key.StartsWith("noisecycle:"))
            {
                string[] parts = key.Split(':');
                if (parts.Length != 3) return;
                int ear, opt;
                if (!int.TryParse(parts[1], out ear) || !int.TryParse(parts[2], out opt)) return;
                bool right = ear == 1;
                int cur = right ? _state.NoiseCycleRight : _state.NoiseCycleLeft;
                if (cur == opt) return;
                bool r = right; int o = opt;
                RunAction("正在写入噪声循环模式…", (right ? "右耳" : "左耳") + "切换顺序：" + NoiseCycleLabel(opt),
                    delegate(IHuaweiBudsSession s) { s.SetNoiseCycle(r, o); });
                return;
            }
            if (key == "swipe:-1" || key == "swipe:0")
            {
                int opt = key.EndsWith("-1", StringComparison.Ordinal) ? -1 : 0;
                if (_state.SwipeGesture == opt) return;
                int o = opt;
                RunAction("正在写入滑动手势…", opt == 0 ? "上下滑动已设为「音量调节」" : "上下滑动已设为「关闭」",
                    delegate(IHuaweiBudsSession s) { s.SetSwipeGesture(o); });
                return;
            }
            if (key == "autopause")
            {
                bool next = !_state.AutoPause;
                RunAction("正在写入佩戴检测设置…", next ? "已开启「摘下自动暂停」" : "已关闭「摘下自动暂停」",
                    delegate(IHuaweiBudsSession s) { s.SetAutoPause(next); });
                return;
            }
            if (key == "lowlatency")
            {
                if (!_state.LowLatencySupported) return;
                bool next = !_state.LowLatency;
                RunAction(next ? "正在开启游戏低延迟…" : "正在关闭游戏低延迟…",
                    next ? "已开启「游戏低延迟」" : "已关闭「游戏低延迟」",
                    delegate(IHuaweiBudsSession s) { s.SetLowLatency(next); });
                return;
            }
            if (key.StartsWith("lang:"))
            {
                if (!_state.VoiceLangSupported) return;
                string code = key.Substring(5);
                if (string.IsNullOrEmpty(code) || string.Equals(_state.VoiceLangCurrent, code, StringComparison.OrdinalIgnoreCase)) return;
                string label = VoiceLangTitle(code);
                RunAction("正在切换语音提示语言…", "已发送「" + label + "」，请听提示音确认",
                    delegate(IHuaweiBudsSession s) { s.SetVoiceLanguage(code); });
                return;
            }
            if (key.StartsWith("tap:"))
            {
                if (!_state.TapSupported) return;
                string[] parts = key.Split(':');
                if (parts.Length != 4) return;
                int type, scene, act;
                if (!int.TryParse(parts[1], out type) || !int.TryParse(parts[2], out scene) || !int.TryParse(parts[3], out act)) return;
                if (!HuaweiBudsProtocol.IsValidTapAction(type, scene, act)) return;
                if (HuaweiBudsProtocol.TapValue(_state, type, scene) == act) return;
                int t = type, sc = scene, a = act;
                string label = TapActionTitle(act);
                RunAction("正在写入点按手势…", TapGestureName(type, scene) + "已设为「" + label + "」",
                    delegate(IHuaweiBudsSession s) { s.SetTapGesture(t, sc, a); });
                return;
            }
            if (key.StartsWith("find:"))
            {
                if (!_state.FindSupported) return;
                bool left = _state.FindLeftRinging, right = _state.FindRightRinging;
                if (key == "find:left" || key == "find:right")
                {
                    bool isLeft = key == "find:left";
                    bool cur = isLeft ? left : right;
                    bool target = !cur;
                    string ear = isLeft ? "左耳" : "右耳";
                    int side = isLeft ? 0 : 1;
                    RunAction(target ? "正在让" + ear + "响铃…" : "正在停止" + ear + "响铃…",
                        target ? ear + "已开始响铃" : "已停止" + ear + "响铃",
                        delegate(IHuaweiBudsSession s) { s.SetFindRinging(side, target); });
                    return;
                }
                if (key == "find:both")
                {
                    if (left || right)
                    {
                        RunAction("正在停止双耳响铃…", "已停止双耳响铃",
                            delegate(IHuaweiBudsSession s) { s.StopFindRinging(); });
                    }
                    else
                    {
                        RunAction("正在让双耳响铃…", "双耳已开始响铃", delegate(IHuaweiBudsSession s)
                        {
                            s.SetFindRinging(0, true);
                            s.SetFindRinging(1, true);
                        });
                    }
                    return;
                }
            }
            if (key.StartsWith("spatial:mode:"))
            {
                if (!_state.SpatialSupported) return;
                int code;
                if (!int.TryParse(key.Substring("spatial:mode:".Length), out code) || code < 0 || code > 2) return;
                if (_state.SpatialMode == code) return;
                int c = code;
                RunAction("正在切换空间音频模式…", "空间音频已设为「" + SpatialModeLabel(c) + "」",
                    delegate(IHuaweiBudsSession s) { s.SetSpatialMode(c); });
                return;
            }
            if (key.StartsWith("spatial:effect:"))
            {
                if (!_state.SpatialSupported) return;
                int code;
                if (!int.TryParse(key.Substring("spatial:effect:".Length), out code) || code < 0 || code > 3) return;
                if (_state.SpatialEffect == code) return;
                int c = code;
                RunAction("正在切换空间音效场景…", "空间音效已设为「" + SpatialEffectLabel(c) + "」",
                    delegate(IHuaweiBudsSession s) { s.SetSpatialEffect(c); });
                return;
            }
            if (key == "dual:toggle")
            {
                if (_state.DualEnabled < 0) return;
                bool next = _state.DualEnabled != 1;
                RunAction(next ? "正在开启双设备连接…" : "正在关闭双设备连接…",
                    next ? "已开启「双设备连接」" : "已关闭「双设备连接」",
                    delegate(IHuaweiBudsSession s) { s.SetDualEnabled(next); }, true);
                return;
            }
            if (key.StartsWith("dual:conn:"))
            {
                string mac = key.Substring("dual:conn:".Length);
                HuaweiDualDevice dev = FindDualDevice(mac);
                if (dev == null) return;
                if (_state.DualEnabled != 1)
                {
                    SetStatus("请先开启「双设备连接」，再切换连接设备", true);
                    _statusKind = "warn";
                    Invalidate();
                    return;
                }
                bool connect = !dev.Connected;
                string name = dev.Name;
                RunAction(connect ? "正在请求连接「" + name + "」…" : "正在请求断开「" + name + "」…",
                    connect ? "已发送连接请求：" + name : "已发送断开请求：" + name,
                    delegate(IHuaweiBudsSession s) { s.SetDualConnect(mac, connect); }, true);
                return;
            }
            if (key.StartsWith("dual:pref:"))
            {
                string mac = key.Substring("dual:pref:".Length);
                HuaweiDualDevice dev = FindDualDevice(mac);
                if (dev == null || dev.Preferred) return;
                if (_state.DualEnabled != 1)
                {
                    SetStatus("请先开启「双设备连接」，再设置优先设备", true);
                    _statusKind = "warn";
                    Invalidate();
                    return;
                }
                string name = dev.Name;
                RunAction("正在设置优先设备…", "已将「" + name + "」设为优先连接",
                    delegate(IHuaweiBudsSession s) { s.SetDualPreferred(mac); }, true);
                return;
            }
            if (key.StartsWith("dual:auto:"))
            {
                string mac = key.Substring("dual:auto:".Length);
                HuaweiDualDevice dev = FindDualDevice(mac);
                if (dev == null) return;
                if (_state.DualEnabled != 1)
                {
                    SetStatus("请先开启「双设备连接」，再修改自动连接", true);
                    _statusKind = "warn";
                    Invalidate();
                    return;
                }
                bool next = !dev.AutoConnect;
                string name = dev.Name;
                RunAction("正在修改自动连接设置…", "已" + (next ? "开启" : "关闭") + "「" + name + "」的自动连接",
                    delegate(IHuaweiBudsSession s) { s.SetDualAutoConnect(mac, next); }, true);
                return;
            }
            if (key.StartsWith("dual:unpair:"))
            {
                string mac = key.Substring("dual:unpair:".Length);
                HuaweiDualDevice dev = FindDualDevice(mac);
                if (dev == null || IsSelfDevice(dev)) return;
                string name = dev.Name;
                DialogResult dr = MessageBox.Show(this,
                    "从耳机记忆列表中解除与「" + name + "」的配对？\n\n解除后该设备需要重新配对才能连接耳机，耳机的双设备连接设置也会随之更新。",
                    "解除配对", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
                if (dr != DialogResult.OK) return;
                RunAction("正在解除配对…", "已发送解除配对请求：" + name,
                    delegate(IHuaweiBudsSession s) { s.UnpairDualDevice(mac); }, true);
                return;
            }
        }

        private static string SpatialModeLabel(int mode)
        {
            if (mode == 1) return "头部跟踪";
            if (mode == 2) return "固定";
            return "关闭";
        }

        private static string SpatialEffectLabel(int effect)
        {
            if (effect == 1) return "剧场";
            if (effect == 2) return "影院";
            if (effect == 3) return "音乐厅";
            return "默认";
        }

        private static string NoiseCycleLabel(int opt)
        {
            if (opt == 2) return "关闭 ↔ 降噪 ↔ 透传";
            if (opt == 3) return "降噪 ↔ 透传";
            if (opt == 4) return "关闭 ↔ 透传";
            return "关闭 ↔ 降噪";
        }

        private static string TapActionTitle(int act)
        {
            if (act == 0) return "接听/挂断";
            if (act == 1) return "拒接来电";
            if (act == 2) return "播放/暂停";
            if (act == 3) return "上一首";
            if (act == 4) return "下一首";
            return "无操作";
        }

        private static string TapGestureName(int type, int scene)
        {
            if (scene == 1) return type == 0 ? "通话单击" : "通话双击";
            if (type == 0) return "音乐单击";
            if (type == 1) return "音乐双击";
            return "音乐三击";
        }

        private static string VoiceLangTitle(string code)
        {
            if (string.Equals(code, "zh-CN", StringComparison.OrdinalIgnoreCase)) return "中文";
            if (string.Equals(code, "en-GB", StringComparison.OrdinalIgnoreCase) || string.Equals(code, "en-US", StringComparison.OrdinalIgnoreCase)) return "English";
            return code;
        }

        // ───────────────────────── 绘制辅助 ─────────────────────────

        private void DrawText(Graphics g, string text, Font font, Color color, float x, float y, float w, float h,
            StringAlignment align, StringAlignment line, bool ellipsis)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = align;
                sf.LineAlignment = line;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.Trimming = ellipsis ? StringTrimming.EllipsisCharacter : StringTrimming.None;
                g.DrawString(text, font, b, new RectangleF(x, y, w, h), sf);
            }
        }

        private void DrawWrapped(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = align;
                sf.LineAlignment = StringAlignment.Near;
                sf.Trimming = StringTrimming.EllipsisWord;
                g.DrawString(text, font, b, rect, sf);
            }
        }

        private void DrawSwitch(Graphics g, RectangleF r, bool on, bool hover)
        {
            DrawSwitch(g, r, on, hover, true);
        }

        private void DrawSwitch(Graphics g, RectangleF r, bool on, bool hover, bool enabled)
        {
            bool active = enabled && on;
            using (GraphicsPath p = GlassUi.Round(r, r.Height / 2f))
            using (SolidBrush b = new SolidBrush(active ? Color.FromArgb(235, Accent) : Color.FromArgb(enabled ? (hover ? 105 : 70) : 46, 100, 116, 139)))
                g.FillPath(b, p);
            using (GraphicsPath p = GlassUi.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f), r.Height / 2f))
            using (Pen pen = new Pen(Color.FromArgb(active ? 130 : (enabled ? 90 : 60), 255, 255, 255), 1f))
                g.DrawPath(pen, p);
            float th = r.Height - 6f;
            float tx = on ? (r.Right - th - 3f) : (r.X + 3f);
            RectangleF thumb = new RectangleF(tx, r.Y + 3f, th, th);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(enabled ? 250 : 160, 255, 255, 255)))
                g.FillEllipse(tb, thumb);
            using (Pen tp = new Pen(Color.FromArgb(50, 15, 23, 42), 0.8f))
                g.DrawEllipse(tp, thumb);
        }

        private void DrawIconButton(Graphics g, RectangleF r, string glyph, bool hover, bool danger, bool enabled)
        {
            Color tint = danger && hover ? Color.FromArgb(230, 254, 226, 226) : Color.White;
            int top = hover ? 165 : 105, bot = hover ? 130 : 72;
            if (!enabled) { top = 70; bot = 50; }
            GlassUi.DrawGlassPanel(g, r, r.Width / 2f, top, bot, tint, false, 0, 0f);
            Color fg = danger && hover ? Red : (enabled ? SoftInk : Color.FromArgb(130, Muted));
            if (glyph == "×")
            {
                // v18.38.4：关闭符号放大并改为矢量绘制，视觉居中、线条清晰
                float cx = r.X + r.Width / 2f;
                float cy = r.Y + r.Height / 2f;
                float d = 7.4f;
                using (Pen xp = new Pen(fg, 2.4f))
                {
                    xp.StartCap = LineCap.Round;
                    xp.EndCap = LineCap.Round;
                    g.DrawLine(xp, cx - d, cy - d, cx + d, cy + d);
                    g.DrawLine(xp, cx + d, cy - d, cx - d, cy + d);
                }
                return;
            }
            DrawText(g, glyph, _fSmallB, fg, r.X, r.Y, r.Width, r.Height, StringAlignment.Center, StringAlignment.Center, false);
        }

        private void DrawChip(Graphics g, RectangleF r, string text, bool active, bool hover, bool enabled, float radius)
        {
            using (GraphicsPath p = GlassUi.Round(r, radius))
            {
                if (active)
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(r,
                        Color.FromArgb(245, Accent), Color.FromArgb(240, AccentDeep), 90f))
                        g.FillPath(b, p);
                }
                else
                {
                    int top = enabled ? (hover ? 170 : 112) : 58;
                    int bot = enabled ? (hover ? 135 : 78) : 48;
                    using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(top, 255, 255, 255), Color.FromArgb(bot, 255, 255, 255), 90f))
                        g.FillPath(b, p);
                }
            }
            using (GraphicsPath p = GlassUi.Round(new RectangleF(r.X + 0.6f, r.Y + 0.6f, r.Width - 1.2f, r.Height - 1.2f), Math.Max(1f, radius - 0.6f)))
            using (Pen pen = new Pen(active ? Color.FromArgb(170, 255, 255, 255) : Color.FromArgb(enabled ? 155 : 75, 255, 255, 255), 1f))
                g.DrawPath(pen, p);
            Color fg = active ? Color.White : (enabled ? Ink : Color.FromArgb(140, Muted));
            DrawText(g, text, _fSmallB, fg, r.X + 4f, r.Y, r.Width - 8f, r.Height, StringAlignment.Center, StringAlignment.Center, true);
        }

        private void DrawGlassTile(Graphics g, RectangleF r, float radius, float topA, float botA)
        {
            GlassUi.DrawGlassPanel(g, r, radius, (int)topA, (int)botA, Color.White, false, 0, 0f);
            using (GraphicsPath p = GlassUi.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f), radius))
            using (Pen pen = new Pen(Color.FromArgb(135, 255, 255, 255), 1f))
                g.DrawPath(pen, p);
        }

        private void DrawSpinner(Graphics g, float cx, float cy, float radius, Color color)
        {
            float start = (_animClock * 290f) % 360f;
            using (Pen p = new Pen(Color.FromArgb(230, color), 2.4f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawArc(p, cx - radius, cy - radius, radius * 2f, radius * 2f, start, 108f);
            }
        }

        // ───────────────────────── 绘制入口 ─────────────────────────

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            _hits.Clear();
            _hitOrder.Clear();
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

            DrawTitleBar(g);
            DrawLeftPanel(g);
            DrawContentPanel(g);
            DrawFooter(g);
        }

        private void DrawTitleBar(Graphics g)
        {
            RectangleF iconRect = new RectangleF(24f, 15f, 40f, 40f);
            using (GraphicsPath ip = GlassUi.Round(iconRect, 13.5f))
            using (LinearGradientBrush ib = new LinearGradientBrush(iconRect,
                Color.FromArgb(245, GlassUi.Current.Primary), Color.FromArgb(240, GlassUi.Current.PrimarySecond), 60f))
                g.FillPath(ib, ip);
            using (GraphicsPath ip = GlassUi.Round(new RectangleF(iconRect.X + 0.6f, iconRect.Y + 0.6f, iconRect.Width - 1.2f, iconRect.Height - 1.2f), 12.9f))
            using (Pen hp = new Pen(Color.FromArgb(140, 255, 255, 255), 1.1f))
                g.DrawPath(hp, ip);
            string titleModel = (_state != null && !string.IsNullOrEmpty(_state.Model)) ? _state.Model : "FreeBuds";
            IconPainter.DrawDeviceForName(g, new RectangleF(iconRect.X + 7.5f, iconRect.Y + 7.5f, 25f, 25f),
                DeviceKind.Headset, titleModel, Color.White, 1.9f);

            DrawText(g, "华为 FreeBuds 耳机", _fTitle, Ink, 76f, 11f, 470f, 30f, StringAlignment.Near, StringAlignment.Center, false);
            string sub = "蓝牙 SPP 控制协议 · 降噪 / 音效 / 手势 / 多设备连接";
            if (!_deviceConnected )
            {
                sub = "耳机已断开连接 · 等待重新连接后自动恢复控制";
            }
            else if (_state != null)
            {
                sub = titleModel + " · 蓝牙 SPP" + (_state.Firmware.Length > 0 ? " · 固件 " + _state.Firmware : "");
            }
            else if (_loading) sub = "正在连接耳机…";
            DrawText(g, sub, _fSub, Color.FromArgb(255, 30, 41, 59), 77f, 37f, 640f, 18f, StringAlignment.Near, StringAlignment.Center, true);

            // 右上角：电量胶囊
            RectangleF pctRect = new RectangleF(744f, 18f, 110f, 32f);
            DrawGlassTile(g, pctRect, 16f, 130f, 92f);
            string pctText = "--";
            Color pctColor = Muted;
            if (!_deviceConnected ) { pctText = "已断开"; pctColor = Red; }
            else if (_state != null && _state.HasBattery)
            {
                int pct = _state.RepresentativePercent();
                bool charging = _state.AnyCharging;
                pctText = pct + "%" + (charging ? (pct >= 100 ? " ✓" : " ⚡") : "");
                pctColor = charging ? (pct >= 100 ? Green : Blue) : (pct <= 15 ? Red : Green);
            }
            else if (_loading) { pctText = "读取中"; pctColor = Accent; }
            using (SolidBrush db = new SolidBrush(pctColor))
                g.FillEllipse(db, pctRect.X + 12f, pctRect.Y + 12.5f, 7f, 7f);
            DrawText(g, pctText, _fSmallB, pctColor, pctRect.X + 24f, pctRect.Y, pctRect.Width - 30f, pctRect.Height, StringAlignment.Near, StringAlignment.Center, false);

            bool busy = _loading || _applying;
            RectangleF reloadRect = new RectangleF(860f, 18f, 78f, 32f);
            Reg("reload", reloadRect);
            GlassUi.DrawGlassButton(g, reloadRect, _loading ? "读取中" : "重新读取", _fSmallB,
                _hoverKey == "reload", _pressedKey == "reload", false, false, !busy && (_state != null || (!_deviceConnected )));
            // v18.38.4：放大关闭按钮与 × 符号（42×42，矢量 14.8px）
            RectangleF closeRect = new RectangleF(946f, 12f, 42f, 42f);
            Reg("close", closeRect);
            DrawIconButton(g, closeRect, "×", _hoverKey == "close", true, true);
        }

        // ───────────────────────── 左侧导航与设备信息 ─────────────────────────

        private void DrawLeftPanel(Graphics g)
        {
            RectangleF panel = new RectangleF(24f, 132f, 190f, 470f);
            GlassUi.DrawGlassPanel(g, panel, 22f, 186, 146, Color.White, true, 65, 8f);

            string[] tabs = new string[] { "降噪", "音效", "手势", "连接", "查找" };
            string[] glyphs = new string[] { "◉", "♪", "☰", "⇄", "◎" };
            for (int i = 0; i < tabs.Length; i++)
            {
                RectangleF r = new RectangleF(38f, 146f + i * 38f, 162f, 33f);
                bool active = _activeTab == i;
                bool hover = _hoverKey == "tab:" + i;
                Reg("tab:" + i, r);
                using (GraphicsPath p = GlassUi.Round(r, 13f))
                {
                    if (active)
                    {
                        using (LinearGradientBrush lb = new LinearGradientBrush(r,
                            Color.FromArgb(242, Accent), Color.FromArgb(238, AccentDeep), 90f))
                            g.FillPath(lb, p);
                    }
                    else
                    {
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(hover ? 150 : 0, 255, 255, 255)))
                            g.FillPath(b, p);
                    }
                }
                Color fg = active ? Color.White : SoftInk;
                DrawText(g, glyphs[i], _fSmallB, active ? Color.White : Accent, r.X + 14f, r.Y, 20f, r.Height, StringAlignment.Center, StringAlignment.Center, false);
                DrawText(g, tabs[i], _fTab, fg, r.X + 42f, r.Y, 100f, r.Height, StringAlignment.Near, StringAlignment.Center, false);
            }

            using (Pen lp = new Pen(Color.FromArgb(120, 255, 255, 255), 1f))
                g.DrawLine(lp, 40f, 336f, 198f, 336f);

            DrawText(g, "设备信息", _fH3, Ink, 40f, 338f, 150f, 22f, StringAlignment.Near, StringAlignment.Center, false);

            string model = "—", conn = "—", fw = "—", batt = "—", mode = "—";
            Color battColor = SoftInk;
            if (_state != null)
            {
                model = string.IsNullOrEmpty(_state.Model) ? "FreeBuds" : _state.Model;
                model = model.Replace("HUAWEI ", "").Replace("华为 ", "");
                conn = _session.IsDemo ? "蓝牙 SPP · 演示" : "蓝牙 SPP";
                fw = string.IsNullOrEmpty(_state.Firmware) ? "—" : _state.Firmware;
                if (fw.StartsWith("HarmonyOS ", StringComparison.OrdinalIgnoreCase)) fw = fw.Substring("HarmonyOS ".Length);
                int fwPar = fw.IndexOf('(');
                if (fwPar > 0) fw = fw.Substring(0, fwPar);
                if (_state.HasBattery)
                {
                    List<string> ps = new List<string>();
                    if (_state.Left >= 0) ps.Add("L" + _state.Left + "%");
                    if (_state.Right >= 0) ps.Add("R" + _state.Right + "%");
                    if (_state.Case >= 0) ps.Add("盒" + _state.Case + "%");
                    batt = string.Concat(ps.ToArray());
                    int pct = _state.RepresentativePercent();
                    if (_state.AnyCharging) battColor = pct >= 100 ? Green : Blue;
                    else battColor = pct <= 15 ? Red : Green;
                }
                mode = _state.AncLabel();
            }
            else if (_loading) { conn = "读取中…"; }
            if (!_deviceConnected )
            {
                conn = "已断开 · 等待重连";
                batt = "—";
                battColor = Muted;
            }
            DrawInfoRow(g, 364f, "型号", model, Ink, false);
            DrawInfoRow(g, 392f, "连接", conn, (_deviceConnected || _session.IsDemo) ? Ink : Amber, false);
            DrawInfoRow(g, 420f, "固件", fw, Ink, false);
            DrawInfoRow(g, 448f, "电量", batt, battColor, true);
            DrawInfoRow(g, 476f, "噪声", mode, Ink, false);

            DrawWrapped(g, "点击选项会立即写入耳机并自动回读确认；设备断开时页面会暂停控制，重新连接后自动恢复。",
                _fTiny, Color.FromArgb(255, 71, 85, 105), new RectangleF(40f, 508f, 158f, 84f), StringAlignment.Near);
        }

        private void DrawInfoRow(Graphics g, float y, string label, string value, Color valueColor, bool bold)
        {
            DrawText(g, label, _fTiny, Color.FromArgb(255, 71, 85, 105), 40f, y, 42f, 20f, StringAlignment.Near, StringAlignment.Center, true);
            DrawText(g, value, bold ? _fSmallB : _fBody, valueColor, 86f, y, 120f, 20f, StringAlignment.Near, StringAlignment.Center, true);
        }

        // ───────────────────────── 右侧内容面板 ─────────────────────────

        private void DrawContentPanel(Graphics g)
        {
            RectangleF panel = new RectangleF(226f, 132f, 750f, 470f);
            GlassUi.DrawGlassPanel(g, panel, 22f, 186, 146, Color.White, true, 65, 8f);
            if (!_deviceConnected )
            {
                DrawDisconnected(g, panel);
                return;
            }
            if (_state == null)
            {
                if (_loadError.Length > 0) DrawLoadError(g, panel);
                else DrawLoading(g, panel, "正在读取耳机状态…", "正在通过蓝牙 SPP 读取电量、降噪、均衡器、查找耳机与多设备连接");
                return;
            }
            if (_activeTab == 0) DrawAncPage(g);
            else if (_activeTab == 1) DrawSoundPage(g);
            else if (_activeTab == 2) DrawGesturePage(g);
            else if (_activeTab == 4) DrawFindPage(g);
            else DrawConnectPage(g);

            if (_loading || _applying)
            {
                RectangleF pill = new RectangleF(820f, 146f, 128f, 30f);
                DrawGlassTile(g, pill, 15f, 150f, 110f);
                DrawSpinner(g, pill.X + 20f, pill.Y + 15f, 7f, Accent);
                DrawText(g, _applying ? "写入中…" : "读取中…", _fSmallB, Accent, pill.X + 36f, pill.Y, 84f, pill.Height, StringAlignment.Near, StringAlignment.Center, false);
            }
        }

        /// <summary>v18.38.4：设备断开时的页面状态：保留当前页，暂停所有写入，重连后自动恢复。</summary>
        private void DrawDisconnected(Graphics g, RectangleF panel)
        {
            float cx = panel.X + panel.Width / 2f, cy = panel.Y + 126f;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(46, 217, 119, 6)))
                g.FillEllipse(b, cx - 27f, cy - 27f, 54f, 54f);
            using (Pen p = new Pen(Amber, 2.4f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawLine(p, cx - 9f, cy - 9f, cx + 9f, cy + 9f);
                g.DrawLine(p, cx + 9f, cy - 9f, cx - 9f, cy + 9f);
            }
            DrawText(g, "华为耳机已断开连接", _fH2, Ink, panel.X + 40f, cy + 42f, panel.Width - 80f, 28f, StringAlignment.Center, StringAlignment.Center, false);
            DrawWrapped(g, "为保护耳机设置，控制已暂停，不会再向耳机发送任何写入指令。\r\n请重新连接华为 FreeBuds，连接成功后会自动回到当前页面并重新读取状态。",
                _fSmall, SoftInk, new RectangleF(panel.X + 96f, cy + 80f, panel.Width - 192f, 54f), StringAlignment.Center);
            RectangleF pill = new RectangleF(cx - 86f, cy + 152f, 172f, 34f);
            DrawGlassTile(g, pill, 17f, 140, 96);
            DrawSpinner(g, pill.X + 26f, pill.Y + 17f, 7f, Amber);
            DrawText(g, "等待耳机重新连接…", _fSmallB, Color.FromArgb(180, 83, 9), pill.X + 42f, pill.Y, 122f, pill.Height, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "也可以点击底部「重新读取」立即检查连接，或直接关闭页面。",
                _fTiny, Muted, panel.X + 60f, cy + 202f, panel.Width - 120f, 20f, StringAlignment.Center, StringAlignment.Center, true);
        }

        private void DrawLoading(Graphics g, RectangleF panel, string title, string sub)
        {
            float cx = panel.X + panel.Width / 2f, cy = panel.Y + 186f;
            DrawSpinner(g, cx, cy, 22f, Accent);
            DrawText(g, title, _fH2, Ink, panel.X + 40f, cy + 38f, panel.Width - 80f, 28f, StringAlignment.Center, StringAlignment.Center, false);
            DrawText(g, sub, _fSmall, Muted, panel.X + 40f, cy + 68f, panel.Width - 80f, 22f, StringAlignment.Center, StringAlignment.Center, true);
        }

        private void DrawLoadError(Graphics g, RectangleF panel)
        {
            float cx = panel.X + panel.Width / 2f, cy = panel.Y + 118f;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(44, 239, 68, 68)))
                g.FillEllipse(b, cx - 24f, cy - 24f, 48f, 48f);
            DrawText(g, "!", _fTitle, Red, cx - 24f, cy - 24f, 48f, 48f, StringAlignment.Center, StringAlignment.Center, false);
            DrawText(g, "无法读取耳机设置", _fH2, Ink, panel.X + 40f, cy + 36f, panel.Width - 80f, 28f, StringAlignment.Center, StringAlignment.Center, false);
            DrawWrapped(g, _loadError, _fSmall, SoftInk, new RectangleF(panel.X + 86f, cy + 72f, panel.Width - 172f, 86f), StringAlignment.Center);
            RectangleF retry = new RectangleF(cx - 62f, cy + 168f, 124f, 38f);
            Reg("retry", retry);
            GlassUi.DrawGlassButton(g, retry, "重试读取", _fButton, _hoverKey == "retry", _pressedKey == "retry", true, false, !_loading);
            DrawWrapped(g, "提示：请确认 ① 华为 FreeBuds 耳机已连接本机蓝牙且未放入充电盒休眠；② 没有其他设备或软件占用耳机的蓝牙连接；③ 若刚连接，请等待几秒后重试。",
                _fTiny, Muted, new RectangleF(panel.X + 82f, cy + 222f, panel.Width - 164f, 54f), StringAlignment.Center);
        }

        // ───────────────────────── 降噪页 ─────────────────────────

        private static string AncTitle(int mode)
        {
            if (mode == 1) return "降噪";
            if (mode == 2) return "透传";
            return "关闭";
        }

        private static string AncDesc(int mode)
        {
            if (mode == 1) return "隔绝环境噪声，支持三档降噪深度";
            if (mode == 2) return "保留外界人声与环境音";
            return "关闭主动降噪，保留自然声音";
        }

        private void DrawAncIcon(Graphics g, RectangleF box, int mode, Color color)
        {
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            float r = Math.Min(box.Width, box.Height) * 0.34f;
            using (Pen p = new Pen(color, 1.9f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawEllipse(p, cx - r, cy - r, r * 2f, r * 2f);
                if (mode == 0)
                {
                    float d = r * 0.72f;
                    g.DrawLine(p, cx - d, cy + d, cx + d, cy - d);
                }
                else if (mode == 1)
                {
                    using (SolidBrush b = new SolidBrush(color))
                        g.FillEllipse(b, cx - r * 0.48f, cy - r * 0.48f, r * 0.96f, r * 0.96f);
                    g.DrawArc(p, cx - r * 1.55f, cy - r * 1.55f, r * 3.1f, r * 3.1f, -34f, 68f);
                    g.DrawArc(p, cx - r * 1.55f, cy - r * 1.55f, r * 3.1f, r * 3.1f, 146f, 68f);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(color))
                        g.FillEllipse(b, cx - r * 0.34f, cy - r * 0.34f, r * 0.68f, r * 0.68f);
                    g.DrawArc(p, cx - r * 1.55f, cy - r * 1.55f, r * 3.1f, r * 3.1f, -32f, 64f);
                    g.DrawArc(p, cx - r * 1.55f, cy - r * 1.55f, r * 3.1f, r * 3.1f, 148f, 64f);
                }
            }
        }

        private void DrawAncOptionCard(Graphics g, RectangleF r, int mode, bool active, bool hover)
        {
            if (active)
            {
                GlassUi.DrawShadow(g, r, 18f, 48, 9f, 6f);
                using (GraphicsPath p = GlassUi.Round(r, 18f))
                using (LinearGradientBrush b = new LinearGradientBrush(r,
                    Color.FromArgb(248, Accent), Color.FromArgb(242, AccentDeep), 90f))
                    g.FillPath(b, p);
                using (GraphicsPath p = GlassUi.Round(new RectangleF(r.X + 0.7f, r.Y + 0.7f, r.Width - 1.4f, r.Height - 1.4f), 17.3f))
                using (Pen pen = new Pen(Color.FromArgb(165, 255, 255, 255), 1.2f))
                    g.DrawPath(pen, p);
            }
            else
            {
                GlassUi.DrawGlassPanel(g, r, 18f, hover ? 172 : 118, hover ? 136 : 80, Color.White, true, 38, 7f);
                using (GraphicsPath p = GlassUi.Round(new RectangleF(r.X + 0.6f, r.Y + 0.6f, r.Width - 1.2f, r.Height - 1.2f), 17.4f))
                using (Pen pen = new Pen(Color.FromArgb(hover ? 170 : 130, 255, 255, 255), 1f))
                    g.DrawPath(pen, p);
            }
            Color fg = active ? Color.White : Ink;
            Color sub = active ? Color.FromArgb(232, 255, 255, 255) : Muted;
            RectangleF ib = new RectangleF(r.X + 14f, r.Y + 14f, 30f, 30f);
            DrawAncIcon(g, ib, mode, active ? Color.White : Accent);
            DrawText(g, AncTitle(mode), _fH3, fg, r.X + 14f, r.Y + 54f, r.Width - 28f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            DrawWrapped(g, AncDesc(mode), _fTiny, sub, new RectangleF(r.X + 14f, r.Y + 78f, r.Width - 28f, 32f), StringAlignment.Near);
            if (active)
            {
                RectangleF tag = new RectangleF(r.Right - 54f, r.Y + 12f, 42f, 19f);
                using (GraphicsPath tp = GlassUi.Round(tag, 9.5f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(58, 255, 255, 255)))
                    g.FillPath(tb, tp);
                DrawText(g, "当前", _fTiny, Color.White, tag.X, tag.Y, tag.Width, tag.Height, StringAlignment.Center, StringAlignment.Center, false);
            }
        }

        private void DrawAncPage(Graphics g)
        {
            float L = 250f, R = 952f;
            DrawText(g, "噪声控制模式", _fH2, Ink, L, 146f, 260f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "点击立即生效 · 自动回读确认", _fSmall, Muted, 520f, 148f, R - 520f, 20f, StringAlignment.Far, StringAlignment.Center, true);

            float cardW = 222f, gap = 17f, top = 176f, cardH = 118f;
            for (int i = 0; i < 3; i++)
            {
                RectangleF r = new RectangleF(L + i * (cardW + gap), top, cardW, cardH);
                Reg("anc:" + i, r);
                DrawAncOptionCard(g, r, i, _state.AncMode == i, _hoverKey == "anc:" + i);
            }

            RectangleF lvPanel = new RectangleF(L, 314f, 700f, 96f);
            GlassUi.DrawGlassPanel(g, lvPanel, 18f, 176, 136, Color.White, true, 32, 6f);
            using (GraphicsPath p = GlassUi.Round(new RectangleF(lvPanel.X + 0.6f, lvPanel.Y + 0.6f, lvPanel.Width - 1.2f, lvPanel.Height - 1.2f), 17.4f))
            using (Pen pen = new Pen(Color.FromArgb(125, 255, 255, 255), 1f))
                g.DrawPath(pen, p);
            bool ancMode = _state.AncMode == 1;
            bool awareMode = _state.AncMode == 2;
            bool lvEnabled = ancMode || awareMode;
            DrawText(g, awareMode ? "透传模式" : "降噪强度", _fH3, lvEnabled ? Ink : Color.FromArgb(190, Muted), L + 20f, 326f, 160f, 22f, StringAlignment.Near, StringAlignment.Center, false);
            string lvHint = awareMode ? "人声增强让交谈更清楚 · 标准透传更自然"
                : (ancMode ? "舒适 / 均衡 / 深度，点击立即写入" : "切换至「降噪」或「透传」后可调整");
            DrawText(g, lvHint, _fTiny, Muted, 470f, 327f, 260f, 20f, StringAlignment.Far, StringAlignment.Center, true);

            int[] codes = awareMode ? new int[] { 1, 2 } : new int[] { 1, 0, 2 };
            string[] names = awareMode ? new string[] { "人声增强", "标准透传" } : new string[] { "舒适", "均衡", "深度" };
            for (int i = 0; i < codes.Length; i++)
            {
                RectangleF cr = new RectangleF(L + 20f + i * 222f, 356f, 208f, 36f);
                Reg("level:" + codes[i], cr);
                DrawChip(g, cr, names[i], lvEnabled && _state.AncCancelLevel == codes[i], _hoverKey == "level:" + codes[i], lvEnabled, 18f);
            }

            RectangleF info = new RectangleF(L, 430f, 700f, 140f);
            DrawGlassTile(g, info, 18f, 108, 72);
            DrawText(g, "关于 FreeBuds 降噪", _fH3, Ink, L + 20f, 444f, 240f, 22f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "• 降噪：舒适 / 均衡 / 深度 三档可调，切换后立即写入耳机。", _fSmall, SoftInk, L + 20f, 474f, 660f, 22f, StringAlignment.Near, StringAlignment.Center, true);
            DrawText(g, "• 透传：人声增强突出交谈人声；标准透传保留更自然的环境声。", _fSmall, SoftInk, L + 20f, 504f, 660f, 22f, StringAlignment.Near, StringAlignment.Center, true);
            DrawText(g, "• 也可以长按耳机柄切换噪声模式，具体循环顺序在「手势」页设置。", _fSmall, SoftInk, L + 20f, 534f, 660f, 22f, StringAlignment.Near, StringAlignment.Center, true);
            DrawText(g, "协议参考 OpenFreebuds（GPLv3）与华为智慧音频官方配置 · 本软件内置 C# 独立实现", _fTiny, Muted, L + 20f, 560f, 660f, 18f, StringAlignment.Near, StringAlignment.Center, true);
        }

        // ───────────────────────── 音效页 ─────────────────────────

        private static string EqTitleOf(List<HuaweiEqPresetInfo> presets, int id)
        {
            if (presets != null)
            {
                for (int i = 0; i < presets.Count; i++)
                    if (presets[i].Id == id) return presets[i].Title;
            }
            return "音效 " + id;
        }

        private void DrawEqCard(Graphics g, RectangleF r, HuaweiEqPresetInfo info, bool active, bool hover)
        {
            if (active)
            {
                GlassUi.DrawShadow(g, r, 18f, 48, 9f, 6f);
                using (GraphicsPath p = GlassUi.Round(r, 18f))
                using (LinearGradientBrush b = new LinearGradientBrush(r,
                    Color.FromArgb(248, Accent), Color.FromArgb(242, AccentDeep), 90f))
                    g.FillPath(b, p);
                using (GraphicsPath p = GlassUi.Round(new RectangleF(r.X + 0.7f, r.Y + 0.7f, r.Width - 1.4f, r.Height - 1.4f), 17.3f))
                using (Pen pen = new Pen(Color.FromArgb(165, 255, 255, 255), 1.2f))
                    g.DrawPath(pen, p);
            }
            else
            {
                GlassUi.DrawGlassPanel(g, r, 18f, hover ? 172 : 118, hover ? 136 : 80, Color.White, true, 38, 7f);
                using (GraphicsPath p = GlassUi.Round(new RectangleF(r.X + 0.6f, r.Y + 0.6f, r.Width - 1.2f, r.Height - 1.2f), 17.4f))
                using (Pen pen = new Pen(Color.FromArgb(hover ? 170 : 130, 255, 255, 255), 1f))
                    g.DrawPath(pen, p);
            }
            Color fg = active ? Color.White : Ink;
            Color sub = active ? Color.FromArgb(232, 255, 255, 255) : Muted;
            RectangleF ib = new RectangleF(r.X + 12f, r.Y + 17f, 26f, 26f);
            using (GraphicsPath ip = GlassUi.Round(ib, 13f))
            using (SolidBrush b = new SolidBrush(active ? Color.FromArgb(58, 255, 255, 255) : Color.FromArgb(210, 255, 255, 255)))
                g.FillPath(b, ip);
            Color ic = active ? Color.White : Accent;
            DrawText(g, "♪", _fSmallB, ic, ib.X, ib.Y, ib.Width, ib.Height, StringAlignment.Center, StringAlignment.Center, false);
            DrawText(g, info.Title, _fH3, fg, r.X + 46f, r.Y + 6f, r.Width - 100f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, info.Desc, _fTiny, sub, r.X + 46f, r.Y + 31f, r.Width - 56f, 20f, StringAlignment.Near, StringAlignment.Center, true);
            if (info.Extended && !active)
            {
                // 扩展预设来自官方 eqextend 配置，标一个小角标便于区分
                DrawText(g, "扩展", _fTiny, AccentDeep, r.Right - 42f, r.Y + 8f, 30f, 16f, StringAlignment.Far, StringAlignment.Center, false);
            }
            if (active)
            {
                RectangleF tag = new RectangleF(r.Right - 54f, r.Y + 8f, 42f, 19f);
                using (GraphicsPath tp = GlassUi.Round(tag, 9.5f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(58, 255, 255, 255)))
                    g.FillPath(tb, tp);
                DrawText(g, "当前", _fTiny, Color.White, tag.X, tag.Y, tag.Width, tag.Height, StringAlignment.Center, StringAlignment.Center, false);
            }
        }

        private void DrawSoundPage(Graphics g)
        {
            float L = 250f, R = 952f, fullW = R - L;
            List<HuaweiEqPresetInfo> presets = HuaweiEqCatalog.BuildList(_state, _state.Model);
            DrawText(g, "均衡器预设", _fH2, Ink, L, 146f, 260f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            string eqHint = _state.EqPreset >= 0
                ? "当前：" + EqTitleOf(presets, _state.EqPreset) + " · 点击立即写入并回读"
                : "点击立即写入耳机并自动回读";
            DrawText(g, eqHint, _fSmall, Muted, 520f, 148f, R - 520f, 20f, StringAlignment.Far, StringAlignment.Center, true);

            float cardW = 222f, gap = 17f, top = 170f, cardH = 62f, rowGap = 8f;
            for (int i = 0; i < presets.Count && i < 6; i++)
            {
                int row = i / 3, col = i % 3;
                RectangleF r = new RectangleF(L + col * (cardW + gap), top + row * (cardH + rowGap), cardW, cardH);
                string key = "eq:" + presets[i].Id;
                Reg(key, r);
                DrawEqCard(g, r, presets[i], _state.EqPreset == presets[i].Id, _hoverKey == key);
            }

            // ── 音质偏好（左）+ 游戏低延迟（右）──
            bool qEnabled = _state.QualityPref >= 0;
            DrawText(g, "音质偏好", _fBodyB, Ink, L, 306f, 120f, 22f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, qEnabled ? "切换后立即写入并回读" : "当前耳机未返回音质偏好设置", _fTiny, Muted, L + 120f, 307f, 336f, 20f, StringAlignment.Far, StringAlignment.Center, true);
            RectangleF q0 = new RectangleF(L, 332f, 220f, 32f);
            RectangleF q1 = new RectangleF(L + 232f, 332f, 224f, 32f);
            Reg("quality:0", q0);
            Reg("quality:1", q1);
            DrawChip(g, q0, "连接优先 · 更稳定", qEnabled && _state.QualityPref == 0, _hoverKey == "quality:0", qEnabled, 16f);
            DrawChip(g, q1, "音质优先 · 高码率", qEnabled && _state.QualityPref == 1, _hoverKey == "quality:1", qEnabled, 16f);

            bool llSupported = _state.LowLatencySupported;
            RectangleF llCard = new RectangleF(724f, 304f, 228f, 64f);
            GlassUi.DrawGlassPanel(g, llCard, 16f, 120, 82, Color.White, false, 0, 0f);
            using (GraphicsPath p = GlassUi.Round(new RectangleF(llCard.X + 0.6f, llCard.Y + 0.6f, llCard.Width - 1.2f, llCard.Height - 1.2f), 15.4f))
            using (Pen pen = new Pen(Color.FromArgb(125, 255, 255, 255), 1f))
                g.DrawPath(pen, p);
            DrawText(g, "游戏低延迟", _fBodyB, llSupported ? Ink : Color.FromArgb(170, Muted), llCard.X + 14f, llCard.Y + 6f, 130f, 22f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, llSupported ? "降低延迟，适合手游 / 观影" : "当前耳机未返回该设置", _fTiny, Muted, llCard.X + 14f, llCard.Y + 28f, llCard.Width - 28f, 28f, StringAlignment.Near, StringAlignment.Center, true);
            RectangleF llSw = new RectangleF(llCard.Right - 14f - 40f, llCard.Y + 10f, 40f, 22f);
            if (llSupported) Reg("lowlatency", llCard);
            DrawSwitch(g, llSw, llSupported && _state.LowLatency, _hoverKey == "lowlatency", llSupported);

            // ── 语音提示语言（0C02 读 / 0C01 写）──
            DrawText(g, "语音提示语言", _fBodyB, Ink, L, 382f, 140f, 22f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, _state.VoiceLangSupported ? "设备不上报当前项 · 高亮为最近发送，以提示音为准" : "当前耳机未返回语音提示语言设置", _fTiny, Muted, L + 140f, 383f, fullW - 140f, 20f, StringAlignment.Far, StringAlignment.Center, true);
            if (_state.VoiceLangSupported && _state.VoiceLangOptions != null && _state.VoiceLangOptions.Count > 0)
            {
                int n = Math.Min(4, _state.VoiceLangOptions.Count);
                float cgap = 10f;
                float chipW = Math.Min(180f, (fullW - (n - 1) * cgap) / n);
                for (int i = 0; i < n; i++)
                {
                    string code = _state.VoiceLangOptions[i];
                    RectangleF cr = new RectangleF(L + i * (chipW + cgap), 406f, chipW, 30f);
                    string key = "lang:" + code;
                    Reg(key, cr);
                    bool cur = string.Equals(_state.VoiceLangCurrent, code, StringComparison.OrdinalIgnoreCase);
                    DrawChip(g, cr, VoiceLangTitle(code), cur, _hoverKey == key, true, 15f);
                }
            }

            // ── 空间音频（2BB4 feature 0x18）──
            if (!_state.SpatialSupported)
            {
                RectangleF sp = new RectangleF(L, 446f, fullW, 78f);
                GlassUi.DrawGlassPanel(g, sp, 16f, 118, 80, Color.White, false, 0, 0f);
                using (GraphicsPath p = GlassUi.Round(new RectangleF(sp.X + 0.6f, sp.Y + 0.6f, sp.Width - 1.2f, sp.Height - 1.2f), 15.4f))
                using (Pen pen = new Pen(Color.FromArgb(125, 255, 255, 255), 1f))
                    g.DrawPath(pen, p);
                DrawText(g, "空间音频", _fBodyB, Ink, sp.X + 16f, sp.Y + 6f, 90f, 22f, StringAlignment.Near, StringAlignment.Center, false);
                RectangleF tag = new RectangleF(sp.X + 102f, sp.Y + 8f, 112f, 19f);
                using (GraphicsPath tp = GlassUi.Round(tag, 9.5f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(40, 217, 119, 6)))
                    g.FillPath(tb, tp);
                DrawText(g, "需搭配华为手机", _fTiny, Color.FromArgb(180, 83, 9), tag.X, tag.Y, tag.Width, tag.Height, StringAlignment.Center, StringAlignment.Center, false);
                DrawWrapped(g, "FreeBuds Pro 2 的空间音频由华为手机 / 平板系统（HarmonyOS 音频服务）渲染，仅搭配指定华为设备时可用；Windows 下耳机 SPP 不提供该开关（2BB4 实测无响应），因此这里不显示无效开关。",
                    _fTiny, SoftInk, new RectangleF(sp.X + 16f, sp.Y + 32f, sp.Width - 32f, 42f), StringAlignment.Near);

                RectangleF info = new RectangleF(L, 534f, fullW, 64f);
                DrawGlassTile(g, info, 16f, 100, 68);
                DrawText(g, "说明", _fSmallB, Ink, info.X + 16f, info.Y + 4f, 120f, 18f, StringAlignment.Near, StringAlignment.Center, false);
                DrawText(g, "• 均衡器、音质偏好、游戏低延迟、语音提示语言均直接写入耳机并自动回读确认。", _fTiny, SoftInk, info.X + 16f, info.Y + 22f, info.Width - 32f, 18f, StringAlignment.Near, StringAlignment.Center, true);
                DrawText(g, "• 「查找耳机」在左侧独立页面；古典交响 / Hi-Fi 现场 来自官方扩展 EQ 配置。", _fTiny, SoftInk, info.X + 16f, info.Y + 40f, info.Width - 32f, 18f, StringAlignment.Near, StringAlignment.Center, true);
                return;
            }

            RectangleF sp2 = new RectangleF(L, 446f, fullW, 146f);
            GlassUi.DrawGlassPanel(g, sp2, 16f, 118, 80, Color.White, false, 0, 0f);
            using (GraphicsPath p2 = GlassUi.Round(new RectangleF(sp2.X + 0.6f, sp2.Y + 0.6f, sp2.Width - 1.2f, sp2.Height - 1.2f), 15.4f))
            using (Pen pen2 = new Pen(Color.FromArgb(125, 255, 255, 255), 1f))
                g.DrawPath(pen2, p2);
            DrawText(g, "空间音频", _fH3, Ink, sp2.X + 16f, sp2.Y + 6f, 110f, 22f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "已检测到耳机能力 · 点击立即写入并回读确认", _fTiny, Muted, sp2.X + 128f, sp2.Y + 8f, sp2.Width - 144f, 20f, StringAlignment.Far, StringAlignment.Center, true);

            DrawText(g, "音频模式", _fBodyB, SoftInk, sp2.X + 16f, sp2.Y + 36f, 104f, 28f, StringAlignment.Near, StringAlignment.Center, false);
            int[] modeCodes = new int[] { 0, 2, 1 };
            string[] modeNames = new string[] { "关闭", "固定", "头部跟踪" };
            float chipsX = sp2.X + 122f;
            float areaW = sp2.Right - 16f - chipsX;
            float modeW = (areaW - 16f) / 3f;
            for (int i = 0; i < 3; i++)
            {
                RectangleF cr = new RectangleF(chipsX + i * (modeW + 8f), sp2.Y + 36f, modeW, 28f);
                Reg("spatial:mode:" + modeCodes[i], cr);
                DrawChip(g, cr, modeNames[i], _state.SpatialMode == modeCodes[i], _hoverKey == "spatial:mode:" + modeCodes[i], true, 14f);
            }

            DrawText(g, "音效场景", _fBodyB, SoftInk, sp2.X + 16f, sp2.Y + 72f, 104f, 28f, StringAlignment.Near, StringAlignment.Center, false);
            string[] effectNames = new string[] { "默认", "剧场", "影院", "音乐厅" };
            float effW = (areaW - 24f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                RectangleF cr = new RectangleF(chipsX + i * (effW + 8f), sp2.Y + 72f, effW, 28f);
                Reg("spatial:effect:" + i, cr);
                DrawChip(g, cr, effectNames[i], _state.SpatialEffect == i, _hoverKey == "spatial:effect:" + i, true, 14f);
            }

            DrawText(g, "「固定」声场固定在正前方；「头部跟踪」随头部转动保持声源方向。", _fTiny, SoftInk, sp2.X + 16f, sp2.Y + 104f, sp2.Width - 32f, 18f, StringAlignment.Near, StringAlignment.Center, true);
            DrawText(g, "切换会立即下发到耳机并回读确认；写入失败会如实提示，不会显示假状态。", _fTiny, Muted, sp2.X + 16f, sp2.Y + 122f, sp2.Width - 32f, 18f, StringAlignment.Near, StringAlignment.Center, true);
        }

        // ───────────────────────── 手势页 ─────────────────────────

        private static int DefaultTapAction(int type, int scene)
        {
            if (type == 0 && scene == 1) return 0;
            if (type == 1 && scene == 1) return 1;
            if (type == 0 && scene == 2) return 2;
            if (type == 1 && scene == 2) return 4;
            return 3;
        }

        private void DrawTapRow(Graphics g, float x, float y, string rowLabel, int type, int scene, int cur)
        {
            DrawText(g, rowLabel, _fSmallB, SoftInk, x, y, 44f, 28f, StringAlignment.Near, StringAlignment.Center, false);
            int a0 = DefaultTapAction(type, scene);
            string n0 = TapActionTitle(a0);
            RectangleF c0 = new RectangleF(x + 50f, y, 132f, 28f);
            RectangleF c1 = new RectangleF(x + 188f, y, 96f, 28f);
            string k0 = "tap:" + type + ":" + scene + ":" + a0;
            string k1 = "tap:" + type + ":" + scene + ":-1";
            Reg(k0, c0);
            Reg(k1, c1);
            DrawChip(g, c0, n0, cur == a0, _hoverKey == k0, true, 14f);
            DrawChip(g, c1, "无操作", cur == -1, _hoverKey == k1, true, 14f);
        }

        private void DrawGesturePage(Graphics g)
        {
            float L = 250f, R = 952f;
            float fullW = R - L;

            DrawText(g, "耳机手势", _fH2, Ink, L, 146f, 200f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "点按 / 长按 / 滑动 · 点击立即写入并自动回读", _fSmall, Muted, 480f, 148f, R - 480f, 20f, StringAlignment.Far, StringAlignment.Center, true);

            // ── 长按左 / 右耳（两张半宽卡片，节省纵向空间）──
            for (int ear = 0; ear < 2; ear++)
            {
                bool right = ear == 1;
                int cur = right ? _state.LongTapRight : _state.LongTapLeft;
                RectangleF card = new RectangleF(L + ear * 360f, 168f, 342f, 64f);
                GlassUi.DrawGlassPanel(g, card, 16f, 120, 82, Color.White, false, 0, 0f);
                using (GraphicsPath p = GlassUi.Round(new RectangleF(card.X + 0.6f, card.Y + 0.6f, card.Width - 1.2f, card.Height - 1.2f), 15.4f))
                using (Pen pen = new Pen(Color.FromArgb(125, 255, 255, 255), 1f))
                    g.DrawPath(pen, p);

                DrawText(g, right ? "右耳长按" : "左耳长按", _fBodyB, Ink, card.X + 14f, card.Y + 16f, 118f, 30f, StringAlignment.Near, StringAlignment.Center, false);
                RectangleF cOff = new RectangleF(card.Right - 12f - 112f - 6f - 72f, card.Y + 17f, 72f, 30f);
                RectangleF cAnc = new RectangleF(card.Right - 12f - 112f, card.Y + 17f, 112f, 30f);
                Reg("longtap:" + ear + ":-1", cOff);
                Reg("longtap:" + ear + ":10", cAnc);
                DrawChip(g, cOff, "关闭", cur == -1, _hoverKey == "longtap:" + ear + ":-1", true, 15f);
                DrawChip(g, cAnc, "切换噪声控制", cur == 10, _hoverKey == "longtap:" + ear + ":10", true, 15f);
            }

            // ── 点按耳机柄（2B93 读 / 2B92 写，官方五项）──
            RectangleF tapCard = new RectangleF(L, 240f, fullW, 190f);
            GlassUi.DrawGlassPanel(g, tapCard, 16f, 120, 82, Color.White, false, 0, 0f);
            using (GraphicsPath p = GlassUi.Round(new RectangleF(tapCard.X + 0.6f, tapCard.Y + 0.6f, tapCard.Width - 1.2f, tapCard.Height - 1.2f), 15.4f))
            using (Pen pen = new Pen(Color.FromArgb(125, 255, 255, 255), 1f))
                g.DrawPath(pen, p);
            DrawText(g, "点按耳机柄", _fH3, Ink, tapCard.X + 16f, tapCard.Y + 8f, 130f, 22f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, _state.TapSupported ? "官方默认：音乐 单击播放 / 双击下一首 / 三击上一首" : "当前耳机未返回点按手势设置",
                _fTiny, Muted, tapCard.X + 150f, tapCard.Y + 9f, tapCard.Width - 166f, 20f, StringAlignment.Far, StringAlignment.Center, true);

            if (!_state.TapSupported)
            {
                DrawText(g, "耳机 SPP 未返回 2B93 点按手势状态，这里不显示不可用的选项。",
                    _fSmall, SoftInk, tapCard.X + 16f, tapCard.Y + 86f, tapCard.Width - 32f, 24f, StringAlignment.Center, StringAlignment.Center, true);
            }
            else
            {
                using (Pen div = new Pen(Color.FromArgb(55, 100, 116, 139), 1f))
                    g.DrawLine(div, tapCard.X + 350f, tapCard.Y + 42f, tapCard.X + 350f, tapCard.Y + 162f);

                float lx = tapCard.X + 16f, rx = tapCard.X + 366f;
                DrawText(g, "通话中", _fBodyB, Ink, lx, tapCard.Y + 36f, 120f, 22f, StringAlignment.Near, StringAlignment.Center, false);
                DrawTapRow(g, lx, tapCard.Y + 66f, "单击", 0, 1, _state.TapCallSingle);
                DrawTapRow(g, lx, tapCard.Y + 102f, "双击", 1, 1, _state.TapCallDouble);
                DrawText(g, "来电时单击接听或挂断，双击拒接来电", _fTiny, Muted, lx, tapCard.Y + 142f, 322f, 20f, StringAlignment.Near, StringAlignment.Center, true);

                DrawText(g, "听音乐", _fBodyB, Ink, rx, tapCard.Y + 36f, 120f, 22f, StringAlignment.Near, StringAlignment.Center, false);
                DrawTapRow(g, rx, tapCard.Y + 66f, "单击", 0, 2, _state.TapMusicSingle);
                DrawTapRow(g, rx, tapCard.Y + 102f, "双击", 1, 2, _state.TapMusicDouble);
                DrawTapRow(g, rx, tapCard.Y + 138f, "三击", 2, 2, _state.TapMusicTriple);
                DrawText(g, "音乐单击 / 双击 / 三击可分别设置，写入后自动回读", _fTiny, Muted, rx, tapCard.Y + 168f, 322f, 16f, StringAlignment.Near, StringAlignment.Center, true);
            }

            // ── 长按切换的噪声循环顺序 ──
            RectangleF cycCard = new RectangleF(L, 438f, fullW, 72f);
            GlassUi.DrawGlassPanel(g, cycCard, 16f, 120, 82, Color.White, false, 0, 0f);
            using (GraphicsPath p = GlassUi.Round(new RectangleF(cycCard.X + 0.6f, cycCard.Y + 0.6f, cycCard.Width - 1.2f, cycCard.Height - 1.2f), 15.4f))
            using (Pen pen = new Pen(Color.FromArgb(125, 255, 255, 255), 1f))
                g.DrawPath(pen, p);

            for (int ear = 0; ear < 2; ear++)
            {
                bool right = ear == 1;
                int cur = right ? _state.NoiseCycleRight : _state.NoiseCycleLeft;
                float rowY = cycCard.Y + 8f + ear * 30f;
                DrawText(g, right ? "右耳循环" : "左耳循环", _fSmallB, SoftInk, cycCard.X + 14f, rowY, 68f, 26f, StringAlignment.Near, StringAlignment.Center, false);
                float chipStart = cycCard.X + 86f;
                float cgap = 6f;
                float chipW = (cycCard.Right - 14f - chipStart - cgap * 3f) / 4f;
                for (int opt = 1; opt <= 4; opt++)
                {
                    RectangleF cr = new RectangleF(chipStart + (opt - 1) * (chipW + cgap), rowY, chipW, 26f);
                    Reg("noisecycle:" + ear + ":" + opt, cr);
                    DrawChip(g, cr, NoiseCycleLabel(opt), cur == opt, _hoverKey == "noisecycle:" + ear + ":" + opt, true, 13f);
                }
            }

            // ── 摘下自动暂停（左）+ 上下滑动（右）──
            RectangleF autoCard = new RectangleF(L, 518f, 342f, 74f);
            GlassUi.DrawGlassPanel(g, autoCard, 16f, 120, 82, Color.White, false, 0, 0f);
            using (GraphicsPath p = GlassUi.Round(new RectangleF(autoCard.X + 0.6f, autoCard.Y + 0.6f, autoCard.Width - 1.2f, autoCard.Height - 1.2f), 15.4f))
            using (Pen pen = new Pen(Color.FromArgb(125, 255, 255, 255), 1f))
                g.DrawPath(pen, p);
            RectangleF sw = new RectangleF(autoCard.Right - 14f - 40f, autoCard.Y + 11f, 40f, 22f);
            Reg("autopause", sw);
            DrawText(g, "摘下自动暂停", _fBodyB, Ink, autoCard.X + 14f, autoCard.Y + 7f, 200f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            DrawSwitch(g, sw, _state.AutoPause, _hoverKey == "autopause");
            DrawWrapped(g, "取下任意一只耳机时自动暂停，重新佩戴后恢复播放。", _fTiny, Muted,
                new RectangleF(autoCard.X + 14f, autoCard.Y + 36f, autoCard.Width - 28f, 32f), StringAlignment.Near);

            RectangleF swipeCard = new RectangleF(L + 360f, 518f, 342f, 74f);
            GlassUi.DrawGlassPanel(g, swipeCard, 16f, 120, 82, Color.White, false, 0, 0f);
            using (GraphicsPath p = GlassUi.Round(new RectangleF(swipeCard.X + 0.6f, swipeCard.Y + 0.6f, swipeCard.Width - 1.2f, swipeCard.Height - 1.2f), 15.4f))
            using (Pen pen = new Pen(Color.FromArgb(125, 255, 255, 255), 1f))
                g.DrawPath(pen, p);
            DrawText(g, "上下滑动", _fBodyB, Ink, swipeCard.X + 14f, swipeCard.Y + 7f, 96f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "在耳机柄上滑动", _fTiny, Muted, swipeCard.X + 108f, swipeCard.Y + 8f, swipeCard.Width - 122f, 22f, StringAlignment.Far, StringAlignment.Center, true);
            RectangleF sOff = new RectangleF(swipeCard.X + 14f, swipeCard.Y + 36f, 96f, 28f);
            RectangleF sVol = new RectangleF(swipeCard.X + 14f + 96f + 8f, swipeCard.Y + 36f, 118f, 28f);
            Reg("swipe:-1", sOff);
            Reg("swipe:0", sVol);
            DrawChip(g, sOff, "关闭", _state.SwipeGesture == -1, _hoverKey == "swipe:-1", true, 14f);
            DrawChip(g, sVol, "音量调节", _state.SwipeGesture == 0, _hoverKey == "swipe:0", true, 14f);
        }

        // ───────────────────────── 查找耳机页（v18.39.0） ─────────────────────────

        private void DrawFindPage(Graphics g)
        {
            float L = 250f, R = 952f, fullW = R - L;
            DrawText(g, "查找耳机", _fH2, Ink, L, 146f, 260f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "让耳机发出提示音 · 点击后自动回读确认", _fSmall, Muted, 480f, 148f, R - 480f, 20f, StringAlignment.Far, StringAlignment.Center, true);

            if (!_state.FindSupported)
            {
                RectangleF card = new RectangleF(L, 176f, fullW, 136f);
                DrawGlassTile(g, card, 18f, 120, 82);
                DrawText(g, "当前耳机未返回本地查找能力", _fH3, Ink, card.X + 18f, card.Y + 14f, card.Width - 36f, 26f, StringAlignment.Near, StringAlignment.Center, false);
                DrawWrapped(g, "掌外使用官方 FindMyDevice 本地响铃协议（2B5E 能力查询 / 2B5D 响铃控制）。耳机没有返回 2B5E 能力时，通常表示该型号或固件不支持本地响铃。",
                    _fSmall, SoftInk, new RectangleF(card.X + 18f, card.Y + 52f, card.Width - 36f, 60f), StringAlignment.Near);

                RectangleF info = new RectangleF(L, 328f, fullW, 100f);
                DrawGlassTile(g, info, 16f, 100, 68);
                DrawText(g, "说明", _fSmallB, Ink, info.X + 16f, info.Y + 8f, 120f, 20f, StringAlignment.Near, StringAlignment.Center, false);
                DrawText(g, "• 本地响铃需要耳机与电脑保持蓝牙连接，且耳机不在充电盒内。", _fTiny, SoftInk, info.X + 16f, info.Y + 36f, info.Width - 32f, 20f, StringAlignment.Near, StringAlignment.Center, true);
                DrawText(g, "• 手机上的「查找耳机」还可能包含华为账号的离线查找，属于华为生态服务，Windows 无法接入。", _fTiny, SoftInk, info.X + 16f, info.Y + 60f, info.Width - 32f, 20f, StringAlignment.Near, StringAlignment.Center, true);
                return;
            }

            bool left = _state.FindLeftRinging, right = _state.FindRightRinging, any = left || right;

            // ── 主卡片：响铃状态 + 左/右/双耳按钮 ──
            RectangleF hero = new RectangleF(L, 172f, fullW, 216f);
            DrawGlassTile(g, hero, 18f, 126, 86);

            float cx = hero.X + 82f, cy = hero.Y + 88f;
            // 中心发声图标：双耳响铃时使用主题色圆盘 + 动态脉冲
            if (any)
            {
                GlassUi.DrawShadow(g, new RectangleF(cx - 46f, cy - 46f, 92f, 92f), 20f, 56, 10f, 7f);
                using (GraphicsPath gp = GlassUi.Round(new RectangleF(cx - 46f, cy - 46f, 92f, 92f), 46f))
                using (LinearGradientBrush gb = new LinearGradientBrush(new PointF(cx - 46f, cy - 46f), new PointF(cx + 46f, cy + 46f),
                    Color.FromArgb(248, Accent), Color.FromArgb(244, AccentDeep)))
                    g.FillPath(gb, gp);
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(cx - 45.3f, cy - 45.3f, 90.6f, 90.6f), 45.3f))
                using (Pen hpen = new Pen(Color.FromArgb(170, 255, 255, 255), 1.2f))
                    g.DrawPath(hpen, hp);

                float pulse = (_animClock * 0.85f) % 1f;
                float pr = 50f + pulse * 28f;
                using (Pen ring = new Pen(Color.FromArgb((int)(105 * (1f - pulse)), Accent), 2f))
                    g.DrawEllipse(ring, cx - pr, cy - pr, pr * 2f, pr * 2f);
            }
            else
            {
                using (GraphicsPath gp = GlassUi.Round(new RectangleF(cx - 46f, cy - 46f, 92f, 92f), 46f))
                using (LinearGradientBrush gb = new LinearGradientBrush(new RectangleF(cx - 46f, cy - 46f, 92f, 92f),
                    Color.FromArgb(188, 255, 255, 255), Color.FromArgb(118, 255, 255, 255), 90f))
                    g.FillPath(gb, gp);
                using (GraphicsPath hp = GlassUi.Round(new RectangleF(cx - 45.3f, cy - 45.3f, 90.6f, 90.6f), 45.3f))
                using (Pen hpen = new Pen(Color.FromArgb(150, 255, 255, 255), 1.2f))
                    g.DrawPath(hpen, hp);
            }

            // 发声波纹（圆心 + 两侧弧线）
            Color wave = any ? Color.White : Accent;
            using (SolidBrush dot = new SolidBrush(Color.FromArgb(any ? 255 : 225, wave)))
                g.FillEllipse(dot, cx - 5f, cy - 5f, 10f, 10f);
            for (int k = 0; k < 3; k++)
            {
                float rr = 19f + k * 10f;
                int alpha = any ? 235 - k * 50 : 175 - k * 45;
                if (alpha < 45) alpha = 45;
                using (Pen wp = new Pen(Color.FromArgb(alpha, wave), 2.4f))
                {
                    wp.StartCap = LineCap.Round;
                    wp.EndCap = LineCap.Round;
                    g.DrawArc(wp, cx - rr, cy - rr, rr * 2f, rr * 2f, -40f, 80f);
                    g.DrawArc(wp, cx - rr, cy - rr, rr * 2f, rr * 2f, 140f, 80f);
                }
            }

            float tx = hero.X + 158f;
            float tw = hero.Right - 16f - tx;
            DrawText(g, any ? "耳机正在响铃" : "查找耳机", _fH2, Ink, tx, hero.Y + 14f, tw, 30f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, any ? "提示音正在播放，请听声辨别位置；找到后点击下方按钮停止。" : "点击下方按钮，让左耳、右耳或双耳播放查找提示音。",
                _fSmall, SoftInk, tx, hero.Y + 46f, tw, 22f, StringAlignment.Near, StringAlignment.Center, true);

            // 左右耳当前响铃状态
            float pillW = (tw - 10f) / 2f;
            for (int ear = 0; ear < 2; ear++)
            {
                bool on = ear == 0 ? left : right;
                RectangleF pr = new RectangleF(tx + ear * (pillW + 10f), hero.Y + 78f, pillW, 36f);
                using (GraphicsPath pp = GlassUi.Round(pr, 14f))
                {
                    if (on)
                    {
                        using (LinearGradientBrush pb = new LinearGradientBrush(pr, Color.FromArgb(56, Accent), Color.FromArgb(36, AccentDeep), 90f))
                            g.FillPath(pb, pp);
                    }
                    else
                    {
                        using (LinearGradientBrush pb = new LinearGradientBrush(pr, Color.FromArgb(146, 255, 255, 255), Color.FromArgb(96, 255, 255, 255), 90f))
                            g.FillPath(pb, pp);
                    }
                }
                using (GraphicsPath pp = GlassUi.Round(new RectangleF(pr.X + 0.6f, pr.Y + 0.6f, pr.Width - 1.2f, pr.Height - 1.2f), 13.4f))
                using (Pen ppen = new Pen(on ? Color.FromArgb(200, Accent) : Color.FromArgb(140, 255, 255, 255), 1f))
                    g.DrawPath(ppen, pp);
                Color dotC = on ? Accent : Color.FromArgb(170, Muted);
                using (SolidBrush db = new SolidBrush(Color.FromArgb(235, dotC)))
                    g.FillEllipse(db, pr.X + 14f, pr.Y + 14f, 8f, 8f);
                DrawText(g, (ear == 0 ? "左耳" : "右耳") + " · " + (on ? "正在响铃" : "未响铃"), on ? _fBodyB : _fBody,
                    on ? AccentDeep : SoftInk, pr.X + 28f, pr.Y, pr.Width - 36f, pr.Height, StringAlignment.Near, StringAlignment.Center, true);
            }

            // 三个操作按钮（会随响铃状态切换为停止）
            float btnY = hero.Y + 132f;
            float btnH = 46f;
            float btnGap = 10f;
            float btnW = (tw - btnGap * 2f) / 3f;
            string[] keys = new string[] { "find:left", "find:right", "find:both" };
            string[] labels = new string[] { left ? "左耳停止" : "左耳响铃", right ? "右耳停止" : "右耳响铃", any ? "全部停止" : "双耳响铃" };
            bool[] primary = new bool[] { left, right, true };
            for (int i = 0; i < 3; i++)
            {
                RectangleF br = new RectangleF(tx + i * (btnW + btnGap), btnY, btnW, btnH);
                Reg(keys[i], br);
                GlassUi.DrawGlassButton(g, br, labels[i], _fButton, _hoverKey == keys[i], _pressedKey == keys[i], primary[i], false, true);
            }
            DrawText(g, "响铃会从耳机外放扬声器发出声音，请勿在佩戴耳机时使用。", _fTiny, Muted, tx, hero.Y + 184f, tw, 20f, StringAlignment.Near, StringAlignment.Center, true);

            // ── 使用说明 ──
            RectangleF info2 = new RectangleF(L, 398f, fullW, 196f);
            DrawGlassTile(g, info2, 18f, 104, 70);
            DrawText(g, "使用说明", _fH3, Ink, info2.X + 18f, info2.Y + 10f, 180f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            string[] tips = new string[]
            {
                "• 与官方「查找耳机」一致：2B5D 下发响铃 / 停止，2B5E 回读左右耳响铃状态并校验。",
                "• 单耳响铃用于确认丢失的是哪一侧；双耳响铃用于整体寻找。耳机在充电盒内或未连接时可能听不到。",
                "• 响铃从耳机扬声器播放，佩戴时请勿开启；找到后请立即点击「停止」。",
                "• 切换到其他标签页或关闭本窗口会自动停止响铃；点击底部「重新读取」可刷新当前响铃状态。"
            };
            for (int i = 0; i < tips.Length; i++)
                DrawText(g, tips[i], _fSmall, SoftInk, info2.X + 18f, info2.Y + 42f + i * 34f, info2.Width - 36f, 24f, StringAlignment.Near, StringAlignment.Center, true);
        }

        // ───────────────────────── 多设备连接页（v18.38.4） ─────────────────────────

        private void DrawConnectPage(Graphics g)
        {
            float L = 250f, R = 952f;
            float fullW = R - L;
            DrawText(g, "多设备连接", _fH2, Ink, L, 146f, 260f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "读取自耳机 SPP · 修改后自动回读", _fSmall, Muted, 480f, 148f, R - 480f, 20f, StringAlignment.Far, StringAlignment.Center, true);

            bool supported = _state.DualEnabled >= 0;
            bool enabled = _state.DualEnabled == 1;

            // 双设备连接总开关
            RectangleF card = new RectangleF(L, 172f, fullW, 58f);
            if (supported) Reg("dual:toggle", card);
            GlassUi.DrawGlassPanel(g, card, 16f, 120, 82, Color.White, false, 0, 0f);
            using (GraphicsPath p = GlassUi.Round(new RectangleF(card.X + 0.6f, card.Y + 0.6f, card.Width - 1.2f, card.Height - 1.2f), 15.4f))
            using (Pen pen = new Pen(Color.FromArgb(125, 255, 255, 255), 1f))
                g.DrawPath(pen, p);

            DrawText(g, "双设备连接", _fBodyB, supported ? Ink : Color.FromArgb(150, Muted), card.X + 18f, card.Y + 7f, 200f, 22f, StringAlignment.Near, StringAlignment.Center, false);
            string sub = !supported
                ? "当前耳机未返回双设备连接设置"
                : (enabled ? "已开启 · 耳机可同时连接两台设备，并可在下方切换" : "已关闭 · 开启后才能切换和管理连接设备");
            DrawText(g, sub, _fTiny, Muted, card.X + 18f, card.Y + 30f, card.Width - 100f, 18f, StringAlignment.Near, StringAlignment.Center, true);
            RectangleF sw = new RectangleF(card.Right - 18f - 40f, card.Y + 18f, 40f, 22f);
            DrawSwitch(g, sw, supported && enabled, supported && _hoverKey == "dual:toggle", supported);

            if (!supported)
            {
                float cy = 300f;
                DrawText(g, "当前耳机未开放多设备连接", _fH2, Ink, L, cy, fullW, 28f, StringAlignment.Center, StringAlignment.Center, false);
                DrawWrapped(g, "耳机没有返回双设备连接状态（2B2F）。可能是型号 / 固件不支持，或该固件未开放此 SPP 命令；这里不会显示不可用的开关。",
                    _fSmall, SoftInk, new RectangleF(L + 76f, cy + 40f, fullW - 152f, 54f), StringAlignment.Center);
                return;
            }

            int total = _state.DualDevices != null ? _state.DualDevices.Count : 0;
            if (total == 0)
            {
                float cy = 292f;
                DrawText(g, "没有读取到已配对设备", _fH2, Ink, L, cy, fullW, 28f, StringAlignment.Center, StringAlignment.Center, false);
                DrawWrapped(g, "请确认手机或平板已在耳机上完成配对，然后点击底部「重新读取」。若耳机刚完成连接，也可等待几秒后重试。",
                    _fSmall, SoftInk, new RectangleF(L + 76f, cy + 40f, fullW - 152f, 54f), StringAlignment.Center);
                return;
            }

            float rowH = 76f, gap = 8f, top = 240f;
            int maxRows = 4;
            int show = Math.Min(total, maxRows);
            for (int i = 0; i < show; i++)
            {
                HuaweiDualDevice d = _state.DualDevices[i];
                RectangleF row = new RectangleF(L, top + i * (rowH + gap), fullW, rowH);
                GlassUi.DrawGlassPanel(g, row, 16f, 120, 82, Color.White, false, 0, 0f);
                using (GraphicsPath p = GlassUi.Round(new RectangleF(row.X + 0.6f, row.Y + 0.6f, row.Width - 1.2f, row.Height - 1.2f), 15.4f))
                using (Pen pen = new Pen(Color.FromArgb(125, 255, 255, 255), 1f))
                    g.DrawPath(pen, p);

                bool self = IsSelfDevice(d);
                Color nameColor = enabled ? Ink : Color.FromArgb(160, Muted);
                DrawText(g, string.IsNullOrEmpty(d.Name) ? "未知设备" : d.Name, _fBodyB, nameColor, row.X + 16f, row.Y + 8f, 288f, 22f, StringAlignment.Near, StringAlignment.Center, true);
                if (d.Preferred)
                {
                    RectangleF tag = new RectangleF(row.X + 310f, row.Y + 10f, 44f, 19f);
                    using (GraphicsPath tp = GlassUi.Round(tag, 9.5f))
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(235, Accent)))
                        g.FillPath(tb, tp);
                    DrawText(g, "优先", _fTiny, Color.White, tag.X, tag.Y, tag.Width, tag.Height, StringAlignment.Center, StringAlignment.Center, false);
                }
                if (self)
                {
                    RectangleF tag = new RectangleF(row.X + 360f, row.Y + 10f, 44f, 19f);
                    using (GraphicsPath tp = GlassUi.Round(tag, 9.5f))
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(24, 100, 116, 139)))
                        g.FillPath(tb, tp);
                    DrawText(g, "本机", _fTiny, SoftInk, tag.X, tag.Y, tag.Width, tag.Height, StringAlignment.Center, StringAlignment.Center, false);
                }

                Color stColor = d.Connected ? (d.Playing ? Blue : Green) : Muted;
                string stText = d.Connected ? (d.Playing ? "已连接 · 正在播放" : "已连接") : "未连接";
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(230, stColor)))
                    g.FillEllipse(dot, row.X + 17f, row.Y + 42f, 7f, 7f);
                DrawText(g, stText + " · " + d.MacColon, _fTiny, stColor, row.X + 29f, row.Y + 35f, 330f, 20f, StringAlignment.Near, StringAlignment.Center, true);

                string mac = d.Mac;
                float btnY = row.Y + 9f;
                float rx = row.X + 446f;
                RectangleF bConn = new RectangleF(rx, btnY, 68f, 28f);
                RectangleF bPref = new RectangleF(rx + 74f, btnY, 84f, 28f);
                RectangleF bUnpair = new RectangleF(rx + 164f, btnY, 78f, 28f);
                string kConn = "dual:conn:" + mac;
                if (enabled) Reg(kConn, bConn);
                GlassUi.DrawGlassButton(g, bConn, d.Connected ? "断开" : "连接", _fButton,
                    enabled && _hoverKey == kConn, enabled && _pressedKey == kConn, !d.Connected, false, enabled);

                string kPref = "dual:pref:" + mac;
                bool canPref = enabled && !d.Preferred;
                if (canPref) Reg(kPref, bPref);
                GlassUi.DrawGlassButton(g, bPref, d.Preferred ? "优先设备" : "设为首选", _fButton,
                    canPref && _hoverKey == kPref, canPref && _pressedKey == kPref, false, false, canPref);

                if (!self)
                {
                    string kUnpair = "dual:unpair:" + mac;
                    if (enabled) Reg(kUnpair, bUnpair);
                    GlassUi.DrawGlassButton(g, bUnpair, "解除配对", _fButton,
                        enabled && _hoverKey == kUnpair, enabled && _pressedKey == kUnpair, false, true, enabled);
                }

                RectangleF autoSw = new RectangleF(rx + 76f, row.Y + 46f, 36f, 19f);
                string kAuto = "dual:auto:" + mac;
                if (enabled) Reg(kAuto, autoSw);
                DrawText(g, "自动连接", _fTiny, enabled ? SoftInk : Color.FromArgb(150, Muted), rx, row.Y + 43f, 70f, 24f, StringAlignment.Near, StringAlignment.Center, false);
                DrawSwitch(g, autoSw, d.AutoConnect, enabled && _hoverKey == kAuto, enabled);
                DrawText(g, "写入后自动回读", _fTiny, Muted, rx + 126f, row.Y + 43f, 120f, 24f, StringAlignment.Near, StringAlignment.Center, true);
            }

            if (total > maxRows)
            {
                DrawText(g, "还有 " + (total - maxRows) + " 台已配对设备未显示，请先在手机端移除不用的设备后重新读取。",
                    _fTiny, Muted, L, top + maxRows * (rowH + gap) - 4f, fullW, 18f, StringAlignment.Center, StringAlignment.Center, true);
            }
        }

        // ───────────────────────── 底栏 ─────────────────────────

        private void DrawFooter(Graphics g)
        {
            using (Pen lp = new Pen(Color.FromArgb(135, 255, 255, 255), 1f))
                g.DrawLine(lp, 24f, 618f, 976f, 618f);

            Color dotColor = _statusKind == "err" ? Red : (_statusKind == "warn" ? Amber : (_statusKind == "ok" ? GreenBright : Accent));
            if (_loading || _applying) dotColor = Accent;
            using (SolidBrush db = new SolidBrush(Color.FromArgb(235, dotColor)))
                g.FillEllipse(db, 30f, 651f, 9f, 9f);
            if (_loading || _applying)
                DrawSpinner(g, 34.5f, 655.5f, 7f, Accent);
            Color stColor = _statusKind == "err" ? Red : (_statusKind == "warn" ? Amber : SoftInk);
            DrawText(g, _status, _fBody, stColor, 48f, 640f, 652f, 32f, StringAlignment.Near, StringAlignment.Center, true);

            bool canAct = !_loading && !_applying && (_state != null || (!_deviceConnected ));
            RectangleF reload = new RectangleF(716f, 640f, 112f, 40f);
            Reg("reload", reload);
            GlassUi.DrawGlassButton(g, reload, "重新读取", _fButton, _hoverKey == "reload", _pressedKey == "reload", false, false, canAct);

            RectangleF done = new RectangleF(840f, 640f, 136f, 40f);
            Reg("done", done);
            string doneLabel = (!_deviceConnected ) ? "关闭页面" : "完成";
            GlassUi.DrawGlassButton(g, done, doneLabel, _fButton, _hoverKey == "done", _pressedKey == "done", true, false, !_applying && !_loading || (!_deviceConnected ));
            if (_savedFlashUntil > 0)
            {
                using (GraphicsPath p = GlassUi.Round(done, 18f))
                using (Pen pn = new Pen(Color.FromArgb(170, 16, 185, 129), 2f))
                    g.DrawPath(pn, p);
            }
        }
    }
}