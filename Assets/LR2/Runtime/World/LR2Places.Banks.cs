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
            const float Step = 0.65f, Tile = 2.2f;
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
                    steep[i, j] = Mathf.InverseLerp(15f, 28f, data.GetSteepness(u, w));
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
                    float off = Mathf.Lerp(-0.14f, -0.16f + big * 0.38f + small * 0.2f + ledge * 0.22f, Mathf.Clamp01(f * 2.5f));
                    Vector3 n = data.GetInterpolatedNormal(i / (float)nx, j / (float)nz);
                    pts[i, j] = p + n * off + new Vector3((float)rnd.NextDouble() - 0.5f, 0f, (float)rnd.NextDouble() - 0.5f) * (0.22f * f);
                }

            // stony soil: the map's gravel, earthed (the terrain's own pictures read as brown paste on a face this steep)
            var soil = map.Gravel;
            if (soil == null) return;
            var skin = map.Tinted(soil, new Color(0.95f, 0.93f, 0.9f), 0.08f);
            skin.SetFloat("_TexWorldScale", 1f / Tile);
            if (skin.HasProperty("_NormalScale")) skin.SetFloat("_NormalScale", 1.8f);

            var stone = map.Tinted(map.Pale ?? soil, new Color(0.62f, 0.56f, 0.47f), 0.08f);
            var rocks = new Builder(1, WallBreach.StableHash(map.name + " rocks"));
            int held = 0;
            for (int i = 1; i < nx; i++)
                for (int j = 1; j < nz; j++)
                {
                    if (steep[i, j] < 0.35f || rnd.Next(9) != 0) continue;
                    if (UnityEngine.AI.NavMesh.SamplePosition(pts[i, j], out _, 0.9f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    float s = rocks.R(0f, 1f);
                    s = 0.12f + s * s * s * 0.75f;
                    rocks.Chunk(0, pts[i, j] - Vector3.up * (s * 0.12f), new Vector3(s * rocks.R(0.8f, 1.4f), s * rocks.R(0.45f, 0.8f), s), Quaternion.Euler(rocks.R(-30f, 30f), rocks.R(0f, 360f), rocks.R(-30f, 30f)), s * 0.2f);
                    held++;
                }
            if (held > 0)
            {
                var mesh = rocks.Make("LR2 places bank rocks");
                map.owned.Add(mesh);
                var r = Draw(map.home, "bank", mesh, new[] { stone }, false).GetComponent<MeshRenderer>();
                r.sharedMaterial = WeatherSystem.WetVersionOf(stone, r.bounds);
            }

            const int Block = 48;     // squares of about 30 m, so what is out of sight is dropped
            // smooth over the grid: flat facets read as a chequer
            var normal = new Vector3[nx + 1, nz + 1];
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                    normal[i, j] = Vector3.Cross(pts[i, Mathf.Min(nz, j + 1)] - pts[i, Mathf.Max(0, j - 1)], pts[Mathf.Min(nx, i + 1), j] - pts[Mathf.Max(0, i - 1), j]).normalized;
            var v = new List<Vector3>();
            var nr = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            int tris = 0;
            var corner = new int[Block + 1, Block + 1];
            int Corner(int i, int j, int bx, int bz)
            {
                if (corner[i - bx, j - bz] > 0) return corner[i - bx, j - bz] - 1;
                v.Add(pts[i, j]); nr.Add(normal[i, j]); uv.Add(new Vector2(pts[i, j].x, pts[i, j].z) / Tile);
                corner[i - bx, j - bz] = v.Count;
                return v.Count - 1;
            }
            void Face(int a, int b, int c) { tri.Add(a); tri.Add(b); tri.Add(c); }
            for (int bx = 0; bx < nx; bx += Block)
                for (int bz = 0; bz < nz; bz += Block)
                {
                    v.Clear(); nr.Clear(); uv.Clear(); tri.Clear(); System.Array.Clear(corner, 0, corner.Length);
                    for (int i = bx; i < Mathf.Min(nx, bx + Block); i++)
                        for (int j = bz; j < Mathf.Min(nz, bz + Block); j++)
                        {
                            if (steep[i, j] + steep[i + 1, j] + steep[i, j + 1] + steep[i + 1, j + 1] <= 0f) continue;
                            int a = Corner(i, j, bx, bz), b = Corner(i, j + 1, bx, bz), c = Corner(i + 1, j + 1, bx, bz), d = Corner(i + 1, j, bx, bz);
                            Face(a, b, c);
                            Face(a, c, d);
                        }
                    if (v.Count == 0) continue;
                    var mesh = new Mesh { name = "LR2 places bank", hideFlags = HideFlags.DontSave, indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                    mesh.SetVertices(v);
                    mesh.SetNormals(nr);
                    mesh.SetUVs(0, uv);
                    mesh.SetTriangles(tri, 0);
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    tris += tri.Count / 3;
                    mesh.UploadMeshData(true);
                    map.owned.Add(mesh);
                    var r = Draw(map.home, "bank", mesh, new[] { skin }, false).GetComponent<MeshRenderer>();
                    // made after the weather collected its surfaces: asked for the copy that gets wet
                    r.sharedMaterial = WeatherSystem.WetVersionOf(skin, r.bounds);
                }
            if (tris > 0) map.log.Append($" banks ({tris} triangles);");
        }
    }
}
