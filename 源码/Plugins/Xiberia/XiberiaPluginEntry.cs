using System;
using System.Collections.Generic;
using System.Threading;

namespace PeripheralBattery
{
    /// <summary>
    /// 掌外西伯利亚 XIBERIA 全品牌插件（xiberia-brand v1.0.3）：
    /// 由设备名、36F9 自有厂商号或已知 VID:PID 识别所有西伯利亚 USB 音频设备后自动安装；
    /// 按型号/硬件 ID 匹配官方驱动（标准版免驱、X HUB 联网下载、旧版 7.1 仅官方入口），
    /// 注册原生品牌设置页，为全系设备提供可回读的 Windows 播放音量/静音、麦克风增益/静音、默认音频设备控制。
    /// X HUB 型号会在后台自动从官网解析并下载官方安装包；只下载并校验，不静默安装系统级驱动。
    /// </summary>
    public sealed class XiberiaPluginEntry : IZwDevicePlugin, IZwDeviceRefreshListener, IDisposable
    {
        public const string PluginId = "xiberia-brand";
        public const string PluginVersion = "1.0.3";

        private readonly object _sync = new object();
        private readonly ManualResetEvent _stop = new ManualResetEvent(false);
        private readonly ManualResetEvent _wake = new ManualResetEvent(false);
        private ZwPluginHost _host;
        private Thread _thread;
        private volatile bool _disposed;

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
                    DisplayName = "西伯利亚 XIBERIA 设备设置",
                    PageType = typeof(XiberiaForm),
                    Match = delegate(DeviceState d)
                    {
                        return d != null && XiberiaDevices.IsXiberiaDevice(d);
                    },
                    CanShowEntry = delegate(DeviceState d)
                    {
                        return d != null && XiberiaDevices.IsXiberiaDevice(d);
                    },
                    Create = delegate(AppState st, DeviceState d, int initialTab)
                    {
                        string rawName = d != null ? (d.Name ?? "") : "";
                        string vidPid = d != null ? (d.VidPid ?? "") : "";
                        if (string.IsNullOrEmpty(vidPid) && d != null) vidPid = XiberiaDevices.VidPidFromKey(d.Key);
                        XiberiaForm f = new XiberiaForm(rawName, vidPid, delegate(string line) { Log(line); });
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
            _thread = new Thread(DriverWatchLoop);
            _thread.IsBackground = true;
            _thread.Name = "XiberiaBrandPluginDriverWatcher";
            _thread.Start();
            Log("xiberia-brand plugin: 已注册西伯利亚全品牌识别、官方驱动匹配与音量/麦克风/默认设备控制页");
        }

        public void OnDeviceRefresh()
        {
            try { _wake.Set(); } catch { }
        }

        private void Log(string line)
        {
            try { if (_host != null && _host.Log != null) _host.Log(line); } catch { }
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

        private void DriverWatchLoop()
        {
            if (!WaitForWork(1800)) return;
            while (!_disposed)
            {
                try
                {
                    List<UsbAudioDeviceInfo> devices = UsbAudioDeviceFinder.EnumeratePresent();
                    for (int i = 0; i < devices.Count; i++)
                    {
                        UsbAudioDeviceInfo info = devices[i];
                        if (info == null) continue;
                        XiberiaModel m = XiberiaDevices.Identify(info.Name, info.VidPid);
                        if (m == null || m.Generic || m.Policy != XiberiaDriverPolicy.XHub) continue;
                        XiberiaDownloadSnapshot s = XiberiaDevices.GetDownloadSnapshot();
                        if (s.IsRunning) break;
                        if (s.Status != "done" || !s.IsDone)
                        {
                            Log("xiberia driver watcher: 检测到需要官方 X HUB 的型号 " + m.Name + "，开始后台自动下载");
                            XiberiaDevices.StartXHubDownloadAsync(false, Log);
                        }
                        break;
                    }
                }
                catch (Exception ex)
                {
                    Log("xiberia driver watcher exception: " + ex.Message);
                }
                if (!WaitForWork(12000)) return;
            }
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
