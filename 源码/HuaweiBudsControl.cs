using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace PeripheralBattery
{
    /// <summary>v18.38.4：耳机双设备连接列表中的一台已配对设备（来自 SPP 2B31 枚举）。</summary>
    public sealed class HuaweiDualDevice
    {
        public string Mac = "";        // 协议原始 6 字节十六进制（大写、无冒号）
        public string Name = "";
        public bool Connected;
        public bool Playing;
        public bool Preferred;
        public bool AutoConnect;

        public string MacColon
        {
            get
            {
                if (Mac == null || Mac.Length != 12) return Mac ?? "";
                StringBuilder sb = new StringBuilder(17);
                for (int i = 0; i < 12; i += 2)
                {
                    if (sb.Length > 0) sb.Append(':');
                    sb.Append(Mac.Substring(i, 2));
                }
                return sb.ToString();
            }
        }

        public HuaweiDualDevice Clone()
        {
            HuaweiDualDevice d = new HuaweiDualDevice();
            d.Mac = Mac; d.Name = Name;
            d.Connected = Connected; d.Playing = Playing;
            d.Preferred = Preferred; d.AutoConnect = AutoConnect;
            return d;
        }
    }

    /// <summary>v18.38.9：智慧音频官方 EQ 预设描述（内置 + FreeBuds Pro 2 扩展预设 200/201）。</summary>
    public sealed class HuaweiEqPresetInfo
    {
        public int Id;
        public string Title;
        public string Desc;
        public byte[] Curve; // null=内置预设（2B49 TLV1=id）；非空=扩展/自定义负载（2B49 TLV1..5）
        public bool Extended { get { return Curve != null; } }
    }

    public static class HuaweiEqCatalog
    {
        // 官方智慧音频 assets/eqextend/config_zaa7.json（FreeBuds Pro 2 / ZAA7）
        // eqType=200 古典交响、eqType=201 Hi-Fi 现场，10 段有符号字节曲线
        private static readonly byte[] SymphonyCurve = new byte[]
        {
            15, 15, 10, unchecked((byte)(sbyte)-5), 15, 25, 15, unchecked((byte)(sbyte)-5), 50, 45
        };
        private static readonly byte[] HifiCurve = new byte[]
        {
            unchecked((byte)(sbyte)-5), 20, 30, 10, 0, 0, unchecked((byte)(sbyte)-25), unchecked((byte)(sbyte)-10), 10, 0
        };

        public static bool IsPro2Model(string model)
        {
            return !string.IsNullOrEmpty(model) && model.IndexOf("FreeBuds Pro 2", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static HuaweiEqPresetInfo Create(int id)
        {
            HuaweiEqPresetInfo p = new HuaweiEqPresetInfo();
            p.Id = id;
            if (id == 0 || id == 1 || id == 5)
            {
                p.Title = "默认音效";
                p.Desc = id == 5 ? "与帝瓦雷联合调音 · 均衡耐听" : "均衡自然的原声表现";
            }
            else if (id == 2) { p.Title = "低音增强"; p.Desc = "更澎湃有力的低频音效"; }
            else if (id == 3) { p.Title = "高音增强"; p.Desc = "更层次分明的高频音效"; }
            else if (id == 9) { p.Title = "清晰人声"; p.Desc = "人声更清晰通透"; }
            else { p.Title = "音效 " + id; p.Desc = "耳机内置均衡器预设"; }
            return p;
        }

        public static List<HuaweiEqPresetInfo> BuildList(HuaweiBudsState s, string model)
        {
            List<HuaweiEqPresetInfo> list = new List<HuaweiEqPresetInfo>();
            if (s != null && s.EqAvailable != null)
            {
                for (int i = 0; i < s.EqAvailable.Count; i++)
                {
                    int id = s.EqAvailable[i];
                    if (id < 0 || id > 255) continue;
                    bool dup = false;
                    for (int j = 0; j < list.Count; j++) if (list[j].Id == id) { dup = true; break; }
                    if (!dup) list.Add(Create(id));
                }
            }
            if (list.Count == 0)
            {
                list.Add(Create(1));
                list.Add(Create(2));
                list.Add(Create(3));
            }
            if (IsPro2Model(model))
            {
                bool has200 = false, has201 = false;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Id == 200) has200 = true;
                    if (list[i].Id == 201) has201 = true;
                }
                if (!has200)
                    list.Add(new HuaweiEqPresetInfo { Id = 200, Title = "古典交响", Desc = "更华丽细腻的古典音效", Curve = SymphonyCurve });
                if (!has201)
                    list.Add(new HuaweiEqPresetInfo { Id = 201, Title = "Hi-Fi 现场", Desc = "更沉浸自然的现场感音效", Curve = HifiCurve });
            }
            return list;
        }

        public static HuaweiEqPresetInfo Find(HuaweiBudsState s, string model, int id)
        {
            List<HuaweiEqPresetInfo> list = BuildList(s, model);
            for (int i = 0; i < list.Count; i++) if (list[i].Id == id) return list[i];
            return id >= 0 && id <= 255 ? Create(id) : null;
        }
    }

    public sealed class HuaweiBudsState
    {
        public int Left = -1;
        public int Right = -1;
        public int Case = -1;
        public bool LeftCharging;
        public bool RightCharging;
        public bool CaseCharging;

        public int AncMode = 0;          // 0 关闭 / 1 降噪 / 2 透传
        public int AncCancelLevel = 0;   // 降噪：0 均衡 / 1 舒适 / 2 深度；透传：1 人声增强 / 2 标准透传
        public int EqPreset = -1;        // 设备返回的当前均衡器预设 ID（FreeBuds Pro 2 默认 5，可用 2/3/5/9 + 扩展 200/201）
        public List<int> EqAvailable = new List<int>(); // 2B4A TLV3 上报的可用内置预设 ID
        public int QualityPref = -1;     // 0 连接优先 / 1 音质优先 / -1 未支持
        public bool AutoPause = true;
        public int LongTapLeft = 10;     // -1 关闭 / 10 切换噪声控制
        public int LongTapRight = 10;
        public int NoiseCycleLeft = 1;   // 1..4
        public int NoiseCycleRight = 1;
        public int SwipeGesture = 0;     // -1 关闭 / 0 音量调节
        public string Model = "";
        public string Firmware = "";

        // v18.38.9：点按手势（2B93 读 / 2B92 写）。-2 未读取，-1 无操作，其余为官方动作码
        public bool TapSupported;
        public int TapCallSingle = -2;   // 通话单击：0 接听/挂断 / -1 无
        public int TapCallDouble = -2;   // 通话双击：1 拒接来电 / -1 无
        public int TapMusicSingle = -2;  // 音乐单击：2 播放/暂停 / -1 无
        public int TapMusicDouble = -2;  // 音乐双击：4 下一首 / -1 无
        public int TapMusicTriple = -2;  // 音乐三击：3 上一首 / -1 无

        // v18.38.9：游戏低延迟（2B6C）与语音提示语言（0C02 读 / 0C01 写）
        public bool LowLatencySupported;
        public bool LowLatency;
        public bool VoiceLangSupported;
        public string VoiceLangCurrent = "";
        public List<string> VoiceLangOptions = new List<string>();

        // v18.38.4：多设备连接（FreeBuds Pro 2 等支持 2B2E/2B2F/2B31/2B32/2B33 的型号）
        public int DualEnabled = -1;     // -1 未返回/不支持，0 关闭，1 开启
        public List<HuaweiDualDevice> DualDevices = new List<HuaweiDualDevice>();

        // v18.38.4：空间音频（2BB4 feature 0x18，仅当耳机真实返回该功能时启用）
        public bool SpatialSupported;
        public int SpatialMode = 0;      // 0 关闭 / 1 头部跟踪 / 2 固定
        public int SpatialEffect = 0;    // 0 默认 / 1 剧场 / 2 影院 / 3 音乐厅

        // v18.39.0：查找耳机（官方 FindMyDevice 本地响铃：2B5E 读能力/状态，2B5D 写响铃/停止）
        public bool FindSupported;
        public bool FindLeftRinging;
        public bool FindRightRinging;

        public bool HasBattery
        {
            get { return Left >= 0 || Right >= 0 || Case >= 0; }
        }

        public bool AnyCharging
        {
            get { return LeftCharging || RightCharging || CaseCharging; }
        }

        public int RepresentativePercent()
        {
            int best = -1;
            if (Left >= 0) best = Left;
            if (Right >= 0 && (best < 0 || Right < best)) best = Right;
            if (best < 0 && Case >= 0) best = Case;
            return best;
        }

        public string BatteryDetail()
        {
            List<string> parts = new List<string>();
            if (Left >= 0) parts.Add("左耳 " + Left + "%");
            if (Right >= 0) parts.Add("右耳 " + Right + "%");
            if (Case >= 0) parts.Add("充电盒 " + Case + "%");
            return string.Join(" · ", parts.ToArray());
        }

        public string AncLabel()
        {
            if (AncMode == 1)
            {
                if (AncCancelLevel == 1) return "降噪 · 舒适";
                if (AncCancelLevel == 2) return "降噪 · 深度";
                return "降噪 · 均衡";
            }
            if (AncMode == 2)
            {
                if (AncCancelLevel == 1) return "透传 · 人声增强";
                if (AncCancelLevel == 2) return "透传 · 标准";
                return "透传";
            }
            return "关闭";
        }

        public HuaweiBudsState Clone()
        {
            HuaweiBudsState s = new HuaweiBudsState();
            s.Left = Left; s.Right = Right; s.Case = Case;
            s.LeftCharging = LeftCharging; s.RightCharging = RightCharging; s.CaseCharging = CaseCharging;
            s.AncMode = AncMode; s.AncCancelLevel = AncCancelLevel;
            s.EqPreset = EqPreset;
            s.EqAvailable = new List<int>(EqAvailable ?? new List<int>());
            s.QualityPref = QualityPref;
            s.AutoPause = AutoPause;
            s.LongTapLeft = LongTapLeft; s.LongTapRight = LongTapRight;
            s.NoiseCycleLeft = NoiseCycleLeft; s.NoiseCycleRight = NoiseCycleRight;
            s.SwipeGesture = SwipeGesture;
            s.Model = Model; s.Firmware = Firmware;
            s.TapSupported = TapSupported;
            s.TapCallSingle = TapCallSingle; s.TapCallDouble = TapCallDouble;
            s.TapMusicSingle = TapMusicSingle; s.TapMusicDouble = TapMusicDouble; s.TapMusicTriple = TapMusicTriple;
            s.LowLatencySupported = LowLatencySupported; s.LowLatency = LowLatency;
            s.VoiceLangSupported = VoiceLangSupported; s.VoiceLangCurrent = VoiceLangCurrent;
            s.VoiceLangOptions = new List<string>(VoiceLangOptions ?? new List<string>());
            s.DualEnabled = DualEnabled;
            s.DualDevices = new List<HuaweiDualDevice>();
            for (int i = 0; i < DualDevices.Count; i++)
                s.DualDevices.Add(DualDevices[i].Clone());
            s.SpatialSupported = SpatialSupported;
            s.SpatialMode = SpatialMode; s.SpatialEffect = SpatialEffect;
            s.FindSupported = FindSupported;
            s.FindLeftRinging = FindLeftRinging; s.FindRightRinging = FindRightRinging;
            return s;
        }
    }

    public interface IHuaweiBudsSession : IDisposable
    {
        bool IsDemo { get; }
        string SourceLabel { get; }
        HuaweiBudsState ReadState();
        void SetAncMode(int mode);
        void SetAncLevel(int levelCode);
        void SetEqPreset(int preset);
        void SetQualityPref(int value);
        void SetAutoPause(bool on);
        void SetLongTap(bool rightEar, int action);
        void SetNoiseCycle(bool rightEar, int option);
        void SetSwipeGesture(int option);
        void SetTapGesture(int type, int scene, int action);
        void SetLowLatency(bool on);
        void SetVoiceLanguage(string code);
        void SetDualEnabled(bool on);
        void SetDualConnect(string mac, bool connect);
        void SetDualPreferred(string mac);
        void SetDualAutoConnect(string mac, bool on);
        void UnpairDualDevice(string mac);
        void SetSpatialMode(int mode);
        void SetSpatialEffect(int effect);
        void SetFindRinging(int side, bool ring);
        void StopFindRinging();
    }

    public sealed class BudsTlv
    {
        public int Type;
        public byte[] Value;

        public BudsTlv(int type, byte[] value)
        {
            Type = type;
            Value = value == null ? new byte[0] : value;
        }

        public static BudsTlv Empty(int type)
        {
            return new BudsTlv(type, new byte[0]);
        }

        public static BudsTlv Byte(int type, int value)
        {
            return new BudsTlv(type, new byte[] { unchecked((byte)value) });
        }

        public static BudsTlv SignedByte(int type, int value)
        {
            return new BudsTlv(type, new byte[] { unchecked((byte)(sbyte)value) });
        }
    }

    public sealed class BudsFrame
    {
        public byte Cmd0;
        public byte Cmd1;
        public Dictionary<int, byte[]> Params = new Dictionary<int, byte[]>();

        public byte[] Find(int type)
        {
            byte[] v;
            if (Params.TryGetValue(type, out v)) return v;
            return null;
        }
    }

    /// <summary>
    /// 华为 FreeBuds 系列（以 FreeBuds Pro 2 为目标）的 SPP 控制协议帧编解码与解析。
    /// 帧格式与命令号参考 OpenFreebuds（GPLv3，https://github.com/melianmiko/OpenFreebuds）
    /// 中的 openfreebuds/driver/huawei 实现，本文件为独立 C# 重写实现；
    /// 对外分发时请保留本说明与第三方开源声明。
    /// 帧结构：5A | len(2, big-endian, = body+1) | 00 | cmd(2) | TLV... | CRC16-XMODEM(2)
    /// </summary>
    public static class HuaweiBudsProtocol
    {
        public static ushort Crc16(byte[] data, int offset, int count)
        {
            ushort crc = 0;
            for (int i = 0; i < count; i++)
            {
                crc ^= (ushort)(data[offset + i] << 8);
                for (int bit = 0; bit < 8; bit++)
                {
                    if ((crc & 0x8000) != 0) crc = (ushort)((crc << 1) ^ 0x1021);
                    else crc = (ushort)(crc << 1);
                }
            }
            return crc;
        }

        public static byte[] BuildFrame(byte cmd0, byte cmd1, params BudsTlv[] tlvs)
        {
            List<byte> body = new List<byte>();
            body.Add(cmd0);
            body.Add(cmd1);
            if (tlvs != null)
            {
                for (int i = 0; i < tlvs.Length; i++)
                {
                    BudsTlv t = tlvs[i];
                    if (t == null) continue;
                    body.Add((byte)(t.Type & 0xFF));
                    body.Add((byte)(t.Value.Length & 0xFF));
                    body.AddRange(t.Value);
                }
            }
            int lenField = body.Count + 1;
            List<byte> frame = new List<byte>(body.Count + 6);
            frame.Add(0x5A);
            frame.Add((byte)((lenField >> 8) & 0xFF));
            frame.Add((byte)(lenField & 0xFF));
            frame.Add(0x00);
            frame.AddRange(body);
            byte[] tmp = frame.ToArray();
            ushort crc = Crc16(tmp, 0, tmp.Length);
            frame.Add((byte)(crc >> 8));
            frame.Add((byte)(crc & 0xFF));
            return frame.ToArray();
        }

        public static BudsTlv[] BuildReadTlvs(int[] paramTypes)
        {
            if (paramTypes == null) return new BudsTlv[0];
            BudsTlv[] tlvs = new BudsTlv[paramTypes.Length];
            for (int i = 0; i < paramTypes.Length; i++) tlvs[i] = BudsTlv.Empty(paramTypes[i]);
            return tlvs;
        }

        public static byte[] BuildRead(byte cmd0, byte cmd1, params int[] paramTypes)
        {
            return BuildFrame(cmd0, cmd1, BuildReadTlvs(paramTypes));
        }

        public static bool TryParseFrame(byte[] buf, int offset, int count, out BudsFrame frame)
        {
            frame = null;
            if (buf == null || count < 8 || offset < 0 || offset + count > buf.Length) return false;
            if (buf[offset] != 0x5A) return false;
            int len = (buf[offset + 1] << 8) | buf[offset + 2];
            if (len + 5 != count) return false;
            if (buf[offset + 3] != 0) return false;
            ushort crc = Crc16(buf, offset, count - 2);
            ushort got = (ushort)((buf[offset + count - 2] << 8) | buf[offset + count - 1]);
            if (crc != got) return false;

            BudsFrame f = new BudsFrame();
            f.Cmd0 = buf[offset + 4];
            f.Cmd1 = buf[offset + 5];
            int end = offset + count - 2;
            int pos = offset + 6;
            while (pos < end)
            {
                if (end - pos < 2) return false;
                int type = buf[pos++];
                int l = buf[pos++];
                if (l > end - pos) return false;
                byte[] val = new byte[l];
                if (l > 0) Array.Copy(buf, pos, val, 0, l);
                f.Params[type] = val;
                pos += l;
            }
            frame = f;
            return true;
        }

        private static string DecodeText(byte[] raw, int maxLen)
        {
            if (raw == null || raw.Length == 0) return "";
            int n = raw.Length;
            for (int i = 0; i < raw.Length; i++)
            {
                if (raw[i] == 0) { n = i; break; }
            }
            if (n <= 0) return "";
            string s;
            try { s = Encoding.UTF8.GetString(raw, 0, n); }
            catch { return ""; }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length && sb.Length < maxLen; i++)
            {
                char c = s[i];
                if (c == '\r' || c == '\n' || c == '\t') { sb.Append(' '); continue; }
                if (char.IsControl(c)) continue;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        public static bool ApplyBattery(HuaweiBudsState s, BudsFrame f)
        {
            if (s == null || f == null) return false;
            bool changed = false;
            byte[] p2 = f.Find(2);
            if (p2 != null && p2.Length == 3)
            {
                for (int i = 0; i < 3; i++)
                {
                    int v = p2[i];
                    if (v >= 1 && v <= 100) { if (i == 0) s.Left = v; else if (i == 1) s.Right = v; else s.Case = v; changed = true; }
                }
                changed = true;
            }
            byte[] p3 = f.Find(3);
            if (p3 != null && p3.Length >= 3)
            {
                s.LeftCharging = p3[0] == 1;
                s.RightCharging = p3[1] == 1;
                s.CaseCharging = p3[2] == 1;
                changed = true;
            }
            return changed;
        }

        public static bool ApplyAnc(HuaweiBudsState s, BudsFrame f)
        {
            byte[] p1 = f.Find(1);
            if (p1 == null || p1.Length < 2) return false;
            int level = p1[0];
            int mode = p1[1];
            if (mode >= 0 && mode <= 2) s.AncMode = mode;
            if (level >= 0 && level <= 2) s.AncCancelLevel = level;
            return true;
        }

        public static bool ApplyEq(HuaweiBudsState s, BudsFrame f)
        {
            if (s == null || f == null) return false;
            byte[] p2 = f.Find(2);
            bool any = false;
            if (p2 != null && p2.Length >= 1)
            {
                // v18.38.9：不再丢弃 5/9/200/201 等真实预设；设备返回什么就显示什么
                s.EqPreset = p2[0];
                any = true;
            }
            byte[] p3 = f.Find(3);
            if (p3 != null && p3.Length > 0)
            {
                List<int> list = new List<int>();
                for (int i = 0; i < p3.Length; i++)
                {
                    if (!list.Contains(p3[i])) list.Add(p3[i]);
                }
                if (list.Count > 0) { s.EqAvailable = list; any = true; }
            }
            return any;
        }

        public static bool ApplyInfo(HuaweiBudsState s, BudsFrame f)
        {
            bool any = false;
            byte[] fw = f.Find(7);
            if (fw != null && fw.Length > 0)
            {
                string t = DecodeText(fw, 28);
                if (t.Length > 0) { s.Firmware = t; any = true; }
            }
            byte[] model = f.Find(15);
            if (model != null && model.Length > 0)
            {
                string t = DecodeText(model, 36);
                if (t.Length > 0) { s.Model = t; any = true; }
            }
            return any;
        }

        private static int SignedValue(byte[] raw)
        {
            if (raw == null || raw.Length < 1) return 0;
            return (sbyte)raw[0];
        }

        public static bool ApplyLongTap(HuaweiBudsState s, BudsFrame f)
        {
            bool any = false;
            byte[] p1 = f.Find(1);
            byte[] p2 = f.Find(2);
            if (p1 != null && p1.Length == 1) { s.LongTapLeft = SignedValue(p1); any = true; }
            if (p2 != null && p2.Length == 1) { s.LongTapRight = SignedValue(p2); any = true; }
            return any;
        }

        public static bool ApplyLongTapAnc(HuaweiBudsState s, BudsFrame f)
        {
            bool any = false;
            byte[] p1 = f.Find(1);
            byte[] p2 = f.Find(2);
            if (p1 != null && p1.Length == 1) { int v = SignedValue(p1); if (v >= 1 && v <= 4) { s.NoiseCycleLeft = v; any = true; } }
            if (p2 != null && p2.Length == 1) { int v = SignedValue(p2); if (v >= 1 && v <= 4) { s.NoiseCycleRight = v; any = true; } }
            return any;
        }

        public static bool ApplySwipe(HuaweiBudsState s, BudsFrame f)
        {
            byte[] p1 = f.Find(1);
            if (p1 != null && p1.Length == 1) { s.SwipeGesture = SignedValue(p1); return true; }
            return false;
        }

        public static bool ApplyAutoPause(HuaweiBudsState s, BudsFrame f)
        {
            byte[] p1 = f.Find(1);
            if (p1 != null && p1.Length == 1) { s.AutoPause = p1[0] == 1; return true; }
            return false;
        }

        public static bool ApplyQuality(HuaweiBudsState s, BudsFrame f)
        {
            byte[] p2 = f.Find(2);
            if (p2 != null && p2.Length == 1 && (p2[0] == 0 || p2[0] == 1))
            {
                s.QualityPref = p2[0];
                return true;
            }
            return false;
        }

        // ───────── v18.38.9：点按手势（2B93/2B92）、游戏低延迟（2B6C）、语音提示语言（0C02/0C01）─────────

        public static bool IsValidTapAction(int type, int scene, int action)
        {
            if (type == 0 && scene == 1) return action == 0 || action == -1;
            if (type == 1 && scene == 1) return action == 1 || action == -1;
            if (type == 0 && scene == 2) return action == 2 || action == -1;
            if (type == 1 && scene == 2) return action == 4 || action == -1;
            if (type == 2 && scene == 2) return action == 3 || action == -1;
            return false;
        }

        public static int TapValue(HuaweiBudsState s, int type, int scene)
        {
            if (s == null) return -2;
            if (type == 0 && scene == 1) return s.TapCallSingle;
            if (type == 1 && scene == 1) return s.TapCallDouble;
            if (type == 0 && scene == 2) return s.TapMusicSingle;
            if (type == 1 && scene == 2) return s.TapMusicDouble;
            if (type == 2 && scene == 2) return s.TapMusicTriple;
            return -2;
        }

        public static bool ApplyTap(HuaweiBudsState s, BudsFrame f)
        {
            if (s == null || f == null) return false;
            byte[] p1 = f.Find(1);
            byte[] p2 = f.Find(2);
            byte[] p3 = f.Find(3);
            if (p1 == null || p1.Length < 1 || p2 == null || p2.Length < 1 || p3 == null || p3.Length < 1) return false;
            int type = p1[0];
            int scene = p2[0];
            int act = (sbyte)p3[0]; // 0xFF -> -1（无操作）
            if (type == 0 && scene == 1) s.TapCallSingle = act;
            else if (type == 1 && scene == 1) s.TapCallDouble = act;
            else if (type == 0 && scene == 2) s.TapMusicSingle = act;
            else if (type == 1 && scene == 2) s.TapMusicDouble = act;
            else if (type == 2 && scene == 2) s.TapMusicTriple = act;
            else return false;
            s.TapSupported = true;
            return true;
        }

        public static bool ApplyLowLatency(HuaweiBudsState s, BudsFrame f)
        {
            if (s == null || f == null) return false;
            byte[] p2 = f.Find(2);
            if (p2 == null || p2.Length < 1 || p2[0] > 1) return false;
            s.LowLatency = p2[0] == 1;
            s.LowLatencySupported = true;
            return true;
        }

        public static bool ApplyVoiceLanguage(HuaweiBudsState s, BudsFrame f)
        {
            if (s == null || f == null) return false;
            byte[] p3 = f.Find(3);
            if (p3 == null || p3.Length < 2) return false;
            string raw = DecodeText(p3, 160);
            string[] parts = raw.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> opts = new List<string>();
            for (int i = 0; i < parts.Length; i++)
            {
                string code = parts[i].Trim();
                if (code.Length > 0 && !opts.Contains(code)) opts.Add(code);
            }
            if (opts.Count == 0) return false;
            s.VoiceLangOptions = opts;
            s.VoiceLangSupported = true;
            s.VoiceLangCurrent = "";
            // 真机实测：0C02 的 TLV4 恒为 01，写 zh-CN / en-GB 均不变化，不能当作当前语言索引；设备不上报当前项
            return true;
        }

        public static bool IsAckSuccess(BudsFrame f)
        {
            if (f == null) return false;
            byte[] p = f.Find(127);
            if (p == null || p.Length < 4) return false;
            uint code = ((uint)p[0] << 24) | ((uint)p[1] << 16) | ((uint)p[2] << 8) | p[3];
            return code == 100000;
        }

        // ───────── v18.38.4：双设备连接（2B2F / 2B31）与空间音频（2BB4 feature 0x18）─────────

        internal static int BigEndianSigned(byte[] raw)
        {
            if (raw == null || raw.Length == 0 || raw.Length > 4) return -1;
            int v = 0;
            for (int i = 0; i < raw.Length; i++) v = (v << 8) | raw[i];
            if ((raw[0] & 0x80) != 0) v -= (1 << (raw.Length * 8));
            return v;
        }

        public static int DualDeviceCount(BudsFrame f)
        {
            if (f == null) return -1;
            return BigEndianSigned(f.Find(2));
        }

        public static int DualDeviceIndex(BudsFrame f)
        {
            if (f == null) return -1;
            return BigEndianSigned(f.Find(3));
        }

        public static bool ApplyDualEnabled(HuaweiBudsState s, BudsFrame f)
        {
            if (s == null || f == null) return false;
            byte[] p1 = f.Find(1);
            if (p1 == null || p1.Length < 1) return false;
            s.DualEnabled = p1[0] == 1 ? 1 : 0;
            return true;
        }

        public static bool ApplyDualDevice(HuaweiBudsState s, BudsFrame f)
        {
            if (s == null || f == null) return false;
            byte[] p4 = f.Find(4);
            if (p4 == null || p4.Length < 6) return false;
            byte[] p5 = f.Find(5);
            byte[] p7 = f.Find(7);
            byte[] p8 = f.Find(8);
            byte[] p9 = f.Find(9);

            HuaweiDualDevice d = new HuaweiDualDevice();
            StringBuilder mac = new StringBuilder(12);
            for (int i = 0; i < 6; i++) mac.Append(p4[i].ToString("X2"));
            d.Mac = mac.ToString();
            d.Name = p9 != null ? DecodeText(p9, 48) : "";
            if (d.Name.Length == 0) d.Name = "未知设备";
            int connState = (p5 != null && p5.Length >= 1) ? p5[0] : 0;
            d.Connected = connState > 0;
            d.Playing = connState == 9;
            d.Preferred = p7 != null && p7.Length >= 1 && p7[0] == 1;
            d.AutoConnect = p8 != null && p8.Length >= 1 && p8[0] == 1;
            s.DualDevices.Add(d);
            return true;
        }

        public static bool ApplySpatial(HuaweiBudsState s, BudsFrame f)
        {
            if (s == null || f == null) return false;
            byte[] p1 = f.Find(1);
            if (p1 == null || p1.Length != 1 || p1[0] != 24) return false;
            byte[] p2 = f.Find(2);
            byte[] p3 = f.Find(3);
            bool any = false;
            if (p2 != null && p2.Length == 1 && p2[0] <= 2)
            {
                s.SpatialMode = p2[0];
                any = true;
            }
            if (p3 != null && p3.Length == 1 && p3[0] <= 3)
            {
                s.SpatialEffect = p3[0];
                any = true;
            }
            if (any) s.SpatialSupported = true;
            return any;
        }

        /// <summary>v18.39.0：2B5E TLV3 为本地查找响铃能力（官方 T0 能力查询，FreeBuds Pro 2 实测返回 01）。</summary>
        public static bool ApplyFindCapability(HuaweiBudsState s, BudsFrame f)
        {
            if (s == null || f == null) return false;
            byte[] p3 = f.Find(3);
            if (p3 == null || p3.Length < 1) return false;
            s.FindSupported = p3[0] != 0;
            return true;
        }

        /// <summary>v18.39.0：2B5E TLV2 为 [side, state]，state=0 表示正在响铃，1 表示未响铃（官方 go() 语义）。</summary>
        public static bool ApplyFindState(HuaweiBudsState s, BudsFrame f)
        {
            if (s == null || f == null) return false;
            byte[] p2 = f.Find(2);
            if (p2 == null || p2.Length < 2) return false;
            int side = p2[0];
            bool ringing = p2[1] == 0;
            if (side == 0) { s.FindLeftRinging = ringing; s.FindSupported = true; return true; }
            if (side == 1) { s.FindRightRinging = ringing; s.FindSupported = true; return true; }
            return false;
        }

        /// <summary>v18.39.0：2B5D TLV2 回执为 [side, result]，result=0 表示耳机已接受指令。</summary>
        public static bool ApplyFindAck(BudsFrame f, int side)
        {
            if (f == null) return false;
            byte[] p2 = f.Find(2);
            if (p2 == null || p2.Length < 2) return false;
            return p2[0] == side && p2[1] == 0;
        }
    }

    /// <summary>真实设备会话：通过蓝牙经典 RFCOMM 连接 FreeBuds SPP 服务，保持连接供读取与写入复用。</summary>
    public sealed class HuaweiBudsSession : IHuaweiBudsSession
    {
        private const int AF_BTH = 32;
        private const int BTHPROTO_RFCOMM = 3;
        private static readonly Guid SppClassId = new Guid("00001101-0000-1000-8000-00805f9b34fb");

        private readonly ulong _address;
        private readonly string _displayName;
        private Socket _sock;
        private bool _connected;
        private bool _disposed;
        private readonly List<byte> _rx = new List<byte>();
        private int _lastAncMode;
        private string _voiceLangApplied = "";

        public bool IsDemo { get { return false; } }

        public string SourceLabel
        {
            get { return _connected ? "蓝牙 SPP · 华为 FreeBuds 控制通道" : "未连接"; }
        }

        public HuaweiBudsSession(ulong address, string displayName)
        {
            if (address == 0) throw new ArgumentException("蓝牙地址无效");
            _address = address;
            _displayName = string.IsNullOrEmpty(displayName) ? "华为 FreeBuds" : displayName;
        }

        private static long NowMs()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        private static SocketAddress BuildSockAddr(ulong address, bool byServiceUuid)
        {
            byte[] raw = new byte[30];
            raw[0] = (byte)(AF_BTH & 0xFF);
            raw[1] = (byte)((AF_BTH >> 8) & 0xFF);
            for (int i = 0; i < 8; i++) raw[2 + i] = (byte)((address >> (8 * i)) & 0xFF);
            if (byServiceUuid)
            {
                byte[] g = SppClassId.ToByteArray();
                Array.Copy(g, 0, raw, 10, 16);
                // port = 0，由系统按 serviceClassId 做 SDP 解析
            }
            else
            {
                // 直接 RFCOMM 通道 1（FreeBuds Pro 2 的 SPP 端口）
                raw[26] = 1;
                raw[27] = 0; raw[28] = 0; raw[29] = 0;
            }
            SocketAddress sa = new SocketAddress((AddressFamily)AF_BTH, 30);
            for (int i = 0; i < 30; i++) sa[i] = raw[i];
            return sa;
        }

        private sealed class BluetoothEndPoint : EndPoint
        {
            private readonly SocketAddress _address;
            public BluetoothEndPoint(SocketAddress address) { _address = address; }
            public override AddressFamily AddressFamily { get { return (AddressFamily)AF_BTH; } }
            public override SocketAddress Serialize() { return _address; }
            public override EndPoint Create(SocketAddress socketAddress) { return new BluetoothEndPoint(socketAddress); }
        }

        private static bool WaitWritable(Socket s, long deadline)
        {
            while (NowMs() < deadline)
            {
                try { if (s.Poll(60 * 1000, SelectMode.SelectWrite)) return true; }
                catch { return false; }
            }
            return false;
        }

        private static bool WaitReadable(Socket s, long deadline)
        {
            while (NowMs() < deadline)
            {
                try { if (s.Poll(50 * 1000, SelectMode.SelectRead)) return true; }
                catch { return false; }
            }
            return false;
        }

        private bool TryConnectOnce(bool byUuid, int timeoutMs)
        {
            Socket s = null;
            try
            {
                s = new Socket((AddressFamily)AF_BTH, SocketType.Stream, (ProtocolType)BTHPROTO_RFCOMM);
                s.Blocking = false;
                long deadline = NowMs() + timeoutMs;
                SocketAddress sa = BuildSockAddr(_address, byUuid);
                try { s.Connect(new BluetoothEndPoint(sa)); }
                catch (SocketException ex)
                {
                    if (ex.SocketErrorCode != SocketError.WouldBlock && ex.SocketErrorCode != SocketError.InProgress)
                    {
                        try { s.Close(); } catch { }
                        return false;
                    }
                }
                if (!WaitWritable(s, deadline)) { try { s.Close(); } catch { } return false; }
                int err;
                try { err = (int)s.GetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Error); }
                catch { try { s.Close(); } catch { }; return false; }
                if (err != 0) { try { s.Close(); } catch { }; return false; }
                _sock = s;
                _connected = true;
                _rx.Clear();
                return true;
            }
            catch
            {
                try { if (s != null) s.Close(); } catch { }
                return false;
            }
        }

        private void ConnectInternal()
        {
            CloseInternal();
            // 先按 SPP 服务 UUID 让系统做 SDP；失败则直接连 FreeBuds Pro 2 常用的 RFCOMM 通道 1
            if (TryConnectOnce(true, 2600)) return;
            if (TryConnectOnce(false, 2400)) return;
            throw new IOException("无法连接华为耳机的蓝牙 SPP 控制通道。\n请确认耳机已连接本机蓝牙、未休眠，并且没有其他软件占用连接。");
        }

        private void CloseInternal()
        {
            _connected = false;
            _rx.Clear();
            _voiceLangApplied = "";
            if (_sock != null)
            {
                try { _sock.Close(); } catch { }
                _sock = null;
            }
        }

        private void EnsureOpen()
        {
            if (_disposed) throw new ObjectDisposedException("HuaweiBudsSession");
            if (_sock != null && _connected) return;
            ConnectInternal();
        }

        private void SendAll(byte[] data)
        {
            int sent = 0;
            long deadline = NowMs() + 1400;
            while (sent < data.Length)
            {
                if (!WaitWritable(_sock, deadline)) throw new IOException("耳机写入超时");
                try
                {
                    int n = _sock.Send(data, sent, data.Length - sent, SocketFlags.None);
                    if (n <= 0) throw new IOException("耳机连接已断开");
                    sent += n;
                }
                catch (SocketException ex)
                {
                    if (ex.SocketErrorCode == SocketError.WouldBlock) continue;
                    throw new IOException("耳机连接已断开（" + ex.SocketErrorCode + "）");
                }
            }
        }

        private BudsFrame ReadFrameFromBuffer()
        {
            while (true)
            {
                while (_rx.Count > 0 && _rx[0] != 0x5A) _rx.RemoveAt(0);
                if (_rx.Count < 3) return null;
                int len = (_rx[1] << 8) | _rx[2];
                int total = len + 5;
                if (total < 8 || total > 4096)
                {
                    _rx.RemoveAt(0);
                    continue;
                }
                if (_rx.Count < total) return null;
                byte[] raw = _rx.GetRange(0, total).ToArray();
                _rx.RemoveRange(0, total);
                BudsFrame f;
                if (HuaweiBudsProtocol.TryParseFrame(raw, 0, total, out f)) return f;
            }
        }

        private BudsFrame ReadFrameUntil(long deadline)
        {
            byte[] tmp = new byte[2048];
            while (NowMs() < deadline)
            {
                BudsFrame f = ReadFrameFromBuffer();
                if (f != null) return f;
                if (!WaitReadable(_sock, deadline)) return null;
                int n;
                try { n = _sock.Receive(tmp, 0, tmp.Length, SocketFlags.None); }
                catch (SocketException ex)
                {
                    if (ex.SocketErrorCode == SocketError.WouldBlock) continue;
                    throw new IOException("耳机连接已断开（" + ex.SocketErrorCode + "）");
                }
                if (n <= 0) throw new IOException("耳机连接已断开");
                for (int i = 0; i < n; i++) _rx.Add(tmp[i]);
                if (_rx.Count > 8192) _rx.RemoveRange(0, _rx.Count - 4096);
            }
            return null;
        }

        private BudsFrame RequestCore(byte cmd0, byte cmd1, BudsTlv[] tlvs, int timeoutMs)
        {
            byte[] frame = HuaweiBudsProtocol.BuildFrame(cmd0, cmd1, tlvs);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    EnsureOpen();
                    SendAll(frame);
                    long deadline = NowMs() + timeoutMs;
                    while (NowMs() < deadline)
                    {
                        BudsFrame f = ReadFrameUntil(deadline);
                        if (f == null) return null;
                        if (f.Cmd0 == cmd0 && f.Cmd1 == cmd1) return f;
                        // 其他命令（如电量通知 / 手势通知）直接忽略
                    }
                    return null;
                }
                catch (Exception ex)
                {
                    bool retryable = ex is IOException || ex is SocketException;
                    CloseInternal();
                    if (!retryable || attempt > 0) throw;
                }
            }
            return null;
        }

        public HuaweiBudsState ReadState()
        {
            HuaweiBudsState s = new HuaweiBudsState();
            s.Model = _displayName;

            BudsFrame f = RequestCore(0x01, 0x08, HuaweiBudsProtocol.BuildReadTlvs(new int[] { 1, 2, 3 }), 1200);
            if (f != null) HuaweiBudsProtocol.ApplyBattery(s, f);

            f = RequestCore(0x2b, 0x2a, HuaweiBudsProtocol.BuildReadTlvs(new int[] { 1, 2 }), 700);
            if (f != null && HuaweiBudsProtocol.ApplyAnc(s, f)) _lastAncMode = s.AncMode;

            f = RequestCore(0x2b, 0x4a, HuaweiBudsProtocol.BuildReadTlvs(new int[] { 1, 2, 3, 4, 5, 6, 7, 8 }), 700);
            if (f != null) HuaweiBudsProtocol.ApplyEq(s, f);

            f = RequestCore(0x01, 0x07, HuaweiBudsProtocol.BuildReadTlvs(MakeRange(0, 32)), 750);
            if (f != null) HuaweiBudsProtocol.ApplyInfo(s, f);

            f = RequestCore(0x2b, 0x17, HuaweiBudsProtocol.BuildReadTlvs(new int[] { 1, 2 }), 650);
            if (f != null) HuaweiBudsProtocol.ApplyLongTap(s, f);

            f = RequestCore(0x2b, 0x19, HuaweiBudsProtocol.BuildReadTlvs(new int[] { 1, 2 }), 650);
            if (f != null) HuaweiBudsProtocol.ApplyLongTapAnc(s, f);

            f = RequestCore(0x2b, 0x1f, HuaweiBudsProtocol.BuildReadTlvs(new int[] { 1, 2 }), 650);
            if (f != null) HuaweiBudsProtocol.ApplySwipe(s, f);

            f = RequestCore(0x2b, 0x11, HuaweiBudsProtocol.BuildReadTlvs(new int[] { 1 }), 650);
            if (f != null) HuaweiBudsProtocol.ApplyAutoPause(s, f);

            f = RequestCore(0x2b, 0xa3, HuaweiBudsProtocol.BuildReadTlvs(new int[] { 1 }), 650);
            if (f != null) HuaweiBudsProtocol.ApplyQuality(s, f);

            // v18.38.9：官方智慧音频同款能力 —— 点按手势、游戏低延迟、语音提示语言
            ReadTapGestures(s);

            f = RequestCore(0x2b, 0x6c, new BudsTlv[] { BudsTlv.Empty(2) }, 550);
            if (f != null) HuaweiBudsProtocol.ApplyLowLatency(s, f);

            f = RequestCore(0x0c, 0x02, new BudsTlv[] { BudsTlv.Empty(1), BudsTlv.Empty(2) }, 550);
            if (f != null && HuaweiBudsProtocol.ApplyVoiceLanguage(s, f)
                && !string.IsNullOrEmpty(_voiceLangApplied) && s.VoiceLangOptions.Contains(_voiceLangApplied))
                s.VoiceLangCurrent = _voiceLangApplied; // 设备不上报当前项；保留本次已发送成功的选择供高亮

            // v18.38.4：多设备连接状态与已配对设备列表（2B2F / 2B31）；不支持时优雅降级
            s.DualDevices.Clear();
            f = RequestCore(0x2b, 0x2f, HuaweiBudsProtocol.BuildReadTlvs(new int[] { 1 }), 600);
            if (f != null) HuaweiBudsProtocol.ApplyDualEnabled(s, f);
            if (s.DualEnabled >= 0)
            {
                List<BudsFrame> list = RequestDualList(780);
                // 刚写入自动连接 / 首选等设置后，耳机可能短暂重排设备列表；空列表时稍等再取一次，避免页面误显示“未读取到设备”
                if (s.DualEnabled == 1 && list.Count == 0)
                {
                    Thread.Sleep(320);
                    list = RequestDualList(780);
                }
                for (int i = 0; i < list.Count; i++)
                    HuaweiBudsProtocol.ApplyDualDevice(s, list[i]);
            }

            // v18.38.4：空间音频（2BB4 feature 0x18）；只有耳机真实返回时才标记支持
            s.SpatialSupported = false;
            f = RequestSpatialCore(700);
            if (f != null) HuaweiBudsProtocol.ApplySpatial(s, f);

            // v18.39.0：查找耳机（官方 FindMyDevice 本地响铃）：先查能力，再逐耳回读响铃状态
            s.FindSupported = false; s.FindLeftRinging = false; s.FindRightRinging = false;
            f = RequestCore(0x2b, 0x5e, new BudsTlv[] { BudsTlv.Empty(3) }, 600);
            if (f != null) HuaweiBudsProtocol.ApplyFindCapability(s, f);
            if (s.FindSupported)
            {
                f = RequestCore(0x2b, 0x5e, new BudsTlv[] { new BudsTlv(1, new byte[] { 0 }) }, 550);
                if (f != null) HuaweiBudsProtocol.ApplyFindState(s, f);
                f = RequestCore(0x2b, 0x5e, new BudsTlv[] { new BudsTlv(1, new byte[] { 1 }) }, 550);
                if (f != null) HuaweiBudsProtocol.ApplyFindState(s, f);
            }

            if (s.QualityPref < 0) s.QualityPref = -1;
            return s;
        }

        /// <summary>v18.38.9：读取官方五项点按手势（通话单击/双击、音乐单击/双击/三击）；首项无回包则视为不支持。</summary>
        private void ReadTapGestures(HuaweiBudsState s)
        {
            int[,] map = new int[,] { { 0, 1 }, { 1, 1 }, { 0, 2 }, { 1, 2 }, { 2, 2 } };
            for (int i = 0; i < map.GetLength(0); i++)
            {
                int type = map[i, 0], scene = map[i, 1];
                BudsFrame f = RequestCore(0x2b, 0x93, new BudsTlv[] { BudsTlv.Byte(1, type), BudsTlv.Byte(2, scene) }, 550);
                if (f == null)
                {
                    if (i == 0) break;
                    continue;
                }
                HuaweiBudsProtocol.ApplyTap(s, f);
            }
        }

        private static byte[] MacToBytes(string mac)
        {
            if (string.IsNullOrEmpty(mac)) return null;
            string hex = mac.Replace(":", "").Replace("-", "").Trim();
            if (hex.Length != 12) return null;
            byte[] raw = new byte[6];
            for (int i = 0; i < 6; i++)
            {
                byte v;
                if (!byte.TryParse(hex.Substring(i * 2, 2), System.Globalization.NumberStyles.HexNumber, null, out v))
                    return null;
                raw[i] = v;
            }
            return raw;
        }

        /// <summary>发送 2B31 枚举并收集多条同命令回包，按 p2 总数提前结束，避免无谓等待。</summary>
        private List<BudsFrame> RequestDualList(int timeoutMs)
        {
            byte[] req = HuaweiBudsProtocol.BuildFrame(0x2b, 0x31, new BudsTlv[] { BudsTlv.Empty(1) });
            for (int attempt = 0; attempt < 2; attempt++)
            {
                SortedDictionary<int, BudsFrame> got = new SortedDictionary<int, BudsFrame>();
                try
                {
                    EnsureOpen();
                    SendAll(req);
                    long deadline = NowMs() + timeoutMs;
                    int total = -1;
                    while (NowMs() < deadline)
                    {
                        BudsFrame f = ReadFrameUntil(deadline);
                        if (f == null) break;
                        if (f.Cmd0 != 0x2b || f.Cmd1 != 0x31) continue;
                        byte[] mac = f.Find(4);
                        if (mac == null || mac.Length < 6) continue;
                        int totalNow = HuaweiBudsProtocol.DualDeviceCount(f);
                        if (totalNow >= 0) total = totalNow;
                        int idx = HuaweiBudsProtocol.DualDeviceIndex(f);
                        if (idx < 0 || idx > 64) idx = 1000 + got.Count;
                        if (!got.ContainsKey(idx)) got[idx] = f;
                        if (total == 0) break;
                        if (total > 0 && got.Count >= total) break;
                    }
                    List<BudsFrame> result = new List<BudsFrame>();
                    foreach (KeyValuePair<int, BudsFrame> kv in got) result.Add(kv.Value);
                    return result;
                }
                catch (Exception ex)
                {
                    bool retryable = ex is IOException || ex is SocketException;
                    CloseInternal();
                    if (!retryable || attempt > 0) throw;
                }
            }
            return new List<BudsFrame>();
        }

        private BudsFrame RequestSpatialCore(int timeoutMs)
        {
            return RequestCore(0x2b, 0xb4, new BudsTlv[]
            {
                BudsTlv.Byte(1, 24), BudsTlv.Empty(2), BudsTlv.Empty(3)
            }, timeoutMs);
        }

        private void SendDualExecute(int cmdId, string mac)
        {
            byte[] raw = MacToBytes(mac);
            if (raw == null) throw new ArgumentException("蓝牙地址无效");
            // 2B33 的参数类型就是动作码（1 连接 / 2 断开 / 3 解绑 / 4 开自动连接 / 5 关自动连接），值为 6 字节 MAC
            RequestCore(0x2b, 0x33, new BudsTlv[] { new BudsTlv(cmdId, raw) }, 420);
        }

        public void SetDualEnabled(bool on)
        {
            RequestCore(0x2b, 0x2e, new BudsTlv[] { BudsTlv.Byte(1, on ? 1 : 0) }, 600);
            BudsFrame f = RequestCore(0x2b, 0x2f, HuaweiBudsProtocol.BuildReadTlvs(new int[] { 1 }), 650);
            HuaweiBudsState chk = new HuaweiBudsState();
            if (f == null || !HuaweiBudsProtocol.ApplyDualEnabled(chk, f))
                throw new IOException("耳机未确认多设备连接设置");
            if (chk.DualEnabled != (on ? 1 : 0))
                throw new IOException("耳机没有接受多设备连接" + (on ? "开启" : "关闭"));
        }

        public void SetDualConnect(string mac, bool connect)
        {
            SendDualExecute(connect ? 1 : 2, mac);
        }

        public void SetDualPreferred(string mac)
        {
            byte[] raw = MacToBytes(mac);
            if (raw == null) throw new ArgumentException("蓝牙地址无效");
            RequestCore(0x2b, 0x32, new BudsTlv[] { new BudsTlv(1, raw) }, 420);
        }

        public void SetDualAutoConnect(string mac, bool on)
        {
            SendDualExecute(on ? 4 : 5, mac);
        }

        public void UnpairDualDevice(string mac)
        {
            SendDualExecute(3, mac);
        }

        public void SetSpatialMode(int mode)
        {
            if (mode < 0 || mode > 2) throw new ArgumentOutOfRangeException("mode");
            RequestCore(0x2b, 0xb4, new BudsTlv[]
            {
                BudsTlv.Byte(1, 24), BudsTlv.Byte(2, mode)
            }, 650);
            BudsFrame f = RequestSpatialCore(650);
            HuaweiBudsState chk = new HuaweiBudsState();
            if (f == null || !HuaweiBudsProtocol.ApplySpatial(chk, f) || !chk.SpatialSupported)
                throw new IOException("耳机未返回空间音频状态");
            if (chk.SpatialMode != mode)
                throw new IOException("耳机没有接受该空间音频模式");
        }

        public void SetSpatialEffect(int effect)
        {
            if (effect < 0 || effect > 3) throw new ArgumentOutOfRangeException("effect");
            RequestCore(0x2b, 0xb4, new BudsTlv[]
            {
                BudsTlv.Byte(1, 24), BudsTlv.Byte(3, effect)
            }, 650);
            BudsFrame f = RequestSpatialCore(650);
            HuaweiBudsState chk = new HuaweiBudsState();
            if (f == null || !HuaweiBudsProtocol.ApplySpatial(chk, f) || !chk.SpatialSupported)
                throw new IOException("耳机未返回空间音频状态");
            if (chk.SpatialEffect != effect)
                throw new IOException("耳机没有接受该空间音效场景");
        }

        // ───────── v18.39.0：查找耳机（官方本地响铃 2B5D / 2B5E）─────────

        private BudsFrame SendFindCommand(int side, bool ring, int timeoutMs)
        {
            return RequestCore(0x2b, 0x5d, new BudsTlv[]
            {
                new BudsTlv(1, new byte[] { (byte)side, (byte)(ring ? 0 : 1) })
            }, timeoutMs);
        }

        private bool TryReadFindState(int side, out bool ringing, int timeoutMs)
        {
            ringing = false;
            BudsFrame f = RequestCore(0x2b, 0x5e, new BudsTlv[]
            {
                new BudsTlv(1, new byte[] { (byte)side })
            }, timeoutMs);
            HuaweiBudsState chk = new HuaweiBudsState();
            if (f == null || !HuaweiBudsProtocol.ApplyFindState(chk, f)) return false;
            ringing = side == 0 ? chk.FindLeftRinging : chk.FindRightRinging;
            return true;
        }

        public void SetFindRinging(int side, bool ring)
        {
            if (side != 0 && side != 1) throw new ArgumentOutOfRangeException("side");
            string ear = side == 0 ? "左耳" : "右耳";
            BudsFrame ack = SendFindCommand(side, ring, 700);
            if (ack == null || !HuaweiBudsProtocol.ApplyFindAck(ack, side))
                throw new IOException("耳机未确认" + (ring ? "响铃" : "停止响铃") + "指令");
            bool stateKnown = false;
            bool state = false;
            for (int i = 0; i < 4; i++)
            {
                Thread.Sleep(i == 0 ? 80 : 160);
                if (TryReadFindState(side, out state, 550))
                {
                    stateKnown = true;
                    if (state == ring) return;
                }
            }
            if (!stateKnown)
                throw new IOException("已发送指令，但耳机未回读响铃状态");
            throw new IOException(ring ? ear + "未进入响铃状态，请确认耳机已连接并重试" : ear + "仍在响铃，请再点一次停止");
        }

        public void StopFindRinging()
        {
            // 两耳都发停止并回读确认；关闭页面 / 切页时会用 try/catch 兜底，不阻塞退出
            string err = "";
            for (int side = 0; side < 2; side++)
            {
                try
                {
                    SendFindCommand(side, false, 520);
                    bool st = false, known = false;
                    for (int i = 0; i < 3; i++)
                    {
                        Thread.Sleep(i == 0 ? 60 : 130);
                        if (TryReadFindState(side, out st, 480))
                        {
                            known = true;
                            if (!st) break;
                        }
                    }
                    if (known && st) err = (side == 0 ? "左耳" : "右耳") + "仍在响铃";
                }
                catch (Exception ex)
                {
                    if (err.Length == 0) err = ex.Message;
                }
            }
            if (err.Length > 0) throw new IOException(err);
        }

        private static int[] MakeRange(int start, int count)
        {
            int[] a = new int[count];
            for (int i = 0; i < count; i++) a[i] = start + i;
            return a;
        }

        public void SetAncMode(int mode)
        {
            int m = Math.Max(0, Math.Min(2, mode));
            byte[] data = new byte[] { (byte)m, (byte)(m == 0 ? 0x00 : 0xFF) };
            RequestCore(0x2b, 0x04, new BudsTlv[] { new BudsTlv(1, data) }, 650);
            _lastAncMode = m;
        }

        public void SetAncLevel(int levelCode)
        {
            int code = Math.Max(0, Math.Min(2, levelCode));
            byte[] data = new byte[] { (byte)_lastAncMode, (byte)code };
            RequestCore(0x2b, 0x04, new BudsTlv[] { new BudsTlv(1, data) }, 650);
        }

        public void SetEqPreset(int preset)
        {
            if (preset < 0 || preset > 255) throw new ArgumentOutOfRangeException("preset");
            HuaweiEqPresetInfo info = HuaweiEqCatalog.Find(null, _displayName, preset);
            if (info == null)
            {
                // 非 Pro 2 型号：允许写入耳机自己上报过的任意内置预设 ID
                info = new HuaweiEqPresetInfo { Id = preset, Title = "", Desc = "", Curve = null };
            }
            if (info.Curve != null)
            {
                // 官方 eqextend 扩展预设：2B49 TLV1=eqType，TLV2=10，TLV3=10 段有符号曲线，TLV4=十进制 eqType，TLV5=1
                RequestCore(0x2b, 0x49, new BudsTlv[]
                {
                    BudsTlv.Byte(1, info.Id),
                    BudsTlv.Byte(2, info.Curve.Length),
                    new BudsTlv(3, info.Curve),
                    new BudsTlv(4, Encoding.UTF8.GetBytes(info.Id.ToString())),
                    BudsTlv.Byte(5, 1)
                }, 900);
                Thread.Sleep(360);
            }
            else
            {
                RequestCore(0x2b, 0x49, new BudsTlv[] { BudsTlv.Byte(1, info.Id) }, 700);
                Thread.Sleep(240);
            }
            BudsFrame f = RequestCore(0x2b, 0x4a, HuaweiBudsProtocol.BuildReadTlvs(new int[] { 1, 2, 3, 8 }), 900);
            if (f == null) throw new IOException("耳机未返回均衡器状态");
            BudsFrame chkFrame = f;
            byte[] p2 = chkFrame.Find(2);
            int got = (p2 != null && p2.Length >= 1) ? p2[0] : -1;
            if (got != info.Id)
                throw new IOException("耳机未确认切换均衡器「" + info.Title + "」（当前返回 " + got + "）");
        }

        public void SetLowLatency(bool on)
        {
            RequestCore(0x2b, 0x6c, new BudsTlv[] { BudsTlv.Byte(1, on ? 1 : 0) }, 700);
            Thread.Sleep(900);
            BudsFrame f = RequestCore(0x2b, 0x6c, new BudsTlv[] { BudsTlv.Empty(2) }, 700);
            HuaweiBudsState chk = new HuaweiBudsState();
            if (f == null || !HuaweiBudsProtocol.ApplyLowLatency(chk, f))
                throw new IOException("耳机未返回游戏低延迟状态");
            if (chk.LowLatency != on)
                throw new IOException("耳机没有接受游戏低延迟" + (on ? "开启" : "关闭"));
        }

        public void SetTapGesture(int type, int scene, int action)
        {
            if (!HuaweiBudsProtocol.IsValidTapAction(type, scene, action))
                throw new ArgumentException("该点按手势不支持此动作");
            int raw = action < 0 ? 255 : action;
            RequestCore(0x2b, 0x92, new BudsTlv[]
            {
                BudsTlv.Byte(1, type), BudsTlv.Byte(2, scene), BudsTlv.Byte(3, raw), BudsTlv.Byte(4, raw)
            }, 700);
            Thread.Sleep(280);
            BudsFrame f = RequestCore(0x2b, 0x93, new BudsTlv[] { BudsTlv.Byte(1, type), BudsTlv.Byte(2, scene) }, 700);
            HuaweiBudsState chk = new HuaweiBudsState();
            if (f == null || !HuaweiBudsProtocol.ApplyTap(chk, f))
                throw new IOException("耳机未返回点按手势状态");
            if (HuaweiBudsProtocol.TapValue(chk, type, scene) != action)
                throw new IOException("耳机没有接受该点按动作");
        }

        public void SetVoiceLanguage(string code)
        {
            if (string.IsNullOrEmpty(code)) throw new ArgumentException("语音语言代码为空");
            byte[] raw = Encoding.UTF8.GetBytes(code);
            BudsFrame f = RequestCore(0x0c, 0x01, new BudsTlv[] { new BudsTlv(1, raw), BudsTlv.Byte(2, 1) }, 800);
            if (f == null) throw new IOException("耳机未响应语音提示语言切换");
            if (!HuaweiBudsProtocol.IsAckSuccess(f))
            {
                byte[] ec = f.Find(127);
                string err = (ec != null && ec.Length >= 4)
                    ? (((uint)ec[0] << 24) | ((uint)ec[1] << 16) | ((uint)ec[2] << 8) | ec[3]).ToString()
                    : "未知";
                throw new IOException("耳机拒绝了语音提示语言切换（错误码 " + err + "）");
            }
            Thread.Sleep(260);
            BudsFrame chkF = RequestCore(0x0c, 0x02, new BudsTlv[] { BudsTlv.Empty(1), BudsTlv.Empty(2) }, 700);
            HuaweiBudsState chk = new HuaweiBudsState();
            if (chkF == null || !HuaweiBudsProtocol.ApplyVoiceLanguage(chk, chkF) || !chk.VoiceLangOptions.Contains(code))
                throw new IOException("耳机未返回语音提示语言选项");
            // 真机实测设备不上报当前语言（TLV4 不随写入变化）；写入已被耳机 100000 成功确认，记录本次发送项
            _voiceLangApplied = code;
        }

        public void SetQualityPref(int value)
        {
            if (value != 0 && value != 1) return;
            RequestCore(0x2b, 0xa2, new BudsTlv[] { BudsTlv.Byte(1, value) }, 650);
        }

        public void SetAutoPause(bool on)
        {
            RequestCore(0x2b, 0x10, new BudsTlv[] { BudsTlv.Byte(1, on ? 1 : 0) }, 650);
        }

        public void SetLongTap(bool rightEar, int action)
        {
            RequestCore(0x2b, 0x16, new BudsTlv[] { BudsTlv.SignedByte(rightEar ? 2 : 1, action) }, 550);
        }

        public void SetNoiseCycle(bool rightEar, int option)
        {
            if (option < 1 || option > 4) return;
            RequestCore(0x2b, 0x18, new BudsTlv[] { BudsTlv.Byte(rightEar ? 2 : 1, option) }, 550);
        }

        public void SetSwipeGesture(int option)
        {
            if (option != -1 && option != 0) return;
            byte[] v = new byte[] { unchecked((byte)(sbyte)option) };
            RequestCore(0x2b, 0x1e, new BudsTlv[] { new BudsTlv(1, v), new BudsTlv(2, v) }, 650);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CloseInternal();
        }
    }

    /// <summary>演示会话：不访问蓝牙，用于 --demo-buds-settings 截图与验证界面。</summary>
    public sealed class HuaweiBudsDemoSession : IHuaweiBudsSession
    {
        private readonly HuaweiBudsState _state = new HuaweiBudsState();
        private bool _disposed;

        public bool IsDemo { get { return true; } }
        public string SourceLabel { get { return "演示设备（非真实读数）"; } }

        public HuaweiBudsDemoSession()
        {
            _state.Model = "HUAWEI FreeBuds Pro 2";
            _state.Firmware = "1.0.0.100";
            _state.Left = 82; _state.Right = 81; _state.Case = 90;
            _state.AncMode = 1;
            _state.AncCancelLevel = 0;
            _state.EqPreset = 5;
            _state.EqAvailable = new List<int>(new int[] { 2, 3, 5, 9 });
            _state.QualityPref = 1;
            _state.AutoPause = true;
            _state.LongTapLeft = 10;
            _state.LongTapRight = 10;
            _state.NoiseCycleLeft = 2;
            _state.NoiseCycleRight = 2;
            _state.SwipeGesture = 0;
            _state.TapSupported = true;
            _state.TapCallSingle = 0;
            _state.TapCallDouble = 1;
            _state.TapMusicSingle = 2;
            _state.TapMusicDouble = 4;
            _state.TapMusicTriple = 3;
            _state.LowLatencySupported = true;
            _state.LowLatency = false;
            _state.VoiceLangSupported = true;
            _state.VoiceLangOptions = new List<string>(new string[] { "zh-CN", "en-GB" });
            _state.VoiceLangCurrent = "zh-CN";
            _state.DualEnabled = 1;
            _state.DualDevices.Add(new HuaweiDualDevice
            {
                Mac = "A1B2C3D4E5F6", Name = "Mate 70 Pro", Connected = true, Playing = false,
                Preferred = true, AutoConnect = true
            });
            _state.DualDevices.Add(new HuaweiDualDevice
            {
                Mac = "B0C1D2E3F4A5", Name = "MatePad Pro", Connected = false, Playing = false,
                Preferred = false, AutoConnect = true
            });
            _state.SpatialSupported = true;
            _state.SpatialMode = 1;
            _state.SpatialEffect = 2;
            _state.FindSupported = true;
            _state.FindLeftRinging = false;
            _state.FindRightRinging = false;
        }

        public HuaweiBudsState ReadState()
        {
            Thread.Sleep(160);
            return _state.Clone();
        }

        public void SetAncMode(int mode)
        {
            Thread.Sleep(140);
            _state.AncMode = Math.Max(0, Math.Min(2, mode));
            _state.AncCancelLevel = _state.AncMode == 2 ? 2 : 0;
        }

        public void SetAncLevel(int levelCode)
        {
            Thread.Sleep(140);
            _state.AncCancelLevel = Math.Max(0, Math.Min(2, levelCode));
        }

        public void SetEqPreset(int preset)
        {
            Thread.Sleep(140);
            HuaweiEqPresetInfo info = HuaweiEqCatalog.Find(_state, _state.Model, preset);
            if (info != null) _state.EqPreset = preset;
        }

        public void SetLowLatency(bool on)
        {
            Thread.Sleep(140);
            if (_state.LowLatencySupported) _state.LowLatency = on;
        }

        public void SetTapGesture(int type, int scene, int action)
        {
            Thread.Sleep(140);
            if (!HuaweiBudsProtocol.IsValidTapAction(type, scene, action)) return;
            if (type == 0 && scene == 1) _state.TapCallSingle = action;
            else if (type == 1 && scene == 1) _state.TapCallDouble = action;
            else if (type == 0 && scene == 2) _state.TapMusicSingle = action;
            else if (type == 1 && scene == 2) _state.TapMusicDouble = action;
            else if (type == 2 && scene == 2) _state.TapMusicTriple = action;
        }

        public void SetVoiceLanguage(string code)
        {
            Thread.Sleep(140);
            if (_state.VoiceLangOptions != null && _state.VoiceLangOptions.Contains(code))
                _state.VoiceLangCurrent = code;
        }

        public void SetQualityPref(int value)
        {
            Thread.Sleep(140);
            if (value == 0 || value == 1) _state.QualityPref = value;
        }

        public void SetAutoPause(bool on)
        {
            Thread.Sleep(140);
            _state.AutoPause = on;
        }

        public void SetLongTap(bool rightEar, int action)
        {
            Thread.Sleep(140);
            if (rightEar) _state.LongTapRight = action; else _state.LongTapLeft = action;
        }

        public void SetNoiseCycle(bool rightEar, int option)
        {
            Thread.Sleep(140);
            if (option < 1 || option > 4) return;
            if (rightEar) _state.NoiseCycleRight = option; else _state.NoiseCycleLeft = option;
        }

        public void SetSwipeGesture(int option)
        {
            Thread.Sleep(140);
            if (option == -1 || option == 0) _state.SwipeGesture = option;
        }

        public void SetDualEnabled(bool on)
        {
            Thread.Sleep(140);
            _state.DualEnabled = on ? 1 : 0;
        }

        public void SetDualConnect(string mac, bool connect)
        {
            Thread.Sleep(120);
            for (int i = 0; i < _state.DualDevices.Count; i++)
            {
                if (!string.Equals(_state.DualDevices[i].Mac, mac, StringComparison.OrdinalIgnoreCase)) continue;
                _state.DualDevices[i].Connected = connect;
                if (!connect) _state.DualDevices[i].Playing = false;
            }
        }

        public void SetDualPreferred(string mac)
        {
            Thread.Sleep(120);
            for (int i = 0; i < _state.DualDevices.Count; i++)
                _state.DualDevices[i].Preferred = string.Equals(_state.DualDevices[i].Mac, mac, StringComparison.OrdinalIgnoreCase);
        }

        public void SetDualAutoConnect(string mac, bool on)
        {
            Thread.Sleep(120);
            for (int i = 0; i < _state.DualDevices.Count; i++)
                if (string.Equals(_state.DualDevices[i].Mac, mac, StringComparison.OrdinalIgnoreCase))
                    _state.DualDevices[i].AutoConnect = on;
        }

        public void UnpairDualDevice(string mac)
        {
            Thread.Sleep(120);
            for (int i = _state.DualDevices.Count - 1; i >= 0; i--)
                if (string.Equals(_state.DualDevices[i].Mac, mac, StringComparison.OrdinalIgnoreCase))
                    _state.DualDevices.RemoveAt(i);
        }

        public void SetSpatialMode(int mode)
        {
            Thread.Sleep(140);
            if (mode >= 0 && mode <= 2) _state.SpatialMode = mode;
        }

        public void SetSpatialEffect(int effect)
        {
            Thread.Sleep(140);
            if (effect >= 0 && effect <= 3) _state.SpatialEffect = effect;
        }

        public void SetFindRinging(int side, bool ring)
        {
            Thread.Sleep(180);
            if (side == 0) _state.FindLeftRinging = ring;
            else if (side == 1) _state.FindRightRinging = ring;
        }

        public void StopFindRinging()
        {
            Thread.Sleep(120);
            _state.FindLeftRinging = false;
            _state.FindRightRinging = false;
        }

        public void Dispose() { _disposed = true; }
    }
}