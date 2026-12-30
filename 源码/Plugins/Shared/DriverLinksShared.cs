using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web;
using System.Windows.Forms;
using System.Xml;

namespace PeripheralBattery
{
    /// <summary>驱动 / 官方入口按钮项：可以打开网页，也可以定位本机安装包文件。</summary>
    public sealed class DriverLinkItem
    {
        public string Label = "";
        public string Url = "";
        public string LocalPath = "";
    }

    /// <summary>“驱动与信息”窗口配置。</summary>
    public sealed class DriverLookupSpec
    {
        public string Title = "驱动与信息";
        public string IconText = "驱";
        public string Subtitle = "";
        public string Query = "";
        public string[] SummaryLines = new string[0];
        public List<DriverLinkItem> Links = new List<DriverLinkItem>();
        public bool AutoSearch = false;
        public string SearchIntro = "点击「联网查找」按当前型号检索官方驱动、固件与使用说明（优先 360 搜索，失败时回退必应），结果在默认浏览器打开；请核对兼容型号后再下载安装。";
    }

    public sealed class DriverWebResult
    {
        public string Title = "";
        public string Link = "";
        public string Snippet = "";
        public string Source = "";
    }

    /// <summary>联网检索：使用 Bing RSS 接口（带 format=rss），返回标题 / 链接 / 摘要，不依赖浏览器。</summary>
    public static class OnlineWebSearch
    {
        private static readonly string[] StopWords = new string[] { "驱动", "固件", "官方", "下载", "说明", "说明书", "游戏手柄", "手柄", "官网", "最新", "安装", "教程", "软件", "固件升级", "安装包", "驱动下载", "官方下载", "游戏耳机", "耳机", "官方入口" };

        /// <summary>联网检索入口：中文查询优先用 360 搜索网页结果（必应 RSS 对中文查询返回结果不相关），失败时回退必应 RSS。</summary>
        public static List<DriverWebResult> SearchBing(string query, int maxResults)
        {
            if (string.IsNullOrEmpty(query) || maxResults <= 0) return new List<DriverWebResult>();
            List<DriverWebResult> list = Search360(query, maxResults);
            if (list.Count == 0) list = SearchBingRss(query, maxResults);
            return list;
        }

        private static string FetchPage(string url, string referer)
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = 9000;
            req.ReadWriteTimeout = 9000;
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";
            req.Accept = "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8";
            req.Headers["Accept-Language"] = "zh-CN,zh;q=0.9,en;q=0.6";
            if (!string.IsNullOrEmpty(referer)) req.Referer = referer;
            try { req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate; } catch { }
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream stream = resp.GetResponseStream())
            {
                if (stream == null) return "";
                byte[] bytes;
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buf = new byte[8192];
                    int n;
                    while ((n = stream.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
                    bytes = ms.ToArray();
                }
                return Encoding.UTF8.GetString(bytes);
            }
        }

