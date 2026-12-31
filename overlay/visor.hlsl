struct VSInput {
    float2 pos : POSITION;
    float2 uv  : TEXCOORD0;
};

struct PSInput {
    float4 pos : SV_POSITION;
    float2 uv  : TEXCOORD0;
};

cbuffer VisorParams : register(b0) {
    float hudAlpha;
    float slideUv;
    float2 parallaxUv;
};

Texture2D uiTex : register(t0);
Texture2D cleanWorldTex : register(t1);
SamplerState uiSampler : register(s0);

PSInput VSMain(VSInput input) {
    PSInput output;
    output.pos = float4(input.pos.x, input.pos.y, 0.0, 1.0);
    output.uv = input.uv;
    return output;
}

float visorInverseV(float2 uv) {
    float s = uv.x * 2.0 - 1.0;
    float centerFactor = 1.0 - s * s;
    float zDepth = 1.0 + 0.14 * centerFactor;
    return 0.5 + (uv.y - 0.5) * zDepth;
}

float4 PSVisor(PSInput input) : SV_TARGET {
    float srcV = visorInverseV(input.uv);
    // Subtle edge-directional enter/exit slide: top elements glide down, bottom elements glide up
    float dir = (input.uv.y < 0.5) ? 1.0 : -1.0;
    srcV += dir * slideUv;
    if (srcV < 0.0 || srcV > 1.0) {
        return float4(0.0, 0.0, 0.0, 0.0);
    }
    return uiTex.Sample(uiSampler, float2(input.uv.x, srcV)) * hudAlpha;
}

float4 PSFlat(PSInput input) : SV_TARGET {
    return uiTex.Sample(uiSampler, input.uv) * hudAlpha;
}

// GPU Dual-Wing 3D Cockpit Perspective for Inventory (matches lib.rs inverse cursor math)
float2 cockpitInverseUv(float2 uv) {
    const float SPLIT_U = 0.5810;
    const float CAM_D = 0.90;
    float dx = uv.x - SPLIT_U;
    float cosT = (dx < 0.0) ? 0.98768834 : 0.97437006; // +9 deg left, -13 deg right
    float sinT = (dx < 0.0) ? 0.15643447 : -0.22495105;
    float denom = max(0.05, CAM_D * cosT - dx * sinT);
    float srcU = SPLIT_U + (dx * CAM_D) / denom;
    float srcV = 0.5 + (uv.y - 0.5) * (CAM_D * cosT) / denom;
    return float2(srcU, srcV);
}

float4 PSInventoryCockpit(PSInput input) : SV_TARGET {
    float t = saturate(hudAlpha);
    float2 srcUv = cockpitInverseUv(input.uv);

    // Flat full-screen dark backdrop (zero curved edges at top/bottom of screen)
    const float bgAlpha = 0.44;
    float4 bg = float4(0.0235 * bgAlpha, 0.0314 * bgAlpha, 0.0471 * bgAlpha, bgAlpha);

    // Settled state: bit-exact 1:1 UV match so cursor hit-testing and borders stay crisp
    if (t >= 0.999) {
        float4 uiSettled = (srcUv.x >= 0.0 && srcUv.x <= 1.0 && srcUv.y >= 0.0 && srcUv.y <= 1.0)
            ? uiTex.Sample(uiSampler, srcUv)
            : float4(0.0, 0.0, 0.0, 0.0);
        return (uiSettled + bg * (1.0 - uiSettled.a)) * t;
    }

    // Smooth continuous GPU scale-in + upward glide per wing + diagonal reveal sweep (0 ms CPU, zero card slicing)
    float lin = 1.0 - pow(max(0.0, 1.0 - t), 0.3333333);
    float invEase = 1.0 - lin;
    float ease = 1.0 - invEase * invEase * invEase;

    float2 wingCenter = (srcUv.x < 0.5810) ? float2(0.36, 0.50) : float2(0.70, 0.50);
    float invScale = 1.0 / lerp(0.93, 1.0, ease);
    float2 animUv = wingCenter + (srcUv - wingCenter) * invScale;
    animUv.y += (1.0 - ease) * 0.015;

    float4 ui = (animUv.x >= 0.0 && animUv.x <= 1.0 && animUv.y >= 0.0 && animUv.y <= 1.0)
        ? uiTex.Sample(uiSampler, animUv)
        : float4(0.0, 0.0, 0.0, 0.0);

    // Continuous top-left -> bottom-right diagonal wave reveal (no grid boundaries, no torn cards)
    float wavePos = saturate((animUv.x - 0.16) * 0.55 + (animUv.y - 0.10) * 0.75);
    float reveal = smoothstep(wavePos * 0.42, wavePos * 0.42 + 0.58, lin);
    ui *= reveal;

    float4 outCol = ui + bg * (1.0 - ui.a);
    return outCol * saturate(lin * 2.0);
}

