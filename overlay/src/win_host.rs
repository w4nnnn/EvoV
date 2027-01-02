
use std::ffi::c_void;
use std::fs::{File, OpenOptions};
use std::io::{BufWriter, Write};
use std::mem::ManuallyDrop;
use std::path::PathBuf;
use std::sync::atomic::{AtomicBool, AtomicIsize, AtomicU32, AtomicUsize, Ordering};
use std::sync::Mutex;
use std::time::{Duration, Instant, SystemTime};

use crate::bridge_client;
use crate::ultralight::UltralightHost;
use crate::visor_renderer::VisorRenderer;

use windows::core::{s, HRESULT, Interface};
use windows::Win32::Foundation::{BOOL, HINSTANCE, HWND, LPARAM, LRESULT, WPARAM};
use windows::Win32::Graphics::Direct3D::{D3D_DRIVER_TYPE_HARDWARE, D3D_FEATURE_LEVEL_11_0};
use windows::Win32::Graphics::Direct3D11::{
    D3D11CreateDeviceAndSwapChain, ID3D11Device, ID3D11DeviceContext, ID3D11RenderTargetView,
    ID3D11Resource, D3D11_BOX, D3D11_CREATE_DEVICE_BGRA_SUPPORT, D3D11_SDK_VERSION,
};
use windows::Win32::Graphics::Dxgi::Common::{
    DXGI_FORMAT_R8G8B8A8_UNORM, DXGI_MODE_DESC, DXGI_SAMPLE_DESC,
};
use windows::Win32::Graphics::Dxgi::{
    IDXGISwapChain, DXGI_SWAP_CHAIN_DESC, DXGI_SWAP_EFFECT_DISCARD, DXGI_USAGE_RENDER_TARGET_OUTPUT,
};
use windows::Win32::System::LibraryLoader::GetModuleFileNameA;
use windows::Win32::System::Memory::{VirtualProtect, PAGE_EXECUTE_READWRITE, PAGE_PROTECTION_FLAGS};
use windows::Win32::UI::Input::KeyboardAndMouse::{GetAsyncKeyState, VK_F10, VK_F9};
use windows::Win32::UI::WindowsAndMessaging::{
    CallWindowProcW, CreateWindowExA, DestroyWindow, SetWindowLongPtrW, GWLP_WNDPROC, WM_CHAR,
    WM_KEYDOWN, WM_KEYUP, WNDPROC, WS_OVERLAPPEDWINDOW,
};

const DLL_PROCESS_ATTACH: u32 = 1;
const OFFLINE_HUD_URL: &str = "file:///ui/index.html";

fn read_external_shader() -> Option<String> {
    let path = BASE_DIR.lock().ok()?.as_ref()?.join("visor.hlsl");
    std::fs::read_to_string(path).ok()
}

type FnPresent = unsafe extern "system" fn(*mut c_void, u32, u32) -> HRESULT;
type FnOMSetRenderTargets = unsafe extern "system" fn(
    *mut c_void,
    u32,
    *const *mut c_void,
    *mut c_void,
);

static ORIG_PRESENT: AtomicUsize = AtomicUsize::new(0);
static ORIG_OM_SET_RT: AtomicUsize = AtomicUsize::new(0);
static ORIG_WNDPROC: AtomicIsize = AtomicIsize::new(0);
static HOOKED_HWND: AtomicIsize = AtomicIsize::new(0);
static PENDING_KEYS: Mutex<Vec<(i32, usize, isize, bool)>> = Mutex::new(Vec::new());

// Clean-world snapshot state shared between Present and OMSetRenderTargets hook (same DX11 render thread)
static IN_OVERLAY_DRAW: AtomicBool = AtomicBool::new(false);
static SNAP_ENABLED: AtomicBool = AtomicBool::new(false);
static BACKBUFFER_RAW: AtomicUsize = AtomicUsize::new(0);
static CLEAN_TEX_RAW: AtomicUsize = AtomicUsize::new(0);
static CLEAN_COPY_W: AtomicU32 = AtomicU32::new(0);
static CLEAN_COPY_Y: AtomicU32 = AtomicU32::new(0);
static CLEAN_COPY_H: AtomicU32 = AtomicU32::new(0);
static BB_BIND_COUNT_FRAME: AtomicU32 = AtomicU32::new(0);
static BB_SEEN_NO_DSV_FRAME: AtomicBool = AtomicBool::new(false);
static CLEAN_CAPTURED_FRAME: AtomicBool = AtomicBool::new(false);
static LOG_BB_BINDS_THIS_FRAME: AtomicBool = AtomicBool::new(false);

static HUD_VISIBLE: AtomicBool = AtomicBool::new(true);
static RELOAD_REQUESTED: AtomicBool = AtomicBool::new(false);
static SHADER_RELOAD_REQUESTED: AtomicBool = AtomicBool::new(false);
static RELOAD_COUNTER: AtomicUsize = AtomicUsize::new(0);

