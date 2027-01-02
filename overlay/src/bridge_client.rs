use std::io::{ErrorKind, Read, Write};
use std::net::{SocketAddr, TcpStream};
use std::sync::atomic::{AtomicBool, AtomicI32, AtomicU64, Ordering};
use std::sync::{Mutex, OnceLock};
use std::time::{Duration, Instant};

static START_INSTANT: OnceLock<Instant> = OnceLock::new();
static LATEST_HUD_JSON: Mutex<Option<String>> = Mutex::new(None);
static LATEST_INVENTORY_JSON: Mutex<Option<String>> = Mutex::new(None);
static LATEST_NPC_JSON: Mutex<Option<String>> = Mutex::new(None);
static LATEST_PHONE_JSON: Mutex<Option<String>> = Mutex::new(None);
static LATEST_MENU_JSON: Mutex<Option<String>> = Mutex::new(None);
static LATEST_STUDIO_JSON: Mutex<Option<String>> = Mutex::new(None);
static OUTGOING_QUEUE: Mutex<Vec<String>> = Mutex::new(Vec::new());
static DIRTY_HUD: AtomicBool = AtomicBool::new(false);
static DIRTY_INVENTORY: AtomicBool = AtomicBool::new(false);
static DIRTY_NPC: AtomicBool = AtomicBool::new(false);
static DIRTY_PHONE: AtomicBool = AtomicBool::new(false);
static DIRTY_MENU: AtomicBool = AtomicBool::new(false);
static DIRTY_STUDIO: AtomicBool = AtomicBool::new(false);
static STARTED: AtomicBool = AtomicBool::new(false);
static SANDBOX_ACTIVE: AtomicBool = AtomicBool::new(false);
static HUD_VISIBLE: AtomicBool = AtomicBool::new(false);
static INTERACTIVE_OPEN: AtomicBool = AtomicBool::new(false);
static INVENTORY_OPEN: AtomicBool = AtomicBool::new(false);
static FLAT_MODAL: AtomicBool = AtomicBool::new(false);
static COCKPIT_SYMMETRIC: AtomicBool = AtomicBool::new(false);
static NPC_MENU_OPEN: AtomicBool = AtomicBool::new(false);
static NPC_PROMPT_ACTIVE: AtomicBool = AtomicBool::new(false);
static PHONE_OPEN: AtomicBool = AtomicBool::new(false);
static PHONE_INTERACTIVE: AtomicBool = AtomicBool::new(false);
static MENU_OPEN: AtomicBool = AtomicBool::new(false);
static STUDIO_OPEN: AtomicBool = AtomicBool::new(false);
static CASHIER_OPEN: AtomicBool = AtomicBool::new(false);
static LAST_RX_MS: AtomicU64 = AtomicU64::new(0);
static NPC_PROMPT_X: AtomicI32 = AtomicI32::new(5000);
static NPC_PROMPT_Y: AtomicI32 = AtomicI32::new(5000);

fn now_ms() -> u64 {
    START_INSTANT
        .get_or_init(Instant::now)
        .elapsed()
        .as_millis() as u64
}

// Normalized cursor state from GTA V (0..10000 for X/Y, 0/1 for buttons, accumulated wheel delta)
static CURSOR_X: AtomicI32 = AtomicI32::new(5000);
static CURSOR_Y: AtomicI32 = AtomicI32::new(5000);
static CURSOR_L: AtomicBool = AtomicBool::new(false);
static CURSOR_R: AtomicBool = AtomicBool::new(false);
static CURSOR_WHEEL: AtomicI32 = AtomicI32::new(0);

pub fn is_sandbox_active() -> bool {
    SANDBOX_ACTIVE.load(Ordering::Acquire)
}

pub fn is_hud_visible() -> bool {
    HUD_VISIBLE.load(Ordering::Acquire)
}

pub fn is_hud_fresh(max_age_ms: u64) -> bool {
    let last = LAST_RX_MS.load(Ordering::Acquire);
    if last == 0 {
        return false;
    }
    now_ms().saturating_sub(last) <= max_age_ms
}

pub fn is_interactive_open() -> bool {
    INTERACTIVE_OPEN.load(Ordering::Acquire)
}

pub fn is_inventory_open() -> bool {
    INVENTORY_OPEN.load(Ordering::Acquire)
}

pub fn is_cockpit_symmetric() -> bool {
    COCKPIT_SYMMETRIC.load(Ordering::Acquire)
}

pub fn is_single_visor() -> bool {
    FLAT_MODAL.load(Ordering::Acquire)
}

pub fn is_npc_menu_open() -> bool {
    NPC_MENU_OPEN.load(Ordering::Acquire)
}

pub fn is_phone_open() -> bool {
    PHONE_OPEN.load(Ordering::Acquire)
}

pub fn is_menu_open() -> bool {
    MENU_OPEN.load(Ordering::Acquire)
}

