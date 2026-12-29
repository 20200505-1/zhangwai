using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

#if WINRT_MEDIA
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using System.Runtime.InteropServices.WindowsRuntime;
#endif
#if UIA_LYRICS
using System.Windows.Automation;
#endif

namespace PeripheralBattery
{
    // Windows Core Audio 会话峰值探测：当部分播放器（如 MoeKoe Music）的 SMTC 状态在暂停后
    // 没有及时刷新时，用实际音频峰值辅助修正“正在播放 / 已暂停”状态。
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, [MarshalAs(UnmanagedType.Interface)] out IMMDeviceCollection devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, [MarshalAs(UnmanagedType.Interface)] out IMMDevice device);
        int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.Interface)] out IMMDevice device);
        int RegisterEndpointNotificationCallback(IntPtr callback);
        int UnregisterEndpointNotificationCallback(IntPtr callback);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection
    {
        int GetCount(out int count);
        int Item(int index, [MarshalAs(UnmanagedType.Interface)] out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        int OpenPropertyStore(int access, out IntPtr store);
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        int GetState(out int state);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionManager2
    {
        int GetAudioSessionControl(IntPtr audioSessionGuid, int streamFlags, out IntPtr control);
        int GetSimpleAudioVolume(IntPtr audioSessionGuid, int streamFlags, out IntPtr volume);
        int GetSessionEnumerator([MarshalAs(UnmanagedType.Interface)] out IAudioSessionEnumerator enumerator);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionEnumerator
    {
        int GetCount(out int count);
        int GetSession(int index, [MarshalAs(UnmanagedType.Interface)] out IAudioSessionControl2 session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionControl2
    {
        int GetState(out int state);
        int GetDisplayName(out IntPtr name);
        int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid context);
        int GetIconPath(out IntPtr path);
        int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid context);
        int GetGroupingParam(out Guid groupingId);
        int SetGroupingParam(ref Guid groupingId, ref Guid context);
        int RegisterAudioSessionNotification(IntPtr callback);
        int UnregisterAudioSessionNotification(IntPtr callback);
        int GetSessionIdentifier(out IntPtr id);
        int GetSessionInstanceIdentifier(out IntPtr id);
        int GetProcessId(out uint pid);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioMeterInformation
    {
        int GetPeakValue(out float peak);
        int GetMeteringChannelCount(out int count);
        int GetChannelsPeakValues(int count, [Out] float[] peaks);
        int QueryHardwareSupport(out int mask);
    }

    internal static class AudioActivityProbe
    {
        private const int eRender = 0;
        private const int DEVICE_STATE_ACTIVE = 1;

        private static void Release(object obj)
        {
            try { if (obj != null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj); }
            catch { }
        }

        /// <summary>检查指定进程名（同名的多进程，如 Electron 子进程）在所有活动播放设备上的音频会话是否存在与峰值。</summary>
        public static void ProbeProcess(string processName, out bool sessionFound, out float peak)
        {
            sessionFound = false;
            peak = 0f;
            if (string.IsNullOrEmpty(processName)) return;
            IMMDeviceEnumerator enumerator = null;
            IMMDeviceCollection devices = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                if (enumerator.EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, out devices) != 0 || devices == null) return;
                int deviceCount = 0;
                if (devices.GetCount(out deviceCount) != 0) return;

                Dictionary<int, bool> pids = new Dictionary<int, bool>();
                try
                {
                    Process[] procs = Process.GetProcessesByName(processName);
                    for (int i = 0; i < procs.Length; i++)
                    {
                        try { pids[procs[i].Id] = true; } catch { }
                        try { procs[i].Dispose(); } catch { }
                    }
                }
                catch { }
                if (pids.Count == 0) return;

                for (int d = 0; d < deviceCount; d++)
                {
                    IMMDevice device = null;
                    object mgrObj = null;
                    IAudioSessionEnumerator sessions = null;
                    try
                    {
                        if (devices.Item(d, out device) != 0 || device == null) continue;
                        Guid iid = typeof(IAudioSessionManager2).GUID;
                        if (device.Activate(ref iid, 23, IntPtr.Zero, out mgrObj) != 0 || mgrObj == null) continue;
                        IAudioSessionManager2 mgr = (IAudioSessionManager2)mgrObj;
                        if (mgr.GetSessionEnumerator(out sessions) != 0 || sessions == null) continue;
                        int sessionCount = 0;
                        if (sessions.GetCount(out sessionCount) != 0) continue;
                        for (int i = 0; i < sessionCount; i++)
                        {
                            IAudioSessionControl2 sc = null;
                            try
                            {
                                if (sessions.GetSession(i, out sc) != 0 || sc == null) continue;
                                uint pid = 0;
                                if (sc.GetProcessId(out pid) != 0 || !pids.ContainsKey(unchecked((int)pid))) continue;
                                int state = 0;
                                sc.GetState(out state);
                                if (state == 2) continue; // AudioSessionStateExpired
                                sessionFound = true;
                                try
                                {
                                    IAudioMeterInformation meter = sc as IAudioMeterInformation;
                                    if (meter != null)
                                    {
                                        float pk = 0f;
                                        if (meter.GetPeakValue(out pk) == 0 && pk > peak) peak = pk;
                                    }
                                }
                                catch { }
                            }
                            catch { }
                            finally { Release(sc); }
                        }
                    }
                    catch { }
                    finally
                    {
                        Release(sessions);
                        Release(mgrObj);
                        Release(device);
                    }
                }
            }
            catch { }
            finally
            {
                Release(devices);
                Release(enumerator);
            }
        }
    }

    /// <summary>
    /// v18.44.6：任务栏播放状态快照（不可变，后台媒体监听线程整体替换引用，界面线程直接读取）。
    /// </summary>
    public sealed class TaskbarMediaSnapshot
    {
        public readonly bool LyricsOpen;
        public readonly string LyricsAppName;
        public readonly bool HasSession;
        public readonly bool Playing;
        public readonly string Title;
        public readonly string Artist;
        public readonly string AppId;
        public readonly long PositionMs;
        public readonly long DurationMs;
        public readonly long CapturedUtcTicks;
        // v18.49.0：LxMine 曲目身份信息（通过 lansync announce 获取），任务栏歌词据此对齐软件内同源歌词与封面
        public readonly string LxSource;
        public readonly string LxId;
        public readonly string LxMid;
        public readonly string LxHash;
        public readonly string LxNumericId;
        public readonly string LxCoverUrl;
        // v18.73：SMTC 媒体会话自带的专辑封面（QQ 音乐 / 网易云 / 酷狗 / 酷我 / 汽水等 Windows 10+ 播放器通用），优先于在线歌词库封面使用
        public readonly byte[] Artwork;

        public TaskbarMediaSnapshot(bool lyricsOpen, string lyricsAppName, bool hasSession, bool playing,
            string title, string artist, string appId, long positionMs, long durationMs)
            : this(lyricsOpen, lyricsAppName, hasSession, playing, title, artist, appId, positionMs, durationMs,
                "", "", "", "", "", "", null)
        {
        }

        public TaskbarMediaSnapshot(bool lyricsOpen, string lyricsAppName, bool hasSession, bool playing,
            string title, string artist, string appId, long positionMs, long durationMs,
            string lxSource, string lxId, string lxMid, string lxHash, string lxNumericId, string lxCoverUrl)
            : this(lyricsOpen, lyricsAppName, hasSession, playing, title, artist, appId, positionMs, durationMs,
                lxSource, lxId, lxMid, lxHash, lxNumericId, lxCoverUrl, null)
        {
        }

        public TaskbarMediaSnapshot(bool lyricsOpen, string lyricsAppName, bool hasSession, bool playing,
            string title, string artist, string appId, long positionMs, long durationMs,
            string lxSource, string lxId, string lxMid, string lxHash, string lxNumericId, string lxCoverUrl,
            byte[] artwork)
        {
            LyricsOpen = lyricsOpen;
            LyricsAppName = lyricsAppName ?? "";
            HasSession = hasSession;
            Playing = playing;
            Title = title ?? "";
            Artist = artist ?? "";
            AppId = appId ?? "";
            PositionMs = positionMs < 0 ? 0 : positionMs;
            DurationMs = durationMs < 0 ? 0 : durationMs;
            LxSource = lxSource ?? "";
            LxId = lxId ?? "";
            LxMid = lxMid ?? "";
            LxHash = lxHash ?? "";
            LxNumericId = lxNumericId ?? "";
            LxCoverUrl = lxCoverUrl ?? "";
            Artwork = artwork;
            CapturedUtcTicks = DateTime.UtcNow.Ticks;
        }

        public static TaskbarMediaSnapshot Empty
        {
            get { return new TaskbarMediaSnapshot(false, "", false, false, "", "", "", 0, 0); }
        }
    }

    /// <summary>
    /// v18.44.6：识别「桌面歌词」窗口是否打开；打开时在后台读取 Windows 媒体会话（SMTC）的
    /// 当前曲目、歌手、播放/暂停状态与进度，供任务栏电量条展示实时播放状态。
    /// 支持 MoeKoe Music 桌面歌词窗口以及标题含「桌面歌词 / Desktop Lyrics」的其他歌词窗口。
    /// </summary>
    public static class TaskbarMediaMonitor
    {
        private static readonly object _initGate = new object();
        private static bool _started;
        private static volatile TaskbarMediaSnapshot _snapshot = TaskbarMediaSnapshot.Empty;
        private static volatile object _targetSession;
        private static volatile string _lyricLine = "";
        private static long _lyricsHwndBits;
        private static volatile bool _lyricsIsMoeKoe;
        private static int _mediaGeneration;
        private static volatile bool _enabled = true;
        private static volatile bool _lxmineActive;
        private static readonly Dictionary<int, string> _procNameCache = new Dictionary<int, string>();

        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const long WS_CAPTION = 0x00C00000L;
        private const long WS_EX_TOPMOST = 0x00000008L;
        private const long WS_EX_LAYERED = 0x00080000L;

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassNameW(IntPtr hWnd, StringBuilder sb, int maxCount);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder sb, int maxCount);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int index);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong32(IntPtr hWnd, int index);
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        public static TaskbarMediaSnapshot Snapshot
        {
            get
            {
                EnsureStarted();
                return _snapshot;
            }
        }

        /// <summary>当前桌面歌词窗口正在显示的歌词行（由 UI Automation 读取；不可用时为空）。</summary>
        public static string CurrentLyricLine
        {
            get { return _lyricLine ?? ""; }
        }

        /// <summary>v18.45：设置页开关。关闭后任务栏立即隐藏媒体段，并让两个后台线程进入空转休眠，不再轮询窗口/会话。</summary>
        public static void SetEnabled(bool on)
        {
            if (_enabled == on) return;
            _enabled = on;
            if (!on)
            {
                Interlocked.Exchange(ref _lyricsHwndBits, 0L);
                _lyricsIsMoeKoe = false;
                _targetSession = null;
                _lxmineActive = false;
                _lyricLine = "";
                _mkCur = "";
                _mkNext = "";
                _snapshot = TaskbarMediaSnapshot.Empty;
            }
        }

        public static void EnsureStarted()
        {
            if (_started) return;
            lock (_initGate)
            {
                if (_started) return;
                _started = true;
                Thread t = new Thread(MonitorLoop);
                t.IsBackground = true;
                t.Name = "ZhangwaiTaskbarMedia";
                try { t.SetApartmentState(ApartmentState.MTA); } catch { }
                t.Start();
                // v18.68.7：v18.45.1 起已不再读取桌面歌词文本（_lyricsHwndBits 恒为 0），
                // LyricsReaderLoop 线程只会每 300ms 空转唤醒，这里不再启动，减少一个常驻后台线程与空闲唤醒。
            }
        }

        private sealed class LyricLineInfo
        {
            public string Text;
            public double X, Y, W, H;
            public int Layers;
        }

        private static string _mkCur = "";
        private static string _mkNext = "";
        private static int _lyricGenSeen;
        private static string[] _staleLyrics = new string[0];
        private static long _staleLyricsUntilTicks;

        private static void LyricsReaderLoop()
        {
            while (true)
            {
                if (!_enabled)
                {
                    _lyricLine = "";
                    _mkCur = "";
                    _mkNext = "";
                    _staleLyrics = new string[0];
                    Thread.Sleep(600);
                    continue;
                }
                long bits = Interlocked.Read(ref _lyricsHwndBits);
                if (bits == 0)
                {
                    _lyricLine = "";
                    _mkCur = "";
                    _mkNext = "";
                    _staleLyrics = new string[0];
                    _lyricGenSeen = Volatile.Read(ref _mediaGeneration);
                    Thread.Sleep(300);
                    continue;
                }
                bool isMoe = _lyricsIsMoeKoe;
                int gen = Volatile.Read(ref _mediaGeneration);
                if (gen != _lyricGenSeen)
                {
                    // 切歌 / 切换媒体会话：立即清空旧歌词缓存，并暂时忽略歌词窗口里残留的上一首歌词
                    _lyricGenSeen = gen;
                    List<string> stale = new List<string>();
                    if (_mkCur.Length > 0) stale.Add(_mkCur);
                    if (_mkNext.Length > 0) stale.Add(_mkNext);
                    _staleLyrics = stale.ToArray();
                    _staleLyricsUntilTicks = DateTime.UtcNow.AddSeconds(3).Ticks;
                    _mkCur = "";
                    _mkNext = "";
                    _lyricLine = "";
                }
                string line = ReadCurrentLyricLine(new IntPtr(bits), isMoe);
                if (line != null)
                {
                    if (line.Length > 0 && IsStaleLyric(line))
                    {
                        // MoeKoe 切歌后歌词窗口可能短暂仍显示上一首的句子：这段时间回退显示「曲名 - 歌手」
                        _lyricLine = "";
                    }
                    else
                    {
                        if (line.Length > 0) _staleLyrics = new string[0];
                        _lyricLine = line;
                    }
                }
                int sleep = 110;
                TaskbarMediaSnapshot snap = _snapshot;
                if (snap == null || !snap.HasSession) sleep = 300;
                else if (!snap.Playing) sleep = 320;
                Thread.Sleep(sleep);
            }
        }

        private static bool IsStaleLyric(string line)
        {
            string[] stale = _staleLyrics;
            if (stale == null || stale.Length == 0) return false;
            if (DateTime.UtcNow.Ticks > _staleLyricsUntilTicks)
            {
                _staleLyrics = new string[0];
                return false;
            }
            for (int i = 0; i < stale.Length; i++)
                if (string.Equals(stale[i], line, StringComparison.Ordinal)) return true;
            return false;
        }

#if UIA_LYRICS
        private static AutomationElement FindLyricsLineGroup(AutomationElement textElement)
        {
            try
            {
                AutomationElement p = TreeWalker.RawViewWalker.GetParent(textElement);
                int depth = 0;
                while (p != null && depth < 12)
                {
                    string cls = "";
                    try { cls = p.Current.ClassName ?? ""; } catch { }
                    if (cls == "lyrics-line") return p;
                    if (cls == "lyrics-container") return null;
                    p = TreeWalker.RawViewWalker.GetParent(p);
                    depth++;
                }
            }
            catch { }
            return null;
        }
#endif

        private static string ReadCurrentLyricLine(IntPtr hWnd, bool isMoeKoe)
        {
#if UIA_LYRICS
            try
            {
                AutomationElement root = AutomationElement.FromHandle(hWnd);
                if (root == null) return "";
                if (isMoeKoe) return ReadMoeKoeLyricLine(root, hWnd);
                return ReadGenericLyricLine(root, hWnd);
            }
            catch { return null; }
#else
            return "";
#endif
        }

#if UIA_LYRICS
        // MoeKoe 桌面歌词每次显示两行：当前行 + 下一行（或当前行的翻译）。
        // 关键点：MoeKoe 会交替把当前行放在上面/下面（偶数行在上、奇数行在下），
        // 直接取最上面一行会有一半时间拿到“下一句”。这里用 PrintWindow 单独渲染歌词窗口（黑色背景），
        // 按“当前行有彩色高亮进度、下一行是灰色”的规则判断哪一行正在演唱；
        // 若颜色信息暂不可用（如自定义成灰色高亮），则按上一帧的当前/下一行做连续推断。
        private static string ReadMoeKoeLyricLine(AutomationElement root, IntPtr hWnd)
        {
            Condition tc = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
            AutomationElementCollection col = root.FindAll(TreeScope.Descendants, tc);
            if (col == null || col.Count == 0) return "";
            List<AutomationElement> groups = new List<AutomationElement>();
            List<List<string>> names = new List<List<string>>();
            foreach (AutomationElement e in col)
            {
                try
                {
                    string nm = (e.Current.Name ?? "").Trim();
                    if (nm.Length == 0 || IsGlyphOnlyText(nm)) continue;
                    AutomationElement g = FindLyricsLineGroup(e);
                    if (g == null) continue; // 过滤悬浮控制条上的图标文字
                    int idx = -1;
                    for (int k = 0; k < groups.Count; k++)
                    {
                        try { if (groups[k].Equals(g)) { idx = k; break; } } catch { }
                    }
                    if (idx < 0)
                    {
                        groups.Add(g);
                        names.Add(new List<string>());
                        idx = groups.Count - 1;
                    }
                    names[idx].Add(NormalizeLyricText(nm));
                }
                catch { }
            }
            if (groups.Count == 0)
            {
                _mkCur = "";
                _mkNext = "";
                return "";
            }
            List<LyricLineInfo> lines = new List<LyricLineInfo>();
            for (int k = 0; k < groups.Count; k++)
            {
                try
                {
                    System.Windows.Rect r = groups[k].Current.BoundingRectangle;
                    if (r.IsEmpty || r.Width < 2.0 || r.Height < 2.0) continue;
                    if (names[k].Count == 0) continue;
                    LyricLineInfo li = new LyricLineInfo();
                    li.Text = names[k][0];
                    li.X = r.X; li.Y = r.Y; li.W = r.Width; li.H = r.Height;
                    li.Layers = names[k].Count;
                    lines.Add(li);
                }
                catch { }
            }
            if (lines.Count == 0)
            {
                _mkCur = "";
                _mkNext = "";
                return "";
            }
            lines.Sort(delegate(LyricLineInfo a, LyricLineInfo b) { return a.Y.CompareTo(b.Y); });
            if (lines.Count == 1)
            {
                _mkCur = lines[0].Text;
                _mkNext = "";
                return lines[0].Text;
            }
            LyricLineInfo top = lines[0];
            LyricLineInfo bottom = lines[1];
            // 当前行带翻译时：翻译行只有默认颜色一层（1 个 Text 元素），当前行在上面且有两层
            if (bottom.Layers == 1 && top.Layers >= 2)
            {
                _mkCur = top.Text;
                _mkNext = "";
                return top.Text;
            }
            int topChroma, botChroma;
            bool measured = MeasureLineChroma(hWnd, top, bottom, out topChroma, out botChroma);
            LyricLineInfo cur = null;
            if (measured)
            {
                bool topColored = topChroma >= 45;
                bool botColored = botChroma >= 45;
                if (topColored && !botColored) cur = top;
                else if (botColored && !topColored) cur = bottom;
                else if (topColored && botColored)
                {
                    if (topChroma > botChroma * 2) cur = top;
                    else if (botChroma > topChroma * 2) cur = bottom;
                }
            }
            if (cur == null) cur = PickMoeKoeByContinuity(top, bottom);
            _mkCur = cur.Text;
            _mkNext = top == cur ? bottom.Text : top.Text;
            return cur.Text;
        }

        private static LyricLineInfo PickMoeKoeByContinuity(LyricLineInfo top, LyricLineInfo bottom)
        {
            if (_mkCur.Length > 0)
            {
                if (top.Text == _mkCur) return top;
                if (bottom.Text == _mkCur) return bottom;
            }
            if (_mkNext.Length > 0)
            {
                if (top.Text == _mkNext) return top;
                if (bottom.Text == _mkNext) return bottom;
            }
            return top;
        }

        private static bool MeasureLineChroma(IntPtr hWnd, LyricLineInfo top, LyricLineInfo bottom,
            out int topChroma, out int botChroma)
        {
            topChroma = 0;
            botChroma = 0;
            RECT wr;
            if (!GetWindowRect(hWnd, out wr)) return false;
            int ww = wr.Right - wr.Left;
            int wh = wr.Bottom - wr.Top;
            if (ww <= 0 || wh <= 0 || ww > 4096 || wh > 1200) return false;
            try
            {
                using (Bitmap bmp = new Bitmap(ww, wh, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        IntPtr hdc = g.GetHdc();
                        bool ok = false;
                        try { ok = PrintWindow(hWnd, hdc, 2); }
                        finally { g.ReleaseHdc(hdc); }
                        if (!ok) return false;
                    }
                    BitmapData data = bmp.LockBits(new Rectangle(0, 0, ww, wh), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        byte[] buf = new byte[data.Stride * wh];
                        Marshal.Copy(data.Scan0, buf, 0, buf.Length);
                        topChroma = CountChromaPixels(buf, data.Stride, ww, wh, top, wr);
                        botChroma = CountChromaPixels(buf, data.Stride, ww, wh, bottom, wr);
                    }
                    finally { bmp.UnlockBits(data); }
                }
                return true;
            }
            catch { return false; }
        }

        private static int CountChromaPixels(byte[] buf, int stride, int ww, int wh, LyricLineInfo line, RECT wr)
        {
            int x0 = Math.Max(0, (int)line.X - wr.Left);
            int y0 = Math.Max(0, (int)line.Y - wr.Top);
            int x1 = Math.Min(ww, (int)(line.X + line.W) - wr.Left);
            int y1 = Math.Min(wh, (int)(line.Y + line.H) - wr.Top);
            int count = 0;
            for (int y = y0; y < y1; y++)
            {
                int row = y * stride;
                for (int x = x0; x < x1; x++)
                {
                    int o = row + x * 4;
                    int b = buf[o];
                    int g = buf[o + 1];
                    int r = buf[o + 2];
                    int mx = Math.Max(r, Math.Max(g, b));
                    int mn = Math.Min(r, Math.Min(g, b));
                    if (mx - mn >= 35 && mx >= 90) count++;
                }
            }
            return count;
        }

        private static bool IsInsideInteractiveChrome(AutomationElement e)
        {
            try
            {
                AutomationElement p = TreeWalker.ControlViewWalker.GetParent(e);
                int depth = 0;
                while (p != null && depth < 8)
                {
                    ControlType ct = p.Current.ControlType;
                    if (ct == ControlType.Button || ct == ControlType.Hyperlink || ct == ControlType.Edit
                        || ct == ControlType.CheckBox || ct == ControlType.RadioButton || ct == ControlType.MenuItem
                        || ct == ControlType.TabItem || ct == ControlType.ComboBox || ct == ControlType.Slider)
                        return true;
                    p = TreeWalker.ControlViewWalker.GetParent(p);
                    depth++;
                }
            }
            catch { }
            return false;
        }

        // v18.45：非 MoeKoe 桌面歌词的通用读取——
        // 1) 收集所有可见文本行，过滤图标字符与按钮/菜单等控件文字（播放控制条、右键菜单）；
        // 2) 按 Y 坐标归并同一行（部分平台把一行歌词拆成多个 Text 片段）；
        // 3) 多行时用 PrintWindow 像素饱和度判断哪一行是当前高亮行：若只有下面一行带主题色则取下面一行，
        //    否则默认取最上面一行（QQ音乐/网易云/酷狗/酷我 等常见布局当前行在上、下一行在下）。
        private static string ReadGenericLyricLine(AutomationElement root, IntPtr hWnd)
        {
            Condition cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
            AutomationElementCollection col = root.FindAll(TreeScope.Descendants, cond);
            if (col == null || col.Count == 0) return null;
            List<LyricLineInfo> lines = new List<LyricLineInfo>();
            foreach (AutomationElement e in col)
            {
                try
                {
                    string name = (e.Current.Name ?? "").Trim();
                    if (name.Length == 0 || IsGlyphOnlyText(name)) continue;
                    if (IsInsideInteractiveChrome(e)) continue;
                    System.Windows.Rect r = e.Current.BoundingRectangle;
                    if (r.IsEmpty || r.Width < 2.0 || r.Height < 2.0) continue;
                    string norm = NormalizeLyricText(name);
                    if (norm.Length == 0) continue;
                    LyricLineInfo hit = null;
                    for (int i = 0; i < lines.Count; i++)
                    {
                        if (Math.Abs(lines[i].Y - r.Top) <= Math.Max(6.0, r.Height * 0.35))
                        {
                            hit = lines[i];
                            break;
                        }
                    }
                    if (hit == null)
                    {
                        LyricLineInfo li = new LyricLineInfo();
                        li.Text = norm;
                        li.X = r.Left; li.Y = r.Top; li.W = r.Width; li.H = r.Height;
                        lines.Add(li);
                    }
                    else
                    {
                        // 同一行多个文本片段：保留更完整/更宽的那个
                        if (norm.Length > hit.Text.Length || (norm.Length == hit.Text.Length && r.Width > hit.W))
                        {
                            hit.Text = norm;
                            hit.X = r.Left; hit.W = r.Width;
                        }
                        if (r.Top < hit.Y) hit.Y = r.Top;
                        if (r.Height > hit.H) hit.H = r.Height;
                    }
                }
                catch { }
            }
            if (lines.Count == 0) return "";
            lines.Sort(delegate(LyricLineInfo a, LyricLineInfo b)
            {
                int c = a.Y.CompareTo(b.Y);
                if (c != 0) return c;
                return a.X.CompareTo(b.X);
            });
            LyricLineInfo chosen = lines[0];
            if (lines.Count >= 2)
            {
                LyricLineInfo top = lines[0];
                LyricLineInfo second = lines[1];
                int topChroma = 0, bibChroma = 0;
                bool measured = MeasureLineChroma(hWnd, top, second, out topChroma, out bibChroma);
                if (measured)
                {
                    bool topColored = topChroma >= 45;
                    bool botColored = bibChroma >= 45;
                    if (botColored && !topColored) chosen = second;
                    else if (botColored && topColored && bibChroma > topChroma * 2) chosen = second;
                }
            }
            return NormalizeLyricText(chosen.Text);
        }
#endif

        private static bool IsGlyphOnlyText(string s)
        {
            if (string.IsNullOrEmpty(s)) return true;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (!(char.IsSurrogate(c) || c == ' ' || c == '\t' || (c >= '\uE000' && c <= '\uF8FF') || c == '\uFE0F' || c == '\u200B')) return false;
            }
            return true;
        }

        private static string NormalizeLyricText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
            s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<=[\u3400-\u9FFF])\s+(?=[\u3400-\u9FFF])", "");
            return s;
        }

        /// <summary>点击任务栏播放状态时切换当前媒体会话播放/暂停；无会话时回退标准媒体键。</summary>
        public static bool TryTogglePlayPause()
        {
            // v18.47.1：LxMine 通过 UI Automation 直控其播放条按钮（不依赖可能消失的 SMTC 会话）
            if (_lxmineActive && LxMineBridge.TryTogglePlayPause()) return true;
            object obj = _targetSession;
            if (obj != null)
            {
#if WINRT_MEDIA
                try
                {
                    GlobalSystemMediaTransportControlsSession s = obj as GlobalSystemMediaTransportControlsSession;
                    if (s != null)
                    {
                        IAsyncOperation<bool> op = s.TryTogglePlayPauseAsync();
                        if (op != null)
                        {
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                try
                                {
                                    // v18.73：QQ 音乐等平台偶发 SMTC 命令返回 false，此时回退标准媒体键，保证按钮有响应
                                    bool ok = WaitOp(op, 500);
                                    if (!ok) { string err2; MediaTransport.TrySend(MediaCommand.PlayPause, out err2); }
                                }
                                catch { }
                            });
                            return true;
                        }
                    }
                }
                catch { }
