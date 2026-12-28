using System;
using System.Collections.Generic;
using System.Threading;

namespace PeripheralBattery
{
    public interface IEweadnSession : IDisposable
    {
        bool IsDemo { get; }
        EweadnSnapshot Load();
        void SaveLighting(EweadnLighting light);
        void SaveKeys(byte[] allKeys);
        void SaveKeyboard(byte[] keyBoard16);
    }

    /// <summary>真实设备会话：通过 0C45:FEFE / FF60:0061 厂商通道（32 字节报告）与前行者 X87 2.4G 接收器通信。</summary>
    public sealed class EweadnHidSession : IEweadnSession
    {
        public bool IsDemo { get { return false; } }

        public void Dispose() { }

        private static HidDeviceInfo FindDevice()
        {
            List<HidDeviceInfo> all = DeviceFinder.EnumerateHid();
            HidDeviceInfo d = DeviceFinder.FindEweadnKeyboard(all);
            if (d == null) throw new InvalidOperationException("未找到前行者 X87 2.4G 接收器，请确认接收器已插入、键盘处于 2.4G 模式。");
            return d;
        }

        private static HidConnection Open()
        {
            HidDeviceInfo d = FindDevice();
            HidConnection c = new HidConnection(d.Path);
            if (!c.IsOpen) { c.Dispose(); throw new InvalidOperationException("无法打开前行者 X87 的厂商 HID 通道，可能被其他驱动工具占用。"); }
            return c;
        }

        private static long NowMs() { return DateTime.UtcNow.Ticks / 10000; }

        private static bool ReadCmd(HidConnection conn, byte cmd, int total, byte[] outBuf, int retries)
        {
            for (int attempt = 0; attempt <= retries; attempt++)
            {
                int pos = 0;
                bool ok = true;
                while (pos < total)
                {
                    int n = Math.Min(EweadnProtocol.ChunkLen, total - pos);
                    bool last = pos + n >= total;
                    try { conn.Flush(4, 40); } catch { }
                    byte[] req = new byte[33];
                    req[0] = 0;
                    req[1] = EweadnProtocol.ReportReq;
                    req[2] = cmd;
                    req[3] = (byte)n;
                    req[4] = (byte)(pos & 0xFF);
                    req[5] = (byte)((pos >> 8) & 0xFF);
                    req[7] = (byte)(last ? 1 : 0);
                    if (!conn.Write(req, 450)) { ok = false; break; }
                    bool got = false;
                    long end = NowMs() + (attempt == 0 ? 520 : 760);
                    while (NowMs() < end)
                    {
                        int left = (int)(end - NowMs());
                        if (left <= 0) break;
                        byte[] r = conn.Read(left);
                        if (r == null) break;
                        if (r.Length >= 33 && r[1] == EweadnProtocol.ReportOk && r[2] == cmd && r[4] == req[4] && r[5] == req[5])
                        {
                            for (int i = 0; i < n && i + 9 < r.Length; i++) outBuf[pos + i] = r[9 + i];
                            got = true;
                            break;
                        }
                    }
                    if (!got) { ok = false; break; }
                    pos += n;
                }
                if (ok) return true;
                if (attempt < retries) Thread.Sleep(160);
            }
            return false;
        }

