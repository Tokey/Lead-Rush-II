using System.Collections;
using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// B306 (user 12-18: "maybe have water flowing"): water that runs off the map in rain and for about a minute after it.
    /// <list type="bullet">
    /// <item>Drips from roof, wall and container edges: a bead gathers at the edge, falls, and leaves a small ring where it lands.
    /// Heavy rain brings a second drop to many edges.</item>
    /// <item>Thin rivulets down the faces below those edges: a faint dark wet thread with bright beads that run down it.</item>
    /// </list>
    /// The places are found once with rays (spread over a few frames) and built into one still mesh. The shader
    /// <c>Hidden/LR2/RunOff</c> moves everything, so there is one draw call and no work per quad on the processor.
    /// Look only. Live play: on. Scripted runs: only with <c>-lr2RunOff</c>. <c>-lr2NoRunOff</c> turns it off.
    /// <c>-lr2RunOffGain X</c> makes it brighter or fainter (1).
    /// </summary>
    public sealed class LR2RunOff : MonoBehaviour
    {
        private const int MaxDrips = 700, MaxRivulets = 320, MaxSegments = 16;
        private const float Cell = 0.6f, Step = 0.3f, MinDrop = 2f;

        private static bool? s_enabled;
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoRunOff") && !Application.isMobilePlatform
            && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2RunOff"));
        private static LR2RunOff s_instance;
        private static float s_begin;
        private static readonly int IdRun = Shader.PropertyToID("_LR2RunOff");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; s_instance = null; s_begin = 0f; Hidden = false; }

        private Material _material;
        private Mesh _mesh;
        private MeshRenderer _view;
        private float _amount, _gain = 1f;
        private int _drips, _rivulets;
        private bool _ready, _dirty;

        private readonly List<Vector3> _pos = new List<Vector3>(), _anchor = new List<Vector3>();
        private readonly List<Vector4> _uv0 = new List<Vector4>(), _uv1 = new List<Vector4>(), _uv2 = new List<Vector4>();
        private Vector3[] _anchors, _normals;
        private Vector4[] _rank;

        public static string Describe() => s_instance == null ? "run-off not made" :
            $"run-off: {s_instance._drips} drip places, {s_instance._rivulets} rivulets, amount {s_instance._amount:0.00}, ready {s_instance._ready}";

        /// <summary>Picture runs: the places (drip: the way out from the wall is not known, so zero; rivulet: its face) and a switch.</summary>
        internal static bool Hidden;
        internal static IEnumerable<(Vector3 at, float low, Vector3 normal)> Places()
        {
            var i = s_instance;
            if (i == null || !i._ready) yield break;
            Vector3 last = Vector3.positiveInfinity;
            for (int q = 0; q < i._anchors.Length; q++)
            {
                var r = i._rank[q * 4];
                if (r.y > 0.8f || r.x == 1f) continue;
                if (r.x == 0f) yield return (i._anchors[q], r.z, Vector3.zero);
                else if (r.w == 0f && (i._anchors[q] - last).sqrMagnitude > 1f) { last = i._anchors[q]; yield return (last, last.y - r.z, i._normals[q]); }
            }
        }

        /// <summary>Called by the weather in every frame.</summary>
        public static void Tick(float rain, float wetness, float lit)
        {
            if (!Enabled) return;
            if (s_instance == null)
            {
                if (Time.frameCount < 5 || Time.timeSinceLevelLoad < 0.5f) return;
                var shader = Resources.Load<Shader>("LR2/LR2_RunOff");
                if (shader == null || !shader.isSupported) { Debug.LogWarning("[LR2] B306 run-off: shader Hidden/LR2/RunOff missing or not supported"); s_enabled = false; return; }
                s_instance = new GameObject("[LR2 Run Off]").AddComponent<LR2RunOff>();
                s_instance._material = new Material(shader) { name = "LR2 Run Off (runtime)", hideFlags = HideFlags.HideAndDontSave };
                s_instance._amount = s_begin;
                s_instance._gain = Mathf.Clamp(LR2RunFlags.Number("-lr2RunOffGain", 1f), 0f, 6f);
                s_instance._compare = LR2RunFlags.HasFlag("-lr2RunOffAB");
                s_instance.StartCoroutine(s_instance.Build());
            }
            s_instance.Show(rain, wetness, lit);
        }

        /// <summary>The water that runs off after so many seconds of this rain: it comes with the rain in about ten seconds and thins out
        /// over about a minute after it.</summary>
        internal static float After(float amount, float rain, float seconds)
        {
            float want = rain > 0.08f ? 0.35f + 0.65f * Mathf.Clamp01(rain) : 0f;
            return Mathf.MoveTowards(amount, want, seconds * (want > amount ? 0.1f : 1f / 60f));
        }

        /// <summary>A replay begins in the middle of a match, where the water runs already.</summary>
        internal static void Begin(float amount)
        {
            s_begin = amount;
            if (s_instance != null) s_instance._amount = amount;
        }

        private void Show(float rain, float wetness, float lit)
        {
            _amount = After(_amount, rain, Time.deltaTime);
            if (!_ready) return;
            if (_compare) Compare();
            // one upload a frame, however many pieces of a wall broke in it
            if (_dirty) { _dirty = false; _mesh.SetUVs(1, _rank); }
            float shown = _amount * Mathf.Clamp01((wetness - 0.2f) / 0.25f);
            bool on = shown > 0.01f && !Hidden;
            if (_view.enabled != on) _view.enabled = on;
            if (on) Shader.SetGlobalVector(IdRun, new Vector4(Time.time, shown, lit, _gain));
        }

        // -lr2RunOffAB: a storm, and the water is on and off in turns of half a second; the two mean frame times go to the log every 10 s
        private bool _compare;
        private int _turn = -1, _skip;
        private readonly double[] _sum = new double[2];
        private readonly int[] _count = new int[2];
        private float _nextReport;
        private void Compare()
        {
            if (_turn < 0) WeatherSystem.Instance?.ForceWeatherNow(WeatherKind.Thunderstorm);
            int turn = (int)(Time.unscaledTime * 2f);
            if (turn != _turn) { _turn = turn; Hidden = (turn & 1) == 0; _skip = 4; }
            if (_amount < 0.9f) { _nextReport = Time.unscaledTime + 10f; return; }
            // the frames right after the change still show the old state; long frames come from other things
            if (_skip-- > 0 || Time.unscaledDeltaTime > 0.04f) return;
            int k = Hidden ? 1 : 0;
            _sum[k] += Time.unscaledDeltaTime * 1000.0;
            _count[k]++;
            if (Time.unscaledTime < _nextReport || _count[0] == 0 || _count[1] == 0) return;
            _nextReport = Time.unscaledTime + 10f;
            Debug.Log(System.FormattableString.Invariant($"[LR2] B306 run-off cost: with {_sum[0] / _count[0]:0.000} ms ({_count[0]} frames), without {_sum[1] / _count[1]:0.000} ms ({_count[1]} frames)"));
        }

        /// <summary>A prop broke or a wall fell: what hung on it goes.</summary>
        public static void Invalidate(Bounds b)
        {
            var i = s_instance;
            if (i == null || !i._ready) return;
            b.Expand(0.3f);
            for (int q = 0; q < i._anchors.Length; q++)
            {
                if (!b.Contains(i._anchors[q])) continue;
                for (int c = 0; c < 4; c++) i._rank[q * 4 + c].y = 9f;
                i._dirty = true;
            }
        }

        private void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
            if (_material != null) Destroy(_material);
            if (_mesh != null) Destroy(_mesh);
        }

        // ------------------------------------------------------------------------------------------------ found once

        private static bool Down(Vector3 from, float far, out RaycastHit hit) =>
            Physics.Raycast(from, Vector3.down, out hit, far, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);

        // an unseen blocker must not drip
        private static bool Seen(Collider c) => c.GetComponentInChildren<Renderer>() != null || c.GetComponentInParent<Renderer>() != null;

        private IEnumerator Build()
        {
            yield return null;
            var tri = NavMesh.CalculateTriangulation();
            if (tri.vertices == null || tri.vertices.Length == 0) { Debug.Log("[LR2] B306 run-off: no floor mesh on this map"); yield break; }
            var map = new Bounds(tri.vertices[0], Vector3.zero);
            foreach (var v in tri.vertices) map.Encapsulate(v);
            map.Expand(new Vector3(3f, 0f, 3f));
            float top = map.max.y + 30f, far = top - map.min.y + 5f;
            int nx = Mathf.Min(400, Mathf.CeilToInt(map.size.x / Cell) + 1), nz = Mathf.Min(400, Mathf.CeilToInt(map.size.z / Cell) + 1);
            var height = new float[nx * nz];
            int rays = 0;
            for (int z = 0; z < nz; z++)
                for (int x = 0; x < nx; x++)
                {
                    var from = new Vector3(map.min.x + x * Cell, top, map.min.z + z * Cell);
                    height[z * nx + x] = Down(from, far, out var h) && Seen(h.collider) ? h.point.y : float.MinValue;
                    if (++rays % 800 == 0) yield return null;
                }

            // an edge: one cell stands at least 2 m above the next
            var edges = new List<(Vector3 at, Vector3 outward)>();
            var taken = new HashSet<Vector3Int>();
            for (int z = 0; z < nz; z++)
                for (int x = 0; x < nx; x++)
                    for (int d = 0; d < 4; d++)
                    {
                        int ox = d == 0 ? 1 : d == 1 ? -1 : 0, oz = d == 2 ? 1 : d == 3 ? -1 : 0;
                        int x2 = x + ox, z2 = z + oz;
                        if (x2 < 0 || z2 < 0 || x2 >= nx || z2 >= nz) continue;
                        float hi = height[z * nx + x], lo = height[z2 * nx + x2];
                        if (hi == float.MinValue || lo == float.MinValue || hi - lo < MinDrop) continue;
                        var a = new Vector3(map.min.x + x * Cell, top, map.min.z + z * Cell);
                        var outward = new Vector3(ox, 0f, oz);
                        float inner = 0f, outer = Cell, y = hi;
                        for (int k = 0; k < 5; k++)
                        {
                            float mid = (inner + outer) * 0.5f;
                            if (Down(a + outward * mid, far, out var h) && h.point.y > hi - 0.5f) { inner = mid; y = h.point.y; }
                            else outer = mid;
                            rays++;
                        }
                        var edge = new Vector3(a.x, y, a.z) + outward * (outer + 0.025f);
                        if (y - map.min.y > 16f) continue;
                        if (taken.Add(new Vector3Int(Mathf.FloorToInt(edge.x / 0.45f), Mathf.FloorToInt(edge.y), Mathf.FloorToInt(edge.z / 0.45f))))
                            edges.Add((edge, outward));
                        if (rays % 800 < 5) yield return null;
                    }

            var rng = new System.Random(WallBreach.StableHash(gameObject.scene.name) & 0x7FFFFFFF);
            for (int i = edges.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (edges[i], edges[j]) = (edges[j], edges[i]);
            }

            var path = new List<(Vector3 at, Vector3 normal)>(MaxSegments + 1);
            int done = 0;
            foreach (var (at, outward) in edges)
            {
                if (++done % 60 == 0) yield return null;
                if (_drips >= MaxDrips && _rivulets >= MaxRivulets) break;
                // a little along the edge, so that the places do not stand in the rows of the rays
                Vector3 along = new Vector3(-outward.z, 0f, outward.x);
                Vector3 p = at + along * ((float)rng.NextDouble() - 0.5f) * 0.4f;
                p.y -= 0.03f;
                if (_drips < MaxDrips && Down(p, 20f, out var ground) && p.y - ground.point.y > 1.2f
                    && NavMesh.SamplePosition(ground.point, out _, 3f, NavMesh.AllAreas))
                {
                    AddDrip(p, ground.point.y + 0.008f, rng);
                    _drips++;
                }
                if (_rivulets < MaxRivulets && rng.NextDouble() < 0.6 && Face(p, outward, path))
                {
                    AddRivulet(path, rng);
                    _rivulets++;
                }
            }
            Finish(map);
        }

        /// <summary>The face under an edge, followed downward in short steps (walls and steep slopes).</summary>
        private static bool Face(Vector3 edge, Vector3 outward, List<(Vector3, Vector3)> path)
        {
            path.Clear();
            Vector3 from = edge + outward * 0.5f + Vector3.down * 0.04f;
            if (!Physics.Raycast(from, -outward, out var hit, 0.9f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return false;
            if (Vector3.Dot(hit.normal, outward) < 0.6f || !Seen(hit.collider)) return false;
            if (!NavMesh.SamplePosition(new Vector3(hit.point.x, hit.point.y - 2f, hit.point.z), out _, 6f, NavMesh.AllAreas)) return false;
            path.Add((hit.point + hit.normal * 0.007f, hit.normal));
            for (int s = 0; s < MaxSegments; s++)
            {
                var (p, n) = path[path.Count - 1];
                Vector3 flat = new Vector3(n.x, 0f, n.z).normalized;
                Vector3 o = p + flat * 0.4f + Vector3.down * Step;
                if (!Physics.Raycast(o, -flat, out var next, 0.8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) break;
                if (Mathf.Abs(next.distance - 0.4f) > 0.14f || Vector3.Dot(next.normal, flat) < 0.55f) break;
                path.Add((next.point + next.normal * 0.007f, next.normal));
            }
            return path.Count >= 4;
        }

        private void Quad(Vector3 anchor, float phase, float speed, float type, float rank, float extra, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3,
            float s0, float s1, Vector4 n0, Vector4 n1)
        {
            _anchor.Add(anchor);
            for (int c = 0; c < 4; c++)
            {
                bool low = c >= 2;
                _pos.Add(c == 0 ? p0 : c == 1 ? p1 : c == 2 ? p2 : p3);
                _uv0.Add(new Vector4(c == 0 || c == 3 ? -1f : 1f, low ? 1f : 0f, phase, speed));
                _uv1.Add(new Vector4(type, rank, extra, low ? s1 : s0));
                _uv2.Add(low ? n1 : n0);
            }
        }

        private void AddDrip(Vector3 p, float ground, System.Random rng)
        {
            for (int drop = 0; drop < 2; drop++)
            {
                float phase = (float)rng.NextDouble(), speed = (float)rng.NextDouble();
                // the second drop of a place only comes in heavy rain
                float rank = drop == 0 ? (float)rng.NextDouble() * 0.85f : 0.6f + (float)rng.NextDouble() * 0.6f;
                Quad(p, phase, speed, 0f, rank, ground, p, p, p, p, 0f, 0f, Vector4.zero, Vector4.zero);
                Quad(p, phase, speed, 1f, rank, ground, p, p, p, p, 0f, 0f, Vector4.zero, Vector4.zero);
            }
        }

        private void AddRivulet(List<(Vector3 at, Vector3 normal)> path, System.Random rng)
        {
            float phase = (float)rng.NextDouble(), speed = (float)rng.NextDouble(), rank = (float)rng.NextDouble() * 0.9f;
            float half = Mathf.Lerp(0.018f, 0.035f, (float)rng.NextDouble());
            float length = 0f;
            for (int i = 1; i < path.Count; i++) length += Vector3.Distance(path[i - 1].at, path[i].at);
            float s = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                var (a, na) = path[i - 1];
                var (b, nb) = path[i];
                Vector3 sa = Vector3.Cross(Vector3.up, na).normalized * half, sb = Vector3.Cross(Vector3.up, nb).normalized * half;
                float s1 = s + Vector3.Distance(a, b);
                Quad(a, phase, speed, 2f, rank, length, a - sa, a + sa, b + sb, b - sb, s, s1,
                    new Vector4(na.x, na.y, na.z, half), new Vector4(nb.x, nb.y, nb.z, half));
                s = s1;
            }
        }

        private void Finish(Bounds map)
        {
            if (_anchor.Count == 0) { Debug.Log("[LR2] B306 run-off: no edge found on this map"); return; }
            var index = new int[_anchor.Count * 6];
            for (int q = 0; q < _anchor.Count; q++)
            {
                index[q * 6] = q * 4; index[q * 6 + 1] = q * 4 + 1; index[q * 6 + 2] = q * 4 + 2;
                index[q * 6 + 3] = q * 4; index[q * 6 + 4] = q * 4 + 2; index[q * 6 + 5] = q * 4 + 3;
            }
            _mesh = new Mesh { name = "LR2 run-off", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
            _anchors = _anchor.ToArray();
            _rank = _uv1.ToArray();
            _normals = new Vector3[_anchors.Length];
            for (int q = 0; q < _normals.Length; q++) _normals[q] = _uv2[q * 4];
            _mesh.SetVertices(_pos);
            _mesh.SetUVs(0, _uv0);
            _mesh.SetUVs(1, _rank);
            _mesh.SetUVs(2, _uv2);
            _mesh.SetTriangles(index, 0, false);
            map.Expand(60f);
            _mesh.bounds = map;                  // the mesh is in world places and this object stays at the origin
            _pos.Clear(); _anchor.Clear(); _uv0.Clear(); _uv1.Clear(); _uv2.Clear();

            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _view = gameObject.AddComponent<MeshRenderer>();
            _view.sharedMaterial = _material;
            _view.shadowCastingMode = ShadowCastingMode.Off;
            _view.receiveShadows = false;
            _view.lightProbeUsage = LightProbeUsage.Off;
            _view.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _view.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            _view.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            _view.enabled = false;
            _ready = true;
            Debug.Log("[LR2] B306 " + Describe());
        }
    }
}
