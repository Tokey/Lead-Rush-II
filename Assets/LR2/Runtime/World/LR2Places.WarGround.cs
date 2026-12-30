using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>
        /// Weeks of war on the floors (B420): large patches of dust, brick, soot and rust, craters, blast stars, mud, oil,
        /// tyre tracks, ash, dried blood, puddles, and the small stuff that lies about: spent cases where someone fired from,
        /// bricks, glass, paper, planks, sheet metal, cable, weeds. Marks are thin decal meshes laid on the floor as it is, a
        /// few per map square, the pieces are a few centimetres high: nothing to hide behind, no collider.
        /// <c>-lr2NoWarGround</c> turns it off, <c>-lr2NoWar</c> both floors and walls.
        /// </summary>
        private static void BuildWarGround(Scene_ map)
        {
            if (!Part("-lr2NoWar")) return;
            var war = WarFor(map);
            if (war == null) return;
            var rnd = new System.Random(WallBreach.StableHash(map.name + " war ground"));
            var ground = new WarFloor(map, war, rnd);
            map.later.Add(ground.Survey);
        }

        // ------------------------------------------------------------------ what both floors and walls use

        /// <summary>How much of each thing a map has: its own character.</summary>
        private struct WarMix
        {
            public float craters, stars, mud, oil, tyres, ash, water, glass, paper, salt, sand, rust, black, dust, brick, lime, weeds, green, blue, damp;
        }

        private static WarMix MixFor(string map)
        {
            switch (map)
            {
                // harbour under siege: salt crust, rust, sea damp
                case "LR2_Saltworks": return new WarMix { craters = 0.6f, stars = 0.7f, mud = 1f, oil = 0.8f, tyres = 0.6f, ash = 0.4f, water = 1.6f, glass = 0.5f, paper = 0.4f, salt = 2f, sand = 0.4f, rust = 2f, black = 0.5f, dust = 0.6f, brick = 0.6f, lime = 0.8f, weeds = 1f, green = 0.8f, blue = 1.6f, damp = 2f };
                // burnt ironworks: soot, slag, oil
                case "LR2_Foundry": return new WarMix { craters = 0.8f, stars = 1.2f, mud = 0.6f, oil = 2f, tyres = 0.7f, ash = 2f, water = 0.9f, glass = 0.7f, paper = 0.3f, salt = 0f, sand = 0.2f, rust = 1.4f, black = 2f, dust = 0.5f, brick = 1f, lime = 0.3f, weeds = 0.3f, green = 1.4f, blue = 0.4f, damp = 0.7f };
                // bombed city quarter: concrete dust, glass, paper, household things
                case "LR2_Deadsector": return new WarMix { craters = 1f, stars = 1f, mud = 0.6f, oil = 0.5f, tyres = 0.5f, ash = 1f, water = 1f, glass = 2.2f, paper = 2.2f, salt = 0f, sand = 0.2f, rust = 0.5f, black = 1f, dust = 2f, brick = 1.6f, lime = 1.4f, weeds = 0.6f, green = 0.8f, blue = 0.9f, damp = 0.8f };
                // shot-up desert proving ground: craters, targets, wreck pieces, tyre marks
                default: return new WarMix { craters = 2.2f, stars = 1.4f, mud = 0.8f, oil = 0.7f, tyres = 2.2f, ash = 1f, water = 0.6f, glass = 0.4f, paper = 0.3f, salt = 0f, sand = 2.4f, rust = 1.2f, black = 0.8f, dust = 1f, brick = 0.5f, lime = 0.5f, weeds = 1.2f, green = 1.2f, blue = 0.5f, damp = 0.3f };
            }
        }

        /// <summary>The materials of the war marks and pieces of one map, and what keeps them in step with the rain.</summary>
        private sealed class WarSheet
        {
            public Material Patch, Mark, Wet, Water, Scrap, Shiny;
            public Material Plain;          // the marks of the plain things (LR2Places.Plain)
            public WarMix mix;

            public void Pictures(Scene_ map)
            {
                foreach (var m in new[] { Patch, Mark, Wet, Water })
                {
                    m.SetTexture("_BaseColorMap", WarArt.Colour);
                    m.SetTexture("_NormalMap", WarArt.Normal);
                }
            }
        }

        private static WarSheet s_war;
        private static Transform s_warHome;
        private static Texture2D s_warPalette;

        private static WarSheet WarFor(Scene_ map)
        {
            if (s_war != null && s_warHome == map.home) return s_war;
            var lib = LR2.FX.LR2FxLibrary.Instance;
            var lit = Shader.Find("HDRP/Lit");
            if (lib == null || lib.blastCrater == null || lit == null) return null;
            WarArt.Begin();
            var war = new WarSheet { mix = MixFor(map.name) };
            Material Decal(string name, float strength, float smooth, int order)
            {
                var m = new Material(lib.blastCrater) { name = "LR2 war " + name, hideFlags = HideFlags.DontSave, enableInstancing = true };
                m.SetColor("_BaseColor", new Color(1f, 1f, 1f, strength));
                m.SetFloat("_Smoothness", smooth);
                if (m.HasProperty("_DrawOrder")) m.SetInt("_DrawOrder", order);
                // as a mesh it is pulled a little to the eye, or bulges of the ground cut it off with a ruled edge. No more than this: a
                // decal pulled further paints over the pieces that lie in it and takes their shape away
                if (m.HasProperty("_DecalMeshBiasType")) m.SetFloat("_DecalMeshBiasType", 1f);
                if (m.HasProperty("_DecalMeshViewBias")) m.SetFloat("_DecalMeshViewBias", 0.014f);
                m.renderQueue = 2000 + order;
                map.owned.Add(m);
                return m;
            }
            war.Patch = Decal("patches", 0.95f, 0.1f, -3);
            war.Mark = Decal("marks", 1f, 0.12f, -2);
            war.Wet = Decal("wet", 1f, 0.82f, -1);
            war.Water = Decal("water", 1f, 0.97f, -1);

            if (s_warPalette == null) s_warPalette = Palette();
            map.owned.Add(s_warPalette);
            Material Lit(string name, float smooth, float metal)
            {
                var m = new Material(lit) { name = "LR2 war " + name, hideFlags = HideFlags.DontSave, enableInstancing = true };
                m.SetTexture("_BaseColorMap", s_warPalette);
                m.SetColor("_BaseColor", Color.white);
                m.SetFloat("_Smoothness", smooth);
                m.SetFloat("_Metallic", metal);
                map.owned.Add(m);
                return m;
            }
            war.Scrap = Lit("scraps", 0.16f, 0f);
            war.Shiny = Lit("bright scraps", 0.62f, 0.7f);
            var wet = new GameObject("LR2 war wet").AddComponent<WarWet>();
            wet.transform.SetParent(map.home, false);
            wet.war = war;
            s_war = war;
            s_warHome = map.home;
            return war;
        }

        /// <summary>In the rain the dry dust shines like the floor under it, and the puddles fill.</summary>
        private sealed class WarWet : MonoBehaviour
        {
            internal WarSheet war;
            private float _next, _was = -1f;
            private Material _plain;

            private void Update()
            {
                if (Time.time < _next) return;
                _next = Time.time + 0.5f;
                float wet = WeatherSystem.Instance != null ? Mathf.Clamp01(WeatherSystem.Instance.Wetness) : 0f;
                // the city has rooms and a station: there the marks would mirror a sky that is not there and go pale
                float shine = WarArt.City ? 0.25f : 1f;
                if (Mathf.Abs(wet - _was) < 0.02f && war.Plain == _plain) return;
                _was = wet;
                _plain = war.Plain;
                if (_plain != null)
                {
                    // matt when dry; wet, they darken and shine with what they lie on
                    float tone = Mathf.Lerp(1f, 0.7f, wet);
                    _plain.SetColor("_BaseColor", new Color(tone, tone, tone, 1f));
                    _plain.SetFloat("_Smoothness", Mathf.Lerp(0.11f, 0.6f, wet * shine));
                }
                war.Patch.SetFloat("_Smoothness", Mathf.Lerp(0.1f, 0.6f, wet * shine));
                var dark = Color.Lerp(Color.white, new Color(0.55f, 0.55f, 0.57f), wet);
                war.Patch.SetColor("_BaseColor", new Color(dark.r, dark.g, dark.b, 0.95f));
                war.Mark.SetColor("_BaseColor", new Color(Mathf.Lerp(1f, 0.72f, wet), Mathf.Lerp(1f, 0.72f, wet), Mathf.Lerp(1f, 0.73f, wet), 1f));
                war.Mark.SetFloat("_Smoothness", Mathf.Lerp(0.12f, 0.7f, wet * shine));
                war.Wet.SetFloat("_Smoothness", Mathf.Lerp(0.72f, 0.93f, wet));
                war.Water.SetColor("_BaseColor", new Color(1f, 1f, 1f, Mathf.Clamp01((wet - 0.15f) / 0.55f)));
            }
        }

        /// <summary>For the check (-lr2WarPerf): the war marks and pieces on and off in turns, both mean frame times in the log.</summary>
        private sealed class WarMarkCost : MonoBehaviour
        {
            internal string map;

            private System.Collections.IEnumerator Start()
            {
                yield return new WaitForSeconds(3f);
                var floor = new List<GameObject>();
                var walls = new List<GameObject>();
                foreach (Transform t in transform)
                {
                    if (t.name.StartsWith("war ", System.StringComparison.Ordinal)) floor.Add(t.gameObject);
                    else if (t.name == "LR2 war walls") walls.Add(t.gameObject);
                }
                var clock = new System.Diagnostics.Stopwatch();
                string[] states = { "none", "all", "floor", "walls" };
                var times = new List<float>[states.Length];
                for (int i = 0; i < times.Length; i++) times[i] = new List<float>(8192);
                var order = new System.Random(3);
                for (int turn = 1; ; turn++)
                {
                    int on = order.Next(states.Length);
                    foreach (var g in floor) g.SetActive(on == 1 || on == 2);
                    foreach (var g in walls) g.SetActive(on == 1 || on == 3);
                    for (int i = 0; i < 30; i++)
                    {
                        clock.Restart();
                        yield return null;
                        if (i >= 14) times[on].Add((float)clock.Elapsed.TotalMilliseconds);
                    }
                    if (turn % 30 != 0) continue;
                    var text = new System.Text.StringBuilder($"[LR2] War cost ({map}), ms per frame (median, lower quarter):");
                    for (int k = 0; k < states.Length; k++)
                    {
                        var sorted = times[k].ToArray();
                        System.Array.Sort(sorted);
                        if (sorted.Length > 0) text.Append($" {states[k]} {sorted[sorted.Length / 2]:F2}/{sorted[sorted.Length / 4]:F2} ({sorted.Length})");
                    }
                    Debug.Log(text.ToString());
                }
            }
        }

        // colours of the pieces: one column each on a small sheet
        private const int PCon = 0, PConDark = 1, PBrick = 2, PBrickDark = 3, PSoot = 4, PGreen = 5, PBlue = 6, PRust = 7, PWhite = 8, PWood = 9,
            PBrass = 10, PGun = 11, PGlass = 12, PSand = 13, PLeaf = 14, PRed = 15;

        private static Texture2D Palette()
        {
            Color32[] col =
            {
                new Color32(134, 130, 122, 255), new Color32(78, 75, 70, 255), new Color32(86, 56, 46, 255), new Color32(64, 46, 40, 255),
                new Color32(26, 23, 21, 255), new Color32(72, 86, 68, 255), new Color32(60, 76, 94, 255), new Color32(96, 60, 40, 255),
                new Color32(166, 158, 138, 255), new Color32(88, 70, 50, 255), new Color32(184, 140, 58, 255), new Color32(70, 68, 66, 255),
                new Color32(92, 116, 108, 255), new Color32(168, 138, 96, 255), new Color32(102, 106, 50, 255), new Color32(92, 60, 50, 255),
            };
            var t = new Texture2D(256, 64, TextureFormat.RGBA32, true, false) { name = "LR2 war palette", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[256 * 64];
            var rnd = new System.Random(5);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 256; x++)
                {
                    var c = col[x / 16];
                    float k = 0.8f + (float)rnd.NextDouble() * 0.4f;
                    px[y * 256 + x] = new Color32((byte)Mathf.Min(255f, c.r * k), (byte)Mathf.Min(255f, c.g * k), (byte)Mathf.Min(255f, c.b * k), 255);
                }
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        /// <summary>A mesh being gathered: any number of flat triangles with their own picture coordinates.</summary>
        private sealed class Soup
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int k = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                n.Add(na); n.Add(na); n.Add(na); n.Add(na);
                uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
                t.Add(k); t.Add(k + 1); t.Add(k + 2); t.Add(k); t.Add(k + 2); t.Add(k + 3);
            }

            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
            {
                var face = Vector3.Cross(b - a, c - a).normalized;
                int k = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                n.Add(face); n.Add(face); n.Add(face);
                uv.Add(ua); uv.Add(ub); uv.Add(uc);
                t.Add(k); t.Add(k + 1); t.Add(k + 2);
            }

            public Mesh Make(string name)
            {
                var m = new Mesh { name = name, hideFlags = HideFlags.DontSave, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(v);
                m.SetNormals(n);
                m.SetUVs(0, uv);
                m.SetTriangles(t, 0);
                m.RecalculateTangents();
                m.RecalculateBounds();
                Upload(m);
                return m;
            }
        }

        /// <summary>A brick as bricks lie about: its corners worn, one or both ends snapped off ragged.</summary>
        private static void BrickShape(System.Random rnd, Vector3 c, Vector3 size, Quaternion q, System.Action<Vector3, Vector3, Vector3> tri)
        {
            float J() => (float)rnd.NextDouble() * 2f - 1f;
            var p = new Vector3[8];
            var h = size * 0.5f;
            bool broken0 = rnd.Next(2) == 0, broken1 = rnd.Next(3) == 0;
            for (int i = 0; i < 8; i++)
            {
                int end = i >> 2, a = i & 3;      // 0 low near, 1 high near, 2 high far, 3 low far
                var l = new Vector3(end == 0 ? -h.x : h.x, a == 1 || a == 2 ? h.y : -h.y, a >= 2 ? h.z : -h.z);
                bool broken = end == 0 ? broken0 : broken1;
                l += new Vector3(J() * (broken ? 0.3f : 0.04f) * h.x, J() * 0.12f * h.y, J() * 0.1f * h.z);
                p[i] = c + q * l;
            }
            void Quad(int a, int b, int d, int e) { tri(p[a], p[b], p[d]); tri(p[a], p[d], p[e]); }
            Quad(1, 2, 6, 5);      // top; nothing is under it
            Quad(0, 1, 5, 4);
            Quad(3, 7, 6, 2);
            var m0 = c + q * new Vector3(-h.x * (1f + (broken0 ? J() * 0.3f : 0f)), J() * h.y * 0.4f, J() * h.z * 0.4f);
            var m1 = c + q * new Vector3(h.x * (1f + (broken1 ? J() * 0.3f : 0f)), J() * h.y * 0.4f, J() * h.z * 0.4f);
            for (int a = 0; a < 4; a++)
            {
                tri(p[(a + 1) & 3], p[a], m0);
                tri(p[4 + a], p[4 + ((a + 1) & 3)], m1);
            }
        }

        // ------------------------------------------------------------------ the floor

        private sealed class WarFloor
        {
            private const float MarkCell = 64f, BitCell = 40f;
            private readonly Scene_ _map;
            private readonly WarSheet _war;
            private readonly System.Random _rnd;
            private readonly List<Vector3> _spots = new List<Vector3>(4096);
            private List<WarFace> _faces;
            private readonly Dictionary<(Material, int, int), Soup> _marks = new Dictionary<(Material, int, int), Soup>();
            private readonly Dictionary<(int, int), Soup[]> _bits = new Dictionary<(int, int), Soup[]>();
            private readonly Queue<System.Action> _jobs = new Queue<System.Action>();
            private readonly Vector3[] _grid = new Vector3[17 * 17];
            private readonly bool[] _ok = new bool[17 * 17];
            private int _laid, _pieces, _drawn, _tris, _markTris;
            private float _lift;

            public WarFloor(Scene_ map, WarSheet war, System.Random rnd)
            {
                _map = map;
                _war = war;
                _rnd = rnd;
            }

            private float R(float a, float b) => a + (b - a) * (float)_rnd.NextDouble();
            private int I(int n) => _rnd.Next(n);
            private List<Vector3> _from;     // while set, spots are taken from these
            private Vector3 Spot() { var l = _from ?? _spots; return l[I(l.Count)] + new Vector3(R(-0.6f, 0.6f), 0f, R(-0.6f, 0.6f)); }

            private static bool Floor(Vector3 at, float up, out RaycastHit hit) =>
                Physics.Raycast(at + Vector3.up * up, Vector3.down, out hit, up + 0.9f, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.8f
                && (s_shun == null || !s_shun(hit.point));

            /// <summary>Where there is floor: a grid over the ground the walls stand on.</summary>
            public void Survey()
            {
                _faces = WarFaces(_map);
                if (_faces.Count == 0) return;
                var box = new Bounds(_faces[0].mid, Vector3.zero);
                foreach (var f in _faces) box.Encapsulate(f.mid);
                box.Expand(8f);
                for (float x = box.min.x; x < box.max.x; x += 1.5f)
                    for (float z = box.min.z; z < box.max.z; z += 1.5f)
                        if (Floor(new Vector3(x, 0.6f, z), 1.2f, out var hit) && hit.point.y < 1.4f) _spots.Add(hit.point);
                if (_spots.Count < 50) return;
                Plan();
                _map.later.Add(Work);
            }

            /// <summary>A few milliseconds of the list each frame.</summary>
            private void Work()
            {
                var t = System.Diagnostics.Stopwatch.StartNew();
                while (_jobs.Count > 0 && t.Elapsed.TotalMilliseconds < 7.0) _jobs.Dequeue()();
                if (_jobs.Count > 0) { _map.later.Add(Work); return; }
                _map.later.Add(Show);
            }

            private void Show()
            {
                if (!WarArt.Ready()) { _map.later.Add(Show); return; }
                _war.Pictures(_map);
                foreach (var each in _marks)
                {
                    _markTris += each.Value.t.Count / 3;
                    var pair = each;
                    _map.later.Add(() =>
                    {
                        var mesh = pair.Value.Make("LR2 war floor marks");
                        _map.owned.Add(mesh);
                        Draw(_map.home, "war marks", mesh, new[] { pair.Key.Item1 }, false).GetComponent<MeshRenderer>().receiveShadows = false;
                        _drawn++;
                    });
                }
                foreach (var each in _bits)
                {
                    var two = each.Value;
                    _tris += (two[0].t.Count + two[1].t.Count) / 3;
                    _map.later.Add(() =>
                    {
                        for (int s = 0; s < 2; s++)
                        {
                            if (two[s].v.Count == 0) continue;
                            var mesh = two[s].Make("LR2 war scraps");
                            _map.owned.Add(mesh);
                            var go = Draw(_map.home, "war scraps", mesh, new[] { s == 0 ? _war.Scrap : _war.Shiny }, false);
                            var lod = go.AddComponent<LODGroup>();
                            lod.SetLODs(new[] { new LOD(0.2f, new Renderer[] { go.GetComponent<MeshRenderer>() }) });
                            lod.RecalculateBounds();
                            _drawn++;
                        }
                    });
                }
                _map.later.Add(() =>
                {
                    if (LR2RunFlags.HasFlag("-lr2WarPerf")) _map.home.gameObject.AddComponent<WarMarkCost>().map = _map.name;
                    Debug.Log($"[LR2] War floor ({_map.name}): {_spots.Count} floor spots, {_laid} marks, {_pieces} pieces ({_tris} triangles, marks {_markTris}), {_drawn} meshes");
                });
            }

            // -------------------------------------------------------------- what goes where

            private void Plan()
            {
                var m = _war.mix;
                int area = _spots.Count;      // one spot is 2.25 square metres
                void Many(float per, System.Action what)
                {
                    int n = Mathf.RoundToInt(area / per);
                    for (int i = 0; i < n; i++) _jobs.Enqueue(what);
                }
                // large soft patches first: no floor is one tone
                var tones = new (int cell, float weight)[]
                {
                    // (brick dust lies only by broken brick, rust only under rusting steel: see Heap and Foot)
                    (WarArt.Dust, m.dust), (WarArt.Black, m.black), (WarArt.Lime, m.lime * 0.4f),
                    (WarArt.Salt, m.salt * 0.4f), (WarArt.Sand, m.sand),
                };
                float total = 0f;
                foreach (var t in tones) total += t.weight;
                Many(11f, () =>
                {
                    float pick = R(0f, total);
                    int cell = tones[0].cell;
                    foreach (var t in tones) { pick -= t.weight; if (pick <= 0f) { cell = t.cell; break; } }
                    float s = R(1f, 2.8f);
                    Lay(_war.Mark, Spot(), s, s * R(0.6f, 1.1f), R(0f, 360f), cell);
                });
                Many(90f / m.craters, Crater);
                Many(75f / (0.6f + m.dust * 0.4f + m.brick * 0.3f), Spalled);
                Many(70f / Mathf.Max(0.4f, m.mud + m.ash * 0.5f), Walked);
                Many(110f / m.stars, () => { float s = R(1f, 2.8f); Lay(_war.Mark, Spot(), s, s, R(0f, 360f), WarArt.Star + I(3)); });
                Many(45f / Mathf.Max(0.2f, m.mud), () => { float s = R(0.8f, 3f); Lay(_war.Wet, Spot(), s, s * R(0.6f, 1f), R(0f, 360f), WarArt.Mud + I(2)); });
                Many(100f / Mathf.Max(0.2f, m.oil), () => { float s = R(0.5f, 2f); Lay(_war.Wet, Spot(), s, s * R(0.6f, 1f), R(0f, 360f), WarArt.Oil + I(2)); });
                Many(90f / Mathf.Max(0.2f, m.ash), () => { float s = R(0.9f, 2.8f); var at = Spot(); Lay(_war.Mark, at, s, s * R(0.7f, 1f), R(0f, 360f), WarArt.Ash + I(2)); Litter(at, s * 0.45f, 14, new[] { PSoot, PSoot, PConDark }, 0.012f, 0.05f); });
                Many(55f, () => { float s = R(1f, 3f); Lay(_war.Mark, Spot(), s, s, R(0f, 360f), WarArt.Crack + I(2)); });
                Many(40f / m.water, () => { float s = R(0.9f, 3.4f); Lay(_war.Water, Spot(), s, s * R(0.5f, 0.9f), R(0f, 360f), WarArt.Water); });
                Many(70f / m.glass, () => { var at = Spot(); float s = R(0.5f, 1.6f); Lay(_war.Wet, at, s, s, R(0f, 360f), WarArt.Glass); Glass(at, s * 0.4f, 16 + I(30)); });
                Many(75f / m.paper, () => Papers(Spot(), R(0.4f, 1.3f), 2 + I(5)));
                Many(420f / Mathf.Max(0.3f, m.tyres), Tracks);
                Many(330f, Drag);
                Many(60f, Heap);
                Many(14f, Rubbish);
                // where someone fired from: by the ends of walls
                Many(55f, Firing);
                Lamps();
                if (_map.name == "LR2_TestRange" && Part("-lr2NoFloorTones")) Court();
                foreach (var face in _faces)
                {
                    var f = face;
                    if (!f.lintel) _jobs.Enqueue(() => Foot(f));
                }
            }

            /// <summary>The middle of the range was a bare court. What was fought there lies flat on it: ground burnt where things
            /// blew up, more craters, the tracks of vehicles, brass where people lay and fired, what was dropped. Nothing higher than a
            /// hand, so nothing looks like cover.</summary>
            private void Court()
            {
                var open = new List<Vector3>();
                foreach (var p in _spots)
                {
                    bool far = true;
                    foreach (var f in _faces)
                        if ((new Vector2(f.mid.x - p.x, f.mid.z - p.z)).sqrMagnitude < 20f) { far = false; break; }
                    if (far) open.Add(p);
                }
                if (open.Count < 40) return;
                void Many(int n, System.Action what)
                {
                    for (int i = 0; i < n; i++) _jobs.Enqueue(() => { _from = open; what(); _from = null; });
                }
                Many(9, () =>
                {
                    var at = Spot();
                    float s = R(2.6f, 5.5f);
                    Lay(_war.Mark, at, s, s * R(0.6f, 1f), R(0f, 360f), WarArt.Black);
                    Lay(_war.Mark, at, s * 0.6f, s * 0.6f, R(0f, 360f), WarArt.Star + I(3));
                    Lay(_war.Mark, at + Flat(s * 0.2f), s * 0.5f, s * 0.4f, R(0f, 360f), WarArt.Ash + I(2));
                    Litter(at, s * 0.45f, 40, new[] { PSoot, PSoot, PConDark, PRust, PGun }, 0.012f, 0.085f);
                    for (int k = I(3); k > 0; k--) Sheet(at + Flat(R(0f, s * 0.4f)), R(0.2f, 0.6f), PRust);
                });
                Many(6, () => Crater());
                Many(6, Tracks);
                Many(12, () =>
                {
                    var at = Spot();
                    Cases(at, R(0.4f, 0.9f), 60 + I(90), true);
                    if (I(3) == 0) Lay(_war.Mark, at, 1.1f, 2.6f, R(0f, 360f), WarArt.Boots);
                    if (I(2) == 0) Board(at + Flat(0.6f), PGreen, 0.3f, 0.17f, 0.06f, R(0f, 360f));
                    if (I(3) == 0) Papers(at + Flat(0.8f), 0.5f, 2 + I(3));
                });
                Many(26, Rubbish);
                Many(5, Drag);
                Many(10, () => { var at = Spot(); float s = R(0.9f, 2.6f); Lay(_war.Wet, at, s, s * R(0.5f, 0.9f), R(0f, 360f), WarArt.Oil + I(2)); });
                Many(14, () => { var at = Spot(); float s = R(2f, 4.5f); Lay(_war.Mark, at, s, s * R(0.3f, 0.55f), R(-15f, 15f), WarArt.Sand); });
            }

            /// <summary>Water standing near the lamps, so a storm has something to show them in.</summary>
            private void Lamps()
            {
                int n = 0;
                foreach (var root in _map.scene.GetRootGameObjects())
                    foreach (var lamp in root.GetComponentsInChildren<Light>(false))
                    {
                        if (n >= 40 || lamp.type == LightType.Directional) continue;
                        var from = lamp.transform.position;
                        if (from.y > 9f) continue;
                        n++;
                        _jobs.Enqueue(() =>
                        {
                            for (int k = 0; k < 2; k++)
                            {
                                var p = new Vector3(from.x, 0.6f, from.z) + Flat(R(0.8f, 3.5f));
                                if (!Floor(p, 0.6f, out var hit)) continue;
                                float s = R(1.2f, 2.8f);
                                Lay(_war.Water, hit.point, s, s * R(0.6f, 1f), R(0f, 360f), WarArt.Water);
                            }
                        });
                    }
            }

            /// <summary>Where people have gone to and fro: a trail of boot prints that bends.</summary>
            private void Walked()
            {
                var at = Spot();
                float yaw = R(0f, 360f), bend = R(-16f, 16f);
                for (int k = 2 + I(5); k > 0; k--)
                {
                    Lay(_war.Mark, at, 1.1f, 2.6f, yaw, WarArt.Boots);
                    yaw += bend + R(-8f, 8f);
                    at += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 2.35f;
                    if (Floor(at, 0.6f, out var hit)) at = hit.point; else break;
                }
            }

            /// <summary>A hit in the floor: the break, and what came out of it lying round.</summary>
            private void Spalled()
            {
                var at = Spot();
                float s = R(0.7f, 2.1f);
                Lay(_war.Mark, at, s, s * R(0.75f, 1f), R(0f, 360f), WarArt.Spall);
                Litter(at, s * 0.65f, (int)(s * 34f), new[] { PCon, PCon, PConDark, PSand }, 0.008f, 0.06f);
                Litter(at, s * 0.45f, 3 + (int)(s * 6f), new[] { PCon, PConDark }, 0.045f, 0.13f);
            }

            private void Crater()
            {
                // only where the floor is level all round, so no crater is cut in half at a step
                Vector3 at = default;
                float s = R(2.2f, 4.6f);
                bool level = false;
                for (int t = 0; t < 6 && !level; t++)
                {
                    at = Spot();
                    level = true;
                    for (int k = 0; k < 8 && level; k++)
                    {
                        var p = at + Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward * (s * 0.36f);
                        level = Floor(p, 0.25f, out var side) && Mathf.Abs(side.point.y - at.y) < 0.04f;
                    }
                }
                if (!level) return;
                // soot thrown wide under it, then the hole
                Lay(_war.Mark, at, s * 1.25f, s * 1.25f, R(0f, 360f), WarArt.Star + I(3));
                Lay(_war.Mark, at, s, s * R(0.85f, 1.05f), R(0f, 360f), WarArt.Crater + I(4));
                // the floor broken up round the edge: slabs tipped outward, clods between them, higher on one side. This is what
                // reads from eye height; nothing stands above a hand's breadth
                float high = R(0f, 6.283f);
                for (int k = (int)(s * 8f); k > 0; k--)
                {
                    float a = R(0f, 6.283f), r = s * (0.25f + R(-0.025f, 0.05f));
                    float side = 0.5f + 0.5f * Mathf.Cos(a - high), w = R(0.16f, 0.36f) * (0.6f + side * 0.6f);
                    var p = at + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    if (!Floor(p, 0.3f, out var under)) continue;
                    var out_ = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var q = Quaternion.LookRotation(out_, Vector3.up) * Quaternion.Euler(R(8f, 24f) * (0.4f + side), R(-20f, 20f), R(-9f, 9f));
                    if (WarArt.City) w *= 0.55f;      // paving and asphalt break small, and no pale boards lie about in the soot
                    Box(under.point + Vector3.up * (0.025f + side * 0.035f), new Vector3(w, R(0.04f, 0.075f), w * R(0.5f, 0.85f)), q, I(3) == 0 != WarArt.City ? PConDark : PCon, 0.38f);
                }
                for (int k = (int)(s * 38f); k > 0; k--)
                {
                    float a = R(0f, 6.283f), r = s * (0.23f + R(-0.05f, 0.09f));
                    float side = 0.55f + 0.45f * Mathf.Cos(a - high), z = 0.03f + R(0f, 1f) * R(0f, 1f) * 0.1f * side;
                    Piece(at + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), I(4) == 0 ? PCon : I(3) == 0 ? PSand : I(2) == 0 ? PSoot : PConDark, z * R(1f, 1.7f), z * 0.8f, z, 0.45f);
                }
                for (int ray = 6 + I(6); ray > 0; ray--)
                {
                    float a = R(0f, 6.283f), reach = R(0.55f, 1.05f);
                    for (int k = 0; k < 14; k++)
                    {
                        float t = R(0f, 1f), r = s * Mathf.Lerp(0.3f, reach, t), z = 0.014f + (1f - t) * R(0f, 0.07f);
                        Piece(at + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r) + Flat(0.07f), I(3) == 0 ? PSoot : I(2) == 0 ? PCon : PConDark, z * 1.4f, z * 0.6f, z, 0.45f);
                    }
                }
                // the broken stuff thrown up round it, a few centimetres high
                for (int k = 0; k < (int)(s * 34f); k++)
                {
                    float a = R(0f, 6.283f), r = s * (0.14f + Mathf.Abs(R(-0.3f, 0.45f)));
                    float z = R(0f, 1f);
                    z = 0.012f + z * z * z * 0.075f;
                    Piece(at + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), I(6) == 0 ? PCon : I(3) != 0 ? PConDark : PSoot, z, z * R(0.4f, 0.7f), z * R(0.6f, 1.2f), 0.45f);
                }
            }

            /// <summary>A vehicle went through, in one long bending line.</summary>
            private void Tracks()
            {
                var at = Spot();
                float yaw = R(0f, 360f), bend = R(-9f, 9f);
                int n = 3 + I(7);
                for (int k = 0; k < n; k++)
                {
                    at.y = at.y + 0f;
                    Lay(_war.Wet, at, 2.3f, 3.2f, yaw, WarArt.Tyre + (n & 1));
                    yaw += bend;
                    at += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 2.55f;
                    if (Floor(at, 0.6f, out var hit)) at = hit.point; else break;
                }
            }

            private void Drag()
            {
                var at = Spot();
                float yaw = R(0f, 360f);
                var way = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                Lay(_war.Wet, at, 0.9f, R(1.8f, 3.2f), yaw, WarArt.Drag);
                Lay(_war.Wet, at + way * 1.9f, 0.7f, 1.6f, yaw + R(-25f, 25f), WarArt.Drops);
                Litter(at - way, 0.4f, 6, new[] { PWhite, PRed, PLeaf }, 0.04f, 0.14f);
            }

            /// <summary>A small fall of brick and block on the open floor.</summary>
            private void Heap()
            {
                var at = Spot();
                Lay(_war.Mark, at, R(1f, 1.8f), R(0.9f, 1.5f), R(0f, 360f), I(2) == 0 ? WarArt.BrickDust : WarArt.Dust);
                Bricks(at, R(0.3f, 0.8f), 6 + I(14));
                Litter(at, 0.9f, 60, new[] { PCon, PConDark, PBrick, PCon }, 0.01f, 0.055f);
            }

            /// <summary>One small story of rubbish: what lies here depends on the map.</summary>
            private void Rubbish()
            {
                var at = Spot();
                var m = _war.mix;
                switch (I(9))
                {
                    case 0:     // splintered planks
                        for (int k = 2 + I(4); k > 0; k--)
                            Board(at + Flat(R(0f, 0.6f)), PWood, R(0.4f, 1.3f), R(0.05f, 0.13f), 0.03f, R(0f, 360f));
                        Litter(at, 0.8f, 30, new[] { PWood }, 0.015f, 0.09f, 0.12f);
                        break;
                    case 1:     // torn sheet metal
                        for (int k = 1 + I(3); k > 0; k--) Sheet(at + Flat(R(0f, 0.5f)), R(0.25f, 0.8f), m.green > 1f && I(2) == 0 ? PGreen : m.blue > 1f && I(2) == 0 ? PBlue : I(3) == 0 ? PGun : PRust);
                        break;
                    case 2: Cable(at); break;
                    case 3:     // household things of the city, target scraps of the range, gear elsewhere
                        if (_map.name == "LR2_TestRange")
                        {
                            for (int k = 2 + I(5); k > 0; k--) Board(at + Flat(R(0f, 0.7f)), I(3) == 0 ? PRed : I(2) == 0 ? PWhite : PSand, R(0.1f, 0.45f), R(0.08f, 0.3f), 0.014f, R(0f, 360f));
                            Sheet(at + Flat(0.5f), R(0.3f, 0.6f), PGun);
                        }
                        else
                            for (int k = 2 + I(6); k > 0; k--)
                                Board(at + Flat(R(0f, 0.7f)), I(4) == 0 ? PBlue : I(3) == 0 ? PSand : I(3) == 0 ? PGreen : PWhite, R(0.08f, 0.32f), R(0.06f, 0.24f), R(0.015f, 0.05f), R(0f, 360f));
                        Glass(at, 0.5f, 10);
                        break;
                    case 4: if (R(0f, 3f) < m.paper) Papers(at, 0.9f, 3 + I(7)); break;
                    case 5: Litter(at, 1.1f, 80, new[] { PCon, PConDark, PCon, PSand }, 0.008f, 0.035f); break;
                    case 6: Bricks(at, 0.5f, 2 + I(5)); break;
                    case 7: if (R(0f, 1.5f) < m.weeds) Weeds(at, 0.35f, 3 + I(6)); break;
                    default: Cases(at, R(0.2f, 0.6f), 6 + I(20), false); break;
                }
            }

            private void Firing()
            {
                if (_faces.Count == 0) return;
                var f = _faces[I(_faces.Count)];
                if (f.lintel) return;
                float u = (I(2) == 0 ? -1f : 1f) * (f.wide * 0.5f - R(0f, 0.5f));
                var at = new Vector3(f.mid.x, f.floor, f.mid.z) + f.right * u + f.normal * R(0.15f, 0.8f);
                Cases(at, R(0.35f, 0.8f), 40 + I(80), true);
                if (I(3) == 0) Board(at + Flat(0.4f), PGreen, 0.3f, 0.17f, 0.06f, R(0f, 360f));     // an empty ammunition box lid
            }

            /// <summary>What has gathered along the foot of a wall.</summary>
            private void Foot(WarFace f)
            {
                var m = _war.mix;
                var from = new Vector3(f.mid.x, f.floor, f.mid.z) - f.right * (f.wide * 0.5f);
                float yaw = Mathf.Atan2(f.right.x, f.right.z) * Mathf.Rad2Deg;
                float off = R(0f, 40f);
                // a band of grime or drift on the floor against it
                for (float u = R(0.2f, 1.4f); u < f.wide; u += R(1.2f, 3.2f))
                {
                    float wide = R(0.5f, 1.2f), pick = R(0f, m.dust + m.sand + m.black + m.damp * 0.7f + m.brick);
                    int cell = (pick -= m.dust + m.brick) <= 0f ? WarArt.Dust : (pick -= m.sand) <= 0f ? WarArt.Sand : (pick -= m.black) <= 0f ? WarArt.Black : WarArt.Mud;
                    // rust washes off rusting steel, and only there
                    if (f.steel) cell = WarArt.Rust;
                    Lay(_war.Mark, from + f.right * u + f.normal * (wide * 0.3f), wide, R(1.2f, 3f), yaw + R(-6f, 6f), cell);
                }
                for (float u = 0.1f; u < f.wide - 0.1f; u += 0.22f)
                {
                    float much = Mathf.PerlinNoise((from.x + f.right.x * u) * 0.8f + off, (from.z + f.right.z * u) * 0.8f) - 0.45f;
                    // corners keep what the wind and the boots push there
                    much += Mathf.Clamp01(0.7f - Mathf.Min(u, f.wide - u)) * 0.35f;
                    if (much <= 0f) continue;
                    var at = from + f.right * u;
                    for (int k = (int)(much * 14f); k > 0; k--)
                    {
                        float away = R(0f, 1f);
                        var p = at + f.right * R(-0.12f, 0.12f) + f.normal * (0.02f + away * away * 0.34f);
                        float s = R(0f, 1f);
                        s = 0.012f + s * s * s * 0.08f * (1.2f - away);
                        int what = I(12);
                        if (what == 0) Board(p, I(3) == 0 ? PWood : PWhite, R(0.07f, 0.2f), R(0.05f, 0.15f), 0.006f, R(0f, 360f));
                        else if (what == 1 && R(0f, 2f) < m.glass) Glass(p, 0.12f, 3);
                        else if (what == 2 && R(0f, 1.6f) < m.weeds) Weeds(at + f.normal * R(0.02f, 0.07f), 0.05f, 1);
                        else Piece(p, what < 6 ? PCon : what < 8 ? PConDark : what < 10 ? PBrick : what == 10 ? PWood : PSand, s * 1.2f, s * 0.7f, s, 0.45f);
                    }
                }
                if (!f.lintel && R(0f, 1f) < 0.12f) Cable(from + f.right * R(0f, f.wide) + f.normal * R(0.05f, 0.12f), yaw);
            }

            // -------------------------------------------------------------- marks

            /// <summary>A mark laid on the floor, following it; parts that would hang over a step or a gap are left out.</summary>
            private void Lay(Material mat, Vector3 at, float wide, float high, float yaw, int cell)
            {
                if (!Floor(at, 0.45f, out var centre)) return;
                var q = Quaternion.Euler(0f, yaw, 0f);
                Vector3 right = q * Vector3.right, fore = q * Vector3.forward;
                int nx = Mathf.Clamp(Mathf.CeilToInt(wide / 0.55f), 1, 16), nz = Mathf.Clamp(Mathf.CeilToInt(high / 0.55f), 1, 16);
                // each mark a hair higher than the one before: none fights another
                _lift = (_lift + 0.0001f) % 0.002f;
                float lift = 0.006f + _lift;
                for (int j = 0; j <= nz; j++)
                    for (int i = 0; i <= nx; i++)
                    {
                        int k = j * (nx + 1) + i;
                        var p = centre.point + right * ((i / (float)nx - 0.5f) * wide) + fore * ((j / (float)nz - 0.5f) * high);
                        _ok[k] = Floor(p, 0.3f, out var hit) && Mathf.Abs(hit.point.y - centre.point.y) < 0.6f;
                        _grid[k] = _ok[k] ? hit.point + Vector3.up * lift : p;
                    }
                var key = (mat, Mathf.FloorToInt(at.x / MarkCell), Mathf.FloorToInt(at.z / MarkCell));
                if (!_marks.TryGetValue(key, out var soup)) _marks[key] = soup = new Soup();
                bool flip = I(2) == 0;
                float step = 1f / WarArt.Across, pad = 1.5f / WarArt.Size;
                float u0 = cell % WarArt.Across * step + pad, u1 = u0 + step - pad * 2f, v0 = cell / WarArt.Across * step + pad, v1 = v0 + step - pad * 2f;
                if (flip) (u0, u1) = (u1, u0);
                bool any = false;
                for (int j = 0; j < nz; j++)
                    for (int i = 0; i < nx; i++)
                    {
                        int a = j * (nx + 1) + i, b = a + nx + 1, c = b + 1, d = a + 1;
                        if (!_ok[a] || !_ok[b] || !_ok[c] || !_ok[d]) continue;
                        float ya = _grid[a].y, yc = _grid[c].y, yb = _grid[b].y, yd = _grid[d].y;
                        if (Mathf.Max(ya, Mathf.Max(yb, Mathf.Max(yc, yd))) - Mathf.Min(ya, Mathf.Min(yb, Mathf.Min(yc, yd))) > 0.22f) continue;
                        Vector2 U(int x, int z) => new Vector2(Mathf.Lerp(u0, u1, x / (float)nx), Mathf.Lerp(v0, v1, z / (float)nz));
                        soup.Quad(_grid[a], _grid[b], _grid[c], _grid[d], Vector3.up, U(i, j), U(i, j + 1), U(i + 1, j + 1), U(i + 1, j));
                        any = true;
                    }
                if (any) _laid++;
            }

            // -------------------------------------------------------------- pieces

            private Vector3 Flat(float r)
            {
                float a = R(0f, 6.283f);
                return new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            }

            private Soup Into(Vector3 at, int colour)
            {
                var key = (Mathf.FloorToInt(at.x / BitCell), Mathf.FloorToInt(at.z / BitCell));
                if (!_bits.TryGetValue(key, out var two)) _bits[key] = two = new[] { new Soup(), new Soup() };
                return two[colour == PBrass || colour == PGun || colour == PGlass ? 1 : 0];
            }

            private Vector2 Tone(int colour) => new Vector2((colour + R(0.2f, 0.8f)) / 16f, R(0.1f, 0.9f));

            private readonly Vector3[] _p = new Vector3[8];

            private void Box(Vector3 c, Vector3 size, Quaternion q, int colour, float jit)
            {
                if (_pieces > 60000) return;
                _pieces++;
                Vector3 h = size * 0.5f;
                for (int i = 0; i < 8; i++)
                {
                    var l = new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
                    if (jit > 0f) l += new Vector3(R(-1f, 1f) * h.x, R(-1f, 1f) * h.y, R(-1f, 1f) * h.z) * jit;
                    _p[i] = c + q * l;
                }
                var soup = Into(c, colour);
                var u = Tone(colour);
                var du = new Vector2(0.012f, 0f);
                var dv = new Vector2(0f, 0.08f);
                void Face(int a, int b, int d, int e)
                {
                    var n = Vector3.Cross(_p[d] - _p[a], _p[e] - _p[b]).normalized;
                    soup.Quad(_p[a], _p[b], _p[d], _p[e], n, u, u + dv, u + dv + du, u + du);
                }
                Face(2, 6, 7, 3);      // top; nothing is under what lies on the floor
                Face(0, 2, 3, 1);
                Face(4, 5, 7, 6);
                Face(0, 4, 6, 2);
                Face(1, 3, 7, 5);
            }

            /// <summary>A lump lying where the floor is.</summary>
            private void Piece(Vector3 at, int colour, float x, float y, float z, float jit)
            {
                if (!Floor(at, 0.3f, out var hit)) return;
                var q = Quaternion.Euler(R(-22f, 22f), R(0f, 360f), R(-22f, 22f));
                // grit stays a box; what is big enough to see the shape of is a broken lump
                if (Mathf.Max(x, z) < 0.028f) Box(hit.point + Vector3.up * (y * 0.35f), new Vector3(x, y, z), q, colour, jit);
                else Lump(hit.point + Vector3.up * (y * 0.1f), new Vector3(x, y, z), q, colour);
            }

            /// <summary>A broken stone: an uneven ring of five or six on the floor and a ridge off its middle.</summary>
            private void Lump(Vector3 c, Vector3 size, Quaternion q, int colour)
            {
                if (_pieces > 60000) return;
                _pieces++;
                int sides = 5 + I(2);
                var soup = Into(c, colour);
                var u = Tone(colour);
                Vector2 du = new Vector2(0.012f, 0f), dv = new Vector2(0f, 0.08f);
                for (int i = 0; i < sides; i++)
                {
                    float a = (i + R(-0.35f, 0.35f)) / sides * 6.283f, r = R(0.35f, 0.75f);
                    _p[i] = c + q * new Vector3(Mathf.Cos(a) * size.x * r, R(-0.45f, -0.2f) * size.y, Mathf.Sin(a) * size.z * r);
                }
                var top = c + q * new Vector3(R(-0.25f, 0.25f) * size.x, R(0.4f, 0.75f) * size.y, R(-0.25f, 0.25f) * size.z);
                var top2 = c + q * new Vector3(R(-0.3f, 0.3f) * size.x, R(0.2f, 0.65f) * size.y, R(-0.3f, 0.3f) * size.z);
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    var peak = i < sides / 2 ? top : top2;
                    soup.Tri(_p[j], _p[i], peak, u, u + dv, u + du);
                    if (j == sides / 2 || j == 0) soup.Tri(_p[j], peak, j == 0 ? top : top2, u, u + du, u + dv);
                }
            }

            private void Board(Vector3 at, int colour, float len, float wide, float thick, float yaw)
            {
                if (!Floor(at, 0.3f, out var hit)) return;
                Box(hit.point + Vector3.up * (thick * 0.5f + R(0.001f, 0.012f)), new Vector3(len, thick, wide), Quaternion.Euler(R(-3f, 3f), yaw, R(-3f, 3f)), colour, thick < 0.012f ? 0.25f : 0.14f);
            }

            private void Litter(Vector3 at, float reach, int count, int[] colours, float small, float big, float thin = 0.7f)
            {
                for (int k = 0; k < count; k++)
                {
                    float s = R(0f, 1f);
                    s = small + s * s * (big - small);
                    var p = at + Flat(Mathf.Sqrt(R(0f, 1f)) * reach);
                    Piece(p, colours[I(colours.Length)], s * R(0.9f, 1.8f), s * thin * R(0.6f, 1f), s, 0.45f);
                }
            }

            private void Bricks(Vector3 at, float reach, int count)
            {
                for (int k = 0; k < count; k++)
                {
                    var p = at + Flat(Mathf.Sqrt(R(0f, 1f)) * reach);
                    if (!Floor(p, 0.3f, out var hit)) continue;
                    var size = new Vector3(I(3) == 0 ? R(0.07f, 0.13f) : 0.215f, 0.066f, 0.103f);
                    int colour = I(2) == 0 ? PBrickDark : I(3) == 0 ? PConDark : PBrick;
                    var c = hit.point + Vector3.up * R(0.008f, 0.032f);
                    var q = Quaternion.Euler(R(-9f, 9f), R(0f, 360f), R(-9f, 9f));
                    var soup = Into(c, colour);
                    var u = Tone(colour);
                    _pieces++;
                    BrickShape(_rnd, c, size, q, (a, b, d) => soup.Tri(a, b, d, u, u + new Vector2(0f, 0.08f), u + new Vector2(0.012f, 0f)));
                    // old mortar stuck to it, and its crumbs
                    if (I(3) == 0) Lump(c + q * new Vector3(R(-0.3f, 0.3f) * size.x, size.y * 0.5f, R(-0.3f, 0.3f) * size.z), new Vector3(0.05f, 0.016f, 0.045f), q, PSand);
                    if (I(2) == 0) Piece(p + Flat(0.14f), colour, 0.025f, 0.014f, 0.02f, 0.45f);
                }
            }

            /// <summary>Broken glass: thin facets tilted every way, so some of them catch a lamp or the sky.</summary>
            private void Glass(Vector3 at, float reach, int count)
            {
                if (!Floor(at, 0.3f, out var centre)) return;
                for (int k = 0; k < count / 3; k++)
                {
                    float s = R(0.006f, 0.032f);
                    var p = centre.point + Flat(Mathf.Pow(R(0f, 1f), 0.7f) * reach) + Vector3.up * (0.006f + s * 0.1f);
                    Box(p, new Vector3(s, 0.004f, s * R(0.3f, 1f)), Quaternion.Euler(R(-24f, 24f), R(0f, 360f), R(-24f, 24f)), PGlass, 0.7f);
                }
            }

            private void Papers(Vector3 at, float reach, int count)
            {
                for (int k = 0; k < count; k++)
                {
                    // mostly scraps, now and then a whole newspaper
                    float roll = R(0f, 1f), w = roll < 0.5f ? R(0.03f, 0.09f) : roll < 0.9f ? R(0.12f, 0.22f) : R(0.28f, 0.42f);
                    Crumpled(at + Flat(Mathf.Sqrt(R(0f, 1f)) * reach), I(5) == 0 ? PSand : I(6) == 0 ? PCon : PWhite, w, w * R(0.55f, 0.85f));
                }
            }

            /// <summary>Paper that has lain out: creased, a corner lifted or folded over, its outline torn, dirty in patches,
            /// now and then burnt at one end.</summary>
            private void Crumpled(Vector3 at, int colour, float len, float wide)
            {
                if (!Floor(at, 0.3f, out var hit)) return;
                var q = Quaternion.Euler(0f, R(0f, 360f), 0f);
                var soup = Into(hit.point, colour);
                const int N = 3;
                var g = new Vector3[(N + 1) * (N + 1)];
                float lift = Mathf.Min(0.035f, len * 0.16f);
                int corner = (I(2) == 0 ? 0 : N) + (I(2) == 0 ? 0 : N * (N + 1));
                for (int j = 0; j <= N; j++)
                    for (int i = 0; i <= N; i++)
                    {
                        bool edge = i == 0 || j == 0 || i == N || j == N;
                        float torn = edge ? 0.16f : 0.07f;
                        float x = (i / (float)N - 0.5f + R(-torn, torn)) * len, z = (j / (float)N - 0.5f + R(-torn, torn)) * wide;
                        int k = j * (N + 1) + i;
                        g[k] = hit.point + q * new Vector3(x, 0.004f + R(0f, 1f) * R(0f, 1f) * lift + (k == corner ? lift * R(0.5f, 1.6f) : 0f), z);
                    }
                bool burnt = I(7) == 0;
                for (int j = 0; j < N; j++)
                    for (int i = 0; i < N; i++)
                    {
                        if (len > 0.1f && i == N - 1 && j == 0 && I(3) == 0) continue;      // a piece torn out
                        int a = j * (N + 1) + i, b = a + N + 1, c = b + 1, d = a + 1;
                        var u = Tone(burnt && i == 0 ? PSoot : I(7) == 0 ? PSand : colour);
                        var du = new Vector2(0.012f, 0f);
                        var dv = new Vector2(0f, 0.08f);
                        soup.Tri(g[a], g[b], g[c], u, u + dv, u + dv + du);
                        u = Tone(burnt && i == 0 ? PSoot : I(7) == 0 ? PSand : colour);
                        soup.Tri(g[a], g[c], g[d], u, u + dv + du, u + du);
                    }
                _pieces++;
            }

            /// <summary>Spent brass in a drift, thickest where the shooter stood, with the links of the belt among it.</summary>
            private void Cases(Vector3 at, float reach, int count, bool links)
            {
                if (!Floor(at, 0.3f, out var centre)) return;
                for (int k = 0; k < count; k++)
                {
                    var p = centre.point + Flat(Mathf.Pow(R(0f, 1f), 0.75f) * reach);
                    if (!Floor(p, 0.3f, out var hit)) continue;
                    bool link = links && k % 4 == 3;
                    var size = link ? new Vector3(0.036f, 0.012f, 0.024f) : new Vector3(0.062f, 0.017f, 0.017f);
                    Box(hit.point + Vector3.up * (size.y * 0.5f + (k % 9 == 0 ? 0.01f : 0f)), size, Quaternion.Euler(R(-8f, 8f), R(0f, 360f), R(-8f, 8f)), link ? PGun : PBrass, 0f);
                }
            }

            /// <summary>A bent and torn sheet lying nearly flat.</summary>
            private void Sheet(Vector3 at, float size, int colour)
            {
                if (!Floor(at, 0.3f, out var hit)) return;
                var q = Quaternion.Euler(0f, R(0f, 360f), 0f);
                var soup = Into(hit.point, colour);
                var u = Tone(colour);
                const int N = 5;
                var row = new Vector3[2, N + 1];
                for (int i = 0; i <= N; i++)
                {
                    float x = (i / (float)N - 0.5f) * size, ridge = (i & 1) == 0 ? 0.008f : 0.03f;
                    for (int s = 0; s < 2; s++)
                        row[s, i] = hit.point + q * new Vector3(x + R(-0.04f, 0.04f) * size, ridge + R(0f, 0.025f), (s - 0.5f) * size * R(0.4f, 0.75f));
                }
                for (int i = 0; i < N; i++)
                {
                    var n = Vector3.Cross(row[1, i] - row[0, i], row[0, i + 1] - row[0, i]).normalized;
                    var t = u + new Vector2(0f, (i & 1) * 0.06f);
                    soup.Quad(row[0, i], row[1, i], row[1, i + 1], row[0, i + 1], n, t, t + Vector2.up * 0.05f, t + new Vector2(0.01f, 0.05f), t + Vector2.right * 0.01f);
                }
                _pieces++;
            }

            private void Cable(Vector3 at, float along = float.NaN)
            {
                if (!Floor(at, 0.3f, out var hit)) return;
                var p = hit.point + Vector3.up * 0.012f;
                float yaw = float.IsNaN(along) ? R(0f, 360f) : along;
                int colour = I(3) == 0 ? PRust : PSoot;
                int n = 6 + I(10);
                for (int k = 0; k < n; k++)
                {
                    yaw += R(-38f, 38f) * (float.IsNaN(along) ? 1f : 0.25f);
                    var next = p + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 0.22f;
                    if (!Floor(next, 0.3f, out var h) || Mathf.Abs(h.point.y + 0.012f - p.y) > 0.08f) break;
                    next.y = h.point.y + 0.012f;
                    Box((p + next) * 0.5f, new Vector3(0.018f, 0.018f, 0.24f), Quaternion.LookRotation(next - p, Vector3.up), colour, 0f);
                    p = next;
                }
            }

            /// <summary>Tufts in the cracks: a fan of thin bent blades.</summary>
            private void Weeds(Vector3 at, float reach, int tufts)
            {
                for (int k = 0; k < tufts; k++)
                {
                    var p = at + Flat(R(0f, reach));
                    if (!Floor(p, 0.3f, out var hit)) continue;
                    int colour = I(3) == 0 ? PSand : PLeaf;
                    var soup = Into(hit.point, colour);
                    for (int b = 7 + I(9); b > 0; b--)
                    {
                        var root = hit.point + Flat(R(0f, 0.035f));
                        var lean = Flat(R(0.02f, 0.09f));
                        float tall = R(0.05f, 0.16f);
                        var tip = root + lean + Vector3.up * tall;
                        var side = Vector3.Cross(lean, Vector3.up).normalized * R(0.004f, 0.009f);
                        var n = Vector3.Cross(tip - root, side).normalized;
                        var u = Tone(colour);
                        soup.Quad(root - side, tip, tip, root + side, n, u, u, u, u);
                        soup.Quad(root + side, tip, tip, root - side, -n, u, u, u, u);
                    }
                    _pieces++;
                }
            }
        }
    }
}
