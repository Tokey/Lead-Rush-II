using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>The cliff at the sea end of the Saltworks hill: worked out once, before the slopes get their skin.</summary>
        private sealed class SeaShape
        {
            public Vector3 origin, size;
            public float[,] heights;     // the hill as the map has it
            public int res;
            public readonly List<Vector3> crest = new List<Vector3>(), foot = new List<Vector3>();    // y of the crest: the height there
            public float[] run;          // metres along the crest

            public float Ground(float x, float z)
            {
                float u = Mathf.Clamp((x - origin.x) / size.x * (res - 1), 0f, res - 1.001f), w = Mathf.Clamp((z - origin.z) / size.z * (res - 1), 0f, res - 1.001f);
                int i = (int)u, j = (int)w;
                float a = Mathf.Lerp(heights[j, i], heights[j, i + 1], u - i), b = Mathf.Lerp(heights[j + 1, i], heights[j + 1, i + 1], u - i);
                return origin.y + size.y * Mathf.Lerp(a, b, w - j);
            }

            // where the edge of the hill runs and where its foot stands: along the quay, then on along the coast, lower and lower
            private static readonly Vector4[] s_line =
            {
                new Vector4(-35f, 17.6f, 20.2f, 1f), new Vector4(-44f, 17.2f, 20.9f, 1f), new Vector4(-52f, 16.6f, 21.6f, 1f), new Vector4(-60f, 16.2f, 22.3f, 1f),
                new Vector4(-68f, 15.6f, 23f, 1f), new Vector4(-74f, 14.6f, 23.8f, 1f), new Vector4(-80f, 13.6f, 24.2f, 0.98f), new Vector4(-86f, 13.8f, 24.4f, 0.84f),
                new Vector4(-92f, 14.6f, 24.2f, 0.66f), new Vector4(-98f, 16f, 24.3f, 0.46f), new Vector4(-104f, 17.6f, 24f, 0.27f), new Vector4(-111f, 19.6f, 23.4f, 0.07f),
            };

            public void Plan()
            {
                const float Step = 0.32f;
                float far = Ground(-79.6f, 12.5f);
                for (int k = 0; k + 1 < s_line.Length; k++)
                {
                    Vector4 a = s_line[Mathf.Max(0, k - 1)], b = s_line[k], c = s_line[k + 1], d = s_line[Mathf.Min(s_line.Length - 1, k + 2)];
                    int n = Mathf.CeilToInt(Mathf.Abs(c.x - b.x) / Step);
                    for (int i = 0; i < n; i++)
                    {
                        float t = i / (float)n, t2 = t * t, t3 = t2 * t;
                        Vector4 p = 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t2 + (3f * b - a - 3f * c + d) * t3);
                        // bays and heads: no edge of a hill runs in one line
                        float bay = (Mathf.PerlinNoise(p.x * 0.13f + 40f, 2.3f) - 0.5f) * 3.4f + (Mathf.PerlinNoise(p.x * 0.37f + 9f, 7.9f) - 0.5f) * 1.3f;
                        bay *= Mathf.Clamp01((-p.x - 38f) / 14f);
                        float z = p.y + Mathf.Min(bay, 1.2f);
                        float h = p.x > -79.6f ? Ground(p.x, z) : far * p.w;
                        // notches and shoulders in the falling end
                        if (p.x < -76f) h += ((Mathf.PerlinNoise(p.x * 0.21f, 5.5f) - 0.5f) * 5f + (Mathf.PerlinNoise(p.x * 0.6f, 1.5f) - 0.5f) * 1.8f) * Mathf.Clamp01((-76f - p.x) / 8f) * p.w;
                        crest.Add(new Vector3(p.x, h, z));
                        foot.Add(new Vector3(p.x - 0.12f * (p.z - p.y) * Mathf.Clamp01((-60f - p.x) / 14f), 0f, p.z + bay * 0.35f));
                    }
                }
                run = new float[crest.Count];
                for (int i = 1; i < run.Length; i++) run[i] = run[i - 1] + new Vector2(crest[i].x - crest[i - 1].x, crest[i].z - crest[i - 1].z).magnitude;
            }

            // height of the face over its foot: 1 at the edge, 0 at the foot. A wall, a bench, a second wall, then what fell off it.
            private static readonly Vector2[] s_wall = { new Vector2(0f, 1f), new Vector2(0.07f, 0.93f), new Vector2(0.17f, 0.7f), new Vector2(0.27f, 0.6f), new Vector2(0.36f, 0.36f), new Vector2(0.48f, 0.235f), new Vector2(0.68f, 0.1f), new Vector2(1f, -0.03f) };
            private static readonly Vector2[] s_slide = { new Vector2(0f, 1f), new Vector2(0.1f, 0.9f), new Vector2(0.26f, 0.66f), new Vector2(0.4f, 0.46f), new Vector2(0.52f, 0.31f), new Vector2(0.64f, 0.19f), new Vector2(0.8f, 0.09f), new Vector2(1f, -0.03f) };

            private static float At(Vector2[] line, float q)
            {
                for (int i = 1; i < line.Length; i++)
                    if (q <= line[i].x) return Mathf.Lerp(line[i - 1].y, line[i].y, (q - line[i - 1].x) / (line[i].x - line[i - 1].x));
                return line[line.Length - 1].y;
            }

            public float Face(int s, float q) => Mathf.Lerp(At(s_wall, q), At(s_slide, q), Mathf.SmoothStep(0f, 1f, (Mathf.PerlinNoise(run[s] * 0.075f + 3f, 0.7f) - 0.36f) * 4f));

            /// <summary>The height of the hill where the cliff stands, or a large number outside it.</summary>
            public float Under(float x, float z)
            {
                int best = -1;
                float near = 1e9f, at = 0f;
                for (int s = 0; s < crest.Count; s += 2)
                {
                    Vector2 a = new Vector2(crest[s].x, crest[s].z), d = new Vector2(foot[s].x, foot[s].z) - a, p = new Vector2(x, z) - a;
                    float t = Vector2.Dot(p, d) / d.sqrMagnitude, off = (p - d * Mathf.Clamp(t, 0f, 1.3f)).sqrMagnitude;
                    if (off < near) { near = off; best = s; at = t; }
                }
                if (best < 0 || at <= 0f || near > 1.5f) return 1e9f;
                float wide = new Vector2(foot[best].x - crest[best].x, foot[best].z - crest[best].z).magnitude;
                // well behind the face: its gullies cut in by this much
                return Mathf.Max(crest[best].y * Face(best, Mathf.Min(1f, at + 2.3f / wide)) - 0.5f, -0.6f);
            }

            // ------------------------------------------------------------------------------------------------ the surface

            public int across, down;
            public Vector3[] at, smooth;
            public float sign = 1f;
            public float[] rocky, high;      // 0 earth .. 1 rock; how far down the face

            private static float Noise(Vector3 p) =>
                Mathf.Clamp((Mathf.PerlinNoise(p.x + 100f, p.y + 57f) + Mathf.PerlinNoise(p.y + 131f, p.z + 117f) + Mathf.PerlinNoise(p.z + 207f, p.x + 153f) - 1.5f) * 1.5f, -1f, 1f);

            private static float Hash(int x, int y, int z, int s)
            {
                unchecked
                {
                    uint h = (uint)(x * 73856093 ^ y * 19349663 ^ z * 83492791 ^ s * 2654435);
                    h = (h ^ h >> 13) * 1274126177u;
                    return ((h ^ h >> 16) & 0xffff) / 65535f;
                }
            }

            /// <summary>Broken rock: each place belongs to the nearest of scattered points and stands out as that one does, tilted its own way.</summary>
            private static float Blocks(Vector3 p, int seed)
            {
                int cx = Mathf.FloorToInt(p.x), cy = Mathf.FloorToInt(p.y), cz = Mathf.FloorToInt(p.z);
                float best = 1e9f, value = 0f;
                for (int x = cx - 1; x <= cx + 1; x++)
                    for (int y = cy - 1; y <= cy + 1; y++)
                        for (int z = cz - 1; z <= cz + 1; z++)
                        {
                            var o = p - new Vector3(x + Hash(x, y, z, seed), y + Hash(x, y, z, seed + 1), z + Hash(x, y, z, seed + 2));
                            float d = o.sqrMagnitude;
                            if (d >= best) continue;
                            best = d;
                            value = Hash(x, y, z, seed + 3) * 2f - 1f + (Hash(x, y, z, seed + 4) - 0.5f) * o.x * 1.6f + (Hash(x, y, z, seed + 5) - 0.7f) * o.y * 1.8f;
                        }
                return value;
            }

            public void Shape()
            {
                across = crest.Count;
                const int Fine = 60, Inland = 5;
                down = 84 + Inland;
                at = new Vector3[across * down];
                smooth = new Vector3[at.Length];
                rocky = new float[at.Length];
                high = new float[at.Length];
                Parallel.For(0, across, s =>
                {
                    Vector3 a = crest[s], f = foot[s], flat = new Vector3(f.x - a.x, 0f, f.z - a.z);
                    float wide = flat.magnitude, top = a.y;
                    flat /= wide;
                    // rows at even distances along the face
                    var q = new float[Fine + 1];
                    var len = new float[Fine + 1];
                    for (int i = 0; i <= Fine; i++)
                    {
                        q[i] = i / (float)Fine;
                        if (i > 0) len[i] = len[i - 1] + new Vector2(wide / Fine, (Face(s, q[i]) - Face(s, q[i - 1])) * top).magnitude;
                    }
                    int seg = 1;
                    for (int j = 0; j < down; j++)
                    {
                        int k = s * down + j;
                        if (j < Inland)
                        {
                            // back under the hill, so the edge grows out of it
                            float back = (Inland - j) * 0.8f, x = a.x - flat.x * back, z = a.z - flat.z * back;
                            float level = x > -79.6f ? Ground(x, z) : top - back * 0.7f;
                            at[k] = new Vector3(x, level - 0.12f - back * back * 0.05f - (j == 0 ? 0.6f : 0f) + (Noise(new Vector3(x, 0f, z) * 0.7f) + 0.1f) * 0.35f * Mathf.Clamp01(1f - back / 3.2f), z);
                            rocky[k] = 0f;
                            continue;
                        }
                        float want = len[Fine] * (j - Inland) / (down - 1 - Inland);
                        while (seg < Fine && len[seg] < want) seg++;
                        float t = Mathf.Lerp(q[seg - 1], q[seg], (want - len[seg - 1]) / Mathf.Max(1e-4f, len[seg] - len[seg - 1]));
                        Vector3 p = new Vector3(a.x, 0f, a.z) + flat * (t * wide) + Vector3.up * (top * Face(s, t));
                        float slope = (Face(s, Mathf.Min(1f, t + 0.02f)) - Face(s, Mathf.Max(0f, t - 0.02f))) * top / (wide * (Mathf.Min(1f, t + 0.02f) - Mathf.Max(0f, t - 0.02f)));
                        Vector3 n = (flat * -slope + Vector3.up).normalized;
                        high[k] = t;
                        // the spoil at the foot is smoother; the ends of the face run out into the ground
                        float scree = Mathf.SmoothStep(0f, 1f, (t - 0.5f) / 0.18f), body = Mathf.Clamp01(t / 0.07f) * Mathf.Lerp(1f, 0.3f, scree);
                        float ends = Mathf.Clamp01(top / 6f) * Mathf.Clamp01((run[s] - 1f) / 7f) * Mathf.Clamp01((run[across - 1] - run[s]) / 5f);
                        var warp = new Vector3(Noise(p * 0.23f), Noise(p * 0.23f + Vector3.one * 9f), Noise(p * 0.23f + Vector3.one * 21f));
                        // great buttresses and the gullies between them, then bulges, then the broken blocks in all sizes
                        float r = run[s] + warp.x * 3f + p.y * 0.12f;
                        float rib = 1f - Mathf.Abs(Mathf.PerlinNoise(r * 0.115f + 2f, p.y * 0.035f + 6f) * 2f - 1f) * 2f;
                        float mass = rib * 1.35f + Noise(p * 0.2f) * 1.5f;
                        float rock = Mathf.SmoothStep(0f, 1f, 0.62f + Noise(p * 0.13f + Vector3.one * 5f) * 1.15f + Noise(p * 0.5f) * 0.45f + rib * 0.22f - 0.25f * Mathf.Clamp01(1f - t * 7f)) * (1f - scree * 0.85f);
                        // the beds of the rock dip to the west
                        var tilt = Quaternion.Euler(9f, 0f, -17f) * (p + warp * 0.9f);
                        float big = Blocks(new Vector3(tilt.x / 3f, tilt.y / 1.9f, tilt.z / 3f), 3), mid = Blocks(new Vector3(tilt.x / 1.25f, tilt.y / 0.8f, tilt.z / 1.25f), 11), small = Blocks(new Vector3(tilt.x / 0.6f, tilt.y / 0.42f, tilt.z / 0.6f), 23);
                        float off = mass * body + rock * body * (big * 0.62f + mid * 0.27f + small * 0.1f)
                            // earth: runnels cut by the rain
                            + (1f - rock) * body * ((Mathf.PerlinNoise(run[s] * 0.9f + warp.y * 2f, p.y * 0.06f) - 0.5f) * 0.9f + Noise(p * 1.3f) * 0.22f)
                            + scree * (Noise(p * 0.45f) * 0.45f + Noise(p * 1.7f) * 0.16f);
                        p += (n * 0.45f + flat * 0.55f) * (off * ends) + Vector3.up * (Noise(p * 0.55f) * 0.35f * ends * body);
                        at[k] = p;
                        rocky[k] = rock * ends;
                    }
                });
                // which way round the net lies, for all of it: judged by each place alone, folds were turned inside out and one saw through
                float lies = 0f;
                for (int s = 0; s + 1 < across; s += 5)
                    for (int j = Inland; j + 1 < down; j += 5)
                        lies += Vector3.Dot(Vector3.Cross(at[(s + 1) * down + j] - at[s * down + j], at[s * down + j + 1] - at[s * down + j]), new Vector3(0f, 0.5f, 0.85f));
                sign = lies < 0f ? -1f : 1f;
                Parallel.For(0, across, s =>
                {
                    for (int j = 0; j < down; j++)
                    {
                        Vector3 du = at[Mathf.Min(across - 1, s + 1) * down + j] - at[Mathf.Max(0, s - 1) * down + j], dv = at[s * down + Mathf.Min(down - 1, j + 1)] - at[s * down + Mathf.Max(0, j - 1)];
                        Vector3 n = Vector3.Cross(du, dv) * sign;
                        smooth[s * down + j] = n.sqrMagnitude > 1e-10f ? n.normalized : Vector3.up;
                    }
                });
            }
        }

        private static SeaShape s_sea;

        /// <summary>
        /// The hill of Saltworks ended at the sea in one flat upright face with a straight corner, like a sheet of card: the terrain simply
        /// stops there. The drawn hill (never its collider) is cut back behind the line of a real cliff first; the cliff itself is
        /// <see cref="BuildSeaEnd"/>. <c>-lr2NoSeaEnd</c> turns both off.
        /// </summary>
        private static void CutSeaEnd(Scene_ map)
        {
            s_sea = null;
            if (map.name != "LR2_Saltworks") return;
            Terrain terrain = null;
            foreach (var root in map.scene.GetRootGameObjects()) if (terrain == null) terrain = root.GetComponentInChildren<Terrain>(false);
            if (terrain == null || terrain.terrainData == null) return;
            var from = terrain.terrainData;
            int res = from.heightmapResolution;
            var sea = new SeaShape { origin = terrain.transform.position, size = from.size, res = res, heights = from.GetHeights(0, 0, res, res) };
            sea.Plan();
            var cut = (float[,])sea.heights.Clone();
            int moved = 0, wide = Mathf.CeilToInt((-34f - sea.origin.x) / sea.size.x * (res - 1)), low = Mathf.FloorToInt((8f - sea.origin.z) / sea.size.z * (res - 1));
            for (int j = low; j < res; j++)
                for (int i = 0; i <= wide; i++)
                {
                    float x = sea.origin.x + sea.size.x * i / (res - 1), z = sea.origin.z + sea.size.z * j / (res - 1);
                    float h = Mathf.Clamp01((sea.Under(x, z) - sea.origin.y) / sea.size.y);
                    if (h < cut[j, i]) { cut[j, i] = h; moved++; }
                }
            // a copy made by hand: Instantiate would share the pictures of the layers with the asset (see LR2SiteGate)
            var data = new TerrainData { name = from.name + " (sea end)", hideFlags = HideFlags.DontSave, heightmapResolution = res };
            data.size = from.size;
            data.alphamapResolution = from.alphamapResolution;
            data.baseMapResolution = from.baseMapResolution;
            data.terrainLayers = from.terrainLayers;
            data.SetHeights(0, 0, cut);
            if (from.alphamapLayers > 0) data.SetAlphamaps(0, 0, from.GetAlphamaps(0, 0, from.alphamapResolution, from.alphamapResolution));
            map.owned.Add(data);
            terrain.terrainData = data;
            s_sea = sea;
            map.log.Append($" the hill cut back behind the cliff at the sea ({moved} heights, edge {sea.Ground(-79.6f, 12.5f):F1} m high);");
        }

        /// <summary>One steep, broken face of rock and earth from the edge of the hill down to the water: buttresses and gullies first,
        /// ledges and blocks on them, spoil and boulders at the foot, scrub and roots. No collider.</summary>
        private static void BuildSeaEnd(Scene_ map)
        {
            var sea = s_sea;
            if (sea == null || map.Gravel == null) return;
            var task = Task.Run(sea.Shape);
            void Wait()
            {
                if (!task.IsCompleted) { map.later.Add(Wait); return; }
                if (task.IsFaulted) { Debug.LogWarning("[LR2] Places, sea end: " + task.Exception); return; }
                Cliff(map, sea);
            }
            map.later.Add(Wait);
        }

        private static void Cliff(Scene_ map, SeaShape sea)
        {
            Terrain terrain = null;
            foreach (var root in map.scene.GetRootGameObjects()) if (terrain == null) terrain = root.GetComponentInChildren<Terrain>(false);
            var layers = terrain.terrainData.terrainLayers;
            TerrainLayer Named(string n) { foreach (var l in layers) if (l.name == n) return l; return layers[0]; }
            const int Soil = 0, Rock = 1, Pale = 2, Turf = 3, Straw = 4, Green = 5, Twig = 6;
            Material Blade(Color c)
            {
                var m = map.Tinted(map.Ground ?? map.Gravel, c, 0.02f);
                if (m.HasProperty("_NormalScale")) m.SetFloat("_NormalScale", 0f);
                m.DisableKeyword("_DETAIL_MAP");
                return m;
            }
            var mats = new[]
            {
                SlopeMaterial(map, map.Gravel, Named("TL_Mud"), new Color(0.98f, 0.93f, 0.82f)),
                SlopeMaterial(map, map.Gravel, Named("TL_OldConcrete"), new Color(1.1f, 1.08f, 1.02f)),
                SlopeMaterial(map, map.Gravel, Named("TL_OldConcrete"), new Color(1.5f, 1.42f, 1.26f)),
                SlopeMaterial(map, map.Gravel, Named("TL_ForestFloor"), new Color(1.18f, 1.12f, 1f)),
                Blade(new Color(1.45f, 1.3f, 0.9f)), Blade(new Color(0.8f, 1.02f, 0.46f)),
                map.Tinted(map.Wood ?? map.Gravel, new Color(0.62f, 0.55f, 0.48f), 0.04f),
            };
            var rnd = new System.Random(WallBreach.StableHash(map.name + " cliff"));
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            int all = 0, stones = 0;
            const int Part = 24;
            // a piece of the cliff each frame
            for (int s0 = 0; s0 < sea.across - 1; s0 += Part) { int from = s0; map.later.Add(() => Piece(from)); }
            map.later.Add(() => map.log.Append($" the cliff at the sea ({sea.across} x {sea.down} points, {all} triangles, {stones} stones);"));
            void Piece(int s0)
            {
                var v = new List<Vector3>();
                var n = new List<Vector3>();
                var t = new List<int>[mats.Length];
                for (int i = 0; i < t.Length; i++) t[i] = new List<int>();
                void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
                {
                    int k = v.Count;
                    v.Add(a); v.Add(b); v.Add(c); n.Add(na); n.Add(nb); n.Add(nc);
                    t[sub].Add(k); t[sub].Add(k + 1); t[sub].Add(k + 2);
                }
                void Two(int sub, Vector3 a, Vector3 b, Vector3 c)      // seen from both sides
                {
                    Vector3 up = (Vector3.Cross(b - a, c - a).normalized * 0.3f + Vector3.up).normalized;
                    Tri(sub, a, b, c, up, up, up); Tri(sub, a, c, b, up, up, up);
                }
                void Stone(int sub, Vector3 c, Vector3 size, Quaternion q)
                {
                    var one = (size.z < 0.42f ? SmallStones : CutStones)[rnd.Next(CutStones.Length)];
                    for (int i = 0; i < one.Length; i += 3)
                    {
                        Vector3 a = c + q * Vector3.Scale(one[i], size), b = c + q * Vector3.Scale(one[i + 1], size), d = c + q * Vector3.Scale(one[i + 2], size);
                        Vector3 f = Vector3.Cross(b - a, d - a).normalized;
                        Tri(sub, a, b, d, Vector3.Lerp((a - c).normalized, f, 0.88f).normalized, Vector3.Lerp((b - c).normalized, f, 0.88f).normalized, Vector3.Lerp((d - c).normalized, f, 0.88f).normalized);
                    }
                    stones++;
                }
                void Tuft(Vector3 p, float tall, int sub)
                {
                    for (int k = 0; k < 11; k++)
                    {
                        float a = R(0f, 6.2832f), r = R(0f, 0.24f) * tall, h = R(0.18f, 0.55f) * tall, w = R(0.007f, 0.016f), lean = a + R(-1f, 1f);
                        var root = p + new Vector3(Mathf.Cos(a) * r, -0.06f, Mathf.Sin(a) * r);
                        var side = new Vector3(-Mathf.Sin(lean), 0f, Mathf.Cos(lean)) * w;
                        var way = new Vector3(Mathf.Cos(lean), 0f, Mathf.Sin(lean));
                        var bend = root + way * (R(0.05f, 0.2f) * tall) + Vector3.up * h;
                        var tip = bend + way * (R(0.08f, 0.35f) * tall) - Vector3.up * (h * R(-0.1f, 0.7f));
                        Two(sub, root - side, bend - side * 0.6f, root + side); Two(sub, root + side, bend - side * 0.6f, bend + side * 0.6f);
                        Two(sub, bend - side * 0.6f, tip, bend + side * 0.6f);
                    }
                }
                void Stem(Vector3 a, Vector3 b, float r0, float r1)
                {
                    Vector3 d = (b - a).normalized, x = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized, y = Vector3.Cross(x, d);
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 o = x * Mathf.Cos(k * 1.5708f) + y * Mathf.Sin(k * 1.5708f), o2 = x * Mathf.Cos((k + 1) * 1.5708f) + y * Mathf.Sin((k + 1) * 1.5708f);
                        Vector3 p0 = a + o * r0, p1 = a + o2 * r0, p2 = b + o2 * r1, p3 = b + o * r1;
                        bool turn = Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), o + o2) < 0f;
                        if (turn) { Tri(Twig, p0, p2, p1, o, o2, o2); Tri(Twig, p0, p3, p2, o, o, o2); }
                        else { Tri(Twig, p0, p1, p2, o, o2, o2); Tri(Twig, p0, p2, p3, o, o2, o); }
                    }
                }
                Vector3 Any(Vector3 way, float wild) => (way + new Vector3(R(-wild, wild), R(-wild, wild), R(-wild, wild))).normalized;
                void Bush(Vector3 p, Vector3 way, float tall, bool leaves)
                {
                    for (int k = 0; k < 7; k++)
                    {
                        Vector3 d = Any(way, 0.7f), mid = p + d * (tall * R(0.3f, 0.5f)), end = mid + Any(d + Vector3.up * 0.5f, 0.6f) * (tall * R(0.25f, 0.5f));
                        Stem(p - way * 0.1f, mid, 0.016f * tall, 0.01f * tall); Stem(mid, end, 0.01f * tall, 0.004f * tall);
                        for (int f = 0; f < 5; f++)
                        {
                            Vector3 o = Vector3.Lerp(mid, end, R(0f, 1f)), tip = o + Any(d, 1f) * (tall * R(0.1f, 0.3f));
                            Stem(o, tip, 0.005f * tall, 0.002f * tall);
                            if (!leaves) continue;
                            for (int l = 0; l < 7; l++)
                            {
                                Vector3 q = Vector3.Lerp(o, tip, R(0.2f, 1.1f)) + new Vector3(R(-0.06f, 0.06f), R(-0.06f, 0.06f), R(-0.06f, 0.06f)) * tall, e = Any(Vector3.zero, 1f) * R(0.035f, 0.07f), g = Any(Vector3.zero, 1f) * R(0.015f, 0.03f);
                                Two(l % 4 == 0 ? Straw : Green, q - g, q + e, q + g);
                            }
                        }
                    }
                }
                void Root(Vector3 p, Vector3 out_)
                {
                    float r = R(0.012f, 0.04f);
                    Vector3 d = (out_ + Vector3.up * 0.2f).normalized;
                    for (int k = 0; k < 5; k++)
                    {
                        Vector3 e = p + d * R(0.2f, 0.45f);
                        Stem(p, e, r, r * 0.72f);
                        p = e; r *= 0.72f;
                        d = Any(d * 0.5f + Vector3.down * 0.7f, 0.45f);
                    }
                }
                int s1 = Mathf.Min(sea.across - 1, s0 + Part);
                for (int s = s0; s < s1; s++)
                    for (int j = 0; j < sea.down - 1; j++)
                    {
                        int a = s * sea.down + j, b = a + 1, c = a + sea.down + 1, d = a + sea.down;
                        Vector3 pa = sea.at[a], pb = sea.at[b], pc = sea.at[c], pd = sea.at[d];
                        // the shorter diagonal: no long slivers across a step
                        bool other = (pa - pc).sqrMagnitude > (pb - pd).sqrMagnitude;
                        for (int half = 0; half < 2; half++)
                        {
                            int i = other ? (half == 0 ? a : b) : a, k = other ? (half == 0 ? b : c) : (half == 0 ? b : c), l = other ? d : (half == 0 ? c : d);
                            Vector3 x = sea.at[i], y = sea.at[k], z = sea.at[l], face;
                            // a, b, c and a, c, d run against du x dv
                            if (sea.sign > 0f) { (y, z) = (z, y); (k, l) = (l, k); }
                            face = Vector3.Cross(y - x, z - x);
                            if (face.sqrMagnitude < 1e-9f) continue;
                            face.Normalize();
                            float rock = (sea.rocky[i] + sea.rocky[k] + sea.rocky[l]) / 3f;
                            float speck = Mathf.PerlinNoise(x.x * 1.9f + 7f, (x.y + x.z) * 1.9f) - 0.5f;
                            bool level = face.y > 0.74f;
                            int sub = j < 7 || level && sea.high[i] < 0.6f && speck > -0.22f ? Turf
                                : rock + speck * 0.35f > 0.42f ? (Mathf.PerlinNoise(x.y * 0.33f + x.x * 0.1f, x.x * 0.05f + 3f) + speck * 0.3f > 0.6f ? Pale : Rock) : Soil;
                            // the breaks of rock stay sharp, earth is round
                            float hard = 0.15f + 0.6f * rock;
                            Tri(sub, x, y, z, Vector3.Lerp(sea.smooth[i], face, hard).normalized, Vector3.Lerp(sea.smooth[k], face, hard).normalized, Vector3.Lerp(sea.smooth[l], face, hard).normalized);
                        }
                        if (sea.crest[s].y < 1.2f) continue;
                        Vector3 up = sea.smooth[a], on = Vector3.Lerp(pa, pc, R(0f, 1f));
                        float q = sea.high[a], grow = Mathf.PerlinNoise(pa.x * 0.3f + 11f, (pa.y + pa.z) * 0.3f);
                        if (j < 9)
                        {
                            if (rnd.NextDouble() < 0.16) Tuft(on, R(0.8f, 1.6f), rnd.Next(4) == 0 ? Green : Straw);
                            if (j > 4 && rnd.NextDouble() < 0.025) Bush(on, (Vector3.up + up * 0.7f).normalized, R(0.8f, 1.9f), rnd.Next(3) > 0);
                            if (j > 5 && rnd.NextDouble() < 0.06) Root(on, new Vector3(up.x, 0.1f, up.z));
                            continue;
                        }
                        if (up.y > 0.35f && grow > 0.42f && rnd.NextDouble() < 0.085) Tuft(on, R(0.8f, 1.9f), rnd.Next(4) == 0 ? Green : Straw);
                        if (q < 0.65f && grow > 0.5f && rnd.NextDouble() < 0.006) Bush(on, (Vector3.up + up).normalized, R(0.7f, 1.7f), rnd.Next(3) > 0);
                        // what lies on the ledges, and the fall of stones at the foot: many small, few large
                        if (q > 0.46f && rnd.NextDouble() < 0.11f || up.y > 0.72f && rnd.NextDouble() < 0.03)
                        {
                            float u = R(0f, 1f), size = 0.14f + 0.36f * u * u + (q > 0.5f ? 1.25f * Mathf.Pow(u, 9f) : 0f);
                            Stone(rnd.Next(5) == 0 ? Pale : Rock, on + Vector3.down * (size * 0.12f), new Vector3(size * R(0.9f, 1.4f), size * R(0.55f, 0.9f), size), Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(R(-25f, 25f), R(0f, 360f), R(-25f, 25f)));
                        }
                    }
                // boulders that rolled on, on to the quay and into the water
                for (int k = 0; k < 4; k++)
                {
                    int s = rnd.Next(s0, s1);
                    if (sea.crest[s].y < 3f) continue;
                    float u = R(0f, 1f), size = 0.25f + 1.6f * u * u * u;
                    Vector3 p = sea.foot[s] + new Vector3(R(-0.6f, 0.6f), 0f, R(-0.4f, sea.foot[s].x < -76f ? 3.5f : 1.2f));
                    p.y = p.x < -75.5f && p.z > 25f ? -1.25f : 0.02f;
                    Stone(rnd.Next(5) == 0 ? Pale : Rock, p + Vector3.up * (size * 0.12f), new Vector3(size * R(0.9f, 1.5f), size * R(0.6f, 0.95f), size), Quaternion.Euler(R(-20f, 20f), R(0f, 360f), R(-20f, 20f)));
                }
                var uv = new Vector2[v.Count];
                for (int i = 0; i < uv.Length; i++)
                {
                    // one side for all three corners: with one each the picture was drawn out into stripes
                    int f = i - i % 3;
                    Vector3 m = Vector3.Cross(v[f + 1] - v[f], v[f + 2] - v[f]), p = v[i];
                    m = new Vector3(Mathf.Abs(m.x), Mathf.Abs(m.y), Mathf.Abs(m.z));
                    uv[i] = m.y >= m.x && m.y >= m.z ? new Vector2(p.x, p.z) : m.x >= m.z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
                }
                var mesh = new Mesh { name = "LR2 places cliff", hideFlags = HideFlags.DontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.SetUVs(0, uv);
                mesh.subMeshCount = t.Length;
                for (int i = 0; i < t.Length; i++) { mesh.SetTriangles(t[i], i); all += t[i].Count / 3; }
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                if (!RayTesting) mesh.UploadMeshData(true);
                map.owned.Add(mesh);
                Draw(map.home, "sea end", mesh, mats, true).GetComponent<MeshRenderer>().receiveShadows = true;
            }
        }

        private static Vector3[][] s_cutStones, s_smallStones;

        /// <summary>The same with a quarter of the triangles, for what is smaller than two hands.</summary>
        private static Vector3[][] SmallStones => s_smallStones ?? (s_smallStones = MakeStones(false));

        /// <summary>A dozen stones as rock breaks: a round body with flat cuts at all angles. Triangles as points, one metre across.</summary>
        private static Vector3[][] CutStones => s_cutStones ?? (s_cutStones = MakeStones(true));

        private static Vector3[][] MakeStones(bool fine)
        {
            const float T = 1.618034f;
            Vector3[] ico =
            {
                new Vector3(-1, T, 0), new Vector3(1, T, 0), new Vector3(-1, -T, 0), new Vector3(1, -T, 0), new Vector3(0, -1, T), new Vector3(0, 1, T),
                new Vector3(0, -1, -T), new Vector3(0, 1, -T), new Vector3(T, 0, -1), new Vector3(T, 0, 1), new Vector3(-T, 0, -1), new Vector3(-T, 0, 1),
            };
            int[] f = { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8, 3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            var rnd = new System.Random(4711);
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            var made = new Vector3[14][];
            for (int k = 0; k < made.Length; k++)
            {
                var cut = new (Vector3 n, float d)[9];
                for (int c = 0; c < cut.Length; c++) cut[c] = (new Vector3(R(-1f, 1f), R(-1f, 1f), R(-1f, 1f)).normalized, R(0.2f, 0.42f));
                float seed = R(0f, 90f);
                Vector3 Break(Vector3 p)
                {
                    p = p.normalized * 0.5f;
                    foreach (var (n, d) in cut) { float over = Vector3.Dot(p, n) - d; if (over > 0f) p -= n * over; }
                    return p * (0.94f + 0.14f * Mathf.PerlinNoise(p.x * 5f + seed, p.y * 5f + p.z * 3f + 20f));
                }
                var tri = new List<Vector3>();
                for (int i = 0; i < f.Length; i += 3)
                {
                    Vector3 a = ico[f[i]], b = ico[f[i + 1]], c = ico[f[i + 2]], ab = (a + b) * 0.5f, bc = (b + c) * 0.5f, ca = (c + a) * 0.5f;
                    foreach (var (x, y, z) in fine ? new[] { (a, ab, ca), (b, bc, ab), (c, ca, bc), (ab, bc, ca) } : new[] { (a, b, c) })
                    {
                        Vector3 p = Break(x), q = Break(y), r = Break(z);
                        if (Vector3.Dot(Vector3.Cross(q - p, r - p), p + q + r) < 0f) (q, r) = (r, q);
                        tri.Add(p); tri.Add(q); tri.Add(r);
                    }
                }
                made[k] = tri.ToArray();
            }
            return made;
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
