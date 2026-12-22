using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.Core
{
    /// <summary>
    /// B267 (user 12-16, about the sight mark: "1080p? atleast do 2k/4k"). The dot, the ring and the crosshair of a sight are thin lines.
    /// Drawn with the rest of the scene they go into the smaller picture that DLSS enlarges (about 2000x835 on a 3440x1440 display),
    /// and come out soft. This post process runs behind the upscaler and behind the motion blur and draws them once more at the
    /// full resolution of the display, before bloom and the tone curve, so they keep their look. The pass in the scene is switched off
    /// for that sight (<c>_LR2After</c>) for as long as this one works; if it does not run, the mark is drawn as before.
    /// Registered under Custom Post Process Orders, After Post Process Blurs, in the HDRP global settings.
    /// </summary>
    [Serializable, VolumeComponentMenu("Post-processing/Custom/LR2 Sight Marks")]
    public sealed class LR2SightMarks : CustomPostProcessVolumeComponent, IPostProcessComponent
    {
        private struct Mark { public Renderer renderer; public Material material; public int pass; }

        private static readonly List<Mark> s_marks = new List<Mark>(2);
        private static readonly Dictionary<Material, int> s_passes = new Dictionary<Material, int>();
        private static readonly int AfterId = Shader.PropertyToID("_LR2After"), SizeId = Shader.PropertyToID("_LR2MarkSize");
        private static int s_asked = -10, s_unanswered;
        private static bool s_proven;
        private static readonly HashSet<Renderer> s_marked = new HashSet<Renderer>();
        private static readonly List<Renderer> s_toClear = new List<Renderer>(4);
        private static MaterialPropertyBlock s_block;
        private static bool? s_enabled;

        /// <summary>Scripted runs keep the mark in the scene, as it was when their pictures were taken; -lr2SharpMarks turns this on there.</summary>
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoSharpMarks") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2SharpMarks"));

        /// <summary>True while the mark on the screen comes from here: it has been drawn once and the last frames were answered.</summary>
        public static bool Working => s_proven && s_unanswered < 4;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_marks.Clear(); s_passes.Clear();
            s_asked = -10; s_unanswered = 0; s_proven = false;
            s_marked.Clear(); s_toClear.Clear(); s_enabled = null;
        }

        /// <summary>Asks for the mark on this window in this frame. Called every frame by the gun the player looks through; null = no mark.</summary>
        public static void Show(Renderer window)
        {
            if (!Enabled) return;
            if (s_asked != Time.frameCount) { s_asked = Time.frameCount; s_marks.Clear(); }
            var material = window != null ? window.sharedMaterial : null;
            int pass = -1;
            if (material != null && !s_passes.TryGetValue(material, out pass)) s_passes[material] = pass = material.FindPass("MarkAfter");
            if (pass >= 0) { s_marks.Add(new Mark { renderer = window, material = material, pass = pass }); s_unanswered++; }
            SceneMark(pass >= 0 && Working ? window : null);
        }

        /// <summary>Switches the mark in the scene off for active windows, and on again for windows no longer asked for, and for all of
        /// them once this post process stops answering.</summary>
        private static void SceneMark(Renderer off)
        {
            s_block ??= new MaterialPropertyBlock();
            if (off != null && s_marked.Add(off)) Set(off, 1f);
            s_toClear.Clear();
            foreach (var r in s_marked)
            {
                if (r == null) { s_toClear.Add(r); continue; }
                bool stillWanted = false;
                for (int i = 0; Working && i < s_marks.Count; i++) if (s_marks[i].renderer == r) { stillWanted = true; break; }
                if (!stillWanted) s_toClear.Add(r);
            }
            for (int i = 0; i < s_toClear.Count; i++)
            {
                var r = s_toClear[i];
                s_marked.Remove(r);
                if (r != null) Set(r, 0f);
            }
        }

        private static void Set(Renderer r, float value)
        {
            r.GetPropertyBlock(s_block);
            s_block.SetFloat(AfterId, value);
            r.SetPropertyBlock(s_block);
        }

        public override CustomPostProcessInjectionPoint injectionPoint => CustomPostProcessInjectionPoint.AfterPostProcessBlurs;
        public override bool visibleInSceneView => false;

        public bool IsActive()
        {
            if (s_marks.Count > 0 && Time.frameCount - s_asked <= 1) return true;
            if (s_marked.Count > 0 && Time.frameCount - s_asked > 1)
            {
                s_block ??= new MaterialPropertyBlock();
                foreach (var r in s_marked) if (r != null) Set(r, 0f);
                s_marked.Clear();   // nobody looks through it now (killcam, menu)
            }
            return false;
        }

        public override void Render(CommandBuffer cmd, HDCamera camera, RTHandle source, RTHandle destination)
        {
            HDUtils.BlitCameraTexture(cmd, source, destination);
            if (camera.camera.targetTexture != null && camera.camera.cameraType == CameraType.Game && camera.camera != Camera.main) return;
            var size = destination.rtHandleProperties.currentViewportSize;
            cmd.SetGlobalVector(SizeId, new Vector4(size.x, size.y, 1f / Mathf.Max(1f, size.x), 1f / Mathf.Max(1f, size.y)));
            CoreUtils.SetRenderTarget(cmd, destination);
            cmd.SetViewport(new Rect(0f, 0f, size.x, size.y));
            foreach (var m in s_marks)
                if (m.renderer != null && m.renderer.enabled && m.renderer.gameObject.activeInHierarchy) cmd.DrawRenderer(m.renderer, m.material, 0, m.pass);
            s_unanswered = 0;
            s_proven = true;
        }
    }
}
