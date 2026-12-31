using System.Collections.Generic;
using System.IO;
using System.Linq;
using LR2.UI;
using LR2.World;
using LR2.World.Mars;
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
        public const string MarsScenePath = "Assets/LR2/Scenes/LR2_Mars.unity";
        private const string MarsAssets = "Assets/LR2/Generated/Mars";
        private const string MarsNavPath = "Assets/LR2/Scenes/LR2_Mars_NavMesh.asset";
        internal const string MarsMinimapPath = "Assets/LR2/UI/Minimap/Mars_Minimap.png";

        /// <summary>B433: bakes Redrock Pit using the exact same generator as <c>-lr2Mars</c>.</summary>
        public static void BuildMars()
        {
            var root = BeginExtraMap(MarsPlan.RootName, "Assets/LR2/Data/Map/MarsConfig.asset", 433, out var scene);
            Object.DestroyImmediate(_spawns.gameObject);
            Object.DestroyImmediate(_cover.gameObject);
            Object.DestroyImmediate(_tactical.gameObject);
            Object.DestroyImmediate(_decals.gameObject);

            MarsMaterials.Forget();
            MarsMaterials.Folder = Path.GetFullPath("Assets/LR2/Textures/City");
            var mars = LR2MarsBuild.Build(root.transform, true);

            _gameplay = Child(mars.Gameplay, "Crates");
            foreach (var at in MarsPlan.Crates) AddAmmoCrate(at);
            foreach (var at in MarsPlan.GrenadeStations)
            {
                AddGrenadeStation(at);
                PlacePendingGrenadeStation();
            }
            _gameplay = mars.Gameplay;

            BuildCustomLighting("LR2_Mars_Profile", sunElev: MarsAtmosphere.SunElev, sunAz: MarsAtmosphere.SunYaw,
                sunLux: MarsAtmosphere.SunLux, sunTemp: MarsAtmosphere.SunKelvin,
                fogMfp: MarsAtmosphere.BaseFogMfp, fogColor: new Color(0.86f, 0.56f, 0.38f),
                exposureComp: 0.1f, contrast: 12f, saturation: 4f,
                rainDefaultPreset: -1, evMin: 3.0f, evMax: 12.2f,
                hdriAssetPath: "Assets/LeartesStudios/Art/Textures/T_HDRI_01.HDR", skyExposure: 11.5f,
                shadowsTint: new Vector4(1.01f, 0.98f, 0.96f, 0f), highlightsTint: new Vector4(1.04f, 0.99f, 0.95f, 0f));

            AddMatchSystems(55f);
            var kill = _systems.GetComponentInChildren<KillZone>();
            var so = new SerializedObject(kill);
            so.FindProperty("killHeight").floatValue = MarsPlan.KillHeight;
            so.ApplyModifiedPropertiesWithoutUndo();

            Physics.SyncTransforms();
            int cover = LR2MarsBuild.AfterGeometry(mars);

            var surface = root.GetComponent<NavMeshSurface>();
            if (surface.navMeshData != null)
            {
                if (AssetDatabase.LoadAssetAtPath<NavMeshData>(MarsNavPath) != null) AssetDatabase.DeleteAsset(MarsNavPath);
                AssetDatabase.CreateAsset(surface.navMeshData, MarsNavPath);
                EditorUtility.SetDirty(surface);
            }

            var map = root.GetComponentInChildren<MinimapData>();
            map.mapTexture = SaveMinimapTexture(map.mapTexture, MarsMinimapPath);

            SaveMarsGeneratedAssets(mars.Root.Cast<Transform>().Where(t => t != _lighting && t != _systems).ToArray());
            MarkMarsStatic(mars.Root.Find("Environment"));

            EditorSceneManager.SaveScene(scene, MarsScenePath);
            AssetDatabase.SaveAssets();
            SetBuildScenes();
            Debug.Log($"[LR2] Map built: {MarsScenePath} ({mars.Solids} solids, {cover} cover points, {mars.StaticLights.Count} lights)");
        }

        private static void SaveMarsGeneratedAssets(params Transform[] parts)
        {
            if (AssetDatabase.IsValidFolder(MarsAssets)) AssetDatabase.DeleteAsset(MarsAssets);
            EnsureFolder(MarsAssets);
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
                AssetDatabase.CreateAsset(v, $"{MarsAssets}/{made++:0000}_{(safe.Length > 56 ? safe.Substring(0, 56) : safe)}{(v is Material ? ".mat" : ".asset")}");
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

        private static void MarkMarsStatic(Transform t)
        {
            if (t == null || t.name == "DrillHead") return;
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.ContributeGI);
            foreach (Transform ch in t) MarkMarsStatic(ch);
        }
    }
}
