// Lead Rush II native presenter, step 2 (once per shown picture): the newest rendered picture, turned to the newest mouse movement
// and carried on along its motion, with the own gun and the HUD kept in place.
cbuffer C : register(b0)
{
    float4 Back0, Back1, Back2;      // rows of the matrix: scene uv shown now -> scene uv of the rendered picture (rotation only)
    float2 OutSize; float2 InvOut;
    float S;                         // how far the motion is carried on, in rendered frames
    float SGun;                      // the same for the own gun
    uint Flags;                      // 1 HDR10 output, 2 colour the filled places (check), 4 lens distortion, 8 the view has turned
    float PaperWhite;                // nits of a white HUD pixel (HDR only)
    float4 Lens;                     // theta, sigma, 1 / scale, sign of HDRP's lens distortion
    float2 AuxSize; float2 Pad;
};
Texture2D<float4> Color : register(t0);   // rgb as encoded for the display, a = 1 own gun, 2/3 mark of its sight or its laser, 0 world
Texture2D<float4> Hud : register(t1);     // premultiplied, read as linear light
Texture2D<float4> Aux : register(t2);     // xy motion per rendered frame without the camera's rotation, z 1 / depth, w own gun
Texture2D<float4> TileFast : register(t3);
Texture2D<float4> TileNear : register(t4);
Texture2D<float4> TileGun : register(t5);
SamplerState LinClamp : register(s0);
SamplerState PointClamp : register(s1);
RWTexture2D<float4> Out : register(u0);

float3 ToLinear(float3 c) { return c <= 0.04045 ? c / 12.92 : pow(abs((c + 0.055) / 1.055), 2.4); }
float3 ToSrgb(float3 c) { c = saturate(c); return c <= 0.0031308 ? c * 12.92 : 1.055 * pow(c, 1.0 / 2.4) - 0.055; }
static const float M1 = 2610.0 / 16384.0, M2 = 2523.0 / 4096.0 * 128.0, C1 = 3424.0 / 4096.0, C2 = 2413.0 / 4096.0 * 32.0, C3 = 2392.0 / 4096.0 * 32.0;
float3 PqToNits(float3 e) { float3 p = pow(saturate(e), 1.0 / M2); return 10000.0 * pow(max(p - C1, 0) / (C2 - C3 * p), 1.0 / M1); }
float3 NitsToPq(float3 n) { float3 y = pow(saturate(n / 10000.0), M1); return pow((C1 + C2 * y) / (1.0 + C3 * y), M2); }
static const float3x3 To2020 = { 0.627404, 0.329282, 0.0433136, 0.069097, 0.91954, 0.0113612, 0.0163916, 0.0880132, 0.895595 };

// The lens distortion of the post processing: the screen pixel uv shows the scene at ToScene(uv).
float2 ToScene(float2 uv)
{
    if (!(Flags & 4)) return uv;
    uv = (uv - 0.5) * Lens.z;
    float r = length(uv);
    if (r < 1e-5) return uv + 0.5;
    float k = Lens.w > 0 ? tan(r * Lens.x) / (r * Lens.y) : Lens.x * atan(r * Lens.y) / r;
    return uv * k + 0.5;
}
float2 ToScreen(float2 uv)
{
    if (!(Flags & 4)) return uv;
    uv -= 0.5;
    float r = length(uv);
    if (r < 1e-5) return uv + 0.5;
    float k = Lens.w > 0 ? atan(r * Lens.y) / (Lens.x * r) : tan(r / Lens.x) / (Lens.y * r);
    return uv * k / Lens.z + 0.5;
}
float2 RotateBack(float2 uv)
{
    float3 v = float3(uv, 1);
    float z = dot(Back2.xyz, v);
    return float2(dot(Back0.xyz, v), dot(Back1.xyz, v)) / max(z, 1e-4);
}
// Where this place of the display was in the rendered picture, for a world that stands still. At the side the view turns to, nothing was
// rendered. The turn runs out there over a band four times as wide, so the picture is stretched a little and shows no edge.
float2 Turned(float2 p, float2 scene)
{
    if (!(Flags & 8)) return scene;
    float2 r = ToScreen(RotateBack(scene)) - p;
    float2 edge = float2(r.x > 0 ? 1 : 0, r.y > 0 ? 1 : 0);
    float2 beyond = abs(float2(ToScreen(RotateBack(ToScene(float2(edge.x, p.y)))).x, ToScreen(RotateBack(ToScene(float2(p.x, edge.y)))).y) - edge);
    float2 u = saturate(1 - abs(edge - p) / clamp(4 * beyond, 1e-4, 0.6));
    return ToScene(p + r * (1 - u * u));
}
float4 AuxAt(float2 uv) { return Aux.SampleLevel(PointClamp, uv, 0); }
// How far a motion is carried on. More than 15 % of the picture's height cannot be guessed well, so it stops there.
float2 Carry(float2 motion)
{
    float2 d = S * motion;
    float l = length(d * float2(OutSize.x * InvOut.y, 1));
    return l > 0.15 ? d * (0.15 / l) : d;
}
float2 Mirror(float2 uv) { uv = abs(uv); return 1 - abs(1 - uv); }

