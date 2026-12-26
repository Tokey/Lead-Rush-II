using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>
        /// The terrain lays its pictures from above, so on the hill map's slopes they were drawn out into combed streaks. A skin
        /// lies over every slope with the terrain's own ground pictures laid from the side each facet faces, in soft irregular
        /// patches of soil, mud and leaf litter. It stays within a finger of the heights (the collider) where anyone can walk,
        /// breaks into clods only on the steep faces (never more than a hand out, and under the ground again towards the crest),
        /// and goes under the terrain where the ground is level. Stones and dry grass lie on it.
        /// </summary>
        private static void BuildBanks(Scene_ map)
        {
            foreach (var root in map.scene.GetRootGameObjects())
                foreach (var terrain in root.GetComponentsInChildren<Terrain>(false))
                    Banks(map, terrain);
        }

        private static void Banks(Scene_ map, Terrain terrain)
        {
            const float Step = 0.5f;
            var data = terrain.terrainData;
            Vector3 o = terrain.transform.position, size = data.size;
            int nx = Mathf.CeilToInt(size.x / Step), nz = Mathf.CeilToInt(size.z / Step);
            var pts = new Vector3[nx + 1, nz + 1];
            var on = new float[nx + 1, nz + 1];      // how much of a slope: the skin is over the terrain where this is over 0
            var bare = new bool[nx + 1, nz + 1];     // a slope nobody walks on
            var rnd = new System.Random(WallBreach.StableHash(map.name + " banks"));
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            float ox = R(0f, 40f);
            float Steep(float x, float z) => data.GetSteepness((x - o.x) / size.x, (z - o.z) / size.z);
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                {
                    // the corners are moved about first and the height read where they land, so no corner dips under
                    bool rim = i == 0 || j == 0 || i == nx || j == nz;
                    float u = i / (float)nx + (rim ? 0f : R(-0.3f, 0.3f) / nx), w = j / (float)nz + (rim ? 0f : R(-0.3f, 0.3f) / nz);
                    var p = new Vector3(o.x + u * size.x, 0f, o.z + w * size.z);
                    p.y = o.y + data.GetInterpolatedHeight(u, w);
                    float slope = data.GetSteepness(u, w);
                    on[i, j] = Mathf.InverseLerp(9f, 15f, slope);
                    if (on[i, j] <= 0f) { p.y -= 0.1f; pts[i, j] = p; continue; }
                    Vector3 n = data.GetInterpolatedNormal(u, w);
                    bare[i, j] = slope > 20f && !UnityEngine.AI.NavMesh.SamplePosition(p, out _, 0.7f, UnityEngine.AI.NavMesh.AllAreas);
                    float off = 0.03f;
                    if (bare[i, j])
                    {
                        // towards the crest the ground above lies flatter: the clods stop short of it
                        var uphill = new Vector3(-n.x, 0f, -n.z).normalized;
                        float below = Mathf.Min(Steep(p.x + uphill.x * 0.8f, p.z + uphill.z * 0.8f), Steep(p.x + uphill.x * 1.7f, p.z + uphill.z * 1.7f));
                        float face = Mathf.InverseLerp(20f, 36f, slope) * Mathf.InverseLerp(14f, 30f, below);
                        float big = Mathf.PerlinNoise(p.x * 0.45f + ox, p.z * 0.45f), small = Mathf.PerlinNoise(p.x * 1.5f, p.z * 1.5f + ox);
                        float ledge = Mathf.PerlinNoise(p.y * 1.7f + ox, (p.x + p.z) * 0.12f);
                        off = Mathf.Lerp(0.03f, Mathf.Clamp(-0.09f + big * 0.16f + small * 0.11f + ledge * 0.1f, 0.03f, 0.17f), face);
                    }
                    pts[i, j] = p + n * off;
                }

            // the kinds of ground: the terrain's own layers as painted, then dry grass over litter and dark damp soil
            var layers = data.terrainLayers;
            var src = map.Gravel;
            if (src == null || layers.Length == 0) return;
            int painted = Mathf.Min(layers.Length, 3), kinds = painted + 2;
            var skins = new Material[kinds];
            for (int k = 0; k < painted; k++) skins[k] = SlopeMaterial(map, src, layers[k], Color.white);
            int litter = 0;
            for (int k = 0; k < painted; k++) if (layers[k].name == "TL_ForestFloor") litter = k;
            skins[painted] = SlopeMaterial(map, src, layers[litter], new Color(1.12f, 1.02f, 0.82f));
            skins[painted + 1] = SlopeMaterial(map, src, layers[litter], new Color(0.8f, 0.77f, 0.74f));
            var alpha = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
            int Kind(float x, float z)
            {
                // the edges between the kinds wander by a metre and are ragged
                float qx = x + (Mathf.PerlinNoise(x * 0.9f, z * 0.9f + ox) - 0.5f) * 2.4f + R(-0.45f, 0.45f);
                float qz = z + (Mathf.PerlinNoise(x * 0.9f + ox, z * 0.9f) - 0.5f) * 2.4f + R(-0.45f, 0.45f);
                float dry = Mathf.PerlinNoise(qx * 0.21f + ox, qz * 0.21f + 5f), damp = Mathf.PerlinNoise(qx * 0.17f + 9f, qz * 0.17f + ox);
                int ax = Mathf.Clamp((int)((qx - o.x) / size.x * data.alphamapWidth), 0, data.alphamapWidth - 1);
                int az = Mathf.Clamp((int)((qz - o.z) / size.z * data.alphamapHeight), 0, data.alphamapHeight - 1);
                int best = 0;
                for (int k = 1; k < painted; k++) if (alpha[az, ax, k] > alpha[az, ax, best]) best = k;
                if (layers[best].name == "TL_OldConcrete") return -1;
                if (dry > 0.62f) return painted;
                if (damp > 0.62f) return painted + 1;
                return best;
            }

            const int Block = 60;     // squares of about 30 m, so what is out of sight is dropped
            // smooth over the grid: flat facets read as a chequer
            var normal = new Vector3[nx + 1, nz + 1];
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                    normal[i, j] = Vector3.Cross(pts[i, Mathf.Min(nz, j + 1)] - pts[i, Mathf.Max(0, j - 1)], pts[Mathf.Min(nx, i + 1), j] - pts[Mathf.Max(0, i - 1), j]).normalized;
            var v = new List<Vector3>();
            var nr = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>[kinds];
            for (int k = 0; k < kinds; k++) tri[k] = new List<int>();
            int tris = 0;
            var corner = new int[Block + 1, Block + 1];
            int Corner(int i, int j, int bx, int bz)
            {
                if (corner[i - bx, j - bz] > 0) return corner[i - bx, j - bz] - 1;
                v.Add(pts[i, j]); nr.Add(normal[i, j]); uv.Add(new Vector2(pts[i, j].x, pts[i, j].z));
                corner[i - bx, j - bz] = v.Count;
                return v.Count - 1;
            }
            void Face(int a, int b, int c, bool steep)
            {
                Vector3 mid = (v[a] + v[b] + v[c]) / 3f;
                int kind = Kind(mid.x, mid.z);
                if (kind < 0)
                {
                    if (!steep) return;      // paving: the terrain's own shows
                    kind = painted + 1;
                }
                var t = tri[kind];
                t.Add(a); t.Add(b); t.Add(c);
            }
            for (int bx = 0; bx < nx; bx += Block)
                for (int bz = 0; bz < nz; bz += Block)
                {
                    v.Clear(); nr.Clear(); uv.Clear(); System.Array.Clear(corner, 0, corner.Length);
                    foreach (var t in tri) t.Clear();
                    for (int i = bx; i < Mathf.Min(nx, bx + Block); i++)
                        for (int j = bz; j < Mathf.Min(nz, bz + Block); j++)
                        {
                            if (on[i, j] + on[i + 1, j] + on[i, j + 1] + on[i + 1, j + 1] <= 0f) continue;
                            int a = Corner(i, j, bx, bz), b = Corner(i, j + 1, bx, bz), c = Corner(i + 1, j + 1, bx, bz), d = Corner(i + 1, j, bx, bz);
                            bool steep = on[i, j] + on[i + 1, j] + on[i, j + 1] + on[i + 1, j + 1] > 1f;
                            Face(a, b, c, steep);
                            Face(a, c, d, steep);
                        }
                    if (v.Count == 0) continue;
                    var mesh = new Mesh { name = "LR2 places bank", hideFlags = HideFlags.DontSave, indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                    mesh.SetVertices(v);
                    mesh.SetNormals(nr);
                    mesh.SetUVs(0, uv);
                    mesh.subMeshCount = kinds;
                    for (int k = 0; k < kinds; k++) { mesh.SetTriangles(tri[k], k); tris += tri[k].Count / 3; }
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    mesh.UploadMeshData(true);
                    map.owned.Add(mesh);
                    var r = Draw(map.home, "bank", mesh, skins, false).GetComponent<MeshRenderer>();
                    // made after the weather collected its surfaces: asked for the copies that get wet
                    var wet = new Material[kinds];
                    for (int k = 0; k < kinds; k++) wet[k] = WeatherSystem.WetVersionOf(skins[k], r.bounds);
                    r.sharedMaterials = wet;
                }
            if (tris > 0) map.log.Append($" banks ({tris} triangles);");
            BankLitter(map, terrain, pts, on, bare);
        }

        /// <summary>A lit surface with the pictures of a terrain layer, laid from three sides like the gravel it is copied from.</summary>
        private static Material SlopeMaterial(Scene_ map, Material src, TerrainLayer layer, Color shade)
        {
            var m = new Material(src) { name = "LR2 places slope " + layer.name, hideFlags = HideFlags.DontSave };
            map.owned.Add(m);
            m.SetTexture("_BaseColorMap", layer.diffuseTexture);
            if (layer.normalMapTexture != null) m.SetTexture("_NormalMap", layer.normalMapTexture);
            Color tint = layer.diffuseRemapMax;
            m.SetColor("_BaseColor", new Color(tint.r * shade.r, tint.g * shade.g, tint.b * shade.b, 1f));
            m.SetFloat("_TexWorldScale", 1f / Mathf.Max(0.5f, layer.tileSize.x));
            if (m.HasProperty("_SmoothnessRemapMax")) m.SetFloat("_SmoothnessRemapMax", 0.16f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);
            if (m.HasProperty("_NormalScale")) m.SetFloat("_NormalScale", 1.5f);
            return m;
        }

        /// <summary>Stones bedded in the slopes and clumps of dry grass, in runs and patches. Stones larger than a fist only
        /// where nobody walks, and none stands further out than a foot.</summary>
        private static void BankLitter(Scene_ map, Terrain terrain, Vector3[,] pts, float[,] on, bool[,] bare)
        {
            int nx = pts.GetLength(0) - 1, nz = pts.GetLength(1) - 1;
            var rnd = new System.Random(WallBreach.StableHash(map.name + " rocks"));
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            var stone = map.Tinted(map.Pale ?? map.Gravel, new Color(0.56f, 0.52f, 0.46f), 0.08f);
            var earth = map.Tinted(map.Gravel, new Color(0.6f, 0.55f, 0.5f), 0.05f);
            var straw = map.Tinted(map.Ground ?? map.Gravel, new Color(1.15f, 0.95f, 0.55f), 0.03f);
            var sage = map.Tinted(map.Ground ?? map.Gravel, new Color(0.38f, 0.42f, 0.24f), 0.03f);
            foreach (var m in new[] { straw, sage })
            {
                if (m.HasProperty("_NormalScale")) m.SetFloat("_NormalScale", 0f);
                m.DisableKeyword("_DETAIL_MAP");
            }
            var sources = new List<Mesh>();
            var stones = new Mesh[5];
            var tufts = new Mesh[3];
            s_keepReadable = true;
            for (int i = 0; i < stones.Length; i++)
            {
                var b = new Builder(1, 810 + i);
                b.Chunk(0, Vector3.zero, new Vector3(1f, 0.55f, 0.8f), Quaternion.identity, 0.2f);
                sources.Add(stones[i] = b.Make("LR2 places slope stone"));
            }
            for (int i = 0; i < tufts.Length; i++)
            {
                var b = new Builder(1, 830 + i);
                for (int k = 0; k < 40; k++)
                {
                    float a = b.R(0f, 6.2832f), r = b.R(0f, 0.19f), high = b.R(0.09f, 0.34f), w = b.R(0.006f, 0.014f);
                    var foot = new Vector3(Mathf.Cos(a) * r, -0.03f, Mathf.Sin(a) * r);
                    var side = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * w;
                    var tip = foot + new Vector3(Mathf.Cos(a) * b.R(0.03f, 0.24f), high, Mathf.Sin(a) * b.R(0.03f, 0.24f));
                    b.Tri(0, foot - side, tip, foot + side);
                    b.Tri(0, foot - side, foot + side, tip);
                }
                sources.Add(tufts[i] = b.Make("LR2 places slope grass"));
            }
            s_keepReadable = false;
            map.owned.AddRange(sources);

            var data = terrain.terrainData;
            Vector3 o = terrain.transform.position, size = data.size, middle = o + size * 0.5f;
            var merge = new Merge();
            int nStone = 0, nTuft = 0;
            var pale = new[] { stone };
            var brown = new[] { earth };
            var dry = new[] { straw };
            var green = new[] { sage };
            for (int i = 1; i < nx; i++)
                for (int j = 1; j < nz; j++)
                {
                    if (on[i, j] < 0.5f) continue;
                    Vector3 p = pts[i, j] + new Vector3(R(-0.25f, 0.25f), 0f, R(-0.25f, 0.25f));
                    float u = (p.x - o.x) / size.x, w = (p.z - o.z) / size.z;
                    // on the skin where it stands out, else on the terrain under the shifted point
                    if (!bare[i, j]) p.y = o.y + data.GetInterpolatedHeight(u, w) + 0.03f;
                    Vector3 n = data.GetInterpolatedNormal(u, w);
                    var turn = Quaternion.FromToRotation(Vector3.up, n) * Quaternion.Euler(R(-14f, 14f), R(0f, 360f), R(-14f, 14f));
                    float patch = Mathf.PerlinNoise(p.x * 0.45f + 3f, p.z * 0.45f + 8f);
                    if (rnd.NextDouble() < (patch > 0.55f ? 0.42 : 0.05))
                    {
                        float s = R(0f, 1f);
                        s = bare[i, j] ? 0.05f + s * s * s * 0.45f : 0.025f + s * s * s * 0.07f;
                        merge.Add(middle, stones[rnd.Next(stones.Length)], rnd.Next(3) == 0 ? pale : brown,
                            Matrix4x4.TRS(p - n * (s * 0.1f), turn, new Vector3(s, s * R(0.7f, 1.1f), s)), false);
                        nStone++;
                    }
                    float grass = Mathf.PerlinNoise(p.x * 0.3f + 17f, p.z * 0.3f + 2f);
                    if (nTuft < 5000 && rnd.NextDouble() < (grass > 0.5f ? (bare[i, j] ? 0.42 : 0.1) : 0.015))
                    {
                        merge.Add(middle, tufts[rnd.Next(tufts.Length)], rnd.Next(5) == 0 ? green : dry,
                            Matrix4x4.TRS(p, Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.4f)) * Quaternion.Euler(0f, R(0f, 360f), 0f), Vector3.one * (bare[i, j] ? R(0.8f, 1.6f) : R(0.6f, 1.1f))), false);
                        nTuft++;
                    }
                }
            merge.Draw(map, "bank");
            map.later.Add(() => map.later.Add(() => { foreach (var m in sources) Object.Destroy(m); }));
            map.log.Append($" {nStone} stones and {nTuft} tufts on the slopes;");
        }
    }
}
