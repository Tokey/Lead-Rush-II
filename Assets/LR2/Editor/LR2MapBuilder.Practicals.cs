using System.Collections.Generic;
using System.IO;
using LR2.Combat;
using LR2.Core;
using LR2.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using static LR2.EditorTools.LR2EditorUtil;

namespace LR2.EditorTools
{
    /// <summary>
    /// Things a map gets at the very end of its build, after the floor mesh for bots, the cover points and the minimap are made,
    /// so that nothing a bot or a bullet meets can change: no collider, no layer or name of an existing object, no draw of the
    /// build's random numbers.
    /// B284 (user 12-17: "the pipes are fully see through"): the pipes of the factory pack are drawn from outside only, so a look
    /// into an open end went through the far wall to the sky. Each gets a second mesh with its faces turned inward.
    /// B285 (user 12-17: "add some more lights in the scene, indoor flickering lights etc.... so the raytracing stuff pops off."):
    /// lamps with a fixture that glows: tubes under ceilings (some with a fault), cage lamps that swing, wall lamps, a red beacon.
    /// </summary>
    public static partial class LR2MapBuilder
    {
        // ---- B284: inner faces --------------------------------------------------------------------------------------------------

        /// <summary>Meshes made from the pack's meshes. The pack is paid for, so this folder stays out of git; the builder makes it again.</summary>
        private const string InsideDir = "Assets/LR2/Generated/PackInside";
        private static readonly HashSet<string> HollowMeshFiles = new HashSet<string>
            { "SM_BigPipe", "SM_PipeMadule1", "SM_PipeMadule2", "SM_PipeMadule3", "SM_PipeMadule4", "SM_PipeMadule5" };
        private static readonly Dictionary<Mesh, Mesh> InsideMade = new Dictionary<Mesh, Mesh>();

        private static int AddInsideFaces(Transform root)
        {
            int made = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (mesh == null || mf.name.EndsWith("_Inside") || mf.transform.Find(mf.name + "_Inside") != null) continue;
                string path = AssetDatabase.GetAssetPath(mesh);
                if (string.IsNullOrEmpty(path) || !HollowMeshFiles.Contains(Path.GetFileNameWithoutExtension(path))) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null) continue;

