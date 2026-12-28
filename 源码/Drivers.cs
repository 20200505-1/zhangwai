using System;
using System.Collections.Generic;
using System.Text;

namespace PeripheralBattery
{
    public enum DeviceKind
    {
        Mouse,
        Keyboard,
        Pen,
        Headset,
        Speaker,
        Gamepad,
        Other
    }

    public sealed class DeviceQueryResult
    {
        public bool Answered;
        public bool HasPercent;
        public int Percent;
        public bool Charging;
        public string Detail = "";
    }

    internal static class DriverUtil
    {
        public static long NowMs()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        public static HidDeviceInfo FindOne(List<HidDeviceInfo> all, ushort vid, ushort pid, Predicate<HidDeviceInfo> predicate)
        {
            HidDeviceInfo fallback = null;
            for (int i = 0; i < all.Count; i++)
            {
                HidDeviceInfo c = all[i];
                if (c.VendorId != vid || c.ProductId != pid) continue;
                if (!predicate(c)) continue;
                if (c.InterfaceNumber == 3) return c;
                if (fallback == null) fallback = c;
            }
            return fallback;
        }

        public static string Hex(byte[] b, int offset, int count)
        {
            if (b == null) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            int end = Math.Min(b.Length, offset + count);
            for (int i = offset; i < end; i++) sb.Append(b[i].ToString("X2")).Append(' ');
            return sb.ToString().Trim();
        }
    }

    /// <summary>
    /// 华为 CD26 SE (12D1:10D1) 的 FF1C:0092 厂商通道（report id 04，64 字节）。
    /// 实测该型号 2.4G 接收器：AA 探测返回 status=00 表示在线（FF 表示无鼠标响应），
    /// 1A 06 电量查询只会收到回显帧（[3]=1A,[7]=00,[8]=00），不携带电量；
    /// 华为官方也说明 CD26 SE 需在蓝牙模式下通过主机系统设置查看电量。
    /// 因此本驱动仍保留 1A 06 / 异步帧解析（兼容可能支持电量上报的固件），
    /// 读不到时给出明确提示，由 Windows 系统蓝牙电量（WindowsBluetoothBattery）兜底。
    /// </summary>
    public sealed class HuaweiCd26Driver
    {
        private const ushort Vid = 0x12D1;
        private const ushort Pid = 0x10D1;
        private const byte ReportId = 0x04;

        private static byte[] Frame(byte command, byte length)
        {
            byte[] f = new byte[64];
            f[0] = ReportId;
            f[3] = command;
            f[4] = length;
            int sum = 0;
            for (int i = 3; i < 64; i++) sum += f[i];
            f[1] = (byte)(sum & 0xFF);
            f[2] = (byte)((sum >> 8) & 0xFF);
            return f;
        }

        private static bool IsReply(byte[] r, byte command)
        {
            return r != null && r.Length >= 8 && r[0] == ReportId && r[3] == command;
        }

        /// <summary>解析异步上报帧，返回 true 表示已识别。</summary>
        private static bool TryParseEvent(byte[] r, out bool awakeEvent, out bool hasAwake, out int battery, out bool charging)
        {
            awakeEvent = false;
            hasAwake = false;
            battery = -1;
            charging = false;
            if (r == null || r.Length < 3) return false;
            if (r[0] == 0x02)
            {
                int low = r[1];
                int high = r[2];
                if (high == 0x07 && low >= 0 && low <= 100)
                {
                    battery = low;
                    return true;
                }
                if (low == 0x0C && (high == 0x00 || high == 0x01 || high == 0xFF))
                {
                    awakeEvent = high != 0;
                    hasAwake = true;
                    return true;
                }
                return false;
            }
            if (r[0] == 0x03)
            {
                int val = r[1];
                int tag = r[2];
                if (tag == 0x07 && val >= 0 && val <= 100)
                {
                    battery = val;
                    return true;
                }
                if (tag == 0x08 && (val == 0x00 || val == 0xFF))
                {
                    awakeEvent = val == 0xFF;
                    hasAwake = true;
                    return true;
                }
                if (tag == 0x0D)
                {
                    // GoPlay 的供电状态值，仅作充电判定参考
                    charging = val == 0x01;
                    return true;
                }
                return false;
            }
            return false;
        }

