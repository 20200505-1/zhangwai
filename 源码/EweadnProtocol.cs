using System;
using System.Collections.Generic;

namespace PeripheralBattery
{
    /// <summary>前行者 X87 2.4G 接收器（0C45:FEFE）经厂商通道 FF60:0061 使用 EWEADN hub 网页驱动的 xd 协议（32 字节包）。</summary>
    public static class EweadnProtocol
    {
        public const ushort Vid = 0x0C45;
        public const ushort Pid = 0xFEFE;
        public const int PayloadLen = 32;
        public const int ChunkLen = 24;
        public const byte ReportOk = 0x55;
        public const byte ReportReq = 0xAA;

        public const byte CmdDone = 0;
        public const byte CmdReset = 15;
        public const byte CmdDeviceInfo = 16;
        public const byte CmdKeyboard = 17;
        public const byte CmdKeys = 18;
        public const byte CmdLed = 19;
        public const byte CmdColors = 20;
        public const byte CmdMacro = 21;
        public const byte CmdFnKeys = 22;
        public const byte CmdRt = 23;
        public const byte CmdDks = 24;
        public const byte CmdDefFn = 28;

        public const byte CmdWriteKeyboard = 33;
        public const byte CmdWriteKeys = 34;
        public const byte CmdWriteLed = 35;

        public const int KeysLen = 512;

        public static EweadnModelInfo ModelFor(int vendorNo, int productNo)
        {
            EweadnModelInfo m = new EweadnModelInfo();
            m.VendorNo = vendorNo;
            m.ProductNo = productNo;
            m.Name = "前行者 X87 键盘";
            m.HeartEffect = true;
            m.Fighting87 = true;
            m.Supported = true;
            if (vendorNo != 2)
            {
                m.Name = "EWEADN 外设";
                m.Supported = false;
                return m;
            }
            switch (productNo)
            {
                case 5:
                    m.Name = "前行者 X87 键盘";
                    m.HeartEffect = true;
                    break;
                case 10:
                    m.Name = "前行者 X87 键盘（2.4G 接收器）";
                    m.HeartEffect = false;
                    break;
                case 3:
                case 7:
                case 17:
                    m.Name = "前行者 87 系列键盘（2.4G 接收器）";
                    m.HeartEffect = false;
                    break;
                case 11:
                case 26:
                    m.Name = "前行者 87 系列键盘（2.4G 接收器）";
                    m.HeartEffect = false;
                    break;
                default:
                    m.Name = "EWEADN 2.4G 键盘";
                    m.HeartEffect = false;
                    m.Supported = false;
                    break;
            }
            return m;
        }

        public static string FirmwareText(byte versionByte, byte major)
        {
            int hi = (versionByte & 240) >> 4;
            int lo = versionByte & 15;
            return major + "." + (hi * 10 + lo).ToString("00");
        }
    }

    public sealed class EweadnModelInfo
    {
        public int VendorNo;
        public int ProductNo;
        public string Name;
        public bool HeartEffect;
        public bool Fighting87;
        public bool Supported;
    }

    public sealed class EweadnEffectDef
    {
        public int Id;
        public string Name;
        public bool HasColor;
        public bool HasSpeed;
        public bool HasDirection;
        public bool FromUpper;
        public bool IsGear;

        public EweadnEffectDef(int id, string name, bool hasColor, bool hasSpeed, bool hasDirection, bool fromUpper, bool isGear)
        {
            Id = id; Name = name; HasColor = hasColor; HasSpeed = hasSpeed; HasDirection = hasDirection; FromUpper = fromUpper; IsGear = isGear;
        }
    }

