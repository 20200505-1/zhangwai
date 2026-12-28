using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

#if UIA_LYRICS
using System.Windows.Automation;
#endif

namespace PeripheralBattery
{
    /// <summary>v18.47.1：LxMine 播放状态快照（由主窗口 UI Automation 直接读取）。</summary>
    public sealed class LxMineMediaState
    {
        public bool Found;
        public bool PlayingKnown;
        public bool Playing;
        public string Title = "";
        public string Artist = "";
        public long PositionMs;
        public long DurationMs;
        // v18.49.0：LxMine 本地 lansync announce 提供的曲目身份/封面，用于与软件内完全一致的歌词与封面
        public bool FromAnnounce;
        public string Source = "";
        public string SongId = "";
        public string Mid = "";
        public string Hash = "";
        public string NumericId = "";
        public string CoverUrl = "";
    }

    /// <summary>
    /// v18.47.1：LxMine（洛雪音乐内核播放器，AppId com.lxlia.player）深度适配通道。
    /// LxMine 在部分页面切换或渲染进程重载后不会重新向 Windows SMTC 写入 metadata，导致系统媒体会话消失；
    /// 但它主窗口底部迷你播放条（dock-stack：seek / play-btn / dock-copy）始终存在。
    /// 这里通过 UI Automation 直接读取曲目、歌手、播放状态与进度，并调用其上一首/下一首/播放暂停按钮，
    /// 作为独立于 SMTC 的稳定备用通道。
    /// </summary>
    public static class LxMineBridge
    {
        public const string AppId = "com.lxlia.player";
        public const string AppLabel = "LxMine";

#if UIA_LYRICS
        private static readonly object _gate = new object();
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        private static IntPtr _hwnd;
        private static AutomationElement _root;
        private static AutomationElement _dock;
        private static DateTime _nextWindowTryUtc = DateTime.MinValue;
        private static readonly Regex TimeTextRx = new Regex(@"^\d{1,2}:\d{2}(:\d{2})?$", RegexOptions.Compiled);
        // v18.49.0：LxMine 内置 lansync HTTP 服务（优先 41300~41305）可实时返回当前曲目、进度、封面与音源 ID
        private const int AnnouncePreferredPort = 41300;
        private const int AnnouncePortCount = 6;
        private static int _announcePort;
        private static DateTime _nextAnnounceProbeUtc = DateTime.MinValue;
        private static DateTime _lastProcessCheckUtc = DateTime.MinValue;
        private static bool _lastProcessExists;

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        private static string DStr(IDictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return "";
            return v.ToString();
        }

        private static long DLong(IDictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return 0;
            try { return Convert.ToInt64(v, System.Globalization.CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        private static bool IsLxMineRunning()
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastProcessCheckUtc).TotalMilliseconds < 2000) return _lastProcessExists;
            _lastProcessCheckUtc = now;
            bool found = false;
            Process[] ps = null;
            try
            {
                ps = Process.GetProcessesByName("LxMine");
                found = ps != null && ps.Length > 0;
            }
            catch { found = false; }
            finally
            {
                if (ps != null)
                {
                    for (int i = 0; i < ps.Length; i++) { try { ps[i].Dispose(); } catch { } }
                }
            }
            _lastProcessExists = found;
            return found;
        }