struct OverlayState {
    swap_chain_ptr: usize,
    device: ID3D11Device,
    context: ID3D11DeviceContext,
    renderer: VisorRenderer,
    ul: UltralightHost,
    width: u32,
    height: u32,
    frames_after_load: u32,
    hud_anim: f32,
    inv_anim: f32,
    npc_menu_anim: f32,
    parallax_x: f32,
    parallax_y: f32,
    last_frame_time: Instant,
    prev_mouse_x: i32,
    prev_mouse_y: i32,
    prev_lbutton: bool,
    prev_rbutton: bool,
    prev_interactive_open: bool,
    inv_wait_gen: u64,
    inv_opened_at: Instant,
    inv_frame_ready: bool,
}

unsafe impl Send for OverlayState {}

static STATE: Mutex<Option<OverlayState>> = Mutex::new(None);
static BASE_DIR: Mutex<Option<PathBuf>> = Mutex::new(None);
static LOG_FILE: Mutex<Option<BufWriter<File>>> = Mutex::new(None);

fn log_line(msg: &str) {
    let Ok(mut log_guard) = LOG_FILE.lock() else {
        return;
    };
    if log_guard.is_none() {
        let log_path = BASE_DIR
            .lock()
            .ok()
            .and_then(|g| g.as_ref().map(|d| d.join("overlay.log")));
        if let Some(path) = log_path {
            if let Ok(f) = OpenOptions::new().create(true).write(true).truncate(true).open(path) {
                *log_guard = Some(BufWriter::new(f));
            }
        }
    }
    if let Some(ref mut writer) = *log_guard {
        let _ = writeln!(writer, "[EvoV.Overlay] {msg}");
        let _ = writer.flush();
    }
}

fn spawn_hotkey_and_watcher_thread() {
    std::thread::spawn(|| {
        let mut prev_f10 = false;
        let mut prev_f9 = false;
        let base_dir_opt = BASE_DIR.lock().ok().and_then(|g| g.clone());
        let index_path = base_dir_opt.as_ref().map(|d| d.join("ui").join("index.html"));
        let shader_path = base_dir_opt.as_ref().map(|d| d.join("visor.hlsl"));
        let mut last_mtime: Option<SystemTime> = index_path
            .as_ref()
            .and_then(|p| std::fs::metadata(p).ok())
            .and_then(|m| m.modified().ok());
        let mut last_shader_mtime: Option<SystemTime> = shader_path
            .as_ref()
            .and_then(|p| std::fs::metadata(p).ok())
            .and_then(|m| m.modified().ok());
        let mut last_watch_check = Instant::now();

        loop {
            std::thread::sleep(Duration::from_millis(60));

            // Auto-reload offline UI and external visor.hlsl whenever updated on disk
            if last_watch_check.elapsed() >= Duration::from_millis(1000) {
                last_watch_check = Instant::now();
                if let Some(ref p) = index_path {
                    if let Ok(meta) = std::fs::metadata(p) {
                        if let Ok(mtime) = meta.modified() {
                            if last_mtime.map_or(true, |prev| mtime != prev) {
                                last_mtime = Some(mtime);
                                RELOAD_REQUESTED.store(true, Ordering::SeqCst);
                                log_line("Detected updated ui/index.html -> auto-reloading overlay UI");
                            }
                        }
                    }
                }
                if let Some(ref p) = shader_path {
                    if let Ok(meta) = std::fs::metadata(p) {
                        if let Ok(mtime) = meta.modified() {
                            if last_shader_mtime.map_or(true, |prev| mtime != prev) {
                                last_shader_mtime = Some(mtime);
                                SHADER_RELOAD_REQUESTED.store(true, Ordering::SeqCst);
                                log_line("Detected updated visor.hlsl -> auto-reloading DX11 shaders");
                            }
                        }
                    }
                }
            }

            unsafe {
                let f10 = (GetAsyncKeyState(VK_F10.0 as i32) as u16 & 0x8000) != 0;
                if f10 && !prev_f10 {
                    RELOAD_REQUESTED.store(true, Ordering::SeqCst);
                    SHADER_RELOAD_REQUESTED.store(true, Ordering::SeqCst);
                }
                prev_f10 = f10;

                let f9 = (GetAsyncKeyState(VK_F9.0 as i32) as u16 & 0x8000) != 0;
                if f9 && !prev_f9 {
                    let prev = HUD_VISIBLE.load(Ordering::Relaxed);
                    HUD_VISIBLE.store(!prev, Ordering::SeqCst);
                    log_line(&format!("HUD visibility toggled -> {}", !prev));
                }
                prev_f9 = f9;
            }
        }
    });
}