    public static class EweadnEffects
    {
        public static List<EweadnEffectDef> ForModel(EweadnModelInfo model)
        {
            List<EweadnEffectDef> list = new List<EweadnEffectDef>();
            list.Add(new EweadnEffectDef(0x01, "静态恒亮", true, false, false, false, false));
            list.Add(new EweadnEffectDef(0x02, "单点亮", true, true, false, false, false));
            list.Add(new EweadnEffectDef(0x03, "单熄灭", true, true, false, false, false));
            list.Add(new EweadnEffectDef(0x04, "繁星点点", true, true, false, false, false));
            list.Add(new EweadnEffectDef(0x05, "漫天飞雪", true, true, false, false, false));
            list.Add(new EweadnEffectDef(0x06, "百花争艳", false, true, false, false, false));
            list.Add(new EweadnEffectDef(0x07, "动态呼吸", true, true, false, false, false));
            list.Add(new EweadnEffectDef(0x08, "光谱循环", false, true, false, false, false));
            list.Add(new EweadnEffectDef(0x09, "彩泉涌动", true, true, false, false, false));
            list.Add(new EweadnEffectDef(0x0A, "多彩纵横", true, true, true, true, false));
            list.Add(new EweadnEffectDef(0x0B, "随波逐流", true, true, true, false, false));
            list.Add(new EweadnEffectDef(0x0C, "峰回路转", true, true, true, false, false));
            list.Add(new EweadnEffectDef(0x0D, "一触即发", true, true, false, false, false));
            list.Add(new EweadnEffectDef(0x0E, "一石二鸟", true, true, false, false, false));
            list.Add(new EweadnEffectDef(0x0F, "涟漪扩散", true, true, false, false, false));
            list.Add(new EweadnEffectDef(0x10, "川流不息", true, true, true, false, false));
            list.Add(new EweadnEffectDef(0x11, "重峦叠嶂", true, true, false, false, false));
            list.Add(new EweadnEffectDef(0x12, "斜风细雨", true, true, true, false, false));
            list.Add(new EweadnEffectDef(0x13, "来回穿梭", true, true, false, false, false));
            list.Add(new EweadnEffectDef(0x80, "自定义灯光", true, false, false, false, false));
            if (model == null || model.HeartEffect)
                list.Add(new EweadnEffectDef(254, "心动时刻", true, true, false, false, true));
            return list;
        }

        public static EweadnEffectDef Find(List<EweadnEffectDef> list, int id)
        {
            for (int i = 0; i < list.Count; i++) if (list[i].Id == id) return list[i];
            return null;
        }
    }

    public sealed class EweadnLighting
    {
        public int Mode;
        public int R, G, B;
        public int SubR, SubG, SubB;
        public bool Colorful;
        public int Brightness;
        public int Speed;
        public int Direction;
        public int GearMode;

        public static EweadnLighting FromBytes(byte[] b)
        {
            EweadnLighting l = new EweadnLighting();
            if (b == null || b.Length < 16) { l.Mode = 1; l.R = l.G = l.B = 255; l.Brightness = 5; l.Speed = 3; l.Colorful = true; return l; }
            l.Mode = b[0];
            l.R = b[1]; l.G = b[2]; l.B = b[3];
            l.SubR = b[5]; l.SubG = b[6]; l.SubB = b[7];
            l.Colorful = b[8] != 0;
            l.Brightness = b[9]; l.Speed = b[10]; l.Direction = b[11]; l.GearMode = b[12];
            if (l.Brightness < 1) l.Brightness = 1; if (l.Brightness > 5) l.Brightness = 5;
            if (l.Speed < 1) l.Speed = 1; if (l.Speed > 5) l.Speed = 5;
            return l;
        }

        public byte[] ToBytes()
        {
            byte[] b = new byte[16];
            b[0] = (byte)(Mode & 0xFF);
            b[1] = (byte)Clamp255(R); b[2] = (byte)Clamp255(G); b[3] = (byte)Clamp255(B);
            b[4] = 255;
            b[5] = (byte)Clamp255(SubR); b[6] = (byte)Clamp255(SubG); b[7] = (byte)Clamp255(SubB);
            b[8] = (byte)(Colorful ? 1 : 0);
            b[9] = (byte)Math.Max(1, Math.Min(5, Brightness));
            b[10] = (byte)Math.Max(1, Math.Min(5, Speed));
            b[11] = (byte)(Direction != 0 ? 1 : 0);
            b[12] = (byte)Math.Max(0, Math.Min(3, GearMode));
            b[13] = 0;
            b[14] = 0xAA; b[15] = 0x55;
            return b;
        }

        public EweadnLighting Clone()
        {
            EweadnLighting l = new EweadnLighting();
            l.Mode = Mode; l.R = R; l.G = G; l.B = B; l.SubR = SubR; l.SubG = SubG; l.SubB = SubB;
            l.Colorful = Colorful; l.Brightness = Brightness; l.Speed = Speed; l.Direction = Direction; l.GearMode = GearMode;
            return l;
        }

