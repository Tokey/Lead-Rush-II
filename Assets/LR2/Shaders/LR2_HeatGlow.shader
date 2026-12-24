// LR2 B242: the glow of gun metal that held fire heated up (user 12-15: "if held fire for 15-17 bullets, make the barrel glow
// red", and later "if all heat effects u do looks boxy, then heat effects are not needed. do it properly pls").
// It is drawn on the gun's own surface: LR2GunFx draws the meshes around the muzzle (a fitted suppressor, or the parts
// of the gun the bare barrel belongs to) a second time with this shader, and the shader adds light where the metal is hot.
// So the glow has exactly the shape of the part, the part's own shading and texture stay under it, and there is no extra
// geometry that could show as a ring or a box.
//   version 1 (run b242_fx2): an additive two-sided tube around the suppressor, one colour: a neon ring.
//   version 2 (run b242_fx4): the suppressor's own emission, one colour over the whole part: read as red paint.
//   version 3 (this): temperature per pixel. It follows the place along the barrel line (hottest in the middle of a
//   suppressor, in the front half of a bare barrel, running out to nothing at the ends), the distance from the barrel line
//   (parts further out than the barrel stay cold) and a slow uneven pattern fixed to the metal; the colour follows the
//   temperature: nothing, dull red, red, orange.
// The light is added to HDRP's pre-exposed buffer, so it is the same on screen in a dark room and in sunlight.
Shader "LR2/HeatGlow"
{
    Properties
    {
        _Heat ("Heat (0 = nothing drawn, 1 = orange in the hottest place)", Range(0, 1)) = 0
        _Brightness ("Brightness", Float) = 1
        _AxisRear ("Rear end of the hot length", Vector) = (0, 0, -0.15, 0)
        _AxisTip ("Muzzle end of the hot length", Vector) = (0, 0, 0, 0)
        _AxisUp ("The gun's up direction", Vector) = (0, 1, 0, 0)
        _AxisSpace ("The three above are in: 0 = the part's own space, 1 = the world", Float) = 0
        _Radius ("Hot within this distance of the barrel line (m)", Float) = 0.012
        _Profile ("0 = bare barrel, 1 = suppressor", Range(0, 1)) = 0
        _TipDrop ("Bare barrel: how much cooler the muzzle end is", Range(0, 1)) = 0.52
        _Peak ("Bare barrel: the hottest place, from the rear end (0) to the muzzle (1)", Range(0.05, 0.95)) = 0.5
    }

    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend One One, Zero One
            ZWrite Off
            ZTest LEqual
            Offset -1, -1   // the same triangles as the part under it: win the depth tie
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Heat;
                float _Brightness;
                float4 _AxisRear;
                float4 _AxisTip;
                float4 _AxisUp;
                float _AxisSpace;
                float _Radius;
                float _Profile;
                float _TipDrop;
                float _Peak;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionRWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            float Hash31(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float VNoise3(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = lerp(Hash31(i), Hash31(i + float3(1, 0, 0)), f.x);
                float b = lerp(Hash31(i + float3(0, 1, 0)), Hash31(i + float3(1, 1, 0)), f.x);
                float c = lerp(Hash31(i + float3(0, 0, 1)), Hash31(i + float3(1, 0, 1)), f.x);
                float d = lerp(Hash31(i + float3(0, 1, 1)), Hash31(i + float3(1, 1, 1)), f.x);
                return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
            }

            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 positionRWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(positionRWS);
                o.positionRWS = positionRWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                // The barrel line, in the same (camera-relative world) space as the pixel: metres, whatever the part's scale.
                // A rigid part gets it in its own space, so the glow moves with the mesh exactly; a skinned mesh gets it in
                // the world (its vertices come out of the skinning in a space of their own).
                float3 rear, tip, upDir;
                if (_AxisSpace > 0.5)
                {
                    rear = GetCameraRelativePositionWS(_AxisRear.xyz);
                    tip = GetCameraRelativePositionWS(_AxisTip.xyz);
                    upDir = _AxisUp.xyz;
                }
                else
                {
                    rear = TransformObjectToWorld(_AxisRear.xyz);
                    tip = TransformObjectToWorld(_AxisTip.xyz);
                    upDir = TransformObjectToWorldDir(_AxisUp.xyz);
                }
                float3 ax = tip - rear;
                float len2 = max(dot(ax, ax), 1e-8);
                float3 rel = i.positionRWS - rear;
                float x = dot(rel, ax) / len2;            // 0 at the rear end of the hot length, 1 at the muzzle end
                float dist = length(rel - ax * x);        // metres from the barrel line

                // Temperature along the line. Bare barrel: from nothing at the rear end (the handguard hides it) up to the
                // middle of the hot length, then cooler again toward the muzzle device, whose thin prongs lose heat
                // fastest (run b242_fx8: one level over the whole front half read as red paint). Suppressor: hottest over the first chambers, the
                // mount at the rear and the front cap stay cooler.
                // _Peak is 0.5 except on a barrel that shows through its handguard, where the hot place lies further back.
                float barrel = smoothstep(0.0, _Peak, x) * (1.0 - _TipDrop * smoothstep(_Peak, 1.0, x)) * (1.0 - smoothstep(1.02, 1.10, x));
                float can = smoothstep(0.02, 0.40, x) * (1.0 - 0.62 * smoothstep(0.46, 1.0, x));
                float along = lerp(barrel, can, _Profile);
                // Parts further from the line than the barrel are cold (handguard, rail, front sight post).
                float radial = 1.0 - smoothstep(_Radius, _Radius * 1.5, dist);
                // Uneven heat, fixed to the metal: two sizes of slow blotches.
                float3 axDir = ax / sqrt(len2);
                float3 sideDir = normalize(cross(upDir, axDir) + float3(1e-5, 0.0, 0.0));
                float3 q = float3(x, dot(rel, upDir), dot(rel, sideDir)) / float3(1.0, sqrt(len2), sqrt(len2));
                float mottle = 0.90 + 0.14 * VNoise3(q * 5.0) + 0.06 * VNoise3(q * 13.0 + 7.3);

                float t = saturate(_Heat * along * radial * mottle);
                clip(t - 0.125);

                // Nothing, deep red, red, orange red, bright orange. Metal that only just glows is a dark red that leaves the
                // part's own shading visible; only the hottest band is bright (above 1: the bloom gives it a soft edge). In
                // run b242_fx6 the cooler end was as bright as the hot band, and the suppressor read as a red bar.
                float3 c = float3(0.17, 0.004, 0.000) * smoothstep(0.12, 0.42, t)
                         + float3(0.38, 0.022, 0.002) * smoothstep(0.38, 0.70, t)
                         + float3(0.75, 0.270, 0.020) * smoothstep(0.64, 0.90, t)
                         + float3(0.80, 0.520, 0.090) * smoothstep(0.86, 1.00, t);

                // A glowing surface sends about the same light in every direction; a little less toward its edge keeps the
                // form of the part readable.
                float3 n = normalize(i.normalWS);
                float3 v = normalize(-i.positionRWS);     // positions are camera-relative in HDRP
                float shade = lerp(0.62, 1.0, saturate(dot(n, v)));
                return float4(c * (shade * _Brightness), 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
