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
            sheet.AddComponent<MeshFilter>().sharedMesh = s_sheet;
            var mr = sheet.AddComponent<MeshRenderer>();
            mr.sharedMaterial = s_roof;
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

        private static void EnsureAssets()
        {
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
