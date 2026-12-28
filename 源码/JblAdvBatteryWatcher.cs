using System;
using System.Collections.Generic;
using System.Threading;
#if WINRT_BLE
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Foundation;
using Windows.Storage.Streams;
#endif

namespace PeripheralBattery
{
    /// <summary>
    /// JBL Flip 6（PID 204F）常驻被动 BLE 广播电量监听：
    /// 音响与电脑建立经典蓝牙连接后，其 BLE 侧会持续发送 Harman 厂商（0x0057）广播，
    /// 其中 byte[3] bit4–2 是 3 位电量粗档位。以往每次临时扫描 2.8 秒、间隔 30 秒，
    /// 常常要一两分钟才撞上一条广播；本类只在有粗档位 JBL 音响连接期间保持一个
    /// 被动监听器，收到广播即解析并回调界面，电量档位变化也能在数秒内同步。
    /// 消耗极低（被动接收，不主动发扫描请求，不建立连接）。
    /// </summary>
    public static class JblAdvBatteryWatcher
    {
        private static readonly object Gate = new object();
        private static bool _want;
        private static int _activeRef;
        private static bool _suspended;

#if WINRT_BLE
        private static BluetoothLEAdvertisementWatcher _watcher;
        private static TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementReceivedEventArgs> _received;
        private static TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementWatcherStoppedEventArgs> _stopped;
        private static ulong _lastLeAddr;
        private static BluetoothAddressType _lastLeType;
        private static DateTime _lastLeUtc;
#endif

        private sealed class Entry
        {
            public JblBleBatteryResult Result;
            public DateTime SeenUtc;
        }

        private static readonly Dictionary<ulong, Entry> Latest = new Dictionary<ulong, Entry>();

        /// <summary>收到新的广播电量（按经典/LE 地址低 5 字节索引，低 40 位）。在 WinRT 线程回调。</summary>
        public static event Action<ulong, JblBleBatteryResult> Updated;

        public static bool Available
        {
            get
            {
#if WINRT_BLE
                return true;
#else
                return false;
#endif
            }
        }

        public static bool IsRunning
        {
            get { lock (Gate) { return _want || _activeRef > 0; } }
        }

        /// <summary>开始（或确保已开始）被动监听；可重复调用。</summary>
        public static void Start()
        {
            lock (Gate)
            {
                _want = true;
#if WINRT_BLE
                if (_watcher == null) CreateAndStartLocked();
#endif
            }
        }

        /// <summary>
        /// 临时切到主动扫描（高占空比）并保持监听器运行。
        /// Flip 6 的 BLE GATT 服务发现在纯被动监听下经常卡到连接断开（20–50 秒后 Unreachable）；
        /// 实测期间同时运行主动扫描时 2–3 秒即可发现 4 个服务，因此音效 GATT 操作期间由 JblEqClient 持有本引用。
        /// </summary>
        public static void AcquireActiveScan()
        {
#if WINRT_BLE
            BluetoothLEAdvertisementWatcher old = null;
            TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementReceivedEventArgs> rh = null;
            TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementWatcherStoppedEventArgs> sh = null;
            lock (Gate)
            {
                _activeRef++;
                if (_watcher == null)
                {
                    CreateAndStartLocked();
                    return;
                }
                if (_watcher.ScanningMode == BluetoothLEScanningMode.Active) return;
                old = _watcher;
                rh = _received;
                sh = _stopped;
                _watcher = null;
                _received = null;
                _stopped = null;
            }
            // 先摘事件再停旧扫描器，避免触发 OnStopped 误重启；随后以主动模式重新开始
            try { old.Received -= rh; } catch { }
            try { old.Stopped -= sh; } catch { }
            try { old.Stop(); } catch { }
            Thread.Sleep(140);
            lock (Gate)
            {
                if (_watcher == null && (_want || _activeRef > 0)) CreateAndStartLocked();
            }
#else
            lock (Gate) { _activeRef++; }
#endif
        }

