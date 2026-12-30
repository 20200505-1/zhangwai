using System;

namespace PeripheralBattery
{
    /// <summary>
    /// 掌外 HECATE 品牌资料插件（hecate-brand v1.0.0）：
    /// 覆盖 HECATE 官方 Windows 客户端 1.2.2 中的 34 条设备配置（耳机 / 音响 / 鼠标），
    /// 按 VID:PID 或型号名识别，展示能力声明、DPI/传感器、灯效、官方客户端与驱动说明；
    /// 不安装驱动、不发送设备控制命令。
    /// </summary>
    public sealed class HecatePluginEntry : IZwDevicePlugin
    {
        public const string PluginId = "hecate-brand";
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
                    DisplayName = "HECATE 设备资料与驱动说明",
                    PageType = typeof(BrandCatalogForm),
                    Match = delegate(DeviceState d) { return HecateCatalog.IsHecateDevice(d); },
                    CanShowEntry = delegate(DeviceState d) { return HecateCatalog.IsHecateDevice(d); },
                    Create = delegate(AppState st, DeviceState d, int initialTab)
                    {
                        BrandCatalogForm f = new BrandCatalogForm(HecateCatalog.Spec, st, d, delegate(string line)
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
                try { host.Log("hecate-brand plugin: 已注册 HECATE 耳机 / 音响 / 鼠标型号资料页（34 条官方配置）"); } catch { }
            }
        }
    }
}