pub fn is_studio_open() -> bool {
    STUDIO_OPEN.load(Ordering::Acquire)
}

pub fn is_cashier_open() -> bool {
    CASHIER_OPEN.load(Ordering::Acquire)
}

/// Decides whether a Windows keyboard message (`WM_KEYDOWN`/`WM_KEYUP` when `is_char == false`,
/// or `WM_CHAR` when `is_char == true`) should be captured and forwarded to Ultralight.
pub fn should_forward_key_event(
    full_text_capture: bool,
    numeric_capture: bool,
    is_char: bool,
    vk_or_char: u32,
) -> bool {
    if !full_text_capture && !numeric_capture {
        return false;
    }
    if is_char {
        if full_text_capture {
            true
        } else {
            (0x30..=0x39).contains(&vk_or_char)
        }
    } else if full_text_capture {
        vk_or_char != 0x1B && !(0x70..=0x7B).contains(&vk_or_char)
    } else {
        (0x30..=0x39).contains(&vk_or_char)
            || (0x60..=0x69).contains(&vk_or_char)
            || matches!(vk_or_char, 0x08 | 0x0D | 0x23 | 0x24 | 0x25 | 0x27 | 0x2E)
    }
}

pub fn get_npc_prompt_anchor() -> (f32, f32, bool) {
    let active = NPC_PROMPT_ACTIVE.load(Ordering::Acquire);
    let x = (NPC_PROMPT_X.load(Ordering::Acquire) as f32) / 10000.0;
    let y = (NPC_PROMPT_Y.load(Ordering::Acquire) as f32) / 10000.0;
    (x, y, active)
}

pub fn take_cursor_state() -> (i32, i32, bool, bool, i32) {
    (
        CURSOR_X.load(Ordering::Acquire),
        CURSOR_Y.load(Ordering::Acquire),
        CURSOR_L.load(Ordering::Acquire),
        CURSOR_R.load(Ordering::Acquire),
        CURSOR_WHEEL.swap(0, Ordering::SeqCst),
    )
}

pub fn enqueue_outgoing(cmd_json: String) {
    if cmd_json.is_empty() {
        return;
    }
    if let Ok(mut q) = OUTGOING_QUEUE.lock() {
        if q.len() < 64 {
            q.push(cmd_json);
        }
    }
}

fn drain_outgoing() -> Vec<String> {
    if let Ok(mut q) = OUTGOING_QUEUE.lock() {
        if !q.is_empty() {
            return std::mem::take(&mut *q);
        }
    }
    Vec::new()
}

pub fn spawn_bridge_thread() {
    if STARTED.swap(true, Ordering::SeqCst) {
        return;
    }

    std::thread::spawn(|| {
        let ports = [7780u16, 7781, 7782, 7783, 7784, 7785];

        loop {
            let mut connected = false;
            for &port in &ports {
                let addr = SocketAddr::from(([127, 0, 0, 1], port));
                if let Ok(mut stream) = TcpStream::connect_timeout(&addr, Duration::from_millis(80)) {
                    let _ = stream.set_nodelay(true);
                    let _ = stream.set_read_timeout(Some(Duration::from_secs(3)));
                    let _ = stream.set_write_timeout(Some(Duration::from_secs(2)));

                    if let Ok(initial_buf) = perform_ws_handshake(&mut stream, port) {
                        connected = true;
                        // Short read poll lets us flush outgoing UI commands with <40ms latency
                        // while still dropping stale/half-open sockets after 2.5s of silence.
                        let _ = stream.set_read_timeout(Some(Duration::from_millis(40)));
                        read_ws_loop(&mut stream, initial_buf);
                        // Disconnected: immediately hide overlay so it never overlaps fallback HUD
                        SANDBOX_ACTIVE.store(false, Ordering::Release);
                        HUD_VISIBLE.store(false, Ordering::Release);
                        INTERACTIVE_OPEN.store(false, Ordering::Release);
                        publish_json("null".to_string());
                        break;
                    }
                }
            }

            std::thread::sleep(Duration::from_millis(if connected { 150 } else { 350 }));
        }
    });
}

pub fn take_pending_hud_json() -> Option<String> {
    if !DIRTY_HUD.swap(false, Ordering::SeqCst) {
        return None;
    }
    LATEST_HUD_JSON.lock().ok().and_then(|g| g.clone())
}

pub fn take_pending_inventory_json() -> Option<String> {
    if !DIRTY_INVENTORY.swap(false, Ordering::SeqCst) {
        return None;
    }
    LATEST_INVENTORY_JSON.lock().ok().and_then(|g| g.clone())
}

pub fn take_pending_npc_json() -> Option<String> {
    if !DIRTY_NPC.swap(false, Ordering::SeqCst) {
        return None;
    }
    LATEST_NPC_JSON.lock().ok().and_then(|g| g.clone())
}

