using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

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
            // drawn four pixels coarse, the terrain poked through the skin in pale streaks and saw teeth. Drawing only.
            terrain.heightmapPixelError = 1f;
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
                    // Not in the yards: on gently uneven ground the skin lay here and there over the floor as dark sheets with the
                    // straight edges of its triangles. Nothing streaks there.
                    if (Mends && on[i, j] > 0f && slope < 24f && p.y < 2.5f && UnityEngine.AI.NavMesh.SamplePosition(p, out _, 1f, UnityEngine.AI.NavMesh.AllAreas)) on[i, j] = 0f;
                    if (on[i, j] <= 0f) { p.y -= 0.1f; pts[i, j] = p; continue; }
                    Vector3 n = data.GetInterpolatedNormal(u, w);
                    bare[i, j] = slope > 20f && !UnityEngine.AI.NavMesh.SamplePosition(p, out _, 0.7f, UnityEngine.AI.NavMesh.AllAreas);
                    float off = 0.045f;
                    if (bare[i, j])
                    {
                        // towards the crest the ground above lies flatter: the clods stop short of it
                        var uphill = new Vector3(-n.x, 0f, -n.z).normalized;
                        float below = Mathf.Min(Steep(p.x + uphill.x * 0.8f, p.z + uphill.z * 0.8f), Steep(p.x + uphill.x * 1.7f, p.z + uphill.z * 1.7f));
                        float face = Mathf.InverseLerp(20f, 36f, slope) * Mathf.InverseLerp(14f, 30f, below);
                        float big = Mathf.PerlinNoise(p.x * 0.45f + ox, p.z * 0.45f), small = Mathf.PerlinNoise(p.x * 1.5f, p.z * 1.5f + ox);
                        float ledge = Mathf.PerlinNoise(p.y * 1.7f + ox, (p.x + p.z) * 0.12f);
                        off = Mathf.Lerp(0.045f, Mathf.Clamp(-0.09f + big * 0.16f + small * 0.11f + ledge * 0.1f, 0.045f, 0.17f), face);
                    }
                    pts[i, j] = p + n * off;
                }

            // one ground under it all (the terrain's own leaf litter): a choice per triangle drew saw teeth. The other kinds of
            // ground lie on it as soft-edged patches.
            var layers = data.terrainLayers;
            var src = map.Gravel;
            if (src == null || layers.Length == 0) return;
            int litter = 0;
            for (int k = 0; k < layers.Length; k++) if (layers[k].name == "TL_ForestFloor") litter = k;
            var skins = new[] { SlopeMaterial(map, src, layers[litter], HillCover ? new Color(1.18f, 1.12f, 1f) : new Color(0.92f, 0.9f, 0.86f)) };
            const int Block = 60;     // squares of about 30 m, so what is out of sight is dropped
            // smooth over the grid: flat facets read as a chequer
            var normal = new Vector3[nx + 1, nz + 1];
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                    normal[i, j] = Vector3.Cross(pts[i, Mathf.Min(nz, j + 1)] - pts[i, Mathf.Max(0, j - 1)], pts[Mathf.Min(nx, i + 1), j] - pts[Mathf.Max(0, i - 1), j]).normalized;
            var v = new List<Vector3>();
            var nr = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            int tris = 0;
            var corner = new int[Block + 1, Block + 1];
            var loose = new Builder(2, 7717);
            int torn = 0;
            int Corner(int i, int j, int bx, int bz)
            {
                if (corner[i - bx, j - bz] > 0) return corner[i - bx, j - bz] - 1;
                v.Add(pts[i, j]); nr.Add(normal[i, j]); uv.Add(new Vector2(pts[i, j].x, pts[i, j].z));
                corner[i - bx, j - bz] = v.Count;
                return v.Count - 1;
            }
            // A square where the skin runs out. Cut into small pieces whose heights go up and down, so that it meets the ground in a
            // crumbled line of tongues and holes and not along the sides of the grid; loose stones lie along it where people walk.
            // Along a side shared with a whole square it stays straight, so no crack opens.
            void TornCell(int i, int j)
            {
                const int N = 5;
                Vector3 a = pts[i, j], b = pts[i, j + 1], c = pts[i + 1, j + 1], d = pts[i + 1, j];
                float fa = on[i, j] > 0f ? 1f : 0f, fb = on[i, j + 1] > 0f ? 1f : 0f, fc = on[i + 1, j + 1] > 0f ? 1f : 0f, fd = on[i + 1, j] > 0f ? 1f : 0f;
                Vector3 At(float s, float q, out float f)
                {
                    f = Mathf.Lerp(Mathf.Lerp(fa, fd, s), Mathf.Lerp(fb, fc, s), q);
                    var p = Vector3.Lerp(Vector3.Lerp(a, d, s), Vector3.Lerp(b, c, s), q);
                    float ground = o.y + data.GetInterpolatedHeight((p.x - o.x) / size.x, (p.z - o.z) / size.z);
                    float crumbs = (Mathf.PerlinNoise(p.x * 4.3f, p.z * 4.3f) - 0.5f) * 0.17f + (Mathf.PerlinNoise(p.x * 13f + 9f, p.z * 13f) - 0.5f) * 0.08f;
                    p.y = Mathf.Lerp(p.y, ground + Mathf.Lerp(-0.1f, 0.045f, f) + crumbs, 4f * f * (1f - f));
                    return p;
                }
                int k = v.Count;
                for (int y = 0; y <= N; y++)
                    for (int x = 0; x <= N; x++)
                    {
                        float s = x / (float)N, q = y / (float)N;
                        var p = At(s, q, out _);
                        v.Add(p);
                        nr.Add(Vector3.Lerp(Vector3.Lerp(normal[i, j], normal[i + 1, j], s), Vector3.Lerp(normal[i, j + 1], normal[i + 1, j + 1], s), q).normalized);
                        uv.Add(new Vector2(p.x, p.z));
                    }
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        int e = k + y * (N + 1) + x, g = e + N + 1;
                        t.Add(e); t.Add(g); t.Add(g + 1);
                        t.Add(e); t.Add(g + 1); t.Add(e + 1);
                    }
                if (!UnityEngine.AI.NavMesh.SamplePosition(a, out _, 2.5f, UnityEngine.AI.NavMesh.AllAreas)) return;
                for (int n = 0; n < 14; n++)
                {
                    var p = At(loose.R(0f, 1f), loose.R(0f, 1f), out float f);
                    if (Mathf.Abs(f - 0.65f) > 0.3f) continue;
                    float big = loose.R(0.012f, 0.04f) * (loose.rng.Next(9) == 0 ? 2.2f : 1f);
                    p.y = o.y + data.GetInterpolatedHeight((p.x - o.x) / size.x, (p.z - o.z) / size.z) + big * 0.25f;
                    loose.Box(loose.rng.Next(3) == 0 ? 1 : 0, p, new Vector3(big * 1.5f, big * 0.8f, big), Quaternion.Euler(loose.R(-20f, 20f), loose.R(0f, 360f), loose.R(-20f, 20f)), 0.45f);
                }
            }
            for (int bx = 0; bx < nx; bx += Block)
                for (int bz = 0; bz < nz; bz += Block)
                {
                    v.Clear(); nr.Clear(); uv.Clear(); t.Clear(); System.Array.Clear(corner, 0, corner.Length);
                    for (int i = bx; i < Mathf.Min(nx, bx + Block); i++)
                        for (int j = bz; j < Mathf.Min(nz, bz + Block); j++)
                        {
                            if (on[i, j] + on[i + 1, j] + on[i, j + 1] + on[i + 1, j + 1] <= 0f) continue;
                            if (Mends && (on[i, j] <= 0f || on[i + 1, j] <= 0f || on[i, j + 1] <= 0f || on[i + 1, j + 1] <= 0f)) { TornCell(i, j); torn++; continue; }
                            int a = Corner(i, j, bx, bz), b = Corner(i, j + 1, bx, bz), c = Corner(i + 1, j + 1, bx, bz), d = Corner(i + 1, j, bx, bz);
                            t.Add(a); t.Add(b); t.Add(c);
                            t.Add(a); t.Add(c); t.Add(d);
                        }
                    if (v.Count == 0) continue;
                    var mesh = new Mesh { name = "LR2 places bank", hideFlags = HideFlags.DontSave, indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                    mesh.SetVertices(v);
                    mesh.SetNormals(nr);
                    mesh.SetUVs(0, uv);
                    mesh.SetTriangles(t, 0);
                    tris += t.Count / 3;
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    mesh.UploadMeshData(true);
                    map.owned.Add(mesh);
                    var r = Draw(map.home, "bank", mesh, skins, false).GetComponent<MeshRenderer>();
                    // made after the weather collected its surfaces: asked for the copies that get wet
                    r.sharedMaterial = WeatherSystem.WetVersionOf(skins[0], r.bounds);
                    r.renderingLayerMask |= PatchLayer;
                }
            if (loose.Verts > 0 && map.Concrete != null)
            {
                var mesh = loose.Make("LR2 places bank stones");
                map.owned.Add(mesh);
                Draw(map.home, "bank stones", mesh, new[] { map.Dirt ?? map.Concrete, map.Concrete }, false);
            }
            if (tris > 0) map.log.Append($" banks ({tris} triangles, {torn} torn squares);");
            BankPatches(map, terrain, pts, normal, on);
            BankLitter(map, terrain, pts, on, bare);
        }

        // off: the thinner cover and the closer tones of 12-26 morning
        private static bool HillCover => Part("-lr2NoHillCover");

        /// <summary>What ties the clumps together and gives the slope a shape from across the map, only where nobody walks:
        /// a low sward of short grass in wide drifts, pale and green, and ledges of bedded rock in broken bands along the
        /// height. Nothing stands more than a hand or two out of the ground.</summary>
        private static void Cover(Scene_ map, Terrain terrain, Merge merge, List<Mesh> sources, Vector3[,] pts, float[,] on, bool[,] bare, Mesh[] stones)
        {
            var rnd = new System.Random(WallBreach.StableHash(map.name + " cover"));
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            var grass = map.Ground ?? map.Gravel;
            var straw = map.Tinted(grass, new Color(1.55f, 1.42f, 1.0f), 0.02f);
            var olive = map.Tinted(grass, new Color(0.9f, 1.15f, 0.5f), 0.02f);
            var dead = map.Tinted(grass, new Color(1.2f, 0.92f, 0.62f), 0.02f);
            var rock = map.Tinted(map.Pale ?? map.Gravel, new Color(0.9f, 0.84f, 0.72f), 0.06f);
            foreach (var m in new[] { straw, olive, dead })
            {
                if (m.HasProperty("_NormalScale")) m.SetFloat("_NormalScale", 0f);
                m.DisableKeyword("_DETAIL_MAP");
            }
            var mats = new[] { new[] { straw }, new[] { olive }, new[] { dead } };
            var pale = new[] { rock };
            var sward = new Mesh[3];
            s_keepReadable = true;
            for (int i = 0; i < sward.Length; i++)
            {
                var b = new Builder(1, 870 + i);
                for (int k = 0; k < 34; k++)      // blades narrow enough not to look like cut paper from near
                {
                    float a = b.R(0f, 6.2832f), r = Mathf.Sqrt(b.R(0f, 1f)) * 0.42f, high = b.R(0.06f, 0.17f), lean = b.R(0f, 6.2832f);
                    var foot = new Vector3(Mathf.Cos(a) * r, -0.04f, Mathf.Sin(a) * r);
                    var side = new Vector3(-Mathf.Sin(lean), 0f, Mathf.Cos(lean)) * b.R(0.004f, 0.010f);
                    var tip = foot + new Vector3(Mathf.Cos(lean), 0f, Mathf.Sin(lean)) * b.R(0.04f, 0.2f) + Vector3.up * high;
                    b.Tri(0, foot - side, tip, foot + side); b.Tri(0, foot - side, foot + side, tip);
                }
                sources.Add(sward[i] = b.Make("LR2 places sward"));
            }
            s_keepReadable = false;
            foreach (var m in sward) map.owned.Add(m);

            var data = terrain.terrainData;
            Vector3 o = terrain.transform.position, size = data.size, middle = o + size * 0.5f;
            int nx = pts.GetLength(0) - 1, nz = pts.GetLength(1) - 1, nSward = 0, nRock = 0;
            // nobody walks there (the hill has walking mesh of its own behind the walls, which no way leads to)
            var walk = new Reach(new Vector3(0f, 0f, 0f));
            for (int i = 1; i < nx; i++)
                for (int j = 1; j < nz; j++)
                {
                    if (on[i, j] < 0.5f) continue;
                    Vector3 p = pts[i, j] + new Vector3(R(-0.25f, 0.25f), 0f, R(-0.25f, 0.25f));
                    float u = (p.x - o.x) / size.x, w = (p.z - o.z) / size.z;
                    Vector3 n = data.GetInterpolatedNormal(u, w);
                    // ledges run level along the hill, broken up
                    float band = Mathf.PerlinNoise(p.y * 1.15f + 5f, (p.x + p.z) * 0.05f), broken = Mathf.PerlinNoise(p.x * 0.3f + 9f, p.z * 0.3f + 4f);
                    if (nRock < 900 && band > 0.56f && broken > 0.46f && rnd.NextDouble() < 0.3)
                    {
                        if (walk.Walked(p)) continue;
                        float s = R(0.3f, 0.95f);
                        var level = Vector3.Cross(n, Vector3.up).normalized;
                        var turn = Quaternion.LookRotation(Vector3.Cross(level, n), n) * Quaternion.Euler(R(-12f, 12f), R(-18f, 18f), R(-10f, 10f));
                        merge.Add(middle, stones[rnd.Next(stones.Length)], pale, Matrix4x4.TRS(p - n * (s * 0.06f), turn, new Vector3(s * 1.3f, s * R(0.35f, 0.55f), s * 0.6f)), false);
                        nRock++;
                        continue;
                    }
                    float drift = Mathf.PerlinNoise(p.x * 0.11f + 41f, p.z * 0.11f + 13f);
                    if (nSward >= 7000 || drift < 0.36f || rnd.NextDouble() > (drift > 0.52f ? 0.55 : 0.2) || walk.Walked(p)) continue;
                    float kind = Mathf.PerlinNoise(p.x * 0.09f + 3f, p.z * 0.09f + 27f) + R(-0.08f, 0.08f);
                    merge.Add(middle, sward[rnd.Next(sward.Length)], mats[kind > 0.56f ? 1 : kind < 0.4f ? 2 : 0],
                        Matrix4x4.TRS(p, Quaternion.FromToRotation(Vector3.up, n) * Quaternion.Euler(0f, R(0f, 360f), 0f), new Vector3(R(0.8f, 1.5f), R(0.7f, 1.5f), R(0.8f, 1.5f))), false);
                    nSward++;
                }
            map.log.Append($" {nSward} sward mats and {nRock} ledge rocks ({walk.Pieces} pieces of walking mesh, {walk.Asked} ways asked);");
        }

        // the ground patches fall on the slopes and the terrain only, never on the walls and crates at their foot
        private const uint PatchLayer = 1u << 14;

        /// <summary>Large soft-edged patches of mud, dry straw, damp soil and pale stony earth over the hill, projected square
        /// onto each slope with the layers' own photographs, so no edge follows the triangles and nothing is stretched.</summary>
        private static void BankPatches(Scene_ map, Terrain terrain, Vector3[,] pts, Vector3[,] normal, float[,] on)
        {
            Material source = null;
            foreach (var root in map.scene.GetRootGameObjects())
                foreach (var d in root.GetComponentsInChildren<DecalProjector>(false))
                    if (d.material != null && d.material.name.Contains("StainSoil")) { source = d.material; break; }
            if (source == null) return;
            terrain.renderingLayerMask |= PatchLayer;
            var layers = terrain.terrainData.terrainLayers;
            TerrainLayer Named(string n) { foreach (var l in layers) if (l.name == n) return l; return layers[0]; }
            var litter = Named("TL_ForestFloor");
            // mud, dry straw, damp, pale stony earth: the large changes of colour a real hillside has
            var kinds = new (TerrainLayer layer, Color shade, float metres)[]
            {
                (Named("TL_Mud"), new Color(0.9f, 0.86f, 0.8f), 6f), (litter, new Color(1.75f, 1.55f, 1.05f), 7f),
                (litter, new Color(0.55f, 0.55f, 0.5f), 5.5f), (Named("TL_OldConcrete"), new Color(0.6f, 0.53f, 0.42f), 4.5f),
            };
            // further apart in tone, and a green one: from 30 m the small differences ran into one brown
            if (HillCover)
                kinds = new (TerrainLayer layer, Color shade, float metres)[]
                {
                    (Named("TL_Mud"), new Color(0.72f, 0.66f, 0.6f), 6f), (litter, new Color(2.5f, 2.15f, 1.25f), 7f),
                    (litter, new Color(0.95f, 1.3f, 0.55f), 6.5f), (Named("TL_OldConcrete"), new Color(0.95f, 0.86f, 0.68f), 4.5f),
                };
            var mats = new Material[kinds.Length * 2];
            for (int k = 0; k < mats.Length; k++)
            {
                var kind = kinds[k / 2];
                // made once a session: a quarter of a second otherwise on every load of the hill map
                if (s_patches[k] == null) s_patches[k] = Patch(kind.layer, kind.shade, kind.metres, k * 17 + 3);      // the switch is for the whole run
                var picture = s_patches[k];
                var m = new Material(source) { name = "LR2 places ground patch", hideFlags = HideFlags.DontSave };
                m.SetTexture("_BaseColorMap", picture);
                m.SetColor("_BaseColor", Color.white);
                if (m.HasProperty("_NormalMap")) m.SetTexture("_NormalMap", null);
                if (m.HasProperty("_MaskMap")) m.SetTexture("_MaskMap", null);
                map.owned.Add(m);
                mats[k] = m;
            }
            int nx = pts.GetLength(0) - 1, nz = pts.GetLength(1) - 1, made = 0;
            var rnd = new System.Random(WallBreach.StableHash(map.name + " patches"));
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            int Every = HillCover ? 6 : 7;     // squares of half a metre: one patch each three and a half metres
            // thinned evenly when the hill is large: a cap alone left its far end bare
            int Most = HillCover ? 560 : 420;
            int cells = 0, all = 0;
            for (int i = 0; i < nx; i += 2) for (int j = 0; j < nz; j += 2) { all++; if (on[i, j] > 0f) cells++; }
            float keep = Mathf.Min(1f, Most / Mathf.Max(1f, nx / (float)Every * (nz / (float)Every) * cells / Mathf.Max(1, all)));
            for (int i = 0; i < nx; i += Every)
                for (int j = 0; j < nz; j += Every)
                {
                    int a = Mathf.Min(nx, i + rnd.Next(Every)), b = Mathf.Min(nz, j + rnd.Next(Every));
                    if (on[a, b] <= 0f || made >= Most + 40 || rnd.NextDouble() > keep) continue;
                    Vector3 p = pts[a, b], n = normal[a, b];
                    // kinds gather in large areas
                    float area = Mathf.PerlinNoise(p.x * 0.07f + 31f, p.z * 0.07f + p.y * 0.1f);
                    int kind = Mathf.Clamp((int)((area - 0.25f) * 8f) + rnd.Next(-1, 2), 0, kinds.Length - 1);
                    float size = kinds[kind].metres * R(0.7f, 1.15f);
                    var spin = Quaternion.AngleAxis(R(0f, 360f), n) * Vector3.Cross(n, Vector3.right);
                    var go = new GameObject("LR2 places patch");
                    go.SetActive(false);
                    go.transform.SetParent(map.home, false);
                    go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(-n, spin));
                    var dp = go.AddComponent<DecalProjector>();
                    dp.material = mats[kind * 2 + rnd.Next(2)];
                    dp.size = new Vector3(size, size * R(0.6f, 1f), 1.1f);
                    dp.pivot = Vector3.zero;
                    dp.fadeFactor = R(0.7f, 0.95f);
                    dp.drawDistance = 110f;
                    dp.decalLayerMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)PatchLayer;
                    go.SetActive(true);
                    made++;
                }
            map.log.Append($" {made} ground patches;");
        }

        private static readonly Texture2D[] s_patches = new Texture2D[8];

        /// <summary>A layer's photograph, tinted, with a soft ragged blob for its alpha.</summary>
        private static Texture2D Patch(TerrainLayer layer, Color shade, float metres, int seed)
        {
            const int Size = 512;
            var rt = RenderTexture.GetTemporary(Size, Size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var was = RenderTexture.active;
            float tiles = Mathf.Max(1f, Mathf.Round(metres / Mathf.Max(0.5f, layer.tileSize.x)));
            Graphics.Blit(layer.diffuseTexture, rt, new Vector2(tiles, tiles), new Vector2(seed * 0.137f, seed * 0.311f));
            RenderTexture.active = rt;
            var t = new Texture2D(Size, Size, TextureFormat.RGBA32, true, false) { name = "LR2 places ground patch", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
            t.ReadPixels(new Rect(0, 0, Size, Size), 0, 0, false);
            RenderTexture.active = was;
            RenderTexture.ReleaseTemporary(rt);
            var px = t.GetPixels32();
            Color tint = layer.diffuseRemapMax;
            tint *= shade;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float u = x / (Size - 1f) * 2f - 1f, w = y / (Size - 1f) * 2f - 1f;
                    float far = Mathf.Sqrt(u * u + w * w);
                    float ragged = (Mathf.PerlinNoise(u * 2.3f + seed, w * 2.3f) - 0.5f) * 0.9f + (Mathf.PerlinNoise(u * 8f, w * 8f + seed) - 0.5f) * 0.45f
                                   + (Mathf.PerlinNoise(u * 27f + seed, w * 27f) - 0.5f) * 0.2f;
                    float alpha = Mathf.Clamp01((0.78f - far - ragged) * 2.2f) * Mathf.Clamp01((1f - far) * 5f);
                    var c = px[y * Size + x];
                    px[y * Size + x] = new Color32((byte)Mathf.Min(255f, c.r * tint.r), (byte)Mathf.Min(255f, c.g * tint.g), (byte)Mathf.Min(255f, c.b * tint.b), (byte)(alpha * 255f));
                }
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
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
            var straw = map.Tinted(map.Ground ?? map.Gravel, new Color(1.3f, 1.25f, 1.02f), 0.03f);
            var twig = map.Tinted(map.Wood ?? map.Gravel, new Color(0.62f, 0.55f, 0.48f), 0.04f);
            var sage = map.Tinted(map.Ground ?? map.Gravel, new Color(0.62f, 0.64f, 0.4f), 0.03f);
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
// blades that rise and bend over, not straight spikes
                for (int k = 0; k < 42; k++)
                {
                    float a = b.R(0f, 6.2832f), r = b.R(0f, 0.24f), high = b.R(0.1f, 0.4f), w = b.R(0.006f, 0.013f), lean = a + b.R(-1f, 1f);
                    var foot = new Vector3(Mathf.Cos(a) * r, -0.03f, Mathf.Sin(a) * r);
                    var side = new Vector3(-Mathf.Sin(lean), 0f, Mathf.Cos(lean)) * w;
                    var way = new Vector3(Mathf.Cos(lean), 0f, Mathf.Sin(lean));
                    var bend = foot + way * b.R(0.02f, 0.12f) + Vector3.up * high;
                    var tip = bend + way * b.R(0.05f, 0.24f) - Vector3.up * (high * b.R(-0.1f, 0.8f));
                    b.Tri(0, foot - side, bend - side * 0.6f, foot + side); b.Tri(0, foot - side, foot + side, bend - side * 0.6f);
                    b.Tri(0, foot + side, bend - side * 0.6f, bend + side * 0.6f); b.Tri(0, foot + side, bend + side * 0.6f, bend - side * 0.6f);
                    b.Tri(0, bend - side * 0.6f, tip, bend + side * 0.6f); b.Tri(0, bend - side * 0.6f, bend + side * 0.6f, tip);
                }
                sources.Add(tufts[i] = b.Make("LR2 places slope grass"));
            }
            // dead bushes: a few crooked stems, each forked twice
            var bushes = new Mesh[3];
            for (int i = 0; i < bushes.Length; i++)
            {
                var b = new Builder(1, 850 + i);
                Vector3 Way(float up) => new Vector3(b.R(-1f, 1f), b.R(up, 1.3f), b.R(-1f, 1f)).normalized;
                for (int k = 0; k < 9; k++)
                {
                    var foot = new Vector3(b.R(-0.08f, 0.08f), -0.04f, b.R(-0.08f, 0.08f));
                    var mid = foot + Way(0.3f) * b.R(0.22f, 0.42f);
                    var end = mid + Way(0f) * b.R(0.18f, 0.36f);
                    b.Bar(0, 0.011f, foot, mid, end);
                    for (int f2 = 0; f2 < 3; f2++)
                    {
                        var from = Vector3.Lerp(mid, end, b.R(0f, 0.8f));
                        var tip = from + Way(-0.3f) * b.R(0.08f, 0.22f);
                        b.Bar(0, 0.005f, from, tip, tip + Way(-0.3f) * b.R(0.05f, 0.14f));
                    }
                }
                sources.Add(bushes[i] = b.Make("LR2 places slope bush"));
            }
            s_keepReadable = false;
            map.owned.AddRange(sources);

            var data = terrain.terrainData;
            Vector3 o = terrain.transform.position, size = data.size, middle = o + size * 0.5f;
            var merge = new Merge();
            int nStone = 0, nTuft = 0, nBush = 0;
            var dead = new[] { twig };
            var pale = new[] { stone };
            var brown = new[] { earth };
            var dry = new[] { straw };
            var green = new[] { sage };
            var near = new Collider[8];
            bool Open(Vector3 at, float radius)
            {
                int hits = Physics.OverlapSphereNonAlloc(at, radius, near, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                for (int h = 0; h < hits; h++) if (!(near[h] is TerrainCollider)) return false;
                return true;
            }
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
                    float grass = Mathf.PerlinNoise(p.x * 0.16f + 17f, p.z * 0.16f + 2f);
                    // a bush is a metre across: none so near a wall or a crate that it would grow through it
                    if (bare[i, j] && nBush < 450 && rnd.NextDouble() < (grass > 0.45f && grass < 0.62f ? 0.09 : 0.012) && Open(p + n * 0.4f, 0.9f))
                    {
                        merge.Add(middle, bushes[rnd.Next(bushes.Length)], dead,
                            Matrix4x4.TRS(p, Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.3f)) * Quaternion.Euler(0f, R(0f, 360f), 0f), Vector3.one * R(0.8f, 1.7f)), false);
                        nBush++;
                    }
                    if (nTuft < 6000 && rnd.NextDouble() < (grass > 0.52f ? (bare[i, j] ? 0.55 : 0.2) : 0.012))
                    {
                        merge.Add(middle, tufts[rnd.Next(tufts.Length)], rnd.Next(3) == 0 ? green : dry,
                            Matrix4x4.TRS(p, Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.4f)) * Quaternion.Euler(0f, R(0f, 360f), 0f), Vector3.one * (bare[i, j] ? R(1f, 2f) : R(0.45f, 0.8f))), false);
                        nTuft++;
                        // a second, flatter one beside it: clumps of no one shape
                        if (rnd.Next(2) == 0)
                        {
                            var by = p + Vector3.ProjectOnPlane(new Vector3(R(-0.5f, 0.5f), 0f, R(-0.5f, 0.5f)), n);
                            merge.Add(middle, tufts[rnd.Next(tufts.Length)], dry, Matrix4x4.TRS(by, Quaternion.FromToRotation(Vector3.up, n) * Quaternion.Euler(0f, R(0f, 360f), 0f),
                                new Vector3(R(0.6f, 1.2f), R(0.35f, 0.7f), R(0.6f, 1.2f))), false);
                        }
                    }
                }
            if (HillCover) Cover(map, terrain, merge, sources, pts, on, bare, stones);
            merge.Draw(map, "bank");
            map.later.Add(() => map.later.Add(() => { foreach (var m in sources) Object.Destroy(m); }));
            map.log.Append($" {nStone} stones, {nTuft} tufts and {nBush} dead bushes on the slopes;");
        }
    }
}
