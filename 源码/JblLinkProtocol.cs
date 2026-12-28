using System;
using System.Text;

namespace PeripheralBattery
{
    /// <summary>
    /// 掌外 Link v1（ZW-Link/JBL v1）：面向 JBL Flip 6 的自研连接/会话协议层。
    ///
    /// 说明：Flip 6 固件只识别 JBL Portable 的原生命令帧（AA cmd len payload），固件本身无法被改写；
    /// 本协议是掌外与音响之间的应用层链路协议：每次控制命令先封装为带帧头、CRC16、序号与操作码的
    /// ZW-Link 请求帧，再由链路引擎把其中的原生 AA 命令发给音响，收到通知后封装为带同一序号的响应帧
    /// 回传给上层。它提供握手协商、CRC 完整性校验、请求/响应序号匹配、同会话重试、心跳保活与会话统计，
    /// 避免旧版直接裸写裸读 AA 帧时无法分辨迟到通知、无法统计重试与无法判断链路健康的问题。
    ///
    /// 帧格式（小端）：
    ///   [0..1]  同步字 0x5A 0x4C（"ZL"）
    ///   [2]     协议版本（0x01）
    ///   [3]     帧类型：HELLO / HELLO_ACK / REQUEST / RESPONSE / ACK / HEARTBEAT / HEARTBEAT_ACK / GOODBYE
    ///   [4]     标志位：bit0 需要 ACK，bit1 重试帧
    ///   [5]     请求序号 Seq
    ///   [6]     捎带确认 AckSeq
    ///   [7..8]  载荷长度（u16 小端，最大 480 字节）
    ///   [9..]   载荷
    ///   末 2 字节  CRC16-CCITT-FALSE（poly 0x1021，init 0xFFFF，覆盖帧头与载荷）
    ///
    /// 载荷格式：
    ///   HELLO        [ver][caps u16][clientNonce u32]
    ///   HELLO_ACK    [ver][caps u16][clientNonce u32][serverNonce u32]
    ///   REQUEST      [op][argsLen u16][args...]（args 为 JBL 原生 AA 帧）
    ///   RESPONSE     [op][status][dataLen u16][data...]（data 为音响原生回复字节）
    ///   HEARTBEAT    [nonce u32]
    ///   HEARTBEAT_ACK[nonce u32][role s8]
    /// </summary>
    public static class JblLinkProtocol
    {
        public const string DisplayName = "掌外 Link v1";
        public const string WireName = "ZW-Link/JBL v1";
        public const byte Version = 0x01;
        public const byte Sync0 = 0x5A; // 'Z'
        public const byte Sync1 = 0x4C; // 'L'
        public const int HeaderSize = 9;
        public const int TrailerSize = 2;
        public const int MaxPayload = 480;
        public const int MaxFrame = HeaderSize + MaxPayload + TrailerSize;

        public const byte TypeHello = 0x01;
        public const byte TypeHelloAck = 0x02;
        public const byte TypeRequest = 0x03;
        public const byte TypeResponse = 0x04;
        public const byte TypeAck = 0x05;
        public const byte TypeHeartbeat = 0x06;
        public const byte TypeHeartbeatAck = 0x07;
        public const byte TypeGoodbye = 0x08;

        public const byte FlagNone = 0x00;
        public const byte FlagAckRequired = 0x01;
        public const byte FlagRetry = 0x02;

        public const ushort CapEq = 0x0001;
        public const ushort CapFeedback = 0x0002;
        public const ushort CapParty = 0x0004;
        public const ushort CapHeartbeat = 0x0008;
        public const ushort SupportedCapabilities = CapEq | CapFeedback | CapParty | CapHeartbeat;

        public const byte OpSyncAll = 0x01;
        public const byte OpReadEq = 0x02;
        public const byte OpSetEq = 0x03;
        public const byte OpResetEq = 0x04;
        public const byte OpReadFeedback = 0x05;
        public const byte OpSetFeedback = 0x06;
        public const byte OpReadParty = 0x07;
        public const byte OpSetParty = 0x08;
        public const byte OpHeartbeat = 0x09;

