use std::mem::size_of;
use windows::core::{s, Interface, PCSTR};
use windows::Win32::Graphics::Direct3D::{ID3DBlob, D3D_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP};
use windows::Win32::Graphics::Direct3D::Fxc::D3DCompile;
use windows::Win32::Graphics::Direct3D11::*;
use windows::Win32::Graphics::Dxgi::Common::{
    DXGI_FORMAT, DXGI_FORMAT_B8G8R8A8_UNORM, DXGI_FORMAT_R32G32_FLOAT, DXGI_SAMPLE_DESC,
};
use windows::Win32::Graphics::Dxgi::IDXGISwapChain;

const QUAD_VERTEX_COUNT: u32 = 4;

// Native GTA V minimap copy sub-region (covers bottom-left corner with generous margin)
const COPY_U_MAX: f32 = 0.22;
const COPY_V_MIN: f32 = 0.72;

// Embedded fallback shader (single source of truth is overlay/visor.hlsl;
// runtime hot-reload reads evov_overlay/visor.hlsl whenever modified or on F10).
const EMBEDDED_VISOR_HLSL: &str = include_str!("../visor.hlsl");

#[repr(C)]
#[derive(Clone, Copy)]
struct VisorVertex {
    pos: [f32; 2],
    uv: [f32; 2],
}

#[repr(C)]
#[derive(Clone, Copy)]
struct VisorParams {
    hud_alpha: f32,
    slide_uv: f32,
    parallax_uv: [f32; 2],
    npc_prompt: [f32; 4],
    cursor_state: [f32; 4],
}

pub struct VisorRenderer {
    vs: ID3D11VertexShader,
    ps_visor: ID3D11PixelShader,
    ps_flat: ID3D11PixelShader,
    ps_cockpit: ID3D11PixelShader,
    ps_minimap: ID3D11PixelShader,
    ps_minimap_clean: ID3D11PixelShader,
    input_layout: ID3D11InputLayout,
    vertex_buffer: ID3D11Buffer,
    params_cb: ID3D11Buffer,
    blend_premul: ID3D11BlendState,
    blend_alpha: ID3D11BlendState,
    rasterizer_state: ID3D11RasterizerState,
    depth_stencil_state: ID3D11DepthStencilState,
    sampler_state: ID3D11SamplerState,
    texture: ID3D11Texture2D,
    srv: ID3D11ShaderResourceView,
    minimap_copy_tex: Option<ID3D11Texture2D>,
    minimap_copy_srv: Option<ID3D11ShaderResourceView>,
    clean_world_tex: Option<ID3D11Texture2D>,
    clean_world_srv: Option<ID3D11ShaderResourceView>,
    minimap_copy_format: DXGI_FORMAT,
    minimap_copy_w: u32,
    minimap_copy_y: u32,
    minimap_copy_h: u32,
    width: u32,
    height: u32,
}

unsafe impl Send for VisorRenderer {}

