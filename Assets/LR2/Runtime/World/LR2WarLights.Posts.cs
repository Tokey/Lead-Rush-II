using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B420, second round: small practical lamps all over the ground people fight on, so that nearly every place has a lamp or its
    /// pool in view. Bulkheads, tubes and red door lamps flat on walls above head height, tubes under ceilings, embers on open floor,
    /// puddles under the lamps to mirror them. Found from the walkable ground at load. No collider, at most 10 cm off a wall.
    /// Their light is a pool of small unshadowed spots given to the nearest; far ones show glass and a soft stain on the wall only.
    /// A lamp whose wall is broken away goes out. <c>-lr2NoPosts</c> turns them off.
    /// </summary>
    public static partial class LR2WarLights
    {
        private const int PostLights = 18, MaxWall = 104, MaxCeiling = 24, MaxEmbers = 16;

        private sealed class Post : Thing
        {
            public Vector3 at, normal, side, floor;
            public Color colour;
            public int kind, seed;      // 0 bulkhead, 1 tube on a wall, 2 tube under a ceiling
            public bool fault, gone;
            public float candela, level, share, score;
            public int slot = -1;
            // its points in the mesh of fixtures: the lamp from first, its cable from wired to end; two places the cable is clipped to
            public int first, wired, end;
            public Vector3 lead, far;
            public bool held;                  // a wall was found behind the lamp when it was put up
            public bool bare;                  // the cable has lost its wall (or the lamp has)
            public bool drawnGone, drawnBare;

            public override void Draw(Runner r, float t, float dt)
            {
                if (gone) { level = 0f; return; }
                level = fault ? Faulty(t, seed) : 0.95f + 0.1f * Noise(t * 7f, seed);
                r.PostGlow(this);
            }
        }

        private sealed partial class Runner
        {
            private struct Spotted { public Vector3 at, normal, floor; public uint order; }

            private readonly List<Vector3> _ground = new List<Vector3>(1024);
            private readonly List<Spotted> _walls = new List<Spotted>(2048), _roofs = new List<Spotted>(256);
            private readonly List<Post> _posts = new List<Post>(128);
            private Light[] _postLights;
            private Post[] _postHeld;
            private readonly List<Post> _postWanted = new List<Post>(128);
            private System.Comparison<Post> _postOrder;
            private float _nextPostChoice;
            private int _postCheck, _scanned;
            private Texture2D _wetShape;
            private Material _wetWater;

            private static bool PostsOn => NetWorld.On || !LR2RunFlags.HasFlag("-lr2NoPosts");

            /// <summary>One point of walkable ground for every 2.2 m square and floor.</summary>
            private void FindGround()
            {
                var mesh = NavMesh.CalculateTriangulation();
                var seen = new HashSet<Vector3Int>();
                for (int i = 0; i + 2 < mesh.indices.Length; i += 3)
                {
                    Vector3 a = mesh.vertices[mesh.indices[i]], b = mesh.vertices[mesh.indices[i + 1]], c = mesh.vertices[mesh.indices[i + 2]];
                    int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max((b - a).magnitude, (c - a).magnitude) / 2f), 1, 24);
                    for (int u = 0; u < n; u++)
                        for (int v = 0; u + v < n; v++)
                        {
                            Vector3 p = a + (b - a) * ((u + 0.33f) / n) + (c - a) * ((v + 0.33f) / n);
                            if (seen.Add(new Vector3Int(Mathf.RoundToInt(p.x / 2.2f), Mathf.RoundToInt(p.y / 2.5f), Mathf.RoundToInt(p.z / 2.2f)))) _ground.Add(p);
                        }
                }
            }

            private static bool Flat(Vector3 q, Vector3 n)
            {
                return Physics.Raycast(q + n * 0.25f, -n, out var h, 0.4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                    && Mathf.Abs(h.distance - 0.25f) < 0.07f && h.rigidbody == null;
            }

            /// <summary>Looks from the ground for walls that can carry a lamp and for ceilings; a few milliseconds a frame.</summary>
            private bool ScanGround(System.Diagnostics.Stopwatch clock)
            {
                clock.Restart();
                for (; _scanned < _ground.Count && clock.Elapsed.TotalMilliseconds < 6.0; _scanned++)
                {
                    Vector3 p = _ground[_scanned];
                    if (Physics.Raycast(p + Vector3.up * 0.3f, Vector3.up, out var roof, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                        && roof.distance > 2.1f && roof.normal.y < -0.9f && roof.rigidbody == null)
                        _roofs.Add(new Spotted { at = roof.point, normal = Vector3.down, floor = p, order = Order(roof.point) });
                    for (int k = 0; k < 8; k++)
                    {
                        Vector3 dir = Way(k * 45f + 11f);
                        if (!Physics.Raycast(p + Vector3.up * 2.45f, dir, out var hit, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                        if (Mathf.Abs(hit.normal.y) > 0.15f || hit.distance < 0.3f || hit.rigidbody != null) continue;
                        Vector3 n = new Vector3(hit.normal.x, 0f, hit.normal.z).normalized, side = Vector3.Cross(Vector3.up, n);
                        Vector3 at = hit.point;
                        if (!Flat(at + side * 0.4f, n) || !Flat(at - side * 0.4f, n) || !Flat(at + Vector3.up * 0.2f, n) || !Flat(at - Vector3.up * 0.5f, n)) continue;
                        _walls.Add(new Spotted { at = at, normal = n, floor = p, order = Order(at) });
                    }
                }
                return _scanned >= _ground.Count;
            }

            /// <summary>An order of its own for every place, the same on every computer; whole numbers only, no strings at load.</summary>
            private static uint Order(Vector3 p)
            {
                uint h = (uint)(Mathf.RoundToInt(p.x * 3f) * 374761393 + Mathf.RoundToInt(p.y * 3f) * 668265263 + Mathf.RoundToInt(p.z * 3f) * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return h ^ (h >> 16);
            }

            private bool Lit(Vector3 at, Vector3 normal, float apart)
            {
                for (int i = 0; i < _posts.Count; i++)
                {
                    var o = _posts[i];
                    float d = (o.at - at).sqrMagnitude;
                    if (d < 3.2f || d < apart * apart && Vector3.Dot(o.normal, normal) > -0.3f) return true;
                }
                var map = LR2Lamp.Lamps;
                for (int i = 0; i < map.Count; i++) if (map[i] != null && (map[i].Place - at).sqrMagnitude < 9f) return true;
                return false;
            }

            private static readonly Color White = new Color(0.93f, 0.96f, 0.86f);
            private int _wallPosts;

            private void BuildWallPosts()
            {
                _walls.Sort((a, b) => a.order.CompareTo(b.order));
                int walls = 0;
                // first well apart, then closer where there is still room: a corner far from all gets its own
                for (int pass = 0; pass < 2; pass++)
                    for (int i = 0; i < _walls.Count && walls < MaxWall; i++)
                    {
                        var s = _walls[i];
                        if (Lit(s.at, s.normal, pass == 0 ? 7f : 4.8f)) continue;
                        float pick = (s.order % 1000) / 1000f;
                        var post = new Post { at = s.at, normal = s.normal, side = Vector3.Cross(Vector3.up, s.normal), floor = s.floor, seed = (int)(s.order % 4096) };
                        if (pick < 0.30f) { post.colour = Tungsten; post.candela = 38000f; }
                        else if (pick < 0.52f) { post.colour = Sodium; post.candela = 44000f; }
                        else if (pick < 0.78f) { post.colour = White; post.kind = 1; post.candela = 28000f; post.fault = post.seed % 3 == 0; }
                        else if (pick < 0.88f) { post.colour = Red; post.candela = 22000f; }
                        else { post.colour = White; post.candela = 32000f; post.fault = post.seed % 4 == 0; }
                        Mount(post);
                        walls++;
                    }
                _wallPosts = walls;
            }

            private void BuildCeilingPosts()
            {
                _roofs.Sort((a, b) => a.order.CompareTo(b.order));
                int ceilings = 0;
                for (int i = 0; i < _roofs.Count && ceilings < MaxCeiling; i++)
                {
                    var s = _roofs[i];
                    bool near = false;
                    for (int k = 0; k < _posts.Count && !near; k++) near = _posts[k].kind == 2 && (_posts[k].at - s.at).sqrMagnitude < 26f;
                    var map = LR2Lamp.Lamps;
                    for (int k = 0; k < map.Count && !near; k++) near = map[k] != null && (map[k].Place - s.at).sqrMagnitude < 12f;
                    if (near) continue;
                    bool warm = s.order % 3 != 0;
                    Mount(new Post { at = s.at, normal = Vector3.down, side = Way(s.order % 2 * 90f), floor = s.floor, seed = (int)(s.order % 4096), kind = 2,
                        colour = warm ? Tungsten : White, candela = 15000f, fault = s.order % 4 == 0 });
                    ceilings++;
                }
                Debug.Log($"[LR2] War posts ({_map}): {_wallPosts} on walls, {ceilings} under ceilings, from {_ground.Count} places");
                _walls.Clear(); _roofs.Clear();
            }

            private void Mount(Post p)
            {
                _posts.Add(p);
                _things.Add(p);
                Vector3 n = p.normal;
                p.first = _metal.Verts;
                p.lead = p.far = p.at;
                if (p.kind == 0)
                {
                    var q = Quaternion.LookRotation(n, Vector3.up);
                    _metal.Box(Black, p.at + n * 0.02f, new Vector3(0.24f, 0.32f, 0.04f), q);
                    _metal.Box(Rust, p.at + n * 0.055f + Vector3.up * 0.17f, new Vector3(0.28f, 0.03f, 0.10f), q);
                    _metal.Bar(Steel, 0.007f, p.at + n * 0.095f + Vector3.up * 0.15f, p.at + n * 0.095f - Vector3.up * 0.14f);
                    if (!Wired) _metal.Bar(Black, 0.008f, p.at + Vector3.up * 0.18f + n * 0.01f, p.at + Vector3.up * 0.65f + n * 0.01f);       // its cable
                }
                else
                {
                    var q = Quaternion.LookRotation(n, p.kind == 2 ? p.side : Vector3.up);
                    Vector3 along = p.kind == 2 ? Vector3.Cross(n, p.side) : p.side;
                    if (p.kind == 2) q = Quaternion.LookRotation(along, Vector3.up);
                    if (p.kind == 2) _metal.Box(Black, p.at + n * 0.025f, new Vector3(0.16f, 0.05f, 1.05f), q);
                    else _metal.Box(Black, p.at + n * 0.02f, new Vector3(1.05f, 0.14f, 0.04f), q);
                }
                p.wired = _metal.Verts;
                if (p.kind != 2 && Wired) Wire(p);
                p.end = _metal.Verts;
                // only what is found on the wall now is watched for: a cable drawn past the wall's collider stays as it is
                p.held = OnWall(p.at, n);
                if (!OnWall(p.lead, n)) p.lead = p.at;
                if (!OnWall(p.far, n)) p.far = p.at;
                // standing water on the floor before it, for it to mirror in
                Vector3 to = p.kind == 2 ? Vector3.zero : n * (1.1f + (p.seed % 7) * 0.2f) + p.side * ((p.seed % 5) * 0.3f - 0.6f);
                if (p.kind != 2 && Floor(p.at + to, p.at.y, out Vector3 wet) && wet.y < p.floor.y + 0.25f) Puddle(wet, 1.4f + (p.seed % 4) * 0.35f, p.seed % 180);
            }

            private static bool? s_wired;      // asked once: seating a lamp must make no garbage
            private static bool Wired => s_wired ??= !LR2RunFlags.HasFlag("-lr2NoPlain");

            /// <summary>A lamp is fed by something: a conduit up the wall in clips to a box, then off along the wall a way.</summary>
            private void Wire(Post p)
            {
                Vector3 n = p.normal, from = p.at + Vector3.up * (p.kind == 0 ? 0.18f : 0.07f);
                float up = 0f;
                for (float h = 0.25f; h <= 1.85f && Flat(p.at + Vector3.up * (h + 0.15f), n); h += 0.2f) up = h + 0.1f;
                if (up < 0.3f) return;
                Vector3 top = p.at + Vector3.up * up + n * 0.016f;
                var q = Quaternion.LookRotation(n, Vector3.up);
                _metal.Bar(Black, 0.011f, from + n * 0.016f, top);
                for (float h = 0.42f; h < up - 0.1f; h += 0.45f) _metal.Box(Rust, p.at + Vector3.up * h + n * 0.012f, new Vector3(0.06f, 0.025f, 0.026f), q);
                _metal.Box(Black, top + n * 0.012f, new Vector3(0.13f, 0.15f, 0.055f), q);
                float way = p.seed % 2 == 0 ? 1f : -1f, run = 0f;
                for (float h = 0.4f; h <= 1.7f && Flat(p.at + Vector3.up * up + p.side * (way * h), n); h += 0.4f) run = h;
                p.lead = p.at + Vector3.up * up;
                p.far = p.lead + p.side * (way * run);
                if (run > 0f) _metal.Bar(Black, 0.009f, top, top + p.side * (way * run * 0.5f) - Vector3.up * 0.035f, top + p.side * (way * run));
            }

            private void Puddle(Vector3 at, float size, float yaw)
            {
                var lib = LR2FxLibrary.Instance;
                if (lib == null || lib.lightningScorch == null || !LR2LightLook.MapPuddles) return;
                if (_wetWater == null)
                {
                    _wetShape = LR2MapPuddles.Blob(128);
                    _wetWater = new Material(lib.lightningScorch) { name = "LR2 war water (runtime)", hideFlags = HideFlags.DontSave };
                    _wetWater.SetTexture("_BaseColorMap", _wetShape);
                    _wetWater.SetColor("_BaseColor", new Color(0.03f, 0.028f, 0.025f, 0.62f));
                    _wetWater.SetFloat("_Smoothness", 0.97f);
                    _wetWater.SetFloat("_Metallic", 0f);
                    _owned.Add(_wetShape); _owned.Add(_wetWater);
                }
                // made asleep: a projector woken without its sheet warns, once for each puddle
                var go = new GameObject("War puddle");
                go.SetActive(false);
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(at, Quaternion.Euler(90f, yaw, 0f));
                var d = go.AddComponent<DecalProjector>();
                d.material = _wetWater;
                d.size = new Vector3(size, size * 0.8f, 0.25f);
                d.pivot = Vector3.zero;
                d.drawDistance = 40f;
                go.SetActive(true);
                _puddles.Add(d);
            }

            private readonly List<DecalProjector> _puddles = new List<DecalProjector>(128);
            private float _puddleShown = -1f;

            /// <summary>Burning bits a few centimetres high where no lamp is near: warm pools on open ground.</summary>
            private void Embers()
            {
                int made = 0;
                var at = new List<Vector3>();
                // a walk through the places in a scattered order: the step is prime to the count
                for (int i = 0; i < _ground.Count && made < MaxEmbers; i++)
                {
                    Vector3 p = _ground[(int)((i * 7919L) % _ground.Count)];
                    if (NavMesh.FindClosestEdge(p, out var edge, NavMesh.AllAreas) && edge.distance < 5f) p = edge.position;
                    if (!Floor(p, p.y + 1f, out Vector3 f) || Mathf.Abs(f.y - p.y) > 0.4f) continue;
                    bool near = false;
                    for (int k = 0; k < _posts.Count && !near; k++) near = (_posts[k].at - f).sqrMagnitude < 50f;
                    for (int k = 0; k < at.Count && !near; k++) near = (at[k] - f).sqrMagnitude < 90f;
                    if (near) continue;
                    at.Add(f); made++;
                    var lamp = AddLamp(f + Vector3.up * 0.4f, Fire, 14000f, 8f);
                    lamp.volume = 0f;
                    for (int k = 0; k < 5; k++)
                    {
                        var turn = Quaternion.Euler(R(-20f, 20f), R(0f, 180f), R(-8f, 8f));
                        _metal.Box(Black, f + new Vector3(R(-0.35f, 0.35f), 0.025f, R(-0.35f, 0.35f)), new Vector3(R(0.05f, 0.1f), 0.04f, R(0.25f, 0.55f)), turn);
                    }
                    _things.Add(new Ember { at = f + Vector3.up * 0.03f, lamp = lamp, seed = _rng.Next(1000) });
                    Puddle(f + new Vector3(1.3f, 0f, 0.7f), 1.8f, made * 47f);
                }
                _ground.Clear();
            }

            private void BuildPostLights()
            {
                _postOrder = (a, b) => b.score.CompareTo(a.score);
                _postLights = new Light[PostLights];
                _postHeld = new Post[PostLights];
                for (int i = 0; i < PostLights; i++)
                {
                    var go = new GameObject("War post light " + i);
                    go.SetActive(false);
                    go.transform.SetParent(transform, false);
                    var l = go.AddComponent<Light>();
                    l.type = LightType.Spot;
                    l.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
                    l.intensity = 0f;
                    l.shadows = LightShadows.None;
                    var hd = go.AddComponent<HDAdditionalLightData>();
                    hd.fadeDistance = 70f;
                    hd.affectsVolumetric = false;
                    go.SetActive(true);
                    l.enabled = false;
                    _postLights[i] = l;
                    LR2DustLights.Also(l);
                }
            }

            private void ChoosePosts()
            {
                _postWanted.Clear();
                for (int i = 0; i < _posts.Count; i++)
                {
                    var p = _posts[i];
                    Vector3 to = p.at - _view;
                    float d = Mathf.Max(5f, to.magnitude);
                    float front = Vector3.Dot(to, _forward) > -5f ? 1f : 0.12f;
                    p.score = p.gone || d > 55f ? 0f : front / (d * d) * (p.slot >= 0 ? 1.3f : 1f);
                    _postWanted.Add(p);
                }
                _postWanted.Sort(_postOrder);
                for (int i = PostLights; i < _postWanted.Count; i++) _postWanted[i].score = 0f;
                for (int i = 0; i < _postWanted.Count && i < PostLights; i++)
                {
                    var p = _postWanted[i];
                    if (p.score <= 0f || p.slot >= 0) continue;
                    int free = -1;
                    for (int k = 0; k < PostLights && free < 0; k++) if (_postHeld[k] == null) free = k;
                    if (free < 0) return;
                    _postHeld[free] = p; p.slot = free;
                    var l = _postLights[free];
                    Vector3 way = p.kind == 2 ? Vector3.down : (p.normal * 0.3f + Vector3.down).normalized;
                    l.transform.SetPositionAndRotation(p.at + p.normal * (p.kind == 2 ? 0.1f : Wired ? 1.05f : 0.55f), Quaternion.LookRotation(way, p.side));
                    l.color = p.colour;
                    l.range = p.kind == 2 ? 7f : 10f;
                    l.spotAngle = p.kind == 2 ? 155f : 150f;
                    l.innerSpotAngle = Wired ? 10f : 40f;
                    l.shapeRadius = 0.12f;
                }
            }

            private static bool OnWall(Vector3 at, Vector3 normal) =>
                Physics.CheckSphere(at - normal * 0.04f, 0.1f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);

            private Mesh _fixtures;
            private Vector3[] _fixtureWhole, _fixtureNow;

            /// <summary>What has lost its wall is drawn into one point; a wall that comes back (a replay) brings it back.</summary>
            private void Strip(Post p)
            {
                if (_fixtures == null) return;
                p.drawnGone = p.held && p.gone; p.drawnBare = p.bare;
                if (_log) Debug.Log($"[LR2] War post at {p.at}: lamp {(p.drawnGone ? "gone" : "there")}, cable {(p.bare ? "gone" : "there")}");
                for (int i = p.first; i < p.end; i++)
                    _fixtureNow[i] = (i < p.wired ? p.drawnGone : p.bare) ? _fixtureWhole[p.first] : _fixtureWhole[i];
                _fixtures.SetVertices(_fixtureNow);
            }

            /// <summary>Every frame: the lights of the posts, the puddles' wetness and, one post a frame, is its wall still there.</summary>
            private void DrivePosts(float t, float dt)
            {
                if (_postLights == null || _posts.Count == 0) return;
                if (t >= _nextPostChoice || t < _nextPostChoice - 1f) { _nextPostChoice = t + 0.25f; ChoosePosts(); }
                _postCheck = (_postCheck + 1) % _posts.Count;
                var c = _posts[_postCheck];
                c.gone = c.held && !OnWall(c.at, c.normal);      // one never found on a wall keeps its light
                bool lost = c.gone;
                c.bare = lost || c.held && c.end > c.wired && (!OnWall(c.lead, c.normal) || !OnWall(c.far, c.normal));
                if (lost != c.drawnGone || c.bare != c.drawnBare) Strip(c);
                for (int i = 0; i < PostLights; i++)
                {
                    var p = _postHeld[i];
                    var l = _postLights[i];
                    if (p == null) { if (l.enabled) l.enabled = false; continue; }
                    p.share = Mathf.MoveTowards(p.share, p.score > 0f ? 1f : 0f, dt * 3f);
                    if (p.share <= 0f && p.score <= 0f) { _postHeld[i] = null; p.slot = -1; l.enabled = false; continue; }
                    float power = p.candela * p.level * p.share * Mathf.Clamp01((_night - 0.1f) * 1.5f);
                    l.enabled = power > 5f;
                    l.intensity = power;
                }
                var weather = WeatherSystem.Instance;
                float shown = Mathf.Lerp(0.15f, 1f, Mathf.Clamp01(((weather != null ? weather.Wetness : 0f) - 0.2f) / 0.5f));
                if (Mathf.Abs(shown - _puddleShown) > 0.02f)
                {
                    _puddleShown = shown;
                    for (int i = 0; i < _puddles.Count; i++) _puddles[i].fadeFactor = shown;
                }
            }

            public void PostGlow(Post p)
            {
                float level = p.level;
                if (level <= 0.01f) return;
                Vector3 eye = _view - p.at;
                float d = eye.magnitude;
                if (d > 90f) return;
                eye /= Mathf.Max(0.01f, d);
                float face = Mathf.Clamp01(Vector3.Dot(p.normal, eye));
                if (Vector3.Dot(p.normal, eye) < -0.05f) return;      // behind its wall
                Color c = p.colour;
                if (p.kind == 0)
                {
                    Spot(p.at + p.normal * 0.095f, 0.075f, c * (level * _hot * (10f + 16f * face)), Core);
                    Spot(p.at + p.normal * 0.14f, 0.55f, c * (level * _night * (0.5f + 0.5f * face)), Glow);
                }
                else
                {
                    Vector3 along = p.kind == 2 ? Vector3.Cross(p.normal, p.side) : p.side;
                    Vector3 mid = p.at + p.normal * 0.062f;
                    Streak(mid - along * 0.5f, mid + along * 0.5f, 0.032f, 0.032f, c * (level * _hot * 14f), Core);
                    Streak(mid - along * 0.62f, mid + along * 0.62f, 0.2f, 0.2f, c * (level * _night * 0.8f), Glow);
                    Spot(mid + p.normal * 0.06f, 0.7f, c * (level * _night * 0.28f), Glow);
                }
                // the stain of light on the wall round it: all there is of a far one
                if (p.kind != 2)
                {
                    float far = 1f - 0.75f * p.share;
                    Flat(p.at + p.normal * 0.03f - Vector3.up * 0.55f, p.side * 1.1f, Vector3.up * 1.25f, c * (level * _night * 0.16f * far), Glow);
                }
            }
        }

        private sealed class Ember : Thing
        {
            public Vector3 at;
            public Lamp lamp;
            public int seed;

            public override void Draw(Runner r, float t, float dt)
            {
                float k = 0.75f + 0.5f * Noise(t * 2.3f, seed);
                lamp.level = k;
                var deep = new Color(1f, 0.24f, 0.03f);
                r.Ground(at, new Vector3(0.42f, 0f, 0.1f), new Vector3(-0.08f, 0f, 0.34f), deep * (3f * k), Crack);
                for (int i = 0; i < 5; i++)
                {
                    float x = (Hash(seed, i) - 0.5f) * 0.6f, z = (Hash(seed, i + 9) - 0.5f) * 0.6f, lick = Noise(t * 7f, seed + i * 3);
                    Vector3 p = at + new Vector3(x, 0.02f, z);
                    r.Line(p, p + new Vector3(0.02f, 0.05f + 0.1f * lick, 0f), 0.028f, new Color(1f, 0.45f, 0.08f) * (16f * lick * k), Core);
                }
                r.Haze(at + Vector3.up * 0.15f, 0.55f, deep * (0.9f * k));
            }
        }
    }
}