        private static string PostAnnounce(int port, out bool reachable)
        {
            reachable = false;
            HttpWebResponse resp = null;
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/lxlia-sync/announce");
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.UserAgent = "ZhangwaiHub/18.68.2";
                req.Timeout = 450;
                req.ReadWriteTimeout = 450;
                req.KeepAlive = false;
                req.Proxy = null;
                byte[] body = Encoding.UTF8.GetBytes("{}");
                req.ContentLength = body.Length;
                using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
                resp = (HttpWebResponse)req.GetResponse();
                reachable = true;
                using (Stream rs = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(rs, Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException wex)
            {
                HttpWebResponse wr = wex.Response as HttpWebResponse;
                if (wr != null) { reachable = true; try { wr.Close(); } catch { } }
                return null;
            }
            catch { return null; }
            finally
            {
                try { if (resp != null) resp.Close(); } catch { }
            }
        }

        private static LxMineMediaState ParseAnnounce(string body)
        {
            try
            {
                IDictionary<string, object> root = Json.DeserializeObject(body) as IDictionary<string, object>;
                if (root == null) return null;
                string proto = DStr(root, "protocol");
                if (proto.IndexOf("lxlia", StringComparison.OrdinalIgnoreCase) < 0) return null;
                LxMineMediaState st = new LxMineMediaState();
                st.FromAnnounce = true;
                st.PlayingKnown = true;
                object pbObj;
                if (!root.TryGetValue("playback", out pbObj) || pbObj == null)
                {
                    st.Found = false;
                    return st;
                }
                IDictionary<string, object> pb = pbObj as IDictionary<string, object>;
                if (pb == null) { st.Found = false; return st; }
                string name = DStr(pb, "name").Trim();
                string singer = DStr(pb, "singer").Trim();
                string id = DStr(pb, "id").Trim();
                string source = DStr(pb, "source").Trim();
                if (name.Length == 0 || id.Length == 0 || source.Equals("local", StringComparison.OrdinalIgnoreCase))
                {
                    st.Found = false;
                    return st;
                }
                st.Found = true;
                st.Title = name;
                st.Artist = singer;
                st.Source = source;
                st.SongId = id;
                st.Mid = DStr(pb, "strMediaMid").Trim();
                st.Hash = DStr(pb, "hash").Trim();
                st.NumericId = DStr(pb, "songId").Trim();
                st.CoverUrl = DStr(pb, "coverUrl").Trim();
                st.DurationMs = Math.Max(0L, DLong(pb, "durationMs"));
                st.PositionMs = Math.Max(0L, DLong(pb, "positionMs"));
                if (st.DurationMs > 0 && st.PositionMs > st.DurationMs) st.PositionMs = st.DurationMs;
                object playingObj;
                st.Playing = pb.TryGetValue("playing", out playingObj) && playingObj is bool && (bool)playingObj;
                return st;
            }
            catch { return null; }
        }

        private static LxMineMediaState TryReadAnnounceLocked()
        {
            if (!IsLxMineRunning()) return null;
            int cached = _announcePort;
            if (cached > 0)
            {
                bool reachable;
                string body = PostAnnounce(cached, out reachable);
                if (reachable && !string.IsNullOrEmpty(body))
                {
                    LxMineMediaState st = ParseAnnounce(body);
                    if (st != null) return st;
                }
                _announcePort = 0;
            }
            if (DateTime.UtcNow < _nextAnnounceProbeUtc) return null;
            for (int i = 0; i < AnnouncePortCount; i++)
            {
                int port = AnnouncePreferredPort + i;
                if (port == cached) continue;
                bool reachable;
                string body = PostAnnounce(port, out reachable);
                if (!reachable || string.IsNullOrEmpty(body)) continue;
                LxMineMediaState st = ParseAnnounce(body);
                if (st == null) continue;
                _announcePort = port;
                return st;
            }
            _nextAnnounceProbeUtc = DateTime.UtcNow.AddMilliseconds(2600);
            return null;
        }

        private static IntPtr FindMainWindow()
        {
            Process[] ps = null;
            try
            {
                ps = Process.GetProcessesByName("LxMine");
                IntPtr best = IntPtr.Zero;
                for (int i = 0; i < ps.Length; i++)
                {
                    try
                    {
                        IntPtr h = ps[i].MainWindowHandle;
                        if (h == IntPtr.Zero || !IsWindow(h)) continue;
                        string title = ps[i].MainWindowTitle ?? "";
                        if (title.IndexOf("LxMine", StringComparison.OrdinalIgnoreCase) >= 0) return h;
                        if (best == IntPtr.Zero) best = h;
                    }
                    catch { }
                }
                return best;
            }
            catch { return IntPtr.Zero; }
            finally
            {
                if (ps != null)
                {
                    for (int i = 0; i < ps.Length; i++) { try { ps[i].Dispose(); } catch { } }
                }
            }
        }

        private static bool EnsureDockLocked(bool force)
        {
            if (_hwnd != IntPtr.Zero && !IsWindow(_hwnd))
            {
                _hwnd = IntPtr.Zero;
                _root = null;
                _dock = null;
            }
            if (!force && _dock != null)
            {
                try
                {
                    if ((_dock.Current.AutomationId ?? "") == "dock-stack") return true;
                }
                catch { }
                _dock = null;
            }
            if (force)
            {
                _dock = null;
                _root = null;
            }
            if (_hwnd == IntPtr.Zero)
            {
                if (DateTime.UtcNow < _nextWindowTryUtc) return false;
                _nextWindowTryUtc = DateTime.UtcNow.AddMilliseconds(700);
                _hwnd = FindMainWindow();
                if (_hwnd == IntPtr.Zero) return false;
                _root = null;
            }
            try
            {
                if (_root == null) _root = AutomationElement.FromHandle(_hwnd);
                if (_root == null) return false;
                AutomationElement seek = _root.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "seek"));
                if (seek == null)
                {
                    _root = null;
                    return false;
                }
                TreeWalker walker = TreeWalker.RawViewWalker;
                AutomationElement timeline = walker.GetParent(seek);
                AutomationElement dock = timeline != null ? walker.GetParent(timeline) : null;
                if (dock == null) { _root = null; return false; }
                string aid = "";
                try { aid = dock.Current.AutomationId ?? ""; } catch { }
                if (aid != "dock-stack") { _root = null; return false; }
                _dock = dock;
                return true;
            }
            catch
            {
                _root = null;
                _dock = null;
                return false;
            }
        }

