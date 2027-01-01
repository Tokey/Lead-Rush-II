using System.Collections.Generic;
using LR2.FX;
using UnityEngine;
using Canvas = LR2.World.Jungle.JungleLandCanvas;

namespace LR2.World.Jungle
{
    /// <summary>
    /// What lies on the ground as soft-edged mesh decals: trodden tracks with tyre and boot prints, moss, wet mud, fallen
    /// leaves, grit, and the broken surface of the airstrip over red earth.
    /// </summary>
    public static class JungleLandMarks
    {
        private sealed class Sheet
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();
        }

        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        private static Material Decal(string name, System.Func<Canvas> take, float smooth, float bump, int order, bool clamp) =>
            JungleLandMaterials.Get("mark " + name, () => MakeDecal(name, take(), smooth, bump, order, clamp));

        private static Material MakeDecal(string name, Canvas c, float smooth, float bump, int order, bool clamp)
        {
            var lib = LR2FxLibrary.Instance;
            var m = new Material(lib.blastCrater) { name = "M_JLand_mark " + name, enableInstancing = true };
            if (Application.isPlaying) m.hideFlags = HideFlags.DontSave;
            m.SetTexture("_BaseColorMap", c.Albedo("mark_" + name, clamp));
            m.SetTexture("_NormalMap", c.Normal("mark_" + name + "_n", bump, clamp));
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_DrawOrder")) m.SetInt("_DrawOrder", order);
            if (m.HasProperty("_DecalMeshBiasType")) m.SetFloat("_DecalMeshBiasType", 1f);
            if (m.HasProperty("_DecalMeshViewBias")) m.SetFloat("_DecalMeshViewBias", 0.016f);
            m.renderQueue = 2000 + order;
            return m;
        }

        /// <summary>Ragged round cover: 1 in the middle, 0 before the sides of the picture.</summary>
        private static float Blob(float u, float v, float wild, int seed)
        {
            float d = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f;
            d += (Canvas.Fbm(u, v, 5, 4, seed) - 0.5f) * wild;
            return Mathf.Clamp01((0.92f - d) * 3.5f) * Mathf.Clamp01((0.5f - Mathf.Max(Mathf.Abs(u - 0.5f), Mathf.Abs(v - 0.5f))) * 25f);
        }

        private static Canvas PaintMoss()
        {
            var moss = new Canvas(512, 512).Fill((u, v) =>
            {
                float tuft = Canvas.Fbm(u, v, 48, 3, 201), n = Canvas.Fbm(u, v, 9, 4, 203);
                var col = Color.Lerp(C(30, 44, 12), C(92, 112, 34), Mathf.Clamp01((tuft * 0.6f + n * 0.4f - 0.32f) * 2.4f));
                col.a = Blob(u, v, 1.5f, 205) * Mathf.Clamp01((n + tuft * 0.5f - 0.55f) * 4f);
                return (col, 0.4f * tuft + 0.3f * n);
            });
            return moss;
        }

        private static Canvas PaintMud()
        {
            var mud = new Canvas(512, 512).Fill((u, v) =>
            {
                float n = Canvas.Fbm(u, v, 8, 5, 211), g = Canvas.Noise(u, v, 150, 150, 213);
                var col = Color.Lerp(C(34, 23, 14), C(70, 50, 30), n) * (0.9f + 0.2f * g);
                col.a = Blob(u, v, 1.3f, 215) * 0.95f;
                return (col, 0.6f * n + 0.05f * g);
            });
            return mud;
        }