pub fn take_pending_phone_json() -> Option<String> {
    if !DIRTY_PHONE.swap(false, Ordering::SeqCst) {
        return None;
    }
    LATEST_PHONE_JSON.lock().ok().and_then(|g| g.clone())
}

pub fn take_pending_menu_json() -> Option<String> {
    if !DIRTY_MENU.swap(false, Ordering::SeqCst) {
        return None;
    }
    LATEST_MENU_JSON.lock().ok().and_then(|g| g.clone())
}

pub fn take_pending_studio_json() -> Option<String> {
    if !DIRTY_STUDIO.swap(false, Ordering::SeqCst) {
        return None;
    }
    LATEST_STUDIO_JSON.lock().ok().and_then(|g| g.clone())
}

pub fn mark_dirty() {
    DIRTY_HUD.store(true, Ordering::SeqCst);
    DIRTY_INVENTORY.store(true, Ordering::SeqCst);
    DIRTY_NPC.store(true, Ordering::SeqCst);
    DIRTY_PHONE.store(true, Ordering::SeqCst);
    DIRTY_MENU.store(true, Ordering::SeqCst);
    DIRTY_STUDIO.store(true, Ordering::SeqCst);
}

fn publish_json(json: String) {
    if json == "null" {
        LAST_RX_MS.store(0, Ordering::Release);
        SANDBOX_ACTIVE.store(false, Ordering::Release);
        HUD_VISIBLE.store(false, Ordering::Release);
        INTERACTIVE_OPEN.store(false, Ordering::Release);
        INVENTORY_OPEN.store(false, Ordering::Release);
        FLAT_MODAL.store(false, Ordering::Release);
        COCKPIT_SYMMETRIC.store(false, Ordering::Release);
        NPC_MENU_OPEN.store(false, Ordering::Release);
        NPC_PROMPT_ACTIVE.store(false, Ordering::Release);
        PHONE_OPEN.store(false, Ordering::Release);
        PHONE_INTERACTIVE.store(false, Ordering::Release);
        MENU_OPEN.store(false, Ordering::Release);
        STUDIO_OPEN.store(false, Ordering::Release);
        CASHIER_OPEN.store(false, Ordering::Release);
        CURSOR_L.store(false, Ordering::Release);
        CURSOR_R.store(false, Ordering::Release);
        CURSOR_WHEEL.store(0, Ordering::Release);
        if let Ok(mut g) = LATEST_HUD_JSON.lock() {
            *g = Some("null".to_string());
        }
        if let Ok(mut g) = LATEST_INVENTORY_JSON.lock() {
            *g = Some("null".to_string());
        }
        if let Ok(mut g) = LATEST_NPC_JSON.lock() {
            *g = Some("null".to_string());
        }
        if let Ok(mut g) = LATEST_PHONE_JSON.lock() {
            *g = Some("null".to_string());
        }
        if let Ok(mut g) = LATEST_MENU_JSON.lock() {
            *g = Some("null".to_string());
        }
        if let Ok(mut g) = LATEST_STUDIO_JSON.lock() {
            *g = Some("null".to_string());
        }
        DIRTY_HUD.store(true, Ordering::SeqCst);
        DIRTY_INVENTORY.store(true, Ordering::SeqCst);
        DIRTY_NPC.store(true, Ordering::SeqCst);
        DIRTY_PHONE.store(true, Ordering::SeqCst);
        DIRTY_MENU.store(true, Ordering::SeqCst);
        DIRTY_STUDIO.store(true, Ordering::SeqCst);
        return;
    }

    LAST_RX_MS.store(now_ms().max(1), Ordering::Release);

    match top_level_str(&json, "type") {
        Some("studio_state") => {
            let visible = top_level_bool(&json, "visible");
            if visible {
                parse_cursor_from_json(&json);
            } else {
                CURSOR_L.store(false, Ordering::Release);
                CURSOR_R.store(false, Ordering::Release);
                CURSOR_WHEEL.store(0, Ordering::Release);
            }
            if let Ok(mut g) = LATEST_STUDIO_JSON.lock() {
                *g = Some(json);
            }
            DIRTY_STUDIO.store(true, Ordering::SeqCst);
            let was_open = STUDIO_OPEN.swap(visible, Ordering::AcqRel);
            if visible {
                COCKPIT_SYMMETRIC.store(false, Ordering::Release);
                INVENTORY_OPEN.store(false, Ordering::Release);
                INTERACTIVE_OPEN.store(true, Ordering::Release);
            } else if was_open {
                INTERACTIVE_OPEN.store(false, Ordering::Release);
            }
            return;
        }
        Some("menu_state") => {
            let visible = top_level_bool(&json, "visible");
            if visible {
                parse_cursor_from_json(&json);
            } else {
                CURSOR_L.store(false, Ordering::Release);
                CURSOR_R.store(false, Ordering::Release);
                CURSOR_WHEEL.store(0, Ordering::Release);
            }
            if let Ok(mut g) = LATEST_MENU_JSON.lock() {
                *g = Some(json);
            }
            DIRTY_MENU.store(true, Ordering::SeqCst);
            let was_open = MENU_OPEN.swap(visible, Ordering::AcqRel);
            if visible {
                COCKPIT_SYMMETRIC.store(false, Ordering::Release);
                INVENTORY_OPEN.store(true, Ordering::Release);
                INTERACTIVE_OPEN.store(true, Ordering::Release);
            } else if was_open {
                INVENTORY_OPEN.store(false, Ordering::Release);
                INTERACTIVE_OPEN.store(false, Ordering::Release);
            }
            return;
        }
        Some("phone_state") => {
            let active = top_level_bool(&json, "sandbox");
            let visible = active && top_level_bool(&json, "visible");
            let interactive = visible && top_level_bool(&json, "interactiveOpen");
            PHONE_OPEN.store(visible, Ordering::Release);
            if let Ok(mut g) = LATEST_PHONE_JSON.lock() {
                *g = Some(json);
            }
            DIRTY_PHONE.store(true, Ordering::SeqCst);
            let was_phone_interactive = PHONE_INTERACTIVE.swap(interactive, Ordering::AcqRel);
            if interactive {
                SANDBOX_ACTIVE.store(true, Ordering::Release);
                INVENTORY_OPEN.store(false, Ordering::Release);
                INTERACTIVE_OPEN.store(true, Ordering::Release);
            } else if was_phone_interactive {
                INTERACTIVE_OPEN.store(false, Ordering::Release);
                CURSOR_L.store(false, Ordering::Release);
                CURSOR_R.store(false, Ordering::Release);
                CURSOR_WHEEL.store(0, Ordering::Release);
            }
            return;
        }
        Some("npc_anchor") => {
            parse_npc_anchor_from_json(&json);
            return;
        }
        Some("npc_state") => {
            let active = top_level_bool(&json, "sandbox");
            let menu_open = active && top_level_is_object(&json, "menu");
            let prompt_open = active && top_level_is_object(&json, "prompt");
            NPC_MENU_OPEN.store(menu_open, Ordering::Release);
            NPC_PROMPT_ACTIVE.store(prompt_open, Ordering::Release);
            if let Ok(mut g) = LATEST_NPC_JSON.lock() {
                *g = Some(json);
            }
            DIRTY_NPC.store(true, Ordering::SeqCst);
            return;
        }
        Some("cursor_state") => {
            let active = SANDBOX_ACTIVE.load(Ordering::Acquire) || top_level_bool(&json, "sandbox");
            let menu_open = MENU_OPEN.load(Ordering::Acquire);
            let studio_open = STUDIO_OPEN.load(Ordering::Acquire);
            let interactive_open =
                (active || menu_open || studio_open) && top_level_bool(&json, "interactiveOpen");
            if !interactive_open {
                FLAT_MODAL.store(false, Ordering::Release);
                INVENTORY_OPEN.store(false, Ordering::Release);
                CASHIER_OPEN.store(false, Ordering::Release);
            }
            INTERACTIVE_OPEN.store(interactive_open, Ordering::Release);
            if interactive_open {
                parse_cursor_from_json(&json);
            } else {
                CURSOR_L.store(false, Ordering::Release);
                CURSOR_R.store(false, Ordering::Release);
                CURSOR_WHEEL.store(0, Ordering::Release);
            }
            return;
        }
        Some("inventory_state") => {
            let active = top_level_bool(&json, "sandbox");
            let interactive_open = active && top_level_bool(&json, "interactiveOpen");
            let cashier_obj = top_level_object_slice(&json, "cashierShift");
            let cashier_open = interactive_open && cashier_obj.is_some();
            let flat_modal = interactive_open
                && cashier_obj.and_then(|obj| top_level_str(obj, "mode")) == Some("report");
            let symmetric = interactive_open && !flat_modal && top_level_is_object(&json, "container");
            if interactive_open {
                parse_cursor_from_json(&json);
            } else {
                CURSOR_L.store(false, Ordering::Release);
                CURSOR_R.store(false, Ordering::Release);
                CURSOR_WHEEL.store(0, Ordering::Release);
            }
            // Publish JSON & dirty flag BEFORE flipping INTERACTIVE_OPEN so the DX11 Present thread
            // never observes interactive_open=true before the corresponding eval_js payload is queued.
            if let Ok(mut g) = LATEST_INVENTORY_JSON.lock() {
                *g = Some(json);
            }
            DIRTY_INVENTORY.store(true, Ordering::SeqCst);
            if active {
                SANDBOX_ACTIVE.store(true, Ordering::Release);
            }
            FLAT_MODAL.store(flat_modal, Ordering::Release);
            CASHIER_OPEN.store(cashier_open, Ordering::Release);
            COCKPIT_SYMMETRIC.store(symmetric, Ordering::Release);
            INVENTORY_OPEN.store(interactive_open, Ordering::Release);
            INTERACTIVE_OPEN.store(interactive_open, Ordering::Release);
            return;
        }
        _ => {}
    }

    let active = top_level_bool(&json, "sandbox");
    let hud_visible = active && top_level_bool(&json, "visible");
    let pause_open = active && top_level_bool(&json, "pauseOpen");
    if pause_open {
        parse_cursor_from_json(&json);
    }
    if let Ok(mut g) = LATEST_HUD_JSON.lock() {
        *g = Some(json);
    }
    DIRTY_HUD.store(true, Ordering::SeqCst);
    SANDBOX_ACTIVE.store(active, Ordering::Release);
    HUD_VISIBLE.store(hud_visible, Ordering::Release);
    if !active && !MENU_OPEN.load(Ordering::Acquire) && !STUDIO_OPEN.load(Ordering::Acquire) {
        INTERACTIVE_OPEN.store(false, Ordering::Release);
        INVENTORY_OPEN.store(false, Ordering::Release);
        CASHIER_OPEN.store(false, Ordering::Release);
        PHONE_INTERACTIVE.store(false, Ordering::Release);
    } else if active && pause_open {
        INVENTORY_OPEN.store(false, Ordering::Release);
        CASHIER_OPEN.store(false, Ordering::Release);
        INTERACTIVE_OPEN.store(true, Ordering::Release);
    }
}

