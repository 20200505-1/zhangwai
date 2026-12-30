// ZweiTaskbarTap.dll — 掌外自研任务栏透明引擎的注入端（XAML Diagnostics TAP）
// 纯 Rust 实现：导出 hook 过程 + COM 类工厂 + IObjectWithSite，注入 explorer.exe 后
// 通过 IXamlDiagnostics 观察任务栏 XAML 可视树并记录。
#![allow(non_snake_case, non_camel_case_types, dead_code)]

use std::ffi::c_void;
use std::fs::OpenOptions;
use std::io::Write;
use std::ptr;
use std::sync::atomic::{AtomicBool, AtomicPtr, AtomicU32, Ordering};
use std::sync::{Mutex, OnceLock};
use std::time::{Duration, SystemTime, UNIX_EPOCH};

type HRESULT = i32;

const S_OK: HRESULT = 0;
const E_NOINTERFACE: HRESULT = 0x8000_4002u32 as i32;
const CLASS_E_NOAGGREGATION: HRESULT = 0x8004_0110u32 as i32;

#[repr(C)]
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
struct GUID {
    d1: u32,
    d2: u16,
    d3: u16,
    d4: [u8; 8],
}

const fn guid(v: u128) -> GUID {
    GUID {
        d1: (v >> 96) as u32,
        d2: (v >> 80) as u16,
        d3: (v >> 64) as u16,
        d4: [
            (v >> 56) as u8,
            (v >> 48) as u8,
            (v >> 40) as u8,
            (v >> 32) as u8,
            (v >> 24) as u8,
            (v >> 16) as u8,
            (v >> 8) as u8,
            v as u8,
        ],
    }
}

const IID_IUNKNOWN: GUID = guid(0x0000_0000_0000_0000_c000_000000000046);
const IID_ICLASSFACTORY: GUID = guid(0x0000_0001_0000_0000_c000_000000000046);
const IID_IOBJECTWITHSITE: GUID = guid(0xfc4801a3_2ba9_11cf_a229_00aa003d7352);
const IID_IXAMLD_DIAGNOSTICS: GUID = guid(0x18c9e2b6_3f43_4116_9f2b_ff935d7770d2);
const IID_IDEPENDENCYOBJECT: GUID = guid(0x5c526665_f60e_4912_af59_5fe0680f089d);
const IID_IVT_HELPER_STATICS: GUID = guid(0xe75758c4_d25d_4b1d_971f_596f17f12baa);
const IID_IFRAMEWORK_ELEMENT: GUID = guid(0xa391d09b_4a99_4b7c_9d8d_6fa5d01f6fbf);
const IID_ISHAPE: GUID = guid(0x786f2b75_9aa0_454d_ae06_a2466e37c832);
// v18.48：系统托盘文字/图标配色（IControl 与 ITextBlock 的 Foreground 都在 vtable 槽位 18/19）
const IID_ICONTROL: GUID = guid(0xa8912263_2951_4f58_a9c5_5a134eaa7f07);
const IID_ITEXTBLOCK: GUID = guid(0xae2d9271_3b4a_45fc_8468_f7949548f4d5);
const IID_IICONELEMENT: GUID = guid(0x9af0803b_d04c_467a_bbd5_9b81f02d9a56);
const IID_ISOLID_COLOR_BRUSH: GUID = guid(0x9d850850_66f3_48df_9a8f_824bd5e070af);
const IID_IACRYLIC_BRUSH: GUID = guid(0x79bbcf4e_cd66_4f1b_a8b6_cd6d2977c18d);
const IID_IBRUSH: GUID = guid(0x8806a321_1e06_422c_a1cc_01696559e021);
const IID_IVT_SERVICE3: GUID = guid(0x0e79c6e0_85a0_4be8_b41a_655cf1fd19bd);
const IID_IVT_CALLBACK: GUID = guid(0xaa7a8931_80e4_4fec_8f3b_553f87b4966e);
const IID_IVT_CALLBACK2: GUID = guid(0xbad9eb88_ae77_4397_b948_5fa2db0a19ea);

// ExplorerTAP 的 TAP CLSID（我们自己的 TAP 仿照其机制，使用独立 CLSID）
const CLSID_ZWEI_TAP: GUID = guid(0x8f3c1a20_6d7b_4f19_9a55_2c4e71b0d9a1);

// ---------- 日志 ----------
fn log_file() -> &'static str {
    // 固定放在公共临时目录，便于引擎与诊断读取
    "C:\\Users\\admin\\AppData\\Local\\Temp\\zwei_taskbar_tap.log"
}

fn log(msg: &str) {
    let now = SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map(|d| d.as_millis())
        .unwrap_or(0);
    if let Ok(mut f) = OpenOptions::new().create(true).append(true).open(log_file()) {
        let _ = writeln!(f, "[{} pid={} tid={:?}] {}", now, std::process::id(), std::thread::current().id(), msg);
    }
}

fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain(std::iter::once(0)).collect()
}

// ---------- 原始 Win32 / WinRT FFI ----------
type HMODULE = *mut c_void;
type HINSTANCE = *mut c_void;
type HOOKPROC = unsafe extern "system" fn(i32, usize, isize) -> isize;

#[link(name = "kernel32")]
extern "system" {
    fn LoadLibraryExW(lpFileName: *const u16, hFile: *mut c_void, dwFlags: u32) -> HMODULE;
    fn GetProcAddress(hModule: HMODULE, lpProcName: *const u8) -> *const c_void;
    fn GetCurrentProcessId() -> u32;
    fn GetModuleHandleExW(dwFlags: u32, lpModuleName: *const u16, phModule: *mut HMODULE) -> i32;
    fn GetModuleFileNameW(hModule: HMODULE, lpFilename: *mut u16, nSize: u32) -> u32;
    fn FreeLibrary(hModule: HMODULE) -> i32;
    fn GetModuleHandleW(lpModuleName: *const u16) -> HMODULE;
    fn GetEnvironmentVariableW(lpName: *const u16, lpBuffer: *mut u16, nSize: u32) -> u32;
    fn OpenProcess(dwDesiredAccess: u32, bInheritHandle: i32, dwProcessId: u32) -> *mut c_void;
    fn GetExitCodeProcess(hProcess: *mut c_void, lpExitCode: *mut u32) -> i32;
    fn CloseHandle(hObject: *mut c_void) -> i32;
}

#[link(name = "user32")]
extern "system" {
    fn CallNextHookEx(hhk: *mut c_void, nCode: i32, wParam: usize, lParam: isize) -> isize;
    fn SetTimer(hWnd: *mut c_void, nIDEvent: usize, uElapse: u32, lpTimerFunc: Option<unsafe extern "system" fn(*mut c_void, u32, usize, u32)>) -> usize;
    fn KillTimer(hWnd: *mut c_void, uIDEvent: usize) -> i32;
    fn FindWindowW(lpClassName: *const u16, lpWindowName: *const u16) -> *mut c_void;
    fn FindWindowExW(hWndParent: *mut c_void, hWndChildAfter: *mut c_void, lpszClass: *const u16, lpszWindow: *const u16) -> *mut c_void;
    fn GetClientRect(hWnd: *mut c_void, lpRect: *mut RECT) -> i32;
    fn GetDCEx(hWnd: *mut c_void, hrgnClip: *mut c_void, flags: u32) -> *mut c_void;
    fn ReleaseDC(hWnd: *mut c_void, hDC: *mut c_void) -> i32;
    fn FillRect(hDC: *mut c_void, lprc: *const RECT, hbr: *mut c_void) -> i32;
}

#[link(name = "gdi32")]
extern "system" {
    fn GetStockObject(i: i32) -> *mut c_void;
}

#[link(name = "comctl32")]
extern "system" {
    fn SetWindowSubclass(
        hwnd: *mut c_void,
        pfnSubclass: unsafe extern "system" fn(*mut c_void, u32, usize, isize, usize, usize) -> isize,
        uIdSubclass: usize,
        dwRefData: usize,
    ) -> i32;
    fn DefSubclassProc(hwnd: *mut c_void, uMsg: u32, wParam: usize, lParam: isize) -> isize;
}

// WinRT 字符串/激活 API 从 combase.dll 动态解析，避免链接库差异
struct WinRt {
    ro_get_activation_factory: unsafe extern "system" fn(*mut c_void, *const GUID, *mut *mut c_void) -> HRESULT,
    ro_activate_instance: unsafe extern "system" fn(*mut c_void, *mut *mut c_void) -> HRESULT,
    create_string: unsafe extern "system" fn(*const u16, u32, *mut *mut c_void) -> HRESULT,
    delete_string: unsafe extern "system" fn(*mut c_void) -> HRESULT,
    get_string_raw_buffer: unsafe extern "system" fn(*mut c_void, *mut u32) -> *const u16,
    ro_initialize: unsafe extern "system" fn(i32) -> HRESULT,
}

fn winrt() -> &'static WinRt {
    static RT: OnceLock<WinRt> = OnceLock::new();
    RT.get_or_init(|| unsafe {
        let m = LoadLibraryExW(wide("combase.dll").as_ptr(), ptr::null_mut(), 0x800);
        let get = |name: &[u8]| -> *const c_void {
            let p = GetProcAddress(m, name.as_ptr());
            if p.is_null() {
                log(&format!("missing combase export {:?}", String::from_utf8_lossy(name)));
            }
            p
        };
        WinRt {
            ro_get_activation_factory: std::mem::transmute(get(b"RoGetActivationFactory\0")),
            ro_activate_instance: std::mem::transmute(get(b"RoActivateInstance\0")),
            create_string: std::mem::transmute(get(b"WindowsCreateString\0")),
            delete_string: std::mem::transmute(get(b"WindowsDeleteString\0")),
            get_string_raw_buffer: std::mem::transmute(get(b"WindowsGetStringRawBuffer\0")),
            ro_initialize: std::mem::transmute(get(b"RoInitialize\0")),
        }
    })
}

// ---------- COM 基础 vtbl ----------
#[repr(C)]
struct IInspectableVtbl {
    query_interface: unsafe extern "system" fn(*mut c_void, *const GUID, *mut *mut c_void) -> HRESULT,
    add_ref: unsafe extern "system" fn(*mut c_void) -> u32,
    release: unsafe extern "system" fn(*mut c_void) -> u32,
    get_iids: unsafe extern "system" fn(*mut c_void, *mut u32, *mut *mut *const GUID) -> HRESULT,
    get_runtime_class_name: unsafe extern "system" fn(*mut c_void, *mut *mut c_void) -> HRESULT,
    get_trust_level: unsafe extern "system" fn(*mut c_void, *mut i32) -> HRESULT,
}

