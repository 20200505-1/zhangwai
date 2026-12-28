using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// AirPods H2 设备设置页（v18.23 深度适配 Gumko/airpods-native-win 协议）：
    /// 固定页头 + 可滚动多卡片：分项电量（AAP 1% 精度）、佩戴与连接、聆听模式 + 自适应噪声等级、
    /// H2 智能功能（对话感知 / 个性化音量 / 单耳降噪 / 滑动调音量 / 充电盒提示音 / 提示音音量）、
    /// 耳机柄与提示音（麦克风侧 / 连按速度 / 按住时长 / 长按循环模式）、设备信息与重命名、AAP 通道与诊断。
    /// 所有控制命令经 IAirPodsAapChannel 下发；聆听模式等待耳机真实回报确认，其余 H2 设置按协议静默生效并即时镜像到界面；未连接或型号不支持时如实禁用并提示。
    /// </summary>
    public sealed class AirPodsForm : Form
    {
        private const float W = 640f;
        private const float H = 780f;
        private const float ViewTop = 76f;
        private const float StatusH = 46f;
        private const double NonLatestSeconds = 20.0;
        private const string PipeDisplay = @"\\.\pipe\zw-airpods-v1";

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private readonly string _deviceName;
        private readonly Func<DeviceState> _liveProvider;
        private readonly int _pid;

        // BLE 快照（来自 AppState 的实时同步）
        private int _left, _right, _case;
        private bool _inCase, _leftInCase, _rightInCase, _leftChg, _rightChg, _caseChg, _hasTimestamp;
        private DateTime _updatedLocal;

        // H2 会话状态
        private IAirPodsAapChannel _channel;
        private bool _simulated;
        private AirPodsH2State _state = new AirPodsH2State();
        private string _stateSig = "";
        private DateTime _stateUpdatedLocal = DateTime.MinValue;

        private bool _available;
        private bool _connected;
        private bool _busy;
        private bool _opBusy;
        private bool _engineActionBusy;
        private string _engineBusyNote = "";
        private bool _pluginAutoAttempted;
        private AirPodsEngineStatus _engineStatus;
        private string _engineError = "";
        private string _status = "未启用 AirPods 控制：点击「启用 AirPods 控制」并确认蓝牙接管提示";
        private string _statusKind = "info";
        private bool _showDiag;
        private bool _lastInCase;
        private bool _lastEarWorn;
        private DateTime _nextAutoDetectUtc = DateTime.MinValue;
        private DateTime _nextAudioReconnectUtc = DateTime.MinValue;
        private bool _audioReconnectBusy;
        private int _audioReconnectAttempts;
        // v18.38.7：AirPods 音频路由状态（A2DP 端点是否活动、Windows 默认输出是否指向它、是否自动切换过默认输出）
        private bool _audioRouteSessionReady;
        private DateTime _nextAudioRouteCheckUtc = DateTime.MinValue;
        private bool _airpodsEndpointActive;
        private bool _airpodsIsDefaultOutput;
        private bool _autoSwitchDefaultDone;
        private bool _autoSwitchedDefaultOutput;
        private bool _audioDefaultSwitchBusy;
        private DateTime _nextDefaultSwitchUtc = DateTime.MinValue;
        private string _airpodsEndpointId = "";
        private string _airpodsEndpointName = "";
        private string _savedDefaultOutputId = "";
        private string _savedDefaultOutputName = "";
        private string _savedDefaultOutputBtAddr = "";
        private string _audioRouteSig = "";
        private string _audioSwitchError = "";
        // v18.26：当前设置页对应的 AirPods 经典蓝牙地址（来自主界面卡片 key btcon:XXXX），避免多副 AirPods 选错设备
        private string _targetBtAddr = "";
        // v18.37：直连引擎状态（后台刷新，含引擎是否在线、适配器、AirPods、usbip 组件、接管许可），不阻塞 UI
        private DateTime _engineStatusAt = DateTime.MinValue;
        private bool _engineStatusRefreshing;

        // 交互
        private string _hoverKey = "";
        private string _pressedKey = "";
        private string _dragKey = "";
        private int _dragVal;
        private bool _draggingWindow;
        private Point _dragOffset;
        private float _animClock;
        private DateTime _swStart = DateTime.UtcNow;
        private double _lastTickMs = -1;
        private double _lastSyncMs = -1;
        private Bitmap _wall;
        private readonly System.Windows.Forms.Timer _animTimer;
        private readonly Dictionary<string, RectangleF> _hits = new Dictionary<string, RectangleF>();
        private readonly Dictionary<string, RectangleF> _sliderRects = new Dictionary<string, RectangleF>();

        // 滚动
        private float _scrollY;
        private float _targetScrollY;
        private float _contentH = 1680f;
        private RectangleF _cControl, _cBat, _cWear, _cMode, _cSmart, _cStem, _cInfo, _cDiag;

        // 字体
        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 13.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fH2 = new Font("Microsoft YaHei UI", 10.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmallB = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBig = new Font("Segoe UI", 17.0f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fMode = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fRow = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fRowSub = new Font("Microsoft YaHei UI", 8.0f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fChip = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold, GraphicsUnit.Point);

        private sealed class ToggleDef
        {
            public string Label;
            public string Sub;
            public int Opcode;
            public ToggleDef(string label, string sub, int opcode) { Label = label; Sub = sub; Opcode = opcode; }
        }

        private static readonly ToggleDef[] ToggleDefs = new ToggleDef[]
        {
            new ToggleDef("对话感知", "说话时自动压低媒体音量并突出人声", 0x28),
            new ToggleDef("个性化音量", "根据环境与聆听习惯自动调整媒体音量", 0x26),
            new ToggleDef("单耳降噪", "仅佩戴一只耳机时也启用降噪", 0x1B),
            new ToggleDef("滑动调音量", "在耳机柄上上下滑动调节音量", 0x25),
            new ToggleDef("充电盒提示音", "充电盒播放充电 / 低电量等提示音", 0x31)
        };

        public AirPodsForm(string deviceName, DeviceState d) : this(deviceName, d, null) { }

        public AirPodsForm(string deviceName, DeviceState d, Func<DeviceState> liveProvider)
        {
            _deviceName = string.IsNullOrEmpty(deviceName) ? "Apple AirPods Pro 2" : deviceName.Trim();
            _liveProvider = liveProvider;
            _pid = (d != null && d.ApplePid > 0) ? d.ApplePid : AirPodsModels.MatchPidByName(_deviceName);
            _state.ProductId = _pid;
            _state.Caps = AirPodsModels.Caps(_pid);
            ApplyBatteryState(d);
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
            try { _wall = GlassUi.LoadBackdropBlur(96, 92); } catch { _wall = null; }
            LayoutCards();
            _animTimer = new System.Windows.Forms.Timer();
            _animTimer.Interval = 40;
            _animTimer.Tick += delegate
            {
                double ms = (DateTime.UtcNow - _swStart).TotalMilliseconds;
                if (_lastTickMs >= 0) _animClock += (float)((ms - _lastTickMs) / 1000.0);
                _lastTickMs = ms;
                if (_liveProvider != null && (_lastSyncMs < 0 || ms - _lastSyncMs >= 250.0))
                {
                    _lastSyncMs = ms;
                    SyncLiveState();
                }
                TickChannel();
                if (Math.Abs(_scrollY - _targetScrollY) > 0.25f)
                {
                    _scrollY += (_targetScrollY - _scrollY) * 0.3f;
                    if (Math.Abs(_scrollY - _targetScrollY) < 0.4f) _scrollY = _targetScrollY;
                }
                Invalidate();
            };
            _animTimer.Start();
        }

        /// <summary>注入预设通道（离线模拟器用于 <c>--airpodsform</c> / <c>--airpodsshot</c> / <c>--demo-airpods-h2</c> 预览）。</summary>
        public AirPodsForm(string deviceName, DeviceState d, Func<DeviceState> liveProvider, IAirPodsAapChannel presetChannel)
            : this(deviceName, d, liveProvider)
        {
            if (presetChannel != null)
            {
                _channel = presetChannel;
                _simulated = presetChannel.IsSimulated;
                _state = presetChannel.State;
                if (_state.ProductId == 0 && _pid != 0)
                {
                    _state.ProductId = _pid;
                    _state.Caps = AirPodsModels.Caps(_pid);
                }
                _available = true;
                _connected = presetChannel.AapConnected;
                _stateUpdatedLocal = DateTime.Now;
                _statusKind = "ok";
                _status = _simulated
                    ? "离线演示模式：" + _state.Caps.ChineseName + "（演示数据，不访问真实耳机）"
                    : "已连接，可以开始控制 AirPods";
                _stateSig = BuildStateSig(_state);
                RefreshFlags();
                _lastInCase = _inCase;
            }
        }

        public bool IsBusy { get { return _busy || _opBusy || _engineActionBusy; } }
        public bool IsSimulated { get { return _simulated; } }
        /// <summary>截图预览用：直接滚到底部诊断卡片（不在用户交互中调用）。</summary>
        public void PreviewScrollToBottom()
        {
            _targetScrollY = Math.Max(0f, _contentH - ViewH);
            _scrollY = _targetScrollY;
            Invalidate();
        }
        /// <summary>截图预览用：展开高级诊断并滚到底部（不在用户交互中调用）。</summary>
        public void PreviewShowDiag()
        {
            _showDiag = true;
            LayoutCards();
            _targetScrollY = Math.Max(0f, _contentH - ViewH);
            _scrollY = _targetScrollY;
            Invalidate();
        }
        internal AirPodsEngineStatus EngineStatusSnapshot { get { return _engineStatus; } }
        internal AirPodsH2State H2State { get { return _state != null ? _state.Clone() : null; } }
        internal string StatusText { get { return _status ?? ""; } }
        internal string StatusKind { get { return _statusKind ?? ""; } }

        private float ViewH { get { return H - ViewTop - StatusH; } }

        private void LayoutCards()
        {
            float x = 26f, w = W - 52f, y = 0f, gap = 12f;
            _cControl = new RectangleF(x, y, w, 112f); y += 112f + gap;
            _cBat = new RectangleF(x, y, w, 118f); y += 118f + gap;
            _cWear = new RectangleF(x, y, w, 92f); y += 92f + gap;
            _cMode = new RectangleF(x, y, w, 244f); y += 244f + gap;
            _cSmart = new RectangleF(x, y, w, 332f); y += 332f + gap;
            _cStem = new RectangleF(x, y, w, 290f); y += 290f + gap;
            _cInfo = new RectangleF(x, y, w, 212f); y += 212f + gap;
            if (_showDiag)
            {
                _cDiag = new RectangleF(x, y, w, 300f); y += 300f + gap;
            }
            else
            {
                _cDiag = new RectangleF(x, y, w, 0f);
            }
            _contentH = y + 6f;
        }

        // ───────────────────────── BLE 快照 / 实时同步 ─────────────────────────

        private void ApplyBatteryState(DeviceState d)
        {
            if (d == null) return;
            CaptureTargetAddress(d);
            bool hasParts = d.HasParts && (d.LeftPercent >= 0 || d.RightPercent >= 0 || d.CasePercent >= 0);
            if (!hasParts) return;
            _left = d.LeftPercent; _right = d.RightPercent; _case = d.CasePercent;
            bool anyFlag = d.LeftInCase || d.RightInCase;
            _leftInCase = d.LeftInCase || (!anyFlag && d.HeadsetInCase);
            _rightInCase = d.RightInCase || (!anyFlag && d.HeadsetInCase);
            _inCase = _leftInCase && _rightInCase;
            _leftChg = d.LeftCharging; _rightChg = d.RightCharging; _caseChg = d.CaseCharging;
            _hasTimestamp = d.UpdatedUtc > new DateTime(2020, 1, 1);
            if (_hasTimestamp) _updatedLocal = d.UpdatedUtc.ToLocalTime();
        }

        private void CaptureTargetAddress(DeviceState d)
        {
            if (d == null || string.IsNullOrEmpty(d.Key)) return;
            if (!d.Key.StartsWith("btcon:", StringComparison.OrdinalIgnoreCase)) return;
            string a = d.Key.Substring(6).Trim();
            if (a.Length != 12) return;
            for (int i = 0; i < a.Length; i++)
            {
                char c = a[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return;
            }
            _targetBtAddr = a.ToUpperInvariant();
        }

        internal void SyncLiveState()
        {
            if (_liveProvider == null) return;
            DeviceState d = null;
            try { d = _liveProvider(); } catch { }
            if (d != null) ApplyBatteryState(d);
        }

        internal string LiveDebugSignature
        {
            get
            {
                return "L" + _left + "/R" + _right + "/C" + _case + "/inCase=" + (_inCase ? "1" : "0")
                    + "/flags=" + (_leftInCase ? "1" : "0") + (_rightInCase ? "1" : "0")
                    + "/chg=" + (_leftChg ? "1" : "0") + (_rightChg ? "1" : "0") + (_caseChg ? "1" : "0")
                    + "/head=" + BatteryHeaderRight();
            }
        }

        private static string BuildStateSig(AirPodsH2State s)
        {
            if (s == null) return "";
            return s.LeftBattery + "," + s.RightBattery + "," + s.CaseBattery + ","
                + s.LeftStatus + "," + s.RightStatus + "," + s.CaseStatus + ","
                + s.LeftLive + "," + s.RightLive + "," + s.CaseLive + ","
                + s.LeftEar + "," + s.RightEar + "," + s.PrimaryIsLeft + "," + s.HasPrimary + ","
                + s.ListeningMode + "," + s.CycleMask + "," + s.ClickSpeed + "," + s.HoldDuration + ","
                + s.ToneVolume + "," + s.CaseSounds + "," + s.ConversationAwareness + "," + s.ConversationSpeaking + ","
                + s.PersonalizedVolume + "," + s.AdaptiveNoiseLevel + "," + s.OneBudAnc + "," + s.SwipeVolume + ","
                + s.MicMode + "," + s.DeviceName + "," + s.ModelNumber + "," + s.Firmware + ","
                + s.CaseSerial + "," + s.LeftSerial + "," + s.RightSerial + "," + s.MetadataSeen + "," + s.SettingsBurstSeen;
        }

        private void RefreshFlags()
        {
            IAirPodsAapChannel ch = _channel;
            if (ch == null) return;
            bool svc, conn;
            try { svc = ch.ServiceOnline; conn = ch.AapConnected; } catch { return; }
            _available = svc;
            _connected = svc && conn;
        }

        // ── v18.35 佩戴 / 盒内状态辅助（来自 AAP 0x06 实时佩戴回报）──

        private bool EarInfoKnown
        {
            get
            {
                AirPodsH2State s = _state;
                if (s == null) return false;
                return s.LeftEar != (int)AirPodsEarState.Unknown || s.RightEar != (int)AirPodsEarState.Unknown;
            }
        }

        private bool AnyEarWorn
        {
            get
            {
                AirPodsH2State s = _state;
                if (s == null) return false;
                return s.LeftEar == (int)AirPodsEarState.InEar || s.RightEar == (int)AirPodsEarState.InEar;
            }
        }

        private bool BothEarsInCase
        {
            get
            {
                AirPodsH2State s = _state;
                if (s == null) return false;
                return s.LeftEar == (int)AirPodsEarState.InCase && s.RightEar == (int)AirPodsEarState.InCase;
            }
        }

        private bool EarsInCaseNow
        {
            get
            {
                // AAP 0x06 佩戴回报是实时真值；BLE 广播快照可能滞后（耳机取出后仍残留“盒内”），
                // 只要已经收到 AAP 佩戴状态就只信 AAP，避免把已佩戴的耳机误判成在盒内而拦住模式切换。
                if (EarInfoKnown) return BothEarsInCase;
                return _inCase;
            }
        }

        /// <summary>聆听模式 / 自适应噪声等级只有在至少一只耳机在耳时才可用；耳状态未知时不阻断（交给耳机自己判断）。</summary>
        private bool CanSwitchModeNow
        {
            get { return _simulated || !EarInfoKnown || AnyEarWorn; }
        }

        private string WornRequiredHint(string action)
        {
            return (EarsInCaseNow ? "耳机在充电盒中" : "耳机当前未在耳") + "：请先取出并佩戴耳机，再" + action;
        }

        private void TickChannel()
        {
            IAirPodsAapChannel ch = _channel;
            if (ch == null)
            {
                // v18.37：只自动接入已经在运行的直连引擎（引擎由用户确认后启动）；未运行时后台刷新状态并显示“未启用控制”，
                // 绝不会静默接管蓝牙适配器。
                if (_simulated || _busy || _engineActionBusy) return;
                if (DateTime.UtcNow >= _nextAutoDetectUtc)
                {
                    _nextAutoDetectUtc = DateTime.UtcNow.AddMilliseconds(900);
                    if (AirPodsAapBridge.IsPipePresent()) BeginConnectExisting(false);
                    else RefreshEngineStatusAsync(false);
                }
                return;
            }
            // 通道存活看读线程维护的 ServiceOnline（管道断开 / 引擎退出时读线程会置 false）。
            if (!_simulated && !ch.ServiceOnline)
            {
                try { ch.Dispose(); } catch { }
                _channel = null;
                _available = false;
                _connected = false;
                ResetAudioRouteState();
                _statusKind = "info";
                _status = "AirPods 控制管道已断开：正在确认引擎状态并还原原厂蓝牙驱动…";
                _nextAutoDetectUtc = DateTime.UtcNow.AddMilliseconds(800);
                _engineStatusAt = DateTime.MinValue;
                RefreshEngineStatusAsync(false);
                Invalidate();
                return;
            }
            try { ch.Tick(); } catch { }
            AirPodsH2State st = null;
            try { st = ch.State; } catch { }
            if (st != null)
            {
                string sig = BuildStateSig(st);
                if (sig != _stateSig)
                {
                    _stateSig = sig;
                    _state = st;
                    _stateUpdatedLocal = DateTime.Now;
                }
            }
            bool wasConnected = _connected;
            if (ch.IsSimulated) _available = true;
            else RefreshFlags();
            if (!_simulated)
            {
                // 根据连接态变化给出直白、不打扰的自动状态
                IAirPodsAapChannel c2 = _channel;
                bool nowConn = c2 != null && c2.ServiceOnline && c2.AapConnected;
                // v18.38.7：不再只在 AAP 未建立时回连音频；A2DP 播放端点独立巡检，
                // 即使 AAP 已连接，只要 Windows 端 AirPods 播放端点没上线或不是默认输出，就自动回连并切默认输出。
                TickAudioRoute();
                if (wasConnected && !nowConn)
                {
                    _nextAudioReconnectUtc = DateTime.MinValue;
                    _statusKind = "info";
                    _status = _inCase ? "耳机已放回充电盒：控制暂停，取出后自动重新连接" : "AirPods 连接已断开：正在自动重新连接…";
                }
                else if (!wasConnected && nowConn)
                {
                    if (EarsInCaseNow)
                    {
                        _statusKind = "info";
                        _status = "控制通道已连接 · 耳机在充电盒中，取出并佩戴后即可控制";
                    }
                    else if (EarInfoKnown && !AnyEarWorn)
                    {
                        _statusKind = "info";
                        _status = "控制通道已连接 · 耳机未在耳，佩戴后即可切换降噪 / 通透";
                    }
                    else
                    {
                        _statusKind = "ok";
                        _status = "已连接，可以开始控制 AirPods";
                    }
                }
                else if (!nowConn && !_busy && !_opBusy && _statusKind == "info" && _lastInCase != _inCase)
                {
                    _status = _inCase ? "耳机在充电盒中：取出左右耳后会自动连接" : "正在等待 AirPods 连接：请确认耳机已取出并在 Windows 蓝牙中连接";
                }
                _lastInCase = _inCase;
                _connected = nowConn;
                _available = c2 != null && c2.ServiceOnline;
                // v18.35：耳机从盒内/未佩戴变为在耳时，立即重新声明连接所有权（OwnsConnection），
                // 把音频与控制权从手机等其它设备抢回本机，保证随后的降噪/通透切换真正作用于当前播放。
                bool nowWorn = nowConn && !_simulated && AnyEarWorn;
                if (nowWorn && !_lastEarWorn && c2 != null)
                {
                    try { c2.ClaimConnection(); } catch { }
                }
                _lastEarWorn = nowWorn;
                // v18.35：连接建立瞬间 0x06 佩戴回报可能还没到，底部会先显示绿色“已连接，可以开始控制”；
                // 一旦佩戴/盒内状态到达，立刻把自动提示同步成真实状态，避免“在盒内却显示可以控制”的矛盾。
                if (nowConn)
                {
                    bool inCaseNow = EarsInCaseNow;
                    bool notWornNow = EarInfoKnown && !AnyEarWorn;
                    bool autoConnected = _status == "已连接，可以开始控制 AirPods"
                        || _status.StartsWith("AAP 控制通道已连接")
                        || _status.StartsWith("控制通道已连接");
                    if (inCaseNow && autoConnected && _statusKind != "err")
                    {
                        _statusKind = "info";
                        _status = "控制通道已连接 · 耳机在充电盒中，取出并佩戴后即可控制";
                    }
                    else if (!inCaseNow && notWornNow && autoConnected && _statusKind != "err")
                    {
                        _statusKind = "info";
                        _status = "控制通道已连接 · 耳机未在耳，佩戴后即可切换降噪 / 通透";
                    }
                    else if (!inCaseNow && !notWornNow && autoConnected && _statusKind != "err")
                    {
                        _statusKind = "ok";
                        _status = "已连接并正在佩戴，可以切换降噪 / 通透 / 自适应";
                    }
                }
            }
            // 已连接状态下若遇到临时空快照不再回退
        }

        // ───────────────────────── 检测与控制 ─────────────────────────

        private void SetStatusOnUi(string kind, string text)
        {
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (IsDisposed) return;
                    _statusKind = kind;
                    _status = text;
                    Invalidate();
                });
            }
            catch { }
        }

        // ───────────────────────── v18.37：自研直连引擎状态与蓝牙接管确认 ─────────────────────────

        /// <summary>后台刷新直连引擎状态（带缓存，不阻塞 UI 线程；引擎为 GUI 子系统，隐藏子进程查询，无黑框）。</summary>
        private void RefreshEngineStatusAsync(bool force)
        {
            if (_engineStatusRefreshing) return;
            if (!force && (DateTime.UtcNow - _engineStatusAt).TotalMilliseconds < 1800) return;
            _engineStatusRefreshing = true;
            string addr = _targetBtAddr ?? "";
            Thread t = new Thread(delegate()
            {
                AirPodsEngineStatus st = null;
                try { st = AirPodsEngineManager.GetStatus(addr); }
                catch { }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _engineStatusRefreshing = false;
                        _engineStatusAt = DateTime.UtcNow;
                        if (IsDisposed) return;
                        if (st != null) _engineStatus = st;
                        // v18.38：识别到 AirPods 但还没装控制插件时，自动后台联机下载安装（只装插件，不动蓝牙）。
                        MaybeAutoFetchPlugin(st);
                        Invalidate();
                    });
                }
                catch { _engineStatusRefreshing = false; }
            });
            t.IsBackground = true;
            t.Name = "AirPodsEngineStatus";
            t.Start();
        }

        /// <summary>v18.38：后台自动下载 apple-airpods 插件（不接管蓝牙）；每页只自动尝试一次，失败可点「重新检测」重试。</summary>
        private void MaybeAutoFetchPlugin(AirPodsEngineStatus st)
        {
            if (_simulated || st == null || st.EnginePresent) return;
            if (_pluginAutoAttempted || _busy || _engineActionBusy) return;
            _pluginAutoAttempted = true;
            BeginPluginDownload(false);
        }

        /// <summary>
        /// v18.38：联机下载安装 apple-airpods 插件（约 0.3 MB 压缩包，远程索引优先、失败回退随包仓库）。
        /// continueEnable=true：安装完成后继续用户刚才的「启用 AirPods 控制」流程（仍会弹出蓝牙接管确认）。
        /// </summary>
        private void BeginPluginDownload(bool continueEnable)
        {
            if (_simulated || _busy || _engineActionBusy) return;
            _pluginAutoAttempted = true;
            _engineActionBusy = true;
            _engineBusyNote = "正在联机下载 Apple AirPods 控制插件（约 0.3 MB，不会改动蓝牙）…";
            _statusKind = "info";
            _status = _engineBusyNote;
            Invalidate();
            Thread t = new Thread(delegate()
            {
                string pmsg = "";
                bool ok = false;
                try { ok = AirPodsEngineManager.EnsureEnginePlugin(45, out pmsg); }
                catch (Exception ex) { pmsg = ex.Message; }
                bool capturedOk = ok;
                string capturedMsg = pmsg ?? "";
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _engineActionBusy = false;
                        _engineBusyNote = "";
                        if (IsDisposed) return;
                        _engineStatusAt = DateTime.MinValue;
                        if (!capturedOk || !File.Exists(AirPodsEngineManager.EngineExePath))
                        {
                            _statusKind = "err";
                            _status = "Apple AirPods 控制插件下载失败：" + (string.IsNullOrEmpty(capturedMsg) ? "请检查网络连接后重试" : capturedMsg);
                            RefreshEngineStatusAsync(true);
                            Invalidate();
                            return;
                        }
                        _statusKind = "info";
                        _status = "Apple AirPods 控制插件已安装，正在读取状态…";
                        Invalidate();
                        RefreshEngineStatusAsync(true);
                        if (continueEnable) BeginDetect(true, false, false);
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Name = "AirPodsPluginDownload";
            t.Start();
        }

        private static bool EngineTakeoverActive(AirPodsEngineStatus st)
        {
            return st != null && (st.PipePresent || st.EngineRunning);
        }

        /// <summary>
        /// 每次准备接管蓝牙适配器前都必须调用：用明确的对话框说明“会动蓝牙、会短暂断开、如何恢复”，
        /// 只有用户点「是」才继续。已接管/正在接管时不重复弹。
        /// </summary>
        private bool ConfirmBluetoothTakeover(AirPodsEngineStatus st)
        {
            string adapter = (st != null && !string.IsNullOrEmpty(st.AdapterName)) ? st.AdapterName : "本机 USB 蓝牙适配器";
            string usbipLine = (st != null && !st.UsbipPresent)
                ? "· 检测到缺少官方签名的 usbip-win2 组件：将先从 GitHub 官方发布页下载约 25 MB 安装包到 " + AirPodsEngineManager.UsbipCacheDir + " 并自动安装（这一步会弹一次管理员授权；安装后自动清理安装包与调试符号）。\r\n"
                : "";
            string msg =
                "启用 AirPods 完整控制（降噪 / 通透 / 自适应 / 精准电量）需要临时接管蓝牙适配器：\r\n\r\n"
                + "· 将临时把 " + adapter + " 切换到 WinUSB，并由官方签名的 usbip-win2 在本机 127.0.0.1 重新挂回 Windows 蓝牙栈；\r\n"
                + "· 接管瞬间蓝牙会短暂断开约 5–15 秒，期间其它蓝牙设备（鼠标、键盘等）会短暂重连，之后恢复正常；\r\n"
                + "· 引擎只拦截这副 AirPods 的 Apple AAP 控制通道（L2CAP PSM 0x1001），其它蓝牙设备与 A2DP / HFP 音频原样透传；\r\n"
                + "· Secure Boot 可以保持开启：无需改 BIOS、无需测试签名、不安装常驻服务、不弹控制台窗口；\r\n"
                + "· 退出掌外、点击「停止并恢复蓝牙」或引擎异常时，都会自动还原原厂蓝牙驱动。\r\n"
                + usbipLine
                + "\r\n首次使用若需要初始化按需任务，可能弹出一次管理员授权；之后启停不再重复询问。\r\n\r\n确认现在启用 AirPods 控制吗？";
            try
            {
                return MessageBox.Show(this, msg, "启用 AirPods 控制 · 需要临时接管蓝牙", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            }
            catch { return false; }
        }

        /// <summary>返回阻止启用的原因；空串表示可以启用。</summary>
        private static string EngineBlockReason(AirPodsEngineStatus st)
        {
            if (st == null) return "正在读取 AirPods 控制插件状态，请稍候…";
            if (!st.EnginePresent) return "尚未安装 Apple AirPods 控制插件（apple-airpods）：点击「获取插件并启用控制」会自动联机下载安装，或点「重新检测」重试";
            if (string.IsNullOrEmpty(st.AdapterName)) return "未发现可用的 USB 蓝牙适配器（仅支持 USB 蓝牙，主板内置蓝牙无法走此通道）";
            if (string.IsNullOrEmpty(st.AirPodsName)) return "未发现已配对的 AirPods：请先把 AirPods 与 Windows 蓝牙配对并连接";
            if (!st.AirPodsConnected) return "这副 AirPods 当前未连接 Windows 蓝牙：请先取出耳机（不要放在充电盒）并在系统蓝牙中连接后再启用";
            if (!st.TakeoverAllowed && !string.IsNullOrEmpty(st.TakeoverReason)) return "当前环境不允许接管蓝牙：" + st.TakeoverReason;
            return "";
        }

        /// <summary>
        /// v18.37：探测 / 接入自研直连引擎（WinUSB + usbip-win2 + L2CAP 0x1001 AAP）。
        ///   * userAction=true（用户点击「启用 AirPods 控制」或「重新检测」）：尚未接管时先弹出明确的蓝牙接管确认；
        ///   * 自动检测只接入已经在运行的引擎（不会静默接管蓝牙）。
        /// </summary>
        private void BeginDetect(bool userAction, bool installUsbipFirst, bool allowAutoStart)
        {
            if (_busy) return;
            if (_simulated && _channel != null)
            {
                RefreshFlags();
                _statusKind = "ok";
                _status = "离线演示模式：" + _state.Caps.ChineseName + "（演示数据，不访问真实耳机）";
                Invalidate();
                return;
            }
            if (userAction && !_simulated)
            {
                AirPodsEngineStatus stNow = null;
                try { stNow = AirPodsEngineManager.GetStatus(_targetBtAddr ?? ""); } catch { }
                if (stNow != null) { _engineStatus = stNow; _engineStatusAt = DateTime.UtcNow; }
                if (stNow == null || !stNow.EnginePresent)
                {
                    // v18.38：识别到 AirPods 而本机尚未安装 apple-airpods 插件时，先联机下载安装，再自动继续启用流程。
                    _engineStatus = stNow;
                    _engineError = "";
                    BeginPluginDownload(true);
                    return;
                }
                if (EngineTakeoverActive(stNow))
                {
                    BeginConnectExisting(false);
                    return;
                }
                string block = EngineBlockReason(stNow);
                if (block.Length > 0)
                {
                    _statusKind = "err";
                    _status = "无法启用 AirPods 控制：" + block;
                    Invalidate();
                    return;
                }
                if (!ConfirmBluetoothTakeover(stNow))
                {
                    _statusKind = "info";
                    _status = "已取消启用 AirPods 控制：未动蓝牙适配器，原厂蓝牙驱动保持不变";
                    Invalidate();
                    return;
                }
                PrepareAudioRouteBeforeTakeover();
                BeginStartEngine();
                return;
            }
            if (!_simulated && !_engineActionBusy)
            {
                if (AirPodsAapBridge.IsPipePresent()) BeginConnectExisting(false);
                else RefreshEngineStatusAsync(false);
            }
        }

        private void BeginDetect(bool userAction) { BeginDetect(userAction, false, false); }

        private void BeginDetect(bool userAction, bool installUsbipFirst) { BeginDetect(userAction, installUsbipFirst, installUsbipFirst); }

        /// <summary>弹出确认后真正启动引擎：必要时安装 usbip-win2 → 经按需任务隐藏拉起引擎 → 等管道 → 握手。</summary>
        private void BeginStartEngine()
        {
            if (_busy || _engineActionBusy) return;
            _engineActionBusy = true;
            _engineBusyNote = "正在接管蓝牙适配器并启动 AirPods 直连引擎（约 5–15 秒，蓝牙会短暂重连）…";
            _statusKind = "info";
            _status = _engineBusyNote;
            Invalidate();
            string target = _targetBtAddr ?? "";
            int pid = _pid;
            Thread t = new Thread(delegate()
            {
                string errText = "";
                AirPodsAapBridge bridge = null;
                AirPodsControlResult r = null;
                try
                {
                    if (!File.Exists(AirPodsEngineManager.EngineExePath))
                    {
                        SetStatusOnUi("info", "正在联机下载 Apple AirPods 控制插件（约 0.3 MB，不会改动蓝牙）…");
                        string pmsg;
                        if (!AirPodsEngineManager.EnsureEnginePlugin(45, out pmsg))
                            errText = "获取 Apple AirPods 控制插件失败：" + (string.IsNullOrEmpty(pmsg) ? "请检查网络连接" : pmsg);
                    }
                    AirPodsEngineStatus st = errText.Length == 0 ? AirPodsEngineManager.GetStatus(target) : null;
                    string block = st == null ? "" : EngineBlockReason(st);
                    if (errText.Length == 0 && block.Length > 0) errText = block;
                    else if (errText.Length == 0)
                    {
                        if (!st.UsbipPresent)
                        {
                            SetStatusOnUi("info", "首次启用：正在下载并安装官方签名 usbip-win2 组件（约 25 MB，如下载较慢请稍候；弹出管理员授权请点「是」）…");
                            string imsg;
                            if (!AirPodsEngineManager.InstallUsbip(180000, out imsg)) errText = imsg;
                            else
                            {
                                st = AirPodsEngineManager.GetStatus(target);
                                if (!st.UsbipPresent) errText = "usbip-win2 安装后仍不可用：" + imsg;
                            }
                        }
                        if (errText.Length == 0)
                        {
                            string msg = "";
                            bool ok = st.PipePresent || st.EngineRunning || AirPodsEngineManager.StartAndWaitForPipe(45000, target, out msg);
                            if (!ok && !AirPodsAapBridge.IsPipePresent()) errText = msg;
                        }
                    }
                    if (errText.Length == 0)
                    {
                        SetStatusOnUi("info", "AirPods 直连引擎已上线，正在建立 Apple AAP 控制通道…");
                        bridge = new AirPodsAapBridge();
                        bridge.SetModel(pid);
                        r = bridge.ConnectAndRead(2600);
                    }
                }
                catch (Exception ex) { errText = "启动 AirPods 直连引擎时出错：" + ex.Message; }
                AirPodsAapBridge capturedBridge = bridge;
                AirPodsControlResult capturedR = r;
                string capturedErr = errText ?? "";
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _engineActionBusy = false;
                        _engineBusyNote = "";
                        if (IsDisposed) { if (capturedBridge != null) { try { capturedBridge.Dispose(); } catch { } } return; }
                        if (capturedBridge == null)
                        {
                            _available = false;
                            _connected = false;
                            _engineError = capturedErr;
                            _statusKind = "err";
                            _status = string.IsNullOrEmpty(capturedErr) ? "启动 AirPods 直连引擎失败" : capturedErr;
                            _engineStatusAt = DateTime.MinValue;
                            RefreshEngineStatusAsync(false);
                            Invalidate();
                            return;
                        }
                        IAirPodsAapChannel old = _channel;
                        _channel = capturedBridge;
                        if (old != null && old != capturedBridge) { try { old.Dispose(); } catch { } }
                        _available = capturedBridge.IsOpen && capturedR != null && capturedR.Available;
                        _connected = capturedR != null && capturedR.Connected && capturedBridge.AapConnected;
                        _engineError = _connected ? "" : ((capturedR != null && !string.IsNullOrEmpty(capturedR.Message)) ? capturedR.Message : "");
                        _audioReconnectAttempts = 0;
                        _nextAudioReconnectUtc = DateTime.UtcNow.AddSeconds(1.5);
                        AirPodsH2State st2 = null;
                        try { st2 = capturedBridge.State; } catch { }
                        if (st2 != null)
                        {
                            _state = st2;
                            if (_state.ProductId == 0 && _pid != 0) { _state.ProductId = _pid; _state.Caps = AirPodsModels.Caps(_pid); }
                            _stateSig = BuildStateSig(_state);
                            _stateUpdatedLocal = DateTime.Now;
                        }
                        if (!_connected)
                        {
                            _statusKind = "info";
                            _status = _inCase
                                ? "直连引擎已启动：耳机在充电盒中，取出后会自动建立 AAP 控制通道"
                                : "直连引擎已启动，正在等待 AirPods 重新连接并建立 AAP 控制通道（约 5–15 秒）…";
                        }
                        else
                        {
                            _statusKind = "ok";
                            _status = "已连接，可以开始控制 AirPods";
                        }
                        _engineStatusAt = DateTime.MinValue;
                        RefreshEngineStatusAsync(false);
                        Invalidate();
                    });
                }
                catch { if (capturedBridge != null) { try { capturedBridge.Dispose(); } catch { } } }
            });
            t.IsBackground = true;
            t.Name = "AirPodsEngineStart";
            t.Start();
        }

        /// <summary>接入已经在运行的引擎（不重新接管、不弹确认）：打开命名管道并握手。</summary>
        private void BeginConnectExisting(bool announce)
        {
            if (_busy || _engineActionBusy) return;
            _busy = true;
            if (announce)
            {
                _statusKind = "info";
                _status = "正在连接已运行的 AirPods 直连引擎…";
                Invalidate();
            }
            int pid = _pid;
            Thread t = new Thread(delegate()
            {
                AirPodsAapBridge bridge = null;
                AirPodsControlResult r = null;
                string err = "";
                try
                {
                    bridge = new AirPodsAapBridge();
                    bridge.SetModel(pid);
                    r = bridge.ConnectAndRead(2600);
                    err = r != null ? (r.Message ?? "") : "直连引擎无响应";
                }
                catch (Exception ex) { err = ex.Message; }
                AirPodsAapBridge capturedBridge = bridge;
                AirPodsControlResult capturedR = r;
                string capturedErr = err ?? "";
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _busy = false;
                        if (IsDisposed) { if (capturedBridge != null) { try { capturedBridge.Dispose(); } catch { } } return; }
                        if (capturedBridge == null || !capturedBridge.IsOpen)
                        {
                            if (capturedBridge != null) { try { capturedBridge.Dispose(); } catch { } }
                            _available = false;
                            _connected = false;
                            _engineError = capturedErr;
                            _statusKind = "info";
                            _status = string.IsNullOrEmpty(capturedErr) ? "直连引擎尚未就绪，正在自动重试…" : capturedErr;
                            _nextAutoDetectUtc = DateTime.UtcNow.AddMilliseconds(900);
                            Invalidate();
                            return;
                        }
                        IAirPodsAapChannel old = _channel;
                        _channel = capturedBridge;
                        if (old != null && old != capturedBridge) { try { old.Dispose(); } catch { } }
                        _available = capturedBridge.IsOpen && capturedR != null && capturedR.Available;
                        _connected = capturedR != null && capturedR.Connected && capturedBridge.AapConnected;
                        _engineError = _connected ? "" : ((capturedR != null && !string.IsNullOrEmpty(capturedR.Message)) ? capturedR.Message : "");
                        _audioReconnectAttempts = 0;
                        _nextAudioReconnectUtc = DateTime.UtcNow.AddSeconds(1.5);
                        AirPodsH2State st2 = null;
                        try { st2 = capturedBridge.State; } catch { }
                        if (st2 != null)
                        {
                            _state = st2;
                            if (_state.ProductId == 0 && _pid != 0) { _state.ProductId = _pid; _state.Caps = AirPodsModels.Caps(_pid); }
                            _stateSig = BuildStateSig(_state);
                            _stateUpdatedLocal = DateTime.Now;
                        }
                        if (_connected)
                        {
                            _statusKind = "ok";
                            _status = "已连接，可以开始控制 AirPods";
                        }
                        else
                        {
                            _statusKind = "info";
                            _status = "直连引擎已在线，正在等待 AirPods 重新连接并建立 AAP 控制通道…";
                        }
                        _engineStatusAt = DateTime.MinValue;
                        RefreshEngineStatusAsync(false);
                        Invalidate();
                    });
                }
                catch { if (capturedBridge != null) { try { capturedBridge.Dispose(); } catch { } } }
            });
            t.IsBackground = true;
            t.Name = "AirPodsEngineConnect";
            t.Start();
        }

        /// <summary>停止引擎并还原原厂蓝牙驱动（用户主动释放蓝牙）。</summary>
        private void BeginStopEngine()
        {
            if (_busy || _engineActionBusy) return;
            bool restoreDefault = _autoSwitchedDefaultOutput;
            string savedId = _savedDefaultOutputId ?? "";
            string savedName = _savedDefaultOutputName ?? "";
            string savedAddr = _savedDefaultOutputBtAddr ?? "";
            string targetAddr = _targetBtAddr ?? "";
            _engineActionBusy = true;
            _engineBusyNote = restoreDefault
                ? "正在停止 AirPods 控制并还原原厂蓝牙驱动，随后把默认输出切回原设备…"
                : "正在停止 AirPods 控制并还原原厂蓝牙驱动…";
            _statusKind = "info";
            _status = _engineBusyNote;
            Invalidate();
            IAirPodsAapChannel ch = _channel;
            _channel = null;
            _available = false;
            _connected = false;
            _engineError = "";
            ResetAudioRouteState();
            _savedDefaultOutputId = "";
            _savedDefaultOutputName = "";
            _savedDefaultOutputBtAddr = "";
            if (ch != null) { try { ch.Dispose(); } catch { } }
            Thread t = new Thread(delegate()
            {
                string msg = "";
                bool ok = false;
                try { ok = AirPodsEngineManager.StopEngine(20000, out msg); }
                catch (Exception ex) { msg = "停止直连引擎时出错：" + ex.Message; }
                if (ok)
                {
                    try
                    {
                        if (restoreDefault && savedId.Length > 0)
                        {
                            string restoreNote = RestoreOriginalDefaultOutput(savedId, savedName, savedAddr);
                            if (!string.IsNullOrEmpty(restoreNote)) msg += "；" + restoreNote;
                        }
                        else if (savedAddr.Length == 12)
                        {
                            AirPodsEngineManager.RequestAudioReconnect(savedAddr);
                        }
                    }
                    catch { }
                    AirPodsEngineManager.ClearAudioOrigin();
                }
                bool capturedOk = ok;
                string capturedMsg = msg ?? "";
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _engineActionBusy = false;
                        _engineBusyNote = "";
                        _statusKind = capturedOk ? "ok" : "err";
                        _status = string.IsNullOrEmpty(capturedMsg)
                            ? (capturedOk ? "已停止 AirPods 控制，蓝牙已恢复原厂驱动" : "停止 AirPods 控制失败")
                            : capturedMsg;
                        _engineStatusAt = DateTime.MinValue;
                        RefreshEngineStatusAsync(false);
                        Invalidate();
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Name = "AirPodsEngineStop";
            t.Start();
        }

        /// <summary>v18.38.7：接管前记录当前 Windows 默认播放输出（写入状态文件，附加到已运行引擎时也能恢复）。</summary>
        private void PrepareAudioRouteBeforeTakeover()
        {
            _audioRouteSessionReady = true;
            _airpodsEndpointActive = false;
            _airpodsIsDefaultOutput = false;
            _airpodsEndpointId = "";
            _airpodsEndpointName = "";
            _autoSwitchDefaultDone = false;
            _autoSwitchedDefaultOutput = false;
            _audioDefaultSwitchBusy = false;
            _audioReconnectAttempts = 0;
            _audioSwitchError = "";
            _audioRouteSig = "";
            _savedDefaultOutputId = "";
            _savedDefaultOutputName = "";
            _savedDefaultOutputBtAddr = "";
            try
            {
                List<AudioOutputDevice> list = AudioEndpointSession.ListRenderDevices();
                AudioOutputDevice def = null;
                for (int i = 0; i < list.Count; i++)
                    if (list[i].IsDefault) { def = list[i]; break; }
                if (def != null)
                {
                    _savedDefaultOutputId = def.Id ?? "";
                    _savedDefaultOutputName = def.Name ?? "";
                    _savedDefaultOutputBtAddr = def.BluetoothAddress ?? "";
                    AirPodsEngineManager.SaveAudioOrigin(def);
                    try { AirPodsEngineManager.LogAudioEvent("airpods audio origin saved: " + _savedDefaultOutputName + " (" + _savedDefaultOutputId + ")"); } catch { }
                }
            }
            catch { }
            DateTime now = DateTime.UtcNow;
            _nextAudioReconnectUtc = now.AddSeconds(1.5);
            _nextDefaultSwitchUtc = now.AddSeconds(2.0);
            _nextAudioRouteCheckUtc = DateTime.MinValue;
        }

        private void EnsureAudioRouteSession()
        {
            if (_audioRouteSessionReady) return;
            _audioRouteSessionReady = true;
            _airpodsEndpointActive = false;
            _airpodsIsDefaultOutput = false;
            _autoSwitchDefaultDone = false;
            _autoSwitchedDefaultOutput = false;
            _audioDefaultSwitchBusy = false;
            _audioReconnectAttempts = 0;
            _audioSwitchError = "";
            _audioRouteSig = "";
            AirPodsAudioOrigin o = AirPodsEngineManager.LoadAudioOrigin();
            if (o != null)
            {
                _savedDefaultOutputId = o.Id ?? "";
                _savedDefaultOutputName = o.Name ?? "";
                _savedDefaultOutputBtAddr = o.BtAddr ?? "";
            }
            else
            {
                // 引擎已在运行但缺少接管前记录：把当前可用的非 AirPods 默认输出记为可恢复的原默认设备
                try
                {
                    List<AudioOutputDevice> list = AudioEndpointSession.ListRenderDevices();
                    AudioOutputDevice def = null;
                    for (int i = 0; i < list.Count; i++)
                        if (list[i].IsDefault) { def = list[i]; break; }
                    if (def != null && !IsTargetAirPodsEndpoint(def))
                    {
                        _savedDefaultOutputId = def.Id ?? "";
                        _savedDefaultOutputName = def.Name ?? "";
                        _savedDefaultOutputBtAddr = def.BluetoothAddress ?? "";
                        AirPodsEngineManager.SaveAudioOrigin(def);
                    }
                }
                catch { }
            }
            DateTime now = DateTime.UtcNow;
            _nextAudioReconnectUtc = now.AddSeconds(1.5);
            _nextDefaultSwitchUtc = now.AddSeconds(2.0);
            _nextAudioRouteCheckUtc = DateTime.MinValue;
        }

        private void ResetAudioRouteState()
        {
            _audioRouteSessionReady = false;
            _airpodsEndpointActive = false;
            _airpodsIsDefaultOutput = false;
            _airpodsEndpointId = "";
            _airpodsEndpointName = "";
            _autoSwitchDefaultDone = false;
            _autoSwitchedDefaultOutput = false;
            _audioDefaultSwitchBusy = false;
            _audioReconnectAttempts = 0;
            _audioSwitchError = "";
            _audioRouteSig = "";
        }

        private bool IsTargetAirPodsEndpoint(AudioOutputDevice d)
        {
            if (d == null || string.IsNullOrEmpty(d.Id)) return false;
            if (_targetBtAddr.Length == 12)
                return d.IsA2dpEndpoint && string.Equals(d.BluetoothAddress, _targetBtAddr, StringComparison.OrdinalIgnoreCase);
            string lower = (d.Name ?? "").ToLowerInvariant();
            return lower.Contains("airpods") && !lower.Contains("hands-free") && !lower.Contains("hands free");
        }

        private void MaybeRequestAudioReconnect()
        {
            if (_simulated || _engineActionBusy || _audioReconnectBusy) return;
            IAirPodsAapChannel ch = _channel;
            if (ch == null || !ch.ServiceOnline) return;
            if (_airpodsEndpointActive) { _audioReconnectAttempts = 0; return; }
            if (_audioReconnectAttempts >= 15) return;
            if (DateTime.UtcNow < _nextAudioReconnectUtc) return;
            _audioReconnectBusy = true;
            _nextAudioReconnectUtc = DateTime.UtcNow.AddSeconds(3);
            string target = _targetBtAddr ?? "";
            Thread t = new Thread(delegate()
            {
                bool ok = false;
                try { ok = AirPodsEngineManager.RequestAudioReconnect(target); } catch { }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _audioReconnectBusy = false;
                        _audioReconnectAttempts++;
                        if (ok) _nextAudioRouteCheckUtc = DateTime.UtcNow.AddMilliseconds(400);
                    });
                }
                catch { _audioReconnectBusy = false; }
            });
            t.IsBackground = true;
            t.Name = "AirPodsAudioReconnect";
            t.Start();
        }

        /// <summary>
        /// v18.38.7：接管期间巡检 AirPods 的 A2DP 播放端点（按经典蓝牙地址匹配，改名后仍有效）。
        /// A2DP 未上线就按地址请求 Windows 回连；上线后若 Windows 默认输出还在扬声器/显示器上，
        /// 自动切到 AirPods，确保降噪/通透切换能被实际听到；停止控制时再切回原默认输出。
        /// </summary>
        private void TickAudioRoute()
        {
            if (_simulated) return;
            if (DateTime.UtcNow < _nextAudioRouteCheckUtc) return;
            _nextAudioRouteCheckUtc = DateTime.UtcNow.AddMilliseconds(1200);
            IAirPodsAapChannel ch = _channel;
            if (ch == null || !ch.ServiceOnline) return;
            EnsureAudioRouteSession();
            List<AudioOutputDevice> list = null;
            try { list = AudioEndpointSession.ListRenderDevices(); } catch { }
            if (list == null) return;
            AudioOutputDevice def = null;
            AudioOutputDevice ap = null;
            bool savedStillActive = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].IsDefault) def = list[i];
                if (_savedDefaultOutputId.Length > 0
                    && string.Equals(list[i].Id, _savedDefaultOutputId, StringComparison.OrdinalIgnoreCase))
                    savedStillActive = true;
                if (IsTargetAirPodsEndpoint(list[i]))
                {
                    if (ap == null || list[i].IsDefault) ap = list[i];
                }
            }
            _airpodsEndpointActive = ap != null;
            _airpodsEndpointId = ap != null ? (ap.Id ?? "") : "";
            _airpodsEndpointName = ap != null ? (ap.Name ?? "") : "";
            _airpodsIsDefaultOutput = ap != null && def != null && string.Equals(def.Id, ap.Id, StringComparison.OrdinalIgnoreCase);
            if (_airpodsEndpointActive) _audioReconnectAttempts = 0;
            string sig = (_airpodsEndpointActive ? "1" : "0") + (_airpodsIsDefaultOutput ? "1" : "0")
                + (_autoSwitchedDefaultOutput ? "1" : "0") + (_audioSwitchError.Length > 0 ? "E" : "");
            if (sig != _audioRouteSig) { _audioRouteSig = sig; Invalidate(); }
            if (!_airpodsEndpointActive)
            {
                MaybeRequestAudioReconnect();
                return;
            }
            if (_autoSwitchDefaultDone || _airpodsIsDefaultOutput)
            {
                if (_airpodsIsDefaultOutput)
                {
                    // v18.38.8：即使 AirPods 是接管期间由 Windows 自动成为默认输出（或本来已是默认），
                    // 只要接管前的原默认输出并不是这副 AirPods，也要标记「已改过默认输出」，停止时主动切回原输出。
                    bool originalWasTarget = _savedDefaultOutputBtAddr.Length == 12 && _targetBtAddr.Length == 12
                        && string.Equals(_savedDefaultOutputBtAddr, _targetBtAddr, StringComparison.OrdinalIgnoreCase);
                    if (!_autoSwitchDefaultDone && !_autoSwitchedDefaultOutput
                        && _savedDefaultOutputId.Length > 0 && !originalWasTarget)
                    {
                        _autoSwitchedDefaultOutput = true;
                        _audioRouteSig = "";
                        try { AirPodsEngineManager.LogAudioEvent("airpods became default output during takeover: " + _airpodsEndpointName + " (" + _airpodsEndpointId + ")"); } catch { }
                    }
                    _autoSwitchDefaultDone = true;
                }
                return;
            }
            if (_audioDefaultSwitchBusy) return;
            if (DateTime.UtcNow < _nextDefaultSwitchUtc) return;
            // 若原默认输出仍在列表里但用户已手动切到别的设备，尊重用户选择，不抢默认输出；
            // 接管期间原默认蓝牙设备暂时消失导致 Windows 自动落到显示器/扬声器时，仍自动切到 AirPods。
            if (savedStillActive && !string.Equals(def != null ? def.Id : "", _savedDefaultOutputId, StringComparison.OrdinalIgnoreCase)
                && !_autoSwitchedDefaultOutput)
            {
                _autoSwitchDefaultDone = true;
                _audioSwitchError = "";
                Invalidate();
                return;
            }
            _audioDefaultSwitchBusy = true;
            _nextDefaultSwitchUtc = DateTime.UtcNow.AddSeconds(2);
            string targetId = _airpodsEndpointId;
            string targetName = _airpodsEndpointName;
            Thread t = new Thread(delegate()
            {
                bool ok = false;
                string err = "";
                try { ok = AudioEndpointSession.SetDefaultRenderDevice(targetId, out err); }
                catch (Exception ex) { err = ex.Message; ok = false; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _audioDefaultSwitchBusy = false;
                        if (ok)
                        {
                            _autoSwitchDefaultDone = true;
                            _autoSwitchedDefaultOutput = true;
                            _airpodsIsDefaultOutput = true;
                            _audioSwitchError = "";
                            _audioRouteSig = "";
                            try { AirPodsEngineManager.LogAudioEvent("airpods audio output switched to " + targetName + " (" + targetId + ")"); } catch { }
                        }
                        else
                        {
                            _audioSwitchError = err ?? "";
                            _nextDefaultSwitchUtc = DateTime.UtcNow.AddSeconds(4);
                            try { AirPodsEngineManager.LogAudioEvent("airpods audio output switch failed: " + _audioSwitchError); } catch { }
                        }
                        Invalidate();
                    });
                }
                catch { _audioDefaultSwitchBusy = false; }
            });
            t.IsBackground = true;
            t.Name = "AirPodsDefaultSwitch";
            t.Start();
        }

        /// <summary>停止控制后：按记录的原默认端点等待它随原厂蓝牙重新上线，再把 Windows 默认输出切回去。</summary>
        private static string RestoreOriginalDefaultOutput(string savedId, string savedName, string savedAddr)
        {
            string label = string.IsNullOrEmpty(savedName) ? "原默认输出" : savedName;
            DateTime deadline = DateTime.UtcNow.AddSeconds(12);
            DateTime nextNudge = DateTime.UtcNow;
            AudioOutputDevice target = null;
            while (DateTime.UtcNow < deadline)
            {
                if (savedAddr.Length == 12 && DateTime.UtcNow >= nextNudge)
                {
                    nextNudge = DateTime.UtcNow.AddSeconds(3);
                    try { AirPodsEngineManager.RequestAudioReconnect(savedAddr); } catch { }
                }
                try
                {
                    List<AudioOutputDevice> list = AudioEndpointSession.ListRenderDevices();
                    for (int i = 0; i < list.Count; i++)
                    {
                        AudioOutputDevice d = list[i];
                        if (!string.IsNullOrEmpty(savedId) && string.Equals(d.Id, savedId, StringComparison.OrdinalIgnoreCase))
                        { target = d; break; }
                        if (target == null && savedAddr.Length == 12 && d.IsA2dpEndpoint
                            && string.Equals(d.BluetoothAddress, savedAddr, StringComparison.OrdinalIgnoreCase))
                            target = d;
                    }
                }
                catch { }
                if (target != null) break;
                Thread.Sleep(350);
            }
            if (target == null) return "原默认输出「" + label + "」尚未重新上线，未自动切回";
            string err = "";
            bool ok = false;
            try { ok = AudioEndpointSession.SetDefaultRenderDevice(target.Id, out err); }
            catch (Exception ex) { err = ex.Message; ok = false; }
            if (ok)
            {
                string actual = string.IsNullOrEmpty(target.Name) ? label : target.Name;
                try { AirPodsEngineManager.LogAudioEvent("airpods audio output restored to " + actual + " (" + target.Id + ")"); } catch { }
                return "默认输出已切回「" + actual + "」";
            }
            return "切回原默认输出「" + label + "」失败：" + (string.IsNullOrEmpty(err) ? "Windows 拒绝了本次切换" : err);
        }

        private bool EnsureConnectedFor(string actionName)
        {
            return EnsureConnectedFor(actionName, false);
        }

        /// <summary>
        /// allowInCase=true 用于 H2 配置写入（对话感知、提示音、连按/按住、充电盒提示音等）：
        /// 耳机在盒内时 AAP 控制通道仍然在线，这些设置可以直接写入耳机并保存，不再被“在充电盒中”误拦；
        /// 只有聆听模式切换 / 自适应噪声等级需要耳机在耳（由 CanSwitchModeNow 单独判断）。
        /// </summary>
        private bool EnsureConnectedFor(string actionName, bool allowInCase)
        {
            IAirPodsAapChannel ch = _channel;
            if (ch == null || !_available)
            {
                if (!_simulated)
                {
                    if (_engineActionBusy || _busy)
                    {
                        _statusKind = "info";
                        _status = !string.IsNullOrEmpty(_engineBusyNote) ? _engineBusyNote : "正在启动 AirPods 控制，请稍候…";
                        Invalidate();
                        return false;
                    }
                    _statusKind = "info";
                    _status = "无法" + actionName + "：请先点击「启用 AirPods 控制」并确认蓝牙接管提示";
                    Invalidate();
                    return false;
                }
                _statusKind = "info";
                _status = "无法" + actionName + "：模拟会话尚未建立，请点击「重新检测」";
                Invalidate();
                return false;
            }
            if (_simulated)
            {
                if (!ch.AapConnected)
                {
                    _statusKind = "err";
                    _status = "无法" + actionName + "：模拟会话处于安全 / 游戏模式，控制已暂停";
                    Invalidate();
                    return false;
                }
                return true;
            }
            if (ch.SafeMode)
            {
                _statusKind = "err";
                _status = "无法" + actionName + "：当前处于安全 / 游戏模式，控制已暂停";
                Invalidate();
                return false;
            }
            if (EarsInCaseNow && !allowInCase)
            {
                _statusKind = "info";
                _status = WornRequiredHint(actionName);
                Invalidate();
                return false;
            }
            if (!ch.AapConnected)
            {
                _statusKind = "err";
                _status = "无法" + actionName + "：AirPods 尚未连接，请先取出耳机并在 Windows 蓝牙中连接";
                Invalidate();
                return false;
            }
            return true;
        }

        /// <summary>异步执行一条控制命令，统一处理忙碌状态、结果回报与界面刷新。</summary>
        private void RunControl(string busyText, Func<IAirPodsAapChannel, AirPodsControlResult> op)
        {
            if (_opBusy) return;
            IAirPodsAapChannel ch = _channel;
            if (ch == null) return;
            _opBusy = true;
            _statusKind = "info";
            _status = busyText;
            Invalidate();
            Thread t = new Thread(delegate()
            {
                AirPodsControlResult r = null;
                try { r = op(ch); }
                catch (Exception ex) { r = new AirPodsControlResult { Message = "控制命令异常：" + ex.Message }; }
                AirPodsControlResult captured = r;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed) return;
                        _opBusy = false;
                        ApplyControlResult(captured);
                        Invalidate();
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Name = "AirPodsAapControl";
            t.Start();
        }

        private void ApplyControlResult(AirPodsControlResult r)
        {
            if (r == null)
            {
                _statusKind = "err";
                _status = "控制命令失败：通道无响应";
                return;
            }
            if (r.Ok) _statusKind = "ok";
            else if (!string.IsNullOrEmpty(r.Message) && (r.Message.Contains("未在耳") || r.Message.Contains("佩戴") || r.Message.Contains("取出"))) _statusKind = "info";
            else _statusKind = "err";
            _status = string.IsNullOrEmpty(r.Message) ? (r.Ok ? "操作成功" : "操作失败") : r.Message;
            IAirPodsAapChannel ch = _channel;
            if (ch != null)
            {
                try
                {
                    if (ch.IsSimulated) _available = true;
                    else RefreshFlags();
                    AirPodsH2State st = ch.State;
                    if (st != null)
                    {
                        _stateSig = BuildStateSig(st);
                        _state = st;
                        _stateUpdatedLocal = DateTime.Now;
                    }
                }
                catch { }
            }
        }

        private void BeginSetMode(int mode)
        {
            if (_opBusy) return;
            // v18.36.1：先检查驱动通道（被安全启动拦截 / 未安装驱动时给出处理向导），再检查型号能力与佩戴状态
            if (!EnsureConnectedFor("切换为「" + AirPodsAapProtocol.ModeName(mode) + "」")) return;
            if (!CanUseMode(mode, _state.Caps))
            {
                _statusKind = "err";
                _status = "无法切换为「" + AirPodsAapProtocol.ModeName(mode) + "」：当前型号不支持该聆听模式";
                Invalidate();
                return;
            }
            if (!CanSwitchModeNow)
            {
                _statusKind = "info";
                _status = WornRequiredHint("切换为「" + AirPodsAapProtocol.ModeName(mode) + "」");
                Invalidate();
                return;
            }
            int m = mode;
            RunControl("正在切换为「" + AirPodsAapProtocol.ModeName(mode) + "」…",
                delegate(IAirPodsAapChannel ch) { return ch.SetListeningMode(m, 4000); });
        }

        private static bool CanUseMode(int mode, AirPodsCapabilities caps)
        {
            if (mode == AirPodsAapProtocol.ModeOff) return true;
            if (mode == AirPodsAapProtocol.ModeAdaptive) return caps != null && caps.HasAdaptive;
            return caps != null && (caps.HasAnc || caps.HasTransparency);
        }

        private bool ToggleSupported(int index)
        {
            AirPodsCapabilities c = _state.Caps;
            if (c == null) return false;
            switch (index)
            {
                case 0: return c.HasConversationAwareness;
                case 1: return c.HasPersonalizedVolume;
                case 2: return c.HasAnc;
                case 3: return c.HasSwipeVolume;
                case 4: return c.HasCaseSpeaker;
                default: return false;
            }
        }

        private int ToggleStateValue(int index)
        {
            switch (index)
            {
                case 0: return _state.ConversationAwareness;
                case 1: return _state.PersonalizedVolume;
                case 2: return _state.OneBudAnc;
                case 3: return _state.SwipeVolume;
                case 4: return _state.CaseSounds;
                default: return -1;
            }
        }

        private void BeginToggle(int index, bool target)
        {
            if (_opBusy) return;
            if (index < 0 || index >= ToggleDefs.Length) return;
            if (!ToggleSupported(index))
            {
                _statusKind = "err";
                _status = "无法修改「" + ToggleDefs[index].Label + "」：当前型号不支持该功能";
                Invalidate();
                return;
            }
            string label = ToggleDefs[index].Label;
            if (!EnsureConnectedFor((target ? "开启" : "关闭") + "「" + label + "」", true)) return;
            int idx = index; bool on = target;
            RunControl("正在" + (target ? "开启" : "关闭") + "「" + label + "」…", delegate(IAirPodsAapChannel ch)
            {
                switch (idx)
                {
                    case 0: return ch.SetConversationAwareness(on, 1800);
                    case 1: return ch.SetPersonalizedVolume(on, 1800);
                    case 2: return ch.SetOneBudAnc(on, 1800);
                    case 3: return ch.SetSwipeVolume(on, 1800);
                    default: return ch.SetCaseSounds(on, 1800);
                }
            });
        }

        private void BeginSetAdaptiveNoise(int level)
        {
            if (_opBusy) return;
            if (!_state.Caps.HasAdaptive)
            {
                _statusKind = "err";
                _status = "当前型号不支持自适应噪声等级";
                Invalidate();
                return;
            }
            if (!EnsureConnectedFor("调节自适应噪声等级", true)) return;
            if (!CanSwitchModeNow)
            {
                _statusKind = "info";
                _status = WornRequiredHint("调节自适应噪声等级");
                Invalidate();
                return;
            }
            int v = level;
            RunControl("正在调节自适应噪声等级为 " + v + "%…", delegate(IAirPodsAapChannel ch) { return ch.SetAdaptiveNoiseLevel(v, 1800); });
        }

        private void BeginSetToneVolume(int value)
        {
            if (_opBusy) return;
            if (!EnsureConnectedFor("设置提示音音量", true)) return;
            int v = value;
            RunControl("正在设置提示音音量为 " + v + "%…", delegate(IAirPodsAapChannel ch) { return ch.SetToneVolume(v, 1800); });
        }

        private void BeginSetMic(int mode)
        {
            if (_opBusy) return;
            if (!EnsureConnectedFor("设置麦克风侧", true)) return;
            int m = mode;
            RunControl("正在设置麦克风侧为「" + AirPodsAapProtocol.MicName(mode) + "」…", delegate(IAirPodsAapChannel ch) { return ch.SetMicMode(m, 1800); });
        }

        private void BeginSetClick(int speed)
        {
            if (_opBusy) return;
            if (!EnsureConnectedFor("设置连按速度", true)) return;
            int v = speed;
            RunControl("正在设置连按速度…", delegate(IAirPodsAapChannel ch) { return ch.SetClickSpeed(v, 1800); });
        }

        private void BeginSetHold(int duration)
        {
            if (_opBusy) return;
            if (!EnsureConnectedFor("设置按住时长", true)) return;
            int v = duration;
            RunControl("正在设置按住时长…", delegate(IAirPodsAapChannel ch) { return ch.SetHoldDuration(v, 1800); });
        }

        private void BeginToggleCycle(int bit)
        {
            if (_opBusy) return;
            int cur = _state.CycleMask < 0 ? 0 : _state.CycleMask;
            int next = (cur & bit) != 0 ? (cur & ~bit) : (cur | bit);
            if (AirPodsAapProtocol.PopCount4(next) < 2)
            {
                _statusKind = "err";
                _status = "长按切换至少需要保留 2 种聆听模式，当前选择：" + AirPodsAapProtocol.CycleMaskText(cur);
                Invalidate();
                return;
            }
            if (!EnsureConnectedFor("修改长按切换模式", true)) return;
            int target = next;
            RunControl("正在设置长按切换模式为「" + AirPodsAapProtocol.CycleMaskText(next) + "」…",
                delegate(IAirPodsAapChannel ch) { return ch.SetListeningModeCycle(target, 1800); });
        }

        private void BeginSetSafeMode(bool enabled)
        {
            if (_opBusy) return;
            IAirPodsAapChannel ch = _channel;
            if (ch == null || !_available)
            {
                _statusKind = "info";
                _status = "正在检测 AAP 驱动通道后切换安全 / 游戏模式…";
                Invalidate();
                BeginDetect(true);
                return;
            }
            bool en = enabled;
            RunControl(enabled ? "正在请求进入安全 / 游戏模式…" : "正在请求退出安全 / 游戏模式…",
                delegate(IAirPodsAapChannel c) { return c.SetSafeMode(en, 1800); });
        }

        private void BeginRename()
        {
            if (_opBusy) return;
            if (!EnsureConnectedFor("重命名设备", true)) return;
            string current = string.IsNullOrEmpty(_state.DeviceName) ? _deviceName : _state.DeviceName;
            string result = null;
            using (AirPodsRenameDialog dlg = new AirPodsRenameDialog(current))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                result = dlg.NewName;
            }
            if (string.IsNullOrEmpty(result)) return;
            string name = result;
            RunControl("正在重命名 AirPods…", delegate(IAirPodsAapChannel ch) { return ch.Rename(name, 2000); });
        }

        private string EngineButtonKey()
        {
            return "project";
        }

        private string EngineButtonLabel(string key)
        {
            return "参考协议项目";
        }

        private string EngineSummaryText()
        {
            if (_simulated) return "离线模拟会话";
            AirPodsEngineStatus st = _engineStatus;
            string ver = (st != null && !string.IsNullOrEmpty(st.Version)) ? st.Version : "1.1.0";
            string baseTxt = "WinUSB + usbip-win2 自研直连引擎 v" + ver + " · "
                + (st == null ? "读取状态中" : (st.EnginePresent ? "插件已就绪" : "插件未安装"));
            if (st == null) return baseTxt + " · 读取状态中";
            if (st.PipePresent)
            {
                bool connectedNow;
                try { connectedNow = _channel != null && _channel.AapConnected; } catch { connectedNow = false; }
                return baseTxt + " · 管道在线" + (connectedNow ? " · AAP 会话已建立" : " · 等待 AAP 会话");
            }
            if (st.EngineRunning) return baseTxt + " · 隐藏宿主启动中";
            return baseTxt + " · 未接管蓝牙（待启用）";
        }

        // ── 简洁控制卡（普通用户默认只看这一张，协议与诊断收进「高级诊断」） ──

        private RectangleF SimpleBtnRect { get { return new RectangleF(_cControl.X + 18f, _cControl.Y + 74f, 192f, 28f); } }
        private RectangleF DiagToggleRect { get { return new RectangleF(_cControl.Right - 18f - 112f, _cControl.Y + 74f, 112f, 28f); } }

        private string SimpleButtonKey()
        {
            if (_simulated) return "";
            if (_busy || _engineActionBusy) return "";
            if (EngineTakeoverActive(_engineStatus) || _channel != null) return "stop";
            return "enable";
        }

        private string SimpleButtonLabel(bool busy)
        {
            if (busy) return _engineActionBusy ? "正在处理…" : "请稍候…";
            if (SimpleButtonKey() == "stop") return "停止并恢复蓝牙";
            if (_engineStatus != null && !_engineStatus.EnginePresent) return "获取插件并启用控制";
            return "启用 AirPods 控制";
        }

        private string SimpleChipText()
        {
            if (_busy || _engineActionBusy) return _engineActionBusy ? "处理中" : "检测中";
            if (_simulated) return _connected ? "演示会话" : "演示 · 安全模式";
            if (_connected)
            {
                if (EarsInCaseNow) return "在充电盒";
                if (EarInfoKnown && !AnyEarWorn) return "未佩戴";
                if (!_airpodsEndpointActive) return "音频未就绪";
                if (!_airpodsIsDefaultOutput) return "输出未切换";
                return "已连接";
            }
            if (_available) return _inCase ? "在充电盒" : "等待连接";
            if (_channel != null) return "正在连接";
            AirPodsEngineStatus st = _engineStatus;
            if (st == null) return "读取中";
            if (!st.EnginePresent) return "待下载插件";
            if (EngineTakeoverActive(st)) return "正在启动";
            return "未启用控制";
        }

        private Color SimpleChipColor()
        {
            if (_busy || _engineActionBusy) return AccentDeep;
            if (_simulated) return _connected ? Color.FromArgb(255, 5, 150, 105) : AccentDeep;
            if (_connected)
            {
                if (EarsInCaseNow || (EarInfoKnown && !AnyEarWorn)) return Color.FromArgb(255, 180, 83, 9);
                if (!_airpodsEndpointActive || !_airpodsIsDefaultOutput) return Color.FromArgb(255, 180, 83, 9);
                return Color.FromArgb(255, 5, 150, 105);
            }
            if (_available || _channel != null || EngineTakeoverActive(_engineStatus)) return Color.FromArgb(255, 180, 83, 9);
            AirPodsEngineStatus st = _engineStatus;
            if (st != null && (string.IsNullOrEmpty(st.AdapterName) || (!st.TakeoverAllowed && !string.IsNullOrEmpty(st.TakeoverReason)))) return Color.FromArgb(255, 185, 28, 28);
            return Color.FromArgb(255, 100, 116, 139);
        }

        private string SimpleBodyText()
        {
            if (_busy || _engineActionBusy)
            {
                if (!string.IsNullOrEmpty(_engineBusyNote)) return _engineBusyNote;
                return _engineActionBusy ? "正在临时接管蓝牙适配器并建立 Apple AAP 控制通道（约 5–15 秒）…" : "正在连接 AirPods 控制通道，请稍候…";
            }
            if (_simulated) return "离线演示模式（不访问真实耳机），用于预览界面与控制项。";
            if (_connected)
            {
                if (EarsInCaseNow) return "AAP 控制通道在线，耳机在充电盒中：取出并佩戴后，即可切换降噪 / 通透 / 自适应，声音会立即生效。";
                if (EarInfoKnown && !AnyEarWorn) return "AAP 控制通道在线，耳机当前未在耳：佩戴后即可切换降噪 / 通透 / 自适应，声音会立即生效。";
                if (!_airpodsEndpointActive) return "已连接并正在佩戴 · 正在恢复 AirPods 音频通道（A2DP）…上线后会自动把 Windows 默认输出切到 AirPods。";
                if (!_airpodsIsDefaultOutput)
                    return "已连接并正在佩戴 · 当前 Windows 默认输出不是 AirPods：" + (_audioSwitchError.Length > 0 ? "自动切换失败，请在系统声音设置里选择 AirPods。" : "正在自动把默认输出切到 AirPods…");
                return "已连接并正在佩戴 · Windows 默认输出已切到 AirPods：点击下方模式即可切换，声音立即生效。";
            }
            if (_available) return _inCase
                ? "直连引擎在线，耳机在充电盒中：取出并佩戴后即可控制。"
                : "直连引擎在线，正在等待 AirPods 回报状态…";
            if (_channel != null) return "直连引擎在线，正在等待 AirPods 重新连接并建立 AAP 控制通道…";
            AirPodsEngineStatus st = _engineStatus;
            if (st != null && EngineTakeoverActive(st)) return "AirPods 直连引擎正在启动（正在接管蓝牙适配器），请稍候…";
            if (st != null)
            {
                string blk = EngineBlockReason(st);
                if (blk.Length > 0) return blk;
                if (!st.UsbipPresent) return "首次启用会自动下载约 25 MB 的官方 usbip-win2 组件并安装（仅一次）；点击下方按钮并确认蓝牙接管提示。";
            }
            if (!string.IsNullOrEmpty(_engineError)) return _engineError;
            return "点击下方按钮启用完整控制：会先明确提示并确认，仅临时接管蓝牙约 5–15 秒。";
        }


        private void OnSimpleActionClick()
        {
            if (_busy || _engineActionBusy || _simulated) return;
            string key = SimpleButtonKey();
            if (key == "stop") { BeginStopEngine(); return; }
            BeginDetect(true);
        }

        private void ToggleDiag()
        {
            _showDiag = !_showDiag;
            LayoutCards();
            float max = Math.Max(0f, _contentH - ViewH);
            if (_showDiag) _targetScrollY = max;
            else if (_targetScrollY > max) _targetScrollY = max;
            Invalidate();
        }

        private void OnEngineActionClick()
        {
            if (_busy || _engineActionBusy) return;
            OpenProjectPage();
        }

        private void OpenProjectPage()
        {
            try
            {
                System.Diagnostics.Process.Start("https://github.com/Gumko/airpods-native-win");
                _statusKind = "info";
                _status = "已打开参考协议项目页（Gumko/airpods-native-win，MIT）：本软件自研的 WinUSB + usbip-win2 + L2CAP 0x1001 AAP 直连引擎参考其协议与思路并做了独立优化（GUI 子系统无窗口、按需启动无常驻服务、3 次异常自动还原、接管前明确提示）。";
            }
            catch (Exception ex)
            {
                _statusKind = "err";
                _status = "打开项目页失败：" + ex.Message;
            }
            Invalidate();
        }

        // ───────────────────────── 生命周期 ─────────────────────────

        private Color BatteryHeaderColor()
        {
            if (_hasTimestamp && (DateTime.Now - _updatedLocal).TotalSeconds > NonLatestSeconds)
                return Color.FromArgb(255, 180, 83, 9);
            return Color.FromArgb(228, 71, 85, 105);
        }

        private string BatteryHeaderRight()
        {
            string state;
            if (_leftInCase && _rightInCase) state = "耳机在充电盒内";
            else if (_leftInCase) state = "左耳在盒内 · 右耳已取出" + (_leftChg ? "（充电中）" : "");
            else if (_rightInCase) state = "右耳在盒内 · 左耳已取出" + (_rightChg ? "（充电中）" : "");
            else state = "耳机已取出";
            if (!_hasTimestamp) return state;
            int age = (int)Math.Max(0, (DateTime.Now - _updatedLocal).TotalSeconds);
            string t = _updatedLocal.ToString("HH:mm:ss");
            if (age > NonLatestSeconds) return state + " · 上次读数 " + t + "（非最新）";
            return state + " · 更新于 " + t;
        }

        private static Color Ink { get { return GlassUi.Ink; } }
        private static Color Muted { get { return Color.FromArgb(255, 71, 85, 105); } }
        private static Color Accent { get { return GlassUi.Current.Primary; } }
        private static Color AccentDeep { get { return GlassUi.Current.PrimaryDeep; } }
        private static Color DisabledText { get { return Color.FromArgb(255, 148, 163, 184); } }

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
            SyncLiveState();
            // v18.37：打开页面只自动接入已经在运行的直连引擎（不静默接管蓝牙）；未启用时后台读取引擎状态并显示启用引导。
            // 不会启动任何引擎、不会接管/重启蓝牙适配器，其它蓝牙设备与蓝牙音频不受影响。
            if (_channel == null) BeginDetect(false, false, false);
            else
            {
                RefreshFlags();
                _state = _channel.State;
                _stateSig = BuildStateSig(_state);
                _stateUpdatedLocal = DateTime.Now;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            try { if (_channel != null) { _channel.Dispose(); _channel = null; } } catch { }
            try { if (_wall != null) { _wall.Dispose(); _wall = null; } } catch { }
            try
            {
                _fTitle.Dispose(); _fSub.Dispose(); _fH2.Dispose(); _fSmall.Dispose(); _fSmallB.Dispose();
                _fBig.Dispose(); _fMode.Dispose(); _fRow.Dispose(); _fRowSub.Dispose(); _fButton.Dispose(); _fChip.Dispose();
            }
            catch { }
            base.OnFormClosed(e);
        }

        // ───────────────────────── 命中与鼠标 ─────────────────────────

        private RectangleF CloseRect { get { return new RectangleF(W - 54f, 20f, 34f, 34f); } }
        private RectangleF ViewportRect { get { return new RectangleF(12f, ViewTop, W - 24f, ViewH); } }
        private RectangleF RenameBtn { get { return new RectangleF(_cInfo.Right - 18f - 86f, _cInfo.Y + 12f, 86f, 28f); } }
        private RectangleF RecheckBtn { get { return new RectangleF(_cDiag.X + 18f, _cDiag.Y + 44f, 94f, 30f); } }
        private RectangleF SafeBtn { get { return new RectangleF(_cDiag.X + 120f, _cDiag.Y + 44f, 156f, 30f); } }
        private RectangleF EngineBtn { get { return new RectangleF(_cDiag.X + 284f, _cDiag.Y + 44f, _cDiag.Width - 284f - 18f, 30f); } }

        private static RectangleF ModeRect(RectangleF card, int i)
        {
            float bw = (card.Width - 36f - 30f) / 4f;
            return new RectangleF(card.X + 18f + i * (bw + 10f), card.Y + 48f, bw, 78f);
        }

        private static RectangleF AnlTrackRect(RectangleF card)
        {
            return new RectangleF(card.X + 168f, card.Y + 152f, card.Width - 168f - 86f - 18f, 18f);
        }

        private static RectangleF ToggleRowRect(RectangleF card, int i)
        {
            return new RectangleF(card.X + 14f, card.Y + 46f + i * 42f, card.Width - 28f, 38f);
        }

        private static RectangleF ToneTrackRect(RectangleF card)
        {
            return new RectangleF(card.X + 200f, card.Y + 284f, card.Width - 200f - 86f - 18f, 18f);
        }

        private static RectangleF StemSegRect(RectangleF card, int row)
        {
            return new RectangleF(card.X + 128f, card.Y + 44f + row * 44f, card.Width - 146f, 32f);
        }

        private static RectangleF CycleChipRect(RectangleF card, int i)
        {
            float cw = (card.Width - 36f - 24f) / 4f;
            return new RectangleF(card.X + 18f + i * (cw + 8f), card.Y + 216f, cw, 34f);
        }

        private string HitAt(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            if (CloseRect.Contains(pt)) return "close";
            if (p.Y < ViewTop || p.Y >= H - StatusH) return "";
            PointF cp = new PointF(p.X, p.Y - ViewTop + _scrollY);
            foreach (KeyValuePair<string, RectangleF> kv in _hits)
                if (kv.Value.Contains(cp)) return kv.Key;
            return "";
        }

        private static int ModeForIndex(int i)
        {
            switch (i) { case 0: return AirPodsAapProtocol.ModeAnc; case 1: return AirPodsAapProtocol.ModeTransparency; case 2: return AirPodsAapProtocol.ModeAdaptive; default: return AirPodsAapProtocol.ModeOff; }
        }

        private static readonly int[] MicValues = new int[] { AirPodsAapProtocol.MicAuto, AirPodsAapProtocol.MicAlwaysRight, AirPodsAapProtocol.MicAlwaysLeft };
        private static readonly int[] ClickValues = new int[] { AirPodsAapProtocol.ClickDefault, AirPodsAapProtocol.ClickSlower, AirPodsAapProtocol.ClickSlowest };
        private static readonly int[] HoldValues = new int[] { AirPodsAapProtocol.HoldDefault, AirPodsAapProtocol.HoldShorter, AirPodsAapProtocol.HoldShortest };
        private static readonly int[] CycleBits = new int[] { AirPodsAapProtocol.CycleOff, AirPodsAapProtocol.CycleAnc, AirPodsAapProtocol.CycleTransparency, AirPodsAapProtocol.CycleAdaptive };

        private bool SliderEnabled(string key)
        {
            if (_opBusy || !_connected) return false;
            if (key == "sliderAnl") return _state.Caps.HasAdaptive && CanSwitchModeNow;
            return true;
        }

        private void UpdateSliderDrag(int mouseX)
        {
            RectangleF tr;
            if (!_sliderRects.TryGetValue(_dragKey, out tr)) return;
            float t = (mouseX - tr.X) / Math.Max(1f, tr.Width);
            if (t < 0f) t = 0f; if (t > 1f) t = 1f;
            if (_dragKey == "sliderAnl") _dragVal = (int)Math.Round(t * 100f);
            else _dragVal = 15 + (int)Math.Round(t * 85f);
        }

        private void CommitSlider(string key, int val)
        {
            if (key == "sliderAnl") BeginSetAdaptiveNoise(val);
            else if (key == "sliderTone") BeginSetToneVolume(val);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            string k = HitAt(e.Location);
            if (k == "sliderAnl" || k == "sliderTone")
            {
                if (!SliderEnabled(k))
                {
                    _statusKind = "info";
                    if (k == "sliderAnl" && !_state.Caps.HasAdaptive) _status = "当前型号不支持自适应噪声等级";
                    else if (k == "sliderAnl" && _connected && !CanSwitchModeNow) _status = WornRequiredHint("调节自适应噪声等级");
                    else if (!_connected) _status = "AirPods 尚未连接，无法调节";
                    else _status = "当前无法调节，请稍候";
                    Invalidate();
                    return;
                }
                _dragKey = k;
                _pressedKey = "";
                UpdateSliderDrag(e.X);
                Capture = true;
                Invalidate();
                return;
            }
            if (k == "" && e.Y <= 76)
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
            if (_draggingWindow)
            {
                Point sp = Cursor.Position;
                Location = new Point(sp.X - _dragOffset.X, sp.Y - _dragOffset.Y);
                return;
            }
            if (_dragKey.Length > 0)
            {
                UpdateSliderDrag(e.X);
                Invalidate();
                return;
            }
            string k = HitAt(e.Location);
            if (k != _hoverKey) { _hoverKey = k; Invalidate(); }
            Cursor = k.Length > 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_draggingWindow) { _draggingWindow = false; Capture = false; return; }
            if (_dragKey.Length > 0)
            {
                string dk = _dragKey;
                UpdateSliderDrag(e.X);
                int val = _dragVal;
                _dragKey = "";
                Capture = false;
                Invalidate();
                CommitSlider(dk, val);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            string hit = HitAt(e.Location);
            string pressed = _pressedKey;
            _pressedKey = "";
            Invalidate();
            if (pressed.Length == 0 || pressed != hit) return;
            HandleClickKey(pressed);
        }

        private void HandleClickKey(string key)
        {
            if (key == "close") { Close(); return; }
            if (_opBusy) return;
            if (key == "diagtoggle") { ToggleDiag(); return; }
            if (key == "ctl") { OnSimpleActionClick(); return; }
            if (key == "recheck")
            {
                _engineStatusAt = DateTime.MinValue;
                if (!_simulated && _engineStatus != null && !_engineStatus.EnginePresent) _pluginAutoAttempted = false;
                RefreshEngineStatusAsync(true);
                MaybeAutoFetchPlugin(_engineStatus);
                if (AirPodsAapBridge.IsPipePresent() || EngineTakeoverActive(_engineStatus)) BeginDetect(false);
                else if (!_simulated && _engineStatus != null && _engineStatus.EnginePresent)
                {
                    _statusKind = "info";
                    _status = string.IsNullOrEmpty(EngineBlockReason(_engineStatus))
                        ? "未启用 AirPods 控制：点击「启用 AirPods 控制」并确认蓝牙接管提示"
                        : "无法启用 AirPods 控制：" + EngineBlockReason(_engineStatus);
                    Invalidate();
                }
                return;
            }
            if (key == "safemode")
            {
                IAirPodsAapChannel ch = _channel;
                if (ch == null) { _statusKind = "info"; _status = "正在检测 AAP 驱动通道后切换安全 / 游戏模式…"; Invalidate(); BeginDetect(true); return; }
                BeginSetSafeMode(!ch.SafeMode);
                return;
            }
            if (key == "engine") { OnEngineActionClick(); return; }
            if (key == "rename") { BeginRename(); return; }
            if (key.StartsWith("mode"))
            {
                int idx;
                if (int.TryParse(key.Substring(4), out idx) && idx >= 0 && idx < 4) BeginSetMode(ModeForIndex(idx));
                return;
            }
            if (key.StartsWith("toggle"))
            {
                int idx;
                if (int.TryParse(key.Substring(6), out idx) && idx >= 0 && idx < ToggleDefs.Length)
                {
                    int cur = ToggleStateValue(idx);
                    BeginToggle(idx, cur != 1);
                }
                return;
            }
            if (key.StartsWith("mic"))
            {
                int idx;
                if (int.TryParse(key.Substring(3), out idx) && idx >= 0 && idx < 3) BeginSetMic(MicValues[idx]);
                return;
            }
            if (key.StartsWith("click"))
            {
                int idx;
                if (int.TryParse(key.Substring(5), out idx) && idx >= 0 && idx < 3) BeginSetClick(ClickValues[idx]);
                return;
            }
            if (key.StartsWith("hold"))
            {
                int idx;
                if (int.TryParse(key.Substring(4), out idx) && idx >= 0 && idx < 3) BeginSetHold(HoldValues[idx]);
                return;
            }
            if (key.StartsWith("cycle"))
            {
                int idx;
                if (int.TryParse(key.Substring(5), out idx) && idx >= 0 && idx < 4) BeginToggleCycle(CycleBits[idx]);
                return;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            float max = Math.Max(0f, _contentH - ViewH);
            _targetScrollY = Math.Max(0f, Math.Min(max, _targetScrollY - e.Delta * 0.55f));
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverKey.Length > 0 && _dragKey.Length == 0) { _hoverKey = ""; Invalidate(); }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); return; }
            float max = Math.Max(0f, _contentH - ViewH);
            if (e.KeyCode == Keys.PageDown) { _targetScrollY = Math.Min(max, _targetScrollY + ViewH * 0.8f); e.Handled = true; }
            else if (e.KeyCode == Keys.PageUp) { _targetScrollY = Math.Max(0f, _targetScrollY - ViewH * 0.8f); e.Handled = true; }
            else if (e.KeyCode == Keys.Home) { _targetScrollY = 0f; e.Handled = true; }
            else if (e.KeyCode == Keys.End) { _targetScrollY = max; e.Handled = true; }
        }

        // ───────────────────────── 绘制 ─────────────────────────

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            _hits.Clear();
            _sliderRects.Clear();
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

            // 滚动内容区
            GraphicsState saved = g.Save();
            g.SetClip(ViewportRect);
            g.TranslateTransform(0f, ViewTop - _scrollY);
            DrawControlCard(g);
            DrawBatteryCard(g);
            DrawWearCard(g);
            DrawModeCard(g);
            DrawSmartCard(g);
            DrawStemCard(g);
            DrawInfoCard(g);
            if (_showDiag) DrawDiagCard(g);
            g.Restore(saved);
            DrawScrollbar(g);
            DrawStatusDock(g);
        }

        private void DrawHeader(Graphics g)
        {
            RectangleF iconRect = new RectangleF(26f, 20f, 44f, 44f);
            using (GraphicsPath ip = GlassUi.Round(iconRect, 14.5f))
            using (LinearGradientBrush ib = new LinearGradientBrush(iconRect,
                Color.FromArgb(245, GlassUi.Current.Primary), Color.FromArgb(240, GlassUi.Current.PrimarySecond), 60f))
                g.FillPath(ib, ip);
            IconPainter.DrawDeviceForName(g, new RectangleF(iconRect.X + 8f, iconRect.Y + 8f, 28f, 28f),
                DeviceKind.Headset, _deviceName, Color.White, 1.9f);
            using (StringFormat tf = new StringFormat())
            {
                tf.Trimming = StringTrimming.EllipsisCharacter;
                tf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush tb = new SolidBrush(Ink))
                    g.DrawString(_deviceName + " · 设备设置", _fTitle, tb, new RectangleF(84f, 17f, W - 84f - 66f, 30f), tf);
            }
            string sub = "电量 · 佩戴 · 降噪与智能功能";
            if (_simulated) sub = "离线演示模式（不访问真实耳机）";
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush sb = new SolidBrush(Muted))
                    g.DrawString(sub, _fSub, sb, new RectangleF(85f, 48f, W - 85f - 60f, 18f), sf);
            }
            using (Pen sep = new Pen(Color.FromArgb(60, 148, 163, 184), 1f))
                g.DrawLine(sep, 22f, 70f, W - 22f, 70f);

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

        private void DrawHeaderRow(Graphics g, RectangleF card, string title, string right, Color rightColor)
        {
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString(title, _fH2, tb, new PointF(card.X + 18f, card.Y + 14f));
            if (!string.IsNullOrEmpty(right))
            {
                using (StringFormat rf = new StringFormat())
                {
                    rf.Alignment = StringAlignment.Far;
                    rf.LineAlignment = StringAlignment.Center;
                    rf.Trimming = StringTrimming.EllipsisCharacter;
                    rf.FormatFlags = StringFormatFlags.NoWrap;
                    using (SolidBrush rb = new SolidBrush(rightColor))
                        g.DrawString(right, _fSmall, rb, new RectangleF(card.X + 150f, card.Y + 14f, card.Width - 168f, 24f), rf);
                }
            }
        }

        private void DrawSectionNote(Graphics g, RectangleF card, float y, string text, Color? color)
        {
            using (StringFormat hf = new StringFormat())
            {
                hf.Trimming = StringTrimming.Character;
                hf.FormatFlags = StringFormatFlags.LineLimit;
                using (SolidBrush hb = new SolidBrush(color.HasValue ? color.Value : Color.FromArgb(225, 71, 85, 105)))
                    g.DrawString(text, _fSmall, hb, new RectangleF(card.X + 18f, y, card.Width - 36f, 40f), hf);
            }
        }

        // ── 0. 简洁控制卡 ──

        private void DrawControlCard(Graphics g)
        {
            RectangleF card = _cControl;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawHeaderRow(g, card, "AirPods 控制", "", Color.FromArgb(228, 71, 85, 105));

            string chip = SimpleChipText();
            Color chipFg = SimpleChipColor();
            float cw = g.MeasureString(chip, _fSmallB).Width + 22f;
            RectangleF cr = new RectangleF(card.Right - 18f - cw, card.Y + 12f, cw, 24f);
            using (GraphicsPath cp = GlassUi.Round(cr, 12f))
            using (SolidBrush cb = new SolidBrush(Color.FromArgb(26, chipFg)))
                g.FillPath(cb, cp);
            using (StringFormat cf = new StringFormat())
            {
                cf.Alignment = StringAlignment.Center; cf.LineAlignment = StringAlignment.Center;
                using (SolidBrush fb2 = new SolidBrush(chipFg))
                    g.DrawString(chip, _fSmallB, fb2, cr, cf);
            }

            using (StringFormat bf = new StringFormat())
            {
                bf.Trimming = StringTrimming.Character;
                bf.FormatFlags = StringFormatFlags.LineLimit;
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 51, 65, 85)))
                    g.DrawString(SimpleBodyText(), _fSmall, tb,
                        new RectangleF(card.X + 18f, card.Y + 39f, card.Width - 36f, 35f), bf);
            }

            bool busy = _busy || _engineActionBusy;
            bool showBtn = busy || SimpleButtonKey().Length > 0;
            if (showBtn)
            {
                RectangleF br = SimpleBtnRect;
                bool enabled = !busy && !_simulated;
                bool hover = enabled && (_hoverKey == "ctl" || _pressedKey == "ctl");
                GlassUi.DrawGlassButton(g, br, SimpleButtonLabel(busy), _fButton, hover, enabled && _pressedKey == "ctl", false, false, enabled);
                if (enabled) _hits["ctl"] = br;
            }

            RectangleF dr = DiagToggleRect;
            bool dhover = _hoverKey == "diagtoggle" || _pressedKey == "diagtoggle";
            if (dhover)
            {
                using (GraphicsPath dp = GlassUi.Round(dr, 10f))
                using (SolidBrush db = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
                using (Pen dpen = new Pen(Color.FromArgb(60, 148, 163, 184), 1f))
                {
                    g.FillPath(db, dp);
                    g.DrawPath(dpen, dp);
                }
            }
            using (StringFormat df = new StringFormat())
            {
                df.Alignment = StringAlignment.Center; df.LineAlignment = StringAlignment.Center;
                using (SolidBrush db = new SolidBrush(dhover ? AccentDeep : Muted))
                    g.DrawString(_showDiag ? "收起诊断" : "高级诊断", _fSmallB, db, dr, df);
            }
            _hits["diagtoggle"] = dr;
        }

        // ── 1. 分项电量 ──

        private void DrawBatteryCard(Graphics g)
        {
            RectangleF card = _cBat;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            bool aapLive = _connected && (_state.LeftLive || _state.RightLive || _state.CaseLive);
            string right;
            Color rc;
            if (aapLive)
            {
                right = "实时电量 · 更新于 " + (_stateUpdatedLocal > DateTime.MinValue ? _stateUpdatedLocal.ToString("HH:mm:ss") : "--:--:--");
                rc = Color.FromArgb(228, 71, 85, 105);
            }
            else
            {
                right = BatteryHeaderRight();
                rc = BatteryHeaderColor();
            }
            DrawHeaderRow(g, card, "分项电量", right, rc);

            int[] vals = new int[3];
            int[] sts = new int[3];
            bool[] live = new bool[3];
            bool[] chg = new bool[3];
            bool[] fresh = new bool[3];
            if (aapLive)
            {
                vals[0] = _state.LeftBattery; vals[1] = _state.RightBattery; vals[2] = _state.CaseBattery;
                sts[0] = _state.LeftStatus; sts[1] = _state.RightStatus; sts[2] = _state.CaseStatus;
                live[0] = _state.LeftLive; live[1] = _state.RightLive; live[2] = _state.CaseLive;
                chg[0] = _state.LeftStatus == 1; chg[1] = _state.RightStatus == 1; chg[2] = _state.CaseStatus == 1;
                fresh[0] = live[0]; fresh[1] = live[1]; fresh[2] = live[2];
            }
            else
            {
                vals[0] = _left; vals[1] = _right; vals[2] = _case;
                chg[0] = _leftChg; chg[1] = _rightChg; chg[2] = _caseChg;
                fresh[0] = true; fresh[1] = true; fresh[2] = true;
            }
            float cellW = (card.Width - 36f) / 3f;
            string[] label = new string[] { "左耳", "右耳", "充电盒" };
            for (int i = 0; i < 3; i++)
            {
                float x = card.X + 18f + i * cellW;
                int v = vals[i];
                Color c = chg[i] ? Color.FromArgb(255, 37, 99, 235) : AccentDeep;
                Color tc = (v < 0 || !fresh[i]) ? DisabledText : c;
                RectangleF ib = new RectangleF(x + 2f, card.Y + 56f, 22f, 22f);
                if (i == 0) IconPainter.DrawEarbud(g, ib, true, tc, 1.9f);
                else if (i == 1) IconPainter.DrawEarbud(g, ib, false, tc, 1.9f);
                else IconPainter.DrawEarCase(g, ib, tc, 1.9f);
                string txt = (v < 0 || !fresh[i]) ? "--" : (v + "%");
                using (SolidBrush pb = new SolidBrush(tc))
                    g.DrawString(txt, _fBig, pb, new PointF(x + 28f, card.Y + 50f));
                string sub;
                if (v < 0 || !fresh[i]) sub = label[i] + " · 未读到";
                else if (sts[i] == 4) sub = label[i] + " · 不可用";
                else if (sts[i] == 1) sub = label[i] + " · 充电中";
                else if (sts[i] == 2) sub = label[i] + " · 放电中";
                else sub = label[i] + (chg[i] ? " · 充电中" : "");
                using (SolidBrush sb = new SolidBrush(Muted))
                    g.DrawString(sub, _fSmall, sb, new PointF(x + 2f, card.Y + 84f));
            }
        }

        // ── 2. 佩戴与连接 ──

        private void DrawWearCard(Graphics g)
        {
            RectangleF card = _cWear;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawHeaderRow(g, card, "佩戴与连接", _connected ? "实时佩戴检测" : "未连接", Color.FromArgb(228, 71, 85, 105));
            string[] names = new string[] { "左耳 · 佩戴状态", "右耳 · 佩戴状态", "主耳 · 音频主角色" };
            string[] vals = new string[3];
            Color[] cols = new Color[3];
            // 未连接/控制已停止时旧快照里的佩戴状态已失效，不能继续显示「在耳」
            if (_connected && _state.LeftEar != 0) vals[0] = AirPodsAapProtocol.EarStateName(_state.LeftEar); else vals[0] = _connected ? "未知" : "未连接";
            if (_connected && _state.RightEar != 0) vals[1] = AirPodsAapProtocol.EarStateName(_state.RightEar); else vals[1] = _connected ? "未知" : "未连接";
            vals[2] = (_connected && _state.HasPrimary) ? (_state.PrimaryIsLeft ? "左耳" : "右耳") : (_connected ? "未知" : "未连接");
            for (int i = 0; i < 3; i++)
            {
                int st = !_connected ? 0 : (i == 0 ? _state.LeftEar : _state.RightEar);
                if (i < 2) cols[i] = !_connected ? DisabledText : (st == (int)AirPodsEarState.InEar ? Color.FromArgb(255, 5, 150, 105) : (st == 0 ? DisabledText : Color.FromArgb(255, 180, 83, 9)));
                else cols[i] = (_connected && _state.HasPrimary) ? AccentDeep : DisabledText;
            }
            float cellW = (card.Width - 36f) / 3f;
            for (int i = 0; i < 3; i++)
            {
                float x = card.X + 18f + i * cellW;
                using (SolidBrush vb = new SolidBrush(cols[i]))
                    g.DrawString(vals[i], _fMode, vb, new PointF(x + 2f, card.Y + 48f));
                using (SolidBrush sb = new SolidBrush(Muted))
                    g.DrawString(names[i], _fSmall, sb, new PointF(x + 2f, card.Y + 70f));
            }
        }

        // ── 3. 聆听模式 + 自适应噪声等级 ──

        private void DrawModeCard(Graphics g)
        {
            RectangleF card = _cMode;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            string cur;
            bool modeReady = CanSwitchModeNow;
            if (_connected && _state.ListeningMode > 0) cur = (modeReady ? "当前：" : "上次：") + AirPodsAapProtocol.ModeName(_state.ListeningMode);
            else if (_connected) cur = "当前：尚未读取";
            else cur = "未连接";
            Color curColor = (_connected && !modeReady) ? Color.FromArgb(255, 180, 83, 9) : Color.FromArgb(228, 71, 85, 105);
            DrawHeaderRow(g, card, "聆听模式", cur, curColor);

            for (int i = 0; i < 4; i++)
            {
                int mode = ModeForIndex(i);
                RectangleF r = ModeRect(card, i);
                bool supported = CanUseMode(mode, _state.Caps);
                bool selected = _connected && _state.ListeningMode == mode && modeReady;
                bool usable = _connected && !_opBusy && supported && modeReady;
                bool clickable = _connected && !_opBusy && supported;
                string key = "mode" + i;
                bool hover = usable && _hoverKey == key;
                bool pressed = usable && _pressedKey == key;
                // v18.36.1：未连接 / 驱动被阻止 / 未佩戴时也保留点击热区：点击后给出明确原因或处理向导，不再毫无反应
                if (!_opBusy && !_busy && !_engineActionBusy) _hits[key] = r;
                Color panelTop = selected ? Color.FromArgb(245, GlassUi.Current.Primary) : Color.FromArgb(hover ? 235 : (usable ? 180 : 140), 255, 255, 255);
                Color panelBot = selected ? Color.FromArgb(235, GlassUi.Current.PrimaryDeep) : Color.FromArgb(hover ? 190 : (usable ? 135 : 100), 255, 255, 255);
                RectangleF rr = new RectangleF(r.X, r.Y + (pressed ? 2f : 0f), r.Width, r.Height);
                using (GraphicsPath bp = GlassUi.Round(rr, 16f))
                using (LinearGradientBrush bgr = new LinearGradientBrush(rr, panelTop, panelBot, 90f))
                    g.FillPath(bgr, bp);
                using (GraphicsPath bp2 = GlassUi.Round(new RectangleF(rr.X + 0.6f, rr.Y + 0.6f, rr.Width - 1.2f, rr.Height - 1.2f), 15.4f))
                using (Pen pen = new Pen(selected ? Color.FromArgb(120, 255, 255, 255) : Color.FromArgb(usable ? 180 : 90, 148, 163, 184), selected ? 1.6f : 1.1f))
                    g.DrawPath(pen, bp2);

                Color idleFg = clickable ? Color.FromArgb(255, 100, 116, 139) : DisabledText;
                Color fg = selected ? Color.White : (usable ? Color.FromArgb(255, 30, 41, 59) : idleFg);
                Color iconC = selected ? Color.White : (usable ? AccentDeep : idleFg);
                DrawModeGlyph(g, new RectangleF(rr.X + rr.Width / 2f - 13f, rr.Y + 11f, 26f, 26f), mode, iconC, 2.4f);
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    using (SolidBrush tb = new SolidBrush(fg))
                        g.DrawString(AirPodsAapProtocol.ModeShort(mode), _fMode, tb, new RectangleF(rr.X + 4f, rr.Y + 43f, rr.Width - 8f, 20f), sf);
                }
                string sub2 = "";
                if (!_connected) sub2 = "";
                else if (!supported) sub2 = "该型号不支持";
                else if (selected) sub2 = "当前模式";
                else if (!modeReady && _state.ListeningMode == mode) sub2 = "上次模式";
                if (sub2.Length > 0)
                {
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Alignment = StringAlignment.Center;
                        using (SolidBrush sb = new SolidBrush(selected ? Color.FromArgb(225, 255, 255, 255) : DisabledText))
                            g.DrawString(sub2, _fRowSub, sb, new RectangleF(rr.X, rr.Y + 59f, rr.Width, 16f), sf);
                    }
                }
            }

            // 自适应噪声等级滑块（0x2E，0–100）
            bool anlSup = _state.Caps.HasAdaptive;
            bool anlUsable = _connected && !_opBusy && anlSup && modeReady;
            int anlVal = _dragKey == "sliderAnl" ? _dragVal : _state.AdaptiveNoiseLevel;
            using (SolidBrush lb = new SolidBrush(anlSup ? Ink : DisabledText))
                g.DrawString("自适应噪声等级", _fMode, lb, new PointF(card.X + 18f, card.Y + 142f));
            using (SolidBrush sb = new SolidBrush(Muted))
                g.DrawString("0–100", _fRowSub, sb, new PointF(card.X + 18f, card.Y + 164f));
            RectangleF tr = AnlTrackRect(card);
            _sliderRects["sliderAnl"] = tr;
            _hits["sliderAnl"] = new RectangleF(tr.X - 12f, tr.Y - 12f, tr.Width + 24f, tr.Height + 24f);
            DrawSlider(g, tr, anlVal < 0 ? 0 : anlVal, anlUsable, "sliderAnl");
            string anlTxt = anlVal < 0 ? "--" : (anlVal + "%");
            using (StringFormat vf = new StringFormat())
            {
                vf.Alignment = StringAlignment.Far;
                vf.LineAlignment = StringAlignment.Center;
                using (SolidBrush vb = new SolidBrush(anlSup ? AccentDeep : DisabledText))
                    g.DrawString(anlTxt, _fMode, vb, new RectangleF(card.Right - 80f, card.Y + 142f, 62f, 26f), vf);
            }

            string hint;
            if (!_connected)
            {
                if (_inCase) hint = "耳机在充电盒中，取出左右耳后会自动连接电脑。";
                else if (_available) hint = "正在等待 AirPods 连接电脑；请确认耳机已取出并在 Windows 蓝牙中已连接。";
                else hint = "启用 AirPods 控制后即可切换降噪模式。";
            }
            else if (!anlSup && _state.Caps.IsKnown) hint = "当前型号不支持自适应噪声等级；仅支持其能力范围内的聆听模式。";
            else if (!modeReady) hint = (EarsInCaseNow ? "耳机在充电盒中：取出并佩戴后，" : "耳机当前未在耳：佩戴后，") + "才可切换降噪 / 通透 / 自适应与调节噪声等级。";
            else hint = "点击上方模式即可切换；自适应模式下可拖动滑块调节噪声等级。";
            DrawSectionNote(g, card, card.Y + 190f, hint, null);
        }

        private void DrawSlider(Graphics g, RectangleF track, int value, bool enabled, string key)
        {
            float cy = track.Y + track.Height / 2f;
            float th = 6f;
            RectangleF bar = new RectangleF(track.X, cy - th / 2f, track.Width, th);
            using (GraphicsPath bp = GlassUi.Round(bar, 3f))
            using (SolidBrush bb = new SolidBrush(Color.FromArgb(enabled ? 120 : 70, 148, 163, 184)))
                g.FillPath(bb, bp);
            float t = Math.Max(0f, Math.Min(1f, value / 100f));
            float knobX = track.X + 8f + t * (track.Width - 16f);
            float fillW = Math.Max(0f, knobX - track.X);
            if (fillW > 0.5f && enabled)
            {
                RectangleF fill = new RectangleF(track.X, cy - th / 2f, fillW, th);
                using (GraphicsPath fp = GlassUi.Round(fill, 3f))
                using (LinearGradientBrush fb = new LinearGradientBrush(new RectangleF(track.X, fill.Y, Math.Max(1f, fillW), th),
                    Color.FromArgb(235, GlassUi.Current.Primary), Color.FromArgb(235, GlassUi.Current.PrimaryDeep), 0f))
                    g.FillPath(fb, fp);
            }
            bool hot = enabled && (_hoverKey == key || _dragKey == key);
            float kr = hot ? 9.5f : 8.5f;
            using (SolidBrush kb = new SolidBrush(enabled ? Color.White : Color.FromArgb(235, 241, 245)))
                g.FillEllipse(kb, knobX - kr, cy - kr, kr * 2f, kr * 2f);
            using (Pen kp = new Pen(enabled ? Accent : Color.FromArgb(160, 148, 163, 184), 2.2f))
                g.DrawEllipse(kp, knobX - kr + 1.1f, cy - kr + 1.1f, kr * 2f - 2.2f, kr * 2f - 2.2f);
        }

        private static void DrawModeGlyph(Graphics g, RectangleF box, int mode, Color color, float stroke)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            using (Pen pen = new Pen(color, stroke))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                if (mode == AirPodsAapProtocol.ModeAnc)
                {
                    using (GraphicsPath p = GlassUi.Round(box, box.Width / 2f)) g.DrawPath(pen, p);
                    g.DrawLine(pen, cx - 5.5f, cy, cx + 5.5f, cy);
                    g.DrawLine(pen, cx - 3.2f, cy - 3.4f, cx + 3.2f, cy - 3.4f);
                    g.DrawLine(pen, cx - 3.2f, cy + 3.4f, cx + 3.2f, cy + 3.4f);
                }
                else if (mode == AirPodsAapProtocol.ModeTransparency)
                {
                    using (GraphicsPath p = GlassUi.Round(new RectangleF(cx - 10.5f, cy - 7f, 14f, 14f), 7f)) g.DrawPath(pen, p);
                    g.DrawArc(pen, cx + 1f, cy - 6.5f, 8.5f, 13f, -55f, 110f);
                    g.DrawArc(pen, cx + 4f, cy - 9.8f, 12f, 19.6f, -50f, 100f);
                }
                else if (mode == AirPodsAapProtocol.ModeAdaptive)
                {
                    using (GraphicsPath p = GlassUi.Round(box, box.Width / 2f)) g.DrawPath(pen, p);
                    using (SolidBrush b = new SolidBrush(color))
                        g.FillPie(b, cx - 7f, cy - 7f, 14f, 14f, 90f, 180f);
                }
                else
                {
                    using (GraphicsPath p = GlassUi.Round(box, box.Width / 2f)) g.DrawPath(pen, p);
                    g.DrawLine(pen, cx - 5.5f, cy + 5.5f, cx + 5.5f, cy - 5.5f);
                }
            }
        }

        // ── 4. H2 智能功能 ──

        private void DrawSmartCard(Graphics g)
        {
            RectangleF card = _cSmart;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            string conv;
            if (!_connected) conv = "未连接";
            else if (_state.ConversationAwareness == 1) conv = _state.ConversationSpeaking ? "对话感知：检测到正在说话" : "对话感知：开启 · 待命";
            else if (_state.ConversationAwareness == 0) conv = "对话感知：关闭";
            else conv = "对话感知：未读取";
            Color convC = _connected && _state.ConversationAwareness == 1 && _state.ConversationSpeaking
                ? Color.FromArgb(255, 5, 150, 105) : Color.FromArgb(228, 71, 85, 105);
            DrawHeaderRow(g, card, "智能功能", conv, convC);

            for (int i = 0; i < ToggleDefs.Length; i++)
            {
                RectangleF row = ToggleRowRect(card, i);
                bool sup = ToggleSupported(i);
                int val = ToggleStateValue(i);
                bool usable = _connected && !_opBusy && sup;
                string key = "toggle" + i;
                bool hover = usable && _hoverKey == key;
                bool pressed = usable && _pressedKey == key;
                if (usable) _hits[key] = row;
                if (hover)
                {
                    using (GraphicsPath hp = GlassUi.Round(row, 12f))
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
                        g.FillPath(hb, hp);
                }
                if (i > 0)
                {
                    using (Pen sep = new Pen(Color.FromArgb(34, 148, 163, 184), 1f))
                        g.DrawLine(sep, row.X + 6f, row.Y - 2f, row.Right - 6f, row.Y - 2f);
                }
                float rowHover = (pressed ? 2f : 0f);
                using (SolidBrush lb = new SolidBrush(sup ? Ink : DisabledText))
                    g.DrawString(ToggleDefs[i].Label, _fRow, lb, new PointF(row.X + 10f, row.Y + 2f + rowHover));
                string sub = ToggleDefs[i].Sub;
                if (!sup) sub = sub + " · 该型号不支持";
                using (SolidBrush sb = new SolidBrush(sup ? Muted : DisabledText))
                    g.DrawString(sub, _fRowSub, sb, new PointF(row.X + 10f, row.Y + 20f + rowHover));
                // 右侧状态文字
                string vt = !sup ? "不支持" : (!_connected ? "未连接" : (val == 1 ? "开启" : (val == 0 ? "关闭" : "未读取")));
                using (StringFormat vf = new StringFormat())
                {
                    vf.Alignment = StringAlignment.Far;
                    vf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush vb = new SolidBrush(!sup ? DisabledText : (val == 1 && _connected ? AccentDeep : Muted)))
                        g.DrawString(vt, _fSmallB, vb, new RectangleF(row.Right - 128f, row.Y + 4f, 64f, 28f), vf);
                }
                DrawTogglePill(g, new RectangleF(row.Right - 54f, row.Y + 8f, 44f, 22f), val == 1, sup && _connected, hover);
            }

            // 提示音音量滑块（0x1F，15–100，双字节同值）
            using (Pen sep = new Pen(Color.FromArgb(40, 148, 163, 184), 1f))
                g.DrawLine(sep, card.X + 18f, card.Y + 262f, card.Right - 18f, card.Y + 262f);
            int toneVal = _dragKey == "sliderTone" ? _dragVal : _state.ToneVolume;
            using (SolidBrush lb = new SolidBrush(Ink))
                g.DrawString("提示音音量", _fMode, lb, new PointF(card.X + 18f, card.Y + 272f));
            using (SolidBrush sb = new SolidBrush(Muted))
                g.DrawString("15–100%", _fRowSub, sb, new PointF(card.X + 108f, card.Y + 279f));
            RectangleF tr = ToneTrackRect(card);
            _sliderRects["sliderTone"] = tr;
            _hits["sliderTone"] = new RectangleF(tr.X - 12f, tr.Y - 12f, tr.Width + 24f, tr.Height + 24f);
            bool toneUsable = _connected && !_opBusy;
            int tonePct = toneVal < 0 ? 0 : (int)Math.Round((toneVal - 15) * 100f / 85f);
            if (tonePct < 0) tonePct = 0; if (tonePct > 100) tonePct = 100;
            DrawSlider(g, tr, tonePct, toneUsable, "sliderTone");
            string toneTxt = toneVal < 0 ? "--" : (toneVal + "%");
            using (StringFormat vf = new StringFormat())
            {
                vf.Alignment = StringAlignment.Far;
                vf.LineAlignment = StringAlignment.Center;
                using (SolidBrush vb = new SolidBrush(toneVal < 0 ? DisabledText : AccentDeep))
                    g.DrawString(toneTxt, _fMode, vb, new RectangleF(card.Right - 80f, card.Y + 274f, 62f, 26f), vf);
            }
        }

        private static void DrawTogglePill(Graphics g, RectangleF r, bool on, bool enabled, bool hover)
        {
            Color bg = on ? Color.FromArgb(enabled ? 240 : 130, GlassUi.Current.Primary)
                          : Color.FromArgb(enabled ? 110 : 70, 148, 163, 184);
            using (GraphicsPath p = GlassUi.Round(r, r.Height / 2f))
            using (SolidBrush b = new SolidBrush(bg))
                g.FillPath(b, p);
            float d = r.Height - 4f;
            float kx = on ? r.Right - d - 2f : r.X + 2f;
            float ky = r.Y + 2f + (hover && enabled ? 0.4f : 0f);
            using (SolidBrush kb = new SolidBrush(Color.White))
                g.FillEllipse(kb, kx, ky, d, d);
        }

        // ── 5. 耳机柄与提示音 ──

        private void DrawStemCard(Graphics g)
        {
            RectangleF card = _cStem;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawHeaderRow(g, card, "耳机柄与提示音", "", Color.FromArgb(228, 71, 85, 105));

            DrawSegRow(g, card, 0, "麦克风侧", "", new string[] { "自动", "固定右耳", "固定左耳" }, MicValues, _state.MicMode, "mic");
            DrawSegRow(g, card, 1, "连按速度", "", new string[] { "默认", "较慢", "最慢" }, ClickValues, _state.ClickSpeed, "click");
            DrawSegRow(g, card, 2, "按住时长", "", new string[] { "默认", "较短", "最短" }, HoldValues, _state.HoldDuration, "hold");

            using (SolidBrush lb = new SolidBrush(Ink))
                g.DrawString("长按耳机柄切换的模式", _fMode, lb, new PointF(card.X + 18f, card.Y + 184f));
            using (StringFormat hf = new StringFormat())
            {
                hf.Alignment = StringAlignment.Far;
                hf.LineAlignment = StringAlignment.Center;
                using (SolidBrush hb = new SolidBrush(Muted))
                    g.DrawString("至少保留 2 项", _fRowSub, hb, new RectangleF(card.X + 250f, card.Y + 184f, card.Width - 268f, 22f), hf);
            }
            int mask = _state.CycleMask;
            for (int i = 0; i < 4; i++)
            {
                int bit = CycleBits[i];
                string name = AirPodsAapProtocol.CycleModeName(bit);
                bool modeSup = bit == AirPodsAapProtocol.CycleAdaptive ? _state.Caps.HasAdaptive : (bit == AirPodsAapProtocol.CycleOff || _state.Caps.HasAnc || _state.Caps.HasTransparency);
                bool selected = mask >= 0 && (mask & bit) != 0;
                bool usable = _connected && !_opBusy && mask >= 0 && modeSup;
                string key = "cycle" + i;
                RectangleF r = CycleChipRect(card, i);
                bool hover = usable && _hoverKey == key;
                bool pressed = usable && _pressedKey == key;
                if (usable) _hits[key] = r;
                RectangleF rr = new RectangleF(r.X, r.Y + (pressed ? 1.5f : 0f), r.Width, r.Height);
                using (GraphicsPath p = GlassUi.Round(rr, 12f))
                {
                    if (selected)
                    {
                        using (LinearGradientBrush b = new LinearGradientBrush(rr,
                            Color.FromArgb(usable ? 240 : 130, GlassUi.Current.Primary), Color.FromArgb(usable ? 232 : 120, GlassUi.Current.PrimaryDeep), 90f))
                            g.FillPath(b, p);
                    }
                    else
                    {
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(hover ? 230 : 160, 255, 255, 255)))
                            g.FillPath(b, p);
                    }
                }
                using (GraphicsPath p2 = GlassUi.Round(new RectangleF(rr.X + 0.6f, rr.Y + 0.6f, rr.Width - 1.2f, rr.Height - 1.2f), 11.4f))
                using (Pen pen = new Pen(selected ? Color.FromArgb(110, 255, 255, 255) : Color.FromArgb(usable ? 170 : 80, 148, 163, 184), selected ? 1.4f : 1.0f))
                    g.DrawPath(pen, p2);
                Color fg = selected ? Color.White : (usable ? Color.FromArgb(255, 30, 41, 59) : DisabledText);
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush tb = new SolidBrush(fg))
                        g.DrawString(name + (selected ? "  ✓" : ""), _fChip, tb, rr, sf);
                }
                if (!modeSup)
                {
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Alignment = StringAlignment.Center;
                        using (SolidBrush tb = new SolidBrush(DisabledText))
                            g.DrawString("该型号不支持", _fRowSub, tb, new RectangleF(r.X, r.Y + r.Height + 2f, r.Width, 14f), sf);
                    }
                }
            }
            DrawSectionNote(g, card, card.Y + 262f, "点击芯片增删长按切换的模式，至少保留 2 项；修改后以耳机回报为准。", null);
        }

        private void DrawSegRow(Graphics g, RectangleF card, int row, string label, string opcode, string[] names, int[] values, int current, string keyPrefix)
        {
            float ry = card.Y + 44f + row * 44f;
            using (SolidBrush lb = new SolidBrush(Ink))
                g.DrawString(label, _fRow, lb, new PointF(card.X + 18f, ry + 2f));
            using (SolidBrush sb = new SolidBrush(Muted))
            {
                if (!string.IsNullOrEmpty(opcode))
                    g.DrawString(opcode, _fRowSub, sb, new PointF(card.X + 18f, ry + 19f));
            }
            RectangleF seg = StemSegRect(card, row);
            using (GraphicsPath bgp = GlassUi.Round(seg, 12f))
            using (SolidBrush bgb = new SolidBrush(Color.FromArgb(120, 226, 232, 240)))
                g.FillPath(bgb, bgp);
            float innerW = seg.Width - 6f;
            float sw = innerW / 3f;
            int curIdx = -1;
            for (int i = 0; i < 3; i++) if (values[i] == current) curIdx = i;
            for (int i = 0; i < 3; i++)
            {
                RectangleF sr = new RectangleF(seg.X + 3f + i * sw, seg.Y + 3f, sw - 2f, seg.Height - 6f);
                bool selected = curIdx == i;
                bool usable = _connected && !_opBusy;
                string key = keyPrefix + i;
                bool hover = usable && _hoverKey == key;
                if (usable) _hits[key] = sr;
                if (selected)
                {
                    using (GraphicsPath sp = GlassUi.Round(sr, 9.5f))
                    using (LinearGradientBrush b = new LinearGradientBrush(sr,
                        Color.FromArgb(usable ? 242 : 140, GlassUi.Current.Primary), Color.FromArgb(usable ? 232 : 130, GlassUi.Current.PrimaryDeep), 90f))
                        g.FillPath(b, sp);
                }
                else if (hover)
                {
                    using (GraphicsPath sp = GlassUi.Round(sr, 9.5f))
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(110, 255, 255, 255)))
                        g.FillPath(b, sp);
                }
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter; sf.FormatFlags = StringFormatFlags.NoWrap;
                    using (SolidBrush tb = new SolidBrush(selected ? Color.White : (usable ? Color.FromArgb(255, 30, 41, 59) : DisabledText)))
                        g.DrawString(names[i], _fChip, tb, sr, sf);
                }
            }
        }

        // ── 6. 设备信息与重命名 ──

        private void DrawInfoCard(Graphics g)
        {
            RectangleF card = _cInfo;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawHeaderRow(g, card, "设备信息与重命名", "", Color.FromArgb(228, 71, 85, 105));

            bool usable = _connected && !_opBusy;
            RectangleF rb = RenameBtn;
            bool hov = usable && (_hoverKey == "rename" || _pressedKey == "rename");
            if (usable) _hits["rename"] = rb;
            GlassUi.DrawGlassButton(g, rb, "重命名", _fButton, hov, usable && _pressedKey == "rename", false, false, usable);

            string nameVal = string.IsNullOrEmpty(_state.DeviceName) ? _deviceName : _state.DeviceName;
            string modelVal;
            if (_state.Caps.IsKnown)
                modelVal = (string.IsNullOrEmpty(_state.ModelNumber) ? "" : _state.ModelNumber + " · ") + _state.Caps.ChineseName;
            else
                modelVal = _deviceName + "（未识别型号）";
            string fwVal = string.IsNullOrEmpty(_state.Firmware) ? "未读取" : _state.Firmware;
            string[] labels = new string[] { "设备名称", "型号 / 能力", "固件版本", "充电盒序列号", "左耳序列号", "右耳序列号" };
            string[] vals = new string[] { nameVal, modelVal, fwVal,
                _state.MetadataSeen ? _state.SerialMasked(_state.CaseSerial) : "未读取",
                _state.MetadataSeen ? _state.SerialMasked(_state.LeftSerial) : "未读取",
                _state.MetadataSeen ? _state.SerialMasked(_state.RightSerial) : "未读取" };
            for (int i = 0; i < labels.Length; i++)
            {
                float y = card.Y + 46f + i * 23f;
                using (SolidBrush lb = new SolidBrush(Muted))
                    g.DrawString(labels[i], _fSmall, lb, new PointF(card.X + 18f, y));
                using (StringFormat vf = new StringFormat())
                {
                    vf.Trimming = StringTrimming.EllipsisCharacter;
                    vf.FormatFlags = StringFormatFlags.NoWrap;
                    using (SolidBrush vb = new SolidBrush(i == 0 ? Ink : Color.FromArgb(255, 30, 41, 59)))
                        g.DrawString(vals[i], i == 0 ? _fSmallB : _fSmall, vb, new RectangleF(card.X + 118f, y - 1f, card.Width - 136f - 96f, 20f), vf);
                }
            }
            DrawSectionNote(g, card, card.Y + 188f, "设备信息读取自耳机；重命名会写入耳机。序列号仅脱敏显示在内存，不写入磁盘或日志。", null);
        }

        // ── 7. AAP 通道与诊断 ──

        private string ChipText()
        {
            if (_busy || _engineActionBusy) return _engineActionBusy ? ((_engineBusyNote ?? "").IndexOf("插件", StringComparison.Ordinal) >= 0 ? "正在下载插件" : "正在接管蓝牙") : "检测中";
            if (_simulated) return _connected ? "模拟会话 · 已连接" : "模拟会话 · 安全模式";
            if (_connected) return "AAP 直连引擎 · 已就绪";
            if (_available) return "AAP 通道在线 · 等待状态";
            AirPodsEngineStatus st = _engineStatus;
            if (st == null) return "读取引擎状态";
            if (!st.EnginePresent) return "待下载控制插件";
            if (EngineTakeoverActive(st)) return "直连引擎启动中";
            return "未接管蓝牙 · 待启用";
        }

        private Color ChipColor()
        {
            if (_busy || _engineActionBusy) return AccentDeep;
            if (_connected) return Color.FromArgb(255, 5, 150, 105);
            if (_available || EngineTakeoverActive(_engineStatus)) return Color.FromArgb(255, 180, 83, 9);
            AirPodsEngineStatus st = _engineStatus;
            if (st != null && (string.IsNullOrEmpty(st.AdapterName) || (!st.TakeoverAllowed && !string.IsNullOrEmpty(st.TakeoverReason)))) return Color.FromArgb(255, 185, 28, 28);
            return Color.FromArgb(255, 100, 116, 139);
        }

        private void DrawDiagCard(Graphics g)
        {
            RectangleF card = _cDiag;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawHeaderRow(g, card, "高级诊断（协议 / 直连引擎）", "", Color.FromArgb(228, 71, 85, 105));
            // 状态徽标
            string chip = ChipText();
            Color chipFg = ChipColor();
            float cw = g.MeasureString(chip, _fSmallB).Width + 20f;
            RectangleF cr = new RectangleF(card.Right - 18f - cw, card.Y + 13f, cw, 24f);
            using (GraphicsPath cp = GlassUi.Round(cr, 12f))
            using (SolidBrush cb = new SolidBrush(Color.FromArgb(26, chipFg)))
                g.FillPath(cb, cp);
            using (StringFormat cf = new StringFormat())
            {
                cf.Alignment = StringAlignment.Center; cf.LineAlignment = StringAlignment.Center;
                using (SolidBrush fb2 = new SolidBrush(chipFg))
                    g.DrawString(chip, _fSmallB, fb2, cr, cf);
            }
            // 按钮：重新检测 / 安全模式 / 参考协议项目
            bool idle = !_busy && !_engineActionBusy;
            RectangleF rRe = RecheckBtn, rSafe = SafeBtn, rEng = EngineBtn;
            bool reHover = idle && (_hoverKey == "recheck" || _pressedKey == "recheck");
            GlassUi.DrawGlassButton(g, rRe, _busy ? "检测中…" : "重新检测", _fButton, reHover, idle && _pressedKey == "recheck", false, false, idle);
            if (idle) _hits["recheck"] = rRe;
            bool safeOn = _channel != null && _channel.SafeMode;
            bool safeEnabled = _channel != null && _available && !_opBusy && idle;
            bool saHover = safeEnabled && (_hoverKey == "safemode" || _pressedKey == "safemode");
            GlassUi.DrawGlassButton(g, rSafe, safeOn ? "退出安全 / 游戏模式" : "进入安全 / 游戏模式", _fButton, saHover, safeEnabled && _pressedKey == "safemode", false, safeOn, safeEnabled);
            if (safeEnabled) _hits["safemode"] = rSafe;
            string engKey = EngineButtonKey();
            string engLabel = EngineButtonLabel(engKey);
            bool engHover = idle && (_hoverKey == "engine" || _pressedKey == "engine");
            GlassUi.DrawGlassButton(g, rEng, engLabel, _fButton, engHover, idle && _pressedKey == "engine", false, false, idle);
            if (idle) _hits["engine"] = rEng;

            IAirPodsAapChannel ch = _channel;
            bool svc = false, conn = false, safe = false;
            long rx = 0, tx = 0; int reason = -1; string err = ""; string stage = "未连接";
            if (ch != null)
            {
                try
                {
                    svc = ch.ServiceOnline; conn = ch.AapConnected; safe = ch.SafeMode;
                    rx = ch.PacketsRx; tx = ch.PacketsTx; reason = ch.LastDisconnectReason; err = ch.LastError ?? ""; stage = ch.InitStage ?? "";
                }
                catch { }
            }
            if (string.IsNullOrEmpty(err) && !string.IsNullOrEmpty(_engineError)) err = _engineError;
            bool errShown = !string.IsNullOrEmpty(err);
            AirPodsEngineStatus stD = _engineStatus;
            string adapterDesc = stD == null ? "读取中" : (string.IsNullOrEmpty(stD.AdapterName) ? "未发现 USB 蓝牙适配器" : (stD.AdapterName + " · " + (string.IsNullOrEmpty(stD.AdapterService) ? "未知服务" : stD.AdapterService)));
            string apDesc = (stD == null || string.IsNullOrEmpty(stD.AirPodsName)) ? "未发现已配对 AirPods" : (stD.AirPodsName + (stD.AirPodsConnected ? " · 已连接" : " · 未连接"));
            string[] lines = new string[]
            {
                "直连引擎：" + EngineSummaryText(),
                "蓝牙适配器：" + adapterDesc + " · 接管许可：" + (stD != null && stD.TakeoverAllowed ? "允许" : "受限"),
                "目标耳机：" + apDesc + " · usbip-win2：" + (stD != null && stD.UsbipPresent ? "已安装" : "未安装"),
                "AAP 通道：" + (svc ? "已打开" : "未打开") + (_simulated ? "（离线模拟）" : "") + " · AAP 会话：" + (conn ? "已建立" : "未建立") + " · 安全/游戏：" + (safe ? "开" : "关") + " · 初始化：" + stage,
                "蓝牙接管：" + (EngineTakeoverActive(stD) ? "已接管（仅拦截本副 AirPods 的 AAP 0x1001，其它设备透传）" : "未接管（原厂蓝牙驱动）") + " · 数据帧：RX " + rx + " · TX " + tx,
                "最近错误：" + (errShown ? err : "无") + (reason >= 0 ? " · 断开原因码：" + reason : ""),
                "协议栈：0x0004 电池 · 0x0006 佩戴 · 0x0008 主耳 · 0x0009 控制 · 0x000D 模式 · 0x001D 元数据"
            };
            for (int i = 0; i < lines.Length; i++)
            {
                using (StringFormat lf = new StringFormat())
                {
                    lf.Trimming = StringTrimming.EllipsisCharacter;
                    lf.FormatFlags = StringFormatFlags.NoWrap;
                    using (SolidBrush lb = new SolidBrush(i == 5 && errShown ? Color.FromArgb(255, 180, 83, 9) : Color.FromArgb(235, 51, 65, 85)))
                        g.DrawString(lines[i], i == 5 ? _fSmallB : _fSmall, lb, new RectangleF(card.X + 18f, card.Y + 84f + i * 16.5f, card.Width - 36f, 18f), lf);
                }
            }
            string guide;
            if (_simulated)
                guide = "当前为离线模拟会话（演示数据），用于预览 H2 完整能力与界面交互；模拟会话同样遵守协议约束：自适应 / 对话感知等按型号能力矩阵启用或禁用，长按切换至少保留 2 项。真实耳机由自研直连引擎（WinUSB + usbip-win2 + L2CAP 0x1001 AAP）控制。";
            else if (_available && _connected)
                guide = "自研直连引擎会话已建立。引擎临时把 USB 蓝牙适配器切到 WinUSB，并通过官方签名 usbip-win2 在本机挂回 Windows 蓝牙栈；只对这副 AirPods 拦截 Apple AAP（L2CAP PSM 0x1001），其它蓝牙设备与 A2DP / HFP 音频原样透传。聆听模式 0x0D 由耳机真实回报确认；其余 H2 设置（0x2E / 0x28 / 0x26 / 0x1B / 0x25 / 0x01 / 0x17 / 0x18 / 0x1A / 0x1F / 0x31）静默生效。点击「停止并恢复蓝牙」或退出掌外会立即还原原厂蓝牙驱动。";
            else if (_available)
                guide = "直连引擎在线，正在等待 AirPods 重新连接并回报状态（通常 5–15 秒）。若超过 20 秒仍无状态，请确认 AirPods 已取出并与 Windows 蓝牙连接；也可点击「停止并恢复蓝牙」后重新启用。";
            else if (stD != null && EngineTakeoverActive(stD))
                guide = "正在临时接管蓝牙适配器并启动隐藏宿主，首次约需 10–40 秒；完成前请不要重复点击。";
            else if (stD != null && !stD.EnginePresent)
                guide = "尚未安装 Apple AirPods 控制插件（apple-airpods）：识别到 AirPods 后掌外会自动联机下载到 plugins\\apple-airpods（压缩包约 0.3 MB，只安装插件、不动蓝牙）；也可以点击上方「获取插件并启用控制」或「重新检测」。";
            else if (stD != null && string.IsNullOrEmpty(stD.AdapterName))
                guide = "未发现可用的 USB 蓝牙适配器：本方案仅支持 USB 蓝牙适配器（主板内置蓝牙无法安全虚拟化）。";
            else if (stD != null && EngineBlockReason(stD).Length > 0)
                guide = "暂时无法启用：" + EngineBlockReason(stD) + "。";
            else
                guide = "尚未启用 AirPods 控制。点击上方「启用 AirPods 控制」会先弹出明确的蓝牙接管提示并请你确认：确认后引擎才临时把 USB 蓝牙适配器切到 WinUSB（约 5–15 秒短暂断开后恢复），Secure Boot 可保持开启，无需改 BIOS。";
            using (StringFormat gf = new StringFormat())
            {
                gf.Trimming = StringTrimming.Character;
                gf.FormatFlags = StringFormatFlags.LineLimit;
                using (SolidBrush gb = new SolidBrush(Color.FromArgb(235, 51, 65, 85)))
                    g.DrawString(guide, _fSmall, gb, new RectangleF(card.X + 18f, card.Y + 204f, card.Width - 36f, card.Height - 212f), gf);
            }
        }

        private void DrawScrollbar(Graphics g)
        {
            float max = Math.Max(0f, _contentH - ViewH);
            if (max <= 1f) return;
            float trackX = W - 13f, trackY = ViewTop + 6f, trackH = ViewH - 12f;
            using (GraphicsPath tp = GlassUi.Round(new RectangleF(trackX, trackY, 4.5f, trackH), 2.2f))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(38, 100, 116, 139)))
                g.FillPath(tb, tp);
            float thumbH = Math.Max(36f, trackH * (ViewH / _contentH));
            float t = _scrollY / max;
            float thumbY = trackY + t * (trackH - thumbH);
            using (GraphicsPath sp = GlassUi.Round(new RectangleF(trackX, thumbY, 4.5f, thumbH), 2.2f))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(130, 100, 116, 139)))
                g.FillPath(sb, sp);
        }

        private void DrawStatusDock(Graphics g)
        {
            RectangleF dock = new RectangleF(14f, H - StatusH + 4f, W - 28f, StatusH - 10f);
            GlassUi.DrawGlassPanel(g, dock, 14f, 180, 140, Color.White, true, 40, 5f);
            Color sc;
            if (_statusKind == "ok") sc = Color.FromArgb(255, 5, 150, 105);
            else if (_statusKind == "err") sc = Color.FromArgb(255, 202, 38, 38);
            else sc = AccentDeep;
            using (SolidBrush dot = new SolidBrush(sc))
                g.FillEllipse(dot, dock.X + 12f, dock.Y + dock.Height / 2f - 4f, 8f, 8f);
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.Character;
                sf.FormatFlags = StringFormatFlags.LineLimit;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush sb = new SolidBrush(sc))
                    g.DrawString(_status ?? "", _fSmallB, sb, new RectangleF(dock.X + 26f, dock.Y + 1f, dock.Width - 26f - 64f, dock.Height - 2f), sf);
            }
            using (StringFormat rf = new StringFormat())
            {
                rf.Alignment = StringAlignment.Far;
                rf.LineAlignment = StringAlignment.Center;
                using (SolidBrush rb = new SolidBrush(DisabledText))
                    g.DrawString("滚轮滚动", _fRowSub, rb, new RectangleF(dock.Right - 64f, dock.Y + 1f, 54f, dock.Height - 2f), rf);
            }
        }
    }

    /// <summary>重命名 AirPods 的小型输入对话框（AAP 0x001A，UTF-8 最多 60 字节）。</summary>
    public sealed class AirPodsRenameDialog : Form
    {
        private readonly TextBox _box;
        private readonly Label _tip;
        public string NewName = "";

        public AirPodsRenameDialog(string current)
        {
            Text = "重命名 AirPods";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(392, 150);
            BackColor = Color.FromArgb(244, 249, 255);
            Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular, GraphicsUnit.Point);
            Label lb = new Label();
            lb.Text = "新的设备名称（写入耳机后立即生效，界面同步更新）：";
            lb.AutoSize = false; lb.Location = new Point(16, 14); lb.Size = new Size(360, 20);
            Controls.Add(lb);
            _box = new TextBox();
            _box.Text = current ?? "";
            _box.Location = new Point(16, 40); _box.Size = new Size(360, 26);
            _box.MaxLength = 60;
            Controls.Add(_box);
            _tip = new Label();
            _tip.Text = "最多约 20 个汉字，不能为空或含控制字符";
            _tip.AutoSize = false; _tip.Location = new Point(16, 70); _tip.Size = new Size(360, 18);
            _tip.ForeColor = Color.FromArgb(100, 116, 139);
            Controls.Add(_tip);
            Button ok = new Button();
            ok.Text = "写入耳机"; ok.Location = new Point(196, 104); ok.Size = new Size(86, 30);
            ok.Click += delegate { TryAccept(); };
            Controls.Add(ok);
            Button cancel = new Button();
            cancel.Text = "取消"; cancel.Location = new Point(290, 104); cancel.Size = new Size(86, 30);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
            AcceptButton = ok; CancelButton = cancel;
            _box.SelectAll();
        }

        private void TryAccept()
        {
            string t = (_box.Text ?? "").Trim();
            bool bad = false;
            for (int i = 0; i < t.Length; i++) if (char.IsControl(t[i])) { bad = true; break; }
            if (t.Length == 0 || bad)
            {
                _tip.Text = "名称无效：不能为空或包含控制字符";
                _tip.ForeColor = Color.FromArgb(185, 28, 28);
                return;
            }
            if (Encoding.UTF8.GetByteCount(t) > 60)
            {
                _tip.Text = "名称过长：UTF-8 编码后为 " + Encoding.UTF8.GetByteCount(t) + " 字节，最多 60 字节（约 20 个汉字）";
                _tip.ForeColor = Color.FromArgb(185, 28, 28);
                return;
            }
            NewName = t;
            DialogResult = DialogResult.OK;
        }
    }
}
