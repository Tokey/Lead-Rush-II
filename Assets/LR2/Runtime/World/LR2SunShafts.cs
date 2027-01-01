using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B334 (user 12-19: "Godrays must exist without RT."). Paired pictures (Foundry, clear dusk) showed no shafts at all, with or without
    /// ray tracing: the volumetric fog is thin (68 m) and lies below 9.5 m. This draws the shafts on the screen instead: the sky near the
    /// sun, cut by everything standing in front of it, smeared toward the sun and added before the post effects (so bloom, exposure and
    /// tone mapping treat it as light). It follows the real sun (direction, colour, and how much of it the weather lets through) and
    /// fades when the sun leaves the view. About 0.1-0.2 ms at a quarter of the render size. <c>-lr2NoShafts</c> leaves it off,
    /// <c>-lr2Shafts X</c> sets the strength (default 1), <c>-lr2ShaftFlip</c> turns the picture's y the other way (a check on a new
    /// graphics API).
    /// </summary>
    public sealed class LR2SunShafts : MonoBehaviour
    {
        public static bool Enabled => s_enabled ??=
            !LR2RunFlags.HasFlag("-lr2NoShafts")
            && SystemInfo.supportsComputeShaders
            && !LR2GraphicsCli.LegacyLighting
            && (!LR2RunFlags.HasFlag("-lr2AimBench") || LR2RunFlags.HasFlag("-lr2Look") || LR2RunFlags.HasFlag("-lr2Shafts"));
        private static bool? s_enabled;
        public static LR2SunShafts Instance { get; private set; }

        private const float Strength = 0.55f;           // added light, as a share of the clamped sky brightness
        private const float WindowRadius = 0.55f;       // how far from the sun the sky feeds the shafts (share of the picture height)
        private const float Clamp = 6f;                 // the sun disc would swamp the rest
        private const float Decay = 0.93f;

        private Material _material;
        private CustomPassVolume _volume;
        private Light _sun;
        private float _sunMax = 1f, _nextFind;
        private float _strength = 1f;
        private bool _flip;

        // what the pass needs this frame (the pass runs on the render thread's recording for each camera)
        private Vector3 _sunDir;
        private Color _tint;
        private float _weather;

        private static readonly int IdSource = Shader.PropertyToID("_LR2ShaftSource"), IdIn = Shader.PropertyToID("_LR2ShaftIn"),
            IdView = Shader.PropertyToID("_LR2ShaftView"), IdTarget = Shader.PropertyToID("_LR2ShaftTarget"),
            IdSun = Shader.PropertyToID("_LR2ShaftSun"), IdParams = Shader.PropertyToID("_LR2ShaftParams"),
            IdTint = Shader.PropertyToID("_LR2ShaftTint"), IdA = Shader.PropertyToID("_LR2ShaftA"), IdB = Shader.PropertyToID("_LR2ShaftB");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; Instance = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot() => Ensure();

        public static void Ensure()
        {
            if (Instance != null || !Enabled) return;
            var shader = Shader.Find("Hidden/LR2/SunShafts");
            if (shader == null) { s_enabled = false; Debug.Log("[LR2] Sun shafts: shader missing, off"); return; }
            var go = new GameObject("[LR2 Sun Shafts]") { hideFlags = HideFlags.DontSave };
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<LR2SunShafts>();
            Instance._material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            Debug.Log($"[LR2] Sun shafts: on (strength {Instance._strength:0.##}{(Instance._flip ? ", y flipped" : "")})");
        }

        private sealed class Pass : CustomPass
        {
            protected override void Execute(CustomPassContext ctx) { if (Instance != null) Instance.Draw(ctx); }
        }

        private void Awake()
        {
            _strength = LR2RunFlags.Number("-lr2Shafts", 1f);
            _flip = SystemInfo.graphicsUVStartsAtTop != LR2RunFlags.HasFlag("-lr2ShaftFlip");
            _volume = gameObject.AddComponent<CustomPassVolume>();
            _volume.isGlobal = true;
            _volume.injectionPoint = CustomPassInjectionPoint.BeforePostProcess;
            _volume.customPasses.Add(new Pass { name = "LR2 sun shafts", targetColorBuffer = CustomPass.TargetBuffer.None,
                targetDepthBuffer = CustomPass.TargetBuffer.None, clearFlags = ClearFlag.None });
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
        }

        private void OnActiveSceneChanged(Scene a, Scene b)
        {
            _sun = null; _sunMax = 1f; _nextFind = 0f;
        }

        private void OnDestroy()
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            if (Instance == this) Instance = null;
            if (_material != null) Destroy(_material);
        }

        private void Update()
        {
            if (_sun == null && Time.unscaledTime >= _nextFind)
            {
                _nextFind = Time.unscaledTime + 2f;
                _sun = FindSun();
                _sunMax = 1f;
            }
            // no air, no shafts: in a vacuum nothing stands in the black sky
            if (_sun == null || !_sun.isActiveAndEnabled || LR2World.IsVacuum && !LR2RunFlags.HasFlag("-lr2VacuumShafts")) { _weather = 0f; return; }
            // the weather dims the sun light under cloud and storm: the shafts go with it (squared, so overcast skies show none)
            // Measured against the sun without weather: lightning lifts the light far above that for a moment, and the highest value
            // seen so far then kept the shafts at half their strength or less for the rest of the map
            var ws = WeatherSystem.Instance;
            _sunMax = ws != null && ws.SunLight == _sun && ws.BaseSunIntensity > 0f ? ws.BaseSunIntensity : Mathf.Max(_sunMax, _sun.intensity);
            float share = Mathf.Clamp01(_sun.intensity / _sunMax);
            _weather = share * share;
            _sunDir = -_sun.transform.forward;
            if (LR2LightLook.Sky)
            {
                // none under the overcast photo, and from the height the sun has in the picture, not the light's
                if (ws != null) _weather *= 0.75f * (1f - ws.OvercastSky);
                var hdri = LR2RayTracingController.HdriSkyActive ? LR2SkyCatalog.ForScene(SceneManager.GetActiveScene().name) : null;
                if (hdri != null)
                {
                    var flat = new Vector3(_sunDir.x, 0f, _sunDir.z).normalized;
                    float e = hdri.sunElevation * Mathf.Deg2Rad;
                    _sunDir = flat * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e);
                }
            }
            Color c = _sun.color;
            if (_sun.useColorTemperature) c *= Mathf.CorrelatedColorTemperatureToRGB(_sun.colorTemperature);
            float lum = Mathf.Max(1e-3f, c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f);
            // a little warmer than the light itself: the shafts are what the dusty air scatters (user taste: golden, never blue)
            _tint = Color.Lerp(c / lum, new Color(1f, 0.78f, 0.52f), 0.35f);
        }

        private static Light FindSun()
        {
            if (RenderSettings.sun != null && RenderSettings.sun.type == LightType.Directional) return RenderSettings.sun;
            Light best = null;
            foreach (var l in FindObjectsByType<Light>())
                if (l != null && l.type == LightType.Directional && l.isActiveAndEnabled && (best == null || l.intensity > best.intensity)) best = l;
            return best;
        }

        private void Draw(CustomPassContext ctx)
        {
            if (_material == null || _weather <= 0.01f || _strength <= 0f) return;
            var cam = ctx.hdCamera.camera;
            if (cam == null || cam.cameraType != CameraType.Game) return;
            if (KillcamDirector.IsPlaying && cam != Camera.main) return;

            // where the sun stands in this camera's picture, and how much the view faces it
            Vector3 vp = cam.WorldToViewportPoint(cam.transform.position + _sunDir * 5000f);
            float facing = Vector3.Dot(cam.transform.forward, _sunDir);
            if (vp.z <= 0f || facing <= 0.05f) return;
            float edge = Mathf.Clamp01(1f - Mathf.Max(Mathf.Max(-vp.x, vp.x - 1f), Mathf.Max(-vp.y, vp.y - 1f)) / 0.35f);
            float amount = _weather * _strength * Strength * edge * Mathf.SmoothStep(0.05f, 0.6f, facing);
            if (amount <= 0.003f) return;

            Vector2Int view = ctx.cameraColorBuffer.rtHandleProperties.currentViewportSize;
            int vw = Mathf.Max(16, view.x), vh = Mathf.Max(16, view.y);
            int w = Mathf.Max(8, vw / 4), h = Mathf.Max(8, vh / 4);
            var cmd = ctx.cmd;
            cmd.GetTemporaryRT(IdA, w, h, 0, FilterMode.Bilinear, UnityEngine.Experimental.Rendering.GraphicsFormat.B10G11R11_UFloatPack32);
            cmd.GetTemporaryRT(IdB, w, h, 0, FilterMode.Bilinear, UnityEngine.Experimental.Rendering.GraphicsFormat.B10G11R11_UFloatPack32);
            cmd.SetGlobalVector(IdView, new Vector4(vw, vh, 1f / vw, 1f / vh));
            cmd.SetGlobalVector(IdTarget, new Vector4(w, h, 1f / w, 1f / h));
            cmd.SetGlobalVector(IdSun, new Vector4(vp.x, vp.y, (float)vw / vh, _flip ? 1f : 0f));
            cmd.SetGlobalTexture(IdSource, ctx.cameraColorBuffer);

            // 0: the sky near the sun, blocked by everything in front of it
            cmd.SetGlobalVector(IdParams, new Vector4(WindowRadius, Clamp, 0f, Decay));
            cmd.SetRenderTarget(IdA);
            cmd.DrawProcedural(Matrix4x4.identity, _material, 0, MeshTopology.Triangles, 3);
            // 1: smeared toward the sun, a long pass and a short one
            cmd.SetGlobalVector(IdParams, new Vector4(WindowRadius, Clamp, 0.75f, Decay));
            cmd.SetGlobalTexture(IdIn, IdA);
            cmd.SetRenderTarget(IdB);
            cmd.DrawProcedural(Matrix4x4.identity, _material, 1, MeshTopology.Triangles, 3);
            cmd.SetGlobalVector(IdParams, new Vector4(WindowRadius, Clamp, 0.28f, Decay));
            cmd.SetGlobalTexture(IdIn, IdB);
            cmd.SetRenderTarget(IdA);
            cmd.DrawProcedural(Matrix4x4.identity, _material, 1, MeshTopology.Triangles, 3);
            // 2: added to the picture
            cmd.SetGlobalVector(IdTint, new Vector4(_tint.r * amount, _tint.g * amount, _tint.b * amount, 0f));
            cmd.SetGlobalTexture(IdIn, IdA);
            CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer, ClearFlag.None);
            cmd.DrawProcedural(Matrix4x4.identity, _material, 2, MeshTopology.Triangles, 3);
            cmd.ReleaseTemporaryRT(IdA);
            cmd.ReleaseTemporaryRT(IdB);
        }
    }
}
