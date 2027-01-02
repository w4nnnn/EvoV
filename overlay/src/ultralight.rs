use std::ffi::{c_char, c_void, CString};
use std::path::{Path, PathBuf};
use std::sync::mpsc::{self, Receiver, Sender};
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};
use windows::core::PCSTR;
use windows::Win32::Foundation::HMODULE;
use windows::Win32::Graphics::Direct3D11::{
    ID3D11DeviceContext, ID3D11Texture2D, D3D11_BOX,
};
use windows::Win32::System::LibraryLoader::{
    GetProcAddress, LoadLibraryExA, LOAD_WITH_ALTERED_SEARCH_PATH,
};

use crate::bridge_client;

#[repr(C)]
#[derive(Clone, Copy)]
pub struct ULIntRect {
    pub left: i32,
    pub top: i32,
    pub right: i32,
    pub bottom: i32,
}

type ULString = *mut c_void;
type ULConfig = *mut c_void;
type ULRenderer = *mut c_void;
type ULViewConfig = *mut c_void;
type ULView = *mut c_void;
type ULSurface = *mut c_void;
type ULMouseEvent = *mut c_void;
type ULScrollEvent = *mut c_void;
type ULKeyEvent = *mut c_void;

type FnEnableDefaultLogger = unsafe extern "C" fn(ULString);
type FnEnablePlatformFontLoader = unsafe extern "C" fn();
type FnEnablePlatformFileSystem = unsafe extern "C" fn(ULString);

type FnCreateString = unsafe extern "C" fn(*const c_char) -> ULString;
type FnDestroyString = unsafe extern "C" fn(ULString);
type FnStringGetData = unsafe extern "C" fn(ULString) -> *const c_char;
type FnStringGetLength = unsafe extern "C" fn(ULString) -> usize;
type FnCreateConfig = unsafe extern "C" fn() -> ULConfig;
type FnDestroyConfig = unsafe extern "C" fn(ULConfig);
type FnConfigSetResourcePathPrefix = unsafe extern "C" fn(ULConfig, ULString);
type FnCreateRenderer = unsafe extern "C" fn(ULConfig) -> ULRenderer;
type FnDestroyRenderer = unsafe extern "C" fn(ULRenderer);
type FnUpdate = unsafe extern "C" fn(ULRenderer);
type FnRefreshDisplay = unsafe extern "C" fn(ULRenderer, u32);
type FnRender = unsafe extern "C" fn(ULRenderer);

type FnCreateViewConfig = unsafe extern "C" fn() -> ULViewConfig;
type FnDestroyViewConfig = unsafe extern "C" fn(ULViewConfig);
type FnViewConfigSetIsAccelerated = unsafe extern "C" fn(ULViewConfig, bool);
type FnViewConfigSetIsTransparent = unsafe extern "C" fn(ULViewConfig, bool);
type FnCreateView = unsafe extern "C" fn(ULRenderer, u32, u32, ULViewConfig, *mut c_void) -> ULView;
type FnDestroyView = unsafe extern "C" fn(ULView);
type FnViewLoadURL = unsafe extern "C" fn(ULView, ULString);
type FnViewEvaluateScript = unsafe extern "C" fn(ULView, ULString, *mut ULString) -> ULString;
type FnViewResize = unsafe extern "C" fn(ULView, u32, u32);
type FnViewGetSurface = unsafe extern "C" fn(ULView) -> ULSurface;
type FnCreateMouseEvent = unsafe extern "C" fn(i32, i32, i32, i32) -> ULMouseEvent;
type FnDestroyMouseEvent = unsafe extern "C" fn(ULMouseEvent);
type FnViewFireMouseEvent = unsafe extern "C" fn(ULView, ULMouseEvent);
type FnCreateScrollEvent = unsafe extern "C" fn(i32, i32, i32) -> ULScrollEvent;
type FnDestroyScrollEvent = unsafe extern "C" fn(ULScrollEvent);
type FnViewFireScrollEvent = unsafe extern "C" fn(ULView, ULScrollEvent);
type FnCreateKeyEventWindows = unsafe extern "C" fn(i32, usize, isize, bool) -> ULKeyEvent;
type FnDestroyKeyEvent = unsafe extern "C" fn(ULKeyEvent);
type FnViewFireKeyEvent = unsafe extern "C" fn(ULView, ULKeyEvent);
type FnViewFocus = unsafe extern "C" fn(ULView);