impl VisorRenderer {
    pub unsafe fn new(
        device: &ID3D11Device,
        width: u32,
        height: u32,
        external_hlsl: Option<&str>,
    ) -> Result<Self, String> {
        let hlsl = external_hlsl.unwrap_or(EMBEDDED_VISOR_HLSL);
        let vs_blob = compile_shader(hlsl, "VSMain", "vs_5_0")?;
        let ps_visor_blob = compile_shader(hlsl, "PSVisor", "ps_5_0")?;
        let ps_flat_blob = compile_shader(hlsl, "PSFlat", "ps_5_0")?;
        let ps_cockpit_blob = compile_shader(hlsl, "PSInventoryCockpit", "ps_5_0")?;
        let ps_minimap_blob = compile_shader(hlsl, "PSMinimapVisor", "ps_5_0")?;
        let ps_minimap_clean_blob = compile_shader(hlsl, "PSMinimapVisorClean", "ps_5_0")?;

        let vs_bytes = std::slice::from_raw_parts(
            vs_blob.GetBufferPointer() as *const u8,
            vs_blob.GetBufferSize(),
        );
        let ps_visor_bytes = std::slice::from_raw_parts(
            ps_visor_blob.GetBufferPointer() as *const u8,
            ps_visor_blob.GetBufferSize(),
        );
        let ps_flat_bytes = std::slice::from_raw_parts(
            ps_flat_blob.GetBufferPointer() as *const u8,
            ps_flat_blob.GetBufferSize(),
        );
        let ps_cockpit_bytes = std::slice::from_raw_parts(
            ps_cockpit_blob.GetBufferPointer() as *const u8,
            ps_cockpit_blob.GetBufferSize(),
        );
        let ps_minimap_bytes = std::slice::from_raw_parts(
            ps_minimap_blob.GetBufferPointer() as *const u8,
            ps_minimap_blob.GetBufferSize(),
        );
        let ps_minimap_clean_bytes = std::slice::from_raw_parts(
            ps_minimap_clean_blob.GetBufferPointer() as *const u8,
            ps_minimap_clean_blob.GetBufferSize(),
        );

        let mut vs = None;
        device
            .CreateVertexShader(vs_bytes, None, Some(&mut vs))
            .map_err(|e| format!("CreateVertexShader failed: {e}"))?;
        let vs = vs.ok_or("CreateVertexShader returned None")?;

        let mut ps_visor = None;
        device
            .CreatePixelShader(ps_visor_bytes, None, Some(&mut ps_visor))
            .map_err(|e| format!("CreatePixelShader(PSVisor) failed: {e}"))?;
        let ps_visor = ps_visor.ok_or("CreatePixelShader(PSVisor) returned None")?;

        let mut ps_flat = None;
        device
            .CreatePixelShader(ps_flat_bytes, None, Some(&mut ps_flat))
            .map_err(|e| format!("CreatePixelShader(PSFlat) failed: {e}"))?;
        let ps_flat = ps_flat.ok_or("CreatePixelShader(PSFlat) returned None")?;

        let mut ps_cockpit = None;
        device
            .CreatePixelShader(ps_cockpit_bytes, None, Some(&mut ps_cockpit))
            .map_err(|e| format!("CreatePixelShader(PSInventoryCockpit) failed: {e}"))?;
        let ps_cockpit = ps_cockpit.ok_or("CreatePixelShader(PSInventoryCockpit) returned None")?;

        let mut ps_minimap = None;
        device
            .CreatePixelShader(ps_minimap_bytes, None, Some(&mut ps_minimap))
            .map_err(|e| format!("CreatePixelShader(PSMinimapVisor) failed: {e}"))?;
        let ps_minimap = ps_minimap.ok_or("CreatePixelShader(PSMinimapVisor) returned None")?;

        let mut ps_minimap_clean = None;
        device
            .CreatePixelShader(ps_minimap_clean_bytes, None, Some(&mut ps_minimap_clean))
            .map_err(|e| format!("CreatePixelShader(PSMinimapVisorClean) failed: {e}"))?;
        let ps_minimap_clean =
            ps_minimap_clean.ok_or("CreatePixelShader(PSMinimapVisorClean) returned None")?;

        let layout_desc = [
            D3D11_INPUT_ELEMENT_DESC {
                SemanticName: s!("POSITION"),
                SemanticIndex: 0,
                Format: DXGI_FORMAT_R32G32_FLOAT,
                InputSlot: 0,
                AlignedByteOffset: 0,
                InputSlotClass: D3D11_INPUT_PER_VERTEX_DATA,
                InstanceDataStepRate: 0,
            },
            D3D11_INPUT_ELEMENT_DESC {
                SemanticName: s!("TEXCOORD"),
                SemanticIndex: 0,
                Format: DXGI_FORMAT_R32G32_FLOAT,
                InputSlot: 0,
                AlignedByteOffset: 8,
                InputSlotClass: D3D11_INPUT_PER_VERTEX_DATA,
                InstanceDataStepRate: 0,
            },
        ];

        let mut input_layout = None;
        device
            .CreateInputLayout(&layout_desc, vs_bytes, Some(&mut input_layout))
            .map_err(|e| format!("CreateInputLayout failed: {e}"))?;
        let input_layout = input_layout.ok_or("CreateInputLayout returned None")?;

        // Single fullscreen quad (4 vertices) — all visor curvature is computed per-pixel.
        let vertices = [
            VisorVertex { pos: [-1.0,  1.0], uv: [0.0, 0.0] },
            VisorVertex { pos: [-1.0, -1.0], uv: [0.0, 1.0] },
            VisorVertex { pos: [ 1.0,  1.0], uv: [1.0, 0.0] },
            VisorVertex { pos: [ 1.0, -1.0], uv: [1.0, 1.0] },
        ];

        let vb_desc = D3D11_BUFFER_DESC {
            ByteWidth: (vertices.len() * size_of::<VisorVertex>()) as u32,
            Usage: D3D11_USAGE_IMMUTABLE,
            BindFlags: D3D11_BIND_VERTEX_BUFFER.0 as u32,
            CPUAccessFlags: 0,
            MiscFlags: 0,
            StructureByteStride: 0,
        };
        let vb_init = D3D11_SUBRESOURCE_DATA {
            pSysMem: vertices.as_ptr() as *const _,
            SysMemPitch: 0,
            SysMemSlicePitch: 0,
        };
        let mut vertex_buffer = None;
        device
            .CreateBuffer(&vb_desc, Some(&vb_init), Some(&mut vertex_buffer))
            .map_err(|e| format!("CreateBuffer(VB) failed: {e}"))?;
        let vertex_buffer = vertex_buffer.ok_or("CreateBuffer returned None")?;

        let cb_desc = D3D11_BUFFER_DESC {
            ByteWidth: size_of::<VisorParams>() as u32,
            Usage: D3D11_USAGE_DYNAMIC,
            BindFlags: D3D11_BIND_CONSTANT_BUFFER.0 as u32,
            CPUAccessFlags: D3D11_CPU_ACCESS_WRITE.0 as u32,
            MiscFlags: 0,
            StructureByteStride: 0,
        };
        let cb_init_data = VisorParams {
            hud_alpha: 1.0,
            slide_uv: 0.0,
            parallax_uv: [0.0, 0.0],
            npc_prompt: [0.5, 0.5, 0.0, 0.0],
            cursor_state: [0.5, 0.5, 0.0, 1.7777778],
        };
        let cb_init = D3D11_SUBRESOURCE_DATA {
            pSysMem: &cb_init_data as *const _ as *const _,
            SysMemPitch: 0,
            SysMemSlicePitch: 0,
        };
        let mut params_cb = None;
        device
            .CreateBuffer(&cb_desc, Some(&cb_init), Some(&mut params_cb))
            .map_err(|e| format!("CreateBuffer(CB) failed: {e}"))?;
        let params_cb = params_cb.ok_or("CreateBuffer(CB) returned None")?;

        // Premultiplied-alpha blending (Ultralight CPU surface output is premultiplied BGRA)
        let mut premul_desc = D3D11_BLEND_DESC::default();
        premul_desc.RenderTarget[0] = D3D11_RENDER_TARGET_BLEND_DESC {
            BlendEnable: true.into(),
            SrcBlend: D3D11_BLEND_ONE,
            DestBlend: D3D11_BLEND_INV_SRC_ALPHA,
            BlendOp: D3D11_BLEND_OP_ADD,
            SrcBlendAlpha: D3D11_BLEND_ONE,
            DestBlendAlpha: D3D11_BLEND_INV_SRC_ALPHA,
            BlendOpAlpha: D3D11_BLEND_OP_ADD,
            RenderTargetWriteMask: D3D11_COLOR_WRITE_ENABLE_ALL.0 as u8,
        };
        let mut blend_premul = None;
        device
            .CreateBlendState(&premul_desc, Some(&mut blend_premul))
            .map_err(|e| format!("CreateBlendState(premul) failed: {e}"))?;
        let blend_premul = blend_premul.ok_or("CreateBlendState(premul) returned None")?;

        // Standard straight-alpha blending for native minimap visor pass
        let mut alpha_desc = D3D11_BLEND_DESC::default();
        alpha_desc.RenderTarget[0] = D3D11_RENDER_TARGET_BLEND_DESC {
            BlendEnable: true.into(),
            SrcBlend: D3D11_BLEND_SRC_ALPHA,
            DestBlend: D3D11_BLEND_INV_SRC_ALPHA,
            BlendOp: D3D11_BLEND_OP_ADD,
            SrcBlendAlpha: D3D11_BLEND_ONE,
            DestBlendAlpha: D3D11_BLEND_INV_SRC_ALPHA,
            BlendOpAlpha: D3D11_BLEND_OP_ADD,
            RenderTargetWriteMask: D3D11_COLOR_WRITE_ENABLE_ALL.0 as u8,
        };
        let mut blend_alpha = None;
        device
            .CreateBlendState(&alpha_desc, Some(&mut blend_alpha))
            .map_err(|e| format!("CreateBlendState(alpha) failed: {e}"))?;
        let blend_alpha = blend_alpha.ok_or("CreateBlendState(alpha) returned None")?;

        let rast_desc = D3D11_RASTERIZER_DESC {
            FillMode: D3D11_FILL_SOLID,
            CullMode: D3D11_CULL_NONE,
            DepthClipEnable: false.into(),
            ScissorEnable: false.into(),
            ..Default::default()
        };
        let mut rasterizer_state = None;
        device
            .CreateRasterizerState(&rast_desc, Some(&mut rasterizer_state))
            .map_err(|e| format!("CreateRasterizerState failed: {e}"))?;
        let rasterizer_state = rasterizer_state.ok_or("CreateRasterizerState returned None")?;

        let ds_desc = D3D11_DEPTH_STENCIL_DESC {
            DepthEnable: false.into(),
            StencilEnable: false.into(),
            ..Default::default()
        };
        let mut depth_stencil_state = None;
        device
            .CreateDepthStencilState(&ds_desc, Some(&mut depth_stencil_state))
            .map_err(|e| format!("CreateDepthStencilState failed: {e}"))?;
        let depth_stencil_state = depth_stencil_state.ok_or("CreateDepthStencilState returned None")?;

        let samp_desc = D3D11_SAMPLER_DESC {
            Filter: D3D11_FILTER_MIN_MAG_MIP_LINEAR,
            AddressU: D3D11_TEXTURE_ADDRESS_CLAMP,
            AddressV: D3D11_TEXTURE_ADDRESS_CLAMP,
            AddressW: D3D11_TEXTURE_ADDRESS_CLAMP,
            ComparisonFunc: D3D11_COMPARISON_NEVER,
            MinLOD: 0.0,
            MaxLOD: f32::MAX,
            ..Default::default()
        };
        let mut sampler_state = None;
        device
            .CreateSamplerState(&samp_desc, Some(&mut sampler_state))
            .map_err(|e| format!("CreateSamplerState failed: {e}"))?;
        let sampler_state = sampler_state.ok_or("CreateSamplerState returned None")?;

        let (texture, srv) = create_ui_texture(device, width, height)?;

        Ok(Self {
            vs,
            ps_visor,
            ps_flat,
            ps_cockpit,
            ps_minimap,
            ps_minimap_clean,
            input_layout,
            vertex_buffer,
            params_cb,
            blend_premul,
            blend_alpha,
            rasterizer_state,
            depth_stencil_state,
            sampler_state,
            texture,
            srv,
            minimap_copy_tex: None,
            minimap_copy_srv: None,
            clean_world_tex: None,
            clean_world_srv: None,
            minimap_copy_format: DXGI_FORMAT(0),
            minimap_copy_w: 0,
            minimap_copy_y: 0,
            minimap_copy_h: 0,
            width,
            height,
        })
    }

