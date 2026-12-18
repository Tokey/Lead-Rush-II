using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using LR2.Rendering;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace LR2.EditorTools
{
    /// <summary>
    /// B279: makes everything the Universal Render Pipeline needs for this game: the three quality levels, the renderer with its features in the
    /// right order, the data of the post processing with our two shaders, and the default volume profile. A player only contains the shader
    /// programs these assets ask for, so they are made here and never changed while the game runs.
    /// Running it again brings existing assets up to date and keeps their guids.
    /// </summary>
    public static class LR2UrpSetup
    {
        private const string Folder = "Assets/LR2/Data/Rendering";
        private const string Package = "Packages/com.unity.render-pipelines.universal/";
        private const string Shaders = "Assets/LR2/Shaders/Urp/";
        private static readonly string[] Levels = { "High Fidelity", "Balanced", "Performant" };

        [MenuItem("LR2/Rendering/Make Pipeline Assets")]
        public static void MakeAssets()
        {
            EnsureFolder(Folder);
            var post = PostData();
            var renderer = Renderer(post);
            var profile = DefaultProfile();
            var assets = new UniversalRenderPipelineAsset[3];
            for (int i = 0; i < 3; i++) assets[i] = Pipeline(Levels[i], i, renderer);
            Use(assets);
            Globals(profile);
            AssetDatabase.SaveAssets();
            Debug.Log("[LR2] URP SETUP: " + string.Join(", ", assets.Select(AssetDatabase.GetAssetPath)) + $"; {renderer.rendererFeatures.Count} features; default profile with {profile.components.Count} parts");
        }

        private static T LoadOrMake<T>(string path, Func<T> make) where T : ScriptableObject
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a != null) return a;
            a = make();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            int cut = folder.LastIndexOf('/');
            EnsureFolder(folder.Substring(0, cut));
            AssetDatabase.CreateFolder(folder.Substring(0, cut), folder.Substring(cut + 1));
        }

        /// <summary>URP's own data with two shaders of ours in it: the colour table with the free tone curve and the last step with sight marks and hot air.</summary>
        private static PostProcessData PostData()
        {
            string path = Folder + "/LR2_PostProcessData.asset";
            if (AssetDatabase.LoadAssetAtPath<PostProcessData>(path) == null) AssetDatabase.CopyAsset(Package + "Runtime/Data/PostProcessData.asset", path);
            var data = AssetDatabase.LoadAssetAtPath<PostProcessData>(path);
            var so = new SerializedObject(data);
            Put(so, "shaders.lutBuilderHdrPS", Load<Shader>(Shaders + "LR2_GradingTable.shader"));
            Put(so, "shaders.uberPostPS", Load<Shader>(Shaders + "LR2_Uber.shader"));
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(data);
            return data;
        }

        private static T Load<T>(string path) where T : UnityEngine.Object
        {
            var o = AssetDatabase.LoadAssetAtPath<T>(path);
            if (o == null) throw new InvalidOperationException("[LR2] URP SETUP: missing " + path);
            return o;
        }

        // ---- renderer ------------------------------------------------------------------------------------------------------------------

        private static UniversalRendererData Renderer(PostProcessData post)
        {
            string path = Folder + "/LR2_Renderer.asset";
            var data = LoadOrMake(path, () => ScriptableObject.CreateInstance<UniversalRendererData>());
            data.postProcessData = post;
            var so = new SerializedObject(data);
            Put(so, "m_RenderingMode", (int)RenderingMode.ForwardPlus);
            Put(so, "m_DepthPrimingMode", (int)DepthPrimingMode.Auto);
            Put(so, "m_CopyDepthMode", (int)CopyDepthMode.AfterOpaques);
            Put(so, "m_IntermediateTextureMode", (int)IntermediateTextureMode.Always);
            Put(so, "m_ShadowTransparentReceive", true);
            so.ApplyModifiedPropertiesWithoutUndo();

            var urp = typeof(UniversalRenderPipeline).Assembly;
            // ours has to be the first one: it hands the look of the map on before the others read it
            var ours = Feature(data, typeof(LR2RenderFeature), "LR2");
            var f = new SerializedObject(ours);
            Put(f, "m_Frame", Load<Shader>(Shaders + "LR2_Frame.shader"));
            Put(f, "m_Table", Load<Shader>(Shaders + "LR2_FGD.shader"));
            Put(f, "m_Sky", Load<Shader>(Shaders + "LR2_Sky.shader"));
            Put(f, "m_SkyFilter", Load<Shader>(Shaders + "LR2_SkyFilter.shader"));
            Put(f, "m_Streak", Load<Shader>(Shaders + "LR2_Streak.shader"));
            Put(f, "m_Exposure", Load<ComputeShader>(Shaders + "LR2_Exposure.compute"));
            Put(f, "m_Contact", Load<ComputeShader>(Shaders + "LR2_ContactShadows.compute"));
            Put(f, "m_CloudNoise", Load<ComputeShader>(Shaders + "LR2_CloudNoise.compute"));
            f.ApplyModifiedPropertiesWithoutUndo();

            Feature(data, urp.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion", true), "Ambient Occlusion");
            Feature(data, urp.GetType("UnityEngine.Rendering.Universal.ScreenSpaceReflectionRendererFeature", true), "Reflections");
            Feature(data, urp.GetType("UnityEngine.Rendering.Universal.SurfaceCacheGIRendererFeature", true), "Bounced Light");
            var decals = new SerializedObject(Feature(data, urp.GetType("UnityEngine.Rendering.Universal.DecalRendererFeature", true), "Decals"));
            Put(decals, "m_Settings.technique", 1);                             // DBuffer: before the light, so a decal is lit like the wall
            Put(decals, "m_Settings.maxDrawDistance", 1000f);
            Put(decals, "m_Settings.decalLayers", false);
            Put(decals, "m_Settings.dBufferSettings.surfaceData", 2);           // colour, normal, metal, occlusion and smoothness
            decals.ApplyModifiedPropertiesWithoutUndo();
            var fog = urp.GetType("UnityEngine.Rendering.Universal.VolumetricFogRendererFeature", false);
            if (fog != null) Feature(data, fog, "Volumetric Fog");
            else Debug.LogWarning("[LR2] URP SETUP: the volumetric fog is not compiled (define VOLUMETRIC_FOG)");

            // the file ids of the features, which URP uses to repair a renderer
            so.Update();
            var list = so.FindProperty("m_RendererFeatures");
            var map = so.FindProperty("m_RendererFeatureMap");
            map.arraySize = list.arraySize;
            for (int i = 0; i < list.arraySize; i++)
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(list.GetArrayElementAtIndex(i).objectReferenceValue, out string _, out long id)) map.GetArrayElementAtIndex(i).longValue = id;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(data);
            return data;
        }

        private static ScriptableRendererFeature Feature(UniversalRendererData data, Type type, string name)
        {
            var have = data.rendererFeatures.FirstOrDefault(x => x != null && x.GetType() == type);
            if (have != null) return have;
            var f = (ScriptableRendererFeature)ScriptableObject.CreateInstance(type);
            f.name = name;
            AssetDatabase.AddObjectToAsset(f, data);
            data.rendererFeatures.Add(f);
            EditorUtility.SetDirty(f);
            EditorUtility.SetDirty(data);
            return f;
        }

        // ---- quality levels ------------------------------------------------------------------------------------------------------------

        private static UniversalRenderPipelineAsset Pipeline(string level, int rank, UniversalRendererData renderer)
        {
            string path = $"{Folder}/LR2_URP_{level.Replace(" ", "")}.asset";
            var a = LoadOrMake(path, () => UniversalRenderPipelineAsset.Create(renderer));
            var so = new SerializedObject(a);
            so.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            Put(so, "m_DefaultRendererIndex", 0);
            Put(so, "m_RequireDepthTexture", true);
            Put(so, "m_RequireOpaqueTexture", false);
            Put(so, "m_SupportsHDR", true);
            Put(so, "m_HDRColorBufferPrecision", (int)HDRColorBufferPrecision._64Bits);
            Put(so, "m_MSAA", 1);
            Put(so, "m_RenderScale", 1f);
            // nothing in the game fades between levels of detail, and its terrain has no holes: half the programs each
            Put(so, "m_EnableLODCrossFade", false);
            Put(so, "m_SupportsTerrainHoles", false);
            // the sun
            Put(so, "m_MainLightRenderingMode", (int)LightRenderingMode.PerPixel);
            Put(so, "m_MainLightShadowsSupported", true);
            Put(so, "m_MainLightShadowmapResolution", rank == 2 ? 2048 : 4096);
            Put(so, "m_MainLightShadowmapDepthBits", (int)DepthBits.Depth32);
            // the lamps
            Put(so, "m_AdditionalLightsRenderingMode", (int)LightRenderingMode.PerPixel);
            Put(so, "m_AdditionalLightsPerObjectLimit", 8);
            Put(so, "m_AdditionalLightShadowsSupported", true);
            Put(so, "m_AdditionalLightsShadowmapResolution", rank == 2 ? 2048 : 4096);
            Put(so, "m_AdditionalLightsShadowResolutionTierLow", 256);
            Put(so, "m_AdditionalLightsShadowResolutionTierMedium", 512);
            Put(so, "m_AdditionalLightsShadowResolutionTierHigh", 1024);
            Put(so, "m_SupportsLightCookies", false);
            Put(so, "m_SupportsLightLayers", true);
            Put(so, "m_MixedLightingSupported", false);
            Put(so, "m_ReflectionProbeBlending", true);
            Put(so, "m_ReflectionProbeBoxProjection", true);
            Put(so, "m_ReflectionProbeAtlas", true);
            // soft shadows that get wider with the distance from what throws them
            Put(so, "m_SoftShadowsSupported", true);
            Put(so, "m_SoftShadowQuality", (int)(rank == 2 ? SoftShadowQuality.Medium : SoftShadowQuality.High));
            Put(so, "m_MainLightShadowsPCSS", rank < 2);
            Put(so, "m_AdditionalLightShadowsPCSS", rank == 0);
            Put(so, "m_ShadowDepthBias", 1f);
            Put(so, "m_ShadowNormalBias", 1f);
            Put(so, "m_ConservativeEnclosingSphere", true);
            // the picture
            Put(so, "m_ColorGradingMode", (int)ColorGradingMode.HighDynamicRange);
            Put(so, "m_ColorGradingLutSize", 32);
            Put(so, "m_SupportScreenSpaceLensFlare", true);
            Put(so, "m_SupportDataDrivenLensFlare", false);
            Put(so, "m_UseAdaptivePerformance", false);
            Put(so, "m_UseSRPBatcher", true);
            Upscalers(so);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(a);
            return a;
        }

        /// <summary>The upscalers the player gets. Which one runs is decided in front of every camera (LR2Upscaling); their options stay empty, so the game may set them.</summary>
        private static void Upscalers(SerializedObject so)
        {
            var list = so.FindProperty("m_UpscalerPriority");
            if (list == null) { Debug.LogWarning("[LR2] URP SETUP: no m_UpscalerPriority"); return; }
            var want = new[] { ("nvidia.dlss4", "Deep Learning Super Sampling 4"), ("unity.stp", "Spatial-Temporal Post-Processing"), ("unity.auto", "Auto (Bilinear or Nearest-Neighbor)") };
            list.arraySize = want.Length;
            for (int i = 0; i < want.Length; i++)
            {
                var e = list.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("upscalerId").stringValue = want[i].Item1;
                e.FindPropertyRelative("upscalerName").stringValue = want[i].Item2;
            }
        }

        private static void Use(UniversalRenderPipelineAsset[] assets)
        {
            GraphicsSettings.defaultRenderPipeline = assets[0];
            var quality = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            var levels = quality.FindProperty("m_QualitySettings");
            for (int i = 0; i < levels.arraySize; i++)
            {
                var l = levels.GetArrayElementAtIndex(i);
                int k = Array.IndexOf(Levels, l.FindPropertyRelative("name").stringValue);
                if (k < 0) continue;
                l.FindPropertyRelative("customRenderPipeline").objectReferenceValue = assets[k];
                l.FindPropertyRelative("realtimeReflectionProbes").boolValue = true;      // HDRP did not ask, URP does
            }
            quality.ApplyModifiedPropertiesWithoutUndo();
            int now = Array.IndexOf(Levels, QualitySettings.names[QualitySettings.GetQualityLevel()]);
            QualitySettings.renderPipeline = assets[Mathf.Max(0, now)];
            // the bounced light reads the vertices of the meshes on the graphics card, and needs every object to keep its own mesh
            EditorGraphicsSettings.defaultMeshBufferTarget = DefaultMeshBufferTarget.Raw;
            PlayerSettings.SetStaticBatchingForPlatform(BuildTarget.StandaloneWindows64, false);
        }

        // ---- default volume profile ----------------------------------------------------------------------------------------------------

        private static VolumeProfile DefaultProfile()
        {
            string path = Folder + "/LR2_DefaultVolume.asset";
            return LoadOrMake(path, () => ScriptableObject.CreateInstance<VolumeProfile>());
        }

        private static void Globals(VolumeProfile profile)
        {
            // every kind of volume component has to be in it: a player knows no other kinds
            VolumeProfileUtils.UpdateGlobalDefaultVolumeProfile<UniversalRenderPipeline>(profile);
            VolumeProfileUtils.EnsureAllOverridesForDefaultProfile(profile);
            var s = GraphicsSettings.GetRenderPipelineSettings<URPDefaultVolumeProfileSettings>();
            if (s != null) s.volumeProfile = profile;
            else Debug.LogError("[LR2] URP SETUP: URP's global settings have no default volume profile");
            var mine = typeof(LR2RenderFeature).Assembly.GetTypes().Where(t => typeof(VolumeComponent).IsAssignableFrom(t) && !t.IsAbstract);
            foreach (var t in mine)
                if (!profile.Has(t)) Debug.LogError("[LR2] URP SETUP: the default profile lacks " + t.Name);
            EditorUtility.SetDirty(profile);
        }

        // ---- materials -----------------------------------------------------------------------------------------------------------------

        /// <summary>Brings the keywords, blending and draw order of every material of ours in line with its values.</summary>
        [MenuItem("LR2/Rendering/Check All Materials")]
        public static void CheckMaterials()
        {
            int known = 0, changed = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (!(o is Material m)) continue;
                    string before = EditorJsonUtility.ToJson(m);
                    if (!LR2Material.ValidateMaterial(m)) continue;
                    known++;
                    if (EditorJsonUtility.ToJson(m) == before) continue;
                    changed++;
                    EditorUtility.SetDirty(m);
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[LR2] URP SETUP: {known} materials of ours, {changed} brought in line");
        }

        // ---- shader graphs of the paid packs -------------------------------------------------------------------------------------------

        private const string PackFolder = "Assets/LR2/Generated/PackShaders";

        /// <summary>
        /// Gives every material that still uses an HDRP shader graph of a pack a shader of ours made from that graph. The shaders are derived from
        /// paid files, so they stay out of git: this writes them again, always with the same guids.
        /// </summary>
        [MenuItem("LR2/Rendering/Port the Material Packs")]
        public static void PortPacks()
        {
            EnsureFolder(PackFolder);
            var users = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            // graphs that were ported before: their shader may be written by a newer version of the tool
            foreach (string file in Directory.GetFiles(PackFolder, "*.shader"))
            {
                string graph = SourceOf(file);
                if (graph != null && File.Exists(graph)) users[graph] = new List<string>();
            }
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null || m.shader == null) continue;
                string graph = AssetDatabase.GetAssetPath(m.shader);
                if (!graph.StartsWith("Assets/", StringComparison.Ordinal) || !graph.EndsWith(".shadergraph", StringComparison.OrdinalIgnoreCase) || !LR2GraphPort.IsHdrpGraph(graph)) continue;
                if (!users.TryGetValue(graph, out var list)) users[graph] = list = new List<string>();
                list.Add(path);
            }
            var names = new Dictionary<string, string>();
            foreach (string graph in users.Keys)
            {
                string name = Path.GetFileNameWithoutExtension(graph);
                // two packs have graphs with the same name: the second one gets the folder of its pack behind it
                if (names.ContainsValue(name)) name += " (" + graph.Split('/')[Mathf.Min(2, graph.Split('/').Length - 2)] + ")";
                names[graph] = name;
            }
            int done = 0, changed = 0;
            foreach (var pair in users)
            {
                string name = names[pair.Key], file = PackFolder + "/" + name + ".shader";
                try
                {
                    var r = LR2GraphPort.Port(pair.Key, LR2Material.PackShaders + name);
                    if (Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2KeepRaw") >= 0) { Directory.CreateDirectory("Logs/PackShaders"); File.WriteAllText("Logs/PackShaders/" + name + ".raw.txt", r.raw); }
                    if (!File.Exists(file) || File.ReadAllText(file) != r.text) File.WriteAllText(file, r.text);
                    if (!File.Exists(file + ".meta")) File.WriteAllText(file + ".meta", "fileFormatVersion: 2\nguid: " + FixedGuid(AssetDatabase.AssetPathToGUID(pair.Key)) + "\nShaderImporter:\n  externalObjects: {}\n  defaultTextures: []\n  nonModifiableTextures: []\n  preprocessorOverride: 0\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n");
                    AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceSynchronousImport);
                    if (r.textures.Count > 0 && AssetImporter.GetAtPath(file) is ShaderImporter importer)
                    {
                        importer.SetDefaultTextures(r.textures.Select(t => t.Key).ToArray(), r.textures.Select(t => t.Value).ToArray());
                        importer.SaveAndReimport();
                    }
                    var shader = AssetDatabase.LoadAssetAtPath<Shader>(file);
                    if (shader == null) throw new InvalidOperationException("not imported: " + file);
                    foreach (string path in pair.Value)
                    {
                        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (!m.isVariant) m.shader = shader;
                        if (!LR2Material.ValidateMaterial(m)) Debug.LogWarning("[LR2] PACK SHADERS: " + path + " still uses " + m.shader.name);
                        EditorUtility.SetDirty(m);
                        changed++;
                    }
                    done++;
                    Debug.Log($"[LR2] PACK SHADERS: {pair.Key} -> {shader.name}{(r.decal ? " (decal)" : "")}, {pair.Value.Count} materials, {r.textures.Count} textures of its own");
                }
                catch (Exception e) { Debug.LogError($"[LR2] PACK SHADERS: {pair.Key}: {e}"); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[LR2] PACK SHADERS: {done} of {users.Count} graphs, {changed} materials changed");
        }

        // the first line of a written shader names the graph it came from
        private static string SourceOf(string file)
        {
            using (var r = new StreamReader(file))
            {
                string line = r.ReadLine() ?? "";
                int a = line.IndexOf(" from ", StringComparison.Ordinal), b = line.IndexOf(".shadergraph", StringComparison.OrdinalIgnoreCase);
                return a < 0 || b < a ? null : line.Substring(a + 6, b - a - 6 + 12);
            }
        }

        private static string FixedGuid(string graph)
        {
            using (var md5 = MD5.Create()) return string.Concat(md5.ComputeHash(Encoding.ASCII.GetBytes("LeadRush2/Urp/Pack/" + graph)).Select(x => x.ToString("x2")));
        }

        /// <summary>HDRP left one hidden helper object in every scene.</summary>
        [MenuItem("LR2/Rendering/Clean Scenes of HDRP")]
        public static void CleanScenes()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/LR2/Scenes" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var gone = new List<string>();
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var c in root.GetComponentsInChildren<MonoBehaviour>(true))
                        if (c != null && c.GetType().FullName.StartsWith("UnityEngine.Rendering.HighDefinition", StringComparison.Ordinal)) { gone.Add(c.GetType().Name); UnityEngine.Object.DestroyImmediate(c); }
                    if (root != null && root.name.StartsWith("StaticLightingSky", StringComparison.Ordinal)) UnityEngine.Object.DestroyImmediate(root);
                }
                RenderSettings.skybox = null;
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log($"[LR2] URP SETUP: {path}: removed {gone.Count} ({string.Join(", ", gone.Distinct())})");
            }
        }

        /// <summary>For the command line: everything in one go.</summary>
        public static void AllBatch()
        {
            MakeAssets();
            PortPacks();
            CheckMaterials();
            CleanScenes();
        }

        // ---- helpers -------------------------------------------------------------------------------------------------------------------

        private static SerializedProperty Find(SerializedObject so, string path)
        {
            var p = so.FindProperty(path);
            if (p == null) Debug.LogError($"[LR2] URP SETUP: {so.targetObject.GetType().Name} has no {path} any more");
            return p;
        }

        private static void Put(SerializedObject so, string path, bool v) { var p = Find(so, path); if (p != null) p.boolValue = v; }
        private static void Put(SerializedObject so, string path, int v) { var p = Find(so, path); if (p != null) p.intValue = v; }
        private static void Put(SerializedObject so, string path, float v) { var p = Find(so, path); if (p != null) p.floatValue = v; }
        private static void Put(SerializedObject so, string path, UnityEngine.Object v) { var p = Find(so, path); if (p != null) p.objectReferenceValue = v; }
    }
}
