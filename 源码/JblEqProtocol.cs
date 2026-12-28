using System;
using System.Collections.Generic;
using System.Text;

namespace PeripheralBattery
{
    /// <summary>
    /// JBL Portable 6.9.33 的 SimpleEQ / Feedback Tone 官方协议（Flip 6 的 EQ_BALANCE_SUPPORT + FEEDBACK_SUPPORT）：
    /// 帧格式（BaseCommand.data()）：[0xAA][command][payloadLen][payload...]，无校验。
    ///
    /// SimpleEQ（对应 ReqSimpleEqCommand / SetSimpleEqCommand / SimpleEQSettings）：
    /// 读取：命令 108 (0x6C)，payload [0x00] → AA 6C 01 00；响应命令 109 (0x6D)。
    /// 响应 payload：scope、activeCategory，随后若干类别块 [categoryId, paramCount, (type,value)*]；
    ///   scope=2 对应官方界面档位数 2×scope+1 = 5 级（-2…0…+2，见 EQFragment.initStatus / EqualizerView.setLevel）。
    ///   参数 type：1=低音、2=中音、3=高音，value 为有符号 byte（官方 UI 范围 -2…+2）。
    ///   类别 1=官方默认，类别 -63 (0xC1)=自定义。
    /// 设置：命令 110 (0x6E)，payload=[categoryId][paramCount]+[(type,value)*]：
    ///   自定义 → AA 6E 08 C1 03 01 bass 02 mid 03 treble（value 按有符号 byte 写入）；
    ///   恢复默认 → AA 6E 02 01 00；成功回 ACK（命令 0，payload [0x6E, 0x00]），随后可用 108 回读。
    ///
    /// Feedback Tone（对应 ReqFeedbackToneCommand / SetFeedbackToneCommand）：
    /// 读取：命令 101 (0x65)，payload [] → AA 65 00；响应命令 102 (0x66)，payload [status]。
    /// 设置：命令 103 (0x67)，payload [0/1] → AA 67 01 01/00；成功回 ACK（命令 0，payload [0x67, 0x00]）。
    ///
    /// PartyBoost（Flip 6 走 JBL Portable 的旧链路命令，不是 Protocol4/Auracast）：
    /// 读取角色：RoleCheckCommand，命令 23 (0x17)，无 payload → AA 17 00；响应命令 22 (0x16)，payload [role]。
    /// 设置开关：SetLinkModeCommand，命令 106 (0x6A)，payload [linkMode]（0 关 / 1 开）→ AA 6A 01 00/01；
    ///   响应命令 107 (0x6B)，payload [role]（官方 LINK_MODE_STATUS，同时把设备角色设为该值）。
    /// 角色 DeviceRole（官方枚举 value）：-1 未知、0 NORMAL（PartyBoost 关）、1 MASTER（主机）、
    ///   2 SLAVE（从机）、3 STANDBY（待机）、101/102 TWS 主/从。
    /// </summary>
    public sealed class JblEqState
    {
        public const int Unset = -1000;

        public int Scope = -1;
        public int ActiveCategory = -1;
        public int Bass = Unset;
        public int Mid = Unset;
        public int Treble = Unset;
        public readonly List<int> Categories = new List<int>();
        public string RawHex = "";

        public bool HasAllBands { get { return Bass != Unset && Mid != Unset && Treble != Unset; } }
        public bool IsDefault { get { return ActiveCategory == 1; } }
        public bool IsCustom { get { return ActiveCategory == -63; } } // -63 (0xC1) 自定义
        /// <summary>官方 EQFragment 在自定义三频与默认值(0/0/0)完全相等时隐藏“恢复默认”按钮。</summary>
        public bool IsEffectivelyDefault
        {
            get { return ActiveCategory == 1 || (Bass == 0 && Mid == 0 && Treble == 0); }
        }
    }

    public static class JblEqProtocol
    {
        public const byte CmdRequestEq = 108;          // 0x6C
        public const byte CmdEqResponse = 109;         // 0x6D
        public const byte CmdSetEq = 110;              // 0x6E
        public const byte CmdReqFeedbackTone = 101;    // 0x65
        public const byte CmdFeedbackToneStatus = 102; // 0x66
        public const byte CmdSetFeedbackTone = 103;    // 0x67
        public const byte CmdRoleCheck = 23;           // 0x17
        public const byte CmdRoleResponse = 22;        // 0x16
        public const byte CmdSetLinkMode = 106;        // 0x6A
        public const byte CmdLinkModeStatus = 107;     // 0x6B
        public const int RoleUnknown = -1;
        public const int RoleNormal = 0;
        public const int RoleMaster = 1;
        public const int RoleSlave = 2;
        public const int RoleStandby = 3;
        public const int RoleTwsMaster = 101;
        public const int RoleTwsSlave = 102;
        public const byte CmdAck = 0;
        public const sbyte CategoryDefault = 1;
        public const sbyte CategoryCustom = -63;       // 0xC1
        public const int MinLevel = -2;
        public const int MaxLevel = 2;

