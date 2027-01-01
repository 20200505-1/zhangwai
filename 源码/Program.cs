using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace PeripheralBattery
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            // 单文件版：首次运行先把内嵌的随包运行时资源释放到 exe 目录（不可写时退回用户目录）。
            // 必须在任何 AppPaths / 插件 / 驱动路径被读取之前执行。
            try
            {
                if (!RuntimeBundle.Ensure())
                {
                    try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "zhangwai_runtime_extract_error.txt"), "内嵌运行时资源解压失败：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")); } catch { }
                }
            }
            catch { }
            bool selfTest = false;
            bool eqForm = false;
            bool eqShot = false;
            bool airpodsForm = false;
            bool airpodsShot = false;
            bool airpodsRealShot = false;
            bool airpodsDiagShot = false;
            bool aapBridgeTest = false;
            bool installAirpodsTask = false;
            bool airpodsNativeHost = false;
            bool legacyTaskStart = false;
            bool legacyTaskRestore = false;
            bool airpodsE2E = false;
            int airpodsE2EWait = 20;
            bool demoAirpodsH2 = false;
            bool sonyShot = false;
            bool jblBrandShot = false;
            int eqWaitMs = 16000;
            string eqShotPath = Path.Combine(Path.GetTempPath(), "zw_eq_shot.png");
            string aboutShotPath = null;
            string speedShotPath = null;
            string speedShotMainPath = null;
            string speedShotDiagPath = null;
            string speedShotLowPath = null;
            string speedShotGuidePath = null;
            int speedShotRow = 0;
            int speedShotDiagWait = 18000;
            if (args != null)
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--selftest", StringComparison.OrdinalIgnoreCase)) selfTest = true;
                    if (string.Equals(args[i], "--eqform", StringComparison.OrdinalIgnoreCase)) eqForm = true;
                    if (string.Equals(args[i], "--eqshot", StringComparison.OrdinalIgnoreCase)) eqShot = true;
                    if (string.Equals(args[i], "--airpodsform", StringComparison.OrdinalIgnoreCase)) airpodsForm = true;
                    if (string.Equals(args[i], "--airpodsshot", StringComparison.OrdinalIgnoreCase)) airpodsShot = true;
                    if (string.Equals(args[i], "--demo-airpods-h2", StringComparison.OrdinalIgnoreCase)) demoAirpodsH2 = true;
                    if (string.Equals(args[i], "--airpodsrealshot", StringComparison.OrdinalIgnoreCase)) airpodsRealShot = true;
                    if (string.Equals(args[i], "--airpodsdiag", StringComparison.OrdinalIgnoreCase)) airpodsDiagShot = true;
                    if (string.Equals(args[i], "--aapbridge-test", StringComparison.OrdinalIgnoreCase)) aapBridgeTest = true;
                    if (string.Equals(args[i], "--install-airpods-task", StringComparison.OrdinalIgnoreCase)) installAirpodsTask = true;
                    if (string.Equals(args[i], "--airpods-native-host", StringComparison.OrdinalIgnoreCase)) airpodsNativeHost = true;
                    if (string.Equals(args[i], "--airpods-e2e", StringComparison.OrdinalIgnoreCase)) airpodsE2E = true;
                    if (string.Equals(args[i], "--airpods-e2e-wait", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        int w; if (int.TryParse(args[i + 1], out w)) airpodsE2EWait = Math.Max(1, Math.Min(120, w));
                    }
                    if (string.Equals(args[i], "--task-start", StringComparison.OrdinalIgnoreCase)) legacyTaskStart = true;
                    if (string.Equals(args[i], "--restore-bluetooth", StringComparison.OrdinalIgnoreCase)) legacyTaskRestore = true;
                    if (string.Equals(args[i], "--sonyshot", StringComparison.OrdinalIgnoreCase)) sonyShot = true;
                    if (string.Equals(args[i], "--jblbrandshot", StringComparison.OrdinalIgnoreCase)) { eqShot = true; jblBrandShot = true; }
                    if (string.Equals(args[i], "--eqwait", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        int w; if (int.TryParse(args[i + 1], out w)) eqWaitMs = Math.Max(500, Math.Min(40000, w));
                    }
                    if (string.Equals(args[i], "--eqpath", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        eqShotPath = args[i + 1];
                    if (string.Equals(args[i], "--aboutshot", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        aboutShotPath = args[i + 1];
                    if (string.Equals(args[i], "--speedshot", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        speedShotPath = args[i + 1];
                    if (string.Equals(args[i], "--speedshot-main", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        speedShotMainPath = args[i + 1];
                    if (string.Equals(args[i], "--speedshot-diag", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        speedShotDiagPath = args[i + 1];
                    if (string.Equals(args[i], "--speedshot-low", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        speedShotLowPath = args[i + 1];
                    if (string.Equals(args[i], "--speedshot-guide", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        speedShotGuidePath = args[i + 1];
                    if (string.Equals(args[i], "--speedshot-diag-wait", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        int dw; if (int.TryParse(args[i + 1], out dw)) speedShotDiagWait = Math.Max(1000, Math.Min(40000, dw));
                    }
                    if (string.Equals(args[i], "--speedshot-row", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        int sr; if (int.TryParse(args[i + 1], out sr)) speedShotRow = Math.Max(0, sr);
                    }
                }
            if (speedShotPath != null || speedShotMainPath != null || speedShotDiagPath != null || speedShotLowPath != null || speedShotGuidePath != null)
            {
                // 仅用于截图验证网络测速页、测速历史面板与双栈检测页，不加载托盘/设备轮询。
                try { Native.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                using (NetSpeedForm f = new NetSpeedForm())
                {
                    f.Show();
                    DateTime until = DateTime.UtcNow.AddMilliseconds(600);
                    while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(25); }
                    if (speedShotMainPath != null)
                    {
                        using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                        {
                            f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                            bmp.Save(speedShotMainPath, ImageFormat.Png);
                        }
                    }
                    if (speedShotDiagPath != null)
                    {
                        MethodInfo sw = typeof(NetSpeedForm).GetMethod("SwitchPage", BindingFlags.Instance | BindingFlags.NonPublic);
                        if (sw != null) sw.Invoke(f, new object[] { true });
                        FieldInfo runningField = typeof(NetSpeedForm).GetField("_diagRunning", BindingFlags.Instance | BindingFlags.NonPublic);
                        DateTime deadline = DateTime.UtcNow.AddMilliseconds(speedShotDiagWait);
                        while (DateTime.UtcNow < deadline)
                        {
                            Application.DoEvents();
                            Thread.Sleep(30);
                            bool running = runningField != null && (bool)runningField.GetValue(f);
                            if (!running && DateTime.UtcNow > deadline.AddMilliseconds(-speedShotDiagWait).AddMilliseconds(600)) break;
                        }
                        until = DateTime.UtcNow.AddMilliseconds(500);
                        while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(25); }
                        using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                        {
                            f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                            bmp.Save(speedShotDiagPath, ImageFormat.Png);
                        }
                    }
                    if (speedShotLowPath != null)
                    {
                        MethodInfo sw = typeof(NetSpeedForm).GetMethod("SwitchPageTo", BindingFlags.Instance | BindingFlags.NonPublic);
                        if (sw != null) sw.Invoke(f, new object[] { 2 });
                        FieldInfo runningField = typeof(NetSpeedForm).GetField("_diagRunning", BindingFlags.Instance | BindingFlags.NonPublic);
                        DateTime deadline = DateTime.UtcNow.AddMilliseconds(speedShotDiagWait);
                        while (DateTime.UtcNow < deadline)
                        {
                            Application.DoEvents();
                            Thread.Sleep(30);
                            bool running = runningField != null && (bool)runningField.GetValue(f);
                            if (!running && DateTime.UtcNow > deadline.AddMilliseconds(-speedShotDiagWait).AddMilliseconds(600)) break;
                        }
                        until = DateTime.UtcNow.AddMilliseconds(500);
                        while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(25); }
                        using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                        {
                            f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                            bmp.Save(speedShotLowPath, ImageFormat.Png);
                        }
                    }
                    if (speedShotGuidePath != null)
                    {
                        MethodInfo handle = typeof(NetSpeedForm).GetMethod("HandleHit", BindingFlags.Instance | BindingFlags.NonPublic);
                        if (handle != null) handle.Invoke(f, new object[] { "guide" });
                        until = DateTime.UtcNow.AddMilliseconds(500);
                        while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(25); }
                        using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                        {
                            f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                            bmp.Save(speedShotGuidePath, ImageFormat.Png);
                        }
                    }
                    if (speedShotPath != null)
                    {
                        MethodInfo open = typeof(NetSpeedForm).GetMethod("OpenHistory", BindingFlags.Instance | BindingFlags.NonPublic);
                        if (open != null) open.Invoke(f, null);
                        if (speedShotRow > 0)
                        {
                            FieldInfo sel = typeof(NetSpeedForm).GetField("_historySelected", BindingFlags.Instance | BindingFlags.NonPublic);
                            FieldInfo page = typeof(NetSpeedForm).GetField("_historyPage", BindingFlags.Instance | BindingFlags.NonPublic);
                            if (sel != null) sel.SetValue(f, speedShotRow);
                            if (page != null) page.SetValue(f, speedShotRow / 6);
                            f.Invalidate();
                        }
                        until = DateTime.UtcNow.AddMilliseconds(700);
                        while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(25); }
                        using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                        {
                            f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                            bmp.Save(speedShotPath, ImageFormat.Png);
                        }
                    }
                }
                return;
            }
            if (aboutShotPath != null)
            {
                // v18.69.0：仅用于截图验证设置页「关于掌外」卡片，不加载托盘/设备轮询。
                try { Native.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                using (SettingsForm f = new SettingsForm(new AppState()))
                {
                    f.Show();
                    DateTime until = DateTime.UtcNow.AddMilliseconds(500);
                    while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(25); }
                    f.FocusAbout();
                    until = DateTime.UtcNow.AddMilliseconds(900);
                    while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(25); }
                    using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                    {
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                        bmp.Save(aboutShotPath, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                return;
            }
            if (airpodsNativeHost)
            {
                // v18.34：按需任务 / 退出还原调用掌外自身进入极简隐藏宿主（不建窗口、不加载主界面、加载原生 DLL 运行直连模块）
                List<string> hostArgs = new List<string>();
                if (args != null)
                    for (int i = 0; i < args.Length; i++)
                        if (!string.Equals(args[i], "--airpods-native-host", StringComparison.OrdinalIgnoreCase))
                            hostArgs.Add(args[i]);
                Environment.ExitCode = AirPodsEngineManager.RunNativeHost(hostArgs.ToArray());
                return;
            }
            if (legacyTaskStart || legacyTaskRestore)
            {
                // v18.34：旧版按需任务（路径为 zw-airpods-engine.exe）启动放在旧路径的掌外自身副本时，自动迁移任务并转交隐藏宿主。
                Environment.ExitCode = AirPodsEngineManager.RunLegacyBridge(args);
                return;
            }
            if (airpodsE2E)
            {
                // 诊断入口：走与设置页「启用 AirPods 控制」完全相同的原生按需启动 / 迁移 / 停止流程，结果写到临时文件。
                string stepPath = Path.Combine(Path.GetTempPath(), "zw_airpods_e2e_steps.txt");
                Action<string> step = delegate(string s) { try { File.AppendAllText(stepPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + "\r\n"); } catch { } };
                try { File.Delete(stepPath); } catch { }
                step("begin");
                string emsg;
                bool ok = AirPodsEngineManager.StartAndWaitForPipe(60000, "", out emsg);
                step("started=" + ok + " msg=" + emsg);
                string rpt = "started=" + ok + " msg=" + emsg + "\r\n";
                Thread.Sleep(Math.Max(1, airpodsE2EWait) * 1000);
                step("sleep done");
                AirPodsEngineStatus st = AirPodsEngineManager.GetStatus();
                step("status1 done");
                rpt += "running=" + st.EngineRunning + " pipe=" + st.PipePresent + " adapter=" + st.AdapterService + " ver=" + st.Version + "\r\n";
                string smsg;
                bool stopped = AirPodsEngineManager.StopEngine(20000, out smsg);
                step("stop done=" + stopped);
                AirPodsEngineStatus st2 = AirPodsEngineManager.GetStatus();
                step("status2 done");
                rpt += "stopped=" + stopped + " msg=" + smsg + " adapter=" + st2.AdapterService + " pipe=" + st2.PipePresent + " running=" + st2.EngineRunning + "\r\n";
                try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "zw_airpods_e2e.txt"), rpt, System.Text.Encoding.UTF8); } catch { }
                Environment.ExitCode = ok ? 0 : 1;
                return;
            }
            if (installAirpodsTask)
            {
                // v18.33：首次启用时由掌外自身提权运行一次，注册两个按需控制任务（无登录触发器，不随开机运行）。
                Environment.ExitCode = AirPodsEngineManager.RegisterEngineTasksElevated() ? 0 : 1;
                return;
            }
            if (selfTest)
            {
                RunSelfTest();
                return;
            }
            if (aapBridgeTest)
            {
                // v18.32：真实桥接自检（需 zw-airpods-engine 已在运行）。读取 H2 状态后切一次降噪并等耳机回报。
                string report = "";
                try
                {
                    AirPodsAapBridge bridge = new AirPodsAapBridge();
                    bridge.SetModel(0x2014);
                    AirPodsControlResult r = bridge.ConnectAndRead(6000);
                    report = "available=" + r.Available + " connected=" + r.Connected + " ok=" + r.Ok
                        + " init=" + bridge.InitStage + " msg=" + r.Message;
                    AirPodsH2State st = bridge.State;
                    report += "\r\nbefore: mode=" + st.ListeningMode + " batteryL=" + st.LeftBattery
                        + " batteryR=" + st.RightBattery + " case=" + st.CaseBattery + " burst=" + st.SettingsBurstSeen;
                    if (r.Ok && r.Connected)
                    {
                        // 等首轮回报突发稳定后再切换（真实界面由用户点击触发，通常晚于首轮订阅回报）。
                        Thread.Sleep(1200);
                        st = bridge.State;
                        report += "\r\nbefore2: mode=" + st.ListeningMode + " batteryL=" + st.LeftBattery
                            + " batteryR=" + st.RightBattery + " case=" + st.CaseBattery
                            + " earL=" + st.LeftEar + " earR=" + st.RightEar + " click=" + st.ClickSpeed;
                        // 不依赖佩戴状态的设置项：连按速度 默认→较慢→默认，验证 AAP 命令双向通路。
                        int origClick = st.ClickSpeed >= 0 ? st.ClickSpeed : 0;
                        AirPodsControlResult c1 = bridge.SetClickSpeed(origClick == 1 ? 2 : 1, 3500);
                        report += "\r\nsetClick: ok=" + c1.Ok + " msg=" + c1.Message;
                        AirPodsControlResult c2 = bridge.SetClickSpeed(origClick, 3500);
                        report += "\r\nrestoreClick: ok=" + c2.Ok + " msg=" + c2.Message;
                        // 若耳机当前在耳（ear=0），再测聆听模式切换（透传 → 降噪）。
                        if (st.LeftEar == 0 && st.RightEar == 0)
                        {
                            AirPodsControlResult s1 = bridge.SetListeningMode(AirPodsAapProtocol.ModeTransparency, 3500);
                            report += "\r\nsetTransparency: ok=" + s1.Ok + " mode=" + s1.Mode + " msg=" + s1.Message;
                            AirPodsControlResult s2 = bridge.SetListeningMode(AirPodsAapProtocol.ModeAnc, 3500);
                            report += "\r\nsetAnc: ok=" + s2.Ok + " mode=" + s2.Mode + " msg=" + s2.Message;
                        }
                        else
                        {
                            report += "\r\nlisteningModeSkip: 耳机未在耳（earL=" + st.LeftEar + " earR=" + st.RightEar + "）";
                        }
                        AirPodsH2State st2 = bridge.State;
                        report += "\r\nafter: mode=" + st2.ListeningMode + " click=" + st2.ClickSpeed
                            + " rx=" + bridge.PacketsRx + " tx=" + bridge.PacketsTx;
                    }
                    bridge.Dispose();
                }
                catch (Exception ex) { report += "\r\nexception=" + ex; }
                try { File.WriteAllText(eqShotPath + ".aap.txt", report, System.Text.Encoding.UTF8); } catch { }
                return;
            }
            if (sonyShot)
            {
                try { Native.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                DeviceState demo = new DeviceState();
                demo.Kind = DeviceKind.Headset; demo.Name = "索尼 WI-SP500";
                demo.Connected = true; demo.Live = true;
                using (SonySpForm f = new SonySpForm(demo.Name, demo))
                {
                    // 仅截图预览：展示有真实端点时的可用态外观；不代表当前真机已连接。
                    f.ApplyShotPreview(68, false, "耳机 (WI-SP500)");
                    f.Show();
                    DateTime until = DateTime.UtcNow.AddMilliseconds(900);
                    while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(25); }
                    Application.DoEvents();
                    using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                    {
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                        bmp.Save(eqShotPath, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    // 同时输出图标多尺寸预览，便于核对 24/30/48/100 px 的辨识度
                    try
                    {
                        string iconPath = eqShotPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                            ? eqShotPath.Substring(0, eqShotPath.Length - 4) + "_icon.png" : eqShotPath + "_icon.png";
                        using (Bitmap ib = new Bitmap(700, 230))
                        {
                            using (Graphics ig = Graphics.FromImage(ib))
                            {
                                ig.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                                ig.Clear(Color.FromArgb(238, 246, 255));
                                using (SolidBrush sb = new SolidBrush(Color.FromArgb(38, 154, 235))) ig.FillRectangle(sb, 24, 22, 140, 140);
                                IconPainter.DrawSonyWisp500(ig, new RectangleF(44, 42, 100, 100), Color.White);
                                using (SolidBrush sb = new SolidBrush(Color.White)) ig.FillRectangle(sb, 190, 22, 230, 140);
                                IconPainter.DrawSonyWisp500(ig, new RectangleF(240, 42, 100, 100), Color.FromArgb(37, 99, 235));
                                IconPainter.DrawSonyWisp500(ig, new RectangleF(448, 50, 48, 48), Color.FromArgb(37, 99, 235));
                                IconPainter.DrawSonyWisp500(ig, new RectangleF(520, 60, 30, 30), Color.FromArgb(37, 99, 235));
                                IconPainter.DrawSonyWisp500(ig, new RectangleF(574, 66, 24, 24), Color.FromArgb(37, 99, 235));
                                IconPainter.DrawSonyWisp500(ig, new RectangleF(620, 60, 30, 30), Color.FromArgb(255, 190, 120));
                                using (SolidBrush sb = new SolidBrush(Color.FromArgb(30, 41, 59)))
                                    ig.DrawString("WI-SP500 icon preview 100 / 48 / 30 / 24 px", new Font("Segoe UI", 10f, FontStyle.Bold), sb, 24, 190);
                            }
                            ib.Save(iconPath, System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    catch { }
                    f.Close();
                }
                return;
            }
            if (airpodsRealShot)
            {
                // v18.25 预览：真实 AirPodsForm（无模拟通道），验证简洁控制卡在「耳机在充电盒、未启用控制」场景下的界面。
                try { Native.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                DeviceState rdemo = new DeviceState();
                rdemo.Kind = DeviceKind.Headset; rdemo.Name = "Apple AirPods Pro 2 (USB-C)";
                rdemo.Key = "btcon:40B3FA64A4B0";
                rdemo.Connected = true; rdemo.Live = true;
                // v18.25：用「左右耳在充电盒内充电、盒子 60%」的真机截图场景预览简洁控制卡（在盒内不连接）
                rdemo.HasPercent = true; rdemo.Percent = 100;
                rdemo.HasParts = true; rdemo.LeftPercent = 100; rdemo.RightPercent = 100; rdemo.CasePercent = 60;
                rdemo.LeftCharging = true; rdemo.RightCharging = true; rdemo.CaseCharging = false;
                rdemo.HeadsetInCase = true; rdemo.LeftInCase = true; rdemo.RightInCase = true;
                rdemo.UpdatedUtc = DateTime.UtcNow;
                using (AirPodsForm f = new AirPodsForm(rdemo.Name, rdemo, null))
                {
                    f.Show();
                    DateTime until = DateTime.UtcNow.AddMilliseconds(Math.Max(1200, Math.Min(9000, eqWaitMs)));
                    while (DateTime.UtcNow < until)
                    {
                        Application.DoEvents();
                        if (!f.IsBusy) break;
                        Thread.Sleep(40);
                    }
                    DateTime settle = DateTime.UtcNow.AddMilliseconds(500);
                    while (DateTime.UtcNow < settle) { Application.DoEvents(); Thread.Sleep(25); }
                    if (airpodsDiagShot)
                    {
                        f.PreviewShowDiag();
                        DateTime settleDiag = DateTime.UtcNow.AddMilliseconds(300);
                        while (DateTime.UtcNow < settleDiag) { Application.DoEvents(); Thread.Sleep(25); }
                    }
                    Application.DoEvents();
                    using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                    {
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                        bmp.Save(eqShotPath, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    AirPodsEngineStatus rs = f.EngineStatusSnapshot;
                    if (rs != null)
                    {
                        try
                        {
                            File.WriteAllText(eqShotPath + ".txt",
                                "enginePresent=" + rs.EnginePresent + " engineRunning=" + rs.EngineRunning + " pipe=" + rs.PipePresent
                                + " usbip=" + rs.UsbipPresent + " installedPath=" + rs.UsbipExe + " adapter=" + rs.AdapterName
                                + " airpods=" + rs.AirPodsName + " connected=" + rs.AirPodsConnected + " version=" + rs.Version
                                + " statusKind=" + f.StatusKind + " status=" + f.StatusText
                                + " err=" + rs.Error, System.Text.Encoding.UTF8);
                        }
                        catch { }
                    }
                    f.Close();
                }
                return;
            }
            if (airpodsShot || demoAirpodsH2)
            {
                try { Native.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                DeviceState demo = new DeviceState();
                demo.Kind = DeviceKind.Headset; demo.Name = "Apple AirPods Pro 2 (USB-C)";
                demo.Connected = true; demo.Live = true; demo.HasPercent = true; demo.Percent = 84;
                demo.HasParts = true; demo.LeftPercent = 88; demo.RightPercent = 86; demo.CasePercent = 76;
                demo.UpdatedUtc = DateTime.UtcNow;
                // v18.23：改用离线 H2 模拟通道（AirPods Pro 2 USB-C 能力矩阵 + 1% 电量 + 全量设置），用于预览/验收界面。
                using (AirPodsForm f = new AirPodsForm(demo.Name, demo, null, AirPodsAapSimulator.CreatePro2Demo()))
                {
                    if (airpodsShot)
                    {
                        f.Show();
                        DateTime until = DateTime.UtcNow.AddMilliseconds(Math.Max(700, Math.Min(6000, eqWaitMs > 3000 ? 1500 : eqWaitMs)));
                        while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(25); }
                        Application.DoEvents();
                        using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                        {
                            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                            bmp.Save(eqShotPath, System.Drawing.Imaging.ImageFormat.Png);
                        }
                        f.Close();
                    }
                    else
                    {
                        Application.Run(f);
                    }
                }
                return;
            }
            if (airpodsForm)
            {
                try { Native.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                DeviceState demo = new DeviceState();
                demo.Kind = DeviceKind.Headset; demo.Name = "Apple AirPods Pro 2 (USB-C)";
                demo.Connected = true; demo.Live = true; demo.HasPercent = true; demo.Percent = 84;
                demo.HasParts = true; demo.LeftPercent = 88; demo.RightPercent = 86; demo.CasePercent = 76;
                demo.UpdatedUtc = DateTime.UtcNow;
                // v18.23：预览使用离线 H2 模拟会话；真实设备页面仍从主界面「设备设置」进入并经命名管道桥接。
                Application.Run(new AirPodsForm(demo.Name, demo, null, AirPodsAapSimulator.CreatePro2Demo()));
                return;
            }
            Func<Form> createJblForm = delegate
                {
                    try
                    {
                        string demoJblName = jblBrandShot ? "JBL Charge 5" : "JBL Flip 6";
                        string dll = Path.Combine(PluginManager.GetPluginDir("jbl-portable"), "JblPlugin.dll");
                        if (!File.Exists(dll)) return null;
                        Assembly asm = Assembly.LoadFrom(dll);
                        Type jt = asm.GetType("PeripheralBattery.JblEqForm");
                        if (jt == null) return null;
                        return Activator.CreateInstance(jt, new object[] { demoJblName, JblCatalog.MatchSpeaker(demoJblName) }) as Form;
                    }
                    catch { return null; }
                };
                if (eqShot)
                {
                    try { Native.SetProcessDPIAware(); } catch { }
                    Application.EnableVisualStyles();
                    using (Form f = createJblForm())
                    {
                        if (f == null)
                        {
                            try { File.WriteAllText(eqShotPath + ".txt", "JBL 插件未安装：plugins\\jbl-portable\\JblPlugin.dll 不存在"); } catch { }
                            return;
                        }
                        f.Show();
                        DateTime until = DateTime.UtcNow.AddMilliseconds(eqWaitMs);
                        while (DateTime.UtcNow < until)
                        {
                            Application.DoEvents();
                            Thread.Sleep(25);
                        }
                        Application.DoEvents();
                        using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                        {
                            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                            bmp.Save(eqShotPath, System.Drawing.Imaging.ImageFormat.Png);
                        }
                        f.Close();
                    }
                    return;
                }
                if (eqForm)
                {
                    try { Native.SetProcessDPIAware(); } catch { }
                    Application.EnableVisualStyles();
                    Form f = createJblForm();
                    if (f == null)
                    {
                        MessageBox.Show("JBL 插件未安装：请先识别 JBL 音响让掌外自动安装插件。", "掌外 ZhangwaiHub");
                        return;
                    }
                    Application.Run(f);
                    return;
                }
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "PeripheralBatteryAssistant_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    // 若旧版（外设电量助手）仍在运行，切换到它的主窗口，避免重复实例。
                    IntPtr existing = Native.FindWindowW(null, "掌外 ZhangwaiHub");
                    if (existing == IntPtr.Zero) existing = Native.FindWindowW(null, "外设电量助手");
                    if (existing != IntPtr.Zero)
                    {
                        Native.ShowWindow(existing, 9);
                        Native.SetForegroundWindow(existing);
                    }
                    return;
                }
                try { Native.SetProcessDPIAware(); } catch { }
                // 启动时若上次已下载好新版本且自动更新开启：直接拉起替换脚本并退出，让更新后的新版本启动
                bool demoArgs = false;
                if (args != null)
                    for (int i = 0; i < args.Length; i++)
                        if (args[i] != null && args[i].StartsWith("--demo", StringComparison.OrdinalIgnoreCase)) { demoArgs = true; break; }
                if (!demoArgs && AppUpdater.TryApplyPendingOnStartup(args)) return;
                // v18.54：在构造 AppState / 主界面 / 托盘之前，先用独立线程让任务栏透明引擎从磁盘配置直接生效，
                // 启动速度和任务栏切换观感对齐 TranslucentTB（演示模式不触碰真实任务栏）。
                if (!demoArgs) { try { TaskbarEngine.KickStartup(); } catch { } }
                try { Application.SetCompatibleTextRenderingDefault(false); } catch { }
                Application.EnableVisualStyles();
                // v18.26：启动时若发现蓝牙适配器仍停留在上次接管的 WinUSB 状态（异常退出/关机遗留），自动还原原厂蓝牙驱动
                Thread repairThread = new Thread(delegate()
                {
                    try { AirPodsEngineManager.RepairStaleAdapterIfNeeded(); } catch { }
                });
                repairThread.IsBackground = true;
                repairThread.Name = "AirPodsStaleDriverRepair";
                repairThread.Start();
                // v18.26：关机/注销时尽快请求引擎还原蓝牙驱动，避免下次开机适配器卡在 WinUSB
                try
                {
                    Microsoft.Win32.SystemEvents.SessionEnding += delegate(object se, Microsoft.Win32.SessionEndingEventArgs see)
                    {
                        try { string endMsg; AirPodsEngineManager.StopEngine(5000, out endMsg); } catch { }
                    };
                }
                catch { }
                try
                {
                    Application.Run(new BatteryAppContext(args));
                }
                catch (Exception ex)
                {
                    try
                    {
                        File.WriteAllText(Path.Combine(Path.GetTempPath(), "peripheral_battery_crash.txt"), ex.ToString());
                    }
                    catch { }
                    MessageBox.Show("掌外 ZhangwaiHub 启动失败：\n" + ex.Message, "掌外 ZhangwaiHub", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    // v18.24：退出掌外时请求自研直连引擎干净退出并还原原厂蓝牙驱动（未运行则立即返回）。
                    try { string stopMsg; AirPodsEngineManager.StopEngine(8000, out stopMsg); } catch { }
                }
            }
        }

        /// <summary>诊断自检（--selftest）：验证音频适配目录、驱动信息包导出/导入、清理与联网检查，不影响真实设备配置。</summary>
        private static void RunSelfTest()
        {
            string logPath = Path.Combine(Path.GetTempPath(), "peripheral_battery_selftest.txt");
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            try
            {
                sb.AppendLine("== 掌外 ZhangwaiHub " + AppUpdateService.CurrentVersion + " 自检 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ==");
                DeviceProfile sony = DeviceProfileStore.Shared.GetOrCreateBasic("Sony WH-1000XM5", DeviceKind.Headset);
                sb.AppendLine("[audio] Sony WH-1000XM5 kind=Headset driver=" + (sony != null ? sony.DriverName : "null")
                    + " url=" + (sony != null ? sony.DriverUrl : "") + " facts=" + (sony != null ? sony.Facts.Count : 0)
                    + " adaptation=" + (sony != null && sony.Adaptation));
                DeviceProfile jbl = DeviceProfileStore.Shared.GetOrCreateBasic("JBL Flip 6", DeviceKind.Speaker);
                sb.AppendLine("[audio] JBL Flip 6 driver=" + (jbl != null ? jbl.DriverName : "null") + " status=" + (jbl != null ? jbl.DriverStatus : "")
                    + " facts=" + (jbl != null ? jbl.Facts.Count : 0));
                DeviceProfile unknown = DeviceProfileStore.Shared.GetOrCreateBasic("某品牌新音响 ABC-123", DeviceKind.Speaker);
                sb.AppendLine("[audio] unknown speaker facts=" + (unknown != null ? unknown.Facts.Count : 0) + " driverSearch=" + (unknown != null ? unknown.DriverSearchUrl : ""));

                // JBL：安装包协议指令、响应解析、型号目录与 Windows BLE GATT 能力判定
                byte[] jreq = JblProtocol.BuildBatteryRequest();
                int jp1 = -1, jp2 = -1, jp3 = -1; bool jc1 = false, jc2 = false, jc3 = false;
                bool ok78 = JblProtocol.TryParseBatteryFrame(new byte[] { 0xAA, 0x12, 0x03, 0x00, 0x44, 0x4E }, true, out jp1, out jc1);
                bool okChg = JblProtocol.TryParseBatteryFrame(new byte[] { 0xAA, 0x12, 0x03, 0x00, 0x44, 0xCE }, true, out jp2, out jc2);
                bool okMix = JblProtocol.TryParseBatteryFrame(new byte[] { 0xAA, 0x12, 0x0B, 0x00, 0x42, 0x20, 0x4F, 0x4D, 0x12, 0x34, 0x56, 0x78, 0x44, 0x5A }, true, out jp3, out jc3);
                sb.AppendLine("[jbl] req=" + BitConverter.ToString(jreq) + " p78=" + (ok78 ? jp1 + (jc1 ? "chg" : "") : "fail")
                    + " pChg=" + (okChg ? jp2 + (jc2 ? "chg" : "") : "fail") + " pMix=" + (okMix ? jp3.ToString() : "fail"));
                JblSpeakerModel mFlip6 = JblCatalog.MatchSpeaker("JBL Flip 6");
                JblSpeakerModel mFlip7 = JblCatalog.MatchSpeaker("JBL Flip 7");
                JblSpeakerModel mPulse6 = JblCatalog.MatchSpeaker("JBL Pulse 6");
                JblSpeakerModel mDuo = JblCatalog.MatchSpeaker("JBL Go 4 DUO");
                JblSpeakerModel mTune = JblCatalog.MatchSpeaker("JBL Tune 770NC");
                sb.AppendLine("[jbl] catalog=" + JblCatalog.All.Count
                    + " flip6=" + (mFlip6 != null ? mFlip6.Pid + "/" + mFlip6.Link + "/bleBat=" + mFlip6.BleBatterySupported + "/sumiProto=" + mFlip6.SumiProtocolSupported + "/sumiBat=" + mFlip6.SumiBleSupported + "/sumiClassic=" + mFlip6.SumiClassicGattOnly : "null")
                    + " flip7=" + (mFlip7 != null ? mFlip7.Link + "/bleBat=" + mFlip7.BleBatterySupported + "/sumiBat=" + mFlip7.SumiBleSupported : "null")
                    + " pulse6=" + (mPulse6 != null ? mPulse6.Link + "/bleBat=" + mPulse6.BleBatterySupported + "/sumiBat=" + mPulse6.SumiBleSupported : "null")
                    + " duo=" + (mDuo != null ? mDuo.Name : "null")
                    + " tune=" + (mTune != null ? mTune.Name : "null"));

                // Sumi JBL BLE 协议自检（端口自 Rateur/sumi src-tauri/src/power/jbl.rs 的测试向量）
                int sp1 = -1, sp2 = -1, sp3 = -1, sp4 = -1;
                bool sc1 = false, sc2 = false, sc3 = false, sc4 = false;
                bool sok1 = JblProtocol.TryParseDeviceInfoBattery(new byte[] { 0xAA, 0x12, 0x03, 0x00, 0x44, 0x64 }, out sp1, out sc1);
                bool sok2 = JblProtocol.TryParseDeviceInfoBattery(new byte[] { 0xAA, 0x12, 0x03, 0x00, 0x44, 0x94 }, out sp2, out sc2);
                byte[] sumiSplit = new byte[]
                {
                    0x01, 0xAA, 0x12, 0x0B, 0x00, 0xC1, 0x08, (byte)'J', (byte)'B', (byte)'L', (byte)' ', (byte)'G', (byte)'o', (byte)' ', (byte)'4',
                    0xAA, 0x99, 0x00, 0x02, 0x44, 0x10,
                    0xAA, 0x12, 0x03, 0x00, 0x43, 0x03,
                    0xAA, 0x12, 0x03, 0x00, 0x44, 0x1E
                };
                bool sok3 = JblProtocol.TryParseDeviceInfoBattery(sumiSplit, out sp3, out sc3);
                bool sok4 = JblProtocol.TryParseDeviceInfoBattery(new byte[] { 0xAA, 0x12, 0x03, 0x00, 0x44, 0xFF }, out sp4, out sc4);
                bool pidFlip6 = JblProtocol.IsSumiKnownAdvertisement(new byte[] { 0x4F, 0x20 });
                bool pidGo4 = JblProtocol.IsSumiKnownAdvertisement(new byte[] { 0xE4, 0x20 });
                bool pidGo5Not = !JblProtocol.IsSumiKnownAdvertisement(new byte[] { 0x68, 0x21 });
                bool sameAddr = JblProtocol.SameClassicAndLeAddress(0xAA758085B3ACUL, 0x3C758085B3ACUL)
                    && !JblProtocol.SameClassicAndLeAddress(0xAA758085B3ACUL, 0x3C758085B3ADUL);
                sb.AppendLine("[jbl-sumi] available=" + JblSumiBleReader.Available
                    + " req=" + BitConverter.ToString(JblProtocol.BuildDeviceInfoRequest())
                    + " p100=" + (sok1 ? sp1 + (sc1 ? "chg" : "") : "fail")
                    + " p20chg=" + (sok2 ? sp2 + (sc2 ? "chg" : "") : "fail")
                    + " split30=" + (sok3 ? sp3 + (sc3 ? "chg" : "") : "fail")
                    + " badOver100=" + (!sok4)
                    + " pids=" + pidFlip6 + "/" + pidGo4 + "/" + pidGo5Not
                    + " addr=" + sameAddr);
                DeviceProfile charge5 = DeviceProfileStore.Shared.GetOrCreateBasic("JBL Charge 5", DeviceKind.Speaker);
                sb.AppendLine("[jbl] Charge5 summary=" + (charge5 != null ? charge5.Summary : "null") + " facts=" + (charge5 != null ? charge5.Facts.Count : 0)
                    + " ble=" + (charge5 != null && charge5.Summary != null && charge5.Summary.Contains("BLE 广播")));
                int coPct = -1, coRaw = -1; string coRange = "";
                bool co1 = JblProtocol.TryParseCoarseAdvBattery("204F", new byte[] { 0x4F, 0x20, 0x01, 0x30, 0xC0, 0xD5, 0xB4, 0xF6 }, out coPct, out coRange, out coRaw);
                int coPct2 = -1, coRaw2 = -1; string coRange2 = "";
                bool co2 = JblProtocol.TryParseCoarseAdvBattery("204F", new byte[] { 0x4F, 0x20, 0x01, 0xB0, 0x9C, 0xF9, 0xB4, 0xF6 }, out coPct2, out coRange2, out coRaw2);
                int coPctX = -1, coRawX = -1; string coRangeX = "";
                bool co3 = !JblProtocol.TryParseCoarseAdvBattery("1F31", new byte[] { 0x4F, 0x20, 0x01, 0x30, 0xC0, 0xD5, 0xB4, 0xF6 }, out coPctX, out coRangeX, out coRawX)
                    && !JblProtocol.TryParseCoarseAdvBattery("204F", new byte[] { 0x4F, 0x20 }, out coPctX, out coRangeX, out coRawX);
                sb.AppendLine("[jbl-coarse] 0x30=" + co1 + "/" + coPct + "/" + coRange + "/" + coRaw
                    + " 0xB0=" + co2 + "/" + coPct2 + "/" + coRange2 + "/" + coRaw2
                    + " invalid=" + co3
                    + " flip6read=" + (mFlip6 != null && mFlip6.CoarseAdvSupported && mFlip6.BatteryReadSupported));
                JblBleBatteryResult jres = JblBleGattReader.Query(0x90F26055D605UL, 800);
                sb.AppendLine("[jbl] Flip6 BLE query ok=" + jres.Ok + " err=" + (jres.Error ?? ""));
                JblBleBatteryResult jco = JblSumiBleReader.QueryCoarseAdvertisement(0x90F26055D605UL, "204F", 2200);
                sb.AppendLine("[jbl-coarse] Flip6 adv ok=" + jco.Ok + " pct=" + jco.Percent + " range=" + jco.RangeText + " raw=" + jco.RawLevel + " err=" + (jco.Error ?? ""));

                // v18.7：Flip 6 常驻被动广播监听 / Windows 核心音频音量端点 / 经典 GATT 节点快速检测
                JblAdvBatteryWatcher.Start();
                JblBleBatteryResult advW = null;
                for (int wi = 0; wi < 50; wi++)
                {
                    if (JblAdvBatteryWatcher.TryGetLatest(0x90F26055D605UL, 5000, out advW) && advW != null && advW.Ok) break;
                    Thread.Sleep(50);
                }
                sb.AppendLine("[jbl-adv] available=" + JblAdvBatteryWatcher.Available
                    + " ok=" + (advW != null && advW.Ok)
                    + " pct=" + (advW != null ? advW.Percent : -1)
                    + " range=" + (advW != null ? advW.RangeText : "")
                    + " raw=" + (advW != null ? advW.RawLevel : -1));
                JblAdvBatteryWatcher.Stop();
                string aerr;
                AudioEndpointSession asess = AudioEndpointSession.Open("JBL Flip 6", out aerr);
                string avol = asess == null ? ("err=" + aerr) : "opened";
                if (asess != null)
                {
                    AudioEndpointState ast = asess.Read();
                    avol = ast.Ok ? ("vol=" + ast.VolumePercent + "% muted=" + ast.Muted + " ep=" + ast.EndpointName) : ("err=" + ast.Error);
                    asess.Dispose();
                }
                sb.AppendLine("[jbl-audio] " + avol);
                string jblPluginDir = PluginManager.GetPluginDir(PluginManager.JblPortablePluginId);
                bool jblPluginInstalled = File.Exists(Path.Combine(jblPluginDir, "plugin.json")) && File.Exists(Path.Combine(jblPluginDir, "JblPlugin.dll"));
                bool jblLegacyPending = !jblPluginInstalled && Directory.Exists(PluginManager.GetPluginDir(PluginManager.LegacyJblPluginId));
                sb.AppendLine("[jbl-plugin] installed=" + jblPluginInstalled + " legacyPendingMigration=" + jblLegacyPending + " dir=" + jblPluginDir);

                // JBL Flip 6 官方 SimpleEQ 音效协议（v18.3，命令 108/109/110）
                byte[] eqReq = JblEqProtocol.BuildRequestFrame();
                byte[] eqCustom = JblEqProtocol.BuildCustomFrame(65, 50, 55);
                byte[] eqDefault = JblEqProtocol.BuildDefaultFrame();
                byte[] eqResp = new byte[]
                {
                    0xAA, 0x6D, 0x12,
                    0x02, 0xC1,
                    0xC1, 0x03, 0x01, 0x41, 0x02, 0x32, 0x03, 0x37,
                    0x01, 0x03, 0x01, 0x32, 0x02, 0x32, 0x03, 0x32
                };
                JblEqState eqSt;
                bool eqParse = JblEqProtocol.TryParseResponse(eqResp, out eqSt);
                byte[] eqPart = new byte[9];
                Array.Copy(eqResp, 0, eqPart, 0, eqPart.Length);
                JblEqState eqNone;
                bool eqSplitBefore = JblEqProtocol.TryParseResponse(eqPart, out eqNone);
                bool eqSplitAfter = JblEqProtocol.TryParseResponse(eqResp, out eqSt);
                bool eqAck = JblEqProtocol.TryParseAck(new byte[] { 0xAA, 0x00, 0x02, 0x6E, 0x00 })
                    && !JblEqProtocol.TryParseAck(new byte[] { 0xAA, 0x00, 0x02, 0x6E, 0x01 });
                sb.AppendLine("[jbl-eq] req=" + BitConverter.ToString(eqReq) + " custom=" + BitConverter.ToString(eqCustom)
                    + " default=" + BitConverter.ToString(eqDefault)
                    + " resp=" + (eqParse ? eqSt.Bass + "/" + eqSt.Mid + "/" + eqSt.Treble + "/cat" + eqSt.ActiveCategory + "/custom" + eqSt.IsCustom : "fail")
                    + " split=" + (!eqSplitBefore && eqSplitAfter) + " ack=" + eqAck
                    + " flip6Eq=" + (mFlip6 != null && mFlip6.EqBalanceSupported));
                // v18.66：真实 GATT 读取与设置页已迁入 plugins\jbl-portable 品牌插件，自检只验证协议与插件安装状态
                sb.AppendLine("[jbl-eq] live check skipped in base selftest (moved to jbl-portable plugin)");

                // v18.43：音乐模式（JBL Headphones 5.38.2 官方预设折算）数据完整性 / 唯一性 / 回读匹配自检
                bool presetCountOk = JblEqPresets.Official.Length == 12 && JblEqPresets.Official[0].IsDefault;
                HashSet<string> presetKeys = new HashSet<string>();
                HashSet<string> presetLevels = new HashSet<string>();
                bool presetUnique = true, presetRoundtrip = true, presetClampOk = true;
                for (int pi = 0; pi < JblEqPresets.Official.Length; pi++)
                {
                    JblEqPreset pp = JblEqPresets.Official[pi];
                    if (!presetKeys.Add(pp.Key)) presetUnique = false;
                    string lv = pp.Bass + "/" + pp.Mid + "/" + pp.Treble;
                    if (!presetLevels.Add(lv)) presetUnique = false;
                    if (pp.Bass < -2 || pp.Bass > 2 || pp.Mid < -2 || pp.Mid > 2 || pp.Treble < -2 || pp.Treble > 2) presetClampOk = false;
                    JblEqState ps = new JblEqState();
                    ps.Bass = pp.Bass; ps.Mid = pp.Mid; ps.Treble = pp.Treble;
                    ps.ActiveCategory = pp.IsDefault ? 1 : -63;
                    JblEqPreset pm = JblEqPresets.MatchOfficial(ps);
                    if (pm == null || pm.Key != pp.Key) presetRoundtrip = false;
                    if (JblEqPresets.Find(pp.Key) != pp) presetRoundtrip = false;
                }
                bool presetsOk = presetCountOk && presetUnique && presetRoundtrip && presetClampOk;
                sb.AppendLine("[jbl-presets] count=" + JblEqPresets.Official.Length + " countOk=" + presetCountOk
                    + " unique=" + presetUnique + " roundtrip=" + presetRoundtrip + " clamp=" + presetClampOk
                    + " sample=" + JblEqPresets.Official[2].Name + "(" + JblEqPresets.Official[2].Curve + ")=" + JblEqPresets.Official[2].LevelsText
                    + " ok=" + presetsOk);

                // v18.18：掌外 Link v1（ZW-Link/JBL v1）自研连接协议：CRC16、握手、帧编解码、粘包/半包、序号重试、心跳
                byte[] crcVec = System.Text.Encoding.ASCII.GetBytes("123456789");
                ushort crc = JblLinkProtocol.Crc16(crcVec, 0, crcVec.Length);
                byte[] helloWire = JblLinkProtocol.BuildHello(7, JblLinkProtocol.SupportedCapabilities, 0x11223344u);
                JblLinkProtocol.Frame hf = null, rf = null, sf = null, bf = null, f1 = null, f2 = null, hf2 = null, lf2 = null;
                int hconsumed = 0, rconsumed = 0, sconsumed = 0, bconsumed = 0, c1 = 0, c2 = 0, hc2 = 0, lc2 = 0;
                bool helloDecode = helloWire != null && JblLinkProtocol.TryDecode(helloWire, out hf, out hconsumed) && hconsumed == helloWire.Length && hf.Type == JblLinkProtocol.TypeHello;
                ushort hcaps = 0; uint hnonce = 0;
                bool helloParse = helloDecode && JblLinkProtocol.ParseHello(hf, out hcaps, out hnonce)
                    && hcaps == JblLinkProtocol.SupportedCapabilities && hnonce == 0x11223344u;
                byte[] reqWire = JblLinkProtocol.BuildRequest(9, 7, JblLinkProtocol.FlagNone, JblLinkProtocol.OpSetParty, new byte[] { 0xAA, 0x6A, 0x01, 0x01 });
                byte rqOp = 0; byte[] rqArgs = null;
                bool reqOk = reqWire != null && JblLinkProtocol.TryDecode(reqWire, out rf, out rconsumed) && rconsumed == reqWire.Length
                    && JblLinkProtocol.ParseRequest(rf, out rqOp, out rqArgs) && rqOp == JblLinkProtocol.OpSetParty
                    && rqArgs != null && rqArgs.Length == 4 && rqArgs[0] == 0xAA && rqArgs[1] == 0x6A;
                byte[] respWire = JblLinkProtocol.BuildResponse(9, 7, JblLinkProtocol.OpSetParty, JblLinkProtocol.StatusOk, new byte[] { 0xAA, 0x6B, 0x01, 0x01 });
                byte srOp = 0, srSt = 0; byte[] srData = null;
                bool respOk = respWire != null && JblLinkProtocol.TryDecode(respWire, out sf, out sconsumed) && sconsumed == respWire.Length
                    && JblLinkProtocol.ParseResponse(sf, out srOp, out srSt, out srData) && srOp == JblLinkProtocol.OpSetParty
                    && srSt == JblLinkProtocol.StatusOk && srData != null && srData.Length == 4 && srData[1] == 0x6B;
                byte[] badWire = (byte[])respWire.Clone();
                badWire[badWire.Length - 1] ^= 0xFF;
                bool crcReject = !JblLinkProtocol.TryDecode(badWire, out bf, out bconsumed);
                byte[] sticky = new byte[3 + reqWire.Length + respWire.Length];
                sticky[0] = 0x00; sticky[1] = 0x11; sticky[2] = 0x22;
                Array.Copy(reqWire, 0, sticky, 3, reqWire.Length);
                Array.Copy(respWire, 0, sticky, 3 + reqWire.Length, respWire.Length);
                bool stickyOk = JblLinkProtocol.TryDecode(sticky, out f1, out c1) && c1 == 3 + reqWire.Length && f1.Type == JblLinkProtocol.TypeRequest;
                byte[] rest = new byte[sticky.Length - c1];
                Array.Copy(sticky, c1, rest, 0, rest.Length);
                stickyOk = stickyOk && JblLinkProtocol.TryDecode(rest, out f2, out c2) && c2 == respWire.Length && f2.Type == JblLinkProtocol.TypeResponse;
                byte[] half = new byte[reqWire.Length - 2];
                Array.Copy(reqWire, 0, half, 0, half.Length);
                bool halfWait = !JblLinkProtocol.TryDecode(half, out hf2, out hc2) && hc2 == 0;
                JblLinkSession linkT = new JblLinkSession();
                string linkErr = "";
                bool hsOk = linkT.Handshake(out linkErr);
                byte lseq1 = 0; string lberr = "";
                byte[] lw1 = linkT.BeginRequest(JblLinkProtocol.OpSetEq, new byte[] { 0xAA, 0x6E, 0x02, 0x01, 0x00 }, out lseq1, out lberr);
                bool inflightGuard = lw1 != null && linkT.BeginRequest(JblLinkProtocol.OpReadEq, new byte[] { 0xAA, 0x6C, 0x01, 0x00 }, out lseq1, out lberr) == null;
                linkT.MarkRetry();
                bool cmpSet = linkT.CompleteRequest(JblLinkProtocol.StatusOk, new byte[] { 0xAA, 0x00, 0x02, 0x6E, 0x00 }, out lberr);
                byte lseq2 = 0;
                byte[] lw2 = linkT.BeginRequest(JblLinkProtocol.OpReadEq, new byte[] { 0xAA, 0x6C, 0x01, 0x00 }, out lseq2, out lberr);
                bool retryFlag = lw2 != null && JblLinkProtocol.TryDecode(lw2, out lf2, out lc2) && (lf2.Flags & JblLinkProtocol.FlagRetry) != 0 && lseq2 != lseq1;
                bool cmpTimeout = linkT.CompleteRequest(JblLinkProtocol.StatusTimeout, new byte[] { 0xAA, 0x6D, 0x01 }, out lberr);
                byte hseq = 0; uint hbNonce = 0; string hberr = "";
                byte[] hbWire = linkT.BeginHeartbeat(out hseq, out hbNonce, out hberr);
                bool hbOk = hbWire != null && linkT.CompleteHeartbeat(hseq, hbNonce, 2, out hberr);
                string linkSummary = linkT.Summary;
                bool linkSummaryOk = linkT.Ready && linkT.SessionId.Length == 9 && linkT.OpCount == 2 && linkT.Retries == 1
                    && linkT.Heartbeats == 1 && hbOk && linkSummary.IndexOf("重试 1") >= 0 && linkSummary.IndexOf("心跳 1") >= 0;
                linkT.Close();
                bool linkProtocolOk = crc == 0x29B1 && helloDecode && helloParse && reqOk && respOk && crcReject && stickyOk
                    && halfWait && hsOk && inflightGuard && cmpSet && retryFlag && cmpTimeout && hbOk && linkSummaryOk && !linkT.Ready;
                sb.AppendLine("[jbl-link] crc=" + crc.ToString("X4") + " hello=" + (helloDecode && helloParse) + " req=" + reqOk + " resp=" + respOk
                    + " crcReject=" + crcReject + " sticky=" + stickyOk + " half=" + halfWait
                    + " handshake=" + hsOk + " guard=" + inflightGuard + " retry=" + (cmpSet && retryFlag && cmpTimeout)
                    + " heartbeat=" + hbOk + " summary=" + linkSummaryOk + " all=" + linkProtocolOk
                    + (string.IsNullOrEmpty(linkErr) ? "" : (" err=" + linkErr)) + (string.IsNullOrEmpty(lberr) ? "" : (" lerr=" + lberr))
                    + (string.IsNullOrEmpty(hberr) ? "" : (" herr=" + hberr)));
                sb.AppendLine("[jbl-link] info session=#" + (linkSummaryOk ? "ok" : "-") + " sample=\"" + linkSummary + "\"");

                // v18.9：官方 JBL Portable 界面档位（-2…+2 有符号 byte）+ Feedback Tone 协议
                byte[] lvFrame = JblEqProtocol.BuildCustomLevelFrame(-2, 0, 2);
                byte[] lvResp = new byte[]
                {
                    0xAA, 0x6D, 0x12,
                    0x02, 0xC1,
                    0x01, 0x03, 0x01, 0x00, 0x02, 0x00, 0x03, 0x00,
                    0xC1, 0x03, 0x01, 0xFE, 0x02, 0x00, 0x03, 0x02
                };
                JblEqState lvSt;
                bool lvParse = JblEqProtocol.TryParseResponse(lvResp, out lvSt)
                    && lvSt.Bass == -2 && lvSt.Mid == 0 && lvSt.Treble == 2 && lvSt.IsCustom;
                bool lvFrameOk = BitConverter.ToString(lvFrame) == "AA-6E-08-C1-03-01-FE-02-00-03-02";
                int fbVal = -1;
                bool fbParse = JblEqProtocol.TryParseFeedbackTone(new byte[] { 0xAA, 0x66, 0x01, 0x01 }, out fbVal) && fbVal == 1;
                bool fbAck = JblEqProtocol.TryParseAckFor(new byte[] { 0xAA, 0x00, 0x02, 0x67, 0x00 }, JblEqProtocol.CmdSetFeedbackTone)
                    && !JblEqProtocol.TryParseAckFor(new byte[] { 0xAA, 0x00, 0x02, 0x67, 0x01 }, JblEqProtocol.CmdSetFeedbackTone);
                bool fbFrames = BitConverter.ToString(JblEqProtocol.BuildFeedbackToneRequestFrame()) == "AA-65-00"
                    && BitConverter.ToString(JblEqProtocol.BuildFeedbackToneSetFrame(true)) == "AA-67-01-01"
                    && BitConverter.ToString(JblEqProtocol.BuildFeedbackToneSetFrame(false)) == "AA-67-01-00";
                sb.AppendLine("[jbl-eq-official] scale=" + JblEqProtocol.MinLevel + ".." + JblEqProtocol.MaxLevel
                    + " levelFrame=" + lvFrameOk + " signedParse=" + lvParse
                    + " feedbackFrames=" + fbFrames + " feedbackParse=" + fbParse + " feedbackAck=" + fbAck);

                // v18.11：PartyBoost 官方协议（RoleCheck 23 → 22；SetLinkMode 106 → 107）
                bool pbFrames = BitConverter.ToString(JblEqProtocol.BuildRoleCheckFrame()) == "AA-17-00"
                    && BitConverter.ToString(JblEqProtocol.BuildLinkModeFrame(true)) == "AA-6A-01-01"
                    && BitConverter.ToString(JblEqProtocol.BuildLinkModeFrame(false)) == "AA-6A-01-00";
                int pbRoleNormal = -99, pbRoleSlave = -99, pbRoleStandby = -99, pbRoleStatus = -99;
                bool pbParse = JblEqProtocol.TryParseRole(new byte[] { 0xAA, 0x16, 0x01, 0x00 }, out pbRoleNormal) && pbRoleNormal == 0
                    && JblEqProtocol.TryParseRole(new byte[] { 0xAA, 0x16, 0x01, 0x02 }, out pbRoleSlave) && pbRoleSlave == 2
                    && JblEqProtocol.TryParseRole(new byte[] { 0xAA, 0x16, 0x01, 0x03 }, out pbRoleStandby) && pbRoleStandby == 3
                    && JblEqProtocol.TryParseLinkModeStatus(new byte[] { 0xAA, 0x6B, 0x01, 0x01 }, out pbRoleStatus) && pbRoleStatus == 1;
                bool pbRules = JblEqProtocol.IsPartyBoostOn(1) && JblEqProtocol.IsPartyBoostOn(3)
                    && !JblEqProtocol.IsPartyBoostOn(0) && JblEqProtocol.MatchesPartyTarget(false, 0)
                    && !JblEqProtocol.MatchesPartyTarget(true, 0) && JblEqProtocol.IsPartyRoleToggleable(2);
                sb.AppendLine("[jbl-partyboost] frames=" + pbFrames + " parse=" + pbParse + " rules=" + pbRules);
                sb.AppendLine("[jbl-partyboost] sampleRole=2 (" + JblEqProtocol.RoleName(2) + ") summary=" + JblEqProtocol.RoleSummary(2));

                // Apple Proximity Pairing 广播解析 / 名称清理 / 同型号合并（v18.3）
                byte[] appleAdv = new byte[]
                {
                    0x07, 0x19, 0x01, 0x24, 0x20, 0x55, 0xAA, 0xBA, 0x32, 0x00, 0x04, 0x1A, 0xF5, 0xC3, 0xA0,
                    0x08, 0x09, 0x6D, 0x84, 0xED, 0xC8, 0x05, 0xAA, 0x38, 0xB6, 0xCC, 0xB1
                };
                AppleBleDevice ad;
                bool appleParse = AppleBleProtocol.TryParse(appleAdv, out ad);
                if (ad != null) { ad.Address = 0xAAAA00000001UL; ad.Rssi = -55; ad.AvgRssi = -55; }
                byte[] appleNeighborAdv = new byte[]
                {
                    0x07, 0x19, 0x01, 0x24, 0x20, 0x73, 0xAA, 0x94, 0x31, 0x00, 0x05, 0xCF, 0x7A, 0xC8, 0xB6,
                    0x27, 0x68, 0x0B, 0x30, 0x3B, 0x44, 0x9E, 0x9D, 0xFB, 0xE4, 0xE2, 0x7B
                };
                byte[] applePro1Adv = new byte[]
                {
                    0x07, 0x19, 0x01, 0x0E, 0x20, 0x02, 0xF9, 0x8F, 0x01, 0x00, 0x05, 0x50, 0x22, 0x0E, 0x32,
                    0xAA, 0x9D, 0x5A, 0x29, 0x7B, 0xA1, 0x84, 0x8D, 0x43, 0xC2, 0x4B, 0x8F
                };
                string cleanA = AppleBleProtocol.CleanName("Apple AirPods Pro - Find My");
                string cleanB = AppleBleProtocol.CleanName("AirPods Pro 2 USB-C（附近广播）");
                bool sameAB = AppleBleProtocol.SameModelName("Apple AirPods Pro - Find My", "AirPods Pro 2 USB-C（附近广播）");
                bool diffAB = !AppleBleProtocol.SameModelName("AirPods 3", "AirPods Pro 2");
                bool diffProGen = !AppleBleProtocol.SameModelName("Apple AirPods Pro 2 (USB-C)", "Apple AirPods Pro 3");
                bool lockGen = !AppleBleProtocol.MatchesCardModel("Apple AirPods Pro 2 (USB-C)", "Apple AirPods Pro")
                    && AppleBleProtocol.MatchesCardModel("Apple AirPods Pro", "Apple AirPods Pro 2 (USB-C)");
                DeviceProfile mk;
                bool applePeriph = AppleCatalog.TryBuildPeripheralProfile("Magic Keyboard", "键盘", out mk);
                sb.AppendLine("[apple-ble] parse=" + appleParse + " model=" + (ad != null ? ad.ModelName + "/0x" + ad.ModelCode.ToString("X4") : "-")
                    + " parts=" + (ad != null ? ad.Left + "/" + ad.Right + "/" + ad.Case + "/inCase=" + ad.InCase + "/chg=" + ad.AnyCharging : "-")
                    + " cleanA=" + cleanA + " cleanB=" + cleanB + " same=" + sameAB + "/diff=" + diffAB + "/proGen=" + diffProGen + "/lockGen=" + lockGen
                    + " detail=" + (ad != null ? ad.Detail : ""));
                AppleBleDevice fed;
                AppleBleReader.ClearForTest();
                bool appleFeed = AppleBleReader.FeedForTest(appleAdv, out fed);
                AppleBleDevice appleCached = AppleBleReader.GetLatestForName("Apple AirPods Pro");
                AppleBleReader.ClearForTest();
                sb.AppendLine("[apple-ble] feed=" + appleFeed + " cacheByName=" + (appleCached != null ? appleCached.ModelName : "null")
                    + " periph=" + applePeriph + "/" + (mk != null ? mk.Model + "/" + mk.DriverName + "/facts" + mk.Facts.Count : "null"));

                // 同一时间附近有多副 AirPods：按地址分别跟踪，只展示信号最强/最近的自己的那一副，不能被远处 40% / AirPods Pro 90% 覆盖
                AppleBleDevice su, n1, n2, selPro2, selGeneric;
                string selEvt = "";
                Action<AppleBleDevice> onSel = delegate(AppleBleDevice d)
                {
                    selEvt = d.ModelName + "/" + d.Left + "/" + d.Right + "/" + d.Case + "/0x" + d.Address.ToString("X12") + "/rssi" + d.AvgRssi.ToString("0.0");
                };
                AppleBleReader.ClearForTest();
                AppleBleReader.Updated += onSel;
                AppleBleReader.FeedForTest(appleAdv, 0xAAAA00000001UL, -55, out su);
                AppleBleReader.FeedForTest(appleNeighborAdv, 0xAAAA00000002UL, -81, out n1);
                AppleBleReader.FeedForTest(applePro1Adv, 0xAAAA00000003UL, -91, out n2);
                AppleBleReader.Updated -= onSel;
                selPro2 = AppleBleReader.GetLatestForName("Apple AirPods Pro 2 (USB-C)");
                selGeneric = AppleBleReader.GetLatestForName("Apple AirPods Pro");
                sb.AppendLine("[apple-select] pro2=" + (selPro2 != null ? selPro2.Left + "/" + selPro2.Right + "/" + selPro2.Case + "/" + selPro2.ModelName + "/addr" + selPro2.Address.ToString("X12") : "null")
                    + " generic=" + (selGeneric != null ? selGeneric.Left + "/" + selGeneric.Right + "/" + selGeneric.Case + "/" + selGeneric.ModelName : "null")
                    + " event=" + selEvt + " neighborParsed=" + (n1 != null ? n1.Case.ToString() : "-") + "/" + (n2 != null ? n2.ModelCode.ToString("X4") : "-"));
                AppleBleReader.ClearForTest();

                // 同一副 AirPods 两条 Windows 蓝牙记录（音频 + Find My）合并为一张卡片，并合并 Apple 广播电量
                AppState appleState = new AppState();
                AppState.SilentLog = true;
                List<BtDeviceInfo> btl = new List<BtDeviceInfo>();
                BtDeviceInfo bi1 = new BtDeviceInfo(); bi1.Address = 0x111111111111UL; bi1.Name = "Apple AirPods Pro - Find My"; bi1.Connected = true;
                BtDeviceInfo bi2 = new BtDeviceInfo(); bi2.Address = 0x222222222222UL; bi2.Name = "AirPods Pro 2 USB-C（附近广播）"; bi2.Connected = false;
                btl.Add(bi1); btl.Add(bi2);
                appleState.HandleBluetoothPairedDevices(btl);
                if (ad != null) appleState.ApplyAppleBle(ad);
                List<DeviceState> asnap = appleState.Snapshot();
                int appleCards = 0; DeviceState ac = null;
                for (int i = 0; i < asnap.Count; i++)
                {
                    if (asnap[i].Kind != DeviceKind.Headset) continue;
                    if (!AppleBleProtocol.IsAppleAudioName(asnap[i].Name)) continue;
                    appleCards++;
                    ac = asnap[i];
                }
                // 模拟远处另一副 AirPods Pro 1（-91dBm、90%）与同型号邻居（-81dBm、盒 40%）发来广播，卡片不能被改写/多出一张
                AppleBleDevice w1, w2;
                AppleBleProtocol.TryParse(applePro1Adv, out w1);
                if (w1 != null) { w1.Address = 0xAAAA00000003UL; w1.Rssi = -91; w1.AvgRssi = -91; appleState.ApplyAppleBle(w1); }
                AppleBleProtocol.TryParse(appleNeighborAdv, out w2);
                if (w2 != null) { w2.Address = 0xAAAA00000002UL; w2.Rssi = -81; w2.AvgRssi = -81; appleState.ApplyAppleBle(w2); }
                List<DeviceState> asnapWeak = appleState.Snapshot();
                int appleCardsWeak = 0; DeviceState acWeak = null;
                for (int i = 0; i < asnapWeak.Count; i++)
                {
                    if (asnapWeak[i].Kind != DeviceKind.Headset) continue;
                    if (!AppleBleProtocol.IsAppleAudioName(asnapWeak[i].Name)) continue;
                    appleCardsWeak++;
                    acWeak = asnapWeak[i];
                }
                appleState.HandleBluetoothPairedDevices(btl);
                List<DeviceState> asnap2 = appleState.Snapshot();
                DeviceState ac2 = null;
                for (int i = 0; i < asnap2.Count; i++) if (asnap2[i].Key == (ac != null ? ac.Key : "")) ac2 = asnap2[i];
                sb.AppendLine("[apple-dedupe] cards=" + appleCards
                    + " kept=" + (ac != null ? ac.Key + "/" + ac.Name + "/pct=" + ac.Percent + "/parts=" + ac.LeftPercent + "/" + ac.RightPercent + "/" + ac.CasePercent + "/inCase=" + ac.HeadsetInCase + "/note=" + ac.Note : "null")
                    + " afterWeakCards=" + appleCardsWeak + "/" + (acWeak != null ? acWeak.Name + "/pct=" + acWeak.Percent + "/parts=" + acWeak.LeftPercent + "/" + acWeak.RightPercent + "/" + acWeak.CasePercent : "null")
                    + " afterReplay=" + (ac2 != null ? ac2.Name + "/" + ac2.Percent + "%" : "null"));

                // v18.27：改名 AirPods 按经典蓝牙注册表 Apple PID 识别；同系列 Pro 2 Lightning / USB-C 电量按 PID 分流不串卡
                ApplePairedInfo rpLightning = ApplePairedCatalog.Lookup("30821694F7A8");
                ApplePairedInfo rpUsbc = ApplePairedCatalog.Lookup("40B3FA64A4B0");
                AppState pidState = new AppState();
                List<BtDeviceInfo> pidList = new List<BtDeviceInfo>();
                BtDeviceInfo pL = new BtDeviceInfo(); pL.Address = 0x333333333333UL; pL.Name = "AirPods Pro 2 (Lightning)"; pL.Connected = true;
                BtDeviceInfo pU = new BtDeviceInfo(); pU.Address = 0x444444444444UL; pU.Name = "AirPods Pro 2 (USB-C)"; pU.Connected = true;
                pidList.Add(pL); pidList.Add(pU);
                pidState.HandleBluetoothPairedDevices(pidList);
                AppleBleDevice lAdv = new AppleBleDevice();
                lAdv.ModelCode = 0x1420; lAdv.ModelName = "AirPods Pro 2"; lAdv.Address = 0xBBBB00000001UL;
                lAdv.Rssi = -55; lAdv.AvgRssi = -55; lAdv.LastSeenUtc = DateTime.UtcNow;
                lAdv.Right = 100; lAdv.Case = 50; lAdv.RightCharging = true;
                pidState.ApplyAppleBle(lAdv);
                AppleBleDevice uAdv = new AppleBleDevice();
                uAdv.ModelCode = 0x2420; uAdv.ModelName = "AirPods Pro 2 (USB-C)"; uAdv.Address = 0xBBBB00000002UL;
                uAdv.Rssi = -55; uAdv.AvgRssi = -55; uAdv.LastSeenUtc = DateTime.UtcNow;
                uAdv.Left = 100; uAdv.Right = 100; uAdv.Case = 60;
                pidState.ApplyAppleBle(uAdv);
                List<DeviceState> psnap = pidState.Snapshot();
                DeviceState pLc = null, pUc = null;
                for (int i = 0; i < psnap.Count; i++)
                {
                    if (psnap[i].Name == "Apple AirPods Pro 2 (Lightning)") pLc = psnap[i];
                    if (psnap[i].Name == "Apple AirPods Pro 2 (USB-C)") pUc = psnap[i];
                }
                bool pidIcons = pLc != null && pUc != null && IconPainter.IsAppleDevice(pLc)
                    && IconPainter.ResolveAppleHeadphoneKind(pLc) == AppleHeadphoneKind.AirPodsPro;
                sb.AppendLine("[apple-pid] regLightning=" + (rpLightning != null ? "0x" + rpLightning.Pid.ToString("X4") + "/" + rpLightning.ModelName + "/aap=" + rpLightning.HasAapService + "/known=" + rpLightning.IsKnown : "absent")
                    + " regUsbc=" + (rpUsbc != null ? "0x" + rpUsbc.Pid.ToString("X4") + "/" + rpUsbc.ModelName + "/aap=" + rpUsbc.HasAapService + "/known=" + rpUsbc.IsKnown : "absent")
                    + " canon=" + AppleBleProtocol.CanonicalNameForPid(AirPodsModels.PidAirPodsPro2Lightning) + "/" + AppleBleProtocol.CanonicalNameForPid(AirPodsModels.PidAirPodsPro2UsbC)
                    + " lCard=" + (pLc != null ? pLc.Name + "/" + pLc.RightPercent + "/" + pLc.CasePercent + "/" + pLc.Note + "/icon=" + IconPainter.ResolveAppleHeadphoneKind(pLc) : "null")
                    + " uCard=" + (pUc != null ? pUc.Name + "/" + pUc.LeftPercent + "/" + pUc.RightPercent + "/" + pUc.CasePercent + "/" + pUc.Note : "null")
                    + " icons=" + pidIcons);
                // v18.28：跨品牌改名后的身份保持（华为/JBL 依赖地址记忆；索尼还可读硬件厂商 VID）
                int idPid;
                string idH1 = AppState.ResolveBluetoothIdentity("AA0000000011", "HUAWEI FreeBuds Pro 2", out idPid);
                string idH2 = AppState.ResolveBluetoothIdentity("AA0000000011", "我的耳机", out idPid);
                string idJ1 = AppState.ResolveBluetoothIdentity("AA0000000022", "JBL Flip 6", out idPid);
                string idJ2 = AppState.ResolveBluetoothIdentity("AA0000000022", "客厅音响", out idPid);
                string idS1 = AppState.ResolveBluetoothIdentity("AA0000000033", "WI-SP500", out idPid);
                string idS2 = AppState.ResolveBluetoothIdentity("AA0000000033", "Sony 运动耳机", out idPid);
                BluetoothHardwareVendor hvSony = BluetoothIdentityCatalog.LookupHardware("38184C8C81D2");
                string idS3 = AppState.ResolveBluetoothIdentity("38184C8C81D2", "我的耳机", out idPid);
                sb.AppendLine("[bt-identity] huawei=" + idH1 + " -> " + idH2 + " | jbl=" + idJ1 + " -> " + idJ2
                    + " | sonyMem=" + idS1 + " -> " + idS2
                    + " | sonyVid=" + (hvSony != null ? hvSony.Brand + "/0x" + hvSony.CompanyId.ToString("X4") : "absent") + " renamed=" + idS3);
                AppState.SilentLog = false;

                // 任务栏耳机显示切换（v18.3 / v18.39.1）：仅充电盒 / 左右耳 + 充电盒，均按用户所选模式生效，不再依赖“盒内”判定
                DeviceState hs = new DeviceState();
                hs.Kind = DeviceKind.Headset; hs.Connected = true; hs.Live = true; hs.HasPercent = true; hs.Percent = 90;
                hs.HasParts = true; hs.HeadsetInCase = true; hs.LeftPercent = 100; hs.RightPercent = 90; hs.CasePercent = 80;
                hs.LeftCharging = true; hs.RightCharging = false; hs.CaseCharging = false;
                int sm1, sm2, sm3, sm4; bool chg1, chg2, chg3, chg4, shw1, shw2, shw3, shw4;
                string stripCase = StripForm.ComposeStripText(hs, "case", out sm1, out chg1, out shw1);
                string stripAll = StripForm.ComposeStripText(hs, "all", out sm2, out chg2, out shw2);
                hs.HeadsetInCase = false; hs.LeftCharging = false; hs.Coarse = true; hs.Percent = 65; hs.Charging = false;
                string stripOut = StripForm.ComposeStripText(hs, "all", out sm3, out chg3, out shw3);
                DeviceState hsPlain = new DeviceState();
                hsPlain.Kind = DeviceKind.Headset; hsPlain.Connected = true; hsPlain.Live = true; hsPlain.HasPercent = true; hsPlain.Percent = 77;
                string stripPlain = StripForm.ComposeStripText(hsPlain, "all", out sm4, out chg4, out shw4);
                bool stripOk = stripCase == "盒80%" && sm1 == 80 && !chg1 && shw1
                    && stripAll == "左100% 右90% 盒80%" && sm2 == 80 && chg2 && shw2
                    && stripOut == "左100% 右90% 盒80%" && sm3 == 80 && !chg3 && shw3
                    && stripPlain == "77%" && sm4 == 77 && shw4;
                sb.AppendLine("[strip-headset] case=" + stripCase + "/min" + sm1 + "/chg" + chg1
                    + " all=" + stripAll + "/min" + sm2 + "/chg" + chg2
                    + " out=" + stripOut + "/min" + sm3 + "/shown" + shw3
                    + " plain=" + stripPlain + " ok=" + stripOk);

                // v18.38.1：主界面分项耳机主进度条（在盒内=充电盒电量；取出后=在用左右耳中较低的一只；盒电量缺失时留空）
                DeviceState hm = new DeviceState();
                hm.Kind = DeviceKind.Headset; hm.Connected = true; hm.Live = true; hm.HasParts = true;
                hm.HeadsetInCase = true; hm.LeftInCase = true; hm.RightInCase = true;
                hm.LeftPercent = 100; hm.RightPercent = 100; hm.CasePercent = 40; hm.CaseCharging = false;
                bool hmChg;
                int hmCase = MainForm.HeadsetMainPercent(hm, out hmChg);
                hm.HeadsetInCase = false; hm.LeftInCase = false; hm.RightInCase = false;
                hm.LeftPercent = 88; hm.RightPercent = 76; hm.CasePercent = 40;
                int hmOut = MainForm.HeadsetMainPercent(hm, out hmChg);
                hm.LeftInCase = true; hm.LeftPercent = 100; hm.RightPercent = 70; hm.CasePercent = 40;
                int hmOne = MainForm.HeadsetMainPercent(hm, out hmChg);
                hm.LeftInCase = false; hm.LeftPercent = 100; hm.RightPercent = -1; hm.CasePercent = -1;
                int hmNoBox = MainForm.HeadsetMainPercent(hm, out hmChg);
                hm.LeftInCase = true; hm.RightInCase = true; hm.LeftPercent = 100; hm.RightPercent = 100; hm.CasePercent = -1;
                int hmInCaseNoBox = MainForm.HeadsetMainPercent(hm, out hmChg);
                bool hmOk = hmCase == 40 && hmOut == 76 && hmOne == 70 && hmNoBox == 100 && hmInCaseNoBox < 0;
                sb.AppendLine("[headset-bar] inCase=" + hmCase + " out=" + hmOut + " oneInCase=" + hmOne
                    + " noBox=" + hmNoBox + " inCaseNoBox=" + hmInCaseNoBox + " ok=" + hmOk);

                // v18.38.3：FreeBuds 等真无线耳机写入统一分项字段，卡片与 AirPods 共用分项电量模式
                DeviceState fp = new DeviceState();
                fp.Kind = DeviceKind.Headset; fp.Connected = true; fp.Live = true; fp.HasPercent = true;
                BudsBattery fb = new BudsBattery();
                fb.Left = 100; fb.Right = 100; fb.Case = 67;
                AppState.ApplyBudsParts(fp, fb);
                bool fpOutOk = MainForm.IsPartsCard(fp) && fp.HasParts && fp.LeftPercent == 100 && fp.RightPercent == 100 && fp.CasePercent == 67
                    && !fp.HeadsetInCase && !fp.LeftInCase && !fp.RightInCase;
                int fpOutBar = MainForm.HeadsetMainPercent(fp, out hmChg);
                fb.LeftCharging = true; fb.RightCharging = true;
                AppState.ApplyBudsParts(fp, fb);
                bool fpCaseOk = fp.HeadsetInCase && fp.LeftInCase && fp.RightInCase && fp.LeftCharging && fp.RightCharging;
                int fpCaseBar = MainForm.HeadsetMainPercent(fp, out hmChg);
                DeviceState fpText = new DeviceState();
                fpText.Kind = DeviceKind.Headset; fpText.Connected = true;
                AppState.ParseEarPartsFromText("左耳 90% · 右耳 80% · 充电盒 55%", fpText);
                bool fpTextOk = MainForm.IsPartsCard(fpText) && fpText.HasParts && fpText.LeftPercent == 90 && fpText.RightPercent == 80 && fpText.CasePercent == 55;
                bool fpOk = fpOutOk && fpOutBar == 100 && fpCaseOk && fpCaseBar == 67 && fpTextOk;
                sb.AppendLine("[buds-parts] out=" + fpOutOk + "/bar" + fpOutBar + " bothCharging=" + fpCaseOk + "/bar" + fpCaseBar
                    + " bridgeText=" + fpTextOk + " ok=" + fpOk);

                // v18.38.4：华为 FreeBuds 双设备连接（2B2F/2B31 多帧枚举）与空间音频（2BB4 feature 0x18）协议自检
                byte[] dualReq = HuaweiBudsProtocol.BuildFrame(0x2b, 0x2f, new BudsTlv[] { BudsTlv.Empty(1) });
                BudsFrame dualReqF;
                bool dualReqOk = HuaweiBudsProtocol.TryParseFrame(dualReq, 0, dualReq.Length, out dualReqF)
                    && dualReqF.Cmd0 == 0x2b && dualReqF.Cmd1 == 0x2f && dualReqF.Find(1) != null;
                byte[] dualResp = HuaweiBudsProtocol.BuildFrame(0x2b, 0x31, new BudsTlv[]
                {
                    BudsTlv.Byte(2, 2), BudsTlv.Byte(3, 0), new BudsTlv(4, new byte[] { 0xD0, 0xF3, 0xF5, 0x84, 0x7B, 0x6E }),
                    BudsTlv.Byte(5, 9), BudsTlv.Byte(7, 1), BudsTlv.Byte(8, 1),
                    new BudsTlv(9, System.Text.Encoding.UTF8.GetBytes("Mate 70 Pro"))
                });
                BudsFrame dualRespF;
                HuaweiBudsState dualState = new HuaweiBudsState();
                bool dualParseOk = HuaweiBudsProtocol.TryParseFrame(dualResp, 0, dualResp.Length, out dualRespF)
                    && HuaweiBudsProtocol.DualDeviceCount(dualRespF) == 2 && HuaweiBudsProtocol.DualDeviceIndex(dualRespF) == 0
                    && HuaweiBudsProtocol.ApplyDualDevice(dualState, dualRespF) && dualState.DualDevices.Count == 1;
                HuaweiDualDevice dd = dualState.DualDevices.Count > 0 ? dualState.DualDevices[0] : null;
                bool dualOk = dualReqOk && dualParseOk && dd != null && dd.Mac == "D0F3F5847B6E" && dd.Name == "Mate 70 Pro"
                    && dd.Connected && dd.Playing && dd.Preferred && dd.AutoConnect && dd.MacColon == "D0:F3:F5:84:7B:6E";
                byte[] spResp = HuaweiBudsProtocol.BuildFrame(0x2b, 0xb4, new BudsTlv[]
                {
                    BudsTlv.Byte(1, 24), BudsTlv.Byte(2, 1), BudsTlv.Byte(3, 2)
                });
                BudsFrame spF;
                HuaweiBudsState spState = new HuaweiBudsState();
                bool spOk = HuaweiBudsProtocol.TryParseFrame(spResp, 0, spResp.Length, out spF)
                    && HuaweiBudsProtocol.ApplySpatial(spState, spF) && spState.SpatialSupported
                    && spState.SpatialMode == 1 && spState.SpatialEffect == 2;
                byte[] spOther = HuaweiBudsProtocol.BuildFrame(0x2b, 0xb4, new BudsTlv[]
                {
                    BudsTlv.Byte(1, 23), BudsTlv.Byte(2, 1), BudsTlv.Byte(3, 0)
                });
                BudsFrame spOtherF;
                HuaweiBudsState spOtherState = new HuaweiBudsState();
                bool spOtherOk = HuaweiBudsProtocol.TryParseFrame(spOther, 0, spOther.Length, out spOtherF)
                    && !HuaweiBudsProtocol.ApplySpatial(spOtherState, spOtherF) && !spOtherState.SpatialSupported;
                HuaweiBudsState spClone = spState.Clone();
                spState.SpatialMode = 0;
                bool spCloneOk = spClone.SpatialSupported && spClone.SpatialMode == 1 && spClone.SpatialEffect == 2;
                HuaweiBudsDemoSession demoBuds = new HuaweiBudsDemoSession();
                HuaweiBudsState demoState = demoBuds.ReadState();
                bool demoOk = demoState.DualEnabled == 1 && demoState.DualDevices.Count == 2 && demoState.SpatialSupported
                    && demoState.SpatialMode == 1 && demoState.SpatialEffect == 2;
                demoBuds.SetSpatialMode(2); demoBuds.SetSpatialEffect(3);
                demoBuds.SetDualConnect("B0C1D2E3F4A5", true);
                HuaweiBudsState demoStep = demoBuds.ReadState();
                bool demoActOk = demoStep.SpatialMode == 2 && demoStep.SpatialEffect == 3 && demoStep.DualDevices.Count == 2
                    && demoStep.DualDevices[1].Connected;
                demoBuds.SetDualPreferred("B0C1D2E3F4A5"); demoBuds.SetDualAutoConnect("A1B2C3D4E5F6", false);
                demoStep = demoBuds.ReadState();
                demoActOk = demoActOk && demoStep.DualDevices[1].Preferred && !demoStep.DualDevices[0].Preferred
                    && !demoStep.DualDevices[0].AutoConnect && demoStep.DualDevices[1].AutoConnect;
                demoBuds.UnpairDualDevice("B0C1D2E3F4A5"); demoBuds.SetDualEnabled(false);
                demoStep = demoBuds.ReadState();
                demoActOk = demoActOk && demoStep.DualEnabled == 0 && demoStep.DualDevices.Count == 1
                    && demoStep.DualDevices[0].Mac == "A1B2C3D4E5F6";
                bool hwExtOk = dualOk && spOk && spOtherOk && spCloneOk && demoOk && demoActOk;
                sb.AppendLine("[huawei-ext] dualReq=" + dualReqOk + " dualParse=" + dualParseOk + " dual=" + dualOk
                    + " spatial=" + spOk + " spatialFilter=" + spOtherOk + " clone=" + spCloneOk + " demo=" + demoOk
                    + " demoAct=" + demoActOk + " ok=" + hwExtOk);

                // v18.38.9：官方智慧音频同款能力（均衡器全量预设 + 扩展 EQ / 点按手势 / 游戏低延迟 / 语音提示语言）
                byte[] hwOfEqResp = HuaweiBudsProtocol.BuildFrame(0x2b, 0x4a, new BudsTlv[]
                {
                    BudsTlv.Byte(1, 1), BudsTlv.Byte(2, 5),
                    new BudsTlv(3, new byte[] { 2, 3, 5, 9 }), new BudsTlv(4, new byte[] { 5 })
                });
                BudsFrame hwOfEqF;
                HuaweiBudsState hwOfEqState = new HuaweiBudsState();
                bool eqParseOk = HuaweiBudsProtocol.TryParseFrame(hwOfEqResp, 0, hwOfEqResp.Length, out hwOfEqF)
                    && HuaweiBudsProtocol.ApplyEq(hwOfEqState, hwOfEqF) && hwOfEqState.EqPreset == 5 && hwOfEqState.EqAvailable.Count == 4
                    && hwOfEqState.EqAvailable.Contains(9);
                System.Collections.Generic.List<HuaweiEqPresetInfo> eqList = HuaweiEqCatalog.BuildList(hwOfEqState, "华为 FreeBuds Pro 2");
                HuaweiEqPresetInfo hwOfEq200 = HuaweiEqCatalog.Find(hwOfEqState, "华为 FreeBuds Pro 2", 200);
                HuaweiEqPresetInfo hwOfEq201 = HuaweiEqCatalog.Find(hwOfEqState, "华为 FreeBuds Pro 2", 201);
                bool eqCatalogOk = eqList.Count == 6 && hwOfEq200 != null && hwOfEq201 != null && hwOfEq200.Extended && hwOfEq201.Extended
                    && hwOfEq200.Title == "古典交响" && hwOfEq201.Title == "Hi-Fi 现场"
                    && BitConverter.ToString(hwOfEq200.Curve).Replace("-", "") == "0F0F0AFB0F190FFB322D"
                    && BitConverter.ToString(hwOfEq201.Curve).Replace("-", "") == "FB141E0A0000E7F60A00";
                byte[] tapResp = HuaweiBudsProtocol.BuildFrame(0x2b, 0x93, new BudsTlv[]
                {
                    BudsTlv.Byte(1, 1), BudsTlv.Byte(2, 2), BudsTlv.Byte(3, 4), BudsTlv.Byte(4, 4)
                });
                BudsFrame tapF;
                HuaweiBudsState tapState = new HuaweiBudsState();
                bool tapParseOk = HuaweiBudsProtocol.TryParseFrame(tapResp, 0, tapResp.Length, out tapF)
                    && HuaweiBudsProtocol.ApplyTap(tapState, tapF) && tapState.TapSupported && tapState.TapMusicDouble == 4
                    && HuaweiBudsProtocol.TapValue(tapState, 1, 2) == 4
                    && HuaweiBudsProtocol.IsValidTapAction(1, 2, 4) && !HuaweiBudsProtocol.IsValidTapAction(1, 2, 2);
                byte[] llResp = HuaweiBudsProtocol.BuildFrame(0x2b, 0x6c, new BudsTlv[] { BudsTlv.Byte(2, 1) });
                BudsFrame llF;
                HuaweiBudsState llState = new HuaweiBudsState();
                bool llParseOk = HuaweiBudsProtocol.TryParseFrame(llResp, 0, llResp.Length, out llF)
                    && HuaweiBudsProtocol.ApplyLowLatency(llState, llF) && llState.LowLatencySupported && llState.LowLatency;
                byte[] langResp = HuaweiBudsProtocol.BuildFrame(0x0c, 0x02, new BudsTlv[]
                {
                    new BudsTlv(3, System.Text.Encoding.UTF8.GetBytes("zh-CN,en-GB")), BudsTlv.Byte(4, 1)
                });
                BudsFrame langF;
                HuaweiBudsState langState = new HuaweiBudsState();
                bool langParseOk = HuaweiBudsProtocol.TryParseFrame(langResp, 0, langResp.Length, out langF)
                    && HuaweiBudsProtocol.ApplyVoiceLanguage(langState, langF) && langState.VoiceLangSupported
                    && langState.VoiceLangOptions.Count == 2 && langState.VoiceLangCurrent == "" && !HuaweiBudsProtocol.IsAckSuccess(langF);
                byte[] langAckResp = HuaweiBudsProtocol.BuildFrame(0x0c, 0x01, new BudsTlv[] { new BudsTlv(127, new byte[] { 0, 1, 0x86, 0xA0 }) });
                BudsFrame langAckF;
                bool langAckOk = HuaweiBudsProtocol.TryParseFrame(langAckResp, 0, langAckResp.Length, out langAckF)
                    && HuaweiBudsProtocol.IsAckSuccess(langAckF);
                langParseOk = langParseOk && langAckOk;
                HuaweiBudsDemoSession demoOff = new HuaweiBudsDemoSession();
                HuaweiBudsState offState = demoOff.ReadState();
                bool offDemoOk = offState.EqPreset == 5 && offState.EqAvailable.Count == 4 && offState.TapSupported
                    && offState.TapMusicDouble == 4 && offState.LowLatencySupported && offState.VoiceLangSupported
                    && offState.VoiceLangCurrent == "zh-CN";
                demoOff.SetEqPreset(200); demoOff.SetLowLatency(true); demoOff.SetTapGesture(1, 2, -1);
                demoOff.SetTapGesture(2, 2, 3);
                demoOff.SetVoiceLanguage("en-GB"); demoOff.SetAncMode(2); demoOff.SetAncLevel(1);
                HuaweiBudsState offStep = demoOff.ReadState();
                bool offDemoActOk = offStep.EqPreset == 200 && offStep.LowLatency && offStep.TapMusicDouble == -1
                    && offStep.TapMusicTriple == 3 && offStep.VoiceLangCurrent == "en-GB" && offStep.AncMode == 2 && offStep.AncCancelLevel == 1
                    && offStep.AncLabel() == "透传 · 人声增强";
                bool hwOfficialOk = eqParseOk && eqCatalogOk && tapParseOk && llParseOk && langParseOk && offDemoOk && offDemoActOk;
                sb.AppendLine("[huawei-official] eqParse=" + eqParseOk + " eqCatalog=" + eqCatalogOk + " tap=" + tapParseOk
                    + " lowLatency=" + llParseOk + " voiceLang=" + langParseOk + " demo=" + offDemoOk
                    + " demoAct=" + offDemoActOk + " ok=" + hwOfficialOk);

                // v18.39.0：查找耳机（官方 FindMyDevice 本地响铃协议 2B5D / 2B5E）
                byte[] findCapFrame = HuaweiBudsProtocol.BuildFrame(0x2b, 0x5e, new BudsTlv[] { BudsTlv.Byte(3, 1) });
                BudsFrame findCapF;
                HuaweiBudsState findCapState = new HuaweiBudsState();
                bool findCapOk = HuaweiBudsProtocol.TryParseFrame(findCapFrame, 0, findCapFrame.Length, out findCapF)
                    && HuaweiBudsProtocol.ApplyFindCapability(findCapState, findCapF) && findCapState.FindSupported;
                byte[] findLeftRingFrame = HuaweiBudsProtocol.BuildFrame(0x2b, 0x5e, new BudsTlv[] { new BudsTlv(2, new byte[] { 0, 0 }) });
                byte[] findRightIdleFrame = HuaweiBudsProtocol.BuildFrame(0x2b, 0x5e, new BudsTlv[] { new BudsTlv(2, new byte[] { 1, 1 }) });
                byte[] findRightRingFrame = HuaweiBudsProtocol.BuildFrame(0x2b, 0x5e, new BudsTlv[] { new BudsTlv(2, new byte[] { 1, 0 }) });
                BudsFrame findStateF;
                HuaweiBudsState findState = new HuaweiBudsState();
                bool findStateOk = HuaweiBudsProtocol.TryParseFrame(findLeftRingFrame, 0, findLeftRingFrame.Length, out findStateF)
                    && HuaweiBudsProtocol.ApplyFindState(findState, findStateF) && findState.FindLeftRinging && findState.FindSupported
                    && HuaweiBudsProtocol.TryParseFrame(findRightIdleFrame, 0, findRightIdleFrame.Length, out findStateF)
                    && HuaweiBudsProtocol.ApplyFindState(findState, findStateF) && !findState.FindRightRinging && findState.FindLeftRinging
                    && HuaweiBudsProtocol.TryParseFrame(findRightRingFrame, 0, findRightRingFrame.Length, out findStateF)
                    && HuaweiBudsProtocol.ApplyFindState(findState, findStateF) && findState.FindRightRinging && findState.FindLeftRinging;
                HuaweiBudsState findClone = findState.Clone();
                findState.FindLeftRinging = false;
                bool findCloneOk = findClone.FindLeftRinging && findClone.FindRightRinging && findClone.FindSupported;
                byte[] findAckFrame = HuaweiBudsProtocol.BuildFrame(0x2b, 0x5d, new BudsTlv[] { new BudsTlv(2, new byte[] { 0, 0 }) });
                byte[] findNoAckFrame = HuaweiBudsProtocol.BuildFrame(0x2b, 0x5d, new BudsTlv[] { new BudsTlv(2, new byte[] { 0, 1 }) });
                BudsFrame findAckF;
                bool findAckOk = HuaweiBudsProtocol.TryParseFrame(findAckFrame, 0, findAckFrame.Length, out findAckF)
                    && HuaweiBudsProtocol.ApplyFindAck(findAckF, 0) && !HuaweiBudsProtocol.ApplyFindAck(findAckF, 1)
                    && HuaweiBudsProtocol.TryParseFrame(findNoAckFrame, 0, findNoAckFrame.Length, out findAckF)
                    && !HuaweiBudsProtocol.ApplyFindAck(findAckF, 0);
                HuaweiBudsDemoSession demoFind = new HuaweiBudsDemoSession();
                HuaweiBudsState findDemo0 = demoFind.ReadState();
                bool findDemoOk = findDemo0.FindSupported && !findDemo0.FindLeftRinging && !findDemo0.FindRightRinging;
                demoFind.SetFindRinging(0, true);
                HuaweiBudsState findDemo1 = demoFind.ReadState();
                demoFind.SetFindRinging(1, true);
                HuaweiBudsState findDemo2 = demoFind.ReadState();
                demoFind.SetFindRinging(0, false);
                HuaweiBudsState findDemo3 = demoFind.ReadState();
                demoFind.StopFindRinging();
                HuaweiBudsState findDemo4 = demoFind.ReadState();
                findDemoOk = findDemoOk && findDemo1.FindLeftRinging && !findDemo1.FindRightRinging
                    && findDemo2.FindLeftRinging && findDemo2.FindRightRinging
                    && !findDemo3.FindLeftRinging && findDemo3.FindRightRinging
                    && !findDemo4.FindLeftRinging && !findDemo4.FindRightRinging;
                bool hwFindOk = findCapOk && findStateOk && findCloneOk && findAckOk && findDemoOk;
                sb.AppendLine("[huawei-find] cap=" + findCapOk + " state=" + findStateOk + " clone=" + findCloneOk
                    + " ack=" + findAckOk + " demo=" + findDemoOk + " ok=" + hwFindOk);

                // v18.12：历史电量（当前读不到时保留上次读数与时间）
                DeviceState histD = new DeviceState();
                histD.Kind = DeviceKind.Mouse; histD.HasPercent = true; histD.Percent = 23; histD.UpdatedUtc = new DateTime(2026, 12, 24, 8, 30, 0, DateTimeKind.Utc);
                histD.RememberCurrentAsHistory();
                histD.HasPercent = false; histD.Percent = 0; histD.Live = false;
                DeviceState histClone = histD.Clone();
                bool histOk = histClone.HasHistory && histClone.HistoryPercent == 23 && histClone.HistoryUtc == histD.HistoryUtc;
                DeviceState histNew = new DeviceState();
                histNew.Kind = DeviceKind.Headset; histNew.HasPercent = true; histNew.Percent = 88; histNew.UpdatedUtc = new DateTime(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc);
                DeviceState histNewClone = histNew.Clone();
                bool histCloneOk = histNewClone.HasHistory && histNewClone.HistoryPercent == 88;
                sb.AppendLine("[history] keepAfterClear=" + histOk + " cloneRecordsCurrent=" + histCloneOk);

                // v18.19：历史电量在任务栏/悬浮提示/右键菜单/连接弹窗全局显示（不限鼠标），并标明非最新
                DeviceState histStrip = histD.Clone();
                histStrip.Kind = DeviceKind.Mouse; histStrip.Connected = true;
                int hsm; bool hchg, hshown;
                string histStripText = StripForm.ComposeStripText(histStrip, "case", out hsm, out hchg, out hshown);
                DeviceState staleStrip = new DeviceState();
                staleStrip.Kind = DeviceKind.Mouse; staleStrip.HasPercent = true; staleStrip.Percent = 72; staleStrip.Live = false; staleStrip.Connected = true;
                int ssm; bool schg, sshwn;
                string staleStripText = StripForm.ComposeStripText(staleStrip, "case", out ssm, out schg, out sshwn);
                bool histStripOk = histStripText == "上次23%" && hshown && !hchg && hsm == 23
                    && histStrip.HasHistoryValue && !histStrip.HasPercent && !histStrip.IsStaleReading
                    && histStrip.Clone().HasHistoryValue
                    && staleStripText == "72%" && sshwn && ssm == 72 && staleStrip.IsStaleReading;
                sb.AppendLine("[battery-history] histStrip=" + histStripText + "/shown" + hshown + "/min" + hsm
                    + " staleStrip=" + staleStripText + "/stale" + staleStrip.IsStaleReading
                    + " ok=" + histStripOk);

                // v18.19：JBL 粗档位广播无充电位 -> 近期连续上升推断“充电中”，停止上升后自动过期
                DateTime ct0 = new DateTime(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc);
                JblChargeTrend jct = new JblChargeTrend();
                bool jctR0 = jct.Observe(12, ct0);
                bool jctR1 = jct.Observe(25, ct0.AddMinutes(2));
                bool jctR2 = jct.Observe(45, ct0.AddMinutes(8));
                bool jctR3 = jct.Observe(65, ct0.AddMinutes(17));
                bool jctJit = jct.Observe(25, ct0.AddMinutes(18));
                bool jctHold = jct.IsInferred(ct0.AddMinutes(17 + 29));
                bool jctExp = jct.IsInferred(ct0.AddMinutes(17 + 31));
                JblChargeTrend jctOne = new JblChargeTrend();
                jctOne.Observe(25, ct0); jctOne.Observe(45, ct0.AddMinutes(10));
                bool jctOneOk = jctOne.IsInferred(ct0.AddMinutes(11));
                JblChargeTrend jctSeed = new JblChargeTrend();
                List<KeyValuePair<DateTime, int>> seedObs = new List<KeyValuePair<DateTime, int>>();
                seedObs.Add(new KeyValuePair<DateTime, int>(ct0, 12));
                seedObs.Add(new KeyValuePair<DateTime, int>(ct0.AddMinutes(2), 25));
                seedObs.Add(new KeyValuePair<DateTime, int>(ct0.AddMinutes(8), 45));
                seedObs.Add(new KeyValuePair<DateTime, int>(ct0.AddMinutes(17), 65));
                bool jctSeedOk = jctSeed.Seed(seedObs, ct0.AddMinutes(18));
                JblChargeTrend jctReset = new JblChargeTrend();
                jctReset.Observe(80, ct0); jctReset.Observe(65, ct0.AddMinutes(1)); jctReset.Observe(45, ct0.AddMinutes(2));
                bool jctDropOk = !jctReset.IsInferred(ct0.AddMinutes(3));
                bool jctOk = !jctR0 && !jctR1 && jctR2 && jctR3 && jctJit && jctHold && !jctExp && !jctOneOk && jctSeedOk && jctDropOk;
                sb.AppendLine("[jbl-charge] rise1=" + jctR0 + " rise2=" + jctR2 + " rise3=" + jctR3 + " jitter=" + jctJit
                    + " hold29=" + jctHold + " expire31=" + jctExp + " oneRise=" + jctOneOk + " seed=" + jctSeedOk
                    + " dropReset=" + jctDropOk + " ok=" + jctOk);

                // v18.12：Apple AAP 协议（聆听模式切换帧、回报解析、电池通知解析、桥接检测）
                bool aapSetOk = BitConverter.ToString(AirPodsAapProtocol.BuildSetListeningMode(AirPodsAapProtocol.ModeAnc)) == "04-00-04-00-09-00-0D-02-00-00-00"
                    && BitConverter.ToString(AirPodsAapProtocol.BuildSetListeningMode(AirPodsAapProtocol.ModeTransparency)) == "04-00-04-00-09-00-0D-03-00-00-00"
                    && BitConverter.ToString(AirPodsAapProtocol.BuildSetListeningMode(AirPodsAapProtocol.ModeAdaptive)) == "04-00-04-00-09-00-0D-04-00-00-00"
                    && BitConverter.ToString(AirPodsAapProtocol.BuildSetListeningMode(AirPodsAapProtocol.ModeOff)) == "04-00-04-00-09-00-0D-01-00-00-00"
                    && AirPodsAapProtocol.BuildSetListeningMode(9) == null
                    && BitConverter.ToString(AirPodsAapProtocol.BuildSetAllowOffMode(true)) == "04-00-04-00-09-00-34-01-00-00-00"
                    && BitConverter.ToString(AirPodsAapProtocol.BuildSetAllowOffMode(false)) == "04-00-04-00-09-00-34-02-00-00-00";
                AirPodsH2State aapMatchState = new AirPodsH2State();
                aapMatchState.ListeningMode = AirPodsAapProtocol.ModeAnc;
                bool aapMatchOk = !aapMatchState.MatchesControl(AirPodsAapEventKind.ListeningMode, AirPodsAapProtocol.ModeOff, false)
                    && aapMatchState.MatchesControl(AirPodsAapEventKind.ListeningMode, AirPodsAapProtocol.ModeAnc, false);
                int aapMode = -1;
                bool aapParse = AirPodsAapProtocol.TryParseListeningMode(new byte[] { 0x04, 0x00, 0x04, 0x00, 0x09, 0x00, 0x0D, 0x02, 0x00, 0x00, 0x00 }, out aapMode) && aapMode == 2
                    && !AirPodsAapProtocol.TryParseListeningMode(new byte[] { 0x04, 0x00, 0x04, 0x00, 0x09, 0x00, 0x0D, 0x09, 0x00, 0x00, 0x00 }, out aapMode);
                int aapL = -1, aapR = -1, aapC = -1;
                byte[] aapBat = new byte[] { 0x04, 0x00, 0x04, 0x00, 0x04, 0x00, 0x03, 0x04, 0x00, 0x58, 0x02, 0x00, 0x02, 0x00, 0x56, 0x02, 0x00, 0x08, 0x00, 0x4C, 0x02, 0x00 };
                bool aapBatOk = AirPodsAapProtocol.TryParseBattery(aapBat, out aapL, out aapR, out aapC) && aapL == 88 && aapR == 86 && aapC == 76;
                string aapFrameHex = AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildHandshake());
                bool aapHexOk = aapFrameHex == "00000400010002000000000000000000"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildSubscribeNotifications()) == "040004000F00FFFFFFFF"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildEnableFeatures()) == "040004004D00FF00000000000000";
                bool pipePresent = false;
                try { pipePresent = AirPodsAapBridge.IsPipePresent(); } catch { }
                sb.AppendLine("[apple-aap] setFrames=" + aapSetOk + " parseMode=" + aapParse + " parseBattery=" + aapBatOk
                    + "/" + aapL + "/" + aapR + "/" + aapC + " frames=" + aapHexOk + " matchControl=" + aapMatchOk + " pipePresent=" + pipePresent);

                // v18.21：按 Gumko/airpods-native-win 实测抓包校验电量/充电方向与盒内/已取出状态。
                // 开盖双发射源：右耳在耳（st=0x13/pods=0x97/case=0xA2）与左耳在盒充电（st=0x73/pods=0x79/case=0x92）应读出一致状态。
                byte[] gOpenRightAdv = new byte[] { 0x07, 0x19, 0x01, 0x30, 0x20, 0x13, 0x97, 0xA2, 0x11, 0x00 };
                byte[] gOpenLeftAdv = new byte[] { 0x07, 0x19, 0x01, 0x30, 0x20, 0x73, 0x79, 0x92, 0x31, 0x00 };
                byte[] gOutAdv = new byte[] { 0x07, 0x19, 0x01, 0x24, 0x20, 0x0A, 0x79, 0x06, 0x1B, 0x00 };
                AppleBleDevice gA, gB, gOut;
                bool gAOk = AppleBleProtocol.TryParse(gOpenRightAdv, out gA);
                bool gBOk = AppleBleProtocol.TryParse(gOpenLeftAdv, out gB);
                bool gOutOk = AppleBleProtocol.TryParse(gOutAdv, out gOut);
                string gASig = gAOk ? (gA.Left + "/" + gA.Right + "/" + gA.Case + "/chg=" + (gA.LeftCharging ? "1" : "0") + (gA.RightCharging ? "1" : "0") + "/flags=" + (gA.LeftInCase ? "1" : "0") + (gA.RightInCase ? "1" : "0") + "/inCase=" + gA.InCase + "/lid=" + gA.LidOpen) : "fail";
                string gBSig = gBOk ? (gB.Left + "/" + gB.Right + "/" + gB.Case + "/chg=" + (gB.LeftCharging ? "1" : "0") + (gB.RightCharging ? "1" : "0") + "/flags=" + (gB.LeftInCase ? "1" : "0") + (gB.RightInCase ? "1" : "0") + "/inCase=" + gB.InCase + "/lid=" + gB.LidOpen) : "fail";
                string gOutSig = gOutOk ? (gOut.Left + "/" + gOut.Right + "/" + gOut.Case + "/anyChg=" + gOut.AnyCharging + "/inCase=" + gOut.InCase + "/flags=" + (gOut.LeftInCase ? "1" : "0") + (gOut.RightInCase ? "1" : "0") + "/lid=" + gOut.LidOpen) : "fail";
                bool gBothOk = gAOk && gBOk
                    && gA.Left == 90 && gA.Right == 70 && gA.Case == 20 && gA.LeftCharging && !gA.RightCharging && gA.LeftInCase && !gA.RightInCase && !gA.InCase && gA.LidOpen
                    && gB.Left == 90 && gB.Right == 70 && gB.Case == 20 && gB.LeftCharging && !gB.RightCharging && gB.LeftInCase && !gB.RightInCase && !gB.InCase && gB.LidOpen;
                bool gOutParsedOk = gOutOk && gOut.Left == 70 && gOut.Right == 90 && gOut.Case == 60
                    && !gOut.AnyCharging && !gOut.InCase && !gOut.LeftInCase && !gOut.RightInCase && !gOut.LidOpen;
                sb.AppendLine("[apple-battery] rxCase=" + gASig + " txLeftCase=" + gBSig + " outCase=" + gOutSig
                    + " dualAgree=" + gBothOk + "/outOk=" + gOutParsedOk + " ok=" + (gBothOk && gOutParsedOk));

                // v18.21：AirPods 设置页实时同步（模拟从充电盒拿出耳机后，实时快照提供器返回新状态）
                DeviceState liveInit = new DeviceState();
                liveInit.Kind = DeviceKind.Headset; liveInit.Name = "Apple AirPods Pro 2 (USB-C)";
                liveInit.Connected = true; liveInit.Live = true; liveInit.HasPercent = true; liveInit.Percent = 100;
                liveInit.HasParts = true; liveInit.LeftPercent = 100; liveInit.RightPercent = 100; liveInit.CasePercent = 60;
                liveInit.LeftCharging = true; liveInit.RightCharging = true; liveInit.HeadsetInCase = true;
                liveInit.LeftInCase = true; liveInit.RightInCase = true; liveInit.UpdatedUtc = DateTime.UtcNow;
                DeviceState liveNext = liveInit.Clone();
                liveNext.Percent = 70; liveNext.LeftPercent = 70; liveNext.RightPercent = 90; liveNext.CasePercent = 60;
                liveNext.LeftCharging = false; liveNext.RightCharging = false; liveNext.HeadsetInCase = false;
                liveNext.LeftInCase = false; liveNext.RightInCase = false; liveNext.UpdatedUtc = DateTime.UtcNow;
                DeviceState liveHolder = liveInit.Clone();
                AirPodsForm lf = null;
                string liveBefore = "", liveAfter = "";
                try
                {
                    lf = new AirPodsForm(liveInit.Name, liveInit, delegate { return liveHolder.Clone(); });
                    liveBefore = lf.LiveDebugSignature;
                    liveHolder = liveNext;
                    lf.SyncLiveState();
                    liveAfter = lf.LiveDebugSignature;
                }
                catch (Exception ex) { liveAfter = "err:" + ex.Message; }
                finally { if (lf != null) { try { lf.Dispose(); } catch { } } }
                bool liveOk = liveBefore.IndexOf("L100/R100/C60", StringComparison.Ordinal) >= 0
                    && liveBefore.IndexOf("inCase=1", StringComparison.Ordinal) >= 0
                    && liveBefore.IndexOf("head=耳机在充电盒内", StringComparison.Ordinal) >= 0
                    && liveAfter.IndexOf("L70/R90/C60", StringComparison.Ordinal) >= 0
                    && liveAfter.IndexOf("inCase=0", StringComparison.Ordinal) >= 0
                    && liveAfter.IndexOf("head=耳机已取出", StringComparison.Ordinal) >= 0
                    && liveAfter.IndexOf("chg=000", StringComparison.Ordinal) >= 0;
                sb.AppendLine("[apple-live] before=" + liveBefore + " after=" + liveAfter + " ok=" + liveOk);

                // v18.23：AAP H2 深度适配自检（编解码 / 分阶段握手帧 / 型号能力矩阵 / 佩戴映射 / 元数据 / 模拟通道闭环）
                bool h2Frames = AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildClaimConnection()) == "0400040009000601000000"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildSetAdaptiveNoiseLevel(255)) == "0400040009002E64000000"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildSetAdaptiveNoiseLevel(-3)) == "0400040009002E00000000"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildSetConversationAwareness(true)) == "0400040009002801000000"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildSetPersonalizedVolume(false)) == "0400040009002602000000"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildSetOneBudAnc(true)) == "0400040009001B01000000"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildSetSwipeVolume(true)) == "0400040009002501000000"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildSetCaseSounds(true)) == "0400040009003101000000"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildSetMicMode(AirPodsAapProtocol.MicAlwaysLeft)) == "0400040009000102000000"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildSetClickSpeed(2)) == "0400040009001702000000"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildSetHoldDuration(1)) == "0400040009001801000000"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildSetListeningModeCycle(0x06)) == "0400040009001A06000000"
                    && AirPodsAapProtocol.BuildSetListeningModeCycle(0x01) == null
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildSetToneVolume(255)) == "0400040009001F64640000"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildSetToneVolume(3)) == "0400040009001F0F0F0000"
                    && AirPodsAapProtocol.Hex(AirPodsAapProtocol.BuildRenameDevice("AB")) == "040004001A000102004142";
                byte[] h2RenameFrame = AirPodsAapProtocol.BuildRenameDevice("小外的 AirPods");
                bool h2Rename = h2RenameFrame != null && h2RenameFrame.Length == 9 + System.Text.Encoding.UTF8.GetByteCount("小外的 AirPods")
                    && AirPodsAapProtocol.BuildRenameDevice("") == null
                    && AirPodsAapProtocol.BuildRenameDevice(new string('长', 21)) == null;

                // 编码 → 解码一致性
                AirPodsAapEvent h2Ev;
                bool h2CtrlDecode = AirPodsAapProtocol.TryDecode(AirPodsAapProtocol.BuildSetConversationAwareness(false), out h2Ev)
                        && h2Ev.Kind == AirPodsAapEventKind.ConversationAwareness && !h2Ev.BoolValue
                    && AirPodsAapProtocol.TryDecode(AirPodsAapProtocol.BuildSetAdaptiveNoiseLevel(72), out h2Ev)
                        && h2Ev.Kind == AirPodsAapEventKind.AdaptiveNoiseLevel && h2Ev.Value == 72
                    && AirPodsAapProtocol.TryDecode(AirPodsAapProtocol.BuildSetToneVolume(40), out h2Ev)
                        && h2Ev.Kind == AirPodsAapEventKind.ToneVolume && h2Ev.Value == 40
                    && AirPodsAapProtocol.TryDecode(AirPodsAapProtocol.BuildSetListeningModeCycle(0x07), out h2Ev)
                        && h2Ev.Kind == AirPodsAapEventKind.ListeningModeCycle && h2Ev.Value == 0x07
                    && AirPodsAapProtocol.TryDecode(AirPodsAapProtocol.BuildRenameDevice("Hello"), out h2Ev)
                        && h2Ev.Kind == AirPodsAapEventKind.DeviceNameChanged && h2Ev.Text == "Hello"
                    && AirPodsAapProtocol.TryDecode(new byte[] { 0x01, 0x00, 0x04, 0x00 }, out h2Ev) && h2Ev.Kind == AirPodsAapEventKind.HandshakeAck
                    && AirPodsAapProtocol.TryDecode(new byte[] { 0x04, 0x00, 0x04, 0x00, 0x2B, 0x00 }, out h2Ev) && h2Ev.Kind == AirPodsAapEventKind.FeaturesAck
                    && AirPodsAapProtocol.TryDecode(new byte[] { 0x04, 0x00, 0x04, 0x00, 0x4B, 0x00, 0x00, 0x00, 0x00, 0x01 }, out h2Ev)
                        && h2Ev.Kind == AirPodsAapEventKind.ConversationAwarenessSpeech && h2Ev.BoolValue;

                // 元数据 0x001D：NUL 分隔可打印字符串
                byte[] h2MetaPayload = System.Text.Encoding.UTF8.GetBytes("AirPods Pro 2\0A3047\0Apple Inc.\0H2TESTCASE01\07B21\0H2TESTLEFTSERIAL1\0H2TESTRIGHTSERIA2\0");
                byte[] h2MetaFrame = new byte[6 + h2MetaPayload.Length];
                h2MetaFrame[0] = 0x04; h2MetaFrame[1] = 0x00; h2MetaFrame[2] = 0x04; h2MetaFrame[3] = 0x00;
                h2MetaFrame[4] = 0x1D; h2MetaFrame[5] = 0x00;
                Buffer.BlockCopy(h2MetaPayload, 0, h2MetaFrame, 6, h2MetaPayload.Length);
                bool h2MetaDecode = AirPodsAapProtocol.TryDecode(h2MetaFrame, out h2Ev) && h2Ev.Kind == AirPodsAapEventKind.Metadata
                    && h2Ev.Strings.Count == 7;

                // 型号能力矩阵
                AirPodsCapabilities h2Pro2 = AirPodsModels.Caps(AirPodsModels.PidAirPodsPro2UsbC);
                AirPodsCapabilities h2Pro1 = AirPodsModels.Caps(AirPodsModels.PidAirPodsPro1);
                AirPodsCapabilities h2A4Anc = AirPodsModels.Caps(AirPodsModels.PidAirPods4Anc);
                AirPodsCapabilities h2Max = AirPodsModels.Caps(AirPodsModels.PidAirPodsMaxUsbC);
                AirPodsCapabilities h2A5 = AirPodsModels.Caps(AirPodsModels.PidAirPods5);
                AirPodsCapabilities h2A5W = AirPodsModels.Caps(AirPodsModels.PidAirPods5Wireless);
                int h2Pid1 = AirPodsModels.MatchPidByName("Apple AirPods Pro 2 (USB-C)");
                int h2Pid2 = AirPodsModels.MatchPidByName("AirPods Pro 2");
                int h2Pid3 = AirPodsModels.MatchPidByName("AirPods Max (USB-C)");
                int h2Pid4 = AirPodsModels.MatchPidByName("AirPods (3rd generation)");
                bool h2PidOk = AirPodsModels.FromAppleBleCode(0x1420) == AirPodsModels.PidAirPodsPro2Lightning
                    && AirPodsModels.FromAppleBleCode(0x2420) == AirPodsModels.PidAirPodsPro2UsbC
                    && h2Pid1 == AirPodsModels.PidAirPodsPro2UsbC && h2Pid2 == AirPodsModels.PidAirPodsPro2Lightning
                    && h2Pid3 == AirPodsModels.PidAirPodsMaxUsbC && h2Pid4 == AirPodsModels.PidAirPods3;
                bool h2CapsA = h2Pro2.HasCase && h2Pro2.HasAnc && h2Pro2.HasAdaptive && h2Pro2.HasConversationAwareness
                        && h2Pro2.HasPersonalizedVolume && h2Pro2.HasSwipeVolume && h2Pro2.HasCaseSpeaker && !h2Pro2.IsOverEar;
                bool h2CapsB = h2Pro1.HasAnc && !h2Pro1.HasAdaptive && !h2Pro1.HasConversationAwareness && !h2Pro1.HasSwipeVolume;
                bool h2CapsC = h2A4Anc.HasAnc && h2A4Anc.HasAdaptive && !h2A4Anc.HasSwipeVolume;
                bool h2CapsD = h2Max.IsOverEar && !h2Max.HasCase && !h2Max.HasAdaptive;
                bool h2CapsE = !h2A5.HasSwipeVolume && h2A5W.HasSwipeVolume && h2A5W.HasCaseSpeaker;
                bool h2Caps = h2CapsA && h2CapsB && h2CapsC && h2CapsD && h2CapsE && h2PidOk;
                string h2CapsDbg = (h2CapsA ? "1" : "0") + (h2CapsB ? "1" : "0") + (h2CapsC ? "1" : "0") + (h2CapsD ? "1" : "0")
                    + (h2CapsE ? "1" : "0") + (h2PidOk ? "1" : "0") + " pid=" + h2Pid1.ToString("X") + "/" + h2Pid2.ToString("X") + "/" + h2Pid3.ToString("X") + "/" + h2Pid4.ToString("X");

                // 状态机：佩戴主/副耳映射 + 元数据 + 电池 1% 精度
                AirPodsH2State h2St = new AirPodsH2State();
                h2St.ProductId = h2Pid1; h2St.Caps = AirPodsModels.Caps(h2Pid1);
                bool h2HasEar = false; int h2EarP = 0, h2EarS = 0;
                AirPodsAapProtocol.TryDecode(new byte[] { 0x04, 0x00, 0x04, 0x00, 0x08, 0x00, 0x02 }, out h2Ev); // 主耳=右
                AirPodsH2Logic.ApplyEvent(h2St, h2Ev, ref h2HasEar, ref h2EarP, ref h2EarS);
                AirPodsAapProtocol.TryDecode(new byte[] { 0x04, 0x00, 0x04, 0x00, 0x06, 0x00, 0x00, 0x01 }, out h2Ev); // 主耳在耳/副耳已取出
                AirPodsH2Logic.ApplyEvent(h2St, h2Ev, ref h2HasEar, ref h2EarP, ref h2EarS);
                bool h2EarOk = h2St.HasPrimary && !h2St.PrimaryIsLeft
                    && h2St.RightEar == (int)AirPodsEarState.InEar && h2St.LeftEar == (int)AirPodsEarState.OutOfEar;
                AirPodsAapProtocol.TryDecode(h2MetaFrame, out h2Ev);
                AirPodsH2Logic.ApplyEvent(h2St, h2Ev, ref h2HasEar, ref h2EarP, ref h2EarS);
                bool h2MetaOk = h2St.DeviceName == "AirPods Pro 2" && h2St.ModelNumber == "A3047" && h2St.CaseSerial == "H2TESTCASE01"
                    && h2St.Firmware == "7B21" && h2St.LeftSerial == "H2TESTLEFTSERIAL1" && h2St.RightSerial == "H2TESTRIGHTSERIA2"
                    && h2St.SerialMasked(h2St.CaseSerial).EndsWith("SE01") && h2St.SerialMasked(h2St.CaseSerial).IndexOf("CASE") < 0;
                AirPodsAapProtocol.TryDecode(aapBat, out h2Ev);
                AirPodsH2Logic.ApplyEvent(h2St, h2Ev, ref h2HasEar, ref h2EarP, ref h2EarS);
                bool h2BatOk = h2St.LeftBattery == 88 && h2St.RightBattery == 86 && h2St.CaseBattery == 76
                    && h2St.LeftLive && h2St.CaseLive && h2St.LeftStatus == 2 && h2St.PrimaryIsLeft;

                // 模拟通道闭环：模式 / 自适应噪声 / 开关 / 长按循环 / 提示音 / 重命名 / 安全模式
                bool h2SimOk = false, h2SimSafeOk = false, h2SimCapOk = false;
                AirPodsH2State h2SimState = null;
                string h2SimMsg = "";
                try
                {
                    using (AirPodsAapSimulator sim = AirPodsAapSimulator.CreatePro2Demo())
                    {
                        AirPodsControlResult r1 = sim.SetListeningMode(AirPodsAapProtocol.ModeAnc, 500);
                        AirPodsControlResult r2 = sim.SetAdaptiveNoiseLevel(75, 500);
                        AirPodsControlResult r3 = sim.SetConversationAwareness(false, 500);
                        AirPodsControlResult r4 = sim.SetListeningModeCycle(0x01, 500); // 仅 1 项 → 必须拒绝
                        AirPodsControlResult r5 = sim.SetToneVolume(10, 500);            // 钳制到 15
                        AirPodsControlResult r6 = sim.Rename("小外的 AirPods", 500);
                        AirPodsControlResult r7 = sim.SetSwipeVolume(false, 500);
                        h2SimState = sim.State;
                        h2SimOk = r1.Ok && r2.Ok && r3.Ok && !r4.Ok && r5.Ok && r6.Ok && r7.Ok
                            && h2SimState.ListeningMode == AirPodsAapProtocol.ModeAnc
                            && h2SimState.AdaptiveNoiseLevel == 75
                            && h2SimState.ConversationAwareness == 0
                            && h2SimState.ToneVolume == 15
                            && h2SimState.DeviceName == "小外的 AirPods"
                            && h2SimState.SwipeVolume == 0
                            && h2SimState.CycleMask == (AirPodsAapProtocol.CycleAnc | AirPodsAapProtocol.CycleTransparency | AirPodsAapProtocol.CycleAdaptive);
                        h2SimMsg = r1.Message;
                        // 能力约束：AirPods Pro 1 无自适应能力，AirPods Max 为头戴式
                        h2SimCapOk = !AirPodsModels.Caps(AirPodsModels.PidAirPodsPro1).HasAdaptive
                            && AirPodsModels.Caps(AirPodsModels.PidAirPodsMaxUsbC).IsOverEar;
                        AirPodsControlResult rs = sim.SetSafeMode(true, 500);
                        AirPodsControlResult rAfter = sim.SetListeningMode(AirPodsAapProtocol.ModeOff, 500);
                        h2SimSafeOk = rs.Ok && sim.SafeMode && !sim.AapConnected && !rAfter.Ok;
                        sim.SetSafeMode(false, 500);
                        h2SimSafeOk = h2SimSafeOk && sim.AapConnected;
                    }
                    // 模拟通道注入表单（未显示，不触碰真实蓝牙/注册表）
                    DeviceState h2DemoDev = new DeviceState();
                    h2DemoDev.Kind = DeviceKind.Headset; h2DemoDev.Name = "Apple AirPods Pro 2 (USB-C)"; h2DemoDev.Connected = true;
                    using (AirPodsForm h2Form = new AirPodsForm(h2DemoDev.Name, h2DemoDev, null, AirPodsAapSimulator.CreatePro2Demo()))
                    {
                        h2SimCapOk = h2SimCapOk && h2Form.IsSimulated && h2Form.StatusKind == "ok"
                            && h2Form.H2State != null && h2Form.H2State.ListeningMode == AirPodsAapProtocol.ModeAdaptive
                            && h2Form.H2State.LeftBattery == 82 && h2Form.H2State.Caps.HasAdaptive
                            && h2Form.ClientSize.Width == 640 && h2Form.ClientSize.Height == 780;
                    }
                }
                catch (Exception ex) { h2SimMsg = "err:" + ex.Message; }
                bool h2AllOk = h2Frames && h2Rename && h2CtrlDecode && h2MetaDecode && h2Caps && h2EarOk && h2MetaOk && h2BatOk && h2SimOk && h2SimSafeOk && h2SimCapOk;
                sb.AppendLine("[aap-h2] frames=" + h2Frames + " rename=" + h2Rename + " ctrlDecode=" + h2CtrlDecode + " metaDecode=" + h2MetaDecode
                    + " caps=" + h2Caps + "[" + h2CapsDbg + "] ear=" + h2EarOk + " meta=" + h2MetaOk + " bat=" + h2BatOk
                    + " sim=" + h2SimOk + " simSafe=" + h2SimSafeOk + " simForm=" + h2SimCapOk + " ok=" + h2AllOk + " msg=" + h2SimMsg);

                // v18.36：AirPods 资料页说明改为自研蓝牙配置文件驱动 ZwAap.sys 直连（不接管适配器、无 usbip/引擎）
                DeviceProfile ap = AudioAdaptationCatalog.BuildProfile("Apple AirPods Pro 2 (USB-C)", DeviceKind.Headset);
                bool apSource = false, apFact = false;
                if (ap != null)
                {
                    for (int i = 0; i < ap.Sources.Count; i++)
                        if (ap.Sources[i].Url != null && ap.Sources[i].Url.IndexOf("Gumko/airpods-native-win", StringComparison.OrdinalIgnoreCase) >= 0) apSource = true;
                    for (int i = 0; i < ap.Facts.Count; i++)
                        if (ap.Facts[i].Label != null && (ap.Facts[i].Label.IndexOf("AAP", StringComparison.OrdinalIgnoreCase) >= 0 || ap.Facts[i].Label.IndexOf("直连", StringComparison.Ordinal) >= 0) && ap.Facts[i].Value != null && ap.Facts[i].Value.IndexOf("WinUSB", StringComparison.OrdinalIgnoreCase) >= 0 && ap.Facts[i].Value.IndexOf("usbip-win2", StringComparison.OrdinalIgnoreCase) >= 0) apFact = true;
                    for (int i = 0; i < ap.Facts.Count; i++)
                        if (ap.Facts[i].Value != null && ap.Facts[i].Value.IndexOf("ZwAap", StringComparison.OrdinalIgnoreCase) >= 0) apFact = false;
                }
                sb.AppendLine("[apple-bridge-info] profile=" + (ap != null ? ap.Model : "null") + " source=" + apSource + " fact=" + apFact
                    + " facts=" + (ap != null ? ap.Facts.Count : 0) + " sources=" + (ap != null ? ap.Sources.Count : 0) + " ok=" + (apSource && apFact));

                // iQOO TWS 1e / vivo 蓝牙耳机识别为耳机并命中内置适配资料（Windows 免驱 + 系统蓝牙电量）
                DeviceProfile iqooProf = AudioAdaptationCatalog.BuildProfile("iQOO TWS 1e", DeviceKind.Headset);
                bool iqooProfOk = iqooProf != null && !string.IsNullOrEmpty(iqooProf.Brand)
                    && iqooProf.Brand.IndexOf("iQOO", StringComparison.OrdinalIgnoreCase) >= 0
                    && iqooProf.DriverStatus != null && iqooProf.DriverStatus.IndexOf("Windows 系统蓝牙", StringComparison.Ordinal) >= 0;
                sb.AppendLine("[audio-iqoo] brand=" + (iqooProf != null ? iqooProf.Brand : "null")
                    + " driver=" + (iqooProf != null ? iqooProf.DriverName : "null")
                    + " status=" + (iqooProf != null ? iqooProf.DriverStatus : "null")
                    + " facts=" + (iqooProf != null ? iqooProf.Facts.Count : 0) + " ok=" + iqooProfOk);

                // 通用外接设备自动驱动查找：无具体型号时回退需继续自动查；带厂商名时可直接命中品牌官方驱动入口
                DeviceProfile extFallback = ExternalDeviceCatalog.BuildProfile(new ExternalDeviceInfo
                {
                    Name = "USB 键盘", VidPid = "FFFF:FFFF", Manufacturer = "", Category = "USB 键盘",
                    Kind = DeviceKind.Keyboard, Via = "USB / 2.4G", PnpClass = "Keyboard"
                });
                DeviceProfile extBranded = ExternalDeviceCatalog.BuildProfile(new ExternalDeviceInfo
                {
                    Name = "USB 键盘", VidPid = "FFFF:FFFF", Manufacturer = "Logitech", Category = "USB 键盘",
                    Kind = DeviceKind.Keyboard, Via = "USB / 2.4G", PnpClass = "Keyboard"
                });
                bool extFallbackNeeds = DeviceProfileStore.NeedsDriverLookup(extFallback);
                bool extBrandedAuto = !DeviceProfileStore.NeedsDriverLookup(extBranded)
                    && extBranded.DriverName != null && extBranded.DriverName.IndexOf("Logitech", StringComparison.OrdinalIgnoreCase) >= 0;
                DeviceProfile lookupBrandHit = null;
                DeviceProfileStore.Shared.EnsureDriverLookupAsync("USB 键盘", DeviceKind.Keyboard, "FFFF:FFFF", true, delegate(DeviceProfile p) { lookupBrandHit = p; }, null, "Logitech");
                bool lookupBrandOk = lookupBrandHit != null && lookupBrandHit.DriverName != null
                    && lookupBrandHit.DriverName.IndexOf("Logitech", StringComparison.OrdinalIgnoreCase) >= 0;
                sb.AppendLine("[driver-auto] fallbackNeeds=" + extFallbackNeeds + " fallbackDriver=" + (extFallback != null ? extFallback.DriverName : "null")
                    + " brandedDriver=" + (extBranded != null ? extBranded.DriverName : "null") + " brandedStatus=" + (extBranded != null ? extBranded.DriverStatus : "null")
                    + " brandedAuto=" + extBrandedAuto + " lookupBrandHint=" + lookupBrandOk + " ok=" + (extFallbackNeeds && extBrandedAuto && lookupBrandOk));

                // v18.38：apple-airpods 控制引擎改为独立插件（plugins-repo\apple-airpods-*.zip），
                // 识别到 AirPods 后按需自动下载安装到 plugins\apple-airpods；自检会实际走一遍插件初始化/迁移与安装流程。
                try { PluginManager.Shared.Initialize(null, null); PluginManager.Shared.UpgradeInstalledFromRepo(); PluginManager.Shared.LoadInstalledAndRegister(); } catch { }
                string selftestPluginMsg = "";
                bool selftestPluginOk = AirPodsEngineManager.EnsureEnginePlugin(45, out selftestPluginMsg);
                string[] applePkgs = Directory.Exists(PluginManager.RepoDir) ? Directory.GetFiles(PluginManager.RepoDir, "apple-airpods-*.zip") : new string[0];
                string[] jblPkgs = Directory.Exists(PluginManager.RepoDir) ? Directory.GetFiles(PluginManager.RepoDir, "jbl-portable-*.zip") : new string[0];
                string[] xdPkgs = Directory.Exists(PluginManager.RepoDir) ? Directory.GetFiles(PluginManager.RepoDir, "xiaodu-brand-*.zip") : new string[0];
                string[] oppoPkgs = Directory.Exists(PluginManager.RepoDir) ? Directory.GetFiles(PluginManager.RepoDir, "oppo-brand-*.zip") : new string[0];
                string[] hecatePkgs = Directory.Exists(PluginManager.RepoDir) ? Directory.GetFiles(PluginManager.RepoDir, "hecate-brand-*.zip") : new string[0];
                string[] xiaomiPkgs = Directory.Exists(PluginManager.RepoDir) ? Directory.GetFiles(PluginManager.RepoDir, "xiaomi-brand-*.zip") : new string[0];
                string[] gamepadPkgs = Directory.Exists(PluginManager.RepoDir) ? Directory.GetFiles(PluginManager.RepoDir, "gamepad-hub-*.zip") : new string[0];
                string applePkg = applePkgs.Length > 0 ? applePkgs[0] : "";
                string jblPkg = jblPkgs.Length > 0 ? jblPkgs[0] : "";
                string xdPkg = xdPkgs.Length > 0 ? xdPkgs[0] : "";
                string oppoPkg = oppoPkgs.Length > 0 ? oppoPkgs[0] : "";
                string hecatePkg = hecatePkgs.Length > 0 ? hecatePkgs[0] : "";
                string xiaomiPkg = xiaomiPkgs.Length > 0 ? xiaomiPkgs[0] : "";
                string gamepadPkg = gamepadPkgs.Length > 0 ? gamepadPkgs[0] : "";
                bool applePluginDone = PluginManager.Shared.IsInstalled("apple-airpods");
                bool jblPluginDone = PluginManager.Shared.IsInstalled(PluginManager.JblPortablePluginId);
                bool xdPluginDone = PluginManager.Shared.IsInstalled("xiaodu-brand");
                bool oppoPkgInIndex = false;
                bool hecatePkgInIndex = false;
                bool xiaomiPkgInIndex = false;
                bool gamepadPkgInIndex = false;
                string idxTxt = "";
                try { idxTxt = File.Exists(PluginManager.LocalIndexPath) ? File.ReadAllText(PluginManager.LocalIndexPath) : ""; } catch { }
                oppoPkgInIndex = idxTxt.IndexOf("\"oppo-brand\"", StringComparison.OrdinalIgnoreCase) >= 0;
                hecatePkgInIndex = idxTxt.IndexOf("\"hecate-brand\"", StringComparison.OrdinalIgnoreCase) >= 0;
                xiaomiPkgInIndex = idxTxt.IndexOf("\"xiaomi-brand\"", StringComparison.OrdinalIgnoreCase) >= 0;
                gamepadPkgInIndex = idxTxt.IndexOf("\"gamepad-hub\"", StringComparison.OrdinalIgnoreCase) >= 0;
                bool pluginRepoOk = File.Exists(PluginManager.LocalIndexPath) && applePkg.Length > 0 && jblPkg.Length > 0 && xdPkg.Length > 0
                    && oppoPkg.Length > 0 && oppoPkgInIndex && hecatePkg.Length > 0 && hecatePkgInIndex && xiaomiPkg.Length > 0 && xiaomiPkgInIndex
                    && gamepadPkg.Length > 0 && gamepadPkgInIndex;
                DeviceState detAirpods = new DeviceState { Kind = DeviceKind.Headset, Name = "relink脑机３型", ApplePid = AirPodsModels.PidAirPodsPro2UsbC };
                DeviceState detOther = new DeviceState { Kind = DeviceKind.Headset, Name = "HUAWEI FreeBuds Pro 2" };
                DeviceState detJblCharge = new DeviceState { Kind = DeviceKind.Speaker, Name = "JBL Charge 5" };
                DeviceState detJblFlip = new DeviceState { Kind = DeviceKind.Speaker, Name = "JBL Flip 6" };
                DeviceState detOppo = new DeviceState { Kind = DeviceKind.Headset, Name = "OPPO Enco X2" };
                DeviceState detVivo = new DeviceState { Kind = DeviceKind.Headset, Name = "vivo TWS 4" };
                DeviceState detIqoo = new DeviceState { Kind = DeviceKind.Headset, Name = "iQOO TWS 1e" };
                DeviceState detHecate = new DeviceState { Kind = DeviceKind.Headset, Name = "HECATE G2 PRO", VidPid = "35BB:A100" };
                DeviceState detHecateMouse = new DeviceState { Kind = DeviceKind.Mouse, Name = "HECATE G5M ULTRA", VidPid = "35BB:D018" };
                DeviceState detXiaomi = new DeviceState { Kind = DeviceKind.Headset, Name = "REDMI Buds 8 Pro" };
                DeviceState detXiaomi2 = new DeviceState { Kind = DeviceKind.Headset, Name = "Xiaomi Buds 5 Pro" };
                DeviceState detGameSir = new DeviceState { Kind = DeviceKind.Gamepad, Name = "GameSir G7 SE" };
                DeviceState detBetop = new DeviceState { Kind = DeviceKind.Gamepad, Name = "BETOP 阿修罗2 Pro" };
                DeviceState detZdal = new DeviceState { Kind = DeviceKind.Gamepad, Name = "致动 超级传奇卓越" };
                DeviceState detXinput = new DeviceState { Kind = DeviceKind.Gamepad, Name = "XINPUT compatible HID device" };
                DeviceState detRogCenturion = new DeviceState { Kind = DeviceKind.Headset, Name = "ASUS ROG Centurion 7.1", VidPid = "0B05:1815" };
                string detId = PluginManager.PluginIdForDevice(detAirpods);
                string detOtherId = PluginManager.PluginIdForDevice(detOther);
                string detJblChargeId = PluginManager.PluginIdForDevice(detJblCharge);
                string detJblFlipId = PluginManager.PluginIdForDevice(detJblFlip);
                string detOppoId = PluginManager.PluginIdForDevice(detOppo);
                string detVivoId = PluginManager.PluginIdForDevice(detVivo);
                string detIqooId = PluginManager.PluginIdForDevice(detIqoo);
                string detHecateId = PluginManager.PluginIdForDevice(detHecate);
                string detHecateMouseId = PluginManager.PluginIdForDevice(detHecateMouse);
                string detXiaomiId = PluginManager.PluginIdForDevice(detXiaomi);
                string detXiaomi2Id = PluginManager.PluginIdForDevice(detXiaomi2);
                string detGameSirId = PluginManager.PluginIdForDevice(detGameSir);
                string detBetopId = PluginManager.PluginIdForDevice(detBetop);
                string detZdalId = PluginManager.PluginIdForDevice(detZdal);
                string detXinputId = PluginManager.PluginIdForDevice(detXinput);
                string detRogCenturionId = PluginManager.PluginIdForDevice(detRogCenturion);
                bool pluginDetectOk = string.Equals(detId, PluginManager.AppleAirPodsPluginId, StringComparison.OrdinalIgnoreCase) && detOtherId.Length == 0
                    && string.Equals(detJblChargeId, PluginManager.JblPortablePluginId, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(detJblFlipId, PluginManager.JblPortablePluginId, StringComparison.OrdinalIgnoreCase);
                bool oppoDetectOk = string.Equals(detOppoId, "oppo-brand", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(detVivoId, "oppo-brand", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(detIqooId, "oppo-brand", StringComparison.OrdinalIgnoreCase)
                    && detOtherId.Length == 0;
                bool brandDetectOk = string.Equals(detHecateId, "hecate-brand", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(detHecateMouseId, "hecate-brand", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(detXiaomiId, "xiaomi-brand", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(detXiaomi2Id, "xiaomi-brand", StringComparison.OrdinalIgnoreCase)
                    && detOtherId.Length == 0;
                bool gamepadDetectOk = string.Equals(detGameSirId, "gamepad-hub", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(detBetopId, "gamepad-hub", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(detZdalId, "gamepad-hub", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(detXinputId, "gamepad-hub", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(detRogCenturionId, "gamepad-hub", StringComparison.OrdinalIgnoreCase);
                sb.AppendLine("[plugin] repoOk=" + pluginRepoOk + " index=" + File.Exists(PluginManager.LocalIndexPath)
                    + " applePkg=" + (applePkg.Length > 0) + " jblPkg=" + (jblPkg.Length > 0) + " xdPkg=" + (xdPkg.Length > 0)
                    + " oppoPkg=" + (oppoPkg.Length > 0) + " oppoInIndex=" + oppoPkgInIndex
                    + " hecatePkg=" + (hecatePkg.Length > 0) + " hecateInIndex=" + hecatePkgInIndex
                    + " xiaomiPkg=" + (xiaomiPkg.Length > 0) + " xiaomiInIndex=" + xiaomiPkgInIndex
                    + " gamepadPkg=" + (gamepadPkg.Length > 0) + " gamepadInIndex=" + gamepadPkgInIndex
                    + " ensureApple=" + selftestPluginOk + " appleInstalled=" + applePluginDone + " jblInstalled=" + jblPluginDone + " xdInstalled=" + xdPluginDone
                    + " detectOk=" + pluginDetectOk + " detected=" + detId + " jblCharge=" + detJblChargeId + " jblFlip=" + detJblFlipId
                    + " oppoDetectOk=" + oppoDetectOk + " detectedOppo=" + detOppoId + " detectedVivo=" + detVivoId + " detectedIqoo=" + detIqooId
                    + " brandDetectOk=" + brandDetectOk + " detectedHecate=" + detHecateId + " detectedHecateMouse=" + detHecateMouseId
                    + " detectedXiaomi=" + detXiaomiId + " detectedXiaomi2=" + detXiaomi2Id
                    + " gamepadDetectOk=" + gamepadDetectOk + " detectedGameSir=" + detGameSirId + " detectedBetop=" + detBetopId
                    + " detectedZdal=" + detZdalId + " detectedXinput=" + detXinputId + " detectedRogCenturion=" + detRogCenturionId
                    + " huaweiId=" + (detOtherId.Length == 0 ? "<none>" : detOtherId)
                    + " dir=" + PluginManager.PluginsDir + " installed=\"" + PluginManager.Shared.InstalledSummary() + "\"");

                // v18.38：掌外 AirPods 自研直连引擎（WinUSB + usbip-win2 + L2CAP 0x1001 AAP，GUI 子系统无控制台）
                // 作为 apple-airpods 插件安装到 plugins\apple-airpods\zw-airpods-engine.exe，不再随基础包放在 掌外\AirPodsEngine。
                bool engPresent = File.Exists(AirPodsEngineManager.EngineExePath);
                bool engInPluginDir = AirPodsEngineManager.EngineExePath.StartsWith(
                    Path.Combine(PluginManager.PluginsDir, PluginManager.AppleAirPodsPluginId) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase);
                bool engLegacyBundledGone = !Directory.Exists(Path.Combine(AppPaths.ExeDir, "AirPodsEngine"));
                string engInst2 = AirPodsEngineManager.BundledUsbipInstaller;
                bool engUsbipCached = !string.IsNullOrEmpty(engInst2) && File.Exists(engInst2);
                bool engUsbipOnDemand = !string.IsNullOrEmpty(AirPodsEngineManager.UsbipInstallerUrl)
                    && !string.IsNullOrEmpty(AirPodsEngineManager.UsbipInstallerSha256);
                string engSelfOut, engSelfErr;
                bool engSelfOk = AirPodsEngineManager.NativeSelfTest(out engSelfOut, out engSelfErr);
                bool legacyDllGone = !File.Exists(Path.Combine(AirPodsEngineManager.EngineDir, "AirPodsNative.dll"));
                bool engAllOk = engPresent && engInPluginDir && engLegacyBundledGone && engUsbipOnDemand && engSelfOk && legacyDllGone;
                sb.AppendLine("[airpods-engine] present=" + engPresent + " inPlugin=" + engInPluginDir + " legacyBundledGone=" + engLegacyBundledGone
                    + " selfTest=" + engSelfOk + " usbipOnDemand=" + engUsbipOnDemand
                    + " usbipCached=" + engUsbipCached + " legacyDllGone=" + legacyDllGone
                    + " path=" + AirPodsEngineManager.EngineExePath + " cachedUsbip=" + (engUsbipCached ? engInst2 : "")
                    + " downloadUrl=" + AirPodsEngineManager.UsbipInstallerUrl + " cacheDir=" + AirPodsEngineManager.UsbipCacheDir + " ok=" + engAllOk);
                if (!engSelfOk)
                    sb.AppendLine("[airpods-engine-selftest] out=" + (engSelfOut ?? "").Replace("\r", "").Replace("\n", " | ")
                        + " err=" + (engSelfErr ?? "").Replace("\r", "").Replace("\n", " | "));

                // Apple 耳机按型号识别图标：AirPods / AirPods Pro / AirPods Max 各自对应官方造型剪影
                AppleHeadphoneKind ik1 = IconPainter.ResolveAppleHeadphoneKind("Apple AirPods Pro 2 (USB-C)");
                AppleHeadphoneKind ik2 = IconPainter.ResolveAppleHeadphoneKind("AirPods Max (USB-C)");
                AppleHeadphoneKind ik3 = IconPainter.ResolveAppleHeadphoneKind("AirPods (4th generation)");
                AppleHeadphoneKind ik4 = IconPainter.ResolveAppleHeadphoneKind("MacBook Pro 14");
                bool iconDraw = true;
                AppleHeadphoneKind[] ikAll = new AppleHeadphoneKind[] { AppleHeadphoneKind.AirPods, AppleHeadphoneKind.AirPodsPro, AppleHeadphoneKind.AirPodsMax };
                for (int ii = 0; ii < ikAll.Length; ii++)
                {
                    try
                    {
                        using (Bitmap ibmp = new Bitmap(48, 48, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics ig = Graphics.FromImage(ibmp))
                            {
                                ig.Clear(Color.Transparent);
                                IconPainter.DrawAppleHeadphone(ig, new RectangleF(0, 0, 48, 48), ikAll[ii], Color.Black);
                            }
                            int ink = 0;
                            for (int yy = 0; yy < 48; yy++)
                                for (int xx = 0; xx < 48; xx++)
                                    if (ibmp.GetPixel(xx, yy).A > 32) ink++;
                            if (ink < 180) iconDraw = false;
                        }
                    }
                    catch { iconDraw = false; }
                }
                sb.AppendLine("[apple-icon] pro=" + ik1 + " max=" + ik2 + " airpods=" + ik3 + " mac=" + ik4
                    + " resolved=" + (ik1 == AppleHeadphoneKind.AirPodsPro && ik2 == AppleHeadphoneKind.AirPodsMax
                        && ik3 == AppleHeadphoneKind.AirPods && ik4 == AppleHeadphoneKind.None) + " draw=" + iconDraw);

                // 华为耳机系列图标：FreeClip / FreeArc / FreeBuds Pro / FreeBuds 名称识别与绘制
                HuaweiHeadphoneKind hk1 = IconPainter.ResolveHuaweiHeadphoneKind("华为 FreeBuds Pro 2");
                HuaweiHeadphoneKind hk2 = IconPainter.ResolveHuaweiHeadphoneKind("HUAWEI FreeClip 2 耳夹耳机");
                HuaweiHeadphoneKind hk3 = IconPainter.ResolveHuaweiHeadphoneKind("HUAWEI FreeArc");
                HuaweiHeadphoneKind hk4 = IconPainter.ResolveHuaweiHeadphoneKind("HUAWEI FreeBuds 6");
                HuaweiHeadphoneKind hk5 = IconPainter.ResolveHuaweiHeadphoneKind("HUAWEI FreeLace Pro 2");
                bool hwDraw = true;
                HuaweiHeadphoneKind[] hkAll = new HuaweiHeadphoneKind[] { HuaweiHeadphoneKind.FreeClip, HuaweiHeadphoneKind.FreeArc, HuaweiHeadphoneKind.FreeBudsPro, HuaweiHeadphoneKind.FreeBuds };
                for (int ii = 0; ii < hkAll.Length; ii++)
                {
                    try
                    {
                        using (Bitmap ibmp = new Bitmap(48, 48, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics ig = Graphics.FromImage(ibmp))
                            {
                                ig.Clear(Color.Transparent);
                                IconPainter.DrawHuaweiHeadphone(ig, new RectangleF(0, 0, 48, 48), hkAll[ii], Color.FromArgb(255, 15, 118, 110));
                            }
                            int ink = 0;
                            for (int yy = 0; yy < 48; yy++)
                                for (int xx = 0; xx < 48; xx++)
                                    if (ibmp.GetPixel(xx, yy).A > 32) ink++;
                            if (ink < 180) hwDraw = false;
                        }
                    }
                    catch { hwDraw = false; }
                }
                sb.AppendLine("[huawei-icon] pro=" + hk1 + " clip=" + hk2 + " arc=" + hk3 + " buds=" + hk4 + " lace=" + hk5
                    + " resolved=" + (hk1 == HuaweiHeadphoneKind.FreeBudsPro && hk2 == HuaweiHeadphoneKind.FreeClip
                        && hk3 == HuaweiHeadphoneKind.FreeArc && hk4 == HuaweiHeadphoneKind.FreeBuds && hk5 == HuaweiHeadphoneKind.None)
                    + " draw=" + hwDraw);

                // v18.20：索尼 WI-SP500 官方资料 / 图标 / 必应搜索 / 标准媒体控制
                DeviceProfile sp = DeviceProfileStore.Shared.GetOrCreateBasic("索尼 WI-SP500", DeviceKind.Headset);
                DeviceProfile spEn = DeviceProfileStore.Shared.GetOrCreateBasic("WI-SP500", DeviceKind.Headset);
                bool spOfficial = false, spBing = false, sp360 = false;
                if (sp != null)
                {
                    for (int si = 0; si < sp.Sources.Count; si++)
                    {
                        string spUrl = sp.Sources[si].Url ?? "";
                        if (spUrl.IndexOf("service.sony.com.cn/products/pa/WI-SP500.html", StringComparison.OrdinalIgnoreCase) >= 0) spOfficial = true;
                        if (spUrl.IndexOf("bing.com/search", StringComparison.OrdinalIgnoreCase) >= 0) spBing = true;
                        if (spUrl.IndexOf("so.com/s", StringComparison.OrdinalIgnoreCase) >= 0) sp360 = true;
                    }
                }
                sb.AppendLine("[sony-sp500] key=" + (sp != null ? sp.Key : "null") + " model=" + (sp != null ? sp.Model : "null")
                    + " facts=" + (sp != null ? sp.Facts.Count : 0) + " official=" + spOfficial + " bing=" + spBing + " so=" + sp360
                    + " enSame=" + (spEn != null && sp != null && string.Equals(spEn.Key, sp.Key, StringComparison.OrdinalIgnoreCase))
                    + " noApp=" + (sp != null && sp.DriverStatus != null && sp.DriverStatus.IndexOf("无专用 App", StringComparison.Ordinal) >= 0)
                    + " ok=" + (sp != null && sp.Verified && sp.Facts.Count >= 10 && spOfficial && spBing && sp360 && spEn != null && string.Equals(spEn.Key, sp.Key, StringComparison.OrdinalIgnoreCase)));
                bool spDetect = IconPainter.IsSonyWisp500Name("索尼 WI-SP500") && IconPainter.IsSonyWisp500Name("SONY WI-SP500")
                    && IconPainter.IsSonyWisp500Name("WI-SP500") && !IconPainter.IsSonyWisp500Name("索尼 WI-SP600N") && !IconPainter.IsSonyWisp500Name("Sony WH-1000XM5");
                int spInk = 0;
                try
                {
                    using (Bitmap ibmp = new Bitmap(48, 48, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics ig = Graphics.FromImage(ibmp))
                        {
                            ig.Clear(Color.Transparent);
                            IconPainter.DrawSonyWisp500(ig, new RectangleF(0, 0, 48, 48), Color.FromArgb(255, 46, 109, 180));
                        }
                        for (int yy = 0; yy < 48; yy++)
                            for (int xx = 0; xx < 48; xx++)
                                if (ibmp.GetPixel(xx, yy).A > 32) spInk++;
                    }
                }
                catch { spInk = 0; }
                sb.AppendLine("[sony-icon] detect=" + spDetect + " ink=" + spInk + " ok=" + (spDetect && spInk >= 300));

                DeviceProfile bingProf = DeviceProfileStore.Shared.GetOrCreateBasic("某品牌测试耳机 Bing-900", DeviceKind.Headset);
                bool bingLink = false;
                if (bingProf != null)
                    for (int si = 0; si < bingProf.Sources.Count; si++)
                        if ((bingProf.Sources[si].Title ?? "").StartsWith("必应搜索", StringComparison.Ordinal)
                            && (bingProf.Sources[si].Url ?? "").IndexOf("bing.com/search", StringComparison.OrdinalIgnoreCase) >= 0) bingLink = true;
                sb.AppendLine("[bing] profile=" + (bingProf != null ? bingProf.DriverName : "null") + " link=" + bingLink + " ok=" + bingLink);

                byte vkPlay = MediaTransport.VirtualKey(MediaCommand.PlayPause);
                byte vkPrev = MediaTransport.VirtualKey(MediaCommand.Previous);
                byte vkNext = MediaTransport.VirtualKey(MediaCommand.Next);
                bool mediaMap = vkPlay == 0xB3 && vkPrev == 0xB1 && vkNext == 0xB0
                    && MediaTransport.CommandLabel(MediaCommand.PlayPause).Length > 0;
                sb.AppendLine("[sony-control] vk=" + vkPlay.ToString("X2") + "/" + vkPrev.ToString("X2") + "/" + vkNext.ToString("X2")
                    + " label=" + MediaTransport.CommandLabel(MediaCommand.PlayPause) + " ok=" + mediaMap);

                string pack = Path.Combine(Path.GetTempPath(), "ew_selftest_pack.ewdriver.json");
                try { if (File.Exists(pack)) File.Delete(pack); } catch { }
                string msg; int count;
                bool ok = DriverPackService.Export(pack, out msg, out count);
                sb.AppendLine("[pack] export ok=" + ok + " count=" + count + " msg=" + msg + " exists=" + File.Exists(pack) + " size=" + (File.Exists(pack) ? new FileInfo(pack).Length : 0));
                if (ok)
                {
                    string json = File.ReadAllText(pack);
                    sb.AppendLine("[pack] format=" + json.Contains("PeripheralBatteryDriverPack") + " hasMacros=" + json.Contains("MacrosJson") + " hasSony=" + json.Contains("Sony WH-1000XM5"));
                    string imsg; int merged;
                    bool iok = DriverPackService.Import(pack, out imsg, out merged);
                    sb.AppendLine("[pack] import ok=" + iok + " merged=" + merged + " msg=" + imsg);
                    string bad = Path.Combine(Path.GetTempPath(), "ew_selftest_bad.json");
                    File.WriteAllText(bad, "{\"hello\":1}");
                    string bmsg; int bmerged;
                    bool bok = DriverPackService.Import(bad, out bmsg, out bmerged);
                    sb.AppendLine("[pack] invalid import rejected=" + (!bok) + " msg=" + bmsg);
                    try { File.Delete(bad); } catch { }
                }

                // 连接弹窗与任务栏/主界面电量一致性：弹窗内容随状态即时刷新，设备休眠（Connected=false）时也不冻结在旧值
                AppState st = new AppState();
                st.EnableDemo(55, 53);
                string nmsg1, nmsg2, nmsg3; DeviceKind nk;
                st.TryGetLiveNoticeMessage("eweadn:x87", out nmsg1, out nk);
                st.SetEweadnNoticeStateForTest(56, true, true);
                st.TryGetLiveNoticeMessage("eweadn:x87", out nmsg2, out nk);
                st.SetEweadnNoticeStateForTest(56, false, false);
                st.TryGetLiveNoticeMessage("eweadn:x87", out nmsg3, out nk);
                sb.AppendLine("[notice] m53=" + (nmsg1 ?? "").Replace("\n", " | ") + " || m56=" + (nmsg2 ?? "").Replace("\n", " | ")
                    + " || asleep=" + (nmsg3 ?? "").Replace("\n", " | ")
                    + " || consistent=" + ((nmsg2 ?? "").Contains("56%") && (nmsg3 ?? "").Contains("56%") && !(nmsg3 ?? "").Contains("53%")));

                // 全局设备页面注册表（v18.5）：新增外设只需注册一条记录，主界面入口、点击路由、页面布局与展开/收起动画自动适配
                DevicePageRegistry pr = new DevicePageRegistry();
                DeviceState pdNew = new DeviceState();
                pdNew.Key = "oem:test-a"; pdNew.Name = "某品牌新外设 A1"; pdNew.Kind = DeviceKind.Mouse; pdNew.Connected = true;
                bool prBefore = pr.CanShowEntry(pdNew);
                pr.Register(new DevicePageRegistration
                {
                    Id = "oem-a1",
                    DisplayName = "A1 设备设置",
                    Match = delegate(DeviceState d) { return d != null && string.Equals(d.Key, "oem:test-a", StringComparison.Ordinal); },
                    CanShowEntry = delegate(DeviceState d) { return d != null && d.Connected; },
                    Create = delegate(AppState a, DeviceState d, int tab) { return new DevicePageSession(); }
                });
                DevicePageRegistration prFound = pr.Find(pdNew);
                bool prOperateOn = pr.CanOperate(pdNew);
                pdNew.Connected = false;
                bool prOffline = pr.CanShowEntry(pdNew);
                bool prOperateOff = pr.CanOperate(pdNew);
                pdNew.Connected = true;
                sb.AppendLine("[page-registry] before=" + prBefore + " after=" + pr.CanShowEntry(pdNew)
                    + " offline=" + prOffline + " matched=" + (prFound != null ? prFound.Id : "null")
                    + " count=" + pr.All.Count + " operate=" + prOperateOn + "/" + prOperateOff
                    + " global=" + (!prBefore && prFound != null && pr.CanShowEntry(pdNew) && !prOffline && prOperateOn && !prOperateOff));

                // v18.22：音频播放输出枚举 / 切换（仅对当前默认端点执行无变化切换，避免改变用户实际输出）
                List<AudioOutputDevice> outs = AudioEndpointSession.ListRenderDevices();
                string outNames = "";
                string defId = "", defName = "", defBt = "";
                for (int i = 0; i < outs.Count; i++)
                {
                    if (outNames.Length > 0) outNames += "; ";
                    outNames += (outs[i].IsDefault ? "*" : "") + outs[i].Name;
                    if (outs[i].IsDefault) { defId = outs[i].Id; defName = outs[i].Name; defBt = outs[i].BluetoothAddress; }
                }
                bool outListOk = outs.Count > 0 && defId.Length > 0;
                bool outSetOk = true;
                string outErr = "";
                if (defId.Length > 0) outSetOk = AudioEndpointSession.SetDefaultRenderDevice(defId, out outErr);
                string cachedName = AudioEndpointSession.GetDefaultRenderNameCached(10);
                bool outNameOk = string.Equals(cachedName, defName, StringComparison.OrdinalIgnoreCase);
                sb.AppendLine("[audio-output] count=" + outs.Count + " default=" + defName + " defaultBt=" + defBt + " setSame=" + outSetOk
                    + " err=" + outErr + " cachedMatch=" + outNameOk + " list=" + outNames
                    + " ok=" + (outListOk && outSetOk && outNameOk));

                // v18.22：显示数量 / 优先级 / 音频输出排序 / 折叠规则（状态栏与主界面共用）
                List<DeviceState> ruleList = new List<DeviceState>();
                DeviceState rdMouse = new DeviceState(); rdMouse.Key = "m1"; rdMouse.Name = "鼠标 A"; rdMouse.Kind = DeviceKind.Mouse; rdMouse.Connected = true;
                DeviceState rdJbl = new DeviceState(); rdJbl.Key = "s1"; rdJbl.Name = "JBL Flip 6"; rdJbl.Kind = DeviceKind.Speaker; rdJbl.Connected = true;
                DeviceState rdSony = new DeviceState(); rdSony.Key = "h1"; rdSony.Name = "索尼 WI-SP500"; rdSony.Kind = DeviceKind.Headset; rdSony.Connected = true;
                DeviceState rdAir = new DeviceState(); rdAir.Key = "h2"; rdAir.Name = "Apple AirPods Pro 2"; rdAir.Kind = DeviceKind.Headset; rdAir.Connected = false;
                DeviceState rdKb = new DeviceState(); rdKb.Key = "k1"; rdKb.Name = "前行者 X87 键盘"; rdKb.Kind = DeviceKind.Keyboard; rdKb.Connected = true;
                DeviceState rdMouse2 = new DeviceState(); rdMouse2.Key = "m2"; rdMouse2.Name = "华为 CD26 SE 鼠标"; rdMouse2.Kind = DeviceKind.Mouse; rdMouse2.Connected = true;
                ruleList.Add(rdMouse); ruleList.Add(rdJbl); ruleList.Add(rdSony); ruleList.Add(rdAir); ruleList.Add(rdKb); ruleList.Add(rdMouse2);
                AppConfig rcfg = new AppConfig();
                bool cfgDefaultOk = rcfg.StripMaxDevices == 0 && rcfg.MainMaxDevices == 0 && rcfg.PriorityDeviceKind == "auto" && string.IsNullOrEmpty(rcfg.PriorityDeviceKey);
                // 指定优先设备优先于优先类型
                rcfg.PriorityDeviceKind = "headset"; rcfg.PriorityDeviceKey = "m1";
                List<DeviceState> o1 = DeviceDisplayRules.OrderForDisplay(ruleList, rcfg, "耳机 (JBL Flip 6)");
                bool prioExactOk = o1.Count == 6 && o1[0].Key == "m1";
                // 优先类型（耳机）排最前，同类型保持原始顺序
                rcfg.PriorityDeviceKey = "";
                List<DeviceState> o2 = DeviceDisplayRules.OrderForDisplay(ruleList, rcfg, "耳机 (JBL Flip 6)");
                bool prioKindOk = o2.Count == 6 && o2[0].Kind == DeviceKind.Headset && o2[1].Kind == DeviceKind.Headset && o2[0].Key == "h1";
                // 自动模式优先当前 Windows 默认播放输出对应的设备
                AppConfig acfg = new AppConfig();
                List<DeviceState> o3 = DeviceDisplayRules.OrderForDisplay(ruleList, acfg, "耳机 (JBL Flip 6)");
                bool prioAutoOk = o3.Count == 6 && o3[0].Key == "s1";
                int hiddenN = 0;
                List<DeviceState> lim = DeviceDisplayRules.LimitForDisplay(o3, 3, out hiddenN);
                bool limitOk = lim.Count == 3 && hiddenN == 3;
                int hiddenNone = -1;
                List<DeviceState> limAll = DeviceDisplayRules.LimitForDisplay(o3, 0, out hiddenNone);
                bool limitAllOk = limAll.Count == 6 && hiddenNone == 0;
                string shortOut = DeviceDisplayRules.ShortOutputName("耳机 (JBL Flip 6)");
                string shortLong = DeviceDisplayRules.ShortOutputName("扬声器 (Realtek High Definition Audio)");
                bool fmtOk = DeviceDisplayRules.FormatCount(0) == "全部" && DeviceDisplayRules.FormatCount(3) == "3 台"
                    && shortOut == "JBL Flip 6" && shortLong.EndsWith("…") && shortLong.Length <= 12
                    && DeviceDisplayRules.NormalizeKind("headset") == "headset" && DeviceDisplayRules.NormalizeKind("bad") == "auto";
                bool audioMatchOk = DeviceDisplayRules.IsAudioOutputDevice(rdJbl, "耳机 (JBL Flip 6)")
                    && !DeviceDisplayRules.IsAudioOutputDevice(rdMouse, "耳机 (JBL Flip 6)");
                // v18.43.1：小度蓝牙端点名与局域网友好名不一致时仍识别为同一设备，供状态栏隐藏/移除联动
                DeviceState rdXiaodu = new DeviceState();
                rdXiaodu.Key = "xiaodu:test"; rdXiaodu.Name = "小度智能音箱2S-3783"; rdXiaodu.Kind = DeviceKind.Speaker; rdXiaodu.Connected = true;
                bool audioXiaoduOk = DeviceDisplayRules.IsAudioOutputDevice(rdXiaodu, "扬声器 (xiaodu-A8-3783)")
                    && DeviceDisplayRules.AudioOutputNameMatches("小度智能音箱2S-3783", "xiaodu-A8-3783")
                    && !DeviceDisplayRules.AudioOutputNameMatches("前行者 X87 键盘", "xiaodu-A8-3783");
                // v18.38.2：音频端点改名（relink脑机３型）时按蓝牙地址关联到规范名 AirPods 卡片，并参与音频输出优先排序
                AudioOutputDevice renamedOut = new AudioOutputDevice();
                renamedOut.Name = "耳机 (relink脑机３型)";
                renamedOut.BluetoothAddress = "30821694F7A8";
                DeviceState rdAirRenamed = new DeviceState();
                rdAirRenamed.Key = "btcon:30821694F7A8"; rdAirRenamed.Name = "Apple AirPods Pro 2 (Lightning)";
                rdAirRenamed.Kind = DeviceKind.Headset; rdAirRenamed.Connected = true;
                bool audioBtMatchOk = DeviceDisplayRules.IsAudioOutputDevice(rdAirRenamed, renamedOut)
                    && !DeviceDisplayRules.IsAudioOutputDevice(rdMouse, renamedOut)
                    && !DeviceDisplayRules.IsAudioOutputDevice(rdAir, renamedOut);
                List<DeviceState> btRuleList = new List<DeviceState>();
                btRuleList.Add(rdKb); btRuleList.Add(rdAirRenamed);
                List<DeviceState> o4 = DeviceDisplayRules.OrderForDisplay(btRuleList, new AppConfig(), renamedOut);
                bool audioBtOrderOk = o4.Count == 2 && o4[0].Key == rdAirRenamed.Key;
                bool audioBtOk = audioBtMatchOk && audioBtOrderOk;
                bool rulesOk = cfgDefaultOk && prioExactOk && prioKindOk && prioAutoOk && limitOk && limitAllOk && fmtOk && audioMatchOk && audioXiaoduOk && audioBtOk;
                sb.AppendLine("[display-rules] defaults=" + cfgDefaultOk + " exact=" + prioExactOk + " kind=" + prioKindOk
                    + " auto=" + prioAutoOk + " limit=" + lim.Count + "/" + hiddenN + " all=" + limAll.Count
                    + " short=" + shortOut + "|" + shortLong + " audioMatch=" + audioMatchOk + " audioXiaodu=" + audioXiaoduOk + " audioBt=" + audioBtOk + " ok=" + rulesOk);

                // v18.8：设备连接方式核查 —— 连接状态只认 BluetoothMonitor 的真实 fConnected，PnP 电池节点存在 ≠ 已连接
                List<BtDeviceInfo> btNow = BluetoothMonitor.Enumerate();
                string connAll = "";
                for (int i = 0; i < btNow.Count; i++)
                {
                    BtDeviceInfo bi = btNow[i];
                    if (connAll.Length > 0) connAll += "; ";
                    connAll += bi.Name + "[" + bi.AddressHex + "] " + (bi.Connected ? "已连接" : "未连接");
                }
                sb.AppendLine("[bt-conn] paired=" + btNow.Count + " | " + (connAll.Length == 0 ? "none" : connAll));
                List<WinBtBatteryDevice> wbNow = WindowsBluetoothBattery.Query();
                string connBat = "";
                for (int i = 0; i < wbNow.Count; i++)
                {
                    WinBtBatteryDevice wi = wbNow[i];
                    bool matched = false, connected = false;
                    for (int j = 0; j < btNow.Count; j++)
                    {
                        if (string.Equals(WindowsBluetoothBattery.NormalizeAddress(btNow[j].AddressHex), WindowsBluetoothBattery.NormalizeAddress(wi.AddressHex), StringComparison.OrdinalIgnoreCase)
                            || (WindowsBluetoothBattery.NormalizeAddress(btNow[j].AddressHex).Length == 0 && string.Equals(btNow[j].Name, wi.Name, StringComparison.OrdinalIgnoreCase)))
                        { matched = true; connected = btNow[j].Connected; break; }
                    }
                    if (connBat.Length > 0) connBat += "; ";
                    connBat += wi.Name + " " + wi.Percent + "% -> " + (matched ? (connected ? "已连接可用" : "已配对未连接(忽略缓存)") : "不在配对列表(忽略)");
                }
                sb.AppendLine("[bt-conn] winBtBattery: " + (connBat.Length == 0 ? "none" : connBat));
                string cd26SelAddr = "";
                for (int i = 0; i < wbNow.Count; i++) if ((wbNow[i].Name ?? "").IndexOf("CD26", StringComparison.OrdinalIgnoreCase) >= 0) cd26SelAddr = wbNow[i].AddressHex;
                List<HidDeviceInfo> hidNow = DeviceFinder.EnumerateHid();
                bool cd26RecvPresent = DeviceFinder.HasHuaweiReceiver(hidNow);
                bool cd26BleHid = cd26SelAddr.Length > 0 && DeviceFinder.IsBleHidConnected(cd26SelAddr);
                sb.AppendLine("[bt-conn] cd26se: 2.4G接收器厂商通道=" + cd26RecvPresent + " BLE-HID在线=" + cd26BleHid
                    + " => 实际连接方式=" + (cd26BleHid && !cd26RecvPresent ? "蓝牙" : (cd26BleHid && cd26RecvPresent ? "蓝牙/2.4G(需按通信判定)" : (cd26RecvPresent ? "2.4G 接收器（或蓝牙未连）" : "未连接")))
                    + "（当前 Windows 缓存电量仅在 BLE-HID 真实在线时采用）");

                // v18.44：任务栏透明引擎（自研内嵌 TAP 模块）随包文件、导出符号与配置默认值自检
                string tbEnsureErr;
                TaskbarEngine.EnsureEngineDll(out tbEnsureErr);
                string tbDllPath = TaskbarEngine.DllPath;
                bool tbDllExists = File.Exists(tbDllPath);
                long tbDllLen = 0;
                bool tbExportHook = false, tbExportCls = false;
                if (tbDllExists)
                {
                    try
                    {
                        FileInfo tbfi = new FileInfo(tbDllPath);
                        tbDllLen = tbfi.Length;
                        string tbAscii = System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(tbDllPath));
                        tbExportHook = tbAscii.IndexOf("ZweiTapHookProc", StringComparison.Ordinal) >= 0;
                        tbExportCls = tbAscii.IndexOf("DllGetClassObject", StringComparison.Ordinal) >= 0;
                    }
                    catch { }
                }
                TaskbarTransparencyConfig tbDef = new TaskbarTransparencyConfig();
                tbDef.EnsureDefaults();
                TaskbarStateSetting tbDesk = tbDef.Get("desktop");
                TaskbarStateSetting tbVis = tbDef.Get("visible");
                bool tbCfgOk = tbDef.States != null && tbDef.States.Count == 7
                    && TaskbarEngine.States.Length == 7 && TaskbarEngine.ModeKeys.Length == 5
                    && tbDesk != null && tbDesk.Mode == "acrylic" && tbDesk.Color == "#1C1C1CCC"
                    && tbVis != null && tbVis.Mode == "acrylic" && tbVis.Color == "#1C1C1CCC"
                    && tbDef.Get("maximized").Mode == "normal";
                // v18.44.2：旧配置迁移（桌面/有窗口全 Normal → Acrylic）与开启引擎时当前场景自动生效
                TaskbarTransparencyConfig tbMig = new TaskbarTransparencyConfig();
                tbMig.Enabled = true;
                tbMig.Get("desktop").Mode = "normal";
                tbMig.Get("visible").Mode = "normal";
                bool tbMigrated = TaskbarEngine.MigrateConfig(tbMig) && tbMig.PresetVersion == 2
                    && tbMig.Get("desktop").Mode == "acrylic" && tbMig.Get("visible").Mode == "acrylic"
                    && tbMig.Get("visible").Color == "#1C1C1CCC" && !TaskbarEngine.MigrateConfig(tbMig);
                // v18.68.5：Clear 的 100% 不透明旧配置应迁移为 0% 完全透明
                TaskbarTransparencyConfig tbClearMig = new TaskbarTransparencyConfig();
                tbClearMig.Enabled = true;
                tbClearMig.PresetVersion = 1;
                TaskbarStateSetting tbClearState = tbClearMig.Get("visible");
                tbClearState.Mode = "clear";
                tbClearState.Color = "#1C1C1CFF";
                bool tbClearOk = TaskbarEngine.MigrateConfig(tbClearMig) && tbClearMig.PresetVersion == 2
                    && tbClearState.Color == "#1C1C1C00" && !TaskbarEngine.MigrateConfig(tbClearMig);
                TaskbarTransparencyConfig tbEn = new TaskbarTransparencyConfig();
                tbEn.Enabled = true;
                for (int i = 0; i < tbEn.States.Count; i++) { tbEn.States[i].Mode = "normal"; tbEn.States[i].Color = "#00000000"; }
                TaskbarEngine.PrepareForEnable(tbEn);
                string tbActiveKey = "desktop";
                try { tbActiveKey = TaskbarEngine.DetectStateKey(); } catch { }
                bool tbEnableOk = TaskbarEngine.NormalizeMode(tbEn.Get(tbActiveKey).Mode) == "acrylic"
                    && TaskbarEngine.ColorAlphaPercent(tbEn.Get(tbActiveKey).Color) > 0;
                bool tbOk = tbDllExists && tbDllLen > 100000 && tbExportHook && tbExportCls && tbCfgOk && tbMigrated && tbClearOk && tbEnableOk;
                sb.AppendLine("[taskbar-engine] dll=" + tbDllExists + " bytes=" + tbDllLen + " exportHook=" + tbExportHook
                    + " exportCls=" + tbExportCls + " states=" + (tbDef.States != null ? tbDef.States.Count : 0)
                    + " blurSupported=" + TaskbarEngine.BlurSupported + " cfgDefaults=" + tbCfgOk
                    + " migrate=" + tbMigrated + " clearMigrate=" + tbClearOk + " enableActive=" + tbEnableOk + " ok=" + tbOk);

                // v18.44.6：桌面歌词任务栏播放状态检测（窗口识别 + SMTC 会话 + Core Audio 音频峰值探测）
                TaskbarMediaMonitor.EnsureStarted();
                System.Threading.Thread.Sleep(1200);
                TaskbarMediaSnapshot tms = TaskbarMediaMonitor.Snapshot;
                bool tmAudioFound = false;
                float tmAudioPeak = 0f;
                AudioActivityProbe.ProbeProcess("MoeKoe Music", out tmAudioFound, out tmAudioPeak);
                sb.AppendLine("[taskbar-media] lyricsOpen=" + tms.LyricsOpen + " app=" + tms.LyricsAppName
                    + " hasSession=" + tms.HasSession + " playing=" + tms.Playing
                    + " title=" + tms.Title + " artist=" + tms.Artist
                    + " posMs=" + tms.PositionMs + " durMs=" + tms.DurationMs);
                sb.AppendLine("[taskbar-media] audioProbe(proc=MoeKoe Music) sessionFound=" + tmAudioFound + " peak=" + tmAudioPeak.ToString("0.0000"));
                try
                {
                    LxMineMediaState lxst = LxMineBridge.ReadState();
                    sb.AppendLine("[taskbar-media] lxmineBridge " + (lxst == null
                        ? "null"
                        : ("found=" + lxst.Found + " playingKnown=" + lxst.PlayingKnown + " playing=" + lxst.Playing
                            + " title=" + lxst.Title + " artist=" + lxst.Artist
                            + " posMs=" + lxst.PositionMs + " durMs=" + lxst.DurationMs
                            + " fromAnnounce=" + lxst.FromAnnounce + " source=" + lxst.Source
                            + " id=" + lxst.SongId + " cover=" + lxst.CoverUrl)));
                    if (lxst != null && lxst.Found && lxst.FromAnnounce)
                    {
                        try
                        {
                            TaskbarLyricsLibrary.RequestLxMine(lxst.Source, lxst.SongId, lxst.Mid, lxst.Hash, lxst.NumericId,
                                lxst.CoverUrl, lxst.Title, lxst.Artist, lxst.DurationMs, "", false);
                            LyricsFetchState lxf = null;
                            for (int li = 0; li < 60; li++)
                            {
                                lxf = TaskbarLyricsLibrary.Current;
                                if (lxf != null && lxf.Status != "loading" && lxf.Status != "idle") break;
                                System.Threading.Thread.Sleep(150);
                            }
                            int lxLines = (lxf != null && lxf.Doc != null && lxf.Doc.Lines != null) ? lxf.Doc.Lines.Count : 0;
                            string lxCur = "";
                            if (lxf != null && lxf.Doc != null && lxLines > 0)
                            {
                                int lxi = lxf.Doc.FindIndex(lxst.PositionMs);
                                if (lxi >= 0) lxCur = lxf.Doc.Lines[lxi].Text;
                            }
                            sb.AppendLine("[taskbar-lyrics] lxmine status=" + (lxf != null ? lxf.Status : "null")
                                + " source=" + (lxf != null && lxf.Doc != null ? lxf.Doc.Source : "")
                                + " origin=" + (lxf != null && lxf.Doc != null ? lxf.Doc.Origin : "")
                                + " lines=" + lxLines + " cover=" + (lxf != null && !string.IsNullOrEmpty(lxf.CoverPath))
                                + " current=" + lxCur + " err=" + (lxf != null ? lxf.Error : ""));
                        }
                        catch (Exception lxoex) { sb.AppendLine("[taskbar-lyrics] lxmine exception=" + lxoex.Message); }
                    }
                }
                catch (Exception lxex) { sb.AppendLine("[taskbar-media] lxmineBridge exception=" + lxex.Message); }
                sb.AppendLine("[taskbar-media] lyricLine=" + TaskbarMediaMonitor.CurrentLyricLine);

                string lyricsSelfDetail = "";
                bool lyricsSelfOk = TaskbarLyricsLibrary.SelfTest(out lyricsSelfDetail);
                sb.AppendLine("[taskbar-lyrics] selftest=" + lyricsSelfOk + " detail=" + lyricsSelfDetail);
                string lxSelfDetail = "";
                bool lxSelfOk = TaskbarLyricsLibrary.SelfTestLx(out lxSelfDetail);
                sb.AppendLine("[taskbar-lyrics] lxselftest=" + lxSelfOk + " detail=" + lxSelfDetail);
                try
                {
                    TaskbarLyricsLibrary.Request("左手右手", "杨沛宜", 161840, "", true);
                    LyricsFetchState lfs = null;
                    for (int i = 0; i < 120; i++)
                    {
                        lfs = TaskbarLyricsLibrary.Current;
                        if (lfs != null && lfs.Status != "loading" && lfs.Status != "idle") break;
                        System.Threading.Thread.Sleep(150);
                    }
                    int onlineLines = (lfs != null && lfs.Doc != null && lfs.Doc.Lines != null) ? lfs.Doc.Lines.Count : 0;
                    string onlineSource = (lfs != null && lfs.Doc != null) ? lfs.Doc.Source : "";
                    bool onlineCover = lfs != null && !string.IsNullOrEmpty(lfs.CoverPath);
                    sb.AppendLine("[taskbar-lyrics] online status=" + (lfs != null ? lfs.Status : "null") + " source=" + onlineSource
                        + " lines=" + onlineLines + " cover=" + onlineCover + " err=" + (lfs != null ? lfs.Error : ""));
                }
                catch (Exception lex) { sb.AppendLine("[taskbar-lyrics] online exception=" + lex.Message); }

                int cleanCount = 0;
                string cleanMsg = DriverPackService.CleanUnusedData(null, out cleanCount);
                sb.AppendLine("[clean] without state -> " + cleanMsg);

                System.Threading.ManualResetEvent done = new System.Threading.ManualResetEvent(false);
                DriverUpdateResult ur = null;
                DriverPackService.CheckUpdatesAsync(delegate(DriverUpdateResult r) { ur = r; done.Set(); });
                done.WaitOne(20000);
                if (ur == null) sb.AppendLine("[update] timeout / no result");
                else sb.AppendLine("[update] ok=" + ur.Ok + " upToDate=" + ur.UpToDate + " local=" + ur.LocalVersion + " latest=" + ur.LatestVersion
                    + " headsetLocal=" + ur.HeadsetLocal + " headsetLatest=" + ur.HeadsetLatest + "\n[update] msg=" + ur.Message);

                // v18.62：缓存与垃圾清理只读扫描自检（不删除任何文件）
                try
                {
                    CleanupScanResult cs = CleanupService.Scan();
                    sb.AppendLine("[cleanup] categories=" + cs.Categories.Count + " files=" + cs.TotalFiles + " total=" + CleanupService.FormatBytes(cs.TotalBytes));
                    for (int ci = 0; ci < cs.Categories.Count; ci++)
                    {
                        CleanupCategory cc = cs.Categories[ci];
                        sb.AppendLine("[cleanup] " + cc.Key + " label=" + cc.Label + " files=" + cc.Files + " bytes=" + cc.Bytes + " (" + CleanupService.FormatBytes(cc.Bytes) + ")");
                    }
                }
                catch (Exception cex) { sb.AppendLine("[cleanup] exception=" + cex.Message); }

                // v18.63：插件市场只读自检（列出已装/仓库插件，并验证手动启动接口）
                try
                {
                    // 用独立宿主走一遍真实加载路径（加载 JBL 插件 DLL 并注册到临时设备页注册表）
                    ZwPluginHost mkHost = new ZwPluginHost();
                    mkHost.Pages = new DevicePageRegistry();
                    mkHost.Log = delegate(string line) { };
                    mkHost.RequestRefresh = delegate { };
                    PluginManager.Shared.Initialize(mkHost, null);
                    PluginManager.Shared.UpgradeInstalledFromRepo();
                    PluginManager.Shared.LoadInstalledAndRegister();
                    List<ZwPluginEntry> mkEntries = PluginManager.Shared.ListMarketEntries();
                    int mkInstalled = 0, mkRunning = 0;
                    System.Text.StringBuilder mkDesc = new System.Text.StringBuilder();
                    for (int mi = 0; mi < mkEntries.Count; mi++)
                    {
                        ZwPluginEntry me = mkEntries[mi];
                        if (me == null) continue;
                        string mid = (me.id ?? "").Trim();
                        bool mins = PluginManager.Shared.IsInstalled(mid);
                        bool mrun = PluginManager.Shared.IsPluginRunning(mid);
                        if (mins) mkInstalled++;
                        if (mrun) mkRunning++;
                        mkDesc.Append(mid).Append(":v").Append((me.version ?? "").Trim()).Append(":").Append(mins ? "installed" : "available").Append(":").Append(mrun ? "running" : "idle");
                        if (me.dependencies != null && me.dependencies.Length > 0)
                        {
                            for (int di = 0; di < me.dependencies.Length; di++)
                            {
                                ZwPluginDependency dep = me.dependencies[di];
                                if (dep == null) continue;
                                mkDesc.Append(":dep=").Append((dep.id ?? "").Trim()).Append("/").Append(CleanupService.FormatBytes(dep.downloadBytes));
                            }
                        }
                        mkDesc.Append(" ");
                    }
                    sb.AppendLine("[market] entries=" + mkEntries.Count + " installed=" + mkInstalled + " running=" + mkRunning + " list=" + mkDesc.ToString().Trim());
                    string actMsg = "";
                    bool actOk = PluginManager.Shared.Activate(PluginManager.JblPortablePluginId, out actMsg);
                    sb.AppendLine("[market] activate(jbl-portable) ok=" + actOk + " msg=" + actMsg);
                    // v18.67：小度品牌插件注册的设备设置页应能按 xiaodu:UDN 设备键匹配
                    DeviceState xdTestState = new DeviceState { Key = "xiaodu:selftest0001", Name = "xiaodu-A8-3783" };
                    DevicePageRegistration xdReg = mkHost.Pages.Find(xdTestState);
                    sb.AppendLine("[market] xiaodu pageOk=" + (xdReg != null && string.Equals(xdReg.Id, "xiaodu-brand", StringComparison.OrdinalIgnoreCase))
                        + " id=" + (xdReg != null ? xdReg.Id : "")
                        + " hint=" + (PluginManager.InstallHintForPlugin(PluginManager.XiaoduBrandPluginId).Length > 0 ? "ok" : "empty"));
                    string hintMarker = Path.Combine(Path.GetTempPath(), "zw_selftest_hint_marker.tmp");
                    bool hintLogic = false;
                    try
                    {
                        if (File.Exists(hintMarker)) File.Delete(hintMarker);
                        hintLogic = !BatteryAppContext.ShouldShowPluginInstallHint(true, mkEntries, hintMarker)
                            && !BatteryAppContext.ShouldShowPluginInstallHint(false, null, hintMarker)
                            && BatteryAppContext.ShouldShowPluginInstallHint(false, mkEntries, hintMarker);
                        File.WriteAllText(hintMarker, "seen");
                        hintLogic = hintLogic && !BatteryAppContext.ShouldShowPluginInstallHint(false, mkEntries, hintMarker);
                    }
                    catch { }
                    finally { try { if (File.Exists(hintMarker)) File.Delete(hintMarker); } catch { } }
                    bool hintNotice = BatteryAppContext.ShouldShowPluginInstallHint(
                        PluginManager.Shared.IsInstalled(PluginManager.XiaoduBrandPluginId), mkEntries,
                        Path.Combine(AppPaths.DataDir, "plugin-hint-xiaodu.seen"));
                    sb.AppendLine("[market] hintLogic=" + hintLogic + " hintNotice=" + hintNotice);

                    // v18.68：统一设备→插件自动匹配与资料/续航摘要修复自检
                    int kwCount = 0;
                    for (int ai = 0; ai < mkEntries.Count; ai++)
                        if (mkEntries[ai] != null && mkEntries[ai].keywords != null && mkEntries[ai].keywords.Length > 0) kwCount++;
                    string adJbl = PluginManager.PluginIdForDevice(new DeviceState { Name = "JBL Flip 6", Kind = DeviceKind.Speaker });
                    string adXiaodu = PluginManager.PluginIdForDevice(new DeviceState { Name = "xiaodu-A8-3783", Kind = DeviceKind.Speaker });
                    string adAirpods = PluginManager.PluginIdForDevice(new DeviceState { Name = "AirPods Pro", Kind = DeviceKind.Headset });
                    string adJblHeadset = PluginManager.PluginIdForDevice(new DeviceState { Name = "JBL Tune 510BT", Kind = DeviceKind.Headset });
                    string adSony = PluginManager.PluginIdForDevice(new DeviceState { Name = "索尼 WI-SP500", Kind = DeviceKind.Headset });
                    string adUnknown = PluginManager.PluginIdForDevice(new DeviceState { Name = "未知 USB 鼠标", Kind = DeviceKind.Mouse });
                    DeviceProfile sonyProf = DeviceProfileStore.Shared.GetOrCreateBasic("索尼 WI-SP500", DeviceKind.Headset);
                    string life = "";
                    if (sonyProf != null && sonyProf.Facts != null)
                        for (int fi = 0; fi < sonyProf.Facts.Count; fi++)
                            if (sonyProf.Facts[fi] != null && sonyProf.Facts[fi].Label == "续航时间") { life = sonyProf.Facts[fi].Value ?? ""; break; }
                    string compact = DeviceInfoForm.CompactLife(life);
                    sb.AppendLine("[adapt] keywords=" + kwCount
                        + " jbl=" + adJbl + " xiaodu=" + adXiaodu + " airpods=" + adAirpods
                        + " jblHeadset=" + (adJblHeadset.Length == 0 ? "none" : adJblHeadset)
                        + " sony=" + (adSony.Length == 0 ? "none" : adSony)
                        + " unknown=" + (adUnknown.Length == 0 ? "none" : adUnknown));
                    sb.AppendLine("[adapt] sonyFacts=" + (sonyProf != null && sonyProf.Facts != null ? sonyProf.Facts.Count : 0)
                        + " driver=" + (sonyProf != null ? sonyProf.DriverName : "")
                        + " lifeCompact=" + compact + " lifeFull=" + life);
                    // v1.0.1：通用 USB / 2.4G 耳机识别与适配资料自检（只读，不伪造电量）
                    DeviceProfile xibProf = AudioAdaptationCatalog.BuildProfile("XIBERIA K03S", DeviceKind.Headset, "USB / 2.4G 耳机");
                    XiberiaModel xibModel = XiberiaDevices.Identify("XIBERIA K03S", "10D6:4801");
                    xibProf = XiberiaDevices.EnrichProfile(xibProf, "XIBERIA K03S", "10D6:4801");
                    XiberiaModel xibSuper = XiberiaDevices.Identify("XIBERIA K03S 超竞版", "36F9:F016");
                    XiberiaModel xibWireless = XiberiaDevices.Identify("XIBERIA K03S 无线版 7.1", "");
                    XiberiaModel xibK06 = XiberiaDevices.Identify("XIBERIA K06S", "");
                    string xibFakeHtml = "<a href=\"https://files.xiberia.net:9443/d/data/alist-share/XIBERIA%20X%20HUB/XIBERIA%20HUB%20Setup%20v9.9.9.exe?sign=abc\">下载</a>"
                        + "<span>版本号：V9.9.9</span>";
                    string xibVer, xibErr;
                    string xibUrl = XiberiaDevices.ResolveXHubDownloadUrlFromHtml(xibFakeHtml, out xibVer, out xibErr);
                    bool xibParserOk = xibUrl.StartsWith("https://files.xiberia.net", StringComparison.OrdinalIgnoreCase)
                        && xibVer == "9.9.9";
                    bool xibBadHostRejected = string.IsNullOrEmpty(XiberiaDevices.ResolveXHubDownloadUrlFromHtml(
                        "<a href=\"https://evil.example.com/XIBERIA%20X%20HUB/XIBERIA%20HUB%20Setup.exe\">x</a>", out xibVer, out xibErr));
                    string xibCachedVer = "";
                    string xibCachedPath;
                    bool xibCached = XiberiaDevices.FindCachedXHubInstaller(out xibCachedPath, out xibCachedVer);
                    List<UsbAudioDeviceInfo> usbAudios = UsbAudioDeviceFinder.EnumeratePresent();
                    System.Text.StringBuilder usbNames = new System.Text.StringBuilder();
                    for (int ui = 0; ui < usbAudios.Count; ui++)
                    {
                        if (ui > 0) usbNames.Append("，");
                        usbNames.Append(usbAudios[ui].Name).Append("(").Append(usbAudios[ui].VidPid).Append(usbAudios[ui].HasCapture ? "，耳机" : "，音响").Append(")");
                    }
                    sb.AppendLine("[usbaudio] profileCategory=" + xibProf.Category + " brand=" + xibProf.Brand
                        + " driver=" + xibProf.DriverName + " facts=" + (xibProf.Facts != null ? xibProf.Facts.Count : 0)
                        + " present=" + usbAudios.Count + " devices=[" + usbNames + "]");
                    sb.AppendLine("[xiberia] model=" + (xibModel != null ? xibModel.Name : "null")
                        + " policy=" + (xibModel != null ? xibModel.Policy.ToString() : "")
                        + " hwid=" + (xibModel != null ? xibModel.HardwareIds : "")
                        + " profileDriver=" + (xibProf != null ? xibProf.DriverName : "")
                        + " profileFacts=" + (xibProf != null && xibProf.Facts != null ? xibProf.Facts.Count : 0)
                        + " superPolicy=" + (xibSuper != null ? xibSuper.Policy.ToString() : "null")
                        + " wirelessPolicy=" + (xibWireless != null ? xibWireless.Policy.ToString() : "null")
                        + " k06sPolicy=" + (xibK06 != null ? xibK06.Policy.ToString() : "null")
                        + " parser=" + xibParserOk + " rejectForeignHost=" + xibBadHostRejected
                        + " cachedInstaller=" + xibCached + ":" + xibCachedVer);
                    // v1.0.2：通用外接设备 PnP 发现自检（只读）
                    List<ExternalDeviceInfo> extDevs = ExternalDeviceFinder.EnumeratePresent();
                    System.Text.StringBuilder extNames = new System.Text.StringBuilder();
                    for (int ei = 0; ei < extDevs.Count; ei++)
                    {
                        if (ei > 0) extNames.Append("，");
                        extNames.Append(extDevs[ei].Name).Append("(").Append(extDevs[ei].VidPid).Append("，").Append(extDevs[ei].Category).Append(")");
                    }
                    sb.AppendLine("[external] present=" + extDevs.Count + " devices=[" + extNames + "]");
                    // 兼容目录 / 品牌入口 / HeadsetControl 桥接自检（不接触真实设备）
                    try
                    {
                        sb.AppendLine("[compat] portals=" + BrandAccessCatalog.Count + " models=" + CompatSupportCatalog.Shared.Count
                            + " ids=" + CompatSupportCatalog.Shared.IdCount + " from=" + CompatSupportCatalog.Shared.LoadedFrom);
                        OnlineLookupResult cmpWoot = OnlineDriverIndex.Shared.Lookup("373B:1088", "Wooting 80HE", DeviceKind.Keyboard);
                        sb.AppendLine("[compat] wooting portals=" + cmpWoot.Portals.Count + " compat=" + cmpWoot.Compat.Count
                            + " badge=" + cmpWoot.BadgeText + " url=" + (cmpWoot.Preferred.Count > 0 ? cmpWoot.Preferred[0].Url : ""));
                        OnlineLookupResult cmpEw = OnlineDriverIndex.Shared.Lookup("0C45:FEFE", "前行者 A5 无线游戏鼠标", DeviceKind.Mouse);
                        sb.AppendLine("[compat] eweadn portals=" + cmpEw.Portals.Count + " badge=" + cmpEw.BadgeText
                            + " portalUrl=" + (cmpEw.Portals.Count > 0 ? cmpEw.Portals[0].Url : ""));
                        OnlineLookupResult cmpLogi = OnlineDriverIndex.Shared.Lookup("046D:0A9F", "Logitech G535 LIGHTSPEED", DeviceKind.Headset);
                        sb.AppendLine("[compat] logitech-g535 portals=" + cmpLogi.Portals.Count + " compat=" + cmpLogi.Compat.Count
                            + " badge=" + cmpLogi.BadgeText + " portalUrl=" + (cmpLogi.Portals.Count > 0 ? cmpLogi.Portals[0].Url : ""));
                        CompatLookupResult cmpHc = CompatSupportCatalog.Shared.Lookup("046D:0A9F", "Logitech G535 LIGHTSPEED", DeviceKind.Headset);
                        sb.AppendLine("[compat] headsetcontrol-match=" + cmpHc.HasHeadsetControl + " exact=" + cmpHc.HasExactId
                            + " features=" + cmpHc.BestHeadsetControlFeatures());
                        DeviceProfile cmpProf = DeviceProfileStore.Shared.GetOrCreateBasic("Logitech G535 LIGHTSPEED", DeviceKind.Headset);
                        bool cmpChanged = CompatSupportCatalog.Shared.EnrichProfile(cmpProf, "046D:0A9F", "Logitech G535 LIGHTSPEED", DeviceKind.Headset);
                        bool cmpHasFact = false;
                        for (int cf = 0; cf < cmpProf.Facts.Count; cf++)
                            if (string.Equals(cmpProf.Facts[cf].Label, "同类软件兼容", StringComparison.OrdinalIgnoreCase)) cmpHasFact = true;
                        sb.AppendLine("[compat] profile changed=" + cmpChanged + " hasCompatFact=" + cmpHasFact + " facts=" + cmpProf.Facts.Count
                            + " driver=" + cmpProf.DriverName + " status=" + cmpProf.DriverStatus);
                        HeadsetControlBattery cmpBat = HeadsetControlBridge.QueryTestDevice(AppPaths.HeadsetControlExePath, 6000);
                        HeadsetControlBattery cmpBadBat;
                        string cmpBadErr;
                        bool cmpBadOk = HeadsetControlBridge.TryParseJson("{\"devices\":[{\"battery\":{\"status\":\"BATTERY_UNAVAILABLE\",\"level\":-1}}]}", out cmpBadBat, out cmpBadErr);
                        sb.AppendLine("[hsc] exe=" + File.Exists(AppPaths.HeadsetControlExePath) + " ok=" + cmpBat.Ok + " level=" + cmpBat.Level
                            + " voltage=" + cmpBat.VoltageMv + " device=" + cmpBat.DeviceName + " err=" + cmpBat.Error
                            + " unavailableRejected=" + (!cmpBadOk));
                    }
                    catch (Exception cex) { sb.AppendLine("[compat] exception=" + cex.Message); }
                }
                catch (Exception mex) { sb.AppendLine("[market] exception=" + mex.Message); }
                try
                {
                    string updDetail;
                    bool updOk = AppUpdater.SelfTest(out updDetail);
                    sb.AppendLine("[app-updater] " + updDetail + " ok=" + updOk);
                }
                catch (Exception uex) { sb.AppendLine("[app-updater] exception=" + uex.Message); }
            }
            catch (Exception ex)
            {
                sb.AppendLine("[exception] " + ex.GetType().FullName + ": " + ex.Message + "\n" + ex.StackTrace);
            }
            try { File.WriteAllText(logPath, sb.ToString()); } catch { }
        }
    }
}