        private DeviceQueryResult QueryInner(HidConnection conn)
        {
            DeviceQueryResult result = new DeviceQueryResult();
            bool awake = false;
            bool sawAny = false;
            int eventBattery = -1;
            bool eventCharging = false;

            // 1) AA 在线/唤醒探测
            conn.Write(Frame(0xAA, 0), 300);
            long pingEnd = DriverUtil.NowMs() + 320;
            while (DriverUtil.NowMs() < pingEnd)
            {
                int left = (int)(pingEnd - DriverUtil.NowMs());
                if (left <= 0) break;
                byte[] r = conn.Read(left);
                if (r == null) break;
                bool aw; bool hasAw; int bat; bool chg;
                if (TryParseEvent(r, out aw, out hasAw, out bat, out chg))
                {
                    sawAny = true;
                    if (hasAw) awake = aw;
                    if (bat >= 1) { eventBattery = bat; eventCharging = chg; }
                    continue;
                }
                if (IsReply(r, 0xAA))
                {
                    sawAny = true;
                    if (r.Length >= 8 && r[7] == 0x00) awake = true;
                }
            }

            // 2) 直接发 1A 06 读电量（与 GoPlay 鼠标工具一致，不进入配置会话）
            conn.Write(Frame(0x1A, 0x06), 300);
            long end = DriverUtil.NowMs() + 800;
            bool gotReply = false;
            while (DriverUtil.NowMs() < end)
            {
                int left = (int)(end - DriverUtil.NowMs());
                if (left <= 0) break;
                byte[] r = conn.Read(left);
                if (r == null) break;
                bool aw; bool hasAw; int bat; bool chg;
                if (TryParseEvent(r, out aw, out hasAw, out bat, out chg))
                {
                    sawAny = true;
                    if (hasAw) awake = aw;
                    if (bat >= 1) { eventBattery = bat; eventCharging = chg; break; }
                    continue;
                }
                if (IsReply(r, 0x1A))
                {
                    sawAny = true;
                    gotReply = true;
                    if (r.Length >= 10 && r[7] != 0xFE && r[7] != 0xFF && r[8] >= 1 && r[8] <= 100)
                    {
                        result.Answered = true;
                        result.HasPercent = true;
                        result.Percent = r[8];
                        result.Charging = r[9] == 0x01;
                        result.Detail = "2.4G 接收器 · 在线";
                        return result;
                    }
                }
            }

            if (eventBattery >= 1)
            {
                result.Answered = true;
                result.HasPercent = true;
                result.Percent = eventBattery;
                result.Charging = eventCharging;
                result.Detail = "2.4G 接收器 · 在线";
                return result;
            }

            result.Answered = sawAny;
            if (gotReply || sawAny)
            {
                result.Detail = "不提供电量 · 切蓝牙可由 Windows 读取";
            }
            else
            {
                result.Detail = "未收到接收器回复 · 可切蓝牙读取电量";
            }
            return result;
        }

        public DeviceQueryResult Query(HidDeviceInfo coll)
        {
            using (HidConnection conn = new HidConnection(coll.Path))
            {
                if (!conn.IsOpen) return new DeviceQueryResult();
                conn.Flush(10, 100);
                return QueryInner(conn);
            }
        }
    }

    /// <summary>
    /// 前行者 X87 / EWEADN 等 SONiX 2.4G 键盘接收器（0C45:FEFE）的 FF60:0061 厂商通道。
    /// 请求（33 字节，含 report id 0）：[00][20 01 00 ... 校验和 0x21]
    /// 回复：[20 01 00 电量 ...]；如果 20 01 没给出电量，再尝试厂商 GET_DEVICE_INFO（AA 10 18 ...）。
    /// </summary>
    public sealed class EweadnX87Driver
    {
        private const ushort Vid = 0x0C45;
        private const ushort Pid = 0xFEFE;
        private const int PayloadLen = 32;

        private static int PayloadOffset(byte[] r, params byte[] head)
        {
            if (r == null || r.Length < head.Length) return -1;
            bool at0 = true;
            for (int i = 0; i < head.Length; i++) if (r[i] != head[i]) { at0 = false; break; }
            if (at0) return 0;
            if (r[0] == 0x00 && r.Length >= head.Length + 1)
            {
                bool at1 = true;
                for (int i = 0; i < head.Length; i++) if (r[i + 1] != head[i]) { at1 = false; break; }
                if (at1) return 1;
            }
            return -1;
        }

