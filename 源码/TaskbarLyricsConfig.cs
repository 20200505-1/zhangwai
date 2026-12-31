using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    /// <summary>
    /// v18.46：任务栏歌词配置（参照 Windows 任务栏歌词 v3.5.0 的展示模式与显示选项）。
    /// </summary>
    public sealed class TaskbarLyricsConfig
    {
        // 展示模式：embedded=内嵌任务栏，immersive=沉浸，dock=独立 Dock 栏，floating=悬浮
        public string Mode = "embedded";
        // 悬浮样式：bar=透明歌词条，capsule=胶囊，panel=多行歌词面板
        public string FloatStyle = "capsule";
        public string DockPosition = "bottom";
        public string Align = "center";
        public bool ShowCover = true;
        public bool ShowInfo = true;
        public bool ShowAux = true;
        public bool SimulateChar = true;
        public bool Effects = true;
        public bool Locked = false;
        // -1 表示自动定位；其余为屏幕像素坐标（悬浮）或任务栏内 X（内嵌）
        public int EmbeddedX = -1;
        public int FloatX = -1;
        public int FloatY = -1;
        public string LocalDir = "";
        public int OffsetMs = 0;
        // v18.48：歌词主题色——app=跟随掌外当前主题色（默认），custom=自定义颜色（#RRGGBB）
        public string ColorMode = "app";
        public string ColorHex = "#2563EB";
        // v18.51：卡片背景——glass=液态玻璃（默认），transparent=全透明，custom=自定义颜色与不透明度
        public string BgMode = "glass";
        public string BgHex = "#FFFFFF";
        public int BgOpacity = 100;
        // v18.68.10：内嵌媒体卡点击弹出的深色液态玻璃迷你播放器透明度（0-100）
        public int PopupOpacity = 86;
        // v18.51：文字配色——auto=自动（按背景明暗/壁纸亮度），dark=深色字，light=白色字
        public string TextMode = "auto";
        // v18.53：灵动岛面板收起形态——taskbar=收起为停靠在任务栏内的胶囊（默认），ball=收成悬浮球
        public string IslandCollapse = "taskbar";
        // v18.57：任务栏胶囊的横向位置（屏幕像素 X）；-1 表示自动停在系统托盘左侧空位
        // v18.69：胶囊可自由拖到桌面任意位置，Y=-1 表示自动垂直居中停靠在任务栏内
        public int IslandTaskbarX = -1;
        public int IslandTaskbarY = -1;
        // 悬浮球位置（屏幕像素左上角，窗口含外圈宽度 68*缩放）；-1 表示自动停靠在工作区右侧
        public int BallX = -1;
        public int BallY = -1;

        public void EnsureDefaults()
        {
            Mode = NormalizeMode(Mode);
            FloatStyle = NormalizeFloatStyle(FloatStyle);
            DockPosition = string.Equals((DockPosition ?? "").Trim(), "top", StringComparison.OrdinalIgnoreCase) ? "top" : "bottom";
            Align = NormalizeAlign(Align);
            if (LocalDir == null) LocalDir = "";
            ColorMode = string.Equals((ColorMode ?? "").Trim(), "custom", StringComparison.OrdinalIgnoreCase) ? "custom" : "app";
            string hx = (ColorHex ?? "").Trim();
            if (!Regex.IsMatch(hx, "^#[0-9a-fA-F]{6}$")) hx = "#2563EB";
            ColorHex = hx.ToUpperInvariant();
            BgMode = NormalizeBgMode(BgMode);
            string bhx = (BgHex ?? "").Trim();
            if (!Regex.IsMatch(bhx, "^#[0-9a-fA-F]{6}$")) bhx = "#FFFFFF";
            BgHex = bhx.ToUpperInvariant();
            if (BgOpacity < 0) BgOpacity = 0;
            if (BgOpacity > 100) BgOpacity = 100;
            if (PopupOpacity < 0) PopupOpacity = 0;
            if (PopupOpacity > 100) PopupOpacity = 100;
            TextMode = NormalizeTextMode(TextMode);
            IslandCollapse = NormalizeIslandCollapse(IslandCollapse);
        }

        public static string NormalizeIslandCollapse(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            return m == "ball" ? "ball" : "taskbar";
        }

        public static string IslandCollapseLabel(string mode)
        {
            return NormalizeIslandCollapse(mode) == "ball" ? "悬浮球" : "任务栏胶囊";
        }

        public static string NormalizeBgMode(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "transparent" || m == "custom") return m;
            return "glass";
        }

        public static string NormalizeTextMode(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "dark" || m == "light") return m;
            return "auto";
        }

        public static string BgModeLabel(string mode)
        {
            switch (NormalizeBgMode(mode))
            {
                case "transparent": return "全透明";
                case "custom": return "自定义";
                default: return "液态玻璃";
            }
        }

        public static string TextModeLabel(string mode)
        {
            switch (NormalizeTextMode(mode))
            {
                case "dark": return "深色字";
                case "light": return "白色字";
                default: return "自动";
            }
        }

        public static string NormalizeMode(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "immersive" || m == "dock" || m == "floating") return m;
            return "embedded";
        }

        public static string NormalizeFloatStyle(string style)
        {
            string s = (style ?? "").Trim().ToLowerInvariant();
            if (s == "bar" || s == "panel") return s;
            return "capsule";
        }

        public static string NormalizeAlign(string align)
        {
            string a = (align ?? "").Trim().ToLowerInvariant();
            if (a == "left" || a == "right") return a;
            return "center";
        }

        public static string ModeLabel(string mode)
        {
            switch (NormalizeMode(mode))
            {
                case "immersive": return "沉浸";
                case "dock": return "Dock";
                case "floating": return "悬浮";
                default: return "内嵌";
            }
        }

        public static string FloatStyleLabel(string style)
        {
            switch (NormalizeFloatStyle(style))
            {
                case "bar": return "透明歌词条";
                case "panel": return "歌词面板";
                default: return "胶囊";
            }
        }

        public static string AlignLabel(string align)
        {
            switch (NormalizeAlign(align))
            {
                case "left": return "左对齐";
                case "right": return "右对齐";
                default: return "居中";
            }
        }
    }

    public sealed class LyricWord
    {
        public string Text = "";
        public long StartMs;
        public long EndMs;
    }

    public sealed class LyricLine
    {
        public long TimeMs;
        public long EndMs;
        public string Text = "";
        public string Aux = "";
        public List<LyricWord> Words;
    }

    public sealed class LyricsDocument
    {
        public string Source = "";
        // v18.49.0：歌词来源类型；lxmine 表示来自 LxMine 本机歌词接口（与软件内同源同版本）
        public string Origin = "";
        public string CoverUrl = "";
        public string TrackTitle = "";
        public string TrackArtist = "";
        public List<LyricLine> Lines = new List<LyricLine>();

        public int FindIndex(long positionMs)
        {
            if (Lines == null || Lines.Count == 0) return -1;
            int lo = 0, hi = Lines.Count - 1, ans = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (Lines[mid].TimeMs <= positionMs) { ans = mid; lo = mid + 1; }
                else hi = mid - 1;
            }
            return ans;
        }
    }

    public sealed class LyricsFetchState
    {
        public int Generation;
        public string TrackKey = "";
        public string Status = "idle"; // idle / loading / ready / none
        public string Error = "";
        public LyricsDocument Doc;
        public string CoverPath = "";
    }

    /// <summary>
    /// v18.46：歌词解析与多源加载。支持本地单层目录 .lrc、磁盘缓存、网易云音乐（含翻译）和 LRCLIB；
    /// 普通逐行 LRC 在界面层按本行时间区间模拟逐字高亮，增强 LRC / YRC 的字级时间戳会被解析保留。
    /// </summary>
    public static class TaskbarLyricsLibrary
    {
        private static readonly object _gate = new object();
        private static readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private static readonly Dictionary<string, LyricsDocument> _mem = new Dictionary<string, LyricsDocument>();
        private static int _generation;
        private static volatile LyricsFetchState _state = new LyricsFetchState();
        private static readonly Regex _timeTag = new Regex(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);
        private static readonly Regex _wordTag = new Regex(@"<(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?>", RegexOptions.Compiled);

        public static string CacheDir
        {
            get
            {
                string dir = Path.Combine(AppPaths.DataDir, "lyrics_cache");
                try { Directory.CreateDirectory(dir); } catch { }
                return dir;
            }
        }

        public static LyricsFetchState Current { get { return _state; } }

        public static string TrackKey(string title, string artist)
        {
            return NormalizeText(title) + "|" + NormalizeText(artist);
        }

        public static void Clear()
        {
            lock (_gate)
            {
                Interlocked.Increment(ref _generation);
                _state = new LyricsFetchState();
            }
        }

        /// <summary>切歌时调用；同一首歌不重复请求。force=true 时清理该曲缓存并重新联网匹配。</summary>
        public static void Request(string title, string artist, long durationMs, string localDir, bool force)
        {
            Request(title, artist, durationMs, localDir, force, "");
        }

        /// <summary>
        /// 适配 QQ 音乐 / 网易云 / 酷狗 / 酷我 / 汽水等平台：platform 为当前播放平台 key（qqmusic/cloudmusic/kugou/...），
        /// 歌词匹配时优先使用与播放平台一致的歌词源，再回退其它在线源与 LRCLIB。
        /// </summary>
        public static void Request(string title, string artist, long durationMs, string localDir, bool force, string platform)
        {
            string key = TrackKey(title, artist);
            if (key == "|") { Clear(); return; }
            string cacheBase = CacheBase(key);
            lock (_gate)
            {
                if (!force && _state != null && _state.TrackKey == key && _state.Status != "idle") return;
                if (force)
                {
                    _mem.Remove(key);
                    try { if (File.Exists(cacheBase + ".json")) File.Delete(cacheBase + ".json"); } catch { }
                    try { if (File.Exists(cacheBase + ".cover")) File.Delete(cacheBase + ".cover"); } catch { }
                }
                int gen = Interlocked.Increment(ref _generation);
                _state = new LyricsFetchState
                {
                    Generation = gen,
                    TrackKey = key,
                    Status = "loading",
                    CoverPath = File.Exists(cacheBase + ".cover") ? cacheBase + ".cover" : ""
                };
                // 内存缓存直接命中
                LyricsDocument mem;
                if (_mem.TryGetValue(key, out mem) && mem != null && mem.Lines != null && mem.Lines.Count > 0)
                {
                    _state.Status = "ready";
                    _state.Doc = mem;
                    return;
                }
                string capTitle = title ?? "", capArtist = artist ?? "", capLocal = localDir ?? "";
                string capPlatform = platform ?? "";
                long capDur = durationMs;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    LyricsFetchState result = LoadTrack(gen, key, cacheBase, capTitle, capArtist, capDur, capLocal, capPlatform);
                    lock (_gate)
                    {
                        if (gen != _generation) return;
                        _state = result;
                        if (result.Doc != null) _mem[key] = result.Doc;
                    }
                });
            }
        }

        private static string CacheBase(string key)
        {
            try
            {
                using (MD5 md5 = MD5.Create())
                {
                    byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(key ?? ""));
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                    return Path.Combine(CacheDir, sb.ToString());
                }
            }
            catch { return Path.Combine(Path.GetTempPath(), "zw_lyrics_tmp"); }
        }

        // ───────────────────────── v18.49.0 LxMine 同源歌词与封面 ─────────────────────────

        private const int LxApiPreferredPort = 3000;
        private const int LxApiPortCount = 3;
        private static int _lxApiPort;
        private static readonly Regex LxStdStamp = new Regex(@"\[(\d{1,3}):(\d{1,2}(?:[.:]\d{1,3})?)\]", RegexOptions.Compiled);
        private static readonly Regex LxOffsetRx = new Regex(@"\[offset:([+-]?\d+)\]", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex LxEnhancedRx = new Regex(@"^\[(\d+),(\d+)\](.*)$", RegexOptions.Compiled);
        private static readonly Regex LxYrcWord = new Regex(@"\((-?\d+),(-?\d+)(?:,-?\d+)?\)([^(\n]*)", RegexOptions.Compiled);
        private static readonly Regex LxKrcWord = new Regex(@"<(-?\d+),(-?\d+)(?:,-?\d+)?>([^<\n]*)", RegexOptions.Compiled);
        private static readonly Regex LxQrcWord = new Regex(@"([^(\n]+)\((-?\d+),(-?\d+)\)", RegexOptions.Compiled);
        private static readonly Regex LxRelWord = new Regex(@"<(-?\d+),(-?\d+)(?:,-?\d+)?>([^<\n]*)", RegexOptions.Compiled);
        private static readonly Regex LxInlineWord = new Regex(@"<(\d{1,3}):(\d{2}(?:[.:]\d{1,3})?)>([^<]*)", RegexOptions.Compiled);
        private static readonly Regex LxStripBrackets = new Regex(@"\[[^\]]*\]", RegexOptions.Compiled);
        private static readonly Regex LxStripInlineTags = new Regex(@"<\d{1,3}:\d{2}(?:[.:]\d{1,3})?>|<-?\d+,-?\d+(?:,-?\d+)?>", RegexOptions.Compiled);
        private static readonly Regex LxStripEnhancedTags = new Regex(@"[<(]-?\d+,-?\d+(?:,-?\d+)?[>)]", RegexOptions.Compiled);
        private static readonly Regex LxPunctOnly = new Regex(@"^[\/\\\-—–_~·•\s]+$", RegexOptions.Compiled);

        /// <summary>v18.49.0：LxMine 曲目专属缓存键（按音源 + 曲目 ID 区分，避免与在线库版本混淆）。</summary>
        public static string LxTrackKey(string source, string id, string title, string artist)
        {
            return "lx|" + (source ?? "").Trim().ToLowerInvariant() + "|" + (id ?? "").Trim() + "|" + TrackKey(title, artist);
        }

        /// <summary>
        /// v18.49.0：请求与 LxMine 软件内完全一致的歌词与封面。
        /// 歌词来自 LxMine 内置本机 HTTP 服务（与软件当前曲目同音源、同曲目 ID、同格式），
        /// 封面来自 LxMine announce 返回的当前曲目 coverUrl；LxMine 不可用时才回退原有在线歌词库。
        /// </summary>
        public static void RequestLxMine(string source, string id, string mid, string hash, string numericId, string coverUrl,
            string title, string artist, long durationMs, string localDir, bool force)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(source)) { Clear(); return; }
            string key = LxTrackKey(source, id, title, artist);
            string cacheBase = CacheBase(key);
            lock (_gate)
            {
                if (!force && _state != null && _state.TrackKey == key && _state.Status != "idle") return;
                if (force)
                {
                    _mem.Remove(key);
                    try { if (File.Exists(cacheBase + ".json")) File.Delete(cacheBase + ".json"); } catch { }
                    try { if (File.Exists(cacheBase + ".cover")) File.Delete(cacheBase + ".cover"); } catch { }
                }
                int gen = Interlocked.Increment(ref _generation);
                _state = new LyricsFetchState
                {
                    Generation = gen,
                    TrackKey = key,
                    Status = "loading",
                    CoverPath = File.Exists(cacheBase + ".cover") ? cacheBase + ".cover" : ""
                };
                LyricsDocument mem;
                if (_mem.TryGetValue(key, out mem) && mem != null && mem.Lines != null && mem.Lines.Count > 0)
                {
                    _state.Status = "ready";
                    _state.Doc = mem;
                    return;
                }
                string capSource = source ?? "", capId = id ?? "", capMid = mid ?? "", capHash = hash ?? "";
                string capNum = numericId ?? "", capCover = coverUrl ?? "";
                string capTitle = title ?? "", capArtist = artist ?? "", capLocal = localDir ?? "";
                long capDur = durationMs;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    LyricsFetchState result = LoadTrackLx(gen, key, cacheBase, capSource, capId, capMid, capHash, capNum, capCover,
                        capTitle, capArtist, capDur, capLocal);
                    lock (_gate)
                    {
                        if (gen != _generation) return;
                        _state = result;
                        if (result.Doc != null) _mem[key] = result.Doc;
                    }
                });
            }
        }

        private static LyricsFetchState LoadTrackLx(int gen, string key, string cacheBase, string src, string id, string mid,
            string hash, string num, string coverUrl, string title, string artist, long durationMs, string localDir)
        {
            LyricsFetchState st = new LyricsFetchState();
            st.Generation = gen;
            st.TrackKey = key;
            st.CoverPath = File.Exists(cacheBase + ".cover") ? cacheBase + ".cover" : "";
            try
            {
                LyricsDocument cached = null;
                if (File.Exists(cacheBase + ".json"))
                {
                    try
                    {
                        cached = _json.Deserialize<LyricsDocument>(File.ReadAllText(cacheBase + ".json", Encoding.UTF8));
                        if (cached == null || cached.Lines == null || cached.Lines.Count == 0) cached = null;
                    }
                    catch { cached = null; }
                }
                // 1) 本机缓存中已有一份 LxMine 同源歌词
                if (cached != null && cached.Origin == "lxmine")
                {
                    RefreshLineEndTimes(cached);
                    EnsureLxCachedCover(cacheBase, coverUrl, cached.CoverUrl, false);
                    st.Doc = cached;
                    st.Status = "ready";
                    st.CoverPath = File.Exists(cacheBase + ".cover") ? cacheBase + ".cover" : "";
                    return st;
                }

                // 2) 调用 LxMine 本机歌词接口，取得与软件当前显示的同一份歌词（不转换繁简、不过滤片头制作信息）
                string err = "";
                LyricsDocument lx = FetchLxMineLyric(src, id, mid, hash, num, durationMs, out err);
                if (lx != null && lx.Lines != null && lx.Lines.Count > 0)
                {
                    lx.Origin = "lxmine";
                    if (!string.IsNullOrEmpty(coverUrl)) lx.CoverUrl = coverUrl;
                    else if (string.IsNullOrEmpty(lx.CoverUrl) && cached != null) lx.CoverUrl = cached.CoverUrl;
                    EnsureLxCachedCover(cacheBase, lx.CoverUrl, "", true);
                    st.Doc = lx;
                    st.Status = "ready";
                    st.CoverPath = File.Exists(cacheBase + ".cover") ? cacheBase + ".cover" : "";
                    try { File.WriteAllText(cacheBase + ".json", _json.Serialize(lx), Encoding.UTF8); } catch { }
                    return st;
                }

                // 3) LxMine 接口暂不可用：先用此前在线兜底缓存，否则走原有在线歌词库
                if (cached != null)
                {
                    RefreshLineEndTimes(cached);
                    st.Doc = cached;
                    st.Status = "ready";
                    st.CoverPath = File.Exists(cacheBase + ".cover") ? cacheBase + ".cover" : "";
                    return st;
                }
                LyricsFetchState fb = LoadTrack(gen, key, cacheBase, title, artist, durationMs, localDir, "");
                if (fb != null && fb.Doc != null && fb.Doc.Lines != null && fb.Doc.Lines.Count > 0)
                {
                    if (!string.IsNullOrEmpty(coverUrl)) EnsureLxCachedCover(cacheBase, coverUrl, "", true);
                    fb.TrackKey = key;
                    fb.CoverPath = File.Exists(cacheBase + ".cover") ? cacheBase + ".cover" : "";
                    return fb;
                }
                st.Status = "none";
                st.Error = !string.IsNullOrEmpty(err) ? err : "未找到匹配歌词";
                return st;
            }
            catch (Exception ex)
            {
                st.Status = "none";
                st.Error = ex.Message ?? "歌词加载失败";
                return st;
            }
        }

        private static void EnsureLxCachedCover(string cacheBase, string coverUrl, string fallbackUrl, bool overwrite)
        {
            string target = cacheBase + ".cover";
            try
            {
                if (!overwrite && File.Exists(target) && new FileInfo(target).Length > 512) return;
            }
            catch { }
            string[] urls = new string[] { coverUrl, fallbackUrl };
            for (int i = 0; i < urls.Length; i++)
            {
                string u = (urls[i] ?? "").Trim();
                if (u.Length == 0) continue;
                if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) continue;
                byte[] data = HttpGetBytes(u, 5000, "");
                if (data != null && data.Length > 512)
                {
                    try { File.WriteAllBytes(target, data); return; } catch { }
                }
            }
        }

        private static string LxHttpGet(int port, string pathAndQuery, int timeoutMs)
        {
            HttpWebResponse resp = null;
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + pathAndQuery);
                req.Method = "GET";
                req.UserAgent = "ZhangwaiHub/1.0.10";
                req.Accept = "*/*";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.KeepAlive = false;
                req.Proxy = null;
                resp = (HttpWebResponse)req.GetResponse();
                using (Stream rs = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(rs, Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException wex)
            {
                HttpWebResponse wr = wex.Response as HttpWebResponse;
                if (wr != null)
                {
                    try
                    {
                        using (Stream rs = wr.GetResponseStream())
                        using (StreamReader sr = new StreamReader(rs, Encoding.UTF8))
                            return sr.ReadToEnd();
                    }
                    catch { }
                    finally { try { wr.Close(); } catch { } }
                }
                return null;
            }
            catch { return null; }
            finally { try { if (resp != null) resp.Close(); } catch { } }
        }

        private static bool HasTimedLyric(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return LxStdStamp.IsMatch(text) || Regex.IsMatch(text, @"^\[\d+,\d+\]", RegexOptions.Multiline);
        }

        private static string PickBestLxText(params string[] texts)
        {
            string first = "";
            for (int i = 0; i < texts.Length; i++)
            {
                string t = texts[i] ?? "";
                if (t.Trim().Length == 0) continue;
                if (first.Length == 0) first = t;
                if (HasTimedLyric(t)) return t;
            }
            return first;
        }

        private static LyricsDocument FetchLxMineLyric(string source, string id, string mid, string hash, string numericId, long durationMs, out string error)
        {
            error = "";
            string src = (source ?? "").Trim().ToLowerInvariant();
            string path = null;
            if (src == "tx" || src == "qq")
            {
                string qid = string.IsNullOrEmpty(numericId) ? id : numericId;
                string m = string.IsNullOrEmpty(mid) ? id : mid;
                path = "/api/qq/lyric?mid=" + Uri.EscapeDataString(m) + "&id=" + Uri.EscapeDataString(qid);
            }
            else if (src == "wy" || src == "netease")
            {
                path = "/api/lyric?id=" + Uri.EscapeDataString(id);
            }
            else if (src == "kw" || src == "kuwo")
            {
                path = "/api/lxmine/kuwo/lyric?id=" + Uri.EscapeDataString(id);
            }
            else if (src == "kg" || src == "kugou")
            {
                string h = string.IsNullOrEmpty(hash) ? id : hash;
                path = "/api/kugou/lyric?hash=" + Uri.EscapeDataString(h)
                    + "&duration=" + durationMs.ToString(CultureInfo.InvariantCulture);
                if (!string.IsNullOrEmpty(numericId)) path += "&albumAudioId=" + Uri.EscapeDataString(numericId);
            }
            else if (src == "qishui")
            {
                path = "/api/qishui/lyric?id=" + Uri.EscapeDataString(id);
            }
            else
            {
                error = "当前音源暂不支持 LxMine 同源歌词";
                return null;
            }

            int[] ports;
            if (_lxApiPort > 0)
            {
                ports = new int[] { _lxApiPort };
            }
            else
            {
                ports = new int[LxApiPortCount];
                for (int i = 0; i < LxApiPortCount; i++) ports[i] = LxApiPreferredPort + i;
            }
            for (int i = 0; i < ports.Length; i++)
            {
                int port = ports[i];
                string body = LxHttpGet(port, path, 8000);
                if (string.IsNullOrEmpty(body)) continue;
                IDictionary<string, object> root = null;
                try { root = _json.DeserializeObject(body) as IDictionary<string, object>; } catch { root = null; }
                if (root == null) continue;
                _lxApiPort = port;
                string mainText = PickBestLxText(Str(root, "yrc"), Str(root, "lxlyric"), Str(root, "lyric"), Str(root, "lrc"));
                string trans = Str(root, "tlyric");
                if (trans.Trim().Length == 0) trans = Str(root, "ytlrc");
                string roma = Str(root, "rlyric");
                if (roma.Trim().Length == 0) roma = Str(root, "romalrc");
                if (roma.Trim().Length == 0) roma = Str(root, "yromalrc");
                if (roma.Trim().Length == 0) roma = Str(root, "roma");
                if (mainText.Trim().Length == 0 && trans.Trim().Length == 0 && roma.Trim().Length == 0)
                {
                    string e = Str(root, "error");
                    error = e.Length > 0 ? e : "未找到匹配歌词";
                    return null;
                }
                if (mainText.Trim().Length == 0)
                {
                    mainText = trans;
                    trans = "";
                }
                LyricsDocument doc = ParseLxLrc(mainText, trans, roma, "lxmine-" + src);
                if (doc == null || doc.Lines == null || doc.Lines.Count == 0)
                {
                    error = "歌词内容为空";
                    return null;
                }
                return doc;
            }
            error = "LxMine 本机歌词服务不可用";
            return null;
        }

        private static long JsRound100(long ms)
        {
            if (ms >= 0) return (ms + 50) / 100;
            return -((-ms + 50) / 100);
        }

        private static List<LyricLine> ParseLxRows(string text)
        {
            List<LyricLine> rows = new List<LyricLine>();
            if (string.IsNullOrEmpty(text)) return rows;
            long offset = 0;
            Match om = LxOffsetRx.Match(text);
            if (om.Success) long.TryParse(om.Groups[1].Value, out offset);
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Trim().Length == 0) continue;
                Match en = LxEnhancedRx.Match(line);
                if (en.Success)
                {
                    long lineStart;
                    if (!long.TryParse(en.Groups[1].Value, out lineStart)) continue;
                    lineStart += offset;
                    string payload = en.Groups[3].Value ?? "";
                    List<LyricWord> words = new List<LyricWord>();
                    MatchCollection yrc = LxYrcWord.Matches(payload);
                    MatchCollection krc = LxKrcWord.Matches(payload);
                    if (yrc.Count > 0)
                    {
                        for (int k = 0; k < yrc.Count; k++)
                        {
                            long wStart, wDur;
                            long.TryParse(yrc[k].Groups[1].Value, out wStart);
                            long.TryParse(yrc[k].Groups[2].Value, out wDur);
                            string wt = yrc[k].Groups[3].Value ?? "";
                            if (wt.Length == 0) continue;
                            wStart += offset;
                            if (wDur < 20) wDur = 20;
                            words.Add(new LyricWord { Text = wt, StartMs = Math.Max(0, wStart), EndMs = Math.Max(0, wStart) + wDur });
                        }
                    }
                    else if (krc.Count > 0)
                    {
                        for (int k = 0; k < krc.Count; k++)
                        {
                            long rel, wDur;
                            long.TryParse(krc[k].Groups[1].Value, out rel);
                            long.TryParse(krc[k].Groups[2].Value, out wDur);
                            string wt = krc[k].Groups[3].Value ?? "";
                            if (wt.Length == 0) continue;
                            long wStart = lineStart + rel;
                            if (wDur < 20) wDur = 20;
                            words.Add(new LyricWord { Text = wt, StartMs = Math.Max(0, wStart), EndMs = Math.Max(0, wStart) + wDur });
                        }
                    }
                    else
                    {
                        MatchCollection qrc = LxQrcWord.Matches(payload);
                        for (int k = 0; k < qrc.Count; k++)
                        {
                            string wt = qrc[k].Groups[1].Value ?? "";
                            long wStart, wDur;
                            long.TryParse(qrc[k].Groups[2].Value, out wStart);
                            long.TryParse(qrc[k].Groups[3].Value, out wDur);
                            if (wt.Length == 0) continue;
                            wStart += offset;
                            if (wDur < 20) wDur = 20;
                            words.Add(new LyricWord { Text = wt, StartMs = Math.Max(0, wStart), EndMs = Math.Max(0, wStart) + wDur });
                        }
                    }
                    string body;
                    if (words.Count > 0)
                    {
                        StringBuilder wb = new StringBuilder();
                        for (int k = 0; k < words.Count; k++) wb.Append(words[k].Text);
                        body = wb.ToString().Trim();
                    }
                    else
                    {
                        body = LxStripEnhancedTags.Replace(payload, "").Trim();
                    }
                    if (body.Length == 0) continue;
                    LyricLine el = new LyricLine();
                    el.TimeMs = Math.Max(0, lineStart);
                    el.Text = body;
                    el.Words = words.Count > 0 ? words : null;
                    rows.Add(el);
                    continue;
                }

                MatchCollection stamps = LxStdStamp.Matches(line);
                if (stamps.Count == 0) continue;
                string stripped = LxStripBrackets.Replace(line, "");
                MatchCollection relWords = LxRelWord.Matches(stripped);
                MatchCollection inlineWords = relWords.Count == 0 ? LxInlineWord.Matches(stripped) : null;
                string sbody = LxStripInlineTags.Replace(stripped, "").Trim();
                if (sbody.Length == 0) continue;
                for (int s = 0; s < stamps.Count; s++)
                {
                    string secRaw = stamps[s].Groups[2].Value.Replace(':', '.');
                    double sec;
                    if (!double.TryParse(secRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out sec)) continue;
                    long tmin;
                    long.TryParse(stamps[s].Groups[1].Value, out tmin);
                    long time = (long)((tmin * 60.0 + sec) * 1000.0) + offset;
                    if (time < 0) time = 0;
                    List<LyricWord> words = new List<LyricWord>();
                    if (relWords.Count > 0)
                    {
                        for (int k = 0; k < relWords.Count; k++)
                        {
                            long rel, wDur;
                            long.TryParse(relWords[k].Groups[1].Value, out rel);
                            long.TryParse(relWords[k].Groups[2].Value, out wDur);
                            string wt = relWords[k].Groups[3].Value ?? "";
                            if (wt.Length == 0) continue;
                            if (wDur < 20) wDur = 20;
                            words.Add(new LyricWord { Text = wt, StartMs = Math.Max(0, time + rel), EndMs = Math.Max(0, time + rel) + wDur });
                        }
                    }
                    else if (inlineWords != null && inlineWords.Count > 0)
                    {
                        for (int k = 0; k < inlineWords.Count; k++)
                        {
                            string wt = inlineWords[k].Groups[3].Value ?? "";
                            if (wt.Length == 0) continue;
                            long imin;
                            long.TryParse(inlineWords[k].Groups[1].Value, out imin);
                            double isec;
                            double.TryParse(inlineWords[k].Groups[2].Value.Replace(':', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out isec);
                            long wStart = (long)((imin * 60.0 + isec) * 1000.0) + offset;
                            long nextStart = wStart + 360;
                            if (k + 1 < inlineWords.Count)
                            {
                                long nmin;
                                long.TryParse(inlineWords[k + 1].Groups[1].Value, out nmin);
                                double nsec;
                                double.TryParse(inlineWords[k + 1].Groups[2].Value.Replace(':', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out nsec);
                                nextStart = (long)((nmin * 60.0 + nsec) * 1000.0) + offset;
                            }
                            long wDur = Math.Max(20, nextStart - wStart);
                            words.Add(new LyricWord { Text = wt, StartMs = Math.Max(0, wStart), EndMs = Math.Max(0, wStart) + wDur });
                        }
                    }
                    LyricLine ll = new LyricLine();
                    ll.TimeMs = time;
                    ll.Text = sbody;
                    ll.Words = words.Count > 0 ? words : null;
                    rows.Add(ll);
                }
            }
            rows.Sort(delegate(LyricLine a, LyricLine b) { return a.TimeMs.CompareTo(b.TimeMs); });
            return rows;
        }

        private static void MergeLxAux(List<LyricLine> main, string auxText, int maxDiffMs)
        {
            if (main == null || main.Count == 0 || string.IsNullOrEmpty(auxText)) return;
            List<LyricLine> aux = ParseLxRows(auxText);
            if (aux.Count == 0) return;
            Dictionary<long, string> exact = new Dictionary<long, string>();
            for (int i = 0; i < aux.Count; i++) exact[JsRound100(aux[i].TimeMs)] = aux[i].Text ?? "";
            for (int i = 0; i < main.Count; i++)
            {
                LyricLine line = main[i];
                string t = null;
                string ex;
                if (exact.TryGetValue(JsRound100(line.TimeMs), out ex)) t = ex;
                if (string.IsNullOrEmpty(t))
                {
                    int bestDiff = int.MaxValue;
                    string bestText = null;
                    for (int j = 0; j < aux.Count; j++)
                    {
                        long diff = Math.Abs(aux[j].TimeMs - line.TimeMs);
                        if (diff <= maxDiffMs && diff < bestDiff) { bestDiff = (int)diff; bestText = aux[j].Text; }
                    }
                    t = bestText;
                }
                t = (t ?? "").Trim();
                if (t.Length == 0 || t == (line.Text ?? "") || LxPunctOnly.IsMatch(t)) continue;
                line.Aux = t;
            }
        }

        /// <summary>
        /// v18.49.0：按 LxMine 前端的 parseLrc / mergeLyricAux 语义解析歌词：
        /// 支持 [mm:ss.xx] 标准 LRC、[start,dur](...) YRC、&lt;rel,dur&gt; KRC、文本(start,dur) QRC；
        /// [offset] 按 LxMine 语义相加；原样保留繁简与片头制作信息；翻译/罗马音按 100ms 精确匹配，否则 650ms 内最近时间合并。
        /// </summary>
        /// <summary>
        /// 标准 LRC 没有逐字时间轴时，按「本句到下一句的时间间隔」模拟逐字进度，避免固定 len*380ms 让高亮明显跑在演唱前面。
        /// 超长间奏（下一句间隔远大于本句可演唱长度）时在上限内完成高亮，避免整段间奏都在缓慢填充。
        /// </summary>
        public static long SimulatedLineEndMs(long startMs, long nextTimeMs, int charCount)
        {
            if (charCount < 1) charCount = 4;
            long est = (long)charCount * 750L + 500L;
            if (est < 1500L) est = 1500L;
            if (est > 12000L) est = 12000L;
            if (nextTimeMs > startMs)
            {
                long interval = nextTimeMs - startMs;
                long span = Math.Min((long)Math.Round(interval * 0.94), est);
                if (span < 300L) span = Math.Min(300L, interval);
                if (span < 100L) span = 100L;
                return startMs + span;
            }
            return startMs + est;
        }

        /// <summary>
        /// 本句逐字进度：有逐字时间轴（QRC/YRC/KRC/行内时间标签）时按字词实际起止时间换算成文本填充比例；
        /// 没有逐字时间轴时按本句模拟起止时间线性推进。
        /// </summary>
        public static float LineProgress(LyricLine cur, long positionMs)
        {
            if (cur == null) return 0f;
            if (cur.Words != null && cur.Words.Count > 0)
            {
                string lineText = cur.Text ?? "";
                int total = lineText.Length;
                int sum = 0;
                for (int i = 0; i < cur.Words.Count; i++)
                {
                    LyricWord w = cur.Words[i];
                    if (w != null && !string.IsNullOrEmpty(w.Text)) sum += w.Text.Length;
                }
                if (total > 0 && sum == total)
                {
                    int consumed = 0;
                    for (int i = 0; i < cur.Words.Count; i++)
                    {
                        LyricWord w = cur.Words[i];
                        if (w == null || string.IsNullOrEmpty(w.Text)) continue;
                        int wl = w.Text.Length;
                        int startChar = consumed;
                        consumed += wl;
                        if (positionMs >= w.EndMs)
                            continue;
                        if (positionMs <= w.StartMs)
                            return Math.Max(0f, Math.Min(1f, startChar / (float)total));
                        long wSpan = Math.Max(1L, w.EndMs - w.StartMs);
                        float wf = (float)(positionMs - w.StartMs) / wSpan;
                        if (wf < 0f) wf = 0f;
                        if (wf > 1f) wf = 1f;
                        return Math.Max(0f, Math.Min(1f, (startChar + wl * wf) / (float)total));
                    }
                    return positionMs >= cur.TimeMs ? 1f : 0f;
                }
            }
            long span = Math.Max(300L, cur.EndMs - cur.TimeMs);
            float sp = (float)(positionMs - cur.TimeMs) / span;
            if (sp < 0f) sp = 0f;
            if (sp > 1f) sp = 1f;
            return sp;
        }

        /// <summary>缓存歌词载入时按当前规则重算每句结束时间，兼容旧缓存里过短的 EndMs。</summary>
        public static void RefreshLineEndTimes(LyricsDocument doc)
        {
            if (doc == null || doc.Lines == null || doc.Lines.Count == 0) return;
            for (int i = 0; i < doc.Lines.Count; i++)
            {
                LyricLine cur = doc.Lines[i];
                if (cur == null) continue;
                if (cur.Words != null && cur.Words.Count > 0)
                {
                    long wend = cur.Words[cur.Words.Count - 1].EndMs;
                    if (wend > cur.TimeMs) { cur.EndMs = wend; continue; }
                }
                long nextTime = i + 1 < doc.Lines.Count ? doc.Lines[i + 1].TimeMs : cur.TimeMs + 8000;
                int len = string.IsNullOrEmpty(cur.Text) ? 4 : cur.Text.Length;
                cur.EndMs = SimulatedLineEndMs(cur.TimeMs, nextTime, len);
            }
        }

        private static LyricsDocument ParseLxLrc(string mainText, string transText, string romaText, string sourceLabel)
        {
            List<LyricLine> rows = ParseLxRows(mainText);
            if (rows.Count == 0) return null;
            if (!string.IsNullOrEmpty(transText) && transText.Trim().Length > 0) MergeLxAux(rows, transText, 650);
            else if (!string.IsNullOrEmpty(romaText) && romaText.Trim().Length > 0) MergeLxAux(rows, romaText, 650);
            RefreshLineEndTimes(new LyricsDocument { Lines = rows });
            LyricsDocument doc = new LyricsDocument();
            doc.Source = sourceLabel ?? "lxmine";
            doc.Origin = "lxmine";
            doc.Lines = rows;
            return doc;
        }

        /// <summary>供自检使用：验证 LxMine 同源解析规则（保留繁简与制作信息、offset 相加、650ms 翻译合并）。</summary>
        public static bool SelfTestLx(out string detail)
        {
            detail = "";
            try
            {
                string lrc = "[offset:500]\n[00:00.00]過火 - 張信哲\n[00:09.23]詞：陳佳明\n[00:20.00]是否對你承諾了太多\n[00:24.00]還是原本給的就不夠";
                string tr = "[00:20.40]Did I promise you too much";
                LyricsDocument doc = ParseLxLrc(lrc, tr, "", "lxmine-tx");
                if (doc == null || doc.Lines.Count != 4) { detail = "lines=" + (doc == null ? -1 : doc.Lines.Count); return false; }
                if (doc.Lines[0].TimeMs != 500 || doc.Lines[2].TimeMs != 20500) { detail = "offset t0=" + doc.Lines[0].TimeMs + " t2=" + doc.Lines[2].TimeMs; return false; }
                if (doc.Lines[0].Text != "過火 - 張信哲" || doc.Lines[1].Text != "詞：陳佳明") { detail = "text=" + doc.Lines[0].Text; return false; }
                if (doc.Lines[2].Aux != "Did I promise you too much") { detail = "aux=" + doc.Lines[2].Aux; return false; }
                // 标准 LRC 逐字模拟按「到下一句的时间间隔」推进，不再被 len*380ms 提前截断
                if (doc.Lines[2].EndMs != 24260) { detail = "lineEnd=" + doc.Lines[2].EndMs; return false; }
                float midProg = LineProgress(doc.Lines[2], 22400);
                if (midProg < 0.45f || midProg > 0.55f) { detail = "midProg=" + midProg.ToString("0.000"); return false; }
                // 逐字时间轴（YRC/QRC/KRC）按字词实际时间换算填充比例
                LyricsDocument wd = ParseLxLrc("[0,4000](0,500)你(500,1500)好(2000,2000)吗", "", "", "selftest");
                if (wd == null || wd.Lines.Count != 1 || wd.Lines[0].Words == null || wd.Lines[0].Words.Count != 3 || wd.Lines[0].Text != "你好吗")
                { detail = "wordDoc"; return false; }
                float wp1 = LineProgress(wd.Lines[0], 250);
                float wp2 = LineProgress(wd.Lines[0], 3000);
                if (Math.Abs(wp1 - 0.1667f) > 0.02f || Math.Abs(wp2 - 0.8333f) > 0.02f) { detail = "wordProg=" + wp1.ToString("0.000") + "/" + wp2.ToString("0.000"); return false; }
                detail = "lines=4 offset+500 aux650 end24260 wordProg ok";
                return true;
            }
            catch (Exception ex) { detail = ex.Message; return false; }
        }

        private static LyricsFetchState LoadTrack(int gen, string key, string cacheBase, string title, string artist, long durationMs, string localDir, string platform)
        {
            LyricsFetchState st = new LyricsFetchState();
            st.Generation = gen;
            st.TrackKey = key;
            st.CoverPath = File.Exists(cacheBase + ".cover") ? cacheBase + ".cover" : "";
            try
            {
                // 1) 自定义本地单层目录 .lrc（最高优先级）
                if (!string.IsNullOrEmpty(localDir) && Directory.Exists(localDir))
                {
                    LyricsDocument local = TryLocalLrc(localDir, title, artist);
                    if (local != null)
                    {
                        st.Doc = local;
                        st.Status = "ready";
                        return st;
                    }
                }

                // 2) 磁盘缓存
                if (File.Exists(cacheBase + ".json"))
                {
                    try
                    {
                        string js = File.ReadAllText(cacheBase + ".json", Encoding.UTF8);
                        LyricsDocument doc = _json.Deserialize<LyricsDocument>(js);
                        // 旧缓存可能保存过偏短的 EndMs：载入时一律按当前模拟规则重算
                        if (doc != null && doc.Lines != null) RefreshLineEndTimes(doc);
                        if (doc != null && doc.Lines != null && doc.Lines.Count > 0 && !IsStaleLyricsDoc(doc))
                        {
                            st.Doc = doc;
                            st.Status = "ready";
                            return st;
                        }
                        // 旧版本缓存（含片头制作信息/纯音乐占位/伴奏版歌词）直接丢弃，重新在线匹配
                        try { File.Delete(cacheBase + ".json"); } catch { }
                        try { if (File.Exists(cacheBase + ".cover")) File.Delete(cacheBase + ".cover"); } catch { }
                    }
                    catch { }
                }

                // 3) 在线多源：按当前播放平台优先匹配（QQ 音乐 / 网易云 / 酷狗）+ LRCLIB
                LyricsDocument online = FetchOnline(title, artist, durationMs, cacheBase, platform);
                if (online != null && online.Lines != null && online.Lines.Count > 0)
                {
                    st.Doc = online;
                    st.Status = "ready";
                    st.CoverPath = File.Exists(cacheBase + ".cover") ? cacheBase + ".cover" : "";
                    try { File.WriteAllText(cacheBase + ".json", _json.Serialize(online), Encoding.UTF8); } catch { }
                    return st;
                }
                st.Status = "none";
                st.Error = "未找到匹配歌词";
            }
            catch (Exception ex)
            {
                st.Status = "none";
                st.Error = ex.Message ?? "歌词加载失败";
            }
            return st;
        }

        // ───────────────────────── 本地 LRC ─────────────────────────

        private static LyricsDocument TryLocalLrc(string dir, string title, string artist)
        {
            try
            {
                string[] files = Directory.GetFiles(dir, "*.lrc", SearchOption.TopDirectoryOnly);
                string nt = NormalizeText(title);
                if (nt.Length == 0 || files.Length == 0) return null;
                string best = null; int bestScore = 0;
                for (int i = 0; i < files.Length; i++)
                {
                    string name = Path.GetFileNameWithoutExtension(files[i]);
                    string nf = NormalizeText(name);
                    int score = 0;
                    if (nf == nt) score = 100;
                    else if (nf.IndexOf(nt, StringComparison.Ordinal) >= 0) score = 70;
                    else if (nt.IndexOf(nf, StringComparison.Ordinal) >= 0 && nf.Length >= 2) score = 50;
                    string na = NormalizeText(artist);
                    if (score > 0 && na.Length > 0 && nf.IndexOf(na, StringComparison.Ordinal) >= 0) score += 10;
                    if (score > bestScore) { bestScore = score; best = files[i]; }
                }
                if (best == null || bestScore < 50) return null;
                string text = ReadTextAuto(best);
                LyricsDocument doc = ParseLrc(text, null);
                if (doc == null || doc.Lines.Count == 0) return null;
                doc.Source = "本地歌词";
                doc.CoverUrl = "";
                return doc;
            }
            catch { return null; }
        }

        private static string ReadTextAuto(string path)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                    return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
                if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                    return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
                if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
                    return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
                try
                {
                    UTF8Encoding strict = new UTF8Encoding(false, true);
                    return strict.GetString(bytes);
                }
                catch { }
                try { return Encoding.GetEncoding(936).GetString(bytes); } catch { }
                return Encoding.Default.GetString(bytes);
            }
            catch { return ""; }
        }

        // ───────────────────────── 在线歌词源 ─────────────────────────

        private sealed class Candidate
        {
            public string Source = "";
            public string Id = "";
            public string Title = "";
            public string Artist = "";
            public string Album = "";
            public string CoverUrl = "";
            public long DurationMs;
            public string SyncedLyrics = "";
            public string Translation = "";
            public int Score;
            public int Order;
        }

        private static LyricsDocument FetchOnline(string title, string artist, long durationMs, string cacheBase, string platform)
        {
            Candidate best = null;
            string plat = (platform ?? "").Trim().ToLowerInvariant();
            // 平台优先顺序：QQ 音乐 / 酷狗先走与播放平台同源的歌词库，其它平台默认网易云优先；任何一步找到高匹配即停止，减少等待
            List<string> order = new List<string>();
            if (plat == "qqmusic") { order.Add("qq"); order.Add("netease"); order.Add("kugou"); }
            else if (plat == "kugou") { order.Add("kugou"); order.Add("netease"); order.Add("qq"); }
            else { order.Add("netease"); order.Add("qq"); order.Add("kugou"); }
            for (int si = 0; si < order.Count; si++)
            {
                Candidate c = null;
                try
                {
                    if (order[si] == "qq") c = FetchQQMusic(title, artist, durationMs);
                    else if (order[si] == "netease") c = FetchNetEase(title, artist, durationMs);
                    else if (order[si] == "kugou") c = FetchKugou(title, artist, durationMs);
                }
                catch { c = null; }
                if (c != null && !string.IsNullOrEmpty(c.SyncedLyrics) && c.Score >= 50)
                {
                    if (best == null || c.Score > best.Score + 4) best = c;
                    if (best.Score >= 84) break;
                }
            }
            if (best == null || best.Score < 72)
            {
                try
                {
                    Candidate lr = FetchLrclib(title, artist, durationMs);
                    if (lr != null && !string.IsNullOrEmpty(lr.SyncedLyrics) && (best == null || lr.Score > best.Score + 6)) best = lr;
                }
                catch { }
            }
            if (best == null) return null;

            // 下载专辑封面（网易云/QQ 候选带封面 URL；SMTC 自带封面会优先在界面层使用）
            if (!string.IsNullOrEmpty(best.CoverUrl))
            {
                try
                {
                    string referer = best.Source == "QQ音乐" ? "https://y.qq.com/" : "https://music.163.com/";
                    byte[] data = HttpGetBytes(best.CoverUrl, 2600, referer);
                    if (data != null && data.Length > 512)
                        File.WriteAllBytes(cacheBase + ".cover", data);
                }
                catch { }
            }

            LyricsDocument doc = ParseLrc(best.SyncedLyrics, best.Translation);
            if (doc == null) return null;
            doc.Source = best.Source;
            doc.CoverUrl = best.CoverUrl ?? "";
            doc.TrackTitle = best.Title ?? title ?? "";
            doc.TrackArtist = best.Artist ?? artist ?? "";
            return doc;
        }

        private sealed class QQSearchItem
        {
            public string Mid = "";
            public string Id = "";
            public string Name = "";
            public string Singer = "";
            public int Score;
        }

        /// <summary>QQ 音乐在线歌词源：smartbox 搜索 + fcg_query_lyric_new 歌词（含翻译）+ 单曲详情补专辑封面。</summary>
        private static Candidate FetchQQMusic(string title, string artist, long durationMs)
        {
            string q = ((title ?? "") + " " + (artist ?? "")).Trim();
            if (q.Length == 0) return null;
            List<QQSearchItem> cands = new List<QQSearchItem>();
            AddQQSearchCandidates(q, title, artist, durationMs, cands);
            // smartbox 对「歌名+歌手」有时只返回一条翻奏/鼓谱结果（如《圣诞星 周杰伦》），再用纯歌名补搜合并候选
            bool hasStrong = false;
            for (int i = 0; i < cands.Count; i++) if (cands[i].Score >= 84) { hasStrong = true; break; }
            string plainTitle = (title ?? "").Trim();
            if (!hasStrong && plainTitle.Length > 0 && plainTitle != q)
                AddQQSearchCandidates(plainTitle, title, artist, durationMs, cands);
            if (cands.Count == 0) return null;
            cands.Sort(delegate(QQSearchItem a, QQSearchItem b) { return b.Score.CompareTo(a.Score); });
            int tries = Math.Min(3, cands.Count);
            for (int ci = 0; ci < tries; ci++)
            {
                QQSearchItem it = cands[ci];
                if (it.Score < 50) break;
                string lbody = HttpGetString("https://c.y.qq.com/lyric/fcgi-bin/fcg_query_lyric_new.fcg?songmid=" + Uri.EscapeDataString(it.Mid)
                    + "&format=json&nobase64=1&g_tk=5381", 5500, "https://y.qq.com/");
                if (string.IsNullOrEmpty(lbody)) continue;
                string lrc = "";
                string trans = "";
                try
                {
                    object lroot = _json.DeserializeObject(lbody);
                    lrc = Str(lroot as IDictionary<string, object>, "lyric");
                    trans = Str(lroot as IDictionary<string, object>, "trans");
                }
                catch { continue; }
                if (lrc.Length == 0) continue;
                if (lrc.IndexOf('[') < 0)
                {
                    string decoded = TryDecodeBase64Utf8(lrc);
                    if (decoded.Length > 0) lrc = decoded;
                }
                if (trans.IndexOf('[') < 0 && trans.Length > 0)
                {
                    string decodedT = TryDecodeBase64Utf8(trans);
                    if (decodedT.Length > 0) trans = decodedT;
                }
                lrc = DecodeBasicHtml(lrc);
                trans = DecodeBasicHtml(trans ?? "");
                if (!HasTimedLyric(lrc)) continue;
                if (Regex.IsMatch(lrc, @"没有填词的纯音乐|此歌曲为没有填词|纯音乐[，,]?\s*请您?欣赏")) continue;
                string cover = "";
                long qqDur = 0;
                try
                {
                    string dbody = HttpGetString("https://c.y.qq.com/v8/fcg-bin/fcg_play_single_song.fcg?songmid=" + Uri.EscapeDataString(it.Mid) + "&format=json&platform=yqq", 3500, "https://y.qq.com/");
                    object droot = string.IsNullOrEmpty(dbody) ? null : _json.DeserializeObject(dbody);
                    object[] darr = GetMember(droot, "data") as object[];
                    if (darr != null && darr.Length > 0)
                    {
                        IDictionary<string, object> d0 = darr[0] as IDictionary<string, object>;
                        IDictionary<string, object> album = d0 != null ? GetMember(d0, "album") as IDictionary<string, object> : null;
                        string amid = album != null ? Str(album, "mid") : "";
                        if (amid.Length > 0) cover = "https://y.gtimg.cn/music/photo_new/T002R300x300M000" + amid + ".jpg";
                        long sec = d0 != null ? Long(d0, "interval") : 0;
                        if (sec > 0) qqDur = sec * 1000L;
                    }
                }
                catch { }
                Candidate cand = new Candidate();
                cand.Source = "QQ音乐";
                cand.Id = it.Mid;
                cand.Title = it.Name;
                cand.Artist = it.Singer;
                cand.CoverUrl = cover;
                cand.DurationMs = qqDur;
                cand.SyncedLyrics = lrc;
                cand.Translation = trans ?? "";
                cand.Score = ScoreCandidate(title, artist, durationMs, it.Name, it.Singer, qqDur);
                return cand;
            }
            return null;
        }

        private static void AddQQSearchCandidates(string query, string title, string artist, long durationMs, List<QQSearchItem> cands)
        {
            try
            {
                string searchUrl = "https://c.y.qq.com/splcloud/fcgi-bin/smartbox_new.fcg?key=" + Uri.EscapeDataString(query) + "&g_tk=5381&format=json";
                string body = HttpGetString(searchUrl, 5500, "https://y.qq.com/");
                if (string.IsNullOrEmpty(body)) return;
                object root = _json.DeserializeObject(body);
                object data = GetMember(root, "data");
                object song = GetMember(data, "song");
                object[] items = GetMember(song, "itemlist") as object[];
                if (items == null || items.Length == 0) return;
                for (int i = 0; i < items.Length; i++)
                {
                    IDictionary<string, object> s = items[i] as IDictionary<string, object>;
                    if (s == null) continue;
                    string mid = Str(s, "mid");
                    if (mid.Length == 0) continue;
                    bool dup = false;
                    for (int k = 0; k < cands.Count; k++) if (cands[k].Mid == mid) { dup = true; break; }
                    if (dup) continue;
                    QQSearchItem it = new QQSearchItem();
                    it.Mid = mid;
                    it.Id = Str(s, "id");
                    it.Name = Str(s, "name");
                    it.Singer = Str(s, "singer");
                    it.Score = ScoreCandidate(title, artist, durationMs, it.Name, it.Singer, 0);
                    cands.Add(it);
                }
            }
            catch { }
        }

        /// <summary>酷狗音乐在线歌词源：songsearch_v2 搜索 + krcs 匹配 + lyrics 下载（LRC）。</summary>
        private static Candidate FetchKugou(string title, string artist, long durationMs)
        {
            string q = ((title ?? "") + " " + (artist ?? "")).Trim();
            if (q.Length == 0) return null;
            string url = "https://songsearch.kugou.com/song_search_v2?keyword=" + Uri.EscapeDataString(q)
                + "&page=1&pagesize=8&platform=WebFilter&tag=em&filter=2&iscorrection=1&privilege_filter=0";
            string body = HttpGetString(url, 5500, "https://www.kugou.com/");
            if (string.IsNullOrEmpty(body)) return null;
            object root = _json.DeserializeObject(body);
            object data = GetMember(root, "data");
            object[] lists = GetMember(data, "lists") as object[];
            if (lists == null || lists.Length == 0) return null;
            List<Candidate> cands = new List<Candidate>();
            for (int i = 0; i < lists.Length; i++)
            {
                IDictionary<string, object> s = lists[i] as IDictionary<string, object>;
                if (s == null) continue;
                string hash = Str(s, "FileHash");
                if (hash.Length == 0) continue;
                string name = Regex.Replace(Str(s, "SongName"), "<[^>]+>", "");
                string singer = Regex.Replace(Str(s, "SingerName"), "<[^>]+>", "");
                long durSec = Long(s, "Duration");
                Candidate c = new Candidate();
                c.Source = "酷狗音乐";
                c.Id = hash;
                c.Title = DecodeBasicHtml(name);
                c.Artist = DecodeBasicHtml(singer);
                c.DurationMs = durSec * 1000L;
                c.Score = ScoreCandidate(title, artist, durationMs, c.Title, c.Artist, c.DurationMs);
                c.Order = cands.Count;
                cands.Add(c);
            }
            if (cands.Count == 0) return null;
            cands.Sort(delegate(Candidate a, Candidate b)
            {
                int d = b.Score.CompareTo(a.Score);
                return d != 0 ? d : a.Order.CompareTo(b.Order);
            });
            int tries = Math.Min(3, cands.Count);
            for (int ci = 0; ci < tries; ci++)
            {
                Candidate cand = cands[ci];
                if (cand.Score < 50) break;
                string kw = ((cand.Title ?? "") + " " + (cand.Artist ?? "")).Trim();
                long sec = cand.DurationMs > 0 ? cand.DurationMs / 1000L : 0;
                string kurl = "https://krcs.kugou.com/search?ver=1&man=yes&client=mobi&keyword=" + Uri.EscapeDataString(kw)
                    + "&duration=" + sec.ToString(CultureInfo.InvariantCulture) + "&hash=" + Uri.EscapeDataString(cand.Id);
                string kbody = HttpGetString(kurl, 5000, "https://www.kugou.com/");
                if (string.IsNullOrEmpty(kbody)) continue;
                string content = "";
                try
                {
                    object kroot = _json.DeserializeObject(kbody);
                    object[] cs = GetMember(kroot, "candidates") as object[];
                    if (cs == null || cs.Length == 0) continue;
                    for (int k = 0; k < Math.Min(3, cs.Length); k++)
                    {
                        IDictionary<string, object> cd = cs[k] as IDictionary<string, object>;
                        if (cd == null) continue;
                        string id = Str(cd, "id");
                        string access = Str(cd, "accesskey");
                        if (id.Length == 0 || access.Length == 0) continue;
                        string durl = "https://lyrics.kugou.com/download?ver=1&client=pc&id=" + Uri.EscapeDataString(id)
                            + "&accesskey=" + Uri.EscapeDataString(access) + "&fmt=lrc&charset=utf8";
                        string dbody = HttpGetString(durl, 5000, "https://www.kugou.com/");
                        if (string.IsNullOrEmpty(dbody)) continue;
                        object droot = _json.DeserializeObject(dbody);
                        string b64 = Str(droot as IDictionary<string, object>, "content");
                        if (b64.Length == 0) continue;
                        string lrc = TryDecodeBase64Utf8(b64);
                        if (lrc.Length > 0 && HasTimedLyric(lrc)) { content = lrc; break; }
                    }
                }
                catch { content = ""; }
                if (content.Length == 0) continue;
                if (Regex.IsMatch(content, @"没有填词的纯音乐|此歌曲为没有填词|纯音乐[，,]?\s*请您?欣赏")) continue;
                cand.SyncedLyrics = content;
                cand.Translation = "";
                return cand;
            }
            return null;
        }

        private static string TryDecodeBase64Utf8(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            try
            {
                string t = Regex.Replace(s.Trim(), @"\s+", "");
                byte[] data = Convert.FromBase64String(t);
                if (data == null || data.Length == 0) return "";
                return Encoding.UTF8.GetString(data);
            }
            catch { return ""; }
        }

        private static string DecodeBasicHtml(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("&apos;", "'").Replace("&quot;", "\"").Replace("&lt;", "<").Replace("&gt;", ">");
            s = s.Replace("&#39;", "'").Replace("&nbsp;", " ").Replace("&amp;", "&");
            return s;
        }

        private static Candidate FetchNetEase(string title, string artist, long durationMs)
        {
            string q = ((title ?? "") + " " + (artist ?? "")).Trim();
            if (q.Length == 0) return null;
            string url = "https://music.163.com/api/search/get?s=" + Uri.EscapeDataString(q) + "&type=1&limit=10&offset=0";
            string body = HttpGetString(url, 6500, "https://music.163.com/");
            if (string.IsNullOrEmpty(body)) return null;
            object root = _json.DeserializeObject(body);
            object result = GetMember(root, "result");
            object songsObj = GetMember(result, "songs");
            object[] songs = songsObj as object[];
            if (songs == null) return null;
            List<Candidate> cands = new List<Candidate>();
            for (int i = 0; i < songs.Length; i++)
            {
                IDictionary<string, object> s = songs[i] as IDictionary<string, object>;
                if (s == null) continue;
                string name = Str(s, "name");
                string id = Str(s, "id");
                long dur = Long(s, "duration");
                string album = "";
                string cover = "";
                object albumObj = GetMember(s, "album");
                IDictionary<string, object> ad = albumObj as IDictionary<string, object>;
                if (ad != null) { album = Str(ad, "name"); cover = Str(ad, "picUrl"); }
                string artists = "";
                object arrObj = GetMember(s, "artists");
                object[] arr = arrObj as object[];
                if (arr != null)
                {
                    List<string> names = new List<string>();
                    for (int j = 0; j < arr.Length; j++)
                    {
                        IDictionary<string, object> a = arr[j] as IDictionary<string, object>;
                        if (a != null) { string an = Str(a, "name"); if (an.Length > 0) names.Add(an); }
                    }
                    artists = string.Join("/", names.ToArray());
                }
                if (id.Length == 0) continue;
                Candidate c = new Candidate();
                c.Source = "网易云音乐";
                c.Id = id;
                c.Title = name;
                c.Artist = artists;
                c.Album = album;
                c.CoverUrl = cover;
                c.DurationMs = dur;
                c.Score = ScoreCandidate(title, artist, durationMs, name, artists, dur);
                c.Order = cands.Count;
                cands.Add(c);
            }
            if (cands.Count == 0) return null;
            cands.Sort(delegate(Candidate a, Candidate b)
            {
                int d = b.Score.CompareTo(a.Score);
                return d != 0 ? d : a.Order.CompareTo(b.Order);
            });
            // 深度适配：按匹配度依次尝试前几个候选，避免最高分版本无版权/无歌词时整首匹配失败
            int tries = Math.Min(4, cands.Count);
            for (int ci = 0; ci < tries; ci++)
            {
                Candidate cand = cands[ci];
                if (cand.Score < 50) break;
                string lrc = "";
                string tlrc = "";
                try
                {
                    string lurl = "https://music.163.com/api/song/lyric?id=" + Uri.EscapeDataString(cand.Id) + "&lv=-1&kv=-1&tv=-1";
                    string lbody = HttpGetString(lurl, 6500, "https://music.163.com/");
                    if (!string.IsNullOrEmpty(lbody))
                    {
                        object lroot = _json.DeserializeObject(lbody);
                        object lrcObj = GetMember(lroot, "lrc");
                        lrc = lrcObj != null ? Str((IDictionary<string, object>)lrcObj, "lyric") ?? "" : "";
                        object tlrcObj = GetMember(lroot, "tlyric");
                        tlrc = tlrcObj != null ? Str((IDictionary<string, object>)tlrcObj, "lyric") ?? "" : "";
                    }
                    // 部分歌曲（如《阿刁》）用 lv=1 返回空歌词，lv=-1 才有内容；若仍为空则退回 lv=1 再试一次
                    if (string.IsNullOrEmpty(lrc))
                    {
                        string lurl2 = "https://music.163.com/api/song/lyric?id=" + Uri.EscapeDataString(cand.Id) + "&lv=1&kv=1&tv=-1";
                        string lbody2 = HttpGetString(lurl2, 5000, "https://music.163.com/");
                        if (!string.IsNullOrEmpty(lbody2))
                        {
                            object lroot2 = _json.DeserializeObject(lbody2);
                            object lrcObj2 = GetMember(lroot2, "lrc");
                            lrc = lrcObj2 != null ? Str((IDictionary<string, object>)lrcObj2, "lyric") ?? "" : "";
                            object tlrcObj2 = GetMember(lroot2, "tlyric");
                            tlrc = tlrcObj2 != null ? Str((IDictionary<string, object>)tlrcObj2, "lyric") ?? "" : "";
                        }
                    }
                }
                catch { lrc = ""; }
                if (string.IsNullOrEmpty(lrc)) continue;
                // 伴奏版/无填词曲目返回的占位提示：跳过该候选，继续尝试下一个版本
                if (Regex.IsMatch(lrc, @"没有填词的纯音乐|此歌曲为没有填词|纯音乐[，,]?\s*请您?欣赏")) continue;

                // 用歌曲详情补全封面
                if (string.IsNullOrEmpty(cand.CoverUrl))
                {
                    try
                    {
                        string durl = "https://music.163.com/api/song/detail/?id=" + Uri.EscapeDataString(cand.Id)
                            + "&ids=%5B" + Uri.EscapeDataString(cand.Id) + "%5D";
                        string dbody = HttpGetString(durl, 4000, "https://music.163.com/");
                        if (!string.IsNullOrEmpty(dbody))
                        {
                            object droot = _json.DeserializeObject(dbody);
                            object[] dsongs = GetMember(droot, "songs") as object[];
                            if (dsongs != null && dsongs.Length > 0)
                            {
                                IDictionary<string, object> ds = dsongs[0] as IDictionary<string, object>;
                                IDictionary<string, object> da = ds != null ? GetMember(ds, "album") as IDictionary<string, object> : null;
                                if (da != null) cand.CoverUrl = Str(da, "picUrl");
                            }
                        }
                    }
                    catch { }
                }
                cand.SyncedLyrics = lrc;
                cand.Translation = tlrc ?? "";
                return cand;
            }
            return null;
        }

        private static Candidate FetchLrclib(string title, string artist, long durationMs)
        {
            if (string.IsNullOrEmpty(title)) return null;
            string url = "https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(title)
                + "&artist_name=" + Uri.EscapeDataString(artist ?? "");
            string body = HttpGetString(url, 2800, "https://lrclib.net/");
            if (string.IsNullOrEmpty(body)) return null;
            object arrObj = _json.DeserializeObject(body);
            object[] arr = arrObj as object[];
            if (arr == null) return null;
            Candidate best = null;
            for (int i = 0; i < arr.Length; i++)
            {
                IDictionary<string, object> s = arr[i] as IDictionary<string, object>;
                if (s == null) continue;
                string synced = Str(s, "syncedLyrics");
                if (string.IsNullOrEmpty(synced)) continue;
                string name = Str(s, "trackName");
                string ar = Str(s, "artistName");
                long dur = Long(s, "duration") * 1000L;
                int score = ScoreCandidate(title, artist, durationMs, name, ar, dur);
                // LRCLIB 无封面/翻译；同等条件下优先网易云（用于封面与翻译），因此这里略微降低同分权重
                score -= 2;
                if (best == null || score > best.Score)
                {
                    best = new Candidate();
                    best.Source = "LRCLIB";
                    best.Title = name;
                    best.Artist = ar;
                    best.DurationMs = dur;
                    best.SyncedLyrics = synced;
                    best.Translation = "";
                    best.Score = score;
                }
            }
            return best;
        }

        private static int ScoreCandidate(string wantTitle, string wantArtist, long wantDurMs, string candTitle, string candArtist, long candDurMs)
        {
            int score = 0;
            string wt = NormalizeText(wantTitle);
            string wtBase = BaseTitle(wantTitle);
            string ct = NormalizeText(candTitle);
            string ctBase = BaseTitle(candTitle);
            if (wt.Length > 0 && (ct == wt || ctBase == wtBase)) score += 70;
            else if (wt.Length > 0 && ct.Length > 0 && (ct.IndexOf(wt, StringComparison.Ordinal) >= 0 || wt.IndexOf(ct, StringComparison.Ordinal) >= 0
                || (wtBase.Length >= 2 && ctBase.IndexOf(wtBase, StringComparison.Ordinal) >= 0))) score += 42;
            else score -= 26;

            string wa = NormalizeText(wantArtist);
            string ca = NormalizeText(candArtist);
            if (wa.Length > 0)
            {
                if (ca.Length > 0 && (ca.IndexOf(wa, StringComparison.Ordinal) >= 0 || wa.IndexOf(ca, StringComparison.Ordinal) >= 0)) score += 26;
                else
                {
                    // 多歌手拆分，检查是否有任一艺人相同
                    bool any = false;
                    string[] parts = (wantArtist ?? "").Split(new char[] { '/', ',', '&', '、', ';', '；' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < parts.Length; i++)
                    {
                        string p = NormalizeText(parts[i]);
                        if (p.Length >= 2 && ca.IndexOf(p, StringComparison.Ordinal) >= 0) { any = true; break; }
                    }
                    score += any ? 16 : -18;
                }
            }
            if (wantDurMs > 5000 && candDurMs > 5000)
            {
                long diff = Math.Abs(wantDurMs - candDurMs);
                if (diff <= 2500) score += 16;
                else if (diff <= 6000) score += 8;
                else if (diff <= 12000) score += 2;
                else if (diff > 20000) score -= 16;
            }
            // 同分优先原版：用户听的是录音室版时，不让 Live/伴奏/Remix/翻唱版本抢走歌词
            string wtKey = NormalizeText(wantTitle);
            string ctKey = NormalizeText(candTitle);
            string[] variantKeys = new string[] { "live", "现场", "伴奏", "instrumental", "remix", "dj", "cover", "翻唱", "纯音乐", "karaoke", "ktv", "片段", "剪辑" };
            for (int vi = 0; vi < variantKeys.Length; vi++)
            {
                string vk = variantKeys[vi];
                if (ctKey.IndexOf(vk, StringComparison.Ordinal) >= 0 && wtKey.IndexOf(vk, StringComparison.Ordinal) < 0)
                {
                    score -= 22;
                    break;
                }
            }
            return score;
        }

        private static string NormalizeText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.ToLowerInvariant();
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsLetterOrDigit(c)) sb.Append(c);
            }
            return sb.ToString();
        }

        private static string BaseTitle(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string t = Regex.Replace(s, @"[\(\[（【].*?[\)\]）】]", " ");
            t = Regex.Replace(t, @"(?i)(\s*-\s*)?(live|remix|dj|伴奏|纯音乐|cover|acoustic|version|版)\s*$", " ");
            return NormalizeText(t);
        }

        private static string HttpGetString(string url, int timeoutMs, string referer)
        {
            byte[] data = HttpGetBytes(url, timeoutMs, referer);
            if (data == null) return null;
            try { return Encoding.UTF8.GetString(data); } catch { return null; }
        }

        private static byte[] HttpGetBytes(string url, int timeoutMs, string referer)
        {
            HttpWebResponse resp = null;
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36 ZhangwaiHub/1.0.10";
                req.Accept = "*/*";
                if (!string.IsNullOrEmpty(referer)) req.Referer = referer;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AllowAutoRedirect = true;
                resp = (HttpWebResponse)req.GetResponse();
                using (Stream s = resp.GetResponseStream())
                using (MemoryStream ms = new MemoryStream())
                {
                    if (s != null) s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
            catch { return null; }
            finally { try { if (resp != null) resp.Close(); } catch { } }
        }

        private static object GetMember(object obj, string key)
        {
            IDictionary<string, object> d = obj as IDictionary<string, object>;
            if (d == null) return null;
            object v;
            return d.TryGetValue(key, out v) ? v : null;
        }

        private static string Str(IDictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return "";
            return v.ToString();
        }

        private static long Long(IDictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return 0;
            try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); } catch { return 0; }
        }

        // ───────────────────────── LRC 解析 ─────────────────────────

        public static LyricsDocument ParseLrc(string lrc, string translation)
        {
            if (string.IsNullOrEmpty(lrc)) return null;
            Dictionary<long, string> transMap = ParseSimpleLrcMap(translation);
            List<LyricLine> raw = new List<LyricLine>();
            string[] lines = lrc.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            long fileOffset = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                Match off = Regex.Match(line, @"^\[offset:([+-]?\d+)\]$", RegexOptions.IgnoreCase);
                if (off.Success)
                {
                    long v;
                    if (long.TryParse(off.Groups[1].Value, out v)) fileOffset = v;
                    continue;
                }
                MatchCollection tags = _timeTag.Matches(line);
                if (tags.Count == 0) continue;
                // 去掉所有时间标签，得到正文
                string text = _timeTag.Replace(line, "").Trim();
                if (text.Length == 0) continue;
                // 若正文本身还包含同句的多时间标签以外的文本（如 [00:01][00:02]歌词），上面已处理
                for (int t = 0; t < tags.Count; t++)
                {
                    long ms = TagToMs(tags[t]) - fileOffset;
                    if (ms < 0) ms = 0;
                    LyricLine ll = new LyricLine();
                    ll.TimeMs = ms;
                    ll.Text = CleanLyricText(text);
                    ll.Words = ParseWords(text, ms);
                    if (ll.Text.Length == 0) continue;
                    raw.Add(ll);
                }
            }
            if (raw.Count == 0) return null;

            // 过滤片头制作信息（作词/作曲/编曲/贝斯/吉他等）以及首行的「歌名 - 歌手」标题行，若过滤后无内容则保留原样
            List<LyricLine> filtered = new List<LyricLine>();
            for (int i = 0; i < raw.Count; i++)
            {
                if (!IsCreditLine(raw[i].Text, raw[i].TimeMs, i)) filtered.Add(raw[i]);
            }
            if (filtered.Count == 0) return null; // 全是片头制作信息或纯音乐提示，不当作歌词显示
            raw = filtered;

            // 按时间排序并去重
            raw.Sort(delegate(LyricLine a, LyricLine b) { return a.TimeMs.CompareTo(b.TimeMs); });
            List<LyricLine> clean = new List<LyricLine>();
            for (int i = 0; i < raw.Count; i++)
            {
                if (clean.Count > 0 && raw[i].TimeMs == clean[clean.Count - 1].TimeMs)
                {
                    if (raw[i].Text != clean[clean.Count - 1].Text)
                        clean[clean.Count - 1].Text = clean[clean.Count - 1].Text + "  ·  " + raw[i].Text;
                    continue;
                }
                clean.Add(raw[i]);
            }

            // 合并翻译（按最接近时间戳，300ms 内）
            if (transMap != null && transMap.Count > 0)
            {
                List<long> times = new List<long>(transMap.Keys);
                times.Sort();
                for (int i = 0; i < clean.Count; i++)
                {
                    long bestTime = -1, bestDiff = long.MaxValue;
                    for (int j = 0; j < times.Count; j++)
                    {
                        long d = Math.Abs(times[j] - clean[i].TimeMs);
                        if (d < bestDiff) { bestDiff = d; bestTime = times[j]; }
                    }
                    if (bestTime >= 0 && bestDiff <= 300)
                    {
                        string tr = transMap[bestTime];
                        if (!string.IsNullOrEmpty(tr) && tr != clean[i].Text) clean[i].Aux = tr;
                    }
                }
            }

            // 计算每行结束时间：供逐字模拟与进度高亮使用（与 LxMine 同源歌词共用同一时间规则）
            LyricsDocument doc = new LyricsDocument();
            doc.Lines = clean;
            RefreshLineEndTimes(doc);
            return doc;
        }

        private static Dictionary<long, string> ParseSimpleLrcMap(string lrc)
        {
            Dictionary<long, string> map = new Dictionary<long, string>();
            if (string.IsNullOrEmpty(lrc)) return map;
            string[] lines = lrc.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                MatchCollection tags = _timeTag.Matches(line);
                if (tags.Count == 0) continue;
                string text = _timeTag.Replace(line, "").Trim();
                if (text.Length == 0) continue;
                for (int t = 0; t < tags.Count; t++)
                {
                    long ms = TagToMs(tags[t]);
                    map[ms] = CleanLyricText(text);
                }
            }
            return map;
        }

        private static long TagToMs(Match m)
        {
            long min = 0, sec = 0, frac = 0;
            long.TryParse(m.Groups[1].Value, out min);
            long.TryParse(m.Groups[2].Value, out sec);
            string f = m.Groups[3].Success ? m.Groups[3].Value : "";
            if (f.Length == 1) frac = (f[0] - '0') * 100;
            else if (f.Length == 2) frac = (f[0] - '0') * 10 + (f[1] - '0');
            else if (f.Length >= 3) frac = (f[0] - '0') * 100 + (f[1] - '0') * 10 + (f[2] - '0');
            return min * 60000L + sec * 1000L + frac;
        }

        private static List<LyricWord> ParseWords(string raw, long lineStartMs)
        {
            MatchCollection ms = _wordTag.Matches(raw);
            if (ms.Count == 0) return null;
            List<LyricWord> words = new List<LyricWord>();
            for (int i = 0; i < ms.Count; i++)
            {
                long start = TagToMs(ms[i]);
                int textStart = ms[i].Index + ms[i].Length;
                int textEnd = i + 1 < ms.Count ? ms[i + 1].Index : raw.Length;
                string wt = raw.Substring(textStart, textEnd - textStart);
                if (wt.Length == 0) continue;
                LyricWord w = new LyricWord();
                w.Text = wt;
                w.StartMs = start;
                w.EndMs = 0;
                words.Add(w);
            }
            for (int i = 0; i < words.Count; i++)
                words[i].EndMs = i + 1 < words.Count ? words[i + 1].StartMs : Math.Max(words[i].StartMs + 200, lineStartMs + Math.Max(1000, raw.Length * 300L));
            return words.Count > 0 ? words : null;
        }

        private static string CleanLyricText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = _wordTag.Replace(s, "");
            s = Regex.Replace(s, @"\s+", " ").Trim();
            return s;
        }

        private static bool IsStaleLyricsDoc(LyricsDocument doc)
        {
            if (doc == null || doc.Lines == null || doc.Lines.Count == 0) return true;
            // 纯音乐占位（常来自伴奏版误匹配）
            if (doc.Lines.Count <= 2)
            {
                for (int i = 0; i < doc.Lines.Count; i++)
                {
                    string t = doc.Lines[i].Text ?? "";
                    if (Regex.IsMatch(t, @"没有填词的纯音乐|此歌曲为.*纯音乐|纯音乐.*请欣赏|纯音乐.*欣赏")) return true;
                }
            }
            // 旧缓存未过滤片头制作信息（如「贝斯 : 张岭」）
            int check = Math.Min(6, doc.Lines.Count);
            for (int i = 0; i < check; i++)
            {
                string t = doc.Lines[i].Text ?? "";
                if (Regex.IsMatch(t, @"^(作词|作曲|编曲|制作人|贝斯|鼓|吉他|电吉他|箱琴|和声|童声|MIDI|混音|母带|录音|监制|出品|发行|OP|SP)\s*[:：]", RegexOptions.IgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool IsCreditLine(string text, long timeMs, int rawIndex)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string t = text.Trim();
            // 角色 : 人名（覆盖制作团队全部常见职位）
            if (Regex.IsMatch(t, @"^(作词|作曲|编曲|词曲|词曲编|词|曲|制作人|制作|制作人助理|制作助理|制作协力|制作统筹|音乐总监|演唱|原唱|发行|发行方|出品|出品方|出品人|唱片公司|录音|录音师|录音棚|录音室|录音工程|乐器录音|人声录音|混音|混音师|混音助理|混音工程|母带|母带工程师|母带制作|母带工程|监制|总监制|总策划|策划|统筹|企划|宣传|推广|营销|封面|封面设计|设计|美术|视觉|插画|摄影|导演|MV导演|文案|字体|艺人统筹|艺人经纪|经纪|版权|OP|SP|ISRC|UPC|吉他|吉他手|电吉他|木吉他|原声吉他|箱琴|贝斯|贝斯手|电贝斯|低音吉他|鼓|鼓手|架子鼓|打击乐|鼓机|键盘|键盘手|钢琴|合成器|音效|弦乐|弦乐编写|和声|和音|和声编写|人声|配唱|配唱制作|配唱编写|童声|口琴|手风琴|笛|笛子|箫|二胡|古筝|琵琶|小提琴|中提琴|大提琴|低音提琴|萨克斯|小号|长号|圆号|单簧管|双簧管|长笛|音频编辑|后期|Program|MIDI|编曲制作|编曲人|助理)\s*[:：/]", RegexOptions.IgnoreCase))
                return true;
            // 一行里拼了多个制作职位，如「作词：A 作曲：B」
            if (Regex.IsMatch(t, @"(作词|作曲|编曲|制作人|编曲制作)\s*[:：]")) return true;
            // 纯音乐提示
            if (Regex.IsMatch(t, @"^(纯音乐|此歌曲为没有填词的纯音乐|暂无歌词|请您欣赏|请欣赏)")) return true;
            // 片头前几行里的「歌名 - 歌手」标题行（如 LRC 首行「阿刁 - 赵雷」）
            if (timeMs <= 5000 && rawIndex < 5 && Regex.IsMatch(t, @"^[^\s]{1,20}\s*[-—–]\s*[^\s]{1,24}$"))
                return true;
            // 通用兜底：片头前十几行的「短职位：人名」格式（覆盖未列出的新职位，如「箱琴：某某」），
            // 排除歌词常见的「他说：……」这类开头
            if (timeMs <= 15000 && rawIndex < 16 && Regex.IsMatch(t, @"^[\u4e00-\u9fa5A-Za-z]{2,8}\s*[:：]\s*\S.{0,26}$"))
            {
                int ci = t.IndexOfAny(new char[] { ':', '：' });
                string role = ci > 0 ? t.Substring(0, ci).Trim() : "";
                string[] lyricStarters = new string[] { "他说", "我说", "你说", "她说", "它说", "他们说", "我们", "你们", "他们", "这是", "那是", "什么", "怎么", "因为", "所以", "如果", "但是", "可是", "只是", "然后", "于是", "不过", "还有", "也许", "可能", "应该", "不要", "没有", "已经", "曾经", "一直", "永远", "忽然", "突然", "就像", "好像", "仿佛", "记得", "忘了" };
                bool isLyricStarter = false;
                for (int k = 0; k < lyricStarters.Length; k++)
                {
                    if (role.StartsWith(lyricStarters[k], StringComparison.Ordinal)) { isLyricStarter = true; break; }
                }
                if (!isLyricStarter) return true;
            }
            return false;
        }

        /// <summary>供自检使用的 LRC 解析验证。</summary>
        public static bool SelfTest(out string detail)
        {
            detail = "";
            try
            {
                string lrc = "[offset:0]\n[00:00.00]作词 : 测试\n[00:00.10]阿刁 - 赵雷\n[00:00.20]贝斯 : 张岭\n[00:01.00]第一句歌词\n[00:04.50]第二句歌词\n[00:08.00][00:12.00]重复句";
                LyricsDocument doc = ParseLrc(lrc, "[00:01.00]First line\n[00:04.50]Second line");
                if (doc == null || doc.Lines.Count != 4) { detail = "lines=" + (doc == null ? -1 : doc.Lines.Count); return false; }
                int idx = doc.FindIndex(5000);
                if (idx != 1) { detail = "idx@5000=" + idx; return false; }
                if (doc.Lines[1].Aux != "Second line") { detail = "aux=" + doc.Lines[1].Aux; return false; }
                long expectEnd = doc.Lines[0].EndMs;
                if (expectEnd <= 1000 || doc.Lines[1].EndMs <= 4500) { detail = "endMs=" + expectEnd; return false; }
                TaskbarLyricsConfig cfg = new TaskbarLyricsConfig();
                cfg.Mode = "bad"; cfg.FloatStyle = "bad"; cfg.DockPosition = "bad"; cfg.Align = "bad"; cfg.IslandCollapse = "bad";
                cfg.EnsureDefaults();
                if (cfg.Mode != "embedded" || cfg.FloatStyle != "capsule" || cfg.DockPosition != "bottom" || cfg.Align != "center" || cfg.IslandCollapse != "taskbar")
                { detail = "config defaults failed"; return false; }
                detail = "lines=" + doc.Lines.Count + " idx@5000=" + idx + " aux=" + doc.Lines[1].Aux + " modes=4 styles=3";
                return true;
            }
            catch (Exception ex) { detail = ex.Message; return false; }
        }
    }
}