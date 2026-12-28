using System;
using System.Runtime.InteropServices;

namespace PeripheralBattery
{
    /// <summary>
    /// v18.6 内存整理：掌外是常驻托盘的小工具，托管堆本身很小，
    /// 但 WinRT 蓝牙监听、多路设备轮询和自绘缓存会让工作集逐步变大；
    /// 在启动稳定后、隐藏到托盘后以及空闲时段做一次轻量回收并释放工作集，
    /// 让任务管理器里的内存占用保持在较低水平。仅在空闲时调用，不影响动画与轮询。
    /// </summary>
    public static class MemoryTidy
    {
        [DllImport("psapi.dll")]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr minSize, IntPtr maxSize);

        private static readonly object _sync = new object();
        private static DateTime _lastTrimUtc = DateTime.MinValue;

        /// <summary>回收托管垃圾并归还空闲工作集。minIntervalMs 用于防止短时间内反复整理。</summary>
        public static void Trim(int minIntervalMs)
        {
            try
            {
                lock (_sync)
                {
                    DateTime now = DateTime.UtcNow;
                    if (minIntervalMs > 0 && _lastTrimUtc != DateTime.MinValue
                        && (now - _lastTrimUtc).TotalMilliseconds < minIntervalMs)
                        return;
                    _lastTrimUtc = now;
                }
                // 托管堆只有几 MB，Gen2 回收很快；关键是随后把空闲页归还给系统。
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                IntPtr h = GetCurrentProcess();
                if (!EmptyWorkingSet(h))
                    SetProcessWorkingSetSize(h, new IntPtr(-1), new IntPtr(-1));
            }
            catch { }
        }
    }
}