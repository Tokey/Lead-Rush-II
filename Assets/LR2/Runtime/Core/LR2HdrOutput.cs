using System;
using System.Collections.Generic;
using LR2.World;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.Core
{
    /// <summary>
    /// B259: real HDR output (HDR10, 10 bits a colour) when Windows runs the display in HDR. The sun, muzzle flashes, fires and lamps may
    /// then be brighter than a white wall, up to the peak of the display. Shadows and middle tones keep the curve of the normal picture
    /// (<see cref="LR2LookDirector"/>), so the game looks the same there and only the bright end opens up.
    /// HDRP makes the picture; this class switches the output with the setting, sets the limits of the display and the curve, and lets
    /// the lens of a magnifying scope read its own picture, which HDRP stores in the display's coding as well.
    /// Scripted runs stay in the normal range unless <c>-lr2Hdr 1</c> asks, because their pictures are compared with older ones.
    /// </summary>
    public sealed class LR2HdrOutput : MonoBehaviour
    {
        /// <summary>True when the display runs HDR and this build can use it.</summary>
        public static bool Available { get; private set; }
        /// <summary>True when the picture goes out in HDR now.</summary>
        public static bool Active { get; private set; }
        /// <summary>Brightness of white paper and of the HUD, in nits.</summary>
        public static float PaperWhite { get; private set; } = 200f;
        /// <summary>Brightness of the brightest spot, in nits.</summary>
        public static float Peak { get; private set; } = 600f;
        /// <summary>What the display says about itself (nits), or -1.</summary>
        public static int ReportedPeak { get; private set; } = -1;
        public static int ReportedWhite { get; private set; } = -1;

        private static readonly int IdPicture = Shader.PropertyToID("_LR2HdrPicture");

        private Volume _volume;
        private VolumeProfile _profile;
        private Tonemapping _tone;
        private float _next;
        private bool _logged;
        private int _tries;
        private float _windowsWhite = -1f;

        public static bool Wanted => LR2GraphicsCli.Hdr >= 0 ? LR2GraphicsCli.Hdr == 1 : !LR2RunFlags.IsAutomatedRun && !StillPictures && LR2Settings.HdrOutput;

        // the weapon picture tools write ordinary pictures: drawn for an HDR screen they come out milky (encoded twice)
        private static bool StillPictures => LR2RunFlags.HasFlag("-lr2GunShots") || LR2RunFlags.HasFlag("-lr2SpecShots") || LR2RunFlags.HasFlag("-lr2MapTrip");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            Available = Active = false;
            Shader.SetGlobalVector(IdPicture, Vector4.zero);
            if (Application.isEditor || Application.isBatchMode) return;
            var go = new GameObject("[LR2 HDR Output]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2HdrOutput>();
        }

        private void OnEnable()
        {
            LR2Settings.Changed += Refresh;
            RenderPipelineManager.beginContextRendering += RenderingStarts;
            RenderPipelineManager.endCameraRendering += CameraDone;
            Refresh();
        }

        private void OnDisable()
        {
            LR2Settings.Changed -= Refresh;
            RenderPipelineManager.beginContextRendering -= RenderingStarts;
            RenderPipelineManager.endCameraRendering -= CameraDone;
        }

        // In HDR, HDRP draws the HUD for the first camera of a frame only, and leaves it out when that camera renders into a texture. The
        // lens of a magnifying scope is such a camera and comes first, so the HUD would be gone while the scope is up. It may draw it for
        // the camera that fills the display and for no other.
        private readonly List<Camera> _order = new List<Camera>();

        private void RenderingStarts(ScriptableRenderContext context, List<Camera> cameras)
        {
            _order.Clear();
            if (!Active || cameras.Count < 2) return;
            _order.AddRange(cameras);
            HudFor(0);
        }

        private void CameraDone(ScriptableRenderContext context, Camera camera)
        {
            if (_order.Count > 0) HudFor(_order.IndexOf(camera) + 1);
        }

        private void HudFor(int next) =>
            SupportedRenderingFeatures.active.rendersUIOverlay = next >= _order.Count || _order[next] == null || _order[next].targetTexture == null;

        private void Update()
        {
            if (Time.unscaledTime >= _next) Refresh();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused) _windowsWhite = -1f;      // the player may have moved the slider, or the window
        }

        /// <summary>Brings the output in line with the setting. The player can switch HDR of Windows on and off while the game runs, so this looks again every half second.</summary>
        private void Refresh()
        {
            _next = Time.unscaledTime + 0.5f;
            var screen = HDROutputSettings.main;
            bool available = screen != null && screen.available;
            if (available != Available) _tries = 0;
            Available = available;
            if (!available) { SetActive(false); return; }

            bool want = Wanted;
            if (screen.active != want && !screen.HDRModeChangeRequested && _tries < 12)
            {
                _tries++;
                screen.RequestHDRModeChange(want);
            }
            if (screen.active == want) _tries = 0;
            if (screen.active) ReadDisplay(screen);
            SetActive(screen.active);
        }

        private void ReadDisplay(HDROutputSettings screen)
        {
            ReportedPeak = screen.maxToneMapLuminance;
            // Unity says 160 for every display. Windows knows how bright white is on this one, and the game should fit in with everything else on it.
            if (_windowsWhite < 0f) _windowsWhite = LR2PresentNative.WindowsWhite;
            ReportedWhite = Mathf.RoundToInt(_windowsWhite >= 80f ? _windowsWhite : screen.paperWhiteNits);
            float white = LR2Settings.HdrPaperWhite > 0 ? LR2Settings.HdrPaperWhite : ReportedWhite >= 80 && ReportedWhite <= 500 ? ReportedWhite : 200f;
            float peak = LR2Settings.HdrPeakNits > 0 ? LR2Settings.HdrPeakNits : ReportedPeak >= 250 && ReportedPeak <= 4000 ? ReportedPeak : 600f;
            PaperWhite = Mathf.Clamp(white, 80f, 400f);
            Peak = Mathf.Max(peak, PaperWhite * 1.25f);
        }

        private void SetActive(bool on)
        {
            bool changed = on != Active;
            Active = on;
            if (on) Apply();
            if (!changed) return;
            if (_volume != null) _volume.enabled = on;
            Shader.SetGlobalVector(IdPicture, on ? new Vector4(PaperWhite, Peak, 0f, 0f) : Vector4.zero);
            ScopePictures(on);
            if (on || _logged)
                Debug.Log(on
                    ? $"[LR2] HDR output on: {HDROutputSettings.main.graphicsFormat}, {HDROutputSettings.main.displayColorGamut}, white {PaperWhite:0} nits, peak {Peak:0} nits (the display reports white {ReportedWhite}, peak {ReportedPeak}, full picture {HDROutputSettings.main.maxFullFrameToneMapLuminance})"
                    : "[LR2] HDR output off");
            _logged = true;
        }

        private void Apply()
        {
            if (_volume == null)
            {
                _volume = gameObject.AddComponent<Volume>();
                _volume.isGlobal = true;
                _volume.priority = 150f;      // above the map, the look, the bodycam lens and the combat feedback
                _profile = ScriptableObject.CreateInstance<VolumeProfile>();
                _profile.name = "LR2 HDR (runtime)";
                _tone = _profile.Add<Tonemapping>(false);
                _tone.mode.Override(TonemappingMode.Neutral);
                _tone.neutralHDRRangeReductionMode.Override(NeutralRangeReductionMode.BT2390);
                _tone.hueShiftAmount.Override(0f);
                _tone.detectPaperWhite.Override(false);
                _tone.detectBrightnessLimits.Override(false);
                _tone.minNits.Override(0.005f);
                var curves = _profile.Add<ColorCurves>(false);
                curves.master.Override(MiddleTones());
                if (!LR2RunFlags.HasFlag("-lr2HdrRichColour")) curves.lumVsSat.Override(LitColours());
                _volume.profile = _profile;
            }
            _tone.paperWhite.Override(PaperWhite);
            _tone.maxNits.Override(Peak);
            Shader.SetGlobalVector(IdPicture, new Vector4(PaperWhite, Peak, 0f, 0f));
        }

        private const float GoldenSlope = 0.6f, GoldenKnee = 0.35f;
        // 12-28: only surfaces in the sun are held back. What gives light itself (flash, tracer, flame, lamp) lies far above them and
        // keeps its strength and its colour; from 12-26 to 12-27 it was cut to 60 % as well, and the guns looked weak on an HDR display.
        /// <summary>
        /// Owner, 12-28: "Hdr needs to be ultra extreme". Windows sets white at 240 nits on a display whose brightest spot is 445, so what
        /// gives light had less than twice the brightness of a white wall and hardly any of it reached the peak. Dark and middle tones stay
        /// where they are (a storm must stay readable: a first try with a darker scene had half the picture under 0.7 nits); above them
        /// brightness climbs faster and faster, so a lamp, a flame or a lit cloud goes up to the peak. 0 = off: <c>-lr2HdrStrength 0</c>.
        /// </summary>
        private static float Strength => s_strength ??= Mathf.Clamp01(LR2RunFlags.Number("-lr2HdrStrength", Bland ? 0f : 1f));
        private static float? s_strength;
        private static float Extreme(float y) => 0.9f * y + 1.35f * y * y / (1f + 0.25f * y);
        private const float SunlitHold = 0.17f, SunlitKnee = 0.42f;
        private static bool Bland => LR2.World.LR2LightLook.Bland;      // research edition only
        /// <summary>
        /// The dark and middle part of the look's tone curve. HDRP's own HDR curve is a straight line there, which shows shadows up to three
        /// times as bright as in the normal picture. Above the straight part the line goes on, and HDRP rolls it off at the peak of the display.
        /// HDRP's master curve works on x / (1 + x).
        /// </summary>
        private static TextureCurve MiddleTones()
        {
            var curve = new HableCurve();
            curve.Init(LR2LookDirector.ToeStrength, LR2LookDirector.ToeLength, LR2LookDirector.ShoulderStrength, LR2LookDirector.ShoulderLength, LR2LookDirector.ShoulderAngle, 1f);
            float end = curve.x1 * curve.whitePoint, atEnd = curve.Eval(end);
            float slope = (atEnd - curve.Eval(end * 0.75f)) / (end * 0.25f);
            bool rich = LR2RunFlags.HasFlag("-lr2HdrRichColour"), bland = Bland;
            float Out(float t)
            {
                if (t <= 0f) return 0f;
                if (t >= 1f) return 1f;
                float x = t / (1f - t);
                // Above the middle tones the line flattens to GoldenSlope of itself. It works per colour, so low sun on sand turns from salmon to gold, as in the normal picture.
                float over = x - end, bent = rich ? over : !bland ? over - SunlitHold * (1f - Mathf.Exp(-over / SunlitKnee)) : GoldenSlope * over + (1f - GoldenSlope) * GoldenKnee * (1f - Mathf.Exp(-over / GoldenKnee));
                float y = x <= end ? curve.Eval(x) : atEnd + bent * slope;
                if (Strength > 0f) y = Mathf.Lerp(y, Extreme(y), Strength);
                return y / (1f + y);
            }
            var keys = new Keyframe[33];
            for (int i = 0; i < keys.Length; i++)
            {
                float u = i / (keys.Length - 1f), t = u * u * (2f - u);       // closer together in the dark part
                const float h = 0.002f;
                float a = Mathf.Max(0f, t - h), b = Mathf.Min(1f, t + h), tangent = (Out(b) - Out(a)) / (b - a);
                keys[i] = new Keyframe(t, Out(t), tangent, tangent);
            }
            return new TextureCurve(keys, 0f, false, new Vector2(0f, 1f));
        }

        /// <summary>
        /// Lit colours soften in the normal picture, because its tone curve bends each colour on its own. The HDR picture stays straight up to the
        /// peak of the display, which kept them far too rich: sand-coloured cloth in a low sun went signal orange. HDRP multiplies the
        /// saturation with twice this curve, by brightness (the steeper HDR curve above would drive clouds and smoke to salmon as well). Measured on 14,560 matched places of the two pictures (12-26). Old: -lr2HdrRichColour.
        /// </summary>
        private static TextureCurve LitColours() => !Bland ? new TextureCurve(new[]
        {
            new Keyframe(0f, 0.50f, 0f, 0f), new Keyframe(0.12f, 0.49f, -0.2f, -0.2f), new Keyframe(0.35f, 0.40f, -0.3f, -0.3f), new Keyframe(0.7f, 0.34f, -0.1f, -0.1f), new Keyframe(1f, 0.32f, 0f, 0f)
        }, 0.5f, false, new Vector2(0f, 1f)) : new TextureCurve(new[]
        {
            new Keyframe(0f, 0.44f, 0f, 0f), new Keyframe(0.15f, 0.42f, -0.08f, -0.08f), new Keyframe(0.6f, 0.38f, -0.08f, -0.08f), new Keyframe(1f, 0.35f, 0f, 0f)
        }, 0.5f, false, new Vector2(0f, 1f));

        /// <summary>
        /// A magnifying scope draws its view into a texture, and HDRP gives that texture the display's coding too. Eight bits a colour are
        /// too few for it, so the textures get ten; LR2_PipScope.shader turns the colours back.
        /// </summary>
        private static void ScopePictures(bool hdr)
        {
            foreach (var t in Resources.FindObjectsOfTypeAll<RenderTexture>())
            {
                if (t == null || !t.name.StartsWith("RT_", StringComparison.Ordinal) || t.dimension != TextureDimension.Tex2D) continue;
                var format = hdr ? GraphicsFormat.A2B10G10R10_UNormPack32 : GraphicsFormat.R8G8B8A8_UNorm;
                if (t.graphicsFormat == format || (t.graphicsFormat != GraphicsFormat.R8G8B8A8_UNorm && t.graphicsFormat != GraphicsFormat.A2B10G10R10_UNormPack32)) continue;
                t.Release();
                t.graphicsFormat = format;
            }
        }

        private void OnDestroy()
        {
            if (_profile == null) return;
            foreach (var c in _profile.components) if (c != null) Destroy(c);
            Destroy(_profile);
        }
    }
}