        public bool SameAs(EweadnLighting o)
        {
            if (o == null) return false;
            return Mode == o.Mode && R == o.R && G == o.G && B == o.B && SubR == o.SubR && SubG == o.SubG && SubB == o.SubB
                && Colorful == o.Colorful && Brightness == o.Brightness && Speed == o.Speed && Direction == o.Direction && GearMode == o.GearMode;
        }

        private static int Clamp255(int v) { return v < 0 ? 0 : (v > 255 ? 255 : v); }
    }

    public sealed class EweadnKeyDef
    {
        public int Value;
        public int DefaultHid;
        public string Cap;
        public string Full;
        public float X, Y, W, H;
        public bool IsFn;
    }

    public sealed class EweadnKeyChoice
    {
        public string Category;
        public string Label;
        public int Hid;
        public int Consumer;
        public bool IsMedia;

        public EweadnKeyChoice(string cat, string label, int hid, int consumer, bool isMedia)
        {
            Category = cat; Label = label; Hid = hid; Consumer = consumer; IsMedia = isMedia;
        }
    }

    public static class EweadnLayout
    {
        private static readonly object _sync = new object();
        private static List<EweadnKeyDef> _keys;
        private static Dictionary<int, string> _hidNames;
        private static Dictionary<int, int> _keyDefaultHid;

        public static List<EweadnKeyDef> Keys
        {
            get
            {
                lock (_sync)
                {
                    if (_keys == null) Build();
                    return _keys;
                }
            }
        }

        public static Dictionary<int, int> DefaultHidByValue
        {
            get
            {
                lock (_sync)
                {
                    if (_keys == null) Build();
                    return _keyDefaultHid;
                }
            }
        }

        private static void K(List<EweadnKeyDef> list, int row, float x, float w, int value, int hid, string cap)
        {
            EweadnKeyDef k = new EweadnKeyDef();
            k.Value = value; k.DefaultHid = hid; k.Cap = cap; k.X = x; k.Y = row; k.W = w; k.H = 1f;
            k.Full = FullNameFor(hid);
            if (hid == 175) { k.IsFn = true; k.Full = "Fn 功能键"; }
            list.Add(k);
        }

