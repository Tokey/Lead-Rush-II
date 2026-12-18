using System;
using LR2.Core;
using UnityEditor;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// B213: imports the sky HDRIs in Assets/LR2/Resources/HDRI (CC0 lat-long Radiance files from Poly Haven) as BC6H cubemaps,
    /// and clamps the sun disc (texels brighter than <see cref="LR2SkyCatalog.ClampFor"/>) so the sky does not light the scene
    /// a second time next to the map's directional light. The source files stay unmodified; the clamp is part of the import.
    /// </summary>
    public class LR2HdriImport : AssetPostprocessor
    {
        private const string Folder = "Assets/LR2/Resources/HDRI/";

        private bool IsSkyHdri => assetPath.StartsWith(Folder, StringComparison.OrdinalIgnoreCase)
                                  && (assetPath.EndsWith(".hdr", StringComparison.OrdinalIgnoreCase) || assetPath.EndsWith(".exr", StringComparison.OrdinalIgnoreCase));

        private void OnPreprocessTexture()
        {
            if (!IsSkyHdri) return;
            var ti = (TextureImporter)assetImporter;
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.textureShape = TextureImporterShape.TextureCube;
            s.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;   // lat-long layout
            s.cubemapConvolution = TextureImporterCubemapConvolution.None;     // HDRP convolves the sky itself
            s.seamlessCubemap = true;
            s.mipmapEnabled = true;
            s.sRGBTexture = false;
            s.wrapMode = TextureWrapMode.Clamp;
            s.filterMode = FilterMode.Trilinear;
            ti.SetTextureSettings(s);
            ti.textureCompression = TextureImporterCompression.CompressedHQ;   // BC6H
            ti.maxTextureSize = assetPath.Contains("_8k") ? 8192 : 4096;   // B323: the land photos keep their 8k detail
            ti.isReadable = false;
        }

        private void OnPostprocessCubemap(Cubemap cube)
        {
            if (!IsSkyHdri) return;
            float cap = LR2SkyCatalog.ClampFor(System.IO.Path.GetFileName(assetPath));
            if (cap <= 0f) return;
            long clamped = 0;
            float maxBefore = 0f;
            try
            {
                for (int mip = 0; mip < cube.mipmapCount; mip++)
                {
                    for (int f = 0; f < 6; f++)
                    {
                        var face = (CubemapFace)f;
                        var px = cube.GetPixels(face, mip);
                        bool any = false;
                        for (int i = 0; i < px.Length; i++)
                        {
                            var c = px[i];
                            float lum = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                            if (lum > maxBefore) maxBefore = lum;
                            if (lum <= cap) continue;
                            float k = cap / lum;   // keep the hue, cap the brightness
                            px[i] = new Color(c.r * k, c.g * k, c.b * k, c.a);
                            any = true;
                            if (mip == 0) clamped++;
                        }
                        if (any) cube.SetPixels(px, face, mip);
                    }
                }
                Debug.Log($"[LR2] HDRI import {assetPath}: {cube.width}px faces, {cube.mipmapCount} mips, sun clamp {cap:F1} " +
                          $"(brightest texel {maxBefore:F0}, {clamped} texels clamped on mip 0)");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LR2] HDRI import {assetPath}: sun clamp skipped ({ex.Message}); the sky lights the scene with its sun too");
            }
        }
    }
}
