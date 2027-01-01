using System.Collections.Generic;
using System.IO;
using System.Linq;
using LR2.UI;
using LR2.World;
using LR2.World.Desert;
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
        public const string DesertScenePath = "Assets/LR2/Scenes/LR2_Desert.unity";
        private const string DesertAssets = "Assets/LR2/Generated/Desert";
        private const string DesertNavPath = "Assets/LR2/Scenes/LR2_Desert_NavMesh.asset";
        internal const string DesertMinimapPath = "Assets/LR2/UI/Minimap/Desert_Minimap.png";

        /// <summary>
        /// B432: Editor bake for LR2_Desert. Calls the exact same <see cref="LR2DesertBuild"/> generator used by <c>-lr2Desert</c>
        /// so colliders, names, NavMesh, and landmark silhouettes match 1:1 between trial and baked scene.
        /// </summary>
        public static void BuildDesert()
        {
            var root = BeginExtraMap("Desert", "Assets/LR2/Data/Map/DesertConfig.asset", 432, out var scene);
            Object.DestroyImmediate(_spawns.gameObject);
            Object.DestroyImmediate(_cover.gameObject);
            Object.DestroyImmediate(_tactical.gameObject);
            Object.DestroyImmediate(_decals.gameObject);

            DesertMaterials.Forget();
            string cityTex = Path.GetFullPath("Assets/LR2/Textures/City");
            if (Directory.Exists(cityTex)) DesertMaterials.Folder = cityTex;

            var ctx = LR2DesertBuild.Build(root.transform, true);

            _gameplay = Child(ctx.Gameplay, "Crates");
            foreach (var at in DesertPlan.Crates) AddAmmoCrate(new Vector3(at.x, DesertPlan.GroundY(at.x, at.z), at.z));
            foreach (var at in DesertPlan.GrenadeStations)
            {
                AddGrenadeStation(at);
                PlacePendingGrenadeStation();
            }
            _gameplay = ctx.Gameplay;

            BuildDesertLighting();
            AddMatchSystems(55f);
            var kill = _systems.GetComponentInChildren<KillZone>();
            var so = new SerializedObject(kill);
            so.FindProperty("killHeight").floatValue = DesertPlan.KillY;
            so.ApplyModifiedPropertiesWithoutUndo();

            Physics.SyncTransforms();
            int cover = LR2DesertBuild.AfterGeometry(ctx);

            var surface = root.GetComponent<NavMeshSurface>();
            if (surface.navMeshData != null)
            {
                if (AssetDatabase.LoadAssetAtPath<NavMeshData>(DesertNavPath) != null) AssetDatabase.DeleteAsset(DesertNavPath);
                AssetDatabase.CreateAsset(surface.navMeshData, DesertNavPath);
                EditorUtility.SetDirty(surface);
            }
            else Debug.LogError("[LR2] Desert: no nav mesh was built");

            var map = root.GetComponentInChildren<MinimapData>();
            map.mapTexture = SaveMinimapTexture(map.mapTexture, DesertMinimapPath);

            int saved = SaveDesertAssets(ctx.Root.Cast<Transform>().Where(t => t != _lighting && t != _systems).ToArray());
            MarkDesertStatic(ctx.Root.Find("Environment"));

            EditorSceneManager.SaveScene(scene, DesertScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[LR2] Desert baked: {ctx.Solids} solids, {ctx.Merged} merged meshes, {ctx.Triangles} tris, {cover} cover points, {saved} assets in {DesertAssets}");
        }

        private static void BuildDesertLighting()
        {
            BuildCustomLighting("LR2_Desert_Profile", sunElev: 14f, sunAz: 248f, sunLux: 52000f, sunTemp: 3400f,
                fogMfp: 240f, fogColor: new Color(0.86f, 0.77f, 0.62f), exposureComp: 0.15f, contrast: 15f, saturation: 2f,
                rainDefaultPreset: -1, evMin: 3.0f, evMax: 12.2f,
                hdriAssetPath: "Assets/LR2/Resources/HDRI/citrus_orchard_road_puresky_4k.hdr", skyExposure: 11.8f,
                shadowsTint: new Vector4(1.01f, 0.99f, 0.96f, 0.01f), highlightsTint: new Vector4(1.03f, 0.99f, 0.92f, 0.01f));

            var probe = _lighting.GetComponentInChildren<ReflectionProbe>();
            if (probe != null)
            {
                probe.transform.position = new Vector3(0f, 6f, 0f);
                probe.size = new Vector3(110f, 40f, 100f);
            }
        }

        private static int SaveDesertAssets(params Transform[] parts)
        {
            if (AssetDatabase.IsValidFolder(DesertAssets)) AssetDatabase.DeleteAsset(DesertAssets);
            EnsureFolder(DesertAssets);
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
                AssetDatabase.CreateAsset(v, $"{DesertAssets}/{made++:0000}_{(safe.Length > 60 ? safe.Substring(0, 60) : safe)}{(v is Material ? ".mat" : ".asset")}");
            }

            foreach (var part in parts)
                foreach (var comp in part.GetComponentsInChildren<Component>(true))
                    if (comp != null && !(comp is Transform) && !PrefabUtility.IsPartOfPrefabInstance(comp)) Look(comp);
            return made;
        }

        private static void MarkDesertStatic(Transform t)
        {
            if (t == null) return;
            // Pumpjack beams, market cloths, mast boom event, and burning tank fire animate at runtime.
            if (t.name == "Motion" || t.name == "Cloth" || t.name == "Event_MastBoom" || t.name == "TankFire") return;
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.ContributeGI);
            foreach (Transform child in t) MarkDesertStatic(child);
        }
    }
}
