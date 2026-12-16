// UNITY WRAPPER (editor only). NOT compiled by the console harness.
// Turns the Color32[] results of LR2FxTextures into PNG assets with the import settings each one needs.
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LR2.EditorTools
{
    public static class LR2FxTexturesUnity
    {
        public enum Kind { ColorAlpha, LightAlpha, NormalMap }

        /// <summary>Generates every effect texture into folder (e.g. "Assets/LR2/Generated/FX") and returns nothing; load by path.</summary>
        public static void BuildAll(string folder)
        {
            Save(LR2FxTextures.MuzzleFlashAtlas(), folder + "/T_MuzzleFlashAtlas.png", Kind.ColorAlpha);   // 4x4, additive; row A = top row
            Save(LR2FxTextures.SmokeAtlas(), folder + "/T_SmokeAtlas.png", Kind.LightAlpha);               // 8x8, R/G/B = light right/top/front
            Save(LR2FxTextures.GasAtlas(), folder + "/T_GasAtlas.png", Kind.LightAlpha);                   // 4x4 different puffs, like smoke
            Save(LR2FxTextures.WispAtlas(), folder + "/T_WispAtlas.png", Kind.ColorAlpha);                 // 4x4, alpha strand
            Save(LR2FxTextures.SparkStreak(), folder + "/T_SparkStreak.png", Kind.ColorAlpha, false);      // head at +x
            Save(LR2FxTextures.DebrisAtlas(), folder + "/T_DebrisAtlas.png", Kind.ColorAlpha);             // 4x4 chips
            Save(LR2FxTextures.DustAtlas(), folder + "/T_DustAtlas.png", Kind.LightAlpha);                 // 4x4, like smoke
            var holes = LR2FxTextures.BulletHoleAtlas();
            Save(holes.Width, holes.Height, holes.Color, folder + "/T_BulletHoleAtlas.png", Kind.ColorAlpha);
            Save(holes.Width, holes.Height, holes.Normal, folder + "/T_BulletHoleAtlas_N.png", Kind.NormalMap);
            Save(LR2FxTextures.ScorchDecal(), folder + "/T_ScorchDecal.png", Kind.ColorAlpha);
            Save(LR2FxTextures.ShockRing(), folder + "/T_ShockRing_N.png", Kind.NormalMap);
            Save(LR2FxTextures.HeatGlowRamp(), folder + "/T_HeatGlowRamp.png", Kind.ColorAlpha, false);    // 256x1, no mips, no alpha use
            AssetDatabase.SaveAssets();
        }

        public static Texture2D Save(FxImage img, string path, Kind kind, bool mips = true)
        {
            return Save(img.Width, img.Height, img.Pixels, path, kind, mips);
        }

        public static Texture2D Save(int w, int h, Color32[] px, string path, Kind kind, bool mips = true)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, kind == Kind.NormalMap);
            tex.SetPixels32(px);   // row 0 = bottom, same as the generator
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.wrapMode = TextureWrapMode.Clamp;             // atlases: never wrap into the next frame
            imp.filterMode = FilterMode.Bilinear;
            imp.mipmapEnabled = mips;
            imp.maxTextureSize = 2048;
            // 1xN ramps and the 64..256 px strips must stay uncompressed (4x4 block compression ruins a 256x1 gradient);
            // atlases use high quality compression (BC7) so the three light channels of smoke/dust do not get DXT5 chroma blocking.
            imp.textureCompression = (w >= 64 && h >= 64) ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
            imp.npotScale = TextureImporterNPOTScale.None;
            if (kind == Kind.NormalMap)
            {
                imp.textureType = TextureImporterType.NormalMap;   // linear; Unity packs it itself (BC5 on desktop). Generator writes +Y up (OpenGL), which is what Unity expects.
                imp.sRGBTexture = false;
                imp.alphaSource = TextureImporterAlphaSource.None;
            }
            else
            {
                imp.textureType = TextureImporterType.Default;
                // ColorAlpha: sRGB colour + transparency. LightAlpha (smoke/dust): RGB is lighting DATA, keep it
                // sRGB-off so the three light channels are not gamma-curved when the shader reads them.
                imp.sRGBTexture = kind == Kind.ColorAlpha;
                imp.alphaSource = TextureImporterAlphaSource.FromInput;
                imp.alphaIsTransparency = true;                  // dilates colour into transparent texels, avoids dark fringes
            }
            if (mips) imp.mipMapsPreserveCoverage = false;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
#endif