// Fallback minimap visor when clean world snapshot is not yet captured
float4 PSMinimapVisor(PSInput input) : SV_TARGET {
    const float COPY_U_MAX = 0.22;
    const float COPY_V_MIN = 0.72;
    const float U0 = 0.0130;
    const float U1 = 0.1615;
    const float V0 = 0.8020;
    const float V1 = 0.9780;
    const float V_BOT = 0.9820;

    float2 uv = input.uv;
    if (uv.x < U0 || uv.x > U1 || uv.y < 0.75 || uv.y > V_BOT) {
        discard;
    }

    float s = uv.x * 2.0 - 1.0;
    float zDepth = 1.0 + 0.14 * (1.0 - s * s);
    float vTop = 0.5 + (V0 - 0.5) / zDepth;

    if (uv.y < vTop) {
        discard;
    }

    float t = saturate((uv.y - vTop) / (V_BOT - vTop));
    float srcV = lerp(V0, V1, t);

    float2 copyUv = float2(
        saturate(uv.x / COPY_U_MAX),
        saturate((srcV - COPY_V_MIN) / (1.0 - COPY_V_MIN))
    );
    float3 col = uiTex.Sample(uiSampler, copyUv).rgb;

    float dLeft = uv.x - U0;
    float dRight = U1 - uv.x;
    float dTop = uv.y - vTop;
    float dBot = V_BOT - uv.y;
    bool onEdge = (dLeft < 0.0009 || dRight < 0.0009 || dTop < 0.0014 || dBot < 0.0014);
    if (onEdge) {
        col = lerp(col, float3(0.55, 0.63, 0.56), 0.42);
    }
    return float4(col, saturate(hudAlpha));
}

// TRUE 3D Visor Minimap (Clean World Snapshot method, Hot-Reloadable via visor.hlsl):
// t0 = final backbuffer bottom-left (with native GTA V minimap)
// t1 = clean 3D world bottom-left captured via OMSetRenderTargets hook BEFORE minimap draw
float4 PSMinimapVisorClean(PSInput input) : SV_TARGET {
    const float COPY_U_MAX = 0.22;
    const float COPY_V_MIN = 0.72;

    // Generous erase box to wipe 100% of GTA V's native minimap + outer minimap_blur glow
    const float ERASE_U0 = 0.0000;
    const float ERASE_U1 = 0.1800;
    const float ERASE_V0 = 0.7600;
    const float ERASE_V1 = 0.9980;

    // Output True 3D Visor outer Obsidian frame (matches ALTA/GROVE ST at 0.7680 & Tactical Dock at 0.9360)
    const float U0 = 0.0130;
    const float U1 = 0.1615;
    const float V0_OUT = 0.7675;
    const float V1_OUT = 0.9365;

    // Inset rounded minimap viewport inside the unified Obsidian frame (9px circular corner radius)
    const float U_IN0 = 0.0156;
    const float U_IN1 = 0.1589;
    const float V_IN0 = 0.7705;
    const float V_IN1 = 0.9335;

    // Tight inner source crop: trims GTA V's feathered radarmasksm + 1px light inner border
    const float SRC_U0 = 0.0182;
    const float SRC_U1 = 0.1563;
    const float SRC_V0 = 0.8105;
    const float SRC_V1 = 0.9695;

    float2 uv = input.uv;
    if (uv.x < ERASE_U0 || uv.x > ERASE_U1 || uv.y < 0.73 || uv.y > ERASE_V1) {
        discard;
    }

    float s = uv.x * 2.0 - 1.0;
    float zDepth = 1.0 + 0.14 * (1.0 - s * s);
    // Match PSVisor's bottom-half slideUv offset so the 3D minimap glides in unison with header & 4-bar dock
    float vTop = 0.5 + (V0_OUT + slideUv - 0.5) / zDepth;
    float vBot = 0.5 + (V1_OUT + slideUv - 0.5) / zDepth;

    float2 worldUv = float2(
        saturate(uv.x / COPY_U_MAX),
        saturate((uv.y - COPY_V_MIN) / (1.0 - COPY_V_MIN))
    );
    float3 worldCol = cleanWorldTex.Sample(uiSampler, worldUv).rgb;

    if (uv.x >= U0 && uv.x <= U1 && uv.y >= vTop && uv.y <= vBot) {
        float vInTop = 0.5 + (V_IN0 + slideUv - 0.5) / zDepth;
        float vInBot = 0.5 + (V_IN1 + slideUv - 0.5) / zDepth;

        // Aspect-corrected rounded-rectangle SDF (true circular 9px corners in 16:9 screen space)
        float2 halfSize = float2((U_IN1 - U_IN0) * 0.5 * 1920.0, (vInBot - vInTop) * 0.5 * 1080.0);
        float2 p = float2(
            (uv.x - (U_IN0 + U_IN1) * 0.5) * 1920.0,
            (uv.y - (vInTop + vInBot) * 0.5) * 1080.0
        );
        float radius = 9.0;
        float2 q = abs(p) - (halfSize - float2(radius, radius));
        float sdf = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
        float mapMask = 1.0 - smoothstep(-0.75, 0.75, sdf);

        float tx = saturate((uv.x - U_IN0) / (U_IN1 - U_IN0));
        float ty = saturate((uv.y - vInTop) / (vInBot - vInTop));
        float srcU = lerp(SRC_U0, SRC_U1, tx);
        float srcV = lerp(SRC_V0, SRC_V1, ty);
        float2 copyUv = float2(
            saturate(srcU / COPY_U_MAX),
            saturate((srcV - COPY_V_MIN) / (1.0 - COPY_V_MIN))
        );
        float3 mapCol = uiTex.Sample(uiSampler, copyUv).rgb;

        // Unified translucent Obsidian frame (matches rgba(14, 16, 18, 0.92) of ALTA ST & Tactical Dock)
        float3 obsidianBg = lerp(worldCol, float3(0.055, 0.063, 0.072), 0.92);
        float3 finalCol = lerp(obsidianBg, mapCol, mapMask);
        // Match PSVisor's hudAlpha fade so the 3D minimap never pops in ahead of its header & dock
        return float4(lerp(worldCol, finalCol, saturate(hudAlpha)), 1.0);
    }

    if (uv.y >= ERASE_V0 && uv.y <= ERASE_V1) {
        return float4(worldCol, 1.0);
    }

    discard;
}