        /// <summary>释放主动扫描引用；没有其它引用且不需要监听时回到被动或停止。</summary>
        public static void ReleaseActiveScan()
        {
#if WINRT_BLE
            BluetoothLEAdvertisementWatcher old = null;
            TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementReceivedEventArgs> rh = null;
            TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementWatcherStoppedEventArgs> sh = null;
            bool needPassive = false;
            lock (Gate)
            {
                if (_activeRef > 0) _activeRef--;
                if (_activeRef <= 0)
                {
                    if (_watcher != null && _watcher.ScanningMode != BluetoothLEScanningMode.Passive)
                    {
                        old = _watcher;
                        rh = _received;
                        sh = _stopped;
                        _watcher = null;
                        _received = null;
                        _stopped = null;
                        needPassive = _want;
                    }
                }
            }
            if (old != null)
            {
                try { old.Received -= rh; } catch { }
                try { old.Stopped -= sh; } catch { }
                try { old.Stop(); } catch { }
            }
            if (needPassive)
            {
                Thread.Sleep(140);
                lock (Gate)
                {
                    if (_watcher == null && (_want || _activeRef > 0)) CreateAndStartLocked();
                }
            }
#else
            lock (Gate) { if (_activeRef > 0) _activeRef--; }
#endif
        }

        /// <summary>
        /// 暂停广播扫描为 JBL GATT 连接让出射频（由 BleScanArbiter 调用）；保持 _want/_activeRef 状态不变，
        /// ResumeAfterGatt 时按原状态恢复。
        /// </summary>
        public static void SuspendForGatt()
        {
#if WINRT_BLE
            BluetoothLEAdvertisementWatcher w = null;
            TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementReceivedEventArgs> rh = null;
            TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementWatcherStoppedEventArgs> sh = null;
            lock (Gate)
            {
                _suspended = true;
                w = _watcher;
                _watcher = null;
                rh = _received; _received = null;
                sh = _stopped; _stopped = null;
            }
            if (w != null)
            {
                try { w.Received -= rh; } catch { }
                try { w.Stopped -= sh; } catch { }
                try { w.Stop(); } catch { }
            }
#else
            lock (Gate) { _suspended = true; }
#endif
        }

        /// <summary>恢复广播扫描（按 _want / _activeRef 决定被动监听或主动扫描）。</summary>
        public static void ResumeAfterGatt()
        {
#if WINRT_BLE
            lock (Gate)
            {
                _suspended = false;
                if (_watcher == null && (_want || _activeRef > 0)) CreateAndStartLocked();
            }
#else
            lock (Gate) { _suspended = false; }
#endif
        }

        /// <summary>停止监听并释放扫描器；没有粗档位音响连接时调用，避免空耗。若音效 GATT 正在使用主动扫描则保持运行。</summary>
        public static void Stop()
        {
#if WINRT_BLE
            BluetoothLEAdvertisementWatcher w = null;
            TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementReceivedEventArgs> rh = null;
            TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementWatcherStoppedEventArgs> sh = null;
            lock (Gate)
            {
                _want = false;
                if (_activeRef > 0) return;
                w = _watcher; _watcher = null;
                rh = _received; _received = null;
                sh = _stopped; _stopped = null;
            }
            if (w != null)
            {
                try { w.Received -= rh; } catch { }
                try { w.Stopped -= sh; } catch { }
                try { w.Stop(); } catch { }
            }
#else
            lock (Gate) { _want = false; }
#endif
        }

        /// <summary>取某台音响最近一次广播电量；maxAgeMs 限制缓存时效（默认 15 秒）。</summary>
        public static bool TryGetLatest(ulong classicAddress, int maxAgeMs, out JblBleBatteryResult result)
        {
            result = null;
            ulong key = classicAddress & 0xFFFFFFFFFFUL;
            lock (Gate)
            {
                Entry e;
                if (!Latest.TryGetValue(key, out e) || e == null || e.Result == null) return false;
                double age = (DateTime.UtcNow - e.SeenUtc).TotalMilliseconds;
                if (maxAgeMs > 0 && age > maxAgeMs) return false;
                result = e.Result;
                return true;
            }
        }

#if WINRT_BLE
        /// <summary>取最近一次 Flip 6 广播的 BLE 地址（供音效直连复用，省去再扫一轮广播）。</summary>
        public static bool TryGetLatestLeAddress(int maxAgeMs, out ulong address, out BluetoothAddressType addressType)
        {
            address = 0;
            addressType = BluetoothAddressType.Public;
            lock (Gate)
            {
                if (_lastLeAddr == 0) return false;
                if (maxAgeMs > 0 && (DateTime.UtcNow - _lastLeUtc).TotalMilliseconds > maxAgeMs) return false;
                address = _lastLeAddr;
                addressType = _lastLeType;
                return true;
            }
        }