                var go = new GameObject(mf.name + "_Inside");
                go.layer = mf.gameObject.layer;
                go.transform.SetParent(mf.transform, false);
                GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(mf.gameObject));
                go.AddComponent<MeshFilter>().sharedMesh = InsideMesh(mesh);
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = mr.sharedMaterials;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // the outer wall already throws the shadow
                var group = mf.GetComponentInParent<LODGroup>();
                if (group != null)
                {
                    var lods = group.GetLODs();
                    for (int i = 0; i < lods.Length; i++)
                    {
                        if (System.Array.IndexOf(lods[i].renderers, mr) < 0) continue;
                        var list = new List<Renderer>(lods[i].renderers) { r };
                        lods[i].renderers = list.ToArray();
                    }
                    group.SetLODs(lods);
                }
                made++;
            }
            return made;
        }

        private static Mesh InsideMesh(Mesh src)
        {
            if (InsideMade.TryGetValue(src, out var done) && done != null) return done;
            var m = new Mesh { name = src.name + "_Inside", indexFormat = src.indexFormat };
            m.SetVertices(src.vertices);
            var n = src.normals;
            for (int i = 0; i < n.Length; i++) n[i] = -n[i];
            if (n.Length > 0) m.SetNormals(n);
            var t = src.tangents;
            for (int i = 0; i < t.Length; i++) t[i].w = -t[i].w;          // with the normal turned, this keeps the second axis of the surface
            if (t.Length > 0) m.SetTangents(t);
            var uv = new List<Vector4>();
            for (int c = 0; c < 4; c++)
            {
                src.GetUVs(c, uv);
                if (uv.Count > 0) m.SetUVs(c, uv);
            }
            var col = src.colors32;
            if (col.Length > 0) m.colors32 = col;
            m.subMeshCount = src.subMeshCount;
            for (int s = 0; s < src.subMeshCount; s++)
            {
                int[] tri = src.GetTriangles(s);
                for (int k = 0; k + 2 < tri.Length; k += 3) (tri[k], tri[k + 2]) = (tri[k + 2], tri[k]);
                m.SetTriangles(tri, s);
            }
            m.RecalculateBounds();
            EnsureFolder(InsideDir);
            string path = $"{InsideDir}/{m.name}.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);
            InsideMade[src] = m;
            return m;
        }

        // ---- B285: lamps --------------------------------------------------------------------------------------------------------

        private static Transform _lamps;
        private static int _lampCount;
        private static Material _lampHousing, _lampCool, _lampWarm, _lampSodium, _lampRed;
        /// <summary>Glow of a lamp's bright part. A real tube has about 10000 nits; with the exposure of a dark hall that gives streaks
        /// across the whole view (pictures of 12-17), and in sunlight 150 nits would look unlit. So most of the glow does not follow
        /// the exposure: <see cref="GlowHold"/> of it keeps its brightness on the screen (about 2.5 times paper white), the rest is
        /// physical.</summary>
        private const float TubeNits = 150f;
        private const float GlowHold = 0.983f;
        private static readonly Color TubeWhite = new Color(1f, 0.95f, 0.88f), BulbWarm = new Color(1f, 0.78f, 0.56f),
            SodiumGlow = new Color(1f, 0.66f, 0.32f), BeaconRed = new Color(1f, 0.10f, 0.06f);

        private static Material Glow(ref Material slot, string name, Color colour, float nits)
        {
            if (slot != null) return slot;
            var m = NewEmissive(new Color(0.9f, 0.9f, 0.88f), colour, nits);
            m.SetFloat("_EmissiveExposureWeight", GlowHold);
            slot = SaveMaterial(m, $"{MatDir}/{name}.mat");
            return slot;
        }

        private static GameObject Part(PrimitiveType shape, string name, Transform parent, Vector3 at, Vector3 size, Quaternion turn, Material mat, bool shadow)
        {
            var go = GameObject.CreatePrimitive(shape);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = turn;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        private static Transform LampRoot(string kind, Vector3 at, float yaw)
        {
            var go = new GameObject($"Lamp_{kind}_{_lampCount++}");
            go.transform.SetParent(_lamps, false);
            go.transform.position = at;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            return go.transform;
        }

        /// <summary>The part of a lamp that a bullet hits and that falls when the lamp is torn off. Its collider is on the layer of
        /// dead bodies: bullets and grenades meet it, soldiers walk through it and bots do not see it as a wall.</summary>
        private static Transform LampBody(Transform parent, Vector3 at)
        {
            var go = new GameObject("Body") { layer = LR2Layers.Ragdoll };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Glass;
            return go.transform;
        }

        private static bool Ceiling(Vector3 from, out float y)
        {
            y = 0f;
            int mask = LR2Layers.ToMask(LR2Layers.Default, LR2Layers.Obstacle);
            if (!Physics.Raycast(from, Vector3.up, out var hit, 14f, mask, QueryTriggerInteraction.Ignore)) return false;
            y = hit.point.y;
            return true;
        }

        /// <summary>A fixture with two tubes under the ceiling above <paramref name="at"/>. Where the ceiling is more than 40 cm above
        /// that height, the fixture hangs on two rods at the height of <paramref name="at"/>. No ceiling: no lamp.</summary>
        private static void Tube(Vector3 at, float yaw, LampFault fault, float kelvin = 5000f, float lumen = 5000f, float range = 10f, bool shadows = false)
        {
            if (!Ceiling(at, out float top)) { Debug.LogWarning($"[LR2] Lamps: no ceiling above {at}, tube left out"); return; }
            float y = top - at.y > 0.4f ? at.y : top - 0.05f;
            var root = LampRoot("Tube", new Vector3(at.x, y, at.z), yaw);
            const float len = 1.24f;
            var body = LampBody(root, Vector3.zero);
            var box = body.gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, -0.02f, 0f);
            box.size = new Vector3(len + 0.1f, 0.1f, 0.18f);
            Part(PrimitiveType.Cube, "Housing", body, new Vector3(0f, 0.005f, 0f), new Vector3(len + 0.1f, 0.05f, 0.17f), Quaternion.identity, _lampHousing, true);
            if (top - y > 0.08f)
                foreach (float sx in new[] { -0.45f, 0.45f })
                    Part(PrimitiveType.Cube, "Rod", root, new Vector3(sx, (top - y) * 0.5f + 0.02f, 0f), new Vector3(0.014f, top - y, 0.014f), Quaternion.identity, _lampHousing, false);
            var mat = kelvin < 3300f ? Glow(ref _lampWarm, "M_LR2_LampGlowWarm", BulbWarm, TubeNits) : Glow(ref _lampCool, "M_LR2_LampGlowCool", TubeWhite, TubeNits);
            var glow = new Renderer[2];
            for (int i = 0; i < 2; i++)
                glow[i] = Part(PrimitiveType.Cylinder, "Tube" + i, body, new Vector3(0f, -0.036f, i == 0 ? -0.042f : 0.042f), new Vector3(0.027f, len * 0.5f, 0.027f),
                    Quaternion.Euler(0f, 0f, 90f), mat, false).GetComponent<Renderer>();
            var l = AddLight(body, "Light", new Vector3(0f, -0.1f, 0f), Quaternion.Euler(90f, 0f, 0f), LightType.Spot, kelvin, lumen, range, 158f, shadows);
            l.innerSpotAngle = 110f;
            Shadowed(l, shadows, false);
            root.gameObject.AddComponent<LR2Lamp>().Configure(l, glow, fault, kelvin < 3300f ? BulbWarm : TubeWhite, TubeNits, body, null);
        }

        /// <summary>A bulb in a wire cage on a cord from the ceiling. It swings a little, so its shadows move.</summary>
        private static void Cage(Vector3 at, LampFault fault, float kelvin = 2900f, float lumen = 8000f, float range = 12f, bool shadows = true, float swing = 3.2f)
        {
            if (!Ceiling(at, out float top)) { Debug.LogWarning($"[LR2] Lamps: no ceiling above {at}, cage lamp left out"); return; }
            float cord = Mathf.Max(0.25f, top - at.y);
            var root = LampRoot("Cage", new Vector3(at.x, top, at.z), 0f);
            var arm = new GameObject("Swing").transform;
            arm.SetParent(root, false);
            Part(PrimitiveType.Cube, "Cord", arm, new Vector3(0f, -cord * 0.5f, 0f), new Vector3(0.012f, cord, 0.012f), Quaternion.identity, _lampHousing, false);
            var body = LampBody(arm, new Vector3(0f, -cord, 0f));
            var ball = body.gameObject.AddComponent<SphereCollider>();
            ball.center = new Vector3(0f, -0.12f, 0f);
            ball.radius = 0.12f;
            Part(PrimitiveType.Cylinder, "Socket", body, new Vector3(0f, -0.03f, 0f), new Vector3(0.07f, 0.035f, 0.07f), Quaternion.identity, _lampHousing, false);
            var mat = Glow(ref _lampWarm, "M_LR2_LampGlowWarm", BulbWarm, TubeNits);
            var bulb = Part(PrimitiveType.Sphere, "Bulb", body, new Vector3(0f, -0.12f, 0f), new Vector3(0.085f, 0.11f, 0.085f), Quaternion.identity, mat, false).GetComponent<Renderer>();
            for (int i = 0; i < 4; i++)   // the cage: four wires
            {
                float a = i * 45f;
                Part(PrimitiveType.Cube, "Wire" + i, body, new Vector3(0f, -0.13f, 0f), new Vector3(0.15f, 0.006f, 0.006f), Quaternion.Euler(0f, a, 0f), _lampHousing, false);
                Part(PrimitiveType.Cube, "Hoop" + i, body, new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * 0.074f, -0.13f, -Mathf.Sin(a * Mathf.Deg2Rad) * 0.074f),
                    new Vector3(0.005f, 0.2f, 0.005f), Quaternion.identity, _lampHousing, false);
                Part(PrimitiveType.Cube, "HoopB" + i, body, new Vector3(-Mathf.Cos(a * Mathf.Deg2Rad) * 0.074f, -0.13f, Mathf.Sin(a * Mathf.Deg2Rad) * 0.074f),
                    new Vector3(0.005f, 0.2f, 0.005f), Quaternion.identity, _lampHousing, false);
            }
            var l = AddLight(body, "Light", new Vector3(0f, -0.2f, 0f), Quaternion.Euler(90f, 0f, 0f), LightType.Spot, kelvin, lumen, range, 150f, shadows);
            l.innerSpotAngle = 95f;
            Shadowed(l, shadows, true);
            root.gameObject.AddComponent<LR2Lamp>().Configure(l, new[] { bulb }, fault, BulbWarm, TubeNits, body, null, null, arm, swing);
        }

        /// <summary>A lamp on a wall: <paramref name="yaw"/> is the way the wall faces.</summary>
        private static void WallLamp(Vector3 at, float yaw, LampFault fault, float kelvin = 2400f, float lumen = 5200f, float range = 13f, float tilt = 58f)
        {
            var root = LampRoot("Wall", at, yaw);
            Part(PrimitiveType.Cube, "Back", root, new Vector3(0f, 0f, 0.035f), new Vector3(0.3f, 0.2f, 0.07f), Quaternion.identity, _lampHousing, false);
            var body = LampBody(root, Vector3.zero);
            var box = body.gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.02f, 0.13f);
            box.size = new Vector3(0.32f, 0.2f, 0.27f);
            Part(PrimitiveType.Cube, "Hood", body, new Vector3(0f, 0.09f, 0.13f), new Vector3(0.32f, 0.025f, 0.26f), Quaternion.Euler(14f, 0f, 0f), _lampHousing, false);
            var mat = Glow(ref _lampSodium, "M_LR2_LampGlowSodium", SodiumGlow, TubeNits * 0.8f);
            var lens = Part(PrimitiveType.Cube, "Lens", body, new Vector3(0f, -0.02f, 0.11f), new Vector3(0.24f, 0.11f, 0.1f), Quaternion.identity, mat, false).GetComponent<Renderer>();
            var l = AddLight(body, "Light", new Vector3(0f, -0.06f, 0.24f), Quaternion.Euler(tilt, 0f, 0f), LightType.Spot, kelvin, lumen, range, 128f, false);
            l.innerSpotAngle = 70f;
            root.gameObject.AddComponent<LR2Lamp>().Configure(l, new[] { lens }, fault, SodiumGlow, TubeNits * 0.8f, body, null);
        }

        /// <summary>A red warning light whose beam turns round.</summary>
        private static void Beacon(Vector3 at, bool shadows = true)
        {
            var root = LampRoot("Beacon", at, 0f);
            Part(PrimitiveType.Cylinder, "Base", root, new Vector3(0f, 0.03f, 0f), new Vector3(0.17f, 0.03f, 0.17f), Quaternion.identity, _lampHousing, false);
            var mat = Glow(ref _lampRed, "M_LR2_LampGlowRed", BeaconRed, TubeNits * 0.7f);
            var body = LampBody(root, Vector3.zero);
            var ball = body.gameObject.AddComponent<SphereCollider>();
            ball.center = new Vector3(0f, 0.13f, 0f);
            ball.radius = 0.11f;
            var dome = Part(PrimitiveType.Sphere, "Dome", body, new Vector3(0f, 0.13f, 0f), new Vector3(0.15f, 0.19f, 0.15f), Quaternion.identity, mat, false).GetComponent<Renderer>();
            var turn = new GameObject("Turn").transform;
            turn.SetParent(body, false);
            turn.localPosition = new Vector3(0f, 0.14f, 0f);
            var l = AddLight(turn, "Beam", new Vector3(0f, 0f, 0.1f), Quaternion.Euler(9f, 0f, 0f), LightType.Spot, 6500f, 5000f, 17f, 62f, shadows);
            l.useColorTemperature = false;
            l.color = new Color(1f, 0.10f, 0.06f);
            l.innerSpotAngle = 30f;
            Shadowed(l, shadows, true);
            root.gameObject.AddComponent<LR2Lamp>().Configure(l, new[] { dome }, LampFault.Beacon, BeaconRed, TubeNits * 0.7f, body, null, turn);
        }

        /// <summary>Shadow settings of a lamp. A lamp that stands still keeps the shadow of the map and only draws what moves anew.</summary>
        private static void Shadowed(Light l, bool shadows, bool moves)
        {
            if (!shadows || !l.TryGetComponent<HDAdditionalLightData>(out var hd)) return;
            hd.SetShadowResolutionOverride(true);
            hd.SetShadowResolution(512);
            hd.shadowNearPlane = 0.12f;
            if (!moves)
            {
                hd.shadowUpdateMode = ShadowUpdateMode.OnEnable;
                hd.alwaysDrawDynamicShadows = true;
            }
        }

        /// <summary>The last step of a map build: inner faces of the pipes and the lamps of B285.</summary>
        private static void BuildPracticals(RsMap map, Transform root)
        {
            StripPracticals(root);
            int inside = AddInsideFaces(root);
            Physics.SyncTransforms();
            _lamps = Child(root, "PracticalLamps");
            _lamps.gameObject.AddComponent<LR2LampSet>();
            _lampCount = 0;
            _lampHousing = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_LR2_DarkMetal.mat");
            switch (map)
            {
                case RsMap.Foundry: FoundryLamps(); break;
                case RsMap.Saltworks: SaltworksLamps(); break;
                case RsMap.Deadsector: DeadsectorLamps(root); break;
            }
            Debug.Log($"[LR2] Practicals {map}: {inside} pipe meshes got inner faces, {_lampCount} lamps");
        }

        /// <summary>Takes away what an earlier run of <see cref="BuildPracticals"/> left, so that a second run does not double it.</summary>
        private static void StripPracticals(Transform root)
        {
            var old = root.Find("PracticalLamps");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var gone = new List<GameObject>();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                if (mf.name.EndsWith("_Inside") && mf.transform.parent != null && mf.transform.parent.GetComponent<MeshFilter>() != null) gone.Add(mf.gameObject);
            foreach (var go in gone)
            {
                var group = go.GetComponentInParent<LODGroup>();
                var r = go.GetComponent<Renderer>();
                if (group != null)
                {
                    var lods = group.GetLODs();
                    for (int i = 0; i < lods.Length; i++)
                        lods[i].renderers = System.Array.FindAll(lods[i].renderers, x => x != null && x != r);
                    group.SetLODs(lods);
                }
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// Adds the pipes' inner faces and the lamps to the map scenes as they are, without building the maps anew. A full rebuild
        /// in a new Unity version moves small things (12-17: a trash can by 13 cm, the rounding of the floor mesh for bots), and the
        /// maps are the bench for the bot research, so they stay as they were built. The full build runs the same step at its end.
        /// Batch: Unity -batchmode -executeMethod LR2.EditorTools.LR2MapBuilder.PatchPracticalsBatch
        ///        -lr2FingerprintLabel &lt;label&gt;   (writes the fingerprint before and after: pre_&lt;label&gt;, post_&lt;label&gt;)
        /// </summary>
        public static void PatchPracticalsBatch()
        {
            int code = 0;
            try
            {
                var a = System.Environment.GetCommandLineArgs();
                int j = System.Array.IndexOf(a, "-lr2FingerprintLabel");
                string label = j >= 0 && j + 1 < a.Length ? a[j + 1] : System.DateTime.Now.ToString("MMdd_HHmm");
                LR2MapGameplayFingerprint.Dump("pre_" + label);
                PatchPracticals();
                LR2MapGameplayFingerprint.Dump("post_" + label);
                Debug.Log("[LR2] Patch Practicals: SUCCESS");
            }
            catch (System.Exception e) { Debug.LogError("[LR2] Patch Practicals FAILED: " + e); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        [MenuItem("LR2/Build/Maps: lamps and pipe insides only", priority = 24)]
        public static void PatchPracticals()
        {
            var maps = new (string path, string rootName, RsMap map)[]
            {
                (ScenePath, "Saltworks", RsMap.Saltworks), (DeadsectorScenePath, "Deadsector", RsMap.Deadsector),
                (FoundryScenePath, "Foundry", RsMap.Foundry), (TestRangeScenePath, "TestRange", RsMap.TestRange)
            };
            foreach (var (path, rootName, map) in maps)
            {
                var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Single);
                GameObject root = null;
                foreach (var go in scene.GetRootGameObjects())
                    if (go.name == rootName || go.GetComponent<MapRoot>() != null) { root = go; break; }
                if (root == null) { Debug.LogError($"[LR2] Practicals: no map root in {path}"); continue; }
                Physics.SyncTransforms();
                BuildPracticals(map, root.transform);
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, path);
            }
            AssetDatabase.SaveAssets();
        }

        private static void FoundryLamps()
        {
            // the two halls (x -13..13, 9 m deep, roof at 6.2): three tubes each on rods
            Tube(new Vector3(-8f, 4.7f, 20.5f), 0f, LampFault.Buzz, 5000f, 9000f, 11f);
            Tube(new Vector3(0f, 4.7f, 20.5f), 0f, LampFault.Stutter, 5000f, 9000f, 11f, shadows: true);
            Tube(new Vector3(8f, 4.7f, 20.5f), 0f, LampFault.Steady, 5000f, 9000f, 11f);
            Tube(new Vector3(-8f, 4.7f, -20.5f), 0f, LampFault.Steady, 5000f, 9000f, 11f);
            Tube(new Vector3(0f, 4.7f, -20.5f), 0f, LampFault.Dying, 5000f, 9000f, 11f);
            Tube(new Vector3(8f, 4.7f, -20.5f), 0f, LampFault.Buzz, 5000f, 9000f, 11f);
            // under the east catwalk (deck at 2.95), where the stairs come down
            Tube(new Vector3(17.5f, 2.6f, 5f), 90f, LampFault.Stutter, 5000f, 5000f, 8f);
            Tube(new Vector3(17.5f, 2.6f, -5f), 90f, LampFault.Steady, 5000f, 5000f, 8f);
            Tube(new Vector3(21.5f, 2.6f, 0f), 90f, LampFault.Buzz, 5000f, 5000f, 8f);
            // under the two pipe bridges over the trench: cage lamps on a cord
            Cage(new Vector3(0f, 1.9f, 7.5f), LampFault.Buzz);
            Cage(new Vector3(0f, 1.9f, -7.5f), LampFault.Steady, shadows: false);
            // in the trench: sodium lamps on the retaining walls
            WallLamp(new Vector3(-5.14f, -0.28f, 10f), 90f, LampFault.Steady, 2400f, 5000f, 10f, 50f);
            WallLamp(new Vector3(5.14f, -0.28f, -10f), 270f, LampFault.Buzz, 2400f, 5000f, 10f, 50f);
            WallLamp(new Vector3(5.14f, -0.28f, 4f), 270f, LampFault.Steady, 2400f, 5000f, 10f, 50f);
            WallLamp(new Vector3(-5.14f, -0.28f, -4f), 90f, LampFault.Dying, 2400f, 5000f, 10f, 50f);
            // the yard: sodium lamps high on the outer walls
            WallLamp(new Vector3(-28.15f, 4.4f, 11f), 90f, LampFault.Steady, 2400f, 12000f, 16f);
            WallLamp(new Vector3(-28.15f, 4.4f, -11f), 90f, LampFault.Buzz, 2400f, 12000f, 16f);
            WallLamp(new Vector3(28.15f, 4.4f, 13f), 270f, LampFault.Steady, 2400f, 12000f, 16f);
            WallLamp(new Vector3(28.15f, 4.4f, -13f), 270f, LampFault.Steady, 2400f, 12000f, 16f);
            // a warning light on a support of the north pipe bridge
            Beacon(new Vector3(-6.2f, 3.34f, 7.5f));
        }

        private static void SaltworksLamps()
        {
            // the map's own story is "no power for a century"; the user asked for lamps on 12-17, so these few run off the grid again
            // control house (ceiling at 3.4)
            Tube(new Vector3(-2.2f, 3.0f, 2f), 90f, LampFault.Stutter, 5000f, 4500f, 8f);
            Tube(new Vector3(2.2f, 3.0f, 2f), 90f, LampFault.Steady, 5000f, 4500f, 8f);
            // workshop: under the upper floor and under the roof
            Tube(new Vector3(-20.5f, 3.0f, -5f), 0f, LampFault.Buzz, 5000f, 4500f, 8f);
            Tube(new Vector3(-20.5f, 3.0f, 1f), 0f, LampFault.Dying, 5000f, 4500f, 8f);
            Tube(new Vector3(-20.5f, 6.4f, -2f), 0f, LampFault.Steady, 5000f, 5000f, 8f);
            // warehouse (roof at 7.5): tubes on rods between the columns
            Tube(new Vector3(-9f, 5.9f, -19.5f), 0f, LampFault.Steady, 5000f, 9000f, 11f);
            Tube(new Vector3(-3f, 5.9f, -14.5f), 0f, LampFault.Stutter, 5000f, 9000f, 11f, shadows: true);
            Tube(new Vector3(3f, 5.9f, -19.5f), 0f, LampFault.Buzz, 5000f, 9000f, 11f);
            Tube(new Vector3(9f, 5.9f, -14.5f), 0f, LampFault.Steady, 5000f, 9000f, 11f);
            Cage(new Vector3(0f, 4.6f, -17.9f), LampFault.Buzz, swing: 2.4f);
            Beacon(new Vector3(4.2f, 4.62f, 5.25f));
        }

        private static void DeadsectorLamps(Transform root)
        {
            // one tube in every house that still has a ceiling, beside its emergency bulb; most of them are worn out
            var faults = new[] { LampFault.Stutter, LampFault.Dying, LampFault.Buzz, LampFault.Stutter, LampFault.Buzz, LampFault.Steady };
            var bulbs = new List<Light>();
            foreach (var l in root.GetComponentsInChildren<Light>(true))
                if (l.name.StartsWith("Emergency_")) bulbs.Add(l);
            bulbs.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            for (int i = 0; i < bulbs.Count; i++)
            {
                Vector3 p = bulbs[i].transform.position;
                Tube(new Vector3(p.x + 1.3f, 3.0f, p.z - 0.8f), i % 2 == 0 ? 0f : 90f, faults[i % faults.Length], 5000f, 5000f, 8.5f, i == 0);
            }
        }
    }
}
