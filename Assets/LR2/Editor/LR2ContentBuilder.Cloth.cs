using System.IO;
using LR2.FX;
using LR2.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using static LR2.EditorTools.LR2EditorUtil;

namespace LR2.EditorTools
{
    /// <summary>
    /// B326: the materials of the cloth the wind moves (<see cref="LR2ClothWind"/>): a red range flag, torn olive canvas, a
    /// faded blue tarp and an off-white sheet. HDRP Lit, double-sided, cut out below an alpha of 0.5 where the cloth is torn.
    /// Built here because the Lit shader keeps double-sided and cut-out variants only for materials of the build.
    /// <c>-batchmode -executeMethod LR2.EditorTools.LR2ContentBuilder.BuildClothBatch</c>.
    /// </summary>
    public static partial class LR2ContentBuilder
    {
        public static void BuildClothBatch()
        {
            int code = 0;
            try
            {
                var lib = LoadOrCreate<LR2FxLibrary>("Assets/LR2/Resources/LR2/FXLibrary.asset");
                BuildCloth(lib);
                AssetDatabase.SaveAssets();
                foreach (var m in new[] { lib.clothFlag, lib.clothCanvas, lib.clothTarp, lib.clothSheet })
                {
                    if (m == null) { Debug.LogError("[LR2] B326 cloth material missing"); code = 1; continue; }
                    Debug.Log($"[LR2] B326 cloth {m.name}: shader {m.shader.name}, keywords [{string.Join(" ", m.shaderKeywords)}], cull {(m.HasProperty("_CullMode") ? m.GetFloat("_CullMode").ToString("0") : "-")}");
                }
            }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        private static void BuildCloth(LR2FxLibrary lib)
        {
            const string gen = "Assets/LR2/Generated/FX", res = "Assets/LR2/Resources/LR2/FX";
            Directory.CreateDirectory(gen);
            Directory.CreateDirectory(res);
            lib.clothFlag = ClothMaterial(LR2ClothWind.Kind.RangeFlag, 3260001u, gen + "/T_Cloth_RangeFlag.png", res + "/M_Cloth_RangeFlag.mat", 0.25f);
            lib.clothCanvas = ClothMaterial(LR2ClothWind.Kind.OliveCanvas, 3260002u, gen + "/T_Cloth_Canvas.png", res + "/M_Cloth_Canvas.mat", 0.2f);
            lib.clothTarp = ClothMaterial(LR2ClothWind.Kind.BlueTarp, 3260003u, gen + "/T_Cloth_Tarp.png", res + "/M_Cloth_Tarp.mat", 0.38f);
            lib.clothSheet = ClothMaterial(LR2ClothWind.Kind.Sheet, 3260004u, gen + "/T_Cloth_Sheet.png", res + "/M_Cloth_Sheet.mat", 0.18f);
            EditorUtility.SetDirty(lib);
        }

        private static Material ClothMaterial(LR2ClothWind.Kind kind, uint seed, string texPath, string matPath, float smoothness)
        {
            const int size = 512;
            var tex = SaveBlastTexture(LR2ClothWind.ClothPixels(size, kind, seed), size, texPath, false);
            var m = NewLit(Color.white, smoothness, 0f, tex);
            m.SetFloat("_DoubleSidedEnable", 1f);
            m.SetFloat("_DoubleSidedNormalMode", 1f);   // mirror: the back of the cloth is lit like its front
            m.SetFloat("_AlphaCutoffEnable", 1f);
            m.SetFloat("_AlphaCutoff", 0.5f);
            m.SetFloat("_AlphaCutoffShadow", 0.5f);
            HDMaterial.ValidateMaterial(m);
            return SaveMaterial(m, matPath);
        }
    }
}
