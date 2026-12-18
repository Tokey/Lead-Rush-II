using LR2.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B306 (user 12-18: "wetness stuff needs to happen in entire map. maybe have water flowing, pudles etc too if possihble").
    /// Puddles in the low spots of the walkable floor under the open sky. Each is a decal that darkens the floor a little and
    /// makes it smooth as water, so the sky, the lamps and the flashes mirror in it (screen space or ray traced reflections).
    /// They come with the wetness of the map: from about a third of it they start to show, grow and fill; after the rain
    /// they shrink and dry with it. Rain rings land in them.
    ///
    /// Places: points on the bots' floor mesh (weighted by area), kept when the floor is level, the sky above is open and
    /// the spot lies no higher than the floor around it; at least 3.5 m apart. Its own number sequence (fixed seed), nothing
    /// from UnityEngine.Random. Live play only, or with <c>-lr2Look</c> or <c>-lr2Puddles</c>; <c>-lr2NoPuddles</c> turns it off.
    /// </summary>
    public sealed class LR2Puddles : MonoBehaviour
    {
        public static LR2Puddles Instance { get; private set; }
        // hud26: only with -lr2Puddles until the picture check has looked at them (then live by default again)
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoPuddles") && LR2RunFlags.HasFlag("-lr2Puddles");
        private static bool? s_enabled;

        private const int Max = 40;
        private readonly DecalProjector[] _decals = new DecalProjector[Max];
        private readonly Vector3[] _at = new Vector3[Max];
        private readonly float[] _size = new float[Max];
        private int _count;
        private Material _material;
        private Texture2D _texture;
        private System.Random _noise = new System.Random(30619);
        private float _shown = -1f, _rings;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; Instance = null; }

        /// <summary>For checks.</summary>
        public static string Describe() => Instance == null ? "puddles off" : $"puddles: {Instance._count}, shown {Instance._shown:0.00}";

        public static void Ensure(Transform parent)
        {
            if (Instance != null || !Enabled) return;
            var lib = LR2.FX.LR2FxLibrary.Instance;
            if (lib == null || lib.lightningScorch == null) { s_enabled = false; Debug.Log("[LR2] Puddles: no decal material to start from, off"); return; }
            var go = new GameObject("[LR2 Puddles]");
            go.transform.SetParent(parent, false);
            Instance = go.AddComponent<LR2Puddles>();
            Instance.Build(lib.lightningScorch);
        }

        private float Rnd(float a, float b) => a + (b - a) * (float)_noise.NextDouble();

        private void Build(Material like)
        {
            _texture = MakeTexture(256, _noise);
            _material = new Material(like) { name = "LR2 puddle (runtime)", hideFlags = HideFlags.DontSave };
            if (_material.HasProperty("_BaseColorMap")) _material.SetTexture("_BaseColorMap", _texture);
            // the floor under water: a little darker and bluer, and as smooth as water
            if (_material.HasProperty("_BaseColor")) _material.SetColor("_BaseColor", new Color(0.30f, 0.32f, 0.35f, 0.55f));
            if (_material.HasProperty("_Smoothness")) _material.SetFloat("_Smoothness", 0.96f);
            if (_material.HasProperty("_Metallic")) _material.SetFloat("_Metallic", 0f);

            var tri = NavMesh.CalculateTriangulation();
            if (tri.vertices == null || tri.indices == null || tri.indices.Length < 3) { Debug.Log("[LR2] Puddles: no floor mesh on this map"); return; }
            int n = tri.indices.Length / 3;
            var area = new float[n];
            float total = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = tri.vertices[tri.indices[i * 3]], b = tri.vertices[tri.indices[i * 3 + 1]], c = tri.vertices[tri.indices[i * 3 + 2]];
                total += Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                area[i] = total;
            }
            int mask = LR2Layers.EnvironmentMask, tried = 0;
            while (_count < Max && tried < 900)
            {
                tried++;
                float pick = Rnd(0f, total);
                int lo = 0, hi = n - 1;
                while (lo < hi) { int mid = (lo + hi) / 2; if (area[mid] < pick) lo = mid + 1; else hi = mid; }
                Vector3 p0 = tri.vertices[tri.indices[lo * 3]], p1 = tri.vertices[tri.indices[lo * 3 + 1]], p2 = tri.vertices[tri.indices[lo * 3 + 2]];
                float u = Rnd(0f, 1f), v = Rnd(0f, 1f);
                if (u + v > 1f) { u = 1f - u; v = 1f - v; }
                Vector3 p = p0 + (p1 - p0) * u + (p2 - p0) * v;
                if (!Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 3f, mask, QueryTriggerInteraction.Ignore)) continue;
                if (hit.normal.y < 0.97f) continue;                                                            // level floor only
                if (Physics.Raycast(hit.point + Vector3.up * 0.3f, Vector3.up, 80f, mask, QueryTriggerInteraction.Ignore)) continue;   // open sky
                bool near = false;
                for (int k = 0; k < _count && !near; k++) near = (hit.point - _at[k]).sqrMagnitude < 3.5f * 3.5f;
                if (near) continue;
                // no higher than the floor around it (a low spot, or level): four points 1.2 m out
                float around = 0f; int found = 0;
                for (int k = 0; k < 4; k++)
                {
                    Vector3 o = Quaternion.Euler(0f, k * 90f + 45f, 0f) * Vector3.forward * 1.2f;
                    if (Physics.Raycast(hit.point + o + Vector3.up * 1f, Vector3.down, out RaycastHit h2, 2f, mask, QueryTriggerInteraction.Ignore)) { around += h2.point.y; found++; }
                }
                if (found < 3 || around / found < hit.point.y - 0.004f) continue;
                float size = Rnd(1.3f, 3.6f);
                _at[_count] = hit.point;
                _size[_count] = size;
                var go = new GameObject("Puddle " + _count);
                go.SetActive(false);     // as ImpactSystem: a projector enabled without its material registers an empty decal set
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(hit.point + Vector3.up * 0.05f, Quaternion.Euler(90f, Rnd(0f, 360f), 0f));
                var dp = go.AddComponent<DecalProjector>();
                dp.material = _material;
                dp.pivot = Vector3.zero;
                dp.size = new Vector3(size, size * Rnd(0.55f, 1f), 0.6f);
                dp.startAngleFade = 30f;
                dp.endAngleFade = 50f;
                dp.drawDistance = 70f;
                dp.fadeScale = 0.85f;
                dp.fadeFactor = 0f;
                _decals[_count] = dp;
                _count++;
            }
            Debug.Log($"[LR2] Puddles: {_count} placed ({tried} places looked at)");
        }

        /// <summary>
        /// Called by the weather every frame: shows the puddles with the wetness and drops rain rings into those near the
        /// camera (<paramref name="rain"/> 0..1).
        /// </summary>
        public void Tick(float wetness, float rain, Camera cam, ParticleSystem rings, ref ParticleSystem.EmitParams emit)
        {
            float shown = Mathf.Clamp01((wetness - 0.3f) / 0.45f);
            if (Mathf.Abs(shown - _shown) > 0.01f)
            {
                _shown = shown;
                for (int i = 0; i < _count; i++)
                {
                    var dp = _decals[i];
                    if (dp == null) continue;
                    bool on = shown > 0.01f;
                    if (dp.gameObject.activeSelf != on) dp.gameObject.SetActive(on);
                    if (!on) continue;
                    dp.fadeFactor = Mathf.Lerp(0.25f, 1f, shown);
                    float s = _size[i] * Mathf.Lerp(0.5f, 1f, shown);    // they grow as they fill
                    dp.size = new Vector3(s, s * (dp.size.y / Mathf.Max(dp.size.x, 0.01f)), dp.size.z);
                }
            }
            if (rings == null || cam == null || shown < 0.2f || rain < 0.05f) return;
            _rings += Time.deltaTime * 90f * rain * shown;
            Vector3 eye = cam.transform.position;
            while (_rings >= 1f)
            {
                _rings -= 1f;
                int i = _noise.Next(_count);
                if (i >= _count || (_at[i] - eye).sqrMagnitude > 22f * 22f) continue;
                float r = _size[i] * 0.42f * Mathf.Lerp(0.5f, 1f, shown) * Mathf.Sqrt(Rnd(0f, 1f)), a = Rnd(0f, Mathf.PI * 2f);
                emit.position = _at[i] + new Vector3(Mathf.Cos(a) * r, 0.03f, Mathf.Sin(a) * r);
                emit.velocity = Vector3.zero;
                rings.Emit(emit, 1);
            }
        }

        /// <summary>An uneven blob of water, opaque in the middle, with a soft, wandering edge and two or three lobes.</summary>
        private static Texture2D MakeTexture(int size, System.Random rnd)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false) { name = "LR2 puddle mask", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var px = new Color32[size * size];
            float ox = (float)rnd.NextDouble() * 100f, oy = (float)rnd.NextDouble() * 100f;
            Vector2[] lobes = new Vector2[3];
            for (int i = 0; i < 3; i++) lobes[i] = new Vector2((float)rnd.NextDouble() * 0.36f - 0.18f, (float)rnd.NextDouble() * 0.36f - 0.18f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size - 0.5f, v = (y + 0.5f) / size - 0.5f;
                    float d = 9f;
                    for (int i = 0; i < 3; i++) d = Mathf.Min(d, new Vector2(u - lobes[i].x, v - lobes[i].y).magnitude / (i == 0 ? 0.30f : 0.22f));
                    float wobble = (Mathf.PerlinNoise(ox + u * 5f, oy + v * 5f) - 0.5f) * 0.55f + (Mathf.PerlinNoise(ox + u * 17f, oy + v * 17f) - 0.5f) * 0.22f;
                    float a = Mathf.Clamp01((1f - (d + wobble)) / 0.22f);
                    float edge = Mathf.Clamp01(Mathf.Min(Mathf.Min(u + 0.5f, 0.5f - u), Mathf.Min(v + 0.5f, 0.5f - v)) / 0.06f);   // never a square's edge
                    a = a * a * (3f - 2f * a) * edge;
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_material != null) Destroy(_material);
            if (_texture != null) Destroy(_texture);
        }
    }
}
