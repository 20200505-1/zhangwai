// v1.1.0：以 Windows GUI 子系统构建。由计划任务 / 掌外隐藏宿主启动时不分配任何控制台窗口；
// 状态查询等 CLI 仍可通过父进程重定向的标准输出管道返回 JSON（GUI 进程同样可写已继承的 stdout 句柄）。
#![cfg_attr(not(test), windows_subsystem = "windows")]

mod audio_ctl;
mod ble_reports;
mod ipc_server;
mod l2cap_mitm;
mod pcap;
mod pnp;
mod runtime;
mod usbip_server;
mod watchdog;
mod winusb_host;

use std::io::Write;
use std::sync::OnceLock;

/// 引擎日志（v1.0.1）：提权/隐藏控制台启动时 stderr 不可见，掌外靠这份日志给出真实失败原因。
static ENGINE_LOG: OnceLock<Mutex<std::fs::File>> = OnceLock::new();

pub(crate) fn write_engine_log(line: &str) {
    if let Some(lock) = ENGINE_LOG.get() {
        if let Ok(mut f) = lock.lock() {
            let dur = std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap_or_default();
            let _ = writeln!(f, "[{}.{:03}] {}", dur.as_secs(), dur.subsec_millis(), line);
            let _ = f.flush();
        }
    }
}

fn init_engine_log() {
    let base = std::env::var_os("ProgramData")
        .map(PathBuf::from)
        .unwrap_or_else(|| PathBuf::from(r"C:\ProgramData"));
    let dir = base.join("ZW-AirPods");
    let _ = std::fs::create_dir_all(&dir);
    let path = dir.join("engine.log");
    if let Ok(meta) = std::fs::metadata(&path) {
        if meta.len() > 1024 * 1024 {
            let _ = std::fs::remove_file(&path);
        }
    }
    if let Ok(file) = std::fs::OpenOptions::new()
        .create(true)
        .append(true)
        .open(&path)
    {
        let _ = ENGINE_LOG.set(Mutex::new(file));
        write_engine_log(&format!(
            "=== zw-airpods-engine v{} start args={:?} ===",
            env!("CARGO_PKG_VERSION"),
            std::env::args().skip(1).collect::<Vec<_>>()
        ));
    }
}

/// v1.0.1：安全输出宏。掌外退出/崩溃后 stdout 管道会断开，旧代码直接用 println!/eprintln!，
/// 管道写入失败会 panic（release 为 abort），引擎来不及还原蓝牙驱动就把适配器留在 WinUSB。
/// 所有模块统一改用这两个宏：写失败直接忽略，并在后台线程持续写日志文件。
#[macro_export]
macro_rules! sp {
    ($($arg:tt)*) => {{
        use std::io::Write as _;
        let mut out = std::io::stdout();
        let _ = writeln!(out, $($arg)*);
        let _ = out.flush();
    }};
}
#[macro_export]
macro_rules! se {
    ($($arg:tt)*) => {{
        use std::io::Write as _;
        let mut err = std::io::stderr();
        let _ = writeln!(err, $($arg)*);
        let _ = err.flush();
    }};
}

macro_rules! ilog {
    ($($arg:tt)*) => {{
        let line = format!($($arg)*);
        crate::sp!("{line}");
        crate::write_engine_log(&line);
    }};
}
macro_rules! elog {
    ($($arg:tt)*) => {{
        let line = format!($($arg)*);
        crate::se!("{line}");
        crate::write_engine_log(&line);
    }};
}

use crate::ipc_server::{IpcInboundCmd, IpcServer};
use crate::l2cap_mitm::L2capMitm;
use crate::pcap::PcapNgWriter;
use crate::usbip_server::{AapTxWaker, UsbipEpochOutcome};
use crate::watchdog::{
    DetectedUsbBtAdapter, bind_adapter_to_inbox_winusb, clear_watchdog_strikes, detach_usbip_all,
    disable_virtual_bt_selective_suspend, discover_usb_bt_adapter, find_usbip_exe, load_backup,
    probe_inbox_winusb_driver_nodes, record_watchdog_strike_or_trip,
    restore_original_bluetooth_driver,
};
use crate::winusb_host::WinUsbHost;
use airpods_protocol::ServiceToClient;
use crate::pnp::{discover_paired_airpods, discover_paired_airpods_for};
use std::path::PathBuf;
use std::process::Command;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::thread;
use std::time::Duration;
use windows::Win32::Foundation::BOOL;
use windows::Win32::System::Console::SetConsoleCtrlHandler;

static GLOBAL_RUNNING: AtomicBool = AtomicBool::new(true);

extern "system" fn ctrl_c_handler(_ctrl_type: u32) -> BOOL {
    elog!("\n[watchdog] Ctrl+C received — detaching USB/IP and shutting down cleanly...");
    GLOBAL_RUNNING.store(false, Ordering::SeqCst);
    BOOL(1)
}