        private static void WriteCmd(HidConnection conn, byte cmd, byte[] data)
        {
            int pos = 0;
            int total = data == null ? 0 : data.Length;
            if (total == 0) return;
            while (pos < total)
            {
                int n = Math.Min(EweadnProtocol.ChunkLen, total - pos);
                bool last = pos + n >= total;
                try { conn.Flush(4, 40); } catch { }
                byte[] req = new byte[33];
                req[0] = 0;
                req[1] = EweadnProtocol.ReportReq;
                req[2] = cmd;
                req[3] = (byte)n;
                req[4] = (byte)(pos & 0xFF);
                req[5] = (byte)((pos >> 8) & 0xFF);
                req[7] = (byte)(last ? 1 : 0);
                for (int i = 0; i < n; i++) req[9 + i] = data[pos + i];
                bool got = false;
                for (int attempt = 0; attempt < 2 && !got; attempt++)
                {
                    if (attempt > 0) Thread.Sleep(120);
                    if (!conn.Write(req, 500)) continue;
                    long end = NowMs() + 700;
                    while (NowMs() < end)
                    {
                        int left = (int)(end - NowMs());
                        if (left <= 0) break;
                        byte[] r = conn.Read(left);
                        if (r == null) break;
                        if (r.Length >= 33 && r[1] == EweadnProtocol.ReportOk && r[2] == cmd && r[4] == req[4] && r[5] == req[5]) { got = true; break; }
                    }
                }
                if (!got) throw new InvalidOperationException("写入键盘超时（命令 " + cmd + "，偏移 " + pos + "）：请按一下键盘按键唤醒后重试。");
                pos += n;
                if (n < EweadnProtocol.ChunkLen && !last) Thread.Sleep(2);
            }
        }

        private static void SendDone(HidConnection conn)
        {
            try { WriteCmd(conn, EweadnProtocol.CmdDone, new byte[] { 0, 0, 0, 0 }); } catch { }
        }

        public EweadnSnapshot Load()
        {
            using (HidConnection conn = Open())
            {
                byte[] dev = new byte[32];
                if (!ReadCmd(conn, EweadnProtocol.CmdDeviceInfo, dev.Length, dev, 2))
                    throw new InvalidOperationException("键盘未响应，可能处于休眠状态：请按一下键盘按键唤醒后点击「重新读取」。");
                int vendorNo = dev[12] | (dev[13] << 8);
                int productNo = dev[14] | (dev[15] << 8);
                EweadnModelInfo model = EweadnProtocol.ModelFor(vendorNo, productNo);
                if (!model.Supported)
                    throw new InvalidOperationException("检测到 EWEADN 设备（厂商号 " + vendorNo + " / 型号号 " + productNo + "），该型号尚未加入本软件的适配表。当前已适配前行者 X87 等 87 键 2.4G 系列。");

                byte[] kb = new byte[32];
                if (!ReadCmd(conn, EweadnProtocol.CmdKeyboard, kb.Length, kb, 1))
                    throw new InvalidOperationException("读取键盘参数失败：请唤醒键盘后重试。");
                byte[] led = new byte[16];
                if (!ReadCmd(conn, EweadnProtocol.CmdLed, led.Length, led, 1))
                    throw new InvalidOperationException("读取灯效失败：请唤醒键盘后重试。");
                byte[] keys = new byte[EweadnProtocol.KeysLen];
                if (!ReadCmd(conn, EweadnProtocol.CmdKeys, keys.Length, keys, 1))
                    throw new InvalidOperationException("读取按键映射失败：请唤醒键盘后重试。");

                EweadnSnapshot s = new EweadnSnapshot();
                s.IsDemo = false;
                s.VendorNo = vendorNo;
                s.ProductNo = productNo;
                s.ModelName = model.Name;
                s.ModelSupported = model.Supported;
                s.Connection = "2.4G 接收器 · 无线";
                s.Firmware = EweadnProtocol.FirmwareText(dev[8], dev[9]);
                s.Battery = dev[17] > 100 ? 100 : dev[17];
                s.Charging = dev[18] != 0;
                s.RestTime = kb[3];
                s.ResponseTime = kb[4];
                s.KeyBoard = kb;
                s.Keys = keys;
                s.LedRaw = led;
                s.Lighting = EweadnLighting.FromBytes(led);
                return s;
            }
        }

        public void SaveLighting(EweadnLighting light)
        {
            using (HidConnection conn = Open())
            {
                WriteCmd(conn, EweadnProtocol.CmdWriteLed, light.ToBytes());
                SendDone(conn);
            }
        }

