#ifndef LR2_GRAPH_NORMAL_INCLUDED
#define LR2_GRAPH_NORMAL_INCLUDED

// The normal a ported graph paints, with HDRP's rule for the back of double sided surfaces (_DoubleSidedConstants: what becomes of the
// tangent frame there).
float3 LR2GraphNormal(Varyings v, SurfaceDescription d, bool isFrontFace, out float3 meshNormal)
{
    meshNormal = normalize(v.normalWS);
    float2 flip = 1.0;
#if defined(_DOUBLESIDED_ON)
    if (!isFrontFace) flip = _DoubleSidedConstants.yz;
#endif
    float3 N = meshNormal * flip.y;
#if defined(_NORMAL_DROPOFF_TS)
    float3 T = v.tangentWS.xyz;
    float3 B = cross(meshNormal, T) * ((v.tangentWS.w > 0.0 ? 1.0 : -1.0) * GetOddNegativeScale()) * flip.x;
    float3 n = normalize(d.NormalTS.x * T + d.NormalTS.y * B + d.NormalTS.z * N);
#elif defined(_NORMAL_DROPOFF_OS)
    float3 n = normalize(TransformObjectToWorldNormal(d.NormalOS)) * flip.y;
#elif defined(_NORMAL_DROPOFF_WS)
    float3 n = normalize(d.NormalWS) * flip.y;
#else
    float3 n = N;
#endif
    meshNormal = N;
    return n;
}

#endif