fn print_usage() {
    ilog!(
        "zw-airpods-engine v{} — 掌外 ZhangwaiHub 自研 AirPods 直连引擎（WinUSB + usbip-win2 + L2CAP 0x1001 AAP）\n\
         \n\
         USAGE:\n\
           zw-airpods-engine --run-console [--auto-takeover] [--parent-pid PID] [--pcap F] [--target-addr HEX]\n\
                                                                        Start direct engine (Ctrl+C restores BT cleanly)\n\
           zw-airpods-engine --task-start                                 Started by ZhangwaiHub on-demand task (reads airpods-start.request)\n\
           zw-airpods-engine --status [--target-addr HEX]                 Read-only check of BT adapter, AirPods, usbip-win2 & backup\n\
           zw-airpods-engine --status-json [--target-addr HEX]            Machine-readable status for ZhangwaiHub UI\n\
           zw-airpods-engine --selftest                                   Protocol & hex roundtrip self-check\n\
           zw-airpods-engine --reconnect-audio [--target-addr HEX]        Ask Windows Bluetooth to reconnect paired AirPods A2DP (address-matched, rename-safe)\n\
           zw-airpods-engine --disconnect-audio [--target-addr HEX]       Ask Windows Bluetooth to disconnect AirPods A2DP (address-matched)\n\
           zw-airpods-engine --bind-winusb                                Switch BT adapter to inbox Microsoft winusb.inf (Admin)\n\
           zw-airpods-engine --restore-bluetooth                          Emergency restore of native Bluetooth driver (Admin)\n\
         \n\
         SAFETY:\n\
           - 掌外按需启动本引擎，不注册 Windows 服务，不安装任何常驻桥接服务。\n\
           - Uses scoped USB/IP detach for the local AirPods proxy only.\n\
           - Uses Microsoft-signed usbip-win2 + built-in WinUSB (NO Test Mode, Secure Boot stays ON).\n\
           - 3-strike Watchdog: 3 unclean exits in 10 min automatically restores native Bluetooth driver.\n\
           - Only intercepts the paired AirPods ACL handle + private CID 0x7F01; Xbox gamepads, mice,\n\
             keyboards and A2DP stereo pass through byte-for-byte untouched.",
        env!("CARGO_PKG_VERSION")
    );
}

fn is_elevated() -> bool {
    use windows::Win32::Foundation::{CloseHandle, HANDLE};
    use windows::Win32::Security::{
        GetTokenInformation, TOKEN_ELEVATION, TOKEN_QUERY, TokenElevation,
    };
    use windows::Win32::System::Threading::{GetCurrentProcess, OpenProcessToken};
    unsafe {
        let mut token = HANDLE::default();
        if OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &mut token).is_err() {
            return false;
        }
        let mut elevation = TOKEN_ELEVATION::default();
        let mut len = 0u32;
        let ok = GetTokenInformation(
            token,
            TokenElevation,
            Some(&mut elevation as *mut _ as *mut _),
            std::mem::size_of::<TOKEN_ELEVATION>() as u32,
            &mut len,
        )
        .is_ok();
        let _ = CloseHandle(token);
        ok && elevation.TokenIsElevated != 0
    }
}

fn engine_mutex_exists() -> bool {
    use windows::Win32::Foundation::CloseHandle;
    use windows::Win32::System::Threading::{OpenMutexW, SYNCHRONIZATION_ACCESS_RIGHTS};
    use windows::core::w;
    unsafe {
        match OpenMutexW(SYNCHRONIZATION_ACCESS_RIGHTS(0x0010_0000), false, w!("Global\\ZWAirPodsEngine")) {
            Ok(h) => {
                let _ = CloseHandle(h);
                true
            }
            Err(_) => false,
        }
    }
}

fn print_status_json(target_addr: Option<u64>) {
    let adapter = discover_usb_bt_adapter();
    let target_requested = target_addr.is_some();
    let mut target_found = !target_requested;
    let mut airpods = discover_paired_airpods_for(target_addr);
    if target_requested && airpods.is_none() {
        // 目标地址可能只是因为耳机在盒内暂时不在 PnP 列表里：回退到自动选择；
        // 若回退结果恰好就是目标地址（常见：已配对但当前未连接），仍然算选中了目标。
        airpods = discover_paired_airpods();
    }
    if let (Some(t), Some(p)) = (target_addr, airpods.as_ref()) {
        target_found = p.bt_address == t;
    }
    let usbip = find_usbip_exe();
    let backup = load_backup().is_ok();
    let mut takeover_ok = false;
    let mut takeover_reason = String::new();
    if let Some(ref a) = adapter {
        match watchdog::check_takeover(&a.instance_id) {
            Ok(()) => takeover_ok = true,
            Err(e) => takeover_reason = e,
        }
    }
    let obj = serde_json::json!({
        "version": env!("CARGO_PKG_VERSION"),
        "elevated": is_elevated(),
        "engine_running": engine_mutex_exists(),
        "pipe": "\\\\.\\pipe\\zw-airpods-v1",
        "target_found": target_found,
        "adapter": adapter.as_ref().map(|a| serde_json::json!({
            "name": a.friendly_name,
            "instance_id": a.instance_id,
            "hardware_id": a.hardware_id,
            "service": a.current_service,
        })),
        "takeover_allowed": takeover_ok,
        "takeover_reason": takeover_reason,
        "airpods": airpods.as_ref().map(|p| serde_json::json!({
            "name": p.name,
            "product_id": p.product_id,
            "connected": p.classic_connected,
            "aap_sdp": p.aap_service_present,
            "bt_address": format!("{:012X}", p.bt_address),
        })),
        "usbip_exe": usbip.map(|p| p.to_string_lossy().to_string()),
        "has_backup": backup,
    });
    ilog!("{}", serde_json::to_string(&obj).unwrap_or_else(|_| "{}".into()));
}