/// Scans a JSON object for a direct (depth-1) property `key` and returns the trimmed slice
/// starting at its value. Ignores nested objects, arrays, and string contents so user text
/// (character names, SMS, chat) can never spoof routing fields.
fn find_top_level_value<'a>(json: &'a str, key: &str) -> Option<&'a str> {
    let bytes = json.as_bytes();
    let len = bytes.len();
    let mut i = 0usize;
    let mut depth = 0i32;

    while i < len {
        match bytes[i] {
            b'"' => {
                let str_start = i + 1;
                i += 1;
                while i < len {
                    if bytes[i] == b'\\' {
                        i += 2;
                        continue;
                    }
                    if bytes[i] == b'"' {
                        break;
                    }
                    i += 1;
                }
                if i >= len {
                    return None;
                }
                let str_end = i;
                i += 1;

                if depth == 1 {
                    let mut j = i;
                    while j < len && bytes[j].is_ascii_whitespace() {
                        j += 1;
                    }
                    if j < len && bytes[j] == b':' {
                        if &json[str_start..str_end] == key {
                            let val_start = j + 1;
                            return Some(json[val_start..].trim_start());
                        }
                        i = j + 1;
                    }
                }
            }
            b'{' | b'[' => {
                depth += 1;
                i += 1;
            }
            b'}' | b']' => {
                depth -= 1;
                i += 1;
                if depth <= 0 {
                    return None;
                }
            }
            _ => {
                i += 1;
            }
        }
    }
    None
}