        /// <summary>等待一条在 sinceUtc 之后收到的 Flip 6 广播地址（确保主动扫描真正收到过广播，而不是复用旧缓存）。</summary>
        public static bool WaitForLeAddressAfter(DateTime sinceUtc, int timeoutMs, out ulong address, out BluetoothAddressType addressType)
        {
            address = 0;
            addressType = BluetoothAddressType.Public;
            int limit = Math.Max(300, timeoutMs);
            int start = Environment.TickCount;
            // 按真实经过时间计时，避免 Thread.Sleep(40) 实际约 47–62ms 把等待放大 1.5 倍
            while (unchecked((uint)(Environment.TickCount - start)) < (uint)limit)
            {
                lock (Gate)
                {
                    if (_lastLeAddr != 0 && _lastLeUtc >= sinceUtc)
                    {
                        address = _lastLeAddr;
                        addressType = _lastLeType;
                        return true;
                    }
                }
                Thread.Sleep(20);
            }
            return false;
        }
#endif

#if WINRT_BLE
        private static void CreateAndStartLocked()
        {
            if (_suspended) return;
            try
            {
                BluetoothLEAdvertisementWatcher w = new BluetoothLEAdvertisementWatcher();
                // 音效 GATT 操作期间切到主动扫描；纯电量监听时保持被动扫描以节省功耗
                w.ScanningMode = _activeRef > 0 ? BluetoothLEScanningMode.Active : BluetoothLEScanningMode.Passive;
                TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementReceivedEventArgs> rh = OnReceived;
                TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementWatcherStoppedEventArgs> sh = OnStopped;
                w.Received += rh;
                w.Stopped += sh;
                _watcher = w;
                _received = rh;
                _stopped = sh;
                w.Start();
            }
            catch
            {
                try { if (_watcher != null) _watcher.Stop(); } catch { }
                _watcher = null; _received = null; _stopped = null;
            }
        }

        private static void OnStopped(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementWatcherStoppedEventArgs args)
        {
            bool restart = false;
            lock (Gate)
            {
                if (ReferenceEquals(sender, _watcher))
                {
                    _watcher = null;
                    restart = (_want || _activeRef > 0) && !_suspended;
                }
            }
            if (!restart) return;
            // 蓝牙适配器偶发复位/系统关闭扫描器：1.5 秒后自动恢复监听
            ThreadPool.QueueUserWorkItem(delegate
            {
                Thread.Sleep(1500);
                lock (Gate)
                {
                    if ((_want || _activeRef > 0) && _watcher == null && !_suspended) CreateAndStartLocked();
                }
            });
        }

        private static byte[] BufferToBytes(IBuffer buffer)
        {
            if (buffer == null) return new byte[0];
            uint len = buffer.Length;
            if (len == 0 || len > 1024) return new byte[0];
            byte[] data = new byte[(int)len];
            DataReader r = DataReader.FromBuffer(buffer);
            try { r.ReadBytes(data); }
            finally { r.Dispose(); }
            return data;
        }

        private static void OnReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
        {
            try
            {
                if (args == null || args.Advertisement == null) return;
                var mds = args.Advertisement.ManufacturerData;
                if (mds == null || mds.Count == 0) return;
                for (int i = 0; i < mds.Count; i++)
                {
                    BluetoothLEManufacturerData md = mds[i];
                    if (md == null || md.CompanyId != 0x0057) continue;
                    byte[] data = BufferToBytes(md.Data);
                    int pct, raw; string range;
                    if (!JblProtocol.TryParseCoarseAdvBattery("204F", data, out pct, out range, out raw)) continue;
                    JblBleBatteryResult r = new JblBleBatteryResult();
                    r.Ok = true;
                    r.Percent = pct;
                    r.Charging = false;
                    r.Coarse = true;
                    r.RawLevel = raw;
                    r.RangeText = range ?? "";
                    r.Source = "JBL BLE 广播 0x0057 · 常驻监听（" + r.RangeText + "，非精确）";
                    ulong key = args.BluetoothAddress & 0xFFFFFFFFFFUL;
                    DateTime nowUtc = DateTime.UtcNow;
                    bool changed = false;
                    lock (Gate)
                    {
                        _lastLeAddr = args.BluetoothAddress;
                        _lastLeType = args.BluetoothAddressType;
                        _lastLeUtc = nowUtc;
                        Entry old;
                        if (!Latest.TryGetValue(key, out old) || old == null || old.Result == null
                            || old.Result.Percent != r.Percent || old.Result.RawLevel != r.RawLevel
                            || (old.Result.RangeText ?? "") != r.RangeText)
                            changed = true;
                        Latest[key] = new Entry { Result = r, SeenUtc = nowUtc };
                    }
                    if (!changed) continue;
                    Action<ulong, JblBleBatteryResult> h = Updated;
                    if (h != null)
                    {
                        try { h(key, r); } catch { }
                    }
                }
            }
            catch { }
        }
#endif
    }
}