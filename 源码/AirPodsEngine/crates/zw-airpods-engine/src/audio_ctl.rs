//! Minimal CoreAudio Bluetooth one-shot connect/disconnect controller.
//!
//! Ported from Gumko/airpods-native-win (MIT) `airpods-audio/src/coreaudio.rs`
//! (`connect_or_disconnect_airpods_audio`), trimmed to only the AirPods A2DP
//! render endpoint lookup + `KSPROPSETID_BtAudio` one-shot property. No admin
//! rights are required. Used to release audio handles before adapter takeover
//! and to nudge Windows Bluetooth to reconnect the paired AirPods after the
//! virtual radio is attached.

use std::ffi::c_void;
use std::mem::size_of;
use windows::core::{GUID, HRESULT, IUnknown, Interface, PCWSTR};
use windows_core::IUnknown_Vtbl;
use windows::Win32::Devices::FunctionDiscovery::PKEY_Device_FriendlyName;
use windows::Win32::Media::Audio::{
    DEVICE_STATE, DEVICE_STATE_ACTIVE, DEVICE_STATE_UNPLUGGED, IDeviceTopology, IMMDevice,
    IMMDeviceEnumerator, IPart, MMDeviceEnumerator, eRender,
};
use windows::Win32::System::Com::{
    CLSCTX_ALL, COINIT_MULTITHREADED, CoCreateInstance, CoInitializeEx, CoTaskMemFree,
    CoUninitialize, STGM_READ,
};
use windows::Win32::System::Registry::{
    HKEY, HKEY_LOCAL_MACHINE, KEY_READ, RegCloseKey, RegOpenKeyExW, RegQueryValueExW,
};

/// Windows Bluetooth Audio KS Property Set (`KSPROPSETID_BtAudio`).
const KSPROPSETID_BT_AUDIO: GUID = GUID::from_u128(0x7fa06c40_b8f6_4c7e_8556_e8c33a12e54d);
const KSPROPERTY_ONESHOT_RECONNECT: u32 = 0;
const KSPROPERTY_ONESHOT_DISCONNECT: u32 = 1;
const KSPROPERTY_TYPE_GET: u32 = 0x0000_0001;

#[repr(C)]
struct KsProperty {
    set: GUID,
    id: u32,
    flags: u32,
}

#[windows::core::interface("28F54685-06FD-11D2-B27A-00A0C9223196")]
unsafe trait IKsControl: IUnknown {
    fn ks_property(
        &self,
        property: *const KsProperty,
        property_length: u32,
        property_data: *mut c_void,
        data_length: u32,
        bytes_returned: *mut u32,
    ) -> HRESULT;
    fn ks_method(
        &self,
        method: *const KsProperty,
        method_length: u32,
        method_data: *mut c_void,
        data_length: u32,
        bytes_returned: *mut u32,
    ) -> HRESULT;
    fn ks_event(
        &self,
        event: *const KsProperty,
        event_length: u32,
        event_data: *mut c_void,
        data_length: u32,
        bytes_returned: *mut u32,
    ) -> HRESULT;
}

struct ComGuard(bool);

impl ComGuard {
    fn enter() -> Self {
        let ok = unsafe { CoInitializeEx(None, COINIT_MULTITHREADED).is_ok() };
        Self(ok)
    }
}

impl Drop for ComGuard {
    fn drop(&mut self) {
        if self.0 {
            unsafe { CoUninitialize() };
        }
    }
}

fn is_hfp_name(name_lower: &str) -> bool {
    [
        "hands-free",
        "hands free",
        "головной телефон",
        "громкая связь",
    ]
    .iter()
    .any(|label| name_lower.contains(label))
}

unsafe fn get_endpoint_name(dev: &IMMDevice) -> Option<String> {
    let store = unsafe { dev.OpenPropertyStore(STGM_READ).ok()? };
    let prop = unsafe { store.GetValue(&PKEY_Device_FriendlyName).ok()? };
    Some(prop.to_string())
}

