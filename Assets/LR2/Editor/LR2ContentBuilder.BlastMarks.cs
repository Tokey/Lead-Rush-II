using System.IO;
using LR2.FX;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using static LR2.EditorTools.LR2EditorUtil;

namespace LR2.EditorTools
{
    /// <summary>
    /// B220: the decals a blast leaves (see <see cref="LR2BlastScorch"/>): the soot of a grenade and of a fuel blast, and the pit
    /// a grenade blows into the floor, light on hard ground and dark in soil. The textures come from the same code the game
    /// would use without them; here they are saved at 512 px, and the pit gets its normal map. Built as materials because the
    /// HDRP decal shader keeps normal mapping only in variants a material of the build uses.
    /// <c>-batchmode -executeMethod LR2.EditorTools.LR2ContentBuilder.BuildBlastMarksBatch</c>.
    /// </summary>
    public static partial class LR2ContentBuilder
    {
        private const int BlastMarkSize = 512;

        public static void BuildBlastMarksBatch()
        {
            int code = 0;
            try
            {
                var lib = LoadOrCreate<LR2FxLibrary>("Assets/LR2/Resources/LR2/FXLibrary.asset");
                BuildBlastMarks(lib);
                AssetDatabase.SaveAssets();
                foreach (var m in new[] { lib.blastScorch, lib.fuelScorch, lib.blastCrater, lib.blastCraterSoil })
                {
                    if (m == null) { Debug.LogError("[LR2] B220 blast mark material missing"); code = 1; continue; }
                    Debug.Log($"[LR2] B220 blast mark {m.name}: shader {m.shader.name}, colour map {(m.GetTexture("_BaseColorMap") != null ? "yes" : "no")}, " +
                              $"normal map {(m.HasProperty("_NormalMap") && m.GetTexture("_NormalMap") != null ? "yes" : "no")}, keywords [{string.Join(" ", m.shaderKeywords)}]");
                }
            }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        private static void BuildBlastMarks(LR2FxLibrary lib)
        {
            const string gen = "Assets/LR2/Generated/FX", res = "Assets/LR2/Resources/LR2/FX";
            Directory.CreateDirectory(gen);
            Directory.CreateDirectory(res);
            int size = BlastMarkSize;
            var frag = SaveBlastTexture(LR2BlastScorch.ScorchPixels(size, false, 2200001u), size, gen + "/T_BlastScorch.png", false);
            var fuel = SaveBlastTexture(LR2BlastScorch.ScorchPixels(size, true, 2200002u), size, gen + "/T_FuelScorch.png", false);
            var pitColour = LR2BlastScorch.CraterPixels(size, 2200003u, out var pitNormal);
            var pit = SaveBlastTexture(pitColour, size, gen + "/T_BlastPit.png", false);
            var pitN = SaveBlastTexture(pitNormal, size, gen + "/T_BlastPit_Normal.png", true);
            lib.blastScorch = SaveMaterial(SootDecal(frag), res + "/M_FX_BlastScorch.mat");
            lib.fuelScorch = SaveMaterial(SootDecal(fuel), res + "/M_FX_FuelScorch.mat");
            lib.blastCrater = SaveMaterial(PitDecal(pit, pitN, new Color(0.56f, 0.54f, 0.51f, 1f)), res + "/M_FX_BlastPit.mat");   // fresh broken concrete
            lib.blastCraterSoil = SaveMaterial(PitDecal(pit, pitN, new Color(0.17f, 0.14f, 0.11f, 1f)), res + "/M_FX_BlastPitSoil.mat");
            EditorUtility.SetDirty(lib);
        }

        private static void Affect(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }

        /// <summary>Soot: colour and smoothness only, drawn over the pit (draw order 1).</summary>
        private static Material SootDecal(Texture tex)
        {
            var m = NewDecal(tex, Color.white);
            Affect(m, "_AffectAlbedo", 1f); Affect(m, "_AffectNormal", 0f); Affect(m, "_AffectMetal", 1f);
            Affect(m, "_AffectSmoothness", 1f); Affect(m, "_AffectAO", 0f); Affect(m, "_AffectEmission", 0f);
            Affect(m, "_DecalBlend", 1f); Affect(m, "_Smoothness", 0.05f); Affect(m, "_Metallic", 0f);
            Affect(m, "_MaskBlendSrc", 0f);   // 0 = the alpha of the colour map (hud16: with 1 and no mask map the whole box went matt)
            if (m.HasProperty("_DrawOrder")) m.SetInt("_DrawOrder", 1);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        /// <summary>The pit: colour, normal and smoothness, the normal's strength taken from the colour's alpha.</summary>
        private static Material PitDecal(Texture colour, Texture normal, Color tint)
        {
            var m = NewDecal(colour, tint);
            m.SetTexture("_NormalMap", normal);
            Affect(m, "_AffectAlbedo", 1f); Affect(m, "_AffectNormal", 1f); Affect(m, "_AffectMetal", 1f);
            Affect(m, "_AffectSmoothness", 1f); Affect(m, "_AffectAO", 0f); Affect(m, "_AffectEmission", 0f);
            Affect(m, "_DecalBlend", 1f); Affect(m, "_Smoothness", 0.12f); Affect(m, "_Metallic", 0f);
            Affect(m, "_NormalBlendSrc", 0f); Affect(m, "_MaskBlendSrc", 0f);
            if (m.HasProperty("_DrawOrder")) m.SetInt("_DrawOrder", 0);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        private static Texture2D SaveBlastTexture(Color32[] px, int size, string path, bool normalMap)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false, normalMap);
            t.SetPixels32(px);
            t.Apply(false);
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !normalMap;
            imp.alphaSource = normalMap ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = !normalMap;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 8;
            imp.maxTextureSize = size;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
