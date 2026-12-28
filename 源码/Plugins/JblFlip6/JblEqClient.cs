using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Microsoft.Win32;
#if WINRT_BLE
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Foundation;
using Windows.Storage.Streams;
#endif

namespace PeripheralBattery
{
    public sealed class JblEqResult
    {
        public bool Ok;
        public bool AckOnly;
        public bool TransportFailure;
        public string Error = "";
        public string Source = "JBL Portable 官方 SimpleEQ 协议（命令 108/109/110）";
        public string RawHex = "";
        public JblEqState State;
        /// <summary>Feedback Tone 状态：-1 未知，0 关，1 开。</summary>
        public int FeedbackTone = -1;
        /// <summary>PartyBoost 设备角色（DeviceRole）：PartyRoleNotRead 表示本次未读取；-1 未知；0–3 为便携音响角色。</summary>
        public const int PartyRoleNotRead = -999;
        public int PartyRole = PartyRoleNotRead;
        public string PartyRawHex = "";
    }

    /// <summary>
    /// JBL Flip 6 官方控制客户端（v18.18）：
    /// 通道：BLE 侧 JBL 自定义 GATT 服务 65786365-6C70-6F69-6E74-2E636F6D0000
    ///   （0001 Notify/Read，0002 Write/WriteWithoutResponse）。官方 Android App 走经典蓝牙上的
    ///   GATT over BR/EDR，Windows 桌面不开放该通道；但 Flip 6 的 BLE 侧暴露了同一服务与同一套
    ///   BaseCommand 帧（AA cmd len payload），实机已读写成功。
    /// 自研连接协议（v18.18）：GATT 连接与订阅成功后先做掌外 Link v1（ZW-Link/JBL v1）握手；
    ///   每条控制命令先封装为带帧头 ZL、CRC16、序号与操作码的请求帧，再下发其中的 JBL 原生 AA 帧；
    ///   收到回复后封装为同序号响应帧校验，并支持同会话重试（FlagRetry）、每 12 秒心跳保活与统计；
    ///   音响固件只识别原生 AA 帧，因此新协议是掌外这一侧的应用层链路/会话层，不改变音响固件协议。
    /// 连接速度（v18.15）：保留 v18.10 真机验证过的「切主动扫描拿一条新的 Flip 6 广播地址 → 暂停本软件
    ///   全部 BLE 扫描让射频独占建链 → 非缓存服务发现」顺序（不再复用被动监听缓存地址，
    ///   避免跳过主动扫描唤醒导致服务发现失败）；所有等待改为真实计时（修复 Sleep(20) 累计导致超时
    ///   被放大约 1.5 倍）；最多重试 5 次（每次最长约 12.5 秒），关闭页面时可立即取消等待。
    ///   会话存续期间复用连接/服务/订阅/通知缓存，后续读写不重新连接。
    /// 命令：SimpleEQ 108 读 / 109 答 / 110 写（-2…+2 有符号档位）；Feedback Tone 101 读 / 102 答 / 103 写。
    /// </summary>
    public static class JblEqClient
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

        /// <summary>检测系统是否为已配对的 JBL 音响枚举出了经典蓝牙 GATT 自定义服务节点（诊断用）。</summary>
        public static bool HasClassicGattServiceNode()
        {
            try
            {
                using (RegistryKey bth = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\BTHENUM"))
                {
                    if (bth == null) return false;
                    string[] names = bth.GetSubKeyNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        string n = names[i];
                        if (n != null && n.IndexOf("{65786365-6c70-6f69-6e74-2e", StringComparison.OrdinalIgnoreCase) >= 0)
                            return true;
                    }
                }
            }
            catch { }
            return false;
        }

#if WINRT_BLE
        private const ushort HarmanCompanyId = 0x0057;
        private const ushort Flip6Pid = 0x204F;
        // v18.30：Windows 对这台 Flip 6 的 BLE GATT 服务发现经常前几次无响应、后续才成功（实测第 2–8 次成功）。
        // 旧配置只试 2 次且 10 秒就放弃，几乎必然失败；这里给 5 次 × 12.5 秒，并让每次请求自然结束不中途取消。
        private const int MaxAttemptsConst = 5;
        private const int FirstAddressWaitMs = 3500;
        private const int RetryAddressWaitMs = 1800;
        private const int ConnectTimeoutMs = 3000;
        private const int ServiceTimeoutMs = 12500;
        private const int CharacteristicTimeoutMs = 5000;
        private const int CccdTimeoutMs = 5000;
        private const int RetryGapMs = 700;
        private static readonly Guid ServiceUuid = new Guid("65786365-6c70-6f69-6e74-2e636f6d0000");
        private static readonly Guid NotifyUuid = new Guid("65786365-6c70-6f69-6e74-2e636f6d0001");
        private static readonly Guid WriteUuid = new Guid("65786365-6c70-6f69-6e74-2e636f6d0002");

        private static readonly object Gate = new object();
        private static Session _session;
        private static int _cancelGeneration;
        private static volatile int _activeGen;
        /// <summary>最近一次状态文字（供设置页显示重试进度）。</summary>
        public static volatile string ProgressText = "";
        /// <summary>掌外 Link v1 协议摘要（标题栏/状态栏/自检读取，不在 UI 线程抢 Gate 锁）。</summary>
        public static volatile string LinkSummaryText = JblLinkProtocol.DisplayName + "（" + JblLinkProtocol.WireName + "）· 未握手";
        public static volatile string LinkHeaderText = JblLinkProtocol.DisplayName + "（自研链路层）· 等待握手";
        public static volatile bool LinkReady = false;
        public static int MaxAttempts { get { return MaxAttemptsConst; } }

