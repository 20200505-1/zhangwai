using System;
using System.Collections.Generic;
using System.Threading;
#if WINRT_BLE
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Foundation;
using Windows.Storage.Streams;
#endif

namespace PeripheralBattery
{
    /// <summary>
    /// JBL 便携音响电量读取（端口移植自开源项目 Rateur/sumi 的 src-tauri/src/power/jbl.rs，MIT）：
    /// 对已通过经典蓝牙连接的 JBL 音响被动监听 BLE 广播（5 秒内），按 Harman 厂商 ID 0x0057、
    /// 产品 PID 白名单及 Classic/LE 地址低 5 字节相同的规则找到 BLE 地址；短暂连接 JBL 自定义
    /// GATT 服务（65786365-6C70-6F69-6E74-2E636F6D0000），订阅通知并发送设备信息请求 AA 11 00，
    /// 从通知帧中解析 token 0x44 电量（bit7=充电中，低 7 位=百分比）。不发送其它控制指令。
    /// </summary>
    public static class JblSumiBleReader
    {
        public static bool Available
        {
            get
            {
#if WINRT_BLE
                return true;
#else
                return false;
#endif
            }
        }

#if WINRT_BLE
        private const ushort HarmanCompanyId = 0x0057;
        private static readonly Guid ServiceUuid = new Guid("65786365-6c70-6f69-6e74-2e636f6d0000");
        private static readonly Guid NotifyUuid = new Guid("65786365-6c70-6f69-6e74-2e636f6d0001");
        private static readonly Guid WriteUuid = new Guid("65786365-6c70-6f69-6e74-2e636f6d0002");

        private sealed class FoundLe
        {
            public ulong Address;
            public BluetoothAddressType AddressType;
            public bool Matched;
        }

