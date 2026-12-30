using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// 设备资料窗口：展示蓝牙音响等设备的类别、规格参数、资料来源，并支持一键联网搜索自动补充资料。
    /// 沿用主界面的苹果液态玻璃风格，独立单窗口（打开时隐藏主界面，关闭后恢复主界面）。
    /// </summary>
    public sealed class DeviceInfoForm : Form
    {
        private const float BaseW = 680f;
        private const float MinW = 560f;
        private const float MaxDesignH = 800f;
        private const float BodyViewTop = 68f;
        // 窗口宽度在 MinW~BaseW 间随当前屏幕可用宽度自适应，默认统一为 680
        private float W = BaseW;
        private float _h = 768f;
        private float _descHeight = 74f;
        private float _footerTop = 706f;
        private float _factsHeight = 150f;
        private float _driverTop = 342f;
        private float _descTop = 462f;
        private float _scrollOffset = 0f;
        private float _maxScroll = 0f;
        private float[] _factRowHeights = new float[0];
        private bool _drawingBody = false;
        private readonly HashSet<string> _bodyHitKeys = new HashSet<string>();

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private readonly DeviceState _device;
        private readonly string _deviceName;
        private readonly DeviceKind _deviceKind;
        private readonly bool _connected;
        private readonly bool _hasPercent;
        private readonly bool _coarse;
        private readonly string _coarseRange;
        private readonly int _percent;
        private readonly string _source;
        private readonly string _via;
        private readonly DateTime _updatedUtc;
        private DeviceProfile _profile;

        private bool _searching;
        private bool _driverLooking;
        private string _status = "";
        private string _statusKind = "info"; // info / ok / err
        // v18.42：与主界面共用同一套玻璃提示条，未连接设备点击「设备设置」时给出统一反馈
        private string _hintText = "";
        private string _hintKind = "lock";
        private RectangleF _hintAnchor = RectangleF.Empty;
        private double _hintStartMs = -1;

        /// <summary>设备是否在全局 DevicePageRegistry 注册了设备设置页（v18.8：JBL / X87 / 星跃 GT / FreeBuds 统一走注册表）。</summary>
        private bool HasSettingsPage
        {
            get
            {
                if (_device == null || SettingsAvailable == null) return false;
                try { return SettingsAvailable(_device); }
                catch { return false; }
            }
        }

        private Bitmap _wall;
        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 15.2f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fH2 = new Font("Microsoft YaHei UI", 12.2f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fH3 = new Font("Microsoft YaHei UI", 10.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBody = new Font("Microsoft YaHei UI", 9.8f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fTiny = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmallB = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fVal = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);

        private readonly Dictionary<string, RectangleF> _hits = new Dictionary<string, RectangleF>();
        private readonly List<string> _hitOrder = new List<string>();

        private readonly System.Windows.Forms.Timer _animTimer;
        private readonly DateTime _swStart = DateTime.UtcNow;
        private double _lastTickMs = -1;
        private float _animClock;

        private string _hoverKey = "";
        private string _pressedKey = "";
        private bool _dragging;
        private Point _dragOffset;

        public Action<DeviceProfile> ProfileUpdated;
        /// <summary>全局回调：该设备是否有已注册的设备设置页。</summary>
        public Func<DeviceState, bool> SettingsAvailable;
        /// <summary>全局回调：点击「设备设置」时请求打开注册表中的设备设置页（由 BatteryAppContext 统一创建/托管）。</summary>
        public Action<DeviceState, Rectangle> SettingsRequested;

        public DeviceInfoForm(DeviceState device)
        {
            _device = device;
            _deviceName = device != null && !string.IsNullOrEmpty(device.Name) ? device.Name.Trim() : "未知设备";
            _deviceKind = device != null ? device.Kind : DeviceKind.Other;
            _connected = device != null && device.Connected;
            _hasPercent = device != null && device.HasPercent;
            _coarse = device != null && device.Coarse;
            _coarseRange = device != null ? (device.CoarseRange ?? "") : "";
            _percent = device != null ? device.Percent : 0;
            _source = device != null ? (device.Source ?? "") : "";
            _via = device != null && !string.IsNullOrEmpty(device.Via) ? device.Via.Trim() : "";
            _updatedUtc = device != null ? device.UpdatedUtc : DateTime.MinValue;

            // v18.67：优先使用设备当前携带的资料（如 xiaodu-brand 插件按 description.xml 精确识别的型号资料，即使设备被改名也保留型号资料）
            DeviceProfile initialProfile = device != null && device.Profile != null && device.Profile.HasFacts() ? device.Profile : null;
            _profile = initialProfile != null && initialProfile.HasFacts()
                ? initialProfile
                : DeviceProfileStore.Shared.GetOrCreateBasic(_deviceName, _deviceKind);
            if (_profile != null && _profile.HasFacts())
            {
                _status = _profile.Verified ? "已载入内置官方规格" : "已载入本地缓存的检索资料";
                _statusKind = "ok";
            }
            else
            {
                _status = "尚未收录具体参数，可点击下方「联网搜索并更新」";
                _statusKind = "info";
            }

            Text = "设备资料 · " + _deviceName;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            KeyPreview = true;
            RelayoutForDescription(false);
            try { Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged; } catch { }
            BackColor = Color.FromArgb(238, 246, 255);
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { _wall = GlassUi.LoadBackdropBlur(96, 92); } catch { _wall = null; }
            GlassUi.AppearanceChanged += OnAppearanceChanged;
            // 打开 / 关闭展开动画统一由 GlassPageMotion 处理，不再使用整窗透明度淡入
            _animTimer = new System.Windows.Forms.Timer();
            _animTimer.Interval = 33;
            _animTimer.Tick += delegate { OnAnimTick(); };
            _animTimer.Start();
        }

        private static Color Ink { get { return GlassUi.Ink; } }

        /// <summary>当前所在屏幕的工作区；未创建句柄时优先使用鼠标所在屏幕，失败则退回主屏。</summary>
        private Rectangle CurrentWorkingArea()
        {
            try
            {
                Screen s = null;
                if (IsHandleCreated) s = Screen.FromHandle(Handle);
                else if (Visible) s = Screen.FromRectangle(Bounds);
                else s = Screen.FromPoint(Cursor.Position);
                if (s == null) s = Screen.PrimaryScreen;
                return s != null ? s.WorkingArea : Rectangle.Empty;
            }
            catch { return Rectangle.Empty; }
        }

        /// <summary>把窗口夹紧到屏幕工作区内，避免小屏或分辨率变化后底部按钮/标题超出可见区域。</summary>
        private void ClampToWorkArea(Rectangle wa)
        {
            if (wa.Width <= 0 || wa.Height <= 0) return;
            int x = Left;
            int y = Top;
            if (x + Width > wa.Right) x = wa.Right - Width;
            if (x < wa.Left) x = wa.Left;
            if (y + Height > wa.Bottom) y = wa.Bottom - Height;
            if (y < wa.Top) y = wa.Top;
            if (x != Left || y != Top) Location = new Point(x, y);
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    RelayoutForDescription(true);
                }));
            }
            catch { }
        }

        /// <summary>
        /// 自适应布局：规格参数全部按实际换行高度展开（每格高度按同一行最高值对齐），
        /// 设备说明同样按内容增高；窗口宽度和高度按当前屏幕工作区自适应：
        /// 宽度默认统一 680（窄屏可缩至 560），高度按内容紧凑收缩，上限为屏幕可用高度的 78% 且不超过 800；
        /// 内容超出可用高度时固定标题栏与底栏，正文区域支持滚轮 / 方向键 / PageUp / PageDown 滚动。
        /// </summary>
        private void RelayoutForDescription(bool keepCenter)
        {
            Rectangle wa = CurrentWorkingArea();
            float availW = wa.Width > 0 ? wa.Width - 48f : BaseW;
            W = Math.Max(MinW, Math.Min(BaseW, availW));
            string desc = _profile != null && !string.IsNullOrEmpty(_profile.Description)
                ? _profile.Description
                : "暂无设备说明；联网检索后可自动补充型号摘要。";
            float cardW = W - 48f;
            float innerW = cardW - 36f;
            float tileW = (innerW - 12f) / 2f;
            float descTextH = 60f;
            List<float> rowHeights = new List<float>();
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    descTextH = g.MeasureString(desc, _fBody, new SizeF(Math.Max(80f, innerW - 6f), 2000f), sf).Height;
                    int n = _profile != null && _profile.Facts != null ? _profile.Facts.Count : 0;
                    if (n > 0)
                    {
                        for (int i = 0; i < n; i += 2)
                        {
                            float h1 = FactTileHeight(g, _profile.Facts[i], i == n - 1 && (n % 2) == 1 ? innerW : tileW);
                            float h2 = (i + 1 < n) ? FactTileHeight(g, _profile.Facts[i + 1], tileW) : 0f;
                            rowHeights.Add(Math.Max(h1, h2));
                        }
                    }
                }
            }
            catch
            {
                descTextH = 60f;
                rowHeights.Clear();
                int n = _profile != null && _profile.Facts != null ? _profile.Facts.Count : 0;
                for (int i = 0; i < n; i += 2) rowHeights.Add(82f);
            }
            _factRowHeights = rowHeights.ToArray();
            float factsTop = 184f;
            if (_factRowHeights.Length == 0)
            {
                _factsHeight = 150f;
            }
            else
            {
                float total = 16f; // 底部留白
                for (int i = 0; i < _factRowHeights.Length; i++)
                {
                    total += _factRowHeights[i];
                    if (i < _factRowHeights.Length - 1) total += 10f;
                }
                _factsHeight = 50f + total; // 50 = 标题区 + 顶部间距
            }
            float textH = Math.Max(40f, (float)Math.Ceiling(descTextH) + 8f);
            float descCardH = Math.Max(74f, 26f + textH + 10f);
            float driverTop = factsTop + _factsHeight + 8f;
            float descTop = driverTop + 112f + 8f;
            float bodyEnd = descTop + descCardH;
            float fullH = bodyEnd + 10f + 38f + 24f;
            // 紧凑统一：高度按内容自然收缩，但不无限拉高；大屏上限 800，小屏按可用高度 78% 收缩
            float workH = wa.Height > 0 ? wa.Height : 1080f;
            float maxH = Math.Max(460f, Math.Min(MaxDesignH, workH * 0.78f));
            float newH;
            float footerTop;
            float bodyViewTop = BodyViewTop;
            if (fullH <= maxH)
            {
                newH = fullH;
                footerTop = bodyEnd + 10f;
                _maxScroll = 0f;
                _scrollOffset = 0f;
            }
            else
            {
                newH = maxH;
                footerTop = newH - 24f - 38f;
                float viewH = Math.Max(160f, (footerTop - 10f) - bodyViewTop);
                float contentH = (bodyEnd - bodyViewTop) + 12f;
                _maxScroll = Math.Max(0f, contentH - viewH);
                if (_scrollOffset > _maxScroll) _scrollOffset = _maxScroll;
                if (_scrollOffset < 0f) _scrollOffset = 0f;
            }
            _driverTop = driverTop;
            _descTop = descTop;
            _descHeight = descCardH;
            _footerTop = footerTop;
            _h = newH;
            int newW = (int)Math.Round(W);
            int newHpx = (int)Math.Ceiling(_h);
            if (keepCenter && IsHandleCreated && (ClientSize.Width != newW || ClientSize.Height != newHpx))
            {
                Point center = new Point(Left + Width / 2, Top + Height / 2);
                ClientSize = new Size(newW, newHpx);
                Location = new Point(center.X - Width / 2, center.Y - Height / 2);
            }
            else
            {
                ClientSize = new Size(newW, newHpx);
            }
            if (keepCenter && IsHandleCreated) ClampToWorkArea(wa);
        }

        private const float FactTilePadX = 14f;
        private const float FactTilePadTop = 11f;
        private const float FactTilePadBottom = 11f;
        private const float FactLabelHeight = 16f;
        private const float FactLabelGap = 4f;
        private const float FactRowGap = 10f;
        private const float FactsContentTop = 50f;

        private float MeasureFactValueHeight(Graphics g, string text, float textW)
        {
            if (string.IsNullOrEmpty(text)) return 18f;
            try
            {
                using (StringFormat sf = new StringFormat())
                {
                    sf.Trimming = StringTrimming.None;
                    sf.FormatFlags = StringFormatFlags.LineLimit;
                    SizeF sz = g.MeasureString(text, _fVal, new SizeF(Math.Max(60f, textW - 6f), 2000f), sf);
                    return Math.Max(18f, (float)Math.Ceiling(sz.Height) + 3f);
                }
            }
            catch { return 42f; }
        }

        private float FactTileHeight(Graphics g, DeviceFact fact, float tileW)
        {
            float textW = Math.Max(80f, tileW - FactTilePadX * 2f);
            float valueH = MeasureFactValueHeight(g, fact != null ? fact.Value : "", textW);
            return FactTilePadTop + FactLabelHeight + FactLabelGap + valueH + FactTilePadBottom;
        }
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
                _wall = GlassUi.LoadBackdropBlur(96, 92);
                if (old != null) old.Dispose();
            }
            catch { }
            Invalidate();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Activate(); BringToFront(); } catch { }
            // 没有具体参数时自动检索一次，用户也可以点按钮手动重试
            if ((_profile == null || !_profile.HasFacts()) && !_searching)
                StartSearch(false);
            // v18.68：任何设备打开资料页时若驱动为空、占位或仅 Windows 通用回退，后台静默自动查找一次（不阻塞界面、不弹窗）
            if (DeviceProfileStore.NeedsDriverLookup(_profile) && !_driverLooking)
                StartDriverLookup(false);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { GlassUi.AppearanceChanged -= OnAppearanceChanged; } catch { }
            try { Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; } catch { }
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            try { if (_wall != null) { _wall.Dispose(); _wall = null; } } catch { }
            try
            {
                _fTitle.Dispose(); _fSub.Dispose(); _fH2.Dispose(); _fH3.Dispose(); _fBody.Dispose();
                _fSmall.Dispose(); _fTiny.Dispose(); _fSmallB.Dispose(); _fVal.Dispose(); _fButton.Dispose();
            }
            catch { }
            base.OnFormClosed(e);
        }

        // ───────────────────────── 动画 ─────────────────────────

        private void OnAnimTick()
        {
            double nowMs = (DateTime.UtcNow - _swStart).TotalMilliseconds;
            double dt = _lastTickMs < 0 ? 33 : Math.Max(0, Math.Min(90, nowMs - _lastTickMs));
            _lastTickMs = nowMs;
            _animClock += (float)(dt / 1000.0);
            if (_hintStartMs >= 0 && nowMs - _hintStartMs >= 2400.0)
            {
                _hintStartMs = -1;
                _hintText = "";
                _hintAnchor = RectangleF.Empty;
            }
            if (Visible) Invalidate();
        }

        // ───────────────────────── 联网搜索 ─────────────────────────

        private void StartSearch(bool manual)
        {
            if (_searching) return;
            _searching = true;
            _status = "正在联网搜索并提取参数…";
            _statusKind = "info";
            Invalidate();

            string name = _deviceName;
            DeviceKind kind = _deviceKind;
            DeviceProfileStore.Shared.SearchProfileAsync(name, kind, delegate(DeviceProfile p)
            {
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        _searching = false;
                        if (p != null)
                        {
                            // v1.0.3：西伯利亚手动检索也必须保留按 VID:PID 确认的型号资料，不能回退到网页猜测的容量/驱动
                            string xibId = _device != null ? (_device.VidPid ?? "") : "";
                            XiberiaModel xibModel = XiberiaDevices.Identify(_deviceName, xibId);
                            if (xibModel != null)
                            {
                                DeviceProfile xp = AudioAdaptationCatalog.BuildProfile(_deviceName, _deviceKind,
                                    _profile != null ? _profile.Category : null);
                                if (xp != null) p = XiberiaDevices.EnrichProfile(xp, _deviceName, xibId);
                            }
                            _profile = p;
                            RelayoutForDescription(true);
                            if (p.HasFacts())
                            {
                                if (p.Verified)
                                    _status = manual ? "检索完成：保留官方规格并补充参考来源" : "已载入内置官方规格";
                                else
                                    _status = manual ? ("检索完成：已提取 " + p.Facts.Count + " 项参数") : "已载入联网检索资料";
                                _statusKind = "ok";
                            }
                            else
                            {
                                _status = "未检索到可用的结构化参数，可查看资料来源或稍后重试";
                                _statusKind = "err";
                            }
                        }
                        else
                        {
                            _status = "联网搜索失败，请检查网络连接后重试";
                            _statusKind = "err";
                        }
                        Invalidate();
                        if (ProfileUpdated != null) { try { ProfileUpdated(_profile); } catch { } }
                    }));
                }
                catch { }
            }, delegate(string line) { });
        }

        private void OpenSource(DeviceSource s)
        {
            if (s == null || string.IsNullOrEmpty(s.Url)) return;
            try
            {
                string appErr;
                if (CrocirisDevices.IsHubUrl(s.Url) && CrocirisDevices.TryOpenHubInAppWindow(out appErr)) return;
                Process.Start(new ProcessStartInfo(s.Url) { UseShellExecute = true });
            }
            catch { }
        }

        private void ShowSources()
        {
            if (_profile == null || _profile.Sources == null || _profile.Sources.Count == 0)
            {
                _status = "暂无可查看的资料来源";
                _statusKind = "info";
                Invalidate();
                return;
            }
            if (_profile.Sources.Count == 1)
            {
                OpenSource(_profile.Sources[0]);
                return;
            }
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowImageMargin = false;
            for (int i = 0; i < _profile.Sources.Count; i++)
            {
                DeviceSource s = _profile.Sources[i];
                if (s == null || string.IsNullOrEmpty(s.Url)) continue;
                string title = string.IsNullOrEmpty(s.Title) ? s.Url : s.Title;
                if (title.Length > 46) title = title.Substring(0, 45) + "…";
                DeviceSource captured = s;
                ToolStripMenuItem item = new ToolStripMenuItem(title);
                item.Click += delegate { OpenSource(captured); };
                menu.Items.Add(item);
            }
            if (menu.Items.Count == 0) { menu.Dispose(); return; }
            menu.Show(Cursor.Position);
        }

        // ───────────────────────── 交互 ─────────────────────────

        private void Reg(string key, RectangleF rect)
        {
            if (_drawingBody)
            {
                rect.Y -= _scrollOffset;
                _bodyHitKeys.Add(key);
            }
            _hits[key] = rect;
            _hitOrder.Add(key);
        }

        private RectangleF BodyViewClip()
        {
            return new RectangleF(0f, BodyViewTop, W, Math.Max(20f, (_footerTop - 10f) - BodyViewTop));
        }

        private string HitAt(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            RectangleF bodyClip = BodyViewClip();
            for (int i = _hitOrder.Count - 1; i >= 0; i--)
            {
                string k = _hitOrder[i];
                RectangleF r;
                if (_hits.TryGetValue(k, out r) && r.Contains(pt))
                {
                    // 正文区域可滚动：滚出可见区域或被顶/底栏遮挡的按钮不响应命中
                    if (_bodyHitKeys.Contains(k) && !bodyClip.Contains(pt)) continue;
                    return k;
                }
            }
            if (p.Y <= 60) return "title";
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
            Cursor = (k.Length > 0 && k != "title" && !(k == "eq" && !SettingsConnected)) ? Cursors.Hand : (k == "title" ? Cursors.SizeAll : Cursors.Default);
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
            if (pressed == "close") { Close(); return; }
            if (pressed == "search") { if (!_searching) StartSearch(true); return; }
            if (pressed == "sources") { ShowSources(); return; }
            if (pressed == "drv") { StartDriverLookup(); return; }
            if (pressed == "drvopen") { OpenDriverPage(); return; }
            if (pressed == "eq") { OpenSettingsWindow(); return; }
        }

        private bool SettingsConnected
        {
            get { return _device != null && _device.Connected; }
        }

        private void OpenSettingsWindow()
        {
            try
            {
                if (_device == null || SettingsRequested == null) return;
                RectangleF hr = RectangleF.Empty;
                if (_hits.TryGetValue("eq", out hr) && hr.Width <= 4f) hr = RectangleF.Empty;
                if (!SettingsConnected)
                {
                    // 全局一致：与主界面「设备设置」未连接提示共用 GlassUi.DrawGlassToast
                    _hintText = "设备未连接，连接后才能修改设置";
                    _hintKind = "lock";
                    _hintAnchor = hr;
                    _hintStartMs = (DateTime.UtcNow - _swStart).TotalMilliseconds;
                    Invalidate();
                    return;
                }
                Rectangle anchor = Rectangle.Empty;
                if (hr.Width > 4f)
                    anchor = RectangleToScreen(Rectangle.Round(hr));

                // 全局统一：不直接 new 具体设备页面，而是交给 DevicePageRegistry + GlassPageMotion.PresentModal，
                // 自动复用设备设置工厂与展开/收起动画；关闭后回到本资料页。
                SettingsRequested(_device, anchor);
            }
            catch (Exception ex)
            {
                _status = "打开设备设置失败：" + ex.Message;
                _statusKind = "err";
                Invalidate();
            }
        }

        private void StartDriverLookup()
        {
            StartDriverLookup(true);
        }

        private void StartDriverLookup(bool manual)
        {
            if (_driverLooking) return;
            _driverLooking = true;
            if (manual)
            {
                _status = "正在联网查找适配驱动与官方页面…";
                _statusKind = "info";
            }
            Invalidate();
            string name = _deviceName;
            DeviceKind kind = _deviceKind;
            string lookupVidPid = _device != null && !string.IsNullOrEmpty(_device.VidPid) ? _device.VidPid : "";
            string lookupBrand = _profile != null && !string.IsNullOrEmpty(_profile.Brand) ? _profile.Brand : "";
            DeviceProfileStore.Shared.EnsureDriverLookupAsync(name, kind, lookupVidPid, manual, delegate(DeviceProfile p)
            {
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        _driverLooking = false;
                        if (p != null)
                        {
                            if (_device != null && _device.Key != null && _device.Key.StartsWith("ext:", StringComparison.OrdinalIgnoreCase))
                                _profile = ExternalDeviceCatalog.MergeExternalFacts(_profile, p);
                            else
                                _profile = p;
                            RelayoutForDescription(true);
                            if (manual || p.HasFacts())
                            {
                                _status = manual ? "已更新驱动适配信息" : "已自动匹配驱动与资料信息";
                                _statusKind = "ok";
                            }
                        }
                        else if (manual)
                        {
                            _status = "联网查找驱动失败，请检查网络后重试";
                            _statusKind = "err";
                        }
                        Invalidate();
                        if (ProfileUpdated != null) { try { ProfileUpdated(_profile); } catch { } }
                    }));
                }
                catch { }
            }, delegate(string line) { }, lookupBrand);
        }

        private void OpenDriverPage()
        {
            if (_profile == null) return;
            string url = !string.IsNullOrEmpty(_profile.DriverUrl) ? _profile.DriverUrl : _profile.DriverSearchUrl;
            if (string.IsNullOrEmpty(url)) { StartDriverLookup(); return; }
            try
            {
                string appErr;
                if (CrocirisDevices.IsHubUrl(url) && CrocirisDevices.TryOpenHubInAppWindow(out appErr)) return;
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch { }
        }

        private void SetScroll(float value)
        {
            if (_maxScroll <= 0f) return;
            float v = Math.Max(0f, Math.Min(_maxScroll, value));
            if (Math.Abs(v - _scrollOffset) < 0.1f) return;
            _scrollOffset = v;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_maxScroll > 0f)
            {
                int lines = 3;
                try { lines = SystemInformation.MouseWheelScrollLines; } catch { }
                if (lines <= 0) lines = 3;
                float step = Math.Max(48f, Math.Min(160f, lines * 28f));
                SetScroll(_scrollOffset - (e.Delta / 120f) * step);
            }
            base.OnMouseWheel(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                Close();
                return;
            }
            if (_maxScroll > 0f)
            {
                float page = Math.Max(120f, BodyViewClip().Height * 0.82f);
                if (e.KeyCode == Keys.Down) { SetScroll(_scrollOffset + 44f); e.Handled = true; }
                else if (e.KeyCode == Keys.Up) { SetScroll(_scrollOffset - 44f); e.Handled = true; }
                else if (e.KeyCode == Keys.PageDown) { SetScroll(_scrollOffset + page); e.Handled = true; }
                else if (e.KeyCode == Keys.PageUp) { SetScroll(_scrollOffset - page); e.Handled = true; }
                else if (e.KeyCode == Keys.Home) { SetScroll(0f); e.Handled = true; }
                else if (e.KeyCode == Keys.End) { SetScroll(_maxScroll); e.Handled = true; }
            }
        }

        // ───────────────────────── 绘制 ─────────────────────────

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            _hits.Clear();
            _hitOrder.Clear();
            _bodyHitKeys.Clear();
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF full = new RectangleF(0, 0, W, _h);
            GlassUi.PaintAuroraBackdrop(g, full, _wall, _animClock);
            using (GraphicsPath frame = GlassUi.Round(new RectangleF(0.75f, 0.75f, W - 1.5f, _h - 1.5f), 26f))
            using (LinearGradientBrush fb = new LinearGradientBrush(new PointF(0, 0), new PointF(W, _h),
                Color.FromArgb(225, 255, 255, 255), Color.FromArgb(95, 255, 255, 255)))
            using (Pen fp = new Pen(fb, 1.5f))
                g.DrawPath(fp, frame);
            using (SolidBrush wash = new SolidBrush(Color.FromArgb(34, 244, 249, 255)))
                g.FillRectangle(wash, 12f, 12f, W - 24f, _h - 24f);

            DrawTitleBar(g);
            // 正文（摘要 / 规格参数 / 适配驱动 / 设备说明）统一在可滚动裁剪区域内绘制，标题栏与底栏固定
            RectangleF bodyClip = BodyViewClip();
            GraphicsState bodyState = g.Save();
            try
            {
                g.SetClip(bodyClip, CombineMode.Intersect);
                g.TranslateTransform(0f, -_scrollOffset);
                _drawingBody = true;
                DrawSummaryCard(g);
                DrawFactsCard(g);
                DrawDriverCard(g);
                DrawDescriptionCard(g);
            }
            finally
            {
                _drawingBody = false;
                g.Restore(bodyState);
            }
            DrawFooter(g);
            DrawScrollBar(g, bodyClip);
            DrawHintToast(g);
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
            IconPainter.DrawDevice(g, new RectangleF(iconRect.X + 10f, iconRect.Y + 9f, 21f, 21f), _device, Color.White, 1.55f);

            DrawText(g, _deviceName, _fTitle, Ink, 76f, 10f, W - 76f - 112f, 28f, StringAlignment.Near, StringAlignment.Center, true);
            string cat = DeviceProfileStore.CategoryForName(_deviceName, _deviceKind);
            string sub = cat;
            if (_profile != null)
            {
                if (_profile.Verified) sub += " · 内置官方规格 · 已校验";
                else if (_profile.HasFacts()) sub += " · 联网检索资料 · 自动收录";
                else sub += " · 设备资料";
                if (_profile.Sources != null && _profile.Sources.Count > 0) sub += " · " + _profile.Sources.Count + " 个来源";
            }
            DrawText(g, sub, _fSub, Color.FromArgb(255, 71, 85, 105), 77f, 36f, W - 77f - 112f, 20f, StringAlignment.Near, StringAlignment.Center, true);

            RectangleF closeRect = new RectangleF(W - 58f, 17f, 34f, 34f);
            Reg("close", closeRect);
            DrawCloseButton(g, closeRect, _hoverKey == "close", _pressedKey == "close");
        }

        private void DrawSummaryCard(Graphics g)
        {
            RectangleF card = new RectangleF(24f, 76f, W - 48f, 96f);
            GlassUi.DrawGlassPanel(g, card, 20f, 192, 150, Color.White, true, 65, 7f);

            // 左列：连接状态
            float c1 = card.X + 20f;
            float colW = card.Width / 2f - 40f;
            using (SolidBrush lb = new SolidBrush(Muted))
                g.DrawString("连接状态", _fSmall, lb, new PointF(c1, card.Y + 12f));
            Color dotColor = _connected ? Color.FromArgb(255, 16, 185, 129) : Color.FromArgb(255, 148, 163, 184);
            using (SolidBrush db = new SolidBrush(dotColor))
                g.FillEllipse(db, c1, card.Y + 42f, 9f, 9f);
            using (SolidBrush vb = new SolidBrush(Ink))
                g.DrawString(_connected ? "已连接" : "未连接", _fH2, vb, new PointF(c1 + 16f, card.Y + 33f));
            string cat = DeviceProfileStore.CategoryForName(_deviceName, _deviceKind);
            // 连接方式跟随设备实际通道（2.4G 接收器 / 蓝牙 / 星闪 / USB 等），不再一律写死“蓝牙”
            string viaText = _via.Length > 0 ? _via : "蓝牙";
            DrawText(g, _connected ? (viaText + " · " + cat) : ("已配对 · " + cat), _fSmall, SoftInk, c1, card.Y + 62f, colW, 18f, StringAlignment.Near, StringAlignment.Center, true);

            // 分隔线
            using (Pen sep = new Pen(Color.FromArgb(110, 255, 255, 255), 1f))
                g.DrawLine(sep, card.X + card.Width / 2f, card.Y + 14f, card.X + card.Width / 2f, card.Bottom - 14f);

            // 右列：电池 / 续航
            float c2 = card.X + card.Width / 2f + 20f;
            using (SolidBrush lb = new SolidBrush(Muted))
                g.DrawString("电池与续航", _fSmall, lb, new PointF(c2, card.Y + 12f));
            string mainVal, subVal;
            if (_hasPercent)
            {
                mainVal = (_coarse ? "≈" : "") + _percent + "%";
                if (_coarse)
                {
                    subVal = "广播粗档位 " + (!string.IsNullOrEmpty(_coarseRange) ? _coarseRange : "非精确百分比");
                    if (_updatedUtc > new DateTime(2020, 1, 1))
                        subVal += " · 获取 " + _updatedUtc.ToLocalTime().ToString("HH:mm:ss");
                }
                else
                {
                    subVal = !string.IsNullOrEmpty(_source) ? _source : "系统蓝牙电量";
                    if (_updatedUtc > new DateTime(2020, 1, 1))
                        subVal += " · 获取 " + _updatedUtc.ToLocalTime().ToString("HH:mm:ss");
                }
            }
            else
            {
                string batt = ShortFact("电池容量");
                if (batt.Length == 0) batt = ShortFact("电池能量");
                string play = ShortFact("续航时间");
                if (play.Length == 0) play = ShortFact("续航与充电");
                if (batt.Length == 0 && play.Length == 0)
                {
                    string readFact = ShortFact("电量读取");
                    if (_deviceKind == DeviceKind.Speaker && readFact.Length > 0)
                    {
                        mainVal = "仅资料";
                        subVal = readFact.IndexOf("仅资料：", StringComparison.Ordinal) == 0 ? readFact.Substring(4) : readFact;
                    }
                    else
                    {
                        mainVal = _deviceKind == DeviceKind.Speaker ? "系统未公开" : "未收录";
                        subVal = _deviceKind == DeviceKind.Speaker ? "Windows 不提供蓝牙音响剩余电量" : "点击下方按钮联网搜索补充";
                    }
                }
                else
                {
                    if (batt.Length > 0)
                    {
                        mainVal = batt;
                        if (play.Length > 0)
                            subVal = play.StartsWith("最长", StringComparison.Ordinal) ? play : ("续航 " + play);
                        else
                            subVal = "参数来自设备资料";
                    }
                    else
                    {
                        // v18.68：没有电池容量、只有“续航时间”时主值只显示紧凑续航（如“最长 8 小时”），
                        // 完整续航说明换行放在副行，避免“音乐播放 / 通话最长 8 小时；待机最长 200 小时”被卡片右缘裁掉。
                        string compact = CompactLife(play);
                        if (compact.Length > 0)
                        {
                            mainVal = compact;
                            subVal = play;
                        }
                        else
                        {
                            mainVal = play;
                            subVal = "参数来自设备资料";
                        }
                    }
                }
            }
            // 主值自适应字号，副值允许两行换行，所有内容严格限制在卡片右内边距以内
            DrawFittedSingleLine(g, mainVal, _fH2, Ink, c2, card.Y + 30f, colW, 28f, StringAlignment.Near, 9.5f);
            DrawWrapped(g, subVal, _fSmall, SoftInk, new RectangleF(c2, card.Y + 59f, colW, 32f), StringAlignment.Near, StringAlignment.Near);
        }

        /// <summary>把“音乐播放 / 通话最长 8 小时；待机最长 200 小时”压缩成“最长 8 小时”作为摘要主值。</summary>
        internal static string CompactLife(string play)
        {
            if (string.IsNullOrEmpty(play)) return "";
            try
            {
                Match m = Regex.Match(play, @"最长\s*(?:约\s*)?\d+(?:\.\d+)?\s*(?:个月|小时|分钟|天|年)");
                if (m.Success) return m.Value;
                m = Regex.Match(play, @"\d+(?:\.\d+)?\s*(?:个月|小时|分钟|天|年)");
                if (m.Success) return m.Value;
            }
            catch { }
            return "";
        }

        private void DrawFactsCard(Graphics g)
        {
            RectangleF card = new RectangleF(24f, 184f, W - 48f, _factsHeight);
            GlassUi.DrawGlassPanel(g, card, 20f, 184, 142, Color.White, true, 55, 7f);

            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("规格参数", _fH3, tb, new PointF(card.X + 20f, card.Y + 13f));
            int factCount = _profile != null && _profile.Facts != null ? _profile.Facts.Count : 0;
            string hint = factCount > 0 ? ("共 " + factCount + " 项 · " + (_profile.Verified ? "官方规格" : "公开资料整理")) : "等待补充";
            if (factCount > 0 && _maxScroll > 0.5f) hint += " · 滚轮查看更多";
            DrawText(g, hint, _fSmall, Muted, card.X + 20f, card.Y + 13f, card.Width - 40f, 20f, StringAlignment.Far, StringAlignment.Center, true);

            if (factCount == 0)
            {
                using (SolidBrush pb = new SolidBrush(Ink))
                    g.DrawString("暂未收录「" + _deviceName + "」的具体参数", _fH3, pb, new RectangleF(card.X + 20f, card.Y + 58f, card.Width - 40f, 26f), Center());
                string tip = _searching
                    ? "正在联网搜索公开网页，自动提取电池、续航、蓝牙版本等参数…"
                    : "点击下方「联网搜索并更新资料」，软件会自动从公开网页提取参数并缓存到本地";
                using (SolidBrush sb = new SolidBrush(SoftInk))
                    g.DrawString(tip, _fBody, sb, new RectangleF(card.X + 34f, card.Y + 90f, card.Width - 68f, 46f), CenterWrap());
                return;
            }

            float padX = 18f;
            float gapX = 12f;
            float innerW = card.Width - padX * 2f;
            float tileW = (innerW - gapX) / 2f;
            float y = card.Y + FactsContentTop;
            for (int row = 0; row < _factRowHeights.Length; row++)
            {
                int i1 = row * 2;
                int i2 = i1 + 1;
                float h = _factRowHeights[row];
                bool single = i2 >= factCount;
                RectangleF r1 = new RectangleF(card.X + padX, y, single ? innerW : tileW, h);
                DrawFactTile(g, r1, _profile.Facts[i1]);
                if (!single)
                {
                    RectangleF r2 = new RectangleF(card.X + padX + tileW + gapX, y, tileW, h);
                    DrawFactTile(g, r2, _profile.Facts[i2]);
                }
                y += h + FactRowGap;
            }
        }

        /// <summary>单个规格磁贴：标签在上、值在下，值按宽度完整换行显示，不再单行省略。</summary>
        private void DrawFactTile(Graphics g, RectangleF tile, DeviceFact f)
        {
            using (GraphicsPath tp = GlassUi.Round(tile, 13f))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(138, 255, 255, 255)))
            using (Pen border = new Pen(Color.FromArgb(180, 255, 255, 255), 1f))
            {
                g.FillPath(fill, tp);
                g.DrawPath(border, tp);
            }
            if (f == null) return;
            DrawText(g, f.Label ?? "", _fSmall, Muted, tile.X + FactTilePadX, tile.Y + 9f, tile.Width - FactTilePadX * 2f, FactLabelHeight, StringAlignment.Near, StringAlignment.Center, true);
            string value = f.Value ?? "";
            if (value.Length == 0) return;
            float textX = tile.X + FactTilePadX;
            float textY = tile.Y + 9f + FactLabelHeight + FactLabelGap;
            float textW = tile.Width - FactTilePadX * 2f;
            float textH = tile.Bottom - textY - 7f;
            using (SolidBrush vb = new SolidBrush(Ink))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Near;
                sf.LineAlignment = StringAlignment.Near;
                sf.Trimming = StringTrimming.None;
                sf.FormatFlags = 0;
                g.DrawString(value, _fVal, vb, new RectangleF(textX, textY, textW, textH + 2f), sf);
            }
        }

        private void DrawDriverCard(Graphics g)
        {
            RectangleF card = new RectangleF(24f, _driverTop, W - 48f, 112f);
            GlassUi.DrawGlassPanel(g, card, 18f, 168, 128, Color.White, true, 55, 7f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("适配与驱动", _fSmallB, tb, new PointF(card.X + 18f, card.Y + 9f));

            string drvName = _profile != null && !string.IsNullOrEmpty(_profile.DriverName) ? _profile.DriverName : "";
            string drvStatus = _profile != null && !string.IsNullOrEmpty(_profile.DriverStatus) ? _profile.DriverStatus : "尚未匹配驱动，正在自动联网查找…";
            bool driverPending = _profile == null || string.IsNullOrEmpty(_profile.DriverName) || DeviceProfileStore.NeedsDriverLookup(_profile);
            string stateTag = _driverLooking ? "查找中" : (driverPending ? "待查找" : (drvName.IndexOf("联网搜索", StringComparison.Ordinal) >= 0 ? "已查找" : "已匹配"));
            Color tagBg, tagFg;
            if (stateTag == "已匹配") { tagBg = Color.FromArgb(220, 209, 250, 229); tagFg = Color.FromArgb(255, 5, 122, 85); }
            else if (stateTag == "已查找" || stateTag == "查找中") { tagBg = Color.FromArgb(220, 219, 234, 254); tagFg = Color.FromArgb(255, 29, 78, 216); }
            else { tagBg = Color.FromArgb(210, 254, 243, 199); tagFg = Color.FromArgb(255, 146, 64, 14); }
            float tagW = 56f;
            RectangleF tag = new RectangleF(card.Right - 18f - tagW, card.Y + 8f, tagW, 18f);
            using (GraphicsPath tp = GlassUi.Round(tag, 9f))
            using (SolidBrush tbg = new SolidBrush(tagBg))
                g.FillPath(tbg, tp);
            DrawText(g, stateTag, _fSmall, tagFg,
                tag.X, tag.Y, tag.Width, tag.Height, StringAlignment.Center, StringAlignment.Center, true);

            // v18.68：驱动名与适配说明不再和右侧按钮抢同一行——文字占满卡片内宽，按钮独立放在底行
            DrawFittedSingleLine(g, drvName.Length > 0 ? drvName : "未匹配到品牌驱动", _fH3, Ink,
                card.X + 18f, card.Y + 27f, card.Width - 36f, 22f, StringAlignment.Near, 8.8f);
            DrawWrapped(g, drvStatus, _fSmall, SoftInk, new RectangleF(card.X + 18f, card.Y + 48f, card.Width - 36f, 30f),
                StringAlignment.Near, StringAlignment.Near);

            RectangleF openRect = new RectangleF(card.Right - 18f - 112f, card.Y + 78f, 112f, 28f);
            bool hasUrl = _profile != null && (!string.IsNullOrEmpty(_profile.DriverUrl) || !string.IsNullOrEmpty(_profile.DriverSearchUrl));
            string openLabel = "打开搜索页";
            if (_profile != null && !string.IsNullOrEmpty(_profile.DriverUrl))
            {
                bool compatRef = !string.IsNullOrEmpty(_profile.DriverStatus) && _profile.DriverStatus.IndexOf("兼容", StringComparison.Ordinal) >= 0;
                openLabel = compatRef ? "打开兼容说明" : "打开官方驱动";
            }
            Reg("drvopen", openRect);
            GlassUi.DrawGlassButton(g, openRect, openLabel, _fButton,
                _hoverKey == "drvopen", _pressedKey == "drvopen", false, false, hasUrl);
            RectangleF lookupRect = new RectangleF(openRect.X - 8f - 108f, card.Y + 78f, 108f, 28f);
            Reg("drv", lookupRect);
            GlassUi.DrawGlassButton(g, lookupRect, _driverLooking ? "查找中…" : "联网找驱动", _fButton,
                _hoverKey == "drv", _pressedKey == "drv", false, false, !_driverLooking);
        }

        private void DrawDescriptionCard(Graphics g)
        {
            RectangleF card = new RectangleF(24f, _descTop, W - 48f, _descHeight);
            GlassUi.DrawGlassPanel(g, card, 18f, 164, 124, Color.White, true, 45, 6f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("设备说明", _fSmallB, tb, new PointF(card.X + 18f, card.Y + 9f));
            string desc = _profile != null && !string.IsNullOrEmpty(_profile.Description)
                ? _profile.Description
                : "暂无设备说明；联网检索后可自动补充型号摘要。";
            using (SolidBrush sb = new SolidBrush(SoftInk))
                g.DrawString(desc, _fBody, sb, new RectangleF(card.X + 18f, card.Y + 26f, card.Width - 36f, Math.Max(40f, card.Height - 32f)), WrapEllipsis());
        }

        /// <summary>正文可滚动时在右侧显示细滚动条，避免信息被截断后用户不知道还能往下看。</summary>
        private void DrawScrollBar(Graphics g, RectangleF bodyClip)
        {
            if (_maxScroll <= 0.5f) return;
            float trackW = 5f;
            float trackX = W - 15f;
            float trackTop = bodyClip.Top + 8f;
            float trackH = Math.Max(40f, bodyClip.Height - 16f);
            using (GraphicsPath tp = GlassUi.Round(new RectangleF(trackX, trackTop, trackW, trackH), trackW / 2f))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(34, 71, 85, 105)))
                g.FillPath(tb, tp);
            float viewH = Math.Max(1f, bodyClip.Height);
            float contentH = Math.Max(viewH + 1f, viewH + _maxScroll);
            float thumbH = Math.Max(34f, trackH * (viewH / contentH));
            float ratio = _maxScroll > 0.01f ? _scrollOffset / _maxScroll : 0f;
            ratio = Math.Max(0f, Math.Min(1f, ratio));
            float thumbY = trackTop + (trackH - thumbH) * ratio;
            using (GraphicsPath hp = GlassUi.Round(new RectangleF(trackX, thumbY, trackW, thumbH), trackW / 2f))
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(135, AccentDeep)))
            using (Pen hpen = new Pen(Color.FromArgb(120, 255, 255, 255), 0.8f))
            {
                g.FillPath(hb, hp);
                g.DrawPath(hpen, hp);
            }
        }

        private void DrawFooter(Graphics g)
        {
            bool hasEq = HasSettingsPage;
            bool eqEnabled = hasEq && SettingsConnected;
            bool narrow = W < 650f;
            float searchW = hasEq ? (narrow ? 154f : 172f) : (narrow ? 186f : 208f);
            RectangleF searchRect = new RectangleF(24f, _footerTop, searchW, 38f);
            Reg("search", searchRect);
            GlassUi.DrawGlassButton(g, searchRect, _searching ? "正在联网搜索…" : "联网搜索并更新资料", _fButton,
                _hoverKey == "search", _pressedKey == "search", true, false, !_searching);

            bool hasSources = _profile != null && _profile.Sources != null && _profile.Sources.Count > 0;
            float sourcesW = hasEq ? 136f : 146f;
            RectangleF sourcesRect = new RectangleF(W - 24f - sourcesW, _footerTop, sourcesW, 38f);
            Reg("sources", sourcesRect);
            GlassUi.DrawGlassButton(g, sourcesRect, "查看资料来源", _fButton,
                _hoverKey == "sources", _pressedKey == "sources", false, false, hasSources);

            Color statusColor;
            if (_statusKind == "ok") statusColor = Color.FromArgb(255, 5, 150, 105);
            else if (_statusKind == "err") statusColor = Color.FromArgb(255, 220, 38, 38);
            else statusColor = AccentDeep;

            if (hasEq)
            {
                float eqW = narrow ? 112f : 126f;
                RectangleF eqRect = new RectangleF(searchRect.Right + 8f, _footerTop, eqW, 38f);
                Reg("eq", eqRect);
                GlassUi.DrawGlassButton(g, eqRect, "设备设置", _fButton, _hoverKey == "eq" && eqEnabled, _pressedKey == "eq" && eqEnabled, false, false, eqEnabled);
                // 状态文字单行省略，避免“正在联网搜索并提取参数…”换行挤压底栏按钮
                float statusX = eqRect.Right + 8f;
                float statusW = sourcesRect.X - 8f - statusX;
                if (statusW > 8f)
                    DrawText(g, _status ?? "", _fSmall, statusColor, statusX, _footerTop, statusW, 38f, StringAlignment.Center, StringAlignment.Center, true);
            }
            else
            {
                float statusX = searchRect.Right + 12f;
                float statusW = sourcesRect.X - 8f - statusX;
                if (statusW > 8f)
                    DrawText(g, _status ?? "", _fSmall, statusColor, statusX, _footerTop, statusW, 38f, StringAlignment.Center, StringAlignment.Center, true);
            }
        }

        /// <summary>v18.42：与主界面共用同一套玻璃提示条；未连接设备点击「设备设置」时在按钮上方弹出。</summary>
        private void DrawHintToast(Graphics g)
        {
            if (_hintStartMs < 0 || string.IsNullOrEmpty(_hintText)) return;
            double now = (DateTime.UtcNow - _swStart).TotalMilliseconds;
            double e = now - _hintStartMs;
            if (e < 0 || e >= 2400.0) return;
            float uIn = (float)Math.Min(1.0, e / 260.0);
            float inEase = 1f - (1f - uIn) * (1f - uIn) * (1f - uIn);
            float uOut = (float)Math.Max(0.0, Math.Min(1.0, (e - 2160.0) / 240.0));
            float outA = 1f - uOut * uOut;
            float alpha = Math.Max(0f, Math.Min(1f, inEase * outA));
            if (alpha <= 0.01f) return;
            float scale = 0.92f + 0.08f * inEase - 0.04f * uOut;

            float tw;
            using (StringFormat msf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                msf.FormatFlags |= StringFormatFlags.NoWrap;
                tw = g.MeasureString(_hintText, _fSmallB, 1000, msf).Width;
            }
            float h = 44f;
            float maxW = Math.Max(120f, W - 24f);
            float w = Math.Min(maxW, tw + 67f);
            float cx, cy;
            if (!_hintAnchor.IsEmpty)
            {
                cx = _hintAnchor.X + _hintAnchor.Width / 2f;
                cy = _hintAnchor.Bottom + 8f + h / 2f;
                if (cy + h / 2f > _h - 14f) cy = _hintAnchor.Top - 8f - h / 2f;
            }
            else
            {
                cx = W / 2f;
                cy = 84f;
            }
            if (cy - h / 2f < 12f) cy = 12f + h / 2f;
            float x = cx - w / 2f;
            if (x < 12f) x = 12f;
            if (x + w > W - 12f) x = W - 12f - w;
            if (x < 12f) x = 12f;
            cx = x + w / 2f;

            GraphicsState gs = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(cx, cy);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-cx, -cy);
            GlassUi.DrawGlassToast(g, new RectangleF(x, cy - h / 2f, w, h), _hintText, _hintKind, _fSmallB, alpha);
            g.Restore(gs);
        }

        private string ShortFact(string label)
        {
            if (_profile == null || _profile.Facts == null) return "";
            for (int i = 0; i < _profile.Facts.Count; i++)
            {
                if (string.Equals(_profile.Facts[i].Label, label, StringComparison.OrdinalIgnoreCase))
                {
                    string v = _profile.Facts[i].Value ?? "";
                    int cut = v.IndexOf('（');
                    if (cut < 0) cut = v.IndexOf('(');
                    if (cut > 0) v = v.Substring(0, cut);
                    return v.Trim();
                }
            }
            return "";
        }

        private void DrawCloseButton(Graphics g, RectangleF r, bool hover, bool pressed)
        {
            using (GraphicsPath p = GlassUi.Round(r, r.Width / 2f))
            {
                int alpha = pressed ? 190 : (hover ? 160 : 90);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(hover ? 200 : 140, Color.White), 1.1f))
                    g.DrawPath(pen, p);
            }
            using (Pen xp = new Pen(Color.FromArgb(255, 51, 65, 85), 1.9f))
            {
                xp.StartCap = LineCap.Round;
                xp.EndCap = LineCap.Round;
                xp.LineJoin = LineJoin.Round;
                float cx = r.X + r.Width / 2f;
                float cy = r.Y + r.Height / 2f;
                // 返回箭头（←）：横杆 + 左侧圆角箭头，视觉上居中
                g.DrawLine(xp, cx + 5.2f, cy, cx - 4.8f, cy);
                g.DrawLine(xp, cx - 4.8f, cy, cx - 0.2f, cy - 4.6f);
                g.DrawLine(xp, cx - 4.8f, cy, cx - 0.2f, cy + 4.6f);
            }
        }

        private static StringFormat Center()
        {
            StringFormat sf = new StringFormat();
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            sf.Trimming = StringTrimming.EllipsisCharacter;
            sf.FormatFlags = StringFormatFlags.NoWrap;
            return sf;
        }

        private static StringFormat CenterWrap()
        {
            StringFormat sf = new StringFormat();
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            sf.Trimming = StringTrimming.EllipsisCharacter;
            return sf;
        }

        private static StringFormat WrapEllipsis()
        {
            StringFormat sf = new StringFormat();
            sf.Trimming = StringTrimming.EllipsisCharacter;
            return sf;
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
                if (ellipsis)
                {
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                }
                g.DrawString(text, font, b, new RectangleF(x, y, w, h), sf);
            }
        }

        /// <summary>v18.68：先按可用宽度自适应缩小字号（不低于 minSize），仍放不下时再单行省略，保证内容不出框。</summary>
        private void DrawFittedSingleLine(Graphics g, string text, Font baseFont, Color color, float x, float y, float w, float h,
            StringAlignment align, float minSize)
        {
            if (string.IsNullOrEmpty(text)) return;
            Font useFont = baseFont;
            Font fitted = null;
            try
            {
                if (w > 8f && baseFont != null)
                {
                    float need;
                    // 使用与 DrawText 完全相同的 StringFormat 度量，避免 GDI+ 排版差异导致缩小后仍被省略
                    using (StringFormat msf = new StringFormat())
                    {
                        msf.FormatFlags = StringFormatFlags.NoWrap;
                        msf.Trimming = StringTrimming.EllipsisCharacter;
                        need = g.MeasureString(text, baseFont, new SizeF(100000f, 1000f), msf).Width;
                    }
                    if (need > w)
                    {
                        float size = baseFont.Size * (w / need) * 0.95f;
                        if (size < minSize) size = minSize;
                        if (size < baseFont.Size - 0.05f)
                        {
                            fitted = new Font(baseFont.FontFamily, size, baseFont.Style, GraphicsUnit.Point);
                            useFont = fitted;
                        }
                    }
                }
                DrawText(g, text, useFont, color, x, y, w, h, align, StringAlignment.Center, true);
            }
            finally
            {
                if (fitted != null) fitted.Dispose();
            }
        }

        /// <summary>v18.68：允许换行的文本绘制，超出部分在最后一行省略，用于续航副值、驱动状态等长文本。</summary>
        private static void DrawWrapped(Graphics g, string text, Font font, Color color, RectangleF rect,
            StringAlignment align, StringAlignment line)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = align;
                sf.LineAlignment = line;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text, font, b, rect, sf);
            }
        }
    }
}
