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
    /// 前行者 X87（EWEADN 87 系列 2.4G 接收器）设备设置窗口。
    /// 按官方网页驱动 hub.eweadn.cn/hfd87 的 xd 协议实现：概览 / 灯效设定 / 自定义按键 / 高级键 SOCD，
    /// 沿用主界面的苹果液态玻璃风格与交互。
    /// </summary>
    public sealed class EweadnForm : Form
    {
        private const float W = 1000f;
        private const float H = 704f;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private readonly IEweadnSession _session;
        private EweadnSnapshot _snap;
        private List<EweadnEffectDef> _effects = new List<EweadnEffectDef>();
        private readonly List<EweadnKeyChoice> _choices = EweadnLayout.BuildChoices();

        private EweadnLighting _light;
        private EweadnLighting _baseLight;
        private byte[] _keys;
        private byte[] _baseKeys;
        private byte[] _kb;
        private byte[] _baseKb;

        private readonly Dictionary<string, RectangleF> _hits = new Dictionary<string, RectangleF>();
        private readonly List<string> _hitOrder = new List<string>();

        private int _activeTab = 0;
        private int _selectedKeyValue = -1;
        private bool _pickerOpen;
        private string _pickerCategory = "常用";

        // 高级键（SOCD）编辑状态
        private int _advBound = -1;
        private int _advModeIdx = 0;
        private int _advKey1 = -1;
        private int _advKey2 = -1;
        private int _advPick = 0; // 0=触发键 1=按键1 2=按键2 -1=无

        private bool _loading;
        private bool _saving;
        private bool _loadedOnce;
        private bool _disposed;
        private string _loadError = "";
        private string _status = "正在初始化…";
        private string _statusKind = "info";
        private float _closeWarnUntil = -1f;
        private float _savedFlashUntil = -1f;

        private Bitmap _wall;
        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBig = new Font("Microsoft YaHei UI", 17f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fH2 = new Font("Microsoft YaHei UI", 11.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fH3 = new Font("Microsoft YaHei UI", 10.3f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBody = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fBodyB = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmallB = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fTiny = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fVal = new Font("Microsoft YaHei UI", 10.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fTab = new Font("Microsoft YaHei UI", 10.2f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fKey = new Font("Microsoft YaHei UI", 7.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fKeySmall = new Font("Microsoft YaHei UI", 6.7f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fKeyCap = new Font("Microsoft YaHei UI", 6.7f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fKeyMini = new Font("Microsoft YaHei UI", 5.9f, FontStyle.Bold, GraphicsUnit.Point);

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

        private static readonly Color[] Palette = new Color[]
        {
            Color.FromArgb(255, 255, 59, 48),
            Color.FromArgb(255, 255, 149, 0),
            Color.FromArgb(255, 255, 204, 0),
            Color.FromArgb(255, 52, 199, 89),
            Color.FromArgb(255, 0, 199, 190),
            Color.FromArgb(255, 10, 132, 255),
            Color.FromArgb(255, 175, 82, 222),
            Color.FromArgb(255, 255, 255, 255)
        };

        private static readonly int[] RestVals = new int[] { 0, 2, 5, 10, 15, 30 };
        private static readonly string[] RestLabels = new string[] { "关闭", "2 分", "5 分", "10 分", "15 分", "30 分" };
        private static readonly string[] GearNames = new string[] { "爱心呼吸", "背景呼吸", "同时呼吸", "常亮模式" };
        private static readonly string[] PickerCats = new string[] { "常用", "字母", "数字", "功能", "媒体" };

        public Action Saved;

        public EweadnForm(IEweadnSession session, int initialTab)
        {
            if (session == null) throw new ArgumentNullException("session");
            _session = session;
            _activeTab = Math.Max(0, Math.Min(3, initialTab));
            Text = "前行者 X87 键盘 · 设备设置";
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
            try { if (!_disposed) { _disposed = true; _session.Dispose(); } } catch { }
            try
            {
                _fTitle.Dispose(); _fBig.Dispose(); _fSub.Dispose(); _fH2.Dispose(); _fH3.Dispose(); _fBody.Dispose(); _fBodyB.Dispose();
                _fSmall.Dispose(); _fSmallB.Dispose(); _fTiny.Dispose(); _fVal.Dispose(); _fTab.Dispose(); _fButton.Dispose();
                _fKey.Dispose(); _fKeySmall.Dispose(); _fKeyCap.Dispose(); _fKeyMini.Dispose();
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
            if (_savedFlashUntil > 0 && _animClock > _savedFlashUntil) _savedFlashUntil = -1f;
            if (Visible) Invalidate();
        }

        private void SetStatus(string text, string kind)
        {
            _status = text ?? "";
            _statusKind = kind ?? "info";
        }

        private static string OneLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private static bool BytesSame(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static bool BytesSame16(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length < 16 || b.Length < 16) return false;
            for (int i = 0; i < 16; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private bool DirtyLight { get { return _light != null && _baseLight != null && !_light.SameAs(_baseLight); } }
        private bool DirtyKeys { get { return _keys != null && !BytesSame(_keys, _baseKeys); } }
        private bool DirtyKb { get { return _kb != null && !BytesSame16(_kb, _baseKb); } }
        private bool HasDirty { get { return DirtyLight || DirtyKeys || DirtyKb; } }

        private EweadnEffectDef CurrentEffect
        {
            get
            {
                if (_light == null) return null;
                EweadnEffectDef d = EweadnEffects.Find(_effects, _light.Mode);
                return d;
            }
        }

        // ───────────────────────── 读取 / 写入 ─────────────────────────

        private void BeginLoad()
        {
            if (_loading || _saving) return;
            _loading = true;
            _loadError = "";
            _status = "正在读取键盘配置…";
            _statusKind = "info";
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    EweadnSnapshot s = _session.Load();
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _loading = false;
                            ApplySnapshot(s, "已读取键盘配置 · " + DateTime.Now.ToString("HH:mm:ss"));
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
                                SetStatus("读取失败：" + OneLine(ex.Message), "err");
                            }
                            Invalidate();
                        }));
                    }
                    catch { }
                }
            });
        }

        private void ApplySnapshot(EweadnSnapshot s, string status)
        {
            if (s == null || s.Lighting == null || s.Keys == null)
            {
                _loadError = "设备返回的配置数据为空";
                _loading = false;
                Invalidate();
                return;
            }
            _snap = s;
            EweadnModelInfo model = EweadnProtocol.ModelFor(s.VendorNo, s.ProductNo);
            if (model.HeartEffect != s.IsDemo) model.HeartEffect = s.IsDemo;
            _effects = EweadnEffects.ForModel(model);
            _light = s.Lighting.Clone();
            _baseLight = s.Lighting.Clone();
            _keys = (byte[])s.Keys.Clone();
            _baseKeys = (byte[])s.Keys.Clone();
            _kb = s.KeyBoard != null ? (byte[])s.KeyBoard.Clone() : new byte[32];
            _baseKb = s.KeyBoard != null ? (byte[])s.KeyBoard.Clone() : new byte[32];
            _selectedKeyValue = -1;
            _pickerOpen = false;
            _advPick = -1;
            _advBound = -1;
            _advKey1 = -1;
            _advKey2 = -1;
            List<EweadnSocdBinding> sc = EweadnActions.ScanSocd(_keys);
            if (sc.Count > 0) LoadAdvBinding(sc[0]);
            _loadError = "";
            _loadedOnce = true;
            _status = status;
            _statusKind = "ok";
            Invalidate();
        }

        private bool IsKeyValueValidForBinding(int value)
        {
            return EweadnLayout.KeyByValue(value) != null && value != 85;
        }

        private void LoadAdvBinding(EweadnSocdBinding b)
        {
            if (b == null) return;
            _advBound = b.KeyValue;
            _advModeIdx = 0;
            for (int i = 0; i < EweadnActions.SocdModeValues.Length; i++)
                if (EweadnActions.SocdModeValues[i] == b.Mode) _advModeIdx = i;
            _advKey1 = b.Key1Hid;
            _advKey2 = b.Key2Hid;
            _advPick = -1;
        }

        private void SaveAll()
        {
            if (_snap == null || _loading || _saving) return;
            bool dl = DirtyLight, dk = DirtyKeys, db = DirtyKb;
            if (!dl && !dk && !db)
            {
                SetStatus("没有需要保存的更改", "info");
                Invalidate();
                return;
            }
            _saving = true;
            _status = "正在写入键盘，请稍候…";
            _statusKind = "info";
            Invalidate();
            EweadnLighting lcopy = _light.Clone();
            byte[] kcopy = (byte[])_keys.Clone();
            byte[] bcopy = new byte[16];
            Array.Copy(_kb, bcopy, 16);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null;
                try
                {
                    if (dl) _session.SaveLighting(lcopy);
                    if (dk) _session.SaveKeys(kcopy);
                    if (db) _session.SaveKeyboard(bcopy);
                }
                catch (Exception ex) { err = OneLine(ex.Message); }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        _saving = false;
                        if (err != null)
                        {
                            SetStatus("保存失败：" + err, "err");
                            Invalidate();
                            return;
                        }
                        if (dl) { _baseLight = lcopy.Clone(); _light = lcopy.Clone(); }
                        if (dk) { _baseKeys = (byte[])kcopy.Clone(); _keys = (byte[])kcopy.Clone(); }
                        if (db) { for (int i = 0; i < 16; i++) { _kb[i] = bcopy[i]; _baseKb[i] = bcopy[i]; } }
                        _savedFlashUntil = _animClock + 1.8f;
                        _statusKind = "ok";
                        _status = "已保存到键盘 · " + DateTime.Now.ToString("HH:mm:ss") + (dl ? " · 灯效已生效" : "");
                        if (Saved != null) { try { Saved(); } catch { } }
                        Invalidate();
                    }));
                }
                catch { }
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
            if (k != _hoverKey) { _hoverKey = k; Invalidate(); }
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
            if (_saving) { SetStatus("正在写入键盘，请稍候…", "err"); Invalidate(); return; }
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
                if (_snap == null || (_loadError.Length > 0 && !_loadedOnce)) { BeginLoad(); return; }
                if (_loading) return;
                if (HasDirty && key == "reload")
                {
                    SetStatus("当前有未保存的更改，请先「保存到键盘」或点击「还原更改」", "err");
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

            if (key.StartsWith("tab:"))
            {
                int idx;
                if (int.TryParse(key.Substring(4), out idx))
                {
                    _activeTab = Math.Max(0, Math.Min(3, idx));
                    _pickerOpen = false;
                    Invalidate();
                }
                return;
            }
            if (_snap == null || _loading) return;

            if (_activeTab == 0) { HandleOverviewClick(key); return; }
            if (_activeTab == 1) { HandleLightingClick(key); return; }
            if (_activeTab == 2) { HandleKeysClick(key); return; }
            if (_activeTab == 3) { HandleAdvClick(key); return; }
        }

        private void HandleOverviewClick(string key)
        {
            if (key.StartsWith("rest:"))
            {
                int v;
                if (int.TryParse(key.Substring(5), out v)) { _kb[3] = (byte)v; SetStatus(v == 0 ? "键盘闲置休眠已关闭（待保存）" : "键盘闲置休眠已设为 " + v + " 分钟（待保存）", "info"); Invalidate(); }
                return;
            }
            if (key.StartsWith("resp:"))
            {
                int v;
                if (int.TryParse(key.Substring(5), out v)) { _kb[4] = (byte)v; SetStatus("按键响应时间已设为 " + v + " 档（待保存）", "info"); Invalidate(); }
                return;
            }
        }

        private void HandleLightingClick(string key)
        {
            if (_light == null || _effects.Count == 0) return;
            EweadnEffectDef def = CurrentEffect;
            if (key.StartsWith("fx:"))
            {
                int id;
                if (int.TryParse(key.Substring(3), out id))
                {
                    EweadnEffectDef d = EweadnEffects.Find(_effects, id);
                    if (d == null) return;
                    _light.Mode = d.Id;
                    if (!d.HasDirection) _light.Direction = 0;
                    if (!d.IsGear) _light.GearMode = 0;
                    SetStatus("已选择灯效「" + d.Name + "」（待保存）", "info");
                    Invalidate();
                }
                return;
            }
            if (key.StartsWith("b:"))
            {
                int v; if (int.TryParse(key.Substring(2), out v)) { _light.Brightness = Math.Max(1, Math.Min(5, v)); SetStatus("亮度已设为 " + _light.Brightness + " 档（待保存）", "info"); Invalidate(); }
                return;
            }
            if (key.StartsWith("sp:"))
            {
                int v; if (int.TryParse(key.Substring(3), out v)) { _light.Speed = Math.Max(1, Math.Min(5, v)); SetStatus("速度已设为 " + _light.Speed + " 档（待保存）", "info"); Invalidate(); }
                return;
            }
            if (key == "dir:0" || key == "dir:1")
            {
                _light.Direction = key == "dir:1" ? 1 : 0;
                SetStatus("灯效方向已更新（待保存）", "info");
                Invalidate();
                return;
            }
            if (key == "colorful")
            {
                if (def == null || !def.HasColor) return;
                _light.Colorful = !_light.Colorful;
                SetStatus(_light.Colorful ? "已开启多彩模式（待保存）" : "已关闭多彩模式，使用自定义主色（待保存）", "info");
                Invalidate();
                return;
            }
            if (key.StartsWith("c:"))
            {
                int i; if (int.TryParse(key.Substring(2), out i) && i >= 0 && i < Palette.Length)
                {
                    _light.R = Palette[i].R; _light.G = Palette[i].G; _light.B = Palette[i].B; _light.Colorful = false;
                    SetStatus("主色已更新（待保存）", "info");
                    Invalidate();
                }
                return;
            }
            if (key.StartsWith("cc:"))
            {
                int i; if (int.TryParse(key.Substring(3), out i) && i >= 0 && i < Palette.Length)
                {
                    _light.SubR = Palette[i].R; _light.SubG = Palette[i].G; _light.SubB = Palette[i].B; _light.Colorful = false;
                    SetStatus("背景色已更新（待保存）", "info");
                    Invalidate();
                }
                return;
            }
            if (key.StartsWith("gear:"))
            {
                int i; if (int.TryParse(key.Substring(5), out i) && i >= 0 && i < GearNames.Length)
                {
                    _light.GearMode = i;
                    SetStatus("心动时刻模式已设为「" + GearNames[i] + "」（待保存）", "info");
                    Invalidate();
                }
                return;
            }
        }

        private void HandleKeysClick(string key)
        {
            if (_pickerOpen)
            {
                if (key == "pick_close" || key == "pick_bg") { _pickerOpen = false; Invalidate(); return; }
                if (key.StartsWith("pickcat:"))
                {
                    _pickerCategory = key.Substring(8);
                    Invalidate();
                    return;
                }
                if (key.StartsWith("pick:"))
                {
                    int idx; if (int.TryParse(key.Substring(5), out idx) && idx >= 0 && idx < _choices.Count && _selectedKeyValue >= 0)
                    {
                        EweadnKeyChoice c = _choices[idx];
                        byte[] act = c.IsMedia ? EweadnActions.Media(c.Consumer) : EweadnActions.Basic(c.Hid);
                        EweadnActions.SetAction(_keys, _selectedKeyValue, act);
                        _pickerOpen = false;
                        EweadnKeyDef kd = EweadnLayout.KeyByValue(_selectedKeyValue);
                        string kn = kd != null ? kd.Full : ("键位 #" + _selectedKeyValue);
                        SetStatus("已将「" + kn + "」重映射为「" + c.Label + "」（待保存）", "info");
                        Invalidate();
                    }
                    return;
                }
                return;
            }
            if (key.StartsWith("k:"))
            {
                int v;
                if (int.TryParse(key.Substring(2), out v))
                {
                    _selectedKeyValue = v;
                    EweadnKeyDef kd = EweadnLayout.KeyByValue(v);
                    byte[] act = EweadnActions.GetAction(_keys, v);
                    SetStatus("已选「" + (kd != null ? kd.Full : ("键位 #" + v)) + "」 · 当前功能：" + EweadnActions.Describe(act), "info");
                    Invalidate();
                }
                return;
            }
            if (_selectedKeyValue < 0) return;
            if (key == "key_remap")
            {
                if (_selectedKeyValue == 85) { SetStatus("Fn 键由键盘固件固定，不能重映射", "warn"); Invalidate(); return; }
                _pickerOpen = true;
                _pickerCategory = "常用";
                Invalidate();
                return;
            }
            if (key == "key_default")
            {
                if (_selectedKeyValue == 85) return;
                EweadnActions.SetAction(_keys, _selectedKeyValue, EweadnActions.DefaultAction(_selectedKeyValue));
                SetStatus("已还原为默认功能（待保存）", "info");
                Invalidate();
                return;
            }
            if (key == "key_disable")
            {
                if (_selectedKeyValue == 85) return;
                EweadnActions.SetAction(_keys, _selectedKeyValue, EweadnActions.Disabled());
                SetStatus("已禁用该按键（待保存）", "info");
                Invalidate();
                return;
            }
        }

        private void HandleAdvClick(string key)
        {
            if (key == "adv:new")
            {
                _advBound = -1; _advModeIdx = 0; _advKey1 = -1; _advKey2 = -1; _advPick = 0;
                SetStatus("新建 SOCD：请先在下方键盘点击触发键", "info");
                Invalidate();
                return;
            }
            if (key.StartsWith("adv:row:"))
            {
                int i; if (int.TryParse(key.Substring(8), out i))
                {
                    List<EweadnSocdBinding> list = EweadnActions.ScanSocd(_keys);
                    if (i >= 0 && i < list.Count)
                    {
                        LoadAdvBinding(list[i]);
                        SetStatus("正在编辑「" + KeyName(list[i].KeyValue) + "」的 SOCD 配置", "info");
                        Invalidate();
                    }
                }
                return;
            }
            if (key.StartsWith("adv:mode:"))
            {
                int i; if (int.TryParse(key.Substring(9), out i) && i >= 0 && i < EweadnActions.SocdModeValues.Length) { _advModeIdx = i; Invalidate(); }
                return;
            }
            if (key.StartsWith("adv:pick:"))
            {
                int i; if (int.TryParse(key.Substring(8), out i) && i >= 0 && i <= 2) { _advPick = i; Invalidate(); }
                return;
            }
            if (key == "adv:write")
            {
                if (_advBound < 0 || !IsKeyValueValidForBinding(_advBound)) { SetStatus("请先在键盘上点击一个触发键（Fn 键不可用）", "err"); Invalidate(); return; }
                if (_advKey1 <= 0 || _advKey2 <= 0) { SetStatus("请为 SOCD 选择两个方向按键", "err"); Invalidate(); return; }
                if (_advKey1 == _advKey2) { SetStatus("两个方向按键不能是同一个键", "err"); Invalidate(); return; }
                EweadnActions.SetAction(_keys, _advBound, EweadnActions.Socd(EweadnActions.SocdModeValues[_advModeIdx], _advKey1, _advKey2));
                _advPick = -1;
                SetStatus("已写入「" + KeyName(_advBound) + "」的 SOCD 配置（待保存）", "info");
                Invalidate();
                return;
            }
            if (key == "adv:clear")
            {
                if (_advBound < 0) { SetStatus("请先选择要清除的 SOCD 触发键", "err"); Invalidate(); return; }
                EweadnActions.SetAction(_keys, _advBound, EweadnActions.DefaultAction(_advBound));
                SetStatus("已清除「" + KeyName(_advBound) + "」的高级键功能（待保存）", "info");
                Invalidate();
                return;
            }
            if (key.StartsWith("k:"))
            {
                int v; if (!int.TryParse(key.Substring(2), out v)) return;
                EweadnKeyDef kd = EweadnLayout.KeyByValue(v);
                if (kd == null) return;
                if (_advPick == 0)
                {
                    _advBound = v;
                    byte[] act = EweadnActions.GetAction(_keys, v);
                    if (act[0] == 11)
                    {
                        EweadnSocdBinding b = new EweadnSocdBinding();
                        b.KeyValue = v; b.Mode = act[1]; b.Key1Hid = act[2]; b.Key2Hid = act[3];
                        LoadAdvBinding(b);
                        SetStatus("该键已有 SOCD，已载入参数；改动后点击「写入高级键」", "info");
                    }
                    else
                    {
                        _advModeIdx = 0; _advKey1 = -1; _advKey2 = -1; _advPick = 1;
                        SetStatus("触发键：" + kd.Full + " · 请点击第一个方向按键", "info");
                    }
                    Invalidate();
                    return;
                }
                if (_advPick == 1)
                {
                    if (kd.DefaultHid == 175) { SetStatus("Fn 键不能作为 SOCD 方向按键", "err"); Invalidate(); return; }
                    _advKey1 = kd.DefaultHid;
                    if (_advKey2 == _advKey1) _advKey2 = -1;
                    _advPick = 2;
                    SetStatus("按键 1：" + kd.Full + " · 请点击第二个方向按键", "info");
                    Invalidate();
                    return;
                }
                if (_advPick == 2)
                {
                    if (kd.DefaultHid == 175) { SetStatus("Fn 键不能作为 SOCD 方向按键", "err"); Invalidate(); return; }
                    if (kd.DefaultHid == _advKey1) { SetStatus("两个方向按键不能是同一个键", "err"); Invalidate(); return; }
                    _advKey2 = kd.DefaultHid;
                    _advPick = -1;
                    SetStatus("参数已齐全：点击「写入高级键」暂存修改", "info");
                    Invalidate();
                    return;
                }
                // 无拾取步骤时，点击键盘直接选中该键作为触发键
                _advBound = v;
                byte[] a2 = EweadnActions.GetAction(_keys, v);
                if (a2[0] == 11)
                {
                    EweadnSocdBinding b2 = new EweadnSocdBinding();
                    b2.KeyValue = v; b2.Mode = a2[1]; b2.Key1Hid = a2[2]; b2.Key2Hid = a2[3];
                    LoadAdvBinding(b2);
                }
                else
                {
                    _advModeIdx = 0; _advKey1 = -1; _advKey2 = -1; _advPick = 1;
                    SetStatus("触发键：" + kd.Full + " · 请点击第一个方向按键", "info");
                }
                Invalidate();
                return;
            }
        }

        private string KeyName(int value)
        {
            EweadnKeyDef k = EweadnLayout.KeyByValue(value);
            return k != null ? k.Full : ("键位 #" + value);
        }

        private static RectangleF KeyRect(EweadnKeyDef k, float kx, float ky, float unit, float kh, float gap)
        {
            return new RectangleF(kx + k.X * unit + gap * 0.5f, ky + k.Y * (kh + gap) + gap * 0.5f, k.W * unit - gap, kh - gap);
        }

        private static int PaletteIndex(int r, int g, int b)
        {
            for (int i = 0; i < Palette.Length; i++)
                if (Palette[i].R == r && Palette[i].G == g && Palette[i].B == b) return i;
            return -1;
        }

        // ───────────────────────── 绘制基础 ─────────────────────────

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

        private void DrawSwitch(Graphics g, RectangleF r, bool on, bool hover, bool enabled)
        {
            using (GraphicsPath p = GlassUi.Round(r, r.Height / 2f))
            using (SolidBrush b = new SolidBrush(on ? Color.FromArgb(enabled ? 235 : 120, Accent) : Color.FromArgb(enabled ? (hover ? 105 : 70) : 45, 100, 116, 139)))
                g.FillPath(b, p);
            using (GraphicsPath p = GlassUi.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f), r.Height / 2f))
            using (Pen pen = new Pen(Color.FromArgb(on ? 130 : 90, 255, 255, 255), 1f))
                g.DrawPath(pen, p);
            float th = r.Height - 6f;
            float tx = on ? (r.Right - th - 3f) : (r.X + 3f);
            RectangleF thumb = new RectangleF(tx, r.Y + 3f, th, th);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(enabled ? 250 : 170, 255, 255, 255)))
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
            DrawChip(g, r, text, active, hover, enabled, radius, false);
        }

        private void DrawChip(Graphics g, RectangleF r, string text, bool active, bool hover, bool enabled, float radius, bool smallFont)
        {
            using (GraphicsPath p = GlassUi.Round(r, radius))
            {
                if (active)
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(r,
                        Color.FromArgb(enabled ? 245 : 150, Accent), Color.FromArgb(enabled ? 240 : 150, AccentDeep), 90f))
                        g.FillPath(b, p);
                }
                else
                {
                    int top = enabled ? (hover ? 180 : 118) : 58;
                    int bot = enabled ? (hover ? 142 : 82) : 46;
                    using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(top, 255, 255, 255), Color.FromArgb(bot, 255, 255, 255), 90f))
                        g.FillPath(b, p);
                }
            }
            using (GraphicsPath p = GlassUi.Round(new RectangleF(r.X + 0.6f, r.Y + 0.6f, r.Width - 1.2f, r.Height - 1.2f), Math.Max(1f, radius - 0.6f)))
            using (Pen pen = new Pen(active ? Color.FromArgb(170, 255, 255, 255) : Color.FromArgb(enabled ? 165 : 80, 255, 255, 255), 1f))
                g.DrawPath(pen, p);
            Color fg = active ? Color.White : (enabled ? Ink : Color.FromArgb(135, Muted));
            DrawText(g, text, smallFont ? _fSmall : _fSmallB, fg, r.X + 3f, r.Y, r.Width - 6f, r.Height, StringAlignment.Center, StringAlignment.Center, true);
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

        private void DrawInfoRow(Graphics g, float y, string label, string value, Color valueColor, bool bold)
        {
            DrawText(g, label, _fTiny, Color.FromArgb(255, 71, 85, 105), 40f, y, 158f, 13f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, value, bold ? _fBodyB : _fBody, valueColor, 40f, y + 13f, 162f, 20f, StringAlignment.Near, StringAlignment.Center, true);
        }

        // ───────────────────────── 顶部 / 左栏 / 底栏 ─────────────────────────

        private void DrawTitleBar(Graphics g)
        {
            RectangleF iconRect = new RectangleF(24f, 15f, 40f, 40f);
            using (GraphicsPath ip = GlassUi.Round(iconRect, 13.5f))
            using (LinearGradientBrush ib = new LinearGradientBrush(iconRect,
                Color.FromArgb(245, GlassUi.Current.Primary), GlassUi.Current.PrimarySecond, 60f))
                g.FillPath(ib, ip);
            using (GraphicsPath ip = GlassUi.Round(new RectangleF(iconRect.X + 0.6f, iconRect.Y + 0.6f, iconRect.Width - 1.2f, iconRect.Height - 1.2f), 12.9f))
            using (Pen hp = new Pen(Color.FromArgb(140, 255, 255, 255), 1.1f))
                g.DrawPath(hp, ip);
            IconPainter.DrawKeyboard(g, new RectangleF(iconRect.X + 9f, iconRect.Y + 11f, 22f, 18f), Color.White, 1.6f);

            string title = "前行者 X87 键盘";
            if (_snap != null && !string.IsNullOrEmpty(_snap.ModelName)) title = _snap.ModelName;
            DrawText(g, title, _fTitle, Ink, 76f, 11f, 470f, 30f, StringAlignment.Near, StringAlignment.Center, true);
            string sub = "EWEADN 官方网页驱动协议 · 板载配置";
            if (_snap != null)
            {
                sub = _snap.Connection + " · 固件 " + _snap.Firmware + " · EWEADN xd 协议" + (_snap.IsDemo ? " · 演示数据" : "");
            }
            else if (_loading) sub = "正在连接键盘…";
            DrawText(g, sub, _fSub, Color.FromArgb(255, 30, 41, 59), 77f, 37f, 640f, 18f, StringAlignment.Near, StringAlignment.Center, true);

            RectangleF pctRect = new RectangleF(728f, 18f, 126f, 32f);
            DrawGlassTile(g, pctRect, 16f, 130f, 92f);
            string pctText = "--";
            Color pctColor = Muted;
            if (_snap != null && _snap.Battery >= 0)
            {
                pctText = _snap.Battery + "%" + (_snap.Charging ? (_snap.Battery >= 100 ? " · 充电完成 ✓" : " · 充电中 ⚡") : "") + (_snap.IsDemo ? " · 演示" : "");
                pctColor = _snap.Charging ? (_snap.Battery >= 100 ? Green : Blue) : (_snap.Battery <= 15 ? Red : Green);
            }
            using (SolidBrush db = new SolidBrush(pctColor))
                g.FillEllipse(db, pctRect.X + 11f, pctRect.Y + 12.5f, 7f, 7f);
            DrawText(g, pctText, _fSmallB, pctColor, pctRect.X + 23f, pctRect.Y, pctRect.Width - 26f, pctRect.Height, StringAlignment.Near, StringAlignment.Center, true);

            bool busy = _loading || _saving;
            RectangleF reloadRect = new RectangleF(862f, 18f, 82f, 32f);
            Reg("reload", reloadRect);
            GlassUi.DrawGlassButton(g, reloadRect, _loading ? "读取中" : "重新读取", _fSmallB,
                _hoverKey == "reload", _pressedKey == "reload", false, false, !busy && _snap != null);
            RectangleF closeRect = new RectangleF(952f, 17f, 34f, 34f);
            Reg("close", closeRect);
            DrawIconButton(g, closeRect, "×", _hoverKey == "close", true, true);
        }

        private void DrawLeftPanel(Graphics g)
        {
            RectangleF panel = new RectangleF(24f, 132f, 190f, 470f);
            GlassUi.DrawGlassPanel(g, panel, 22f, 186, 146, Color.White, true, 65, 8f);

            string[] tabs = new string[] { "概览", "灯效", "按键", "高级键" };
            string[] glyphs = new string[] { "◎", "✦", "⌨", "⚡" };
            bool[] dirty = new bool[] { DirtyKb, DirtyLight, DirtyKeys, DirtyKeys };
            for (int i = 0; i < 4; i++)
            {
                RectangleF r = new RectangleF(38f, 142f + i * 47f, 162f, 40f);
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
                DrawText(g, glyphs[i], _fSmallB, active ? Color.White : Color.FromArgb(255, 14, 165, 233), r.X + 14f, r.Y, 20f, r.Height, StringAlignment.Center, StringAlignment.Center, false);
                DrawText(g, tabs[i], _fTab, fg, r.X + 42f, r.Y, 100f, r.Height, StringAlignment.Near, StringAlignment.Center, false);
                if (dirty[i])
                {
                    using (SolidBrush db = new SolidBrush(active ? Color.White : Amber))
                        g.FillEllipse(db, r.Right - 16f, r.Y + 16.5f, 7f, 7f);
                }
            }

            using (Pen lp = new Pen(Color.FromArgb(120, 255, 255, 255), 1f))
                g.DrawLine(lp, 40f, 336f, 198f, 336f);

            DrawText(g, "设备信息", _fH3, Ink, 40f, 344f, 150f, 20f, StringAlignment.Near, StringAlignment.Center, false);

            string model = "—", conn = "—", fw = "—", batt = "—", proto = "—";
            Color battColor = SoftInk;
            if (_snap != null)
            {
                model = _snap.ModelName.Replace("前行者 ", "");
                conn = "2.4G 接收器 · 无线";
                fw = string.IsNullOrEmpty(_snap.Firmware) ? "—" : _snap.Firmware;
                batt = _snap.Battery + "%" + (_snap.Charging ? (_snap.Battery >= 100 ? " · 充电完成 ✓" : " · 充电中 ⚡") : "");
                battColor = _snap.Charging ? (_snap.Battery >= 100 ? Green : Blue) : (_snap.Battery <= 15 ? Red : Green);
                proto = "FF60:0061 · 32B";
            }
            else if (_loading) { conn = "读取中…"; }
            DrawInfoRow(g, 356f, "型号", model, Ink, false);
            DrawInfoRow(g, 390f, "连接", conn, Ink, false);
            DrawInfoRow(g, 424f, "固件", fw, Ink, false);
            DrawInfoRow(g, 458f, "电量", batt, battColor, true);
            DrawInfoRow(g, 492f, "协议通道", proto, Ink, false);

            DrawWrapped(g, "修改写入键盘板载配置，点右下角「保存到键盘」生效；带圆点表示有未保存更改。", _fTiny,
                Color.FromArgb(255, 71, 85, 105), new RectangleF(40f, 528f, 158f, 62f), StringAlignment.Near);
        }

        private void DrawContentPanel(Graphics g)
        {
            RectangleF panel = new RectangleF(226f, 132f, 750f, 470f);
            GlassUi.DrawGlassPanel(g, panel, 22f, 186, 146, Color.White, true, 65, 8f);
            if (_snap == null)
            {
                if (_loadError.Length > 0) DrawLoadError(g, panel);
                else DrawLoading(g, panel, "正在读取键盘配置…", "正在通过 EWEADN FF60 厂商通道读取固件、灯效、按键与 SOCD");
                return;
            }
            if (_activeTab == 0) DrawOverview(g);
            else if (_activeTab == 1) DrawLighting(g);
            else if (_activeTab == 2) DrawKeys(g);
            else DrawAdvanced(g);

            if (_pickerOpen && _activeTab == 2) DrawPicker(g);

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
            float cx = panel.X + panel.Width / 2f, cy = panel.Y + 120f;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(44, 239, 68, 68)))
                g.FillEllipse(b, cx - 24f, cy - 24f, 48f, 48f);
            DrawText(g, "!", _fTitle, Red, cx - 24f, cy - 24f, 48f, 48f, StringAlignment.Center, StringAlignment.Center, false);
            DrawText(g, "无法读取键盘配置", _fH2, Ink, panel.X + 40f, cy + 36f, panel.Width - 80f, 28f, StringAlignment.Center, StringAlignment.Center, false);
            DrawWrapped(g, _loadError, _fSmall, SoftInk, new RectangleF(panel.X + 80f, cy + 72f, panel.Width - 160f, 100f), StringAlignment.Center);
            RectangleF retry = new RectangleF(cx - 62f, cy + 190f, 124f, 38f);
            Reg("retry", retry);
            GlassUi.DrawGlassButton(g, retry, "重试读取", _fButton, _hoverKey == "retry", _pressedKey == "retry", true, false, !_loading);
            DrawWrapped(g, "提示：如果键盘已休眠，请按一下键盘按键将其唤醒后重试；如果官方 EWEADN 网页驱动正在占用设备，请先关闭网页或浏览器标签。",
                _fTiny, Muted, new RectangleF(panel.X + 78f, cy + 242f, panel.Width - 156f, 48f), StringAlignment.Center);
        }

        // ───────────────────────── 概览页 ─────────────────────────

        private void DrawOverview(Graphics g)
        {
            DrawText(g, "设备概览", _fH2, Ink, 250f, 146f, 200f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "官方 EWEADN 网页驱动同款 HID 控制协议", _fSmall, Muted, 480f, 148f, 472f, 20f, StringAlignment.Far, StringAlignment.Center, true);

            // 电量与型号卡片
            RectangleF battTile = new RectangleF(250f, 184f, 330f, 196f);
            DrawGlassTile(g, battTile, 18f, 132f, 96f);

            float cx = 314f, cy = 282f, rad = 48f;
            int pct = Math.Max(0, Math.Min(100, _snap.Battery));
            Color ringColor = _snap.Charging ? Amber : (pct <= 5 ? Red : (pct <= 20 ? Color.FromArgb(255, 245, 158, 11) : GreenBright));
            using (Pen bgp = new Pen(Color.FromArgb(46, 100, 116, 139), 10f))
            {
                bgp.StartCap = LineCap.Round; bgp.EndCap = LineCap.Round;
                g.DrawArc(bgp, cx - rad, cy - rad, rad * 2f, rad * 2f, -90f, 359.9f);
            }
            using (Pen fg = new Pen(ringColor, 10f))
            {
                fg.StartCap = LineCap.Round; fg.EndCap = LineCap.Round;
                g.DrawArc(fg, cx - rad, cy - rad, rad * 2f, rad * 2f, -90f, Math.Max(4f, pct * 3.6f));
            }
            DrawText(g, _snap.Battery + "%", _fBig, Ink, cx - 48f, cy - 20f, 96f, 28f, StringAlignment.Center, StringAlignment.Center, false);
            DrawText(g, _snap.Charging ? "充电中" : "当前电量", _fSmall, _snap.Charging ? Amber : Muted, cx - 48f, cy + 10f, 96f, 18f, StringAlignment.Center, StringAlignment.Center, false);

            DrawText(g, _snap.ModelName, _fH2, Ink, 382f, 206f, 186f, 24f, StringAlignment.Near, StringAlignment.Center, true);
            DrawText(g, "固件 " + _snap.Firmware + " · 接收器 2.4G", _fSmall, SoftInk, 382f, 234f, 186f, 18f, StringAlignment.Near, StringAlignment.Center, true);
            DrawText(g, "厂商号 " + _snap.VendorNo + " / 型号号 " + _snap.ProductNo, _fSmall, SoftInk, 382f, 256f, 186f, 18f, StringAlignment.Near, StringAlignment.Center, true);
            RectangleF onlinePill = new RectangleF(382f, 282f, 108f, 24f);
            using (GraphicsPath p = GlassUi.Round(onlinePill, 12f))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(225, 220, 252, 231)))
                g.FillPath(b, p);
            using (SolidBrush db = new SolidBrush(Green))
                g.FillEllipse(db, onlinePill.X + 10f, onlinePill.Y + 8.5f, 7f, 7f);
            DrawText(g, "在线 · 已连接", _fSmallB, Green, onlinePill.X + 22f, onlinePill.Y, 82f, onlinePill.Height, StringAlignment.Near, StringAlignment.Center, false);
            DrawWrapped(g, "低电量提醒沿用主程序的 5% 阈值：低于阈值时会在屏幕右下角弹出液态玻璃提醒。", _fTiny,
                Color.FromArgb(255, 71, 85, 105), new RectangleF(266f, 340f, 296f, 32f), StringAlignment.Near);

            // 键盘行为卡片
            RectangleF behTile = new RectangleF(596f, 184f, 356f, 196f);
            DrawGlassTile(g, behTile, 18f, 132f, 96f);
            DrawText(g, "键盘行为", _fH3, Ink, 616f, 198f, 200f, 22f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "蓝牙休眠 / 响应", _fTiny, Muted, 616f, 198f, 200f, 22f, StringAlignment.Far, StringAlignment.Center, false);

            DrawText(g, "键盘闲置休眠（分钟）", _fSmallB, SoftInk, 616f, 226f, 220f, 18f, StringAlignment.Near, StringAlignment.Center, false);
            int restCur = _kb != null ? _kb[3] : 0;
            for (int i = 0; i < RestVals.Length; i++)
            {
                RectangleF r = new RectangleF(616f + i * 54f, 248f, 48f, 26f);
                Reg("rest:" + RestVals[i], r);
                bool active = restCur == RestVals[i];
                DrawChip(g, r, RestLabels[i], active, _hoverKey == "rest:" + RestVals[i], true, 13f, true);
            }

            DrawText(g, "按键响应时间", _fSmallB, SoftInk, 616f, 286f, 220f, 18f, StringAlignment.Near, StringAlignment.Center, false);
            int respCur = _kb != null ? _kb[4] : 0;
            for (int i = 1; i <= 5; i++)
            {
                RectangleF r = new RectangleF(616f + (i - 1) * 64f, 308f, 58f, 26f);
                Reg("resp:" + i, r);
                DrawChip(g, r, i + " 档", respCur == i, _hoverKey == "resp:" + i, true, 13f, true);
            }
            DrawWrapped(g, "1 档响应最快；官方提示：延迟设定过低可能引起按键连击，遇到连击请调高。", _fTiny,
                Color.FromArgb(255, 71, 85, 105), new RectangleF(616f, 342f, 320f, 32f), StringAlignment.Near);

            // 能力卡片
            RectangleF capTile = new RectangleF(250f, 392f, 702f, 188f);
            DrawGlassTile(g, capTile, 18f, 122f, 88f);
            DrawText(g, "本机已适配的 EWEADN 能力", _fH3, Ink, 268f, 404f, 320f, 22f, StringAlignment.Near, StringAlignment.Center, false);

            string[] leftItems = new string[]
            {
                "灯效设定 · 官方 21 组灯效（含心动时刻）",
                "自定义按键 · 87 键重映射 / 媒体键 / 禁用",
                "高级键 · SOCD 双向抵消（4 种优先模式）"
            };
            string[] rightItems = new string[]
            {
                "键盘行为 · 闲置休眠时间 / 按键响应时间",
                "板载写入 · 与官方驱动同一套 0xAA 指令帧",
                "低电量提醒 · 5% 阈值弹窗（沿用主程序）"
            };
            Color[] dots = new Color[] { Accent, Color.FromArgb(255, 16, 185, 129), Color.FromArgb(255, 245, 158, 11) };
            for (int i = 0; i < 3; i++)
            {
                float yy = 438f + i * 30f;
                using (SolidBrush db = new SolidBrush(dots[i]))
                    g.FillEllipse(db, 270f, yy + 8f, 7f, 7f);
                DrawText(g, leftItems[i], _fSmall, SoftInk, 286f, yy, 310f, 24f, StringAlignment.Near, StringAlignment.Center, true);
                using (SolidBrush db = new SolidBrush(dots[i]))
                    g.FillEllipse(db, 600f, yy + 8f, 7f, 7f);
                DrawText(g, rightItems[i], _fSmall, SoftInk, 616f, yy, 322f, 24f, StringAlignment.Near, StringAlignment.Center, true);
            }
            using (Pen lp = new Pen(Color.FromArgb(90, 255, 255, 255), 1f))
                g.DrawLine(lp, 268f, 534f, 934f, 534f);
            DrawText(g, "协议通道 FF60:0061 · Report ID 0 · 32 字节包（24 字节分片）· 帧头 0xAA / 应答 0x55 · 同品牌 87 系列 2.4G 接收器可复用", _fTiny,
                Muted, 268f, 542f, 668f, 22f, StringAlignment.Near, StringAlignment.Center, true);
        }

        // ───────────────────────── 灯效页 ─────────────────────────

        private void DrawLighting(Graphics g)
        {
            EweadnEffectDef def = CurrentEffect;
            DrawText(g, "灯效设定", _fH2, Ink, 250f, 146f, 150f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "选择效果并调整参数，保存后写入键盘并立即生效", _fSmall, Muted, 420f, 148f, 532f, 20f, StringAlignment.Far, StringAlignment.Center, true);

            for (int i = 0; i < _effects.Count; i++)
            {
                EweadnEffectDef e = _effects[i];
                int col = i % 3, row = i / 3;
                RectangleF r = new RectangleF(250f + col * 118f, 184f + row * 36f, 112f, 30f);
                Reg("fx:" + e.Id, r);
                DrawChip(g, r, e.Name, _light.Mode == e.Id, _hoverKey == "fx:" + e.Id, true, 13f, false);
            }

            // 颜色与当前选择摘要
            bool hasColor = def != null && def.HasColor;
            DrawText(g, "主色", _fSmallB, hasColor ? SoftInk : Color.FromArgb(140, Muted), 250f, 444f, 36f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            int pi = PaletteIndex(_light.R, _light.G, _light.B);
            for (int i = 0; i < Palette.Length; i++)
            {
                RectangleF r = new RectangleF(290f + i * 34f, 448f, 24f, 24f);
                if (hasColor) Reg("c:" + i, r);
                bool sel = hasColor && !_light.Colorful && pi == i;
                DrawSwatch(g, r, Palette[i], sel, hasColor && _hoverKey == "c:" + i, hasColor);
            }
            if (def != null && def.IsGear)
            {
                DrawText(g, "背景色", _fSmallB, SoftInk, 250f, 482f, 56f, 24f, StringAlignment.Near, StringAlignment.Center, false);
                int psi = PaletteIndex(_light.SubR, _light.SubG, _light.SubB);
                for (int i = 0; i < Palette.Length; i++)
                {
                    RectangleF r = new RectangleF(304f + i * 34f, 486f, 24f, 24f);
                    Reg("cc:" + i, r);
                    DrawSwatch(g, r, Palette[i], psi == i, _hoverKey == "cc:" + i, true);
                }
            }
            else if (!hasColor)
            {
                DrawText(g, "该效果为多彩 / 光谱类，不支持单独设色", _fSmall, Color.FromArgb(200, Muted), 250f, 484f, 340f, 22f, StringAlignment.Near, StringAlignment.Center, true);
            }

            // 当前选择摘要卡片
            RectangleF sum = new RectangleF(250f, 524f, 346f, 56f);
            DrawGlassTile(g, sum, 14f, 118f, 84f);
            string curName = def != null ? def.Name : ("未知灯效 0x" + _light.Mode.ToString("X2"));
            DrawText(g, curName, _fH3, Ink, 266f, 530f, 150f, 22f, StringAlignment.Near, StringAlignment.Center, true);
            string dirText = "";
            if (def != null && def.HasDirection) dirText = " · " + (def.FromUpper ? (_light.Direction == 0 ? "上→下" : "下→上") : (_light.Direction == 0 ? "左→右" : "右→左"));
            string subText = "亮度 " + _light.Brightness + " 档 · 速度 " + _light.Speed + " 档" + dirText + " · " + (_light.Colorful ? "多彩" : "单色");
            DrawText(g, subText, _fTiny, Muted, 266f, 552f, 316f, 20f, StringAlignment.Near, StringAlignment.Center, true);

            // 右侧参数面板
            RectangleF rp = new RectangleF(624f, 184f, 328f, 396f);
            DrawGlassTile(g, rp, 18f, 128f, 94f);

            DrawText(g, "亮度", _fSmallB, SoftInk, 642f, 198f, 120f, 20f, StringAlignment.Near, StringAlignment.Center, false);
            for (int i = 1; i <= 5; i++)
            {
                RectangleF r = new RectangleF(642f + (i - 1) * 56f, 222f, 48f, 30f);
                Reg("b:" + i, r);
                DrawChip(g, r, i.ToString(), _light.Brightness == i, _hoverKey == "b:" + i, true, 13f);
            }

            bool speedOn = def == null || def.HasSpeed;
            DrawText(g, "速度", _fSmallB, speedOn ? SoftInk : Color.FromArgb(140, Muted), 642f, 266f, 120f, 20f, StringAlignment.Near, StringAlignment.Center, false);
            for (int i = 1; i <= 5; i++)
            {
                RectangleF r = new RectangleF(642f + (i - 1) * 56f, 290f, 48f, 30f);
                if (speedOn) Reg("sp:" + i, r);
                DrawChip(g, r, i.ToString(), speedOn && _light.Speed == i, speedOn && _hoverKey == "sp:" + i, speedOn, 13f);
            }

            bool dirOn = def != null && def.HasDirection;
            DrawText(g, "方向", _fSmallB, dirOn ? SoftInk : Color.FromArgb(140, Muted), 642f, 334f, 120f, 20f, StringAlignment.Near, StringAlignment.Center, false);
            if (dirOn)
            {
                string l0 = def.FromUpper ? "上 → 下" : "左 → 右";
                string l1 = def.FromUpper ? "下 → 上" : "右 → 左";
                RectangleF r0 = new RectangleF(642f, 358f, 132f, 30f);
                RectangleF r1 = new RectangleF(784f, 358f, 132f, 30f);
                Reg("dir:0", r0); Reg("dir:1", r1);
                DrawChip(g, r0, l0, _light.Direction == 0, _hoverKey == "dir:0", true, 13f);
                DrawChip(g, r1, l1, _light.Direction == 1, _hoverKey == "dir:1", true, 13f);
            }
            else
            {
                DrawText(g, "该效果没有方向设置", _fSmall, Color.FromArgb(190, Muted), 642f, 358f, 280f, 30f, StringAlignment.Near, StringAlignment.Center, true);
            }

            using (Pen sep = new Pen(Color.FromArgb(100, 255, 255, 255), 1f))
                g.DrawLine(sep, 642f, 402f, 934f, 402f);

            bool cfOn = hasColor;
            DrawText(g, "多彩模式", _fSmallB, cfOn ? SoftInk : Color.FromArgb(140, Muted), 642f, 416f, 150f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            RectangleF sw = new RectangleF(858f, 417f, 46f, 24f);
            if (cfOn) Reg("colorful", new RectangleF(642f, 412f, 292f, 34f));
            DrawSwitch(g, sw, _light.Colorful && cfOn, _hoverKey == "colorful", cfOn);
            DrawWrapped(g, cfOn ? "开启后由键盘自动循环配色；关闭后使用主色。" : "当前灯效由键盘内置配色方案驱动，多彩开关不可用。",
                _fTiny, Color.FromArgb(255, 71, 85, 105), new RectangleF(642f, 446f, 280f, 32f), StringAlignment.Near);

            if (def != null && def.IsGear)
            {
                DrawText(g, "心动模式", _fSmallB, SoftInk, 642f, 486f, 150f, 20f, StringAlignment.Near, StringAlignment.Center, false);
                for (int i = 0; i < GearNames.Length; i++)
                {
                    int col = i % 2, row = i / 2;
                    RectangleF r = new RectangleF(642f + col * 148f, 508f + row * 32f, 140f, 26f);
                    Reg("gear:" + i, r);
                    DrawChip(g, r, GearNames[i], _light.GearMode == i, _hoverKey == "gear:" + i, true, 12f, true);
                }
            }
            else
            {
                DrawWrapped(g, "提示：点击右下角「保存到键盘」后写入板载；切换灯效不会影响按键映射与 SOCD 配置。", _fTiny,
                    Color.FromArgb(255, 71, 85, 105), new RectangleF(642f, 492f, 292f, 46f), StringAlignment.Near);
            }
        }

        private void DrawSwatch(Graphics g, RectangleF r, Color c, bool selected, bool hover, bool enabled)
        {
            int a = enabled ? 255 : 80;
            if (hover) a = 255;
            RectangleF cr = new RectangleF(r.X + 1.5f, r.Y + 1.5f, r.Width - 3f, r.Height - 3f);
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(a, c)))
                g.FillEllipse(sb, cr);
            using (Pen hp = new Pen(Color.FromArgb(enabled ? 150 : 50, 255, 255, 255), 1.4f))
                g.DrawArc(hp, cr.X + 2f, cr.Y + 1.4f, cr.Width - 4f, cr.Height - 4f, 200f, 110f);
            int ba = selected ? 255 : (hover ? 200 : 110);
            Color bc = selected ? Accent : Color.White;
            using (Pen bp = new Pen(Color.FromArgb(ba, bc), selected ? 2.4f : 1f))
                g.DrawEllipse(bp, selected ? new RectangleF(r.X, r.Y, r.Width, r.Height) : new RectangleF(r.X + 1f, r.Y + 1f, r.Width - 2f, r.Height - 2f));
        }

        // ───────────────────────── 键盘绘制 ─────────────────────────

        private void DrawKeyboard(Graphics g, float kx, float ky, float unit, float kh, float gap, bool small, bool advMode)
        {
            List<EweadnKeyDef> keys = EweadnLayout.Keys;
            int boundVal = _advBound;
            int k1Val = -1, k2Val = -1;
            if (advMode)
            {
                EweadnKeyDef k1 = _advKey1 > 0 ? EweadnLayout.KeyByHid(_advKey1) : null;
                EweadnKeyDef k2 = _advKey2 > 0 ? EweadnLayout.KeyByHid(_advKey2) : null;
                if (k1 != null) k1Val = k1.Value;
                if (k2 != null) k2Val = k2.Value;
            }
            for (int i = 0; i < keys.Count; i++)
            {
                EweadnKeyDef k = keys[i];
                RectangleF r = KeyRect(k, kx, ky, unit, kh, gap);
                string hk = "k:" + k.Value;
                Reg(hk, r);
                bool hover = _hoverKey == hk;
                bool selected = false;
                if (advMode) selected = _advBound == k.Value;
                else selected = _selectedKeyValue == k.Value;

                using (GraphicsPath p = GlassUi.Round(r, small ? 5.5f : 7f))
                {
                    if (selected)
                    {
                        using (LinearGradientBrush lb = new LinearGradientBrush(r,
                            Color.FromArgb(245, Accent), Color.FromArgb(238, AccentDeep), 90f))
                            g.FillPath(lb, p);
                    }
                    else
                    {
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(hover ? 190 : 122, 255, 255, 255)))
                            g.FillPath(b, p);
                    }
                }
                Color border = Color.FromArgb(selected ? 175 : (hover ? 215 : 150), 255, 255, 255);
                float bw = 1f;
                if (advMode && !selected)
                {
                    if (k.Value == k1Val) { border = Color.FromArgb(235, 245, 158, 11); bw = 1.6f; }
                    else if (k.Value == k2Val) { border = Color.FromArgb(235, 16, 185, 129); bw = 1.6f; }
                }
                using (GraphicsPath p = GlassUi.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f), small ? 5f : 6.5f))
                using (Pen pen = new Pen(border, bw))
                    g.DrawPath(pen, p);

                Color fg = selected ? Color.White : SoftInk;
                if (!advMode && !selected)
                {
                    byte[] act = EweadnActions.GetAction(_keys, k.Value);
                    if (act[0] == 0) fg = Color.FromArgb(150, Muted);
                }
                Font capFont = _fKey;
                if (small) capFont = (k.Cap.Length >= 4 && k.W < 1.5f) ? _fKeyMini : _fKeySmall;
                else if (k.Cap.Length >= 4 && k.W < 1.5f) capFont = _fKeyCap;
                DrawText(g, k.Cap, capFont, fg, r.X + 1f, r.Y, r.Width - 2f, r.Height, StringAlignment.Center, StringAlignment.Center, true);

                if (!advMode)
                {
                    byte[] act = EweadnActions.GetAction(_keys, k.Value);
                    Color dot = Color.Empty;
                    if (act[0] == 11) dot = Amber;
                    else if (act[0] == 0) dot = Color.FromArgb(235, 239, 68, 68);
                    else if (!EweadnActions.IsDefault(_keys, k.Value)) dot = Accent;
                    if (dot != Color.Empty)
                    {
                        float dr = small ? 2.8f : 3.4f;
                        using (SolidBrush db = new SolidBrush(dot))
                            g.FillEllipse(db, r.Right - dr * 2f - (small ? 1.5f : 2.5f), r.Y + (small ? 1.5f : 2.2f), dr * 2f, dr * 2f);
                    }
                }
                else if (!selected)
                {
                    if (k.Value == k1Val)
                    {
                        using (SolidBrush db = new SolidBrush(Color.FromArgb(240, 245, 158, 11)))
                            g.FillEllipse(db, r.Right - 7f, r.Y + 2f, 4.2f, 4.2f);
                    }
                    else if (k.Value == k2Val)
                    {
                        using (SolidBrush db = new SolidBrush(Color.FromArgb(240, 16, 185, 129)))
                            g.FillEllipse(db, r.Right - 7f, r.Y + 2f, 4.2f, 4.2f);
                    }
                }
            }
        }

        // ───────────────────────── 按键页 ─────────────────────────

        private void DrawKeys(Graphics g)
        {
            DrawText(g, "自定义按键", _fH2, Ink, 250f, 146f, 160f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "点击键盘上的按键查看或修改映射 · 蓝点=已修改  橙点=高级键  红点=已禁用", _fSmall, Muted, 390f, 148f, 562f, 20f, StringAlignment.Far, StringAlignment.Center, true);

            DrawKeyboard(g, 261.5f, 172f, 37.2f, 29f, 4.0f, false, false);

            RectangleF card = new RectangleF(250f, 380f, 702f, 204f);
            DrawGlassTile(g, card, 18f, 124f, 90f);

            if (_selectedKeyValue < 0)
            {
                DrawText(g, "点击上方键盘上的任意按键，查看并修改它的功能", _fH3, Color.FromArgb(255, 30, 41, 59), 250f, 448f, 702f, 30f, StringAlignment.Center, StringAlignment.Center, false);
                DrawText(g, "支持重映射为基础键 / 媒体键、禁用按键或还原默认；Fn 键由固件固定不可改。", _fSmall, Color.FromArgb(255, 71, 85, 105), 250f, 482f, 702f, 22f, StringAlignment.Center, StringAlignment.Center, true);
                return;
            }

            EweadnKeyDef kd = EweadnLayout.KeyByValue(_selectedKeyValue);
            byte[] act = EweadnActions.GetAction(_keys, _selectedKeyValue);
            bool isDefault = EweadnActions.Same(act, EweadnActions.DefaultAction(_selectedKeyValue));
            bool isAdv = act[0] == 11 || act[0] == 6 || act[0] == 7 || act[0] == 8 || act[0] == 9 || act[0] == 10 || act[0] == 13;
            bool isDisabled = act[0] == 0;

            DrawText(g, "已选按键", _fTiny, Color.FromArgb(255, 71, 85, 105), 270f, 394f, 160f, 16f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, kd != null ? kd.Full : ("键位 #" + _selectedKeyValue), _fH2, Ink, 270f, 412f, 250f, 28f, StringAlignment.Near, StringAlignment.Center, true);

            string badge; Color badgeFg, badgeBg;
            if (isAdv) { badge = "高级键"; badgeFg = Color.FromArgb(255, 180, 83, 9); badgeBg = Color.FromArgb(230, 254, 243, 199); }
            else if (isDisabled) { badge = "已禁用"; badgeFg = Color.FromArgb(255, 185, 28, 28); badgeBg = Color.FromArgb(230, 254, 226, 226); }
            else if (!isDefault) { badge = "已修改"; badgeFg = AccentDeep; badgeBg = Color.FromArgb(230, GlassUi.Current.Soft); }
            else { badge = "默认"; badgeFg = Color.FromArgb(255, 30, 41, 59); badgeBg = Color.FromArgb(220, 226, 232, 240); }
            float badgeW = 64f;
            RectangleF bp = new RectangleF(270f + Math.Min(250f, Measure(g, kd != null ? kd.Full : "键位 #" + _selectedKeyValue, _fH2) + 10f), 405f, badgeW, 22f);
            if (bp.X < 396f) bp.X = 396f;
            using (GraphicsPath p = GlassUi.Round(bp, 11f))
            using (SolidBrush b = new SolidBrush(badgeBg))
                g.FillPath(b, p);
            DrawText(g, badge, _fSmallB, badgeFg, bp.X, bp.Y, bp.Width, bp.Height, StringAlignment.Center, StringAlignment.Center, false);

            DrawText(g, "当前功能", _fTiny, Color.FromArgb(255, 71, 85, 105), 270f, 448f, 160f, 16f, StringAlignment.Near, StringAlignment.Center, false);
            string desc = EweadnActions.Describe(act);
            DrawWrapped(g, desc, _fVal, isDisabled ? Color.FromArgb(235, 185, 28, 28) : Ink, new RectangleF(270f, 466f, 396f, 48f), StringAlignment.Near);

            string note = "";
            if (_selectedKeyValue == 85) note = "Fn 键由键盘固件固定，不支持在此重映射。";
            else if (isAdv) note = "该键当前为高级功能，可前往「高级键」页调整 SOCD，或点击「还原默认」恢复原始按键。";
            else if (isDisabled) note = "该按键已被禁用：按下时不会向电脑发送任何按键，可在右侧重映射或还原.";
            else if (!isDefault) note = "该按键已被改写；如不确定，点击「还原默认」即可恢复原始键值。";
            else note = "这是键盘的默认功能；点击右侧「重映射为…」可改成其它按键。";
            DrawWrapped(g, note, _fTiny, Color.FromArgb(255, 71, 85, 105), new RectangleF(270f, 524f, 400f, 44f), StringAlignment.Near);

            bool canRemap = _selectedKeyValue != 85;
            RectangleF remap = new RectangleF(700f, 440f, 232f, 42f);
            if (canRemap) Reg("key_remap", remap);
            GlassUi.DrawGlassButton(g, remap, "重映射为…", _fButton, canRemap && _hoverKey == "key_remap", canRemap && _pressedKey == "key_remap", true, false, canRemap);

            RectangleF defBtn = new RectangleF(700f, 492f, 110f, 38f);
            RectangleF disBtn = new RectangleF(822f, 492f, 110f, 38f);
            bool canDef = canRemap && !isDefault;
            bool canDis = canRemap && !isDisabled;
            if (canDef) Reg("key_default", defBtn);
            if (canDis) Reg("key_disable", disBtn);
            GlassUi.DrawGlassButton(g, defBtn, "还原默认", _fButton, canDef && _hoverKey == "key_default", canDef && _pressedKey == "key_default", false, false, canDef);
            GlassUi.DrawGlassButton(g, disBtn, isDisabled ? "已禁用" : "禁用此键", _fButton, canDis && _hoverKey == "key_disable", canDis && _pressedKey == "key_disable", false, true, canDis);
        }

        private float Measure(Graphics g, string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            return g.MeasureString(text, font).Width;
        }

        private void DrawPicker(Graphics g)
        {
            RectangleF panel = new RectangleF(226f, 132f, 750f, 470f);
            Reg("pick_bg", new RectangleF(0f, 62f, W, H - 62f));
            using (GraphicsPath basePath = GlassUi.Round(panel, 22f))
            using (SolidBrush baseFill = new SolidBrush(Color.FromArgb(252, 247, 250, 255)))
                g.FillPath(baseFill, basePath);
            GlassUi.DrawGlassPanel(g, panel, 22f, 252, 246, Color.White, true, 70, 8f);
            Reg("pick_bg", panel);

            EweadnKeyDef kd = EweadnLayout.KeyByValue(_selectedKeyValue);
            string cap = kd != null ? kd.Full : ("键位 #" + _selectedKeyValue);
            DrawText(g, "为「" + cap + "」选择新按键", _fH2, Ink, 256f, 148f, 520f, 28f, StringAlignment.Near, StringAlignment.Center, true);
            DrawText(g, "选择后立即暂存，点击右下角「保存到键盘」写入", _fSmall, Muted, 500f, 150f, 360f, 22f, StringAlignment.Far, StringAlignment.Center, true);

            RectangleF back = new RectangleF(892f, 150f, 66f, 28f);
            Reg("pick_close", back);
            DrawChip(g, back, "返回", false, _hoverKey == "pick_close", true, 13f, true);

            for (int i = 0; i < PickerCats.Length; i++)
            {
                string cat = PickerCats[i];
                RectangleF r = new RectangleF(256f + i * 92f, 190f, 84f, 30f);
                Reg("pickcat:" + cat, r);
                DrawChip(g, r, cat, _pickerCategory == cat, _hoverKey == "pickcat:" + cat, true, 13f);
            }
            using (Pen sep = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                g.DrawLine(sep, 256f, 230f, 946f, 230f);

            int shown = 0;
            for (int i = 0; i < _choices.Count; i++)
            {
                EweadnKeyChoice c = _choices[i];
                if (c.Category != _pickerCategory) continue;
                int col = shown % 8, row = shown / 8;
                RectangleF r = new RectangleF(256f + col * 84f, 244f + row * 44f, 78f, 34f);
                string hk = "pick:" + i;
                Reg(hk, r);
                DrawChip(g, r, c.Label, false, _hoverKey == hk, true, 12f);
                shown++;
            }
            if (shown == 0)
                DrawText(g, "该分类暂无可用按键", _fSmall, Muted, 256f, 244f, 690f, 34f, StringAlignment.Center, StringAlignment.Center, false);

            DrawWrapped(g, "提示：重映射只改变当前按键，不会删除映射到其它键上的功能；选择「还原默认」或在此重新选择原键即可恢复。",
                _fTiny, Color.FromArgb(255, 71, 85, 105), new RectangleF(256f, 540f, 690f, 40f), StringAlignment.Near);
        }

        // ───────────────────────── 高级键页 ─────────────────────────

        private void DrawAdvanced(Graphics g)
        {
            DrawText(g, "高级键 · SOCD", _fH2, Ink, 250f, 146f, 200f, 24f, StringAlignment.Near, StringAlignment.Center, false);
            DrawText(g, "SOCD 双向抵消：同时按下两个相反方向键时，按指定模式优先判定", _fSmall, Muted, 440f, 148f, 512f, 20f, StringAlignment.Far, StringAlignment.Center, true);

            // 左侧已有配置列表
            RectangleF lp = new RectangleF(250f, 184f, 170f, 398f);
            DrawGlassTile(g, lp, 16f, 126f, 92f);
            DrawText(g, "已配置的 SOCD", _fH3, Ink, 264f, 196f, 144f, 22f, StringAlignment.Near, StringAlignment.Center, false);

            List<EweadnSocdBinding> list = EweadnActions.ScanSocd(_keys);
            int shown = Math.Min(6, list.Count);
            for (int i = 0; i < shown; i++)
            {
                EweadnSocdBinding b = list[i];
                RectangleF row = new RectangleF(262f, 224f + i * 44f, 146f, 38f);
                bool sel = _advBound == b.KeyValue;
                bool hov = _hoverKey == "adv:row:" + i;
                Reg("adv:row:" + i, row);
                GlassUi.DrawGlassPanel(g, row, 11f, sel ? 168 : (hov ? 135 : 98), sel ? 138 : (hov ? 105 : 78), sel ? Color.FromArgb(235, 240, 249, 255) : Color.White, false, 0, 0f);
                using (GraphicsPath bp = GlassUi.Round(new RectangleF(row.X + 0.6f, row.Y + 0.6f, row.Width - 1.2f, row.Height - 1.2f), 10.4f))
                using (Pen pen = new Pen(sel ? Color.FromArgb(150, Accent) : Color.FromArgb(90, 255, 255, 255), sel ? 1.4f : 1f))
                    g.DrawPath(pen, bp);
                DrawText(g, KeyName(b.KeyValue) + " 键", _fSmallB, Ink, row.X + 10f, row.Y + 4f, 126f, 16f, StringAlignment.Near, StringAlignment.Center, true);
                string sub = EweadnActions.SocdModeShortSafe(b.Mode) + " · " + EweadnLayout.NameForHid(b.Key1Hid) + " / " + EweadnLayout.NameForHid(b.Key2Hid);
                DrawText(g, sub, _fTiny, Muted, row.X + 10f, row.Y + 19f, 128f, 14f, StringAlignment.Near, StringAlignment.Center, true);
            }
            if (list.Count == 0)
            {
                DrawWrapped(g, "暂无 SOCD 配置。\n点击下方「新建 SOCD」开始设置。", _fSmall, Color.FromArgb(255, 71, 85, 105), new RectangleF(264f, 226f, 142f, 70f), StringAlignment.Near);
            }
            else if (list.Count > shown)
            {
                DrawText(g, "另有 " + (list.Count - shown) + " 项…", _fTiny, Muted, 264f, 224f + shown * 44f, 142f, 18f, StringAlignment.Near, StringAlignment.Center, false);
            }

            RectangleF newBtn = new RectangleF(262f, 528f, 146f, 38f);
            Reg("adv:new", newBtn);
            GlassUi.DrawGlassButton(g, newBtn, "＋ 新建 SOCD", _fButton, _hoverKey == "adv:new", _pressedKey == "adv:new", true, false, true);

            // 右侧编辑器
            RectangleF ep = new RectangleF(432f, 184f, 520f, 398f);
            DrawGlassTile(g, ep, 16f, 126f, 92f);

            DrawText(g, "抵消模式", _fSmallB, SoftInk, 448f, 196f, 100f, 20f, StringAlignment.Near, StringAlignment.Center, false);
            for (int i = 0; i < EweadnActions.SocdModeNames.Length; i++)
            {
                RectangleF r = new RectangleF(448f + i * 122f, 218f, 116f, 28f);
                Reg("adv:mode:" + i, r);
                DrawChip(g, r, EweadnActions.SocdModeShort[i], _advModeIdx == i, _hoverKey == "adv:mode:" + i, true, 12f, true);
            }

            string bText = _advBound >= 0 ? "触发键：" + KeyCap(_advBound) : "触发键：点击选择";
            string k1Text = _advKey1 > 0 ? "按键 1：" + EweadnLayout.NameForHid(_advKey1) : "按键 1：点击选择";
            string k2Text = _advKey2 > 0 ? "按键 2：" + EweadnLayout.NameForHid(_advKey2) : "按键 2：点击选择";
            for (int i = 0; i < 3; i++)
            {
                RectangleF r = new RectangleF(448f + i * 160f, 254f, 152f, 30f);
                Reg("adv:pick:" + i, r);
                string txt = i == 0 ? bText : (i == 1 ? k1Text : k2Text);
                bool active = _advPick == i;
                DrawChip(g, r, txt, active, _hoverKey == "adv:pick:" + i, true, 13f, true);
            }

            string step;
            if (_advPick == 0) step = "第 1 步：在下方键盘点击要绑定 SOCD 的触发键";
            else if (_advPick == 1) step = "第 2 步：在下方键盘点击第一个方向键（橙色标记）";
            else if (_advPick == 2) step = "第 3 步：在下方键盘点击第二个方向键（绿色标记）";
            else if (_advBound >= 0 && _advKey1 > 0 && _advKey2 > 0) step = "参数已齐全：点击「写入高级键」暂存，再点击右下角「保存到键盘」写入";
            else step = "点击上方三个按钮或下方键盘，依次选择触发键与两个方向键";
            DrawText(g, step, _fSmall, Accent, 448f, 290f, 490f, 20f, StringAlignment.Near, StringAlignment.Center, true);

            DrawKeyboard(g, 447f, 314f, 27.6f, 25f, 3.0f, true, true);

            RectangleF writeBtn = new RectangleF(448f, 532f, 142f, 36f);
            RectangleF clearBtn = new RectangleF(600f, 532f, 104f, 36f);
            Reg("adv:write", writeBtn);
            Reg("adv:clear", clearBtn);
            GlassUi.DrawGlassButton(g, writeBtn, "写入高级键", _fButton, _hoverKey == "adv:write", _pressedKey == "adv:write", true, false, true);
            GlassUi.DrawGlassButton(g, clearBtn, "清除该键", _fButton, _hoverKey == "adv:clear", _pressedKey == "adv:clear", false, false, _advBound >= 0);
            DrawWrapped(g, "修改仅暂存在本窗口，需在右下角保存后写入键盘。", _fTiny, Color.FromArgb(255, 71, 85, 105), new RectangleF(718f, 528f, 226f, 44f), StringAlignment.Near);
        }

        private string KeyCap(int value)
        {
            EweadnKeyDef k = EweadnLayout.KeyByValue(value);
            return k != null ? k.Full : ("键位 #" + value);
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
            if (_saving || _loading) DrawSpinner(g, 34.5f, 655.5f, 7f, Accent);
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
                GlassUi.DrawGlassButton(g, save, "保存到键盘", _fButton, _hoverKey == "save", _pressedKey == "save", true, false, canAct && HasDirty);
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