// Is anything of the gun, its mark or its laser among the 4 x 4 pixels around this place? They are what Sharp reads.
bool Own(float2 screen)
{
    float4 m = max(max(Color.GatherAlpha(LinClamp, screen, int2(-1, -1)), Color.GatherAlpha(LinClamp, screen, int2(1, -1))),
                   max(Color.GatherAlpha(LinClamp, screen, int2(-1, 1)), Color.GatherAlpha(LinClamp, screen, int2(1, 1))));
    return max(max(m.x, m.y), max(m.z, m.w)) > 0.5;
}

// Catmull-Rom in five bilinear samples: a moved picture stays sharp, an unmoved one is exact
float3 Sharp(float2 uv)
{
    float2 pos = uv * OutSize, centre = floor(pos - 0.5) + 0.5, f = pos - centre;
    if (all(abs(f - 0.0) < 0.002)) return Color.SampleLevel(PointClamp, centre * InvOut, 0).rgb;
    float2 w0 = f * (-0.5 + f * (1.0 - 0.5 * f)), w1 = 1.0 + f * f * (-2.5 + 1.5 * f);
    float2 w2 = f * (0.5 + f * (2.0 - 1.5 * f)), w3 = f * f * (-0.5 + 0.5 * f), w12 = w1 + w2;
    float2 t0 = (centre - 1.0) * InvOut, t3 = (centre + 2.0) * InvOut, t12 = (centre + w2 / w12) * InvOut;
    float4 s = 0;
    s += float4(Color.SampleLevel(LinClamp, float2(t12.x, t0.y), 0).rgb, 1) * (w12.x * w0.y);
    s += float4(Color.SampleLevel(LinClamp, float2(t0.x, t12.y), 0).rgb, 1) * (w0.x * w12.y);
    float3 mid = Color.SampleLevel(LinClamp, float2(t12.x, t12.y), 0).rgb;
    s += float4(mid, 1) * (w12.x * w12.y);
    s += float4(Color.SampleLevel(LinClamp, float2(t3.x, t12.y), 0).rgb, 1) * (w3.x * w12.y);
    s += float4(Color.SampleLevel(LinClamp, float2(t12.x, t3.y), 0).rgb, 1) * (w12.x * w3.y);
    return saturate(s.rgb / max(s.a, 1e-3));
}