        public static byte[] BuildRequestFrame()
        {
            return new byte[] { 0xAA, CmdRequestEq, 0x01, 0x00 };
        }

        /// <summary>旧版 0–100 数值帧（保留用于协议单元自检；实际 UI 与官方一致使用 -2…+2 有符号档位）。</summary>
        public static byte[] BuildCustomFrame(int bass, int mid, int treble)
        {
            return new byte[]
            {
                0xAA, CmdSetEq, 0x08, 0xC1, 0x03,
                0x01, (byte)ClampPercent(bass),
                0x02, (byte)ClampPercent(mid),
                0x03, (byte)ClampPercent(treble)
            };
        }

        /// <summary>
        /// 官方 JBL Portable 界面实际发送的自定义 EQ 帧：档位为有符号 byte（-2…+2）。
        /// 依据 EQFragment.handleProgress → setCurrentEQMode(int-to-byte) 与 EQFragment.initStatus（mScope*2+1）。
        /// </summary>
        public static byte[] BuildCustomLevelFrame(int bassLevel, int midLevel, int trebleLevel)
        {
            return new byte[]
            {
                0xAA, CmdSetEq, 0x08, 0xC1, 0x03,
                0x01, LevelToByte(bassLevel),
                0x02, LevelToByte(midLevel),
                0x03, LevelToByte(trebleLevel)
            };
        }

        public static byte[] BuildDefaultFrame()
        {
            return new byte[] { 0xAA, CmdSetEq, 0x02, 0x01, 0x00 };
        }

        public static byte[] BuildFeedbackToneRequestFrame()
        {
            return new byte[] { 0xAA, CmdReqFeedbackTone, 0x00 };
        }

        public static byte[] BuildFeedbackToneSetFrame(bool on)
        {
            return new byte[] { 0xAA, CmdSetFeedbackTone, 0x01, (byte)(on ? 0x01 : 0x00) };
        }

        /// <summary>官方 RoleCheckCommand：命令 23，无 payload（BaseCommand.data 输出 AA 17 00）。</summary>
        public static byte[] BuildRoleCheckFrame()
        {
            return new byte[] { 0xAA, CmdRoleCheck, 0x00 };
        }

        /// <summary>官方 SetLinkModeCommand：命令 106，payload [linkMode]（0 关闭 / 1 开启 PartyBoost）。</summary>
        public static byte[] BuildLinkModeFrame(bool on)
        {
            return new byte[] { 0xAA, CmdSetLinkMode, 0x01, (byte)(on ? 0x01 : 0x00) };
        }

        /// <summary>PartyBoost 状态判定：角色为 MASTER / SLAVE / STANDBY 视为已开启；NORMAL 为关闭。</summary>
        public static bool IsPartyBoostOn(int role)
        {
            return role == RoleMaster || role == RoleSlave || role == RoleStandby;
        }

        /// <summary>该角色是否可直接用于 PartyBoost 开关判断（Flip 6 等便携音响的 0–3）。</summary>
        public static bool IsPartyRoleToggleable(int role)
        {
            return role == RoleNormal || role == RoleMaster || role == RoleSlave || role == RoleStandby;
        }

        public static bool MatchesPartyTarget(bool on, int role)
        {
            return on ? IsPartyBoostOn(role) : role == RoleNormal;
        }

        public static string RoleName(int role)
        {
            switch (role)
            {
                case RoleNormal: return "普通模式";
                case RoleMaster: return "PartyBoost 主机（Master）";
                case RoleSlave: return "PartyBoost 从机（Slave）";
                case RoleStandby: return "PartyBoost 待机（Standby）";
                case RoleTwsMaster: return "TWS 主机";
                case RoleTwsSlave: return "TWS 从机";
                case RoleUnknown: return "未知角色";
                default: return "未读取";
            }
        }

        public static string RoleSummary(int role)
        {
            switch (role)
            {
                case RoleNormal: return "未开启 · 普通模式";
                case RoleMaster: return "已开启 · 主机（Master）";
                case RoleSlave: return "已开启 · 从机（Slave）";
                case RoleStandby: return "已开启 · 待机（Standby）";
                case RoleTwsMaster: return "TWS 主机（非 PartyBoost）";
                case RoleTwsSlave: return "TWS 从机（非 PartyBoost）";
                case RoleUnknown: return "状态未知";
                default: return "尚未读取";
            }
        }

        public static int ClampPercent(int v)
        {
            if (v < 0) return 0;
            if (v > 100) return 100;
            return v;
        }

