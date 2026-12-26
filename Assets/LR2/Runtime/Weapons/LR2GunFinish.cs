using System.Collections.Generic;
using LR2.Core;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// Realism, 12-26: seen from the hip the guns read as smooth plastic, and the back of the holographic sight as a flat dark
    /// slab a third of the picture wide. The baked surfaces are worn, but their grain is a few thousandths of a millimetre
    /// high and their colour changes slowly, so neither shows. For the eye only, once per source mesh or material and kept
    /// for the run: (1) a tiling picture of cast and anodised grain, uneven oil sheen, hair scratches and dust specks on
    /// copies of the gun materials; (2) thin worn strips of bare metal along sharp outer edges, ragged and broken, on the top
    /// of the gun and on what is mounted there; (3) on the holographic sight matt inner faces, rings round the screws, three
    /// rubber keys, engraved marks, scratches and dust in the corners; (4) the pistol's diamond sight marks made round.
    /// No colliders, no aim or lens points, no play numbers. Off: <c>-lr2NoGunFinish</c>.
    /// </summary>
    public static partial class LR2GunFinish
    {
        public const string OffFlag = "-lr2NoGunFinish";
        private const string PartName = "Gun Wear";
        private static bool? s_on;
        private static Texture2D s_grain;
        private static readonly Dictionary<Material, Material> s_grained = new Dictionary<Material, Material>();
        private static readonly HashSet<Material> s_mine = new HashSet<Material>();
        private static readonly Dictionary<Material, Material[]> s_paints = new Dictionary<Material, Material[]>();
        private static readonly Dictionary<Mesh, Mesh> s_wear = new Dictionary<Mesh, Mesh>();
        private static readonly Dictionary<Mesh, int[]> s_kinds = new Dictionary<Mesh, int[]>();
        private static readonly List<Renderer> s_renderers = new List<Renderer>(48);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_on = null; }

        public static void Apply(Transform gun)
        {
            if (gun == null || !(s_on ??= !Application.isBatchMode && !LR2RunFlags.HasFlag(OffFlag))) return;
            // a gun must be equipped whatever its meshes hold
            try { Dress(gun); } catch (System.Exception e) { Debug.LogWarning($"[LR2] gun finish {gun.name}: {e}"); }
        }

        private static void Dress(Transform gun)
        {
            gun.GetComponentsInChildren(true, s_renderers);
            var fa = gun.GetComponent<LR2Firearm>();
            foreach (var r in s_renderers)
            {
                if (r == null || r.name == PartName) continue;
                if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
                var mats = r.sharedMaterials;
                Material like = null;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && mats[i].name.StartsWith("M_Surf_")) { like = mats[i]; break; }
                if (like == null) continue;
                Mesh mesh = MeshOf(r);
                if (mesh == null || !mesh.isReadable) continue;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = Grained(mats[i], r, mesh, i, gun);
                    if (m != mats[i]) { mats[i] = m; changed = true; }
                }
                if (changed) r.sharedMaterials = mats;
                if (r.transform.Find(PartName) == null) AddPart(gun, r, like);
            }
            s_renderers.Clear();
            if (fa == null) return;
            // the sets the gun swaps in with another sight wear the same grain
            Known(fa.ironSightsMaterials);
            Known(fa.scopedNoIronsMaterials);
        }

        private static void Known(Material[] mats)
        {
            if (mats == null) return;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null && s_grained.TryGetValue(mats[i], out var made) && made != null) mats[i] = made;
        }

        internal static Mesh MeshOf(Renderer r) => r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;

        // ------------------------------------------------------------------ grain

        private const float TileMetres = 0.064f;

        private static Material Grained(Material m, Renderer r, Mesh mesh, int sub, Transform gun)
        {
            if (m == null || !m.name.StartsWith("M_Surf_") || s_mine.Contains(m)) return m;
            if (s_grained.TryGetValue(m, out var made) && made != null) return made;
            if (!m.HasProperty("_DetailMap") || sub >= mesh.subMeshCount) return m;
            // how many metres one unit of the texture's coordinates is, from this part of the mesh
            var p = mesh.vertices; var uv = mesh.uv; var tri = mesh.GetTriangles(sub);
            if (uv.Length != p.Length) return m;
            Matrix4x4 to = ToGun(gun, r, mesh, null, 0);
            double area = 0, flat = 0;
            for (int i = 0; i + 2 < tri.Length; i += 3)
            {
                area += Vector3.Cross(to.MultiplyVector(p[tri[i + 1]] - p[tri[i]]), to.MultiplyVector(p[tri[i + 2]] - p[tri[i]])).magnitude;
                Vector2 a = uv[tri[i + 1]] - uv[tri[i]], b = uv[tri[i + 2]] - uv[tri[i]];
                flat += Mathf.Abs(a.x * b.y - a.y * b.x);
            }
            if (flat <= 1e-9 || area <= 1e-12) return m;
            float tiles = (float)System.Math.Sqrt(area / flat) / TileMetres;
            made = new Material(m) { name = m.name, hideFlags = HideFlags.HideAndDontSave };
            // the build holds the detail variant without the highlight smoothing (the soldiers' cloth wears it)
            made.DisableKeyword("_ENABLE_GEOMETRIC_SPECULAR_AA");
            made.SetFloat("_EnableGeometricSpecularAA", 0f);
            made.EnableKeyword("_DETAIL_MAP");
            made.SetTexture("_DetailMap", s_grain != null ? s_grain : s_grain = Grain());
            made.SetTextureScale("_DetailMap", new Vector2(tiles, tiles));
            made.SetFloat("_UVDetail", 0f);
            made.SetColor("_UVDetailsMappingMask", new Color(1f, 0f, 0f, 0f));
            made.SetFloat("_LinkDetailsWithBase", 0f);
            made.SetFloat("_DetailAlbedoScale", 0.75f);
            made.SetFloat("_DetailNormalScale", 0.55f);
            made.SetFloat("_DetailSmoothnessScale", 0.8f);
            s_mine.Add(made);
            return s_grained[m] = made;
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

        /// <summary>HDRP's detail map: red colour, green and alpha the slope, blue smoothness; 0.5 changes nothing.</summary>
        private static Texture2D Grain()
        {
            const int N = 1024;     // 64 mm: 0.063 mm a texel
            var rng = new System.Random(12261);
            float[] fine = Noise(N, 340, rng), coarse = Noise(N, 150, rng), cast = Noise(N, 44, rng);
            float[] oil = Noise(N, 7, rng), oil2 = Noise(N, 19, rng), speck = Noise(N, 512, rng), patch = Noise(N, 11, rng);
            var h = new float[N * N];
            var colour = new float[N * N];
            var smooth = new float[N * N];
            for (int i = 0; i < h.Length; i++)
            {
                h[i] = 0.65f * fine[i] + 0.6f * coarse[i] + 0.22f * cast[i];
                float sheen = Mathf.Clamp01((oil[i] * 0.65f + oil2[i] * 0.35f - 0.5f) * 3f + 0.5f);
                smooth[i] = 0.5f + (sheen - 0.5f) * 0.34f + (fine[i] - 0.5f) * 0.10f;
                colour[i] = 0.5f + (coarse[i] - 0.5f) * 0.10f + (patch[i] - 0.5f) * 0.14f - (sheen - 0.5f) * 0.06f;
                // dust: pale dry specks in the hollows of the grain
                if (speck[i] > 0.86f && patch[i] > 0.52f) { colour[i] += 0.16f; smooth[i] -= 0.14f; }
            }
            // hair scratches: short, mostly the same way, each its own strength
            for (int k = 0; k < 150; k++)
            {
                float x = (float)rng.NextDouble() * N, y = (float)rng.NextDouble() * N;
                float a = (float)(rng.NextDouble() - 0.5) * (k % 4 == 0 ? 3f : 0.7f), len = 12f + (float)rng.NextDouble() * 110f;
                float dx = Mathf.Cos(a), dy = Mathf.Sin(a), bend = (float)(rng.NextDouble() - 0.5) * 0.004f, much = 0.08f + (float)rng.NextDouble() * 0.2f;
                for (int s = 0; s < (int)len; s++)
                {
                    int i = (((int)y % N + N) % N) * N + ((int)x % N + N) % N;
                    float fade = Mathf.Sin(Mathf.PI * s / len);
                    colour[i] += much * fade; smooth[i] += much * 0.6f * fade; h[i] -= 0.35f * fade;
                    x += dx; y += dy; dx -= dy * bend; dy += dx * bend;
                }
            }
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int i = y * N + x;
                    float sx = (h[y * N + (x + 1) % N] - h[y * N + (x + N - 1) % N]) * -1.25f;
                    float sy = (h[(y + 1) % N * N + x] - h[(y + N - 1) % N * N + x]) * -1.25f;
                    sx = Mathf.Clamp(sx, -0.8f, 0.8f); sy = Mathf.Clamp(sy, -0.8f, 0.8f);
                    px[i] = new Color32(Byte(colour[i]), Byte(0.5f + 0.5f * sy), Byte(smooth[i]), Byte(0.5f + 0.5f * sx));
                }
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true, true)
            { name = "T_GunGrain (made)", hideFlags = HideFlags.HideAndDontSave, anisoLevel = 8, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Repeat };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        private static byte Byte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);

        // ------------------------------------------------------------------ the parts laid on

        private const int Worn = 0, Matt = 1, Satin = 2, Paint = 3, Dust = 4, Dot = 5, Rubber = 6, Kinds = 7;

        /// <summary>A finish on the gun's own shader, without its pictures.</summary>
        private static Material Finish(Material like, string name, Color colour, float metal, float smooth)
        {
            var m = new Material(like) { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.DisableKeyword("_DETAIL_MAP");
            foreach (string map in new[] { "_BaseColorMap", "_MaskMap", "_NormalMap", "_DetailMap" }) if (m.HasProperty(map)) m.SetTexture(map, null);
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_MetallicRemapMin", metal); m.SetFloat("_MetallicRemapMax", metal);
            m.SetFloat("_SmoothnessRemapMin", smooth); m.SetFloat("_SmoothnessRemapMax", smooth);
            s_mine.Add(m);
            return m;
        }

        private static Material[] Paints(Material like)
        {
            if (s_paints.TryGetValue(like, out var set) && set[0] != null) return set;
            set = new Material[Kinds];
            set[Worn] = Finish(like, "M_GunWorn (made)", new Color(0.36f, 0.35f, 0.33f), 0.8f, 0.46f);
            set[Matt] = Finish(like, "M_GunMatt (made)", new Color(0.085f, 0.087f, 0.09f), 0f, 0.3f);
            // inside a tube little of the sky and the sun gets in: without this its floor, seen edge-on, mirrors them tan
            set[Matt].SetFloat("_AORemapMin", 0.12f); set[Matt].SetFloat("_AORemapMax", 0.12f);
            set[Matt].SetFloat("_SpecularAAThreshold", 0f);
            if (set[Matt].HasProperty("_SpecularOcclusionMode")) set[Matt].SetFloat("_SpecularOcclusionMode", 1f);
            set[Satin] = Finish(like, "M_GunSatin (made)", new Color(0.24f, 0.24f, 0.245f), 0.75f, 0.42f);
            set[Paint] = Finish(like, "M_GunFill (made)", new Color(0.40f, 0.39f, 0.365f), 0f, 0.2f);
            set[Dust] = Finish(like, "M_GunDust (made)", new Color(0.30f, 0.265f, 0.21f), 0f, 0.08f);
            set[Dot] = Finish(like, "M_GunDot (made)", new Color(0.82f, 0.83f, 0.80f), 0f, 0.4f);
            set[Rubber] = Finish(like, "M_GunKey (made)", new Color(0.115f, 0.115f, 0.118f), 0f, 0.22f);
            return s_paints[like] = set;
        }

        private static void AddPart(Transform gun, Renderer source, Material like)
        {
            var go = new GameObject(PartName) { layer = source.gameObject.layer };
            go.transform.SetParent(source.transform, false);
            go.AddComponent<LR2GunWearPart>().Set(gun, source, Paints(like));
        }

        /// <summary>The worn parts of one source mesh and the kind of each of its submeshes; null where there is nothing.</summary>
        internal static Mesh WearOf(Transform gun, Renderer source, out int[] kinds)
        {
            kinds = null;
            Mesh mesh = MeshOf(source);
            if (mesh == null || !mesh.isReadable) return null;
            if (!s_wear.TryGetValue(mesh, out Mesh made) || (made == null && s_kinds.ContainsKey(mesh) && s_kinds[mesh].Length > 0))
            {
                try { made = Build(gun, source, mesh, out int[] k); s_kinds[mesh] = k; }
                catch (System.Exception e) { Debug.LogWarning($"[LR2] gun finish {mesh.name}: {e}"); made = null; s_kinds[mesh] = new int[0]; }
                s_wear[mesh] = made;
            }
            kinds = s_kinds[mesh];
            return made;
        }

        private static Matrix4x4 ToGun(Transform gun, Renderer r, Mesh mesh, BoneWeight[] weights, int at)
        {
            if (r is SkinnedMeshRenderer s)
            {
                var bind = mesh.bindposes; var bones = s.bones;
                int b = weights != null && at < weights.Length ? weights[at].boneIndex0 : 0;
                if (bind.Length == bones.Length && b < bones.Length && bones[b] != null) return gun.worldToLocalMatrix * bones[b].localToWorldMatrix * bind[b];
            }
            return gun.worldToLocalMatrix * r.transform.localToWorldMatrix;
        }
    }

    /// <summary>Carries the worn parts of one gun mesh and follows it when the gun swaps meshes with its sight.</summary>
    public sealed class LR2GunWearPart : MonoBehaviour
    {
        private Transform _gun;
        private Renderer _source, _mine;
        private Mesh _shown;
        private Material[] _paints;

        internal void Set(Transform gun, Renderer source, Material[] paints)
        {
            _gun = gun; _source = source; _paints = paints;
            if (source is SkinnedMeshRenderer s)
            {
                var r = gameObject.AddComponent<SkinnedMeshRenderer>();
                r.bones = s.bones; r.rootBone = s.rootBone; r.localBounds = s.localBounds; r.updateWhenOffscreen = s.updateWhenOffscreen;
                r.quality = s.quality;
                _mine = r;
            }
            else
            {
                gameObject.AddComponent<MeshFilter>();
                _mine = gameObject.AddComponent<MeshRenderer>();
            }
            _mine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _mine.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;     // hair-thin strips: nothing in a mirror
            _mine.renderingLayerMask = source.renderingLayerMask;
            Follow();
        }

        private void LateUpdate() => Follow();

        private void Follow()
        {
            if (_source == null || _mine == null) return;
            Mesh now = LR2GunFinish.MeshOf(_source);
            if (now != _shown)
            {
                _shown = now;
                Mesh made = LR2GunFinish.WearOf(_gun, _source, out int[] kinds);
                if (_mine is SkinnedMeshRenderer s) s.sharedMesh = made;
                else GetComponent<MeshFilter>().sharedMesh = made;
                if (made != null && kinds != null)
                {
                    var mats = new Material[kinds.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = _paints[kinds[i]];
                    _mine.sharedMaterials = mats;
                }
            }
            bool on = _source.enabled;
            if (_mine.enabled != on) _mine.enabled = on;
            if (_mine.gameObject.layer != _source.gameObject.layer) _mine.gameObject.layer = _source.gameObject.layer;
        }
    }
}
