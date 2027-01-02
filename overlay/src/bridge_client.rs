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
static COCKPIT_SYMMETRIC: AtomicBool = AtomicBool::new(false);
static NPC_MENU_OPEN: AtomicBool = AtomicBool::new(false);
static NPC_PROMPT_ACTIVE: AtomicBool = AtomicBool::new(false);
static PHONE_OPEN: AtomicBool = AtomicBool::new(false);
static PHONE_INTERACTIVE: AtomicBool = AtomicBool::new(false);
static MENU_OPEN: AtomicBool = AtomicBool::new(false);
static STUDIO_OPEN: AtomicBool = AtomicBool::new(false);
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

                    if perform_ws_handshake(&mut stream, port).is_ok() {
                        connected = true;
                        // Short read poll lets us flush outgoing UI commands with <40ms latency
                        // while still dropping stale/half-open sockets after 2.5s of silence.
                        let _ = stream.set_read_timeout(Some(Duration::from_millis(40)));
                        read_ws_loop(&mut stream);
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
        COCKPIT_SYMMETRIC.store(false, Ordering::Release);
        NPC_MENU_OPEN.store(false, Ordering::Release);
        NPC_PROMPT_ACTIVE.store(false, Ordering::Release);
        PHONE_OPEN.store(false, Ordering::Release);
        PHONE_INTERACTIVE.store(false, Ordering::Release);
        MENU_OPEN.store(false, Ordering::Release);
        STUDIO_OPEN.store(false, Ordering::Release);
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

    if json.contains("\"type\":\"studio_state\"") {
        let visible = json.contains("\"visible\":true");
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

    if json.contains("\"type\":\"menu_state\"") {
        let visible = json.contains("\"visible\":true");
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

    if json.contains("\"type\":\"phone_state\"") {
        let active = json.contains("\"sandbox\":true");
        let visible = active && json.contains("\"visible\":true");
        let interactive = visible && json.contains("\"interactiveOpen\":true");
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

    if json.contains("\"type\":\"npc_anchor\"") {
        parse_npc_anchor_from_json(&json);
        return;
    }

    if json.contains("\"type\":\"npc_state\"") {
        let active = json.contains("\"sandbox\":true");
        let menu_open = active && json.contains("\"menu\":{");
        let prompt_open = active && json.contains("\"prompt\":{");
        NPC_MENU_OPEN.store(menu_open, Ordering::Release);
        NPC_PROMPT_ACTIVE.store(prompt_open, Ordering::Release);
        if let Ok(mut g) = LATEST_NPC_JSON.lock() {
            *g = Some(json);
        }
        DIRTY_NPC.store(true, Ordering::SeqCst);
        return;
    }

    if json.contains("\"type\":\"cursor_state\"") {
        let active = json.contains("\"sandbox\":true");
        let menu_open = MENU_OPEN.load(Ordering::Acquire);
        let studio_open = STUDIO_OPEN.load(Ordering::Acquire);
        let interactive_open = (active || menu_open || studio_open) && json.contains("\"interactiveOpen\":true");
        if active && !menu_open && !studio_open {
            SANDBOX_ACTIVE.store(true, Ordering::Release);
        }
        let is_phone_interactive = PHONE_INTERACTIVE.load(Ordering::Acquire);
        INTERACTIVE_OPEN.store(interactive_open, Ordering::Release);
        INVENTORY_OPEN.store(interactive_open && !is_phone_interactive && !studio_open, Ordering::Release);
        if interactive_open {
            parse_cursor_from_json(&json);
        } else {
            CURSOR_L.store(false, Ordering::Release);
            CURSOR_R.store(false, Ordering::Release);
            CURSOR_WHEEL.store(0, Ordering::Release);
        }
        return;
    }

    if json.contains("\"type\":\"inventory_state\"") {
        let active = json.contains("\"sandbox\":true");
        let interactive_open = active && json.contains("\"interactiveOpen\":true");
        let symmetric = interactive_open && json.contains("\"container\":{");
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
        COCKPIT_SYMMETRIC.store(symmetric, Ordering::Release);
        INVENTORY_OPEN.store(interactive_open, Ordering::Release);
        INTERACTIVE_OPEN.store(interactive_open, Ordering::Release);
        return;
    }

    let active = json.contains("\"sandbox\":true");
    let hud_visible = active && json.contains("\"visible\":true");
    let pause_open = active && json.contains("\"pauseOpen\":true");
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
        PHONE_INTERACTIVE.store(false, Ordering::Release);
    } else if active && pause_open {
        INVENTORY_OPEN.store(false, Ordering::Release);
        INTERACTIVE_OPEN.store(true, Ordering::Release);
    }
}

fn parse_npc_anchor_from_json(json: &str) {
    let px = extract_json_i32(json, "\"px\":");
    let py = extract_json_i32(json, "\"py\":");
    if let (Some(x), Some(y)) = (px, py) {
        NPC_PROMPT_X.store(x.clamp(0, 10000), Ordering::Release);
        NPC_PROMPT_Y.store(y.clamp(0, 10000), Ordering::Release);
    }
}

fn extract_json_i32(json: &str, key: &str) -> Option<i32> {
    let start = json.find(key)? + key.len();
    let rest = json[start..].trim_start();
    let end = rest
        .find(|c: char| !c.is_ascii_digit() && c != '-')
        .unwrap_or(rest.len());
    rest[..end].parse::<i32>().ok()
}

fn parse_cursor_from_json(json: &str) {
    if let Some(start) = json.find("\"cursor\":[") {
        let rest = &json[start + 10..];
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

fn perform_ws_handshake(stream: &mut TcpStream, port: u16) -> Result<(), ()> {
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

    let mut buf = [0u8; 1024];
    let mut total = 0usize;
    while total < buf.len() {
        let n = stream.read(&mut buf[total..]).map_err(|_| ())?;
        if n == 0 {
            return Err(());
        }
        total += n;
        if let Ok(text) = std::str::from_utf8(&buf[..total]) {
            if text.contains("\r\n\r\n") {
                return if text.starts_with("HTTP/1.1 101") {
                    Ok(())
                } else {
                    Err(())
                };
            }
        }
    }
    Err(())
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

fn read_ws_loop(stream: &mut TcpStream) {
    let mut header = [0u8; 2];
    let mut last_rx = Instant::now();

    loop {
        for cmd in drain_outgoing() {
            if send_ws_text_frame(stream, &cmd).is_err() {
                return;
            }
        }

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

        // Once a frame starts, allow up to 1s for the remainder of the frame.
        let _ = stream.set_read_timeout(Some(Duration::from_millis(1000)));
        if stream.read_exact(&mut header[1..2]).is_err() {
            break;
        }

        let opcode = header[0] & 0x0F;
        let masked = (header[1] & 0x80) != 0;
        let mut len = (header[1] & 0x7F) as usize;

        if len == 126 {
            let mut ext = [0u8; 2];
            if stream.read_exact(&mut ext).is_err() {
                break;
            }
            len = u16::from_be_bytes(ext) as usize;
        } else if len == 127 {
            let mut ext = [0u8; 8];
            if stream.read_exact(&mut ext).is_err() {
                break;
            }
            len = u64::from_be_bytes(ext) as usize;
        }

        if len > 512 * 1024 {
            break;
        }

        let mut mask = [0u8; 4];
        if masked && stream.read_exact(&mut mask).is_err() {
            break;
        }

        let mut payload = vec![0u8; len];
        if len > 0 && stream.read_exact(&mut payload).is_err() {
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
