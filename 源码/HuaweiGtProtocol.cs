using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    // ---------------------------------------------------------------------
    // 华为星跃鼠标 GT（CD28 / CD28S）协议模型
    // 依据 HUAWEI GoPlay 13.0.5.185 安装包与社区实机验证的 64 字节 HID 帧格式实现：
    //   [reportId][checksumLo][checksumHi][cmd][len][addrLo][addrHi][status][payload 56B]
    // 有线 PID 0x10DA / 0x10DC（reportId 0x04），星闪接收器 PID 0x10DB / 0x10DD（reportId 0x05）。
    // 本文件只包含纯数据模型与编解码，不直接访问硬件，便于离线自检。
    // ---------------------------------------------------------------------

    public sealed class GtRgb
    {
        public byte R;
        public byte G;
        public byte B;

        public GtRgb() { }
        public GtRgb(byte r, byte g, byte b) { R = r; G = g; B = b; }

        public GtRgb Clone() { return new GtRgb(R, G, B); }

        public string Hex
        {
            get { return string.Format("#{0:X2}{1:X2}{2:X2}", R, G, B); }
        }

        public static GtRgb ParseHex(string hex, GtRgb fallback)
        {
            try
            {
                string s = (hex ?? "").Trim().TrimStart('#');
                if (s.Length != 6) return fallback;
                return new GtRgb(Convert.ToByte(s.Substring(0, 2), 16),
                    Convert.ToByte(s.Substring(2, 2), 16), Convert.ToByte(s.Substring(4, 2), 16));
            }
            catch { return fallback; }
        }
    }

    public sealed class GtDpiStage
    {
        public bool Enabled = true;
        public bool XyIndependent = false;
        public int DpiX = 800;
        public int DpiY = 800;
        public GtRgb Color = new GtRgb(229, 61, 36);

        public GtDpiStage Clone()
        {
            GtDpiStage s = new GtDpiStage();
            s.Enabled = Enabled; s.XyIndependent = XyIndependent;
            s.DpiX = DpiX; s.DpiY = DpiY; s.Color = Color != null ? Color.Clone() : new GtRgb();
            return s;
        }
    }

    public static class GtProtocol
    {
        public const int VendorId = 0x12D1;
        public const int FrameSize = 64;
        public const int PayloadSize = 56;
        public const int MaxDpi = 30000;
        public const int MinDpi = 100;
        public const int DpiStep = 50;
        public const int ProfileCount = 5;
        public const int StageCount = 4;

        public const byte CmdBeginConfig = 0x01;
        public const byte CmdEndConfig = 0x02;
        public const byte CmdDeviceInfo = 0x03;
        public const byte CmdReadProfile = 0x05;
        public const byte CmdWriteProfile = 0x06;
        public const byte CmdReadDefaultKeys = 0x07;
        public const byte CmdReadKeys = 0x08;
        public const byte CmdWriteKeys = 0x09;
        public const byte CmdWriteMacros = 0x15;
        public const byte CmdBattery = 0x1A;
        public const byte CmdDonglePing = 0xAA;
        public const byte CmdFirmware = 0xF9;

        public static readonly string[] ProfileNames = new string[] { "默认", "办公", "游戏配置 1", "游戏配置 2", "游戏配置 3" };
        public static readonly int[] PollingValues = new int[] { 125, 250, 500, 1000, 2000, 4000, 8000 };
        public static readonly string[] LodNames = new string[] { "低", "中", "高" };
        public static readonly GtRgb[] StageColors = new GtRgb[]
        {
            new GtRgb(229, 61, 36),   // 红光
            new GtRgb(0, 204, 146),   // 绿光
            new GtRgb(72, 173, 221),  // 蓝光
            new GtRgb(255, 255, 255)  // 白光
        };
        public static readonly string[] StageColorNames = new string[] { "红光", "绿光", "蓝光", "白光" };

        public static bool IsGtPid(int pid)
        {
            return pid == 0x10DA || pid == 0x10DB || pid == 0x10DC || pid == 0x10DD;
        }

        public static bool IsGtPid(ushort pid) { return IsGtPid((int)pid); }

        public static bool IsDonglePid(int pid) { return pid == 0x10DB || pid == 0x10DD; }

        public static bool IsCompetitivePid(int pid) { return pid == 0x10DA || pid == 0x10DB; }

        public static byte ReportIdForPid(int pid) { return (byte)(IsDonglePid(pid) ? 0x05 : 0x04); }

        public static ushort UsagePageForPid(int pid) { return (ushort)(IsDonglePid(pid) ? 0xFFB3 : 0xFFB0); }

        public static string ProductNameForPid(int pid)
        {
            string edition = IsCompetitivePid(pid) ? "华为星跃鼠标 GT（竞技版）" : "华为星跃鼠标 GT（专业版）";
            return edition;
        }

        public static string ShortTransportForPid(int pid)
        {
            return IsDonglePid(pid) ? "星闪" : "有线";
        }

        public static string FullTransportForPid(int pid)
        {
            return IsDonglePid(pid) ? "星闪接收器（NearLink）" : "USB 有线";
        }

        public static int RoundDpi(int dpi)
        {
            int c = Math.Max(MinDpi, Math.Min(MaxDpi, dpi));
            int r = ((c + DpiStep / 2) / DpiStep) * DpiStep;
            return Math.Max(MinDpi, Math.Min(MaxDpi, r));
        }

        public static int DecodeDpiRaw(int raw)
        {
            return (raw + 1) * DpiStep;
        }

        public static int EncodeDpiRaw(int dpi)
        {
            int n = RoundDpi(dpi);
            return (n / DpiStep) - 1;
        }

        public static int PollingHz(int index)
        {
            if (index < 0 || index >= PollingValues.Length) return 0;
            return PollingValues[index];
        }

        public static int PollingIndexFromHz(int hz)
        {
            for (int i = 0; i < PollingValues.Length; i++) if (PollingValues[i] == hz) return i;
            return -1;
        }

        public static int MaxPollingIndex(bool dongle) { return dongle ? 5 : 6; }

        public static ushort Checksum16(byte[] packet)
        {
            if (packet == null || packet.Length < 4) return 0;
            int sum = 0;
            for (int i = 3; i < packet.Length; i++) sum += packet[i];
            return (ushort)(sum & 0xFFFF);
        }

        public static byte[] BuildFrame(byte reportId, byte cmd, byte length, ushort addr, byte[] payload, bool useChecksum)
        {
            byte[] buf = new byte[FrameSize];
            buf[0] = reportId;
            buf[3] = cmd;
            buf[4] = length;
            buf[5] = (byte)(addr & 0xFF);
            buf[6] = (byte)((addr >> 8) & 0xFF);
            buf[7] = 0x00;
            if (payload != null)
            {
                int n = Math.Min(payload.Length, PayloadSize);
                Array.Copy(payload, 0, buf, 8, n);
            }
            if (useChecksum)
            {
                int sum = 0;
                for (int i = 3; i < buf.Length; i++) sum += buf[i];
                buf[1] = (byte)(sum & 0xFF);
                buf[2] = (byte)((sum >> 8) & 0xFF);
            }
            return buf;
        }

        public static string AsciiZ(byte[] bytes, int offset, int count)
        {
            if (bytes == null) return "";
            StringBuilder sb = new StringBuilder();
            int end = Math.Min(bytes.Length, offset + count);
            for (int i = offset; i < end; i++)
            {
                byte b = bytes[i];
                if (b == 0) break;
                if (b >= 0x20 && b <= 0x7E) sb.Append((char)b);
            }
            return sb.ToString().Trim();
        }

        public static bool TryParseEvent(byte[] r, out int battery, out int powerState, out bool hasStateChanged,
            out int activeProfile, out int activeStage, out bool hasProfile, out bool hasStage)
        {
            battery = -1; powerState = -1; hasStateChanged = false;
            activeProfile = -1; activeStage = -1; hasProfile = false; hasStage = false;
            if (r == null || r.Length < 3) return false;
            int id = r[0];
            if (id == 0x02)
            {
                int low = r[1];
                int high = r[2];
                int word = (high << 8) | low;
                if (word == 0) return false;
                if (word >= 0x0700 && word <= 0x0764) { battery = word - 0x0700; return true; }
                if (word >= 0x0D00 && word <= 0x0DFF) { powerState = word - 0x0D00; hasStateChanged = true; return true; }
                if (high == 0x10)
                {
                    int p = low & 0x0F;
                    if (p >= 0 && p < ProfileCount) { activeProfile = p; hasProfile = true; return true; }
                }
                if (high == 0x11)
                {
                    int p = low & 0x0F;
                    int s = (low >> 4) & 0x0F;
                    if (p >= 0 && p < ProfileCount) { activeProfile = p; hasProfile = true; }
                    if (s >= 0 && s < StageCount) { activeStage = s; hasStage = true; }
                    if (hasProfile || hasStage) return true;
                }
                return false;
            }
            if (id == 0x03)
            {
                int val = r[1];
                int tag = r[2];
                if (tag == 0x07 && val <= 100) { battery = val; return true; }
                if (tag == 0x0D) { powerState = val; hasStateChanged = true; return true; }
                if (tag == 0x05 && val >= 0 && val < ProfileCount) { activeProfile = val; hasProfile = true; return true; }
                if (tag == 0x08) { powerState = val; hasStateChanged = true; return true; }
                return false;
            }
            return false;
        }
    }

    public sealed class GtProfile
    {
        public byte[] Raw;
        public int ProfileIndex;
        public GtRgb Led = new GtRgb(0, 180, 255);
        public int PollingIndex = 3;
        public int ActiveDpiStage = 0;
        public int Lod = 1;
        public GtDpiStage[] Stages = new GtDpiStage[GtProtocol.StageCount];
        public int SniperKeyIndex = 5;
        public int SniperDpi = 900;
        private byte[] _original;

        public GtProfile()
        {
            Raw = new byte[GtProtocol.PayloadSize];
            for (int i = 0; i < Stages.Length; i++)
            {
                Stages[i] = new GtDpiStage();
                Stages[i].Color = GtProtocol.StageColors[i].Clone();
                Stages[i].DpiX = 800 << i;
                Stages[i].DpiY = 800 << i;
            }
        }

        public GtProfile Clone()
        {
            GtProfile p = new GtProfile();
            p.Raw = Raw != null ? (byte[])Raw.Clone() : new byte[GtProtocol.PayloadSize];
            p._original = _original != null ? (byte[])_original.Clone() : (byte[])p.Raw.Clone();
            p.ProfileIndex = ProfileIndex;
            p.Led = Led != null ? Led.Clone() : new GtRgb();
            p.PollingIndex = PollingIndex;
            p.ActiveDpiStage = ActiveDpiStage;
            p.Lod = Lod;
            p.Stages = new GtDpiStage[Stages.Length];
            for (int i = 0; i < Stages.Length; i++) p.Stages[i] = Stages[i].Clone();
            p.SniperKeyIndex = SniperKeyIndex;
            p.SniperDpi = SniperDpi;
            return p;
        }

        public static GtProfile Parse(byte[] bytes, int slotHint)
        {
            if (bytes == null || bytes.Length != GtProtocol.PayloadSize)
                throw new InvalidDataException("配置块长度不是 56 字节");
            byte[] b = (byte[])bytes.Clone();
            // 槽位读取时首字节可能为 0，强制使用请求的槽位，避免后续写回覆盖错误槽位。
            if (slotHint >= 0 && slotHint < GtProtocol.ProfileCount) b[0] = (byte)slotHint;
            int idx = b[0];
            if (idx < 0 || idx >= GtProtocol.ProfileCount)
                throw new InvalidDataException("配置槽位超出范围：" + idx);
            int poll = b[11];
            if (poll < 0 || poll > 6) throw new InvalidDataException("回报率字段无效：" + poll);
            int active = b[12];
            if (active < 0 || active >= GtProtocol.StageCount) throw new InvalidDataException("当前 DPI 档位无效：" + active);
            int lod = b[13];
            if (lod < 0 || lod > 2) throw new InvalidDataException("静默高度字段无效：" + lod);

            GtProfile p = new GtProfile();
            p.Raw = b;
            p._original = (byte[])b.Clone();
            p.ProfileIndex = idx;
            p.Led = new GtRgb(b[6], b[7], b[8]);
            p.PollingIndex = poll;
            p.ActiveDpiStage = active;
            p.Lod = lod;
            p.Stages = new GtDpiStage[GtProtocol.StageCount];
            for (int i = 0; i < GtProtocol.StageCount; i++)
            {
                int off = 14 + i * 9;
                GtDpiStage s = new GtDpiStage();
                s.Enabled = b[off] != 0;
                s.XyIndependent = b[off + 1] != 0;
                int rawX = b[off + 2] | (b[off + 3] << 8);
                int rawY = b[off + 4] | (b[off + 5] << 8);
                int x = GtProtocol.RoundDpi(GtProtocol.DecodeDpiRaw(rawX));
                int y = GtProtocol.RoundDpi(GtProtocol.DecodeDpiRaw(rawY));
                s.DpiX = x;
                s.DpiY = s.XyIndependent ? y : x;
                s.Color = new GtRgb(b[off + 6], b[off + 7], b[off + 8]);
                p.Stages[i] = s;
            }
            int rawSniper = b[51] | (b[52] << 8);
            p.SniperDpi = rawSniper == 0 ? 900 : GtProtocol.RoundDpi(GtProtocol.DecodeDpiRaw(rawSniper));
            p.SniperKeyIndex = b[50];
            return p;
        }

        public static bool TryParse(byte[] bytes, int slotHint, out GtProfile profile)
        {
            try { profile = Parse(bytes, slotHint); return true; }
            catch { profile = null; return false; }
        }

        public byte[] ToBytes()
        {
            if (Raw == null || Raw.Length != GtProtocol.PayloadSize)
                throw new InvalidDataException("配置块原始缓冲无效");
            if (ProfileIndex < 0 || ProfileIndex >= GtProtocol.ProfileCount)
                throw new InvalidDataException("配置槽位超出范围");
            if (ActiveDpiStage < 0 || ActiveDpiStage >= GtProtocol.StageCount)
                throw new InvalidDataException("当前 DPI 档位无效");
            if (Lod < 0 || Lod > 2) throw new InvalidDataException("静默高度字段无效");
            if (PollingIndex < 0 || PollingIndex > 6) throw new InvalidDataException("回报率字段无效");
            bool anyEnabled = false;
            for (int i = 0; i < GtProtocol.StageCount; i++)
                if (Stages[i] != null && Stages[i].Enabled) { anyEnabled = true; break; }
            if (!anyEnabled) throw new InvalidDataException("至少需要保留 1 个启用的 DPI 档位");

            byte[] o = (byte[])Raw.Clone();
            o[0] = (byte)ProfileIndex;
            if (Led != null) { o[6] = Led.R; o[7] = Led.G; o[8] = Led.B; }
            o[11] = (byte)PollingIndex;
            o[12] = (byte)ActiveDpiStage;
            o[13] = (byte)Lod;
            for (int i = 0; i < GtProtocol.StageCount; i++)
            {
                GtDpiStage s = Stages[i];
                int off = 14 + i * 9;
                bool indep = s.XyIndependent;
                int nx = GtProtocol.RoundDpi(s.DpiX);
                int ny = GtProtocol.RoundDpi(indep ? s.DpiY : nx);
                int rx = GtProtocol.EncodeDpiRaw(nx);
                int ry = GtProtocol.EncodeDpiRaw(ny);
                o[off] = (byte)(s.Enabled ? 1 : 0);
                o[off + 1] = (byte)(indep ? 1 : 0);
                o[off + 2] = (byte)(rx & 0xFF);
                o[off + 3] = (byte)((rx >> 8) & 0xFF);
                o[off + 4] = (byte)(ry & 0xFF);
                o[off + 5] = (byte)((ry >> 8) & 0xFF);
                GtRgb c = s.Color ?? new GtRgb();
                o[off + 6] = c.R; o[off + 7] = c.G; o[off + 8] = c.B;
            }

            byte[] orig = _original ?? Raw;
            int origRawSniper = orig[51] | (orig[52] << 8);
            int origSniperDpi = origRawSniper == 0 ? 900 : GtProtocol.RoundDpi(GtProtocol.DecodeDpiRaw(origRawSniper));
            if (SniperKeyIndex != orig[50] || GtProtocol.RoundDpi(SniperDpi) != origSniperDpi)
            {
                int enc = GtProtocol.EncodeDpiRaw(SniperDpi);
                o[50] = (byte)SniperKeyIndex;
                o[51] = (byte)(enc & 0xFF);
                o[52] = (byte)((enc >> 8) & 0xFF);
                o[53] = (byte)(enc & 0xFF);
                o[54] = (byte)((enc >> 8) & 0xFF);
            }
            return o;
        }
    }

    // ------------------------------------------------------------------
    // 按键编码（3 字节）
    // ------------------------------------------------------------------

    public sealed class GtKeyCode
    {
        public byte B0;
        public byte B1;
        public byte B2;

        public GtKeyCode(byte b0, byte b1, byte b2) { B0 = b0; B1 = b1; B2 = b2; }

        public static GtKeyCode FromBytes(byte[] raw, int offset)
        {
            return new GtKeyCode(raw[offset], raw[offset + 1], raw[offset + 2]);
        }

        public byte[] Bytes() { return new byte[] { B0, B1, B2 }; }

        public string Hex6 { get { return string.Format("{0:X2}{1:X2}{2:X2}", B0, B1, B2); } }

        public bool IsLeftClick { get { return B0 == 0x10 && B1 == 0x01 && B2 == 0x00; } }

        public bool IsDisabled
        {
            get { return (B0 == 0xA0 && B1 == 0x00 && B2 == 0x00) || (B0 == 0 && B1 == 0 && B2 == 0); }
        }

        public bool EqualsCode(GtKeyCode other)
        {
            return other != null && B0 == other.B0 && B1 == other.B1 && B2 == other.B2;
        }

        public static GtKeyCode Keyboard(byte modifiers, byte hidUsage) { return new GtKeyCode(0x20, modifiers, hidUsage); }
        public static GtKeyCode Macro(int index, int playMode) { return new GtKeyCode(0x70, (byte)index, (byte)playMode); }
        public static GtKeyCode Sniper(int rawDpi) { return new GtKeyCode(0xF0, (byte)(rawDpi & 0xFF), (byte)((rawDpi >> 8) & 0xFF)); }

        public static readonly GtKeyCode LeftClick = new GtKeyCode(0x10, 0x01, 0x00);
        public static readonly GtKeyCode RightClick = new GtKeyCode(0x10, 0x02, 0x00);
        public static readonly GtKeyCode MiddleClick = new GtKeyCode(0x10, 0x04, 0x00);
        public static readonly GtKeyCode Back = new GtKeyCode(0x10, 0x08, 0x00);
        public static readonly GtKeyCode Forward = new GtKeyCode(0x10, 0x10, 0x00);
        public static readonly GtKeyCode DoubleClick = new GtKeyCode(0x14, 0x32, 0x02);
        public static readonly GtKeyCode ScrollUp = new GtKeyCode(0x12, 0x01, 0x00);
        public static readonly GtKeyCode ScrollDown = new GtKeyCode(0x12, 0xFF, 0xFF);
        public static readonly GtKeyCode ScrollLeft = new GtKeyCode(0x11, 0xFF, 0xFF);
        public static readonly GtKeyCode ScrollRight = new GtKeyCode(0x11, 0xFF, 0x01);
        public static readonly GtKeyCode DpiUp = new GtKeyCode(0x13, 0x01, 0x00);
        public static readonly GtKeyCode DpiDown = new GtKeyCode(0x13, 0x02, 0x00);
        public static readonly GtKeyCode DpiCycle = new GtKeyCode(0x13, 0x03, 0x00);
        public static readonly GtKeyCode DpiDefault = new GtKeyCode(0x13, 0x04, 0x00);
        public static readonly GtKeyCode DpiSwitch = new GtKeyCode(0x13, 0x04, 0x01);
        public static readonly GtKeyCode ProfileCycle = new GtKeyCode(0xA0, 0x02, 0x00);
        public static readonly GtKeyCode DoubleKeyMode = new GtKeyCode(0xE0, 0x00, 0x00);
        public static readonly GtKeyCode Disabled = new GtKeyCode(0xA0, 0x00, 0x00);
        public static readonly GtKeyCode MediaPrev = new GtKeyCode(0x30, 0xB6, 0x00);
        public static readonly GtKeyCode MediaNext = new GtKeyCode(0x30, 0xB5, 0x00);
        public static readonly GtKeyCode MediaVolUp = new GtKeyCode(0x30, 0xE9, 0x00);
        public static readonly GtKeyCode MediaVolDown = new GtKeyCode(0x30, 0xEA, 0x00);
        public static readonly GtKeyCode MediaPlayPause = new GtKeyCode(0x30, 0xCD, 0x00);
        public static readonly GtKeyCode MediaStop = new GtKeyCode(0x30, 0xB7, 0x00);
        public static readonly GtKeyCode MediaMute = new GtKeyCode(0x30, 0xE2, 0x00);

        public string DisplayName(IList<GtMacro> macros)
        {
            if (B0 == 0x10 && B1 == 0x01 && B2 == 0x00) return "主键";
            if (B0 == 0x10 && B1 == 0x02 && B2 == 0x00) return "次键";
            if (B0 == 0x10 && B1 == 0x04 && B2 == 0x00) return "中键";
            if (B0 == 0x10 && B1 == 0x08 && B2 == 0x00) return "后退";
            if (B0 == 0x10 && B1 == 0x10 && B2 == 0x00) return "前进";
            if (B0 == 0x14 && B1 == 0x32 && B2 == 0x02) return "双击";
            if (B0 == 0x12 && B1 == 0x01 && B2 == 0x00) return "向上滚动";
            if (B0 == 0x12 && B1 == 0xFF && B2 == 0xFF) return "向下滚动";
            if (B0 == 0x11 && B1 == 0xFF && B2 == 0xFF) return "向左滚动";
            if (B0 == 0x11 && B1 == 0xFF && B2 == 0x01) return "向右滚动";
            if (B0 == 0x13 && B1 == 0x01 && B2 == 0x00) return "DPI +";
            if (B0 == 0x13 && B1 == 0x02 && B2 == 0x00) return "DPI -";
            if (B0 == 0x13 && B1 == 0x03 && B2 == 0x00) return "DPI 循环";
            if (B0 == 0x13 && B1 == 0x04 && B2 == 0x00) return "默认 DPI";
            if (B0 == 0x13 && B1 == 0x04 && B2 == 0x01) return "切换 DPI";
            if (B0 == 0xA0 && B1 == 0x02 && B2 == 0x00) return "配置循环";
            if (B0 == 0xE0 && B1 == 0x00 && B2 == 0x00) return "双键模式";
            if (B0 == 0xA0 && B1 == 0x00 && B2 == 0x00) return "禁用";
            if (B0 == 0x30 && B1 == 0xB6 && B2 == 0x00) return "上一首";
            if (B0 == 0x30 && B1 == 0xB5 && B2 == 0x00) return "下一首";
            if (B0 == 0x30 && B1 == 0xE9 && B2 == 0x00) return "音量 +";
            if (B0 == 0x30 && B1 == 0xEA && B2 == 0x00) return "音量 -";
            if (B0 == 0x30 && B1 == 0xCD && B2 == 0x00) return "播放/暂停";
            if (B0 == 0x30 && B1 == 0xB7 && B2 == 0x00) return "停止播放";
            if (B0 == 0x30 && B1 == 0xE2 && B2 == 0x00) return "静音";
            if (B0 == 0x20)
            {
                string prefix = GtKeyNames.ModifierPrefix(B1);
                if (B2 == 0) return prefix.Length == 0 ? "无按键" : prefix;
                return prefix + GtKeyNames.KeyName(B2);
            }
            if (B0 == 0xF0)
            {
                int raw = B1 | (B2 << 8);
                return "狙击锁定 " + GtProtocol.RoundDpi(GtProtocol.DecodeDpiRaw(raw)) + " DPI";
            }
            if (B0 == 0x70)
            {
                int idx = B1;
                string mode = idx >= 0 && idx < 3 ? GtMacroPlayModeName(B2) : "";
                if (macros != null && idx >= 0 && idx < macros.Count)
                    return "宏：" + macros[idx].Name + (mode.Length > 0 ? "（" + mode + "）" : "");
                return "宏 #" + (idx + 1) + (mode.Length > 0 ? "（" + mode + "）" : "");
            }
            return "0x" + Hex6;
        }

        public static string GtMacroPlayModeName(int mode)
        {
            if (mode == 0) return "执行一次";
            if (mode == 1) return "按住重复";
            if (mode == 2) return "切换开关";
            return "模式 " + mode;
        }
    }

    public static class GtKeyNames
    {
        private static readonly Dictionary<int, string> Names = BuildNames();

        private static Dictionary<int, string> BuildNames()
        {
            Dictionary<int, string> d = new Dictionary<int, string>();
            string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            for (int i = 0; i < letters.Length; i++) d[0x04 + i] = letters.Substring(i, 1);
            string digits = "1234567890";
            for (int i = 0; i < digits.Length; i++) d[0x1E + i] = digits.Substring(i, 1);
            d[0x28] = "Enter"; d[0x29] = "Esc"; d[0x2A] = "Backspace"; d[0x2B] = "Tab"; d[0x2C] = "Space";
            d[0x2D] = "-"; d[0x2E] = "="; d[0x2F] = "["; d[0x30] = "]"; d[0x31] = "\\";
            d[0x33] = ";"; d[0x34] = "'"; d[0x35] = "`"; d[0x36] = ","; d[0x37] = "."; d[0x38] = "/";
            d[0x39] = "CapsLock";
            for (int i = 0; i < 12; i++) d[0x3A + i] = "F" + (i + 1);
            d[0x46] = "PrintScreen"; d[0x47] = "ScrollLock"; d[0x48] = "Pause";
            d[0x49] = "Insert"; d[0x4A] = "Home"; d[0x4B] = "PgUp"; d[0x4C] = "Delete";
            d[0x4D] = "End"; d[0x4E] = "PgDn"; d[0x4F] = "→"; d[0x50] = "←"; d[0x51] = "↓"; d[0x52] = "↑";
            d[0xE0] = "LCtrl"; d[0xE1] = "LShift"; d[0xE2] = "LAlt"; d[0xE3] = "LWin";
            d[0xE4] = "RCtrl"; d[0xE5] = "RShift"; d[0xE6] = "RAlt"; d[0xE7] = "RWin";
            return d;
        }

        public static string KeyName(int usage)
        {
            string n;
            if (Names.TryGetValue(usage & 0xFF, out n)) return n;
            return string.Format("Key(0x{0:X2})", usage & 0xFF);
        }

        public static string ModifierPrefix(int bits)
        {
            StringBuilder sb = new StringBuilder();
            if ((bits & 0x01) != 0) sb.Append("Ctrl+");
            if ((bits & 0x10) != 0) sb.Append("RCtrl+");
            if ((bits & 0x02) != 0) sb.Append("Shift+");
            if ((bits & 0x20) != 0) sb.Append("RShift+");
            if ((bits & 0x04) != 0) sb.Append("Alt+");
            if ((bits & 0x40) != 0) sb.Append("RAlt+");
            if ((bits & 0x08) != 0) sb.Append("Win+");
            if ((bits & 0x80) != 0) sb.Append("RWin+");
            return sb.ToString();
        }
    }

    public sealed class GtKeyPreset
    {
        public string Category;
        public string Title;
        public string Hint;
        public GtKeyCode Code;
        public bool IsSniper;

        public GtKeyPreset(string category, string title, string hint, GtKeyCode code)
        {
            Category = category; Title = title; Hint = hint; Code = code;
        }

        public string DisplayName
        {
            get
            {
                if (IsSniper) return "狙击键锁定";
                if (Code.B0 == 0x20)
                {
                    string p = GtKeyNames.ModifierPrefix(Code.B1);
                    return (p + GtKeyNames.KeyName(Code.B2)) + (Hint.Length > 0 ? "（" + Hint + "）" : "");
                }
                return Title + (Hint.Length > 0 ? "（" + Hint + "）" : "");
            }
        }

        public static List<GtKeyPreset> BuildAll()
        {
            List<GtKeyPreset> l = new List<GtKeyPreset>();
            // 鼠标
            l.Add(new GtKeyPreset("鼠标", "主键", "左键单击", GtKeyCode.LeftClick));
            l.Add(new GtKeyPreset("鼠标", "次键", "右键单击", GtKeyCode.RightClick));
            l.Add(new GtKeyPreset("鼠标", "中键", "滚轮中键", GtKeyCode.MiddleClick));
            l.Add(new GtKeyPreset("鼠标", "前进", "", GtKeyCode.Forward));
            l.Add(new GtKeyPreset("鼠标", "后退", "", GtKeyCode.Back));
            l.Add(new GtKeyPreset("鼠标", "双击", "", GtKeyCode.DoubleClick));
            l.Add(new GtKeyPreset("鼠标", "向上滚动", "", GtKeyCode.ScrollUp));
            l.Add(new GtKeyPreset("鼠标", "向下滚动", "", GtKeyCode.ScrollDown));
            l.Add(new GtKeyPreset("鼠标", "向左滚动", "", GtKeyCode.ScrollLeft));
            l.Add(new GtKeyPreset("鼠标", "向右滚动", "", GtKeyCode.ScrollRight));
            // DPI 与设备
            l.Add(new GtKeyPreset("DPI / 设备", "DPI +", "", GtKeyCode.DpiUp));
            l.Add(new GtKeyPreset("DPI / 设备", "DPI -", "", GtKeyCode.DpiDown));
            l.Add(new GtKeyPreset("DPI / 设备", "DPI 循环", "逐档切换", GtKeyCode.DpiCycle));
            l.Add(new GtKeyPreset("DPI / 设备", "默认 DPI", "", GtKeyCode.DpiDefault));
            l.Add(new GtKeyPreset("DPI / 设备", "切换 DPI", "", GtKeyCode.DpiSwitch));
            GtKeyPreset sniper = new GtKeyPreset("DPI / 设备", "狙击键锁定", "按住临时锁定设定 DPI", GtKeyCode.Sniper(GtProtocol.EncodeDpiRaw(900)));
            sniper.IsSniper = true;
            l.Add(sniper);
            l.Add(new GtKeyPreset("DPI / 设备", "配置循环", "切换板载配置", GtKeyCode.ProfileCycle));
            l.Add(new GtKeyPreset("DPI / 设备", "双键模式", "", GtKeyCode.DoubleKeyMode));
            l.Add(new GtKeyPreset("DPI / 设备", "禁用按键", "屏蔽该键", GtKeyCode.Disabled));
            // 媒体
            l.Add(new GtKeyPreset("媒体", "播放/暂停", "", GtKeyCode.MediaPlayPause));
            l.Add(new GtKeyPreset("媒体", "上一首", "", GtKeyCode.MediaPrev));
            l.Add(new GtKeyPreset("媒体", "下一首", "", GtKeyCode.MediaNext));
            l.Add(new GtKeyPreset("媒体", "音量 +", "", GtKeyCode.MediaVolUp));
            l.Add(new GtKeyPreset("媒体", "音量 -", "", GtKeyCode.MediaVolDown));
            l.Add(new GtKeyPreset("媒体", "静音", "", GtKeyCode.MediaMute));
            l.Add(new GtKeyPreset("媒体", "停止播放", "", GtKeyCode.MediaStop));
            // Windows 常用快捷键
            l.Add(new GtKeyPreset("快捷键", "复制", "Ctrl+C", GtKeyCode.Keyboard(0x01, 0x06)));
            l.Add(new GtKeyPreset("快捷键", "粘贴", "Ctrl+V", GtKeyCode.Keyboard(0x01, 0x19)));
            l.Add(new GtKeyPreset("快捷键", "剪切", "Ctrl+X", GtKeyCode.Keyboard(0x01, 0x1B)));
            l.Add(new GtKeyPreset("快捷键", "撤销", "Ctrl+Z", GtKeyCode.Keyboard(0x01, 0x1D)));
            l.Add(new GtKeyPreset("快捷键", "重做", "Ctrl+Y", GtKeyCode.Keyboard(0x01, 0x1C)));
            l.Add(new GtKeyPreset("快捷键", "全选", "Ctrl+A", GtKeyCode.Keyboard(0x01, 0x04)));
            l.Add(new GtKeyPreset("快捷键", "保存", "Ctrl+S", GtKeyCode.Keyboard(0x01, 0x16)));
            l.Add(new GtKeyPreset("快捷键", "查找", "Ctrl+F", GtKeyCode.Keyboard(0x01, 0x09)));
            l.Add(new GtKeyPreset("快捷键", "切换窗口", "Alt+Tab", GtKeyCode.Keyboard(0x04, 0x2B)));
            l.Add(new GtKeyPreset("快捷键", "关闭窗口", "Alt+F4", GtKeyCode.Keyboard(0x04, 0x3D)));
            l.Add(new GtKeyPreset("快捷键", "显示桌面", "Win+D", GtKeyCode.Keyboard(0x08, 0x07)));
            l.Add(new GtKeyPreset("快捷键", "资源管理器", "Win+E", GtKeyCode.Keyboard(0x08, 0x08)));
            l.Add(new GtKeyPreset("快捷键", "锁定电脑", "Win+L", GtKeyCode.Keyboard(0x08, 0x0F)));
            l.Add(new GtKeyPreset("快捷键", "任务视图", "Win+Tab", GtKeyCode.Keyboard(0x08, 0x2B)));
            l.Add(new GtKeyPreset("快捷键", "任务管理器", "Ctrl+Shift+Esc", GtKeyCode.Keyboard(0x03, 0x29)));
            l.Add(new GtKeyPreset("快捷键", "系统截图", "PrintScreen", GtKeyCode.Keyboard(0x00, 0x46)));
            return l;
        }
    }

    public sealed class GtKeyTable
    {
        public byte[] Raw;
        public byte[] DefaultRaw;
        private int[] _slotMap = new int[5];

        public static readonly GtKeyCode[] DefaultCodes = new GtKeyCode[]
        {
            GtKeyCode.LeftClick, GtKeyCode.RightClick, GtKeyCode.MiddleClick, GtKeyCode.Forward, GtKeyCode.Back
        };

        public static readonly string[] ButtonNames = new string[] { "主键", "次键", "中键", "前进", "后退" };

        public static readonly byte[] StandardFiveButtonBytes = new byte[]
        {
            0x10, 0x01, 0x00,
            0x10, 0x02, 0x00,
            0x10, 0x04, 0x00,
            0x10, 0x10, 0x00,
            0x10, 0x08, 0x00
        };

        public GtKeyTable(byte[] rawBytes, byte[] defaultBytes)
        {
            byte[] def = Trim3(defaultBytes);
            if (!IsValidTable(def)) def = (byte[])StandardFiveButtonBytes.Clone();
            byte[] cur = Trim3(rawBytes);
            if (!IsValidTable(cur))
            {
                cur = (byte[])def.Clone();
            }
            else if (cur.Length < def.Length)
            {
                byte[] padded = new byte[def.Length];
                Array.Copy(cur, 0, padded, 0, cur.Length);
                Array.Copy(def, cur.Length, padded, cur.Length, def.Length - cur.Length);
                cur = padded;
            }
            DefaultRaw = def;
            Raw = cur;
            BuildSlotMap();
        }

        private static byte[] Trim3(byte[] bytes)
        {
            if (bytes == null) return new byte[0];
            int n = (bytes.Length / 3) * 3;
            byte[] r = new byte[n];
            Array.Copy(bytes, 0, r, 0, n);
            return r;
        }

        private static bool IsValidTable(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 15) return false;
            bool hasNonZero = false, hasNonFF = false;
            for (int i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] != 0x00) hasNonZero = true;
                if (bytes[i] != 0xFF) hasNonFF = true;
            }
            return hasNonZero && hasNonFF;
        }

        private void BuildSlotMap()
        {
            int slotCount = Math.Max(5, Math.Min(DefaultRaw.Length / 3, Raw.Length / 3));
            bool[] used = new bool[slotCount];
            for (int i = 0; i < _slotMap.Length; i++) _slotMap[i] = -1;
            for (int b = 0; b < DefaultCodes.Length; b++)
            {
                byte[] target = DefaultCodes[b].Bytes();
                for (int idx = 0; idx < slotCount; idx++)
                {
                    if (used[idx]) continue;
                    int off = idx * 3;
                    if (off + 3 > DefaultRaw.Length) continue;
                    if (DefaultRaw[off] == target[0] && DefaultRaw[off + 1] == target[1] && DefaultRaw[off + 2] == target[2])
                    {
                        _slotMap[b] = idx; used[idx] = true; break;
                    }
                }
            }
            for (int b = 0; b < DefaultCodes.Length; b++)
            {
                if (_slotMap[b] != -1) continue;
                if (b < slotCount && !used[b]) { _slotMap[b] = b; used[b] = true; continue; }
                int free = -1;
                for (int idx = 0; idx < slotCount; idx++) if (!used[idx]) { free = idx; break; }
                _slotMap[b] = free >= 0 ? free : b;
                if (free >= 0) used[free] = true;
            }
        }

        public int HardwareSlot(int button)
        {
            if (button >= 0 && button < _slotMap.Length) return _slotMap[button];
            return button;
        }

        public GtKeyCode Code(int button)
        {
            int slot = HardwareSlot(button);
            int off = slot * 3;
            if (off + 3 > Raw.Length) return DefaultCodes[Math.Max(0, Math.Min(DefaultCodes.Length - 1, button))];
            return GtKeyCode.FromBytes(Raw, off);
        }

        public GtKeyCode DefaultCode(int button)
        {
            int slot = HardwareSlot(button);
            int off = slot * 3;
            if (off + 3 > DefaultRaw.Length) return DefaultCodes[Math.Max(0, Math.Min(DefaultCodes.Length - 1, button))];
            return GtKeyCode.FromBytes(DefaultRaw, off);
        }

        public bool IsCustomized(int button) { return !Code(button).EqualsCode(DefaultCode(button)); }

        public bool CanAssign(int button, GtKeyCode newCode)
        {
            GtKeyCode cur = Code(button);
            if (cur.IsLeftClick && !newCode.IsLeftClick)
            {
                for (int i = 0; i < DefaultCodes.Length; i++)
                {
                    if (i == button) continue;
                    if (Code(i).IsLeftClick) return true;
                }
                return false;
            }
            return true;
        }

        public void Assign(int button, GtKeyCode code)
        {
            if (!CanAssign(button, code))
                throw new InvalidOperationException("为防止鼠标无法点击，至少需要保留一个“主键（左键）”。请先将其他按键设为主键后再修改此按键。");
            int slot = HardwareSlot(button);
            int off = slot * 3;
            if (off + 3 > Raw.Length) throw new InvalidOperationException("按键槽位超出范围");
            Raw[off] = code.B0; Raw[off + 1] = code.B1; Raw[off + 2] = code.B2;
        }

        public void ResetToDefaults()
        {
            for (int b = 0; b < DefaultCodes.Length; b++)
            {
                int slot = HardwareSlot(b);
                int off = slot * 3;
                if (off + 3 > Raw.Length) continue;
                GtKeyCode d = DefaultCode(b);
                Raw[off] = d.B0; Raw[off + 1] = d.B1; Raw[off + 2] = d.B2;
            }
        }

        public void RemapAfterMacroDeletion(int deletedIndex)
        {
            if (deletedIndex < 0) return;
            int slots = Raw.Length / 3;
            for (int slot = 0; slot < slots; slot++)
            {
                int off = slot * 3;
                if (Raw[off] != 0x70) continue;
                int mi = Raw[off + 1];
                if (mi == deletedIndex)
                {
                    byte[] repl;
                    if (off + 3 <= DefaultRaw.Length)
                    {
                        repl = new byte[] { DefaultRaw[off], DefaultRaw[off + 1], DefaultRaw[off + 2] };
                    }
                    else
                    {
                        int logical = -1;
                        for (int b = 0; b < DefaultCodes.Length; b++) if (HardwareSlot(b) == slot) logical = b;
                        GtKeyCode dc = logical >= 0 ? DefaultCodes[logical] : GtKeyCode.Disabled;
                        repl = dc.Bytes();
                    }
                    Raw[off] = repl[0]; Raw[off + 1] = repl[1]; Raw[off + 2] = repl[2];
                }
                else if (mi > deletedIndex)
                {
                    Raw[off + 1] = (byte)(mi - 1);
                }
            }
        }

        public void UpdateMacroPlayMode(int macroIndex, int playMode)
        {
            if (macroIndex < 0) return;
            int slots = Raw.Length / 3;
            for (int slot = 0; slot < slots; slot++)
            {
                int off = slot * 3;
                if (Raw[off] == 0x70 && Raw[off + 1] == macroIndex && Raw[off + 2] != playMode)
                    Raw[off + 2] = (byte)playMode;
            }
        }

        public GtKeyTable Clone()
        {
            GtKeyTable t = new GtKeyTable(Raw, DefaultRaw);
            t.Raw = (byte[])Raw.Clone();
            t.DefaultRaw = (byte[])DefaultRaw.Clone();
            t.BuildSlotMap();
            return t;
        }
    }

    // ------------------------------------------------------------------
    // 板载宏：本地存储模型 + 0x55AA 二进制打包
    // ------------------------------------------------------------------

    public sealed class GtMacroAction
    {
        public int Kind;     // 0x01 鼠标, 0x09 修饰键, 0x0A 键盘键
        public int Code;
        public bool IsDown;
        public int DelayMs;

        public GtMacroAction() { }
        public GtMacroAction(int kind, int code, bool isDown, int delayMs)
        { Kind = kind; Code = code; IsDown = isDown; DelayMs = delayMs; }

        public GtMacroAction Clone() { return new GtMacroAction(Kind, Code, IsDown, DelayMs); }

        public string Label()
        {
            if (Kind == 0x01)
            {
                switch (Code)
                {
                    case 0x01: return "鼠标左键";
                    case 0x02: return "鼠标右键";
                    case 0x04: return "鼠标中键";
                    case 0x08: return "鼠标后退";
                    case 0x10: return "鼠标前进";
                    default: return string.Format("鼠标(0x{0:X2})", Code);
                }
            }
            if (Kind == 0x09) return "修饰键 " + GtKeyNames.ModifierPrefix(Code).TrimEnd('+');
            return "键盘 " + GtKeyNames.KeyName(Code);
        }
    }

    public sealed class GtMacro
    {
        public string Name = "新宏";
        public int PlayMode = 0; // 0 执行一次, 1 按住重复, 2 切换开关
        public List<GtMacroAction> Actions = new List<GtMacroAction>();

        public GtMacro Clone()
        {
            GtMacro m = new GtMacro();
            m.Name = Name; m.PlayMode = PlayMode;
            m.Actions = new List<GtMacroAction>();
            for (int i = 0; i < Actions.Count; i++) m.Actions.Add(Actions[i].Clone());
            return m;
        }

        public string Summary()
        {
            StringBuilder sb = new StringBuilder();
            int n = Math.Min(4, Actions.Count);
            for (int i = 0; i < n; i++)
            {
                if (i > 0) sb.Append(" → ");
                sb.Append(Actions[i].Label());
            }
            if (Actions.Count > n) sb.Append(" …");
            return sb.Length == 0 ? "空宏" : sb.ToString();
        }
    }

    public static class GtMacroBinary
    {
        public const int MaxBlobBytes = 4096;

        public static byte[] Encode(IList<GtMacro> macros)
        {
            int count = macros != null ? macros.Count : 0;
            int header = 16;
            int table = count * 2;
            List<byte> blob = new List<byte>(header + table);
            for (int i = 0; i < header + table; i++) blob.Add(0);
            blob[0] = 0xAA; blob[1] = 0x55;
            blob[4] = (byte)(count & 0xFF); blob[5] = (byte)((count >> 8) & 0xFF);
            for (int i = 0; i < count; i++)
            {
                GtMacro m = macros[i];
                int offset = blob.Count;
                if (offset > 0xFFFF) throw new InvalidDataException("宏数据超出偏移上限");
                int offPos = header + i * 2;
                blob[offPos] = (byte)(offset & 0xFF);
                blob[offPos + 1] = (byte)((offset >> 8) & 0xFF);
                int actionCount = m.Actions != null ? m.Actions.Count : 0;
                blob.Add((byte)(actionCount & 0xFF));
                blob.Add((byte)((actionCount >> 8) & 0xFF));
                blob.Add(0); blob.Add(0);
                for (int a = 0; a < actionCount; a++)
                {
                    GtMacroAction act = m.Actions[a];
                    int d = Math.Max(0, Math.Min(0xFFFF, act.DelayMs));
                    blob.Add((byte)(d & 0xFF));
                    blob.Add((byte)((d >> 8) & 0xFF));
                    blob.Add((byte)((act.Kind & 0x7F) | (act.IsDown ? 0x80 : 0x00)));
                    blob.Add((byte)(act.Code & 0xFF));
                }
            }
            if (blob.Count > MaxBlobBytes)
                throw new InvalidDataException("宏总大小 " + blob.Count + " 字节超过鼠标存储上限（4096 字节）");
            int total = blob.Count;
            blob[2] = (byte)(total & 0xFF); blob[3] = (byte)((total >> 8) & 0xFF);
            return blob.ToArray();
        }
    }

    public sealed class GtMacroTemplate
    {
        public string Title;
        public string Description;
        public Func<List<GtMacroAction>> Build;

        public GtMacroTemplate(string title, string desc, Func<List<GtMacroAction>> build)
        { Title = title; Description = desc; Build = build; }

        public static List<GtMacroTemplate> All()
        {
            List<GtMacroTemplate> l = new List<GtMacroTemplate>();
            l.Add(new GtMacroTemplate("连点左键 ×3", "鼠标左键连续点击 3 次", delegate
            {
                return new List<GtMacroAction>
                {
                    new GtMacroAction(0x01, 0x01, true, 0),
                    new GtMacroAction(0x01, 0x01, false, 45),
                    new GtMacroAction(0x01, 0x01, true, 45),
                    new GtMacroAction(0x01, 0x01, false, 45),
                    new GtMacroAction(0x01, 0x01, true, 45),
                    new GtMacroAction(0x01, 0x01, false, 45)
                };
            }));
            l.Add(new GtMacroTemplate("复制 Ctrl+C", "按下并释放 Ctrl + C", delegate
            {
                return new List<GtMacroAction>
                {
                    new GtMacroAction(0x09, 0x01, true, 0),
                    new GtMacroAction(0x0A, 0x06, true, 10),
                    new GtMacroAction(0x0A, 0x06, false, 10),
                    new GtMacroAction(0x09, 0x01, false, 10)
                };
            }));
            l.Add(new GtMacroTemplate("粘贴 Ctrl+V", "按下并释放 Ctrl + V", delegate
            {
                return new List<GtMacroAction>
                {
                    new GtMacroAction(0x09, 0x01, true, 0),
                    new GtMacroAction(0x0A, 0x19, true, 10),
                    new GtMacroAction(0x0A, 0x19, false, 10),
                    new GtMacroAction(0x09, 0x01, false, 10)
                };
            }));
            l.Add(new GtMacroTemplate("撤销 Ctrl+Z", "按下并释放 Ctrl + Z", delegate
            {
                return new List<GtMacroAction>
                {
                    new GtMacroAction(0x09, 0x01, true, 0),
                    new GtMacroAction(0x0A, 0x1D, true, 10),
                    new GtMacroAction(0x0A, 0x1D, false, 10),
                    new GtMacroAction(0x09, 0x01, false, 10)
                };
            }));
            l.Add(new GtMacroTemplate("全选 Ctrl+A", "按下并释放 Ctrl + A", delegate
            {
                return new List<GtMacroAction>
                {
                    new GtMacroAction(0x09, 0x01, true, 0),
                    new GtMacroAction(0x0A, 0x04, true, 10),
                    new GtMacroAction(0x0A, 0x04, false, 10),
                    new GtMacroAction(0x09, 0x01, false, 10)
                };
            }));
            l.Add(new GtMacroTemplate("保存 Ctrl+S", "按下并释放 Ctrl + S", delegate
            {
                return new List<GtMacroAction>
                {
                    new GtMacroAction(0x09, 0x01, true, 0),
                    new GtMacroAction(0x0A, 0x16, true, 10),
                    new GtMacroAction(0x0A, 0x16, false, 10),
                    new GtMacroAction(0x09, 0x01, false, 10)
                };
            }));
            l.Add(new GtMacroTemplate("回车确认 Enter", "按下并释放 Enter", delegate
            {
                return new List<GtMacroAction>
                {
                    new GtMacroAction(0x0A, 0x28, true, 0),
                    new GtMacroAction(0x0A, 0x28, false, 30)
                };
            }));
            return l;
        }
    }

    public static class GtMacroStore
    {
        public static string StorePath
        {
            get { return Path.Combine(AppPaths.DataDir, "huawei-gt-macros.json"); }
        }

        public static List<GtMacro> Load()
        {
            try
            {
                if (!File.Exists(StorePath)) return new List<GtMacro>();
                string text = File.ReadAllText(StorePath, Encoding.UTF8);
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 4 * 1024 * 1024;
                object root = js.DeserializeObject(text);
                List<GtMacro> list = new List<GtMacro>();
                object[] arr = root as object[];
                if (arr != null)
                {
                    foreach (object item in arr)
                    {
                        Dictionary<string, object> d = item as Dictionary<string, object>;
                        if (d == null) continue;
                        GtMacro m = new GtMacro();
                        m.Name = GetStr(d, "Name", "新宏");
                        m.PlayMode = GetInt(d, "PlayMode", 0);
                        m.Actions = new List<GtMacroAction>();
                        object actsObj;
                        if (d.TryGetValue("Actions", out actsObj))
                        {
                            object[] acts = actsObj as object[];
                            if (acts != null)
                            {
                                foreach (object ao in acts)
                                {
                                    Dictionary<string, object> ad = ao as Dictionary<string, object>;
                                    if (ad == null) continue;
                                    GtMacroAction a = new GtMacroAction();
                                    a.Kind = GetInt(ad, "Kind", 0x0A);
                                    a.Code = GetInt(ad, "Code", 0);
                                    a.IsDown = GetBool(ad, "IsDown", true);
                                    a.DelayMs = GetInt(ad, "DelayMs", 0);
                                    m.Actions.Add(a);
                                }
                            }
                        }
                        list.Add(m);
                    }
                }
                return list;
            }
            catch { return new List<GtMacro>(); }
        }

        public static bool Save(List<GtMacro> macros)
        {
            try
            {
                List<object> arr = new List<object>();
                for (int i = 0; i < macros.Count; i++)
                {
                    GtMacro m = macros[i];
                    Dictionary<string, object> d = new Dictionary<string, object>();
                    d["Name"] = m.Name;
                    d["PlayMode"] = m.PlayMode;
                    List<object> acts = new List<object>();
                    for (int a = 0; a < m.Actions.Count; a++)
                    {
                        GtMacroAction act = m.Actions[a];
                        Dictionary<string, object> ad = new Dictionary<string, object>();
                        ad["Kind"] = act.Kind; ad["Code"] = act.Code; ad["IsDown"] = act.IsDown; ad["DelayMs"] = act.DelayMs;
                        acts.Add(ad);
                    }
                    d["Actions"] = acts.ToArray();
                    arr.Add(d);
                }
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 4 * 1024 * 1024;
                File.WriteAllText(StorePath, js.Serialize(arr.ToArray()), Encoding.UTF8);
                return true;
            }
            catch { return false; }
        }

        private static string GetStr(Dictionary<string, object> d, string k, string def)
        {
            object v; if (d.TryGetValue(k, out v) && v != null) return v.ToString(); return def;
        }
        private static int GetInt(Dictionary<string, object> d, string k, int def)
        {
            object v; if (d.TryGetValue(k, out v) && v != null) { try { return Convert.ToInt32(v); } catch { } } return def;
        }
        private static bool GetBool(Dictionary<string, object> d, string k, bool def)
        {
            object v; if (d.TryGetValue(k, out v) && v != null) { try { return Convert.ToBoolean(v); } catch { } } return def;
        }
    }

    // ------------------------------------------------------------------
    // 完整快照
    // ------------------------------------------------------------------

    public sealed class GtSnapshot
    {
        public int ProductId;
        public int VendorId;
        public string DeviceName = "华为星跃鼠标 GT";
        public string Transport = "";
        public string Firmware = "";
        public int BatteryPercent = -1;
        public bool Charging;
        public bool Awake = true;
        public int ActiveProfileIndex;
        public GtProfile Profile;
        public GtKeyTable KeyTable;
        public byte[] DeviceInfo;
        public int KeyCount = 5;
        public List<GtMacro> Macros = new List<GtMacro>();
        public DateTime ReadAtUtc = DateTime.UtcNow;

        public bool IsDongle { get { return GtProtocol.IsDonglePid(ProductId); } }
        public bool IsCompetitive { get { return GtProtocol.IsCompetitivePid(ProductId); } }
        public string ShortMode { get { return GtProtocol.ShortTransportForPid(ProductId); } }

        public GtSnapshot Clone()
        {
            GtSnapshot s = new GtSnapshot();
            s.ProductId = ProductId; s.VendorId = VendorId; s.DeviceName = DeviceName; s.Transport = Transport;
            s.Firmware = Firmware; s.BatteryPercent = BatteryPercent; s.Charging = Charging; s.Awake = Awake;
            s.ActiveProfileIndex = ActiveProfileIndex;
            s.Profile = Profile != null ? Profile.Clone() : new GtProfile();
            s.KeyTable = KeyTable != null ? KeyTable.Clone() : new GtKeyTable(null, null);
            s.DeviceInfo = DeviceInfo != null ? (byte[])DeviceInfo.Clone() : new byte[27];
            s.KeyCount = KeyCount;
            s.Macros = new List<GtMacro>();
            if (Macros != null) for (int i = 0; i < Macros.Count; i++) s.Macros.Add(Macros[i].Clone());
            s.ReadAtUtc = ReadAtUtc;
            return s;
        }
    }

    /// <summary>GoPlay 设置窗口与真实/演示设备之间的统一会话接口。</summary>
    public interface IHuaweiGtSession : IDisposable
    {
        bool IsDemo { get; }
        string SourceLabel { get; }
        GtSnapshot ReadSnapshot();
        GtProfile ReadProfile(int index);
        GtProfile SwitchProfile(int index);
        void WriteProfile(GtProfile profile);
        void WriteKeys(int profileIndex, byte[] keyBytes);
        void WriteMacrosAndKeys(List<GtMacro> macros, int profileIndex, byte[] keyBytes);
    }
}