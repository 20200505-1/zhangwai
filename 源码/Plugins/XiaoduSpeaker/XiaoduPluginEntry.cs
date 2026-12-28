using System;
using System.Collections.Generic;
using System.Threading;

namespace PeripheralBattery
{
    /// <summary>
    /// 掌外小度智能音箱品牌插件入口（xiaodu-brand v1.2.0）：
    /// 将原主程序内置的小度局域网 UPnP 发现、全系列 29 款型号资料与设备设置页完整迁入插件；
    /// 未安装或未启动插件时，主程序不加载型号库、不启动 SSDP 扫描线程，也不产生任何运行时开销。
    /// 设备发现后通过宿主设备桥发布「xiaodu:UDN」设备卡片，设置页支持音量/静音/播放控制与本机音频投放。
    /// </summary>
    public sealed class XiaoduPluginEntry : IZwDevicePlugin, IZwDeviceRefreshListener, IDisposable
    {
        public const string PluginId = "xiaodu-brand";
        public const string PluginVersion = "1.2.0";

        private readonly object _sync = new object();
        private readonly ManualResetEvent _stop = new ManualResetEvent(false);
        private readonly ManualResetEvent _wake = new ManualResetEvent(false);
        private readonly Dictionary<string, int> _misses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DeviceState> _lastStates = new Dictionary<string, DeviceState>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _online = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private ZwPluginHost _host;
        private Thread _thread;
        private volatile bool _disposed;
        private volatile bool _forceRefresh;

        public string Id { get { return PluginId; } }
        public string Version { get { return PluginVersion; } }

        public void Register(ZwPluginHost host)
        {
            _host = host;
            if (host == null) return;
            if (host.Pages != null)
            {
                host.Pages.Register(new DevicePageRegistration
                {
                    Id = PluginId,
                    DisplayName = "小度智能音箱设备设置",
                    PageType = typeof(XiaoduSpeakerForm),
                    Match = delegate(DeviceState d)
                    {
                        return d != null && XiaoduSpeaker.IsXiaoduDevice(d);
                    },
                    CanShowEntry = delegate(DeviceState d)
                    {
                        return d != null && XiaoduSpeaker.IsXiaoduDevice(d);
                    },
                    Create = delegate(AppState st, DeviceState d, int initialTab)
                    {
                        XiaoduSpeakerForm f = new XiaoduSpeakerForm(d.Name, d.Key);
                        return new DevicePageSession
                        {
                            Page = f,
                            OnClosed = delegate
                            {
                                if (host.RequestRefresh != null) { try { host.RequestRefresh(); } catch { } }
                            }
                        };
                    }
                });
            }

            if (host.Devices != null && host.Devices.Upsert != null)
            {
                _thread = new Thread(DiscoveryLoop);
                _thread.IsBackground = true;
                _thread.Name = "XiaoduBrandPluginDiscovery";
                _thread.Start();
            }
            Log("xiaodu-brand plugin: 已注册小度设备设置页与全系型号资料（29 款）"
                + (_thread != null ? "，局域网发现循环已启动" : ""));
        }

        public void OnDeviceRefresh()
        {
            _forceRefresh = true;
            try { _wake.Set(); } catch { }
        }

        private void Log(string line)
        {
            try { if (_host != null && _host.Log != null) _host.Log(line); } catch { }
        }

        private bool IsRemovedByUser(string key)
        {
            try
            {
                if (_host == null || _host.Devices == null || _host.Devices.IsRemovedByUser == null) return false;
                return _host.Devices.IsRemovedByUser(key);
            }
            catch { return false; }
        }

        private bool Upsert(DeviceState state)
        {
            try
            {
                if (_disposed || state == null || _host == null || _host.Devices == null || _host.Devices.Upsert == null) return false;
                return _host.Devices.Upsert(PluginId, state);
            }
            catch { return false; }
        }

        private DeviceState BuildOnlineState(XiaoduSpeakerInfo info)
        {
            string name = XiaoduSpeaker.CleanName(info.FriendlyName);
            DeviceProfile p = XiaoduSpeaker.BuildProfile(info);
            DeviceState d = new DeviceState();
            d.Key = XiaoduSpeaker.DeviceKey(info);
            d.Name = name;
            d.Kind = DeviceKind.Speaker;
            d.Via = "局域网 UPnP";
            d.Source = "DuerOS-Render 局域网控制";
            d.IsExtra = true;
            d.Connected = true;
            d.Live = true;
            d.Note = XiaoduCatalog.CardNote(info);
            d.Profile = p;
            d.UpdatedUtc = DateTime.UtcNow;
            d.PluginIcon = "xiaodu:" + XiaoduCatalog.DisplayStyleFor(d).ToString();
            return d;
        }

