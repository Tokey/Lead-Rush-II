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
    /// The photos with their land get grey ground deep under the horizon, where nobody sees it: a sunlit autumn field there lit the
    /// thick clouds from below in mustard yellow (red 0.158, blue 0.060; now 0.152 and 0.123). After a change here, change the
    /// userData of the .hdr.meta files, or Unity keeps the old import.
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

        private const float GreyFrom = -8f, GreyTo = -25f;                      // degrees over the horizon
        private static readonly Color Stone = new Color(1.0357f, 0.9958f, 0.9361f);   // luminance 1

        private void GreyGround(Cubemap cube)
        {
            double sky = 0, land = 0;
            for (int mip = 0; mip < cube.mipmapCount; mip++)
                for (int f = 0; f < 6; f++)
                {
                    var face = (CubemapFace)f;
                    if (face == CubemapFace.PositiveY) continue;
                    var px = cube.GetPixels(face, mip);
                    int n = Mathf.Max(1, cube.width >> mip);
                    for (int row = 0; row < n; row++)
                        for (int col = 0; col < n; col++)
                        {
                            float s = (col + 0.5f) / n * 2f - 1f, t = (row + 0.5f) / n * 2f - 1f;
                            // the rows of a side face go from the top down; the bottom face has its middle straight under the eye
                            float y = face == CubemapFace.NegativeY ? -1f : -t, flat = face == CubemapFace.NegativeY ? Mathf.Sqrt(s * s + t * t) : Mathf.Sqrt(1f + s * s);
                            var c = px[row * n + col];
                            if (mip == 0 && face != CubemapFace.NegativeY) { float l = c.r + c.g + c.b; if (y > 0f) sky += l; else land += l; }
                            float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(GreyFrom, GreyTo, Mathf.Atan2(y, flat) * Mathf.Rad2Deg));
                            if (w <= 0f) continue;
                            float lum = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                            px[row * n + col] = new Color(Mathf.Lerp(c.r, lum * Stone.r, w), Mathf.Lerp(c.g, lum * Stone.g, w), Mathf.Lerp(c.b, lum * Stone.b, w), c.a);
                        }
                    cube.SetPixels(px, face, mip);
                }
            // the sky must be the brighter half, or the rows go the other way
            Debug.Log($"[LR2] HDRI import {assetPath}: grey ground under {GreyFrom} deg, light in the upper half {sky:G3}, in the lower half {land:G3}" + (sky < land ? " PROBLEM: upside down" : ""));
        }

        private void OnPostprocessCubemap(Cubemap cube)
        {
            if (!IsSkyHdri) return;
            if (assetPath.Contains("_8k")) GreyGround(cube);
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
