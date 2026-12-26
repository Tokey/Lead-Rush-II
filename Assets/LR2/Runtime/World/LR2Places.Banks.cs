using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>
        /// The terrain lays its pictures from above, so on the steep banks of the hill map they were drawn out into fur and
        /// stripes. A skin of broken earth lies on the steep parts, its picture laid from the side each facet faces. It follows
        /// the heights (the collider) within a hand or two, sinks under the terrain where the bank flattens and where anyone can
        /// walk, so its edge is the ragged line in which the two cross.
        /// </summary>
        private static void BuildBanks(Scene_ map)
        {
            foreach (var root in map.scene.GetRootGameObjects())
                foreach (var terrain in root.GetComponentsInChildren<Terrain>(false))
                    Banks(map, terrain);
        }

        private static void Banks(Scene_ map, Terrain terrain)
        {
            const float Step = 0.65f, Tile = 2.4f;
            var data = terrain.terrainData;
            Vector3 o = terrain.transform.position, size = data.size;
            int nx = Mathf.CeilToInt(size.x / Step), nz = Mathf.CeilToInt(size.z / Step);
            var pts = new Vector3[nx + 1, nz + 1];
            var steep = new float[nx + 1, nz + 1];
            var rnd = new System.Random(WallBreach.StableHash(map.name + " banks"));
            float ox = (float)rnd.NextDouble() * 40f;
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                {
                    float u = i / (float)nx, w = j / (float)nz;
                    steep[i, j] = Mathf.InverseLerp(22f, 33f, data.GetSteepness(u, w));
                    var p = new Vector3(o.x + u * size.x, 0f, o.z + w * size.z);
                    p.y = o.y + data.GetInterpolatedHeight(u, w);
                    pts[i, j] = p;
                }
            // moved out along the slope: ledges, hollows and clods
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                {
                    if (steep[i, j] <= 0f) { pts[i, j].y -= 0.14f; continue; }
                    Vector3 p = pts[i, j];
                    float f = steep[i, j];
                    if (UnityEngine.AI.NavMesh.SamplePosition(p, out _, 0.7f, UnityEngine.AI.NavMesh.AllAreas)) f = 0f;
                    float big = Mathf.PerlinNoise(p.x * 0.33f + ox, p.z * 0.33f), small = Mathf.PerlinNoise(p.x * 1.4f, p.z * 1.4f + ox);
                    float ledge = Mathf.PerlinNoise(p.y * 1.7f + ox, (p.x + p.z) * 0.12f);
                    float off = Mathf.Lerp(-0.14f, -0.02f + big * 0.2f + small * 0.12f + ledge * 0.14f - 0.06f, f);
                    Vector3 n = data.GetInterpolatedNormal(i / (float)nx, j / (float)nz);
                    pts[i, j] = p + n * off + new Vector3((float)rnd.NextDouble() - 0.5f, 0f, (float)rnd.NextDouble() - 0.5f) * (0.22f * f);
                }

            var layers = data.terrainLayers;
            if (layers.Length == 0) return;
            int mud = System.Array.FindIndex(layers, l => l != null && l.name == "TL_Mud");
            int floor = System.Array.FindIndex(layers, l => l != null && l.name == "TL_ForestFloor");
            var skins = new[] { Earth(map, layers[Mathf.Max(0, mud)], 0.82f), Earth(map, layers[Mathf.Max(0, floor)], 0.6f) };

            const int Block = 48;     // squares of about 30 m, so what is out of sight is dropped
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new[] { new List<int>(), new List<int>() };
            int tris = 0;
            void Face(Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                Vector3 m = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
                Vector2 Map(Vector3 p) => (m.y >= m.x && m.y >= m.z ? new Vector2(p.x, p.z) : m.x >= m.z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y)) / Tile;
                Vector3 mid = (a + b + c) / 3f;
                int sub = Mathf.PerlinNoise(mid.x * 0.23f + ox, mid.z * 0.23f + mid.y * 0.6f) > 0.56f ? 1 : 0;
                int k = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                uv.Add(Map(a)); uv.Add(Map(b)); uv.Add(Map(c));
                tri[sub].Add(k); tri[sub].Add(k + 1); tri[sub].Add(k + 2);
            }
            for (int bx = 0; bx < nx; bx += Block)
                for (int bz = 0; bz < nz; bz += Block)
                {
                    v.Clear(); uv.Clear(); tri[0].Clear(); tri[1].Clear();
                    for (int i = bx; i < Mathf.Min(nx, bx + Block); i++)
                        for (int j = bz; j < Mathf.Min(nz, bz + Block); j++)
                        {
                            if (steep[i, j] + steep[i + 1, j] + steep[i, j + 1] + steep[i + 1, j + 1] <= 0f) continue;
                            Face(pts[i, j], pts[i, j + 1], pts[i + 1, j + 1]);
                            Face(pts[i, j], pts[i + 1, j + 1], pts[i + 1, j]);
                        }
                    if (v.Count == 0) continue;
                    var mesh = new Mesh { name = "LR2 places bank", hideFlags = HideFlags.DontSave, indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                    mesh.SetVertices(v);
                    mesh.SetUVs(0, uv);
                    mesh.subMeshCount = 2;
                    mesh.SetTriangles(tri[0], 0);
                    mesh.SetTriangles(tri[1], 1);
                    mesh.RecalculateNormals();
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    tris += v.Count / 3;
                    mesh.UploadMeshData(true);
                    map.owned.Add(mesh);
                    var mats = new[] { skins[0], skins[1] };
                    var go = Draw(map.home, "bank", mesh, mats, false);
                    var r = go.GetComponent<MeshRenderer>();
                    // made after the weather collected its surfaces: asked for the copy that gets wet
                    for (int k = 0; k < mats.Length; k++) mats[k] = WeatherSystem.WetVersionOf(mats[k], r.bounds);
                    r.sharedMaterials = mats;
                }
            if (tris > 0) map.log.Append($" banks ({tris} triangles);");
        }

        private static Material Earth(Scene_ map, TerrainLayer layer, float shade)
        {
            var m = LayerMaterial(map, layer, shade);
            // by the mesh's own picture places, not by the world from above
            m.DisableKeyword("_MAPPING_TRIPLANAR");
            m.DisableKeyword("_MAPPING_PLANAR");
            m.SetFloat("_UVBase", 0f);
            if (m.HasProperty("_UVMappingMask")) m.SetColor("_UVMappingMask", new Color(1f, 0f, 0f, 0f));
            m.SetTextureScale("_BaseColorMap", Vector2.one);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.08f);
            if (m.HasProperty("_SmoothnessRemapMax")) m.SetFloat("_SmoothnessRemapMax", 0.14f);
            if (m.HasProperty("_NormalScale")) m.SetFloat("_NormalScale", 1.6f);
            return m;
        }
    }
}
