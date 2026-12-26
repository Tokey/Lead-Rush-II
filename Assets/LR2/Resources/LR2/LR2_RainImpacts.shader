// B306 (user 12-18 16:05: "The rain droplets need to react like this with the ground. So needs more work.", with a photo of heavy
// rain on paving): the splashes where the rain meets the ground. One mesh of still quads; every quad is one splash at a time, and
// the vertex stage chooses where. Each quad lives in cycles of about 0.14 s. In each cycle a hash of (quad, cycle) puts it at a new
// spot of a square tile that moves with the camera in whole tiles, so a splash stays where it landed for its whole life. The ground
// height there comes from a small texture of rays down (LR2RainImpacts.cs fills it), and a splash shows only where rain reaches
// the ground (no roof above, not steep). How many show falls with the distance as the ground takes fewer pixels (h / r^3), so the
// screen gets about one splash per _LR2RI_A.y pixels at every distance and far splashes do not turn into glitter.
// The shapes are drawn from distances to lines and dots in the quad, with no texture: a stalk with a bead on top, a crown of thin
// spikes with beads on their tips, or a scatter of droplets on ballistic paths.
// Sources: Marshall and Palmer 1948 (drop sizes), Josserand and Thoroddsen 2016 (splash on a thin film: crown and prompt splash).
// hud65: the first crowns read as white plastic: bodies now faint water with bright beads, half the size, and rings on the film
// of water (flat quads on the ground, about 0.45 s each) make the wet ground look busy as in the photo.
// No code from RainyGlassShader (LGPL-2.1), EasyRain (no licence) or any Shadertoy was used; techniques only.
Shader "Hidden/LR2/RainImpacts"
{
    Properties { }

    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Off
            // 1 to 3 pixel shapes that live 0.1 s: kept out of the temporal smoothing (HDRP ExcludeFromTUAndAA = 1 << 1), which
            // would fade them and leave trails; only where a shape is drawn (the rest of the quad is clipped)
            Stencil { WriteMask 2 Ref 2 Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            // per tier (near, middle, far)
            float4 _LR2RI_Tier[3];    // x tile size (m), y cell size (m), z splashes per m2 the quads can show, w mean cycle (s)
            float4 _LR2RI_Range[3];   // x inner radius, y outer radius, z fade-out start, w quad half count unused
            float4 _LR2RI_Win[3];     // xy first cell of the filled window
            float4 _LR2RI_A;          // x time (s), y density factor (f^2 / pixels per splash, times rain and wetness), z size gain, w fog per m
            float4 _LR2RI_Col;        // rgb colour of a lit splash, a soft-ground brightness
            float4 _LR2RI_Ring;       // x density factor of the rings, y mean cycle (s), z size gain, w brightness
            float4 _LR2RI_RingCap;    // per tier: rings per m2 the ring quads can show
            TEXTURE2D(_LR2RI_Cache);  // 64 x 192: per tier 64 x 64 cells of (height, normal x, normal z, class 0 none 1 hard 2 soft 3 water)

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 uv0 : TEXCOORD0;    // x corner -1/1, y corner 0/1, z phase seed, w period seed
                float4 uv1 : TEXCOORD1;    // x tier, y quad number, z 1 for a ring on the ground
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 q : TEXCOORD0;                      // metres in the quad: x across, y up from the ground
                nointerpolation float4 a : TEXCOORD1;      // x kind (0 jet, 1 crown, 2 scatter, 3 ring), y height (ring: radius), z crown radius (ring: random), w life 0..1
                nointerpolation float4 b : TEXCOORD2;      // x alpha, y lean, z brightness, w unused
                nointerpolation uint seed : TEXCOORD3;
            };

            uint Pcg(uint v)
            {
                uint s = v * 747796405u + 2891336453u;
                uint w = ((s >> ((s >> 28u) + 4u)) ^ s) * 277803737u;
                return (w >> 22u) ^ w;
            }
            float U01(inout uint s) { s = Pcg(s); return (s & 0x00FFFFFFu) / 16777216.0; }

            float4 Cell(int tier, int2 c) { return LOAD_TEXTURE2D_LOD(_LR2RI_Cache, int2(c.x & 63, (c.y & 63) + 64 * tier), 0); }

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.positionCS = float4(0.0, 0.0, -2.0, 1.0);    // off: outside the clip box, no pixels
                int tier = (int)(v.uv1.x + 0.5);
                bool ring = v.uv1.z > 0.5;
                float4 T = _LR2RI_Tier[tier];
                float4 R = _LR2RI_Range[tier];
                float period = (ring ? _LR2RI_Ring.y : T.w) * (0.7 + 0.6 * v.uv0.w);
                float cyc = _LR2RI_A.x / period + v.uv0.z * 17.0;
                float k = floor(cyc);
                float life = (cyc - k) / (ring ? 0.9 : 0.72);
                if (life >= 1.0) return o;

                uint s = Pcg((uint)v.uv1.y * 9781u + (uint)k * 6271u + (uint)tier * 1013904223u + (ring ? 2654435769u : 0u));
                float u0 = U01(s), u1 = U01(s), u2 = U01(s), u3 = U01(s), u4 = U01(s), u5 = U01(s), u6 = U01(s);
                float3 cam = _WorldSpaceCameraPos;
                float2 off = float2(u0, u1) * T.x;
                float2 p = off + T.x * round((cam.xz - off) / T.x);
                float2 dxz = p - cam.xz;
                float d = length(dxz);
                if (d < R.x || d >= R.y) return o;

                int2 c = (int2)floor(p / T.y);
                int2 rel = c - (int2)_LR2RI_Win[tier].xy;
                if (any(rel < 0) || any(rel > 63)) return o;
                float4 g = Cell(tier, c);
                if (g.w < 0.5 || g.w > 2.5) return o;
                float ny = sqrt(saturate(1.0 - g.y * g.y - g.z * g.z));
                float slope = 1.0 / max(ny, 0.5);
                float2 cc = (float2(c) + 0.5) * T.y;
                float y = g.x - (g.y * (p.x - cc.x) + g.z * (p.y - cc.y)) * slope;
                // a cell beside a step: its one height would put the splash in the air or under the ground
                [unroll] for (int n = 0; n < 4; n++)
                {
                    int2 dn = n == 0 ? int2(1, 0) : n == 1 ? int2(-1, 0) : n == 2 ? int2(0, 1) : int2(0, -1);
                    int2 rn = rel + dn;
                    if (any(rn < 0) || any(rn > 63)) continue;
                    float4 gn = Cell(tier, c + dn);
                    if (gn.w < 0.5) continue;
                    float want = g.x - (g.y * dn.x + g.z * dn.y) * T.y * slope;
                    if (abs(gn.x - want) > 0.01 + 0.1 * T.y) return o;   // 2 cm near, 4 cm middle, 10 cm far
                }

                // as many as the screen wants at this distance: ground pixels per m2 go with h / r^3
                float h = max(cam.y - y, 0.6);
                float r = sqrt(d * d + h * h);
                float dens = (ring ? _LR2RI_Ring.x : _LR2RI_A.y) * h / (r * r * r);
                float cap = ring ? (tier == 0 ? _LR2RI_RingCap.x : tier == 1 ? _LR2RI_RingCap.y : _LR2RI_RingCap.z) : T.z;
                if (u2 * cap >= dens) return o;
                if (y > cam.y + 2.0) return o;     // a roof or something high over the yard; a ledge or a wall top just above the eye is rained on

                bool soft = g.w > 1.5 && g.w < 2.5;
                float px = 2.0 * r / (_ScreenSize.y * abs(UNITY_MATRIX_P[1][1]));   // HDRP's projection is flipped in y on D3D: [1][1] < 0
                float fade = smoothstep(0.6, 1.1, r) * saturate((R.y - d) / max(R.y - R.z, 1e-3)) * exp(-d * _LR2RI_A.w);

                if (ring)
                {
                    // a ring on the film of water, flat on the ground: hard flat ground has the film, soil drinks most drops
                    // rings only in standing water: the cache marks those cells 1.25 (level hard floor in a low spot)
                    if (ny < 0.97 || g.w < 1.1 || g.w > 1.4) return o;
                    float Rr = lerp(0.03, 0.065, u4) * _LR2RI_Ring.z;
                    float seen = saturate((Rr / px - 1.5) / 2.5);           // a ring under a few pixels across does not read
                    if (seen <= 0.0) return o;
                    float hs = Rr * 1.15;
                    float rx = v.uv0.x * hs, rz = (v.uv0.y * 2.0 - 1.0) * hs;
                    float ry = y - (g.y * rx + g.z * rz) * slope + 0.004;   // on the cell's plane, 4 mm up so the ground does not hide it
                    o.positionCS = TransformWorldToHClip(GetCameraRelativePositionWS(float3(p.x + rx, ry, p.y + rz)));
                    o.q = float2(rx, rz);
                    o.a = float4(3.0, Rr, u5, life);
                    o.b = float4(fade * seen, 0.0, soft ? _LR2RI_Col.a : 1.0, 0.0);
                    o.seed = s;
                    return o;
                }

                // sizes on a thin film of water (Josserand and Thoroddsen 2016): crowns of 1 to 2 cm, jets of 1 to 2.5 cm, a few taller
                float kind = u3 < 0.55 ? 0.0 : u3 < 0.85 ? 1.0 : 2.0;
                float H = (u4 < 0.85 ? lerp(0.010, 0.024, u5) : u4 < 0.97 ? lerp(0.024, 0.038, u5) : lerp(0.038, 0.06, u5)) * _LR2RI_A.z * (soft ? 0.5 : 1.0);
                float crownR = lerp(0.008, 0.02, u6) * _LR2RI_A.z;
                // the quad holds the whole shape for its whole life (beads fly past the spike tips, droplets fly out)
                float hw = kind < 0.5 ? max(0.008, 0.3 * H + 0.003) : kind < 1.5 ? crownR + H + 0.006 : H * 3.3;
                float ht = kind < 0.5 ? H * 1.55 + 0.003 : kind < 1.5 ? H * 1.35 + 0.006 : H * 3.8;
                // never thinner than a pixel and a half, never shorter than three
                hw = max(hw, 1.5 * px);
                ht = max(ht, 3.0 * px);

                float2 side = d > 1e-3 ? float2(-dxz.y, dxz.x) / d : float2(1.0, 0.0);
                float qx = v.uv0.x * hw;
                float qy = lerp(-0.01, ht, v.uv0.y);
                float3 world = float3(p.x + side.x * qx, y + qy, p.y + side.y * qx);
                o.positionCS = TransformWorldToHClip(GetCameraRelativePositionWS(world));
                o.q = float2(qx, qy);
                o.a = float4(kind, H, crownR, life);
                o.b = float4(fade, (u5 - 0.5) * 0.35, soft ? _LR2RI_Col.a : 1.0, 0.0);
                o.seed = s;
                return o;
            }

            float Seg(float2 q, float2 a, float2 b)
            {
                float2 pa = q - a, ba = b - a;
                float t = saturate(dot(pa, ba) / max(dot(ba, ba), 1e-10));
                return length(pa - ba * t);
            }

            // share of the pixel a line or dot of this radius covers; a line thinner than the pixel is drawn one pixel wide and fainter
            float Cover(float dist, float rad, float px)
            {
                float drawn = max(rad, 0.6 * px);
                return saturate((drawn - dist) / px + 0.5) * sqrt(rad / drawn);
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float2 q = i.q;
                float kind = i.a.x, H = i.a.y, R = i.a.z, life = i.a.w;
                if (kind > 2.5)
                {
                    // a ring: the crest runs out fast and slows (radius with the square root of time), widens and flattens; a
                    // second, weaker crest follows inside it
                    float dist = length(q);
                    float pxd = max(fwidth(dist), 1e-5);
                    float rad = H * sqrt(life);
                    float wPhys = 0.0015 + 0.004 * life;
                    float w = max(wPhys, 0.7 * pxd);
                    float e1 = (dist - rad) / w, e2 = (dist - rad * 0.55) / (w * 0.8);
                    float crest = exp(-e1 * e1) + 0.45 * exp(-e2 * e2) * smoothstep(0.1, 0.3, life);
                    float amp = pow(saturate(1.0 - life), 1.5) * (0.75 + 0.5 * R) * sqrt(wPhys / w);
                    float ringA = crest * amp * _LR2RI_Ring.w * i.b.x * smoothstep(0.0, 0.06, life);
                    clip(ringA - 0.003);
                    return float4(_LR2RI_Col.rgb * i.b.z, saturate(ringA));
                }
                float px = max(sqrt(fwidth(q.x) * fwidth(q.y)), 1e-5);   // seen from above the quad's up axis is squeezed: the mean of both
                uint s = i.seed;
                float rise = 1.0 - (1.0 - saturate(life / 0.35)) * (1.0 - saturate(life / 0.35));
                float cov = 0.0;      // the thin water: sheets, columns, spikes (faint, the light goes through them)
                float glint = 0.0;    // the beads and droplets: small lenses that catch the light (bright)
                float K = _LR2RI_A.z;                            // size gain
                if (kind < 0.5)
                {
                    // a jet: a tapered column rises, a bead leaves its top and the column sinks back; where it struck, a short
                    // bright flat splash
                    float lean = i.b.y;
                    float top = H * rise * (1.0 - 0.45 * smoothstep(0.5, 1.0, life));
                    float2 tip = float2(lean * top, top);
                    float taper = 1.0 - 0.45 * saturate(q.y / max(H, 1e-3));
                    cov = Cover(Seg(q, float2(0.0, 0.0), tip), 0.0012 * taper * K, px);
                    float beadY = H * rise + H * 0.4 * smoothstep(0.35, 0.85, life);
                    float2 bead = float2(lean * beadY, beadY);
                    glint = Cover(length(q - bead), 0.0019 * K, px) * smoothstep(0.15, 0.3, life);
                    cov = max(cov, Cover(length((q - float2(0.0, 0.002)) * float2(0.55, 1.6)), 0.003 * K, px) * 0.8 * (1.0 - smoothstep(0.1, 0.45, life)));
                }
                else if (kind < 1.5)
                {
                    // a crown: a thin cup of water opens up from the impact and thins out, spikes leave its rim, each with a bead
                    float cupH = H * 0.5 * rise;
                    float t = saturate(q.y / max(cupH, 1e-4));
                    float halfW = lerp(R * 0.4, R, t * t);
                    float inX = saturate((halfW - abs(q.x)) / px + 0.5);
                    float inY = saturate(q.y / px + 0.5) * saturate((cupH - q.y) / px + 0.5);
                    // the sheet is seen edge-on at its sides: brighter there, faint in the middle
                    float side = 1.0 - saturate((halfW - abs(q.x)) / max(halfW * 0.4, px));
                    cov = inX * inY * lerp(0.07, 0.5, side * side) * (1.0 - smoothstep(0.35, 0.8, life));
                    int n = 4 + (int)(s % 4u);
                    for (int j = 0; j < 7; j++)
                    {
                        if (j >= n) break;
                        uint u = s + (uint)j * 7919u;
                        float a0 = U01(u), a1 = U01(u), a2 = U01(u);
                        float sideSign = (j & 1) == 0 ? 1.0 : -1.0;
                        float spread = lerp(0.2, 1.0, a1);   // spikes in front of or behind the cup stand near its middle
                        float ang = radians(lerp(8.0, 45.0, a0)) * sideSign * spread;
                        float2 base = float2(sideSign * R * spread, cupH);
                        float len = H * lerp(0.35, 0.75, a2) * rise * (1.0 - 0.4 * smoothstep(0.55, 1.0, life));
                        float2 dir = float2(sin(ang), cos(ang));
                        float2 tip = base + dir * len;
                        cov = max(cov, Cover(Seg(q, base, tip), 0.0008 * K, px) * 0.8);
                        float2 bead = tip + dir * (0.006 * K * smoothstep(0.3, 0.8, life)) - float2(0.0, 0.02 * life * life);
                        glint = max(glint, Cover(length(q - bead), 0.0015 * K, px) * smoothstep(0.2, 0.35, life));
                    }
                }
                else
                {
                    // a scatter: droplets thrown out on ballistic paths
                    int n = 4 + (int)(s % 5u);
                    float t = life * 0.16;                       // seconds of flight
                    float scale = H / 0.04;
                    for (int j = 0; j < 8; j++)
                    {
                        if (j >= n) break;
                        uint u = s + (uint)j * 104729u;
                        float vx = lerp(-0.8, 0.8, U01(u)), vy = lerp(0.6, 1.7, U01(u)), rad = lerp(0.0010, 0.0018, U01(u)) * K;
                        float2 at = float2(vx * t, vy * t - 4.9 * t * t) * scale;
                        if (at.y < 0.0) continue;
                        glint = max(glint, Cover(length(q - at), rad, px));
                    }
                }
                float alpha = max(0.55 * cov, glint) * i.b.x * smoothstep(0.0, 0.1, life) * (1.0 - smoothstep(0.6, 1.0, life));
                clip(alpha - 0.004);
                return float4(_LR2RI_Col.rgb * i.b.z, saturate(alpha));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