        /// <summary>把 GATT 连接各阶段耗时写入 data\poll.log（前缀 jbl gatt:），便于定位连接慢在哪一步。</summary>
        private static void Diag(string msg)
        {
            try
            {
                string text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  jbl gatt: " + msg + Environment.NewLine;
                using (FileStream fs = new FileStream(AppPaths.LogPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(text);
                    fs.Write(bytes, 0, bytes.Length);
                }
            }
            catch { }
        }

        /// <summary>关闭页面时请求中止尚在等待广播/重试的连接（不阻塞 UI，由工作线程自行收尾并恢复扫描）。</summary>
        public static void CancelPending()
        {
            Interlocked.Increment(ref _cancelGeneration);
        }

        public static JblEqResult ReadCurrent(int scanMs, int replyMs)
        {
            return Run(delegate(Session s)
            {
                return ReadEqOn(s, replyMs);
            });
        }

        /// <summary>一次会话读取官方 SimpleEQ、Feedback Tone 与 PartyBoost 角色状态（设备设置页打开时调用）。</summary>
        public static JblEqResult ReadAll(int scanMs, int replyMs)
        {
            return Run(delegate(Session s)
            {
                JblEqResult eq = ReadEqOn(s, replyMs);
                if (eq.Ok)
                {
                    JblEqResult fb = ReadFeedbackOn(s, 1400);
                    if (fb.Ok) eq.FeedbackTone = fb.FeedbackTone;
                    JblEqResult pb = ReadPartyOn(s, 1400);
                    if (pb.Ok)
                    {
                        eq.PartyRole = pb.PartyRole;
                        eq.PartyRawHex = pb.PartyRawHex;
                    }
                    return eq;
                }
                // EQ 读取失败时也尝试一次 Feedback Tone，便于确认究竟是整个通道不通还是单条命令失败
                if (!eq.TransportFailure)
                {
                    JblEqResult fb2 = ReadFeedbackOn(s, 1400);
                    if (fb2.Ok)
                    {
                        JblEqResult r = new JblEqResult();
                        r.Ok = true;
                        r.FeedbackTone = fb2.FeedbackTone;
                        r.State = null;
                        r.RawHex = fb2.RawHex;
                        r.Source = "JBL Portable 官方 Feedback Tone 协议（命令 101 → 102）";
                        JblEqResult pb2 = ReadPartyOn(s, 1400);
                        if (pb2.Ok)
                        {
                            r.PartyRole = pb2.PartyRole;
                            r.PartyRawHex = pb2.PartyRawHex;
                        }
                        return r;
                    }
                }
                return eq;
            });
        }

        /// <summary>读取 PartyBoost 当前角色（官方 RoleCheckCommand：AA 17 00 → AA 16 01 role）。</summary>
        public static JblEqResult ReadPartyBoost(int scanMs, int replyMs)
        {
            return Run(delegate(Session s)
            {
                return ReadPartyOn(s, replyMs);
            });
        }

        /// <summary>开启/关闭 PartyBoost（官方 SetLinkModeCommand：AA 6A 01 00/01 → AA 6B 01 role，并回读角色确认）。</summary>
        public static JblEqResult SetPartyBoost(bool on, int scanMs, int replyMs)
        {
            return Run(delegate(Session s)
            {
                return SetPartyOn(s, on, replyMs);
            });
        }

        /// <summary>写入官方自定义均衡器；档位为有符号 -2…+2，与 JBL Portable 界面一致。</summary>
        public static JblEqResult ApplyCustom(int bassLevel, int midLevel, int trebleLevel, int scanMs, int replyMs)
        {
            byte[] frame = JblEqProtocol.BuildCustomLevelFrame(bassLevel, midLevel, trebleLevel);
            return Run(delegate(Session s)
            {
                return SetEqOn(s, JblLinkProtocol.OpSetEq, frame, replyMs);
            });
        }

        public static JblEqResult ResetDefault(int scanMs, int replyMs)
        {
            byte[] frame = JblEqProtocol.BuildDefaultFrame();
            return Run(delegate(Session s)
            {
                return SetEqOn(s, JblLinkProtocol.OpResetEq, frame, replyMs);
            });
        }

        public static JblEqResult SetFeedbackTone(bool on, int scanMs, int replyMs)
        {
            return Run(delegate(Session s)
            {
                return SetFeedbackOn(s, on, replyMs);
            });
        }

        /// <summary>关闭复用的 GATT 会话并释放主动扫描引用（关闭设备设置页/退出自检时调用）。</summary>
        public static void CloseSession()
        {
            lock (Gate)
            {
                CloseSessionLocked();
            }
        }

        private static void CloseSessionLocked()
        {
            Session s = _session;
            _session = null;
            if (s != null)
            {
                try { s.Close(); } catch { }
            }
            LinkReady = false;
            LinkSummaryText = JblLinkProtocol.DisplayName + "（" + JblLinkProtocol.WireName + "）· 未握手";
            LinkHeaderText = JblLinkProtocol.DisplayName + "（自研链路层）· 等待握手";
        }

        private static void PublishLink(Session s)
        {
            try
            {
                if (s != null && s.Link != null)
                {
                    LinkReady = s.Link.Ready;
                    LinkSummaryText = s.Link.Summary;
                    LinkHeaderText = s.Link.HeaderText;
                    return;
                }
            }
            catch { }
            LinkReady = false;
            LinkSummaryText = JblLinkProtocol.DisplayName + "（" + JblLinkProtocol.WireName + "）· 未握手";
            LinkHeaderText = JblLinkProtocol.DisplayName + "（自研链路层）· 等待握手";
        }

        /// <summary>
        /// 保活探测（由设置页空闲时每 12 秒调用）：只复用已有 GATT 会话，不主动新建连接。
        /// 经掌外 Link 的 HEARTBEAT 帧发送官方 RoleCheck（23 → 22），既确认链路仍可用，也顺带刷新 PartyBoost 角色。
        /// 失败时最多同会话重试一次，仍失败则关闭旧会话，交由下次操作重新建链。
        /// </summary>
        public static bool Heartbeat(out int role, out string error)
        {
            role = JblEqResult.PartyRoleNotRead;
            error = "";
            lock (Gate)
            {
                int myGen = _cancelGeneration;
                _activeGen = myGen;
                Session s = _session;
                if (s == null || !s.IsUsable)
                {
                    error = "掌外 Link 会话未建立或已断开";
                    return false;
                }
                JblEqResult last = null;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    if (myGen != _cancelGeneration) { error = "已取消"; return false; }
                    last = ReadPartyCore(s, 1100, JblLinkProtocol.OpHeartbeat, true);
                    if (last != null && last.Ok)
                    {
                        role = last.PartyRole;
                        error = "";
                        PublishLink(s);
                        return true;
                    }
                    if (last == null || !last.TransportFailure) break;
                    if (attempt == 0 && s.Link != null)
                    {
                        s.Link.MarkRetry();
                        Diag("heartbeat retry on same link: " + (last.Error ?? ""));
                    }
                }
                error = last != null && !string.IsNullOrEmpty(last.Error) ? last.Error : "掌外 Link 保活失败";
                if (last == null || last.TransportFailure) CloseSessionLocked();
                return false;
            }
        }

        // ───────────────────────── 会话与操作 ─────────────────────────