        public void SaveKeys(byte[] allKeys)
        {
            if (allKeys == null || allKeys.Length != EweadnProtocol.KeysLen) throw new ArgumentException("按键配置长度必须为 512 字节");
            using (HidConnection conn = Open())
            {
                WriteCmd(conn, EweadnProtocol.CmdWriteKeys, allKeys);
                SendDone(conn);
            }
        }

        public void SaveKeyboard(byte[] keyBoard16)
        {
            if (keyBoard16 == null || keyBoard16.Length < 16) throw new ArgumentException("键盘参数长度不足");
            using (HidConnection conn = Open())
            {
                WriteCmd(conn, EweadnProtocol.CmdWriteKeyboard, keyBoard16);
                SendDone(conn);
            }
        }
    }

    /// <summary>演示会话：不访问真实设备，用于界面预览与演示（--demo-eweadn 系列参数）。</summary>
    public sealed class EweadnDemoSession : IEweadnSession
    {
        private EweadnSnapshot _store;
        private readonly bool _withSocd;

        public EweadnDemoSession(bool withSocd)
        {
            _withSocd = withSocd;
            _store = BuildInitial();
        }

        public EweadnDemoSession() : this(false) { }

        public bool IsDemo { get { return true; } }
        public void Dispose() { }

        private EweadnSnapshot BuildInitial()
        {
            EweadnSnapshot s = new EweadnSnapshot();
            s.IsDemo = true;
            s.VendorNo = 2;
            s.ProductNo = 5;
            s.ModelName = "前行者 X87 键盘";
            s.ModelSupported = true;
            s.Connection = "2.4G 接收器 · 无线";
            s.Firmware = "1.21";
            s.Battery = 78;
            s.Charging = false;
            s.RestTime = 5;
            s.ResponseTime = 2;
            byte[] kb = new byte[32];
            kb[3] = 5; kb[4] = 2; kb[8] = 30; kb[9] = 30;
            s.KeyBoard = kb;
            s.Keys = EweadnDefaults.BuildKeys();
            if (_withSocd)
            {
                EweadnActions.SetAction(s.Keys, 49, EweadnActions.Socd(3, 0x04, 0x07));
            }
            EweadnLighting l = new EweadnLighting();
            l.Mode = 0x0B; l.R = 255; l.G = 255; l.B = 255; l.SubR = 255; l.SubG = 0; l.SubB = 0;
            l.Colorful = true; l.Brightness = 5; l.Speed = 4; l.Direction = 0; l.GearMode = 0;
            s.Lighting = l;
            s.LedRaw = l.ToBytes();
            return s;
        }

        private EweadnSnapshot Clone(EweadnSnapshot s)
        {
            EweadnSnapshot c = new EweadnSnapshot();
            c.IsDemo = s.IsDemo; c.VendorNo = s.VendorNo; c.ProductNo = s.ProductNo; c.ModelName = s.ModelName;
            c.ModelSupported = s.ModelSupported; c.Connection = s.Connection; c.Firmware = s.Firmware;
            c.Battery = s.Battery; c.Charging = s.Charging; c.RestTime = s.RestTime; c.ResponseTime = s.ResponseTime;
            c.KeyBoard = (byte[])s.KeyBoard.Clone();
            c.Keys = (byte[])s.Keys.Clone();
            c.LedRaw = (byte[])s.LedRaw.Clone();
            c.Lighting = s.Lighting.Clone();
            return c;
        }

        public EweadnSnapshot Load()
        {
            return Clone(_store);
        }

        public void SaveLighting(EweadnLighting light)
        {
            _store.Lighting = light.Clone();
            _store.LedRaw = light.ToBytes();
        }

        public void SaveKeys(byte[] allKeys)
        {
            _store.Keys = (byte[])allKeys.Clone();
        }

        public void SaveKeyboard(byte[] keyBoard16)
        {
            for (int i = 0; i < 16 && i < keyBoard16.Length; i++) _store.KeyBoard[i] = keyBoard16[i];
            _store.RestTime = keyBoard16[3];
            _store.ResponseTime = keyBoard16[4];
        }
    }
}