        private static List<DriverWebResult> Search360(string query, int maxResults)
        {
            List<DriverWebResult> list = new List<DriverWebResult>();
            try
            {
                string url = "https://www.so.com/s?q=" + Uri.EscapeDataString(query);
                string html = FetchPage(url, "https://www.so.com/");
                if (string.IsNullOrEmpty(html)) return list;
                string[] tokens = QueryTokens(query);
                MatchCollection h3s = Regex.Matches(html, "<h3[^>]*>([\\s\\S]*?)</h3>", RegexOptions.IgnoreCase);
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < h3s.Count && list.Count < maxResults; i++)
                {
                    string h3 = h3s[i].Groups[1].Value;
                    Match a = Regex.Match(h3, "<a[^>]+href=\"([^\"]+)\"[^>]*>([\\s\\S]*?)</a>", RegexOptions.IgnoreCase);
                    if (!a.Success) continue;
                    string link = WebUtility.HtmlDecode(a.Groups[1].Value.Trim());
                    string title = CleanTitle(a.Groups[2].Value);
                    if (title.Length < 5 || link.Length == 0) continue;
                    if (!link.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !link.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) continue;
                    if (title.IndexOf("进一步探索更多相关内容", StringComparison.Ordinal) >= 0) continue;
                    if (title.IndexOf("大家还在搜", StringComparison.Ordinal) >= 0 || title.IndexOf("其他人还搜了", StringComparison.Ordinal) >= 0) continue;
                    if (title.StartsWith("关于") && title.IndexOf("...", StringComparison.Ordinal) >= 0) continue;
                    if (!IsRelevant(title, tokens)) continue;
                    if (!seen.Add(title)) continue;
                    DriverWebResult r = new DriverWebResult();
                    r.Title = title;
                    r.Link = link;
                    r.Snippet = "";
                    try
                    {
                        string host = new Uri(link).Host.Replace("www.", "");
                        r.Source = host.EndsWith("so.com", StringComparison.OrdinalIgnoreCase) || host.EndsWith("360.cn", StringComparison.OrdinalIgnoreCase)
                            ? "360 搜索" : host;
                    }
                    catch { r.Source = "360 搜索"; }
                    list.Add(r);
                }
            }
            catch { }
            return list;
        }

        private static List<DriverWebResult> SearchBingRss(string query, int maxResults)
        {
            List<DriverWebResult> list = new List<DriverWebResult>();
            try
            {
                string url = "https://www.bing.com/search?format=rss&count=12&setlang=zh-hans&q=" + Uri.EscapeDataString(query);
                string xml = FetchPage(url, "https://www.bing.com/");
                if (string.IsNullOrEmpty(xml)) return list;
                XmlDocument doc = new XmlDocument();
                try { doc.XmlResolver = null; } catch { }
                doc.LoadXml(xml);
                XmlNodeList items = doc.SelectNodes("//item");
                if (items == null) return list;
                string[] tokens = QueryTokens(query);
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < items.Count && list.Count < maxResults; i++)
                {
                    XmlNode it = items[i];
                    if (it == null) continue;
                    string title = NodeText(it, "title");
                    string link = NodeText(it, "link");
                    string desc = CleanSnippet(NodeText(it, "description"));
                    if (title.Length == 0 || link.Length == 0) continue;
                    if (!link.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !link.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!IsRelevant(title, tokens)) continue;
                    if (!seen.Add(link)) continue;
                    DriverWebResult r = new DriverWebResult();
                    r.Title = title;
                    r.Link = link;
                    r.Snippet = desc;
                    try { r.Source = new Uri(link).Host.Replace("www.", ""); } catch { r.Source = ""; }
                    list.Add(r);
                }
            }
            catch { }
            return list;
        }

        private static string CleanTitle(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string t = Regex.Replace(s, "<[^>]+>", " ");
            t = WebUtility.HtmlDecode(t);
            t = Regex.Replace(t, "\\s+", " ").Trim();
            return t;
        }

        private static string[] QueryTokens(string query)
        {
            List<string> tokens = new List<string>();
            if (string.IsNullOrEmpty(query)) return tokens.ToArray();
            string[] raw = Regex.Split(query, "[\\s,，。;；/+|]+");
            for (int i = 0; i < raw.Length; i++)
            {
                string t = (raw[i] ?? "").Trim();
                if (t.Length < 2) continue;
                if (t.IndexOf('.') >= 0) continue; // 域名 / 版本号不作为必需匹配词
                bool stop = false;
                for (int k = 0; k < StopWords.Length; k++)
                    if (string.Equals(t, StopWords[k], StringComparison.OrdinalIgnoreCase)) { stop = true; break; }
                if (stop) continue;
                if (!tokens.Contains(t)) tokens.Add(t);
                if (t.Length >= 3)
                {
                    string prefix = t.Substring(0, 2);
                    if (!tokens.Contains(prefix)) tokens.Add(prefix);
                }
            }
            return tokens.ToArray();
        }

        private static bool IsRelevant(string title, string[] tokens)
        {
            if (tokens == null || tokens.Length == 0) return true;
            string low = (title ?? "").ToLowerInvariant();
            for (int i = 0; i < tokens.Length; i++)
            {
                if (tokens[i].Length >= 2 && low.IndexOf(tokens[i].ToLowerInvariant(), StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        private static string NodeText(XmlNode parent, string name)
        {
            try
            {
                XmlNode n = parent.SelectSingleNode(name);
                return n != null ? (n.InnerText ?? "").Trim() : "";
            }
            catch { return ""; }
        }

        private static string CleanSnippet(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string t = Regex.Replace(s, "<[^>]+>", " ");
            t = WebUtility.HtmlDecode(t);
            t = Regex.Replace(t, "\\s+", " ").Trim();
            if (t.Length > 150) t = t.Substring(0, 149) + "…";
            return t;
        }
    }

    /// <summary>驱动与信息窗口（液态玻璃风格）：摘要 + 官方 / 驱动入口按钮 + 可点击的联网搜索结果。</summary>
    public sealed class DriverLinksForm : Form
    {
        private const float W = 640f;
        private const float H = 742f;
        private const float RowH = 64f;

        private readonly DriverLookupSpec _spec;
        private readonly RectangleF _summaryRect;
        private readonly RectangleF _searchRect;
        private readonly System.Windows.Forms.Timer _animTimer;
        private readonly DateTime _swStart = DateTime.UtcNow;
        private float _animClock;
        private Bitmap _wall;

        private readonly List<RectangleF> _linkRects = new List<RectangleF>();
        private readonly Dictionary<string, RectangleF> _hits = new Dictionary<string, RectangleF>();
        private string _hoverKey = "";
        private string _pressedKey = "";
        private bool _draggingWindow;
        private Point _dragOffset;

        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 14.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fSub = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fH2 = new Font("Microsoft YaHei UI", 11.2f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fH3 = new Font("Microsoft YaHei UI", 9.8f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBody = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmallB = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold, GraphicsUnit.Point);

        private List<DriverWebResult> _results = new List<DriverWebResult>();
        private bool _searching;
        private bool _searched;
        private int _scrollRow;
        private string _status = "就绪 · 点击官方 / 驱动入口，或联网查找最新驱动与信息";
        private string _statusKind = "info";

        private RectangleF CloseRect { get { return new RectangleF(W - 58f, 18f, 38f, 38f); } }

        public DriverLinksForm(DriverLookupSpec spec)
        {
            if (spec == null) spec = new DriverLookupSpec();
            _spec = spec;
            int lines = spec.SummaryLines != null ? spec.SummaryLines.Length : 0;
            int links = spec.Links != null ? spec.Links.Count : 0;
            int linkRows = Math.Max(1, (int)Math.Ceiling(links / 3.0));
            if (links == 0) linkRows = 0;
            float summaryH = 54f + lines * 21f + linkRows * 40f + 10f;
            if (summaryH < 132f) summaryH = 132f;
            _summaryRect = new RectangleF(24f, 82f, 592f, summaryH);
            _searchRect = new RectangleF(24f, _summaryRect.Bottom + 14f, 592f, H - 46f - (_summaryRect.Bottom + 14f));

            Text = _spec.Title ?? "驱动与信息";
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
            _animTimer.Interval = 80;
            _animTimer.Tick += delegate
            {
                _animClock = (float)(DateTime.UtcNow - _swStart).TotalSeconds;
                if (_searching) Invalidate();
            };
            _animTimer.Start();
        }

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

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Activate(); BringToFront(); } catch { }
            if (_spec.AutoSearch) StartSearch();
            Invalidate();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            try { if (_wall != null) { _wall.Dispose(); _wall = null; } } catch { }
            _fTitle.Dispose(); _fSub.Dispose(); _fH2.Dispose(); _fH3.Dispose(); _fBody.Dispose();
            _fSmall.Dispose(); _fSmallB.Dispose(); _fButton.Dispose();
            base.OnFormClosed(e);
        }

        private string HitAt(Point p)
        {
            PointF pt = new PointF(p.X, p.Y);
            if (CloseRect.Contains(pt)) return "close";
            foreach (KeyValuePair<string, RectangleF> kv in _hits)
                if (kv.Value.Contains(pt)) return kv.Key;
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
            if (k != "") { _pressedKey = k; Invalidate(); }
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

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int visible = VisibleRows();
            int max = Math.Max(0, _results.Count - visible);
            if (e.Delta < 0) _scrollRow = Math.Min(max, _scrollRow + 1);
            else if (e.Delta > 0) _scrollRow = Math.Max(0, _scrollRow - 1);
            Invalidate();
        }

        private int VisibleRows()
        {
            float h = _searchRect.Height - 52f;
            return Math.Max(1, (int)(h / RowH));
        }

        private void HandleHit(string key)
        {
            if (key == "close") { Close(); return; }
            if (key == "search") { StartSearch(); return; }
            if (key.StartsWith("link:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(key.Substring(5), out idx) && idx >= 0 && idx < _spec.Links.Count)
                    OpenLink(_spec.Links[idx]);
                return;
            }
            if (key.StartsWith("result:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(key.Substring(7), out idx) && idx >= 0 && idx < _results.Count)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(_results[idx].Link) { UseShellExecute = true });
                    }
                    catch (Exception ex)
                    {
                        _status = "打开链接失败：" + ex.Message;
                        _statusKind = "err";
                        Invalidate();
                    }
                }
            }
        }

        private void OpenLink(DriverLinkItem link)
        {
            if (link == null) return;
            try
            {
                if (!string.IsNullOrEmpty(link.LocalPath))
                {
                    if (File.Exists(link.LocalPath))
                    {
                        Process.Start("explorer.exe", "/select,\"" + link.LocalPath + "\"");
                        _status = "已在资源管理器中定位：" + link.LocalPath;
                        _statusKind = "ok";
                    }
                    else
                    {
                        _status = "未找到本机文件：" + link.LocalPath;
                        _statusKind = "err";
                    }
                    Invalidate();
                    return;
                }
                string u = (link.Url ?? "").Trim();
                if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    _status = "链接无效：" + u;
                    _statusKind = "err";
                    Invalidate();
                    return;
                }
                Process.Start(new ProcessStartInfo(u) { UseShellExecute = true });
                _status = "已用默认浏览器打开：" + link.Label;
                _statusKind = "ok";
            }
            catch (Exception ex)
            {
                _status = "打开失败：" + ex.Message;
                _statusKind = "err";
            }
            Invalidate();
        }

        private void StartSearch()
        {
            if (_searching) return;
            string q = (_spec.Query ?? "").Trim();
            if (q.Length == 0)
            {
                _status = "缺少搜索关键词（请先选择型号）";
                _statusKind = "err";
                Invalidate();
                return;
            }
            _searching = true;
            _searched = false;
            _results = new List<DriverWebResult>();
            _scrollRow = 0;
            _status = "正在联网查找驱动与信息…";
            _statusKind = "info";
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<DriverWebResult> found = OnlineWebSearch.SearchBing(q, 12);
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((Action)delegate
                    {
                        _searching = false;
                        _searched = true;
                        _results = found ?? new List<DriverWebResult>();
                        if (_results.Count > 0)
                        {
                            _status = "已找到 " + _results.Count + " 条联网结果 · 点击结果在浏览器打开";
                            _statusKind = "ok";
                        }
                        else
                        {
                            _status = "联网查询暂无结果或网络不可用，可点击「浏览器搜索」直接打开必应";
                            _statusKind = "err";
                        }
                        Invalidate();
                    });
                }
                catch { }
            });
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            _hits.Clear();
            _linkRects.Clear();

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
            DrawSummary(g);
            DrawSearchArea(g);
            GlassUi.DrawStatusFooter(g, W, H, _status, _statusKind, _fSmall);
        }

        private void DrawHeader(Graphics g)
        {
            RectangleF iconRect = new RectangleF(24f, 18f, 46f, 46f);
            using (GraphicsPath ip = GlassUi.Round(iconRect, 15f))
            using (LinearGradientBrush ib = new LinearGradientBrush(iconRect,
                Color.FromArgb(255, 37, 99, 235), Color.FromArgb(255, 6, 182, 212), 60f))
                g.FillPath(ib, ip);
            using (SolidBrush glyph = new SolidBrush(Color.White))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(string.IsNullOrEmpty(_spec.IconText) ? "驱" : _spec.IconText, _fH2, glyph, iconRect, sf);
            }
            DrawEllipsis(g, _spec.Title ?? "驱动与信息", _fTitle, Ink, new RectangleF(82f, 14f, W - 158f, 28f), StringAlignment.Near);
            DrawEllipsis(g, _spec.Subtitle ?? "", _fSub, Muted, new RectangleF(83f, 44f, W - 160f, 20f), StringAlignment.Near);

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

        private void DrawSummary(Graphics g)
        {
            RectangleF card = _summaryRect;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("驱动与信息摘要", _fH2, tb, new PointF(card.X + 18f, card.Y + 11f));
            DrawEllipsis(g, "官方入口 · 本地附件 · 联网结果", _fSmall, Color.FromArgb(228, 71, 85, 105),
                new RectangleF(card.X + 230f, card.Y + 13f, card.Width - 248f, 22f), StringAlignment.Far);

            float left = card.X + 18f;
            float right = card.Right - 18f;
            float y = card.Y + 42f;
            string[] lines = _spec.SummaryLines ?? new string[0];
            for (int i = 0; i < lines.Length && i < 6; i++)
            {
                if (string.IsNullOrEmpty(lines[i])) continue;
                DrawEllipsis(g, lines[i], _fSmall, SoftInk, new RectangleF(left, y, right - left, 19f), StringAlignment.Near);
                y += 21f;
            }

            if (_spec.Links != null && _spec.Links.Count > 0)
            {
                y += 4f;
                float x = left;
                float maxW = right - left;
                for (int i = 0; i < _spec.Links.Count; i++)
                {
                    DriverLinkItem it = _spec.Links[i];
                    if (it == null) continue;
                    string label = it.Label ?? "打开";
                    float tw = g.MeasureString(label, _fButton).Width;
                    float w = Math.Max(108f, Math.Min(188f, tw + 30f));
                    if (x + w > right && x > left) { x = left; y += 40f; }
                    if (w > maxW) w = maxW;
                    RectangleF br = new RectangleF(x, y, w, 32f);
                    string key = "link:" + i;
                    GlassUi.DrawGlassButton(g, br, label, _fButton, _hoverKey == key, _pressedKey == key, i == 0, false, true);
                    _hits[key] = br;
                    _linkRects.Add(br);
                    x += w + 8f;
                }
            }
        }

        private void DrawSearchArea(Graphics g)
        {
            RectangleF card = _searchRect;
            GlassUi.DrawGlassPanel(g, card, 18f, 172, 132, Color.White, true, 55, 7f);
            using (SolidBrush tb = new SolidBrush(Ink))
                g.DrawString("联网查找驱动与信息", _fH2, tb, new PointF(card.X + 18f, card.Y + 11f));

            // 搜索按钮
            RectangleF btn = new RectangleF(card.Right - 18f - 118f, card.Y + 8f, 118f, 30f);
            string btnText = _searching ? "正在查询…" : (_searched ? "重新联网查找" : "联网查找");
            if (btnText.Length > 6) btnText = _searching ? "正在查询…" : "重新查找";
            GlassUi.DrawGlassButton(g, btn, btnText, _fButton, _hoverKey == "search", _pressedKey == "search", true, false, !_searching);
            if (!_searching) _hits["search"] = btn;

            // 搜索词提示
            string qline = "关键词：" + (_spec.Query ?? "");
            DrawEllipsis(g, qline, _fSmall, Muted, new RectangleF(card.X + 18f, card.Y + 40f, card.Width - 52f, 18f), StringAlignment.Near);

            float listTop = card.Y + 62f;
            float listBottom = card.Bottom - 10f;
            RectangleF listRect = new RectangleF(card.X + 14f, listTop, card.Width - 28f, listBottom - listTop);

            if (_searching)
            {
                string dots = "·"; int dotCount = ((int)(_animClock / 0.45f)) % 3;
                if (dotCount >= 1) dots += "·"; if (dotCount >= 2) dots += "·";
                using (SolidBrush b = new SolidBrush(Muted))
                    g.DrawString("正在通过必应检索官方驱动、固件与说明" + dots, _fBody, b, new RectangleF(listRect.X + 4f, listRect.Y + 16f, listRect.Width - 8f, 60f));
                return;
            }

            if (_results == null || _results.Count == 0)
            {
                if (_searched)
                {
                    using (SolidBrush b = new SolidBrush(Muted))
                        g.DrawString("没有获取到联网结果", _fBody, b, new PointF(listRect.X + 4f, listRect.Y + 14f));
                    GlassUi.DrawWrappedNote(g, "可以点击上方「浏览器搜索」在必应中手动查看，或打开「驱动之家型号页 / 官方入口」查找对应型号的驱动与说明书。",
                        _fSmall, Muted, new RectangleF(listRect.X + 4f, listRect.Y + 42f, listRect.Width - 8f, 70f));
                }
                else
                {
                    GlassUi.DrawWrappedNote(g, _spec.SearchIntro ?? "", _fBody, Muted,
                        new RectangleF(listRect.X + 4f, listRect.Y + 8f, listRect.Width - 8f, listRect.Height - 12f));
                }
                return;
            }

            int visible = VisibleRows();
            int maxScroll = Math.Max(0, _results.Count - visible);
            if (_scrollRow > maxScroll) _scrollRow = maxScroll;
            if (_scrollRow < 0) _scrollRow = 0;

            GraphicsState state = g.Save();
            g.SetClip(listRect);
            for (int vi = 0; vi < visible; vi++)
            {
                int idx = _scrollRow + vi;
                if (idx >= _results.Count) break;
                DriverWebResult r = _results[idx];
                RectangleF row = new RectangleF(listRect.X, listRect.Y + vi * RowH, listRect.Width - 12f, RowH - 4f);
                string key = "result:" + idx;
                bool hov = _hoverKey == key || _pressedKey == key;
                using (GraphicsPath rp = GlassUi.Round(row, 10f))
                using (SolidBrush rb = new SolidBrush(Color.FromArgb(hov ? 175 : 118, 255, 255, 255)))
                    g.FillPath(rb, rp);
                if (hov)
                {
                    using (GraphicsPath rp = GlassUi.Round(row, 10f))
                    using (Pen bp = new Pen(Color.FromArgb(180, Accent), 1.2f))
                        g.DrawPath(bp, rp);
                }
                DrawEllipsis(g, r.Title, _fH3, SoftInk, new RectangleF(row.X + 10f, row.Y + 5f, row.Width - 20f, 20f), StringAlignment.Near);
                string sub = string.IsNullOrEmpty(r.Snippet)
                    ? (string.IsNullOrEmpty(r.Source) ? "点击在默认浏览器中打开该结果" : r.Source)
                    : ((string.IsNullOrEmpty(r.Source) ? "" : (r.Source + " · ")) + r.Snippet);
                DrawEllipsis(g, sub, _fSmall, Muted, new RectangleF(row.X + 10f, row.Y + 27f, row.Width - 20f, 18f), StringAlignment.Near);
                string hint = string.IsNullOrEmpty(r.Snippet) ? "点击在默认浏览器中打开该结果" : "点击打开搜索结果页";
                DrawEllipsis(g, hint, _fSmall, Color.FromArgb(210, AccentDeep), new RectangleF(row.X + 10f, row.Y + 43f, row.Width - 20f, 16f), StringAlignment.Near);
                _hits[key] = row;
            }
            g.Restore(state);

            // 滚动条与数量提示
            if (_results.Count > visible)
            {
                float trackX = listRect.Right - 5f;
                float trackTop = listRect.Y + 4f;
                float trackH = listRect.Height - 8f;
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(50, 71, 85, 105)))
                    g.FillRectangle(tb, trackX, trackTop, 3f, trackH);
                float thumbH = Math.Max(26f, trackH * visible / _results.Count);
                float thumbY = trackTop + (trackH - thumbH) * (_scrollRow / (float)Math.Max(1, _results.Count - visible));
                using (SolidBrush th = new SolidBrush(Color.FromArgb(160, Accent)))
                    g.FillRectangle(th, trackX, thumbY, 3f, thumbH);
                DrawEllipsis(g, "显示 " + (_scrollRow + 1) + "–" + Math.Min(_results.Count, _scrollRow + visible) + " / 共 " + _results.Count + " 条 · 滚轮浏览",
                    _fSmall, Muted, new RectangleF(card.X + 18f, card.Bottom - 22f, card.Width - 36f, 16f), StringAlignment.Far);
            }
        }

        private static void DrawEllipsis(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align)
        {
            if (text == null) text = "";
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = align;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush b = new SolidBrush(color))
                    g.DrawString(text, font, b, rect, sf);
            }
        }
    }
}