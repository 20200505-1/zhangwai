using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>品牌资料插件通用型号记录：只描述型号/硬件标识/能力声明，不发送设备控制命令。</summary>
    public sealed class BrandDeviceModel
    {
        public string Id = "";
        public string Name = "";
        public string Brand = "";
        public string Category = "";      // headset / speaker / mouse
        public string CategoryLabel = ""; // 耳机 / 音响 / 鼠标
        public string HardwareId = "";    // VID:PID / 产品型号标识
        public string SourceLabel = "";
        public string Summary = "";
        public string[] Keywords = new string[0];
        public string[] VidPids = new string[0];
        public string[] Features = new string[0];
        public string[] Specs = new string[0];

        public string FeatureSummary
        {
            get
            {
                if (Features == null || Features.Length == 0) return "仅基础连接资料";
                int n = Math.Min(Features.Length, 4);
                string s = string.Join(" · ", Features, 0, n);
                return Features.Length > n ? s + " …" : s;
            }
        }
    }

    /// <summary>一个品牌插件页面的配置。</summary>
    public sealed class BrandCatalogSpec
    {
        public string PluginId = "";
        public string WindowTitle = "";
        public string HeaderSubtitle = "";
        public string PickerTitle = "";
        public string PickerSubtitle = "";
        public string IconText = "牌";
        public string SearchHint = "搜索型号";
        public string SearchEmptyHint = "没有匹配的型号";
        public string NoMatchTip = "未在型号库中自动匹配，请从型号库中手动选择";
        public string PickerFooter = "点击型号应用到当前设备 · 滚轮/↑↓ 浏览 · Esc 返回";
        public string FeatureNote = "";
        public Color BrandColor = Color.FromArgb(255, 37, 99, 235);
        public Color BrandColor2 = Color.FromArgb(255, 14, 165, 233);
        public string[] ModelsFileOrder = new string[0];
        public List<BrandDeviceModel> Models = new List<BrandDeviceModel>();
        public Func<DeviceState, BrandDeviceModel> MatchDevice;
        public Func<DeviceState, string> ResolveVidPid;
        public Func<BrandDeviceModel, string[]> ExtraInfo;
        // 可选：品牌插件提供“驱动与信息”入口（打开官方驱动页 / 联网查找），为空时保持三卡片原始布局
        public Action<BrandDeviceModel, string, IWin32Window> OpenDriverInfo;

        public BrandDeviceModel FindById(string id)
        {
            if (string.IsNullOrEmpty(id) || Models == null) return null;
            for (int i = 0; i < Models.Count; i++)
                if (Models[i] != null && string.Equals(Models[i].Id, id, StringComparison.OrdinalIgnoreCase)) return Models[i];
            return null;
        }

        public List<BrandDeviceModel> Search(string query)
        {
            List<BrandDeviceModel> list = new List<BrandDeviceModel>();
            if (Models == null) return list;
            string q = BrandText.Normalize(query);
            if (q.Length == 0)
            {
                list.AddRange(Models);
                return list;
            }
            for (int i = 0; i < Models.Count; i++)
            {
                BrandDeviceModel m = Models[i];
                if (m == null) continue;
                if (BrandText.MatchQuery(m, q)) list.Add(m);
            }
            return list;
        }
    }

    internal static class BrandText
    {
        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsLetterOrDigit(c))
                {
                    if (c >= 'A' && c <= 'Z') c = (char)(c + 32);
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        public static bool MatchQuery(BrandDeviceModel m, string q)
        {
            if (m == null || string.IsNullOrEmpty(q)) return true;
            if (Normalize(m.Name).IndexOf(q, StringComparison.Ordinal) >= 0) return true;
            if (Normalize(m.Id).IndexOf(q, StringComparison.Ordinal) >= 0) return true;
            if (Normalize(m.HardwareId).IndexOf(q, StringComparison.Ordinal) >= 0) return true;
            if (Normalize(m.CategoryLabel).IndexOf(q, StringComparison.Ordinal) >= 0) return true;
            if (Normalize(m.Summary).IndexOf(q, StringComparison.Ordinal) >= 0) return true;
            for (int i = 0; i < m.Keywords.Length; i++)
                if (Normalize(m.Keywords[i]).IndexOf(q, StringComparison.Ordinal) >= 0) return true;
            for (int i = 0; i < m.Features.Length; i++)
                if (Normalize(m.Features[i]).IndexOf(q, StringComparison.Ordinal) >= 0) return true;
            for (int i = 0; i < m.Specs.Length; i++)
                if (Normalize(m.Specs[i]).IndexOf(q, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        public static string ParseVidPid(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.ToUpperInvariant().Replace("VID_", "").Replace("PID_", "").Replace("USB\\", "");
            // 支持 35BB:A100、35BB&A100、35BB-A100、35BB/A100 等写法
            StringBuilder hex = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if ((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F')) hex.Append(c);
                else if (hex.Length >= 4) break;
            }
            string h = hex.ToString();
            if (h.Length >= 8) return h.Substring(0, 4) + ":" + h.Substring(4, 4);
            return "";
        }

        public static string VidPidOf(DeviceState d)
        {
            if (d == null) return "";
            string vp = ParseVidPid(d.VidPid);
            if (vp.Length > 0) return vp;
            vp = ParseVidPid(d.Key);
            return vp;
        }

        public static string Hex4(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "0000";
            string s = raw.ToUpperInvariant().Replace("0X", "").Trim();
            while (s.Length < 4) s = "0" + s;
            if (s.Length > 4) s = s.Substring(0, 4);
            return s;
        }
    }

    /// <summary>每个品牌各自持久化在 data\&lt;pluginId&gt;-overrides.json。</summary>
    internal static class BrandOverrideStore
    {
        private static readonly object _sync = new object();

        private static string FilePath(string pluginId)
        {
            return Path.Combine(AppPaths.DataDir, pluginId + "-overrides.json");
        }

        public static string Get(string pluginId, string deviceKey)
        {
            if (string.IsNullOrEmpty(deviceKey)) return null;
            lock (_sync)
            {
                try
                {
                    string path = FilePath(pluginId);
                    if (!File.Exists(path)) return null;
                    string txt = File.ReadAllText(path, Encoding.UTF8);
                    if (string.IsNullOrEmpty(txt)) return null;
                    JavaScriptSerializer js = new JavaScriptSerializer();
                    Dictionary<string, string> d = js.Deserialize<Dictionary<string, string>>(txt);
                    string v;
                    if (d != null && d.TryGetValue(deviceKey, out v)) return v;
                }
                catch { }
                return null;
            }
        }

        public static void Set(string pluginId, string deviceKey, string modelId)
        {
            if (string.IsNullOrEmpty(deviceKey) || string.IsNullOrEmpty(modelId)) return;
            lock (_sync)
            {
                try
                {
                    string path = FilePath(pluginId);
                    Dictionary<string, string> map = Load(path);
                    map[deviceKey] = modelId;
                    Save(path, map);
                }
                catch { }
            }
        }

        public static void Remove(string pluginId, string deviceKey)
        {
            if (string.IsNullOrEmpty(deviceKey)) return;
            lock (_sync)
            {
                try
                {
                    string path = FilePath(pluginId);
                    Dictionary<string, string> map = Load(path);
                    if (map.Remove(deviceKey)) Save(path, map);
                }
                catch { }
            }
        }

        private static Dictionary<string, string> Load(string path)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(path)) return map;
                string txt = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrEmpty(txt)) return map;
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, string> d = js.Deserialize<Dictionary<string, string>>(txt);
                if (d == null) return map;
                foreach (KeyValuePair<string, string> kv in d) map[kv.Key] = kv.Value;
            }
            catch { }
            return map;
        }

        private static void Save(string path, Dictionary<string, string> map)
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            JavaScriptSerializer js = new JavaScriptSerializer();
            string txt = js.Serialize(map);
            File.WriteAllText(path, txt, new UTF8Encoding(false));
        }
    }

    /// <summary>
    /// 品牌型号资料页通用窗体（液态玻璃风格）：型号识别/手动选择、当前连接状态、
    /// 能力声明/规格/来源说明；只读取掌外 DeviceState，不连接设备、不发送控制命令。
    /// </summary>
    public sealed class BrandCatalogForm : Form
    {
        private const float W = 660f;
        private const float H = 860f;
        private const int VisibleRows = 13;
        private const float RowH = 46f;
        private const float RowsTop = 170f;
        private const float ListW = 612f;
        private const float ListX = 24f;
        private static readonly Color SearchBack = Color.FromArgb(248, 251, 255);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
        private const int EM_SETCUEBANNER = 0x1501;

        private readonly BrandCatalogSpec _spec;
        private readonly AppState _state;
        private readonly DeviceState _deviceSeed;
        private DeviceState _live;
        private readonly string _snapshotKey;
        private readonly string _overrideKey;
        private readonly string _deviceName;
        private readonly Action<string> _log;

        private BrandDeviceModel _model;
        private bool _manual;
        private string _mode = "device";
        private List<BrandDeviceModel> _results = new List<BrandDeviceModel>();
        private int _scroll;
        private readonly TextBox _searchBox;
        private string _searchText = "";

        private string _status = "";
        private string _statusKind = "info";
        private string _hoverKey = "";
        private string _pressedKey = "";
        private bool _draggingWindow;
        private Point _dragOffset;
        private readonly Dictionary<string, RectangleF> _hits = new Dictionary<string, RectangleF>(StringComparer.Ordinal);
        private readonly Dictionary<string, BrandDeviceModel> _rowTargets = new Dictionary<string, BrandDeviceModel>(StringComparer.Ordinal);

        private float _animClock;
        private readonly DateTime _swStart = DateTime.UtcNow;
        private readonly Timer _animTimer;
        private DateTime _lastLivePollUtc = DateTime.MinValue;
        private Bitmap _wall;

        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 14.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fH2 = new Font("Microsoft YaHei UI", 11.2f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fH3 = new Font("Microsoft YaHei UI", 9.9f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fModel = new Font("Microsoft YaHei UI", 14.0f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBody = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmallB = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBig = new Font("Segoe UI", 22f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fMoney = new Font("Segoe UI", 15.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold, GraphicsUnit.Point);

        private RectangleF CloseRect { get { return new RectangleF(W - 58f, 18f, 38f, 38f); } }
        private RectangleF SearchRect { get { return new RectangleF(40f, 94f, 580f, 38f); } }
        private RectangleF ListCard { get { return new RectangleF(ListX, 158f, ListW, 642f); } }

        public BrandCatalogForm(BrandCatalogSpec spec, AppState state, DeviceState device, Action<string> log)
        {
            _spec = spec;
            _state = state;
            _deviceSeed = device;
            _live = device;
            _log = log;
            _deviceName = (device != null && !string.IsNullOrEmpty(device.Name)) ? device.Name.Trim() : "未命名设备";
            _snapshotKey = device != null && !string.IsNullOrEmpty(device.Key) ? device.Key : "";
            string baseKey = _snapshotKey.Length > 0 ? _snapshotKey : ("name:" + BrandText.Normalize(_deviceName));
            _overrideKey = _spec.PluginId + ":" + baseKey;

            string overrideId = BrandOverrideStore.Get(_spec.PluginId, _overrideKey);
            if (!string.IsNullOrEmpty(overrideId))
            {
                BrandDeviceModel picked = _spec.FindById(overrideId);
                if (picked != null) { _model = picked; _manual = true; }
            }
            if (_model == null && _spec.MatchDevice != null)
            {
                try { _model = _spec.MatchDevice(device); } catch { }
            }
            _status = _model != null
                ? (_manual ? "已手动指定型号：" + _model.Name : "已匹配型号：" + _model.Name)
                : _spec.NoMatchTip;
            _statusKind = _model != null ? "ok" : "info";

            Text = _spec.WindowTitle;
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

            _searchBox = new TextBox();
            _searchBox.BorderStyle = BorderStyle.None;
            _searchBox.Font = new Font("Microsoft YaHei UI", 10.2f, FontStyle.Regular);
            _searchBox.BackColor = SearchBack;
            _searchBox.ForeColor = Color.FromArgb(15, 23, 42);
            _searchBox.Visible = false;
            _searchBox.TextChanged += delegate
            {
                _searchText = _searchBox.Text ?? "";
                _scroll = 0;
                RebuildResults();
                Invalidate();
            };
            _searchBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                {
                    e.Handled = true; e.SuppressKeyPress = true;
                    LeavePicker();
                }
                else if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true; e.SuppressKeyPress = true;
                    if (_results != null && _results.Count > 0) ApplyPick(_results[0]);
                }
                else if (e.KeyCode == Keys.Down)
                {
                    e.Handled = true; e.SuppressKeyPress = true;
                    ScrollList(-1);
                }
                else if (e.KeyCode == Keys.Up)
                {
                    e.Handled = true; e.SuppressKeyPress = true;
                    ScrollList(1);
                }
            };
            _searchBox.MouseWheel += delegate(object s, MouseEventArgs e) { ScrollList(e.Delta); };
            Controls.Add(_searchBox);

            _animTimer = new Timer();
            _animTimer.Interval = 60;
            _animTimer.Tick += delegate { OnAnimTick(); };
            _animTimer.Start();
        }

        private static Color Ink { get { return GlassUi.Ink; } }
        private static Color Muted { get { return Color.FromArgb(255, 71, 85, 105); } }
        private static Color SoftInk { get { return Color.FromArgb(255, 30, 41, 59); } }
        private static Color Accent { get { return GlassUi.Current.Primary; } }
        private static Color AccentDeep { get { return GlassUi.Current.PrimaryDeep; } }
        private static Color Green { get { return Color.FromArgb(255, 22, 128, 96); } }
        private static Color Amber { get { return Color.FromArgb(255, 180, 83, 9); } }

        private Color CategoryColor(string category)
        {
            string c = (category ?? "").ToLowerInvariant();
            if (c == "mouse") return Color.FromArgb(255, 147, 51, 234);
            if (c == "speaker") return Color.FromArgb(255, 217, 119, 6);
            if (c == "headset") return _spec.BrandColor;
            return AccentDeep;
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

        protected override void OnResize(EventArgs e) { base.OnResize(e); ApplyRoundedRegion(); }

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

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Activate(); BringToFront(); } catch { }
            LayoutChildControls();
            RefreshLive(true);
            Invalidate();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            try { if (_wall != null) { _wall.Dispose(); _wall = null; } } catch { }
            try { _searchBox.Font.Dispose(); } catch { }
            _fTitle.Dispose(); _fSub.Dispose(); _fH2.Dispose(); _fH3.Dispose(); _fModel.Dispose();
            _fBody.Dispose(); _fSmall.Dispose(); _fSmallB.Dispose(); _fBig.Dispose(); _fMoney.Dispose(); _fButton.Dispose();
            base.OnFormClosed(e);
        }

        private void OnAnimTick()
        {
            _animClock = (float)(DateTime.UtcNow - _swStart).TotalSeconds;
            if ((DateTime.UtcNow - _lastLivePollUtc).TotalMilliseconds >= 1000)
                RefreshLive(false);
            Invalidate();
        }

        private void RefreshLive(bool force)
        {
            _lastLivePollUtc = DateTime.UtcNow;
            if (_state == null || string.IsNullOrEmpty(_snapshotKey)) return;
            try
            {
                DeviceState n = _state.SnapshotOne(_snapshotKey);
                if (n == null) return;
                bool changed = force || _live == null || _live.Connected != n.Connected || _live.HasPercent != n.HasPercent
                    || _live.Percent != n.Percent || _live.Charging != n.Charging || _live.HasParts != n.HasParts
                    || _live.LeftPercent != n.LeftPercent || _live.RightPercent != n.RightPercent || _live.CasePercent != n.CasePercent
                    || _live.LeftCharging != n.LeftCharging || _live.RightCharging != n.RightCharging || _live.CaseCharging != n.CaseCharging
                    || !string.Equals(_live.Via ?? "", n.Via ?? "", StringComparison.Ordinal)
                    || !string.Equals(_live.Source ?? "", n.Source ?? "", StringComparison.Ordinal);
                _live = n;
                if (changed) Invalidate();
            }
            catch { }
        }

        private void Log(string line)
        {
            try { if (_log != null) _log(line); } catch { }
        }

        private void RebuildResults()
        {
            try { _results = _spec.Search(_searchText); }
            catch { _results = new List<BrandDeviceModel>(); }
            int max = Math.Max(0, _results.Count - VisibleRows);
            if (_scroll > max) _scroll = max;
            if (_scroll < 0) _scroll = 0;
        }

        private void EnsureSearchCue()
        {
            try
            {
                if (_searchBox != null && _searchBox.IsHandleCreated)
                    SendMessage(_searchBox.Handle, EM_SETCUEBANNER, (IntPtr)1, _spec.SearchHint);
            }
            catch { }
        }

        private void EnterPicker()
        {
            _mode = "picker";
            _scroll = 0;
            _searchText = "";
            _searchBox.Text = "";
            _searchBox.ForeColor = Color.FromArgb(15, 23, 42);
            LayoutChildControls();
            _searchBox.Visible = true;
            EnsureSearchCue();
            RebuildResults();
            try { _searchBox.Focus(); } catch { }
            _searchBox.BringToFront();
            _status = _spec.PickerFooter;
            _statusKind = "info";
            Invalidate();
        }

        private void LeavePicker()
        {
            _mode = "device";
            _searchBox.Visible = false;
            _searchText = "";
            _results = new List<BrandDeviceModel>();
            _scroll = 0;
            _status = _model != null
                ? (_manual ? "已手动指定型号：" + _model.Name : "已匹配型号：" + _model.Name)
                : _spec.NoMatchTip;
            _statusKind = _model != null ? "ok" : "info";
            try { Focus(); } catch { }
            Invalidate();
        }

        private void ApplyPick(BrandDeviceModel m)
        {
            if (m == null) return;
            _model = m;
            _manual = true;
            BrandOverrideStore.Set(_spec.PluginId, _overrideKey, m.Id);
            _status = "已手动指定型号：" + m.Name + "（已保存）";
            _statusKind = "ok";
            Log(_spec.PluginId + ": " + _deviceName + " 手动指定型号 " + m.Name);
            _searchBox.Visible = false;
            _mode = "device";
            _searchText = "";
            _results = new List<BrandDeviceModel>();
            try { Focus(); } catch { }
            Invalidate();
        }

        private void ClearOverride()
        {
            _manual = false;
            BrandOverrideStore.Remove(_spec.PluginId, _overrideKey);
            DeviceState cur = _live ?? _deviceSeed;
            string name = (cur != null && !string.IsNullOrEmpty(cur.Name)) ? cur.Name : _deviceName;
            _model = _spec.MatchDevice != null ? _spec.MatchDevice(cur) : null;
            if (_model != null)
            {
                _status = "已恢复自动识别：" + _model.Name;
                _statusKind = "ok";
            }
            else
            {
                _status = "已清除手动型号，当前设备名仍未匹配到型号库";
                _statusKind = "info";
            }
            Log(_spec.PluginId + ": " + name + " 清除手动型号");
            Invalidate();
        }

        private void ScrollList(int delta)
        {
            if (_mode != "picker" || _results == null || _results.Count <= VisibleRows) return;
            int step = delta > 0 ? 3 : -3;
            if (delta == -1) step = 1;
            else if (delta == 1) step = -1;
            int max = Math.Max(0, _results.Count - VisibleRows);
            _scroll = Math.Max(0, Math.Min(max, _scroll + step));
            Invalidate();
        }

        private RectangleF SearchBoxChildBounds()
        {
            return new RectangleF(SearchRect.X + 32f, SearchRect.Y + 9f, SearchRect.Width - 44f, 24f);
        }

        private void LayoutChildControls()
        {
            if (_searchBox == null) return;
            RectangleF r = SearchBoxChildBounds();
            _searchBox.SetBounds((int)Math.Round(r.X), (int)Math.Round(r.Y), (int)Math.Round(r.Width), (int)Math.Round(r.Height));
            if (_mode == "picker") _searchBox.BringToFront();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_mode == "picker") ScrollList(e.Delta);
        }

        private string HitAt(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            if (CloseRect.Contains(pt)) return "close";
            foreach (KeyValuePair<string, RectangleF> kv in _hits)
            {
                if (kv.Value.Contains(pt)) return kv.Key;
            }
            return "";
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            string k = HitAt(e.Location);
            if (k == "" && e.Y <= 74)
            {
                _draggingWindow = true;
                Point sp = Cursor.Position;
                _dragOffset = new Point(sp.X - Location.X, sp.Y - Location.Y);
                Capture = true;
                return;
            }
            if (k != "")
            {
                _pressedKey = k;
                Invalidate();
            }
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
            string k = HitAt(e.Location);
            if (k != _hoverKey) { _hoverKey = k; Invalidate(); }
            Cursor = k.Length > 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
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
            HandleHit(pressed);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverKey.Length > 0) { _hoverKey = ""; Invalidate(); }
        }

        private void HandleHit(string key)
        {
            if (key == "close") { Close(); return; }
            if (key == "pick") { EnterPicker(); return; }
            if (key == "auto") { ClearOverride(); return; }
            if (key == "driver")
            {
                if (_spec.OpenDriverInfo != null)
                {
                    try { _spec.OpenDriverInfo(_model, _deviceName, this); } catch { }
                }
                return;
            }
            if (key != null && key.StartsWith("row:", StringComparison.Ordinal))
            {
                BrandDeviceModel m;
                if (_rowTargets.TryGetValue(key, out m)) ApplyPick(m);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                if (_mode == "picker") LeavePicker();
                else Close();
            }
        }

        // ───────────────────────── 绘制 ─────────────────────────

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            _hits.Clear();
            _rowTargets.Clear();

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
            if (_mode == "picker") DrawPicker(g);
            else DrawDevice(g);
            GlassUi.DrawStatusFooter(g, W, H, _status, _statusKind, _fSmall);
        }

        private void DrawHeader(Graphics g)
        {
            RectangleF iconRect = new RectangleF(24f, 18f, 46f, 46f);
            using (GraphicsPath ip = GlassUi.Round(iconRect, 15f))
            using (LinearGradientBrush ib = new LinearGradientBrush(iconRect, _spec.BrandColor, _spec.BrandColor2, 60f))
                g.FillPath(ib, ip);
            using (SolidBrush glyph = new SolidBrush(Color.White))
            {
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(_mode == "picker" ? "库" : _spec.IconText, _fH2, glyph, iconRect, sf);
                }
            }

            string title = _mode == "picker"
                ? _spec.PickerTitle
                : ((_model != null ? _model.Name : _deviceName) + " · 设备资料");
            DrawEllipsis(g, title, _fTitle, Ink, new RectangleF(82f, 14f, W - 158f, 28f), StringAlignment.Near);

            string sub = _mode == "picker" ? _spec.PickerSubtitle : _spec.HeaderSubtitle;
            DrawEllipsis(g, sub, _fSub, Muted, new RectangleF(83f, 44f, W - 160f, 20f), StringAlignment.Near);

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

        private void DrawDevice(Graphics g)
        {
            DrawModelCard(g, new RectangleF(24f, 84f, 612f, 210f));
            DrawLiveCard(g, new RectangleF(24f, 306f, 612f, 148f));
            DrawFeaturesCard(g, new RectangleF(24f, 466f, 612f, 342f));
        }

        private void DrawCardHeader(Graphics g, RectangleF card, string title, string right, Color? rightColor)
        {
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString(title, _fH2, tb, new PointF(card.X + 18f, card.Y + 11f));
            if (!string.IsNullOrEmpty(right))
            {
                Color c = rightColor.HasValue ? rightColor.Value : Color.FromArgb(228, 71, 85, 105);
                DrawEllipsis(g, right, _fSmall, c, new RectangleF(card.X + 180f, card.Y + 13f, card.Width - 198f, 22f), StringAlignment.Far);
            }
        }

        private void DrawModelCard(Graphics g, RectangleF card)
        {
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            string right = _manual ? "手动指定" : (_model != null ? "自动识别" : "未匹配型号");
            Color rc = _model == null ? Amber : (_manual ? Amber : Green);
            DrawCardHeader(g, card, "型号与硬件资料", right, rc);

            if (_model != null)
            {
                DrawEllipsis(g, _model.Name, _fModel, SoftInk, new RectangleF(card.X + 18f, card.Y + 34f, card.Width - 36f, 28f), StringAlignment.Near);

                float chipX = card.X + 18f;
                float chipY = card.Y + 68f;
                string label = string.IsNullOrEmpty(_model.Brand) ? _model.CategoryLabel : (_model.Brand + " · " + _model.CategoryLabel);
                Color cc = CategoryColor(_model.Category);
                SizeF bs = g.MeasureString(label, _fSmallB);
                RectangleF brandChip = new RectangleF(chipX, chipY, Math.Min(card.Width - 36f, Math.Max(56f, bs.Width + 18f)), 22f);
                DrawChip(g, brandChip, label, cc, Color.FromArgb(34, cc), Color.FromArgb(90, cc));
                if (!string.IsNullOrEmpty(_model.HardwareId))
                {
                    DrawEllipsis(g, _model.HardwareId, _fSmall, SoftInk, new RectangleF(brandChip.Right + 8f, chipY + 1f, card.Right - brandChip.Right - 26f, 20f), StringAlignment.Near);
                }

                string sourceLine = "资料：" + _model.SourceLabel + " · 声明 " + (_model.Features != null ? _model.Features.Length : 0) + " 项能力";
                DrawEllipsis(g, sourceLine, _fSmall, Muted, new RectangleF(card.X + 18f, card.Y + 96f, card.Width - 36f, 20f), StringAlignment.Near);
                if (!string.IsNullOrEmpty(_model.Summary))
                {
                    DrawEllipsis(g, _model.Summary, _fSmall, Muted, new RectangleF(card.X + 18f, card.Y + 118f, card.Width - 36f, 20f), StringAlignment.Near);
                }
            }
            else
            {
                using (SolidBrush b = new SolidBrush(SoftInk))
                {
                    g.DrawString("未在 " + _spec.Models.Count + " 款型号库中自动匹配到该设备", _fBody, b, new PointF(card.X + 18f, card.Y + 42f));
                    g.DrawString("可能是系统只上报了简称或被改过名；点击下方按钮手动指定型号，", _fSmall, b, new PointF(card.X + 18f, card.Y + 67f));
                    g.DrawString("插件只展示你选定型号的官方资料，不会猜测或伪造控制结果。", _fSmall, b, new PointF(card.X + 18f, card.Y + 87f));
                }
            }

            RectangleF pick = new RectangleF(card.X + 18f, card.Y + 164f, 174f, 30f);
            string pickText = _model == null ? "从型号库选择型号" : "更换 / 选择型号";
            GlassUi.DrawGlassButton(g, pick, pickText, _fButton, _hoverKey == "pick", _pressedKey == "pick", true, false, true);
            _hits["pick"] = pick;

            if (_manual)
            {
                RectangleF auto = new RectangleF(pick.Right + 10f, pick.Y, 136f, 30f);
                GlassUi.DrawGlassButton(g, auto, "恢复自动识别", _fButton, _hoverKey == "auto", _pressedKey == "auto", false, false, true);
                _hits["auto"] = auto;
            }

            if (_spec.OpenDriverInfo != null)
            {
                float dw = 150f;
                RectangleF drv = new RectangleF(card.Right - 18f - dw, pick.Y, dw, 30f);
                string drvText = _model == null ? "联网查找驱动与信息" : "驱动与信息";
                GlassUi.DrawGlassButton(g, drv, drvText, _fButton, _hoverKey == "driver", _pressedKey == "driver", false, false, true);
                _hits["driver"] = drv;
            }
        }

        private void DrawLiveCard(Graphics g, RectangleF card)
        {
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DeviceState d = _live;
            bool connected = d != null && d.Connected;
            string right = connected ? "已连接 · 实时" : "未连接 · 上次状态";
            DrawCardHeader(g, card, "连接与电量", right, connected ? Green : Muted);

            if (d == null)
            {
                using (SolidBrush b = new SolidBrush(Muted))
                    g.DrawString("正在等待掌外设备状态…", _fBody, b, new PointF(card.X + 18f, card.Y + 52f));
                return;
            }

            using (SolidBrush dot = new SolidBrush(connected ? Green : Color.FromArgb(255, 148, 163, 184)))
                g.FillEllipse(dot, card.X + 20f, card.Y + 45f, 8f, 8f);
            DrawEllipsis(g, (d.Name ?? _deviceName), _fSmall, Muted, new RectangleF(card.X + 34f, card.Y + 38f, card.Width - 52f, 20f), StringAlignment.Near);

            bool hasParts = d.HasParts || d.LeftPercent >= 0 || d.RightPercent >= 0 || d.CasePercent >= 0;
            if (hasParts)
            {
                float colW = (card.Width - 36f) / 3f;
                DrawBatteryColumn(g, card.X + 18f + colW * 0f, card.Y + 64f, colW, "左耳", d.LeftPercent, d.LeftCharging);
                DrawBatteryColumn(g, card.X + 18f + colW * 1f, card.Y + 64f, colW, "右耳", d.RightPercent, d.RightCharging);
                DrawBatteryColumn(g, card.X + 18f + colW * 2f, card.Y + 64f, colW, "充电盒", d.CasePercent, d.CaseCharging);
            }
            else if (d.HasPercent || d.Percent >= 0)
            {
                string val = d.HasPercent ? (d.Percent.ToString() + "%") : "--";
                using (SolidBrush vb = new SolidBrush(SoftInk))
                    g.DrawString(val, _fBig, vb, new PointF(card.X + 18f, card.Y + 58f));
                string note = d.Coarse && !string.IsNullOrEmpty(d.CoarseRange) ? ("粗档位电量 · " + d.CoarseRange) : (d.Charging || d.ChargingInferred ? "充电中" : "设备电量");
                using (SolidBrush nb = new SolidBrush(Muted))
                    g.DrawString(note, _fSmall, nb, new PointF(card.X + 132f, card.Y + 78f));
            }
            else
            {
                using (SolidBrush b = new SolidBrush(SoftInk))
                    g.DrawString("掌外暂未读取到电量", _fBody, b, new PointF(card.X + 18f, card.Y + 60f));
                using (SolidBrush b = new SolidBrush(Muted))
                    g.DrawString("部分有线 / 2.4G / USB 音频设备不是蓝牙电量通道，掌外会如实显示未上报。", _fSmall, b, new PointF(card.X + 18f, card.Y + 82f));
            }

            string vp = "";
            try { vp = _spec.ResolveVidPid != null ? _spec.ResolveVidPid(d) : BrandText.VidPidOf(d); } catch { }
            string via = string.IsNullOrEmpty(d.Via) ? "-" : d.Via;
            string upd = d.UpdatedUtc > new DateTime(2020, 1, 1) ? d.UpdatedUtc.ToLocalTime().ToString("HH:mm:ss") : "-";
            string line = (vp.Length > 0 ? ("硬件 " + vp + " · ") : "") + "通道 " + via + " · 更新 " + upd;
            DrawEllipsis(g, line, _fSmall, Muted, new RectangleF(card.X + 18f, card.Y + 116f, card.Width - 36f, 20f), StringAlignment.Near);
        }

        private void DrawBatteryColumn(Graphics g, float x, float y, float width, string label, int percent, bool charging)
        {
            using (SolidBrush lb = new SolidBrush(Muted))
                g.DrawString(label + (charging ? " · 充电中" : ""), _fSmall, lb, new PointF(x, y));
            string val = percent >= 0 ? (percent.ToString() + "%") : "--";
            using (SolidBrush vb = new SolidBrush(percent >= 0 ? SoftInk : Muted))
                g.DrawString(val, _fMoney, vb, new PointF(x, y + 19f));
        }

        private void DrawFeaturesCard(Graphics g, RectangleF card)
        {
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            DrawCardHeader(g, card, "型号声明的能力与规格", _model != null ? ((_model.Features != null ? _model.Features.Length : 0) + " 项") : "未匹配", _model != null ? AccentDeep : Amber);

            float left = card.X + 18f;
            float right = card.Right - 18f;
            float y = card.Y + 42f;
            float chipsBottom = card.Bottom - 158f;
            if (_model == null)
            {
                using (SolidBrush b = new SolidBrush(Muted))
                    g.DrawString("选定型号后，这里会显示该型号的官方能力声明、硬件规格与资料来源。", _fBody, b, new RectangleF(left, y, right - left, 60f));
            }
            else if (_model.Features != null && _model.Features.Length > 0)
            {
                float x = left;
                for (int i = 0; i < _model.Features.Length; i++)
                {
                    string f = _model.Features[i] ?? "";
                    if (f.Length == 0) continue;
                    SizeF sz = g.MeasureString(f, _fSmallB);
                    float cw = Math.Min(right - left, Math.Max(44f, sz.Width + 18f));
                    if (x + cw > right && x > left)
                    {
                        x = left;
                        y += 30f;
                    }
                    if (y > chipsBottom)
                    {
                        using (SolidBrush more = new SolidBrush(Muted))
                            g.DrawString("…", _fSmallB, more, new PointF(x, y + 4f));
                        break;
                    }
                    RectangleF chip = new RectangleF(x, y, cw, 24f);
                    DrawChip(g, chip, f, Color.FromArgb(255, 30, 64, 110), Color.FromArgb(120, 255, 255, 255), Color.FromArgb(150, 255, 255, 255));
                    x += cw + 6f;
                }
            }
            else
            {
                using (SolidBrush b = new SolidBrush(Muted))
                    g.DrawString("该型号未收录详细能力声明，仅展示基础连接与型号资料。", _fBody, b, new RectangleF(left, y, right - left, 40f));
            }

            // 规格行（数据自带 + 动态信息），最多 4 行
            List<string> specs = new List<string>();
            if (_model != null)
            {
                if (_model.Specs != null) specs.AddRange(_model.Specs);
                if (_spec.ExtraInfo != null)
                {
                    try
                    {
                        string[] extra = _spec.ExtraInfo(_model);
                        if (extra != null) specs.AddRange(extra);
                    }
                    catch { }
                }
            }
            float specY = card.Bottom - 150f;
            int maxSpecs = 4;
            for (int i = 0; i < specs.Count && i < maxSpecs; i++)
            {
                if (string.IsNullOrEmpty(specs[i])) continue;
                DrawEllipsis(g, specs[i], _fSmall, SoftInk, new RectangleF(left, specY + i * 18f, right - left, 18f), StringAlignment.Near);
            }

            float sepY = card.Bottom - 70f;
            using (Pen pen = new Pen(Color.FromArgb(42, 71, 85, 105), 1f))
                g.DrawLine(pen, left, sepY, right, sepY);

            GlassUi.DrawWrappedNote(g, _spec.FeatureNote ?? "", _fSmall, Muted, new RectangleF(left, sepY + 6f, right - left, card.Bottom - sepY - 8f));
        }

        private void DrawPicker(Graphics g)
        {
            GlassUi.DrawGlassPanel(g, new RectangleF(24f, 82f, 612f, 64f), 18f, 172, 132, Color.White, true, 55, 7f);

            using (GraphicsPath sp = GlassUi.Round(SearchRect, 12f))
            using (SolidBrush sb = new SolidBrush(SearchBack))
                g.FillPath(sb, sp);
            using (Pen border = new Pen(Color.FromArgb(120, Accent), 1.2f))
            using (GraphicsPath sp2 = GlassUi.Round(SearchRect, 12f))
                g.DrawPath(border, sp2);
            using (Pen mp = new Pen(Color.FromArgb(230, 71, 85, 105), 1.6f))
            {
                mp.StartCap = LineCap.Round; mp.EndCap = LineCap.Round;
                g.DrawEllipse(mp, SearchRect.X + 12f, SearchRect.Y + 11f, 11f, 11f);
                g.DrawLine(mp, SearchRect.X + 21f, SearchRect.Y + 20f, SearchRect.X + 26f, SearchRect.Y + 25f);
            }

            RectangleF card = ListCard;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);

            if (_results == null || _results.Count == 0)
            {
                using (SolidBrush b = new SolidBrush(Muted))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(_spec.SearchEmptyHint, _fBody, b, new RectangleF(card.X + 20f, card.Y + 80f, card.Width - 40f, 100f), sf);
                }
                return;
            }

            int start = Math.Max(0, Math.Min(_scroll, Math.Max(0, _results.Count - 1)));
            int end = Math.Min(_results.Count, start + VisibleRows);
            RectangleF clipRect = new RectangleF(card.X + 6f, RowsTop - 2f, card.Width - 12f, VisibleRows * RowH + 4f);
            GraphicsState oldState = g.Save();
            g.SetClip(clipRect);
            for (int i = start; i < end; i++)
            {
                BrandDeviceModel m = _results[i];
                if (m == null) continue;
                RectangleF row = new RectangleF(card.X + 12f, RowsTop + (i - start) * RowH, card.Width - 30f, RowH - 3f);
                string key = "row:" + m.Id;
                bool hover = _hoverKey == key;
                bool current = _model != null && string.Equals(_model.Id, m.Id, StringComparison.OrdinalIgnoreCase);
                if (current || hover)
                {
                    using (GraphicsPath rp = GlassUi.Round(row, 11f))
                    using (SolidBrush rb = new SolidBrush(current ? Color.FromArgb(66, Accent) : Color.FromArgb(95, 255, 255, 255)))
                        g.FillPath(rb, rp);
                    if (current)
                    {
                        using (GraphicsPath rp2 = GlassUi.Round(row, 11f))
                        using (Pen op = new Pen(Color.FromArgb(130, Accent), 1.2f))
                            g.DrawPath(op, rp2);
                    }
                }

                DrawEllipsis(g, m.Name, _fH3, SoftInk, new RectangleF(row.X + 12f, row.Y + 5f, row.Width - 122f, 20f), StringAlignment.Near);
                Color bc = CategoryColor(m.Category);
                DrawEllipsis(g, m.CategoryLabel + (current ? " · 当前" : ""), _fSmallB, bc, new RectangleF(row.Right - 108f, row.Y + 6f, 98f, 20f), StringAlignment.Far);

                string sub = (string.IsNullOrEmpty(m.HardwareId) ? m.Id : m.HardwareId) + " · " + m.FeatureSummary;
                DrawEllipsis(g, sub, _fSmall, Muted, new RectangleF(row.X + 12f, row.Y + 24f, row.Width - 24f, 18f), StringAlignment.Near);
                using (Pen div = new Pen(Color.FromArgb(32, 71, 85, 105), 1f))
                    g.DrawLine(div, row.X + 8f, row.Bottom, row.Right - 6f, row.Bottom);

                _hits[key] = row;
                _rowTargets[key] = m;
            }
            g.Restore(oldState);

            if (_results.Count > VisibleRows)
            {
                float trackX = card.Right - 14f;
                float trackY = RowsTop;
                float trackH = VisibleRows * RowH - 4f;
                using (GraphicsPath tp = GlassUi.Round(new RectangleF(trackX, trackY, 4f, trackH), 2f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(46, 71, 85, 105)))
                    g.FillPath(tb, tp);
                float thumbH = Math.Max(36f, trackH * VisibleRows / (float)_results.Count);
                int max = Math.Max(1, _results.Count - VisibleRows);
                float thumbY = trackY + (trackH - thumbH) * (start / (float)max);
                using (GraphicsPath tp2 = GlassUi.Round(new RectangleF(trackX, thumbY, 4f, thumbH), 2f))
                using (SolidBrush tb2 = new SolidBrush(Color.FromArgb(150, Accent)))
                    g.FillPath(tb2, tp2);
            }

            string count = "显示 " + (start + 1) + "–" + end + " / 共 " + _results.Count + " 款";
            DrawEllipsis(g, "点击型号应用到当前设备", _fSmall, Muted, new RectangleF(card.X + 18f, card.Bottom - 31f, 260f, 20f), StringAlignment.Near);
            DrawEllipsis(g, count, _fSmall, Muted, new RectangleF(card.Right - 218f, card.Bottom - 31f, 200f, 20f), StringAlignment.Far);
        }

        private void DrawChip(Graphics g, RectangleF rect, string text, Color fg, Color bg, Color border)
        {
            using (GraphicsPath p = GlassUi.Round(rect, rect.Height / 2f))
            using (SolidBrush b = new SolidBrush(bg))
                g.FillPath(b, p);
            using (GraphicsPath p2 = GlassUi.Round(rect, rect.Height / 2f))
            using (Pen pen = new Pen(border, 1f))
                g.DrawPath(pen, p2);
            using (SolidBrush tb = new SolidBrush(fg))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text, _fSmallB, tb, rect, sf);
            }
        }

        private void DrawEllipsis(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align)
        {
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = align;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text ?? "", font, b, rect, sf);
            }
        }
    }
}