        private static bool ReadLevelOnce(HidConnection conn, out int level, out bool answered)
        {
            level = -1;
            answered = false;
            conn.Flush(8, 80);
            byte[] req = new byte[33];
            req[0] = 0;
            req[1] = 0x20;
            req[2] = 0x01;
            req[32] = 0x21;
            if (!conn.Write(req, 400)) return false;
            long end = DriverUtil.NowMs() + 520;
            while (DriverUtil.NowMs() < end)
            {
                int left = (int)(end - DriverUtil.NowMs());
                if (left <= 0) break;
                byte[] r = conn.Read(left);
                if (r == null) break;
                int off = PayloadOffset(r, 0x20, 0x01, 0x00);
                if (off < 0) continue;
                answered = true;
                if (r.Length > off + 3)
                {
                    level = r[off + 3];
                    return true;
                }
            }
            return false;
        }

        private static bool ReadInfoPacket(HidConnection conn, int addr, bool last, byte[] info)
        {
            conn.Flush(8, 80);
            byte[] req = new byte[33];
            req[0] = 0;
            req[1] = 0xAA;
            req[2] = 0x10;
            req[3] = 24;
            req[4] = (byte)(addr & 0xFF);
            req[5] = (byte)((addr >> 8) & 0xFF);
            req[7] = (byte)(last ? 1 : 0);
            if (!conn.Write(req, 400)) return false;
            long end = DriverUtil.NowMs() + 520;
            while (DriverUtil.NowMs() < end)
            {
                int left = (int)(end - DriverUtil.NowMs());
                if (left <= 0) break;
                byte[] r = conn.Read(left);
                if (r == null) break;
                int off = PayloadOffset(r, 0x55, 0x10, 24, req[4], req[5]);
                if (off < 0 || r.Length < off + 32) continue;
                Array.Copy(r, off + 8, info, addr, 24);
                return true;
            }
            return false;
        }

        private static bool QueryDeviceInfo(HidConnection conn, out int level, out bool charging)
        {
            level = -1;
            charging = false;
            byte[] info = new byte[48];
            if (!ReadInfoPacket(conn, 0, false, info)) return false;
            if (!ReadInfoPacket(conn, 24, true, info)) return false;
            if (info[16] > 3 || info[17] < 1 || info[17] > 100) return false;
            level = info[17];
            charging = info[18] != 0;
            return true;
        }

        public DeviceQueryResult Query(HidDeviceInfo coll)
        {
            DeviceQueryResult result = new DeviceQueryResult();
            using (HidConnection conn = new HidConnection(coll.Path))
            {
                if (!conn.IsOpen) return result;

                bool answered;
                int level;
                // 第一次请求可能在 2.4G 链路刚唤醒时丢失，失败时重试一次。
                bool got = ReadLevelOnce(conn, out level, out answered);
                if (!got && !answered) got = ReadLevelOnce(conn, out level, out answered);
                if (answered) result.Answered = true;

                bool charging = false;
                if ((!got || level <= 0) && !(got && level >= 1 && level <= 100))
                {
                    int infoLevel;
                    if (QueryDeviceInfo(conn, out infoLevel, out charging))
                    {
                        level = infoLevel;
                        got = true;
                        result.Answered = true;
                    }
                }

                if (got && level >= 1 && level <= 100)
                {
                    result.HasPercent = true;
                    result.Percent = level;
                    result.Charging = charging;
                    result.Detail = "2.4G 接收器";
                }
                else if (got && level == 0)
                {
                    result.Detail = "接收器在线，键盘休眠/未在 2.4G 模式";
                }
                else
                {
                    result.Detail = answered ? "接收器未返回电量" : "等待键盘唤醒";
                }
                return result;
            }
        }
    }

    public sealed class CompxQueryResult
    {
        public bool ReceiverPresent;
        public bool IdentityAnswered;
        public string ModelCode = "";
        public string ModelName = "";
        public bool Answered;
        public bool HasPercent;
        public int Percent;
        public bool Charging;
        public string Detail = "";
    }

