using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B424: the light that comes through the holes of the tin and plank walls, kept quiet (owner's verdict 12-29 on the first try: "Effect
    /// is way too much make the look realistic"). A beam is as thin as its hole and only seen where there is something in the air: dust of
    /// the hits, gun and blast smoke, smoke that stands about, fog, rain; most against the light. Where it lands, the surface is brightened
    /// with its own colour. Sun, lamps and fires by one ray per hole (a few each frame); muzzle flashes, explosions and lightning strikes
    /// for their moment. Soldiers cut a beam by a distance test. <c>-lr2NoHoleLight</c> off, <c>-lr2SheetGain x</c> strength.
    /// </summary>
    public sealed class LR2HoleLight : MonoBehaviour
    {
        internal struct Source { public Vector3 at, dir; public Color colour; public float candela, range, cone; }

        internal sealed class Ray1
        {
            public bool on, spot;
            public int side;                // the skin it leaves through
            public Vector3 from, dir, end, normal;
            public float length, strength;
            public Color colour;
        }

        internal sealed class Lit
        {
            public LR2SheetWalls.Panel panel;
            public LR2SheetWalls.Hole hole;
            public readonly Ray1 sun = new Ray1(), lamp = new Ray1();
            public bool fresh = true, gone;
        }

        private struct Glow { public Vector3 at; public Color colour; public float k, born, seconds; }
        private struct Puff { public Vector3 at; public float radius, strength, born, life; }

        private static LR2HoleLight s_it;
        private static readonly List<Lit> s_lit = new List<Lit>(1600);
        private static readonly Puff[] s_puffs = new Puff[48];
        private static int s_puffAt;
        private static readonly List<Glow> s_glows = new List<Glow>(16);

        private const int MostBeams = 96, Segments = 6, RaysAFrame = 10;
        public static float LastMs;
        public static int Drawn;

        private readonly List<Source> _sources = new List<Source>(96);
        private Light _sun;
        private float _sunMost = 1f, _nextSources, _gain = 1f, _air, _rain;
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
        private static void ResetStatics() { s_it = null; s_lit.Clear(); s_glows.Clear(); System.Array.Clear(s_puffs, 0, s_puffs.Length); }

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
            h.lit = new Lit { panel = p, hole = h };
            s_lit.Add(h.lit);
            // the dust the hit knocks out on both sides hangs there for a while: it is what shows the new beam
            if (h.kind == LR2SheetWalls.Bullet)
                for (int s = 1; s >= -1; s -= 2)
                {
                    LR2SheetWalls.Panel.On(h, s, out float u, out float v, out _);
                    Smoke(p.At(u, v, s * (p.SkinAt + 0.25f)), 0.28f, s == h.face ? 0.22f : 0.4f, 6f);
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
                return m;
            }
            void Object1(Draw d, string name, Material m)
            {
                var go = new GameObject(name);
                go.transform.SetParent(transform, false);
                d.mesh = new Mesh { name = name };
                d.mesh.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh = d.mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            Object1(_beams, "B424 beams", Make(Beam(), BlendMode.SrcAlpha, 0.12f, 0f, 3000));
            // destination colour times source, added: the lit surface keeps its own picture and colour
            Object1(_spots, "B424 spots", Make(Soft(true), BlendMode.DstColor, 0f, 1f, 2900));
            Object1(_points, "B424 points", Make(Soft(false), BlendMode.SrcAlpha, 0.01f, 0f, 3001));
        }

        private void OnDestroy() { if (s_it == this) s_it = null; }

        private static Texture2D Beam()
        {
            var t = new Texture2D(32, 256, TextureFormat.RGBA32, true, true) { wrapModeU = TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < 32; x++)
                {
                    float s = (x - 15.5f) / 16f, ang = y / 256f * Mathf.PI * 2f;
                    float across = Mathf.Exp(-s * s * 4.5f) * Mathf.Clamp01(1f - s * s);
                    float n = 0.35f + 1.3f * Mathf.PerlinNoise(x * 0.11f + Mathf.Cos(ang) * 2.6f + 9f, Mathf.Sin(ang) * 2.6f + 9f);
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
            // the air of the whole map: next to nothing in clear weather
            var ws = WeatherSystem.Instance;
            _rain = ws != null ? ws.EffectiveRain : 0f;
            float mfp = 400f;
            var stack = VolumeManager.instance.stack;
            var fog = stack != null ? stack.GetComponent<UnityEngine.Rendering.HighDefinition.Fog>() : null;
            if (fog != null && fog.enabled.value) mfp = fog.meanFreePath.value;
            _air = 0.02f + Mathf.Clamp01((140f - mfp) / 100f) * 0.3f + _rain * 0.25f + (ws != null ? ws.Gold * 0.05f : 0f);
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
            if (_sun != null)
            {
                Vector3 travel = _sun.transform.forward;
                float across = Vector3.Dot(travel, p.normal);
                if (Mathf.Abs(across) > 0.1f && travel.y < -0.02f)
                {
                    int side = across > 0f ? 1 : -1;
                    LR2SheetWalls.Panel.On(h, side, out float u, out float v, out _);
                    Vector3 at = p.Surface(u, v, side, 0.001f);
                    if (Open(at - p.normal * side * (p.thick + 0.08f), -travel, 150f))
                    {
                        float share = Mathf.Clamp01(_sun.intensity / Mathf.Max(1f, _sunMost));
                        Color c = _sun.color;
                        if (_sun.useColorTemperature) c *= Mathf.CorrelatedColorTemperatureToRGB(_sun.colorTemperature);
                        Land(lit.sun, p, side, at, travel, 8f, share * share, Tone(c));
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
                float d2 = d.sqrMagnitude, reach = Mathf.Min(s.range, 9f);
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
                Vector3 back = p.At(u, v, -side * (p.thick * 0.5f + 0.04f)), way = s.at - back;
                float len = way.magnitude;
                if (!Open(back, way / len, Mathf.Max(0f, len - 0.25f))) continue;
                best = lux;
                Land(lit.lamp, p, side, at, dir, 5f, Mathf.Clamp01(lux / 350f), Tone(s.colour));
            }
        }

        private static void Land(Ray1 r, LR2SheetWalls.Panel p, int side, Vector3 from, Vector3 dir, float most, float strength, Color colour)
        {
            r.on = strength > 0.01f;
            r.side = side;
            r.from = from; r.dir = dir; r.strength = strength; r.colour = colour;
            r.spot = Physics.Raycast(from + dir * 0.02f, dir, out var hit, most, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
            r.length = r.spot ? hit.distance + 0.02f : most;
            if (r.spot) { r.end = hit.point; r.normal = hit.normal; }
        }

        // ------------------------------------------------------------------------------------------------ the air

        private float Air(Vector3 p)
        {
            float a = _air, now = Time.time;
            for (int i = 0; i < s_puffs.Length; i++)
            {
                ref var q = ref s_puffs[i];
                if (q.life <= 0f) continue;
                float age = (now - q.born) / q.life;
                if (age >= 1f) { q.life = 0f; continue; }
                float reach = q.radius * (1f + age * 2.2f);
                float dx = p.x - q.at.x, dy = p.y - q.at.y - age * 0.3f, dz = p.z - q.at.z, d2 = dx * dx + dy * dy + dz * dz;
                if (d2 < reach * reach) a += q.strength * (1f - age) * (1f - d2 / (reach * reach)) * Mathf.Clamp01((now - q.born) * 8f);
            }
            a += FX.LR2LingerSmoke.Density(p) * 0.8f;
            return Mathf.Min(1f, a);
        }

        // ------------------------------------------------------------------------------------------------ each frame

        private struct Pick { public Ray1 ray; public LR2SheetWalls.Panel panel; public float radius, strength; public int seed; }
        private float[] _keys = new float[4096];
        private Pick[] _picks = new Pick[4096];
        private readonly Ray1[] _flashRays = new Ray1[48];
        private int _count;

        private void Offer(Ray1 r, LR2SheetWalls.Panel p, float radius, int seed, float strength, Vector3 eye)
        {
            if (_count >= _picks.Length) return;
            float d2 = (r.from - eye).sqrMagnitude;
            if (d2 > 60f * 60f) return;
            _picks[_count] = new Pick { ray = r, panel = p, radius = radius, seed = seed, strength = strength };
            _keys[_count] = -strength / (1f + Mathf.Sqrt(d2) * 0.12f);
            _count++;
        }

        private void LateUpdate()
        {
            var cam = Camera.main;
            foreach (var c in Camera.allCameras) if (cam == null || c.depth > cam.depth) cam = c;
            if (cam == null || _beams.mesh == null) return;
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

            Vector3 eye = cam.transform.position, right = cam.transform.right, up = cam.transform.up;
            _count = 0;
            foreach (var lit in s_lit)
            {
                if (lit.fresh) continue;
                if (lit.sun.on) Offer(lit.sun, lit.panel, lit.hole.r, lit.hole.seed, lit.sun.strength, eye);
                if (lit.lamp.on) Offer(lit.lamp, lit.panel, lit.hole.r, lit.hole.seed ^ 91, lit.lamp.strength, eye);
            }
            Flashes(eye);
            System.Array.Sort(_keys, _picks, 0, _count);

            _beams.Clear(); _spots.Clear(); _points.Clear();
            var all = Combatant.All;
            float time = Time.time;
            int drawn = Mathf.Min(_count, MostBeams);
            for (int i = 0; i < drawn; i++)
            {
                var pick = _picks[i];
                var r = pick.ray;
                float length = r.length;
                bool spot = r.spot;
                // a man in the light stops it
                for (int k = 0; k < all.Count; k++)
                {
                    var man = all[k];
                    if (man == null || !man.IsAlive) continue;
                    Vector3 foot = man.transform.position;
                    if ((foot - r.from).sqrMagnitude > 90f) continue;
                    if (Cut(r.from, r.dir, length, foot + Vector3.up * 0.25f, foot + Vector3.up * 1.6f, 0.27f, out float at)) { length = at; spot = false; }
                }
                Vector3 side0 = Vector3.Cross(r.dir, r.from + r.dir * (length * 0.5f) - eye);
                if (side0.sqrMagnitude < 1e-8f) continue;
                side0.Normalize();
                float vary = 0.6f + 0.7f * CellWall.Hash01(1, 2, pick.seed);
                float wide = 0.85f + 0.4f * CellWall.Hash01(3, 4, pick.seed);
                int first = _beams.v.Count;
                float any = 0f;
                for (int s = 0; s <= Segments; s++)
                {
                    float f = s / (float)Segments, t = length * f * f * 0.4f + length * f * 0.6f;
                    Vector3 p = r.from + r.dir * t, to = p - eye;
                    float dist = to.magnitude;
                    to /= Mathf.Max(dist, 1e-3f);
                    float against = Mathf.Clamp01(-Vector3.Dot(to, r.dir) * 0.55f + 0.5f);
                    float phase = 0.12f + 0.88f * against * against;
                    float along = Vector3.Cross(to, r.dir).magnitude;
                    float air = Air(p);
                    if (air > 0.03f) air *= 0.45f + 1.1f * Mathf.PerlinNoise(p.x * 3.1f + time * 0.35f, p.z * 3.1f + p.y * 4.3f - time * 0.22f);
                    float fade = (1f - f * f) * Mathf.Clamp01(1.15f - t / 6f) * Mathf.Clamp01((dist - 0.3f) / 0.9f) * Mathf.Clamp01(along * 3f);
                    float a = Mathf.Min(0.3f, 0.36f * pick.strength * vary * phase * air * fade) * _gain;
                    any = Mathf.Max(any, a);
                    float half = (pick.radius * 1.15f + t * 0.0045f) * wide;
                    var col = r.colour; col.a = a;
                    _beams.v.Add(p - side0 * half); _beams.v.Add(p + side0 * half);
                    float vv = t * 0.6f + pick.seed % 97 * 0.011f - time * 0.04f;
                    _beams.uv.Add(new Vector2(0f, vv)); _beams.uv.Add(new Vector2(1f, vv));
                    _beams.c.Add(col); _beams.c.Add(col);
                }
                if (any < 0.004f)
                {
                    int n = _beams.v.Count - first;
                    _beams.v.RemoveRange(first, n); _beams.uv.RemoveRange(first, n); _beams.c.RemoveRange(first, n);
                }
                else
                    for (int s = 0; s < Segments; s++)
                    {
                        int q = first + s * 2;
                        _beams.t.Add(q); _beams.t.Add(q + 2); _beams.t.Add(q + 1); _beams.t.Add(q + 1); _beams.t.Add(q + 2); _beams.t.Add(q + 3);
                    }

                // the spot
                if (spot)
                {
                    Vector3 n = r.normal, ax = Vector3.ProjectOnPlane(r.dir, n);
                    float stretch = 1f / Mathf.Max(0.3f, -Vector3.Dot(r.dir, n)), size = pick.radius * 1.8f + length * 0.0065f;
                    Vector3 a1 = ax.sqrMagnitude > 1e-4f ? ax.normalized : Vector3.Cross(n, Vector3.up).normalized, a2 = Vector3.Cross(n, a1);
                    float power = 3.2f * pick.strength * vary * Mathf.Clamp01(1f - length / 9f) * _gain;
                    var col = r.colour * power; col.a = 1f;
                    if (power > 0.02f) _spots.Quad(r.end + n * 0.004f, a1 * size * stretch, a2 * size, col);
                }

                // the bright point, seen looking into the light
                Vector3 look = r.from - eye;
                float far = look.magnitude;
                float into = -Vector3.Dot(look / Mathf.Max(far, 1e-3f), r.dir);
                if (into > 0f && Vector3.Dot(eye - r.from, pick.panel.normal * r.side) > 0f)
                {
                    float a = pick.strength * (0.18f * into + 0.9f * Mathf.Pow(into, 30f)) * Mathf.Clamp01(_gain);
                    var col = Color.Lerp(r.colour, Color.white, 0.35f); col.a = Mathf.Min(0.95f, a);
                    float size = Mathf.Max(pick.radius * 1.1f, far * 0.0009f);
                    _points.Quad(r.from, right * size, up * size, col);
                }
            }
            Drawn = drawn;
            _beams.Apply(); _spots.Apply(); _points.Apply();
            LastMs = (float)NetWorld.Ms(start);
        }

        private void Flashes(Vector3 eye)
        {
            int used = 0;
            float now = Time.time;
            for (int g = s_glows.Count - 1; g >= 0; g--)
            {
                var glow = s_glows[g];
                float left = 1f - (now - glow.born) / glow.seconds;
                if (left <= 0f) { s_glows.RemoveAt(g); continue; }
                float range = glow.k > 1.5f ? 14f : 6f;
                foreach (var lit in s_lit)
                {
                    if (used >= _flashRays.Length) return;
                    var p = lit.panel;
                    LR2SheetWalls.Panel.On(lit.hole, 1, out float u1, out float v1, out _);
                    Vector3 d = p.At(u1, v1, 0f) - glow.at;
                    float d2 = d.sqrMagnitude;
                    if (d2 > range * range || d2 < 0.04f) continue;
                    Vector3 dir = d / Mathf.Sqrt(d2);
                    float across = Vector3.Dot(dir, p.normal);
                    if (Mathf.Abs(across) < 0.15f) continue;
                    int side = across > 0f ? 1 : -1;
                    LR2SheetWalls.Panel.On(lit.hole, side, out float u, out float v, out _);
                    var r = _flashRays[used] ??= new Ray1();
                    r.on = true; r.side = side; r.spot = false; r.from = p.Surface(u, v, side, 0.001f); r.dir = dir; r.length = 2.5f;
                    r.colour = Tone(glow.colour);
                    used++;
                    Offer(r, p, lit.hole.r, lit.hole.seed ^ 7, Mathf.Clamp01(glow.k * 6f / d2) * left, eye);
                }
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
