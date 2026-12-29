using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace PeripheralBattery
{
    public sealed class BtDeviceInfo
    {
        public ulong Address;
        public string Name = "";
        public bool Connected;
        public bool Remembered;
        public uint ClassOfDevice;

        public string AddressHex
        {
            get { return Address.ToString("X12"); }
        }

        /// <summary>ClassOfDevice 次类为扬声器（loudspeaker），或设备名符合蓝牙音响特征。</summary>
        public bool IsLoudspeaker
        {
            get
            {
                uint major = (ClassOfDevice >> 8) & 0x1F;
                uint minor = (ClassOfDevice >> 2) & 0x3F;
                if (major == 0x04 && minor == 0x05) return true;
                return DeviceProfileStore.LooksLikeSpeakerName(Name);
            }
        }

        /// <summary>ClassOfDevice 主类为音频/视频，且次类为耳机 / 免提 / 头戴耳机 / 扬声器，或名称符合音频设备特征。</summary>
        public bool IsAudioHeadset
        {
            get
            {
                uint major = (ClassOfDevice >> 8) & 0x1F;
                uint minor = (ClassOfDevice >> 2) & 0x3F;
                if (major == 0x04 && (minor == 0x01 || minor == 0x02 || minor == 0x05 || minor == 0x06)) return true;
                if (DeviceProfileStore.LooksLikeSpeakerName(Name)) return true;
                string low = (Name ?? "").ToLowerInvariant();
                if (low.Length == 0) return false;
                if (low.Contains("freebuds") || low.Contains("flypods") || low.Contains("freeclip") || low.Contains("freebuds")) return true;
                if (low.Contains("airpods") || low.Contains("beats")) return true;
                if (low.StartsWith("wi-sp") || low.StartsWith("wh-") || low.StartsWith("wf-") || low.StartsWith("mdr-") || low.Contains("linkbuds")) return true;
                if (low.Contains("headphone") || low.Contains("headset") || low.Contains("耳机")) return true;
                return false;
            }
        }
    }

    /// <summary>
    /// 轻量级蓝牙连接监听：每 ~0.9 秒通过 bthprops 查询一次已配对蓝牙设备的 fConnected 状态（新鲜枚举，单次 <1ms）。
    /// 不询问、不扫描未知设备，只读取 Windows 已知的蓝牙设备列表，开销很小。
    /// 首次轮询作为基线（已连接的设备不会误弹），之后只在“断开 → 连接”或新设备出现并连接时触发事件。
    /// </summary>
    public sealed class BluetoothMonitor : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEMTIME
        {
            public ushort wYear, wMonth, wDayOfWeek, wDay, wHour, wMinute, wSecond, wMilliseconds;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BLUETOOTH_ADDRESS
        {
            public ulong ullLong;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct BLUETOOTH_DEVICE_INFO
        {
            public int dwSize;
            public BLUETOOTH_ADDRESS Address;
            public uint ulClassofDevice;
            [MarshalAs(UnmanagedType.Bool)] public bool fConnected;
            [MarshalAs(UnmanagedType.Bool)] public bool fRemembered;
            [MarshalAs(UnmanagedType.Bool)] public bool fAuthenticated;
            public SYSTEMTIME stLastSeen;
            public SYSTEMTIME stLastUsed;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BLUETOOTH_DEVICE_SEARCH_PARAMS
        {
            public int dwSize;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnAuthenticated;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnRemembered;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnUnknown;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnConnected;
            [MarshalAs(UnmanagedType.Bool)] public bool fIssueInquiry;
            public byte cTimeoutMultiplier;
            public IntPtr hRadio;
        }

        [DllImport("bthprops.cpl", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr BluetoothFindFirstDevice(ref BLUETOOTH_DEVICE_SEARCH_PARAMS p, ref BLUETOOTH_DEVICE_INFO info);
        [DllImport("bthprops.cpl", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool BluetoothFindNextDevice(IntPtr h, ref BLUETOOTH_DEVICE_INFO info);
        [DllImport("bthprops.cpl", SetLastError = true)]
        private static extern bool BluetoothFindDeviceClose(IntPtr h);

        private Thread _thread;
        private volatile bool _stopping;
        private readonly ManualResetEvent _stopEvent = new ManualResetEvent(false);
        private readonly AutoResetEvent _wakeEvent = new AutoResetEvent(false);
        private readonly Dictionary<ulong, bool> _state = new Dictionary<ulong, bool>();
        private readonly Dictionary<ulong, string> _names = new Dictionary<ulong, string>();
        private bool _baselineDone;
        private string _pairedSignature = "";

        public Action<BtDeviceInfo> Connected;
        public Action<BtDeviceInfo> Disconnected;
        public Action<List<BtDeviceInfo>> PairedAudio;
        public Action<string> Log;

        public void Start()
        {
            if (_thread != null) return;
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Name = "BluetoothMonitor";
            _thread.Start();
        }

        /// <summary>设备节点变化 / 外部唤醒时立即补做一次蓝牙连接检查，不必等下一个轮询周期。</summary>
        public void Poke()
        {
            try { _wakeEvent.Set(); } catch { }
        }

        private void Loop()
        {
            while (!_stopping)
            {
                try { PollOnce(); }
                catch (Exception ex)
                {
                    if (Log != null) { try { Log("bluetooth monitor exception: " + ex.Message); } catch { } }
                }
                // v18.68.9：连接判定改用新鲜枚举（实测单次约 0.7ms，不再被共享缓存拖慢数秒）。
                // v18.69.0：轮询间隔由 900ms 缩短到 350ms（单次仍 <1ms），并保留 Poke() 在设备广播变化时立即补查。
                int idx = WaitHandle.WaitAny(new WaitHandle[] { _stopEvent, _wakeEvent }, 350);
                if (idx == 0) break;
            }
        }

        private void PollOnce()
        {
            // 连接状态判断必须用新鲜枚举：共享短缓存可能正好是连接前 1 秒的数据，会让弹窗晚一拍甚至数秒。
            List<BtDeviceInfo> list = EnumerateFresh();
            Dictionary<ulong, BtDeviceInfo> now = new Dictionary<ulong, BtDeviceInfo>();
            for (int i = 0; i < list.Count; i++) now[list[i].Address] = list[i];

            if (!_baselineDone)
            {
                _baselineDone = true;
                foreach (KeyValuePair<ulong, BtDeviceInfo> kv in now)
                {
                    _state[kv.Key] = kv.Value.Connected;
                    _names[kv.Key] = kv.Value.Name;
                }
                if (Log != null)
                {
                    int c = 0;
                    foreach (KeyValuePair<ulong, BtDeviceInfo> kv in now) if (kv.Value.Connected) c++;
                    try { Log("bluetooth monitor baseline: " + now.Count + " paired, " + c + " connected"); } catch { }
                }
                NotifyPairedAudio(now);
                return;
            }

            foreach (KeyValuePair<ulong, BtDeviceInfo> kv in now)
            {
                bool old;
                bool existed = _state.TryGetValue(kv.Key, out old);
                _state[kv.Key] = kv.Value.Connected;
                _names[kv.Key] = kv.Value.Name;
                if (!existed)
                {
                    if (kv.Value.Connected && Connected != null) Connected(kv.Value);
                }
                else if (!old && kv.Value.Connected)
                {
                    if (Connected != null) Connected(kv.Value);
                }
                else if (old && !kv.Value.Connected)
                {
                    if (Disconnected != null) Disconnected(kv.Value);
                }
            }

            List<ulong> gone = new List<ulong>();
            foreach (KeyValuePair<ulong, bool> kv in _state)
                if (!now.ContainsKey(kv.Key)) gone.Add(kv.Key);
            for (int i = 0; i < gone.Count; i++)
            {
                bool was;
                _state.TryGetValue(gone[i], out was);
                string nm;
                _names.TryGetValue(gone[i], out nm);
                _state.Remove(gone[i]);
                _names.Remove(gone[i]);
                if (was && Disconnected != null)
                {
                    BtDeviceInfo info = new BtDeviceInfo();
                    info.Address = gone[i];
                    info.Name = nm ?? "";
                    info.Connected = false;
                    Disconnected(info);
                }
            }

            NotifyPairedAudio(now);
        }

        private void NotifyPairedAudio(Dictionary<ulong, BtDeviceInfo> now)
        {
            List<BtDeviceInfo> audio = new List<BtDeviceInfo>();
            List<string> keys = new List<string>();
            foreach (KeyValuePair<ulong, BtDeviceInfo> kv in now)
            {
                BtDeviceInfo info = kv.Value;
                if (!info.Remembered && !info.Connected) continue;
                if (!info.IsAudioHeadset) continue;
                audio.Add(info);
                keys.Add(info.AddressHex + ":" + (info.Name ?? ""));
            }
            keys.Sort(StringComparer.Ordinal);
            string sig = string.Join("|", keys.ToArray());
            if (sig == _pairedSignature) return;
            _pairedSignature = sig;
            if (PairedAudio != null)
            {
                try { PairedAudio(audio); } catch { }
            }
        }

        /// <summary>绕过共享缓存强制读取一次最新连接状态，并把结果写入共享缓存供其它后台循环复用。</summary>
        public static List<BtDeviceInfo> EnumerateFresh()
        {
            lock (_enumGate)
            {
                List<BtDeviceInfo> fresh = EnumerateUncached();
                _enumCache = CloneBtList(fresh);
                _enumCacheUtc = DateTime.UtcNow;
                return CloneBtList(fresh);
            }
        }

        public static List<BtDeviceInfo> Enumerate()
        {
            // v18.68.7：连接监听、Windows 蓝牙电量、JBL 电量三个后台循环都会枚举已配对蓝牙设备，
            // 共享 1.2 秒短缓存并返回副本，避免同一时刻重复调用 bthprops（每次约 5~10ms）。
            lock (_enumGate)
            {
                if (_enumCache != null && (DateTime.UtcNow - _enumCacheUtc).TotalMilliseconds < 1200)
                    return CloneBtList(_enumCache);
                List<BtDeviceInfo> fresh = EnumerateUncached();
                _enumCache = fresh;
                _enumCacheUtc = DateTime.UtcNow;
                return CloneBtList(fresh);
            }
        }

        private static readonly object _enumGate = new object();
        private static List<BtDeviceInfo> _enumCache;
        private static DateTime _enumCacheUtc = DateTime.MinValue;

        private static List<BtDeviceInfo> CloneBtList(List<BtDeviceInfo> src)
        {
            List<BtDeviceInfo> copy = new List<BtDeviceInfo>(src.Count);
            for (int i = 0; i < src.Count; i++)
            {
                BtDeviceInfo s = src[i];
                if (s == null) continue;
                BtDeviceInfo c = new BtDeviceInfo();
                c.Address = s.Address;
                c.Name = s.Name;
                c.Connected = s.Connected;
                c.Remembered = s.Remembered;
                c.ClassOfDevice = s.ClassOfDevice;
                copy.Add(c);
            }
            return copy;
        }

        private static List<BtDeviceInfo> EnumerateUncached()
        {
            List<BtDeviceInfo> result = new List<BtDeviceInfo>();
            try
            {
                BLUETOOTH_DEVICE_SEARCH_PARAMS p = new BLUETOOTH_DEVICE_SEARCH_PARAMS();
                p.dwSize = Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_SEARCH_PARAMS));
                p.fReturnAuthenticated = true;
                p.fReturnRemembered = true;
                p.fReturnUnknown = false;
                p.fReturnConnected = true;
                p.fIssueInquiry = false;
                p.cTimeoutMultiplier = 1;
                p.hRadio = IntPtr.Zero;

                BLUETOOTH_DEVICE_INFO d = new BLUETOOTH_DEVICE_INFO();
                d.dwSize = Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_INFO));

                IntPtr h = BluetoothFindFirstDevice(ref p, ref d);
                if (h == IntPtr.Zero) return result;
                try
                {
                    do
                    {
                        BtDeviceInfo info = new BtDeviceInfo();
                        info.Address = d.Address.ullLong;
                        info.Name = (d.szName ?? "").Trim();
                        info.Connected = d.fConnected;
                        info.Remembered = d.fRemembered;
                        info.ClassOfDevice = d.ulClassofDevice;
                        result.Add(info);
                    } while (BluetoothFindNextDevice(h, ref d));
                }
                finally
                {
                    BluetoothFindDeviceClose(h);
                }
            }
            catch
            {
                // 没有蓝牙适配器或系统不支持时返回空列表即可。
            }
            return result;
        }

        public void Dispose()
        {
            _stopping = true;
            try { _stopEvent.Set(); } catch { }
            try { _wakeEvent.Set(); } catch { }
            try { if (_thread != null && _thread.IsAlive) _thread.Join(800); } catch { }
            try { _stopEvent.Close(); } catch { }
            try { _wakeEvent.Close(); } catch { }
        }
    }
}