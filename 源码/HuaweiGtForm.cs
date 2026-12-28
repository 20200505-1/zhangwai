using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// 华为星跃鼠标 GT（CD28 / CD28S）设备设置窗口。
    /// 复刻 HUAWEI GoPlay 的核心板载配置能力：5 个配置档、4 档 DPI、回报率、静默高度、
    /// 狙击键与灯效颜色、5 个鼠标按键重映射、本地模板宏；全部沿用主界面的苹果液态玻璃风格。
    /// </summary>
    public sealed class HuaweiGtForm : Form
    {
        private const float W = 1000f;
        private const float H = 704f;
        private const float MaxRowsMacros = 6;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private readonly IHuaweiGtSession _session;
        private GtSnapshot _snap;
        private GtProfile _profile;
        private GtKeyTable _keys;
        private readonly List<GtMacro> _macros = new List<GtMacro>();
        private readonly List<GtKeyPreset> _presets = GtKeyPreset.BuildAll();
        private readonly List<GtMacroTemplate> _templates = GtMacroTemplate.All();
        private readonly Dictionary<string, RectangleF> _hits = new Dictionary<string, RectangleF>();
        private readonly List<string> _hitOrder = new List<string>();

        private int _activeTab = 0;
        private int _activeProfile = 0;
        private int _selectedStage = 0;
        private int _selectedButton = 0;
        private int _selectedMacro = -1;
        private string _keyCategory = "鼠标";

        private bool _dirtyProfile;
        private bool _dirtyKeys;
        private bool _dirtyMacros;
        private bool _loading;
        private bool _saving;
        private bool _loadedOnce;
        private bool _disposedSession;
        private string _loadError = "";
        private string _status = "正在初始化…";
        private string _statusKind = "info"; // info / ok / err
        private float _closeWarnUntil = -1f;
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

        private static readonly GtRgb[] LedPresets = new GtRgb[]
        {
            new GtRgb(0, 180, 255),   // 冰蓝
            new GtRgb(255, 255, 255), // 纯白
            new GtRgb(0, 210, 138),   // 翠绿
            new GtRgb(139, 92, 246),  // 星紫
            new GtRgb(244, 63, 94),   // 霓红
            new GtRgb(245, 158, 11)   // 琥珀
        };

        public Action Saved;

        public HuaweiGtForm(IHuaweiGtSession session, int initialTab = 0)
        {
            if (session == null) throw new ArgumentNullException("session");
            _session = session;
            _activeTab = Math.Max(0, Math.Min(2, initialTab));
            Text = "华为星跃鼠标 GT · 设备设置";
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

        private void OnAnimTick()
        {
            double nowMs = (DateTime.UtcNow - _swStart).TotalMilliseconds;
            double dt = _lastTickMs < 0 ? 33 : Math.Max(0, Math.Min(90, nowMs - _lastTickMs));
            _lastTickMs = nowMs;
            _animClock += (float)(dt / 1000.0);
            if (_closeWarnUntil > 0 && _animClock > _closeWarnUntil)
            {
                _closeWarnUntil = -1f;
                if (_statusKind == "warn") { _status = "已取消关闭提醒"; _statusKind = "info"; }
            }
            if (_savedFlashUntil > 0 && _animClock > _savedFlashUntil)
                _savedFlashUntil = -1f;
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

        private bool HasDirty { get { return _dirtyProfile || _dirtyKeys || _dirtyMacros; } }

        private void BeginLoad()
        {
            if (_loading || _saving) return;
            _loading = true;
            _loadError = "";
            _status = "正在读取鼠标配置…";
            _statusKind = "info";
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    GtSnapshot s = _session.ReadSnapshot();
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _loading = false;
                            ApplySnapshot(s, true, "已读取鼠标配置 · " + DateTime.Now.ToString("HH:mm:ss"));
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
                            if (_snap == null)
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

        private void ApplySnapshot(GtSnapshot s, bool resetSelection, string status)
        {
            if (s == null || s.Profile == null) { _loadError = "设备返回的配置数据为空"; _loading = false; Invalidate(); return; }
            _snap = s;
            _profile = s.Profile.Clone();
            _keys = s.KeyTable != null ? s.KeyTable.Clone() : new GtKeyTable(null, null);
            _macros.Clear();
            if (s.Macros != null) for (int i = 0; i < s.Macros.Count; i++) _macros.Add(s.Macros[i].Clone());
            _activeProfile = s.ActiveProfileIndex;
            if (_profile.ProfileIndex != _activeProfile) _profile.ProfileIndex = _activeProfile;
            _selectedStage = Math.Max(0, Math.Min(GtProtocol.StageCount - 1, _profile.ActiveDpiStage));
            if (resetSelection)
            {
                _selectedButton = 0;
                if (_selectedMacro < 0 || _selectedMacro >= _macros.Count) _selectedMacro = _macros.Count > 0 ? 0 : -1;
            }
            if (_selectedMacro >= _macros.Count) _selectedMacro = _macros.Count - 1;
            _dirtyProfile = _dirtyKeys = _dirtyMacros = false;
            _loadError = "";
            _loadedOnce = true;
            _status = status;
            _statusKind = "ok";
            Invalidate();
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

        private void RequestClose()
        {
            if (_saving) { SetStatus("正在写入鼠标，请稍候…", true); Invalidate(); return; }
            if (HasDirty && _animClock > _closeWarnUntil)
            {
                _closeWarnUntil = _animClock + 2.4f;
                _status = "有未保存的更改：再按一次 Esc 或点击 × 将放弃并关闭";
                _statusKind = "warn";
                Invalidate();
                return;
            }
            Close();
        }

        private void HandleClick(string key)
        {
            if (string.IsNullOrEmpty(key) || key == "title") return;
            if (key == "close") { RequestClose(); return; }
            if (_saving) return;

            if (key == "retry" || key == "reload")
            {
                if (_snap == null || _loadError.Length > 0 && !_loadedOnce) { BeginLoad(); return; }
                if (_loading) return;
                if (HasDirty)
                {
                    SetStatus("当前有未保存的更改，请先点击「保存到鼠标」或「还原更改」", true);
                    Invalidate();
                    return;
                }
                BeginLoad();
                return;
            }
            if (key == "revert")
            {
                if (_loading || _snap == null) return;
                BeginLoad();
                return;
            }
            if (key == "save") { SaveAll(); return; }
            if (_snap == null || _loading) return;

            if (key.StartsWith("profile:"))
            {
                int idx;
                if (int.TryParse(key.Substring(8), out idx)) SwitchProfile(idx);
                return;
            }
            if (key.StartsWith("tab:"))
            {
                int idx;
                if (int.TryParse(key.Substring(4), out idx)) { _activeTab = Math.Max(0, Math.Min(2, idx)); Invalidate(); }
                return;
            }

            if (_activeTab == 0) { HandleClickPerformance(key); return; }
            if (_activeTab == 1) { HandleClickKeys(key); return; }
            if (_activeTab == 2) { HandleClickMacros(key); return; }
        }

        private void HandleClickPerformance(string key)
        {
            if (key.StartsWith("stage_sel:"))
            {
                int i; if (int.TryParse(key.Substring(10), out i) && i >= 0 && i < 4) { _selectedStage = i; Invalidate(); }
                return;
            }
            if (key.StartsWith("stage_toggle:"))
            {
                int i; if (!int.TryParse(key.Substring(13), out i) || i < 0 || i >= 4) return;
                GtDpiStage s = _profile.Stages[i];
                if (s.Enabled)
                {
                    int enabled = 0;
                    for (int k = 0; k < 4; k++) if (_profile.Stages[k].Enabled) enabled++;
                    if (enabled <= 1) { SetStatus("至少需要保留 1 个启用的 DPI 档位", true); Invalidate(); return; }
                    s.Enabled = false;
                    if (_profile.ActiveDpiStage == i)
                    {
                        for (int k = 0; k < 4; k++)
                            if (_profile.Stages[k].Enabled) { _profile.ActiveDpiStage = k; _selectedStage = k; break; }
                    }
                }
                else
                {
                    s.Enabled = true;
                }
                _selectedStage = i;
                MarkProfileDirty("DPI 档位已修改");
                return;
            }
            if (key.StartsWith("stage_minusx:") || key.StartsWith("stage_plusx:") || key.StartsWith("stage_minusy:") || key.StartsWith("stage_plusy:"))
            {
                bool isY = key.IndexOf("minusy") >= 0 || key.IndexOf("plusy") >= 0;
                bool isPlus = key.IndexOf("plus") >= 0;
                string tail = key.Substring(key.IndexOf(':') + 1);
                int i; if (!int.TryParse(tail, out i) || i < 0 || i >= 4) return;
                GtDpiStage s = _profile.Stages[i];
                if (isY)
                {
                    if (!s.XyIndependent) return;
                    s.DpiY = GtProtocol.RoundDpi(s.DpiY + (isPlus ? 50 : -50));
                }
                else
                {
                    s.DpiX = GtProtocol.RoundDpi(s.DpiX + (isPlus ? 50 : -50));
                    if (!s.XyIndependent) s.DpiY = s.DpiX;
                }
                _selectedStage = i;
                MarkProfileDirty("DPI 已修改为 " + s.DpiX + (s.XyIndependent ? " / " + s.DpiY : "") + " DPI");
                return;
            }
            if (key.StartsWith("stage_xy:"))
            {
                int i; if (!int.TryParse(key.Substring(9), out i) || i < 0 || i >= 4) return;
                GtDpiStage s = _profile.Stages[i];
                s.XyIndependent = !s.XyIndependent;
                if (!s.XyIndependent) s.DpiY = s.DpiX;
                _selectedStage = i;
                MarkProfileDirty(s.XyIndependent ? "已开启 X/Y 轴独立" : "已恢复 X/Y 轴联动");
                return;
            }
            if (key.StartsWith("stage_active:"))
            {
                int i; if (!int.TryParse(key.Substring(13), out i) || i < 0 || i >= 4) return;
                if (!_profile.Stages[i].Enabled) { SetStatus("请先启用该 DPI 档位，再设为当前档", true); Invalidate(); return; }
                _profile.ActiveDpiStage = i;
                _selectedStage = i;
                MarkProfileDirty("当前 DPI 档位已设为档位 " + (i + 1));
                return;
            }
            if (key.StartsWith("poll:"))
            {
                int i; if (!int.TryParse(key.Substring(5), out i) || i < 0 || i >= GtProtocol.PollingValues.Length) return;
                int max = GtProtocol.MaxPollingIndex(_snap.IsDongle);
                if (i > max) { SetStatus("星闪接收器模式最高支持 4000 Hz；8000 Hz 仅 USB 有线模式可用", true); Invalidate(); return; }
                _profile.PollingIndex = i;
                MarkProfileDirty("回报率已设为 " + GtProtocol.PollingValues[i] + " Hz");
                return;
            }
            if (key.StartsWith("lod:"))
            {
                int i; if (!int.TryParse(key.Substring(4), out i) || i < 0 || i > 2) return;
                _profile.Lod = i;
                MarkProfileDirty("静默高度已设为「" + GtProtocol.LodNames[i] + "」");
                return;
            }
            if (key.StartsWith("sniper_key:"))
            {
                int k; if (!int.TryParse(key.Substring(11), out k)) return;
                ApplySniperKeySelection(k);
                return;
            }
            if (key == "sniper_minus" || key == "sniper_plus")
            {
                int next = GtProtocol.RoundDpi(_profile.SniperDpi + (key == "sniper_plus" ? 50 : -50));
                if (next < 200) next = 200;
                if (next > 5000) next = 5000;
                if (next != _profile.SniperDpi)
                {
                    _profile.SniperDpi = next;
                    SyncSniperCodeInKeys();
                    _dirtyProfile = true;
                    _dirtyKeys = true;
                    SetStatus("狙击锁定 DPI 已设为 " + next + " DPI");
                    Invalidate();
                }
                return;
            }
            if (key.StartsWith("led:"))
            {
                int i; if (!int.TryParse(key.Substring(4), out i) || i < 0 || i >= LedPresets.Length) return;
                _profile.Led = LedPresets[i].Clone();
                MarkProfileDirty("灯效颜色已设为 " + _profile.Led.Hex);
                return;
            }
        }

        private void ApplySniperKeySelection(int k)
        {
            int prev = _profile.SniperKeyIndex;
            // 先清掉键表里已有的狙击码（默认恢复）
            for (int b = 2; b <= 4; b++)
            {
                GtKeyCode c = _keys.Code(b);
                if (c.B0 == 0xF0)
                {
                    try { _keys.Assign(b, _keys.DefaultCode(b)); } catch { }
                    _dirtyKeys = true;
                }
            }
            _profile.SniperKeyIndex = k;
            if (k >= 2 && k <= 4)
            {
                GtKeyCode sniper = GtKeyCode.Sniper(GtProtocol.EncodeDpiRaw(_profile.SniperDpi));
                try
                {
                    _keys.Assign(k, sniper);
                    _dirtyKeys = true;
                }
                catch (Exception ex)
                {
                    SetStatus(OneLine(ex.Message), true);
                }
            }
            _dirtyProfile = true;
            _selectedButton = (k >= 2 && k <= 4) ? k : _selectedButton;
            SetStatus(k >= 2 && k <= 4
                ? "狙击键已绑定到「" + GtKeyTable.ButtonNames[k] + "」，锁定 " + _profile.SniperDpi + " DPI"
                : "已关闭狙击键触发");
            Invalidate();
        }

        private void SyncSniperCodeInKeys()
        {
            GtKeyCode sniper = GtKeyCode.Sniper(GtProtocol.EncodeDpiRaw(_profile.SniperDpi));
            int slots = _keys.Raw.Length / 3;
            for (int slot = 0; slot < slots; slot++)
            {
                int off = slot * 3;
                if (_keys.Raw[off] == 0xF0)
                {
                    _keys.Raw[off + 1] = sniper.B1;
                    _keys.Raw[off + 2] = sniper.B2;
                }
            }
        }

        private void MarkProfileDirty(string message)
        {
            _dirtyProfile = true;
            _status = message + " · 点击「保存到鼠标」写入";
            _statusKind = "ok";
            Invalidate();
        }

        private void HandleClickKeys(string key)
        {
            if (key.StartsWith("button:"))
            {
                int i; if (int.TryParse(key.Substring(7), out i) && i >= 0 && i < 5) { _selectedButton = i; Invalidate(); }
                return;
            }
            if (key.StartsWith("cat:"))
            {
                _keyCategory = key.Substring(4);
                Invalidate();
                return;
            }
            if (key == "keys_reset")
            {
                _keys.ResetToDefaults();
                _profile.SniperKeyIndex = 5;
                _dirtyKeys = true;
                _dirtyProfile = true;
                _status = "已恢复默认 5 键映射 · 点击「保存到鼠标」写入";
                _statusKind = "ok";
                Invalidate();
                return;
            }
            if (key.StartsWith("preset:"))
            {
                int idx; if (!int.TryParse(key.Substring(7), out idx)) return;
                GtKeyCode code;
                bool isSniper = false;
                if (_keyCategory == "宏")
                {
                    if (idx < 0 || idx >= _macros.Count) return;
                    code = GtKeyCode.Macro(idx, _macros[idx].PlayMode);
                }
                else
                {
                    List<GtKeyPreset> list = GetCategoryPresets(_keyCategory);
                    if (idx < 0 || idx >= list.Count) return;
                    GtKeyPreset p = list[idx];
                    isSniper = p.IsSniper;
                    code = isSniper ? GtKeyCode.Sniper(GtProtocol.EncodeDpiRaw(_profile.SniperDpi)) : p.Code;
                }
                try
                {
                    _keys.Assign(_selectedButton, code);
                }
                catch (Exception ex)
                {
                    SetStatus(OneLine(ex.Message), true);
                    Invalidate();
                    return;
                }
                if (isSniper)
                {
                    _profile.SniperKeyIndex = (_selectedButton >= 2 && _selectedButton <= 4) ? _selectedButton : 5;
                    _dirtyProfile = true;
                }
                else if (_profile.SniperKeyIndex == _selectedButton)
                {
                    _profile.SniperKeyIndex = 5;
                    _dirtyProfile = true;
                }
                _dirtyKeys = true;
                _status = "「" + GtKeyTable.ButtonNames[_selectedButton] + "」已设为「" + code.DisplayName(_macros) + "」 · 点击「保存到鼠标」写入";
                _statusKind = "ok";
                Invalidate();
            }
        }

        private void HandleClickMacros(string key)
        {
            if (key.StartsWith("macro:"))
            {
                int i; if (int.TryParse(key.Substring(6), out i) && i >= 0 && i < _macros.Count) { _selectedMacro = i; Invalidate(); }
                return;
            }
            if (key.StartsWith("macro_mode:"))
            {
                int m; if (!int.TryParse(key.Substring(11), out m) || m < 0 || m > 2) return;
                if (_selectedMacro < 0 || _selectedMacro >= _macros.Count) return;
                _macros[_selectedMacro].PlayMode = m;
                _keys.UpdateMacroPlayMode(_selectedMacro, m);
                _dirtyMacros = true;
                _dirtyKeys = true;
                _status = "宏播放方式已设为「" + GtKeyCode.GtMacroPlayModeName(m) + "」 · 点击「保存到鼠标」写入";
                _statusKind = "ok";
                Invalidate();
                return;
            }
            if (key.StartsWith("macro_new:"))
            {
                int t; if (!int.TryParse(key.Substring(10), out t) || t < 0 || t >= _templates.Count) return;
                if (_macros.Count >= (int)MaxRowsMacros)
                {
                    SetStatus("最多保存 6 个宏（受界面与板载存储空间限制）", true);
                    Invalidate();
                    return;
                }
                GtMacroTemplate tpl = _templates[t];
                GtMacro m = new GtMacro();
                m.Name = MakeUniqueMacroName(tpl.Title);
                m.PlayMode = 0;
                try { m.Actions = tpl.Build(); }
                catch { m.Actions = new List<GtMacroAction>(); }
                _macros.Add(m);
                _selectedMacro = _macros.Count - 1;
                _dirtyMacros = true;
                _status = "已新建宏「" + m.Name + "」 · 可在「按键」页绑定到鼠标按键";
                _statusKind = "ok";
                Invalidate();
                return;
            }
            if (key == "macro_del")
            {
                if (_selectedMacro < 0 || _selectedMacro >= _macros.Count) return;
                int idx = _selectedMacro;
                string name = _macros[idx].Name;
                _macros.RemoveAt(idx);
                _keys.RemapAfterMacroDeletion(idx);
                _dirtyMacros = true;
                _dirtyKeys = true;
                if (_selectedMacro >= _macros.Count) _selectedMacro = _macros.Count - 1;
                _status = "已删除宏「" + name + "」，引用它的按键已恢复默认";
                _statusKind = "ok";
                Invalidate();
            }
        }

        private string MakeUniqueMacroName(string baseName)
        {
            string name = string.IsNullOrEmpty(baseName) ? "新宏" : baseName;
            bool used = true;
            int n = 1;
            while (used)
            {
                used = false;
                for (int i = 0; i < _macros.Count; i++) if (_macros[i].Name == name) { used = true; break; }
                if (used) { n++; name = (string.IsNullOrEmpty(baseName) ? "新宏" : baseName) + " " + n; }
            }
            return name;
        }

        private void SwitchProfile(int index)
        {
            if (index == _activeProfile || _loading || _saving) return;
            if (HasDirty)
            {
                SetStatus("当前有未保存的更改，请先保存或点击「还原更改」再切换配置档", true);
                Invalidate();
                return;
            }
            _loading = true;
            _status = "正在切换到「" + GtProtocol.ProfileNames[index] + "」配置档…";
            _statusKind = "info";
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    _session.SwitchProfile(index);
                    GtSnapshot s = _session.ReadSnapshot();
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _loading = false;
                            ApplySnapshot(s, false, "已切换到「" + GtProtocol.ProfileNames[index] + "」配置档");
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
                            SetStatus("切换配置档失败：" + OneLine(ex.Message), true);
                            Invalidate();
                        }));
                    }
                    catch { }
                }
            });
        }

        private void SaveAll()
        {
            if (_snap == null || _loading || _saving) return;
            if (!HasDirty)
            {
                _status = "没有需要保存的更改";
                _statusKind = "info";
                Invalidate();
                return;
            }
            try { _profile.ToBytes(); }
            catch (Exception ex) { SetStatus(OneLine(ex.Message), true); Invalidate(); return; }
            bool hasLeft = false;
            for (int b = 0; b < 5; b++) if (_keys.Code(b).IsLeftClick) hasLeft = true;
            if (!hasLeft) { SetStatus("至少需要保留一个「主键 / 左键」，请先修正按键映射", true); Invalidate(); return; }
            if (_dirtyMacros)
            {
                try { GtMacroBinary.Encode(_macros); }
                catch (Exception ex) { SetStatus(OneLine(ex.Message), true); Invalidate(); return; }
            }

            _saving = true;
            _status = "正在写入鼠标…";
            _statusKind = "info";
            Invalidate();
            bool dp = _dirtyProfile, dk = _dirtyKeys, dm = _dirtyMacros;
            GtProfile pSnap = _profile.Clone();
            byte[] keySnap = (byte[])_keys.Raw.Clone();
            List<GtMacro> macroSnap = new List<GtMacro>();
            for (int i = 0; i < _macros.Count; i++) macroSnap.Add(_macros[i].Clone());

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (dm)
                        _session.WriteMacrosAndKeys(macroSnap, pSnap.ProfileIndex, keySnap);
                    else if (dk)
                        _session.WriteKeys(pSnap.ProfileIndex, keySnap);
                    if (dp)
                        _session.WriteProfile(pSnap);
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _saving = false;
                            _dirtyProfile = false; _dirtyKeys = false; _dirtyMacros = false;
                            _snap.Profile = pSnap.Clone();
                            _snap.KeyTable = new GtKeyTable(keySnap, _keys.DefaultRaw);
                            _snap.Macros = new List<GtMacro>();
                            for (int i = 0; i < macroSnap.Count; i++) _snap.Macros.Add(macroSnap[i].Clone());
                            _savedFlashUntil = _animClock + 1.8f;
                            _status = "已保存到鼠标 · " + DateTime.Now.ToString("HH:mm:ss");
                            _statusKind = "ok";
                            if (Saved != null) { try { Saved(); } catch { } }
                            Invalidate();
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
                            _saving = false;
                            SetStatus("保存失败：" + OneLine(ex.Message), true);
                            Invalidate();
                        }));
                    }
                    catch { }
                }
            });
        }

        private static string OneLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\r", " ").Replace("\n", " ").Trim();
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

            // 轻微冷白雾面，保证小字对比度
            using (SolidBrush wash = new SolidBrush(Color.FromArgb(34, 244, 249, 255)))
                g.FillRectangle(wash, 12f, 12f, W - 24f, H - 24f);

            DrawTitleBar(g);
            DrawProfileTabs(g);
            DrawLeftPanel(g);
            DrawContentPanel(g);
            DrawFooter(g);
        }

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
            using (GraphicsPath p = GlassUi.Round(r, r.Height / 2f))
            using (SolidBrush b = new SolidBrush(on ? Color.FromArgb(235, Accent) : Color.FromArgb(hover ? 105 : 70, 100, 116, 139)))
                g.FillPath(b, p);
            using (GraphicsPath p = GlassUi.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f), r.Height / 2f))
            using (Pen pen = new Pen(Color.FromArgb(on ? 130 : 90, 255, 255, 255), 1f))
                g.DrawPath(pen, p);
            float th = r.Height - 6f;
            float tx = on ? (r.Right - th - 3f) : (r.X + 3f);
            RectangleF thumb = new RectangleF(tx, r.Y + 3f, th, th);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(250, 255, 255, 255)))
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

        // ───────────────────────── 顶部与配置档 ─────────────────────────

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
            IconPainter.DrawMouse(g, new RectangleF(iconRect.X + 10f, iconRect.Y + 9.5f, 20f, 20f), Color.White, 1.6f);

            DrawText(g, "华为星跃鼠标 GT", _fTitle, Ink, 76f, 11f, 470f, 30f, StringAlignment.Near, StringAlignment.Center, false);
            string sub = "GoPlay 协议 · 板载配置";
            if (_snap != null)
            {
                sub = _snap.DeviceName + " · " + _snap.Transport + (_snap.Firmware.Length > 0 ? " · 固件 " + _snap.Firmware : "");
            }
            else if (_loading) sub = "正在连接鼠标…";
            DrawText(g, sub, _fSub, Color.FromArgb(255, 30, 41, 59), 77f, 37f, 610f, 18f, StringAlignment.Near, StringAlignment.Center, true);

            // 右上角：电量胶囊
            RectangleF pctRect = new RectangleF(744f, 18f, 110f, 32f);
            DrawGlassTile(g, pctRect, 16f, 130f, 92f);
            string pctText = "--";
            Color pctColor = Muted;
            if (_snap != null && _snap.BatteryPercent >= 0)
            {
                pctText = _snap.BatteryPercent + "%" + (_snap.Charging ? (_snap.BatteryPercent >= 100 ? " ✓" : " ⚡") : "");
                pctColor = _snap.Charging ? (_snap.BatteryPercent >= 100 ? Green : Blue) : (_snap.BatteryPercent <= 15 ? Red : Green);
            }
            else if (_session.IsDemo) { pctText = "演示"; pctColor = Color.FromArgb(255, 109, 40, 217); }
            using (SolidBrush db = new SolidBrush(pctColor))
                g.FillEllipse(db, pctRect.X + 12f, pctRect.Y + 12.5f, 7f, 7f);
            DrawText(g, pctText, _fSmallB, pctColor, pctRect.X + 24f, pctRect.Y, pctRect.Width - 30f, pctRect.Height, StringAlignment.Near, StringAlignment.Center, false);

            bool busy = _loading || _saving;
            RectangleF reloadRect = new RectangleF(862f, 18f, 82f, 32f);
            Reg("reload", reloadRect);
            GlassUi.DrawGlassButton(g, reloadRect, _loading ? "读取中" : "重新读取", _fSmallB,
                _hoverKey == "reload", _pressedKey == "reload", false, false, !busy && _snap != null);
            RectangleF closeRect = new RectangleF(952f, 17f, 34f, 34f);
            Reg("close", closeRect);
            DrawIconButton(g, closeRect, "×", _hoverKey == "close", true, true);
        }

        private void DrawProfileTabs(Graphics g)
        {
            float x0 = 24f, w = 184f, gap = 10f, y = 74f, h = 38f;
            for (int i = 0; i < GtProtocol.ProfileCount; i++)
            {
                RectangleF r = new RectangleF(x0 + i * (w + gap), y, w, h);
                bool active = i == _activeProfile;
                bool hover = _hoverKey == "profile:" + i;
                Reg("profile:" + i, r);
                using (GraphicsPath p = GlassUi.Round(r, 15f))
                {
                    if (active)
                    {
                        using (LinearGradientBrush lb = new LinearGradientBrush(r,
                            Color.FromArgb(245, Accent), Color.FromArgb(240, AccentDeep), 90f))
                            g.FillPath(lb, p);
                    }
                    else
                    {
                        using (LinearGradientBrush lb = new LinearGradientBrush(r,
                            Color.FromArgb(hover ? 170 : 112, 255, 255, 255), Color.FromArgb(hover ? 135 : 74, 255, 255, 255), 90f))
                            g.FillPath(lb, p);
                    }
                }
                using (GraphicsPath p = GlassUi.Round(new RectangleF(r.X + 0.6f, r.Y + 0.6f, r.Width - 1.2f, r.Height - 1.2f), 14.4f))
                using (Pen pen = new Pen(active ? Color.FromArgb(175, 255, 255, 255) : Color.FromArgb(145, 255, 255, 255), 1f))
                    g.DrawPath(pen, p);
                Color fg = active ? Color.White : SoftInk;
                DrawText(g, "P" + (i + 1) + "  " + GtProtocol.ProfileNames[i], _fTab, fg, r.X + 18f, r.Y, r.Width - 76f, r.Height, StringAlignment.Near, StringAlignment.Center, true);
                if (active)
                {
                    RectangleF tag = new RectangleF(r.Right - 56f, r.Y + 10f, 42f, 18f);
                    using (GraphicsPath tp = GlassUi.Round(tag, 9f))
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(58, 255, 255, 255)))
                        g.FillPath(tb, tp);
                    DrawText(g, "当前", _fTiny, Color.White, tag.X, tag.Y, tag.Width, tag.Height, StringAlignment.Center, StringAlignment.Center, false);
                }
            }
        }

        // ───────────────────────── 左侧导航与设备信息 ─────────────────────────

        private void DrawLeftPanel(Graphics g)
        {
            RectangleF panel = new RectangleF(24f, 132f, 190f, 470f);
            GlassUi.DrawGlassPanel(g, panel, 22f, 186, 146, Color.White, true, 65, 8f);

            string[] tabs = new string[] { "性能", "按键", "宏" };
            string[] glyphs = new string[] { "◈", "⌨", "▶" };
            for (int i = 0; i < 3; i++)
            {
                RectangleF r = new RectangleF(38f, 150f + i * 52f, 162f, 42f);
                bool active = _activeTab == i;
                bool hover = _hoverKey == "tab:" + i;
                Reg("tab:" + i, r);
                using (GraphicsPath p = GlassUi.Round(r, 14f))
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
                if (i == 0 && _dirtyProfile || i == 1 && _dirtyKeys || i == 2 && _dirtyMacros)
                {
                    using (SolidBrush db = new SolidBrush(active ? Color.White : Amber))
                        g.FillEllipse(db, r.Right - 16f, r.Y + 17f, 7f, 7f);
                }
            }

            using (Pen lp = new Pen(Color.FromArgb(120, 255, 255, 255), 1f))
                g.DrawLine(lp, 40f, 316f, 198f, 316f);

            DrawText(g, "设备信息", _fH3, Ink, 40f, 326f, 150f, 22f, StringAlignment.Near, StringAlignment.Center, false);

            string model = "—", conn = "—", fw = "—", batt = "—", slot = "—";
            Color battColor = SoftInk;
            if (_snap != null)
            {
                model = GtProtocol.ProductNameForPid(_snap.ProductId).Replace("华为星跃鼠标 GT", "星跃 GT");
                conn = GtProtocol.FullTransportForPid(_snap.ProductId);
                fw = string.IsNullOrEmpty(_snap.Firmware) ? "—" : _snap.Firmware;
                if (_snap.BatteryPercent >= 0)
                {
                    batt = _snap.BatteryPercent + "%" + (_snap.Charging ? (_snap.BatteryPercent >= 100 ? " · 充电完成 ✓" : " · 充电中 ⚡") : "");
                    battColor = _snap.Charging ? (_snap.BatteryPercent >= 100 ? Green : Blue) : (_snap.BatteryPercent <= 15 ? Red : Green);
                }
                slot = "P" + (_activeProfile + 1) + " · " + GtProtocol.ProfileNames[_activeProfile];
            }
            else if (_loading) { conn = "读取中…"; }
            DrawInfoRow(g, 350f, "型号", model, Ink, false);
            DrawInfoRow(g, 388f, "连接", conn, Ink, false);
            DrawInfoRow(g, 426f, "固件", fw, Ink, false);
            DrawInfoRow(g, 464f, "电量", batt, battColor, true);
            DrawInfoRow(g, 502f, "配置档", slot, Ink, false);

            DrawWrapped(g, "修改写入鼠标板载配置，点右下角「保存到鼠标」生效；带圆点表示有未保存更改。", _fTiny,
                Color.FromArgb(255, 71, 85, 105), new RectangleF(40f, 536f, 158f, 58f), StringAlignment.Near);
        }

        private void DrawInfoRow(Graphics g, float y, string label, string value, Color valueColor, bool bold)
        {
            DrawText(g, label, _fTiny, Color.FromArgb(255, 71, 85, 105), 40f, y, 158f, 14f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, value, bold ? _fBodyB : _fBody, valueColor, 40f, y + 14f, 162f, 20f, StringAlignment.Near, StringAlignment.Center, true);
        }

        // ───────────────────────── 右侧内容面板 ─────────────────────────

        private void DrawContentPanel(Graphics g)
        {
            RectangleF panel = new RectangleF(226f, 132f, 750f, 470f);
            GlassUi.DrawGlassPanel(g, panel, 22f, 186, 146, Color.White, true, 65, 8f);
            if (_snap == null)
            {
                if (_loadError.Length > 0) DrawLoadError(g, panel);
                else DrawLoading(g, panel, "正在读取鼠标配置…", "正在通过 GoPlay HID 协议读取 DPI、按键与设备信息");
                return;
            }
            if (_activeTab == 0) DrawPerformance(g);
            else if (_activeTab == 1) DrawKeys(g);
            else DrawMacros(g);

            if (_loading)
            {
                RectangleF pill = new RectangleF(820f, 146f, 128f, 30f);
                DrawGlassTile(g, pill, 15f, 150f, 110f);
                DrawSpinner(g, pill.X + 20f, pill.Y + 15f, 7f, Accent);
                DrawText(g, _saving ? "写入中…" : "读取中…", _fSmallB, Accent, pill.X + 36f, pill.Y, 84f, pill.Height, StringAlignment.Near, StringAlignment.Center, false);
            }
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
            float cx = panel.X + panel.Width / 2f, cy = panel.Y + 128f;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(44, 239, 68, 68)))
                g.FillEllipse(b, cx - 24f, cy - 24f, 48f, 48f);
            DrawText(g, "!", _fTitle, Red, cx - 24f, cy - 24f, 48f, 48f, StringAlignment.Center, StringAlignment.Center, false);
            DrawText(g, "无法读取鼠标配置", _fH2, Ink, panel.X + 40f, cy + 36f, panel.Width - 80f, 28f, StringAlignment.Center, StringAlignment.Center, false);
            DrawWrapped(g, _loadError, _fSmall, SoftInk, new RectangleF(panel.X + 96f, cy + 72f, panel.Width - 192f, 96f), StringAlignment.Center);
            RectangleF retry = new RectangleF(cx - 62f, cy + 180f, 124f, 38f);
            Reg("retry", retry);
            GlassUi.DrawGlassButton(g, retry, "重试读取", _fButton, _hoverKey == "retry", _pressedKey == "retry", true, false, !_loading);
            DrawWrapped(g, "提示：星闪接收器模式下鼠标休眠时无法读取，请先移动或点击鼠标将其唤醒；如果 HUAWEI GoPlay 正在运行，请先退出它。",
                _fTiny, Muted, new RectangleF(panel.X + 86f, cy + 234f, panel.Width - 172f, 44f), StringAlignment.Center);
        }

        // ───────────────────────── 性能页 ─────────────────────────

        private void DrawPerformance(Graphics g)
        {
            float L = 250f, R = 952f;
            DrawText(g, "DPI 灵敏度档位", _fH2, Ink, L, 146f, 260f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "4 档可独立开关 · 步进 50 DPI · 点击卡片选中后调整", _fSmall, Muted, 520f, 148f, R - 520f, 20f, StringAlignment.Far, StringAlignment.Center, true);

            float rowsTop = 168f, rowH = 50f, gap = 5f;
            for (int i = 0; i < GtProtocol.StageCount; i++)
            {
                float top = rowsTop + i * (rowH + gap);
                RectangleF row = new RectangleF(L, top, R - L, rowH);
                bool sel = _selectedStage == i;
                bool hov = _hoverKey.StartsWith("stage_") && _hoverKey.EndsWith(":" + i);
                GtDpiStage st = _profile.Stages[i];
                Reg("stage_sel:" + i, row);
                GlassUi.DrawGlassPanel(g, row, 15f, sel ? 155 : (hov ? 125 : 102), sel ? 126 : (hov ? 98 : 80),
                    sel ? Color.FromArgb(238, 245, 255) : Color.White, false, 0, 0f);
                using (GraphicsPath bp = GlassUi.Round(new RectangleF(row.X + 0.6f, row.Y + 0.6f, row.Width - 1.2f, row.Height - 1.2f), 14.4f))
                using (Pen pen = new Pen(sel ? Color.FromArgb(145, Accent) : Color.FromArgb(95, 255, 255, 255), sel ? 1.4f : 1f))
                    g.DrawPath(pen, bp);

                // 启用开关
                RectangleF sw = new RectangleF(264f, top + 15f, 38f, 20f);
                Reg("stage_toggle:" + i, sw);
                DrawSwitch(g, sw, st.Enabled, _hoverKey == "stage_toggle:" + i);

                // 色彩指示点 + 档位名
                using (SolidBrush cb = new SolidBrush(Color.FromArgb(st.Enabled ? 255 : 120, st.Color.R, st.Color.G, st.Color.B)))
                using (Pen cp = new Pen(Color.FromArgb(210, 255, 255, 255), 1.6f))
                {
                    g.FillEllipse(cb, 316f, top + 19f, 12f, 12f);
                    g.DrawEllipse(cp, 316f, top + 19f, 12f, 12f);
                }
                DrawText(g, "档位 " + (i + 1) + " · " + GtProtocol.StageColorNames[i], _fBodyB, st.Enabled ? Ink : Color.FromArgb(180, Muted),
                    336f, top + 14f, 100f, 22f, StringAlignment.Near, StringAlignment.Center, true);

                // X 轴步进
                DrawText(g, "X", _fTiny, Muted, 438f, top + 17f, 12f, 16f, StringAlignment.Center, StringAlignment.Center, false);
                DrawStepper(g, "stage_minusx:" + i, "stage_plusx:" + i, 452f, top + 11f, 28f, 72f, 28f, st.DpiX.ToString(), st.Enabled);

                // X/Y 分离
                RectangleF xy = new RectangleF(600f, top + 11f, 60f, 28f);
                Reg("stage_xy:" + i, xy);
                DrawChip(g, xy, st.XyIndependent ? "X/Y 分离" : "X = Y", st.XyIndependent, _hoverKey == "stage_xy:" + i, true, 11f);

                // Y 轴或联动提示
                if (st.XyIndependent)
                {
                    DrawStepper(g, "stage_minusy:" + i, "stage_plusy:" + i, 672f, top + 11f, 26f, 62f, 26f, st.DpiY.ToString(), st.Enabled);
                }
                else
                {
                    DrawText(g, "Y 跟随 X", _fSmall, Color.FromArgb(255, 71, 85, 105), 672f, top + 14f, 110f, 22f, StringAlignment.Center, StringAlignment.Center, false);
                }

                // 设为当前档
                RectangleF act = new RectangleF(866f, top + 11f, 82f, 28f);
                Reg("stage_active:" + i, act);
                bool isActive = _profile.ActiveDpiStage == i;
                DrawChip(g, act, isActive ? "当前档" : "设为当前", isActive, _hoverKey == "stage_active:" + i, st.Enabled, 12f);
            }

            // 回报率与静默高度
            DrawText(g, "回报率与静默高度", _fH3, Ink, L, 386f, 180f, 22f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, _snap.IsDongle ? "星闪接收器：最高 4000 Hz" : "USB 有线：最高 8000 Hz", _fSmall, Muted,
                R - 230f, 386f, 230f, 22f, StringAlignment.Far, StringAlignment.Center, false);

            DrawText(g, "回报率", _fBodyB, SoftInk, L, 414f, 60f, 30f, StringAlignment.Near, StringAlignment.Center, false);
            int maxPoll = GtProtocol.MaxPollingIndex(_snap.IsDongle);
            float px = 318f;
            for (int i = 0; i < GtProtocol.PollingValues.Length; i++)
            {
                RectangleF pr = new RectangleF(px, 414f, 66f, 30f);
                Reg("poll:" + i, pr);
                bool enabled = i <= maxPoll;
                DrawChip(g, pr, GtProtocol.PollingValues[i] + " Hz", _profile.PollingIndex == i, _hoverKey == "poll:" + i, enabled, 12f);
                px += 72f;
            }
            if (_snap.IsDongle)
                DrawText(g, "8000 Hz 仅 USB 有线", _fTiny, Color.FromArgb(255, 71, 85, 105), 834f, 418f, 118f, 22f, StringAlignment.Near, StringAlignment.Center, true);

            DrawText(g, "静默高度", _fBodyB, SoftInk, L, 454f, 60f, 30f, StringAlignment.Near, StringAlignment.Center, false);
            float lx = 318f;
            for (int i = 0; i < 3; i++)
            {
                RectangleF lr = new RectangleF(lx, 454f, 74f, 30f);
                Reg("lod:" + i, lr);
                DrawChip(g, lr, GtProtocol.LodNames[i], _profile.Lod == i, _hoverKey == "lod:" + i, true, 12f);
                lx += 82f;
            }

            // 狙击键与灯效
            DrawText(g, "狙击键与灯效", _fH3, Ink, L, 494f, 180f, 22f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "狙击锁定与灯效颜色随配置块写入", _fSmall, Muted, 700f, 494f, 252f, 22f, StringAlignment.Far, StringAlignment.Center, false);

            DrawText(g, "狙击键触发", _fTiny, Muted, L, 520f, 120f, 16f, StringAlignment.Near, StringAlignment.Center, false);
            string[] skNames = new string[] { "中键", "前进", "后退", "关闭" };
            int[] skVals = new int[] { 2, 3, 4, 5 };
            float sx = 250f;
            for (int i = 0; i < 4; i++)
            {
                float w = i == 3 ? 56f : 62f;
                RectangleF sr = new RectangleF(sx, 538f, w, 28f);
                Reg("sniper_key:" + skVals[i], sr);
                DrawChip(g, sr, skNames[i], _profile.SniperKeyIndex == skVals[i], _hoverKey == "sniper_key:" + skVals[i], true, 11f);
                sx += w + 6f;
            }

            DrawText(g, "锁定 DPI", _fTiny, Muted, 540f, 520f, 120f, 16f, StringAlignment.Near, StringAlignment.Center, false);
            DrawStepper(g, "sniper_minus", "sniper_plus", 540f, 536f, 28f, 74f, 28f, _profile.SniperDpi.ToString(), true);

            string ledLabel = "灯效颜色  " + _profile.Led.Hex;
            DrawText(g, ledLabel, _fTiny, Muted, 706f, 520f, 200f, 16f, StringAlignment.Near, StringAlignment.Center, false);
            for (int i = 0; i < LedPresets.Length; i++)
            {
                RectangleF dr = new RectangleF(706f + i * 32f, 536f, 26f, 26f);
                Reg("led:" + i, dr);
                bool selected = _profile.Led.R == LedPresets[i].R && _profile.Led.G == LedPresets[i].G && _profile.Led.B == LedPresets[i].B;
                if (selected)
                {
                    using (Pen sp = new Pen(Color.FromArgb(235, Accent), 2.2f))
                        g.DrawEllipse(sp, dr.X - 2f, dr.Y - 2f, dr.Width + 4f, dr.Height + 4f);
                }
                using (SolidBrush b = new SolidBrush(Color.FromArgb(_hoverKey == "led:" + i ? 255 : 225, LedPresets[i].R, LedPresets[i].G, LedPresets[i].B)))
                    g.FillEllipse(b, dr);
                using (Pen wp = new Pen(Color.FromArgb(210, 255, 255, 255), 1.4f))
                    g.DrawEllipse(wp, dr);
                using (Pen op = new Pen(Color.FromArgb(70, 15, 23, 42), 0.8f))
                    g.DrawEllipse(op, dr);
            }
            DrawText(g, "颜色将写入配置块 0x06–0x08；若当前固件未启用灯效，不影响其他设置。", _fTiny, Color.FromArgb(255, 71, 85, 105),
                L, 570f, R - L, 16f, StringAlignment.Near, StringAlignment.Center, true);
        }

        private void DrawStepper(Graphics g, string minusKey, string plusKey, float x, float y, float btnW, float valueW, float h, string value, bool enabled)
        {
            RectangleF minus = new RectangleF(x, y, btnW, h);
            RectangleF plus = new RectangleF(x + btnW + valueW, y, btnW, h);
            Reg(minusKey, minus);
            Reg(plusKey, plus);
            DrawStepButton(g, minus, false, _hoverKey == minusKey, _pressedKey == minusKey, enabled);
            DrawStepButton(g, plus, true, _hoverKey == plusKey, _pressedKey == plusKey, enabled);
            DrawText(g, value, _fVal, enabled ? Ink : Color.FromArgb(160, Muted), x + btnW, y, valueW, h, StringAlignment.Center, StringAlignment.Center, false);
        }

        private void DrawStepButton(Graphics g, RectangleF r, bool plus, bool hover, bool pressed, bool enabled)
        {
            DrawGlassTile(g, r, 10f, hover ? 175 : 110, hover ? 140 : 76);
            if (pressed)
            {
                using (SolidBrush pb = new SolidBrush(Color.FromArgb(26, 15, 23, 42)))
                using (GraphicsPath pp = GlassUi.Round(r, 10f))
                    g.FillPath(pb, pp);
            }
            GlassUi.DrawStepGlyph(g, r, plus, enabled);
        }

        // ───────────────────────── 按键页 ─────────────────────────

        private List<GtKeyPreset> GetCategoryPresets(string category)
        {
            List<GtKeyPreset> list = new List<GtKeyPreset>();
            string target = category == "DPI 设备" ? "DPI / 设备" : category;
            for (int i = 0; i < _presets.Count; i++)
                if (_presets[i].Category == target) list.Add(_presets[i]);
            return list;
        }

        private void DrawKeys(Graphics g)
        {
            float L = 250f;
            DrawText(g, "鼠标按键", _fH2, Ink, L, 146f, 150f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            RectangleF reset = new RectangleF(470f, 146f, 80f, 28f);
            Reg("keys_reset", reset);
            GlassUi.DrawGlassButton(g, reset, "恢复默认", _fSmallB, _hoverKey == "keys_reset", _pressedKey == "keys_reset", false, false, _snap != null);
            DrawText(g, "选择要修改的按键", _fSmall, Muted, L, 170f, 220f, 18f, StringAlignment.Near, StringAlignment.Center, false);

            float top = 196f, rowH = 58f, gap = 6f;
            for (int b = 0; b < 5; b++)
            {
                RectangleF row = new RectangleF(L, top + b * (rowH + gap), 300f, rowH);
                bool sel = _selectedButton == b;
                bool hov = _hoverKey == "button:" + b;
                Reg("button:" + b, row);
                GlassUi.DrawGlassPanel(g, row, 15f, sel ? 155 : (hov ? 125 : 102), sel ? 126 : (hov ? 98 : 80),
                    sel ? Color.FromArgb(238, 245, 255) : Color.White, false, 0, 0f);
                using (GraphicsPath bp = GlassUi.Round(new RectangleF(row.X + 0.6f, row.Y + 0.6f, row.Width - 1.2f, row.Height - 1.2f), 14.4f))
                using (Pen pen = new Pen(sel ? Color.FromArgb(145, Accent) : Color.FromArgb(95, 255, 255, 255), sel ? 1.4f : 1f))
                    g.DrawPath(pen, bp);

                RectangleF tile = new RectangleF(row.X + 12f, row.Y + 12f, 34f, 34f);
                DrawGlassTile(g, tile, 11f, 160f, 120f);
                IconPainter.DrawMouse(g, new RectangleF(tile.X + 8f, tile.Y + 7f, 18f, 18f), sel ? AccentDeep : SoftInk, 1.5f);

                GtKeyCode cur = _keys.Code(b);
                DrawText(g, GtKeyTable.ButtonNames[b], _fBodyB, Ink, row.X + 56f, row.Y + 7f, 70f, 20f, StringAlignment.Near, StringAlignment.Center, false);
                bool custom = _keys.IsCustomized(b);
                if (custom)
                {
                    RectangleF tag = new RectangleF(row.X + 106f, row.Y + 8f, 44f, 17f);
                    using (GraphicsPath tp = GlassUi.Round(tag, 8.5f))
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(200, 254, 243, 199)))
                        g.FillPath(tb, tp);
                    DrawText(g, "已修改", _fTiny, Amber, tag.X, tag.Y, tag.Width, tag.Height, StringAlignment.Center, StringAlignment.Center, false);
                }
                else
                {
                    DrawText(g, "默认", _fTiny, Color.FromArgb(180, Muted), row.X + 106f, row.Y + 8f, 44f, 17f, StringAlignment.Near, StringAlignment.Center, false);
                }
                string func = cur.DisplayName(_macros);
                DrawText(g, func, _fBodyB, sel ? AccentDeep : SoftInk, row.X + 56f, row.Y + 27f, 190f, 20f, StringAlignment.Near, StringAlignment.Center, true);
                DrawText(g, "0x" + cur.Hex6, _fTiny, Color.FromArgb(190, Muted), row.Right - 80f, row.Y + 33f, 68f, 16f, StringAlignment.Far, StringAlignment.Center, false);
            }

            RectangleF tip = new RectangleF(L, 516f, 300f, 74f);
            DrawGlassPanelLow(g, tip, 14f);
            DrawWrapped(g, "• 至少保留一个「主键 / 左键」，避免鼠标无法点击。\n• 修改不会立刻生效，点右下角「保存到鼠标」写入键表。\n• 宏请先在「宏」页创建，再回到这里绑定。", _fTiny,
                Color.FromArgb(255, 30, 41, 59), new RectangleF(tip.X + 12f, tip.Y + 8f, tip.Width - 24f, tip.Height - 14f), StringAlignment.Near);

            // 右侧选择器
            float RX = 570f, RW = 382f;
            string curLabel = _keys.Code(_selectedButton).DisplayName(_macros);
            DrawText(g, "为「" + GtKeyTable.ButtonNames[_selectedButton] + "」选择功能", _fH2, Ink, RX, 146f, RW, 24f, StringAlignment.Near, StringAlignment.Center, true);
            DrawText(g, "当前：" + curLabel, _fSmall, Muted, RX, 171f, RW, 18f, StringAlignment.Near, StringAlignment.Center, true);

            string[] cats = new string[] { "鼠标", "DPI 设备", "媒体", "快捷键", "宏" };
            float[] widths = new float[] { 52f, 78f, 50f, 64f, 46f };
            float cx = RX;
            for (int i = 0; i < cats.Length; i++)
            {
                RectangleF cr = new RectangleF(cx, 198f, widths[i], 30f);
                Reg("cat:" + cats[i], cr);
                DrawChip(g, cr, cats[i], _keyCategory == cats[i], _hoverKey == "cat:" + cats[i], true, 12f);
                cx += widths[i] + 6f;
            }

            if (_keyCategory == "宏" && _macros.Count == 0)
            {
                DrawWrapped(g, "还没有板载宏。\n请先到左侧「宏」页，从模板新建一个宏，再回来绑定到鼠标按键。", _fBody,
                    Muted, new RectangleF(RX + 16f, 272f, RW - 32f, 80f), StringAlignment.Center);
            }
            else
            {
                List<GtKeyPreset> list = GetCategoryPresets(_keyCategory);
                int count = _keyCategory == "宏" ? _macros.Count : list.Count;
                int maxRows = 8;
                for (int idx = 0; idx < count && idx < 16; idx++)
                {
                    int row = idx / 2, col = idx % 2;
                    if (row >= maxRows) break;
                    RectangleF ir = new RectangleF(RX + col * 192f, 240f + row * 40f, 184f, 34f);
                    string id = "preset:" + idx;
                    Reg(id, ir);
                    GtKeyCode code;
                    string label;
                    if (_keyCategory == "宏")
                    {
                        code = GtKeyCode.Macro(idx, _macros[idx].PlayMode);
                        label = "宏 " + (idx + 1) + " · " + _macros[idx].Name;
                    }
                    else
                    {
                        GtKeyPreset p = list[idx];
                        code = p.IsSniper ? GtKeyCode.Sniper(GtProtocol.EncodeDpiRaw(_profile.SniperDpi)) : p.Code;
                        label = p.DisplayName;
                    }
                    GtKeyCode cur = _keys.Code(_selectedButton);
                    bool selected;
                    if (_keyCategory == "宏") selected = cur.B0 == 0x70 && cur.B1 == idx;
                    else selected = cur.EqualsCode(code);
                    DrawChip(g, ir, label, selected, _hoverKey == id, true, 12f);
                }
            }

            DrawText(g, "当前编码 0x" + _keys.Code(_selectedButton).Hex6 + " · 写入鼠标后生效", _fTiny,
                Color.FromArgb(255, 71, 85, 105), RX, 570f, RW, 18f, StringAlignment.Near, StringAlignment.Center, true);
        }

        private void DrawGlassPanelLow(Graphics g, RectangleF r, float radius)
        {
            GlassUi.DrawGlassPanel(g, r, radius, 86, 62, Color.White, false, 0, 0f);
            using (GraphicsPath p = GlassUi.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f), radius))
            using (Pen pen = new Pen(Color.FromArgb(100, 255, 255, 255), 1f))
                g.DrawPath(pen, p);
        }

        // ───────────────────────── 宏页 ─────────────────────────

        private void DrawMacros(Graphics g)
        {
            float L = 250f;
            DrawText(g, "板载宏", _fH2, Ink, L, 146f, 150f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "已保存 " + _macros.Count + " / 6", _fSmallB, _macros.Count >= 6 ? Amber : Muted, 432f, 148f, 118f, 20f, StringAlignment.Far, StringAlignment.Center, false);
            DrawText(g, "本地保存，保存时与键表一起写入鼠标", _fSmall, Muted, L, 170f, 300f, 18f, StringAlignment.Near, StringAlignment.Center, true);

            if (_macros.Count == 0)
            {
                RectangleF empty = new RectangleF(L, 198f, 300f, 132f);
                DrawGlassPanelLow(g, empty, 15f);
                DrawWrapped(g, "还没有板载宏。\n从右侧选择一个模板，创建后可绑定到鼠标按键。", _fSmall, Muted,
                    new RectangleF(empty.X + 18f, empty.Y + 32f, empty.Width - 36f, 70f), StringAlignment.Center);
            }
            else
            {
                float top = 196f, rowH = 56f, gap = 6f;
                for (int i = 0; i < _macros.Count && i < (int)MaxRowsMacros; i++)
                {
                    RectangleF row = new RectangleF(L, top + i * (rowH + gap), 300f, rowH);
                    bool sel = _selectedMacro == i;
                    bool hov = _hoverKey == "macro:" + i;
                    Reg("macro:" + i, row);
                    GlassUi.DrawGlassPanel(g, row, 15f, sel ? 155 : (hov ? 125 : 102), sel ? 126 : (hov ? 98 : 80),
                        sel ? Color.FromArgb(238, 245, 255) : Color.White, false, 0, 0f);
                    using (GraphicsPath bp = GlassUi.Round(new RectangleF(row.X + 0.6f, row.Y + 0.6f, row.Width - 1.2f, row.Height - 1.2f), 14.4f))
                    using (Pen pen = new Pen(sel ? Color.FromArgb(145, Accent) : Color.FromArgb(95, 255, 255, 255), sel ? 1.4f : 1f))
                        g.DrawPath(pen, bp);
                    DrawText(g, "宏 " + (i + 1) + " · " + _macros[i].Name, _fBodyB, Ink, row.X + 14f, row.Y + 7f, 190f, 20f, StringAlignment.Near, StringAlignment.Center, true);
                    DrawText(g, GtKeyCode.GtMacroPlayModeName(_macros[i].PlayMode), _fTiny, _macros[i].PlayMode == 0 ? Muted : AccentDeep,
                        row.Right - 76f, row.Y + 7f, 64f, 18f, StringAlignment.Far, StringAlignment.Center, false);
                    DrawText(g, _macros[i].Summary(), _fTiny, Muted, row.X + 14f, row.Y + 28f, row.Width - 28f, 18f, StringAlignment.Near, StringAlignment.Center, true);
                }
            }

            float RX = 570f, RW = 382f;
            bool hasSel = _selectedMacro >= 0 && _selectedMacro < _macros.Count;
            if (!hasSel)
            {
                DrawText(g, "从模板新建宏", _fH2, Ink, RX, 146f, RW, 24f, StringAlignment.Near, StringAlignment.Center, false);
                DrawText(g, "选择常用操作模板，创建后可绑定到鼠标按键", _fSmall, Muted, RX, 172f, RW, 18f, StringAlignment.Near, StringAlignment.Center, true);
                for (int i = 0; i < _templates.Count; i++)
                {
                    int row = i / 2, col = i % 2;
                    RectangleF tr = new RectangleF(RX + col * 192f, 204f + row * 66f, 184f, 56f);
                    string id = "macro_new:" + i;
                    Reg(id, tr);
                    DrawTemplateCard(g, tr, _templates[i], _hoverKey == id);
                }
                return;
            }

            DrawText(g, "宏设置", _fH2, Ink, RX, 146f, 160f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            RectangleF del = new RectangleF(RX + RW - 88f, 145f, 88f, 28f);
            Reg("macro_del", del);
            GlassUi.DrawGlassButton(g, del, "删除此宏", _fSmallB, _hoverKey == "macro_del", _pressedKey == "macro_del", false, true, true);
            DrawText(g, "宏 " + (_selectedMacro + 1) + " · " + _macros[_selectedMacro].Name, _fBodyB, AccentDeep, RX, 174f, RW, 22f, StringAlignment.Near, StringAlignment.Center, true);

            DrawText(g, "播放方式", _fTiny, Muted, RX, 202f, 120f, 16f, StringAlignment.Near, StringAlignment.Center, false);
            string[] modes = new string[] { "执行一次", "按住重复", "切换开关" };
            for (int m = 0; m < 3; m++)
            {
                RectangleF mr = new RectangleF(RX + m * 124f, 222f, 116f, 30f);
                Reg("macro_mode:" + m, mr);
                DrawChip(g, mr, modes[m], _macros[_selectedMacro].PlayMode == m, _hoverKey == "macro_mode:" + m, true, 12f);
            }

            DrawText(g, "动作序列", _fTiny, Muted, RX, 264f, 120f, 16f, StringAlignment.Near, StringAlignment.Center, false);
            RectangleF seq = new RectangleF(RX, 284f, RW, 108f);
            DrawGlassPanelLow(g, seq, 14f);
            List<GtMacroAction> acts = _macros[_selectedMacro].Actions;
            if (acts == null || acts.Count == 0)
            {
                DrawText(g, "空宏：没有动作步骤", _fSmall, Muted, seq.X + 14f, seq.Y, seq.Width - 28f, seq.Height, StringAlignment.Center, StringAlignment.Center, true);
            }
            else
            {
                int show = Math.Min(5, acts.Count);
                for (int a = 0; a < show; a++)
                {
                    GtMacroAction act = acts[a];
                    string line = (a + 1) + "   " + act.Label() + (act.IsDown ? "  按下" : "  松开") + "    +" + act.DelayMs + " ms";
                    DrawText(g, line, _fSmall, SoftInk, seq.X + 14f, seq.Y + 8f + a * 18f, seq.Width - 28f, 18f, StringAlignment.Near, StringAlignment.Center, false);
                }
                if (acts.Count > show)
                    DrawText(g, "… 共 " + acts.Count + " 步", _fTiny, Muted, seq.Right - 96f, seq.Bottom - 20f, 84f, 16f, StringAlignment.Far, StringAlignment.Center, false);
            }

            DrawText(g, "从模板新建", _fTiny, Muted, RX, 404f, 160f, 16f, StringAlignment.Near, StringAlignment.Center, false);
            for (int i = 0; i < _templates.Count; i++)
            {
                int row = i / 2, col = i % 2;
                RectangleF tr = new RectangleF(RX + col * 192f, 424f + row * 38f, 184f, 32f);
                string id = "macro_new:" + i;
                Reg(id, tr);
                DrawChip(g, tr, _templates[i].Title, false, _hoverKey == id, true, 12f);
            }
        }

        private void DrawTemplateCard(Graphics g, RectangleF r, GtMacroTemplate tpl, bool hover)
        {
            GlassUi.DrawGlassPanel(g, r, 15f, hover ? 165 : 108, hover ? 130 : 78, Color.White, false, 0, 0f);
            using (GraphicsPath bp = GlassUi.Round(new RectangleF(r.X + 0.6f, r.Y + 0.6f, r.Width - 1.2f, r.Height - 1.2f), 14.4f))
            using (Pen pen = new Pen(hover ? Color.FromArgb(150, Accent) : Color.FromArgb(115, 255, 255, 255), 1f))
                g.DrawPath(pen, bp);
            DrawText(g, tpl.Title, _fBodyB, Ink, r.X + 12f, r.Y + 6f, r.Width - 24f, 20f, StringAlignment.Near, StringAlignment.Center, true);
            DrawText(g, tpl.Description, _fTiny, Muted, r.X + 12f, r.Y + 26f, r.Width - 24f, 22f, StringAlignment.Near, StringAlignment.Center, true);
        }

        // ───────────────────────── 底栏 ─────────────────────────

        private void DrawFooter(Graphics g)
        {
            using (Pen lp = new Pen(Color.FromArgb(135, 255, 255, 255), 1f))
                g.DrawLine(lp, 24f, 618f, 976f, 618f);

            Color dotColor = _statusKind == "err" ? Red : (_statusKind == "warn" ? Amber : (_statusKind == "ok" ? GreenBright : Accent));
            if (_saving || _loading) dotColor = Accent;
            using (SolidBrush db = new SolidBrush(Color.FromArgb(235, dotColor)))
                g.FillEllipse(db, 30f, 651f, 9f, 9f);
            if (_saving || _loading)
                DrawSpinner(g, 34.5f, 655.5f, 7f, Accent);
            Color stColor = _statusKind == "err" ? Red : (_statusKind == "warn" ? Amber : SoftInk);
            DrawText(g, _status, _fBody, stColor, 48f, 640f, 652f, 32f, StringAlignment.Near, StringAlignment.Center, true);

            bool canAct = _snap != null && !_loading && !_saving;
            RectangleF revert = new RectangleF(716f, 640f, 112f, 40f);
            Reg("revert", revert);
            GlassUi.DrawGlassButton(g, revert, "还原更改", _fButton, _hoverKey == "revert", _pressedKey == "revert", false, false, canAct);

            RectangleF save = new RectangleF(840f, 640f, 136f, 40f);
            Reg("save", save);
            if (_saving)
            {
                GlassUi.DrawGlassButton(g, save, "正在写入…", _fButton, false, false, true, false, false);
                DrawSpinner(g, save.X + 22f, save.Y + 20f, 7f, Color.White);
            }
            else
            {
                GlassUi.DrawGlassButton(g, save, "保存到鼠标", _fButton, _hoverKey == "save", _pressedKey == "save", true, false, canAct);
                if (_savedFlashUntil > 0)
                {
                    using (GraphicsPath p = GlassUi.Round(save, 18f))
                    using (Pen pn = new Pen(Color.FromArgb(170, 16, 185, 129), 2f))
                        g.DrawPath(pn, p);
                }
            }
        }
    }
}