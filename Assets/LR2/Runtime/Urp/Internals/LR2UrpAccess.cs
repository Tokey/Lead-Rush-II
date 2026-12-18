using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace UnityEngine.Rendering.Universal
{
    /// <summary>
    /// The few parts of URP that our render feature needs and that URP keeps to itself. This folder is compiled into URP's own assembly
    /// (see the .asmref next to this file); nothing else of the game belongs here.
    /// </summary>
    public static class LR2UrpAccess
    {
        /// <summary>The 1 x 1 texture with the exposure of the picture that is being made. Not valid when URP runs without exposure.</summary>
        public static TextureHandle Exposure(UniversalResourceData r) => r.exposureMultiplier;

        /// <summary>Projection as the graphics card gets it. jitter: with the shift of the temporal smoothing.</summary>
        public static Matrix4x4 Projection(UniversalCameraData c, bool intoTexture, bool jitter) =>
            GL.GetGPUProjectionMatrix(jitter ? c.GetProjectionMatrix() : c.GetProjectionMatrixNoJitter(), intoTexture);

        /// <summary>Width and height the picture is drawn with before any upscaling.</summary>
        public static Vector2Int Size(UniversalCameraData c) => new Vector2Int(c.scaledWidth, c.scaledHeight);

        /// <summary>Shift of the temporal smoothing in clip space.</summary>
        public static Vector2 Jitter(UniversalCameraData c) => c.jitter;

        /// <summary>
        /// URP draws the whole picture of a camera with a target texture in the format of that texture (its own comment calls that incorrect). With
        /// 8 bits everything brighter than white would be cut off before the exposure, the bloom and the tone curve have seen it. Called before the
        /// textures of the picture are made.
        /// </summary>
        public static void KeepRange(in CameraData data)
        {
            var c = data.universalCameraData;
            if (c.camera.targetTexture == null || !c.isHdrEnabled || GraphicsFormatUtility.IsHDRFormat(c.cameraTargetDescriptor.graphicsFormat)) return;
            c.cameraTargetDescriptor.graphicsFormat = UniversalRenderPipeline.MakeRenderTextureGraphicsFormat(true, c.hdrColorBufferPrecision, false);
        }

        // ---- pictures of single steps, for looking for faults

        public static TextureHandle Reflections(UniversalResourceData r) => r.ssrTexture;
        public static TextureHandle BouncedLight(UniversalResourceData r) => r.irradianceTexture;
        public static TextureHandle FogColumns(ContextContainer frame)
        {
#if VOLUMETRIC_FOG
            return frame.Contains<VolumetricFogFrameData>() ? frame.Get<VolumetricFogFrameData>().fogColumns : TextureHandle.nullHandle;
#else
            return TextureHandle.nullHandle;
#endif
        }

        // ---- upscalers: one is active for the whole pipeline

        /// <summary>False until the pipeline has been made.</summary>
        public static bool HasUpscalers => UniversalRenderPipeline.upscaling != null;

        /// <summary>Is this upscaler built in, and does it run on this card?</summary>
        public static bool HasUpscaler(string id)
        {
            var u = UniversalRenderPipeline.upscaling?.GetIUpscalerById(id);
            return u != null && u.isSupportedOnDevice;
        }

        /// <summary>The settings of an upscaler, or null. They belong to the running pipeline, not to an asset.</summary>
        public static UpscalerOptions UpscalerOptions(string id)
        {
            var u = UniversalRenderPipeline.upscaling?.GetIUpscalerById(id);
            return u == null ? null : UniversalRenderPipeline.upscaling.GetGlobalOptions(u);
        }

        public static void UseUpscaler(string id) => UniversalRenderPipeline.upscaling?.SetActiveUpscaler(id);

        /// <summary>True when the smoothing or the upscaler needs a camera without memory of the last picture.</summary>
        public static bool HistoryReset(UniversalCameraData c) => c.resetHistory;
    }
}
