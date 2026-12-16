// LR2 B234: the aiming mark of a reflex sight (red dot, holographic sight), drawn by formula on the sight's window quad.
// The old mark was a texture on the quad, multiplied by an HDR colour of 4.5: about 34 px across at 1080p with a soft edge,
// a white centre after tone mapping, and a grey haze over the whole quad where the texture was not fully transparent.
// Here the size is set in screen pixels (a share of the screen height), the edge is one pixel of anti-aliasing, and
// everything outside the mark has alpha 0, so the window stays clear.
// The colour is written straight into HDRP's pre-exposed colour buffer, so the mark has the same brightness on screen in
// a dark room and in sunlight, as an auto-brightness sight does.
// Grain (user 12-15: "the red stuff is too perfect, doesn't have that realistic grain or roughness"): the mark has a
// grain that stays on the mark, and an uneven edge. On a holographic sight the grain also slides a little when the eye
// moves off the sight axis, as laser speckle does.
// Holds its brightness in motion (user 12-15 ~18:39: "the holo tec red sight is too faint"): the mark writes its own motion
// vector. Without one, temporal anti-aliasing follows the wall behind the glass and blends the thin ring with it, so the mark
// lost about half of its light while the player moved or fired. The mark stands still on screen while the eye is behind the
// sight, so its motion is zero.
// The glass of the sight is not drawn here: it is a pane cut to the sight's opening, with the LR2/SightGlass shader.
// Real size (user 12-15: "it was thinner. should be thinner. look at some real life sights and replicate that"): with
// _RingMoa the ring has a real angle (a holographic sight's ring is 68 minutes of angle across), so it covers the same part
// of the world at every field of view, and four short ticks stand on it at 12, 3, 6 and 9 o'clock, turning with the sight.
Shader "LR2/ReflexDot"
{
    Properties
    {
        [HDR] _Color ("Mark colour", Color) = (1.7, 0.06, 0.03, 1)
        _DotRadius ("Dot radius (share of screen height)", Float) = 0.0021
        _MinRadiusPx ("Smallest dot radius (px)", Float) = 1.5
        _RingRadius ("Ring radius (share of screen height, 0 = no ring)", Float) = 0
        _RingWidth ("Ring line width (share of screen height)", Float) = 0.0012
        _RingMoa ("Ring diameter in minutes of angle (0 = use the ring radius above)", Float) = 0
        _TickLength ("Length of the four ticks on the ring (share of the ring radius, 0 = none)", Float) = 0
        _Glow ("Soft glow around the dot and the ring (0 = none)", Range(0, 1)) = 0
        _GlowWidth ("Glow falloff length (share of screen height)", Float) = 0.003
        _Opacity ("How much the mark hides what is behind it (1 = all of it)", Range(0, 1)) = 0.9
        _Grain ("Grain in the mark (0 = none)", Range(0, 1)) = 0
        _GrainSize ("Grain size (px)", Float) = 1.6
        _GrainShimmer ("Grain slides this many grains per radian the eye is off the sight axis (0 = fixed)", Float) = 0
        _EdgeRough ("Uneven edge of the mark (px)", Float) = 0
        _CenterUV ("Centre of the window in UV", Vector) = (0.5, 0.5, 0, 0)
        _CenterOS ("Centre of the window in object space", Vector) = (0, 0, 0, 0)
        _NormalOS ("Window normal in object space", Vector) = (0, 0, 1, 0)
        _AxisFade ("Mark fades when the eye is off the sight axis: x = full below (deg), y = gone above (deg)", Vector) = (8, 14, 0, 0)
        _LR2After ("The mark is drawn behind the upscaler (LR2SightMarks)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent+20" "IgnoreProjector"="True" "PreviewType"="Plane" }

        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_instancing

        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
        #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float _DotRadius;
            float _MinRadiusPx;
            float _RingRadius;
            float _RingWidth;
            float _RingMoa;
            float _TickLength;
            float _Glow;
            float _GlowWidth;
            float _Opacity;
            float _Grain;
            float _GrainSize;
            float _GrainShimmer;
            float _EdgeRough;
            float4 _CenterUV;
            float4 _CenterOS;
            float4 _NormalOS;
            float4 _AxisFade;
            float _LR2After;
        CBUFFER_END

        float4 _LR2MarkSize;   // the full picture behind the upscaler: width, height, and one over them (LR2SightMarks)

        struct Attributes
        {
            float3 positionOS : POSITION;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float axis : TEXCOORD1;
            float2 shimmer : TEXCOORD2;
        };

        float Hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        // Smooth noise, 0..1, one cell per unit.
        float VNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = Hash21(i);
            float b = Hash21(i + float2(1.0, 0.0));
            float c = Hash21(i + float2(0.0, 1.0));
            float d = Hash21(i + float2(1.0, 1.0));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        Varyings Vert(Attributes input)
        {
            Varyings o;
            UNITY_SETUP_INSTANCE_ID(input);
            float3 positionRWS = TransformObjectToWorld(input.positionOS);
            o.positionCS = TransformWorldToHClip(positionRWS);
            o.uv = input.uv;

            // A reflex sight shows its mark only to an eye near the sight axis. Positions are camera-relative in HDRP,
            // so the direction from the eye to the window centre is the centre itself.
            float3 centreRWS = TransformObjectToWorld(_CenterOS.xyz);
            float3 normalWS = normalize(TransformObjectToWorldDir(_NormalOS.xyz));
            float3 toCentre = centreRWS / max(length(centreRWS), 1e-5);
            float cosAxis = abs(dot(toCentre, normalWS));
            float offAxisDeg = degrees(acos(saturate(cosAxis)));
            o.axis = 1.0 - smoothstep(_AxisFade.x, max(_AxisFade.y, _AxisFade.x + 0.01), offAxisDeg);

            // How far the eye is off the sight axis, along two directions in the window (radians for small angles).
            float3 side = normalize(cross(normalWS, abs(normalWS.y) < 0.9 ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0)));
            float3 up = cross(normalWS, side);
            o.shimmer = float2(dot(toCentre, side), dot(toCentre, up)) * _GrainShimmer;
            return o;
        }

        // The mark at a point of the window: rgb = light it adds (without the colour), a = how much it hides of what is behind it.
        float2 Mark(Varyings i, float h)
        {
            // Distance from the window centre in screen pixels: invert the matrix of UV change per pixel, so the mark is
            // round and of a fixed pixel size however the quad is scaled, stretched or turned.
            float2 d = i.uv - _CenterUV.xy;
            float2 ux = ddx(i.uv);
            float2 uy = ddy(i.uv);
            float det = ux.x * uy.y - uy.x * ux.y;
            if (abs(det) < 1e-14) return float2(0.0, 0.0);
            float2 px = float2(uy.y * d.x - uy.x * d.y, ux.x * d.y - ux.y * d.x) / det;
            float dist = length(px);

            // Uneven edge: the distance is moved in and out by up to _EdgeRough px, in lumps about 2.5 px long.
            if (_EdgeRough > 0.0)
                dist += (VNoise(px * 0.4 + i.shimmer * 0.37 + 11.3) - 0.5) * 2.0 * _EdgeRough;

            float r = max(_DotRadius * h, _MinRadiusPx);
            float a = saturate(r - dist + 0.5);
            // Ring radius in px: a share of the screen height, or a real angle through the camera's projection
            // (element 1,1 of the projection matrix is 1 / tan(half the vertical field of view)).
            float ringPx = _RingRadius * h;
            if (_RingMoa > 0.0)
                ringPx = tan(radians(_RingMoa / 120.0)) * abs(UNITY_MATRIX_P._m11) * 0.5 * h;
            float halfWidth = 0.5 * max(_RingWidth * h, 1.0);
            float lineEdge = 1e5;   // px from the nearest ring or tick line, for the glow
            if (ringPx > 0.0)
            {
                lineEdge = max(abs(dist - ringPx) - halfWidth, 0.0);
                a = max(a, saturate(halfWidth - abs(dist - ringPx) + 0.5));
                if (_TickLength > 0.0)
                {
                    // The window's own right and up on screen, so the ticks turn with the sight when the gun rolls.
                    float2 uDir = normalize(float2(uy.y, -ux.y) / det);
                    float2 vDir = normalize(float2(-uy.x, ux.x) / det);
                    float2 t = abs(float2(dot(px, uDir), dot(px, vDir)));
                    float tickEnd = ringPx + _TickLength * ringPx;
                    // one tick along each axis: thin across, from the ring outward
                    float across = min(t.x, t.y);
                    float along = max(t.x, t.y);
                    float tick = saturate(halfWidth - across + 0.5) * saturate(min(along - ringPx, tickEnd - along) + 0.5);
                    a = max(a, tick);
                    float tickEdge = max(max(across - halfWidth, max(ringPx - along, along - tickEnd)), 0.0);
                    lineEdge = min(lineEdge, tickEdge);
                }
            }
            // The glow adds light around the mark and hides nothing. The mark itself hides _Opacity of what is behind
            // it, so a target under the dot or the ring can still be made out (user 12-15: visible, but not opaque).
            float light = a;
            if (_Glow > 0.0)
            {
                float edge = min(max(dist - r, 0.0), lineEdge);
                light = max(a, _Glow * exp(-edge / max(_GlowWidth * h, 0.5)));
            }

            // Grain: brighter and darker grains of _GrainSize px, fixed to the mark (they move with it on screen).
            if (_Grain > 0.0)
            {
                float2 gp = px / max(_GrainSize, 0.5) + i.shimmer;
                float g = VNoise(gp) * 0.6 + VNoise(gp * 2.17 + 5.3) * 0.4;
                float grain = lerp(1.0, 0.2 + 1.6 * g, _Grain);
                light *= grain;
                a *= min(grain, 1.0);
            }
            return float2(light, a) * (i.axis * _Color.a);
        }
        ENDHLSL

        Pass
        {
            Name "Mark"
            Tags { "LightMode" = "ForwardOnly" }
            Blend 0 One OneMinusSrcAlpha
            Blend 1 SrcAlpha OneMinusSrcAlpha            // target 1 = HDRP's motion vectors of transparent objects
            ColorMask [_ColorMaskTransparentVelOne] 1    // HDRP opens it only when the camera writes transparent motion
            ColorMask [_ColorMaskTransparentVelTwo] 2
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Frag(Varyings i, out float4 motion : SV_Target1) : SV_Target0
            {
                motion = float4(0.0, 0.0, 0.0, 0.0);
                clip(0.5 - _LR2After);
                float2 mark = Mark(i, _ScreenSize.y);
                motion.a = mark.x > 0.1 ? 1.0 : 0.0;
                return float4(_Color.rgb * mark.x, mark.y * _Opacity);
            }
            ENDHLSL
        }

        // B267: the mark at the full resolution of the display, behind the upscaler and the motion blur (LR2SightMarks draws it; HDRP
        // never does). The depth of the scene is the one before the upscaler.
        Pass
        {
            Name "MarkAfter"
            Tags { "LightMode" = "LR2MarkAfter" }
            Blend One OneMinusSrcAlpha
            ColorMask RGB
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment AfterFrag

            float4 AfterFrag(Varyings i) : SV_Target0
            {
                float scene = LinearEyeDepth(SampleCameraDepth(i.positionCS.xy * _LR2MarkSize.zw), _ZBufferParams);
                clip(scene - i.positionCS.w + 0.004);
                float2 mark = Mark(i, _LR2MarkSize.y);
                return float4(_Color.rgb * mark.x, mark.y * _Opacity);
            }
            ENDHLSL
        }

        // B262: where the mark is, for the presenter's frame warp (LR2FramePresenter draws this pass; HDRP never does).
        // The mark goes with the gun when the finished picture is turned to the newest mouse position.
        Pass
        {
            Name "DotMask"
            Tags { "LightMode" = "LR2DotMask" }
            Blend Off
            ColorMask A
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex MaskVert
            #pragma fragment MaskFrag

            float4 _LR2Lens;   // HDRP's lens distortion, as in LR2_Present.shader
            float4 _LR2Size;   // the presenter's picture

            Varyings MaskVert(Attributes input)
            {
                Varyings o = Vert(input);
                UNITY_SETUP_INSTANCE_ID(input);
                float4 p = mul(UNITY_MATRIX_UNJITTERED_VP, float4(TransformObjectToWorld(input.positionOS), 1.0));
                if (_LR2Lens.w != 0.0 && p.w > 0.001)
                {
                    float2 uv = p.xy / p.w * 0.5;
                    float r = max(length(uv), 1e-5);
                    float k = _LR2Lens.w > 0.0 ? atan(r * _LR2Lens.y) / (_LR2Lens.x * r) : tan(r / _LR2Lens.x) / (_LR2Lens.y * r);
                    p.xy = uv * k / _LR2Lens.z * 2.0 * p.w;
                }
                o.positionCS = p;
                return o;
            }

            float4 MaskFrag(Varyings i) : SV_Target0
            {
                clip(Mark(i, _LR2Size.y).x - 0.1);
                return 2.0 / 3.0;      // the presenter's number for a mark (1 = gun)
            }
            ENDHLSL
        }
    }
    Fallback Off
}
