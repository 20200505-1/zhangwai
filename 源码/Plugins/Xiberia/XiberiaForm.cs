using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// 西伯利亚 XIBERIA 全品牌设备设置页（xiberia-brand v1.0.3）：
    /// 1) 型号卡：按设备名 + VID:PID 精确识别，标准版 K03S 与 X HUB / 旧版 7.1 型号分开处理；
    /// 2) 播放与麦克风：通过 Windows 核心音频直接控制活动播放/录音端点，拖动/点击后写入并回读；
    /// 3) 官方驱动：X HUB 型号后台自动下载并校验官网安装包，只下载、不静默安装；标准版明确显示官方免驱。
    /// 不提供未验证的 PEQ / 7.1 / 灯效 HID 写入，避免把系统音量冒充当设备进阶设置。
    /// </summary>
    public sealed class XiberiaForm : Form
    {
        private const float W = 640f;
        private const float H = 900f;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private readonly string _deviceName;
        private readonly string _vidPid;
        private readonly XiberiaModel _model;
        private readonly string _displayName;
        private readonly Action<string> _log;

        private AudioEndpointSession _outVol;
        private AudioEndpointSession _micVol;
        private AudioOutputDevice _outDev;
        private AudioOutputDevice _micDev;
        private int _outValue = -1;
        private int _micValue = -1;
        private bool _outMuted;
        private bool _micMuted;
        private bool _outIsDefault;
        private bool _micIsDefault;
        private string _outError = "";
        private string _micError = "";
        private string _outEndpoint = "";
        private string _micEndpoint = "";

        private bool _dragOut;
        private bool _dragMic;
        private bool _draggingWindow;
        private Point _dragOffset;
        private DateTime _lastPollUtc = DateTime.MinValue;
        private DateTime _lastFlagPollUtc = DateTime.MinValue;
        private DateTime _nextReopenUtc = DateTime.MinValue;
        private DateTime _lastDownloadPollUtc = DateTime.MinValue;
        private XiberiaDownloadSnapshot _download = new XiberiaDownloadSnapshot();

        private string _status = "正在检测西伯利亚耳机的 Windows 音频端点…";
        private string _statusKind = "info";
        private string _hoverKey = "";
        private string _pressedKey = "";
        private float _animClock;
        private readonly DateTime _swStart = DateTime.UtcNow;
        private double _lastTickMs = -1;
        private Bitmap _wall;
        private readonly Timer _animTimer;

        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 14.4f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fH2 = new Font("Microsoft YaHei UI", 11.0f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fH3 = new Font("Microsoft YaHei UI", 9.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fModel = new Font("Microsoft YaHei UI", 12.0f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBig = new Font("Segoe UI", 17.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmallB = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fTiny = new Font("Microsoft YaHei UI", 8.0f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold, GraphicsUnit.Point);

        public XiberiaForm(string deviceName, string vidPid, Action<string> log)
        {
            _deviceName = string.IsNullOrEmpty(deviceName) ? "XIBERIA 西伯利亚耳机" : deviceName.Trim();
            _vidPid = (vidPid ?? "").Trim().ToUpperInvariant();
            _log = log;
            _model = XiberiaDevices.Identify(_deviceName, _vidPid);
            if (_model == null) _model = XiberiaDevices.Identify("XIBERIA", _vidPid);
            _displayName = (_model != null && !_model.Generic) ? _model.Name : _deviceName;

            Text = _displayName + " · 设备设置";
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

        private static Color Ink { get { return GlassUi.Ink; } }
        private static Color Muted { get { return Color.FromArgb(255, 71, 85, 105); } }
        private static Color SoftInk { get { return Color.FromArgb(255, 30, 41, 59); } }
        private static Color Accent { get { return GlassUi.Current.Primary; } }
        private static Color AccentDeep { get { return GlassUi.Current.PrimaryDeep; } }
        private static Color Amber { get { return Color.FromArgb(255, 180, 83, 9); } }
        private static Color Green { get { return Color.FromArgb(255, 22, 128, 96); } }

        private bool OutReady { get { return _outVol != null && _outVol.IsOpen; } }
        private bool MicReady { get { return _micVol != null && _micVol.IsOpen; } }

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
            RefreshAudioSessions(true);
            if (_model != null && _model.Policy == XiberiaDriverPolicy.XHub)
            {
                _download = XiberiaDevices.GetDownloadSnapshot();
                if (!_download.IsRunning && !_download.IsDone)
                    XiberiaDevices.StartXHubDownloadAsync(false, _log);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            try { if (_outVol != null) { _outVol.Dispose(); _outVol = null; } } catch { }
            try { if (_micVol != null) { _micVol.Dispose(); _micVol = null; } } catch { }
            try { if (_wall != null) { _wall.Dispose(); _wall = null; } } catch { }
            try
            {
                _fTitle.Dispose(); _fSub.Dispose(); _fH2.Dispose(); _fH3.Dispose(); _fModel.Dispose();
                _fBig.Dispose(); _fSmall.Dispose(); _fSmallB.Dispose(); _fTiny.Dispose(); _fButton.Dispose();
            }
            catch { }
            base.OnFormClosed(e);
        }

        private void OnAnimTick()
        {
            double ms = (DateTime.UtcNow - _swStart).TotalMilliseconds;
            if (_lastTickMs >= 0) _animClock += (float)((ms - _lastTickMs) / 1000.0);
            _lastTickMs = ms;
            DateTime now = DateTime.UtcNow;
            if ((now - _lastPollUtc).TotalMilliseconds >= 750)
            {
                _lastPollUtc = now;
                PollAudio();
            }
            if ((now - _lastDownloadPollUtc).TotalMilliseconds >= 250)
            {
                _lastDownloadPollUtc = now;
                _download = XiberiaDevices.GetDownloadSnapshot();
            }
            Invalidate();
        }

        // ───────────────────────── Windows 音频控制 ─────────────────────────

        private void RefreshAudioSessions(bool initial)
        {
            try { if (_outVol != null) { _outVol.Dispose(); _outVol = null; } } catch { }
            try { if (_micVol != null) { _micVol.Dispose(); _micVol = null; } } catch { }
            string err;
            _outVol = AudioEndpointSession.Open(_deviceName, out err);
            _outError = _outVol == null ? (err ?? "未找到播放端点") : "";
            if (_outVol != null)
            {
                AudioEndpointState st = _outVol.Read();
                if (st.Ok)
                {
                    _outValue = st.VolumePercent;
                    _outMuted = st.Muted;
                    _outEndpoint = _outVol.EndpointName ?? "";
                    _outError = "";
                }
                else _outError = st.Error ?? "读取播放音量失败";
            }

            _micVol = AudioEndpointSession.OpenCapture(_deviceName, out err);
            _micError = _micVol == null ? (err ?? "未找到麦克风端点") : "";
            if (_micVol != null)
            {
                AudioEndpointState st2 = _micVol.Read();
                if (st2.Ok)
                {
                    _micValue = st2.VolumePercent;
                    _micMuted = st2.Muted;
                    _micEndpoint = _micVol.EndpointName ?? "";
                    _micError = "";
                }
                else _micError = st2.Error ?? "读取麦克风音量失败";
            }
            PollDefaultFlags();
            if (initial)
            {
                if (OutReady && MicReady)
                {
                    _statusKind = "ok";
                    _status = "Windows 播放 / 麦克风端点已就绪：音量、静音与默认设备均可直接控制并回读";
                }
                else if (OutReady || MicReady)
                {
                    _statusKind = "info";
                    _status = "已找到部分音频端点；请确认耳机扬声器与麦克风都在 Windows 声音设置中启用";
                }
                else
                {
                    _statusKind = "err";
                    _status = "未找到西伯利亚耳机的活动音频端点；请确认耳机已连接并在 Windows 声音设置中启用";
                }
            }
        }

        private void PollAudio()
        {
            DateTime now = DateTime.UtcNow;
            if ((!OutReady || !MicReady) && now >= _nextReopenUtc)
            {
                _nextReopenUtc = now.AddMilliseconds(2200);
                if (!OutReady || !MicReady)
                {
                    // 仅重开缺失的一侧，避免正在拖动的滑块被重置
                    if (!OutReady) { RefreshOutputOnly(); }
                    if (!MicReady) { RefreshMicOnly(); }
                }
            }
            if (!_dragOut && OutReady)
            {
                try
                {
                    AudioEndpointState st = _outVol.Read();
                    if (st.Ok) { _outValue = st.VolumePercent; _outMuted = st.Muted; _outError = ""; }
                }
                catch { }
            }
            if (!_dragMic && MicReady)
            {
                try
                {
                    AudioEndpointState st2 = _micVol.Read();
                    if (st2.Ok) { _micValue = st2.VolumePercent; _micMuted = st2.Muted; _micError = ""; }
                }
                catch { }
            }
            if ((now - _lastFlagPollUtc).TotalMilliseconds >= 1800)
            {
                _lastFlagPollUtc = now;
                PollDefaultFlags();
            }
        }

        private void RefreshOutputOnly()
        {
            try { if (_outVol != null) { _outVol.Dispose(); _outVol = null; } } catch { }
            string err;
            _outVol = AudioEndpointSession.Open(_deviceName, out err);
            _outError = _outVol == null ? (err ?? "未找到播放端点") : "";
            if (_outVol == null) return;
            AudioEndpointState st = _outVol.Read();
            if (st.Ok) { _outValue = st.VolumePercent; _outMuted = st.Muted; _outEndpoint = _outVol.EndpointName ?? ""; _outError = ""; }
            else _outError = st.Error ?? "读取播放音量失败";
        }

        private void RefreshMicOnly()
        {
            try { if (_micVol != null) { _micVol.Dispose(); _micVol = null; } } catch { }
            string err;
            _micVol = AudioEndpointSession.OpenCapture(_deviceName, out err);
            _micError = _micVol == null ? (err ?? "未找到麦克风端点") : "";
            if (_micVol == null) return;
            AudioEndpointState st = _micVol.Read();
            if (st.Ok) { _micValue = st.VolumePercent; _micMuted = st.Muted; _micEndpoint = _micVol.EndpointName ?? ""; _micError = ""; }
            else _micError = st.Error ?? "读取麦克风音量失败";
        }

        private void PollDefaultFlags()
        {
            try
            {
                _outDev = AudioEndpointSession.FindRenderDevice(_deviceName);
                _outIsDefault = _outDev != null && _outDev.IsDefault;
                _micDev = AudioEndpointSession.FindCaptureDevice(_deviceName);
                _micIsDefault = _micDev != null && _micDev.IsDefault;
            }
            catch { }
        }

        private void SetStatus(string kind, string message)
        {
            _statusKind = kind ?? "info";
            _status = message ?? "";
            Invalidate();
        }

        private int SliderValueFromX(RectangleF track, int x)
        {
            float ratio = (x - track.X) / Math.Max(1f, track.Width);
            if (ratio < 0f) ratio = 0f;
            if (ratio > 1f) ratio = 1f;
            return (int)Math.Round(ratio * 100f);
        }

        private void ApplyOutputFromX(int x)
        {
            if (!OutReady)
            {
                SetStatus("err", "播放端点不可用：" + (_outError.Length > 0 ? _outError : "请确认耳机已连接并被 Windows 识别"));
                return;
            }
            int target = SliderValueFromX(OutTrack, x);
            string err;
            if (_outVol.TrySetVolume(target, out err))
            {
                _outValue = target;
                _outError = "";
                _statusKind = "ok";
                _status = "播放音量已写入 " + target + "%（拖动时实时生效）";
            }
            else
            {
                _statusKind = "err";
                _status = "设置播放音量失败：" + err;
            }
        }

        private void ApplyMicFromX(int x)
        {
            if (!MicReady)
            {
                SetStatus("err", "麦克风端点不可用：" + (_micError.Length > 0 ? _micError : "请确认耳机麦克风已启用"));
                return;
            }
            int target = SliderValueFromX(MicTrack, x);
            string err;
            if (_micVol.TrySetVolume(target, out err))
            {
                _micValue = target;
                _micError = "";
                _statusKind = "ok";
                _status = "麦克风增益已写入 " + target + "%";
            }
            else
            {
                _statusKind = "err";
                _status = "设置麦克风增益失败：" + err;
            }
        }

        private void FinishOutputDrag()
        {
            if (!OutReady) return;
            try
            {
                AudioEndpointState st = _outVol.Read();
                if (st.Ok)
                {
                    _outValue = st.VolumePercent;
                    _outMuted = st.Muted;
                    SetStatus("ok", "播放音量已回读确认：" + _outValue + "%" + (_outMuted ? "（静音中）" : ""));
                }
            }
            catch { }
        }

        private void FinishMicDrag()
        {
            if (!MicReady) return;
            try
            {
                AudioEndpointState st = _micVol.Read();
                if (st.Ok)
                {
                    _micValue = st.VolumePercent;
                    _micMuted = st.Muted;
                    SetStatus("ok", "麦克风增益已回读确认：" + _micValue + "%" + (_micMuted ? "（麦克风静音）" : ""));
                }
            }
            catch { }
        }

        private void ToggleOutputMute()
        {
            if (!OutReady) { SetStatus("err", "播放端点不可用：" + (_outError.Length > 0 ? _outError : "请确认耳机已连接")); return; }
            bool target = !_outMuted;
            string err;
            if (_outVol.TrySetMute(target, out err))
            {
                AudioEndpointState st = _outVol.Read();
                if (st.Ok) { _outValue = st.VolumePercent; _outMuted = st.Muted; }
                else _outMuted = target;
                SetStatus("ok", target ? "播放端点已静音" : "已取消播放静音");
            }
            else SetStatus("err", "设置播放静音失败：" + err);
        }

        private void ToggleMicMute()
        {
            if (!MicReady) { SetStatus("err", "麦克风端点不可用：" + (_micError.Length > 0 ? _micError : "请确认麦克风已启用")); return; }
            bool target = !_micMuted;
            string err;
            if (_micVol.TrySetMute(target, out err))
            {
                AudioEndpointState st = _micVol.Read();
                if (st.Ok) { _micValue = st.VolumePercent; _micMuted = st.Muted; }
                else _micMuted = target;
                SetStatus("ok", target ? "耳机麦克风已静音（系统录音端点）" : "已取消麦克风静音");
            }
            else SetStatus("err", "设置麦克风静音失败：" + err);
        }

        private void SetDefaultOutput()
        {
            AudioOutputDevice dev = AudioEndpointSession.FindRenderDevice(_deviceName);
            if (dev == null) { SetStatus("err", "未找到可设为默认的耳机播放端点"); return; }
            if (dev.IsDefault) { _outDev = dev; _outIsDefault = true; SetStatus("info", "「" + dev.Name + "」已经是 Windows 默认播放设备"); return; }
            string err;
            if (AudioEndpointSession.SetDefaultRenderDevice(dev.Id, out err))
            {
                _outDev = dev;
                _outIsDefault = true;
                SetStatus("ok", "已将「" + dev.Name + "」设为 Windows 默认播放设备");
            }
            else SetStatus("err", err);
        }

        private void SetDefaultMic()
        {
            AudioOutputDevice dev = AudioEndpointSession.FindCaptureDevice(_deviceName);
            if (dev == null) { SetStatus("err", "未找到可设为默认的耳机麦克风端点"); return; }
            if (dev.IsDefault) { _micDev = dev; _micIsDefault = true; SetStatus("info", "「" + dev.Name + "」已经是 Windows 默认麦克风"); return; }
            string err;
            if (AudioEndpointSession.SetDefaultCaptureDevice(dev.Id, out err))
            {
                _micDev = dev;
                _micIsDefault = true;
                SetStatus("ok", "已将「" + dev.Name + "」设为 Windows 默认麦克风");
            }
            else SetStatus("err", err);
        }

        private void OpenLink(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                SetStatus("info", "已在默认浏览器打开：" + url);
            }
            catch (Exception ex) { SetStatus("err", "打开链接失败：" + ex.Message); }
        }

        private void OpenSoundSettings()
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true });
                SetStatus("info", "已打开 Windows 声音设置");
            }
            catch (Exception ex) { SetStatus("err", "打开 Windows 声音设置失败：" + ex.Message); }
        }

        private void StartXHubDownload(bool force)
        {
            XiberiaDevices.StartXHubDownloadAsync(force, _log);
            _download = XiberiaDevices.GetDownloadSnapshot();
            SetStatus("info", force ? "已请求重新下载官方 X HUB 安装包…" : "已开始解析并下载官方 X HUB 安装包…");
        }

        private void LaunchInstaller()
        {
            XiberiaDownloadSnapshot s = XiberiaDevices.GetDownloadSnapshot();
            _download = s;
            if (!s.IsDone)
            {
                SetStatus("err", s.IsRunning ? "官方 X HUB 仍在下载，请稍候" : "尚无已校验的官方 X HUB 安装包，请先下载");
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(s.FilePath) { UseShellExecute = true });
                SetStatus("info", "已请求启动官方 X HUB 安装程序（需要 Windows 管理员确认；不会由掌外静默安装）");
            }
            catch (Exception ex) { SetStatus("err", "启动官方安装程序失败：" + ex.Message); }
        }

        // ───────────────────────── 布局 ─────────────────────────

        private RectangleF CloseRect { get { return new RectangleF(W - 58f, 18f, 36f, 36f); } }
        private RectangleF CardModel { get { return new RectangleF(22f, 76f, W - 44f, 126f); } }
        private RectangleF CardOut { get { return new RectangleF(22f, 212f, W - 44f, 166f); } }
        private RectangleF CardMic { get { return new RectangleF(22f, 388f, W - 44f, 166f); } }
        private RectangleF CardDriver { get { return new RectangleF(22f, 564f, W - 44f, 268f); } }

        private RectangleF OutTrack { get { RectangleF c = CardOut; return new RectangleF(c.X + 22f, c.Y + 95f, c.Width - 44f, 8f); } }
        private RectangleF MicTrack { get { RectangleF c = CardMic; return new RectangleF(c.X + 22f, c.Y + 95f, c.Width - 44f, 8f); } }
        private RectangleF OutSliderHit { get { RectangleF c = CardOut; return new RectangleF(c.X + 16f, c.Y + 80f, c.Width - 32f, 34f); } }
        private RectangleF MicSliderHit { get { RectangleF c = CardMic; return new RectangleF(c.X + 16f, c.Y + 80f, c.Width - 32f, 34f); } }
        private RectangleF OutBtnMute { get { RectangleF c = CardOut; return new RectangleF(c.X + 18f, c.Y + 122f, 264f, 32f); } }
        private RectangleF OutBtnDefault { get { RectangleF c = CardOut; return new RectangleF(c.X + 292f, c.Y + 122f, c.Width - 310f, 32f); } }
        private RectangleF MicBtnMute { get { RectangleF c = CardMic; return new RectangleF(c.X + 18f, c.Y + 122f, 264f, 32f); } }
        private RectangleF MicBtnDefault { get { RectangleF c = CardMic; return new RectangleF(c.X + 292f, c.Y + 122f, c.Width - 310f, 32f); } }

        private RectangleF DriverBtn(int i)
        {
            RectangleF c = CardDriver;
            float gap = 8f;
            float bw = (c.Width - 36f - gap * 3f) / 4f;
            return new RectangleF(c.X + 18f + i * (bw + gap), c.Y + c.Height - 54f, bw, 36f);
        }

        private bool IsXHubPolicy { get { return _model != null && _model.Policy == XiberiaDriverPolicy.XHub; } }

        private string DriverButtonKey(int i)
        {
            if (IsXHubPolicy)
            {
                if (i == 0) return _download.IsDone ? "dlrun" : (_download.Status == "failed" ? "dlretry" : "dldownload");
                if (i == 1) return "dlpage";
                if (i == 2) return "dlretry";
                return "soundsettings";
            }
            if (i == 0) return "dlpage";
            if (i == 1) return "supportpage";
            if (i == 2) return "otherdrivers";
            return "soundsettings";
        }

        private string DriverButtonLabel(int i)
        {
            if (IsXHubPolicy)
            {
                if (i == 0)
                {
                    if (_download.IsDone) return "运行官方安装程序";
                    if (_download.IsRunning) return _download.Status == "resolving" ? "正在解析官网…" : "正在下载驱动…";
                    if (_download.Status == "failed") return "重试下载官方驱动";
                    return "下载官方 X HUB";
                }
                if (i == 1) return "官方下载页";
                if (i == 2) return "重新下载";
                return "声音设置";
            }
            if (i == 0) return "打开官方驱动页";
            if (i == 1) return "官方支持页";
            if (i == 2) return "其他驱动下载";
            return "声音设置";
        }

        private bool DriverButtonEnabled(int i)
        {
            if (IsXHubPolicy)
            {
                if (i == 0) return !_download.IsRunning;
                if (i == 2) return !_download.IsRunning;
            }
            return true;
        }

        private bool DriverButtonPrimary(int i)
        {
            if (IsXHubPolicy) return i == 0 && !_download.IsRunning;
            return i == 0;
        }

        private string HitAt(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            if (CloseRect.Contains(pt)) return "close";
            if (OutSliderHit.Contains(pt)) return "outslider";
            if (MicSliderHit.Contains(pt)) return "micslider";
            if (OutBtnMute.Contains(pt)) return "outmute";
            if (OutBtnDefault.Contains(pt)) return "outdefault";
            if (MicBtnMute.Contains(pt)) return "micmute";
            if (MicBtnDefault.Contains(pt)) return "micdefault";
            for (int i = 0; i < 4; i++)
            {
                if (!DriverButtonEnabled(i)) continue;
                if (DriverBtn(i).Contains(pt)) return DriverButtonKey(i);
            }
            return "";
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            string k = HitAt(e.Location);
            if (k == "outslider")
            {
                _dragOut = true;
                _pressedKey = k;
                Capture = true;
                ApplyOutputFromX(e.X);
                Invalidate();
                return;
            }
            if (k == "micslider")
            {
                _dragMic = true;
                _pressedKey = k;
                Capture = true;
                ApplyMicFromX(e.X);
                Invalidate();
                return;
            }
            if (k == "" && e.Y <= 74)
            {
                _draggingWindow = true;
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
            if (_dragOut) { ApplyOutputFromX(e.X); Invalidate(); return; }
            if (_dragMic) { ApplyMicFromX(e.X); Invalidate(); return; }
            if (_draggingWindow)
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
            if (_dragOut)
            {
                _dragOut = false;
                if (Capture) Capture = false;
                _pressedKey = "";
                FinishOutputDrag();
                Invalidate();
                return;
            }
            if (_dragMic)
            {
                _dragMic = false;
                if (Capture) Capture = false;
                _pressedKey = "";
                FinishMicDrag();
                Invalidate();
                return;
            }
            if (_draggingWindow)
            {
                _draggingWindow = false;
                if (Capture) Capture = false;
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            string hit = HitAt(e.Location);
            string pressed = _pressedKey;
            _pressedKey = "";
            Invalidate();
            if (pressed.Length == 0 || pressed != hit) return;
            if (pressed == "close") { Close(); return; }
            if (pressed == "outmute") { ToggleOutputMute(); return; }
            if (pressed == "outdefault") { SetDefaultOutput(); return; }
            if (pressed == "micmute") { ToggleMicMute(); return; }
            if (pressed == "micdefault") { SetDefaultMic(); return; }
            if (pressed == "dldownload") { StartXHubDownload(false); return; }
            if (pressed == "dlretry") { StartXHubDownload(true); return; }
            if (pressed == "dlrun") { LaunchInstaller(); return; }
            if (pressed == "dlpage") { OpenLink(_model != null ? _model.DriverPageUrl : XiberiaDevices.OfficialSupportUrl); return; }
            if (pressed == "supportpage") { OpenLink(XiberiaDevices.OfficialSupportUrl); return; }
            if (pressed == "otherdrivers") { OpenLink(XiberiaDevices.OfficialOtherDriversPageUrl); return; }
            if (pressed == "soundsettings") { OpenSoundSettings(); return; }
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
            DrawModelCard(g);
            DrawOutputCard(g);
            DrawMicCard(g);
            DrawDriverCard(g);
            GlassUi.DrawStatusFooter(g, W, H, _status, _statusKind, _fSmall);
        }

        private void DrawHeader(Graphics g)
        {
            RectangleF iconRect = new RectangleF(24f, 18f, 46f, 46f);
            using (GraphicsPath ip = GlassUi.Round(iconRect, 15f))
            using (LinearGradientBrush ib = new LinearGradientBrush(iconRect,
                Color.FromArgb(245, GlassUi.Current.Primary), Color.FromArgb(240, GlassUi.Current.PrimarySecond), 60f))
                g.FillPath(ib, ip);
            IconPainter.DrawDeviceForName(g, new RectangleF(iconRect.X + 8f, iconRect.Y + 8f, 30f, 30f),
                DeviceKind.Headset, _displayName, Color.White, 1.9f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString(_displayName + " · 设备设置", _fTitle, tb, new PointF(82f, 16f));
            using (SolidBrush sb = new SolidBrush(Muted))
                g.DrawString("西伯利亚 XIBERIA · 型号识别 / 官方驱动匹配 / Windows 原生音频控制", _fSub, sb, new PointF(83f, 46f));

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

        private void DrawCardHeader(Graphics g, RectangleF card, string title, string right, Color? rightColor)
        {
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString(title, _fH2, tb, new PointF(card.X + 18f, card.Y + 12f));
            if (!string.IsNullOrEmpty(right))
            {
                using (StringFormat rf = new StringFormat())
                {
                    rf.Alignment = StringAlignment.Far;
                    rf.LineAlignment = StringAlignment.Center;
                    rf.Trimming = StringTrimming.EllipsisCharacter;
                    rf.FormatFlags = StringFormatFlags.NoWrap;
                    Color c = rightColor.HasValue ? rightColor.Value : Color.FromArgb(228, 71, 85, 105);
                    using (SolidBrush rb = new SolidBrush(c))
                        g.DrawString(right, _fSmall, rb, new RectangleF(card.X + 150f, card.Y + 13f, card.Width - 168f, 22f), rf);
                }
            }
        }

        private void DrawModelCard(Graphics g)
        {
            RectangleF card = CardModel;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            string right = _model != null && !_model.Generic ? "已按型号 / 硬件 ID 匹配" : "品牌已识别 · 等待确认型号";
            DrawCardHeader(g, card, "型号与官方适配", right, _model != null && !_model.Generic ? Green : Amber);
            using (SolidBrush mb = new SolidBrush(SoftInk))
                g.DrawString(_displayName, _fModel, mb, new PointF(card.X + 18f, card.Y + 38f));

            string idText = string.IsNullOrEmpty(_vidPid) ? (_model != null && _model.HardwareIds.Length > 0 ? _model.HardwareIds : "系统未提供硬件 ID") : _vidPid;
            string caps = _model != null ? _model.Capabilities : "";
            string line2 = "硬件 ID " + idText + " · " + (_model != null ? _model.ShortDriverLabel : "未匹配型号");
            using (SolidBrush lb = new SolidBrush(Color.FromArgb(235, 51, 65, 85)))
                g.DrawString(line2, _fSmallB, lb, new PointF(card.X + 18f, card.Y + 65f));
            string line3 = _model != null ? _model.DriverStatus : "请打开官方驱动页核对版本";
            DrawWrapped(g, line3, card.X + 18f, card.Y + 86f, card.Width - 36f, 32f, _fSmall, Color.FromArgb(230, 71, 85, 105));
        }

        private void DrawOutputCard(Graphics g)
        {
            RectangleF card = CardOut;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            string right = _outIsDefault ? "当前默认播放设备" : (_outDev != null ? "可设为默认播放设备" : "等待播放端点");
            DrawCardHeader(g, card, "播放控制", right, _outIsDefault ? Green : (Color?)null);

            string val = _outValue < 0 ? "--" : _outMuted ? (_outValue + "% · 已静音") : (_outValue + "%");
            Color vc = !OutReady || _outValue < 0 ? Color.FromArgb(255, 148, 163, 184) : (_outMuted ? Amber : AccentDeep);
            using (SolidBrush vb = new SolidBrush(vc))
                g.DrawString(val, _fBig, vb, new PointF(card.X + 18f, card.Y + 36f));

            string sub = _outError.Length > 0 ? _outError : (!string.IsNullOrEmpty(_outEndpoint) ? "播放端点：" + _outEndpoint : "正在检测播放端点（扬声器）…");
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(225, 71, 85, 105)))
                g.DrawString(sub, _fSmall, sb, new PointF(card.X + 18f, card.Y + 72f));
            DrawSlider(g, OutTrack, _outValue, _outMuted, OutReady, _dragOut || _hoverKey == "outslider");

            DrawActionButton(g, OutBtnMute, _outMuted ? "取消播放静音" : "静音播放", "outmute", !OutReady || _outValue < 0, _outMuted);
            string defLabel = _outIsDefault ? "已是默认播放设备" : "设为默认播放设备";
            DrawActionButton(g, OutBtnDefault, defLabel, "outdefault", !OutReady || _outIsDefault, false);
        }

        private void DrawMicCard(Graphics g)
        {
            RectangleF card = CardMic;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            string right = _micIsDefault ? "当前默认麦克风" : (_micDev != null ? "可设为默认麦克风" : "等待麦克风端点");
            DrawCardHeader(g, card, "麦克风控制", right, _micIsDefault ? Green : (Color?)null);

            string val = _micValue < 0 ? "--" : _micMuted ? (_micValue + "% · 麦克风已静音") : (_micValue + "%");
            Color vc = !MicReady || _micValue < 0 ? Color.FromArgb(255, 148, 163, 184) : (_micMuted ? Amber : AccentDeep);
            using (SolidBrush vb = new SolidBrush(vc))
                g.DrawString(val, _fBig, vb, new PointF(card.X + 18f, card.Y + 36f));

            string sub = _micError.Length > 0 ? _micError : (!string.IsNullOrEmpty(_micEndpoint) ? "录音端点：" + _micEndpoint : "正在检测麦克风（录音）端点…");
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(225, 71, 85, 105)))
                g.DrawString(sub, _fSmall, sb, new PointF(card.X + 18f, card.Y + 72f));
            DrawSlider(g, MicTrack, _micValue, _micMuted, MicReady, _dragMic || _hoverKey == "micslider");

            DrawActionButton(g, MicBtnMute, _micMuted ? "取消麦克风静音" : "静音麦克风", "micmute", !MicReady || _micValue < 0, _micMuted);
            string defLabel = _micIsDefault ? "已是默认麦克风" : "设为默认麦克风";
            DrawActionButton(g, MicBtnDefault, defLabel, "micdefault", !MicReady || _micIsDefault, false);
        }

        private void DrawSlider(Graphics g, RectangleF track, int value, bool muted, bool ready, bool active)
        {
            float radius = track.Height / 2f;
            using (GraphicsPath tp = GlassUi.Round(track, radius))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(42, 100, 116, 139)))
                g.FillPath(tb, tp);
            if (ready && value >= 0)
            {
                float ratio = Math.Max(0f, Math.Min(1f, value / 100f));
                if (ratio > 0f)
                {
                    RectangleF fill = new RectangleF(track.X, track.Y, Math.Max(track.Height, track.Width * ratio), track.Height);
                    using (GraphicsPath fp = GlassUi.Round(fill, radius))
                    using (SolidBrush fb = new SolidBrush(muted ? Color.FromArgb(255, 251, 191, 36) : Accent))
                        g.FillPath(fb, fp);
                }
                float kx = track.X + track.Width * ratio;
                float ky = track.Y + track.Height / 2f;
                float kr = active ? 10f : 9f;
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(35, 15, 23, 42)))
                    g.FillEllipse(shadow, kx - kr - 0.5f, ky - kr + 1.7f, kr * 2f + 1f, kr * 2f + 1f);
                using (SolidBrush kb = new SolidBrush(Color.White))
                    g.FillEllipse(kb, kx - kr, ky - kr, kr * 2f, kr * 2f);
                using (Pen kp = new Pen(active ? AccentDeep : Color.FromArgb(180, Accent), 2.2f))
                    g.DrawEllipse(kp, kx - kr, ky - kr, kr * 2f, kr * 2f);
            }
        }

        private void DrawActionButton(Graphics g, RectangleF r, string text, string key, bool enabled, bool primary)
        {
            bool hover = enabled && _hoverKey == key;
            bool pressed = enabled && _pressedKey == key;
            RectangleF rr = new RectangleF(r.X, r.Y + (pressed ? 1.5f : 0f), r.Width, r.Height);
            GlassUi.DrawGlassButton(g, rr, text, _fButton, hover, pressed, primary, false, enabled, hover ? 1f : 0f);
        }

        private void DrawDriverCard(Graphics g)
        {
            RectangleF card = CardDriver;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawCardHeader(g, card, "官方驱动与下载", "西伯利亚插件 xiberia-brand v1.0.3 已加载", _model != null && !_model.Generic ? Green : Amber);
            string driverName = _model != null ? _model.DriverName : "请按具体型号选择官方驱动";
            using (SolidBrush db = new SolidBrush(SoftDeepText()))
                g.DrawString(driverName, _fH3, db, new PointF(card.X + 18f, card.Y + 40f));

            string detail;
            string hint;
            bool progress = false;
            if (IsXHubPolicy)
            {
                if (_download.IsDone)
                {
                    detail = "已完成自动下载并通过 PE / 产品信息校验 · XIBERIA X HUB " + _download.Version;
                    hint = "掌外只从西伯利亚官网下载安装包并校验，不静默安装系统驱动；请点击“运行官方安装程序”，按 Windows 提示授权、安装并按官方说明重启。";
                }
                else if (_download.IsRunning)
                {
                    progress = true;
                    detail = _download.Status == "resolving" ? "正在解析西伯利亚官网当期的官方下载地址…" : ("正在自动下载官方 X HUB " + _download.Version + " · " + _download.ProgressPercent + "%");
                    hint = "下载由掌外后台完成，可关闭本页继续使用；安装包会保存在 data\\drivers\\xiberia，下载完成并通过校验后才会提供运行入口。";
                }
                else if (_download.Status == "failed")
                {
                    detail = "自动下载未完成：" + (string.IsNullOrEmpty(_download.Error) ? "请检查网络连接后重试" : _download.Error);
                    hint = "可以点击“重试下载官方驱动”；如果官网临时不可达，掌外会优先复用本机已校验过的官方安装包，不会执行来源不明的文件。";
                }
                else
                {
                    detail = "等待后台自动下载官方 XIBERIA X HUB 安装包…";
                    hint = "型号已按官方 X HUB 支持列表匹配；掌外会自动下载并校验官方安装包，安装与重启由你确认。";
                }
            }
            else if (_model != null && _model.Policy == XiberiaDriverPolicy.PlugAndPlay)
            {
                detail = "官方标准版 / 进阶版采用 Windows USB Audio 即插即用，无需安装 X HUB 或旧版 7.1 驱动";
                hint = "官方说明：标准版 / 进阶版 K03S 免驱，只有 7.1 无线等版本才需要早期驱动。本页不下载无用的 300 MB 安装包，更不会把错误驱动装到这只耳机上。";
            }
            else if (_model != null && _model.Policy == XiberiaDriverPolicy.LegacyAudioCenter)
            {
                detail = "该版本对应官方旧版 USB Gaming Headset 7.1 驱动，不等同于 X HUB 型号";
                hint = "官方旧版安装包可能已更新或下架，请从“其他驱动下载”页面核对文件名后手动安装；本页只对 X HUB 支持型号自动下载安装包。";
            }
            else
            {
                detail = "尚未确认具体型号版本，掌外不会猜测或强装不适用的驱动";
                hint = "请对照包装或机身标签确认是标准版、K03S 超竞版、V2 Pro、无线 7.1 还是 X HUB 新型号；也可直接从官方驱动页下载。";
            }

            using (SolidBrush lb = new SolidBrush(Color.FromArgb(235, 51, 65, 85)))
                g.DrawString(detail, _fSmallB, lb, new RectangleF(card.X + 18f, card.Y + 68f, card.Width - 36f, 24f));

            if (progress)
            {
                RectangleF bar = new RectangleF(card.X + 18f, card.Y + 96f, card.Width - 104f, 8f);
                using (GraphicsPath bp = GlassUi.Round(bar, 4f))
                using (SolidBrush bb = new SolidBrush(Color.FromArgb(40, 100, 116, 139)))
                    g.FillPath(bb, bp);
                int pct = Math.Max(0, Math.Min(100, _download.ProgressPercent));
                if (pct > 0)
                {
                    RectangleF fill = new RectangleF(bar.X, bar.Y, Math.Max(8f, bar.Width * pct / 100f), bar.Height);
                    using (GraphicsPath fp = GlassUi.Round(fill, 4f))
                    using (SolidBrush fb = new SolidBrush(Accent))
                        g.FillPath(fb, fp);
                }
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Far;
                    sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush pb = new SolidBrush(AccentDeep))
                        g.DrawString(pct + "%", _fSmallB, pb, new RectangleF(card.X + card.Width - 86f, card.Y + 87f, 68f, 24f), sf);
                }
            }
            DrawWrapped(g, hint, card.X + 18f, card.Y + 116f, card.Width - 36f, 70f, _fSmall, Color.FromArgb(225, 71, 85, 105));

            for (int i = 0; i < 4; i++)
            {
                bool enabled = DriverButtonEnabled(i);
                string key = DriverButtonKey(i);
                DrawActionButton(g, DriverBtn(i), DriverButtonLabel(i), key, enabled, DriverButtonPrimary(i));
            }
        }

        private static Color SoftDeepText() { return Color.FromArgb(255, 30, 41, 59); }

        private static void DrawWrapped(Graphics g, string text, float x, float y, float w, float h, Font font, Color color)
        {
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.Character;
                sf.FormatFlags = StringFormatFlags.LineLimit;
                using (SolidBrush b = new SolidBrush(color))
                    g.DrawString(text ?? "", font, b, new RectangleF(x, y, w, h), sf);
            }
        }
    }
}