// IXamlDiagnostics 派生自 IUnknown（xamlom.h 核实）
#[repr(C)]
struct IXamlDiagnosticsVtbl {
    query_interface: unsafe extern "system" fn(*mut c_void, *const GUID, *mut *mut c_void) -> HRESULT,
    add_ref: unsafe extern "system" fn(*mut c_void) -> u32,
    release: unsafe extern "system" fn(*mut c_void) -> u32,
    get_dispatcher: unsafe extern "system" fn(*mut c_void, *mut *mut c_void) -> HRESULT,
    get_ui_layer: unsafe extern "system" fn(*mut c_void, *mut *mut c_void) -> HRESULT,
    get_application: unsafe extern "system" fn(*mut c_void, *mut *mut c_void) -> HRESULT,
    get_iinspectable_from_handle: unsafe extern "system" fn(*mut c_void, u64, *mut *mut c_void) -> HRESULT,
    get_handle_from_iinspectable: unsafe extern "system" fn(*mut c_void, *mut c_void, *mut u64) -> HRESULT,
    hit_test: unsafe extern "system" fn(*mut c_void, *const RECT, *mut u32, *mut *mut u64) -> HRESULT,
    register_instance: unsafe extern "system" fn(*mut c_void, *mut c_void, *mut u64) -> HRESULT,
    get_initialization_data: unsafe extern "system" fn(*mut c_void, *mut *mut c_void) -> HRESULT,
}

#[repr(C)]
struct RECT {
    left: i32,
    top: i32,
    right: i32,
    bottom: i32,
}

#[repr(C)]
struct IVisualTreeHelperStaticsVtbl {
    base: IInspectableVtbl,
    find_elements_point: unsafe extern "system" fn(*mut c_void, f32, f32, *mut c_void, *mut *mut c_void) -> HRESULT,
    find_elements_rect: unsafe extern "system" fn(*mut c_void, f32, f32, f32, f32, *mut c_void, *mut *mut c_void) -> HRESULT,
    find_all_elements_point: unsafe extern "system" fn(*mut c_void, f32, f32, *mut c_void, i32, *mut *mut c_void) -> HRESULT,
    find_all_elements_rect: unsafe extern "system" fn(*mut c_void, f32, f32, f32, f32, *mut c_void, i32, *mut *mut c_void) -> HRESULT,
    get_child: unsafe extern "system" fn(*mut c_void, *mut c_void, i32, *mut *mut c_void) -> HRESULT,
    get_children_count: unsafe extern "system" fn(*mut c_void, *mut c_void, *mut u32) -> HRESULT,
    get_parent: unsafe extern "system" fn(*mut c_void, *mut c_void, *mut *mut c_void) -> HRESULT,
    disconnect_children_recursive: unsafe extern "system" fn(*mut c_void, *mut c_void) -> HRESULT,
}

#[repr(C)]
struct IFrameworkElementVtbl {
    base: IInspectableVtbl,
    // 索引 6..=32 的 27 个方法占位；get_Name 在索引 33（由 windows.ui.xaml.h 核实）
    slots: [usize; 27],
    get_name: unsafe extern "system" fn(*mut c_void, *mut *mut c_void) -> HRESULT,
}

#[repr(C)]
struct IShapeVtbl {
    base: IInspectableVtbl,
    get_fill: unsafe extern "system" fn(*mut c_void, *mut *mut c_void) -> HRESULT,
    put_fill: unsafe extern "system" fn(*mut c_void, *mut c_void) -> HRESULT,
}

// ---------- 工具 ----------
unsafe fn qi(ptr: *mut c_void, iid: &GUID, out: &mut *mut c_void) -> HRESULT {
    if ptr.is_null() {
        return E_NOINTERFACE;
    }
    let vtbl = *(ptr as *mut *const IInspectableVtbl);
    ((*vtbl).query_interface)(ptr, iid, out)
}

unsafe fn release(ptr: *mut c_void) {
    if ptr.is_null() {
        return;
    }
    let vtbl = *(ptr as *mut *const IInspectableVtbl);
    ((*vtbl).release)(ptr);
}

unsafe fn hstring_from_winrt(hs: *mut c_void) -> String {
    if hs.is_null() {
        return String::new();
    }
    let rt = winrt();
    let mut len: u32 = 0;
    let p = (rt.get_string_raw_buffer)(hs, &mut len);
    if p.is_null() {
        return String::new();
    }
    let slice = std::slice::from_raw_parts(p, len as usize);
    let s = String::from_utf16_lossy(slice);
    (rt.delete_string)(hs);
    s
}

unsafe fn rt_class_name(p: *mut c_void) -> String {
    if p.is_null() {
        return String::new();
    }
    let vtbl = *(p as *mut *const IInspectableVtbl);
    let mut hs: *mut c_void = ptr::null_mut();
    let hr = ((*vtbl).get_runtime_class_name)(p, &mut hs);
    if hr < 0 {
        return format!("<hr 0x{:08X}>", hr as u32);
    }
    hstring_from_winrt(hs)
}

unsafe fn make_hstring(s: &str) -> *mut c_void {
    let rt = winrt();
    let w: Vec<u16> = s.encode_utf16().collect();
    let mut out: *mut c_void = ptr::null_mut();
    let hr = (rt.create_string)(w.as_ptr(), w.len() as u32, &mut out);
    if hr < 0 {
        log(&format!("WindowsCreateString('{}') failed 0x{:08X}", s, hr as u32));
        ptr::null_mut()
    } else {
        out
    }
}

unsafe fn framework_name(el: *mut c_void) -> String {
    let mut fe: *mut c_void = ptr::null_mut();
    if qi(el, &IID_IFRAMEWORK_ELEMENT, &mut fe) < 0 || fe.is_null() {
        return String::new();
    }
    let vtbl = *(fe as *mut *const IFrameworkElementVtbl);
    let mut hs: *mut c_void = ptr::null_mut();
    let hr = ((*vtbl).get_name)(fe, &mut hs);
    let name = if hr >= 0 { hstring_from_winrt(hs) } else { String::new() };
    release(fe);
    name
}

// ---------- TAP 对象（IObjectWithSite） ----------
#[repr(C)]
struct TapObj {
    vtbl: *const TapVtbl,
    refs: AtomicU32,
    site: AtomicPtr<c_void>,
}

#[repr(C)]
struct TapVtbl {
    query_interface: unsafe extern "system" fn(*mut c_void, *const GUID, *mut *mut c_void) -> HRESULT,
    add_ref: unsafe extern "system" fn(*mut c_void) -> u32,
    release: unsafe extern "system" fn(*mut c_void) -> u32,
    set_site: unsafe extern "system" fn(*mut c_void, *mut c_void) -> HRESULT,
    get_site: unsafe extern "system" fn(*mut c_void, *const GUID, *mut *mut c_void) -> HRESULT,
}

static TAP_VTBL: TapVtbl = TapVtbl {
    query_interface: tap_qi,
    add_ref: tap_add_ref,
    release: tap_release,
    set_site: tap_set_site,
    get_site: tap_get_site,
};

unsafe extern "system" fn tap_qi(this: *mut c_void, riid: *const GUID, ppv: *mut *mut c_void) -> HRESULT {
    if ppv.is_null() {
        return E_NOINTERFACE;
    }
    *ppv = ptr::null_mut();
    if riid.is_null() {
        return E_NOINTERFACE;
    }
    if *riid == IID_IUNKNOWN || *riid == IID_IOBJECTWITHSITE {
        let obj = this as *mut TapObj;
        (*obj).refs.fetch_add(1, Ordering::SeqCst);
        *ppv = this;
        S_OK
    } else {
        E_NOINTERFACE
    }
}

unsafe extern "system" fn tap_add_ref(this: *mut c_void) -> u32 {
    let obj = this as *mut TapObj;
    (*obj).refs.fetch_add(1, Ordering::SeqCst) + 1
}

unsafe extern "system" fn tap_release(this: *mut c_void) -> u32 {
    if this.is_null() {
        return 0;
    }
    let obj = this as *mut TapObj;
    let prev = (*obj).refs.fetch_sub(1, Ordering::SeqCst);
    prev - 1
}

unsafe extern "system" fn tap_get_site(this: *mut c_void, riid: *const GUID, ppv: *mut *mut c_void) -> HRESULT {
    let obj = this as *mut TapObj;
    let site = (*obj).site.load(Ordering::SeqCst);
    if site.is_null() {
        if !ppv.is_null() {
            *ppv = ptr::null_mut();
        }
        return E_NOINTERFACE;
    }
    qi(site, &*riid, &mut *ppv)
}

unsafe extern "system" fn tap_set_site(this: *mut c_void, punk_site: *mut c_void) -> HRESULT {
    let obj = this as *mut TapObj;
    log(&format!("IObjectWithSite::SetSite(punk={:p})", punk_site));
    let old = (*obj).site.swap(ptr::null_mut(), Ordering::SeqCst);
    release(old);
    if punk_site.is_null() {
        return S_OK;
    }
    let mut diag: *mut c_void = ptr::null_mut();
    let hr = qi(punk_site, &IID_IXAMLD_DIAGNOSTICS, &mut diag);
    log(&format!("QI IXamlDiagnostics -> hr=0x{:08X} diag={:p}", hr as u32, diag));
    if hr < 0 || diag.is_null() {
        return hr;
    }
    (*obj).site.store(diag, Ordering::SeqCst);
    DIAG_PTR.store(diag, Ordering::SeqCst);
    let mut vts: *mut c_void = ptr::null_mut();
    let hrv = qi(diag, &IID_IVT_SERVICE3, &mut vts);
    log(&format!("QI IVisualTreeService3 -> hr=0x{:08X} vts={:p}", hrv as u32, vts));
    if hrv >= 0 && !vts.is_null() {
        let cb = &ADVISE_OBJ as *const _ as *mut c_void as usize;
        let vts_addr = vts as usize;
        let _ = std::thread::Builder::new().name("zwei-advise".into()).spawn(move || {
            unsafe {
                log("calling AdviseVisualTreeChange from worker thread...");
                let vtbl = *(vts_addr as *mut *const IVisualTreeService3Vtbl);
                let hr = ((*vtbl).advise_visual_tree_change)(vts_addr as *mut c_void, cb as *mut c_void);
                log(&format!("AdviseVisualTreeChange -> hr=0x{:08X}", hr as u32));
            }
        });
    }
    S_OK
}