    pub fn texture(&self) -> &ID3D11Texture2D {
        &self.texture
    }

    pub unsafe fn reload_shaders(&mut self, device: &ID3D11Device, hlsl: &str) -> Result<(), String> {
        let ps_visor_blob = compile_shader(hlsl, "PSVisor", "ps_5_0")?;
        let ps_flat_blob = compile_shader(hlsl, "PSFlat", "ps_5_0")?;
        let ps_cockpit_blob = compile_shader(hlsl, "PSInventoryCockpit", "ps_5_0")?;
        let ps_minimap_blob = compile_shader(hlsl, "PSMinimapVisor", "ps_5_0")?;
        let ps_minimap_clean_blob = compile_shader(hlsl, "PSMinimapVisorClean", "ps_5_0")?;

        let make_ps = |blob: &ID3DBlob, name: &str| -> Result<ID3D11PixelShader, String> {
            let bytes = std::slice::from_raw_parts(
                blob.GetBufferPointer() as *const u8,
                blob.GetBufferSize(),
            );
            let mut ps = None;
            device
                .CreatePixelShader(bytes, None, Some(&mut ps))
                .map_err(|e| format!("CreatePixelShader({name}) failed: {e}"))?;
            ps.ok_or_else(|| format!("CreatePixelShader({name}) returned None"))
        };

        let ps_visor = make_ps(&ps_visor_blob, "PSVisor")?;
        let ps_flat = make_ps(&ps_flat_blob, "PSFlat")?;
        let ps_cockpit = make_ps(&ps_cockpit_blob, "PSInventoryCockpit")?;
        let ps_minimap = make_ps(&ps_minimap_blob, "PSMinimapVisor")?;
        let ps_minimap_clean = make_ps(&ps_minimap_clean_blob, "PSMinimapVisorClean")?;

        self.ps_visor = ps_visor;
        self.ps_flat = ps_flat;
        self.ps_cockpit = ps_cockpit;
        self.ps_minimap = ps_minimap;
        self.ps_minimap_clean = ps_minimap_clean;
        Ok(())
    }