fn cockpit_inverse_uv(
    u: f32,
    v: f32,
    symmetric: bool,
    studio_single_wing: bool,
    single_visor: bool,
) -> (f32, f32) {
    if single_visor {
        let s = u * 2.0 - 1.0;
        let z_depth = 1.0 - 0.25 * (s * s);
        let src_u = 0.5 + (u - 0.5) * z_depth;
        let src_v = 0.5 + (v - 0.5) * z_depth;
        return (src_u.clamp(0.0, 1.0), src_v.clamp(0.0, 1.0));
    }
    let split_u: f32 = if studio_single_wing {
        0.34
    } else if symmetric {
        0.50
    } else {
        0.5810
    };
    const CAM_D: f32 = 0.90;
    let dx = u - split_u;
    let (cos_t, sin_t) = if studio_single_wing {
        if dx < 0.0 {
            (0.98768834_f32, 0.15643447_f32)
        } else {
            (1.0_f32, 0.0_f32)
        }
    } else if symmetric {
        if dx < 0.0 {
            (0.98768834_f32, 0.15643447_f32)
        } else {
            (0.98768834_f32, -0.15643447_f32)
        }
    } else if dx < 0.0 {
        (0.98768834_f32, 0.15643447_f32)
    } else {
        (0.97437006_f32, -0.22495105_f32)
    };
    let denom = (CAM_D * cos_t - dx * sin_t).max(0.05);
    let src_u = split_u + (dx * CAM_D) / denom;
    let src_v = 0.5 + (v - 0.5) * (CAM_D * cos_t) / denom;
    (src_u.clamp(0.0, 1.0), src_v.clamp(0.0, 1.0))
}

unsafe fn pump_pause_mouse_and_commands(
    st: &mut OverlayState,
    cockpit_3d: bool,
    studio_single_wing: bool,
    single_visor: bool,
) -> (f32, f32, bool) {
    let (cx_norm, cy_norm, lbtn, rbtn, wheel) = bridge_client::take_cursor_state();
    let screen_u = (cx_norm as f32 / 10000.0).clamp(0.0, 1.0);
    let screen_v = (cy_norm as f32 / 10000.0).clamp(0.0, 1.0);
    let (u, v) = if cockpit_3d {
        cockpit_inverse_uv(
            screen_u,
            screen_v,
            bridge_client::is_cockpit_symmetric(),
            studio_single_wing,
            single_visor,
        )
    } else {
        (screen_u, screen_v)
    };
    let x = ((u * st.width as f32).round() as i32).clamp(0, st.width as i32);
    let y = ((v * st.height as f32).round() as i32).clamp(0, st.height as i32);

    let btn_changed = lbtn != st.prev_lbutton || rbtn != st.prev_rbutton;
    let dx = (x - st.prev_mouse_x).abs();
    let dy = (y - st.prev_mouse_y).abs();
    if (x != st.prev_mouse_x || y != st.prev_mouse_y)
        && (btn_changed || st.prev_mouse_x < 0 || dx >= 2 || dy >= 2)
    {
        st.ul.fire_mouse_event(0, x, y, 0);
        st.prev_mouse_x = x;
        st.prev_mouse_y = y;
    }

    if lbtn != st.prev_lbutton {
        st.ul.fire_mouse_event(if lbtn { 1 } else { 2 }, x, y, 1);
        st.prev_lbutton = lbtn;
    }

    if rbtn != st.prev_rbutton {
        st.ul.fire_mouse_event(if rbtn { 1 } else { 2 }, x, y, 3);
        st.prev_rbutton = rbtn;
    }

    if wheel != 0 {
        st.ul.fire_scroll_event(0, wheel);
    }

    if let Ok(mut keys) = PENDING_KEYS.try_lock() {
        for (event_type, wparam, lparam, is_system) in keys.drain(..) {
            st.ul.fire_key_event(event_type, wparam, lparam, is_system);
        }
    }

    (screen_u, screen_v, lbtn || rbtn)
}

unsafe extern "system" fn hooked_wnd_proc(
    hwnd: HWND,
    msg: u32,
    wparam: WPARAM,
    lparam: LPARAM,
) -> LRESULT {
    let full_text_capture = bridge_client::is_studio_open() || bridge_client::is_cashier_open();
    let numeric_capture = !full_text_capture && bridge_client::is_inventory_open();
    if (full_text_capture || numeric_capture)
        && bridge_client::is_interactive_open()
        && bridge_client::is_hud_fresh(550)
    {
        match msg {
            WM_KEYDOWN | WM_KEYUP => {
                let vk = wparam.0 as u32;
                if bridge_client::should_forward_key_event(
                    full_text_capture,
                    numeric_capture,
                    false,
                    vk,
                ) {
                    let event_type = if msg == WM_KEYDOWN { 2 } else { 1 };
                    if let Ok(mut q) = PENDING_KEYS.try_lock() {
                        if q.len() < 128 {
                            q.push((event_type, wparam.0, lparam.0, false));
                        }
                    }
                    return LRESULT(0);
                }
            }
            WM_CHAR => {
                if bridge_client::should_forward_key_event(
                    full_text_capture,
                    numeric_capture,
                    true,
                    wparam.0 as u32,
                ) {
                    if wparam.0 >= 0x20 {
                        if let Ok(mut q) = PENDING_KEYS.try_lock() {
                            if q.len() < 128 {
                                q.push((3, wparam.0, lparam.0, false));
                            }
                        }
                    }
                    return LRESULT(0);
                }
            }
            _ => {}
        }
    }

    let orig_raw = ORIG_WNDPROC.load(Ordering::Acquire);
    let orig: WNDPROC = if orig_raw != 0 {
        Some(std::mem::transmute(orig_raw))
    } else {
        None
    };
    CallWindowProcW(orig, hwnd, msg, wparam, lparam)
}