type FnSurfaceGetWidth = unsafe extern "C" fn(ULSurface) -> u32;
type FnSurfaceGetHeight = unsafe extern "C" fn(ULSurface) -> u32;
type FnSurfaceGetRowBytes = unsafe extern "C" fn(ULSurface) -> u32;
type FnSurfaceGetDirtyBounds = unsafe extern "C" fn(ULSurface) -> ULIntRect;
type FnSurfaceClearDirtyBounds = unsafe extern "C" fn(ULSurface);
type FnSurfaceLockPixels = unsafe extern "C" fn(ULSurface) -> *mut c_void;
type FnSurfaceUnlockPixels = unsafe extern "C" fn(ULSurface);
type FnIntRectIsEmpty = unsafe extern "C" fn(ULIntRect) -> bool;

struct UlApi {
    _appcore: HMODULE,
    _ultralight: HMODULE,
    enable_default_logger: FnEnableDefaultLogger,
    enable_platform_font_loader: FnEnablePlatformFontLoader,
    enable_platform_file_system: FnEnablePlatformFileSystem,
    create_string: FnCreateString,
    destroy_string: FnDestroyString,
    string_get_data: FnStringGetData,
    string_get_length: FnStringGetLength,
    create_config: FnCreateConfig,
    destroy_config: FnDestroyConfig,
    config_set_resource_path_prefix: FnConfigSetResourcePathPrefix,
    create_renderer: FnCreateRenderer,
    destroy_renderer: FnDestroyRenderer,
    update: FnUpdate,
    refresh_display: FnRefreshDisplay,
    render: FnRender,
    create_view_config: FnCreateViewConfig,
    destroy_view_config: FnDestroyViewConfig,
    view_config_set_is_accelerated: FnViewConfigSetIsAccelerated,
    view_config_set_is_transparent: FnViewConfigSetIsTransparent,
    create_view: FnCreateView,
    destroy_view: FnDestroyView,
    view_load_url: FnViewLoadURL,
    view_evaluate_script: FnViewEvaluateScript,
    view_resize: FnViewResize,
    view_get_surface: FnViewGetSurface,
    create_mouse_event: FnCreateMouseEvent,
    destroy_mouse_event: FnDestroyMouseEvent,
    view_fire_mouse_event: FnViewFireMouseEvent,
    create_scroll_event: FnCreateScrollEvent,
    destroy_scroll_event: FnDestroyScrollEvent,
    view_fire_scroll_event: FnViewFireScrollEvent,
    create_key_event_windows: FnCreateKeyEventWindows,
    destroy_key_event: FnDestroyKeyEvent,
    view_fire_key_event: FnViewFireKeyEvent,
    view_focus: FnViewFocus,
    surface_get_width: FnSurfaceGetWidth,
    surface_get_height: FnSurfaceGetHeight,
    surface_get_row_bytes: FnSurfaceGetRowBytes,
    surface_get_dirty_bounds: FnSurfaceGetDirtyBounds,
    surface_clear_dirty_bounds: FnSurfaceClearDirtyBounds,
    surface_lock_pixels: FnSurfaceLockPixels,
    surface_unlock_pixels: FnSurfaceUnlockPixels,
    int_rect_is_empty: FnIntRectIsEmpty,
}

unsafe fn load_sym<T>(module: HMODULE, name: &str) -> Result<T, String> {
    let c_name = CString::new(name).map_err(|_| format!("invalid symbol name: {name}"))?;
    let proc = GetProcAddress(module, PCSTR(c_name.as_ptr() as *const u8))
        .ok_or_else(|| format!("missing export {name}"))?;
    Ok(std::mem::transmute_copy(&proc))
}

unsafe fn load_dll(path: &Path) -> Result<HMODULE, String> {
    let s = path.to_string_lossy();
    let c_path = CString::new(s.as_ref()).map_err(|_| format!("invalid dll path: {s}"))?;
    LoadLibraryExA(
        PCSTR(c_path.as_ptr() as *const u8),
        None,
        LOAD_WITH_ALTERED_SEARCH_PATH,
    )
    .map_err(|e| format!("LoadLibraryExA({s}) failed: {e}"))
}

