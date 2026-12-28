using System;
using System.Collections.Generic;

namespace PeripheralBattery
{
    /// <summary>
    /// v18.19：JBL Flip 6 等粗档位 BLE 广播的充电趋势推断器。
    /// 广播格式 4（0x0057，byte[3]）只携带 Connect_Able / Channel / Device_Battery(3bit) / Role，
    /// 没有硬件充电位；真正的充电位在官方 GATT 命令 AA 13 02 00 44 的回复 bit7 中。
    /// 当 GATT 控制通道不可用、只能读广播时，用「短时间内粗档位连续上升至少 2 次」推断
    /// 可能正在充电，仅作界面提示且会在上升停止后自动过期，绝不冒充硬件充电位。
    /// </summary>
    public sealed class JblChargeTrend
    {
        public const double HoldMinutes = 30.0;       // 最近一次上升后，推断结果最多保留 30 分钟
        public const double MaxRiseGapMinutes = 45.0; // 相邻两次上升允许的最大间隔（覆盖粗档位跨度）
        public const double SessionGapMinutes = 60.0; // 超过该间隔未再收到读数则视为新一轮会话

        public int StartPercent = -1;
        public int PeakPercent = -1;
        public int LastPercent = -1;
        public int RiseSteps = 0;
        public DateTime StartUtc = DateTime.MinValue;
        public DateTime LastSeenUtc = DateTime.MinValue;
        public DateTime LastRiseUtc = DateTime.MinValue;

        public void Reset(int percent, DateTime nowUtc)
        {
            int p = Math.Max(0, Math.Min(100, percent));
            StartPercent = p;
            PeakPercent = p;
            LastPercent = p;
            RiseSteps = 0;
            StartUtc = nowUtc;
            LastSeenUtc = nowUtc;
            LastRiseUtc = DateTime.MinValue;
        }

        private bool CanRise(DateTime nowUtc)
        {
            if (RiseSteps == 0)
                return StartUtc != DateTime.MinValue && (nowUtc - StartUtc).TotalMinutes <= MaxRiseGapMinutes;
            return LastRiseUtc != DateTime.MinValue && (nowUtc - LastRiseUtc).TotalMinutes <= MaxRiseGapMinutes;
        }

        /// <summary>输入一次新的粗档位百分比（0-100），返回此刻是否推断为充电中。</summary>
        public bool Observe(int percent, DateTime nowUtc)
        {
            if (percent < 0 || percent > 100) return IsInferred(nowUtc);
            int p = Math.Max(0, Math.Min(100, percent));
            if (StartPercent < 0 || LastSeenUtc == DateTime.MinValue
                || (nowUtc - LastSeenUtc).TotalMinutes > SessionGapMinutes)
            {
                Reset(p, nowUtc);
                return false;
            }

            if (p > PeakPercent)
            {
                if (CanRise(nowUtc))
                {
                    RiseSteps++;
                    PeakPercent = p;
                    LastRiseUtc = nowUtc;
                }
                else
                {
                    // 长时间平稳后再次上升：开启新一轮上升窗口，不混入旧窗口
                    RiseSteps = 1;
                    PeakPercent = p;
                    LastRiseUtc = nowUtc;
                }
            }
            else if (p < StartPercent && RiseSteps == 0)
            {
                // 尚未形成上升趋势前的下降/抖动：以当前更低值重新作为基线
                StartPercent = p;
                PeakPercent = p;
            }

            LastPercent = p;
            LastSeenUtc = nowUtc;
            return IsInferred(nowUtc);
        }

        public bool IsInferred(DateTime nowUtc)
        {
            if (RiseSteps < 2 || LastRiseUtc == DateTime.MinValue) return false;
            double mins = (nowUtc - LastRiseUtc).TotalMinutes;
            return mins >= -1.0 && mins <= HoldMinutes;
        }

        /// <summary>从历史观测（按时间先后排序）恢复趋势；返回恢复后的推断状态。</summary>
        public bool Seed(IList<KeyValuePair<DateTime, int>> observations, DateTime nowUtc)
        {
            if (observations == null || observations.Count == 0) return false;
            for (int i = 0; i < observations.Count; i++)
                Observe(observations[i].Value, observations[i].Key);
            return IsInferred(nowUtc);
        }
    }
}