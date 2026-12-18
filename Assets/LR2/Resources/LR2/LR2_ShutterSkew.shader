// B290: the rolling shutter of a body camera (LR2ShutterSkew). The sensor reads its rows one after the other, top first, so a
// turning camera shows every row a little later than the one above: upright things lean, and a shaking camera bends them.
// One read of the finished picture at a shifted place. The middle of the picture (where the sight is) is never moved.
Shader "Hidden/LR2/ShutterSkew"
{
    HLSLINCLUDE

    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

    struct Attributes
    {
        uint vertexID : SV_VertexID;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };

    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float2 texcoord   : TEXCOORD0;
        UNITY_VERTEX_OUTPUT_STEREO
    };

    Varyings Vertex(Attributes input)
    {
        Varyings output;
        UNITY_SETUP_INSTANCE_ID(input);
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
        output.positionCS = GetFullScreenTriangleVertexPosition(input.vertexID);
        output.texcoord = GetFullScreenTriangleTexCoord(input.vertexID);
        return output;
    }

    TEXTURE2D_X(_SourceTexture);
    float4 _SrcSize;    // the source picture's own viewport: w, h, 1/w, 1/h
    float4 _SrcScale;   // viewport size / texture size
    float4 _Skew;       // x: lean (share of the width between the top and the bottom row), y: squash (share of the height),
                        // z: bend (share of the width), w: place in the bend (radians)
    float _Fit;         // the picture is drawn this much larger, so no row reaches past the edge
    float _TopIsZero;   // 1 when texcoord.y = 0 is the top row

    float4 Fragment(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        float2 c = (input.texcoord - 0.5) * _Fit;          // from the middle of the picture
        float up = _TopIsZero > 0.5 ? -c.y : c.y;          // +0.5 is the top row, which is read first
        // a row above the middle was read before the frame's own moment: the picture had not turned so far yet
        float x = c.x - _Skew.x * up;
        x -= _Skew.z * (sin(up * 3.8 + _Skew.w) - sin(_Skew.w));
        float y = c.y * (1.0 + _Skew.y);
        float2 uv = clamp(float2(x, y) + 0.5, _SrcSize.zw * 0.5, 1.0 - _SrcSize.zw * 0.5);
        return SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, s_linear_clamp_sampler, uv * _SrcScale.xy, 0);
    }

    ENDHLSL

    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
        ENDHLSL }
    }
    Fallback Off
}
