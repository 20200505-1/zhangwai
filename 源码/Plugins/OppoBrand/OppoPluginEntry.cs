using System;

namespace PeripheralBattery
{
    /// <summary>
    /// 掌外 OPPO / vivo 耳机品牌资料插件（oppo-brand v1.0.0）：
    /// 匹配 OPPO / OnePlus / realme 与 vivo / iQOO 耳机，提供 178 款型号资料与能力声明、手动指定型号、
    /// 系统蓝牙连接/电量实时展示。深度控制协议未迁移，不把型号表能力伪装成已实现控制。
    /// 型号数据来源于 Zhaoyi-ya/OppoPodsManager（GPL-3.0-or-later），详见插件目录 NOTICE.txt。
    /// </summary>
    public sealed class OppoPluginEntry : IZwDevicePlugin
    {
        public const string PluginId = "oppo-brand";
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
                    DisplayName = "OPPO / vivo 耳机设备资料",
                    PageType = typeof(OppoForm),
                    Match = delegate(DeviceState d)
                    {
                        return d != null && d.Kind == DeviceKind.Headset && OppoCatalog.LooksLikeBrand(d.Name);
                    },
                    CanShowEntry = delegate(DeviceState d)
                    {
                        return d != null && d.Kind == DeviceKind.Headset && OppoCatalog.LooksLikeBrand(d.Name);
                    },
                    Create = delegate(AppState st, DeviceState d, int initialTab)
                    {
                        OppoForm f = new OppoForm(st, d, delegate(string line)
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
                try { host.Log("oppo-brand plugin: 已注册 OPPO / OnePlus / realme / vivo / iQOO 耳机型号资料页（178 款型号）"); } catch { }
            }
        }
    }
}