using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Debug = UnityEngine.Debug;
using static LR2.EditorTools.LR2EditorUtil;

namespace LR2.EditorTools
{
    /// <summary>
    /// The soldiers' pictures drawn by Tools/uniforms from the SWAT model itself: camouflage at true scale, gear, gloves, boots,
    /// goggles and the faces, with their own masks and relief. None of these materials glows. The builder runs the tool (Python 3
    /// with numpy, scipy and Pillow); without it, or with <c>-lr2NoSoldierLook</c>, the older pictures are painted as before.
    /// </summary>
    public static partial class LR2ContentBuilder
    {
        private static bool SoldierLookOff => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-lr2NoSoldierLook") >= 0;
        private const string FaceVariantDir = "Assets/LR2/Resources/LR2/Soldiers";

        /// <summary>Decal layers on in every HDRP asset, so a wound decal can be kept to the soldiers (LR2SoldierBlood) and does not
        /// also print on a wall or the ground behind them.</summary>
        private static void ConfigureDecalLayers()
        {
            foreach (var g in AssetDatabase.FindAssets("t:HDRenderPipelineAsset", new[] { "Assets/Settings" }))
            {
                var asset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(g));
                if (asset == null) continue;
                var so = new SerializedObject(asset);
                var p = so.FindProperty("m_RenderPipelineSettings.supportDecalLayers");
                if (p == null) throw new System.InvalidOperationException("[LR2] no decal layer setting in " + asset.name);
                if (p.boolValue) continue;
                p.boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
                Debug.Log("[LR2] decal layers on: " + asset.name);
            }
        }

