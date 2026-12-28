using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PeripheralBattery
{
    public sealed class BudsBattery
    {
        public int Left = -1;
        public int Right = -1;
        public int Case = -1;
        public bool LeftCharging;
        public bool RightCharging;
        public bool CaseCharging;

        public bool HasAny
        {
            get { return Left >= 0 || Right >= 0 || Case >= 0; }
        }

        public bool AnyCharging
        {
            get { return LeftCharging || RightCharging || CaseCharging; }
        }

        /// <summary>卡片 / 任务栏电量条使用的代表电量：两只耳机中较低的一只，其次充电盒。</summary>
        public int RepresentativePercent()
        {
            int best = -1;
            if (Left >= 0) best = Left;
            if (Right >= 0 && (best < 0 || Right < best)) best = Right;
            if (best < 0 && Case >= 0) best = Case;
            return best;
        }

        /// <summary>例如：左耳 82% · 右耳 81% · 充电盒 90%</summary>
        public string Detail()
        {
            List<string> parts = new List<string>();
            if (Left >= 0) parts.Add("左耳 " + Left + "%" + (LeftCharging ? "（充电中）" : ""));
            if (Right >= 0) parts.Add("右耳 " + Right + "%" + (RightCharging ? "（充电中）" : ""));
            if (Case >= 0) parts.Add("充电盒 " + Case + "%" + (CaseCharging ? "（充电中）" : ""));
            return string.Join(" · ", parts.ToArray());
        }
    }

    /// <summary>
    /// 华为 FreeBuds 系列（含 FreeBuds Pro 2）的只读电量查询：
    /// 通过蓝牙经典 RFCOMM 连接 SPP 服务 00001101-0000-1000-8000-00805f9b34fb，
    /// 发送 MDN 电量查询帧 [5A 00 09 00 01 08 01 00 02 00 03 00 CRC16-XMODEM]，
    /// 解析回复中的 TLV：type 2 = 左/右/充电盒电量，type 3 = 充电状态。
    /// 协议为只读查询，失败时静默返回 null，不影响其他功能。
    /// </summary>
    public static class HuaweiBudsDriver
    {
        private const int AF_BTH = 32;
        private const int BTHPROTO_RFCOMM = 3;
        private static readonly Guid SppClassId = new Guid("00001101-0000-1000-8000-00805f9b34fb");

        public static bool IsHuaweiBudsName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.ToLowerInvariant();
            return n.Contains("freebuds") || n.Contains("flypods") || n.Contains("freeclip");
        }

        private static long NowMs()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        private static ushort Crc16(byte[] p, int count)
        {
            ushort crc = 0;
            for (int i = 0; i < count; i++)
            {
                crc ^= (ushort)(p[i] << 8);
                for (int bit = 0; bit < 8; bit++)
                {
                    if ((crc & 0x8000) != 0) crc = (ushort)((crc << 1) ^ 0x1021);
                    else crc = (ushort)(crc << 1);
                }
            }
            return crc;
        }

        private static byte[] BuildQuery()
        {
            byte[] q = new byte[] { 0x5a, 0x00, 0x09, 0x00, 0x01, 0x08, 0x01, 0x00, 0x02, 0x00, 0x03, 0x00, 0x00, 0x00 };
            ushort crc = Crc16(q, 12);
            q[12] = (byte)(crc >> 8);
            q[13] = (byte)(crc & 0xFF);
            return q;
        }

        private static bool TryParseFrame(byte[] p, int start, int n, out BudsBattery result)
        {
            result = null;
            if (n < 8) return false;
            if (p[start] != 0x5a || p[start + 3] != 0 || p[start + 4] != 1) return false;
            if (p[start + 5] != 8 && p[start + 5] != 0x27) return false;
            int len = (p[start + 1] << 8) | p[start + 2];
            if (len + 5 != n) return false;
            byte[] frame = new byte[n];
            Array.Copy(p, start, frame, 0, n);
            ushort crc = Crc16(frame, n - 2);
            if (crc != (ushort)((frame[n - 2] << 8) | frame[n - 1])) return false;

            int[] level = new int[] { -1, -1, -1 };
            bool[] charging = new bool[] { false, false, false };
            bool split = false;
            for (int i = 6; i < n - 2; )
            {
                if (n - 2 - i < 2) return false;
                int type = frame[i++];
                int l = frame[i++];
                if (l > n - 2 - i) return false;
                if (type == 2 && l == 3)
                {
                    split = true;
                    for (int j = 0; j < 3; j++)
                        level[j] = (frame[i + j] >= 1 && frame[i + j] <= 100) ? frame[i + j] : -1;
                }
                else if (type == 3 && l == 3)
                {
                    for (int j = 0; j < 3; j++) charging[j] = frame[i + j] == 1;
                }
                i += l;
            }
            if (!split) return false;
            if (level[0] < 0 && level[1] < 0 && level[2] < 0) return false;

            BudsBattery b = new BudsBattery();
            b.Left = level[0]; b.Right = level[1]; b.Case = level[2];
            b.LeftCharging = charging[0]; b.RightCharging = charging[1]; b.CaseCharging = charging[2];
            result = b;
            return true;
        }

        private static bool FindBattery(byte[] p, int total, out BudsBattery result)
        {
            result = null;
            for (int i = 0; i + 8 <= total; i++)
            {
                if (p[i] != 0x5a) continue;
                int size = ((p[i + 1] << 8) | p[i + 2]) + 5;
                if (size < 8 || size > 4096 || size > total - i) continue;
                if (TryParseFrame(p, i, size, out result)) return true;
            }
            return false;
        }

        private sealed class BluetoothEndPoint : EndPoint
        {
            private readonly SocketAddress _address;
            public BluetoothEndPoint(SocketAddress address) { _address = address; }
            public override AddressFamily AddressFamily { get { return (AddressFamily)AF_BTH; } }
            public override SocketAddress Serialize() { return _address; }
            public override EndPoint Create(SocketAddress socketAddress) { return new BluetoothEndPoint(socketAddress); }
        }

        private static SocketAddress BuildBlueToothAddress(ulong address)
        {
            byte[] raw = new byte[30];
            raw[0] = (byte)(AF_BTH & 0xFF);
            raw[1] = (byte)((AF_BTH >> 8) & 0xFF);
            for (int i = 0; i < 8; i++) raw[2 + i] = (byte)((address >> (8 * i)) & 0xFF);
            byte[] g = SppClassId.ToByteArray();
            Array.Copy(g, 0, raw, 10, 16);
            // port = 0，由系统按 serviceClassId 做 SDP 解析
            SocketAddress sa = new SocketAddress((AddressFamily)AF_BTH, 30);
            for (int i = 0; i < 30; i++) sa[i] = raw[i];
            return sa;
        }

        private static bool WaitWritable(Socket s, long deadline)
        {
            while (NowMs() < deadline)
            {
                try
                {
                    if (s.Poll(80 * 1000, SelectMode.SelectWrite)) return true;
                }
                catch { return false; }
            }
            return false;
        }

        private static bool WaitReadable(Socket s, long deadline)
        {
            while (NowMs() < deadline)
            {
                try
                {
                    if (s.Poll(80 * 1000, SelectMode.SelectRead)) return true;
                }
                catch { return false; }
            }
            return false;
        }

        public static BudsBattery Query(ulong address)
        {
            if (address == 0) return null;
            try
            {
                using (Socket s = new Socket((AddressFamily)AF_BTH, SocketType.Stream, (ProtocolType)BTHPROTO_RFCOMM))
                {
                    s.Blocking = false;
                    long deadline = NowMs() + 4500;
                    SocketAddress sa = BuildBlueToothAddress(address);
                    try { s.Connect(new BluetoothEndPoint(sa)); }
                    catch (SocketException ex)
                    {
                        if (ex.SocketErrorCode != SocketError.WouldBlock && ex.SocketErrorCode != SocketError.InProgress) return null;
                    }
                    if (!WaitWritable(s, deadline)) return null;
                    try
                    {
                        int err = (int)s.GetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Error);
                        if (err != 0) return null;
                    }
                    catch { return null; }

                    byte[] q = BuildQuery();
                    int sent = 0;
                    while (sent < q.Length)
                    {
                        if (!WaitWritable(s, deadline)) return null;
                        try
                        {
                            int n = s.Send(q, sent, q.Length - sent, SocketFlags.None);
                            if (n <= 0) return null;
                            sent += n;
                        }
                        catch (SocketException ex)
                        {
                            if (ex.SocketErrorCode == SocketError.WouldBlock) continue;
                            return null;
                        }
                    }

                    byte[] buf = new byte[4096];
                    int total = 0;
                    while (NowMs() < deadline && total < buf.Length)
                    {
                        if (!WaitReadable(s, deadline)) break;
                        int n;
                        try { n = s.Receive(buf, total, buf.Length - total, SocketFlags.None); }
                        catch (SocketException ex)
                        {
                            if (ex.SocketErrorCode == SocketError.WouldBlock) continue;
                            break;
                        }
                        if (n <= 0) break;
                        total += n;
                        BudsBattery b;
                        if (FindBattery(buf, total, out b)) return b;
                    }
                }
            }
            catch
            {
                // 设备不支持 SPP 或连接被拒绝：静默失败。
            }
            return null;
        }
    }
}