// B353 (user 12-22: "constant slight dust steam fog like bf6 always on some parts of the map, not too thick, only on bottom, faint
// but reactive", "needs to be especially visible under light"): thin dust or steam lying on the floor. Drawn by LR2GroundHaze.
// Pass 0: one flat box per patch. Each pixel walks a few steps through the layer between the floor and about knee height, so there is
// no card, no puff and no edge: the layer thins out upwards and sideways, and where something solid stands in it. At every step the
// sun, the sky, the nearest lamps and the flash of an explosion or a muzzle light it, so it shows most where light falls through it.
// Pass 1: the map of what stirs it (0.2 m cells round the viewer): rg = air speed in m/s, b = how far it is blown away, a = dust
// thrown up. Radiance is in the same units as LR2_ParticleLit.shader (albedo * irradiance / pi * exposure).
Shader "Hidden/LR2/GroundHaze"
{
    Properties { }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-20" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            TEXTURE2D(_HazeNoise); SAMPLER(sampler_HazeNoise);
            TEXTURE2D(_HazeStir); SAMPLER(sampler_HazeStir);
            float4 _HazeStirAt;        // xy = world xz of the map's corner, z = 1 / its size, w = 1 when it is there
            float4 _HazeWind;          // xy, zw = how far the two noises have drifted
            float4 _LR2SunDir, _LR2SunColor, _LR2Ambient, _LR2FlashPos, _LR2FlashColor;
            float4 _HazeMuzzlePos, _HazeMuzzleColor;     // the last shot, xyz + range; rgb candela

            float4 _HazePlace;         // xyz = floor in the middle, w = radius
            float4 _HazeLook;          // x = height, y = density (1/m), z = share of the sun here, w = most it may cover
            float4 _HazeColor;         // rgb = albedo, a = number of lamps
            float4 _HazeLampPos[4];    // xyz, w = range
            float4 _HazeLampColor[4];  // rgb candela, w = cosine of the outer half angle (-2: point light)
            float4 _HazeLampDir[4];    // xyz, w = 1 / (inner cosine - outer cosine)

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionRWS : TEXCOORD0; };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionRWS = TransformObjectToWorld(i.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionRWS);
                return o;
            }

            // looking towards the light the layer is far brighter than with the light in the back
            float Phase(float c) { float f = saturate(c * 0.5 + 0.5); f *= f; return 0.55 + 1.6 * f * f; }

            float3 Punctual(float3 p, float3 rd, float4 pos, float3 color)
            {
                float3 to = pos.xyz - p;
                float d2 = max(dot(to, to), 0.09), r2 = pos.w * pos.w;
                float win = saturate(1.0 - (d2 * d2) / (r2 * r2));
                return color * (win * win / d2 * Phase(dot(rd, to * rsqrt(d2))));
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float3 eye = GetAbsolutePositionWS(GetCurrentViewPosition());
                float3 way = i.positionRWS - GetCurrentViewPosition();
                float3 rd = normalize(way);
                float3 fwd = GetViewForwardDir();
                float sceneEye = LinearEyeDepth(LoadCameraDepth(uint2(i.positionCS.xy)), _ZBufferParams);
                float solid = sceneEye / max(dot(rd, fwd), 1e-3);

                // the part of the line of sight inside the layer
                float R = _HazePlace.w, H = _HazeLook.x;
                float3 lo = _HazePlace.xyz - float3(R, 0.06, R), hi = _HazePlace.xyz + float3(R, H * 1.5, R);
                float3 inv = 1.0 / (abs(rd) < 1e-5 ? 1e-5 : rd);
                float3 a = (lo - eye) * inv, b = (hi - eye) * inv;
                float3 n0 = min(a, b), n1 = max(a, b);
                float t0 = max(max(n0.x, n0.y), max(n0.z, 0.3)), t1 = min(min(n1.x, n1.y), min(n1.z, solid));
                if (t1 <= t0) discard;

                const int Steps = 8;
                float dt = (t1 - t0) / Steps;
                float jitter = InterleavedGradientNoise(i.positionCS.xy, _TaaFrameInfo.z);
                float T = 1.0;
                float3 light = 0.0;
                float up = saturate(_LR2SunDir.y * 4.0 + 0.5);
                float3 sun = _LR2SunColor.rgb * (_HazeLook.z * up * Phase(dot(rd, _LR2SunDir.xyz)));
                int lamps = (int)_HazeColor.a;
                for (int s = 0; s < Steps; s++)
                {
                    float t = t0 + (s + jitter) * dt;
                    float3 p = eye + rd * t;
                    float2 rel = (p.xz - _HazePlace.xz) / R;
                    float h = max(p.y - _HazePlace.y, 0.0) / H;

                    float4 stir = 0.0;
                    if (_HazeStirAt.w > 0.5)
                    {
                        float2 uv = (p.xz - _HazeStirAt.xy) * _HazeStirAt.z;
                        float2 e = saturate((0.5 - abs(uv - 0.5)) * 12.0);
                        stir = SAMPLE_TEXTURE2D_LOD(_HazeStir, sampler_HazeStir, uv, 0) * (e.x * e.y);
                    }
                    float2 q = p.xz - stir.rg * 0.30;
                    float2 slant = float2(0.7, 0.45) * p.y;
                    float big = SAMPLE_TEXTURE2D_LOD(_HazeNoise, sampler_HazeNoise, q * 0.090 + slant * 0.2 - _HazeWind.xy, 0).r;
                    float small = SAMPLE_TEXTURE2D_LOD(_HazeNoise, sampler_HazeNoise, q * 0.31 + slant - _HazeWind.zw, 0).g;
                    float n = saturate((big * 0.65 + small * 0.35 - 0.33) * 2.6);
                    // wisps reach higher in some places, thrown dust higher still
                    float top = 0.30 + 0.95 * big * small * 2.0 + stir.a * 0.9;
                    float low = saturate(1.0 - h / top);
                    float side = smoothstep(1.0, 0.35, length(rel) + (small - 0.5) * 0.45);
                    float d = _HazeLook.y * n * low * low * side * (1.0 - 0.9 * saturate(stir.b));
                    d += stir.a * 0.9 * low * side * (0.35 + 0.65 * small);
                    d *= saturate((t - 0.3) * 0.9);          // nothing right in front of the eye
                    if (d <= 0.0002) continue;

                    float3 E = sun + _LR2Ambient.rgb * (_HazeLook.z * 0.75 + 0.25);
                    for (int k = 0; k < lamps; k++)
                    {
                        float3 c = Punctual(p, rd, _HazeLampPos[k], _HazeLampColor[k].rgb);
                        if (_HazeLampColor[k].w > -1.5)
                        {
                            float cone = dot(normalize(p - _HazeLampPos[k].xyz), _HazeLampDir[k].xyz);
                            cone = saturate((cone - _HazeLampColor[k].w) * _HazeLampDir[k].w);
                            c *= cone * cone;
                        }
                        E += c;
                    }
                    if (_LR2FlashPos.w > 0.0) E += Punctual(p, rd, _LR2FlashPos, _LR2FlashColor.rgb);
                    if (_HazeMuzzlePos.w > 0.0) E += Punctual(p, rd, _HazeMuzzlePos, _HazeMuzzleColor.rgb);

                    float keep = exp(-d * dt);
                    light += T * (1.0 - keep) * E;
                    T *= keep;
                }
                float cover = 1.0 - T;
                float most = _HazeLook.w;
                float soft = cover > 1e-4 ? most * (1.0 - exp(-cover / most)) / cover : 1.0;      // never a wall of fog
                float3 rgb = _HazeColor.rgb * light * (soft * GetCurrentExposureMultiplier() / 3.14159265);
                // right beside a strong lamp it glows, but never burns out to white
                float peak = max(rgb.r, max(rgb.g, rgb.b));
                rgb *= 0.24 / (0.24 + peak);
                return float4(rgb, cover * soft);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Stir"
            Tags { "LightMode" = "LR2HazeStir" }      // or the pipeline draws it as an unlit pass of the box
            ZTest Always ZWrite Off Cull Off Blend Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            Texture2D<float4> _HazeOld; SamplerState sampler_HazeOld;
            float4 _HazeStep;             // xy = how far the map moved (share of its size), z = seconds, w = size in metres
            float4 _HazeCorner;           // xy = world xz of the corner
            int _HazeCount;
            float4 _HazeLine[24];         // x0 z0 x1 z1
            float4 _HazePush[24];         // radius, speed along the line, speed outwards, share taken over
            float4 _HazeGive[24];         // x = blown away, y = thrown up

            struct V { float4 pos : SV_POSITION; };
            V Vert(uint id : SV_VertexID)
            {
                V o;
                o.pos = float4(id == 1 ? 3.0 : -1.0, id == 2 ? 3.0 : -1.0, 0.0, 1.0);
                return o;
            }

            float4 Frag(V i) : SV_Target
            {
                const float N = 256.0;
                float2 uv = i.pos.xy / N, was = uv + _HazeStep.xy;
                float dt = _HazeStep.z, size = _HazeStep.w;
                float2 speed = _HazeOld.SampleLevel(sampler_HazeOld, was, 0).rg;
                float2 from = was - speed * dt / size;
                float4 s = any(from < 0.0) || any(from > 1.0) ? 0.0 : _HazeOld.SampleLevel(sampler_HazeOld, from, 0);
                s.rg *= exp(-1.3 * dt);
                s.b *= exp(-0.40 * dt);       // about two and a half seconds until the haze has closed again
                s.a *= exp(-0.75 * dt);
                float2 p = _HazeCorner.xy + uv * size;
                for (int k = 0; k < _HazeCount; k++)
                {
                    float2 a = _HazeLine[k].xy, ab = _HazeLine[k].zw - a;
                    float l2 = dot(ab, ab);
                    float2 c = a + ab * (l2 > 1e-6 ? saturate(dot(p - a, ab) / l2) : 0.0);
                    float2 o = p - c;
                    float d = length(o), r = _HazePush[k].x;
                    float w = exp(-2.0 * d * d / (r * r));
                    if (w < 0.01) continue;
                    float2 dir = l2 > 1e-6 ? ab / sqrt(l2) : 0.0;
                    float2 want = dir * _HazePush[k].y + (d > 1e-3 ? o / d : 0.0) * _HazePush[k].z;
                    s.rg = lerp(s.rg, want, w * _HazePush[k].w);
                    s.b = max(s.b, w * _HazeGive[k].x);
                    s.a = min(1.0, s.a + w * _HazeGive[k].y);
                }
                return s;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
