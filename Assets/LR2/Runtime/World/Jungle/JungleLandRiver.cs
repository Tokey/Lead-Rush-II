using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;

namespace LR2.World.Jungle
{
    /// <summary>
    /// The river: clear brown water over the bed, white water at rocks and fords, a low fall at the north end with higher
    /// water behind it, boulders and ledges on the banks, driftwood, and the loose stones of the field.
    /// </summary>
    public static class JungleLandRiver
    {
        private const float Fall = 46.9f, UpperY = JunglePlan.WaterY + 1.25f;

        public static void Build(JungleContext c, Transform home)
        {
            var water = Ribbon(-90f, Fall + 0.1f, JunglePlan.WaterY, 1.0f);
            var upper = Ribbon(Fall, 90f, UpperY, 1.0f);
            var drop = Drop();
            var flow = new Material[] { JungleLandMaterials.Water };
            Make(c, home, "River", Ribbon(-44f, Fall + 0.1f, JunglePlan.WaterY, 1.0f), flow[0]);
            // beyond the field: the same brown water, deeper to the eye, so it does not turn into a pale sheet
            Make(c, home, "River_Far", Ribbon(-90f, -44f, JunglePlan.WaterY, 1.0f), JungleLandMaterials.FarWater);
            Make(c, home, "River_Upper", upper, flow[0]);
            Make(c, home, "River_Fall", drop, JungleLandMaterials.Foam);
            FootstepWater(c, home, water);

            Leaves(c, home);
            var rock = new JungleLandRock.Batch();
            var moss = new JungleLandRock.Batch();
            var foam = new JungleLandRock.Batch();
            var far = new JungleLandRock.Batch();
            var rng = c.Rng("river rocks");
            float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();

            // boulders on the banks; the fords, the bridge and the nav links stay clear
            var walls = JungleContext.Child(home, "RockSolids");
            for (float z = -43f; z <= 44f; z += R(2.6f, 4.4f))
            {
                int side = rng.Next(2) * 2 - 1;
                if (Mathf.Abs(z + 22f) < 4.5f || Mathf.Abs(z - 20f) < 4.5f || z > -6f && z < 10f) continue;
                float s = R(0.45f, 0.95f), x = JunglePlan.RiverX(z) + side * (JunglePlan.RiverHalfWidth(z) + R(-0.5f, 0.5f));
                var size = new Vector3(s * R(0.9f, 1.35f), s * R(0.65f, 0.95f), s * R(0.9f, 1.25f));
                var at = new Vector3(x, JunglePlan.GroundY(x, z) + size.y * 0.3f, z);
                var turn = Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-12f, 12f));
                JungleLandRock.Add(rock, moss, at, size, turn, 1000 + (int)(z * 7f), s > 0.8f ? 4 : 3, R(0.2f, 0.7f));
                c.Solid(walls, "Rock", at, new Vector3(size.x * 1.45f, size.y * 1.4f, size.z * 1.45f), Quaternion.Euler(0f, turn.eulerAngles.y, 0f), SurfaceType.Concrete, null);
                if (at.y - size.y < JunglePlan.WaterY) Ring(foam, x, z, size.x * 1.5f, size.z * 2.3f, JunglePlan.WaterY + 0.012f);
                // smaller broken pieces at its foot
                for (int i = 0; i < 4; i++) Stone(rock, moss, x + R(-1.3f, 1.3f), z + R(-1.3f, 1.3f), R(0.1f, 0.26f), rng, 1);
            }
            // stepping stones and cobbles of the two fords, low enough to wade over
            foreach (float fz in new[] { -22f, 20f })
            {
                for (int i = 0; i < 150; i++)
                {
                    float z = fz + R(-4.2f, 4.2f), x = JunglePlan.RiverX(z) + R(-1f, 1f) * (JunglePlan.RiverHalfWidth(z) + 0.6f);
                    Stone(rock, i % 3 == 0 ? moss : null, x, z, R(0.07f, 0.2f) + (i % 14 == 0 ? 0.16f : 0f), rng, i % 14 == 0 ? 1 : 0);
                }
                for (int i = 0; i < 4; i++)
                {
                    float z = fz + R(-3f, 3f), x = JunglePlan.RiverX(z) + R(-3.6f, 3.6f);
                    Ring(foam, x, z + 0.5f, R(0.7f, 1.5f), R(1.4f, 2.8f), JunglePlan.WaterY + 0.01f);
                }
            }
            // rocks and white water along the foot of the fall
            for (float dx = -6.5f; dx <= 6.5f; dx += R(0.9f, 1.6f))
            {
                float x = JunglePlan.RiverX(Fall) + dx, s = R(0.4f, 0.95f) * (Mathf.Abs(dx) > 3.5f ? 1.5f : 0.75f);
                float z = Fall + R(-0.1f, 0.7f);
                JungleLandRock.Add(rock, moss, new Vector3(x, JunglePlan.WaterY - 0.1f + R(0f, 0.55f), z), new Vector3(s, s * R(0.7f, 1f), s * 1.1f),
                    Quaternion.Euler(R(-15f, 15f), R(0f, 360f), R(-15f, 15f)), 1700 + (int)(dx * 9f), s > 0.8f ? 3 : 2, 0.9f);
                Ring(foam, x + R(-0.5f, 0.5f), Fall - R(0.5f, 1.8f), R(1.2f, 2.2f), R(1.6f, 3.2f), JunglePlan.WaterY + 0.016f);
            }
            foreach (float k in new[] { -0.59f, 0.05f, 0.41f, 1.08f, -1.1f })
            {
                float x = JunglePlan.RiverX(Fall) + k * (JunglePlan.RiverHalfWidth(Fall) - 0.2f), s = R(0.55f, 0.95f);
                JungleLandRock.Add(rock, moss, new Vector3(x, UpperY - s * 0.55f, Fall + 0.1f), new Vector3(s * 0.8f, s, s * 1.4f), Quaternion.Euler(R(-20f, 20f), R(-30f, 30f), R(-20f, 20f)), 1750 + (int)(k * 20f), 3, 1f);
            }
            foreach (var q in new[] { new Vector2(3.3f, -3.8f), new Vector2(2.6f, -3.6f), new Vector2(-4.6f, -3.5f), new Vector2(-1.4f, -3.5f), new Vector2(1.3f, -2.7f), new Vector2(1.3f, 2.7f) })
            {
                Ring(foam, q.x, q.y, R(0.7f, 1.2f), R(1.2f, 2.4f), JunglePlan.WaterY + 0.014f);
                for (int i = 0; i < 5; i++) Stone(rock, moss, q.x + R(-0.7f, 0.7f), q.y + R(-0.6f, 0.4f), R(0.1f, 0.3f), rng, 1);
            }
            for (int i = 0; i < 46; i++)
            {
                float side = rng.Next(2) * 2 - 1, z = Fall + R(-1.4f, 1.6f);
                float x = JunglePlan.RiverX(z) + (i % 3 == 0 ? R(-5f, 5f) : side * (JunglePlan.RiverHalfWidth(z) + R(-0.8f, 2.4f)));
                float s = i % 3 == 0 ? R(0.2f, 0.45f) : R(0.5f, 1.3f);
                JungleLandRock.Add(rock, moss, new Vector3(x, i % 3 == 0 ? UpperY - s * 0.3f : JunglePlan.GroundY(x, z) + s * 0.1f, z), new Vector3(s, s * R(0.6f, 1f), s * R(0.9f, 1.3f)),
                    Quaternion.Euler(R(-20f, 20f), R(0f, 360f), R(-20f, 20f)), 1800 + i, 2, 0.95f);
            }
            // rock ledges standing out of the banks
            for (float z = -44f; z <= 44f; z += 1.7f)
                for (int side = -1; side <= 1; side += 2)
                {
                    if (Mathf.Abs(z + 22f) < 4f || Mathf.Abs(z - 20f) < 4f || Mathf.Abs(z) < 4f || R(0f, 1f) < 0.45f) continue;
                    float x = JunglePlan.RiverX(z) + side * (JunglePlan.RiverHalfWidth(z) + R(-1.1f, -0.2f));
                    JungleLandRock.Add(rock, moss, new Vector3(x, JunglePlan.WaterY - 0.06f, z), new Vector3(R(0.3f, 0.6f), R(0.14f, 0.3f), R(0.6f, 1.2f)),
                        Quaternion.Euler(R(-8f, 8f), R(-20f, 20f), R(-8f, 8f)), 1900 + (int)(z * 11f) + side, 2, 1f);
                }
            // loose stones: trail sides, crater rims, bars
            foreach (var t in JungleLandHeight.Trails)
                for (int i = 0; i + 1 < t.p.Length; i++)
                {
                    Vector2 a = t.p[i], b = t.p[i + 1], dir = (b - a).normalized;
                    int count = (int)((b - a).magnitude * 2.2f);
                    for (int k = 0; k < count; k++)
                    {
                        Vector2 p = Vector2.Lerp(a, b, R(0f, 1f)) + new Vector2(dir.y, -dir.x) * ((rng.Next(2) * 2 - 1) * (t.half + R(-0.35f, 0.5f)));
                        Stone(rock, null, p.x, p.y, R(0.02f, 0.065f), rng, 0);
                    }
                }
            foreach (var q in JungleLandHeight.Craters)
                for (int i = 0; i < 45; i++)
                {
                    float a = R(0f, 6.28f), r = q.z * R(0.8f, 1.8f);
                    Stone(rock, null, q.x + Mathf.Cos(a) * r, q.y + Mathf.Sin(a) * r, R(0.03f, 0.13f), rng, i % 6 == 0 ? 1 : 0);
                }
            foreach (var q in JungleLandHeight.Bars)
                for (int i = 0; i < 90; i++)
                {
                    float z = q.y + R(-q.z, q.z), x = JunglePlan.RiverX(z) + q.x + R(-q.w, q.w);
                    Stone(rock, null, x, z, R(0.03f, 0.11f), rng, i % 8 == 0 ? 1 : 0);
                }
            // boulders up the river beyond the field and beside the upper water
            for (int i = 0; i < 70; i++)
            {
                float z = (i % 2 == 0 ? 1f : -1f) * R(47.5f, 80f), x = JunglePlan.RiverX(z) + (rng.Next(2) * 2 - 1) * (JunglePlan.RiverHalfWidth(z) + R(-1.2f, 2.2f));
                float s = R(0.5f, 1.6f);
                JungleLandRock.Add(far, moss, new Vector3(x, JunglePlan.GroundY(x, z) + s * 0.2f, z), new Vector3(s, s * 0.8f, s * 1.1f), Quaternion.Euler(R(-15f, 15f), R(0f, 360f), R(-15f, 15f)), 2100 + i, 2, 0.8f);
                if (z < 0f && Mathf.Abs(x - JunglePlan.RiverX(z)) < JunglePlan.RiverHalfWidth(z) + 0.4f)
                    Ring(foam, x, z, s * 2f, s * 5f, JunglePlan.WaterY + 0.014f);
            }
            // torn streaks of white water down the far reach: from the field it shows that this is running water
            for (int i = 0; i < 46; i++)
            {
                float z = -R(45f, 82f), x = JunglePlan.RiverX(z) + R(-0.8f, 0.8f) * JunglePlan.RiverHalfWidth(z);
                Ring(foam, x, z, R(0.25f, 0.9f), R(1.6f, 5f), JunglePlan.WaterY + 0.016f);
            }