enum UlCommand {
    LoadUrl(String),
    EvalJs(String, u64),
    Resize(u32, u32),
    Mouse { event_type: i32, x: i32, y: i32, button: i32 },
    Scroll { delta_x: i32, delta_y: i32 },
    Key { event_type: i32, wparam: usize, lparam: isize, is_system: bool },
    Shutdown,
}

struct SharedFrameBuffer {
    width: u32,
    height: u32,
    row_bytes: u32,
    pixels: Vec<u8>,
    has_dirty: bool,
    full_upload: bool,
    dirty_left: u32,
    dirty_top: u32,
    dirty_right: u32,
    dirty_bottom: u32,
    rendered_gen: u64,
}

impl SharedFrameBuffer {
    fn new(width: u32, height: u32) -> Self {
        let row_bytes = width.saturating_mul(4);
        Self {
            width,
            height,
            row_bytes,
            pixels: vec![0u8; (row_bytes as usize) * (height as usize)],
            has_dirty: false,
            full_upload: false,
            dirty_left: 0,
            dirty_top: 0,
            dirty_right: 0,
            dirty_bottom: 0,
            rendered_gen: 0,
        }
    }

    fn ensure_size(&mut self, width: u32, height: u32) {
        if self.width != width || self.height != height {
            self.width = width;
            self.height = height;
            self.row_bytes = width.saturating_mul(4);
            self.pixels.resize((self.row_bytes as usize) * (height as usize), 0);
            self.has_dirty = false;
            self.full_upload = true;
            self.dirty_left = 0;
            self.dirty_top = 0;
            self.dirty_right = width;
            self.dirty_bottom = height;
        }
    }

    fn union_dirty(&mut self, left: u32, top: u32, right: u32, bottom: u32) {
        if right <= left || bottom <= top {
            return;
        }
        if !self.has_dirty {
            self.dirty_left = left;
            self.dirty_top = top;
            self.dirty_right = right;
            self.dirty_bottom = bottom;
            self.has_dirty = true;
        } else {
            self.dirty_left = self.dirty_left.min(left);
            self.dirty_top = self.dirty_top.min(top);
            self.dirty_right = self.dirty_right.max(right);
            self.dirty_bottom = self.dirty_bottom.max(bottom);
        }
    }
}

struct WorkerState {
    api: UlApi,
    renderer: ULRenderer,
    view: ULView,
    width: u32,
    height: u32,
    force_full_upload: bool,
    was_interactive_open: bool,
    last_refresh: Instant,
    processed_gen: u64,
    last_rendered_gen: u64,
}

