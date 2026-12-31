using System.Collections.Generic;
using System.IO;
using System.Linq;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using LR2.World;
using LR2.World.City;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using static LR2.EditorTools.LR2EditorUtil;

namespace LR2.EditorTools
{
    public static partial class LR2MapBuilder
    {
        public const string ManhattanScenePath = "Assets/LR2/Scenes/LR2_Manhattan.unity";
        /// <summary>Everything the bake makes out of the generator's own meshes, materials and pictures. Not in git: the builder makes it again.</summary>
        private const string ManhattanAssets = "Assets/LR2/Generated/City";
        private const string ManhattanNavPath = "Assets/LR2/Scenes/LR2_Manhattan_NavMesh.asset";
        internal const string ManhattanMinimapPath = "Assets/LR2/UI/Minimap/Manhattan_Minimap.png";

        // =================================================================================================
        // Map 6 (index 5): Manhattan, B426. Geometry, gameplay points and clip walls come from LR2CityBuild, the generator the
        // run-time trial (-lr2City) uses too, so that both have the same colliders under the same names (network ids, replays).
        // The passes of the other maps that move, swap or add things by name (EliminateSceneClipping, SetupDestructibleProps,
        // ReskinMap, BuildPracticals, decals) are left out on purpose: each would make the baked map differ from the trial.
        // =================================================================================================
        public static void BuildManhattan()
        {
            var root = BeginExtraMap("Manhattan", "Assets/LR2/Data/Map/ManhattanConfig.asset", 426, out var scene);
            // the generator makes its own Spawns, Cover and Tactical: the empty ones of the other maps would stand twice
            Object.DestroyImmediate(_spawns.gameObject);
            Object.DestroyImmediate(_cover.gameObject);
            Object.DestroyImmediate(_tactical.gameObject);
            Object.DestroyImmediate(_decals.gameObject);

            CityMaterials.Forget();
            DressSkins.Forget();
            CityMaterials.Folder = Path.GetFullPath("Assets/LR2/Textures/City");      // the generator packs the pictures itself
            var city = LR2CityBuild.Build(root.transform, true);

            _gameplay = Child(city.Gameplay, "Crates");
            foreach (var at in CityPlan.Crates) AddAmmoCrate(at);
            foreach (var at in CityPlan.GrenadeStations)
            {
                AddGrenadeStation(at);
                PlacePendingGrenadeStation();
            }
            _gameplay = city.Gameplay;

            BuildManhattanLighting(city);

            AddMatchSystems(55f);
            var kill = _systems.GetComponentInChildren<KillZone>();
            var so = new SerializedObject(kill);
            so.FindProperty("killHeight").floatValue = -12f;      // the station floor is at -5
            so.ApplyModifiedPropertiesWithoutUndo();

            Physics.SyncTransforms();
            int cover = LR2CityBuild.AfterGeometry(city);      // nav mesh, cover points, the minimap drawn from the plan

            var surface = root.GetComponent<NavMeshSurface>();
            if (surface.navMeshData != null)
            {
                if (AssetDatabase.LoadAssetAtPath<NavMeshData>(ManhattanNavPath) != null) AssetDatabase.DeleteAsset(ManhattanNavPath);
                AssetDatabase.CreateAsset(surface.navMeshData, ManhattanNavPath);
                EditorUtility.SetDirty(surface);
            }
            else Debug.LogError("[LR2] Manhattan: no nav mesh was built");

            var map = root.GetComponentInChildren<MinimapData>();
            map.mapTexture = SaveMinimapTexture(map.mapTexture, ManhattanMinimapPath);

            // all the generator made, wherever it put it; the lighting and the match systems are assets already
            int saved = SaveGeneratedAssets(city.Root.Cast<Transform>().Where(t => t != _lighting && t != _systems).ToArray());
            MarkCityStatic(city.Root.Find("Environment"), new HashSet<string>(CityPlan.Sheets.Select(b => b.name)));
            ReportBake(root, city, cover, saved);

            EditorSceneManager.SaveScene(scene, ManhattanScenePath);
            AssetDatabase.SaveAssets();
            SetBuildScenes();
            Debug.Log("[LR2] Map built: " + ManhattanScenePath);
        }

        /// <summary>The same numbers as BuildAimLab, whose profile the trial borrows: every picture of Manhattan was judged in that light (exposure
        /// +0.25, contrast 14, saturation 2, no weather object). Sun, fog and weather are then set by <see cref="CityAtmosphere"/> when the map starts, in
        /// the trial and in the baked scene alike; the station has its own probe and tubes from there and from the dressing.</summary>
        private static void BuildManhattanLighting(CityContext city)
        {
            const string name = "LR2_Manhattan_Profile";
            BuildCustomLighting(name, sunElev: 15f, sunAz: 97f, sunLux: 30000f, sunTemp: 3600f,
                fogMfp: 500f, fogColor: new Color(0.80f, 0.85f, 0.90f), exposureComp: 0.25f, contrast: 14f, saturation: 2f,
                rainDefaultPreset: -1, evMin: 3.0f, evMax: 12.2f,
                hdriAssetPath: "Assets/LeartesStudios/Art/Textures/T_HDRI_01.HDR", skyExposure: 12.0f,
                shadowsTint: new Vector4(0.98f, 0.99f, 1.02f, 0.01f), highlightsTint: new Vector4(1.01f, 1.01f, 1.00f, 0.01f));

            // over the streets (the other maps' box is 30 m high)
            var probe = _lighting.GetComponentInChildren<ReflectionProbe>();
            probe.transform.position = new Vector3(0f, 6f, 0f);
            probe.size = new Vector3(100f, 60f, 108f);
            if (!city.Root.GetComponentsInChildren<Light>(true).Any(l => l.name == "StationLight")) Debug.LogError("[LR2] Manhattan: no lamp in the station");
        }

