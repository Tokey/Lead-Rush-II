using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>
        /// Where the hill meets the sea the terrain stopped as one flat face with a straight corner, like a sheet of card. Over it
        /// now stands a broken cliff: bedded rock and earth with ledges, buttresses and fallen boulders, on the crest the stumps of
        /// what stood there, with floor slabs and bars hanging over. It turns the corner at the end of the terrain. All of it is
        /// outside the walls; no collider. <c>-lr2NoSeaEnd</c>.
        /// </summary>
        private static void BuildSeaEnd(Scene_ map)
        {
            Terrain terrain = null;
            Renderer water = null;
            foreach (var root in map.scene.GetRootGameObjects())
            {
                if (terrain == null) terrain = root.GetComponentInChildren<Terrain>(false);
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
                    if (r.name == "Water" && r.transform.parent != null && r.transform.parent.name == "Ground") water = r;
            }
            if (terrain == null || water == null || terrain.terrainData.terrainLayers.Length == 0 || map.Gravel == null) return;
            Vector3 o = terrain.transform.position, size = terrain.terrainData.size;
            float shore = water.bounds.min.z, north = o.z + size.z - 0.05f, west = o.x + 0.05f;
            float H(float x, float z) => terrain.SampleHeight(new Vector3(x, 0f, z)) + o.y;

            var layers = terrain.terrainData.terrainLayers;
            TerrainLayer Named(string n) { foreach (var l in layers) if (l.name == n) return l; return layers[0]; }
            const int Soil = 0, Rock = 1, Band = 2, Stone = 3, Steel = 4, Brick = 5, Straw = 6;
            var mats = new[]
            {
                SlopeMaterial(map, map.Gravel, Named("TL_Mud"), new Color(0.74f, 0.62f, 0.48f)),
                SlopeMaterial(map, map.Gravel, Named("TL_OldConcrete"), new Color(0.95f, 0.93f, 0.9f)),
                SlopeMaterial(map, map.Gravel, Named("TL_OldConcrete"), new Color(1.55f, 1.4f, 1.12f)),
                map.Tinted(map.Concrete ?? map.Gravel, new Color(0.9f, 0.86f, 0.8f), 0.15f),
                map.Steel ?? map.Gravel,
                map.Tinted(map.Brick ?? map.Gravel, new Color(0.85f, 0.75f, 0.7f), 0.1f),
                map.Tinted(map.Ground ?? map.Gravel, new Color(1.15f, 1.15f, 0.7f), 0.03f),
            };

            // ---- the line the cliff follows: along the sea, round the corner, back along the end of the terrain
            var line = new List<(float x, float z, Vector3 face)>();
            for (float x = -32f; x > west + 0.4f; x -= 0.65f)
            {
                // the crest: the last place going to the sea that is still nearly as high as the ground behind
                float behind = H(x, shore - 13f), z = shore - 13f;
                while (z + 0.25f < north && H(x, z + 0.25f) > behind * 0.86f) z += 0.25f;
                line.Add((x, z, Vector3.forward));
            }
            for (int k = 0; k <= 6; k++)
                line.Add((west, north, Quaternion.Euler(0f, -k * 15f, 0f) * Vector3.forward));
            for (float z = north - 0.9f; z > shore - 22f; z -= 0.9f) line.Add((west, z, Vector3.left));

            const int Rows = 30;
            var rows = new Vector3[line.Count, Rows + 2];
            var high = new float[line.Count];
            float run = 0f;
            for (int i = 0; i < line.Count; i++)
            {
                var (x, z, n) = line[i];
                if (i > 0) run += Mathf.Max(0.9f, new Vector2(x - line[i - 1].x, z - line[i - 1].z).magnitude);
                float top = high[i] = H(x, z);
                // the crest is broken: teeth and notches
                float tooth = (Mathf.PerlinNoise(run * 0.21f, 3.1f) - 0.42f) * 3.2f + (Mathf.PerlinNoise(run * 0.9f, 8.7f) - 0.5f) * 1.1f;
                float lip = top + Mathf.Clamp(tooth, -0.5f, 2.2f) * Mathf.Clamp01(top / 6f);
                rows[i, 0] = new Vector3(x, top - 1.2f, z) - n * 2.6f;
                float reach = 0f;      // how far out the terrain itself comes at the height in hand
                Vector3 side = Vector3.Cross(n, Vector3.up);
                for (int k = 0; k <= Rows; k++)
                {
                    float t = k / (float)Rows, y = Mathf.Lerp(lip, -0.6f, t);
                    if (n == Vector3.forward)
                        while (z + reach + 0.2f < north && H(x, z + reach + 0.2f) >= Mathf.Min(y, top * 0.97f)) reach += 0.2f;
                    // buttresses run down the face, beds of rock run level along it, each shelf undercut
                    float rib = Mathf.PerlinNoise(run * 0.16f + 11f, y * 0.05f);
                    float bed = Mathf.Repeat(y * 0.42f + Mathf.PerlinNoise(run * 0.07f, 4f) * 2.2f, 1f);
                    float crag = Mathf.PerlinNoise(run * 0.55f, y * 0.6f + 9f) - 0.5f;
                    float push = k == 0 ? -0.3f : 0.3f + Mathf.Max(0f, rib - 0.35f) * 5f * Mathf.Clamp01(t * 2.5f) + (1f - bed) * 0.9f + crag * 1.3f + t * t * t * 2.6f;
                    // the end of the terrain has no face of its own to lie on: a slope of spoil instead
                    if (n != Vector3.forward) push += t * Mathf.Max(0f, top) * 0.4f;
                    rows[i, k + 1] = new Vector3(x, y, z) + n * (reach + push)
                        + side * ((Mathf.PerlinNoise(y * 0.9f, run * 0.8f) - 0.5f) * 0.9f) + Vector3.up * ((Mathf.PerlinNoise(run * 0.7f, y * 1.3f) - 0.5f) * 0.5f * Mathf.Clamp01(top / 3f));
                }
            }

            // beyond the corner the cliff falls away in a spur of rock, so no step of the terrain's end stands against the sky
            const int Spur = 34;
            var spur = new Vector3[Spur + 1, Rows + 2];
            float end = H(west, north);
            for (int i = 0; i <= Spur; i++)
            {
                float u = i / (float)Spur, x = west + 2f - i * 0.8f;
                float top = Mathf.Max(0f, end * Mathf.Pow(1f - u, 1.25f) + ((Mathf.PerlinNoise(i * 0.23f, 1.7f) - 0.45f) * 9f + (Mathf.PerlinNoise(i * 0.71f, 6.3f) - 0.5f) * 3f) * Mathf.Clamp01((1f - u) * 2f));
                spur[i, 0] = new Vector3(x, Mathf.Max(-0.6f, top * 0.35f), north - 12f);
                for (int k = 0; k <= Rows; k++)
                {
                    float t = k / (float)Rows, y = Mathf.Lerp(top, -0.8f, t);
                    float push = Mathf.Max(0f, Mathf.PerlinNoise(i * 0.19f + 3f, y * 0.06f) - 0.3f) * 5f * t + Mathf.PerlinNoise(y * 0.9f, i * 0.11f) * 1.8f
                        + (Mathf.PerlinNoise(i * 0.5f, y * 0.6f) - 0.5f) * 1.6f + t * 4f - (1f - t) * 1.2f;
                    spur[i, k + 1] = new Vector3(x + (Mathf.PerlinNoise(y * 0.8f, i * 0.7f) - 0.5f) * 0.8f, y, north + 0.6f + push);
                }
            }

            var made = new List<Builder>();
            Builder b = null;
            var rnd = new System.Random(WallBreach.StableHash(map.name + " sea end"));
            float R(float a, float c) => a + (c - a) * (float)rnd.NextDouble();
            int boulders = 0;
            for (int i = 0; i < line.Count - 1; i++)
            {
                if (i % 32 == 0) made.Add(b = new Builder(7, 5100 + i));
                if (high[i] < 0.8f && high[i + 1] < 0.8f) continue;
                Vector3 outward = (line[i].face + line[i + 1].face).normalized + Vector3.up * 0.3f;
                for (int k = 0; k <= Rows; k++)
                {
                    Vector3 a = rows[i, k], c = rows[i + 1, k], d = rows[i + 1, k + 1], e = rows[i, k + 1];
                    float y = (a.y + d.y) * 0.5f;
                    float bed = Mathf.PerlinNoise(y * 0.75f + 2f, i * 0.035f);
                    int sub = k < 4 ? Soil : bed > 0.6f ? Band : bed < 0.4f ? Soil : Rock;
                    // a knocked-in middle: broken rock, not flat squares
                    Vector3 mid = (a + c + d + e) * 0.25f + outward * R(-0.22f, 0.24f) + new Vector3(R(-0.15f, 0.15f), R(-0.15f, 0.15f), R(-0.15f, 0.15f));
                    b.Out(sub, mid, a, c, outward); b.Out(sub, mid, c, d, outward);
                    b.Out(sub, mid, d, e, outward); b.Out(sub, mid, e, a, outward);
                }
                // dry grass in the joints and on the crest, roots hanging out of the earth
                for (int k = 0; k <= Rows; k++)
                {
                    if (rnd.NextDouble() > (k < 3 ? 0.6 : 0.06)) continue;
                    Vector3 p = Vector3.Lerp(rows[i, k], rows[i + 1, k], R(0f, 1f));
                    for (int f = 0; f < 14; f++)
                    {
                        var foot = p + new Vector3(R(-0.25f, 0.25f), 0f, R(-0.25f, 0.25f));
                        var tip = foot + new Vector3(R(-0.3f, 0.3f), R(0.12f, 0.6f), R(-0.3f, 0.3f));
                        var w = new Vector3(R(-0.035f, 0.035f), 0f, R(-0.035f, 0.035f));
                        b.Tri(Straw, foot - w, tip, foot + w); b.Tri(Straw, foot - w, foot + w, tip);
                    }
                    if (k < 3 && rnd.Next(3) == 0)
                    {
                        var q = p + outward * R(0.2f, 0.5f) + Vector3.down * R(0.6f, 1.6f);
                        b.Bar(Soil, 0.03f, p, q, q + new Vector3(R(-0.3f, 0.3f), R(-1.2f, -0.4f), R(-0.2f, 0.2f)));
                    }
                }
                // lumps on the ledges and heaps at the foot
                for (int k = 3; k <= Rows; k += 3)
                {
                    bool foot = k > Rows - 6;
                    if (rnd.NextDouble() > (foot ? 0.5 : 0.14)) continue;
                    float s = foot ? R(0.5f, 2.1f) : R(0.25f, 1f);
                    Vector3 p = Vector3.Lerp(rows[i, k], rows[i + 1, k], R(0f, 1f));
                    b.Chunk(rnd.Next(2) == 0 ? Stone : rnd.Next(8) == 0 ? Brick : rnd.Next(2) == 0 ? Band : Rock, p, new Vector3(s * R(0.9f, 1.6f), s * R(0.5f, 0.9f), s),
                        Quaternion.Euler(R(-22f, 22f), R(0f, 360f), R(-22f, 22f)), s * 0.2f);
                    boulders++;
                }
                // what stood on the crest
                if (line[i].face == Vector3.forward && i % 9 == 4 && high[i] > 2.5f) Stumps(b, rows[i, 1], rnd, Stone, Steel, Brick);
            }
            made.Add(b = new Builder(7, 5099));
            for (int i = 0; i < Spur; i++)
            {
                Vector3 outward = new Vector3(0f, 0.3f, 1f);
                for (int k = 0; k <= Rows; k++)
                {
                    Vector3 a = spur[i, k], c = spur[i + 1, k], d = spur[i + 1, k + 1], e = spur[i, k + 1];
                    float bed = Mathf.PerlinNoise((a.y + d.y) * 0.37f + 2f, i * 0.04f);
                    int sub = k < 4 ? Soil : bed > 0.6f ? Band : bed < 0.4f ? Soil : Rock;
                    Vector3 way = k == 0 ? Vector3.up : outward;
                    Vector3 mid = (a + c + d + e) * 0.25f + way * R(-0.22f, 0.3f);
                    b.Out(sub, mid, a, c, way); b.Out(sub, mid, c, d, way);
                    b.Out(sub, mid, d, e, way); b.Out(sub, mid, e, a, way);
                }
                for (int k = 0; k <= 2; k++)
                    for (int f = 0; f < 9; f++)
                    {
                        var foot = Vector3.Lerp(spur[i, k], spur[i + 1, k], R(0f, 1f)) + new Vector3(0f, -0.1f, R(-0.4f, 0.4f));
                        var w = new Vector3(R(-0.06f, 0.06f), 0f, R(-0.04f, 0.04f));
                        var tip = foot + new Vector3(R(-0.4f, 0.4f), R(0.3f, 0.9f), R(-0.3f, 0.5f));
                        b.Tri(Straw, foot - w, tip, foot + w); b.Tri(Straw, foot - w, foot + w, tip);
                    }
                for (int k = 6; k <= Rows; k += 4)
                {
                    if (rnd.NextDouble() > 0.2) continue;
                    float s = R(0.4f, 1.6f);
                    b.Chunk(rnd.Next(2) == 0 ? Rock : Band, spur[i, k], new Vector3(s * 1.3f, s * 0.7f, s), Quaternion.Euler(R(-22f, 22f), R(0f, 360f), R(-22f, 22f)), s * 0.2f);
                }
            }
            foreach (var one in made)
            {
                if (one.Verts == 0) continue;
                var mesh = one.Make("LR2 places sea end");
                map.owned.Add(mesh);
                Draw(map.home, "sea end", mesh, mats, true).GetComponent<MeshRenderer>().receiveShadows = true;
            }
            map.log.Append($" the sea end of the hill ({line.Count} stations, {boulders} boulders);");
        }

        /// <summary>A broken wall on the crest, a floor slab hanging over the edge and the bars out of it (the sea is at +z).</summary>
        private static void Stumps(Builder b, Vector3 at, System.Random rnd, int stone, int steel, int brick)
        {
            float R(float a, float c) => a + (c - a) * (float)rnd.NextDouble();
            var lean = Quaternion.Euler(R(-4f, 10f), R(-30f, 30f), R(-7f, 7f));
            int skin = rnd.Next(3) == 0 ? brick : stone;
            Vector3 foot = at + new Vector3(R(-1f, 1f), -0.6f, -R(0.6f, 2f));
            // a wall in teeth: piers of unlike height on one footing
            float x = -R(1.4f, 2.6f), end = -x;
            while (x < end)
            {
                float w = R(0.5f, 1.2f), h = R(0.9f, 3.4f) * (rnd.Next(4) == 0 ? 0.4f : 1f);
                b.Chunk(skin, foot + lean * new Vector3(x + w * 0.5f, h * 0.5f, 0f), new Vector3(w + 0.1f, h, 0.45f), lean, 0.09f);
                if (h > 1.6f && rnd.Next(2) == 0)
                {
                    Vector3 p = foot + lean * new Vector3(x + w * 0.5f, h - 0.05f, 0f);
                    b.Bar(steel, 0.025f, p, p + new Vector3(R(-0.15f, 0.15f), R(0.3f, 0.7f), R(-0.1f, 0.2f)), p + new Vector3(R(-0.4f, 0.4f), R(0.4f, 1f), R(0f, 0.6f)));
                }
                x += w;
            }
            var tip = Quaternion.Euler(R(14f, 42f), R(-25f, 25f), R(-10f, 10f));
            Vector3 slab = at + new Vector3(R(-1.5f, 1.5f), -0.5f, 0.3f);
            b.Slab(stone, slab, R(2.2f, 4f), R(0.25f, 0.4f), R(2.4f, 3.4f), tip);
            for (int k = 0; k < 5; k++)
            {
                Vector3 p = slab + tip * new Vector3(R(-1.4f, 1.4f), 0f, 1.1f), q = p + new Vector3(R(-0.2f, 0.2f), R(-0.5f, -0.1f), R(0.3f, 0.7f));
                b.Bar(steel, 0.022f, p, q, q + new Vector3(R(-0.3f, 0.3f), R(-0.9f, -0.3f), R(-0.1f, 0.3f)));
            }
        }

        /// <summary>
        /// The large things on the hill behind the walls were set at the height of the map's floor, so where the ground falls away
        /// under them they hung in the air. Each gets what would carry it: a ring beam, a core and braced steel legs down into
        /// the ground, spoil round the feet. <c>-lr2NoFootings</c>.
        /// </summary>
        private static void BuildFootings(Scene_ map)
        {
            Terrain terrain = null;
            foreach (var root in map.scene.GetRootGameObjects())
                if (terrain == null) terrain = root.GetComponentInChildren<Terrain>(false);
            if (terrain == null || map.Concrete == null) return;
            Vector3 o = terrain.transform.position, size = terrain.terrainData.size;
            var mats = new[] { map.Tinted(map.Concrete, new Color(0.8f, 0.76f, 0.7f), 0.15f), map.Steel ?? map.Concrete, map.Tinted(map.Pale ?? map.Concrete, new Color(0.6f, 0.52f, 0.42f), 0.08f) };
            int made = 0;
            foreach (var r in map.renderers)
            {
                if (r == null || !r.name.EndsWith("LOD0", System.StringComparison.Ordinal) || !PathOf(r.transform).Contains("/Background/")) continue;
                Bounds bb = r.bounds;
                Vector3 c = bb.center;
                if (bb.size.x < 4f || c.x < o.x || c.x > o.x + size.x || c.z < o.z || c.z > o.z + size.z) continue;
                float half = Mathf.Min(bb.extents.x, bb.extents.z) * 0.8f, low = 1e9f;
                float Ground(Vector3 p) => terrain.SampleHeight(p) + o.y;
                Vector3 At(float deg, float radius, float y) => new Vector3(c.x + Mathf.Sin(deg * Mathf.Deg2Rad) * radius, y, c.z + Mathf.Cos(deg * Mathf.Deg2Rad) * radius);
                for (int k = 0; k < 12; k++) low = Mathf.Min(low, Ground(At(k * 30f, half, 0f)));
                if (bb.min.y - low < 0.7f) continue;
                var b = new Builder(3, 6200 + made);
                float top = bb.min.y + 0.15f;
                const int Legs = 8;
                float ring = half * 1.02f, chord = 2f * ring * Mathf.Sin(Mathf.PI / Legs);
                for (int k = 0; k < Legs; k++)
                {
                    float a = k * 360f / Legs, a2 = a + 360f / Legs, mid = a + 180f / Legs;
                    // the ring beam
                    b.Box(0, At(mid, ring * Mathf.Cos(Mathf.PI / Legs), top - 0.3f), new Vector3(chord + 0.25f, 0.6f, 0.55f), Quaternion.Euler(0f, mid, 0f), 0.03f);
                    Vector3 foot = At(a, ring * 1.12f, 0f), foot2 = At(a2, ring * 1.12f, 0f);
                    foot.y = Ground(foot) - 0.3f;
                    foot2.y = Ground(foot2) - 0.3f;
                    Vector3 head = At(a, ring, top - 0.4f), head2 = At(a2, ring, top - 0.4f);
                    b.Bar(1, 0.2f, foot, head);
                    b.Box(0, foot + Vector3.up * 0.4f, new Vector3(1f, 0.9f, 1f), Quaternion.Euler(0f, a, 0f), 0.08f);
                    // braces crossed in every bay, more tiers where the legs are long
                    int tiers = Mathf.Max(1, Mathf.CeilToInt((top - Mathf.Min(foot.y, foot2.y)) / 4.5f));
                    for (int s = 0; s < tiers; s++)
                    {
                        float u = s / (float)tiers, w = (s + 1) / (float)tiers;
                        b.Bar(1, 0.06f, Vector3.Lerp(foot, head, u), Vector3.Lerp(foot2, head2, w));
                        b.Bar(1, 0.06f, Vector3.Lerp(foot2, head2, u), Vector3.Lerp(foot, head, w));
                        b.Bar(1, 0.09f, Vector3.Lerp(foot, head, w), Vector3.Lerp(foot2, head2, w));
                    }
                    for (int n = 0; n < 5; n++)
                    {
                        Vector3 p = At(a + b.R(0f, 45f), ring * b.R(0.4f, 1.3f), 0f);
                        float s = b.R(0.3f, 1.2f);
                        p.y = Ground(p) + s * 0.15f;
                        b.Chunk(2, p, new Vector3(s * 1.3f, s * 0.7f, s), Quaternion.Euler(b.R(-25f, 25f), b.R(0f, 360f), b.R(-25f, 25f)), s * 0.2f);
                    }
                }
                // the core: the pipes and the ladder shaft, in concrete
                float deep = Ground(c) - 0.5f;
                if (top - deep > 0.6f)
                    for (int k = 0; k < 8; k++)
                        b.Box(0, At(k * 45f, half * 0.3f, (top + deep) * 0.5f), new Vector3(half * 0.27f, top - deep, 0.3f), Quaternion.Euler(0f, k * 45f, 0f));
                var mesh = b.Make("LR2 places footing");
                map.owned.Add(mesh);
                Draw(map.home, "footing", mesh, mats, true).GetComponent<MeshRenderer>().receiveShadows = true;
                map.log.Append($" footing under {r.name} ({bb.min.y - low:F1} m);");
                made++;
            }
        }
    }
}