impl WorkerState {
    unsafe fn new(base_dir: &Path, width: u32, height: u32, initial_url: &str) -> Result<Self, String> {
        let _ul_core = load_dll(&base_dir.join("UltralightCore.dll"))?;
        let _webcore = load_dll(&base_dir.join("WebCore.dll"))?;
        let ultralight = load_dll(&base_dir.join("Ultralight.dll"))?;
        let appcore = load_dll(&base_dir.join("AppCore.dll"))?;

        let api = UlApi {
            _appcore: appcore,
            _ultralight: ultralight,
            enable_default_logger: load_sym(appcore, "ulEnableDefaultLogger")?,
            enable_platform_font_loader: load_sym(appcore, "ulEnablePlatformFontLoader")?,
            enable_platform_file_system: load_sym(appcore, "ulEnablePlatformFileSystem")?,
            create_string: load_sym(ultralight, "ulCreateString")?,
            destroy_string: load_sym(ultralight, "ulDestroyString")?,
            string_get_data: load_sym(ultralight, "ulStringGetData")?,
            string_get_length: load_sym(ultralight, "ulStringGetLength")?,
            create_config: load_sym(ultralight, "ulCreateConfig")?,
            destroy_config: load_sym(ultralight, "ulDestroyConfig")?,
            config_set_resource_path_prefix: load_sym(ultralight, "ulConfigSetResourcePathPrefix")?,
            create_renderer: load_sym(ultralight, "ulCreateRenderer")?,
            destroy_renderer: load_sym(ultralight, "ulDestroyRenderer")?,
            update: load_sym(ultralight, "ulUpdate")?,
            refresh_display: load_sym(ultralight, "ulRefreshDisplay")?,
            render: load_sym(ultralight, "ulRender")?,
            create_view_config: load_sym(ultralight, "ulCreateViewConfig")?,
            destroy_view_config: load_sym(ultralight, "ulDestroyViewConfig")?,
            view_config_set_is_accelerated: load_sym(ultralight, "ulViewConfigSetIsAccelerated")?,
            view_config_set_is_transparent: load_sym(ultralight, "ulViewConfigSetIsTransparent")?,
            create_view: load_sym(ultralight, "ulCreateView")?,
            destroy_view: load_sym(ultralight, "ulDestroyView")?,
            view_load_url: load_sym(ultralight, "ulViewLoadURL")?,
            view_evaluate_script: load_sym(ultralight, "ulViewEvaluateScript")?,
            view_resize: load_sym(ultralight, "ulViewResize")?,
            view_get_surface: load_sym(ultralight, "ulViewGetSurface")?,
            create_mouse_event: load_sym(ultralight, "ulCreateMouseEvent")?,
            destroy_mouse_event: load_sym(ultralight, "ulDestroyMouseEvent")?,
            view_fire_mouse_event: load_sym(ultralight, "ulViewFireMouseEvent")?,
            create_scroll_event: load_sym(ultralight, "ulCreateScrollEvent")?,
            destroy_scroll_event: load_sym(ultralight, "ulDestroyScrollEvent")?,
            view_fire_scroll_event: load_sym(ultralight, "ulViewFireScrollEvent")?,
            create_key_event_windows: load_sym(ultralight, "ulCreateKeyEventWindows")?,
            destroy_key_event: load_sym(ultralight, "ulDestroyKeyEvent")?,
            view_fire_key_event: load_sym(ultralight, "ulViewFireKeyEvent")?,
            view_focus: load_sym(ultralight, "ulViewFocus")?,
            surface_get_width: load_sym(ultralight, "ulSurfaceGetWidth")?,
            surface_get_height: load_sym(ultralight, "ulSurfaceGetHeight")?,
            surface_get_row_bytes: load_sym(ultralight, "ulSurfaceGetRowBytes")?,
            surface_get_dirty_bounds: load_sym(ultralight, "ulSurfaceGetDirtyBounds")?,
            surface_clear_dirty_bounds: load_sym(ultralight, "ulSurfaceClearDirtyBounds")?,
            surface_lock_pixels: load_sym(ultralight, "ulSurfaceLockPixels")?,
            surface_unlock_pixels: load_sym(ultralight, "ulSurfaceUnlockPixels")?,
            int_rect_is_empty: load_sym(ultralight, "ulIntRectIsEmpty")?,
        };

        let log_path = base_dir.join("ultralight.log");
        let ul_log = Self::make_ul_string(&api, &log_path.to_string_lossy());
        (api.enable_default_logger)(ul_log);
        (api.destroy_string)(ul_log);

        (api.enable_platform_font_loader)();

        let ul_base = Self::make_ul_string(&api, &base_dir.to_string_lossy());
        (api.enable_platform_file_system)(ul_base);
        (api.destroy_string)(ul_base);

        let config = (api.create_config)();
        let res_prefix = Self::make_ul_string(&api, "resources/");
        (api.config_set_resource_path_prefix)(config, res_prefix);
        (api.destroy_string)(res_prefix);

        let renderer = (api.create_renderer)(config);
        (api.destroy_config)(config);
        if renderer.is_null() {
            return Err("ulCreateRenderer returned null".to_string());
        }

        let view_cfg = (api.create_view_config)();
        (api.view_config_set_is_accelerated)(view_cfg, false);
        (api.view_config_set_is_transparent)(view_cfg, true);

        let w = width.max(64);
        let h = height.max(64);
        let view = (api.create_view)(renderer, w, h, view_cfg, std::ptr::null_mut());
        (api.destroy_view_config)(view_cfg);
        if view.is_null() {
            (api.destroy_renderer)(renderer);
            return Err("ulCreateView returned null".to_string());
        }
        (api.view_focus)(view);

        let mut st = Self {
            api,
            renderer,
            view,
            width: w,
            height: h,
            force_full_upload: true,
            was_interactive_open: false,
            last_refresh: Instant::now() - Duration::from_millis(50),
            processed_gen: 0,
            last_rendered_gen: 0,
        };
        st.load_url(initial_url);
        Ok(st)
    }

