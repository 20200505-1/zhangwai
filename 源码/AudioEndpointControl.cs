using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace PeripheralBattery
{
    /// <summary>Windows 播放端点音量/静音读取结果。</summary>
    public sealed class AudioEndpointState
    {
        public bool Ok;
        public int VolumePercent = -1;
        public bool Muted;
        public string EndpointName = "";
        public string Error = "";
    }

    /// <summary>一个处于活动状态的 Windows 播放输出设备（v18.22）。</summary>
    public sealed class AudioOutputDevice
    {
        public string Id = "";
        public string Name = "";
        public bool IsDefault;
        /// <summary>v18.38.2：蓝牙 A2DP 端点对应的经典蓝牙地址（12 位大写十六进制，如 30821694F7A8）；非蓝牙端点为空。</summary>
        public string BluetoothAddress = "";
        /// <summary>v18.38.7：端点设备路径是否属于 A2DP 音频服务（0000110B），用于区分 HFP 免提端点。</summary>
        public bool IsA2dpEndpoint;
    }

    /// <summary>
    /// 通过 Windows 核心音频（Core Audio）控制蓝牙音响的播放端点音量与静音。
    /// 蓝牙音响在 Windows 中作为 A2DP 播放端点出现，系统通过 AVRCP 将音量/静音指令发送给音响，
    /// 这是 Windows 上对 Flip 6 等经典蓝牙音响真正可用、可验证的设备控制通道（声道数、绝对音量由系统处理）。
    /// 不修改默认播放设备，不影响其它音频设备；找不到目标音响端点时如实返回失败。
    /// </summary>
    public sealed class AudioEndpointSession : IDisposable
    {
        private enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
        private enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }
        private const int DeviceStateActive = 1;
        private const int ClsCtxAll = 23;
        private const int StgmRead = 0;

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(EDataFlow dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);
            int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
            int RegisterEndpointNotificationCallback(IntPtr pClient);
            int UnregisterEndpointNotificationCallback(IntPtr pClient);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            int GetCount(out uint pcDevices);
            int Item(uint nDevice, out IMMDevice ppDevice);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            int OpenPropertyStore(int stgmAccess, out IPropertyStore ppProperties);
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
            int GetState(out int pdwState);
        }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            int GetCount(out uint cProps);
            int GetAt(uint iProp, out PROPERTYKEY pkey);
            int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
            int SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
            int Commit();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPERTYKEY { public Guid fmtid; public uint pid; }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPVARIANT { public ushort vt; public ushort r1; public ushort r2; public ushort r3; public IntPtr p; public IntPtr p2; }

        // v18.22：系统默认播放设备切换（Windows 公开 COM 类 PolicyConfigClient，Win7~Win11 通用）
        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPolicyConfig
        {
            [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, out IntPtr ppFormat);
            [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bDefault, out IntPtr ppFormat);
            [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName);
            [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pEndpointFormat, IntPtr mixFormat);
            [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
            [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pmftPeriod);
            [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, out IntPtr pMode);
            [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr mode);
            [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, ref PROPERTYKEY key, out PROPVARIANT pv);
            [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, ref PROPERTYKEY key, ref PROPVARIANT pv);
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, ERole eRole);
            [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bVisible);
        }

        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
        private class PolicyConfigClient { }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            int RegisterControlChangeNotify(IntPtr pNotify);
            int UnregisterControlChangeNotify(IntPtr pNotify);
            int GetChannelCount(out uint pnChannelCount);
            int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
            int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
            int GetMasterVolumeLevel(out float pfLevelDB);
            int GetMasterVolumeLevelScalar(out float pfLevel);
            int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
            int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
            int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
            int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
            int GetVolumeStepInfo(out uint pnStep, out uint pnStepCount);
            int VolumeStepUp(ref Guid pguidEventContext);
            int VolumeStepDown(ref Guid pguidEventContext);
            int QueryHardwareSupport(out uint pdwHardwareSupportMask);
            int GetVolumeRange(out float pflVolumeMindB, out float pflVolumeMaxdB, out float pflVolumeIncrementdB);
        }

        private IMMDevice _device;
        private IAudioEndpointVolume _volume;
        private string _endpointName = "";
        private bool _disposed;

        private AudioEndpointSession() { }

        public string EndpointName { get { return _endpointName; } }
        public bool IsOpen { get { return !_disposed && _volume != null; } }

        private static string EndpointFriendlyName(IMMDevice dev)
        {
            IPropertyStore ps = null;
            try
            {
                if (dev == null) return "";
                int hr = dev.OpenPropertyStore(StgmRead, out ps);
                if (hr != 0 || ps == null) return "";
                PROPERTYKEY k = new PROPERTYKEY();
                k.fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"); k.pid = 14;
                PROPVARIANT pv;
                hr = ps.GetValue(ref k, out pv);
                if (hr != 0) return "";
                string s = "";
                if (pv.vt == 31 && pv.p != IntPtr.Zero) s = Marshal.PtrToStringUni(pv.p);
                if (pv.p != IntPtr.Zero) Marshal.FreeCoTaskMem(pv.p);
                return s ?? "";
            }
            catch { return ""; }
            finally
            {
                if (ps != null) { try { Marshal.ReleaseComObject(ps); } catch { } }
            }
        }

        private static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = char.ToLowerInvariant(s[i]);
                if (char.IsLetterOrDigit(c)) sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>端点名与目标设备名的匹配度：越高越匹配，0 表示不匹配。</summary>
        public static int MatchScore(string endpointName, string deviceName)
        {
            string ep = Norm(endpointName);
            string dn = Norm(deviceName);
            if (ep.Length == 0 || dn.Length == 0) return 0;
            // 去掉 Windows 端点常见前缀（扬声器/耳机/headphones/speakers）与设备名里的品牌噪音后比较
            if (ep == dn || ep.EndsWith(dn, StringComparison.Ordinal) || ep.Contains(dn)) return 100;
            // 型号关键词：例如 "JBL Flip 6" → "flip6"；兼容 "JBL Flip 6 Stereo" 等后缀
            string model = dn;
            string[] brands = new string[] { "jbl", "sony", "bose", "apple", "huawei", "samsung", "xiaomi", "marshall", "索尼", "华为", "小米", "荣耀", "漫步者", "声阔", "雷蛇", "罗技", "微软", "联想", "惠普", "前行者" };
            for (int i = 0; i < brands.Length; i++)
            {
                if (model.StartsWith(brands[i], StringComparison.Ordinal) && model.Length > brands[i].Length + 2)
                {
                    string rest = model.Substring(brands[i].Length);
                    if (rest.Length >= 3)
                    {
                        if (ep.Contains(brands[i]) && ep.Contains(rest)) return 90;
                        if (ep.Contains(rest)) return 70;
                    }
                }
            }
            if (dn.Length >= 4 && ep.Contains(dn.Substring(0, Math.Min(dn.Length, 5)))) return 40;
            return 0;
        }

        private static bool SameDeviceId(IMMDevice a, IMMDevice b)
        {
            try
            {
                if (a == null || b == null) return false;
                string ida, idb;
                if (a.GetId(out ida) != 0 || b.GetId(out idb) != 0) return false;
                return string.Equals(ida, idb, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>按设备名打开当前处于活动状态的播放端点；找不到或无法激活时 error 给出原因。</summary>
        public static AudioEndpointSession Open(string deviceName, out string error)
        {
            return OpenInternal(EDataFlow.eRender, deviceName, out error);
        }

        /// <summary>v1.0.3：按设备名打开当前处于活动状态的录音（麦克风）端点，用于耳机麦克风增益与静音控制。</summary>
        public static AudioEndpointSession OpenCapture(string deviceName, out string error)
        {
            return OpenInternal(EDataFlow.eCapture, deviceName, out error);
        }

        private static AudioEndpointSession OpenInternal(EDataFlow flow, string deviceName, out string error)
        {
            error = "";
            bool capture = flow == EDataFlow.eCapture;
            string flowLabel = capture ? "录音" : "播放";
            if (string.IsNullOrEmpty(deviceName)) { error = "设备名为空"; return null; }
            IMMDeviceEnumerator en = null;
            IMMDeviceCollection col = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                string defaultId = "";
                IMMDevice def = null;
                try
                {
                    if (en.GetDefaultAudioEndpoint(flow, capture ? ERole.eCommunications : ERole.eMultimedia, out def) == 0 && def != null)
                        def.GetId(out defaultId);
                }
                catch { }
                int hr = en.EnumAudioEndpoints(flow, DeviceStateActive, out col);
                if (hr != 0 || col == null)
                {
                    error = "系统音频服务暂不可用（0x" + hr.ToString("X8") + "）";
                    return null;
                }
                uint count = 0;
                col.GetCount(out count);
                IMMDevice bestDev = null;
                int bestScore = 0;
                bool bestIsDefault = false;
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice d = null;
                    try
                    {
                        if (col.Item(i, out d) != 0 || d == null) continue;
                        string nm = EndpointFriendlyName(d);
                        int score = MatchScore(nm, deviceName);
                        if (score <= 0) { Marshal.ReleaseComObject(d); continue; }
                        string id = ""; d.GetId(out id);
                        bool isDef = !string.IsNullOrEmpty(defaultId) && string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase);
                        if (score > bestScore || (score == bestScore && isDef && !bestIsDefault))
                        {
                            if (bestDev != null) { try { Marshal.ReleaseComObject(bestDev); } catch { } }
                            bestDev = d;
                            bestScore = score;
                            bestIsDefault = isDef;
                        }
                        else
                        {
                            Marshal.ReleaseComObject(d);
                        }
                    }
                    catch { if (d != null) { try { Marshal.ReleaseComObject(d); } catch { } } }
                }
                if (bestDev == null)
                {
                    error = "未找到处于活动状态的「" + deviceName + "」" + flowLabel + "端点（请确认设备已连接并在系统声音设置中启用）";
                    return null;
                }
                string endpointName = EndpointFriendlyName(bestDev);
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                object o = null;
                int ahr = bestDev.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out o);
                if (ahr != 0 || o == null)
                {
                    try { Marshal.ReleaseComObject(bestDev); } catch { }
                    error = "无法打开音量控制通道（0x" + ahr.ToString("X8") + "）";
                    return null;
                }
                AudioEndpointSession sess = new AudioEndpointSession();
                sess._device = bestDev;
                sess._volume = (IAudioEndpointVolume)o;
                sess._endpointName = endpointName;
                return sess;
            }
            catch (Exception ex)
            {
                error = "访问系统音量失败：" + ex.Message;
                return null;
            }
            finally
            {
                if (col != null) { try { Marshal.ReleaseComObject(col); } catch { } }
                if (en != null) { try { Marshal.ReleaseComObject(en); } catch { } }
            }
        }

        private static readonly object OutputCacheGate = new object();
        private static AudioOutputDevice _cachedDefaultDevice;
        private static DateTime _cachedDefaultAt = DateTime.MinValue;

        /// <summary>
        /// v18.38.2：从播放端点的注册表属性读取蓝牙设备路径（BTHENUM\...\..._PID&xxxx\...&0&30821694F7A8_C00000000），
        /// 提取经典蓝牙地址。Windows 允许给蓝牙音频端点改名（例如 relink脑机３型），仅靠显示名无法与 Apple 规范名卡片关联。
        /// </summary>
        private static string EndpointDevicePath(string endpointId)
        {
            try
            {
                if (string.IsNullOrEmpty(endpointId)) return "";
                int lb = endpointId.LastIndexOf('{');
                int rb = endpointId.LastIndexOf('}');
                if (lb < 0 || rb <= lb) return "";
                string guid = endpointId.Substring(lb + 1, rb - lb - 1);
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\{" + guid + @"}\Properties"))
                {
                    if (k == null) return "";
                    string path = k.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},2") as string;
                    return path ?? "";
                }
            }
            catch { return ""; }
        }

        internal static string ParseBluetoothAddress(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return "";
                int amp = path.LastIndexOf('&');
                string tail = amp >= 0 ? path.Substring(amp + 1) : path;
                int cut = tail.IndexOfAny(new char[] { '_', '\\', '#', '/' });
                if (cut >= 0) tail = tail.Substring(0, cut);
                if (tail.Length != 12) return "";
                for (int i = 0; i < tail.Length; i++)
                    if (!Uri.IsHexDigit(tail[i])) return "";
                return tail.ToUpperInvariant();
            }
            catch { return ""; }
        }

        private static string EndpointBluetoothAddress(string endpointId)
        {
            return ParseBluetoothAddress(EndpointDevicePath(endpointId));
        }

        /// <summary>v18.22：列出全部处于活动状态的 Windows 播放输出设备及当前默认设备。</summary>
        public static List<AudioOutputDevice> ListRenderDevices()
        {
            return ListDevices(EDataFlow.eRender);
        }

        /// <summary>v1.0.3：列出全部处于活动状态的 Windows 录音（麦克风）设备及当前默认通信设备。</summary>
        public static List<AudioOutputDevice> ListCaptureDevices()
        {
            return ListDevices(EDataFlow.eCapture);
        }

        private static List<AudioOutputDevice> ListDevices(EDataFlow flow)
        {
            bool capture = flow == EDataFlow.eCapture;
            List<AudioOutputDevice> list = new List<AudioOutputDevice>();
            IMMDeviceEnumerator en = null;
            IMMDeviceCollection col = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                string defaultId = "";
                IMMDevice def = null;
                try
                {
                    if (en.GetDefaultAudioEndpoint(flow, capture ? ERole.eCommunications : ERole.eMultimedia, out def) == 0 && def != null)
                    {
                        def.GetId(out defaultId);
                        Marshal.ReleaseComObject(def);
                    }
                }
                catch { }
                int hr = en.EnumAudioEndpoints(flow, DeviceStateActive, out col);
                if (hr != 0 || col == null) return list;
                uint count = 0;
                col.GetCount(out count);
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice d = null;
                    try
                    {
                        if (col.Item(i, out d) != 0 || d == null) continue;
                        string id = "";
                        d.GetId(out id);
                        string nm = EndpointFriendlyName(d);
                        if (string.IsNullOrEmpty(nm)) nm = "未命名播放设备";
                        AudioOutputDevice o = new AudioOutputDevice();
                        o.Id = id ?? "";
                        o.Name = nm;
                        o.IsDefault = !string.IsNullOrEmpty(defaultId) && string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase);
                        string devPath = EndpointDevicePath(o.Id);
                        o.BluetoothAddress = ParseBluetoothAddress(devPath);
                        o.IsA2dpEndpoint = devPath.IndexOf("0000110b", StringComparison.OrdinalIgnoreCase) >= 0;
                        list.Add(o);
                    }
                    catch { }
                    finally { if (d != null) { try { Marshal.ReleaseComObject(d); } catch { } } }
                }
                // 默认设备排在最前，其余保持系统枚举顺序
                list.Sort(delegate(AudioOutputDevice a, AudioOutputDevice b)
                {
                    if (a.IsDefault != b.IsDefault) return a.IsDefault ? -1 : 1;
                    return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                });
            }
            catch { }
            finally
            {
                if (col != null) { try { Marshal.ReleaseComObject(col); } catch { } }
                if (en != null) { try { Marshal.ReleaseComObject(en); } catch { } }
            }
            return list;
        }

        /// <summary>按设备名在当前活动的播放端点中选出最匹配项（默认设备优先）；找不到返回 null。</summary>
        public static AudioOutputDevice FindRenderDevice(string deviceName)
        {
            return FindDevice(ListRenderDevices(), deviceName);
        }

        /// <summary>按设备名在当前活动的录音端点中选出最匹配项（默认通信设备优先）；找不到返回 null。</summary>
        public static AudioOutputDevice FindCaptureDevice(string deviceName)
        {
            return FindDevice(ListCaptureDevices(), deviceName);
        }

        private static AudioOutputDevice FindDevice(List<AudioOutputDevice> list, string deviceName)
        {
            if (list == null || list.Count == 0) return null;
            AudioOutputDevice best = null;
            int bestScore = 0;
            for (int i = 0; i < list.Count; i++)
            {
                AudioOutputDevice d = list[i];
                if (d == null) continue;
                int score = MatchScore(d.Name, deviceName);
                if (score > bestScore || (score == bestScore && score > 0 && d.IsDefault && best != null && !best.IsDefault))
                {
                    best = d;
                    bestScore = score;
                }
            }
            return bestScore > 0 ? best : null;
        }

        /// <summary>当前 Windows 默认播放设备名（失败返回空串）。</summary>
        public static string GetDefaultRenderDeviceName()
        {
            List<AudioOutputDevice> list = ListRenderDevices();
            for (int i = 0; i < list.Count; i++)
                if (list[i].IsDefault) return list[i].Name;
            return list.Count > 0 ? list[0].Name : "";
        }

        /// <summary>带短缓存的默认播放设备（名称 + 蓝牙地址），供状态栏/主界面匹配同一设备。</summary>
        public static AudioOutputDevice GetDefaultRenderDeviceCached(int ttlMs)
        {
            lock (OutputCacheGate)
            {
                if (_cachedDefaultAt > DateTime.MinValue
                    && (DateTime.UtcNow - _cachedDefaultAt).TotalMilliseconds < Math.Max(200, ttlMs))
                    return _cachedDefaultDevice;
            }
            AudioOutputDevice found = null;
            List<AudioOutputDevice> list = ListRenderDevices();
            for (int i = 0; i < list.Count; i++)
                if (list[i].IsDefault) { found = list[i]; break; }
            if (found == null && list.Count > 0) found = list[0];
            lock (OutputCacheGate)
            {
                _cachedDefaultDevice = found;
                _cachedDefaultAt = DateTime.UtcNow;
            }
            return found;
        }

        /// <summary>带短缓存的默认播放设备名，供任务栏状态栏等高频刷新处使用。</summary>
        public static string GetDefaultRenderNameCached(int ttlMs)
        {
            AudioOutputDevice d = GetDefaultRenderDeviceCached(ttlMs);
            return d != null ? (d.Name ?? "") : "";
        }

        /// <summary>把指定播放端点切换为 Windows 默认设备（控制台 / 多媒体 / 通信三种角色一并切换）。</summary>
        public static bool SetDefaultRenderDevice(string deviceId, out string error)
        {
            return SetDefaultEndpoint(deviceId, "播放", out error);
        }

        /// <summary>v1.0.3：把指定录音端点设为 Windows 默认麦克风（通信角色优先，同时切换三种角色）。</summary>
        public static bool SetDefaultCaptureDevice(string deviceId, out string error)
        {
            return SetDefaultEndpoint(deviceId, "录音", out error);
        }

        private static bool SetDefaultEndpoint(string deviceId, string flowLabel, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(deviceId)) { error = flowLabel + "设备 ID 为空"; return false; }
            object com = null;
            try
            {
                com = new PolicyConfigClient();
                IPolicyConfig pc = (IPolicyConfig)com;
                int hr = pc.SetDefaultEndpoint(deviceId, ERole.eConsole);
                if (hr != 0)
                {
                    error = "切换默认" + flowLabel + "设备失败（0x" + hr.ToString("X8") + "）";
                    return false;
                }
                int hr2 = pc.SetDefaultEndpoint(deviceId, ERole.eMultimedia);
                int hr3 = pc.SetDefaultEndpoint(deviceId, ERole.eCommunications);
                if (hr2 != 0 && hr3 != 0)
                {
                    error = "已切换控制台默认" + flowLabel + "设备，但多媒体角色切换失败（0x" + hr2.ToString("X8") + "）";
                    return false;
                }
                lock (OutputCacheGate) { _cachedDefaultAt = DateTime.MinValue; _cachedDefaultDevice = null; }
                return true;
            }
            catch (Exception ex)
            {
                error = "切换默认" + flowLabel + "设备失败：" + ex.Message;
                return false;
            }
            finally
            {
                if (com != null) { try { Marshal.ReleaseComObject(com); } catch { } }
            }
        }

        public AudioEndpointState Read()
        {
            AudioEndpointState st = new AudioEndpointState();
            st.EndpointName = _endpointName ?? "";
            try
            {
                if (_disposed || _volume == null) { st.Error = "音量控制会话已关闭"; return st; }
                float v;
                bool m;
                int hr1 = _volume.GetMasterVolumeLevelScalar(out v);
                int hr2 = _volume.GetMute(out m);
                if (hr1 != 0) { st.Error = "读取音量失败（0x" + hr1.ToString("X8") + "）"; return st; }
                st.VolumePercent = (int)Math.Round(Math.Max(0f, Math.Min(1f, v)) * 100f);
                st.Muted = hr2 == 0 && m;
                st.Ok = true;
                return st;
            }
            catch (Exception ex)
            {
                st.Error = "读取音量失败：" + ex.Message;
                return st;
            }
        }

        public bool TrySetVolume(int percent, out string error)
        {
            error = "";
            try
            {
                if (_disposed || _volume == null) { error = "音量控制会话已关闭"; return false; }
                float v = Math.Max(0, Math.Min(100, percent)) / 100f;
                Guid ctx = Guid.Empty;
                int hr = _volume.SetMasterVolumeLevelScalar(v, ref ctx);
                if (hr != 0) { error = "设置音量失败（0x" + hr.ToString("X8") + "）"; return false; }
                return true;
            }
            catch (Exception ex)
            {
                error = "设置音量失败：" + ex.Message;
                return false;
            }
        }

        public bool TrySetMute(bool muted, out string error)
        {
            error = "";
            try
            {
                if (_disposed || _volume == null) { error = "音量控制会话已关闭"; return false; }
                Guid ctx = Guid.Empty;
                int hr = _volume.SetMute(muted, ref ctx);
                if (hr != 0) { error = "设置静音失败（0x" + hr.ToString("X8") + "）"; return false; }
                return true;
            }
            catch (Exception ex)
            {
                error = "设置静音失败：" + ex.Message;
                return false;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { if (_volume != null) Marshal.ReleaseComObject(_volume); } catch { }
            try { if (_device != null) Marshal.ReleaseComObject(_device); } catch { }
            _volume = null;
            _device = null;
        }
    }
}