// ---------- 可视树探测 ----------
unsafe fn explore(diag: *mut c_void) {
    let vtbl = *(diag as *mut *const IXamlDiagnosticsVtbl);
    let mut app: *mut c_void = ptr::null_mut();
    let hr = ((*vtbl).get_application)(diag, &mut app);
    log(&format!("GetApplication -> hr=0x{:08X} app={:p}", hr as u32, app));
    if hr >= 0 && !app.is_null() {
        log(&format!("app runtime class = {}", rt_class_name(app)));
        release(app);
    }

    // UI 层根对象
    let mut layer: *mut c_void = ptr::null_mut();
    let hr = ((*vtbl).get_ui_layer)(diag, &mut layer);
    log(&format!("GetUiLayer -> hr=0x{:08X} layer={:p}", hr as u32, layer));
    if hr >= 0 && !layer.is_null() {
        log(&format!("ui layer runtime class = {}", rt_class_name(layer)));
    }

    let rt = winrt();
    let cls = make_hstring("Windows.UI.Xaml.Media.VisualTreeHelper");
    let mut helper: *mut c_void = ptr::null_mut();
    let hr = (rt.ro_get_activation_factory)(cls, &IID_IVT_HELPER_STATICS, &mut helper);
    (rt.delete_string)(cls);
    log(&format!("RoGetActivationFactory(VisualTreeHelper) -> hr=0x{:08X} helper={:p}", hr as u32, helper));
    if hr < 0 || helper.is_null() {
        release(layer);
        return;
    }
    let hvt = *(helper as *mut *const IVisualTreeHelperStaticsVtbl);

    // 1) 如果 UI 层根对象能当 DependencyObject 用，遍历它
    if !layer.is_null() {
        let mut count: u32 = 0;
        let hr = ((*hvt).get_children_count)(helper, layer, &mut count);
        log(&format!("UiLayer children count hr=0x{:08X} count={}", hr as u32, count));
        if hr >= 0 && count > 0 {
            let mut stack: Vec<(*mut c_void, usize)> = vec![(layer, 0)];
            let mut seen = 0usize;
            while let Some((node, depth)) = stack.pop() {
                seen += 1;
                if seen > 600 {
                    break;
                }
                let cn = rt_class_name(node);
                let nm = framework_name(node);
                log(&format!("{}- {} name='{}' ptr={:p}", "  ".repeat(depth), cn, nm, node));
                let mut c: u32 = 0;
                if ((*hvt).get_children_count)(helper, node, &mut c) >= 0 {
                    let mut kids: Vec<*mut c_void> = Vec::new();
                    for i in 0..c.min(200) {
                        let mut child: *mut c_void = ptr::null_mut();
                        if ((*hvt).get_child)(helper, node, i as i32, &mut child) >= 0 && !child.is_null() {
                            kids.push(child);
                        }
                    }
                    for child in kids.into_iter().rev() {
                        stack.push((child, depth + 1));
                    }
                }
            }
            log(&format!("visual tree walk done: {} nodes", seen));
        }
    }

    // 2) HitTest 任务栏区域（屏幕坐标 200..220, 1416..1420）
    let rect = RECT { left: 200, top: 1416, right: 220, bottom: 1420 };
    let mut count: u32 = 0;
    let mut handles: *mut u64 = ptr::null_mut();
    let hr = ((*vtbl).hit_test)(diag, &rect, &mut count, &mut handles);
    log(&format!("HitTest -> hr=0x{:08X} count={} handles={:p}", hr as u32, count, handles));
    if hr >= 0 && !handles.is_null() {
        for i in 0..count.min(40) {
            let h = *handles.add(i as usize);
            let mut obj: *mut c_void = ptr::null_mut();
            let hr2 = ((*vtbl).get_iinspectable_from_handle)(diag, h, &mut obj);
            if hr2 < 0 || obj.is_null() {
                log(&format!("  hit[{}] handle={} -> hr=0x{:08X}", i, h, hr2 as u32));
                continue;
            }
            let cn = rt_class_name(obj);
            let nm = framework_name(obj);
            log(&format!("  hit[{}] handle={} class={} name='{}' ptr={:p}", i, h, cn, nm, obj));
            // 向上找父级，定位 TaskbarFrame / BackgroundFill
            let mut cur = obj;
            for up in 0..8 {
                let mut parent: *mut c_void = ptr::null_mut();
                let hrm = ((*hvt).get_parent)(helper, cur, &mut parent);
                if hrm < 0 || parent.is_null() {
                    break;
                }
                let pcn = rt_class_name(parent);
                let pnm = framework_name(parent);
                log(&format!("      parent[{}] class={} name='{}' ptr={:p}", up, pcn, pnm, parent));
                // 继续向上，不释放中间（保持简单），仅跟踪
                cur = parent;
            }
            release(obj);
        }
    }
    release(layer);
    release(helper);
}

// ---------- 类工厂 ----------
#[repr(C)]
struct FactoryObj {
    vtbl: *const FactoryVtbl,
    refs: AtomicU32,
}
unsafe impl Sync for FactoryObj {}

#[repr(C)]
struct FactoryVtbl {
    query_interface: unsafe extern "system" fn(*mut c_void, *const GUID, *mut *mut c_void) -> HRESULT,
    add_ref: unsafe extern "system" fn(*mut c_void) -> u32,
    release: unsafe extern "system" fn(*mut c_void) -> u32,
    create_instance: unsafe extern "system" fn(*mut c_void, *mut c_void, *const GUID, *mut *mut c_void) -> HRESULT,
    lock_server: unsafe extern "system" fn(*mut c_void, i32) -> HRESULT,
}

static FACTORY_VTBL: FactoryVtbl = FactoryVtbl {
    query_interface: factory_qi,
    add_ref: factory_add_ref,
    release: factory_release,
    create_instance: factory_create_instance,
    lock_server: factory_lock_server,
};

static FACTORY_OBJ: FactoryObj = FactoryObj {
    vtbl: &FACTORY_VTBL,
    refs: AtomicU32::new(1),
};

unsafe extern "system" fn factory_qi(this: *mut c_void, riid: *const GUID, ppv: *mut *mut c_void) -> HRESULT {
    if ppv.is_null() {
        return E_NOINTERFACE;
    }
    *ppv = ptr::null_mut();
    if riid.is_null() {
        return E_NOINTERFACE;
    }
    if *riid == IID_IUNKNOWN || *riid == IID_ICLASSFACTORY {
        (*this.cast::<FactoryObj>()).refs.fetch_add(1, Ordering::SeqCst);
        *ppv = this;
        S_OK
    } else {
        E_NOINTERFACE
    }
}

unsafe extern "system" fn factory_add_ref(this: *mut c_void) -> u32 {
    (*this.cast::<FactoryObj>()).refs.fetch_add(1, Ordering::SeqCst) + 1
}

unsafe extern "system" fn factory_release(this: *mut c_void) -> u32 {
    (*this.cast::<FactoryObj>()).refs.fetch_sub(1, Ordering::SeqCst) - 1
}

unsafe extern "system" fn factory_lock_server(_this: *mut c_void, _lock: i32) -> HRESULT {
    S_OK
}

unsafe extern "system" fn factory_create_instance(
    _this: *mut c_void,
    outer: *mut c_void,
    riid: *const GUID,
    ppv: *mut *mut c_void,
) -> HRESULT {
    log(&format!("IClassFactory::CreateInstance(outer={:p})", outer));
    if !outer.is_null() {
        return CLASS_E_NOAGGREGATION;
    }
    if ppv.is_null() || riid.is_null() {
        return E_NOINTERFACE;
    }
    *ppv = ptr::null_mut();
    let obj = Box::new(TapObj {
        vtbl: &TAP_VTBL,
        refs: AtomicU32::new(1),
        site: AtomicPtr::new(ptr::null_mut()),
    });
    let raw = Box::into_raw(obj) as *mut c_void;
    let hr = tap_qi(raw, riid, ppv);
    if hr < 0 {
        drop(Box::from_raw(raw as *mut TapObj));
    }
    hr
}

#[no_mangle]
pub unsafe extern "system" fn DllGetClassObject(rclsid: *const GUID, riid: *const GUID, ppv: *mut *mut c_void) -> HRESULT {
    log(&format!("DllGetClassObject rclsid={:?}", rclsid.as_ref()));
    if rclsid.is_null() || riid.is_null() || ppv.is_null() {
        return E_NOINTERFACE;
    }
    if *rclsid != CLSID_ZWEI_TAP {
        *ppv = ptr::null_mut();
        return 0x8004_0111u32 as i32; // CLASS_E_CLASSNOTAVAILABLE
    }
    factory_qi(&FACTORY_OBJ as *const _ as *mut c_void, riid, ppv)
}

#[no_mangle]
pub unsafe extern "system" fn DllCanUnloadNow() -> HRESULT {
    1 // S_FALSE
}

// ---------- IVisualTreeService3 / IVisualTreeServiceCallback2 ----------
#[repr(C)]
struct IVisualTreeService3Vtbl {
    query_interface: unsafe extern "system" fn(*mut c_void, *const GUID, *mut *mut c_void) -> HRESULT,
    add_ref: unsafe extern "system" fn(*mut c_void) -> u32,
    release: unsafe extern "system" fn(*mut c_void) -> u32,
    advise_visual_tree_change: unsafe extern "system" fn(*mut c_void, *mut c_void) -> HRESULT,
}

#[repr(C)]
#[derive(Clone, Copy)]
struct SourceInfo {
    file_name: *mut u16,
    line_number: u32,
    column_number: u32,
    char_position: u32,
    hash: *mut u16,
}

#[repr(C)]
#[derive(Clone, Copy)]
struct ParentChildRelation {
    parent: u64,
    child: u64,
    child_index: u32,
}

#[repr(C)]
#[derive(Clone, Copy)]
struct VisualElement {
    handle: u64,
    src_info: SourceInfo,
    type_name: *mut u16,
    name: *mut u16,
    num_children: u32,
}

#[repr(C)]
struct AdviseObj {
    vtbl: *const AdviseVtbl,
    refs: AtomicU32,
}
unsafe impl Sync for AdviseObj {}

#[repr(C)]
struct AdviseVtbl {
    query_interface: unsafe extern "system" fn(*mut c_void, *const GUID, *mut *mut c_void) -> HRESULT,
    add_ref: unsafe extern "system" fn(*mut c_void) -> u32,
    release: unsafe extern "system" fn(*mut c_void) -> u32,
    on_visual_tree_change: unsafe extern "system" fn(*mut c_void, ParentChildRelation, VisualElement, i32) -> HRESULT,
    on_element_state_changed: unsafe extern "system" fn(*mut c_void, u64, i32, *const u16) -> HRESULT,
}