    /// Returns `(clean_world_tex_raw_ptr, copy_w, copy_y, copy_h)` for the OMSetRenderTargets hook.
    pub fn clean_world_target_info(&self) -> Option<(usize, u32, u32, u32)> {
        let tex = self.clean_world_tex.as_ref()?;
        if self.minimap_copy_w == 0 || self.minimap_copy_h == 0 {
            return None;
        }
        Some((
            tex.as_raw() as usize,
            self.minimap_copy_w,
            self.minimap_copy_y,
            self.minimap_copy_h,
        ))
    }

    pub unsafe fn ensure_size(&mut self, device: &ID3D11Device, width: u32, height: u32) -> Result<bool, String> {
        let w = width.max(64);
        let h = height.max(64);
        if w == self.width && h == self.height {
            return Ok(false);
        }
        let (tex, srv) = create_ui_texture(device, w, h)?;
        self.texture = tex;
        self.srv = srv;
        self.minimap_copy_tex = None;
        self.minimap_copy_srv = None;
        self.clean_world_tex = None;
        self.clean_world_srv = None;
        self.minimap_copy_w = 0;
        self.minimap_copy_y = 0;
        self.minimap_copy_h = 0;
        self.width = w;
        self.height = h;
        Ok(true)
    }

    unsafe fn ensure_minimap_copy(
        &mut self,
        device: &ID3D11Device,
        bb_desc: &D3D11_TEXTURE2D_DESC,
    ) -> Option<(u32, u32, u32)> {
        if bb_desc.SampleDesc.Count > 1 {
            return None;
        }
        let copy_w = ((bb_desc.Width as f32 * COPY_U_MAX).ceil() as u32).clamp(16, bb_desc.Width);
        let copy_y = ((bb_desc.Height as f32 * COPY_V_MIN).floor() as u32).min(bb_desc.Height.saturating_sub(16));
        let copy_h = bb_desc.Height.saturating_sub(copy_y).max(16);

        if self.minimap_copy_tex.is_none()
            || self.clean_world_tex.is_none()
            || self.minimap_copy_format != bb_desc.Format
            || self.minimap_copy_w != copy_w
            || self.minimap_copy_h != copy_h
        {
            let desc = D3D11_TEXTURE2D_DESC {
                Width: copy_w,
                Height: copy_h,
                MipLevels: 1,
                ArraySize: 1,
                Format: bb_desc.Format,
                SampleDesc: DXGI_SAMPLE_DESC { Count: 1, Quality: 0 },
                Usage: D3D11_USAGE_DEFAULT,
                BindFlags: D3D11_BIND_SHADER_RESOURCE.0 as u32,
                CPUAccessFlags: 0,
                MiscFlags: 0,
            };
            let mut tex = None;
            if device.CreateTexture2D(&desc, None, Some(&mut tex)).is_err() {
                return None;
            }
            let tex = tex?;
            let mut srv = None;
            if device.CreateShaderResourceView(&tex, None, Some(&mut srv)).is_err() {
                return None;
            }
            let srv = srv?;

            let mut cw_tex = None;
            if device.CreateTexture2D(&desc, None, Some(&mut cw_tex)).is_err() {
                return None;
            }
            let cw_tex = cw_tex?;
            let mut cw_srv = None;
            if device.CreateShaderResourceView(&cw_tex, None, Some(&mut cw_srv)).is_err() {
                return None;
            }
            let cw_srv = cw_srv?;

            self.minimap_copy_tex = Some(tex);
            self.minimap_copy_srv = Some(srv);
            self.clean_world_tex = Some(cw_tex);
            self.clean_world_srv = Some(cw_srv);
            self.minimap_copy_format = bb_desc.Format;
            self.minimap_copy_w = copy_w;
            self.minimap_copy_y = copy_y;
            self.minimap_copy_h = copy_h;
        }

        Some((copy_w, copy_y, copy_h))
    }