        private static void Build()
        {
            List<EweadnKeyDef> list = new List<EweadnKeyDef>();
            // Row 0：Esc + F1–F12 + 功能三键
            K(list, 0, 0f, 1f, 0, 0x29, "Esc");
            K(list, 0, 2f, 1f, 1, 0x3A, "F1");
            K(list, 0, 3f, 1f, 2, 0x3B, "F2");
            K(list, 0, 4f, 1f, 3, 0x3C, "F3");
            K(list, 0, 5f, 1f, 4, 0x3D, "F4");
            K(list, 0, 6.5f, 1f, 5, 0x3E, "F5");
            K(list, 0, 7.5f, 1f, 6, 0x3F, "F6");
            K(list, 0, 8.5f, 1f, 7, 0x40, "F7");
            K(list, 0, 9.5f, 1f, 8, 0x41, "F8");
            K(list, 0, 11f, 1f, 9, 0x42, "F9");
            K(list, 0, 12f, 1f, 10, 0x43, "F10");
            K(list, 0, 13f, 1f, 11, 0x44, "F11");
            K(list, 0, 14f, 1f, 12, 0x45, "F12");
            K(list, 0, 15.25f, 1f, 99, 0x46, "PrtSc");
            K(list, 0, 16.25f, 1f, 100, 0x47, "ScrLk");
            K(list, 0, 17.25f, 1f, 102, 0x48, "Pause");

            // Row 1：数字行 + Ins/Home/PgUp
            K(list, 1, 0f, 1f, 16, 0x35, "~");
            K(list, 1, 1f, 1f, 17, 0x1E, "1");
            K(list, 1, 2f, 1f, 18, 0x1F, "2");
            K(list, 1, 3f, 1f, 19, 0x20, "3");
            K(list, 1, 4f, 1f, 20, 0x21, "4");
            K(list, 1, 5f, 1f, 21, 0x22, "5");
            K(list, 1, 6f, 1f, 22, 0x23, "6");
            K(list, 1, 7f, 1f, 23, 0x24, "7");
            K(list, 1, 8f, 1f, 24, 0x25, "8");
            K(list, 1, 9f, 1f, 25, 0x26, "9");
            K(list, 1, 10f, 1f, 26, 0x27, "0");
            K(list, 1, 11f, 1f, 27, 0x2D, "-");
            K(list, 1, 12f, 1f, 28, 0x2E, "=");
            K(list, 1, 13f, 2f, 92, 0x2A, "Bksp");
            K(list, 1, 15.25f, 1f, 103, 0x49, "Ins");
            K(list, 1, 16.25f, 1f, 104, 0x4A, "Home");
            K(list, 1, 17.25f, 1f, 105, 0x4B, "PgUp");

            // Row 2：Tab + QWERTY + Del/End/PgDn
            K(list, 2, 0f, 1.5f, 32, 0x2B, "Tab");
            K(list, 2, 1.5f, 1f, 33, 0x14, "Q");
            K(list, 2, 2.5f, 1f, 34, 0x1A, "W");
            K(list, 2, 3.5f, 1f, 35, 0x08, "E");
            K(list, 2, 4.5f, 1f, 36, 0x15, "R");
            K(list, 2, 5.5f, 1f, 37, 0x17, "T");
            K(list, 2, 6.5f, 1f, 38, 0x1C, "Y");
            K(list, 2, 7.5f, 1f, 39, 0x18, "U");
            K(list, 2, 8.5f, 1f, 40, 0x0C, "I");
            K(list, 2, 9.5f, 1f, 41, 0x12, "O");
            K(list, 2, 10.5f, 1f, 42, 0x13, "P");
            K(list, 2, 11.5f, 1f, 43, 0x2F, "[");
            K(list, 2, 12.5f, 1f, 44, 0x30, "]");
            K(list, 2, 13.5f, 1.5f, 60, 0x31, "\\");
            K(list, 2, 15.25f, 1f, 106, 0x4C, "Del");
            K(list, 2, 16.25f, 1f, 107, 0x4D, "End");
            K(list, 2, 17.25f, 1f, 108, 0x4E, "PgDn");

            // Row 3：Caps + ASDF + Enter
            K(list, 3, 0f, 1.75f, 48, 0x39, "Caps");
            K(list, 3, 1.75f, 1f, 49, 0x04, "A");
            K(list, 3, 2.75f, 1f, 50, 0x16, "S");
            K(list, 3, 3.75f, 1f, 51, 0x07, "D");
            K(list, 3, 4.75f, 1f, 52, 0x09, "F");
            K(list, 3, 5.75f, 1f, 53, 0x0A, "G");
            K(list, 3, 6.75f, 1f, 54, 0x0B, "H");
            K(list, 3, 7.75f, 1f, 55, 0x0D, "J");
            K(list, 3, 8.75f, 1f, 56, 0x0E, "K");
            K(list, 3, 9.75f, 1f, 57, 0x0F, "L");
            K(list, 3, 10.75f, 1f, 58, 0x33, ";");
            K(list, 3, 11.75f, 1f, 59, 0x34, "'");
            K(list, 3, 12.75f, 2.25f, 76, 0x28, "Enter");

            // Row 4：Shift + ZXCV + ↑
            K(list, 4, 0f, 2.25f, 64, 0xE1, "Shift");
            K(list, 4, 2.25f, 1f, 65, 0x1D, "Z");
            K(list, 4, 3.25f, 1f, 66, 0x1B, "X");
            K(list, 4, 4.25f, 1f, 67, 0x06, "C");
            K(list, 4, 5.25f, 1f, 68, 0x19, "V");
            K(list, 4, 6.25f, 1f, 69, 0x05, "B");
            K(list, 4, 7.25f, 1f, 70, 0x11, "N");
            K(list, 4, 8.25f, 1f, 71, 0x10, "M");
            K(list, 4, 9.25f, 1f, 72, 0x36, ",");
            K(list, 4, 10.25f, 1f, 73, 0x37, ".");
            K(list, 4, 11.25f, 1f, 74, 0x38, "/");
            K(list, 4, 12.25f, 2.75f, 75, 0xE5, "Shift");
            K(list, 4, 16.25f, 1f, 90, 0x52, "↑");

            // Row 5：底行 + ←↓→
            K(list, 5, 0f, 1.25f, 80, 0xE0, "Ctrl");
            K(list, 5, 1.25f, 1.25f, 81, 0xE3, "Win");
            K(list, 5, 2.5f, 1.25f, 82, 0xE2, "Alt");
            K(list, 5, 3.75f, 6.25f, 83, 0x2C, "空格");
            K(list, 5, 10f, 1.25f, 84, 0xE6, "Alt");
            K(list, 5, 11.25f, 1.25f, 85, 175, "Fn");
            K(list, 5, 12.5f, 1.25f, 86, 0x65, "Menu");
            K(list, 5, 13.75f, 1.25f, 87, 0xE4, "Ctrl");
            K(list, 5, 15.25f, 1f, 88, 0x50, "←");
            K(list, 5, 16.25f, 1f, 89, 0x51, "↓");
            K(list, 5, 17.25f, 1f, 91, 0x4F, "→");

            Dictionary<int, int> defMap = new Dictionary<int, int>();
            for (int i = 0; i < list.Count; i++) defMap[list[i].Value] = list[i].DefaultHid;
            _keyDefaultHid = defMap;
            _keys = list;
            _hidNames = BuildHidNames();
        }

