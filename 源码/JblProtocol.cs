using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace PeripheralBattery
{
    public enum JblLinkKind
    {
        Ble,
        BleProtocol4,
        GattBrEdr,
        Spp
    }

    /// <summary>JBL 便携音响型号：产品 PID、通信协议、固件平台与 JBL Portable 功能，数据提取自 JBL Portable 官方 APK。</summary>
    public sealed class JblSpeakerModel
    {
        public string Name;
        public string Pid;
        public string Protocol;
        public string Platform;
        public string FeaturesCsv;
        public string[] Features;
        public JblLinkKind Link;

        public JblSpeakerModel(string name, string pid, string protocol, string platform, string featuresCsv)
        {
            Name = name; Pid = pid; Protocol = protocol; Platform = platform; FeaturesCsv = featuresCsv ?? "";
            Features = FeaturesCsv.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (string.Equals(protocol, "PROTOCOL_GATT_BR_EDR", StringComparison.OrdinalIgnoreCase))
                Link = JblLinkKind.GattBrEdr;
            else if (string.Equals(protocol, "PROTOCOL_SPP", StringComparison.OrdinalIgnoreCase))
                Link = JblLinkKind.Spp;
            else if (string.Equals(protocol, "PROTOCOL_BLE", StringComparison.OrdinalIgnoreCase))
                Link = HasFeature("PROTOCOL_4") ? JblLinkKind.BleProtocol4 : JblLinkKind.Ble;
            else
                Link = JblLinkKind.Spp;
            if (HasFeature("REDIRECT_JBL_ONE")) Link = JblLinkKind.BleProtocol4;
        }

        public bool EqBalanceSupported { get { return HasFeature("EQ_BALANCE_SUPPORT"); } }

        /// <summary>掌外已完成真机验证的 JBL Portable 完整控制型号（当前为 Flip 6，PID 204F）。</summary>
        public bool FullControlVerified { get { return string.Equals((Pid ?? "").Trim(), "204F", StringComparison.OrdinalIgnoreCase); } }

        public bool HasFeature(string f)
        {
            for (int i = 0; i < Features.Length; i++)
                if (string.Equals(Features[i].Trim(), f, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Windows 能否通过蓝牙 LE GATT 自定义服务读取该型号电量（仅旧版 PROTOCOL_BLE，且非 JBL One / Protocol 4 型号）。</summary>
        public bool BleBatterySupported { get { return Link == JblLinkKind.Ble; } }

        /// <summary>Sumi/JBLControl 的 AA 11 00 设备信息协议名单是否包含该 PID（含 Flip 6 0x204F）。</summary>
        public bool SumiProtocolSupported { get { return JblProtocol.IsSumiSupportedPid(Pid); } }

        /// <summary>
        /// Windows 可通过 Sumi 方案读取的条件：型号本身走蓝牙 LE 通道。
        /// 走经典蓝牙 GATT（Flip 6、Pulse 5、Boombox 2/3）的型号虽然在 Sumi 名单里，
        /// 但 Windows 不开放经典蓝牙 GATT 客户端，故不视为可读取。
        /// </summary>
        public bool SumiBleSupported { get { return SumiProtocolSupported && Link != JblLinkKind.GattBrEdr && Link != JblLinkKind.Spp; } }

        /// <summary>Sumi 名单内、但走经典蓝牙 GATT 通道的型号（Windows 下不可读取）。</summary>
        public bool SumiClassicGattOnly { get { return SumiProtocolSupported && Link == JblLinkKind.GattBrEdr; } }

        /// <summary>
        /// Flip 6（PID 204F）可通过 JBL Portable Protocol 4 的 Harman 厂商广播 0x0057 读取 3 位粗电量档位。
        /// 这是官方 App 的粗略档位映射（当前档位对应约 60%–70%），不是 GATT 精确百分比。
        /// </summary>
        public bool CoarseAdvSupported { get { return string.Equals((Pid ?? "").Trim(), "204F", StringComparison.OrdinalIgnoreCase); } }

        /// <summary>本软件可通过任一 Windows 可用的 JBL 蓝牙 LE 方案读取该型号电量（含 Flip 6 广播粗档位）。</summary>
        public bool BatteryReadSupported { get { return SumiBleSupported || BleBatterySupported || CoarseAdvSupported; } }
    }

    public static class JblCatalog
    {
        private static readonly List<JblSpeakerModel> Speakers = BuildSpeakers();
        private static readonly Dictionary<string, JblSpeakerModel> Index = BuildIndex();

        public static List<JblSpeakerModel> All { get { return new List<JblSpeakerModel>(Speakers); } }

        private static List<JblSpeakerModel> BuildSpeakers()
        {
            List<JblSpeakerModel> l = new List<JblSpeakerModel>();
            l.Add(new JblSpeakerModel("JBL Charge 5 Wi-Fi", "208C", "PROTOCOL_BLE", "MTK", "REDIRECT_JBL_ONE"));
            l.Add(new JblSpeakerModel("JBL Boombox 3 Wi-Fi", "2075", "PROTOCOL_BLE", "MTK", "REDIRECT_JBL_ONE"));
            l.Add(new JblSpeakerModel("JBL Pulse 5", "2050", "PROTOCOL_GATT_BR_EDR", "Vimicro", "LED_PACKAGE_SUPPORT,LED_BRIGHTNESS_SUPPORT,LED_MOVEMENT_SPEED_SUPPORT,EQ_BALANCE_SUPPORT,LED_AMBIENT_SOUND_SUPPORT,FEEDBACK_SUPPORT,FACTORY_RESET_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Pulse 6", "218B", "PROTOCOL_BLE", "Vimicro", "PROTOCOL_4"));
            l.Add(new JblSpeakerModel("JBL Boombox 3", "206D", "PROTOCOL_GATT_BR_EDR", "Vimicro", "FEEDBACK_SUPPORT,EQ_BALANCE_SUPPORT,AURACAST_SUPPORT,HORIZONTAL_DEVICE,PARTYBOOST_BUTTON_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Boombox 4", "214E", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,NON_PARTY_BOOST_SUPPORT,AURACAST_SUPPORT,ONE_TOUCH_BACK_SUPPORT,DEVICE_USAGE_SUMMARY_SUPPORT,BLE_DISCOVERY_CONNECT_ONLY,PLAY_TIME_BOOST,FACTORY_RESET_SUPPORT,HORIZONTAL_DEVICE,SQ_SUPPORT,7_BANDS_EQ,BASS_BOOST_SUPPORT,LE_AUDIO_CONNECTION_SUPPORT,PROTOCOL_4,BATTERY_NOTIFICATION_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Grip", "2132", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,NON_PARTY_BOOST_SUPPORT,AURACAST_SUPPORT,ONE_TOUCH_BACK_SUPPORT,DEVICE_USAGE_SUMMARY_SUPPORT,BLE_DISCOVERY_CONNECT_ONLY,FACTORY_RESET_SUPPORT,PLAY_TIME_BOOST,SQ_SUPPORT,LIGHT_SHOW,BRIGHTNESS,TEMPO,TEMPERATURE,COLOR_MODE_PRESETS,7_BANDS_EQ,AMBIENT_SOUNDS,PROTOCOL_4,BATTERY_NOTIFICATION_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Go 5", "2168", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,NON_PARTY_BOOST_SUPPORT,AURACAST_SUPPORT,ONE_TOUCH_BACK_SUPPORT,DEVICE_USAGE_SUMMARY_SUPPORT,BLE_DISCOVERY_CONNECT_ONLY,FACTORY_RESET_SUPPORT,PLAY_TIME_BOOST,SQ_SUPPORT,DUAL_LLS_SUPPORT,LIGHT_SHOW,7_BANDS_EQ,PROTOCOL_4,AIR_TOUCH_SUPPORT,AUTO_POWER_OFF_SUPPORT,BATTERY_NOTIFICATION_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Xtreme 5", "2169", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,NON_PARTY_BOOST_SUPPORT,AURACAST_SUPPORT,HORIZONTAL_DEVICE,ONE_TOUCH_BACK_SUPPORT,DEVICE_USAGE_SUMMARY_SUPPORT,BLE_DISCOVERY_CONNECT_ONLY,FACTORY_RESET_SUPPORT,PLAY_TIME_BOOST,SQ_SUPPORT,LIGHT_SHOW,COLOR_MODE,7_BANDS_EQ,PROTOCOL_4,AUTO_POWER_OFF_SUPPORT,BATTERY_NOTIFICATION_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Flip 6", "204F", "PROTOCOL_GATT_BR_EDR", "Vimicro", "FEEDBACK_SUPPORT,EQ_BALANCE_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Charge 5", "2040", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,EQ_BALANCE_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Xtreme 3", "202F", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,EQ_BALANCE_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Boombox 2", "1F53", "PROTOCOL_GATT_BR_EDR", "Vimicro", "FEEDBACK_SUPPORT,EQ_BALANCE_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Pulse 4", "1F56", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,LED_SUPPORT,BRIGHTNESS_STATUS_SUPPORT,BRIGHTNESS_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Flip 5", "1F31", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Charge 4(CSR)", "1F17", "PROTOCOL_BLE", "CSR", "FEEDBACK_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Charge 4(QCC)", "1F29", "PROTOCOL_BLE", "QCC", "FEEDBACK_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Pulse 3", "1ED2", "PROTOCOL_BLE", "CSR", "MFB_SUPPORT,HFP_SUPPORT,FEEDBACK_SUPPORT,LED_SUPPORT,BRIGHTNESS_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Boombox(CSR)", "1EE7", "PROTOCOL_BLE", "CSR", "MFB_SUPPORT,HFP_SUPPORT,FEEDBACK_SUPPORT,EQ_OUTDOOR_INDOOR_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Boombox(QCC)", "1F27", "PROTOCOL_BLE", "QCC", "MFB_SUPPORT,HFP_SUPPORT,FEEDBACK_SUPPORT,EQ_OUTDOOR_INDOOR_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Xtreme 2(CSR)", "1EFC", "PROTOCOL_BLE", "CSR", "MFB_SUPPORT,HFP_SUPPORT,FEEDBACK_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Xtreme 2(QCC)", "1F26", "PROTOCOL_BLE", "QCC", "MFB_SUPPORT,HFP_SUPPORT,FEEDBACK_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Xtreme 2(GM)", "2038", "PROTOCOL_BLE", "QCC", "FEEDBACK_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Flip 4", "1ED1", "PROTOCOL_BLE", "CSR", "MFB_SUPPORT,HFP_SUPPORT,FEEDBACK_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Charge 3", "1EBC", "PROTOCOL_BLE", "CSR", "MFB_SUPPORT,HFP_SUPPORT,FEEDBACK_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Xtreme", "0024", "PROTOCOL_SPP", "TWS", "MFB_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Flip 3", "0023", "PROTOCOL_SPP", "TWS", "MFB_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Xtreme 4", "20DC", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,AURACAST_SUPPORT,ONE_TOUCH_BACK_SUPPORT,BLE_DISCOVERY_CONNECT_ONLY,DEVICE_USAGE_SUMMARY_SUPPORT,PLAY_TIME_BOOST,FACTORY_RESET_SUPPORT,LONG_LASTING_STEREO,HORIZONTAL_DEVICE,BATTERY_NOTIFICATION_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Go 4", "20E4", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,NON_PARTY_BOOST_SUPPORT,AURACAST_SUPPORT,ONE_TOUCH_BACK_SUPPORT,DEVICE_USAGE_SUMMARY_SUPPORT,PLAY_TIME_BOOST,FACTORY_RESET_SUPPORT,BATTERY_NOTIFICATION_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Go 4", "210A", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,NON_PARTY_BOOST_SUPPORT,AURACAST_SUPPORT,ONE_TOUCH_BACK_SUPPORT,DEVICE_USAGE_SUMMARY_SUPPORT,PLAY_TIME_BOOST,FACTORY_RESET_SUPPORT,LONG_LASTING_STEREO"));
            l.Add(new JblSpeakerModel("JBL Go 4 DUO (L)", "215C", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,NON_PARTY_BOOST_SUPPORT,AURACAST_SUPPORT,BLE_DISCOVERY_CONNECT_ONLY,ONE_TOUCH_BACK_SUPPORT,AIR_TOUCH_STEREO,DEVICE_USAGE_SUMMARY_SUPPORT,PLAY_TIME_BOOST,FACTORY_RESET_SUPPORT,BATTERY_NOTIFICATION_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Go 4 DUO (R)", "2181", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,NON_PARTY_BOOST_SUPPORT,AURACAST_SUPPORT,BLE_DISCOVERY_CONNECT_ONLY,ONE_TOUCH_BACK_SUPPORT,AIR_TOUCH_STEREO,DEVICE_USAGE_SUMMARY_SUPPORT,PLAY_TIME_BOOST,FACTORY_RESET_SUPPORT,BATTERY_NOTIFICATION_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Clip 5", "20F5", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,NON_PARTY_BOOST_SUPPORT,AURACAST_SUPPORT,ONE_TOUCH_BACK_SUPPORT,DEVICE_USAGE_SUMMARY_SUPPORT,PLAY_TIME_BOOST,FACTORY_RESET_SUPPORT,BATTERY_NOTIFICATION_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Clip 6", "21A2", "PROTOCOL_BLE", "Vimicro", "PROTOCOL_4"));
            l.Add(new JblSpeakerModel("JBL Charge 6", "20E3", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,NON_PARTY_BOOST_SUPPORT,AURACAST_SUPPORT,ONE_TOUCH_BACK_SUPPORT,BLE_DISCOVERY_CONNECT_ONLY,DEVICE_USAGE_SUMMARY_SUPPORT,PLAY_TIME_BOOST,FACTORY_RESET_SUPPORT,HORIZONTAL_DEVICE,7_BANDS_EQ,SQ_SUPPORT,BATTERY_NOTIFICATION_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Flip 7", "2107", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,NON_PARTY_BOOST_SUPPORT,AURACAST_SUPPORT,ONE_TOUCH_BACK_SUPPORT,BLE_DISCOVERY_CONNECT_ONLY,DEVICE_USAGE_SUMMARY_SUPPORT,PLAY_TIME_BOOST,FACTORY_RESET_SUPPORT,HORIZONTAL_DEVICE,7_BANDS_EQ,SQ_SUPPORT,BATTERY_NOTIFICATION_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Tuner 3", "214C", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,NON_PARTY_BOOST_SUPPORT,AURACAST_SUPPORT,ONE_TOUCH_BACK_SUPPORT,HORIZONTAL_DEVICE,DEVICE_USAGE_SUMMARY_SUPPORT,PLAY_TIME_BOOST,FACTORY_RESET_SUPPORT,BLE_DISCOVERY_CONNECT_ONLY,SQ_SUPPORT,RADIO_SUPPORT,SCREEN_DISPLAY_BRIGHTNESS,BATTERY_NOTIFICATION_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Charge Essential 3 SE", "218A", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,NON_PARTY_BOOST_SUPPORT,AURACAST_SUPPORT,ONE_TOUCH_BACK_SUPPORT,BLE_DISCOVERY_CONNECT_ONLY,DEVICE_USAGE_SUMMARY_SUPPORT,FACTORY_RESET_SUPPORT,HORIZONTAL_DEVICE,7_BANDS_EQ,SQ_SUPPORT,PROTOCOL_4,BATTERY_NOTIFICATION_SUPPORT"));
            l.Add(new JblSpeakerModel("JBL Flip Essential 3 SE", "2185", "PROTOCOL_BLE", "Vimicro", "FEEDBACK_SUPPORT,PRESET_EQ,NON_PARTY_BOOST_SUPPORT,AURACAST_SUPPORT,ONE_TOUCH_BACK_SUPPORT,BLE_DISCOVERY_CONNECT_ONLY,DEVICE_USAGE_SUMMARY_SUPPORT,FACTORY_RESET_SUPPORT,HORIZONTAL_DEVICE,7_BANDS_EQ,SQ_SUPPORT,PROTOCOL_4,BATTERY_NOTIFICATION_SUPPORT"));
            return l;
        }

        private static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = char.ToLowerInvariant(s[i]);
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);
            }
            return sb.ToString();
        }

        private static Dictionary<string, JblSpeakerModel> BuildIndex()
        {
            Dictionary<string, JblSpeakerModel> d = new Dictionary<string, JblSpeakerModel>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Speakers.Count; i++)
            {
                JblSpeakerModel m = Speakers[i];
                string k = Norm(m.Name);
                if (k.Length == 0 || d.ContainsKey(k)) continue;
                d[k] = m;
                int par = m.Name.IndexOf('(');
                if (par > 0)
                {
                    string baseKey = Norm(m.Name.Substring(0, par));
                    if (baseKey.Length > 0 && !d.ContainsKey(baseKey)) d[baseKey] = m;
                }
            }
            if (!d.ContainsKey("jblgo4duo"))
            {
                JblSpeakerModel duo;
                if (d.TryGetValue("jblgo4duol", out duo)) d["jblgo4duo"] = duo;
            }
            return d;
        }

        /// <summary>按蓝牙设备名匹配 JBL 便携音响型号（不匹配 JBL 耳机/游戏耳机）。</summary>
        public static JblSpeakerModel MatchSpeaker(string deviceName)
        {
            string n = Norm(deviceName);
            if (n.Length < 4) return null;
            bool looksJbl = n.IndexOf("jbl", StringComparison.Ordinal) >= 0;
            if (!looksJbl)
            {
                string[] prefixes = new string[] { "flip", "charge", "xtreme", "boombox", "pulse", "clip", "go3", "go4", "go5", "grip", "tuner" };
                for (int i = 0; i < prefixes.Length; i++)
                    if (n.StartsWith(prefixes[i], StringComparison.Ordinal)) { looksJbl = true; break; }
            }
            if (!looksJbl) return null;
            // 明确属于耳机系列的，不当作音响
            string[] headsetHints = new string[] { "tune", "live", "tour", "quantum", "reflect", "vibe", "endurance", "wave", "earbud", "headphone", "耳机" };
            for (int i = 0; i < headsetHints.Length; i++)
                if (n.IndexOf(headsetHints[i], StringComparison.Ordinal) >= 0) return null;

            JblSpeakerModel exact;
            if (Index.TryGetValue(n, out exact)) return exact;
            // 设备名可能带后缀（如 "JBL Flip 6 (LE)"），按最长型号键匹配
            string bestKey = "";
            JblSpeakerModel best = null;
            foreach (KeyValuePair<string, JblSpeakerModel> kv in Index)
            {
                if (kv.Key.Length >= 6 && n.IndexOf(kv.Key, StringComparison.Ordinal) >= 0 && kv.Key.Length > bestKey.Length)
                {
                    bestKey = kv.Key; best = kv.Value;
                }
            }
            return best;
        }

        public static string ProtocolLabel(JblSpeakerModel m)
        {
            if (m == null) return "";
            if (m.Link == JblLinkKind.GattBrEdr) return "GATT over BR/EDR（经典蓝牙通道）";
            if (m.Link == JblLinkKind.Spp) return "经典蓝牙 SPP";
            if (m.Link == JblLinkKind.BleProtocol4)
                return m.HasFeature("REDIRECT_JBL_ONE") ? "蓝牙 BLE（JBL One 管理）" : "蓝牙 BLE · Protocol 4（新版协议）";
            return "蓝牙 BLE（自定义 GATT 服务）";
        }

        public static string BatterySupportLabel(JblSpeakerModel m)
        {
            if (m == null) return "";
            if (m.CoarseAdvSupported) return "可读取：BLE 广播 Protocol 4 的 3 位电量粗档位（约 60%–70%，非精确百分比）";
            if (m.SumiBleSupported) return "可读取：蓝牙 LE 被动广播 + GATT 设备信息（AA 11 00）";
            if (m.SumiClassicGattOnly) return "仅资料：Sumi 协议已内置，但该型号走经典蓝牙 GATT，Windows 无法访问";
            if (m.Link == JblLinkKind.Ble) return "可读取：蓝牙 LE GATT 协议（AA 13 02 00 44）";
            if (m.Link == JblLinkKind.BleProtocol4)
                return m.HasFeature("REDIRECT_JBL_ONE") ? "仅资料：由 JBL One 管理，未适配读取" : "仅资料：新版 Protocol 4 帧格式暂未适配";
            if (m.Link == JblLinkKind.GattBrEdr) return "仅资料：Windows 不向应用开放经典蓝牙 GATT 通道";
            return "仅资料：经典蓝牙 SPP 通道";
        }

        public static string ShortBatteryLabel(JblSpeakerModel m)
        {
            if (m == null) return "";
            if (m.CoarseAdvSupported) return "BLE 广播 · 可读粗档位";
            if (m.SumiBleSupported) return "BLE 广播 · 可读电量";
            if (m.SumiClassicGattOnly) return "经典蓝牙 GATT · 仅资料";
            if (m.Link == JblLinkKind.Ble) return "BLE GATT 可读电量";
            if (m.Link == JblLinkKind.BleProtocol4)
                return m.HasFeature("REDIRECT_JBL_ONE") ? "JBL One · 仅资料" : "Protocol 4 · 仅资料";
            if (m.Link == JblLinkKind.GattBrEdr) return "GATT BR/EDR · 仅资料";
            return "SPP · 仅资料";
        }

        /// <summary>资料窗规格小块的短文案（避免超长被省略号截断）。</summary>
        public static string FactBatteryLabel(JblSpeakerModel m)
        {
            if (m == null) return "";
            if (m.CoarseAdvSupported) return "可读粗档位 · BLE 广播";
            if (m.SumiBleSupported) return "可读取 · BLE 广播 + GATT";
            if (m.SumiClassicGattOnly) return "仅资料 · 经典蓝牙 GATT 未开放";
            if (m.Link == JblLinkKind.Ble) return "可读取 · BLE GATT 协议";
            if (m.Link == JblLinkKind.BleProtocol4)
                return m.HasFeature("REDIRECT_JBL_ONE") ? "仅资料 · JBL One 管理" : "仅资料 · 新版 Protocol 4";
            if (m.Link == JblLinkKind.GattBrEdr) return "仅资料 · 经典蓝牙 GATT 未开放";
            return "仅资料 · 经典蓝牙 SPP";
        }

        public static string FactProtocolLabel(JblSpeakerModel m)
        {
            if (m == null) return "";
            if (m.Link == JblLinkKind.GattBrEdr)
                return m.SumiProtocolSupported ? "GATT over BR/EDR + BLE 广播" : "GATT over BR/EDR（经典蓝牙）";
            if (m.Link == JblLinkKind.Spp) return "经典蓝牙 SPP";
            if (m.Link == JblLinkKind.BleProtocol4)
                return m.HasFeature("REDIRECT_JBL_ONE") ? "BLE · JBL One" : "BLE · Protocol 4";
            return "BLE · 自定义 GATT 服务";
        }

        private static string FeatureName(string f)
        {
            switch (f)
            {
                case "FEEDBACK_SUPPORT": return "提示音";
                case "EQ_BALANCE_SUPPORT": return "均衡器";
                case "PRESET_EQ": return "预设 EQ";
                case "7_BANDS_EQ": return "7 段均衡器";
                case "SQ_SUPPORT": return "音质增强";
                case "BASS_BOOST_SUPPORT": return "低音增强";
                case "EQ_OUTDOOR_INDOOR_SUPPORT": return "室内/室外音效";
                case "PARTYBOOST_BUTTON_SUPPORT": return "PartyBoost 串联";
                case "NON_PARTY_BOOST_SUPPORT": return "多台串联";
                case "AURACAST_SUPPORT": return "Auracast 广播";
                case "LONG_LASTING_STEREO": return "持久立体声串联";
                case "DUAL_LLS_SUPPORT": return "双声道低延迟";
                case "PLAY_TIME_BOOST": return "续航增强";
                case "FACTORY_RESET_SUPPORT": return "恢复出厂";
                case "HORIZONTAL_DEVICE": return "横置播放";
                case "BATTERY_NOTIFICATION_SUPPORT": return "低电量提醒";
                case "LED_SUPPORT":
                case "LED_PACKAGE_SUPPORT":
                case "LED_BRIGHTNESS_SUPPORT":
                case "LED_MOVEMENT_SPEED_SUPPORT":
                case "LED_AMBIENT_SOUND_SUPPORT":
                case "LIGHT_SHOW":
                case "BRIGHTNESS":
                case "BRIGHTNESS_SUPPORT":
                case "BRIGHTNESS_STATUS_SUPPORT":
                case "COLOR_MODE":
                case "COLOR_MODE_PRESETS":
                case "TEMPO":
                case "TEMPERATURE":
                case "AMBIENT_SOUNDS": return "灯效";
                case "MFB_SUPPORT": return "多功能键";
                case "HFP_SUPPORT": return "免提通话";
                case "RADIO_SUPPORT": return "FM 收音机";
                case "SCREEN_DISPLAY_BRIGHTNESS": return "屏幕亮度";
                case "DEVICE_USAGE_SUMMARY_SUPPORT": return "使用统计";
                case "ONE_TOUCH_BACK_SUPPORT": return "一键回连";
                case "AIR_TOUCH_SUPPORT":
                case "AIR_TOUCH_STEREO": return "智能触控";
                case "AUTO_POWER_OFF_SUPPORT": return "自动关机";
                case "LE_AUDIO_CONNECTION_SUPPORT": return "LE Audio";
                case "BLE_DISCOVERY_CONNECT_ONLY": return "BLE 快速连接";
                case "PROTOCOL_4": return "Protocol 4 协议";
                case "REDIRECT_JBL_ONE": return "使用 JBL One 应用";
                default: return "";
            }
        }

        public static string FeaturesLabel(JblSpeakerModel m)
        {
            if (m == null) return "";
            List<string> names = new List<string>();
            for (int i = 0; i < m.Features.Length; i++)
            {
                string s = FeatureName(m.Features[i].Trim());
                if (s.Length == 0 || names.Contains(s)) continue;
                names.Add(s);
            }
            if (names.Count == 0) return "基础播放";
            if (names.Count > 8) names.RemoveRange(8, names.Count - 8);
            return string.Join(" / ", names.ToArray());
        }

        /// <summary>生成 JBL 音响的内置资料条目（JBL Flip 6 已由 DeviceProfiles 单独维护，这里跳过）。</summary>
        public static List<DeviceProfile> CreateSeedProfiles()
        {
            List<DeviceProfile> list = new List<DeviceProfile>();
            for (int i = 0; i < Speakers.Count; i++)
            {
                JblSpeakerModel m = Speakers[i];
                if (string.Equals(m.Name, "JBL Flip 6", StringComparison.OrdinalIgnoreCase)) continue;
                DeviceProfile p = new DeviceProfile();
                p.Key = "jbl" + Norm(m.Name.Substring(3));
                p.Brand = "JBL";
                p.Model = m.Name;
                p.Category = "蓝牙音响";
                p.Summary = "蓝牙音响 · JBL " + ShortBatteryLabel(m);
                string desc = m.Name + " 的型号资料提取自 JBL Portable 6.9.33 官方安装包内置产品配置（PID " + m.Pid + "，协议 " + m.Protocol + "，平台 " + m.Platform + "）。";
                if (m.SumiBleSupported)
                    desc += "该型号支持蓝牙 LE 被动广播识别（Harman 厂商 ID 0x0057 + PID）：本软件短暂连接 JBL 自定义 GATT 服务并发送设备信息请求 AA 11 00，读取真实电量（实现方案移植自开源项目 Sumi / JBLControl，MIT）；若未发现广播或未收到回复则仅展示资料，不伪造电量。";
                else if (m.SumiClassicGattOnly)
                    desc += "该型号在 Sumi/JBLControl 的 AA 11 00 协议名单内，但产品配置标明它采用 GATT over BR/EDR（经典蓝牙通道）提供 JBL 自定义服务；本软件已移植该协议与广播识别（Harman 0x0057 + PID），但 Windows 的 BLE GATT 接口无法访问经典蓝牙侧服务，故 Windows 下仅展示资料，不伪造电量。";
                else if (m.Link == JblLinkKind.Ble)
                    desc += "该型号走蓝牙 LE 自定义 GATT 服务，本软件会按 JBL 官方电量指令（AA 13 02 00 44）尝试读取真实电量；蓝牙 LE 通道不可用时仅显示资料。";
                else if (m.Link == JblLinkKind.BleProtocol4)
                    desc += "该型号使用新版 Protocol 4" + (m.HasFeature("REDIRECT_JBL_ONE") ? "（由 JBL One 应用管理）" : "") + "，当前仅提供设备资料，不伪造电量。";
                else if (m.Link == JblLinkKind.GattBrEdr)
                    desc += "该型号采用 GATT over BR/EDR（经典蓝牙通道）与手机 JBL Portable 通信，Windows 不向桌面应用开放该 GATT 通道，因此本软件显示为「仅资料」。";
                else
                    desc += "该型号使用经典蓝牙 SPP 通道，Windows 下仅提供设备资料。";
                p.Description = desc;
                p.Facts.Add(new DeviceFact("JBL 产品 PID", m.Pid));
                p.Facts.Add(new DeviceFact("通信协议", FactProtocolLabel(m)));
                p.Facts.Add(new DeviceFact("电量读取", FactBatteryLabel(m)));
                p.Facts.Add(new DeviceFact("固件平台", m.Platform));
                p.Facts.Add(new DeviceFact("JBL Portable 功能", FeaturesLabel(m)));
                p.Facts.Add(new DeviceFact("官方客户端", "JBL Portable（手机 App）"));
                p.Sources.Add(new DeviceSource("JBL 官方支持页", "https://www.jbl.com/support.html"));
                p.Sources.Add(new DeviceSource("JBL Portable（Google Play 官方页面）", "https://play.google.com/store/apps/details?id=com.harman.ble.jbllink"));
                p.Sources.Add(new DeviceSource("JBL Portable 6.9.33 内置产品配置（本机安装包提取）", "https://www.jbl.com/support.html"));
                if (m.SumiProtocolSupported)
                    p.Sources.Add(new DeviceSource("Sumi · JBL 蓝牙 LE 电量读取实现（MIT）", "https://github.com/Rateur/sumi"));
                p.DriverName = "JBL Portable（官方 App）";
                p.DriverUrl = "https://www.jbl.com/support.html";
                p.DriverStatus = "设备资料 · 官方客户端";
                p.DriverSearchUrl = "https://www.so.com/s?q=" + Uri.EscapeDataString(m.Name + " JBL Portable 官方下载");
                p.Verified = true;
                list.Add(p);
            }
            return list;
        }
    }

    /// <summary>
    /// JBL Portable 旧版（PROTOCOL_BLE）电量协议：
    /// 写入帧 AA 13 02 00 44（cmd=0x13 请求电量，source=0，token='D'）；
    /// 设备通知帧 AA 12 LEN [设备序号] [token 流…]；其中 token 0x44 后跟 1 字节电量（bit7=充电中，低 7 位=百分比）。
    /// </summary>
    public static class JblProtocol
    {
        // 支持 AA 11 00 设备信息协议的 PID 列表，逐项对应 Rateur/sumi（src-tauri/src/power/jbl.rs，MIT）的 MODELS。
        private static readonly HashSet<ushort> SumiSupportedPids = BuildSumiSupportedPids();

        private static HashSet<ushort> BuildSumiSupportedPids()
        {
            ushort[] pids = new ushort[]
            {
                0x1EBC,                         // Charge 3
                0x1F17, 0x1F29,                 // Charge 4 (CSR / QCC)
                0x2040,                         // Charge 5
                0x20E3,                         // Charge 6
                0x20F5,                         // Clip 5
                0x1ED1,                         // Flip 4
                0x1F31,                         // Flip 5
                0x204F,                         // Flip 6
                0x2107,                         // Flip 7
                0x20E4, 0x210A,                 // Go 4
                0x215C, 0x2181,                 // Go 4 DUO (L / R)
                0x1ED2,                         // Pulse 3
                0x1F56,                         // Pulse 4
                0x2050,                         // Pulse 5
                0x214C,                         // Tuner 3
                0x1EFC, 0x1F26, 0x2038,         // Xtreme 2 (CSR / QCC / GM)
                0x202F,                         // Xtreme 3
                0x20DC,                         // Xtreme 4
                0x1EE7, 0x1F27,                 // Boombox (CSR / QCC)
                0x1F53,                         // Boombox 2
                0x206D                          // Boombox 3
            };
            HashSet<ushort> set = new HashSet<ushort>();
            for (int i = 0; i < pids.Length; i++) set.Add(pids[i]);
            return set;
        }

        public static bool IsSumiSupportedPid(string pid)
        {
            ushort v;
            return !string.IsNullOrEmpty(pid) && ushort.TryParse(pid.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) && SumiSupportedPids.Contains(v);
        }

        public static bool IsSumiSupportedPid(ushort pid)
        {
            return SumiSupportedPids.Contains(pid);
        }

        /// <summary>Harman 厂商数据是否以本软件支持的产品 PID 开头（小端 2 字节）。</summary>
        public static bool IsSumiKnownAdvertisement(byte[] data)
        {
            if (data == null || data.Length < 2) return false;
            ushort pid = (ushort)(data[0] | (data[1] << 8));
            return SumiSupportedPids.Contains(pid);
        }

        /// <summary>
        /// 解析 JBL Flip 6 的 Harman 厂商广播（Company ID 0x0057，Protocol 4 格式）中的粗电量档位。
        /// 数据布局参考 JBL Portable 6.9.33 的 SpeakerBleBroadCastParser.parseAdvPacketFormat4：
        /// [0..1] PID 小端（Flip 6=0x204F）、[2] Model_ID、[3] 状态字节
        /// （bit7 Connect_Able / bit6..5 Channel / bit4..2 Device_Battery / bit1..0 Role）。
        /// 3 位档位按官方 App 映射为 100/75/60–70/40–50/20–30/10–15/0 的粗档位，不是精确百分比。
        /// </summary>
        public static bool TryParseCoarseAdvBattery(string modelPid, byte[] manufacturerData, out int percent, out string rangeText, out int rawLevel)
        {
            percent = -1; rangeText = ""; rawLevel = -1;
            if (manufacturerData == null || manufacturerData.Length < 4) return false;
            ushort pid = (ushort)(manufacturerData[0] | (manufacturerData[1] << 8));
            if (pid != 0x204F) return false;
            if (!string.Equals((modelPid ?? "").Trim(), "204F", StringComparison.OrdinalIgnoreCase)) return false;
            int level = (manufacturerData[3] >> 2) & 0x07;
            rawLevel = level;
            switch (level)
            {
                case 7:
                case 6:
                    percent = 100; rangeText = "接近满电"; break;
                case 5:
                    percent = 75; rangeText = "约 75%"; break;
                case 4:
                    percent = 65; rangeText = "60%–70%"; break;
                case 3:
                    percent = 45; rangeText = "40%–50%"; break;
                case 2:
                    percent = 25; rangeText = "20%–30%"; break;
                case 1:
                    percent = 12; rangeText = "10%–15%"; break;
                default:
                    percent = 0; rangeText = "接近耗尽"; break;
            }
            return true;
        }

        /// <summary>Classic 地址与 BLE 地址低 5 字节一致（Go 4 等 JBL 音响保持经典地址低 40 位）。</summary>
        public static bool SameClassicAndLeAddress(ulong classicAddress, ulong leAddress)
        {
            return ((classicAddress ^ leAddress) & 0xFFFFFFFFFFUL) == 0;
        }

        /// <summary>Sumi/JBLControl：向 JBL 自定义服务写入的设备信息请求（唯一发送的指令）。</summary>
        public static byte[] BuildDeviceInfoRequest()
        {
            return new byte[] { 0xAA, 0x11, 0x00 };
        }

        /// <summary>
        /// 解析 AA 11 00 设备信息响应中的电量（端口自 Rateur/sumi jbl.rs level()）：
        /// 帧以 AA 起始，随后 cmd、长度、payload（cmd=0x92/0x96..0x99 为 2 字节大端长度，其余 1 字节）；
        /// cmd=0x12 且 payload = [_, 0x44, value, ..] 时，value 低 7 位为百分比、高位为充电中；百分比 &gt; 100 视为无效。
        /// 支持跨通知分包拼接；数据尚未收全时返回 false。
        /// </summary>
        public static bool TryParseDeviceInfoBattery(byte[] data, out int percent, out bool charging)
        {
            percent = -1;
            charging = false;
            if (data == null || data.Length < 6) return false;
            int pos = 0;
            while (pos < data.Length)
            {
                while (pos < data.Length && data[pos] != 0xAA) pos++;
                if (pos + 2 >= data.Length) return false;
                byte cmd = data[pos + 1];
                bool longLen = (cmd == 0x92 || (cmd >= 0x96 && cmd <= 0x99));
                int header;
                int size;
                if (longLen)
                {
                    if (pos + 4 > data.Length) return false;
                    header = 4;
                    size = (data[pos + 2] << 8) | data[pos + 3];
                }
                else
                {
                    if (pos + 3 > data.Length) return false;
                    header = 3;
                    size = data[pos + 2];
                }
                if (pos + header + size > data.Length) return false;
                if (cmd == 0x12 && size >= 3 && data[pos + header + 1] == 0x44)
                {
                    byte v = data[pos + header + 2];
                    int lvl = v & 0x7F;
                    if (lvl <= 100)
                    {
                        percent = lvl;
                        charging = (v & 0x80) != 0;
                        return true;
                    }
                }
                pos += header + size;
            }
            return false;
        }

        public static byte[] BuildBatteryRequest()
        {
            return new byte[] { 0xAA, 0x13, 0x02, 0x00, 0x44 };
        }

        private static int FixedTokenLen(byte tok)
        {
            switch (tok)
            {
                case 0x42: return 2; // PID
                case 0x43: return 1; // MID
                case 0x44: return 1; // 电量
                case 0x45:
                case 0x46:
                case 0x47:
                case 0x4C:
                case 0x4F:
                case 0x51:
                case 0x53: return 1;
                case 0x48: return 6; // MAC
                case 0x4D: return 4; // 副固件版本
                case 0x50: return 4; // DAB 固件版本
                default: return -1;
            }
        }

        public static bool TryParseBatteryPayload(byte[] buf, int off, int len, bool clamp95To100, out int percent, out bool charging)
        {
            percent = -1; charging = false;
            if (buf == null || len < 3 || off < 0 || off + len > buf.Length) return false;
            // 官方响应 payload 首字节是设备序号；也兼容没有序号直接以 token 开头的固件
            for (int pass = 0; pass < 2; pass++)
            {
                int p = (pass == 0) ? off + 1 : off;
                int end = off + len;
                while (p < end)
                {
                    byte tok = buf[p];
                    int dataLen;
                    int hdr = 1;
                    if (tok == 0xC1 || tok == 0xC2)
                    {
                        if (p + 1 >= end) break;
                        dataLen = buf[p + 1];
                        hdr = 2;
                    }
                    else
                    {
                        dataLen = FixedTokenLen(tok);
                        if (dataLen < 0) break;
                    }
                    if (p + hdr + dataLen > end) break;
                    if (tok == 0x44 && dataLen >= 1)
                    {
                        byte v = buf[p + hdr];
                        int lvl = v & 0x7F;
                        if (clamp95To100 && lvl >= 95) lvl = 100;
                        if (lvl > 100) lvl = 100;
                        percent = lvl;
                        charging = (v & 0x80) != 0;
                        return true;
                    }
                    p += hdr + dataLen;
                }
            }
            return false;
        }

        public static bool TryParseBatteryFrame(byte[] data, bool clamp95To100, out int percent, out bool charging)
        {
            percent = -1; charging = false;
            if (data == null || data.Length < 5) return false;
            for (int i = 0; i + 4 < data.Length; i++)
            {
                if (data[i] != 0xAA || data[i + 1] != 0x12) continue;
                int len = data[i + 2];
                if (len < 3 || i + 3 + len > data.Length) continue;
                if (TryParseBatteryPayload(data, i + 3, len, clamp95To100, out percent, out charging)) return true;
            }
            return false;
        }

        /// <summary>解析 AA 12 响应中的设备信息 token（名称 c1、序列号 c2、固件 4d、PID 42）。</summary>
        public static void ParseInfoTokens(byte[] buf, int off, int len, out string name, out string serial, out string firmware, out string pid)
        {
            name = ""; serial = ""; firmware = ""; pid = "";
            if (buf == null || len < 3 || off < 0 || off + len > buf.Length) return;
            int p = off + 1;
            int end = off + len;
            while (p < end)
            {
                byte tok = buf[p];
                int dataLen; int hdr = 1;
                if (tok == 0xC1 || tok == 0xC2) { if (p + 1 >= end) break; dataLen = buf[p + 1]; hdr = 2; }
                else { dataLen = FixedTokenLen(tok); if (dataLen < 0) break; }
                if (p + hdr + dataLen > end) break;
                if (tok == 0xC1) name = DecodeAscii(buf, p + hdr, dataLen);
                else if (tok == 0xC2) serial = DecodeHex(buf, p + hdr, dataLen);
                else if (tok == 0x4D) firmware = DecodeHex(buf, p + hdr, dataLen);
                else if (tok == 0x42) pid = DecodeHex(buf, p + hdr, dataLen);
                p += hdr + dataLen;
            }
        }

        private static string DecodeAscii(byte[] b, int off, int len)
        {
            try { return Encoding.ASCII.GetString(b, off, len).Trim('\0', ' '); } catch { return ""; }
        }

        private static string DecodeHex(byte[] b, int off, int len)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < len; i++) sb.Append(b[off + i].ToString("X2"));
            return sb.ToString();
        }
    }

    public sealed class JblBleBatteryResult
    {
        public bool Ok;
        public int Percent;
        public bool Charging;
        public bool Coarse;
        public int RawLevel = -1;
        public string RangeText = "";
        public string Error = "";
        public string Source = "";
    }

    /// <summary>
    /// 通过 Windows Win32 BLE GATT API（BluetoothApis.dll）读取 JBL BLE 音响电量。
    /// 仅适用于 PROTOCOL_BLE 型号：Windows 为已连接的 BLE 设备创建 GATT 服务接口后，打开 JBL 自定义服务
    /// 65786365-6C70-6F69-6E74-2E636F6D0000，订阅 RX(…0001) 通知并向 TX(…0002) 写入 AA 13 02 00 44。
    /// 设备未以 BLE 方式连接、或型号走经典蓝牙 GATT（如 Flip 6）时返回失败，不伪造电量。
    /// </summary>
    public static class JblBleGattReader
    {
        private const string JblServiceUuid = "65786365-6c70-6f69-6e74-2e636f6d0000";
        private const string RxCharUuid = "0001";
        private const string TxCharUuid = "0002";

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public int Flags; public IntPtr Reserved; }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr hDevInfo, IntPtr devInfo, ref Guid interfaceClassGuid, int memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr hDevInfo, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData, int detailDataSize, out int requiredSize, IntPtr devInfoData);
        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr hDevInfo);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);

        [DllImport("BluetoothApis.dll", SetLastError = false)]
        private static extern int BluetoothGATTGetServices(SafeFileHandle hDevice, ushort count, IntPtr buffer, out ushort actual, uint flags);
        [DllImport("BluetoothApis.dll", SetLastError = false)]
        private static extern int BluetoothGATTGetCharacteristics(SafeFileHandle hDevice, ref BthLeGattService service, ushort count, IntPtr buffer, out ushort actual, uint flags);
        [DllImport("BluetoothApis.dll", SetLastError = false)]
        private static extern int BluetoothGATTGetDescriptors(SafeFileHandle hDevice, ref BthLeGattCharacteristic ch, ushort count, IntPtr buffer, out ushort actual, uint flags);
        [DllImport("BluetoothApis.dll", SetLastError = false)]
        private static extern int BluetoothGATTSetDescriptorValue(SafeFileHandle hDevice, ref BthLeGattDescriptor descriptor, IntPtr value, uint flags);
        [DllImport("BluetoothApis.dll", SetLastError = false)]
        private static extern int BluetoothGATTSetCharacteristicValue(SafeFileHandle hDevice, ref BthLeGattCharacteristic ch, IntPtr value, long reliableWriteContext, uint flags);
        [DllImport("BluetoothApis.dll", SetLastError = false)]
        private static extern int BluetoothGATTRegisterEvent(SafeFileHandle hDevice, int eventType, IntPtr eventParameter, GattEventCallback callback, IntPtr context, out IntPtr eventHandle, uint flags);
        [DllImport("BluetoothApis.dll", SetLastError = false)]
        private static extern int BluetoothGATTUnregisterEvent(IntPtr eventHandle, uint flags);

        [StructLayout(LayoutKind.Explicit, Size = 20)]
        private struct BthLeUuid
        {
            [FieldOffset(0)] public byte IsShortUuid;
            [FieldOffset(4)] public ushort ShortUuid;
            [FieldOffset(4)] public Guid LongUuid;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct BthLeGattService { public BthLeUuid ServiceUuid; public ushort AttributeHandle; }
        [StructLayout(LayoutKind.Sequential)]
        private struct BthLeGattCharacteristic
        {
            public ushort ServiceHandle;
            public BthLeUuid CharacteristicUuid;
            public ushort AttributeHandle;
            public ushort CharacteristicValueHandle;
            public byte IsBroadcastable, IsReadable, IsWritable, IsWritableWithoutResponse, IsSignedWritable, IsNotifiable, IsIndicatable, HasExtendedProperties;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct BthLeGattDescriptor
        {
            public ushort ServiceHandle;
            public ushort CharacteristicHandle;
            public int DescriptorType;
            public BthLeUuid DescriptorUuid;
            public ushort AttributeHandle;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct GattEventRegistration
        {
            public ushort NumCharacteristics;
            public BthLeGattCharacteristic Characteristics;
        }
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void GattEventCallback(int eventType, IntPtr eventOutParameter, IntPtr context);

        private sealed class WaitState
        {
            public readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
            public readonly List<byte> Bytes = new List<byte>();
        }

        private static string UuidStr(BthLeUuid u)
        {
            if (u.IsShortUuid != 0) return u.ShortUuid.ToString("X4");
            return u.LongUuid.ToString("D");
        }

        private static string FindInterfacePath(Guid guid, string mustContain1, string mustContain2)
        {
            IntPtr hDev = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, 2 | 16);
            if (hDev == new IntPtr(-1)) return null;
            string found = null;
            try
            {
                string m1 = (mustContain1 ?? "").ToUpperInvariant();
                string m2 = (mustContain2 ?? "").ToUpperInvariant();
                for (int i = 0; ; i++)
                {
                    SP_DEVICE_INTERFACE_DATA did = new SP_DEVICE_INTERFACE_DATA();
                    did.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                    if (!SetupDiEnumDeviceInterfaces(hDev, IntPtr.Zero, ref guid, i, ref did)) break;
                    int req = 0;
                    SetupDiGetDeviceInterfaceDetail(hDev, ref did, IntPtr.Zero, 0, out req, IntPtr.Zero);
                    if (req <= 0) continue;
                    IntPtr buf = Marshal.AllocHGlobal(req);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        int req2;
                        if (!SetupDiGetDeviceInterfaceDetail(hDev, ref did, buf, req, out req2, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                        string up = (path ?? "").ToUpperInvariant();
                        if (up.Contains(m1) && (m2.Length == 0 || up.Contains(m2))) { found = path; break; }
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(hDev); }
            return found;
        }

        private static void OnCharacteristicChanged(int eventType, IntPtr eventOutParameter, IntPtr context)
        {
            try
            {
                if (eventOutParameter == IntPtr.Zero || context == IntPtr.Zero) return;
                GCHandle h = GCHandle.FromIntPtr(context);
                WaitState st = h.Target as WaitState;
                if (st == null) return;
                int sizeOff = IntPtr.Size;      // BLUETOOTH_GATT_VALUE_CHANGED_EVENT: handle(2)+pad, DataSize(SIZE_T), ptr
                int ptrOff = IntPtr.Size * 2;
                long dataSize = Marshal.ReadIntPtr(eventOutParameter, sizeOff).ToInt64();
                IntPtr valPtr = Marshal.ReadIntPtr(eventOutParameter, ptrOff);
                if (valPtr == IntPtr.Zero || dataSize <= 0 || dataSize > 512) return;
                int n = Marshal.ReadInt32(valPtr, 0); // BTH_LE_GATT_CHARACTERISTIC_VALUE.DataSize
                if (n <= 0 || n > 512) return;
                byte[] chunk = new byte[n];
                Marshal.Copy(new IntPtr(valPtr.ToInt64() + 4), chunk, 0, n);
                st.Bytes.AddRange(chunk);
                st.Done.Set();
            }
            catch { }
        }

        public static JblBleBatteryResult Query(ulong bluetoothAddress, int timeoutMs)
        {
            JblBleBatteryResult res = new JblBleBatteryResult();
            string addrHex = bluetoothAddress.ToString("X12");
            Guid svcGuidClass = new Guid("6e3bb679-4372-40c8-9eaa-4509df260cd8");
            Guid devGuidClass = new Guid("781aee18-7733-4ce4-add0-91f41c67b592");
            try
            {
                // 优先使用 JBL 官方 BLE 自定义服务；部分型号的 PID 专属服务使用 04ff 开头的 UUID
                string svcPath = FindInterfacePath(svcGuidClass, addrHex, JblServiceUuid);
                if (svcPath == null) svcPath = FindInterfacePath(svcGuidClass, addrHex, "65786365-6c70-6f69-6e74-2e");
                if (svcPath == null)
                {
                    res.Error = "未发现 JBL 蓝牙 LE 服务接口（设备需以 BLE 方式在线）";
                    return res;
                }
                string devPath = FindInterfacePath(devGuidClass, addrHex, null);
                if (devPath == null)
                {
                    res.Error = "未发现蓝牙 LE 设备接口";
                    return res;
                }

                SafeFileHandle hDev = CreateFile(devPath, 0x80000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                SafeFileHandle hSvc = CreateFile(svcPath, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                try
                {
                    if (hDev.IsInvalid || hSvc.IsInvalid)
                    {
                        res.Error = "无法打开蓝牙 LE 服务（错误码 " + Marshal.GetLastWin32Error() + "）";
                        return res;
                    }
                    BthLeGattService targetSvc = new BthLeGattService();
                    bool svcFound = false;
                    BthLeGattCharacteristic rx = new BthLeGattCharacteristic();
                    BthLeGattCharacteristic tx = new BthLeGattCharacteristic();
                    bool rxFound = false, txFound = false;
                    List<BthLeGattService> svcs = ReadServices(hDev);
                    int svcSize = Marshal.SizeOf(typeof(BthLeGattService));
                    int chSize = Marshal.SizeOf(typeof(BthLeGattCharacteristic));
                    // 先找标准 JBL 服务
                    for (int i = 0; i < svcs.Count; i++)
                    {
                        if (!string.Equals(UuidStr(svcs[i].ServiceUuid), JblServiceUuid, StringComparison.OrdinalIgnoreCase)) continue;
                        targetSvc = svcs[i]; svcFound = true; break;
                    }
                    if (!svcFound)
                    {
                        // 回退：任一同时含 0001/0002 特征的服务
                        for (int i = 0; i < svcs.Count && !svcFound; i++)
                        {
                            List<BthLeGattCharacteristic> probe = ReadCharacteristics(hDev, svcs[i]);
                            bool a = false, b = false;
                            for (int j = 0; j < probe.Count; j++)
                            {
                                string u = UuidStr(probe[j].CharacteristicUuid);
                                if (u.EndsWith(RxCharUuid, StringComparison.OrdinalIgnoreCase)) a = true;
                                if (u.EndsWith(TxCharUuid, StringComparison.OrdinalIgnoreCase)) b = true;
                            }
                            if (a && b && svcs[i].ServiceUuid.IsShortUuid == 0) { targetSvc = svcs[i]; svcFound = true; }
                        }
                    }
                    if (!svcFound) { res.Error = "未找到 JBL 自定义 GATT 服务"; return res; }
                    List<BthLeGattCharacteristic> chars = ReadCharacteristics(hDev, targetSvc);
                    for (int i = 0; i < chars.Count; i++)
                    {
                        string u = UuidStr(chars[i].CharacteristicUuid);
                        if (u.EndsWith(RxCharUuid, StringComparison.OrdinalIgnoreCase) && chars[i].IsNotifiable != 0) { rx = chars[i]; rxFound = true; }
                        else if (u.EndsWith(TxCharUuid, StringComparison.OrdinalIgnoreCase)) { tx = chars[i]; txFound = true; }
                    }
                    if (!rxFound || !txFound) { res.Error = "JBL 服务缺少 RX/TX 特征"; return res; }

                    int hr = EnableNotifications(hSvc, ref rx);
                    if (hr != 0) { res.Error = "订阅通知失败 0x" + hr.ToString("X8"); return res; }

                    WaitState state = new WaitState();
                    GCHandle gch = GCHandle.Alloc(state);
                    GattEventCallback cb = OnCharacteristicChanged;
                    IntPtr evtHandle = IntPtr.Zero;
                    try
                    {
                        GattEventRegistration reg = new GattEventRegistration();
                        reg.NumCharacteristics = 1;
                        reg.Characteristics = rx;
                        int regSize = Marshal.SizeOf(typeof(GattEventRegistration));
                        IntPtr regPtr = Marshal.AllocHGlobal(regSize);
                        try
                        {
                            Marshal.StructureToPtr(reg, regPtr, false);
                            hr = BluetoothGATTRegisterEvent(hSvc, 0, regPtr, cb, GCHandle.ToIntPtr(gch), out evtHandle, 0);
                        }
                        finally { Marshal.FreeHGlobal(regPtr); }
                        if (hr != 0) { res.Error = "注册通知回调失败 0x" + hr.ToString("X8"); return res; }

                        byte[] req = JblProtocol.BuildBatteryRequest();
                        int whr = WriteCharacteristic(hSvc, ref tx, req, 0);
                        if (whr != 0) whr = WriteCharacteristic(hSvc, ref tx, req, 0x20);
                        if (whr != 0) { res.Error = "写入电量请求失败 0x" + whr.ToString("X8"); return res; }

                        DateTime deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(800, timeoutMs));
                        int percent; bool charging;
                        while (DateTime.UtcNow < deadline)
                        {
                            int wait = (int)Math.Max(10, (deadline - DateTime.UtcNow).TotalMilliseconds);
                            if (!state.Done.Wait(wait)) break;
                            state.Done.Reset();
                            byte[] snapshot;
                            lock (state.Bytes) snapshot = state.Bytes.ToArray();
                            if (JblProtocol.TryParseBatteryFrame(snapshot, true, out percent, out charging))
                            {
                                res.Ok = true; res.Percent = percent; res.Charging = charging;
                                return res;
                            }
                            if (snapshot.Length > 1024) lock (state.Bytes) state.Bytes.RemoveRange(0, snapshot.Length - 256);
                        }
                        res.Error = "JBL 设备未返回电量帧（超时）";
                        return res;
                    }
                    finally
                    {
                        if (evtHandle != IntPtr.Zero) { try { BluetoothGATTUnregisterEvent(evtHandle, 0); } catch { } }
                        GC.KeepAlive(cb);
                        gch.Free();
                        state.Done.Dispose();
                    }
                }
                finally
                {
                    try { if (!hSvc.IsInvalid) hSvc.Close(); } catch { }
                    try { if (!hDev.IsInvalid) hDev.Close(); } catch { }
                }
            }
            catch (Exception ex)
            {
                res.Error = "读取异常：" + ex.Message;
                return res;
            }
        }

        private static List<BthLeGattService> ReadServices(SafeFileHandle hDev)
        {
            List<BthLeGattService> list = new List<BthLeGattService>();
            ushort cnt = 0;
            int hr = BluetoothGATTGetServices(hDev, 0, IntPtr.Zero, out cnt, 0);
            if (cnt == 0) return list;
            int sz = Marshal.SizeOf(typeof(BthLeGattService));
            IntPtr buf = Marshal.AllocHGlobal(sz * cnt);
            try
            {
                ushort act = 0;
                hr = BluetoothGATTGetServices(hDev, cnt, buf, out act, 0);
                if (hr != 0) return list;
                for (int i = 0; i < act; i++)
                    list.Add((BthLeGattService)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + i * sz), typeof(BthLeGattService)));
            }
            finally { Marshal.FreeHGlobal(buf); }
            return list;
        }

        private static List<BthLeGattCharacteristic> ReadCharacteristics(SafeFileHandle hDev, BthLeGattService svc)
        {
            List<BthLeGattCharacteristic> list = new List<BthLeGattCharacteristic>();
            BthLeGattService s = svc;
            ushort cnt = 0;
            BluetoothGATTGetCharacteristics(hDev, ref s, 0, IntPtr.Zero, out cnt, 0);
            if (cnt == 0) return list;
            int sz = Marshal.SizeOf(typeof(BthLeGattCharacteristic));
            IntPtr buf = Marshal.AllocHGlobal(sz * cnt);
            try
            {
                ushort act = 0;
                int hr = BluetoothGATTGetCharacteristics(hDev, ref s, cnt, buf, out act, 0);
                if (hr != 0) return list;
                for (int i = 0; i < act; i++)
                    list.Add((BthLeGattCharacteristic)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + i * sz), typeof(BthLeGattCharacteristic)));
            }
            finally { Marshal.FreeHGlobal(buf); }
            return list;
        }

        private static int EnableNotifications(SafeFileHandle hSvc, ref BthLeGattCharacteristic rx)
        {
            BthLeGattCharacteristic r = rx;
            ushort cnt = 0;
            BluetoothGATTGetDescriptors(hSvc, ref r, 0, IntPtr.Zero, out cnt, 0);
            if (cnt == 0) return unchecked((int)0x80070490);
            int dsz = Marshal.SizeOf(typeof(BthLeGattDescriptor));
            IntPtr buf = Marshal.AllocHGlobal(dsz * cnt);
            try
            {
                ushort act = 0;
                int hr = BluetoothGATTGetDescriptors(hSvc, ref r, cnt, buf, out act, 0);
                if (hr != 0) return hr;
                BthLeGattDescriptor cccd = new BthLeGattDescriptor();
                bool found = false;
                for (int i = 0; i < act; i++)
                {
                    BthLeGattDescriptor d = (BthLeGattDescriptor)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + i * dsz), typeof(BthLeGattDescriptor));
                    if (d.DescriptorType == 2 || (d.DescriptorUuid.IsShortUuid != 0 && d.DescriptorUuid.ShortUuid == 0x2902)) { cccd = d; found = true; break; }
                }
                if (!found) return unchecked((int)0x80070490);
                // BTH_LE_GATT_DESCRIPTOR_VALUE: DescriptorType(4) + DescriptorUuid(20) + union(48) + DataSize(4) + Data
                IntPtr val = Marshal.AllocHGlobal(96);
                try
                {
                    for (int i = 0; i < 96; i++) Marshal.WriteByte(val, i, 0);
                    Marshal.WriteInt32(val, 0, 2); // ClientCharacteristicConfiguration
                    Marshal.WriteByte(val, 4, 1);  // IsShortUuid
                    Marshal.WriteInt16(val, 8, 0x2902);
                    Marshal.WriteByte(val, 24, 1); // union.ClientCharacteristicConfiguration.IsSubscribeToNotification
                    Marshal.WriteInt32(val, 72, 2);
                    Marshal.WriteByte(val, 76, 1);
                    Marshal.WriteByte(val, 77, 0);
                    return BluetoothGATTSetDescriptorValue(hSvc, ref cccd, val, 0);
                }
                finally { Marshal.FreeHGlobal(val); }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        private static int WriteCharacteristic(SafeFileHandle hSvc, ref BthLeGattCharacteristic ch, byte[] data, uint flags)
        {
            BthLeGattCharacteristic c = ch;
            int size = 4 + data.Length;
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.WriteInt32(buf, 0, data.Length);
                for (int i = 0; i < data.Length; i++) Marshal.WriteByte(buf, 4 + i, data[i]);
                return BluetoothGATTSetCharacteristicValue(hSvc, ref c, buf, 0, flags);
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
    }
}