static ADVISE_VTBL: AdviseVtbl = AdviseVtbl {
    query_interface: advise_qi,
    add_ref: advise_add_ref,
    release: advise_release,
    on_visual_tree_change: advise_on_change,
    on_element_state_changed: advise_on_state,
};
static ADVISE_OBJ: AdviseObj = AdviseObj { vtbl: &ADVISE_VTBL, refs: AtomicU32::new(1) };

unsafe extern "system" fn advise_qi(this: *mut c_void, riid: *const GUID, ppv: *mut *mut c_void) -> HRESULT {
    if ppv.is_null() {
        return E_NOINTERFACE;
    }
    *ppv = ptr::null_mut();
    if riid.is_null() {
        return E_NOINTERFACE;
    }
    if *riid == IID_IUNKNOWN || *riid == IID_IVT_CALLBACK || *riid == IID_IVT_CALLBACK2 {
        (*this.cast::<AdviseObj>()).refs.fetch_add(1, Ordering::SeqCst);
        *ppv = this;
        S_OK
    } else {
        E_NOINTERFACE
    }
}
unsafe extern "system" fn advise_add_ref(this: *mut c_void) -> u32 {
    (*this.cast::<AdviseObj>()).refs.fetch_add(1, Ordering::SeqCst) + 1
}
unsafe extern "system" fn advise_release(this: *mut c_void) -> u32 {
    (*this.cast::<AdviseObj>()).refs.fetch_sub(1, Ordering::SeqCst) - 1
}

unsafe fn bstr_to_string(p: *mut u16) -> String {
    if p.is_null() {
        return String::new();
    }
    let len_bytes = *((p as *const u32).sub(1)) as usize;
    let len = len_bytes / 2;
    String::from_utf16_lossy(std::slice::from_raw_parts(p, len))
}

// ---------- 外观应用：配置读取 / 画刷替换 ----------
#[repr(C)]
#[derive(Clone, Copy)]
struct WinColor {
    a: u8,
    r: u8,
    g: u8,
    b: u8,
}

#[repr(C)]
struct ISolidColorBrushVtbl {
    base: IInspectableVtbl,
    get_color: unsafe extern "system" fn(*mut c_void, *mut WinColor) -> HRESULT,
    put_color: unsafe extern "system" fn(*mut c_void, WinColor) -> HRESULT,
}

#[repr(C)]
struct IBrushVtbl {
    base: IInspectableVtbl,
    get_opacity: unsafe extern "system" fn(*mut c_void, *mut f32) -> HRESULT,
    put_opacity: unsafe extern "system" fn(*mut c_void, f32) -> HRESULT,
}

#[repr(C)]
struct IAcrylicBrushVtbl {
    base: IInspectableVtbl,
    get_background_source: unsafe extern "system" fn(*mut c_void, *mut i32) -> HRESULT,
    put_background_source: unsafe extern "system" fn(*mut c_void, i32) -> HRESULT,
    get_tint_color: unsafe extern "system" fn(*mut c_void, *mut WinColor) -> HRESULT,
    put_tint_color: unsafe extern "system" fn(*mut c_void, WinColor) -> HRESULT,
    get_tint_opacity: unsafe extern "system" fn(*mut c_void, *mut f64) -> HRESULT,
    put_tint_opacity: unsafe extern "system" fn(*mut c_void, f64) -> HRESULT,
    get_tint_transition_duration: unsafe extern "system" fn(*mut c_void, *mut i64) -> HRESULT,
    put_tint_transition_duration: unsafe extern "system" fn(*mut c_void, i64) -> HRESULT,
    get_always_use_fallback: unsafe extern "system" fn(*mut c_void, *mut u8) -> HRESULT,
    put_always_use_fallback: unsafe extern "system" fn(*mut c_void, u8) -> HRESULT,
}

const IID_IACRYLIC_BRUSH_FACTORY: GUID = guid(0x81a32568_f6cc_4013_8363_928ae23b7a61);

#[repr(C)]
struct IAcrylicBrushFactoryVtbl {
    base: IInspectableVtbl,
    create_instance: unsafe extern "system" fn(*mut c_void, *mut c_void, *mut *mut c_void, *mut *mut c_void) -> HRESULT,
}

fn base_dir() -> String {
    unsafe {
        let mut buf = [0u16; 512];
        let n = GetEnvironmentVariableW(wide("LOCALAPPDATA").as_ptr(), buf.as_mut_ptr(), 512) as usize;
        let base = if n > 0 && n < 512 {
            String::from_utf16_lossy(&buf[..n])
        } else {
            std::env::temp_dir().to_string_lossy().to_string()
        };
        let dir = format!("{}\\ZhangwaiHub", base);
        let _ = std::fs::create_dir_all(&dir);
        dir
    }
}

fn cfg_path() -> String {
    format!("{}\\taskbar_appearance.cfg", base_dir())
}

fn status_path() -> String {
    format!("{}\\taskbar_engine_status.txt", base_dir())
}

#[derive(Clone)]
struct Appearance {
    enabled: bool,
    mode: String,
    color: WinColor,
    border: bool,
    // v18.48：是否改写系统托盘（时间/日期/输入法/托盘图标）文字与图标颜色及其颜色
    tray_enabled: bool,
    tray_color: WinColor,
    owner_pid: u32,
    raw: String,
}

fn parse_hex_color(s: &str) -> Option<WinColor> {
    let t = s.trim().trim_start_matches('#');
    if t.len() != 8 {
        return None;
    }
    let r = u8::from_str_radix(&t[0..2], 16).ok()?;
    let g = u8::from_str_radix(&t[2..4], 16).ok()?;
    let b = u8::from_str_radix(&t[4..6], 16).ok()?;
    let a = u8::from_str_radix(&t[6..8], 16).ok()?;
    Some(WinColor { a, r, g, b })
}

fn read_appearance() -> Appearance {
    let mut app = Appearance {
        enabled: false,
        mode: "normal".to_string(),
        color: WinColor { a: 0, r: 0, g: 0, b: 0 },
        border: true,
        tray_enabled: false,
        tray_color: WinColor { a: 255, r: 255, g: 255, b: 255 },
        owner_pid: 0,
        raw: String::new(),
    };
    let raw = match std::fs::read_to_string(cfg_path()) {
        Ok(s) => s,
        Err(_) => return app,
    };
    app.raw = raw.clone();
    for line in raw.lines() {
        let line = line.trim();
        if line.is_empty() || line.starts_with('#') && !line.starts_with("#color") {
            continue;
        }
        let (k, v) = match line.split_once('=') {
            Some(kv) => kv,
            None => continue,
        };
        let k = k.trim().to_ascii_lowercase();
        let v = v.trim();
        match k.as_str() {
            "enabled" => app.enabled = v == "1" || v.eq_ignore_ascii_case("true"),
            "mode" => app.mode = v.to_ascii_lowercase(),
            "color" => {
                if let Some(c) = parse_hex_color(v) {
                    app.color = c;
                }
            }
            "border" => app.border = !(v == "0" || v.eq_ignore_ascii_case("false")),
            "tray_enabled" => app.tray_enabled = v == "1" || v.eq_ignore_ascii_case("true"),
            "tray_color" => {
                if let Some(c) = parse_hex_color(v) {
                    app.tray_color = WinColor { a: 255, r: c.r, g: c.g, b: c.b };
                }
            }
            "owner_pid" => app.owner_pid = v.parse::<u32>().unwrap_or(0),
            _ => {}
        }
    }
    app
}

fn owner_alive(pid: u32) -> bool {
    if pid == 0 {
        return true;
    }
    unsafe {
        let h = OpenProcess(0x1000, 0, pid);
        if h.is_null() {
            return false;
        }
        let mut code: u32 = 0;
        let ok = GetExitCodeProcess(h, &mut code);
        CloseHandle(h);
        ok != 0 && code == 259
    }
}

struct ShapeEntry {
    handle: u64,
    shape: usize,
    original: usize,
    // 我们写入并持有的当前画刷（用于检测系统是否把 Fill 改回默认后自动重刷）
    expected: usize,
    border: bool,
}

static SHAPES: Mutex<Vec<ShapeEntry>> = Mutex::new(Vec::new());

// v18.48：系统托盘（时间/日期/输入法/托盘图标）文字与图标配色。
// 通过 IXamlDiagnostics 的视觉树事件记录 parent 关系，识别 SystemTray 子树内的 TextBlock / SystemTray 控件，
// 用 ITextBlock/IControl 的 Foreground（vtable 槽位 18/19）改写为自定义 SolidColorBrush；关闭/还原时写回原 Foreground。
struct TrayEntry {
    handle: u64,
    target: usize,   // ITextBlock* / IControl* / IIconElement*（QI 获得的接口指针，持有一个引用）
    original: usize, // 原 Foreground 画刷（可能为 null）
    expected: usize, // 当前写入画刷的 IUnknown 指针（0 表示未改写）
    kind: u8,        // 0 = IControl/ITextBlock（槽位 18/19），1 = IIconElement（槽位 6/7）
    name: String,
}

static TRAYS: Mutex<Vec<TrayEntry>> = Mutex::new(Vec::new());
// 视觉树节点快照：(handle, parent, type, name)。仅保留与系统托盘定位有关的信息，随系统事件增量更新。
static NODES: Mutex<Vec<(u64, u64, String, String)>> = Mutex::new(Vec::new());
static LAST_RAW: Mutex<String> = Mutex::new(String::new());
static TIMER_STARTED: AtomicBool = AtomicBool::new(false);
static STATUS_TICK: AtomicU32 = AtomicU32::new(0);
static MISSING_ORIGINAL: AtomicBool = AtomicBool::new(false);

#[repr(C)]
struct IActivationFactoryVtbl {
    base: IInspectableVtbl,
    create_instance: unsafe extern "system" fn(*mut c_void, *mut *mut c_void) -> HRESULT,
}
const IID_IACTIVATION_FACTORY: GUID = guid(0x0000_0035_0000_0000_c000_000000000046);

