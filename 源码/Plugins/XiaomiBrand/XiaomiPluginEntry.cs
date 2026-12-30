using System;

namespace PeripheralBattery
{
    /// <summary>
    /// 掌外 小米 / REDMI 耳机资料插件（xiaomi-brand v1.0.0）：
    /// 覆盖 27 款小米 / REDMI 耳机（资料整理自小米商城 / 官方产品页公开规格），
    /// 按型号名识别，展示公开规格、官方 App 与系统蓝牙驱动说明；不发送控制命令。
    /// </summary>
    public sealed class XiaomiPluginEntry : IZwDevicePlugin
    {
        public const string PluginId = "xiaomi-brand";
        public const string PluginVersion = "1.0.0";

        public string Id { get { return PluginId; } }
        public string Version { get { return PluginVersion; } }

        public void Register(ZwPluginHost host)
        {
            if (host == null) return;
            if (host.Pages != null)
            {
                host.Pages.Register(new DevicePageRegistration
                {
                    Id = PluginId,
                    DisplayName = "小米 / REDMI 耳机资料与驱动说明",
                    PageType = typeof(BrandCatalogForm),
                    Match = delegate(DeviceState d) { return XiaomiCatalog.IsXiaomiDevice(d); },
                    CanShowEntry = delegate(DeviceState d) { return XiaomiCatalog.IsXiaomiDevice(d); },
                    Create = delegate(AppState st, DeviceState d, int initialTab)
                    {
                        BrandCatalogForm f = new BrandCatalogForm(XiaomiCatalog.Spec, st, d, delegate(string line)
                        {
                            try { if (host.Log != null) host.Log(line); } catch { }
                        });
                        return new DevicePageSession
                        {
                            Page = f,
                            OnClosed = delegate
                            {
                                if (host.RequestRefresh != null) { try { host.RequestRefresh(); } catch { } }
                            }
                        };
                    }
                });
            }
            if (host.Log != null)
            {
                try { host.Log("xiaomi-brand plugin: 已注册小米 / REDMI 耳机型号资料页（27 款公开规格）"); } catch { }
            }
        }
    }
}