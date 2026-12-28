using System;
using System.Runtime.InteropServices;

namespace PeripheralBattery
{
    /// <summary>标准媒体传输控制指令（通过 Windows 媒体传输键 / AVRCP 交给当前媒体会话与蓝牙耳机）。</summary>
    public enum MediaCommand
    {
        PlayPause,
        Previous,
        Next,
        Stop
    }

    /// <summary>
    /// v18.20：索尼 WI-SP500 标准媒体控制。
    /// WI-SP500 仅提供标准蓝牙 A2DP / AVRCP / HFP / HSP 服务，没有厂商私有配置通道；
    /// 这里通过 Windows 标准媒体键（VK_MEDIA_*）控制当前媒体会话，由系统经 AVRCP/音频路由发送到耳机；
    /// 音量与静音由 AudioEndpointSession 通过该耳机播放端点控制。
    /// </summary>
    public static class MediaTransport
    {
        private const byte VK_MEDIA_NEXT_TRACK = 0xB0;
        private const byte VK_MEDIA_PREV_TRACK = 0xB1;
        private const byte VK_MEDIA_STOP = 0xB2;
        private const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        public static byte VirtualKey(MediaCommand command)
        {
            switch (command)
            {
                case MediaCommand.PlayPause: return VK_MEDIA_PLAY_PAUSE;
                case MediaCommand.Previous: return VK_MEDIA_PREV_TRACK;
                case MediaCommand.Next: return VK_MEDIA_NEXT_TRACK;
                case MediaCommand.Stop: return VK_MEDIA_STOP;
                default: return 0;
            }
        }

        public static string CommandLabel(MediaCommand command)
        {
            switch (command)
            {
                case MediaCommand.PlayPause: return "播放 / 暂停";
                case MediaCommand.Previous: return "上一曲";
                case MediaCommand.Next: return "下一曲";
                case MediaCommand.Stop: return "停止";
                default: return "媒体";
            }
        }

        /// <summary>发送一次标准媒体键（按下 + 抬起）。</summary>
        public static bool TrySend(MediaCommand command, out string error)
        {
            error = "";
            try
            {
                byte vk = VirtualKey(command);
                if (vk == 0) { error = "未知媒体指令"; return false; }
                keybd_event(vk, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
                keybd_event(vk, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
                return true;
            }
            catch (Exception ex)
            {
                error = "发送媒体键失败：" + ex.Message;
                return false;
            }
        }
    }
}