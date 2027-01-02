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
    float4 npcPrompt;   // xy = live screen anchor UV (0..1), z = active (0 or 1), w = cockpit mode
    float4 cursorState; // xy = live screen cursor UV (0..1), z = 0 off / 1 normal / 2 pressed, w = aspect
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
    float npcT = saturate(parallaxUv.x);
    bool phoneOpen = (parallaxUv.y > 0.5);

    float srcV = visorInverseV(input.uv);
    // Subtle edge-directional enter/exit slide: top elements glide down, bottom elements glide up
    float dir = (input.uv.y < 0.5) ? 1.0 : -1.0;
    srcV += dir * slideUv;

    float4 outCol = float4(0.0, 0.0, 0.0, 0.0);
    bool inPromptStage = (!phoneOpen && npcPrompt.z > 0.5 && input.uv.x >= 0.72 && input.uv.x <= 0.995 && srcV >= 0.915 && srcV <= 0.995);
    bool inMenuStage = (npcT > 0.001 && input.uv.x >= 0.36 && input.uv.x <= 0.64 && srcV >= 0.14 && srcV <= 0.82);
    if (!inPromptStage && !inMenuStage && srcV >= 0.0 && srcV <= 1.0) {
        outCol = uiTex.Sample(uiSampler, float2(input.uv.x, srcV)) * hudAlpha;
    }

    // 100% GPU-tracked Persona-style 3D Visor NPC Command Menu (auto left/right of NPC, native FPS)
    if (npcT > 0.001) {
        bool placeLeft = (npcPrompt.x > 0.58);
        float sideSign = placeLeft ? -1.0 : 1.0;
        float2 targetCenter = float2(
            clamp(npcPrompt.x + sideSign * 0.125, 0.15, 0.85),
            clamp(npcPrompt.y, 0.28, 0.72)
        );
        float2 dm = input.uv - targetCenter;
        if (abs(dm.x) < 0.145 && abs(dm.y) < 0.35) {
            const float cosM = 0.96592583; // cos(15 deg)
            float sinM = placeLeft ? 0.25881905 : -0.25881905; // +15 deg on left, -15 deg on right
            const float camM = 0.90;
            float denomM = max(0.12, camM * cosM - dm.x * sinM);
            float2 srcOff = float2((dm.x * camM) / denomM, (dm.y * camM * cosM) / denomM);

            float invScale = 1.0 / lerp(0.92, 1.0, npcT);
            srcOff *= invScale;
            srcOff.x -= sideSign * (1.0 - npcT) * 0.018;

            float2 mUv = float2(0.50, 0.48) + srcOff;
            if (mUv.x >= 0.365 && mUv.x <= 0.635 && mUv.y >= 0.145 && mUv.y <= 0.815) {
                float4 mCol = uiTex.Sample(uiSampler, mUv) * (hudAlpha * npcT);
                outCol = mCol + outCol * (1.0 - mCol.a);
            }
        }
    }

    // 100% GPU-tracked 3D Visor World Prompt (0 ms Ultralight CPU redraw, native game FPS)
    if (npcPrompt.z > 0.5 && !phoneOpen) {
        float2 targetCenter = float2(
            clamp(npcPrompt.x + 0.072, 0.11, 0.88),
            clamp(npcPrompt.y - 0.004, 0.07, 0.90)
        );
        float2 d = input.uv - targetCenter;
        if (abs(d.x) < 0.135 && abs(d.y) < 0.048) {
            // Match EvoV 3D Visor Right-Wing projection (-15 deg, CAM_D = 0.90) for clean, subtle depth
            const float cosP = 0.96592583; // cos(-15 deg)
            const float sinP = -0.25881905; // sin(-15 deg)
            const float camP = 0.90;
            float denomP = max(0.12, camP * cosP - d.x * sinP);
            float2 srcOff = float2((d.x * camP) / denomP, (d.y * camP * cosP) / denomP);
            float2 pUv = float2(0.855, 0.955) + srcOff;
            if (pUv.x >= 0.722 && pUv.x <= 0.988 && pUv.y >= 0.918 && pUv.y <= 0.992) {
                float4 pCol = uiTex.Sample(uiSampler, pUv) * hudAlpha;
                outCol = pCol + outCol * (1.0 - pCol.a);
            }
        }
    }

    return outCol;
}

