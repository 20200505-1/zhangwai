using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>一次设备页面创建的结果：页面实例以及关闭 / 打开失败时的清理回调。</summary>
    public sealed class DevicePageSession
    {
        public Form Page;
        public Action OnClosed;
        public Action OnOpenFailed;
    }

    /// <summary>设备设置页注册项：匹配条件 + 页面工厂 + 页面类型。</summary>
    public sealed class DevicePageRegistration
    {
        public string Id = "";
        public string DisplayName = "设备设置";
        public Type PageType;
        public Predicate<DeviceState> Match;
        // 主界面是否在设备卡片上显示「设备设置 ›」入口；为空时与 Match 相同。
        public Func<DeviceState, bool> CanShowEntry;
        public Func<AppState, DeviceState, int, DevicePageSession> Create;
    }

    /// <summary>
    /// v18.5 全局设备页面注册表。
    /// 以后新增一种外设设置页，只需注册一条记录（匹配条件 + 页面工厂），
    /// 主界面入口、卡片点击、图标/标签布局、页面定位和展开/收起动画都由全局框架自动适配，
    /// 不需要再改 MainForm、BatteryAppContext 或 GlassPageMotion。
    /// </summary>
    public sealed class DevicePageRegistry
    {
        private readonly List<DevicePageRegistration> _items = new List<DevicePageRegistration>();

        public void Register(DevicePageRegistration reg)
        {
            if (reg == null || reg.Match == null || reg.Create == null) return;
            _items.Add(reg);
        }

        public DevicePageRegistration Find(DeviceState d)
        {
            if (d == null) return null;
            for (int i = 0; i < _items.Count; i++)
            {
                try
                {
                    if (_items[i].Match(d)) return _items[i];
                }
                catch { }
            }
            return null;
        }

        public DevicePageRegistration FindById(string id)
        {
            for (int i = 0; i < _items.Count; i++)
                if (string.Equals(_items[i].Id, id, StringComparison.OrdinalIgnoreCase)) return _items[i];
            return null;
        }

        /// <summary>v18.63：插件市场删除插件时注销该插件注册的设备设置页。</summary>
        public bool Unregister(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            bool removed = false;
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_items[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    _items.RemoveAt(i);
                    removed = true;
                }
            }
            return removed;
        }

        /// <summary>是否可进入并操作该设备的设置页：必须已注册且设备已连接；未连接时入口置灰并只提示、不进入。</summary>
        public bool CanOperate(DeviceState d)
        {
            if (d == null || !d.Connected) return false;
            return CanShowEntry(d);
        }

        public bool CanShowEntry(DeviceState d)
        {
            DevicePageRegistration reg = Find(d);
            if (reg == null) return false;
            if (reg.CanShowEntry != null)
            {
                try { return reg.CanShowEntry(d); }
                catch { return false; }
            }
            return true;
        }

        public List<DevicePageRegistration> All { get { return new List<DevicePageRegistration>(_items); } }
    }
}