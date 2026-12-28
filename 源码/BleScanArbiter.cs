using System;
using System.Threading;

namespace PeripheralBattery
{
    /// <summary>
    /// 全局 BLE 扫描仲裁（v18.10）：
    /// Flip 6 的 BLE GATT 服务发现在主动/被动 BLE 广播扫描同时进行时，会被 Intel 单射频共用链路
    /// 抢占，实测表现为 FromBluetoothAddressAsync 显示 Connected，但 GetGattServicesAsync 一直
    /// 等到超时/Unreachable；先取得广播地址、再彻底停止本软件所有 BLE 扫描，随后只用一次连接即可
    /// 完成服务发现、订阅、写入与读取。音效会话存续期间保持扫描暂停，关闭会话后恢复各监听器。
    /// </summary>
    public static class BleScanArbiter
    {
        private static readonly object Gate = new object();
        private static int _pauseDepth;

        public static bool IsPausedForGatt
        {
            get { lock (Gate) { return _pauseDepth > 0; } }
        }

        /// <summary>暂停本软件全部 BLE 广播扫描，为 JBL GATT 连接让出独占射频并等待调度稳定。</summary>
        public static void PauseForGatt()
        {
            lock (Gate)
            {
                _pauseDepth++;
                if (_pauseDepth > 1) return;
            }
            try { JblAdvBatteryWatcher.SuspendForGatt(); } catch { }
            try { AppleBleReader.SuspendForGatt(); } catch { }
            // 给蓝牙控制器留出停止扫描与建立 LE 连接的时间（实测约 350ms 后首次服务发现可稳定成功）
            Thread.Sleep(350);
        }

        /// <summary>恢复本软件 BLE 扫描（最后一次暂停引用释放时）。</summary>
        public static void ResumeAfterGatt()
        {
            lock (Gate)
            {
                if (_pauseDepth > 0) _pauseDepth--;
                if (_pauseDepth > 0) return;
            }
            try { JblAdvBatteryWatcher.ResumeAfterGatt(); } catch { }
            try { AppleBleReader.ResumeAfterGatt(); } catch { }
        }
    }
}