unsafe fn activate_media_class(class_name: &str) -> *mut c_void {
    let rt = winrt();
    let cls = make_hstring(class_name);
    let mut obj: *mut c_void = ptr::null_mut();
    let hr = (rt.ro_activate_instance)(cls, &mut obj);
    if hr < 0 || obj.is_null() {
        log(&format!("RoActivateInstance({}) hr=0x{:08X}, trying factory", class_name, hr as u32));
        let mut factory: *mut c_void = ptr::null_mut();
        let hr2 = (rt.ro_get_activation_factory)(cls, &IID_IACTIVATION_FACTORY, &mut factory);
        if hr2 >= 0 && !factory.is_null() {
            let vtbl = *(factory as *mut *const IActivationFactoryVtbl);
            let hr3 = ((*vtbl).create_instance)(factory, &mut obj);
            if hr3 < 0 || obj.is_null() {
                log(&format!("IActivationFactory::CreateInstance({}) hr=0x{:08X}", class_name, hr3 as u32));
                obj = ptr::null_mut();
            }
            release(factory);
        } else {
            log(&format!("RoGetActivationFactory({}) hr=0x{:08X}", class_name, hr2 as u32));
            obj = ptr::null_mut();
        }
    }
    (rt.delete_string)(cls);
    obj
}

unsafe fn create_solid_brush(c: WinColor) -> *mut c_void {
    let obj = activate_media_class("Windows.UI.Xaml.Media.SolidColorBrush");
    if obj.is_null() {
        return ptr::null_mut();
    }
    let mut scb: *mut c_void = ptr::null_mut();
    let hr = qi(obj, &IID_ISOLID_COLOR_BRUSH, &mut scb);
    if hr < 0 || scb.is_null() {
        log(&format!("QI ISolidColorBrush hr=0x{:08X}", hr as u32));
        release(obj);
        return ptr::null_mut();
    }
    let vtbl = *(scb as *mut *const ISolidColorBrushVtbl);
    let hr = ((*vtbl).put_color)(scb, c);
    if hr < 0 {
        log(&format!("SolidColorBrush.put_Color hr=0x{:08X}", hr as u32));
    }
    release(obj);
    scb
}

unsafe fn create_acrylic_brush(c: WinColor) -> *mut c_void {
    let rt = winrt();
    let cls = make_hstring("Windows.UI.Xaml.Media.AcrylicBrush");
    let mut factory: *mut c_void = ptr::null_mut();
    let hr = (rt.ro_get_activation_factory)(cls, &IID_IACRYLIC_BRUSH_FACTORY, &mut factory);
    (rt.delete_string)(cls);
    if hr < 0 || factory.is_null() {
        log(&format!("RoGetActivationFactory(AcrylicBrush, IAcrylicBrushFactory) hr=0x{:08X}", hr as u32));
        return ptr::null_mut();
    }
    let fvtbl = *(factory as *mut *const IAcrylicBrushFactoryVtbl);
    let mut inner_iface: *mut c_void = ptr::null_mut();
    let mut obj: *mut c_void = ptr::null_mut();
    let hr = ((*fvtbl).create_instance)(
        factory,
        ptr::null_mut(),
        &mut inner_iface,
        &mut obj,
    );
    release(factory);
    if hr < 0 || obj.is_null() {
        log(&format!("IAcrylicBrushFactory::CreateInstance hr=0x{:08X}", hr as u32));
        return ptr::null_mut();
    }
    let mut ab: *mut c_void = ptr::null_mut();
    let hr = qi(obj, &IID_IACRYLIC_BRUSH, &mut ab);
    if hr < 0 || ab.is_null() {
        log(&format!("QI IAcrylicBrush hr=0x{:08X}", hr as u32));
        release(obj);
        return ptr::null_mut();
    }
    let vtbl = *(ab as *mut *const IAcrylicBrushVtbl);
    let _ = ((*vtbl).put_background_source)(ab, 1); // Backdrop（与 TranslucentTB 一致）
    let tint = WinColor { a: 255, r: c.r, g: c.g, b: c.b };
    let _ = ((*vtbl).put_tint_color)(ab, tint);
    let opacity = c.a as f64 / 255.0;
    let hr = ((*vtbl).put_tint_opacity)(ab, opacity);
    if hr < 0 {
        log(&format!("AcrylicBrush.put_TintOpacity hr=0x{:08X}", hr as u32));
    }
    let _ = ((*vtbl).put_always_use_fallback)(ab, 0);
    // 注意：不要调用 IAcrylicBrush2::put_TintLuminosityOpacity。
    // 该属性写入会在 XAML 内部重入等待并造成 UI 线程死锁（实测连续调整不透明度时卡死）。
    release(obj);
    ab
}

unsafe fn set_shape_fill(shape: usize, brush: usize) -> bool {
    let vtbl = *(shape as *mut *const IShapeVtbl);
    let hr = ((*vtbl).put_fill)(shape as *mut c_void, brush as *mut c_void);
    if hr < 0 {
        log(&format!("put_Fill(shape={:#x}, brush={:#x}) hr=0x{:08X}", shape, brush, hr as u32));
        false
    } else {
        true
    }
}

unsafe fn get_fg(iface: usize, slot: usize) -> *mut c_void {
    if iface == 0 {
        return ptr::null_mut();
    }
    let vtbl = *(iface as *mut *const IInspectableVtbl);
    let arr = vtbl as *const usize;
    let f: unsafe extern "system" fn(*mut c_void, *mut *mut c_void) -> HRESULT = std::mem::transmute(*arr.add(slot));
    let mut b: *mut c_void = ptr::null_mut();
    let hr = f(iface as *mut c_void, &mut b);
    if hr < 0 || b.is_null() {
        ptr::null_mut()
    } else {
        b
    }
}

unsafe fn put_fg(iface: usize, slot: usize, brush: usize) -> bool {
    if iface == 0 {
        return false;
    }
    let vtbl = *(iface as *mut *const IInspectableVtbl);
    let arr = vtbl as *const usize;
    let f: unsafe extern "system" fn(*mut c_void, *mut c_void) -> HRESULT = std::mem::transmute(*arr.add(slot));
    let hr = f(iface as *mut c_void, brush as *mut c_void);
    if hr < 0 {
        log(&format!("put_Foreground(iface={:#x}, brush={:#x}) hr=0x{:08X}", iface, brush, hr as u32));
        false
    } else {
        true
    }
}

unsafe fn get_shape_fill(shape: usize) -> *mut c_void {
    let vtbl = *(shape as *mut *const IShapeVtbl);
    let mut fill: *mut c_void = ptr::null_mut();
    if ((*vtbl).get_fill)(shape as *mut c_void, &mut fill) < 0 {
        ptr::null_mut()
    } else {
        fill
    }
}

static APPLY_BUSY: AtomicBool = AtomicBool::new(false);
static APPLY_PENDING: AtomicBool = AtomicBool::new(false);
static APPLY_DEPTH: AtomicU32 = AtomicU32::new(0);
// v18.44.3：形状登记发生在 XAML 视觉树变更回调内，不能在回调内同步改 Fill（会重入 XAML 导致 explorer 崩溃），改由定时器稍后应用
// v18.44.4：对齐 TranslucentTB 2026.4 的几项关键工程细节：
//   1) 等任务栏把原始 Fill 初始化好（非空）再改写，并记录原始画刷
//   2) 持有当前写入的画刷引用，发现系统把 Fill 改回默认时自动重刷
//   3) 隐藏边框用 SolidColorBrush.Opacity = 0（而不是靠透明颜色）
//   4) 首次改写前给任务栏窗口安装 WM_PAINT 黑底子类，规避 Windows 11 透明任务栏白色方块
static NEED_APPLY: AtomicBool = AtomicBool::new(false);

unsafe fn create_hidden_brush() -> *mut c_void {
    let obj = activate_media_class("Windows.UI.Xaml.Media.SolidColorBrush");
    if obj.is_null() {
        return ptr::null_mut();
    }
    let mut br: *mut c_void = ptr::null_mut();
    let hr = qi(obj, &IID_IBRUSH, &mut br);
    release(obj);
    if hr < 0 || br.is_null() {
        // 兜底：透明颜色的 SolidColorBrush
        return create_solid_brush(WinColor { a: 0, r: 0, g: 0, b: 0 });
    }
    let vtbl = *(br as *mut *const IBrushVtbl);
    let hr2 = ((*vtbl).put_opacity)(br, 0.0f32);
    if hr2 < 0 {
        log(&format!("IBrush.put_Opacity hr=0x{:08X}", hr2 as u32));
        release(br);
        return create_solid_brush(WinColor { a: 0, r: 0, g: 0, b: 0 });
    }
    br
}

static SUBCLASSED: Mutex<Vec<usize>> = Mutex::new(Vec::new());

unsafe extern "system" fn taskbar_subclass_proc(
    hwnd: *mut c_void,
    msg: u32,
    wparam: usize,
    lparam: isize,
    _id: usize,
    _ref: usize,
) -> isize {
    if msg == 0x000F {
        // WM_PAINT：先用系统黑色画刷铺底，避免透明任务栏背后出现白色方块（TranslucentTB 2026.4 同类规避）
        let mut rc = RECT { left: 0, top: 0, right: 0, bottom: 0 };
        if GetClientRect(hwnd, &mut rc) != 0 {
            let hdc = GetDCEx(hwnd, ptr::null_mut(), 0x0000_0001 | 0x0000_0020);
            if !hdc.is_null() {
                let black = GetStockObject(4); // BLACK_BRUSH
                if !black.is_null() {
                    FillRect(hdc, &rc, black);
                }
                ReleaseDC(hwnd, hdc);
            }
        }
    }
    DefSubclassProc(hwnd, msg, wparam, lparam)
}

unsafe fn subclass_one(hwnd: *mut c_void) {
    if hwnd.is_null() {
        return;
    }
    let key = hwnd as usize;
    if SUBCLASSED.lock().unwrap().contains(&key) {
        return;
    }
    if SetWindowSubclass(hwnd, taskbar_subclass_proc, key, 0) != 0 {
        SUBCLASSED.lock().unwrap().push(key);
        log(&format!("taskbar subclass installed hwnd={:p}", hwnd));
    }
}

unsafe fn ensure_taskbar_subclass() {
    let main_cls = wide("Shell_TrayWnd");
    let main = FindWindowW(main_cls.as_ptr(), ptr::null());
    if !main.is_null() {
        subclass_one(main);
    }
    let sec_cls = wide("Shell_SecondaryTrayWnd");
    let mut prev: *mut c_void = ptr::null_mut();
    loop {
        let sec = FindWindowExW(ptr::null_mut(), prev, sec_cls.as_ptr(), ptr::null());
        if sec.is_null() {
            break;
        }
        subclass_one(sec);
        prev = sec;
    }
}

