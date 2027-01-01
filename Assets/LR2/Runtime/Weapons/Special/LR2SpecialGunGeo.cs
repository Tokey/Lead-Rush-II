using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.Weapons.Special
{
    /// <summary>
    /// B429: lightweight procedural solid geometry builder in real metres (gun frame: +X right, +Y up, +Z muzzle).
    /// Supports bevelled boxes, ear-clipped chamfered polygon extrusions, cylinders, hollow tubes, hex bolts,
    /// MIL-STD-1913 rails, louver/radiator arrays, and swept cables with end ferrules.
    /// Every logical component calls <see cref="MarkPart"/> so part counts are explicit and auditable.
    /// </summary>
    public sealed class LR2SpecialGunGeo
    {
        public const int MatGunmetal = 0;
        public const int MatPolymer = 1;
        public const int MatAlloy = 2;
        public const int MatCopper = 3;
        public const int MatRubber = 4;
        public const int MatAccent = 5;
        public const int MatBrass = 6;
        public const int MatEmissiveCyan = 7;
        public const int MatEmissiveAmber = 8;
        public const int MatWood = 9;        // oiled, dented stock wood
        public const int MatTan = 10;        // dark earth polymer
        public const int MatHull = 11;      // dark red shotgun hull
        public const int MatSoot = 12;      // burnt, matte steel
        public const int MatCount = 13;

        private static Material[] s_materials;
        private static Material s_like;          // a donor gun's baked surface: its shader variants are in the build
        private static readonly List<Texture2D> s_textures = new List<Texture2D>(24);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            if (s_materials != null)
            {
                for (int i = 0; i < s_materials.Length; i++)
                    if (s_materials[i] != null) Object.Destroy(s_materials[i]);
                s_materials = null;
            }
            foreach (var t in s_textures) if (t != null) Object.Destroy(t);
            s_textures.Clear();
            s_like = null;
        }

        public static Material GetMaterial(int slot)
        {
            EnsureMaterials();
            if (slot < 0 || slot >= s_materials.Length) return s_materials[0];
            return s_materials[slot];
        }

        /// <summary>Takes the baked surface material of a gun prefab as the pattern for ours.</summary>
        public static void UseSurfaceOf(GameObject gun)
        {
            if (s_like != null || gun == null) return;
            foreach (var r in gun.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.name.StartsWith("M_Surf_")) { s_like = m; return; }
        }

        private static void EnsureMaterials()
        {
            if (s_materials != null && s_materials[0] != null) return;
            s_materials = new Material[MatCount];
            Shader lit = Shader.Find("HDRP/Lit");

            // colour, metal, smoothness, then what shows where the coat is rubbed through, and how much of it is rubbed
            s_materials[MatGunmetal] = Surface(lit, "Gunmetal", 3, new Color32(70, 70, 70, 255), 0.72f, 0.42f, new Color32(172, 168, 158, 255), 0.95f, 0.62f, 0.68f);
            s_materials[MatPolymer] = Surface(lit, "Polymer", 11, new Color32(52, 50, 46, 255), 0.0f, 0.32f, new Color32(94, 90, 82, 255), 0.0f, 0.46f, 0.55f);
            s_materials[MatAlloy] = Surface(lit, "Alloy", 23, new Color32(100, 100, 98, 255), 0.85f, 0.46f, new Color32(190, 186, 176, 255), 0.95f, 0.64f, 0.60f);
            s_materials[MatCopper] = Surface(lit, "Copper", 31, new Color32(112, 72, 50, 255), 0.90f, 0.36f, new Color32(188, 122, 82, 255), 0.95f, 0.58f, 0.55f);
            s_materials[MatRubber] = Surface(lit, "Rubber", 41, new Color32(32, 31, 30, 255), 0.0f, 0.20f, new Color32(62, 60, 55, 255), 0.0f, 0.32f, 0.45f);
            s_materials[MatAccent] = Surface(lit, "Accent", 53, new Color32(128, 96, 36, 255), 0.15f, 0.34f, new Color32(108, 106, 100, 255), 0.85f, 0.50f, 0.75f);
            s_materials[MatBrass] = Surface(lit, "Brass", 61, new Color32(128, 104, 56, 255), 0.92f, 0.40f, new Color32(188, 160, 92, 255), 0.95f, 0.60f, 0.45f);
            s_materials[MatWood] = Surface(lit, "Wood", 71, new Color32(86, 48, 26, 255), 0.0f, 0.42f, new Color32(138, 96, 58, 255), 0.0f, 0.30f, 0.40f, grainAlong: true);
            s_materials[MatHull] = Surface(lit, "Hull", 97, new Color32(82, 18, 14, 255), 0.0f, 0.42f, new Color32(112, 44, 32, 255), 0.0f, 0.36f, 0.30f);
            s_materials[MatSoot] = Surface(lit, "Soot", 101, new Color32(40, 38, 36, 255), 0.45f, 0.24f, new Color32(118, 112, 104, 255), 0.90f, 0.46f, 0.50f);
            s_materials[MatTan] = Surface(lit, "Tan", 83, new Color32(104, 88, 64, 255), 0.0f, 0.28f, new Color32(142, 128, 100, 255), 0.0f, 0.40f, 0.50f);
            s_materials[MatEmissiveCyan] = Glow(lit, "GlowCyan", new Color(0.16f, 0.82f, 1.0f), 4.5f);
            s_materials[MatEmissiveAmber] = Glow(lit, "GlowAmber", new Color(1.0f, 0.48f, 0.10f), 4.2f);
        }

        private static Material Glow(Shader lit, string name, Color colour, float intensity)
        {
            var m = new Material(lit) { name = "M_LR2Spec_" + name, hideFlags = HideFlags.HideAndDontSave };
            m.SetColor("_BaseColor", colour * 0.12f);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", 0.8f);
            m.SetColor("_EmissiveColor", colour * intensity);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        private static Material Surface(Shader lit, string name, int seed, Color32 coat, float metal, float smooth, Color32 bare, float bareMetal, float bareSmooth, float worn, bool grainAlong = false)
        {
            const int N = 512;      // one tile is a sixth of a metre
            var rng = new System.Random(seed * 7919);
            float[] blot = Noise(N, 6, rng), mid = Noise(N, 23, rng), fine = Noise(N, 96, rng), grain = Noise(N, 256, rng);
            var wear = new float[N * N];
            // rubbed patches with ragged rims
            for (int i = 0; i < wear.Length; i++)
                wear[i] = 0.7f * Mathf.Clamp01((blot[i] * 0.72f + mid[i] * 0.30f + fine[i] * 0.07f - (0.80f - worn * 0.12f)) * 7f);
            // scratches, mostly along the gun
            for (int k = 0; k < 90; k++)
            {
                float x = (float)rng.NextDouble() * N, y = (float)rng.NextDouble() * N, a = (float)(rng.NextDouble() - 0.5) * (k % 5 == 0 ? 3f : 0.5f);
                int len = 8 + rng.Next(90);
                float much = worn * (0.35f + (float)rng.NextDouble() * 0.65f);
                for (int s = 0; s < len; s++)
                {
                    int i = ((int)(y + Mathf.Sin(a) * s) & (N - 1)) * N + ((int)(x + Mathf.Cos(a) * s) & (N - 1));
                    wear[i] = Mathf.Max(wear[i], much * Mathf.Sin(Mathf.PI * s / len));
                }
            }
            var albedo = new Color32[N * N];
            var mask = new Color32[N * N];
            var normal = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int i = y * N + x;
                    float w = wear[i];
                    float shade = 0.86f + 0.22f * blot[i] + 0.04f * (grain[i] - 0.5f);
                    // wood: long streaks of grain, bent by the blotches
                    if (grainAlong) shade *= 0.78f + 0.44f * mid[((y * 7 + (int)(blot[i] * 90f)) & (N - 1)) * N + x / 5];
                    Color c = Color.Lerp((Color)coat * shade, (Color)bare * (0.85f + 0.3f * fine[i]), w);
                    // greasy dirt in blotches: darker and duller
                    float dirt = Mathf.Clamp01((mid[i] - 0.56f) * 3f) * (1f - w);
                    c *= 1f - 0.22f * dirt;
                    c.a = 1f;
                    albedo[i] = c;
                    mask[i] = new Color(Mathf.Lerp(metal, bareMetal, w), 1f - 0.2f * dirt, 1f,
                        Mathf.Clamp01(Mathf.Lerp(smooth, bareSmooth, w) - 0.10f * dirt + 0.08f * (blot[i] - 0.5f) - 0.06f));
                    float sx = grain[y * N + ((x + 1) & (N - 1))] - grain[y * N + ((x - 1) & (N - 1))];
                    float sy = grain[((y + 1) & (N - 1)) * N + x] - grain[((y - 1) & (N - 1)) * N + x];
                    normal[i] = new Color(0.5f - 0.016f * sx, 0.5f - 0.016f * sy, 1f, 1f);
                }
            var like = s_like;
            var m = like != null ? new Material(like) : new Material(lit);
            // M_Surf_: LR2GunFinish gives it the grain and the rubbed edges of the other guns
            m.name = (like != null ? "M_Surf_LR2Spec_" : "M_LR2Spec_") + name;
            m.hideFlags = HideFlags.HideAndDontSave;
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", Tex(N, albedo, false));
            m.SetTexture("_MaskMap", Tex(N, mask, true));
            m.SetTexture("_NormalMap", Tex(N, normal, true));
            m.SetFloat("_NormalScale", 1f);
            m.SetFloat("_Metallic", 1f);
            m.SetFloat("_Smoothness", 1f);
            if (like == null) { m.EnableKeyword("_MASKMAP"); m.EnableKeyword("_NORMALMAP"); }
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        private static Texture2D Tex(int n, Color32[] px, bool linear)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, linear)
            { hideFlags = HideFlags.HideAndDontSave, anisoLevel = 8, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Repeat };
            t.SetPixels32(px);
            t.Apply(true, true);
            s_textures.Add(t);
            return t;
        }

        /// <summary>A value noise that repeats after <paramref name="cells"/> cells, 0 to 1.</summary>
        private static float[] Noise(int size, int cells, System.Random rng)
        {
            var g = new float[cells * cells];
            for (int i = 0; i < g.Length; i++) g[i] = (float)rng.NextDouble();
            var o = new float[size * size];
            float step = (float)cells / size;
            for (int y = 0; y < size; y++)
            {
                float fy = y * step; int y0 = (int)fy; float ty = fy - y0; ty = ty * ty * (3f - 2f * ty);
                int r0 = y0 % cells * cells, r1 = (y0 + 1) % cells * cells;
                for (int x = 0; x < size; x++)
                {
                    float fx = x * step; int x0 = (int)fx; float tx = fx - x0; tx = tx * tx * (3f - 2f * tx);
                    int c0 = x0 % cells, c1 = (x0 + 1) % cells;
                    float a = g[r0 + c0] + (g[r0 + c1] - g[r0 + c0]) * tx, b = g[r1 + c0] + (g[r1 + c1] - g[r1 + c0]) * tx;
                    o[y * size + x] = a + (b - a) * ty;
                }
            }
            return o;
        }

        private readonly List<Vector3> _v = new List<Vector3>(2048);
        private readonly List<Vector3> _n = new List<Vector3>(2048);
        private readonly List<Vector2> _uv = new List<Vector2>(2048);
        private readonly List<int>[] _subs = new List<int>[MatCount];
        private readonly List<Vector3> _solid = new List<Vector3>(128);
        private readonly List<Vector3> _solidN = new List<Vector3>(128);
        private bool _hasExplicitNormals;

        public int PartCount { get; private set; }

        public void MarkPart(string partName)
        {
            // Name is kept as an explicit call site tag for readability and part counting.
            if (!string.IsNullOrEmpty(partName)) PartCount++;
        }

        private List<int> Sub(int mat)
        {
            if (mat < 0 || mat >= MatCount) mat = 0;
            return _subs[mat] ?? (_subs[mat] = new List<int>(256));
        }

        private void AddTriRaw(Vector3 a, Vector3 b, Vector3 c)
        {
            _solid.Add(a);
            _solid.Add(b);
            _solid.Add(c);
        }

        private void AddTriSmooth(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
        {
            _hasExplicitNormals = true;
            _solid.Add(a); _solidN.Add(na);
            _solid.Add(b); _solidN.Add(nb);
            _solid.Add(c); _solidN.Add(nc);
        }

        private void AddQuadRaw(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            AddTriRaw(a, b, c);
            AddTriRaw(a, c, d);
        }

        private void SealSolid(int mat, bool flipCheck = true)
        {
            if (_solid.Count < 3) { _solid.Clear(); _solidN.Clear(); _hasExplicitNormals = false; return; }
            bool flip = false;
            if (flipCheck && !_hasExplicitNormals)
            {
                double vol = 0.0;
                for (int i = 0; i + 2 < _solid.Count; i += 3)
                    vol += Vector3.Dot(_solid[i], Vector3.Cross(_solid[i + 1], _solid[i + 2]));
                flip = vol < 0.0;
            }
            var list = Sub(mat);
            for (int i = 0; i + 2 < _solid.Count; i += 3)
            {
                Vector3 a = _solid[i];
                Vector3 b = _solid[i + (flip ? 2 : 1)];
                Vector3 c = _solid[i + (flip ? 1 : 2)];
                Vector3 cross = Vector3.Cross(b - a, c - a);
                float len = cross.magnitude;
                if (len < 1e-10f) continue;
                Vector3 faceN = cross / len;
                Vector3 na = _hasExplicitNormals ? _solidN[i] : faceN;
                Vector3 nb = _hasExplicitNormals ? _solidN[i + (flip ? 2 : 1)] : faceN;
                Vector3 nc = _hasExplicitNormals ? _solidN[i + (flip ? 1 : 2)] : faceN;

                int i0 = AddVert(a, na);
                int i1 = AddVert(b, nb);
                int i2 = AddVert(c, nc);
                list.Add(i0);
                list.Add(i1);
                list.Add(i2);
            }
            _solid.Clear();
            _solidN.Clear();
            _hasExplicitNormals = false;
        }

        private int AddVert(Vector3 p, Vector3 n)
        {
            int idx = _v.Count;
            _v.Add(p);
            _n.Add(n);
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            if (ay >= ax && ay >= az) _uv.Add(new Vector2(p.x * 6f, p.z * 6f));
            else if (ax >= az) _uv.Add(new Vector2(p.z * 6f, p.y * 6f));
            else _uv.Add(new Vector2(p.x * 6f, p.y * 6f));
            return idx;
        }

        /// <summary>12-edge chamfered solid box centered at <paramref name="center"/>.</summary>
        public void AddBeveledBox(string part, Vector3 center, Vector3 size, float bevel, int mat)
        {
            MarkPart(part);
            Vector3 h = size * 0.5f;
            float b = Mathf.Clamp(bevel, 0f, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.45f);
            Vector2[] profile =
            {
                new Vector2(-h.x + b, -h.y),
                new Vector2( h.x - b, -h.y),
                new Vector2( h.x,     -h.y + b),
                new Vector2( h.x,      h.y - b),
                new Vector2( h.x - b,  h.y),
                new Vector2(-h.x + b,  h.y),
                new Vector2(-h.x,      h.y - b),
                new Vector2(-h.x,     -h.y + b),
            };
            for (int i = 0; i < profile.Length; i++)
                profile[i] += new Vector2(center.x, center.y);
            ExtrudeInternal(profile, 2, center.z - h.z, center.z + h.z, b, mat);
        }

        /// <summary>Extrudes a closed 2D outline with chamfered end faces. axis: 2=(x,y) along z, 0=(z,y) along x, 1=(x,z) along y.</summary>
        public void AddBeveledProfile(string part, Vector2[] outline, int axis, float w0, float w1, float chamfer, int mat)
        {
            MarkPart(part);
            ExtrudeInternal(outline, axis, w0, w1, chamfer, mat);
        }

        private void ExtrudeInternal(Vector2[] outline, int axis, float w0, float w1, float chamfer, int mat)
        {
            if (outline == null || outline.Length < 3) return;
            float dir = w1 >= w0 ? 1f : -1f;
            float len = Mathf.Abs(w1 - w0);
            float c = Mathf.Clamp(chamfer, 0f, len * 0.4f);

            Vector3 At(Vector2 q, float w)
            {
                if (axis == 2) return new Vector3(q.x, q.y, w);
                if (axis == 0) return new Vector3(w, q.y, q.x);
                return new Vector3(q.x, w, q.y);
            }

            if (c <= 1e-5f)
            {
                var tris = EarClip(outline);
                for (int i = 0; i + 2 < tris.Count; i += 3)
                {
                    AddTriRaw(At(outline[tris[i]], w0), At(outline[tris[i + 2]], w0), At(outline[tris[i + 1]], w0));
                    AddTriRaw(At(outline[tris[i]], w1), At(outline[tris[i + 1]], w1), At(outline[tris[i + 2]], w1));
                }
                for (int i = 0; i < outline.Length; i++)
                {
                    int j = (i + 1) % outline.Length;
                    AddQuadRaw(At(outline[i], w0), At(outline[j], w0), At(outline[j], w1), At(outline[i], w1));
                }
                SealSolid(mat);
                return;
            }

            Vector2[] small = ShrinkPolygon(outline, c);
            var capTris = EarClip(small);
            Vector2[][] rings = { small, outline, outline, small };
            float[] ws = { w0, w0 + dir * c, w1 - dir * c, w1 };
            for (int i = 0; i + 2 < capTris.Count; i += 3)
            {
                AddTriRaw(At(small[capTris[i]], w0), At(small[capTris[i + 2]], w0), At(small[capTris[i + 1]], w0));
                AddTriRaw(At(small[capTris[i]], w1), At(small[capTris[i + 1]], w1), At(small[capTris[i + 2]], w1));
            }
            for (int k = 0; k < 3; k++)
            {
                for (int i = 0; i < outline.Length; i++)
                {
                    int j = (i + 1) % outline.Length;
                    AddQuadRaw(At(rings[k][i], ws[k]), At(rings[k][j], ws[k]), At(rings[k + 1][j], ws[k + 1]), At(rings[k + 1][i], ws[k + 1]));
                }
            }
            SealSolid(mat);
        }

        public void AddCylinder(string part, Vector3 p0, Vector3 p1, float r0, float r1, int sides, float bevel, int mat, bool smooth = true)
        {
            MarkPart(part);
            Vector3 diff = p1 - p0;
            float len = diff.magnitude;
            if (len < 1e-6f || sides < 3) return;
            Vector3 axis = diff / len;
            Vector3 refV = Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 u = Vector3.Cross(axis, refV).normalized;
            Vector3 v = Vector3.Cross(axis, u);

            float b = Mathf.Clamp(bevel, 0f, Mathf.Min(len * 0.35f, Mathf.Min(r0, r1) * 0.35f));
            bool hasBev = b > 1e-5f;
            float[] stations = hasBev ? new[] { 0f, b, len - b, len } : new[] { 0f, len };
            float[] radii = hasBev ? new[] { r0 - b, r0, r1, r1 - b } : new[] { r0, r1 };

            Vector3 Dir(int k)
            {
                float a = k * Mathf.PI * 2f / sides;
                return u * Mathf.Cos(a) + v * Mathf.Sin(a);
            }

            // End caps
            for (int k = 0; k < sides; k++)
            {
                int k1 = (k + 1) % sides;
                Vector3 d0 = Dir(k), d1 = Dir(k1);
                Vector3 a0 = p0 + d0 * radii[0], a1 = p0 + d1 * radii[0];
                Vector3 b0 = p1 + d0 * radii[radii.Length - 1], b1 = p1 + d1 * radii[radii.Length - 1];
                if (smooth)
                {
                    AddTriSmooth(p0, a1, a0, -axis, -axis, -axis);
                    AddTriSmooth(p1, b0, b1, axis, axis, axis);
                }
                else
                {
                    AddTriRaw(p0, a1, a0);
                    AddTriRaw(p1, b0, b1);
                }
            }

            // Side rings
            for (int s = 0; s + 1 < stations.Length; s++)
            {
                Vector3 c0 = p0 + axis * stations[s];
                Vector3 c1 = p0 + axis * stations[s + 1];
                float rad0 = radii[s], rad1 = radii[s + 1];
                float ds = stations[s + 1] - stations[s];
                float dr = rad0 - rad1;
                Vector2 slope = new Vector2(ds, dr).normalized;
                for (int k = 0; k < sides; k++)
                {
                    int k1 = (k + 1) % sides;
                    Vector3 d0 = Dir(k), d1 = Dir(k1);
                    Vector3 q00 = c0 + d0 * rad0, q01 = c0 + d1 * rad0;
                    Vector3 q11 = c1 + d1 * rad1, q10 = c1 + d0 * rad1;
                    if (smooth)
                    {
                        Vector3 n0 = (d0 * slope.x + axis * slope.y).normalized;
                        Vector3 n1 = (d1 * slope.x + axis * slope.y).normalized;
                        AddTriSmooth(q00, q01, q11, n0, n1, n1);
                        AddTriSmooth(q00, q11, q10, n0, n1, n0);
                    }
                    else
                    {
                        AddQuadRaw(q00, q01, q11, q10);
                    }
                }
            }
            SealSolid(mat, flipCheck: !smooth);
        }

        public void AddTube(string part, Vector3 p0, Vector3 p1, float outerR, float innerR, int sides, int mat)
        {
            MarkPart(part);
            Vector3 diff = p1 - p0;
            float len = diff.magnitude;
            if (len < 1e-6f || sides < 3 || innerR >= outerR) return;
            Vector3 axis = diff / len;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 v = Vector3.Cross(axis, u);

            for (int k = 0; k < sides; k++)
            {
                float a0 = k * Mathf.PI * 2f / sides;
                float a1 = (k + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = u * Mathf.Cos(a0) + v * Mathf.Sin(a0);
                Vector3 d1 = u * Mathf.Cos(a1) + v * Mathf.Sin(a1);

                Vector3 o00 = p0 + d0 * outerR, o01 = p0 + d1 * outerR;
                Vector3 o10 = p1 + d0 * outerR, o11 = p1 + d1 * outerR;
                Vector3 i00 = p0 + d0 * innerR, i01 = p0 + d1 * innerR;
                Vector3 i10 = p1 + d0 * innerR, i11 = p1 + d1 * innerR;

                AddTriSmooth(o00, o01, o11, d0, d1, d1);
                AddTriSmooth(o00, o11, o10, d0, d1, d0);
                AddTriSmooth(i00, i11, i01, -d0, -d1, -d1);
                AddTriSmooth(i00, i10, i11, -d0, -d1, -d0);
                AddTriSmooth(o00, i01, o01, -axis, -axis, -axis);
                AddTriSmooth(o00, i00, i01, -axis, -axis, -axis);
                AddTriSmooth(o10, o11, i11, axis, axis, axis);
                AddTriSmooth(o10, i11, i10, axis, axis, axis);
            }
            SealSolid(mat, flipCheck: false);
        }

        public void AddHexBolt(string part, Vector3 pos, Vector3 normal, float radius, float height, int mat)
        {
            MarkPart(part);
            Vector3 n = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.right;
            AddCylinderRaw(pos - n * 0.0002f, pos + n * (height * 0.25f), radius * 1.25f, radius * 1.25f, 10, 0.0001f, mat, false);
            AddCylinderRaw(pos + n * (height * 0.2f), pos + n * height, radius, radius * 0.92f, 6, height * 0.18f, mat, false);
        }

        private void AddCylinderRaw(Vector3 p0, Vector3 p1, float r0, float r1, int sides, float bevel, int mat, bool smooth)
        {
            int saved = PartCount;
            AddCylinder("", p0, p1, r0, r1, sides, bevel, mat, smooth);
            PartCount = saved;
        }

        /// <summary>MIL-STD-1913 top rail matching LR2RailGeo dimensions, lands at y = <paramref name="yTop"/>.</summary>
        public void AddPicatinnyRail(string part, float z0, float z1, float yTop, int mat, bool flipY = false)
        {
            MarkPart(part);
            const float pitch = 0.010f, slot = 0.0052f, slotDepth = 0.0030f, railH = 0.0072f;
            float sign = flipY ? -1f : 1f;
            float halfW = 0.0104f, halfBase = 0.0078f;
            // Base spine
            AddBoxNoCount(new Vector3(0f, yTop - sign * (railH * 0.5f + slotDepth * 0.5f), (z0 + z1) * 0.5f),
                          new Vector3(halfBase * 2f, railH - slotDepth, z1 - z0), 0.0008f, mat);
            // Individual slotted teeth
            float len = z1 - z0;
            int teeth = Mathf.Max(1, Mathf.FloorToInt(len / pitch));
            float toothLen = pitch - slot;
            float zStart = z0 + (len - (teeth * pitch - slot)) * 0.5f;
            Vector2[] section =
            {
                new Vector2(-0.0074f, 0f),
                new Vector2( 0.0074f, 0f),
                new Vector2( halfW,  -sign * 0.0024f),
                new Vector2( 0.0080f, -sign * (slotDepth + 0.0008f)),
                new Vector2(-0.0080f, -sign * (slotDepth + 0.0008f)),
                new Vector2(-halfW,  -sign * 0.0024f),
            };
            for (int i = 0; i < section.Length; i++) section[i].y += yTop;
            for (int t = 0; t < teeth; t++)
            {
                float a = zStart + t * pitch;
                ExtrudeInternal(section, 2, a, a + toothLen, 0.0003f, mat);
            }
        }

        private void AddBoxNoCount(Vector3 center, Vector3 size, float bevel, int mat)
        {
            int saved = PartCount;
            AddBeveledBox("", center, size, bevel, mat);
            PartCount = saved;
        }

        /// <summary>Array of individual cooling fins/louvers; counts each fin as its own part.</summary>
        public void AddVentArray(string prefix, Vector3 start, Vector3 step, int count, Vector3 finSize, float tiltXDeg, int mat)
        {
            Quaternion tilt = Quaternion.Euler(tiltXDeg, 0f, 0f);
            Vector3 h = finSize * 0.5f;
            for (int i = 0; i < count; i++)
            {
                MarkPart($"{prefix}_{i}");
                Vector3 c = start + step * i;
                Vector3[] corners =
                {
                    c + tilt * new Vector3(-h.x, -h.y, -h.z),
                    c + tilt * new Vector3( h.x, -h.y, -h.z),
                    c + tilt * new Vector3( h.x,  h.y, -h.z),
                    c + tilt * new Vector3(-h.x,  h.y, -h.z),
                    c + tilt * new Vector3(-h.x, -h.y,  h.z),
                    c + tilt * new Vector3( h.x, -h.y,  h.z),
                    c + tilt * new Vector3( h.x,  h.y,  h.z),
                    c + tilt * new Vector3(-h.x,  h.y,  h.z),
                };
                AddQuadRaw(corners[0], corners[3], corners[2], corners[1]);
                AddQuadRaw(corners[4], corners[5], corners[6], corners[7]);
                AddQuadRaw(corners[0], corners[1], corners[5], corners[4]);
                AddQuadRaw(corners[2], corners[3], corners[7], corners[6]);
                AddQuadRaw(corners[0], corners[4], corners[7], corners[3]);
                AddQuadRaw(corners[1], corners[2], corners[6], corners[5]);
                SealSolid(mat);
            }
        }

        /// <summary>Swept multi-segment power cable with 2 crimp ferrules at its endpoints.</summary>
        public void AddCable(string part, Vector3[] points, float radius, int sides, int mat, int ferruleMat)
        {
            if (points == null || points.Length < 2) return;
            MarkPart(part);
            for (int i = 0; i + 1 < points.Length; i++)
                AddCylinderRaw(points[i], points[i + 1], radius, radius, sides, 0f, mat, true);
            Vector3 d0 = (points[1] - points[0]).normalized;
            Vector3 d1 = (points[points.Length - 1] - points[points.Length - 2]).normalized;
            MarkPart(part + "_FerruleA");
            AddCylinderRaw(points[0] - d0 * 0.002f, points[0] + d0 * 0.011f, radius * 1.48f, radius * 1.48f, 8, 0.001f, ferruleMat, false);
            MarkPart(part + "_FerruleB");
            AddCylinderRaw(points[points.Length - 1] - d1 * 0.011f, points[points.Length - 1] + d1 * 0.002f, radius * 1.48f, radius * 1.48f, 8, 0.001f, ferruleMat, false);
        }

        public void AddTrigger(string part, Vector3 pivot, float height, float width, int mat)
        {
            Vector2[] profile =
            {
                new Vector2(pivot.z - 0.0025f, pivot.y),
                new Vector2(pivot.z + 0.0025f, pivot.y),
                new Vector2(pivot.z + 0.0008f, pivot.y - height * 0.55f),
                new Vector2(pivot.z + 0.0045f, pivot.y - height),
                new Vector2(pivot.z + 0.0000f, pivot.y - height),
                new Vector2(pivot.z - 0.0042f, pivot.y - height * 0.55f),
            };
            AddBeveledProfile(part, profile, 0, pivot.x - width * 0.5f, pivot.x + width * 0.5f, 0.0006f, mat);
        }

        public Mesh ToMesh(string name, out int[] usedMaterials)
        {
            var used = new List<int>(MatCount);
            for (int i = 0; i < MatCount; i++)
                if (_subs[i] != null && _subs[i].Count > 0) used.Add(i);

            usedMaterials = used.ToArray();
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            if (_v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(_v);
            mesh.SetNormals(_n);
            mesh.SetUVs(0, _uv);
            mesh.subMeshCount = used.Count;
            for (int i = 0; i < used.Count; i++)
                mesh.SetTriangles(_subs[used[i]], i, true);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        public Material[] ResolveMaterials(int[] usedMaterials)
        {
            var arr = new Material[usedMaterials.Length];
            for (int i = 0; i < usedMaterials.Length; i++)
                arr[i] = GetMaterial(usedMaterials[i]);
            return arr;
        }

        // ------------------------------------------------------------------ 2D helpers (mirrors LR2RailGeo)
        private static float Turn(Vector2 a, Vector2 b, Vector2 c)
        {
            return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
        }

        private static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Turn(a, b, p), d2 = Turn(b, c, p), d3 = Turn(c, a, p);
            return !((d1 < 0f || d2 < 0f || d3 < 0f) && (d1 > 0f || d2 > 0f || d3 > 0f));
        }

        private static List<int> EarClip(Vector2[] p)
        {
            var left = new List<int>(p.Length);
            for (int i = 0; i < p.Length; i++) left.Add(i);
            float area = 0f;
            for (int i = 0; i < p.Length; i++)
            {
                Vector2 a = p[i], b = p[(i + 1) % p.Length];
                area += a.x * b.y - b.x * a.y;
            }
            float way = area >= 0f ? 1f : -1f;
            var tris = new List<int>(Mathf.Max(3, (p.Length - 2) * 3));
            for (int guard = 0; left.Count > 3 && guard < 400; guard++)
            {
                bool clipped = false;
                for (int i = 0; i < left.Count; i++)
                {
                    int ia = left[(i + left.Count - 1) % left.Count];
                    int ib = left[i];
                    int ic = left[(i + 1) % left.Count];
                    if (Turn(p[ia], p[ib], p[ic]) * way <= 0f) continue;
                    bool clear = true;
                    for (int j = 0; j < left.Count; j++)
                    {
                        int idx = left[j];
                        if (idx != ia && idx != ib && idx != ic && Inside(p[idx], p[ia], p[ib], p[ic]))
                        {
                            clear = false;
                            break;
                        }
                    }
                    if (!clear) continue;
                    tris.Add(ia); tris.Add(ib); tris.Add(ic);
                    left.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) break;
            }
            if (left.Count == 3) { tris.Add(left[0]); tris.Add(left[1]); tris.Add(left[2]); }
            return tris;
        }

        private static Vector2[] ShrinkPolygon(Vector2[] p, float by)
        {
            float area = 0f;
            for (int i = 0; i < p.Length; i++)
            {
                Vector2 a = p[i], b = p[(i + 1) % p.Length];
                area += a.x * b.y - b.x * a.y;
            }
            float way = area >= 0f ? 1f : -1f;
            var q = new Vector2[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                Vector2 d0 = p[i] - p[(i + p.Length - 1) % p.Length];
                Vector2 d1 = p[(i + 1) % p.Length] - p[i];
                d0 /= Mathf.Max(1e-8f, d0.magnitude);
                d1 /= Mathf.Max(1e-8f, d1.magnitude);
                Vector2 n0 = new Vector2(-d0.y * way, d0.x * way);
                Vector2 n1 = new Vector2(-d1.y * way, d1.x * way);
                float dot = 1f + n0.x * n1.x + n0.y * n1.y;
                q[i] = p[i] + (n0 + n1) * (by / Mathf.Max(0.45f, dot));
            }
            return q;
        }
    }
}