    // Creates and drops the backbuffer RTV strictly within the single Present call so
    // we hold ZERO references to the DXGI backbuffer across frames (safe with ReShade
    // and SetFullscreenState/ResizeBuffers). Returns the backbuffer's raw resource pointer.
    pub unsafe fn draw(
        &mut self,
        device: &ID3D11Device,
        ctx: &ID3D11DeviceContext,
        swap_chain: &IDXGISwapChain,
        flat: bool,
        cockpit_3d: bool,
        warp_minimap: bool,
        clean_world_ready: bool,
        hud_alpha: f32,
        slide_uv: f32,
        parallax_uv: [f32; 2],
        npc_prompt: [f32; 4],
        cursor_state: [f32; 4],
    ) -> usize {
        let Ok(backbuffer) = swap_chain.GetBuffer::<ID3D11Texture2D>(0) else {
            return 0;
        };
        let bb_raw = backbuffer.as_raw() as usize;
        let Ok(rtv) = create_rtv(device, &backbuffer) else {
            return bb_raw;
        };

        // Optional Pass 1 prep: copy just the bottom-left corner of the backbuffer (native minimap)
        let mut minimap_ready = false;
        if warp_minimap && !flat {
            let mut bb_desc = D3D11_TEXTURE2D_DESC::default();
            backbuffer.GetDesc(&mut bb_desc);
            if let Some((copy_w, copy_y, copy_h)) = self.ensure_minimap_copy(device, &bb_desc) {
                if let Some(ref copy_tex) = self.minimap_copy_tex {
                    let src_box = D3D11_BOX {
                        left: 0,
                        top: copy_y,
                        front: 0,
                        right: copy_w,
                        bottom: copy_y + copy_h,
                        back: 1,
                    };
                    ctx.CopySubresourceRegion(copy_tex, 0, 0, 0, 0, &backbuffer, 0, Some(&src_box));
                    minimap_ready = true;
                }
            }
        }

        let mut prev_rtv: [Option<ID3D11RenderTargetView>; 1] = [None];
        let mut prev_dsv: Option<ID3D11DepthStencilView> = None;
        ctx.OMGetRenderTargets(Some(&mut prev_rtv), Some(&mut prev_dsv));

        let mut prev_blend: Option<ID3D11BlendState> = None;
        let mut prev_blend_factor = [0.0f32; 4];
        let mut prev_sample_mask = 0u32;
        ctx.OMGetBlendState(Some(&mut prev_blend), Some(&mut prev_blend_factor), Some(&mut prev_sample_mask));

        let mut prev_ds: Option<ID3D11DepthStencilState> = None;
        let mut prev_stencil_ref = 0u32;
        ctx.OMGetDepthStencilState(Some(&mut prev_ds), Some(&mut prev_stencil_ref));

        let prev_rast = ctx.RSGetState().ok();
        let mut num_vp = 1u32;
        let mut prev_vp = [D3D11_VIEWPORT::default()];
        ctx.RSGetViewports(&mut num_vp, Some(prev_vp.as_mut_ptr()));

        let prev_topology = ctx.IAGetPrimitiveTopology();
        let prev_layout = ctx.IAGetInputLayout().ok();
        let mut prev_vb: [Option<ID3D11Buffer>; 1] = [None];
        let mut prev_stride = [0u32];
        let mut prev_offset = [0u32];
        ctx.IAGetVertexBuffers(0, 1, Some(prev_vb.as_mut_ptr()), Some(prev_stride.as_mut_ptr()), Some(prev_offset.as_mut_ptr()));

        let mut prev_vs: Option<ID3D11VertexShader> = None;
        ctx.VSGetShader(&mut prev_vs, None, None);
        let mut prev_ps: Option<ID3D11PixelShader> = None;
        ctx.PSGetShader(&mut prev_ps, None, None);
        let mut prev_srv: [Option<ID3D11ShaderResourceView>; 2] = [None, None];
        ctx.PSGetShaderResources(0, Some(&mut prev_srv));
        let mut prev_samp: [Option<ID3D11SamplerState>; 1] = [None];
        ctx.PSGetSamplers(0, Some(&mut prev_samp));
        let mut prev_ps_cb: [Option<ID3D11Buffer>; 1] = [None];
        ctx.PSGetConstantBuffers(0, Some(&mut prev_ps_cb));

        let mut mapped = D3D11_MAPPED_SUBRESOURCE::default();
        if ctx.Map(&self.params_cb, 0, D3D11_MAP_WRITE_DISCARD, 0, Some(&mut mapped)).is_ok() {
            let dst = mapped.pData as *mut VisorParams;
            *dst = VisorParams {
                hud_alpha: hud_alpha.clamp(0.0, 1.0),
                slide_uv,
                parallax_uv,
                npc_prompt,
                cursor_state,
            };
            ctx.Unmap(&self.params_cb, 0);
        }

        let vp = D3D11_VIEWPORT {
            TopLeftX: 0.0,
            TopLeftY: 0.0,
            Width: self.width as f32,
            Height: self.height as f32,
            MinDepth: 0.0,
            MaxDepth: 1.0,
        };
        ctx.RSSetViewports(Some(&[vp]));
        ctx.RSSetState(&self.rasterizer_state);
        ctx.OMSetRenderTargets(Some(&[Some(rtv.clone())]), None);
        ctx.OMSetDepthStencilState(&self.depth_stencil_state, 0);

        let stride = size_of::<VisorVertex>() as u32;
        let offset = 0u32;
        ctx.IASetInputLayout(&self.input_layout);
        ctx.IASetVertexBuffers(0, 1, Some(&Some(self.vertex_buffer.clone())), Some(&stride), Some(&offset));
        ctx.IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
        ctx.VSSetShader(&self.vs, None);
        ctx.PSSetSamplers(0, Some(&[Some(self.sampler_state.clone())]));
        ctx.PSSetConstantBuffers(0, Some(&[Some(self.params_cb.clone())]));

        // Pass 1: Curved Visor Native GTA V Minimap
        if minimap_ready {
            if let Some(ref mm_srv) = self.minimap_copy_srv {
                ctx.OMSetBlendState(&self.blend_alpha, Some(&[0.0; 4]), 0xFFFFFFFF);
                if clean_world_ready {
                    if let Some(ref cw_srv) = self.clean_world_srv {
                        ctx.PSSetShader(&self.ps_minimap_clean, None);
                        ctx.PSSetShaderResources(
                            0,
                            Some(&[Some(mm_srv.clone()), Some(cw_srv.clone())]),
                        );
                        ctx.Draw(QUAD_VERTEX_COUNT, 0);
                    }
                } else {
                    ctx.PSSetShader(&self.ps_minimap, None);
                    ctx.PSSetShaderResources(0, Some(&[Some(mm_srv.clone()), None]));
                    ctx.Draw(QUAD_VERTEX_COUNT, 0);
                }
            }
        }

        // Pass 2: Curved Visor React HUD or GPU 3D Cockpit Inventory
        ctx.OMSetBlendState(&self.blend_premul, Some(&[0.0; 4]), 0xFFFFFFFF);
        let ps = if cockpit_3d {
            &self.ps_cockpit
        } else if flat {
            &self.ps_flat
        } else {
            &self.ps_visor
        };
        ctx.PSSetShader(ps, None);
        ctx.PSSetShaderResources(0, Some(&[Some(self.srv.clone()), None]));
        ctx.Draw(QUAD_VERTEX_COUNT, 0);

        // Restore GTA V state and release temporary RTV & backbuffer immediately
        ctx.PSSetConstantBuffers(0, Some(&prev_ps_cb));
        ctx.PSSetShaderResources(0, Some(&prev_srv));
        ctx.PSSetSamplers(0, Some(&prev_samp));
        ctx.VSSetShader(prev_vs.as_ref(), None);
        ctx.PSSetShader(prev_ps.as_ref(), None);
        ctx.IASetInputLayout(prev_layout.as_ref());
        ctx.IASetVertexBuffers(0, 1, Some(prev_vb.as_ptr()), Some(prev_stride.as_ptr()), Some(prev_offset.as_ptr()));
        ctx.IASetPrimitiveTopology(prev_topology);
        ctx.RSSetState(prev_rast.as_ref());
        if num_vp > 0 {
            ctx.RSSetViewports(Some(&prev_vp[..1]));
        }
        ctx.OMSetDepthStencilState(prev_ds.as_ref(), prev_stencil_ref);
        ctx.OMSetBlendState(prev_blend.as_ref(), Some(&prev_blend_factor), prev_sample_mask);
        ctx.OMSetRenderTargets(Some(&prev_rtv), prev_dsv.as_ref());
        drop(rtv);
        drop(backbuffer);
        bb_raw
    }
}