[numthreads(8, 8, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
    if (any(id.xy >= (uint2)OutSize)) return;
    uint2 px = uint2(id.x, (uint)OutSize.y - 1 - id.y);   // Unity keeps its pictures with the bottom line first; uv here are Unity's
    float2 p = (px + 0.5) * InvOut, scene = ToScene(p);

    // the own gun and arms: they turn with the camera, so only their own motion counts. The mark of the sight and the laser turn
    // with it too, and they are thin, so they stay exactly where they were drawn.
    float gun = 0; float3 gunColor = 0;
    float4 tileGun = TileGun.SampleLevel(PointClamp, scene, 0), here = Color.Load(int3(px, 0));
    if (here.a > 0.5 && here.a < 0.85) { gun = 1; gunColor = here.rgb; }
    else if (tileGun.z > 0)
    {
        float4 a = AuxAt(scene);
        float2 g = scene - SGun * (a.w > 0.5 ? a.xy : tileGun.xy);
        a = AuxAt(g);
        if (a.w > 0.5) g = scene - SGun * a.xy;
        float2 gs = ToScreen(g);
        float mask = Color.SampleLevel(LinClamp, gs, 0).a, kind = Color.SampleLevel(PointClamp, gs, 0).a;
        gun = kind > 0.5 && kind < 0.85 ? 0 : smoothstep(0.2, 0.7, mask);
        if (gun > 0) gunColor = Sharp(gs);
    }

    float3 color = gunColor;
    float filled = 0;
    if (gun < 1)
    {
        float2 t = Turned(p, scene);
        float2 tIn = saturate(t);
        float2 q = t; float bestZ = -1;
        if (S != 0)
        {
            float2 motion[3] = { AuxAt(tIn).xy, TileFast.SampleLevel(PointClamp, tIn, 0).xy, TileNear.SampleLevel(PointClamp, tIn, 0).xy };
            if (AuxAt(tIn).w > 0.5) motion[0] = motion[2];
            for (int k = 0; k < 3; k++)
            {
                float2 c = t - Carry(motion[k]);
                float4 a = AuxAt(saturate(c));
                if (a.w > 0.5) continue;
                c = t - Carry(a.xy);
                a = AuxAt(saturate(c));
                if (a.w > 0.5) continue;
                float2 miss = (c + Carry(a.xy) - t) * OutSize;
                if (dot(miss, miss) < 2.25 && a.z > bestZ) { bestZ = a.z; q = c; }
            }
            if (bestZ < 0)
            {
                // uncovered behind something that moved on: take the surface beside it, against the direction it went
                float2 m = Carry(motion[1]);
                float nearZ = TileFast.SampleLevel(PointClamp, tIn, 0).z;
                q = t;
                for (int k = 1; k <= 6; k++)
                {
                    float2 c = t - m * (0.35 * k);
                    float4 a = AuxAt(saturate(c));
                    if (a.w < 0.5 && a.z < nearZ * 0.93) { q = c; filled = 1; break; }
                }
            }
        }
        // the world behind the own gun was never drawn: continue what is beside the gun, mirrored at its edge
        float2 v = q - scene;
        float len = length(v * OutSize);
        if (AuxAt(saturate(q)).w > 0.5 || (len > 0.75 ? Own(ToScreen(saturate(q))) : Color.SampleLevel(PointClamp, ToScreen(saturate(q)), 0).a > 0.5))
        {
            if (len < 1.0) v = tileGun.xy * max(SGun, 0.25);
            len = max(length(v * OutSize), 1e-3);
            if (len < 4.0) v *= 4.0 / len;
            float2 edge = scene; bool found = false;
            float gunEnd = 0, free = 0;
            for (int k = 1; k <= 16 && !found; k++)
            {
                free = k / 8.0;
                float2 c = saturate(q - v * free);
                if (AuxAt(c).w < 0.5 && !Own(ToScreen(c))) found = true; else gunEnd = free;
            }
            if (found)
                for (int n = 0; n < 3; n++)       // the exact edge, or neighbouring pixels would disagree and leave a comb
                {
                    float middle = 0.5 * (gunEnd + free);
                    float2 c = saturate(q - v * middle);
                    if (AuxAt(c).w < 0.5 && !Own(ToScreen(c))) free = middle; else gunEnd = middle;
                }
            edge = q - v * free;
            if (found)
            {
                float2 m = 2 * edge - q;
                bool clean = !Own(ToScreen(saturate(m)));
                q = clean ? m : edge;
                filled = 1;
            }
        }
        float2 qs = Mirror(ToScreen(q));
        float3 world = Sharp(qs);
        if ((Flags & 2) && filled > 0) world = lerp(world, float3(1, 0, 1), 0.6);
        if ((Flags & 2) && any(abs(q - 0.5) > 0.5)) world = lerp(world, float3(0, 1, 1), 0.6);
        color = lerp(world, gunColor, gun);
    }

    float4 hud = Hud.Load(int3(px, 0));
    if (hud.a > 0 || any(hud.rgb > 0))
    {
        if (Flags & 1)
        {
            float3 ui = mul(To2020, hud.rgb) * PaperWhite;      // hud.rgb already holds its alpha
            color = NitsToPq(ui + PqToNits(color) * (1 - hud.a));
        }
        else color = ToSrgb(hud.rgb + ToLinear(color) * (1 - hud.a));
    }
    Out[id.xy] = float4(color, 1);
}