fn top_level_str<'a>(json: &'a str, key: &str) -> Option<&'a str> {
    let val = find_top_level_value(json, key)?;
    let bytes = val.as_bytes();
    if bytes.first() != Some(&b'"') {
        return None;
    }
    let mut i = 1usize;
    while i < bytes.len() {
        if bytes[i] == b'\\' {
            i += 2;
            continue;
        }
        if bytes[i] == b'"' {
            return Some(&val[1..i]);
        }
        i += 1;
    }
    None
}

fn top_level_bool(json: &str, key: &str) -> bool {
    find_top_level_value(json, key).map_or(false, |v| v.starts_with("true"))
}

fn top_level_is_object(json: &str, key: &str) -> bool {
    find_top_level_value(json, key).map_or(false, |v| v.starts_with('{'))
}

fn top_level_object_slice<'a>(json: &'a str, key: &str) -> Option<&'a str> {
    let val = find_top_level_value(json, key)?;
    let bytes = val.as_bytes();
    if bytes.first() != Some(&b'{') {
        return None;
    }
    let mut depth = 0i32;
    let mut i = 0usize;
    while i < bytes.len() {
        match bytes[i] {
            b'"' => {
                i += 1;
                while i < bytes.len() {
                    if bytes[i] == b'\\' {
                        i += 2;
                        continue;
                    }
                    if bytes[i] == b'"' {
                        break;
                    }
                    i += 1;
                }
                i += 1;
            }
            b'{' => {
                depth += 1;
                i += 1;
            }
            b'}' => {
                depth -= 1;
                i += 1;
                if depth == 0 {
                    return Some(&val[..i]);
                }
            }
            _ => i += 1,
        }
    }
    None
}

