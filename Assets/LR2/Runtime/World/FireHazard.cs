using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// Trigger-volume fire hazard. Applies damage through the normal Health path and creates a
    /// self-contained flame, smoke, flickering-light, and optional crackle-loop presentation.
    /// <para>12-23: with <see cref="LR2FireKit"/> (everywhere but in scripted runs) the fire is drawn, lit and heard through <see cref="LR2FireShow"/>
    /// and burns through <see cref="LR2Burning"/>: 3 health a second at the barrel, 1 at arm's length, no hit. The numbers of the scene
    /// (14 a second, 1.65 m) then only count for the old fire.</para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public sealed class FireHazard : MonoBehaviour
    {
        [Header("Damage")]
        [SerializeField, Min(0f)] private float damagePerSecond = 12f;
        [SerializeField, Min(0.05f)] private float damageInterval = 0.25f;
        [SerializeField, Min(0f)] private float damageRadius = 1.8f;

        [Header("Presentation")]
        [SerializeField, Min(0f)] private float lightIntensity = 1000f;
        [SerializeField, Min(0f)] private float lightRange = 5f;
        [SerializeField, Range(0f, 1f)] private float flickerAmount = 0.18f;
        [SerializeField, Range(0f, 1f)] private float smokeAmount = 0.7f;
        [SerializeField] private AudioClip crackleLoop;

        private readonly Collider[] _overlaps = new Collider[16];
        private float _nextDamageAt;
        private float _lightBaseIntensity;
        private float _seed;
        private Light _flameLight;
        private ParticleSystem _flameParticles;
        private ParticleSystem _smokeParticles;
        private ParticleSystem _shimmerParticles;
        private Material _shimmerMaterial;
        private AudioSource _crackle;
        private LR2FireShow _show;
        /// <summary>For the picture run.</summary>
        internal LR2FireShow Show => _show;
        private bool _small;       // the few points of LR2Burning instead of the own damage

        private void Reset()
        {
            var collider = GetComponent<Collider>();
            collider.isTrigger = true;
            if (collider is SphereCollider sphere)
                sphere.radius = damageRadius;
        }

        private void Awake()
        {
            var trigger = GetComponent<Collider>();
            trigger.isTrigger = true;
            _seed = Random.value * 100f;
            _small = LR2FireKit.SmallHeat;
            if (LR2FireKit.Enabled && LR2FireKit.Ready()) BuildShow();
            else BuildPresentation();
        }

        /// <summary>A barrel in which something burns: one flame of about a metre out of its mouth, licks along the rim, a thin dark column.</summary>
        private void BuildShow()
        {
            Vector3 p = transform.position;
            int seed = Mathf.RoundToInt(p.x * 13f) * 7919 ^ Mathf.RoundToInt(p.z * 13f) * 104729;
            _show = new LR2FireShow(transform, seed);
            bool deep = LR2RealFx.Fire;
            // its base well under the rim, where the wall of the drum hides it
            _show.Tall(new Vector3(0f, deep ? -0.24f : -0.10f, 0f), 0.95f, 0.46f, 0.95f, false, 1, true);
            if (deep)
                // licks of flame round the inside of the rim, at different depths: from every side some stand before the others
                for (int i = 0; i < 4; i++)
                {
                    float a = (i + 0.7f * LR2FireKit.Rnd(seed, i, 501)) * 1.5708f, far = 0.17f + 0.06f * LR2FireKit.Rnd(seed, i, 502);
                    _show.Gap(new Vector3(Mathf.Cos(a) * far, -0.07f, Mathf.Sin(a) * far), 0.14f + 0.14f * LR2FireKit.Rnd(seed, i, 503), 0.17f, 0.85f, 11 + i, true);
                }
            if (deep)
            {
                // a third tall flame of its own phase, off the middle: from any side the layers cross and do not read as one card
                float a = 6.283f * LR2FireKit.Rnd(seed, 1, 511), s = 0.95f / LR2FireKit.BigShown;
                _show.Flames.Flame(new Vector3(Mathf.Cos(a) * 0.14f, -0.2f, Mathf.Sin(a) * 0.14f), LR2FireKit.Rnd(seed, 1, 512), 1,
                    LR2FireKit.BigWide * s * 0.55f, LR2FireKit.BigHigh * s * 0.8f, 19f, 0.8f, Vector2.right, fire: 0);
                // the smoke begins above the flame and thin; a dense white rope out of the mouth looked like a kettle
                _show.Smoke.Stream(new Vector3(0f, 1.25f, 0f), 12, 0.12f, 6.5f, 1.8f, 0.24f, 0.37f, 0, 0, -0.5f);
                _show.Smoke.Stream(Vector3.up * 0.6f, 6, 0.13f, 1.9f, 1.1f, 0.2f, 0.71f, 2, 0, 0.1f);
                _show.Smoke.Stream(Vector3.up * 0.15f, 3, 0.22f, 1.4f, 0.55f, 0.14f, 0.23f, 2, 0, 0.1f);
            }
            else
            {
                _show.Smoke.Stream(new Vector3(0f, 0.75f, 0f), 12, 0.17f, 6.5f, 1.8f, 0.45f, 0.37f, 0, 0, -0.5f);
                // steam from the mouth and the hot wall of the drum, only in rain
                _show.Smoke.Stream(Vector3.up * 0.55f, 6, 0.15f, 1.9f, 1.1f, 0.42f, 0.71f, 2, 0, 0.1f);
                _show.Smoke.Stream(Vector3.up * 0.15f, 3, 0.22f, 1.4f, 0.55f, 0.3f, 0.23f, 2, 0, 0.1f);
            }
            _show.Build(new Bounds(Vector3.up * 1.4f, new Vector3(5f, 5f, 5f)), new Bounds(Vector3.up * 6f, new Vector3(26f, 14f, 26f)), 120f, true);
            _show.Lamp(Vector3.up * 0.7f, 0.5f, Mathf.Max(22000f, lightIntensity / (4f * Mathf.PI)), Mathf.Max(9f, lightRange), true);      // the maps ask for 80 to 520 candela, which nobody saw beside their lamps
            _show.Sound(Vector3.up * 0.2f, 0.42f, 1.6f, 26f);
            if (deep) { BuildTongues(seed); BuildMouth(); }
        }

        // ------------------------------------------------------------------ the open top of the drum
        private static Material s_char, s_coal;
        private MeshRenderer _coals;
        private Mesh _mouthMesh, _bedMesh;
        private MeshRenderer _mouth;

        /// <summary>The barrels of the maps have their lid on, and a flame stood on closed steel. The drawn mesh is opened (the lid
        /// triangles cut away, an inside wall added, a bed of embers a hand below the rim). <c>-lr2OldDrum</c>, or a mesh that cannot be
        /// read: black char over the lid (a decal) with the embers on it. Drawn only; the barrel and its collider are as they were.</summary>
        private void BuildMouth()
        {
            MeshRenderer barrel = null;
            if (transform.parent != null)
                foreach (var r in transform.parent.GetComponentsInChildren<MeshRenderer>(true))
                    if (!r.transform.IsChildOf(transform)) { barrel = r; break; }      // the fire's own cards are children too
            if (barrel == null) return;
            Bounds b = barrel.bounds;
            // the box round a turned drum is wider than the drum: take its yaw out again
            Vector3 side = barrel.transform.right;
            float radius = b.extents.x / Mathf.Max(1f, Mathf.Abs(side.x) + Mathf.Abs(side.z)) * 0.86f;
            if (radius < 0.12f || radius > 0.6f) return;
            var top = new Vector3(b.center.x, b.max.y, b.center.z);
            float sunk = !LR2RunFlags.HasFlag("-lr2OldDrum") && OpenDrum(transform.parent, top, radius) ? 0.2f : 0f;
            var lib = SurfaceLibrary.Instance;
            if (sunk == 0f && s_char == null && lib != null && lib.bloodDecal != null) s_char = Char(lib.bloodDecal);
            if (sunk == 0f && s_char != null)
            {
                var go = new GameObject("Burnt top");
                go.SetActive(false);      // a projector switched on without its material registers an empty decal set
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(top + Vector3.up * 0.01f, Quaternion.LookRotation(Vector3.down, Vector3.forward));
                var d = go.AddComponent<DecalProjector>();
                d.material = s_char;
                d.pivot = Vector3.zero;
                d.size = new Vector3(radius * 2f, radius * 2f, 0.12f);
                d.drawDistance = 60f;
                go.SetActive(true);
            }
            // the embers: a disc, hottest in the middle and unevenly so
            const int Around = 20;
            var at = new Vector3[1 + Around * 2];
            var heat = new Vector2[at.Length];
            var tri = new int[Around * 9];
            at[0] = Vector3.up * (sunk > 0f ? 0.07f : 0f);
            heat[0] = new Vector2(sunk > 0f ? 0.75f : 1.1f, 0f);
            for (int i = 0; i < Around; i++)
            {
                float a = i * Mathf.PI * 2f / Around;
                var way = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                // in the open drum the bed is heaped a little and reaches the inside wall
                float wide = sunk > 0f ? radius * 1.08f : radius * 0.9f;
                at[1 + i] = way * (radius * 0.55f) + Vector3.up * (sunk > 0f ? 0.05f * LR2FireKit.Rnd(_fireSeed, i, 543) : 0f);
                at[1 + Around + i] = way * wide;
                heat[1 + i] = new Vector2(0.55f + 0.5f * LR2FireKit.Rnd(_fireSeed, i, 541), 0f);
                heat[1 + Around + i] = new Vector2(0.2f + 0.3f * LR2FireKit.Rnd(_fireSeed, i, 542), 0f);
                // between black coals the glow shows in the gaps; at the heat of a closed top the whole bed was one bright pool
                if (sunk > 0f) { heat[1 + i].x *= 0.62f; heat[1 + Around + i].x *= 0.8f; }
                int n = (i + 1) % Around, o = i * 9;
                tri[o] = 0; tri[o + 1] = 1 + n; tri[o + 2] = 1 + i;
                tri[o + 3] = 1 + i; tri[o + 4] = 1 + n; tri[o + 5] = 1 + Around + n;
                tri[o + 6] = 1 + i; tri[o + 7] = 1 + Around + n; tri[o + 8] = 1 + Around + i;
            }
            _mouthMesh = new Mesh { name = "LR2 drum embers", hideFlags = HideFlags.DontSave, vertices = at, uv = heat, triangles = tri };
            _mouth = LR2FireKit.Show(transform, "Drum embers", _mouthMesh, LR2FireKit.Embers);
            _mouth.transform.SetPositionAndRotation(top + Vector3.up * (0.008f - sunk), Quaternion.identity);
            if (sunk > 0f && s_coal != null)
            {
                // the embers only add light: under them the bed of black coals, or one would look through the drum to the ground
                _bedMesh = Coals(at, tri, radius, _fireSeed);
                var bed = new GameObject("Drum coals");
                bed.transform.SetParent(transform, false);
                bed.transform.SetPositionAndRotation(top - Vector3.up * sunk, Quaternion.identity);
                bed.AddComponent<MeshFilter>().sharedMesh = _bedMesh;
                _coals = bed.AddComponent<MeshRenderer>();
                _coals.sharedMaterial = s_coal;
                _coals.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        /// <summary>The bed (the disc of the embers) and black lumps of coal lying in it, which stand out of the glow. UVs from above.</summary>
        private static Mesh Coals(Vector3[] disc, int[] discTri, float radius, int seed)
        {
            var at = new System.Collections.Generic.List<Vector3>(disc);
            var tri = new System.Collections.Generic.List<int>(discTri);
            const int Lumps = 58;
            Vector3[] corner = { Vector3.right, Vector3.up, Vector3.forward, Vector3.left, Vector3.down, Vector3.back };
            int[] face = { 0, 1, 2, 2, 1, 3, 3, 1, 5, 5, 1, 0, 2, 4, 0, 3, 4, 2, 5, 4, 3, 0, 4, 5 };
            var p = new Vector3[6];
            for (int k = 0; k < Lumps; k++)
            {
                // spread like the seeds of a sunflower, then shaken
                float a = k * 2.39996f + LR2FireKit.Rnd(seed, k, 551), far = radius * 0.98f * Mathf.Sqrt((k + 0.5f) / Lumps);
                var mid = new Vector3(Mathf.Cos(a) * far, 0.012f + 0.045f * (1f - far / radius), Mathf.Sin(a) * far);
                float size = radius * (0.07f + 0.08f * LR2FireKit.Rnd(seed, k, 552));
                var turn = Quaternion.Euler(360f * LR2FireKit.Rnd(seed, k, 553), 360f * LR2FireKit.Rnd(seed, k, 554), 360f * LR2FireKit.Rnd(seed, k, 555));
                for (int c = 0; c < 6; c++) p[c] = mid + Vector3.Scale(turn * corner[c], new Vector3(1f, 0.7f, 1f)) * (size * (0.65f + 0.75f * LR2FireKit.Rnd(seed, k * 6 + c, 556)));
                // corners of its own for every face: broken coal has edges
                foreach (int c in face) { tri.Add(at.Count); at.Add(p[c]); }
            }
            var uv = new Vector2[at.Count];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(at[i].x, at[i].z) / (radius * 2f) + new Vector2(0.5f, 0.5f);
            var mesh = new Mesh { name = "LR2 drum coals", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(at);
            mesh.uv = uv;
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            return mesh;
        }

        private static readonly System.Collections.Generic.Dictionary<Mesh, Mesh[]> s_opened = new System.Collections.Generic.Dictionary<Mesh, Mesh[]>();

        /// <summary>Every level of detail of the drum gets a copy of its mesh without the lid and a second, inward facing wall.</summary>
        private bool OpenDrum(Transform drum, Vector3 top, float radius)
        {
            bool any = false;
            var renderers = drum.GetComponentsInChildren<MeshRenderer>(true);
            // the nearest level of detail first: if that one cannot be opened the drum keeps its lid (and gets the char decal)
            var near = drum.GetComponentInChildren<LODGroup>(true);
            var nearest = near != null && near.lodCount > 0 ? near.GetLODs()[0].renderers : null;
            foreach (var r in renderers)
                if (!r.transform.IsChildOf(transform) && (nearest == null || System.Array.IndexOf(nearest, r) >= 0) && Opened(r, top, radius) == null)
                    return false;
            foreach (var r in renderers)
            {
                if (r.transform.IsChildOf(transform)) continue;
                var pair = Opened(r, top, radius);
                if (pair == null) continue;
                r.GetComponent<MeshFilter>().sharedMesh = pair[0];
                if (s_coal == null) s_coal = CoalMaterial();
                var inner = new GameObject("LR2 drum inside") { layer = r.gameObject.layer };
                inner.transform.SetParent(r.transform, false);
                inner.AddComponent<MeshFilter>().sharedMesh = pair[1];
                var mr = inner.AddComponent<MeshRenderer>();
                mr.sharedMaterial = r.sharedMaterial;      // the drum's own paint and rust (a shader graph: nothing on it to darken)
                mr.renderingLayerMask = r.renderingLayerMask;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var group = r.GetComponentInParent<LODGroup>();
                if (group != null)
                {
                    // the inside goes with its level of detail
                    var lods = group.GetLODs();
                    for (int i = 0; i < lods.Length; i++)
                        if (System.Array.IndexOf(lods[i].renderers, r) >= 0)
                        {
                            var list = new System.Collections.Generic.List<Renderer>(lods[i].renderers) { mr };
                            lods[i].renderers = list.ToArray();
                        }
                    group.SetLODs(lods);
                }
                any = true;
            }
            return any;
        }

        // a plain material of its own: the barrel's is a shader graph, a copy of it kept the barrel's pictures and ignored the colour.
        // Nearly black, or the fire lamp a hand above lights the coal up to a pale paste.
        private static Material CoalMaterial()
        {
            var shader = Shader.Find("HDRP/Lit");
            if (shader == null) return null;
            var m = new Material(shader) { name = "LR2 drum coals", hideFlags = HideFlags.DontSave };
            m.SetColor("_BaseColor", new Color(0.006f, 0.005f, 0.0045f, 1f));
            m.SetFloat("_Smoothness", 0.05f);
            m.SetFloat("_Metallic", 0f);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        /// <summary>The two meshes of an opened drum for this renderer, or null if its mesh cannot be opened (which is remembered).</summary>
        private static Mesh[] Opened(MeshRenderer r, Vector3 top, float radius)
        {
            if (!r.TryGetComponent<MeshFilter>(out var filter)) return null;
            var mesh = filter.sharedMesh;
            if (mesh == null || !mesh.isReadable || mesh.subMeshCount != 1 || r.sharedMaterial == null) return null;
            // one pair per mesh: every drum of the maps stands upright, so what is its top in one is its top in all
            if (!s_opened.TryGetValue(mesh, out var pair) || pair != null && pair[0] == null) s_opened[mesh] = pair = Cut(mesh, r.transform, top, radius);
            return pair;
        }

        /// <summary>[0] the mesh without its lid, [1] its wall turned inward; null if no lid was found.</summary>
        private static Mesh[] Cut(Mesh mesh, Transform at, Vector3 top, float radius)
        {
            var v = mesh.vertices;
            var n = mesh.normals;
            var tri = mesh.triangles;
            var world = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) world[i] = at.TransformPoint(v[i]);
            var keep = new System.Collections.Generic.List<int>(tri.Length);
            var wall = new System.Collections.Generic.List<int>(tri.Length);
            float rim = radius / 0.86f;      // the drum's own radius
            int cut = 0;
            for (int t = 0; t < tri.Length; t += 3)
            {
                Vector3 a = world[tri[t]], b = world[tri[t + 1]], c = world[tri[t + 2]], m = (a + b + c) / 3f;
                float out2 = new Vector2(m.x - top.x, m.z - top.z).magnitude;
                float low = Mathf.Min(a.y, b.y, c.y);
                Vector3 face = Vector3.Cross(b - a, c - a).normalized;
                if (low > top.y - 0.08f && (out2 < rim * 0.88f || face.y > 0.9f && out2 < rim * 0.93f)) { cut++; continue; }
                keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]);
                if (Mathf.Abs(face.y) < 0.6f && out2 > rim * 0.7f) { wall.Add(tri[t]); wall.Add(tri[t + 2]); wall.Add(tri[t + 1]); }
            }
            if (cut == 0 || wall.Count == 0) return null;
            var open = Object.Instantiate(mesh);
            open.name = mesh.name + " (open)";
            open.hideFlags = HideFlags.DontSave;
            open.triangles = keep.ToArray();
            var iv = new Vector3[v.Length];
            var inn = new Vector3[v.Length];
            Vector3 axis = at.InverseTransformPoint(top), up = at.InverseTransformDirection(Vector3.up).normalized;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 rel = v[i] - axis, along = up * Vector3.Dot(rel, up);
                iv[i] = axis + along + (rel - along) * 0.965f;
                inn[i] = i < n.Length ? -n[i] : up;
            }
            var inside = new Mesh { name = mesh.name + " (inside)", hideFlags = HideFlags.DontSave, vertices = iv, normals = inn, uv = mesh.uv, triangles = wall.ToArray() };
            inside.RecalculateTangents();
            inside.RecalculateBounds();
            return new[] { open, inside };
        }

        private static Material Char(Material like)
        {
            const int Size = 128;
            var px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size * 2f - 1f, v = (y + 0.5f) / Size * 2f - 1f;
                    float edge = 0.93f + (Mathf.PerlinNoise(u * 5f + 9f, v * 5f + 4f) - 0.5f) * 0.14f - Mathf.Sqrt(u * u + v * v);
                    byte s = (byte)(255f * Mathf.Lerp(0.4f, 1f, Mathf.PerlinNoise(u * 9f + 31f, v * 9f + 17f)));
                    px[y * Size + x] = new Color32(s, s, s, (byte)(255f * Mathf.Clamp01(edge / 0.05f)));
                }
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true, false) { name = "LR2 drum char", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            var m = new Material(like) { name = "LR2 drum char (runtime)", hideFlags = HideFlags.DontSave };
            if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.014f, 0.011f, 0.009f, 1f));
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.12f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_DecalBlend")) m.SetFloat("_DecalBlend", 1f);
            if (m.HasProperty("_MaskBlendSrc")) m.SetFloat("_MaskBlendSrc", 0f);
            return m;
        }

        // ------------------------------------------------------------------ tongues that tear off the top of a drum fire
        private static readonly int s_amount = Shader.PropertyToID("_Amount"), s_popId = Shader.PropertyToID("_LR2Pop");
        private MeshRenderer[] _tongues;
        private Mesh[] _tongueMeshes;
        private MaterialPropertyBlock _tongueBlock;
        private int _fireSeed;

        private void BuildTongues(int seed)
        {
            _fireSeed = seed;
            _tongueBlock = new MaterialPropertyBlock();
            _tongues = new MeshRenderer[3];
            _tongueMeshes = new Mesh[3];
            for (int i = 0; i < 3; i++)
            {
                var card = new LR2FireKit.Cards();
                card.Flame(Vector3.zero, LR2FireKit.Rnd(seed, i, 521), 1, 0.34f, 0.55f, 21f * i, 1f, Vector2.right);
                _tongueMeshes[i] = card.Mesh("LR2 flame tongue", new Bounds(Vector3.up * 0.25f, Vector3.one * 1.2f));
                _tongues[i] = LR2FireKit.Show(transform, "Flame tongue", _tongueMeshes[i], LR2FireKit.Flames);
                _tongues[i].enabled = false;
            }
        }

        /// <summary>Each tongue leaves the flame, rises, gets small and is gone; then another, from another place. Where it is follows
        /// from the time of the match alone, so a pause holds it and a replay shows it again.</summary>
        private void Tongues()
        {
            bool beaten = LR2FireKit.Soak.x > 0.5f && _show.Cover < 0.5f;     // hard rain: none tears off
            for (int i = 0; i < _tongues.Length; i++)
            {
                float t = LR2FireKit.Now / (0.62f + 0.11f * i) + i * 0.37f;
                int turn = Mathf.FloorToInt(t);
                float u = (t - turn) / 0.7f;
                bool on = !beaten && u < 1f && LR2FireKit.Rnd(_fireSeed + i, turn, 531) > 0.3f;
                var tongue = _tongues[i];
                if (tongue.enabled != on) tongue.enabled = on;
                if (!on) continue;
                float a = 6.283f * LR2FireKit.Rnd(_fireSeed + i, turn, 532), far = 0.13f * LR2FireKit.Rnd(_fireSeed + i, turn, 533);
                Vector2 wind = LR2FireKit.WindNow * (0.1f * u * u);
                tongue.transform.position = transform.position + new Vector3(Mathf.Cos(a) * far + wind.x, 0.28f + u * (0.55f + 0.35f * LR2FireKit.Rnd(_fireSeed + i, turn, 534)), Mathf.Sin(a) * far + wind.y);
                _tongueBlock.SetFloat(s_amount, Mathf.Sin(Mathf.PI * Mathf.Clamp01(0.12f + 0.88f * u)) * (1f - 0.35f * u));
                _tongueBlock.SetVector(s_popId, new Vector4(0f, 0f, 0f, -1f));
                tongue.SetPropertyBlock(_tongueBlock);
            }
        }

        private void OnEnable()
        {
            if (!LR2World.SupportsFireAt(transform.position))
            {
                if (_show != null) _show.Visible(false);
                if (_flameLight != null) _flameLight.enabled = false;
                if (_mouth != null) _mouth.enabled = false;
                if (_coals != null) _coals.enabled = false;
                return;
            }
            if (_small) LR2Burning.Add(this, transform.position, 0.95f, 1.2f);
            if (_mouth != null) _mouth.enabled = true;
            if (_coals != null) _coals.enabled = true;
            if (_show != null) { _show.Visible(true); return; }
            _nextDamageAt = Time.time;
            if (_flameParticles != null) _flameParticles.Play();
            if (_smokeParticles != null) _smokeParticles.Play();
            if (_shimmerParticles != null) _shimmerParticles.Play();
            if (_crackle != null) _crackle.Play();
        }

        private void OnDisable()
        {
            if (_small) LR2Burning.Remove(this);
            if (_tongues != null) foreach (var t in _tongues) if (t != null) t.enabled = false;
            if (_mouth != null) _mouth.enabled = false;
            if (_coals != null) _coals.enabled = false;
            if (_show != null) { _show.Visible(false); return; }
            if (_flameParticles != null) _flameParticles.Stop();
            if (_smokeParticles != null) _smokeParticles.Stop();
            if (_shimmerParticles != null) _shimmerParticles.Stop();
            if (_crackle != null) _crackle.Stop();
        }

        private void OnDestroy()
        {
            if (_shimmerMaterial != null) Destroy(_shimmerMaterial);
            _show?.Drop();
            if (_mouthMesh != null) Destroy(_mouthMesh);
            if (_bedMesh != null) Destroy(_bedMesh);
            if (_tongueMeshes != null) foreach (var m in _tongueMeshes) if (m != null) Destroy(m);
        }

        private void Update()
        {
            if (!LR2World.SupportsFireAt(transform.position)) return;
            if (_show != null) { _show.Tick(); if (_tongues != null) Tongues(); return; }
            if (_flameLight != null)
            {
                float noise = Mathf.PerlinNoise(Time.time * 8f, _seed);
                float second = Mathf.PerlinNoise(Time.time * 13f + 17f, _seed);
                _flameLight.intensity = _lightBaseIntensity *
                    Mathf.Clamp01(1f - flickerAmount + flickerAmount * (noise * 0.65f + second * 0.35f));
            }

            if (_small || Time.time < _nextDamageAt) return;
            _nextDamageAt = Time.time + damageInterval;
            ApplyDamageTick();
        }

        private static readonly System.Collections.Generic.HashSet<SoldierController> s_damaged = new System.Collections.Generic.HashSet<SoldierController>();
        private void ApplyDamageTick()
        {
            int count = Physics.OverlapSphereNonAlloc(
                transform.position, damageRadius, _overlaps, LR2Layers.CharacterMask, QueryTriggerInteraction.Ignore);

            float amount = damagePerSecond * damageInterval;
            var damaged = s_damaged;
            damaged.Clear();
            for (int i = 0; i < count; i++)
            {
                if (_overlaps[i] == null) continue;
                var soldier = _overlaps[i].GetComponentInParent<SoldierController>();
                if (soldier == null || soldier.IsDead || soldier.Health == null || !damaged.Add(soldier)) continue;

                var combatant = soldier.Combatant;
                Vector3 point = combatant != null ? combatant.ChestPosition : soldier.transform.position + Vector3.up * 1.2f;
                var info = new DamageInfo
                {
                    amount = amount,
                    type = DamageType.Environment,
                    zone = HitZone.LowerTorso,
                    attacker = null,
                    victim = combatant,
                    source = gameObject,
                    weaponName = "Fire",
                    point = point,
                    normal = (point - transform.position).normalized,
                    direction = Vector3.up,
                    force = 0f
                };
                soldier.Health.ApplyDamage(ref info);
            }
        }

        private void BuildPresentation()
        {
            var lightGo = new GameObject("Fire Light");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = Vector3.up * Mathf.Max(0.35f, damageRadius * 0.45f);
            _flameLight = lightGo.AddComponent<Light>();
            _flameLight.type = LightType.Point;
            _flameLight.color = new Color(1f, 0.42f, 0.12f);
            _flameLight.range = lightRange;
            _lightBaseIntensity = lightIntensity;
            _flameLight.intensity = _lightBaseIntensity;
            _flameLight.shadows = LightShadows.None;
            _flameLight.lightUnit = LightUnit.Lumen;
            var hd = lightGo.TryGetComponent<HDAdditionalLightData>(out var hasHDAdditionalLightData13) ? hasHDAdditionalLightData13 : lightGo.AddComponent<HDAdditionalLightData>();
            // B257: the light of a fire went through walls, and its flicker looked like a broken lamp in the room behind them. One small
            // shadow map, drawn once when the fire starts, keeps it on its own side. Scripted runs keep the light they were measured with.
            if (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Look"))
            {
                _flameLight.shadows = LightShadows.Soft;
                hd.EnableShadows(true);
                hd.SetShadowResolutionOverride(true);
                hd.SetShadowResolution(256);
                hd.shadowNearPlane = 0.15f;
                hd.shadowUpdateMode = ShadowUpdateMode.OnEnable;
            }

            var lib = LR2FxLibrary.Instance;
            if (lib != null && lib.fire != null && lib.smoke != null)
            {
                BuildParticlePackFire(lib);
            }
            else
            {
                _flameParticles = BuildParticles("Fire Flame", new Color(1f, 0.32f, 0.03f, 0.9f),
                    new Color(1f, 0.85f, 0.18f, 0.1f), 0.16f, 0.55f, 46f);
                _smokeParticles = BuildParticles("Fire Smoke", new Color(0.12f, 0.12f, 0.12f, 0.48f),
                    new Color(0.04f, 0.04f, 0.04f, 0f), 0.5f, 1.8f, 18f * smokeAmount);
                var hazeGo = new GameObject("Fire Heat Haze");
                hazeGo.transform.SetParent(transform, false);
                hazeGo.transform.localPosition = Vector3.up * Mathf.Max(0.25f, damageRadius * 0.28f);
                hazeGo.AddComponent<HeatHazeEmitter>().Configure(
                    new Vector2(Mathf.Max(0.35f, damageRadius * 0.38f), Mathf.Max(0.8f, damageRadius * 1.5f)), 0.22f);
            }

            if (crackleLoop == null)
            {
                crackleLoop = BuildFallbackCrackleClip();
            }
            if (crackleLoop != null)
            {
                var audioGo = new GameObject("Fire Crackle");
                audioGo.transform.SetParent(transform, false);
                _crackle = audioGo.AddComponent<AudioSource>();
                _crackle.clip = crackleLoop;
                _crackle.loop = true;
                _crackle.spatialBlend = 1f;
                _crackle.minDistance = 2f;
                _crackle.maxDistance = Mathf.Max(12f, lightRange * 2f);
                _crackle.volume = 0.45f;
            }
        }

        // ------------------------------------------------------------------ B87 Particle Pack style fire
        // User 11-19 00:13: "please fix the fire, use unitys fire particle effects instead. the heat effect should also be particles
        // ... the unity one has the heat effect already use that". The project has the Unity Particle Pack's fire textures but not
        // its fire prefab, so this rebuilds that layered fire from the pack's own flipbooks: rolling flipbook flames with noise,
        // a hot base glow, turbulent embers, a rising smoke column, and the heat shimmer as distortion particles (the old single
        // distortion billboard read as a blurry blob). Everything scales with the hazard radius.

        private ParticleSystem NewSystem(string name, Vector3 localPos, Material mat, float sortFudge)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingFudge = sortFudge;
            r.maxParticleSize = 1.5f;
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            return ps;
        }

        private static ParticleSystem.MinMaxCurve Curve(params (float t, float v)[] keys)
        {
            var c = new AnimationCurve();
            foreach (var k in keys) c.AddKey(k.t, k.v);
            return new ParticleSystem.MinMaxCurve(1f, c);
        }

        private static Gradient Grad((float t, Color c)[] colors, (float t, float a)[] alphas)
        {
            var g = new Gradient();
            var ck = new GradientColorKey[colors.Length];
            for (int i = 0; i < colors.Length; i++) ck[i] = new GradientColorKey(colors[i].c, colors[i].t);
            var ak = new GradientAlphaKey[alphas.Length];
            for (int i = 0; i < alphas.Length; i++) ak[i] = new GradientAlphaKey(alphas[i].a, alphas[i].t);
            g.SetKeys(ck, ak);
            return g;
        }

        private static void UpCone(ParticleSystem ps, float angle, float radius)
        {
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = angle;
            sh.radius = radius;
            sh.rotation = new Vector3(-90f, 0f, 0f); // the cone points along +Z; tilt it to point up
        }

        private void BuildParticlePackFire(LR2FxLibrary lib)
        {
            float s = Mathf.Clamp(damageRadius * 0.55f, 0.35f, 1.6f); // flame scale (m)

            // 1. flames: the pack's fire flipbook, rising, licking with noise, white-yellow -> orange -> deep red
            var fl = NewSystem("Fire Flames", new Vector3(0f, 0.04f * s, 0f), lib.fire, -1f);
            var m = fl.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.25f + 0.35f * s, 0.45f + 0.8f * s);
            m.startSize = new ParticleSystem.MinMaxCurve(0.7f * s, 1.25f * s);
            m.startRotation = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);
            m.startColor = Color.white;
            m.gravityModifier = -0.22f * LR2World.BuoyancyScale;
            m.maxParticles = 140;
            var em = fl.emission;
            em.rateOverTime = 34f;
            UpCone(fl, 6f, 0.32f * s);
            var col = fl.colorOverLifetime;
            col.enabled = true;
            // B263: the tips stay orange and end as thin grey-brown smoke; dark red light over a blue sky is pink
            col.color = Grad(new[] { (0f, new Color(1f, 0.95f, 0.8f)), (0.25f, new Color(1f, 0.78f, 0.42f)), (0.55f, new Color(1f, 0.53f, 0.17f)), (0.78f, new Color(0.95f, 0.5f, 0.2f)), (1f, new Color(0.55f, 0.46f, 0.36f)) },
                             new[] { (0f, 0f), (0.08f, 1f), (0.5f, 0.85f), (0.72f, 0.42f), (0.88f, 0.1f), (1f, 0f) });
            var sz = fl.sizeOverLifetime;
            sz.enabled = true;
            sz.size = Curve((0f, 0.55f), (0.35f, 1f), (1f, 0.45f));
            var rot = fl.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.7f, 0.7f);
            var nz = fl.noise;
            nz.enabled = true;
            nz.strength = 0.35f * s;
            nz.frequency = 1.1f;
            nz.scrollSpeed = 1.2f;
            nz.damping = true;
            nz.octaveCount = 2;
            nz.quality = ParticleSystemNoiseQuality.Medium;
            LR2FxLibrary.ApplyFlipbook(fl, lib.fireTiles);
            _flameParticles = fl;
            if (LR2Blast.Enabled)
            {
                // B296 (user 12-18: fire "dont look real at all"): until now a fire was about 25 sprites as wide as the fire itself,
                // rising at half a metre a second, which reads as one soft orange ball. A flame is many narrow tongues that are
                // taller than wide, leave fast and are gone in half a second. Now about 40 tongues a third as wide, nearly twice
                // as tall as wide, at 1 to 2.5 m/s, that stay upright and flicker faster.
                m.startLifetime = new ParticleSystem.MinMaxCurve(0.34f, 0.62f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(0.5f + 0.7f * s, 0.9f + 1.3f * s);
                m.startSize3D = true;
                m.startSizeX = new ParticleSystem.MinMaxCurve(0.30f * s, 0.52f * s);
                m.startSizeY = new ParticleSystem.MinMaxCurve(0.55f * s, 0.95f * s);
                m.startSizeZ = new ParticleSystem.MinMaxCurve(1f);
                m.startRotation = new ParticleSystem.MinMaxCurve(-0.14f, 0.14f);
                m.maxParticles = 260;
                em.rateOverTime = 85f;
                sz.size = Curve((0f, 0.6f), (0.3f, 1f), (1f, 0.3f));
                rot.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
                nz.strength = 0.5f * s;
                nz.frequency = 1.8f;
                nz.scrollSpeed = 2.2f;
            }

            // 2. hot base glow (soft additive disc that flickers with the light)
            var glowMat = lib.fireGlow != null ? lib.fireGlow : lib.embers;
            if (glowMat != null)
            {
                var gl = NewSystem("Fire Glow", new Vector3(0f, 0.28f * s, 0f), glowMat, -2f);
                var gm = gl.main;
                gm.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.4f);
                gm.startSpeed = 0f;
                gm.startSize = new ParticleSystem.MinMaxCurve(1.5f * s, 2.2f * s);
                gm.startColor = new Color(1f, 0.6f, 0.26f, 0.3f);
                gm.maxParticles = 16;
                var ge = gl.emission;
                ge.rateOverTime = 16f;
                var gsh = gl.shape;
                gsh.enabled = true;
                gsh.shapeType = ParticleSystemShapeType.Sphere;
                gsh.radius = 0.08f * s;
                var gc = gl.colorOverLifetime;
                gc.enabled = true;
                gc.color = Grad(new[] { (0f, Color.white), (1f, Color.white) }, new[] { (0f, 0f), (0.4f, 1f), (1f, 0f) });
            }

            // 3. embers: tiny sparks thrown up with strong turbulence, drawn as short streaks
            if (lib.embers != null)
            {
                var eb = NewSystem("Fire Embers", new Vector3(0f, 0.2f * s, 0f), lib.embers, -3f);
                var me = eb.main;
                me.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 2.4f);
                me.startSpeed = new ParticleSystem.MinMaxCurve(1.0f + 0.6f * s, 2.4f + 1.2f * s);
                me.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.045f);
                me.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.45f), new Color(1f, 0.5f, 0.1f));
                me.gravityModifier = -0.12f * LR2World.BuoyancyScale;
                me.maxParticles = 70;
                var ee = eb.emission;
                ee.rateOverTime = 8f * s + 3f;
                ee.SetBursts(new[] { new ParticleSystem.Burst(0.4f, 3, 6, -1, 1.3f) });
                UpCone(eb, 18f, 0.35f * s);
                var en = eb.noise;
                en.enabled = true;
                en.strength = 1.1f;
                en.frequency = 2.2f;
                en.scrollSpeed = 1.5f;
                en.quality = ParticleSystemNoiseQuality.Medium;
                var ec = eb.colorOverLifetime;
                ec.enabled = true;
                ec.color = Grad(new[] { (0f, Color.white), (0.6f, new Color(1f, 0.6f, 0.25f)), (1f, new Color(0.8f, 0.2f, 0.05f)) },
                                new[] { (0f, 1f), (0.7f, 0.8f), (1f, 0f) });
                var er = eb.GetComponent<ParticleSystemRenderer>();
                er.renderMode = ParticleSystemRenderMode.Stretch;
                er.velocityScale = 0.025f;
                er.lengthScale = 1.6f;
            }

            // 4. smoke column: the pack's steam flipbook, dark grey, growing and drifting
            var sm = NewSystem("Fire Smoke", new Vector3(0f, 1.0f * s + 0.3f, 0f), lib.smoke, 2f); // above the flames, not over them
            var ms = sm.main;
            ms.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 3.8f);
            ms.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 0.85f);
            ms.startSize = new ParticleSystem.MinMaxCurve(0.65f * s, 1.05f * s);
            ms.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            ms.startColor = new ParticleSystem.MinMaxGradient(new Color(0.2f, 0.19f, 0.18f, 0.3f), new Color(0.11f, 0.1f, 0.1f, 0.22f));
            ms.gravityModifier = -0.05f * LR2World.BuoyancyScale;
            ms.maxParticles = 72;
            var se = sm.emission;
            se.rateOverTime = 4.5f * Mathf.Max(0.2f, smokeAmount);
            UpCone(sm, 12f, 0.35f * s);
            var ssz = sm.sizeOverLifetime;
            ssz.enabled = true;
            ssz.size = Curve((0f, 0.55f), (1f, 1.6f));
            var sc = sm.colorOverLifetime;
            sc.enabled = true;
            sc.color = Grad(new[] { (0f, Color.white), (1f, Color.white) }, new[] { (0f, 0f), (0.12f, 0.72f), (0.6f, 0.42f), (1f, 0f) });
            var sr = sm.rotationOverLifetime;
            sr.enabled = true;
            sr.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
            var sn = sm.noise;
            sn.enabled = true;
            sn.strength = 0.4f;
            sn.frequency = 0.6f;
            sn.scrollSpeed = 0.4f;
            var sx = sm.externalForces;
            sx.enabled = true;
            LR2FxLibrary.ApplyFlipbook(sm, lib.smokeTiles);
            _smokeParticles = sm;

            // 5. heat shimmer as particles: rising round blobs of the LR2/HeatShimmer shader (the bend is zero at the rim of each
            //    blob, so no quad shows), each growing in and out. No shimmer at all when the shader is not in the build.
            Material hazeMat = HeatHazeEmitter.NewMaterial("LR2 Fire Heat Shimmer");
            if (hazeMat != null)
            {
                _shimmerMaterial = hazeMat;
                hazeMat.SetFloat("_Strength", 0.7f);
                hazeMat.SetFloat("_Radial", 1f);
                hazeMat.SetFloat("_Cells", 3f);
                hazeMat.SetFloat("_Bend", 0.02f);
                var hz = NewSystem("Fire Heat Shimmer", new Vector3(0f, 0.7f * s, 0f), hazeMat, 0f);
                _shimmerParticles = hz;
                var mh = hz.main;
                mh.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.6f);
                mh.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                mh.startSize = new ParticleSystem.MinMaxCurve(0.22f * s, 0.34f * s);
                mh.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                mh.gravityModifier = -0.08f * LR2World.BuoyancyScale;
                mh.maxParticles = 24;
                var he = hz.emission;
                he.rateOverTime = 3f;
                UpCone(hz, 6f, 0.25f * s);
                var hsz = hz.sizeOverLifetime;
                hsz.enabled = true;
                hsz.size = Curve((0f, 0f), (0.3f, 1f), (0.75f, 0.7f), (1f, 0f));
                var hn = hz.noise;
                hn.enabled = true;
                hn.strength = 0.2f;
                hn.frequency = 0.8f;
            }

            foreach (var ps in GetComponentsInChildren<ParticleSystem>(true)) ps.Play();
        }

        private ParticleSystem BuildParticles(string name, Color startColor, Color endColor,
            float minSize, float maxSize, float emissionRate)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * 0.05f;
            var particles = go.AddComponent<ParticleSystem>();
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                bool isFlame = !name.Contains("Smoke");
                // D60: library materials (built into the player); the old Resources path never existed, so every fire
                // fell through to a runtime HDRP/Unlit material, which a player build renders as an opaque box
                var lib = LR2.FX.LR2FxLibrary.Instance;
                Material libMat = lib != null ? (isFlame ? lib.fire : lib.smoke) : null;
                if (libMat != null) LR2.FX.LR2FxLibrary.ApplyFlipbook(particles, isFlame ? lib.fireTiles : lib.smokeTiles);
                Material assetMat = libMat != null ? libMat
                    : UnityEngine.Resources.Load<Material>(isFlame ? "LR2/FX/M_FX_Spark" : "LR2/FX/M_FX_Smoke");
                Shader shader = Shader.Find("LR2/ParticleSoft") ?? Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color");
                if (assetMat != null)
                {
                    renderer.sharedMaterial = assetMat;
                }
                else if (shader != null)
                {
                    var material = new Material(shader) { name = name + " HDRP Particle" };
                    var tex = CreateSoftCircleTexture();
                    if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", tex);
                    if (material.HasProperty("_BaseColorMap")) material.SetTexture("_BaseColorMap", tex);
                    if (material.HasProperty("_UnlitColorMap")) material.SetTexture("_UnlitColorMap", tex);
                    if (material.HasProperty("_UnlitColor")) material.SetColor("_UnlitColor", startColor);
                    if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", startColor);
                    if (material.HasProperty("_Color")) material.SetColor("_Color", startColor);
                    if (material.HasProperty("_SurfaceType")) material.SetFloat("_SurfaceType", 1f);
                    if (material.HasProperty("_BlendMode")) material.SetFloat("_BlendMode", isFlame ? 1f : 0f);
                    if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", isFlame ? 1f : 10f);
                    if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", 5f);
                    HDMaterial.ValidateMaterial(material);
                    renderer.sharedMaterial = material;
                }
            }
            var main = particles.main;
            main.startLifetime = name.Contains("Smoke") ? 1.8f : 0.5f;
            main.startSpeed = name.Contains("Smoke") ? 0.8f : 1.1f;
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startColor = new ParticleSystem.MinMaxGradient(startColor, endColor);
            main.gravityModifier = name.Contains("Smoke") ? -0.02f * LR2World.BuoyancyScale : 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 256;

            var emission = particles.emission;
            emission.rateOverTime = emissionRate;

            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = Mathf.Max(0.15f, damageRadius * 0.38f);

            var color = particles.colorOverLifetime;
            color.enabled = true;
            color.color = new ParticleSystem.MinMaxGradient(startColor, endColor);
            return particles;
        }

        private static Texture2D _softCircle;
        private static Texture2D CreateSoftCircleTexture()
        {
            if (_softCircle != null) return _softCircle;
            const int S = 64;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                a *= a;
                px[y * S + x] = new Color(1f, 1f, 1f, a);
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            _softCircle = tex;
            return _softCircle;
        }

        private static AudioClip _fallbackCrackle;
        private static AudioClip BuildFallbackCrackleClip()
        {
            if (_fallbackCrackle != null) return _fallbackCrackle;
            const int sr = 22050;
            int n = sr * 2;
            var data = new float[n];
            var rng = new System.Random(4207);
            float lp = 0f, pop = 0f;
            for (int i = 0; i < n; i++)
            {
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, w, 0.08f);
                if (rng.NextDouble() < 0.0045) pop = (float)(rng.NextDouble() * 0.9 + 0.3) * (rng.Next(0, 2) == 0 ? 1f : -1f);
                pop *= 0.92f;
                data[i] = Mathf.Clamp(lp * 0.28f + pop * 0.45f, -0.8f, 0.8f);
            }
            var clip = AudioClip.Create("LR2_FireCrackle", n, 1, sr, false);
            clip.SetData(data, 0);
            _fallbackCrackle = clip;
            return _fallbackCrackle;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.35f, 0.05f, 0.35f);
            Gizmos.DrawWireSphere(transform.position, damageRadius);
        }
    }
}
