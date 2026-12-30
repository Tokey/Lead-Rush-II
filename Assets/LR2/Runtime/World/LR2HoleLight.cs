using System.Collections.Generic;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B424: the light that comes through the holes of the tin and plank walls, kept quiet (owner's verdict 12-29 on the first try: "Effect
    /// is way too much make the look realistic"). In clear air there is no thread at all, only the bright point in the hole and the small
    /// spot where the light lands. Threads show where there is something in the air (dust of the hits, gun and blast smoke, smoke that
    /// stands about, the dust of fallen walls, fog, rain): as thin as the hole, brightest there, gone after 1 to 2.5 m, broken up by
    /// smoke that drifts with the wind, strongest against the light; those of the sun are parallel. Where a hole lets light land, the
    /// surface is brightened with its own colour. Sun, lamps and fires by one ray per hole (a few each frame); muzzle flashes,
    /// explosions and lightning for their moment. Soldiers cut a beam by a distance test. <c>-lr2NoHoleLight</c> off,
    /// <c>-lr2SheetGain x</c> strength.
    /// </summary>
    public sealed partial class LR2HoleLight : MonoBehaviour
    {
        internal struct Source { public Vector3 at, dir; public Color colour; public float candela, range, cone; }

        internal sealed class Ray1
        {
            public bool on, spot;
            public int side;                // the skin it leaves through
            public Vector3 from, dir, end, normal;
            public float length, strength;
            public float far;               // metres to the lamp behind the hole (its beams fan out); 0 = sun, parallel
            public Color colour;
            internal float[] air;           // what hangs in the way, at the points of the ribbon; read 20 times a second
            internal float airAt = -1f, airMost;
        }

        internal sealed class Lit
        {
            public LR2SheetWalls.Panel panel;
            public LR2SheetWalls.Hole hole;
            public readonly Ray1 sun = new Ray1(), lamp = new Ray1();
            public bool fresh = true, gone;
            internal float behind, shown;   // how bright it is behind the hole, seen from the camera
            internal bool sky;
        }

        /// <summary>A light of a moment behind a sheet. Its rays are found once, when it is first seen.</summary>
        private sealed class Glow
        {
            public Vector3 at, travel;      // travel: lightning in the clouds, from one direction; else the light is at a point
            public bool sky;
            public Color colour;
            public float k, born, seconds;
            public readonly List<Pick> rays = new List<Pick>(24);
            public bool built;
        }
        private struct Puff { public Vector3 at; public float radius, strength, born, life; }
        private struct Cloud { public Vector3 at; public float reach2, strength; }
        private struct Body { public Vector3 a, b, at; public float radius; }

        private static LR2HoleLight s_it;
        private static readonly List<Lit> s_lit = new List<Lit>(1600);
        private static readonly Puff[] s_puffs = new Puff[48];
        private static int s_puffAt;
        private static readonly List<Glow> s_glows = new List<Glow>(16);

        /// <summary>The brightest a thread gets, over what is behind it (1 = white): middle of the three strengths.</summary>
        private const float Most = 0.2f;
        private const int MostBeams = 96, Segments = 10, RaysAFrame = 10, FlashRays = 48;
        public static float LastMs;
        /// <summary>For the check: rays in use, threads and spots drawn last frame, widest angle between two sun rays (degrees).</summary>
        public static int Drawn, Threads, Spots;
        internal static float GainScale = 1f;      // pictures at 0, 1 and 3 times the chosen strength
        public static float SunSpread, SunStrength;
        public static int Puffs;

        private readonly List<Source> _sources = new List<Source>(96);
        private Light _sun;
        private float _sunMost = 1f, _nextSources, _gain = 1f, _air;
        private Vector3 _wind;
        private readonly Cloud[] _clouds = new Cloud[48];
        private int _cloudCount;
        private bool _linger, _dust;
        private readonly List<Body> _bodies = new List<Body>(32);
        private readonly Dictionary<Combatant, (Transform hips, Transform head)> _bones = new Dictionary<Combatant, (Transform, Transform)>(32);
        private Camera[] _cameras = new Camera[8];
        private readonly int[] _crowd = new int[256];
        private Vector3 _sunAt = Vector3.down;
        private int _next;

        private sealed class Draw
        {
            public readonly List<Vector3> v = new List<Vector3>(2048);
            public readonly List<Vector2> uv = new List<Vector2>(2048);
            public readonly List<Color> c = new List<Color>(2048);
            public readonly List<int> t = new List<int>(6144);
            public Mesh mesh;
            public void Clear() { v.Clear(); uv.Clear(); c.Clear(); t.Clear(); }
            public void Apply()
            {
                mesh.Clear();
                if (v.Count == 0) return;
                mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetColors(c); mesh.SetTriangles(t, 0, false);
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2000f);
            }
            public void Quad(Vector3 o, Vector3 a, Vector3 b, Color col)
            {
                int k = v.Count;
                v.Add(o - a - b); v.Add(o + a - b); v.Add(o + a + b); v.Add(o - a + b);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
                c.Add(col); c.Add(col); c.Add(col); c.Add(col);
                t.Add(k); t.Add(k + 1); t.Add(k + 2); t.Add(k); t.Add(k + 2); t.Add(k + 3);
            }
        }

        private readonly Draw _beams = new Draw(), _spots = new Draw(), _points = new Draw();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { GainScale = 1f; Drawn = Threads = Spots = 0; SunSpread = 0f; s_it = null; s_lit.Clear(); s_glows.Clear(); System.Array.Clear(s_puffs, 0, s_puffs.Length); }

        public static bool Off => LR2RunFlags.HasFlag("-lr2NoHoleLight");

        internal static void Ensure(Scene scene)
        {
            if (s_it != null || Off || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            s_lit.Clear(); s_glows.Clear();
            var go = new GameObject("[LR2 Hole Light]");
            SceneManager.MoveGameObjectToScene(go, scene);
            s_it = go.AddComponent<LR2HoleLight>();
        }

        internal static void Added(LR2SheetWalls.Panel p, LR2SheetWalls.Hole h)
        {
            if (s_it == null) return;          // no picture here (a server without a screen): nothing to keep
            h.lit = new Lit { panel = p, hole = h };
            s_lit.Add(h.lit);
            // the dust the hit knocks out on both sides hangs there for a while: it is what shows the new beam
            if (h.kind == LR2SheetWalls.Bullet)
                for (int s = 1; s >= -1; s -= 2)
                {
                    Smoke(p.At(h.su, h.sv, p.mid + s * 0.25f), 0.28f, s == h.face ? 0.22f : 0.4f, 6f);
                }
        }

        internal static void Removed(LR2SheetWalls.Hole h) { if (h.lit != null) h.lit.gone = true; }

        /// <summary>Something that shows light in the air: dust, gun smoke, the smoke of a blast.</summary>
        public static void Smoke(Vector3 at, float radius, float strength, float seconds)
        {
            if (s_it == null) return;
            // smoke where there is some already adds to it
            for (int i = 0; i < s_puffs.Length; i++)
                if (s_puffs[i].life > 0f && Time.time - s_puffs[i].born < 1.5f && (s_puffs[i].at - at).sqrMagnitude < radius * radius * 0.5f)
                {
                    s_puffs[i].strength = Mathf.Min(1f, s_puffs[i].strength + strength * 0.25f);
                    return;
                }
            s_puffs[s_puffAt] = new Puff { at = at, radius = radius, strength = strength, born = Time.time, life = seconds };
            s_puffAt = (s_puffAt + 1) % s_puffs.Length;
        }

        /// <summary>A muzzle flash, an explosion, a strike: light through the holes near it for its moment.</summary>
        public static void Flash(Vector3 at, Color colour, float strength, float seconds)
        {
            if (s_it == null || s_lit.Count == 0) return;
            if (s_glows.Count >= 16) s_glows.RemoveAt(0);
            s_glows.Add(new Glow { at = at, colour = colour, k = strength, born = Time.time, seconds = Mathf.Max(0.05f, seconds) });
        }

        /// <summary>A flash in the clouds in the direction <paramref name="toward"/>: parallel light, like a short sun.</summary>
        public static void Sky(Vector3 toward, float strength, float seconds)
        {
            if (s_it == null || s_lit.Count == 0 || toward.y < 0.05f) return;
            if (s_glows.Count >= 16) s_glows.RemoveAt(0);
            s_glows.Add(new Glow { sky = true, travel = -toward.normalized, colour = new Color(0.78f, 0.85f, 1f), k = strength, born = Time.time, seconds = seconds });
        }

        private void Start()
        {
            _gain = LR2RunFlags.Number("-lr2SheetGain", 1f);
            var shader = Shader.Find("LR2/ParticleUnlit");
            if (shader == null) { Debug.Log("[LR2] SHEET no particle shader: holes without beams"); Destroy(this); return; }
            Material Make(Texture2D tex, BlendMode src, float soft, float premultiply, int queue)
            {
                var m = new Material(shader) { hideFlags = HideFlags.DontSave, renderQueue = queue };
                m.SetTexture("_MainTex", tex);
                m.SetColor("_Color", Color.white);
                m.SetFloat("_Intensity", 1f);
                m.SetFloat("_SrcBlend", (float)src);
                m.SetFloat("_DstBlend", (float)BlendMode.One);
                m.SetFloat("_SoftFade", soft);
                m.SetFloat("_PremultiplyAlpha", premultiply);
                _made.Add(m); _made.Add(tex);
                return m;
            }
            void Object1(Draw d, string name, Material m)
            {
                var go = new GameObject(name);
                go.transform.SetParent(transform, false);
                d.mesh = new Mesh { name = name };
                d.mesh.MarkDynamic();
                _made.Add(d.mesh);
                go.AddComponent<MeshFilter>().sharedMesh = d.mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            Object1(_beams, "B424 beams", Make(Beam(), BlendMode.SrcAlpha, 0.025f, 0f, 3000));
            // destination colour times source, added: the lit surface keeps its own picture and colour
            Object1(_spots, "B424 spots", Make(Soft(true), BlendMode.DstColor, 0f, 1f, 2900));
            Object1(_points, "B424 points", Make(Soft(false), BlendMode.SrcAlpha, 0.01f, 0f, 3001));
        }

        private readonly List<Object> _made = new List<Object>();

        private void OnDestroy()
        {
            if (s_it == this) { s_it = null; s_lit.Clear(); s_glows.Clear(); }
            foreach (var o in _made) if (o != null) Destroy(o);
            _made.Clear();
        }

        private static Texture2D Beam()
        {
            var t = new Texture2D(32, 256, TextureFormat.RGBA32, true, true) { wrapModeU = TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < 32; x++)
                {
                    float s = (x - 15.5f) / 16f, ang = y / 256f * Mathf.PI * 2f;
                    float across = Mathf.Exp(-s * s * 4.5f) * Mathf.Clamp01(1f - s * s);
                    float n = 0.7f + 0.6f * Mathf.PerlinNoise(x * 0.11f + Mathf.Cos(ang) * 2.6f + 9f, Mathf.Sin(ang) * 2.6f + 9f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(across * n)));
                }
            t.Apply();
            return t;
        }

        private static Texture2D Soft(bool ragged)
        {
            var t = new Texture2D(64, 64, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float r = new Vector2(x - 31.5f, y - 31.5f).magnitude / 32f;
                    if (ragged) r *= 0.8f + 0.4f * Mathf.PerlinNoise(x * 0.12f, y * 0.12f);
                    float a = Mathf.Clamp01(1f - r); a = a * a * (3f - 2f * a);
                    t.SetPixel(x, y, new Color(a, a, a, a));
                }
            t.Apply();
            return t;
        }

        // ------------------------------------------------------------------------------------------------ the sources

        private void FindSources()
        {
            _nextSources = Time.time + 1f;
            if (_sun == null || !_sun.isActiveAndEnabled)
            {
                _sun = null;
                foreach (var l in Object.FindObjectsByType<Light>())
                    if (l.type == LightType.Directional && l.isActiveAndEnabled && (_sun == null || l.intensity > _sun.intensity)) _sun = l;
            }
            _sources.Clear();
            LR2WarLights.Lamps(_sources);
            var lamps = LR2Lamp.Lamps;
            if (lamps != null)
                foreach (var lamp in lamps)
                {
                    if (lamp == null || lamp.Broken || !lamp.isActiveAndEnabled) continue;
                    var l = lamp.GetComponentInChildren<Light>();
                    if (l == null || !l.isActiveAndEnabled) continue;
                    _sources.Add(new Source { at = l.transform.position, dir = l.transform.forward, colour = l.color, candela = l.intensity, range = l.range,
                        cone = l.type == LightType.Spot ? Mathf.Cos(l.spotAngle * 0.5f * Mathf.Deg2Rad) : -1f });
                }
        }

        /// <summary>What hangs in the air this frame. Clear air is empty: no thread then, whatever the haze of the distance.</summary>
        private void ReadAir()
        {
            var ws = WeatherSystem.Instance;
            _air = 0f;
            if (ws != null)
            {
                if (ws.ActiveWeatherKind == WeatherKind.Fog) _air = 0.45f;
                _air += ws.EffectiveRain * 0.3f;
            }
            _wind = new Vector3(1.1f, 0.04f, 0.35f) * (ws != null ? WeatherSystem.Wind : 0.2f);
            float now = Time.time;
            _cloudCount = 0;
            for (int i = 0; i < s_puffs.Length; i++)
            {
                ref var q = ref s_puffs[i];
                if (q.life <= 0f) continue;
                float age = (now - q.born) / q.life;
                if (age >= 1f) { q.life = 0f; continue; }
                float reach = q.radius * (1f + age * 2.2f);
                _clouds[_cloudCount++] = new Cloud
                {
                    at = q.at + _wind * ((now - q.born) * 0.35f) + Vector3.up * (age * 0.3f),
                    reach2 = reach * reach,
                    strength = q.strength * (1f - age) * Mathf.Clamp01((now - q.born) * 8f)
                };
            }
            _linger = FX.LR2LingerSmoke.Any;
            _dust = LR2DustSim.Busy;
        }

        private static Color Tone(Color c)
        {
            float m = Mathf.Max(c.r, c.g, c.b, 1e-3f);
            return c / m;
        }

        private bool Open(Vector3 from, Vector3 dir, float far) => !Physics.Raycast(from, dir, far, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);

        /// <summary>One hole asks the sun and the lamps.</summary>
        private void Cast(Lit lit)
        {
            var p = lit.panel;
            var h = lit.hole;
            lit.fresh = false;
            lit.sun.on = lit.lamp.on = false;
            // the breakable wall took this piece of the sheet with it
            if (p.cells != null && (p.wood ? p.cells.GoneAt(h.su, h.sv) : p.cells.GoneSoft(h.su, h.sv) < 0f)) return;
            if (_sun != null)
            {
                Vector3 travel = _sun.transform.forward;
                float across = Vector3.Dot(travel, p.normal);
                if (Mathf.Abs(across) > 0.1f && travel.y < -0.02f)
                {
                    int side = across > 0f ? 1 : -1;
                    LR2SheetWalls.Panel.On(h, side, out float u, out float v, out _);
                    Vector3 at = p.Surface(u, v, side, 0.001f);
                    if (!p.FrameStops(h, travel, out Vector3 outside) && Open(outside, -travel, 150f))
                    {
                        float share = Mathf.Clamp01(_sun.intensity / Mathf.Max(1f, _sunMost));
                        Color c = _sun.color;
                        if (_sun.useColorTemperature) c *= Mathf.CorrelatedColorTemperatureToRGB(_sun.colorTemperature);
                        Land(lit.sun, p, side, at, travel, 8f, Mathf.Pow(share, 1.3f), Tone(c));      // a veiled sun: hardly a beam
                        // a floor that the sun lights all round shows no spot
                        if (lit.sun.spot)
                        {
                            Vector3 by = Vector3.Cross(travel, Vector3.up).normalized;
                            Vector3 off = lit.sun.end + lit.sun.normal * 0.05f;
                            if (Open(off + by * 0.35f, -travel, 150f) || Open(off - by * 0.35f, -travel, 150f)) lit.sun.spot = false;
                        }
                    }
                }
            }
            float best = 25f;                // lux at the hole, less than this makes no beam
            foreach (var s in _sources)
            {
                LR2SheetWalls.Panel.On(h, 1, out float u1, out float v1, out _);
                Vector3 mid = p.At(u1, v1, 0f);
                Vector3 d = mid - s.at;
                float d2 = d.sqrMagnitude, reach = Mathf.Min(s.range, s.cone > 0.5f ? 40f : 9f);     // searchlights reach far
                if (d2 > reach * reach || d2 < 0.09f) continue;
                float lux = s.candela / d2;
                if (lux <= best) continue;
                Vector3 dir = d / Mathf.Sqrt(d2);
                if (s.cone > -1f && Vector3.Dot(dir, s.dir) < s.cone) continue;
                float across = Vector3.Dot(dir, p.normal);
                if (Mathf.Abs(across) < 0.15f) continue;
                int side = across > 0f ? 1 : -1;
                LR2SheetWalls.Panel.On(h, side, out float u, out float v, out _);
                Vector3 at = p.Surface(u, v, side, 0.001f);
                if (p.FrameStops(h, dir, out Vector3 back)) continue;      // a timber of the frame stands in the way
                Vector3 way = s.at - back;
                float len = way.magnitude;
                if (!Open(back, way / len, Mathf.Max(0f, len - 0.25f))) continue;
                best = lux;
                // by day the eye is set for the sun: a lamp or a fire hardly shows then
                float day = _sun != null ? Mathf.Clamp01(_sun.intensity / Mathf.Max(1f, _sunMost)) : 0f;
                Land(lit.lamp, p, side, at, dir, 5f, Mathf.Clamp01(lux / 350f) * (1f - 0.85f * Mathf.Sqrt(day)), Tone(s.colour));
                lit.lamp.far = Mathf.Sqrt(d2);
            }
        }

        private static void Land(Ray1 r, LR2SheetWalls.Panel p, int side, Vector3 from, Vector3 dir, float most, float strength, Color colour)
        {
            r.on = strength > 0.01f;
            r.side = side;
            // sunlight keeps a little less than its full colour in the dust it lights
            r.from = from; r.dir = dir; r.strength = strength; r.colour = Color.Lerp(colour, Color.white, 0.3f); r.airAt = -1f;
            r.spot = Physics.Raycast(from + dir * 0.02f, dir, out var hit, most, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
            r.length = r.spot ? hit.distance + 0.02f : most;
            if (r.spot) { r.end = hit.point; r.normal = hit.normal; }
        }

        // ------------------------------------------------------------------------------------------------ the air

        private float Air(Vector3 p)
        {
            float a = _air;
            for (int i = 0; i < _cloudCount; i++)
            {
                ref var q = ref _clouds[i];
                float dx = p.x - q.at.x, dy = p.y - q.at.y, dz = p.z - q.at.z, d2 = dx * dx + dy * dy + dz * dz;
                if (d2 < q.reach2) a += q.strength * (1f - d2 / q.reach2);
            }
            if (_linger) a += FX.LR2LingerSmoke.Density(p) * 0.8f;
            if (_dust) a += (1f - LR2DustSim.Through(p, p + Vector3.up * 0.5f)) * 1.5f;
            return Mathf.Min(1f, a);
        }

        // ------------------------------------------------------------------------------------------------ each frame

        private struct Pick { public Ray1 ray; public LR2SheetWalls.Panel panel; public float radius, strength; public int seed; }
        private readonly float[] _keys = new float[4096];
        private readonly Pick[] _picks = new Pick[4096];
        private int _count;

        private void Offer(Ray1 r, LR2SheetWalls.Panel p, float radius, int seed, float strength, Vector3 eye)
        {
            if (_count >= _picks.Length) return;
            float d2 = (r.from - eye).sqrMagnitude;
            if (d2 > 60f * 60f) return;
            _picks[_count] = new Pick { ray = r, panel = p, radius = radius, seed = seed, strength = strength };
            _keys[_count] = -strength / (1f + Mathf.Sqrt(d2) * 0.12f);
            _count++;
            _crowd[p.index & 255]++;
        }

        /// <summary>Where soldiers stand or lie this frame.</summary>
        private void FindBodies()
        {
            _bodies.Clear();
            var all = Combatant.All;
            for (int k = 0; k < all.Count; k++)
            {
                var man = all[k];
                if (man == null || !man.isActiveAndEnabled) continue;
                if (!_bones.TryGetValue(man, out var b) || b.head == null)
                {
                    var anim = man.GetComponentInChildren<Animator>();
                    b = anim != null && anim.isHuman ? (LR2Bones.Get(anim, HumanBodyBones.Hips), LR2Bones.Get(anim, HumanBodyBones.Head)) : (null, null);
                    _bones[man] = b;
                }
                Vector3 foot = man.transform.position;
                if (man.IsAlive)
                {
                    Vector3 top = b.head != null ? b.head.position : foot + Vector3.up * 1.6f;
                    _bodies.Add(new Body { a = foot + Vector3.up * 0.2f, b = top, at = foot, radius = 0.25f });
                }
                else if (b.head != null) _bodies.Add(new Body { a = b.hips.position, b = b.head.position, at = b.hips.position, radius = 0.3f });
            }
        }

        private Camera View()
        {
            var cam = Camera.main;
            if (Camera.allCamerasCount > _cameras.Length) _cameras = new Camera[Camera.allCamerasCount + 4];
            int n = Camera.GetAllCameras(_cameras);
            for (int i = 0; i < n; i++) if (cam == null || _cameras[i].depth > cam.depth) cam = _cameras[i];
            return cam;
        }

        private void LateUpdate()
        {
            var cam = View();
            if (cam == null || _beams.mesh == null) return;
            if (s_lit.Count == 0 && Drawn == 0) return;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            if (Time.time >= _nextSources) FindSources();
            if (_sun != null)
            {
                var ws = WeatherSystem.Instance;
                _sunMost = ws != null && ws.SunLight == _sun && ws.BaseSunIntensity > 0f ? ws.BaseSunIntensity : Mathf.Max(_sunMost, _sun.intensity);
                if (Vector3.Angle(_sunAt, _sun.transform.forward) > 0.6f) { _sunAt = _sun.transform.forward; foreach (var l in s_lit) l.fresh = true; }
            }
            // new holes first, then the old ones in turn
            int rays = 0;
            for (int i = s_lit.Count - 1; i >= 0; i--)
            {
                if (s_lit[i].gone) { s_lit.RemoveAt(i); continue; }
                if (s_lit[i].fresh && rays < RaysAFrame) { Cast(s_lit[i]); rays++; }
            }
            if (s_lit.Count > 0)
                for (int k = 0; k < 2; k++) Cast(s_lit[_next = (_next + 1) % s_lit.Count]);

            ReadAir();
            Vector3 eye = cam.transform.position, right = cam.transform.right, up = cam.transform.up;
            _count = 0;
            System.Array.Clear(_crowd, 0, _crowd.Length);
            float spread = 0f;
            Vector3 first0 = Vector3.zero;
            foreach (var lit in s_lit)
            {
                if (lit.fresh || !LR2SheetWalls.Shown(lit.hole)) continue;
                if (lit.sun.on)
                {
                    SunStrength = lit.sun.strength;
                    Offer(lit.sun, lit.panel, lit.hole.r, lit.hole.seed, lit.sun.strength, eye);
                    if (first0 == Vector3.zero) first0 = lit.sun.dir; else spread = Mathf.Max(spread, Vector3.Angle(first0, lit.sun.dir));
                }
                if (lit.lamp.on) Offer(lit.lamp, lit.panel, lit.hole.r, lit.hole.seed ^ 91, lit.lamp.strength, eye);
            }
            SunSpread = spread;
            Puffs = _cloudCount;
            Flashes(eye);
            if (_count > MostBeams) System.Array.Sort(_keys, _picks, 0, _count);

            _beams.Clear(); _spots.Clear(); _points.Clear();
            int drawn = Mathf.Min(_count, MostBeams), threads = 0, spots = 0;
            bool anyAir = _air > 0f || _cloudCount > 0 || _linger || _dust;
            if (drawn > 0) FindBodies();
            float time = Time.time;
            for (int i = 0; i < drawn; i++)
            {
                var pick = _picks[i];
                var r = pick.ray;
                float length = r.length;
                bool spot = r.spot;
                // a man in the light stops it
                for (int k = 0; k < _bodies.Count; k++)
                {
                    var body = _bodies[k];
                    if ((body.at - r.from).sqrMagnitude > 90f) continue;
                    if (Cut(r.from, r.dir, length, body.a, body.b, body.radius, out float at)) { length = at; spot = false; }
                }
                float vary = 0.6f + 0.7f * CellWall.Hash01(1, 2, pick.seed);
                if (anyAir && Thread(pick, r, length, vary, eye, time)) threads++;

                // the spot
                if (spot)
                {
                    Vector3 n = r.normal, ax = Vector3.ProjectOnPlane(r.dir, n);
                    float stretch = 1f / Mathf.Max(0.3f, -Vector3.Dot(r.dir, n));
                    // the sun is half a degree wide, a lamp throws the hole larger: the further the light goes, the larger, softer and fainter the spot
                    float open = pick.radius * 1.25f, wide = r.far > 0f ? open * (1f + length / r.far) + length * 0.004f : open + length * 0.0047f;
                    float size = wide * 2.5f, faint = open * open / (wide * wide);
                    Vector3 a1 = ax.sqrMagnitude > 1e-4f ? ax.normalized : Vector3.Cross(n, Vector3.up).normalized, a2 = Vector3.Cross(n, a1);
                    float power = Mathf.Min(3f, 14f * faint) * pick.strength * vary * Mathf.Clamp01(1f - length / 9f) * _gain * GainScale;
                    float dot = (r.end - eye).magnitude * 0.0011f;          // smaller than a pixel: as large as one, and fainter
                    if (size < dot) { power *= size / dot; size = dot; }
                    var col = r.colour * power; col.a = 1f;
                    if (power > 0.02f) { _spots.Quad(r.end + n * 0.004f, a1 * size * stretch, a2 * size, col); spots++; }
                }

                // the bright point, seen looking into the light
                Vector3 look = r.from - eye;
                float far = look.magnitude;
                float into = -Vector3.Dot(look / Mathf.Max(far, 1e-3f), r.dir);
                if (into > 0f && Vector3.Dot(eye - r.from, pick.panel.normal * r.side) > 0f)
                {
                    // only looking right into the light through the hole: more than that read as a small lamp or a white bead
                    float a = pick.strength * 0.5f * Mathf.Pow(into, 60f) * Mathf.Clamp01(_gain * GainScale);
                    var col = Color.Lerp(r.colour, Color.white, 0.35f); col.a = Mathf.Min(0.95f, a);
                    float size = Mathf.Max(pick.radius * 0.8f, far > 12f ? far * 0.0006f : 0f);
                    if (a > 0.01f) _points.Quad(r.from, right * size, up * size, col);
                }
            }
            Points(cam, eye, right, up, drawn > 0);
            Drawn = drawn; Threads = threads; Spots = spots;
            _beams.Apply(); _spots.Apply(); _points.Apply();
            LastMs = (float)NetWorld.Ms(start);
        }

        /// <summary>The thread of one ray through what hangs in the air. False when there is nothing on its way.</summary>
        private bool Thread(in Pick pick, Ray1 r, float length, float vary, Vector3 eye, float time)
        {
            // one to two and a half metres, then it is lost
            float reach = 1.3f + 1.4f * CellWall.Hash01(5, 6, pick.seed), shown = Mathf.Min(length, reach);
            if (shown < 0.05f) return false;
            r.air ??= new float[Segments + 1];
            if (time - r.airAt > 0.05f || r.airAt > time)
            {
                r.airAt = time;
                r.airMost = 0f;
                for (int s = 0; s <= Segments; s++)
                {
                    float a = Air(r.from + r.dir * (reach * s / Segments));
                    r.air[s] = a;
                    r.airMost = Mathf.Max(r.airMost, a);
                }
            }
            if (r.airMost < 0.02f) return false;
            Vector3 side0 = Vector3.Cross(r.dir, r.from + r.dir * (shown * 0.5f) - eye);
            if (side0.sqrMagnitude < 1e-8f) return false;
            side0.Normalize();
            // many holes close together do not add up to a curtain
            float crowd = Mathf.Min(1f, Mathf.Sqrt(14f / Mathf.Max(1, _crowd[pick.panel.index & 255])));
            float wide = 0.85f + 0.4f * CellWall.Hash01(3, 4, pick.seed);
            int first = _beams.v.Count;
            float any = 0f;
            Vector3 drift = _wind * (time * 0.7f) + Vector3.up * (time * 0.05f);
            for (int s = 0; s <= Segments; s++)
            {
                float f = s / (float)Segments, t = shown * f;
                Vector3 p = r.from + r.dir * t, to = p - eye;
                float dist = to.magnitude;
                to /= Mathf.Max(dist, 1e-3f);
                float against = Mathf.Clamp01(-Vector3.Dot(to, r.dir) * 0.55f + 0.5f);
                float phase = 0.1f + 0.9f * against * against;
                float along = Vector3.Cross(to, r.dir).magnitude;
                float x = Mathf.Min(f * shown / reach * (Segments), Segments - 0.001f);
                float air = Mathf.Lerp(r.air[(int)x], r.air[(int)x + 1], x - (int)x);
                // the smoke itself breaks it up
                Vector3 q = p - drift;
                float noise = Mathf.PerlinNoise(q.x * 3.1f + q.y * 1.7f, q.z * 3.1f + q.y * 2.7f);
                // thicker and thinner smoke, never cut in pieces: loose streaks read as scratches on the wall behind
                air *= Mathf.Lerp(1f, 0.3f + 1.4f * Mathf.Clamp01(noise), Mathf.Clamp01(t / 0.3f));
                float gone = 1f - t / reach;
                float fade = gone * Mathf.Clamp01((dist - 0.3f) / 0.9f) * Mathf.Clamp01(along * 3f);
                // an end that stops at a wall or a man is not a hard one
                if (length < reach) fade *= Mathf.Clamp01((shown - t) / 0.12f + 0.2f);
                // faint and soft: a hard narrow streak read as a straw or a scratch on the picture
                float a = Most * (1f - Mathf.Exp(-3.2f * pick.strength * phase * air)) * vary * fade * crowd * _gain * GainScale;
                float half = (pick.radius * 2.6f * (r.far > 0f ? 1f + t / r.far : 1f) + t * 0.0055f) * wide;      // the soft profile shows half of it
                float least = dist * 0.0009f;        // under a pixel it flickers: as wide as one, and as much fainter
                if (half < least) { a *= half / least; half = least; }
                any = Mathf.Max(any, a);
                var col = r.colour; col.a = a;
                _beams.v.Add(p - side0 * half); _beams.v.Add(p + side0 * half);
                float vv = t * 0.9f + pick.seed % 97 * 0.011f - time * 0.04f;
                _beams.uv.Add(new Vector2(0f, vv)); _beams.uv.Add(new Vector2(1f, vv));
                _beams.c.Add(col); _beams.c.Add(col);
            }
            if (any < 0.004f)
            {
                int n = _beams.v.Count - first;
                _beams.v.RemoveRange(first, n); _beams.uv.RemoveRange(first, n); _beams.c.RemoveRange(first, n);
                return false;
            }
            for (int s = 0; s < Segments; s++)
            {
                int k = first + s * 2;
                _beams.t.Add(k); _beams.t.Add(k + 2); _beams.t.Add(k + 1); _beams.t.Add(k + 1); _beams.t.Add(k + 2); _beams.t.Add(k + 3);
            }
            return true;
        }

        private void Build(Glow glow)
        {
            glow.built = true;
            float range = glow.k > 1.5f ? 20f : 6f;
            LR2SheetWalls.Panel asked = null;
            bool open = false;
            for (int i = s_lit.Count - 1; i >= 0 && glow.rays.Count < FlashRays; i--)
            {
                var lit = s_lit[i];
                if (lit.gone) continue;
                var p = lit.panel;
                LR2SheetWalls.Panel.On(lit.hole, 1, out float u1, out float v1, out _);
                Vector3 mid = p.At(u1, v1, 0f), d = glow.sky ? glow.travel : mid - glow.at;
                float d2 = d.sqrMagnitude;
                if (!glow.sky && (d2 > range * range || d2 < 0.04f)) continue;
                Vector3 dir = d.normalized;
                float across = Vector3.Dot(dir, p.normal);
                if (Mathf.Abs(across) < 0.15f) continue;
                int side = across > 0f ? 1 : -1;
                if (p != asked)
                {
                    // one ray per wall: is its middle seen from the light
                    asked = p;
                    Vector3 back = p.Centre - p.normal * side * (p.thick * 0.5f + 0.06f);
                    Vector3 to = glow.sky ? -glow.travel : glow.at - back;
                    open = Open(back, to.normalized, glow.sky ? 120f : Mathf.Max(0f, to.magnitude - 0.3f));
                }
                if (!open) continue;
                LR2SheetWalls.Panel.On(lit.hole, side, out float u, out float v, out _);
                var r = new Ray1();
                Land(r, p, side, p.Surface(u, v, side, 0.001f), dir, 5f, 1f, Tone(glow.colour));
                r.far = glow.sky ? 0f : Mathf.Sqrt(d2);
                glow.rays.Add(new Pick { ray = r, panel = p, radius = lit.hole.r, seed = lit.hole.seed ^ 7, strength = Mathf.Clamp01(glow.sky ? glow.k * 0.5f : glow.k * 6f / d2) });
            }
        }

        private void Flashes(Vector3 eye)
        {
            float now = Time.time;
            for (int g = s_glows.Count - 1; g >= 0; g--)
            {
                var glow = s_glows[g];
                float left = 1f - (now - glow.born) / glow.seconds;
                if (left <= 0f) { s_glows.RemoveAt(g); continue; }
                if (!glow.built) Build(glow);
                foreach (var pick in glow.rays) Offer(pick.ray, pick.panel, pick.radius, pick.seed, pick.strength * left, eye);
            }
        }

        /// <summary>Whether the beam passes within <paramref name="radius"/> of the standing segment a-b, and how far along it.</summary>
        private static bool Cut(Vector3 o, Vector3 d, float length, Vector3 a, Vector3 b, float radius, out float at)
        {
            at = length;
            Vector3 v = b - a, w = o - a;
            float bb = Vector3.Dot(d, v), c = v.sqrMagnitude, dd = Vector3.Dot(d, w), e = Vector3.Dot(v, w);
            float den = c - bb * bb;
            float t = den > 1e-5f ? Mathf.Clamp((bb * e - c * dd) / den, 0f, length) : 0f;
            float s = Mathf.Clamp01((e + bb * t) / c);
            t = Mathf.Clamp(Vector3.Dot(a + v * s - o, d), 0f, length);
            float near = (o + d * t - (a + v * s)).sqrMagnitude;
            if (near >= radius * radius) return false;
            at = Mathf.Max(0f, t - Mathf.Sqrt(radius * radius - near));
            return at < length;
        }
    }
}