        /// <summary>读取 LxMine 当前曲目/歌手/进度/播放状态；未运行或未加载曲目时返回 null 或 Found=false。</summary>
        /// <summary>
        /// v18.49.0：优先从 LxMine 本地 lansync announce 读取（毫秒级、实时进度，并带音源 ID 与封面 URL），
        /// 不可用时回退到主窗口 UI Automation 读取。
        /// </summary>
        public static LxMineMediaState ReadState()
        {
            lock (_gate)
            {
                LxMineMediaState ann = null;
                try { ann = TryReadAnnounceLocked(); }
                catch { ann = null; }
                if (ann != null) return ann;
                return ReadStateUiaLocked();
            }
        }

        private static LxMineMediaState ReadStateUiaLocked()
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (!EnsureDockLocked(attempt > 0)) return null;
                try
                {
                    AutomationElementCollection kids = _dock.FindAll(TreeScope.Descendants, Condition.TrueCondition);
                        double pos = -1, max = -1;
                        string playName = "";
                        string title = "", artist = "";
                        List<string> texts = new List<string>();
                        AutomationElement copy = null;
                        for (int i = 0; i < kids.Count; i++)
                        {
                            AutomationElement e = kids[i];
                            string aid = "";
                            try { aid = e.Current.AutomationId ?? ""; } catch { continue; }
                            if (aid == "seek")
                            {
                                try
                                {
                                    RangeValuePattern rp = e.GetCurrentPattern(RangeValuePattern.Pattern) as RangeValuePattern;
                                    if (rp != null)
                                    {
                                        pos = rp.Current.Value;
                                        max = rp.Current.Maximum;
                                    }
                                }
                                catch { }
                            }
                            else if (aid == "play-btn")
                            {
                                try { playName = e.Current.Name ?? ""; } catch { }
                            }
                            else if (aid == "dock-copy")
                            {
                                copy = e;
                            }
                        }
                        if (copy != null)
                        {
                            try
                            {
                                AutomationElementCollection ts = copy.FindAll(TreeScope.Children, Condition.TrueCondition);
                                for (int i = 0; i < ts.Count; i++)
                                {
                                    AutomationElement t = ts[i];
                                    try
                                    {
                                        if (t.Current.ControlType != ControlType.Text) continue;
                                        string n = (t.Current.Name ?? "").Trim();
                                        if (n.Length > 0) texts.Add(n);
                                    }
                                    catch { }
                                }
                            }
                            catch { }
                        }
                        if (texts.Count == 0)
                        {
                            // 兜底：播放条内除时间文本外的前两个文本即歌名、歌手
                            for (int i = 0; i < kids.Count; i++)
                            {
                                AutomationElement t = kids[i];
                                try
                                {
                                    if (t.Current.ControlType != ControlType.Text) continue;
                                    string n = (t.Current.Name ?? "").Trim();
                                    if (n.Length == 0 || TimeTextRx.IsMatch(n)) continue;
                                    texts.Add(n);
                                }
                                catch { }
                            }
                        }
                        if (texts.Count > 0) title = texts[0];
                        if (texts.Count > 1) artist = texts[1];

                        LxMineMediaState st = new LxMineMediaState();
                        bool hasTrack = title.Length > 0 && title != "尚未播放";
                        if (hasTrack && artist.IndexOf("选择歌曲", StringComparison.Ordinal) >= 0) artist = "";
                        st.Found = hasTrack;
                        st.Title = hasTrack ? title : "";
                        st.Artist = hasTrack ? artist : "";
                        if (playName.Length > 0)
                        {
                            st.PlayingKnown = true;
                            st.Playing = playName.IndexOf("暂停", StringComparison.Ordinal) >= 0;
                        }
                        if (hasTrack && pos >= 0 && max > 0)
                        {
                            st.PositionMs = (long)Math.Max(0.0, Math.Min(max, pos));
                            st.DurationMs = (long)max;
                        }
                        return st;
                    }
                    catch
                    {
                        _dock = null;
                        _root = null;
                    }
                }
            return null;
        }

        private static bool InvokeButtonLocked(string aid, string nameContains)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (!EnsureDockLocked(attempt > 0)) return false;
                try
                {
                    AutomationElementCollection kids = _dock.FindAll(TreeScope.Descendants, Condition.TrueCondition);
                    for (int i = 0; i < kids.Count; i++)
                    {
                        AutomationElement e = kids[i];
                        bool match = false;
                        try
                        {
                            if (!string.IsNullOrEmpty(aid))
                            {
                                match = (e.Current.AutomationId ?? "") == aid;
                            }
                            else if (!string.IsNullOrEmpty(nameContains))
                            {
                                match = e.Current.ControlType == ControlType.Button
                                    && (e.Current.Name ?? "").IndexOf(nameContains, StringComparison.Ordinal) >= 0;
                            }
                        }
                        catch { continue; }
                        if (!match) continue;
                        object pat;
                        try
                        {
                            if (e.TryGetCurrentPattern(InvokePattern.Pattern, out pat))
                            {
                                ((InvokePattern)pat).Invoke();
                                return true;
                            }
                        }
                        catch { }
                    }
                    return false;
                }
                catch
                {
                    _dock = null;
                    _root = null;
                }
            }
            return false;
        }

        /// <summary>调用 LxMine 播放条上的播放/暂停按钮。</summary>
        public static bool TryTogglePlayPause()
        {
            lock (_gate) { return InvokeButtonLocked("play-btn", null); }
        }

        /// <summary>调用 LxMine 播放条上的上一首/下一首按钮。</summary>
        public static bool TrySkipPrevious()
        {
            lock (_gate) { return InvokeButtonLocked(null, "上一首"); }
        }

        public static bool TrySkipNext()
        {
            lock (_gate) { return InvokeButtonLocked(null, "下一首"); }
        }

        /// <summary>通过 LxMine 进度滑块跳转到指定毫秒位置。</summary>
        public static bool TrySeek(long positionMs)
        {
            if (positionMs < 0) positionMs = 0;
            lock (_gate)
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    if (!EnsureDockLocked(attempt > 0)) return false;
                    try
                    {
                        AutomationElementCollection kids = _dock.FindAll(TreeScope.Descendants, Condition.TrueCondition);
                        for (int i = 0; i < kids.Count; i++)
                        {
                            AutomationElement e = kids[i];
                            try
                            {
                                if ((e.Current.AutomationId ?? "") != "seek") continue;
                                object pat;
                                if (!e.TryGetCurrentPattern(RangeValuePattern.Pattern, out pat)) return false;
                                RangeValuePattern rp = (RangeValuePattern)pat;
                                if (rp.Current.IsReadOnly) return false;
                                double min = rp.Current.Minimum;
                                double max = rp.Current.Maximum;
                                if (max <= min) return false;
                                double v = Math.Max(min, Math.Min(max, (double)positionMs));
                                rp.SetValue(v);
                                return true;
                            }
                            catch { }
                        }
                        return false;
                    }
                    catch
                    {
                        _dock = null;
                        _root = null;
                    }
                }
                return false;
            }
        }
#else
        public static LxMineMediaState ReadState() { return null; }
        public static bool TryTogglePlayPause() { return false; }
        public static bool TrySkipPrevious() { return false; }
        public static bool TrySkipNext() { return false; }
        public static bool TrySeek(long positionMs) { return false; }
#endif
    }
}