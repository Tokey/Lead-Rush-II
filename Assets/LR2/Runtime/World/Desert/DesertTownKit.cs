using System;
using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
using Object = UnityEngine.Object;

namespace LR2.World.Desert
{
    public enum TM
    {
        Plaster, PlasterPale, PlasterRose, PlasterIn, Dirty, Soot, Brick, BrickDark, Mortar, Earth,
        Wood, WoodBlue, WoodGreen, Rust, Iron, Tin, Pottery, Straw, Sack, Black,
        ClothOchre, ClothRed, ClothIndigo, ClothCream, FruitOrange, FruitRed, FruitGreen, Wet, Lamp, Count
    }

    /// <summary>Materials of the mud-brick town: copies of the photograph materials the build has in Resources.</summary>
    public static class TownMats
    {
        private static readonly Material[] s_mats = new Material[(int)TM.Count];

        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        public static Material Get(TM t)
        {
            var had = s_mats[(int)t];
            if (had != null) return had;
            switch (t)
            {
                case TM.Plaster: return s_mats[(int)t] = Site("Coat", C(222, 198, 162), 2.6f, 0.16f);
                case TM.PlasterPale: return s_mats[(int)t] = Site("Coat", C(238, 224, 196), 3.1f, 0.18f);
                case TM.PlasterRose: return s_mats[(int)t] = Site("Coat", C(204, 170, 140), 2.3f, 0.16f);
                case TM.PlasterIn: return s_mats[(int)t] = Site("Coat", C(196, 180, 150), 2.9f, 0.14f);
                case TM.Dirty: return s_mats[(int)t] = Site("Coat", C(178, 158, 130), 1.7f, 0.12f);
                case TM.Soot: return s_mats[(int)t] = Site("Coat", C(62, 52, 44), 1.9f, 0.10f);
                case TM.Brick: return s_mats[(int)t] = Site("Brick", C(150, 132, 112), 0.9f, 0.1f);
                case TM.BrickDark: return s_mats[(int)t] = Site("Brick", C(122, 104, 84), 0.8f, 0.12f);
                case TM.Mortar: return s_mats[(int)t] = Site("Mortar", C(116, 90, 64), 1.1f, 0.10f);
                case TM.Earth: return s_mats[(int)t] = Site("Coat", C(152, 126, 100), 1.3f, 0.05f);
                case TM.Wood: return s_mats[(int)t] = Lit("M_LR2_RS_PalletWood", C(132, 100, 70), 0.9f, 0.3f, 0f);
                case TM.WoodBlue: return s_mats[(int)t] = Lit("M_LR2_RS_PalletWood", C(80, 126, 136), 0.9f, 0.35f, 0f);
                case TM.WoodGreen: return s_mats[(int)t] = Lit("M_LR2_RS_PalletWood", C(104, 122, 82), 0.9f, 0.35f, 0f);
                case TM.Rust: return s_mats[(int)t] = Site("Steel", C(142, 90, 58), 0.8f, 0.35f);
                case TM.Iron: return s_mats[(int)t] = Plain(C(48, 42, 36), 0.45f, 0.7f);
                case TM.Tin: return s_mats[(int)t] = Lit("M_LR2_WT_Sheet", C(172, 152, 128), 2.4f, 0.45f, 0.5f);
                case TM.Pottery: return s_mats[(int)t] = Site("Coat", C(160, 112, 82), 0.6f, 0.1f);
                case TM.Straw: return s_mats[(int)t] = Site("Dirt", C(210, 164, 96), 0.35f, 0.15f);
                case TM.Sack: return s_mats[(int)t] = Site("Coat", C(186, 158, 112), 0.45f, 0.08f);
                case TM.Black: return s_mats[(int)t] = Plain(C(22, 18, 15), 0.1f, 0f);
                case TM.ClothOchre: return s_mats[(int)t] = Cloth(C(196, 136, 62));
                case TM.ClothRed: return s_mats[(int)t] = Cloth(C(150, 62, 44));
                case TM.ClothIndigo: return s_mats[(int)t] = Cloth(C(70, 90, 118));
                case TM.ClothCream: return s_mats[(int)t] = Cloth(C(214, 192, 150));
                case TM.FruitOrange: return s_mats[(int)t] = Plain(C(214, 120, 30), 0.45f, 0f);
                case TM.FruitRed: return s_mats[(int)t] = Plain(C(150, 36, 26), 0.55f, 0f);
                case TM.FruitGreen: return s_mats[(int)t] = Plain(C(112, 128, 40), 0.4f, 0f);
                case TM.Wet: return s_mats[(int)t] = Plain(C(58, 44, 30), 0.86f, 0f);
                default:
                    var l = Plain(C(255, 196, 120), 0.3f, 0f);
                    l.SetColor("_EmissiveColor", new Color(1f, 0.66f, 0.3f) * 3200f);
                    return s_mats[(int)t] = l;
            }
        }