#endif
            }
            string err;
            return MediaTransport.TrySend(MediaCommand.PlayPause, out err);
        }

        /// <summary>v18.46：任务栏歌词操作——上一曲（优先 SMTC 会话，失败回退标准媒体键）。</summary>
        public static bool TrySkipPrevious()
        {
            if (_lxmineActive && LxMineBridge.TrySkipPrevious()) return true;
            object obj = _targetSession;
            if (obj != null)
            {
#if WINRT_MEDIA
                try
                {
                    GlobalSystemMediaTransportControlsSession s = obj as GlobalSystemMediaTransportControlsSession;
                    if (s != null)
                    {
                        IAsyncOperation<bool> op = s.TrySkipPreviousAsync();
                        if (op != null)
                        {
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                try
                                {
                                    bool ok = WaitOp(op, 500);
                                    if (!ok) { string err2; MediaTransport.TrySend(MediaCommand.Previous, out err2); }
                                }
                                catch { }
                            });
                            return true;
                        }
                    }
                }
                catch { }
#endif
            }
            string err;
            return MediaTransport.TrySend(MediaCommand.Previous, out err);
        }

        /// <summary>v18.46：任务栏歌词操作——下一曲。</summary>
        public static bool TrySkipNext()
        {
            if (_lxmineActive && LxMineBridge.TrySkipNext()) return true;
            object obj = _targetSession;
            if (obj != null)
            {
#if WINRT_MEDIA
                try
                {
                    GlobalSystemMediaTransportControlsSession s = obj as GlobalSystemMediaTransportControlsSession;
                    if (s != null)
                    {
                        IAsyncOperation<bool> op = s.TrySkipNextAsync();
                        if (op != null)
                        {
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                try
                                {
                                    bool ok = WaitOp(op, 500);
                                    if (!ok) { string err2; MediaTransport.TrySend(MediaCommand.Next, out err2); }
                                }
                                catch { }
                            });
                            return true;
                        }
                    }
                }
                catch { }