        public static JblBleBatteryResult Query(ulong classicAddress, string modelPid, int scanMs, int replyMs)
        {
            JblBleBatteryResult res = new JblBleBatteryResult();
            res.Source = "JBL BLE 广播 + GATT 设备信息（AA 11 00）";
            try
            {
                if (BleScanArbiter.IsPausedForGatt) { res.Error = "正在建立 JBL 音效控制通道，BLE 扫描已暂停，稍后重试"; return res; }
                if (classicAddress == 0) { res.Error = "蓝牙地址无效"; return res; }
                if (!JblProtocol.IsSumiSupportedPid(modelPid))
                {
                    res.Error = "该 JBL 型号不在 AA 11 00 设备信息协议支持列表内";
                    return res;
                }

                BluetoothLEAdvertisementWatcher watcher = null;
                FoundLe found = new FoundLe();
                ManualResetEventSlim done = new ManualResetEventSlim(false);
                object gate = new object();
                TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementReceivedEventArgs> received = null;
                try
                {
                    watcher = new BluetoothLEAdvertisementWatcher();
                    watcher.ScanningMode = BluetoothLEScanningMode.Passive;
                    received = delegate(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
                    {
                        try
                        {
                            if (args == null) return;
                            ulong leAddr = args.BluetoothAddress;
                            if (!JblProtocol.SameClassicAndLeAddress(classicAddress, leAddr)) return;
                            BluetoothLEAdvertisement adv = args.Advertisement;
                            if (adv == null) return;
                            var mds = adv.ManufacturerData;
                            if (mds == null) return;
                            for (int i = 0; i < mds.Count; i++)
                            {
                                BluetoothLEManufacturerData md = mds[i];
                                if (md == null || md.CompanyId != HarmanCompanyId) continue;
                                byte[] data = BufferToBytes(md.Data);
                                if (!JblProtocol.IsSumiKnownAdvertisement(data)) continue;
                                lock (gate)
                                {
                                    if (!found.Matched)
                                    {
                                        found.Address = leAddr;
                                        found.AddressType = args.BluetoothAddressType;
                                        found.Matched = true;
                                    }
                                }
                                done.Set();
                                return;
                            }
                        }
                        catch { }
                    };
                    watcher.Received += received;
                    watcher.Start();
                    int waitMs = Math.Max(500, scanMs);
                    int waited = 0;
                    while (!done.IsSet && waited < waitMs && !BleScanArbiter.IsPausedForGatt)
                    {
                        if (done.Wait(100)) break;
                        waited += 100;
                    }
                }
                finally
                {
                    try
                    {
                        if (watcher != null)
                        {
                            watcher.Stop();
                            if (received != null) watcher.Received -= received;
                        }
                    }
                    catch { }
                }
                bool matched;
                ulong foundAddr = 0;
                BluetoothAddressType foundType = BluetoothAddressType.Public;
                lock (gate)
                {
                    matched = found.Matched;
                    foundAddr = found.Address;
                    foundType = found.AddressType;
                }
                try { done.Dispose(); } catch { }
                if (!matched)
                {
                    res.Error = "未在蓝牙 LE 广播中发现该 JBL 音响（请确认音响已开启并靠近电脑）";
                    return res;
                }
                return ReadFromLe(foundAddr, foundType, replyMs);
            }
            catch (Exception ex)
            {
                res.Error = "JBL BLE 广播读取异常：" + ex.Message;
                return res;
            }
        }

        /// <summary>
        /// 被动读取 JBL Flip 6（PID 204F）BLE 广播里的 3 位粗电量档位，不建立 GATT 连接。
        /// 源自 JBL Portable 6.9.33 的 SpeakerBleBroadCastParser.parseAdvPacketFormat4：
        /// 厂商数据 0x0057 的 byte[3] 中 bit4..2 为 Device_Battery；当前档位通常映射到约 60%–70%。
        /// </summary>
        public static JblBleBatteryResult QueryCoarseAdvertisement(ulong classicAddress, string modelPid, int scanMs)
        {
            JblBleBatteryResult res = new JblBleBatteryResult();
            res.Source = "JBL BLE 广播 0x0057 · 3 位粗档位（非精确）";
            res.Coarse = true;
            try
            {
                if (BleScanArbiter.IsPausedForGatt) { res.Error = "正在建立 JBL 音效控制通道，BLE 扫描已暂停，稍后重试"; return res; }
                if (classicAddress == 0) { res.Error = "蓝牙地址无效"; return res; }
                if (!string.Equals((modelPid ?? "").Trim(), "204F", StringComparison.OrdinalIgnoreCase))
                {
                    res.Error = "该 JBL 型号没有已核验的 BLE 广播粗电量映射";
                    return res;
                }

                BluetoothLEAdvertisementWatcher watcher = null;
                ManualResetEventSlim done = new ManualResetEventSlim(false);
                object gate = new object();
                bool got = false;
                int level = -1, raw = -1;
                string range = "";
                TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementReceivedEventArgs> received = null;
                try
                {
                    watcher = new BluetoothLEAdvertisementWatcher();
                    watcher.ScanningMode = BluetoothLEScanningMode.Passive;
                    received = delegate(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
                    {
                        try
                        {
                            if (args == null) return;
                            if (!JblProtocol.SameClassicAndLeAddress(classicAddress, args.BluetoothAddress)) return;
                            BluetoothLEAdvertisement adv = args.Advertisement;
                            if (adv == null) return;
                            var mds = adv.ManufacturerData;
                            if (mds == null) return;
                            for (int i = 0; i < mds.Count; i++)
                            {
                                BluetoothLEManufacturerData md = mds[i];
                                if (md == null || md.CompanyId != HarmanCompanyId) continue;
                                byte[] data = BufferToBytes(md.Data);
                                int p, lv;
                                string rg;
                                if (!JblProtocol.TryParseCoarseAdvBattery(modelPid, data, out p, out rg, out lv)) continue;
                                lock (gate)
                                {
                                    if (!got)
                                    {
                                        got = true;
                                        level = p;
                                        range = rg;
                                        raw = lv;
                                    }
                                }
                                done.Set();
                                return;
                            }
                        }
                        catch { }
                    };
                    watcher.Received += received;
                    watcher.Start();
                    int waitMs = Math.Max(600, scanMs);
                    int waited = 0;
                    while (!done.IsSet && waited < waitMs && !BleScanArbiter.IsPausedForGatt)
                    {
                        if (done.Wait(100)) break;
                        waited += 100;
                    }
                }
                finally
                {
                    try
                    {
                        if (watcher != null)
                        {
                            watcher.Stop();
                            if (received != null) watcher.Received -= received;
                        }
                    }
                    catch { }
                }
                bool ok;
                lock (gate)
                {
                    ok = got;
                    res.Percent = level;
                    res.RawLevel = raw;
                    res.RangeText = range;
                }
                try { done.Dispose(); } catch { }
                if (!ok)
                {
                    res.Error = "未在蓝牙 LE 广播中发现 JBL Flip 6 的 0x0057 厂商电量档位（请确认音响已开启并靠近电脑）";
                    return res;
                }
                res.Ok = true;
                res.Charging = false;
                res.Source = "JBL BLE 广播 0x0057 · 3 位粗档位（" + range + "，非精确）";
                return res;
            }
            catch (Exception ex)
            {
                res.Error = "JBL BLE 广播粗电量读取异常：" + ex.Message;
                return res;
            }
        }

        private static JblBleBatteryResult ReadFromLe(ulong leAddress, BluetoothAddressType addressType, int replyMs)
        {
            JblBleBatteryResult res = new JblBleBatteryResult();
            res.Source = "JBL BLE 广播 + GATT 设备信息（AA 11 00）";
            BluetoothLEDevice device = null;
            GattDeviceService service = null;
            try
            {
                IAsyncOperation<BluetoothLEDevice> devOp = BluetoothLEDevice.FromBluetoothAddressAsync(leAddress, addressType);
                OpResult dr = WaitOp(devOp, 9000);
                if (dr != OpResult.Completed) { res.Error = "连接 JBL 蓝牙 LE 设备失败：" + OpFail(dr); return res; }
                device = devOp.GetResults();
                if (device == null) { res.Error = "无法打开 JBL 蓝牙 LE 设备"; return res; }

                IAsyncOperation<GattDeviceServicesResult> svcOp = device.GetGattServicesForUuidAsync(ServiceUuid, BluetoothCacheMode.Uncached);
                OpResult sr = WaitOp(svcOp, 12000);
                if (sr != OpResult.Completed) { res.Error = "查询 JBL GATT 服务失败（LE " + leAddress.ToString("X12") + "/" + addressType + "）：" + OpFail(sr); return res; }
                GattDeviceServicesResult svcRes = svcOp.GetResults();
                if (svcRes == null || svcRes.Status != GattCommunicationStatus.Success)
                {
                    res.Error = "连接 JBL GATT 服务失败（LE " + leAddress.ToString("X12") + "/" + addressType + "）：" + (svcRes != null ? svcRes.Status.ToString() : "null");
                    return res;
                }
                var services = svcRes.Services;
                if (services == null || services.Count == 0) { res.Error = "未发现 JBL GATT 服务"; return res; }
                service = services[0];

                string err;
                GattCharacteristic notify = FindCharacteristic(service, NotifyUuid, out err);
                if (notify == null) { res.Error = err; return res; }
                GattCharacteristic write = FindCharacteristic(service, WriteUuid, out err);
                if (write == null) { res.Error = err; return res; }

                List<byte> heard = new List<byte>();
                object gate = new object();
                ManualResetEventSlim got = new ManualResetEventSlim(false);
                int level = -1;
                bool charging = false;
                TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs> handler = null;
                bool subscribed = false;
                try
                {
                    handler = delegate(GattCharacteristic sender, GattValueChangedEventArgs args)
                    {
                        try
                        {
                            if (args == null) return;
                            byte[] chunk = BufferToBytes(args.CharacteristicValue);
                            if (chunk.Length == 0) return;
                            lock (gate)
                            {
                                heard.AddRange(chunk);
                                if (heard.Count > 2048) heard.RemoveRange(0, heard.Count - 1024);
                                int p;
                                bool ch;
                                if (level < 0 && JblProtocol.TryParseDeviceInfoBattery(heard.ToArray(), out p, out ch))
                                {
                                    level = p;
                                    charging = ch;
                                    got.Set();
                                }
                            }
                        }
                        catch { }
                    };
                    notify.ValueChanged += handler;
                    IAsyncOperation<GattCommunicationStatus> subOp = notify.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify);
                    OpResult subWait = WaitOp(subOp, 5000);
                    if (subWait != OpResult.Completed) { res.Error = "启用 JBL 通知失败：" + OpFail(subWait); return res; }
                    GattCommunicationStatus subStatus = subOp.GetResults();
                    if (subStatus != GattCommunicationStatus.Success) { res.Error = "启用 JBL 通知失败：" + subStatus; return res; }
                    subscribed = true;

                    IBuffer req = CreateBuffer(new byte[] { 0xAA, 0x11, 0x00 });
                    IAsyncOperation<GattCommunicationStatus> writeOp = write.WriteValueAsync(req, GattWriteOption.WriteWithResponse);
                    OpResult wWait = WaitOp(writeOp, 4000);
                    if (wWait != OpResult.Completed) { res.Error = "写入 JBL 设备信息请求失败：" + OpFail(wWait); return res; }
                    GattCommunicationStatus wStatus = writeOp.GetResults();
                    if (wStatus != GattCommunicationStatus.Success) { res.Error = "写入 JBL 设备信息请求失败：" + wStatus; return res; }

                    got.Wait(Math.Max(800, replyMs));
                    lock (gate)
                    {
                        if (level >= 0)
                        {
                            res.Ok = true;
                            res.Percent = level;
                            res.Charging = charging;
                            return res;
                        }
                    }
                    res.Error = "JBL 未返回电量信息帧（token 0x44 超时）";
                    return res;
                }
                finally
                {
                    try { if (handler != null) notify.ValueChanged -= handler; } catch { }
                    if (subscribed)
                    {
                        try
                        {
                            IAsyncOperation<GattCommunicationStatus> offOp = notify.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.None);
                            WaitOp(offOp, 600);
                        }
                        catch { }
                    }
                    try { got.Dispose(); } catch { }
                }
            }
            catch (Exception ex)
            {
                res.Error = "JBL GATT 读取异常：" + ex.Message;
            }
            finally
            {
                try { if (service != null) service.Dispose(); } catch { }
                try { if (device != null) device.Dispose(); } catch { }
            }
            return res;
        }

