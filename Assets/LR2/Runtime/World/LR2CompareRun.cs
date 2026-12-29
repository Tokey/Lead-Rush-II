using System;
using System.Collections.Generic;
using System.Text;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// What single parts of the picture cost, also in a release build: <c>-lr2CompareAB contact,shafts,haze</c> (or <c>all</c>) takes
    /// one part after the other away for a third of a second and gives it back for as long, during a match, and logs every 20 s how
    /// much longer the frame and the graphics card took with it. Both halves of a pair see nearly the same scene, so a tenth of a
    /// millisecond shows, which two separate runs cannot tell. The number behind the sign is the standard error over the pairs.
    /// </summary>
    public sealed class LR2CompareRun : MonoBehaviour
    {
        // what can be compared: called with true to take the part away
        private static readonly Dictionary<string, Action<bool>> Parts = new Dictionary<string, Action<bool>>
        {
            ["contact"] = LR2RayTracingController.TestContactShadows,
            ["haze"] = off => LR2GroundHaze.Hidden = off,
            ["site"] = off => LR2BlastSite.Hidden = off,
            ["lod"] = off => LR2LodSwitch.Hidden = off,
            ["detail"] = off => Detail.LR2Detail.Hidden = off,
            // what the levels save: with "off" all detail is drawn at its finest level, so the number is below zero
            ["detaillod"] = off => Detail.LR2Detail.ForcedLevel = off ? 0 : -1,
            ["stress"] = off => Detail.LR2Detail.StressHidden = off,      // -lr2DetailStress
            ["dustsim"] = off => LR2DustSim.Hidden = off,
            ["runoff"] = off => LR2RunOff.Hidden = off,
            ["soldierrim"] = off => LR2SoldierRim.Hidden = off,
            ["shafts"] = off => Pass("LR2 sun shafts", off),
            ["lensrain"] = off => Pass("LR2 lens rain", off),
            ["look"] = off => { Pass("LR2 Neural Look Mask", off); Pass("LR2 Neural Look Grade", off); },
            ["volumetrics"] = off => Frame(FrameSettingsField.Volumetrics, off),
            ["ssr"] = off => Frame(FrameSettingsField.SSR, off),
            ["ao"] = off => Frame(FrameSettingsField.SSAO, off),
            ["gi"] = off => Frame(FrameSettingsField.SSGI, off),
            ["decals"] = off => Frame(FrameSettingsField.Decals, off),
            ["distortion"] = off => Frame(FrameSettingsField.Distortion, off),
            ["halfsize"] = off => Frame(FrameSettingsField.LowResTransparent, off),
            ["bloom"] = off => Frame(FrameSettingsField.Bloom, off),
            ["blur"] = off => Frame(FrameSettingsField.MotionBlur, off),
            ["dof"] = off => Frame(FrameSettingsField.DepthOfField, off),
            ["shadows"] = off => Frame(FrameSettingsField.ShadowMaps, off),
        };

        private const float Turn = 1f / 3f;
        private const int Settle = 5;       // the first frames after a change still show the old state

        /// <summary>Mean and standard error of the differences of all pairs.</summary>
        private struct Gain
        {
            private double _sum, _squares;
            public int pairs;
            public void Add(double d) { _sum += d; _squares += d * d; pairs++; }
            public string Text()
            {
                if (pairs < 2) return "too few pairs";
                double mean = _sum / pairs, spread = Math.Sqrt(Math.Max(0.0, _squares / pairs - mean * mean) * pairs / (pairs - 1));
                return FormattableString.Invariant($"{mean:+0.000;-0.000} ms (+-{spread / Math.Sqrt(pairs):0.000})");
            }
        }

        private readonly List<string> _names = new List<string>();
        private Gain[] _frame, _card;
        private readonly FrameTiming[] _timing = new FrameTiming[1];
        private int _now, _skip, _frames, _cards;
        private bool _off, _running, _valid;
        private double _frameSum, _cardSum, _frameWithout, _cardWithout;
        private float _until, _next;

        private static CustomPassVolume[] s_volumes;
        private static HDAdditionalCameraData s_view;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, "-lr2CompareAB");
            if (!LR2.Core.LR2Edition.Research || i < 0 || i + 1 >= a.Length) return;
            var names = new List<string>();
            foreach (string one in a[i + 1] == "all" ? new List<string>(Parts.Keys).FindAll(p => p != "detaillod" && p != "stress").ToArray() : a[i + 1].Split(','))
            {
                if (Parts.ContainsKey(one)) names.Add(one);
                else Debug.LogWarning("[LR2] COMPARE: no such part " + one + "; there are: " + string.Join(", ", Parts.Keys));
            }
            if (names.Count == 0) return;
            var go = new GameObject("[LR2 Compare Run]");
            DontDestroyOnLoad(go);
            var run = go.AddComponent<LR2CompareRun>();
            run._names.AddRange(names);
            run._frame = new Gain[names.Count];
            run._card = new Gain[names.Count];
        }

        private static void Pass(string name, bool off)
        {
            // looked up again before a part is taken away: the volume of the lens drops is made with the first rain
            if (off || s_volumes == null) s_volumes = FindObjectsByType<CustomPassVolume>(FindObjectsInactive.Include);
            foreach (var v in s_volumes)
                if (v != null)
                    foreach (var pass in v.customPasses)
                        if (pass != null && pass.name == name) pass.enabled = !off;
        }

        // a view that follows the settings of the quality level gets one setting of its own, and loses it again
        private static void Frame(FrameSettingsField field, bool off)
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (s_view == null || s_view.gameObject != cam.gameObject) s_view = cam.GetComponent<HDAdditionalCameraData>();
            if (s_view == null) return;
            s_view.customRenderingSettings = true;
            s_view.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field] = off;
            s_view.renderingPathCustomFrameSettings.SetEnabled(field, !off);
        }

        private void Update()
        {
            var match = MatchManager.Instance;
            if (match == null || match.State != MatchState.Playing)
            {
                if (_running) Parts[_names[_now]](false);
                _running = false;
                return;
            }
            float now = Time.unscaledTime;
            if (!_running)
            {
                _running = true;
                s_volumes = null;
                _next = now + 20f;
                Take(true, now);
                return;
            }
            FrameTimingManager.CaptureFrameTimings();
            if (now < _until)
            {
                // long frames come from other things
                if (_skip-- > 0 || Time.unscaledDeltaTime > 0.04f) return;
                _frameSum += Time.unscaledDeltaTime * 1000.0;
                _frames++;
                if (FrameTimingManager.GetLatestTimings(1, _timing) > 0 && _timing[0].gpuFrameTime > 0.01 && _timing[0].gpuFrameTime < 1000.0) { _cardSum += _timing[0].gpuFrameTime; _cards++; }
                return;
            }
            if (_off)
            {
                _valid = _frames >= 4;
                _frameWithout = _frameSum / Math.Max(1, _frames);
                _cardWithout = _cards > 0 ? _cardSum / _cards : double.NaN;
                Take(false, now);
                return;
            }
            if (_valid && _frames >= 4)
            {
                _frame[_now].Add(_frameSum / _frames - _frameWithout);
                if (_cards > 0 && !double.IsNaN(_cardWithout)) _card[_now].Add(_cardSum / _cards - _cardWithout);
            }
            if (now >= _next) { _next = now + 20f; Report(); }
            _now = (_now + 1) % _names.Count;
            Take(true, now);
        }

        private void Take(bool off, float now)
        {
            _off = off;
            Parts[_names[_now]](off);
            _until = now + Turn;
            _skip = Settle;
            _frameSum = _cardSum = 0.0;
            _frames = _cards = 0;
        }

        private void Report()
        {
            var text = new StringBuilder("[LR2] COMPARE what each part adds:");
            for (int i = 0; i < _names.Count; i++)
                text.Append("\n  ").Append(_names[i]).Append(": frame ").Append(_frame[i].Text()).Append(", graphics card ").Append(_card[i].Text()).Append(", ").Append(_frame[i].pairs).Append(" pairs");
            Debug.Log(text.ToString());
        }

        private void OnApplicationQuit() { if (_frame != null) Report(); }
    }
}