#endif
            }
            string err;
            return MediaTransport.TrySend(MediaCommand.Next, out err);
        }

        /// <summary>v18.46：任务栏歌词进度条点击/拖动——跳转到指定毫秒位置。</summary>
        public static bool TrySeek(long positionMs)
        {
            if (positionMs < 0) positionMs = 0;
            if (_lxmineActive && LxMineBridge.TrySeek(positionMs)) return true;
            object obj = _targetSession;
            if (obj == null) return false;
#if WINRT_MEDIA
            try
            {
                GlobalSystemMediaTransportControlsSession s = obj as GlobalSystemMediaTransportControlsSession;
                if (s == null) return false;
                long startTicks = 0;
                try
                {
                    GlobalSystemMediaTransportControlsSessionTimelineProperties tl = s.GetTimelineProperties();
                    if (tl != null) startTicks = tl.StartTime.Ticks;
                }
                catch { }
                IAsyncOperation<bool> op = s.TryChangePlaybackPositionAsync(startTicks + positionMs * 10000L);
                if (op != null)
                {
                    ThreadPool.QueueUserWorkItem(delegate { try { WaitOp(op, 800); } catch { } });
                    return true;
                }
            }
            catch { }
#endif
            return false;
        }

        /// <summary>v18.46：尝试将当前音乐平台主窗口切到前台（点击任务栏歌词的封面/歌曲信息时使用）。</summary>
        public static bool TryActivateCurrentPlayer()
        {
            try
            {
                TaskbarMediaSnapshot snap = _snapshot ?? TaskbarMediaSnapshot.Empty;
                string key = MusicAppKey(snap.AppId ?? "");
                string[] names;
                switch (key)
                {
                    case "moekoe": names = new[] { "MoeKoe Music", "MoeKoeMusic" }; break;
                    case "cloudmusic": names = new[] { "cloudmusic", "CloudMusic" }; break;
                    case "qqmusic": names = new[] { "QQMusic", "QQMusicClient", "QQMusicMini" }; break;
                    case "kugou": names = new[] { "KuGou", "kugou" }; break;
                    case "kwmusic": names = new[] { "kwmusic", "KwMusic" }; break;
                    case "sodamusic": names = new[] { "SodaMusic", "sodamusic" }; break;
                    case "migu": names = new[] { "MiguMusic", "migu" }; break;
                    case "spotify": names = new[] { "Spotify" }; break;
                    case "applemusic": names = new[] { "AppleMusic", "Apple Music" }; break;
                    case "itunes": names = new[] { "iTunes" }; break;
                    case "lyricify": names = new[] { "Lyricify" }; break;
                    case "lxmusic": names = new[] { "lx-music-desktop", "LX Music", "LxMine" }; break;
                    case "lxmine": names = new[] { "LxMine", "lx-music-desktop", "LX Music" }; break;
                    case "listen1": names = new[] { "Listen1" }; break;
                    case "yesplaymusic": names = new[] { "YesPlayMusic" }; break;
                    case "foobar2000": names = new[] { "foobar2000" }; break;
                    case "musicbee": names = new[] { "MusicBee" }; break;
                    case "aimp": names = new[] { "AIMP" }; break;
                    default: names = new string[0]; break;
                }
                // v18.73：兼容 QQ 音乐等平台的多进程结构——主进程 MainWindowHandle 可能为零，逐个进程查找后
                // 再回退到枚举该平台所有顶层可见窗口（取标题栏/面积最大的主窗口）并还原显示到前台。
                System.Collections.Generic.List<int> targetPids = new System.Collections.Generic.List<int>();
                for (int i = 0; i < names.Length; i++)
                {
                    System.Diagnostics.Process[] ps = System.Diagnostics.Process.GetProcessesByName(names[i]);
                    for (int j = 0; j < ps.Length; j++)
                    {
                        try
                        {
                            targetPids.Add(ps[j].Id);
                            IntPtr h = ps[j].MainWindowHandle;
                            if (h != IntPtr.Zero)
                            {
                                ShowWindow(h, 9);
                                SetForegroundWindow(h);
                                return true;
                            }
                        }
                        catch { }
                        finally { try { ps[j].Dispose(); } catch { } }
                    }
                }
                if (targetPids.Count > 0)
                {
                    IntPtr found = IntPtr.Zero;
                    int foundArea = 0;
                    EnumWindows(delegate(IntPtr h, IntPtr lParam)
                    {
                        try
                        {
                            if (!IsWindowVisible(h)) return true;
                            uint pid;
                            GetWindowThreadProcessId(h, out pid);
                            if (!targetPids.Contains(unchecked((int)pid))) return true;
                            RECT r;
                            if (!GetWindowRect(h, out r)) return true;
                            int w = r.Right - r.Left, hh = r.Bottom - r.Top;
                            if (w < 200 || hh < 100) return true;
                            StringBuilder tb = new StringBuilder(64);
                            GetWindowTextW(h, tb, tb.Capacity);
                            if (tb.Length == 0) return true;
                            int area = w * hh;
                            if (area > foundArea) { foundArea = area; found = h; }
                        }
                        catch { }
                        return true;
                    }, IntPtr.Zero);
                    if (found != IntPtr.Zero)
                    {
                        ShowWindow(found, 9);
                        SetForegroundWindow(found);
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

        private static long GetStyle(IntPtr hWnd, int index)
        {
            try
            {
                if (IntPtr.Size == 8) return GetWindowLongPtr64(hWnd, index).ToInt64();
                return (long)GetWindowLong32(hWnd, index);
            }
            catch { return 0L; }
        }

        private static string GetProcessName(uint pid)
        {
            int key = unchecked((int)pid);
            lock (_procNameCache)
            {
                string name;
                if (_procNameCache.TryGetValue(key, out name)) return name;
            }
            string result = "";
            try
            {
                using (Process p = Process.GetProcessById(key))
                    result = p.ProcessName ?? "";
            }
            catch { }
            lock (_procNameCache)
            {
                if (_procNameCache.Count > 256) _procNameCache.Clear();
                _procNameCache[key] = result;
            }
            return result;
        }

        /// <summary>v18.73：对外暴露平台归一化（供歌词库按当前播放平台优先匹配同源歌词）。</summary>
        public static string PlatformKey(string appId)
        {
            return MusicAppKey(appId);
        }

        /// <summary>
        /// v18.45：把进程名/包名/SMTC AppId 归一化为音乐平台 key（用于会话匹配与平台识别）。
        /// </summary>
        private static string MusicAppKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string l = s.ToLowerInvariant();
            if (l.IndexOf("moekoe", StringComparison.Ordinal) >= 0) return "moekoe";
            if (l.IndexOf("cloudmusic", StringComparison.Ordinal) >= 0 || l.IndexOf("netease", StringComparison.Ordinal) >= 0
                || l.IndexOf("orpheus", StringComparison.Ordinal) >= 0) return "cloudmusic";
            if (l.IndexOf("qqmusic", StringComparison.Ordinal) >= 0) return "qqmusic";
            if (l.IndexOf("kugou", StringComparison.Ordinal) >= 0) return "kugou";
            if (l.IndexOf("kwmusic", StringComparison.Ordinal) >= 0 || l.IndexOf("kuwo", StringComparison.Ordinal) >= 0) return "kwmusic";
            if (l.IndexOf("sodamusic", StringComparison.Ordinal) >= 0 || l.IndexOf("soda music", StringComparison.Ordinal) >= 0) return "sodamusic";
            if (l.IndexOf("migumusic", StringComparison.Ordinal) >= 0 || l.IndexOf("migu", StringComparison.Ordinal) >= 0) return "migu";
            if (l.IndexOf("spotify", StringComparison.Ordinal) >= 0) return "spotify";
            if (l.IndexOf("applemusic", StringComparison.Ordinal) >= 0 || l.IndexOf("apple music", StringComparison.Ordinal) >= 0) return "applemusic";
            if (l.IndexOf("itunes", StringComparison.Ordinal) >= 0) return "itunes";
            if (l.IndexOf("lyricify", StringComparison.Ordinal) >= 0) return "lyricify";
            // v18.46.1：LxMine（洛雪音乐衍生播放器）进程名 LxMine / SMTC AppId 固定为 com.lxlia.player
            if (l.IndexOf("lxmine", StringComparison.Ordinal) >= 0 || l.IndexOf("lx-mine", StringComparison.Ordinal) >= 0
                || l.IndexOf("lxlia", StringComparison.Ordinal) >= 0) return "lxmine";
            if (l.IndexOf("lx-music", StringComparison.Ordinal) >= 0 || l.IndexOf("lxmusic", StringComparison.Ordinal) >= 0) return "lxmusic";
            if (l.IndexOf("listen1", StringComparison.Ordinal) >= 0) return "listen1";
            if (l.IndexOf("yesplaymusic", StringComparison.Ordinal) >= 0) return "yesplaymusic";
            if (l.IndexOf("foobar2000", StringComparison.Ordinal) >= 0) return "foobar2000";
            if (l.IndexOf("musicbee", StringComparison.Ordinal) >= 0) return "musicbee";
            if (l.IndexOf("aimp", StringComparison.Ordinal) >= 0) return "aimp";
            if (l.IndexOf("zunemusic", StringComparison.Ordinal) >= 0 || l.IndexOf("groove", StringComparison.Ordinal) >= 0
                || l.IndexOf("wmplayer", StringComparison.Ordinal) >= 0 || l.IndexOf("windows media player", StringComparison.Ordinal) >= 0) return "groove";
            if (l.IndexOf("qianqian", StringComparison.Ordinal) >= 0 || l.IndexOf("ttplayer", StringComparison.Ordinal) >= 0
                || l.IndexOf("千千", StringComparison.Ordinal) >= 0) return "qianqian";
            if (l.IndexOf("bodian", StringComparison.Ordinal) >= 0 || l.IndexOf("波点", StringComparison.Ordinal) >= 0) return "bodian";
            if (l.IndexOf("saltplayer", StringComparison.Ordinal) >= 0 || l.IndexOf("salt player", StringComparison.Ordinal) >= 0
                || l.IndexOf("椒盐", StringComparison.Ordinal) >= 0) return "saltplayer";
            if (l.IndexOf("vlc", StringComparison.Ordinal) >= 0) return "vlc";
            return "";
        }

        private static string MusicAppDisplayName(string key)
        {
            switch (key)
            {
                case "moekoe": return "MoeKoe Music";
                case "cloudmusic": return "网易云音乐";
                case "qqmusic": return "QQ音乐";
                case "kugou": return "酷狗音乐";
                case "kwmusic": return "酷我音乐";
                case "sodamusic": return "汽水音乐";
                case "migu": return "咪咕音乐";
                case "spotify": return "Spotify";
                case "applemusic": return "Apple Music";
                case "itunes": return "iTunes";
                case "lyricify": return "Lyricify";
                case "lxmusic": return "LX Music";
                case "lxmine": return "LxMine";
                case "listen1": return "Listen1";
                case "yesplaymusic": return "YesPlayMusic";
                case "foobar2000": return "foobar2000";
                case "musicbee": return "MusicBee";
                case "aimp": return "AIMP";
                case "groove": return "媒体播放器";
                case "qianqian": return "千千音乐";
                case "bodian": return "波点音乐";
                case "saltplayer": return "椒盐音乐";
                case "vlc": return "VLC";
                default: return "";
            }
        }

        private static string FriendlyMusicAppName(string s)
        {
            string key = MusicAppKey(s);
            string name = MusicAppDisplayName(key);
            if (!string.IsNullOrEmpty(name)) return name;
            // 未收录的小众播放器：退回进程名/应用标识，避免显示空白
            string p = ProcessNameForAppId(s);
            return !string.IsNullOrEmpty(p) ? p : (s ?? "");
        }

        /// <summary>从 SMTC AppId（如 "Spotify.exe" / "Pkg!App"）推导音频探针使用的进程名。</summary>
        private static string ProcessNameForAppId(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return "";
            string s = appId.Trim();
            int bang = s.LastIndexOf('!');
            if (bang >= 0 && bang + 1 < s.Length) s = s.Substring(bang + 1);
            int slash = s.LastIndexOfAny(new[] { '\\', '/' });
            if (slash >= 0 && slash + 1 < s.Length) s = s.Substring(slash + 1);
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            return s;
        }

        private static int _cachedMyPid;

        private struct LyricsWindowInfo
        {
            public bool Found;
            public bool IsMoeKoe;
            public string AppName;
            public uint Pid;
            public IntPtr Hwnd;
        }

        private static LyricsWindowInfo DetectLyricsWindow()
        {
            LyricsWindowInfo best = new LyricsWindowInfo();
            int bestScore = -1;
            try
            {
                // 进程 Id 固定，缓存一次避免每轮扫描都查询当前进程
                if (_cachedMyPid == 0) _cachedMyPid = Process.GetCurrentProcess().Id;
                int myPid = _cachedMyPid;
                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    try
                    {
                        if (!IsWindowVisible(hWnd)) return true;
                        uint pid;
                        GetWindowThreadProcessId(hWnd, out pid);
                        if (unchecked((int)pid) == myPid) return true;
                        RECT r;
                        if (!GetWindowRect(hWnd, out r)) return true;
                        int w = r.Right - r.Left, h = r.Bottom - r.Top;
                        if (w < 280 || h < 28) return true;
                        StringBuilder cls = new StringBuilder(128);
                        GetClassNameW(hWnd, cls, cls.Capacity);
                        string className = cls.ToString();
                        if (className == "Shell_TrayWnd" || className == "Shell_SecondaryTrayWnd" ||
                            className == "Progman" || className == "WorkerW" ||
                            className == "tooltips_class32" || className == "#32770" ||
                            className == "NotifyIconOverflowWindow" || className == "Windows.UI.Core.CoreWindow") return true;
                        long style = GetStyle(hWnd, GWL_STYLE);
                        long ex = GetStyle(hWnd, GWL_EXSTYLE);
                        bool hasCaption = (style & WS_CAPTION) == WS_CAPTION;
                        bool topMost = (ex & WS_EX_TOPMOST) != 0;
                        bool layered = (ex & WS_EX_LAYERED) != 0;
                        // 快速排除普通大窗口：桌面歌词只可能是「无标题栏」或「置顶」且分层/置顶的细长窗口，
                        // 提前过滤可避免对每个普通窗口都读标题、查进程名（原先每次扫描的主要开销）。
                        if (hasCaption && !topMost) return true;
                        if (!layered && !topMost) return true;
                        if (h > 520) return true;
                        string procName = GetProcessName(pid);
                        string musicKey = MusicAppKey(procName);
                        StringBuilder titleSb = new StringBuilder(256);
                        GetWindowTextW(hWnd, titleSb, titleSb.Capacity);
                        string title = titleSb.ToString();

                        int score = -1;
                        bool isMoe = false;
                        string appName = "";

                        // MoeKoe Music 桌面歌词：无边框、置顶、透明分层的 Chrome_WidgetWin 窗口；
                        // 主窗口带标题栏（WS_CAPTION），MV 窗口不置顶，可稳定区分。
                        if (procName.IndexOf("MoeKoe", StringComparison.OrdinalIgnoreCase) >= 0 &&
                            className.StartsWith("Chrome_WidgetWin", StringComparison.OrdinalIgnoreCase) &&
                            !hasCaption && topMost && layered && h <= 520 && w >= h * 1.5)
                        {
                            score = 100;
                            isMoe = true;
                            appName = "MoeKoe 桌面歌词";
                        }
                        else
                        {
                            bool titleHit = title.IndexOf("桌面歌词", StringComparison.OrdinalIgnoreCase) >= 0
                                || title.IndexOf("桌面歌詞", StringComparison.OrdinalIgnoreCase) >= 0
                                || title.IndexOf("Desktop Lyrics", StringComparison.OrdinalIgnoreCase) >= 0
                                || (title.IndexOf("Lyrics", StringComparison.OrdinalIgnoreCase) >= 0 && !hasCaption);
                            string titleMusicKey = MusicAppKey(title);
                            if (titleHit && (!hasCaption || topMost) && (layered || topMost) && h <= 520)
                            {
                                score = 90;
                                string mk = musicKey.Length > 0 ? musicKey : titleMusicKey;
                                string disp = mk.Length > 0 ? MusicAppDisplayName(mk) : procName;
                                appName = (disp.Length > 0 ? disp : "桌面歌词") + " 桌面歌词";
                            }
                            else if (musicKey.Length > 0 && !hasCaption && layered && h <= 400 && w >= 280 && w >= h * 2
                                && (topMost || h <= 260))
                            {
                                // v18.45：QQ音乐/网易云/酷狗/酷我/汽水等桌面歌词窗口即使标题为空或类名特殊，
                                // 只要是已知音乐进程的「无边框 + 透明分层 + 置顶 + 细长条」窗口即识别为桌面歌词；
                                // 主窗口带标题栏且面积大，不会误判。
                                score = topMost ? 70 : 64;
                                appName = MusicAppDisplayName(musicKey) + " 桌面歌词";
                            }
                        }

                        if (score > bestScore)
                        {
                            best.Found = true;
                            best.IsMoeKoe = isMoe;
                            best.AppName = appName;
                            best.Pid = pid;
                            best.Hwnd = hWnd;
                            bestScore = score;
                        }
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return best;
        }

private static void MonitorLoop()
        {
#if WINRT_MEDIA
            GlobalSystemMediaTransportControlsSessionManager manager = null;
            DateTime nextManagerTry = DateTime.MinValue;
            string propsSessionId = "";
            string cachedTitle = "";
            string cachedArtist = "";
            DateTime lastPropsTry = DateTime.MinValue;
            string lastSessionId = "";
            string lastTrackKey = "";
            bool audioSeen = false;
            int silentCycles = 0;
            // v18.73：SMTC 专辑封面缓存（随曲目切换重新读取，用于 QQ 音乐/网易云/酷狗等平台封面）
            byte[] cachedArtwork = null;
            string artworkTrackKey = "";
            DateTime lastThumbTry = DateTime.MinValue;
            LxMineMediaState lastBridge = null;
            DateTime lastBridgeAt = DateTime.MinValue;
            // v18.68.7：桌面歌词窗口扫描（EnumWindows + 进程/标题查询）改为低频缓存，
            // 不再每 480ms 全量枚举所有顶层窗口；空闲轮询也降频，播放时保持约 2Hz 刷新进度。
            LyricsWindowInfo lwCached = new LyricsWindowInfo();
            DateTime nextLyricsScanUtc = DateTime.MinValue;
#endif
            while (true)
            {
                if (!_enabled)
                {
                    Interlocked.Exchange(ref _lyricsHwndBits, 0L);
                    _lyricsIsMoeKoe = false;
                    _targetSession = null;
                    _lxmineActive = false;
                    _snapshot = TaskbarMediaSnapshot.Empty;
#if WINRT_MEDIA
                    lwCached = new LyricsWindowInfo();
                    nextLyricsScanUtc = DateTime.MinValue;
#endif
                    Thread.Sleep(700);
                    continue;
                }

#if WINRT_MEDIA
                DateTime utcNowScan = DateTime.UtcNow;
                if (utcNowScan >= nextLyricsScanUtc)
                {
                    lwCached = DetectLyricsWindow();
                    // v18.68.8：未发现桌面歌词窗口时进一步放宽到 2.4 秒扫描一次；发现后保持 1.4 秒
                    nextLyricsScanUtc = utcNowScan.AddMilliseconds(lwCached.Found ? 1400 : 2400);
                }
                LyricsWindowInfo lw = lwCached;
#else
                LyricsWindowInfo lw = DetectLyricsWindow();
#endif
                // v18.45.1：任务栏只显示播放状态，不再读取/镜像桌面歌词文本，
                // 因此不启动歌词文本读取线程的 UI Automation 轮询，降低后台 CPU 占用。
                Interlocked.Exchange(ref _lyricsHwndBits, 0L);
                if (lw.Found)
                {
                    _lyricsIsMoeKoe = lw.IsMoeKoe;
                }
                else
                {
                    _lyricsIsMoeKoe = false;
                }

#if WINRT_MEDIA
                try
                {
                    if (manager == null && DateTime.UtcNow >= nextManagerTry)
                    {
                        nextManagerTry = DateTime.UtcNow.AddSeconds(2);
                        try
                        {
                            IAsyncOperation<GlobalSystemMediaTransportControlsSessionManager> mop =
                                GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                            manager = WaitOp(mop, 2500);
                        }
                        catch { manager = null; }
                    }

                    // v18.47.1：即使 SMTC 会话管理器暂时不可用，也继续走 LxMine UI Automation 通道
                    IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions = null;
                    if (manager != null)
                    {
                        try { sessions = manager.GetSessions(); } catch { sessions = null; }
                        if (sessions == null)
                        {
                            manager = null;
                            Thread.Sleep(1100);
                            continue;
                        }
                    }
                    if (sessions == null)
                        sessions = new List<GlobalSystemMediaTransportControlsSession>();

                    string lwProcName = lw.Found ? GetProcessName(lw.Pid) : "";
                    string lwMusicKey = lw.Found ? MusicAppKey(lwProcName) : "";

                    GlobalSystemMediaTransportControlsSession appSession = null;
                    GlobalSystemMediaTransportControlsSession playingSession = null;
                    GlobalSystemMediaTransportControlsSession playingMusicSession = null;
                    GlobalSystemMediaTransportControlsSession pausedMusicSession = null;
                    GlobalSystemMediaTransportControlsSession pausedLikelyMusicSession = null;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        GlobalSystemMediaTransportControlsSession s = sessions[i];
                        if (s == null) continue;
                        string appId = "";
                        try { appId = s.SourceAppUserModelId ?? ""; } catch { }
                        string skey = MusicAppKey(appId);
                        if (lw.Found && lwMusicKey.Length > 0 && skey == lwMusicKey && appSession == null)
                            appSession = s;
                        bool sPlaying = false;
                        bool sPaused = false;
                        try
                        {
                            GlobalSystemMediaTransportControlsSessionPlaybackInfo pi = s.GetPlaybackInfo();
                            sPlaying = pi != null && pi.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                            sPaused = pi != null && pi.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused;
                        }
                        catch { }
                        if (sPlaying)
                        {
                            if (playingSession == null) playingSession = s;
                            if (skey.Length > 0 && playingMusicSession == null) playingMusicSession = s;
                        }
                        else if (sPaused)
                        {
                            if (skey.Length > 0 && pausedMusicSession == null) pausedMusicSession = s;
                            if (pausedLikelyMusicSession == null)
                            {
                                string lowId = appId.ToLowerInvariant();
                                if (skey.Length > 0 || lowId.IndexOf("music") >= 0 || lowId.IndexOf("player") >= 0 || lowId.IndexOf("audio") >= 0)
                                    pausedLikelyMusicSession = s;
                            }
                        }
                    }

                    // v18.46：选会话规则（配合任务栏歌词模块）——
                    // 1) 桌面歌词窗口打开：优先歌词所属音乐平台的会话；否则优先正在播放的音乐/任意会话；
                    // 2) 未打开桌面歌词：优先正在播放的音乐平台会话（QQ音乐/网易云/酷狗/酷我/汽水/Spotify/Apple Music 等），
                    //    没有正在播放的音乐会话时保留「已暂停」的音乐会话，让任务栏歌词在暂停后仍可继续显示并可点击恢复播放；
                    //    浏览器视频等非音乐平台会话仍不纳入，避免误显示。
                    GlobalSystemMediaTransportControlsSession chosen = null;
                    if (lw.Found)
                    {
                        chosen = appSession ?? playingMusicSession ?? playingSession;
                        if (chosen == null)
                        {
                            try { chosen = manager.GetCurrentSession(); } catch { chosen = null; }
                            if (chosen == null && sessions.Count > 0) chosen = sessions[0];
                        }
                    }
                    else
                    {
                        // 深度适配：已收录的音乐平台优先；若没有，则接住任意正在播放的 SMTC 会话（浏览器网页播放、小众播放器、NAS 客户端等）
                        chosen = playingMusicSession ?? pausedMusicSession ?? playingSession ?? pausedLikelyMusicSession;
                    }

                    // v18.47.1：LxMine 深度适配通道——它在部分页面/渲染进程重载后会让 Windows SMTC 会话消失，
                    // 这里直接通过 UI Automation 读取其主窗口底部迷你播放条（歌名/歌手/进度/播放状态），
                    // 不依赖 SMTC 也能稳定识别，并用同一播放条按钮执行上一首/下一首/播放暂停/跳转。
                    LxMineMediaState lxb = null;
                    try { lxb = LxMineBridge.ReadState(); } catch { }
                    if (lxb != null && lxb.Found)
                    {
                        // v18.49.0：若本次回退到 UI Automation（无音源 ID/封面），同曲时沿用上一次 announce 元数据
                        if (!lxb.FromAnnounce && lastBridge != null && lastBridge.FromAnnounce
                            && lastBridge.Title == lxb.Title && lastBridge.Artist == lxb.Artist)
                        {
                            lxb.Source = lastBridge.Source;
                            lxb.SongId = lastBridge.SongId;
                            lxb.Mid = lastBridge.Mid;
                            lxb.Hash = lastBridge.Hash;
                            lxb.NumericId = lastBridge.NumericId;
                            lxb.CoverUrl = lastBridge.CoverUrl;
                        }
                        lastBridge = lxb;
                        lastBridgeAt = DateTime.UtcNow;
                    }
                    else if (lxb == null && lastBridge != null && (DateTime.UtcNow - lastBridgeAt).TotalMilliseconds < 1500)
                    {
                        // UI Automation 偶发读取失败时短暂沿用上一次成功状态，避免任务栏歌词卡片闪烁
                        lxb = lastBridge;
                    }
                    else
                    {
                        lastBridge = null;
                    }
                    bool bridgeFound = lxb != null && lxb.Found;
                    bool bridgePlaying = bridgeFound && lxb.Playing;
                    bool chosenPlaying = chosen != null && chosen == playingSession;
                    string chosenKey = "";
                    if (chosen != null)
                    {
                        try { chosenKey = MusicAppKey(chosen.SourceAppUserModelId ?? ""); } catch { }
                    }
                    bool useBridge = false;
                    if (bridgeFound)
                    {
                        // 正在播放的 LxMine 优先于空会话/非播放会话/浏览器等非音乐会话；
                        // 只要 SMTC 的当前会话就是 LxMine，也一律用实时 UI 状态修正（避免 SMTC 进度/状态滞后）。
                        if (bridgePlaying && (chosen == null || !chosenPlaying || chosenKey == "lxmine")) useBridge = true;
                        else if (chosen == null) useBridge = true;
                        else if (chosenKey == "lxmine") useBridge = true;
                    }
                    if (useBridge)
                    {
                        if (!lxb.PlayingKnown)
                        {
                            bool bAudioFound = false;
                            float bAudioPeak = 0f;
                            AudioActivityProbe.ProbeProcess("LxMine", out bAudioFound, out bAudioPeak);
                            lxb.Playing = bAudioFound && bAudioPeak > 0.0001f;
                        }
                        string bTitle = lxb.Title ?? "";
                        string bArtist = lxb.Artist ?? "";
                        if (bTitle.Length > 0 || bArtist.Length > 0)
                        {
                            string bKey = bTitle + "\u0001" + bArtist;
                            if (lastTrackKey.Length > 0 && bKey != lastTrackKey)
                                Interlocked.Increment(ref _mediaGeneration);
                            lastTrackKey = bKey;
                        }
                        string bApp = lw.Found && lw.AppName.Length > 0 ? lw.AppName : LxMineBridge.AppLabel;
                        _targetSession = null;
                        _lxmineActive = true;
                        lastSessionId = "";
                        propsSessionId = "";
                        cachedTitle = "";
                        cachedArtist = "";
                        lastPropsTry = DateTime.MinValue;
                        audioSeen = false;
                        silentCycles = 0;
                        _snapshot = new TaskbarMediaSnapshot(lw.Found, bApp, true, lxb.Playing,
                            bTitle, bArtist, LxMineBridge.AppId, lxb.PositionMs, lxb.DurationMs,
                            lxb.Source, lxb.SongId, lxb.Mid, lxb.Hash, lxb.NumericId, lxb.CoverUrl);
                        Thread.Sleep(lxb.FromAnnounce ? 320 : (lw.Found ? 520 : 560));
                        continue;
                    }
                    _lxmineActive = false;

                    if (chosen == null)
                    {
                        _targetSession = null;
                        _lxmineActive = false;
                        _snapshot = lw.Found
                            ? new TaskbarMediaSnapshot(true, lw.AppName, false, false, "", "", "", 0, 0)
                            : TaskbarMediaSnapshot.Empty;
                        if (lastSessionId.Length > 0)
                        {
                            lastSessionId = "";
                            propsSessionId = "";
                            cachedTitle = "";
                            cachedArtist = "";
                            lastPropsTry = DateTime.MinValue;
                            audioSeen = false;
                            silentCycles = 0;
                        }
                        // v18.68.8：空态/暂停状态轮询进一步降频（无会话约 1.1 秒一次），播放中仍保持约 2Hz 刷新进度
                        Thread.Sleep(lw.Found ? 700 : 1100);
                        continue;
                    }

                    string sid = "";
                    try { sid = chosen.SourceAppUserModelId ?? ""; } catch { }
                    if (sid != lastSessionId)
                    {
                        lastSessionId = sid;
                        propsSessionId = "";
                        cachedTitle = "";
                        cachedArtist = "";
                        lastPropsTry = DateTime.MinValue;
                        audioSeen = false;
                        silentCycles = 0;
                        cachedArtwork = null;
                        artworkTrackKey = "";
                        lastThumbTry = DateTime.MinValue;
                    }

                    bool playing = false;
                    bool sessionValid = true;
                    try
                    {
                        GlobalSystemMediaTransportControlsSessionPlaybackInfo pi = chosen.GetPlaybackInfo();
                        if (pi == null) sessionValid = false;
                        else
                        {
                            playing = pi.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                            if (pi.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed)
                                sessionValid = false;
                        }
                    }
                    catch { sessionValid = false; }

                    if (!sessionValid)
                    {
                        _targetSession = null;
                        _lxmineActive = false;
                        _snapshot = lw.Found
                            ? new TaskbarMediaSnapshot(true, lw.AppName, false, false, "", "", "", 0, 0)
                            : TaskbarMediaSnapshot.Empty;
                        audioSeen = false;
                        silentCycles = 0;
                        Thread.Sleep(750);
                        continue;
                    }

                    // 用实际音频峰值辅助校验播放状态（有歌词窗口时用歌词窗口进程；否则用 SMTC 会话对应进程）
                    if (playing)
                    {
                        string probeProc = lw.Found ? lwProcName : ProcessNameForAppId(sid);
                        if (!lw.Found && MusicAppKey(sid) == "lxmine") probeProc = "LxMine";
                        if (probeProc.Length > 0)
                        {
                            bool audioSessionFound = false;
                            float audioPeak = 0f;
                            AudioActivityProbe.ProbeProcess(probeProc, out audioSessionFound, out audioPeak);
                            if (audioSessionFound && audioPeak > 0.0001f)
                            {
                                audioSeen = true;
                                silentCycles = 0;
                            }
                            else if (audioSeen)
                            {
                                silentCycles++;
                                if (silentCycles >= 5) playing = false;
                            }
                        }
                    }
                    else
                    {
                        silentCycles = 0;
                    }

                    // 媒体属性（标题/歌手）低频刷新
                    if (propsSessionId != sid || (DateTime.UtcNow - lastPropsTry).TotalMilliseconds > 800)
                    {
                        lastPropsTry = DateTime.UtcNow;
                        try
                        {
                            IAsyncOperation<GlobalSystemMediaTransportControlsSessionMediaProperties> pop =
                                chosen.TryGetMediaPropertiesAsync();
                            GlobalSystemMediaTransportControlsSessionMediaProperties mp = WaitOp(pop, 450);
                            if (mp != null)
                            {
                                string nt = (mp.Title ?? "").Trim();
                                string na = (mp.Artist ?? "").Trim();
                                NormalizeSmtcTitleArtist(ref nt, ref na);
                                cachedTitle = nt;
                                cachedArtist = na;
                                propsSessionId = sid;
                                // 同一首曲目只读取一次缩略图；QQ 音乐/网易云/酷狗等平台通常通过 SMTC 暴露官方专辑封面
                                string artKey = cachedTitle + "\u0001" + cachedArtist;
                                if (artKey != artworkTrackKey)
                                {
                                    artworkTrackKey = artKey;
                                    cachedArtwork = null;
                                    lastThumbTry = DateTime.MinValue;
                                }
                                if (cachedArtwork == null && (DateTime.UtcNow - lastThumbTry).TotalMilliseconds > 1500)
                                {
                                    lastThumbTry = DateTime.UtcNow;
                                    try { cachedArtwork = ReadThumbnailBytes(mp, 700); } catch { cachedArtwork = null; }
                                }
                            }
                        }
                        catch { }
                    }

                    // 未知播放器刚启动时可能暂时取不到标题/歌手：等一次下一轮，避免任务栏出现空白歌词卡片
                    if (string.IsNullOrEmpty(cachedTitle) && string.IsNullOrEmpty(cachedArtist) && MusicAppKey(sid).Length == 0)
                    {
                        _targetSession = null;
                        _lxmineActive = false;
                        _snapshot = lw.Found
                            ? new TaskbarMediaSnapshot(true, lw.AppName, false, false, "", "", "", 0, 0)
                            : TaskbarMediaSnapshot.Empty;
                        Thread.Sleep(650);
                        continue;
                    }

                    // 切歌时通知歌词读取线程清空旧歌词缓存，避免新歌刚开始时仍显示上一首的歌词
                    if (cachedTitle.Length > 0 || cachedArtist.Length > 0)
                    {
                        string trackKey = cachedTitle + "\u0001" + cachedArtist;
                        if (lastTrackKey.Length > 0 && trackKey != lastTrackKey)
                            Interlocked.Increment(ref _mediaGeneration);
                        lastTrackKey = trackKey;
                    }

                    long posMs = 0, durMs = 0;
                    try
                    {
                        GlobalSystemMediaTransportControlsSessionTimelineProperties tl = chosen.GetTimelineProperties();
                        if (tl != null)
                        {
                            double start = tl.StartTime.TotalMilliseconds;
                            double end = tl.EndTime.TotalMilliseconds;
                            double pos = tl.Position.TotalMilliseconds;
                            durMs = (long)Math.Max(0.0, end - start);
                            double rel = pos - start;
                            if (playing)
                            {
                                try
                                {
                                    double elapsed = (DateTimeOffset.UtcNow - tl.LastUpdatedTime).TotalMilliseconds;
                                    if (elapsed > 0 && elapsed < 3000) rel += elapsed;
                                }
                                catch { }
                            }
                            if (rel < 0) rel = 0;
                            if (durMs > 0 && rel > durMs) rel = durMs;
                            posMs = (long)rel;
                        }
                    }
                    catch { }

                    string appLabel = lw.Found
                        ? (lw.AppName.Length > 0 ? lw.AppName : FriendlyMusicAppName(sid))
                        : FriendlyMusicAppName(sid);
                    _targetSession = chosen;
                    _snapshot = new TaskbarMediaSnapshot(lw.Found, appLabel, true, playing,
                        cachedTitle, cachedArtist, sid, posMs, durMs,
                        "", "", "", "", "", "", cachedArtwork);
                }
                catch
                {
                    _targetSession = null;
                    _lxmineActive = false;
                    _snapshot = lw.Found
                        ? new TaskbarMediaSnapshot(true, lw.AppName, false, false, "", "", "", 0, 0)
                        : TaskbarMediaSnapshot.Empty;
                    manager = null;
                    audioSeen = false;
                    silentCycles = 0;
                }
#else
                _targetSession = null;
                _lxmineActive = false;
                _snapshot = lw.Found
                    ? new TaskbarMediaSnapshot(true, lw.AppName, false, false, "", "", "", 0, 0)
                    : TaskbarMediaSnapshot.Empty;
#endif
                // 播放中保持约 2Hz 更新进度与元数据；暂停/无播放时降频到 0.8~1.1Hz，减少空闲唤醒
                bool playingNow = false;
                try { TaskbarMediaSnapshot cur = _snapshot; playingNow = cur != null && cur.HasSession && cur.Playing; } catch { }
                Thread.Sleep(playingNow ? 480 : (lw.Found ? 700 : 1000));
            }
        }

#if WINRT_MEDIA
        private static T WaitOp<T>(IAsyncOperation<T> op, int timeoutMs)
        {
            if (op == null) return default(T);
            int waited = 0;
            try
            {
                while (op.Status == AsyncStatus.Started && waited < timeoutMs)
                {
                    Thread.Sleep(15);
                    waited += 15;
                }
                if (op.Status == AsyncStatus.Completed) return op.GetResults();
                try { op.Cancel(); } catch { }
            }
            catch { }
            return default(T);
        }

        private static byte[] ReadThumbnailBytes(GlobalSystemMediaTransportControlsSessionMediaProperties mp, int timeoutMs)
        {
            try
            {
                if (mp == null) return null;
                IRandomAccessStreamReference th = mp.Thumbnail;
                if (th == null) return null;
                IAsyncOperation<IRandomAccessStreamWithContentType> op = th.OpenReadAsync();
                IRandomAccessStreamWithContentType stream = WaitOp(op, timeoutMs);
                if (stream == null) return null;
                DataReader reader = null;
                try
                {
                    reader = new DataReader(stream.GetInputStreamAt(0));
                    reader.InputStreamOptions = InputStreamOptions.Partial;
                    uint loaded = WaitOp(reader.LoadAsync(1024 * 1024), timeoutMs);
                    if (loaded > 512 && loaded <= 4 * 1024 * 1024)
                    {
                        byte[] data = new byte[loaded];
                        reader.ReadBytes(data);
                        return data;
                    }
                }
                finally
                {
                    try { if (reader != null) reader.Dispose(); } catch { }
                    try { stream.Dispose(); } catch { }
                }
            }
            catch { }
            return null;
        }
#endif

        /// <summary>
        /// v18.73：规范化各音乐平台通过 SMTC 上报的曲名/歌手。部分版本 QQ 音乐等会把「歌名 - 歌手」
        /// 塞进 Title 且 Artist 为空，或附带「- QQ音乐」平台后缀；这里拆开并清掉，保证歌词搜索与显示正确。
        /// </summary>
        private static void NormalizeSmtcTitleArtist(ref string title, ref string artist)
        {
            title = (title ?? "").Trim();
            artist = (artist ?? "").Trim();
            string[] suffix = new string[] { " - QQ音乐", " - 网易云音乐", " - 酷狗音乐", " - 酷我音乐", " - 汽水音乐", " - Spotify", " - Apple Music" };
            for (int i = 0; i < suffix.Length; i++)
            {
                if (title.Length > suffix[i].Length && title.EndsWith(suffix[i], StringComparison.OrdinalIgnoreCase))
                {
                    title = title.Substring(0, title.Length - suffix[i].Length).Trim();
                    break;
                }
            }
            if (artist.Length == 0 && title.Length > 0)
            {
                int sep = title.LastIndexOf(" - ", StringComparison.Ordinal);
                if (sep > 0 && sep + 3 < title.Length)
                {
                    string left = title.Substring(0, sep).Trim();
                    string right = title.Substring(sep + 3).Trim();
                    if (left.Length > 0 && right.Length > 0 && right.Length <= 80)
                    {
                        title = left;
                        artist = right;
                    }
                }
            }
        }
    }
}
