// Lead Rush II native presenter, step 1 (once per rendered frame): what moves near each tile of 16 x 16 motion pixels.
// Pass 0 (TILE): Aux -> fastest mover, nearest surface, own gun. Pass 1 (NEIGHBOUR): the fastest mover and the gun of 3 x 3 tiles.
#define TILE 16
cbuffer C : register(b0) { uint2 AuxPixels; uint2 Tiles; float Aspect; };
Texture2D<float4> InA : register(t0);
Texture2D<float4> InB : register(t1);
Texture2D<float4> InC : register(t2);
RWTexture2D<float4> OutFast : register(u0); // xy motion, z inverse depth, w found
RWTexture2D<float4> OutNear : register(u1); // xy motion, z inverse depth, w found
RWTexture2D<float4> OutGun : register(u2);  // xy motion of the own gun, z share of the tile

#ifdef NEIGHBOUR
[numthreads(8, 8, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
    if (any(id.xy >= Tiles)) return;
    float4 fast = 0, gun = 0;
    float best = -1, bestGun = 0;
    for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
        {
            int2 t = clamp((int2)id.xy + int2(x, y), 0, (int2)Tiles - 1);
            float4 a = InA[t];
            float s = dot(a.xy * float2(Aspect, 1), a.xy * float2(Aspect, 1));
            if (a.w > 0 && s > best) { best = s; fast = a; }
            float4 g = InC[t];
            if (g.z > bestGun) { bestGun = g.z; gun = g; }
        }
    OutFast[id.xy] = fast;
    OutNear[id.xy] = InB[id.xy];
    OutGun[id.xy] = gun;
}
#else
[numthreads(8, 8, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
    if (any(id.xy >= Tiles)) return;
    float4 fast = 0, near = 0; float2 gun = 0;
    float best = -1, nearest = -1; float gunCount = 0, count = 0;
    for (uint y = 0; y < TILE; y += 2)
        for (uint x = 0; x < TILE; x += 2)
        {
            uint2 p = id.xy * TILE + uint2(x + ((y >> 1) & 1), y);
            if (any(p >= AuxPixels)) continue;
            float4 a = InA[p];
            count++;
            if (a.w > 0.5) { gun += a.xy; gunCount++; continue; }
            float s = dot(a.xy * float2(Aspect, 1), a.xy * float2(Aspect, 1));
            if (s > best) { best = s; fast = float4(a.xyz, 1); }
            if (a.z > nearest) { nearest = a.z; near = float4(a.xyz, 1); }
        }
    OutFast[id.xy] = fast;
    OutNear[id.xy] = near;
    OutGun[id.xy] = float4(gunCount > 0 ? gun / gunCount : 0, gunCount / max(count, 1), 0);
}
#endif