        /// <summary>False only when the new look is switched off. A tool that cannot run stops the build with an error: going on
        /// quietly would put the old pictures into a player that is meant to have the new ones.</summary>
        private static bool DrawSoldierPictures(string dir)
        {
            if (SoldierLookOff) return false;
            string script = Path.GetFullPath("Tools/uniforms/gen_uniforms.py");
            string model = Path.GetFullPath(DemoDir + "/Meshes/Character/MixamoSwat");
            if (!File.Exists(script)) throw PicturesFailed("there is no " + script);
            var began = System.DateTime.UtcNow.AddSeconds(-5);
            var start = new ProcessStartInfo("py", $"-3 \"{script}\" --model \"{model}\" --out \"{Path.GetFullPath(dir)}\" --size {UniformSize}")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            Process p;
            try { p = Process.Start(start); }
            catch (System.Exception e) { throw PicturesFailed("Python did not start (py -3): " + e.Message); }
            using (p)
            {
                var output = p.StandardOutput.ReadToEndAsync();
                var errors = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(60 * 60 * 1000)) { p.Kill(); throw PicturesFailed("the tool took over an hour"); }
                if (p.ExitCode != 0) throw PicturesFailed($"the tool ended with {p.ExitCode} (needs numpy, scipy, Pillow and about 9 GB of memory)\n{errors.Result}");
                Debug.Log("[LR2] soldier pictures\n" + output.Result);
            }
            // pictures left over from an earlier run do not count
            foreach (var name in DrawnFiles())
            {
                var file = new FileInfo($"{dir}/{name}.png");
                if (!file.Exists || file.LastWriteTimeUtc < began) throw PicturesFailed("the tool did not write " + file.Name);
            }
            return true;
        }

        private static System.Exception PicturesFailed(string why) =>
            new System.InvalidOperationException("[LR2] soldier pictures: " + why + ". (-lr2NoSoldierLook builds with the old pictures.)");

        private static System.Collections.Generic.IEnumerable<string> DrawnFiles()
        {
            foreach (var set in new[] { "Uniform_Allied_NavyBlue", "Uniform_Enemy_DesertCrimson", "FaceMask_GhostSkull", "FaceMask_EnemyMarauder",
                         "Face_Allied_Plain", "Face_Allied_Shemagh", "Face_Enemy_Plain", "Face_Enemy_Shemagh" })
            {
                yield return "T_" + set;
                yield return "T_" + set + "_Mask";
            }
            yield return "T_Uniform_Normal";
            yield return "T_Face_Normal_Knit";
            yield return "T_Face_Normal_Shemagh";
        }

        private static Texture2D ImportPicture(string path, int size, bool colour, bool normal)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(path) is TextureImporter imp)
            {
                imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                imp.sRGBTexture = colour;
                imp.alphaIsTransparency = false;
                imp.mipmapEnabled = true;
                imp.streamingMipmaps = true;
                imp.anisoLevel = 8;
                imp.maxTextureSize = size;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SaveAndReimport();
            }
            var picture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (picture == null) throw PicturesFailed("Unity could not import " + path);
            return picture;
        }

        /// <summary>A material of the pictures <paramref name="set"/> (colour and _Mask) and the relief <paramref name="normal"/>.</summary>
        private static Material DrawnMaterial(Material src, string dir, string matName, string set, string normal, int size, string matPath)
        {
            var colour = ImportPicture($"{dir}/{set}.png", size, true, false);
            var m = ConfigureCharacterVisibilityMaterial(src, matName, colour, 0.28f, 0f, 1f);
            var relief = ImportPicture($"{dir}/{normal}.png", 4096, false, true);
            if (relief != null)
            {
                m.SetTexture("_NormalMap", relief);
                if (m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", relief);
            }
            var mask = ImportPicture($"{dir}/{set}_Mask.png", 2048, false, false);
            if (mask != null) UseWearMask(m, mask);
            if (matName.StartsWith("Uniform_", System.StringComparison.Ordinal) && FabricDetail(dir) is Texture2D fabric)
            {
                m.SetTexture("_DetailMap", fabric);
                m.SetTextureScale("_DetailMap", new Vector2(FabricTiles, FabricTiles));
                m.SetFloat("_UVDetail", 0f);
                m.SetFloat("_DetailAlbedoScale", 1f);
                m.SetFloat("_DetailNormalScale", 0.55f);
                m.SetFloat("_DetailSmoothnessScale", 1f);
            }
            HDMaterial.ValidateMaterial(m);
            return SaveMaterial(m, matPath);
        }

        /// <summary>The four materials of <see cref="BuildMilitaryGear"/> in the same order, and the further faces the game picks by
        /// name from Resources (LR2SoldierLook).</summary>
        private static Material[] DrawnGear(Material body, Material head, string dir)
        {
            var gear = new[]
            {
                DrawnMaterial(body, dir, "Uniform_Allied_NavyBlue", "T_Uniform_Allied_NavyBlue", "T_Uniform_Normal", UniformSize, $"{dir}/M_Uniform_Allied_NavyBlue.mat"),
                DrawnMaterial(body, dir, "Uniform_Enemy_DesertCrimson", "T_Uniform_Enemy_DesertCrimson", "T_Uniform_Normal", UniformSize, $"{dir}/M_Uniform_Enemy_DesertCrimson.mat"),
                DrawnMaterial(head, dir, "FaceMask_GhostSkull", "T_FaceMask_GhostSkull", "T_Face_Normal_Knit", 2048, $"{dir}/M_FaceMask_GhostSkull.mat"),
                DrawnMaterial(head, dir, "FaceMask_EnemyMarauder", "T_FaceMask_EnemyMarauder", "T_Face_Normal_Knit", 2048, $"{dir}/M_FaceMask_EnemyMarauder.mat"),
            };
            EnsureFolder(FaceVariantDir);
            foreach (var side in new[] { "Allied", "Enemy" })
                foreach (var wear in new[] { "Plain", "Shemagh" })
                    DrawnMaterial(head, dir, $"FaceMask_{side}_{wear}", $"T_Face_{side}_{wear}", wear == "Plain" ? "T_Face_Normal_Knit" : "T_Face_Normal_Shemagh",
                        2048, $"{FaceVariantDir}/M_FaceMask_{side}_{wear}.mat");
            return gear;
        }
    }
}