unsafe fn send_bt_audio_oneshot(
    en: &IMMDeviceEnumerator,
    dev: &IMMDevice,
    connect: bool,
) -> Result<(), String> {
    let topo: IDeviceTopology = unsafe {
        dev.Activate(CLSCTX_ALL, None)
            .map_err(|e| format!("IDeviceTopology failed: {e}"))?
    };
    let conn = unsafe { topo.GetConnector(0).map_err(|e| format!("GetConnector(0) failed: {e}"))? };
    let peer_conn = unsafe {
        conn.GetConnectedTo()
            .map_err(|e| format!("GetConnectedTo failed: {e}"))?
    };
    let peer_part: IPart = peer_conn
        .cast()
        .map_err(|e| format!("IPart cast failed: {e}"))?;
    let adapter_topo = unsafe {
        peer_part
            .GetTopologyObject()
            .map_err(|e| format!("GetTopologyObject failed: {e}"))?
    };
    let adapter_id_ptr = unsafe {
        adapter_topo
            .GetDeviceId()
            .map_err(|e| format!("GetDeviceId failed: {e}"))?
    };
    let adapter_dev_res = unsafe { en.GetDevice(PCWSTR(adapter_id_ptr.0)) };
    unsafe { CoTaskMemFree(Some(adapter_id_ptr.0 as *const c_void)) };
    let adapter_dev = adapter_dev_res.map_err(|e| format!("GetDevice(adapter) failed: {e}"))?;

    let ks: IKsControl = unsafe {
        adapter_dev
            .Activate(CLSCTX_ALL, None)
            .map_err(|e| format!("IKsControl activate failed: {e}"))?
    };
    let prop = KsProperty {
        set: KSPROPSETID_BT_AUDIO,
        id: if connect {
            KSPROPERTY_ONESHOT_RECONNECT
        } else {
            KSPROPERTY_ONESHOT_DISCONNECT
        },
        flags: KSPROPERTY_TYPE_GET,
    };
    let mut bytes_returned = 0u32;
    let hr = unsafe {
        ks.ks_property(
            &prop,
            size_of::<KsProperty>() as u32,
            std::ptr::null_mut(),
            0,
            &mut bytes_returned,
        )
    };
    if hr.is_ok() {
        Ok(())
    } else {
        Err(format!(
            "BT audio {} failed: 0x{:08X}",
            if connect { "connect" } else { "disconnect" },
            hr.0 as u32
        ))
    }
}

/// Reads the classic Bluetooth address embedded in a render endpoint's PnP device path.
/// Windows lets the user rename the endpoint (e.g. "relink脑机３型"), so matching only the
/// friendly name fails whenever AirPods were renamed; the endpoint registry path keeps the
/// real address (BTHENUM\...\...&0&30821694F7A8_C00000000).
fn endpoint_bluetooth_address(dev: &IMMDevice) -> Option<String> {
    unsafe {
        let id_ptr = dev.GetId().ok()?;
        let id = PCWSTR(id_ptr.0).to_string().ok();
        CoTaskMemFree(Some(id_ptr.0 as *const c_void));
        let id = id?;
        let lb = id.rfind('{')?;
        let rb = id.rfind('}')?;
        if rb <= lb {
            return None;
        }
        let guid = &id[lb + 1..rb];
        let subkey = format!(
            "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\MMDevices\\Audio\\Render\\{{{guid}}}\\Properties"
        );
        let subkey_w: Vec<u16> = subkey.encode_utf16().chain(std::iter::once(0)).collect();
        let mut hkey = HKEY::default();
        if RegOpenKeyExW(
            HKEY_LOCAL_MACHINE,
            PCWSTR(subkey_w.as_ptr()),
            0,
            KEY_READ,
            &mut hkey,
        )
        .is_err()
        {
            return None;
        }
        let val_name = "{b3f8fa53-0004-438e-9003-51a46e139bfc},2";
        let val_w: Vec<u16> = val_name.encode_utf16().chain(std::iter::once(0)).collect();
        let mut buf = [0u8; 2048];
        let mut size = buf.len() as u32;
        let ok = RegQueryValueExW(
            hkey,
            PCWSTR(val_w.as_ptr()),
            None,
            None,
            Some(buf.as_mut_ptr()),
            Some(&mut size),
        )
        .is_ok();
        let _ = RegCloseKey(hkey);
        if !ok || size < 2 {
            return None;
        }
        let count = (size as usize / 2).min(buf.len() / 2);
        let mut wide = Vec::with_capacity(count);
        for i in 0..count {
            wide.push(u16::from_le_bytes([buf[i * 2], buf[i * 2 + 1]]));
        }
        let path = String::from_utf16_lossy(&wide);
        let path = path.trim_end_matches('\0');
        // Only A2DP audio endpoints (service class 0000110B) — skip HFP/HSP hands-free endpoints
        // that share the same Bluetooth address but are not media playback outputs.
        if !path.to_ascii_lowercase().contains("0000110b") {
            return None;
        }
        let tail = path.rsplit('&').next().unwrap_or(path);
        let cut = tail
            .find(|c| c == '_' || c == '\\' || c == '#' || c == '/')
            .unwrap_or(tail.len());
        let addr = &tail[..cut];
        if addr.len() == 12 && addr.chars().all(|c| c.is_ascii_hexdigit()) {
            Some(addr.to_ascii_uppercase())
        } else {
            None
        }
    }
}