    unsafe fn make_ul_string(api: &UlApi, text: &str) -> ULString {
        let c = CString::new(text).unwrap_or_else(|_| CString::new("").unwrap());
        (api.create_string)(c.as_ptr())
    }

    unsafe fn load_url(&mut self, url: &str) {
        let s = Self::make_ul_string(&self.api, url);
        (self.api.view_load_url)(self.view, s);
        (self.api.destroy_string)(s);
        self.force_full_upload = true;
    }

    unsafe fn eval_js(&mut self, script: &str) {
        let js = Self::make_ul_string(&self.api, script);
        let mut exc: ULString = std::ptr::null_mut();
        let res = (self.api.view_evaluate_script)(self.view, js, &mut exc);
        (self.api.destroy_string)(js);
        if !res.is_null() {
            (self.api.destroy_string)(res);
        }
        if !exc.is_null() {
            (self.api.destroy_string)(exc);
        }
    }

    unsafe fn eval_js_string(&mut self, script: &str) -> Option<String> {
        let js = Self::make_ul_string(&self.api, script);
        let mut exc: ULString = std::ptr::null_mut();
        let res = (self.api.view_evaluate_script)(self.view, js, &mut exc);
        (self.api.destroy_string)(js);
        let mut out = None;
        if !res.is_null() {
            let len = (self.api.string_get_length)(res);
            let data = (self.api.string_get_data)(res) as *const u8;
            if len > 0 && !data.is_null() {
                let bytes = std::slice::from_raw_parts(data, len);
                out = Some(String::from_utf8_lossy(bytes).into_owned());
            }
            (self.api.destroy_string)(res);
        }
        if !exc.is_null() {
            (self.api.destroy_string)(exc);
        }
        out
    }

    unsafe fn fire_mouse_event(&mut self, event_type: i32, x: i32, y: i32, button: i32) {
        if event_type == 1 {
            (self.api.view_focus)(self.view);
        }
        let evt = (self.api.create_mouse_event)(event_type, x, y, button);
        if !evt.is_null() {
            (self.api.view_fire_mouse_event)(self.view, evt);
            (self.api.destroy_mouse_event)(evt);
        }
    }

    unsafe fn fire_scroll_event(&mut self, delta_x: i32, delta_y: i32) {
        let evt = (self.api.create_scroll_event)(0, delta_x, delta_y);
        if !evt.is_null() {
            (self.api.view_fire_scroll_event)(self.view, evt);
            (self.api.destroy_scroll_event)(evt);
        }
    }

    unsafe fn fire_key_event(&mut self, event_type: i32, wparam: usize, lparam: isize, is_system: bool) {
        let evt = (self.api.create_key_event_windows)(event_type, wparam, lparam, is_system);
        if !evt.is_null() {
            (self.api.view_fire_key_event)(self.view, evt);
            (self.api.destroy_key_event)(evt);
        }
    }

    unsafe fn resize(&mut self, width: u32, height: u32) {
        let w = width.max(64);
        let h = height.max(64);
        if w != self.width || h != self.height {
            self.width = w;
            self.height = h;
            (self.api.view_resize)(self.view, w, h);
            self.force_full_upload = true;
        }
    }

