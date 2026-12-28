using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PeripheralBattery
{
    public sealed class HidDeviceInfo
    {
        public string Path;
        public ushort VendorId;
        public ushort ProductId;
        public ushort Version;
        public string Product;
        public ushort UsagePage;
        public ushort Usage;
        public int InLen;
        public int OutLen;
        public int FeatureLen;
        public int InterfaceNumber;

        public string IdString
        {
            get { return VendorId.ToString("X4") + ":" + ProductId.ToString("X4"); }
        }
    }

    public static class HidEnumerator
    {
        // 多个后台轮询线程（前行者键盘、华为鼠标/星遥 GT、Compx 键盘等）都会枚举 HID 设备，
        // 逐台 CreateFile / 读取报告描述符开销不小。这里做 3 秒共享缓存，避免重复枚举；
        // 手动刷新或需要强制重扫时调用 Enumerate(true) / InvalidateCache()。
        private const int CacheTtlMs = 3000;
        private static readonly object CacheLock = new object();
        private static readonly object EnumLock = new object();
        private static List<HidDeviceInfo> _cache;
        private static DateTime _cacheUtc = DateTime.MinValue;
        // v18.68.9：失效代数——设备连接瞬间如果另一个轮询线程刚好在枚举，
        // 它拿到的是“连接前”的旧结果，不能在失效之后又把旧结果写回缓存，否则新设备仍会被缓存挡住 3 秒。
        private static int _generation;

        public static List<HidDeviceInfo> Enumerate()
        {
            return Enumerate(false);
        }

        public static List<HidDeviceInfo> Enumerate(bool force)
        {
            lock (CacheLock)
            {
                if (!force && _cache != null && (DateTime.UtcNow - _cacheUtc).TotalMilliseconds < CacheTtlMs)
                    return CloneList(_cache);
            }
            lock (EnumLock)
            {
                int gen;
                lock (CacheLock)
                {
                    if (!force && _cache != null && (DateTime.UtcNow - _cacheUtc).TotalMilliseconds < CacheTtlMs)
                        return CloneList(_cache);
                    gen = _generation;
                }
                List<HidDeviceInfo> fresh = EnumerateUncached();
                lock (CacheLock)
                {
                    // 枚举期间缓存被失效（设备刚接入）：不发布旧结果，交给紧随其后的唤醒轮询重新枚举。
                    if (_generation == gen)
                    {
                        _cache = fresh;
                        _cacheUtc = DateTime.UtcNow;
                    }
                }
                return CloneList(fresh);
            }
        }

        public static void InvalidateCache()
        {
            lock (CacheLock)
            {
                _cache = null;
                _cacheUtc = DateTime.MinValue;
                _generation++;
            }
        }

        private static List<HidDeviceInfo> CloneList(List<HidDeviceInfo> src)
        {
            List<HidDeviceInfo> copy = new List<HidDeviceInfo>(src.Count);
            for (int i = 0; i < src.Count; i++) copy.Add(src[i]);
            return copy;
        }

        private static List<HidDeviceInfo> EnumerateUncached()
        {
            List<HidDeviceInfo> list = new List<HidDeviceInfo>();
            Guid guid;
            Native.HidD_GetHidGuid(out guid);
            IntPtr set = Native.SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (set == new IntPtr(-1)) return list;
            try
            {
                uint index = 0;
                while (true)
                {
                    Native.SP_DEVICE_INTERFACE_DATA data = new Native.SP_DEVICE_INTERFACE_DATA();
                    data.cbSize = Marshal.SizeOf(typeof(Native.SP_DEVICE_INTERFACE_DATA));
                    if (!Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, index, ref data)) break;
                    index++;

                    int needed = 0;
                    Native.SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out needed, IntPtr.Zero);
                    if (needed <= 0) continue;
                    IntPtr buffer = Marshal.AllocHGlobal(needed);
                    try
                    {
                        Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
                        if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref data, buffer, needed, out needed, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringUni(new IntPtr(buffer.ToInt64() + 4));
                        HidDeviceInfo info = Describe(path);
                        if (info != null) list.Add(info);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(set);
            }
            return list;
        }

        private static HidDeviceInfo Describe(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            IntPtr h = Native.CreateFileW(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
            if (h == new IntPtr(-1)) return null;
            try
            {
                Native.HIDD_ATTRIBUTES attrs = new Native.HIDD_ATTRIBUTES();
                attrs.Size = Marshal.SizeOf(typeof(Native.HIDD_ATTRIBUTES));
                if (!Native.HidD_GetAttributes(h, ref attrs)) return null;

                IntPtr preparsed;
                if (!Native.HidD_GetPreparsedData(h, out preparsed)) return null;
                Native.HIDP_CAPS caps;
                try
                {
                    if (Native.HidP_GetCaps(preparsed, out caps) != 0x00110000) return null;
                }
                finally
                {
                    Native.HidD_FreePreparsedData(preparsed);
                }

                StringBuilder product = new StringBuilder(256);
                Native.HidD_GetProductString(h, product, 512);

                HidDeviceInfo info = new HidDeviceInfo();
                info.Path = path;
                info.VendorId = attrs.VendorID;
                info.ProductId = attrs.ProductID;
                info.Version = attrs.VersionNumber;
                info.Product = product.ToString().Trim();
                info.UsagePage = caps.UsagePage;
                info.Usage = caps.Usage;
                info.InLen = caps.InputReportByteLength;
                info.OutLen = caps.OutputReportByteLength;
                info.FeatureLen = caps.FeatureReportByteLength;
                info.InterfaceNumber = ParseInterface(path);
                return info;
            }
            finally
            {
                Native.CloseHandle(h);
            }
        }

        private static int ParseInterface(string path)
        {
            Match m = Regex.Match(path, "mi_([0-9a-fA-F]{2})", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                try { return Convert.ToInt32(m.Groups[1].Value, 16); }
                catch { }
            }
            return 0;
        }
    }

    public sealed class HidConnection : IDisposable
    {
        // 重叠 I/O 必须使用非托管、地址稳定的缓冲区与 OVERLAPPED：
        // 不能用托管 byte[] / 栈上的 OVERLAPPED，否则 I/O 挂起期间 GC 移动数组或栈帧复用，
        // 内核稍后写入的是已失效的地址，会破坏托管堆（表现为 GC 在 ScanForFinalization 中随机崩溃）。
        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "ReadFile")]
        private static extern bool ReadFilePtr(IntPtr h, IntPtr buffer, int length, out int read, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "WriteFile")]
        private static extern bool WriteFilePtr(IntPtr h, IntPtr buffer, int length, out int written, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "GetOverlappedResult")]
        private static extern bool GetOverlappedResultPtr(IntPtr h, IntPtr overlapped, out int transferred, bool wait);
        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "CancelIoEx")]
        private static extern bool CancelIoExPtr(IntPtr h, IntPtr overlapped);

        private const int ERROR_IO_PENDING = 997;
        private const int ReadSize = 64;
        private const int WriteSize = 256;

        private IntPtr _handle = new IntPtr(-1);
        private IntPtr _readEvent = IntPtr.Zero;
        private IntPtr _writeEvent = IntPtr.Zero;
        private IntPtr _readOv = IntPtr.Zero;
        private IntPtr _writeOv = IntPtr.Zero;
        private IntPtr _readBuf = IntPtr.Zero;
        private IntPtr _writeBuf = IntPtr.Zero;
        private bool _readQuarantined;
        private bool _writeQuarantined;
        private readonly int _ovSize;
        private bool _disposed;

        public HidConnection(string path)
        {
            _ovSize = Marshal.SizeOf(typeof(Native.OVERLAPPED));
            _handle = Native.CreateFileW(path, Native.GENERIC_READ | Native.GENERIC_WRITE,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING,
                Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (_handle == new IntPtr(-1)) return;
            _readEvent = Native.CreateEventW(IntPtr.Zero, true, false, null);
            _writeEvent = Native.CreateEventW(IntPtr.Zero, true, false, null);
            _readOv = Marshal.AllocHGlobal(_ovSize);
            _writeOv = Marshal.AllocHGlobal(_ovSize);
            _readBuf = Marshal.AllocHGlobal(ReadSize);
            _writeBuf = Marshal.AllocHGlobal(WriteSize);
        }

        public bool IsOpen
        {
            get
            {
                return _handle != new IntPtr(-1) && !_disposed &&
                    !_readQuarantined && !_writeQuarantined &&
                    _readEvent != IntPtr.Zero && _writeEvent != IntPtr.Zero &&
                    _readOv != IntPtr.Zero && _writeOv != IntPtr.Zero &&
                    _readBuf != IntPtr.Zero && _writeBuf != IntPtr.Zero;
            }
        }

        private void PrepareOverlapped(IntPtr ovPtr, IntPtr ev)
        {
            Native.OVERLAPPED ov = new Native.OVERLAPPED();
            ov.hEvent = ev;
            Marshal.StructureToPtr(ov, ovPtr, false);
        }

        public bool Write(byte[] buffer, int timeoutMs)
        {
            if (!IsOpen || buffer == null || buffer.Length <= 0 || buffer.Length > WriteSize) return false;
            PrepareOverlapped(_writeOv, _writeEvent);
            Native.ResetEvent(_writeEvent);
            Marshal.Copy(buffer, 0, _writeBuf, buffer.Length);
            int written = 0;
            bool ok = WriteFilePtr(_handle, _writeBuf, buffer.Length, out written, _writeOv);
            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                if (err != ERROR_IO_PENDING) return false;
                if (Native.WaitForSingleObject(_writeEvent, (uint)Math.Max(0, timeoutMs)) != 0)
                {
                    CancelIoExPtr(_handle, _writeOv);
                    // 必须等内核真正结束这次 I/O 后才能复用/释放缓冲区
                    uint drain = Native.WaitForSingleObject(_writeEvent, 600);
                    if (drain != 0) { _writeQuarantined = true; return false; }
                    int dummy;
                    GetOverlappedResultPtr(_handle, _writeOv, out dummy, false);
                    return false;
                }
                if (!GetOverlappedResultPtr(_handle, _writeOv, out written, false)) return false;
            }
            return written == buffer.Length;
        }

        public byte[] Read(int timeoutMs)
        {
            if (!IsOpen || timeoutMs <= 0) return null;
            PrepareOverlapped(_readOv, _readEvent);
            Native.ResetEvent(_readEvent);
            int got = 0;
            bool ok = ReadFilePtr(_handle, _readBuf, ReadSize, out got, _readOv);
            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                if (err != ERROR_IO_PENDING) return null;
                if (Native.WaitForSingleObject(_readEvent, (uint)timeoutMs) != 0)
                {
                    CancelIoExPtr(_handle, _readOv);
                    // 等取消完成（内核不再写 _readOv/_readBuf）后再返回，避免悬挂 I/O 写坏已释放内存
                    uint drain = Native.WaitForSingleObject(_readEvent, 600);
                    if (drain != 0) { _readQuarantined = true; return null; }
                    int dummy;
                    GetOverlappedResultPtr(_handle, _readOv, out dummy, false);
                    return null;
                }
                if (!GetOverlappedResultPtr(_handle, _readOv, out got, false)) return null;
            }
            if (got <= 0) return null;
            if (got > ReadSize) got = ReadSize;
            byte[] result = new byte[got];
            Marshal.Copy(_readBuf, result, 0, got);
            return result;
        }

        public static long NowMs()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        public void Flush(int quietMs, int maxMs)
        {
            long end = NowMs() + maxMs;
            while (NowMs() < end)
            {
                byte[] r = Read(quietMs);
                if (r == null) break;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_handle != new IntPtr(-1)) { Native.CloseHandle(_handle); _handle = new IntPtr(-1); }
            // 关闭句柄会取消未完成 I/O；等内核不再碰这两块非托管内存后再释放。
            // 极端情况下若取消仍未落定，宁可留下这一小块内存/句柄，也不能释放内核仍可能写入的地址。
            bool readDone = true;
            bool writeDone = true;
            if (_readQuarantined && _readEvent != IntPtr.Zero)
                readDone = Native.WaitForSingleObject(_readEvent, 800) == 0;
            if (_writeQuarantined && _writeEvent != IntPtr.Zero)
                writeDone = Native.WaitForSingleObject(_writeEvent, 800) == 0;
            if (_readOv != IntPtr.Zero) { if (readDone) Marshal.FreeHGlobal(_readOv); _readOv = IntPtr.Zero; }
            if (_writeOv != IntPtr.Zero) { if (writeDone) Marshal.FreeHGlobal(_writeOv); _writeOv = IntPtr.Zero; }
            if (_readBuf != IntPtr.Zero) { if (readDone) Marshal.FreeHGlobal(_readBuf); _readBuf = IntPtr.Zero; }
            if (_writeBuf != IntPtr.Zero) { if (writeDone) Marshal.FreeHGlobal(_writeBuf); _writeBuf = IntPtr.Zero; }
            if (_readEvent != IntPtr.Zero) { if (readDone) Native.CloseHandle(_readEvent); _readEvent = IntPtr.Zero; }
            if (_writeEvent != IntPtr.Zero) { if (writeDone) Native.CloseHandle(_writeEvent); _writeEvent = IntPtr.Zero; }
        }
    }
}