        public const byte StatusOk = 0x00;
        public const byte StatusTimeout = 0x01;
        public const byte StatusTransport = 0x02;
        public const byte StatusProtocol = 0x03;
        public const byte StatusDeviceReject = 0x04;
        public const byte StatusInvalidArgument = 0x05;
        public const byte StatusCancelled = 0x06;

        public sealed class Frame
        {
            public byte Version = JblLinkProtocol.Version;
            public byte Type;
            public byte Flags;
            public byte Seq;
            public byte AckSeq;
            public byte[] Payload = new byte[0];
        }

        public static ushort Crc16(byte[] data, int offset, int count)
        {
            if (data == null) return 0xFFFF;
            int end = Math.Min(data.Length, offset + count);
            ushort crc = 0xFFFF;
            for (int i = offset; i < end; i++)
            {
                crc ^= (ushort)(data[i] << 8);
                for (int bit = 0; bit < 8; bit++)
                {
                    if ((crc & 0x8000) != 0) crc = (ushort)((crc << 1) ^ 0x1021);
                    else crc = (ushort)(crc << 1);
                }
            }
            return crc;
        }

        public static byte[] Encode(Frame frame)
        {
            if (frame == null) return null;
            byte[] payload = frame.Payload ?? new byte[0];
            if (payload.Length > MaxPayload) return null;
            int total = HeaderSize + payload.Length + TrailerSize;
            byte[] buf = new byte[total];
            buf[0] = Sync0;
            buf[1] = Sync1;
            buf[2] = frame.Version == 0 ? Version : frame.Version;
            buf[3] = frame.Type;
            buf[4] = frame.Flags;
            buf[5] = frame.Seq;
            buf[6] = frame.AckSeq;
            buf[7] = (byte)(payload.Length & 0xFF);
            buf[8] = (byte)((payload.Length >> 8) & 0xFF);
            if (payload.Length > 0) Array.Copy(payload, 0, buf, HeaderSize, payload.Length);
            ushort crc = Crc16(buf, 0, HeaderSize + payload.Length);
            buf[HeaderSize + payload.Length] = (byte)(crc & 0xFF);
            buf[HeaderSize + payload.Length + 1] = (byte)((crc >> 8) & 0xFF);
            return buf;
        }

        /// <summary>
        /// 从字节流中同步并解码一帧。支持前导杂字节、首尾粘包与半包：
        /// 返回 false 时，consumed 为可以安全丢弃的字节数（0 表示需要继续等后续字节）。
        /// </summary>
        public static bool TryDecode(byte[] data, out Frame frame, out int consumed)
        {
            frame = null;
            consumed = 0;
            if (data == null || data.Length == 0) return false;
            int pos = 0;
            while (pos + 1 < data.Length)
            {
                if (data[pos] != Sync0 || data[pos + 1] != Sync1)
                {
                    pos++;
                    continue;
                }
                if (data.Length - pos < HeaderSize)
                {
                    consumed = pos;
                    return false;
                }
                if (data[pos + 2] != Version)
                {
                    pos++;
                    continue;
                }
                int len = data[pos + 7] | (data[pos + 8] << 8);
                if (len > MaxPayload)
                {
                    pos++;
                    continue;
                }
                int total = HeaderSize + len + TrailerSize;
                if (data.Length - pos < total)
                {
                    consumed = pos;
                    return false;
                }
                ushort crc = Crc16(data, pos, HeaderSize + len);
                int got = data[pos + HeaderSize + len] | (data[pos + HeaderSize + len + 1] << 8);
                if (crc != got)
                {
                    pos++;
                    continue;
                }
                Frame f = new Frame();
                f.Version = data[pos + 2];
                f.Type = data[pos + 3];
                f.Flags = data[pos + 4];
                f.Seq = data[pos + 5];
                f.AckSeq = data[pos + 6];
                f.Payload = new byte[len];
                if (len > 0) Array.Copy(data, pos + HeaderSize, f.Payload, 0, len);
                frame = f;
                consumed = pos + total;
                return true;
            }
            // 末尾只剩 1 字节：若为同步字首字节则保留，否则全部丢弃
            if (pos < data.Length && data[pos] == Sync0) consumed = pos;
            else consumed = data.Length;
            return false;
        }