unsafe fn capture_missing_originals() -> bool {
    let targets: Vec<(u64, usize)> = {
        let list = SHAPES.lock().unwrap();
        list.iter().filter(|e| e.original == 0).map(|e| (e.handle, e.shape)).collect()
    };
    if targets.is_empty() {
        MISSING_ORIGINAL.store(false, Ordering::SeqCst);
        return false;
    }
    let mut any = false;
    let mut still_missing = false;
    for (handle, shape) in targets {
        let _hold = ComHold(add_ref_ptr(shape as *mut c_void) as usize);
        let still_registered = { SHAPES.lock().unwrap().iter().any(|e| e.handle == handle) };
        if !still_registered {
            continue;
        }
        let fill = get_shape_fill(shape);
        if fill.is_null() {
            still_missing = true;
            continue;
        }
        let mut stored = false;
        {
            let mut list = SHAPES.lock().unwrap();
            if let Some(e) = list.iter_mut().find(|e| e.handle == handle && e.original == 0) {
                e.original = fill as usize;
                stored = true;
            }
        }
        if stored {
            any = true;
            log(&format!("captured originalFill handle={} fill={:p}", handle, fill));
        } else {
            release(fill);
        }
    }
    MISSING_ORIGINAL.store(still_missing, Ordering::SeqCst);
    any
}

unsafe fn to_unknown(ptr: *mut c_void) -> usize {
    if ptr.is_null() {
        return 0;
    }
    let mut unk: *mut c_void = ptr::null_mut();
    let hr = qi(ptr, &IID_IUNKNOWN, &mut unk);
    if hr < 0 || unk.is_null() {
        0
    } else {
        unk as usize
    }
}

unsafe fn add_ref_ptr(ptr: *mut c_void) -> *mut c_void {
    if ptr.is_null() {
        return ptr;
    }
    let vtbl = *(ptr as *mut *const IInspectableVtbl);
    ((*vtbl).add_ref)(ptr);
    ptr
}

// 在 XAML 属性写入期间保持 COM 引用：put_Fill / put_Foreground 可能触发可视树变更回调，
// 回调会 unregister 并释放旧元素引用；如果快照没有自己的引用，正在执行的 COM 调用会被释放
// 底层对象而永久卡住（嵌套消息循环仍在跑，但 APPLY_BUSY 永远无法复位）。RAII 保证正常释放。
struct ComHold(usize);
impl Drop for ComHold {
    fn drop(&mut self) {
        if self.0 != 0 {
            unsafe { release(self.0 as *mut c_void); }
        }
    }
}

unsafe fn detect_fill_drift() {
    if APPLY_BUSY.load(Ordering::SeqCst) {
        return;
    }
    let snap: Vec<(u64, usize, usize)> = {
        let list = SHAPES.lock().unwrap();
        list.iter().filter(|e| e.expected != 0).map(|e| (e.handle, e.shape, e.expected)).collect()
    };
    if snap.is_empty() {
        return;
    }
    let mut drift = false;
    for (handle, shape, expected) in snap {
        let _hold = ComHold(add_ref_ptr(shape as *mut c_void) as usize);
        let still = { SHAPES.lock().unwrap().iter().any(|e| e.handle == handle) };
        if !still {
            continue;
        }
        let cur = get_shape_fill(shape);
        let cur_unk = if cur.is_null() {
            ptr::null_mut()
        } else {
            let mut unk: *mut c_void = ptr::null_mut();
            let hr = qi(cur, &IID_IUNKNOWN, &mut unk);
            release(cur);
            if hr < 0 { ptr::null_mut() } else { unk }
        };
        if cur_unk.is_null() || cur_unk as usize != expected {
            drift = true;
            log(&format!("fill drift detected expected={:#x} current={:#x}", expected, cur_unk as usize));
            if !cur_unk.is_null() {
                release(cur_unk);
            }
            break;
        }
        release(cur_unk);
    }
    if drift {
        NEED_APPLY.store(true, Ordering::SeqCst);
    }
}

unsafe fn apply_current() {
    if APPLY_BUSY.swap(true, Ordering::SeqCst) {
        APPLY_PENDING.store(true, Ordering::SeqCst);
        return;
    }
    APPLY_PENDING.store(false, Ordering::SeqCst);
    let app = read_appearance();
    let owner_ok = owner_alive(app.owner_pid);
    let effective: String;
    if app.enabled && owner_ok {
        effective = app.mode.clone();
    } else {
        effective = "normal".to_string();
    }
    if effective != "normal" {
        ensure_taskbar_subclass();
    }
    let _ = capture_missing_originals();
    let snapshot: Vec<(u64, usize, usize, bool)> = {
        let list = SHAPES.lock().unwrap();
        list.iter().map(|e| (e.handle, e.shape, e.original, e.border)).collect()
    };
    let mut applied = 0u32;
    let mut restored = 0u32;
    let mut missing = false;
    let mut failed = false;
    for (handle, shape, original, is_border) in snapshot {
        // 属性写入可能重入可视树回调并释放旧元素；先持有自己的引用，避免对象在 COM 调用中途被销毁
        let _shape_hold = ComHold(add_ref_ptr(shape as *mut c_void) as usize);
        let _orig_hold = ComHold(if original != 0 { add_ref_ptr(original as *mut c_void) as usize } else { 0 });
        let still_registered = { SHAPES.lock().unwrap().iter().any(|e| e.handle == handle) };
        if !still_registered {
            continue;
        }
        if original == 0 {
            // TranslucentTB 同样会等系统给 BackgroundFill 初始化好 Fill 后再动手
            missing = true;
            continue;
        }
        let mut want_custom = false;
        let mut custom: usize = 0;
        if is_border {
            if !(effective == "normal" || app.border) {
                want_custom = true;
                custom = create_hidden_brush() as usize;
            }
        } else {
            match effective.as_str() {
                "clear" | "opaque" => {
                    let c = if effective == "opaque" {
                        WinColor { a: 255, r: app.color.r, g: app.color.g, b: app.color.b }
                    } else {
                        app.color
                    };
                    want_custom = true;
                    custom = create_solid_brush(c) as usize;
                }
                "acrylic" => {
                    want_custom = true;
                    custom = create_acrylic_brush(app.color) as usize;
                }
                _ => {}
            }
        }
        if want_custom {
            if custom == 0 {
                failed = true;
                continue;
            }
            // 以 IUnknown 身份持有期望画刷（COM 身份稳定，避免不同接口指针地址不同导致误判漂移）
            let expected_unk = to_unknown(custom as *mut c_void);
            if set_shape_fill(shape, custom) {
                applied += 1;
                let mut old_expected = 0usize;
                let mut stored = false;
                {
                    let mut list = SHAPES.lock().unwrap();
                    if let Some(e) = list.iter_mut().find(|e| e.handle == handle) {
                        old_expected = e.expected;
                        e.expected = expected_unk;
                        stored = true;
                    }
                }
                if !stored && expected_unk != 0 {
                    release(expected_unk as *mut c_void);
                }
                if old_expected != 0 {
                    release(old_expected as *mut c_void);
                }
                release(custom as *mut c_void);
            } else {
                if expected_unk != 0 {
                    release(expected_unk as *mut c_void);
                }
                release(custom as *mut c_void);
                failed = true;
            }
        } else {
            if set_shape_fill(shape, original) {
                restored += 1;
                let mut old_expected = 0usize;
                {
                    let mut list = SHAPES.lock().unwrap();
                    if let Some(e) = list.iter_mut().find(|e| e.handle == handle) {
                        old_expected = e.expected;
                        e.expected = 0;
                    }
                }
                if old_expected != 0 {
                    release(old_expected as *mut c_void);
                }
            } else {
                failed = true;
            }
        }
    }
    MISSING_ORIGINAL.store(missing, Ordering::SeqCst);
    // v18.48：系统托盘文字/图标配色（只在任务栏透明引擎生效且选中非“跟随系统”时改写）
    let tray_active = app.enabled && owner_ok && effective != "normal" && app.tray_enabled;
    let (tray_applied, tray_restored): (u32, u32);
    if tray_active {
        let tbrush = create_solid_brush(WinColor { a: 255, r: app.tray_color.r, g: app.tray_color.g, b: app.tray_color.b });
        if !tbrush.is_null() {
            let r = apply_tray(true, tbrush as usize);
            release(tbrush);
            tray_applied = r.0;
            tray_restored = r.1;
        } else {
            failed = true;
            tray_applied = 0;
            tray_restored = 0;
        }
    } else {
        let r = apply_tray(false, 0);
        tray_applied = r.0;
        tray_restored = r.1;
    }
    let count = SHAPES.lock().unwrap().iter().filter(|e| !e.border).count();
    let border_count = SHAPES.lock().unwrap().iter().filter(|e| e.border).count();
    let tray_count = TRAYS.lock().unwrap().len();
    let tray_written = TRAYS.lock().unwrap().iter().filter(|e| e.expected != 0).count();
    log(&format!(
        "applied: enabled={} mode={} effective={} color=#{:02X}{:02X}{:02X}{:02X} border={} fills={} borders={} applied={} restored={} missing={} failed={} tray_enabled={} tray_color=#{:02X}{:02X}{:02X} tray_entries={} tray_written={} tray_applied={} tray_restored={}",
        app.enabled, app.mode, effective, app.color.r, app.color.g, app.color.b, app.color.a, app.border, count, border_count, applied, restored, missing, failed,
        app.tray_enabled, app.tray_color.r, app.tray_color.g, app.tray_color.b, tray_count, tray_written, tray_applied, tray_restored
    ));
    let status = format!(
        "pid={}\nattached=1\nfills={}\nborders={}\ntray={}\ntray_written={}\nmode={}\neffective={}\nowner_pid={}\nowner_alive={}\nupdated={}\n",
        std::process::id(),
        count,
        border_count,
        tray_count,
        tray_written,
        app.mode,
        effective,
        app.owner_pid,
        owner_ok,
        SystemTime::now().duration_since(UNIX_EPOCH).map(|d| d.as_secs()).unwrap_or(0)
    );
    let _ = std::fs::write(status_path(), status);
    APPLY_BUSY.store(false, Ordering::SeqCst);
    if APPLY_PENDING.swap(false, Ordering::SeqCst) || NEED_APPLY.swap(false, Ordering::SeqCst) {
        apply_current();
    }
}

