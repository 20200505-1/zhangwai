using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// v18.40：小度智能音箱设备设置页。
    /// 依据小度官方 App（com.baidu.duer.superapp v6.1.1）的设备能力与音箱本机 DuerOS-Render（UPnP MediaRenderer）
    /// 实测接口，提供真实可用的音量 / 静音 / 播放 / 暂停 / 停止 / 投放本机音频，并在每次写入后回读音箱真实状态。
    /// 不启动外部引擎、不占用蓝牙、不需要登录百度账号；官方 App 依赖云端的项目会在页内如实标注。
    /// </summary>
    public sealed class XiaoduSpeakerForm : Form
    {
        private const float W = 600f;
        private const float H = 812f;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private readonly string _deviceName;
        private readonly string _deviceKey;
        private readonly XiaoduModelSpec _modelSpec;
        private volatile XiaoduSpeakerClient _client;
        private volatile XiaoduMediaServer _server;
        private bool _closing;
        private bool _shotPreview;
        private bool _busy;
        private bool _pollBusy;
        private bool _draggingVol;
        private bool _draggingWindow;
        private Point _dragOffset;
        private DateTime _lastPollUtc = DateTime.MinValue;

        private int _vol = -1;
        private bool _muted;
        private string _transportState = "";
        private string _currentUri = "";
        private string _duration = "";
        private string _relTime = "";
        private string _castFile = "";
        private string _hostPort = "";

        private string _status = "正在连接小度音箱…";
        private string _statusKind = "info";
        private string _hoverKey = "";
        private string _pressedKey = "";
        private float _animClock;
        private DateTime _swStart = DateTime.UtcNow;
        private double _lastTickMs = -1;
        private Bitmap _wall;
        private readonly System.Windows.Forms.Timer _animTimer;

        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 14.2f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fH2 = new Font("Microsoft YaHei UI", 10.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmallB = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBig = new Font("Segoe UI", 23f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fVal = new Font("Segoe UI", 12.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fPill = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold, GraphicsUnit.Point);

        public XiaoduSpeakerForm(string deviceName, string deviceKey)
        {
            _deviceName = string.IsNullOrEmpty(deviceName) ? "小度智能音箱" : deviceName.Trim();
            _deviceKey = deviceKey ?? "";
            XiaoduModelSpec xSpec = null;
            try
            {
                XiaoduSpeakerInfo xInfo = XiaoduSpeakerDirectory.Get(_deviceKey);
                if (xInfo != null) xSpec = XiaoduCatalog.Match(xInfo);
            }
            catch { }
            if (xSpec == null) xSpec = XiaoduCatalog.MatchText(_deviceName);
            _modelSpec = xSpec;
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
            _animTimer = new System.Windows.Forms.Timer();
            _animTimer.Interval = 50;
            _animTimer.Tick += delegate { OnAnimTick(); };
            _animTimer.Start();
        }

        /// <summary>仅用于 --xiaodushot 截图预览：展示真实可读状态下的页面外观。</summary>
        public void ApplyShotPreview(int volumePercent, bool muted, string state, string uri, string duration, string relTime)
        {
            _shotPreview = true;
            _vol = Math.Max(0, Math.Min(100, volumePercent));
            _muted = muted;
            _transportState = state ?? "PLAYING";
            _currentUri = uri ?? "";
            _duration = duration ?? "0:03:42";
            _relTime = relTime ?? "0:01:08";
            _hostPort = "192.168.3.70:49494";
            _status = "已连接小度智能音箱 · 每次写入均由音箱回读确认";
            _statusKind = "ok";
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
            if (_shotPreview) return;
            ThreadPool.QueueUserWorkItem(delegate { InitializeClient(); });
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _closing = true;
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            XiaoduMediaServer srv = _server;
            if (srv != null)
            {
                try { XiaoduSpeakerClient c = _client; if (c != null) StopPlayback(c, srv, _castFile); } catch { }
                try { srv.Dispose(); } catch { }
                _server = null;
            }
            try { if (_wall != null) { _wall.Dispose(); _wall = null; } } catch { }
            try
            {
                _fTitle.Dispose(); _fSub.Dispose(); _fH2.Dispose(); _fSmall.Dispose(); _fSmallB.Dispose();
                _fBig.Dispose(); _fVal.Dispose(); _fButton.Dispose(); _fPill.Dispose();
            }
            catch { }
            base.OnFormClosed(e);
        }

        private void PostUi(MethodInvoker action)
        {
            if (_closing || IsDisposed) return;
            try
            {
                if (IsHandleCreated) BeginInvoke(action);
            }
            catch { }
        }

        private void SetStatus(string text, string kind)
        {
            _status = text ?? "";
            _statusKind = kind ?? "info";
        }

        // ───────────────────────── 连接与真机回读 ─────────────────────────

        private void InitializeClient()
        {
            try
            {
                XiaoduSpeakerClient c = _client;
                if (c == null) c = XiaoduSpeakerClient.Open(_deviceKey, 1400);
                if (c == null)
                {
                    PostUi(delegate
                    {
                        SetStatus("未发现小度音箱：请确认音箱已通电并与本机在同一局域网", "err");
                        Invalidate();
                    });
                    return;
                }
                _client = c;
                XiaoduSpeakerSnapshot snap = c.ReadSnapshot();
                string hp = c.Info != null ? c.Info.HostPort : "";
                PostUi(delegate
                {
                    _hostPort = hp;
                    ApplySnapshot(snap);
                    if (snap != null && snap.Ok)
                    {
                        SetStatus("已连接" + (_modelSpec != null ? " · " + _modelSpec.ShortLabel : "小度音箱") + " · 音量/播放状态均来自本机回读", "ok");
                        // 首次拿到状态后立刻再拉一次媒体信息，确保时长/进度准确
                        _lastPollUtc = DateTime.MinValue;
                    }
                    else
                    {
                        SetStatus("连接小度音箱失败：" + (snap != null ? snap.Error : "无响应"), "err");
                    }
                    Invalidate();
                });
            }
            catch (Exception ex)
            {
                PostUi(delegate { SetStatus("连接小度音箱异常：" + ex.Message, "err"); Invalidate(); });
            }
        }

        private void ApplySnapshot(XiaoduSpeakerSnapshot snap)
        {
            if (snap == null) return;
            if (!snap.Ok)
            {
                SetStatus("读取音箱状态失败：" + snap.Error, "err");
                return;
            }
            if (!_draggingVol && !_busy && snap.Volume >= 0) _vol = snap.Volume;
            _muted = snap.Muted;
            _transportState = snap.TransportState ?? "";
            _currentUri = snap.CurrentUri ?? "";
            if (_transportState == "STOPPED" || _transportState == "NO_MEDIA_PRESENT")
            {
                _relTime = "";
                _duration = "";
            }
            else
            {
                if (!string.IsNullOrEmpty(snap.Duration)) _duration = snap.Duration;
                if (!string.IsNullOrEmpty(snap.RelTime)) _relTime = snap.RelTime;
            }
            // 这里不释放本机投放服务：投放过程由后台线程与用户「停止投放」/关闭页面管理。
            // 若在读取快照时因为音箱尚未来得及刷新 CurrentURI 就释放端口，会把刚写入的投放请求打断。
            // 音箱被语音或官方 App 切到其他内容时，投放卡片会显示「本机服务待命」，由用户点击停止投放或关闭页面释放。
            MaybeAutoFinishCast();
        }

        private static bool TryParseUpnpTime(string text, out double seconds)
        {
            seconds = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.Trim().Split(':');
            if (parts.Length < 2 || parts.Length > 3) return false;
            double total = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                double v;
                if (!double.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return false;
                if (v < 0) return false;
                total = total * 60.0 + v;
            }
            seconds = total;
            return true;
        }

        /// <summary>
        /// 本机投放快播放到文件结尾前（约 0.6 秒）主动发送 Stop 并释放端口。
        /// 小度 DuerOS-Render 在音频自然播完后会停在 PLAYING 且后续 Stop/Pause 可能不生效，
        /// 提前收尾可以保证音箱回到已停止状态、端口及时释放。
        /// </summary>
        private void MaybeAutoFinishCast()
        {
            if (_closing || _shotPreview || _busy) return;
            XiaoduMediaServer srv = _server;
            if (srv == null || srv.HitCount <= 0) return;
            if (!string.Equals(_transportState, "PLAYING", StringComparison.OrdinalIgnoreCase)) return;
            if (!string.IsNullOrEmpty(_currentUri) && !srv.OwnsUri(_currentUri)) return;
            double rel, dur;
            if (!TryParseUpnpTime(_relTime, out rel) || !TryParseUpnpTime(_duration, out dur)) return;
            if (dur < 1.5 || rel < dur - 0.6) return;
            XiaoduSpeakerClient c = _client;
            if (c == null) return;
            _busy = true;
            SetStatus("投放即将播放完毕，正在停止并释放本机端口…", "info");
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                XiaoduSpeakerOpResult op = StopPlayback(c, srv, _castFile);
                if (srv != null)
                {
                    try { srv.Dispose(); } catch { }
                    if (_server == srv) _server = null;
                }
                XiaoduSpeakerSnapshot snap = null;
                try { snap = c.ReadSnapshot(); } catch { }
                PostUi(delegate
                {
                    _busy = false;
                    if (snap != null && snap.Ok) ApplySnapshot(snap);
                    if (op.Ok)
                        SetStatus("投放已播放完毕 · 已停止并释放本机端口（回读：" + XiaoduSpeakerClient.XiaoduSpeakerStateLabel(op.ActualState) + "）", "ok");
                    else
                        SetStatus("播放完毕，但自动停止失败：" + op.Error, "err");
                    Invalidate();
                });
            });
        }

        private void OnAnimTick()
        {
            double ms = (DateTime.UtcNow - _swStart).TotalMilliseconds;
            if (_lastTickMs >= 0) _animClock += (float)((ms - _lastTickMs) / 1000.0);
            _lastTickMs = ms;
            if (!_shotPreview && !_closing && (DateTime.UtcNow - _lastPollUtc).TotalMilliseconds >= (_server != null ? 450 : 1000))
            {
                _lastPollUtc = DateTime.UtcNow;
                StartPoll();
            }
            Invalidate();
        }

        private void StartPoll()
        {
            if (_pollBusy) return;
            XiaoduSpeakerClient c = _client;
            if (c == null) return;
            _pollBusy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                XiaoduSpeakerSnapshot snap = null;
                XiaoduSpeakerClient use = c;
                try
                {
                    snap = c.ReadSnapshot();
                    if (snap == null || !snap.Ok)
                    {
                        // 尝试重新读取描述文件或重新 SSDP 发现（音箱重新上电后可能更换端口/IP）
                        XiaoduSpeakerClient fresh = XiaoduSpeakerClient.Open(_deviceKey, 1100);
                        if (fresh != null)
                        {
                            XiaoduSpeakerSnapshot s2 = fresh.ReadSnapshot();
                            if (s2 != null && s2.Ok)
                            {
                                use = fresh;
                                _client = fresh;
                                snap = s2;
                            }
                        }
                    }
                }
                catch { }
                PostUi(delegate
                {
                    _pollBusy = false;
                    XiaoduSpeakerInfo info = use.Info;
                    if (info != null) _hostPort = info.HostPort;
                    if (_client == use || _client == null) ApplySnapshot(snap);
                    Invalidate();
                });
            });
        }

        // ───────────────────────── 控制指令（后台执行 + 回读） ─────────────────────────

        private void CommitVolume(int target)
        {
            if (target < 0) target = 0;
            if (target > 100) target = 100;
            XiaoduSpeakerClient c = _client;
            if (_shotPreview || c == null) { SetStatus("尚未连接小度音箱", "err"); Invalidate(); return; }
            if (_busy) return;
            _busy = true;
            _vol = target;
            SetStatus("正在把音量设置为 " + target + "%…", "info");
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                XiaoduSpeakerOpResult op = c.SetVolume(target);
                XiaoduSpeakerSnapshot snap = null;
                try { snap = c.ReadSnapshot(); } catch { }
                PostUi(delegate
                {
                    _busy = false;
                    if (op.Ok)
                    {
                        _vol = op.ActualVolume;
                        if (snap != null && snap.Ok) ApplySnapshot(snap);
                        SetStatus("音量已设为 " + op.ActualVolume + "%（音箱回读确认）", "ok");
                    }
                    else
                    {
                        if (snap != null && snap.Ok) ApplySnapshot(snap);
                        SetStatus("设置音量失败：" + op.Error, "err");
                    }
                    Invalidate();
                });
            });
        }

        private void CommitMute(bool target)
        {
            XiaoduSpeakerClient c = _client;
            if (_shotPreview || c == null) { SetStatus("尚未连接小度音箱", "err"); Invalidate(); return; }
            if (_busy) return;
            _busy = true;
            _muted = target;
            SetStatus(target ? "正在静音…" : "正在取消静音…", "info");
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                XiaoduSpeakerOpResult op = c.SetMute(target);
                XiaoduSpeakerSnapshot snap = null;
                try { snap = c.ReadSnapshot(); } catch { }
                PostUi(delegate
                {
                    _busy = false;
                    if (op.Ok)
                    {
                        _muted = op.ActualMuted;
                        if (snap != null && snap.Ok) ApplySnapshot(snap);
                        SetStatus(op.Message, "ok");
                    }
                    else
                    {
                        if (snap != null && snap.Ok) ApplySnapshot(snap);
                        SetStatus("切换静音失败：" + op.Error, "err");
                    }
                    Invalidate();
                });
            });
        }

        /// <summary>
        /// 发送 Stop 并确保音箱真正回到 STOPPED。DuerOS-Render 在缓冲完本机音频后会清空 CurrentURI，
        /// 此时直接 Stop 可能被忽略并停在 PLAYING；重新写入一次本机 URI 会立即归位到 STOPPED，再 Stop 收尾。
        /// </summary>
        private static XiaoduSpeakerOpResult StopPlayback(XiaoduSpeakerClient c, XiaoduMediaServer srv, string file)
        {
            XiaoduSpeakerOpResult op = c.Transport("Stop");
            if (op.Ok && (op.ActualState == "STOPPED" || op.ActualState == "NO_MEDIA_PRESENT")) return op;
            if (srv != null && !string.IsNullOrEmpty(srv.Url))
            {
                try
                {
                    c.SetMediaUri(srv.Url, Path.GetFileNameWithoutExtension(string.IsNullOrEmpty(file) ? srv.FileName : file), srv.Mime);
                }
                catch { }
                XiaoduSpeakerOpResult again = c.Transport("Stop");
                if (again.Ok) return again;
            }
            return op;
        }

        private void SendTransport(string action, string label)
        {
            XiaoduSpeakerClient c = _client;
            if (_shotPreview || c == null) { SetStatus("尚未连接小度音箱", "err"); Invalidate(); return; }
            if (_busy) return;
            _busy = true;
            SetStatus("正在发送「" + label + "」…", "info");
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                XiaoduMediaServer srvStop = _server;
                XiaoduSpeakerOpResult op = action == "Stop" ? StopPlayback(c, srvStop, _castFile) : c.Transport(action);
                XiaoduSpeakerSnapshot snap = null;
                try { snap = c.ReadSnapshot(); } catch { }
                if (action == "Stop")
                {
                    if (srvStop != null)
                    {
                        try { srvStop.Dispose(); } catch { }
                        if (_server == srvStop) _server = null;
                    }
                }
                PostUi(delegate
                {
                    _busy = false;
                    if (snap != null && snap.Ok) ApplySnapshot(snap);
                    if (op.Ok)
                        SetStatus("已发送「" + label + "」· 回读状态：" + XiaoduSpeakerClient.XiaoduSpeakerStateLabel(op.ActualState), "ok");
                    else
                        SetStatus("发送「" + label + "」失败：" + op.Error, "err");
                    Invalidate();
                });
            });
        }

        private void StartCast()
        {
            if (_busy) return;
            if (string.IsNullOrEmpty(_castFile) || !File.Exists(_castFile))
            {
                SetStatus("请先点「选择音频…」选择要投放到音箱的本机音频", "err");
                Invalidate();
                return;
            }
            XiaoduSpeakerClient c = _client;
            if (_shotPreview || c == null) { SetStatus("尚未连接小度音箱", "err"); Invalidate(); return; }
            string file = _castFile;
            _busy = true;
            SetStatus("正在把「" + Path.GetFileName(file) + "」投放到小度音箱…", "info");
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = "";
                XiaoduSpeakerSnapshot final = null;
                bool ok = false;
                XiaoduMediaServer srv = null;
                try
                {
                    XiaoduMediaServer old = _server;
                    if (old != null) { try { old.Dispose(); } catch { } _server = null; }

                    string host = "";
                    try { host = new Uri(c.Info.LocationUrl).Host; } catch { }
                    string localIp = XiaoduMediaServer.PickLocalIp(host);
                    if (localIp.Length == 0) err = "未找到与音箱同网段的本机 IPv4 地址";
                    if (err.Length == 0)
                    {
                        srv = new XiaoduMediaServer(file, localIp);
                        string startErr;
                        if (!srv.Start(out startErr)) { err = startErr; srv = null; }
                    }
                    if (srv != null)
                    {
                        _server = srv;
                        XiaoduSpeakerOpResult setRes = c.SetMediaUri(srv.Url, Path.GetFileNameWithoutExtension(file), srv.Mime);
                        if (!setRes.Ok) err = setRes.Error;
                        if (err.Length == 0)
                        {
                            XiaoduSpeakerOpResult playRes = c.Transport("Play");
                            if (!playRes.Ok) err = playRes.Error;
                        }
                        if (err.Length == 0)
                        {
                            string lastState = "";
                            for (int i = 0; i < 12; i++)
                            {
                                Thread.Sleep(280);
                                final = c.ReadSnapshot();
                                if (final != null && final.Ok) lastState = final.TransportState ?? "";
                                if (srv.HitCount > 0 && (lastState == "PLAYING" || lastState == "PAUSED_PLAYBACK" || lastState == "TRANSITIONING")) break;
                                if (lastState == "STOPPED" && srv.HitCount == 0 && i >= 5) break;
                            }
                            if (srv.HitCount == 0)
                            {
                                err = "音箱没有取到本机音频：若 Windows 防火墙弹出提示，请允许掌外访问局域网；也可能是该音频格式不受音箱支持";
                            }
                            else if (final == null || !final.Ok)
                            {
                                err = "音箱已获取音频，但读取播放状态失败";
                            }
                            else if (lastState == "STOPPED" || lastState == "NO_MEDIA_PRESENT")
                            {
                                err = "音箱已获取音频但未保持播放（格式可能不受支持，或文件已播放完毕）";
                            }
                            else ok = true;
                        }
                        if (!ok)
                        {
                            try { StopPlayback(c, srv, file); } catch { }
                            try { srv.Dispose(); } catch { }
                            if (_server == srv) _server = null;
                        }
                    }
                }
                catch (Exception ex) { err = ex.Message; }
                if (!ok && srv != null)
                {
                    try { srv.Dispose(); } catch { }
                    if (_server == srv) _server = null;
                }
                bool okFinal = ok;
                string errFinal = err;
                XiaoduSpeakerSnapshot snapFinal = final;
                XiaoduMediaServer srvFinal = okFinal ? srv : null;
                PostUi(delegate
                {
                    _busy = false;
                    if (okFinal)
                    {
                        if (snapFinal != null && snapFinal.Ok) ApplySnapshot(snapFinal);
                        // ApplySnapshot 可能因为 URI 尚未刷新而误释放服务，重新确保指向本机投放
                        if (srvFinal != null && _server == null && snapFinal != null && srvFinal.OwnsUri(snapFinal.CurrentUri)) _server = srvFinal;
                        if (srvFinal != null && _server == null) _server = srvFinal;
                        SetStatus("已投放「" + Path.GetFileName(file) + "」· 回读：" + XiaoduSpeakerClient.XiaoduSpeakerStateLabel(_transportState) + " · 音箱已拉取本机音频", "ok");
                    }
                    else
                    {
                        SetStatus("投放失败：" + errFinal, "err");
                    }
                    Invalidate();
                });
            });
        }

        private void StopCast()
        {
            if (_busy) return;
            XiaoduSpeakerClient c = _client;
            if (_shotPreview || c == null) { SetStatus("尚未连接小度音箱", "err"); Invalidate(); return; }
            _busy = true;
            SetStatus("正在停止投放并回读状态…", "info");
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                XiaoduMediaServer srvStopCast = _server;
                    XiaoduSpeakerOpResult op = StopPlayback(c, srvStopCast, _castFile);
                    if (srvStopCast != null)
                    {
                        try { srvStopCast.Dispose(); } catch { }
                        if (_server == srvStopCast) _server = null;
                    }
                XiaoduSpeakerSnapshot snap = null;
                try { snap = c.ReadSnapshot(); } catch { }
                PostUi(delegate
                {
                    _busy = false;
                    if (snap != null && snap.Ok) ApplySnapshot(snap);
                    if (op.Ok) SetStatus("已停止投放 · 回读状态：" + XiaoduSpeakerClient.XiaoduSpeakerStateLabel(op.ActualState), "ok");
                    else SetStatus("停止失败：" + op.Error, "err");
                    Invalidate();
                });
            });
        }

        private void ChooseFile()
        {
            if (_busy) return;
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "选择要投放到小度音箱的音频";
                ofd.Filter = "音频文件 (*.mp3;*.wav;*.flac;*.m4a;*.aac;*.ogg)|*.mp3;*.wav;*.flac;*.m4a;*.aac;*.ogg|所有文件 (*.*)|*.*";
                ofd.CheckFileExists = true;
                ofd.Multiselect = false;
                try { ofd.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic); } catch { }
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    _castFile = ofd.FileName;
                    SetStatus("已选择「" + Path.GetFileName(_castFile) + "」，点击「投放到音箱」开始播放", "info");
                    Invalidate();
                }
            }
        }

        // ───────────────────────── 布局与命中区 ─────────────────────────

        private RectangleF CloseRect { get { return new RectangleF(W - 62f, 18f, 40f, 40f); } }
        private RectangleF CardInfo { get { return new RectangleF(22f, 78f, W - 44f, 96f); } }
        private RectangleF CardVol { get { return new RectangleF(22f, 184f, W - 44f, 148f); } }
        private RectangleF CardPlay { get { return new RectangleF(22f, 342f, W - 44f, 132f); } }
        private RectangleF CardCast { get { return new RectangleF(22f, 484f, W - 44f, 152f); } }
        private RectangleF CardNote { get { return new RectangleF(22f, 646f, W - 44f, 104f); } }

        private RectangleF BtnMute { get { return new RectangleF(CardVol.Right - 148f, CardVol.Y + 42f, 130f, 36f); } }
        private RectangleF SliderRect { get { return new RectangleF(CardVol.X + 68f, CardVol.Y + 84f, CardVol.Width - 136f, 32f); } }
        private RectangleF BtnVolDown { get { return new RectangleF(CardVol.X + 18f, CardVol.Y + 82f, 40f, 36f); } }
        private RectangleF BtnVolUp { get { return new RectangleF(CardVol.Right - 58f, CardVol.Y + 82f, 40f, 36f); } }

        private RectangleF BtnPlay { get { float bw = (CardPlay.Width - 36f - 24f) / 3f; return new RectangleF(CardPlay.X + 18f, CardPlay.Y + 46f, bw, 40f); } }
        private RectangleF BtnPause { get { float bw = (CardPlay.Width - 36f - 24f) / 3f; return new RectangleF(CardPlay.X + 18f + bw + 12f, CardPlay.Y + 46f, bw, 40f); } }
        private RectangleF BtnStop { get { float bw = (CardPlay.Width - 36f - 24f) / 3f; return new RectangleF(CardPlay.X + 18f + (bw + 12f) * 2f, CardPlay.Y + 46f, bw, 40f); } }

        private RectangleF BtnChoose { get { return new RectangleF(CardCast.X + 18f, CardCast.Y + 72f, 140f, 38f); } }
        private RectangleF BtnCast { get { return new RectangleF(CardCast.X + 170f, CardCast.Y + 72f, 170f, 38f); } }
        private RectangleF BtnStopCast { get { return new RectangleF(CardCast.X + 352f, CardCast.Y + 72f, 150f, 38f); } }

        private RectangleF SliderHit
        {
            get { RectangleF r = SliderRect; return new RectangleF(r.X - 10f, r.Y - 6f, r.Width + 20f, r.Height + 12f); }
        }

        private string HitAt(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            if (CloseRect.Contains(pt)) return "close";
            if (BtnMute.Contains(pt)) return "mute";
            if (SliderHit.Contains(pt)) return "slider";
            if (BtnVolDown.Contains(pt)) return "voldown";
            if (BtnVolUp.Contains(pt)) return "volup";
            if (BtnPlay.Contains(pt)) return "play";
            if (BtnPause.Contains(pt)) return "pause";
            if (BtnStop.Contains(pt)) return "stop";
            if (BtnChoose.Contains(pt)) return "choose";
            if (BtnCast.Contains(pt)) return "cast";
            if (BtnStopCast.Contains(pt)) return "stopcast";
            return "";
        }

        private int VolumeFromX(float x)
        {
            RectangleF r = SliderRect;
            float pad = 10f;
            float left = r.X + pad, right = r.Right - pad;
            float t = (x - left) / Math.Max(1f, right - left);
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return (int)Math.Round(t * 100f);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            string k = HitAt(e.Location);
            if (k == "" && e.Y <= 76)
            {
                _draggingWindow = true;
                Point sp = Cursor.Position;
                _dragOffset = new Point(sp.X - Location.X, sp.Y - Location.Y);
                Capture = true;
                return;
            }
            if (k == "slider" && !_shotPreview && _client != null && !_busy)
            {
                _draggingVol = true;
                _vol = VolumeFromX(e.X);
                Capture = true;
                SetStatus("音量预览 " + _vol + "% · 松开后写入音箱并回读", "info");
                Invalidate();
                return;
            }
            _pressedKey = k;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_draggingWindow)
            {
                Point sp = Cursor.Position;
                Location = new Point(sp.X - _dragOffset.X, sp.Y - _dragOffset.Y);
                return;
            }
            if (_draggingVol)
            {
                int v = VolumeFromX(e.X);
                if (v != _vol)
                {
                    _vol = v;
                    SetStatus("音量预览 " + _vol + "% · 松开后写入音箱并回读", "info");
                    Invalidate();
                }
                return;
            }
            string k = HitAt(e.Location);
            if (k != _hoverKey) { _hoverKey = k; Invalidate(); }
            Cursor = k.Length > 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_draggingVol)
            {
                _draggingVol = false;
                Capture = false;
                CommitVolume(_vol);
                return;
            }
            if (_draggingWindow) { _draggingWindow = false; Capture = false; return; }
            if (e.Button != MouseButtons.Left) return;
            string hit = HitAt(e.Location);
            string pressed = _pressedKey;
            _pressedKey = "";
            Invalidate();
            if (pressed.Length == 0 || pressed != hit) return;
            if (pressed == "close") { Close(); return; }
            if (_shotPreview) return;
            if (pressed == "mute") { CommitMute(!_muted); return; }
            if (pressed == "voldown") { CommitVolume((_vol < 0 ? 35 : _vol) - 5); return; }
            if (pressed == "volup") { CommitVolume((_vol < 0 ? 35 : _vol) + 5); return; }
            if (pressed == "play") { SendTransport("Play", "播放"); return; }
            if (pressed == "pause") { SendTransport("Pause", "暂停"); return; }
            if (pressed == "stop") { SendTransport("Stop", "停止"); return; }
            if (pressed == "choose") { ChooseFile(); return; }
            if (pressed == "cast") { StartCast(); return; }
            if (pressed == "stopcast") { StopCast(); return; }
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

        private static Color Ink { get { return GlassUi.Ink; } }
        private static Color Muted { get { return Color.FromArgb(255, 71, 85, 105); } }
        private static Color Accent { get { return GlassUi.Current.Primary; } }
        private static Color AccentDeep { get { return GlassUi.Current.PrimaryDeep; } }
        private static Color AccentSecond { get { return GlassUi.Current.PrimarySecond; } }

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
            DrawVolumeCard(g);
            DrawPlayCard(g);
            DrawCastCard(g);
            DrawNoteCard(g);
            DrawStatus(g);
        }

        private void DrawHeader(Graphics g)
        {
            RectangleF iconRect = new RectangleF(26f, 18f, 46f, 46f);
            using (GraphicsPath ip = GlassUi.Round(iconRect, 15f))
            using (LinearGradientBrush ib = new LinearGradientBrush(iconRect,
                Color.FromArgb(245, Accent), Color.FromArgb(240, AccentSecond), 60f))
                g.FillPath(ib, ip);
            IconPainter.DrawXiaoduSpeaker(g, new RectangleF(iconRect.X + 7f, iconRect.Y + 7f, 32f, 32f),
                Color.White, 1.8f, _modelSpec != null ? _modelSpec.DisplayStyle : XiaoduDisplayStyle.Cylinder);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString(_deviceName + " · 设备设置", _fTitle, tb, new PointF(84f, 18f));
            using (SolidBrush sb = new SolidBrush(Muted))
                g.DrawString(XiaoduCatalog.SettingsSubtitle(_modelSpec), _fSub, sb, new PointF(85f, 48f));

            bool hov = _hoverKey == "close" || _pressedKey == "close";
            RectangleF cr = CloseRect;
            using (GraphicsPath cp = GlassUi.Round(cr, cr.Width / 2f))
            using (SolidBrush cb = new SolidBrush(Color.FromArgb(hov ? 155 : 98, 255, 255, 255)))
                g.FillPath(cb, cp);
            using (Pen xp = new Pen(Color.FromArgb(255, 51, 65, 85), 2.2f))
            {
                xp.StartCap = LineCap.Round; xp.EndCap = LineCap.Round;
                float cx = cr.X + cr.Width / 2f, cy = cr.Y + cr.Height / 2f;
                g.DrawLine(xp, cx - 7f, cy - 7f, cx + 7f, cy + 7f);
                g.DrawLine(xp, cx + 7f, cy - 7f, cx - 7f, cy + 7f);
            }
        }

        private void DrawHeaderRow(Graphics g, RectangleF card, string title, string right)
        {
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString(title, _fH2, tb, new PointF(card.X + 18f, card.Y + 13f));
            if (!string.IsNullOrEmpty(right))
            {
                using (StringFormat rf = new StringFormat())
                {
                    rf.Alignment = StringAlignment.Far;
                    rf.LineAlignment = StringAlignment.Center;
                    rf.Trimming = StringTrimming.EllipsisCharacter;
                    rf.FormatFlags = StringFormatFlags.NoWrap;
                    using (SolidBrush rb = new SolidBrush(Color.FromArgb(228, 71, 85, 105)))
                        g.DrawString(right, _fSmall, rb, new RectangleF(card.X + 148f, card.Y + 14f, card.Width - 166f, 22f), rf);
                }
            }
        }

        private string StateLabel { get { return XiaoduSpeakerClient.XiaoduSpeakerStateLabel(_transportState); } }

        private void DrawInfoCard(Graphics g)
        {
            RectangleF card = CardInfo;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawHeaderRow(g, card, "设备状态", string.IsNullOrEmpty(_hostPort) ? "DuerOS-Render · 自动发现" : "DuerOS-Render · " + _hostPort);

            string big;
            Color bigColor;
            if (_vol < 0) { big = "--"; bigColor = Color.FromArgb(255, 148, 163, 184); }
            else if (_muted) { big = "已静音"; bigColor = Color.FromArgb(255, 180, 83, 9); }
            else { big = _vol + "%"; bigColor = AccentDeep; }
            using (SolidBrush vb = new SolidBrush(bigColor))
                g.DrawString(big, _fBig, vb, new PointF(card.X + 18f, card.Y + 40f));

            string state = StateLabel;
            Color pillBg, pillFg;
            if (state == "播放中") { pillBg = Color.FromArgb(52, 16, 185, 129); pillFg = Color.FromArgb(255, 5, 120, 87); }
            else if (state == "已暂停") { pillBg = Color.FromArgb(52, 245, 158, 11); pillFg = Color.FromArgb(255, 161, 98, 7); }
            else { pillBg = Color.FromArgb(45, 100, 116, 139); pillFg = Color.FromArgb(255, 71, 85, 105); }
            RectangleF pill = new RectangleF(card.Right - 134f, card.Y + 46f, 116f, 32f);
            using (GraphicsPath pp = GlassUi.Round(pill, 16f))
            using (SolidBrush pb = new SolidBrush(pillBg))
                g.FillPath(pb, pp);
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush sb = new SolidBrush(pillFg))
                    g.DrawString("播放状态 · " + state, _fPill, sb, pill, sf);
            }
            using (StringFormat nf = new StringFormat())
            {
                nf.Trimming = StringTrimming.EllipsisCharacter;
                nf.FormatFlags = StringFormatFlags.NoWrap;
                nf.LineAlignment = StringAlignment.Center;
                using (SolidBrush nb = new SolidBrush(Muted))
                    g.DrawString("无需登录百度账号 · 每次写入后由音箱回读", _fSmall, nb,
                        new RectangleF(card.X + 140f, card.Y + 52f, card.Width - 290f, 24f), nf);
            }
        }

        private void DrawVolumeCard(Graphics g)
        {
            RectangleF card = CardVol;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawHeaderRow(g, card, "音量与静音", "UPnP RenderingControl · 真机回读");

            string volTxt = _vol < 0 ? "--" : _vol + "%";
            Color volColor = _vol < 0 ? Color.FromArgb(255, 148, 163, 184) : (_muted ? Color.FromArgb(255, 180, 83, 9) : AccentDeep);
            using (SolidBrush vb = new SolidBrush(volColor))
                g.DrawString(volTxt, _fBig, vb, new PointF(card.X + 18f, card.Y + 38f));
            using (StringFormat vf = new StringFormat())
            {
                vf.Trimming = StringTrimming.EllipsisCharacter;
                vf.FormatFlags = StringFormatFlags.NoWrap;
                vf.LineAlignment = StringAlignment.Center;
                using (SolidBrush nb = new SolidBrush(Muted))
                    g.DrawString(_muted ? "已静音 · 点击取消静音" : "音箱本机音量 · 与系统音量独立", _fSmall, nb,
                        new RectangleF(card.X + 128f, card.Y + 48f, card.Width - 128f - 156f, 24f), vf);
            }

            DrawGlassButton(g, BtnMute, _muted ? "取消静音" : "静音", "mute", false);
            DrawSlider(g);
            GlassUi.DrawStepButton(g, BtnVolDown, false, _hoverKey == "voldown", _pressedKey == "voldown", true);
            GlassUi.DrawStepButton(g, BtnVolUp, true, _hoverKey == "volup", _pressedKey == "volup", true);

            DrawWrapped(g, "拖动滑块或点 − / + 调整；写入后再读取 CurrentVolume，回读不一致会如实报错。",
                card.X + 18f, card.Y + 122f, card.Width - 36f, 22f, _fSmall, Color.FromArgb(225, 71, 85, 105));
        }

        private void DrawSlider(Graphics g)
        {
            RectangleF r = SliderRect;
            float cy = r.Y + r.Height / 2f;
            float left = r.X + 10f, right = r.Right - 10f;
            RectangleF track = new RectangleF(left, cy - 4f, Math.Max(1f, right - left), 8f);
            using (GraphicsPath tp = GlassUi.Round(track, 4f))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(46, 15, 23, 42)))
                g.FillPath(tb, tp);
            if (_vol >= 0)
            {
                float t = Math.Max(0f, Math.Min(1f, _vol / 100f));
                float fw = Math.Max(0.1f, (right - left) * t);
                RectangleF fill = new RectangleF(left, cy - 4f, fw, 8f);
                using (GraphicsPath fp = GlassUi.Round(fill, 4f))
                using (LinearGradientBrush fb = new LinearGradientBrush(track, Accent, AccentSecond, 0f))
                    g.FillPath(fb, fp);
                float tx = left + (right - left) * t;
                using (SolidBrush halo = new SolidBrush(Color.FromArgb(52, Accent)))
                    g.FillEllipse(halo, tx - 13f, cy - 13f, 26f, 26f);
                using (SolidBrush thumb = new SolidBrush(Color.White))
                    g.FillEllipse(thumb, tx - 9f, cy - 9f, 18f, 18f);
                using (Pen border = new Pen(Accent, 2.2f))
                    g.DrawEllipse(border, tx - 9f, cy - 9f, 18f, 18f);
            }
        }

        private void DrawPlayCard(Graphics g)
        {
            RectangleF card = CardPlay;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawHeaderRow(g, card, "播放控制", "UPnP AVTransport · 真机回读");

            DrawGlassButton(g, BtnPlay, "播放", "play", _transportState == "PLAYING");
            DrawGlassButton(g, BtnPause, "暂停", "pause", _transportState == "PAUSED_PLAYBACK");
            DrawGlassButton(g, BtnStop, "停止", "stop", false);

            string media = "当前媒体：未投放内容";
            XiaoduMediaServer srv = _server;
            bool myCast = false;
            if (srv != null && !string.IsNullOrEmpty(_currentUri) && srv.OwnsUri(_currentUri)) myCast = true;
            else if (srv != null && string.IsNullOrEmpty(_currentUri) && srv.HitCount > 0
                && (_transportState == "PLAYING" || _transportState == "PAUSED_PLAYBACK" || _transportState == "TRANSITIONING"))
                myCast = true; // DuerOS-Render 拉流后会清空 CurrentURI，此时本机投放服务仍在提供音频
            if (myCast)
                media = "当前媒体：本机投放 · " + srv.FileName;
            else if (!string.IsNullOrEmpty(_currentUri) && (_transportState == "PLAYING" || _transportState == "PAUSED_PLAYBACK" || _transportState == "TRANSITIONING"))
                media = "当前媒体：音箱自身播放内容（可暂停 / 停止 / 继续）";
            if (!string.IsNullOrEmpty(_relTime) || !string.IsNullOrEmpty(_duration))
                media += " · " + (string.IsNullOrEmpty(_relTime) ? "0:00:00" : _relTime) + " / " + (string.IsNullOrEmpty(_duration) ? "--" : _duration);
            using (StringFormat mf = new StringFormat())
            {
                mf.Trimming = StringTrimming.EllipsisCharacter;
                mf.FormatFlags = StringFormatFlags.NoWrap;
                mf.LineAlignment = StringAlignment.Center;
                using (SolidBrush mb = new SolidBrush(Color.FromArgb(235, 51, 65, 85)))
                    g.DrawString(media, _fSmall, mb, new RectangleF(card.X + 18f, card.Y + 96f, card.Width - 36f, 24f), mf);
            }
        }

        private void DrawCastCard(Graphics g)
        {
            RectangleF card = CardCast;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            XiaoduMediaServer castSrv = _server;
            string right = castSrv == null ? "局域网拉流 · 无需外部工具"
                : (string.IsNullOrEmpty(_currentUri) || castSrv.OwnsUri(_currentUri)
                    ? "投放中 · 本机端口 " + castSrv.Port
                    : "本机服务待命 · 端口 " + castSrv.Port + "（音箱播放其他内容）");
            DrawHeaderRow(g, card, "投放本机音频", right);

            string fileText;
            if (string.IsNullOrEmpty(_castFile)) fileText = "未选择文件";
            else
            {
                try
                {
                    FileInfo fi = new FileInfo(_castFile);
                    fileText = Path.GetFileName(_castFile) + " · " + FormatSize(fi.Length) + " · " + XiaoduMediaServer.MimeFor(_castFile);
                }
                catch { fileText = Path.GetFileName(_castFile); }
            }
            using (StringFormat ff = new StringFormat())
            {
                ff.Trimming = StringTrimming.EllipsisCharacter;
                ff.FormatFlags = StringFormatFlags.NoWrap;
                ff.LineAlignment = StringAlignment.Center;
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(235, 51, 65, 85)))
                    g.DrawString("已选：" + fileText, _fSmall, fb, new RectangleF(card.X + 18f, card.Y + 42f, card.Width - 36f, 24f), ff);
            }

            DrawGlassButton(g, BtnChoose, "选择音频…", "choose", false);
            DrawGlassButton(g, BtnCast, "投放到音箱", "cast", true);
            DrawGlassButton(g, BtnStopCast, "停止投放", "stopcast", false);

            DrawWrapped(g, "支持 MP3 / WAV / FLAC / M4A / AAC：掌外在进程内临时提供本机音频地址，由音箱拉流播放。首次投放若 Windows 防火墙弹窗，请允许掌外访问局域网。",
                card.X + 18f, card.Y + 118f, card.Width - 36f, 30f, _fSmall, Color.FromArgb(225, 71, 85, 105));
        }

        private void DrawNoteCard(Graphics g)
        {
            RectangleF card = CardNote;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawHeaderRow(g, card, "官方 App 能力对照", "不伪造未接入功能");
            string text = "已接入小度官方 App 的音箱本机控制：音量 0-100、静音、播放 / 暂停 / 停止、本机音频投放；"
                + "云音乐曲库、闹钟提醒、语音助手训练、Wi-Fi 配网与固件升级依赖百度账号云端，离线无法替代，仍请在官方 App 内设置。";
            DrawWrapped(g, text, card.X + 18f, card.Y + 42f, card.Width - 36f, 54f, _fSmall, Color.FromArgb(235, 51, 65, 85));
        }

        private void DrawStatus(Graphics g)
        {
            GlassUi.DrawStatusFooter(g, W, H, _status, _statusKind, _fSmall);
        }

        private void DrawGlassButton(Graphics g, RectangleF r, string text, string key, bool primary)
        {
            bool hover = _hoverKey == key;
            bool pressed = _pressedKey == key;
            RectangleF rr = new RectangleF(r.X, r.Y + (pressed ? 1.5f : 0f), r.Width, r.Height);
            GlassUi.DrawGlassButton(g, rr, text, _fButton, hover, pressed, primary, false, true);
        }

        private static string FormatSize(long bytes)
        {
            if (bytes >= 1048576) return (bytes / 1048576.0).ToString("0.0") + " MB";
            if (bytes >= 1024) return (bytes / 1024.0).ToString("0") + " KB";
            return bytes + " B";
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