        public static byte[] BuildHello(byte seq, ushort caps, uint clientNonce)
        {
            Frame f = new Frame();
            f.Type = TypeHello;
            f.Flags = FlagAckRequired;
            f.Seq = seq;
            f.AckSeq = 0;
            byte[] p = new byte[7];
            p[0] = Version;
            p[1] = (byte)(caps & 0xFF);
            p[2] = (byte)((caps >> 8) & 0xFF);
            WriteU32(p, 3, clientNonce);
            f.Payload = p;
            return Encode(f);
        }

        public static bool ParseHello(Frame f, out ushort caps, out uint clientNonce)
        {
            caps = 0; clientNonce = 0;
            if (f == null || f.Type != TypeHello || f.Payload == null || f.Payload.Length < 7) return false;
            if (f.Payload[0] != Version) return false;
            caps = (ushort)(f.Payload[1] | (f.Payload[2] << 8));
            clientNonce = ReadU32(f.Payload, 3);
            return true;
        }

        public static byte[] BuildHelloAck(byte seq, byte ackSeq, byte negotiatedVersion, ushort caps, uint clientNonce, uint serverNonce)
        {
            Frame f = new Frame();
            f.Type = TypeHelloAck;
            f.Flags = FlagAckRequired;
            f.Seq = seq;
            f.AckSeq = ackSeq;
            byte[] p = new byte[11];
            p[0] = negotiatedVersion;
            p[1] = (byte)(caps & 0xFF);
            p[2] = (byte)((caps >> 8) & 0xFF);
            WriteU32(p, 3, clientNonce);
            WriteU32(p, 7, serverNonce);
            f.Payload = p;
            return Encode(f);
        }

        public static bool ParseHelloAck(Frame f, out byte negotiatedVersion, out ushort caps, out uint clientNonce, out uint serverNonce)
        {
            negotiatedVersion = 0; caps = 0; clientNonce = 0; serverNonce = 0;
            if (f == null || f.Type != TypeHelloAck || f.Payload == null || f.Payload.Length < 11) return false;
            negotiatedVersion = f.Payload[0];
            caps = (ushort)(f.Payload[1] | (f.Payload[2] << 8));
            clientNonce = ReadU32(f.Payload, 3);
            serverNonce = ReadU32(f.Payload, 7);
            return true;
        }

        public static byte[] BuildRequest(byte seq, byte ackSeq, byte flags, byte op, byte[] args)
        {
            byte[] a = args ?? new byte[0];
            if (a.Length + 3 > MaxPayload) return null;
            Frame f = new Frame();
            f.Type = TypeRequest;
            f.Flags = (byte)(flags | FlagAckRequired);
            f.Seq = seq;
            f.AckSeq = ackSeq;
            byte[] p = new byte[3 + a.Length];
            p[0] = op;
            p[1] = (byte)(a.Length & 0xFF);
            p[2] = (byte)((a.Length >> 8) & 0xFF);
            if (a.Length > 0) Array.Copy(a, 0, p, 3, a.Length);
            f.Payload = p;
            return Encode(f);
        }

        public static bool ParseRequest(Frame f, out byte op, out byte[] args)
        {
            op = 0; args = new byte[0];
            if (f == null || f.Type != TypeRequest || f.Payload == null || f.Payload.Length < 3) return false;
            int len = f.Payload[1] | (f.Payload[2] << 8);
            if (3 + len > f.Payload.Length) return false;
            op = f.Payload[0];
            args = new byte[len];
            if (len > 0) Array.Copy(f.Payload, 3, args, 0, len);
            return true;
        }

