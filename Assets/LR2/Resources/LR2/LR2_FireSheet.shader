// B420: the fire and smoke of the blasts and the smoke columns from the simulated sheets (LR2BlastSheets). One card, one pass, premultiplied:
//   colour = light of the fire (added, whatever the smoke hides) + smoke colour * density, alpha = density.
// Six-way light: a sheet holds for every picture how bright a white smoke is when a lamp stands right, above or before it (_Plus, roots) and
// left, below or behind it (_Minus). Every light (sun, sky, lightning, lamps of fires) is sorted into those six sides once per corner of the
// card, so a pixel costs the same with one lamp or with ten. The sides are the card's own (_AxisR, _AxisU, _AxisF): a mirrored, tilted or
// turned card is lit from the right side.
// Two pictures next to each other are mixed along the way the gas moves (_Move). A fine animated noise (_Detail) bends the pictures a little,
// tears the thin edges and sharpens the folds, so a ball of several metres stays crisp close up.
// No motion vectors: as the other smoke of the game it is drawn once after the opaque things; the cards that change fast write the stencil
// bit that keeps temporal anti-aliasing from smearing them (_NoHistory 2, as LR2/RainImpacts).
// _Puddle > 0: the card lies on the floor and is burning liquid: up to 16 spots that run into each other.
Shader "LR2/FireSheet"
{
    Properties
    {
        _Plus ("Lit from right, top, front (roots), density", 2D) = "black" {}
        _Minus ("Lit from left, below, behind (roots)", 2D) = "black" {}
        _Glow ("Light of the fire", 2D) = "black" {}
        _Move ("Motion of the gas", 2D) = "gray" {}
        _Detail ("Fine noise: two sizes of billows, a bending vector", 2D) = "gray" {}
        [HideInInspector] _NoHistory ("Stencil bit: no temporal history", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Stencil { WriteMask [_NoHistory] Ref 2 Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            #include "Assets/LR2/Shaders/LR2_DustFront.hlsl"

            TEXTURE2D(_Plus); TEXTURE2D(_Minus); TEXTURE2D(_Glow); TEXTURE2D(_Move); TEXTURE2D(_Detail);
            SAMPLER(sampler_Plus); SAMPLER(sampler_Detail);

            CBUFFER_START(UnityPerMaterial)
                float4 _CellA, _CellB;      // xy = corner of the picture in the sheet, zw = its size
                float4 _Step;               // x = how far from picture A to B, y = motion scale, z = 1: no sheet for _Minus, w = 1: no _Glow
                float4 _AxisR, _AxisU, _AxisF;      // the card's right (as the sheet sees it), up and towards the eye, in the world
                float4 _Albedo;             // rgb of the soot or dust, a = how much of the density counts
                float4 _FireTint;           // rgb = strength and tint of the fire, a = contrast of the fire (0 = as simulated)
                float4 _Shape;              // x = erosion, y = edge sharpening 0..1, z = strength of the fine noise, w = noise tiles per picture
                float4 _Look;               // x = contrast of the folds, y = sun, z = sky, w = bending (in pictures)
                float4 _LampA, _LampAColor, _LampB, _LampBColor;      // world position, range in w; candela
                float4 _Fade;               // x = soft fade at things (m), y = fade towards the eye (m), z = time of the noise, w = seed
                float4 _Extra;              // x = dim glow at the dense smoke (soot lit by the fire inside), y = foot torn away below this v, z = orange of a fire below
                float _Puddle;
                float _NoHistory;
            CBUFFER_END

            float4 _LR2SunDir, _LR2SunColor, _LR2Ambient;       // LR2ParticleLightSync
            float4 _LR2FlashPos, _LR2FlashColor;
            float4 _LR2NearPos[8];      // LR2DustLights: the lamps and fires near by, and the lightning's lamp
            float4 _LR2NearColor[8];
            float4 _LR2NearInfo;
            float4 _LR2Spots[16];       // puddle: x, z (camera-free world), radius, strength
            float _LR2SpotCount;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;       // r = more erosion, g = fire, b = lamp scale, a = opacity
                float2 uv : TEXCOORD0;      // 0..1 over the picture
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float3 uv : TEXCOORD0;      // uv, depth
                float4 world : TEXCOORD1;   // absolute position, what the dust before it lets through
                float3 right : TEXCOORD2;   // light that comes from the right, left, above, below, front, behind (lux)
                float3 left : TEXCOORD3;
                float3 top : TEXCOORD4;
                float3 bottom : TEXCOORD5;
                float3 front : TEXCOORD6;
                float3 back : TEXCOORD7;
                float3 sky : TEXCOORD8;
            };

            void Sort(inout Varyings o, float3 dir, float3 light)
            {
                float x = dot(dir, _AxisR.xyz), y = dot(dir, _AxisU.xyz), z = dot(dir, _AxisF.xyz);
                float s = max(x * x + y * y + z * z, 1e-4);
                float3 lx = light * (x * x / s), ly = light * (y * y / s), lz = light * (z * z / s);
                if (x >= 0.0) o.right += lx; else o.left += lx;
                if (y >= 0.0) o.top += ly; else o.bottom += ly;
                if (z >= 0.0) o.front += lz; else o.back += lz;
            }

            void Lamp(inout Varyings o, float3 p, float4 at, float3 candela, float soft)
            {
                if (at.w <= 0.0) return;
                float3 to = GetCameraRelativePositionWS(at.xyz) - p;
                float d2 = dot(to, to), r2 = at.w * at.w;
                float win = saturate(1.0 - d2 * d2 / (r2 * r2));
                if (win <= 0.0) return;
                Sort(o, to * rsqrt(max(d2, 1e-4)), candela * (win * win / (d2 + soft)));
            }

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(p);
                o.color = v.color;
                o.uv = float3(v.uv, -TransformWorldToView(p).z);
                float3 world = GetAbsolutePositionWS(p);
                o.world = float4(world, LR2DustFront(GetAbsolutePositionWS(GetCurrentViewPosition()), world));

                // a sun below the horizon must not light smoke from underneath
                float over = saturate(_LR2SunDir.y * 4.0 + 0.5);
                Sort(o, _LR2SunDir.xyz, _LR2SunColor.rgb * (_Look.y * _LR2SunDir.w * over));
                o.sky = _LR2Ambient.rgb * _Look.z;
                if (_LR2FlashPos.w > 0.0) Lamp(o, p, _LR2FlashPos, _LR2FlashColor.rgb, 1.0);
                if (v.color.b > 0.0)
                {
                    int lamps = min((int)(_LR2NearInfo.x + 0.5), 8);
                    [loop] for (int k = 0; k < lamps; k++) Lamp(o, p, _LR2NearPos[k], _LR2NearColor[k].rgb * v.color.b, 1.5);
                }
                // the fires of this blast itself
                Lamp(o, p, _LampA, _LampAColor.rgb, 1.5);
                Lamp(o, p, _LampB, _LampBColor.rgb, 1.5);
                return o;
            }

            float2 Cell(float4 cell, float2 uv) { return cell.xy + clamp(uv, 0.004, 0.996) * cell.zw; }

            float4 Puddle(Varyings i)
            {
                float time = _Fade.z;
                float2 at = i.world.xz;
                float4 n = SAMPLE_TEXTURE2D(_Detail, sampler_Detail, at * 0.55 + float2(time * 0.02, 0.0));
                float2 bent = at + (n.ba - 0.5) * 0.34;
                // the spots add up as drops of one liquid do: two near ones join
                float liquid = 0.0, burns = 0.0;
                int count = min((int)_LR2SpotCount, 16);
                [loop] for (int k = 0; k < count; k++)
                {
                    float4 s = _LR2Spots[k];
                    float2 d = bent - s.xy;
                    float q = saturate(1.0 - dot(d, d) / max(s.z * s.z * 2.6, 1e-4));
                    liquid += q * q * q;
                    burns += q * q * q * s.w;
                }
                if (liquid < 0.02) discard;
                burns /= liquid;
                float wet = smoothstep(0.12, 0.2, liquid);
                float4 a = SAMPLE_TEXTURE2D(_Detail, sampler_Detail, bent * 1.7 + float2(time * 0.21, -time * 0.34));
                float4 b = SAMPLE_TEXTURE2D(_Detail, sampler_Detail, bent * 3.9 + float2(-time * 0.47, time * 0.29) + a.ba * 0.3);
                // small flames stand thickest where the liquid ends, the middle burns in patches
                float edge = smoothstep(0.14, 0.22, liquid) * (1.0 - smoothstep(0.22, 0.75, liquid));
                float patch = smoothstep(0.62, 0.92, a.r * 0.6 + b.g * 0.55);
                float flame = saturate(edge * (0.1 + 1.0 * smoothstep(0.42, 0.8, b.r)) + patch * 0.8) * burns * wet;
                // red to orange, never white: the liquid under its flames stays dark
                float3 glow = _FireTint.rgb * (flame * flame * float3(0.75, 0.12 + 0.18 * flame, 0.01 + 0.08 * flame * flame * flame) + wet * burns * 0.012 * float3(1.0, 0.25, 0.04));
                float alpha = wet * 0.72 * i.color.a;
                float soft = saturate((LinearEyeDepth(LoadCameraDepth(uint2(i.positionCS.xy)), _ZBufferParams) - i.uv.z + 0.12) / 0.1);
                float near = saturate((i.uv.z - 0.2) / 0.5);
                return float4(glow * i.color.g, alpha) * (soft * near * i.world.w);
            }

            float4 Frag(Varyings i) : SV_Target
            {
                [branch] if (_Puddle > 0.0) return Puddle(i);
                float2 uv = i.uv.xy, dx = ddx(uv), dy = ddy(uv);
                float time = _Fade.z, seed = _Fade.w;
                // the noise rises with the gas: two sizes, the finer one rides on the coarser
                float2 at = uv * _Shape.w;
                float4 n1 = SAMPLE_TEXTURE2D_GRAD(_Detail, sampler_Detail, at + float2(seed, seed * 1.7 - time * 0.23), dx * _Shape.w, dy * _Shape.w);
                float4 n2 = SAMPLE_TEXTURE2D_GRAD(_Detail, sampler_Detail, at * 2.1 + float2(seed * 3.1 + time * 0.11, -time * 0.61) + (n1.ba - 0.5) * 0.35, dx * (_Shape.w * 2.1), dy * (_Shape.w * 2.1));
                uv += ((n1.ba - 0.5) + (n2.ba - 0.5) * 0.45) * _Look.w;

                float2 ga = dx * _CellA.zw * 0.62, gb = dy * _CellA.zw * 0.62;
                float f = _Step.x;
                float2 ma = (SAMPLE_TEXTURE2D_GRAD(_Move, sampler_Plus, Cell(_CellA, uv), ga, gb).rg * 2.0 - 1.0) * _Step.y;
                float2 mb = (SAMPLE_TEXTURE2D_GRAD(_Move, sampler_Plus, Cell(_CellB, uv), ga, gb).rg * 2.0 - 1.0) * _Step.y;
                float2 ua = Cell(_CellA, uv - ma * f), ub = Cell(_CellB, uv + mb * (1.0 - f));
                float4 p = lerp(SAMPLE_TEXTURE2D_GRAD(_Plus, sampler_Plus, ua, ga, gb), SAMPLE_TEXTURE2D_GRAD(_Plus, sampler_Plus, ub, ga, gb), f);

                // fine noise: -0.5..0.5
                float fine = n1.r * 0.7 + n2.g * 0.3 - 0.5;
                float d = p.a;
                float edge = saturate(d * (1.0 - d) * 4.0);
                float torn = d + fine * _Shape.z * (0.85 * edge + 0.12 * d);
                float cut = _Shape.x + i.color.r;
                // the foot of a card is torn, never a straight line
                cut += (1.0 - smoothstep(0.0, _Extra.y + 1e-4, i.uv.y + fine * _Extra.y * 1.4)) * 0.9;
                float a = saturate((torn - cut) / max(1.0 - cut, 0.05));
                a = lerp(a, a * a * (3.0 - 2.0 * a), _Shape.y);
                float there = saturate((torn - cut) * 6.0 + 0.05);       // the fire is torn where the smoke is

                float3 glow = 0;
                if (_Step.w < 0.5)
                {
                    glow = lerp(SAMPLE_TEXTURE2D_GRAD(_Glow, sampler_Plus, ua, ga, gb).rgb, SAMPLE_TEXTURE2D_GRAD(_Glow, sampler_Plus, ub, ga, gb).rgb, f);
                    float most = max(glow.r, max(glow.g, glow.b));
                    // contrast: dim parts go darker, so that bright folds stand in dark ones
                    float k = _FireTint.a;
                    if (k > 0.0) glow *= most / (most + k) * (1.0 + k);
                    // tongues and holes of the fine noise
                    glow *= saturate(1.0 + fine * _Shape.z * 3.2) * there;
                    // standing flames: thinner and redder at the foot, which else is a bright flat shape on the floor
                    if (_Extra.w > 0.0) glow *= lerp(float3(1.0, 1.0, 1.0), float3(0.55, 0.32, 0.25), _Extra.w * (1.0 - smoothstep(0.04, 0.34, i.uv.y + fine * 0.2)));
                    glow *= _FireTint.rgb * i.color.g;
                }

                a *= saturate(_Albedo.a * i.color.a);
                float3 smoke = 0;
                if (a > 0.002)
                {
                    float3 plus = p.rgb * p.rgb;
                    float3 minus = plus;
                    if (_Step.z < 0.5)
                    {
                        float3 m = lerp(SAMPLE_TEXTURE2D_GRAD(_Minus, sampler_Plus, ua, ga, gb).rgb, SAMPLE_TEXTURE2D_GRAD(_Minus, sampler_Plus, ub, ga, gb).rgb, f);
                        minus = m * m;
                    }
                    float mean = (plus.x + plus.y + plus.z + minus.x + minus.y + minus.z) / 6.0;
                    // folds: what is darker than the card's own mean goes darker still, what is brighter goes brighter
                    float3 high = pow(max(plus / max(mean, 1e-3), 1e-4), _Look.x) * mean, low = pow(max(minus / max(mean, 1e-3), 1e-4), _Look.x) * mean;
                    float3 lit = i.right * high.x + i.left * low.x + i.top * high.y + i.bottom * low.y + i.front * high.z + i.back * low.z;
                    lit += i.sky * (0.45 * mean + 0.55 * high.y);
                    float fold = max(0.0, 1.0 + (n1.r - 0.5) * _Shape.z * 0.75 + (n2.g - 0.5) * _Shape.z * 0.25);
                    smoke = _Albedo.rgb * lit * (fold * GetCurrentExposureMultiplier() / 3.14159265);
                    // dense soot close round the fire glows dull red in its folds
                    smoke += float3(1.0, 0.24, 0.04) * (_Extra.x * i.color.g * saturate(high.z * 2.0) * fold);
                    // a fire under it (a far column): the underside of its folds, fading upward
                    if (_Extra.z > 0.0) smoke += float3(1.0, 0.3, 0.055) * (_Extra.z * low.y * fold * fold * exp(-i.uv.y / 0.17));
                }

                float soft = 1.0;
                if (_Fade.x > 0.0001)
                    soft = saturate((LinearEyeDepth(LoadCameraDepth(uint2(i.positionCS.xy)), _ZBufferParams) - i.uv.z) / _Fade.x);
                if (_Fade.y > 0.0001) soft *= saturate((i.uv.z - 0.25) / _Fade.y);
                soft *= i.world.w;
                float4 result = float4((glow + smoke * a) * soft, a * soft);
                clip(max(result.a, max(result.r, max(result.g, result.b))) - 0.003);
                return result;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