        private static JblEqResult Run(Func<Session, JblEqResult> action)
        {
            lock (Gate)
            {
                int myGen = _cancelGeneration;
                _activeGen = myGen;
                JblEqResult last = null;
                for (int pass = 0; pass < 2; pass++)
                {
                    if (myGen != _cancelGeneration) return new JblEqResult { Error = "已取消连接", TransportFailure = true };
                    if (_session != null && !_session.IsUsable)
                    {
                        CloseSessionLocked();
                    }
                    if (_session == null)
                    {
                        JblEqResult openFail;
                        Session s = OpenSession(out openFail, myGen);
                        if (s == null)
                        {
                            return openFail ?? new JblEqResult { Error = "无法连接 JBL Flip 6 的官方控制通道", TransportFailure = true };
                        }
                        _session = s;
                    }
                    // 每个 GATT 会话内允许同会话重试一次（掌外 Link FlagRetry，命令均为幂等设置/读取）；
                    // 仍为传输失败才关闭会话重新建链，减少偶发丢通知导致的整段重连。
                    for (int same = 0; same < 2; same++)
                    {
                        if (myGen != _cancelGeneration)
                        {
                            CloseSessionLocked();
                            return new JblEqResult { Error = "已取消连接", TransportFailure = true };
                        }
                        JblEqResult r = action(_session);
                        if (r == null) r = new JblEqResult { Error = "没有返回结果" };
                        if (r.Ok)
                        {
                            PublishLink(_session);
                            return r;
                        }
                        last = r;
                        if (!r.TransportFailure || myGen != _cancelGeneration)
                        {
                            PublishLink(_session);
                            return r;
                        }
                        if (same == 0 && _session != null && _session.IsUsable && _session.Link != null)
                        {
                            _session.Link.MarkRetry();
                            Diag("same-link retry pass=" + pass + ": " + (r.Error ?? ""));
                            Thread.Sleep(140);
                            continue;
                        }
                        break;
                    }
                    // 用户关闭页面/取消时不再重开下一轮完整连接
                    bool retry = last != null && last.TransportFailure && myGen == _cancelGeneration;
                    CloseSessionLocked();
                    if (!retry) return last ?? new JblEqResult { Error = "操作失败" };
                }
                return last ?? new JblEqResult { Error = "操作失败" };
            }
        }

        private static JblEqResult ReadEqOn(Session s, int replyMs)
        {
            JblEqResult res = new JblEqResult();
            res.Source = "JBL Portable 官方 SimpleEQ 协议（命令 108 → 109）";
            string err;
            bool transport;
            if (!s.WriteOp(JblLinkProtocol.OpReadEq, JblEqProtocol.BuildRequestFrame(), out err, out transport))
            {
                res.Error = err;
                res.TransportFailure = transport;
                return res;
            }
            JblEqState st;
            byte[] raw;
            bool ok = WaitFor<JblEqState>(s, replyMs, ParseEqFrame, out st, out raw);
            res.RawHex = JblEqProtocol.ToHex(raw);
            if (ok && st != null)
            {
                res.Ok = true;
                res.State = st;
                return res;
            }
            res.Error = "已写入读取命令（AA 6C 01 00），但音响未返回 EQ 状态帧（命令 109 超时）";
            res.TransportFailure = true;
            return res;
        }

        private static JblEqResult SetEqOn(Session s, byte op, byte[] frame, int replyMs)
        {
            JblEqResult res = new JblEqResult();
            res.Source = "JBL Portable 官方 SimpleEQ 协议（命令 110 → ACK → 109 回读）";
            string err;
            bool transport;
            if (!s.WriteOp(op, frame, out err, out transport))
            {
                res.Error = err;
                res.TransportFailure = transport;
                return res;
            }
            JblEqState st;
            byte[] raw;
            bool ack = WaitFor<JblEqState>(s, 2000, ParseSetEqAckOrState, out st, out raw);
            res.RawHex = JblEqProtocol.ToHex(raw);
            if (!ack && st == null)
            {
                res.Error = "设置帧已写入，但音响未返回 ACK / EQ 状态（2.0 秒超时），无法确认是否生效";
                res.TransportFailure = true;
                return res;
            }
            if (st != null)
            {
                res.Ok = true;
                res.State = st;
                return res;
            }
            // 已收到 ACK（官方 SetSimpleEqCommand 以 AA 00 02 6E 00 确认）：同会话再发 108 回读最终状态
            if (s.WriteOp(JblLinkProtocol.OpReadEq, JblEqProtocol.BuildRequestFrame(), out err, out transport))
            {
                JblEqState st2;
                byte[] raw2;
                if (WaitFor<JblEqState>(s, replyMs, ParseEqFrame, out st2, out raw2) && st2 != null)
                {
                    res.Ok = true;
                    res.State = st2;
                    res.RawHex = JblEqProtocol.ToHex(raw2);
                    res.AckOnly = false;
                    return res;
                }
            }
            res.Ok = true;
            res.AckOnly = true;
            res.Source = "JBL Portable 官方 SimpleEQ 协议（命令 110 → ACK 0）";
            return res;
        }

        private static JblEqResult ReadFeedbackOn(Session s, int replyMs)
        {
            JblEqResult res = new JblEqResult();
            res.Source = "JBL Portable 官方 Feedback Tone 协议（命令 101 → 102）";
            string err;
            bool transport;
            if (!s.WriteOp(JblLinkProtocol.OpReadFeedback, JblEqProtocol.BuildFeedbackToneRequestFrame(), out err, out transport))
            {
                res.Error = err;
                res.TransportFailure = transport;
                return res;
            }
            int val;
            byte[] raw;
            bool ok = WaitFor<int>(s, replyMs, ParseFeedbackFrame, out val, out raw);
            res.RawHex = JblEqProtocol.ToHex(raw);
            if (ok)
            {
                res.Ok = true;
                res.FeedbackTone = val;
                return res;
            }
            res.Error = "读取按键提示音失败（命令 102 超时）";
            res.TransportFailure = true;
            return res;
        }

