using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;

namespace PeripheralBattery
{
    /// <summary>
    /// 当前活动网络名称（参考华为电脑管家「WLAN: SSID / 有线网络」的展示方式）：
    ///   · 通过 WLAN API 读取已连接 Wi-Fi 的 SSID（不调用外部进程）；
    ///   · 有线连接显示「有线网络」；无网络返回「当前无网络」。
    /// </summary>
    public static class NetworkInfo
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct WLAN_INTERFACE_INFO
        {
            public Guid InterfaceGuid;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string strInterfaceDescription;
            public int isState;
        }

        [DllImport("wlanapi.dll")]
        private static extern int WlanOpenHandle(uint dwClientVersion, IntPtr pReserved, out uint pdwNegotiatedVersion, out IntPtr phClientHandle);

        [DllImport("wlanapi.dll")]
        private static extern int WlanEnumInterfaces(IntPtr hClientHandle, IntPtr pReserved, out IntPtr ppInterfaceList);

        [DllImport("wlanapi.dll")]
        private static extern int WlanQueryInterface(IntPtr hClientHandle, ref Guid pInterfaceGuid, int opCode, IntPtr pReserved,
            out int pdwDataSize, out IntPtr ppData, out int pWlanOpcodeValueType);

        [DllImport("wlanapi.dll")]
        private static extern void WlanFreeMemory(IntPtr pMemory);

        [DllImport("wlanapi.dll")]
        private static extern int WlanCloseHandle(IntPtr hClientHandle, IntPtr pReserved);

        public static bool HasNetwork()
        {
            try { return NetworkInterface.GetIsNetworkAvailable(); }
            catch { return true; }
        }

        private static string TryGetWlanSsid()
        {
            IntPtr handle = IntPtr.Zero;
            try
            {
                uint negotiated;
                if (WlanOpenHandle(2, IntPtr.Zero, out negotiated, out handle) != 0 || handle == IntPtr.Zero) return "";
                IntPtr listPtr;
                if (WlanEnumInterfaces(handle, IntPtr.Zero, out listPtr) != 0 || listPtr == IntPtr.Zero) return "";
                try
                {
                    int count = Marshal.ReadInt32(listPtr, 0);
                    int itemSize = Marshal.SizeOf(typeof(WLAN_INTERFACE_INFO));
                    IntPtr basePtr = IntPtr.Add(listPtr, 8);
                    for (int i = 0; i < count; i++)
                    {
                        WLAN_INTERFACE_INFO info = (WLAN_INTERFACE_INFO)Marshal.PtrToStructure(IntPtr.Add(basePtr, i * itemSize), typeof(WLAN_INTERFACE_INFO));
                        if (info.isState != 1) continue; // wlan_interface_state_connected
                        IntPtr dataPtr;
                        int dataSize, opcodeType;
                        Guid g = info.InterfaceGuid;
                        // wlan_intf_opcode_current_connection = 7
                        if (WlanQueryInterface(handle, ref g, 7, IntPtr.Zero, out dataSize, out dataPtr, out opcodeType) != 0 || dataPtr == IntPtr.Zero) continue;
                        try
                        {
                            // WLAN_CONNECTION_ATTRIBUTES：4 字节状态 + 4 字节模式 + WLAN_SSID(4 字节长度 + 32 字节 SSID)
                            int len = Marshal.ReadInt32(dataPtr, 8);
                            if (len < 0) len = 0;
                            if (len > 32) len = 32;
                            if (len == 0) continue;
                            byte[] buf = new byte[len];
                            Marshal.Copy(IntPtr.Add(dataPtr, 12), buf, 0, len);
                            string ssid = Encoding.UTF8.GetString(buf).Trim('\0', ' ');
                            if (ssid.Length > 0) return ssid;
                        }
                        finally { WlanFreeMemory(dataPtr); }
                    }
                }
                finally { if (listPtr != IntPtr.Zero) WlanFreeMemory(listPtr); }
            }
            catch { }
            finally { if (handle != IntPtr.Zero) { try { WlanCloseHandle(handle, IntPtr.Zero); } catch { } } }
            return "";
        }

        public static string GetActiveNetworkName()
        {
            bool any = false, wired = false, wireless = false;
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface ni = nics[i];
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    IPInterfaceProperties props;
                    try { props = ni.GetIPProperties(); } catch { continue; }
                    bool hasIp = false;
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                        { hasIp = true; break; }
                    }
                    if (!hasIp) continue;
                    any = true;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) wireless = true;
                    else if (ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet
                        || ni.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet
                        || ni.NetworkInterfaceType == NetworkInterfaceType.FastEthernetFx
                        || ni.NetworkInterfaceType == NetworkInterfaceType.FastEthernetT
                        || ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet3Megabit) wired = true;
                    else wired = true;
                }
            }
            catch { }
            string ssid = wireless || any ? TryGetWlanSsid() : "";
            if (!any && string.IsNullOrEmpty(ssid) && !HasNetwork()) return "当前无网络";
            if (!string.IsNullOrEmpty(ssid)) return "WLAN: " + ssid;
            if (wireless && !wired) return "WLAN";
            if (wired) return "有线网络";
            if (any) return "当前网络";
            return HasNetwork() ? "当前网络" : "当前无网络";
        }
    }
}