        private void DiscoveryLoop()
        {
            try
            {
                if (!WaitForWork(1600)) return;
                while (!_disposed)
                {
                    try
                    {
                        bool force = _forceRefresh;
                        _forceRefresh = false;
                        List<XiaoduSpeakerInfo> found = XiaoduSpeakerDiscovery.Discover(force ? 1400 : 950);
                        // SSDP 偶发丢包/音箱正在播音时可能不回应多播；对已知小度设备补一次 HTTP 描述文件存活探测。
                        try
                        {
                            List<XiaoduSpeakerInfo> known = XiaoduSpeakerDirectory.All();
                            for (int i = 0; i < known.Count; i++)
                            {
                                XiaoduSpeakerInfo k = known[i];
                                if (k == null || string.IsNullOrEmpty(k.LocationUrl)) continue;
                                string knownKey = XiaoduSpeaker.DeviceKey(k);
                                bool already = false;
                                for (int j = 0; j < found.Count; j++)
                                {
                                    if (string.Equals(XiaoduSpeaker.DeviceKey(found[j]), knownKey, StringComparison.OrdinalIgnoreCase)) { already = true; break; }
                                }
                                if (already) continue;
                                XiaoduSpeakerInfo fresh = XiaoduSpeaker.FetchInfo(k.LocationUrl, 700);
                                if (fresh != null && XiaoduSpeaker.IsXiaoduInfo(fresh))
                                {
                                    XiaoduSpeakerDirectory.Remember(fresh);
                                    found.Add(fresh);
                                }
                            }
                        }
                        catch { }

                        if (_disposed) return;
                        HashSet<string> present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < found.Count; i++)
                        {
                            XiaoduSpeakerInfo info = found[i];
                            string key = XiaoduSpeaker.DeviceKey(info);
                            if (key.Length == 0) continue;
                            if (IsRemovedByUser(key)) continue;
                            DeviceState state = BuildOnlineState(info);
                            bool firstOnline;
                            lock (_sync)
                            {
                                present.Add(key);
                                _misses[key] = 0;
                                _lastStates[key] = state;
                                firstOnline = _online.Add(key);
                            }
                            bool changed = Upsert(state);
                            if (firstOnline)
                            {
                                Log("xiaodu speaker online: " + state.Name + " [" + info.HostPort + "] " + info.ModelName
                                    + " profile=" + (state.Profile != null ? state.Profile.Model : "未收录型号")
                                    + " facts=" + (state.Profile != null ? state.Profile.Facts.Count : 0));
                            }
                            else if (changed)
                            {
                                // 资料/状态变化已由宿主刷新界面，不重复写在线日志
                            }
                        }

                        // 连续 3 个周期（约 15 秒）未发现才标记离线，避免偶发 SSDP 丢包让卡片闪断
                        List<DeviceState> offlineStates = new List<DeviceState>();
                        List<string> offlineKeys = new List<string>();
                        lock (_sync)
                        {
                            foreach (KeyValuePair<string, DeviceState> kv in _lastStates)
                            {
                                if (present.Contains(kv.Key)) continue;
                                int miss;
                                _misses.TryGetValue(kv.Key, out miss);
                                miss++;
                                _misses[kv.Key] = miss;
                                if (miss >= 3 && _online.Contains(kv.Key))
                                {
                                    _online.Remove(kv.Key);
                                    DeviceState off = kv.Value.Clone();
                                    off.Connected = false;
                                    off.Live = false;
                                    off.Note = "已离线 · 等待音箱重新上电或连入同一局域网";
                                    off.UpdatedUtc = DateTime.UtcNow;
                                    offlineStates.Add(off);
                                    offlineKeys.Add(kv.Key);
                                }
                            }
                        }
                        for (int i = 0; i < offlineStates.Count; i++)
                        {
                            if (IsRemovedByUser(offlineKeys[i])) continue;
                            Upsert(offlineStates[i]);
                            Log("xiaodu speaker offline: " + offlineStates[i].Name + " [" + offlineKeys[i] + "]");
                        }
                    }
                    catch (Exception ex)
                    {
                        Log("xiaodu discovery loop exception: " + ex.Message);
                    }
                    if (!WaitForWork(4500)) return;
                }
            }
            catch (ObjectDisposedException) { }
            catch (Exception ex)
            {
                Log("xiaodu discovery loop fatal: " + ex.Message);
            }
        }

        private bool WaitForWork(int ms)
        {
            if (_disposed) return false;
            try
            {
                int idx = WaitHandle.WaitAny(new WaitHandle[] { _stop, _wake }, ms);
                if (idx == 0) return false;
                if (idx == 1) _wake.Reset();
                return !_disposed;
            }
            catch { return false; }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _stop.Set(); } catch { }
            try { _wake.Set(); } catch { }
            Thread t = _thread;
            _thread = null;
            if (t != null && t.IsAlive)
            {
                try { t.Join(2200); } catch { }
            }
            try { _stop.Dispose(); } catch { }
            try { _wake.Dispose(); } catch { }
        }
    }
}