        public static EweadnKeyDef KeyByValue(int value)
        {
            List<EweadnKeyDef> ks = Keys;
            for (int i = 0; i < ks.Count; i++) if (ks[i].Value == value) return ks[i];
            return null;
        }

        public static EweadnKeyDef KeyByHid(int hid)
        {
            List<EweadnKeyDef> ks = Keys;
            for (int i = 0; i < ks.Count; i++) if (ks[i].DefaultHid == hid) return ks[i];
            return null;
        }

        private static string FullNameFor(int hid)
        {
            Dictionary<int, string> d = BuildHidNames();
            string s;
            if (d.TryGetValue(hid, out s)) return s;
            return "键 0x" + hid.ToString("X2");
        }

        private static Dictionary<int, string> BuildHidNames()
        {
            Dictionary<int, string> d = new Dictionary<int, string>();
            string[] letters = { "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z" };
            for (int i = 0; i < letters.Length; i++) d[0x04 + i] = letters[i];
            string[] digits = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0" };
            for (int i = 0; i < digits.Length; i++) d[0x1E + i] = digits[i];
            d[0x28] = "Enter"; d[0x29] = "Esc"; d[0x2A] = "Backspace"; d[0x2B] = "Tab"; d[0x2C] = "Space";
            d[0x2D] = "-"; d[0x2E] = "="; d[0x2F] = "["; d[0x30] = "]"; d[0x31] = "\\"; d[0x32] = "非美键盘 \\";
            d[0x33] = ";"; d[0x34] = "'"; d[0x35] = "`"; d[0x36] = ","; d[0x37] = "."; d[0x38] = "/"; d[0x39] = "CapsLock";
            for (int i = 0; i < 12; i++) d[0x3A + i] = "F" + (i + 1);
            d[0x46] = "PrintScreen"; d[0x47] = "ScrollLock"; d[0x48] = "Pause";
            d[0x49] = "Insert"; d[0x4A] = "Home"; d[0x4B] = "PageUp"; d[0x4C] = "Delete"; d[0x4D] = "End"; d[0x4E] = "PageDown";
            d[0x4F] = "→"; d[0x50] = "←"; d[0x51] = "↓"; d[0x52] = "↑";
            d[0x53] = "NumLock"; d[0x54] = "小键盘 /"; d[0x55] = "小键盘 *"; d[0x56] = "小键盘 -"; d[0x57] = "小键盘 +"; d[0x58] = "小键盘 Enter";
            for (int i = 1; i <= 9; i++) d[0x58 + i] = "小键盘 " + i;
            d[0x62] = "小键盘 0"; d[0x63] = "小键盘 ."; d[0x64] = "非美键盘 \\"; d[0x65] = "Menu"; d[0x66] = "电源键"; d[0x67] = "小键盘 =";
            d[0xE0] = "左 Ctrl"; d[0xE1] = "左 Shift"; d[0xE2] = "左 Alt"; d[0xE3] = "左 Win";
            d[0xE4] = "右 Ctrl"; d[0xE5] = "右 Shift"; d[0xE6] = "右 Alt"; d[0xE7] = "右 Win";
            d[175] = "Fn 功能键";
            return d;
        }

        public static string NameForHid(int hid)
        {
            lock (_sync) { if (_hidNames == null) Build(); string s; if (_hidNames.TryGetValue(hid, out s)) return s; }
            return "键 0x" + hid.ToString("X2");
        }