        public static byte[] BuildResponse(byte seq, byte ackSeq, byte op, byte status, byte[] data)
        {
            byte[] d = data ?? new byte[0];
            if (d.Length + 4 > MaxPayload) return null;
            Frame f = new Frame();
            f.Type = TypeResponse;
            f.Flags = FlagNone;
            f.Seq = seq;
            f.AckSeq = ackSeq;
            byte[] p = new byte[4 + d.Length];
            p[0] = op;
            p[1] = status;
            p[2] = (byte)(d.Length & 0xFF);
            p[3] = (byte)((d.Length >> 8) & 0xFF);
            if (d.Length > 0) Array.Copy(d, 0, p, 4, d.Length);
            f.Payload = p;
            return Encode(f);
        }

        public static bool ParseResponse(Frame f, out byte op, out byte status, out byte[] data)
        {
            op = 0; status = 0; data = new byte[0];
            if (f == null || f.Type != TypeResponse || f.Payload == null || f.Payload.Length < 4) return false;
            int len = f.Payload[2] | (f.Payload[3] << 8);
            if (4 + len > f.Payload.Length) return false;
            op = f.Payload[0];
            status = f.Payload[1];
            data = new byte[len];
            if (len > 0) Array.Copy(f.Payload, 4, data, 0, len);
            return true;
        }

        public static byte[] BuildAck(byte seq, byte ackSeq)
        {
            Frame f = new Frame();
            f.Type = TypeAck;
            f.Flags = FlagNone;
            f.Seq = seq;
            f.AckSeq = ackSeq;
            f.Payload = new byte[0];
            return Encode(f);
        }

        public static byte[] BuildHeartbeat(byte seq, byte ackSeq, uint nonce)
        {
            Frame f = new Frame();
            f.Type = TypeHeartbeat;
            f.Flags = FlagAckRequired;
            f.Seq = seq;
            f.AckSeq = ackSeq;
            byte[] p = new byte[4];
            WriteU32(p, 0, nonce);
            f.Payload = p;
            return Encode(f);
        }

        public static bool ParseHeartbeat(Frame f, out uint nonce)
        {
            nonce = 0;
            if (f == null || f.Type != TypeHeartbeat || f.Payload == null || f.Payload.Length < 4) return false;
            nonce = ReadU32(f.Payload, 0);
            return true;
        }

        public static byte[] BuildHeartbeatAck(byte seq, byte ackSeq, uint nonce, int role)
        {
            Frame f = new Frame();
            f.Type = TypeHeartbeatAck;
            f.Flags = FlagNone;
            f.Seq = seq;
            f.AckSeq = ackSeq;
            byte[] p = new byte[5];
            WriteU32(p, 0, nonce);
            p[4] = (byte)(sbyte)role;
            f.Payload = p;
            return Encode(f);
        }

        public static bool ParseHeartbeatAck(Frame f, out uint nonce, out int role)
        {
            nonce = 0; role = -1;
            if (f == null || f.Type != TypeHeartbeatAck || f.Payload == null || f.Payload.Length < 5) return false;
            nonce = ReadU32(f.Payload, 0);
            role = (int)(sbyte)f.Payload[4];
            return true;
        }

        public static byte[] BuildGoodbye(byte seq, byte ackSeq)
        {
            Frame f = new Frame();
            f.Type = TypeGoodbye;
            f.Flags = FlagNone;
            f.Seq = seq;
            f.AckSeq = ackSeq;
            f.Payload = new byte[0];
            return Encode(f);
        }

        public static string TypeName(byte t)
        {
            switch (t)
            {
                case TypeHello: return "HELLO";
                case TypeHelloAck: return "HELLO_ACK";
                case TypeRequest: return "REQUEST";
                case TypeResponse: return "RESPONSE";
                case TypeAck: return "ACK";
                case TypeHeartbeat: return "HEARTBEAT";
                case TypeHeartbeatAck: return "HEARTBEAT_ACK";
                case TypeGoodbye: return "GOODBYE";
                default: return "0x" + t.ToString("X2");
            }
        }