        private static GattCharacteristic FindCharacteristic(GattDeviceService service, Guid uuid, out string error)
        {
            error = "";
            IAsyncOperation<GattCharacteristicsResult> op = service.GetCharacteristicsForUuidAsync(uuid, BluetoothCacheMode.Uncached);
            OpResult wr = WaitOp(op, 6000);
            if (wr != OpResult.Completed) { error = "读取 JBL GATT 特征失败：" + OpFail(wr); return null; }
            GattCharacteristicsResult r = op.GetResults();
            if (r == null || r.Status != GattCommunicationStatus.Success)
            {
                error = "读取 JBL GATT 特征失败：" + (r != null ? r.Status.ToString() : "null");
                return null;
            }
            var chars = r.Characteristics;
            if (chars == null || chars.Count == 0)
            {
                error = "未找到 JBL GATT 特征（" + uuid.ToString() + "）";
                return null;
            }
            return chars[0];
        }

        private enum OpResult { Completed, Error, Canceled, Timeout, Exception }

        private static string OpFail(OpResult r)
        {
            switch (r)
            {
                case OpResult.Error: return "系统返回错误";
                case OpResult.Canceled: return "操作被取消";
                case OpResult.Timeout: return "超时";
                case OpResult.Exception: return "调用异常";
                default: return "";
            }
        }