unsafe fn ensure_wndproc_hook(hwnd: HWND) {
    let raw = hwnd.0 as isize;
    if raw == 0 || HOOKED_HWND.load(Ordering::Acquire) == raw {
        return;
    }
    let prev = SetWindowLongPtrW(hwnd, GWLP_WNDPROC, hooked_wnd_proc as *const () as isize);
    if prev != 0 {
        ORIG_WNDPROC.store(prev, Ordering::Release);
        HOOKED_HWND.store(raw, Ordering::Release);
        log_line("Installed WndProc keyboard hook for React text input.");
    }
}

unsafe extern "system" fn hooked_om_set_render_targets(
    ctx_ptr: *mut c_void,
    num_views: u32,
    pp_rtvs: *const *mut c_void,
    p_dsv: *mut c_void,
) {
    let orig: FnOMSetRenderTargets = std::mem::transmute(ORIG_OM_SET_RT.load(Ordering::Acquire));

    if SNAP_ENABLED.load(Ordering::Relaxed)
        && !IN_OVERLAY_DRAW.load(Ordering::Relaxed)
        && num_views >= 1
        && !pp_rtvs.is_null()
    {
        let bb_raw = BACKBUFFER_RAW.load(Ordering::Relaxed);
        let clean_raw = CLEAN_TEX_RAW.load(Ordering::Relaxed);
        if bb_raw != 0 && clean_raw != 0 {
            let first_rtv = *pp_rtvs;
            if !first_rtv.is_null() {
                let rtv = ManuallyDrop::new(ID3D11RenderTargetView::from_raw(first_rtv));
                if let Ok(res) = rtv.GetResource() {
                    if res.as_raw() as usize == bb_raw {
                        let bind_idx = BB_BIND_COUNT_FRAME.fetch_add(1, Ordering::Relaxed) + 1;
                        let has_dsv = !p_dsv.is_null();

                        if !has_dsv {
                            BB_SEEN_NO_DSV_FRAME.store(true, Ordering::Relaxed);
                        }

                        // Wait until PostFX/Tonemap (has_dsv=false) has written the clean 3D world
                        // to the backbuffer, then snapshot right when Scaleform/Minimap binds
                        // the backbuffer WITH a depth/stencil view (has_dsv=true) for radar clipping.
                        let mut did_snap = false;
                        if has_dsv
                            && BB_SEEN_NO_DSV_FRAME.load(Ordering::Relaxed)
                            && !CLEAN_CAPTURED_FRAME.load(Ordering::Relaxed)
                        {
                            let cw = CLEAN_COPY_W.load(Ordering::Relaxed);
                            let cy = CLEAN_COPY_Y.load(Ordering::Relaxed);
                            let ch = CLEAN_COPY_H.load(Ordering::Relaxed);
                            if cw > 0 && ch > 0 {
                                let ctx = ManuallyDrop::new(ID3D11DeviceContext::from_raw(ctx_ptr));
                                let dst = ManuallyDrop::new(ID3D11Resource::from_raw(clean_raw as *mut c_void));
                                let src_box = D3D11_BOX {
                                    left: 0,
                                    top: cy,
                                    front: 0,
                                    right: cw,
                                    bottom: cy + ch,
                                    back: 1,
                                };
                                ctx.CopySubresourceRegion(&*dst, 0, 0, 0, 0, &res, 0, Some(&src_box));
                                CLEAN_CAPTURED_FRAME.store(true, Ordering::Release);
                                did_snap = true;
                            }
                        }

                        if LOG_BB_BINDS_THIS_FRAME.load(Ordering::Relaxed) {
                            log_line(&format!(
                                "BB bind #{bind_idx} (views={num_views}, dsv={has_dsv}, snap={did_snap})"
                            ));
                        }
                    }
                }
            }
        }
    }

    orig(ctx_ptr, num_views, pp_rtvs, p_dsv);
}

unsafe fn ensure_om_set_rt_hook(context: &ID3D11DeviceContext) {
    if ORIG_OM_SET_RT.load(Ordering::Acquire) != 0 {
        return;
    }
    let ctx_raw = context.as_raw() as *mut *mut usize;
    let vtable = *ctx_raw;
    match patch_vtable_slot(vtable, 33, hooked_om_set_render_targets as *const () as usize) {
        Ok(orig) => {
            ORIG_OM_SET_RT.store(orig, Ordering::Release);
            log_line("DX11 DeviceContext VTable hook installed (OMSetRenderTargets[33]) for Clean World Snapshot.");
        }
        Err(e) => {
            log_line(&format!("OMSetRenderTargets[33] hook failed ({e}); using fallback visor"));
        }
    }
}