unsafe fn create_ui_texture(
    device: &ID3D11Device,
    width: u32,
    height: u32,
) -> Result<(ID3D11Texture2D, ID3D11ShaderResourceView), String> {
    let desc = D3D11_TEXTURE2D_DESC {
        Width: width.max(64),
        Height: height.max(64),
        MipLevels: 1,
        ArraySize: 1,
        Format: DXGI_FORMAT_B8G8R8A8_UNORM,
        SampleDesc: DXGI_SAMPLE_DESC { Count: 1, Quality: 0 },
        Usage: D3D11_USAGE_DEFAULT,
        BindFlags: D3D11_BIND_SHADER_RESOURCE.0 as u32,
        CPUAccessFlags: 0,
        MiscFlags: 0,
    };

    let mut tex = None;
    device
        .CreateTexture2D(&desc, None, Some(&mut tex))
        .map_err(|e| format!("CreateTexture2D failed: {e}"))?;
    let tex = tex.ok_or("CreateTexture2D returned None")?;

    let mut srv = None;
    device
        .CreateShaderResourceView(&tex, None, Some(&mut srv))
        .map_err(|e| format!("CreateShaderResourceView failed: {e}"))?;
    let srv = srv.ok_or("CreateShaderResourceView returned None")?;

    Ok((tex, srv))
}

