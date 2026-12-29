using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>The points of one piece of cloth in a merged mesh.</summary>
        private struct WarSpan { public int from, count; }

        /// <summary>The cloth of one material in the wind: every point goes out and back by how free it is. Only the pieces near the
        /// eye and in its view are worked out; nothing is while none of it is seen.</summary>
        private sealed class WarCloth : MonoBehaviour
        {
            private const float Near = 26f, Still = 32f;      // the whole sway up to Near metres from the eye, none from Still
            private struct Piece { public int from, count; public Bounds box; public bool moved; }
            private static readonly Plane[] s_view = new Plane[6];

            private Mesh _mesh;
            private Renderer _renderer;
            private Vector3[] _rest, _now, _restNormal, _normal;
            private float[] _loose;
            private Piece[] _pieces;
            private Vector3 _sunAt;
            private float _phase;
            private int _frame;
            private bool _all = true;

            public void Init(Mesh mesh, List<Vector3> rest, List<Vector3> normals, List<float> loose, List<WarSpan> spans)
            {
                _mesh = mesh;
                _mesh.MarkDynamic();
                var b = _mesh.bounds; b.Expand(1f); _mesh.bounds = b;
                _rest = rest.ToArray();
                _now = rest.ToArray();
                _restNormal = normals.ToArray();
                _normal = normals.ToArray();
                _loose = loose.ToArray();
                _pieces = new Piece[spans.Count];
                for (int k = 0; k < spans.Count; k++)
                {
                    var s = spans[k];
                    var box = new Bounds(_rest[s.from], Vector3.zero);
                    for (int i = s.from + 1; i < s.from + s.count; i++) box.Encapsulate(_rest[i]);
                    box.Expand(0.8f);
                    _pieces[k] = new Piece { from = s.from, count = s.count, box = box };
                }
                _renderer = GetComponent<Renderer>();
            }

            private void Update()
            {
                float dt = Time.deltaTime;
                if (dt <= 0f || _renderer == null || !_renderer.isVisible) return;
                var ws = WeatherSystem.Instance;
                float wind = ws != null ? WeatherSystem.Wind : 0.3f;
                Vector3 dir = ws != null && ws.windZone != null ? ws.windZone.transform.forward : new Vector3(0.8f, 0f, 0.6f);
                dir.y = 0f;
                dir.Normalize();
                _phase = Mathf.Repeat(_phase + dt * (2.2f + 6f * wind), 2000f * Mathf.PI);
                if ((++_frame & 1) == 0) return;      // every other frame is enough for cloth this slow
                var cam = ws != null ? ws.ActiveViewCamera() : LR2Math.CachedMainCamera();
                if (cam == null) return;
                Vector3 eye = cam.transform.position;
                GeometryUtility.CalculateFrustumPlanes(cam, s_view);
                // the normals are turned to the sun, so that thin cloth is lit from both sides
                var sun = ws != null ? ws.SunLight : null;
                Vector3 to = sun != null ? -sun.transform.forward : Vector3.zero;
                if (Vector3.Dot(to, _sunAt) < 0.998f && to != Vector3.zero) { _sunAt = to; _all = true; }
                float reach = 0.05f + 0.22f * Mathf.Min(1.2f, wind);
                bool changed = false;
                for (int k = 0; k < _pieces.Length; k++)
                {
                    ref var c = ref _pieces[k];
                    float live = Mathf.Clamp01((Still - Mathf.Sqrt(c.box.SqrDistance(eye))) / (Still - Near));
                    if (live > 0f && GeometryUtility.TestPlanesAABB(s_view, c.box)) { Move(c.from, c.count, reach * live, dir, to); c.moved = true; }
                    // gone out of reach, or the sun has moved on: at rest, the normals turned anew
                    else if (_all || c.moved && live <= 0f) { Move(c.from, c.count, 0f, dir, to); c.moved = false; }
                    else continue;
                    changed = true;
                }
                _all = false;
                if (!changed) return;
                _mesh.SetVertices(_now);
                _mesh.SetNormals(_normal);
            }

            private void Move(int from, int count, float reach, Vector3 dir, Vector3 sun)
            {
                for (int i = from; i < from + count; i++)
                {
                    Vector3 p = _rest[i], n = _restNormal[i];
                    float w = _loose[i] * reach;
                    if (w > 0f)
                    {
                        float a = _phase + p.x * 2.3f + p.z * 1.9f + p.y * 3.1f, b = _phase * 1.7f + p.x * 5.3f - p.z * 4.1f;
                        float push = w * (Mathf.Sin(a) * 0.6f + Mathf.Sin(b) * 0.4f);
                        float lift = push < 0f ? -0.25f : 0.25f;
                        // the slope of the push tilts the normal: worked out here, not from the triangles of the whole map
                        float ca = Mathf.Cos(a) * 0.6f * w, cb = Mathf.Cos(b) * 0.4f * w;
                        float gx = ca * 2.3f + cb * 5.3f, gy = ca * 3.1f, gz = ca * 1.9f - cb * 4.1f;
                        float f = (dir.x * n.x + lift * n.y + dir.z * n.z) / Mathf.Max(0.3f, 1f + dir.x * gx + lift * gy + dir.z * gz);
                        n = new Vector3(n.x - gx * f, n.y - gy * f, n.z - gz * f).normalized;
                        p = new Vector3(p.x + dir.x * push, p.y + push * lift, p.z + dir.z * push);
                    }
                    _now[i] = p;
                    _normal[i] = Vector3.Dot(n, sun) < 0f ? -n : n;
                }
            }
        }

        /// <summary><c>-lr2WarPerf</c>: what the war things cost. All of them are switched off and on at random every 16 frames and the
        /// frame times of both states compared.</summary>
        private sealed class WarCost : MonoBehaviour
        {
            private string _map;
            public void Init(string map) { _map = map; StartCoroutine(Run()); }

            private System.Collections.IEnumerator Run()
            {
                yield return new WaitForSeconds(3f);      // all of it is built by then
                var mine = new List<Renderer>();
                var lamps = new List<Light>();
                foreach (Transform t in transform)
                {
                    if (!t.name.StartsWith("war", System.StringComparison.Ordinal)) continue;
                    mine.AddRange(t.GetComponentsInChildren<Renderer>());
                    lamps.AddRange(t.GetComponentsInChildren<Light>());
                }
                var times = new[] { new List<float>(4096), new List<float>(4096) };
                var order = new System.Random(1);
                var clock = new System.Diagnostics.Stopwatch();
                for (int turn = 1; ; turn++)
                {
                    int s = order.Next(2);
                    foreach (var r in mine) if (r != null) r.forceRenderingOff = s == 0;
                    foreach (var l in lamps) if (l != null) l.enabled = s == 1;
                    for (int i = 0; i < 16; i++)
                    {
                        clock.Restart();
                        yield return null;
                        if (i >= 8) times[s].Add((float)clock.Elapsed.TotalMilliseconds);
                    }
                    if (turn % 20 != 0) continue;
                    int seen = 0;
                    if (s == 1) foreach (var r in mine) if (r != null && r.isVisible) seen++;
                    var a = times[0].ToArray(); var b = times[1].ToArray();
                    System.Array.Sort(a); System.Array.Sort(b);
                    if (a.Length > 0 && b.Length > 0)
                        Debug.Log($"[LR2] War cost ({_map}): off {a[a.Length / 2]:F2}/{a[a.Length / 4]:F2} on {b[b.Length / 2]:F2}/{b[b.Length / 4]:F2} ms (median/lower quarter, {a.Length}/{b.Length} frames), {mine.Count} renderers, {seen} visible, {lamps.Count} lamps");
                }
            }
        }

        /// <summary>A burning wreck outside the walls: looks and light only, nobody is hurt and nothing is heard.</summary>
        private sealed class WarFire : MonoBehaviour
        {
            private LR2FireShow _show;

            public void Init(float width, int seed)
            {
                _show = new LR2FireShow(transform, seed);
                float w = Mathf.Min(1.6f, width);
                _show.Tall(Vector3.zero, 1.5f * w, 0.8f * w, 1f, true, 1);
                _show.Tall(new Vector3(0.75f * w, -0.2f, 0.25f * w), 0.9f * w, 0.5f * w, 0.9f, true, 2);
                _show.Row(new Vector3(-0.5f * w, -0.15f, -0.2f * w), 0.55f * w, 1.4f * w, 20f, 0.9f, 3);
                _show.Build(new Bounds(Vector3.up * 2f, new Vector3(8f, 7f, 8f)), new Bounds(Vector3.up * 6f, new Vector3(20f, 14f, 20f)), 150f, false);
                _show.InTheDark = 1f;
                _show.Scenery = true;
                _show.Lamp(Vector3.up * (1.1f * w), w, 40000f * w, 16f, false);
                if (!FrameCuts) return;
                // beyond the walls: the flame cards and their lamp stay out of the ray traced scene
                foreach (var r in GetComponentsInChildren<Renderer>(true)) r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                foreach (var l in GetComponentsInChildren<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(true)) l.includeForRayTracing = false;
            }

            private void Update() => _show?.Tick();

            private void OnDestroy() => _show?.Drop();
        }

        /// <summary>Birds that circle far off: one mesh for a flock, its wings beaten on the processor.</summary>
        private sealed class WarBirds : MonoBehaviour
        {
            private const int Each = 9;
            private struct Bird { public float angle, radius, height, speed, beat, size; }
            private readonly Bird[] _birds = new Bird[Each];
            private readonly Vector3[] _v = new Vector3[Each * 6];
            private Mesh _mesh;
            private Renderer _renderer;

            public void Init(Mesh mesh, System.Random r)
            {
                float R(float a, float b) => a + (b - a) * (float)r.NextDouble();
                for (int i = 0; i < Each; i++)
                    _birds[i] = new Bird { angle = R(0f, 6.28f), radius = R(9f, 24f), height = R(-5f, 5f), speed = R(0.25f, 0.45f), beat = R(0f, 6.28f), size = R(0.5f, 0.75f) };
                _mesh = mesh;
                _mesh.MarkDynamic();
                _mesh.vertices = _v;
                var t = new int[Each * 12];
                for (int i = 0, k = 0; i < Each; i++)
                    for (int w = 0; w < 2; w++)
                    {
                        int a = i * 6 + w * 3;
                        t[k++] = a; t[k++] = a + 1; t[k++] = a + 2;
                        t[k++] = a; t[k++] = a + 2; t[k++] = a + 1;
                    }
                _mesh.triangles = t;
                _mesh.bounds = new Bounds(Vector3.zero, new Vector3(70f, 20f, 70f));
                _renderer = GetComponent<Renderer>();
            }

            private void Update()
            {
                float time = Time.time;
                if (_renderer == null || !_renderer.isVisible && time > 2f) return;
                for (int i = 0; i < Each; i++)
                {
                    var b = _birds[i];
                    float a = b.angle + time * b.speed;
                    var at = new Vector3(Mathf.Cos(a) * b.radius, b.height + Mathf.Sin(time * 0.3f + b.beat) * 2f, Mathf.Sin(a) * b.radius);
                    var ahead = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * b.size;
                    var side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * b.size;
                    // beats, then glides
                    float beat = Mathf.Sin(time * 9f + b.beat * 5f) * Mathf.Clamp01(Mathf.Sin(time * 0.8f + b.beat * 3f) * 2f);
                    var up = Vector3.up * (beat * b.size * 0.55f);
                    int k = i * 6;
                    _v[k] = at + ahead * 0.45f; _v[k + 1] = at - side + up - ahead * 0.15f; _v[k + 2] = at - ahead * 0.35f;
                    _v[k + 3] = at + ahead * 0.45f; _v[k + 4] = at - ahead * 0.35f; _v[k + 5] = at + side + up - ahead * 0.15f;
                }
                _mesh.vertices = _v;
            }
        }

        private sealed partial class War
        {
            private void Birds(Vector3 at)
            {
                if (skins[(int)M.Paints] == null) return;
                var m = new Material(skins[(int)M.Rubber] ?? skins[(int)M.Paints]) { name = "LR2 war birds", hideFlags = HideFlags.DontSave };
                map.owned.Add(m);
                var mesh = new Mesh { name = "LR2 war birds", hideFlags = HideFlags.DontSave };
                map.owned.Add(mesh);
                var go = Draw(map.home, "war birds", mesh, new[] { m }, false);
                go.transform.position = at;
                go.AddComponent<WarBirds>().Init(mesh, new System.Random(rng.Next()));
            }

            private ParticleSystem Particles(string name, Vector3 at, Material mat, Vector2Int tiles, int max)
            {
                var go = new GameObject(name) { layer = LR2Layers.Debris };
                go.transform.SetParent(map.home, false);
                go.transform.position = at;
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.useAutoRandomSeed = false;
                ps.randomSeed = (uint)rng.Next(1, int.MaxValue);
                var main = ps.main;
                main.maxParticles = max;
                main.loop = true;
                main.prewarm = true;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startSpeed = 0f;
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
                if (tiles.x * tiles.y > 1)
                {
                    var sheet = ps.textureSheetAnimation;
                    sheet.enabled = true;
                    sheet.numTilesX = tiles.x;
                    sheet.numTilesY = tiles.y;
                    sheet.startFrame = new ParticleSystem.MinMaxCurve(0f);
                    sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
                }
                var pr = go.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = mat;
                pr.maxParticleSize = 3f;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                return ps;
            }

            private static void Fade(ParticleSystem ps, Color from, Color to, float full, float peak)
            {
                var color = ps.colorOverLifetime;
                color.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(from, 0f), new GradientColorKey(to, 0.3f), new GradientColorKey(to, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak, full), new GradientAlphaKey(peak * 0.6f, 0.65f), new GradientAlphaKey(0f, 1f) });
                color.color = g;
            }

            /// <summary>A column of smoke from a fire <paramref name="width"/> metres across: soft, large, leaning with the wind.</summary>
            private void Column(Vector3 at, float width, float dark, bool fire)
            {
                var lib = LR2FxLibrary.Instance;
                if (lib == null || lib.smokeLit == null) return;
                // the simulated column where it is a fire's smoke; the thin smoke of a cooker stays as it was
                if (width >= 0.6f && LR2SmokeColumns.Enabled)
                {
                    int seed = rng.Next(1, int.MaxValue);      // the same one draw as the puffs took, so nothing else moves
                    bool skyline = width >= 3f;
                    float height = skyline ? Mathf.Clamp(width * 6.5f, 27f, 76f) : 8f + 7f * width;
                    LR2SmokeColumns.Add(map.home, at + Vector3.down * (skyline ? 0f : 0.6f), height, dark > 0.2f, (skyline ? 0.96f : 0.82f) * (seed % 3 == 0 ? 0.78f : 1f), fire ? (skyline ? 0.8f : 1f) : 0f, seed);
                    return;
                }
                var ps = Particles("war smoke", at, lib.smokeLit, lib.smokeLitTiles, 220);
                var main = ps.main;
                float life = 34f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.85f, life * 1.1f);
                main.startSize = new ParticleSystem.MinMaxCurve(width * 0.9f, width * 1.5f);
                var emission = ps.emission;
                emission.rateOverTime = 5.5f;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = width * 0.25f;
                shape.rotation = new Vector3(90f, 0f, 0f);
                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.World;
                float rise = width * 0.34f;
                vel.x = new ParticleSystem.MinMaxCurve(width * 0.11f, width * 0.19f);
                vel.y = new ParticleSystem.MinMaxCurve(rise * 0.8f, rise * 1.15f);
                vel.z = new ParticleSystem.MinMaxCurve(width * 0.02f, width * 0.08f);
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.8f), new Keyframe(0.3f, 2.3f), new Keyframe(1f, 4.6f)));
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = width * 0.16f;
                noise.frequency = 0.7f / width;
                noise.scrollSpeed = 0.05f;
                var rot = ps.rotationOverLifetime;
                rot.enabled = true;
                rot.z = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
                var c = new Color(dark, dark * 0.96f, dark * 0.93f);
                Fade(ps, fire ? new Color(0.55f, 0.28f, 0.13f) : c, c, 0.12f, 0.42f);
                ps.Play();
            }

            /// <summary>The game's own fire cards at the foot of a smoke column, with a lamp that flickers on what stands round it.</summary>
            private void Flames(Vector3 at, float width)
            {
                if (!LR2FireKit.Enabled || !LR2FireKit.Ready()) return;
                var go = new GameObject("war fire") { layer = LR2Layers.Debris };
                go.transform.SetParent(map.home, false);
                go.transform.position = at;
                go.AddComponent<WarFire>().Init(width, Mathf.RoundToInt(at.x * 13f) * 7919 ^ Mathf.RoundToInt(at.z * 13f) * 104729);
            }

            /// <summary>Sparks and flecks of ash that rise from a fire outside the walls.</summary>
            private void Embers(Vector3 at)
            {
                var lib = LR2FxLibrary.Instance;
                if (lib == null || lib.embers == null) return;
                var ps = Particles("war embers", at + Vector3.up * 1.2f, lib.embers, Vector2Int.one, 90);
                var main = ps.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 7f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.15f), new Color(1f, 0.3f, 0.05f));
                var emission = ps.emission;
                emission.rateOverTime = 14f;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 1f;
                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(0.1f, 0.9f);
                vel.y = new ParticleSystem.MinMaxCurve(0.5f, 1.8f);
                vel.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.5f);
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 0.6f;
                noise.frequency = 0.5f;
                ps.Play();
            }
        }
    }
}