// Exact signed distance to a 2D triangle (winding-invariant)
float sdTriangle(float2 p, float2 p0, float2 p1, float2 p2) {
    float2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2;
    float2 v0 = p - p0,  v1 = p - p1,  v2 = p - p2;
    float2 pq0 = v0 - e0 * clamp(dot(v0, e0) / dot(e0, e0), 0.0, 1.0);
    float2 pq1 = v1 - e1 * clamp(dot(v1, e1) / dot(e1, e1), 0.0, 1.0);
    float2 pq2 = v2 - e2 * clamp(dot(v2, e2) / dot(e2, e2), 0.0, 1.0);
    float s = sign(e0.x * e2.y - e0.y * e2.x);
    float2 d = min(
        min(
            float2(dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x)),
            float2(dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x))
        ),
        float2(dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x))
    );
    return -sqrt(d.x) * sign(d.y);
}

// 100% GPU-rendered EvoV arrow cursor (native game FPS, 0 ms Ultralight CPU repaint)
float4 compositeGpuCursor(float4 baseCol, float2 uv) {
    if (cursorState.z < 0.5) {
        return baseCol;
    }
    float aspect = max(0.5, cursorState.w);
    float2 p = float2((uv.x - cursorState.x) * (1080.0 * aspect), (uv.y - cursorState.y) * 1080.0);
    if (p.x < -4.0 || p.x > 24.0 || p.y < -4.0 || p.y > 24.0) {
        return baseCol;
    }
    if (cursorState.z > 1.5) {
        p /= 0.90;
    }

    float2 a = float2(0.0, 0.0);
    float2 b = float2(17.2, 7.4);
    float2 c = float2(10.1, 9.7);
    float2 d = float2(7.6, 17.0);
    float sdBody = min(sdTriangle(p, a, b, c), sdTriangle(p, a, c, d));

    float2 ps = p - float2(0.9, 1.5);
    float sdShadow = min(sdTriangle(ps, a, b, c), sdTriangle(ps, a, c, d));
    float shadowA = (1.0 - smoothstep(-0.5, 3.0, sdShadow)) * 0.42;

    float2 pa = float2(9.4, 9.4);
    float2 pb = float2(14.0, 7.9);
    float2 pc = float2(10.3, 10.3);
    float2 pd = float2(8.0, 13.8);
    float sdAccent = min(sdTriangle(p, pa, pb, pc), sdTriangle(p, pa, pc, pd));

    float outerMask = 1.0 - smoothstep(0.65, 1.55, sdBody);
    float fillMask = 1.0 - smoothstep(-0.55, 0.35, sdBody);
    float accentMask = (1.0 - smoothstep(-0.55, 0.35, sdAccent)) * fillMask;

    float3 strokeCol = float3(0.039, 0.051, 0.071);
    float3 fillCol   = float3(0.957, 0.969, 0.984);
    float3 pinkCol   = float3(1.000, 0.122, 0.427);

    float3 arrowRgb = lerp(strokeCol, lerp(fillCol, pinkCol, accentMask), fillMask);
    float4 arrowPremul = float4(arrowRgb * outerMask, outerMask);
    float4 shadowPremul = float4(0.0, 0.0, 0.0, shadowA);

    float4 withShadow = shadowPremul + baseCol * (1.0 - shadowPremul.a);
    return arrowPremul + withShadow * (1.0 - arrowPremul.a);
}

float4 PSFlat(PSInput input) : SV_TARGET {
    float4 baseCol = uiTex.Sample(uiSampler, input.uv) * hudAlpha;
    return compositeGpuCursor(baseCol, input.uv);
}