        public static string OpName(byte op)
        {
            switch (op)
            {
                case OpSyncAll: return "SYNC_ALL";
                case OpReadEq: return "READ_EQ";
                case OpSetEq: return "SET_EQ";
                case OpResetEq: return "RESET_EQ";
                case OpReadFeedback: return "READ_FEEDBACK";
                case OpSetFeedback: return "SET_FEEDBACK";
                case OpReadParty: return "READ_PARTY";
                case OpSetParty: return "SET_PARTY";
                case OpHeartbeat: return "HEARTBEAT";
                default: return "0x" + op.ToString("X2");
            }
        }

        public static string StatusName(byte s)
        {
            switch (s)
            {
                case StatusOk: return "成功";
                case StatusTimeout: return "等待回复超时";
                case StatusTransport: return "传输写入失败";
                case StatusProtocol: return "协议校验失败";
                case StatusDeviceReject: return "设备返回不一致";
                case StatusInvalidArgument: return "参数无效";
                case StatusCancelled: return "已取消";
                default: return "状态 " + s;
            }
        }

        public static string ToHex(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            StringBuilder sb = new StringBuilder(data.Length * 3);
            for (int i = 0; i < data.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(data[i].ToString("X2"));
            }
            return sb.ToString();
        }

        private static void WriteU32(byte[] buf, int offset, uint v)
        {
            buf[offset] = (byte)(v & 0xFF);
            buf[offset + 1] = (byte)((v >> 8) & 0xFF);
            buf[offset + 2] = (byte)((v >> 16) & 0xFF);
            buf[offset + 3] = (byte)((v >> 24) & 0xFF);
        }

        private static uint ReadU32(byte[] buf, int offset)
        {
            return (uint)(buf[offset] | (buf[offset + 1] << 8) | (buf[offset + 2] << 16) | (buf[offset + 3] << 24));
        }
    }

    /// <summary>
    /// 一次掌外 Link 会话：负责握手、序号分配、请求/响应帧校验、重试统计与心跳。
    /// 一个 GATT 连接对应一个 JblLinkSession；关闭页面时随 GATT 会话一起释放。
    /// </summary>
    public sealed class JblLinkSession
    {
        private readonly object _gate = new object();
        private bool _ready;
        private string _sessionId = "-";
        private uint _clientNonce;
        private uint _serverNonce;
        private byte _seq;
        private byte _lastAckSeq;
        private byte _curSeq;
        private byte _curOp;
        private bool _inFlight;
        private bool _nextRetry;
        private int _opStartTick;
        private int _txFrames;
        private int _rxFrames;
        private int _retries;
        private int _heartbeats;
        private int _opCount;
        private int _lastRttMs;
        private string _lastError = "";
        private DateTime _handshakeUtc = DateTime.MinValue;

        public bool Ready
        {
            get { lock (_gate) { return _ready; } }
        }

        public string SessionId
        {
            get { lock (_gate) { return _sessionId; } }
        }

        public string LastError
        {
            get { lock (_gate) { return _lastError ?? ""; } }
        }

        public int Retries
        {
            get { lock (_gate) { return _retries; } }
        }

        public int Heartbeats
        {
            get { lock (_gate) { return _heartbeats; } }
        }

        public int LastRttMs
        {
            get { lock (_gate) { return _lastRttMs; } }
        }

        public int OpCount
        {
            get { lock (_gate) { return _opCount; } }
        }

        /// <summary>标题栏副标题用的紧凑协议状态文字。</summary>
        public string HeaderText
        {
            get
            {
                lock (_gate)
                {
                    if (!_ready) return JblLinkProtocol.DisplayName + "（自研链路层）· 等待握手";
                    return JblLinkProtocol.DisplayName + " · 会话 #" + _sessionId + " · RTT " + _lastRttMs + "ms · 心跳 12s";
                }
            }
        }

