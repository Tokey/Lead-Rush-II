using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    public static partial class LR2Places
    {
        private const float Far = 620f;

        /// <summary>
        /// The land round the map, where the slab ended over grey nothing: ground with the map's own surfaces out to the horizon,
        /// gutted buildings and heaps on it, water to the horizon on Saltworks. No collider, nothing for bots.
        /// </summary>
        private static void BuildSkirt(Scene_ map)
        {
            var slabs = new List<Rect>();
            Renderer water = null;
            Terrain terrain = null;
            var taken = new List<Bounds>();
            foreach (var root in map.scene.GetRootGameObjects())
            {
                if (terrain == null) terrain = root.GetComponentInChildren<Terrain>(true);
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var t = r.transform;
                    Bounds bb = r.bounds;
                    var p = t.parent;
                    if (p != null && p.name == "Ground")
                    {
                        if (t.name == "Water") water = r;
                        else if (bb.size.x > 5f && bb.size.z > 5f && bb.center.y < 1f) slabs.Add(Rect.MinMaxRect(bb.min.x, bb.min.z, bb.max.x, bb.max.z));
                    }
                    else if (PathOf(t).Contains("/Background/")) taken.Add(bb);
                }
            }
            if (terrain != null)
            {
                Vector3 o = terrain.transform.position, s = terrain.terrainData.size;
                slabs.Add(Rect.MinMaxRect(o.x, o.z, o.x + s.x, o.z + s.z));
            }
            if (slabs.Count == 0) return;
            float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f;
            foreach (var r in slabs) { x0 = Mathf.Min(x0, r.xMin); x1 = Mathf.Max(x1, r.xMax); z0 = Mathf.Min(z0, r.yMin); z1 = Mathf.Max(z1, r.yMax); }
            var extent = Rect.MinMaxRect(x0, z0, x1, z1);
            bool Covered(float x, float z)
            {
                foreach (var r in slabs)
                    if (x > r.xMin + 0.4f && x < r.xMax - 0.4f && z > r.yMin + 0.4f && z < r.yMax - 0.4f) return true;
                return false;
            }
            // the sea takes the whole side it is on
            float shore = water != null ? water.bounds.min.z : float.MaxValue;
            var rnd = new System.Random(WallBreach.StableHash(map.name + " land"));
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();

            float Outside(float x, float z)
            {
                float dx = Mathf.Max(extent.xMin - x, 0f, x - extent.xMax), dz = Mathf.Max(extent.yMin - z, 0f, z - extent.yMax);
                return Mathf.Sqrt(dx * dx + dz * dz);
            }
            // height of the land: the terrain's own edge on the hill map, else level by the slab and rolling a little further out
            float Height(float x, float z)
            {
                float d = Outside(x, z);
                float far = (Mathf.PerlinNoise(x * 0.012f + 7f, z * 0.012f + 3f) - 0.35f) * Mathf.Clamp01(d / 120f);
                if (terrain == null) return -0.06f + far * 7f;
                Vector3 o = terrain.transform.position, s = terrain.terrainData.size;
                var at = new Vector3(Mathf.Clamp(x, o.x + 0.3f, o.x + s.x - 0.3f), 0f, Mathf.Clamp(z, o.z + 0.3f, o.z + s.z - 0.3f));
                float edge = terrain.SampleHeight(at) + o.y;
                float h = Mathf.Lerp(edge, 2f + far * 26f, Mathf.SmoothStep(0f, 1f, d / 110f));
                // by the sea the land comes down to it
                return Mathf.Lerp(-0.4f, h, Mathf.Clamp01((shore - 2f - z) / 16f)) - (d < 0.5f ? 0.15f : 0f);
            }

            // ---- ground: a grid, fine by the map and coarse far off
            var xs = Lines(extent.xMin, extent.xMax);
            var zs = Lines(extent.yMin, extent.yMax);
            var g = new Builder(3, WallBreach.StableHash(map.name + " ground"));
            var pts = new Vector3[xs.Count, zs.Count];
            for (int i = 0; i < xs.Count; i++)
                for (int j = 0; j < zs.Count; j++)
                {
                    float x = xs[i], z = zs[j], d = Outside(x, z);
                    // corners moved about, so that the patches of dirt have no straight sides
                    if (d > 1f) { float j2 = Mathf.Min(6f, d * 0.16f); x += R(-j2, j2); z += R(-j2, j2); }
                    pts[i, j] = new Vector3(x, Height(x, z), z);
                }
            for (int i = 0; i < xs.Count - 1; i++)
                for (int j = 0; j < zs.Count - 1; j++)
                {
                    Vector3 a = pts[i, j], b = pts[i, j + 1], c = pts[i + 1, j + 1], d = pts[i + 1, j];
                    Vector3 m = (a + b + c + d) * 0.25f;
                    if (Covered(a.x, a.z) && Covered(b.x, b.z) && Covered(c.x, c.z) && Covered(d.x, d.z) && Covered(m.x, m.z)) continue;
                    if (m.z > shore + 1f) continue;
                    g.Tri(0, a, b, c);
                    g.Tri(0, a, c, d);
                }
            const int Spokes = 13;
            var rim = new Vector3[Spokes];
            for (int n = 0; n < 260; n++)
            {
                float out_ = R(0f, 1f);
                Vector3 at = Ring(extent, R(0f, 1f), 3f + out_ * out_ * 150f);
                float radius = R(1.5f, 7f);
                if (at.z > shore - radius - 2f || Outside(at.x, at.z) < radius * 1.2f) continue;
                int kind = rnd.Next(3) == 0 ? 2 : 1;
                float turn = R(0f, 6.28f), squash = R(0.45f, 1f), lift = 0.012f + R(0f, 0.012f) + (terrain != null ? 0.12f : 0f);
                for (int k = 0; k < Spokes; k++)
                {
                    float a = k * 6.2832f / Spokes, r = radius * R(0.55f, 1.25f);
                    float lx = Mathf.Cos(a) * r, lz = Mathf.Sin(a) * r * squash;
                    float x = at.x + lx * Mathf.Cos(turn) - lz * Mathf.Sin(turn), z = at.z + lx * Mathf.Sin(turn) + lz * Mathf.Cos(turn);
                    rim[k] = new Vector3(x, Height(x, z) + lift, z);
                }
                at.y = Height(at.x, at.z) + lift + 0.01f;
                for (int k = 0; k < Spokes; k++) g.Tri(kind, at, rim[(k + 1) % Spokes], rim[k]);
            }
            var land = g.Make("LR2 places land");
            map.owned.Add(land);
            Material[] skin;
            if (terrain != null)
            {
                var layers = terrain.terrainData.terrainLayers;
                skin = new Material[3];
                for (int i = 0; i < 3; i++) skin[i] = LayerMaterial(map, layers[Mathf.Min(layers.Length - 1, i)], i == 0 ? 1f : 0.92f);
            }
            else
            {
                // dull: the wet floor of the map read as open sea out here
                skin = new[] { map.Tinted(map.Ground, new Color(0.82f, 0.8f, 0.77f), 0.18f), map.Tinted(map.Dirt ?? map.Ground, new Color(0.9f, 0.87f, 0.83f), 0.15f),
                    map.Tinted(map.Concrete ?? map.Ground, new Color(0.72f, 0.7f, 0.67f), 0.2f) };
            }
            Draw(map.home, "land", land, skin, false).GetComponent<MeshRenderer>().receiveShadows = true;

            // ---- the sea goes on
            if (water != null && water.TryGetComponent(out MeshFilter wf) && wf.sharedMesh != null)
            {
                Bounds wb = water.bounds;
                var t = water.transform;
                for (int i = -2; i <= 2; i++)
                    for (int j = 0; j <= 3; j++)
                    {
                        if (i == 0 && j == 0) continue;
                        var go = Draw(map.home, "sea", wf.sharedMesh, water.sharedMaterials, false);
                        go.layer = water.gameObject.layer;
                        go.transform.SetPositionAndRotation(t.position + new Vector3(i * wb.size.x, 0f, j * wb.size.z), t.rotation);
                        go.transform.localScale = t.lossyScale;
                    }
            }

            // ---- buildings: few designs, turned and scaled, the near ones more whole
            var walls = map.WallSkins;
            if (walls.Count == 0) return;
            var soot = map.Tinted(map.Concrete ?? walls[0], new Color(0.16f, 0.14f, 0.13f), 0.05f);
            var grime = map.Tinted(map.Concrete ?? walls[0], new Color(0.45f, 0.4f, 0.34f), 0.08f);
            var inside = map.Tinted(map.Concrete ?? walls[0], new Color(0.55f, 0.52f, 0.48f), 0.1f);
            const int Designs = 8;
            var designs = new Mesh[Designs];
            var mats = new Material[Designs][];
            float[] wide = { 14f, 9f, 18f, 8f, 11f, 12f, 22f, 7f };
            float[] deep = { 9f, 9f, 8f, 8f, 7f, 12f, 10f, 6f };
            int[] floors = { 4, 5, 3, 6, 2, 4, 2, 1 };
            float[] hurtBy = { 0.35f, 0.45f, 0.3f, 0.55f, 0.6f, 0.28f, 0.45f, 0.7f };
            var sources = new List<Mesh>();     // only to merge from: thrown away after
            var buildings = new Merge();
            var middle = new Vector3(extent.center.x, 0f, extent.center.y);
            for (int i = 0; i < Designs; i++)
            {
                s_keepReadable = true;
                designs[i] = RuinMesh("LR2 places ruin " + i, 4200 + i * 31 + WallBreach.StableHash(map.name) % 97, wide[i], deep[i], floors[i], hurtBy[i], true);
                s_keepReadable = false;
                sources.Add(designs[i]);
                var skinMat = walls[i % walls.Count];
                mats[i] = new[] { skinMat, inside, map.Steel ?? skinMat, soot, grime, map.Pale ?? skinMat };
            }
            ReplaceTowers(map, walls, inside, soot, grime);
            int made = 0;
            bool Free(Vector3 at, float radius)
            {
                foreach (var t in taken)
                {
                    float dx = Mathf.Max(t.min.x - at.x, 0f, at.x - t.max.x), dz = Mathf.Max(t.min.z - at.z, 0f, at.z - t.max.z);
                    if (dx * dx + dz * dz < radius * radius) return false;
                }
                return true;
            }
            // three belts round the map: near ones low enough to leave the sky, far ones taller
            for (int belt = 0; belt < 3; belt++)
            {
                int count = belt == 0 ? 22 : belt == 1 ? 30 : 34;
                float from = belt == 0 ? 10f : belt == 1 ? 34f : 80f, to = belt == 0 ? 26f : belt == 1 ? 70f : 190f;
                if (terrain != null) { count = count * 2 / 5; from += 6f; to += 6f; }     // the hill map has its trees: fewer
                float around = 2f * (extent.width + extent.height) + 8f * from;
                float start = R(0f, around);
                for (int n = 0; n < count; n++)
                {
                    float s = (start + (n + R(-0.32f, 0.32f)) * around / count) % around;
                    float out_ = R(from, to);
                    Vector3 at = Ring(extent, s / around, out_);
                    int k = rnd.Next(Designs);
                    float half = Mathf.Max(wide[k], deep[k]) * 0.55f;
                    if (at.z > shore - half || Outside(at.x, at.z) < half + 2f || !Free(at, half + 1f)) continue;
                    at.y = Height(at.x, at.z) - (terrain != null ? 1.2f : 0.05f);
                    float scale = R(0.85f, 1.15f);
                    var facing = Quaternion.Euler(0f, rnd.Next(4) * 90f + R(-14f, 14f), 0f);
                    buildings.Add(middle, designs[k], mats[k], Matrix4x4.TRS(at, facing, Vector3.one * scale), belt == 0);
                    taken.Add(new Bounds(at, new Vector3(half * 2f, 10f, half * 2f)));
                    made++;
                }
            }

            // ---- heaps and loose pieces between them
            s_keepReadable = true;
            var heap = new[] { PileMesh(4, true), PileMesh(5, true), PileMesh(6, true) };
            s_keepReadable = false;
            sources.AddRange(heap);
            var rubble = new Merge();
            var pile = new[] { map.Concrete, map.Dirt, map.Brick, map.Steel, map.Pale, map.Wood };
            for (int i = 0; i < pile.Length; i++) if (pile[i] == null) pile[i] = map.Ground;
            int heaps = 0;
            for (int n = 0; n < 420 && heaps < 230; n++)
            {
                float out_ = R(0f, 1f);
                out_ = 2f + out_ * out_ * 90f;
                Vector3 at = Ring(extent, R(0f, 1f), out_);
                if (at.z > shore - 4f || Covered(at.x, at.z) || !Free(at, 1.5f)) continue;
                float scale = R(0.2f, 1f);
                at.y = Height(at.x, at.z) + 0.3f * scale;
                int which = rnd.Next(heap.Length);
                var turned = Quaternion.Euler(0f, R(0f, 360f), 0f);
                var size = new Vector3(PileSize.x, PileSize.y * R(0.45f, 1f), PileSize.z) * scale;
                rubble.Add(middle, heap[which], pile, Matrix4x4.TRS(at, turned, size), false);
                heaps++;
            }
            buildings.Draw(map, "ruin");
            rubble.Draw(map, "heap");
            foreach (var m in sources) Object.Destroy(m);
            map.log.Append($" land with {made} buildings and {heaps} heaps;");
            if (terrain != null && Part("-lr2NoScree")) Scree(map, terrain);
        }

        /// <summary>The towers of the backdrop that were plain boxes with a picture of windows on them (and one that was a maze of
        /// slots): a gutted building of the same footprint and height in the same place. They have no colliders.</summary>
        private static void ReplaceTowers(Scene_ map, List<Material> walls, Material inside, Material soot, Material grime)
        {
            int made = 0;
            foreach (var r in map.renderers)
            {
                if (r == null || !r.enabled) continue;
                var t = r.transform;
                bool sky = t.name.StartsWith("SkyTower_", System.StringComparison.Ordinal);
                bool slots = t.name.StartsWith("SM_MainBuilding6_LOD", System.StringComparison.Ordinal);
                if (!sky && !slots) continue;
                if (r.GetComponent<Collider>() != null) continue;
                r.enabled = false;
                map.hidden.Add(r);
                if (sky && t.name.EndsWith("_Pent", System.StringComparison.Ordinal) || slots && !t.name.EndsWith("LOD0", System.StringComparison.Ordinal)) continue;
                Vector3 size, foot;
                float yaw;
                if (sky)
                {
                    size = t.lossyScale;
                    yaw = t.eulerAngles.y;
                    foot = new Vector3(t.position.x, 0f, t.position.z);
                    size.y *= 1.18f;
                }
                else
                {
                    var bb = r.bounds;
                    var lod = t.GetComponentInParent<LODGroup>();
                    if (lod != null) lod.enabled = false;
                    size = new Vector3(Mathf.Max(8f, bb.size.x * 1.35f), bb.size.y, Mathf.Max(8f, bb.size.z * 1.2f));
                    yaw = 0f;
                    foot = new Vector3(bb.center.x, 0f, bb.center.z);
                }
                var mesh = RuinMesh("LR2 places tower " + made, 7700 + made * 17, size.x, size.z, Mathf.Max(3, Mathf.RoundToInt(size.y / Storey)), 0.34f, true);
                map.owned.Add(mesh);
                var skinMat = walls[made % walls.Count];
                var go = Draw(map.home, "tower", mesh, new[] { skinMat, inside, map.Steel ?? skinMat, soot, grime, map.Pale ?? skinMat }, true);
                go.transform.SetPositionAndRotation(foot, Quaternion.Euler(0f, yaw, 0f));
                made++;
            }
            map.log.Append($" {made} towers rebuilt;");
        }

        /// <summary>The steep banks of the hill map carried one photo stretched down them, like fur. Stones and spoil lie on
        /// them now, in runs down the slope; only where nobody can walk.</summary>
        private static void Scree(Scene_ map, Terrain terrain)
        {
            var rnd = new System.Random(WallBreach.StableHash(map.name + " scree"));
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            var meshes = new[] { ChunkMesh(4), ChunkMesh(5), ChunkMesh(6) };
            foreach (var m in meshes) map.owned.Add(m);
            var stone = map.Tinted(map.Pale ?? map.Concrete, new Color(0.62f, 0.55f, 0.46f), 0.1f);
            var soil = map.Tinted(map.Dirt ?? map.Concrete, new Color(0.8f, 0.72f, 0.62f), 0.1f);
            var brick = map.Brick ?? stone;
            var mats = new[] { stone, soil, brick, stone, stone, map.Wood ?? soil };
            Vector3 o = terrain.transform.position, size = terrain.terrainData.size;
            int made = 0;
            for (int n = 0; n < 5000 && made < 650; n++)
            {
                float x = o.x + R(1f, size.x - 1f), z = o.z + R(1f, size.z - 1f);
                float steep = terrain.terrainData.GetSteepness((x - o.x) / size.x, (z - o.z) / size.z);
                if (steep < 11f) continue;
                var at = new Vector3(x, terrain.SampleHeight(new Vector3(x, 0f, z)) + o.y, z);
                if (UnityEngine.AI.NavMesh.SamplePosition(at, out _, 1.6f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                Vector3 normal = terrain.terrainData.GetInterpolatedNormal((x - o.x) / size.x, (z - o.z) / size.z);
                Vector3 down = Vector3.ProjectOnPlane(Vector3.down, normal).normalized;
                int run = 1 + rnd.Next(4);
                float scale = R(0.5f, 1.2f) + (rnd.Next(12) == 0 ? 1.6f : 0f);
                for (int k = 0; k < run && made < 650; k++)
                {
                    Vector3 p = at + down * (k * scale * R(0.5f, 0.9f));
                    p.y = terrain.SampleHeight(p) + o.y + 0.05f * scale;
                    var go = Draw(map.home, "scree", meshes[rnd.Next(meshes.Length)], mats, false);
                    go.transform.SetPositionAndRotation(p, Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, R(0f, 360f), 0f));
                    float s = scale * R(0.55f, 1f);
                    go.transform.localScale = new Vector3(ChunkSize.x * s, ChunkSize.y * s * R(0.8f, 1.6f), ChunkSize.z * s);
                    var lod = go.AddComponent<LODGroup>();
                    lod.SetLODs(new[] { new LOD(0.012f, new Renderer[] { go.GetComponent<MeshRenderer>() }) });
                    lod.RecalculateBounds();
                    made++;
                }
            }
            map.log.Append($" {made} stones on the slopes;");
        }

        /// <summary>A point <paramref name="out_"/> metres outside the rectangle, <paramref name="t"/> (0..1) of the way round it.</summary>
        private static Vector3 Ring(Rect r, float t, float out_)
        {
            float w = r.width + 2f * out_, h = r.height + 2f * out_, s = t * 2f * (w + h);
            float x0 = r.xMin - out_, z0 = r.yMin - out_;
            if (s < w) return new Vector3(x0 + s, 0f, z0);
            s -= w;
            if (s < h) return new Vector3(x0 + w, 0f, z0 + s);
            s -= h;
            if (s < w) return new Vector3(x0 + w - s, 0f, z0 + h);
            return new Vector3(x0, 0f, z0 + h - (s - w));
        }

        private static List<float> Lines(float a, float b)
        {
            var l = new List<float>();
            float[] past = { 4f, 8f, 13f, 19f, 27f, 37f, 50f, 66f, 86f, 110f, 145f, 190f, 250f, 340f, 460f, Far };
            for (int i = past.Length - 1; i >= 0; i--) l.Add(a - past[i]);
            int n = Mathf.Max(1, Mathf.CeilToInt((b - a) / 4f));
            for (int i = 0; i <= n; i++) l.Add(Mathf.Lerp(a, b, i / (float)n));
            foreach (var p in past) l.Add(b + p);
            return l;
        }

        /// <summary>A lit surface from a terrain layer, laid by world position.</summary>
        private static Material LayerMaterial(Scene_ map, TerrainLayer layer, float shade)
        {
            var src = map.Ground ?? map.Concrete;
            var m = new Material(src) { name = "LR2 places " + layer.name, hideFlags = HideFlags.DontSave };
            map.owned.Add(m);
            m.SetTexture("_BaseColorMap", layer.diffuseTexture);
            if (layer.normalMapTexture != null) m.SetTexture("_NormalMap", layer.normalMapTexture);
            if (m.HasProperty("_MaskMap") && layer.maskMapTexture != null) m.SetTexture("_MaskMap", layer.maskMapTexture);
            Color tint = layer.diffuseRemapMax;
            m.SetColor("_BaseColor", new Color(tint.r * shade, tint.g * shade, tint.b * shade, 1f));
            m.SetFloat("_UVBase", 5f);
            m.SetFloat("_TexWorldScale", 1f / Mathf.Max(0.5f, layer.tileSize.x));
            return m;
        }
    }
}