        private static JblEqResult SetFeedbackOn(Session s, bool on, int replyMs)
        {
            JblEqResult res = new JblEqResult();
            res.Source = "JBL Portable 官方 Feedback Tone 协议（命令 103 → ACK）";
            string err;
            bool transport;
            if (!s.WriteOp(JblLinkProtocol.OpSetFeedback, JblEqProtocol.BuildFeedbackToneSetFrame(on), out err, out transport))
            {
                res.Error = err;
                res.TransportFailure = transport;
                return res;
            }
            int val;
            byte[] raw;
            bool ack = WaitFor<int>(s, 1800, ParseFeedbackSetAckOrState, out val, out raw);
            res.RawHex = JblEqProtocol.ToHex(raw);
            // 注意：部分 Flip 6 固件对命令 103 不单独回 AA 00 02 67 00（WriteWithResponse 成功即已写入），
            // 不能把等待超时当成“已成功”；统一以随后的 101/102 回读是否达到目标值作为最终确认。
            int target = on ? 1 : 0;
            res.Ok = true;
            res.AckOnly = true;
            res.FeedbackTone = target; // 仅作兜底；回读命中时会改为确认值并清 AckOnly
            res.Source = ack ? "JBL Portable 官方 Feedback Tone 协议（命令 103 → ACK）"
                : "JBL Portable 官方 Feedback Tone 协议（命令 103 写入 → 101/102 回读确认）";
            byte[] lastRaw = raw;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (attempt > 0) Thread.Sleep(180);
                if (!s.WriteOp(JblLinkProtocol.OpReadFeedback, JblEqProtocol.BuildFeedbackToneRequestFrame(), out err, out transport)) break;
                int v2;
                byte[] raw2;
                int wait = replyMs > 0 ? Math.Min(replyMs, 1400) : 1400;
                if (WaitFor<int>(s, wait, ParseFeedbackFrame, out v2, out raw2))
                {
                    lastRaw = raw2;
                    if (v2 == target)
                    {
                        res.Ok = true;
                        res.FeedbackTone = v2;
                        res.RawHex = JblEqProtocol.ToHex(raw2);
                        res.AckOnly = false;
                        return res;
                    }
                }
            }
            res.RawHex = JblEqProtocol.ToHex(lastRaw);
            if (ack)
            {
                // 收到 103 的 ACK：以目标值 + AckOnly 返回，回读滞后不回滚
                res.Ok = true;
                res.FeedbackTone = target;
                res.AckOnly = true;
                return res;
            }
            res.Ok = false;
            res.Error = "设置按键提示音未生效（未收到 ACK，回读也未达到目标状态）";
            res.TransportFailure = true;
            return res;
        }

        private static JblEqResult ReadPartyOn(Session s, int replyMs)
        {
            return ReadPartyCore(s, replyMs, JblLinkProtocol.OpReadParty, false);
        }

        private static JblEqResult ReadPartyCore(Session s, int replyMs, byte linkOp, bool heartbeat)
        {
            JblEqResult res = new JblEqResult();
            res.Source = heartbeat
                ? "掌外 Link v1 心跳（HEARTBEAT → 官方 RoleCheck 23 → 22 → HEARTBEAT_ACK）"
                : "JBL Portable 官方 PartyBoost 协议（RoleCheck 命令 23 → 22）";
            string err;
            bool transport;
            if (!s.WriteOp(linkOp, JblEqProtocol.BuildRoleCheckFrame(), out err, out transport))
            {
                res.Error = err;
                res.TransportFailure = transport;
                return res;
            }
            int role;
            byte[] raw;
            int wait = replyMs > 0 ? Math.Min(replyMs, 1600) : 1600;
            bool ok = WaitFor<int>(s, wait, ParseRoleFrame, out role, out raw);
            res.PartyRawHex = JblEqProtocol.ToHex(raw);
            res.RawHex = res.PartyRawHex;
            if (ok)
            {
                res.Ok = true;
                res.PartyRole = role;
                if (heartbeat && s.Link != null)
                {
                    byte hseq;
                    uint hnonce;
                    string herr;
                    byte[] hw = s.Link.BeginHeartbeat(out hseq, out hnonce, out herr);
                    if (hw == null)
                    {
                        res.Ok = false;
                        res.Error = "掌外 Link 心跳协议封装失败：" + herr;
                    }
                    else if (!s.Link.CompleteHeartbeat(hseq, hnonce, role, out herr))
                    {
                        res.Ok = false;
                        res.Error = "掌外 Link 心跳协议确认失败：" + herr;
                    }
                    PublishLink(s);
                }
                return res;
            }
            res.Error = "已写入角色查询命令（AA 17 00），但音响未返回 PartyBoost 角色帧（命令 22 超时）";
            res.TransportFailure = true;
            return res;
        }

        private static JblEqResult SetPartyOn(Session s, bool on, int replyMs)
        {
            JblEqResult res = new JblEqResult();
            res.Source = "JBL Portable 官方 PartyBoost 协议（SetLinkMode 命令 106 → 107，并回读角色 23 → 22）";
            string err;
            bool transport;
            if (!s.WriteOp(JblLinkProtocol.OpSetParty, JblEqProtocol.BuildLinkModeFrame(on), out err, out transport))
            {
                res.Error = err;
                res.TransportFailure = transport;
                return res;
            }
            int statusRole = JblEqResult.PartyRoleNotRead;
            int val;
            byte[] raw;
            bool statusOk = WaitFor<int>(s, 1800, ParseLinkModeStatusOrAck, out val, out raw);
            res.RawHex = JblEqProtocol.ToHex(raw);
            if (statusOk && val != JblEqResult.PartyRoleNotRead) statusRole = val;

            // 无论是否收到 107 状态帧，都在同会话用官方 RoleCheck（23 → 22）回读最终角色确认
            int confirmed = JblEqResult.PartyRoleNotRead;
            byte[] readRaw = new byte[0];
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (attempt > 0) Thread.Sleep(160);
                string rerr;
                bool rtransport;
                if (!s.WriteOp(JblLinkProtocol.OpReadParty, JblEqProtocol.BuildRoleCheckFrame(), out rerr, out rtransport)) break;
                int role;
                byte[] rraw;
                int wait = replyMs > 0 ? Math.Min(replyMs, 1500) : 1500;
                if (WaitFor<int>(s, wait, ParseRoleFrame, out role, out rraw))
                {
                    confirmed = role;
                    readRaw = rraw;
                    break;
                }
            }
            if (readRaw.Length > 0) res.PartyRawHex = JblEqProtocol.ToHex(readRaw);
            int finalRole = confirmed != JblEqResult.PartyRoleNotRead ? confirmed : statusRole;
            if (finalRole == JblEqResult.PartyRoleNotRead)
            {
                res.Error = "已发送 PartyBoost " + (on ? "开启" : "关闭") + " 命令，但未收到 107 状态帧，角色回读也超时，无法确认是否生效";
                res.TransportFailure = true;
                return res;
            }
            res.PartyRole = finalRole;
            if (JblEqProtocol.MatchesPartyTarget(on, finalRole))
            {
                res.Ok = true;
                res.AckOnly = confirmed == JblEqResult.PartyRoleNotRead;
                res.Source = confirmed != JblEqResult.PartyRoleNotRead
                    ? "JBL Portable 官方 PartyBoost 协议（命令 106 → 107 → 角色回读 23/22）"
                    : "JBL Portable 官方 PartyBoost 协议（命令 106 → 107 状态帧）";
                return res;
            }
            res.Ok = false;
            res.Error = "音响返回角色「" + JblEqProtocol.RoleName(finalRole) + "」（值 " + finalRole + "），与目标「"
                + (on ? "开启" : "关闭") + "」不一致";
            res.TransportFailure = false; // 设备已明确回应，不重连重试
            return res;
        }

        private delegate bool FrameParser<T>(byte[] data, out T value);

        private static bool ParseEqFrame(byte[] data, out JblEqState st)
        {
            return JblEqProtocol.TryParseResponse(data, out st);
        }

        private static bool ParseSetEqAckOrState(byte[] data, out JblEqState st)
        {
            st = null;
            // 先认 ACK（AA 00 02 6E 00）：收到 ACK 后统一在同会话发 108 回读最终状态，避免把迟到/旧通知误当新状态
            if (JblEqProtocol.TryParseAckFor(data, JblEqProtocol.CmdSetEq)) return true;
            JblEqState tmp;
            if (JblEqProtocol.TryParseResponse(data, out tmp)) { st = null; return true; } // 仅回状态帧的固件：仍走一次回读
            return false;
        }

        private static bool ParseFeedbackFrame(byte[] data, out int val)
        {
            return JblEqProtocol.TryParseFeedbackTone(data, out val);
        }

        private static bool ParseFeedbackSetAckOrState(byte[] data, out int val)
        {
            val = -1;
            // 先认 ACK（AA 00 02 67 00），收到后由调用方清空缓冲再发 101 回读，避免把上一命令迟到通知当新状态
            if (JblEqProtocol.TryParseAckFor(data, JblEqProtocol.CmdSetFeedbackTone)) return true;
            int tmp;
            if (JblEqProtocol.TryParseFeedbackTone(data, out tmp)) { val = -1; return true; }
            return false;
        }

        private static bool ParseRoleFrame(byte[] data, out int role)
        {
            return JblEqProtocol.TryParseRole(data, out role);
        }

        private static bool ParseLinkModeStatusOrAck(byte[] data, out int role)
        {
            // 优先 107 LINK_MODE_STATUS（AA 6B 01 role），其次是 ACK（AA 00 02 6A 00）
            if (JblEqProtocol.TryParseLinkModeStatus(data, out role)) return true;
            role = JblEqResult.PartyRoleNotRead;
            if (JblEqProtocol.TryParseAckFor(data, JblEqProtocol.CmdSetLinkMode)) return true;
            return false;
        }

        private static bool WaitFor<T>(Session s, int timeoutMs, FrameParser<T> parser, out T value, out byte[] raw)
        {
            value = default(T);
            raw = new byte[0];
            int start = Environment.TickCount;
            uint limit = (uint)Math.Max(150, timeoutMs);
            while (unchecked((uint)(Environment.TickCount - start)) < limit)
            {
                if (_cancelGeneration != _activeGen)
                {
                    raw = s.Snapshot();
                    s.CompleteCurrent(JblLinkProtocol.StatusCancelled, raw);
                    return false;
                }
                byte[] snap = s.Snapshot();
                raw = snap;
                if (snap.Length > 0)
                {
                    T parsed;
                    if (parser(snap, out parsed))
                    {
                        s.CompleteCurrent(JblLinkProtocol.StatusOk, snap);
                        value = parsed;
                        return true;
                    }
                }
                Thread.Sleep(12);
            }
            raw = s.Snapshot();
            s.CompleteCurrent(JblLinkProtocol.StatusTimeout, raw);
            return false;
        }

        // ───────────────────────── GATT 会话建立 ─────────────────────────

        private sealed class Session
        {
            public BluetoothLEDevice Device;
            public GattDeviceService Service;
            public GattCharacteristic Notify;
            public GattCharacteristic Write;
            public TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs> Handler;
            public readonly object RxGate = new object();
            public readonly List<byte> Rx = new List<byte>();
            public bool Closed;
            public JblLinkSession Link;
            private byte _curOp;
            private byte _curSeq;
            private bool _hasCurrentOp;
            private readonly object LinkOpGate = new object();

            public bool IsUsable
            {
                get
                {
                    try
                    {
                        return !Closed && Device != null && Service != null && Notify != null && Write != null
                            && Device.ConnectionStatus == BluetoothConnectionStatus.Connected;
                    }
                    catch { return false; }
                }
            }

            public byte[] Snapshot()
            {
                lock (RxGate) { return Rx.ToArray(); }
            }

            public void Append(byte[] chunk)
            {
                if (chunk == null || chunk.Length == 0) return;
                lock (RxGate)
                {
                    Rx.AddRange(chunk);
                    if (Rx.Count > 2048) Rx.RemoveRange(0, Rx.Count - 1024);
                }
            }

            /// <summary>
            /// 经掌外 Link v1 发送一条操作：先把 JBL 原生 AA 帧封装进 ZW-Link REQUEST 帧并校验，
            /// 再通过 GATT 写入原生帧。后续 WaitFor 负责把回复封装成 RESPONSE 并结束该请求。
            /// </summary>
            public bool WriteOp(byte op, byte[] nativeFrame, out string error, out bool transport)
            {
                error = "";
                transport = false;
                if (Link == null)
                {
                    error = "掌外 Link 会话未初始化";
                    return false;
                }
                byte seq;
                string lerr;
                byte[] wire;
                lock (LinkOpGate)
                {
                    wire = Link.BeginRequest(op, nativeFrame, out seq, out lerr);
                }
                if (wire == null)
                {
                    error = "掌外 Link 请求封装失败：" + lerr;
                    return false;
                }
                lock (LinkOpGate)
                {
                    _curOp = op;
                    _curSeq = seq;
                    _hasCurrentOp = true;
                }
                if (!WriteFrame(nativeFrame, out error, out transport))
                {
                    CompleteCurrent(JblLinkProtocol.StatusTransport, new byte[0]);
                    return false;
                }
                return true;
            }

            public void CompleteCurrent(byte status, byte[] raw)
            {
                lock (LinkOpGate)
                {
                    if (!_hasCurrentOp) return;
                    _hasCurrentOp = false;
                }
                JblLinkSession link = Link;
                if (link == null) return;
                string lerr;
                link.CompleteRequest(status, raw, out lerr);
                PublishLink(this);
            }

            public bool WriteFrame(byte[] frame, out string error, out bool transport)
            {
                error = "";
                transport = false;
                try
                {
                    lock (RxGate) { Rx.Clear(); }
                    IBuffer req = CreateBuffer(frame);
                    IAsyncOperation<GattCommunicationStatus> writeOp = Write.WriteValueAsync(req, GattWriteOption.WriteWithResponse);
                    OpResult wWait = WaitOp(writeOp, 4000);
                    if (wWait != OpResult.Completed)
                    {
                        error = "写入 JBL 命令失败：" + OpFail(wWait);
                        transport = true;
                        return false;
                    }
                    GattCommunicationStatus wStatus = writeOp.GetResults();
                    if (wStatus != GattCommunicationStatus.Success)
                    {
                        error = "写入 JBL 命令失败：" + wStatus;
                        transport = true;
                        return false;
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    error = "写入 JBL 命令异常：" + ex.Message;
                    transport = true;
                    return false;
                }
            }

            public void Close()
            {
                if (Closed) return;
                Closed = true;
                try { if (Link != null) Link.Close(); } catch { }
                try
                {
                    try { if (Handler != null && Notify != null) Notify.ValueChanged -= Handler; } catch { }
                    Handler = null;
                    // 留出一点时间让最后一条通知收完，再关 CCCD 通知；随后释放服务/设备
                    try { Thread.Sleep(150); } catch { }
                    try
                    {
                        if (Notify != null)
                        {
                            IAsyncOperation<GattCommunicationStatus> offOp = Notify.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.None);
                            WaitOp(offOp, 1200);
                        }
                    }
                    catch { }
                    try { Thread.Sleep(120); } catch { }
                    try { if (Service != null) Service.Dispose(); } catch { }
                    try { if (Device != null) Device.Dispose(); } catch { }
                }
                finally
                {
                    // 先释放主动扫描引用（此时仍处于 GATT 暂停态，不会立刻重启扫描），再恢复各 BLE 监听器
                    try { JblAdvBatteryWatcher.ReleaseActiveScan(); } catch { }
                    try { BleScanArbiter.ResumeAfterGatt(); } catch { }
                }
            }
        }