        private static OpResult WaitOp<T>(IAsyncOperation<T> op, int timeoutMs)
        {
            if (op == null) return OpResult.Error;
            try
            {
                int waited = 0;
                while (waited < timeoutMs)
                {
                    AsyncStatus st = op.Status;
                    if (st == AsyncStatus.Completed) return OpResult.Completed;
                    if (st == AsyncStatus.Error) return OpResult.Error;
                    if (st == AsyncStatus.Canceled) return OpResult.Canceled;
                    Thread.Sleep(20);
                    waited += 20;
                }
                try { op.Cancel(); } catch { }
                return OpResult.Timeout;
            }
            catch { return OpResult.Exception; }
        }

        private static IBuffer CreateBuffer(byte[] data)
        {
            DataWriter w = new DataWriter();
            try
            {
                w.WriteBytes(data);
                return w.DetachBuffer();
            }
            finally { w.Dispose(); }
        }

        private static byte[] BufferToBytes(IBuffer buffer)
        {
            if (buffer == null) return new byte[0];
            uint len = buffer.Length;
            if (len == 0 || len > 4096) return new byte[0];
            byte[] data = new byte[(int)len];
            DataReader r = DataReader.FromBuffer(buffer);
            try { r.ReadBytes(data); }
            finally { r.Dispose(); }
            return data;
        }
#else
        public static JblBleBatteryResult Query(ulong classicAddress, string modelPid, int scanMs, int replyMs)
        {
            return new JblBleBatteryResult
            {
                Error = "当前构建未启用 WinRT BLE 广播读取（需要 Windows 10/11 的 WinMetadata 与 System.Runtime.WindowsRuntime）"
            };
        }

        public static JblBleBatteryResult QueryCoarseAdvertisement(ulong classicAddress, string modelPid, int scanMs)
        {
            return new JblBleBatteryResult
            {
                Error = "当前构建未启用 WinRT BLE 广播读取（需要 Windows 10/11 的 WinMetadata 与 System.Runtime.WindowsRuntime）"
            };
        }
#endif
    }
}