        public static int ClampLevel(int v)
        {
            if (v < MinLevel) return MinLevel;
            if (v > MaxLevel) return MaxLevel;
            return v;
        }

        public static byte LevelToByte(int v)
        {
            return unchecked((byte)(sbyte)ClampLevel(v));
        }

        public static int ByteToLevel(byte v)
        {
            return (int)(sbyte)v;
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

        /// <summary>在通知累积缓冲中查找并解析 109 EQ 状态帧；允许跨 GATT 分包。</summary>
        public static bool TryParseResponse(byte[] data, out JblEqState state)
        {
            state = null;
            if (data == null || data.Length < 5) return false;
            int pos = 0;
            while (pos + 3 <= data.Length)
            {
                if (data[pos] != 0xAA || data[pos + 1] != CmdEqResponse) { pos++; continue; }
                int len = data[pos + 2];
                if (len < 2 || len > 128) { pos++; continue; }
                int start = pos + 3;
                if (start + len > data.Length) break; // 分包未收全，等待下一次通知
                JblEqState st = ParseEqPayload(data, start, len);
                if (st != null)
                {
                    st.RawHex = ToHex(Slice(data, pos, len + 3));
                    state = st;
                    return true;
                }
                pos = start + len;
            }
            return false;
        }

        private static JblEqState ParseEqPayload(byte[] data, int offset, int len)
        {
            // 对应 ReqSimpleEqCommand.parseEQPayload：
            // payload[0]=scope，payload[1]=activeCategory，之后循环 [categoryId, count, (type,value)*]。
            int scope = data[offset];
            int active = (sbyte)data[offset + 1]; // 类别 -63 (0xC1) 为自定义，必须按有符号 byte 解释
            JblEqState st = new JblEqState();
            st.Scope = scope;
            st.ActiveCategory = active;
            int p = offset + 2;
            int end = offset + len;
            while (p + 1 < end)
            {
                int cat = (sbyte)data[p++];
                int count = data[p++];
                st.Categories.Add(cat);
                for (int i = 0; i < count && p + 1 < end; i++)
                {
                    int type = data[p];
                    int val = (int)(sbyte)data[p + 1]; // 官方档位值是有符号 byte（-2…+2）
                    p += 2;
                    if (cat != active) continue;
                    if (type == 1) st.Bass = val;
                    else if (type == 2) st.Mid = val;
                    else if (type == 3) st.Treble = val;
                }
            }
            if (st.Bass == JblEqState.Unset && st.Mid == JblEqState.Unset && st.Treble == JblEqState.Unset)
                return null;
            return st;
        }

        /// <summary>解析 Feedback Tone 状态帧：AA 66 01 status。</summary>
        public static bool TryParseFeedbackTone(byte[] data, out int status)
        {
            status = -1;
            if (data == null || data.Length < 4) return false;
            int pos = 0;
            while (pos + 3 <= data.Length)
            {
                if (data[pos] != 0xAA || data[pos + 1] != CmdFeedbackToneStatus) { pos++; continue; }
                int len = data[pos + 2];
                int start = pos + 3;
                if (len < 1 || start + len > data.Length) { pos++; continue; }
                status = data[start] != 0 ? 1 : 0;
                return true;
            }
            return false;
        }

        /// <summary>解析 RoleCheck 响应帧：AA 16 01 role（命令 22）。</summary>
        public static bool TryParseRole(byte[] data, out int role)
        {
            return TryParseStatusByte(data, CmdRoleResponse, out role);
        }

        /// <summary>解析 SetLinkMode 响应帧：AA 6B 01 role（命令 107，LINK_MODE_STATUS）。</summary>
        public static bool TryParseLinkModeStatus(byte[] data, out int role)
        {
            return TryParseStatusByte(data, CmdLinkModeStatus, out role);
        }

        private static bool TryParseStatusByte(byte[] data, byte command, out int value)
        {
            value = RoleUnknown;
            if (data == null || data.Length < 4) return false;
            int pos = 0;
            while (pos + 3 <= data.Length)
            {
                if (data[pos] != 0xAA || data[pos + 1] != command) { pos++; continue; }
                int len = data[pos + 2];
                int start = pos + 3;
                if (len != 1) { pos++; continue; }
                if (start + len > data.Length) return false; // 分包未收全
                value = (int)(sbyte)data[start];
                return true;
            }
            return false;
        }

        /// <summary>在缓冲中查找任意命令的 ACK：AA 00 02 cmd 00。</summary>
        public static bool TryParseAckFor(byte[] data, byte setCommand)
        {
            if (data == null || data.Length < 4) return false;
            int pos = 0;
            while (pos + 3 <= data.Length)
            {
                if (data[pos] != 0xAA || data[pos + 1] != CmdAck) { pos++; continue; }
                int len = data[pos + 2];
                int start = pos + 3;
                if (len < 1 || start + len > data.Length) { pos++; continue; }
                if (data[start] == setCommand && (len == 1 || data[start + 1] == 0x00)) return true;
                pos = start + len;
            }
            return false;
        }

        /// <summary>解析设置命令的 ACK（命令 0，payload 以 0x6E 开头且状态为 0）。</summary>
        public static bool TryParseAck(byte[] data)
        {
            return TryParseAckFor(data, CmdSetEq);
        }

        private static byte[] Slice(byte[] data, int start, int len)
        {
            byte[] r = new byte[len];
            Array.Copy(data, start, r, 0, len);
            return r;
        }

        public static string LevelText(int v)
        {
            if (v == JblEqState.Unset) return "--";
            if (v > 0) return "+" + v.ToString();
            return v.ToString();
        }

        public static string StatusText(JblEqState st)
        {
            if (st == null) return "";
            string mode = st.IsDefault ? "官方默认音效" : (st.ActiveCategory == -63 ? "自定义均衡器" : ("类别 " + st.ActiveCategory));
            return "当前：" + mode + " · 低音 " + LevelText(st.Bass) + " / 中音 " + LevelText(st.Mid) + " / 高音 " + LevelText(st.Treble);
        }
    }

