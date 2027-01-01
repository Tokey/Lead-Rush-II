using System.Collections;
using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B420 (owner, 12-28: "also more lights", "dark thunder scenes", "HDR ultra extreme"): the lights of a place people have fought
    /// over for weeks. Work lamps over the walls, strings of bare bulbs, floodlights on masts, headlights of a car outside a gap,
    /// fires behind the walls and on roofs, turning beacons, a flickering sign and lit windows, slag, hand flares, harbour masts,
    /// range markers and a searchlight; the sky over it is in <c>LR2WarLights.Sky.cs</c>.
    /// <para>For the eye only: no collider, nothing solid where a player walks, nothing a round would hit. Placed from the map (rays
    /// against its walls) and timed from the place, so every player of a match sees the same. Bots' sight reads none of it.</para>
    /// <para>Cost: everything that glows is one mesh of flat cards in one draw, the fixtures a second one, the fires one each. Of the
    /// real lights only the nearest and brightest few are on (<see cref="Spots"/> + <see cref="Points"/>); the others only glow.</para>
    /// <c>-lr2NoWarLights</c> turns it off.
    /// </summary>
    public static partial class LR2WarLights
    {
        public static bool Enabled => (NetWorld.On || !LR2RunFlags.HasFlag("-lr2NoWarLights"))
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Look") || LR2RunFlags.HasFlag("-lr2WarLights"));

        internal static void OnMapLoaded(Scene scene)
        {
            string n = scene.name;
            if (n != "LR2_Foundry" && n != "LR2_Deadsector" && n != "LR2_Saltworks" && n != "LR2_TestRange") return;
            if (!Enabled || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var go = new GameObject("[LR2 War Lights]");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<Runner>();
        }

        private const int Spots = 4, Points = 2, ShadowSpots = 2, Cards = 2400;
        /// <summary>The atlas has five pictures side by side: a soft glow, a hot spot, a beam, a cracked crust, a cloud.</summary>
        private const int Glow = 0, Core = 1, Beam = 2, Crack = 3, Cloud = 4;

        private static readonly Color Tungsten = new Color(1f, 0.66f, 0.34f), Sodium = new Color(1f, 0.52f, 0.14f), Mercury = new Color(0.82f, 0.90f, 0.92f),
            Red = new Color(1f, 0.09f, 0.04f), Amber = new Color(1f, 0.36f, 0.025f), Fire = new Color(1f, 0.42f, 0.10f);

        /// <summary>One real light the map would like to have. The pool decides which of them are on.</summary>
        private static Runner s_runner;

        /// <summary>B424: every lamp and fire the map would like to have, for the light through holes.</summary>
        internal static void Lamps(System.Collections.Generic.List<LR2HoleLight.Source> to)
        {
            if (s_runner != null) s_runner.LampsInto(to);
        }

        private sealed partial class Runner
        {
            internal void LampsInto(System.Collections.Generic.List<LR2HoleLight.Source> to)
            {
                foreach (var m in _lamps)
                    if (m.level > 0.05f) to.Add(new LR2HoleLight.Source { at = m.at, dir = m.dir, colour = m.colour, candela = m.candela * m.level, range = m.range,
                        cone = m.point ? -1f : Mathf.Cos(Mathf.Max(m.angle, 20f) * 0.5f * Mathf.Deg2Rad) });
            }
        }

        private sealed class Lamp
        {
            public Vector3 at, dir = Vector3.down;
            public Color colour;
            public float candela, range, angle, inner, volume = 0.6f, level = 1f, radius = 0.1f;
            public bool point, shadow;
            public LR2LampCookies.Kind cookie = (LR2LampCookies.Kind)(-1);
            public uint seed;
            public float score, share;       // how much it matters now; how far it has come on (0..1)
            public int slot = -1;
        }

        /// <summary>Something that shows: cards in the glow mesh, and often a lamp.</summary>
        private abstract class Thing
        {
            public abstract void Draw(Runner r, float t, float dt);
        }

        private sealed partial class Runner : MonoBehaviour
        {
            private void Awake() => s_runner = this;
            private readonly List<Object> _owned = new List<Object>();
            private readonly List<Lamp> _lamps = new List<Lamp>(64);
            private readonly List<Thing> _things = new List<Thing>(64);
            private readonly List<LR2.FX.LR2FireShow> _fires = new List<LR2.FX.LR2FireShow>();
            private readonly List<Lamp> _wanted = new List<Lamp>(64);
            private System.Comparison<Lamp> _byScore;
            private Light[] _pool;
            private HDAdditionalLightData[] _poolHd;
            private Lamp[] _held;
            private LR2Places.Builder _metal;
            private string _map;
            private Vector3 _view, _right, _up, _forward;
            private bool _built;
            private float _nextChoice, _nextMapLamps;
            /// <summary>0..1: how much the dark has come (lamps matter then).</summary>
            private float _night;
            /// <summary>How strongly what glows is drawn: dim in daylight, hot in the dark.</summary>
            private float _hot = 1f;
            private System.Random _rng;
            private readonly bool _log = LR2RunFlags.HasFlag("-lr2WarLightsLog");      // once: asking makes garbage

            private float R(float a, float b) => a + (b - a) * (float)_rng.NextDouble();

            private IEnumerator Start()
            {
                // after the walls and the places of the map are there
                for (int i = 0; i < 6; i++) yield return null;
                _map = InCity ? CityMap : gameObject.scene.name;
                _rng = new System.Random(WallBreach.StableHash(_map + " war lights"));
                _byScore = (a, b) => b.score.CompareTo(a.score);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                _metal = new LR2Places.Builder(3, 4201);
                double longest = 0;
                System.Action[] steps = InCity ? new System.Action[] { BuildCards, BuildPool, BuildCity, BuildCityFires0, BuildCityFires1, BuildCityFires2, BuildCityFires3, BuildCitySmoke, BuildSky }
                    : new System.Action[] { BuildCards, BuildPool, FindWalls, BuildWallThings, BuildFires, BuildSpecial, BuildWindows, BuildSky };
                foreach (var step in steps)
                {
                    yield return null;
                    sw.Restart();
                    try { step(); }
                    catch (System.Exception e) { Debug.LogWarning("[LR2] War lights, " + step.Method.Name + " failed: " + e); }
                    longest = System.Math.Max(longest, sw.Elapsed.TotalMilliseconds);
                    if (_log) Debug.Log($"[LR2] War lights step {step.Method.Name}: {sw.Elapsed.TotalMilliseconds:F1} ms");
                }
                if (PostsOn)
                {
                    yield return null;
                    sw.Restart();
                    FindGround();
                    double ground = sw.Elapsed.TotalMilliseconds;
                    do yield return null; while (!ScanGround(sw));
                    yield return null;
                    double posts = 0;
                    System.Action[] later = { BuildPostLights, BuildWallPosts, BuildCeilingPosts, Embers };
                    foreach (var step in later)
                    {
                        sw.Restart();
                        try { step(); }
                        catch (System.Exception e) { Debug.LogWarning("[LR2] War posts, " + step.Method.Name + " failed: " + e); }
                        posts = System.Math.Max(posts, sw.Elapsed.TotalMilliseconds);
                        yield return null;
                    }
                    longest = System.Math.Max(longest, System.Math.Max(ground, posts));
                    if (_log) Debug.Log($"[LR2] War posts steps: ground {ground:F1} ms, longest of the rest {posts:F1} ms, {_metal.Verts} fixture verts");
                }
                yield return null;
                BuildFixtures();
                _built = true;
                if (LR2RunFlags.HasFlag("-lr2WarLightsCost")) StartCoroutine(Cost());
                Debug.Log($"[LR2] War lights ({_map}): {_things.Count} things, {_lamps.Count} lamps, {_fires.Count} fires, longest frame {longest:F0} ms");
            }

            private bool _away;

            /// <summary>For the check (<c>-lr2WarLightsCost</c>): all of it on and off in turns of 24 frames, in an order of its own, and
            /// both frame times in the log. The same match is measured with and without, which two runs of bots never are.</summary>
            private IEnumerator Cost()
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var times = new[] { new List<float>(8192), new List<float>(8192) };
                var order = new System.Random(5);
                for (int turn = 1; ; turn++)
                {
                    int s = order.Next(2);
                    Away(s == 0);
                    for (int i = 0; i < 24; i++)
                    {
                        clock.Restart();
                        yield return null;
                        float ms = (float)clock.Elapsed.TotalMilliseconds;
                        if (ms > 40f) Debug.Log($"[LR2] War lights long frame {ms:F0} ms, {(s == 0 ? "off" : "on")}, frame {i} of the turn, t {Time.timeSinceLevelLoad:F1}");
                        if (i >= 12) times[s].Add(ms);      // the upscaler and the eye settle first
                    }
                    if (turn % 10 != 0) continue;
                    var a = times[0].ToArray(); var b = times[1].ToArray();
                    System.Array.Sort(a); System.Array.Sort(b);
                    if (a.Length == 0 || b.Length == 0) continue;
                    Debug.Log($"[LR2] War lights cost ({_map}): off median {a[a.Length / 2]:F2} quarter {a[a.Length / 4]:F2} ({a.Length}), on median {b[b.Length / 2]:F2} quarter {b[b.Length / 4]:F2} ({b.Length})");
                }
            }

            private void Away(bool away)
            {
                _away = away;
                foreach (var r in GetComponentsInChildren<MeshRenderer>(true)) r.forceRenderingOff = away;
                foreach (var f in _fires) f.Visible(!away);
                if (away) foreach (var l in _pool) l.enabled = false;
                foreach (var d in _puddles) d.enabled = !away;
                if (away && _postLights != null) foreach (var l in _postLights) l.enabled = false;
            }

            private void LateUpdate()
            {
                if (!_built || _away || _pool == null) return;
                var weather = WeatherSystem.Instance;
                var cam = weather != null ? weather.ActiveViewCamera() : LR2Math.CachedMainCamera();
                if (cam == null) return;
                var ct = cam.transform;
                _view = ct.position; _right = ct.right; _up = ct.up; _forward = ct.forward;
                float t = Time.time, dt = Time.deltaTime;
                _night = WeatherSystem.Night;
                _hot = Mathf.Lerp(0.35f, 1f, _night);
                _n = _fn = 0;
                for (int i = 0; i < _things.Count; i++) _things[i].Draw(this, t, dt);
                DrawMapLamps(t);
                ShowCards();
                if (_log && t >= _nextMapLamps)
                {
                    _nextMapLamps = t + 1f;
                    int on = 0; foreach (var l in _pool) if (l.enabled) on++;
                    Debug.Log($"[LR2] War lights now: {_n} cards, {on} lights on, night {_night:F2}, eye {_view}, map lamps {LR2Lamp.Lamps.Count}");
                }
                for (int i = 0; i < _fires.Count; i++) _fires[i].Tick();
                if (t >= _nextChoice || t < _nextChoice - 1f) { _nextChoice = t + 0.3f; Choose(); }
                DriveLights(dt);
                DrivePosts(t, dt);
            }

            // ------------------------------------------------------------------ the lamps of the map itself get a hot source and a glow
            private void DrawMapLamps(float t)
            {
                var all = LR2Lamp.Lamps;
                for (int i = 0; i < all.Count; i++)
                {
                    var l = all[i];
                    if (l == null || l.gameObject.scene != gameObject.scene) continue;
                    float level = l.Burning;
                    if (level <= 0.02f) continue;
                    Vector3 p = l.Place;
                    Color c = l.GlowColour;
                    // the hot spot sits in the glass, a hand towards the eye so the fixture does not cut it
                    Spot(p + (_view - p).normalized * 0.09f, 0.045f, c * (14f * level * _hot), Core);
                    Spot(p + (_view - p).normalized * 0.25f, 0.55f, c * (0.55f * level * _night), Glow);
                }
            }

            // ------------------------------------------------------------------ the real lights: the few that matter most
            private void BuildPool()
            {
                _pool = new Light[Spots + Points];
                _poolHd = new HDAdditionalLightData[Spots + Points];
                _held = new Lamp[Spots + Points];
                for (int i = 0; i < _pool.Length; i++)
                {
                    var go = new GameObject("War light " + i);
                    go.SetActive(false);
                    go.transform.SetParent(transform, false);
                    var l = go.AddComponent<Light>();
                    l.type = i < Spots ? LightType.Spot : LightType.Point;
                    l.lightUnit = LightUnit.Candela;
                    l.intensity = 0f;
                    var hd = go.AddComponent<HDAdditionalLightData>();
                    hd.fadeDistance = 90f;
                    hd.volumetricFadeDistance = 70f;
                    if (i < ShadowSpots)
                    {
                        // the heroes: a shadow map drawn when the light takes its place, then kept
                        l.shadows = LightShadows.Hard;
                        hd.EnableShadows(true);
                        hd.SetShadowResolutionOverride(true);
                        hd.SetShadowResolution(512);
                        hd.shadowNearPlane = 0.2f;
                        hd.shadowUpdateMode = ShadowUpdateMode.OnDemand;
                        hd.shadowFadeDistance = 70f;
                    }
                    else l.shadows = LightShadows.None;
                    // the spots light what they face and no more; the two point lamps are the fires, whose glow also shows in reflections
                    if (i < Spots && LR2Places.FrameCuts && !InCity) hd.includeForRayTracing = false;
                    go.SetActive(true);
                    l.enabled = false;
                    _pool[i] = l; _poolHd[i] = hd;
                    LR2DustLights.Also(l);
                }
            }

            private void Choose()
            {
                _wanted.Clear();
                for (int i = 0; i < _lamps.Count; i++)
                {
                    var m = _lamps[i];
                    Vector3 to = m.at - _view;
                    float d = Mathf.Max(6f, to.magnitude);
                    // what is behind the eye and out of reach of it matters little
                    float front = Vector3.Dot(to, _forward) > -m.range ? 1f : 0.15f;
                    m.score = m.level <= 0.01f || d > 75f ? 0f : m.candela * m.level * front / (d * d) * (m.slot >= 0 ? 1.35f : 1f) * (m.shadow ? 2f : 1f);
                    _wanted.Add(m);
                }
                _wanted.Sort(_byScore);
                int spots = 0, points = 0;
                for (int i = 0; i < _wanted.Count; i++)
                {
                    var m = _wanted[i];
                    bool on = m.score > 0f && (m.point ? points++ < Points : spots++ < Spots);
                    if (on && m.slot < 0) Seat(m);
                    else if (!on && m.slot >= 0) m.score = 0f;
                }
            }

            private void Seat(Lamp m)
            {
                int from = m.point ? Spots : 0, to = m.point ? Spots + Points : Spots;
                int free = -1;
                // a lamp that wants a shadow takes a seat with one first, the others leave those for last
                for (int k = from; k < to; k++)
                {
                    int i = m.shadow || m.point ? k : to - 1 - k + from;
                    if (_held[i] == null) { free = i; break; }
                }
                if (free < 0) return;      // the one that leaves is still fading; next time
                _held[free] = m;
                m.slot = free;
                var l = _pool[free];
                var hd = _poolHd[free];
                l.transform.SetPositionAndRotation(m.at, Quaternion.LookRotation(m.dir, Mathf.Abs(m.dir.y) > 0.99f ? Vector3.forward : Vector3.up));
                l.color = m.colour;
                l.range = m.range;
                if (!m.point) { l.spotAngle = m.angle; l.innerSpotAngle = m.inner; }
                l.cookie = null;
                if ((int)m.cookie >= 0) LR2LampCookies.Apply(l, m.cookie, m.seed);
                hd.volumetricDimmer = m.volume;
                hd.affectsVolumetric = m.volume > 0f;
                l.shapeRadius = m.radius;
                if (free < ShadowSpots) { hd.EnableShadows(m.shadow); if (m.shadow) hd.RequestShadowMapRendering(); }
            }

            private void DriveLights(float dt)
            {
                for (int i = 0; i < _pool.Length; i++)
                {
                    var m = _held[i];
                    var l = _pool[i];
                    if (m == null) { if (l.enabled) l.enabled = false; continue; }
                    m.share = Mathf.MoveTowards(m.share, m.score > 0f ? 1f : 0f, dt * 2.5f);
                    if (m.share <= 0f && m.score <= 0f) { _held[i] = null; m.slot = -1; l.enabled = false; continue; }
                    float power = m.candela * m.level * m.share * Mathf.Lerp(0.2f, 1f, _night);
                    l.enabled = power > 5f;
                    l.intensity = power;
                    if (!m.point && !m.shadow) l.transform.rotation = Quaternion.LookRotation(m.dir, Mathf.Abs(m.dir.y) > 0.99f ? Vector3.forward : Vector3.up);
                }
            }

            private Lamp AddLamp(Vector3 at, Color colour, float candela, float range)
            {
                var m = new Lamp { at = at, colour = colour, candela = candela, range = range, point = true, seed = (uint)_rng.Next() };
                _lamps.Add(m);
                return m;
            }

            private Lamp AddSpot(Vector3 at, Vector3 dir, Color colour, float candela, float range, float angle, LR2LampCookies.Kind cookie)
            {
                var m = AddLamp(at, colour, candela, range);
                m.point = false; m.dir = dir.normalized; m.angle = angle; m.inner = angle * 0.45f; m.cookie = cookie;
                return m;
            }

            private void OnDestroy()
            {
                foreach (var f in _fires) f.Drop();
                _fires.Clear();
                foreach (var o in _owned) if (o != null) Destroy(o);
                _owned.Clear();
            }
        }
    }
}