fn run_selftest() -> bool {
    use airpods_protocol::{decode_hex, encode_hex_compact};
    let raw = [0x04u8, 0x00, 0x04, 0x00, 0x09, 0x00, 0x0D, 0x02, 0x00, 0x00, 0x00];
    let hex = encode_hex_compact(&raw);
    let ok_hex = decode_hex(&hex).as_deref() == Some(raw.as_slice());
    let ok_bad = decode_hex("0").is_none();
    let admin = is_elevated();
    ilog!("[engine] hex_roundtrip={ok_hex} bad_hex_rejected={ok_bad} elevated={admin} pipe=\\\\.\\pipe\\zw-airpods-v1");
    ok_hex && ok_bad
}

fn stop_request_path() -> PathBuf {
    if let Some(base) = std::env::var_os("LOCALAPPDATA") {
        return PathBuf::from(base).join("ZhangwaiHub").join("airpods-stop.request");
    }
    PathBuf::from(r"C:\ProgramData\ZW-AirPods\airpods-stop.request")
}

fn start_request_path() -> PathBuf {
    if let Some(base) = std::env::var_os("LOCALAPPDATA") {
        return PathBuf::from(base).join("ZhangwaiHub").join("airpods-start.request");
    }
    PathBuf::from(r"C:\ProgramData\ZW-AirPods\airpods-start.request")
}

/// v18.33：免重复 UAC 的按需计划任务启动引擎（--task-start）时，从 request 文件读取
/// 目标耳机地址与宿主（掌外）PID；任务本身不带参数、无登录触发器，只在用户点击启用时运行。
fn parse_task_start_request(text: &str) -> (Option<u64>, Option<u32>) {
    let mut target = None;
    let mut parent = None;
    for line in text.lines() {
        let line = line.trim();
        if let Some(v) = line.strip_prefix("target=") {
            let hex = v.trim().trim_start_matches("0x").trim_start_matches("0X");
            if !hex.is_empty() {
                target = u64::from_str_radix(hex, 16).ok();
            }
        } else if let Some(v) = line.strip_prefix("parent=") {
            parent = v.trim().parse::<u32>().ok();
        }
    }
    (target, parent)
}

fn consume_task_start_request() -> (Option<u64>, Option<u32>) {
    let path = start_request_path();
    let text = std::fs::read_to_string(&path).unwrap_or_default();
    let _ = std::fs::remove_file(&path);
    parse_task_start_request(&text)
}

fn spawn_stop_file_watcher() {
    let path = stop_request_path();
    let _ = std::fs::remove_file(&path);
    thread::spawn(move || {
        while GLOBAL_RUNNING.load(Ordering::Relaxed) {
            if path.exists() {
                let _ = std::fs::remove_file(&path);
                elog!("[watchdog] 收到掌外停止请求 — 正在还原蓝牙驱动...");
                GLOBAL_RUNNING.store(false, Ordering::SeqCst);
                break;
            }
            thread::sleep(Duration::from_millis(200));
        }
    });
}

fn spawn_parent_watchdog(pid: u32) {
    use windows::Win32::Foundation::CloseHandle;
    use windows::Win32::System::Threading::{
        OpenProcess, PROCESS_ACCESS_RIGHTS, WaitForSingleObject,
    };
    unsafe {
        match OpenProcess(PROCESS_ACCESS_RIGHTS(0x0010_0000), false, pid) {
            Ok(handle) => {
                let raw_handle = handle.0 as usize;
                thread::spawn(move || {
                    let handle = windows::Win32::Foundation::HANDLE(raw_handle as *mut std::ffi::c_void);
                    let _ = WaitForSingleObject(handle, u32::MAX);
                    let _ = CloseHandle(handle);
                    elog!("[watchdog] 宿主进程 {pid} 已退出 — 正在停止引擎并还原蓝牙驱动...");
                    GLOBAL_RUNNING.store(false, Ordering::SeqCst);
                });
            }
            Err(_) => {
                elog!("[watchdog] 未能监视宿主进程 {pid}，引擎将按 Ctrl+C/独立模式运行");
            }
        }
    }
}

fn print_status(target_addr: Option<u64>) {
    ilog!("=== 掌外 AirPods 直连引擎状态 ===");
    ilog!("  Elevated       : {}", is_elevated());
    match discover_usb_bt_adapter() {
        Some(a) => {
            if let Err(reason) = watchdog::check_takeover(&a.instance_id) {
                ilog!("  Tier 1 disabled: {reason}");
            }
            ilog!("  USB BT Adapter : {}", a.friendly_name);
            ilog!("  InstanceId     : {}", a.instance_id);
            ilog!("  HardwareId     : {}", a.hardware_id);
            ilog!("  Active Service : {}", a.current_service);
            ilog!(
                "  Active INF     : {} ({})",
                a.current_inf, a.current_provider
            );
        }
        None => ilog!("  USB BT Adapter : NOT FOUND"),
    }

    match discover_paired_airpods_for(target_addr) {
        Some(p) => {
            ilog!("  Paired AirPods : {}", p.name);
            ilog!(
                "  Product ID     : 0x{:04X} | AAP Server SDP: {} | Connected: {}",
                p.product_id.unwrap_or(0),
                p.aap_service_present,
                p.classic_connected
            );
        }
        None => ilog!("  Paired AirPods : NOT FOUND"),
    }

    match find_usbip_exe() {
        Some(exe) => ilog!("  usbip-win2 CLI : {}", exe.display()),
        None => ilog!(
            "  usbip-win2 CLI : NOT INSTALLED (install via: winget install --id vadimgrn.usbip-win2)"
        ),
    }

    match load_backup() {
        Ok(b) => ilog!(
            "  Driver Backup  : {} (orig INF={}, active strikes={})",
            b.instance_id,
            b.original_inf,
            b.crash_timestamps.len()
        ),
        Err(_) => {
            ilog!("  Driver Backup  : none yet (created automatically before first takeover)")
        }
    }
}