        public static void Forget()
        {
            for (int i = 0; i < s_mats.Length; i++) { if (s_mats[i] != null && Application.isPlaying) Object.Destroy(s_mats[i]); s_mats[i] = null; }
        }

        private static Material Detail(string name)
        {
            var set = LR2.World.Detail.LR2DetailSet.Load();
            if (set != null) foreach (var m in set.materials) if (m != null && m.name == name) return m;
            return null;
        }

        private static Material Plain(Color c, float smooth, float metal)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = "M_Town_plain", renderQueue = 2225, enableInstancing = true };
            m.SetColor("_BaseColor", c);
            Set(m, "_Smoothness", smooth); Set(m, "_Metallic", metal);
            Set(m, "_UseEmissiveIntensity", 0f);
            return m;
        }

        /// <summary>World-mapped photograph (triplanar) of the blast site set.</summary>
        private static Material Site(string which, Color tint, float metres, float smooth)
        {
            var from = Resources.Load<Material>("LR2/Site/M_LR2_Site_" + which);
            if (from == null) return Plain(tint, smooth, 0f);
            var m = new Material(from) { name = "M_Town_" + which, enableInstancing = true };
            m.SetColor("_BaseColor", tint);
            Set(m, "_TexWorldScale", 1f / metres);
            // the detail layer is three more triplanar samples on most of the screen
            m.DisableKeyword("_DETAIL_MAP");
            Set(m, "_SmoothnessRemapMin", 0f); Set(m, "_SmoothnessRemapMax", smooth);
            return m;
        }

        private static Material Lit(string name, Color tint, float metres, float smooth, float metal)
        {
            var from = Detail(name);
            if (from == null) return Plain(tint, smooth, metal);
            var m = new Material(from) { name = "M_Town_" + name, enableInstancing = true };
            m.SetColor("_BaseColor", tint);
            Set(m, "_SmoothnessRemapMax", smooth);
            Set(m, "_Metallic", metal);
            Set(m, "_TexWorldScale", 1f / metres);
            if (m.HasProperty("_BaseColorMap") && m.GetFloat("_UVBase") < 1f) m.SetTextureScale("_BaseColorMap", Vector2.one / metres);
            return m;
        }

        private static Material Cloth(Color tint)
        {
            var fx = FX.LR2FxLibrary.Instance;
            var from = fx != null ? fx.clothSheet : null;
            Material m = from != null ? new Material(from) : Plain(tint, 0.08f, 0f);
            m.name = "M_Town_cloth"; m.enableInstancing = true;
            m.SetColor("_BaseColor", tint);
            m.EnableKeyword("_DOUBLESIDED_ON");
            Set(m, "_DoubleSidedEnable", 1f); Set(m, "_CullMode", 0f); Set(m, "_CullModeForward", 0f);
            return m;
        }

        private static void Set(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }
    }

    /// <summary>Gathers the triangles of the town by material. Points are in world space; UVs are metres on the flattest plane.</summary>
    public sealed partial class TownKit
    {
        private sealed class Batch
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();
        }

        private readonly SortedDictionary<int, Batch> _b = new SortedDictionary<int, Batch>();
        public readonly DesertContext C;
        public readonly Transform Home;
        /// <summary>What is added now is small: culled far away and out of ray tracing.</summary>
        public bool Small;
        public long BigTris, SmallTris;
        public int Renderers;

        public TownKit(DesertContext c, Transform home) { C = c; Home = home; }

        private Batch At(TM m)
        {
            int key = (Small ? 1000 : 0) + (int)m;
            if (!_b.TryGetValue(key, out var b)) _b[key] = b = new Batch();
            return b;
        }

        private static Vector2 Uv(Vector3 p, Vector3 n)
        {
            float x = Mathf.Abs(n.x), y = Mathf.Abs(n.y), z = Mathf.Abs(n.z);
            if (y >= x && y >= z) return new Vector2(p.x, p.z);
            return x >= z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
        }

        /// <summary>Corners in order round the face; the side that <paramref name="n"/> points to is the front.</summary>
        public void Quad(TM m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            var x = At(m);
            int i = x.v.Count;
            x.v.Add(a); x.v.Add(b); x.v.Add(c); x.v.Add(d);
            for (int k = 0; k < 4; k++) x.n.Add(n);
            x.uv.Add(Uv(a, n)); x.uv.Add(Uv(b, n)); x.uv.Add(Uv(c, n)); x.uv.Add(Uv(d, n));
            bool front = Vector3.Dot(Vector3.Cross(b - a, c - a) + Vector3.Cross(c - a, d - a), n) > 0f;
            if (front) { x.t.Add(i); x.t.Add(i + 1); x.t.Add(i + 2); x.t.Add(i); x.t.Add(i + 2); x.t.Add(i + 3); }
            else { x.t.Add(i); x.t.Add(i + 2); x.t.Add(i + 1); x.t.Add(i); x.t.Add(i + 3); x.t.Add(i + 2); }
        }

        public void Tri(TM m, Vector3 a, Vector3 b, Vector3 c, Vector3 n)
        {
            var x = At(m);
            int i = x.v.Count;
            x.v.Add(a); x.v.Add(b); x.v.Add(c);
            for (int k = 0; k < 3; k++) x.n.Add(n);
            x.uv.Add(Uv(a, n)); x.uv.Add(Uv(b, n)); x.uv.Add(Uv(c, n));
            bool front = Vector3.Dot(Vector3.Cross(b - a, c - a), n) > 0f;
            x.t.Add(i); x.t.Add(front ? i + 1 : i + 2); x.t.Add(front ? i + 2 : i + 1);
        }

        /// <summary>A box; <paramref name="skip"/> leaves faces out: 1 bottom, 2 top. <paramref name="j"/> pushes the corners about.</summary>
        public void Box(TM m, Vector3 at, Quaternion q, Vector3 size, int skip = 0, float j = 0f, System.Random rng = null)
        {
            var p = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                var l = new Vector3((i & 1) != 0 ? 0.5f : -0.5f, (i & 2) != 0 ? 0.5f : -0.5f, (i & 4) != 0 ? 0.5f : -0.5f);
                l = Vector3.Scale(l, size);
                if (j > 0f && rng != null) l += new Vector3(R(rng, -j, j), R(rng, -j, j), R(rng, -j, j));
                p[i] = at + q * l;
            }
            Vector3 rt = q * Vector3.right, up = q * Vector3.up, fw = q * Vector3.forward;
            Quad(m, p[1], p[3], p[7], p[5], rt);
            Quad(m, p[0], p[4], p[6], p[2], -rt);
            Quad(m, p[4], p[5], p[7], p[6], fw);
            Quad(m, p[0], p[2], p[3], p[1], -fw);
            if ((skip & 2) == 0) Quad(m, p[2], p[6], p[7], p[3], up);
            if ((skip & 1) == 0) Quad(m, p[0], p[1], p[5], p[4], -up);
        }

        public void Box(TM m, Vector3 at, Vector3 size, float yaw = 0f) => Box(m, at, Quaternion.Euler(0f, yaw, 0f), size);

        /// <summary>A round bar from a to b.</summary>
        public void Rod(TM m, Vector3 a, Vector3 b, float r, int sides = 6, float r1 = -1f, bool caps = true)
        {
            Vector3 d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            var q = Quaternion.FromToRotation(Vector3.up, d.normalized);
            if (r1 < 0f) r1 = r;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides, am = (a0 + a1) * 0.5f;
                Vector3 u = q * new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), v = q * new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Vector3 n = q * new Vector3(Mathf.Cos(am), 0f, Mathf.Sin(am));
                Quad(m, a + u * r, b + u * r1, b + v * r1, a + v * r, n);
                if (!caps) continue;
                Tri(m, b, b + u * r1, b + v * r1, d.normalized);
                Tri(m, a, a + v * r, a + u * r, -d.normalized);
            }
        }

        /// <summary>A hanging line: <paramref name="sag"/> metres low in the middle.</summary>
        public void Wire(TM m, Vector3 a, Vector3 b, float sag, float r, int parts = 8)
        {
            Vector3 was = a;
            for (int i = 1; i <= parts; i++)
            {
                float f = i / (float)parts;
                Vector3 p = Vector3.Lerp(a, b, f) + Vector3.down * (sag * 4f * f * (1f - f));
                Rod(m, was, p, r, 3, -1f, false);
                was = p;
            }
        }

        /// <summary>A turned shape: pairs of radius and height from the foot up.</summary>
        public void Lathe(TM m, Vector3 at, Quaternion q, int sides, params float[] ry)
        {
            for (int k = 0; k + 3 < ry.Length; k += 2)
            {
                float r0 = ry[k], y0 = ry[k + 1], r1 = ry[k + 2], y1 = ry[k + 3];
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides, am = (a0 + a1) * 0.5f;
                    var u = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                    var v = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                    var n = new Vector3(Mathf.Cos(am) * (y1 - y0), r0 - r1, Mathf.Sin(am) * (y1 - y0));
                    if (n.sqrMagnitude < 1e-8f) continue;
                    Quad(m, at + q * (u * r0 + Vector3.up * y0), at + q * (u * r1 + Vector3.up * y1), at + q * (v * r1 + Vector3.up * y1), at + q * (v * r0 + Vector3.up * y0), q * n.normalized);
                }
            }
        }

        /// <summary>A lumpy rounded body (sacks, sandbags, fruit); <paramref name="square"/> below 1 makes it boxier.</summary>
        public void Blob(TM m, Vector3 at, Quaternion q, Vector3 size, System.Random rng, int sides = 8, int rings = 5, float lump = 0.1f, float square = 1f)
        {
            var p = new Vector3[(rings + 1) * sides];
            for (int r = 0; r <= rings; r++)
            {
                float phi = Mathf.PI * (r / (float)rings - 0.5f);
                for (int s = 0; s < sides; s++)
                {
                    float th = s * Mathf.PI * 2f / sides;
                    float cx = Pw(Mathf.Cos(phi), square) * Pw(Mathf.Cos(th), square), cz = Pw(Mathf.Cos(phi), square) * Pw(Mathf.Sin(th), square), cy = Pw(Mathf.Sin(phi), square);
                    float j = r == 0 || r == rings || rng == null ? 1f : 1f + R(rng, -lump, lump);
                    p[r * sides + s] = new Vector3(cx * size.x, cy * size.y, cz * size.z) * (0.5f * j);
                }
            }
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < sides; s++)
                {
                    int s1 = (s + 1) % sides;
                    Vector3 a = p[r * sides + s], b = p[(r + 1) * sides + s], c = p[(r + 1) * sides + s1], d = p[r * sides + s1];
                    Vector3 mid = (a + b + c + d) * 0.25f;
                    var n = new Vector3(mid.x / (size.x * size.x), mid.y / (size.y * size.y), mid.z / (size.z * size.z));
                    Quad(m, at + q * a, at + q * b, at + q * c, at + q * d, q * n.normalized);
                }
        }

        private static Vector3[] s_fruitV, s_fruitN;
        private static int[] s_fruitT;

        /// <summary>A round fruit with smooth shading: it is looked at from an arm's length at the market stalls, where a
        /// <see cref="Blob"/> of five sides and one normal a face stood as a bright many-sided block.</summary>
        public void Fruit(TM m, Vector3 at, Quaternion q, Vector3 size)
        {
            const int sides = 12, rings = 8;
            if (s_fruitV == null)
            {
                s_fruitV = new Vector3[(rings + 1) * sides]; s_fruitN = new Vector3[s_fruitV.Length];
                var t = new List<int>();
                for (int r = 0; r <= rings; r++)
                {
                    float phi = Mathf.PI * (r / (float)rings - 0.5f);
                    for (int s = 0; s < sides; s++)
                    {
                        float th = s * Mathf.PI * 2f / sides;
                        var d = new Vector3(Mathf.Cos(phi) * Mathf.Cos(th), Mathf.Sin(phi), Mathf.Cos(phi) * Mathf.Sin(th));
                        // a little hollow where the stalk sat, and not quite as high as wide
                        s_fruitV[r * sides + s] = new Vector3(d.x, d.y * (r == rings ? 0.80f : 0.94f), d.z) * 0.5f;
                        s_fruitN[r * sides + s] = d;
                    }
                }
                for (int r = 0; r < rings; r++)
                    for (int s = 0; s < sides; s++)
                    {
                        int a = r * sides + s, b = a + sides, c = r * sides + (s + 1) % sides + sides, e = r * sides + (s + 1) % sides;
                        if (r < rings - 1) { t.Add(a); t.Add(b); t.Add(c); }
                        if (r > 0) { t.Add(a); t.Add(c); t.Add(e); }
                    }
                s_fruitT = t.ToArray();
            }
            Mesh(m, s_fruitV, s_fruitN, s_fruitT, Matrix4x4.TRS(at, q, size));
        }

        private static float Pw(float v, float e) => Mathf.Sign(v) * Mathf.Pow(Mathf.Abs(v), e);
        public static float R(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

        public void Col(string name, Vector3 centre, Vector3 size, SurfaceType s = SurfaceType.Concrete, Quaternion? turn = null) =>
            LR2Later.Do(() => C.Solid(Home, name, centre, size, turn ?? Quaternion.identity, s, null));

        public void Flush()
        {
            var log = new System.Text.StringBuilder("[LR2] DESERT town tris:");
            foreach (var kv in _b)
            {
                var b = kv.Value;
                if (b.t.Count == 0) continue;
                bool isSmall = kv.Key >= 1000;
                var m = (TM)(kv.Key % 1000);
                log.Append(' ').Append(m).Append(isSmall ? "(s)" : "").Append(' ').Append(b.t.Count / 3);
                // the plain mortar core 5 cm inside throws the walls' shadow; the ragged skin, the bricks and small goods need none
                bool casts = m == TM.Mortar || m == TM.Earth || m == TM.Wood || m == TM.Tin || m == TM.Rust || m == TM.Sack
                    || m == TM.WoodBlue && !isSmall || m >= TM.ClothOchre && m <= TM.ClothCream && !isSmall || m == TM.Pottery;
                // rays only need the masses
                bool rays = !isSmall && (m == TM.Plaster || m == TM.PlasterPale || m == TM.PlasterRose || m == TM.Mortar || m == TM.Earth);
                C.Cells.Add(Home, "town_" + m + (isSmall ? "_small" : ""), TownMats.Get(m), () => new LR2MapCells.Shape { v = b.v.ToArray(), n = b.n.ToArray(), uv = b.uv.ToArray(), t = b.t.ToArray() },
                    m == TM.Straw ? LR2MapCells.Kind.Leaves : LR2MapCells.Kind.Solid, casts, rays, isSmall);
                if (isSmall) SmallTris += b.t.Count / 3; else BigTris += b.t.Count / 3;
                Renderers++;
            }
            _b.Clear();
            Debug.Log(log.ToString());
        }
    }
}