    unsafe fn step_and_copy(&mut self, shared: &Arc<Mutex<SharedFrameBuffer>>) {
        (self.api.update)(self.renderer);

        let interactive_open = bridge_client::is_interactive_open();
        if interactive_open {
            if let Some(batch) =
                self.eval_js_string("window.__EVOV_DRAIN_CMDS__?window.__EVOV_DRAIN_CMDS__():''")
            {
                for line in batch.lines() {
                    let trimmed = line.trim();
                    if !trimmed.is_empty() {
                        bridge_client::enqueue_outgoing(trimmed.to_string());
                    }
                }
            }
        } else if self.was_interactive_open {
            let _ = self.eval_js_string("window.__EVOV_DRAIN_CMDS__?window.__EVOV_DRAIN_CMDS__():''");
        }
        self.was_interactive_open = interactive_open;

        let now = Instant::now();
        let has_unrendered_js = self.processed_gen > self.last_rendered_gen;
        if !self.force_full_upload
            && !has_unrendered_js
            && now.duration_since(self.last_refresh) < Duration::from_millis(16)
        {
            return;
        }
        self.last_refresh = now;

        (self.api.refresh_display)(self.renderer, 0);
        (self.api.render)(self.renderer);

        let surface = (self.api.view_get_surface)(self.view);
        if surface.is_null() {
            return;
        }

        let dirty = (self.api.surface_get_dirty_bounds)(surface);
        let is_empty = (self.api.int_rect_is_empty)(dirty);
        if is_empty && !self.force_full_upload {
            if self.processed_gen > self.last_rendered_gen {
                if let Ok(mut fb) = shared.lock() {
                    fb.rendered_gen = self.processed_gen;
                }
                self.last_rendered_gen = self.processed_gen;
            }
            return;
        }

        let sw = (self.api.surface_get_width)(surface);
        let sh = (self.api.surface_get_height)(surface);
        let src_row_bytes = (self.api.surface_get_row_bytes)(surface) as usize;
        if sw != self.width || sh != self.height || src_row_bytes == 0 {
            return;
        }

        let pixels = (self.api.surface_lock_pixels)(surface) as *const u8;
        if !pixels.is_null() {
            if let Ok(mut fb) = shared.lock() {
                fb.ensure_size(sw, sh);
                let dst_row_bytes = fb.row_bytes as usize;
                let copy_row_bytes = src_row_bytes.min(dst_row_bytes);

                if self.force_full_upload || fb.full_upload {
                    if src_row_bytes == dst_row_bytes {
                        let total = dst_row_bytes * (sh as usize);
                        std::ptr::copy_nonoverlapping(pixels, fb.pixels.as_mut_ptr(), total);
                    } else {
                        for row in 0..(sh as usize) {
                            std::ptr::copy_nonoverlapping(
                                pixels.add(row * src_row_bytes),
                                fb.pixels.as_mut_ptr().add(row * dst_row_bytes),
                                copy_row_bytes,
                            );
                        }
                    }
                    fb.full_upload = true;
                    fb.has_dirty = true;
                    fb.dirty_left = 0;
                    fb.dirty_top = 0;
                    fb.dirty_right = sw;
                    fb.dirty_bottom = sh;
                    fb.rendered_gen = self.processed_gen;
                    self.last_rendered_gen = self.processed_gen;
                    self.force_full_upload = false;
                } else {
                    let left = (dirty.left.max(0) as u32).min(sw);
                    let top = (dirty.top.max(0) as u32).min(sh);
                    let right = (dirty.right.max(0) as u32).min(sw);
                    let bottom = (dirty.bottom.max(0) as u32).min(sh);
                    if right > left && bottom > top {
                        let span_bytes = ((right - left) as usize) * 4;
                        let col_offset = (left as usize) * 4;
                        for row in (top as usize)..(bottom as usize) {
                            std::ptr::copy_nonoverlapping(
                                pixels.add(row * src_row_bytes + col_offset),
                                fb.pixels.as_mut_ptr().add(row * dst_row_bytes + col_offset),
                                span_bytes,
                            );
                        }
                        fb.union_dirty(left, top, right, bottom);
                        fb.rendered_gen = self.processed_gen;
                        self.last_rendered_gen = self.processed_gen;
                    }
                }
            }
            (self.api.surface_unlock_pixels)(surface);
        }

        (self.api.surface_clear_dirty_bounds)(surface);
    }
}

impl Drop for WorkerState {
    fn drop(&mut self) {
        unsafe {
            if !self.view.is_null() {
                (self.api.destroy_view)(self.view);
            }
            if !self.renderer.is_null() {
                (self.api.destroy_renderer)(self.renderer);
            }
        }
    }
}