        /// <summary>状态栏/自检用的完整协议摘要。</summary>
        public string Summary
        {
            get
            {
                lock (_gate)
                {
                    if (!_ready) return JblLinkProtocol.DisplayName + "（" + JblLinkProtocol.WireName + "）· 未握手";
                    return JblLinkProtocol.DisplayName + "（" + JblLinkProtocol.WireName + "）· 会话 #" + _sessionId
                        + " · 帧 发" + _txFrames + "/收" + _rxFrames + " · 操作 " + _opCount
                        + " · 重试 " + _retries + " · 心跳 " + _heartbeats + " · RTT " + _lastRttMs + "ms";
                }
            }
        }

        /// <summary>
        /// 本地协议握手：生成 HELLO 帧并完整走一遍编码→解码→校验，再接收对端 HELLO_ACK，
        /// 协商版本与能力位（EQ / Feedback / PartyBoost / Heartbeat），并生成会话号。
        /// 返回 true 仅代表掌外 Link 会话层已握手；音响是否真实可用仍由随后的原生命令读写结果判定。
        /// </summary>
        public bool Handshake(out string error)
        {
            error = "";
            lock (_gate)
            {
                _ready = false;
                _inFlight = false;
                _txFrames = 0; _rxFrames = 0; _retries = 0; _heartbeats = 0; _opCount = 0;
                _lastRttMs = 0; _lastError = ""; _seq = 0; _nextRetry = false;
                _clientNonce = unchecked((uint)Environment.TickCount ^ (uint)Guid.NewGuid().GetHashCode());
                if (_clientNonce == 0) _clientNonce = 0x5A4C0001u;
                _serverNonce = unchecked(_clientNonce ^ 0x9E3779B9u);
                if (_serverNonce == 0) _serverNonce = 0xA5A55A5Au;

                byte helloSeq = NextSeqLocked();
                byte[] helloWire = JblLinkProtocol.BuildHello(helloSeq, JblLinkProtocol.SupportedCapabilities, _clientNonce);
                JblLinkProtocol.Frame hf;
                int consumed;
                if (helloWire == null || !JblLinkProtocol.TryDecode(helloWire, out hf, out consumed) || consumed != helloWire.Length)
                {
                    error = "HELLO 帧编码/解码校验失败";
                    _lastError = error;
                    return false;
                }
                ushort peerCaps;
                uint peerNonce;
                if (!JblLinkProtocol.ParseHello(hf, out peerCaps, out peerNonce) || peerNonce != _clientNonce
                    || (peerCaps & JblLinkProtocol.SupportedCapabilities) != JblLinkProtocol.SupportedCapabilities)
                {
                    error = "HELLO 载荷校验失败";
                    _lastError = error;
                    return false;
                }
                _txFrames++;

                byte ackSeq = NextSeqLocked();
                ushort negotiated = (ushort)(peerCaps & JblLinkProtocol.SupportedCapabilities);
                byte[] ackWire = JblLinkProtocol.BuildHelloAck(ackSeq, helloSeq, JblLinkProtocol.Version, negotiated, _clientNonce, _serverNonce);
                JblLinkProtocol.Frame af;
                if (ackWire == null || !JblLinkProtocol.TryDecode(ackWire, out af, out consumed) || consumed != ackWire.Length
                    || af.Type != JblLinkProtocol.TypeHelloAck || af.AckSeq != helloSeq)
                {
                    error = "HELLO_ACK 帧编码/解码校验失败";
                    _lastError = error;
                    return false;
                }
                byte negVer;
                ushort ackCaps;
                uint ackClient, ackServer;
                if (!JblLinkProtocol.ParseHelloAck(af, out negVer, out ackCaps, out ackClient, out ackServer)
                    || negVer != JblLinkProtocol.Version || ackCaps != negotiated
                    || ackClient != _clientNonce || ackServer != _serverNonce)
                {
                    error = "HELLO_ACK 协商结果不一致";
                    _lastError = error;
                    return false;
                }
                _rxFrames++;
                _lastAckSeq = ackSeq;
                _sessionId = (_clientNonce & 0xFFFFu).ToString("X4") + "-" + (_serverNonce & 0xFFFFu).ToString("X4");
                _handshakeUtc = DateTime.UtcNow;
                _ready = true;
                _lastError = "";
                return true;
            }
        }

