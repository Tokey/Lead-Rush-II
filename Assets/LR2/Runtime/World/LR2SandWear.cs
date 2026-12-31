using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// B220: bags wear down under fire. A round that goes into the side of a sack lets the filling run out of the hole for a
    /// second or two, a little heap grows where it lands, and after several hits the sacks sag a little. Look only: the collider,
    /// the cover height and the NavMesh stay as they are, and nothing is logged. A bag is a prop with sack cloth (the salt sacks on
    /// the Saltworks pallets) or with "sandbag" in its name. Lit meshes with the project's plain materials, no new shader.
    /// Live play: on. Scripted runs: only with <c>-lr2SandWear</c>. <c>-lr2NoSandWear</c> turns it off.
    /// </summary>
    public sealed class LR2SandWear : MonoBehaviour
    {
        private const int Streams = 6, Heaps = 14, Grains = 170;
        private const float MaxSag = 0.07f;

        public sealed class Bag
        {
            internal Transform[] parts;
            internal Vector3[] place, scale;
            internal float[] foot;
            internal Material grain;
            internal float floorY, sag, sagWanted;
        }

        private sealed class Stream
        {
            public GameObject go;
            public Mesh mesh;
            public MeshRenderer view;
            public readonly Vector3[] verts = new Vector3[Grains * 4], normals = new Vector3[Grains * 4];
            public Transform prop;
            public Vector3 way;
            public float started, lasts, fall, ground;
            public bool on;
            public int heap;
        }

        private sealed class Heap
        {
            public GameObject go;
            public MeshRenderer view;
            public Transform prop, support;
            public float size, now;
        }

        private static bool? s_enabled;
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoSandWear") && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2SandWear"));
        private static LR2SandWear s_instance;
        private static readonly Dictionary<Material, Material> s_grain = new Dictionary<Material, Material>(4);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; s_instance = null; s_grain.Clear(); }

        private readonly Stream[] _streams = new Stream[Streams];
        private readonly Heap[] _heaps = new Heap[Heaps];
        private readonly List<Bag> _sagging = new List<Bag>(16);
        private Mesh _heapMesh;
        private int _nextStream, _nextHeap;

        /// <summary>The bag parts of a prop, or null when it is no bag. Asked once per prop, at its first hit.</summary>
        public static Bag Find(Transform prop)
        {
            if (!Enabled) return null;
            bool named = prop.name.IndexOf("sandbag", System.StringComparison.OrdinalIgnoreCase) >= 0;
            var parts = new List<Transform>();
            var foot = new List<float>();
            Material cloth = null;
            float floor = float.MaxValue;
            foreach (var r in prop.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled) continue;
                Material sack = null;
                foreach (var m in r.sharedMaterials)
                    if (m != null && (m.name.Contains("RS_Sack") || m.name.IndexOf("sandbag", System.StringComparison.OrdinalIgnoreCase) >= 0)) sack = m;
                if (sack == null && !named) continue;
                cloth = sack != null ? sack : r.sharedMaterial;
                floor = Mathf.Min(floor, r.bounds.min.y);
                // only a child is ever squashed: the prop itself carries the collider
                if (r.transform == prop || r.GetComponentInChildren<Collider>() != null) continue;
                parts.Add(r.transform);
                foot.Add(r.localBounds.min.y);
            }
            if (cloth == null) return null;
            var bag = new Bag { parts = parts.ToArray(), foot = foot.ToArray(), place = new Vector3[parts.Count], scale = new Vector3[parts.Count], floorY = floor, grain = Grain(cloth, named) };
            for (int i = 0; i < parts.Count; i++) { bag.place[i] = parts[i].localPosition; bag.scale[i] = parts[i].localScale; }
            return bag;
        }

        // the sack material again in the colour of what is inside: sand in sandbags, pale salt on the salt works
        private static Material Grain(Material cloth, bool sand)
        {
            if (s_grain.TryGetValue(cloth, out var have) && have != null) return have;
            var m = new Material(cloth) { name = "LR2 grain (runtime)", hideFlags = HideFlags.DontSave };
            Color c = sand || cloth.name.IndexOf("sandbag", System.StringComparison.OrdinalIgnoreCase) >= 0
                ? new Color(0.55f, 0.43f, 0.27f) : new Color(0.72f, 0.69f, 0.62f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.08f);
            s_grain[cloth] = m;
            return m;
        }

        /// <summary>A round went into a bag. <paramref name="worn"/> is the share of its health that is gone.</summary>
        public static void Hit(Bag bag, Transform prop, Vector3 point, Vector3 normal, float worn)
        {
            if (bag == null || !Enabled) return;
            if (s_instance == null) s_instance = new GameObject("[LR2 Sand Wear]").AddComponent<LR2SandWear>();
            s_instance.Take(bag, prop, point, normal, worn);
        }

        /// <summary>The prop came apart: its streams stop and the heaps that lay on it go.</summary>
        public static void Broke(Transform prop)
        {
            var w = s_instance;
            if (w == null) return;
            foreach (var s in w._streams)
                if (s != null && s.on && s.prop == prop) { s.on = false; s.view.enabled = false; }
            foreach (var h in w._heaps)
                if (h != null && h.support != null && h.support.IsChildOf(prop)) { h.view.enabled = false; h.support = null; }
        }

        private void Take(Bag bag, Transform prop, Vector3 point, Vector3 normal, float worn)
        {
            bag.sagWanted = MaxSag * Mathf.SmoothStep(0f, 1f, worn);
            if (bag.parts.Length > 0 && !_sagging.Contains(bag)) _sagging.Add(bag);

            // no stream out of the top, nor out of the wooden pallet under the sacks
            if (normal.y > 0.6f || normal.y < -0.6f || point.y < bag.floorY + 0.15f) return;
            Vector3 flat = new Vector3(normal.x, 0f, normal.z).normalized;
            Vector3 mouth = point + flat * 0.012f;
            const float Out = 0.32f;
            if (!Physics.Raycast(mouth + flat * 0.05f, Vector3.down, out var ground, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return;
            float halfG = 0.5f * LR2.Core.LR2World.Gravity;
            float fall = Mathf.Sqrt(Mathf.Max(0.02f, mouth.y - ground.point.y) / halfG);
            // where the stream comes down may be lower than right below the hole (a shelf edge)
            Vector3 land = mouth + flat * (Out * fall);
            if (Physics.Raycast(new Vector3(land.x, mouth.y, land.z), Vector3.down, out var there, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                ground = there;
                fall = Mathf.Sqrt(Mathf.Max(0.02f, mouth.y - ground.point.y) / halfG);
                land = mouth + flat * (Out * fall);
            }

            var s = _streams[_nextStream] ?? (_streams[_nextStream] = NewStream());
            _nextStream = (_nextStream + 1) % Streams;
            s.prop = prop;
            s.way = flat * Out;
            s.started = Time.time;
            s.lasts = Random.Range(1.2f, 2f);
            s.fall = fall;
            s.ground = ground.point.y - mouth.y;
            s.on = true;
            s.go.transform.position = mouth;
            s.view.sharedMaterial = bag.grain;
            s.mesh.bounds = new Bounds(new Vector3(0f, s.ground * 0.5f, 0f), new Vector3(1.4f, -s.ground + 0.4f, 1.4f));
            s.view.enabled = false;
            // grains tumble, so their normals need not be exact: out of the sack, up and to both sides
            Vector3 across = new Vector3(-flat.z, 0f, flat.x);
            for (int i = 0; i < Grains; i++)
            {
                s.normals[i * 4] = (flat + Vector3.up).normalized;
                s.normals[i * 4 + 1] = (flat + across * 0.7f + Vector3.up * 0.3f).normalized;
                s.normals[i * 4 + 2] = (flat - across * 0.7f + Vector3.up * 0.3f).normalized;
                s.normals[i * 4 + 3] = flat;
            }
            s.mesh.normals = s.normals;

            // a heap near enough takes more; else a new one (the oldest goes)
            int found = -1;
            for (int i = 0; i < Heaps && found < 0; i++)
            {
                var h = _heaps[i];
                if (h != null && h.view.enabled && h.prop == prop && (h.go.transform.position - new Vector3(land.x, ground.point.y, land.z)).sqrMagnitude < 0.12f * 0.12f) found = i;
            }
            if (found < 0)
            {
                found = _nextHeap;
                _nextHeap = (_nextHeap + 1) % Heaps;
                var h = _heaps[found] ?? (_heaps[found] = NewHeap());
                h.prop = prop;
                h.support = ground.transform;
                h.now = 0f;
                h.size = 0f;
                h.go.transform.SetPositionAndRotation(new Vector3(land.x, ground.point.y + 0.002f, land.z),
                    Quaternion.FromToRotation(Vector3.up, ground.normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                h.view.enabled = false;
            }
            var heap = _heaps[found];
            heap.view.sharedMaterial = bag.grain;
            heap.size = Mathf.Min(0.19f, heap.size + Random.Range(0.08f, 0.11f));
            s.heap = found;
        }

        private void Update()
        {
            float now = Time.time, dt = Time.deltaTime;
            for (int i = _sagging.Count - 1; i >= 0; i--)
            {
                var b = _sagging[i];
                b.sag = Mathf.MoveTowards(b.sag, b.sagWanted, dt * 0.08f);
                for (int k = 0; k < b.parts.Length; k++)
                {
                    var t = b.parts[k];
                    if (t == null) continue;
                    // squashed toward its foot, so the bottom stays where it stands
                    t.localScale = new Vector3(b.scale[k].x, b.scale[k].y * (1f - b.sag), b.scale[k].z);
                    t.localPosition = b.place[k] + new Vector3(0f, b.foot[k] * b.scale[k].y * b.sag, 0f);
                }
                if (b.sag == b.sagWanted) _sagging.RemoveAt(i);
            }
            foreach (var s in _streams)
            {
                if (s == null || !s.on) continue;
                float age = now - s.started;
                if (age > s.lasts + s.fall) { s.on = false; s.view.enabled = false; continue; }
                Pour(s, age);
                var h = _heaps[s.heap];
                if (h == null || h.prop != s.prop || age < s.fall) continue;
                h.now = Mathf.MoveTowards(h.now, h.size, dt * 0.11f / s.lasts);
                if (h.now <= 0.005f) continue;
                h.go.transform.localScale = new Vector3(h.now, h.now * 0.45f, h.now);
                if (!h.view.enabled) h.view.enabled = true;
            }
        }

        // each grain falls from the hole again and again while the stream lasts; thinner toward its end
        private static void Pour(Stream s, float age)
        {
            var v = s.verts;
            Vector3 side = new Vector3(-s.way.z, 0f, s.way.x).normalized;
            for (int i = 0; i < Grains; i++)
            {
                float h1 = Frac(i * 0.754877f), h2 = Frac(i * 0.569840f), h3 = Frac(i * 0.414214f);
                float t = Frac(age / s.fall + h1) * s.fall;
                float born = age - t;
                Vector3 p = Vector3.zero, along = Vector3.zero, a = Vector3.zero, b = Vector3.zero;
                if (born >= 0f && born <= s.lasts && h3 >= Mathf.InverseLerp(s.lasts * 0.6f, s.lasts, born))
                {
                    float spread = 0.004f + 0.035f * t;
                    float grav = LR2.Core.LR2World.Gravity;
                    p = s.way * t + side * ((h2 - 0.5f) * spread) + new Vector3(0f, -0.5f * grav * t * t + (h3 - 0.5f) * 0.008f, 0f);
                    Vector3 speed = s.way + new Vector3(0f, -grav * t, 0f);
                    float fast = speed.magnitude;
                    along = speed / Mathf.Max(0.01f, fast) * Mathf.Max(0.007f, fast * 0.01f);
                    float w = 0.0028f + 0.0026f * h2;
                    a = side * w;
                    b = Vector3.Cross(side, speed / Mathf.Max(0.01f, fast)) * w;
                }
                int o = i * 4;
                v[o] = p + along; v[o + 1] = p + a; v[o + 2] = p - a * 0.5f + b; v[o + 3] = p - a * 0.5f - b;
            }
            s.mesh.SetVertices(v);
            if (!s.view.enabled) s.view.enabled = true;
        }

        private static float Frac(float x) => x - Mathf.Floor(x);

        private MeshRenderer View(GameObject go, Mesh mesh)
        {
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            r.enabled = false;
            return r;
        }

        private Stream NewStream()
        {
            var s = new Stream { go = new GameObject("Grain stream"), mesh = new Mesh { name = "LR2 grain stream", hideFlags = HideFlags.DontSave } };
            var tri = new int[Grains * 12];
            int[] face = { 0, 2, 1, 0, 3, 2, 0, 1, 3, 1, 2, 3 };
            for (int i = 0; i < Grains; i++)
            {
                for (int k = 0; k < 12; k++) tri[i * 12 + k] = i * 4 + face[k];
            }
            s.mesh.MarkDynamic();
            s.mesh.vertices = s.verts;
            s.mesh.normals = s.normals;
            // the sack material has a normal map: without tangents and UVs the lit shader has no frame to read it in
            var tangents = new Vector4[Grains * 4];
            var uv = new Vector2[Grains * 4];
            for (int i = 0; i < tangents.Length; i++)
            {
                tangents[i] = new Vector4(0f, 0f, 1f, 1f);
                uv[i] = (i & 3) == 0 ? Vector2.zero : (i & 3) == 1 ? new Vector2(0.02f, 0f) : (i & 3) == 2 ? new Vector2(0f, 0.02f) : new Vector2(0.02f, 0.02f);
            }
            s.mesh.tangents = tangents;
            s.mesh.uv = uv;
            s.mesh.triangles = tri;
            s.view = View(s.go, s.mesh);
            return s;
        }

        private Heap NewHeap()
        {
            if (_heapMesh == null) _heapMesh = HeapMesh();
            var h = new Heap { go = new GameObject("Grain heap") };
            h.view = View(h.go, _heapMesh);
            return h;
        }

        // a low uneven cone of radius 1 and height 1
        private static Mesh HeapMesh()
        {
            const int Around = 28;
            float[] radius = { 0.22f, 0.55f, 0.85f, 1.15f }, high = { 0.88f, 0.52f, 0.17f, 0f };
            var rng = new System.Random(220);
            var v = new List<Vector3> { Vector3.up };
            var tri = new List<int>();
            for (int ring = 0; ring < radius.Length; ring++)
                for (int k = 0; k < Around; k++)
                {
                    float a = (k + ring * 0.5f) * Mathf.PI * 2f / Around, r = radius[ring] * (1f + 0.07f * Mathf.Sin(a * 2f + 1f) + 0.05f * Mathf.Sin(a * 3f + 4f) + 0.05f * ((float)rng.NextDouble() - 0.5f));
                    v.Add(new Vector3(Mathf.Cos(a) * r, high[ring] * (0.94f + 0.12f * (float)rng.NextDouble()), Mathf.Sin(a) * r));
                }
            for (int k = 0; k < Around; k++)
            {
                int n = (k + 1) % Around;
                tri.Add(0); tri.Add(1 + n); tri.Add(1 + k);
                for (int ring = 0; ring < radius.Length - 1; ring++)
                {
                    int i = 1 + ring * Around, j = i + Around;
                    tri.Add(i + k); tri.Add(i + n); tri.Add(j + k);
                    tri.Add(i + n); tri.Add(j + n); tri.Add(j + k);
                }
            }
            var m = new Mesh { name = "LR2 grain heap", hideFlags = HideFlags.DontSave };
            m.SetVertices(v);
            m.SetTriangles(tri, 0);
            var uv = new List<Vector2>(v.Count);
            foreach (var p in v) uv.Add(new Vector2(p.x, p.z) * 0.5f);   // flat from above, for the sack material's maps
            m.SetUVs(0, uv);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        private void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
            foreach (var s in _streams) if (s != null) Destroy(s.mesh);
            if (_heapMesh != null) Destroy(_heapMesh);
        }
    }
}
