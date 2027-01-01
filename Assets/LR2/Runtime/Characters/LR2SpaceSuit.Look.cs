using System.Collections.Generic;
using System.Threading.Tasks;
using LR2.Core;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// B430: what the suit is made of. The fabric is painted at run time over the soldier's own body mesh: every texel knows where on
    /// the body it lies, so seams run round the limbs, the joints are ribbed, gloves and boots are rubber and the dust of the ground
    /// climbs from the feet. The materials are copies of the uniform's (a Lit variant that is in the build), only their pictures differ.
    /// </summary>
    public sealed partial class LR2SpaceSuit
    {
        private const int Size = 1024;

        private sealed class Palette
        {
            public string name;
            public Color fabric, panel, hard, visor;
        }

        // two factions by the suit's own colour, earthy and plain: pale sand against graphite brown (no team-colour marks)
        private static readonly Palette[] s_palettes =
        {
            new Palette { name = "Allied", fabric = new Color(0.74f, 0.72f, 0.66f), panel = new Color(0.55f, 0.53f, 0.49f), hard = new Color(0.78f, 0.77f, 0.73f), visor = new Color(0.83f, 0.60f, 0.26f) },
            new Palette { name = "Enemy", fabric = new Color(0.30f, 0.25f, 0.21f), panel = new Color(0.19f, 0.17f, 0.16f), hard = new Color(0.27f, 0.23f, 0.20f), visor = new Color(0.20f, 0.22f, 0.25f) },
            new Palette { name = "Third", fabric = new Color(0.47f, 0.51f, 0.40f), panel = new Color(0.33f, 0.36f, 0.29f), hard = new Color(0.52f, 0.56f, 0.45f), visor = new Color(0.55f, 0.52f, 0.34f) },
            new Palette { name = "Fourth", fabric = new Color(0.68f, 0.50f, 0.27f), panel = new Color(0.45f, 0.33f, 0.20f), hard = new Color(0.72f, 0.54f, 0.30f), visor = new Color(0.45f, 0.30f, 0.18f) },
        };

        private sealed class Mats { public Material cloth, hard, dark, metal, rubber, visor, cracked, lamp; }

        // the body in texture space: where each texel lies, which limb it belongs to
        private sealed class Bake
        {
            public Vector3[] pos;
            public sbyte[] seg;
            public float[] along, round;     // metres along the limb, angle round it
            // the pose it was taken in: the painter works in this frame, whoever asks for the picture
            public List<Seg> segs;
            public float ground;
            public Vector3 up, right, front, pelvis;
        }

        private enum Limb { Torso, UpperArm, ForeArm, Hand, Thigh, Shin, Foot, Neck }
        private struct Seg { public Vector3 a, axis, side, other; public float len, girth; public Limb limb; }

        private static readonly Dictionary<int, Mats> s_mats = new Dictionary<int, Mats>();
        private static Texture2D s_white;

        private static Color GroundDust => LR2World.SkyKind == LR2SkyKind.MarsDust ? new Color(0.55f, 0.31f, 0.18f) : new Color(0.43f, 0.42f, 0.40f);

        private static Texture2D Solid(Color c, bool linear, string name)
        {
            var t = Made(new Texture2D(4, 4, TextureFormat.RGBA32, false, linear) { name = name, hideFlags = HideFlags.DontSave });
            var px = new Color[16];
            for (int i = 0; i < px.Length; i++) px[i] = c;
            t.SetPixels(px);
            t.Apply(false, true);
            return t;
        }

        /// <summary>A copy of the uniform material with one colour, shine and metal of its own.</summary>
        private static Material Plain(Material src, string name, Color colour, float metal, float smooth)
        {
            var m = Made(new Material(src) { name = name, hideFlags = HideFlags.DontSave });
            s_white ??= Solid(Color.white, false, "SuitWhite");
            var mask = Solid(new Color(metal, 1f, 0f, smooth), true, name + "_mask");
            foreach (var p in new[] { "_BaseColorMap", "_MainTex" }) if (m.HasProperty(p)) { m.SetTexture(p, s_white); m.SetTextureScale(p, Vector2.one); }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colour);
            if (m.HasProperty("_Color")) m.SetColor("_Color", colour);
            if (m.HasProperty("_MaskMap")) m.SetTexture("_MaskMap", mask);
            foreach (var r in new[] { "_SmoothnessRemap", "_MetallicRemap", "_AORemap" })
                if (m.HasProperty(r + "Min")) { m.SetFloat(r + "Min", 0f); m.SetFloat(r + "Max", 1f); }
            if (m.HasProperty("_NormalScale")) m.SetFloat("_NormalScale", 0f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.black);
            if (m.HasProperty("_DoubleSidedEnable")) m.SetFloat("_DoubleSidedEnable", 0f);
            return m;
        }

        // the dust is the world's, so pictures and materials are kept by side and world
        private static int Key(int side) => side + 8 * (int)LR2World.SkyKind;

        private static Mats MaterialsFor(int side, Material src)
        {
            if (s_mats.TryGetValue(Key(side), out var have) && have.hard != null) return have;
            var p = s_palettes[side];
            Color dust = GroundDust;
            var m = new Mats
            {
                // cloth is replaced by the painted picture; hard parts carry a trace of the ground's dust in their colour
                cloth = Plain(src, "M_Uniform_Suit_" + p.name, p.fabric, 0f, 0.22f),
                hard = Plain(src, "M_SuitHard_" + p.name, Color.Lerp(p.hard, dust, 0.10f), 0.05f, 0.52f),
                dark = Plain(src, "M_SuitDark_" + p.name, Color.Lerp(p.panel, dust, 0.12f), 0f, 0.30f),
                metal = Plain(src, "M_SuitMetal_" + p.name, new Color(0.56f, 0.55f, 0.52f), 0.85f, 0.55f),
                rubber = Plain(src, "M_SuitRubber_" + p.name, Color.Lerp(new Color(0.13f, 0.13f, 0.13f), dust, 0.14f), 0f, 0.28f),
                visor = Plain(src, "M_SuitVisor_" + p.name, p.visor, 1f, 0.93f),
                cracked = Plain(src, "M_SuitVisorCracked_" + p.name, p.visor, 0.9f, 0.85f),
                lamp = Plain(src, "M_SuitLamp_" + p.name, new Color(0.85f, 0.86f, 0.82f), 0.2f, 0.9f),
            };
            m.cracked.SetTexture("_BaseColorMap", Cracks(p.visor));
            m.cracked.SetColor("_BaseColor", Color.white);
            return s_mats[Key(side)] = m;
        }

        private static Texture2D Cracks(Color visor)
        {
            const int n = 256;
            var px = new Color32[n * n];
            Color32 baseColour = visor;
            for (int i = 0; i < px.Length; i++) px[i] = baseColour;
            var rng = new System.Random(4111);
            Vector2 hit = new Vector2(0.62f, 0.56f) * n;
            var white = new Color32(235, 238, 240, 255);
            void Line(Vector2 a, Vector2 b)
            {
                int steps = (int)(a - b).magnitude + 1;
                for (int s = 0; s <= steps; s++)
                {
                    Vector2 q = Vector2.Lerp(a, b, s / (float)steps);
                    int x = (int)q.x, y = (int)q.y;
                    if (x >= 0 && y >= 0 && x < n && y < n) px[y * n + x] = white;
                }
            }
            var ends = new List<Vector2[]>();
            for (int k = 0; k < 13; k++)
            {
                float a = (k + (float)rng.NextDouble() * 0.6f) * 2f * Mathf.PI / 13f;
                Vector2 at = hit;
                var way = new Vector2[5];
                for (int s = 0; s < 5; s++)
                {
                    a += ((float)rng.NextDouble() - 0.5f) * 0.6f;
                    Vector2 to = at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (10f + (float)rng.NextDouble() * 26f);
                    Line(at, to);
                    way[s] = at = to;
                }
                ends.Add(way);
            }
            for (int ring = 0; ring < 2; ring++)
                for (int k = 0; k < ends.Count; k++)
                    if (rng.Next(3) > 0) Line(ends[k][ring], ends[(k + 1) % ends.Count][ring]);
            for (int y = -5; y <= 5; y++)
                for (int x = -5; x <= 5; x++)
                    if (x * x + y * y < 26) px[((int)hit.y + y) * n + (int)hit.x + x] = new Color32(30, 30, 32, 255);
            var t = Made(new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "SuitCracks", hideFlags = HideFlags.DontSave });
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        // ------------------------------------------------------------------ the painted fabric

        // runs on a worker thread: only plain arrays and structs
        private static Bake BakeBody(Vector3[] verts, Vector2[] uv, int[] tris, Bake b)
        {
            var segs = b.segs;
            b.pos = new Vector3[Size * Size]; b.seg = new sbyte[Size * Size]; b.along = new float[Size * Size]; b.round = new float[Size * Size];
            for (int i = 0; i < b.seg.Length; i++) b.seg[i] = -1;
            var near = new List<int>(segs.Count);
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                Vector2 a = uv[i0] * Size, c = uv[i1] * Size, d = uv[i2] * Size;
                float area = (c.x - a.x) * (d.y - a.y) - (d.x - a.x) * (c.y - a.y);
                if (Mathf.Abs(area) < 1e-5f) continue;
                int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(c.x, d.x))) - 1, x1 = Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(c.x, d.x))) + 1;
                int y0 = Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(c.y, d.y))) - 1, y1 = Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(c.y, d.y))) + 1;
                // a little over each edge, so that no unpainted line shows between the pieces of the unwrap
                float slack = 2.5f / Mathf.Sqrt(Mathf.Abs(area));
                // only the limbs that can be nearest to some point of this triangle are asked
                Vector3 centroid = (verts[i0] + verts[i1] + verts[i2]) / 3f;
                float reach = Mathf.Max((verts[i0] - centroid).magnitude, Mathf.Max((verts[i1] - centroid).magnitude, (verts[i2] - centroid).magnitude));
                float least = float.MaxValue;
                for (int i = 0; i < segs.Count; i++) least = Mathf.Min(least, Distance(segs[i], centroid));
                near.Clear();
                for (int i = 0; i < segs.Count; i++) if (Distance(segs[i], centroid) <= least + reach * 40f) near.Add(i);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f;
                        float w1 = ((px - a.x) * (d.y - a.y) - (d.x - a.x) * (py - a.y)) / area;
                        float w2 = ((c.x - a.x) * (py - a.y) - (px - a.x) * (c.y - a.y)) / area;
                        float w0 = 1f - w1 - w2;
                        bool inside = w0 >= 0f && w1 >= 0f && w2 >= 0f;
                        if (!inside && (w0 < -slack || w1 < -slack || w2 < -slack)) continue;
                        int k = (y & (Size - 1)) * Size + (x & (Size - 1));
                        if (!inside && b.seg[k] >= 0) continue;
                        Vector3 p = verts[i0] * w0 + verts[i1] * w1 + verts[i2] * w2;
                        Locate(segs, near, p, out int s, out float along, out float round);
                        b.pos[k] = p; b.seg[k] = (sbyte)s; b.along[k] = along; b.round[k] = round;
                    }
            }
            return b;
        }

        // ------------------------------------------------------------------ painting off the main thread
        // The first man in a suit cost 0.6 to 1.2 s (about 0.4 s a side). Baking and painting run on worker threads from the moment
        // the first soldier is dressed (at map load); until a side's picture is there its men wear plain suit cloth.
        private sealed class Skin { public Task<(Color32[] colour, Color32[] mask)> job; public Texture2D[] pictures; }
        private static readonly Dictionary<Mesh, Task<Bake>> s_bakes = new Dictionary<Mesh, Task<Bake>>();
        private static readonly Dictionary<(Mesh, int), Skin> s_skins = new Dictionary<(Mesh, int), Skin>();

        private static Skin SkinOf(Mesh source, int side)
        {
            if (s_skins.TryGetValue((source, Key(side)), out var have)) return have;
            if (!s_bakes.TryGetValue(source, out var bake)) return null;
            var pal = s_palettes[side];
            Color dust = GroundDust;     // the world is asked here, not on the worker
            return s_skins[(source, Key(side))] = new Skin { job = bake.ContinueWith(t => Paint(t.Result, pal, dust), TaskScheduler.Default) };
        }

        /// <summary>The pictures of a side if they are ready (the textures are made here, on the main thread).</summary>
        private static Texture2D[] Pictures(Mesh source, int side)
        {
            var skin = SkinOf(source, side);
            if (skin == null) return null;
            if (skin.pictures != null && skin.pictures[0] != null) return skin.pictures;
            if (skin.job == null || !skin.job.IsCompleted) return null;
            if (skin.job.IsFaulted) { Debug.LogException(skin.job.Exception); skin.job = null; return null; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var (colour, mask) = skin.job.Result;
            string name = s_palettes[side].name;
            var ct = Made(new Texture2D(Size, Size, TextureFormat.RGBA32, true) { name = "SuitColour_" + name, anisoLevel = 8, hideFlags = HideFlags.DontSave });
            ct.SetPixels32(colour); ct.Apply(true, true);
            var mt = Made(new Texture2D(Size, Size, TextureFormat.RGBA32, true, true) { name = "SuitMask_" + name, hideFlags = HideFlags.DontSave });
            mt.SetPixels32(mask); mt.Apply(true, true);
            skin.job = null;
            Debug.Log($"[LR2] SUIT: fabric {name} ready, {clock.ElapsedMilliseconds} ms on the main thread");
            return skin.pictures = new[] { ct, mt };
        }

        // distance to a limb's axis in units of its thickness
        private static float Distance(in Seg s, Vector3 p)
        {
            Vector3 rel = p - s.a;
            float h = Mathf.Clamp(Vector3.Dot(rel, s.axis), 0f, s.len);
            return (rel - s.axis * h).magnitude / s.girth;
        }

        private static void Locate(List<Seg> segs, List<int> near, Vector3 p, out int best, out float along, out float round)
        {
            float bestD = float.MaxValue; best = 0; along = 0f; round = 0f;
            Vector3 bestRel = Vector3.zero;
            foreach (int i in near)
            {
                var s = segs[i];
                Vector3 rel = p - s.a;
                float h = Mathf.Clamp(Vector3.Dot(rel, s.axis), 0f, s.len);
                float d = (rel - s.axis * h).magnitude / s.girth;
                if (d >= bestD) continue;
                bestD = d; best = i; along = Vector3.Dot(rel, s.axis); bestRel = rel;
            }
            var w = segs[best];
            round = Mathf.Atan2(Vector3.Dot(bestRel, w.other), Vector3.Dot(bestRel, w.side));
        }

        private static float Hash(int x, int y, int z)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + z * 1274126177;
                h = (h ^ (h >> 13)) * 1103515245;
                return ((h ^ (h >> 16)) & 0x7fffffff) / (float)int.MaxValue;
            }
        }

        private static float Noise(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float u = p.x - x, v = p.y - y, w = p.z - z;
            u = u * u * (3f - 2f * u); v = v * v * (3f - 2f * v); w = w * w * (3f - 2f * w);
            float a = Mathf.Lerp(Mathf.Lerp(Hash(x, y, z), Hash(x + 1, y, z), u), Mathf.Lerp(Hash(x, y + 1, z), Hash(x + 1, y + 1, z), u), v);
            float c = Mathf.Lerp(Mathf.Lerp(Hash(x, y, z + 1), Hash(x + 1, y, z + 1), u), Mathf.Lerp(Hash(x, y + 1, z + 1), Hash(x + 1, y + 1, z + 1), u), v);
            return Mathf.Lerp(a, c, w);
        }

        // 1 on a line of half width w round every "step" metres
        private static float Line(float v, float step, float w)
        {
            float d = Mathf.Abs(v - Mathf.Round(v / step) * step);
            return 1f - Mathf.SmoothStep(0f, 1f, (d - w * 0.5f) / w);
        }

        /// <summary>Colour and shine pictures of one faction's suit over this body.</summary>
        private static (Color32[], Color32[]) Paint(Bake b, Palette pal, Color dust)
        {
            var segs = b.segs;
            float ground = b.ground;
            Vector3 up = b.up, right = b.right, front = b.front, pelvis = b.pelvis;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Color glove = new Color(0.14f, 0.135f, 0.13f), boot = new Color(0.17f, 0.16f, 0.15f);
            var colour = new Color32[Size * Size];
            var mask = new Color32[Size * Size];
            Parallel.For(0, Size, row =>
            {
            for (int k = row * Size, end = k + Size; k < end; k++)
            {
                int si = b.seg[k];
                if (si < 0) { colour[k] = pal.fabric; mask[k] = new Color32(0, 255, 255, 56); continue; }
                var s = segs[si];
                Vector3 p = b.pos[k];
                float along = b.along[k], round = b.round[k], girth = s.girth;
                Color c = pal.fabric;
                float smooth = 0.22f, groove = 0f, seam = 0f;
                float arc = round * girth;     // metres round the limb
                Vector3 rel = p - pelvis;
                float h = Vector3.Dot(rel, up), x = Vector3.Dot(rel, right), z = Vector3.Dot(rel, front);
                switch (s.limb)
                {
                    case Limb.Torso:
                        seam = Mathf.Max(Line(h - 0.06f, 0.135f, 0.004f), Line(Mathf.Abs(x) - 0.085f, 10f, 0.004f));
                        // the reinforced yoke over the shoulders, the sides and the seat
                        if (h > 0.40f || Mathf.Abs(x) > 0.135f && h > 0.05f || h < -0.02f) c = pal.panel;
                        if (Mathf.Abs(h - 0.04f) < 0.035f) { c = pal.panel * 0.75f; smooth = 0.35f; }   // waist joint
                        groove = Line(h, 0.022f, 0.004f) * (Mathf.Abs(h - 0.11f) < 0.05f ? 1f : 0f);
                        break;
                    case Limb.UpperArm:
                    case Limb.ForeArm:
                    case Limb.Thigh:
                    case Limb.Shin:
                    {
                        float len = s.len;
                        float joint = s.limb == Limb.UpperArm || s.limb == Limb.Thigh ? len - along : along;    // metres from elbow or knee
                        seam = Mathf.Max(Line(along - 0.03f, 0.125f, 0.0035f), Line(arc, girth * Mathf.PI, 0.0035f));
                        if (joint < 0.085f) { groove = Line(joint, 0.024f, 0.006f); c = Color.Lerp(pal.fabric, pal.panel, 0.55f); seam = 0f; }
                        bool knee = (s.limb == Limb.Shin || s.limb == Limb.Thigh) && joint < 0.11f && z > 0.03f;
                        if (knee) { c = pal.panel; smooth = 0.3f; }
                        if (s.limb == Limb.ForeArm && len - along < 0.075f) { c = pal.panel * 0.8f; smooth = 0.34f; }   // wrist cuff
                        if (s.limb == Limb.UpperArm || s.limb == Limb.ForeArm)
                        {
                            // the near view: a second row of stitches beside the long seam, folds crowding toward the elbow, scuffs
                            float second = Line(arc - 0.009f, girth * Mathf.PI, 0.0022f) + Line(along - 0.042f, 0.125f, 0.002f);
                            seam = Mathf.Max(seam, Mathf.Clamp01(second) * 0.8f);
                            float fold = Noise(new Vector3(along * 95f, arc * 22f, 7f));
                            groove = Mathf.Max(groove, Mathf.InverseLerp(0.62f, 0.86f, fold) * Mathf.InverseLerp(0.19f, 0.05f, joint) * 0.8f);
                            float scuff = Noise(new Vector3(along * 30f, arc * 150f, 3f)) * Mathf.InverseLerp(0.45f, 0.75f, Noise(p * 17f));
                            if (scuff > 0.42f) { float u = Mathf.InverseLerp(0.42f, 0.7f, scuff); c = Color.Lerp(c, c * 0.55f + new Color(0.06f, 0.05f, 0.04f), u); smooth += 0.14f * u; }
                        }
                        break;
                    }
                    case Limb.Hand:
                        c = glove; smooth = 0.34f;
                        groove = Line(along, 0.024f, 0.003f) * (along > 0.085f ? 1f : 0f);
                        seam = Line(arc, girth * Mathf.PI * 0.5f, 0.002f);
                        if (along > 0.035f && along < 0.09f && z > -10f && Mathf.Abs(Mathf.Sin(round)) > 0.8f) c = pal.panel * 0.7f;   // knuckle and palm pads
                        break;
                    case Limb.Foot:
                        c = boot; smooth = 0.3f;
                        groove = Line(along, 0.035f, 0.004f);
                        break;
                    case Limb.Neck:
                        c = pal.panel * 0.7f;
                        groove = Line(h, 0.018f, 0.004f);
                        break;
                }
                // cloth: uneven dye, small creases, stitch dots along the seams
                float blot = Noise(p * 9f), fine = Noise(p * 55f);
                float shade = 0.90f + 0.14f * blot + 0.07f * fine;
                shade *= 1f - 0.30f * groove;
                if (seam > 0.01f) shade *= 1f - seam * (0.34f - 0.16f * Mathf.Round(Noise(p * 190f)));
                c *= shade;
                // dust: heaviest on the boots and shins, on knees and elbows, a film on everything that looks up
                float height = Vector3.Dot(p, up) - ground;
                float d = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.80f, 0.02f, height));
                if (s.limb == Limb.Hand) d = 0.12f;
                float patch = Noise(p * 14f) * 0.7f + Noise(p * 41f) * 0.3f;
                float load = Mathf.Clamp01(d * (0.35f + 1.25f * patch) + 0.10f * Mathf.InverseLerp(0.45f, 0.8f, blot));
                if ((s.limb == Limb.Thigh && s.len - along < 0.12f || s.limb == Limb.Shin && along < 0.10f) && z > 0.04f) load = Mathf.Max(load, 0.55f * patch + 0.25f);
                if (s.limb == Limb.ForeArm && along < 0.09f) load = Mathf.Max(load, 0.45f * patch);
                if (s.limb == Limb.ForeArm || s.limb == Limb.UpperArm)
                    load = Mathf.Max(load, Mathf.InverseLerp(0.52f, 0.80f, Noise(p * 23f) * 0.65f + Noise(p * 90f) * 0.35f) * 0.55f);
                c = Color.Lerp(c, dust * (0.85f + 0.3f * fine), load * 0.88f);
                smooth = Mathf.Lerp(smooth, 0.08f, load);
                c.a = 1f;
                colour[k] = c;
                mask[k] = new Color32(0, (byte)(255f - 90f * Mathf.Max(groove, seam * 0.6f)), 255, (byte)(smooth * 255f));
            }
            });
            Debug.Log($"[LR2] SUIT: fabric {pal.name} painted in {clock.ElapsedMilliseconds} ms off the main thread");
            return (colour, mask);
        }

        private static void ResetLook()
        {
            s_bakes.Clear(); s_skins.Clear(); s_mats.Clear(); s_cloth.Clear(); s_white = null; s_screen = s_card = null;
        }
    }
}