// GPU 3D Cockpit Perspective for Inventory, F7 Menu, Single-Curve Modal Visor, and Studio (matches lib.rs inverse cursor math)
float2 cockpitInverseUv(float2 uv) {
    bool isSingleVisor = (npcPrompt.w > 0.15 && npcPrompt.w < 0.35);
    if (isSingleVisor) {
        float s = uv.x * 2.0 - 1.0;
        float zDepth = 1.0 - 0.25 * (s * s);
        return float2(0.5 + (uv.x - 0.5) * zDepth, 0.5 + (uv.y - 0.5) * zDepth);
    }
    bool isStudio = (npcPrompt.w > 0.75);
    bool isSym = (!isStudio && npcPrompt.w > 0.40 && npcPrompt.w < 0.65);
    float SPLIT_U = isStudio ? 0.34 : (isSym ? 0.50 : 0.5810);
    const float CAM_D = 0.90;
    float dx = uv.x - SPLIT_U;
    float cosT = isStudio
        ? ((dx < 0.0) ? 0.98768834 : 1.0)
        : (isSym ? 0.98768834 : ((dx < 0.0) ? 0.98768834 : 0.97437006));
    float sinT = isStudio
        ? ((dx < 0.0) ? 0.15643447 : 0.0)
        : (isSym
            ? ((dx < 0.0) ? 0.15643447 : -0.15643447)
            : ((dx < 0.0) ? 0.15643447 : -0.22495105));
    float denom = max(0.05, CAM_D * cosT - dx * sinT);
    float srcU = SPLIT_U + (dx * CAM_D) / denom;
    float srcV = 0.5 + (uv.y - 0.5) * (CAM_D * cosT) / denom;
    return float2(srcU, srcV);
}

float4 PSInventoryCockpit(PSInput input) : SV_TARGET {
    float t = saturate(hudAlpha);
    float2 srcUv = cockpitInverseUv(input.uv);

    bool isStudio = (npcPrompt.w > 0.75);
    // Flat full-screen dark backdrop for Inventory/Menu; 0% backdrop for Studio so the 3D ped stays true-color
    float bgAlpha = isStudio ? 0.0 : 0.44;
    float4 bg = float4(0.0235 * bgAlpha, 0.0314 * bgAlpha, 0.0471 * bgAlpha, bgAlpha);

    // Settled state: bit-exact 1:1 UV match so cursor hit-testing and borders stay crisp
    if (t >= 0.999) {
        float4 uiSettled = (srcUv.x >= 0.0 && srcUv.x <= 1.0 && srcUv.y >= 0.0 && srcUv.y <= 1.0)
            ? uiTex.Sample(uiSampler, srcUv)
            : float4(0.0, 0.0, 0.0, 0.0);
        return compositeGpuCursor((uiSettled + bg * (1.0 - uiSettled.a)) * t, input.uv);
    }

    // Smooth continuous GPU scale-in + upward glide per wing + diagonal reveal sweep (0 ms CPU, zero card slicing)
    float lin = 1.0 - pow(max(0.0, 1.0 - t), 0.3333333);
    float invEase = 1.0 - lin;
    float ease = 1.0 - invEase * invEase * invEase;

    bool isSingleAnim = (npcPrompt.w > 0.15 && npcPrompt.w < 0.35);
    bool isSymAnim = (!isStudio && npcPrompt.w > 0.40 && npcPrompt.w < 0.65);
    float2 wingCenter = isSingleAnim
        ? float2(0.50, 0.50)
        : (isStudio
            ? float2(0.16, 0.50)
            : (isSymAnim
                ? ((srcUv.x < 0.50) ? float2(0.32, 0.50) : float2(0.68, 0.50))
                : ((srcUv.x < 0.5810) ? float2(0.36, 0.50) : float2(0.70, 0.50))));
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
    return compositeGpuCursor(outCol * saturate(lin * 2.0), input.uv);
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