unsafe extern "system" fn hooked_present(
    swap_chain_ptr: *mut c_void,
    sync_interval: u32,
    flags: u32,
) -> HRESULT {
    let orig: FnPresent = std::mem::transmute(ORIG_PRESENT.load(Ordering::SeqCst));

    // Render while player is inside EvoV Sandbox, or has F7 Main Menu or EvoV Studio open (even in Story Mode)
    if bridge_client::is_sandbox_active() || bridge_client::is_menu_open() || bridge_client::is_studio_open() {
        if let Ok(mut guard) = STATE.try_lock() {
            let sc_addr = swap_chain_ptr as usize;
            let swap_chain: &IDXGISwapChain = std::mem::transmute(&swap_chain_ptr);

            if let Some(ref st) = *guard {
                if st.swap_chain_ptr != sc_addr {
                    log_line(&format!(
                        "SwapChain changed ({:#x} -> {:#x}), reinitializing VisorRenderer...",
                        st.swap_chain_ptr, sc_addr
                    ));
                    CLEAN_TEX_RAW.store(0, Ordering::SeqCst);
                    BACKBUFFER_RAW.store(0, Ordering::SeqCst);
                    *guard = None;
                }
            }

            if guard.is_none() {
                if let Ok(desc) = swap_chain.GetDesc() {
                    let width = desc.BufferDesc.Width.max(64);
                    let height = desc.BufferDesc.Height.max(64);

                    if let Ok(device) = swap_chain.GetDevice::<ID3D11Device>() {
                        if let Ok(context) = device.GetImmediateContext() {
                            let base_dir = BASE_DIR
                                .lock()
                                .ok()
                                .and_then(|g| g.clone())
                                .unwrap_or_else(|| PathBuf::from("evov_overlay"));

                            let initial_url = OFFLINE_HUD_URL;
                            let ext_hlsl = read_external_shader();
                            let renderer_res = VisorRenderer::new(&device, width, height, ext_hlsl.as_deref())
                                .or_else(|e| {
                                    log_line(&format!("External visor.hlsl failed ({e}); using embedded fallback"));
                                    VisorRenderer::new(&device, width, height, None)
                                });

                            match (
                                renderer_res,
                                UltralightHost::new(&base_dir, width, height, initial_url),
                            ) {
                                (Ok(renderer), Ok(ul)) => {
                                    ensure_om_set_rt_hook(&context);
                                    ensure_wndproc_hook(desc.OutputWindow);
                                    log_line(&format!(
                                        "Initialized Curved Visor HUD in Sandbox at {}x{} (sc={:#x}, url={})",
                                        width, height, sc_addr, initial_url
                                    ));
                                    *guard = Some(OverlayState {
                                        swap_chain_ptr: sc_addr,
                                        device,
                                        context,
                                        renderer,
                                        ul,
                                        width,
                                        height,
                                        frames_after_load: 0,
                                        hud_anim: 0.0,
                                        inv_anim: 0.0,
                                        npc_menu_anim: 0.0,
                                        parallax_x: 0.0,
                                        parallax_y: 0.0,
                                        last_frame_time: Instant::now(),
                                        prev_mouse_x: -1,
                                        prev_mouse_y: -1,
                                        prev_lbutton: false,
                                        prev_rbutton: false,
                                        prev_interactive_open: false,
                                        inv_wait_gen: 0,
                                        inv_opened_at: Instant::now(),
                                        inv_frame_ready: false,
                                    });
                                }
                                (Err(e), _) => log_line(&format!("VisorRenderer init failed: {e}")),
                                (_, Err(e)) => log_line(&format!("UltralightHost init failed: {e}")),
                            }
                        }
                    }
                }
            }

            if let Some(ref mut st) = *guard {
                if let Ok(desc) = swap_chain.GetDesc() {
                    let w = desc.BufferDesc.Width.max(64);
                    let h = desc.BufferDesc.Height.max(64);
                    if w != st.width || h != st.height {
                        CLEAN_TEX_RAW.store(0, Ordering::SeqCst);
                    }
                    if let Ok(true) = st.renderer.ensure_size(&st.device, w, h) {
                        st.ul.resize(w, h);
                        st.width = w;
                        st.height = h;
                        log_line(&format!("Resized Visor HUD to {}x{}", w, h));
                    }
                }

                if RELOAD_REQUESTED.swap(false, Ordering::SeqCst) {
                    let rev = RELOAD_COUNTER.fetch_add(1, Ordering::Relaxed) + 1;
                    let reload_url = format!("{OFFLINE_HUD_URL}?v={rev}");
                    st.ul.load_url(&reload_url);
                    st.frames_after_load = 0;
                    log_line(&format!("Reloaded HUD ({reload_url})"));
                }

                if SHADER_RELOAD_REQUESTED.swap(false, Ordering::SeqCst) {
                    if let Some(hlsl) = read_external_shader() {
                        match st.renderer.reload_shaders(&st.device, &hlsl) {
                            Ok(()) => log_line("Hot-reloaded DX11 shaders from visor.hlsl"),
                            Err(e) => log_line(&format!("Shader hot-reload failed (kept previous): {e}")),
                        }
                    }
                }

                st.frames_after_load = st.frames_after_load.saturating_add(1);
                if st.frames_after_load == 20 {
                    bridge_client::mark_dirty();
                }

                let t0 = Instant::now();
                let dt = st.last_frame_time.elapsed().as_secs_f32().clamp(0.001, 0.05);
                st.last_frame_time = t0;

                // Snapshot interactive flags BEFORE draining pending JSON so any bridge message
                // that flipped INTERACTIVE_OPEN=true (after setting DIRTY_INVENTORY/DIRTY_HUD)
                // is guaranteed to be dispatched via eval_js in this exact frame before capturing inv_wait_gen.
                let interactive_open =
                    bridge_client::is_interactive_open() && bridge_client::is_hud_fresh(550);
                let studio_3d = interactive_open && bridge_client::is_studio_open();
                let inventory_3d = interactive_open && bridge_client::is_inventory_open();
                let cockpit_3d = inventory_3d || studio_3d;

                if let Some(json) = bridge_client::take_pending_hud_json() {
                    let script = format!("window.__EVOV_HUD__&&window.__EVOV_HUD__({json});");
                    st.ul.eval_js(&script);
                }

                if let Some(json) = bridge_client::take_pending_inventory_json() {
                    let script = format!("window.__EVOV_INVENTORY__&&window.__EVOV_INVENTORY__({json});");
                    st.ul.eval_js(&script);
                }

                if let Some(json) = bridge_client::take_pending_npc_json() {
                    let script = format!("window.__EVOV_NPC__&&window.__EVOV_NPC__({json});");
                    st.ul.eval_js(&script);
                }

                if let Some(json) = bridge_client::take_pending_phone_json() {
                    let script = format!("window.__EVOV_PHONE__&&window.__EVOV_PHONE__({json});");
                    st.ul.eval_js(&script);
                }

                if let Some(json) = bridge_client::take_pending_menu_json() {
                    let script = format!("window.__EVOV_MENU__&&window.__EVOV_MENU__({json});");
                    st.ul.eval_js(&script);
                }

                if let Some(json) = bridge_client::take_pending_studio_json() {
                    let script = format!("window.__EVOV_STUDIO__&&window.__EVOV_STUDIO__({json});");
                    st.ul.eval_js(&script);
                }

                if interactive_open && !st.prev_interactive_open {
                    st.inv_wait_gen = st.ul.current_gen();
                    st.inv_opened_at = t0;
                    st.inv_frame_ready = false;
                    st.inv_anim = 0.0;
                }
                st.prev_interactive_open = interactive_open;

                let hud_toggle = HUD_VISIBLE.load(Ordering::Relaxed);
                let hud_active = !interactive_open
                    && hud_toggle
                    && bridge_client::is_hud_visible()
                    && bridge_client::is_hud_fresh(550);

                // Always upload newly finished worker frames before checking readiness
                if interactive_open || hud_active || st.hud_anim > 0.001 {
                    st.ul.tick_and_upload(&st.context, st.renderer.texture());
                }

                // Strictly wait until the Ultralight worker uploads the interactive frame matching
                // inv_wait_gen so PSInventoryCockpit never draws the stale SurvivalHud texture
                // during cold-start mount/layout.
                if interactive_open && !st.inv_frame_ready {
                    if st.ul.uploaded_gen() >= st.inv_wait_gen {
                        st.inv_frame_ready = true;
                        let wait_ms = st.inv_opened_at.elapsed().as_millis();
                        if wait_ms >= 150 {
                            log_line(&format!("Interactive frame ready after {wait_ms}ms"));
                        }
                    }
                }

                // Smooth GPU enter animation for interactive 3D Visor (360ms ease-out cubic for readable per-slot GPU stagger)
                if interactive_open && st.inv_frame_ready {
                    st.inv_anim = (st.inv_anim + dt / 0.36).min(1.0);
                } else if !interactive_open {
                    st.inv_anim = 0.0;
                    st.inv_frame_ready = false;
                    st.parallax_x = 0.0;
                    st.parallax_y = 0.0;
                    st.prev_lbutton = false;
                    st.prev_rbutton = false;
                    if let Ok(mut q) = PENDING_KEYS.try_lock() {
                        q.clear();
                    }
                }
                let inv_eased = 1.0 - (1.0 - st.inv_anim).powi(3);
                let inv_zoom_offset = (1.0 - inv_eased) * 0.045;

                let single_visor = inventory_3d && bridge_client::is_single_visor();
                let cursor_state = if interactive_open {
                    let (cu, cv, pressed) =
                        pump_pause_mouse_and_commands(st, cockpit_3d, studio_3d, single_visor);
                    let aspect = (st.width as f32) / (st.height.max(1) as f32);
                    [cu, cv, if pressed { 2.0 } else { 1.0 }, aspect]
                } else {
                    [0.5, 0.5, 0.0, 1.7777778]
                };

                // Smooth GPU enter (260ms) & exit (180ms) transition for the entire HUD overlay
                if hud_active {
                    st.hud_anim = (st.hud_anim + dt / 0.26).min(1.0);
                } else if interactive_open {
                    st.hud_anim = 0.0;
                } else {
                    st.hud_anim = (st.hud_anim - dt / 0.18).max(0.0);
                }
                let eased = 1.0 - (1.0 - st.hud_anim).powi(3);
                let hud_alpha = if interactive_open { inv_eased } else { eased };
                let slide_uv = if interactive_open {
                    inv_zoom_offset
                } else {
                    (1.0 - eased) * 0.016
                };
                let npc_menu_open = !interactive_open
                    && hud_active
                    && bridge_client::is_npc_menu_open();
                if npc_menu_open {
                    st.npc_menu_anim = (st.npc_menu_anim + dt / 0.26).min(1.0);
                } else {
                    st.npc_menu_anim = 0.0;
                }
                let npc_menu_eased = 1.0 - (1.0 - st.npc_menu_anim).powi(3);

                let phone_open = !interactive_open && hud_active && bridge_client::is_phone_open();
                let parallax_uv = if interactive_open {
                    [st.parallax_x, st.parallax_y]
                } else {
                    [npc_menu_eased, if phone_open { 1.0 } else { 0.0 }]
                };

                let warp_minimap = !interactive_open && (hud_active || st.hud_anim > 0.001);
                let clean_captured = CLEAN_CAPTURED_FRAME.swap(false, Ordering::AcqRel);
                let bb_binds = BB_BIND_COUNT_FRAME.swap(0, Ordering::AcqRel);
                BB_SEEN_NO_DSV_FRAME.store(false, Ordering::Relaxed);

                let (prompt_x, prompt_y, prompt_open) = bridge_client::get_npc_prompt_anchor();
                let npc_prompt = [
                    prompt_x,
                    prompt_y,
                    if !interactive_open && hud_active && prompt_open { 1.0 } else { 0.0 },
                    if studio_3d {
                        1.0
                    } else if single_visor {
                        0.25
                    } else if inventory_3d && bridge_client::is_cockpit_symmetric() {
                        0.50
                    } else {
                        0.0
                    },
                ];

                let should_draw = (interactive_open && st.inv_frame_ready) || (!interactive_open && st.hud_anim > 0.001);
                if should_draw {
                    IN_OVERLAY_DRAW.store(true, Ordering::SeqCst);
                    let bb_raw = st.renderer.draw(
                        &st.device,
                        &st.context,
                        swap_chain,
                        interactive_open,
                        cockpit_3d,
                        warp_minimap,
                        clean_captured,
                        hud_alpha,
                        slide_uv,
                        parallax_uv,
                        npc_prompt,
                        cursor_state,
                    );
                    IN_OVERLAY_DRAW.store(false, Ordering::SeqCst);

                    BACKBUFFER_RAW.store(bb_raw, Ordering::Relaxed);
                    if let Some((cw_raw, cw, cy, ch)) = st.renderer.clean_world_target_info() {
                        CLEAN_COPY_W.store(cw, Ordering::Relaxed);
                        CLEAN_COPY_Y.store(cy, Ordering::Relaxed);
                        CLEAN_COPY_H.store(ch, Ordering::Relaxed);
                        CLEAN_TEX_RAW.store(cw_raw, Ordering::Release);
                    }
                    SNAP_ENABLED.store(warp_minimap, Ordering::Release);
                } else {
                    SNAP_ENABLED.store(false, Ordering::Release);
                }

                // Log exact backbuffer bind sequence once (frame 60) for diagnostics
                LOG_BB_BINDS_THIS_FRAME.store(st.frames_after_load == 59, Ordering::Relaxed);

                let dt_ms = t0.elapsed().as_millis();

                if st.frames_after_load == 1 || st.frames_after_load == 5 || st.frames_after_load == 60 {
                    log_line(&format!(
                        "Sandbox render heartbeat OK (hud_frame={}, render_ms={}, bb_binds={}, clean_snap={})",
                        st.frames_after_load, dt_ms, bb_binds, clean_captured
                    ));
                }
            }
        }
    } else {
        SNAP_ENABLED.store(false, Ordering::Release);
        BB_BIND_COUNT_FRAME.store(0, Ordering::Relaxed);
        CLEAN_CAPTURED_FRAME.store(false, Ordering::Relaxed);
    }

    orig(swap_chain_ptr, sync_interval, flags)
}