const MAX_SUPERVISOR_FAILURES: usize = 3;
const HEALTHY_SESSION_MIN: Duration = Duration::from_secs(5);

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum SupervisorDecision {
    ShutdownClean,
    Reconnect { consecutive_failures: usize },
    AbortRollback,
}

fn evaluate_epoch_outcome(
    running: bool,
    outcome: UsbipEpochOutcome,
    attach_ok: bool,
    prev_failures: usize,
) -> SupervisorDecision {
    if !running || outcome == UsbipEpochOutcome::Stopped {
        return SupervisorDecision::ShutdownClean;
    }
    let was_healthy = attach_ok
        && matches!(
            outcome,
            UsbipEpochOutcome::Detached {
                had_import: true,
                session_duration,
                ..
            } if session_duration >= HEALTHY_SESSION_MIN
        );
    if was_healthy {
        // Normal Modern Standby (S0ix) or USB port reset after a healthy session:
        // recover in-process with 0 strikes burned!
        return SupervisorDecision::Reconnect {
            consecutive_failures: 0,
        };
    }
    let next = prev_failures + 1;
    if next >= MAX_SUPERVISOR_FAILURES {
        SupervisorDecision::AbortRollback
    } else {
        SupervisorDecision::Reconnect {
            consecutive_failures: next,
        }
    }
}

fn sleep_interruptible(total: Duration, running: &AtomicBool) {
    let deadline = std::time::Instant::now() + total;
    while running.load(Ordering::Relaxed) {
        let now = std::time::Instant::now();
        if now >= deadline {
            break;
        }
        thread::sleep((deadline - now).min(Duration::from_millis(50)));
    }
}

/// Polls up to 6 seconds on S0ix resume / USB port reset for Windows xHCI to re-enumerate
/// the physical Bluetooth USB device before opening a fresh `WinUsbHost` handle.
fn open_winusb_with_reenum_grace(
    expected_instance_id: &str,
    first_epoch: bool,
    running: &AtomicBool,
) -> Result<(Arc<WinUsbHost>, DetectedUsbBtAdapter), String> {
    let attempts = if first_epoch { 2 } else { 12 };
    let mut last_err = String::from("WinUSB adapter not ready");

    for attempt in 0..attempts {
        if !running.load(Ordering::Relaxed) {
            return Err("Service stopping".into());
        }
        if let Some(cur) = discover_usb_bt_adapter() {
            let target_id = if cur.instance_id.eq_ignore_ascii_case(expected_instance_id) {
                &cur.instance_id
            } else {
                expected_instance_id
            };
            match WinUsbHost::open_by_instance_id(target_id) {
                Ok(host) => return Ok((Arc::new(host), cur)),
                Err(e) => last_err = e,
            }
        } else {
            last_err = format!(
                "Physical Bluetooth USB adapter ({expected_instance_id}) not enumerated yet"
            );
        }
        if attempt + 1 < attempts {
            sleep_interruptible(Duration::from_millis(500), running);
        }
    }
    Err(last_err)
}