        public static string NameForConsumer(int usage)
        {
            switch (usage)
            {
                case 0xE9: return "音量 +";
                case 0xEA: return "音量 -";
                case 0xE2: return "静音";
                case 0x192: return "计算器";
                case 0xCD: return "播放 / 暂停";
                case 0xB5: return "下一曲";
                case 0xB6: return "上一曲";
                case 0xB7: return "停止播放";
            }
            return "多媒体键 0x" + usage.ToString("X3");
        }

        public static List<EweadnKeyChoice> BuildChoices()
        {
            List<EweadnKeyChoice> list = new List<EweadnKeyChoice>();
            // 常用
            list.Add(new EweadnKeyChoice("常用", "Esc", 0x29, 0, false));
            list.Add(new EweadnKeyChoice("常用", "Tab", 0x2B, 0, false));
            list.Add(new EweadnKeyChoice("常用", "Caps", 0x39, 0, false));
            list.Add(new EweadnKeyChoice("常用", "空格", 0x2C, 0, false));
            list.Add(new EweadnKeyChoice("常用", "Enter", 0x28, 0, false));
            list.Add(new EweadnKeyChoice("常用", "Bksp", 0x2A, 0, false));
            list.Add(new EweadnKeyChoice("常用", "Del", 0x4C, 0, false));
            list.Add(new EweadnKeyChoice("常用", "Ins", 0x49, 0, false));
            list.Add(new EweadnKeyChoice("常用", "Home", 0x4A, 0, false));
            list.Add(new EweadnKeyChoice("常用", "End", 0x4D, 0, false));
            list.Add(new EweadnKeyChoice("常用", "PgUp", 0x4B, 0, false));
            list.Add(new EweadnKeyChoice("常用", "PgDn", 0x4E, 0, false));
            list.Add(new EweadnKeyChoice("常用", "↑", 0x52, 0, false));
            list.Add(new EweadnKeyChoice("常用", "↓", 0x51, 0, false));
            list.Add(new EweadnKeyChoice("常用", "←", 0x50, 0, false));
            list.Add(new EweadnKeyChoice("常用", "→", 0x4F, 0, false));
            list.Add(new EweadnKeyChoice("常用", "~", 0x35, 0, false));
            list.Add(new EweadnKeyChoice("常用", "-", 0x2D, 0, false));
            list.Add(new EweadnKeyChoice("常用", "=", 0x2E, 0, false));
            list.Add(new EweadnKeyChoice("常用", "[", 0x2F, 0, false));
            list.Add(new EweadnKeyChoice("常用", "]", 0x30, 0, false));
            list.Add(new EweadnKeyChoice("常用", "\\", 0x31, 0, false));
            list.Add(new EweadnKeyChoice("常用", ";", 0x33, 0, false));
            list.Add(new EweadnKeyChoice("常用", "'", 0x34, 0, false));
            list.Add(new EweadnKeyChoice("常用", ",", 0x36, 0, false));
            list.Add(new EweadnKeyChoice("常用", ".", 0x37, 0, false));
            list.Add(new EweadnKeyChoice("常用", "/", 0x38, 0, false));
            // 字母
            string[] letters = { "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z" };
            for (int i = 0; i < letters.Length; i++) list.Add(new EweadnKeyChoice("字母", letters[i], 0x04 + i, 0, false));
            // 数字与功能键
            string[] digits = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0" };
            for (int i = 0; i < digits.Length; i++) list.Add(new EweadnKeyChoice("数字", digits[i], 0x1E + i, 0, false));
            for (int i = 0; i < 12; i++) list.Add(new EweadnKeyChoice("数字", "F" + (i + 1), 0x3A + i, 0, false));
            // 功能键
            list.Add(new EweadnKeyChoice("功能", "左 Ctrl", 0xE0, 0, false));
            list.Add(new EweadnKeyChoice("功能", "左 Shift", 0xE1, 0, false));
            list.Add(new EweadnKeyChoice("功能", "左 Alt", 0xE2, 0, false));
            list.Add(new EweadnKeyChoice("功能", "左 Win", 0xE3, 0, false));
            list.Add(new EweadnKeyChoice("功能", "右 Ctrl", 0xE4, 0, false));
            list.Add(new EweadnKeyChoice("功能", "右 Shift", 0xE5, 0, false));
            list.Add(new EweadnKeyChoice("功能", "右 Alt", 0xE6, 0, false));
            list.Add(new EweadnKeyChoice("功能", "右 Win", 0xE7, 0, false));
            list.Add(new EweadnKeyChoice("功能", "PrtSc", 0x46, 0, false));
            list.Add(new EweadnKeyChoice("功能", "ScrLk", 0x47, 0, false));
            list.Add(new EweadnKeyChoice("功能", "Pause", 0x48, 0, false));
            list.Add(new EweadnKeyChoice("功能", "Menu", 0x65, 0, false));
            // 媒体
            list.Add(new EweadnKeyChoice("媒体", "音量 +", 0, 0xE9, true));
            list.Add(new EweadnKeyChoice("媒体", "音量 -", 0, 0xEA, true));
            list.Add(new EweadnKeyChoice("媒体", "静音", 0, 0xE2, true));
            list.Add(new EweadnKeyChoice("媒体", "计算器", 0, 0x192, true));
            list.Add(new EweadnKeyChoice("媒体", "播放/暂停", 0, 0xCD, true));
            list.Add(new EweadnKeyChoice("媒体", "下一曲", 0, 0xB5, true));
            list.Add(new EweadnKeyChoice("媒体", "上一曲", 0, 0xB6, true));
            return list;
        }
    }

