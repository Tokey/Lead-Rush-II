using System;
using System.Globalization;
using System.Text;
using LR2.Core;
using LR2.FX;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// <c>-lr2HazeWatch</c>: reads the maps of the ground fog back after every step and logs each frame in which one of them, or anything that
    /// was handed to the shader, holds a number that is none. Such a frame shows the floor pure black (1 January 2027). Slow: only for a search.
    /// </summary>
    public sealed partial class LR2GroundHaze
    {
        private static bool? s_watch;
        private static bool Watching => s_watch ??= LR2RunFlags.HasFlag("-lr2HazeWatch");
        private int _bad;

        private static bool Odd(float x) => float.IsNaN(x) || float.IsInfinity(x);
        private static bool Odd(Vector4 v) => Odd(v.x) || Odd(v.y) || Odd(v.z) || Odd(v.w);

        private static void Look(StringBuilder s, string name, Vector4[] a, int n)
        {
            for (int i = 0; i < n; i++) if (Odd(a[i])) s.Append(' ').Append(name).Append('[').Append(i).Append("]=").Append(a[i].ToString("R", CultureInfo.InvariantCulture));
        }

        private static void Look(StringBuilder s, string name, RenderTexture t)
        {
            var r = AsyncGPUReadback.Request(t, 0, TextureFormat.RGBAFloat);
            r.WaitForCompletion();
            if (r.hasError) { s.Append(' ').Append(name).Append("=no answer"); return; }
            NativeArray<Vector4> d = r.GetData<Vector4>();
            int bad = 0, first = -1;
            for (int i = 0; i < d.Length; i++) if (Odd(d[i])) { bad++; if (first < 0) first = i; }
            if (bad > 0) s.Append(' ').Append(name).Append('=').Append(bad).Append('/').Append(d.Length).Append(" first ").Append(first).Append(' ').Append(d[first].ToString("R", CultureInfo.InvariantCulture));
        }

        /// <summary>At the end of the frame's work, before the picture.</summary>
        private void WatchLook(int rounds, int blasts)
        {
            if (!Watching) return;
            var s = new StringBuilder();
            Look(s, "roundA", _roundA, rounds); Look(s, "roundB", _roundB, rounds); Look(s, "blastPos", _blastPos, blasts); Look(s, "blastInfo", _blastInfo, blasts);
            // a line of sight takes the first eight holes it comes near, so a bad one shows more often when it began close to the eye
            Vector3 eye = LR2ParticleLightSync.ViewPosition;
            for (int i = 0; i < rounds; i++) if (Odd(_roundB[i])) s.Append(FormattableString.Invariant($" (hole {i} begins {Vector3.Distance(eye, _roundA[i]):0.00} m from the eye, radius {_roundA[i].w:0.000})"));
            foreach (string name in s_all)
            {
                int id = Shader.PropertyToID(name);
                Vector4 v = _mat.HasVector(id) ? _mat.GetVector(id) : Shader.GetGlobalVector(id);
                if (Odd(v)) s.Append(' ').Append(name).Append('=').Append(v.ToString("R", CultureInfo.InvariantCulture));
            }
            if (s.Length > 0 && _bad++ < 400) Debug.Log("[LR2] HAZE WATCH look, frame " + Time.frameCount + " time " + Time.time.ToString("R", CultureInfo.InvariantCulture) + " rounds " + rounds + " blasts " + blasts + ":" + s);
        }
        private static readonly string[] s_all = { "_LR2FogMap", "_LR2FogSlab", "_LR2FogLook", "_LR2FogColor", "_LR2FogDrift", "_LR2FogFade", "_LR2SunDir", "_LR2SunColor", "_LR2Ambient" };
        private bool _told;

        /// <summary><c>-lr2HazeTest n</c>: one invalid number in every n-th frame, as it came by itself before. The last hole, the one that is nearly shut.</summary>
        private void WatchTest(int rounds)
        {
            int every = (int)(s_every ??= LR2RunFlags.Number("-lr2HazeTest", 0f));
            if (every > 0 && rounds > 0 && Time.frameCount % every == 0) _roundB[rounds - 1].w = float.NaN;
        }
        private static float? s_every;

        /// <summary>Before the lists are emptied, after the maps were drawn.</summary>
        private void Watch()
        {
            if (!Watching) return;
            if (!_told) { _told = true; Debug.Log("[LR2] HAZE WATCH on"); }
            var s = new StringBuilder();
            Look(s, "line", _line, _lines); Look(s, "push", _push, _lines); Look(s, "give", _give, _lines);
            Look(s, "smokeAt", _smokeAt, _smokes); Look(s, "smokeColor", _smokeColor, _smokes);
            Look(s, "lampPos", _lampPos, _lampCount); Look(s, "lampColor", _lampColor, _lampCount); Look(s, "lampDir", _lampDir, _lampCount);
            Look(s, "AIR", _air); Look(s, "PRESS", _press); Look(s, "FILL", _fill); Look(s, "SHIFT", _shift); Look(s, "SMOKE", _smoke); Look(s, "LIGHT", _light); Look(s, "FROM", _lightFrom);
            foreach (var x in _sources) if (Odd(x.at) || Odd(x.radius) || Odd(x.amount) || Odd(x.color) || Odd(x.seconds)) s.Append(" source ").Append(x.at).Append(x.radius).Append(' ').Append(x.amount).Append(' ').Append(x.color).Append(' ').Append(x.seconds);
            if (s.Length > 0 && _bad++ < 200) Debug.Log("[LR2] HAZE WATCH frame " + Time.frameCount + " lines " + _lines + " smokes " + _smokes + " lamps " + _lampCount + ":" + s);
        }
    }
}