unsafe fn register_shape(handle: u64, is_border: bool) {
    // 已登记则跳过
    if SHAPES.lock().unwrap().iter().any(|e| e.handle == handle) {
        return;
    }
    let diag = DIAG_PTR.load(Ordering::SeqCst);
    if diag.is_null() {
        return;
    }
    let vtbl = *(diag as *mut *const IXamlDiagnosticsVtbl);
    let mut obj: *mut c_void = ptr::null_mut();
    let hr = ((*vtbl).get_iinspectable_from_handle)(diag, handle, &mut obj);
    if hr < 0 || obj.is_null() {
        log(&format!("FromHandle({}) hr=0x{:08X}", handle, hr as u32));
        return;
    }
    let mut shape: *mut c_void = ptr::null_mut();
    let hr = qi(obj, &IID_ISHAPE, &mut shape);
    release(obj);
    if hr < 0 || shape.is_null() {
        log(&format!("QI IShape({}) hr=0x{:08X}", handle, hr as u32));
        return;
    }
    let original = get_shape_fill(shape as usize);
    {
        let mut list = SHAPES.lock().unwrap();
        list.push(ShapeEntry { handle, shape: shape as usize, original: original as usize, expected: 0, border: is_border });
    }
    log(&format!(
        "register {} handle={} shape={:p} originalFill={:p}",
        if is_border { "BackgroundStroke" } else { "BackgroundFill" },
        handle,
        shape,
        original
    ));
    ensure_timer();
    NEED_APPLY.store(true, Ordering::SeqCst);
}

unsafe fn unregister_shape(handle: u64) {
    let removed = {
        let mut list = SHAPES.lock().unwrap();
        if let Some(pos) = list.iter().position(|e| e.handle == handle) {
            Some(list.remove(pos))
        } else {
            None
        }
    };
    if let Some(e) = removed {
        log(&format!("unregister handle={} shape={:#x}", e.handle, e.shape));
        release(e.shape as *mut c_void);
        if e.original != 0 {
            release(e.original as *mut c_void);
        }
        if e.expected != 0 {
            release(e.expected as *mut c_void);
        }
    }
}

// ===== v18.48：系统托盘文字/图标配色 =====

unsafe fn is_in_tray(handle: u64) -> bool {
    let nodes = NODES.lock().unwrap();
    let mut cur = handle;
    for _ in 0..64 {
        let found = nodes.iter().find(|n| n.0 == cur);
        let n = match found {
            Some(v) => v,
            None => break,
        };
        if n.2 == "SystemTray.SystemTrayFrame" {
            return true;
        }
        if n.0 == n.1 || n.1 == 0 {
            break;
        }
        cur = n.1;
    }
    false
}

unsafe fn register_tray(handle: u64, ty: &str, nm: &str) {
    if TRAYS.lock().unwrap().iter().any(|e| e.handle == handle) {
        return;
    }
    let diag = DIAG_PTR.load(Ordering::SeqCst);
    if diag.is_null() {
        return;
    }
    let vtbl = *(diag as *mut *const IXamlDiagnosticsVtbl);
    let mut obj: *mut c_void = ptr::null_mut();
    let hr = ((*vtbl).get_iinspectable_from_handle)(diag, handle, &mut obj);
    if hr < 0 || obj.is_null() {
        return;
    }
    let mut iface: *mut c_void = ptr::null_mut();
    let mut kind: u8 = 0;
    if ty.ends_with(".FontIcon") || ty.ends_with(".SymbolIcon") {
        let hr = qi(obj, &IID_IICONELEMENT, &mut iface);
        if hr >= 0 && !iface.is_null() {
            kind = 1;
        }
    } else if ty == "Windows.UI.Xaml.Controls.TextBlock" {
        let hr = qi(obj, &IID_ITEXTBLOCK, &mut iface);
        if hr < 0 || iface.is_null() {
            let _ = qi(obj, &IID_ICONTROL, &mut iface);
        }
    } else {
        let hr = qi(obj, &IID_ICONTROL, &mut iface);
        if hr < 0 || iface.is_null() {
            let _ = qi(obj, &IID_ITEXTBLOCK, &mut iface);
        }
    }
    release(obj);
    if iface.is_null() {
        if ty == "Windows.UI.Xaml.Controls.TextBlock" {
            log(&format!("tray registration skipped handle={} type='{}' name='{}' (no Foreground interface)", handle, ty, nm));
        }
        return;
    }
    let get_slot = if kind == 1 { 6 } else { 18 };
    let original = get_fg(iface as usize, get_slot);
    let count = {
        let mut list = TRAYS.lock().unwrap();
        if list.iter().any(|e| e.handle == handle) {
            0
        } else {
            list.push(TrayEntry {
                handle,
                target: iface as usize,
                original: original as usize,
                expected: 0,
                kind,
                name: format!("{}#{}", ty, nm),
            });
            list.len()
        }
    };
    if count == 0 {
        release(iface);
        if !original.is_null() {
            release(original);
        }
        return;
    }
    log(&format!(
        "register tray#{} handle={} type='{}' name='{}' kind={} original={:p}",
        count, handle, ty, nm, kind, original
    ));
    ensure_timer();
    NEED_APPLY.store(true, Ordering::SeqCst);
}

unsafe fn unregister_tray(handle: u64) {
    let removed = {
        let mut list = TRAYS.lock().unwrap();
        if let Some(pos) = list.iter().position(|e| e.handle == handle) {
            Some(list.remove(pos))
        } else {
            None
        }
    };
    if let Some(e) = removed {
        log(&format!("unregister tray handle={} {}", e.handle, e.name));
        release(e.target as *mut c_void);
        if e.original != 0 {
            release(e.original as *mut c_void);
        }
        if e.expected != 0 {
            release(e.expected as *mut c_void);
        }
    }
}

unsafe fn apply_tray(active: bool, brush: usize) -> (u32, u32) {
    if active && brush == 0 {
        return (0, 0);
    }
    let snapshot: Vec<(u64, usize, usize, u8, usize)> = {
        let list = TRAYS.lock().unwrap();
        list.iter().map(|e| (e.handle, e.target, e.original, e.kind, e.expected)).collect()
    };
    let mut applied = 0u32;
    let mut restored = 0u32;
    for (handle, target, original, kind, expected) in snapshot {
        let _target_hold = ComHold(add_ref_ptr(target as *mut c_void) as usize);
        let _orig_hold = ComHold(if original != 0 { add_ref_ptr(original as *mut c_void) as usize } else { 0 });
        let still_registered = { TRAYS.lock().unwrap().iter().any(|e| e.handle == handle) };
        if !still_registered {
            continue;
        }
        let slot = if kind == 1 { 7 } else { 19 };
        if active {
            let expected_unk = to_unknown(brush as *mut c_void);
            if put_fg(target, slot, brush) {
                applied += 1;
                let mut old_expected = 0usize;
                {
                    let mut list = TRAYS.lock().unwrap();
                    if let Some(e) = list.iter_mut().find(|e| e.handle == handle) {
                        old_expected = e.expected;
                        e.expected = expected_unk;
                    } else if expected_unk != 0 {
                        release(expected_unk as *mut c_void);
                    }
                }
                if old_expected != 0 {
                    release(old_expected as *mut c_void);
                }
            } else if expected_unk != 0 {
                release(expected_unk as *mut c_void);
            }
        } else {
            if expected == 0 {
                continue;
            }
            if put_fg(target, slot, original) {
                restored += 1;
                let mut old_expected = 0usize;
                {
                    let mut list = TRAYS.lock().unwrap();
                    if let Some(e) = list.iter_mut().find(|e| e.handle == handle) {
                        old_expected = e.expected;
                        e.expected = 0;
                    }
                }
                if old_expected != 0 {
                    release(old_expected as *mut c_void);
                }
            }
        }
    }
    (applied, restored)
}

unsafe fn detect_tray_drift() {
    if APPLY_BUSY.load(Ordering::SeqCst) {
        return;
    }
    let snap: Vec<(u64, usize, u8, usize)> = {
        let list = TRAYS.lock().unwrap();
        list.iter().filter(|e| e.expected != 0).map(|e| (e.handle, e.target, e.kind, e.expected)).collect()
    };
    if snap.is_empty() {
        return;
    }
    let mut drift = false;
    for (handle, target, kind, expected) in snap {
        let _hold = ComHold(add_ref_ptr(target as *mut c_void) as usize);
        let still_registered = { TRAYS.lock().unwrap().iter().any(|e| e.handle == handle) };
        if !still_registered {
            continue;
        }
        let slot = if kind == 1 { 6 } else { 18 };
        let cur = get_fg(target, slot);
        let cur_unk = if cur.is_null() {
            ptr::null_mut()
        } else {
            to_unknown(cur) as *mut c_void
        };
        if cur_unk.is_null() || cur_unk as usize != expected {
            drift = true;
            log(&format!("tray foreground drift detected expected={:#x} current={:#x}", expected, cur_unk as usize));
            if !cur_unk.is_null() {
                release(cur_unk);
            }
            break;
        }
        release(cur_unk);
    }
    if drift {
        NEED_APPLY.store(true, Ordering::SeqCst);
    }
}

unsafe fn ensure_timer() {
    if !TIMER_STARTED.swap(true, Ordering::SeqCst) {
        let id = SetTimer(ptr::null_mut(), 0, 120, Some(timer_proc));
        log(&format!("SetTimer id={}", id));
        if id == 0 {
            TIMER_STARTED.store(false, Ordering::SeqCst);
        }
    }
}

