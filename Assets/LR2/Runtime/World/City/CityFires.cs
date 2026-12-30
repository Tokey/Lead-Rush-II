using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.City
{
    /// <summary>
    /// B426: storeys that burn. The architecture leaves the panes out where one of <see cref="Places"/> lies on a front and tells this where the
    /// openings are; behind them stand burning rooms (floor, ceiling and walls that glow, seen through the real windows, so they shift with the
    /// eye), fire on their floor, flames that come out under the lintel and lick up the wall, black smoke from the head of the window, sparks.
    /// Soot over the windows is drawn by the dressing, scraps that fall burning by the war lights. The places are saved with the scene, so the
    /// baked map needs nothing else. For the eye only.
    /// </summary>
    public sealed class CityFires : MonoBehaviour
    {
        /// <summary>A wish: near this point, on a front that looks along <see cref="way"/>, so many metres and storeys burn.</summary>
        internal readonly struct Place
        {
            public readonly string name; public readonly Vector3 at, way; public readonly float wide, power; public readonly int floors; public readonly bool column;
            public Place(string name, float x, float y, float z, Vector3 way, float wide, int floors, float power, bool column)
            { this.name = name; at = new Vector3(x, y, z); this.way = way; this.wide = wide; this.floors = floors; this.power = power; this.column = column; }
        }

        // the two big ones: the tower over the lobby and the house at the north end; the rest is small
        internal static readonly Place[] Places =
        {
            new Place("tower corner", -24f, 23f, 37f, Vector3.right, 9.7f, 2, 1f, true),
            new Place("tower front", -31f, 37f, 30.4f, Vector3.back, 8f, 1, 0.8f, false),
            new Place("tower high", -25.4f, 66f, 38f, Vector3.right, 6.5f, 1, 0.8f, true),
            new Place("C1 east", -15f, 30f, -14f, Vector3.right, 6.8f, 1, 0.75f, false),
            new Place("C1 north", -23.5f, 17f, -9f, Vector3.forward, 3.4f, 1, 0.45f, false),
            new Place("C2 west", 15f, 30f, 14f, Vector3.left, 7.2f, 1, 0.8f, true),
            new Place("C2 south", 26f, 16.5f, 9f, Vector3.back, 3.6f, 1, 0.45f, false),
            new Place("B1 east", -23f, 17.5f, -42f, Vector3.right, 5.8f, 1, 0.5f, false),
            new Place("B2 west", 23f, 18f, 41f, Vector3.left, 3.7f, 1, 0.5f, false),
            new Place("north row", 14.9f, 34f, 66f, Vector3.left, 11f, 2, 1f, true),
            new Place("south row", -14.9f, 23f, -62f, Vector3.right, 7f, 1, 0.8f, false),
            new Place("south row high", -14.9f, 51f, -86f, Vector3.right, 10f, 2, 0.9f, true),
            new Place("street west", -54f, 27f, 9f, Vector3.back, 6f, 1, 0.7f, false),
            new Place("street east", 56f, 28f, -9f, Vector3.forward, 6f, 1, 0.7f, false),
        };

        /// <summary>One burning storey as it was built. Lengths along the front from <see cref="origin"/> (its left end at the floor).</summary>
        [System.Serializable]
        public sealed class Storey
        {
            public string name; public int place; public Vector3 origin, right, out_; public float wide, high, back, power; public bool top, column;
            /// <summary>x0, y0, x1, y1 of every opening.</summary>
            public List<Vector4> windows = new List<Vector4>();
            public Vector3 At(float x, float y, float d) => origin + right * x + Vector3.up * y + out_ * d;
        }
        public List<Storey> storeys = new List<Storey>();
        /// <summary>The lit window panes of the town: the kind of material whose glow comes from a picture. The bake saves it with the scene; the baked map
        /// cannot make one, it has no picture files.</summary>
        [SerializeField] private Material pane;

        // ------------------------------------------------------------------------------------------------ while the city is built
        internal static readonly List<Storey> Built = new List<Storey>();
        private static readonly HashSet<int> s_taken = new HashSet<int>();
        internal static void Clear() { Built.Clear(); s_taken.Clear(); }

        /// <summary>The place that lies on this front, or -1. <paramref name="along"/>: metres from the front's left end.</summary>
        internal static int On(Vector3 o, Vector3 r, Vector3 n, float width, float y0, float y1, out float along)
        {
            along = 0f;
            for (int i = 0; i < Places.Length; i++)
            {
                var p = Places[i];
                if (s_taken.Contains(i) || Vector3.Dot(n, p.way) < 0.95f || p.at.y < y0 + 1f || p.at.y > y1 - 2f) continue;
                Vector3 d = p.at - o;
                along = Vector3.Dot(d, r);
                if (Mathf.Abs(Vector3.Dot(d, n)) > 4.5f || along < 0.5f || along > width - 0.5f) continue;
                s_taken.Add(i);
                return i;
            }
            return -1;
        }

        internal static void Save(Transform home)
        {
            var it = CityContext.Child(home, "Burning storeys").gameObject.AddComponent<CityFires>();
            it.storeys.AddRange(Built);
            it.pane = CityMaterials.Get(CityMaterials.Window);
            var missing = "";
            for (int i = 0; i < Places.Length; i++) if (!s_taken.Contains(i)) missing += " " + Places[i].name + ";";
            Debug.Log($"[LR2] CITY fires: {Built.Count} storeys burn in {s_taken.Count} of {Places.Length} places{(missing.Length > 0 ? ", no front for" + missing : "")}");
        }

        // ------------------------------------------------------------------------------------------------ while it is played
        internal static CityFires Instance { get; private set; }
        private readonly List<LR2FireShow> _shows = new List<LR2FireShow>();
        private struct Room { public MeshRenderer draw; public float wide, power; public int seed; }
        private readonly List<Room> _rooms = new List<Room>();
        private readonly List<Object> _owned = new List<Object>();
        private MaterialPropertyBlock _block;
        private float _next;
        private static readonly int GlowId = Shader.PropertyToID("_EmissiveColor");

        /// <summary>Luminance of the brightest gas in a burning room, by day and in the dark of the storm (its picture is made dark by the exposure).</summary>
        private static float Day => s_day ??= LR2RunFlags.Number("-lr2CityFireDay", 9000f);
        private static float Dark => s_dark ??= LR2RunFlags.Number("-lr2CityFireDark", 30000f);
        private static float? s_day, s_dark;

        private void OnEnable() => Instance = this;
        private void OnDisable() { if (Instance == this) Instance = null; }

        private System.Collections.IEnumerator Start()
        {
            if (!Application.isPlaying || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break;
            _block = new MaterialPropertyBlock();
            var skin = Skin();
            bool flames = LR2FireKit.Ready();
            for (int i = 0; i < storeys.Count; i++)
            {
                MakeRoom(storeys[i], i, skin);
                if (flames) MakeFire(storeys[i], i);
                yield return null;
            }
            if (LR2RunFlags.HasFlag("-lr2CityFireCost")) StartCoroutine(Cost());
        }

        /// <summary>For the check (<c>-lr2CityFireCost</c>): these fires, the mirrors of the lamps and the film on the street on and off in turns;
        /// both frame times in the log. The order is random, so another program on the card does not lean on one side.</summary>
        private System.Collections.IEnumerator Cost()
        {
            yield return new WaitForSeconds(16f);
            var clock = System.Diagnostics.Stopwatch.StartNew(); var order = new System.Random(5); var times = new[] { new List<float>(), new List<float>() };
            var draw = GetComponentsInChildren<Renderer>(true); var lights = GetComponentsInChildren<Light>(true);
            for (int turn = 1; ; turn++)
            {
                int on = order.Next(2); foreach (var r in draw) if (r != null) r.forceRenderingOff = on == 0; foreach (var l in lights) if (l != null) l.enabled = on == 1;
                LR2WarLights.MirrorsOff = on == 0; WeatherSystem.StreetFilmOff(on == 0);
                for (int i = 0; i < 24; i++) { clock.Restart(); yield return null; if (i >= 12) times[on].Add((float)clock.Elapsed.TotalMilliseconds); }
                if (turn % 20 != 0) continue;
                var a = times[0].ToArray(); var b = times[1].ToArray(); System.Array.Sort(a); System.Array.Sort(b);
                if (a.Length > 0 && b.Length > 0) Debug.Log($"[LR2] CITY fire and wet cost: off median {a[a.Length / 2]:F2} quarter {a[a.Length / 4]:F2} ({a.Length}), on median {b[b.Length / 2]:F2} quarter {b[b.Length / 4]:F2} ({b.Length}) ms");
            }
        }

        private float Rnd(int i, int a) => LR2FireKit.Rnd(7411 + i * 131, a);

        // ------------------------------------------------------------------ the room
        private const float Deep = 4.2f;
        private void MakeRoom(Storey s, int i, Material skin)
        {
            var v = new List<Vector3>(24); var u = new List<Vector2>(24); var n = new List<Vector3>(24); var t = new List<int>(36);
            Vector3 mid = s.At(s.wide * 0.5f, s.high * 0.5f, -s.back - Deep * 0.5f);
            // cell: 0 back wall, 1 ceiling, 2 side, 3 floor. A picture covers four metres and starts somewhere else in every room
            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int cell, float metres)
            {
                float turns = Mathf.Max(1f, Mathf.Round(metres / 4.6f)); int o = v.Count;
                Vector3 up = Vector3.Cross(b - a, d - a).normalized; bool flip = Vector3.Dot(up, mid - a) < 0f;
                // the cells lie over each other: v is a quarter of the sheet, u repeats
                float v0 = cell * 0.25f + 0.004f, v1 = cell * 0.25f + 0.246f, u0 = Rnd(i, 40 + cell);
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                u.Add(new Vector2(u0, v0)); u.Add(new Vector2(u0, v1)); u.Add(new Vector2(u0 + turns, v1)); u.Add(new Vector2(u0 + turns, v0));
                for (int k = 0; k < 4; k++) n.Add(flip ? -up : up);
                if (flip) { t.Add(o); t.Add(o + 2); t.Add(o + 1); t.Add(o); t.Add(o + 3); t.Add(o + 2); }
                else { t.Add(o); t.Add(o + 1); t.Add(o + 2); t.Add(o); t.Add(o + 2); t.Add(o + 3); }
            }
            float w = s.wide, h = s.high, f = -s.back - 0.015f, b0 = f - Deep;
            Face(s.At(0f, 0f, b0), s.At(0f, h, b0), s.At(w, h, b0), s.At(w, 0f, b0), 0, w);
            Face(s.At(0f, h, b0), s.At(0f, h, f), s.At(w, h, f), s.At(w, h, b0), 1, w);
            Face(s.At(0f, 0f, f), s.At(0f, h, f), s.At(0f, h, b0), s.At(0f, 0f, b0), 2, Deep);
            Face(s.At(w, 0f, b0), s.At(w, h, b0), s.At(w, h, f), s.At(w, 0f, f), 2, Deep);
            Face(s.At(0f, 0f, f), s.At(0f, 0f, b0), s.At(w, 0f, b0), s.At(w, 0f, f), 3, w);
            // what stands in it, black against the glow: a pillar, a cupboard, a beam that came down
            int things = 1 + Mathf.RoundToInt(w / 3f);
            void Block(Vector3 at, Vector3 half, float lean)
            {
                var q = Quaternion.LookRotation(s.out_) * Quaternion.Euler(0f, 0f, lean);
                Vector3 X = q * Vector3.right * half.x, Y = q * Vector3.up * half.y, Z = q * Vector3.forward * half.z;
                void One(Vector3 c, Vector3 e, Vector3 g, Vector3 no)
                {
                    int o = v.Count; v.Add(c - e - g); v.Add(c - e + g); v.Add(c + e + g); v.Add(c + e - g);
                    for (int k = 0; k < 4; k++) { u.Add(new Vector2(0.5f, 0.998f)); n.Add(no.normalized); }      // the topmost row of the sheet is black
                    bool turn = Vector3.Dot(Vector3.Cross(v[o + 1] - v[o], v[o + 3] - v[o]), no) < 0f;
                    if (turn) { t.Add(o); t.Add(o + 2); t.Add(o + 1); t.Add(o); t.Add(o + 3); t.Add(o + 2); } else { t.Add(o); t.Add(o + 1); t.Add(o + 2); t.Add(o); t.Add(o + 2); t.Add(o + 3); }
                }
                One(at + Z, X, Y, Z); One(at + X, Z, Y, X); One(at - X, Z, Y, -X); One(at - Y, X, Z, -Y); One(at + Y, X, Z, Y);
            }
            for (int k = 0; k < things; k++)
            {
                float x = (k + 0.25f + 0.5f * Rnd(i, 60 + k)) / things * w, d = f - 1f - 2f * Rnd(i, 70 + k), kind = Rnd(i, 80 + k);
                if (kind < 0.35f) Block(s.At(x, h * 0.5f, d), new Vector3(0.16f, h * 0.5f, 0.16f), 0f);
                else if (kind < 0.7f) { float tall = 0.45f + 0.5f * Rnd(i, 90 + k); Block(s.At(x, tall, d), new Vector3(0.35f + 0.3f * Rnd(i, 95 + k), tall, 0.25f), 0f); }
                else Block(s.At(x, h * 0.55f, d), new Vector3(0.09f, h * 0.62f, 0.1f), 24f + 34f * Rnd(i, 97 + k));
            }
            var mesh = new Mesh { name = "City burning room", hideFlags = HideFlags.DontSave };
            Vector3 zero = transform.position;
            for (int k = 0; k < v.Count; k++) v[k] -= zero;
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, u); mesh.SetTriangles(t, 0); mesh.RecalculateTangents(); mesh.RecalculateBounds(); mesh.UploadMeshData(true);
            _owned.Add(mesh);
            var go = new GameObject("Burning room " + s.name); go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = skin; r.shadowCastingMode = ShadowCastingMode.Off;
            _rooms.Add(new Room { draw = r, wide = w, power = 0.55f + 0.45f * s.power, seed = 900 + i * 17 });
        }

        /// <summary>The light of a burning room as pictures: what glows is the gas under the ceiling and the seat of the fire; joists, studs and
        /// shelves stand black before it. One sheet, 512 by 1024, four rooms' sides one over the other.</summary>
        private Material Skin()
        {
            const int W = 512, H = 1024, C = 256;
            var px = new Color32[W * H];
            float N(float x, float y, int seed, int cells)      // repeats in x
            {
                float gx = x * cells, gy = y * cells * 0.5f; int ix = Mathf.FloorToInt(gx), iy = Mathf.FloorToInt(gy); float fx = gx - ix, fy = gy - iy; fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
                float A(int a, int b) => LR2FireKit.Rnd(seed, ((a % cells) + cells) % cells, b);
                return Mathf.Lerp(Mathf.Lerp(A(ix, iy), A(ix + 1, iy), fx), Mathf.Lerp(A(ix, iy + 1), A(ix + 1, iy + 1), fx), fy);
            }
            for (int cell = 0; cell < 4; cell++)
                for (int y = 0; y < C; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float u = (x + 0.5f) / W, v = (y + 0.5f) / C, n = 0.5f * N(u, v, 11 + cell, 6) + 0.3f * N(u, v, 21 + cell, 14) + 0.2f * N(u, v, 31 + cell, 34), heat;
                        if (cell == 0)
                        {
                            // the seat of the fire low down, dark smoke in the middle, burning gas under the ceiling
                            heat = Mathf.Clamp01(1.5f * n * Mathf.Exp(-v * 2.2f) + 1.15f * n * Mathf.SmoothStep(0f, 1f, (v - 0.52f) / 0.4f));
                            float stud = Mathf.Abs(Mathf.Repeat(u * 9f + 0.12f * N(u, v, 5, 5), 1f) - 0.5f); heat *= 0.35f + 0.65f * Mathf.SmoothStep(0f, 1f, (stud - 0.05f) / 0.07f);
                            float shelf = LR2FireKit.Rnd(77, Mathf.FloorToInt(u * 13f)); if (v < 0.42f * shelf) heat *= 0.12f;
                        }
                        else if (cell == 1)
                        {
                            heat = Mathf.Clamp01(1.5f * n - 0.08f) * (0.55f + 0.45f * N(u, v, 9, 4));
                            float joist = Mathf.Abs(Mathf.Repeat(u * 8f, 1f) - 0.5f); heat *= 0.22f + 0.78f * Mathf.SmoothStep(0f, 1f, (joist - 0.07f) / 0.06f);
                            if (N(u, v, 57, 9) > 0.72f) heat *= 0.3f;
                        }
                        else if (cell == 2) heat = Mathf.Clamp01(n * (0.45f + 0.9f * v * v)) * 0.8f;
                        else { float crack = 1f - Mathf.Abs(N(u, v, 71, 24) * 2f - 1f); heat = 0.75f * n * crack * crack * crack; }
                        // black body: dull red, orange, pale yellow. The picture holds light, not a screen colour
                        float light = heat * heat * (0.35f + 1.1f * heat), g = 0.13f + 0.36f * heat, b = 0.01f + 0.11f * heat * heat;
                        if (cell == 3 && y > C - 6) light = 0f;
                        px[(cell * C + y) * W + x] = new Color32(To(light), To(light * g), To(light * b), 255);
                    }
            static byte To(float linear) => (byte)(255f * Mathf.LinearToGammaSpace(Mathf.Clamp01(linear)));
            var tex = new Texture2D(W, H, TextureFormat.RGB24, true, false) { name = "city fire room", hideFlags = HideFlags.DontSave, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, anisoLevel = 4 };
            tex.SetPixels32(px); tex.Apply(true, false); tex.Compress(true); tex.Apply(false, true);
            var m = new Material(pane != null ? pane : CityMaterials.Get(CityMaterials.Window)) { name = "City fire room", hideFlags = HideFlags.DontSave };      // of a kind the build has: emission from a picture
            m.SetColor("_BaseColor", new Color(0.05f, 0.045f, 0.04f));
            m.SetTexture("_EmissiveColorMap", tex); m.SetTextureScale("_EmissiveColorMap", Vector2.one);
            m.SetTexture("_NormalMap", null); m.SetTexture("_MaskMap", null); m.SetTexture("_BaseColorMap", null);
            m.SetFloat("_Smoothness", 0.1f); m.SetFloat("_Metallic", 0f); m.SetFloat("_SmoothnessRemapMax", 0.1f); m.SetFloat("_MetallicRemapMax", 0f);
            m.SetColor("_EmissiveColor", Color.black);
            _owned.Add(tex); _owned.Add(m);
            return m;
        }

        // ------------------------------------------------------------------ the fire
        private void MakeFire(Storey s, int i)
        {
            var home = new GameObject("Fire " + s.name).transform;
            home.SetParent(transform, false); home.position = s.origin;
            var show = new LR2FireShow(home, 5200 + i * 7) { Scenery = true, Indoors = true, InTheDark = LR2RunFlags.Number("-lr2CityFireNight", 9f) };
            Vector3 P(float x, float y, float d) => s.right * x + Vector3.up * y + s.out_ * d;
            float turn = Mathf.Atan2(-s.right.z, s.right.x) * Mathf.Rad2Deg, inside = -s.back - 1.5f;
            show.Row(P(s.wide * 0.5f, 0.05f, inside), 0.9f + 0.5f * s.power, s.wide * 0.85f, turn, 1f, 1);
            int seats = Mathf.Clamp(Mathf.RoundToInt(s.wide / 2.6f), 1, 5);
            for (int k = 0; k < seats; k++) show.Tall(P((k + 0.3f + 0.4f * Rnd(i, 10 + k)) / seats * s.wide, 0.05f, inside + 0.5f * (Rnd(i, 20 + k) - 0.5f)), s.high * (0.72f + 0.3f * Rnd(i, 30 + k)), 1.3f, 1f, false, 3 + k);
            // out of the window: the gas burns on outside, along the wall, wider and longer over the hottest rooms
            int number = 0; float strongest = 0f; Vector4 main = s.windows.Count > 0 ? s.windows[s.windows.Count / 2] : new Vector4(0f, 1f, s.wide, 2.4f);
            for (int k = 0; k < s.windows.Count; k++)
            {
                var w = s.windows[k];
                float wide = w.z - w.x, hot = Rnd(i, 110 + k) * (0.45f + 0.75f * s.power);
                if (s.windows.Count > 2 && hot < 0.34f) continue;
                if (hot > strongest) { strongest = hot; main = w; }
                float high = Mathf.Lerp(1.3f, 3.9f, hot) * Mathf.Lerp(0.8f, 1.15f, s.power), low = Mathf.Lerp(w.y, w.w, 0.36f);
                for (int c = 0; c < 3; c++)
                {
                    float part = c == 0 ? 1f : c == 1 ? 0.72f : 0.5f, scale = high * part / LR2FireKit.BigShown;
                    show.Flames.Flame(P(w.x + wide * (c == 0 ? 0.5f : c == 1 ? 0.27f : 0.76f), low + 0.1f * c, 0.16f + 0.13f * c), Rnd(i, 130 + k * 3 + c), 1, Mathf.Max(wide * 1.25f, 1.1f * scale), LR2FireKit.BigHigh * scale,
                        64f * Rnd(i, 170 + k * 3 + c), 1f, new Vector2(s.right.x, s.right.z), wind: 0.55f);
                }
                for (int c = 0; c < 7; c++) show.Sparks.Spark(P(w.x + wide * Rnd(i, 210 + k * 7 + c), w.w - 0.2f, 0.4f), Rnd(i, 260 + k * 7 + c), 0, 0.4f, 1.8f + 2.4f * Rnd(i, 300 + k * 7 + c), 1.6f + 1.6f * Rnd(i, 340 + k * 7 + c), 0.006f + 0.010f * Rnd(i, 380 + k * 7 + c));
                // its smoke, from under the lintel
                if (number++ % 2 == 0) show.Smoke.Stream(P((w.x + w.z) * 0.5f, w.w + 0.15f * high, 0.55f), 12, 0.42f * wide + 0.25f, 10f, 2.6f, 0.9f, Rnd(i, 420 + k), 0);
            }
            Vector3 lit = P((main.x + main.z) * 0.5f, main.w + 0.9f, 2.6f);
            show.Lamp(lit, 1.1f, 42000f * (0.3f + s.power), 13f + 7f * s.power, false);
            show.Build(new Bounds(P(s.wide * 0.5f, 3f, 0f), new Vector3(s.wide + 12f, 16f, s.wide + 12f)), new Bounds(P(s.wide * 0.5f, 14f, 0f), new Vector3(60f, 44f, 60f)), 420f, false);
            foreach (var r in home.GetComponentsInChildren<Renderer>(true)) r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            foreach (var l in home.GetComponentsInChildren<HDAdditionalLightData>(true)) l.fadeDistance = 140f;
            if (s.column && s.top && LR2SmokeColumns.Enabled) LR2SmokeColumns.Add(transform, s.At((main.x + main.z) * 0.5f, main.w + 0.4f, 0.9f), 22f + 12f * s.power * Rnd(i, 470), false, 0.94f, 1f, 6100 + i * 37);
            _shows.Add(show);
        }

        private void Update()
        {
            foreach (var s in _shows) s.Tick();
            if (_rooms.Count == 0 || Time.time < _next) return;
            _next = Time.time + 0.04f;
            float t = LR2FireKit.Now, level = Mathf.Lerp(Day, Dark, WeatherSystem.Night);
            for (int i = 0; i < _rooms.Count; i++)
            {
                var r = _rooms[i];
                float k = level * r.power * LR2FireKit.Flicker(t, r.wide * 0.3f, r.seed);
                // a vector: SetColor would take the numbers for a colour of the screen and raise them to the power of 2.2
                _block.SetVector(GlowId, new Vector4(k, k, k, 1f));
                if (r.draw != null) r.draw.SetPropertyBlock(_block);
            }
        }

        private void OnDestroy()
        {
            foreach (var s in _shows) s.Drop();
            foreach (var o in _owned) if (o != null) Destroy(o);
        }
    }
}
