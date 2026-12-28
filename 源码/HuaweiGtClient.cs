using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace PeripheralBattery
{
    public sealed class GtBatteryInfo
    {
        public bool Found;
        public bool Awake;
        public int Percent = -1;
        public bool Charging;
        public int ProductId;
        public string Error = "";
    }

    public static class HuaweiGtFinder
    {
        public static HidDeviceInfo FindBest(List<HidDeviceInfo> all, out int pid)
        {
            pid = 0;
            if (all == null) return null;
            HidDeviceInfo best = null;
            int bestScore = -1;
            for (int i = 0; i < all.Count; i++)
            {
                HidDeviceInfo c = all[i];
                if (c == null || c.VendorId != GtProtocol.VendorId) continue;
                int p = c.ProductId;
                if (!GtProtocol.IsGtPid(p)) continue;
                if (c.InLen < 64 || c.OutLen < 64) continue;
                int score = 0;
                ushort wantPage = GtProtocol.UsagePageForPid(p);
                if (c.UsagePage == wantPage) score += 50;
                else if (c.UsagePage == 0xFFB0 || c.UsagePage == 0xFFB3) score += 20;
                if (c.InterfaceNumber == 1) score += 10;
                if (c.Usage == 0x0001) score += 2;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                    pid = p;
                }
            }
            if (bestScore < 10) { pid = 0; return null; }
            return best;
        }

        public static bool IsHuaweiGtVidPid(string vidPid)
        {
            if (string.IsNullOrEmpty(vidPid)) return false;
            string s = vidPid.Trim().ToUpperInvariant();
            if (!s.StartsWith("12D1:")) return false;
            int pid;
            if (!int.TryParse(s.Substring(5), System.Globalization.NumberStyles.HexNumber, null, out pid)) return false;
            return GtProtocol.IsGtPid(pid);
        }
    }

    /// <summary>轻量电量查询：供后台轮询线程使用，不进入配置事务。</summary>
    public static class HuaweiGtBatteryQuery
    {
        public static GtBatteryInfo Query(List<HidDeviceInfo> all)
        {
            GtBatteryInfo info = new GtBatteryInfo();
            int pid;
            HidDeviceInfo coll = HuaweiGtFinder.FindBest(all, out pid);
            if (coll == null) { info.Error = "not found"; return info; }
            info.Found = true;
            info.ProductId = pid;
            HidConnection conn = null;
            try
            {
                conn = new HidConnection(coll.Path);
                if (!conn.IsOpen) { info.Error = "open failed"; return info; }
                byte reportId = GtProtocol.ReportIdForPid(pid);
                conn.Flush(25, 100);
                if (GtProtocol.IsDonglePid(pid))
                {
                    byte[] pingFrame = GtProtocol.BuildFrame(reportId, GtProtocol.CmdDonglePing, 0, 0, null, true);
                    conn.Write(pingFrame, 300);
                    long pingEnd = HidConnection.NowMs() + 550;
                    while (HidConnection.NowMs() < pingEnd)
                    {
                        int left = (int)(pingEnd - HidConnection.NowMs());
                        if (left <= 0) break;
                        byte[] r = conn.Read(left);
                        if (r == null) break;
                        if (r.Length >= 9 && r[0] == reportId && r[3] == GtProtocol.CmdDonglePing && r[7] == 0x00)
                        {
                            info.Awake = r[8] != 0x00;
                            break;
                        }
                    }
                    if (!info.Awake) { info.Error = "asleep"; return info; }
                }
                else
                {
                    info.Awake = true;
                }

                byte[] frame = GtProtocol.BuildFrame(reportId, GtProtocol.CmdBattery, 6, 0, null, true);
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    conn.Flush(25, 90);
                    if (!conn.Write(frame, 300)) { info.Error = "write failed"; break; }
                    long end = HidConnection.NowMs() + 750;
                    bool got = false;
                    while (HidConnection.NowMs() < end)
                    {
                        int left = (int)(end - HidConnection.NowMs());
                        if (left <= 0) break;
                        byte[] r = conn.Read(left);
                        if (r == null) break;
                        int evBat, evPower, evProfile, evStage; bool evState, evHasP, evHasS;
                        if (GtProtocol.TryParseEvent(r, out evBat, out evPower, out evState, out evProfile, out evStage, out evHasP, out evHasS))
                        {
                            if (evBat >= 1 && evBat <= 100) { info.Percent = evBat; }
                            if (evPower >= 0) info.Charging = evPower == 0x01;
                            continue;
                        }
                        if (r.Length >= 10 && r[0] == reportId && r[3] == GtProtocol.CmdBattery && r[7] != 0xFE && r[7] != 0xFF)
                        {
                            int pct = r[8];
                            if (pct >= 1 && pct <= 100)
                            {
                                info.Percent = pct;
                                info.Charging = r[9] == 0x01;
                                got = true;
                                break;
                            }
                        }
                    }
                    if (got && info.Percent >= 0) break;
                }
                if (info.Percent < 0) info.Error = "no reading";
            }
            catch (Exception ex)
            {
                info.Error = ex.Message;
            }
            finally
            {
                if (conn != null) { try { conn.Dispose(); } catch { } }
            }
            return info;
        }
    }

    public sealed class HuaweiGtSession : IHuaweiGtSession
    {
        private HidDeviceInfo _coll;
        private HidConnection _conn;
        private int _pid;
        private byte _reportId;
        private bool _disposed;
        private const int MaxReplyTimeoutMs = 1200;

        public bool IsDemo { get { return false; } }
        public string SourceLabel { get { return _conn != null && _conn.IsOpen ? "HUAWEI 星跃 GT · " + GtProtocol.FullTransportForPid(_pid) : "未连接"; } }

        private void CloseInternal()
        {
            if (_conn != null)
            {
                try { _conn.Dispose(); } catch { }
                _conn = null;
            }
            _coll = null;
            _pid = 0;
        }

        private void EnsureOpen()
        {
            if (_disposed) throw new ObjectDisposedException("HuaweiGtSession");
            if (_conn != null && _conn.IsOpen) return;
            CloseInternal();
            List<HidDeviceInfo> all = HidEnumerator.Enumerate();
            int pid;
            HidDeviceInfo coll = HuaweiGtFinder.FindBest(all, out pid);
            if (coll == null)
                throw new InvalidOperationException("未检测到华为星跃鼠标 GT。\n请确认鼠标已通过 USB 数据线或星闪接收器连接，并且不是仅蓝牙连接。");
            HidConnection c = new HidConnection(coll.Path);
            if (!c.IsOpen)
            {
                try { c.Dispose(); } catch { }
                throw new InvalidOperationException("无法打开华为星跃鼠标 GT 的厂商 HID 接口。\n如果 HUAWEI GoPlay 正在运行，请先退出它再点“重新读取”。");
            }
            _conn = c;
            _coll = coll;
            _pid = pid;
            _reportId = GtProtocol.ReportIdForPid(pid);
            try { _conn.Flush(20, 80); } catch { }
        }

        private byte[] Send(byte cmd, byte length, ushort addr, byte[] payload, bool checksum, int timeoutMs, int retries)
        {
            EnsureOpen();
            byte[] frame = GtProtocol.BuildFrame(_reportId, cmd, length, addr, payload, checksum);
            int to = Math.Min(MaxReplyTimeoutMs, Math.Max(120, timeoutMs));
            for (int attempt = 0; attempt < Math.Max(1, retries); attempt++)
            {
                try { _conn.Flush(20, 70); } catch { }
                if (!_conn.Write(frame, 350))
                {
                    CloseInternal();
                    throw new IOException("写入鼠标 HID 失败，请检查连接后重试");
                }
                long end = HidConnection.NowMs() + to;
                while (HidConnection.NowMs() < end)
                {
                    int left = (int)(end - HidConnection.NowMs());
                    if (left <= 0) break;
                    byte[] r = _conn.Read(left);
                    if (r == null) break;
                    if (r.Length < 8) continue;
                    if (r[0] != _reportId || r[3] != cmd) continue;
                    if (r[7] == 0xFE || r[7] == 0xFF)
                        throw new IOException(string.Format("鼠标拒绝了命令 0x{0:X2}（状态 0x{1:X2}）", cmd, r[7]));
                    return r;
                }
            }
            throw new TimeoutException(string.Format("等待鼠标响应超时（命令 0x{0:X2}）", cmd));
        }

        private void PingDongle()
        {
            if (!GtProtocol.IsDonglePid(_pid)) return;
            byte[] r = Send(GtProtocol.CmdDonglePing, 0, 0, null, true, 650, 2);
            if (r.Length >= 9 && r[8] == 0x00)
                throw new InvalidOperationException("星闪接收器在线，但鼠标处于休眠状态。\n请先移动或点击一下鼠标将其唤醒，再重试。");
        }

        private int ReadActiveProfileIndex()
        {
            byte[] r = Send(GtProtocol.CmdReadProfile, 0x38, 0, null, true, 800, 2);
            int idx = (r.Length > 8) ? r[8] : 0;
            if (idx < 0 || idx >= GtProtocol.ProfileCount)
                throw new InvalidDataException("鼠标返回的活动配置槽位无效：" + idx);
            return idx;
        }

        public GtProfile ReadProfile(int index)
        {
            if (index < 0 || index >= GtProtocol.ProfileCount)
                throw new ArgumentOutOfRangeException("index");
            EnsureOpen();
            PingDongle();
            byte[] r = Send(GtProtocol.CmdReadProfile, 0x38, (ushort)(index << 7), null, true, 800, 2);
            if (r.Length < 64) throw new InvalidDataException("配置块响应长度不足");
            byte[] payload = new byte[56];
            Array.Copy(r, 8, payload, 0, 56);
            payload[0] = (byte)index;
            return GtProfile.Parse(payload, index);
        }

        public GtSnapshot ReadSnapshot()
        {
            EnsureOpen();
            PingDongle();

            GtSnapshot s = new GtSnapshot();
            s.VendorId = GtProtocol.VendorId;
            s.ProductId = _pid;
            s.DeviceName = GtProtocol.ProductNameForPid(_pid);
            s.Transport = GtProtocol.FullTransportForPid(_pid);

            byte[] br = Send(GtProtocol.CmdBattery, 6, 0, null, true, 800, 2);
            if (br.Length >= 10)
            {
                int pct = br[8];
                if (pct >= 1 && pct <= 100) s.BatteryPercent = pct;
                s.Charging = br[9] == 0x01;
            }

            try
            {
                byte[] fr = Send(GtProtocol.CmdFirmware, 0, 0, null, false, 700, 2);
                s.Firmware = GtProtocol.AsciiZ(fr, 4, Math.Min(24, Math.Max(0, fr.Length - 4)));
                // 响应第 4 字节起是型号字符串，最长 14 字节，后面是 filler；截掉分号等伪版本分隔
                int semi = s.Firmware.IndexOf(';');
                if (semi > 0) s.Firmware = s.Firmware.Substring(0, semi);
            }
            catch { s.Firmware = ""; }

            try
            {
                byte[] ir = Send(GtProtocol.CmdDeviceInfo, 0x1B, 0, null, true, 800, 1);
                if (ir.Length >= 35)
                {
                    s.DeviceInfo = new byte[27];
                    Array.Copy(ir, 8, s.DeviceInfo, 0, 27);
                    int kc = s.DeviceInfo[5];
                    s.KeyCount = (kc >= 5 && kc <= 16) ? kc : 5;
                }
            }
            catch { s.KeyCount = 5; }
            if (s.DeviceInfo == null) s.DeviceInfo = new byte[27];

            int active = ReadActiveProfileIndex();
            s.ActiveProfileIndex = active;
            s.Profile = ReadProfileFromDevice(active);
            s.KeyTable = ReadKeyTable(active, s.KeyCount);
            s.Macros = GtMacroStore.Load();
            s.ReadAtUtc = DateTime.UtcNow;
            return s;
        }

        private GtProfile ReadProfileFromDevice(int index)
        {
            // 活动槽位直接读取 addr=0 返回的配置块，避免部分固件对 addr=(index<<7) 的读取行为差异。
            if (index == 0)
            {
                byte[] r = Send(GtProtocol.CmdReadProfile, 0x38, 0, null, true, 800, 2);
                if (r.Length < 64) throw new InvalidDataException("配置块响应长度不足");
                byte[] payload = new byte[56];
                Array.Copy(r, 8, payload, 0, 56);
                payload[0] = 0;
                return GtProfile.Parse(payload, 0);
            }
            return ReadProfile(index);
        }

        private GtKeyTable ReadKeyTable(int profileIndex, int keyCount)
        {
            int count = Math.Max(5, Math.Min(16, keyCount));
            int total = count * 3;
            byte[] def = new byte[total];
            byte[] cur = new byte[total];
            try
            {
                int off = 0;
                while (off < total)
                {
                    int chunk = Math.Min(56, total - off);
                    byte[] payload = new byte[chunk];
                    byte[] r = Send(GtProtocol.CmdReadDefaultKeys, (byte)chunk, (ushort)off, payload, true, 800, 2);
                    if (r.Length < 8 + chunk) throw new InvalidDataException("默认键表响应长度不足");
                    Array.Copy(r, 8, def, off, chunk);
                    off += chunk;
                }
            }
            catch
            {
                def = (byte[])GtKeyTable.StandardFiveButtonBytes.Clone();
                if (total > def.Length)
                {
                    byte[] padded = new byte[total];
                    Array.Copy(def, 0, padded, 0, def.Length);
                    for (int i = def.Length; i + 2 < padded.Length; i += 3) { padded[i] = 0x13; padded[i + 1] = 0x03; padded[i + 2] = 0x00; }
                    def = padded;
                }
            }
            try
            {
                int off = 0;
                while (off < total)
                {
                    int chunk = Math.Min(54, total - off);
                    byte[] payload = new byte[chunk + 2];
                    payload[0] = (byte)(chunk & 0xFF);
                    payload[1] = (byte)((chunk >> 8) & 0xFF);
                    byte[] r = Send(GtProtocol.CmdReadKeys, (byte)(chunk + 2), (ushort)((profileIndex << 8) + off), payload, true, 800, 2);
                    if (r.Length < 10 + chunk) throw new InvalidDataException("当前键表响应长度不足");
                    Array.Copy(r, 10, cur, off, chunk);
                    off += chunk;
                }
            }
            catch
            {
                cur = (byte[])def.Clone();
            }
            return new GtKeyTable(cur, def);
        }

        private void BeginConfig()
        {
            Send(GtProtocol.CmdBeginConfig, 0, 0, null, true, 600, 2);
            Thread.Sleep(15);
        }

        private void EndConfig()
        {
            Thread.Sleep(8);
            Send(GtProtocol.CmdEndConfig, 0, 0, null, true, 600, 2);
            Thread.Sleep(12);
        }

        private void WriteProfileCore(GtProfile profile)
        {
            byte[] payload = profile.ToBytes();
            Send(GtProtocol.CmdWriteProfile, 0x38, 0, payload, true, 800, 2);
            if (profile.ProfileIndex > 0)
            {
                Thread.Sleep(5);
                Send(GtProtocol.CmdWriteProfile, 0x38, (ushort)(profile.ProfileIndex << 7), payload, true, 800, 2);
            }
        }

        public void WriteProfile(GtProfile profile)
        {
            if (profile == null) throw new ArgumentNullException("profile");
            EnsureOpen();
            PingDongle();
            profile.ToBytes(); // 先验证全部字段，避免进入配置事务后才失败
            BeginConfig();
            WriteProfileCore(profile);
            EndConfig();
        }

        public GtProfile SwitchProfile(int index)
        {
            if (index < 0 || index >= GtProtocol.ProfileCount)
                throw new ArgumentOutOfRangeException("index");
            EnsureOpen();
            PingDongle();
            GtProfile profile = null;
            try
            {
                if (index == 0)
                {
                    byte[] r = Send(GtProtocol.CmdReadProfile, 0x38, 0, null, true, 800, 2);
                    if (r.Length >= 64)
                    {
                        byte[] payload = new byte[56];
                        Array.Copy(r, 8, payload, 0, 56);
                        payload[0] = 0;
                        profile = GtProfile.Parse(payload, 0);
                    }
                }
                else
                {
                    profile = ReadProfile(index);
                }
            }
            catch { profile = null; }
            if (profile == null)
            {
                int active = ReadActiveProfileIndex();
                profile = ReadProfileFromDevice(active);
                profile.ProfileIndex = index;
                byte[] b = profile.ToBytes();
                profile = GtProfile.Parse(b, index);
            }
            profile.ProfileIndex = index;
            BeginConfig();
            WriteProfileCore(profile);
            EndConfig();
            return profile;
        }

        private void SendKeyTable(int profileIndex, byte[] keyBytes)
        {
            if (keyBytes == null) throw new ArgumentNullException("keyBytes");
            int total = (keyBytes.Length / 3) * 3;
            if (total < 15) throw new InvalidDataException("键表长度不足");
            int off = 0;
            while (off < total)
            {
                int chunk = Math.Min(56, total - off);
                byte[] payload = new byte[chunk];
                Array.Copy(keyBytes, off, payload, 0, chunk);
                ushort addr = (ushort)((profileIndex << 8) + off);
                Send(GtProtocol.CmdWriteKeys, (byte)chunk, addr, payload, true, 800, 2);
                off += chunk;
                if (off < total) Thread.Sleep(4);
            }
        }

        public void WriteKeys(int profileIndex, byte[] keyBytes)
        {
            EnsureOpen();
            PingDongle();
            BeginConfig();
            SendKeyTable(profileIndex, keyBytes);
            EndConfig();
        }

        public void WriteMacrosAndKeys(List<GtMacro> macros, int profileIndex, byte[] keyBytes)
        {
            EnsureOpen();
            PingDongle();
            byte[] blob = GtMacroBinary.Encode(macros);
            BeginConfig();
            int off = 0;
            while (off < blob.Length)
            {
                int chunk = Math.Min(56, blob.Length - off);
                byte[] payload = new byte[chunk];
                Array.Copy(blob, off, payload, 0, chunk);
                Send(GtProtocol.CmdWriteMacros, (byte)chunk, (ushort)off, payload, true, 800, 2);
                off += chunk;
                if (off < blob.Length) Thread.Sleep(4);
            }
            SendKeyTable(profileIndex, keyBytes);
            EndConfig();
            GtMacroStore.Save(macros);
        }

        public void Dispose()
        {
            _disposed = true;
            CloseInternal();
        }
    }

    /// <summary>演示用内存设备：不访问真实 HID，用于预览液态玻璃设置界面与离线测试交互。</summary>
    public sealed class GtDemoSession : IHuaweiGtSession
    {
        private readonly GtProfile[] _profiles = new GtProfile[GtProtocol.ProfileCount];
        private readonly GtKeyTable _keys;
        private readonly List<GtMacro> _macros = new List<GtMacro>();
        private int _active;
        private int _battery = 78;
        private bool _charging;

        public bool IsDemo { get { return true; } }
        public string SourceLabel { get { return "演示设备（非真实读数）"; } }

        public GtDemoSession()
        {
            _charging = false;
            for (int i = 0; i < _profiles.Length; i++) _profiles[i] = BuildDemoProfile(i);
            _keys = new GtKeyTable(GtKeyTable.StandardFiveButtonBytes, GtKeyTable.StandardFiveButtonBytes);
            List<GtMacroTemplate> templates = GtMacroTemplate.All();
            if (templates.Count > 0)
            {
                GtMacro m = new GtMacro();
                m.Name = "连点左键 ×3";
                m.PlayMode = 0;
                m.Actions = templates[0].Build();
                _macros.Add(m);
            }
            if (templates.Count > 1)
            {
                GtMacro m = new GtMacro();
                m.Name = "复制 Ctrl+C";
                m.PlayMode = 0;
                m.Actions = templates[1].Build();
                _macros.Add(m);
            }
        }

        private static GtProfile BuildDemoProfile(int slot)
        {
            byte[] raw = new byte[GtProtocol.PayloadSize];
            raw[0] = (byte)slot;
            raw[6] = 0x00; raw[7] = 0xB4; raw[8] = 0xFF;
            raw[11] = 3; // 1000 Hz
            raw[12] = 1; // 第二档 1600 DPI
            raw[13] = 1; // 中
            int[] dpis = slot == 1 ? new int[] { 800, 1200, 2400, 4000 } : new int[] { 800, 1600, 3200, 6400 };
            for (int i = 0; i < 4; i++)
            {
                int off = 14 + i * 9;
                int enc = GtProtocol.EncodeDpiRaw(dpis[i]);
                raw[off] = 1;
                raw[off + 1] = 0;
                raw[off + 2] = (byte)(enc & 0xFF); raw[off + 3] = (byte)((enc >> 8) & 0xFF);
                raw[off + 4] = (byte)(enc & 0xFF); raw[off + 5] = (byte)((enc >> 8) & 0xFF);
                raw[off + 6] = GtProtocol.StageColors[i].R;
                raw[off + 7] = GtProtocol.StageColors[i].G;
                raw[off + 8] = GtProtocol.StageColors[i].B;
            }
            raw[50] = 5;
            int sniperEnc = GtProtocol.EncodeDpiRaw(800);
            raw[51] = (byte)(sniperEnc & 0xFF); raw[52] = (byte)((sniperEnc >> 8) & 0xFF);
            raw[53] = raw[51]; raw[54] = raw[52];
            return GtProfile.Parse(raw, slot);
        }

        public GtSnapshot ReadSnapshot()
        {
            GtSnapshot s = new GtSnapshot();
            s.VendorId = GtProtocol.VendorId;
            s.ProductId = 0x10DD;
            s.DeviceName = GtProtocol.ProductNameForPid(s.ProductId);
            s.Transport = GtProtocol.FullTransportForPid(s.ProductId) + " · 演示";
            s.Firmware = "CD28 1.0.0.97";
            s.BatteryPercent = _battery;
            s.Charging = _charging;
            s.Awake = true;
            s.ActiveProfileIndex = _active;
            s.Profile = _profiles[_active].Clone();
            s.KeyTable = _keys.Clone();
            s.KeyCount = 5;
            s.DeviceInfo = new byte[27];
            s.DeviceInfo[5] = 5;
            s.Macros = new List<GtMacro>();
            for (int i = 0; i < _macros.Count; i++) s.Macros.Add(_macros[i].Clone());
            s.ReadAtUtc = DateTime.UtcNow;
            return s;
        }

        public GtProfile ReadProfile(int index)
        {
            if (index < 0 || index >= GtProtocol.ProfileCount) throw new ArgumentOutOfRangeException("index");
            GtProfile p = _profiles[index].Clone();
            p.ProfileIndex = index;
            return p;
        }

        public GtProfile SwitchProfile(int index)
        {
            if (index < 0 || index >= GtProtocol.ProfileCount) throw new ArgumentOutOfRangeException("index");
            _active = index;
            GtProfile p = _profiles[index].Clone();
            p.ProfileIndex = index;
            return p;
        }

        public void WriteProfile(GtProfile profile)
        {
            if (profile == null) throw new ArgumentNullException("profile");
            profile.ToBytes(); // 验证
            _profiles[profile.ProfileIndex] = profile.Clone();
            _active = profile.ProfileIndex;
        }

        public void WriteKeys(int profileIndex, byte[] keyBytes)
        {
            byte[] raw = (byte[])keyBytes.Clone();
            GtKeyTable t = new GtKeyTable(raw, _keys.DefaultRaw);
            t.Raw = raw;
            _keys.Raw = (byte[])raw.Clone();
        }

        public void WriteMacrosAndKeys(List<GtMacro> macros, int profileIndex, byte[] keyBytes)
        {
            byte[] raw = (byte[])keyBytes.Clone();
            _keys.Raw = raw;
            _macros.Clear();
            if (macros != null) for (int i = 0; i < macros.Count; i++) _macros.Add(macros[i].Clone());
        }

        public void Dispose() { }
    }
}