    /// <summary>
    /// 3554:FA09（Compx 2.4G 无线接收器，BY 方案，常见于迈从 MCHOSE、狼蛛 AULA、红龙等键盘）。
    /// 控制通道 FF02:0002（20 字节报告 0x13）：
    ///   型号查询 13 05 01 ... 校验 0x19 → 回复 13 05 xx [5..10] 为 6 字节型号码
    ///   电量查询 13 4A 01 ... 校验 0x5E → 回复 13 4A xx [5]=电量 [6]=标志（低 4 位满电状态，高 4 位充电状态）
    /// 部分型号还会主动推送 13 0A xx [5]=05 [6]=电量 [7]=标志。
    /// 接收器只在键盘处于 2.4G 模式且已唤醒时才有回复，休眠/关闭时会保持静默。
    /// </summary>
    public sealed class CompxByKeyboardDriver
    {
        public const ushort Vid = 0x3554;
        public const ushort Pid = 0xFA09;
        private const byte ReportId = 0x13;

        private static readonly Dictionary<string, string> MchoseModels = BuildMchoseModels();
        private static readonly Dictionary<string, string> AulaModels = BuildAulaModels();
        private static readonly Dictionary<string, string> OtherModels = BuildOtherModels();

        public static bool HasReceiver(List<HidDeviceInfo> all)
        {
            for (int i = 0; i < all.Count; i++)
            {
                HidDeviceInfo c = all[i];
                if (c.VendorId == Vid && c.ProductId == Pid) return true;
            }
            return false;
        }

        public static HidDeviceInfo FindControl(List<HidDeviceInfo> all)
        {
            return DriverUtil.FindOne(all, Vid, Pid, delegate(HidDeviceInfo c)
            {
                return c.UsagePage == 0xFF02 && c.Usage == 0x0002 && c.InLen == 20 && c.OutLen == 20;
            });
        }

        private static byte[] Frame(byte command, byte packets)
        {
            byte[] f = new byte[20];
            f[0] = ReportId;
            f[1] = command;
            f[2] = packets;
            int sum = 0;
            for (int i = 0; i < 19; i++) sum += f[i];
            f[19] = (byte)(sum & 0xFF);
            return f;
        }

        private static bool IsFrame(byte[] r)
        {
            return r != null && r.Length >= 20 && r[0] == ReportId;
        }

