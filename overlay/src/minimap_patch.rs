use std::ffi::c_void;
use std::sync::atomic::{AtomicBool, Ordering};
use windows::Win32::System::LibraryLoader::GetModuleHandleW;
use windows::Win32::System::Memory::{
    VirtualQuery, MEMORY_BASIC_INFORMATION, MEM_COMMIT, PAGE_EXECUTE_READWRITE, PAGE_READWRITE,
};

static PATCHED: AtomicBool = AtomicBool::new(false);
static ATTEMPTED: AtomicBool = AtomicBool::new(false);

const ENTRY_STRIDE: usize = 120; // 100-byte name + 4x f32 (16B) + alignX/Y (2B) + 2B pad
const FLOAT_OFFSET: usize = 100;

pub fn is_patched() -> bool {
    PATCHED.load(Ordering::Acquire)
}

#[inline]
unsafe fn read_f32_quad(ptr: *const u8) -> [f32; 4] {
    let f = ptr as *const f32;
    [*f, *f.add(1), *f.add(2), *f.add(3)]
}

#[inline]
unsafe fn write_f32_quad(ptr: *mut u8, vals: [f32; 4]) {
    let f = ptr as *mut f32;
    *f = vals[0];
    *f.add(1) = vals[1];
    *f.add(2) = vals[2];
    *f.add(3) = vals[3];
}

#[inline]
unsafe fn matches_bytes(ptr: *const u8, needle: &[u8]) -> bool {
    std::slice::from_raw_parts(ptr, needle.len()) == needle
}

unsafe fn scan_range_for_minimap_table(start_addr: usize, max_addr: usize) -> Option<String> {
    let mut addr = start_addr;
    let mut mbi = MEMORY_BASIC_INFORMATION::default();

    while addr < max_addr {
        let ret = VirtualQuery(
            Some(addr as *const c_void),
            &mut mbi,
            std::mem::size_of::<MEMORY_BASIC_INFORMATION>(),
        );
        if ret == 0 {
            break;
        }

        let region_size = mbi.RegionSize;
        if region_size == 0 {
            break;
        }

        // GTA5.exe .data section is commonly PAGE_EXECUTE_READWRITE (rwxp) due to Arxan!
        let is_rw = mbi.Protect == PAGE_READWRITE || mbi.Protect == PAGE_EXECUTE_READWRITE;
        if mbi.State == MEM_COMMIT
            && is_rw
            && region_size >= ENTRY_STRIDE * 3
            && region_size <= 256 * 1024 * 1024
        {
            let base = mbi.BaseAddress as usize;
            let end = base.saturating_add(region_size);
            let limit = end.saturating_sub(ENTRY_STRIDE * 3);
            let mut cur = base;
            while cur <= limit {
                // Fast first-byte check ('m') before comparing full triplet
                if *(cur as *const u8) == b'm'
                    && matches_bytes(cur as *const u8, b"minimap\0")
                    && matches_bytes((cur + ENTRY_STRIDE) as *const u8, b"minimap_mask\0")
                    && matches_bytes((cur + ENTRY_STRIDE * 2) as *const u8, b"minimap_blur\0")
                {
                    let mm_f = read_f32_quad((cur + FLOAT_OFFSET) as *const u8);
                    let mk_f = read_f32_quad((cur + ENTRY_STRIDE + FLOAT_OFFSET) as *const u8);
                    let bl_f = read_f32_quad((cur + ENTRY_STRIDE * 2 + FLOAT_OFFSET) as *const u8);

                    // Sanity-check that these are valid normalized frontend.xml floats
                    if mm_f[2] > 0.05
                        && mm_f[2] < 0.5
                        && mm_f[3] > 0.05
                        && mm_f[3] < 0.5
                        && mk_f[2] > 0.05
                        && bl_f[2] > 0.05
                    {
                        // Shift UP by -0.042 and shrink height to 0.74x so native flat minimap
                        // lies inside v:[0.806..0.936], 100% strictly inside the curved visor box.
                        const DY: f32 = -0.042;
                        const SY: f32 = 0.74;

                        write_f32_quad(
                            (cur + FLOAT_OFFSET) as *mut u8,
                            [mm_f[0], mm_f[1] + DY, mm_f[2], mm_f[3] * SY],
                        );
                        write_f32_quad(
                            (cur + ENTRY_STRIDE + FLOAT_OFFSET) as *mut u8,
                            [mk_f[0], mk_f[1] + DY, mk_f[2], mk_f[3] * SY],
                        );
                        write_f32_quad(
                            (cur + ENTRY_STRIDE * 2 + FLOAT_OFFSET) as *mut u8,
                            [bl_f[0], bl_f[1] + DY, bl_f[2], bl_f[3] * SY],
                        );

                        PATCHED.store(true, Ordering::Release);
                        return Some(format!(
                            "table={:#x} (prot={:#x}, orig_mm={:?})",
                            cur, mbi.Protect.0, mm_f
                        ));
                    }
                }
                cur += 4;
            }
        }

        addr = (mbi.BaseAddress as usize).saturating_add(region_size);
    }

    None
}

/// Scans GTA5.exe's RW/RWX memory for the parsed `frontend.xml` minimap layout table
/// (`minimap`, `minimap_mask`, `minimap_blur`, 120-byte stride, floats at +100)
/// and raises/shrinks the native flat minimap into v:[0.806..0.936] so that it fits
/// 100% strictly inside the True 3D Curved Visor quadrilateral (both top and bottom curved,
/// zero exposed flat wedge, zero blur).
pub unsafe fn try_patch_native_minimap_for_visor() -> Result<String, String> {
    if ATTEMPTED.swap(true, Ordering::SeqCst) {
        return if is_patched() {
            Ok("already patched".to_string())
        } else {
            Err("already attempted (not found)".to_string())
        };
    }

    // Fast path: scan GTA5.exe main module range first (~128 MB from base)
    if let Ok(hmod) = GetModuleHandleW(None) {
        let mod_base = hmod.0 as usize;
        if mod_base != 0 {
            if let Some(info) =
                scan_range_for_minimap_table(mod_base, mod_base.saturating_add(160 * 1024 * 1024))
            {
                return Ok(info);
            }
        }
    }

    // Fallback: full user-space RW/RWX scan
    if let Some(info) = scan_range_for_minimap_table(0x10000, 0x7FFF_0000_0000) {
        return Ok(info);
    }

    Err("CMinimapData table not found in RW/RWX memory".to_string())
}