fn run_console(pcap_path: Option<PathBuf>, auto_takeover: bool, target_addr: Option<u64>) -> Result<(), String> {
    unsafe {
        let _ = SetConsoleCtrlHandler(Some(ctrl_c_handler), true);
    }

    // Panic fail-safe: always detach USB/IP and restore the native Bluetooth driver if anything panics.
    // v1.1.0：旧实现只卸载 USB/IP，panic=abort 时适配器会留在 WinUSB 直到下次启动掌外才修复。
    std::panic::set_hook(Box::new(|info| {
        elog!("[watchdog] PANIC: {info} — detaching USB/IP and restoring native Bluetooth...");
        detach_usbip_all();
        std::thread::sleep(Duration::from_millis(200));
        match restore_original_bluetooth_driver() {
            Ok(msg) => elog!("[watchdog] PANIC restore: {msg}"),
            Err(err) => elog!("[watchdog] PANIC restore error: {err}"),
        }
    }));

    let mut adapter = discover_usb_bt_adapter()
        .ok_or_else(|| "No USB Bluetooth adapter found (USB\\VID_...&PID_...)".to_string())?;
    watchdog::check_takeover(&adapter.instance_id)?;
    let airpods = discover_paired_airpods_for(target_addr)
        .or_else(|| {
            if target_addr.is_some() {
                ilog!("[warn] target AirPods not found; falling back to auto selection");
                discover_paired_airpods()
            } else {
                None
            }
        })
        .ok_or_else(|| "No paired Apple AirPods found in Windows Bluetooth".to_string())?;
    *crate::pnp::SERVICE_CONTAINER.lock().unwrap() = airpods.container;
    let usbip_exe = find_usbip_exe().ok_or_else(|| {
        "usbip-win2 is not installed. Run: winget install --id vadimgrn.usbip-win2".to_string()
    })?;

    ilog!(
        "Target adapter : {} ({}, service={})",
        adapter.friendly_name, adapter.instance_id, adapter.current_service
    );
    ilog!(
        "Target AirPods : {} (PID 0x{:04X}, addr {:012X}, connected {})",
        airpods.name,
        airpods.product_id.unwrap_or(0),
        airpods.bt_address,
        airpods.classic_connected
    );

    // Fail before driver takeover if the capture cannot be created.
    let pcap_writer = match pcap_path {
        Some(p) => {
            ilog!("PCAPNG logging : {}", p.display());
            Some(PcapNgWriter::create(&p).map_err(|e| format!("PCAPNG create failed: {e}"))?)
        }
        None => None,
    };
    let mut switched_driver = false;
    if !adapter.current_service.eq_ignore_ascii_case("WINUSB") {
        if auto_takeover {
            ilog!("Binding adapter to Microsoft inbox winusb.inf (Secure Boot stays ON)...");
            let msg = bind_adapter_to_inbox_winusb(&adapter)?;
            ilog!("{msg}");
            switched_driver = true;
            // Give PnP a brief moment to enable the WinUSB device interface
            thread::sleep(Duration::from_millis(800));
            if let Some(refreshed) = discover_usb_bt_adapter() {
                adapter = refreshed;
            }
        } else {
            let _backup = record_watchdog_strike_or_trip(&adapter)?;
            return Err(format!(
                "Adapter {} is currently bound to '{}' (not WinUSB yet).\n\
                 Run scripts\\run-aap-proxy.ps1 as Administrator (uses --auto-takeover),\n\
                 or pass --auto-takeover directly. To revert at any time: --restore-bluetooth",
                adapter.instance_id, adapter.current_service
            ));
        }
    } else {
        let _backup = record_watchdog_strike_or_trip(&adapter)?;
    }

    let pcap = Arc::new(Mutex::new(pcap_writer));
    let mitm = Arc::new(Mutex::new(L2capMitm::new(airpods.bt_address)));
    let aap_waker = Arc::new(AapTxWaker::default());
    let (ipc_raw, ipc_cmds) = IpcServer::start();
    let ipc = Arc::new(ipc_raw);

    let running = Arc::new(AtomicBool::new(true));

    // Mirror Ctrl+C static flag into `running`
    let run_watch = Arc::clone(&running);
    let _ = thread::spawn(move || {
        while run_watch.load(Ordering::Relaxed) {
            if !GLOBAL_RUNNING.load(Ordering::Relaxed) {
                run_watch.store(false, Ordering::SeqCst);
                break;
            }
            thread::sleep(Duration::from_millis(50));
        }
    });

    // IPC inbound command dispatcher (routes ANC/Adaptive/Safe Mode clicks from airpods.exe)
    let mitm_cmd = Arc::clone(&mitm);
    let waker_cmd = Arc::clone(&aap_waker);
    let ipc_cmd = Arc::clone(&ipc);
    let run_cmd = Arc::clone(&running);
    let _ = thread::spawn(move || {
        while run_cmd.load(Ordering::Relaxed) {
            match ipc_cmds.recv_timeout(Duration::from_millis(100)) {
                Ok(IpcInboundCmd::SendAap(bytes)) => {
                    let mut queued = false;
                    if let Ok(mut m) = mitm_cmd.lock() {
                        match m.queue_aap_payload(&bytes) {
                            Ok(()) => queued = true,
                            Err(err) => {
                                ipc_cmd.broadcast_status(ServiceToClient::Status {
                                    container: *crate::pnp::SERVICE_CONTAINER
                                        .lock()
                                        .unwrap(),
                                    ble_proximity: true,
                                    le_scan_enabled: m.le_scan_enabled(),
                                    last_disconnect_reason: m.last_disconnect_reason(),
                                    aap_connected: m.is_aap_open(),
                                    adapter_taken: true,
                                    safe_mode: m.is_safe_mode(),
                                    acl_handle: m.acl_handle(),
                                    packets_rx: m.packets_rx,
                                    packets_tx: m.packets_tx,
                                    last_error: Some(err.to_string()),
                                });
                            }
                        }
                    }
                    if queued {
                        waker_cmd.notify();
                    }
                }
                Ok(IpcInboundCmd::SetSafeMode(enabled)) => {
                    if let Ok(mut m) = mitm_cmd.lock() {
                        m.set_safe_mode(enabled);
                        ipc_cmd.broadcast_status(ServiceToClient::Status {
                            container: *crate::pnp::SERVICE_CONTAINER.lock().unwrap(),
                            ble_proximity: true,
                            le_scan_enabled: m.le_scan_enabled(),
                            last_disconnect_reason: m.last_disconnect_reason(),
                            aap_connected: m.is_aap_open(),
                            adapter_taken: true,
                            safe_mode: m.is_safe_mode(),
                            acl_handle: m.acl_handle(),
                            packets_rx: m.packets_rx,
                            packets_tx: m.packets_tx,
                            last_error: None,
                        });
                    }
                    waker_cmd.notify();
                }
                Err(std::sync::mpsc::RecvTimeoutError::Timeout) => {}
                Err(std::sync::mpsc::RecvTimeoutError::Disconnected) => break,
            }
        }
    });

    let expected_instance_id = adapter.instance_id.clone();
    let mut first_epoch = true;
    let mut consecutive_failures = 0usize;
    let mut fatal_err: Option<String> = None;

    while running.load(Ordering::Relaxed) {
        if !first_epoch {
            detach_usbip_all();
        }

        let (usb, refreshed_adapter) =
            match open_winusb_with_reenum_grace(&expected_instance_id, first_epoch, &running) {
                Ok(pair) => pair,
                Err(err) => {
                    if !running.load(Ordering::Relaxed) {
                        break;
                    }
                    if first_epoch {
                        elog!(
                            "[watchdog] Initial WinUSB open failed ({err}) — restoring native Bluetooth..."
                        );
                        fatal_err = Some(err);
                        break;
                    }
                    consecutive_failures += 1;
                    elog!(
                        "[watchdog] WinUSB reopen failure {consecutive_failures}/{MAX_SUPERVISOR_FAILURES}: {err}"
                    );
                    if consecutive_failures >= MAX_SUPERVISOR_FAILURES {
                        let _ = record_watchdog_strike_or_trip(&adapter);
                        fatal_err = Some(format!(
                            "WinUSB recovery failed {consecutive_failures}x after S0ix/USB reset: {err}"
                        ));
                        break;
                    }
                    sleep_interruptible(Duration::from_millis(1500), &running);
                    continue;
                }
            };
        adapter = refreshed_adapter;

        if first_epoch {
            ilog!(
                "WinUSB opened  : VID=0x{:04X} PID=0x{:04X} EP_INT=0x{:02X} EP_IN=0x{:02X} EP_OUT=0x{:02X}",
                usb.meta.vendor_id,
                usb.meta.product_id,
                usb.meta.interrupt_in_ep,
                usb.meta.bulk_in_ep,
                usb.meta.bulk_out_ep
            );
        } else {
            ilog!(
                "[watchdog] WinUSB reopened cleanly (VID=0x{:04X} PID=0x{:04X}) — re-attaching usbip-win2...",
                usb.meta.vendor_id, usb.meta.product_id
            );
        }

        if let Ok(mut m) = mitm.lock() {
            m.reset_link();
        }

        // Clear any stale USB Selective Suspend flags on the virtual usbip-win2 BT instance so
        // bthusb.sys stays 100% awake for instant Mac-style incoming AirPods case-open connections!
        disable_virtual_bt_selective_suspend(
            usb.meta.vendor_id,
            usb.meta.product_id,
            &adapter.instance_id,
        );

        let listener = match usbip_server::bind_usbip_listener() {
            Ok(l) => l,
            Err(err) => {
                fatal_err = Some(err);
                break;
            }
        };
        runtime::begin_epoch();
        let epoch_abort = Arc::new(AtomicBool::new(false));
        let init_timed_out = Arc::new(AtomicBool::new(false));
        let init_timeout = Arc::clone(&init_timed_out);
        let abort_attach = Arc::clone(&epoch_abort);
        let usbip_attach = usbip_exe.clone();
        let run_attach = Arc::clone(&running);
        let attach = thread::spawn(move || -> Result<(), String> {
            sleep_interruptible(Duration::from_millis(300), &run_attach);
            if !run_attach.load(Ordering::Relaxed) {
                return Ok(());
            }
            ilog!(
                "Attaching usbip-win2 virtual adapter -> 127.0.0.1:{}",
                usbip_server::USBIP_PORT
            );
            let out = watchdog::bounded_output(Command::new(&usbip_attach)
                .args([
                    "attach",
                    "--once",
                    "-r",
                    "127.0.0.1",
                    "-b",
                    usbip_server::USBIP_BUSID,
                ]), Duration::from_secs(12));
            match out {
                Ok(o) if o.status.success() => {
                    ilog!("usbip attach succeeded. Waiting for Bluetooth command completion.");
                    for _ in 0..120 {
                        if !run_attach.load(Ordering::Acquire) || abort_attach.load(Ordering::Acquire) {
                            return Err("USB/IP session ended before Bluetooth initialization".into());
                        }
                        if runtime::hci_ready() {
                            runtime::attached();
                            return Ok(());
                        }
                        thread::sleep(Duration::from_millis(100));
                    }
                    init_timeout.store(true, Ordering::Release);
                    run_attach.store(false, Ordering::Release);
                    Err("USB/IP attached but the virtual controller did not complete an HCI command within 12 s. Check the Bluetooth driver and usbip-win2.".into())
                }
                Ok(o) => {
                    abort_attach.store(true, Ordering::SeqCst);
                    Err(format!(
                        "usbip attach failed: {} {}",
                        String::from_utf8_lossy(&o.stdout).trim(),
                        String::from_utf8_lossy(&o.stderr).trim()
                    ))
                }
                Err(e) => {
                    abort_attach.store(true, Ordering::SeqCst);
                    Err(format!("Failed to execute usbip.exe: {e}"))
                }
            }
        });

        let outcome = usbip_server::run_usbip_epoch(
            &listener,
            Arc::clone(&usb),
            Arc::clone(&mitm),
            Arc::clone(&aap_waker),
            Arc::clone(&ipc),
            Arc::clone(&pcap),
            Arc::clone(&running),
            &epoch_abort,
        );

        // A reconnect queued on an unserviced listener can deadlock
        // usbip detach. Close the backlog before waiting on any CLI.
        drop(listener);
        epoch_abort.store(true, Ordering::Release);
        let attach_res = attach
            .join()
            .unwrap_or_else(|_| Err("USB/IP attach worker panicked".into()));
        usb.abort_all_pipes();
        drop(usb);
        first_epoch = false;

        if init_timed_out.load(Ordering::Acquire) {
            fatal_err = attach_res.err();
            break;
        }
        match evaluate_epoch_outcome(
            running.load(Ordering::Relaxed),
            outcome,
            attach_res.is_ok(),
            consecutive_failures,
        ) {
            SupervisorDecision::ShutdownClean => break,
            SupervisorDecision::Reconnect {
                consecutive_failures: next_failures,
            } => {
                consecutive_failures = next_failures;
                if consecutive_failures == 0 {
                    ilog!(
                        "[watchdog] S0ix / USB bus reset detected after healthy run — reconnecting in 600 ms..."
                    );
                    sleep_interruptible(Duration::from_millis(600), &running);
                } else {
                    if let Err(ref e) = attach_res {
                        elog!(
                            "[watchdog] USB/IP epoch failure {consecutive_failures}/{MAX_SUPERVISOR_FAILURES}: {e}"
                        );
                    } else {
                        elog!(
                            "[watchdog] USB/IP session dropped early ({consecutive_failures}/{MAX_SUPERVISOR_FAILURES}) — retrying..."
                        );
                    }
                    sleep_interruptible(Duration::from_millis(1500), &running);
                }
            }
            SupervisorDecision::AbortRollback => {
                let reason = attach_res
                    .err()
                    .unwrap_or_else(|| "USB/IP session dropped 3 consecutive times".into());
                let _ = record_watchdog_strike_or_trip(&adapter);
                fatal_err = Some(format!(
                    "Supervisor aborted after {MAX_SUPERVISOR_FAILURES} consecutive USB/IP failures: {reason}"
                ));
                break;
            }
        }
    }

    running.store(false, Ordering::SeqCst);
    detach_usbip_all();
    // Wait briefly so OS PnP finishes tearing down the virtual USB/IP port before driver restore
    thread::sleep(Duration::from_millis(200));
    if switched_driver || fatal_err.is_some() {
        ilog!("[watchdog] Restoring native Bluetooth driver...");
        match restore_original_bluetooth_driver() {
            Ok(msg) => ilog!("[watchdog] {msg}"),
            Err(err) => {
                if fatal_err.is_none() {
                    return Err(format!("Bluetooth driver restore failed: {err}"));
                }
                elog!("[watchdog] Bluetooth driver restore error: {err}");
            }
        }
    }
    if let Some(err) = fatal_err {
        return Err(err);
    }
    clear_watchdog_strikes();
    Ok(())
}

