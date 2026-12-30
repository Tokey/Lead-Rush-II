using System.Collections.Generic;
using System.IO;
using System.Linq;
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

        /// <summary>The values are those of the trial's <see cref="CityAtmosphere"/> (which leaves the baked scene alone), so that a picture of
        /// the trial and one of the baked map are lit alike. Change both together.</summary>
        private static void BuildManhattanLighting(CityContext city)
        {
            const string name = "LR2_Manhattan_Profile";
            BuildCustomLighting(name, sunElev: 13f, sunAz: 97f, sunLux: 26000f, sunTemp: 3900f,
                fogMfp: 260f, fogColor: new Color(0.86f, 0.80f, 0.72f), exposureComp: 0.05f, contrast: 8f, saturation: 0f, rainDefaultPreset: 1);
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>($"{LightDir}/{name}.asset");
            if (profile.TryGet(out Fog fog))
            {
                fog.maximumHeight.Override(60f);      // 9.5 m on the low maps: here the fog stands between towers
                fog.anisotropy.Override(0.4f);
            }
            if (profile.TryGet(out HDShadowSettings shadows)) shadows.maxShadowDistance.Override(140f);
            EditorUtility.SetDirty(profile);

            // one probe over the streets (the other maps' box is 30 m high), one in the station, which would mirror the sky without it
            var probe = _lighting.GetComponentInChildren<ReflectionProbe>();
            probe.transform.position = new Vector3(0f, 6f, 0f);
            probe.size = new Vector3(100f, 60f, 108f);
            AddArenaReflectionProbe(_lighting, new Vector3(0f, -2.8f, 0f), new Vector3(26f, 5f, 62f));

            // the station is black without lamps; only if the generator has hung none down there
            if (!city.Root.GetComponentsInChildren<Light>(true).Any(l => l.transform.position.y < -0.5f))
            {
                int i = 0;
                foreach (var at in CityPlan.StationLamps)
                    AddLight(_lighting, "StationLamp_" + i++, at, Quaternion.identity, LightType.Point, 4300f, 1500f, 13f, 0f, false);
            }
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
            }

            foreach (var part in parts)
                foreach (var c in part.GetComponentsInChildren<Component>(true))
                    if (c != null && !(c is Transform) && !PrefabUtility.IsPartOfPrefabInstance(c)) Look(c);
            return made;
        }

        /// <summary>Static, as on the other maps, but for what will move or be swapped: anything under a child named "...Event..." and the sheet
        /// panels. No occlusion flags: walls here break, and a baked occluder would go on hiding what a hole shows.</summary>
        private static void MarkCityStatic(Transform t, HashSet<string> sheets)
        {
            // the top of the tower and the loose things of the dressing (display walls, drones) are moved by the events
            if (t.name.Contains("Event") || t.name == "T_Top" || t.name == "Loose" || sheets.Contains(t.name)) return;
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.ContributeGI);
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
            if (!renderers.Any(r => r.sharedMaterials.Any(m => m != null && m.HasProperty("_BaseColorMap") && m.GetTexture("_BaseColorMap") != null && m.name.StartsWith("M_City_"))))
                Debug.LogWarning("[LR2] Manhattan: no city material has a picture. The placeholder materials read them from -lr2CityTex <folder> on the command line");
            var lost = root.GetComponentsInChildren<Transform>(true).Count(t => (t.gameObject.hideFlags & HideFlags.DontSaveInEditor) != 0);
            if (lost > 0) Debug.LogError($"[LR2] Manhattan: {lost} objects are marked not to be saved and are missing from the scene");
            // whatever these keep in fields that Unity does not save is gone when the scene is loaded
            var own = root.GetComponentsInChildren<MonoBehaviour>(true).Where(b => b != null && b.GetType().Namespace == "LR2.World.City")
                .GroupBy(b => b.GetType().Name).Select(g => $"{g.Key} x{g.Count()}");
            Debug.Log("[LR2] Manhattan: the city's own components in the scene: " + string.Join(", ", own));
        }
    }
}
