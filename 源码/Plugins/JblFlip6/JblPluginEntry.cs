using System;

namespace PeripheralBattery
{
    /// <summary>
    /// 掌外 JBL 便携音响品牌插件入口（v1.2.1，原 jbl-flip6）：
    /// 注册 JBL 全系便携音响（内置 39 款型号目录）的设备设置入口；
    /// 仅 Flip 6（PID 204F，已真机验证）开放完整 SimpleEQ / 提示音 / PartyBoost / Link v1 控制，
    /// 其余型号展示型号资料、协议/能力级别和 Windows 系统音量（AVRCP），不伪造未验证能力。
    /// </summary>
    public sealed class JblPluginEntry : IZwDevicePlugin
    {
        public const string PluginId = "jbl-portable";
        public const string PluginVersion = "1.2.1";

        public string Id { get { return PluginId; } }
        public string Version { get { return PluginVersion; } }

        public void Register(ZwPluginHost host)
        {
            if (host == null || host.Pages == null) return;
            host.Pages.Register(new DevicePageRegistration
            {
                Id = PluginId,
                DisplayName = "JBL 便携音响设备设置",
                PageType = typeof(JblEqForm),
                Match = delegate(DeviceState d)
                {
                    if (d == null || d.Kind != DeviceKind.Speaker) return false;
                    return JblCatalog.MatchSpeaker(d.Name) != null;
                },
                Create = delegate(AppState st, DeviceState d, int initialTab)
                {
                    JblSpeakerModel model = JblCatalog.MatchSpeaker(d.Name);
                    JblEqForm f = new JblEqForm(d.Name, model);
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
            if (host.Log != null) { try { host.Log("jbl-portable plugin: 已注册 JBL 品牌设备设置页（全系资料 + Flip 6 完整控制）"); } catch { } }
        }
    }
}