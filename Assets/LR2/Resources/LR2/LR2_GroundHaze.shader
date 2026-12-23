// Ground fog (B353, rebuilt 12-22; user: "try to make it look like real fog, bf6 comes close, try to be better and make them displaced
// like IRL, when walking or shooting through", "faint", "only on bottom", "especially visible under light"). Driven by LR2GroundHaze.
//
// The fog is a thin layer over a map of the floor. A small 2D air simulation (one map for the whole level) carries it:
//   Air, Source, Press, Free   speed of the air; what moves it, pressure, and walls and crates that it has to flow round
//   Carry                      how much fog lies in a cell (r: 0 = as always, -1 = torn away, above 0 = piled up) and how whirled up it is (g)
//   Shift                      how far the air has carried the wisps, twice, each started anew in turn (or the pattern would tear)
//   Smoke                      dust, steam and the smoke of destruction, with colour; the same air carries it
//   Lamps                      the light of lamps and flashes over the floor, with the shadows of walls and crates, and where it comes from
// The picture: Depth (half size), March (a dozen steps through the layer; soft wisps cut out of it, more at the top, so there is no
// flat top and no edge; the sun comes through HDRP's own shadow maps, so there are shafts and shadows in it), Compose (back to full size
// along the edges of things). Pass 0 is the same walk for the camera of a scope, which runs no custom passes.
// Radiance is in the same units as LR2_ParticleLit.shader (albedo * irradiance / pi * exposure).
Shader "Hidden/LR2/GroundHaze"
{
    Properties { }


    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-250" "IgnoreProjector" = "True" }


        // 0: for the camera of a scope: a box round the map, full size (its place in the queue is HDRP's "before refraction", so window glass shows the fog behind it)
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off ZTest Always Cull Front

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #define FOG_PICTURE
            #include "Assets/LR2/Shaders/LR2_GroundHaze.hlsl"
            #pragma vertex Vert
            #pragma fragment Frag

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionRWS : TEXCOORD0; };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                // the box reaches from corner to corner of the map (the mesh is 1 m, its middle at 0)
                float side = 1.0 / _LR2FogMap.z;
                float low = _LR2FogSlab.x - 0.05, high = _LR2FogSlab.y + _LR2FogSlab.w;
                float3 p = float3(_LR2FogMap.x + (i.positionOS.x + 0.5) * side, lerp(low, high, i.positionOS.y + 0.5), _LR2FogMap.y + (i.positionOS.z + 0.5) * side);
                o.positionRWS = GetCameraRelativePositionWS(p);
                o.positionCS = TransformWorldToHClip(o.positionRWS);
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float3 rd = normalize(i.positionRWS - GetCurrentViewPosition());
                float deep = LinearEyeDepth(LoadCameraDepth(uint2(i.positionCS.xy)), _ZBufferParams);
                // without temporal smoothing HDRP does not count the frames for a camera
                float frame = _TaaFrameInfo.z > 0.5 ? _TaaFrameInfo.z : (float)(_FrameCount & 1023);
                float4 c = March(rd, deep / max(dot(rd, GetViewForwardDir()), 1e-3), i.positionCS.xy, frame, 14);
                if (c.a <= 0.0) discard;
                return c;
            }
            ENDHLSL
        }

        // 1: how far away things are, half size: in turn the nearest and the farthest of four, so both sides of an edge are there
        Pass
        {
            Name "Depth"
            Tags { "LightMode" = "LR2FogDepth" }
            ZTest Always ZWrite Off Cull Off Blend Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #define FOG_PICTURE
            #include "Assets/LR2/Shaders/LR2_GroundHaze.hlsl"
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Vert(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id, UNITY_RAW_FAR_CLIP_VALUE); }

            float Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                uint2 c = uint2(positionCS.xy), p = c * 2, last = uint2(_ScreenSize.xy) - 1;
                float d0 = LoadCameraDepth(min(p, last)), d1 = LoadCameraDepth(min(p + uint2(1, 0), last));
                float d2 = LoadCameraDepth(min(p + uint2(0, 1), last)), d3 = LoadCameraDepth(min(p + uint2(1, 1), last));
                float raw = ((c.x ^ c.y) & 1) ? max(max(d0, d1), max(d2, d3)) : min(min(d0, d1), min(d2, d3));
                return LinearEyeDepth(raw, _ZBufferParams);
            }
            ENDHLSL
        }

        // 2: the walk through the layer, half size
        Pass
        {
            Name "March"
            Tags { "LightMode" = "LR2FogMarch" }
            ZTest Always ZWrite Off Cull Off Blend Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #define FOG_PICTURE
            #include "Assets/LR2/Shaders/LR2_GroundHaze.hlsl"
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D(_LR2FogHalfDepth);

            float4 Vert(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id, UNITY_RAW_FAR_CLIP_VALUE); }

            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float deep = LOAD_TEXTURE2D(_LR2FogHalfDepth, uint2(positionCS.xy)).r;
                // any point on the line of sight: positions are relative to the camera, so it is the direction as well
                float2 ndc = positionCS.xy * 2.0 * _ScreenSize.zw;
                float3 rd = normalize(ComputeWorldSpacePosition(ndc, 0.01, UNITY_MATRIX_I_VP) - GetCurrentViewPosition());
                return March(rd, deep / max(dot(rd, GetViewForwardDir()), 1e-3), positionCS.xy, _TaaFrameInfo.z, (int)_LR2FogLook.w);
            }
            ENDHLSL
        }

        // 3: over the picture; of the four small pixels round a large one those count that lie as far away as it does
        Pass
        {
            Name "Compose"
            Tags { "LightMode" = "LR2FogCompose" }
            ZTest Always ZWrite Off Cull Off
            Blend One OneMinusSrcAlpha, Zero One

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #define FOG_PICTURE
            #include "Assets/LR2/Shaders/LR2_GroundHaze.hlsl"
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D(_LR2FogHalfDepth);
            TEXTURE2D(_LR2FogHalf);
            float4 _LR2FogHalfSize;        // width, height of the small picture

            float4 Vert(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id, UNITY_RAW_FAR_CLIP_VALUE); }

            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float deep = LinearEyeDepth(LoadCameraDepth(uint2(positionCS.xy)), _ZBufferParams);
                float2 at = positionCS.xy * 0.5 - 0.5, base = floor(at), f = at - base;
                int2 last = int2(_LR2FogHalfSize.xy) - 1;
                float4 sum = 0.0;
                float weight = 0.0;
                // a camera without temporal smoothing (side by side view) has the same step pattern in every frame: there sixteen small
                // pixels are taken, over which the pattern evens out. HDRP counts no frames for such a camera.
                bool still = _TaaFrameInfo.z < 0.5;
                int from = still ? -1 : 0, count = still ? 16 : 4, across = still ? 4 : 2;
                [loop] for (int k = 0; k < count; k++)
                {
                    int2 o = int2((uint)k % (uint)across, (uint)k / (uint)across) + from;
                    int2 c = clamp(int2(base) + o, int2(0, 0), last);
                    float2 near = saturate(1.0 - abs(float2(o) - f) / (still ? 2.0 : 1.0));
                    float away = abs(LOAD_TEXTURE2D(_LR2FogHalfDepth, c).r - deep) / deep;
                    float w = (near.x * near.y + 0.002) / (0.015 + away);
                    sum += LOAD_TEXTURE2D(_LR2FogHalf, c) * w;
                    weight += w;
                }
                return sum / weight;
            }
            ENDHLSL
        }

        // 4: the air keeps moving, slows down, curls up, and soldiers, rounds and blasts push it
        Pass
        {
            Name "Air"
            Tags { "LightMode" = "LR2FogAir" }
            ZTest Always ZWrite Off Cull Off Blend Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #define FOG_AIR
            #include "Assets/LR2/Shaders/LR2_GroundHaze.hlsl"
            #pragma vertex Full
            #pragma fragment Frag

            Texture2D<float4> _LR2FogAirOld;       // xy = speed against the wind (m/s), z = how fast the air swells here (1/s), w = how fast it turns (1/s)

            // is there a wall between a blast and here
            bool Behind(float2 cell, float2 source)
            {
                float2 way = source - cell;
                float len = max(abs(way.x), abs(way.y));
                int n = min((int)len, 40);
                for (int i = 1; i < n; i++)
                    if (_LR2FogGround.Load(int3(int2(cell + way * (i / (float)n)), 0)).g > 1.2) return true;
                return false;
            }

            float4 Frag(float4 pos : SV_POSITION) : SV_Target
            {
                int2 c = int2(pos.xy);
                if (Solid(c)) return float4(0, 0, 0, 0);
                float dt = _LR2FogStep.x;
                float4 here = _LR2FogAirOld.Load(int3(c, 0));
                float2 uv = (pos.xy - (here.xy + _LR2FogWind.xy) * dt / _LR2FogMap.w) / FOG_CELLS;
                float2 u = _LR2FogAirOld.SampleLevel(sampler_LinearClamp, uv, 0).xy;
                u *= exp(-0.45 * dt) / (1.0 + 1.1 * length(u) * dt);
                float swell = here.z * exp(-4.0 * dt);
                // small rolls would die in the coarse cells: they are given back what the cells take
                float l = _LR2FogAirOld.Load(int3(c + int2(-1, 0), 0)).w, r = _LR2FogAirOld.Load(int3(c + int2(1, 0), 0)).w;
                float b = _LR2FogAirOld.Load(int3(c + int2(0, -1), 0)).w, t = _LR2FogAirOld.Load(int3(c + int2(0, 1), 0)).w;
                float2 rise = float2(abs(r) - abs(l), abs(t) - abs(b));
                rise /= length(rise) + 0.02;
                u += float2(rise.y, -rise.x) * (clamp(here.w, -12.0, 12.0) * 1.7 * _LR2FogMap.w * dt);

                float2 p = World(pos.xy);
                int lines = (int)_LR2FogStep.w;
                for (int k = 0; k < lines; k++)
                {
                    float2 dir;
                    float4 o = Beside(k, p, dir);
                    float rad = _LR2FogPush[k].x, x = o.x / rad;
                    float w = exp(-2.0 * x * x);
                    if (w > 0.01)
                    {
                        float2 want = dir * _LR2FogPush[k].y + float2(-dir.y, dir.x) * _LR2FogPush[k].z;
                        u = lerp(u, want, w * _LR2FogGive[k].x);
                    }
                    float outward = _LR2FogPush[k].w;
                    [branch] if (outward > 0.0 && x < 3.5)
                    {
                        // a blast: outwards everywhere, slower with the distance, not through walls
                        if (outward < 2.0 || !Behind(pos.xy, (_LR2FogLine[k].xy - _LR2FogMap.xy) / _LR2FogMap.w))
                        {
                            u += o.yz * (outward * (x < 1.0 ? x : 1.0 / x) * saturate(3.5 - x));
                            swell += 2.0 * outward / rad * smoothstep(1.2, 0.8, x);
                        }
                    }
                }
                float speed = length(u);
                if (speed > 14.0) u *= 14.0 / speed;
                return float4(u, min(swell, 40.0), 0.0);
            }
            ENDHLSL
        }

        // 5: where more air runs in than out
        Pass
        {
            Name "Source"
            Tags { "LightMode" = "LR2FogSource" }
            ZTest Always ZWrite Off Cull Off Blend Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #define FOG_AIR
            #include "Assets/LR2/Shaders/LR2_GroundHaze.hlsl"
            #pragma vertex Full
            #pragma fragment Frag
            Texture2D<float4> _LR2FogAirOld;

            float2 Speed(int2 c) { return Solid(c) ? float2(0, 0) : _LR2FogAirOld.Load(int3(c, 0)).xy + _LR2FogWind.xy; }

            float Frag(float4 pos : SV_POSITION) : SV_Target
            {
                int2 c = int2(pos.xy);
                if (Solid(c)) return 0.0;
                float d = Speed(c + int2(1, 0)).x - Speed(c - int2(1, 0)).x + Speed(c + int2(0, 1)).y - Speed(c - int2(0, 1)).y;
                if (any(c < 2) || any(c > (int)FOG_CELLS - 3)) return 0.0;      // the rim is open
                return d * 0.5 / _LR2FogMap.w - _LR2FogAirOld.Load(int3(c, 0)).z;
            }
            ENDHLSL
        }

        // 6: the pressure that evens it out (a step of many; the last frame's answer is the start)
        Pass
        {
            Name "Press"
            Tags { "LightMode" = "LR2FogPress" }
            ZTest Always ZWrite Off Cull Off Blend Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #define FOG_AIR
            #include "Assets/LR2/Shaders/LR2_GroundHaze.hlsl"
            #pragma vertex Full
            #pragma fragment Frag
            Texture2D<float> _LR2FogPressOld, _LR2FogSource;

            float At(int2 c, float mine) { return Solid(c) ? mine : _LR2FogPressOld.Load(int3(c, 0)); }

            float Frag(float4 pos : SV_POSITION) : SV_Target
            {
                int2 c = int2(pos.xy);
                if (Solid(c)) return 0.0;
                float mine = _LR2FogPressOld.Load(int3(c, 0));
                float sum = At(c + int2(1, 0), mine) + At(c - int2(1, 0), mine) + At(c + int2(0, 1), mine) + At(c - int2(0, 1), mine);
                float next = (sum - _LR2FogSource.Load(int3(c, 0)) * _LR2FogMap.w * _LR2FogMap.w) * 0.25;
                return lerp(mine, next, 0.9);
            }
            ENDHLSL
        }

        // 7: the air goes where the pressure lets it: round walls and crates, through doors, back in behind a runner
        Pass
        {
            Name "Free"
            Tags { "LightMode" = "LR2FogFree" }
            ZTest Always ZWrite Off Cull Off Blend Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #define FOG_AIR
            #include "Assets/LR2/Shaders/LR2_GroundHaze.hlsl"
            #pragma vertex Full
            #pragma fragment Frag
            Texture2D<float4> _LR2FogAirOld;
            Texture2D<float> _LR2FogPressOld;

            float At(int2 c, float mine) { return Solid(c) ? mine : _LR2FogPressOld.Load(int3(c, 0)); }
            float2 Speed(int2 c) { return Solid(c) ? float2(0, 0) : _LR2FogAirOld.Load(int3(c, 0)).xy + _LR2FogWind.xy; }

            float4 Frag(float4 pos : SV_POSITION) : SV_Target
            {
                int2 c = int2(pos.xy);
                if (Solid(c)) return float4(0, 0, 0, 0);
                int2 X = int2(1, 0), Y = int2(0, 1);
                float4 here = _LR2FogAirOld.Load(int3(c, 0));
                float mine = _LR2FogPressOld.Load(int3(c, 0));
                float2 slope = float2(At(c + X, mine) - At(c - X, mine), At(c + Y, mine) - At(c - Y, mine)) * 0.5 / _LR2FogMap.w;
                float turn = (Speed(c + X).y - Speed(c - X).y - Speed(c + Y).x + Speed(c - Y).x) * 0.5 / _LR2FogMap.w;
                return float4(here.xy - slope, here.z, turn);
            }
            ENDHLSL
        }

        // 8: the air carries the fog; where it slows down the fog piles up, and a gap closes slowly from the sides
        Pass
        {
            Name "Carry"
            Tags { "LightMode" = "LR2FogCarry" }
            ZTest Always ZWrite Off Cull Off Blend Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #define FOG_AIR
            #include "Assets/LR2/Shaders/LR2_GroundHaze.hlsl"
            #pragma vertex Full
            #pragma fragment Frag
            Texture2D<float4> _LR2FogAirOld, _LR2FogFillOld;

            float Fill(int2 c, float mine) { return Solid(c) ? mine : _LR2FogFillOld.Load(int3(c, 0)).r; }
            float4 Rim(int2 c, inout float n) { if (Solid(c)) return float4(0, 0, 0, 0); n += 1.0; return _LR2FogFillOld.Load(int3(c, 0)); }

            float4 Frag(float4 pos : SV_POSITION) : SV_Target
            {
                int2 c = int2(pos.xy);
                if (Solid(c))
                {
                    // the face of a wall or a crate has what lies beside it (a clear rim would show the cells)
                    float n = 0.0;
                    float4 sum = Rim(c + int2(1, 0), n) + Rim(c - int2(1, 0), n) + Rim(c + int2(0, 1), n) + Rim(c - int2(0, 1), n);
                    return n > 0.0 ? sum / n : float4(0, 0, 0, 0);
                }
                float dt = _LR2FogStep.x;
                float4 air = _LR2FogAirOld.Load(int3(c, 0));
                float2 uv = (pos.xy - (air.xy + _LR2FogWind.xy) * dt / _LR2FogMap.w) / FOG_CELLS;
                float2 old = Sharp(_LR2FogFillOld, uv).rg;
                float f = clamp(old.r, -1.0, 1.2), whirl = saturate(old.g);
                float mine = _LR2FogFillOld.Load(int3(c, 0)).r;
                float round4 = Fill(c + int2(1, 0), mine) + Fill(c - int2(1, 0), mine) + Fill(c + int2(0, 1), mine) + Fill(c - int2(0, 1), mine) - 4.0 * mine;
                f += round4 * min(0.018 * dt / (_LR2FogMap.w * _LR2FogMap.w), 0.2);
                f *= exp(-(f < 0.0 ? 0.11 : 0.35) * dt);
                float speed = length(air.xy);
                if (speed > 0.5)
                {
                    float ahead = length(_LR2FogAirOld.SampleLevel(sampler_LinearClamp, (pos.xy + air.xy / speed * 1.5) / FOG_CELLS, 0).xy);
                    f += (1.0 + f) * min(max(0.0, speed - ahead) / (1.5 * _LR2FogMap.w) * 0.42, 9.0) * dt;
                }
                // rolls mix clear air from above into the layer: that is what leaves a lane behind a runner (a blast only pushes)
                f = (1.0 + f) * exp(-(air.z + 0.32 * clamp(abs(air.w) - 0.8, 0.0, 12.0) * saturate(speed)) * dt) - 1.0;
                whirl = max(whirl * exp(-0.75 * dt), saturate((speed - 0.4) * 0.30));

                float2 p = World(pos.xy);
                int lines = (int)_LR2FogStep.w;
                for (int k = 0; k < lines; k++)
                {
                    float2 dir;
                    float4 o = Beside(k, p, dir);
                    float x = o.x / _LR2FogPush[k].x;
                    if (x > 2.6) continue;
                    float w = exp(-1.6 * x * x);
                    float edge = exp(-9.0 * (x - 1.45) * (x - 1.45));
                    f = max(f, _LR2FogGive[k].z * edge);
                    f = min(f, lerp(f, -_LR2FogGive[k].y, saturate(w * 1.35)));
                    whirl = max(whirl, _LR2FogGive[k].w * exp(-0.7 * x * x));
                }
                return float4(clamp(f, -1.0, 1.0), whirl, 0.0, 0.0);
            }
            ENDHLSL
        }

        // 9: and the wisps in it
        Pass
        {
            Name "Shift"
            Tags { "LightMode" = "LR2FogShift" }
            ZTest Always ZWrite Off Cull Off Blend Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #define FOG_AIR
            #include "Assets/LR2/Shaders/LR2_GroundHaze.hlsl"
            #pragma vertex Full
            #pragma fragment Frag
            Texture2D<float4> _LR2FogAirOld, _LR2FogShiftOld;

            float4 Frag(float4 pos : SV_POSITION) : SV_Target
            {
                float dt = _LR2FogStep.x;
                float2 u = _LR2FogAirOld.Load(int3(int2(pos.xy), 0)).xy;
                float2 uv = (pos.xy - (u + _LR2FogWind.xy) * dt / _LR2FogMap.w) / FOG_CELLS;
                float4 s = Sharp(_LR2FogShiftOld, uv);
                return clamp((s + u.xyxy * dt) * _LR2FogStep.yyzz, -12.0, 12.0);
            }
            ENDHLSL
        }

        // 10: dust, steam, smoke
        Pass
        {
            Name "Smoke"
            Tags { "LightMode" = "LR2FogSmoke" }
            ZTest Always ZWrite Off Cull Off Blend Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #define FOG_AIR
            #include "Assets/LR2/Shaders/LR2_GroundHaze.hlsl"
            #pragma vertex Full
            #pragma fragment Frag
            Texture2D<float4> _LR2FogAirOld, _LR2FogSmokeOld;
            float4 _LR2FogSmokeAt[FOG_SMOKES];         // xy = world xz, z = radius, w = amount
            float4 _LR2FogSmokeColor[FOG_SMOKES];      // rgb
            int _LR2FogSmokes;

            float4 Side(int2 c, float4 mine) { return Solid(c) ? mine : _LR2FogSmokeOld.Load(int3(c, 0)); }
            float4 Rim(int2 c, inout float n) { if (Solid(c)) return float4(0, 0, 0, 0); n += 1.0; return _LR2FogSmokeOld.Load(int3(c, 0)); }

            float4 Frag(float4 pos : SV_POSITION) : SV_Target
            {
                int2 c = int2(pos.xy);
                if (Solid(c))
                {
                    // the face of a wall or a crate has what lies beside it (a clear rim would show the cells)
                    float n = 0.0;
                    float4 sum = Rim(c + int2(1, 0), n) + Rim(c - int2(1, 0), n) + Rim(c + int2(0, 1), n) + Rim(c - int2(0, 1), n);
                    return n > 0.0 ? sum / n : float4(0, 0, 0, 0);
                }
                float dt = _LR2FogStep.x;
                float2 u = _LR2FogAirOld.Load(int3(c, 0)).xy + _LR2FogWind.xy;
                float4 s = max(Sharp(_LR2FogSmokeOld, (pos.xy - u * dt / _LR2FogMap.w) / FOG_CELLS), 0.0);
                float4 mine = _LR2FogSmokeOld.Load(int3(c, 0));
                float4 round4 = Side(c + int2(1, 0), mine) + Side(c - int2(1, 0), mine) + Side(c + int2(0, 1), mine) + Side(c - int2(0, 1), mine) - 4.0 * mine;
                s = max(s + round4 * min(0.07 * dt / (_LR2FogMap.w * _LR2FogMap.w), 0.2), 0.0);
                s *= exp(-0.30 * dt);
                float2 p = World(pos.xy);
                for (int k = 0; k < _LR2FogSmokes; k++)
                {
                    float2 o = p - _LR2FogSmokeAt[k].xy;
                    float w = exp(-2.0 * dot(o, o) / (_LR2FogSmokeAt[k].z * _LR2FogSmokeAt[k].z)) * _LR2FogSmokeAt[k].w;
                    s += float4(_LR2FogSmokeColor[k].rgb * w, w);
                }
                if (s.a > 1.5) s *= 1.5 / s.a;
                return s.a < 0.0015 ? float4(0, 0, 0, 0) : s;
            }
            ENDHLSL
        }

        // 11: the light of the lamps half a metre over the floor. _LR2FogLampPart 0: the light, 1: where it comes from
        Pass
        {
            Name "Lamps"
            Tags { "LightMode" = "LR2FogLamps" }
            ZTest Always ZWrite Off Cull Off Blend Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #define FOG_AIR
            #include "Assets/LR2/Shaders/LR2_GroundHaze.hlsl"
            #pragma vertex Full
            #pragma fragment Frag
            float4 _LR2FogLampPos[FOG_LAMPS];      // xyz, w = range
            float4 _LR2FogLampColor[FOG_LAMPS];    // rgb candela, w = cosine of the outer half angle (-2: point light)
            float4 _LR2FogLampDir[FOG_LAMPS];      // xyz, w = 1 / (inner cosine - outer cosine)
            float4 _LR2FogLampGrid;                // x = cells across, y = lamps
            float _LR2FogLampPart;

            // walls and crates between here and the lamp
            float Free(float3 p, float3 lamp)
            {
                float2 a = (p.xz - _LR2FogMap.xy) / _LR2FogMap.w, way = (lamp.xz - p.xz) / _LR2FogMap.w;
                float len = length(way);
                int n = min((int)(len * 1.1), 96);
                float open = 1.0;
                for (int i = 1; i < n; i++)
                {
                    float x = i / (float)n;
                    if ((1.0 - x) * len * _LR2FogMap.w < 0.55) break;          // the lamp's own bracket and wall
                    float2 g = _LR2FogGround.Load(int3(int2(a + way * x), 0)).rg;
                    if (g.y > 0.2 && g.x + g.y > lerp(p.y, lamp.y, x)) { open = 0.0; break; }
                }
                return open;
            }

            float4 Frag(float4 pos : SV_POSITION) : SV_Target
            {
                float2 uv = pos.xy / _LR2FogLampGrid.x;
                float4 ground = _LR2FogGround.SampleLevel(sampler_LinearClamp, uv, 0);
                float3 p = float3(_LR2FogMap.x + uv.x / _LR2FogMap.z, ground.r + 0.35, _LR2FogMap.y + uv.y / _LR2FogMap.z);
                float3 sum = 0.0, from = 0.0;
                float all = 0.0;
                int lamps = (int)_LR2FogLampGrid.y;
                for (int k = 0; k < lamps; k++)
                {
                    float3 to = _LR2FogLampPos[k].xyz - p;
                    float d2 = dot(to, to), r2 = _LR2FogLampPos[k].w * _LR2FogLampPos[k].w;
                    if (d2 >= r2) continue;
                    float3 dir = to * rsqrt(max(d2, 1e-4));
                    float win = saturate(1.0 - (d2 * d2) / (r2 * r2)), much = win * win / max(d2, 0.12);
                    if (_LR2FogLampColor[k].w > -1.5)
                    {
                        float cone = saturate((dot(-dir, _LR2FogLampDir[k].xyz) - _LR2FogLampColor[k].w) * _LR2FogLampDir[k].w);
                        much *= cone * cone;
                    }
                    float strong = max(_LR2FogLampColor[k].r, max(_LR2FogLampColor[k].g, _LR2FogLampColor[k].b)) * much;
                    if (strong < 0.02) continue;
                    much *= Free(p, _LR2FogLampPos[k].xyz);
                    if (much <= 0.0) continue;
                    sum += _LR2FogLampColor[k].rgb * much;
                    from += dir * strong;
                    all += strong;
                }
                return _LR2FogLampPart < 0.5 ? float4(min(sum, 50000.0), 1.0) : float4(from / max(all, 1e-3), 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