fn parse_npc_anchor_from_json(json: &str) {
    let px = extract_json_i32(json, "px");
    let py = extract_json_i32(json, "py");
    if let (Some(x), Some(y)) = (px, py) {
        NPC_PROMPT_X.store(x.clamp(0, 10000), Ordering::Release);
        NPC_PROMPT_Y.store(y.clamp(0, 10000), Ordering::Release);
    }
}

fn extract_json_i32(json: &str, key: &str) -> Option<i32> {
    let rest = find_top_level_value(json, key)?;
    let end = rest
        .find(|c: char| !c.is_ascii_digit() && c != '-')
        .unwrap_or(rest.len());
    rest[..end].parse::<i32>().ok()
}

fn parse_cursor_from_json(json: &str) {
    if let Some(val) = find_top_level_value(json, "cursor") {
        if let Some(rest) = val.strip_prefix('[') {
            if let Some(end) = rest.find(']') {
                let mut parts = rest[..end].split(',');
                if let (Some(sx), Some(sy), Some(sl), Some(sr), Some(sw)) = (
                    parts.next(),
                    parts.next(),
                    parts.next(),
                    parts.next(),
                    parts.next(),
                ) {
                    if let (Ok(x), Ok(y), Ok(l), Ok(r), Ok(w)) = (
                        sx.trim().parse::<i32>(),
                        sy.trim().parse::<i32>(),
                        sl.trim().parse::<i32>(),
                        sr.trim().parse::<i32>(),
                        sw.trim().parse::<i32>(),
                    ) {
                        CURSOR_X.store(x.clamp(0, 10000), Ordering::Release);
                        CURSOR_Y.store(y.clamp(0, 10000), Ordering::Release);
                        CURSOR_L.store(l != 0, Ordering::Release);
                        CURSOR_R.store(r != 0, Ordering::Release);
                        if w != 0 {
                            CURSOR_WHEEL.fetch_add(w, Ordering::SeqCst);
                        }
                    }
                }
            }
        }
    }
}

fn perform_ws_handshake(stream: &mut TcpStream, port: u16) -> Result<Vec<u8>, ()> {
    let req = format!(
        "GET / HTTP/1.1\r\n\
         Host: 127.0.0.1:{port}\r\n\
         Upgrade: websocket\r\n\
         Connection: Upgrade\r\n\
         Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n\
         Sec-WebSocket-Version: 13\r\n\r\n"
    );
    stream.write_all(req.as_bytes()).map_err(|_| ())?;
    stream.flush().map_err(|_| ())?;

    let mut buf = [0u8; 2048];
    let mut total = 0usize;
    while total < buf.len() {
        let n = stream.read(&mut buf[total..]).map_err(|_| ())?;
        if n == 0 {
            return Err(());
        }
        total += n;
        if let Some(hdr_end) = buf[..total].windows(4).position(|w| w == b"\r\n\r\n") {
            let header_text = std::str::from_utf8(&buf[..hdr_end]).map_err(|_| ())?;
            if header_text.starts_with("HTTP/1.1 101") {
                return Ok(buf[hdr_end + 4..total].to_vec());
            }
            return Err(());
        }
    }
    Err(())
}

fn read_exact_buffered(
    stream: &mut TcpStream,
    buf: &[u8],
    pos: &mut usize,
    mut dst: &mut [u8],
) -> Result<(), ()> {
    if *pos < buf.len() {
        let avail = (buf.len() - *pos).min(dst.len());
        dst[..avail].copy_from_slice(&buf[*pos..*pos + avail]);
        *pos += avail;
        dst = &mut dst[avail..];
    }
    if dst.is_empty() {
        Ok(())
    } else {
        stream.read_exact(dst).map_err(|_| ())
    }
}

fn send_ws_text_frame(stream: &mut TcpStream, text: &str) -> Result<(), ()> {
    let data = text.as_bytes();
    let len = data.len();
    let mask = [0x37u8, 0xFA, 0x21, 0x3D];
    let mut frame = Vec::with_capacity(len + 14);
    frame.push(0x81); // FIN + text opcode
    if len < 126 {
        frame.push(0x80 | (len as u8));
    } else if len <= 65535 {
        frame.push(0x80 | 126);
        frame.extend_from_slice(&(len as u16).to_be_bytes());
    } else {
        frame.push(0x80 | 127);
        frame.extend_from_slice(&(len as u64).to_be_bytes());
    }
    frame.extend_from_slice(&mask);
    for (i, &b) in data.iter().enumerate() {
        frame.push(b ^ mask[i & 3]);
    }
    stream.write_all(&frame).map_err(|_| ())?;
    stream.flush().map_err(|_| ())
}