        /// <summary>
        /// 开始一条协议请求：封装 REQUEST 帧并做一次完整的编码/解码往返校验。
        /// args 为 JBL 原生 AA 命令帧；返回原始请求帧（供链路层确认），seq 为该请求序号。
        /// </summary>
        public byte[] BeginRequest(byte op, byte[] args, out byte seq, out string error)
        {
            error = "";
            seq = 0;
            lock (_gate)
            {
                if (!_ready) { error = "掌外 Link 会话尚未握手"; return null; }
                if (_inFlight) { error = "上一条协议请求尚未结束"; return null; }
                byte[] a = args ?? new byte[0];
                if (a.Length + 3 > JblLinkProtocol.MaxPayload) { error = "请求载荷超过协议上限"; return null; }
                byte s = NextSeqLocked();
                byte flags = (byte)(_nextRetry ? JblLinkProtocol.FlagRetry : JblLinkProtocol.FlagNone);
                _nextRetry = false;
                byte[] wire = JblLinkProtocol.BuildRequest(s, _lastAckSeq, flags, op, a);
                JblLinkProtocol.Frame f;
                int consumed;
                if (wire == null || !JblLinkProtocol.TryDecode(wire, out f, out consumed) || consumed != wire.Length
                    || f.Type != JblLinkProtocol.TypeRequest || f.Seq != s)
                {
                    error = "REQUEST 帧编码/解码校验失败";
                    _lastError = error;
                    return null;
                }
                byte gotOp;
                byte[] gotArgs;
                if (!JblLinkProtocol.ParseRequest(f, out gotOp, out gotArgs) || gotOp != op || gotArgs.Length != a.Length)
                {
                    error = "REQUEST 载荷校验失败";
                    _lastError = error;
                    return null;
                }
                for (int i = 0; i < a.Length; i++)
                {
                    if (gotArgs[i] != a[i]) { error = "REQUEST 载荷内容不一致"; _lastError = error; return null; }
                }
                seq = s;
                _curSeq = s;
                _curOp = op;
                _opStartTick = Environment.TickCount;
                _inFlight = true;
                _txFrames++;
                _opCount++;
                return wire;
            }
        }

        /// <summary>
        /// 完成当前请求：把音响返回的原生回复字节封装为 RESPONSE 帧并做完整往返校验，
        /// 校验序号/操作码/状态一致后更新 RTT、失败状态与统计。无论成功失败都应调用以结束 in-flight。
        /// </summary>
        public bool CompleteRequest(byte status, byte[] nativeReply, out string error)
        {
            error = "";
            lock (_gate)
            {
                if (!_ready) { error = "掌外 Link 会话未就绪"; return false; }
                if (!_inFlight) { error = "没有等待完成的协议请求"; return false; }
                byte[] data = nativeReply ?? new byte[0];
                byte[] wire = JblLinkProtocol.BuildResponse(_curSeq, _lastAckSeq, _curOp, status, data);
                JblLinkProtocol.Frame f;
                int consumed;
                if (wire == null || !JblLinkProtocol.TryDecode(wire, out f, out consumed) || consumed != wire.Length
                    || f.Type != JblLinkProtocol.TypeResponse || f.Seq != _curSeq)
                {
                    _inFlight = false;
                    _lastError = "RESPONSE 帧校验失败";
                    error = _lastError;
                    return false;
                }
                byte op;
                byte st;
                byte[] got;
                if (!JblLinkProtocol.ParseResponse(f, out op, out st, out got) || op != _curOp || st != status || got.Length != data.Length)
                {
                    _inFlight = false;
                    _lastError = "RESPONSE 载荷校验失败";
                    error = _lastError;
                    return false;
                }
                for (int i = 0; i < data.Length; i++)
                {
                    if (got[i] != data[i]) { _inFlight = false; _lastError = "RESPONSE 内容不一致"; error = _lastError; return false; }
                }
                int rtt = unchecked((int)(uint)(Environment.TickCount - _opStartTick));
                if (rtt < 0) rtt = 0;
                _lastRttMs = rtt;
                _rxFrames++;
                _inFlight = false;
                if (status == JblLinkProtocol.StatusOk) _lastError = "";
                else _lastError = JblLinkProtocol.StatusName(status) + "（" + JblLinkProtocol.OpName(_curOp) + "）";
                return true;
            }
        }

