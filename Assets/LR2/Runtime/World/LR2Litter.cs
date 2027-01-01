using System.Collections;
using System.Collections.Generic;
using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// B290, parts 1.3 and 3.2: loose paper and dry leaves on the ground of every map. They lie in small heaps, mostly along walls.
    /// The wind takes some of them for a hop in the open, a soldier who runs past pulls them along, a shot close over the ground, a
    /// round that strikes beside them and a blast throw them up; then they sail down, turning, and lie still again. In the rain they
    /// stick to the ground and only a blast moves them.
    /// Every scrap is a small bent sheet with a real outline (no cut-out material) on its own object, so the upscaler knows how it
    /// moves. No physics bodies: a scrap in the air costs a few sums and a ray eight times a second, one that lies costs nothing.
    /// Look only: bots do not see it and nothing is logged. Off with <c>-lr2NoLitter</c>; scripted runs need <c>-lr2Litter</c>.
    /// </summary>
    public sealed class LR2Litter : MonoBehaviour
    {
        private const int Most = 210, MostFlying = 48;
        private const float DrawTo = 38f;
        private const float Sail = 1.25f;                 // m/s, how fast a flat sheet comes down
        private const float RayEvery = 0.125f;

        private sealed class Scrap
        {
            public Transform body;
            public MeshRenderer view;
            public Vector3 home, at;
            public Quaternion lies;                       // at home
            public bool leaf, open;                       // open: under the sky, so wind and rain reach it
            // in the air
            public bool flies;
            public Vector3 speed, axis;
            public float turn, phase, floor, nextRay, landed;
            public Vector3 floorNormal;
        }

        public static LR2Litter Instance { get; private set; }
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoLitter") && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Litter"));
        private static bool? s_enabled;

        private readonly List<Scrap> _all = new List<Scrap>(Most);
        private readonly List<Scrap> _flying = new List<Scrap>(MostFlying);
        private readonly Dictionary<Combatant, Vector3> _was = new Dictionary<Combatant, Vector3>();
        private Mesh[] _paper, _leaf;
        private Material _mat;
        private Texture2D _look;
        private System.Random _rng;
        private int _drawAt, _windAt, _thrown;
        private float _windNext, _stepNext, _stepLast;
        private bool _ready;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; Instance = null; }

        /// <summary>Called when a match starts, next to the other small effects of a map.</summary>
        public static void Ensure()
        {
            if (Instance != null || !Enabled) return;
            new GameObject("[LR2 Litter]") { layer = LR2Layers.Debris }.AddComponent<LR2Litter>();
        }

        /// <summary>For the checks.</summary>
        public static string Describe()
        {
            if (Instance == null) return "litter off";
            int leaves = 0, open = 0, seen = 0;
            foreach (var s in Instance._all) { if (s.leaf) leaves++; if (s.open) open++; if (s.view.enabled) seen++; }
            return $"litter: {Instance._all.Count} scraps ({leaves} leaves, {open} in the open), {seen} near, {Instance._flying.Count} in the air, {Instance._thrown} thrown up so far";
        }

        /// <summary>For the picture runs: where scraps lie.</summary>
        internal static IEnumerable<Vector3> Places()
        {
            if (Instance == null) yield break;
            foreach (var s in Instance._all) yield return s.at;
        }

        /// <summary>For the picture runs: a blast here, without its damage and its smoke.</summary>
        internal static void TestBlast(Vector3 at)
        {
            if (Instance != null) Instance.OnNoise(new NoiseEvent { position = at, type = NoiseType.Explosion });
        }

        private void Awake() => Instance = this;

        private IEnumerator Start()
        {
            // the map sets itself up in the first frames: dumpsters, shelters, railings
            yield return null;
            yield return null;
            yield return null;
            var shader = Shader.Find("HDRP/Lit");
            if (shader == null) { enabled = false; yield break; }
            _rng = new System.Random(WallBreach.StableHash(gameObject.scene.name + " litter") & 0x7FFFFFFF);
            _look = Look();
            _mat = new Material(shader) { name = "LR2 litter (runtime)", hideFlags = HideFlags.DontSave, enableInstancing = true };
            _mat.SetTexture("_BaseColorMap", _look);
            _mat.SetColor("_BaseColor", Color.white);
            _mat.SetFloat("_Metallic", 0f);
            _mat.SetFloat("_Smoothness", 0.12f);
            _paper = new Mesh[5];
            _leaf = new Mesh[4];
            for (int i = 0; i < _paper.Length; i++) _paper[i] = Sheet(false, i);
            for (int i = 0; i < _leaf.Length; i++) _leaf[i] = Sheet(true, i);
            Scatter();
            GameEvents.ShotFired += OnShot;
            GameEvents.Noise += OnNoise;
            _ready = true;
            Debug.Log("[LR2] B290 " + Describe());
        }

        private void OnDestroy()
        {
            GameEvents.ShotFired -= OnShot;
            GameEvents.Noise -= OnNoise;
            if (Instance == this) Instance = null;
            if (_mat != null) Destroy(_mat);
            if (_look != null) Destroy(_look);
            if (_paper != null) foreach (var m in _paper) if (m != null) Destroy(m);
            if (_leaf != null) foreach (var m in _leaf) if (m != null) Destroy(m);
        }

        // own numbers: the match's own draws stay as they are
        private float R(float a, float b) => a + (b - a) * (float)_rng.NextDouble();

        // ------------------------------------------------------------------------------------------------ where they lie

        private void Scatter()
        {
            var tri = NavMesh.CalculateTriangulation();
            int count = tri.indices.Length / 3;
            if (count == 0) return;
            // big triangles get more
            var sum = new float[count];
            float all = 0f;
            for (int t = 0; t < count; t++)
            {
                Vector3 a = tri.vertices[tri.indices[t * 3]], b = tri.vertices[tri.indices[t * 3 + 1]], c = tri.vertices[tri.indices[t * 3 + 2]];
                all += Vector3.Cross(b - a, c - a).magnitude;
                sum[t] = all;
            }
            for (int tries = 0; tries < 400 && _all.Count < Most; tries++)
            {
                int t = System.Array.BinarySearch(sum, R(0f, all));
                t = Mathf.Clamp(t < 0 ? ~t : t, 0, count - 1) * 3;
                float u = R(0f, 1f), v = R(0f, 1f);
                if (u + v > 1f) { u = 1f - u; v = 1f - v; }
                Vector3 v0 = tri.vertices[tri.indices[t]];
                Vector3 p = v0 + (tri.vertices[tri.indices[t + 1]] - v0) * u + (tri.vertices[tri.indices[t + 2]] - v0) * v + Vector3.up * 0.35f;
                // the wind has carried them against something
                float to = R(0f, 360f);
                Vector3 way = Quaternion.Euler(0f, to, 0f) * Vector3.forward;
                bool wall = Physics.Raycast(p, way, out var side, 5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) && Mathf.Abs(side.normal.y) < 0.3f;
                if (wall) p = side.point + side.normal * R(0.18f, 0.5f);
                else if (R(0f, 1f) < 0.6f) continue;
                bool open = !LR2Audio.IsIndoors(p);
                bool leaves = open && R(0f, 1f) < 0.55f;
                int n = leaves ? _rng.Next(3, 8) : _rng.Next(1, 4);
                Vector3 along = wall ? Vector3.Cross(side.normal, Vector3.up).normalized : way;
                Vector3 off = wall ? side.normal : Vector3.Cross(way, Vector3.up);
                for (int i = 0; i < n && _all.Count < Most; i++)
                {
                    Vector3 q = p + along * R(-0.75f, 0.75f) + off * (wall ? R(0f, 0.45f) : R(-0.6f, 0.6f));
                    if (!Floor(q, 1.2f, out var hit)) continue;
                    Put(hit, leaves, open);
                }
            }
        }

        /// <summary>Ground that stays: level, no water, nothing that can break or be driven away.</summary>
        private static bool Floor(Vector3 from, float down, out RaycastHit hit) =>
            Physics.Raycast(from, Vector3.down, out hit, down, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.9f
            && hit.collider.gameObject.layer != LR2Layers.Water && hit.collider.attachedRigidbody == null && !WallBreach.Owners.ContainsKey(hit.collider)
            && hit.collider.GetComponentInParent<DestructibleProp>() == null && hit.collider.GetComponentInParent<LR2DumpsterPart>() == null;

        private void Put(RaycastHit hit, bool leaf, bool open)
        {
            var go = new GameObject(leaf ? "leaf" : "paper") { layer = LR2Layers.Debris };
            go.transform.SetParent(transform, false);
            var set = leaf ? _leaf : _paper;
            go.AddComponent<MeshFilter>().sharedMesh = set[_rng.Next(set.Length)];
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
            r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            r.enabled = false;
            float size = leaf ? R(0.75f, 1.35f) : R(0.8f, 1.1f);
            go.transform.localScale = Vector3.one * size;
            var s = new Scrap { body = go.transform, view = r, leaf = leaf, open = open, phase = R(0f, 6.28f) };
            s.at = s.home = hit.point + hit.normal * 0.004f;
            s.lies = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0f, R(0f, 360f), 0f);
            go.transform.SetPositionAndRotation(s.at, s.lies);
            _all.Add(s);
        }

        // ------------------------------------------------------------------------------------------------ what moves them

        private void OnShot(ShotEvent e)
        {
            if (!_ready || Hidden(e.origin)) return;
            Vector3 dir = (e.roundDirection.sqrMagnitude > 0.5f ? e.roundDirection : e.direction).normalized;
            Vector3 gas = e.origin + dir * 0.8f;                       // the gas goes ahead of the muzzle
            foreach (var s in _all)
            {
                Vector3 d = s.at - gas;
                float far = d.magnitude;
                if (far > 1.5f) continue;
                float k = (1f - far / 1.5f) * (e.suppressed ? 0.5f : 1f) * (Stuck(s) ? 0.3f : 1f);
                if (k > 0.2f) Throw(s, (d / Mathf.Max(0.1f, far) + dir * 0.6f) * (3.2f * k) + Vector3.up * (1.6f * k));
            }
        }

        private void OnNoise(NoiseEvent e)
        {
            if (!_ready || (e.type != NoiseType.Explosion && e.type != NoiseType.Impact) || Hidden(e.position)) return;
            bool blast = e.type == NoiseType.Explosion;
            float reach = blast ? 6.5f : 0.45f;
            foreach (var s in _all)
            {
                Vector3 d = s.at - e.position;
                float far = d.magnitude;
                if (far > reach) continue;
                float k = 1f - far / reach;
                if (Stuck(s)) k *= blast ? 0.6f : 0.2f;
                if (k < 0.12f) continue;
                if (blast && Physics.Linecast(e.position + Vector3.up * 0.3f, s.at + Vector3.up * 0.1f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                d.y = 0f;
                Vector3 away = d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward;
                Throw(s, blast ? away * (13f * k * R(0.6f, 1.1f)) + Vector3.up * (1.5f + 6f * k * R(0.6f, 1.2f)) : away * R(0.3f, 1.1f) + Vector3.up * R(0.8f, 1.8f));
            }
        }

        /// <summary>Whoever runs past drags air along behind his legs.</summary>
        private void Soldiers(float dt)
        {
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null) continue;
                Vector3 p = c.transform.position;
                bool known = _was.TryGetValue(c, out var old);
                _was[c] = p;
                if (!known || !c.IsAlive || Hidden(p)) continue;
                Vector3 go = (p - old) / dt;
                go.y = 0f;
                float speed = go.magnitude;
                if (speed < 2.6f || speed > 12f) continue;
                Vector3 legs = p - go * 0.05f;
                foreach (var s in _all)
                {
                    float dx = s.at.x - legs.x, dz = s.at.z - legs.z;
                    if (dx * dx + dz * dz > 0.55f * 0.55f || Mathf.Abs(s.at.y - p.y) > 0.5f || Stuck(s) || Time.time - s.landed < 0.5f) continue;
                    Vector3 aside = new Vector3(dx, 0f, dz);
                    Throw(s, go * R(0.25f, 0.55f) + aside * R(0.6f, 2f) + Vector3.up * R(0.5f, 0.25f * speed));
                }
            }
            if (_was.Count > 96) _was.Clear();
        }

        private static bool Stuck(Scrap s) => s.open && WeatherSystem.Instance != null && WeatherSystem.Instance.Wetness > 0.3f;

        /// <summary>Too far away to be seen: nothing is moved there.</summary>
        private static bool Hidden(Vector3 p) => LR2ParticleLightSync.HasView && (LR2ParticleLightSync.ViewNear(p) - p).sqrMagnitude > DrawTo * DrawTo;

        private void Throw(Scrap s, Vector3 speed)
        {
            if (!s.flies)
            {
                if (_flying.Count >= MostFlying) return;
                s.flies = true;
                s.floor = s.at.y - 0.004f;
                s.floorNormal = Vector3.up;
                s.nextRay = 0f;
                s.speed = Vector3.zero;
                _flying.Add(s);
                _thrown++;
            }
            s.speed = Vector3.ClampMagnitude(s.speed + speed * (s.leaf ? 0.9f : 1f), 14f);
            Vector3 flat = new Vector3(speed.z, 0f, -speed.x);
            s.axis = (flat.normalized + new Vector3(R(-0.6f, 0.6f), R(-0.3f, 0.3f), R(-0.6f, 0.6f))).normalized;
            if (s.axis.sqrMagnitude < 0.5f) s.axis = Vector3.right;
            s.turn = R(3f, 7f) + Mathf.Min(10f, speed.magnitude);
        }

        // ------------------------------------------------------------------------------------------------ every frame

        private void Update()
        {
            if (!_ready || _all.Count == 0) return;
            float now = Time.time, dt = Mathf.Min(Time.deltaTime, 0.05f);
            Near();
            if (dt <= 0f) return;
            if (now >= _stepNext)
            {
                float since = now - _stepLast;
                _stepLast = now;
                _stepNext = now + 0.05f;
                if (since > 0.5f) _was.Clear(); else Soldiers(Mathf.Max(1e-3f, since));
            }
            Vector3 wind = Wind(now, out float strength);
            if (now >= _windNext)
            {
                _windNext = now + 0.1f;
                Hop(wind, strength);
            }
            for (int i = _flying.Count - 1; i >= 0; i--)
                if (Fly(_flying[i], wind, now, dt))
                {
                    _flying[i] = _flying[_flying.Count - 1];
                    _flying.RemoveAt(_flying.Count - 1);
                }
        }

        /// <summary>Draws what is near; looks at a tenth of the scraps in a frame.</summary>
        private void Near()
        {
            if (!LR2ParticleLightSync.HasView) return;
            bool looked = false;
            for (int n = Mathf.CeilToInt(_all.Count * 0.1f); n > 0; n--)
            {
                _drawAt = (_drawAt + 1) % _all.Count;
                var s = _all[_drawAt];
                float reach = s.leaf ? DrawTo * 0.65f : DrawTo, far = (s.at - LR2ParticleLightSync.ViewNear(s.at)).sqrMagnitude;
                bool show = far < reach * reach;
                if (s.view.enabled != show) s.view.enabled = show;
                // carried off: back to its place while nobody is near either of the two
                if (!show && !s.flies && (s.at - s.home).sqrMagnitude > 25f && (s.home - LR2ParticleLightSync.ViewNear(s.home)).sqrMagnitude > reach * reach)
                {
                    Home(s);
                    s.open = !LR2Audio.IsIndoors(s.at);
                }
                // it came down on a crate or a barrel that is gone now: one of these is looked at in a frame
                else if (!looked && show && !s.flies && (s.at - s.home).sqrMagnitude > 1e-4f)
                {
                    looked = true;
                    if (!Physics.Raycast(s.at + Vector3.up * 0.1f, Vector3.down, 0.2f, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore)) Throw(s, Vector3.up * 0.2f);
                }
            }
        }

        private static Vector3 Wind(float now, out float strength)
        {
            var weather = WeatherSystem.Instance;
            strength = weather != null ? Mathf.Clamp01(WeatherSystem.Wind) : 0.3f;
            Vector3 dir = weather != null && weather.windZone != null ? weather.windZone.transform.forward : new Vector3(0.8f, 0f, 0.6f);
            dir.y = 0f;
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.right;
            float gust = 0.35f + 1.1f * Mathf.PerlinNoise(now * 0.13f, 5.1f);          // close to the ground: less than the flags get
            return dir * ((0.8f + 4.5f * strength) * gust);
        }

        /// <summary>Now and then a gust takes one: about one every two seconds in a light wind, five a second in a storm.</summary>
        private void Hop(Vector3 wind, float strength)
        {
            float gust = wind.magnitude;
            if (R(0f, 1f) > (0.02f + 0.5f * strength * strength) * Mathf.Clamp01(gust / 2f) * 1.6f) return;
            for (int tries = 0; tries < 12; tries++)
            {
                _windAt = (_windAt + 1 + _rng.Next(7)) % _all.Count;
                var s = _all[_windAt];
                if (!s.open || s.flies || !s.view.enabled || Stuck(s)) continue;
                // not further and further away: what lies far from its place waits for the way back
                Vector3 from = s.at - s.home;
                from.y = 0f;
                if (from.magnitude > 6f && Vector3.Dot(from, wind) > 0f) continue;
                Throw(s, wind * R(0.5f, 0.9f) + Vector3.up * R(0.5f, 1.1f + 0.25f * gust));
                return;
            }
        }

        /// <summary>One frame in the air; true when it lies again.</summary>
        private bool Fly(Scrap s, Vector3 wind, float now, float dt)
        {
            if (now >= s.nextRay)
            {
                s.nextRay = now + RayEvery;
                Vector3 ahead = new Vector3(s.speed.x, 0f, s.speed.z);
                float fast = ahead.magnitude;
                if (fast > 0.3f && Physics.Raycast(s.at + Vector3.up * 0.06f, ahead / fast, out var wall, fast * RayEvery + 0.16f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) && wall.normal.y < 0.7f)
                {
                    // it slides along the wall and loses its speed against it
                    s.speed -= Vector3.Project(s.speed, wall.normal) * 1.15f;
                    s.speed.x *= 0.7f;
                    s.speed.z *= 0.7f;
                }
                if (Physics.Raycast(s.at + Vector3.up * 0.12f, Vector3.down, out var ground, 12f, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore))
                {
                    s.floor = ground.point.y;
                    s.floorNormal = ground.normal;
                }
                else { Home(s); return true; }                         // over the edge of the map
            }
            // paper has much air round it and little weight: it takes the speed of the air at once and sinks slowly
            Vector3 air = s.open ? wind * Mathf.Clamp01((s.at.y - s.floor) * 2.5f) : Vector3.zero;
            float hold = 1f - Mathf.Exp(-dt * 2.2f);
            s.phase += dt * 7f;
            float dense = LR2.Core.LR2World.AirDensity;      // thin air hardly carries a scrap
            hold *= Mathf.Min(1f, dense);
            s.speed.x += (air.x - s.speed.x) * hold;
            s.speed.z += (air.z - s.speed.z) * hold;
            float grav = LR2.Core.LR2World.Gravity;
            if (dense < 0.02f)
            {
                s.speed.y -= grav * dt;
            }
            else
            {
                float drag = (s.speed.y > 0f ? 2.5f : grav / Sail) * dense;
                float end = -grav / drag;
                s.speed.y = end + (s.speed.y - end) * Mathf.Exp(-drag * dt);
            }
            Vector3 sway = s.speed.y < 0f ? new Vector3(Mathf.Sin(s.phase), 0f, Mathf.Cos(s.phase * 0.83f)) * (0.55f * Mathf.Min(1f, dense)) : Vector3.zero;
            s.at += (s.speed + sway) * dt;

            float high = s.at.y - s.floor - 0.004f;
            Quaternion turned = Quaternion.AngleAxis(s.turn * Mathf.Rad2Deg * dt, s.axis) * s.body.rotation;
            s.turn *= Mathf.Exp(-dt * 0.8f);
            if (high < 0.25f && s.speed.y <= 0f)
            {
                // it swings flat, on the side it has down
                Vector3 up = turned * Vector3.up;
                Quaternion flat = Quaternion.FromToRotation(up, Vector3.Dot(up, s.floorNormal) >= 0f ? s.floorNormal : -s.floorNormal) * turned;
                turned = Quaternion.Slerp(turned, flat, 1f - Mathf.Exp(-dt * 14f));
                s.turn *= Mathf.Exp(-dt * 8f);
                if (high <= 0f)
                {
                    s.at.y = s.floor + 0.004f;
                    float slide = new Vector2(s.speed.x, s.speed.z).magnitude;
                    if (slide > 1.4f && R(0f, 1f) < 0.7f)
                    {
                        s.speed = new Vector3(s.speed.x * 0.7f, R(0.3f, 0.25f * slide + 0.3f), s.speed.z * 0.7f);     // it tips over an edge and goes on
                        s.turn = R(4f, 9f);
                    }
                    else
                    {
                        // upside down its bent corners stand on the ground
                        if (Vector3.Dot(flat * Vector3.up, s.floorNormal) < 0f) s.at.y += 0.012f;
                        s.body.SetPositionAndRotation(s.at, flat);
                        s.flies = false;
                        s.landed = now;
                        s.open = !LR2Audio.IsIndoors(s.at);
                        return true;
                    }
                }
            }
            s.body.SetPositionAndRotation(s.at, turned);
            return false;
        }

        private static void Home(Scrap s)
        {
            s.flies = false;
            s.at = s.home;
            s.body.SetPositionAndRotation(s.at, s.lies);
        }

        // ------------------------------------------------------------------------------------------------ what they look like

        /// <summary>
        /// Three by four corners, a face for each side. Paper: a letter page or half a newspaper page, creased, one corner torn or
        /// turned up. A leaf: the same corners pulled to a point at both ends, the rims curled.
        /// </summary>
        private Mesh Sheet(bool leaf, int kind)
        {
            if (leaf && !LR2RunFlags.HasFlag("-lr2NoLeafFix")) return Leaf(kind);
            const int Cols = 3, Rows = 4, N = Cols * Rows;
            var rng = new System.Random((leaf ? 700 : 100) + kind * 31);
            float D(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            bool news = !leaf && kind >= 3;
            float wide = leaf ? 0.052f : news ? 0.29f : 0.21f, deep = leaf ? 0.085f : news ? 0.38f : 0.297f;
            float[] shape = { 0.12f, 0.95f, 0.8f, 0.06f };
            var at = new Vector3[N * 2];
            var uv = new Vector2[N * 2];
            float u0 = (leaf ? 0f : news ? 0.5f : 0f) + (leaf && kind >= 2 ? 0.5f : 0f), v0 = leaf ? 0f : 0.5f;
            float crease = D(-0.02f, 0.02f), curl = D(0.012f, 0.035f);
            for (int j = 0; j < Rows; j++)
                for (int i = 0; i < Cols; i++)
                {
                    float x = i / (Cols - 1f) - 0.5f, z = j / (Rows - 1f) - 0.5f;
                    float across = leaf ? x * shape[j] : x, y;
                    if (leaf) y = Mathf.Abs(x) * 2f * shape[j] * 0.011f + z * z * 0.03f;
                    else
                    {
                        y = (j == 1 || j == 2 ? Mathf.Abs(crease) * (i == 1 ? 1f : 0.55f) : 0f) + D(0f, 0.006f);
                        if (i == 2 && j == 3) y += curl;                                       // a corner that stands up
                        if (kind % 2 == 1 && i == 0 && j == 0) { across += 0.2f; z += 0.09f; }  // a corner that is torn off
                        across += D(-0.012f, 0.012f);
                        z += D(-0.008f, 0.008f);
                    }
                    int v = j * Cols + i;
                    at[v] = at[v + N] = new Vector3(across * wide, y, z * deep);
                    uv[v] = uv[v + N] = new Vector2(u0 + Mathf.Clamp(across + 0.5f, 0.04f, 0.96f) * 0.5f, v0 + Mathf.Clamp(z + 0.5f, 0.04f, 0.96f) * 0.5f);
                }
            var tris = new List<int>(72);
            for (int j = 0; j < Rows - 1; j++)
                for (int i = 0; i < Cols - 1; i++)
                {
                    int a = j * Cols + i, b = a + 1, c = a + Cols, d = c + 1;
                    tris.AddRange(new[] { a, c, b, b, c, d });
                    tris.AddRange(new[] { a + N, b + N, c + N, b + N, d + N, c + N });
                }
            var m = new Mesh { name = (leaf ? "LR2 leaf " : "LR2 paper ") + kind, hideFlags = HideFlags.DontSave };
            m.vertices = at;
            m.uv = uv;
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            m.UploadMeshData(true);
            return m;
        }

        /// <summary>A leaf with its own outline: lobes (or a toothed edge), a stalk, the rim curled up a little.</summary>
        private static Mesh Leaf(int kind)
        {
            const int Rim = 22;
            var rng = new System.Random(900 + kind * 37);
            float D(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            float long_ = kind % 2 == 0 ? 0.042f : 0.036f, wide = kind % 2 == 0 ? 0.027f : 0.032f;
            int lobes = kind == 0 ? 0 : kind == 1 ? 5 : kind == 2 ? 3 : 7;
            float u0 = kind >= 2 ? 0.75f : 0.25f;
            var at = new List<Vector3> { new Vector3(0f, 0.002f, 0f) };
            float curlX = D(0.006f, 0.016f), curlZ = D(0.002f, 0.012f);
            for (int i = 0; i < Rim; i++)
            {
                float a = i * 6.2832f / Rim;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);          // c along the leaf: 1 at the tip
                float edge = lobes == 0 ? (i % 2 == 0 ? 1f : 0.9f) : 0.72f + 0.34f * Mathf.Abs(Mathf.Cos(a * lobes * 0.5f));
                edge *= D(0.9f, 1.08f);
                if (c > 0.9f) edge *= 1.18f;                        // the point
                if (c < -0.9f) edge *= 0.7f;                        // the notch at the stalk
                float x = s * wide * edge * (c > 0f ? 1f - 0.25f * c * c : 1f), z = c * long_ * edge;
                at.Add(new Vector3(x, curlX * (x / wide) * (x / wide) + curlZ * (z / long_) * (z / long_) + D(-0.002f, 0.002f), z));
            }
            int stalk = at.Count;
            at.Add(new Vector3(-0.0012f, 0.002f, -long_ * 0.6f));
            at.Add(new Vector3(0.0012f, 0.002f, -long_ * 0.6f));
            at.Add(new Vector3(D(-0.006f, 0.006f), 0.006f, -long_ - D(0.014f, 0.026f)));
            var tris = new List<int>();
            for (int i = 0; i < Rim; i++) { tris.Add(0); tris.Add(1 + i); tris.Add(1 + (i + 1) % Rim); }
            tris.Add(stalk); tris.Add(stalk + 1); tris.Add(stalk + 2);
            int n = at.Count;
            var all = new Vector3[n * 2];
            var uv = new Vector2[n * 2];
            for (int i = 0; i < n; i++)
            {
                all[i] = all[i + n] = at[i];
                uv[i] = uv[i + n] = new Vector2(u0 + Mathf.Clamp(at[i].x / (wide * 2.6f), -0.23f, 0.23f), 0.25f + Mathf.Clamp(at[i].z / (long_ * 2.6f), -0.23f, 0.23f));
            }
            int front = tris.Count;
            for (int i = 0; i < front; i += 3) { tris.Add(tris[i] + n); tris.Add(tris[i + 2] + n); tris.Add(tris[i + 1] + n); }
            var m = new Mesh { name = "LR2 leaf " + kind, hideFlags = HideFlags.DontSave };
            m.vertices = all;
            m.uv = uv;
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            m.UploadMeshData(true);
            return m;
        }

        /// <summary>Four fields: a printed page, a newspaper page, a brown leaf, a yellow leaf. All of them dirty and dull.</summary>
        private static Texture2D Look()
        {
            const int S = 256, H = S / 2;
            var px = new Color32[S * S];
            var rng = new System.Random(4711);
            var lines = new float[H];
            for (int y = 0; y < H; y++) lines[y] = (float)rng.NextDouble();
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int fx = x % H, fy = y % H;
                    bool right = x >= H, top = y >= H;
                    float dirt = Mathf.PerlinNoise(x * 0.035f + 3f, y * 0.035f + 9f), fine = Mathf.PerlinNoise(x * 0.31f, y * 0.31f);
                    Color c;
                    if (top)
                    {
                        c = right ? new Color(0.50f, 0.48f, 0.42f) : new Color(0.60f, 0.585f, 0.54f);
                        bool margin = fx < 14 || fx > H - 14 || fy < 14 || fy > H - 14;
                        int step = right ? 4 : 6;
                        bool gap = right && (fx % 38) > 33;                            // the columns of a newspaper
                        float end = 24f + 90f * lines[(fy / step) * step % H];         // lines of different length
                        bool ink = !margin && !gap && fy % step < step / 2 && (right || fx < end + 20f) && Mathf.PerlinNoise(fx * 0.9f, fy / step * 5.3f) > 0.3f;
                        if (right && fy > H - 34 && !margin) ink = fy > H - 28 && fy < H - 18 && fx % 11 > 2;                 // the headline
                        if (right && fx > 18 && fx < 66 && fy > 30 && fy < 62) c *= 0.45f + 0.5f * fine;                     // a picture
                        else if (ink) c *= right ? 0.62f : 0.55f;
                    }
                    else
                    {
                        c = right ? new Color(0.30f, 0.23f, 0.12f) : new Color(0.17f, 0.115f, 0.07f);
                        float spot = Mathf.PerlinNoise(x * 0.16f + 40f, y * 0.16f + 11f);
                        if (spot > 0.62f) c *= 1f - (spot - 0.62f) * 1.8f;                             // brown rot in patches
                        float mid = Mathf.Abs(fx - H * 0.5f);
                        if (mid < 2f || Mathf.Abs((fy + mid * 0.8f) % 18f) < 1.2f) c *= 1.25f;                                // the veins
                        c *= 0.75f + 0.5f * fine;
                    }
                    c *= Mathf.Lerp(0.62f, 1.05f, Mathf.Clamp01(dirt * 1.4f - 0.1f));
                    c.a = 1f;
                    px[y * S + x] = c;
                }
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = "LR2 litter", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }
    }
}