        private static Canvas PaintLitter()
        {
            var litter = new Canvas(512, 512).Fill((u, v) => (new Color(0.2f, 0.14f, 0.08f, 0f), 0f));
            {
                var rng = new System.Random(221);
                Color[] dead = { C(128, 82, 34), C(150, 112, 48), C(98, 62, 30), C(106, 92, 36), C(78, 90, 30), C(160, 132, 70), C(84, 52, 28) };
                for (int i = 0; i < 420; i++)
                {
                    float a = (float)rng.NextDouble() * 6.2832f, r = Mathf.Pow((float)rng.NextDouble(), 0.75f) * 215f, len = 11f + 24f * (float)(rng.NextDouble() * rng.NextDouble());
                    litter.Stamp(Canvas.Shape.Leaf, 256f + Mathf.Cos(a) * r, 256f + Mathf.Sin(a) * r, len, len * (0.34f + 0.22f * (float)rng.NextDouble()),
                        (float)rng.NextDouble() * 6.2832f, dead[rng.Next(dead.Length)], 0.22f, i);
                }
            }
            return litter;
        }

        private static Canvas PaintGrit()
        {
            var grit = new Canvas(512, 512).Fill((u, v) => (new Color(0.3f, 0.25f, 0.18f, Blob(u, v, 1.2f, 231) * 0.55f), 0f));
            {
                var rng = new System.Random(233);
                Color[] stone = { C(92, 84, 68), C(72, 64, 52), C(106, 96, 76), C(88, 66, 46) };
                for (int i = 0; i < 700; i++)
                {
                    float a = (float)rng.NextDouble() * 6.2832f, r = Mathf.Sqrt((float)rng.NextDouble()) * 210f, size = 2.5f + 12f * (float)(rng.NextDouble() * rng.NextDouble());
                    grit.Stamp(Canvas.Shape.Stone, 256f + Mathf.Cos(a) * r, 256f + Mathf.Sin(a) * r, size, size * 0.75f, (float)rng.NextDouble() * 6f,
                        stone[rng.Next(stone.Length)], 0.5f, i);
                }
            }
            return grit;
        }

        private static Canvas PaintStrip()
        {
            var strip = new Canvas(512, 512).Fill((u, v) =>
            {
                float n = Canvas.Fbm(u, v, 9, 5, 261), g = Canvas.Noise(u, v, 256, 256, 263), big = Canvas.Fbm(u, v, 4, 4, 265);
                float side = Mathf.Abs(u - 0.5f) * 2f + (Canvas.Fbm(u, v, 14, 3, 267) - 0.5f) * 0.3f;
                var earth = Color.Lerp(C(62, 48, 34), C(108, 88, 64), n) * (0.85f + 0.3f * g);
                float broken = Mathf.Clamp01((Canvas.Fbm(u, v, 7, 4, 269) - 0.63f) * 14f);
                broken = Mathf.Max(broken, Mathf.Clamp01((side - 0.66f) * 9f));
                var tar = Color.Lerp(C(58, 56, 52), C(104, 100, 90), big) * (0.82f + 0.36f * g);
                float wu = Canvas.Fbm(u, v, 12, 4, 271), wv = Canvas.Fbm(u, v, 12, 4, 273);
                float crack = 1f - Mathf.Clamp01(Mathf.Abs(Canvas.Noise(u + (wu - 0.5f) * 0.12f, v + (wv - 0.5f) * 0.12f, 9, 9, 275) - 0.5f) * 26f);
                float fine = 1f - Mathf.Clamp01(Mathf.Abs(Canvas.Noise(u + (wv - 0.5f) * 0.07f, v + (wu - 0.5f) * 0.07f, 27, 27, 277) - 0.5f) * 30f);
                float grass = crack * Mathf.Clamp01((Canvas.Fbm(u, v, 30, 3, 279) - 0.42f) * 6f);
                // straight joints of the slabs, weeds standing in them; few cracks
                float ju = Mathf.Abs(Mathf.Repeat(u * 4f + (wu - 0.5f) * 0.09f + 0.5f, 1f) - 0.5f) / 4f;
                float jv = Mathf.Abs(Mathf.Repeat(v * 5f + (wv - 0.5f) * 0.09f, 1f) - 0.5f) / 5f;
                float joint = 1f - Mathf.Clamp01((Mathf.Min(ju, jv) - 0.003f) * 260f);
                crack = Mathf.Max(joint, crack * Mathf.Clamp01((big - 0.55f) * 6f));
                fine *= Mathf.Clamp01((n - 0.55f) * 5f);
                grass = Mathf.Max(grass, joint * Mathf.Clamp01((Canvas.Fbm(u, v, 24, 3, 283) - 0.5f) * 7f));
                tar *= 1f - 0.6f * Mathf.Max(crack, fine * 0.6f);
                tar = Color.Lerp(tar, Color.Lerp(C(52, 70, 20), C(110, 120, 40), g), grass);
                var col = Color.Lerp(tar, earth, broken);
                col = Color.Lerp(col, earth, Mathf.Clamp01((n + big - 1.15f) * 3f) * 0.6f);
                col.a = Mathf.Clamp01((1f - Mathf.Abs(u - 0.5f) * 2f) * 7f + (Canvas.Fbm(u, v, 20, 3, 281) - 0.6f));
                float h = Mathf.Lerp(0.6f - 0.4f * Mathf.Max(crack, fine * 0.6f) + 0.08f * g, 0.25f + 0.2f * n + 0.15f * g, broken);
                return (col, h);
            });
            return strip;
        }