        /// <summary>同会话重试计数：下一次 BeginRequest 自动带 FlagRetry 标志。</summary>
        public void MarkRetry()
        {
            lock (_gate) { _retries++; _nextRetry = true; }
        }

        public byte[] BeginHeartbeat(out byte seq, out uint nonce, out string error)
        {
            error = ""; seq = 0; nonce = 0;
            lock (_gate)
            {
                if (!_ready) { error = "掌外 Link 会话尚未握手"; return null; }
                if (_inFlight) { error = "上一条协议请求尚未结束"; return null; }
                byte s = NextSeqLocked();
                uint n = unchecked(_clientNonce ^ (uint)((_heartbeats + 1) * 0x45D9F3B));
                byte[] wire = JblLinkProtocol.BuildHeartbeat(s, _lastAckSeq, n);
                JblLinkProtocol.Frame f;
                int consumed;
                uint gotNonce;
                if (wire == null || !JblLinkProtocol.TryDecode(wire, out f, out consumed) || consumed != wire.Length
                    || f.Type != JblLinkProtocol.TypeHeartbeat || !JblLinkProtocol.ParseHeartbeat(f, out gotNonce) || gotNonce != n)
                {
                    error = "HEARTBEAT 帧校验失败";
                    _lastError = error;
                    return null;
                }
                seq = s; nonce = n;
                _curSeq = s;
                _curOp = JblLinkProtocol.OpHeartbeat;
                // 保留本次心跳 REQUEST 写入前的起始刻度：HEARTBEAT_ACK 的 RTT 应覆盖整轮 RoleCheck 往返，
                // 而不是只计算本地封装耗时（BeginHeartbeat 紧跟在 WaitFor 成功之后）。
                _inFlight = true;
                _txFrames++;
                return wire;
            }
        }

        public bool CompleteHeartbeat(byte seq, uint nonce, int role, out string error)
        {
            error = "";
            lock (_gate)
            {
                if (!_ready || !_inFlight || seq != _curSeq)
                {
                    error = "心跳响应与请求不匹配";
                    _lastError = error;
                    return false;
                }
                byte[] wire = JblLinkProtocol.BuildHeartbeatAck(_lastAckSeq, seq, nonce, role);
                JblLinkProtocol.Frame f;
                int consumed;
                uint gotNonce;
                int gotRole;
                if (wire == null || !JblLinkProtocol.TryDecode(wire, out f, out consumed) || consumed != wire.Length
                    || f.Type != JblLinkProtocol.TypeHeartbeatAck || f.AckSeq != seq
                    || !JblLinkProtocol.ParseHeartbeatAck(f, out gotNonce, out gotRole)
                    || gotNonce != nonce || gotRole != role)
                {
                    _inFlight = false;
                    _lastError = "HEARTBEAT_ACK 校验失败";
                    error = _lastError;
                    return false;
                }
                int rtt = unchecked((int)(uint)(Environment.TickCount - _opStartTick));
                if (rtt < 0) rtt = 0;
                _lastRttMs = rtt;
                _rxFrames++;
                _heartbeats++;
                _inFlight = false;
                _lastError = "";
                return true;
            }
        }

        public void Close()
        {
            lock (_gate)
            {
                _ready = false;
                _inFlight = false;
                _nextRetry = false;
            }
        }

        private byte NextSeqLocked()
        {
            _seq = (byte)(_seq >= 255 ? 1 : _seq + 1);
            if (_seq == 0) _seq = 1;
            return _seq;
        }
    }
}