unsafe fn create_rtv(
    device: &ID3D11Device,
    backbuffer: &ID3D11Texture2D,
) -> Result<ID3D11RenderTargetView, String> {
    let mut rtv = None;
    device
        .CreateRenderTargetView(backbuffer, None, Some(&mut rtv))
        .map_err(|e| format!("CreateRenderTargetView failed: {e}"))?;
    rtv.ok_or_else(|| "CreateRenderTargetView returned None".to_string())
}

unsafe fn compile_shader(source: &str, entry: &str, target: &str) -> Result<ID3DBlob, String> {
    let c_entry = std::ffi::CString::new(entry).unwrap();
    let c_target = std::ffi::CString::new(target).unwrap();
    let mut blob = None;
    let mut err_blob = None;
    let hr = D3DCompile(
        source.as_ptr() as *const _,
        source.len(),
        PCSTR::null(),
        None,
        None,
        PCSTR(c_entry.as_ptr() as *const u8),
        PCSTR(c_target.as_ptr() as *const u8),
        0,
        0,
        &mut blob,
        Some(&mut err_blob),
    );
    if hr.is_err() {
        let msg = if let Some(eb) = err_blob {
            let slice = std::slice::from_raw_parts(eb.GetBufferPointer() as *const u8, eb.GetBufferSize());
            String::from_utf8_lossy(slice).to_string()
        } else {
            format!("{hr:?}")
        };
        return Err(format!("D3DCompile({entry}) failed: {msg}"));
    }
    blob.ok_or_else(|| format!("D3DCompile({entry}) returned null blob"))
}