fn main() {
    let args: Vec<String> = std::env::args().skip(1).collect();
    let Some(first) = args.first() else {
        print_usage();
        return;
    };

    let mut mode = first.clone();
    let mut parent_pid: Option<u32> = None;
    let mut pcap_path: Option<PathBuf> = None;
    let mut auto_takeover = false;
    let mut target_addr: Option<u64> = None;
    let mut task_start = false;
    let mut rest_start = 1usize;
    if first == "--parent-pid" {
        // 掌外便携调用：--parent-pid PID 等价于 --run-console --auto-takeover
        parent_pid = args.get(1).and_then(|s| s.parse().ok());
        mode = "--run-console".to_string();
        auto_takeover = true;
        rest_start = 2;
    }
    if first == "--task-start" {
        // v18.33：由计划任务按需以最高权限启动，目标地址/宿主 PID 从 airpods-start.request 读取
        mode = "--run-console".to_string();
        auto_takeover = true;
        task_start = true;
        rest_start = 1;
    }
    let mut i = rest_start;
    while i < args.len() {
        match args[i].as_str() {
            "--pcap" => {
                if i + 1 < args.len() {
                    pcap_path = Some(PathBuf::from(&args[i + 1]));
                    i += 1;
                }
            }
            "--auto-takeover" => auto_takeover = true,
            "--task-start" => {
                task_start = true;
                auto_takeover = true;
                mode = "--run-console".to_string();
            }
            "--target-addr" => {
                if i + 1 < args.len() {
                    let hex = args[i + 1].trim().trim_start_matches("0x").trim_start_matches("0X");
                    target_addr = u64::from_str_radix(hex, 16).ok();
                    i += 1;
                }
            }
            "--parent-pid" => {
                if i + 1 < args.len() {
                    parent_pid = args[i + 1].parse().ok();
                    i += 1;
                }
            }
            _ => {}
        }
        i += 1;
    }

    if matches!(
        mode.as_str(),
        "--run-console" | "--bind-winusb" | "--restore-bluetooth"
    ) {
        init_engine_log();
    }

    let _guard = match mode.as_str() {
        "--run-console" | "--bind-winusb" | "--restore-bluetooth" => {
            Some(watchdog::acquire_proxy_guard().unwrap_or_else(|e| {
                elog!("ERROR: {e}");
                std::process::exit(1);
            }))
        }
        _ => None,
    };
    match mode.as_str() {
        "--status" => print_status(target_addr),
        "--status-json" => print_status_json(target_addr),
        "--selftest" => {
            if !run_selftest() {
                std::process::exit(1);
            }
        }
        "--reconnect-audio" => match audio_ctl::connect_or_disconnect_airpods_audio(true, target_addr) {
            Ok(()) => ilog!("OK: AirPods A2DP reconnect requested"),
            Err(err) => {
                elog!("ERROR: {err}");
                std::process::exit(1);
            }
        },
        "--disconnect-audio" => match audio_ctl::connect_or_disconnect_airpods_audio(false, target_addr) {
            Ok(()) => ilog!("OK: AirPods A2DP disconnect requested"),
            Err(err) => {
                elog!("ERROR: {err}");
                std::process::exit(1);
            }
        },
        "--check-adapter" => {
            let Some(adapter) = discover_usb_bt_adapter() else {
                elog!("No supported USB Bluetooth adapter detected.");
                std::process::exit(22);
            };
            if let Err(reason) = watchdog::check_takeover(&adapter.instance_id) {
                elog!("{reason}");
                std::process::exit(20);
            }
        }
        "--probe-winusb-inf" => {
            let Some(adapter) = discover_usb_bt_adapter() else {
                elog!("ERROR: No USB Bluetooth adapter found");
                std::process::exit(1);
            };
            match probe_inbox_winusb_driver_nodes(&adapter) {
                Ok(nodes) => {
                    ilog!(
                        "Read-only inbox winusb.inf probe for {} ({} nodes):",
                        adapter.instance_id,
                        nodes.len()
                    );
                    for n in nodes {
                        ilog!("  - {n}");
                    }
                }
                Err(err) => {
                    elog!("ERROR: {err}");
                    std::process::exit(1);
                }
            }
        }
        "--bind-winusb" => {
            let Some(adapter) = discover_usb_bt_adapter() else {
                elog!("ERROR: No USB Bluetooth adapter found");
                std::process::exit(1);
            };
            match bind_adapter_to_inbox_winusb(&adapter) {
                Ok(msg) => ilog!("OK: {msg}"),
                Err(err) => {
                    elog!("ERROR: {err}");
                    std::process::exit(1);
                }
            }
        }
        "--restore-bluetooth" => match restore_original_bluetooth_driver() {
            Ok(msg) => ilog!("OK: {msg}"),
            Err(err) => {
                elog!("ERROR: {err}");
                std::process::exit(1);
            }
        },
        "--run-console" => {
            if task_start {
                let (req_target, req_parent) = consume_task_start_request();
                if target_addr.is_none() {
                    target_addr = req_target;
                }
                if parent_pid.is_none() {
                    parent_pid = req_parent;
                }
                ilog!(
                    "[task] 按需任务启动：target={:?} parent_pid={:?}",
                    target_addr,
                    parent_pid
                );
            }
            spawn_stop_file_watcher();
            if let Some(pid) = parent_pid {
                spawn_parent_watchdog(pid);
            }
            if let Err(err) = run_console(pcap_path, auto_takeover, target_addr) {
                elog!("ERROR: {err}");
                std::process::exit(1);
            }
        }
        "--version" => ilog!("zw-airpods-engine v{}", env!("CARGO_PKG_VERSION")),
        "--help" | "-h" => print_usage(),
        other => {
            elog!("Unknown argument: {other}\n");
            print_usage();
            std::process::exit(2);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn healthy_s0ix_detach_resets_failure_counter_without_tripping_rollback() {
        let healthy = UsbipEpochOutcome::Detached {
            had_import: true,
            session_duration: Duration::from_secs(120),
            device_lost: true,
        };
        assert_eq!(
            evaluate_epoch_outcome(true, healthy, true, 2),
            SupervisorDecision::Reconnect {
                consecutive_failures: 0
            }
        );
    }

    #[test]
    fn three_consecutive_failed_epochs_trip_rollback_while_stop_exits_cleanly() {
        let failed = UsbipEpochOutcome::Detached {
            had_import: false,
            session_duration: Duration::ZERO,
            device_lost: false,
        };
        assert_eq!(
            evaluate_epoch_outcome(true, failed, false, 0),
            SupervisorDecision::Reconnect {
                consecutive_failures: 1
            }
        );
        assert_eq!(
            evaluate_epoch_outcome(true, failed, false, 1),
            SupervisorDecision::Reconnect {
                consecutive_failures: 2
            }
        );
        assert_eq!(
            evaluate_epoch_outcome(true, failed, false, 2),
            SupervisorDecision::AbortRollback
        );
        assert_eq!(
            evaluate_epoch_outcome(false, failed, false, 2),
            SupervisorDecision::ShutdownClean
        );
    }

    #[test]
    fn task_start_request_parses_hex_target_and_parent_pid() {
        let (target, parent) =
            parse_task_start_request("target=30821694F7A8\r\nparent=12345\r\n");
        assert_eq!(target, Some(0x3082_1694_F7A8));
        assert_eq!(parent, Some(12345));
        let (t2, p2) = parse_task_start_request("target=0x40B3FA64A4B0\nparent=oops\n");
        assert_eq!(t2, Some(0x40B3_FA64_A4B0));
        assert_eq!(p2, None);
        let (t3, p3) = parse_task_start_request("target=\nparent=7\n");
        assert_eq!(t3, None);
        assert_eq!(p3, Some(7));
        assert_eq!(parse_task_start_request(""), (None, None));
    }
}