    public sealed class EweadnSocdBinding
    {
        public int KeyValue;
        public int Mode;
        public int Key1Hid;
        public int Key2Hid;
    }

    public static class EweadnActions
    {
        public static readonly int[] SocdModeValues = new int[] { 3, 1, 2, 4 };
        public static readonly string[] SocdModeNames = new string[] { "最后输入优先", "按键 1 绝对优先", "按键 2 绝对优先", "双向抵消" };
        public static readonly string[] SocdModeShort = new string[] { "后按优先", "键1优先", "键2优先", "相互抵消" };

        public static byte[] Basic(int hid)
        {
            return new byte[] { 2, 0, (byte)(hid & 0xFF), 0 };
        }

        public static byte[] Media(int usage)
        {
            return new byte[] { 3, (byte)(usage & 0xFF), (byte)((usage >> 8) & 0xFF), 0 };
        }

        public static byte[] Disabled()
        {
            return new byte[] { 0, 0, 0, 0 };
        }

        public static byte[] Socd(int modeValue, int key1Hid, int key2Hid)
        {
            return new byte[] { 11, (byte)(modeValue & 0xFF), (byte)(key1Hid & 0xFF), (byte)(key2Hid & 0xFF) };
        }

        public static byte[] GetAction(byte[] keys, int keyValue)
        {
            byte[] a = new byte[4];
            int off = keyValue * 4;
            if (keys != null && off >= 0 && off + 4 <= keys.Length)
            {
                a[0] = keys[off]; a[1] = keys[off + 1]; a[2] = keys[off + 2]; a[3] = keys[off + 3];
            }
            return a;
        }

        public static void SetAction(byte[] keys, int keyValue, byte[] action)
        {
            int off = keyValue * 4;
            if (keys == null || off < 0 || off + 4 > keys.Length || action == null || action.Length < 4) return;
            keys[off] = action[0]; keys[off + 1] = action[1]; keys[off + 2] = action[2]; keys[off + 3] = action[3];
        }

        private static Dictionary<int, byte[]> _defaults;

        private static Dictionary<int, byte[]> BuildDefaults()
        {
            Dictionary<int, byte[]> d = new Dictionary<int, byte[]>();
            for (int v = 0; v <= 111; v++) d[v] = Disabled();
            List<EweadnKeyDef> ks = EweadnLayout.Keys;
            for (int i = 0; i < ks.Count; i++)
            {
                EweadnKeyDef k = ks[i];
                d[k.Value] = Basic(k.DefaultHid);
            }
            // 实测设备默认值：Fn 键 0xAF、媒体键、隐藏的第二层（小键盘 / 非美键盘）键位
            d[85] = Basic(175);
            d[13] = Media(0xE9);
            d[14] = Media(0xEA);
            d[15] = Basic(0x92);
            d[29] = Basic(0x53); d[30] = Basic(0x54); d[31] = Basic(0x55);
            d[45] = Basic(0x5F); d[46] = Basic(0x60); d[47] = Basic(0x61);
            d[61] = Basic(0x5C); d[62] = Basic(0x5D); d[63] = Basic(0x5E);
            d[77] = Basic(0x59); d[78] = Basic(0x5A); d[79] = Basic(0x5B);
            d[93] = Basic(0x62); d[94] = Basic(0x63); d[95] = Basic(0x58);
            d[96] = new byte[] { 3, 0x92, 0x01, 0 };
            d[97] = Basic(0x32); d[98] = Basic(0x64); d[101] = Basic(0xE7);
            d[109] = Basic(0x56); d[110] = Basic(0x57); d[111] = Basic(0xAE);
            return d;
        }

