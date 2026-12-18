using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>For looking for faults: <c>-lr2UrpLog</c> writes every second, for every camera, what the render steps of ours worked with.</summary>
    internal static class LR2RenderLog
    {
        internal static readonly bool On = Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2UrpLog") >= 0;
        private static readonly Dictionary<Camera, int> s_last = new Dictionary<Camera, int>();
        private static readonly Vector4[] s_state = new Vector4[1];

        internal static void Tell(Camera camera, LR2Eye eye, in LR2VolumeBridge.Eye values, Material sky)
        {
            if (s_last.TryGetValue(camera, out int last) && Time.frameCount - last < 60) return;
            s_last[camera] = Time.frameCount;
            var t = new StringBuilder("[LR2] URP LOG ").Append(camera.name).Append(" frame ").Append(Time.frameCount);
            t.Append(": eye ").Append(values.measured ? "measured" : "fixed").Append(" start ").Append(values.start.ToString("0.0")).Append(" range ").Append(values.min.ToString("0.0")).Append("..").Append(values.max.ToString("0.0")).Append(" comp ").Append(values.compensation.ToString("0.00"));
            if (eye != null && eye.State != null) { eye.State.GetData(s_state); t.Append(" state EV ").Append(s_state[0].x.ToString("0.00")).Append(" factor ").Append(s_state[0].y.ToString("0.######")); }
            t.Append("; _EXPOSURE ").Append(Shader.IsKeywordEnabled("_EXPOSURE"));
            var sun = RenderSettings.sun;
            t.Append("; sun ").Append(sun == null ? "none" : $"{sun.name} {sun.intensity:0} {sun.color} {sun.lightUnit} on {sun.isActiveAndEnabled} down {sun.transform.forward.y:0.00}");
            var box = RenderSettings.skybox;
            t.Append("; skybox ").Append(box == null ? "none" : $"{box.name} ({box.shader.name}, usable {box.shader.isSupported}, ours {box == sky})");
            if (sky != null) t.Append(" cube ").Append(sky.GetTexture("_SkyCube")).Append(" tint ").Append(sky.GetVector("_SkyTint").x.ToString("0"));
            var sh = RenderSettings.ambientProbe;
            t.Append($"; ambient mode {RenderSettings.ambientMode} x{RenderSettings.ambientIntensity:0.00} L0 {sh[0, 0]:0.0} {sh[1, 0]:0.0} {sh[2, 0]:0.0}");
            t.Append("; mirrored ").Append(RenderSettings.customReflectionTexture).Append(" default ").Append(ReflectionProbe.defaultTexture);
            t.Append("; light params ").Append(Shader.GetGlobalVector("_LR2LightParams")).Append("; clear ").Append(camera.clearFlags);
            t.Append("; target ").Append(camera.targetTexture != null ? camera.targetTexture.width + "x" + camera.targetTexture.height + " " + camera.targetTexture.graphicsFormat : "screen");
            Debug.Log(t.ToString());
        }
    }
}
