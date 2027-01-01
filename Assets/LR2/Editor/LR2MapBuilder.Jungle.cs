using System.Collections.Generic;
using System.IO;
using System.Linq;
using LR2.UI;
using LR2.World;
using LR2.World.Jungle;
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
        public const string JungleScenePath = "Assets/LR2/Scenes/LR2_Jungle.unity";
        private const string JungleAssets = "Assets/LR2/Generated/Jungle";
        private const string JungleNavPath = "Assets/LR2/Scenes/LR2_Jungle_NavMesh.asset";
        internal const string JungleMinimapPath = "Assets/LR2/UI/Minimap/Jungle_Minimap.png";

        /// <summary>
        /// B431: Editor bake for LR2_Jungle. Calls the exact same <see cref="LR2JungleBuild"/> generator used by <c>-lr2Jungle</c>
        /// so colliders, names, NavMesh, and foliage placements match 1:1 between trial and baked scene.
        /// </summary>
        public static void BuildJungle()
        {
            var root = BeginExtraMap("Jungle", "Assets/LR2/Data/Map/JungleConfig.asset", 431, out var scene);
            Object.DestroyImmediate(_spawns.gameObject);
            Object.DestroyImmediate(_cover.gameObject);
            Object.DestroyImmediate(_tactical.gameObject);
            Object.DestroyImmediate(_decals.gameObject);

            JungleMaterials.Forget();
            string cityTex = Path.GetFullPath("Assets/LR2/Textures/City");
            if (Directory.Exists(cityTex)) JungleMaterials.Folder = cityTex;

            var ctx = LR2JungleBuild.Build(root.transform, true);

            _gameplay = Child(ctx.Gameplay, "Crates");
            foreach (var at in JunglePlan.Crates) AddAmmoCrate(new Vector3(at.x, JunglePlan.GroundY(at.x, at.z), at.z));
            foreach (var at in JunglePlan.GrenadeStations)
            {
                AddGrenadeStation(at);
                PlacePendingGrenadeStation();
            }
            _gameplay = ctx.Gameplay;

            BuildJungleLighting();
            AddMatchSystems(55f);
            var kill = _systems.GetComponentInChildren<KillZone>();
            var so = new SerializedObject(kill);
            so.FindProperty("killHeight").floatValue = JunglePlan.KillY;
            so.ApplyModifiedPropertiesWithoutUndo();

            Physics.SyncTransforms();
            int cover = LR2JungleBuild.AfterGeometry(ctx);

            var surface = root.GetComponent<NavMeshSurface>();
            if (surface.navMeshData != null)
            {
                if (AssetDatabase.LoadAssetAtPath<NavMeshData>(JungleNavPath) != null) AssetDatabase.DeleteAsset(JungleNavPath);
                AssetDatabase.CreateAsset(surface.navMeshData, JungleNavPath);
                EditorUtility.SetDirty(surface);
            }
            else Debug.LogError("[LR2] Jungle: no nav mesh was built");

            var map = root.GetComponentInChildren<MinimapData>();
            map.mapTexture = SaveMinimapTexture(map.mapTexture, JungleMinimapPath);

            int saved = SaveJungleAssets(ctx.Root.Cast<Transform>().Where(t => t != _lighting && t != _systems).ToArray());
            MarkJungleStatic(ctx.Root.Find("Environment"));

            EditorSceneManager.SaveScene(scene, JungleScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[LR2] Jungle baked: {ctx.Solids} solids, {ctx.Merged} merged meshes, {ctx.Triangles} tris, {cover} cover points, {saved} assets in {JungleAssets}");
        }

        private static void BuildJungleLighting()
        {
            BuildCustomLighting("LR2_Jungle_Profile", sunElev: 28f, sunAz: 62f, sunLux: 42000f, sunTemp: 4400f,
                fogMfp: 165f, fogColor: new Color(0.76f, 0.78f, 0.70f), exposureComp: 0.25f, contrast: 14f, saturation: 2f,
                rainDefaultPreset: 2, evMin: 3.0f, evMax: 12.2f,
                hdriAssetPath: "Assets/LR2/Resources/HDRI/autumn_field_puresky_4k.hdr", skyExposure: 11.5f,
                shadowsTint: new Vector4(0.98f, 1.00f, 0.99f, 0.01f), highlightsTint: new Vector4(1.02f, 1.00f, 0.96f, 0.01f));

            var probe = _lighting.GetComponentInChildren<ReflectionProbe>();
            if (probe != null)
            {
                probe.transform.position = new Vector3(0f, 6f, 0f);
                probe.size = new Vector3(100f, 36f, 100f);
            }
        }

        private static int SaveJungleAssets(params Transform[] parts)
        {
            if (AssetDatabase.IsValidFolder(JungleAssets)) AssetDatabase.DeleteAsset(JungleAssets);
            EnsureFolder(JungleAssets);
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
                    Keep(v);
                }
            }

            void Keep(Object v)
            {
                if (!done.Add(v)) return;
                if (v is Material m)
                {
                    foreach (var slot in m.GetTexturePropertyNames())
                    {
                        var t = m.GetTexture(slot);
                        if (t != null && !EditorUtility.IsPersistent(t)) Keep(t);
                    }
                }
                else if (v is ScriptableObject) Look(v);
                else if (!(v is Mesh || v is Texture || v is PhysicsMaterial)) return;
                v.hideFlags = HideFlags.None;
                string safe = string.Concat((v.name ?? "").Split(Path.GetInvalidFileNameChars())).Replace(' ', '_');
                AssetDatabase.CreateAsset(v, $"{JungleAssets}/{made++:0000}_{(safe.Length > 60 ? safe.Substring(0, 60) : safe)}{(v is Material ? ".mat" : ".asset")}");
            }

            foreach (var part in parts)
                foreach (var comp in part.GetComponentsInChildren<Component>(true))
                    if (comp != null && !(comp is Transform) && !PrefabUtility.IsPartOfPrefabInstance(comp)) Look(comp);
            return made;
        }

        private static void MarkJungleStatic(Transform t)
        {
            if (t == null) return;
            // Understory sways via FoliageSway job; Events move at runtime; InstancedFoliage renders via RenderMeshInstanced.
            if (t.name == "Understory" || t.name == "Events" || t.name == "InstancedFoliage" || t.name == "PlaneFire") return;
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.ContributeGI);
            foreach (Transform child in t) MarkJungleStatic(child);
        }
    }
}