        public static byte[] DefaultAction(int keyValue)
        {
            if (_defaults == null) _defaults = BuildDefaults();
            byte[] a;
            if (_defaults.TryGetValue(keyValue, out a)) return a;
            return Disabled();
        }

        public static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length < 4 || b.Length < 4) return false;
            return a[0] == b[0] && a[1] == b[1] && a[2] == b[2] && a[3] == b[3];
        }

        public static bool IsDefault(byte[] keys, int keyValue)
        {
            return Same(GetAction(keys, keyValue), DefaultAction(keyValue));
        }

        public static string Describe(byte[] action)
        {
            if (action == null || action.Length < 4) return "未设置";
            int t = action[0];
            if (t == 0) return "已禁用";
            if (t == 1) return "鼠标按键";
            if (t == 2)
            {
                int hid = action[1] != 0 ? action[1] : action[2];
                return EweadnLayout.NameForHid(hid);
            }
            if (t == 3)
            {
                int usage = action[1] | (action[2] << 8);
                return EweadnLayout.NameForConsumer(usage);
            }
            if (t == 11)
            {
                int mv = action[1];
                string mn = "SOCD";
                for (int i = 0; i < SocdModeValues.Length; i++) if (SocdModeValues[i] == mv) mn = SocdModeNames[i];
                return "SOCD · " + mn + "（" + EweadnLayout.NameForHid(action[2]) + " / " + EweadnLayout.NameForHid(action[3]) + "）";
            }
            if (t == 6) return "宏按键 #" + (action[3] + 1);
            if (t == 7) return "CB 连击";
            if (t == 8) return "DKS 按键";
            if (t == 9) return "MT 长按";
            if (t == 10) return "TGL 切换";
            if (t == 13) return "Fn 组合键";
            return "高级动作 #" + t;
        }

        public static string SocdModeName(int modeValue)
        {
            for (int i = 0; i < SocdModeValues.Length; i++) if (SocdModeValues[i] == modeValue) return SocdModeNames[i];
            return "模式 " + modeValue;
        }

        public static string SocdModeShortSafe(int modeValue)
        {
            for (int i = 0; i < SocdModeValues.Length; i++) if (SocdModeValues[i] == modeValue) return SocdModeShort[i];
            return "模式 " + modeValue;
        }

        public static List<EweadnSocdBinding> ScanSocd(byte[] keys)
        {
            List<EweadnSocdBinding> list = new List<EweadnSocdBinding>();
            if (keys == null) return list;
            int count = keys.Length / 4;
            for (int v = 0; v < count; v++)
            {
                if (keys[v * 4] == 11)
                {
                    EweadnSocdBinding b = new EweadnSocdBinding();
                    b.KeyValue = v; b.Mode = keys[v * 4 + 1]; b.Key1Hid = keys[v * 4 + 2]; b.Key2Hid = keys[v * 4 + 3];
                    list.Add(b);
                }
            }
            return list;
        }
    }

    public sealed class EweadnSnapshot
    {
        public bool IsDemo;
        public string ModelName;
        public string Connection;
        public string Firmware;
        public int VendorNo;
        public int ProductNo;
        public int Battery;
        public bool Charging;
        public int RestTime;
        public int ResponseTime;
        public byte[] KeyBoard;
        public byte[] Keys;
        public byte[] LedRaw;
        public EweadnLighting Lighting;
        public bool ModelSupported;
    }

    public static class EweadnDefaults
    {
        public static byte[] BuildKeys()
        {
            byte[] keys = new byte[EweadnProtocol.KeysLen];
            for (int v = 0; v <= 111; v++) EweadnActions.SetAction(keys, v, EweadnActions.DefaultAction(v));
            return keys;
        }
    }
}