        /// <summary>Saves whatever the generator made in memory and a component of the scene points at (merged and kit meshes, copies of
        /// materials, loaded pictures, data objects). Without this the saved scene would carry the meshes inside itself or lose the materials.</summary>
        private static int SaveGeneratedAssets(params Transform[] parts)
        {
            if (AssetDatabase.IsValidFolder(ManhattanAssets)) AssetDatabase.DeleteAsset(ManhattanAssets);
            EnsureFolder(ManhattanAssets);
            var done = new HashSet<Object>();
            int made = 0;

            void Look(Object on)
            {
                var so = new SerializedObject(on);
                var p = so.GetIterator();
                while (p.Next(true))
                {
                    if (p.propertyType != SerializedPropertyType.ObjectReference) continue;
                    var v = p.objectReferenceValue;
                    if (v == null || v is Component || v is GameObject || EditorUtility.IsPersistent(v)) continue;
                    Keep(v, on);
                }
            }

            void Keep(Object v, Object user)
            {
                if (!done.Add(v)) return;
                if (v is Material m)
                {
                    foreach (var slot in m.GetTexturePropertyNames())
                    {
                        var t = m.GetTexture(slot);
                        if (t != null && !EditorUtility.IsPersistent(t)) Keep(t, m);
                    }
                }
                else if (v is ScriptableObject) Look(v);
                else if (!(v is Mesh || v is Texture || v is PhysicsMaterial))
                {
                    Debug.LogWarning($"[LR2] Manhattan: {user.name} points at a {v.GetType().Name} that the bake does not save");
                    return;
                }
                v.hideFlags = HideFlags.None;
                string safe = string.Concat((v.name ?? "").Split(Path.GetInvalidFileNameChars())).Replace(' ', '_');
                AssetDatabase.CreateAsset(v, $"{ManhattanAssets}/{made++:0000}_{(safe.Length > 60 ? safe.Substring(0, 60) : safe)}{(v is Material ? ".mat" : ".asset")}");
                // the generator needed the pictures readable; the game does not, and would hold each of them a second time in main memory
                if (v is Texture2D)
                {
                    var so = new SerializedObject(v);
                    so.FindProperty("m_IsReadable").boolValue = false;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            foreach (var part in parts)
                foreach (var c in part.GetComponentsInChildren<Component>(true))
                    if (c != null && !(c is Transform) && !PrefabUtility.IsPartOfPrefabInstance(c)) Look(c);
            return made;
        }

        /// <summary>Static, as on the other maps, but for what will move or be swapped: anything under a child named "...Event..." and the sheet
        /// panels. No occlusion flags: walls here break, and a baked occluder would go on hiding what a hole shows. No static batching either: the
        /// meshes are merged by square and material already, and the tower's fall cuts cars, lamps and a corner of a house out of them by triangle
        /// (<see cref="CityCut"/>), which a batched mesh does not allow. The trial was measured without it.</summary>
        private static void MarkCityStatic(Transform t, HashSet<string> sheets)
        {
            // the top of the tower and the loose things of the dressing (display walls, drones) are moved by the events
            if (t.name.Contains("Event") || t.name == "T_Top" || t.name == "Loose" || sheets.Contains(t.name)) return;
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.ContributeGI);
            foreach (Transform child in t) MarkCityStatic(child, sheets);
        }

        private static void ReportBake(GameObject root, CityContext city, int cover, int saved)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            long triangles = 0;
            int bare = 0;
            foreach (var r in renderers)
            {
                var f = r.GetComponent<MeshFilter>();
                if (f != null && f.sharedMesh != null) triangles += LR2MapLods.Triangles(f.sharedMesh);
                if (r.sharedMaterials.Any(m => m == null)) bare++;
            }
            Debug.Log($"[LR2] Manhattan baked: {city.Solids} solids, {renderers.Length} renderers, {triangles} triangles, {cover} cover points, "
                + $"{root.GetComponentsInChildren<SpawnPoint>(true).Length} spawns, {root.GetComponentsInChildren<FlagAnchor>(true).Length} flags, "
                + $"{root.GetComponentsInChildren<Light>(true).Length} lights, {saved} assets in {ManhattanAssets}");
            if (bare > 0) Debug.LogError($"[LR2] Manhattan: {bare} renderers without a material (they would draw pink)");
            if (!renderers.Any(r => r.sharedMaterials.Any(m => m != null && m.HasProperty("_BaseColorMap") && m.GetTexture("_BaseColorMap") != null && m.name.Contains("M_City_"))))
                Debug.LogWarning("[LR2] Manhattan: no city material has a picture. The placeholder materials read them from -lr2CityTex <folder> on the command line");
            var lost = root.GetComponentsInChildren<Transform>(true).Count(t => (t.gameObject.hideFlags & HideFlags.DontSaveInEditor) != 0);
            if (lost > 0) Debug.LogError($"[LR2] Manhattan: {lost} objects are marked not to be saved and are missing from the scene");
            CheckBake(root);
            // whatever these keep in fields that Unity does not save is gone when the scene is loaded
            var own = root.GetComponentsInChildren<MonoBehaviour>(true).Where(b => b != null && b.GetType().Namespace == "LR2.World.City")
                .GroupBy(b => b.GetType().Name).Select(g => $"{g.Key} x{g.Count()}");
            Debug.Log("[LR2] Manhattan: the city's own components in the scene: " + string.Join(", ", own));
        }