        private static Canvas PaintTrack() => TrackCanvas(true);
        private static Canvas PaintPath() => TrackCanvas(false);

        public static void Prepaint()
        {
            Canvas.Start("m_moss", PaintMoss); Canvas.Start("m_mud", PaintMud); Canvas.Start("m_litter", PaintLitter); Canvas.Start("m_grit", PaintGrit);
            Canvas.Start("m_track", PaintTrack); Canvas.Start("m_path", PaintPath); Canvas.Start("m_strip", PaintStrip);
        }

        public static void Build(JungleContext c, Transform home)
        {
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.blastCrater == null) { Debug.LogWarning("[LR2] JUNGLE land: no decal material, ground marks left out"); return; }

            System.Func<Canvas> moss = () => Canvas.Take("m_moss", PaintMoss), mud = () => Canvas.Take("m_mud", PaintMud),
                litter = () => Canvas.Take("m_litter", PaintLitter), grit = () => Canvas.Take("m_grit", PaintGrit);

            // the patches
            var mMoss = Decal("moss", moss, 0.18f, 3f, 2, true);
            var mMud = Decal("mud", mud, 0.4f, 2.5f, 1, true);
            var mLitter = Decal("litter", litter, 0.3f, 4f, 3, true);
            var mGrit = Decal("grit", grit, 0.32f, 4f, 4, true);
            var sheets = new[] { new Sheet(), new Sheet(), new Sheet(), new Sheet() };
            var rnd = c.Rng("land marks");
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            Scatter(sheets[0], rnd, 130, 1.0f, 3.6f, (x, z) => JungleLandHeight.NearestTrail(x, z) > 0.4f);
            Scatter(sheets[1], rnd, 70, 1.2f, 3.8f, (x, z) => true);
            Scatter(sheets[2], rnd, 360, 0.7f, 2.6f, (x, z) => JungleLandHeight.NearestTrail(x, z) > -0.2f);
            Scatter(sheets[3], rnd, 110, 0.9f, 2.8f, (x, z) => true);
            // clay and moss along the water's edge, where the two ground materials meet
            for (float z = -45f; z <= 45f; z += 1.9f)
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = JunglePlan.RiverX(z) + side * (JunglePlan.RiverHalfWidth(z) + R(0.3f, 2.2f));
                    Patch(sheets[R(0f, 1f) < 0.5f ? 2 : R(0f, 1f) < 0.5f ? 0 : 3], x, z + R(-0.8f, 0.8f), R(1.3f, 2.8f), R(1f, 2.4f), R(0f, 6.28f));
                }
            foreach (var q in JungleLandHeight.Hollows) Patch(sheets[1], q.x, q.y, q.z * 3.1f, q.z * 2.8f, q.x);
            foreach (var q in JungleLandHeight.Craters) Patch(sheets[1], q.x, q.y, q.z * 2.6f, q.z * 2.6f, q.y);
            // a second, smaller smear round each puddle: the wet muddy rim
            foreach (var q in JungleLandHeight.Hollows) Patch(sheets[1], q.x + 0.2f, q.y - 0.15f, q.z * 2.1f, q.z * 1.8f, q.y * 2f);
            foreach (var q in JungleLandHeight.Craters) Patch(sheets[1], q.x, q.y, q.z * 1.8f, q.z * 1.7f, q.x * 2f);
            Put(c, home, "Moss", sheets[0], mMoss);
            Put(c, home, "Mud", sheets[1], mMud);
            Put(c, home, "Litter", sheets[2], mLitter);
            Put(c, home, "Grit", sheets[3], mGrit);

            Trails(c, home);
            Strip(c, home);
        }

        private static void Scatter(Sheet s, System.Random rng, int count, float min, float max, System.Func<float, float, bool> ok)
        {
            float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            for (int i = 0, tries = 0; i < count && tries < count * 5; tries++)
            {
                float x = R(-47f, 47f), z = R(-45f, 45f);
                if (x > 20f && x < 33f && z > -35f && z < 33f) continue;                                  // the strip
                if (Mathf.Abs(x - JunglePlan.RiverX(z)) < JunglePlan.RiverHalfWidth(z) + 0.5f) continue;
                if (!ok(x, z)) continue;
                i++;
                float size = R(min, max);
                Patch(s, x, z, size, size * R(0.6f, 1f), R(0f, 6.28f));
            }
        }

        /// <summary>A patch on the very triangles of the ground, its picture turned as asked.</summary>
        private static void Patch(Sheet s, float cx, float cz, float w, float d, float turn)
        {
            const float Cell = JungleLandGround.Step;
            float r = Mathf.Max(w, d) * 0.5f, cs = Mathf.Cos(turn), sn = Mathf.Sin(turn);
            int x0 = Mathf.FloorToInt((cx - r - JungleLandGround.X0) / Cell), x1 = Mathf.CeilToInt((cx + r - JungleLandGround.X0) / Cell);
            int z0 = Mathf.FloorToInt((cz - r - JungleLandGround.Z0) / Cell), z1 = Mathf.CeilToInt((cz + r - JungleLandGround.Z0) / Cell);
            int first = s.v.Count, stride = x1 - x0 + 1;
            for (int iz = z0; iz <= z1; iz++)
                for (int ix = x0; ix <= x1; ix++)
                {
                    float x = JungleLandGround.X0 + ix * Cell, z = JungleLandGround.Z0 + iz * Cell, dx = x - cx, dz = z - cz;
                    s.v.Add(new Vector3(x, JungleLandGround.Surface(x + 0.001f, z + 0.001f) + 0.002f, z));
                    s.n.Add(Vector3.up);
                    s.uv.Add(new Vector2((dx * cs + dz * sn) / w + 0.5f, (-dx * sn + dz * cs) / d + 0.5f));
                }
            for (int iz = 0; iz < z1 - z0; iz++)
                for (int ix = 0; ix < x1 - x0; ix++)
                {
                    int i0 = first + iz * stride + ix, i1 = i0 + 1, i2 = i0 + stride, i3 = i2 + 1;
                    if (Outside(s, i0, i1, i2, i3)) continue;
                    // nothing is plastered up a steep face
                    float a = s.v[i0].y, b = s.v[i1].y, e = s.v[i2].y, f = s.v[i3].y;
                    if (Mathf.Max(Mathf.Max(a, b), Mathf.Max(e, f)) - Mathf.Min(Mathf.Min(a, b), Mathf.Min(e, f)) > 0.42f) continue;
                    s.t.Add(i0); s.t.Add(i2); s.t.Add(i1);
                    s.t.Add(i1); s.t.Add(i2); s.t.Add(i3);
                }
        }

        private static bool Outside(Sheet s, int a, int b, int c, int d)
        {
            Vector2 p = s.uv[a], q = s.uv[b], r = s.uv[c], t = s.uv[d];
            return p.x < 0f && q.x < 0f && r.x < 0f && t.x < 0f || p.x > 1f && q.x > 1f && r.x > 1f && t.x > 1f
                || p.y < 0f && q.y < 0f && r.y < 0f && t.y < 0f || p.y > 1f && q.y > 1f && r.y > 1f && t.y > 1f;
        }

        private static void Put(JungleContext c, Transform home, string name, Sheet s, Material m)
        {
            if (s.t.Count > 0) JungleLandGround.Flat(c, home, "Marks_" + name, s.v, s.n, s.uv, s.t, m);
        }

        private static void Trails(JungleContext c, Transform home)
        {
            // across: u, along: v (4 m a tile)
            System.Func<Canvas> wheel = () => Canvas.Take("m_track", PaintTrack), foot = () => Canvas.Take("m_path", PaintPath);
            var mWheel = Decal("track", wheel, 0.34f, 5f, 5, false);
            var mFoot = Decal("path", foot, 0.26f, 5f, 5, false);
            var sw = new Sheet();
            var sf = new Sheet();
            foreach (var t in JungleLandHeight.Trails)
                Ribbon(t.wheels ? sw : sf, t.p, t.half + 0.45f, 4f);
            Put(c, home, "Tracks", sw, mWheel);
            Put(c, home, "Paths", sf, mFoot);
        }

        private static Canvas TrackCanvas(bool wheels)
        {
            float Rut(float u) => wheels ? Mathf.Clamp01(1.6f - Mathf.Abs(Mathf.Abs(u - 0.5f) - 0.205f) * 22f) : 0f;
            var c = new Canvas(512, 512).Fill((u, v) =>
            {
                float n = Canvas.Fbm(u, v, 7, 5, 241), g = Canvas.Noise(u, v, 190, 190, 243), big = Canvas.Fbm(u, v, 3, 3, 245);
                float side = Mathf.Abs(u - 0.5f) * 2f + (Canvas.Fbm(u, v, 9, 3, 247) - 0.5f) * 0.55f;
                float cover = Mathf.Clamp01((0.86f - side) * 3.2f) * Mathf.Clamp01((1f - Mathf.Abs(u - 0.5f) * 2f) * 8f);
                var col = Color.Lerp(C(62, 44, 27), C(108, 84, 54), n) * (0.86f + 0.28f * g);
                float h = 0.45f + 0.2f * n + 0.05f * g;
                float rut = Rut(u);
                if (rut > 0f)
                {
                    // chevrons of a lorry tyre pressed into the mud
                    float x = (Mathf.Abs(u - 0.5f) - 0.205f) * 14f;
                    float bar = Mathf.Sin((v * 30f + Mathf.Abs(x) * 0.8f) * 6.2832f);
                    float tread = Mathf.Clamp01(bar * 3f) * Mathf.Clamp01(2.2f - Mathf.Abs(x) * 2f) * Mathf.Clamp01((big - 0.3f) * 4f);
                    col = Color.Lerp(col, C(40, 27, 16), rut * 0.75f);
                    col *= 1f - 0.3f * tread;
                    h -= rut * 0.25f + tread * 0.13f;
                }
                else if (wheels)
                {
                    // the grass left between the wheels: no ruled edge beside the ruts
                    float middle = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((0.125f - Mathf.Abs(u - 0.5f) + (Canvas.Fbm(u, v, 14, 3, 249) - 0.5f) * 0.12f) * 16f));
                    col = Color.Lerp(col, C(52, 60, 26), Mathf.Clamp01((big + n - 1f) * 3f) * middle);
                }
                col.a = cover * (0.72f + 0.28f * Mathf.Clamp01(big * 1.6f));
                return (col, h);
            });
            var rng = new System.Random(wheels ? 251 : 253);
            int walkers = wheels ? 3 : 5;
            for (int w = 0; w < walkers; w++)
            {
                float line = 256f + (float)(rng.NextDouble() - 0.5) * (wheels ? 120f : 210f), turn = 1.5708f + (float)(rng.NextDouble() - 0.5) * 0.3f;
                if (rng.NextDouble() < 0.5) turn += 3.14159f;
                for (int k = 0; k < 6; k++)
                    c.Stamp(Canvas.Shape.Print, line + (k % 2 == 0 ? -13f : 13f) + (float)(rng.NextDouble() - 0.5) * 14f, k * 85f + (float)rng.NextDouble() * 20f + w * 31f,
                        20f, wheels ? 9f : 15f, turn, Color.black, 0.17f, w * 10 + k);
            }
            return c;
        }

        /// <summary>A ribbon along a smoothed line, laid on the ground.</summary>
        private static void Ribbon(Sheet s, Vector2[] p, float half, float tile)
        {
            const int Across = 14;
            float along = 0f;
            Vector2 last = p[0];
            bool any = false;
            for (int i = 0; i + 1 < p.Length; i++)
            {
                Vector2 a = p[Mathf.Max(0, i - 1)], b = p[i], d = p[i + 1], e = p[Mathf.Min(p.Length - 1, i + 2)];
                int steps = Mathf.Max(2, Mathf.CeilToInt((d - b).magnitude / 0.35f));
                for (int k = i == 0 ? 0 : 1; k <= steps; k++)
                {
                    float t = k / (float)steps, t2 = t * t, t3 = t2 * t;
                    Vector2 at = 0.5f * (2f * b + (d - a) * t + (2f * a - 5f * b + 4f * d - e) * t2 + (3f * b - a - 3f * d + e) * t3);
                    Vector2 dir = (0.5f * ((d - a) + (2f * a - 5f * b + 4f * d - e) * 2f * t + (3f * b - a - 3f * d + e) * 3f * t2)).normalized;
                    var side = new Vector2(dir.y, -dir.x);
                    along += (at - last).magnitude;
                    last = at;
                    int first = s.v.Count;
                    for (int j = 0; j <= Across; j++)
                    {
                        float u = j / (float)Across;
                        Vector2 q = at + side * ((u - 0.5f) * 2f * half);
                        float y = Mathf.Max(JungleLandGround.Surface(q.x, q.y), JunglePlan.WaterY - 0.7f);
                        s.v.Add(new Vector3(q.x, y + 0.006f, q.y));
                        s.n.Add(Vector3.up);
                        s.uv.Add(new Vector2(u, along / tile));
                    }
                    if (any)
                        for (int j = 0; j < Across; j++)
                        {
                            int i2 = first + j, i3 = i2 + 1, i0 = i2 - Across - 1, i1 = i0 + 1;
                            s.t.Add(i0); s.t.Add(i2); s.t.Add(i1);
                            s.t.Add(i1); s.t.Add(i2); s.t.Add(i3);
                        }
                    any = true;
                }
            }
        }

        /// <summary>The airstrip: old asphalt, broken and cracked, grass in the cracks, red laterite showing and at the sides.</summary>
        private static void Strip(JungleContext c, Transform home)
        {
            System.Func<Canvas> strip = () => Canvas.Take("m_strip", PaintStrip);
            var m = Decal("strip", strip, 0.16f, 4f, 0, false);
            var s = new Sheet();
            Ribbon(s, new[] { new Vector2(26.5f, -37f), new Vector2(26.5f, -14f), new Vector2(26.5f, 10f), new Vector2(26.5f, 35f) }, 8f, 16f);
            Put(c, home, "Strip", s, m);
            // two skid gouges up to the wreck
            var skid = new Sheet();
            foreach (float o in new[] { -1.9f, 1.7f })
                Ribbon(skid, new[] { new Vector2(30.5f + o, -26f), new Vector2(28.8f + o, -17f), new Vector2(26.4f + o, -9f), new Vector2(24.6f + o * 0.8f, -3f) }, 0.38f, 2f);
            Put(c, home, "Skids", skid, Decal("mud", () => Canvas.Take("m_mud", PaintMud), 0.4f, 2.5f, 1, true));
        }
    }
}