unsafe extern "system" fn timer_proc(_hwnd: *mut c_void, _msg: u32, _id: usize, _time: u32) {
    let raw = std::fs::read_to_string(cfg_path()).unwrap_or_default();
    let changed = {
        let mut last = LAST_RAW.lock().unwrap();
        if *last != raw {
            *last = raw;
            true
        } else {
            false
        }
    };
    let need_apply = NEED_APPLY.swap(false, Ordering::SeqCst);
    if APPLY_BUSY.load(Ordering::SeqCst) {
        // 正在写入 XAML 属性时触发的嵌套消息循环：不要重入 apply，记录待重刷由外层结束后处理
        if changed || need_apply {
            APPLY_PENDING.store(true, Ordering::SeqCst);
        }
        return;
    }
    if changed || need_apply {
        apply_current();
        return;
    }
    if MISSING_ORIGINAL.load(Ordering::SeqCst) {
        if capture_missing_originals() {
            NEED_APPLY.store(true, Ordering::SeqCst);
        }
    }
    // 每约 1 秒检查一次系统是否把任务栏 Fill 改回默认
    let tick = STATUS_TICK.fetch_add(1, Ordering::SeqCst);
    if tick % 8 == 0 {
        detect_fill_drift();
        detect_tray_drift();
    }
    if tick % 10 == 0 {
        // 心跳状态：每约 1.2 秒刷新一次时间戳，供掌外判断引擎是否在线
        let app = read_appearance();
        let alive = owner_alive(app.owner_pid);
        if app.enabled && !alive {
            // 对齐 TranslucentTB：掌外异常退出/被杀时自动把任务栏还原为系统默认外观
            let has_applied = SHAPES.lock().unwrap().iter().any(|e| e.expected != 0)
                || TRAYS.lock().unwrap().iter().any(|e| e.expected != 0);
            if has_applied {
                NEED_APPLY.store(true, Ordering::SeqCst);
            }
        }
        let effective = if app.enabled && alive { app.mode.clone() } else { "normal".to_string() };
        let list = SHAPES.lock().unwrap();
        let count = list.iter().filter(|e| !e.border).count();
        let border_count = list.iter().filter(|e| e.border).count();
        drop(list);
        let tray_count = TRAYS.lock().unwrap().len();
        let tray_written = TRAYS.lock().unwrap().iter().filter(|e| e.expected != 0).count();
        let status = format!(
            "pid={}\nattached=1\nfills={}\nborders={}\ntray={}\ntray_written={}\nmode={}\neffective={}\nowner_pid={}\nowner_alive={}\nupdated={}\n",
            std::process::id(),
            count,
            border_count,
            tray_count,
            tray_written,
            app.mode,
            effective,
            app.owner_pid,
            alive,
            SystemTime::now().duration_since(UNIX_EPOCH).map(|d| d.as_secs()).unwrap_or(0)
        );
        let _ = std::fs::write(status_path(), status);
    }
}

static EVENT_COUNT: AtomicU32 = AtomicU32::new(0);

unsafe extern "system" fn advise_on_change(
    _this: *mut c_void,
    relation: ParentChildRelation,
    element: VisualElement,
    mutation: i32,
) -> HRESULT {
    let n = EVENT_COUNT.fetch_add(1, Ordering::SeqCst);
    let ty = bstr_to_string(element.type_name);
    let nm = bstr_to_string(element.name);
    if n < 8 || (ty == "Taskbar.TaskbarFrame") || (nm == "BackgroundFill") || (nm == "BackgroundStroke") {
        log(&format!(
            "VTC #{} mut={} handle={} parent={} idx={} type='{}' name='{}' children={}",
            n, mutation, element.handle, relation.parent, relation.child_index, ty, nm, element.num_children
        ));
    }
    if mutation == 0 {
        // v18.48：维护视觉树节点快照，用于识别 SystemTray 子树（时间/日期、输入法、托盘图标）
        {
            let mut nodes = NODES.lock().unwrap();
            if let Some(e) = nodes.iter_mut().find(|e| e.0 == element.handle) {
                e.1 = relation.parent;
                e.2 = ty.clone();
                e.3 = nm.clone();
            } else {
                if nodes.len() > 6000 {
                    nodes.drain(0..1500);
                }
                nodes.push((element.handle, relation.parent, ty.clone(), nm.clone()));
            }
        }
        if ty == "Windows.UI.Xaml.Shapes.Rectangle" && nm == "BackgroundFill" {
            register_shape(element.handle, false);
        } else if ty == "Windows.UI.Xaml.Shapes.Rectangle" && nm == "BackgroundStroke" {
            register_shape(element.handle, true);
        }
        let eligible = ty == "Windows.UI.Xaml.Controls.TextBlock"
            || ty.ends_with(".FontIcon")
            || ty.ends_with(".SymbolIcon")
            || (ty.starts_with("SystemTray.") && ty != "SystemTray.SystemTrayFrame");
        if eligible && !ty.is_empty() && is_in_tray(element.handle) {
            register_tray(element.handle, &ty, &nm);
        }
    } else {
        // 移除事件只有 handle 有效（Type/Name 不可靠）
        if !ty.is_empty() || nm.is_empty() {
            let mut nodes = NODES.lock().unwrap();
            if let Some(pos) = nodes.iter().position(|e| e.0 == element.handle) {
                nodes.remove(pos);
            }
        }
        if SHAPES.lock().unwrap().iter().any(|e| e.handle == element.handle) {
            unregister_shape(element.handle);
        }
        if TRAYS.lock().unwrap().iter().any(|e| e.handle == element.handle) {
            unregister_tray(element.handle);
        }
    }
    S_OK
}

unsafe extern "system" fn advise_on_state(_this: *mut c_void, _el: u64, _state: i32, _ctx: *const u16) -> HRESULT {
    S_OK
}

// 读取 BackgroundFill 的填充画刷信息（只读探测）
unsafe fn probe_fill(diag: *mut c_void, handle: u64) {
    let vtbl = *(diag as *mut *const IXamlDiagnosticsVtbl);
    let mut obj: *mut c_void = ptr::null_mut();
    let hr = ((*vtbl).get_iinspectable_from_handle)(diag, handle, &mut obj);
    log(&format!("probe_fill: FromHandle hr=0x{:08X} obj={:p}", hr as u32, obj));
    if hr < 0 || obj.is_null() {
        return;
    }
    log(&format!("probe_fill: obj class={}", rt_class_name(obj)));
    let mut shape: *mut c_void = ptr::null_mut();
    let hr = qi(obj, &IID_ISHAPE, &mut shape);
    log(&format!("probe_fill: QI IShape hr=0x{:08X} shape={:p}", hr as u32, shape));
    if hr >= 0 && !shape.is_null() {
        let svtbl = *(shape as *mut *const IShapeVtbl);
        let mut fill: *mut c_void = ptr::null_mut();
        let hr = ((*svtbl).get_fill)(shape, &mut fill);
        log(&format!("probe_fill: get_Fill hr=0x{:08X} fill={:p}", hr as u32, fill));
        if hr >= 0 && !fill.is_null() {
            log(&format!("probe_fill: fill class={}", rt_class_name(fill)));
            let mut scb: *mut c_void = ptr::null_mut();
            let hr = qi(fill, &IID_ISOLID_COLOR_BRUSH, &mut scb);
            log(&format!("probe_fill: QI ISolidColorBrush hr=0x{:08X}", hr as u32));
            release(fill);
        }
        release(shape);
    }
    release(obj);
}

// ---------- 注入初始化 ----------
static INIT_TRIED: AtomicBool = AtomicBool::new(false);
static INIT_OK: AtomicBool = AtomicBool::new(false);
static DIAG_PTR: AtomicPtr<c_void> = AtomicPtr::new(ptr::null_mut());
static PROBE_COUNT: AtomicU32 = AtomicU32::new(0);
type InitFn = unsafe extern "system" fn(*const u16, u32, *const u16, *const u16, *const GUID, *const u16) -> HRESULT;

// 每次尝试必须在全新的线程上、用全新的连接名调用 InitializeXamlDiagnosticsEx（XAML 诊断每线程只能初始化一次）
unsafe extern "system" fn init_attempt(attempt_no: u32) -> u32 {
    // 获取自身模块路径；同时用 PIN 固定模块，避免 hook 卸载后 DLL 被卸载导致初始化线程访问已释放代码而崩溃资源管理器
    let mut hmod: HMODULE = ptr::null_mut();
    let flags = 0x4; // GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS：不提前 PIN，初始化成功由 XAML 诊断永久钉住；失败后卸载 hook 可让 DLL 干净卸载并在下一轮重新加载
    GetModuleHandleExW(flags, ZweiTapHookProc as *const u16, &mut hmod);
    let mut buf = [0u16; 1024];
    let n = GetModuleFileNameW(hmod, buf.as_mut_ptr(), buf.len() as u32) as usize;
    FreeLibrary(hmod); // 平衡 GetModuleHandleExW 的引用计数，失败后卸载 hook 才能让 DLL 真正卸载
    if n == 0 || n >= buf.len() {
        log("GetModuleFileNameW failed");
        return 1;
    }
    let self_path = &buf[..n];
    let mut self_path_z = self_path.to_vec();
    self_path_z.push(0);

    let rt = winrt();
    let _ = (rt.ro_initialize)(1); // RO_INIT_MULTITHREADED，每个新线程都需要初始化

    let xaml = LoadLibraryExW(wide("Windows.UI.Xaml.dll").as_ptr(), ptr::null_mut(), 0x800);
    if xaml.is_null() {
        log("LoadLibraryExW(Windows.UI.Xaml.dll) failed");
        return 1;
    }
    let init_ptr = GetProcAddress(xaml, b"InitializeXamlDiagnosticsEx\0".as_ptr());
    if init_ptr.is_null() {
        log("InitializeXamlDiagnosticsEx export missing");
        return 1;
    }
    let init_fn: InitFn = std::mem::transmute(init_ptr);
    let pid = GetCurrentProcessId();
    let ep = format!("VisualDiagConnection{}", attempt_no);
    let mut ep_w = wide(&ep);
    let hr = init_fn(
        ep_w.as_mut_ptr(),
        pid,
        ptr::null(),
        self_path_z.as_ptr(),
        &CLSID_ZWEI_TAP,
        ptr::null(),
    );
    if hr >= 0 {
        log(&format!("InitializeXamlDiagnosticsEx SUCCESS endpoint={} attempt={} self={}", ep, attempt_no, String::from_utf16_lossy(self_path)));
        INIT_OK.store(true, Ordering::SeqCst);
        return 0;
    }
    log(&format!("InitializeXamlDiagnosticsEx attempt={} endpoint={} -> hr=0x{:08X}", attempt_no, ep, hr as u32));
    1
}

unsafe extern "system" fn init_worker(_param: *mut c_void) -> u32 {
    // 每次 DLL 加载只尝试一次（自身运行在全新线程上）；失败由宿主卸载 hook 让 DLL 干净卸载后重新加载再试
    init_attempt(1);
    0
}

#[no_mangle]
pub unsafe extern "system" fn ZweiTapHookProc(code: i32, wparam: usize, lparam: isize) -> isize {
    if code >= 0 {
        if !INIT_TRIED.swap(true, Ordering::SeqCst) {
            log("hook proc invoked in target process; starting init worker");
            let _ = std::thread::Builder::new()
                .name("zwei-tap-init".into())
                .spawn(|| {
                    init_worker(ptr::null_mut());
                });
        }
        // 仅统计 hook 调用次数；实际探测由 AdviseVisualTreeChange 回调驱动
        let _ = PROBE_COUNT.fetch_add(1, Ordering::SeqCst);
    }
    CallNextHookEx(ptr::null_mut(), code, wparam, lparam)
}