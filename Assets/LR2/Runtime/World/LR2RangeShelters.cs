using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B306 (user 12-18: "have the testrange have some shelter too so that the new rain effects are enjoyed there too."): three
    /// roofs of corrugated steel on thin posts in TestRange. One over each team's spawn line (between the baffles and the outer
    /// wall) and a lean-to against the east wall, each with a warm lamp under it. The roofs have colliders, so the rain stops on
    /// them, it drums on them, and the ground under them stays dry. Made at runtime in live play only: the map file, its
    /// fingerprint and every automated run (the bench, the QA sight lines on the middle lane) stay as they were. The posts cut the
    /// bots' floor (<see cref="UnityEngine.AI.NavMeshObstacle"/>). Off: <c>-lr2NoShelters</c>; automated runs only with
    /// <c>-lr2Shelters</c>.
    /// </summary>
    public static class LR2RangeShelters
    {
        private const string Scene = "LR2_TestRange";
        public static int Count { get; private set; }
        private static Material s_roof, s_post, s_bulb;
        private static Mesh s_sheet;
        // 12-26, realism: the roof is a sheet with its waves in a texture (the modelled ones drew rings of moire), rusty, with
        // rafters under it; the posts are steel tube on a base plate with bolts and a gusset. -lr2NoShelterSteel: as before.
        private static Mesh s_flat, s_postMesh;
        private static Material s_sheetSteel, s_tube;
        private static Texture2D s_sheetLook, s_sheetBumps, s_tubeLook;
        private static bool Steel => !LR2RunFlags.HasFlag("-lr2NoShelterSteel");

        private static bool Enabled => NetWorld.On || !LR2RunFlags.HasFlag("-lr2NoShelters") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Shelters"));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            Count = 0;
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != Scene || !Enabled) return;
            try { BuildAll(scene); }
            catch (System.Exception e) { Debug.LogWarning("[LR2] B306 range shelters failed: " + e.Message); }
        }

        private static void BuildAll(Scene scene)
        {
            Count = 0;      // of this load of the map
            var root = new GameObject("[LR2 Range Shelters]");
            SceneManager.MoveGameObjectToScene(root, scene);
            // centre, size along x and z, height of the low and the high edge (the high edge is on the side of +z, or of the wall)
            Build(root.transform, new Vector3(0f, 0f, -26.6f), 13f, 6.6f, 3.1f, 3.6f, Quaternion.Euler(0f, 180f, 0f));   // high edge (local +z) to the wall
            Build(root.transform, new Vector3(0f, 0f, 26.6f), 13f, 6.6f, 3.1f, 3.6f, Quaternion.identity);
            Build(root.transform, new Vector3(27.2f, 0f, 0f), 9f, 5.6f, 2.9f, 3.5f, Quaternion.Euler(0f, 90f, 0f));
            Debug.Log($"[LR2] B306 range shelters: {Count} roofs in {Scene}");
        }

        /// <summary>One roof: <paramref name="width"/> along its x, <paramref name="depth"/> along its z; it falls from the back
        /// (its +z side, against the wall) to the front.</summary>
        private static void Build(Transform root, Vector3 centre, float width, float depth, float low, float high, Quaternion turn)
        {
            EnsureAssets();
            var go = new GameObject("Shelter " + (Count + 1));
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(centre, turn);
            int layer = LR2Layers.Obstacle;
            go.layer = layer;

            // the sheet: corrugated, tilted so the rain runs off to the front
            float tilt = Mathf.Atan2(high - low, depth) * Mathf.Rad2Deg;
            var sheet = new GameObject("Roof");
            sheet.layer = layer;
            sheet.transform.SetParent(go.transform, false);
            sheet.transform.localPosition = new Vector3(0f, (low + high) * 0.5f, 0f);
            sheet.transform.localRotation = Quaternion.Euler(-tilt, 0f, 0f);
            float slope = Mathf.Sqrt(depth * depth + (high - low) * (high - low));
            sheet.transform.localScale = new Vector3(width, 1f, slope);
            sheet.AddComponent<MeshFilter>().sharedMesh = Steel ? s_flat : s_sheet;
            var mr = sheet.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Steel ? s_sheetSteel : s_roof;
            if (Steel)
            {
                // three rafters across the posts and two along the front and back
                Quaternion slant = Quaternion.Euler(-tilt, 0f, 0f);
                var mid = new Vector3(0f, (low + high) * 0.5f, 0f);
                for (int i = 0; i < 5; i++)
                    Beam(go.transform, mid + slant * new Vector3((i / 4f - 0.5f) * (width - 0.5f), -0.07f, 0f), new Vector3(0.06f, 0.1f, slope - 0.15f), slant);
                for (int i = -1; i <= 1; i += 2)
                    Beam(go.transform, mid + slant * new Vector3(0f, -0.16f, i * (slope * 0.5f - 0.3f)), new Vector3(width - 0.3f, 0.08f, 0.06f), slant);
            }
            var box = sheet.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, 0.06f, 1f);

            // posts: four at the front and four at the back, a little in from the edges
            int across = width > 10f ? 4 : 3;
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < across; i++)
                {
                    float x = Mathf.Lerp(-width * 0.5f + 0.35f, width * 0.5f - 0.35f, i / (float)(across - 1));
                    float z = row == 0 ? -depth * 0.5f + 0.3f : depth * 0.5f - 0.3f;
                    float h = row == 0 ? low + (high - low) * 0.3f / depth : high - (high - low) * 0.3f / depth;
                    var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    post.name = "Post";
                    post.layer = layer;
                    post.transform.SetParent(go.transform, false);
                    post.transform.localPosition = new Vector3(x, h * 0.5f, z);
                    post.transform.localScale = new Vector3(0.1f, h, 0.1f);
                    post.GetComponent<MeshRenderer>().sharedMaterial = s_post;
                    if (Steel)
                    {
                        // the cube stays as the collider; what is seen is a tube on a plate
                        post.GetComponent<MeshRenderer>().enabled = false;
                        var drawn = new GameObject("Post drawn") { layer = layer };
                        drawn.transform.SetParent(go.transform, false);
                        drawn.transform.localPosition = new Vector3(x, 0f, z);
                        drawn.AddComponent<MeshFilter>().sharedMesh = PostMesh();
                        drawn.AddComponent<MeshRenderer>().sharedMaterial = s_tube;
                        drawn.transform.localScale = new Vector3(1f, h / PostHigh, 1f);
                    }
                    var ob = post.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                    ob.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
                    ob.size = Vector3.one;
                    ob.carving = true;
                    ob.carveOnlyStationary = true;
                }

            // a warm lamp under the middle of the roof, no shadows (cost). 12-19 (user: "there are floating lights"): the bulb hung
            // half a metre under the sheet with nothing above it; now it hangs on a cord from a plate on the underside of the roof
            const float lampZ = 0.4f;
            float roofAt = (low + high) * 0.5f + lampZ * (high - low) / depth - 0.035f;   // underside of the sheet over the lamp
            float bulbY = roofAt - 0.5f;
            var lamp = new GameObject("Shelter Lamp");
            lamp.transform.SetParent(go.transform, false);
            lamp.transform.localPosition = new Vector3(0f, bulbY, lampZ);
            void Hang(string partName, PrimitiveType shape, Vector3 at, Vector3 size)
            {
                var part = GameObject.CreatePrimitive(shape);
                part.name = partName;
                Object.Destroy(part.GetComponent<Collider>());
                part.transform.SetParent(go.transform, false);
                part.transform.localPosition = at;
                part.transform.localScale = size;
                part.GetComponent<MeshRenderer>().sharedMaterial = s_post;
            }
            float cordFrom = bulbY + 0.075f;
            Hang("Ceiling Plate", PrimitiveType.Cylinder, new Vector3(0f, roofAt - 0.008f, lampZ), new Vector3(0.09f, 0.008f, 0.09f));
            Hang("Cord", PrimitiveType.Cube, new Vector3(0f, (cordFrom + roofAt) * 0.5f, lampZ), new Vector3(0.012f, roofAt - cordFrom, 0.012f));
            Hang("Socket", PrimitiveType.Cylinder, new Vector3(0f, bulbY + 0.058f, lampZ), new Vector3(0.042f, 0.022f, 0.042f));
            var light = lamp.AddComponent<Light>();
            light.type = LightType.Point;
            light.shadows = LightShadows.None;
            var hd = lamp.AddComponent<HDAdditionalLightData>();
            light.useColorTemperature = true;
            light.colorTemperature = 2900f;
            light.color = Color.white;
            light.range = 9f;
            light.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
            light.intensity = 1400f;
            var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bulb.name = "Bulb";
            Object.Destroy(bulb.GetComponent<Collider>());
            bulb.transform.SetParent(lamp.transform, false);
            bulb.transform.localScale = Vector3.one * 0.09f;
            if (s_bulb == null)
            {
                s_bulb = new Material(s_post) { name = "Range Shelter Bulb (runtime)" };
                s_bulb.SetColor("_EmissiveColor", new Color(1f, 0.62f, 0.3f) * 30f);
                s_bulb.EnableKeyword("_EMISSIVE_COLOR_MAP");
            }
            bulb.GetComponent<MeshRenderer>().sharedMaterial = s_bulb;
            Count++;
        }

        private const float PostHigh = 3f;

        private static void Beam(Transform parent, Vector3 at, Vector3 size, Quaternion turn)
        {
            var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
            beam.name = "Rafter";
            Object.Destroy(beam.GetComponent<Collider>());
            beam.transform.SetParent(parent, false);
            beam.transform.localPosition = at;
            beam.transform.localRotation = turn;
            beam.transform.localScale = size;
            beam.GetComponent<MeshRenderer>().sharedMaterial = s_tube;
        }

        /// <summary>A square tube of 10 cm with chamfered edges, 3 m high from its foot, on a base plate with four bolts.</summary>
        private static Mesh PostMesh()
        {
            if (s_postMesh != null) return s_postMesh;
            var b = new LR2Places.Builder(1, 61);
            const float h = 0.05f, c = 0.012f;
            var ring = new[] { new Vector2(-h + c, -h), new Vector2(h - c, -h), new Vector2(h, -h + c), new Vector2(h, h - c),
                new Vector2(h - c, h), new Vector2(-h + c, h), new Vector2(-h, h - c), new Vector2(-h, -h + c) };
            for (int i = 0; i < ring.Length; i++)
            {
                Vector2 p = ring[i], q = ring[(i + 1) % ring.Length];
                b.Quad(0, new Vector3(p.x, 0f, p.y), new Vector3(p.x, PostHigh, p.y), new Vector3(q.x, PostHigh, q.y), new Vector3(q.x, 0f, q.y));
            }
            b.Box(0, new Vector3(0f, 0.008f, 0f), new Vector3(0.22f, 0.016f, 0.22f), Quaternion.identity);
            for (int i = 0; i < 4; i++)
                b.Box(0, new Vector3((i & 1) == 0 ? -0.082f : 0.082f, 0.026f, (i & 2) == 0 ? -0.082f : 0.082f), new Vector3(0.022f, 0.022f, 0.022f), Quaternion.Euler(0f, i * 23f, 0f));
            // the plate under the roof and two webs to it
            b.Box(0, new Vector3(0f, PostHigh - 0.02f, 0f), new Vector3(0.18f, 0.012f, 0.14f), Quaternion.identity);
            for (int i = -1; i <= 1; i += 2)
                b.Box(0, new Vector3(i * 0.072f, PostHigh - 0.09f, 0f), new Vector3(0.012f, 0.15f, 0.012f), Quaternion.Euler(0f, 0f, i * 38f));
            return s_postMesh = b.Make("LR2 shelter post");
        }

        /// <summary>Galvanised sheet gone rusty: 24 waves across the tile as a normal map, so far off they average out.</summary>
        private static void SteelAssets(Shader lit)
        {
            if (s_sheetSteel != null) return;
            const int S = 512;
            var look = new Color32[S * S];
            var bumps = new Color32[S * S];
            var tube = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S, v = y / (float)S;
                    float wave = Mathf.Sin(u * 24f * Mathf.PI * 2f);
                    float slope = Mathf.Cos(u * 24f * Mathf.PI * 2f) * 0.55f;
                    var n = new Vector2(-slope, 0f) / Mathf.Sqrt(1f + slope * slope);
                    bumps[y * S + x] = new Color32(255, 128, 255, (byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f));
                    // rust: blotches, streaks down the slope (v) and more in the hollows and at the low edge
                    float blot = Mathf.PerlinNoise(u * 9f + 3f, v * 6f + 8f) * 0.62f + Mathf.PerlinNoise(u * 31f, v * 23f) * 0.38f;
                    float streak = Mathf.PerlinNoise(u * 70f + 5f, v * 2.4f);
                    float rust = Mathf.Clamp01((blot - 0.52f) * 4f + (streak - 0.62f) * 2.2f - wave * 0.08f + Mathf.Clamp01(0.18f - v) * 3f);
                    float fine = Mathf.PerlinNoise(x * 0.37f, y * 0.37f);
                    Color zinc = new Color(0.40f, 0.41f, 0.41f) * (0.82f + 0.3f * Mathf.PerlinNoise(u * 14f + 21f, v * 9f) + 0.08f * fine);
                    Color red = Color.Lerp(new Color(0.20f, 0.09f, 0.045f), new Color(0.38f, 0.2f, 0.09f), fine);
                    Color col = Color.Lerp(zinc, red, rust);
                    if (Mathf.Abs(v - 0.5f) < 0.004f) col *= 0.55f;       // the lap of two sheets
                    col.a = 1f;
                    look[y * S + x] = col;
                    Color post = Color.Lerp(new Color(0.45f, 0.45f, 0.44f), red, Mathf.Clamp01((blot - 0.55f) * 3.5f));
                    post *= 0.85f + 0.3f * fine;
                    post.a = 1f;
                    tube[y * S + x] = post;
                }
            Texture2D Tex(string name, Color32[] px, bool linear)
            {
                var t = new Texture2D(S, S, TextureFormat.RGBA32, true, linear) { name = name, anisoLevel = 8, hideFlags = HideFlags.DontSave };
                t.SetPixels32(px);
                t.Apply(true, true);
                return t;
            }
            s_sheetLook = Tex("shelter sheet", look, false);
            s_sheetBumps = Tex("shelter sheet bumps", bumps, true);
            s_tubeLook = Tex("shelter tube", tube, false);
            s_sheetSteel = new Material(lit) { name = "Range Shelter Sheet (runtime)", hideFlags = HideFlags.DontSave };
            s_sheetSteel.SetTexture("_BaseColorMap", s_sheetLook);
            s_sheetSteel.SetTexture("_NormalMap", s_sheetBumps);
            s_sheetSteel.SetColor("_BaseColor", Color.white);
            s_sheetSteel.SetFloat("_Metallic", 0.35f);
            s_sheetSteel.SetFloat("_Smoothness", 0.3f);
            s_sheetSteel.SetFloat("_DoubleSidedEnable", 1f);
            s_sheetSteel.SetFloat("_CullMode", 0f);
            s_sheetSteel.SetFloat("_CullModeForward", 0f);
            s_sheetSteel.EnableKeyword("_DOUBLESIDED_ON");
            s_sheetSteel.EnableKeyword("_NORMALMAP");
            s_sheetSteel.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
            s_sheetSteel.doubleSidedGI = true;
            s_tube = new Material(lit) { name = "Range Shelter Tube (runtime)", hideFlags = HideFlags.DontSave };
            s_tube.SetTexture("_BaseColorMap", s_tubeLook);
            s_tube.SetColor("_BaseColor", Color.white);
            s_tube.SetFloat("_Metallic", 0.35f);
            s_tube.SetFloat("_Smoothness", 0.42f);
        }

        /// <summary>A flat sheet of 1 x 1 m like <see cref="Corrugated"/>, its texture once per two metres across.</summary>
        private static Mesh Flat()
        {
            var m = new Mesh { name = "Flat Sheet" };
            m.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f) };
            m.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(6.5f, 0f), new Vector2(0f, 1f), new Vector2(6.5f, 1f) };
            m.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        private static void EnsureAssets()
        {
            if (s_flat == null) s_flat = Flat();
            var litShader = Shader.Find("HDRP/Lit");
            if (litShader != null && Steel) SteelAssets(litShader);
            if (s_sheet == null) s_sheet = Corrugated();
            var lit = Shader.Find("HDRP/Lit");
            if (s_roof == null && lit != null)
            {
                s_roof = new Material(lit) { name = "Range Shelter Roof (runtime)" };
                s_roof.SetColor("_BaseColor", new Color(0.42f, 0.43f, 0.44f));
                s_roof.SetFloat("_Metallic", 0.75f);
                s_roof.SetFloat("_Smoothness", 0.42f);
                s_roof.SetFloat("_DoubleSidedEnable", 1f);
                s_roof.EnableKeyword("_DOUBLESIDED_ON");
                s_roof.SetFloat("_CullMode", 0f);
                s_roof.SetFloat("_CullModeForward", 0f);
                s_roof.doubleSidedGI = true;
            }
            if (s_post == null && lit != null)
            {
                s_post = new Material(lit) { name = "Range Shelter Post (runtime)" };
                s_post.SetColor("_BaseColor", new Color(0.16f, 0.15f, 0.14f));
                s_post.SetFloat("_Metallic", 0.6f);
                s_post.SetFloat("_Smoothness", 0.3f);
            }
        }

        /// <summary>A sheet of 1 x 1 m (x across, z down the slope) with waves across x, 7.6 cm apart and 1.8 cm deep.</summary>
        private static Mesh Corrugated()
        {
            const int waves = 160, sub = 4;    // the sheet is scaled to its width: a 13 m roof gets 160 waves of 8 cm
            int cols = waves * sub + 1;
            var v = new Vector3[cols * 2];
            var n = new Vector3[cols * 2];
            var uv = new Vector2[cols * 2];
            for (int i = 0; i < cols; i++)
            {
                float u = i / (float)(cols - 1), a = u * waves * Mathf.PI * 2f;
                float y = Mathf.Sin(a) * 0.009f, dy = Mathf.Cos(a) * 0.009f * waves * Mathf.PI * 2f;
                var normal = new Vector3(-dy, 1f, 0f).normalized;
                v[i] = new Vector3(u - 0.5f, y, -0.5f); v[cols + i] = new Vector3(u - 0.5f, y, 0.5f);
                n[i] = n[cols + i] = normal;
                uv[i] = new Vector2(u * 13f, 0f); uv[cols + i] = new Vector2(u * 13f, 6f);
            }
            var t = new int[(cols - 1) * 6];
            for (int i = 0; i < cols - 1; i++)
            {
                int k = i * 6;
                t[k] = i; t[k + 1] = cols + i; t[k + 2] = i + 1;
                t[k + 3] = i + 1; t[k + 4] = cols + i; t[k + 5] = cols + i + 1;
            }
            var m = new Mesh { name = "Corrugated Sheet" };
            m.vertices = v; m.normals = n; m.uv = uv; m.triangles = t;
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }
    }
}