        private static string HexCode(byte[] r, int offset)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < 6; i++) sb.Append(r[offset + i].ToString("X2"));
            return sb.ToString();
        }

        private static string LookupModel(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            string mc, au, other;
            bool hasMc = MchoseModels.TryGetValue(code, out mc);
            bool hasAu = AulaModels.TryGetValue(code, out au);
            if (hasMc && hasAu)
                return mc.Replace(" 键盘", "") + " / " + au.Replace(" 键盘", "") + " 键盘";
            if (hasMc) return mc;
            if (hasAu) return au;
            if (OtherModels.TryGetValue(code, out other)) return other;
            return "";
        }

        private static void Put(Dictionary<string, string> map, string code, string name)
        {
            if (!map.ContainsKey(code)) map[code] = name;
        }

        private static Dictionary<string, string> BuildMchoseModels()
        {
            Dictionary<string, string> m = new Dictionary<string, string>();
            // 迈从 M HUB keyboardPwds 型号表
            Put(m, "03000000021C", "迈从 G87 / 机械师 KG98 键盘");
            Put(m, "030000000077", "迈从 K99 键盘");
            Put(m, "0300000001DF", "迈从 K99 V2 键盘");
            Put(m, "030000000132", "迈从 G98 键盘");
            Put(m, "0300000000D6", "迈从 X75 键盘");
            Put(m, "0A0000000003", "迈从 G98 Pro 键盘");
            Put(m, "0300000001C6", "迈从 X75 V2 键盘");
            Put(m, "030000000115", "迈从 G75 Pro 键盘");
            Put(m, "0A0000000018", "迈从 G98 V2 键盘");
            Put(m, "0A000000002B", "迈从 UT98 键盘");
            Put(m, "0A0000000001", "迈从 Z75 键盘");
            Put(m, "0A0000000009", "迈从 Z75S 键盘");
            Put(m, "0300000001C7", "迈从 KX75 键盘");
            Put(m, "030000000174", "迈从 GX87 键盘");
            Put(m, "0300000001ED", "迈从 GX87 V2 键盘");
            Put(m, "030000000135", "迈从 K87 键盘");
            Put(m, "030000000335", "迈从 G75 V2 键盘");
            Put(m, "0A0000000034", "迈从 G87 V2 键盘");
            return m;
        }

        private static Dictionary<string, string> BuildAulaModels()
        {
            Dictionary<string, string> m = new Dictionary<string, string>();
            // 狼蛛 AULA（BY 方案）常见型号码
            Put(m, "010000000001", "狼蛛 F75 键盘");
            Put(m, "010000000004", "狼蛛 F75 Pro 键盘");
            Put(m, "010000000030", "狼蛛 F87 Pro 键盘");
            Put(m, "010000000031", "狼蛛 F87 键盘");
            Put(m, "010000000033", "狼蛛 F108 Pro 键盘");
            Put(m, "010000000036", "狼蛛 F108 键盘");
            Put(m, "010000000101", "狼蛛 F75 键盘");
            Put(m, "010000000113", "狼蛛 F99 键盘");
            Put(m, "01000000013E", "狼蛛 F99 Pro 键盘");
            Put(m, "010000000158", "狼蛛 F99 Pro 键盘");
            Put(m, "030000000152", "狼蛛 S99 键盘");
            Put(m, "0300000001CD", "狼蛛 F75 键盘");
            Put(m, "0300000001CE", "狼蛛 F75 V3 键盘");
            Put(m, "0300000001CF", "狼蛛 F65 键盘");
            Put(m, "0300000001D0", "狼蛛 F65 V3 键盘");
            Put(m, "0300000001C5", "狼蛛 F108 键盘");
            Put(m, "0300000001C6", "狼蛛 F108 V3 键盘");
            Put(m, "0300000001C8", "狼蛛 F87 键盘");
            Put(m, "0300000001C9", "狼蛛 F87 V3 键盘");
            Put(m, "0300000001E2", "狼蛛 S98 键盘");
            Put(m, "0300000001F4", "狼蛛 F99 V3 键盘");
            Put(m, "03000000020E", "狼蛛 F75 V3 键盘");
            Put(m, "03000000020F", "狼蛛 F75 V3 键盘");
            Put(m, "0300000001ED", "狼蛛 F108 Pro 键盘");
            Put(m, "0300000001D8", "狼蛛 F108 Pro V3 键盘");
            Put(m, "03000000013F", "狼蛛 F99 Pro 键盘");
            Put(m, "03000000009A", "狼蛛 F75 键盘");
            Put(m, "0300000000E7", "狼蛛 F87 键盘");
            Put(m, "0300000000E8", "狼蛛 F87 Pro 键盘");
            Put(m, "03000000010C", "狼蛛 S99 键盘");
            Put(m, "030000000116", "狼蛛 F75 键盘");
            Put(m, "0300000001DA", "狼蛛 F87 键盘");
            Put(m, "030000000400", "狼蛛 F87 Pro 键盘");
            Put(m, "030000000403", "狼蛛 F108 Pro 键盘");
            Put(m, "030000000408", "狼蛛 F75 键盘");
            Put(m, "03000000040C", "狼蛛 F87 键盘");
            Put(m, "03000000040D", "狼蛛 F87 Pro 键盘");
            Put(m, "03000000040E", "狼蛛 S99 键盘");
            Put(m, "03000000040F", "狼蛛 F99 键盘");
            Put(m, "030000000410", "狼蛛 F108 键盘");
            Put(m, "030000000411", "狼蛛 F108 Pro 键盘");
            Put(m, "0300000000DF", "狼蛛 F87 Pro 键盘");
            Put(m, "03000000018F", "狼蛛 F87 键盘");
            Put(m, "030000000194", "狼蛛 F75 键盘");
            Put(m, "030000000195", "狼蛛 F75 键盘");
            Put(m, "03000000018B", "狼蛛 F87 Pro 键盘");
            Put(m, "03000000018C", "狼蛛 S99 键盘");
            Put(m, "030000000137", "狼蛛 F75 键盘");
            Put(m, "030000000505", "狼蛛 F75 键盘");
            Put(m, "030000000506", "狼蛛 F87 键盘");
            Put(m, "030000000507", "狼蛛 F108 键盘");
            Put(m, "030000000508", "狼蛛 F99 键盘");
            Put(m, "03000000015D", "狼蛛 F108 Pro 键盘");
            Put(m, "03000000018D", "狼蛛 F75 Pro 键盘");
            Put(m, "03000000018E", "狼蛛 F87 Pro 键盘");
            Put(m, "0300000000E2", "狼蛛 F75 Pro 键盘");
            Put(m, "030000000115", "狼蛛 F75 键盘");
            Put(m, "0300000001E0", "狼蛛 F87 键盘");
            Put(m, "0300000001E3", "狼蛛 F75 键盘");
            Put(m, "0300000001E4", "狼蛛 F108 键盘");
            Put(m, "0300000001E5", "狼蛛 F108 Pro 键盘");
            Put(m, "0300000001E6", "狼蛛 F99 Pro 键盘");
            Put(m, "0300000001E7", "狼蛛 F99 键盘");
            return m;
        }

        private static Dictionary<string, string> BuildOtherModels()
        {
            Dictionary<string, string> m = new Dictionary<string, string>();
            Put(m, "0300000000BA", "红龙 K673 PRO 键盘");
            Put(m, "030000000332", "惠普 HP GT87 键盘");
            return m;
        }

        private static bool ParseBatteryFlags(byte flags, bool strict, out bool charging)
        {
            int full = flags & 0x0F;
            int charge = (flags >> 4) & 0x0F;
            charging = charge == 1 && full <= 1;
            if (!strict) return true;
            return full <= 1 && charge <= 1;
        }

        private static void ApplyBattery(CompxQueryResult result, byte level, byte flags, bool strictFlags)
        {
            bool ch;
            if (level < 1 || level > 100) return;
            if (!ParseBatteryFlags(flags, strictFlags, out ch)) return;
            result.Answered = true;
            result.HasPercent = true;
            result.Percent = level;
            result.Charging = ch && level < 100;
        }

        /// <summary>读取型号（needIdentify=true 时）和电量。只发送只读查询帧。</summary>
        public CompxQueryResult Query(HidDeviceInfo coll, bool needIdentify)
        {
            CompxQueryResult result = new CompxQueryResult();
            result.ReceiverPresent = true;
            using (HidConnection conn = new HidConnection(coll.Path))
            {
                if (!conn.IsOpen)
                {
                    result.Detail = "接收器被占用或无法打开";
                    return result;
                }
                conn.Flush(15, 100);

                bool strictFlags = false;
                if (needIdentify)
                {
                    byte[] idReq = Frame(0x05, 0x01);
                    long start = DriverUtil.NowMs();
                    long deadline = start + 1150;
                    int sent = 0;
                    while (DriverUtil.NowMs() < deadline)
                    {
                        long elapsed = DriverUtil.NowMs() - start;
                        if (elapsed >= sent * 650L)
                        {
                            conn.Write(idReq, 250);
                            sent++;
                        }
                        byte[] r = conn.Read(180);
                        if (r == null) continue;
                        if (!IsFrame(r)) continue;
                        int cmd = r[1] & 0x7F;
                        if (cmd == 0x0A && r[5] == 0x05)
                        {
                            // 推送的电量通知：先记下，稍后仍会发 4A 查询以确认
                            continue;
                        }
                        if (cmd != 0x05) continue;
                        string code = HexCode(r, 5);
                        if (code == "000000000000") continue; // 回声帧
                        result.IdentityAnswered = true;
                        result.ModelCode = code;
                        result.ModelName = LookupModel(code);
                        strictFlags = result.ModelName.Length > 0;
                        break;
                    }
                }

                // 电量查询：键盘刚唤醒时首帧可能丢失，隔 600ms 重发，最多 3 次
                byte[] batReq = Frame(0x4A, 0x01);
                long bstart = DriverUtil.NowMs();
                long bdeadline = bstart + 1750;
                int bsent = 0;
                bool gotReplyFrame = false;
                while (DriverUtil.NowMs() < bdeadline)
                {
                    long elapsed = DriverUtil.NowMs() - bstart;
                    if (!result.HasPercent && elapsed >= bsent * 600L)
                    {
                        conn.Write(batReq, 250);
                        bsent++;
                    }
                    byte[] r = conn.Read(180);
                    if (r == null) continue;
                    if (!IsFrame(r)) continue;
                    int cmd = r[1] & 0x7F;
                    if (cmd == 0x0A && r[5] == 0x05)
                    {
                        // 13 0A xx xx xx 05 [电量] [标志]
                        gotReplyFrame = true;
                        if (r.Length >= 8) ApplyBattery(result, r[6], r[7], strictFlags);
                        if (result.HasPercent) break;
                        continue;
                    }
                    if (cmd == 0x4A)
                    {
                        byte level = r[5];
                        byte flags = r[6];
                        if (level == 0 && flags == 0) continue; // 回声或全零帧
                        gotReplyFrame = true;
                        if (level == 0)
                        {
                            result.Answered = true; // 键盘休眠，接收器报了 0%
                            continue;
                        }
                        ApplyBattery(result, level, flags, strictFlags);
                        if (result.HasPercent) break;
                    }
                }

                if (result.HasPercent)
                {
                    result.Detail = "在线";
                }
                else if (result.Answered)
                {
                    result.Detail = "键盘休眠中 · 按任意键唤醒后刷新";
                }
                else if (result.IdentityAnswered)
                {
                    result.Detail = gotReplyFrame ? "接收器未返回电量" : "已识别型号 · 电量读取超时";
                }
                else
                {
                    result.Detail = "接收器在线 · 等待键盘唤醒（按任意键）";
                }
                return result;
            }
        }
    }

    public static class DeviceFinder
    {
        public static List<HidDeviceInfo> EnumerateHid()
        {
            return HidEnumerator.Enumerate();
        }

        public static List<HidDeviceInfo> EnumerateHid(bool force)
        {
            return HidEnumerator.Enumerate(force);
        }

        public static void InvalidateHidCache()
        {
            HidEnumerator.InvalidateCache();
        }

        public static HidDeviceInfo FindCompxKeyboard(List<HidDeviceInfo> all)
        {
            return CompxByKeyboardDriver.FindControl(all);
        }

        public static bool HasCompxReceiver(List<HidDeviceInfo> all)
        {
            return CompxByKeyboardDriver.HasReceiver(all);
        }

        public static HidDeviceInfo FindHuaweiMouse(List<HidDeviceInfo> all)
        {
            return DriverUtil.FindOne(all, 0x12D1, 0x10D1, delegate(HidDeviceInfo c)
            {
                return c.UsagePage == 0xFF1C && c.Usage == 0x0092 && c.InLen == 64 && c.OutLen == 64;
            });
        }

        /// <summary>
        /// 判断某蓝牙地址的低功耗 HID（HOGP，UUID 00001812）接口当前是否真实在线。
        /// SetupDi 只枚举 DIGCF_PRESENT 的 HID 接口：设备仅「已配对」但未连接时，其 BTHLEDEVICE 节点仍留在 PnP 树里
        /// （Windows 还缓存着上次电量），但 HID 接口不会出现；只有真正连上时才会枚举到带该地址的 HID over GATT 接口。
        /// </summary>
        public static bool IsBleHidConnected(string addressHex)
        {
            string addr = WindowsBluetoothBattery.NormalizeAddress(addressHex);
            if (addr.Length != 12) return false;
            string needle = addr.ToLowerInvariant();
            List<HidDeviceInfo> all = EnumerateHid();
            for (int i = 0; i < all.Count; i++)
            {
                string path = (all[i].Path ?? "").ToLowerInvariant();
                if (path.IndexOf("00001812-0000-1000-8000-00805f9b34fb", StringComparison.Ordinal) >= 0
                    && path.IndexOf(needle, StringComparison.Ordinal) >= 0)
                    return true;
            }
            return false;
        }

        /// <summary>华为 CD26 SE 的 2.4G 接收器是否在线（VID_12D1/PID_10D1 的 FF1C 厂商通道存在）。</summary>
        public static bool HasHuaweiReceiver(List<HidDeviceInfo> all)
        {
            return FindHuaweiMouse(all) != null;
        }

        public static HidDeviceInfo FindEweadnKeyboard(List<HidDeviceInfo> all)
        {
            return DriverUtil.FindOne(all, 0x0C45, 0xFEFE, delegate(HidDeviceInfo c)
            {
                return c.UsagePage == 0xFF60 && c.Usage == 0x0061 && c.InLen == 33 && c.OutLen == 33;
            });
        }
    }
}