private static void DisposeAttempt(ref BluetoothLEDevice device, ref GattDeviceService svc)
        {
            if (svc != null) { try { svc.Dispose(); } catch { } svc = null; }
            if (device != null) { try { device.Dispose(); } catch { } device = null; }
        }

        private static string Secs(int startTick)
        {
            int ms = unchecked((int)(uint)(Environment.TickCount - startTick));
            if (ms < 0) ms = 0;
            return (ms / 1000.0).ToString("0.0");
        }

        private static Session OpenSession(out JblEqResult fail, int myGen)
        {
            fail = null;
            bool paused = false;
            bool activeHeld = false;
            bool handedOff = false;
            int t0 = Environment.TickCount;
            const int maxAttempts = MaxAttemptsConst;
            Diag("open start (gen=" + myGen + ", maxAttempts=" + maxAttempts + ")");
            try
            {
                ProgressText = "正在定位 JBL Flip 6 的蓝牙 LE 广播…";
                ulong addr = 0;
                BluetoothAddressType addrType = BluetoothAddressType.Public;

                BluetoothLEDevice device = null;
                GattDeviceService svc = null;
                Exception lastEx = null;
                bool staleLinkLikely = false;
                bool sawUnreachable = false;

                for (int attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    if (myGen != _cancelGeneration)
                    {
                        DisposeAttempt(ref device, ref svc);
                        ProgressText = "";
                        fail = new JblEqResult { Error = "已取消连接" };
                        return null;
                    }

                    // 没有可用地址（或缓存地址已失效）：恢复扫描，向常驻监听器要一条新的 Flip 6 广播
                    if (addr == 0)
                    {
                        if (paused) { try { BleScanArbiter.ResumeAfterGatt(); } catch { } paused = false; }
                        if (!activeHeld) { JblAdvBatteryWatcher.AcquireActiveScan(); activeHeld = true; }
                        int waitMs = attempt == 1 ? FirstAddressWaitMs : RetryAddressWaitMs;
                        ProgressText = "正在等待 JBL Flip 6 的蓝牙 LE 广播…";
                        if (!JblAdvBatteryWatcher.WaitForLeAddressAfter(DateTime.UtcNow, waitMs, out addr, out addrType) || addr == 0)
                        {
                            addr = 0;
                            Diag("address wait FAIL attempt=" + attempt + " total=" + (int)(uint)(Environment.TickCount - t0) + "ms");
                            if (myGen != _cancelGeneration)
                            {
                                DisposeAttempt(ref device, ref svc);
                                ProgressText = "";
                                fail = new JblEqResult { Error = "已取消连接" };
                                return null;
                            }
                            if (attempt == maxAttempts) break;
                            continue;
                        }
                        Diag("address scan attempt=" + attempt + " total=" + (int)(uint)(Environment.TickCount - t0) + "ms addr=" + addr.ToString("X12") + " type=" + addrType);
                    }

                    // 取得地址后暂停本软件全部 BLE 扫描，让蓝牙射频独占用于 GATT 连接；
                    // 重试期间保持暂停，只有地址失效需要重新扫描时才短暂恢复。
                    if (!paused)
                    {
                        ProgressText = "已发现 Flip 6，正在切换蓝牙连接通道…";
                        BleScanArbiter.PauseForGatt();
                        paused = true;
                        Diag("scan paused " + (int)(uint)(Environment.TickCount - t0) + "ms");
                    }

                    if (myGen != _cancelGeneration)
                    {
                        DisposeAttempt(ref device, ref svc);
                        ProgressText = "";
                        fail = new JblEqResult { Error = "已取消连接" };
                        return null;
                    }

                    DisposeAttempt(ref device, ref svc);
                    ProgressText = "正在连接 JBL 官方控制通道（第 " + attempt + "/" + maxAttempts + " 次）…";
                    int ta = Environment.TickCount;
                    try
                    {
                        IAsyncOperation<BluetoothLEDevice> devOp = BluetoothLEDevice.FromBluetoothAddressAsync(addr, addrType);
                        OpResult dw = WaitOp(devOp, ConnectTimeoutMs, false);
                        if (dw != OpResult.Completed)
                        {
                            Diag("try " + attempt + ": FromBluetoothAddress " + OpFail(dw) + " (+" + (int)(uint)(Environment.TickCount - ta) + "ms)");
                            if (myGen != _cancelGeneration) continue; // 由循环顶部统一返回取消
                            Thread.Sleep(RetryGapMs);
                            continue;
                        }
                        device = devOp.GetResults();
                        if (device == null)
                        {
                            Diag("try " + attempt + ": FromBluetoothAddress null (+" + (int)(uint)(Environment.TickCount - ta) + "ms)");
                            if (myGen != _cancelGeneration) continue;
                            Thread.Sleep(RetryGapMs);
                            continue;
                        }
                        Diag("try " + attempt + ": FromBluetoothAddress ok status=" + device.ConnectionStatus + " (+" + (int)(uint)(Environment.TickCount - ta) + "ms)");

                        // 直接发起非缓存服务发现：GetGattServicesAsync 自身会触发并等待 LE 建链，
                        // 不再额外等待 ConnectionStatus 或占用 GattSession（v18.10 实测 MaintainConnection 对 Flip 6 无增益）
                        ProgressText = "正在发现 JBL 官方服务（第 " + attempt + "/" + maxAttempts + " 次）…";
                        IAsyncOperation<GattDeviceServicesResult> svcOp = device.GetGattServicesAsync(BluetoothCacheMode.Uncached);
                        OpResult sw = WaitOp(svcOp, ServiceTimeoutMs, false);
                        if (sw != OpResult.Completed)
                        {
                            try
                            {
                                if (device != null && device.ConnectionStatus == BluetoothConnectionStatus.Connected)
                                    staleLinkLikely = true;
                            }
                            catch { }
                            Diag("try " + attempt + ": GetGattServices " + OpFail(sw) + " (+" + (int)(uint)(Environment.TickCount - ta) + "ms)");
                            if (myGen != _cancelGeneration) continue;
                            Thread.Sleep(RetryGapMs);
                            continue;
                        }
                        GattDeviceServicesResult svcRes = svcOp.GetResults();
                        if (svcRes == null || svcRes.Status != GattCommunicationStatus.Success || svcRes.Services == null)
                        {
                            lastEx = new Exception(svcRes != null ? ("服务发现状态：" + svcRes.Status) : "服务发现返回空");
                            if (svcRes != null && svcRes.Status == GattCommunicationStatus.Unreachable) sawUnreachable = true;
                            Diag("try " + attempt + ": GetGattServices fail status=" + (svcRes != null ? svcRes.Status.ToString() : "null") + " (+" + (int)(uint)(Environment.TickCount - ta) + "ms)");
                            if (myGen != _cancelGeneration) continue;
                            Thread.Sleep(RetryGapMs);
                            continue;
                        }
                        Diag("try " + attempt + ": GetGattServices ok n=" + svcRes.Services.Count + " (+" + (int)(uint)(Environment.TickCount - ta) + "ms)");
                        var services = svcRes.Services;
                        for (int i = 0; i < services.Count; i++)
                        {
                            GattDeviceService cur = services[i];
                            if (cur == null) continue;
                            if (cur.Uuid == ServiceUuid && svc == null) svc = cur;
                            else { try { cur.Dispose(); } catch { } }
                        }
                        if (svc == null)
                        {
                            lastEx = new Exception("服务列表中没有 JBL 自定义服务");
                            Diag("try " + attempt + ": custom service missing (+" + (int)(uint)(Environment.TickCount - ta) + "ms)");
                            if (myGen != _cancelGeneration) continue;
                            Thread.Sleep(RetryGapMs);
                            continue;
                        }

                        ProgressText = "已发现 JBL 服务，正在订阅官方控制特征（第 " + attempt + "/" + maxAttempts + " 次）…";
                        string err;
                        GattCharacteristic notify = FindCharacteristic(svc, NotifyUuid, out err);
                        if (notify == null)
                        {
                            lastEx = new Exception(err);
                            Diag("try " + attempt + ": notify missing " + err + " (+" + (int)(uint)(Environment.TickCount - ta) + "ms)");
                            if (myGen != _cancelGeneration) continue;
                            Thread.Sleep(RetryGapMs);
                            continue;
                        }
                        GattCharacteristic write = FindCharacteristic(svc, WriteUuid, out err);
                        if (write == null)
                        {
                            lastEx = new Exception(err);
                            Diag("try " + attempt + ": write missing " + err + " (+" + (int)(uint)(Environment.TickCount - ta) + "ms)");
                            if (myGen != _cancelGeneration) continue;
                            Thread.Sleep(RetryGapMs);
                            continue;
                        }

                        Session s = new Session();
                        s.Device = device;
                        s.Service = svc;
                        s.Notify = notify;
                        s.Write = write;
                        s.Handler = delegate(GattCharacteristic sender, GattValueChangedEventArgs args)
                        {
                            try
                            {
                                if (args == null) return;
                                byte[] chunk = BufferToBytes(args.CharacteristicValue);
                                s.Append(chunk);
                            }
                            catch { }
                        };
                        notify.ValueChanged += s.Handler;
                        IAsyncOperation<GattCommunicationStatus> subOp = notify.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify);
                        OpResult subWait = WaitOp(subOp, CccdTimeoutMs);
                        if (subWait != OpResult.Completed || subOp.GetResults() != GattCommunicationStatus.Success)
                        {
                            try { notify.ValueChanged -= s.Handler; } catch { }
                            lastEx = new Exception("启用 JBL 通知失败：" + (subWait == OpResult.Completed ? subOp.GetResults().ToString() : OpFail(subWait)));
                            Diag("try " + attempt + ": subscribe fail " + lastEx.Message + " (+" + (int)(uint)(Environment.TickCount - ta) + "ms)");
                            if (myGen != _cancelGeneration) continue;
                            Thread.Sleep(RetryGapMs);
                            continue;
                        }
                        // 所有权交接：会话持有 device / service，关闭会话时统一释放并恢复扫描
                        JblLinkSession link = new JblLinkSession();
                        string linkErr;
                        if (!link.Handshake(out linkErr))
                        {
                            try { notify.ValueChanged -= s.Handler; } catch { }
                            lastEx = new Exception("掌外 Link v1 握手失败：" + linkErr);
                            Diag("try " + attempt + ": link handshake FAIL " + linkErr + " (+" + (int)(uint)(Environment.TickCount - ta) + "ms)");
                            if (myGen != _cancelGeneration) continue;
                            Thread.Sleep(RetryGapMs);
                            continue;
                        }
                        s.Link = link;
                        PublishLink(s);
                        Diag("try " + attempt + ": link handshake ok session=#" + link.SessionId + " caps=0x" + JblLinkProtocol.SupportedCapabilities.ToString("X2")
                            + " (" + s.Link.Summary + ") (+" + (int)(uint)(Environment.TickCount - ta) + "ms)");
                        handedOff = true;
                        ProgressText = "";
                        Diag("open OK attempt=" + attempt + " total=" + (int)(uint)(Environment.TickCount - t0) + "ms");
                        return s;
                    }
                    catch (Exception ex)
                    {
                        lastEx = ex;
                        Diag("try " + attempt + ": exception " + ex.Message + " (+" + (int)(uint)(Environment.TickCount - ta) + "ms)");
                        if (myGen != _cancelGeneration) continue;
                        Thread.Sleep(RetryGapMs);
                    }
                }

                DisposeAttempt(ref device, ref svc);
                if (myGen != _cancelGeneration)
                {
                    ProgressText = "";
                    fail = new JblEqResult { Error = "已取消连接" };
                    return null;
                }
                Diag("open FAIL total=" + (int)(uint)(Environment.TickCount - t0) + "ms last=" + (lastEx != null ? lastEx.Message : ""));
                ProgressText = "";
                string failHint = sawUnreachable
                    ? "蓝牙链路刚连上就被音响断开（Unreachable）：请先关闭手机上的 JBL Portable / 手机蓝牙，再重启音响；若刚切换过 AirPods 控制导致蓝牙驱动重启，请先重启电脑再试。系统音量控制不受影响。"
                    : (staleLinkLikely
                    ? "检测到 Windows 报告 BLE 已连接但服务列表无响应：请关闭手机 JBL Portable / 手机蓝牙并重启音响；若仍无效请重启电脑蓝牙后再点「重新读取」。系统音量控制不受影响。"
                    : "请关闭手机 JBL Portable / 手机蓝牙后重试；也可重启音响、让音响播放几秒声音唤醒。系统音量控制不受影响。");
                fail = new JblEqResult
                {
                    Error = "未能完成 JBL 自定义 GATT 服务发现（已快速重试 " + maxAttempts + " 次，约 " + Secs(t0) + " 秒，未收到服务列表）。"
                        + failHint + (lastEx != null ? ("最后异常：" + lastEx.Message) : ""),
                    TransportFailure = true
                };
                return null;
            }
            catch (Exception ex)
            {
                ProgressText = "";
                fail = new JblEqResult { Error = "JBL 音效 GATT 操作异常：" + ex.Message, TransportFailure = true };
                return null;
            }
            finally
            {
                if (!handedOff)
                {
                    if (activeHeld) { try { JblAdvBatteryWatcher.ReleaseActiveScan(); } catch { } }
                    if (paused) { try { BleScanArbiter.ResumeAfterGatt(); } catch { } }
                }
            }
        }

        private static GattCharacteristic FindCharacteristic(GattDeviceService service, Guid uuid, out string error)
        {
            error = "";
            try
            {
                IAsyncOperation<GattCharacteristicsResult> op = service.GetCharacteristicsForUuidAsync(uuid, BluetoothCacheMode.Uncached);
                OpResult wr = WaitOp(op, CharacteristicTimeoutMs);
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
            catch (Exception ex)
            {
                error = "读取 JBL GATT 特征异常：" + ex.Message;
                return null;
            }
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

        private static OpResult WaitOp<T>(IAsyncOperation<T> op, int timeoutMs, bool cancelOnTimeout = true)
        {
            if (op == null) return OpResult.Error;
            try
            {
                // 按真实经过时间计时：Thread.Sleep(20) 在 Windows 上实际约 15.6–31ms，
                // 旧写法用「每次 +20ms」累计，会把 8 秒超时放大到约 13 秒，重试 10 次拖到 2 分钟以上。
                int start = Environment.TickCount;
                uint limit = (uint)Math.Max(50, timeoutMs);
                while (true)
                {
                    AsyncStatus st = op.Status;
                    if (st == AsyncStatus.Completed) return OpResult.Completed;
                    if (st == AsyncStatus.Error) return OpResult.Error;
                    if (st == AsyncStatus.Canceled) return OpResult.Canceled;
                    if (_cancelGeneration != _activeGen)
                    {
                        try { op.Cancel(); } catch { }
                        return OpResult.Canceled;
                    }
                    if (unchecked((uint)(Environment.TickCount - start)) >= limit) break;
                    Thread.Sleep(10);
                }
                if (cancelOnTimeout) { try { op.Cancel(); } catch { } }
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
        public static JblEqResult ReadCurrent(int scanMs, int replyMs)
        {
            return new JblEqResult { Error = "当前构建未启用 WinRT BLE（需要 Windows 10/11 的 WinMetadata 与 System.Runtime.WindowsRuntime）" };
        }

        public static JblEqResult ReadAll(int scanMs, int replyMs)
        {
            return ReadCurrent(scanMs, replyMs);
        }

        public static JblEqResult ApplyCustom(int bassLevel, int midLevel, int trebleLevel, int scanMs, int replyMs)
        {
            return new JblEqResult { Error = "当前构建未启用 WinRT BLE（需要 Windows 10/11 的 WinMetadata 与 System.Runtime.WindowsRuntime）" };
        }

        public static JblEqResult ResetDefault(int scanMs, int replyMs)
        {
            return new JblEqResult { Error = "当前构建未启用 WinRT BLE（需要 Windows 10/11 的 WinMetadata 与 System.Runtime.WindowsRuntime）" };
        }

        public static JblEqResult SetFeedbackTone(bool on, int scanMs, int replyMs)
        {
            return new JblEqResult { Error = "当前构建未启用 WinRT BLE（需要 Windows 10/11 的 WinMetadata 与 System.Runtime.WindowsRuntime）" };
        }

        public static JblEqResult ReadPartyBoost(int scanMs, int replyMs)
        {
            return new JblEqResult { Error = "当前构建未启用 WinRT BLE（需要 Windows 10/11 的 WinMetadata 与 System.Runtime.WindowsRuntime）" };
        }

        public static JblEqResult SetPartyBoost(bool on, int scanMs, int replyMs)
        {
            return new JblEqResult { Error = "当前构建未启用 WinRT BLE（需要 Windows 10/11 的 WinMetadata 与 System.Runtime.WindowsRuntime）" };
        }

        public static void CloseSession() { }
#endif
    }
}