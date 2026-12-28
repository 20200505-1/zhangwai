using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace PeripheralBattery
{
    /// <summary>
    /// 华为 PCManager 选件中心使用的 USB MCU 通道（M-Pencil 手写笔 / 智能磁吸键盘）。
    /// 协议来自 openego-hub 的公开逆向文档：设备接口 GUID dd0ebedb-f1d6-4cfa-acca-71e66d3178ca，
    /// 帧头 8 字节，packet[4] 区分笔（0x01）和键盘（0x02），packet[5] 为命令/事件码。
    /// 仅适用于带华为 MCU 桥的华为平板 / MateBook；普通电脑没有该接口时不会启用。
    /// </summary>
    public sealed class HuaweiMcuState
    {
        public bool ChannelAvailable;

        public bool PenSeen;
        public bool PenHasBattery;
        public int PenBattery;
        public bool PenHasCharging;
        public bool PenCharging;
        public bool PenHasConnected;
        public bool PenConnected;
        public bool PenHasModule;
        public uint PenModuleId;
        public string PenFirmware = "";
        public string PenHardware = "";
        public string PenSerial = "";
        public long PenLastTicks;

        public bool KbdSeen;
        public bool KbdHasBattery;
        public int KbdBattery;
        public bool KbdHasCharging;
        public bool KbdCharging;
        public bool KbdHasConnected;
        public bool KbdConnected;
        public bool KbdHasDetached;
        public bool KbdDetached;
        public string KbdFirmware = "";
        public string KbdHardware = "";
        public string KbdSerial = "";
        public long KbdLastTicks;

        public HuaweiMcuState Clone()
        {
            return (HuaweiMcuState)MemberwiseClone();
        }

        public void ResetPen()
        {
            PenSeen = false; PenHasBattery = false; PenBattery = 0;
            PenHasCharging = false; PenCharging = false;
            PenHasConnected = false; PenConnected = false;
            PenHasModule = false; PenModuleId = 0;
            PenFirmware = ""; PenHardware = ""; PenSerial = "";
            PenLastTicks = 0;
        }

        public void ResetKeyboard()
        {
            KbdSeen = false; KbdHasBattery = false; KbdBattery = 0;
            KbdHasCharging = false; KbdCharging = false;
            KbdHasConnected = false; KbdConnected = false;
            KbdHasDetached = false; KbdDetached = false;
            KbdFirmware = ""; KbdHardware = ""; KbdSerial = "";
            KbdLastTicks = 0;
        }

        public string Signature()
        {
            StringBuilder sb = new StringBuilder(160);
            sb.Append(ChannelAvailable ? '1' : '0').Append('|');
            sb.Append(PenSeen ? '1' : '0').Append(PenHasBattery ? '1' : '0').Append(PenBattery).Append('|');
            sb.Append(PenHasCharging ? '1' : '0').Append(PenCharging ? '1' : '0').Append('|');
            sb.Append(PenHasConnected ? '1' : '0').Append(PenConnected ? '1' : '0').Append('|');
            sb.Append(PenHasModule ? '1' : '0').Append(PenModuleId).Append('|');
            sb.Append(PenFirmware).Append('|').Append(PenHardware).Append('|').Append(PenSerial).Append('|');
            sb.Append(KbdSeen ? '1' : '0').Append(KbdHasBattery ? '1' : '0').Append(KbdBattery).Append('|');
            sb.Append(KbdHasCharging ? '1' : '0').Append(KbdCharging ? '1' : '0').Append('|');
            sb.Append(KbdHasConnected ? '1' : '0').Append(KbdConnected ? '1' : '0').Append('|');
            sb.Append(KbdHasDetached ? '1' : '0').Append(KbdDetached ? '1' : '0').Append('|');
            sb.Append(KbdFirmware).Append('|').Append(KbdHardware).Append('|').Append(KbdSerial);
            return sb.ToString();
        }
    }

    public static class HuaweiMcuProtocol
    {
        public const byte SubsystemPen = 0x01;
        public const byte SubsystemKeyboard = 0x02;

        public const byte CmdModule = 0x00;
        public const byte CmdSerial = 0x01;
        public const byte CmdHardware = 0x02;
        public const byte CmdFirmware = 0x03;
        public const byte CmdBattery = 0x08;
        public const byte CmdCharging = 0x09;
        public const byte CmdConnect = 0x12;
        public const byte CmdDetachStatus = 0x31;

        /// <summary>笔子系统查询帧：07 00 02 00 01 CMD 11 00（与 PenService.dll 一致）。</summary>
        public static byte[] BuildPenCommand(byte command)
        {
            return new byte[] { 0x07, 0x00, 0x02, 0x00, SubsystemPen, command, 0x11, 0x00 };
        }

        /// <summary>
        /// 键盘子系统查询帧：05 00 02 00 02 CMD 11 LEN。
        /// 原厂 CommandSendGetKeyboardChargingStatus 写 byte[7]=1 但只发 8 字节，这里逐字节保留。
        /// </summary>
        public static byte[] BuildKeyboardCommand(byte command)
        {
            byte len = command == CmdCharging ? (byte)0x01 : (byte)0x00;
            return new byte[] { 0x05, 0x00, 0x02, 0x00, SubsystemKeyboard, command, 0x11, len };
        }

        private static string DecodeString(byte[] packet, int offset, int length)
        {
            if (length <= 0) return "";
            int end = 0;
            while (end < length && packet[offset + end] != 0) end++;
            if (end <= 0) return "";
            try
            {
                string s = Encoding.UTF8.GetString(packet, offset, end).Trim();
                if (s.Length == 0) return "";
                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    if (c < 0x20 && c != '\t') return "";
                }
                return s;
            }
            catch { return ""; }
        }

        /// <summary>解析一条 MCU 事件帧并写入状态；识别到本驱动关心的事件时返回 true。</summary>
        public static bool ApplyFrame(HuaweiMcuState state, byte[] packet, long nowTicks)
        {
            if (state == null || packet == null || packet.Length < 8) return false;
            int payloadLen = packet[7];
            if (payloadLen > 56 || packet.Length < 8 + payloadLen) return false;

            byte subsystem = packet[4];
            byte command = packet[5];
            int off = 8;

            if (subsystem == SubsystemPen)
            {
                bool recognized = true;
                switch (command)
                {
                    case CmdModule:
                        if (payloadLen < 1 || payloadLen > 4) return false;
                        uint id = 0;
                        for (int i = 0; i < payloadLen; i++) id |= ((uint)packet[off + i]) << (8 * i);
                        state.PenHasModule = true;
                        state.PenModuleId = id;
                        break;
                    case CmdSerial:
                        if (payloadLen < 1) return false;
                        state.PenSerial = DecodeString(packet, off, payloadLen);
                        break;
                    case CmdHardware:
                        if (payloadLen < 1) return false;
                        state.PenHardware = DecodeString(packet, off, payloadLen);
                        break;
                    case CmdFirmware:
                        if (payloadLen < 1) return false;
                        state.PenFirmware = DecodeString(packet, off, payloadLen);
                        break;
                    case CmdBattery:
                    case 0x2C: // 重连后的主动电量上报
                        if (payloadLen < 1 || packet[off] > 100) return false;
                        state.PenHasBattery = true;
                        state.PenBattery = packet[off];
                        if (command == 0x2C) { state.PenHasConnected = true; state.PenConnected = true; }
                        break;
                    case CmdCharging:
                        if (payloadLen < 1) return false;
                        state.PenHasCharging = true;
                        state.PenCharging = packet[off] != 0;
                        break;
                    case 0x10: // DevConnect
                    case CmdConnect: // DevPairStatus（文档确认为连接状态）
                    case 0x71: // PenConnStatus
                        if (payloadLen < 1) return false;
                        state.PenHasConnected = true;
                        state.PenConnected = packet[off] != 0;
                        break;
                    default:
                        recognized = false;
                        break;
                }
                if (!recognized) return false;
                state.PenSeen = true;
                state.PenLastTicks = nowTicks;
                return true;
            }

            if (subsystem == SubsystemKeyboard)
            {
                bool recognized = true;
                switch (command)
                {
                    case CmdModule:
                        if (payloadLen < 1) return false;
                        break;
                    case CmdSerial:
                        if (payloadLen < 1) return false;
                        state.KbdSerial = DecodeString(packet, off, payloadLen);
                        break;
                    case CmdHardware:
                        if (payloadLen < 1) return false;
                        state.KbdHardware = DecodeString(packet, off, payloadLen);
                        break;
                    case CmdFirmware:
                        if (payloadLen < 1) return false;
                        state.KbdFirmware = DecodeString(packet, off, payloadLen);
                        break;
                    case CmdBattery:
                        if (payloadLen < 1 || packet[off] > 100) return false;
                        state.KbdHasBattery = true;
                        state.KbdBattery = packet[off];
                        break;
                    case CmdCharging:
                        if (payloadLen < 1) return false;
                        state.KbdHasCharging = true;
                        state.KbdCharging = packet[off] != 0;
                        break;
                    case CmdConnect:
                        if (payloadLen < 1) return false;
                        state.KbdHasConnected = true;
                        state.KbdConnected = packet[off] != 0;
                        break;
                    case CmdDetachStatus:
                        if (payloadLen < 1) return false;
                        state.KbdHasDetached = true;
                        state.KbdDetached = packet[off] == 0;
                        break;
                    default:
                        recognized = false;
                        break;
                }
                if (!recognized) return false;
                // 除了 0x12 明确报告“未连接”以外，其余任何键盘子系统应答都说明键盘当前在线。
                if (command != CmdConnect)
                {
                    state.KbdHasConnected = true;
                    state.KbdConnected = true;
                }
                if (state.KbdConnected) state.KbdSeen = true;
                state.KbdLastTicks = nowTicks;
                return true;
            }

            return false;
        }

        public static string ResolvePenName(uint moduleId, string firmware)
        {
            switch (moduleId)
            {
                case 49: return "HUAWEI M-Pencil（第一代）";
                case 282: return "HUAWEI M-Pen 2";
                case 283:
                case 65819: return "HUAWEI M-Pencil（第二代）";
                case 4468738: return "HUAWEI M-Pencil（第三代）";
            }
            string fw = (firmware ?? "").ToUpperInvariant();
            if (fw.IndexOf("CD54S", StringComparison.Ordinal) >= 0) return "HUAWEI M-Pencil（第三代）";
            if (fw.IndexOf("CD54", StringComparison.Ordinal) >= 0) return "HUAWEI M-Pencil（第二代）";
            if (fw.IndexOf("CD52", StringComparison.Ordinal) >= 0) return "HUAWEI M-Pencil（第一代）";
            return "华为 M-Pencil 手写笔";
        }

        public static string ResolveKeyboardName(string firmware)
        {
            string fw = (firmware ?? "").ToUpperInvariant();
            if (fw.IndexOf("DIRACR", StringComparison.Ordinal) >= 0) return "华为智能磁吸键盘（MateBook E）";
            if (fw.IndexOf("GAOKUN", StringComparison.Ordinal) >= 0) return "华为智能磁吸键盘";
            return "华为智能磁吸键盘";
        }
    }

    public sealed class HuaweiMcuClient : IDisposable
    {
        private static readonly Guid InterfaceGuid = new Guid("dd0ebedb-f1d6-4cfa-acca-71e66d3178ca");
        private const uint DIGCF_PRESENT = 0x02;
        private const uint DIGCF_DEVICEINTERFACE = 0x10;
        private const int PacketSize = 64;
        private const int PollIntervalMs = 30000;
        private const int DeviceTimeoutMs = 90000;
        private const int ERROR_IO_PENDING = 997;
        private const int ERROR_OPERATION_ABORTED = 995;

        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "ReadFile")]
        private static extern bool ReadFilePtr(IntPtr h, IntPtr buffer, int length, out int read, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "WriteFile")]
        private static extern bool WriteFilePtr(IntPtr h, IntPtr buffer, int length, out int written, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "GetOverlappedResult")]
        private static extern bool GetOverlappedResultPtr(IntPtr h, IntPtr overlapped, out int transferred, bool wait);
        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "CancelIoEx")]
        private static extern bool CancelIoExPtr(IntPtr h, IntPtr overlapped);

        private readonly object _lifecycleLock = new object();
        private readonly ManualResetEvent _stop = new ManualResetEvent(false);
        private Thread _thread;
        private Action<HuaweiMcuState> _changed;
        private Action<string> _log;
        private bool _disposed;

        private IntPtr _handle = new IntPtr(-1);
        private IntPtr _readEvent = IntPtr.Zero;
        private IntPtr _writeEvent = IntPtr.Zero;
        private IntPtr _readOv = IntPtr.Zero;
        private IntPtr _readBuf = IntPtr.Zero;
        private IntPtr _writeOv = IntPtr.Zero;
        private IntPtr _writeBuf = IntPtr.Zero;
        private bool _readQuarantined;
        private bool _writeQuarantined;
        private int _ovSize;
        private HuaweiMcuState _state = new HuaweiMcuState();
        private string _lastSignature = "";
        private bool _loggedMissing;

        public HuaweiMcuClient(Action<HuaweiMcuState> changed, Action<string> log)
        {
            _changed = changed;
            _log = log;
            _ovSize = Marshal.SizeOf(typeof(Native.OVERLAPPED));
        }

        public void Start()
        {
            lock (_lifecycleLock)
            {
                if (_thread != null || _disposed) return;
                _thread = new Thread(Run);
                _thread.IsBackground = true;
                _thread.Name = "HuaweiMcuPoller";
                _thread.Start();
            }
        }

        public void Stop()
        {
            _stop.Set();
            Thread t;
            lock (_lifecycleLock) t = _thread;
            if (t != null && t.IsAlive)
            {
                try { t.Join(1800); } catch { }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
            try { _stop.Close(); } catch { }
        }

        private void LogLine(string line)
        {
            Action<string> log = _log;
            if (log != null) { try { log(line); } catch { } }
        }

        private void Notify(bool force)
        {
            HuaweiMcuState snapshot = _state.Clone();
            string sig = snapshot.Signature();
            if (!force && sig == _lastSignature) return;
            _lastSignature = sig;
            Action<HuaweiMcuState> cb = _changed;
            if (cb != null) { try { cb(snapshot); } catch { } }
        }

        private static long NowTicks()
        {
            return DateTime.UtcNow.Ticks;
        }

        private static string FindDevicePath()
        {
            Guid guid = InterfaceGuid;
            IntPtr set = Native.SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == new IntPtr(-1)) return null;
            try
            {
                for (uint index = 0; index < 16; index++)
                {
                    Native.SP_DEVICE_INTERFACE_DATA data = new Native.SP_DEVICE_INTERFACE_DATA();
                    data.cbSize = Marshal.SizeOf(typeof(Native.SP_DEVICE_INTERFACE_DATA));
                    if (!Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, index, ref data)) break;
                    int needed = 0;
                    Native.SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out needed, IntPtr.Zero);
                    if (needed <= 0) continue;
                    IntPtr buffer = Marshal.AllocHGlobal(needed);
                    try
                    {
                        Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
                        if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref data, buffer, needed, out needed, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringUni(new IntPtr(buffer.ToInt64() + 4));
                        if (!string.IsNullOrEmpty(path)) return path;
                    }
                    finally { Marshal.FreeHGlobal(buffer); }
                }
            }
            finally { Native.SetupDiDestroyDeviceInfoList(set); }
            return null;
        }

        private bool OpenChannel()
        {
            CloseChannel();
            string path = FindDevicePath();
            if (string.IsNullOrEmpty(path)) return false;

            IntPtr h = Native.CreateFileW(path,
                Native.GENERIC_READ | Native.GENERIC_WRITE,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (h == new IntPtr(-1)) return false;

            _handle = h;
            _readQuarantined = false;
            _writeQuarantined = false;
            _readEvent = Native.CreateEventW(IntPtr.Zero, true, false, null);
            _writeEvent = Native.CreateEventW(IntPtr.Zero, true, false, null);
            _readOv = Marshal.AllocHGlobal(_ovSize);
            _writeOv = Marshal.AllocHGlobal(_ovSize);
            _readBuf = Marshal.AllocHGlobal(PacketSize);
            _writeBuf = Marshal.AllocHGlobal(PacketSize);
            if (_readEvent == IntPtr.Zero || _writeEvent == IntPtr.Zero ||
                _readOv == IntPtr.Zero || _writeOv == IntPtr.Zero ||
                _readBuf == IntPtr.Zero || _writeBuf == IntPtr.Zero)
            {
                CloseChannel();
                return false;
            }
            return true;
        }

        private void CloseChannel()
        {
            if (_handle != new IntPtr(-1))
            {
                Native.CloseHandle(_handle);
                _handle = new IntPtr(-1);
            }
            // 关闭句柄会取消未完成 I/O；等内核不再碰缓冲区后再释放非托管内存与事件句柄。
            // 极端情况下若内核仍未完成，宁可留下这一小块内存/句柄，也不能释放正在被内核写入的地址。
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
            _readQuarantined = false;
            _writeQuarantined = false;
        }

        private void PrepareOverlapped(IntPtr ovPtr, IntPtr ev)
        {
            Native.OVERLAPPED ov = new Native.OVERLAPPED();
            ov.hEvent = ev;
            Marshal.StructureToPtr(ov, ovPtr, false);
        }

        // 返回值：1=收到包，0=超时，-1=设备错误，-2=取消未完成（需重开通道）
        private int ReadPacket(out byte[] packet)
        {
            packet = null;
            if (_handle == new IntPtr(-1) || _readOv == IntPtr.Zero) return -1;
            PrepareOverlapped(_readOv, _readEvent);
            Native.ResetEvent(_readEvent);
            int got = 0;
            bool ok = ReadFilePtr(_handle, _readBuf, PacketSize, out got, _readOv);
            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                if (err != ERROR_IO_PENDING) return -1;
                uint wait = Native.WaitForSingleObject(_readEvent, 220);
                if (wait != 0)
                {
                    CancelIoExPtr(_handle, _readOv);
                    uint drain = Native.WaitForSingleObject(_readEvent, 180);
                    if (drain != 0)
                    {
                        _readQuarantined = true;
                        return -2;
                    }
                    int dummy;
                    GetOverlappedResultPtr(_handle, _readOv, out dummy, false);
                    return 0;
                }
                if (!GetOverlappedResultPtr(_handle, _readOv, out got, false))
                {
                    int e2 = Marshal.GetLastWin32Error();
                    if (e2 == ERROR_OPERATION_ABORTED) return 0;
                    return -1;
                }
            }
            if (got <= 0) return 0;
            int n = Math.Min(got, PacketSize);
            packet = new byte[n];
            Marshal.Copy(_readBuf, packet, 0, n);
            return 1;
        }

        // 0=成功，-1=普通失败，-2=取消未完成（需重开通道）
        private int WritePacket(byte[] bytes)
        {
            if (_handle == new IntPtr(-1) || _writeOv == IntPtr.Zero) return -1;
            if (bytes == null || bytes.Length == 0 || bytes.Length > PacketSize) return -1;
            PrepareOverlapped(_writeOv, _writeEvent);
            Native.ResetEvent(_writeEvent);
            Marshal.Copy(bytes, 0, _writeBuf, bytes.Length);
            int written = 0;
            bool ok = WriteFilePtr(_handle, _writeBuf, bytes.Length, out written, _writeOv);
            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                if (err != ERROR_IO_PENDING) return -1;
                uint wait = Native.WaitForSingleObject(_writeEvent, 700);
                if (wait != 0)
                {
                    CancelIoExPtr(_handle, _writeOv);
                    uint drain = Native.WaitForSingleObject(_writeEvent, 180);
                    if (drain != 0)
                    {
                        _writeQuarantined = true;
                        return -2;
                    }
                    return -1;
                }
                if (!GetOverlappedResultPtr(_handle, _writeOv, out written, false)) return -1;
            }
            return written == bytes.Length ? 0 : -1;
        }

        private int SendMany(byte[][] frames)
        {
            int ok = 0;
            for (int i = 0; i < frames.Length; i++)
            {
                int r = WritePacket(frames[i]);
                if (r == 0) ok++;
                else if (r == -2) return -2;
            }
            return ok;
        }

        private int SendInitialQueries()
        {
            byte[] penCmds = new byte[] { 0x00, 0x01, 0x02, 0x03, 0x08, 0x09, 0x12 };
            byte[] kbdCmds = new byte[] { 0x12, 0x03, 0x08, 0x09, 0x02, 0x01, 0x31 };
            for (int i = 0; i < penCmds.Length; i++)
            {
                int r = WritePacket(HuaweiMcuProtocol.BuildPenCommand(penCmds[i]));
                if (r == -2) return -2;
            }
            for (int i = 0; i < kbdCmds.Length; i++)
            {
                int r = WritePacket(HuaweiMcuProtocol.BuildKeyboardCommand(kbdCmds[i]));
                if (r == -2) return -2;
            }
            return 0;
        }

        private int SendPollQueries()
        {
            byte[][] frames = new byte[][]
            {
                HuaweiMcuProtocol.BuildPenCommand(0x08),
                HuaweiMcuProtocol.BuildPenCommand(0x09),
                HuaweiMcuProtocol.BuildKeyboardCommand(0x08),
                HuaweiMcuProtocol.BuildKeyboardCommand(0x09),
                HuaweiMcuProtocol.BuildKeyboardCommand(0x12),
                HuaweiMcuProtocol.BuildKeyboardCommand(0x31)
            };
            return SendMany(frames);
        }

        private void CheckTimeouts()
        {
            long now = NowTicks();
            long limit = TimeSpan.TicksPerMillisecond * DeviceTimeoutMs;
            bool changed = false;
            if (_state.PenSeen && _state.PenLastTicks > 0 && now - _state.PenLastTicks > limit)
            {
                _state.ResetPen();
                changed = true;
            }
            if (_state.KbdSeen && _state.KbdLastTicks > 0 && now - _state.KbdLastTicks > limit)
            {
                _state.ResetKeyboard();
                changed = true;
            }
            if (changed) Notify(false);
        }

        private void PublishDisconnected()
        {
            bool hadChannel = _state.ChannelAvailable || _state.PenSeen || _state.KbdSeen;
            _state = new HuaweiMcuState();
            if (hadChannel)
            {
                _lastSignature = "";
                Notify(true);
            }
        }

        private void Run()
        {
            bool lastOpened = false;
            while (!_stop.WaitOne(0))
            {
                if (!OpenChannel())
                {
                    if (lastOpened)
                    {
                        lastOpened = false;
                        PublishDisconnected();
                        LogLine("huawei mcu: interface closed");
                    }
                    else if (!_loggedMissing)
                    {
                        _loggedMissing = true;
                        LogLine("huawei mcu: interface not present; M-Pencil / smart magnetic keyboard support idle");
                    }
                    if (_stop.WaitOne(3000)) break;
                    continue;
                }

                lastOpened = true;
                _loggedMissing = false;
                _state = new HuaweiMcuState();
                _state.ChannelAvailable = true;
                _lastSignature = "";
                Notify(true);
                LogLine("huawei mcu: interface opened");

                long nextPoll = NowTicks() + TimeSpan.TicksPerMillisecond * PollIntervalMs;
                bool fatal = false;
                int init = SendInitialQueries();
                if (init == -2) fatal = true;
                else LogLine("huawei mcu: initial queries sent");

                while (!fatal && !_stop.WaitOne(0))
                {
                    byte[] packet;
                    int r = ReadPacket(out packet);
                    if (r == -2) { fatal = true; break; }
                    if (r < 0) { fatal = true; break; }
                    if (r == 1 && packet != null)
                    {
                        if (HuaweiMcuProtocol.ApplyFrame(_state, packet, NowTicks()))
                            Notify(false);
                    }
                    long now = NowTicks();
                    if (now >= nextPoll)
                    {
                        nextPoll = now + TimeSpan.TicksPerMillisecond * PollIntervalMs;
                        if (SendPollQueries() == -2) { fatal = true; break; }
                    }
                    CheckTimeouts();
                }

                CloseChannel();
                PublishDisconnected();
                LogLine("huawei mcu: interface closed");
                lastOpened = false;
                if (_stop.WaitOne(1200)) break;
            }
            CloseChannel();
            PublishDisconnected();
        }
    }
}