            var stoneMat = JungleLandMaterials.Rock(false);
            Solid(c, home, "River_Rocks", rock, stoneMat, true);
            Solid(c, home, "River_Moss", moss, JungleLandMaterials.Moss, false);
            Solid(c, home, "River_FarRocks", far, stoneMat, false);
            var f = JungleLandGround.Flat(c, home, "River_Foam", foam.v, foam.n, foam.uv, foam.t, JungleLandMaterials.Foam);
            f.gameObject.layer = LR2Layers.Water;

            Driftwood(c, home);
            Rubble(c, home);
            var go = new GameObject("River_Flow");
            go.transform.SetParent(home, false);
            var run = go.AddComponent<JungleLandFlow>();
            run.water = flow[0];
            run.foam = JungleLandMaterials.Foam;
        }

        private static void Solid(JungleContext c, Transform home, string name, JungleLandRock.Batch b, Material m, bool shadows)
        {
            if (b.t.Count == 0) return;
            c.Cells.Add(home, name, m, () => new LR2MapCells.Shape { v = b.v.ToArray(), n = b.n.ToArray(), uv = b.uv.ToArray(), t = b.t.ToArray() },
                LR2MapCells.Kind.Solid, shadows, false);
        }

        private static void Stone(JungleLandRock.Batch rock, JungleLandRock.Batch moss, float x, float z, float s, System.Random rng, int level)
        {
            float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            if (Mathf.Abs(x) > 48f || Mathf.Abs(z) > 46f) return;
            JungleLandRock.Add(rock, moss, new Vector3(x, JungleLandGround.Surface(x, z) + s * 0.18f, z), new Vector3(s, s * R(0.5f, 0.8f), s * R(0.8f, 1.3f)),
                Quaternion.Euler(R(-20f, 20f), R(0f, 360f), R(-20f, 20f)), rng.Next(40), level, R(0.2f, 0.9f));
        }

        private static (List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t) Ribbon(float z0, float z1, float y, float metres)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            int segs = Mathf.CeilToInt((z1 - z0) / 1.2f);
            const int Across = 8;
            for (int i = 0; i <= segs; i++)
            {
                float z = Mathf.Lerp(z0, z1, i / (float)segs), cx = JunglePlan.RiverX(z), hw = JunglePlan.RiverHalfWidth(z) + 2.6f;
                for (int j = 0; j <= Across; j++)
                {
                    float x = cx + (j / (float)Across * 2f - 1f) * hw;
                    v.Add(new Vector3(x, y, z));
                    n.Add(Vector3.up);
                    uv.Add(new Vector2((x - cx) * 0.21f, z * 0.17f));
                }
                if (i == segs) continue;
                for (int j = 0; j < Across; j++)
                {
                    int o = i * (Across + 1) + j;
                    t.Add(o); t.Add(o + Across + 1); t.Add(o + 1);
                    t.Add(o + 1); t.Add(o + Across + 1); t.Add(o + Across + 2);
                }
            }
            return (v, n, uv, t);
        }

        /// <summary>The fall: uneven chutes between dark boulders, each curving out on its own.</summary>
        private static (List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t) Drop()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            const int Across = 8, Down = 10;
            float cx = JunglePlan.RiverX(Fall), hw = JunglePlan.RiverHalfWidth(Fall) - 0.2f;
            foreach (var (c0, c1, lip, reach) in new[] { (-1f, -0.66f, -0.12f, 0.6f), (-0.52f, -0.03f, 0.02f, 1.15f), (0.13f, 0.34f, -0.2f, 0.5f), (0.48f, 0.97f, -0.04f, 0.9f) })
            {
                int first = v.Count;
                for (int i = 0; i <= Down; i++)
                    for (int j = 0; j <= Across; j++)
                    {
                        float u = j / (float)Across, d = i / (float)Down, side = u * 2f - 1f;
                        float rag = JungleLandHeight.Noise(u * 5f + c0 * 9f, d * 3f) - 0.5f;
                        float wide = 1f + 0.35f * d;   // the sheet spreads as it falls
                        float x = cx + ((c0 + c1) * 0.5f + side * (c1 - c0) * 0.5f * wide + rag * 0.05f) * hw;
                        float out_ = (reach * (1f - 0.35f * side * side) + rag * 0.35f) * Mathf.Sqrt(d);
                        float top = UpperY + lip * (1f - d) + rag * 0.09f - 0.07f * side * side;
                        v.Add(new Vector3(x, Mathf.Lerp(top, JunglePlan.WaterY - 0.05f, d * d * 0.7f + d * 0.3f), Fall + 0.15f - out_));
                        n.Add(new Vector3(side * 0.5f, 0.5f, -1f).normalized);
                        uv.Add(new Vector2(u * (c1 - c0) * hw * 0.45f + c0, d * 0.55f));
                    }
                for (int i = 0; i < Down; i++)
                    for (int j = 0; j < Across; j++)
                    {
                        int o = first + i * (Across + 1) + j;
                        t.Add(o); t.Add(o + 1); t.Add(o + Across + 1);
                        t.Add(o + 1); t.Add(o + Across + 2); t.Add(o + Across + 1);
                    }
            }
            return (v, n, uv, t);
        }

        private static void Ring(JungleLandRock.Batch b, float x, float z, float w, float len, float y)
        {
            // white water trailing downstream (toward -z) of a thing in the stream
            var g = new System.Random(unchecked((int)(x * 911f) * 397 ^ (int)(z * 613f)));
            float F() => (float)g.NextDouble();
            int count = Mathf.Clamp(Mathf.RoundToInt(w * len * 16f), 6, 44);
            for (int i = 0; i < count; i++)
            {
                float a = F() * Mathf.PI * 2f, r = F(), sn = Mathf.Sin(a);   // r even: flecks crowd the middle
                var c = new Vector3(x + Mathf.Cos(a) * r * w * 0.5f, y + F() * 0.003f, z + sn * r * len * (sn < 0f ? 0.7f : 0.22f));
                float s = (0.025f + 0.07f * F()) * (1.15f - r * 0.75f);
                int first = b.v.Count;
                for (int k = 0; k < 4; k++)
                {
                    float an = -k * Mathf.PI * 0.5f + (F() - 0.5f), d = s * (0.5f + F());
                    var p = c + new Vector3(Mathf.Cos(an) * d, 0f, Mathf.Sin(an) * d * 2.2f);
                    b.v.Add(p); b.n.Add(Vector3.up); b.uv.Add(new Vector2(p.x * 0.6f, p.z * 0.45f));
                }
                b.t.Add(first); b.t.Add(first + 1); b.t.Add(first + 2); b.t.Add(first); b.t.Add(first + 2); b.t.Add(first + 3);
            }
        }

        private static void Make(JungleContext c, Transform home, string name, (List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t) m, Material mat)
        {
            var r = JungleLandGround.Flat(c, home, name, m.v, m.n, m.uv, m.t, mat);
            r.gameObject.layer = LR2Layers.Water;
        }

        // a thin surface at the water line so that wading sounds and splashes are those of water
        private static void FootstepWater(JungleContext c, Transform home, (List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t) m)
        {
            var mesh = new Mesh { name = "Jungle_WaterCol" };
            mesh.SetVertices(m.v); mesh.SetTriangles(m.t, 0);
            mesh.RecalculateBounds();
            var go = new GameObject("River_WaterSurface");
            go.transform.SetParent(home, false);
            go.layer = LR2Layers.Water;
            var col = go.AddComponent<MeshCollider>();
            col.sharedMesh = mesh;
            // rays still find it (wading, splashes); soldiers, bodies and grenades pass through to the bed
            col.excludeLayers = LR2Layers.ToMask(LR2Layers.Character, LR2Layers.Ragdoll, LR2Layers.Debris);
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Water;
            c.MergedMeshes.Add(mesh);
        }

        // what broke off the bridge lies under the fallen slab's low end: a step up from the river bed onto it
        private static void Rubble(JungleContext c, Transform home)
        {
            var rock = new JungleLandRock.Batch();
            var rng = c.Rng("bridge rubble");
            float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            for (int i = 0; i < 26; i++)
            {
                float s = R(0.18f, 0.42f);
                JungleLandRock.Add(rock, null, new Vector3(R(3.3f, 4.9f), -1.02f + R(-0.08f, 0.08f), R(-2.3f, 2.3f)), new Vector3(s, s * 0.55f, s * R(0.8f, 1.2f)),
                    Quaternion.Euler(R(-15f, 15f), R(0f, 360f), R(-15f, 15f)), 2500 + i, 1, 1f);
            }
            Solid(c, home, "Bridge_Rubble", rock, JungleLandMaterials.Rock(false), true);
            c.Solid(home, "Bridge_Rubble_Step", new Vector3(3.9f, -1.02f, 0f), new Vector3(1.5f, 0.42f, 4.4f), SurfaceType.Concrete, null);
        }

        // leaves and sticks riding on the current: what shows the water moving, from near and in a still picture
        private static void Leaves(JungleContext c, Transform home)
        {
            var rng = c.Rng("river leaves");
            float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            const int Count = 520;
            var at = new Vector4[Count];   // z, place across (-1..1), size, turn
            int k = 0;
            while (k < Count)
            {
                // in rafts, thicker toward the banks
                float z = R(-70f, Fall - 1.5f), across = R(-1f, 1f);
                across = Mathf.Sign(across) * Mathf.Pow(Mathf.Abs(across), 0.6f) * 0.92f;
                for (int n = rng.Next(3, 14); n > 0 && k < Count; n--)
                    at[k++] = new Vector4(z + R(-0.8f, 0.8f), across + R(-0.11f, 0.11f), k % 23 == 0 ? R(0.22f, 0.45f) : R(0.035f, 0.085f), R(0f, 6.28f));
            }
            var go = new GameObject("River_Leaves");
            go.transform.SetParent(home, false);
            go.layer = LR2Layers.Water;
            var mesh = new Mesh { name = "JLand leaves" };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = JungleLandMaterials.Drift;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.rayTracingMode = RayTracingMode.Off;
            c.MergedMeshes.Add(mesh);
            go.AddComponent<JungleLandDrift>().Begin(mesh, at, -70f, Fall - 1.5f);
        }

        private static void Log(JungleLandRock.Batch b, Mesh m, Matrix4x4 at)
        {
            int first = b.v.Count;
            var v = m.vertices; var n = m.normals; var uv = m.uv;
            for (int i = 0; i < v.Length; i++)
            {
                b.v.Add(at.MultiplyPoint3x4(v[i]));
                b.n.Add(at.MultiplyVector(n[i]).normalized);
                b.uv.Add(uv[i]);
            }
            foreach (int i in m.triangles) b.t.Add(first + i);
            if (Application.isPlaying) Object.Destroy(m); else Object.DestroyImmediate(m);
        }

        private static void Driftwood(JungleContext c, Transform home)
        {
            var wood = new JungleLandRock.Batch();
            var rng = c.Rng("driftwood");
            float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            Vector2[] at = { new Vector2(2.7f, 10.5f), new Vector2(-2.6f, -11f), new Vector2(2.2f, -34f), new Vector2(-2.4f, 32f), new Vector2(-4.4f, 41f), new Vector2(4.5f, -40f), new Vector2(3.8f, 26f), new Vector2(2.9f, -3.2f), new Vector2(-2.7f, -2.6f) };
            int seed = 2300;
            foreach (var q in at)
            {
                float z = q.y, x = JunglePlan.RiverX(z) + q.x;
                float len = R(2.2f, 4f), rad = R(0.09f, 0.17f), yaw = R(-35f, 35f);
                var turn = Quaternion.Euler(R(83f, 94f), yaw, 0f);
                var start = new Vector3(x, Mathf.Max(JunglePlan.GroundY(x, z), JunglePlan.WaterY - 0.05f) + rad * 0.6f, z) - turn * Vector3.up * (len * 0.5f);
                Log(wood, JungleMeshes.TaperedTube(rad, rad * 0.55f, len, 9, 8, 0.07f, seed++), Matrix4x4.TRS(start, turn, Vector3.one));
                for (int i = 0; i < 3; i++)
                {
                    var from = start + turn * Vector3.up * (len * R(0.25f, 0.85f));
                    Log(wood, JungleMeshes.TaperedTube(rad * 0.45f, 0.012f, R(0.4f, 1.1f), 6, 4, 0.05f, seed++),
                        Matrix4x4.TRS(from, Quaternion.Euler(R(20f, 75f), R(0f, 360f), 0f), Vector3.one));
                }
            }
            // roots hanging out of the washed-out banks
            for (float z = -41f; z <= 42f; z += R(3.5f, 6f))
            {
                if (Mathf.Abs(z + 22f) < 5f || Mathf.Abs(z - 20f) < 5f || Mathf.Abs(z) < 4f) continue;
                int side = rng.Next(2) * 2 - 1;
                float edge = JunglePlan.RiverX(z) + side * (JunglePlan.RiverHalfWidth(z) + 1.3f);
                for (int i = 0; i < 6; i++)
                {
                    float zz = z + R(-0.8f, 0.8f), x = edge + R(-0.2f, 0.3f);
                    var from = new Vector3(x, JunglePlan.GroundY(x, zz) + 0.02f, zz);
                    var to = new Vector3(edge - side * R(0.5f, 1.2f), JunglePlan.WaterY - R(0.05f, 0.3f), zz + R(-0.5f, 0.5f));
                    var d = to - from;
                    Log(wood, JungleMeshes.TaperedTube(R(0.03f, 0.075f), 0.012f, d.magnitude, 6, 7, 0.09f, seed++),
                        Matrix4x4.TRS(from, Quaternion.FromToRotation(Vector3.up, d), Vector3.one));
                }
            }
            Solid(c, home, "River_Wood", wood, JungleLandMaterials.Wood, true);
        }
    }
}
