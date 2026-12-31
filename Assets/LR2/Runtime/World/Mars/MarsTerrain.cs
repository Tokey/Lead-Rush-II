using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Mars
{
    /// <summary>The ground of the pit (with collider), the apron out to the horizon and the layered canyon walls round the field.</summary>
    public static class MarsTerrain
    {
        private const float EdgeX = 50f, EdgeZ = 48f;

        public static void Build(MarsContext c)
        {
            var home = MarsContext.Child(c.Structures, "Terrain");
            BuildGround(c, home);
            BuildApron(c);
            BuildCanyon(c);
            MarsHorizon.Build(c);
        }

        private static void BuildGround(MarsContext c, Transform home)
        {
            const int nx = 144, nz = 138;
            var v = new Vector3[(nx + 1) * (nz + 1)];
            var n = new Vector3[v.Length];
            var tri = new int[nx * nz * 6];
            float dx = 2f * EdgeX / nx, dz = 2f * EdgeZ / nz;
            for (int iz = 0; iz <= nz; iz++)
                for (int ix = 0; ix <= nx; ix++)
                {
                    float x = -EdgeX + ix * dx, z = -EdgeZ + iz * dz;
                    int i = iz * (nx + 1) + ix;
                    v[i] = new Vector3(x, MarsPlan.GroundY(x, z), z);
                    n[i] = new Vector3(MarsPlan.GroundY(x - 0.4f, z) - MarsPlan.GroundY(x + 0.4f, z), 0.8f,
                        MarsPlan.GroundY(x, z - 0.4f) - MarsPlan.GroundY(x, z + 0.4f)).normalized;
                }
            int k = 0;
            for (int iz = 0; iz < nz; iz++)
                for (int ix = 0; ix < nx; ix++)
                {
                    int a = iz * (nx + 1) + ix, b = a + 1, cc = a + nx + 1, d = cc + 1;
                    tri[k++] = a; tri[k++] = cc; tri[k++] = b;
                    tri[k++] = b; tri[k++] = cc; tri[k++] = d;
                }
            var mesh = new Mesh { name = "MarsPlayGround" };
            mesh.vertices = v;
            mesh.normals = n;
            mesh.triangles = tri;
            var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++) uv[i] = new Vector2(v[i].x, v[i].z);
            mesh.uv = uv;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            c.MergedMeshes.Add(mesh);

            var go = new GameObject("MarsGround");
            go.transform.SetParent(home, false);
            go.layer = LR2Layers.Default;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            c.Later(go.AddComponent<MeshRenderer>(), MarsMat.Regolith);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Dirt;
        }

        /// <summary>Dunes and flats from the edge of the field to 700 m.</summary>
        private static void BuildApron(MarsContext c)
        {
            const int seg = 96, rings = 16;
            var s = new MarsShape();
            Vector3 At(int i, int r)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                // the inner ring is the rectangle of the ground mesh
                float inner = Mathf.Min(EdgeX / Mathf.Max(0.001f, Mathf.Abs(d.x)), EdgeZ / Mathf.Max(0.001f, Mathf.Abs(d.z)));
                float t = r / (float)rings;
                float dist = Mathf.Lerp(inner, 720f, t * t);
                Vector3 p = d * dist;
                float near = MarsPlan.GroundY(p.x, p.z);
                float far = 1f + MarsRocks.Noise3(p * 0.021f) * 7f + MarsRocks.Noise3(p * 0.007f) * 14f;
                p.y = r == 0 ? near - 0.02f : Mathf.Lerp(Mathf.Min(near, 7f), far, Mathf.Clamp01((dist - 60f) / 90f));
                return p;
            }
            for (int r = 0; r < rings; r++)
                for (int i = 0; i < seg; i++)
                    s.Face(MarsMat.Regolith, At(i, r), At(i + 1, r), At(i + 1, r + 1), At(i, r + 1), Vector3.up);
            s.FlushTo(c, 2);
        }

        /// <summary>Talus, fans and the lower beds stop feet and bullets exactly where they are seen.</summary>
        private static void WallCollider(MarsContext c, List<Vector3> quads)
        {
            var tri = new List<int>(quads.Count * 3);
            for (int q = 0; q < quads.Count; q += 4)
                for (int side = 0; side < 2; side++)      // both windings: the faces are not all wound one way
                {
                    tri.Add(q); tri.Add(q + 1 + side); tri.Add(q + 2 - side);
                    if (quads[q + 2] == quads[q + 3]) continue;
                    tri.Add(q); tri.Add(q + 2 + side); tri.Add(q + 3 - side);
                }
            var mesh = new Mesh { name = "MarsWallHit", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(quads);
            mesh.SetTriangles(tri, 0);
            c.MergedMeshes.Add(mesh);
            var go = new GameObject("MarsWallHit");
            go.transform.SetParent(c.Structures, false);
            go.layer = LR2Layers.Default;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Concrete;
        }

        /// <summary>Beds of rock from the floor up: thickness, how far they stand out, what stone.</summary>
        private static readonly (float thick, float out_, MarsMat mat)[] Beds =
        {
            (2.2f, 0.0f, MarsMat.RockRust), (0.8f, -0.7f, MarsMat.Basalt), (1.8f, 0.5f, MarsMat.RockTan), (0.5f, -0.2f, MarsMat.RockPale),
            (2.6f, 0.9f, MarsMat.RockTan), (1.1f, 0.2f, MarsMat.RockRust), (0.7f, -0.6f, MarsMat.Basalt), (3.0f, 0.8f, MarsMat.RockTan),
            (0.9f, 0.3f, MarsMat.RockPale), (2.4f, 1.0f, MarsMat.RockRust), (1.4f, 0.1f, MarsMat.RockTan), (3.2f, 1.1f, MarsMat.RockTan),
            (0.8f, -0.4f, MarsMat.Basalt), (4.0f, 0.9f, MarsMat.RockRust), (5.0f, 1.2f, MarsMat.RockTan), (8.0f, 1.5f, MarsMat.RockRust),
        };

        /// <summary>
        /// A layered wall along a path. <paramref name="away"/> points from the viewer into the rock; each bed leans back by
        /// <paramref name="lean"/> per metre of height; its ledge and the top plateau are dusty.
        /// </summary>
        public static void Strata(MarsShape s, Vector3[] foot, Vector3[] away, float[] height, float lean, float rough, float bedScale, float cap, bool closed,
            List<Vector3> hit = null)
        {
            // the canyon (scale 1): beds thicken, thin and dip along the wall, stone changes by stretch, buttresses step forward
            bool near = bedScale <= 1f;
            float Swell(int i) => near ? 1f + MarsRocks.Noise3(foot[i] * 0.045f) * 0.55f : 1f;
            float Dip(int i) => near ? MarsRocks.Noise3(foot[i] * 0.028f + Vector3.one * 7f) * 3.4f : 0f;
            int cols = foot.Length, spans = closed ? cols : cols - 1;
            float Depth(int i, float y, float stand)
            {
                Vector3 p = foot[i] + Vector3.up * y;
                float gully = 1f - Mathf.Abs(MarsRocks.Noise3(new Vector3(p.x, y * 0.12f, p.z) * (0.16f / bedScale)));
                gully = Mathf.Pow(Mathf.Clamp01(gully), 6f);
                float crack = near ? Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(MarsRocks.Noise3(new Vector3(foot[i].x, y * 0.025f, foot[i].z) * 0.55f)) * 3f), 2f) * 1.3f : 0f;
                float butt = near ? Mathf.Max(0f, MarsRocks.Noise3(foot[i] * 0.075f + Vector3.one * 3f)) * 4.5f * Mathf.Clamp01((y - 2f) / 5f) : 0f;
                return y * lean - stand * bedScale + crack - butt + gully * 2.6f * rough * Mathf.Clamp01(y / 4f)
                    + MarsRocks.Noise3(p * (0.23f / bedScale)) * 2.2f * rough + MarsRocks.Noise3(p * (0.8f / bedScale)) * 0.7f * rough;
            }
            Vector3 P(int i, float y, float stand)
            {
                if (near && y > 0.01f) y = Mathf.Max(y * 0.4f, y * Swell(i) + Dip(i) * Mathf.Clamp01(y / 4f));
                float yy = Mathf.Min(y, height[i]);
                Vector3 p = foot[i] + away[i] * Depth(i, yy, stand) + Vector3.up * yy;
                if (yy < height[i]) p.y += MarsRocks.Noise3(foot[i] * 0.11f + Vector3.up * y) * 0.45f * bedScale;
                return p;
            }
            float low = 0f;
            for (int b = 0; b < Beds.Length; b++)
            {
                var bed = Beds[b];
                float high = low + bed.thick * bedScale;
                float nextStand = b + 1 < Beds.Length ? Beds[b + 1].out_ : 0f;
                int rows = bed.thick > 1.5f ? 3 : 1;
                for (int j = 0; j < spans; j++)
                {
                    int i = j, i2 = (j + 1) % cols;
                    if (low >= height[i] && low >= height[i2]) continue;
                    Vector3 face = -(away[i] + away[i2]);
                    var stone = bed.mat;
                    if (near && stone != MarsMat.Basalt)
                    {
                        float sector = MarsRocks.Noise3(foot[i] * 0.033f + new Vector3(0f, b * 0.21f, 0f));
                        if (sector > 0.22f) stone = MarsMat.RockRust;
                        else if (sector < -0.3f) stone = b % 3 == 0 ? MarsMat.RockPale : MarsMat.RockTan;
                        else if (sector < -0.22f) stone = MarsMat.RegolithDark;
                    }
                    for (int r = 0; r < rows; r++)
                    {
                        float y0 = Mathf.Lerp(low, high, r / (float)rows), y1 = Mathf.Lerp(low, high, (r + 1) / (float)rows);
                        Vector3 q0 = P(i, y0, bed.out_), q1 = P(i2, y0, bed.out_), q2 = P(i2, y1, bed.out_), q3 = P(i, y1, bed.out_);
                        s.Face(stone, q0, q1, q2, q3, face);
                        if (hit != null && low < 6f) { hit.Add(q0); hit.Add(q1); hit.Add(q2); hit.Add(q3); }
                    }
                    if (high < height[i] || high < height[i2])
                        s.Face(nextStand < bed.out_ && near ? MarsMat.Regolith : stone, P(i, high, bed.out_), P(i2, high, bed.out_), P(i2, high, nextStand), P(i, high, nextStand),
                            Vector3.up + face * 0.2f);
                    if (high >= height[i] && high >= height[i2] && cap > 0f)
                    {
                        Vector3 a = P(i, high, bed.out_), bb = P(i2, high, bed.out_);
                        s.Face(MarsMat.Regolith, a, bb, bb + away[i2] * cap - Vector3.up * cap * 0.2f, a + away[i] * cap - Vector3.up * cap * 0.2f, Vector3.up);
                        s.Face(MarsMat.RockRust, a + away[i] * cap - Vector3.up * cap * 0.2f, bb + away[i2] * cap - Vector3.up * cap * 0.2f,
                            bb + away[i2] * cap * 1.6f - Vector3.up * (bb.y + 2f), a + away[i] * cap * 1.6f - Vector3.up * (a.y + 2f), away[i]);
                    }
                }
                low = high;
            }
        }

        /// <summary>The walls: a rounded rectangle just outside the play clip, with notches that open on the far country.</summary>
        private static void BuildCanyon(MarsContext c)
        {
            const float hx = 43.6f, hz = 41.6f, corner = 9f;
            var foot = new List<Vector3>();
            var away = new List<Vector3>();
            void Arc(float cx, float cz, float from, float to, float radius)
            {
                for (int i = 0; i < 12; i++)
                {
                    float a = Mathf.Lerp(from, to, i / 12f) * Mathf.Deg2Rad;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    foot.Add(new Vector3(cx, 0f, cz) + d * radius);
                    away.Add(d);
                }
            }
            void Line(Vector3 a, Vector3 b, Vector3 outward)
            {
                int n = Mathf.CeilToInt(Vector3.Distance(a, b) / 1.25f);
                for (int i = 0; i < n; i++) { foot.Add(Vector3.Lerp(a, b, i / (float)n)); away.Add(outward); }
            }
            Line(new Vector3(hx, 0f, -hz + corner), new Vector3(hx, 0f, hz - corner), Vector3.right);
            Arc(hx - corner, hz - corner, 0f, 90f, corner);
            Line(new Vector3(hx - corner, 0f, hz), new Vector3(-hx + corner, 0f, hz), Vector3.forward);
            Arc(-hx + corner, hz - corner, 90f, 180f, corner);
            Line(new Vector3(-hx, 0f, hz - corner), new Vector3(-hx, 0f, -hz + corner), Vector3.left);
            Arc(-hx + corner, -hz + corner, 180f, 270f, corner);
            Line(new Vector3(-hx + corner, 0f, -hz), new Vector3(hx - corner, 0f, -hz), Vector3.back);
            Arc(hx - corner, -hz + corner, 270f, 360f, corner);

            // notches: where, half width, height left
            var notches = new (Vector2 at, float half, float left)[]
            {
                (new Vector2(-44f, -12f), 13f, 2.4f), (new Vector2(-10f, 42f), 9f, 4.5f),
                (new Vector2(44f, 22f), 10f, 3.6f), (new Vector2(20f, -42f), 8f, 5f),
            };
            var height = new float[foot.Count];
            for (int i = 0; i < foot.Count; i++)
            {
                Vector3 p = foot[i];
                float h = 13f + MarsRocks.Noise3(p * 0.055f) * 9f + MarsRocks.Noise3(p * 0.17f) * 3f;
                float swing = MarsRocks.Noise3(p * 0.031f + Vector3.one * 19f);   // a few much higher and lower stretches
                h += Mathf.Sign(swing) * swing * swing * 38f;
                foreach (var nt in notches)
                {
                    float d = Vector2.Distance(new Vector2(p.x, p.z), nt.at);
                    h = Mathf.Lerp(nt.left, h, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(nt.half * 0.45f, nt.half * 1.4f, d)));
                }
                // stepped, not ramped: where the crest drops at a notch, the caps would else be great tilted sheets
                height[i] = Mathf.Max(2.2f, Mathf.Round(h / 2.4f) * 2.4f);
                float g = MarsPlan.GroundY(p.x, p.z);
                foot[i] = new Vector3(p.x, Mathf.Min(g, 2.5f) - 1.2f, p.z) + away[i] * 0.6f;
                height[i] += 1.2f + Mathf.Max(-0.5f, MarsRocks.Noise3(p * 0.33f + Vector3.one * 41f) * 1.8f);
            }

            // eight pieces, so that what is behind the eye is not drawn
            int piece = foot.Count / 8 + 1;
            var hit = new List<Vector3>(8000);
            for (int from = 0; from < foot.Count; from += piece)
            {
                int n = Mathf.Min(piece + 1, foot.Count - from + 1);
                var f = new Vector3[n];
                var w = new Vector3[n];
                var h = new float[n];
                for (int i = 0; i < n; i++) { int k = (from + i) % foot.Count; f[i] = foot[k]; w[i] = away[k]; h[i] = height[k]; }
                var s = new MarsShape();
                Strata(s, f, w, h, 0.28f, 1f, 1f, 7f, false, hit);
                s.Smooth(34f);
                s.FlushTo(c, 1);
            }

            // talus: a skirt of dust and broken rock at the foot
            var rng = c.Rng("talus");

            // broken blocks along the crest; where it falls away at a notch, a heap of them over the sloping top
            var crest = new MarsShape();
            float Roll() => (float)rng.NextDouble();
            void Stone(Vector3 at, float r, float flat) =>
                MarsRocks.Add(crest, r > 1.1f ? 2 : 1, rng.Next(9), at, new Vector3(r, r * flat, r * (0.6f + Roll() * 0.6f)),
                    Quaternion.Euler(rng.Next(36) - 18, rng.Next(360), rng.Next(36) - 18), rng.Next(4) == 0 ? MarsMat.RockRust : rng.Next(7) == 0 ? MarsMat.Basalt : MarsMat.RockTan);
            // where the crest falls away at a notch: a heap of them over the sloping top
            for (int i = 0; i < foot.Count; i++)
            {
                int next = (i + 1) % foot.Count;
                if (Mathf.Abs(height[i] - height[next]) <= 1f) continue;
                for (int k = 0; k < 3; k++)
                {
                    float top = Mathf.Lerp(height[i], height[next], Roll()), back = k * 1.9f + Roll();
                    Stone(foot[i] + away[i] * (top * 0.28f + back) + Vector3.up * (top - 0.2f - back * 0.18f), 0.5f + Roll() * Roll() * 2.4f, 0.45f + Roll() * 0.4f);
                }
            }
            // elsewhere in groups: one big broken block with its pieces about it, long bare stretches between
            for (int i = 0; i < foot.Count; i += 3 + rng.Next(11))
            {
                if (MarsRocks.Noise3(foot[i] * 0.07f + Vector3.one * 53f) < -0.05f) continue;
                float big = 0.8f + Roll() * Roll() * 2.8f, back = Roll() * 2.5f, top = height[i];
                Vector3 at = foot[i] + away[i] * (top * 0.28f + back + big * 0.3f) + Vector3.up * (top - 0.35f - back * 0.18f);
                Stone(at, big, 0.4f + Roll() * 0.75f);
                Vector3 along = Vector3.Cross(Vector3.up, away[i]);
                for (int k = rng.Next(6); k > 0; k--)
                {
                    float r = 0.2f + Roll() * Roll() * big * 0.55f;
                    Stone(at + along * ((Roll() - 0.5f) * big * 5f) + away[i] * (Roll() - 0.35f) * 1.5f + Vector3.up * (r * 0.3f - big * 0.15f), r, 0.55f + Roll() * 0.35f);
                }
            }
            crest.Smooth(22f);
            crest.FlushTo(c, 1);
            var skirt = new MarsShape[8];
            for (int i = 0; i < 8; i++) skirt[i] = new MarsShape();
            for (int i = 0; i < foot.Count; i++)
            {
                int j = (i + 1) % foot.Count;
                var s = skirt[i / piece % 8];
                Vector3 In(int k)
                {
                    Vector3 p = foot[k] - away[k] * (2.4f + MarsRocks.Noise3(foot[k] * 0.3f) * 1.2f);
                    p.y = MarsPlan.GroundY(p.x, p.z) - 0.06f;
                    return p;
                }
                Vector3 Up(int k) => foot[k] + away[k] * 0.8f + Vector3.up * (2.4f + MarsRocks.Noise3(foot[k] * 0.21f));
                s.Face(MarsMat.Regolith, In(i), In(j), Up(j), Up(i), Vector3.up - away[i]);
                hit.Add(In(i)); hit.Add(In(j)); hit.Add(Up(j)); hit.Add(Up(i));
                // long fans of dark sand and rubble run out from the foot here and there
                if (MarsRocks.Noise3(foot[i] * 0.09f + Vector3.one * 31f) > 0.25f && i % 3 == 0)
                {
                    Vector3 top = foot[i] + away[i] * 0.7f + Vector3.up * (4.5f + (float)rng.NextDouble() * 3f);
                    Vector3 l = In(i) - away[i] * 0.7f, r2 = In((i + 3) % foot.Count) - away[i] * 0.7f;
                    l.y = MarsPlan.GroundY(l.x, l.z) - 0.04f; r2.y = MarsPlan.GroundY(r2.x, r2.z) - 0.04f;
                    s.Tri(MarsMat.RegolithDark, l, r2, top, Vector3.up - away[i]);
                    hit.Add(l); hit.Add(r2); hit.Add(top); hit.Add(top);
                }
                for (int k = 0; k < 3; k++)
                {
                    float t = (float)rng.NextDouble();
                    Vector3 p = Vector3.Lerp(Vector3.Lerp(In(i), Up(i), t), Vector3.Lerp(In(j), Up(j), t), (float)rng.NextDouble());
                    float r = 0.16f + Mathf.Pow((float)rng.NextDouble(), 3f) * 1.1f;
                    var mat = k == 0 ? MarsMat.Basalt : k < 3 ? MarsMat.RockRust : MarsMat.RockTan;
                    MarsRocks.Add(s, r > 0.85f ? 2 : 1, rng.Next(9), p + Vector3.up * r * 0.15f, new Vector3(r, r * 0.75f, r * 0.9f),
                        Quaternion.Euler(rng.Next(30), rng.Next(360), rng.Next(30)), mat);
                }
            }
            foreach (var s in skirt) { s.Smooth(26f); s.FlushTo(c, 1); }
            WallCollider(c, hit);
        }
    }
}