fn run_worker_loop(
    mut worker: WorkerState,
    rx: Receiver<UlCommand>,
    shared: Arc<Mutex<SharedFrameBuffer>>,
) {
    let mut pending_cmds: Vec<UlCommand> = Vec::with_capacity(32);

    loop {
        match rx.recv_timeout(Duration::from_millis(4)) {
            Ok(cmd) => pending_cmds.push(cmd),
            Err(mpsc::RecvTimeoutError::Timeout) => {}
            Err(mpsc::RecvTimeoutError::Disconnected) => break,
        }
        while let Ok(cmd) = rx.try_recv() {
            pending_cmds.push(cmd);
        }

        // Coalesce consecutive MouseMove and Scroll events so rapid wheel/cursor bursts
        // never build up a multi-frame CPU rasterization backlog.
        let mut shutdown = false;
        let mut pending_move: Option<(i32, i32)> = None;
        let mut scroll_dx: i32 = 0;
        let mut scroll_dy: i32 = 0;

        unsafe {
            for cmd in pending_cmds.drain(..) {
                match cmd {
                    UlCommand::Mouse { event_type: 0, x, y, button: 0 } => {
                        pending_move = Some((x, y));
                    }
                    UlCommand::Scroll { delta_x, delta_y } => {
                        scroll_dx = scroll_dx.saturating_add(delta_x);
                        scroll_dy = scroll_dy.saturating_add(delta_y);
                    }
                    other => {
                        if let Some((mx, my)) = pending_move.take() {
                            worker.fire_mouse_event(0, mx, my, 0);
                        }
                        if scroll_dx != 0 || scroll_dy != 0 {
                            worker.fire_scroll_event(scroll_dx, scroll_dy);
                            scroll_dx = 0;
                            scroll_dy = 0;
                        }
                        match other {
                            UlCommand::LoadUrl(url) => worker.load_url(&url),
                            UlCommand::EvalJs(js, gen) => {
                                worker.eval_js(&js);
                                worker.processed_gen = worker.processed_gen.max(gen);
                            }
                            UlCommand::Resize(w, h) => worker.resize(w, h),
                            UlCommand::Mouse { event_type, x, y, button } => {
                                worker.fire_mouse_event(event_type, x, y, button);
                            }
                            UlCommand::Key { event_type, wparam, lparam, is_system } => {
                                worker.fire_key_event(event_type, wparam, lparam, is_system);
                            }
                            UlCommand::Shutdown => {
                                shutdown = true;
                                break;
                            }
                            UlCommand::Scroll { .. } => {}
                        }
                    }
                }
            }

            if shutdown {
                break;
            }

            if let Some((mx, my)) = pending_move.take() {
                worker.fire_mouse_event(0, mx, my, 0);
            }
            if scroll_dx != 0 || scroll_dy != 0 {
                worker.fire_scroll_event(scroll_dx, scroll_dy);
            }

            worker.step_and_copy(&shared);
        }
    }
}

pub struct UltralightHost {
    tx: Sender<UlCommand>,
    shared: Arc<Mutex<SharedFrameBuffer>>,
    width: u32,
    height: u32,
    sent_gen: u64,
    uploaded_gen: u64,
}

unsafe impl Send for UltralightHost {}

impl UltralightHost {
    pub unsafe fn new(
        base_dir: &Path,
        width: u32,
        height: u32,
        initial_url: &str,
    ) -> Result<Self, String> {
        let w = width.max(64);
        let h = height.max(64);
        let base_dir_owned: PathBuf = base_dir.to_path_buf();
        let initial_url_owned = initial_url.to_string();

        let (tx, rx) = mpsc::channel::<UlCommand>();
        let (init_tx, init_rx) = mpsc::sync_channel::<Result<(), String>>(1);
        let shared = Arc::new(Mutex::new(SharedFrameBuffer::new(w, h)));
        let shared_worker = Arc::clone(&shared);

        std::thread::Builder::new()
            .name("evov-ultralight-worker".to_string())
            .spawn(move || {
                match unsafe { WorkerState::new(&base_dir_owned, w, h, &initial_url_owned) } {
                    Ok(worker) => {
                        let _ = init_tx.send(Ok(()));
                        run_worker_loop(worker, rx, shared_worker);
                    }
                    Err(e) => {
                        let _ = init_tx.send(Err(e));
                    }
                }
            })
            .map_err(|e| format!("Failed to spawn Ultralight worker thread: {e}"))?;

        match init_rx.recv_timeout(Duration::from_secs(10)) {
            Ok(Ok(())) => Ok(Self { tx, shared, width: w, height: h, sent_gen: 0, uploaded_gen: 0 }),
            Ok(Err(e)) => Err(e),
            Err(_) => Err("Timed out waiting for Ultralight worker initialization".to_string()),
        }
    }

