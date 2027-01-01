using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Where everything grows inside the field. Runs after the structures and props, and asks the colliders for free ground,
    /// so it fits whatever stands there. Lanes stay trodden in the middle, thicket stands at their edges.
    /// </summary>
    internal static partial class JungleGreen
    {
        private static JungleContext s_c;
        private static JungleFoliageRenderer s_draw;
        private static System.Random s_rng;
        private static int s_mask;
        private static Transform s_home;
        private static readonly List<Vector4> s_trunks = new List<Vector4>();   // x, foot, z, radius
        private static readonly Dictionary<int, GreenMesh> s_wood = new Dictionary<int, GreenMesh>();

        /// <summary>The bark mesh of the 24 m square at a point.</summary>
        private static GreenMesh Wood(float x, float z)
        {
            int key = Mathf.FloorToInt(x / 32f) * 64 + Mathf.FloorToInt(z / 32f);
            if (!s_wood.TryGetValue(key, out var m)) s_wood[key] = m = new GreenMesh();
            return m;
        }

        private static float R(float a, float b) => a + (float)s_rng.NextDouble() * (b - a);
        private static bool Chance(float p) => s_rng.NextDouble() < p;

        // the lanes: polylines from the camps over the fords and the bridge
        private static readonly Vector2[][] Trails =
        {
            new[] { V(-26, -32), V(-21, -27), V(-12, -22), V(-2, -22), V(8, -24), V(18, -22), V(24, -18) },
            new[] { V(-20, -2), V(-18, 0), V(-12, 0), V(12, 0), V(18, 0), V(24, -4) },
            new[] { V(-22, 33), V(-12, 22), V(-2, 20), V(8, 22), V(16, 29), V(18, 34) },
            new[] { V(-28, -32), V(-38, -22), V(-39, -8), V(-39, 14), V(-30, 31), V(-22, 34) },
            new[] { V(-21, -27), V(-18, -6), V(-18, 0), V(-15, 20), V(-12, 22) },
            new[] { V(31, -33), V(39, -29), V(39, -6), V(38, 15), V(30, 32), V(22, 33) },
            new[] { V(-10, -22), V(-12, -11), V(-10, 0) },
            new[] { V(13, -22), V(11, 0), V(11, 16), V(8, 22) },
        };

        private static Vector2 V(float x, float z) => new Vector2(x, z);

        private static float Trail(float x, float z)
        {
            var p = new Vector2(x, z);
            float best = 99f;
            foreach (var line in Trails)
                for (int i = 0; i < line.Length - 1; i++)
                {
                    Vector2 a = line[i], d = line[i + 1] - a;
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude);
                    best = Mathf.Min(best, (p - a - d * t).magnitude);
                }
            // the trails that the ground shows (boot marks, ruts) stay open as well
            return Mathf.Min(best, JungleLandHeight.NearestTrail(x, z) + 0.7f);
        }

        /// <summary>Inside the wreck or the temple's passage (or within the margin of it): nothing grows there.</summary>
        private static bool Indoors(Vector3 p, float margin)
        {
            if (p.y < 3.8f && p.x > -36f && p.x < -18.5f && p.z > 4.2f - margin && p.z < 6.4f + margin) return true;
            if (p.y < 2.9f && p.x > 36.05f - margin * 0.1f && p.x < 42.95f && p.z > -21.05f && p.z < -10.85f) return true;   // the hut
            var w = Quaternion.Inverse(Quaternion.Euler(0.6f, -24f, 2.2f)) * (p - new Vector3(24f, JunglePlan.AirstripY + 0.04f, 2f));
            return w.y < 3.6f && Mathf.Abs(w.x) < 2.1f + margin && w.z > -6.5f - margin && w.z < 9f + margin;
        }

        private static Plant AnyBanana() { int i = s_rng.Next(3); return i == 0 ? Plant.Banana : i == 1 ? Plant.BananaB : Plant.BananaC; }

        private static bool Big(Plant p) => p == Plant.Banana || p == Plant.BananaB || p == Plant.BananaC || p == Plant.Ear || p == Plant.Fan || p == Plant.Palm || p == Plant.PalmB
            || p == Plant.TreeFern || p == Plant.Bamboo || p == Plant.Thicket || p == Plant.Shrub || p == Plant.ShrubOld || p == Plant.Sapling || p == Plant.Heliconia;

        private static bool Paved(float x, float z) =>
            (x > 19.5f && x < 33.5f && z > -36f && z < 34f) || (x > -36.5f && x < -15f && z > -11f && z < 27f)
            || (Mathf.Abs(x) < 18f && Mathf.Abs(z) < 4f) || (x > 35f && x < 44.5f && z > -26f && z < -9f);

        /// <summary>Spawns, flags, crates, lamps and the like keep their room.</summary>
        private static bool Kept(float x, float z, float room)
        {
            float sq = room * room;
            foreach (var list in new[] { JunglePlan.TeamA, JunglePlan.TeamB, JunglePlan.BackA, JunglePlan.BackB, JunglePlan.Duel, JunglePlan.Ffa,
                                         JunglePlan.Flags, JunglePlan.Crates, JunglePlan.GrenadeStations, JunglePlan.Drops })
                foreach (var p in list)
                    if ((p.x - x) * (p.x - x) + (p.z - z) * (p.z - z) < sq) return true;
            foreach (var l in JunglePlan.Lamps)
                if ((l.at.x - x) * (l.at.x - x) + (l.at.z - z) * (l.at.z - z) < sq) return true;
            return false;
        }

        /// <summary>Open ground at the plan's height: nothing built on it, not under water, no collider within the radius.</summary>
        private static bool Free(float x, float z, float radius, out float y, bool water = false)
        {
            y = JunglePlan.GroundY(x, z);
            if (!water && y < JunglePlan.WaterY + 0.04f) return false;
            if (!Physics.Raycast(new Vector3(x, 15f, z), Vector3.down, out var hit, 30f, s_mask, QueryTriggerInteraction.Ignore)) return false;
            if (Mathf.Abs(hit.point.y - y) > 0.4f) return false;
            y = hit.point.y;
            return radius <= 0f || !Physics.CheckCapsule(new Vector3(x, y + radius + 0.15f, z), new Vector3(x, y + radius + 1.4f, z), radius, s_mask, QueryTriggerInteraction.Ignore);
        }

        private static void Put(Plant p, Vector3 at, float yaw, float scale, float lean = 0f)
        {
            var q = Quaternion.Euler(R(-lean, lean), yaw, R(-lean, lean));
            var size = new Vector3(scale, scale * R(0.88f, 1.15f), scale);
            if (Indoors(at, Big(p) ? 1.3f : 0f)) return;
            s_draw.Add(p, Matrix4x4.TRS(at, q, size));
        }

        private static void Put(Plant p, float x, float y, float z, float scale) => Put(p, new Vector3(x, y - 0.06f, z), R(0f, 360f), scale, 5f);

        /// <summary>A plant tall enough to hide a soldier hides him from the bots too.</summary>
        private static void Hide(float x, float y, float z, float radius, float height, float density)
        {
            if (!Indoors(new Vector3(x, y, z), 1.3f)) JungleFoliageCover.Add(new Vector3(x, y, z), radius, y - 0.1f, y + height, density);
        }

        public static void Field(JungleContext c)
        {
            s_c = c;
            s_rng = c.Rng("green field");
            s_mask = LR2Layers.ToMask(LR2Layers.Default, LR2Layers.Obstacle);
            s_trunks.Clear();
            s_wood.Clear();
            s_home = JungleContext.Child(c.Nature, "Green");
            s_draw = s_home.gameObject.AddComponent<JungleFoliageRenderer>();
            s_draw.Init(JungleGreenAtlas.Get(c));
            Physics.SyncTransforms();
            Trees();
            Palms();
            Logs();
            Groves();
            Feet();
            Floor();
            Edge();
            WoodMeshes();
        }

        private static void WoodMeshes()
        {
            var mat = JungleGreenAtlas.Get(s_c);
            foreach (var kv in s_wood)
            {
                var go = new GameObject("Wood_" + kv.Key);
                go.transform.SetParent(s_home, false);
                go.AddComponent<MeshFilter>().sharedMesh = kv.Value.ToMesh("J_Wood" + kv.Key);
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
            }
            s_wood.Clear();
        }

        private static void Trees()
        {
            for (int i = 0; i < JunglePlan.CanopyRing.Length; i++) GreatTree(JunglePlan.CanopyRing[i], i);
            Vector2[] more = { V(-31, -19), V(-5, -34), V(-4, 31), V(37, 9), V(-43, 9), V(8, -33), V(-19, 29) };
            for (int i = 0; i < more.Length; i++) GreatTree(more[i], 40 + i);
        }

        /// <summary>Buttressed trunk with collider, a crown high over the field.</summary>
        private static void GreatTree(Vector2 p, int i)
        {
            float x = p.x, z = p.y, y = JunglePlan.GroundY(x, z);
            bool found = false;
            for (int t = 0; t < 25 && !found; t++)
            {
                float reach = t == 0 ? 0f : 1f + (t - 1) / 8 * 1.1f, a = t * 0.785f;
                x = p.x + Mathf.Cos(a) * reach; z = p.y + Mathf.Sin(a) * reach;
                found = JunglePlan.GroundY(x, z) >= JunglePlan.WaterY + 0.1f && !Kept(x, z, 2.2f) && Trail(x, z) > 1.3f && Free(x, z, 0.7f, out y);
            }
            if (!found) { Debug.Log($"[LR2] JUNGLE no room for a great tree at {p.x},{p.y}"); return; }
            float h = R(10f, 14.5f), r = R(0.4f, 0.62f);
            var foot = new Vector3(x, y - 0.4f, z);
            var lean = new Vector3(R(-0.06f, 0.06f), 1f, R(-0.06f, 0.06f));
            var m = Wood(x, z);
            var pts = GreenMesh.Arc(foot, lean, h + 0.8f, Vector3.up, 0.08f, 7);
            m.Trunk(pts, r * 1.15f, r * 0.55f, 18, 0.1f, 300 + i);
            var top = pts[pts.Length - 1];
            // lower boughs, broken short by shell fire on some
            for (int b = 0; b < 3; b++)
            {
                float a = R(0f, 6.28f);
                var from = pts[3 + b];
                var bough = GreenMesh.Arc(from, new Vector3(Mathf.Sin(a), R(0.3f, 0.9f), Mathf.Cos(a)), R(1.2f, 3f), Vector3.up, 0.5f, 3);
                m.Trunk(bough, r * 0.32f, r * 0.08f, 8, 0.08f, 320 + i + b, 0.7f);
                if (b > 0) Put(Plant.Crown, bough[3], R(0f, 360f), R(0.32f, 0.48f));
            }
 s_c.Solid(s_home, "Trunk_" + i, foot + Vector3.up * (h * 0.45f), new Vector3(r * 1.7f, h * 0.9f, r * 1.7f), SurfaceType.Wood, null);
            Buttress(foot, y, r, i);
            Put(Chance(0.55f) ? Plant.Crown : Plant.CrownB, top - Vector3.up * 0.3f, R(0f, 360f), R(1.15f, 1.5f));
            s_trunks.Add(new Vector4(x, y, z, r));
            // creepers up the trunk
            for (int k = 0; k < 17; k++)
            {
                float a = R(0f, 360f), up = k < 6 ? R(0.3f, 2.6f) : R(1f, h * 0.8f);
                var n = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                var at = Vector3.Lerp(pts[0], top, (up + 0.4f) / (h + 0.8f)) + n * (r * Mathf.Lerp(1.1f, 0.65f, up / h));
                s_draw.Add(Plant.Ivy, Matrix4x4.TRS(at, Quaternion.Euler(0f, a, 0f), new Vector3(0.6f, R(0.7f, 1.5f), 0.6f)));
                // moss cushions on the bark, turned out of the trunk
                if (k % 2 == 0) s_draw.Add(Plant.Moss, Matrix4x4.TRS(at - n * 0.04f, Quaternion.FromToRotation(Vector3.up, n), new Vector3(0.45f, 0.7f, 0.7f)));
            }
        }

        private static void Buttress(Vector3 foot, float ground, float r, int i)
        {
            var m = Wood(foot.x, foot.z);
            var bark = JungleGreenAtlas.Uv(Leaf.Bark);
            int fins = 4 + (i % 2);
            float start = R(0f, 6.28f);
            for (int f = 0; f < fins; f++)
            {
                float a = start + f * 6.283f / fins + R(-0.25f, 0.25f), reach = r * R(2.1f, 3.3f), high = R(1.1f, 2.3f);
                var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                var side = Vector3.Cross(Vector3.up, d);
                // a round-backed root: thick at the foot, thinning out along the ground; it follows the slope it stands on
                const int Segs = 8, Around = 9;
                int first = m.v.Count;
                for (int s = 0; s <= Segs; s++)
                {
                    float t = s / (float)Segs;
                    float wave = Mathf.Sin(t * 5f + f) * 0.14f * t;
                    var basePos = new Vector3(foot.x, 0f, foot.z) + d * (r * 0.45f + (reach - r * 0.45f) * t) + side * wave;
                    float local = Mathf.Min(ground, JunglePlan.GroundY(basePos.x, basePos.z));
                    float gy = local - 0.14f;
                    float hy = local + high * 0.55f * Mathf.Pow(1f - t, 2f) + Mathf.Lerp(0.2f, 0.02f, t) * (1f + 0.3f * Mathf.Sin(t * 9f + f));
                    float thick = Mathf.Lerp(r * 0.46f, 0.07f, t) * (1f + 0.16f * Mathf.Sin(t * 11f + f * 2f));
                    for (int k = 0; k < Around; k++)
                    {
                        float an = Mathf.PI * k / (Around - 1);   // from one foot over the back to the other
                        float cs = -Mathf.Cos(an), sn = Mathf.Max(0f, Mathf.Sin(an));   // a sine a hair below zero has no power
                        float wide = Mathf.Sign(cs) * Mathf.Pow(Mathf.Abs(cs), 0.8f);
                        var p = basePos + side * (wide * thick * (1.2f - 0.35f * sn));
                        p.y = Mathf.Lerp(gy, hy, Mathf.Pow(sn, 0.6f));
                        m.v.Add(p); m.n.Add((side * cs + Vector3.up * (sn * 0.45f) + d * 0.15f).normalized);
                        // the bark runs along the root at the same size as on the trunk
                        m.uv.Add(new Vector2(bark.xMin + bark.width * k / (Around - 1f), bark.yMin + bark.height * Mathf.PingPong(t * reach / 1.7f + f * 0.37f, 1f)));
                    }
                }
                for (int s = 0; s < Segs; s++)
                    for (int k = 0; k < Around - 1; k++)
                    {
                        int a0 = first + s * Around + k, b0 = a0 + 1, c0 = a0 + Around, e0 = c0 + 1;
                        m.t.Add(a0); m.t.Add(c0); m.t.Add(b0); m.t.Add(b0); m.t.Add(c0); m.t.Add(e0);
                    }
                // five steps under the crest of the root, each no higher than the mesh at its far end: nothing invisible stands proud of it
                for (int part = 0; part < 5; part++)
                {
                    float t0 = part * 0.15f, t1 = t0 + 0.15f, tm = t0 + 0.075f;
                    float crest = high * 0.55f * (1f - t1) * (1f - t1) + Mathf.Lerp(0.2f, 0.02f, t1) * (1f + 0.3f * Mathf.Sin(t1 * 9f + f));
                    var mid = new Vector3(foot.x, 0f, foot.z) + d * (r * 0.45f + (reach - r * 0.45f) * tm) + side * (Mathf.Sin(tm * 5f + f) * 0.14f * tm);
                    float low = Mathf.Min(ground, JunglePlan.GroundY(mid.x, mid.z));
                    mid.y = low + crest * 0.5f - 0.07f;
                    float wide = Mathf.Lerp(r * 0.46f, 0.07f, tm) * 1.5f;
                    s_c.Solid(s_home, "Buttress", mid, new Vector3(wide, crest + 0.14f, (reach - r * 0.45f) * 0.15f),
                        Quaternion.LookRotation(d), SurfaceType.Wood, null);
                }
                if (Chance(0.6f)) Put(Plant.Moss, foot.x + d.x * reach * 0.55f, ground, foot.z + d.z * reach * 0.55f, R(0.8f, 1.3f));
            }
        }

        private static void Palms()
        {
            Vector2[] at =
            {
                V(-40, -13), V(-33, -20), V(-16, -17), V(-7, -18), V(9, -12), V(14, -25), V(-8, 9), V(-14, 33), V(6, 29), V(10, 8),
                V(36, 20), V(40, -34), V(-43, 33), V(17, -6), V(-9, -30), V(35, -30),
            };
            foreach (var p in at)
            {
                if (Kept(p.x, p.y, 1.8f) || !Free(p.x, p.y, 0.4f, out float y)) continue;
                bool fern = Chance(0.3f);
                float s = R(0.85f, 1.15f), yaw = R(0f, 360f);
                var kind = fern ? Plant.TreeFern : Chance(0.5f) ? Plant.Palm : Plant.PalmB;
                Put(kind, new Vector3(p.x, y - 0.05f, p.y), yaw, s);
                float h = fern ? 2.8f : kind == Plant.Palm ? 8f : 5.5f;
                s_c.Solid(s_home, "PalmTrunk", new Vector3(p.x, y + h * 0.5f * s - 0.2f, p.y), new Vector3(0.36f, h * s, 0.36f), SurfaceType.Wood, null);
                s_trunks.Add(new Vector4(p.x, y, p.y, 0.25f));
            }
        }

        private static void Logs()
        {
            // fallen trunks beside the lanes, low cover
            float[,] at =
            {
                { -31f, -15.5f, -25.5f, -13.5f }, { -12.5f, 6f, -11.5f, 11.5f }, { 36f, 24f, 41f, 21f }, { 12f, -9f, 16f, -4.5f },
                { -8f, 29f, -2.5f, 27.5f }, { -43f, 2f, -41.5f, 7f }, { -16f, -31f, -11f, -33f }, { 13f, 18f, 17f, 21.5f }, { -30f, -40f, -24f, -41f },
            };
            for (int i = 0; i < at.GetLength(0); i++)
            {
                Vector2 a = V(at[i, 0], at[i, 1]), b = V(at[i, 2], at[i, 3]);
                Vector2 mid = (a + b) * 0.5f;
                float rad = R(0.34f, 0.55f);
                if (Kept(a.x, a.y, 1.8f) || Kept(mid.x, mid.y, 2.2f) || Kept(b.x, b.y, 1.8f)) continue;
                if (!Free(a.x, a.y, 0.3f, out float ya) || !Free(b.x, b.y, 0.3f, out float yb) || !Free(mid.x, mid.y, 0.4f, out _)) continue;
                Vector3 pa = new Vector3(a.x, ya + rad * 0.6f, a.y), pb = new Vector3(b.x, yb + rad * 0.6f, b.y), d = pb - pa;
                var m = Wood(mid.x, mid.y);
                var pts = new Vector3[7];
                for (int k = 0; k < 7; k++) pts[k] = pa + d * (k / 6f) + Vector3.up * (R(-0.05f, 0.05f));
                m.Trunk(pts, rad, rad * 0.78f, 16, 0.08f, 500 + i, 0.8f);
                // torn ends and the stubs of boughs
                for (int k = 0; k < 16; k++)
                {
                    bool atA = k < 8;
                    float an = k * 0.785f;
                    var q = Quaternion.FromToRotation(Vector3.forward, d.normalized);
                    var rim = (atA ? pa : pb) + q * new Vector3(Mathf.Cos(an), Mathf.Sin(an), 0f) * (rad * (atA ? 0.72f : 0.55f));
                    var tip = rim + d.normalized * (atA ? -1f : 1f) * R(0.1f, 0.55f);
                    m.Tube(new[] { rim, tip }, rad * 0.3f, 0.01f, 4, Leaf.Bark);
                }
                for (int k = 0; k < 3; k++)
                {
                    var from = pts[1 + k * 2];
                    var dir = Quaternion.AngleAxis(R(-70f, 70f), d.normalized) * Vector3.up;
                    m.Tube(new[] { from, from + dir * R(rad + 0.15f, rad + 0.6f) }, rad * 0.22f, rad * 0.06f, 5, Leaf.Bark);
                }
                s_c.Solid(s_home, "FallenTrunk", (pa + pb) * 0.5f, new Vector3(rad * 1.7f, rad * 1.7f, d.magnitude), Quaternion.LookRotation(d), SurfaceType.Wood, null);
                for (int k = 0; k <= 4; k++)
                {
                    var p = pa + d * (k / 4f);
                    s_draw.Add(Plant.Moss, Matrix4x4.TRS(p + Vector3.up * (rad * 0.72f), Quaternion.Euler(R(-8f, 8f), R(0f, 360f), R(-8f, 8f)), Vector3.one * R(0.55f, 0.85f)));
                    var side = Vector3.Cross(d, Vector3.up).normalized * (k % 2 == 0 ? 1f : -1f);
                    var g = p + side * (rad + 0.12f);
                    Put(k % 3 == 0 ? Plant.Mushrooms : Plant.FernB, g.x, JunglePlan.GroundY(g.x, g.z), g.z, k % 3 == 0 ? 1.4f : R(0.6f, 0.9f));
                }
            }

            // stumps and shell-broken trunks
            Vector2[] stumps = { V(-24, -20), V(-6, -14), V(14, -14), V(-24, 30), V(4, 33), V(40, 30), V(-40, -30), V(16, 9), V(-13, 17) };
            for (int i = 0; i < stumps.Length; i++)
            {
                var p = stumps[i];
                if (Kept(p.x, p.y, 2f) || !Free(p.x, p.y, 0.55f, out float y)) continue;
                float rad = R(0.28f, 0.45f), h = i % 3 == 0 ? R(2.4f, 3.6f) : R(0.8f, 1.25f);
                var m = Wood(p.x, p.y);
                var foot = new Vector3(p.x, y - 0.25f, p.y);
                m.Trunk(new[] { foot, foot + Vector3.up * 0.55f, foot + Vector3.up * (h * 0.7f), foot + Vector3.up * h }, rad * 1.35f, rad * 0.85f, 14, 0.1f, 700 + i, 0.7f);
                for (int k = 0; k < 11; k++)
                {
                    float an = k * 0.571f;
                    var rim = foot + Vector3.up * (h - 0.05f) + new Vector3(Mathf.Cos(an), 0f, Mathf.Sin(an)) * (rad * R(0.35f, 0.75f));
                    m.Tube(new[] { rim, rim + new Vector3(R(-0.1f, 0.1f), R(0.15f, 0.8f), R(-0.1f, 0.1f)) }, rad * 0.27f, 0.008f, 4, Leaf.Bark);
                }
                for (int k = 0; k < 4; k++)
                {
                    float an = k * 1.57f + R(-0.4f, 0.4f);
                    var out1 = new Vector3(Mathf.Cos(an), 0f, Mathf.Sin(an));
                    m.Tube(new[] { foot + Vector3.up * 0.55f, foot + out1 * (rad * 1.7f) + Vector3.up * 0.28f, foot + out1 * (rad * 3f) + Vector3.up * 0.1f }, rad * 0.35f, 0.04f, 6, Leaf.Bark);
                }
                s_c.Solid(s_home, "Stump", foot + Vector3.up * (h * 0.5f), new Vector3(rad * 1.8f, h, rad * 1.8f), SurfaceType.Wood, null);
                Put(Plant.Moss, p.x, y, p.y, R(0.9f, 1.3f));
                Put(Plant.Mushrooms, p.x + rad * 1.6f, y, p.y, 1.3f);
                s_trunks.Add(new Vector4(p.x, y, p.y, rad));
            }
        }

        private static void Groves()
        {
            // bamboo: thick enough to stop a soldier, the culms show it
            Vector2[] bamboo = { V(-42, -14), V(-13, -37), V(36, 30), V(-9, 33), V(15, -37), V(-40, 35), V(-14, -15), V(12, 25), V(42, 16), V(9, -19) };
            foreach (var p in bamboo)
            {
                if (Kept(p.x, p.y, 2f) || Trail(p.x, p.y) < 1.8f || !Free(p.x, p.y, 0.6f, out float y)) continue;
                float s = R(0.85f, 1.1f);
                Put(Plant.Bamboo, p.x, y, p.y, s);
                s_c.Solid(s_home, "Bamboo", new Vector3(p.x, y + 1.6f, p.y), new Vector3(0.8f, 3.4f, 0.8f), SurfaceType.Wood, null);
                Hide(p.x, y, p.y, 0.9f * s, 4f, 1.2f);
                for (int k = 0; k < 6; k++)
                {
                    float a = k * 1.05f, x = p.x + Mathf.Cos(a) * R(0.9f, 1.4f), z = p.y + Mathf.Sin(a) * R(0.9f, 1.4f);
                    if (Free(x, z, 0.15f, out float gy)) Put(k % 2 == 0 ? Plant.Fern : Plant.Litter, x, gy, z, R(0.7f, 1f));
                }
            }
        }

        /// <summary>Ferns, grass and moss at the foot of every wall, rock, crate and trunk.</summary>
        private static void Feet()
        {
            var boxes = s_c.Root.GetComponentsInChildren<BoxCollider>();
            foreach (var box in boxes)
            {
                if (box.gameObject.layer != LR2Layers.Default) continue;
                var b = box.bounds;
                if (Mathf.Abs(b.center.x) > 46f || Mathf.Abs(b.center.z) > 44f) continue;
                if (b.min.y > JunglePlan.GroundY(b.center.x, b.center.z) + 0.5f) continue;
                float w = b.size.x + 0.4f, d = b.size.z + 0.4f, round = 2f * (w + d);
                for (float s = R(0f, 0.8f); s < round; s += R(0.65f, 1.3f))
                {
                    float x, z;
                    if (s < w) { x = b.min.x - 0.2f + s; z = b.min.z - 0.2f; }
                    else if (s < w + d) { x = b.max.x + 0.2f; z = b.min.z - 0.2f + (s - w); }
                    else if (s < 2f * w + d) { x = b.max.x + 0.2f - (s - w - d); z = b.max.z + 0.2f; }
                    else { x = b.min.x - 0.2f; z = b.max.z + 0.2f - (s - 2f * w - d); }
                    if (Kept(x, z, 0.7f) || !Free(x, z, 0f, out float y)) continue;
                    bool trod = Trail(x, z) < 1.4f;
                    double roll = s_rng.NextDouble();
                    if (roll < 0.4) Put(Plant.Grass, x, y, z, R(0.55f, 1f));
                    else if (roll < 0.6 && !trod) Put(Plant.FernB, x, y, z, R(0.55f, 0.95f));
                    else if (roll < 0.72) Put(Plant.Moss, x, y, z, R(0.6f, 1.1f));
                    else if (roll < 0.8 && !Paved(x, z) && !trod) Put(Plant.Fern, x, y, z, R(0.6f, 0.85f));
                    else if (roll < 0.9) Put(Plant.Litter, x, y, z, R(0.5f, 0.8f));
                }
            }
        }

        private static void Floor()
        {
            const float Step = 1.25f;
            for (float gz = -43f; gz <= 43f; gz += Step)
                for (float gx = -45f; gx <= 45f; gx += Step)
                {
                    float x = gx + R(-0.55f, 0.55f), z = gz + R(-0.55f, 0.55f);
                    float y = JunglePlan.GroundY(x, z);
                    float trail = Trail(x, z);
                    if (y < JunglePlan.WaterY + 0.3f)
                    {
                        // reeds stand along the water, thinned at the fords
                        if (y > JunglePlan.WaterY - 0.3f && trail > 2f && !Kept(x, z, 1.5f) && Chance(0.45f) && Free(x, z, 0.2f, out float wy, true))
                        {
                            float s = R(0.6f, 1.1f);
                            Put(Plant.Reeds, x, wy, z, s);
                            if (s > 0.85f) Hide(x, wy, z, 0.45f, 1.4f * s, 1.2f);
                        }
                        continue;
                    }
                    if (!Free(x, z, 0.1f, out y)) continue;
                    if (Paved(x, z))
                    {
                        // tufts in the cracks
                        if (Chance(0.09f)) Put(Chance(0.6f) ? Plant.Grass : Plant.GrassDry, x, y, z, R(0.25f, 0.55f));
                        else if (Chance(0.035f)) Put(Plant.Litter, x, y, z, R(0.5f, 0.9f));
                        continue;
                    }
                    double roll = s_rng.NextDouble();
                    if (trail < 1.3f)
                    {
                        if (roll < 0.14) Put(Chance(0.5f) ? Plant.Grass : Plant.GrassDry, x, y, z, R(0.3f, 0.5f));
                        else if (roll < 0.24) Put(Plant.Litter, x, y, z, R(0.6f, 0.9f));
                        continue;
                    }
                    if (trail < 2.3f || Kept(x, z, 1.6f))
                    {
                        if (roll < 0.45) Put(Plant.Grass, x, y, z, R(0.5f, 0.95f));
                        else if (roll < 0.57) Put(Plant.FernB, x, y, z, R(0.45f, 0.75f));
                        else if (roll < 0.72) Put(Plant.Litter, x, y, z, R(0.7f, 1.1f));
                        else if (roll < 0.77) Put(Plant.Moss, x, y, z, R(0.6f, 1f));
                        continue;
                    }
                    float patch = Mathf.PerlinNoise(x * 0.12f + 31f, z * 0.12f + 77f);
                    float edge = Mathf.Min(JunglePlan.HalfX - Mathf.Abs(x), JunglePlan.HalfZ - Mathf.Abs(z));
                    if (patch > 0.5f || edge < 5f)
                    {
                        bool room = trail > 3.2f && Free(x, z, 0.45f, out _);
                        if (roll < 0.2) { Put(Plant.Fern, x, y, z, R(0.8f, 1.25f)); }
                        else if (roll < 0.32) { float s = R(0.8f, 1.35f); Put(Chance(0.3f) ? Plant.ShrubOld : Plant.Shrub, x, y, z, s); if (s > 1f) Hide(x, y, z, 0.7f * s, 1.35f * s, 1.3f); }
                        else if (roll < 0.47) Put(Plant.Grass, x, y, z, R(0.7f, 1.3f));
                        else if (roll < 0.52) { float s = R(0.8f, 1.25f); Put(Plant.Ear, x, y, z, s); if (s > 1f) Hide(x, y, z, 0.65f * s, 1.15f * s, 1.2f); }
                        else if (roll < 0.555) Put(Plant.Heliconia, x, y, z, R(0.8f, 1.2f));
                        else if (roll < 0.66) Put(Plant.FernB, x, y, z, R(0.7f, 1.2f));
                        else if (roll < 0.73) Put(Plant.Litter, x, y, z, R(0.8f, 1.2f));
                        else if (roll < 0.745) Put(Plant.Mushrooms, x, y, z, R(0.9f, 1.5f));
                        else if (roll < 0.79 && room) { float s = R(0.65f, 1.35f); Put(AnyBanana(), x, y, z, s); Hide(x, y, z, 0.8f * s, 2.3f * s, 1.3f); }
                        else if (roll < 0.82 && room) { float s = R(0.8f, 1.2f); Put(Plant.Fan, x, y, z, s); Hide(x, y + 1f, z, 0.9f * s, 1.8f * s, 1.2f); }
                        else if (roll < 0.84 && room) Put(Plant.Sapling, x, y, z, R(0.8f, 1.3f));
                        else if (roll < 0.875 && room) { float s = R(0.55f, 0.85f); Put(Plant.Thicket, x, y, z, s); Hide(x, y, z, 1.2f * s, 2.1f * s, 1.6f); }
                    }
                    else
                    {
                        if (roll < 0.36) Put(Chance(0.8f) ? Plant.Grass : Plant.GrassDry, x, y, z, R(0.6f, 1.1f));
                        else if (roll < 0.5) Put(Plant.Litter, x, y, z, R(0.8f, 1.2f));
                        else if (roll < 0.6) Put(Plant.Fern, x, y, z, R(0.55f, 0.9f));
                        else if (roll < 0.7) Put(Plant.FernB, x, y, z, R(0.6f, 1f));
                        else if (roll < 0.74) { float s = R(0.6f, 0.9f); Put(Plant.Shrub, x, y, z, s); }
                        else if (roll < 0.78) Put(Plant.Moss, x, y, z, R(0.7f, 1.3f));
                    }
                }
        }

        /// <summary>A belt of thicket just inside the border, so the wall of the forest starts within the field.</summary>
        private static void Edge()
        {
            float w = JunglePlan.HalfX - 2.2f, d = JunglePlan.HalfZ - 2.2f, round = 4f * (w + d);
            for (float s = 0f; s < round; s += R(1f, 1.7f))
            {
                float x, z;
                if (s < 2f * w) { x = -w + s; z = -d; }
                else if (s < 2f * w + 2f * d) { x = w; z = -d + (s - 2f * w); }
                else if (s < 4f * w + 2f * d) { x = w - (s - 2f * w - 2f * d); z = d; }
                else { x = -w; z = d - (s - 4f * w - 2f * d); }
                x += R(-0.6f, 0.6f); z += R(-0.6f, 0.6f);
                float fx = x + Mathf.Sign(x) * (Mathf.Abs(x) > w - 1f ? 1.6f : 0f), fz = z + Mathf.Sign(z) * (Mathf.Abs(z) > d - 1f ? 1.6f : 0f);
                if (Free(fx, fz, 0f, out float fy) && Trail(fx, fz) > 1.5f) Put(Chance(0.5f) ? Plant.FernB : Plant.Fern, fx, fy, fz, R(0.6f, 0.95f));
                if (Chance(0.16f)) continue;
                if (Kept(x, z, 2.2f) || Trail(x, z) < 2f || Paved(x, z) || !Free(x, z, 0.25f, out float y)) continue;
                double roll = s_rng.NextDouble();
                if (roll < 0.34) { float k = R(0.7f, 1.05f); Put(Plant.Thicket, x, y, z, k); Hide(x, y, z, 1.3f * k, 2.2f * k, 1.5f); }
                else if (roll < 0.52) { float k = R(0.7f, 1.35f); Put(AnyBanana(), x, y, z, k); Hide(x, y, z, 0.8f * k, 2.3f * k, 1.3f); }
                else if (roll < 0.66) { float k = R(1.1f, 1.6f); Put(Plant.Shrub, x, y, z, k); Hide(x, y, z, 0.7f * k, 1.3f * k, 1.3f); }
                else if (roll < 0.76) Put(Plant.Fern, x, y, z, R(1.1f, 1.5f));
                else if (roll < 0.86) Put(Plant.Fan, x, y, z, R(0.9f, 1.3f));
                else if (roll < 0.93) Put(Plant.Ear, x, y, z, R(1f, 1.5f));
                else Put(Plant.TreeFern, x, y, z, R(0.8f, 1.1f));
            }
        }
    }
}
