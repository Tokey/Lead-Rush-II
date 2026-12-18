using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B317 (user 12-18 06:42: "add some landssape too all the maps, mountains, trees fields, ocan nearby city.. wor whatever... do
    /// research on what woeudl suit best... so that the maps feel more real... like a place"): what lies around each map, built
    /// when the map loads, outside the play space only.
    /// <para>The maps' fog is thick near the ground (a mean free path of about 70 m) and ends at about 10 m height, so what stands
    /// far away must be tall to be seen: hills and mountains, tall buildings, cooling towers, pylons. Low things (fields, a far
    /// sea) only show as the colour of the haze, as they would. Per map (research in specs/B317.md):</para>
    /// Saltworks: the sea to the north out to the horizon, a headland with a lighthouse, dry hills inland, a port town east.
    /// Foundry: a power line on pylons leading to two cooling towers, a town in the haze, a forest edge, a range of hills.
    /// Deadsector: more of the broken city in rings, lower and hazier further out, hills beyond.
    /// Test Range: a forest edge, low hills and a far mountain range.
    /// <para>No colliders, no navigation, no shadows from far parts; a fixed seed per map (no UnityEngine.Random). Live play only;
    /// <c>-lr2Vista</c> in scripted runs, <c>-lr2NoVista</c> off.</para>
    /// </summary>
    public static class LR2Vista
    {
        // off from hud35 to hud48 (user 12-18 07:05: "the new bulld has a lot of graphical gliteches. fix."), on in hud49, off again
        // since hud50 (user 12-18 12:02: "The bg looks like a joke. This has to look real damn. This looks like a cartoon."): the sky
        // photo's own land replaces it (B323, LR2SkyCatalog.LandWanted). Only with -lr2Vista.
        public static bool Enabled => LR2RunFlags.HasFlag("-lr2Vista") && !LR2RunFlags.HasFlag("-lr2NoVista");
        public static string Last { get; private set; } = "";

        private static readonly Dictionary<Color, Material> s_mats = new Dictionary<Color, Material>();
        private static System.Random s_rnd;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            s_mats.Clear();
            Last = "";
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!Enabled) return;
            try
            {
                switch (scene.name)
                {
                    case "LR2_Saltworks": Build(scene, Saltworks); break;
                    case "LR2_Foundry": Build(scene, Foundry); break;
                    case "LR2_Deadsector": Build(scene, Deadsector); break;
                    case "LR2_TestRange": Build(scene, TestRange); break;
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[LR2] B317 vista failed: " + e.Message); }
        }

        private static void Build(Scene scene, System.Action<Transform> what)
        {
            var root = new GameObject("[LR2 Vista]");
            SceneManager.MoveGameObjectToScene(root, scene);
            s_rnd = new System.Random(scene.name.Length * 7919 + scene.name[4] * 31);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            what(root.transform);
            Pull(root.transform);
            bool haze = AddHaze(root, scene);
            int parts = root.GetComponentsInChildren<MeshRenderer>().Length;
            Last = $"{scene.name}: {parts} parts in {sw.Elapsed.TotalMilliseconds:F0} ms{(haze ? ", haze" : "")}";
            Debug.Log("[LR2] B317 vista " + Last);
        }

        /// <summary>
        /// hud47: Test Range has its fog off (the map builder enables fog only on maps with rain), so nothing far away got any
        /// haze: the forest edge on the side away from the sun was a black band at 16 of 255 against a sky at 140, whatever its
        /// colour or light probes. On a map whose fog is off, the landscape brings a thin haze of its own: a global volume with
        /// only the fog in it, a mean free path of 900 m (7 percent at 60 m, 24 at 250 m, 49 at 600 m), coloured by the sky,
        /// thinning out above 80 m. A map with fog keeps its own.
        /// </summary>
        private static bool AddHaze(GameObject root, Scene scene)
        {
            foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                if (v == null || v.gameObject.scene != scene || !v.isGlobal || v.sharedProfile == null) continue;
                if (v.sharedProfile.TryGet<Fog>(out var f) && f.active && f.enabled.overrideState && f.enabled.value) return false;
            }
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "LR2 Vista haze";
            profile.hideFlags = HideFlags.DontSave;
            var fog = profile.Add<Fog>(false);
            fog.enabled.Override(true);
            fog.meanFreePath.Override(900f);
            fog.baseHeight.Override(0f);
            fog.maximumHeight.Override(80f);
            fog.enableVolumetricFog.Override(false);
            fog.maxFogDistance.Override(6000f);
            var vol = root.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 5f;
            vol.sharedProfile = profile;
            return true;
        }

        // ------------------------------------------------------------------------------------------------------------ maps

        private static void Saltworks(Transform root)
        {
            // the sea: north of the quay (z > 25) out to the horizon; the map's own water plane ends 175 m out
            Material water = null;
            var w = GameObject.Find("Water");
            if (w != null && w.TryGetComponent<Renderer>(out var wr)) water = wr.sharedMaterial;
            // from where the map's water ends (z 175) to just inside the far clip, 0.4 m under the map's water where they overlap
            Plane(root, "Sea", new Vector3(0f, -1.72f, 560f), new Vector2(1900f, 780f), water ?? Mat(new Color(0.03f, 0.07f, 0.08f), 0.95f));
            // a headland to the north-east with a lighthouse on it, and a low far coast to the north-west
            Range(root, "Headland", 2200f, 2600f, 40f, 95f, 20f, 62f, new Color(0.30f, 0.30f, 0.26f), 1);
            Range(root, "FarCoast", 5200f, 5800f, 30f, 70f, -70f, -25f, new Color(0.36f, 0.38f, 0.40f), 2);
            Lighthouse(root, Polar(2150f, 42f) + Vector3.down * 2f);   // on the shore at the foot of the headland
            // inland: dry hills to the south, east and west, a higher range far south
            Range(root, "Hills", 380f, 620f, 18f, 55f, 100f, 260f, new Color(0.42f, 0.38f, 0.28f), 3);
            Range(root, "Range", 2600f, 3400f, 160f, 420f, 110f, 250f, new Color(0.40f, 0.42f, 0.44f), 4);
            // a port town along the coast to the east
            Town(root, "PortTown", 650f, 1200f, 70f, 100f, 70, 7f, 26f, new Color(0.62f, 0.58f, 0.52f), false);
            Cranes(root, 900f, 1100f, 60f, 75f, 4);
        }

        private static void Foundry(Transform root)
        {
            Range(root, "Hills", 420f, 700f, 20f, 70f, 0f, 360f, new Color(0.30f, 0.34f, 0.24f), 11, gaps: true);
            Range(root, "Range", 2400f, 3200f, 180f, 520f, 150f, 330f, new Color(0.38f, 0.41f, 0.45f), 12);
            Forest(root, "TreeLine", 230f, 300f, -40f, 120f, 16f, 24f, 13);
            Town(root, "Town", 700f, 1300f, 200f, 250f, 60, 8f, 34f, new Color(0.56f, 0.55f, 0.52f), false);
            var a = Polar(1300f, 300f); var b = Polar(1420f, 312f);
            CoolingTower(root, a, 115f); CoolingTower(root, b, 105f);
            PowerLine(root, Polar(60f, 300f), a + (Polar(1f, 210f) - Vector3.zero) * 80f, 300f);
        }

        private static void Deadsector(Transform root)
        {
            Town(root, "CityNear", 160f, 420f, 0f, 360f, 150, 10f, 48f, new Color(0.44f, 0.43f, 0.42f), true);
            Town(root, "CityFar", 420f, 1100f, 0f, 360f, 160, 14f, 80f, new Color(0.50f, 0.50f, 0.51f), true);
            Range(root, "Hills", 2600f, 3400f, 120f, 380f, 20f, 200f, new Color(0.40f, 0.42f, 0.45f), 21);
        }

        private static void TestRange(Transform root)
        {
            Forest(root, "TreeLine", 180f, 260f, 0f, 360f, 15f, 26f, 31);
            Range(root, "Hills", 450f, 750f, 25f, 80f, 0f, 360f, new Color(0.30f, 0.35f, 0.24f), 32, gaps: true);
            Range(root, "Mountains", 3000f, 4000f, 300f, 800f, 200f, 340f, new Color(0.40f, 0.43f, 0.48f), 33);
        }

        // ------------------------------------------------------------------------------------------------------------ pull in

        private const float Knee = 600f, Reach = 940f;   // the player camera's far clip is 1000 m

        /// <summary>
        /// The far clip of the player's camera is 1000 m, so what was laid out further away is pulled in: every corner beyond
        /// <see cref="Knee"/> moves toward the middle of the map, and up or down by the same share, so from the middle it covers
        /// the same angle as before (a mountain at 3 km is drawn about 0.3 times as large at 900 m). The sea is left as it is.
        /// Normals are made again afterwards and any that came out empty point up, so no corner reaches the lighting without one.
        /// </summary>
        private static void Pull(Transform root)
        {
            var mfs = root.GetComponentsInChildren<MeshFilter>();
            foreach (var mf in mfs)
            {
                var m = mf.sharedMesh;
                if (m == null) continue;
                var tr = mf.transform;
                var v = m.vertices;
                bool moved = false;
                if (mf.name != "Sea")
                    for (int i = 0; i < v.Length; i++)
                    {
                        Vector3 w = tr.TransformPoint(v[i]);
                        float r = Mathf.Sqrt(w.x * w.x + w.z * w.z);
                        if (r <= Knee) continue;
                        float s = (Knee + (Reach - Knee) * (1f - Mathf.Exp(-(r - Knee) / 1200f))) / r;
                        v[i] = tr.InverseTransformPoint(new Vector3(w.x * s, w.y * s, w.z * s));
                        moved = true;
                    }
                if (moved) { m.vertices = v; m.RecalculateNormals(); }
                var nr = m.normals;
                bool bad = false;
                for (int i = 0; i < nr.Length; i++)
                    if (!(nr[i].sqrMagnitude > 0.25f)) { nr[i] = Vector3.up; bad = true; }
                if (bad) m.normals = nr;
                m.RecalculateBounds();
            }
        }

        // ------------------------------------------------------------------------------------------------------------ parts

        private static float F(float a, float b) => a + (b - a) * (float)s_rnd.NextDouble();
        private static Vector3 Polar(float r, float deg) => new Vector3(Mathf.Sin(deg * Mathf.Deg2Rad) * r, 0f, Mathf.Cos(deg * Mathf.Deg2Rad) * r);

        private static Material Mat(Color c, float smooth = 0.12f)
        {
            if (s_mats.TryGetValue(c, out var m) && m != null) return m;
            var sh = Shader.Find("HDRP/Lit");
            if (sh == null) return null;
            m = new Material(sh) { name = "M_LR2_Vista", hideFlags = HideFlags.DontSave };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            m.enableInstancing = true;
            s_mats[c] = m;
            return m;
        }

        private static GameObject Put(Transform root, string name, Mesh mesh, Material mat, bool shadows = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = shadows;
            // (hud47 tried light probes and a part that is not static: the side away from the sun stayed at 16 of 255; see AddHaze)
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            go.isStatic = true;
            return go;
        }

        private static void Plane(Transform root, string name, Vector3 centre, Vector2 size, Material mat)
        {
            var m = new Mesh { name = name };
            float hx = size.x * 0.5f, hz = size.y * 0.5f;
            m.vertices = new[] { new Vector3(-hx, 0, -hz), new Vector3(hx, 0, -hz), new Vector3(-hx, 0, hz), new Vector3(hx, 0, hz) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(size.x / 40f, 0), new Vector2(0, size.y / 40f), new Vector2(size.x / 40f, size.y / 40f) };
            m.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            Put(root, name, m, mat).transform.localPosition = centre;
        }

        /// <summary>
        /// A ridge between two radii over an arc of the compass (degrees from north, clockwise), its crest made of a few octaves of
        /// noise; the ends of the arc and, with <paramref name="gaps"/>, some stretches inside it fall to the ground, so it never
        /// closes into a bowl. Front foot, crest and back foot, the crest nearer the back.
        /// </summary>
        private static void Range(Transform root, string name, float rFront, float rBack, float hMin, float hMax, float from, float to,
            Color colour, int seed, bool gaps = false)
        {
            float span = to - from;
            int n = Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(span) / 360f * 320f), 24, 320);
            float o = seed * 13.7f;
            var v = new List<Vector3>(); var t = new List<int>();
            bool full = Mathf.Abs(span) >= 359f;
            float Height(float u)
            {
                float gap = gaps ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Mathf.PerlinNoise(o + 50f + u * 4f, 3.3f) - 0.32f) * 4f)) : 1f;
                float ridge = 0f, amp = 1f, freq = Mathf.Max(3f, Mathf.Abs(span) / 18f), sum = 0f;
                for (int k = 0; k < 4; k++)
                {
                    float p = Mathf.PerlinNoise(o + 50f + u * freq, 7.1f * k + o);
                    ridge += (1f - Mathf.Abs(p * 2f - 1f)) * amp;     // ridged: sharper crests
                    sum += amp; amp *= 0.5f; freq *= 2.1f;
                }
                ridge /= sum;
                return Mathf.Lerp(hMin, hMax, ridge * ridge) * gap;
            }
            float Front(float u) => rFront * (1f + (Mathf.PerlinNoise(o + 50f + u * 9f, 1.7f) - 0.5f) * 0.12f);
            for (int i = 0; i <= n; i++)
            {
                float u = i / (float)n, deg = from + span * u;
                float ends = full ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(u, 1f - u) * 6f));
                // a full circle meets itself at north: blend toward the values one turn back, so the last column is the first
                float h = (full ? Mathf.Lerp(Height(u), Height(u - 1f), u) : Height(u)) * ends;
                float rf = full ? Mathf.Lerp(Front(u), Front(u - 1f), u) : Front(u);
                float rc = Mathf.Lerp(rf, rBack, 0.62f);
                Vector3 dir = Polar(1f, deg);
                v.Add(dir * rf + Vector3.down * 6f);
                v.Add(dir * rc + Vector3.up * h);
                v.Add(dir * rBack + Vector3.down * 6f);
                if (i == 0) continue;
                int a = (i - 1) * 3, b = i * 3;
                t.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1, a + 1, a + 2, b + 1, b + 1, a + 2, b + 2 });
            }
            if (span < 0f) for (int i = 0; i < t.Count; i += 3) { int x = t[i]; t[i] = t[i + 1]; t[i + 1] = x; }
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            Put(root, name, m, Mat(colour, 0.08f));
        }

        /// <summary>A forest edge: two staggered bands of crowns (a ribbon with a bumpy top, seen from inside the map).</summary>
        private static void Forest(Transform root, string name, float r0, float r1, float from, float to, float hMin, float hMax, int seed)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            float o = seed * 5.3f, span = to - from;
            for (int band = 0; band < 3; band++)
            {
                float r = Mathf.Lerp(r0, r1, band / 2f);
                // hud47: a point every 1.75 m and a crown every 7 points (12 m); at 3.5 m and |sin| the crowns were sharp teeth
                int n = Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(span) / 360f * 2f * Mathf.PI * r / 1.75f), 32, 4800);
                int start = v.Count;
                for (int i = 0; i <= n; i++)
                {
                    float u = i / (float)n, deg = from + span * u;
                    bool full = Mathf.Abs(span) >= 359f;
                    // hud48: one wave gave the same arch every 12 m (a scalloped fence); two waves of other lengths and a noise that
                    // changes every few crowns give crowns of different width and height
                    float Crown(float x) => Mathf.Sqrt(Mathf.Abs(Mathf.Sin(x * n * 0.45f + band))) * (0.12f + 0.30f * Mathf.PerlinNoise(o + x * n * 0.09f, band + 3f))
                        + Mathf.Sqrt(Mathf.Abs(Mathf.Sin(x * n * 0.29f + 1.7f + band))) * 0.18f + Mathf.PerlinNoise(o + 50f + x * 40f, band) * 0.40f;
                    float Wobble(float x) => (Mathf.PerlinNoise(o + 50f + x * 25f, 9f + band) - 0.5f) * 30f;
                    float crown = full ? Mathf.Lerp(Crown(u), Crown(u - 1f), u) : Crown(u);
                    float h = Mathf.Lerp(hMin, hMax, crown) * (full ? 1f : Mathf.Clamp01(Mathf.Min(u, 1f - u) * 12f));
                    Vector3 p = Polar(r + (full ? Mathf.Lerp(Wobble(u), Wobble(u - 1f), u) : Wobble(u)), deg);
                    v.Add(p + Vector3.down * 2f);
                    v.Add(p + Vector3.up * h);
                    if (i == 0) continue;
                    int a = start + (i - 1) * 2, b = start + i * 2;
                    // one face, toward the middle of the map (the player is always inside): two faces on the same corners gave the
                    // corners no normal, and HDRP drew black flicker from it (user 12-18 07:05: "a lot of graphical gliteches")
                    if (span >= 0f) t.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 }); else t.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 });
                }
            }
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            // hud45 pictures: at 0.10/0.15/0.08 the side away from the sun, lit by the sky alone, was a flat black band on Test Range
            // and Foundry. Like the hills and ranges, the colour is given with the haze of a few hundred metres already in it.
            Put(root, name, m, Mat(new Color(0.17f, 0.22f, 0.15f), 0.05f));
        }

        private static void AddBox(List<Vector3> v, List<int> t, Vector3 c, Vector3 s, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            int b = v.Count;
            for (int i = 0; i < 8; i++)
                v.Add(c + q * Vector3.Scale(s * 0.5f, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
            int[] f = { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };
            foreach (int k in f) t.Add(b + k);
        }

        private static Mesh Flat(string name, List<Vector3> v, List<int> t)
        {
            // flat-shaded: every triangle its own corners, so the boxes keep hard edges
            var fv = new List<Vector3>(t.Count); var ft = new List<int>(t.Count);
            for (int i = 0; i < t.Count; i++) { fv.Add(v[t[i]]); ft.Add(i); }
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(fv); m.SetTriangles(ft, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        /// <summary>Blocks of a town over an arc: low in front, taller behind, in rows along streets; broken tops in a ruined city.</summary>
        private static void Town(Transform root, string name, float r0, float r1, float from, float to, int count, float hMin, float hMax, Color colour, bool ruined)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i < count; i++)
            {
                float r = Mathf.Lerp(r0, r1, Mathf.Pow(F(0f, 1f), 0.8f));
                float deg = F(from, to);
                float depthShare = (r - r0) / Mathf.Max(1f, r1 - r0);
                float h = Mathf.Lerp(hMin, hMax, Mathf.Pow(F(0f, 1f), 2.2f)) * Mathf.Lerp(0.7f, 1.15f, depthShare);
                Vector3 c = Polar(r, deg);
                float yaw = Mathf.Round(deg / 90f) * 90f + F(-6f, 6f);
                var size = new Vector3(F(14f, 34f), h, F(12f, 28f));
                AddBox(v, t, c + Vector3.up * (h * 0.5f - 3f), size, yaw);
                if (ruined && F(0f, 1f) < 0.5f)   // a broken upper floor, tilted
                    AddBox(v, t, c + Vector3.up * (h + 2f) + Polar(F(2f, 6f), F(0f, 360f)), new Vector3(size.x * F(0.4f, 0.7f), 4f, size.z * F(0.4f, 0.7f)), yaw + F(-15f, 15f));
                else if (F(0f, 1f) < 0.25f)       // a roof block, a water tank, a stair head
                    AddBox(v, t, c + Vector3.up * (h + 1.5f), new Vector3(F(3f, 7f), 3f, F(3f, 7f)), yaw);
            }
            Put(root, name, Flat(name, v, t), Mat(colour, 0.15f));
        }

        private static void Cranes(Transform root, float r0, float r1, float from, float to, int count)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i < count; i++)
            {
                Vector3 c = Polar(F(r0, r1), F(from, to));
                float yaw = F(0f, 360f), h = F(38f, 52f);
                AddBox(v, t, c + Vector3.up * (h * 0.5f), new Vector3(3f, h, 3f), yaw);
                AddBox(v, t, c + Vector3.up * h + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 14f, new Vector3(2f, 2.5f, 46f), yaw);
            }
            Put(root, "Cranes", Flat("Cranes", v, t), Mat(new Color(0.55f, 0.30f, 0.12f), 0.2f));
        }

        private static void Lathe(List<Vector3> v, List<int> t, Vector3 at, float[] radii, float[] heights, int sides)
        {
            int b = v.Count;
            for (int k = 0; k < radii.Length; k++)
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    v.Add(at + new Vector3(Mathf.Cos(a) * radii[k], heights[k], Mathf.Sin(a) * radii[k]));
                }
            for (int k = 0; k + 1 < radii.Length; k++)
                for (int s = 0; s < sides; s++)
                {
                    int a0 = b + k * (sides + 1) + s, a1 = a0 + 1, c0 = a0 + sides + 1, c1 = c0 + 1;
                    t.AddRange(new[] { a0, c0, a1, a1, c0, c1 });
                }
        }

        private static void CoolingTower(Transform root, Vector3 at, float h)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            // a hyperboloid: wide foot, waist at about four fifths up, a little flare at the lip
            float[] r = { 0.40f, 0.33f, 0.27f, 0.24f, 0.235f, 0.25f }, y = { 0f, 0.25f, 0.5f, 0.72f, 0.84f, 1f };
            for (int i = 0; i < r.Length; i++) { r[i] *= h; y[i] = y[i] * h - 4f; }
            Lathe(v, t, at, r, y, 40);
            var m = new Mesh { name = "CoolingTower", indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            var mat = Mat(new Color(0.62f, 0.60f, 0.56f), 0.1f);
            Put(root, "CoolingTower", m, mat);
            // the inside, seen over the lip from the hills: a second, flipped skin
            var inner = Object.Instantiate(m); var tri = inner.triangles;
            for (int i = 0; i < tri.Length; i += 3) { int x = tri[i]; tri[i] = tri[i + 1]; tri[i + 1] = x; }
            inner.triangles = tri; inner.RecalculateNormals();
            Put(root, "CoolingTowerInside", inner, Mat(new Color(0.30f, 0.29f, 0.27f), 0.1f));
        }

        private static void Lighthouse(Transform root, Vector3 at)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            Lathe(v, t, at, new[] { 4.5f, 3.2f }, new[] { 0f, 30f }, 20);
            var m = new Mesh { name = "Lighthouse" }; m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            Put(root, "Lighthouse", m, Mat(new Color(0.85f, 0.84f, 0.80f), 0.3f));
            var v2 = new List<Vector3>(); var t2 = new List<int>();
            Lathe(v2, t2, at, new[] { 3.6f, 3.5f }, new[] { 18f, 24f }, 20);
            Lathe(v2, t2, at, new[] { 3.3f, 3.3f, 2.2f }, new[] { 30f, 34f, 36.5f }, 20);
            var m2 = new Mesh { name = "LighthouseRed" }; m2.SetVertices(v2); m2.SetTriangles(t2, 0); m2.RecalculateNormals(); m2.RecalculateBounds();
            Put(root, "LighthouseRed", m2, Mat(new Color(0.55f, 0.08f, 0.06f), 0.3f));
        }

        /// <summary>Lattice pylons every <paramref name="every"/> metres from a to b, three sagging wires between them.</summary>
        private static void PowerLine(Transform root, Vector3 a, Vector3 b, float every)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            Vector3 d = b - a; d.y = 0f;
            int n = Mathf.Max(2, Mathf.CeilToInt(d.magnitude / every));
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            var q = Quaternion.Euler(0f, yaw, 0f);
            const float H = 36f;
            var tops = new List<Vector3[]>();
            for (int i = 1; i <= n; i++)
            {
                Vector3 c = a + d * (i / (float)n);
                for (int k = 0; k < 4; k++)           // four legs leaning in
                {
                    Vector3 foot = c + q * new Vector3((k & 1) == 0 ? -3.5f : 3.5f, 0f, (k & 2) == 0 ? -3.5f : 3.5f);
                    Vector3 top = c + q * new Vector3((k & 1) == 0 ? -0.9f : 0.9f, H, (k & 2) == 0 ? -0.9f : 0.9f);
                    Vector3 mid = (foot + top) * 0.5f, along = top - foot;
                    var rot = Quaternion.LookRotation(along.normalized, Vector3.up) ;
                    int b0 = v.Count;
                    AddBox(v, t, Vector3.zero, new Vector3(0.45f, 0.45f, along.magnitude), 0f);
                    for (int j = b0; j < v.Count; j++) v[j] = mid + rot * v[j];
                }
                for (int arm = 0; arm < 3; arm++)     // cross arms
                    AddBox(v, t, c + Vector3.up * (H * (0.62f + arm * 0.14f)), new Vector3(arm == 2 ? 10f : 16f, 0.7f, 1.2f), yaw);
                tops.Add(new[] { c + q * new Vector3(-7.6f, H * 0.62f - 2f, 0f), c + q * new Vector3(7.6f, H * 0.62f - 2f, 0f), c + q * new Vector3(0f, H * 0.90f - 2f, 0f) });
            }
            Put(root, "Pylons", Flat("Pylons", v, t), Mat(new Color(0.36f, 0.37f, 0.38f), 0.3f));
            // wires: thin boxes along a sag, 0.12 m thick so they stay a line at a few hundred metres
            var wv = new List<Vector3>(); var wt = new List<int>();
            for (int i = 0; i + 1 < tops.Count; i++)
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p0 = tops[i][k], p1 = tops[i + 1][k];
                    const int seg = 8;
                    for (int s = 0; s < seg; s++)
                    {
                        float u0 = s / (float)seg, u1 = (s + 1) / (float)seg;
                        Vector3 x0 = Vector3.Lerp(p0, p1, u0) + Vector3.down * (4f * 6f * u0 * (1f - u0));
                        Vector3 x1 = Vector3.Lerp(p0, p1, u1) + Vector3.down * (4f * 6f * u1 * (1f - u1));
                        Vector3 mid = (x0 + x1) * 0.5f, along = x1 - x0;
                        int b0 = wv.Count;
                        AddBox(wv, wt, Vector3.zero, new Vector3(0.12f, 0.12f, along.magnitude), 0f);
                        var rot = Quaternion.LookRotation(along.normalized, Vector3.up);
                        for (int j = b0; j < wv.Count; j++) wv[j] = mid + rot * wv[j];
                    }
                }
            Put(root, "Wires", Flat("Wires", wv, wt), Mat(new Color(0.08f, 0.08f, 0.08f), 0.3f));
        }
    }
}
