using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Jungle
{
    /// <summary>
    /// The forest wall round the field in several depths and the crowns on every hill. Runs after the ground meshes exist and reads
    /// the heights from them, whatever shape they have.
    /// </summary>
    internal static partial class JungleGreen
    {
        private static readonly List<MeshCollider> s_ground = new List<MeshCollider>();

        public static void Beyond(JungleContext c)
        {
            if (s_draw == null) return;
            s_rng = c.Rng("green beyond");
            Physics.SyncTransforms();
            Climbers();
            Lianas();
            ReadGround(c);
            Wall();
            FarCrowns();
            foreach (var g in s_ground) if (g != null) Object.DestroyImmediate(g.gameObject);
            s_ground.Clear();
            s_draw.BuildCells();
            Debug.Log($"[LR2] JUNGLE green: {s_draw.Instances} plants placed, {s_farTris} triangles of far crowns in {s_farMeshes} meshes, {s_climbers} creeper patches");
            s_c = null;
        }

        /// <summary>Temporary colliders on every mesh that reaches beyond the field.</summary>
        private static void ReadGround(JungleContext c)
        {
            s_ground.Clear();
            foreach (var f in c.Root.GetComponentsInChildren<MeshFilter>())
            {
                if (f.sharedMesh == null || !f.TryGetComponent<MeshRenderer>(out var r)) continue;
                var b = r.bounds;
                if (b.max.x < 55f && b.min.x > -55f && b.max.z < 53f && b.min.z > -53f) continue;
                if (b.size.x < 20f || f.sharedMesh.name.Contains("Water")) continue;
                var go = new GameObject("GroundProbe");
                go.transform.SetPositionAndRotation(f.transform.position, f.transform.rotation);
                go.transform.localScale = f.transform.lossyScale;
                var col = go.AddComponent<MeshCollider>();
                c.Cook.Add(col, f.sharedMesh);
                s_ground.Add(col);
            }
            c.Cook.Flush();
            Physics.SyncTransforms();
        }

        private static float HeightAt(float x, float z)
        {
            var ray = new Ray(new Vector3(x, 400f, z), Vector3.down);
            float best = float.MinValue;
            foreach (var col in s_ground)
            {
                var b = col.bounds;
                if (x < b.min.x || x > b.max.x || z < b.min.z || z > b.max.z) continue;
                if (col.Raycast(ray, out var hit, 800f)) best = Mathf.Max(best, hit.point.y);
            }
            return best > float.MinValue ? best : JunglePlan.GroundY(x, z);
        }

        private static float River(float x, float z) => Mathf.Abs(z) > 76f ? 99f : Mathf.Abs(x - JunglePlan.RiverX(z)) - JunglePlan.RiverHalfWidth(z);

        private static float Outside(float x, float z)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(x) - JunglePlan.HalfX), dz = Mathf.Max(0f, Mathf.Abs(z) - JunglePlan.HalfZ);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>Rows of growth: dense and low at the border, taller behind.</summary>
        private static void Wall()
        {
            Band(0.4f, 3f, 1.55f, 0);
            Band(3f, 8f, 2.5f, 1);
            Band(8f, 17f, 3.9f, 2);
            Band(17f, 40f, 5.6f, 3);
        }

        private static void Band(float from, float to, float step, int row)
        {
            float mx = JunglePlan.HalfX + to, mz = JunglePlan.HalfZ + to;
            for (float gz = -mz; gz <= mz; gz += step)
                for (float gx = -mx; gx <= mx; gx += step)
                {
                    float x = gx + R(-0.45f, 0.45f) * step, z = gz + R(-0.45f, 0.45f) * step;
                    float o = Outside(x, z);
                    if (o < from || o >= to) continue;
                    float water = River(x, z);
                    float y = HeightAt(x, z);
                    if (water < 1.5f)
                    {
                        if (water > -0.6f && y < JunglePlan.WaterY + 0.6f && row < 3) Put(Plant.Reeds, x, y, z, R(0.9f, 1.4f));
                        continue;
                    }
                    double roll = s_rng.NextDouble();
                    if (row == 0)
                    {
                        if (roll < 0.34) Put(Plant.Thicket, x, y, z, R(0.8f, 1.25f));
                        else if (roll < 0.5) Put(Plant.Shrub, x, y, z, R(1.3f, 2f));
                        else if (roll < 0.66) Put(Plant.Banana, x, y, z, R(1f, 1.45f));
                        else if (roll < 0.76) Put(Plant.TreeFern, x, y, z, R(0.8f, 1.25f));
                        else if (roll < 0.86) Put(Plant.Fern, x, y, z, R(1.3f, 1.9f));
                        else if (roll < 0.93) Put(Plant.Ear, x, y, z, R(1.2f, 1.8f));
                        else Put(Plant.Fan, x, y, z, R(1.1f, 1.6f));
                        if (Chance(0.3f)) Put(Plant.Grass, x + R(-1f, 1f), y, z + R(-1f, 1f), R(1f, 1.6f));
                    }
                    else if (row == 1)
                    {
                        if (roll < 0.36) Put(Plant.ThicketB, x, y, z, R(0.8f, 1.2f));
                        else if (roll < 0.52) Put(Plant.Bamboo, x, y, z, R(0.85f, 1.25f));
                        else if (roll < 0.66) Put(Plant.Sapling, x, y, z, R(1.3f, 2f));
                        else if (roll < 0.74) Put(Plant.Banana, x, y, z, R(1.2f, 1.6f));
                        else if (roll < 0.84) Put(Plant.Tree, x, y, z, R(0.75f, 1.1f));
                        else if (roll < 0.92) Put(Plant.PalmB, x, y, z, R(0.8f, 1.2f));
                        else Put(Plant.TreeFern, x, y, z, R(1.1f, 1.5f));
                    }
                    else if (row == 2)
                    {
                        if (roll < 0.3) Put(Plant.Tree, x, y, z, R(0.95f, 1.45f));
                        else if (roll < 0.52) Put(Plant.TreeB, x, y, z, R(0.85f, 1.35f));
                        else if (roll < 0.76) Put(Plant.ThicketB, x, y, z, R(1.1f, 1.6f));
                        else if (roll < 0.86) Put(Plant.Palm, x, y, z, R(0.85f, 1.3f));
                        else if (roll < 0.93) Put(Plant.Bamboo, x, y, z, R(1f, 1.4f));
                        else Put(Plant.PalmB, x, y, z, R(1f, 1.4f));
                    }
                    else
                    {
                        if (roll < 0.34) Put(Plant.TreeB, x, y, z, R(1f, 1.7f));
                        else if (roll < 0.66) Put(Plant.Tree, x, y, z, R(1.1f, 1.7f));
                        else if (roll < 0.74) Put(Plant.Palm, x, y, z, R(1f, 1.5f));
                        else Put(Plant.ThicketB, x, y, z, R(1.5f, 2.2f));
                    }
                }
        }

        private static int s_farTris, s_farMeshes;

        /// <summary>Thousands of far crowns as merged cards: ten triangles each, three greens, sizes and heights jittered.</summary>
        private static void FarCrowns()
        {
            s_farTris = s_farMeshes = 0;
            var sectors = new GreenMesh[24];
            for (int ring = 0; ring < 3; ring++)
            {
                float from = ring == 0 ? 34f : ring == 1 ? 90f : 180f, to = ring == 0 ? 90f : ring == 1 ? 180f : 300f;
                float step = ring == 0 ? 4.6f : ring == 1 ? 6.8f : 10.5f;
                float mx = JunglePlan.HalfX + to, mz = JunglePlan.HalfZ + to;
                for (float gz = -mz; gz <= mz; gz += step)
                    for (float gx = -mx; gx <= mx; gx += step)
                    {
                        float x = gx + R(-0.48f, 0.48f) * step, z = gz + R(-0.48f, 0.48f) * step;
                        float o = Outside(x, z);
                        if (o < from || o >= to || River(x, z) < 3f) continue;
                        // gaps and groves
                        float grove = Mathf.PerlinNoise(x * 0.035f + 11f, z * 0.035f + 4f);
                        if (grove < 0.24f) continue;
                        float tone = Mathf.PerlinNoise(x * 0.021f + 71f, z * 0.021f + 13f) + R(-0.22f, 0.22f);
                        var cell = tone < 0.42f ? Leaf.ClumpDark : tone < 0.62f ? Leaf.ClumpMid : Leaf.ClumpBright;
                        float size = step * R(0.9f, 1.55f) * (Chance(0.07f) ? 1.6f : 1f);
                        float y = HeightAt(x, z);
                        int s = ring * 8 + Mathf.Clamp((int)((Mathf.Atan2(z, x) / 6.2832f + 0.5f) * 8f), 0, 7);
                        var m = sectors[s] ?? (sectors[s] = new GreenMesh());
                        var centre = new Vector3(x, y + size * R(0.28f, 0.6f), z);
                        float turn = R(0f, 60f);
                        for (int k = 0; k < 4; k++)
                        {
                            var face = Quaternion.Euler(R(-22f, 8f), turn + k * 90f + R(-20f, 20f), 0f) * Vector3.forward;
                            var off = face * (size * 0.22f) + new Vector3(0f, R(-0.12f, 0.18f) * size, 0f);
                            m.Card(centre + off, face, size * R(0.75f, 1.1f), size * R(0.65f, 1.05f), R(-35f, 35f), face, cell, false);
                        }
                        m.Card(centre + Vector3.up * (size * 0.22f), new Vector3(R(-0.3f, 0.3f), 1f, R(-0.3f, 0.3f)), size, size, R(0f, 360f), Vector3.up, cell, false);
                    }
            }
            var mat = JungleGreenAtlas.Get(s_c);
            var home = JungleContext.Child(s_c.Background, "FarForest");
            for (int i = 0; i < sectors.Length; i++)
            {
                if (sectors[i] == null) continue;
                var mesh = sectors[i].ToMesh("J_FarForest" + i);
                if (!s_c.Editor) mesh.UploadMeshData(true);
                var go = new GameObject("Far_" + i);
                go.layer = LR2RtPlants.GroundLayer;
                go.transform.SetParent(home, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                s_farTris += sectors[i].Tris;
                s_farMeshes++;
            }
        }
    }
}
