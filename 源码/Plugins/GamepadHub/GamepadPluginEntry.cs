using System;

namespace PeripheralBattery
{
    /// <summary>
    /// 掌外游戏手柄 / 游戏外设驱动与信息插件（gamepad-hub v1.0.0）：
    /// 识别主流游戏手柄品牌与型号（北通、飞智、盖世小鸡、八位堂、致动、莱仕达、机械师、雷蛇、罗技、
    /// 微软 Xbox、索尼 PlayStation、任天堂、华硕 ROG、雷柏、赛睿、图马思特、双飞燕等），展示官方驱动 / HUB / 型号页入口，
    /// 并可在「驱动与信息」窗口联网检索最新驱动、固件与说明。
    /// 同时收录 attachments 中 ASUS ROG Centurion 7.1 游戏耳机安装包解析出的 INF / 驱动资料（非手柄驱动）。
    /// 插件不内置安装包、不静默安装驱动、不发送设备控制命令。
    /// </summary>
    public sealed class GamepadPluginEntry : IZwDevicePlugin
    {
        public const string PluginId = "gamepad-hub";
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
                    DisplayName = "游戏手柄驱动与信息",
                    PageType = typeof(BrandCatalogForm),
                    Match = delegate(DeviceState d) { return GamepadCatalog.IsGamepadDevice(d); },
                    CanShowEntry = delegate(DeviceState d) { return GamepadCatalog.IsGamepadDevice(d); },
                    Create = delegate(AppState st, DeviceState d, int initialTab)
                    {
                        BrandCatalogForm f = new BrandCatalogForm(GamepadCatalog.Spec, st, d, delegate(string line)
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
                try { host.Log("gamepad-hub plugin: 已注册游戏手柄品牌型号资料与驱动联网查询页（" + GamepadCatalog.TotalCount + " 条资料）"); } catch { }
            }
        }
    }
}