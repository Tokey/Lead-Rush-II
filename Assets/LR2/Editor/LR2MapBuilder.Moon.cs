using System.Collections.Generic;
using System.IO;
using System.Linq;
using LR2.UI;
using LR2.World;
using LR2.World.Moon;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using static LR2.EditorTools.LR2EditorUtil;

namespace LR2.EditorTools
{
    public static partial class LR2MapBuilder
    {
        public const string MoonScenePath = "Assets/LR2/Scenes/LR2_Moon.unity";
        private const string MoonAssets = "Assets/LR2/Generated/Moon";
        private const string MoonNavPath = "Assets/LR2/Scenes/LR2_Moon_NavMesh.asset";
        internal const string MoonMinimapPath = "Assets/LR2/UI/Minimap/Moon_Minimap.png";

        /// <summary>B434: bakes Selena Base using the exact same generator as <c>-lr2Moon</c>.</summary>
        public static void BuildMoon()
        {
            var root = BeginExtraMap(MoonPlan.RootName, "Assets/LR2/Data/Map/MoonConfig.asset", 434, out var scene);
            Object.DestroyImmediate(_spawns.gameObject);
            Object.DestroyImmediate(_cover.gameObject);
            Object.DestroyImmediate(_tactical.gameObject);
            Object.DestroyImmediate(_decals.gameObject);

            MoonMaterials.Forget();
            MoonMaterials.Folder = Path.GetFullPath("Assets/LR2/Textures/City");
            var moon = LR2MoonBuild.Build(root.transform, true);

            _gameplay = Child(moon.Gameplay, "Crates");
            foreach (var at in MoonPlan.Crates) AddAmmoCrate(at);
            foreach (var at in MoonPlan.GrenadeStations)
            {
                AddGrenadeStation(at);
                PlacePendingGrenadeStation();
            }
            _gameplay = moon.Gameplay;

            BuildCustomLighting("LR2_Moon_Profile", sunElev: MoonAtmosphere.SunElev, sunAz: MoonAtmosphere.SunYaw,
                sunLux: MoonAtmosphere.SunLux, sunTemp: MoonAtmosphere.SunKelvin,
                fogMfp: 2000f, fogColor: Color.black,
                exposureComp: 0.0f, contrast: 14f, saturation: 0f,
                rainDefaultPreset: -1, evMin: 2.5f, evMax: 13.0f,
                hdriAssetPath: "Assets/LeartesStudios/Art/Textures/T_HDRI_01.HDR", skyExposure: 6.0f,
                shadowsTint: new Vector4(0.95f, 0.96f, 1.00f, 0f), highlightsTint: new Vector4(1.02f, 1.02f, 1.04f, 0f));

            AddMatchSystems(55f);
            var kill = _systems.GetComponentInChildren<KillZone>();
            var so = new SerializedObject(kill);
            so.FindProperty("killHeight").floatValue = MoonPlan.KillHeight;
            so.ApplyModifiedPropertiesWithoutUndo();

            Physics.SyncTransforms();
            int cover = LR2MoonBuild.AfterGeometry(moon);

            var surface = root.GetComponent<NavMeshSurface>();
            if (surface.navMeshData != null)
            {
                if (AssetDatabase.LoadAssetAtPath<NavMeshData>(MoonNavPath) != null) AssetDatabase.DeleteAsset(MoonNavPath);
                AssetDatabase.CreateAsset(surface.navMeshData, MoonNavPath);
                EditorUtility.SetDirty(surface);
            }

            var map = root.GetComponentInChildren<MinimapData>();
            map.mapTexture = SaveMinimapTexture(map.mapTexture, MoonMinimapPath);

            SaveMoonGeneratedAssets(moon.Root.Cast<Transform>().Where(t => t != _lighting && t != _systems).ToArray());
            MarkMoonStatic(moon.Root.Find("Environment"));

            EditorSceneManager.SaveScene(scene, MoonScenePath);
            AssetDatabase.SaveAssets();
            SetBuildScenes();
            Debug.Log($"[LR2] Map built: {MoonScenePath} ({moon.Solids} solids, {cover} cover points, {moon.StaticLights.Count} lights)");
        }

        private static void SaveMoonGeneratedAssets(params Transform[] parts)
        {
            if (AssetDatabase.IsValidFolder(MoonAssets)) AssetDatabase.DeleteAsset(MoonAssets);
            EnsureFolder(MoonAssets);
            var done = new HashSet<Object>();
            int made = 0;

            void Keep(Object v)
            {
                if (v == null || !done.Add(v) || v is Component || v is GameObject || EditorUtility.IsPersistent(v)) return;
                if (v is Material m)
                {
                    foreach (var slot in m.GetTexturePropertyNames())
                    {
                        var t = m.GetTexture(slot);
                        if (t != null && !EditorUtility.IsPersistent(t)) Keep(t);
                    }
                }
                v.hideFlags = HideFlags.None;
                string safe = string.Concat((v.name ?? "").Split(Path.GetInvalidFileNameChars())).Replace(' ', '_');
                AssetDatabase.CreateAsset(v, $"{MoonAssets}/{made++:0000}_{(safe.Length > 56 ? safe.Substring(0, 56) : safe)}{(v is Material ? ".mat" : ".asset")}");
            }

            foreach (var part in parts)
                foreach (var c in part.GetComponentsInChildren<Component>(true))
                {
                    if (c == null || c is Transform || PrefabUtility.IsPartOfPrefabInstance(c)) continue;
                    var so = new SerializedObject(c);
                    var p = so.GetIterator();
                    while (p.Next(true))
                        if (p.propertyType == SerializedPropertyType.ObjectReference) Keep(p.objectReferenceValue);
                }
        }

        private static void MarkMoonStatic(Transform t)
        {
            if (t == null || t.name.Contains("GlassPanel")) return;
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.ContributeGI);
            foreach (Transform ch in t) MarkMoonStatic(ch);
        }
    }
}