        /// <summary>What the run-time city has and the baked one must have too, counted by name; an error line for everything that is missing.</summary>
        private static void CheckBake(GameObject root)
        {
            var all = root.GetComponentsInChildren<Transform>(true);
            var faults = new List<string>();
            void Want(string what, int least, int have) { if (have < least) faults.Add($"{what}: {have} instead of {least}"); }
            int Named(string start) => all.Count(t => t.name.StartsWith(start, System.StringComparison.Ordinal));
            int Has<T>() where T : Component => root.GetComponentsInChildren<T>(true).Length;

            Want("sheet panels", CityPlan.Sheets.Length, CityPlan.Sheets.Count(b => all.Any(t => t.name == b.name && t.GetComponent<MeshRenderer>() != null)));
            Want("sections of the tower's top", 3, all.Count(t => t.name == "T_Top0" || t.name == "T_Top1" || t.name == "T_Top2"));
            Want("cells of furniture and goods (Near_)", 20, Named("Near_"));
            Want("LOD groups of those cells", Named("Near_"), root.GetComponentsInChildren<LODGroup>(true).Count(l => l.name.StartsWith("Near_")));
            Want("patrol drones", 3, all.Count(t => t.name == "Drone_0" || t.name == "Drone_1" || t.name == "Drone_2"));
            Want("street lights", 6, Named("StreetLight"));
            Want("station lights", 4, Named("StationLight"));
            Want("battery lamps of the rooms", 4, Named("RoomLight"));
            Want("CityDressingLife", 1, Has<CityDressingLife>());
            Want("CityEventHost", 1, Has<CityEventHost>());
            Want("CitySpawnSet", 1, Has<CitySpawnSet>());
            Want("tactical points", 20, Has<TacticalPoint>());
            var fires = root.GetComponentInChildren<CityFires>(true);
            Want("burning storeys", 12, fires != null ? fires.storeys.Count : 0);
            if (fires != null && new SerializedObject(fires).FindProperty("pane").objectReferenceValue == null) faults.Add("the burning storeys have no material");
            // a script whose file has another name is not found again when the scene is loaded
            foreach (var b in root.GetComponentsInChildren<MonoBehaviour>(true))
                if (b == null) faults.Add("a component without its script");
                else if (b.GetType().Namespace == "LR2.World.City" && MonoScript.FromMonoBehaviour(b) == null) faults.Add(b.GetType().Name + " has no script file of its name");
            foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh == null) faults.Add("no mesh: " + f.name);
                else if (!EditorUtility.IsPersistent(f.sharedMesh)) faults.Add("mesh not saved: " + f.name);
                else if (!f.sharedMesh.isReadable && AssetDatabase.GetAssetPath(f.sharedMesh).StartsWith(ManhattanAssets)) faults.Add("mesh not readable: " + f.name);
            long bytes = 0;
            int pictures = 0;
            foreach (string id in AssetDatabase.FindAssets("t:Texture2D", new[] { ManhattanAssets }))
            {
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(id));
                if (t == null) continue;
                pictures++;
                bytes += UnityEngine.Experimental.Rendering.GraphicsFormatUtility.ComputeMipChainSize(t.width, t.height, t.graphicsFormat, t.mipmapCount);  // the profiler counts the editor's copy too
                if (t.format == TextureFormat.RGB24 || t.format == TextureFormat.RGBA32 && t.width > 64) faults.Add("picture not packed: " + t.name);
            }
            Debug.Log($"[LR2] Manhattan: {pictures} pictures, {bytes / 1048576} MB (limit 350)");
            if (bytes / 1048576 > 350) faults.Add("pictures over 350 MB");
            foreach (string f in faults.Distinct().Take(40)) Debug.LogError("[LR2] Manhattan bake check: " + f);
            Debug.Log(faults.Count == 0 ? "[LR2] MANHATTAN BAKE CHECK OK" : $"[LR2] MANHATTAN BAKE CHECK: {faults.Count} faults");
        }
    }
}
