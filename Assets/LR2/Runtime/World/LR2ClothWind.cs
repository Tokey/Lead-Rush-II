using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B326 (user 12-18: "I need cloth wind simulation."): cloth that the wind of the weather moves. Flags on poles and torn
    /// canvas or tarps hanging from roofs and railings, simulated with Unity's Cloth (a grid of 150 to 350 points per piece,
    /// pinned along the pole or the top edge). The wind comes from the weather: its direction from the wind zone, its strength
    /// from <see cref="WeatherSystem.Wind"/>, slow gusts on top (Perlin noise, 5 to 15 s) and a random flutter. A piece further
    /// than 60 m from the camera stops simulating.
    /// <para>
    /// The cloth has no collider and the poles none either: bullets, paths and cover stay as they were. Made at runtime in live
    /// play only, so the map files, their fingerprints and every automated run stay unchanged. Off: <c>-lr2NoCloth</c>;
    /// automated runs only with <c>-lr2Cloth</c>. The materials (double-sided, cut out where torn) come from
    /// <c>LR2ContentBuilder.BuildClothBatch</c>; without them nothing is made.
    /// </para>
    /// </summary>
    public static partial class LR2ClothWind
    {
        public static bool Enabled => !LR2RunFlags.HasFlag("-lr2NoCloth") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Cloth"));

        public enum Kind { RangeFlag = 0, OliveCanvas = 1, BlueTarp = 2, Sheet = 3 }

        private const float SleepDistance = 60f;
        private static readonly List<Cloth> s_cloths = new List<Cloth>();
        // hud60: sheets that hang from their top edge take a third of the push of a flag (heavier canvas, less area to the wind)
        private static readonly HashSet<Cloth> s_hanging = new HashSet<Cloth>();
        private static Material s_pole;
        // the flags are drawn waving by our own mesh (-lr2NoFlagWaves: Unity's cloth, which stands still under an even push)
        private static bool? s_waves;
        private static bool Waves => s_waves ??= !LR2RunFlags.HasFlag("-lr2NoFlagWaves");
        private static int s_flags;
        // wet cloth is heavier: rain soaks it in a fifth of a minute of full rain, it dries in two or three (-lr2NoWetCloth)
        private static float s_wet = -1f, s_wetLogged;
        private static bool? s_wets;
        private const float SoakSeconds = 20f, DrySeconds = 150f, WetDamping = 0.25f, WetPush = 0.45f, WetFlutter = 0.6f;
        // a piece with a roof over it takes little rain; every piece darkens as it soaks
        private const float UnderRoof = 0.15f, WetDark = 0.6f;
        private sealed class Soaks { public Renderer r; public Cloth cloth; public float open, shown; public Color dry; }
        private static readonly List<Soaks> s_soaks = new List<Soaks>();
        private static readonly Dictionary<Cloth, Soaks> s_soakOf = new Dictionary<Cloth, Soaks>();
        private static MaterialPropertyBlock s_block;

        private static void Soakable(Renderer r, Cloth cloth, Vector3 middle)
        {
            var mat = r.sharedMaterial;
            bool roof = Physics.Raycast(middle + Vector3.up * 0.1f, Vector3.up, 30f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
            var s = new Soaks { r = r, cloth = cloth, open = roof ? UnderRoof : 1f,
                                dry = mat != null && mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white };
            s_soaks.Add(s);
            if (cloth != null) s_soakOf[cloth] = s;
        }

        private static void Darken()
        {
            if (s_wets != true) return;
            for (int i = 0; i < s_soaks.Count; i++)
            {
                var s = s_soaks[i];
                float w = Wet * s.open;
                if (s.r == null || Mathf.Abs(w - s.shown) < 0.04f) continue;
                s.shown = w;
                s_block ??= new MaterialPropertyBlock();
                s.r.GetPropertyBlock(s_block);
                Color c = s.dry * Mathf.Lerp(1f, WetDark, w);
                c.a = s.dry.a;                                              // the alpha cuts the torn edge
                s_block.SetColor("_BaseColor", c);
                s.r.SetPropertyBlock(s_block);
            }
        }

        /// <summary>How wet the cloth of this map is, 0..1 (checks).</summary>
        public static float Wet => Mathf.Max(0f, s_wet);

        /// <summary>Pieces made on this map (checks).</summary>
        public static int Count => s_cloths.Count;
        /// <summary>The pieces of this map (picture checks).</summary>
        public static IReadOnlyList<Cloth> Pieces => s_cloths;
        public static string Last { get; private set; } = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            s_cloths.Clear();
            s_hanging.Clear();
            s_soaks.Clear();
            s_soakOf.Clear();
            s_anchor.Clear();
            s_tied.Clear();
            s_pole = null;
            s_wet = -1f;
            s_wetLogged = 0f;
            Last = "";
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!Enabled || (scene.name != "LR2_TestRange" && scene.name != "LR2_Saltworks" && scene.name != "LR2_Foundry" && scene.name != "LR2_Deadsector")) return;
            s_cloths.RemoveAll(c => c == null);
            s_hanging.RemoveWhere(c => c == null);
            s_tied.RemoveWhere(c => c == null);
            s_wet = -1f;                 // a new map: as wet as its rain makes it
            var gone = new List<Cloth>();
            foreach (var kv in s_anchor) if (kv.Key == null) gone.Add(kv.Key);
            foreach (var g in gone) s_anchor.Remove(g);
            try { Build(scene); }
            catch (System.Exception e) { Debug.LogWarning("[LR2] B326 cloth failed: " + e.Message); }
        }

        private static void Build(Scene scene)
        {
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.clothFlag == null || lib.clothCanvas == null) { Last = "no cloth materials"; Debug.Log("[LR2] B326 cloth: " + Last); return; }
            var root = new GameObject("[LR2 Cloth]");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.AddComponent<Runner>();
            int before = s_cloths.Count;
            s_flags = 0;
            if (scene.name == "LR2_TestRange")
            {
                // a red range flag by each team's shelter, and torn canvas hanging off the front edge of the three roofs (LR2RangeShelters)
                Flag(root.transform, Ground(new Vector3(8.6f, 0f, -26.6f)), 5.2f, 1.5f, 0.95f, lib.clothFlag, 1);
                Flag(root.transform, Ground(new Vector3(-8.6f, 0f, 26.6f)), 5.2f, 1.5f, 0.95f, lib.clothFlag, 2);
                ShelterEdge(root.transform, new Vector3(0f, 0f, -26.6f), 13f, 6.6f, 3.1f, Quaternion.Euler(0f, 180f, 0f), lib.clothCanvas, 3);
                ShelterEdge(root.transform, new Vector3(0f, 0f, 26.6f), 13f, 6.6f, 3.1f, Quaternion.identity, lib.clothTarp != null ? lib.clothTarp : lib.clothCanvas, 4);
                ShelterEdge(root.transform, new Vector3(27.2f, 0f, 0f), 9f, 5.6f, 2.9f, Quaternion.Euler(0f, 90f, 0f), lib.clothCanvas, 5);
            }
            else if (scene.name == "LR2_Saltworks")
            {
                Quay(scene, root.transform, lib);
            }
            else
            {
                // 12-19: Foundry and Deadsector, from their shelter roofs and fences (LR2ClothWind.Yards.cs)
                Yards(scene, root.transform, lib);
            }
            Last = $"{s_cloths.Count - before + s_flags} pieces in {scene.name}";
            Debug.Log("[LR2] B326 cloth: " + Last);
        }

        private static Vector3 Ground(Vector3 at)
        {
            // from 1.5 m up only: a ray from high above would land on the shelter roofs or the quay railing
            return Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var hit, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                ? hit.point : at;
        }

        /// <summary>A flag on a pole: <paramref name="length"/> along the fly, <paramref name="height"/> along the hoist.</summary>
        private static void Flag(Transform root, Vector3 foot, float poleHeight, float length, float height, Material mat, int seed)
        {
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "Cloth pole";
            Object.Destroy(pole.GetComponent<Collider>());
            pole.transform.SetParent(root, false);
            pole.transform.position = foot + Vector3.up * (poleHeight * 0.5f);
            pole.transform.localScale = new Vector3(0.05f, poleHeight * 0.5f, 0.05f);
            var pm = PoleMaterial();
            if (pm != null) pole.GetComponent<Renderer>().sharedMaterial = pm;
            // the hoist runs down the pole from just under its top; the fly starts along +x and the wind takes it from there
            Vector3 top = foot + Vector3.up * (poleHeight - 0.08f) + Vector3.right * 0.03f;
            if (Waves) FlagWaves.Make(root, "Flag " + seed, top, length, height, mat, seed);
            else Piece(root, "Flag " + seed, top, Quaternion.identity, length, height, 16, 10, mat, pinHoist: true);
        }

        private static void Soak(float dt)
        {
            var ws = WeatherSystem.Instance;
            if (ws == null || !(s_wets ??= !LR2RunFlags.HasFlag("-lr2NoWetCloth"))) return;
            float rain = Mathf.Clamp01(ws.EffectiveRain);
            if (s_wet < 0f) s_wet = rain;                                   // it has been raining on it before we looked
            else if (rain > 0.05f) s_wet = Mathf.Min(1f, s_wet + rain * dt / SoakSeconds);
            else s_wet = Mathf.Max(0f, s_wet - dt * (0.6f + 0.8f * WeatherSystem.Wind) / DrySeconds);
            if (Mathf.Abs(s_wet - s_wetLogged) >= 0.25f)
            {
                s_wetLogged = s_wet;
                Debug.Log("[LR2] B326 cloth wet " + s_wet.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        /// <summary>The wind of this moment: its direction over the ground and how strong it blows, gusts included (0 calm, about 1 storm).</summary>
        private static float WindNow(float t, out Vector3 dir)
        {
            var ws = WeatherSystem.Instance;
            float wind = ws != null ? WeatherSystem.Wind : 0.3f;
            dir = ws != null && ws.windZone != null ? ws.windZone.transform.forward : new Vector3(0.8f, 0f, 0.6f);
            dir.y = 0f;
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.right;
            // a turn of the wind of up to 25 degrees with the gusts
            dir = Quaternion.Euler(0f, (Mathf.PerlinNoise(t * 0.05f, 1.3f) - 0.5f) * 50f, 0f) * dir;
            return wind;
        }

        /// <summary>
        /// A flag as the air moves it: it hangs in folds when calm, lifts with the wind, carries waves from the pole to the fly that
        /// grow on the way, and snaps in a storm. The phase is summed, so a change of the wind never makes it jump.
        /// </summary>
        private sealed class FlagWaves : MonoBehaviour
        {
            private const int Cols = 22, Rows = 10;
            private Mesh _mesh;
            private readonly Vector3[] _v = new Vector3[(Cols + 1) * (Rows + 1)];
            private readonly Vector3[] _row = new Vector3[Cols + 1];
            private float _length, _height, _phase, _lift, _liftV, _seed;

            public static void Make(Transform root, string name, Vector3 at, float length, float height, Material mat, int seed)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                go.transform.position = at;
                var f = go.AddComponent<FlagWaves>();
                f._length = length; f._height = height; f._seed = seed * 7.31f; f._lift = -1f;
                var uv = new Vector2[f._v.Length];
                var tri = new int[Cols * Rows * 6];
                for (int r = 0, k = 0; r <= Rows; r++)
                    for (int c = 0; c <= Cols; c++)
                    {
                        int i = r * (Cols + 1) + c;
                        uv[i] = new Vector2((float)c / Cols, 1f - (float)r / Rows);
                        f._v[i] = new Vector3(length * c / Cols, -height * r / Rows, 0f);
                        if (c == Cols || r == Rows) continue;
                        int below = i + Cols + 1;
                        tri[k++] = i; tri[k++] = below; tri[k++] = i + 1;
                        tri[k++] = i + 1; tri[k++] = below; tri[k++] = below + 1;
                    }
                f._mesh = new Mesh { name = name };
                f._mesh.MarkDynamic();
                f._mesh.vertices = f._v;
                f._mesh.uv = uv;
                f._mesh.triangles = tri;
                f._mesh.RecalculateNormals();
                f._mesh.RecalculateTangents();
                f._mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (length + height + 1f) * 2f);
                go.AddComponent<MeshFilter>().sharedMesh = f._mesh;
                var drawn = go.AddComponent<MeshRenderer>();
                drawn.sharedMaterial = mat;
                Soakable(drawn, null, at + new Vector3(0f, -height * 0.5f, 0f));
                s_flags++;
            }

            private void OnDestroy() { if (_mesh != null) Destroy(_mesh); }

            private void Update()
            {
                float dt = Time.deltaTime;
                if (dt <= 0f || !LR2Math.NearView(transform.position, SleepDistance * 2f)) return;
                float t = Time.time + _seed;
                float wind = WindNow(Time.time, out Vector3 dir);
                float gust = 0.6f + 0.8f * Mathf.PerlinNoise(t * 0.22f, _seed) + 0.25f * (Mathf.PerlinNoise(t * 1.3f, _seed + 5f) - 0.5f);
                float blow = Mathf.Clamp(wind * gust, 0f, 1.3f) * (1f - WetPush * Wet);
                float want = Mathf.Pow(Mathf.Clamp01((blow - 0.04f) / 0.62f), 0.7f);
                _lift = _lift < 0f ? want : Mathf.SmoothDamp(_lift, want, ref _liftV, 0.45f + 0.35f * Wet, Mathf.Infinity, dt);
                _phase = Mathf.Repeat(_phase + dt * 2f * Mathf.PI * (0.55f + 2.4f * blow), 200f * Mathf.PI);

                float angle = Mathf.Lerp(7f, 84f, _lift) * Mathf.Deg2Rad;       // from hanging straight down
                Vector3 side = Vector3.Cross(Vector3.up, dir);
                float seg = _length / Cols;
                for (int r = 0; r <= Rows; r++)
                {
                    float w = (float)r / Rows;
                    Vector3 p = new Vector3(0f, -_height * w, 0f);
                    _row[0] = p;
                    for (int c = 1; c <= Cols; c++)
                    {
                        float u = (float)c / Cols, x = u * _length;
                        float wave = x * 6.6f - _phase + w * 1.1f;              // about 0.95 m from crest to crest
                        float a = angle * (1f - 0.22f * u * (1f - _lift)) + Mathf.Sin(wave * 1.3f + 1.6f + w * 1.4f) * 0.34f * u * _lift;
                        // the free end swings aside more than the part by the pole; a second, shorter wave makes it crack
                        float turn = Mathf.Cos(wave) * (0.45f + 0.65f * Mathf.Clamp01(blow)) * Mathf.Sqrt(u) * _lift
                                   + Mathf.Cos(x * 14f - _phase * 1.73f + w * 2.7f) * 0.45f * u * u * Mathf.Clamp01(blow - 0.35f)
                                   + Mathf.Sin(u * 13f + w * 3f + t * 0.5f) * 0.9f * (1f - _lift);
                        Vector3 along = Quaternion.AngleAxis(turn * Mathf.Rad2Deg, Vector3.up) * dir;
                        p += (along * Mathf.Sin(a) + Vector3.down * Mathf.Cos(a)) * seg;
                        _row[c] = p;
                    }
                    for (int c = 0; c <= Cols; c++)
                    {
                        // hanging, the cloth falls in folds beside the pole and not in one flat strip
                        float u = (float)c / Cols;
                        _v[r * (Cols + 1) + c] = _row[c] + (dir * (0.20f * _height * u) + side * (Mathf.Sin(u * 17f + w * 2f) * 0.05f * u)) * (1f - _lift);
                    }
                }
                _mesh.vertices = _v;
                _mesh.RecalculateNormals();
            }
        }

        /// <summary>Torn canvas off the low front edge of a shelter roof: two pieces of different width and length near its ends.</summary>
        private static void ShelterEdge(Transform root, Vector3 centre, float width, float depth, float low, Quaternion turn, Material mat, int seed)
        {
            float y = Ground(centre).y + low - 0.04f;
            Vector3 along = turn * Vector3.right, front = turn * Vector3.back;
            Vector3 edge = new Vector3(centre.x, y, centre.z) + front * (depth * 0.5f + 0.03f);
            float w1 = 1.6f + 0.3f * (seed % 3), w2 = 1.1f + 0.25f * (seed % 2);
            Piece(root, "Canvas " + seed + "a", edge - along * (width * 0.5f - 0.4f), Along(along), w1, 1.15f, 16, 12, mat, pinHoist: false);
            Piece(root, "Canvas " + seed + "b", edge + along * (width * 0.5f - 0.4f - w2), Along(along), w2, 0.8f, 12, 9, mat, pinHoist: false);
        }

        /// <summary>A turn whose x runs along <paramref name="along"/> and whose y is up.</summary>
        private static Quaternion Along(Vector3 along) => Quaternion.LookRotation(Vector3.Cross(along, Vector3.up), Vector3.up);

        /// <summary>Saltworks: tarps tied over the quay railing (LR2QuayRailing, hand rail 1.10 m) and a flag at its east end.</summary>
        private static void Quay(Scene scene, Transform root, LR2FxLibrary lib)
        {
            Transform curb = null;
            foreach (var top in scene.GetRootGameObjects())
            {
                foreach (var t in top.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Curb" && t.parent != null && t.parent.name == "Quay") { curb = t; break; }
                if (curb != null) break;
            }
            var col = curb != null ? curb.GetComponent<Collider>() : null;
            if (col == null) return;
            Bounds b = col.bounds;
            float z = b.max.z + 0.17f, xMin = b.min.x + 1.5f, xMax = b.max.x - 1.5f;
            if (xMax - xMin < 6f) return;
            float[] at = { 0.18f, 0.47f, 0.74f };
            for (int i = 0; i < at.Length; i++)
            {
                float x = Mathf.Lerp(xMin, xMax, at[i]);
                Vector3 rail = Ground(new Vector3(x, b.max.y, z - 0.3f)) + Vector3.up * 1.10f;
                rail.z = z;
                // hanging on the water side of the rail, the top edge along the rail
                var mat = i == 1 && lib.clothTarp != null ? lib.clothTarp : lib.clothCanvas;
                Piece(root, "Quay tarp " + i, rail + Vector3.forward * 0.04f, Quaternion.identity, 1.3f + 0.2f * i, 0.95f, 14, 10, mat, pinHoist: false);
            }
            Flag(root, Ground(new Vector3(xMax - 0.5f, b.max.y, z - 0.8f)), 6f, 1.6f, 1.0f, lib.clothFlag, 7);
        }

        /// <summary>
        /// One piece: a grid in its local x (0..width) and y (0..-height), uv (x/width, 1 + y/height). Pinned along its left edge
        /// (a flag's hoist) or its top edge (hanging). The material does the tears with its cut-out.
        /// </summary>
        private static void Piece(Transform root, string name, Vector3 at, Quaternion rot, float width, float height, int cols, int rows, Material mat, bool pinHoist)
        {
            s_last = null;
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(at, rot);
            var mesh = new Mesh { name = name };
            var v = new Vector3[(cols + 1) * (rows + 1)];
            var uv = new Vector2[v.Length];
            var nrm = new Vector3[v.Length];
            for (int r = 0; r <= rows; r++)
            {
                for (int c = 0; c <= cols; c++)
                {
                    int i = r * (cols + 1) + c;
                    float u = (float)c / cols, w = (float)r / rows;
                    v[i] = new Vector3(u * width, -w * height, 0f);
                    uv[i] = new Vector2(u, 1f - w);
                    nrm[i] = Vector3.back;
                }
            }
            var tri = new int[cols * rows * 6];
            int k = 0;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int a = r * (cols + 1) + c, bb = a + 1, d = a + cols + 1, e = d + 1;
                    tri[k++] = a; tri[k++] = d; tri[k++] = bb;
                    tri[k++] = bb; tri[k++] = d; tri[k++] = e;
                }
            }
            mesh.vertices = v;
            mesh.uv = uv;
            mesh.normals = nrm;
            mesh.triangles = tri;
            mesh.RecalculateTangents();
            mesh.bounds = new Bounds(new Vector3(width * 0.5f, -height * 0.5f, 0f), new Vector3(width + 4f, height + 4f, 4f));
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.sharedMaterial = mat;
            smr.localBounds = mesh.bounds;
            var cloth = go.AddComponent<Cloth>();
            cloth.useGravity = true;
            cloth.stretchingStiffness = 0.95f;
            cloth.bendingStiffness = pinHoist ? 0.05f : 0.2f;
            cloth.damping = pinHoist ? 0.05f : 0.15f;
            cloth.friction = 0.5f;
            cloth.worldVelocityScale = 0.3f;
            cloth.worldAccelerationScale = 0.6f;
            cloth.sleepThreshold = 0.05f;
            cloth.clothSolverFrequency = 120f;
            var cv = cloth.vertices;
            var co = cloth.coefficients;
            for (int i = 0; i < co.Length && i < cv.Length; i++)
            {
                bool pinned = pinHoist ? cv[i].x < 0.01f : cv[i].y > -0.01f;
                co[i].maxDistance = pinned ? 0f : 10f;
                co[i].collisionSphereDistance = 0f;
            }
            cloth.coefficients = co;
            s_cloths.Add(cloth);
            Soakable(smr, cloth, go.transform.TransformPoint(new Vector3(width * 0.5f, -height * 0.5f, 0f)));
            if (!pinHoist) s_hanging.Add(cloth);
            s_last = cloth;
        }

        private static Material PoleMaterial()
        {
            if (s_pole != null) return s_pole;
            var sh = Shader.Find("HDRP/Lit");
            if (sh == null) return null;
            s_pole = new Material(sh) { name = "LR2 cloth pole (runtime)", hideFlags = HideFlags.DontSave };
            if (s_pole.HasProperty("_BaseColor")) s_pole.SetColor("_BaseColor", new Color(0.52f, 0.53f, 0.54f));
            if (s_pole.HasProperty("_Metallic")) s_pole.SetFloat("_Metallic", 0.8f);
            if (s_pole.HasProperty("_Smoothness")) s_pole.SetFloat("_Smoothness", 0.35f);
            return s_pole;
        }

        /// <summary>The wind for every piece, every frame: along the wind zone, its strength from the weather, gusts and flutter.</summary>
        private sealed class Runner : MonoBehaviour
        {
            private float _swing;

            /// <summary>The meshes made for this map go with it.</summary>
            private void OnDestroy()
            {
                foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (r.sharedMesh != null) Destroy(r.sharedMesh);
            }

            private void Update()
            {
                float t = Time.time;
                Soak(Time.deltaTime);
                Darken();
                float wind = WindNow(t, out Vector3 dir);
                _swing = Mathf.Repeat(_swing + Time.deltaTime * 2f * Mathf.PI * (0.6f + 0.7f * wind), 200f * Mathf.PI);
                float gust = 0.55f + 0.9f * Mathf.PerlinNoise(t * 0.09f, 3.7f) * (0.75f + 0.25f * Mathf.PerlinNoise(t * 0.6f, 8.1f));
                Vector3 push = dir * ((4f + 14f * wind) * gust);
                Vector3 flutter = new Vector3(1f, 0.6f, 1f) * (2f + 10f * wind) * gust;
                for (int i = 0; i < s_cloths.Count; i++)
                {
                    var c = s_cloths[i];
                    if (c == null || Unheld(c)) continue;
                    bool near = LR2Math.NearView(c.transform.position, SleepDistance);
                    if (c.enabled != near) c.enabled = near;
                    if (!near) continue;
                    bool hanging = s_hanging.Contains(c);
                    // an even push holds hanging cloth still where it is: it swells and lets go, each piece in its own time
                    float swell = Waves ? 1f + 0.8f * Mathf.Sin(_swing + i * 1.9f) : 1f;
                    float wet = s_soakOf.TryGetValue(c, out var soaks) ? Wet * soaks.open : Wet;
                    float damping = (hanging ? 0.15f : 0.05f) + WetDamping * wet;
                    if (Mathf.Abs(c.damping - damping) > 0.005f) c.damping = damping;
                    c.externalAcceleration = (hanging ? push * (0.35f * swell) : push) * (1f - WetPush * wet);
                    c.randomAcceleration = (hanging ? flutter * 0.6f : flutter) * (1f - WetFlutter * wet);
                }
            }
        }

        /// <summary>
        /// The cloth's colour (sRGB) with its cut-out in alpha (torn below 0.5): canvas weave, fading at the top, grime toward the
        /// bottom, a ragged free edge and a few holes. <paramref name="kind"/>: range flag (red, frayed fly end), olive canvas,
        /// blue tarp (a coarser weave), sheet (off-white).
        /// </summary>
        public static Color32[] ClothPixels(int size, Kind kind, uint seed)
        {
            Color baseC = kind == Kind.RangeFlag ? new Color(0.55f, 0.07f, 0.05f)
                        : kind == Kind.OliveCanvas ? new Color(0.29f, 0.30f, 0.21f)
                        : kind == Kind.BlueTarp ? new Color(0.15f, 0.28f, 0.46f)
                        : new Color(0.64f, 0.61f, 0.54f);
            Color grime = new Color(0.16f, 0.14f, 0.11f);
            float weave = kind == Kind.BlueTarp ? 0.09f : 0.05f, period = kind == Kind.BlueTarp ? 6f : 3.5f;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;   // v = 1 at the pinned top edge (hanging) or along the hoist (flags use u = 0)
                    float wv = 1f + weave * (Mathf.Sin(x * Mathf.PI * 2f / period) * Mathf.Sin(y * Mathf.PI * 2f / period));
                    float g1 = Noise(u * 6f, v * 6f, seed), g2 = Noise(u * 17f, v * 17f, seed + 1u), g3 = Noise(u * 40f, v * 40f, seed + 2u);
                    // the free edge: the bottom of a hanging piece, the fly end of a flag
                    float free = kind == Kind.RangeFlag ? u : 1f - v;
                    float rag = 0.86f + 0.07f * g1 + 0.05f * g3 - (kind == Kind.RangeFlag ? 0.02f : 0.04f) * Mathf.Sin(u * 23f + seed);
                    float torn = free > rag ? 0f : 1f;
                    // a few holes, frayed, mostly in the lower half where the cloth flaps most (hud62: holes everywhere read as a pattern of dots)
                    float hole = Smooth(0.80f, 0.83f, 0.7f * g2 + 0.3f * g1) * Smooth(0.4f, 0.7f, free);
                    // frayed threads along the free edge: thin gaps
                    float fray = free > rag - 0.04f && Mathf.Sin(u * size * 0.9f + 3f * g3) > 0.55f ? 1f : 0f;
                    float alpha = torn * (1f - hole) * (1f - fray);
                    float fade = kind == Kind.RangeFlag ? 0.25f * (1f - u) + 0.1f * g1 : 0.18f * v;
                    float dirt = Mathf.Clamp01(0.55f * Smooth(0.45f, 0.95f, free) * (0.6f + 0.4f * g1) + 0.25f * Smooth(0.6f, 0.85f, g2));
                    Color c = baseC * wv;
                    c = Color.Lerp(c, new Color(0.72f, 0.70f, 0.64f), fade * 0.35f);
                    c = Color.Lerp(c, grime, dirt * 0.6f);
                    c *= 0.9f + 0.1f * g3;
                    px[y * size + x] = new Color32(To8(c.r), To8(c.g), To8(c.b), To8(alpha));
                }
            }
            return px;
        }

        private static byte To8(float f) => (byte)Mathf.Clamp(Mathf.RoundToInt(f * 255f), 0, 255);

        private static float Smooth(float from, float to, float x)
        {
            float t = Mathf.Clamp01((x - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        private static float Noise(float x, float y, uint seed)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float V(int a, int b)
            {
                uint h = (uint)(a + 4096) * 73856093u ^ (uint)(b + 4096) * 19349663u ^ seed * 83492791u;
                h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu; h ^= h >> 16;
                return (h & 0xffffff) / 16777215f;
            }
            return Mathf.Lerp(Mathf.Lerp(V(ix, iy), V(ix + 1, iy), fx), Mathf.Lerp(V(ix, iy + 1), V(ix + 1, iy + 1), fx), fy);
        }
    }
}