fn read_ws_loop(stream: &mut TcpStream, initial_buf: Vec<u8>) {
    let mut header = [0u8; 2];
    let mut last_rx = Instant::now();
    let mut init_pos = 0usize;

    loop {
        for cmd in drain_outgoing() {
            if send_ws_text_frame(stream, &cmd).is_err() {
                return;
            }
        }

        // Consume any bytes coalesced with the HTTP 101 handshake first.
        if init_pos < initial_buf.len() {
            header[0] = initial_buf[init_pos];
            init_pos += 1;
        } else {
            // Read first byte with short poll timeout; if we get a byte, read the rest of the frame.
            match stream.read(&mut header[0..1]) {
                Ok(0) => break,
                Ok(_) => {}
                Err(e) if e.kind() == ErrorKind::WouldBlock || e.kind() == ErrorKind::TimedOut => {
                    if last_rx.elapsed() > Duration::from_millis(2500) {
                        break;
                    }
                    continue;
                }
                Err(_) => break,
            }
        }

        // Once a frame starts, allow up to 1s for the remainder of the frame.
        let _ = stream.set_read_timeout(Some(Duration::from_millis(1000)));
        if read_exact_buffered(stream, &initial_buf, &mut init_pos, &mut header[1..2]).is_err() {
            break;
        }

        let opcode = header[0] & 0x0F;
        let masked = (header[1] & 0x80) != 0;
        let mut len = (header[1] & 0x7F) as usize;

        if len == 126 {
            let mut ext = [0u8; 2];
            if read_exact_buffered(stream, &initial_buf, &mut init_pos, &mut ext).is_err() {
                break;
            }
            len = u16::from_be_bytes(ext) as usize;
        } else if len == 127 {
            let mut ext = [0u8; 8];
            if read_exact_buffered(stream, &initial_buf, &mut init_pos, &mut ext).is_err() {
                break;
            }
            len = u64::from_be_bytes(ext) as usize;
        }

        if len > 512 * 1024 {
            break;
        }

        let mut mask = [0u8; 4];
        if masked && read_exact_buffered(stream, &initial_buf, &mut init_pos, &mut mask).is_err() {
            break;
        }

        let mut payload = vec![0u8; len];
        if len > 0 && read_exact_buffered(stream, &initial_buf, &mut init_pos, &mut payload).is_err() {
            break;
        }

        let _ = stream.set_read_timeout(Some(Duration::from_millis(40)));
        last_rx = Instant::now();

        if masked {
            for (i, b) in payload.iter_mut().enumerate() {
                *b ^= mask[i & 3];
            }
        }

        match opcode {
            0x01 => {
                if let Ok(json) = String::from_utf8(payload) {
                    publish_json(json);
                }
            }
            0x08 => break,
            0x09 => {
                let pong = [0x8A, 0x80, 0, 0, 0, 0];
                let _ = stream.write_all(&pong);
            }
            _ => {}
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    static TEST_LOCK: Mutex<()> = Mutex::new(());

    #[test]
    fn top_level_json_ignores_spoofed_nested_strings() {
        let _g = TEST_LOCK.lock().unwrap();
        publish_json("null".to_string());

        // SMS/chat text containing spoofed routing markers must not trigger studio_state or flat_modal
        let spoofed = r#"{"type":"phone_state","sandbox":true,"visible":true,"interactiveOpen":false,"sms":{"body":"\"type\":\"studio_state\",\"visible\":true,\"mode\":\"report\""}}"#;
        publish_json(spoofed.to_string());

        assert!(is_phone_open());
        assert!(!is_studio_open());
        assert!(!is_single_visor());
        assert!(!is_interactive_open());
    }

    #[test]
    fn publish_json_routes_cashier_report_and_cursor_does_not_reopen_inventory() {
        let _g = TEST_LOCK.lock().unwrap();
        publish_json("null".to_string());

        let report = r#"{"type":"inventory_state","sandbox":true,"interactiveOpen":true,"cashierShift":{"mode":"report","storeName":"24/7"},"cursor":[2500,7500,1,0,0]}"#;
        publish_json(report.to_string());
        assert!(is_cashier_open());
        assert!(is_single_visor());
        assert!(is_inventory_open());
        assert!(is_interactive_open());
        let (cx, cy, lbtn, rbtn, wheel) = take_cursor_state();
        assert_eq!((cx, cy, lbtn, rbtn, wheel), (2500, 7500, true, false, 0));

        // Pause menu opens -> clears INVENTORY_OPEN & CASHIER_OPEN
        let pause = r#"{"type":"hud_state","sandbox":true,"visible":false,"pauseOpen":true}"#;
        publish_json(pause.to_string());
        assert!(!is_inventory_open());
        assert!(!is_cashier_open());
        assert!(is_interactive_open());

        // Subsequent cursor_state must NOT flip INVENTORY_OPEN back to true
        let cursor = r#"{"type":"cursor_state","sandbox":true,"interactiveOpen":true,"cursor":[4000,3000,0,1,120]}"#;
        publish_json(cursor.to_string());
        assert!(!is_inventory_open());
        assert!(is_interactive_open());
        assert_eq!(take_cursor_state(), (4000, 3000, false, true, 120));

        // Null resets all flags
        publish_json("null".to_string());
        assert!(!is_sandbox_active());
        assert!(!is_interactive_open());
        assert!(!is_cashier_open());
        assert!(!is_single_visor());
    }

    #[test]
    fn npc_anchor_extracts_top_level_coords_only() {
        let _g = TEST_LOCK.lock().unwrap();
        publish_json("null".to_string());
        publish_json(r#"{"type":"npc_state","sandbox":true,"prompt":{"label":"\"px\":9999"}}"#.to_string());
        publish_json(r#"{"type":"npc_anchor","px":4200,"py":6100}"#.to_string());
        let (x, y, active) = get_npc_prompt_anchor();
        assert!(active);
        assert!((x - 0.42).abs() < 0.001);
        assert!((y - 0.61).abs() < 0.001);
    }

    #[test]
    fn handshake_preserves_coalesced_binary_ws_frame() {
        let listener = std::net::TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        let payload = br#"{"type":"hud_state","visible":true}"#;
        let server = std::thread::spawn(move || {
            let (mut srv, _) = listener.accept().unwrap();
            let mut req = [0u8; 512];
            let _ = srv.read(&mut req);
            let mut resp = b"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: s3pPLMBiTxaQ9kYGzzhZRbK+xOo=\r\n\r\n".to_vec();
            // Coalesce binary WS text frame (0x81 is invalid UTF-8) in the same write
            resp.push(0x81);
            resp.push(payload.len() as u8);
            resp.extend_from_slice(payload);
            srv.write_all(&resp).unwrap();
            srv.flush().unwrap();
        });

        let mut client = TcpStream::connect(("127.0.0.1", port)).unwrap();
        let leftover = perform_ws_handshake(&mut client, port).expect("handshake should succeed");
        let mut pos = 0usize;
        let mut hdr = [0u8; 2];
        read_exact_buffered(&mut client, &leftover, &mut pos, &mut hdr).unwrap();
        assert_eq!(hdr[0], 0x81);
        assert_eq!(hdr[1] as usize, payload.len());
        let mut body = vec![0u8; payload.len()];
        read_exact_buffered(&mut client, &leftover, &mut pos, &mut body).unwrap();
        assert_eq!(&body[..], payload);
        server.join().unwrap();
    }

    #[test]
    fn cursor_state_without_sandbox_does_not_enable_sandbox_in_story_mode() {
        let _g = TEST_LOCK.lock().unwrap();
        publish_json("null".to_string());
        publish_json(r#"{"type":"menu_state","visible":true}"#.to_string());
        assert!(!is_sandbox_active());
        assert!(is_menu_open());

        publish_json(r#"{"type":"cursor_state","interactiveOpen":true,"cursor":[1000,2000,0,0,0]}"#.to_string());
        assert!(!is_sandbox_active());
        assert!(is_interactive_open());

        publish_json(r#"{"type":"menu_state","visible":false}"#.to_string());
        publish_json(r#"{"type":"cursor_state","interactiveOpen":true,"cursor":[1000,2000,0,0,0]}"#.to_string());
        assert!(!is_sandbox_active());
        assert!(!is_interactive_open());
    }

    #[test]
    fn keyboard_gate_forwards_numeric_keys_in_inventory_and_passes_through_toggles() {
        // Inactive: nothing captured
        assert!(!should_forward_key_event(false, false, false, b'5' as u32));
        assert!(!should_forward_key_event(false, false, true, b'5' as u32));

        // Inventory numeric-only mode: digits, numpad, and editing keys captured
        assert!(should_forward_key_event(false, true, false, b'0' as u32));
        assert!(should_forward_key_event(false, true, false, b'9' as u32));
        assert!(should_forward_key_event(false, true, false, 0x65)); // Numpad 5
        assert!(should_forward_key_event(false, true, false, 0x08)); // Backspace
        assert!(should_forward_key_event(false, true, false, 0x2E)); // Delete
        assert!(should_forward_key_event(false, true, true, b'7' as u32));

        // Inventory numeric-only mode: toggles & game keys pass through
        assert!(!should_forward_key_event(false, true, false, b'I' as u32));
        assert!(!should_forward_key_event(false, true, false, 0x09)); // Tab
        assert!(!should_forward_key_event(false, true, false, 0x1B)); // Esc
        assert!(!should_forward_key_event(false, true, false, 0x76)); // F7
        assert!(!should_forward_key_event(false, true, true, b'i' as u32));

        // Studio/Cashier full text mode: letters captured, Esc & F1-F12 pass through
        assert!(should_forward_key_event(true, false, false, b'A' as u32));
        assert!(should_forward_key_event(true, false, true, b'a' as u32));
        assert!(!should_forward_key_event(true, false, false, 0x1B));
        assert!(!should_forward_key_event(true, false, false, 0x70));
        assert!(!should_forward_key_event(true, false, false, 0x7B));
    }
}
