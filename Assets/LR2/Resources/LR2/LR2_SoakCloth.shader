// 12-31 (owner: "The cloths and all needs to be consistently dirty/blood soaked after dismemberment"): writes a blood-soaked, dirty copy of a
// uniform's colour picture. Pass 0 fills the whole picture (so no clean seams are left), pass 1 draws the uniform's own triangles laid out in
// the picture, so every point knows how far it is from the wounds. Body and pieces use the same picture and so always match.
Shader "Hidden/LR2/SoakCloth"
{
    Properties { }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        ZTest Always ZWrite Off Cull Off Blend Off

        HLSLINCLUDE
        #pragma target 4.5
        #pragma only_renderers d3d11
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
        TEXTURE2D(_SoakBase); SAMPLER(sampler_SoakBase);
        float4x4 _SoakToMetres;
        float4 _SoakCuts[14];    // xyz in metres, w reach
        float _SoakCutCount, _SoakGrow, _SoakSeed;
        float4 _SoakThin, _SoakThick, _SoakMix;    // colours of thin and thick blood; dirt, stain edge near, stain edge far, reach of the drench in metres

        // wounds (bullets, stabs): _SoakMix.x below zero. Only round the wounds; the rest of the cloth stays as it is. Everything is set from C#.
        float4 _SoakWounds[14];   // of every wound: strength 0..1, dry 0..1, metres it has run down, free
        float4 _SoakDry;          // colour of old blood
        float4 _SoakDown;         // xyz: down in the resting shape of the mesh
        float4 _SoakEdge;         // noise per metre broad and fine, how far they push the edge (share of the radius)
        float4 _SoakSpray;        // spatter: reach in radii, threshold, drops per metre; opacity of the stain

        float Hash(float3 p) { p = frac(p * 0.3183099 + 0.1 + _SoakSeed * 0.013); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
        float Noise(float3 x)
        {
            float3 i = floor(x), f = frac(x); f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(Hash(i), Hash(i + float3(1,0,0)), f.x), lerp(Hash(i + float3(0,1,0)), Hash(i + float3(1,1,0)), f.x), f.y),
                        lerp(lerp(Hash(i + float3(0,0,1)), Hash(i + float3(1,0,1)), f.x), lerp(Hash(i + float3(0,1,1)), Hash(i + float3(1,1,1)), f.x), f.y), f.z);
        }
        float Fbm(float3 p) { return Noise(p) * 0.5 + Noise(p * 2.03 + 7.1) * 0.28 + Noise(p * 4.1 + 3.7) * 0.15 + Noise(p * 8.3 + 1.9) * 0.07; }

        // far: metres to the nearest wound; p: place on the body in metres
        float4 Soak(float4 cloth, float3 p, float far)
        {
            float lum = dot(cloth.rgb, float3(0.2126, 0.7152, 0.0722));
            // earth and soot: over all of it, uneven, thicker in patches
            float dirt = smoothstep(0.30, 0.66, Fbm(p * 5.5 + 11.0)) * 0.55 + smoothstep(0.50, 0.74, Fbm(p * 17.0 + 4.0)) * 0.32 + 0.16;
            float3 earth = lerp(float3(0.052, 0.036, 0.022), float3(0.020, 0.017, 0.015), Fbm(p * 3.1 + 23.0));
            float3 c = lerp(cloth.rgb, earth * (0.55 + 3.2 * lum), saturate(dirt * _SoakMix.x));
            // blood: drenched round the wound with a torn edge, large stains away from it, spatter everywhere
            float broad = Fbm(p * 6.5), fine = Fbm(p * 21.0 + 5.0);
            float drench = 1.0 - smoothstep(0.75, 1.10, (far + (broad - 0.5) * 0.42 + (fine - 0.5) * 0.10) / max(0.02, _SoakMix.w * _SoakGrow));
            float edge = lerp(_SoakMix.y, _SoakMix.z, saturate(far / 1.3)) + (1.0 - _SoakGrow) * 0.10;
            float way = broad * 0.8 + fine * 0.2;
            float stain = smoothstep(edge - 0.10, edge + 0.05, way) * 0.88;
            float rim = smoothstep(edge - 0.07, edge - 0.02, way) * (1.0 - smoothstep(edge, edge + 0.06, way));    // a stain dries darkest at its edge
            float spots = smoothstep(0.665, 0.70, Noise(p * 62.0 + 9.0)) * 0.85 * smoothstep(1.7, 0.1, far);
            float blood = saturate(max(max(drench, stain), spots));
            // cloth full of blood: the weave still shows, thick blood near the wound is darker and hides it
            float3 red = lerp(_SoakThin.rgb, _SoakThick.rgb, saturate(drench * 0.70 + rim * 0.45 + (fine - 0.45))) * (0.55 + 1.1 * sqrt(max(lum, 0.0)));
            c = lerp(c, red, blood * 0.94);
            return float4(c, cloth.a);
        }

        float4 Wounds(float4 cloth, float3 p)
        {
            float lum = dot(cloth.rgb, float3(0.2126, 0.7152, 0.0722));
            float broad = Fbm(p * _SoakEdge.x), fine = Fbm(p * _SoakEdge.y + 5.0);
            float push = (broad - 0.5) * _SoakEdge.z + (fine - 0.5) * _SoakEdge.w;
            float drop = smoothstep(_SoakSpray.y, _SoakSpray.y + 0.04, Noise(p * _SoakSpray.z + 9.0));
            float blood = 0.0, thick = 0.0, dry = 0.0;
            for (int k = 0; k < (int)_SoakCutCount; k++)
            {
                float r = _SoakCuts[k].w, strength = _SoakWounds[k].x, run = _SoakWounds[k].z;
                if (r <= 0.0005 || strength <= 0.001) continue;
                float3 v = p - _SoakCuts[k].xyz;
                float t = clamp(dot(v, _SoakDown.xyz), 0.0, max(run, 0.0));       // it runs down the cloth, narrower the further
                float q = length(v - _SoakDown.xyz * t) / (r * lerp(1.0, 0.38, run > 0.001 ? t / run : 0.0));
                float at = q + push;
                float wet = 1.0 - smoothstep(0.80, 1.0, at);
                float spots = drop * smoothstep(_SoakSpray.x, 0.9, q);
                float b = max(wet, spots * 0.85) * strength;
                thick = max(thick, (1.0 - smoothstep(0.10, 0.72, at)) * strength);
                float rim = smoothstep(0.74, 0.84, at) * wet * 0.35;                // a stain is darkest at its edge
                thick = max(thick, rim * strength);
                if (b > blood) { blood = b; dry = _SoakWounds[k].y; }
            }
            float3 red = lerp(_SoakThin.rgb, _SoakThick.rgb, saturate(thick * 0.9 + (fine - 0.5) * 0.5));
            red = lerp(red, _SoakDry.rgb, dry) * (0.55 + 1.1 * sqrt(max(lum, 0.0)));
            return float4(lerp(cloth.rgb, red, saturate(blood) * _SoakSpray.w), cloth.a);
        }
        ENDHLSL

        Pass
        {
            Name "Whole"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            V Vert(uint id : SV_VertexID) { V o; o.uv = GetFullScreenTriangleTexCoord(id); o.pos = GetFullScreenTriangleVertexPosition(id, UNITY_RAW_FAR_CLIP_VALUE); return o; }
            float4 Frag(V i) : SV_Target { if (_SoakMix.x < 0.0) return SAMPLE_TEXTURE2D(_SoakBase, sampler_SoakBase, i.uv); return Soak(SAMPLE_TEXTURE2D(_SoakBase, sampler_SoakBase, i.uv), float3(i.uv * 1.7, 0.37), 0.7); }
            ENDHLSL
        }
        Pass
        {
            Name "OnBody"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            struct A { float3 at : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 p : TEXCOORD1; };
            V Vert(A v)
            {
                V o; o.uv = v.uv; o.p = mul(_SoakToMetres, float4(v.at, 1.0)).xyz;
                o.pos = float4(v.uv * 2.0 - 1.0, 0.5, 1.0);
                #if UNITY_UV_STARTS_AT_TOP
                o.pos.y = -o.pos.y;
                #endif
                return o;
            }
            float4 Frag(V i) : SV_Target
            {
                if (_SoakMix.x < 0.0) return Wounds(SAMPLE_TEXTURE2D(_SoakBase, sampler_SoakBase, i.uv), i.p);
                float far = 9.0;
                for (int k = 0; k < (int)_SoakCutCount; k++) far = min(far, distance(i.p, _SoakCuts[k].xyz) - _SoakCuts[k].w);
                return Soak(SAMPLE_TEXTURE2D(_SoakBase, sampler_SoakBase, i.uv), i.p, max(far, 0.0));
            }
            ENDHLSL
        }
    }
}
