using System;
using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.FX
{
    /// <summary>
    /// B278 (user 12-16: "use some of the effects from here. specially the streak", about keijiro's Kino): the horizontal lens
    /// streak of an anamorphic lens. Only the brightest points of the picture (lamps, fires, the muzzle flash, the sun on wet
    /// metal) draw a thin line left and right. The method is Kino's Streak (keijiro, Unlicense): keep what is brighter than a
    /// threshold, halve the picture in height, shrink it step by step in width only, widen it again step by step while each step
    /// keeps a share of the narrower one, and add the result to the picture.
    /// <para>Changes against Kino: the streak takes the colour of its light with a slight cool shift (Kino's default tint is
    /// strongly blue), the threshold sits higher so sunlit walls do not smear, and the brightest part of each streak is limited, so a
    /// flash in the face does not wipe the view. Our own global volume carries it (priority below every map volume, which does not
    /// set it). Off in scripted runs unless <c>-lr2Streak</c>; <c>-lr2NoStreak</c> or the setting <see cref="LR2Settings.LensStreak"/>
    /// switch it off.</para>
    /// </summary>
    [Serializable, VolumeComponentMenu("Post-processing/Custom/LR2 Lens Streak")]
    public sealed class LR2LensStreak : CustomPostProcessVolumeComponent, IPostProcessComponent
    {
        public ClampedFloatParameter threshold = new ClampedFloatParameter(2.2f, 0f, 10f);
        public ClampedFloatParameter stretch = new ClampedFloatParameter(0.78f, 0f, 1f);
        public ClampedFloatParameter intensity = new ClampedFloatParameter(0f, 0f, 1f);
        public ColorParameter tint = new ColorParameter(new Color(0.82f, 0.88f, 1f), false, false, true);
        public ClampedFloatParameter ceiling = new ClampedFloatParameter(6f, 0.5f, 50f);
        /// <summary>B278: share of the brightness around a light that is taken off before the threshold, so that only points streak.</summary>
        public ClampedFloatParameter areaCut = new ClampedFloatParameter(0.9f, 0f, 1f);

        private static readonly int ThresholdId = Shader.PropertyToID("_Threshold"), StretchId = Shader.PropertyToID("_Stretch"),
            IntensityId = Shader.PropertyToID("_Intensity"), ColorId = Shader.PropertyToID("_Color"), CeilingId = Shader.PropertyToID("_Ceiling"),
            SourceId = Shader.PropertyToID("_SourceTexture"), SrcSizeId = Shader.PropertyToID("_SrcSize"), OnlyId = Shader.PropertyToID("_OnlyStreak"), RingId = Shader.PropertyToID("_Ring"), AreaCutId = Shader.PropertyToID("_AreaCut"), InputId = Shader.PropertyToID("_InputTexture"), HighId = Shader.PropertyToID("_HighTexture");

        private bool _told;
        private Material _material;
        private MaterialPropertyBlock _prop;
        private readonly Dictionary<Camera, Pyramid> _pyramids = new Dictionary<Camera, Pyramid>();

        private static bool? s_enabled;
        /// <summary>The streak runs in this session (setting and flags; scripted runs only with -lr2Streak).</summary>
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoStreak") &&
            (LR2RunFlags.IsAutomatedRun ? LR2RunFlags.HasFlag("-lr2Streak") : LR2Settings.LensStreak);

        /// <summary>Strength of the streak on our global volume (0..1).</summary>
        public const float Strength = 0.35f;   // 12-18, build hud7: a thin warm line out of a lamp, seen close up; 0.16 was not to be seen

        private static Volume s_volume;
        private static bool s_only;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; s_volume = null; s_only = false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded -= OnScene;
            SceneManager.sceneLoaded += OnScene;
            OnScene(default, LoadSceneMode.Single);
        }

        private static void OnScene(Scene scene, LoadSceneMode mode)
        {
            if (s_volume != null) { s_volume.enabled = Enabled; return; }
            if (!Enabled) return;
            var go = new GameObject("[LR2 Lens Streak]") { hideFlags = HideFlags.DontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            s_volume = go.AddComponent<Volume>();
            s_volume.isGlobal = true;
            s_volume.priority = -50f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "LR2 Lens Streak";
            var streak = profile.Add<LR2LensStreak>(true);
            // checks: -lr2StreakStrength, -lr2StreakThreshold try other values; -lr2StreakOnly shows the streak alone
            streak.intensity.value = Mathf.Clamp01(LR2RunFlags.Number("-lr2StreakStrength", Strength));
            streak.threshold.value = Mathf.Clamp(LR2RunFlags.Number("-lr2StreakThreshold", streak.threshold.value), 0f, 10f);
            streak.areaCut.value = Mathf.Clamp01(LR2RunFlags.Number("-lr2StreakAreaCut", streak.areaCut.value));
            s_only = LR2RunFlags.HasFlag("-lr2StreakOnly");
            s_volume.profile = profile;     // the volume's own instance: nothing can clone it away (see CombatPostFX)
            Debug.Log($"[LR2] Lens streak on: threshold {streak.threshold.value}, strength {streak.intensity.value}, area cut {streak.areaCut.value}{(s_only ? ", the streak alone" : "")}");
        }

        /// <summary>Settings toggle: switches the streak on or off at once.</summary>
        public static void Apply(bool on)
        {
            s_enabled = on && !LR2RunFlags.HasFlag("-lr2NoStreak");
            if (s_volume != null) s_volume.enabled = s_enabled.Value;
            else if (s_enabled.Value) OnScene(default, LoadSceneMode.Single);
        }

        public bool IsActive() => _material != null && intensity.value > 0f && Enabled;

        public override CustomPostProcessInjectionPoint injectionPoint => CustomPostProcessInjectionPoint.BeforePostProcess;
        public override bool visibleInSceneView => false;

        public override void Setup()
        {
            var shader = Shader.Find("Hidden/LR2/LensStreak");
            if (shader != null) _material = CoreUtils.CreateEngineMaterial(shader);
            else Debug.LogWarning("[LR2] Lens streak: shader Hidden/LR2/LensStreak is missing");
            _prop = new MaterialPropertyBlock();
        }

        public override void Render(CommandBuffer cmd, HDCamera camera, RTHandle source, RTHandle destination)
        {
            var cam = camera.camera;
            // scope lenses and the menu's little cameras keep their picture as it is
            if (_material == null || (cam.targetTexture != null && cam.cameraType == CameraType.Game && cam != Camera.main))
            {
                HDUtils.BlitCameraTexture(cmd, source, destination);
                return;
            }
            // the picture as it reaches this pass: after DLSS it has the output size, while the camera (and _ScreenSize) still
            // report the render size. Reading it at the render size showed a zoomed corner of the picture (build hud2, 12-17).
            Vector2Int size = source.rtHandleProperties.currentViewportSize;
            if (size.x < 8 || size.y < 8) size = new Vector2Int(camera.actualWidth, camera.actualHeight);
            var pyramid = PyramidFor(cam, size);
            _material.SetVector(SrcSizeId, new Vector4(size.x, size.y, 1f / size.x, 1f / size.y));
            if (!_told)
            {
                _told = true;
                var d = destination.rtHandleProperties.currentViewportSize;
                Debug.Log($"[LR2] Lens streak sizes: source viewport {size.x}x{size.y} (texture {source.rt.width}x{source.rt.height}), destination viewport {d.x}x{d.y}, camera {camera.actualWidth}x{camera.actualHeight}");
            }
            _material.SetFloat(ThresholdId, threshold.value);
            _material.SetFloat(StretchId, stretch.value);
            _material.SetFloat(IntensityId, intensity.value);
            _material.SetFloat(CeilingId, ceiling.value);
            _material.SetColor(ColorId, tint.value);
            _material.SetFloat(OnlyId, s_only ? 1f : 0f);
            _material.SetFloat(RingId, Mathf.Max(3f, Mathf.Round(size.y * 0.012f)));   // 10 pixels at 800 lines, 17 at 1440
            _material.SetFloat(AreaCutId, areaCut.value);
            _material.SetTexture(SourceId, source);

            HDUtils.DrawFullScreen(cmd, _material, pyramid.Down[0], _prop, 0);
            int level = 1;
            for (; level < Pyramid.Levels && pyramid.Down[level] != null; level++)
            {
                _prop.SetTexture(InputId, pyramid.Down[level - 1]);
                HDUtils.DrawFullScreen(cmd, _material, pyramid.Down[level], _prop, 1);
            }
            RTHandle last = pyramid.Down[--level];
            for (level--; level >= 1; level--)
            {
                _prop.SetTexture(InputId, last);
                _prop.SetTexture(HighId, pyramid.Down[level]);
                HDUtils.DrawFullScreen(cmd, _material, pyramid.Up[level], _prop, 2);
                last = pyramid.Up[level];
            }
            _prop.SetTexture(InputId, last);
            HDUtils.DrawFullScreen(cmd, _material, destination, _prop, 3);
        }

        public override void Cleanup()
        {
            CoreUtils.Destroy(_material);
            foreach (var p in _pyramids.Values) p.Release();
            _pyramids.Clear();
        }

        private readonly List<Camera> _gone = new List<Camera>(4);

        private Pyramid PyramidFor(Camera id, Vector2Int size)
        {
            // cameras of scenes that are gone give their textures back at once (a destroyed Camera compares equal to null)
            _gone.Clear();
            foreach (var kv in _pyramids) if (kv.Key == null) _gone.Add(kv.Key);
            foreach (var key in _gone) { _pyramids[key].Release(); _pyramids.Remove(key); }
            if (_pyramids.TryGetValue(id, out var p))
            {
                if (p.Width != size.x || p.Height != size.y) { p.Release(); p.Allocate(size.x, size.y); }
                return p;
            }
            p = new Pyramid();
            p.Allocate(size.x, size.y);
            return _pyramids[id] = p;
        }

        /// <summary>Half the height of the picture, and narrower by half at each level until it is less than 4 texels wide.</summary>
        private sealed class Pyramid
        {
            public const int Levels = 16;
            public int Width, Height;
            public readonly RTHandle[] Down = new RTHandle[Levels], Up = new RTHandle[Levels];

            public void Allocate(int width, int height)
            {
                Width = width;
                Height = height;
                int w = width, h = Mathf.Max(1, height / 2);
                const GraphicsFormat Format = GraphicsFormat.B10G11R11_UFloatPack32;
                Down[0] = RTHandles.Alloc(w, h, colorFormat: Format, name: "LR2 streak 0");
                for (int i = 1; i < Levels; i++)
                {
                    w /= 2;
                    if (w < 4) { Down[i] = Up[i] = null; continue; }
                    Down[i] = RTHandles.Alloc(w, h, colorFormat: Format, name: "LR2 streak down");
                    Up[i] = RTHandles.Alloc(w, h, colorFormat: Format, name: "LR2 streak up");
                }
            }

            public void Release()
            {
                for (int i = 0; i < Levels; i++)
                {
                    if (Down[i] != null) RTHandles.Release(Down[i]);
                    if (Up[i] != null) RTHandles.Release(Up[i]);
                    Down[i] = Up[i] = null;
                }
            }
        }
    }
}
