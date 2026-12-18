using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.EditorTools
{
    /// <summary>
    /// B219 (the user, 12-13 17:05: "the player mask, and the body, texture etc, needs to have a wartorn vibe, add dirt and stuff"):
    /// wear on the uniforms, placed by where it happens on a real body rather than by noise alone. The SWAT body mesh is drawn into
    /// the texture's own UV space once (its bind-pose position and normal per texel), so every texel knows its height above the boot
    /// sole, which way it faces and how far it sits from the knees, elbows, wrists, neck and hips.
    /// <list type="bullet">
    /// <item>Splash and dust from the ground fall off with height above the sole (exp(-h / 0.13 m) for mud, exp(-h / 0.45 m) for fine dust).</item>
    /// <item>Rubbing follows where the body bears weight or slides (wear grows with load times sliding distance): the front of the knees
    /// (kneeling), the elbows (prone), the seat (sitting), the cuffs, the toes of the boots. A rubbed patch is lighter and greyer.</item>
    /// <item>Sun fading grows with the cosine between the surface and the sky (shoulders and the tops of the thighs fade most).</item>
    /// <item>Grime settles in the folds (the dark creases of the source picture), at the cuffs and the collar.</item>
    /// <item>Dried blood lands as a few spatter groups: drops stretch along their flight (width over length is the sine of the impact angle)
    /// and the largest ones run down under gravity, in the direction of "down" on the body at that spot.</item>
    /// </list>
    /// A mask map gives the wear its own smoothness (dust is matte, dried blood and oily grime shine a little) and limits the woven detail
    /// map to the cloth. <c>-lr2NoWear</c> on the builder's command line leaves the uniforms clean, for a before-and-after picture.
    /// </summary>
    public static partial class LR2ContentBuilder
    {
        private static bool UniformWearOff => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-lr2NoWear") >= 0;

        private const int WearBakeSize = 1024;   // one texel per texel of the SWAT picture
        private const int WearFieldSize = 2048;  // the wear amounts and the mask map

        private const byte RegionPlacard = 0, RegionCloth = 1, RegionVest = 2, RegionGear = 3;

        /// <summary>The SWAT body drawn into its texture's UV space: position (metres, bind pose) and normal per texel.</summary>
        private sealed class WearBake
        {
            public int n;
            public Vector3[] pos, nrm;
            public bool[] has;
            public float minY, stature;
            public Vector3 fwd = Vector3.forward;
            public readonly List<Vector3> knees = new List<Vector3>(), elbows = new List<Vector3>(), wrists = new List<Vector3>(), toes = new List<Vector3>();
            public readonly List<Vector3> feet = new List<Vector3>();
            public Vector3 hips, neck;
            public bool hasHips, hasNeck;
            public int triangles, joints;
            public float filled;

            /// <summary>Bilinear position and normal at (u, v); falls back to the nearest texel across a UV seam (where the four corners lie far apart on the body).</summary>
            public bool Sample(float u, float v, out Vector3 p, out Vector3 nr)
            {
                float fx = u * n - 0.5f, fy = v * n - 0.5f;
                int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, n - 1), y0 = Mathf.Clamp(Mathf.FloorToInt(fy), 0, n - 1);
                int x1 = Mathf.Min(x0 + 1, n - 1), y1 = Mathf.Min(y0 + 1, n - 1);
                float tx = Mathf.Clamp01(fx - x0), ty = Mathf.Clamp01(fy - y0);
                int i00 = y0 * n + x0, i10 = y0 * n + x1, i01 = y1 * n + x0, i11 = y1 * n + x1;
                bool all = has[i00] && has[i10] && has[i01] && has[i11];
                if (all)
                {
                    float span = Mathf.Max(Mathf.Max((pos[i00] - pos[i11]).sqrMagnitude, (pos[i10] - pos[i01]).sqrMagnitude),
                        Mathf.Max((pos[i00] - pos[i10]).sqrMagnitude, (pos[i00] - pos[i01]).sqrMagnitude));
                    if (span < 0.03f * 0.03f)
                    {
                        p = Vector3.Lerp(Vector3.Lerp(pos[i00], pos[i10], tx), Vector3.Lerp(pos[i01], pos[i11], tx), ty);
                        nr = Vector3.Lerp(Vector3.Lerp(nrm[i00], nrm[i10], tx), Vector3.Lerp(nrm[i01], nrm[i11], tx), ty).normalized;
                        return true;
                    }
                }
                int xi = Mathf.Clamp(Mathf.RoundToInt(fx), 0, n - 1), yi = Mathf.Clamp(Mathf.RoundToInt(fy), 0, n - 1);
                int ii = yi * n + xi;
                p = pos[ii];
                nr = nrm[ii];
                return has[ii];
            }

            public bool Nearest(float u, float v, out Vector3 p)
            {
                int xi = Mathf.Clamp((int)(u * n), 0, n - 1), yi = Mathf.Clamp((int)(v * n), 0, n - 1);
                p = pos[yi * n + xi];
                return has[yi * n + xi];
            }
        }

        private static WearBake _wearBake;

        private static bool IsBodyMaterial(Material m, Material body) => m != null && body != null && (m == body || m.name == body.name);

        private static WearBake BakeSwatBody(Material body)
        {
            if (_wearBake != null) return _wearBake;
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(SwatModel);
            if (go == null || body == null) { Debug.LogWarning("[LR2] B219 wear: no SWAT model or body material, the uniforms stay clean"); return null; }
            var smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            SkinnedMeshRenderer main = null;
            foreach (var r in smrs)
            {
                if (r.sharedMesh == null) continue;
                foreach (var m in r.sharedMaterials)
                    if (IsBodyMaterial(m, body) && (main == null || r.name.ToLowerInvariant().Contains("body"))) main = r;
            }
            if (main == null) { Debug.LogWarning("[LR2] B219 wear: no renderer with the body material"); return null; }

            var parts = new List<(Mesh mesh, int sub, Matrix4x4 m, bool primary, string label)>();
            var toMain = main.transform.worldToLocalMatrix;
            foreach (var r in smrs)
            {
                var mesh = r.sharedMesh;
                if (mesh == null) continue;
                var mats = r.sharedMaterials;
                var mtx = toMain * r.transform.localToWorldMatrix;
                for (int k = 0; k < Mathf.Min(mesh.subMeshCount, mats.Length); k++)
                    if (IsBodyMaterial(mats[k], body)) parts.Add((mesh, k, mtx, r == main, r.name + "/" + k));
            }

            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (var part in parts)
            {
                var verts = part.mesh.vertices;
                foreach (int idx in part.mesh.GetTriangles(part.sub))
                {
                    float y = part.m.MultiplyPoint3x4(verts[idx]).y;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            if (!(maxY > minY)) { Debug.LogWarning("[LR2] B219 wear: the body mesh is empty"); return null; }
            float unit = maxY - minY > 10f ? 0.01f : 1f;   // a mesh in centimetres
            var b = new WearBake { n = WearBakeSize, minY = minY * unit, stature = (maxY - minY) * unit };
            int n = b.n;
            b.pos = new Vector3[n * n];
            b.nrm = new Vector3[n * n];
            b.has = new bool[n * n];

            // joints: a bone's bind-pose position in the mesh is the inverse of its bind pose
            var bones = main.bones;
            var bind = main.sharedMesh.bindposes;
            for (int i = 0; i < Mathf.Min(bones.Length, bind.Length); i++)
            {
                if (bones[i] == null) continue;
                string nm = bones[i].name;
                nm = nm.Substring(nm.LastIndexOf(':') + 1);
                Vector3 jp = bind[i].inverse.GetPosition() * unit;
                switch (nm)
                {
                    case "LeftLeg": case "RightLeg": b.knees.Add(jp); b.joints++; break;
                    case "LeftForeArm": case "RightForeArm": b.elbows.Add(jp); b.joints++; break;
                    case "LeftHand": case "RightHand": b.wrists.Add(jp); b.joints++; break;
                    case "LeftToeBase": case "RightToeBase": b.toes.Add(jp); b.joints++; break;
                    case "LeftFoot": case "RightFoot": b.feet.Add(jp); b.joints++; break;
                    case "Hips": b.hips = jp; b.hasHips = true; b.joints++; break;
                    case "Neck": b.neck = jp; b.hasNeck = true; b.joints++; break;
                }
            }
            if (b.toes.Count > 0 && b.feet.Count > 0)
            {
                Vector3 d = Vector3.zero;
                foreach (var t in b.toes) d += t;
                d /= b.toes.Count;
                Vector3 f = Vector3.zero;
                foreach (var t in b.feet) f += t;
                d -= f / b.feet.Count;
                d.y = 0f;
                if (d.sqrMagnitude > 1e-6f) b.fwd = d.normalized;
            }

            // draw every triangle into the UV square
            // the body first: a smaller part that shares its UVs (a collar on the head renderer) only fills what the body leaves empty
            parts.Sort((p1, p2) => p2.primary.CompareTo(p1.primary));
            foreach (var part in parts)
            {
                int partTexels = 0, partShared = 0, partTris = 0;
                float pyMin = float.MaxValue, pyMax = float.MinValue;
                var verts = part.mesh.vertices;
                var norms = part.mesh.normals;
                var uvs = part.mesh.uv;
                if (uvs == null || uvs.Length != verts.Length) continue;
                bool hasN = norms != null && norms.Length == verts.Length;
                var tris = part.mesh.GetTriangles(part.sub);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int ia = tris[t], ib = tris[t + 1], ic = tris[t + 2];
                    Vector2 a = uvs[ia] * n - new Vector2(0.5f, 0.5f), bb = uvs[ib] * n - new Vector2(0.5f, 0.5f), c = uvs[ic] * n - new Vector2(0.5f, 0.5f);
                    float area = (bb.x - a.x) * (c.y - a.y) - (bb.y - a.y) * (c.x - a.x);
                    if (Mathf.Abs(area) < 1e-9f) continue;
                    b.triangles++;
                    partTris++;
                    Vector3 pa = part.m.MultiplyPoint3x4(verts[ia]) * unit, pb = part.m.MultiplyPoint3x4(verts[ib]) * unit, pc = part.m.MultiplyPoint3x4(verts[ic]) * unit;
                    pyMin = Mathf.Min(pyMin, Mathf.Min(pa.y, Mathf.Min(pb.y, pc.y)));
                    pyMax = Mathf.Max(pyMax, Mathf.Max(pa.y, Mathf.Max(pb.y, pc.y)));
                    Vector3 na = hasN ? part.m.MultiplyVector(norms[ia]).normalized : Vector3.up;
                    Vector3 nb = hasN ? part.m.MultiplyVector(norms[ib]).normalized : Vector3.up;
                    Vector3 nc = hasN ? part.m.MultiplyVector(norms[ic]).normalized : Vector3.up;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(bb.x, c.x))));
                    int x1 = Mathf.Min(n - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(bb.x, c.x))));
                    int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(bb.y, c.y))));
                    int y1 = Mathf.Min(n - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(bb.y, c.y))));
                    float inv = 1f / area;
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float w0 = ((bb.x - x) * (c.y - y) - (bb.y - y) * (c.x - x)) * inv;
                            float w1 = ((c.x - x) * (a.y - y) - (c.y - y) * (a.x - x)) * inv;
                            float w2 = 1f - w0 - w1;
                            if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f) continue;
                            int i = y * n + x;
                            if (!part.primary && b.has[i]) { partShared++; continue; }
                            b.pos[i] = pa * w0 + pb * w1 + pc * w2;
                            b.nrm[i] = (na * w0 + nb * w1 + nc * w2).normalized;
                            b.has[i] = true;
                            partTexels++;
                        }
                }
                Debug.Log($"[LR2] B219 wear bake part {part.label}{(part.primary ? " (body)" : "")}: {partTris} triangles, {partTexels} texels, " +
                          $"{partShared} left to the body, height {pyMin - b.minY:F2}..{pyMax - b.minY:F2} m");
            }
            int filled = 0;
            for (int i = 0; i < n * n; i++) if (b.has[i]) filled++;
            b.filled = filled / (float)(n * n);

            // grow every island a few texels into the gutter, so the enlarged picture never samples an empty texel at an island's edge
            var nextHas = new bool[n * n];
            for (int pass = 0; pass < 6; pass++)
            {
                System.Array.Copy(b.has, nextHas, n * n);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        int i = y * n + x;
                        if (b.has[i]) continue;
                        Vector3 sp = Vector3.zero, sn = Vector3.zero;
                        int cnt = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int xx = x + dx, yy = y + dy;
                                if (xx < 0 || yy < 0 || xx >= n || yy >= n) continue;
                                int j = yy * n + xx;
                                if (!b.has[j]) continue;
                                sp += b.pos[j]; sn += b.nrm[j]; cnt++;
                            }
                        if (cnt == 0) continue;
                        b.pos[i] = sp / cnt;
                        b.nrm[i] = sn.normalized;
                        nextHas[i] = true;
                    }
                System.Array.Copy(nextHas, b.has, n * n);
            }
            Debug.Log($"[LR2] B219 wear bake: {parts.Count} body parts, {b.triangles} triangles, {b.filled * 100f:F1} % of the UV square, " +
                      $"stature {b.stature:F2} m, {b.joints} joints, forward {b.fwd}");
            _wearBake = b;
            return b;
        }

        // ---------- noise on the body (3D, so a patch runs on across a UV seam) ----------

        private static float WearHash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791) ^ (uint)(seed * 668265263);
                h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15; h *= 0x27d4eb2du; h ^= h >> 16;
                return (h & 0xffffff) / 16777215f;
            }
        }

        private static float WearValue3(float x, float y, float z, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y), zi = Mathf.FloorToInt(z);
            float tx = x - xi, ty = y - yi, tz = z - zi;
            tx = tx * tx * (3f - 2f * tx); ty = ty * ty * (3f - 2f * ty); tz = tz * tz * (3f - 2f * tz);
            float c000 = WearHash(xi, yi, zi, seed), c100 = WearHash(xi + 1, yi, zi, seed);
            float c010 = WearHash(xi, yi + 1, zi, seed), c110 = WearHash(xi + 1, yi + 1, zi, seed);
            float c001 = WearHash(xi, yi, zi + 1, seed), c101 = WearHash(xi + 1, yi, zi + 1, seed);
            float c011 = WearHash(xi, yi + 1, zi + 1, seed), c111 = WearHash(xi + 1, yi + 1, zi + 1, seed);
            float x00 = c000 + (c100 - c000) * tx, x10 = c010 + (c110 - c010) * tx, x01 = c001 + (c101 - c001) * tx, x11 = c011 + (c111 - c011) * tx;
            float y0 = x00 + (x10 - x00) * ty, y1 = x01 + (x11 - x01) * ty;
            return y0 + (y1 - y0) * tz;
        }

        /// <summary>Three octaves of value noise at <paramref name="freq"/> cycles a metre, 0..1 (mean 0.5).</summary>
        private static float WearFbm(Vector3 p, float freq, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int o = 0; o < 3; o++)
            {
                sum += WearValue3(p.x * freq + 17.1f * o, p.y * freq + 3.7f * o, p.z * freq + 11.3f * o, seed + o * 101) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2.07f;
            }
            return sum / norm;
        }

        private static float WearSmooth(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static float NearestDistance(List<Vector3> pts, Vector3 p)
        {
            float best = 99f;
            foreach (var q in pts) best = Mathf.Min(best, (p - q).magnitude);
            return best;
        }

        private static float SegmentDistance(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return (p - (a + ab * t)).magnitude;
        }

        /// <summary>The wear of one uniform: amounts per texel of a 2048 square (0..255), drawn into the 8K colour and into the mask map.</summary>
        private sealed class UniformWear
        {
            public int f = WearFieldSize;
            public byte[] dust, mud, rub, grime, fade, soot, cav, blood, region;
            public bool[] cloth;   // bake size: dyed cloth in the source picture (blood soaks into cloth, not into buckles)

            bool ClothAround(int i)
            {
                int n = bake.n, x = i % n, y = i / n;
                if (x < 6 || y < 6 || x >= n - 6 || y >= n - 6) return false;
                return cloth[i] && cloth[i - 6] && cloth[i + 6] && cloth[i - 6 * n] && cloth[i + 6 * n];
            }
            public Color dustCol, mudCol, grimeTint, sootCol;
            public int seed;
            public bool hostile;
            public WearBake bake;
            public int clusters;

            static float Lum(Color c) => c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;

            float Field(byte[] a, float fx, float fy)
            {
                int x0 = (int)fx, y0 = (int)fy;
                if (x0 >= f - 1) x0 = f - 2;
                if (y0 >= f - 1) y0 = f - 2;
                float tx = Mathf.Clamp01(fx - x0), ty = Mathf.Clamp01(fy - y0);
                int i = y0 * f + x0;
                float a0 = a[i] + (a[i + 1] - a[i]) * tx;
                float a1 = a[i + f] + (a[i + f + 1] - a[i + f]) * tx;
                return (a0 + (a1 - a0) * ty) * (1f / 255f);
            }

            static float Hash2(int x, int y, int s) => WearHash(x, y, 0, s);

            /// <summary>The wear on one texel of the 8K picture (x, y bottom-up), after the dye.</summary>
            /// <param name="clothW">How much of the texel is dyed cloth (the dye's own blend), so the wear's strength runs smoothly into the straps.</param>
            public Color32 Apply(Color32 c32, int x, int y, int w, byte reg, float clothW = 1f)
            {
                float scale = f / (float)w;
                float fx = Mathf.Max(0f, (x + 0.5f) * scale - 0.5f), fy = Mathf.Max(0f, (y + 0.5f) * scale - 0.5f);
                int ratio = Mathf.Max(1, w / f);
                if (x % ratio == ratio / 2 && y % ratio == ratio / 2) region[Mathf.Min(f - 1, y / ratio) * f + Mathf.Min(f - 1, x / ratio)] = reg;
                float kDust = Field(dust, fx, fy), kMud = Field(mud, fx, fy), kRub = Field(rub, fx, fy);
                float kGrime = Field(grime, fx, fy), kFade = Field(fade, fx, fy), kSoot = Field(soot, fx, fy);
                if (kDust + kMud + kRub + kGrime + kFade + kSoot < 0.004f) return c32;

                Color c = c32;
                float team = reg == RegionPlacard ? 0.4f : 1f;   // the IFF patches stay readable
                float l = Lum(c);
                // fibre grain: the wear breaks up at the size of a few threads
                float grain = 0.72f + 0.56f * Hash2(x >> 1, y >> 1, seed);

                // sun fading: lighter, greyer
                // pale desert cloth only looks cleaner when it fades further: it fades less
                float maxFade = reg == RegionCloth ? Mathf.Lerp(0.05f, hostile ? 0.08f : 0.22f, clothW) : reg == RegionVest ? 0.10f : 0.05f;
                float a = kFade * maxFade * team;
                if (a > 0f)
                {
                    Color faded = Color.Lerp(c, new Color(l, l, l), 0.45f) * 1.10f + new Color(0.015f, 0.015f, 0.012f);
                    c = Color.Lerp(c, faded, a);
                }
                // rubbing: the dye wears off the raised fibres, the fabric goes lighter and greyer; leather and Cordura scuff lighter too
                float maxRub = reg == RegionCloth ? Mathf.Lerp(0.40f, 0.65f, clothW) : reg == RegionVest ? 0.45f : 0.40f;
                a = Mathf.Clamp01(kRub * grain) * maxRub * team;
                if (a > 0f)
                {
                    float lr = Lum(c);
                    Color rubbed = Color.Lerp(c, new Color(lr, lr, lr), 0.55f) * 1.28f + new Color(0.03f, 0.03f, 0.026f);
                    c = Color.Lerp(c, rubbed, a);
                }
                // dust and dried mud keep the fold shading of the cloth underneath
                float shade = Mathf.Clamp(0.58f + 1.25f * l, 0.62f, 1.18f);
                a = Mathf.Clamp01(kDust * (0.80f + 0.4f * grain)) * 0.62f * team;
                if (a > 0f) c = Color.Lerp(c, dustCol * shade, a);
                a = Mathf.Clamp01(kMud * (0.85f + 0.3f * grain)) * (reg == RegionGear ? 0.50f : 0.68f) * team;
                if (a > 0f) c = Color.Lerp(c, mudCol * shade, a);
                // splash specks: small dried drops of mud, thicker near the ground
                if (kMud > 0.08f)
                {
                    int cx = x / 7, cy = y / 7;
                    float hc = Hash2(cx, cy, seed + 5);
                    if (hc < kMud * 0.42f)
                    {
                        float ox = cx * 7 + 1.5f + 4f * Hash2(cx, cy, seed + 6), oy = cy * 7 + 1.5f + 4f * Hash2(cx, cy, seed + 7);
                        float rad = 0.9f + 1.9f * Hash2(cx, cy, seed + 8);
                        float d = Mathf.Sqrt((x - ox) * (x - ox) + (y - oy) * (y - oy));
                        float speck = 1f - WearSmooth(rad - 0.6f, rad + 0.6f, d);
                        if (speck > 0f) c = Color.Lerp(c, mudCol * 0.82f, speck * 0.85f * team);
                    }
                }
                // grime: oily dark dirt in the folds, at the cuffs and the collar
                a = Mathf.Clamp01(kGrime * (0.75f + 0.5f * grain)) * 0.60f * team;
                if (a > 0f) c = Color.Lerp(c, new Color(c.r * grimeTint.r, c.g * grimeTint.g, c.b * grimeTint.b), a);
                // soot from the gun: warm near-black, soft edged
                a = kSoot * 0.55f * team;
                if (a > 0f) c = Color.Lerp(c, sootCol * Mathf.Clamp(0.8f + l, 0.8f, 1.3f), a);

                c.a = c32.a / 255f;
                return c;
            }

            /// <summary>Dried blood: a few spatter groups on the front of a thigh, a forearm and the lower chest, and a hand wiped on a thigh.</summary>
            public void DrawBlood(Color32[] px, int w, int h)
            {
                var b = bake;
                int n = b.n;
                var thigh = new List<int>();
                var forearm = new List<int>();
                var chest = new List<int>();
                for (int i = 0; i < n * n; i += 3)
                {
                    if (!b.has[i] || !ClothAround(i)) continue;
                    var p = b.pos[i];
                    float hn = (p.y - b.minY) / b.stature;
                    float front = Vector3.Dot(b.nrm[i], b.fwd);
                    if (front > 0.6f && hn > 0.30f && hn < 0.46f) thigh.Add(i);
                    if (front > 0.6f && hn > 0.56f && hn < 0.64f) chest.Add(i);
                    if (b.elbows.Count == 2 && b.wrists.Count == 2)
                    {
                        float d = Mathf.Min(SegmentDistance(p, b.elbows[0], b.wrists[0]), SegmentDistance(p, b.elbows[1], b.wrists[1]));
                        if (d < 0.07f && b.nrm[i].y > 0.2f) forearm.Add(i);
                    }
                }
                var picks = new List<(int texel, float size)>();
                void Pick(List<int> list, int salt, float size)
                {
                    if (list.Count == 0) return;
                    int k = Mathf.Min(list.Count - 1, (int)(WearHash(salt, seed, 3, 9) * list.Count));
                    picks.Add((list[k], size));
                }
                Pick(thigh, 1, 1f);
                Pick(forearm, 2, 0.7f);
                Pick(chest, 3, 0.8f);
                if (hostile) Pick(thigh, 4, 0.6f);

                Color oldBlood = new Color(0.20f, 0.10f, 0.065f);   // days old, red-brown (toward #3E2418 once it sits on the cloth)
                Color newer = new Color(0.29f, 0.06f, 0.045f);      // hours old, dark red
                int salt2 = 0;
                foreach (var (texel, size) in picks)
                {
                    salt2++;
                    int bx = texel % n, by = texel / n;
                    Vector3 p0 = b.pos[texel];
                    // metres per UV unit here, and the direction of "down" in the UV square (the gradient of height)
                    int bxr = Mathf.Min(n - 1, bx + 1), byu = Mathf.Min(n - 1, by + 1);
                    float mPerU = Mathf.Max(0.05f, (b.pos[by * n + bxr] - p0).magnitude * n);
                    float mPerV = Mathf.Max(0.05f, (b.pos[byu * n + bx] - p0).magnitude * n);
                    Vector2 grad = new Vector2(b.pos[by * n + bxr].y - p0.y, b.pos[byu * n + bx].y - p0.y);
                    Vector2 down = DownInMetres(grad, mPerU, mPerV);
                    Vector2 c0 = new Vector2((bx + 0.5f) / n, (by + 0.5f) / n);
                    Color tone = Color.Lerp(oldBlood, newer, WearHash(salt2, seed, 1, 4) * 0.6f);
                    int drops = 10 + (int)(WearHash(salt2, seed, 2, 4) * 14f);
                    Vector2 flight = new Vector2(WearHash(salt2, seed, 5, 4) - 0.5f, WearHash(salt2, seed, 6, 4) - 0.5f).normalized;
                    for (int d = 0; d < drops; d++)
                    {
                        float hr = WearHash(salt2, d, seed, 11), ha = WearHash(salt2, d, seed, 12), hs = WearHash(salt2, d, seed, 13);
                        // spread about 6 cm, most drops near the middle; the spray leans the way the blood flew
                        float dist = 0.06f * size * hr * hr;
                        float ang = ha * Mathf.PI * 2f;
                        Vector2 offM = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist + flight * dist * 0.6f;
                        float radiusM = (0.0004f + 0.0024f * hs * hs * hs) * size * (1.2f - hr * 0.6f);   // many fine drops, few large
                        // impact angle 25..90 degrees: width over length is its sine
                        float impact = Mathf.Lerp(25f, 90f, WearHash(salt2, d, seed, 14)) * Mathf.Deg2Rad;
                        float stretch = 1f / Mathf.Sin(impact);
                        Vector2 axis = offM.sqrMagnitude > 1e-10f ? offM.normalized : flight;
                        Vector2 cu = c0 + new Vector2(offM.x / mPerU, offM.y / mPerV);
                        float runM = radiusM > 0.0016f ? (0.006f + 0.02f * WearHash(salt2, d, seed, 15)) * size : 0f;   // big drops run down
                        StampDrop(px, w, h, cu, axis, radiusM, radiusM * stretch, mPerU, mPerV, tone, p0, 0.12f);
                        if (runM > 0f) StampRun(px, w, h, cu, down, radiusM * 0.55f, runM, mPerU, mPerV, tone, p0, 0.14f);
                    }
                    clusters++;
                }
                // a hand wiped on the front of a thigh: four soft streaks, dry-brushed by the weave
                if (thigh.Count > 0)
                {
                    int k = Mathf.Min(thigh.Count - 1, (int)(WearHash(77, seed, 3, 9) * thigh.Count));
                    int texel = thigh[k];
                    int bx = texel % n, by = texel / n;
                    Vector3 p0 = b.pos[texel];
                    int bxr = Mathf.Min(n - 1, bx + 1), byu = Mathf.Min(n - 1, by + 1);
                    float mPerU = Mathf.Max(0.05f, (b.pos[by * n + bxr] - p0).magnitude * n);
                    float mPerV = Mathf.Max(0.05f, (b.pos[byu * n + bx] - p0).magnitude * n);
                    Vector2 grad = new Vector2(b.pos[by * n + bxr].y - p0.y, b.pos[byu * n + bx].y - p0.y);
                    Vector2 down = DownInMetres(grad, mPerU, mPerV);
                    Vector2 side = new Vector2(-down.y, down.x);
                    Vector2 c0 = new Vector2((bx + 0.5f) / n, (by + 0.5f) / n);
                    Vector2 dir = (down + side * 0.35f).normalized;
                    for (int s = 0; s < 4; s++)
                    {
                        Vector2 offM = side * (s - 1.5f) * 0.019f;
                        Vector2 start = c0 + new Vector2(offM.x / mPerU, offM.y / mPerV);
                        StampRun(px, w, h, start, dir, 0.0062f, 0.11f + 0.02f * WearHash(s, seed, 8, 8), mPerU, mPerV, oldBlood, p0, 0.22f, 0.38f, true);
                    }
                }
            }

            /// <summary>Steepest descent on the cloth in metres along u and v (grad: height change per texel step in u and v), so a run goes straight down even on a stretched UV island.</summary>
            static Vector2 DownInMetres(Vector2 grad, float mPerU, float mPerV)
            {
                Vector2 d = new Vector2(-grad.x / mPerU, -grad.y / mPerV);
                return d.sqrMagnitude > 1e-16f ? d.normalized : new Vector2(0f, -1f);
            }

            bool OnSameSpot(float u, float v, Vector3 p0, float within)
            {
                return bake.Nearest(u, v, out var p) && (p - p0).sqrMagnitude < within * within;
            }

            void Blend(Color32[] px, int w, int i, Color tone, float a, int fx, int fy)
            {
                Color c = px[i];
                float l = Lum(c);
                // blood soaks into the cloth: the folds still show through
                Color b = tone * Mathf.Clamp(0.75f + 0.9f * l, 0.75f, 1.25f);
                Color o = Color.Lerp(c, b, a);
                o.a = c.a;
                px[i] = o;
                int fi = Mathf.Clamp(fy, 0, f - 1) * f + Mathf.Clamp(fx, 0, f - 1);
                byte bv = (byte)Mathf.Clamp(a * 255f, 0f, 255f);
                if (bv > blood[fi]) blood[fi] = bv;
            }

            void StampDrop(Color32[] px, int w, int h, Vector2 cu, Vector2 axis, float rMinor, float rMajor, float mPerU, float mPerV, Color tone, Vector3 p0, float within)
            {
                float ru = rMajor / mPerU * w, rv = rMajor / mPerV * h;
                int cx = (int)(cu.x * w), cy = (int)(cu.y * h);
                int ex = Mathf.CeilToInt(ru) + 2, ey = Mathf.CeilToInt(rv) + 2;
                for (int y = cy - ey; y <= cy + ey; y++)
                {
                    if (y < 0 || y >= h) continue;
                    for (int x = cx - ex; x <= cx + ex; x++)
                    {
                        if (x < 0 || x >= w) continue;
                        float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                        // the texel's offset in metres, split along and across the flight
                        Vector2 dm = new Vector2((u - cu.x) * mPerU, (v - cu.y) * mPerV);
                        float along = Vector2.Dot(dm, axis), across = Vector2.Dot(dm, new Vector2(-axis.y, axis.x));
                        float e = Mathf.Sqrt((along / rMajor) * (along / rMajor) + (across / rMinor) * (across / rMinor));
                        // the weave wicks the edge unevenly
                        e *= 1f + 0.24f * (Hash2(x >> 1, y >> 1, seed + 31) - 0.5f) + 0.14f * (Hash2(x / 5, y / 5, seed + 33) - 0.5f);
                        if (e > 1.45f) continue;
                        if (!OnSameSpot(u, v, p0, within)) continue;
                        float texel = Mathf.Max(1f / (rMinor / mPerU * w), 0.15f);
                        float cover = (1f - WearSmooth(1f - texel, 1f + texel, e)) * (0.72f + 0.28f * Hash2(x / 3, y / 3, seed + 35));
                        // a dried drop is darker at its rim (the solids gather at the edge as it dries)
                        float rim = WearSmooth(0.65f, 0.95f, e) * (1f - WearSmooth(0.95f, 1.1f, e));
                        Color t = tone * (1f - 0.25f * rim);
                        if (cover > 0.01f) Blend(px, w, y * w + x, t, cover * 0.82f, x * f / w, y * f / h);
                        else if (e > 1f)
                        {
                            // the serum spreads further than the cells: a faint brownish ring round the drop
                            float halo = 0.14f * (1f - WearSmooth(1.0f, 1.42f, e));
                            if (halo > 0.01f) Blend(px, w, y * w + x, new Color(0.36f, 0.24f, 0.15f), halo, x * f / w, y * f / h);
                        }
                    }
                }
            }

            void StampRun(Color32[] px, int w, int h, Vector2 start, Vector2 dir, float halfWidthM, float lengthM, float mPerU, float mPerV, Color tone, Vector3 p0, float within, float alpha = 0.85f, bool dry = false)
            {
                int steps = Mathf.Max(2, Mathf.CeilToInt(lengthM / Mathf.Max(0.0004f, halfWidthM * 0.5f)));
                var drawn = new HashSet<int>();
                for (int s = 0; s <= steps; s++)
                {
                    float t = s / (float)steps;
                    float hw = halfWidthM * (dry ? (1f - 0.35f * t) : (1f - 0.65f * t)) + (dry ? 0f : 0.0007f * WearSmooth(0.85f, 1f, t));   // a run thins and ends in a bead
                    Vector2 cm = dir * (lengthM * t);
                    Vector2 cu = start + new Vector2(cm.x / mPerU, cm.y / mPerV);
                    float ru = hw / mPerU * w, rv = hw / mPerV * h;
                    int cx = (int)(cu.x * w), cy = (int)(cu.y * h);
                    int ex = Mathf.CeilToInt(ru) + 1, ey = Mathf.CeilToInt(rv) + 1;
                    for (int y = cy - ey; y <= cy + ey; y++)
                    {
                        if (y < 0 || y >= h) continue;
                        for (int x = cx - ex; x <= cx + ex; x++)
                        {
                            if (x < 0 || x >= w) continue;
                            int i = y * w + x;
                            if (drawn.Contains(i)) continue;
                            float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                            Vector2 dm = new Vector2((u - cu.x) * mPerU, (v - cu.y) * mPerV);
                            float e = dm.magnitude / Mathf.Max(1e-5f, hw);
                            if (e > 1.1f) continue;
                            if (!OnSameSpot(u, v, p0, within)) continue;
                            drawn.Add(i);
                            float a = (1f - WearSmooth(0.75f, 1.05f, e)) * alpha;
                            if (dry) a *= WearSmooth(0.30f, 0.62f, Hash2(x / 3, y / 3, seed + 21)) * (1f - 0.6f * t);
                            if (a > 0.01f) Blend(px, w, i, tone, a, x * f / w, y * f / h);
                        }
                    }
                }
            }

            /// <summary>The mask map (HDRP Lit: R metallic, G occlusion, B detail mask, A smoothness), 2048 square, linear.</summary>
            public Texture2D SaveMask(string path)
            {
                var px = new Color32[f * f];
                for (int i = 0; i < f * f; i++)
                {
                    byte reg = region[i];
                    float s = reg == RegionGear ? 0.36f : reg == RegionVest ? 0.30f : reg == RegionPlacard ? 0.26f : 0.27f;
                    float kd = dust[i] / 255f, km = mud[i] / 255f, kr = rub[i] / 255f, kg = grime[i] / 255f, ks = soot[i] / 255f, kb = blood[i] / 255f;
                    s = Mathf.Lerp(s, 0.12f, kd * 0.8f);
                    s = Mathf.Lerp(s, 0.17f, km * 0.85f);
                    s = Mathf.Lerp(s, 0.19f, kr * 0.7f);
                    s = Mathf.Lerp(s, 0.38f, kg * 0.45f);
                    s = Mathf.Lerp(s, 0.16f, ks * 0.7f);
                    s = Mathf.Lerp(s, 0.42f, kb);
                    float ao = 1f - 0.25f * (cav[i] / 255f);
                    float detail = reg == RegionGear ? 0.25f : reg == RegionVest ? 0.85f : reg == RegionPlacard ? 0.6f : 1f;
                    detail *= 1f - 0.55f * km - 0.25f * kd - 0.5f * kb;
                    px[i] = new Color32(0, (byte)(ao * 255f + 0.5f), (byte)(Mathf.Clamp01(detail) * 255f + 0.5f), (byte)(Mathf.Clamp01(s) * 255f + 0.5f));
                }
                return SaveDataTexture(px, f, path);
            }
        }

        private static Texture2D SaveDataTexture(Color32[] px, int size, string path)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(path) is TextureImporter imp)
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = false;              // data, not colour
                imp.alphaIsTransparency = false;
                imp.mipmapEnabled = true;
                imp.streamingMipmaps = true;
                imp.maxTextureSize = size;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>The wear amounts of one uniform. Null when the body cannot be baked or <c>-lr2NoWear</c> is on.</summary>
        private static UniformWear PrepareUniformWear(Material body, Texture src, bool hostile)
        {
            if (UniformWearOff) { Debug.Log("[LR2] B219 wear: off (-lr2NoWear)"); return null; }
            var b = BakeSwatBody(body);
            if (b == null) return null;
            int f = WearFieldSize, n = b.n;
            var w = new UniformWear
            {
                bake = b,
                hostile = hostile,
                seed = hostile ? 7331 : 1219,
                // arid dust about 10YR 7/3 (#C2AA88), dried mud about 10YR 4/2 (#6E5E4C); a desert fighter carries paler dust
                dustCol = hostile ? new Color(0.78f, 0.69f, 0.55f) : new Color(0.70f, 0.63f, 0.51f),
                mudCol = hostile ? new Color(0.47f, 0.40f, 0.31f) : new Color(0.40f, 0.34f, 0.27f),
                grimeTint = new Color(0.62f, 0.58f, 0.52f),
                sootCol = new Color(0.118f, 0.106f, 0.098f),
            };
            w.dust = new byte[f * f]; w.mud = new byte[f * f]; w.rub = new byte[f * f]; w.grime = new byte[f * f];
            w.fade = new byte[f * f]; w.soot = new byte[f * f]; w.cav = new byte[f * f]; w.blood = new byte[f * f];
            w.region = new byte[f * f];
            w.cloth = new bool[n * n];
            for (int i = 0; i < f * f; i++) w.region[i] = RegionCloth;

            // folds and seams from the source picture: a crease is darker than its surroundings, a seam is a sharp change
            var lum = new float[n * n];
            var srcCopy = ReadableCopy(src, n);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    Color c = srcCopy.GetPixelBilinear((x + 0.5f) / n, (y + 0.5f) / n);
                    lum[y * n + x] = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
                    // the same test as the dye: blue in the SWAT picture is the cloth
                    w.cloth[y * n + x] = c.b - Mathf.Max(c.r, c.g) > 0.02f || (c.b - c.r > 0.03f && c.b >= c.g - 0.008f);
                }
            Object.DestroyImmediate(srcCopy);
            var blur = BoxBlur(BoxBlur(lum, n, 5), n, 5);
            var cav = new float[n * n];
            var edge = new float[n * n];
            for (int y = 1; y < n - 1; y++)
                for (int x = 1; x < n - 1; x++)
                {
                    int i = y * n + x;
                    float pu = (x + 0.5f) / n, pv = (y + 0.5f) / n;
                    bool placard = (pu >= 0.745f && pu <= 0.803f && pv >= 0.610f && pv <= 0.786f) || (pu >= 0.478f && pu <= 0.534f && pv >= 0.650f && pv <= 0.722f);
                    if (placard) continue;   // the erased SWAT stencil must not come back through the folds
                    cav[i] = Mathf.Clamp01((blur[i] - lum[i]) * 4f - 0.04f);
                    float gx = lum[i + 1] - lum[i - 1], gy = lum[i + n] - lum[i - n];
                    edge[i] = Mathf.Clamp01(Mathf.Sqrt(gx * gx + gy * gy) * 3.5f - 0.05f);
                }

            float S = b.stature;
            bool forearms = b.elbows.Count == 2 && b.wrists.Count == 2;
            double sumDust = 0, sumRub = 0, sumMud = 0;
            for (int fy = 0; fy < f; fy++)
            {
                float v = (fy + 0.5f) / f;
                for (int fx = 0; fx < f; fx++)
                {
                    float u = (fx + 0.5f) / f;
                    int i = fy * f + fx;
                    // folds and seams, bilinear from the 1024 maps
                    float sx = u * n - 0.5f, sy = v * n - 0.5f;
                    int x0 = Mathf.Clamp((int)sx, 0, n - 2), y0 = Mathf.Clamp((int)sy, 0, n - 2);
                    float tx = Mathf.Clamp01(sx - x0), ty = Mathf.Clamp01(sy - y0);
                    int j = y0 * n + x0;
                    float kCav = Mathf.Lerp(Mathf.Lerp(cav[j], cav[j + 1], tx), Mathf.Lerp(cav[j + n], cav[j + n + 1], tx), ty);
                    float kEdge = Mathf.Lerp(Mathf.Lerp(edge[j], edge[j + 1], tx), Mathf.Lerp(edge[j + n], edge[j + n + 1], tx), ty);
                    w.cav[i] = (byte)(kCav * 255f);
                    if (!b.Sample(u, v, out var p, out var nr)) continue;

                    float h = p.y - b.minY;
                    float front = Vector3.Dot(nr, b.fwd);
                    float up = nr.y;
                    float g1 = WearFbm(p, 7f, w.seed + 1);     // patches about 14 cm
                    float g2 = WearFbm(p, 23f, w.seed + 2);    // about 4 cm
                    float g3 = WearFbm(p, 3f, w.seed + 3);     // about 30 cm
                    float uneven = WearSmooth(0.36f, 0.64f, g1 * 0.7f + g2 * 0.3f);

                    // ground: mud splash low on the boots and shins, fine dust higher up
                    float splash = Mathf.Exp(-h / 0.13f);
                    float rise = Mathf.Exp(-h / 0.45f);
                    float mud = Mathf.Clamp01(splash * 1.25f * WearSmooth(0.40f, 0.68f, g1 * 0.6f + g2 * 0.4f));
                    float dust = Mathf.Clamp01(rise * (0.20f + 0.70f * WearSmooth(0.30f, 0.70f, g2 * 0.6f + g3 * 0.4f)));
                    // settling dust: what falls out of the air lands on the faces that look up (flux times the cosine to vertical),
                    // and a thin film of it covers everything
                    dust = Mathf.Clamp01(dust + 0.10f + 0.32f * Mathf.Max(0f, up) * WearSmooth(0.35f, 0.65f, g3 * 0.5f + g1 * 0.5f));

                    // contact: kneeling, prone on the elbows, sitting, crawling on the front, the toes of the boots
                    float knee = b.knees.Count > 0 ? Mathf.Exp(-Sq(NearestDistance(b.knees, p) / 0.075f)) * Mathf.Clamp01(0.35f + front) : 0f;
                    float elbow = b.elbows.Count > 0 ? Mathf.Exp(-Sq(NearestDistance(b.elbows, p) / 0.06f)) : 0f;
                    float seat = b.hasHips ? Mathf.Clamp01(-front) * Mathf.Exp(-Sq((p.y - b.hips.y + 0.10f) / 0.09f)) * Mathf.Exp(-Sq((p.x - b.hips.x) / 0.17f)) : 0f;
                    float cuff = b.wrists.Count > 0 ? Mathf.Exp(-Sq(NearestDistance(b.wrists, p) / 0.055f)) : 0f;
                    float collar = b.hasNeck ? Mathf.Exp(-Sq((p - b.neck).magnitude / 0.08f)) : 0f;
                    float toe = b.toes.Count > 0 ? Mathf.Exp(-Sq(NearestDistance(b.toes, p) / 0.06f)) * Mathf.Clamp01(front + 0.3f) : 0f;
                    float hn = h / S;
                    float crawl = Mathf.Clamp01(front) * WearSmooth(0.28f, 0.40f, hn) * (1f - WearSmooth(0.66f, 0.76f, hn)) * WearSmooth(0.45f, 0.75f, g1);

                    float rub = Mathf.Clamp01(knee * 0.95f + elbow * 0.80f + seat * 0.55f + cuff * 0.45f + toe * 0.70f + kEdge * 0.30f * uneven);
                    rub = Mathf.Clamp01(rub * (0.55f + 0.9f * WearSmooth(0.25f, 0.75f, g2)));   // clamped: a byte cast of more than 1 wraps
                    dust = Mathf.Clamp01(dust + knee * 0.55f * uneven + elbow * 0.40f * uneven + crawl * 0.40f + seat * 0.30f);
                    mud = Mathf.Clamp01(mud + knee * 0.35f * WearSmooth(0.45f, 0.70f, g2));
                    // smudges: dirty hands wipe on the front of the thighs and the chest, sweat and dirt darken the cloth in patches
                    float wipe = Mathf.Clamp01(front) * WearSmooth(0.33f, 0.40f, hn) * (1f - WearSmooth(0.50f, 0.56f, hn));
                    float smudge = WearSmooth(0.54f, 0.72f, WearFbm(p, 5f, w.seed + 9)) * (0.45f + 0.55f * Mathf.Clamp01(front + 0.3f));
                    float grime = Mathf.Clamp01(kCav * 0.85f + cuff * 0.55f + collar * 0.50f + knee * 0.25f
                                                + smudge * 0.55f + wipe * 0.45f * WearSmooth(0.40f, 0.65f, g2));
                    // sun: the dose follows the cosine to the sky; the cloth also fades unevenly from washing
                    float fade = Mathf.Clamp01((0.30f + 0.70f * Mathf.Max(0f, up)) * (0.55f + 0.45f * g3));
                    // soot from the gun on the forearms and the front of the chest, in soft patches
                    float soot = 0f;
                    if (forearms)
                    {
                        float dArm = Mathf.Min(SegmentDistance(p, b.elbows[0], b.wrists[0]), SegmentDistance(p, b.elbows[1], b.wrists[1]));
                        soot = Mathf.Exp(-Sq(dArm / 0.07f)) * WearSmooth(0.58f, 0.74f, WearFbm(p, 11f, w.seed + 7));
                    }
                    soot = Mathf.Max(soot, Mathf.Clamp01(front) * WearSmooth(0.55f, 0.66f, hn) * (1f - WearSmooth(0.70f, 0.76f, hn)) * WearSmooth(0.66f, 0.80f, WearFbm(p, 9f, w.seed + 8)) * 0.6f);

                    w.dust[i] = (byte)(dust * 255f);
                    w.mud[i] = (byte)(mud * 255f);
                    w.rub[i] = (byte)(rub * 255f);
                    w.grime[i] = (byte)(grime * 255f);
                    w.fade[i] = (byte)(fade * 255f);
                    w.soot[i] = (byte)(soot * 255f);
                    sumDust += dust; sumRub += rub; sumMud += mud;
                }
            }
            DumpWearDebug(w, hostile ? "enemy" : "allied");
            Debug.Log($"[LR2] B219 wear {(hostile ? "enemy" : "allied")}: mean dust {sumDust / (f * f):F3}, mud {sumMud / (f * f):F3}, rub {sumRub / (f * f):F3}");
            return w;
        }

        private static float Sq(float x) => x * x;

        /// <summary><c>-lr2WearDebug &lt;dir&gt;</c>: the bake (R height over stature, G facing forward, B facing up) and the wear amounts as pictures, top row first.</summary>
        private static void DumpWearDebug(UniformWear w, string side)
        {
            var args = System.Environment.GetCommandLineArgs();
            int k = System.Array.IndexOf(args, "-lr2WearDebug");
            if (k < 0 || k + 1 >= args.Length) return;
            string dir = args[k + 1];
            Directory.CreateDirectory(dir);
            var b = w.bake;
            int n = b.n, f = w.f;
            var geo = new Color32[n * n];
            for (int i = 0; i < n * n; i++)
            {
                if (!b.has[i]) { geo[i] = new Color32(0, 0, 0, 255); continue; }
                float hn = (b.pos[i].y - b.minY) / b.stature;
                float front = Vector3.Dot(b.nrm[i], b.fwd);
                geo[i] = new Color32((byte)(Mathf.Clamp01(hn) * 255f), (byte)((front * 0.5f + 0.5f) * 255f), (byte)((b.nrm[i].y * 0.5f + 0.5f) * 255f), 255);
            }
            void Save(Color32[] px, int size, string name)
            {
                var t = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
                t.SetPixels32(px);
                t.Apply();
                File.WriteAllBytes(Path.Combine(dir, name), t.EncodeToPNG());
                Object.DestroyImmediate(t);
            }
            Save(geo, n, "bake_geo.png");
            var a = new Color32[f * f];
            var c = new Color32[f * f];
            for (int i = 0; i < f * f; i++)
            {
                a[i] = new Color32(w.dust[i], w.mud[i], w.rub[i], 255);
                c[i] = new Color32(w.grime[i], w.fade[i], w.soot[i], 255);
            }
            Save(a, f, $"wear_{side}_dust_mud_rub.png");
            Save(c, f, $"wear_{side}_grime_fade_soot.png");
        }

        private static float[] BoxBlur(float[] src, int n, int r)
        {
            var tmp = new float[n * n];
            var dst = new float[n * n];
            for (int y = 0; y < n; y++)
            {
                float acc = 0f;
                int cnt = 0;
                for (int x = -r; x <= r; x++) if (x >= 0 && x < n) { acc += src[y * n + x]; cnt++; }
                for (int x = 0; x < n; x++)
                {
                    tmp[y * n + x] = acc / cnt;
                    int xo = x - r, xi = x + r + 1;
                    if (xo >= 0) { acc -= src[y * n + xo]; cnt--; }
                    if (xi < n) { acc += src[y * n + xi]; cnt++; }
                }
            }
            for (int x = 0; x < n; x++)
            {
                float acc = 0f;
                int cnt = 0;
                for (int y = -r; y <= r; y++) if (y >= 0 && y < n) { acc += tmp[y * n + x]; cnt++; }
                for (int y = 0; y < n; y++)
                {
                    dst[y * n + x] = acc / cnt;
                    int yo = y - r, yi = y + r + 1;
                    if (yo >= 0) { acc -= tmp[yo * n + x]; cnt--; }
                    if (yi < n) { acc += tmp[yi * n + x]; cnt++; }
                }
            }
            return dst;
        }

        /// <summary>Puts the mask map on a uniform or face mask material: smoothness and occlusion from the map, remapped 0..1.</summary>
        private static void UseWearMask(Material m, Texture2D mask)
        {
            if (m == null || mask == null) return;
            m.SetTexture("_MaskMap", mask);
            if (m.HasProperty("_SmoothnessRemapMin")) m.SetFloat("_SmoothnessRemapMin", 0f);
            if (m.HasProperty("_SmoothnessRemapMax")) m.SetFloat("_SmoothnessRemapMax", 1f);
            if (m.HasProperty("_AORemapMin")) m.SetFloat("_AORemapMin", 0f);
            if (m.HasProperty("_AORemapMax")) m.SetFloat("_AORemapMax", 1f);
            if (m.HasProperty("_MetallicRemapMin")) m.SetFloat("_MetallicRemapMin", 0f);
            if (m.HasProperty("_MetallicRemapMax")) m.SetFloat("_MetallicRemapMax", 1f);
            HDMaterial.ValidateMaterial(m);
        }
    }
}