    pub unsafe fn load_url(&mut self, url: &str) {
        let _ = self.tx.send(UlCommand::LoadUrl(url.to_string()));
    }

    pub unsafe fn eval_js(&mut self, script: &str) -> u64 {
        self.sent_gen = self.sent_gen.saturating_add(1);
        let gen = self.sent_gen;
        let _ = self.tx.send(UlCommand::EvalJs(script.to_string(), gen));
        gen
    }

    pub fn current_gen(&self) -> u64 {
        self.sent_gen
    }

    pub fn uploaded_gen(&self) -> u64 {
        self.uploaded_gen
    }

    pub unsafe fn fire_mouse_event(&mut self, event_type: i32, x: i32, y: i32, button: i32) {
        let _ = self.tx.send(UlCommand::Mouse { event_type, x, y, button });
    }

    pub unsafe fn fire_scroll_event(&mut self, delta_x: i32, delta_y: i32) {
        let _ = self.tx.send(UlCommand::Scroll { delta_x, delta_y });
    }

    pub unsafe fn fire_key_event(&mut self, event_type: i32, wparam: usize, lparam: isize, is_system: bool) {
        let _ = self.tx.send(UlCommand::Key { event_type, wparam, lparam, is_system });
    }

    pub unsafe fn resize(&mut self, width: u32, height: u32) {
        let w = width.max(64);
        let h = height.max(64);
        if w != self.width || h != self.height {
            self.width = w;
            self.height = h;
            let _ = self.tx.send(UlCommand::Resize(w, h));
        }
    }

    /// Non-blocking upload on DX11 Present thread: never runs Ultralight CPU rasterization
    /// and never stalls GTA V Present() even when the UI worker is busy scrolling/hovering.
    pub unsafe fn tick_and_upload(&mut self, ctx: &ID3D11DeviceContext, texture: &ID3D11Texture2D) {
        let Ok(mut fb) = self.shared.try_lock() else {
            return;
        };
        if !fb.has_dirty || fb.width != self.width || fb.height != self.height || fb.row_bytes == 0 {
            self.uploaded_gen = self.uploaded_gen.max(fb.rendered_gen);
            return;
        }

        let row_bytes = fb.row_bytes as usize;
        if fb.full_upload {
            ctx.UpdateSubresource(
                texture,
                0,
                None,
                fb.pixels.as_ptr() as *const c_void,
                fb.row_bytes,
                0,
            );
        } else {
            let left = fb.dirty_left.min(fb.width);
            let top = fb.dirty_top.min(fb.height);
            let right = fb.dirty_right.min(fb.width);
            let bottom = fb.dirty_bottom.min(fb.height);
            if right > left && bottom > top {
                let dst_box = D3D11_BOX {
                    left,
                    top,
                    front: 0,
                    right,
                    bottom,
                    back: 1,
                };
                let src_offset = (top as usize) * row_bytes + (left as usize) * 4;
                ctx.UpdateSubresource(
                    texture,
                    0,
                    Some(&dst_box),
                    fb.pixels.as_ptr().add(src_offset) as *const c_void,
                    fb.row_bytes,
                    0,
                );
            }
        }

        self.uploaded_gen = self.uploaded_gen.max(fb.rendered_gen);
        fb.has_dirty = false;
        fb.full_upload = false;
        fb.dirty_left = 0;
        fb.dirty_top = 0;
        fb.dirty_right = 0;
        fb.dirty_bottom = 0;
    }
}

impl Drop for UltralightHost {
    fn drop(&mut self) {
        let _ = self.tx.send(UlCommand::Shutdown);
    }
}