    /// <summary>
    /// Flip 6 可写入的“音乐模式”定义：取自 JBL Headphones 5.38.2 官方 APK 的
    /// assets/standard_preset_eq.json（10 段增益），按低频 32/64/125/250Hz、中频 500/1k/2kHz、
    /// 高频 4k/8k/16kHz 分别取平均后除以 1.5 四舍五入并钳制到 Flip 6 SimpleEQ 的 -2…+2 五档。
    /// 硬件仅支持三频五档，不能把官方 10 段数值原样写入；这里只做真实可写入的折算。
    /// </summary>
    public sealed class JblEqPreset
    {
        public readonly string Key;
        public readonly string Name;
        public readonly string Curve;
        public readonly int Bass;
        public readonly int Mid;
        public readonly int Treble;
        public readonly bool IsDefault;

        public JblEqPreset(string key, string name, string curve, int bass, int mid, int treble, bool isDefault)
        {
            Key = key;
            Name = name;
            Curve = curve;
            Bass = bass;
            Mid = mid;
            Treble = treble;
            IsDefault = isDefault;
        }

        public string LevelsText
        {
            get { return JblEqProtocol.LevelText(Bass) + " / " + JblEqProtocol.LevelText(Mid) + " / " + JblEqProtocol.LevelText(Treble); }
        }
    }

    public static class JblEqPresets
    {
        public static readonly JblEqPreset[] Official = new JblEqPreset[]
        {
            new JblEqPreset("standard", "标准", "官方默认", 0, 0, 0, true),
            new JblEqPreset("pop", "流行", "POP", 1, 1, 0, false),
            new JblEqPreset("rock", "摇滚", "ROCK", 2, 0, 2, false),
            new JblEqPreset("jazz", "爵士", "JAZZ", 2, -1, 2, false),
            new JblEqPreset("vocal", "人声", "VOCAL", -1, 2, 0, false),
            new JblEqPreset("bass", "低音", "BASS", 2, 0, 0, false),
            new JblEqPreset("extreme_bass", "极限低音", "EXTREME BASS", 2, 0, 1, false),
            new JblEqPreset("classical", "古典", "CLASSICAL", -2, 0, 0, false),
            new JblEqPreset("electronic", "电子", "ELECTRONIC", 0, 1, 0, false),
            new JblEqPreset("movie", "电影", "MOVIE", -1, 0, 0, false),
            new JblEqPreset("gaming", "游戏", "GAMING", -2, 0, 2, false),
            new JblEqPreset("relax", "放松", "RELAX", -2, -1, -2, false)
        };

        public static JblEqPreset Find(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            for (int i = 0; i < Official.Length; i++)
            {
                if (string.Equals(Official[i].Key, key, StringComparison.OrdinalIgnoreCase)) return Official[i];
            }
            return null;
        }

        /// <summary>把设备回读状态对应到官方音乐模式；自定义三频若刚好等于某预设也视为匹配，全零视为标准。</summary>
        public static JblEqPreset MatchOfficial(JblEqState st)
        {
            if (st == null || !st.HasAllBands) return null;
            if (st.IsEffectivelyDefault) return Official[0];
            for (int i = 1; i < Official.Length; i++)
            {
                JblEqPreset p = Official[i];
                if (p.Bass == st.Bass && p.Mid == st.Mid && p.Treble == st.Treble) return p;
            }
            return null;
        }
    }
}