/// One-shot reconnect/disconnect for the paired AirPods A2DP render endpoint.
/// When `target_addr` is given, match by the endpoint's real Bluetooth address (survives
/// Windows renames such as "relink脑机３型"); otherwise fall back to friendly name "AirPods"
/// (HFP endpoints skipped).
pub fn connect_or_disconnect_airpods_audio(
    connect: bool,
    target_addr: Option<u64>,
) -> Result<(), String> {
    let _com = ComGuard::enter();
    unsafe {
        let en: IMMDeviceEnumerator = CoCreateInstance(&MMDeviceEnumerator, None, CLSCTX_ALL)
            .map_err(|e| format!("MMDeviceEnumerator failed: {e}"))?;

        let mask = DEVICE_STATE(DEVICE_STATE_ACTIVE.0 | DEVICE_STATE_UNPLUGGED.0 | 0x8);
        let col = en
            .EnumAudioEndpoints(eRender, mask)
            .map_err(|e| format!("EnumAudioEndpoints failed: {e}"))?;

        let count = col.GetCount().unwrap_or(0);
        if let Some(addr) = target_addr {
            let want = format!("{:012X}", addr);
            let mut saw_addr = false;
            let mut errors: Vec<String> = Vec::new();
            // Active endpoint first, then unplugged/disabled duplicates that Windows keeps
            // after Bluetooth driver re-enumeration.
            for pass_active in [true, false] {
                for i in 0..count {
                    let Ok(dev) = col.Item(i) else { continue };
                    let Some(endpoint_addr) = endpoint_bluetooth_address(&dev) else {
                        continue;
                    };
                    if endpoint_addr != want {
                        continue;
                    }
                    saw_addr = true;
                    let is_active = dev.GetState().ok() == Some(DEVICE_STATE_ACTIVE);
                    if pass_active != is_active {
                        continue;
                    }
                    let name = get_endpoint_name(&dev).unwrap_or_else(|| "<unknown>".into());
                    match send_bt_audio_oneshot(&en, &dev, connect) {
                        Ok(()) => {
                            crate::sp!(
                                "[audio] {} requested for Bluetooth endpoint {} ({})",
                                if connect { "reconnect" } else { "disconnect" },
                                name,
                                want
                            );
                            return Ok(());
                        }
                        Err(e) => errors.push(format!("{name}: {e}")),
                    }
                }
            }
            if !saw_addr {
                return Err(format!(
                    "No Bluetooth render endpoint found for address {want} (rename-safe lookup)"
                ));
            }
            return Err(format!(
                "Bluetooth audio {} failed for {want}: {}",
                if connect { "connect" } else { "disconnect" },
                errors.join("; ")
            ));
        }

        let mut target_dev: Option<IMMDevice> = None;
        for i in 0..count {
            let Ok(dev) = col.Item(i) else { continue };
            let Some(name) = get_endpoint_name(&dev) else {
                continue;
            };
            let lower = name.to_lowercase();
            if !lower.contains("airpods") || is_hfp_name(&lower) {
                continue;
            }
            let active = dev.GetState().ok() == Some(DEVICE_STATE_ACTIVE);
            if active || target_dev.is_none() {
                target_dev = Some(dev);
            }
            if active {
                break;
            }
        }

        let dev = target_dev.ok_or_else(|| {
            "AirPods audio endpoint not found (pair in Windows first)".to_string()
        })?;
        send_bt_audio_oneshot(&en, &dev, connect)
    }
}

/// Asks Windows Bluetooth audio stack to release every render endpoint (A2DP / HFP) before
/// swapping the radio driver. Active audio links keep BTHENUM handles open and make
/// DiInstallDevice(NULL driver) return need_reboot=true, which aborts takeover.
/// Non-Bluetooth endpoints simply reject KSPROPSETID_BtAudio and are left untouched.
pub fn disconnect_all_bt_audio() -> usize {
    let _com = ComGuard::enter();
    unsafe {
        let Ok(en) = CoCreateInstance::<_, IMMDeviceEnumerator>(&MMDeviceEnumerator, None, CLSCTX_ALL)
        else {
            return 0;
        };
        let mask = DEVICE_STATE(DEVICE_STATE_ACTIVE.0 | DEVICE_STATE_UNPLUGGED.0);
        let Ok(col) = en.EnumAudioEndpoints(eRender, mask) else {
            return 0;
        };
        let count = col.GetCount().unwrap_or(0);
        let mut done = 0usize;
        for i in 0..count {
            let Ok(dev) = col.Item(i) else { continue };
            if let Some(name) = get_endpoint_name(&dev) {
                if send_bt_audio_oneshot(&en, &dev, false).is_ok() {
                    done += 1;
                    crate::sp!("[audio] requested Bluetooth audio disconnect: {name}");
                }
            }
        }
        done
    }
}