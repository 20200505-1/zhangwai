using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    /// <summary>一首本地收藏的歌曲（任务栏歌词迷你播放器星标收藏）。</summary>
    public sealed class MediaFavoriteItem
    {
        public string Key { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        /// <summary>LxMine 音源代号（tx / wy / kw / kg 等），无则为空。</summary>
        public string Source { get; set; }
        public string SourceId { get; set; }
        public string AppId { get; set; }
        public long DurationMs { get; set; }
        public string CoverUrl { get; set; }
        public long SavedUtcTicks { get; set; }
    }

    /// <summary>
    /// 通用本地音乐收藏：数据持久保存到 data/media-favorites.json，重启掌外后仍保留。
    /// 不依赖音乐平台账号，也不修改第三方音乐软件的数据。
    /// </summary>
    public static class MediaFavoritesStore
    {
        private sealed class StoreFile
        {
            public int Version { get; set; }
            public List<MediaFavoriteItem> Items { get; set; }
        }

        private static readonly object Gate = new object();
        private static List<MediaFavoriteItem> _items;
        private static bool _loaded;

        /// <summary>收藏列表发生变化（收藏 / 取消 / 移除）时触发，可能在界面线程调用。</summary>
        public static event Action Changed;

        public static string FilePath
        {
            get { return Path.Combine(AppPaths.DataDir, "media-favorites.json"); }
        }

        private static void EnsureLoadedLocked()
        {
            if (_loaded) return;
            _loaded = true;
            _items = new List<MediaFavoriteItem>();
            try
            {
                if (!File.Exists(FilePath)) return;
                string json = File.ReadAllText(FilePath, Encoding.UTF8);
                if (string.IsNullOrEmpty(json)) return;
                JavaScriptSerializer js = new JavaScriptSerializer();
                StoreFile file = null;
                try { file = js.Deserialize<StoreFile>(json); }
                catch
                {
                    // 兼容旧式/手工文件：[{...}, {...}]
                    List<MediaFavoriteItem> arr = js.Deserialize<List<MediaFavoriteItem>>(json);
                    if (arr != null)
                    {
                        for (int i = 0; i < arr.Count; i++) AddValidLocked(arr[i], false);
                    }
                    return;
                }
                if (file != null && file.Items != null)
                {
                    for (int i = 0; i < file.Items.Count; i++) AddValidLocked(file.Items[i], false);
                }
            }
            catch
            {
                // 文件损坏时当作空收藏，不影响弹窗
                if (_items == null) _items = new List<MediaFavoriteItem>();
            }
        }

        private static void AddValidLocked(MediaFavoriteItem item, bool insertFront)
        {
            if (item == null) return;
            item.Key = (item.Key ?? "").Trim();
            if (item.Key.Length == 0) return;
            int exists = FindIndexLocked(item.Key);
            if (exists >= 0) _items.RemoveAt(exists);
            item.Title = (item.Title ?? "").Trim();
            item.Artist = (item.Artist ?? "").Trim();
            item.Source = (item.Source ?? "").Trim();
            item.SourceId = (item.SourceId ?? "").Trim();
            item.AppId = (item.AppId ?? "").Trim();
            item.CoverUrl = (item.CoverUrl ?? "").Trim();
            if (item.DurationMs < 0) item.DurationMs = 0;
            if (insertFront) _items.Insert(0, item);
            else _items.Add(item);
        }

        private static int FindIndexLocked(string key)
        {
            if (_items == null || string.IsNullOrEmpty(key)) return -1;
            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].Key, key, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        private static void SaveLocked()
        {
            try
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                StoreFile file = new StoreFile();
                file.Version = 1;
                file.Items = _items ?? new List<MediaFavoriteItem>();
                string json = new JavaScriptSerializer().Serialize(file);
                string path = FilePath;
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch
            {
                try { string tmp = FilePath + ".tmp"; if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        private static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            bool space = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c)) { space = sb.Length > 0; continue; }
                if (space) { sb.Append(' '); space = false; }
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString().Trim();
        }

        /// <summary>
        /// 歌曲身份：优先使用 LxMine announce 给出的音源 + 歌曲 ID；否则使用播放器 + 歌名 + 歌手。
        /// 这样同一首歌在弹窗重开、切歌回来或重启软件后仍能识别为已收藏。
        /// </summary>
        public static string BuildKey(TaskbarMediaSnapshot sn)
        {
            if (sn == null || !sn.HasSession) return "";
            string title = Norm(sn.Title);
            string artist = Norm(sn.Artist);
            if (!string.IsNullOrEmpty(sn.LxSource) && !string.IsNullOrEmpty(sn.LxId))
                return "lx|" + Norm(sn.LxSource) + "|" + sn.LxId.Trim();
            if (title.Length == 0 && artist.Length == 0) return "";
            return "smtc|" + Norm(sn.AppId) + "|" + title + "|" + artist;
        }

        public static bool IsFavorite(TaskbarMediaSnapshot sn)
        {
            return IsFavoriteKey(BuildKey(sn));
        }

        public static bool IsFavoriteKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            lock (Gate)
            {
                EnsureLoadedLocked();
                return FindIndexLocked(key.Trim()) >= 0;
            }
        }

        /// <summary>切换当前歌曲的收藏状态，返回切换后是否为已收藏。</summary>
        public static bool Toggle(TaskbarMediaSnapshot sn)
        {
            string key = BuildKey(sn);
            if (key.Length == 0) return false;
            bool nowFav = false;
            bool changed = false;
            lock (Gate)
            {
                EnsureLoadedLocked();
                int idx = FindIndexLocked(key);
                if (idx >= 0)
                {
                    _items.RemoveAt(idx);
                    nowFav = false;
                    changed = true;
                }
                else
                {
                    MediaFavoriteItem item = new MediaFavoriteItem();
                    item.Key = key;
                    item.Title = string.IsNullOrEmpty(sn.Title) ? "未知歌曲" : sn.Title.Trim();
                    item.Artist = (sn.Artist ?? "").Trim();
                    item.Source = (sn.LxSource ?? "").Trim();
                    item.SourceId = (sn.LxId ?? "").Trim();
                    item.AppId = (sn.AppId ?? "").Trim();
                    item.DurationMs = Math.Max(0, sn.DurationMs);
                    item.CoverUrl = (sn.LxCoverUrl ?? "").Trim();
                    item.SavedUtcTicks = DateTime.UtcNow.Ticks;
                    _items.Insert(0, item);
                    nowFav = true;
                    changed = true;
                }
                if (changed) SaveLocked();
            }
            if (changed) RaiseChanged();
            return nowFav;
        }

        public static bool Remove(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            bool changed = false;
            lock (Gate)
            {
                EnsureLoadedLocked();
                int idx = FindIndexLocked(key.Trim());
                if (idx >= 0)
                {
                    _items.RemoveAt(idx);
                    SaveLocked();
                    changed = true;
                }
            }
            if (changed) RaiseChanged();
            return changed;
        }

        public static int Count
        {
            get
            {
                lock (Gate)
                {
                    EnsureLoadedLocked();
                    return _items.Count;
                }
            }
        }

        /// <summary>返回按收藏时间倒序排列的副本，调用方修改不影响内部列表。</summary>
        public static List<MediaFavoriteItem> GetItems()
        {
            List<MediaFavoriteItem> copy = new List<MediaFavoriteItem>();
            lock (Gate)
            {
                EnsureLoadedLocked();
                for (int i = 0; i < _items.Count; i++)
                {
                    MediaFavoriteItem s = _items[i];
                    if (s == null) continue;
                    MediaFavoriteItem c = new MediaFavoriteItem();
                    c.Key = s.Key; c.Title = s.Title; c.Artist = s.Artist;
                    c.Source = s.Source; c.SourceId = s.SourceId; c.AppId = s.AppId;
                    c.DurationMs = s.DurationMs; c.CoverUrl = s.CoverUrl; c.SavedUtcTicks = s.SavedUtcTicks;
                    copy.Add(c);
                }
            }
            copy.Sort(delegate(MediaFavoriteItem a, MediaFavoriteItem b)
            {
                return b.SavedUtcTicks.CompareTo(a.SavedUtcTicks);
            });
            return copy;
        }

        /// <summary>把 LxMine 音源代号 / 播放器进程转为界面上可读的名称。</summary>
        public static string FriendlySource(string lxSource, string appId)
        {
            string s = (lxSource ?? "").Trim().ToLowerInvariant();
            if (s == "tx" || s == "qq") return "QQ音乐";
            if (s == "wy" || s == "netease") return "网易云音乐";
            if (s == "kw" || s == "kuwo") return "酷我音乐";
            if (s == "kg" || s == "kugou") return "酷狗音乐";
            if (s == "mg" || s == "migu") return "咪咕音乐";
            if (s == "qs" || s == "qishui") return "汽水音乐";
            string app = (appId ?? "").Trim();
            string lower = app.ToLowerInvariant();
            if (lower.Contains("lxmine") || lower.Contains("lxlia")) return "LxMine";
            if (lower.Contains("cloudmusic") || lower.Contains("netease")) return "网易云音乐";
            if (lower.Contains("qqmusic")) return "QQ音乐";
            if (lower.Contains("kugou")) return "酷狗音乐";
            if (lower.Contains("kwmusic") || lower.Contains("kuwo")) return "酷我音乐";
            if (lower.Contains("qishui")) return "汽水音乐";
            if (lower.Contains("spotify")) return "Spotify";
            if (app.Length == 0) return "本地收藏";
            try
            {
                string name = Path.GetFileNameWithoutExtension(app);
                if (!string.IsNullOrEmpty(name)) return name;
            }
            catch { }
            return app;
        }

        public static void ResetForTest()
        {
            lock (Gate)
            {
                _items = null;
                _loaded = false;
            }
        }

        private static void RaiseChanged()
        {
            Action h = Changed;
            if (h == null) return;
            Delegate[] list = h.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                try { ((Action)list[i])(); } catch { }
            }
        }
    }
}