unsafe fn patch_vtable_slot(vtable: *mut usize, index: usize, new_fn: usize) -> Result<usize, String> {
    let slot = vtable.add(index);
    let mut old_protect = PAGE_PROTECTION_FLAGS(0);
    VirtualProtect(
        slot as *const c_void,
        std::mem::size_of::<usize>(),
        PAGE_EXECUTE_READWRITE,
        &mut old_protect,
    )
    .map_err(|e| format!("VirtualProtect(RWX) failed: {e}"))?;

    let orig = *slot;
    *slot = new_fn;

    let mut dummy = PAGE_PROTECTION_FLAGS(0);
    let _ = VirtualProtect(
        slot as *const c_void,
        std::mem::size_of::<usize>(),
        old_protect,
        &mut dummy,
    );
    Ok(orig)
}

unsafe fn install_dx11_hooks() -> Result<(), String> {
    let dummy_hwnd = CreateWindowExA(
        Default::default(),
        s!("STATIC"),
        s!("EvoVOverlayDummy"),
        WS_OVERLAPPEDWINDOW,
        0,
        0,
        100,
        100,
        None,
        None,
        None,
        None,
    )
    .map_err(|e| format!("CreateWindowExA failed: {e}"))?;

    let desc = DXGI_SWAP_CHAIN_DESC {
        BufferDesc: DXGI_MODE_DESC {
            Width: 100,
            Height: 100,
            Format: DXGI_FORMAT_R8G8B8A8_UNORM,
            ..Default::default()
        },
        SampleDesc: DXGI_SAMPLE_DESC { Count: 1, Quality: 0 },
        BufferUsage: DXGI_USAGE_RENDER_TARGET_OUTPUT,
        BufferCount: 1,
        OutputWindow: dummy_hwnd,
        Windowed: BOOL(1),
        SwapEffect: DXGI_SWAP_EFFECT_DISCARD,
        Flags: 0,
    };

    let feature_levels = [D3D_FEATURE_LEVEL_11_0];
    let mut swap_chain: Option<IDXGISwapChain> = None;
    let mut device: Option<ID3D11Device> = None;
    let mut context: Option<ID3D11DeviceContext> = None;

    let res = D3D11CreateDeviceAndSwapChain(
        None,
        D3D_DRIVER_TYPE_HARDWARE,
        None,
        D3D11_CREATE_DEVICE_BGRA_SUPPORT,
        Some(&feature_levels),
        D3D11_SDK_VERSION,
        Some(&desc),
        Some(&mut swap_chain),
        Some(&mut device),
        None,
        Some(&mut context),
    );

    if let Err(e) = res {
        let _ = DestroyWindow(dummy_hwnd);
        return Err(format!("D3D11CreateDeviceAndSwapChain failed: {e}"));
    }

    let sc = swap_chain.ok_or("dummy SwapChain is None")?;
    let sc_raw = sc.as_raw() as *mut *mut usize;
    let vtable = *sc_raw;

    let orig_present = patch_vtable_slot(vtable, 8, hooked_present as *const () as usize)?;
    ORIG_PRESENT.store(orig_present, Ordering::SeqCst);

    drop(sc);
    drop(context);
    drop(device);
    let _ = DestroyWindow(dummy_hwnd);

    log_line("DX11 SwapChain VTable hook installed on Sandbox entry (Present[8]).");
    Ok(())
}

