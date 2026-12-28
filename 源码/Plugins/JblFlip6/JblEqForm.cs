using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// JBL Flip 6 设备设置页（v18.10，已注册到全局 DevicePageRegistry，卡片入口/动画统一）：
    /// 1) 系统音量 / 静音：通过 Windows 核心音频（A2DP 播放端点 → AVRCP）直接控制音响，读写即时生效；
    /// 2) 音乐模式 · 官方预设：JBL Headphones 5.38.2 官方 standard_preset_eq.json 的 10 段预设折算为
    ///    Flip 6 SimpleEQ 三频五档（-2…+2），点选即写入并回读确认，回读不一致时如实报错；
    /// 3) 自定义音效：拖动低音/中音/高音滑块松手即自动写入（与官方 onStopTrackingTouch→handleProgress 一致），
    ///    可保存为「我的音效」（本地 data\jbl-eq-presets.json，最多 4 个，右键删除），「恢复官方默认」发送类别 1；
    ///    注：Flip 6 固件只接受每段 5 档（scope=2 → 2×scope+1），不是硬件连续无级调节；
    /// 4) 按键提示音：JBL Portable 官方 Feedback Tone 协议（命令 101/102/103）；
    /// 5) PartyBoost 串联：JBL Portable 官方 RoleCheck（23 → 22）读取角色、SetLinkMode（106 → 107）开关，
    ///    状态以 MASTER/SLAVE/STANDBY 为已开启，NORMAL 为关闭，写入后自动回读角色确认。
    /// 官方 App 在 Android 走经典蓝牙上的 GATT（BR/EDR）；Windows 桌面不开放该通道，但 Flip 6 的 BLE 侧
    /// 暴露同一个 JBL 自定义 GATT 服务，实测可读写；打开页面时自动连接并读取，失败如实提示不伪造成功。
    /// </summary>
    public sealed class JblEqForm : Form
    {
        private const float W = 580f;
        private const float H = 1036f;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private readonly string _deviceName;
        private readonly string _displayName;
        private readonly JblSpeakerModel _model;
        private readonly bool _fullControl;

        // 音量（Windows AVRCP）
        private AudioEndpointSession _vol;
        private int _volValue = 50;
        private bool _volMuted;
        private string _volError = "";
        private bool _dragVol;
        private DateTime _lastVolApplyUtc = DateTime.MinValue;
        private DateTime _nextVolPollUtc = DateTime.MinValue;

        // 官方音效（JBL SimpleEQ，官方档位 -2…+2）
        private readonly int[] _vals = new int[] { 0, 0, 0 };
        private readonly int[] _appliedVals = new int[] { 0, 0, 0 };
        private bool _eqReady;
        private bool _eqTesting;
        private bool _hasState;
        private bool _localCustomActive;
        private JblEqState _lastState;
        private string _eqMsg = "正在连接 JBL 官方控制通道…";
        // 音乐模式写入回执/回读核对
        private string _pendingModeKey = "";
        private string _pendingModeName = "";
        private int _pendingBass;
        private int _pendingMid;
        private int _pendingTreble;
        private int _pendingSavedIndex = -1;
        private readonly List<JblSavedEqPreset> _savedPresets = new List<JblSavedEqPreset>();
        private int _activeSavedIndex = -1;
        // 官方按键提示音（Feedback Tone）：-1 未知、0 关、1 开
        private int _feedbackTone = -1;
        // 官方 PartyBoost（设置页打开时随 ReadAll 一起读取角色：0 普通 / 1 主机 / 2 从机 / 3 待机）
        private int _partyRole = JblEqResult.PartyRoleNotRead;
        private string _partyMsg = "正在读取 PartyBoost 状态…";
        // 掌外 Link v1 心跳保活：连接就绪后每 12 秒发一次轻量 RoleCheck，检测链路是否还活着
        private DateTime _nextHeartbeatUtc = DateTime.MaxValue;
        private bool _heartbeatRunning;

        // 通用状态
        private bool _busy;
        private string _status = "正在连接 JBL 自定义 GATT 服务（主动扫描 + 服务发现）…";
        private string _statusKind = "info";
        private string _hoverKey = "";
        private string _pressedKey = "";
        private bool _dragging;
        private int _dragBand = -1;
        private Point _dragOffset;
        private float _animClock;
        private DateTime _swStart = DateTime.UtcNow;
        private double _lastTickMs = -1;

        private Bitmap _wall;
        private readonly System.Windows.Forms.Timer _animTimer;
        private readonly Dictionary<string, RectangleF> _hits = new Dictionary<string, RectangleF>();

        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 14.4f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fH2 = new Font("Microsoft YaHei UI", 11.4f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fH3 = new Font("Microsoft YaHei UI", 9.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fVolVal = new Font("Microsoft YaHei UI", 15.0f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBand = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmallB = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fVal = new Font("Microsoft YaHei UI", 11.0f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold, GraphicsUnit.Point);

        public JblEqForm(string deviceName) : this(deviceName, JblCatalog.MatchSpeaker(deviceName)) { }

        public JblEqForm(string deviceName, JblSpeakerModel model)
        {
            _model = model;
            string raw = string.IsNullOrEmpty(deviceName) ? "" : deviceName.Trim();
            _displayName = (_model != null && !string.IsNullOrEmpty(_model.Name)) ? _model.Name : (raw.Length > 0 ? raw : "JBL 便携音响");
            // 音频端点匹配用实际设备名；为空或非 Flip 6 时退回型号名，避免把其他 JBL 型号误写成 Flip 6
            _deviceName = raw.Length > 0 ? raw : _displayName;
            _fullControl = _model != null && _model.FullControlVerified;
            LoadSavedPresets();
            Text = _displayName + " · 设备设置";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            // 不再置顶：页面只在打开/切换时激活到前台，切到其他应用后随普通窗口一起退到后面
            TopMost = false;
            KeyPreview = true;
            BackColor = Color.FromArgb(238, 246, 255);
            DoubleBuffered = true;
            ClientSize = new Size((int)W, (int)H);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { _wall = GlassUi.LoadBackdropBlur(96, 92); } catch { _wall = null; }
            _animTimer = new System.Windows.Forms.Timer();
            _animTimer.Interval = 50;
            _animTimer.Tick += delegate
            {
                double ms = (DateTime.UtcNow - _swStart).TotalMilliseconds;
                if (_lastTickMs >= 0) _animClock += (float)((ms - _lastTickMs) / 1000.0);
                _lastTickMs = ms;
                if (DateTime.UtcNow >= _nextVolPollUtc)
                {
                    _nextVolPollUtc = DateTime.UtcNow.AddMilliseconds(750);
                    PollVolume();
                }
                if (_eqReady && !_busy && !_eqTesting && DateTime.UtcNow >= _nextHeartbeatUtc)
                {
                    MaybeHeartbeat();
                }
                if (_eqTesting)
                {
                    string pt = JblEqClient.ProgressText;
                    if (!string.IsNullOrEmpty(pt) && _eqMsg != pt) _eqMsg = pt;
                }
                Invalidate();
            };
            _animTimer.Start();
        }

        public bool IsBusy { get { return _busy; } }

        private static Color Ink { get { return GlassUi.Ink; } }
        private static Color Muted { get { return Color.FromArgb(255, 71, 85, 105); } }
        private static Color SoftInk { get { return Color.FromArgb(255, 30, 41, 59); } }
        private static Color Accent { get { return GlassUi.Current.Primary; } }
        private static Color AccentDeep { get { return GlassUi.Current.PrimaryDeep; } }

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
                int pref = 1;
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

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Activate(); BringToFront(); } catch { }
            if (_fullControl) BeginDetect(false);
            else BeginLimitedDetect(false);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _nextHeartbeatUtc = DateTime.MaxValue;
            _eqReady = false;
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            try { if (_vol != null) { _vol.Dispose(); _vol = null; } } catch { }
            try { if (_wall != null) { _wall.Dispose(); _wall = null; } } catch { }
            try
            {
                // 先请求取消（若有连接/重试在后台进行，它会在下一次检查点退出并恢复 BLE 扫描）
                try { JblEqClient.CancelPending(); } catch { }
                // 若后台正在做蓝牙连接，不在 UI 线程同步等待其锁；后台完成后由该线程关闭复用会话并释放主动扫描
                ThreadPool.QueueUserWorkItem(delegate { try { JblEqClient.CloseSession(); } catch { } });
            }
            catch { }
            try
            {
                _fTitle.Dispose(); _fSub.Dispose(); _fH2.Dispose(); _fH3.Dispose(); _fVolVal.Dispose(); _fBand.Dispose();
                _fSmall.Dispose(); _fSmallB.Dispose(); _fVal.Dispose(); _fButton.Dispose();
            }
            catch { }
            base.OnFormClosed(e);
        }

        // ───────────────────────── 音量（Windows AVRCP） ─────────────────────────

        private bool VolReady { get { return _vol != null && _vol.IsOpen; } }

        private void RefreshVolumeSession()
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
                }
                else
                {
                    _volError = st.Error ?? "读取音量失败";
                }
            }
        }

        private void PollVolume()
        {
            if (_dragVol || !VolReady) return;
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

        private void SetVolumeQuiet(int percent, bool force)
        {
            if (!VolReady) return;
            if (!force && (DateTime.UtcNow - _lastVolApplyUtc).TotalMilliseconds < 70) return;
            _lastVolApplyUtc = DateTime.UtcNow;
            string err;
            if (!_vol.TrySetVolume(percent, out err))
            {
                _statusKind = "err";
                _status = "音量设置失败：" + err;
            }
        }

        private void ToggleMute()
        {
            if (!VolReady) return;
            bool target = !_volMuted;
            string err;
            if (_vol.TrySetMute(target, out err))
            {
                _volMuted = target;
                _statusKind = "ok";
                _status = target ? "音响已静音（Windows AVRCP）" : "已取消静音（Windows AVRCP）";
            }
            else
            {
                _statusKind = "err";
                _status = "静音设置失败：" + err;
            }
            Invalidate();
        }

        // ───────────────────────── 我的音效（本地保存，最多 4 个） ─────────────────────────

        private const int MaxSavedPresets = 4;

        private static string SavedPresetsPath
        {
            get { return Path.Combine(AppPaths.DataDir, "jbl-eq-presets.json"); }
        }

        private void LoadSavedPresets()
        {
            _savedPresets.Clear();
            try
            {
                if (!File.Exists(SavedPresetsPath)) return;
                string raw = File.ReadAllText(SavedPresetsPath, Encoding.UTF8);
                if (string.IsNullOrEmpty(raw)) return;
                List<JblSavedEqPreset> list = new JavaScriptSerializer().Deserialize<List<JblSavedEqPreset>>(raw);
                if (list == null) return;
                for (int i = 0; i < list.Count && _savedPresets.Count < MaxSavedPresets; i++)
                {
                    JblSavedEqPreset p = list[i];
                    if (p == null) continue;
                    string nm = (p.Name ?? "").Trim();
                    if (nm.Length == 0) continue;
                    if (nm.Length > 12) nm = nm.Substring(0, 12);
                    JblSavedEqPreset item = new JblSavedEqPreset();
                    item.Name = nm;
                    item.Bass = JblEqProtocol.ClampLevel(p.Bass);
                    item.Mid = JblEqProtocol.ClampLevel(p.Mid);
                    item.Treble = JblEqProtocol.ClampLevel(p.Treble);
                    _savedPresets.Add(item);
                }
            }
            catch { _savedPresets.Clear(); }
        }

        private void PersistSavedPresets()
        {
            try
            {
                string dir = Path.GetDirectoryName(SavedPresetsPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string json = new JavaScriptSerializer().Serialize(_savedPresets);
                File.WriteAllText(SavedPresetsPath, json, new UTF8Encoding(false));
            }
            catch { }
        }

        private string ActiveModeKey()
        {
            if (!_eqReady || !_hasState) return "";
            if (_lastState == null) return _localCustomActive ? "custom" : "";
            if (_lastState.HasAllBands && _activeSavedIndex >= 0 && _activeSavedIndex < _savedPresets.Count)
            {
                JblSavedEqPreset sp = _savedPresets[_activeSavedIndex];
                if (sp.Bass == _lastState.Bass && sp.Mid == _lastState.Mid && sp.Treble == _lastState.Treble)
                    return "saved:" + _activeSavedIndex;
            }
            JblEqPreset off = JblEqPresets.MatchOfficial(_lastState);
            if (off != null) return off.Key;
            if (_lastState.IsEffectivelyDefault) return "standard";
            return "custom";
        }

        private string ActiveModeLabel()
        {
            string k = ActiveModeKey();
            if (k.Length == 0) return _eqTesting ? "读取中" : (_eqReady ? "状态未回读" : "未连接");
            if (k == "custom") return "当前：自定义";
            if (k.StartsWith("saved:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(k.Substring(6), out idx) && idx >= 0 && idx < _savedPresets.Count)
                    return "当前：" + _savedPresets[idx].Name;
                return "当前：自定义";
            }
            JblEqPreset p = JblEqPresets.Find(k);
            return p != null ? ("当前：" + p.Name) : "状态未回读";
        }

        private void TrySavePreset()
        {
            if (_busy) return;
            if (!_eqReady || _lastState == null || !_lastState.HasAllBands)
            {
                _statusKind = "err";
                _status = "尚未回读到音响当前音效状态，无法保存；请先点「重新读取」确认已连接后再保存。";
                Invalidate();
                return;
            }
            if (_savedPresets.Count >= MaxSavedPresets)
            {
                _statusKind = "err";
                _status = "「我的音效」最多保存 " + MaxSavedPresets + " 个；右键点击已有音效即可删除，再保存新的。";
                Invalidate();
                return;
            }
            List<string> names = new List<string>();
            for (int i = 0; i < _savedPresets.Count; i++) names.Add(_savedPresets[i].Name);
            using (JblPresetNameDialog dlg = new JblPresetNameDialog("我的音效 " + (_savedPresets.Count + 1),
                names, _vals[0], _vals[1], _vals[2]))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string nm = (dlg.ResultName ?? "").Trim();
                if (nm.Length == 0) return;
                JblSavedEqPreset item = new JblSavedEqPreset();
                item.Name = nm;
                item.Bass = _vals[0];
                item.Mid = _vals[1];
                item.Treble = _vals[2];
                _savedPresets.Add(item);
                PersistSavedPresets();
                _statusKind = "ok";
                _status = "已保存我的音效「" + nm + "」：低音 " + JblEqProtocol.LevelText(_vals[0]) + " / 中音 "
                    + JblEqProtocol.LevelText(_vals[1]) + " / 高音 " + JblEqProtocol.LevelText(_vals[2])
                    + "；点击即可切换，右键可删除。";
                Invalidate();
            }
        }

        // ───────────────────────── 官方控制（SimpleEQ + Feedback Tone） ─────────────────────────

        /// <summary>品牌插件中尚未验证专属控制的 JBL 型号：只启用 Windows 系统音量与型号资料，不伪装已连接官方 GATT。</summary>
        private void BeginLimitedDetect(bool userAction)
        {
            if (_busy) return;
            _eqReady = false;
            _eqTesting = false;
            _nextHeartbeatUtc = DateTime.MaxValue;
            _heartbeatRunning = false;
            RefreshVolumeSession();
            if (VolReady)
            {
                _statusKind = "ok";
                _status = "系统音量已就绪（Windows AVRCP）；" + _displayName + " 已收录，型号资料与适配级别见下方。";
            }
            else
            {
                _statusKind = "err";
                _status = "未找到音响播放端点：" + (_volError ?? "请确认音响已连接并播放音频") + "；可点「重新检测」重试。";
            }
            Invalidate();
        }

        private void BeginDetect(bool userAction)
        {
            if (_busy) return;
            RefreshVolumeSession();
            bool volOk = VolReady;
            if (volOk)
            {
                _statusKind = "ok";
                _status = "系统音量控制已就绪（Windows AVRCP）；" + (userAction ? "正在重新读取官方控制通道…" : "正在连接 JBL 官方控制通道…");
            }
            else
            {
                _statusKind = "err";
                _status = "未找到音响播放端点：" + _volError;
            }

            _eqReady = false;
            _eqTesting = true;
            _hasState = false;
            _localCustomActive = false;
            _lastState = null;
            _activeSavedIndex = -1;
            _pendingModeKey = "";
            _pendingModeName = "";
            _pendingSavedIndex = -1;
            _feedbackTone = -1;
            _partyRole = JblEqResult.PartyRoleNotRead;
            _partyMsg = "正在读取 PartyBoost 状态…";
            _nextHeartbeatUtc = DateTime.MaxValue;
            _heartbeatRunning = false;
            _eqMsg = "正在建立掌外 Link v1 会话：先主动扫描取得 Flip 6 最新广播地址，再暂停其他 BLE 扫描、连接并握手，随后读取官方音效状态。通常 1–5 秒完成；若音响暂时拒绝服务发现会自动重试，失败时如实提示。";
            _busy = true;
            Invalidate();
            Thread t = new Thread(delegate()
            {
                JblEqResult r = null;
                try { r = JblEqClient.ReadAll(4200, 2200); }
                catch (Exception ex) { r = new JblEqResult { Error = ex.Message }; }
                PostResult("load", r, false);
            });
            t.IsBackground = true;
            t.Start();
        }

        private void BeginSelectPreset(JblEqPreset p)
        {
            if (_busy || !_eqReady || p == null) return;
            _pendingModeKey = p.Key;
            _pendingModeName = "音乐模式「" + p.Name + "」";
            _pendingSavedIndex = -1;
            _pendingBass = p.Bass;
            _pendingMid = p.Mid;
            _pendingTreble = p.Treble;
            if (p.IsDefault)
            {
                BeginReset();
                return;
            }
            _vals[0] = p.Bass;
            _vals[1] = p.Mid;
            _vals[2] = p.Treble;
            _activeSavedIndex = -1;
            BeginApply();
        }

        private void BeginSelectSaved(int index)
        {
            if (_busy || !_eqReady || index < 0 || index >= _savedPresets.Count) return;
            JblSavedEqPreset p = _savedPresets[index];
            _pendingModeKey = "saved";
            _pendingModeName = "我的音效「" + p.Name + "」";
            _pendingSavedIndex = index;
            _pendingBass = p.Bass;
            _pendingMid = p.Mid;
            _pendingTreble = p.Treble;
            _vals[0] = p.Bass;
            _vals[1] = p.Mid;
            _vals[2] = p.Treble;
            BeginApply();
        }

        private void BeginApply()
        {
            if (_busy || !_eqReady) return;
            if (_pendingModeKey.Length == 0)
            {
                _pendingModeName = "自定义音效";
                _pendingBass = _vals[0];
                _pendingMid = _vals[1];
                _pendingTreble = _vals[2];
                _pendingSavedIndex = -1;
            }
            int bass = _vals[0], mid = _vals[1], treble = _vals[2];
            _busy = true;
            _statusKind = "info";
            bool isMode = _pendingModeKey.Length > 0 && _pendingModeKey != "saved";
            _status = (isMode ? ("正在切换到" + _pendingModeName + "（写入并等待回读）…")
                : ("正在写入" + _pendingModeName + "（低音 " + JblEqProtocol.LevelText(bass) + " / 中音 " + JblEqProtocol.LevelText(mid)
                    + " / 高音 " + JblEqProtocol.LevelText(treble) + "）…"));
            Invalidate();
            Thread t = new Thread(delegate()
            {
                JblEqResult r = null;
                try { r = JblEqClient.ApplyCustom(bass, mid, treble, 4200, 2200); }
                catch (Exception ex) { r = new JblEqResult { Error = ex.Message }; }
                PostResult("apply", r, false);
            });
            t.IsBackground = true;
            t.Start();
        }

        private void BeginReset()
        {
            if (_busy || !_eqReady) return;
            if (_pendingModeKey.Length == 0)
            {
                _pendingModeKey = "standard";
                _pendingModeName = "官方默认音效";
                _pendingBass = 0;
                _pendingMid = 0;
                _pendingTreble = 0;
                _pendingSavedIndex = -1;
            }
            _busy = true;
            _statusKind = "info";
            _status = "正在切换到" + _pendingModeName + "（类别 1，写入并等待回读）…";
            Invalidate();
            Thread t = new Thread(delegate()
            {
                JblEqResult r = null;
                try { r = JblEqClient.ResetDefault(4200, 2200); }
                catch (Exception ex) { r = new JblEqResult { Error = ex.Message }; }
                PostResult("reset", r, false);
            });
            t.IsBackground = true;
            t.Start();
        }

        private void BeginFeedbackToggle()
        {
            if (_busy || !_eqReady || _feedbackTone < 0) return;
            bool target = _feedbackTone == 0;
            _busy = true;
            _statusKind = "info";
            _status = "正在" + (target ? "开启" : "关闭") + "按键提示音（Feedback Tone）…";
            Invalidate();
            Thread t = new Thread(delegate()
            {
                JblEqResult r = null;
                try { r = JblEqClient.SetFeedbackTone(target, 4200, 1800); }
                catch (Exception ex) { r = new JblEqResult { Error = ex.Message }; }
                PostResult("feedback", r, target);
            });
            t.IsBackground = true;
            t.Start();
        }

        private void BeginPartyToggle()
        {
            if (!CanParty) return;
            bool target = !JblEqProtocol.IsPartyBoostOn(_partyRole);
            _busy = true;
            _statusKind = "info";
            _status = "正在" + (target ? "开启" : "关闭") + " PartyBoost（SetLinkMode 命令 106 → 107，随后回读角色）…";
            Invalidate();
            Thread t = new Thread(delegate()
            {
                JblEqResult r = null;
                try { r = JblEqClient.SetPartyBoost(target, 4200, 1600); }
                catch (Exception ex) { r = new JblEqResult { Error = ex.Message }; }
                PostResult("party", r, target);
            });
            t.IsBackground = true;
            t.Start();
        }

        private void MaybeHeartbeat()
        {
            if (_heartbeatRunning || _busy || _eqTesting || !_eqReady) return;
            _heartbeatRunning = true;
            _nextHeartbeatUtc = DateTime.UtcNow.AddSeconds(12);
            ThreadPool.QueueUserWorkItem(delegate
            {
                int role = JblEqResult.PartyRoleNotRead;
                string err = "";
                bool ok = false;
                try { ok = JblEqClient.Heartbeat(out role, out err); }
                catch (Exception ex) { err = ex.Message; }
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke(new Action(delegate
                    {
                        _heartbeatRunning = false;
                        if (IsDisposed) return;
                        if (_busy || _eqTesting) return;
                        if (ok)
                        {
                            if (role != JblEqResult.PartyRoleNotRead && role != _partyRole)
                            {
                                _partyRole = role;
                                _partyMsg = PartyRoleMessage(_partyRole);
                            }
                            Invalidate();
                        }
                        else
                        {
                            _eqReady = false;
                            _nextHeartbeatUtc = DateTime.MaxValue;
                            _statusKind = "err";
                            _status = "掌外 Link 保活失败：" + Brief(string.IsNullOrEmpty(err) ? "会话已断开" : err, 48) + "；请点「重新读取」。";
                            _eqMsg = "掌外 Link v1 心跳超时，连接已断开；请确认音响在线后点「重新读取」重新握手（通常 1–5 秒）。";
                            Invalidate();
                        }
                    }));
                }
                catch { }
            });
        }

        private static string PartyRoleMessage(int role)
        {
            switch (role)
            {
                case JblEqProtocol.RoleNormal: return "当前：普通模式 · PartyBoost 未开启";
                case JblEqProtocol.RoleMaster: return "当前：PartyBoost 主机（Master）· 正在向外广播分组";
                case JblEqProtocol.RoleSlave: return "当前：PartyBoost 从机（Slave）· 已加入主机分组";
                case JblEqProtocol.RoleStandby: return "当前：PartyBoost 待机（Standby）· 已开启，等待主机";
                case JblEqProtocol.RoleTwsMaster: return "当前：TWS 主机 · 非 PartyBoost 模式";
                case JblEqProtocol.RoleTwsSlave: return "当前：TWS 从机 · 非 PartyBoost 模式";
                case JblEqProtocol.RoleUnknown: return "当前：未知角色（-1）· 音响未返回官方枚举值";
                default: return "当前：尚未读取 PartyBoost 状态";
            }
        }

        private void PostResult(string action, JblEqResult r, bool target)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    _busy = false;
                    _eqTesting = false;
                    _nextHeartbeatUtc = DateTime.MaxValue;
                    if (r == null) r = new JblEqResult { Error = "没有返回结果" };
                    if (action == "load")
                    {
                        if (r.Ok && r.State != null)
                        {
                            _eqReady = true;
                            _activeSavedIndex = -1;
                            ApplyState(r.State);
                            if (r.FeedbackTone >= 0) _feedbackTone = r.FeedbackTone;
                            _partyRole = r.PartyRole;
                            _partyMsg = PartyRoleMessage(_partyRole);
                            _statusKind = "ok";
                            JblEqPreset matched = JblEqPresets.MatchOfficial(r.State);
                            _status = "掌外 Link v1 已握手 · 已读取官方音效 · "
                                + (matched != null ? ("音乐模式「" + matched.Name + "」 · ") : "")
                                + JblEqProtocol.StatusText(r.State);
                            _eqMsg = "掌外 Link v1 会话已握手（心跳每 12 秒自动保活）。可在上方点选音乐模式（官方 App 预设折算），"
                                + "或拖动下方自定义音效三频滑块，松手即写入并回读确认。";
                        }
                        else if (r.Ok && r.FeedbackTone >= 0)
                        {
                            _eqReady = false;
                            _feedbackTone = r.FeedbackTone;
                            _partyRole = r.PartyRole;
                            _partyMsg = PartyRoleMessage(_partyRole);
                            _statusKind = "err";
                            _status = "官方 Feedback Tone 可读，但 SimpleEQ 读取失败：" + (r.Error ?? "无 EQ 状态");
                            _eqMsg = "已连上 JBL 自定义 GATT 服务并读到按键提示音，但均衡器状态帧未返回；请点「重新读取」重试。";
                        }
                        else
                        {
                            _eqReady = false;
                            _hasState = false;
                            _localCustomActive = false;
                            _feedbackTone = -1;
                            _partyRole = JblEqResult.PartyRoleNotRead;
                            _partyMsg = PartyRoleMessage(_partyRole);
                            _statusKind = "err";
                            string errText = r.Error ?? "";
                            if (errText.IndexOf("未能完成 JBL 自定义 GATT 服务发现", StringComparison.Ordinal) >= 0)
                            {
                                _status = "连接失败：GATT 服务发现未完成（已重试 " + JblEqClient.MaxAttempts + " 次）；可点「重新读取」重试";
                                _eqMsg = errText;
                            }
                            else
                            {
                                _status = "连接官方控制通道失败：" + Brief(errText, 46);
                                _eqMsg = "未能读取官方控制通道（" + Brief(string.IsNullOrEmpty(errText) ? "未知错误" : errText, 76)
                                    + "）。请确认音响已开机并靠近电脑后点「重新读取」；系统音量控制不受影响。";
                            }
                        }
                    }
                    else if (action == "apply")
                    {
                        string pKey = _pendingModeKey;
                        string pName = string.IsNullOrEmpty(_pendingModeName) ? "自定义音效" : _pendingModeName;
                        int reqB = _pendingBass, reqM = _pendingMid, reqT = _pendingTreble;
                        int reqSaved = _pendingSavedIndex;
                        _pendingModeKey = "";
                        _pendingModeName = "";
                        _pendingSavedIndex = -1;
                        _pendingBass = 0; _pendingMid = 0; _pendingTreble = 0;

                        if (r.Ok)
                        {
                            _eqReady = true;
                            if (r.State != null && r.State.HasAllBands)
                            {
                                ApplyState(r.State);
                                bool match = r.State.Bass == reqB && r.State.Mid == reqM && r.State.Treble == reqT;
                                if (!match)
                                {
                                    _activeSavedIndex = -1;
                                    _statusKind = "err";
                                    _status = pName + " 写入后回读不一致：请求 低音 " + JblEqProtocol.LevelText(reqB) + " / 中音 "
                                        + JblEqProtocol.LevelText(reqM) + " / 高音 " + JblEqProtocol.LevelText(reqT) + "，音响回读 "
                                        + JblEqProtocol.LevelText(r.State.Bass) + " / " + JblEqProtocol.LevelText(r.State.Mid)
                                        + " / " + JblEqProtocol.LevelText(r.State.Treble) + "（未确认生效）";
                                    _eqMsg = "音响返回的档位与请求不同，滑块已按回读值刷新；请确认音响固件是否允许该档位组合后重试。";
                                }
                                else
                                {
                                    _activeSavedIndex = (pKey == "saved" && reqSaved >= 0 && reqSaved < _savedPresets.Count) ? reqSaved : -1;
                                    _statusKind = "ok";
                                    _status = "已切换 " + pName + " · 回读确认：" + JblEqProtocol.StatusText(r.State);
                                    _eqMsg = "已写入 " + pName + " 并通过 109 状态帧回读确认：低音 " + JblEqProtocol.LevelText(r.State.Bass)
                                        + " / 中音 " + JblEqProtocol.LevelText(r.State.Mid) + " / 高音 " + JblEqProtocol.LevelText(r.State.Treble)
                                        + "。可继续点选音乐模式，或拖动自定义音效滑块。";
                                }
                            }
                            else
                            {
                                _appliedVals[0] = _vals[0]; _appliedVals[1] = _vals[1]; _appliedVals[2] = _vals[2];
                                _hasState = true;
                                _lastState = null;
                                _localCustomActive = !(_vals[0] == 0 && _vals[1] == 0 && _vals[2] == 0);
                                _activeSavedIndex = -1;
                                _statusKind = "info";
                                _status = "已发送 " + pName + "（收到 ACK），但未回读状态，无法确认实际音效；可点「重新读取」核对";
                                _eqMsg = "音响已回执写入（ACK），但本次没有收到 109 状态帧；界面不伪造“已生效”，请点「重新读取」核对实际档位。";
                            }
                        }
                        else
                        {
                            _activeSavedIndex = -1;
                            _statusKind = "err";
                            _status = "切换 " + pName + " 失败：" + Brief(string.IsNullOrEmpty(r.Error) ? "未知错误" : r.Error, 44);
                            _eqMsg = "写入未确认，滑块保留当前选择；请确认音响仍在线后再次点选音乐模式或点「应用当前音效」重试。";
                        }
                    }
                    else if (action == "reset")
                    {
                        string resetName = string.IsNullOrEmpty(_pendingModeName) ? "官方默认音效" : _pendingModeName;
                        _pendingModeKey = "";
                        _pendingModeName = "";
                        _pendingSavedIndex = -1;
                        _pendingBass = 0; _pendingMid = 0; _pendingTreble = 0;
                        _activeSavedIndex = -1;
                        if (r.Ok)
                        {
                            _eqReady = true;
                            if (r.State != null && r.State.HasAllBands)
                            {
                                ApplyState(r.State);
                                if (r.State.IsDefault || r.State.IsEffectivelyDefault)
                                {
                                    _statusKind = "ok";
                                    _status = "已切换 " + resetName + " · 回读确认：" + JblEqProtocol.StatusText(r.State);
                                    _eqMsg = "当前已切回官方默认音效（类别 1）。可点选上方音乐模式，或拖动下方自定义音效滑块。";
                                }
                                else
                                {
                                    _statusKind = "err";
                                    _status = "恢复默认后回读异常：" + JblEqProtocol.StatusText(r.State) + "（未确认切回默认）";
                                    _eqMsg = "已收到 ACK，但回读不是官方默认类别；请点「重新读取」核对后再试。";
                                }
                            }
                            else
                            {
                                _vals[0] = 0; _vals[1] = 0; _vals[2] = 0;
                                _appliedVals[0] = 0; _appliedVals[1] = 0; _appliedVals[2] = 0;
                                _hasState = true;
                                _localCustomActive = false;
                                _lastState = null; // 仅收到 ACK 未回读：不保留旧状态，避免误亮
                                _statusKind = "info";
                                _status = "已发送 " + resetName + "（收到 ACK），但未回读状态，无法确认实际音效；可点「重新读取」核对";
                                _eqMsg = "已收到默认类别 ACK，但本次没有收到 109 状态帧；界面不伪造“已生效”，请点「重新读取」核对。";
                            }
                        }
                        else
                        {
                            _statusKind = "err";
                            _status = "恢复官方默认失败：" + Brief(string.IsNullOrEmpty(r.Error) ? "未知错误" : r.Error, 44);
                        }
                    }
                    else if (action == "feedback")
                    {
                        if (r.Ok)
                        {
                            _eqReady = true;
                            _feedbackTone = r.FeedbackTone >= 0 ? r.FeedbackTone : (target ? 1 : 0);
                            _statusKind = "ok";
                            _status = "按键提示音已" + (_feedbackTone != 0 ? "开启" : "关闭") + "（Feedback Tone）";
                        }
                        else
                        {
                            _statusKind = "err";
                            _status = "按键提示音设置失败：" + Brief(string.IsNullOrEmpty(r.Error) ? "未知错误" : r.Error, 44);
                        }
                    }
                    else if (action == "party")
                    {
                        if (r.PartyRole != JblEqResult.PartyRoleNotRead) _partyRole = r.PartyRole;
                        _partyMsg = PartyRoleMessage(_partyRole);
                        if (r.Ok)
                        {
                            _eqReady = true;
                            _statusKind = "ok";
                            _status = "PartyBoost · " + JblEqProtocol.RoleSummary(_partyRole);
                        }
                        else
                        {
                            _statusKind = "err";
                            _status = "PartyBoost 设置失败：" + Brief(string.IsNullOrEmpty(r.Error) ? "未知错误" : r.Error, 62);
                        }
                    }
                    if (_eqReady)
                    {
                        _nextHeartbeatUtc = DateTime.UtcNow.AddSeconds(12);
                        _heartbeatRunning = false;
                    }
                    Invalidate();
                }));
            }
            catch { }
        }

        private void ApplyState(JblEqState st)
        {
            if (st == null) return;
            _lastState = st;
            _hasState = true;
            _localCustomActive = st.IsCustom && !st.IsEffectivelyDefault;
            if (st.Bass != JblEqState.Unset) _vals[0] = _appliedVals[0] = JblEqProtocol.ClampLevel(st.Bass);
            if (st.Mid != JblEqState.Unset) _vals[1] = _appliedVals[1] = JblEqProtocol.ClampLevel(st.Mid);
            if (st.Treble != JblEqState.Unset) _vals[2] = _appliedVals[2] = JblEqProtocol.ClampLevel(st.Treble);
        }

        private static string Brief(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ");
            if (s.Length <= max) return s;
            return s.Substring(0, Math.Max(1, max - 1)) + "…";
        }

        // ───────────────────────── 命中与鼠标 ─────────────────────────

        private RectangleF CloseRect { get { return new RectangleF(W - 54f, 20f, 34f, 34f); } }
        private static RectangleF CardVol { get { return new RectangleF(26f, 82f, W - 52f, 146f); } }
        private static RectangleF TrackVol { get { return new RectangleF(44f, 144f, W - 88f, 10f); } }
        private static RectangleF MuteRect { get { return new RectangleF(W - 26f - 18f - 92f, 177f, 92f, 32f); } }
        private static RectangleF CardPb { get { return new RectangleF(26f, 240f, W - 52f, 112f); } }
        private static RectangleF PartySwitch { get { return new RectangleF(CardPb.Right - 18f - 52f, CardPb.Y + 46f, 52f, 26f); } }
        private static RectangleF CardMusic { get { return new RectangleF(26f, 364f, W - 52f, 176f); } }
        private const int PresetCols = 6;
        private static RectangleF PresetChipRect(int index)
        {
            int row = index / PresetCols;
            int col = index % PresetCols;
            return new RectangleF(CardMusic.X + 18f + col * 83f, CardMusic.Y + 56f + row * 36f, 77f, 30f);
        }
        private static RectangleF CustomChip { get { return new RectangleF(CardMusic.X + 18f, CardMusic.Y + 132f, 72f, 30f); } }
        private static RectangleF SavedChipRect(int index)
        {
            return new RectangleF(CustomChip.Right + 8f + index * 102f, CardMusic.Y + 132f, 96f, 30f);
        }
        private static RectangleF CardEq { get { return new RectangleF(26f, 552f, W - 52f, 318f); } }
        private static float EqRowY(int band) { return CardEq.Y + 92f + band * 58f; }
        private static RectangleF TrackEq(int band) { return new RectangleF(44f, EqRowY(band) + 28f, 392f, 10f); }
        private static RectangleF ValueRect(int band) { return new RectangleF(W - 26f - 18f - 64f, EqRowY(band) + 14f, 64f, 30f); }
        private static RectangleF FeedbackRow { get { return new RectangleF(CardEq.X + 18f, CardEq.Y + 260f, CardEq.Width - 36f, 38f); } }
        private static RectangleF FeedbackSwitch { get { return new RectangleF(FeedbackRow.Right - 50f, FeedbackRow.Y + 8f, 44f, 22f); } }
        private static RectangleF BtnRead { get { return new RectangleF(26f, 884f, 104f, 36f); } }
        private static RectangleF BtnApply { get { return new RectangleF(140f, 884f, 116f, 36f); } }
        private static RectangleF BtnReset { get { return new RectangleF(266f, 884f, 132f, 36f); } }
        private static RectangleF BtnSave { get { return new RectangleF(408f, 884f, 146f, 36f); } }

        private static RectangleF Expand(RectangleF r, float pad)
        {
            return new RectangleF(r.X - pad, r.Y - pad, r.Width + pad * 2f, r.Height + pad * 2f);
        }

        private bool CanReset
        {
            get
            {
                if (!_eqReady || !_hasState || _busy) return false;
                if (_localCustomActive) return true;
                return _lastState != null && !_lastState.IsEffectivelyDefault;
            }
        }

        private bool CanFeedback
        {
            get { return _eqReady && _feedbackTone >= 0 && !_busy; }
        }

        private bool CanParty
        {
            get { return _eqReady && !_busy && JblEqProtocol.IsPartyRoleToggleable(_partyRole); }
        }

        private string HitAt(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            if (CloseRect.Contains(pt)) return "close";
            if (VolReady && Expand(TrackVol, 13f).Contains(pt)) return "volslider";
            if (MuteRect.Contains(pt)) return VolReady ? "mute" : "";
            if (!_fullControl)
            {
                if (BtnRead.Contains(pt) && !_busy) return "read";
                return "";
            }
            if (Expand(PartySwitch, 8f).Contains(pt)) return CanParty ? "party" : "";
            if (_eqReady && !_busy)
            {
                for (int i = 0; i < JblEqPresets.Official.Length; i++)
                    if (PresetChipRect(i).Contains(pt)) return "preset:" + JblEqPresets.Official[i].Key;
                for (int i = 0; i < _savedPresets.Count; i++)
                    if (SavedChipRect(i).Contains(pt)) return "saved:" + i;
                if (CustomChip.Contains(pt)) return "customchip";
            }
            if (BtnRead.Contains(pt)) return !_busy ? "read" : "";
            if (BtnApply.Contains(pt)) return _eqReady && !_busy ? "apply" : "";
            if (BtnReset.Contains(pt)) return CanReset ? "reset" : "";
            if (BtnSave.Contains(pt)) return _eqReady && !_busy ? "save" : "";
            if (Expand(FeedbackRow, 4f).Contains(pt)) return CanFeedback ? "feedback" : "";
            if (_eqReady && !_busy)
            {
                for (int i = 0; i < 3; i++)
                    if (Expand(TrackEq(i), 13f).Contains(pt)) return "slider" + i;
            }
            return "";
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                PointF rpt = new PointF(e.X, e.Y);
                for (int i = 0; i < _savedPresets.Count; i++)
                {
                    if (SavedChipRect(i).Contains(rpt))
                    {
                        string nm = _savedPresets[i].Name;
                        _savedPresets.RemoveAt(i);
                        PersistSavedPresets();
                        _activeSavedIndex = -1;
                        _statusKind = "info";
                        _status = "已删除我的音效「" + nm + "」（音响当前音效不变）";
                        Invalidate();
                        return;
                    }
                }
                return;
            }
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
            if (k == "volslider")
            {
                _dragVol = true;
                Capture = true;
                UpdateVolDrag(e.X, true);
                return;
            }
            if (k.StartsWith("slider"))
            {
                int idx;
                if (!_busy && _eqReady && int.TryParse(k.Substring(6), out idx) && idx >= 0 && idx < 3)
                {
                    _dragBand = idx;
                    Capture = true;
                    UpdateEqDragValue(e.X, idx);
                    return;
                }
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
            if (_dragVol)
            {
                UpdateVolDrag(e.X, false);
                return;
            }
            if (_dragBand >= 0)
            {
                UpdateEqDragValue(e.X, _dragBand);
                return;
            }
            string k = HitAt(e.Location);
            if (k != _hoverKey)
            {
                _hoverKey = k;
                Invalidate();
            }
            Cursor = (k.Length > 0) ? Cursors.Hand : Cursors.Default;
        }

        private void UpdateVolDrag(int mouseX, bool immediate)
        {
            RectangleF tr = TrackVol;
            float p = (mouseX - tr.X) / tr.Width;
            if (p < 0f) p = 0f;
            if (p > 1f) p = 1f;
            int v = (int)Math.Round(p * 100f);
            if (v != _volValue)
            {
                _volValue = v;
                if (_volMuted && VolReady)
                {
                    string merr;
                    if (_vol.TrySetMute(false, out merr)) _volMuted = false;
                }
                Invalidate();
            }
            SetVolumeQuiet(v, immediate);
        }

        private void UpdateEqDragValue(int mouseX, int band)
        {
            RectangleF tr = TrackEq(band);
            float p = (mouseX - tr.X) / tr.Width;
            if (p < 0f) p = 0f;
            if (p > 1f) p = 1f;
            int steps = (int)Math.Round(p * 4f); // 5 档：-2,-1,0,+1,+2
            int v = JblEqProtocol.ClampLevel(steps - 2);
            if (v != _vals[band])
            {
                _vals[band] = v;
                Invalidate();
            }
        }

        private bool ValuesChanged()
        {
            return _vals[0] != _appliedVals[0] || _vals[1] != _appliedVals[1] || _vals[2] != _appliedVals[2];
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
            if (_dragVol)
            {
                _dragVol = false;
                Capture = false;
                SetVolumeQuiet(_volValue, true);
                if (_statusKind != "err")
                {
                    _statusKind = "ok";
                    _status = _volMuted ? "音量已设置为 " + _volValue + "%（静音中）" : "音量已设置为 " + _volValue + "%（Windows AVRCP）";
                }
                Invalidate();
                return;
            }
            if (_dragBand >= 0)
            {
                _dragBand = -1;
                Capture = false;
                if (_eqReady && ValuesChanged())
                {
                    // 官方 JBL Portable 行为：松开滑块立即写入（onStopTrackingTouch → handleProgress → setCurrentEQMode）
                    _pendingModeKey = "";
                    _pendingModeName = "";
                    _pendingSavedIndex = -1;
                    _activeSavedIndex = -1;
                    BeginApply();
                }
                else if (_eqReady)
                {
                    _statusKind = "info";
                    _status = "自定义音效未改动；当前为 低音 " + JblEqProtocol.LevelText(_vals[0]) + " / 中音 " + JblEqProtocol.LevelText(_vals[1])
                        + " / 高音 " + JblEqProtocol.LevelText(_vals[2]);
                }
                Invalidate();
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            string hit = HitAt(e.Location);
            string pressed = _pressedKey;
            _pressedKey = "";
            Invalidate();
            if (pressed.Length == 0 || pressed != hit) return;
            if (pressed == "close") { Close(); return; }
            if (pressed == "mute") { ToggleMute(); return; }
            if (pressed == "party") { BeginPartyToggle(); return; }
            if (pressed == "read") { if (_fullControl) BeginDetect(true); else BeginLimitedDetect(true); return; }
            if (!_fullControl) return;
            if (pressed == "apply") { _pendingModeKey = ""; _pendingModeName = ""; _pendingSavedIndex = -1; BeginApply(); return; }
            if (pressed == "reset") { _pendingModeKey = ""; _pendingModeName = ""; _pendingSavedIndex = -1; BeginReset(); return; }
            if (pressed == "feedback") { BeginFeedbackToggle(); return; }
            if (pressed == "save") { TrySavePreset(); return; }
            if (pressed == "customchip")
            {
                _statusKind = "info";
                _status = "自定义音效：拖动下方低音 / 中音 / 高音滑块，松手即写入音响并回读确认；可保存为「我的音效」。";
                return;
            }
            if (pressed.StartsWith("preset:", StringComparison.Ordinal))
            {
                JblEqPreset p = JblEqPresets.Find(pressed.Substring(7));
                if (p != null) BeginSelectPreset(p);
                return;
            }
            if (pressed.StartsWith("saved:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(pressed.Substring(6), out idx)) BeginSelectSaved(idx);
                return;
            }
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
            _hits.Clear();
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
            DrawVolumeCard(g);
            if (_fullControl)
            {
                DrawPartyCard(g);
                DrawMusicCard(g);
                DrawEqCard(g);
                DrawButtons(g);
            }
            else
            {
                DrawBrandInfoCard(g);
                DrawLimitedButtons(g);
            }
            DrawStatus(g);
        }

        private void DrawHeader(Graphics g)
        {
            RectangleF iconRect = new RectangleF(26f, 20f, 44f, 44f);
            using (GraphicsPath ip = GlassUi.Round(iconRect, 14.5f))
            using (LinearGradientBrush ib = new LinearGradientBrush(iconRect,
                Color.FromArgb(245, GlassUi.Current.Primary), Color.FromArgb(240, GlassUi.Current.PrimarySecond), 60f))
                g.FillPath(ib, ip);
            // 与主界面设备卡片一致的便携音响线稿：圆角箱体 + 高音/低音单元 + 右侧双声波
            using (GraphicsPath body = GlassUi.Round(new RectangleF(iconRect.X + 13.6f, iconRect.Y + 10.2f, 13.6f, 23.6f), 3.2f))
            using (SolidBrush bodyFill = new SolidBrush(Color.FromArgb(46, 255, 255, 255)))
                g.FillPath(bodyFill, body);
            IconPainter.DrawSpeaker(g, new RectangleF(iconRect.X + 6.5f, iconRect.Y + 6.5f, 31f, 31f), Color.White, 1.65f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString(_displayName + " · 设备设置", _fTitle, tb, new PointF(84f, 19f));
            string subText;
            if (!_fullControl) subText = "JBL Portable 品牌插件 · 全系型号资料 / 系统音量（AVRCP）";
            else if (_eqReady) subText = JblEqClient.LinkHeaderText;
            else if (_eqTesting) subText = "掌外 Link v1 握手中 · 音乐模式 / 自定义音效 / PartyBoost · 音量 AVRCP";
            else subText = "掌外 Link v1 自研链路层 · 音乐模式 / 自定义音效 / PartyBoost · 音量 AVRCP";
            using (SolidBrush sb = new SolidBrush(Muted))
                g.DrawString(subText, _fSub, sb, new RectangleF(85f, 49f, W - 85f - 62f, 18f), StringFormatNoWrapEllipsis());

            // 协议/适配状态胶囊（标题右侧、关闭按钮左侧）
            RectangleF lp = new RectangleF(W - 54f - 12f - 116f, 25f, 116f, 24f);
            string linkChip; Color linkFg, linkBg;
            if (!_fullControl)
            {
                linkChip = "资料 + 音量";
                linkFg = Color.FromArgb(255, 30, 64, 175);
                linkBg = Color.FromArgb(210, 219, 234, 254);
            }
            else if (_eqReady && JblEqClient.LinkReady)
            {
                linkChip = "Link v1 已握手";
                linkFg = Color.FromArgb(255, 5, 122, 85);
                linkBg = Color.FromArgb(215, 209, 250, 229);
            }
            else if (_eqTesting)
            {
                linkChip = "Link v1 握手中";
                linkFg = Color.FromArgb(255, 71, 85, 105);
                linkBg = Color.FromArgb(210, 226, 232, 240);
            }
            else
            {
                linkChip = "Link v1 未连接";
                linkFg = Color.FromArgb(255, 146, 64, 14);
                linkBg = Color.FromArgb(220, 254, 243, 199);
            }
            DrawChip(g, lp, linkChip, linkFg, linkBg);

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

        private static StringFormat StringFormatNoWrapEllipsis()
        {
            StringFormat sf = new StringFormat();
            sf.Trimming = StringTrimming.EllipsisCharacter;
            sf.FormatFlags = StringFormatFlags.NoWrap;
            return sf;
        }

        private void DrawChip(Graphics g, RectangleF r, string text, Color fg, Color bg)
        {
            using (GraphicsPath p = GlassUi.Round(r, r.Height / 2f))
            using (SolidBrush b = new SolidBrush(bg))
                g.FillPath(b, p);
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush tb = new SolidBrush(fg))
                    g.DrawString(text, _fSmallB, tb, r, sf);
            }
        }

        private void DrawVolumeCard(Graphics g)
        {
            RectangleF card = CardVol;
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 55, 7f);

            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("系统音量", _fH2, tb, new PointF(card.X + 18f, card.Y + 10f));
            string hint = VolReady ? "蓝牙 AVRCP · 拖动即时生效" : "未找到播放端点";
            using (SolidBrush hb = new SolidBrush(VolReady ? Color.FromArgb(225, 100, 116, 139) : Color.FromArgb(255, 180, 83, 9)))
                g.DrawString(hint, _fSmall, hb, new PointF(card.X + 102f, card.Y + 15f));

            string valText = VolReady ? (_volValue.ToString() + "%") : "--";
            using (StringFormat rf = new StringFormat())
            {
                rf.Alignment = StringAlignment.Far;
                rf.LineAlignment = StringAlignment.Center;
                using (SolidBrush vb = new SolidBrush(VolReady ? AccentDeep : Muted))
                    g.DrawString(valText, _fVolVal, vb, new RectangleF(card.Right - 18f - 110f, card.Y + 5f, 110f, 32f), rf);
            }

            RectangleF tr = TrackVol;
            DrawSliderTrack(g, tr, VolReady ? _volValue : 0, VolReady, _hoverKey == "volslider" || _dragVol);
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(195, 100, 116, 139)))
            {
                g.DrawString("0", _fSmall, sb, new PointF(tr.X - 2f, tr.Y + 15f));
                using (StringFormat rf = new StringFormat())
                {
                    rf.Alignment = StringAlignment.Far;
                    g.DrawString("100", _fSmall, sb, new RectangleF(tr.Right - 30f, tr.Y + 15f, 30f, 16f), rf);
                }
            }

            string ep = VolReady ? ("播放端点：" + (_vol.EndpointName ?? _deviceName)) : _volError;
            using (SolidBrush eb = new SolidBrush(VolReady ? SoftInk : Color.FromArgb(255, 185, 28, 28)))
            {
                using (StringFormat ef = new StringFormat())
                {
                    ef.Trimming = StringTrimming.EllipsisCharacter;
                    ef.FormatFlags = StringFormatFlags.NoWrap;
                    g.DrawString(ep, _fSmall, eb, new RectangleF(card.X + 18f, card.Y + 98f, MuteRect.X - card.X - 30f, 20f), ef);
                }
            }
            if (VolReady)
            {
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(255, 16, 185, 129)))
                    g.FillEllipse(dot, card.X + 18f, card.Y + 124f, 7f, 7f);
                using (SolidBrush nb = new SolidBrush(Color.FromArgb(230, 71, 85, 105)))
                    g.DrawString(_volMuted ? "当前处于静音状态，取消静音后恢复播放" : "音量与静音指令由 Windows 经 AVRCP 发送到音响", _fSmall, nb, new PointF(card.X + 31f, card.Y + 118f));
            }

            GlassUi.DrawGlassButton(g, MuteRect, _volMuted ? "取消静音" : "静音", _fButton,
                _hoverKey == "mute", _pressedKey == "mute", _volMuted, false, VolReady);
        }

        private void DrawSliderTrack(Graphics g, RectangleF tr, int percent, bool enabled, bool hot)
        {
            int pct = Math.Max(0, Math.Min(100, percent));
            GlassTheme th = GlassUi.Current;
            using (GraphicsPath bp = GlassUi.Round(tr, 5f))
            using (SolidBrush bb = new SolidBrush(enabled ? Color.FromArgb(195, 226, 232, 240) : Color.FromArgb(145, 203, 213, 225)))
            using (Pen ep = new Pen(Color.FromArgb(120, 255, 255, 255), 1f))
            {
                g.FillPath(bb, bp);
                g.DrawPath(ep, bp);
            }
            if (enabled)
            {
                float fillW = Math.Max(8f, tr.Width * pct / 100f);
                RectangleF fillRect = new RectangleF(tr.X, tr.Y, fillW, tr.Height);
                using (GraphicsPath fp = GlassUi.Round(fillRect, 5f))
                using (LinearGradientBrush fb = new LinearGradientBrush(new RectangleF(tr.X, tr.Y - 1f, Math.Max(20f, tr.Width), tr.Height + 2f),
                    th.Primary, th.PrimarySecond, 0f))
                    g.FillPath(fb, fp);
            }
            float kx = tr.X + tr.Width * (enabled ? pct : 0) / 100f;
            float ky = tr.Y + tr.Height / 2f;
            if (!enabled) kx = tr.X;
            float kr = hot ? 11.2f : 9.8f;
            RectangleF knob = new RectangleF(kx - kr, ky - kr, kr * 2f, kr * 2f);
            using (SolidBrush kb = new SolidBrush(Color.White))
                g.FillEllipse(kb, knob);
            using (Pen kp = new Pen(enabled ? Color.FromArgb(235, th.PrimaryDeep) : Color.FromArgb(160, 148, 163, 184), 2.2f))
                g.DrawEllipse(kp, knob);
            using (SolidBrush dot = new SolidBrush(enabled ? Color.FromArgb(225, th.Primary) : Color.FromArgb(150, 148, 163, 184)))
                g.FillEllipse(dot, new RectangleF(kx - 3.2f, ky - 3.2f, 6.4f, 6.4f));
        }

        private static int LevelPercent(int level)
        {
            int lv = JblEqProtocol.ClampLevel(level);
            return (lv - JblEqProtocol.MinLevel) * 25;
        }

        /// <summary>非 Flip 6 型号的品牌适配页：展示型号资料、协议、能力级别与可用/暂未启用功能。</summary>
        private void DrawBrandInfoCard(Graphics g)
        {
            RectangleF card = new RectangleF(26f, 240f, W - 52f, 628f);
            GlassUi.DrawGlassPanel(g, card, 18f, 176, 136, Color.White, true, 55, 7f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("JBL 便携音响 · 型号适配", _fH2, tb, new PointF(card.X + 18f, card.Y + 12f));
            string chipText = _model != null ? "已收录型号" : "未收录型号";
            Color chipFg = _model != null ? Color.FromArgb(255, 30, 64, 175) : Color.FromArgb(255, 146, 64, 14);
            Color chipBg = _model != null ? Color.FromArgb(210, 219, 234, 254) : Color.FromArgb(225, 254, 243, 199);
            DrawChip(g, new RectangleF(card.Right - 18f - 106f, card.Y + 12f, 106f, 22f), chipText, chipFg, chipBg);
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(225, 100, 116, 139)))
                g.DrawString("JBL Portable 6.9.33 官方型号目录 · 不伪造未真机验证的专属控制", _fSmall, hb,
                    new RectangleF(card.X + 18f, card.Y + 40f, card.Width - 36f, 18f), StringFormatNoWrapEllipsis());
            using (Pen p = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                g.DrawLine(p, card.X + 18f, card.Y + 66f, card.Right - 18f, card.Y + 66f);

            // ① 型号信息
            RectangleF info = new RectangleF(card.X + 18f, card.Y + 78f, card.Width - 36f, 196f);
            using (GraphicsPath ip = GlassUi.Round(info, 14f))
            using (SolidBrush ib = new SolidBrush(Color.FromArgb(116, 255, 255, 255)))
                g.FillPath(ib, ip);
            using (SolidBrush st = new SolidBrush(Ink))
                g.DrawString("型号信息", _fH3, st, new PointF(info.X + 14f, info.Y + 8f));
            float rowY = info.Y + 36f;
            string rawName = _deviceName ?? "";
            bool nameDiff = rawName.Length > 0 && !string.Equals(rawName, _displayName, StringComparison.OrdinalIgnoreCase);
            DrawBrandFact(g, info.X + 14f, rowY, info.Width - 28f, "当前型号", _displayName + (nameDiff ? "（设备名：" + rawName + "）" : ""), 22f);
            rowY += 26f;
            if (_model != null)
            {
                DrawBrandFact(g, info.X + 14f, rowY, info.Width - 28f, "JBL 产品 PID", _model.Pid ?? "—", 22f);
                rowY += 26f;
                DrawBrandFact(g, info.X + 14f, rowY, info.Width - 28f, "通信协议", JblCatalog.ProtocolLabel(_model), 22f);
                rowY += 26f;
                DrawBrandFact(g, info.X + 14f, rowY, info.Width - 28f, "固件平台", string.IsNullOrEmpty(_model.Platform) ? "—" : _model.Platform, 22f);
                rowY += 26f;
                DrawBrandFact(g, info.X + 14f, rowY, info.Width - 28f, "电量读取", JblCatalog.BatterySupportLabel(_model), 52f);
            }
            else
            {
                DrawBrandFact(g, info.X + 14f, rowY, info.Width - 28f, "目录状态", "未匹配到内置 JBL 便携音响型号，仅启用系统音量控制。", 44f);
            }

            // ② 当前可用
            RectangleF avail = new RectangleF(card.X + 18f, card.Y + 286f, card.Width - 36f, 126f);
            using (GraphicsPath ap = GlassUi.Round(avail, 14f))
            using (SolidBrush ab = new SolidBrush(Color.FromArgb(116, 255, 255, 255)))
                g.FillPath(ab, ap);
            using (SolidBrush st = new SolidBrush(Ink))
                g.DrawString("当前已启用", _fH3, st, new PointF(avail.X + 14f, avail.Y + 8f));
            DrawBrandBullet(g, avail.X + 14f, avail.Y + 40f, avail.Width - 28f, "系统音量 / 静音 · Windows AVRCP（蓝牙播放端点）", Color.FromArgb(255, 5, 150, 105), 22f);
            DrawBrandBullet(g, avail.X + 14f, avail.Y + 68f, avail.Width - 28f, "JBL 型号识别与设备资料（内置 39 款便携音响目录）", Color.FromArgb(255, 5, 150, 105), 22f);
            string pendingLine = _model != null && _model.EqBalanceSupported
                ? "型号目录标记该型号支持均衡器/提示音，但尚未真机验证，暂不开放写入"
                : "专属音效控制未开放（仅 Flip 6 已完成真机验证）";
            DrawBrandBullet(g, avail.X + 14f, avail.Y + 96f, avail.Width - 28f, pendingLine, Color.FromArgb(255, 180, 83, 9), 22f);

            // ③ 适配级别说明
            RectangleF note = new RectangleF(card.X + 18f, card.Y + 424f, card.Width - 36f, 184f);
            using (GraphicsPath np = GlassUi.Round(note, 14f))
            using (SolidBrush nb0 = new SolidBrush(Color.FromArgb(116, 255, 255, 255)))
                g.FillPath(nb0, np);
            using (SolidBrush st = new SolidBrush(Ink))
                g.DrawString("专属控制适配说明", _fH3, st, new PointF(note.X + 14f, note.Y + 8f));
            string protocolLine = _model != null ? ("本型号通道：" + JblCatalog.ProtocolLabel(_model) + "。") : "本型号未命中内置目录。";
            string noteText = "音乐模式（官方预设）、自定义三频 EQ、按键提示音与 PartyBoost 当前仅对 JBL Flip 6（PID 204F）"
                + "完成真机验证并支持写入回读确认。\r\n"
                + protocolLine + "不同 JBL 型号的 GATT / Protocol 4 / 经典蓝牙通道命令存在差异，"
                + "为避免误写配置或伪造成功，本插件不会把未验证型号伪装成已适配。\r\n"
                + "系统音量可直接在上方控制；专属控制将在对应型号完成真机验证后逐步开放。";
            using (StringFormat nf = new StringFormat())
            {
                nf.Trimming = StringTrimming.Character;
                nf.FormatFlags = StringFormatFlags.LineLimit;
                using (SolidBrush tb = new SolidBrush(SoftInk))
                    g.DrawString(noteText, _fSmall, tb, new RectangleF(note.X + 14f, note.Y + 36f, note.Width - 28f, note.Height - 46f), nf);
            }
        }

        private void DrawBrandFact(Graphics g, float x, float y, float w, string label, string value, float valueH)
        {
            using (SolidBrush lb = new SolidBrush(Color.FromArgb(225, 100, 116, 139)))
                g.DrawString(label, _fSmall, lb, new PointF(x, y));
            using (StringFormat vf = new StringFormat())
            {
                vf.Trimming = StringTrimming.EllipsisCharacter;
                vf.FormatFlags = StringFormatFlags.LineLimit;
                using (SolidBrush vb = new SolidBrush(SoftInk))
                    g.DrawString(value ?? "", _fSmallB, vb, new RectangleF(x + 88f, y - 1f, Math.Max(60f, w - 88f), valueH), vf);
            }
        }

        private void DrawBrandBullet(Graphics g, float x, float y, float w, string text, Color dot, float h)
        {
            using (SolidBrush db = new SolidBrush(dot))
                g.FillEllipse(db, x, y + 5f, 7f, 7f);
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush tb = new SolidBrush(SoftInk))
                    g.DrawString(text, _fSmall, tb, new RectangleF(x + 14f, y, Math.Max(60f, w - 14f), h), sf);
            }
        }

        private void DrawLimitedButtons(Graphics g)
        {
            GlassUi.DrawGlassButton(g, BtnRead, _busy ? "检测中…" : "重新检测", _fButton, _hoverKey == "read", _pressedKey == "read", false, false, !_busy);
        }

        private void DrawPartyCard(Graphics g)
        {
            RectangleF card = CardPb;
            GlassUi.DrawGlassPanel(g, card, 18f, 168, 128, Color.White, true, 55, 7f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("PartyBoost 串联", _fH2, tb, new PointF(card.X + 18f, card.Y + 8f));

            bool on = JblEqProtocol.IsPartyBoostOn(_partyRole);
            bool known = _partyRole != JblEqResult.PartyRoleNotRead && _partyRole != JblEqProtocol.RoleUnknown;
            string chipText; Color chipFg, chipBg;
            if (_eqTesting)
            {
                chipText = "读取中"; chipFg = Color.FromArgb(255, 71, 85, 105); chipBg = Color.FromArgb(220, 226, 232, 240);
            }
            else if (!_eqReady || _partyRole == JblEqResult.PartyRoleNotRead)
            {
                chipText = "未连接"; chipFg = Color.FromArgb(255, 146, 64, 14); chipBg = Color.FromArgb(225, 254, 243, 199);
            }
            else if (on || _partyRole == JblEqProtocol.RoleNormal)
            {
                chipText = on ? "已开启" : "已关闭";
                chipFg = on ? Color.FromArgb(255, 5, 122, 85) : Color.FromArgb(255, 71, 85, 105);
                chipBg = on ? Color.FromArgb(220, 209, 250, 229) : Color.FromArgb(225, 226, 232, 240);
            }
            else
            {
                chipText = "状态未知"; chipFg = Color.FromArgb(255, 146, 64, 14); chipBg = Color.FromArgb(225, 254, 243, 199);
            }
            RectangleF chip = new RectangleF(card.Right - 18f - 82f, card.Y + 10f, 82f, 22f);
            DrawChip(g, chip, chipText, chipFg, chipBg);

            using (StringFormat rf = new StringFormat())
            {
                rf.Trimming = StringTrimming.EllipsisCharacter;
                rf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush rb = new SolidBrush(_eqReady && known ? SoftInk : Color.FromArgb(230, 71, 85, 105)))
                    g.DrawString(_partyMsg ?? "", _fBand, rb, new RectangleF(card.X + 18f, card.Y + 38f, PartySwitch.X - card.X - 26f, 24f), rf);
            }
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(225, 100, 116, 139)))
            {
                g.DrawString("多台 JBL 音响串联播放 · 官方协议：SetLinkMode 106/107，角色查询 23/22", _fSmall, hb, new PointF(card.X + 18f, card.Y + 64f));
                g.DrawString("开启后本机作为主机广播分组；关闭回到普通模式。写入后自动回读角色确认。", _fSmall, hb, new PointF(card.X + 18f, card.Y + 82f));
            }

            RectangleF sw = PartySwitch;
            bool can = CanParty;
            bool hov = _hoverKey == "party" && can;
            Color track = !can ? Color.FromArgb(130, 203, 213, 225) : (on ? Accent : Color.FromArgb(190, 148, 163, 184));
            using (GraphicsPath sp = GlassUi.Round(sw, sw.Height / 2f))
            using (SolidBrush sb = new SolidBrush(track))
                g.FillPath(sb, sp);
            if (hov && can)
            {
                using (GraphicsPath hp = GlassUi.Round(sw, sw.Height / 2f))
                using (Pen pen = new Pen(Color.FromArgb(120, 255, 255, 255), 1.2f))
                    g.DrawPath(pen, hp);
            }
            float kr = sw.Height - 4f;
            float kx = on ? sw.Right - kr - 2f : sw.X + 2f;
            using (SolidBrush kb = new SolidBrush(Color.White))
                g.FillEllipse(kb, kx, sw.Y + 2f, kr, kr);
            if (!known)
            {
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Far;
                    sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush qb = new SolidBrush(Color.FromArgb(170, 100, 116, 139)))
                        g.DrawString("--", _fSmallB, qb, new RectangleF(sw.X - 46f, sw.Y, 40f, sw.Height), sf);
                }
            }
        }

        private void DrawMusicCard(Graphics g)
        {
            RectangleF card = CardMusic;
            GlassUi.DrawGlassPanel(g, card, 18f, 184, 140, Color.White, true, 55, 7f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("音乐模式 · 官方预设", _fH2, tb, new PointF(card.X + 18f, card.Y + 10f));

            string chipText = ActiveModeLabel();
            Color chipFg, chipBg;
            if (_eqTesting)
            {
                chipFg = Color.FromArgb(255, 71, 85, 105);
                chipBg = Color.FromArgb(220, 226, 232, 240);
            }
            else if (!_eqReady)
            {
                chipFg = Color.FromArgb(255, 146, 64, 14);
                chipBg = Color.FromArgb(225, 254, 243, 199);
            }
            else
            {
                chipFg = Color.FromArgb(255, 30, 64, 175);
                chipBg = Color.FromArgb(210, 219, 234, 254);
            }
            RectangleF chip = new RectangleF(card.Right - 18f - 148f, card.Y + 11f, 148f, 22f);
            DrawChip(g, chip, chipText, chipFg, chipBg);

            using (StringFormat subF = StringFormatNoWrapEllipsis())
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(225, 100, 116, 139)))
                g.DrawString("官方 App 预设曲线折算为 Flip 6 三频（每段 5 档）· 点选写入并回读确认", _fSmall, hb,
                    new RectangleF(card.X + 18f, card.Y + 35f, card.Width - 36f, 16f), subF);

            bool canClick = _eqReady && !_busy;
            string activeKey = ActiveModeKey();
            for (int i = 0; i < JblEqPresets.Official.Length; i++)
            {
                JblEqPreset p = JblEqPresets.Official[i];
                RectangleF r = PresetChipRect(i);
                bool hover = canClick && _hoverKey == ("preset:" + p.Key);
                DrawModeChip(g, r, p.Name, activeKey == p.Key, hover, _eqReady);
            }

            RectangleF cr = CustomChip;
            bool customHover = canClick && _hoverKey == "customchip";
            DrawModeChip(g, cr, "自定义", activeKey == "custom", customHover, _eqReady);
            if (_savedPresets.Count == 0)
            {
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(220, 100, 116, 139)))
                    g.DrawString("先调下方三频，再点「保存我的音效」", _fSmall, sb, new PointF(SavedChipRect(0).X + 4f, cr.Y + 7f));
            }
            else
            {
                for (int i = 0; i < _savedPresets.Count; i++)
                {
                    RectangleF sr = SavedChipRect(i);
                    bool hover = canClick && _hoverKey == ("saved:" + i);
                    DrawModeChip(g, sr, _savedPresets[i].Name, activeKey == ("saved:" + i), hover, _eqReady);
                }
            }
        }

        private void DrawModeChip(Graphics g, RectangleF r, string text, bool active, bool hover, bool enabled)
        {
            float radius = 11f;
            if (active)
            {
                RectangleF glow = new RectangleF(r.X - 2.5f, r.Y - 2.5f, r.Width + 5f, r.Height + 5f);
                using (GraphicsPath gp = GlassUi.Round(glow, radius + 2.5f))
                using (SolidBrush gb = new SolidBrush(Color.FromArgb(40, Accent)))
                    g.FillPath(gb, gp);
            }
            using (GraphicsPath p = GlassUi.Round(r, radius))
            {
                if (active)
                {
                    GlassTheme th = GlassUi.Current;
                    using (LinearGradientBrush lb = new LinearGradientBrush(
                        new RectangleF(r.X, r.Y, Math.Max(1f, r.Width), Math.Max(1f, r.Height)),
                        th.Primary, th.PrimarySecond, 0f))
                        g.FillPath(lb, p);
                }
                else
                {
                    int alpha = !enabled ? 65 : (hover ? 210 : 128);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
                        g.FillPath(b, p);
                    using (Pen pen = new Pen(Color.FromArgb(!enabled ? 85 : (hover ? 200 : 125), 255, 255, 255), 1f))
                        g.DrawPath(pen, p);
                }
            }
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                Color fg = active ? Color.White : (!enabled ? Color.FromArgb(185, 148, 163, 184) : SoftInk);
                using (SolidBrush tb = new SolidBrush(fg))
                    g.DrawString(text ?? "", _fSmallB, tb, new RectangleF(r.X + 4f, r.Y, r.Width - 8f, r.Height), sf);
            }
        }

        private void DrawEqCard(Graphics g)
        {
            RectangleF card = CardEq;
            GlassUi.DrawGlassPanel(g, card, 18f, 168, 128, Color.White, true, 55, 7f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("自定义音效", _fH2, tb, new PointF(card.X + 18f, card.Y + 10f));

            string chipText; Color chipFg, chipBg;
            if (_eqTesting) { chipText = "连接中"; chipFg = Color.FromArgb(255, 71, 85, 105); chipBg = Color.FromArgb(220, 226, 232, 240); }
            else if (_eqReady) { chipText = "Link v1 已连接"; chipFg = Color.FromArgb(255, 5, 122, 85); chipBg = Color.FromArgb(220, 209, 250, 229); }
            else { chipText = "未连接"; chipFg = Color.FromArgb(255, 146, 64, 14); chipBg = Color.FromArgb(225, 254, 243, 199); }
            RectangleF chip = new RectangleF(card.Right - 18f - 104f, card.Y + 11f, 104f, 22f);
            DrawChip(g, chip, chipText, chipFg, chipBg);

            using (StringFormat mf = new StringFormat())
            {
                mf.Trimming = StringTrimming.Character;
                mf.FormatFlags = StringFormatFlags.LineLimit;
                using (SolidBrush mb = new SolidBrush(_eqReady ? SoftInk : Color.FromArgb(235, 71, 85, 105)))
                    g.DrawString(_eqMsg ?? "", _fSmall, mb, new RectangleF(card.X + 18f, card.Y + 36f, card.Width - 36f, 48f), mf);
            }

            string[] names = new string[] { "低音 BASS", "中音 MID", "高音 TREBLE" };
            string[] hints = new string[] { "低频量感", "人声与中频", "高频细节" };
            for (int i = 0; i < 3; i++)
            {
                float y = EqRowY(i);
                bool bandEnabled = _eqReady && !_busy;
                using (SolidBrush nb = new SolidBrush(bandEnabled ? SoftInk : Color.FromArgb(205, 148, 163, 184)))
                    g.DrawString(names[i], _fBand, nb, new PointF(44f, y));
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(bandEnabled ? 225 : 150, 100, 116, 139)))
                    g.DrawString(hints[i], _fSmall, hb, new PointF(136f, y + 3f));

                RectangleF tr = TrackEq(i);
                bool hot = bandEnabled && (_hoverKey == ("slider" + i) || _dragBand == i);
                DrawSliderTrack(g, tr, bandEnabled ? LevelPercent(_vals[i]) : 0, bandEnabled, hot);
                // 五档刻度点
                if (bandEnabled)
                {
                    using (SolidBrush tick = new SolidBrush(Color.FromArgb(150, 100, 116, 139)))
                    {
                        for (int s = 0; s < 5; s++)
                        {
                            float tx = tr.X + tr.Width * s / 4f;
                            g.FillEllipse(tick, tx - 1.4f, tr.Bottom + 6f, 2.8f, 2.8f);
                        }
                    }
                }

                RectangleF vr = ValueRect(i);
                GlassUi.DrawGlassPanel(g, vr, 12f, 138, 96, Color.White, false, 0, 0f);
                using (StringFormat cf = new StringFormat())
                {
                    cf.Alignment = StringAlignment.Center;
                    cf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush vb = new SolidBrush(bandEnabled ? AccentDeep : Color.FromArgb(190, 148, 163, 184)))
                        g.DrawString(bandEnabled ? JblEqProtocol.LevelText(_vals[i]) : "--", _fVal, vb, vr, cf);
                }
            }

            DrawFeedbackRow(g, card);
        }

        private void DrawFeedbackRow(Graphics g, RectangleF card)
        {
            RectangleF row = FeedbackRow;
            bool can = CanFeedback;
            bool hov = _hoverKey == "feedback" && can;
            using (GraphicsPath rp = GlassUi.Round(row, 12f))
            {
                using (SolidBrush rb = new SolidBrush(Color.FromArgb(hov ? 150 : 92, 255, 255, 255)))
                    g.FillPath(rb, rp);
                using (Pen rpen = new Pen(Color.FromArgb(hov ? 170 : 95, 255, 255, 255), 1f))
                    g.DrawPath(rpen, rp);
            }

            using (SolidBrush tb = new SolidBrush(can ? SoftInk : Color.FromArgb(200, 148, 163, 184)))
                g.DrawString("按键提示音", _fSmallB, tb, new PointF(row.X + 12f, row.Y + 4f));
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(can ? 220 : 140, 100, 116, 139)))
                g.DrawString("Feedback Tone · 按键与开机提示音", _fSmall, sb, new PointF(row.X + 12f, row.Y + 20f));

            RectangleF sw = FeedbackSwitch;
            bool on = _feedbackTone == 1;
            bool known = _feedbackTone >= 0;
            Color track = !can ? Color.FromArgb(130, 203, 213, 225) : (on ? Accent : Color.FromArgb(190, 148, 163, 184));
            using (GraphicsPath sp = GlassUi.Round(sw, sw.Height / 2f))
            using (SolidBrush sb = new SolidBrush(track))
                g.FillPath(sb, sp);
            float kr = sw.Height - 4f;
            float kx = on ? sw.Right - kr - 2f : sw.X + 2f;
            using (SolidBrush kb = new SolidBrush(Color.White))
                g.FillEllipse(kb, kx, sw.Y + 2f, kr, kr);
            if (!known)
            {
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Far;
                    sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush qb = new SolidBrush(Color.FromArgb(170, 100, 116, 139)))
                        g.DrawString("--", _fSmallB, qb, new RectangleF(sw.X - 46f, sw.Y, 40f, sw.Height), sf);
                }
            }
        }

        private void DrawButtons(Graphics g)
        {
            GlassUi.DrawGlassButton(g, BtnRead, _eqTesting ? "连接中…" : "重新读取", _fButton, _hoverKey == "read", _pressedKey == "read", false, false, !_busy);
            GlassUi.DrawGlassButton(g, BtnApply, "应用当前音效", _fButton, _hoverKey == "apply", _pressedKey == "apply", false, false, _eqReady && !_busy);
            GlassUi.DrawGlassButton(g, BtnReset, "恢复官方默认", _fButton, _hoverKey == "reset", _pressedKey == "reset", false, false, CanReset);
            GlassUi.DrawGlassButton(g, BtnSave, "保存我的音效", _fButton, _hoverKey == "save", _pressedKey == "save", false, false, _eqReady && !_busy);
        }

        private void DrawStatus(Graphics g)
        {
            Color sc;
            if (_statusKind == "ok") sc = Color.FromArgb(255, 5, 150, 105);
            else if (_statusKind == "err") sc = Color.FromArgb(255, 202, 38, 38);
            else sc = AccentDeep;
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.Character;
                sf.FormatFlags = StringFormatFlags.LineLimit;
                using (SolidBrush sb = new SolidBrush(sc))
                    g.DrawString(_status ?? "", _fSmallB, sb, new RectangleF(28f, 926f, W - 56f, 42f), sf);
            }
            string hint;
            if (!_fullControl)
            {
                hint = "说明：JBL 便携音响品牌插件 v1.2.1 内置 39 款型号资料；Flip 6（PID 204F）已真机验证完整控制（音乐模式 / 三频 EQ / 提示音 / PartyBoost）。"
                    + "其他型号当前开放系统音量与型号适配说明，待逐型号真机验证后再开放专属写入，避免伪造成功或写错配置。";
            }
            else
            {
                hint = "说明：音乐模式取自 JBL Headphones 5.38.2 官方预设曲线并按 Flip 6 SimpleEQ 三频折算；"
                    + "Flip 6 固件每段仅支持 -2…+2 共 5 档，无法真正做到无级连续增益。自定义三频 / 官方模式写入后均回读 109 状态帧核对；"
                    + "我的音效保存在 data\\jbl-eq-presets.json（最多 4 个，右键删除）。";
            }
            using (StringFormat hf = new StringFormat())
            {
                hf.Trimming = StringTrimming.Character;
                hf.FormatFlags = StringFormatFlags.LineLimit;
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(225, 71, 85, 105)))
                    g.DrawString(hint, _fSmall, hb, new RectangleF(28f, 972f, W - 56f, 60f), hf);
            }
        }
    }

    /// <summary>「我的音效」本地保存项（data\jbl-eq-presets.json）。</summary>
    public sealed class JblSavedEqPreset
    {
        public string Name { get; set; }
        public int Bass { get; set; }
        public int Mid { get; set; }
        public int Treble { get; set; }
    }

    /// <summary>保存我的音效时用于输入名称的小弹窗（浅色液态玻璃风格）。</summary>
    public sealed class JblPresetNameDialog : Form
    {
        private const float DW = 400f;
        private const float DH = 200f;

        private readonly TextBox _box;
        private readonly List<string> _existing;
        private readonly string _defaultTip;
        private readonly string _levelsText;
        private string _tip;
        private bool _tipErr;
        private string _press = "";
        private string _hover = "";

        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 12.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fTip = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fBtn = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold, GraphicsUnit.Point);

        public string ResultName = "";

        private static RectangleF OkRect { get { return new RectangleF(204f, 148f, 84f, 34f); } }
        private static RectangleF CancelRect { get { return new RectangleF(298f, 148f, 84f, 34f); } }

        public JblPresetNameDialog(string suggested, List<string> existing, int bass, int mid, int treble)
        {
            _existing = existing ?? new List<string>();
            _defaultTip = "最多 12 个字；保存后显示在「我的音效」，右键可删除";
            _tip = _defaultTip;
            _levelsText = "当前音效：低音 " + JblEqProtocol.LevelText(bass) + " / 中音 " + JblEqProtocol.LevelText(mid)
                + " / 高音 " + JblEqProtocol.LevelText(treble) + "（最多 12 个字）";
            Text = "保存我的音效";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            KeyPreview = true;
            BackColor = Color.FromArgb(238, 246, 255);
            DoubleBuffered = true;
            ClientSize = new Size((int)DW, (int)DH);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            _box = new TextBox();
            _box.BorderStyle = BorderStyle.FixedSingle;
            _box.BackColor = Color.FromArgb(250, 252, 255);
            _box.ForeColor = GlassUi.Ink;
            _box.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Regular, GraphicsUnit.Point);
            _box.Location = new Point(26, 76);
            _box.Size = new Size(348, 28);
            _box.Text = suggested ?? "";
            _box.MaxLength = 12;
            _box.TextChanged += delegate
            {
                if (_tipErr) { _tipErr = false; _tip = _defaultTip; Invalidate(); }
            };
            _box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    Accept();
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    e.Handled = true;
                    DialogResult = DialogResult.Cancel;
                    Close();
                }
            };
            Controls.Add(_box);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyRoundedRegion();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ApplyRoundedRegion();
        }

        private void ApplyRoundedRegion()
        {
            if (!IsHandleCreated) return;
            try
            {
                using (GraphicsPath gp = GlassUi.Round(new RectangleF(0, 0, Width, Height), 22f))
                    Region = new Region(gp);
            }
            catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Activate(); _box.Focus(); _box.SelectAll(); } catch { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try
            {
                _fTitle.Dispose(); _fSub.Dispose(); _fTip.Dispose(); _fBtn.Dispose();
                _box.Font.Dispose();
            }
            catch { }
            base.OnFormClosed(e);
        }

        private string HitAt(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            if (OkRect.Contains(pt)) return "ok";
            if (CancelRect.Contains(pt)) return "cancel";
            return "";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string h = HitAt(e.Location);
            if (h != _hover) { _hover = h; Invalidate(); }
            Cursor = h.Length > 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover.Length > 0) { _hover = ""; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            _press = HitAt(e.Location);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            string pressed = _press;
            _press = "";
            Invalidate();
            if (pressed.Length == 0 || pressed != HitAt(e.Location)) return;
            if (pressed == "ok") Accept();
            else if (pressed == "cancel") { DialogResult = DialogResult.Cancel; Close(); }
        }

        private void SetTip(string text, bool err)
        {
            _tip = text;
            _tipErr = err;
            Invalidate();
        }

        private void Accept()
        {
            string nm = (_box.Text ?? "").Trim();
            if (nm.Length == 0) { SetTip("请输入音效名称", true); return; }
            if (nm.Length > 12) { SetTip("名称最多 12 个字", true); return; }
            for (int i = 0; i < _existing.Count; i++)
            {
                if (string.Equals((_existing[i] ?? "").Trim(), nm, StringComparison.OrdinalIgnoreCase))
                {
                    SetTip("已有同名音效，请换一个名称", true);
                    return;
                }
            }
            ResultName = nm;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            RectangleF full = new RectangleF(0, 0, DW, DH);
            GlassUi.PaintAuroraBackdrop(g, full, null, 0f);
            using (GraphicsPath frame = GlassUi.Round(new RectangleF(0.75f, 0.75f, DW - 1.5f, DH - 1.5f), 22f))
            using (LinearGradientBrush fb = new LinearGradientBrush(new PointF(0, 0), new PointF(DW, DH),
                Color.FromArgb(232, 255, 255, 255), Color.FromArgb(110, 255, 255, 255)))
            using (Pen fp = new Pen(fb, 1.5f))
                g.DrawPath(fp, frame);
            using (SolidBrush wash = new SolidBrush(Color.FromArgb(38, 244, 249, 255)))
                g.FillRectangle(wash, 10f, 10f, DW - 20f, DH - 20f);

            using (SolidBrush tb = new SolidBrush(GlassUi.Ink))
                g.DrawString("保存我的音效", _fTitle, tb, new PointF(24f, 16f));
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(255, 71, 85, 105)))
                g.DrawString(_levelsText, _fSub, sb, new PointF(24f, 47f));
            // 输入框外层玻璃描边
            RectangleF boxFrame = new RectangleF(22f, 72f, 356f, 36f);
            using (GraphicsPath bp = GlassUi.Round(boxFrame, 10f))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(190, 255, 255, 255)))
                    g.FillPath(b, bp);
                using (Pen pen = new Pen(Color.FromArgb(175, 255, 255, 255), 1f))
                    g.DrawPath(pen, bp);
            }
            Color tipColor = _tipErr ? Color.FromArgb(255, 202, 38, 38) : Color.FromArgb(220, 100, 116, 139);
            using (SolidBrush tpb = new SolidBrush(tipColor))
                g.DrawString(_tip, _fTip, tpb, new RectangleF(24f, 114f, 352f, 18f));

            GlassUi.DrawGlassButton(g, OkRect, "保存", _fBtn, _hover == "ok", _press == "ok", true, false, true);
            GlassUi.DrawGlassButton(g, CancelRect, "取消", _fBtn, _hover == "cancel", _press == "cancel", false, false, true);
        }
    }
}