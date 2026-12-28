using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace PeripheralBattery
{
    // ─────────────────────────────────────────────────────────────────────────
    // Apple AirPods H2 协议（AAP，Apple Accessory Protocol）深度适配
    // 参考 Gumko/airpods-native-win（MIT，纯 Rust）的 aap.rs / models.rs /
    // l2cap_mitm.rs / ipc.rs 与状态机实现，按 C# 5 语法在本软件内重写：
    //   * 经典蓝牙 L2CAP PSM 0x1001（服务 UUID 74EC2172-0BAD-4D01-8F77-997B2BE0722A）
    //   * 分阶段初始化：Handshake(00 00 04 00 01 00...) → 等 ACK 01 00 04 00
    //     → Features 0x004D（04 00 04 00 4D 00 FF 00...）→ 等 ACK 04 00 04 00 2B 00
    //     → Subscribe 0x000F + OwnsConnection 0x0009/0x06 01
    //   * 通知：0x0004 电池（1% 精度，[部件,?,电量,状态,?]×N）、0x0006 佩戴检测
    //     （主耳/副耳 0=在耳 1=已取出 2/3=在盒内）、0x0008 主耳、0x001D 设备信息、
    //     0x004B 对话感知说话事件
    //   * 控制（0x0009）：0x0D 聆听模式、0x2E 自适应噪声等级、0x28 对话感知、
    //     0x26 个性化音量、0x1B 单耳降噪、0x25 滑动调音量、0x01 麦克风侧、
    //     0x17 连按速度、0x18 按住时长、0x1A 长按循环模式（至少 2 项）、
    //     0x1F 提示音音量（15–100，双字节同值）、0x31 充电盒提示音
    //   * 重命名 0x001A：04 00 04 00 1A 00 01 <len_u16_le> <utf8>
    // Windows 标准蓝牙栈不向普通应用开放 L2CAP 0x1001，实际收发经由可选的
    // 自研直连引擎 zw-airpods-engine（Rust）提供的命名管道 \\.\pipe\zw-airpods-v1（JSON 行协议）转发；
    // 未检测到桥接时 Available=false，所有操作如实失败，不伪造成功。
    // ─────────────────────────────────────────────────────────────────────────

    public sealed class AirPodsCapabilities
    {
        public readonly int ProductId;
        public readonly string EnglishName;
        public readonly string ChineseName;
        public readonly bool HasCase;
        public readonly bool HasCaseSpeaker;
        public readonly bool IsOverEar;
        public readonly bool HasAnc;
        public readonly bool HasTransparency;
        public readonly bool HasAdaptive;
        public readonly bool HasConversationAwareness;
        public readonly bool HasPersonalizedVolume;
        public readonly bool HasSwipeVolume;
        public readonly bool HasHeadGestures;

        public AirPodsCapabilities(int productId, string englishName, string chineseName,
            bool hasCase, bool hasCaseSpeaker, bool isOverEar, bool hasAnc, bool hasTransparency,
            bool hasAdaptive, bool hasConversationAwareness, bool hasPersonalizedVolume,
            bool hasSwipeVolume, bool hasHeadGestures)
        {
            ProductId = productId; EnglishName = englishName; ChineseName = chineseName;
            HasCase = hasCase; HasCaseSpeaker = hasCaseSpeaker; IsOverEar = isOverEar;
            HasAnc = hasAnc; HasTransparency = hasTransparency; HasAdaptive = hasAdaptive;
            HasConversationAwareness = hasConversationAwareness;
            HasPersonalizedVolume = hasPersonalizedVolume;
            HasSwipeVolume = hasSwipeVolume; HasHeadGestures = hasHeadGestures;
        }

        public bool IsKnown { get { return ProductId != 0; } }

        /// <summary>能力摘要（用于页面副标题与能力标签）。</summary>
        public string Summary()
        {
            if (!IsKnown) return "未识别型号 · 基础电量 / 佩戴检测";
            List<string> parts = new List<string>();
            if (HasAnc) parts.Add("主动降噪");
            if (HasTransparency) parts.Add("通透");
            if (HasAdaptive) parts.Add("自适应音频");
            if (HasConversationAwareness) parts.Add("对话感知");
            if (HasPersonalizedVolume) parts.Add("个性化音量");
            if (HasSwipeVolume) parts.Add("滑动调音量");
            if (HasCaseSpeaker) parts.Add("充电盒提示音");
            if (IsOverEar) parts.Add("头戴式");
            return parts.Count == 0 ? "电量 / 佩戴检测" : string.Join(" · ", parts.ToArray());
        }
    }

    /// <summary>AirPods / Beats 产品 ID 与能力矩阵（与 Gumko/airpods-native-win models.rs 对齐）。</summary>
    public static class AirPodsModels
    {
        public const int PidAirPods1 = 0x2002;
        public const int PidAirPods2 = 0x200F;
        public const int PidAirPods3 = 0x2013;
        public const int PidAirPods4 = 0x2019;
        public const int PidAirPods4Anc = 0x201B;
        public const int PidAirPods5 = 0x2036;
        public const int PidAirPods5Wireless = 0x2030;
        public const int PidAirPodsPro1 = 0x200E;
        public const int PidAirPodsPro2Lightning = 0x2014;
        public const int PidAirPodsPro2UsbC = 0x2024;
        public const int PidAirPodsPro3 = 0x2027;
        public const int PidAirPodsMaxLightning = 0x200A;
        public const int PidAirPodsMaxUsbC = 0x201F;

        /// <summary>把 Apple BLE 邻近配对广播里的型号代码（如 0x1420）转成 AAP 产品 ID（0x2014）。</summary>
        public static int FromAppleBleCode(ushort bleCode)
        {
            return (int)((ushort)((bleCode >> 8) | (bleCode << 8)));
        }

        /// <summary>按卡片名称匹配型号（复用 AppleBleProtocol 的型号库与代际匹配），返回 AAP 产品 ID；未知返回 0。</summary>
        public static int MatchPidByName(string deviceName)
        {
            AppleProductSpec spec = null;
            try { spec = AppleBleProtocol.MatchSpecByName(deviceName); } catch { }
            if (spec == null) return 0;
            // spec.Code 是 Apple BLE 邻近配对广播里的型号代码（如 0x1420），与 AAP 产品 ID 高低字节相反
            int ble = spec.Code;
            if (ble == 0x0220) return PidAirPods1;
            if (ble == 0x0F20) return PidAirPods2;
            if (ble == 0x1320) return PidAirPods3;
            if (ble == 0x1920) return PidAirPods4;
            if (ble == 0x1B20) return PidAirPods4Anc;
            if (ble == 0x0E20) return PidAirPodsPro1;
            if (ble == 0x1420)
            {
                string low = (deviceName ?? "").ToLowerInvariant();
                if (low.Contains("usb")) return PidAirPodsPro2UsbC;
                return PidAirPodsPro2Lightning;
            }
            if (ble == 0x2420) return PidAirPodsPro2UsbC;
            if (ble == 0x2720) return PidAirPodsPro3;
            if (ble == 0x3620) return PidAirPods5;
            if (ble == 0x3020) return PidAirPods5Wireless;
            if (ble == 0x0A20)
            {
                string lowMax = (deviceName ?? "").ToLowerInvariant();
                if (lowMax.Contains("usb")) return PidAirPodsMaxUsbC;
                return PidAirPodsMaxLightning;
            }
            if (ble == 0x1F20) return PidAirPodsMaxUsbC;
            // 其余 Apple/Beats 型号未列入 H2 能力矩阵
            return 0;
        }

        public static AirPodsCapabilities Caps(int productId)
        {
            switch (productId)
            {
                case PidAirPods1:
                    return new AirPodsCapabilities(productId, "AirPods (1st gen)", "AirPods（第 1 代）", true, false, false, false, false, false, false, false, false, false);
                case PidAirPods2:
                    return new AirPodsCapabilities(productId, "AirPods (2nd gen)", "AirPods（第 2 代）", true, false, false, false, false, false, false, false, false, false);
                case PidAirPods3:
                    return new AirPodsCapabilities(productId, "AirPods (3rd gen)", "AirPods（第 3 代）", true, false, false, false, false, false, false, false, false, false);
                case PidAirPods4:
                    return new AirPodsCapabilities(productId, "AirPods 4", "AirPods 4", true, false, false, false, false, false, false, false, false, true);
                case PidAirPods4Anc:
                    return new AirPodsCapabilities(productId, "AirPods 4 (ANC)", "AirPods 4（主动降噪）", true, true, false, true, true, true, true, true, false, true);
                case PidAirPods5:
                    return new AirPodsCapabilities(productId, "AirPods 5", "AirPods 5", true, false, false, true, true, true, true, true, false, true);
                case PidAirPods5Wireless:
                    return new AirPodsCapabilities(productId, "AirPods 5 (Wireless Case)", "AirPods 5（无线充电盒）", true, true, false, true, true, true, true, true, true, true);
                case PidAirPodsPro1:
                    return new AirPodsCapabilities(productId, "AirPods Pro", "AirPods Pro（第 1 代）", true, false, false, true, true, false, false, false, false, false);
                case PidAirPodsPro2Lightning:
                    return new AirPodsCapabilities(productId, "AirPods Pro 2 (Lightning)", "AirPods Pro 2（Lightning）", true, true, false, true, true, true, true, true, true, true);
                case PidAirPodsPro2UsbC:
                    return new AirPodsCapabilities(productId, "AirPods Pro 2 (USB-C)", "AirPods Pro 2（USB-C）", true, true, false, true, true, true, true, true, true, true);
                case PidAirPodsPro3:
                    return new AirPodsCapabilities(productId, "AirPods Pro 3", "AirPods Pro 3", true, true, false, true, true, true, true, true, true, true);
                case PidAirPodsMaxLightning:
                    return new AirPodsCapabilities(productId, "AirPods Max (Lightning)", "AirPods Max（Lightning）", false, false, true, true, true, false, false, false, false, false);
                case PidAirPodsMaxUsbC:
                    return new AirPodsCapabilities(productId, "AirPods Max (USB-C)", "AirPods Max（USB-C）", false, false, true, true, true, false, false, false, false, false);
                default:
                    return new AirPodsCapabilities(0, "Unknown Apple Audio", "未识别 Apple 音频型号", true, false, false, false, false, false, false, false, false, false);
            }
        }
    }

    public enum AirPodsAapEventKind
    {
        Unknown = 0,
        HandshakeAck,
        FeaturesAck,
        Battery,
        EarDetection,
        PrimaryPod,
        ListeningMode,
        ListeningModeCycle,
        ClickSpeed,
        HoldDuration,
        ToneVolume,
        CaseSounds,
        AllowOffMode,
        ConversationAwareness,
        ConversationAwarenessSpeech,
        PersonalizedVolume,
        AdaptiveNoiseLevel,
        OneBudAnc,
        SwipeVolume,
        MicMode,
        DeviceNameChanged,
        Metadata
    }

    public enum AirPodsEarState
    {
        Unknown = 0,
        InEar = 1,
        OutOfEar = 2,
        InCase = 3
    }

    public sealed class AirPodsAapBatteryItem
    {
        public int Component; // 1=单耳, 2=右, 4=左, 8=充电盒
        public int Level;
        public int Status; // 1=充电中, 2=放电中, 4=已断开/不可用
    }

    public sealed class AirPodsAapEvent
    {
        public AirPodsAapEventKind Kind;
        public int Opcode;
        public List<AirPodsAapBatteryItem> Battery;
        public int PrimaryEarByte;
        public int SecondaryEarByte;
        public bool PrimaryIsLeft;
        public int Value;
        public bool BoolValue;
        public string Text = "";
        public List<string> Strings;
        public byte[] Raw;
    }

    public static class AirPodsAapProtocol
    {
        public const int ModeUnknown = 0;
        public const int ModeOff = 1;
        public const int ModeAnc = 2;
        public const int ModeTransparency = 3;
        public const int ModeAdaptive = 4;

        public const int CycleOff = 0x01;
        public const int CycleAnc = 0x02;
        public const int CycleTransparency = 0x04;
        public const int CycleAdaptive = 0x08;
        public const int CycleAllMask = 0x0F;

        public const int MicAuto = 0;
        public const int MicAlwaysRight = 1;
        public const int MicAlwaysLeft = 2;

        public const int ClickDefault = 0;
        public const int ClickSlower = 1;
        public const int ClickSlowest = 2;

        public const int HoldDefault = 0;
        public const int HoldShorter = 1;
        public const int HoldShortest = 2;

        public const int PsmAap = 0x1001;
        public const int OpcodeBattery = 0x0004;
        public const int OpcodeEarDetection = 0x0006;
        public const int OpcodePrimaryPod = 0x0008;
        public const int OpcodeControlCommand = 0x0009;
        public const int OpcodeNotifications = 0x000F;
        public const int OpcodeRename = 0x001A;
        public const int OpcodeMetadata = 0x001D;
        public const int OpcodeFeaturesAck = 0x002B;
        public const int OpcodeConversationEvent = 0x004B;
        public const int OpcodeSetFeatures = 0x004D;

        public const int CtrlMicMode = 0x01;
        public const int CtrlOwnsConnection = 0x06;
        public const int CtrlListeningMode = 0x0D;
        public const int CtrlClickSpeed = 0x17;
        public const int CtrlHoldDuration = 0x18;
        public const int CtrlListeningModeCycle = 0x1A;
        public const int CtrlOneBudAnc = 0x1B;
        public const int CtrlToneVolume = 0x1F;
        public const int CtrlSwipeVolume = 0x25;
        public const int CtrlPersonalizedVolume = 0x26;
        public const int CtrlConversationAwareness = 0x28;
        public const int CtrlAdaptiveNoiseLevel = 0x2E;
        public const int CtrlCaseSounds = 0x31;
        public const int CtrlAllowOffMode = 0x34;

        public static bool IsValidMode(int mode) { return mode >= ModeOff && mode <= ModeAdaptive; }
        public static bool IsAdaptiveMode(int mode) { return mode == ModeAdaptive; }

        public static string ModeName(int mode)
        {
            switch (mode)
            {
                case ModeOff: return "关闭";
                case ModeAnc: return "主动降噪";
                case ModeTransparency: return "通透模式";
                case ModeAdaptive: return "自适应";
                default: return "未读取";
            }
        }

        public static string ModeShort(int mode)
        {
            switch (mode)
            {
                case ModeOff: return "关闭";
                case ModeAnc: return "降噪";
                case ModeTransparency: return "通透";
                case ModeAdaptive: return "自适应";
                default: return "未知";
            }
        }

        public static string EarName(int raw)
        {
            int s = EarToState(raw);
            return EarStateName(s);
        }

        public static int EarToState(int raw)
        {
            if (raw == 0x00) return (int)AirPodsEarState.InEar;
            if (raw == 0x01) return (int)AirPodsEarState.OutOfEar;
            if (raw == 0x02 || raw == 0x03) return (int)AirPodsEarState.InCase;
            return (int)AirPodsEarState.Unknown;
        }

        public static string EarStateName(int state)
        {
            switch (state)
            {
                case (int)AirPodsEarState.InEar: return "在耳";
                case (int)AirPodsEarState.OutOfEar: return "已取出";
                case (int)AirPodsEarState.InCase: return "在盒内";
                default: return "未知";
            }
        }

        public static string ChargeStatusName(int status)
        {
            switch (status)
            {
                case 1: return "充电中";
                case 2: return "放电中";
                case 4: return "不可用";
                default: return "未知";
            }
        }

        public static string MicName(int mode)
        {
            switch (mode)
            {
                case MicAuto: return "自动";
                case MicAlwaysRight: return "固定右耳";
                case MicAlwaysLeft: return "固定左耳";
                default: return "未读取";
            }
        }

        public static string ClickSpeedName(int v)
        {
            switch (v) { case ClickDefault: return "默认"; case ClickSlower: return "较慢"; case ClickSlowest: return "最慢"; default: return "未读取"; }
        }

        public static string HoldDurationName(int v)
        {
            switch (v) { case HoldDefault: return "默认"; case HoldShorter: return "较短"; case HoldShortest: return "最短"; default: return "未读取"; }
        }

        public static string CycleModeName(int bit)
        {
            switch (bit)
            {
                case CycleOff: return "关闭";
                case CycleAnc: return "降噪";
                case CycleTransparency: return "通透";
                case CycleAdaptive: return "自适应";
                default: return "未知";
            }
        }

        public static string CycleMaskText(int mask)
        {
            if (mask < 0) return "未读取";
            List<string> names = new List<string>();
            if ((mask & CycleOff) != 0) names.Add("关闭");
            if ((mask & CycleAnc) != 0) names.Add("降噪");
            if ((mask & CycleTransparency) != 0) names.Add("通透");
            if ((mask & CycleAdaptive) != 0) names.Add("自适应");
            return names.Count == 0 ? "未启用" : string.Join(" / ", names.ToArray());
        }

        public static int PopCount4(int mask)
        {
            int c = 0;
            int m = mask & CycleAllMask;
            while (m != 0) { c += (m & 1); m >>= 1; }
            return c;
        }

        // ───────────── 出站帧编码 ─────────────

        /// <summary>L2CAP 0x1001 建立后的 AAP 握手帧（分阶段初始化第 1 步）。</summary>
        public static byte[] BuildHandshake()
        {
            return new byte[] { 0x00, 0x00, 0x04, 0x00, 0x01, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
        }

        /// <summary>解锁 H2 扩展能力（自适应音频、对话感知、个性化音量等）：opcode 0x004D。</summary>
        public static byte[] BuildEnableFeatures()
        {
            return new byte[] { 0x04, 0x00, 0x04, 0x00, 0x4D, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
        }

        /// <summary>订阅电池 / 佩戴 / 控制状态通知：opcode 0x000F，掩码 FF FF FF FF。</summary>
        public static byte[] BuildSubscribeNotifications()
        {
            return new byte[] { 0x04, 0x00, 0x04, 0x00, 0x0F, 0x00, 0xFF, 0xFF, 0xFF, 0xFF };
        }

        /// <summary>声明本端接管连接（OwnsConnection）：控制命令 0x06，参数 01。</summary>
        public static byte[] BuildClaimConnection()
        {
            return BuildControlCommand(CtrlOwnsConnection, 0x01, 0x00, 0x00, 0x00);
        }

        /// <summary>通用 11 字节控制命令：04 00 04 00 09 00 &lt;id&gt; &lt;d1&gt; &lt;d2&gt; &lt;d3&gt; &lt;d4&gt;。</summary>
        public static byte[] BuildControlCommand(int id, int d1, int d2, int d3, int d4)
        {
            return new byte[] { 0x04, 0x00, 0x04, 0x00, 0x09, 0x00, (byte)id, (byte)d1, (byte)d2, (byte)d3, (byte)d4 };
        }

        /// <summary>设置聆听模式：0x0D 1=关闭 2=降噪 3=通透 4=自适应。</summary>
        public static byte[] BuildSetListeningMode(int mode)
        {
            if (!IsValidMode(mode)) return null;
            return BuildControlCommand(CtrlListeningMode, mode, 0, 0, 0);
        }

        public static byte[] BuildSetConversationAwareness(bool on)
        {
            return BuildControlCommand(CtrlConversationAwareness, on ? 0x01 : 0x02, 0, 0, 0);
        }

        public static byte[] BuildSetPersonalizedVolume(bool on)
        {
            return BuildControlCommand(CtrlPersonalizedVolume, on ? 0x01 : 0x02, 0, 0, 0);
        }

        public static byte[] BuildSetAdaptiveNoiseLevel(int level)
        {
            int v = level < 0 ? 0 : (level > 100 ? 100 : level);
            return BuildControlCommand(CtrlAdaptiveNoiseLevel, v, 0, 0, 0);
        }

        public static byte[] BuildSetOneBudAnc(bool on)
        {
            return BuildControlCommand(CtrlOneBudAnc, on ? 0x01 : 0x02, 0, 0, 0);
        }

        public static byte[] BuildSetSwipeVolume(bool on)
        {
            return BuildControlCommand(CtrlSwipeVolume, on ? 0x01 : 0x02, 0, 0, 0);
        }

        public static byte[] BuildSetCaseSounds(bool on)
        {
            return BuildControlCommand(CtrlCaseSounds, on ? 0x01 : 0x02, 0, 0, 0);
        }

        /// <summary>允许/禁止在聆听模式中关闭降噪（0x34）：0x01=允许关闭，0x02=禁止关闭。较新固件需先允许才能切到「关闭」。</summary>
        public static byte[] BuildSetAllowOffMode(bool on)
        {
            return BuildControlCommand(CtrlAllowOffMode, on ? 0x01 : 0x02, 0, 0, 0);
        }

        public static byte[] BuildSetMicMode(int mode)
        {
            if (mode < MicAuto || mode > MicAlwaysLeft) return null;
            return BuildControlCommand(CtrlMicMode, mode, 0, 0, 0);
        }

        public static byte[] BuildSetClickSpeed(int speed)
        {
            if (speed < ClickDefault || speed > ClickSlowest) return null;
            return BuildControlCommand(CtrlClickSpeed, speed, 0, 0, 0);
        }

        public static byte[] BuildSetHoldDuration(int duration)
        {
            if (duration < HoldDefault || duration > HoldShortest) return null;
            return BuildControlCommand(CtrlHoldDuration, duration, 0, 0, 0);
        }

        /// <summary>配置长按耳机柄循环的聆听模式；H2 要求至少保留 2 项。</summary>
        public static byte[] BuildSetListeningModeCycle(int mask)
        {
            int clean = mask & CycleAllMask;
            if (PopCount4(clean) < 2) return null;
            return BuildControlCommand(CtrlListeningModeCycle, clean, 0, 0, 0);
        }

        /// <summary>设置提示音音量（15–100%，d1/d2 写入同一值，匹配实机 09 00 1F &lt;pct&gt; &lt;pct&gt;）。</summary>
        public static byte[] BuildSetToneVolume(int percent)
        {
            int v = percent < 15 ? 15 : (percent > 100 ? 100 : percent);
            return BuildControlCommand(CtrlToneVolume, v, v, 0, 0);
        }

        /// <summary>重命名耳机（写入耳机闪存）：04 00 04 00 1A 00 01 &lt;len_u16_le&gt; &lt;utf8&gt;。</summary>
        public static byte[] BuildRenameDevice(string name)
        {
            string trimmed = (name ?? "").Trim();
            if (trimmed.Length == 0) return null;
            byte[] utf8 = Encoding.UTF8.GetBytes(trimmed);
            if (utf8.Length > 60) return null;
            for (int i = 0; i < trimmed.Length; i++)
                if (char.IsControl(trimmed[i])) return null;
            byte[] frame = new byte[9 + utf8.Length];
            frame[0] = 0x04; frame[1] = 0x00; frame[2] = 0x04; frame[3] = 0x00;
            frame[4] = 0x1A; frame[5] = 0x00; frame[6] = 0x01;
            frame[7] = (byte)(utf8.Length & 0xFF);
            frame[8] = (byte)((utf8.Length >> 8) & 0xFF);
            Buffer.BlockCopy(utf8, 0, frame, 9, utf8.Length);
            return frame;
        }

        // ───────────── 入站帧解析 ─────────────

        private static bool IsPrintableName(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++) if (char.IsControl(s[i])) return false;
            return true;
        }

        /// <summary>解析单帧 AAP 数据，输出结构化事件（电池 / 佩戴 / 主耳 / 控制回报 / 设备信息 / 握手ACK 等）。</summary>
        public static bool TryDecode(byte[] raw, out AirPodsAapEvent ev)
        {
            ev = null;
            if (raw == null || raw.Length < 4) return false;
            if (raw[0] == 0x01 && raw[1] == 0x00 && raw[2] == 0x04 && raw[3] == 0x00)
            {
                AirPodsAapEvent ack = new AirPodsAapEvent();
                ack.Kind = AirPodsAapEventKind.HandshakeAck;
                ack.Opcode = 0x0001; ack.Raw = raw;
                ev = ack;
                return true;
            }
            if (raw.Length < 6) return false;
            if (raw[0] != 0x04 || raw[1] != 0x00 || raw[2] != 0x04 || raw[3] != 0x00) return false;
            int opcode = raw[4] | (raw[5] << 8);
            AirPodsAapEvent e = new AirPodsAapEvent();
            e.Opcode = opcode;
            e.Raw = raw;
            switch (opcode)
            {
                case OpcodeBattery:
                {
                    if (raw.Length < 7) return false;
                    int count = raw[6];
                    if (count <= 0 || raw.Length < 7 + count * 5) return false;
                    List<AirPodsAapBatteryItem> list = new List<AirPodsAapBatteryItem>();
                    for (int i = 0; i < count; i++)
                    {
                        int off = 7 + i * 5;
                        AirPodsAapBatteryItem it = new AirPodsAapBatteryItem();
                        it.Component = raw[off];
                        it.Level = raw[off + 2];
                        it.Status = raw[off + 3];
                        list.Add(it);
                    }
                    e.Kind = AirPodsAapEventKind.Battery;
                    e.Battery = list;
                    ev = e;
                    return true;
                }
                case OpcodeEarDetection:
                {
                    if (raw.Length < 8) return false;
                    e.Kind = AirPodsAapEventKind.EarDetection;
                    e.PrimaryEarByte = raw[6];
                    e.SecondaryEarByte = raw[7];
                    ev = e;
                    return true;
                }
                case OpcodePrimaryPod:
                {
                    if (raw.Length < 7) return false;
                    if (raw[6] != 0x01 && raw[6] != 0x02) return false;
                    e.Kind = AirPodsAapEventKind.PrimaryPod;
                    e.PrimaryIsLeft = raw[6] == 0x01;
                    ev = e;
                    return true;
                }
                case OpcodeControlCommand:
                {
                    if (raw.Length < 8) return false;
                    int id = raw[6];
                    int val = raw[7];
                    switch (id)
                    {
                        case CtrlListeningMode:
                            if (!IsValidMode(val)) return false;
                            e.Kind = AirPodsAapEventKind.ListeningMode; e.Value = val; break;
                        case CtrlClickSpeed:
                            if (val < ClickDefault || val > ClickSlowest) return false;
                            e.Kind = AirPodsAapEventKind.ClickSpeed; e.Value = val; break;
                        case CtrlHoldDuration:
                            if (val < HoldDefault || val > HoldShortest) return false;
                            e.Kind = AirPodsAapEventKind.HoldDuration; e.Value = val; break;
                        case CtrlListeningModeCycle:
                            e.Kind = AirPodsAapEventKind.ListeningModeCycle; e.Value = val & CycleAllMask; break;
                        case CtrlToneVolume:
                            e.Kind = AirPodsAapEventKind.ToneVolume; e.Value = val > 100 ? 100 : val; break;
                        case CtrlCaseSounds:
                            e.Kind = AirPodsAapEventKind.CaseSounds; e.BoolValue = val == 0x01; break;
                        case CtrlAllowOffMode:
                            e.Kind = AirPodsAapEventKind.AllowOffMode; e.BoolValue = val == 0x01; break;
                        case CtrlConversationAwareness:
                            e.Kind = AirPodsAapEventKind.ConversationAwareness; e.BoolValue = val == 0x01; break;
                        case CtrlPersonalizedVolume:
                            e.Kind = AirPodsAapEventKind.PersonalizedVolume; e.BoolValue = val == 0x01; break;
                        case CtrlAdaptiveNoiseLevel:
                            e.Kind = AirPodsAapEventKind.AdaptiveNoiseLevel; e.Value = val > 100 ? 100 : val; break;
                        case CtrlOneBudAnc:
                            e.Kind = AirPodsAapEventKind.OneBudAnc; e.BoolValue = val == 0x01; break;
                        case CtrlSwipeVolume:
                            e.Kind = AirPodsAapEventKind.SwipeVolume; e.BoolValue = val == 0x01; break;
                        case CtrlMicMode:
                            if (val < MicAuto || val > MicAlwaysLeft) return false;
                            e.Kind = AirPodsAapEventKind.MicMode; e.Value = val; break;
                        default:
                            e.Kind = AirPodsAapEventKind.Unknown; break;
                    }
                    ev = e;
                    return true;
                }
                case OpcodeConversationEvent:
                {
                    if (raw.Length < 10) return false;
                    int st = raw[9];
                    e.Kind = AirPodsAapEventKind.ConversationAwarenessSpeech;
                    e.BoolValue = (st == 0x01 || st == 0x02);
                    e.Value = st;
                    ev = e;
                    return true;
                }
                case OpcodeRename:
                {
                    if (raw.Length < 9 || raw[6] != 0x01) return false;
                    int len = raw[7] | (raw[8] << 8);
                    if (len <= 0 || raw.Length < 9 + len) return false;
                    byte[] nb = new byte[len];
                    Buffer.BlockCopy(raw, 9, nb, 0, len);
                    string name;
                    try
                    {
                        UTF8Encoding strict = new UTF8Encoding(false, true);
                        name = strict.GetString(nb).Trim();
                    }
                    catch { return false; }
                    if (name.Length == 0 || !IsPrintableName(name)) return false;
                    e.Kind = AirPodsAapEventKind.DeviceNameChanged;
                    e.Text = name;
                    ev = e;
                    return true;
                }
                case OpcodeMetadata:
                {
                    List<string> strings = new List<string>();
                    int start = 6;
                    UTF8Encoding strict = new UTF8Encoding(false, true);
                    for (int i = 6; i <= raw.Length; i++)
                    {
                        if (i == raw.Length || raw[i] == 0x00)
                        {
                            int len = i - start;
                            if (len > 0)
                            {
                                try
                                {
                                    string s = strict.GetString(raw, start, len).Trim();
                                    if (s.Length >= 2 && IsPrintableName(s)) strings.Add(s);
                                }
                                catch { }
                            }
                            start = i + 1;
                        }
                    }
                    e.Kind = AirPodsAapEventKind.Metadata;
                    e.Strings = strings;
                    ev = e;
                    return true;
                }
                case OpcodeFeaturesAck:
                    e.Kind = AirPodsAapEventKind.FeaturesAck;
                    ev = e;
                    return true;
                case OpcodeNotifications:
                    e.Kind = AirPodsAapEventKind.Unknown;
                    ev = e;
                    return true;
                default:
                    e.Kind = AirPodsAapEventKind.Unknown;
                    ev = e;
                    return true;
            }
        }

        // ───────────── 兼容旧接口（自检 / 历史调用） ─────────────

        public static bool TryParseListeningMode(byte[] raw, out int mode)
        {
            mode = ModeUnknown;
            AirPodsAapEvent ev;
            if (!TryDecode(raw, out ev)) return false;
            if (ev.Kind != AirPodsAapEventKind.ListeningMode) return false;
            mode = ev.Value;
            return true;
        }

        public static bool TryParseBattery(byte[] raw, out int left, out int right, out int casePct)
        {
            left = -1; right = -1; casePct = -1;
            AirPodsAapEvent ev;
            if (!TryDecode(raw, out ev) || ev.Kind != AirPodsAapEventKind.Battery || ev.Battery == null) return false;
            bool any = false;
            for (int i = 0; i < ev.Battery.Count; i++)
            {
                AirPodsAapBatteryItem it = ev.Battery[i];
                if (it.Level < 0 || it.Level > 100) continue;
                if (it.Component == 0x04) { left = it.Level; any = true; }
                else if (it.Component == 0x02) { right = it.Level; any = true; }
                else if (it.Component == 0x08) { casePct = it.Level; any = true; }
            }
            return any;
        }

        public static string Hex(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "";
            StringBuilder sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("X2"));
            return sb.ToString();
        }

        public static byte[] ParseHex(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return null;
            StringBuilder clean = new StringBuilder(hex.Length);
            for (int i = 0; i < hex.Length; i++)
            {
                char c = hex[i];
                if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')) clean.Append(c);
            }
            if (clean.Length < 2 || (clean.Length % 2) != 0) return null;
            byte[] r = new byte[clean.Length / 2];
            for (int i = 0; i < r.Length; i++)
            {
                try { r[i] = Convert.ToByte(clean.ToString(i * 2, 2), 16); }
                catch { return null; }
            }
            return r;
        }
    }

    /// <summary>H2 会话快照：电量（1%）、佩戴、聆听模式与全部 H2 可调项。</summary>
    public sealed class AirPodsH2State
    {
        public int ProductId;
        public AirPodsCapabilities Caps = AirPodsModels.Caps(0);

        public int LeftBattery = -1, RightBattery = -1, CaseBattery = -1;
        public int LeftStatus, RightStatus, CaseStatus; // 0 未知 / 1 充电 / 2 放电 / 4 不可用
        public bool LeftLive, RightLive, CaseLive;
        public int LeftEar, RightEar; // AirPodsEarState
        public bool PrimaryIsLeft, HasPrimary;
        public int ListeningMode = AirPodsAapProtocol.ModeUnknown;
        public int CycleMask = -1;
        public int ClickSpeed = -1;
        public int HoldDuration = -1;
        public int ToneVolume = -1;
        public int CaseSounds = -1;
        public int AllowOffMode = -1;
        public int ConversationAwareness = -1;
        public bool ConversationSpeaking;
        public int PersonalizedVolume = -1;
        public int AdaptiveNoiseLevel = -1;
        public int OneBudAnc = -1;
        public int SwipeVolume = -1;
        public int MicMode = -1;
        public string DeviceName = "";
        public string ModelNumber = "";
        public string Firmware = "";
        public string CaseSerial = "";
        public string LeftSerial = "";
        public string RightSerial = "";
        public bool MetadataSeen;
        public bool SettingsBurstSeen;

        public void ResetForDisconnect()
        {
            LeftBattery = -1; RightBattery = -1; CaseBattery = -1;
            LeftStatus = 0; RightStatus = 0; CaseStatus = 0;
            LeftLive = false; RightLive = false; CaseLive = false;
            LeftEar = 0; RightEar = 0; PrimaryIsLeft = false; HasPrimary = false;
            ListeningMode = AirPodsAapProtocol.ModeUnknown;
            CycleMask = -1; ClickSpeed = -1; HoldDuration = -1; ToneVolume = -1;
            CaseSounds = -1; AllowOffMode = -1; ConversationAwareness = -1; ConversationSpeaking = false;
            PersonalizedVolume = -1; AdaptiveNoiseLevel = -1; OneBudAnc = -1; SwipeVolume = -1; MicMode = -1;
            DeviceName = ""; ModelNumber = ""; Firmware = ""; CaseSerial = ""; LeftSerial = ""; RightSerial = "";
            MetadataSeen = false; SettingsBurstSeen = false;
        }

        public AirPodsH2State Clone()
        {
            AirPodsH2State c = new AirPodsH2State();
            c.ProductId = ProductId; c.Caps = Caps;
            c.LeftBattery = LeftBattery; c.RightBattery = RightBattery; c.CaseBattery = CaseBattery;
            c.LeftStatus = LeftStatus; c.RightStatus = RightStatus; c.CaseStatus = CaseStatus;
            c.LeftLive = LeftLive; c.RightLive = RightLive; c.CaseLive = CaseLive;
            c.LeftEar = LeftEar; c.RightEar = RightEar; c.PrimaryIsLeft = PrimaryIsLeft; c.HasPrimary = HasPrimary;
            c.ListeningMode = ListeningMode; c.CycleMask = CycleMask; c.ClickSpeed = ClickSpeed;
            c.HoldDuration = HoldDuration; c.ToneVolume = ToneVolume; c.CaseSounds = CaseSounds;
            c.AllowOffMode = AllowOffMode;
            c.ConversationAwareness = ConversationAwareness; c.ConversationSpeaking = ConversationSpeaking;
            c.PersonalizedVolume = PersonalizedVolume; c.AdaptiveNoiseLevel = AdaptiveNoiseLevel;
            c.OneBudAnc = OneBudAnc; c.SwipeVolume = SwipeVolume; c.MicMode = MicMode;
            c.DeviceName = DeviceName; c.ModelNumber = ModelNumber; c.Firmware = Firmware;
            c.CaseSerial = CaseSerial; c.LeftSerial = LeftSerial; c.RightSerial = RightSerial;
            c.MetadataSeen = MetadataSeen; c.SettingsBurstSeen = SettingsBurstSeen;
            return c;
        }

        /// <summary>判断当前 H2 状态是否已达到某条控制命令期望的目标值（供 SendControlAndConfirm 循环等待使用）。</summary>
        public bool MatchesControl(AirPodsAapEventKind kind, int expectedValue, bool expectBool)
        {
            switch (kind)
            {
                case AirPodsAapEventKind.ListeningMode: return ListeningMode == expectedValue;
                case AirPodsAapEventKind.AdaptiveNoiseLevel: return AdaptiveNoiseLevel == expectedValue;
                case AirPodsAapEventKind.ClickSpeed: return ClickSpeed == expectedValue;
                case AirPodsAapEventKind.HoldDuration: return HoldDuration == expectedValue;
                case AirPodsAapEventKind.ListeningModeCycle: return CycleMask == expectedValue;
                case AirPodsAapEventKind.ToneVolume: return ToneVolume == expectedValue;
                case AirPodsAapEventKind.CaseSounds: return CaseSounds == (expectBool ? 1 : 0);
                case AirPodsAapEventKind.AllowOffMode: return AllowOffMode == (expectBool ? 1 : 0);
                case AirPodsAapEventKind.ConversationAwareness: return ConversationAwareness == (expectBool ? 1 : 0);
                case AirPodsAapEventKind.PersonalizedVolume: return PersonalizedVolume == (expectBool ? 1 : 0);
                case AirPodsAapEventKind.OneBudAnc: return OneBudAnc == (expectBool ? 1 : 0);
                case AirPodsAapEventKind.SwipeVolume: return SwipeVolume == (expectBool ? 1 : 0);
                case AirPodsAapEventKind.MicMode: return MicMode == expectedValue;
                case AirPodsAapEventKind.DeviceNameChanged: return DeviceName.Length > 0;
                default: return true;
            }
        }

        public string PrimaryRoleText()
        {
            if (!HasPrimary) return "主耳未定";
            return PrimaryIsLeft ? "主耳：左耳" : "主耳：右耳";
        }

        public string SerialMasked(string s)
        {
            if (string.IsNullOrEmpty(s)) return "未读取";
            if (s.Length <= 4) return s;
            return "····" + s.Substring(s.Length - 4);
        }
    }

    /// <summary>H2 会话状态更新逻辑（纯函数，桥接客户端与模拟器、自检共用）。</summary>
    public static class AirPodsH2Logic
    {
        public static void ApplyMetadata(AirPodsH2State s, List<string> strings)
        {
            if (s == null || strings == null) return;
            s.MetadataSeen = true;
            int idx = 0;
            if (strings.Count > 0)
            {
                string first = strings[0];
                if (!string.IsNullOrEmpty(first) && !string.Equals(first, "Apple Inc.", StringComparison.OrdinalIgnoreCase)
                    && !IsModelNumber(first))
                {
                    s.DeviceName = first;
                    idx = 1;
                }
            }
            string model = null, fw = null;
            List<string> budSerials = new List<string>();
            for (int i = idx; i < strings.Count; i++)
            {
                string str = strings[i];
                if (str == null) continue;
                if (model == null && IsModelNumber(str)) { model = str; continue; }
                if (IsSerial(str) && str.Length >= 10 && str.Length <= 12 && s.CaseSerial.Length == 0)
                {
                    s.CaseSerial = str;
                    continue;
                }
                if (IsSerial(str) && str.Length >= 14 && str.Length <= 20)
                {
                    budSerials.Add(str);
                    continue;
                }
                if (fw == null && IsFirmware(str)) fw = str;
            }
            if (model != null) s.ModelNumber = model;
            if (budSerials.Count > 0) s.LeftSerial = budSerials[0];
            if (budSerials.Count > 1) s.RightSerial = budSerials[1];
            if (fw != null) s.Firmware = fw;
        }

        private static bool IsModelNumber(string s)
        {
            if (s == null || s.Length != 5 || s[0] != 'A') return false;
            for (int i = 1; i < 5; i++) if (s[i] < '0' || s[i] > '9') return false;
            return true;
        }

        private static bool IsSerial(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            bool hasLetter = false, hasDigit = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool up = c >= 'A' && c <= 'Z';
                bool dg = c >= '0' && c <= '9';
                if (!up && !dg) return false;
                if (up) hasLetter = true;
                if (dg) hasDigit = true;
            }
            return hasLetter && hasDigit;
        }

        private static bool IsFirmware(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            if (s.Length >= 5 && s != "1.0.0")
            {
                int dots = 0; bool ok = true;
                for (int i = 0; i < s.Length; i++)
                {
                    if (s[i] == '.') dots++;
                    else if (s[i] < '0' || s[i] > '9') { ok = false; break; }
                }
                if (ok && dots >= 2) return true;
            }
            if (s.Length >= 4 && s.Length <= 9 && s[0] >= '0' && s[0] <= '9' && s.IndexOf('.') < 0)
            {
                bool hex = true;
                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    bool dg = c >= '0' && c <= '9';
                    bool up = c >= 'A' && c <= 'F';
                    if (!dg && !up) { hex = false; break; }
                }
                if (hex) return true;
            }
            return false;
        }

        public static bool ApplyEvent(AirPodsH2State s, AirPodsAapEvent ev, ref bool hasEarRaw, ref int lastEarPrimary, ref int lastEarSecondary)
        {
            if (s == null || ev == null) return false;
            bool changed = false;
            switch (ev.Kind)
            {
                case AirPodsAapEventKind.Battery:
                    if (ev.Battery == null || ev.Battery.Count == 0) return false;
                    // AAP 电池包中第一个部件即当前主耳
                    int firstComp = ev.Battery[0].Component;
                    if (firstComp == 0x04) SetPrimary(s, true, lastEarPrimary, lastEarSecondary);
                    else if (firstComp == 0x02) SetPrimary(s, false, lastEarPrimary, lastEarSecondary);
                    for (int i = 0; i < ev.Battery.Count; i++)
                    {
                        AirPodsAapBatteryItem it = ev.Battery[i];
                        bool live = it.Status != 4 && it.Level <= 100;
                        if (it.Component == 0x04 || it.Component == 0x01 || it.Component == 0x02)
                        {
                            if (it.Component != 0x02)
                            {
                                s.LeftLive = live;
                                if (live) { s.LeftBattery = it.Level; s.LeftStatus = it.Status; }
                                else if (s.LeftStatus == 0) s.LeftStatus = 4;
                            }
                            if (it.Component != 0x04)
                            {
                                s.RightLive = live;
                                if (live) { s.RightBattery = it.Level; s.RightStatus = it.Status; }
                                else if (s.RightStatus == 0) s.RightStatus = 4;
                            }
                        }
                        else if (it.Component == 0x08)
                        {
                            s.CaseLive = live;
                            if (live) { s.CaseBattery = it.Level; s.CaseStatus = it.Status; }
                            else s.CaseStatus = 4;
                        }
                    }
                    changed = true;
                    break;
                case AirPodsAapEventKind.EarDetection:
                    hasEarRaw = true;
                    lastEarPrimary = AirPodsAapProtocol.EarToState(ev.PrimaryEarByte);
                    lastEarSecondary = AirPodsAapProtocol.EarToState(ev.SecondaryEarByte);
                    ApplyEarMapping(s, lastEarPrimary, lastEarSecondary);
                    changed = true;
                    break;
                case AirPodsAapEventKind.PrimaryPod:
                    s.HasPrimary = true;
                    SetPrimary(s, ev.PrimaryIsLeft, lastEarPrimary, lastEarSecondary);
                    changed = true;
                    break;
                case AirPodsAapEventKind.ListeningMode:
                    s.ListeningMode = ev.Value; changed = true; break;
                case AirPodsAapEventKind.ListeningModeCycle:
                    s.CycleMask = ev.Value; changed = true; s.SettingsBurstSeen = true; break;
                case AirPodsAapEventKind.ClickSpeed:
                    s.ClickSpeed = ev.Value; changed = true; s.SettingsBurstSeen = true; break;
                case AirPodsAapEventKind.HoldDuration:
                    s.HoldDuration = ev.Value; changed = true; s.SettingsBurstSeen = true; break;
                case AirPodsAapEventKind.ToneVolume:
                    s.ToneVolume = ev.Value; changed = true; s.SettingsBurstSeen = true; break;
                case AirPodsAapEventKind.CaseSounds:
                    s.CaseSounds = ev.BoolValue ? 1 : 0; changed = true; s.SettingsBurstSeen = true; break;
                case AirPodsAapEventKind.AllowOffMode:
                    s.AllowOffMode = ev.BoolValue ? 1 : 0; changed = true; s.SettingsBurstSeen = true; break;
                case AirPodsAapEventKind.ConversationAwareness:
                    s.ConversationAwareness = ev.BoolValue ? 1 : 0; changed = true; s.SettingsBurstSeen = true; break;
                case AirPodsAapEventKind.ConversationAwarenessSpeech:
                    s.ConversationSpeaking = ev.BoolValue; changed = true; break;
                case AirPodsAapEventKind.PersonalizedVolume:
                    s.PersonalizedVolume = ev.BoolValue ? 1 : 0; changed = true; s.SettingsBurstSeen = true; break;
                case AirPodsAapEventKind.AdaptiveNoiseLevel:
                    s.AdaptiveNoiseLevel = ev.Value; changed = true; s.SettingsBurstSeen = true; break;
                case AirPodsAapEventKind.OneBudAnc:
                    s.OneBudAnc = ev.BoolValue ? 1 : 0; changed = true; s.SettingsBurstSeen = true; break;
                case AirPodsAapEventKind.SwipeVolume:
                    s.SwipeVolume = ev.BoolValue ? 1 : 0; changed = true; s.SettingsBurstSeen = true; break;
                case AirPodsAapEventKind.MicMode:
                    s.MicMode = ev.Value; changed = true; s.SettingsBurstSeen = true; break;
                case AirPodsAapEventKind.DeviceNameChanged:
                    if (!string.IsNullOrEmpty(ev.Text)) s.DeviceName = ev.Text;
                    changed = true; break;
                case AirPodsAapEventKind.Metadata:
                    ApplyMetadata(s, ev.Strings);
                    changed = true; break;
            }
            if (ev.Opcode == AirPodsAapProtocol.OpcodeControlCommand || ev.Opcode == AirPodsAapProtocol.OpcodeMetadata)
                s.SettingsBurstSeen = true;
            return changed;
        }

        private static void SetPrimary(AirPodsH2State s, bool left, int lastEarPrimary, int lastEarSecondary)
        {
            bool was = s.PrimaryIsLeft;
            bool hadRaw = s.HasPrimary || s.LeftEar != 0 || s.RightEar != 0;
            s.HasPrimary = true;
            s.PrimaryIsLeft = left;
            // 只有已知最近一次原始佩戴值时才重映射（调用方通过 hasEarRaw 控制）
            if (hadRaw && was != left) ApplyEarMapping(s, lastEarPrimary, lastEarSecondary);
        }

        private static void ApplyEarMapping(AirPodsH2State s, int primaryState, int secondaryState)
        {
            // 主耳 / 副耳映射：PrimaryIsLeft=true → primary=左；false → primary=右（与参考实现一致）
            if (s.PrimaryIsLeft)
            {
                s.LeftEar = primaryState;
                s.RightEar = secondaryState;
            }
            else
            {
                s.LeftEar = secondaryState;
                s.RightEar = primaryState;
            }
        }
    }

    public sealed class AirPodsControlResult
    {
        public bool Ok;
        public bool Available;
        public bool Connected;
        public int Mode = AirPodsAapProtocol.ModeUnknown;
        public string Message = "";
    }

    /// <summary>AAP 控制通道抽象：真实命名管道桥接与离线模拟器共用同一接口。</summary>
    public interface IAirPodsAapChannel : IDisposable
    {
        bool IsSimulated { get; }
        bool IsOpen { get; }
        bool ServiceOnline { get; }
        bool AapConnected { get; }
        bool SafeMode { get; }
        bool AdapterTaken { get; }
        bool AclPresent { get; }
        long PacketsRx { get; }
        long PacketsTx { get; }
        int LastDisconnectReason { get; }
        string LastError { get; }
        string InitStage { get; }
        AirPodsH2State State { get; }

        void Tick();
        /// <summary>重新声明本机为当前连接所有者（AAP 0x06 OwnsConnection），让耳机把音频与控制权切回本机。</summary>
        void ClaimConnection();
        AirPodsControlResult ConnectAndRead(int timeoutMs);
        AirPodsControlResult SetListeningMode(int mode, int timeoutMs);
        AirPodsControlResult SetAdaptiveNoiseLevel(int level, int timeoutMs);
        AirPodsControlResult SetConversationAwareness(bool on, int timeoutMs);
        AirPodsControlResult SetPersonalizedVolume(bool on, int timeoutMs);
        AirPodsControlResult SetOneBudAnc(bool on, int timeoutMs);
        AirPodsControlResult SetSwipeVolume(bool on, int timeoutMs);
        AirPodsControlResult SetCaseSounds(bool on, int timeoutMs);
        AirPodsControlResult SetAllowOffMode(bool on, int timeoutMs);
        AirPodsControlResult SetMicMode(int mode, int timeoutMs);
        AirPodsControlResult SetClickSpeed(int speed, int timeoutMs);
        AirPodsControlResult SetHoldDuration(int duration, int timeoutMs);
        AirPodsControlResult SetListeningModeCycle(int mask, int timeoutMs);
        AirPodsControlResult SetToneVolume(int percent, int timeoutMs);
        AirPodsControlResult Rename(string name, int timeoutMs);
        AirPodsControlResult SetSafeMode(bool enabled, int timeoutMs);
    }

    /// <summary>
    /// 真实 AAP 直连客户端：命名管道 \\.\pipe\zw-airpods-v1（掌外自研 Rust 直连引擎 zw-airpods-engine）。
    /// 解析 status / aap_frame 全部字段并维护 H2 状态；Handshake → Features(0x4D) →
    /// Subscribe(0x0F)+Claim(0x06) 会话初始化由引擎 L2CAP 状态机负责，客户端只订阅一次并消费回报。
    /// </summary>
    public sealed class AirPodsAapBridge : IAirPodsAapChannel
    {
        public const string PipePath = @"\\.\pipe\zw-airpods-v1";

        private static void AapLog(string msg)
        {
            try
            {
                File.AppendAllText(AppPaths.LogPath,
                    "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "] [aap] " + msg + "\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool WaitNamedPipeW(string name, uint timeout);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(IntPtr h, byte[] buf, int toRead, out int read, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(IntPtr h, byte[] buf, int toWrite, out int written, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool PeekNamedPipe(IntPtr h, IntPtr buf, int bufSize, IntPtr read, out int avail, IntPtr left);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr h);

        private IntPtr _h = new IntPtr(-1);
        private readonly object _sync = new object();
        private readonly object _writeSync = new object();
        private Thread _reader;
        private volatile bool _running;
        private readonly StringBuilder _buf = new StringBuilder();

        private bool _serviceOnline, _aapConnected, _safeMode, _adapterTaken, _aclPresent;
        private long _packetsRx, _packetsTx, _localRx;
        private int _lastDisconnectReason = -1;
        private string _lastError = "";
        private bool _statusSeen;
        private readonly ManualResetEvent _statusEvent = new ManualResetEvent(false);
        private readonly ManualResetEvent _frameEvent = new ManualResetEvent(false);

        private AirPodsH2State _state = new AirPodsH2State();
        private bool _hasEarRaw;
        private int _lastEarPrimary, _lastEarSecondary;
        private readonly Dictionary<int, int> _evtSeq = new Dictionary<int, int>();

        // 分阶段初始化（Handshake → Features → Subscribe + Claim）
        private int _stage; // 0=NotStarted 1=HandshakeSent 2=FeaturesSent 3=Subscribed
        private int _connectedAtMs;
        private bool _joinedSubscribed;
        private bool _reasked;
        private bool _loggedConn;
        private int _frameLogCount;

        public bool IsSimulated { get { return false; } }
        public bool IsOpen { get { return _h != new IntPtr(-1); } }
        public bool ServiceOnline { get { lock (_sync) return _serviceOnline; } }
        public bool AapConnected { get { lock (_sync) return _aapConnected && !_safeMode; } }
        public bool SafeMode { get { lock (_sync) return _safeMode; } }
        public bool AdapterTaken { get { lock (_sync) return _adapterTaken; } }
        public bool AclPresent { get { lock (_sync) return _aclPresent; } }
        public long PacketsRx { get { lock (_sync) return _packetsRx; } }
        public long PacketsTx { get { lock (_sync) return _packetsTx; } }
        public int LastDisconnectReason { get { lock (_sync) return _lastDisconnectReason; } }
        public string LastError { get { lock (_sync) return _lastError ?? ""; } }
        public AirPodsH2State State { get { lock (_sync) return _state.Clone(); } }
        public string InitStage
        {
            get
            {
                lock (_sync)
                {
                    switch (_stage)
                    {
                        case 1: return "Handshake 已发送";
                        case 2: return "Features(0x4D) 已发送";
                        case 3: return "已订阅通知";
                        default: return _aapConnected ? "等待初始化" : "未开始";
                    }
                }
            }
        }

        /// <summary>
        /// 命名管道是否可连接（v18.29 修复：旧实现用 File.Exists 判断命名管道恒为 false，
        /// 导致页面拿到通道后 40ms 就被误判断开、引擎上线后也永不自动重连）。
        /// WaitNamedPipeW(0) 只探测管道可用状态，不占用连接实例、不会让引擎 accept 循环空转。
        /// </summary>
        public static bool PipeExists()
        {
            try { return WaitNamedPipeW(PipePath, 0); } catch { return false; }
        }

        public static bool IsPipePresent()
        {
            try { return WaitNamedPipeW(PipePath, 0); } catch { return false; }
        }

        public void SetModel(int pid)
        {
            lock (_sync)
            {
                _state.ProductId = pid;
                _state.Caps = AirPodsModels.Caps(pid);
            }
        }

        public bool Open(int waitStatusMs)
        {
            if (IsOpen) return true;
            IntPtr h = new IntPtr(-1);
            for (int attempt = 0; attempt < 4; attempt++)
            {
                h = CreateFileW(PipePath, 0x80000000u | 0x40000000u, 0, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h != new IntPtr(-1)) break;
                int err = Marshal.GetLastWin32Error();
                if (err != 231) break; // 只有 ERROR_PIPE_BUSY 才值得等一下重试
                WaitNamedPipeW(PipePath, 150);
            }
            if (h == new IntPtr(-1)) return false;
            _h = h;
            _running = true;
            _statusSeen = false;
            _loggedConn = false;
            _frameLogCount = 0;
            AapLog("pipe connected");
            _statusEvent.Reset();
            _frameEvent.Reset();
            lock (_sync) { _serviceOnline = true; }
            _reader = new Thread(ReadLoop);
            _reader.IsBackground = true;
            _reader.Name = "AirPodsAapPipeReader";
            _reader.Start();
            try { WriteLine("{\"type\":\"ping\"}"); } catch { }
            _statusEvent.WaitOne(Math.Max(200, waitStatusMs));
            return true;
        }

        private void WriteLine(string json)
        {
            if (!IsOpen) return;
            byte[] data = Encoding.UTF8.GetBytes(json + "\n");
            lock (_writeSync)
            {
                int written;
                if (!WriteFile(_h, data, data.Length, out written, IntPtr.Zero)) throw new InvalidOperationException("写入 AAP 管道失败");
            }
        }

        public void SendFrame(byte[] frame)
        {
            if (frame == null) return;
            WriteLine("{\"type\":\"send_aap\",\"hex\":\"" + AirPodsAapProtocol.Hex(frame) + "\"}");
            lock (_sync) { _packetsTx++; }
        }

        /// <summary>
        /// v18.35：重新发送 OwnsConnection（0x06）。
        /// 耳机在盒内完成握手时，最初那次 claim 可能已失效（被手机等其它设备接管）；佩戴后再声明一次所有权，
        /// 并在每次切换聆听模式前补发，耳机才会把音频通路交给本机并让降噪/通透真正作用于当前播放。
        /// </summary>
        public void ClaimConnection()
        {
            if (!AapConnected) return;
            try
            {
                byte[] frame = AirPodsAapProtocol.BuildClaimConnection();
                SendFrame(frame);
                AapLog("send claim (owns connection) hex=" + AirPodsAapProtocol.Hex(frame));
            }
            catch { }
        }

        private void ReadLoop()
        {
            byte[] chunk = new byte[2048];
            while (_running && IsOpen)
            {
                try
                {
                    int avail;
                    if (!PeekNamedPipe(_h, IntPtr.Zero, 0, IntPtr.Zero, out avail, IntPtr.Zero)) break;
                    if (avail <= 0) { Thread.Sleep(12); continue; }
                    int toRead = Math.Min(avail, chunk.Length);
                    int got;
                    if (!ReadFile(_h, chunk, toRead, out got, IntPtr.Zero) || got <= 0) break;
                    lock (_sync) _buf.Append(Encoding.UTF8.GetString(chunk, 0, got));
                    while (true)
                    {
                        string line = null;
                        lock (_sync)
                        {
                            string s = _buf.ToString();
                            int nl = s.IndexOf('\n');
                            if (nl < 0) break;
                            line = s.Substring(0, nl).Trim();
                            _buf.Remove(0, nl + 1);
                        }
                        if (!string.IsNullOrEmpty(line)) HandleLine(line);
                    }
                }
                catch { break; }
            }
            lock (_sync)
            {
                _aapConnected = false;
                _serviceOnline = false;
                _state.ResetForDisconnect();
                _stage = 0; _joinedSubscribed = false; _reasked = false; _hasEarRaw = false;
            }
            _running = false;
            AapLog("pipe disconnected");
        }

        private static int ExtractInt(string json, string key, int def)
        {
            long v;
            if (!TryExtractLong(json, key, out v)) return def;
            return (int)v;
        }

        private static bool TryExtractLong(string json, string key, out long value)
        {
            value = 0;
            string pat = "\"" + key + "\":";
            int i = json.IndexOf(pat, StringComparison.Ordinal);
            if (i < 0) return false;
            i += pat.Length;
            while (i < json.Length && json[i] == ' ') i++;
            int j = i;
            if (j < json.Length && json[j] == '-') j++;
            while (j < json.Length && char.IsDigit(json[j])) j++;
            if (j <= i) return false;
            return long.TryParse(json.Substring(i, j - i), out value);
        }

        private static bool ExtractBool(string json, string key)
        {
            string pat = "\"" + key + "\":";
            int i = json.IndexOf(pat, StringComparison.Ordinal);
            if (i < 0) return false;
            i += pat.Length;
            while (i < json.Length && json[i] == ' ') i++;
            return i + 4 <= json.Length && string.Compare(json, i, "true", 0, 4, StringComparison.OrdinalIgnoreCase) == 0;
        }

        private static bool ExtractNullablePresent(string json, string key)
        {
            string pat = "\"" + key + "\":";
            int i = json.IndexOf(pat, StringComparison.Ordinal);
            if (i < 0) return false;
            i += pat.Length;
            while (i < json.Length && json[i] == ' ') i++;
            if (i + 4 <= json.Length && string.Compare(json, i, "null", 0, 4, StringComparison.OrdinalIgnoreCase) == 0) return false;
            return i < json.Length;
        }

        private static string ExtractString(string json, string key)
        {
            string pat = "\"" + key + "\":\"";
            int i = json.IndexOf(pat, StringComparison.Ordinal);
            if (i < 0) return "";
            i += pat.Length;
            int j = json.IndexOf('"', i);
            if (j < 0) return "";
            return json.Substring(i, j - i);
        }

        private void SetStageIfLower(int stage)
        {
            if (_stage < stage) _stage = stage;
        }

        private void HandleLine(string line)
        {
            string type = ExtractString(line, "type");
            if (type == "status")
            {
                bool conn = ExtractBool(line, "aap_connected");
                bool safe = ExtractBool(line, "safe_mode");
                string err = ExtractString(line, "last_error");
                string statusLog = null;
                lock (_sync)
                {
                    _serviceOnline = true;
                    _adapterTaken = ExtractBool(line, "adapter_taken");
                    _aclPresent = ExtractNullablePresent(line, "acl_handle");
                    long pr, pt;
                    if (TryExtractLong(line, "packets_rx", out pr)) _packetsRx = pr;
                    if (TryExtractLong(line, "packets_tx", out pt)) _packetsTx = pt;
                    _lastDisconnectReason = ExtractInt(line, "last_disconnect_reason", -1);
                    _lastError = err ?? "";
                    bool wasConn = _aapConnected;
                    bool wasActive = _aapConnected && !_safeMode;
                    if (!_loggedConn || wasConn != conn)
                    {
                        _loggedConn = true;
                        statusLog = "status aap_connected=" + conn + " safe=" + safe + " acl=" + _aclPresent
                            + " adapter_taken=" + _adapterTaken + " rx=" + _packetsRx + " tx=" + _packetsTx
                            + (string.IsNullOrEmpty(err) ? "" : " last_error=" + err);
                    }
                    _aapConnected = conn;
                    _safeMode = safe;
                    if (!_statusSeen) { _statusSeen = true; }
                    if (!conn || safe)
                    {
                        if (wasActive || _state.LeftLive || _state.ListeningMode != 0)
                        {
                            _state.ResetForDisconnect();
                            _hasEarRaw = false;
                            _stage = 0; _joinedSubscribed = false; _reasked = false;
                        }
                        else
                        {
                            _joinedSubscribed = false;
                        }
                    }
                    else if (!wasActive)
                    {
                        _connectedAtMs = Environment.TickCount;
                        _joinedSubscribed = false;
                    }
                }
                _statusEvent.Set();
                if (statusLog != null) AapLog(statusLog);
            }
            else if (type == "aap_frame")
            {
                byte[] raw = AirPodsAapProtocol.ParseHex(ExtractString(line, "hex"));
                if (raw == null) return;
                AirPodsAapEvent ev;
                if (!AirPodsAapProtocol.TryDecode(raw, out ev)) return;
                if (_frameLogCount < 400)
                {
                    _frameLogCount++;
                    AapLog("rx kind=" + ev.Kind + " opcode=0x" + ev.Opcode.ToString("X4") + " len=" + raw.Length + " hex=" + AirPodsAapProtocol.Hex(raw));
                }
                HandleFrame(raw, ev);
            }
        }

        private void HandleFrame(byte[] raw, AirPodsAapEvent ev)
        {
            // v18.32：AAP 会话初始化（Handshake → Features 0x4D → Subscribe + Claim）完全交给
            // 引擎的 L2CAP 状态机执行（与参考实现一致）。客户端只消费回报、不再抢发握手/
            // Features/重复订阅，避免与引擎并发初始化把耳机状态机打乱导致命令超时。
            bool dataFrame = false;
            lock (_sync)
            {
                _localRx++;
                if (ev.Kind == AirPodsAapEventKind.HandshakeAck)
                {
                    if (_stage < 2) _stage = 2;
                }
                else if (ev.Kind == AirPodsAapEventKind.FeaturesAck)
                {
                    if (_stage < 3) _stage = 3;
                }
                else if (ev.Kind != AirPodsAapEventKind.Unknown)
                {
                    dataFrame = true;
                    _stage = 3;
                }
                if (!dataFrame && ev.Opcode != AirPodsAapProtocol.OpcodeNotifications)
                {
                    // ACK 帧无需写入状态
                }
                else
                {
                    int kindId = (int)ev.Kind;
                    int seq = 1;
                    _evtSeq.TryGetValue(kindId, out seq);
                    _evtSeq[kindId] = seq + 1;
                    AirPodsH2Logic.ApplyEvent(_state, ev, ref _hasEarRaw, ref _lastEarPrimary, ref _lastEarSecondary);
                    if (ev.Opcode == AirPodsAapProtocol.OpcodeControlCommand || ev.Opcode == AirPodsAapProtocol.OpcodeMetadata)
                        _state.SettingsBurstSeen = true;
                }
            }
            if (dataFrame) _frameEvent.Set();
        }

        public void Tick()
        {
            // 会话初始化由引擎负责，这里不再主动补发 Handshake。
        }

        private int EventSeq(AirPodsAapEventKind kind)
        {
            lock (_sync)
            {
                int v;
                return _evtSeq.TryGetValue((int)kind, out v) ? v : 0;
            }
        }

        private bool EnsureConnected(out string why)
        {
            why = "";
            if (!IsPipePresent()) { why = "未检测到 AirPods 原生直连模块（尚未开启原生直连）"; return false; }
            if (!IsOpen) { why = "AAP 管道尚未连接"; return false; }
            if (SafeMode) { why = "服务处于安全 / 游戏模式，AAP 通道已关闭（仅 BLE 电量）"; return false; }
            if (!AapConnected) { why = "AAP 通道未连接，请先连接 AirPods 并等待 AAP 会话建立"; return false; }
            return true;
        }

        /// <summary>
        /// v18.33：AirPods H2 的 0x09 配置写入（连按速度、按住时长、长按切换、提示音音量、
        /// 自适应噪声等级、对话感知、个性化音量、单耳降噪、滑动调音量、充电盒提示音、重命名、麦克风）
        /// 按协议静默生效、不回显设置通知，直到下一次 AAP 订阅才回传；与参考实现 airpods-native-win 的
        /// optimistic_aap_event 一致：写入管道成功后立即镜像到本地融合状态，界面即时生效，
        /// 不再白等超时并误报“未收到耳机回报确认”。聆听模式 0x0D 仍走 SendControlAndConfirm 等真实回执。
        /// </summary>
        private void ApplyOptimistic(AirPodsAapEventKind kind, int value, bool boolValue, string text)
        {
            lock (_sync)
            {
                switch (kind)
                {
                    case AirPodsAapEventKind.ListeningModeCycle: _state.CycleMask = value; break;
                    case AirPodsAapEventKind.ClickSpeed: _state.ClickSpeed = value; break;
                    case AirPodsAapEventKind.HoldDuration: _state.HoldDuration = value; break;
                    case AirPodsAapEventKind.ToneVolume: _state.ToneVolume = value; break;
                    case AirPodsAapEventKind.CaseSounds: _state.CaseSounds = boolValue ? 1 : 0; break;
                    case AirPodsAapEventKind.AllowOffMode: _state.AllowOffMode = boolValue ? 1 : 0; break;
                    case AirPodsAapEventKind.ConversationAwareness: _state.ConversationAwareness = boolValue ? 1 : 0; break;
                    case AirPodsAapEventKind.PersonalizedVolume: _state.PersonalizedVolume = boolValue ? 1 : 0; break;
                    case AirPodsAapEventKind.AdaptiveNoiseLevel: _state.AdaptiveNoiseLevel = value; break;
                    case AirPodsAapEventKind.OneBudAnc: _state.OneBudAnc = boolValue ? 1 : 0; break;
                    case AirPodsAapEventKind.SwipeVolume: _state.SwipeVolume = boolValue ? 1 : 0; break;
                    case AirPodsAapEventKind.MicMode: _state.MicMode = value; break;
                    case AirPodsAapEventKind.DeviceNameChanged:
                        if (!string.IsNullOrEmpty(text)) _state.DeviceName = text;
                        break;
                }
                _state.SettingsBurstSeen = true;
                _stage = 3;
            }
        }

        private AirPodsControlResult SendConfigSilent(byte[] frame, AirPodsAapEventKind kind,
            int value, bool boolValue, string text, string successMsg)
        {
            AirPodsControlResult r = new AirPodsControlResult();
            r.Available = IsPipePresent();
            string why;
            if (!EnsureConnected(out why))
            {
                r.Connected = false;
                r.Mode = State.ListeningMode;
                r.Message = why;
                return r;
            }
            r.Connected = true;
            if (frame == null) { r.Message = "无效的命令参数"; return r; }
            try { SendFrame(frame); }
            catch (Exception ex) { r.Message = "发送 AAP 配置失败：" + ex.Message; return r; }
            ApplyOptimistic(kind, value, boolValue, text);
            AapLog("send config kind=" + kind + " hex=" + AirPodsAapProtocol.Hex(frame) + " (H2 静默写入，镜像本地状态)");
            r.Mode = State.ListeningMode;
            r.Ok = true;
            r.Message = successMsg;
            return r;
        }

        private AirPodsControlResult SendControlAndConfirm(byte[] frame, AirPodsAapEventKind kind,
            int expectedValue, bool expectBool, int timeoutMs, string successMsg, string mismatchPrefix, string timeoutMsg)
        {
            AirPodsControlResult r = new AirPodsControlResult();
            r.Available = IsPipePresent();
            string why;
            if (!EnsureConnected(out why))
            {
                r.Connected = false;
                r.Mode = State.ListeningMode;
                r.Message = why;
                return r;
            }
            r.Connected = true;
            if (frame == null) { r.Message = "无效的命令参数"; return r; }
            int before = EventSeq(kind);
            try { SendFrame(frame); }
            catch (Exception ex) { r.Message = "发送 AAP 命令失败：" + ex.Message; return r; }
            AapLog("send control kind=" + kind + " hex=" + AirPodsAapProtocol.Hex(frame));
            DateTime start = DateTime.UtcNow;
            bool got = false;
            bool match = false;
            int waitMs = Math.Max(300, timeoutMs);
            // v18.38.8：AirPods 切换聆听模式时会先补发一条旧模式的状态通知（例如从降噪切关闭时先回 0x0D 02，
            // 约 1 秒后才回真正的 0x0D 01）。不能把第一条通知当最终结果，否则会误报「耳机回报与目标不一致」；
            // 这里持续等待，直到出现与目标一致的回报，或整个超时窗口结束。
            while ((DateTime.UtcNow - start).TotalMilliseconds < waitMs)
            {
                if (EventSeq(kind) != before)
                {
                    before = EventSeq(kind);
                    got = true;
                    if (State.MatchesControl(kind, expectedValue, expectBool)) { match = true; break; }
                }
                Thread.Sleep(12);
            }
            AirPodsH2State st = State;
            r.Mode = st.ListeningMode;
            if (!match)
            {
                if (!got)
                {
                    AapLog("control timeout kind=" + kind + " aap=" + AapConnected + " burst=" + st.SettingsBurstSeen
                        + " leftEar=" + st.LeftEar + " rightEar=" + st.RightEar);
                    r.Ok = false;
                    r.Message = timeoutMsg;
                    return r;
                }
                AapLog("control mismatch kind=" + kind + " expected=" + expectedValue + " actual=" + st.ListeningMode + " msg=" + mismatchPrefix);
                r.Ok = false;
                r.Message = mismatchPrefix + "（耳机回报与目标不一致）";
                return r;
            }
            AapLog("control ok kind=" + kind + " " + successMsg);
            r.Ok = true;
            r.Message = successMsg;
            return r;
        }

        /// <summary>连接并读取当前 H2 状态；返回是否检测到桥接服务。</summary>
        public AirPodsControlResult ConnectAndRead(int timeoutMs)
        {
            AirPodsControlResult r = new AirPodsControlResult();
            // v18.29：不再先做一次独立的 IsPipePresent() 探测再 Open()——两次 CreateFile 会消耗引擎唯一的监听实例，
            // 第二次撞上 ERROR_PIPE_BUSY 就被误报成「未检测到直连引擎」。这里直接 Open（内部对 PIPE_BUSY 重试）。
            if (!Open(1500))
            {
                r.Available = IsPipePresent();
                r.Connected = false;
                r.Message = r.Available
                    ? "原生直连管道正忙，请稍后重试"
                    : "未检测到 AirPods 原生直连模块（尚未开启原生直连）";
                return r;
            }
            r.Available = true;
            try
            {
                if (!_statusSeen)
                {
                    r.Connected = AapConnected;
                    r.Message = "已连接 AAP 管道，但未收到服务状态";
                    return r;
                }
                if (!AapConnected)
                {
                    r.Connected = false;
                    string le = LastError;
                    r.Message = string.IsNullOrEmpty(le)
                        ? "AAP 服务在线，但 AirPods 的 AAP L2CAP 通道尚未建立（请确认耳机已连接）"
                        : ("AAP 服务在线，但通道未建立：" + le);
                    return r;
                }
                r.Connected = true;
                lock (_sync) { _connectedAtMs = Environment.TickCount; }
                if (!_joinedSubscribed)
                {
                    try
                    {
                        AapLog("send subscribe (join session)");
                        SendFrame(AirPodsAapProtocol.BuildSubscribeNotifications());
                        lock (_sync) { _joinedSubscribed = true; _reasked = false; }
                    }
                    catch { }
                }
                _frameEvent.WaitOne(Math.Max(500, timeoutMs));
                Tick();
                AirPodsH2State st = State;
                r.Mode = st.ListeningMode;
                r.Ok = true;
                if (st.SettingsBurstSeen)
                    r.Message = "AAP 控制通道已连接（H2 完整会话）；已读取设置与聆听模式";
                else if (st.ListeningMode != AirPodsAapProtocol.ModeUnknown)
                    r.Message = "AAP 控制通道已连接；已读取当前模式：" + AirPodsAapProtocol.ModeName(st.ListeningMode);
                else
                    r.Message = "AAP 控制通道已连接；正在等待耳机回报设置与聆听模式（可稍等或点击重新检测）";
                return r;
            }
            catch (Exception ex)
            {
                r.Ok = false;
                r.Message = "AAP 桥接通信失败：" + ex.Message;
                return r;
            }
        }

        public AirPodsControlResult SetListeningMode(int mode, int timeoutMs)
        {
            AirPodsH2State st = State;
            bool worn = st.LeftEar == (int)AirPodsEarState.InEar || st.RightEar == (int)AirPodsEarState.InEar;
            bool earKnown = st.LeftEar != (int)AirPodsEarState.Unknown || st.RightEar != (int)AirPodsEarState.Unknown;
            if (earKnown && !worn)
            {
                // 真机抓包确认：两只耳机都未在耳时，AirPods 不会响应 0x0D 聆听模式切换命令
                // （无任何 AAP 回报），直接提示佩戴而不是干等 3.5 秒后报超时。
                AirPodsControlResult skip = new AirPodsControlResult();
                skip.Available = IsPipePresent();
                skip.Connected = AapConnected;
                skip.Ok = false;
                skip.Mode = st.ListeningMode;
                skip.Message = "耳机当前未在耳：请先取出并佩戴耳机，再切换「" + AirPodsAapProtocol.ModeName(mode) + "」（未佩戴时耳机不会响应降噪 / 通透切换）";
                return skip;
            }
            // v18.38.8：较新固件需要先开启「允许关闭聆听模式」(0x34)，否则 0x0D 01 可能只回显提示音而不切到关闭。
            // 仅当耳机尚未回报 AllowOffMode=1 且目标为「关闭」时先静默写入一次。
            if (mode == AirPodsAapProtocol.ModeOff && st.AllowOffMode != 1)
            {
                SendConfigSilent(AirPodsAapProtocol.BuildSetAllowOffMode(true), AirPodsAapEventKind.AllowOffMode,
                    0, true, null, "已允许在聆听模式中关闭降噪");
                Thread.Sleep(45);
            }
            // v18.35：先用 OwnsConnection 把连接所有权拿回本机，再发聆听模式命令；
            // 否则耳机可能只回显状态，实际音频仍归手机等其它设备，听感不会变化。
            ClaimConnection();
            Thread.Sleep(35);
            return SendControlAndConfirm(AirPodsAapProtocol.BuildSetListeningMode(mode), AirPodsAapEventKind.ListeningMode,
                mode, false, timeoutMs,
                "已切换为「" + AirPodsAapProtocol.ModeName(mode) + "」，耳机已回报确认",
                "已发送切换命令，但耳机回报为「" + AirPodsAapProtocol.ModeName(State.ListeningMode) + "」",
                "切换命令已发送，但在超时时间内未收到耳机回报确认");
        }

        public AirPodsControlResult SetAdaptiveNoiseLevel(int level, int timeoutMs)
        {
            int v = level < 0 ? 0 : (level > 100 ? 100 : level);
            return SendConfigSilent(AirPodsAapProtocol.BuildSetAdaptiveNoiseLevel(v), AirPodsAapEventKind.AdaptiveNoiseLevel,
                v, false, null, "自适应噪声等级已设为 " + v + "%");
        }

        public AirPodsControlResult SetConversationAwareness(bool on, int timeoutMs)
        {
            return SendConfigSilent(AirPodsAapProtocol.BuildSetConversationAwareness(on), AirPodsAapEventKind.ConversationAwareness,
                0, on, null, "对话感知已" + (on ? "开启" : "关闭"));
        }

        public AirPodsControlResult SetPersonalizedVolume(bool on, int timeoutMs)
        {
            return SendConfigSilent(AirPodsAapProtocol.BuildSetPersonalizedVolume(on), AirPodsAapEventKind.PersonalizedVolume,
                0, on, null, "个性化音量已" + (on ? "开启" : "关闭"));
        }

        public AirPodsControlResult SetOneBudAnc(bool on, int timeoutMs)
        {
            return SendConfigSilent(AirPodsAapProtocol.BuildSetOneBudAnc(on), AirPodsAapEventKind.OneBudAnc,
                0, on, null, "单耳降噪已" + (on ? "开启" : "关闭"));
        }

        public AirPodsControlResult SetSwipeVolume(bool on, int timeoutMs)
        {
            return SendConfigSilent(AirPodsAapProtocol.BuildSetSwipeVolume(on), AirPodsAapEventKind.SwipeVolume,
                0, on, null, "滑动调音量已" + (on ? "开启" : "关闭"));
        }

        public AirPodsControlResult SetCaseSounds(bool on, int timeoutMs)
        {
            return SendConfigSilent(AirPodsAapProtocol.BuildSetCaseSounds(on), AirPodsAapEventKind.CaseSounds,
                0, on, null, "充电盒提示音已" + (on ? "开启" : "关闭"));
        }

        public AirPodsControlResult SetAllowOffMode(bool on, int timeoutMs)
        {
            return SendConfigSilent(AirPodsAapProtocol.BuildSetAllowOffMode(on), AirPodsAapEventKind.AllowOffMode,
                0, on, null, "允许在聆听模式中关闭降噪已" + (on ? "开启" : "关闭"));
        }

        public AirPodsControlResult SetMicMode(int mode, int timeoutMs)
        {
            if (mode < AirPodsAapProtocol.MicAuto || mode > AirPodsAapProtocol.MicAlwaysLeft)
                return new AirPodsControlResult { Available = IsPipePresent(), Message = "无效的麦克风侧参数" };
            return SendConfigSilent(AirPodsAapProtocol.BuildSetMicMode(mode), AirPodsAapEventKind.MicMode,
                mode, false, null, "麦克风已设为「" + AirPodsAapProtocol.MicName(mode) + "」");
        }

        public AirPodsControlResult SetClickSpeed(int speed, int timeoutMs)
        {
            if (speed < AirPodsAapProtocol.ClickDefault || speed > AirPodsAapProtocol.ClickSlowest)
                return new AirPodsControlResult { Available = IsPipePresent(), Message = "无效的连按速度参数" };
            return SendConfigSilent(AirPodsAapProtocol.BuildSetClickSpeed(speed), AirPodsAapEventKind.ClickSpeed,
                speed, false, null, "连按速度已设为「" + AirPodsAapProtocol.ClickSpeedName(speed) + "」");
        }

        public AirPodsControlResult SetHoldDuration(int duration, int timeoutMs)
        {
            if (duration < AirPodsAapProtocol.HoldDefault || duration > AirPodsAapProtocol.HoldShortest)
                return new AirPodsControlResult { Available = IsPipePresent(), Message = "无效的按住时长参数" };
            return SendConfigSilent(AirPodsAapProtocol.BuildSetHoldDuration(duration), AirPodsAapEventKind.HoldDuration,
                duration, false, null, "按住时长已设为「" + AirPodsAapProtocol.HoldDurationName(duration) + "」");
        }

        public AirPodsControlResult SetListeningModeCycle(int mask, int timeoutMs)
        {
            int clean = mask & AirPodsAapProtocol.CycleAllMask;
            if (AirPodsAapProtocol.PopCount4(clean) < 2)
            {
                AirPodsControlResult bad = new AirPodsControlResult();
                bad.Available = IsPipePresent();
                bad.Connected = AapConnected;
                bad.Message = "长按切换至少需要保留 2 种聆听模式（H2 协议要求）";
                return bad;
            }
            return SendConfigSilent(AirPodsAapProtocol.BuildSetListeningModeCycle(clean), AirPodsAapEventKind.ListeningModeCycle,
                clean, false, null, "长按切换的模式已设为「" + AirPodsAapProtocol.CycleMaskText(clean) + "」");
        }

        public AirPodsControlResult SetToneVolume(int percent, int timeoutMs)
        {
            int v = percent < 15 ? 15 : (percent > 100 ? 100 : percent);
            return SendConfigSilent(AirPodsAapProtocol.BuildSetToneVolume(v), AirPodsAapEventKind.ToneVolume,
                v, false, null, "提示音音量已设为 " + v + "%");
        }

        public AirPodsControlResult Rename(string name, int timeoutMs)
        {
            string trimmed = (name ?? "").Trim();
            if (Encoding.UTF8.GetByteCount(trimmed) > 60)
            {
                AirPodsControlResult bad = new AirPodsControlResult();
                bad.Available = IsPipePresent();
                bad.Message = "名称过长：UTF-8 编码后最多 60 字节（约 20 个汉字）";
                return bad;
            }
            byte[] frame = AirPodsAapProtocol.BuildRenameDevice(trimmed);
            if (frame == null)
            {
                AirPodsControlResult bad = new AirPodsControlResult();
                bad.Available = IsPipePresent();
                bad.Message = "名称无效（不能为空或包含控制字符）";
                return bad;
            }
            return SendConfigSilent(frame, AirPodsAapEventKind.DeviceNameChanged,
                0, false, trimmed, "设备名称已改为「" + trimmed + "」");
        }

        public AirPodsControlResult SetSafeMode(bool enabled, int timeoutMs)
        {
            AirPodsControlResult r = new AirPodsControlResult();
            r.Available = IsPipePresent();
            if (!IsOpen) { r.Message = "AAP 管道尚未连接"; return r; }
            try { WriteLine("{\"type\":\"set_safe_mode\",\"enabled\":" + (enabled ? "true" : "false") + "}"); }
            catch (Exception ex) { r.Message = "发送安全模式请求失败：" + ex.Message; return r; }
            DateTime start = DateTime.UtcNow;
            while ((DateTime.UtcNow - start).TotalMilliseconds < Math.Max(400, timeoutMs))
            {
                lock (_sync) { if (_safeMode == enabled) break; }
                Thread.Sleep(20);
            }
            bool ok;
            lock (_sync) ok = _safeMode == enabled;
            r.Connected = AapConnected;
            r.Mode = State.ListeningMode;
            if (!ok)
            {
                r.Message = "已发送安全模式请求，但原生直连模块未在超时时间内回报状态（请确认 apple-airpods 插件已更新到最新版）";
                return r;
            }
            r.Ok = true;
            r.Message = enabled
                ? "已进入安全 / 游戏模式：AAP L2CAP 通道已关闭，仅保留 BLE 电量（不中断蓝牙音频）"
                : "已退出安全 / 游戏模式：AAP 控制通道恢复";
            return r;
        }

        public void Dispose()
        {
            _running = false;
            IntPtr h = _h;
            _h = new IntPtr(-1);
            if (h != new IntPtr(-1)) { try { CloseHandle(h); } catch { } }
            try { _statusEvent.Dispose(); } catch { }
            try { _frameEvent.Dispose(); } catch { }
        }
    }

    /// <summary>离线 H2 模拟通道：不依赖真实桥接/耳机，完整演示与回归测试页面交互（标记为模拟会话）。</summary>
    public sealed class AirPodsAapSimulator : IAirPodsAapChannel
    {
        private readonly object _sync = new object();
        private AirPodsH2State _state;
        private bool _safe;

        private AirPodsAapSimulator(AirPodsH2State state)
        {
            _state = state;
        }

        public static AirPodsAapSimulator CreatePro2Demo()
        {
            AirPodsH2State s = new AirPodsH2State();
            s.ProductId = AirPodsModels.PidAirPodsPro2UsbC;
            s.Caps = AirPodsModels.Caps(s.ProductId);
            s.LeftBattery = 82; s.LeftStatus = 2; s.LeftLive = true;
            s.RightBattery = 79; s.RightStatus = 2; s.RightLive = true;
            s.CaseBattery = 64; s.CaseStatus = 2; s.CaseLive = true;
            s.LeftEar = (int)AirPodsEarState.InEar;
            s.RightEar = (int)AirPodsEarState.InEar;
            s.PrimaryIsLeft = true; s.HasPrimary = true;
            s.ListeningMode = AirPodsAapProtocol.ModeAdaptive;
            s.AdaptiveNoiseLevel = 60;
            s.CycleMask = AirPodsAapProtocol.CycleAnc | AirPodsAapProtocol.CycleTransparency | AirPodsAapProtocol.CycleAdaptive;
            s.ClickSpeed = AirPodsAapProtocol.ClickDefault;
            s.HoldDuration = AirPodsAapProtocol.HoldDefault;
            s.ToneVolume = 70;
            s.CaseSounds = 1;
            s.ConversationAwareness = 1;
            s.PersonalizedVolume = 1;
            s.OneBudAnc = 0;
            s.SwipeVolume = 1;
            s.MicMode = AirPodsAapProtocol.MicAuto;
            s.DeviceName = "AirPods Pro 2 (USB-C)";
            s.ModelNumber = "A3047";
            s.Firmware = "7B21";
            s.CaseSerial = "H2DEMOCASE01";
            s.LeftSerial = "H2DEMOLEFTSERIAL1";
            s.RightSerial = "H2DEMORIGHTSERIA2";
            s.MetadataSeen = true;
            s.SettingsBurstSeen = true;
            return new AirPodsAapSimulator(s);
        }

        public bool IsSimulated { get { return true; } }
        public bool IsOpen { get { return true; } }
        public bool ServiceOnline { get { return true; } }
        public bool AapConnected { get { lock (_sync) return !_safe; } }
        public bool SafeMode { get { lock (_sync) return _safe; } }
        public bool AdapterTaken { get { return true; } }
        public bool AclPresent { get { lock (_sync) return !_safe; } }
        public long PacketsRx { get { return 28; } }
        public long PacketsTx { get { return 19; } }
        public int LastDisconnectReason { get { return -1; } }
        public string LastError { get { return ""; } }
        public string InitStage { get { return "已订阅通知"; } }
        public AirPodsH2State State { get { lock (_sync) return _state.Clone(); } }

        public void Tick() { }

        private AirPodsControlResult Check(bool needAap, out AirPodsH2State st)
        {
            lock (_sync)
            {
                st = _state.Clone();
                AirPodsControlResult r = new AirPodsControlResult();
                r.Available = true;
                r.Connected = !_safe;
                r.Mode = st.ListeningMode;
                if (needAap && _safe)
                {
                    r.Message = "模拟会话处于安全 / 游戏模式，AAP 通道已关闭";
                    return r;
                }
                return null;
            }
        }

        private AirPodsControlResult Ok(string msg)
        {
            AirPodsControlResult r = new AirPodsControlResult();
            r.Ok = true; r.Available = true; r.Connected = true; r.Mode = State.ListeningMode; r.Message = msg;
            Thread.Sleep(25);
            return r;
        }

        private AirPodsControlResult Fail(string msg)
        {
            AirPodsControlResult r = new AirPodsControlResult();
            r.Ok = false; r.Available = true; r.Connected = AapConnected; r.Mode = State.ListeningMode; r.Message = msg;
            return r;
        }

        public void ClaimConnection() { }

        public AirPodsControlResult ConnectAndRead(int timeoutMs)
        {
            AirPodsControlResult r = new AirPodsControlResult();
            r.Available = true; r.Connected = AapConnected; r.Ok = AapConnected;
            r.Mode = State.ListeningMode;
            r.Message = "模拟 H2 会话：AirPods Pro 2（USB-C）· 已读取设置与聆听模式（演示数据）";
            return r;
        }

        public AirPodsControlResult SetListeningMode(int mode, int timeoutMs)
        {
            AirPodsH2State st;
            AirPodsControlResult bad = Check(true, out st); if (bad != null) return bad;
            if (!AirPodsAapProtocol.IsValidMode(mode)) return Fail("无效的聆听模式");
            if ((mode == AirPodsAapProtocol.ModeAnc || mode == AirPodsAapProtocol.ModeTransparency) && !st.Caps.HasAnc) return Fail("该型号不支持主动降噪");
            if (mode == AirPodsAapProtocol.ModeAdaptive && !st.Caps.HasAdaptive) return Fail("该型号不支持自适应音频");
            lock (_sync) { _state.ListeningMode = mode; }
            return Ok("已切换为「" + AirPodsAapProtocol.ModeName(mode) + "」，耳机已回报确认（模拟）");
        }

        public AirPodsControlResult SetAdaptiveNoiseLevel(int level, int timeoutMs)
        {
            AirPodsH2State st;
            AirPodsControlResult bad = Check(true, out st); if (bad != null) return bad;
            if (!st.Caps.HasAdaptive) return Fail("该型号不支持自适应噪声等级（0x2E）");
            int v = level < 0 ? 0 : (level > 100 ? 100 : level);
            lock (_sync) _state.AdaptiveNoiseLevel = v;
            return Ok("自适应噪声等级已设为 " + v + "%（0x2E），耳机已回报确认（模拟）");
        }

        private AirPodsControlResult SetToggle(string name, int opcode, int kind, bool on,
            Func<AirPodsCapabilities, bool> supported)
        {
            AirPodsH2State st;
            AirPodsControlResult bad = Check(true, out st); if (bad != null) return bad;
            if (supported != null && !supported(st.Caps)) return Fail("该型号不支持「" + name + "」（0x" + opcode.ToString("X2") + "）");
            lock (_sync)
            {
                switch (kind)
                {
                    case 0: _state.ConversationAwareness = on ? 1 : 0; break;
                    case 1: _state.PersonalizedVolume = on ? 1 : 0; break;
                    case 2: _state.OneBudAnc = on ? 1 : 0; break;
                    case 3: _state.SwipeVolume = on ? 1 : 0; break;
                    case 4: _state.CaseSounds = on ? 1 : 0; break;
                }
            }
            return Ok(name + "已" + (on ? "开启" : "关闭") + "（0x" + opcode.ToString("X2") + "），耳机已回报确认（模拟）");
        }

        public AirPodsControlResult SetConversationAwareness(bool on, int timeoutMs)
        {
            return SetToggle("对话感知", 0x28, 0, on, delegate(AirPodsCapabilities c) { return c.HasConversationAwareness; });
        }

        public AirPodsControlResult SetPersonalizedVolume(bool on, int timeoutMs)
        {
            return SetToggle("个性化音量", 0x26, 1, on, delegate(AirPodsCapabilities c) { return c.HasPersonalizedVolume; });
        }

        public AirPodsControlResult SetOneBudAnc(bool on, int timeoutMs)
        {
            return SetToggle("单耳降噪", 0x1B, 2, on, delegate(AirPodsCapabilities c) { return c.HasAnc; });
        }

        public AirPodsControlResult SetSwipeVolume(bool on, int timeoutMs)
        {
            return SetToggle("滑动调音量", 0x25, 3, on, delegate(AirPodsCapabilities c) { return c.HasSwipeVolume; });
        }

        public AirPodsControlResult SetCaseSounds(bool on, int timeoutMs)
        {
            return SetToggle("充电盒提示音", 0x31, 4, on, delegate(AirPodsCapabilities c) { return c.HasCaseSpeaker; });
        }

        public AirPodsControlResult SetAllowOffMode(bool on, int timeoutMs)
        {
            AirPodsH2State st;
            AirPodsControlResult bad = Check(true, out st); if (bad != null) return bad;
            lock (_sync) _state.AllowOffMode = on ? 1 : 0;
            return Ok("允许在聆听模式中关闭降噪已" + (on ? "开启" : "关闭") + "（0x34）（模拟）");
        }

        public AirPodsControlResult SetMicMode(int mode, int timeoutMs)
        {
            AirPodsH2State st;
            AirPodsControlResult bad = Check(true, out st); if (bad != null) return bad;
            if (mode < AirPodsAapProtocol.MicAuto || mode > AirPodsAapProtocol.MicAlwaysLeft) return Fail("无效的麦克风侧参数");
            lock (_sync) _state.MicMode = mode;
            return Ok("麦克风已设为「" + AirPodsAapProtocol.MicName(mode) + "」（0x01），耳机已回报确认（模拟）");
        }

        public AirPodsControlResult SetClickSpeed(int speed, int timeoutMs)
        {
            AirPodsH2State st;
            AirPodsControlResult bad = Check(true, out st); if (bad != null) return bad;
            if (speed < AirPodsAapProtocol.ClickDefault || speed > AirPodsAapProtocol.ClickSlowest) return Fail("无效的连按速度参数");
            lock (_sync) _state.ClickSpeed = speed;
            return Ok("连按速度已设为「" + AirPodsAapProtocol.ClickSpeedName(speed) + "」（0x17），耳机已回报确认（模拟）");
        }

        public AirPodsControlResult SetHoldDuration(int duration, int timeoutMs)
        {
            AirPodsH2State st;
            AirPodsControlResult bad = Check(true, out st); if (bad != null) return bad;
            if (duration < AirPodsAapProtocol.HoldDefault || duration > AirPodsAapProtocol.HoldShortest) return Fail("无效的按住时长参数");
            lock (_sync) _state.HoldDuration = duration;
            return Ok("按住时长已设为「" + AirPodsAapProtocol.HoldDurationName(duration) + "」（0x18），耳机已回报确认（模拟）");
        }

        public AirPodsControlResult SetListeningModeCycle(int mask, int timeoutMs)
        {
            AirPodsH2State st;
            AirPodsControlResult bad = Check(true, out st); if (bad != null) return bad;
            int clean = mask & AirPodsAapProtocol.CycleAllMask;
            if (AirPodsAapProtocol.PopCount4(clean) < 2) return Fail("长按切换至少需要保留 2 种聆听模式（H2 协议要求）");
            lock (_sync) _state.CycleMask = clean;
            return Ok("长按切换的模式已设为「" + AirPodsAapProtocol.CycleMaskText(clean) + "」（0x1A），耳机已回报确认（模拟）");
        }

        public AirPodsControlResult SetToneVolume(int percent, int timeoutMs)
        {
            AirPodsH2State st;
            AirPodsControlResult bad = Check(true, out st); if (bad != null) return bad;
            int v = percent < 15 ? 15 : (percent > 100 ? 100 : percent);
            lock (_sync) _state.ToneVolume = v;
            return Ok("提示音音量已设为 " + v + "%（0x1F），耳机已回报确认（模拟）");
        }

        public AirPodsControlResult Rename(string name, int timeoutMs)
        {
            AirPodsH2State st;
            AirPodsControlResult bad = Check(true, out st); if (bad != null) return bad;
            string trimmed = (name ?? "").Trim();
            if (trimmed.Length == 0 || AirPodsAapProtocol.BuildRenameDevice(trimmed) == null)
                return Fail("名称无效：不能为空、包含控制字符，且 UTF-8 最多 60 字节（约 20 个汉字）");
            lock (_sync) _state.DeviceName = trimmed;
            return Ok("设备名称已写入耳机（0x001A）：" + trimmed + "（模拟）");
        }

        public AirPodsControlResult SetSafeMode(bool enabled, int timeoutMs)
        {
            lock (_sync) { _safe = enabled; }
            AirPodsControlResult r = Ok(enabled
                ? "已进入安全 / 游戏模式：AAP L2CAP 通道已关闭，仅保留 BLE 电量（模拟）"
                : "已退出安全 / 游戏模式：AAP 控制通道恢复（模拟）");
            r.Connected = AapConnected;
            return r;
        }

        public void Dispose() { }
    }

    internal static class AirPodsAapProtocolExt
    {
        // 占位：保留扩展点（实际逻辑均在 AirPodsAapProtocol）
    }
}