fn resolve_base_dir(hmodule: HINSTANCE) -> PathBuf {
    let mut buf = [0u8; 1024];
    let len = unsafe { GetModuleFileNameA(hmodule, &mut buf) } as usize;
    if len > 0 {
        let path_str = String::from_utf8_lossy(&buf[..len]).to_string();
        if let Some(parent) = PathBuf::from(path_str).parent() {
            return parent.join("evov_overlay");
        }
    }
    PathBuf::from("evov_overlay")
}

#[no_mangle]
pub unsafe extern "system" fn DllMain(
    hmodule: HINSTANCE,
    call_reason: u32,
    _reserved: *mut c_void,
) -> BOOL {
    if call_reason == DLL_PROCESS_ATTACH {
        let base_dir = resolve_base_dir(hmodule);
        if let Ok(mut g) = BASE_DIR.lock() {
            *g = Some(base_dir);
        }

        std::thread::spawn(|| {
            log_line("EvoV.Overlay.asi attached (dormant until EvoV Sandbox is entered).");
            bridge_client::spawn_bridge_thread();

            // Stay dormant (zero DX11/Ultralight calls) until player enters EvoV Sandbox or opens F7 Menu
            while !bridge_client::is_sandbox_active() && !bridge_client::is_menu_open() {
                std::thread::sleep(Duration::from_millis(300));
            }

            log_line("EvoV Sandbox entered -> activating DX11 Curved Visor HUD...");
            if let Err(e) = unsafe { install_dx11_hooks() } {
                log_line(&format!("Hook installation failed: {e}"));
            } else {
                spawn_hotkey_and_watcher_thread();
            }
        });
    }
    BOOL(1)
}
