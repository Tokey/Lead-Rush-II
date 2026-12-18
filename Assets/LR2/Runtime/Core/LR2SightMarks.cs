using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Core
{
    /// <summary>
    /// B267 (user 12-16, about the sight mark: "1080p? atleast do 2k/4k"). The dot, the ring and the crosshair of a sight are thin lines.
    /// Drawn with the rest of the scene they go into the smaller picture that DLSS enlarges (about 2000x835 on a 3440x1440 display),
    /// and come out soft. <see cref="LR2.Rendering.LR2MarkPass"/> draws them at the full resolution of the display; the last step of the post
    /// processing lays them over the enlarged picture, behind the motion blur and before the tone curve, so they keep their look. The pass
    /// in the scene is switched off for that sight (<c>_LR2After</c>) for as long as this works; if it does not run, the mark is drawn as before.
    /// </summary>
    public static class LR2SightMarks
    {
        private struct Mark { public Renderer renderer; public Material material; public int pass; }

        private static readonly List<Mark> s_marks = new List<Mark>(2);
        private static readonly Dictionary<Material, int> s_passes = new Dictionary<Material, int>();
        private static readonly int AfterId = Shader.PropertyToID("_LR2After");
        private static int s_asked = -10, s_unanswered;
        private static bool s_proven;
        private static Renderer s_marked;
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
            s_marked = null; s_enabled = null;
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

        /// <summary>Switches the mark in the scene off for one window, and on again for the one before.</summary>
        private static void SceneMark(Renderer off)
        {
            if (s_marked == off) return;
            s_block ??= new MaterialPropertyBlock();
            if (s_marked != null) Set(s_marked, 0f);
            if (off != null) Set(off, 1f);
            s_marked = off;
        }

        private static void Set(Renderer r, float value)
        {
            r.GetPropertyBlock(s_block);
            s_block.SetFloat(AfterId, value);
            r.SetPropertyBlock(s_block);
        }

        /// <summary>Does this camera need the mark? Not the camera behind the lens of a scope, and nobody in the killcam or the menu.</summary>
        internal static bool WantedBy(Camera camera)
        {
            if (s_marks.Count > 0 && Time.frameCount - s_asked <= 1)
                return camera.cameraType == CameraType.Game && (camera.targetTexture == null || camera == Camera.main);
            if (s_marked != null && Time.frameCount - s_asked > 1) SceneMark(null);
            return false;
        }

        internal static void Draw(RasterCommandBuffer cmd)
        {
            foreach (var m in s_marks)
                if (m.renderer != null && m.renderer.enabled && m.renderer.gameObject.activeInHierarchy) cmd.DrawRenderer(m.renderer, m.material, 0, m.pass);
            s_unanswered = 0;
            s_proven = true;
        }
    }
}
