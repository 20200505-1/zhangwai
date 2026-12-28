using System;

namespace PeripheralBattery
{
    /// <summary>
    /// v18.31 掌外设备插件契约：
    /// 插件 DLL 放在 掌外\plugins\&lt;id&gt;\ 下，由 PluginManager 识别设备后自动下载安装并加载。
    /// 插件可以注册自己的设备设置页 / 控制逻辑；主程序本身不内置 Apple / JBL 的深度控制代码。
    /// </summary>
    public interface IZwDevicePlugin
    {
        string Id { get; }
        string Version { get; }
        void Register(ZwPluginHost host);
    }

    /// <summary>
    /// v18.67：插件设备桥。插件（如小度品牌插件）可通过它把自身发现/轮询到的设备卡片写入主状态，
    /// 由主程序统一完成排序、任务栏、卡片点击与设备设置页入口；卸载插件时可按 owner 一次性清理。
    /// </summary>
    public sealed class ZwPluginDeviceBridge
    {
        // 添加或更新一张由插件维护的设备卡片；返回是否实际发生变化（用户已手动移除的 key 返回 false）。
        public Func<string, DeviceState, bool> Upsert;
        // 移除某个插件拥有的全部设备卡片（插件卸载或停用时调用）。
        public Action<string> RemoveByOwner;
        // 查询用户是否已手动移除某张卡片（插件发现到设备后应跳过，避免被移除的卡片反复出现）。
        public Func<string, bool> IsRemovedByUser;
        public Action<string> Log;
        public Action RequestRefresh;
    }

    /// <summary>主程序提供给插件的最小宿主能力。</summary>
    public sealed class ZwPluginHost
    {
        public DevicePageRegistry Pages;
        public Action<string> Log;
        public Action RequestRefresh;
        // v18.63：插件市场删除插件后回调（用于注销该插件的设备设置页并刷新界面）
        public Action<string> PluginRemoved;
        // v18.67：插件设备卡片桥（仅需要自行发现/维护设备卡片的插件使用）
        public ZwPluginDeviceBridge Devices;
    }

    /// <summary>v18.67：可选接口，插件关心蓝牙重连等设备变化时实现，主程序会调用它触发重新探测。</summary>
    public interface IZwDeviceRefreshListener
    {
        void OnDeviceRefresh();
    }
}